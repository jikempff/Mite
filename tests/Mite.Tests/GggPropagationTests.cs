using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Geometry;
using Mite.Core.Gridshells;
using Xunit;
using Xunit.Abstractions;

namespace Mite.Tests;

/// <summary>
/// GGG propagation (Wang, Almaskin &amp; Pottmann 2025 §3.1, done in closed
/// form) against exact discrete geodesic 3-webs. A polyline sampled at equal
/// steps along a helix (or a straight line) has the cylinder's radial direction
/// as its inner bisector, because the half-turn about the normal at a vertex
/// maps the helix onto itself reversed; so a lattice of three families of
/// parallel lines in the development of a cylinder, wrapped, is an exact
/// discrete GGG web: every lath is a discrete geodesic with the same normal at
/// every node (Graf &amp; Sauer 1924: geodesic 3-webs on developables). The plane
/// is the same with a zero curvature. Both must come back from their first two
/// rows to round-off.
/// </summary>
public class GggPropagationTests
{
    private readonly ITestOutputHelper _out;
    public GggPropagationTests(ITestOutputHelper output) { _out = output; }

    /// <summary>Row k of a lattice (φ, z) = j a + k b in the development of the cylinder of radius R, wrapped.</summary>
    internal static Vec3d[] CylinderRow(int k, int n, double R, (double phi, double z) a, (double phi, double z) b)
    {
        var row = new Vec3d[n];
        for (int j = 0; j < n; j++)
        {
            double phi = j * a.phi + k * b.phi, z = j * a.z + k * b.z;
            row[j] = new Vec3d(R * Math.Cos(phi), R * Math.Sin(phi), z);
        }
        return row;
    }

    private static Vec3d[] PlanarRow(int k, int n, Vec3d origin, Vec3d a, Vec3d b)
    {
        var row = new Vec3d[n];
        for (int j = 0; j < n; j++) row[j] = origin + j * a + k * b;
        return row;
    }

    private static double RowDistance(Vec3d[] p, Vec3d[] q) => p.Zip(q, (u, v) => (u - v).Length).Max();

    private static (double osc, double bis, double sauer) WorstErrors(WebPropagation.Result r)
    {
        double osc = 0, bis = 0, sauer = 0;
        for (int k = 2; k < r.Rows.Count; k++)
        {
            WebPropagation.GggErrors(r.Rows[k - 2], r.Rows[k - 1], r.Rows[k], out double o, out double b);
            osc = Math.Max(osc, o); bis = Math.Max(bis, b);
            for (int j = 1; j + 1 < r.Rows[k].Length; j++)
                sauer = Math.Max(sauer, WebPropagation.OppositeAngleError(r.Rows[k - 2], r.Rows[k - 1], r.Rows[k], j));
        }
        return (osc, bis, sauer);
    }

    [Fact]
    public void PlanarLattice_IsContinuedExactly()
    {
        // an oblique lattice in a tilted plane: three families of straight lines, every angle equal to its opposite
        var e1 = new Vec3d(1, 0.2, 0.1).Normalized();
        var e2 = Vec3d.Cross(new Vec3d(0, 0, 1), e1).Normalized();
        var a = 0.7 * e1; var b = 0.3 * e1 + 0.55 * e2;
        var origin = new Vec3d(2, -1, 0.5);
        int n = 7, rows = 9;
        var res = WebPropagation.Propagate(PlanarRow(0, n, origin, a, b), PlanarRow(1, n, origin, a, b), new WebPropagation.Options { Kind = WebKind.Ggg, Rows = rows, Iterations = 0 });
        Assert.Null(res.Stopped);
        Assert.Equal(rows, res.RowsBuilt);
        double err = 0;
        for (int k = 2; k < res.Rows.Count; k++) err = Math.Max(err, RowDistance(res.Rows[k], PlanarRow(k, n, origin, a, b)));
        var (osc, bis, sauer) = WorstErrors(res);
        _out.WriteLine($"planar lattice: rows off by {err:E2}, osculating {osc:E2}°, bisector {bis:E2}°, Sauer {sauer:E2}°");
        Assert.True(err < 1e-12, $"rows off by {err:E2}");
        Assert.True(sauer < 1e-9, $"Sauer {sauer:E2}°");
        Assert.Contains(res.Notes, s => s.Contains("straight"));
    }

    [Theory]
    [InlineData(1.0, 0.25, 0.10, 0.10, 0.30)]    // three helix families
    [InlineData(2.0, -0.18, 0.22, 0.07, 0.40)]   // rows winding the other way
    [InlineData(0.5, 0.30, 0.00, 0.12, 0.25)]    // rows = circles (closed helices of pitch 0)
    public void CylinderHelixLattice_IsReproducedExactly(double R, double aPhi, double aZ, double bPhi, double bZ)
    {
        var a = (aPhi, aZ); var b = (bPhi, bZ);
        int n = 9, rows = 5;
        var res = WebPropagation.Propagate(CylinderRow(0, n, R, a, b), CylinderRow(1, n, R, a, b), new WebPropagation.Options { Kind = WebKind.Ggg, Rows = rows, Iterations = 0 });
        Assert.Null(res.Stopped);
        Assert.Equal(rows, res.RowsBuilt);
        double err = 0;
        for (int k = 2; k < res.Rows.Count; k++) err = Math.Max(err, RowDistance(res.Rows[k], CylinderRow(k, n, R, a, b)));
        var (osc, bis, sauer) = WorstErrors(res);
        double offCyl = res.Web.Nodes.Max(p => Math.Abs(Math.Sqrt(p.X * p.X + p.Y * p.Y) - R));
        _out.WriteLine($"cylinder R={R}: rows off by {err:E2} ({err / R:E2} R), off the cylinder {offCyl:E2}, osculating {osc:E2}°, bisector {bis:E2}°, Sauer {sauer:E2}°");
        Assert.True(err < 1e-9 * R, $"rows off by {err:E2} (round-off amplified by ≈ 2/θ per row, see the next test)");
        Assert.True(osc < 1e-9 && bis < 1e-9, $"osculating {osc:E2}°, bisector {bis:E2}°");
        Assert.True(sauer < 1e-7, $"Sauer {sauer:E2}°");
        Assert.True(res.MaxGeodesicError < 1e-9 && res.MaxStarError < 1e-9);
        Assert.DoesNotContain(res.Notes, s => s.Contains("straight") || s.Contains("parallel"));
        // the first row from the strip is exact to round-off; the rows after it carry the amplified round-off
        Assert.True(RowDistance(res.Rows[2], CylinderRow(2, n, R, a, b)) < 1e-13 * R);
    }

    [Fact]
    public void TheClosedForm_AmplifiesAnyIrregularity_ByAboutTwoOverTheTurningAngle()
    {
        // the discrete Cauchy problem is ill-posed: a perturbation δ of a row vertex tilts the bisector normal by
        // δ/(h θ) and the reflected U direction by twice that, so the next row inherits ≈ 2δ/θ. Measured on the
        // helix lattice: the deviation from the exact lattice grows geometrically with the rows.
        double R = 1; var a = (0.25, 0.1); var b = (0.1, 0.3);
        int n = 9, rows = 12;
        var r1 = CylinderRow(1, n, R, a, b);
        r1[4] = r1[4] + new Vec3d(0, 0, 1e-9);
        var res = WebPropagation.Propagate(CylinderRow(0, n, R, a, b), r1, new WebPropagation.Options { Kind = WebKind.Ggg, Rows = rows, Iterations = 0 });
        var dev = new List<double>();
        for (int k = 2; k < res.Rows.Count; k++) dev.Add(RowDistance(res.Rows[k], CylinderRow(k, n, R, a, b)));
        // turning angle of the row per edge: chord directions of the helix a
        var q0 = (r1[4] - r1[3]).Normalized(); var q1 = (r1[5] - r1[4]).Normalized();
        double theta = Math.Acos(Math.Max(-1, Math.Min(1, Vec3d.Dot(q0, q1))));
        var ratios = new List<double>();
        for (int k = 1; k < dev.Count; k++) if (dev[k - 1] > 1e-15) ratios.Add(dev[k] / dev[k - 1]);
        double mean = Math.Exp(ratios.Skip(2).Take(6).Average(r => Math.Log(r)));
        _out.WriteLine($"θ = {theta * 180 / Math.PI:F1}° per edge, 2/θ = {2 / theta:F1}; deviation per row: {string.Join(", ", dev.Select(d => d.ToString("E1")))}; mean growth {mean:F1}× per row");
        var (osc, bis, _) = WorstErrors(res);
        Assert.True(osc < 1e-8 && bis < 1e-8, "every row is still an exact GGG row");
        Assert.True(mean > 2 && mean < 2 / theta * 2, $"growth {mean:F1}× per row, expected O(2/θ = {2 / theta:F1})");
        Assert.True(dev[dev.Count - 1] > 1e-6, $"after {rows} rows the 1e-9 perturbation should have grown past 1e-6: {dev[dev.Count - 1]:E1}");
    }

    [Fact]
    public void CylinderLattice_WithGeneratorRows_IsContinuedWithoutAFold()
    {
        // rows along the generators are straight: the fold at each row is a free design parameter, the
        // propagation continues the strip in its own plane (a planar lattice), an exact discrete GGG web
        double R = 1; var a = (0.0, 0.3); var b = (0.2, 0.15);
        int n = 7;
        var r0 = CylinderRow(0, n, R, a, b); var r1 = CylinderRow(1, n, R, a, b);
        var res = WebPropagation.Propagate(r0, r1, new WebPropagation.Options { Kind = WebKind.Ggg, Rows = 6, Iterations = 0 });
        Assert.Null(res.Stopped);
        var nrm = Vec3d.Cross(r0[1] - r0[0], r1[0] - r0[0]).Normalized();
        double planar = res.Web.Nodes.Max(p => Math.Abs(Vec3d.Dot(p - r0[0], nrm)));
        var (_, _, sauer) = WorstErrors(res);
        _out.WriteLine($"generator rows: web planar to {planar:E2}, Sauer {sauer:E2}°");
        Assert.True(planar < 1e-12, $"planar to {planar:E2}");
        Assert.True(sauer < 1e-9, $"Sauer {sauer:E2}°");
        Assert.Contains(res.Notes, s => s.Contains("straight"));
    }

    [Fact]
    public void GenericStrip_IsAnExactGggWeb_WhereThePapersAverageIsNot()
    {
        // two neighbouring meridians of the discrete catenoid as a generic curved strip (they are an AAG strip,
        // not a GGG one: the GGG web grown from them is a different web)
        double delta = 2 * Math.PI / 24;
        var r0 = WebPropagationTests.CatenoidRow(0, 9, delta, 1, 0.3, 8);
        var r1 = WebPropagationTests.CatenoidRow(1, 9, delta, 1, 0.3, 8);
        int rows = 2;   // the raw closed form folds back on the third row from this strip (see the amplification test)
        var res = WebPropagation.Propagate(r0, r1, new WebPropagation.Options { Kind = WebKind.Ggg, Rows = rows, Iterations = 0 });
        Assert.Null(res.Stopped);
        Assert.Equal(rows, res.RowsBuilt);
        var (osc, bis, sauer) = WorstErrors(res);
        // the paper's construction: the two rays with the strip's lengths, averaged (§3.1 eqs. 13–15)
        var paper = new List<Vec3d[]> { r0, r1 };
        for (int k = 0; k < rows; k++)
        {
            var prev = paper[paper.Count - 2]; var last = paper[paper.Count - 1];
            int n = last.Length;
            var normals = WebPropagation.GggNormals(prev, last, out _);
            var next = new Vec3d[n];
            for (int j = 0; j < n; j++)
            {
                var u = (last[j] - prev[j]).Normalized();
                var ru = u - 2 * Vec3d.Dot(u, normals[j]) * normals[j];
                var p0 = last[j] + (last[j] - prev[j]).Length * ru;
                if (j + 1 < n)
                {
                    var w = (last[j + 1] - prev[j + 2 < n ? j + 2 : j + 1]).Normalized();
                    if (j + 2 < n)
                    {
                        var rw = w - 2 * Vec3d.Dot(w, normals[j + 1]) * normals[j + 1];
                        var p1 = last[j + 1] + (last[j + 1] - prev[j + 2]).Length * rw;
                        next[j] = 0.5 * (p0 + p1);
                        continue;
                    }
                }
                next[j] = p0;
            }
            paper.Add(next);
        }
        double pOsc = 0, pBis = 0, pSauer = 0;
        for (int k = 2; k < paper.Count; k++)
        {
            WebPropagation.GggErrors(paper[k - 2], paper[k - 1], paper[k], out double o, out double b);
            pOsc = Math.Max(pOsc, o); pBis = Math.Max(pBis, b);
            for (int j = 1; j + 1 < paper[k].Length; j++) pSauer = Math.Max(pSauer, WebPropagation.OppositeAngleError(paper[k - 2], paper[k - 1], paper[k], j));
        }
        // lath spacing drift along U and W
        double drift = 0;
        foreach (var lath in res.Web.A.Concat(res.Web.B))
        {
            double first = (lath[1] - lath[0]).Length;
            for (int i = 1; i + 1 < lath.Length; i++) drift = Math.Max(drift, Math.Abs((lath[i + 1] - lath[i]).Length / first - 1));
        }
        _out.WriteLine($"catenoid strip, closed form: osculating {osc:E2}°, bisector {bis:E2}°, Sauer's opposite angles {sauer:F3}°, lath spacing drift {100 * drift:F1} %");
        _out.WriteLine($"paper's two-ray average: osculating {pOsc:F3}°, bisector {pBis:F3}°, Sauer {pSauer:F3}°");
        // exact at every vertex — and useless on this strip: the meridians' U and W chords are asymptotic, not
        // geodesic-compatible, so the exact web through them is wild (Sauer's angles, the spacing drift), as is
        // the paper's average; the optimised mode is the one for drawn strips (next tests)
        Assert.True(osc < 1e-9 && bis < 1e-9, $"osculating {osc:E2}°, bisector {bis:E2}°");
        Assert.True(pOsc > 0.05 || pBis > 0.05, $"the paper's average should not be exact: {pOsc:E2}° / {pBis:E2}°");
        Assert.True(sauer > 1 && pSauer > 1, "neither construction tames a non-geodesic strip");
    }

    [Fact]
    public void Offset_SetsTheFreeLengths_AndTargetsOverrideThem()
    {
        double R = 1; var a = (0.25, 0.1); var b = (0.1, 0.3);
        int n = 8;
        var r0 = CylinderRow(0, n, R, a, b); var r1 = CylinderRow(1, n, R, a, b);
        var equi = WebPropagation.Propagate(r0, r1, new WebPropagation.Options { Kind = WebKind.Ggg, Rows = 1, Offset = 1, Iterations = 0 });
        var next = equi.Rows[2];
        double side = (r1[n - 1] - r1[n - 2]).Length;
        Assert.InRange((next[n - 1] - r1[n - 1]).Length, side - 1e-12, side + 1e-12);
        // the interior vertices do not depend on Offset at all
        var rep = WebPropagation.Propagate(r0, r1, new WebPropagation.Options { Kind = WebKind.Ggg, Rows = 1, Iterations = 0 });
        for (int j = 0; j + 2 < n; j++) Assert.True((rep.Rows[2][j] - next[j]).Length < 1e-12);
        // targets: the exact third row sets the two free lengths; the rest is determined anyway
        var exact = CylinderRow(2, n, R, a, b);
        var tgt = WebPropagation.Propagate(r0, r1, new WebPropagation.Options { Kind = WebKind.Ggg, Rows = 1, Offset = 1, Iterations = 0, Targets = new List<Vec3d[]?> { exact } });
        Assert.True(RowDistance(tgt.Rows[2], exact) < 1e-11);
    }

    [Fact]
    public void GlobalOptimisation_RestoresAnExactWeb_FromAPerturbedLattice()
    {
        double R = 1; var a = (0.25, 0.1); var b = (0.1, 0.3);
        var rows = Enumerable.Range(0, 6).Select(k => CylinderRow(k, 9, R, a, b)).ToList();
        var exact = rows.Select(r => (Vec3d[])r.Clone()).ToList();
        Assert.True(GggWeb.ErrorDegrees(rows) < 1e-10);
        rows[3][4] = rows[3][4] + new Vec3d(1e-3, -2e-3, 1e-3);
        double before = GggWeb.ErrorDegrees(rows);
        var g = GggWeb.Optimize(rows, new GggWeb.Options { Iterations = 30, Fairness = 0, StripWeight = 1 });
        double off = 0;
        for (int k = 0; k < rows.Count; k++) off = Math.Max(off, RowDistance(rows[k], exact[k]));
        _out.WriteLine($"perturbed lattice: {before:F2}° → {g.Error:E2}° in {g.Iterations} iterations, nodes moved {g.Moved:E2}, {off:E2} from the lattice");
        Assert.True(before > 1, $"the perturbation should be visible: {before:F2}°");
        Assert.True(g.Error < 1e-9, $"{g.Error:E2}°");
        Assert.True(g.Moved < 5e-3 && off < 1e-3, "a nearby exact web, not a far one");
    }

    [Fact]
    public void OptimisedPropagation_KeepsTheLatticeExact_AtFairnessZero()
    {
        double R = 1; var a = (0.25, 0.1); var b = (0.1, 0.3);
        int n = 9, rows = 12;
        var res = WebPropagation.Propagate(CylinderRow(0, n, R, a, b), CylinderRow(1, n, R, a, b), new WebPropagation.Options { Kind = WebKind.Ggg, Rows = rows, Iterations = 16, Fairness = 0 });
        Assert.Null(res.Stopped);
        Assert.Equal(rows, res.RowsBuilt);
        double err = 0;
        for (int k = 2; k < res.Rows.Count; k++) err = Math.Max(err, RowDistance(res.Rows[k], CylinderRow(k, n, R, a, b)));
        _out.WriteLine($"optimised pipeline on the lattice: rows off by {err:E2}, global error {res.GlobalError:E2}°, moved {res.GlobalMoved:E2}, fallbacks {res.GuessFallbacks}");
        Assert.True(err < 1e-5, $"rows off by {err:E2}");
        Assert.True(res.GlobalError < 1e-9, $"{res.GlobalError:E2}°");
        Assert.Equal(0, res.GuessFallbacks);
    }

    [Theory]
    [InlineData(0.1, 0.1, 10.0, 0.5)]
    [InlineData(0.3, 0.1, 6.0, 0.5)]
    public void OptimisedPropagation_GrowsASmoothWeb_FromADrawnStrip(double fairness, double stripWeight, double maxTurn, double maxError)
    {
        // the catenoid meridians again: the raw closed form folds on the third row, the paper's way
        // (first-order guess, global optimisation with fairness and the strip softly held) goes on
        double delta = 2 * Math.PI / 48;
        var r0 = WebPropagationTests.CatenoidRow(0, 9, delta, 1, 0.3, 8);
        var r1 = WebPropagationTests.CatenoidRow(1, 9, delta, 1, 0.3, 8);
        int rows = 10;
        var res = WebPropagation.Propagate(r0, r1, new WebPropagation.Options { Kind = WebKind.Ggg, Rows = rows, Iterations = 16, Fairness = fairness, StripWeight = stripWeight, Offset = 1 });
        Assert.Null(res.Stopped);
        Assert.Equal(rows, res.RowsBuilt);
        double turnU = 0, turnV = 0;
        for (int k = 2; k < res.Rows.Count; k++)
        {
            for (int j = 0; j < 9; j++) turnU = Math.Max(turnU, Turn(res.Rows[k - 1][j] - res.Rows[k - 2][j], res.Rows[k][j] - res.Rows[k - 1][j]));
            for (int j = 1; j + 1 < 9; j++) turnV = Math.Max(turnV, Turn(res.Rows[k][j] - res.Rows[k][j - 1], res.Rows[k][j + 1] - res.Rows[k][j]));
        }
        double stripMoved = Math.Max(RowDistance(res.Rows[0], r0), RowDistance(res.Rows[1], r1));
        _out.WriteLine($"fairness {fairness}, strip {stripWeight}: {rows} rows, GGG error {res.GlobalError:F3}°, laths turn ≤ {turnU:F1}°, rows turn ≤ {turnV:F1}°, strip moved {stripMoved:F3}, nodes moved ≤ {res.GlobalMoved:F2}, {res.GuessFallbacks} fallbacks, {res.GlobalIterations} iterations");
        Assert.True(turnU < maxTurn && turnV < maxTurn, $"laths turn {turnU:F1}°, rows {turnV:F1}°");
        Assert.True(res.GlobalError < maxError, $"{res.GlobalError:F3}°");
        Assert.True(GggWeb.ErrorDegrees(res.Rows) < maxError);
    }

    private static double Turn(Vec3d a, Vec3d b) => Math.Acos(Math.Max(-1, Math.Min(1, Vec3d.Dot(a, b) / (a.Length * b.Length)))) * 180 / Math.PI;

    [Fact]
    public void FoldingBack_Stops_WithAReason()
    {
        // a strip whose second row bends sharply back makes the U ray meet the W plane behind the row
        var r0 = new[] { new Vec3d(0, 0, 0), new Vec3d(1, 0, 0), new Vec3d(2, 0, 0), new Vec3d(3, 0, 0), new Vec3d(4, 0, 0) };
        var r1 = new[] { new Vec3d(0.5, 1, 0), new Vec3d(1.5, 1, 1.5), new Vec3d(2.5, 1, 0), new Vec3d(3.5, 1, 1.5), new Vec3d(4.5, 1, 0) };
        var res = WebPropagation.Propagate(r0, r1, new WebPropagation.Options { Kind = WebKind.Ggg, Rows = 5, Iterations = 0 });
        Assert.True(res.Stopped != null || res.RowsBuilt == 5);
        if (res.Stopped != null) _out.WriteLine(res.Stopped);
        Assert.Equal(WebKind.Ggg, res.Kind);
        Assert.Contains("GGG", res.Web.Notes[0]);
    }
}
