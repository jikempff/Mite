using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Geometry;

namespace Mite.Core.Curvature;

/// <summary>
/// Flat points of a surface of negative curvature: the points where k1 = k2 = 0
/// with K &lt; 0 all round, as on a monkey saddle or at the centre of the 3-fold
/// Enneper surface. They are the singular nodes of an asymptotic net.
///
/// Fontenele &amp; Xavier 2014 (The index of isolated umbilics on surfaces of
/// non-positive curvature, Theorem 1.1): where K &lt; 0 except at one point, the
/// index of the principal directions round that point is ≤ 0, and every negative
/// half-integer occurs. The located half-index points (<see cref="Umbilics.Locate"/>)
/// that lie together are therefore added up (Vaxman et al. 2016, Directional
/// Field Synthesis, Design, and Processing: a mesh splits a higher index into a
/// cluster of the lowest ones), and a sum of 0 or more is not a flat point.
///
/// Round the point both asymptotic families turn with the principal directions,
/// from which they stay at an angle strictly between 0 and 90° while K &lt; 0, so
/// they have the same index I. A line field with index I is radial 2 − 2I times
/// on a small circle at the least, so the two families send
/// <c>4 − 4I</c> asymptotic curves into the point: 4 at a regular point, 6 at
/// I = −½, 8 at I = −1 — the "even number N ≥ 6" of edges at a singular vertex of
/// an asymptotic net in Schling, Wang, Hoyer &amp; Pottmann 2022 (Designing
/// asymptotic geodesic hybrid gridshells, §3.4). Their directions are read where
/// the normal curvature along the radius changes sign on a circle on the mesh.
/// </summary>
public static class FlatPoints
{
    /// <summary>A flat point and the asymptotic curves that meet there.</summary>
    public sealed class FlatPoint
    {
        /// <summary>Position on the mesh.</summary>
        public Vec3d Point { get; internal set; }
        /// <summary>Surface normal at the point.</summary>
        public Vec3d Normal { get; internal set; }
        /// <summary>Index of the principal directions, and of each asymptotic family: −½, −1, −1½ …</summary>
        public double Index { get; internal set; }
        /// <summary>Asymptotic curves that must meet at the point, 4 − 4·Index: the valence of the net's singular node.</summary>
        public int Valence => (int)Math.Round(4 - 4 * Index);
        /// <summary>Unit tangents of the asymptotic curves leaving the point, counter-clockwise about <see cref="Normal"/>.</summary>
        public Vec3d[] Rays { get; internal set; } = Array.Empty<Vec3d>();
        /// <summary>Where each ray meets the circle it was read on (on the mesh).</summary>
        public Vec3d[] RayEnds { get; internal set; } = Array.Empty<Vec3d>();
        /// <summary>Radius of that circle; 0 when the border is too close for one.</summary>
        public double Radius { get; internal set; }
        /// <summary>True when the rays found are as many as the index asks for.</summary>
        public bool Resolved => Rays.Length == Valence;
    }

    private const int Samples = 720;

    /// <summary>
    /// Finds the flat points inside the mesh. Points closer than
    /// <paramref name="merge"/> count as one, with the sum of their indices;
    /// 0 = three mean edge lengths. A flat point on the border has no closed
    /// circle round it and is not found.
    /// </summary>
    public static FlatPoint[] Find(MeshData mesh, PrincipalCurvature.Result curvature, double merge = 0)
    {
        var located = Umbilics.Locate(mesh, curvature);
        if (located.Length == 0) return Array.Empty<FlatPoint>();
        var proj = new MeshProjection(mesh);
        double edge = proj.AverageEdgeLength;
        if (!(merge > 0)) merge = 3 * edge;

        var S = new Matrix3d[mesh.VertexCount];
        for (int i = 0; i < S.Length; i++)
            S[i] = curvature.K1[i] * Matrix3d.OuterProduct(curvature.D1[i], curvature.D1[i])
                 + curvature.K2[i] * Matrix3d.OuterProduct(curvature.D2[i], curvature.D2[i]);

        var result = new List<FlatPoint>();
        foreach (var group in Groups(located, merge))
        {
            double index = group.Sum(d => d.Index);
            if (index > -0.25) continue;
            var centre = new Vec3d(0, 0, 0);
            foreach (var d in group) centre = centre + d.Index / index * d.Point;
            var hit = proj.ClosestPointGlobal(centre);
            double spread = group.Max(d => (d.Point - hit.Point).Length);
            double gap = located.Where(d => !group.Contains(d)).Select(d => (d.Point - hit.Point).Length).DefaultIfEmpty(double.MaxValue).Min();

            var flat = new FlatPoint { Point = hit.Point, Normal = hit.SmoothNormal.Normalized(), Index = index };
            double r = Math.Min(Math.Max(3 * edge, spread + 2 * edge), Math.Max(spread + 2 * edge, 0.5 * gap));
            double least = spread + 2 * edge; // nearer to the border than this the curvature is not good enough to judge
            bool? anticlastic = null;
            for (; r >= 0.999 * least && anticlastic == null; r *= 0.8)
                anticlastic = Circle(proj, S, flat, hit.NearestVertex, r);
            if (anticlastic == true) result.Add(flat);
        }
        return result.ToArray();
    }

    /// <summary>
    /// Reads the shape operator on a circle of radius r round the point. Null: the
    /// circle leaves the mesh. False: K is not negative round the point.
    /// </summary>
    private static bool? Circle(MeshProjection proj, Matrix3d[] S, FlatPoint flat, int hint, double r)
    {
        Vec3d n = flat.Normal;
        Vec3d e1 = Vec3d.Cross(n, Math.Abs(n.Z) < 0.9 ? new Vec3d(0, 0, 1) : new Vec3d(1, 0, 0)).Normalized(), e2 = Vec3d.Cross(n, e1);
        var at = new Vec3d[Samples]; var radial = new double[Samples];
        int negative = 0;
        for (int m = 0; m < Samples; m++)
        {
            double a = 2 * Math.PI * m / Samples;
            var h = proj.ClosestPoint(flat.Point + r * (Math.Cos(a) * e1 + Math.Sin(a) * e2), hint);
            if (h.Face < 0 || proj.IsOnBoundary(h)) return null;
            hint = h.NearestVertex;
            Vec3d sn = h.SmoothNormal.Normalized(), u = h.Point - flat.Point;
            u = (u - Vec3d.Dot(u, sn) * sn).Normalized();
            Vec3d v = Vec3d.Cross(sn, u);
            var f = proj.Mesh.Faces[h.Face];
            Matrix3d s = Interpolate(S, f, h.Bary);
            Vec3d su = s * u, sv = s * v;
            double uu = Vec3d.Dot(u, su), vv = Vec3d.Dot(v, sv), uv = Vec3d.Dot(u, sv);
            if (uu * vv - uv * uv < 0) negative++;
            at[m] = h.Point; radial[m] = uu;
        }
        if (negative < 0.95 * Samples) return false;

        var rays = new List<Vec3d>(); var ends = new List<Vec3d>();
        for (int m = 0; m < Samples; m++)
        {
            int k = (m + 1) % Samples;
            if (radial[m] >= 0 == radial[k] >= 0) continue;
            double t = radial[m] / (radial[m] - radial[k]);
            Vec3d p = at[m] + t * (at[k] - at[m]), d = p - flat.Point;
            ends.Add(p);
            rays.Add((d - Vec3d.Dot(d, n) * n).Normalized());
        }
        flat.Rays = rays.ToArray(); flat.RayEnds = ends.ToArray(); flat.Radius = r;
        return true;
    }

    private static Matrix3d Interpolate(Matrix3d[] S, int[] f, Vec3d bary) =>
        bary.X * S[f[0]] + bary.Y * S[f[1]] + bary.Z * S[f[2]];

    /// <summary>Points linked by steps of at most <paramref name="distance"/>.</summary>
    private static IEnumerable<List<Umbilics.Degenerate>> Groups(Umbilics.Degenerate[] points, double distance)
    {
        var open = new List<Umbilics.Degenerate>(points);
        while (open.Count > 0)
        {
            var group = new List<Umbilics.Degenerate> { open[0] };
            open.RemoveAt(0);
            for (int i = 0; i < group.Count; i++)
                for (int j = open.Count - 1; j >= 0; j--)
                    if ((open[j].Point - group[i].Point).Length <= distance) { group.Add(open[j]); open.RemoveAt(j); }
            yield return group;
        }
    }
}
