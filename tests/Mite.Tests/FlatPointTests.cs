using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Curvature;
using Mite.Core.Geometry;
using Mite.Core.Gridshells;
using Xunit;
using Xunit.Abstractions;

namespace Mite.Tests;

/// <summary>
/// Flat points against surfaces whose flat points, indices and asymptotic
/// directions are known exactly. A graph z = Re F(w), w = x + iy, has the
/// Hessian of a harmonic function, with determinant −|F″|²: K &lt; 0 except at
/// the zeros of F″, and a zero of order k has index −k/2 and 2(k + 2) rays.
/// </summary>
public class FlatPointTests
{
    private readonly ITestOutputHelper _out;
    public FlatPointTests(ITestOutputHelper output) => _out = output;

    private static MeshData Graph(Func<double, double, double> z, double half, int n) =>
        AnalyticShapes.Grid((x, y) => new Vec3d(x, y, z(x, y)), -half, half, -half, half, n, n);

    private static double Edge(MeshData m) => new MeshProjection(m).AverageEdgeLength;

    /// <summary>Largest angle between a found ray and the exact one, in degrees, matched one to one.</summary>
    private static double RayError(FlatPoints.FlatPoint f, double[] exactDegrees)
    {
        Assert.Equal(exactDegrees.Length, f.Rays.Length);
        double worst = 0;
        var used = new HashSet<int>();
        foreach (var r in f.Rays)
        {
            double a = Math.Atan2(r.Y, r.X) * 180 / Math.PI;
            var best = exactDegrees.Select((e, i) => (Math.Abs(Math.IEEERemainder(a - e, 360)), i)).Min();
            Assert.True(used.Add(best.i), "two rays for one direction");
            worst = Math.Max(worst, best.Item1);
        }
        return worst;
    }

    private static double[] Fan(int count, double first) => Enumerable.Range(0, count).Select(i => first + 360.0 * i / count).ToArray();

    [Theory]
    [InlineData(3, 40, -0.5, 6)]
    [InlineData(3, 81, -0.5, 6)]
    [InlineData(4, 40, -1.0, 8)]
    [InlineData(4, 81, -1.0, 8)]
    [InlineData(5, 81, -1.5, 10)]
    public void HarmonicSaddle_HasTheExactIndexAndRays(int n, int cells, double index, int valence)
    {
        var mesh = Graph((x, y) => 0.3 * Math.Pow(x * x + y * y, n / 2.0) * Math.Cos(n * Math.Atan2(y, x)), 1, cells);
        var pc = PrincipalCurvature.Compute(mesh);
        var f = FlatPoints.Find(mesh, pc);
        _out.WriteLine(string.Join("; ", Umbilics.Locate(mesh, pc).Select(d => $"{d.Point} {d.Index}")));
        _out.WriteLine(string.Join("; ", f.Select(p => $"{p.Point} I {p.Index} rays {p.Rays.Length} r {p.Radius}")));
        Assert.Single(f);
        Assert.Equal(index, f[0].Index, 12);
        Assert.Equal(valence, f[0].Valence);
        Assert.True(f[0].Resolved);
        Assert.True(f[0].Point.Length < Edge(mesh), $"{f[0].Point.Length / Edge(mesh)} edges off");
        double worst = RayError(f[0], Fan(2 * n, 90.0 / n));
        _out.WriteLine($"offset {f[0].Point.Length / Edge(mesh):F3} edges, rays {worst:F3}°");
        Assert.True(worst < 3, $"rays {worst}° off");
    }

    [Theory]
    [InlineData(20)]
    [InlineData(40)]
    [InlineData(41)]
    [InlineData(60)]
    public void Locate_KeepsTheIndexOfAFlatPointOnAVertex(int cells)
    {
        // on an even grid the flat point is a vertex and the principal direction turns by
        // exactly 90° along edges next to it: both faces used to round the tie the same way
        var mesh = Graph((x, y) => 0.3 * (x * x * x - 3 * x * y * y), 1, cells);
        Assert.Equal(-0.5, Umbilics.IndexSum(Umbilics.Locate(mesh, PrincipalCurvature.Compute(mesh))), 12);
    }

    [Fact]
    public void UnevenRays_AreFoundWhereTheyAre()
    {
        // z = x (x − y)(x + 2y) is straight along the three lines z = 0, which are 45°, 63.4°
        // and 71.6° apart: the count follows from the index, the directions from the surface
        var mesh = Graph((x, y) => 0.3 * x * (x - y) * (x + 2 * y), 1, 80);
        var f = Assert.Single(FlatPoints.Find(mesh, PrincipalCurvature.Compute(mesh)));
        Assert.Equal(-0.5, f.Index, 12);
        double c = -Math.Atan2(1, 2) * 180 / Math.PI;
        double worst = RayError(f, new[] { 90.0, 270, 45, 225, c, c + 180 });
        _out.WriteLine($"rays {worst:F3}°");
        Assert.True(worst < 3, $"{worst}°");
    }

    [Fact]
    public void TwoFlatPoints_StayApart_OrCountAsOneWhenMerged()
    {
        // F″ = w² − a²: two flat points of index −½ at ±a. From far away they look
        // like one of index −1, and Merge decides which of the two is meant.
        const double a = 0.4;
        var mesh = Graph((x, y) => 0.3 * ((x * x * x * x - 6 * x * x * y * y + y * y * y * y) / 12 - a * a * (x * x - y * y) / 2), 1, 80);
        var pc = PrincipalCurvature.Compute(mesh);
        var two = FlatPoints.Find(mesh, pc).OrderBy(p => p.Point.X).ToArray();
        Assert.Equal(2, two.Length);
        Assert.All(two, p => { Assert.Equal(-0.5, p.Index, 12); Assert.True(p.Resolved); });
        double off = Math.Max(Math.Abs(two[0].Point.X + a) + Math.Abs(two[0].Point.Y), Math.Abs(two[1].Point.X - a) + Math.Abs(two[1].Point.Y));
        double rays = two.Max(p => RayError(p, Fan(6, 30)));
        _out.WriteLine($"offset {off / Edge(mesh):F3} edges, rays {rays:F3}°");
        Assert.True(off < 0.5 * Edge(mesh));
        Assert.True(rays < 6, $"{rays}°"); // F″ bends the rays within the circle
        var one = Assert.Single(FlatPoints.Find(mesh, pc, 2.2 * a));
        Assert.Equal(-1.0, one.Index, 12);
        Assert.Equal(8, one.Rays.Length);
        Assert.True(one.Point.Length < 0.5 * Edge(mesh));
    }

    [Fact]
    public void Enneper3_HasTheFlatPointInTheMiddle_WithSixStraightLines()
    {
        // z = 2 r³ cos 3φ / 3: the six rays are the straight lines of the surface at cos 3φ = 0
        var mesh = AnalyticShapes.Build("enneper3", 0, 0, 0, 48);
        var f = Assert.Single(FlatPoints.Find(mesh, PrincipalCurvature.Compute(mesh)));
        Assert.Equal(-0.5, f.Index, 12);
        double worst = RayError(f, Fan(6, 30));
        _out.WriteLine($"offset {f.Point.Length / Edge(mesh):F3} edges, rays {worst:F3}°");
        Assert.True(f.Point.Length < 0.5 * Edge(mesh));
        Assert.True(worst < 3, $"{worst}°");
    }

    [Theory]
    [InlineData("saddle")]
    [InlineData("catenoid")]
    [InlineData("hyperboloid")]
    [InlineData("enneper")]
    [InlineData("ruled")]
    [InlineData("torus")]
    [InlineData("sphere")]
    [InlineData("ellipsoid")]
    [InlineData("dome")]
    [InlineData("vault")]
    public void SurfacesWithoutFlatPoints_GiveNone(string shape)
    {
        var mesh = AnalyticShapes.Build(shape, 0, 0, 0, 48);
        Assert.Empty(FlatPoints.Find(mesh, PrincipalCurvature.Compute(mesh)));
    }

    [Fact]
    public void AStarWithPositiveCurvature_IsAnUmbilic_NotAFlatPoint()
    {
        // the monkey saddle on a paraboloid: k1 = k2 = 1 at the origin, index −½ as before
        var mesh = Graph((x, y) => 0.5 * (x * x + y * y) + 0.1 * (x * x * x - 3 * x * y * y), 0.5, 60);
        var pc = PrincipalCurvature.Compute(mesh);
        Assert.Contains(Umbilics.Locate(mesh, pc, 3 * Edge(mesh)), d => d.Index < 0 && d.Point.Length < Edge(mesh));
        Assert.Empty(FlatPoints.Find(mesh, pc));
    }

    [Fact]
    public void Answer_DoesNotDependOnPositionOrUnits()
    {
        double c = Math.Cos(0.7), s = Math.Sin(0.7);
        Vec3d Move(Vec3d p) => 1000 * new Vec3d(p.X, c * p.Y - s * p.Z, s * p.Y + c * p.Z) + new Vec3d(5e4, -3e4, 2e3);
        var mesh = Graph((x, y) => 0.3 * (x * x * x - 3 * x * y * y), 1, 41);
        var moved = new MeshData(mesh.Vertices.Select(Move).ToArray(), mesh.Faces);
        var a = Assert.Single(FlatPoints.Find(mesh, PrincipalCurvature.Compute(mesh)));
        var b = Assert.Single(FlatPoints.Find(moved, PrincipalCurvature.Compute(moved)));
        Assert.True((Move(a.Point) - b.Point).Length < 1e-3 * 1000 * Edge(mesh));
        Assert.Equal(6, b.Rays.Length);
        foreach (var r in a.Rays)
        {
            var q = new Vec3d(r.X, c * r.Y - s * r.Z, s * r.Y + c * r.Z);
            Assert.True(b.Rays.Max(t => Vec3d.Dot(t, q)) > Math.Cos(0.5 * Math.PI / 180));
        }
    }

    [Fact]
    public void AsymptoticFamilies_TurnWithTheIndex()
    {
        // both families, combed by the sign of their twist, wind once round the flat point as the index says
        var mesh = Graph((x, y) => 0.3 * (x * x * x * x - 6 * x * x * y * y + y * y * y * y), 1, 80);
        var pc = PrincipalCurvature.Compute(mesh);
        var f = Assert.Single(FlatPoints.Find(mesh, pc));
        var field = AsymptoticCurves.ComputeDirections(pc, mesh, 10);
        var proj = new MeshProjection(mesh);
        foreach (var family in new[] { field.Family1, field.Family2 })
        {
            double turn = 0, last = 0;
            for (int m = 0; m <= 360; m++)
            {
                double t = m * Math.PI / 180;
                var d = family[proj.NearestVertexGlobal(new Vec3d(0.5 * Math.Cos(t), 0.5 * Math.Sin(t), 0))];
                double a = Math.Atan2(d.Y, d.X);
                if (m > 0) turn += Math.IEEERemainder(a - last, Math.PI);
                last = a;
            }
            Assert.Equal(f.Index, turn / (2 * Math.PI), 6);
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void AsymptoticWeb_SeededThere_HasTheSameValence(int n)
    {
        var mesh = Graph((x, y) => 0.3 * Math.Pow(x * x + y * y, n / 2.0) * Math.Cos(n * Math.Atan2(y, x)), 1, 60);
        var pc = PrincipalCurvature.Compute(mesh);
        var f = Assert.Single(FlatPoints.Find(mesh, pc));
        var web = AsymptoticWeb.Build(mesh, pc, new MeshProjection(mesh).NearestVertexGlobal(f.Point), new AsymptoticWeb.Options { Spacing = 0.2 });
        Assert.True(web.Singular);
        Assert.Equal(f.Valence, web.Rays);
    }

    [Fact]
    public void Batwing_HasItsKnownFlatPoints()
    {
        // BatwingSurface: order 1 at C (the centre of the cube), at F on the three-fold axis (0.338 from
        // the centre in x, y and z) and once on each straight half-line (0.60 in x)
        var cube = BatwingSurface.Build(BatwingSurface.Piece.Cube, 2, 16);
        double edge = Edge(cube);
        var f = FlatPoints.Find(cube, PrincipalCurvature.Compute(cube));
        _out.WriteLine(string.Join("; ", f.Select(p => $"{p.Point} {p.Index} {p.Rays.Length}")));
        Assert.Equal(9, f.Length);
        Assert.All(f, p => { Assert.Equal(-0.5, p.Index, 12); Assert.True(p.Resolved); });
        var known = new List<Vec3d> { new Vec3d(0, 0, 0), new Vec3d(0.338, 0.338, 0.338), new Vec3d(-0.338, -0.338, -0.338) };
        foreach (double t in new[] { 0.6, -0.6 }) { known.Add(new Vec3d(t, -t, 0)); known.Add(new Vec3d(0, t, -t)); known.Add(new Vec3d(-t, 0, t)); }
        double worst = known.Max(k => f.Min(p => (p.Point - k).Length));
        _out.WriteLine($"worst {worst / edge:F3} edges");
        Assert.True(worst < 0.5 * edge, $"{worst / edge} edges");

        // E, on the four-fold axis of the star, is of order 2
        var star = BatwingSurface.Build(BatwingSurface.Piece.Star, 2, 16);
        var g = FlatPoints.Find(star, PrincipalCurvature.Compute(star));
        _out.WriteLine(string.Join("; ", g.Select(p => $"{p.Point} {p.Index} {p.Rays.Length}")));
        var e = g.OrderBy(p => p.Point.X * p.Point.X + p.Point.Y * p.Point.Y).First();
        Assert.True(Math.Sqrt(e.Point.X * e.Point.X + e.Point.Y * e.Point.Y) < 0.5 * Edge(star));
        Assert.Equal(-1.0, e.Index, 12);
        Assert.Equal(8, e.Rays.Length);
    }

    [Fact]
    public void Gyroid_HasTheFlatPointOfItsThreeFoldAxis()
    {
        var mesh = AnalyticShapes.Build("gyroid", 0, 0, 0, 24);
        var f = FlatPoints.Find(mesh, PrincipalCurvature.Compute(mesh));
        var c = new Vec3d(Math.PI / 2, Math.PI / 2, Math.PI / 2);
        var p = f.OrderBy(q => (q.Point - c).Length).First();
        Assert.True((p.Point - c).Length < 0.5 * Edge(mesh));
        Assert.Equal(-0.5, p.Index, 12);
        Assert.Equal(6, p.Rays.Length);
    }

    [Fact]
    public void TooCloseToTheBorder_IsNotReported()
    {
        // the flat point is one cell inside the border: no circle of two edges round it
        var mesh = AnalyticShapes.Grid((x, y) => new Vec3d(x, y, 0.3 * (x * x * x - 3 * x * y * y)), -0.05, 1.95, -1, 1, 40, 40);
        Assert.Empty(FlatPoints.Find(mesh, PrincipalCurvature.Compute(mesh)));
    }
}
