using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Fabrication;
using Mite.Core.Geometry;
using Mite.Core.Kinetics;
using Xunit;
using Xunit.Abstractions;

namespace Mite.Tests;

/// <summary>
/// The envelope of a motion against closed forms: the flat lattice of spacing l
/// closes to the gap l sin θ − w and locks at sin θ = w / l (Hosseini et al.
/// 2017, Eq. 1, without the interlacing yarn), and the doubly ruled hyperboloid
/// grid, whose rods' distance and twist are known at every tilt β.
/// </summary>
public class KineticEnvelopeTests
{
    private readonly ITestOutputHelper _out;
    public KineticEnvelopeTests(ITestOutputHelper output) => _out = output;

    // ---- the flat lattice: 4 + 4 straight rods, spacing 1, scissor angle θ(fold)

    private const int M = 3;

    private static Vec3d[] Lattice(double theta) => Enumerable.Range(0, (M + 1) * (M + 1))
        .Select(k => (i: k / (M + 1), j: k % (M + 1))).Select(p => new Vec3d(p.i + p.j * Math.Cos(theta), p.j * Math.Sin(theta), 0)).ToArray();

    private static KineticMotion LatticeMotion(double fromDeg, double toDeg, int states, LathProfile? profile)
    {
        var laths = new List<int[]>();
        for (int j = 0; j <= M; j++) laths.Add(Enumerable.Range(0, M + 1).Select(i => i * (M + 1) + j).ToArray());
        for (int i = 0; i <= M; i++) laths.Add(Enumerable.Range(0, M + 1).Select(j => i * (M + 1) + j).ToArray());
        var up = Enumerable.Repeat(new Vec3d(0, 0, 1), (M + 1) * (M + 1)).ToArray();
        var net = new ScissorNet(Lattice(fromDeg * Math.PI / 180), laths, M + 1, up);
        var list = Enumerable.Range(0, states).Select(k =>
        {
            double f = states == 1 ? 0 : k / (double)(states - 1);
            return new ScissorNet.State { Fold = f, Nodes = Lattice((fromDeg + (toDeg - fromDeg) * f) * Math.PI / 180), Normals = up };
        }).ToList();
        return new KineticMotion(net, list, profile == null ? null : new KineticStrain.Options { Profile = profile.Value });
    }

    [Theory]
    [InlineData(true, 0.05)]    // upright: the thickness lies in the surface
    [InlineData(false, 0.2)]    // flat: the width does
    public void FlatLattice_TheGapIsSpacingTimesSineLessTheLath(bool upright, double inSurface)
    {
        var profile = new LathProfile(0.2, 0.05, upright);
        for (int deg = 90; deg >= 5; deg -= 5)
        {
            var r = KineticEnvelope.Analyze(LatticeMotion(deg, deg, 1, profile));
            double exact = Math.Sin(deg * Math.PI / 180) - inSurface;    // negative once they overlap
            Assert.All(r.LathGap, g => Assert.Equal(exact, g, 10));
            Assert.All(r.LathGapWith.Select((w, l) => (w, l)), x => Assert.Equal(1, Math.Abs(x.w - x.l)));   // the lath next to it
        }
    }

    [Fact]
    public void FlatLattice_LocksWhereTheLathsTouch()
    {
        // 90° → 2° in 1° steps, flat laths 0.2 wide on spacing 1: contact at asin 0.2 = 11.537°; with 0.1 clearance at asin 0.3
        var m = LatticeMotion(90, 2, 89, new LathProfile(0.2, 0.05, false));
        double Limit(double clearance)
        {
            var r = KineticEnvelope.Analyze(m, new KineticEnvelope.Options { Clearance = clearance });
            var one = Assert.Single(r.Usable);
            Assert.Equal(0, one.from);
            Assert.False(r.AllUsable);
            return 90 - 88 * one.to;
        }
        double touch = Limit(0), clear = Limit(0.1);
        _out.WriteLine($"locks at {touch:F5}° (exact {Math.Asin(0.2) * 180 / Math.PI:F5}°), with clearance {clear:F5}° (exact {Math.Asin(0.3) * 180 / Math.PI:F5}°)");
        Assert.Equal(Math.Asin(0.2) * 180 / Math.PI, touch, 2);
        Assert.Equal(Math.Asin(0.3) * 180 / Math.PI, clear, 2);
        Assert.Equal(Math.Sin(2 * Math.PI / 180) - 0.2, KineticEnvelope.Analyze(m).Gap.Last(), 10);    // past it: the overlap, sideways
    }

    [Theory]
    [InlineData(0.05)]
    [InlineData(0.0005)]    // a very thin lath must not push the limit towards the next state
    public void FlatLattice_LocksAtTheSameAngle_HoweverThinTheLath(double thickness)
    {
        // coarse 8° steps: contact at asin 0.2 = 11.537° lies between the states at 18° and 10°
        var r = KineticEnvelope.Analyze(LatticeMotion(90, 10, 11, new LathProfile(0.2, thickness, false)));
        double deg = 90 - 80 * Assert.Single(r.Usable).to;
        _out.WriteLine($"thickness {thickness}: locks at {deg:F4}°");
        Assert.InRange(deg, 11.537, 11.60);
    }

    [Fact]
    public void ThinLattice_MovedByTheSolver_LocksWhereTheLathsTouch()
    {
        // the whole chain: a square lattice sheared by its scissors from 90° to 10° (an exact mechanism in its plane)
        var laths = LatticeMotion(90, 90, 1, null).Net.Laths;
        var net = new ScissorNet(Lattice(Math.PI / 2), laths, M + 1);
        var opt = new ScissorNet.Options { Fixed = new[] { 0 }, Steps = 10 };
        net = net.DeployFromFlat(opt, 0, new Vec3d(0, 0, 1), 10 * Math.PI / 180, 0, out _);
        var res = net.Solve(opt);
        var motion = new KineticMotion(net, res.States, new KineticStrain.Options { Profile = new LathProfile(0.2, 0.02, false) });
        double AngleAt(double clearance)
        {
            var r = KineticEnvelope.Analyze(motion, new KineticEnvelope.Options { Clearance = clearance });
            return net.CrossingAngles(motion.At(Assert.Single(r.Usable).to)).Where(a => !double.IsNaN(a)).Average();
        }
        double touch = AngleAt(0), clear = AngleAt(0.1);
        _out.WriteLine($"solved lattice: laths touch at {touch:F3}°, 0.1 apart at {clear:F3}°");
        Assert.InRange(touch, 11.4, 11.7);
        Assert.InRange(clear, 17.3, 17.6);
    }

    [Fact]
    public void FlatLattice_AnglesAreFollowedPastTheRightAngle_AndPathsAndBoxAreExact()
    {
        var m = LatticeMotion(60, 120, 7, null);
        var r = KineticEnvelope.Analyze(m);
        Assert.All(r.AngleMin, a => Assert.Equal(60, a, 6));
        Assert.All(r.AngleMax, a => Assert.Equal(120, a, 6));
        Assert.Equal(7, r.Paths[5].Length);
        for (int k = 0; k < 7; k++) Assert.Equal(0, (r.Paths[5][k] - Lattice((60 + 10 * k) * Math.PI / 180)[5]).Length, 12);
        Assert.Equal(M * Math.Cos(120 * Math.PI / 180), r.BoxMin.X, 12);
        Assert.Equal(M + M * Math.Cos(60 * Math.PI / 180), r.BoxMax.X, 12);
        Assert.Equal(M, r.BoxMax.Y, 12);
        // no section: centre-line distance, no strain
        Assert.Equal(Math.Sin(Math.PI / 3), r.LathGap.Min(), 10);
        Assert.All(r.Utilization, u => Assert.True(double.IsNaN(u)));
        Assert.True(r.AllUsable);
    }

    // ---- the hyperboloid grid: 12 + 12 rods on a waist circle of radius 1, tilt β(fold)

    private const int N = 12, Levels = 3;

    private static KineticMotion Hyperboloid(double from, double to, int states, LathProfile? profile, double maxStrain = 0.005)
    {
        double Beta(double f) => (from + (to - from) * f) * Math.PI / 180;
        var (p0, laths, n0) = ScissorNet.HyperboloidMechanism(N, Levels, 1, Beta(0));
        var list = Enumerable.Range(0, states).Select(k =>
        {
            double f = k / (double)(states - 1);
            var (p, _, q) = ScissorNet.HyperboloidMechanism(N, Levels, 1, Beta(f));
            return new ScissorNet.State { Fold = f, Nodes = p, Normals = q };
        }).ToList();
        return new KineticMotion(new ScissorNet(p0, laths, N, n0), list, profile == null ? null : new KineticStrain.Options { Profile = profile.Value, MaxStrain = maxStrain });
    }

    /// <summary>
    /// Distance of two neighbouring rods of a family (azimuths ±φ, φ = π/n). The half turn about the axis between them
    /// swaps the rods, so their nearest points are at +s and −s and differ by 2(0, c(sin φ + s cos φ), s sin β), c = cos β:
    /// least at s = −c² sin φ cos φ / (c² cos² φ + sin² β).
    /// </summary>
    private static double RodDistance(double beta)
    {
        double phi = Math.PI / N, c = Math.Cos(beta), b = Math.Sin(beta);
        double s = -c * c * Math.Sin(phi) * Math.Cos(phi) / (c * c * Math.Cos(phi) * Math.Cos(phi) + b * b);
        double y = c * (Math.Sin(phi) + s * Math.Cos(phi)), z = s * b;
        return 2 * Math.Sqrt(y * y + z * z);
    }

    [Fact]
    public void Hyperboloid_TheGapIsTheRodsDistance()
    {
        var m = Hyperboloid(30, 88, 30, null);
        var r = KineticEnvelope.Analyze(m);
        double worst = 0;
        for (int k = 0; k < r.Folds.Length; k++)
            worst = Math.Max(worst, Math.Abs(r.Gap[k] - (RodDistance((30 + 58 * r.Folds[k]) * Math.PI / 180))));
        _out.WriteLine($"gap against the closed form: worst {worst:E2}; {r.Gap[0]:F4} at 30° … {r.Gap.Last():F4} at 88°");
        Assert.InRange(worst, 0, 1e-9);
        Assert.All(r.LathGapFold, f => Assert.Equal(1, f));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(0.2)]
    [InlineData(0.06)]    // the inner edges overlap
    public void UprightLathsRoundABundle_MeetAtTheirInnerEdges(double radius)
    {
        // 12 upright laths h × t standing radially round a cylinder, straight up it, 2φ = 30° apart: by symmetry the
        // facing inner corners are the nearest points, 2 (R − h/2) sin φ − t cos φ apart
        const double h = 0.1, t = 0.01; double phi = Math.PI / N;
        var nodes = new List<Vec3d>(); var normals = new List<Vec3d>();
        for (int k = 0; k < N; k++)
            foreach (double z in new[] { 0.0, 1.0 })
            {
                var r = new Vec3d(Math.Cos(2 * phi * k), Math.Sin(2 * phi * k), 0);
                nodes.Add(radius * r + z * new Vec3d(0, 0, 1)); normals.Add(r);
            }
        var laths = Enumerable.Range(0, N).Select(k => new[] { 2 * k, 2 * k + 1 }).ToList();
        var net = new ScissorNet(nodes.ToArray(), laths, N, normals.ToArray());
        var state = new ScissorNet.State { Nodes = nodes.ToArray(), Normals = normals.ToArray() };
        var res = KineticEnvelope.Analyze(new KineticMotion(net, new[] { state }, new KineticStrain.Options { Profile = new LathProfile(h, t, true) }));
        double exact = 2 * (radius - 0.5 * h) * Math.Sin(phi) - t * Math.Cos(phi);
        _out.WriteLine($"R {radius}: gap {res.Gap[0]:F6}, exact {exact:F6}, centre lines less t {2 * radius * Math.Sin(phi) - t:F6}");
        if (exact > 0) Assert.All(res.LathGap, g => Assert.Equal(exact, g, 10));
        else Assert.All(res.LathGap, g => Assert.True(g < 0));
        Assert.Equal(exact > 0, res.AllUsable);
    }

    [Fact]
    public void Hyperboloid_TheUsableFoldsEndWhereTheRodsComeTooClose()
    {
        // the tilt where the rods' distance equals the clearance 0.03, by bisection of the closed form
        double lo = 60 * Math.PI / 180, hi = 89.9 * Math.PI / 180;
        for (int i = 0; i < 80; i++) { double mid = 0.5 * (lo + hi); if (RodDistance(mid) > 0.03) lo = mid; else hi = mid; }
        double exact = (lo * 180 / Math.PI - 30) / 59;
        double Error(int states)
        {
            var r = KineticEnvelope.Analyze(Hyperboloid(30, 89, states, null), new KineticEnvelope.Options { Clearance = 0.03 });
            return Math.Abs(Assert.Single(r.Usable).to - exact);
        }
        double e1 = Error(11), e2 = Error(41);
        _out.WriteLine($"rods 0.03 apart at fold {exact:F5}; error {e1:E2} with 10 steps, {e2:E2} with 40");
        Assert.InRange(e1, 0, 2e-3);
        Assert.InRange(e2, 0, 2e-4);
    }

    [Fact]
    public void Hyperboloid_ThePeakStrainAndItsFoldAreTheClosedForm_AndTheUsableFoldsStopAtTheLimit()
    {
        // a rod's normal turns by atan(s/b), b = sin β, so its twist rate between the waist and the first joint is
        // atan(s₁/b)/s₁: largest at the smallest tilt
        const double t = 0.01, limit = 0.01;
        double twist = new LathProfile(0.1, t, true).SectionProperties().TwistLength;
        double s1 = Math.Tan(Math.PI / N);
        double Util(double betaDeg) => Math.Atan(s1 / Math.Sin(betaDeg * Math.PI / 180)) / s1 * twist / Math.Sqrt(3) / limit;
        var m = Hyperboloid(70, 20, 51, new LathProfile(0.1, t, true), limit);
        var r = KineticEnvelope.Analyze(m);
        Assert.All(r.LathUtilization, u => Assert.Equal(Util(20), u, 9));
        Assert.All(r.LathFold, f => Assert.Equal(1, f));
        Assert.All(r.LathSource, s => Assert.Equal(KineticStrain.StrainSource.Twist, s));

        // MaxStrain set so that the limit falls at β = 42.4°, between two states
        var held = Hyperboloid(70, 20, 51, new LathProfile(0.1, t, true), limit * Util(42.4));
        var stretch = Assert.Single(KineticEnvelope.Analyze(held).Usable);
        Assert.Equal(0, stretch.from);
        Assert.Equal((70 - 42.4) / 50, stretch.to, 3);
    }

    [Fact]
    public void AMotionThatPassesALimitTwice_HasTwoUsableStretches()
    {
        // 60° → 5° → 60°: the lattice locks in the middle
        var there = LatticeMotion(60, 5, 56, new LathProfile(0.2, 0.05, false));
        var back = LatticeMotion(5, 60, 56, new LathProfile(0.2, 0.05, false));
        var m = KineticMotion.Sequence(there.Net, there.Strain, ("close", there.States), ("open", back.States));
        var r = KineticEnvelope.Analyze(m);
        Assert.Equal(2, r.Usable.Count);
        double f = (60 - Math.Asin(0.2) * 180 / Math.PI) / 55;
        Assert.Equal(-1, r.Usable[0].from); Assert.Equal(-1 + f, r.Usable[0].to, 4);
        Assert.Equal(1 - f, r.Usable[1].from, 4); Assert.Equal(1, r.Usable[1].to);
        // wide enough, the two stages are one stretch
        var free = KineticEnvelope.Analyze(KineticMotion.Sequence(there.Net, null, ("close", there.States), ("open", back.States)));
        var all = Assert.Single(free.Usable);
        Assert.Equal((-1.0, 1.0), all);
        Assert.True(free.AllUsable);
    }

    [Fact]
    public void ARange_ReadsOnlyThatPart_WithItsEndsBetweenStates()
    {
        var m = Hyperboloid(70, 20, 11, new LathProfile(0.1, 0.01, true));
        var r = KineticEnvelope.Analyze(m, new KineticEnvelope.Options { From = 0.55, To = 0.25 });   // either way round
        Assert.Equal(new[] { 0.25, 0.3, 0.4, 0.5, 0.55 }, r.Folds.Select(f => Math.Round(f, 12)));
        Assert.All(r.LathFold, f => Assert.Equal(0.55, f, 12));
        var point = KineticEnvelope.Analyze(m, new KineticEnvelope.Options { From = 0.5, To = 0.5 });
        Assert.Single(point.Folds);
        var outside = KineticEnvelope.Analyze(m, new KineticEnvelope.Options { From = 3, To = 4 });
        Assert.Equal(new[] { 1.0 }, outside.Folds);
    }

    [Fact]
    public void MatchesTheStrainEnvelope_AndCanBeCancelled()
    {
        var m = Hyperboloid(30, 60, 6, new LathProfile(0.1, 0.01, true));
        var env = KineticStrain.Envelope(m.States.Select(s => KineticStrain.Analyze(m.Net, s, m.Strain)).ToList());
        var r = KineticEnvelope.Analyze(m);
        Assert.Equal(env.LathUtilization, r.LathUtilization);
        Assert.Equal(env.GoverningLath, r.WorstLath);
        int asked = 0;
        var cut = KineticEnvelope.Analyze(m, new KineticEnvelope.Options { Cancel = () => ++asked > 2 });
        Assert.True(cut.Cancelled); Assert.False(cut.AllUsable); Assert.Equal(2, cut.Folds.Length);
    }

    [Fact]
    public void LathsThatShareANode_AreNotCompared()
    {
        // two A laths from one node, crossed by one B lath: nothing to compare, and nothing blocks the motion
        var nodes = new[] { new Vec3d(0, 0, 0), new Vec3d(1, 1, 0), new Vec3d(1, -1, 0) };
        var net = new ScissorNet(nodes, new[] { new[] { 0, 1 }, new[] { 0, 2 }, new[] { 1, 2 } }, 2, Enumerable.Repeat(new Vec3d(0, 0, 1), 3).ToArray());
        var state = new ScissorNet.State { Fold = 0, Nodes = nodes, Normals = net.Normals };
        var r = KineticEnvelope.Analyze(new KineticMotion(net, new[] { state }, new KineticStrain.Options()));
        Assert.All(r.LathGap, g => Assert.True(double.IsPositiveInfinity(g)));
        Assert.Equal(-1, r.TightestLath);
        Assert.True(r.AllUsable);
    }
}
