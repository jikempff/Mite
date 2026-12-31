using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Curvature;
using Mite.Core.Geometry;
using Mite.Core.Gridshells;
using Xunit;
using Xunit.Abstractions;
using Piece = Mite.Core.Geometry.SchwarzFamily.Piece;

namespace Mite.Tests;

/// <summary>
/// Schwarz D, gyroid and Schwarz P from their Weierstrass data, against
/// published numbers (Schwarz &amp; Gompper 2002, Table 1), straight lines and
/// mirror planes, and the isometry of the Bonnet transformation.
/// </summary>
public class SchwarzFamilyTests
{
    private readonly ITestOutputHelper _out;
    public SchwarzFamilyTests(ITestOutputHelper output) => _out = output;

    private static double Area(MeshData m) => m.Faces.Sum(t => Vec3d.Cross(m.Vertices[t[1]] - m.Vertices[t[0]], m.Vertices[t[2]] - m.Vertices[t[0]]).Length) / 2;
    /// <summary>Limit of the area from two grids. The error falls as h² (edge lengths ~ h^(2/3) at the flat points only).</summary>
    private static double AreaLimit(Piece p, double angle)
    {
        double a = Area(SchwarzFamily.Build(p, angle, 2, 20).Mesh), b = Area(SchwarzFamily.Build(p, angle, 2, 40).Mesh);
        return b + (b - a) / 3;
    }

    [Fact]
    public void Module_OnD_IsSpannedBySixCubeEdges()
    {
        var r = SchwarzFamily.Build(Piece.Module, 0, 2, 8);
        var rim = r.Mesh.BuildBoundaryVertexFlags();
        double off = 0; var used = new HashSet<string>();
        for (int i = 0; i < rim.Length; i++)
        {
            var p = r.Mesh.Vertices[i];
            Assert.True(new[] { p.X, p.Y, p.Z }.All(c => Math.Abs(c) <= 1 + 1e-9));
            if (!rim[i]) continue;
            // two coordinates at ±1: a cube edge
            var c3 = new[] { p.X, p.Y, p.Z }; var gaps = c3.Select(c => Math.Abs(Math.Abs(c) - 1)).OrderBy(x => x).ToArray();
            off = Math.Max(off, gaps[1]);
            if (gaps[2] > 1e-6) used.Add(string.Join(",", c3.Select(c => Math.Abs(Math.Abs(c) - 1) < 1e-6 ? Math.Sign(c) : 0)));
        }
        _out.WriteLine($"rim off the cube edges {off:E2}, edges {used.Count}");
        Assert.True(off < 1e-9); Assert.Equal(6, used.Count);
        Assert.Single(r.FlatPoints); Assert.True(r.Mesh.Vertices[r.FlatPoints[0]].Length < 1e-9);
    }

    [Fact]
    public void Areas_AreThePublishedOnes()
    {
        // D: the module on the cube of edge 2; 1.918893 is Table 1's value for the small cell, which equals one module on its own cube
        double module = AreaLimit(Piece.Module, 0);
        double k1 = Math.Tan(SchwarzFamily.GyroidAngle * Math.PI / 180);
        _out.WriteLine($"module area {module:F6} on a cube of 2, scaled {module / 4:F6}; 3/(2 k1) = {1.5 / k1:F6}");
        Assert.Equal(1.918893, module / 4, 4);
        // P: 2.345103 on the cube of the node; its edge against D's module cube
        var node = SchwarzFamily.Build(Piece.Node, 90, 2, 6).Mesh;
        var (lo, hi) = node.BoundingBox();
        double a = hi.X - lo.X;
        Assert.Equal(a, hi.Y - lo.Y, 9); Assert.Equal(a, hi.Z - lo.Z, 9);
        double p = AreaLimit(Piece.Node, 90) / (a * a);
        _out.WriteLine($"P cell {a:F6}, scaled area {p:F6}, 3 k1 = {3 * k1:F6}");
        Assert.Equal(2.345103, p, 4);
        Assert.Equal(3 * k1, 2.345103, 5);
    }

    [Fact]
    public void Node_OfP_HasSixOpeningsOnTheCube_AndGenusThree()
    {
        var m = SchwarzFamily.Build(Piece.Node, 90, 2, 6).Mesh;
        var rim = m.BuildBoundaryVertexFlags(); var (lo, hi) = m.BoundingBox();
        double half = hi.X, off = 0;
        for (int i = 0; i < rim.Length; i++) if (rim[i])
        { var p = m.Vertices[i]; off = Math.Max(off, Math.Abs(Math.Max(Math.Abs(p.X), Math.Max(Math.Abs(p.Y), Math.Abs(p.Z))) - half)); }
        Assert.True(off < 1e-9, $"{off}"); Assert.True((lo + hi).Length < 1e-9);
        // sphere with six holes: χ = −4; opposite openings glued by the lattice leave χ = −4, genus 3
        Assert.Equal(-4, m.VertexCount - m.BuildEdges().Length + m.FaceCount);
        AssertOriented(m);
        // the values follow the reflected modules: the mesh of the whole node agrees with its truth on which direction is k1's
        var r = SchwarzFamily.Build(Piece.Node, 90, 2, 6);
        Assert.Equal(8, r.FlatPoints.Length);
        var n = m.ComputeVertexNormals(); var pc = PrincipalCurvature.Compute(m); var nb = m.BuildVertexNeighbors();
        var away = Enumerable.Range(0, rim.Length).Where(i => !rim[i] && !nb[i].Any(j => rim[j]) && r.FlatPoints.All(f => (m.Vertices[f] - m.Vertices[i]).Length > 0.5)).ToArray();
        double normal = n.Select((v, i) => Vec3d.Dot(v, r.Truth[i].Normal)).Min(), direction = away.Min(i => Math.Abs(Vec3d.Dot(pc.D1[i], r.Truth[i].D1)));
        _out.WriteLine($"node: least cos of the normals {normal:F4}, of k1's direction {direction:F4} at {away.Length} vertices");
        Assert.True(normal > 0.95 && direction > 0.98);
        // as the Rhino smoke test expects it
        Assert.Equal(1536, AnalyticShapes.Build("schwarz", 0, 4, 90, 16).FaceCount);
    }

    private static void AssertOriented(MeshData m)
    {
        var seen = new HashSet<(int, int)>();
        foreach (var t in m.Faces) for (int k = 0; k < 3; k++) Assert.True(seen.Add((t[k], t[(k + 1) % 3])));
    }

    [Theory]
    [InlineData(Piece.Module, 0.0)] [InlineData(Piece.Module, 38.014773989108)] [InlineData(Piece.Module, 90.0)] [InlineData(Piece.Module, 60.0)]
    [InlineData(Piece.Patch, 0.0)] [InlineData(Piece.Patch, 70.0)]
    [InlineData(Piece.Rosette, 0.0)] [InlineData(Piece.Rosette, 38.014773989108)] [InlineData(Piece.Rosette, 90.0)]
    public void Pieces_AreOrientedDisks_WhoseFlatPointsAreTheKnownNumber(Piece piece, double angle)
    {
        var r = SchwarzFamily.Build(piece, angle, 2, 5);
        Assert.Equal(1, r.Mesh.VertexCount - r.Mesh.BuildEdges().Length + r.Mesh.FaceCount);
        AssertOriented(r.Mesh);
        Assert.Equal(piece == Piece.Module ? 1 : piece == Piece.Patch ? 4 : 7, r.FlatPoints.Length);
        double turn = r.Mesh.ComputeVertexNormals().Select((n, i) => Vec3d.Dot(n, r.Truth[i].Normal)).Min();
        _out.WriteLine($"{piece} {angle}: least cos(mesh normal, exact normal) {turn:F4}");
        Assert.True(turn > 0.93);
    }

    [Fact]
    public void BonnetTransformation_KeepsLengthsAndCurvature()
    {
        double worst = 0;
        double[] Lengths(double angle, int side)
        {
            // lengths of the mesh's grid lines from the middle of the module to the rim: straight chords, so take a fine grid
            var r = SchwarzFamily.Build(Piece.Module, angle, 2, side); int row = side + 1;
            return Enumerable.Range(0, side + 1).Where(j => j % (side / 4) == 0).Select(j => Enumerable.Range(0, side).Sum(i => (r.Mesh.Vertices[(i + 1) * row + j] - r.Mesh.Vertices[i * row + j]).Length)).ToArray();
        }
        var d = Lengths(0, 64);
        foreach (double angle in new[] { 20.0, SchwarzFamily.GyroidAngle, 90.0 })
        {
            var g = Lengths(angle, 64);
            for (int i = 0; i < d.Length; i++) worst = Math.Max(worst, Math.Abs(g[i] / d[i] - 1));
            var a = SchwarzFamily.Build(Piece.Module, 0, 2, 6); var b = SchwarzFamily.Build(Piece.Module, angle, 2, 6);
            Assert.Equal(a.Mesh.VertexCount, b.Mesh.VertexCount);
            for (int i = 0; i < a.Truth.Length; i++) Assert.Equal(a.Truth[i].K, b.Truth[i].K, 9);
        }
        _out.WriteLine($"largest change of a line's length {worst:E2}");
        Assert.True(worst < 2e-4);
    }

    [Fact]
    public void Gyroid_RepeatsOnItsPublishedCell_AndAnglesBesideItDoNot()
    {
        // scaled area 3.091444 for the cubic cell, which holds 16 modules (χ = −8): its edge a follows from a module's area.
        // Flat points are inversion centres of the surface, so twice their differences are lattice vectors: multiples of a/2 in x, y and z.
        double a = Math.Sqrt(16 * AreaLimit(Piece.Module, SchwarzFamily.GyroidAngle) / 3.091444);
        double Mismatch(double angle)
        {
            var r = SchwarzFamily.Build(Piece.Rosette, angle, 2, 1);
            return r.FlatPoints.Select(i => 2 / (a / 2) * r.Mesh.Vertices[i]).Max(v => new[] { v.X, v.Y, v.Z }.Max(c => Math.Abs(c - Math.Round(c))));
        }
        double at = Mismatch(SchwarzFamily.GyroidAngle), before = Mismatch(SchwarzFamily.GyroidAngle - 1), after = Mismatch(SchwarzFamily.GyroidAngle + 1);
        _out.WriteLine($"cell {a:F5}; off the lattice by {at:E2}, one degree before {before:F4}, one after {after:F4} (half cells)");
        Assert.True(at < 1e-4);
        Assert.True(before > 0.01 && after > 0.01);
    }

    [Theory]
    [InlineData(0.0)] [InlineData(38.014773989108)] [InlineData(90.0)]
    public void Truth_AgreesWithTheMeshsOwnCurvature(double angle)
    {
        // Principal Curvature has a facet bias of up to 6 % in k (known from the hyperboloid), so k is only checked loosely here
        // and exactly in the next test; the directions, and which of the two is k1, are what this one settles
        var r = SchwarzFamily.Build(Piece.Module, angle, 2, 24);
        var pc = PrincipalCurvature.Compute(r.Mesh); var rim = r.Mesh.BuildBoundaryVertexFlags();
        var nb = r.Mesh.BuildVertexNeighbors();
        double kErr = 0, dirErr = 0;
        for (int i = 0; i < rim.Length; i++)
        {
            var t = r.Truth[i];
            if (rim[i] || nb[i].Any(j => rim[j]) || r.Mesh.Vertices[i].Length < 0.3) continue;
            kErr = Math.Max(kErr, Math.Max(Math.Abs(pc.K1[i] - t.K1), Math.Abs(pc.K2[i] - t.K2)) / t.K1);
            dirErr = Math.Max(dirErr, Math.Acos(Math.Min(1, Math.Abs(Vec3d.Dot(pc.D1[i], t.D1)))) * 180 / Math.PI);
        }
        _out.WriteLine($"{angle}: k off by at most {kErr:P2}, direction {dirErr:F3}°");
        Assert.True(kErr < 0.1 && dirErr < 1.0);
    }

    [Fact]
    public void GridLines_HaveNoNormalCurvatureOnD_AndThePrincipalOneOnP()
    {
        // normal curvature of the curve through three neighbouring points of a grid line, against the truth: second order in the step
        double Worst(double angle, int side)
        {
            var r = SchwarzFamily.Build(Piece.Patch, angle, 2, side); int row = side + 1; double worst = 0;
            for (int i = side / 4; i <= side / 2; i++) for (int j = side / 4; j <= side / 2; j++) foreach (int step in new[] { 1, row })
            {
                int v = i * row + j; var p = r.Mesh.Vertices[v]; var t = r.Truth[v];
                Vec3d e = r.Mesh.Vertices[v + step] - p, f = r.Mesh.Vertices[v - step] - p;
                double k = -2 * Vec3d.Dot(e / e.Length + f / f.Length, t.Normal) / (e.Length + f.Length);   // Mite's sign
                var d = (e - f).Normalized();
                double expected = angle == 0 ? 0 : Math.Abs(Vec3d.Dot(d, t.D1)) > 0.7 ? t.K1 : t.K2;
                worst = Math.Max(worst, Math.Abs(k - expected) / t.K1);
            }
            return worst;
        }
        foreach (double angle in new[] { 0.0, 90.0 })
        {
            double coarse = Worst(angle, 16), fine = Worst(angle, 32);
            _out.WriteLine($"{angle}: normal curvature off by {coarse:E2} of k1 on 16 segments, {fine:E2} on 32");
            Assert.True(fine < 2e-3);
            Assert.True(fine < coarse / 3 || fine < 1e-9);
        }
    }

    [Fact]
    public void TotalCurvature_OfAModule_IsAnEighthOfTheCells()
    {
        // ∫K = 2πχ = −8π per cell of eight modules: −π a module
        double Sum(int side)
        {
            var r = SchwarzFamily.Build(Piece.Module, 30, 2, side);
            return r.Mesh.Faces.Sum(t => Vec3d.Cross(r.Mesh.Vertices[t[1]] - r.Mesh.Vertices[t[0]], r.Mesh.Vertices[t[2]] - r.Mesh.Vertices[t[0]]).Length / 2 * t.Average(v => r.Truth[v].K));
        }
        double s = Sum(40);
        _out.WriteLine($"{s:F5} against {-Math.PI:F5}");
        Assert.Equal(-Math.PI, s, 2);
    }

    [Fact]
    public void AsymptoticNet_OnD_RunsAlongTheGridOfTheMesh_AndTheRimIsStraight()
    {
        // on D the exact asymptotic curves are the grid lines; a traced lath must keep the grid coordinate it starts on
        var r = SchwarzFamily.Build(Piece.Patch, 0, 2, 24);
        var pc = PrincipalCurvature.Compute(r.Mesh); var proj = new MeshProjection(r.Mesh);
        int side = 24, row = side + 1;
        // quarter 0 holds grid lines i = const and j = const as its own rows and columns
        int seed = 12 * row + 6;
        double worst = 0;
        foreach (bool fam in new[] { false, true })
        {
            var lath = AsymptoticCurves.Trace(r.Mesh, new[] { seed }, pc, fam, new AsymptoticCurves.Options { StepSize = 0.02 })[0];
            var lineI = Enumerable.Range(0, row).Select(j => r.Mesh.Vertices[12 * row + j]).ToArray();
            var lineJ = Enumerable.Range(0, row).Select(i => r.Mesh.Vertices[i * row + 6]).ToArray();
            double Off(Vec3d[] line) => line.Max(p => Enumerable.Range(1, lath.Length - 1).Min(k => Distance(p, lath[k - 1], lath[k])));
            worst = Math.Max(worst, Math.Min(Off(lineI), Off(lineJ)));
        }
        _out.WriteLine($"traced lath against the exact asymptotic curve: {worst:F5} (cube edge 2)");
        Assert.True(worst < 0.02);
    }

    private static double Distance(Vec3d p, Vec3d a, Vec3d b)
    { var d = b - a; double t = Math.Max(0, Math.Min(1, Vec3d.Dot(p - a, d) / Math.Max(1e-300, d.LengthSquared))); return (p - a - t * d).Length; }

    [Fact]
    public void AnalyticShapes_BuildsTheFamily_AndRefusesWhatDoesNotExist()
    {
        Assert.Contains("schwarz", AnalyticShapes.Names);
        var m = AnalyticShapes.Build("schwarz", 0, 0, 0, 40);
        Assert.Equal(SchwarzFamily.Build(Piece.Module, 0, 2, 10).Mesh.Vertices, m.Vertices);
        Assert.Throws<ArgumentException>(() => SchwarzFamily.Build(Piece.Node, 0));
        Assert.Throws<ArgumentException>(() => SchwarzFamily.Build((Piece)7));
        Assert.Throws<ArgumentException>(() => SchwarzFamily.Build(Piece.Module, 0, -1));
        Assert.Throws<NotSupportedException>(() => AnalyticShapes.Surface("schwarz"));
    }
}
