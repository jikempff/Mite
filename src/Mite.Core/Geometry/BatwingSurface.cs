using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Numerics;

namespace Mite.Core.Geometry;

/// <summary>
/// Schoen's Batwing, a triply periodic minimal surface of genus 25 per cubic
/// cell (fourth surface of the Studio X catalogue). It has no closed form and
/// no nodal approximation in common use, so it is solved.
///
/// Definition. Lord &amp; Mackay 2003 (Periodic minimal surfaces of cubic
/// symmetry, Current Science 85(3), 346–362): the straight lines on it are the
/// diagonals of the hexagonal faces of the truncated octahedron. Brakke
/// (Triply periodic minimal surfaces — Batwing family, Surface Evolver pages):
/// two congruent patches fill the tetrahedron that is 1/48 of the cube, one
/// the other turned by 180° about a straight line of the surface. In the cube
/// [0, 2]³ (1/8 of the lattice cell) and its tetrahedron x ≥ y ≥ z ≥ 0 the
/// patch has four sides:
///   E V in the mirror z = 0, E F in the mirror y = z, F C in the mirror
///   x = y, V C the straight line from V (2, 1, 0) to C (1, 1, 1);
/// E lies on the x axis, F on the space diagonal, neither known beforehand.
///
/// Method.
/// 1. The surface is an unstable critical point of area (one descending
///    direction even inside its symmetry), so relaxing it directly loses it.
///    Its adjoint is stable: planar mirror curves become straight lines and
///    the straight line a mirror curve, so the adjoint patch is a soap film on
///    three straight edges and one free edge on a plane, with one shape
///    parameter a that closes the period (Karcher 1989; a = 0.45208 in
///    Brakke's datafile, 0.45209 here).
/// 2. The conjugate harmonic map of the film, dX* = N × dX per triangle
///    (Pinkall &amp; Polthier 1993, Computing discrete minimal surfaces and
///    their conjugates), projected on the vertices, is the patch to O(h²).
/// 3. Newton steps along the normals on the discrete area itself, with the
///    second variation ∫|∇u|² + 2K u² and the mirror sides free, end on the
///    exact critical point of the mesh. Newton does not mind the descending
///    direction.
/// Reflections and half turns of the patch give the pieces. Flat points (K = 0,
/// no asymptotic directions) lie at E (order 2), F and C (order 1) and once on
/// each straight half-line, 0.60 of its length from C in x (order 1): 96 per
/// cell with their orders, the 4 (g − 1) that genus 25 asks for.
/// </summary>
public static class BatwingSurface
{
    /// <summary>The adjoint quadrilateral's shape parameter that closes the period.</summary>
    public const double AdjointParameter = 0.45208;

    /// <summary>Smallest grid on which the Newton stage starts close enough to converge.</summary>
    internal const int MinimumSolveGrid = 16;

    public enum Piece
    {
        /// <summary>12 patches: the surface inside the cube, 1/8 of the lattice cell, centred on the origin.</summary>
        Cube = 1,
        /// <summary>8 patches round a four-fold axis (the z axis): a disk with four openings on its rim, 4-fold symmetric.</summary>
        Star = 2,
        /// <summary>2 patches joined on the straight line: the surface inside one tetrahedron.</summary>
        Wing = 3,
        /// <summary>48 patches: the surface inside the truncated octahedron, twelve openings, centred on the origin.</summary>
        Node = 4
    }

    /// <summary>The solved patch on a regular grid: vertex (i, j) = i (Side + 1) + j, i from E F to V C, j from E V to F C.</summary>
    public sealed class Patch
    {
        public int Side { get; }
        /// <summary>Vertices in the cube [0, 2]³.</summary>
        public Vec3d[] Vertices { get; }
        public int[][] Faces { get; }
        /// <summary>Longest Newton step of the last iteration (cube edge 2).</summary>
        public double Residual { get; }
        /// <summary>Descending directions of the area among moves that keep every symmetry (1 for the Batwing).</summary>
        public int DescendingDirections { get; }

        internal Patch(int side, Vec3d[] v, int[][] f, double residual, int descending)
        { Side = side; Vertices = v; Faces = f; Residual = residual; DescendingDirections = descending; }

        public Vec3d E => Vertices[0];
        public Vec3d F => Vertices[Side];
        public Vec3d V => Vertices[Side * (Side + 1)];
        public Vec3d C => Vertices[(Side + 1) * (Side + 1) - 1];

        public double Area => Faces.Sum(t => Vec3d.Cross(Vertices[t[1]] - Vertices[t[0]], Vertices[t[2]] - Vertices[t[0]]).Length) / 2;
    }

    /// <summary>
    /// A piece of the surface. <paramref name="cube"/> is the edge of the cube
    /// that holds the 12 patches (half the lattice constant),
    /// <paramref name="side"/> the segments along each side of a patch.
    /// </summary>
    public static MeshData Build(Piece piece, double cube = 2, int side = 10)
    {
        if (!Enum.IsDefined(typeof(Piece), piece))
            throw new ArgumentException($"Unknown Batwing piece {(int)piece}: 1 cube, 2 star, 3 wing, 4 node.", nameof(piece));
        if (!(cube > 0) || double.IsInfinity(cube)) throw new ArgumentException("The cube edge must be positive.", nameof(cube));
        side = Math.Max(2, side);
        // coarse meshes are thinned from a finer solution, so their vertices still lie on the surface
        int every = (MinimumSolveGrid + side - 1) / side;
        var fine = Solve(side * every);
        int fs = fine.Side + 1;
        var patch = new Vec3d[(side + 1) * (side + 1)];
        for (int i = 0; i <= side; i++) for (int j = 0; j <= side; j++) patch[i * (side + 1) + j] = fine.Vertices[i * every * fs + j * every];
        var faces = GridFaces(side);

        // Each mirror and each half turn about a line of the surface turns its orientation over
        var copies = new List<(Func<Vec3d, Vec3d> map, bool flip)>();
        Vec3d HalfTurn(Vec3d p) => new Vec3d(2 - p.Z, 2 - p.Y, 2 - p.X);
        var perms = new (Func<Vec3d, Vec3d> map, bool flip)[]
        {
            (p => p, false), (p => new Vec3d(p.Y, p.Z, p.X), false), (p => new Vec3d(p.Z, p.X, p.Y), false),
            (p => new Vec3d(p.Y, p.X, p.Z), true), (p => new Vec3d(p.X, p.Z, p.Y), true), (p => new Vec3d(p.Z, p.Y, p.X), true)
        };
        var one = new Vec3d(1, 1, 1);
        switch (piece)
        {
            case Piece.Cube:
                foreach (var m in perms) { copies.Add((p => m.map(p) - one, m.flip)); copies.Add((p => m.map(HalfTurn(p)) - one, !m.flip)); }
                break;
            case Piece.Wing:
                copies.Add((p => p - one, false)); copies.Add((p => HalfTurn(p) - one, true));
                break;
            case Piece.Star:
                foreach (int a in new[] { 1, -1 }) foreach (int b in new[] { 1, -1 })
                {
                    copies.Add((p => new Vec3d(a * p.Y, b * p.Z, p.X), a * b < 0));
                    copies.Add((p => new Vec3d(a * p.Z, b * p.Y, p.X), a * b > 0));
                }
                break;
            case Piece.Node:
                foreach (int a in new[] { 1, -1 }) foreach (int b in new[] { 1, -1 }) foreach (int c in new[] { 1, -1 })
                    foreach (var m in perms)
                        copies.Add((p => { var q = m.map(p); return new Vec3d(a * q.X, b * q.Y, c * q.Z); }, m.flip ^ (a * b * c < 0)));
                break;
        }

        var verts = new List<Vec3d>();
        var outFaces = new List<int[]>();
        const double cell = 1e-6;   // copies meet to round-off; the shortest edges are ~1e-2
        var bins = new Dictionary<(long, long, long), int>();
        int Weld(Vec3d p)
        {
            long x = (long)Math.Floor(p.X / cell), y = (long)Math.Floor(p.Y / cell), z = (long)Math.Floor(p.Z / cell);
            for (long i = -1; i <= 1; i++) for (long j = -1; j <= 1; j++) for (long k = -1; k <= 1; k++)
                if (bins.TryGetValue((x + i, y + j, z + k), out int hit) && (verts[hit] - p).Length < cell) return hit;
            bins[(x, y, z)] = verts.Count; verts.Add(p);
            return verts.Count - 1;
        }
        foreach (var (map, flip) in copies)
        {
            var id = patch.Select(p => Weld(map(p))).ToArray();
            foreach (var t in faces) outFaces.Add(flip ? new[] { id[t[0]], id[t[2]], id[t[1]] } : new[] { id[t[0]], id[t[1]], id[t[2]] });
        }
        SplitPinches(verts, outFaces);
        double s = cube / 2;
        return new MeshData(verts.Select(p => s * p).ToArray(), outFaces.ToArray());
    }

    /// <summary>
    /// The rims of the star and the node touch themselves at the corners C and
    /// V. One vertex per fan of faces there keeps the mesh a manifold.
    /// </summary>
    private static void SplitPinches(List<Vec3d> verts, List<int[]> faces)
    {
        var around = new List<int>[verts.Count];
        for (int i = 0; i < around.Length; i++) around[i] = new List<int>();
        for (int f = 0; f < faces.Count; f++) foreach (int v in faces[f]) around[v].Add(f);
        for (int v = 0; v < around.Length; v++)
        {
            var left = new HashSet<int>(around[v]);
            bool first = true;
            while (left.Count > 0)
            {
                var fan = new List<int> { left.First() }; left.Remove(fan[0]);
                for (int q = 0; q < fan.Count; q++)
                    foreach (int g in left.Where(g => faces[g].Count(w => w != v && faces[fan[q]].Contains(w)) > 0).ToList()) { left.Remove(g); fan.Add(g); }
                if (!first)
                {
                    foreach (int g in fan) faces[g] = faces[g].Select(w => w == v ? verts.Count : w).ToArray();
                    verts.Add(verts[v]);
                }
                first = false;
            }
        }
    }

    /// <summary>Solves the patch on a grid of <paramref name="side"/> × <paramref name="side"/> cells (at least 16).</summary>
    public static Patch Solve(int side)
    {
        if (side < MinimumSolveGrid) throw new ArgumentOutOfRangeException(nameof(side), $"The Batwing needs at least {MinimumSolveGrid} segments per side.");
        var faces = GridFaces(side);
        var x = FromAdjoint(AdjointParameter, side, faces, out _);
        return Newton(x, faces, side);
    }

    private static int[][] GridFaces(int n)
    {
        var faces = new List<int[]>(2 * n * n);
        for (int i = 0; i < n; i++) for (int j = 0; j < n; j++)
        {
            int a = i * (n + 1) + j, b = a + n + 1, c = b + 1, d = a + 1;
            // One diagonal throughout, along V F: alternating ones leave vertices with four edges on the straight line,
            // and the half turn forces their angle deficit to zero whatever the curvature
            faces.Add(new[] { a, b, d }); faces.Add(new[] { b, c, d });
        }
        return faces.ToArray();
    }

    /// <summary>Upper triangle of the cotangent stiffness (½ Σ cot), one entry per edge.</summary>
    private static void Stiffness(Vec3d[] x, int[][] faces, Action<int, int, double> edge)
    {
        foreach (var t in faces)
            for (int k = 0; k < 3; k++)
                edge(t[(k + 1) % 3], t[(k + 2) % 3], DiscreteOperators.Cot(x[t[(k + 1) % 3]] - x[t[k]], x[t[(k + 2) % 3]] - x[t[k]]) / 2);
    }

    /// <summary>
    /// Stages 1 and 2: the adjoint soap film for the parameter a and its
    /// conjugate, placed so the three mirrors pass through the origin and
    /// scaled so the straight line runs at y = 1. <paramref name="periodGap"/>
    /// is what is left of x + z = 2 y on that line, zero at the right a.
    /// </summary>
    internal static Vec3d[] FromAdjoint(double a, int n, int[][] faces, out double periodGap)
    {
        int m = n + 1, count = m * m;
        // Adjoint corners: sides along the normals of the mirrors z = 0, y = z, x = y; the fourth lies on x − z = 1
        Vec3d e = Vec3d.Zero, v = new Vec3d(0, 0, -1), f = new Vec3d(0, a, -a), c = new Vec3d(1 - a, 2 * a - 1, -a);
        // Coordinates (p, q, y) with p across the plane: on the free edge only p is held
        double r = Math.Sqrt(0.5);
        var w = new double[3][];
        for (int d = 0; d < 3; d++) w[d] = new double[count];
        var x = new Vec3d[count];
        for (int i = 0; i <= n; i++) for (int j = 0; j <= n; j++)
        {
            double s = (double)i / n, t = (double)j / n;
            var pt = (1 - s) * (1 - t) * e + s * (1 - t) * v + s * t * c + (1 - s) * t * f;
            int id = i * m + j;
            x[id] = pt; w[0][id] = r * (pt.X - pt.Z); w[1][id] = r * (pt.X + pt.Z); w[2][id] = pt.Y;
        }
        bool Straight(int id) => id < m || id % m == 0 || id % m == n;
        bool Line(int id) => id >= n * m;
        double move = double.MaxValue;
        for (int iter = 0; iter < 60 && move > 1e-9; iter++)
        {
            move = 0;
            SparseSymmetricSolver? shared = null; int[]? sharedMap = null;
            var next = new double[3][];
            for (int d = 0; d < 3; d++)
            {
                int dd = d;
                bool Held(int id) => Straight(id) || (dd == 0 && Line(id));
                // q and y are held at the same vertices: one factorisation serves both
                if (d != 2) { sharedMap = FreeMap(count, Held, out int free); shared = Dirichlet(x, faces, sharedMap, free); }
                next[d] = DirichletSolve(shared!, sharedMap!, x, faces, w[d]);
            }
            for (int id = 0; id < count; id++)
            {
                var y = new Vec3d(r * (next[0][id] + next[1][id]), next[2][id], r * (next[1][id] - next[0][id]));
                move = Math.Max(move, (y - x[id]).Length); x[id] = y;
            }
            w = next;
        }

        // Conjugate: L X* = Σ cot · N × edge, one vertex pinned by a unit weight
        var rhs = new Vec3d[count];
        var lap = new SparseSymmetricSolver.Builder(count);
        lap.Add(0, 0, 1);
        Stiffness(x, faces, (i, j, k) => { lap.Add(i, i, k); lap.Add(j, j, k); lap.Add(Math.Min(i, j), Math.Max(i, j), -k); });
        foreach (var t in faces)
        {
            var normal = Vec3d.Cross(x[t[1]] - x[t[0]], x[t[2]] - x[t[0]]).Normalized();
            for (int k = 0; k < 3; k++)
            {
                int b = t[(k + 1) % 3], d = t[(k + 2) % 3];
                var g = DiscreteOperators.Cot(x[b] - x[t[k]], x[d] - x[t[k]]) / 2 * Vec3d.Cross(normal, x[d] - x[b]);
                rhs[d] += g; rhs[b] -= g;
            }
        }
        var lu = SparseSymmetricSolver.Factor(lap, 1e-14) ?? throw new InvalidOperationException("The conjugate of the Batwing's adjoint patch could not be solved.");
        double[] sx = lu.Solve(rhs.Select(p => p.X).ToArray()), sy = lu.Solve(rhs.Select(p => p.Y).ToArray()), sz = lu.Solve(rhs.Select(p => p.Z).ToArray());

        double z0 = 0, yz = 0, xy = 0;
        for (int k = 0; k <= n; k++)
        {
            z0 += sz[k * m] / m; yz += (sy[k] - sz[k]) / m; xy += (sx[k * m + n] - sy[k * m + n]) / m;
        }
        var origin = new Vec3d(xy + yz + z0, yz + z0, z0);
        double sum = 0, height = 0;
        for (int j = 0; j <= n; j++)
        {
            int id = n * m + j;
            sum += (sx[id] + sz[id] - origin.X - origin.Z) / m; height += (sy[id] - origin.Y) / m;
        }
        periodGap = sum / height - 2;
        double scale = 1 / height;
        return Enumerable.Range(0, count).Select(id => scale * (new Vec3d(sx[id], sy[id], sz[id]) - origin)).ToArray();
    }

    private static int[] FreeMap(int count, Func<int, bool> held, out int free)
    {
        var map = new int[count]; free = 0;
        for (int i = 0; i < count; i++) map[i] = held(i) ? -1 : free++;
        return map;
    }

    private static SparseSymmetricSolver Dirichlet(Vec3d[] x, int[][] faces, int[] map, int free)
    {
        var a = new SparseSymmetricSolver.Builder(free);
        Stiffness(x, faces, (i, j, k) =>
        {
            int p = map[i], q = map[j];
            if (p >= 0) a.Add(p, p, k);
            if (q >= 0) a.Add(q, q, k);
            if (p >= 0 && q >= 0) a.Add(Math.Min(p, q), Math.Max(p, q), -k);
        });
        return SparseSymmetricSolver.Factor(a) ?? throw new InvalidOperationException("The Batwing's adjoint patch could not be solved.");
    }

    private static double[] DirichletSolve(SparseSymmetricSolver solver, int[] map, Vec3d[] x, int[][] faces, double[] values)
    {
        var b = new double[map.Count(q => q >= 0)];
        Stiffness(x, faces, (i, j, k) =>
        {
            if (map[i] >= 0 && map[j] < 0) b[map[i]] += k * values[j];
            if (map[j] >= 0 && map[i] < 0) b[map[j]] += k * values[i];
        });
        var s = solver.Solve(b);
        return values.Select((value, i) => map[i] < 0 ? value : s[map[i]]).ToArray();
    }

    /// <summary>Stage 3: the critical point of the mesh's own area, sides on their mirrors and on the line.</summary>
    private static Patch Newton(Vec3d[] x, int[][] faces, int n)
    {
        int m = n + 1, count = m * m;
        double third = 1.0 / 3;
        // Projection onto what the symmetry leaves free: a mirror, an axis, or everything
        Vec3d Keep(int id, Vec3d p)
        {
            int i = id / m, j = id % m;
            if (i == 0 && j == 0) return new Vec3d(p.X, 0, 0);
            if (i == 0 && j == n) { double s = (p.X + p.Y + p.Z) * third; return new Vec3d(s, s, s); }
            if (i == 0) { double s = (p.Y + p.Z) / 2; return new Vec3d(p.X, s, s); }
            if (j == 0) return new Vec3d(p.X, p.Y, 0);
            if (j == n) { double s = (p.X + p.Y) / 2; return new Vec3d(s, s, p.Z); }
            return p;
        }
        // Angle of the surface round a vertex that belongs to this patch
        double Share(int id)
        {
            int i = id / m, j = id % m;
            if (i == 0 && j == 0) return Math.PI / 4;
            if (i == 0 && j == n) return Math.PI / 3;
            return i == 0 || j == 0 || j == n ? Math.PI : 2 * Math.PI;
        }
        for (int id = 0; id < count; id++)
        {
            if (id < n * m) { x[id] = Keep(id, x[id]); continue; }
            int j = id - n * m;
            double t = j == 0 ? 1 : j == n ? 0 : Math.Max(0, Math.Min(1, (x[id].X - x[id].Z) / 2));
            x[id] = new Vec3d(1 + t, 1, 1 - t);
        }
        var map = FreeMap(count, id => id >= n * m, out int free);

        // Area does not change when vertices slide along the surface, so Newton leaves their spacing alone: the
        // first steps also average it, sides along themselves, or the necks keep slivers
        var ring = new HashSet<int>[count];
        for (int id = 0; id < count; id++) ring[id] = new HashSet<int>();
        foreach (var t in faces) for (int k = 0; k < 3; k++) { ring[t[k]].Add(t[(k + 1) % 3]); ring[t[k]].Add(t[(k + 2) % 3]); }
        Vec3d Slide(int id, Vec3d nrm)
        {
            int i = id / m, j = id % m;
            if ((i == 0 || i == n) && (j == 0 || j == n)) return Vec3d.Zero;
            var mean = Vec3d.Zero;
            foreach (int w in ring[id]) mean += x[w] / ring[id].Count;
            var d = 0.5 * (mean - x[id]);
            if (i == n) { double t = (d.X - d.Z) / 2; return new Vec3d(t, 0, -t); }
            d = Keep(id, d);
            return d - Vec3d.Dot(d, nrm) * nrm;
        }
        const int spreading = 40;
        double step = double.MaxValue; int descending = 0;
        for (int iter = 0; iter < spreading + 25 && step > 1e-12; iter++)
        {
            var angle = new double[count]; var normal = new Vec3d[count]; var grad = new Vec3d[count];
            var h = new SparseSymmetricSolver.Builder(free);
            foreach (var t in faces)
            {
                var face = Vec3d.Cross(x[t[1]] - x[t[0]], x[t[2]] - x[t[0]]).Normalized();
                for (int k = 0; k < 3; k++)
                {
                    Vec3d u = x[t[(k + 1) % 3]] - x[t[k]], v = x[t[(k + 2) % 3]] - x[t[k]];
                    double corner = Math.Atan2(Vec3d.Cross(u, v).Length, Vec3d.Dot(u, v));
                    angle[t[k]] += corner; normal[t[k]] += corner * face;
                }
            }
            Stiffness(x, faces, (i, j, k) =>
            {
                var g = k * (x[i] - x[j]); grad[i] += g; grad[j] -= g;
                int p = map[i], q = map[j];
                if (p >= 0) h.Add(p, p, k);
                if (q >= 0) h.Add(q, q, k);
                if (p >= 0 && q >= 0) h.Add(Math.Min(p, q), Math.Max(p, q), -k);
            });
            var b = new double[free];
            for (int id = 0; id < count; id++)
            {
                if (map[id] < 0) continue;
                normal[id] = Keep(id, normal[id]).Normalized();
                b[map[id]] = -Vec3d.Dot(Keep(id, grad[id]), normal[id]);
                h.Add(map[id], map[id], 2 * (Share(id) - angle[id]));   // 2 ∫K = −∫|A|²
            }
            var solver = SparseSymmetricSolver.Factor(h, 1e-14, allowIndefinite: true) ?? throw new InvalidOperationException("The Batwing's second variation is singular.");
            var du = solver.Solve(b);
            step = du.Max(Math.Abs); descending = solver.NegativePivotCount;
            if (!(step < 0.2)) throw new InvalidOperationException("The Batwing patch did not converge.");
            var slide = iter < spreading ? Enumerable.Range(0, count).Select(id => Slide(id, normal[id])).ToArray() : null;
            for (int id = 0; id < count; id++)
            {
                if (map[id] >= 0) x[id] += du[map[id]] * normal[id];
                if (slide != null) { x[id] += slide[id]; step = Math.Max(step, slide[id].Length); }
            }
        }
        if (step > 1e-7) throw new InvalidOperationException($"The Batwing patch did not converge (last step {step:G2}).");
        return new Patch(n, x, faces, step, descending);
    }
}
