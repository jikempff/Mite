// GGG propagation: a web of three geodesic families grown from a boundary
// strip, closed form and exact.
//
// Sources. Wang, Almaskin & Pottmann 2025, "Computational design of asymptotic
// geodesic hybrid gridshells via propagation algorithms" (Computer-Aided
// Design 178, 103800), §2 eqs. 3–6 (the GGG energy: a unit vertex normal n_i
// orthogonal to the tangents of two of the three curves through p_i, E_n, and
// n_i in the osculating plane of each curve, E_g = Σ (n_i · b_i)²) and §3.1
// eqs. 12–15 (Sauer's equal opposite angles α0 = α1, β0 = β1, γ0 = γ1 may have
// no solution — two cones meet in 0, 1 or 2 lines — so the paper takes the
// normal as the inner bisector of the V curve, n_i = (q0 − q1)/|q0 − q1|,
// casts a ray from p_i whose direction ũ makes n_i the bisector of u_{i,0} and
// −ũ, likewise a W ray from p_{i−1}, gives both the lengths of Sauer's fixed
// triangle and puts the new vertex at the average of the two ray points; the
// global optimisation then takes E_ggg to ~1e-5). Sauer 1970, Differenzen-
// geometrie §III (discrete geodesic nets: the two polylines through a vertex
// have the same principal normal; equal opposite angles) as quoted by Schling,
// Wang, Hoyer & Pottmann 2022 §3.2 (G-nets, eqs. 9–10). Graf & Sauer 1924 /
// Volk 1929 as cited by the paper: smooth geodesic 3-webs exist on all
// surfaces of constant Gaussian curvature (the plane, the sphere, and every
// developable, where the geodesics unroll to straight lines).
//
// What is done here, and why it is exact. Counting the paper's own conditions
// at a vertex p of the last row V_{k−1} once the normal n is the bisector of V:
// the U polyline must have n as its bisector too (E_n: n ⊥ the U chord, and
// E_g: n in U's osculating plane — two conditions, which fix the direction of
// the outgoing U edge as the reflection of the incoming one in the tangent
// plane, ũ = u − 2 (u·n) n), and the W polyline must have n in its osculating
// plane (one condition: the outgoing W edge lies in the plane through p
// spanned by the incoming W edge and n). Each new vertex is joined by U to one
// vertex of the last row and by W to the next one, so it is the intersection
// of a ray with a plane: three conditions, three coordinates, no residual. The
// paper's construction asks for four (both rays with fixed lengths) and
// averages; here the lengths of the laths come out of the intersection and the
// web is an exact discrete GGG web by construction, row after row, with no
// optimisation. The two last vertices of a row have no W plane (the W lath
// through the last vertex starts there) and keep a free length along their U
// ray: the strip's own U length (Offset 0), the equilateral side (Offset > 0)
// or the projection of a target. The end vertices of a row have one V edge and
// no bisector: their normals are extrapolated by repeating the rotation between
// the two nearest interior normals (exact for a row with a screw or rotational
// symmetry). A vertex where the row is straight has no bisector either — a
// straight geodesic through a vertex leaves the fold of the web there free
// (a planar lattice folded along a straight row is still a discrete geodesic
// net); such normals are interpolated from the curved vertices, and a strip
// whose rows are straight everywhere is continued without a fold (n ⊥ the row
// and the incoming U edge).
using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Geometry;

namespace Mite.Core.Gridshells;

/// <summary>Which web <see cref="WebPropagation.Propagate"/> grows from the strip.</summary>
public enum WebKind
{
    /// <summary>Rows geodesic, U and W asymptotic (the paper's §3.3; planar stars solved on the rulings, geodesic rows by Levenberg–Marquardt).</summary>
    Aag = 0,
    /// <summary>All three families geodesic (the paper's §3.1; closed form: ray ∩ plane per vertex, exact).</summary>
    Ggg = 1,
}

public static partial class WebPropagation
{
    /// <summary>A vertex turning by less than this (radians, chord directions) counts as straight: its row gives no normal.</summary>
    public const double StraightTolerance = 1e-8;

    /// <summary>
    /// The vertex normals of the row <paramref name="last"/> for GGG propagation:
    /// the inner bisector of the row's two unit edges where the row turns (the
    /// principal normal of a discrete geodesic is the surface normal), signs made
    /// consistent along the row; at the two ends and at straight vertices the
    /// normal is interpolated / extrapolated from the nearest turning vertices
    /// (rotation repeated at the ends), and when the whole row is straight it is
    /// n = unit(e_row × u_in) — no fold. <paramref name="defined"/> says which
    /// normals came from the row itself.
    /// </summary>
    public static Vec3d[] GggNormals(Vec3d[] prev, Vec3d[] last, out bool[] defined)
    {
        int n = last.Length;
        var normals = new Vec3d[n];
        defined = new bool[n];
        for (int j = 1; j + 1 < n; j++)
        {
            var q0 = last[j] - last[j - 1]; var q1 = last[j + 1] - last[j];
            double l0 = q0.Length, l1 = q1.Length;
            if (l0 < 1e-300 || l1 < 1e-300) continue;
            var d = q0 / l0 - q1 / l1;
            double ld = d.Length;
            if (ld < StraightTolerance) continue;
            normals[j] = d / ld;
            defined[j] = true;
        }
        // consistent signs along the row (the conditions do not depend on the sign; the extrapolation does)
        int first = Array.IndexOf(defined, true);
        if (first >= 0)
        {
            var refN = normals[first];
            for (int j = first + 1; j < n; j++)
            {
                if (!defined[j]) continue;
                if (Vec3d.Dot(normals[j], refN) < 0) normals[j] = -normals[j];
                refN = normals[j];
            }
            for (int j = 0; j < n; j++)
            {
                if (defined[j]) continue;
                int a = -1, b = -1;
                for (int i = j - 1; i >= 0; i--) if (defined[i]) { a = i; break; }
                for (int i = j + 1; i < n; i++) if (defined[i]) { b = i; break; }
                if (a >= 0 && b >= 0)
                {
                    var s = normals[a] + normals[b];
                    normals[j] = s.Length > 1e-12 ? s.Normalized() : normals[a];
                }
                else if (a >= 0) normals[j] = Extrapolate(normals, defined, a, j, -1);
                else normals[j] = Extrapolate(normals, defined, b, j, +1);
            }
            return normals;
        }
        // a straight row: continue the U laths without a fold
        for (int j = 0; j < n; j++)
        {
            var e = j == 0 ? last[1] - last[0] : j == n - 1 ? last[n - 1] - last[n - 2] : last[j + 1] - last[j - 1];
            var u = last[j] - prev[j];
            var c = Vec3d.Cross(e, u);
            if (c.Length < 1e-12 * Math.Max(1e-300, e.Length * u.Length) && j + 1 < n) c = Vec3d.Cross(e, last[j] - prev[j + 1]);
            normals[j] = c.Length > 1e-300 ? c.Normalized() : new Vec3d(0, 0, 1);
        }
        return normals;
    }

    /// <summary>The normal at <paramref name="j"/> from the nearest defined normal <paramref name="a"/> (on the side <paramref name="side"/> away from j) by repeating the rotation from the next defined one behind it.</summary>
    private static Vec3d Extrapolate(Vec3d[] normals, bool[] defined, int a, int j, int side)
    {
        int a2 = -1;
        for (int i = a + side; i >= 0 && i < normals.Length; i += side) if (defined[i]) { a2 = i; break; }
        if (a2 < 0) return normals[a];
        // rotation taking n_{a2} to n_a, applied (j − a)/(a − a2) times to n_a
        var axis = Vec3d.Cross(normals[a2], normals[a]);
        double s = axis.Length, c = Math.Max(-1, Math.Min(1, Vec3d.Dot(normals[a2], normals[a])));
        if (s < 1e-14) return normals[a];
        axis = axis / s;
        double angle = Math.Atan2(s, c) * (j - a) / (double)(a - a2);
        return Rotate(normals[a], axis, angle);
    }

    private static Vec3d Rotate(Vec3d v, Vec3d axis, double angle)
    {
        double c = Math.Cos(angle), s = Math.Sin(angle);
        return v * c + Vec3d.Cross(axis, v) * s + axis * (Vec3d.Dot(axis, v) * (1 - c));
    }

    /// <summary>
    /// The next row of a GGG web from the two last ones, in closed form: new
    /// vertex j is the intersection of the U ray from last[j] (direction = the
    /// incoming U edge reflected in the tangent plane at last[j], so the normal
    /// bisects the U lath there) with the W plane at last[j+1] (through it, spanned
    /// by its incoming W edge and its normal, so the normal lies in the W lath's
    /// osculating plane). The last two vertices have no W plane and take the
    /// length from <paramref name="target"/>, the strip (Offset 0) or the
    /// equilateral side (Offset &gt; 0). Null with a reason when the strip is
    /// degenerate or the construction folds back.
    /// </summary>
    public static Vec3d[]? GggNextRow(Vec3d[] prev, Vec3d[] last, Options options, Vec3d[]? target, out string? why, List<string>? notes = null)
    {
        int n = last.Length;
        why = null;
        if (n < 3 || prev.Length != n) { why = "rows need the same number of vertices, at least three"; return null; }
        double ell = 0;
        for (int j = 0; j + 1 < n; j++) ell += (last[j + 1] - last[j]).Length;
        ell /= n - 1;
        if (ell <= 0) { why = "a row has coincident vertices"; return null; }
        var normals = GggNormals(prev, last, out var defined);
        if (notes != null && !defined.Any(d => d))
            notes.Add("the strip's rows are straight, so the fold of the web at each row is free: the laths are continued without a fold");
        double offset = Math.Max(0, options.Offset);
        var next = new Vec3d[n];
        var ray = new Vec3d[n];
        for (int j = 0; j < n; j++)
        {
            var u = last[j] - prev[j];
            double lu = u.Length;
            if (lu < 1e-300) { why = $"coincident vertices on lath {j}"; return null; }
            u = u / lu;
            var nj = normals[j];
            ray[j] = u - 2 * Vec3d.Dot(u, nj) * nj;
        }
        double FreeLength(int j)
        {
            if (target != null && j < target.Length)
            {
                double s = Vec3d.Dot(target[j] - last[j], ray[j]);
                if (s > 0.02 * ell) return s;
            }
            if (offset > 0)
            {
                double L = j + 1 < n ? (last[j + 1] - last[j]).Length : (last[j] - last[j - 1]).Length;
                return L * Math.Sqrt(0.25 + 0.75 * offset * offset);
            }
            return (last[j] - prev[j]).Length;
        }
        int parallel = 0;
        for (int j = 0; j < n; j++)
        {
            double s;
            if (j + 2 < n)
            {
                // the W plane at last[j+1]: incoming W edge from prev[j+2], normal there
                var w = last[j + 1] - prev[j + 2];
                var m = Vec3d.Cross(w, normals[j + 1]);
                double lm = m.Length;
                double denom = lm > 1e-300 ? Vec3d.Dot(ray[j], m) / lm : 0;
                if (lm > 1e-300 && Math.Abs(denom) > 1e-9)
                {
                    s = Vec3d.Dot(last[j + 1] - last[j], m) / lm / denom;
                    if (s <= 0.02 * ell) { why = $"the construction folds back at vertex {j} (the U ray meets the W plane behind the row)"; return null; }
                }
                else { s = FreeLength(j); parallel++; }
            }
            else s = FreeLength(j);
            next[j] = last[j] + s * ray[j];
        }
        if (parallel > 0 && notes != null) notes.Add($"{parallel} U ray(s) ran parallel to their W plane; those vertices kept the strip's lath length");
        for (int j = 0; j + 1 < n; j++)
            if ((next[j + 1] - next[j]).Length < 0.02 * ell) { why = $"the new row collapses between vertices {j} and {j + 1}"; return null; }
        return next;
    }

    /// <summary>
    /// A stable first guess of the next row for the optimised GGG propagation
    /// (first differences only, so it does not amplify the strip's irregularity):
    /// Offset 0 repeats the strip's triangle at every vertex (new = last + (last −
    /// prev), the translational continuation), Offset &gt; 0 puts the equilateral
    /// apex of that height factor over every row edge, forward along the strip
    /// (the paper's initial strip, §3.1); a target replaces the guess.
    /// </summary>
    public static Vec3d[]? GggGuessRow(Vec3d[] prev, Vec3d[] last, Options options, Vec3d[]? target, out string? why)
    {
        int n = last.Length;
        why = null;
        if (n < 3 || prev.Length != n) { why = "rows need the same number of vertices, at least three"; return null; }
        double offset = Math.Max(0, options.Offset);
        var next = new Vec3d[n];
        for (int j = 0; j < n; j++)
        {
            if (target != null && j < target.Length) { next[j] = target[j]; continue; }
            var f = last[j] - prev[j];
            if (f.Length < 1e-300) { why = $"coincident vertices on lath {j}"; return null; }
            if (offset <= 0) { next[j] = last[j] + f; continue; }
            int a = j + 1 < n ? j : j - 1;
            var e = last[a + 1] - last[a];
            double L = e.Length;
            var d = f - Vec3d.Dot(f, e) / Math.Max(1e-300, L * L) * e;
            if (d.Length < 1e-300) d = f;
            d = d.Normalized();
            double side = L * Math.Sqrt(0.25 + 0.75 * offset * offset), hgt = Math.Sqrt(Math.Max(0, side * side - 0.25 * L * L));
            next[j] = 0.5 * (last[a] + last[a + 1]) + hgt * d + (j + 1 < n ? new Vec3d(0, 0, 0) : e);
        }
        return next;
    }

    /// <summary>The new row must lie ahead of the last one at every vertex and keep its edges; the reason when it does not.</summary>
    internal static bool Forward(Vec3d[] prev, Vec3d[] last, Vec3d[] next, out string? why)
    {
        why = null;
        int n = last.Length;
        double ell = 0;
        for (int j = 0; j + 1 < n; j++) ell += (last[j + 1] - last[j]).Length;
        ell /= n - 1;
        for (int j = 0; j < n; j++)
        {
            if (Vec3d.Dot(next[j] - last[j], last[j] - prev[j]) <= 0) { why = $"the new row folds back at vertex {j}"; return false; }
            if (j + 1 < n && (next[j + 1] - next[j]).Length < 0.02 * ell) { why = $"the new row collapses between vertices {j} and {j + 1}"; return false; }
        }
        return true;
    }

    /// <summary>
    /// How far the three rows are from a discrete GGG web at the vertices of
    /// <paramref name="last"/> (degrees, the worst vertex): <paramref name="osculating"/>
    /// = the angle between the vertex normal (the row's bisector) and the
    /// osculating planes of the U and W laths through the vertex (the paper's
    /// E_g), <paramref name="bisector"/> = the angle between that normal and the
    /// U lath's own bisector (E_n: the normal is the principal normal of U as
    /// well). Vertices without a bisector (ends, straight) are skipped.
    /// </summary>
    public static void GggErrors(Vec3d[] prev, Vec3d[] last, Vec3d[] next, out double osculating, out double bisector)
    {
        int n = last.Length;
        osculating = 0; bisector = 0;
        var normals = GggNormals(prev, last, out var defined);
        for (int j = 1; j + 1 < n; j++)
        {
            if (!defined[j]) continue;
            var nj = normals[j];
            var uin = last[j] - prev[j]; var uout = next[j] - last[j];
            double a = PlaneAngle(nj, uin, uout);
            osculating = Math.Max(osculating, a);
            if (uin.Length > 1e-300 && uout.Length > 1e-300)
            {
                var b = uin.Normalized() - uout.Normalized();
                if (b.Length > StraightTolerance)
                    bisector = Math.Max(bisector, Math.Asin(Math.Min(1, Vec3d.Cross(nj, b.Normalized()).Length)) * 180 / Math.PI);
            }
            if (j >= 1)
            {
                var win = last[j] - prev[j + 1]; var wout = next[j - 1] - last[j];
                osculating = Math.Max(osculating, PlaneAngle(nj, win, wout));
            }
        }
    }

    /// <summary>Angle (degrees) between the unit normal and the plane of the two edges (0 when the edges are collinear: a straight lath is a geodesic whatever the normal).</summary>
    private static double PlaneAngle(Vec3d normal, Vec3d ein, Vec3d eout)
    {
        var b = Vec3d.Cross(ein, eout);
        double lb = b.Length, le = ein.Length * eout.Length;
        if (le < 1e-300 || lb < StraightTolerance * le) return 0;
        return Math.Asin(Math.Min(1, Math.Abs(Vec3d.Dot(normal, b)) / lb)) * 180 / Math.PI;
    }

    /// <summary>Sauer's angle test on the one-ring of vertex j of <paramref name="last"/>: the largest difference (degrees) between opposite angles, |α0 − α1|, |β0 − β1|, |γ0 − γ1| over the six edges V−, U+, W+, V+, U−, W−.</summary>
    public static double OppositeAngleError(Vec3d[] prev, Vec3d[] last, Vec3d[] next, int j)
    {
        int n = last.Length;
        if (j < 1 || j + 1 >= n) return 0;
        var p = last[j];
        // cyclic order round the vertex (rows horizontal, the next row above): V− (left), U− (below left, prev[j]),
        // W− (below right, prev[j+1]), V+ (right), U+ (above right, next[j]), W+ (above left, next[j−1])
        var e = new[] { last[j - 1] - p, prev[j] - p, prev[j + 1] - p, last[j + 1] - p, next[j] - p, next[j - 1] - p };
        double Ang(Vec3d a, Vec3d b) => Math.Acos(Math.Max(-1, Math.Min(1, Vec3d.Dot(a, b) / (a.Length * b.Length))));
        double worst = 0;
        for (int i = 0; i < 3; i++)
            worst = Math.Max(worst, Math.Abs(Ang(e[i], e[i + 1]) - Ang(e[i + 3], e[(i + 4) % 6])));
        return worst * 180 / Math.PI;
    }
}
