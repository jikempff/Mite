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
/// Drive forces along a motion against closed forms. The hyperboloid mechanism (n rods per family, radius ρ,
/// tilt β) is exact: between joints at s_i, s_{i+1} a rod's normal turns by Δθ = atan(s_{i+1}/b) − atan(s_i/b),
/// b = ρ sin β, so Π(β) = 2n Σ ½GJ Δθ²/l; the top ring's diameter is 2 cos β √(ρ² + s_top²); standing on its
/// bottom ring the centre of gravity is at s_top sin β. Every force below is a quotient of their β-derivatives.
/// </summary>
public class KineticDriveTests
{
    private const int N = 12, Levels = 2;
    private const double Rho = 1.0, G = 0.7e9;
    private const int Rows = 2 * Levels + 1;
    private const int Top0 = 2 * Levels, TopOpp = N / 2 * Rows + 2 * Levels;
    private static readonly double STop = Rho * Math.Tan(Math.PI * Levels / N);
    private readonly ITestOutputHelper _out;
    public KineticDriveTests(ITestOutputHelper o) => _out = o;

    private static double Rad(double d) => d * Math.PI / 180;
    private static LathProfile Rod => LathProfile.Round(0.02);
    private static KineticStrain.Options Elastic(double density = 0, double unit = 1) =>
        new KineticStrain.Options { Profile = Rod, YoungsModulus = 11e9, ShearModulus = G, Density = density, UnitScale = unit };

    /// <summary>dΠ/dβ of the whole grid.</summary>
    private static double EnergySlope(double beta)
    {
        double b = Rho * Math.Sin(beta), J = Rod.SectionProperties().J, sum = 0;
        for (int m = -Levels; m < Levels; m++)
        {
            double s0 = Rho * Math.Tan(Math.PI * m / N), s1 = Rho * Math.Tan(Math.PI * (m + 1) / N);
            double turn = Math.Atan(s1 / b) - Math.Atan(s0 / b);
            double dTurn = -s1 / (b * b + s1 * s1) + s0 / (b * b + s0 * s0);
            sum += G * J * turn / (s1 - s0) * dTurn * Rho * Math.Cos(beta);
        }
        return 2 * N * sum;
    }
    private static double DiameterSlope(double beta) => -2 * Math.Sin(beta) * Math.Sqrt(Rho * Rho + STop * STop);
    private static double Weight(double density) => density * Rod.SectionProperties().Area * 9.81 * 2 * N * 2 * STop;

    /// <summary>The exact motion, standing on its bottom ring, scaled by <paramref name="size"/> model units per metre.</summary>
    private static (ScissorNet net, List<ScissorNet.State> states) Motion(double from, double to, int steps, double size = 1)
    {
        ScissorNet.State At(double t)
        {
            double beta = Rad(from + t * (to - from));
            var (p, _, nn) = ScissorNet.HyperboloidMechanism(N, Levels, Rho, beta);
            var up = new Vec3d(0, 0, STop * Math.Sin(beta));
            return new ScissorNet.State { Fold = t, Nodes = p.Select(v => size * (v + up)).ToArray(), Normals = nn, Converged = true };
        }
        var states = Enumerable.Range(0, steps + 1).Select(k => At((double)k / steps)).ToList();
        var (_, laths, _) = ScissorNet.HyperboloidMechanism(N, Levels, Rho, Rad(from));
        return (new ScissorNet(states[0].Nodes, laths, N, states[0].Normals), states);
    }
    private static ScissorNet.Options TopCable => new ScissorNet.Options { Cables = new[] { (Top0, TopOpp) } };
    private static KineticDrive.Result Drive(ScissorNet net, List<ScissorNet.State> states, ScissorNet.Options opt, double density = 0, double unit = 1) =>
        KineticDrive.Analyze(net, states, states.Select(s => KineticStrain.Analyze(net, s, Elastic(density, unit))).ToList(), opt, unit);

    private static double WorstCableError(int steps)
    {
        var (net, states) = Motion(65, 30, steps);          // laid down: the twist grows, the ring opens
        var r = Drive(net, states, TopCable);
        double worst = 0;
        for (int k = 0; k <= steps; k++)
        {
            double beta = Rad(65 - 35.0 * k / steps), exact = -EnergySlope(beta) / DiameterSlope(beta);   // T = −dΠ/dL
            worst = Math.Max(worst, Math.Abs(r.CableTension[k][0] / exact - 1));
        }
        return worst;
    }

    [Fact]
    public void CableTension_IsTheClosedForm_WithSecondOrderError()
    {
        double e10 = WorstCableError(10), e20 = WorstCableError(20), e40 = WorstCableError(40);
        _out.WriteLine($"relative error 10/20/40 steps: {e10:E2} {e20:E2} {e40:E2}");
        Assert.InRange(e40, 0, 2e-3);
        Assert.InRange(e10 / e20, 3, 5.5);
        Assert.InRange(e20 / e40, 3, 5.5);

        var (net, states) = Motion(65, 30, 20);
        var r = Drive(net, states, TopCable);
        Assert.Equal(KineticDrive.DriveKind.Force, r.Kind);
        // the ring is pushed open against the twist: the net resists, and a cable that is paid out cannot push
        Assert.All(r.Force, f => Assert.True(f > 0));
        Assert.Equal(states.Count, r.SlackStates);
        Assert.Equal(20, r.MaxPushState);
        Assert.Equal(-1, r.MaxHoldState);
        // the work is the energy difference, whatever the steps
        var e = states.Select(s => KineticStrain.Analyze(net, s, Elastic()).StrainEnergy).ToArray();
        Assert.Equal(e[20] - e[0], r.Work[20], 12);
        double stroke = 2 * Math.Sqrt(Rho * Rho + STop * STop) * (Math.Cos(Rad(30)) - Math.Cos(Rad(65)));
        Assert.Equal(stroke, r.Stroke[20], 12);
    }

    [Fact]
    public void TheSameMotionBackwards_NeedsTheOppositeForce_AndTheSameCableTension()
    {
        var (net, down) = Motion(65, 30, 20);
        var (netUp, up) = Motion(30, 65, 20);
        var a = Drive(net, down, TopCable); var b = Drive(netUp, up, TopCable);
        for (int k = 0; k <= 20; k++)
        {
            Assert.Equal(a.Force[k], -b.Force[20 - k], 9);
            Assert.Equal(a.CableTension[k][0], b.CableTension[20 - k][0] * 1.0, 9);
        }
    }

    [Fact]
    public void SelfWeight_PutsAStableBalance_WhereTheClosedFormHasIt()
    {
        // choose the density whose weight balances the twist at β = 45°: Π'(β) + W s_top cos β = 0
        double unitWeight = Weight(1.0), density = -EnergySlope(Rad(45)) / (unitWeight * STop * Math.Cos(Rad(45)));
        foreach (var (steps, tol) in new[] { (12, 0.02), (48, 0.0015) })
        {
            var (net, states) = Motion(30, 70, steps);
            var r = Drive(net, states, TopCable, density);
            var b = Assert.Single(r.Balances);
            _out.WriteLine($"{steps} steps: density {density:0}, balance at fold {b.Fold:0.00000}, exact 0.375");
            Assert.True(b.Stable);
            Assert.InRange(b.Fold, 0.375 - tol, 0.375 + tol);
            // opening: the net runs ahead up to the balance (the cable slack), then its weight has to be lifted
            Assert.True(r.Force[0] < 0 && r.CableTension[0][0] < 0);
            Assert.True(r.Force[steps] > 0 && r.CableTension[steps][0] > 0);
            Assert.Equal(r.CableTension.Count(t => t[0] < 0), r.SlackStates);
            // the least-energy state is the solved state nearest to it
            int natural = KineticStrain.NaturalState(states.Select(s => KineticStrain.Analyze(net, s, Elastic(density))).ToList());
            Assert.InRange(Math.Abs(states[natural].Fold - b.Fold), 0, 1.0 / steps);
        }
    }

    [Fact]
    public void AnEnergyMaximum_IsAnUnstableBalance()
    {
        // only two entries matter to the balance: the energies and a driver that moves steadily
        var net = new ScissorNet(new[] { new Vec3d(0, 0, 0), new Vec3d(1, 0, 0), new Vec3d(2, 0, 0) }, new[] { new[] { 0, 1, 2 } }, 1);
        var states = Enumerable.Range(0, 11).Select(k => new ScissorNet.State
        {
            Fold = k / 10.0, Nodes = new[] { new Vec3d(0, 0, 0), new Vec3d(1, 0, 0), new Vec3d(2 - k / 10.0, 0, 0) }, Normals = net.Normals,
        }).ToList();
        // E = 5 − 20 (t − 0.37)² J: a parabola, so the differences are exact; T = dE/dt over 1 m of cable
        var elastic = states.Select(s => new KineticStrain.StateResult { Fold = s.Fold, Potential = 5 - 20 * Math.Pow(s.Fold - 0.37, 2) }).ToList();
        var r = KineticDrive.Analyze(net, states, elastic, new ScissorNet.Options { Cables = new[] { (0, 2) } });
        for (int k = 0; k <= 10; k++) Assert.Equal(-40 * (k / 10.0 - 0.37), r.Force[k], 9);
        var b = Assert.Single(r.Balances);
        Assert.False(b.Stable);
        Assert.Equal(0.37, b.Fold, 9);
        Assert.Equal(14.8, r.MaxPush, 9); Assert.Equal(0, r.MaxPushState);
        Assert.Equal(25.2, r.MaxHold, 9); Assert.Equal(10, r.MaxHoldState);
        Assert.Equal(7, r.SlackStates);
    }

    [Fact]
    public void LiftingTheWholeNet_TakesItsWeight_InAnyModelUnit()
    {
        const double density = 500;
        foreach (double size in new[] { 1.0, 1000.0 })      // metres, millimetres
        {
            var (net, rest) = Motion(40, 41, 1, size);
            var states = Enumerable.Range(0, 5).Select(k => new ScissorNet.State
            {
                Fold = k / 4.0, Normals = rest[0].Normals, Nodes = rest[0].Nodes.Select(p => p + new Vec3d(0, 0, size * 0.3 * k / 4)).ToArray(),
            }).ToList();
            var opt = new ScissorNet.Options { Driven = Enumerable.Range(0, net.Nodes.Length).ToArray(), TargetsAt = t => net.Nodes };
            var profile = LathProfile.Round(0.02 * size);
            var elastic = states.Select(s => KineticStrain.Analyze(net, s, new KineticStrain.Options { Profile = profile, ShearModulus = G, Density = density, UnitScale = 1 / size })).ToList();
            var r = KineticDrive.Analyze(net, states, elastic, opt, 1 / size);
            foreach (double f in r.Force) Assert.InRange(f * net.Nodes.Length / Weight(density), 1 - 1e-9, 1 + 1e-9);
            Assert.InRange(r.Work[4] / (Weight(density) * 0.3), 1 - 1e-9, 1 + 1e-9);
        }
    }

    [Fact]
    public void AMotorAtAWaistScissor_NeedsTheClosedFormMoment()
    {
        // the waist scissor opens by 2β: M = Π'(β) / 2; two motors share it
        var (net, states) = Motion(20, 40, 40);
        foreach (var joints in new[] { new[] { Levels }, new[] { Levels, 6 * Rows + Levels } })
        {
            var opt = new ScissorNet.Options { Scissors = joints, ScissorAnglesAt = t => new double[joints.Length] };
            var r = Drive(net, states, opt);
            Assert.Equal(KineticDrive.DriveKind.Moment, r.Kind);
            Assert.InRange(r.Stroke[40], joints.Length * 2 * Rad(20) - 1e-9, joints.Length * 2 * Rad(20) + 1e-9);
            for (int k = 0; k <= 40; k++)
                Assert.InRange(r.Force[k] / (EnergySlope(Rad(20 + 20.0 * k / 40)) / 2 / joints.Length), 1 - 2e-3, 1 + 2e-3);
        }
    }

    [Fact]
    public void ThreeCablesOfOneSymmetry_ShareTheForce_AndTheSolvedMotionGivesTheSame()
    {
        double L(double t) => 2 * Math.Cos(Rad(65 - 35 * t)) * Math.Sqrt(Rho * Rho + STop * STop);
        var (nodes, laths, normals) = ScissorNet.HyperboloidMechanism(N, Levels, Rho, Rad(65));
        var net = new ScissorNet(nodes, laths, N, normals);
        (int, int)[] Cables(int count) => Enumerable.Range(0, count).Select(i => (2 * i * Rows + 2 * Levels, (2 * i + N / 2) * Rows + 2 * Levels)).ToArray();
        KineticDrive.Result Solved(int count)
        {
            var opt = new ScissorNet.Options
            {
                Fixed = new[] { Levels }, Cables = Cables(count), CableLengthsAt = t => Enumerable.Repeat(L(t), count).ToArray(), Steps = 20, Tolerance = 1e-11,
            };
            var m = net.Solve(opt);
            return KineticDrive.Analyze(net, m.States, KineticStrain.Analyze(net, m, Elastic()), opt);
        }
        var one = Solved(1); var three = Solved(3);
        double worst = 0;
        for (int k = 0; k <= 20; k++)
        {
            double beta = Rad(65 - 35.0 * k / 20), exact = EnergySlope(beta) / DiameterSlope(beta);
            worst = Math.Max(worst, Math.Abs(one.Force[k] / exact - 1));
            Assert.InRange(three.Force[k] / one.Force[k], 1.0 / 3 - 1e-6, 1.0 / 3 + 1e-6);
        }
        _out.WriteLine($"solved motion, 20 steps: worst relative error {worst:E2}, force {one.Force[0]:G4} … {one.Force[20]:G4} N");
        Assert.InRange(worst, 0, 1e-2);
    }

    [Fact]
    public void ARigidMechanism_AStandingDriver_AndMixedDrives_AreSaidPlainly()
    {
        var (net, states) = Motion(30, 60, 6);
        // nothing driven
        var none = Drive(net, states, new ScissorNet.Options());
        Assert.Equal(KineticDrive.DriveKind.None, none.Kind);
        Assert.All(none.Force, f => Assert.True(double.IsNaN(f)));
        // a cable along a rod keeps its length: it does no work and has no reading
        var still = Drive(net, states, new ScissorNet.Options { Cables = new[] { (0, 2) } });
        Assert.Equal(KineticDrive.DriveKind.None, still.Kind);
        // lengths and angles together: the work only
        var mixed = Drive(net, states, new ScissorNet.Options { Cables = new[] { (Top0, TopOpp) }, Scissors = new[] { Levels }, ScissorAnglesAt = t => new double[1] });
        Assert.Equal(KineticDrive.DriveKind.Mixed, mixed.Kind);
        Assert.All(mixed.Force, f => Assert.True(double.IsNaN(f)));
        Assert.True(mixed.Work[6] < 0);
        // flat energy: zero force, no balance
        var flat = states.Select(s => new KineticStrain.StateResult { Fold = s.Fold }).ToList();
        var rigid = KineticDrive.Analyze(net, states, flat, TopCable);
        Assert.False(rigid.HasEnergy);
        Assert.All(rigid.Force, f => Assert.Equal(0, f));
        Assert.Empty(rigid.Balances);
        Assert.Equal(0, rigid.SlackStates);
        Assert.Throws<ArgumentException>(() => KineticDrive.Analyze(net, states, flat.Take(3).ToList(), TopCable));
    }
}
