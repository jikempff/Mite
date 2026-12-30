using System;
using System.Linq;
using Mite.Core.Geometry;
using Mite.Core.Kinetics;
using Xunit;
using Xunit.Abstractions;

namespace Mite.Tests;

/// <summary>
/// Kinetic State reads a solved motion at any fold. The exact motion of the
/// doubly ruled hyperboloid grid (<see cref="ScissorNet.HyperboloidMechanism"/>,
/// β = 20° … 40° over Fold 0 … 1) is the reference: at a solved state the
/// reading is exact; between states it is a cubic Hermite curve through them,
/// whose error and joint-spacing drift fall with the fourth power of the step.
/// </summary>
public class KineticMotionTests
{
    private const int N = 12, Levels = 2;
    private const double Rho = 1.0;
    private readonly ITestOutputHelper _out;
    public KineticMotionTests(ITestOutputHelper output) => _out = output;

    private static double Beta(double fold) => (20 + 20 * fold) * Math.PI / 180;

    private static KineticMotion Motion(int states)
    {
        var (nodes, laths, normals) = ScissorNet.HyperboloidMechanism(N, Levels, Rho, Beta(0));
        var net = new ScissorNet(nodes, laths, N, normals);
        var list = Enumerable.Range(0, states).Select(k =>
        {
            double f = k / (double)(states - 1);
            var (p, _, q) = ScissorNet.HyperboloidMechanism(N, Levels, Rho, Beta(f));
            return new ScissorNet.State { Fold = f, Nodes = p, Normals = q };
        }).ToList();
        return new KineticMotion(net, list, new KineticStrain.Options { Profile = new Mite.Core.Fabrication.LathProfile(0.05, 0.005, true) });
    }

    private static double MaxError(ScissorNet.State s, Vec3d[] truth) => s.Nodes.Zip(truth, (a, b) => (a - b).Length).Max();

    [Fact]
    public void AtASolvedState_TheReadingIsThatStateExactly()
    {
        var m = Motion(9);
        foreach (int k in new[] { 0, 3, 8 })
        {
            double f = k / 8.0;
            var s = m.At(f, out int bracket, out double t);
            Assert.Equal(0, t);
            Assert.Equal(k, bracket);
            Assert.Equal(f, s.Fold, 12);
            var (truth, _, _) = ScissorNet.HyperboloidMechanism(N, Levels, Rho, Beta(f));
            Assert.InRange(MaxError(s, truth), 0, 1e-12);
            Assert.InRange(m.SpacingDrift(s), 0, 1e-12);
        }
        // a reading is a copy: changing it leaves the motion alone
        var c = m.At(0.5); c.Nodes[0] = new Vec3d(99, 99, 99);
        Assert.NotEqual(99, m.At(0.5).Nodes[0].X);
    }

    private static double Chord(KineticMotion m, double f, out double drift)
    {
        int k = 0; while (m.States[k + 1].Fold <= f) k++;
        var a = m.States[k]; var b = m.States[k + 1]; double u = (f - a.Fold) / (b.Fold - a.Fold);
        var s = new ScissorNet.State { Nodes = a.Nodes.Zip(b.Nodes, (p, q) => p + u * (q - p)).ToArray(), Normals = a.Normals };
        drift = m.SpacingDrift(s);
        return MaxError(s, Truth(f));
    }
    private static Vec3d[] Truth(double f) => ScissorNet.HyperboloidMechanism(N, Levels, Rho, Beta(f)).nodes;

    [Fact]
    public void BetweenStates_TheErrorIsFourthOrderInTheStep_AndFarBelowTheChords()
    {
        (double err, double drift, double chord, double chordDrift) Worst(int states)
        {
            var m = Motion(states);
            double e = 0, d = 0, c = 0, cd = 0;
            for (int i = 0; i < 160; i++)
            {
                double f = (i + 0.5) / 160;
                var s = m.At(f, out int k, out double t);
                Assert.Equal((int)(f * (states - 1)), k);
                Assert.Equal(f * (states - 1) - k, t, 9);
                e = Math.Max(e, MaxError(s, Truth(f))); d = Math.Max(d, m.SpacingDrift(s));
                c = Math.Max(c, Chord(m, f, out double x)); cd = Math.Max(cd, x);
                Assert.All(s.Normals, n => Assert.Equal(1, n.Length, 12));
            }
            return (e, d, c, cd);
        }
        var r5 = Worst(5); var r9 = Worst(9); var r17 = Worst(17);
        foreach (var r in new[] { r5, r9, r17 }) _out.WriteLine($"error {r.err:E2} (chord {r.chord:E2}), drift {r.drift:E2} (chord {r.chordDrift:E2})");
        Assert.InRange(r5.err, 0, 5e-7); Assert.InRange(r9.err, 0, 2e-8); Assert.InRange(r17.err, 0, 1e-9);
        Assert.True(r5.err / r9.err > 12 && r9.err / r17.err > 12, "halving the step should cut the error about sixteen times");
        Assert.True(r9.drift < 1e-3 * r9.chordDrift && r9.err < 1e-3 * r9.chord);
    }

    [Fact]
    public void TheElasticReading_BetweenStates_IsThatOfTheExactMotion()
    {
        var m = Motion(9);
        double worst = 0, worstU = 0;
        for (int i = 0; i < 8; i++)
        {
            double f = (i + 0.5) / 8;
            var (p, _, q) = ScissorNet.HyperboloidMechanism(N, Levels, Rho, Beta(f));
            var exact = KineticStrain.Analyze(m.Net, new ScissorNet.State { Fold = f, Nodes = p, Normals = q }, m.Strain);
            var read = KineticStrain.Analyze(m.Net, m.At(f), m.Strain);
            worst = Math.Max(worst, Math.Abs(read.Total / exact.Total - 1)); worstU = Math.Max(worstU, Math.Abs(read.MaxUtilization / exact.MaxUtilization - 1));
        }
        _out.WriteLine($"energy within {worst:E2}, utilization within {worstU:E2}");
        Assert.InRange(worst, 0, 1e-4); Assert.InRange(worstU, 0, 1e-4);
    }

    /// <summary>A two-node net whose second node follows <paramref name="path"/>; its rest length is <paramref name="rest"/>.</summary>
    private static KineticMotion Rod(double[] folds, Func<double, Vec3d> path, double rest = 1)
    {
        var up = new Vec3d(0, 0, 1);
        var net = new ScissorNet(new[] { Vec3d.Zero, new Vec3d(rest, 0, 0) }, new[] { new[] { 0, 1 } }, 1, new[] { up, up });
        return new KineticMotion(net, folds.Select(f => new ScissorNet.State { Fold = f, Nodes = new[] { Vec3d.Zero, path(f) }, Normals = new[] { up, up } }).ToList());
    }

    [Fact]
    public void UnevenFolds_ReadARodTurningAboutItsEnd()
    {
        Vec3d Turn(double f) => new Vec3d(Math.Cos(f), Math.Sin(f), 0);
        var m = Rod(new[] { 0, 0.1, 0.25, 0.3, 0.55, 0.7, 0.9, 1.0 }, Turn);
        double worst = 0;
        for (int i = 0; i <= 100; i++) worst = Math.Max(worst, (m.At(i / 100.0).Nodes[1] - Turn(i / 100.0)).Length);
        _out.WriteLine($"uneven folds: {worst:E2}");
        Assert.InRange(worst, 0, 2e-5);          // the chord of the widest step is 7.8e-3 off
        // two states: nothing but the chord is known
        var two = Rod(new[] { 0.0, 1.0 }, Turn).At(0.5).Nodes[1];
        Assert.InRange((two - 0.5 * (Turn(0) + Turn(1))).Length, 0, 1e-12);
    }

    [Fact]
    public void TheMotionPassesASolvedState_WithoutAKink()
    {
        var m = Motion(9);
        double e = 1e-5, worst = 0, speed = 0;
        for (int k = 1; k < 8; k++)
        {
            double f = k / 8.0; var s = m.At(f); var a = m.At(f - e); var b = m.At(f + e);
            for (int v = 0; v < s.Nodes.Length; v++)
            {
                var before = (1 / e) * (s.Nodes[v] - a.Nodes[v]); var after = (1 / e) * (b.Nodes[v] - s.Nodes[v]);
                worst = Math.Max(worst, (after - before).Length); speed = Math.Max(speed, after.Length);
            }
        }
        Assert.InRange(worst, 0, 1e-4 * speed);
    }

    [Fact]
    public void BesideAStateOutOfLine_TheChordIsReadWhereTheCurveWouldStretchTheLaths()
    {
        // a rod turned about its end that jumps by a quarter turn between folds 0.5 and 0.6: beside the jump the curve's slope is thrown out
        var folds = Enumerable.Range(0, 11).Select(i => i / 10.0).ToArray();
        Vec3d Turn(double f) { double a = 0.2 * f + (f > 0.55 ? Math.PI / 2 : 0); return new Vec3d(Math.Cos(a), Math.Sin(a), 0); }
        var m = Rod(folds, Turn);
        for (int i = 0; i <= 200; i++)
        {
            double f = i / 200.0;
            var s = m.At(f, out int k, out double t);
            if (t == 0) continue;
            var a = m.States[k].Nodes[1]; var b = m.States[k + 1].Nodes[1];
            double chord = 0; foreach (double u in new[] { 0.25, 0.5, 0.75 }) chord = Math.Max(chord, Math.Abs((a + u * (b - a)).Length - 1));
            Assert.True(m.SpacingDrift(s) <= 1.5 * chord + 1e-8, $"fold {f}: drift {m.SpacingDrift(s):E2}, chord {chord:E2}");
        }
        // the neighbours of the jump are read on their chords exactly
        var beside = m.At(0.45).Nodes[1];
        Assert.InRange((beside - 0.5 * (Turn(0.4) + Turn(0.5))).Length, 0, 1e-12);
    }

    [Fact]
    public void FoldsOutsideTheRun_AreClampedToItsEnds()
    {
        var m = Motion(5);
        var lo = m.At(-0.3); var hi = m.At(1.7); var nan = m.At(double.NaN);
        Assert.Equal(0, lo.Fold); Assert.Equal(1, hi.Fold); Assert.Equal(1, nan.Fold);
        var (t0, _, _) = ScissorNet.HyperboloidMechanism(N, Levels, Rho, Beta(0));
        Assert.InRange(MaxError(lo, t0), 0, 1e-12);
    }

    [Fact]
    public void TheElasticReading_OfASolvedState_IsUnchanged()
    {
        var m = Motion(5);
        var solved = m.States[2];
        var a = KineticStrain.Analyze(m.Net, solved, m.Strain);
        var b = KineticStrain.Analyze(m.Net, m.At(solved.Fold), m.Strain);
        Assert.Equal(a.MaxUtilization, b.MaxUtilization, 12);
        Assert.Equal(a.Total, b.Total, 9);
    }

    [Fact]
    public void States_MustRunForward()
    {
        var m = Motion(3);
        var back = m.States.Reverse().ToList();
        Assert.Throws<ArgumentException>(() => new KineticMotion(m.Net, back));
        Assert.Throws<ArgumentException>(() => new KineticMotion(m.Net, Array.Empty<ScissorNet.State>()));
    }

    [Fact]
    public void Force_IsTheDrivesAtTheStates_LinearBetween_AndEmptyWithoutADriver()
    {
        var m = Motion(9);
        Assert.True(double.IsNaN(m.ForceAt(0.5, out var none))); Assert.Equal(KineticDrive.DriveKind.None, none);
        // a cable across the top ring; one-sided differences at the ends, so the inside is compared with a ten times finer motion
        const int rows = 2 * Levels + 1;
        var opt = new ScissorNet.Options { Cables = new[] { (2 * Levels, N / 2 * rows + 2 * Levels) } };
        KineticMotion Driven(int states)
        {
            var x = Motion(states);
            return x.WithDrives(KineticDrive.Analyze(x.Net, x.States, x.States.Select(s => KineticStrain.Analyze(x.Net, s, x.Strain!)).ToList(), opt));
        }
        var d = Driven(17); var fine = Driven(161);
        var drive = d.Drives[0]!;
        for (int k = 0; k < 17; k++) Assert.Equal(drive.Force[k], d.ForceAt(k / 16.0, out _), 9);
        Assert.Equal(0.5 * (drive.Force[3] + drive.Force[4]), d.ForceAt(3.5 / 16, out var kind), 9);
        Assert.Equal(KineticDrive.DriveKind.Force, kind);
        double worst = 0;
        for (double f = 0.1; f < 0.9; f += 0.013) worst = Math.Max(worst, Math.Abs(d.ForceAt(f, out _) / fine.ForceAt(f, out _) - 1));
        _out.WriteLine($"force between states within {worst:P2}, {fine.ForceAt(0.5, out _):G4} N at Fold 0.5");
        Assert.InRange(worst, 0, 0.02);
        Assert.Equal(d.ForceAt(1, out _), d.ForceAt(7, out _));

        // two stages: each fold reads its own drive, and a stage without one is empty
        var seq = KineticMotion.Sequence(m.Net, m.Strain, ("press", m.States), ("deployment", d.States));
        var both = seq.WithDrives(null, drive);
        Assert.True(double.IsNaN(both.ForceAt(-0.5, out _)));
        Assert.Equal(drive.Force[0], both.ForceAt(0, out _), 9);
        Assert.Equal(d.ForceAt(0.7, out _), both.ForceAt(0.7, out _), 9);
        var swapped = KineticMotion.Sequence(m.Net, m.Strain, ("press", d.States), ("deployment", m.States)).WithDrives(drive, null);
        Assert.Equal(d.ForceAt(0.7, out _), swapped.ForceAt(-0.3, out _), 9);
        Assert.InRange(Math.Abs(swapped.ForceAt(-1e-9, out _) / drive.Force[16] - 1), 0, 1e-6);
        Assert.True(double.IsNaN(swapped.ForceAt(0, out _)));
        Assert.Null(seq.Drives[1]);                                        // WithDrives returns a copy
        Assert.Throws<ArgumentException>(() => seq.WithDrives(drive));
        Assert.Throws<ArgumentException>(() => seq.WithDrives(drive, drive));
    }
}
