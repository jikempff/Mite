using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Curvature;
using Mite.Core.Fabrication;
using Mite.Core.Geometry;
using Mite.Core.Gridshells;
using Mite.Core.Kinetics;
using Xunit;
using Xunit.Abstractions;

namespace Mite.Tests;

/// <summary>
/// The assembly sequence as one motion (<see cref="KineticMotion.Sequence"/>):
/// stages solved one after the other on the same net lie end to end on one
/// fold axis with the last stage at 0 … 1 — a press before a deployment reads
/// at −1 … 0, the deployment at 0 … 1 as it always did — and every fold knows
/// its stage. Exact reference: two runs of the doubly ruled hyperboloid
/// mechanism (β 20° → 40°, then 40° → 70°), whose states are the closed form.
/// Measured: the 3-fold Enneper web pressed flat and deployed back to its own
/// crossing angles, read at the design, the flat kit and the deployed web.
/// </summary>
public class KineticMotionSequenceTests
{
    private const int N = 12, Levels = 2;
    private const double Rho = 1.0;
    private readonly ITestOutputHelper _out;
    public KineticMotionSequenceTests(ITestOutputHelper output) => _out = output;

    private static ScissorNet.State Exact(double betaDeg, double fold)
    {
        var (p, _, q) = ScissorNet.HyperboloidMechanism(N, Levels, Rho, betaDeg * Math.PI / 180);
        return new ScissorNet.State { Fold = fold, Nodes = p, Normals = q, Converged = true };
    }

    /// <summary>States of a run with β linear in the fold, folds 0 … <paramref name="toFold"/>.</summary>
    private static List<ScissorNet.State> Run(double beta0, double beta1, int states, double toFold = 1.0)
        => Enumerable.Range(0, states).Select(k => { double f = toFold * k / (states - 1); return Exact(beta0 + (beta1 - beta0) * f / toFold, f); }).ToList();

    private static ScissorNet Net() { var (n, l, nm) = ScissorNet.HyperboloidMechanism(N, Levels, Rho, 20 * Math.PI / 180); return new ScissorNet(n, l, N, nm); }
    private static double MaxError(ScissorNet.State s, ScissorNet.State truth) => s.Nodes.Zip(truth.Nodes, (a, b) => (a - b).Length).Max();

    [Fact]
    public void TwoStages_LieEndToEnd_WithTheLastAtZeroToOne()
    {
        var press = Run(20, 40, 5);           // folds 0, .25, .5, .75, 1
        var deploy = Run(40, 70, 4);          // folds 0, 1/3, 2/3, 1
        var m = KineticMotion.Sequence(Net(), null, ("press", press), ("deployment", deploy));
        Assert.Equal(2, m.Stages.Count);
        Assert.Equal(9, m.States.Count);
        var s0 = m.Stages[0]; var s1 = m.Stages[1];
        Assert.Equal("press", s0.Name); Assert.Equal(-1, s0.FirstFold, 12); Assert.Equal(0, s0.LastFold, 12); Assert.Equal(0, s0.FirstState); Assert.Equal(4, s0.LastState); Assert.Equal(5, s0.StateCount);
        Assert.Equal("deployment", s1.Name); Assert.Equal(0, s1.FirstFold, 12); Assert.Equal(1, s1.LastFold, 12); Assert.Equal(5, s1.FirstState); Assert.Equal(8, s1.LastState);
        Assert.Equal(-1, m.FirstFold, 12); Assert.Equal(1, m.LastFold, 12);
        var expected = new[] { -1, -0.75, -0.5, -0.25, 0, 0, 1.0 / 3, 2.0 / 3, 1 };
        for (int k = 0; k < 9; k++) Assert.Equal(expected[k], m.States[k].Fold, 12);
        // the originals keep their own folds
        Assert.Equal(new[] { 0, 0.25, 0.5, 0.75, 1 }, press.Select(s => s.Fold).ToArray());
        Assert.Equal(0, deploy[0].Fold);
        // every solved state is read exactly where it was put
        Assert.InRange(MaxError(m.At(-1), Exact(20, 0)), 0, 1e-12);
        Assert.InRange(MaxError(m.At(-0.5), Exact(30, 0)), 0, 1e-12);
        Assert.InRange(MaxError(m.At(2.0 / 3), Exact(60, 0)), 0, 1e-12);
        Assert.InRange(MaxError(m.At(1), Exact(70, 0)), 0, 1e-12);
        // where the stages meet, the later state is read (the one that starts the next stage)
        m.At(0, out int bracket, out double t);
        Assert.Equal(5, bracket); Assert.Equal(0, t);
        Assert.Equal("deployment", m.StageAt(0).Name);
        Assert.Equal("press", m.StageAt(-1e-9).Name);
        Assert.Equal("press", m.StageAt(-1).Name);
        Assert.Equal("deployment", m.StageAt(1).Name);
        Assert.Equal("press", m.StageAt(-5).Name);        // clamped
        Assert.Equal("deployment", m.StageAt(5).Name);
        Assert.Equal("deployment", m.StageAt(double.NaN).Name);
        // fractions within a stage
        Assert.Equal(0.75, s0.Fraction(-0.25), 12); Assert.Equal(0, s0.Fraction(-1), 12); Assert.Equal(1, s0.Fraction(0.3), 12);
        Assert.Equal(0.5, s1.Fraction(0.5), 12);
        // between states within a stage: the chord, bracketed inside that stage
        var mid = m.At(-0.125, out bracket, out t);
        Assert.Equal(3, bracket); Assert.Equal(0.5, t, 9);
        Assert.InRange(MaxError(mid, Exact(37.5, 0)), 1e-9, 1e-2);
        Assert.InRange(m.SpacingDrift(mid), 0, 1e-3);
        // a reading just below the boundary interpolates the press towards its own last state, not towards the deployment's
        var below = m.At(-1e-6, out bracket, out _);
        Assert.Equal(3, bracket);
        Assert.InRange(MaxError(below, Exact(40, 0)), 0, 1e-4);
    }

    [Fact]
    public void PartialRuns_KeepTheirOwnFoldSpacing_AndThreeStagesStack()
    {
        var a = Run(20, 32, 4, 0.6);          // 0 … 0.6
        var b = Run(32, 50, 3, 1.0);          // 0 … 1
        var c = Run(50, 56, 3, 0.4);          // 0 … 0.4
        var m = KineticMotion.Sequence(Net(), null, ("a", a), ("b", b), ("c", c));
        Assert.Equal(3, m.Stages.Count);
        Assert.Equal(-1.6, m.Stages[0].FirstFold, 12); Assert.Equal(-1, m.Stages[0].LastFold, 12);
        Assert.Equal(-1, m.Stages[1].FirstFold, 12); Assert.Equal(0, m.Stages[1].LastFold, 12);
        Assert.Equal(0, m.Stages[2].FirstFold, 12); Assert.Equal(0.4, m.Stages[2].LastFold, 12);
        Assert.Equal(-1.4, m.States[1].Fold, 12);   // a's second state, 0.2 after its first
        Assert.Equal(0.2, m.States[8].Fold, 12);
        Assert.Equal("b", m.StageAt(-0.5).Name); Assert.Equal("a", m.StageAt(-1.2).Name); Assert.Equal("c", m.StageAt(0.1).Name);
        Assert.Equal("b", m.StageAt(-1).Name);    // the meeting fold belongs to the stage that starts there
        Assert.Equal(10, m.States.Count);
        // the plain constructor is a one-stage motion named "motion"
        var plain = new KineticMotion(Net(), b);
        Assert.Single(plain.Stages);
        Assert.Equal("motion", plain.Stages[0].Name);
        Assert.Equal(0, plain.Stages[0].FirstFold); Assert.Equal(1, plain.Stages[0].LastFold); Assert.Equal(2, plain.Stages[0].LastState);
        Assert.Same(plain.Stages[0], plain.StageAt(0.5));
        // a stage of one state has a zero span: it sits where the next stage starts, which is read there
        var one = new List<ScissorNet.State> { Exact(50, 0) };
        var m1 = KineticMotion.Sequence(Net(), null, ("one", one), ("b", b));
        Assert.Equal(0, m1.Stages[0].FirstFold, 12); Assert.Equal(0, m1.Stages[0].LastFold, 12);
        Assert.Equal(1, m1.Stages[0].Fraction(0));
        Assert.Equal("b", m1.StageAt(-1.5).Name); Assert.Equal("b", m1.StageAt(0).Name);
        Assert.Equal(4, m1.States.Count); Assert.Equal(0, m1.FirstFold);
    }

    [Fact]
    public void BadSequences_AreRefused()
    {
        var net = Net();
        var ok = (IReadOnlyList<ScissorNet.State>)Run(20, 40, 3);
        Assert.Throws<ArgumentException>(() => KineticMotion.Sequence(net, null));
        Assert.Throws<ArgumentException>(() => KineticMotion.Sequence(net, null, ("a", ok), ("empty", new List<ScissorNet.State>())));
        Assert.Throws<ArgumentException>(() => KineticMotion.Sequence(net, null, ("back", Run(20, 40, 3).AsEnumerable().Reverse().ToList())));
        Assert.Throws<ArgumentNullException>(() => KineticMotion.Sequence(null!, null, ("a", ok)));
        // a state of another net (wrong node count) is refused by both constructors
        var (n3, l3, m3) = ScissorNet.HyperboloidMechanism(N, Levels + 1, Rho, 0.5);
        var other = new ScissorNet(n3, l3, N, m3);
        Assert.Throws<ArgumentException>(() => KineticMotion.Sequence(other, null, ("a", ok)));
        Assert.Throws<ArgumentException>(() => new KineticMotion(other, ok));
    }

    [Fact]
    public void TheFlatKitAssembly_PressThenDeployment_ReadsDesignKitAndWebOnOneAxis()
    {
        // the 3-fold Enneper web pressed flat (the press) and deployed to its own crossing angles (the deployment)
        var mesh = AnalyticShapes.Build("enneper3", 3, 0.9, 0, 48).ToTriangulated();
        var pc = PrincipalCurvature.Compute(mesh, 2);
        var w = AsymptoticWeb.Build(mesh, pc, -1, new AsymptoticWeb.Options());
        var topo = NetTopology.Build(w.A, w.B, NetIntersections.FindAll(w.A, w.B, 0));
        var proj = new MeshProjection(mesh);
        var design = ScissorNet.FromTopology(topo, w.A.Count + w.B.Count, w.A.Count, 0, q => proj.ClosestPoint(q, proj.NearestVertexGlobal(q)).SmoothNormal);
        int centre = design.NearestNode(w.Seed);
        var up = new Vec3d(0, 0, 1);
        double h = design.Scale;
        var designAngles = design.RestCrossingAngles();
        var pressOpt = new ScissorNet.Options { Fairness = 0.3, Steps = 8, MaxIterations = 60 };
        design.PressFlat(pressOpt, centre, up);
        var press = design.Solve(pressOpt);
        var flat = design.AtState(press.Last);
        var depOpt = new ScissorNet.Options { Fairness = 0.3, Steps = 10, MaxIterations = 80 };
        var depNet = flat.DeployFromFlat(depOpt, centre, up, v => designAngles[v], 0.5, out var mode);
        Assert.NotNull(mode);
        var dep = depNet.Solve(depOpt);
        var strain = new KineticStrain.Options { Profile = new Mite.Core.Fabrication.LathProfile(0.08, 0.012, true), MaxStrain = 0.005 };
        var m = KineticMotion.Sequence(depNet, strain, ("press", press.States), ("deployment", dep.States));

        Assert.Equal(2, m.Stages.Count);
        Assert.Equal(press.States.Count + dep.States.Count, m.States.Count);
        Assert.Equal(-1, m.FirstFold, 12); Assert.Equal(1, m.LastFold, 12);
        double zc = design.Nodes[centre].Z;
        double Height(ScissorNet.State s) => s.Nodes.Max(p => Math.Abs(p.Z - zc));
        double RmsTo(ScissorNet.State s, Vec3d[] truth) => Math.Sqrt(s.Nodes.Zip(truth, (a, b) => (a - b).LengthSquared).Average());
        // −1: the design, settled onto the hinge constraints (a well-traced web moves by well under a spacing)
        var atDesign = m.At(-1);
        Assert.Equal("press", m.StageAt(-1).Name);
        Assert.InRange(RmsTo(atDesign, design.Nodes), 0, 0.05 * h);
        Assert.InRange(Height(atDesign) / Height(new ScissorNet.State { Nodes = design.Nodes }), 0.95, 1.05);
        // just below 0: the kit as pressed, flat on the table
        var kit = m.At(-1e-9, out int bk, out double tk);
        Assert.Equal(m.Stages[0].LastState - 1, bk);
        Assert.InRange(Height(kit), 0, 1e-3 * h);
        // 0: the deployment's first state — the kit settled on the table after its kick along the softest mode (Kick 0.5):
        // on the pressed kit the kick stays (0.5 × spacing), on an exactly flat one the settle takes it out again
        var kicked = m.At(0, out int b0, out double t0);
        Assert.Equal(m.Stages[1].FirstState, b0); Assert.Equal(0, t0);
        Assert.Equal("deployment", m.StageAt(0).Name);
        Assert.InRange(Height(kicked), 0, 1.5 * h);
        // 1: the web, back within a tenth of the spacing (pairwise distances) of the design
        var web = m.At(1);
        double pairwise = 0; int cnt = 0;
        for (int i = 0; i < web.Nodes.Length; i += 7) for (int j = i + 1; j < web.Nodes.Length; j += 7) { double d = (web.Nodes[i] - web.Nodes[j]).Length - (design.Nodes[i] - design.Nodes[j]).Length; pairwise += d * d; cnt++; }
        pairwise = Math.Sqrt(pairwise / cnt);
        Assert.InRange(pairwise, 0, 0.1 * h);
        // the press stage is read backwards for the deployment from the flat grid: heights fall monotonically to the table
        double prev = double.MaxValue;
        for (double f = -1; f <= 0; f += 0.125)
        {
            double hh = Height(m.At(f - 1e-12 < -1 ? -1 : f == 0 ? -1e-9 : f));
            Assert.True(hh <= prev + 1e-6 * h, $"the press should flatten monotonically: {hh:E2} after {prev:E2} at fold {f}");
            prev = hh;
        }
        // readings between solved states of both stages are chords with a small spacing drift
        double worst = 0;
        foreach (double f in new[] { -0.9, -0.55, -0.3, -0.05, 0.05, 0.35, 0.65, 0.95 })
        {
            var s = m.At(f, out _, out double t);
            Assert.True(t > 0, $"fold {f} should fall between states");
            worst = Math.Max(worst, m.SpacingDrift(s));
        }
        Assert.InRange(worst, 0, 2e-2);
        // the elastic reading runs on every stage with the one section
        var eDesign = KineticStrain.Analyze(m.Net, atDesign, m.Strain);
        var eKit = KineticStrain.Analyze(m.Net, kit, m.Strain);
        Assert.True(eDesign.MaxUtilization > 0 && eKit.MaxUtilization >= 0);
        _out.WriteLine($"press {press.States.Count} states, deployment {dep.States.Count}; design rms {RmsTo(atDesign, design.Nodes) / h:E2} h, kit height {Height(kit) / h:E2} h, kicked {Height(kicked) / h:F3} h, web pairwise rms {pairwise / h:F4} h, interpolation drift {worst:E2}; utilization design {eDesign.MaxUtilization:F2}, kit {eKit.MaxUtilization:F2}");
    }
}
