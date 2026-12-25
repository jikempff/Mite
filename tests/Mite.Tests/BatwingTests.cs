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
/// Schoen's Batwing against what is known exactly or published: the straight
/// lines on it (Lord &amp; Mackay 2003), its symmetry, genus 25, the total
/// curvature by Gauss–Bonnet, Brakke's adjoint parameter 0.45208 and the
/// published area per cubic cell.
/// </summary>
public class BatwingTests
{
    private readonly ITestOutputHelper _out;
    public BatwingTests(ITestOutputHelper output) => _out = output;

    private static double Angle(Vec3d a, Vec3d b) =>
        Math.Acos(Math.Min(1, Math.Abs(Vec3d.Dot(a.Normalized(), b.Normalized())))) * 180 / Math.PI;

    private static int[][] Grid(int n) => BatwingSurface.Solve(n).Faces;

    [Fact]
    public void AdjointParameter_ClosesThePeriod_WhereBrakkePutsIt()
    {
        double Root(int n)
        {
            var faces = Grid(n);
            double Gap(double a) { BatwingSurface.FromAdjoint(a, n, faces, out double g); return g; }
            double lo = 0.44, hi = 0.46, glo = Gap(lo), ghi = Gap(hi);
            Assert.True(glo * ghi < 0);
            for (int k = 0; k < 6; k++)
            {
                double mid = lo + (hi - lo) * glo / (glo - ghi), g = Gap(mid);
                if (Math.Abs(g) < 1e-10) return mid;
                if (g * glo > 0) { lo = mid; glo = g; } else { hi = mid; ghi = g; }
            }
            return Math.Abs(glo) < Math.Abs(ghi) ? lo : hi;
        }
        double a16 = Root(16), a32 = Root(32), limit = a32 + (a32 - a16) / 3;
        _out.WriteLine($"a16 {a16:F6} a32 {a32:F6} limit {limit:F6}");
        Assert.True(Math.Abs(limit - BatwingSurface.AdjointParameter) < 5e-5, $"{limit:F6}");
    }

    [Fact]
    public void Patch_IsTheUnstableCriticalPointOfArea_AndConvergesToSecondOrder()
    {
        var p = new[] { 16, 32, 64 }.Select(BatwingSurface.Solve).ToArray();
        foreach (var q in p)
        {
            _out.WriteLine($"{q.Side}: residual {q.Residual:E1} desc {q.DescendingDirections} E {q.E.X / 4:F6} F {q.F.X / 4:F6} area {6 * q.Area:F6}");
            Assert.True(q.Residual < 1e-7);
            Assert.Equal(1, q.DescendingDirections);
            int n = q.Side, m = n + 1;
            for (int k = 0; k <= n; k++)
            {
                Assert.Equal(q.Vertices[k].Y, q.Vertices[k].Z, 14);                      // E F in y = z
                Assert.Equal(0, q.Vertices[k * m].Z, 14);                                // E V in z = 0
                Assert.Equal(q.Vertices[k * m + n].X, q.Vertices[k * m + n].Y, 14);      // F C in x = y
                var l = q.Vertices[n * m + k];                                           // V C on the straight line
                Assert.Equal(1, l.Y, 14); Assert.Equal(2, l.X + l.Z, 14);
            }
            Assert.Equal(0, (q.V - new Vec3d(2, 1, 0)).Length, 14);
            Assert.Equal(0, (q.C - new Vec3d(1, 1, 1)).Length, 14);
            // both halves of the tetrahedron stay in it
            Assert.All(q.Vertices, x => Assert.True(x.X <= 2 + 1e-12 && x.X >= x.Y - 1e-12 && x.Y >= x.Z - 1e-12 && x.Z >= -1e-12));
        }
        // halving the edges cuts the change to about a quarter
        double r1 = (p[1].Area - p[0].Area) / (p[2].Area - p[1].Area), r2 = (p[1].E.X - p[0].E.X) / (p[2].E.X - p[1].E.X);
        double limit = 6 * (p[2].Area + (p[2].Area - p[1].Area) / 3);
        _out.WriteLine($"ratios {r1:F2} {r2:F2}, area {limit:F5}");
        Assert.InRange(r1, 3, 6); Assert.InRange(r2, 3, 9);
        // Lord & Mackay's 5.022 comes from a coarse Evolver mesh, high by their own account
        Assert.InRange(limit, 5.022 * 0.995, 5.022);
    }

    [Theory]
    [InlineData(BatwingSurface.Piece.Cube, 12, 1, -3)]
    [InlineData(BatwingSurface.Piece.Star, 8, 1, 1)]
    [InlineData(BatwingSurface.Piece.Wing, 2, 1, 1)]
    [InlineData(BatwingSurface.Piece.Node, 48, 12, -10)]
    public void Pieces_AreWeldedOrientedManifolds(BatwingSurface.Piece piece, int patches, int loops, int euler)
    {
        var mesh = BatwingSurface.Build(piece, 2, 8);
        Assert.Equal(patches * 2 * 64, mesh.FaceCount);
        var directed = new HashSet<(int, int)>();
        foreach (var f in mesh.Faces) for (int k = 0; k < 3; k++) Assert.True(directed.Add((f[k], f[(k + 1) % 3])), "inconsistent orientation or non-manifold edge");
        var rim = directed.Where(e => !directed.Contains((e.Item2, e.Item1))).ToDictionary(e => e.Item1, e => e.Item2);
        int count = 0; var seen = new HashSet<int>();
        foreach (int s in rim.Keys) { if (!seen.Add(s)) continue; count++; for (int v = rim[s]; v != s; v = rim[v]) seen.Add(v); }
        int edges = (directed.Count + rim.Count) / 2, chi = mesh.VertexCount - edges + mesh.FaceCount;
        _out.WriteLine($"{piece}: V {mesh.VertexCount} F {mesh.FaceCount} chi {chi} loops {count}");
        Assert.Equal(loops, count);
        Assert.Equal(euler, chi);   // the node is a sphere with twelve openings, the star and the wing are disks
        Assert.All(mesh.Vertices, p => Assert.True(Math.Abs(p.X) < 2.0001 && Math.Abs(p.Y) < 2.0001 && Math.Abs(p.Z) < 2.0001));
        if (piece == BatwingSurface.Piece.Node)
        {
            // two nodes per cubic cell glued along the straight half-lines: 48 of them, 8 + 12 ends → χ = −48, genus 25
            int perCell = 2 * chi + 20 - 48;
            Assert.Equal(-48, perCell);
            Assert.Equal(25, 1 - perCell / 2);
            // the whole rim is straight lines
            foreach (int v in rim.Keys)
            {
                var a = new[] { mesh.Vertices[v].X, mesh.Vertices[v].Y, mesh.Vertices[v].Z }.Select(Math.Abs).OrderBy(t => t).ToArray();
                Assert.True(Math.Abs(a[1] - 1) < 1e-12 && Math.Abs(a[0] + a[2] - 2) < 1e-12);
            }
        }
    }

    [Fact]
    public void Curvature_IsMinimal_WithTheKnownDirectionsOnLineAndMirrors()
    {
        var mesh = BatwingSurface.Build(BatwingSurface.Piece.Cube, 2, 16);
        var rim = mesh.BuildBoundaryVertexFlags();
        var inside = Enumerable.Range(0, mesh.VertexCount).Where(i => !rim[i]).ToArray();
        var H = MeanCurvature.Compute(mesh).Values; var K = GaussianCurvature.Compute(mesh); var pc = PrincipalCurvature.Compute(mesh);
        // Vertices may sit off the best place along the surface, so the Laplacian keeps a tangential rest that
        // MeanCurvature counts; the normal component is what the solver sets to zero
        var hn = MeanCurvature.Compute(mesh).CurvatureNormals; var nrm = mesh.ComputeVertexNormals();
        double normalH = inside.Max(i => Math.Abs(Vec3d.Dot(hn[i], nrm[i])));
        double worstH = inside.Max(i => Math.Abs(H[i])), k1 = inside.Average(i => Math.Abs(pc.K1[i]));
        int positive = inside.Count(i => K[i] > 1e-6);
        // Straight lines of the surface through the centre (1,1,1) → origin of the piece, along (1, 0, −1) and its images
        var field = AsymptoticCurves.ComputeDirections(pc);
        double lineWorst = 0, mirrorWorst = 0; int onLine = 0, onMirror = 0;
        foreach (int i in inside)
        {
            var p = mesh.Vertices[i];
            if (Math.Abs(p.Y) < 1e-9 && Math.Abs(p.X + p.Z) < 1e-9 && p.Length > 0.3 && p.Length < 1.1)
            {
                var d = new Vec3d(1, 0, -1); onLine++;
                lineWorst = Math.Max(lineWorst, Math.Min(Angle(field.Family1[i], d), Angle(field.Family2[i], d)));
            }
            // The mirror x = y is crossed at right angles, its trace is a line of curvature
            if (Math.Abs(p.X - p.Y) < 1e-9 && Math.Sqrt(Math.Abs(K[i])) > 0.5 && Math.Abs(p.X - p.Z) > 0.05)
            {
                var d = new Vec3d(1, -1, 0); onMirror++;
                mirrorWorst = Math.Max(mirrorWorst, Math.Min(Angle(pc.D1[i], d), Angle(pc.D2[i], d)));
            }
        }
        _out.WriteLine($"normal H {normalH:E2} mean {inside.Average(i => Math.Abs(H[i])):E2} H {worstH:E2} k1 {k1:F3} positive {positive}/{inside.Length} line {lineWorst:F3} ({onLine}) mirror {mirrorWorst:F3} ({onMirror})");
        Assert.True(normalH < 1e-3 * k1, $"normal part of H {normalH:E2}");
        Assert.True(worstH < 0.05 * k1, $"worst |H| {worstH:E2}, mean k1 {k1:F3}");
        Assert.Equal(0, positive);
        Assert.True(onLine >= 16 && onMirror >= 30);
        Assert.True(lineWorst < 1, $"{lineWorst:F2}°"); Assert.True(mirrorWorst < 1, $"{mirrorWorst:F2}°");
    }

    [Fact]
    public void TotalCurvature_OfTheNode_IsMinus48Pi()
    {
        // Gauss–Bonnet on a patch: 2π − (3/4 + 2/3 + 5/6 + 3/4) π = −π; the node has 48. The rim (straight lines, no
        // geodesic curvature) turns only at its corners: 60° at the eight C, 90° at the V
        var mesh = BatwingSurface.Build(BatwingSurface.Piece.Node, 2, 16);
        var rim = mesh.BuildBoundaryVertexFlags();
        var angle = new double[mesh.VertexCount];
        foreach (var f in mesh.Faces) for (int k = 0; k < 3; k++)
        {
            Vec3d u = mesh.Vertices[f[(k + 1) % 3]] - mesh.Vertices[f[k]], v = mesh.Vertices[f[(k + 2) % 3]] - mesh.Vertices[f[k]];
            angle[f[k]] += Math.Atan2(Vec3d.Cross(u, v).Length, Vec3d.Dot(u, v));
        }
        double inside = Enumerable.Range(0, mesh.VertexCount).Where(i => !rim[i]).Sum(i => 2 * Math.PI - angle[i]);
        _out.WriteLine($"{inside / Math.PI:F4} pi");
        Assert.InRange(inside / Math.PI, -48.0, -46.5);   // the half facets on the rim are left out
    }

    [Fact]
    public void FlatPoints_AddUpToGenus25()
    {
        // Orders of the zeros of the Hopf differential per cubic cell: 4 (g − 1) = 96. E: 12 points of order 2
        // (four mirrors), F: 16 and C: 8 of order 1 (three mirrors); Gauss–Bonnet on the patch leaves one more
        // point of order 1 on its sides, 48 per cell. It lies on the straight line
        Assert.Equal(4 * (25 - 1), 12 * 2 + 16 + 8 + 48);
        var mesh = BatwingSurface.Build(BatwingSurface.Piece.Cube, 2, 32);
        var K = GaussianCurvature.Compute(mesh);
        var line = Enumerable.Range(0, mesh.VertexCount)
            .Where(i => Math.Abs(mesh.Vertices[i].Y) < 1e-9 && Math.Abs(mesh.Vertices[i].X + mesh.Vertices[i].Z) < 1e-9 && mesh.Vertices[i].X > 0.05 && mesh.Vertices[i].X < 0.99)
            .OrderBy(i => mesh.Vertices[i].X).ToArray();
        Assert.All(line, i => Assert.True(K[i] < 0));
        int at = Enumerable.Range(1, line.Length - 2).Single(q => K[line[q]] > K[line[q - 1]] && K[line[q]] > K[line[q + 1]]);
        double before = line.Take(at).Min(i => K[i]), after = line.Skip(at).Min(i => K[i]);
        _out.WriteLine($"flat at {mesh.Vertices[line[at]].X:F3} K {K[line[at]]:F4} between {before:F2} and {after:F2}");
        Assert.InRange(mesh.Vertices[line[at]].X, 0.57, 0.63);
        Assert.True(-K[line[at]] < 0.02 * -after && -K[line[at]] < 0.001 * -before);
    }

    [Fact]
    public void Shape_ThroughAnalyticShapes_KeepsItsSizeAtAnyResolution()
    {
        Assert.Contains("batwing", AnalyticShapes.Names);
        foreach (int res in new[] { 8, 24, 40, 80 })
        {
            var mesh = AnalyticShapes.Build("batwing", 3, 1, 0, res);
            Assert.Equal(1.5, mesh.Vertices.Max(p => p.X), 6);
            Assert.Equal(-1.5, mesh.Vertices.Min(p => p.Z), 6);
            Assert.Equal(12 * 2 * (res / 4) * (res / 4), mesh.FaceCount);
        }
        // Coarse meshes are thinned from a finer solution: their vertices are vertices of it
        var coarse = BatwingSurface.Build(BatwingSurface.Piece.Wing, 2, 4); var fine = BatwingSurface.Build(BatwingSurface.Piece.Wing, 2, 16);
        Assert.All(coarse.Vertices, p => Assert.True(fine.Vertices.Min(q => (p - q).Length) < 1e-12));
        Assert.Throws<ArgumentException>(() => AnalyticShapes.Build("batwing", 0, 7));
        Assert.Throws<NotSupportedException>(() => AnalyticShapes.Surface("batwing"));
    }

    [Theory]
    [InlineData(BatwingSurface.Piece.Cube)]
    [InlineData(BatwingSurface.Piece.Star)]
    public void AsymptoticNet_RunsOnThePiece(BatwingSurface.Piece piece)
    {
        var mesh = BatwingSurface.Build(piece, 2, 16);
        var net = MinimalSurfaceCatalogueTests.NetOn(mesh, 0.2);
        _out.WriteLine($"{piece}: {net.a.Count} + {net.b.Count}, ends {net.border} border {net.onCurve} on curve {net.floating} floating of {net.ends}, wrong {net.wrongFamily}/{net.samples}");
        Assert.True(net.a.Count >= 8 && net.b.Count >= 8);
        // Every end lies on the rim, on another curve, or next to the flat point F on a three-fold axis, where the
        // surface has no asymptotic directions (F is at 0.662 of [0, 2], ±0.338 from the centre of the cube)
        var rim = new List<(Vec3d a, Vec3d b)>();
        var open = new HashSet<(int, int)>();
        foreach (var f in mesh.Faces) for (int k = 0; k < 3; k++) { int u = f[k], v = f[(k + 1) % 3]; if (!open.Remove((v, u))) open.Add((u, v)); }
        foreach (var (u, v) in open) rim.Add((mesh.Vertices[u], mesh.Vertices[v]));
        double To(Vec3d e, Vec3d p, Vec3d q)
        {
            var d = q - p; double t = Math.Max(0, Math.Min(1, Vec3d.Dot(e - p, d) / Math.Max(d.LengthSquared, 1e-30)));
            return (p + t * d - e).Length;
        }
        var all = net.a.Concat(net.b).ToList();
        int atFlat = 0;
        foreach (var c in all) foreach (var e in new[] { c[0], c[c.Length - 1] })
        {
            if (rim.Min(r => To(e, r.a, r.b)) < 1e-3) continue;
            if (all.Where(l => !ReferenceEquals(l, c)).Min(l => Enumerable.Range(0, l.Length - 1).Min(i => To(e, l[i], l[i + 1]))) < 1e-6) continue;
            atFlat++;
            double f = 0.338 * Math.Sign(e.X), d = (e - new Vec3d(f, f, f)).Length;
            Assert.True(piece == BatwingSurface.Piece.Cube && d < 0.1, $"free end at {e.X:F3} {e.Y:F3} {e.Z:F3}, {d:F3} from F");
        }
        _out.WriteLine($"{atFlat} ends stop next to F");
        Assert.True(atFlat <= 6);
        Assert.True(net.wrongFamily <= net.samples / 200);
    }
}
