using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Geometry;

namespace Mite.Core.Kinetics;

/// <summary>
/// A solved motion of a scissor net — the net, its states from Fold 0 to the
/// end of the run and the section the states are read with — that can be read
/// at any fold: one moment of the motion for drawing, baking or checking.
///
/// At a solved state the reading is that state exactly. Between two solved
/// states every node runs on a cubic Hermite curve through its solved places,
/// and the normals likewise, then re-normalised. The curve passes through each
/// state without a kink, so the motion plays smoothly within a stage. Its
/// slope at a state is that of the polynomial through the five nearest states
/// of the stage (fewer when the stage has fewer: three give a parabola, two
/// the chord). Huynh 1991, Accurate Monotone Cubic Interpolation (NASA TM
/// 103789): a cubic Hermite interpolant is fourth-order accurate with
/// derivatives that are third-order or better, third-order with second-order
/// ones — so the three-point slope of Catmull &amp; Rom 1974 (A class of local
/// interpolating splines) would lose an order. The curve still leaves the
/// constraints between the states (Hauser 2013, Fast Interpolation and
/// Time-Optimization on Implicit Contact Submanifolds, projects it back; here
/// it is only measured): <see cref="SpacingDrift"/> reports by how much. Where
/// the curve would stretch the laths more than the chord does — beside a state
/// the solver did not finish, or a jump — that step is read on the chord.
///
/// A motion may be a <b>sequence of stages</b> solved one after the other on
/// the same net — the assembly of a kit: the design pressed flat onto the
/// table, then the flat kit deployed (<see cref="Sequence"/>). The stages lie
/// end to end on one fold axis with the last stage at 0 … 1, so a press
/// before a deployment reads at −1 … 0 (the design at −1, the flat kit at 0)
/// and the deployment at 0 … 1 as it always did; <see cref="Stages"/> names
/// them and <see cref="StageAt"/> says where a fold lies. The literature on
/// showing a process (Tversky, Morrison &amp; Bétrancourt 2002, "Animation:
/// can it facilitate?", IJHCS 57 — the apprehension principle, "even when
/// actual motion is smooth and continuous, people may conceive of it as
/// composed of discrete steps", and stopping, starting and replaying for
/// reinspection; Agrawala et al. 2003, "Designing effective step-by-step
/// assembly instructions", SIGGRAPH — a hierarchy of operations, one
/// significant operation per diagram; Mayer &amp; Chandler 2001, the
/// segmenting principle: learner-paced segments) is why the stages stay
/// visible on the axis instead of being blended into one run: the user
/// scrubs the whole assembly on one slider and is told which operation the
/// moment belongs to.
/// </summary>
public sealed class KineticMotion
{
    /// <summary>One operation of a motion: its name, the folds it occupies and the solved states that belong to it.</summary>
    public sealed class Stage
    {
        public string Name { get; }
        /// <summary>The stage's first and last fold on the motion's axis.</summary>
        public double FirstFold { get; }
        public double LastFold { get; }
        /// <summary>Indices of the stage's first and last state in <see cref="States"/>.</summary>
        public int FirstState { get; }
        public int LastState { get; }
        public int StateCount => LastState - FirstState + 1;
        public Stage(string name, double firstFold, double lastFold, int firstState, int lastState)
        {
            Name = name ?? ""; FirstFold = firstFold; LastFold = lastFold; FirstState = firstState; LastState = lastState;
        }
        /// <summary>Where <paramref name="fold"/> lies in the stage: 0 at its start, 1 at its end (clamped); 1 for a stage of one state.</summary>
        public double Fraction(double fold)
        {
            double span = LastFold - FirstFold;
            if (!(span > 0)) return 1;
            return Math.Max(0, Math.Min(1, (fold - FirstFold) / span));
        }
        public override string ToString() => $"{Name}: Fold {FirstFold:0.##} … {LastFold:0.##}, {StateCount} states";
    }

    public ScissorNet Net { get; }
    public IReadOnlyList<ScissorNet.State> States { get; }
    /// <summary>The section and material the states are read with (null = not read elastically).</summary>
    public KineticStrain.Options? Strain { get; }
    /// <summary>The operations the motion is made of, in order: one stage named "motion" for a plain run, the named stages of a <see cref="Sequence"/>.</summary>
    public IReadOnlyList<Stage> Stages { get; }
    /// <summary>What the drivers do in each stage, one entry per <see cref="Stages"/>; null where it was not analysed. Set by <see cref="WithDrives"/>.</summary>
    public IReadOnlyList<KineticDrive.Result?> Drives { get; private set; }

    // per step between two states: 0 = not looked at yet, 1 = the curve, 2 = the chord
    private readonly int[] _reading;

    public KineticMotion(ScissorNet net, IReadOnlyList<ScissorNet.State> states, KineticStrain.Options? strain = null)
        : this(net, states, strain, null) { }

    private KineticMotion(ScissorNet net, IReadOnlyList<ScissorNet.State> states, KineticStrain.Options? strain, IReadOnlyList<Stage>? stages)
    {
        Net = net ?? throw new ArgumentNullException(nameof(net));
        if (states == null || states.Count == 0) throw new ArgumentException("A motion needs at least one state.", nameof(states));
        for (int k = 1; k < states.Count; k++)
            if (!(states[k].Fold >= states[k - 1].Fold)) throw new ArgumentException("States must be in increasing Fold.", nameof(states));
        foreach (var s in states)
            if (s.Nodes == null || s.Nodes.Length != net.Nodes.Length) throw new ArgumentException("Every state must have one position per node of the net.", nameof(states));
        States = states.ToList();
        Strain = strain;
        Stages = stages ?? new[] { new Stage("motion", States[0].Fold, States[States.Count - 1].Fold, 0, States.Count - 1) };
        Drives = new KineticDrive.Result?[Stages.Count];
        _reading = new int[States.Count];
    }

    /// <summary>The same motion carrying what the drivers do (<see cref="KineticDrive.Analyze"/>), one result per stage in order; null for a stage that was not analysed.</summary>
    public KineticMotion WithDrives(params KineticDrive.Result?[] drives)
    {
        if (drives == null) throw new ArgumentNullException(nameof(drives));
        if (drives.Length != Stages.Count) throw new ArgumentException($"One drive per stage is needed: {Stages.Count} stages, {drives.Length} drives.", nameof(drives));
        for (int i = 0; i < drives.Length; i++)
            if (drives[i] is { } d && d.Force.Length != Stages[i].StateCount)
                throw new ArgumentException($"Stage \"{Stages[i].Name}\" has {Stages[i].StateCount} states, its drive {d.Force.Length}.", nameof(drives));
        return new KineticMotion(Net, States, Strain, Stages) { Drives = drives.ToArray() };
    }

    /// <summary>
    /// The drivers' common force (N) or moment (N·m, see <paramref name="kind"/>) at <paramref name="fold"/>, linear
    /// between the solved states — as exact as the states' own values, which are second order in the step. NaN when the
    /// stage carries no drive, no driver moves there, or forces and moments drive together. Positive = the net resists.
    /// </summary>
    public double ForceAt(double fold, out KineticDrive.DriveKind kind)
    {
        var stage = StageAt(fold);
        int i = 0; while (!ReferenceEquals(Stages[i], stage)) i++;
        var drive = Drives[i];
        kind = drive?.Kind ?? KineticDrive.DriveKind.None;
        if (drive == null) return double.NaN;
        Locate(fold, out int k, out double t);
        k = Math.Max(stage.FirstState, Math.Min(stage.LastState, k)) - stage.FirstState;
        double a = drive.Force[k];
        return t > 0 && k + 1 < drive.Force.Length ? a + t * (drive.Force[k + 1] - a) : a;
    }

    /// <summary>
    /// The stages of an assembly solved one after the other on the same net
    /// (the same nodes and laths; a net re-based with <see cref="ScissorNet.AtState"/>
    /// between them is fine), laid end to end on one fold axis with the last
    /// stage ending where its own run ended: a stage's states keep their own
    /// fold spacing and are shifted so that each stage starts where the one
    /// before it ends and the last stage starts at 0 — a press (0 … 1) before
    /// a deployment (0 … 1) occupies −1 … 0, the deployment 0 … 1; a press
    /// run to Fold 0.6 occupies −0.6 … 0. The states are copied with the new
    /// folds; the originals are not touched. Where two stages meet, the last
    /// state of the one and the first of the next share a fold: reading there
    /// gives the later one (the stage that starts there).
    /// </summary>
    public static KineticMotion Sequence(ScissorNet net, KineticStrain.Options? strain, params (string name, IReadOnlyList<ScissorNet.State> states)[] stages)
    {
        if (net == null) throw new ArgumentNullException(nameof(net));
        if (stages == null || stages.Length == 0) throw new ArgumentException("A sequence needs at least one stage.", nameof(stages));
        foreach (var (name, st) in stages)
        {
            if (st == null || st.Count == 0) throw new ArgumentException($"Stage \"{name}\" has no state.", nameof(stages));
            for (int k = 1; k < st.Count; k++)
                if (!(st[k].Fold >= st[k - 1].Fold)) throw new ArgumentException($"Stage \"{name}\": states must be in increasing Fold.", nameof(stages));
        }
        // offsets: the last stage starts at 0, each earlier one ends where the next starts
        int n = stages.Length;
        var offset = new double[n];
        offset[n - 1] = 0;
        for (int i = n - 2; i >= 0; i--)
        {
            var s = stages[i].states;
            double span = s[s.Count - 1].Fold - s[0].Fold;
            offset[i] = offset[i + 1] - span;
        }
        var all = new List<ScissorNet.State>();
        var list = new List<Stage>();
        for (int i = 0; i < n; i++)
        {
            var s = stages[i].states;
            double first = s[0].Fold;
            int from = all.Count;
            foreach (var st in s) all.Add(Copy(st, st.Fold - first + offset[i]));
            list.Add(new Stage(stages[i].name, all[from].Fold, all[all.Count - 1].Fold, from, all.Count - 1));
        }
        return new KineticMotion(net, all, strain, list);
    }

    public double FirstFold => States[0].Fold;
    public double LastFold => States[States.Count - 1].Fold;

    /// <summary>
    /// The stage <paramref name="fold"/> belongs to (clamped to the motion):
    /// where two stages meet, the one that starts there.
    /// </summary>
    public Stage StageAt(double fold)
    {
        if (double.IsNaN(fold)) fold = LastFold;
        fold = Math.Max(FirstFold, Math.Min(LastFold, fold));
        var found = Stages[0];
        foreach (var s in Stages)
            if (fold >= s.FirstFold - 1e-12) found = s;
        return found;
    }

    /// <summary>
    /// The state at <paramref name="fold"/> (clamped to the solved range).
    /// <paramref name="bracket"/> gives the solved states it lies between and
    /// <paramref name="t"/> the fraction from the first to the second (0 at a
    /// solved state). Of two solved states at the same fold (where stages
    /// meet) the later one is read.
    /// </summary>
    public ScissorNet.State At(double fold, out int bracket, out double t)
    {
        fold = Locate(fold, out bracket, out t);
        if (t == 0) return Copy(States[bracket], fold);
        if (_reading[bracket] == 0) _reading[bracket] = CurveHolds(bracket) ? 1 : 2;
        return Between(bracket, t, fold, _reading[bracket] == 1);
    }

    /// <summary>Clamps the fold and finds the solved state at or before it, with the fraction of the step run since.</summary>
    private double Locate(double fold, out int bracket, out double t)
    {
        if (double.IsNaN(fold)) fold = LastFold;
        fold = Math.Max(FirstFold, Math.Min(LastFold, fold));
        int k = 0;
        while (k + 1 < States.Count && States[k + 1].Fold <= fold) k++;
        bracket = k; t = 0;
        if (k + 1 >= States.Count) return fold;
        double span = States[k + 1].Fold - States[k].Fold;
        t = span > 0 ? (fold - States[k].Fold) / span : 0;
        if (t <= 1e-12) t = 0;
        else if (t >= 1 - 1e-12) { bracket = k + 1; t = 0; }
        return fold;
    }

    /// <summary>Whether the curve keeps the joint spacing in step k at least as well as the chord, or as the solved states at its ends.</summary>
    private bool CurveHolds(int k)
    {
        double curve = 0, limit = Math.Max(SpacingDrift(States[k]), SpacingDrift(States[k + 1]));
        foreach (double u in new[] { 0.25, 0.5, 0.75 })
        {
            curve = Math.Max(curve, SpacingDrift(Between(k, u, 0, true)));
            limit = Math.Max(limit, SpacingDrift(Between(k, u, 0, false)));
        }
        return curve <= limit + 1e-9;      // false for NaN too
    }

    private ScissorNet.State Between(int k, double u, double fold, bool curve)
    {
        // every reading is a weighted sum of solved states: the chord's two, or the up to six the two slopes are taken from
        var w = new SortedDictionary<int, double>();
        void Add(int i, double x) { w.TryGetValue(i, out double old); w[i] = old + x; }
        double h = States[k + 1].Fold - States[k].Fold, u2 = u * u, u3 = u2 * u;
        if (curve)
        {
            Add(k, 2 * u3 - 3 * u2 + 1); Add(k + 1, 3 * u2 - 2 * u3);
            foreach (var (i, x) in SlopeWeights(k, k)) Add(i, (u3 - 2 * u2 + u) * h * x);
            foreach (var (i, x) in SlopeWeights(k + 1, k)) Add(i, (u3 - u2) * h * x);
        }
        else { Add(k, 1 - u); Add(k + 1, u); }
        int n = Net.Nodes.Length;
        var nodes = new Vec3d[n]; var normals = new Vec3d[n];
        foreach (var e in w)
        {
            var s = States[e.Key]; double x = e.Value;
            for (int v = 0; v < n; v++) { nodes[v] += x * s.Nodes[v]; normals[v] += x * s.Normals[v]; }
        }
        for (int v = 0; v < n; v++) normals[v] = normals[v].Normalized();
        return new ScissorNet.State { Fold = fold, Nodes = nodes, Normals = normals };
    }

    private const int SlopeStates = 5;

    /// <summary>
    /// The derivative at state <paramref name="k"/> of the polynomial through the nearest <see cref="SlopeStates"/>
    /// states at different folds, of the stage the step from state <paramref name="step"/> to the next lies in, as
    /// weights of those states (Lagrange's basis differentiated; folds need not be evenly spaced).
    /// </summary>
    private List<(int state, double weight)> SlopeWeights(int k, int step)
    {
        var stage = Stages.First(g => g.FirstState <= step && step + 1 <= g.LastState);
        double eps = 1e-12 * Math.Max(1.0, LastFold - FirstFold);
        var at = new List<int> { k };
        int lo = k, hi = k;
        int Next(int i, int dir)
        {
            int j = i + dir;
            while (j >= stage.FirstState && j <= stage.LastState && Math.Abs(States[j].Fold - States[i].Fold) <= eps) j += dir;
            return j >= stage.FirstState && j <= stage.LastState ? j : -1;
        }
        while (at.Count < SlopeStates)
        {
            // one on each side in turn; at an end of the stage all from the other side
            int below = Next(lo, -1), above = Next(hi, 1);
            if (below < 0 && above < 0) break;
            if (below >= 0) at.Add(lo = below);
            if (above >= 0 && at.Count < SlopeStates) at.Add(hi = above);
        }
        double X(int i) => States[i].Fold;
        var w = new List<(int, double)>();
        foreach (int j in at)
        {
            double x = j == k ? 0 : 1 / (X(j) - X(k));
            foreach (int m in at)
                if (j == k) { if (m != k) x += 1 / (X(k) - X(m)); }
                else if (m != j && m != k) x *= (X(k) - X(m)) / (X(j) - X(m));
            w.Add((j, x));
        }
        return w;
    }

    public ScissorNet.State At(double fold) => At(fold, out _, out _);

    /// <summary>Largest |segment length − rest length| / rest length of a state: 0 for exact scissor joints.</summary>
    public double SpacingDrift(ScissorNet.State state)
    {
        double worst = 0;
        for (int l = 0; l < Net.Laths.Count; l++)
        {
            var lath = Net.Laths[l]; var rest = Net.RestLengths[l];
            for (int i = 0; i + 1 < lath.Length; i++)
                worst = Math.Max(worst, Math.Abs((state.Nodes[lath[i + 1]] - state.Nodes[lath[i]]).Length - rest[i]) / rest[i]);
        }
        return worst;
    }

    private static ScissorNet.State Copy(ScissorNet.State s, double fold) => new ScissorNet.State
    {
        Fold = fold,
        Nodes = (Vec3d[])s.Nodes.Clone(),
        Normals = (Vec3d[])s.Normals.Clone(),
        LengthDrift = s.LengthDrift, AsymptoticDeviation = s.AsymptoticDeviation, TargetMiss = s.TargetMiss, CableMiss = s.CableMiss,
        ScissorMiss = s.ScissorMiss, SlideMiss = s.SlideMiss, GroundMiss = s.GroundMiss, GroundContacts = s.GroundContacts,
        Residual = s.Residual, Iterations = s.Iterations, Converged = s.Converged,
    };
}
