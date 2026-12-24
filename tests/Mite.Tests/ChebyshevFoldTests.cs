using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Diagnostics;
using Mite.Core.Geometry;
using Mite.Core.Gridshells;
using Xunit;
using Xunit.Abstractions;

namespace Mite.Tests;

/// <summary>
/// A Chebyshev net stops where it would fold over itself, and says why each
/// missing node is missing. Truth on the unit sphere: with geodesic axes ω
/// depends on x = uv alone, x ω'' + ω' + sin ω = 0 (Ghys 2011; Painlevé III),
/// first zero ζ₀ = 1.861591679 for orthogonal axes.
/// </summary>
public class ChebyshevFoldTests
{
    private const double GhysZero = 1.861591679;
    private readonly ITestOutputHelper _out;
    public ChebyshevFoldTests(ITestOutputHelper output) { _out = output; }

    /// <summary>x at which ω(x) of x ω'' + ω' + sin ω = 0, ω(0) = seed, reaches the target (Runge–Kutta from the series at 0).</summary>
    private static double SphereX(double seed, double target = 0)
    {
        const double h = 1e-4;
        double s = Math.Sin(seed), c = Math.Cos(seed), x = 1e-3;
        double w = seed - s * x + s * c * x * x / 4, p = -s + s * c * x / 2;
        (double, double) F(double xx, double ww, double pp) => (pp, (-Math.Sin(ww) - pp) / xx);
        while (x < 20)
        {
            var (a1, b1) = F(x, w, p);
            var (a2, b2) = F(x + h / 2, w + h / 2 * a1, p + h / 2 * b1);
            var (a3, b3) = F(x + h / 2, w + h / 2 * a2, p + h / 2 * b2);
            var (a4, b4) = F(x + h, w + h * a3, p + h * b3);
            double wn = w + h / 6 * (a1 + 2 * a2 + 2 * a3 + a4), pn = p + h / 6 * (b1 + 2 * b2 + 2 * b3 + b4);
            if (wn <= target) return x + h * (w - target) / (w - wn);
            w = wn; p = pn; x += h;
        }
        return double.NaN;
    }

    private static int Near(MeshData m, Vec3d p) =>
        Enumerable.Range(0, m.VertexCount).OrderBy(i => (m.Vertices[i] - p).LengthSquared).First();

    private static ChebyshevNet.Result Sphere(double L, int count, double angle = Math.PI / 2, double minAngle = 0, MeshData? mesh = null)
    {
        mesh ??= TestMeshes.CreateUnitSphere(64);
        return ChebyshevNet.Compute(mesh, Near(mesh, new Vec3d(1, 0, 0)), new Vec3d(0, 1, 0),
            new ChebyshevNet.Options { EdgeLength = L, CountU = count, CountV = count, Angle = angle, MinAngle = minAngle });
    }

    [Fact]
    public void TheFirstZeroIsGhysNumber() => Assert.Equal(GhysZero, SphereX(Math.PI / 2), 7);

    [Theory]
    [InlineData(90)]
    [InlineData(60)]
    public void Sphere_TheNetStopsOnTheFoldLine(double seedDeg)
    {
        // The cell (a, b) reads the angle at its centre (a − ½, b − ½): the net
        // must stop between the last centre before x = ζ₀ and the first beyond
        double angle = seedDeg * Math.PI / 180;
        double x0 = SphereX(angle), x1 = SphereX(Math.PI - angle);
        foreach (var (L, count) in new[] { (0.2, 12), (0.1, 24), (0.05, 40) })
        {
            var c = Sphere(L, count, angle).Census!;
            double worst = 0; int folds = 0;
            for (int i = 0; i <= 2 * count; i++)
                for (int j = 0; j <= 2 * count; j++)
                {
                    int u = i - count, v = j - count;
                    if (u == 0 || v == 0) continue;
                    double zero = (u > 0) == (v > 0) ? x0 : x1;
                    double x = (Math.Abs(u) - 0.5) * (Math.Abs(v) - 0.5) * L * L;
                    if (c.Stops[i, j] == ChebyshevStop.Folded) { folds++; worst = Math.Max(worst, (zero - x) / zero); }
                    if (c.Stops[i, j] == ChebyshevStop.Placed) worst = Math.Max(worst, (x - zero) / zero);
                }
            _out.WriteLine($"seed {seedDeg}°, L {L}: {folds} folds, wrong side of the line by at most {worst:P2}; ζ₀ {x0:F4} / {x1:F4}");
            Assert.Equal(4, c.FoldedQuadrants);
            Assert.True(c.FoldCloses);
            // exact to the cell, but for the facets once L is as short as the mesh edge (0.05)
            Assert.True(worst < 0.005, $"{worst:P2} at L {L}");
        }
    }

    [Fact]
    public void Sphere_NoPlacedCellIsTurnedOver()
    {
        // before 2026-12-24 all 2401 nodes were placed and 712 of them lay past the fold line
        var net = Sphere(0.1, 24);
        int cells = 0;
        for (int i = 0; i + 1 < 49; i++)
            for (int j = 0; j + 1 < 49; j++)
            {
                if (!(net.Valid[i, j] && net.Valid[i + 1, j] && net.Valid[i, j + 1] && net.Valid[i + 1, j + 1])) continue;
                Vec3d p = net.Points[i, j], q = net.Points[i + 1, j + 1];
                Vec3d cross = Vec3d.Cross(q - p, net.Points[i, j + 1] - net.Points[i + 1, j]);
                Assert.True(Vec3d.Dot(cross, p + q) > 0, $"cell {i - 24}, {j - 24} is turned over");
                cells++;
            }
        _out.WriteLine($"{cells} cells, all on the seed's side; {net.Census!.Summary()}");
        Assert.True(cells > 1400);
        Assert.Equal(net.Folded, net.Census!.Count(ChebyshevStop.Folded));
        Assert.Equal(0, net.Failed);
    }

    [Fact]
    public void Catenoid_OpensFlat_AndTheAngleReadsTheCurvatureEnclosed()
    {
        // On the catenoid K dA = −d(tanh z) dθ, so ω(node) = 90° + the area, in
        // the (θ, tanh z) plane, of the net's rectangle from the seed to the node
        const int n = 24; const double L = 0.1;
        var mesh = TestMeshes.CreateCatenoid(1.0, 4.0, 128, 64);
        var opts = new ChebyshevNet.Options { EdgeLength = L, CountU = n, CountV = n };
        var net = ChebyshevNet.Compute(mesh, Near(mesh, new Vec3d(1, 0, 0)), new Vec3d(0, 0, 1), opts);
        var c = net.Census!;
        Assert.Equal(4, c.FoldedQuadrants);
        Assert.False(c.FoldCloses);
        Assert.Equal(0, c.Count(ChebyshevStop.NoPoint));

        (double t, double h) Map(int i, int j) { var p = net.Points[i, j]; return (Math.Atan2(p.Y, p.X), Math.Tanh(p.Z)); }
        double Enclosed(int a, int b)
        {
            var ring = new List<(double t, double h)>();
            for (int i = 0; i < a; i++) ring.Add(Map(n + i, n));
            for (int j = 0; j < b; j++) ring.Add(Map(n + a, n + j));
            for (int i = a; i > 0; i--) ring.Add(Map(n + i, n + b));
            for (int j = b; j > 0; j--) ring.Add(Map(n, n + j));
            double sum = 0;
            for (int k = 0; k < ring.Count; k++)
            {
                var (t0, h0) = ring[k]; var (t1, h1) = ring[(k + 1) % ring.Count];
                double dt = t1 - t0; dt -= 2 * Math.PI * Math.Round(dt / (2 * Math.PI));
                sum += dt * 0.5 * (h0 + h1);
            }
            return Math.Abs(sum);
        }
        var w = ChebyshevNet.ShearAngles(net);
        double worst = 0; int compared = 0;
        for (int a = 1; a < n; a++)
            for (int b = 1; b < n; b++)
            {
                if (!net.Valid[n + a + 1, n + b] || !net.Valid[n + a, n + b + 1]) continue;   // central differences only
                double expected = 90 + Enclosed(a, b) * 180 / Math.PI;
                worst = Math.Max(worst, Math.Abs(w[n + a, n + b] - expected)); compared++;
            }
        _out.WriteLine($"catenoid: {compared} nodes, ω against 90° + enclosed curvature: {worst:F2}°; first fold {c.FirstFold}; {c.Summary()}");
        Assert.True(compared > 480);
        Assert.True(worst < 1.0, $"{worst:F2}°");

        var advice = Assert.Single(InputAdvice.Chebyshev(net, opts));
        Assert.Equal("chebyshev-folds", advice.Code);
        Assert.Contains("opened to 180°", advice.Message);
        Assert.Contains("negative curvature", advice.Message);
    }

    [Fact]
    public void ReversedFacesGiveTheSameNet()
    {
        var s = TestMeshes.CreateUnitSphere(48);
        var reversed = new MeshData(s.Vertices.ToArray(), s.Faces.Select(f => f.Reverse().ToArray()).ToArray());
        var a = Sphere(0.1, 24, mesh: s).Census!; var b = Sphere(0.1, 24, mesh: reversed).Census!;
        Assert.True(a.Count(ChebyshevStop.Folded) > 0);
        Assert.Equal(a.Count(ChebyshevStop.Placed), b.Count(ChebyshevStop.Placed));
        Assert.Equal(a.Count(ChebyshevStop.Folded), b.Count(ChebyshevStop.Folded));
    }

    [Fact]
    public void SurfacesWithRoomStopAtTheirBorderOnly()
    {
        var plane = TestMeshes.CreateQuadGrid(20, 20, 0.5).ToTriangulated();
        var cyl = TestMeshes.CreateCylinder(1, 4, 64, 32);
        var saddle = TestMeshes.CreateSaddle(40, 2);
        foreach (var (name, mesh, seed, dir, L) in new[]
        {
            ("plane", plane, 10 * 21 + 10, new Vec3d(1, 0.3, 0), 0.4),
            ("cylinder", cyl, Near(cyl, new Vec3d(1, 0, 0)), new Vec3d(0, 1, 1), 0.2),
            ("saddle", saddle, Near(saddle, new Vec3d(0, 0, 0)), new Vec3d(1, 0, 0), 0.1),
        })
        {
            var opts = new ChebyshevNet.Options { EdgeLength = L, CountU = 24, CountV = 24 };
            var net = ChebyshevNet.Compute(mesh, seed, dir, opts);
            var c = net.Census!;
            _out.WriteLine($"{name}: {c.Summary()}; fits {c.FitU} × {c.FitV}");
            Assert.Equal(0, net.Folded);
            Assert.Equal(0, c.Count(ChebyshevStop.NoPoint));
            Assert.True(c.Count(ChebyshevStop.Border) > 0);
            Assert.Equal(49 * 49, c.Counts.Sum());
            Assert.Equal(net.ValidCount, c.Count(ChebyshevStop.Placed));
            Assert.Empty(InputAdvice.Chebyshev(net, opts));
            var fit = ChebyshevNet.Compute(mesh, seed, dir, new ChebyshevNet.Options { EdgeLength = L, CountU = c.FitU, CountV = c.FitV });
            Assert.Equal((2 * c.FitU + 1) * (2 * c.FitV + 1), fit.ValidCount);
        }
    }

    [Fact]
    public void FoldAdvice_NamesCountsThatFit()
    {
        var mesh = TestMeshes.CreateUnitSphere(64);
        var opts = new ChebyshevNet.Options { EdgeLength = 0.1, CountU = 24, CountV = 24 };
        var net = Sphere(0.1, 24, mesh: mesh);
        var a = Assert.Single(InputAdvice.Chebyshev(net, opts));
        _out.WriteLine(a.ToString());
        Assert.Equal("chebyshev-folds", a.Code);
        Assert.Equal(AdviceLevel.Warning, a.Level);
        Assert.Equal(Math.PI / 2, a.Limit, 6);
        int u = net.Census!.FitU, v = net.Census.FitV;
        Assert.Contains($"CountU {u} and CountV {v}", a.Message);

        int seed = Near(mesh, new Vec3d(1, 0, 0));
        ChebyshevNet.Result With(int cu, int cv) => ChebyshevNet.Compute(mesh, seed, new Vec3d(0, 1, 0),
            new ChebyshevNet.Options { EdgeLength = 0.1, CountU = cu, CountV = cv });
        Assert.Equal((2 * u + 1) * (2 * v + 1), With(u, v).ValidCount);     // the whole patch
        Assert.True(With(u + 1, v + 1).Folded > 0);                          // and no larger one
        // with MinAngle the net stops earlier and nothing needs saying
        var bounded = Sphere(0.1, 24, minAngle: Math.PI / 6, mesh: mesh);
        Assert.Equal(0, bounded.Folded);
        Assert.Equal(bounded.Locked, bounded.Census!.Count(ChebyshevStop.Refused));
        Assert.Empty(InputAdvice.Chebyshev(bounded, new ChebyshevNet.Options { EdgeLength = 0.1, MinAngle = Math.PI / 6 }));
    }

    [Fact]
    public void SeedAdvice_NoGrowth_AndEmptySides()
    {
        var saddle = TestMeshes.CreateSaddle(40, 2);
        int centre = Near(saddle, new Vec3d(0, 0, 0));
        var big = new ChebyshevNet.Options { EdgeLength = 5, CountU = 4, CountV = 4 };
        var a = Assert.Single(InputAdvice.Chebyshev(ChebyshevNet.Compute(saddle, centre, new Vec3d(1, 0, 0), big), big));
        _out.WriteLine(a.ToString());
        Assert.Equal("chebyshev-no-growth", a.Code);
        big.EdgeLength = a.Suggested;
        Assert.True(ChebyshevNet.Compute(saddle, centre, new Vec3d(1, 0, 0), big).ValidCount > 1);

        var small = new ChebyshevNet.Options { EdgeLength = 0.1, CountU = 5, CountV = 5 };
        a = Assert.Single(InputAdvice.Chebyshev(ChebyshevNet.Compute(saddle, 0, new Vec3d(1, 1, 0), small), small));
        _out.WriteLine(a.ToString());
        Assert.Equal("chebyshev-side-empty", a.Code);
        Assert.Equal(AdviceLevel.Remark, a.Level);
    }

    [Fact]
    public void AnAxisThatClosesOnItselfIsNotABorder()
    {
        // 15.7 chords of 0.4 go once round the unit sphere's equator
        var c = Sphere(0.4, 20).Census!;
        Assert.Equal(4, c.Count(ChebyshevStop.AxisClosed));
        Assert.Equal(0, c.Count(ChebyshevStop.Border));
        Assert.All(c.AxisNodes, k => Assert.Equal(15, k));
    }
}
