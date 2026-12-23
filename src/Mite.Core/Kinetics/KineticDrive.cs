using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Geometry;

namespace Mite.Core.Kinetics;

/// <summary>
/// What the drivers of a motion have to do: the force (or the moment, for
/// opened scissors) along the motion, the work, the folds where the net stands
/// by itself and the cables that would go slack.
///
/// Statics. A scissor net with ideal hinges and ideal supports stores energy
/// only in its laths and its weight, E = Π + V (<see cref="KineticStrain"/>,
/// after Schikore, Schling, Oberbichler &amp; Bauer 2020). Moved slowly, the
/// drivers' power is the change of that energy — the constraint forces do no
/// work — so with the driver strokes q_i(t) (cable lengths, moved points,
/// crossing angles) read from the solved states
///   dE/dt = Σ F_i |dq_i/dt| ,
/// Castigliano's first theorem along the motion, which needs an elastic but
/// not a linear structure (Chen, Ma, Bai, Zhu, Magleby &amp; Howell 2021, An
/// energy-based framework for nonlinear kinetostatic modeling of compliant
/// mechanisms utilizing beam flexures, J. Computing and Information Science in
/// Engineering 21(6), 064501). Wan, Man, Crolla &amp; Schling 2025 (Automation
/// in Construction 180, 106508) evaluate the same two readings, actuation
/// forces and energy shifts, on their cable-driven canopy.
///
/// Several drivers. One motion fixes the total power, not its split (two
/// cables on a one-degree-of-freedom mechanism are statically indeterminate),
/// so all drivers are taken to carry the same force:
///   F = (dE/dt) / Σ|dq_i/dt| ,
/// which is one rope of constant tension on one winch, and exact for a single
/// driver and for drivers that a symmetry maps onto each other.
///
/// Sign. F &gt; 0: the net resists and the drivers push it on; F &lt; 0: the
/// net runs ahead and the drivers hold it back. A cable only pulls: its tension
/// is F while it is shortened and −F while it is paid out, and a negative
/// tension means it hangs slack there. F = 0 is a balance; it is stable where E
/// has a minimum (F rises through 0 with the fold) and a snap-through point
/// where E has a maximum.
///
/// Not included: friction in the joints and pulleys, inertia, and the energy
/// the real net would shed by leaving the geometric path of
/// <see cref="ScissorNet"/> (exact on a one-degree-of-freedom mechanism).
/// Derivatives are second-order differences over the solved states, so their
/// error falls with the square of the fold step.
/// </summary>
public static class KineticDrive
{
    /// <summary>What the drivers of a motion are: nothing that moves, lengths (force in N), angles (moment in N·m), or both (only the work is defined).</summary>
    public enum DriveKind { None, Force, Moment, Mixed }

    /// <summary>A fold where the net needs no driver.</summary>
    public sealed class Balance
    {
        public double Fold { get; }
        /// <summary>True: energy minimum, the net returns to it. False: energy maximum, the net snaps to either side.</summary>
        public bool Stable { get; }
        public Balance(double fold, bool stable) { Fold = fold; Stable = stable; }
    }

    public sealed class Result
    {
        public DriveKind Kind;
        /// <summary>Per state: the common force of the drivers (N) or moment (N·m); NaN where no driver moves or for mixed drives. Positive = the net resists.</summary>
        public double[] Force = Array.Empty<double>();
        /// <summary>Per state: work done by the drivers since the first state (J) = the change of Π + V.</summary>
        public double[] Work = Array.Empty<double>();
        /// <summary>Per state: total stroke of all drivers since the first state (m, or rad for scissors; NaN for mixed drives).</summary>
        public double[] Stroke = Array.Empty<double>();
        /// <summary>Per state, per cable of the options: tension (N); negative = the cable would have to push, so it is slack. NaN where the cable does not move.</summary>
        public double[][] CableTension = Array.Empty<double[]>();
        /// <summary>The folds where the force passes through zero, in fold order.</summary>
        public List<Balance> Balances = new List<Balance>();
        /// <summary>Largest force the drivers push with, and the state (0 and −1 when the net never resists).</summary>
        public double MaxPush;
        public int MaxPushState = -1;
        /// <summary>Largest force the drivers hold back with (positive number), and the state (0 and −1 when the net never runs ahead).</summary>
        public double MaxHold;
        public int MaxHoldState = -1;
        /// <summary>States in which at least one cable is slack.</summary>
        public int SlackStates;
        /// <summary>False when the energy is flat along the motion: a rigid-body mechanism needs no force but friction's.</summary>
        public bool HasEnergy;
    }

    /// <summary>
    /// The drive of a motion of <paramref name="net"/> solved with <paramref name="options"/> (which name the
    /// drivers), from the elastic reading of the same states. <paramref name="unitScale"/> is metres per model
    /// unit, as in <see cref="KineticStrain.Options.UnitScale"/>.
    /// </summary>
    public static Result Analyze(ScissorNet net, IReadOnlyList<ScissorNet.State> states, IReadOnlyList<KineticStrain.StateResult> elastic,
        ScissorNet.Options options, double unitScale = 1.0)
    {
        if (states.Count != elastic.Count) throw new ArgumentException("One elastic reading per state is needed.", nameof(elastic));
        if (!(unitScale > 0)) throw new ArgumentOutOfRangeException(nameof(unitScale));
        for (int k = 1; k < states.Count; k++)
            if (states[k].Fold < states[k - 1].Fold) throw new ArgumentException("The states' folds must not decrease.", nameof(states));
        int n = states.Count;
        var res = new Result
        {
            Force = Enumerable.Repeat(double.NaN, n).ToArray(), Work = new double[n], Stroke = new double[n],
            CableTension = Enumerable.Range(0, n).Select(_ => Enumerable.Repeat(double.NaN, options.Cables.Count).ToArray()).ToArray(),
        };
        if (n == 0) return res;
        var energy = elastic.Select(e => e.Total).ToArray();
        for (int k = 0; k < n; k++) res.Work[k] = energy[k] - energy[0];
        double range = energy.Max() - energy.Min();
        res.HasEnergy = range > 1e-9 && range > 1e-9 * energy.Max(e => Math.Abs(e));

        // the drivers' coordinates in metres (cable length; x, y, z of a moved point; height of a moving plane's node) or radians
        var folds = states.Select(s => s.Fold).ToArray();
        var up = options.SlideNormal.Length > 1e-12 ? options.SlideNormal.Normalized() : new Vec3d(0, 0, 1);
        var cables = options.Cables.Select(c => states.Select(s => (s.Nodes[c.p] - s.Nodes[c.q]).Length * unitScale).ToArray()).ToList();
        var points = options.TargetsAt == null ? new List<Vec3d[]>()
            : options.Driven.Select(i => states.Select(s => s.Nodes[i] * unitScale).ToArray()).ToList();
        if (options.SlideOffsetsAt != null)
            points.AddRange(options.Sliding.Select(i => states.Select(s => Vec3d.Dot(s.Nodes[i], up) * unitScale * up).ToArray()));
        var angles = options.ScissorAnglesAt == null ? new List<double[]>()
            : options.Scissors.Select(v => states.Select(s => net.CrossingAngleSigned(s, v)).ToArray()).Where(a => !a.Any(double.IsNaN)).ToList();

        double cableStroke = cables.Sum(Travel), pointStroke = points.Sum(p => Enumerable.Range(1, Math.Max(0, n - 1)).Sum(k => (p[k] - p[k - 1]).Length));
        double length = cableStroke + pointStroke, turn = angles.Sum(Travel);
        double scale = net.Scale * unitScale;
        bool moves = length > 1e-9 * scale, turns = turn > 1e-9;
        res.Kind = moves && turns ? DriveKind.Mixed : moves ? DriveKind.Force : turns ? DriveKind.Moment : DriveKind.None;
        for (int k = 1; k < n; k++)
            res.Stroke[k] = res.Kind == DriveKind.Mixed ? double.NaN : res.Stroke[k - 1] + (turns
                ? angles.Sum(a => Math.Abs(a[k] - a[k - 1]))
                : cables.Sum(c => Math.Abs(c[k] - c[k - 1])) + points.Sum(p => (p[k] - p[k - 1]).Length));
        if (res.Kind == DriveKind.None || res.Kind == DriveKind.Mixed) return res;

        double foldRange = folds[n - 1] - folds[0];
        if (!(foldRange > 0)) return res;
        double still = 1e-6 * (turns ? turn : length) / foldRange;      // slower than this the drivers stand
        for (int k = 0; k < n; k++)
        {
            var w = Weights(folds, k);
            if (w.Count == 0) continue;
            double D(double[] f) => w.Sum(e => e.weight * f[e.index]);
            var cableRate = cables.Select(D).ToArray();
            double rate = turns ? angles.Sum(a => Math.Abs(D(a)))
                : cableRate.Sum(r => Math.Abs(r)) + points.Sum(p => w.Aggregate(Vec3d.Zero, (a, e) => a + e.weight * p[e.index]).Length);
            if (rate <= still) continue;
            double force = res.HasEnergy ? D(energy) / rate : 0.0;
            res.Force[k] = force;
            for (int c = 0; c < cables.Count; c++)
                if (Math.Abs(cableRate[c]) > still) res.CableTension[k][c] = cableRate[c] < 0 ? force : -force;
        }

        double peak = res.Force.Where(f => !double.IsNaN(f)).Select(Math.Abs).DefaultIfEmpty(0).Max();
        double zero = 1e-6 * peak;
        for (int k = 0; k < n; k++)
        {
            double f = res.Force[k];
            if (double.IsNaN(f)) continue;
            if (f > zero && f > res.MaxPush) { res.MaxPush = f; res.MaxPushState = k; }
            if (-f > zero && -f > res.MaxHold) { res.MaxHold = -f; res.MaxHoldState = k; }
            if (res.CableTension[k].Any(t => t < -zero)) res.SlackStates++;
        }
        // balances: sign changes between neighbouring states, by linear interpolation; a state at exactly zero counts once
        int last = -1;
        for (int k = 0; k < n; k++)
        {
            double f = res.Force[k];
            if (double.IsNaN(f)) { last = -1; continue; }
            if (Math.Abs(f) <= zero) continue;
            if (last >= 0 && Math.Sign(res.Force[last]) != Math.Sign(f))
            {
                double at = k - last == 1
                    ? folds[last] + (folds[k] - folds[last]) * res.Force[last] / (res.Force[last] - f)
                    : 0.5 * (folds[last + 1] + folds[k - 1]);
                res.Balances.Add(new Balance(at, f > 0));
            }
            last = k;
        }
        return res;
    }

    private static double Travel(double[] f)
    {
        double s = 0; for (int k = 1; k < f.Length; k++) s += Math.Abs(f[k] - f[k - 1]);
        return s;
    }

    /// <summary>
    /// Weights of the derivative at x[k] of the parabola through three neighbouring samples (one-sided at the
    /// ends, two samples when there are only two); samples at the same x are skipped.
    /// </summary>
    private static List<(int index, double weight)> Weights(double[] x, int k)
    {
        double eps = 1e-12 * Math.Max(1.0, Math.Abs(x[x.Length - 1] - x[0]));
        int Next(int i, int dir)
        {
            int j = i + dir;
            while (j >= 0 && j < x.Length && Math.Abs(x[j] - x[i]) <= eps) j += dir;
            return j >= 0 && j < x.Length ? j : -1;
        }
        int a = Next(k, -1), b = Next(k, 1);
        if (a < 0 && b >= 0) { a = b; b = Next(b, 1); }
        else if (b < 0 && a >= 0) { b = a; a = Next(a, -1); }
        var w = new List<(int, double)>();
        if (a < 0 && b < 0) return w;
        if (a < 0 || b < 0)
        {
            int j = a < 0 ? b : a; double h = x[j] - x[k];
            w.Add((j, 1 / h)); w.Add((k, -1 / h));
            return w;
        }
        double ha = x[a] - x[k], hb = x[b] - x[k];
        double wa = -hb / (ha * (ha - hb)), wb = -ha / (hb * (hb - ha));
        w.Add((a, wa)); w.Add((b, wb)); w.Add((k, -wa - wb));
        return w;
    }
}
