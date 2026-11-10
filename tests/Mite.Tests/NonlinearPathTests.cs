using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Analysis;
using Mite.Core.Fabrication;
using Mite.Core.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace Mite.Tests;

/// <summary>
/// The geometrically nonlinear path (<see cref="FrameAnalysis.TracePath(Mite.Core.Geometry.MeshData, IReadOnlyList{Vec3d[]}, IReadOnlyList{Vec3d}?, IReadOnlyList{Vec3d}?, LathProfile, Vec3d, FrameAnalysis.Options?, FrameAnalysis.PathOptions?)"/>)
/// against exact solutions: the cantilever elastica under a dead tip load
/// (ψ″ = −α cos ψ, ψ(0) = 0, ψ′(1) = 0 — Frisch-Fay 1962, Flexible Bars;
/// McComb 1985, NASA TM 86442, Tables 1–2: α = 3.405 at a 60° tip slope,
/// tip at (0.716, 0.630) L); the snap-through of a shallow two-bar frame
/// (clamped feet, hinged crown) against the planar extensible elastica of
/// each bar solved by shooting (Reissner's rod: x′ = (1 + ε) cos θ, y′ =
/// (1 + ε) sin θ, EI θ′ = M, ε = N/EA), traced through the limit point and
/// the flat state into the inverted shape; and Timoshenko's amplification
/// a / (1 − P/P_cr) of a column's first-mode imperfection (Timoshenko &amp;
/// Gere 1961 §1.11), with P_cr the linear buckling factor of the same model,
/// which also checks that the imperfection is the mode the linear solve found.
/// </summary>
public class NonlinearPathTests
{
    private readonly ITestOutputHelper _out;
    public NonlinearPathTests(ITestOutputHelper output) { _out = output; }

    const double E = 11e9;

    // ---- exact references ----------------------------------------------------------

    /// <summary>
    /// The cantilever elastica under a dead transverse tip load, load
    /// parameter α = P L² / EI: ψ″ = −α cos ψ with ψ(0) = 0 at the clamp and
    /// ψ′(1) = 0 at the free tip (no moment), ψ measured towards the load.
    /// Shooting on the tip slope ψ₀ with ψ′(0) = √(2α sin ψ₀) (the first
    /// integral), RK4 on 8000 steps. Returns the tip (x, y)/L and ψ₀.
    /// </summary>
    static (double X, double Y, double Psi0) CantileverElastica(double alpha)
    {
        (double X, double Y, double Dpsi) Shoot(double psi0)
        {
            int n = 8000; double h = 1.0 / n;
            double psi = 0, dpsi = Math.Sqrt(2 * alpha * Math.Sin(psi0)), x = 0, y = 0;
            for (int i = 0; i < n; i++)
            {
                // state (ψ, ψ′, x, y)
                double k1p = dpsi, k1d = -alpha * Math.Cos(psi), k1x = Math.Cos(psi), k1y = Math.Sin(psi);
                double p2 = psi + 0.5 * h * k1p, d2 = dpsi + 0.5 * h * k1d;
                double k2p = d2, k2d = -alpha * Math.Cos(p2), k2x = Math.Cos(p2), k2y = Math.Sin(p2);
                double p3 = psi + 0.5 * h * k2p, d3 = dpsi + 0.5 * h * k2d;
                double k3p = d3, k3d = -alpha * Math.Cos(p3), k3x = Math.Cos(p3), k3y = Math.Sin(p3);
                double p4 = psi + h * k3p, d4 = dpsi + h * k3d;
                double k4p = d4, k4d = -alpha * Math.Cos(p4), k4x = Math.Cos(p4), k4y = Math.Sin(p4);
                psi += h / 6 * (k1p + 2 * k2p + 2 * k3p + k4p);
                dpsi += h / 6 * (k1d + 2 * k2d + 2 * k3d + k4d);
                x += h / 6 * (k1x + 2 * k2x + 2 * k3x + k4x);
                y += h / 6 * (k1y + 2 * k2y + 2 * k3y + k4y);
            }
            return (x, y, dpsi);
        }
        double lo = 1e-9, hi = Math.PI / 2 - 1e-9;
        for (int it = 0; it < 200; it++)
        {
            double mid = 0.5 * (lo + hi);
            if (Shoot(mid).Dpsi > 0) hi = mid; else lo = mid;
        }
        double psi0 = 0.5 * (lo + hi);
        var r = Shoot(psi0);
        return (r.X, r.Y, psi0);
    }

    /// <summary>
    /// The symmetric two-bar frame: bars of reference length L₀ = √(a² + h²)
    /// from the clamped feet (±a, 0) to the hinged crown (0, h), the crown
    /// pushed down by w. Each bar is a planar extensible elastica (Reissner)
    /// with the end force (P_x, P_y) the crown pin applies to it: x′ = (1 + ε)
    /// cos θ, y′ = (1 + ε) sin θ, θ′ = M/EI with M(s) = (x_c − x) P_y − (y_c − y)
    /// P_x (the moment of the pin force about the section), ε = (P_x cos θ +
    /// P_y sin θ)/EA; θ(0) = atan(h/a) at the clamp. Newton on (P_x, P_y)
    /// so that the bar ends at the crown (a, h − w) (the bar from (0, 0) to
    /// (a, h) in the bar's own coordinates). The crown load is −2 P_y.
    /// </summary>
    static double TwoBarFrameLoad(double a, double h, double w, double EA, double EI, out double px, out double py)
    {
        double L0 = Math.Sqrt(a * a + h * h), th0 = Math.Atan2(h, a);
        double xc = a, yc = h - w;
        (double X, double Y) End(double Px, double Py)
        {
            int n = 4000; double ds = L0 / n;
            double x = 0, y = 0, th = th0;
            void Rates(double X, double Y, double T, out double dx, out double dy, out double dt)
            {
                double eps = (Px * Math.Cos(T) + Py * Math.Sin(T)) / EA;
                dx = (1 + eps) * Math.Cos(T); dy = (1 + eps) * Math.Sin(T);
                dt = ((xc - X) * Py - (yc - Y) * Px) / EI;
            }
            for (int i = 0; i < n; i++)
            {
                Rates(x, y, th, out double k1x, out double k1y, out double k1t);
                Rates(x + 0.5 * ds * k1x, y + 0.5 * ds * k1y, th + 0.5 * ds * k1t, out double k2x, out double k2y, out double k2t);
                Rates(x + 0.5 * ds * k2x, y + 0.5 * ds * k2y, th + 0.5 * ds * k2t, out double k3x, out double k3y, out double k3t);
                Rates(x + ds * k3x, y + ds * k3y, th + ds * k3t, out double k4x, out double k4y, out double k4t);
                x += ds / 6 * (k1x + 2 * k2x + 2 * k3x + k4x);
                y += ds / 6 * (k1y + 2 * k2y + 2 * k3y + k4y);
                th += ds / 6 * (k1t + 2 * k2t + 2 * k3t + k4t);
            }
            return (x, y);
        }
        // start from the truss estimate: axial force along the chord
        double l = Math.Sqrt(a * a + yc * yc);
        double N = EA * (l - L0) / L0;
        px = N * a / l; py = N * yc / l;
        for (int it = 0; it < 60; it++)
        {
            var e0 = End(px, py);
            double rx = e0.X - xc, ry = e0.Y - yc;
            if (Math.Abs(rx) + Math.Abs(ry) < 1e-13 * L0) break;
            double d = 1e-6 * Math.Max(1.0, Math.Abs(px) + Math.Abs(py));
            var ex = End(px + d, py); var ey = End(px, py + d);
            double j00 = (ex.X - e0.X) / d, j10 = (ex.Y - e0.Y) / d, j01 = (ey.X - e0.X) / d, j11 = (ey.Y - e0.Y) / d;
            double det = j00 * j11 - j01 * j10;
            px -= (j11 * rx - j01 * ry) / det;
            py -= (-j10 * rx + j00 * ry) / det;
        }
        return -2 * py;
    }

    // ---- models ----------------------------------------------------------------------

    static readonly MeshData Flat = TestMeshes.CreateQuadGrid(10, 10, 1.0).ToTriangulated();

    static Vec3d[] Line(Vec3d from, Vec3d to, int elements)
    {
        var l = new Vec3d[elements + 1];
        for (int i = 0; i <= elements; i++) l[i] = from + (double)i / elements * (to - from);
        return l;
    }

    [Fact]
    public void ExactElastica_ReproducesMcCombsTable()
    {
        var r = CantileverElastica(3.405);
        _out.WriteLine($"α = 3.405: ψ₀ = {r.Psi0 * 180 / Math.PI:F3}°, tip ({r.X:F4}, {r.Y:F4}) L");
        Assert.True(Math.Abs(r.Psi0 * 180 / Math.PI - 60.0) < 0.01, "Frisch-Fay: α = 3.405 at 60°");
        Assert.True(Math.Abs(r.X - 0.716) < 5e-3 && Math.Abs(r.Y - 0.630) < 5e-3, "McComb integrated with h = 0.01 (modified Euler): 3 digits");
    }

    [Fact]
    public void Cantilever_DeadTipLoad_FollowsTheElastica()
    {
        double L = 3.0;
        var profile = new LathProfile(0.1, 0.01, false); // flat: the vertical load bends it through the thickness
        double EI = E * profile.SectionProperties().IA;
        var start = new Vec3d(2, 5, 0.01);
        foreach (double alpha in new[] { 1.0, 2.0, 5.0, 10.0 })
        {
            var exact = CantileverElastica(alpha);
            double P = alpha * EI / (L * L);
            double prevErr = double.NaN;
            foreach (int n in new[] { 8, 16, 32 })
            {
                var lath = Line(start, start + new Vec3d(L, 0, 0), n);
                var path = FrameAnalysis.TracePath(Flat, new[] { lath }, null, new[] { start }, profile, Vec3d.Zero,
                    new FrameAnalysis.Options { E = E, BucklingModes = 0, PointLoads = new[] { (lath[n], new Vec3d(0, 0, -1.0)) } },
                    new FrameAnalysis.PathOptions { MaxLoadFactor = P, MaxDisplacement = 10 * L, Tolerance = 1e-9 });
                Assert.Equal(FrameAnalysis.PathEnd.LoadReached, path.End);
                Assert.Equal(P, path.FinalFactor, 9);
                var tip = path.Nodes[path.Nodes.Length - 1] - start; // the tip node is the lath's last point
                double x = tip.X / L, y = -tip.Z / L;
                double err = Math.Max(Math.Abs(x - exact.X), Math.Abs(y - exact.Y));
                _out.WriteLine($"α = {alpha}: {n} elements, {path.Steps} steps / {path.Iterations} iterations: tip ({x:F5}, {y:F5}) vs exact ({exact.X:F5}, {exact.Y:F5}), error {err:E2}");
                // with the local shallow-arch strain the chord element is exact to the solver's tolerance
                // (without it the tip was 1.5e-4 … 1.9e-3 off with 8 elements, O(h²))
                Assert.True(err < (alpha >= 10 ? 5e-5 : 2e-5), $"α = {alpha}, {n} elements: error {err:E2}");
                prevErr = err;
                Assert.True(path.Nodes.All(p => Math.Abs(p.Y - start.Y) < 1e-9), "the elastica stays in its plane");
            }
        }
    }

    [Fact]
    public void Column_FirstModeImperfection_AmplifiesAsTimoshenko()
    {
        // A flat strip along x, clamped at one end, pushed along its axis at
        // the free end: Euler's fixed–free column, P_cr = π² EI / (4 L²). With
        // the first mode as the imperfection (tip offset a) the linearized
        // second-order theory gives w_tip = a / (1 − P/P_cr) (Timoshenko &
        // Gere 1961 §1.11); the exact elastica adds O((w/L)²). The
        // discrete first mode is the imperfection, so the growth differs from
        // the formula by an O(h²) constant; near 0.9 P_cr the elastica's own
        // O((w/L)²) adds to it.
        double L = 3.0;
        var profile = new LathProfile(0.1, 0.01, false);
        double EI = E * profile.SectionProperties().IA;
        double Pcr = Math.PI * Math.PI * EI / (4 * L * L);
        var start = new Vec3d(2, 5, 0.01);
        double a = L / 1000;
        double prevErr = double.NaN;
        foreach (int n in new[] { 16, 32 })
        {
            var lath = Line(start, start + new Vec3d(L, 0, 0), n);
            var path = FrameAnalysis.TracePath(Flat, new[] { lath }, null, new[] { start }, profile, Vec3d.Zero,
                new FrameAnalysis.Options { E = E, BucklingModes = 1, BucklingTolerance = 1e-10, PointLoads = new[] { (lath[n], new Vec3d(-1.0, 0, 0)) } },
                new FrameAnalysis.PathOptions { Imperfection = a, MaxLoadFactor = 0.9 * Pcr, InitialLoadFactor = 0.05 * Pcr, MaxDisplacement = L, Tolerance = 1e-9 });
            double lam1 = path.LinearFactor;
            _out.WriteLine($"{n} elements: linear buckling factor {lam1:F6} vs π²EI/4L² = {Pcr:F6} ({Math.Abs(lam1 / Pcr - 1):E1}); imperfection {path.Imperfection:E2}; {path.Steps} steps, {path.Iterations} iterations, end {path.End}");
            Assert.True(Math.Abs(lam1 / Pcr - 1) < 1e-5);
            Assert.Equal(a, path.Imperfection, 15);
            Assert.Equal(FrameAnalysis.PathEnd.LoadReached, path.End);
            Assert.False(path.LimitFound);
            // the imperfection is the mode: the tip is offset by a, the clamp by nothing
            Assert.Equal(a, (path.StartNodes[n] - lath[n]).Length, 12);
            Assert.Equal(0.0, (path.StartNodes[0] - lath[0]).Length, 12);
            double errEnd = 0, errFirst = 0;
            for (int k = 1; k < path.LoadFactors.Length; k++)
            {
                double P = path.LoadFactors[k];
                double expected = a / (1 - P / lam1) - a; // growth of the tip offset beyond the imperfection
                double got = path.MaxDisplacements[k];
                double err = Math.Abs(got / expected - 1);
                if (k == path.LoadFactors.Length - 1 || k % 5 == 0)
                    _out.WriteLine($"   P/P_cr = {P / lam1:F3}: tip growth {got * 1000:F4} mm vs a/(1 − P/P_cr) − a = {expected * 1000:F4} mm, error {err:E2}");
                Assert.True(err < (n == 16 ? 2e-3 : 8e-4), $"P/P_cr = {P / lam1:F3}: {err:E2}");
                errEnd = err;
                if (k == 1) errFirst = err;
            }
            Assert.Equal(0.9 * Pcr, path.FinalFactor, 9);
            Assert.Equal(0, path.NegativePivots); // stable all the way: a stable-symmetric bifurcation
            // the growth is off by an O(h²) constant (the discrete mode as the imperfection) plus the elastica's
            // O((w/L)²) near 0.9 P_cr; without the local shallow-arch strain it was 8.3e-3 / 2.3e-3 at 16 / 32 elements
            if (!double.IsNaN(prevErr)) Assert.True(prevErr / errFirst > 3.0, $"convergence ratio {prevErr / errFirst:F1}");
            prevErr = errFirst;
        }
    }

    [Fact]
    public void TwoBarFrame_SnapsThrough_AtTheExactLimitLoad()
    {
        // Shallow two-bar frame in the plane of a flat mesh: feet clamped at
        // (2, 2) and (4, 2), crown hinged at (3, 2.1) (joint stiffness 0 =
        // a hinge about the mesh normal, the frame's bending axis), pushed
        // down at the crown. Square 0.1 × 0.1 section: the bars carry the
        // snap in compression (bending adds 8 %); their Euler load is 8× the
        // crown's axial force, so no bar buckles first.
        double a = 1.0, h = 0.1;
        var profile = new LathProfile(0.1, 0.1, false);
        double EA = E * profile.SectionProperties().Area, EI = E * profile.SectionProperties().IA;
        // exact limit: the crown load over the crown drop, maximised
        double wLim = 0, pLim = 0;
        {
            double lo = 0.0, hi = h;
            double gr = (Math.Sqrt(5) - 1) / 2;
            double x1 = hi - gr * (hi - lo), x2 = lo + gr * (hi - lo);
            double f1 = TwoBarFrameLoad(a, h, x1, EA, EI, out _, out _), f2 = TwoBarFrameLoad(a, h, x2, EA, EI, out _, out _);
            for (int it = 0; it < 80; it++)
            {
                if (f1 < f2) { lo = x1; x1 = x2; f1 = f2; x2 = lo + gr * (hi - lo); f2 = TwoBarFrameLoad(a, h, x2, EA, EI, out _, out _); }
                else { hi = x2; x2 = x1; f2 = f1; x1 = hi - gr * (hi - lo); f1 = TwoBarFrameLoad(a, h, x1, EA, EI, out _, out _); }
            }
            wLim = 0.5 * (x1 + x2); pLim = TwoBarFrameLoad(a, h, wLim, EA, EI, out _, out _);
        }
        double pTruss = 0; // the pin-jointed truss for the record
        for (double w = 0; w < h; w += h / 2000)
        {
            double l = Math.Sqrt(a * a + (h - w) * (h - w)), L0 = Math.Sqrt(a * a + h * h);
            pTruss = Math.Max(pTruss, 2 * EA * (L0 - l) / L0 * (h - w) / l);
        }
        _out.WriteLine($"exact limit load {pLim:F4} N at a crown drop of {wLim * 1000:F3} mm (the pin-jointed truss would give {pTruss:F4} N); flat state carries {TwoBarFrameLoad(a, h, h, EA, EI, out _, out _):E2} N");

        var foot1 = new Vec3d(2, 2, 0.01); var crown = new Vec3d(3, 2 + h, 0.01); var foot2 = new Vec3d(4, 2, 0.01);
        double prevErr = double.NaN;
        foreach (int n in new[] { 4, 8, 16 })
        {
            var laths = new[] { Line(foot1, crown, n), Line(crown, foot2, n) };
            var path = FrameAnalysis.TracePath(Flat, laths, new[] { crown }, new[] { foot1, foot2 }, profile, Vec3d.Zero,
                new FrameAnalysis.Options { E = E, BucklingModes = 0, JointRotationalStiffness = 0.0, PointLoads = new[] { (crown, new Vec3d(0, -1.0, 0)) } },
                new FrameAnalysis.PathOptions { MaxLoadFactor = 3 * pLim, InitialLoadFactor = 0.05 * pLim, MaxDisplacement = 10 * h, StopAtLimit = false, Tolerance = 1e-9, MaxSteps = 400 });
            Assert.True(path.LimitFound, $"{n} elements: no limit point ({path.End}, {path.Steps} steps)");
            double err = Math.Abs(path.LimitFactor / pLim - 1);
            _out.WriteLine($"{n} elements: limit {path.LimitFactor:F4} N at {path.LimitDisplacement * 1000:F3} mm vs exact {pLim:F4} N at {wLim * 1000:F3} mm, error {err:E2}; {path.Steps} steps, {path.Iterations} iterations, {path.Cutbacks} cutbacks, end {path.End}");
            // every converged state on the exact curve P(w) of the frame
            double worst = 0;
            for (int k = 1; k < path.LoadFactors.Length; k++)
            {
                double w = path.MaxDisplacements[k];
                if (w > 1.3 * h) break; // through the limit point and the valley; deeper in the inverted branch the 4-element bars are too coarse for their curvature
                double exact = TwoBarFrameLoad(a, h, w, EA, EI, out _, out _);
                _out.WriteLine($"   w {w * 1000:F2} mm: λ {path.LoadFactors[k]:F1} vs exact {exact:F1} ({(path.LoadFactors[k] - exact) / pLim:E2})");
                worst = Math.Max(worst, Math.Abs(path.LoadFactors[k] - exact) / pLim);
            }
            _out.WriteLine($"   worst state error along the path {worst:E2} of the limit load; crown reached {path.MaxDisplacements.Max() * 1000:F1} mm (2h = {2 * h * 1000:F0} mm)");
            // the local shallow-arch strain is the von Kármán mean strain, Reissner's is |r′| − 1: they
            // differ at O(ε²) ≈ 2e-5 here (ε ≈ 2e-3 at the limit); without the local terms the limit was
            // 1.4e-2 / 3.5e-3 / 8e-4 off with 4 / 8 / 16 elements and the states up to 2e-2
            Assert.True(err < 5e-5, $"{n} elements: limit error {err:E2}");
            Assert.True(worst < 5e-5, $"{n} elements: state error {worst:E2}");
            Assert.True(Math.Abs(path.LimitDisplacement - wLim) < 2e-5, $"{n} elements: the crown drop at the limit {path.LimitDisplacement * 1000:F3} vs {wLim * 1000:F3} mm");
            prevErr = err;
            // through the snap: the path passes the flat state (λ ≈ 0 near w = h) and ends on the inverted branch rising again
            Assert.True(path.MaxDisplacements.Max() > 1.9 * h, "the path did not reach the inverted shape");
            double valley = path.LoadFactors.Where((lf, k) => path.MaxDisplacements[k] > path.LimitDisplacement).Min();
            Assert.True(valley < 0.7 * pLim && valley > 0.5 * pLim, $"valley after the limit at {valley:F1} N: the clamped feet keep the load positive, the exact curve bottoms at {TwoBarFrameLoad(a, h, 1.13 * h, EA, EI, out _, out _):F1} N");
            Assert.Equal(FrameAnalysis.PathEnd.LoadReached, path.End);
        }
    }

    [Fact]
    public void SmallLoad_MatchesTheLinearSolve_WithScissorJointsAndLayers()
    {
        // Two crossing arches over a saddle with a scissor joint at the
        // crossing and the laths in two layers (eccentric joint): at a small
        // load the nonlinear path is the linear solve.
        var mesh = TestMeshes.CreateSaddle(24, 2.0); // z = x² − y²
        Vec3d On(double x, double y) => new Vec3d(x, y, x * x - y * y);
        var archA = Enumerable.Range(0, 17).Select(i => On(-0.8 + 1.6 * i / 16.0, 0.2)).ToArray();
        var archB = Enumerable.Range(0, 17).Select(i => On(0.2, -0.8 + 1.6 * i / 16.0)).ToArray();
        var profile = new LathProfile(0.06, 0.02, true);
        var joints = new[] { On(0.2, 0.2) };
        var supports = new[] { archA[0], archA[16], archB[0], archB[16] };
        var options = new FrameAnalysis.Options
        {
            E = E, JointRotationalStiffness = 0.0, AxisOffsets = new[] { 0.01, 0.03 }, BucklingModes = 1,
        };
        var linear = FrameAnalysis.Compute(mesh, new[] { archA, archB }, joints, supports, profile, new Vec3d(0, 0, -1000), options);
        Assert.Equal(1, linear.JointCount);
        double lam0 = 1e-3;
        var path = FrameAnalysis.TracePath(mesh, new[] { archA, archB }, joints, supports, profile, new Vec3d(0, 0, -1000), options,
            new FrameAnalysis.PathOptions { MaxLoadFactor = lam0, InitialLoadFactor = lam0, Tolerance = 1e-10 });
        Assert.Equal(FrameAnalysis.PathEnd.LoadReached, path.End);
        Assert.Equal(lam0, path.FinalFactor, 12);
        double worst = 0, big = 0;
        for (int i = 0; i < linear.Nodes.Length; i++)
        {
            worst = Math.Max(worst, (path.Displacements[i] - lam0 * linear.Displacements[i]).Length);
            big = Math.Max(big, lam0 * linear.Displacements[i].Length);
        }
        _out.WriteLine($"λ = {lam0}: largest linear displacement {big * 1000:F4} mm, largest difference to the path {worst / big:E2} relative; axial {path.ElementAxial.Min():F3} … {path.ElementAxial.Max():F3} N vs linear {lam0 * linear.AxialForce.Min():F3} … {lam0 * linear.AxialForce.Max():F3} N");
        Assert.True(worst / big < 2e-3, $"relative difference {worst / big:E2}");
        Assert.Equal(lam0 * linear.MaxUtilization, path.Utilizations[path.Utilizations.Length - 1], 1e-3 * lam0 * linear.MaxUtilization);
        Assert.True(Math.Abs(path.ElementAxial.Min() - lam0 * linear.AxialForce.Min()) < 2e-3 * Math.Abs(lam0 * linear.AxialForce.Min()) + 1e-9);
        Assert.Equal(linear.BucklingFactors[0], path.LinearFactor, 12);
    }

    [Fact]
    public void ShallowArch_ImperfectionBelowTheBifurcation_FoldsAtALimitPoint()
    {
        // A fixed circular arch (span 4, rise 0.4) in the plane of a flat
        // mesh, an upright strip so its weak axis bends in-plane, under a
        // uniform load towards the chord. The first linear mode of a fixed
        // arch of this rise is the antisymmetric bifurcation at λ₁: the
        // perfect arch's symmetric path runs through it (one negative pivot
        // of the tangent beyond λ₁, no limit point before 1.2 λ₁), the arch
        // with that mode as an imperfection folds at a limit point below λ₁,
        // and the larger the imperfection the lower the fold (Koiter 1945:
        // λ_lim/λ₁ ≈ 1 − C a^{2/3} for the unstable-symmetric / asymmetric case).
        double span = 4.0, rise = 0.4;
        double R = (span * span / 4 + rise * rise) / (2 * rise);
        double half = Math.Asin(span / 2 / R);
        int n = 32;
        var c = new Vec3d(5, 5 - (R - rise), 0.01);
        var arch = Enumerable.Range(0, n + 1).Select(i => { double t = -half + 2 * half * i / n; return c + new Vec3d(R * Math.Sin(t), R * Math.Cos(t), 0); }).ToArray();
        var profile = new LathProfile(0.1, 0.01, true);
        var supports = new[] { arch[0], arch[n] };
        var options = new FrameAnalysis.Options { E = E, BucklingModes = 2, BucklingTolerance = 1e-9 };
        var perfect = FrameAnalysis.TracePath(Flat, new[] { arch }, null, supports, profile, new Vec3d(0, -1000, 0), options,
            new FrameAnalysis.PathOptions { Imperfection = 0, MaxLoadFactor = 0, InitialLoadFactor = 0, MaxDisplacement = rise, Tolerance = 1e-8 });
        double lam1 = perfect.LinearFactor;
        var mode = perfect.Linear.BucklingModes[0];
        double sym = 0, anti = 0;
        for (int i = 0; i <= n; i++) { sym += Math.Abs(mode[i].Y + mode[n - i].Y); anti += Math.Abs(mode[i].Y - mode[n - i].Y); }
        _out.WriteLine($"mode 1 |Y| {mode.Max(m => Math.Abs(m.Y)):F3} |Z| {mode.Max(m => Math.Abs(m.Z)):F3} |X| {mode.Max(m => Math.Abs(m.X)):F3}; Y along the arch: {string.Join(" ", mode.Where((m, i) => i % 4 == 0).Select(m => m.Y.ToString("F2")))}");
        _out.WriteLine($"λ₁ = {lam1:F4}, λ₂ = {perfect.Linear.BucklingFactors[1]:F4}; mode 1 {(Math.Abs(anti) > Math.Abs(sym) ? "antisymmetric" : "symmetric")}; perfect arch: {perfect.End} at λ = {perfect.FinalFactor:F4} ({perfect.FinalFactor / lam1:F3} λ₁), {perfect.NegativePivots} negative pivot(s), limit {(perfect.LimitFound ? perfect.LimitFactor.ToString("F4") : "none")}, {perfect.Steps} steps");
        Assert.True(Math.Abs(anti) > Math.Abs(sym), "the first mode of this arch is the antisymmetric one");
        Assert.Equal(FrameAnalysis.PathEnd.LoadReached, perfect.End);
        Assert.Equal(1.2 * lam1, perfect.FinalFactor, 9);
        Assert.False(perfect.LimitFound);
        Assert.Equal(1, perfect.NegativePivots); // the bifurcation at λ₁ was passed on the symmetric path
        double prev = lam1;
        var knock = new List<(double A, double Drop)>();
        foreach (double a in new[] { span / 2000, span / 500, span / 200 })
        {
            var path = FrameAnalysis.TracePath(Flat, new[] { arch }, null, supports, profile, new Vec3d(0, -1000, 0), options,
                new FrameAnalysis.PathOptions { Imperfection = a, MaxLoadFactor = 1.2 * lam1, MaxDisplacement = rise, Tolerance = 1e-8 });
            _out.WriteLine($"imperfection {a * 1000:F0} mm (span/{span / a:F0}): {path.End}, limit {(path.LimitFound ? path.LimitFactor.ToString("F4") : "none")} = {path.Knockdown:F4} λ₁ at {path.LimitDisplacement * 1000:F1} mm, {path.Steps} steps, {path.Iterations} iterations, {path.Cutbacks} cutbacks");
            Assert.True(path.LimitFound, $"imperfection {a}: no limit point ({path.End})");
            Assert.Equal(FrameAnalysis.PathEnd.LimitPoint, path.End);
            Assert.True(path.LimitFactor < lam1, $"limit {path.LimitFactor} not below λ₁ = {lam1}");
            Assert.True(path.LimitFactor < prev, $"limit {path.LimitFactor} not below the smaller imperfection's {prev}");
            Assert.True(path.LimitFactor > 0.5 * lam1, $"limit {path.LimitFactor} unreasonably low");
            Assert.Equal(a, path.Imperfection, 15);
            prev = path.LimitFactor;
            knock.Add((a, 1 - path.Knockdown));
        }
        // Koiter's law for the unstable-symmetric bifurcation: 1 − λ_lim/λ₁ ∝ a^{2/3}
        double exponent = Math.Log(knock[1].Drop / knock[0].Drop) / Math.Log(knock[1].A / knock[0].A);
        _out.WriteLine($"knock-down exponent between the two smaller imperfections {exponent:F3} (Koiter: 2/3)");
        Assert.InRange(exponent, 0.5, 0.8);
    }
}
