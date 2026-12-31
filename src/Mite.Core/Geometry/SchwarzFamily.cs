using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Mite.Core.Geometry;

/// <summary>
/// The Schwarz D surface, the gyroid and the Schwarz P surface from their
/// Weierstrass data, with the exact curvature at every vertex. They are one
/// surface bent without stretching (Bonnet transformation), so one angle
/// θ runs through all three: 0° D, 38.01° gyroid, 90° P. Between them the
/// pieces are minimal surfaces too, but do not repeat in space.
///
/// Formulas (Schwarz &amp; Gompper 2002, Bicontinuous surfaces in
/// self-assembling amphiphilic systems, eq. 10 and Table 1; the gyroid is
/// Schoen's of 1970):
///   x = Re e^{iθ} ∫ R(w) (1 − w², i(1 + w²), 2w) dw,  R = (w⁸ − 14w⁴ + 1)^(−1/2),
///   K = −4 / (|R|² (1 + |w|²)⁴), zero at the eight poles of R (flat points),
///   θ of the gyroid = arctan(K(1/2) / K(√3/2)), complete elliptic integrals.
///
/// Construction (Mite's own, checked in SchwarzFamilyTests).
/// 1. The second fundamental form is ∓2 Re(e^{iθ} R dw²), so in the coordinate
///    ζ = ∫ √R dw every asymptotic curve and every curvature line is straight,
///    at the angle −θ/2 (+45°). ζ maps one face of the cube inscribed in the
///    Gauss sphere, whose corners are the poles, to a square. Twelve such
///    square patches make the surface's repeating unit, six round each flat
///    point. The mesh is the square's grid: on D its lines are asymptotic
///    curves, on P curvature lines.
/// 2. w(ζ) and x(ζ) follow from dw/dζ = R^(−1/2), integrated by Runge–Kutta
///    with steps that shrink towards the poles; the corners by quadrature.
/// 3. A half turn about the surface normal at the middle of a patch's side
///    keeps the metric and the second fundamental form, hence is a symmetry of
///    every member of the family; it gives the neighbour across that side.
/// </summary>
public static class SchwarzFamily
{
    public const double DiamondAngle = 0;
    /// <summary>arctan(K(1/2) / K(√3/2)) in degrees, measured from D.</summary>
    public const double GyroidAngle = 38.014773989108;
    public const double PrimitiveAngle = 90;

    public enum Piece
    {
        /// <summary>Six quarter patches round one flat point: on D the surface spanned by six edges of a cube (the unit of Schling's pavilion), on P one eighth of the cubic cell.</summary>
        Module = 1,
        /// <summary>One square patch: on D bounded by four edges of a regular tetrahedron, flat points at the corners only.</summary>
        Patch = 2,
        /// <summary>A module and the six modules across its sides.</summary>
        Rosette = 3,
        /// <summary>P only: eight modules, the node with six round openings that fills one cubic cell.</summary>
        Node = 4
    }

    /// <summary>A mesh of the surface and its exact differential geometry.</summary>
    public sealed class Result
    {
        public MeshData Mesh { get; }
        /// <summary>Exact values per vertex, normals as the mesh winds. At a flat point K = 0 and the directions are zero.</summary>
        public AnalyticSurface.Curvature[] Truth { get; }
        /// <summary>The flat points of the piece (K = 0), as vertex indices.</summary>
        public int[] FlatPoints { get; }
        /// <summary>Quads of the grid before triangulation.</summary>
        public int[][] Quads { get; }
        internal Result(MeshData mesh, AnalyticSurface.Curvature[] truth, int[] flat, int[][] quads)
        { Mesh = mesh; Truth = truth; FlatPoints = flat; Quads = quads; }
    }

    /// <summary>
    /// A piece of the surface at the Bonnet angle <paramref name="angle"/> (degrees).
    /// <paramref name="cube"/> is the edge of the cube that holds one module of D; lengths on
    /// the surface do not depend on the angle, and neither do the mesh's faces.
    /// <paramref name="side"/>: segments along a quarter patch.
    /// </summary>
    public static Result Build(Piece piece, double angle = 0, double cube = 2, int side = 10)
    {
        if (!Enum.IsDefined(typeof(Piece), piece))
            throw new ArgumentException($"Unknown piece {(int)piece}: 1 module, 2 patch, 3 rosette, 4 node.", nameof(piece));
        if (!(cube > 0) || double.IsInfinity(cube)) throw new ArgumentException("The cube edge must be positive.", nameof(cube));
        if (double.IsNaN(angle) || double.IsInfinity(angle)) throw new ArgumentException("The angle must be a number of degrees.", nameof(angle));
        if (piece == Piece.Node && Math.Abs(angle - PrimitiveAngle) > 1e-6)
            throw new ArgumentException("The node with six openings closes only on Schwarz P, at 90 degrees.", nameof(angle));
        side = Math.Max(1, side);

        var grid = new Grid(side);
        double theta = angle * Math.PI / 180;
        var here = Copies(grid, piece, theta);
        // which corners of neighbouring patches are one vertex is read on D, which never meets itself:
        // every angle then has the same vertices and faces
        var onD = Copies(grid, piece == Piece.Node ? Piece.Module : piece, 0);

        var points = new List<Vec3d>(); var normals = new List<Vec3d>(); var ks = new List<double>();
        var d1 = new List<Vec3d>(); var d2 = new List<Vec3d>();
        var quads = new List<int[]>();
        var weld = new Welder(1e-6);
        for (int c = 0; c < here.Count; c++)
        {
            var (move, quarter) = here[c]; var moveD = onD[c].move;
            var id = new int[(side + 1) * (side + 1)];
            for (int i = 0; i <= side; i++) for (int j = 0; j <= side; j++)
            {
                int g = grid.Quarter(quarter, i, j);
                int v = weld.Add(moveD.Point(grid.At(g, 0)), out bool isNew);
                id[i * (side + 1) + j] = v;
                if (!isNew) continue;
                points.Add(move.Point(grid.At(g, theta)));
                normals.Add(move.Turn * grid.Normal(g));
                ks.Add(grid.IsCorner(g) ? 0 : grid.Curvature(g));
                d1.Add(grid.IsCorner(g) ? Vec3d.Zero : move.Turn * grid.Direction(g, theta, -theta / 2));
                d2.Add(grid.IsCorner(g) ? Vec3d.Zero : move.Turn * grid.Direction(g, theta, Math.PI / 2 - theta / 2));
            }
            for (int i = 0; i < side; i++) for (int j = 0; j < side; j++)
                quads.Add(new[] { id[i * (side + 1) + j], id[(i + 1) * (side + 1) + j], id[(i + 1) * (side + 1) + j + 1], id[i * (side + 1) + j + 1] });
        }

        // centred on the flat point (module, rosette) or on the middle of the patch
        Vec3d centre = here[0].move.Point(piece == Piece.Patch ? Vec3d.Zero : grid.At(grid.Corner(0), theta));
        for (int i = 0; i < points.Count; i++) points[i] -= centre;
        if (piece == Piece.Node) Mirror(points, normals, ks, d1, d2, quads);

        double s = cube / grid.ModuleEdge;
        var verts = points.Select(p => s * p).ToArray();
        var truth = new AnalyticSurface.Curvature[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            double k = ks[i] / (s * s), r = Math.Sqrt(-k);
            var a1 = (d1[i] + d2[i]).Normalized(); var a2 = (d1[i] - d2[i]).Normalized();
            truth[i] = new AnalyticSurface.Curvature(verts[i], normals[i], k, 0, r, -r, d1[i], d2[i], a1, a2, k < 0, false);
        }
        var faces = new List<int[]>();
        foreach (var q in quads)
        {
            // the diagonal that leaves six equal triangles round a flat point; the same one at every angle
            faces.Add(new[] { q[0], q[1], q[3] }); faces.Add(new[] { q[1], q[2], q[3] });
        }
        return new Result(new MeshData(verts, faces.ToArray()), truth, Enumerable.Range(0, verts.Length).Where(i => truth[i].K == 0).ToArray(), quads.ToArray());
    }

    /// <summary>Quarter patches of a piece: rigid move of the basic patch and the quarter (the one at corner 0–3).</summary>
    private static List<(Move move, int quarter)> Copies(Grid grid, Piece piece, double theta)
    {
        var turns = Enumerable.Range(0, 4).Select(k => Move.HalfTurn(grid.At(grid.SideMiddle(k), theta), grid.Normal(grid.SideMiddle(k)))).ToArray();
        var list = new List<(Move, int)>();
        if (piece == Piece.Patch)
        {
            for (int q = 0; q < 4; q++) list.Add((Move.Identity, q));
            return list;
        }
        // round the flat point: crossing side (q, q + 1), the half turn brings corner q + 1 to it
        var m = Move.Identity;
        for (int k = 0; k < 6; k++) { list.Add((m, k % 4)); m = m.After(turns[k % 4]); }
        if (piece != Piece.Rosette) return list;
        // the module's sides have the patches' side middles in their middles: the same half turns lead across them
        var module = list.ToArray();
        foreach (var (move, q) in module)
        {
            var side = move.After(turns[q % 4]).After(move.Inverse());
            foreach (var (other, oq) in module) list.Add((side.After(other), oq));
        }
        return list;
    }

    /// <summary>The module of P in the cube it fills, reflected in the three faces that meet at one corner on its threefold axis.</summary>
    private static void Mirror(List<Vec3d> points, List<Vec3d> normals, List<double> ks, List<Vec3d> d1, List<Vec3d> d2, List<int[]> quads)
    {
        double half = points.Max(p => p.X);
        var axis = normals[Enumerable.Range(0, points.Count).First(i => ks[i] == 0)];
        var corner = new Vec3d(half * Math.Sign(axis.X), half * Math.Sign(axis.Y), half * Math.Sign(axis.Z));
        var p0 = points.Select(p => p - corner).ToArray(); var n0 = normals.ToArray(); var k0 = ks.ToArray();
        var a0 = d1.ToArray(); var b0 = d2.ToArray(); var q0 = quads.ToArray();
        points.Clear(); normals.Clear(); ks.Clear(); d1.Clear(); d2.Clear(); quads.Clear();
        var weld = new Welder(1e-6);
        for (int m = 0; m < 8; m++)
        {
            Vec3d F(Vec3d v) => new Vec3d((m & 1) != 0 ? -v.X : v.X, (m & 2) != 0 ? -v.Y : v.Y, (m & 4) != 0 ? -v.Z : v.Z);
            bool odd = ((m & 1) + (m >> 1 & 1) + (m >> 2)) % 2 == 1;
            var id = new int[p0.Length];
            for (int i = 0; i < p0.Length; i++)
            {
                id[i] = weld.Add(F(p0[i]), out bool isNew);
                if (!isNew) continue;
                // a reflection turns the winding over; the faces below are wound back, so the normal is
                // the reflected one and both curvatures keep their sign
                points.Add(F(p0[i])); ks.Add(k0[i]); normals.Add(F(n0[i])); d1.Add(F(a0[i])); d2.Add(F(b0[i]));
            }
            foreach (var q in q0) quads.Add(odd ? new[] { id[q[0]], id[q[3]], id[q[2]], id[q[1]] } : q.Select(v => id[v]).ToArray());
        }
    }

    /// <summary>Proper rigid motion x → Turn x + Shift.</summary>
    private readonly struct Move
    {
        public readonly Matrix3d Turn; public readonly Vec3d Shift;
        public Move(Matrix3d turn, Vec3d shift) { Turn = turn; Shift = shift; }
        public static Move Identity => new Move(Matrix3d.Identity, Vec3d.Zero);
        public Vec3d Point(Vec3d p) => Turn * p + Shift;
        public Move After(Move first) => new Move(Product(Turn, first.Turn), Turn * first.Shift + Shift);
        private static Matrix3d Product(Matrix3d a, Matrix3d b)
        {
            double E(int r, int c) => a[r, 0] * b[0, c] + a[r, 1] * b[1, c] + a[r, 2] * b[2, c];
            return new Matrix3d(E(0, 0), E(0, 1), E(0, 2), E(1, 0), E(1, 1), E(1, 2), E(2, 0), E(2, 1), E(2, 2));
        }
        public Move Inverse() { var t = Turn.Transpose(); return new Move(t, -1.0 * (t * Shift)); }
        public static Move HalfTurn(Vec3d p, Vec3d n)
        {
            var t = new Matrix3d(2 * n.X * n.X - 1, 2 * n.X * n.Y, 2 * n.X * n.Z, 2 * n.X * n.Y, 2 * n.Y * n.Y - 1, 2 * n.Y * n.Z, 2 * n.X * n.Z, 2 * n.Y * n.Z, 2 * n.Z * n.Z - 1);
            return new Move(t, p - t * p);
        }
    }

    private sealed class Welder
    {
        private readonly double cell; private readonly List<Vec3d> known = new List<Vec3d>();
        private readonly Dictionary<(long, long, long), int> bins = new Dictionary<(long, long, long), int>();
        public Welder(double cell) { this.cell = cell; }
        public int Add(Vec3d p, out bool isNew)
        {
            long x = (long)Math.Floor(p.X / cell), y = (long)Math.Floor(p.Y / cell), z = (long)Math.Floor(p.Z / cell);
            isNew = false;
            for (long i = -1; i <= 1; i++) for (long j = -1; j <= 1; j++) for (long k = -1; k <= 1; k++)
                if (bins.TryGetValue((x + i, y + j, z + k), out int hit) && (known[hit] - p).Length < cell) return hit;
            isNew = true; bins[(x, y, z)] = known.Count; known.Add(p);
            return known.Count - 1;
        }
    }

    /// <summary>
    /// The basic patch on a grid (a, b), a and b from −Side to Side, ζ = L ((a + b) + i (b − a)) / (2 Side).
    /// Corner 0 lies at (Side, Side), corner k at i^k times it.
    /// </summary>
    private sealed class Grid
    {
        private static readonly double Pole = Math.Pow(7 - 4 * Math.Sqrt(3), 0.25);
        private readonly int n, m;
        private readonly Complex[] w; private readonly Complex[][] f;
        /// <summary>Edge of the cube of one module of D before scaling: √2 times the corner's x.</summary>
        public double ModuleEdge { get; }

        public Grid(int side)
        {
            n = side; m = 2 * side + 1;
            w = new Complex[m * m]; f = new Complex[m * m][];
            // along the real axis to the pole r = r0 (1 − u²): the integrands become smooth in u
            double ToPole(Func<double, double> g)
            {
                const int steps = 2000; double sum = 0;
                for (int i = 0; i <= steps; i++)
                {
                    double u = (double)i / steps, r = Pole * (1 - u * u);
                    // P(r) = r⁸ − 14 r⁴ + 1 = (r0⁴ − r⁴)(1/r0⁴ − r⁴), and r0 − r = r0 u²: u divided out of √P
                    double r4 = r * r * r * r, p4 = Pole * Pole * Pole * Pole;
                    double rest = Pole * (Pole + r) * (Pole * Pole + r * r) * (1 / p4 - r4);
                    double value = g(r) * 2 * Pole / Math.Sqrt(rest);
                    sum += value * (i == 0 || i == steps ? 1 : i % 2 == 1 ? 4 : 2);
                }
                return sum / (3 * steps);
            }
            var corner = new[] { new Complex(ToPole(r => 1 - r * r), 0), new Complex(0, ToPole(r => 1 + r * r)), new Complex(ToPole(r => 2 * r), 0) };
            double length = PoleDistance();
            ModuleEdge = corner[0].Real * Math.Sqrt(2);
            for (int a = 0; a <= n; a++) for (int b = a; b <= n; b++)
            {
                Complex z = length * new Complex(a + b, b - a) / (2.0 * n), wz; Complex[] fz;
                if (a == n && b == n) { wz = Pole; fz = corner; }
                else (wz, fz) = Integrate(z, length);
                // the patch's own symmetries: complex conjugation, then quarter turns
                foreach (bool mirror in new[] { false, true })
                {
                    int i = mirror ? b : a, j = mirror ? a : b;
                    Complex ww = mirror ? Complex.Conjugate(wz) : wz;
                    var ff = mirror ? new[] { Complex.Conjugate(fz[0]), -Complex.Conjugate(fz[1]), Complex.Conjugate(fz[2]) } : fz;
                    for (int turn = 0; turn < 4; turn++)
                    {
                        w[Index(i, j)] = ww; f[Index(i, j)] = ff;
                        (i, j) = (-j, i); ww *= Complex.ImaginaryOne; ff = new[] { ff[1], -ff[0], -ff[2] };
                    }
                }
            }
        }

        private int Index(int a, int b) => (a + n) * m + b + n;
        public int Corner(int k) => k switch { 0 => Index(n, n), 1 => Index(-n, n), 2 => Index(-n, -n), _ => Index(n, -n) };
        /// <summary>Middle of the side from corner k to corner k + 1.</summary>
        public int SideMiddle(int k) => k switch { 0 => Index(0, n), 1 => Index(-n, 0), 2 => Index(0, -n), _ => Index(n, 0) };
        public bool IsCorner(int g) { int a = g / m - n, b = g % m - n; return Math.Abs(a) == n && Math.Abs(b) == n; }
        /// <summary>Grid point (i, j) of the quarter at corner q, both counted away from the middle, turned the same way in every quarter.</summary>
        public int Quarter(int q, int i, int j) => q switch { 0 => Index(i, j), 1 => Index(-j, i), 2 => Index(-i, -j), _ => Index(j, -i) };

        private static Complex P(Complex w) { var w4 = w * w * w * w; return w4 * w4 - 14 * w4 + 1; }

        private static double PoleDistance()
        {
            // L = ∫ P^(−1/4) dr with r = r0 (1 − v⁴): dr = 4 r0 v³ dv and P^(−1/4) = v^(−1) rest^(−1/4)
            const int steps = 2000; double sum = 0, p4 = Pole * Pole * Pole * Pole;
            for (int i = 0; i <= steps; i++)
            {
                double v = (double)i / steps, r = Pole * (1 - v * v * v * v), r4 = r * r * r * r;
                double rest = Pole * (Pole + r) * (Pole * Pole + r * r) * (1 / p4 - r4);
                sum += 4 * Pole * v * v * Math.Pow(rest, -0.25) * (i == 0 || i == steps ? 1 : i % 2 == 1 ? 4 : 2);
            }
            return sum / (3 * steps);
        }

        /// <summary>Runge–Kutta along the ray from the middle to ζ, for w and x together.</summary>
        private static (Complex w, Complex[] f) Integrate(Complex target, double length)
        {
            Complex w = Complex.Zero; var f = new[] { Complex.Zero, Complex.Zero, Complex.Zero };
            double end = target.Magnitude, at = 0;
            if (end == 0) return (w, f);
            Complex dir = target / end, one = Complex.ImaginaryOne;
            (Complex, Complex, Complex, Complex) Slope(Complex v)
            {
                Complex q = Complex.Pow(P(v), 0.25), e = dir / q, v2 = v * v;
                return (dir * q, (1 - v2) * e, one * (1 + v2) * e, 2 * v * e);
            }
            while (at < end)
            {
                double gap = Math.Min((dir * at - length).Magnitude, (dir * at - one * length).Magnitude);
                double h = 0.01 * gap;
                if (at + h >= end) h = end - at;
                var a = Slope(w); var b = Slope(w + h / 2 * a.Item1); var c = Slope(w + h / 2 * b.Item1); var d = Slope(w + h * c.Item1);
                w += h / 6 * (a.Item1 + 2 * b.Item1 + 2 * c.Item1 + d.Item1);
                f[0] += h / 6 * (a.Item2 + 2 * b.Item2 + 2 * c.Item2 + d.Item2);
                f[1] += h / 6 * (a.Item3 + 2 * b.Item3 + 2 * c.Item3 + d.Item3);
                f[2] += h / 6 * (a.Item4 + 2 * b.Item4 + 2 * c.Item4 + d.Item4);
                at += h;
            }
            return (w, f);
        }

        // The cube of the Gauss sphere stands on an edge in the paper's axes: an eighth of a turn about z aligns it
        private static Vec3d Align(double x, double y, double z) { double c = Math.Sqrt(0.5); return new Vec3d(c * (x - y), c * (x + y), z); }

        public Vec3d At(int g, double theta)
        {
            var e = Complex.FromPolarCoordinates(1, theta); var v = f[g];
            return Align((e * v[0]).Real, (e * v[1]).Real, (e * v[2]).Real);
        }

        public Vec3d Normal(int g)
        {
            var v = w[g]; double r2 = v.Real * v.Real + v.Imaginary * v.Imaginary;
            return Align(2 * v.Real / (1 + r2), 2 * v.Imaginary / (1 + r2), (r2 - 1) / (1 + r2));
        }

        public double Curvature(int g)
        {
            var v = w[g]; double r = 1 + v.Real * v.Real + v.Imaginary * v.Imaginary;
            return -4 * P(v).Magnitude / (r * r * r * r);
        }

        /// <summary>Unit tangent along dζ = e^{i phi}.</summary>
        public Vec3d Direction(int g, double theta, double phi)
        {
            Complex v = w[g], e = Complex.FromPolarCoordinates(1, theta + phi) / Complex.Pow(P(v), 0.25);
            return Align((e * (1 - v * v)).Real, (e * Complex.ImaginaryOne * (1 + v * v)).Real, (e * 2 * v).Real).Normalized();
        }
    }
}
