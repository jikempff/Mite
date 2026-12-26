using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Mite.Core.Curvature;
using Mite.Core.Diagnostics;
using Mite.Core.Geometry;
using Mite.Core.Gridshells;
using Xunit;

namespace Mite.Tests;

/// <summary>
/// The part of a surface an asymptotic web reaches from its seed, against the
/// closed form on z = x² − y² (curves x ± y = const: a seed at (s, 0) reaches
/// |x ± y| ≤ 2 − s of the square |x|, |y| ≤ 1), and the messages built on it.
/// </summary>
public class WebReachTests
{
    private static (MeshData Mesh, PrincipalCurvature.Result Curv, AsymptoticWeb.Result Web, WebReach.Result Reach) Run(
        MeshData mesh, double spacing = 0, Vec3d? at = null, int vertex = -1, int maxSteps = 0)
    {
        var m = mesh.ToTriangulated();
        var pc = PrincipalCurvature.Compute(m);
        int seed = at.HasValue ? new MeshProjection(m).NearestVertexGlobal(at.Value) : vertex;
        var w = AsymptoticWeb.Build(m, pc, seed, new AsymptoticWeb.Options { Spacing = spacing, MaxSteps = maxSteps });
        return (m, pc, w, WebReach.Measure(m, pc, w));
    }

    private static List<Advice> Advise((MeshData Mesh, PrincipalCurvature.Result Curv, AsymptoticWeb.Result Web, WebReach.Result Reach) r) =>
        InputAdvice.Web(r.Mesh, r.Curv, r.Web, r.Reach);

    /// <summary>Surface area of |x ± y| ≤ 2 − s over that of the whole square.</summary>
    private static double SaddleTruth(double s)
    {
        double total = 0, reached = 0; const int N = 600;
        for (int i = 0; i < N; i++)
            for (int j = 0; j < N; j++)
            {
                double x = -1 + 2 * (i + 0.5) / N, y = -1 + 2 * (j + 0.5) / N, da = Math.Sqrt(1 + 4 * x * x + 4 * y * y);
                total += da;
                if (Math.Abs(x + y) <= 2 - s && Math.Abs(x - y) <= 2 - s) reached += da;
            }
        return reached / total;
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.25)]
    [InlineData(0.5)]
    [InlineData(0.75)]
    public void Saddle_ShareMatchesTheCharacteristicQuadrilateral(double s)
    {
        var r = Run(TestMeshes.CreateSaddle(80), 0.2, new Vec3d(s, 0, s * s));
        Assert.InRange(r.Reach.Share - SaddleTruth(s), -0.03, 0.03);
        Assert.Equal(1.0, r.Reach.BestShare, 6);
        Assert.InRange((r.Reach.BestSeed - Vec3d.Zero).Length, 0, 0.05);
        // what is called unreached lies outside the quadrilateral (up to a mesh edge)
        foreach (var p in r.Reach.Unreached)
            Assert.True(Math.Max(Math.Abs(p.X + p.Y), Math.Abs(p.X - p.Y)) > 2 - s - 0.05, p.ToString());
        // and the web has no node there
        foreach (var p in r.Web.Nodes)
            Assert.True(Math.Max(Math.Abs(p.X + p.Y), Math.Abs(p.X - p.Y)) < 2 - s + 0.02, p.ToString());
    }

    [Fact]
    public void Share_DependsOnTheSeed_NotOnSpacingScaleOrFaceOrder()
    {
        var at = new Vec3d(0.5, 0, 0.25);
        var mesh = TestMeshes.CreateSaddle(40);
        double share = Run(mesh, 0.2, at).Reach.Share;
        Assert.InRange(Run(mesh, 0.1, at).Reach.Share - share, -0.011, 0.011);
        var big = new MeshData(mesh.Vertices.Select(v => 1000 * v).ToArray(), mesh.Faces);
        Assert.InRange(Run(big, 200, 1000 * at).Reach.Share - share, -0.011, 0.011);
        var flipped = new MeshData(mesh.Vertices, mesh.Faces.Select(f => f.Reverse().ToArray()).ToArray());
        Assert.InRange(Run(flipped, 0.2, at).Reach.Share - share, -0.011, 0.011);
    }

    [Theory]
    [InlineData("annulus")]
    [InlineData("wave")]
    public void TheSeedNamedInTheMessageReachesWhatItSays(string shape)
    {
        var first = Run(AnalyticShapes.Build(shape, 0, 0, 0, 48));
        Assert.True(first.Reach.BestShare - first.Reach.Share > 0.2, $"{first.Reach.Share} → {first.Reach.BestShare}");
        var a = Advise(first).Single(x => x.Code == "web-reach" || x.Code == "web-no-cells");
        Assert.Contains(InputAdvice.PointText(first.Reach.BestSeed), a.Message);
        Assert.Equal(AdviceLevel.Warning, a.Level);
        var then = Run(first.Mesh, 0, null, first.Reach.BestVertex);
        Assert.InRange(then.Reach.Share - first.Reach.BestShare, -0.03, 0.03);
        Assert.True(then.Web.Quads.Count > first.Web.Quads.Count);
        Assert.DoesNotContain(Advise(then), x => x.Level == AdviceLevel.Warning);
    }

    [Fact]
    public void Enneper3_OffCentre_TheFlatPointIsTheBestSeed()
    {
        var r = Run(AnalyticShapes.Build("enneper3", 3, 0.9, 0, 48), 0, new Vec3d(0.4, 0.2, 0));
        Assert.True(r.Reach.Share < 0.5);
        Assert.True(r.Reach.BestIsFlatPoint);
        Assert.InRange(r.Reach.BestSeed.Length, 0, 1e-6);
        Assert.Equal(1.0, r.Reach.BestShare, 2);
        Assert.Contains("flat point", Advise(r).Single(x => x.Code == "web-reach").Message);
    }

    [Fact]
    public void CompleteWebs_AreSilent()
    {
        foreach (var (name, mesh) in new (string, MeshData)[]
        {
            ("saddle", TestMeshes.CreateSaddle(40)), ("enneper", AnalyticShapes.Build("enneper", 0, 0, 0, 48)),
            ("enneper3", AnalyticShapes.Build("enneper3", 3, 0.9, 0, 48)), ("ruled", AnalyticShapes.Build("ruled", 0, 0, 0, 48)),
            ("catenoid", AnalyticShapes.Build("catenoid", 0, 0, 0, 48)), ("hyperboloid", AnalyticShapes.Build("hyperboloid", 0, 0, 0, 48)),
        })
        {
            var a = Advise(Run(mesh));
            Assert.True(a.Count == 0, name + ": " + string.Join("; ", a));
        }
    }

    [Fact]
    public void SpacingLongerThanTheSeedCurves_IsNamedWithTheOneThatWorks()
    {
        // from the centre the asymptotic lines x = ±y are straight and √2 long
        var r = Run(TestMeshes.CreateSaddle(40), 3);
        Assert.Single(r.Web.Nodes);
        var a = Assert.Single(Advise(r));
        Assert.Equal("web-no-cells", a.Code);
        Assert.Equal(Math.Sqrt(2), a.Measured, 3);
        Assert.Equal(0.47, a.Suggested, 6);
        var fixedWeb = Run(r.Mesh, a.Suggested);
        Assert.True(fixedWeb.Web.Quads.Count >= 12, fixedWeb.Web.Quads.Count.ToString());
        Assert.Empty(Advise(fixedWeb));
    }

    [Fact]
    public void SeedOnTheConvexSideOfATorus_SaysWhereAWebCanStart()
    {
        // K < 0 begins on the top circle (3, z = 1), a chord of √2 from the outer equator
        var r = Run(TestMeshes.CreateTorus(3, 1, 64, 32), 0.3, new Vec3d(4, 0, 0));
        Assert.Empty(r.Web.Nodes);
        var a = Assert.Single(Advise(r));
        Assert.Equal("web-seed-outside-saddle", a.Code);
        Assert.InRange(a.Measured, Math.Sqrt(2), 1.7);
        Assert.Contains("does not bend both ways", a.Message);
        Assert.True(Run(r.Mesh, 0.3, null, r.Reach.BestVertex).Web.Quads.Count > 0);
        Assert.DoesNotContain(r.Web.Notes, n => n.Contains("valence 0"));
    }

    [Fact]
    public void NoSaddleAtAll_SaysSo()
    {
        Assert.Equal("no-saddle", Assert.Single(Advise(Run(TestMeshes.CreateUnitSphere()))).Code);
        Assert.Equal("mesh-flat", Assert.Single(Advise(Run(TestMeshes.CreateQuadGrid(8, 8)))).Code);
    }

    [Fact]
    public void MovedSeedAndCutCurves_AreRemarked()
    {
        var moved = Run(AnalyticShapes.Build("wave", 0, 0, 0, 48));
        Assert.True(moved.Web.SeedMoved);
        Assert.Contains(Advise(moved), x => x.Code == "web-seed-moved" && x.Level == AdviceLevel.Remark);
        var cut = Run(TestMeshes.CreateSaddle(40), 0.2, null, -1, 20);
        Assert.Contains(Advise(cut), x => x.Code == "web-cut-by-step-limit");
        Assert.Equal(4, cut.Web.RayEnds.Count(e => e.End == TraceEnd.StepLimit));
    }

    [Fact]
    public void Ends_AreCountedForEveryCopyOfASymmetricWeb()
    {
        var r = Run(AnalyticShapes.Build("enneper3", 3, 0.9, 0, 48));
        Assert.Equal(6, r.Web.RayEnds.Count);
        Assert.Equal(2 * (r.Web.A.Count + r.Web.B.Count - 6), r.Web.CurveEnds.Sum());
        Assert.Contains("reach: 100 %", InputAdvice.ReachLine(r.Web, r.Reach));
    }

    [Fact]
    public void Aag_TooFewIterations_IsNotBlamedOnTheSurface()
    {
        var m = AnalyticShapes.Build("enneper3", 3, 0.9, 0, 48).ToTriangulated();
        var w = AsymptoticWeb.Build(m, PrincipalCurvature.Compute(m), -1);
        var one = AagWeb.Optimize(m, w, new AagWeb.Options { Iterations = 1 });
        var a = InputAdvice.Aag(one.GeodesicError, one.StarError, 0, one.Iterations, 0, w.Quads.Count)!;
        Assert.Equal("aag-few-iterations", a.Code);
        var more = AagWeb.Optimize(m, w, new AagWeb.Options { Iterations = (int)a.Suggested });
        Assert.Null(InputAdvice.Aag(more.GeodesicError, more.StarError, 0, more.Iterations, 0, w.Quads.Count));

        // the plain saddle carries no AAG web, however long the solve
        var s = TestMeshes.CreateSaddle(40);
        var ws = AsymptoticWeb.Build(s, PrincipalCurvature.Compute(s), -1, new AsymptoticWeb.Options { Spacing = 0.25 });
        foreach (int it in new[] { 8, 16, 32 })
        {
            var r = AagWeb.Optimize(s, ws, new AagWeb.Options { Iterations = it });
            Assert.Equal("aag-none-nearby", InputAdvice.Aag(r.GeodesicError, r.StarError, 0, r.Iterations, 0, ws.Quads.Count)!.Code);
        }
        Assert.Equal("aag-no-cells", InputAdvice.Aag(0, 0, 0, 16, 0, 0)!.Code);
    }

    [Fact]
    public void Points_ReadTheSameInEveryCulture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("es-ES");
            Assert.Equal("{0.5, -1.234, 0}", InputAdvice.PointText(new Vec3d(0.5, -1.2341, 1e-12)));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }
}
