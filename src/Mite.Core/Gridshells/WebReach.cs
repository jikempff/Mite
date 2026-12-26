// How much of a surface an asymptotic web can reach from its seed.
//
// A web is fixed by the nodes on the two asymptotic curves through its seed;
// every other node is the crossing of a curve of one family through a node of
// the first seed curve with a curve of the other family through a node of the
// second ("By alternately drawing each curve and using their intersections as
// new starting point": Schling, Hitrec, Schikore & Barthel 2017, Design and
// Construction of the Asymptotic Pavilion, Structural Membranes 2017, §3.3).
// The asymptotic curves are the characteristics of the surface, and values on
// two characteristics through one point decide a solution only in the
// characteristic quadrilateral they span (Goursat's problem: Encyclopedia of
// Mathematics, "Goursat problem", after Goursat 1923 and Courant & Hilbert
// 1965, vol. 2). So a point is reached if and only if both asymptotic curves
// through it cross a seed curve before they leave the surface or its K < 0
// part. The rest gets laths of one family or none, whatever the Spacing.
//
// The test needs no web: with the two curves a_i, b_i through each of n sample
// points and the crossings C_ij = (a_i meets b_j), a web seeded at sample j
// reaches sample i when C_ij and C_ji hold. One set of traces therefore rates
// every sample as a seed. Flat points, where more than two curves meet, are
// rated by their own rays.
//
// Check in closed form: on z = x² − y² over |x|, |y| ≤ 1 the curves are
// u = x + y = const and v = x − y = const, the square is |u| + |v| ≤ 2, and a
// seed at (s, 0) reaches |u|, |v| ≤ 2 − s: in plan 1 − s²/2 of the square.
using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Curvature;
using Mite.Core.Fabrication;
using Mite.Core.Geometry;

namespace Mite.Core.Gridshells;

/// <summary>
/// The share of the usable (K &lt; 0) part of a surface that an asymptotic web
/// reaches from its seed, and the seed that would reach most.
/// </summary>
public static class WebReach
{
    public class Options
    {
        /// <summary>
        /// Sample points spread over the usable region. Against the closed form on
        /// z = x² − y² the share is within 3 points at 120 and at 160 samples.
        /// </summary>
        public int Samples { get; set; } = 120;

        /// <summary>Same threshold as <see cref="AsymptoticWeb.Options.MinCrossingAngle"/> (degrees).</summary>
        public double MinCrossingAngle { get; set; } = 10.0;

        /// <summary>Same threshold as <see cref="AsymptoticWeb.Options.MinFieldMagnitude"/>.</summary>
        public double MinFieldMagnitude { get; set; } = 0.3;

        public Func<bool>? ShouldCancel { get; set; }
        public ProgressHandler? Progress { get; set; }
    }

    public sealed class Result
    {
        /// <summary>Share of the usable area (0 … 1) the given web reaches; NaN without a web, without seed curves, or on a rotational web.</summary>
        public double Share { get; set; } = double.NaN;
        /// <summary>Share the best seed found would reach; NaN when the surface has no usable region.</summary>
        public double BestShare { get; set; } = double.NaN;
        /// <summary>The best seed found, a mesh vertex (−1 when none).</summary>
        public int BestVertex { get; set; } = -1;
        public Vec3d BestSeed { get; set; }
        /// <summary>True when the best seed is a flat point (a singular node).</summary>
        public bool BestIsFlatPoint { get; set; }
        /// <summary>Samples the web does not reach.</summary>
        public List<Vec3d> Unreached { get; } = new List<Vec3d>();
        /// <summary>The samples, and the area each stands for.</summary>
        public Vec3d[] Samples { get; set; } = Array.Empty<Vec3d>();
        public double[] Weights { get; set; } = Array.Empty<double>();
        /// <summary>True when Esc ended the measurement: the shares are not filled in.</summary>
        public bool Cancelled { get; set; }
    }

    /// <summary>
    /// Rates <paramref name="web"/> (may be null: only the best seed is looked
    /// for) and every sample point as a seed.
    /// </summary>
    public static Result Measure(MeshData mesh, PrincipalCurvature.Result curvature, AsymptoticWeb.Result? web, Options? options = null)
    {
        options ??= new Options();
        var res = new Result();
        var proj = new MeshProjection(mesh);
        var field = AsymptoticCurves.ComputeDirections(curvature, mesh, options.MinCrossingAngle);
        var f1 = field.Family1; var f2 = field.Family2; var exists = field.Exists;

        var (samples, weights) = Spread(mesh, exists, Math.Max(8, options.Samples));
        int n = samples.Length;
        if (n == 0) return res;
        double step = 0.5 * Math.Max(proj.AverageEdgeLength, 1e-12);
        int maxSteps = TraceDefaults.ResolveMaxSteps(0, step, proj);
        double tol = 0.3 * proj.AverageEdgeLength;   // as in the web itself

        var a = new List<Vec3d[]>(n); var b = new List<Vec3d[]>(n);
        var progress = new ProgressScope(options.Progress, "reach");
        for (int i = 0; i < n; i++)
        {
            if (options.ShouldCancel?.Invoke() == true) { res.Cancelled = true; return res; }
            progress.Report(0.9 * i / n);
            int v = samples[i];
            foreach (var (list, dir) in new[] { (a, f1[v]), (b, f2[v]) })
                list.Add(FieldTracer.TraceBoth(proj, mesh.Vertices[v], v, f1, f2, exists, step, maxSteps, null, options.MinFieldMagnitude, dir));
        }
        res.Samples = samples.Select(v => mesh.Vertices[v]).ToArray();
        res.Weights = weights;
        double total = weights.Sum();

        // C[i, j]: the first curve of sample i meets the second curve of sample j
        var meets = new bool[n, n];
        foreach (var x in NetIntersections.Find(a, b, tol)) meets[x.CurveA, x.CurveB] = true;
        for (int i = 0; i < n; i++) meets[i, i] = true;

        // every sample as a seed; equal shares go to the one nearest the middle of the region
        var middle = Vec3d.Zero;
        for (int i = 0; i < n; i++) middle = middle + weights[i] / total * res.Samples[i];
        double bestOff = double.MaxValue;
        void Offer(double share, int vertex, bool flat)
        {
            double off = (mesh.Vertices[vertex] - middle).Length;
            bool better = res.BestVertex < 0 || share > res.BestShare + 1e-9 || (share > res.BestShare - 1e-9 && off < bestOff);
            if (!better) return;
            res.BestShare = share; res.BestVertex = vertex; res.BestSeed = mesh.Vertices[vertex]; res.BestIsFlatPoint = flat; bestOff = off;
        }
        for (int j = 0; j < n; j++)
        {
            double sum = 0;
            for (int i = 0; i < n; i++) if (meets[i, j] && meets[j, i]) sum += weights[i];
            Offer(sum / total, samples[j], false);
        }

        // flat points inside the saddle: the web's singular seeds
        foreach (int v in FlatPoints(mesh, curvature, exists))
        {
            var hit = proj.ClosestPoint(mesh.Vertices[v], v);
            var rays = AsymptoticWeb.FindRays(proj, f1, f2, exists, v, hit.Point, hit.SmoothNormal.Normalized(), 0, out bool regular);
            if (regular || rays.Count < 4 || rays.Count % 2 != 0) continue;
            var o = new AsymptoticWeb.Options { MinFieldMagnitude = options.MinFieldMagnitude };
            var lines = rays.Select(r => AsymptoticWeb.TraceRay(proj, f1, f2, exists, hit.Point, r.Start, r.Dir, v, step, maxSteps, o, out _)).ToList();
            Offer(Reached(a, b, lines, tol).Select((ok, i) => ok ? weights[i] : 0).Sum() / total, v, true);
        }

        if (web != null && web.SeedCurves.Count > 0)
        {
            var reached = Reached(a, b, web.SeedCurves, tol);
            double sum = 0;
            for (int i = 0; i < n; i++)
                if (reached[i]) sum += weights[i];
                else res.Unreached.Add(res.Samples[i]);
            res.Share = sum / total;
        }
        progress.Done();
        return res;
    }

    /// <summary>Per sample: do both of its curves meet one of the seed curves?</summary>
    private static bool[] Reached(List<Vec3d[]> a, List<Vec3d[]> b, IReadOnlyList<Vec3d[]> seedCurves, double tol)
    {
        var inA = new bool[a.Count]; var inB = new bool[b.Count];
        foreach (var x in NetIntersections.Find(a, seedCurves, tol)) inA[x.CurveA] = true;
        foreach (var x in NetIntersections.Find(b, seedCurves, tol)) inB[x.CurveA] = true;
        return inA.Zip(inB, (p, q) => p && q).ToArray();
    }

    /// <summary>
    /// Farthest-point samples of the usable vertices (off the mesh border, where
    /// one half of a curve has no length), each weighted by the area nearest to it.
    /// </summary>
    private static (int[] Samples, double[] Weights) Spread(MeshData mesh, bool[] usable, int count)
    {
        int nv = mesh.VertexCount;
        var area = new double[nv];
        var edges = new Dictionary<(int, int), int>();
        foreach (var f in mesh.Faces)
        {
            for (int k = 1; k + 1 < f.Length; k++)
            {
                double t = Vec3d.Cross(mesh.Vertices[f[k]] - mesh.Vertices[f[0]], mesh.Vertices[f[k + 1]] - mesh.Vertices[f[0]]).Length / 6.0;
                area[f[0]] += t; area[f[k]] += t; area[f[k + 1]] += t;
            }
            for (int k = 0; k < f.Length; k++)
            {
                int u = f[k], v = f[(k + 1) % f.Length];
                var key = u < v ? (u, v) : (v, u);
                edges.TryGetValue(key, out int c); edges[key] = c + 1;
            }
        }
        var border = new bool[nv];
        foreach (var e in edges) if (e.Value == 1) border[e.Key.Item1] = border[e.Key.Item2] = true;

        var region = Enumerable.Range(0, nv).Where(i => usable[i]).ToArray();
        var pool = region.Where(i => !border[i]).ToArray();
        if (pool.Length == 0) return (Array.Empty<int>(), Array.Empty<double>());
        var centre = Vec3d.Zero;
        foreach (int i in pool) centre = centre + mesh.Vertices[i];
        centre = centre / pool.Length;

        var samples = new List<int>();
        var near = Enumerable.Repeat(double.MaxValue, pool.Length).ToArray();
        int next = 0;
        for (int i = 1; i < pool.Length; i++)
            if ((mesh.Vertices[pool[i]] - centre).LengthSquared < (mesh.Vertices[pool[next]] - centre).LengthSquared) next = i;
        while (samples.Count < Math.Min(count, pool.Length))
        {
            samples.Add(pool[next]);
            var p = mesh.Vertices[pool[next]];
            int far = 0;
            for (int i = 0; i < pool.Length; i++)
            {
                near[i] = Math.Min(near[i], (mesh.Vertices[pool[i]] - p).LengthSquared);
                if (near[i] > near[far]) far = i;
            }
            if (near[far] <= 0) break;
            next = far;
        }
        var weights = new double[samples.Count];
        foreach (int i in region)
        {
            int best = 0; double d = double.MaxValue;
            for (int k = 0; k < samples.Count; k++)
            {
                double e = (mesh.Vertices[samples[k]] - mesh.Vertices[i]).LengthSquared;
                if (e < d) { d = e; best = k; }
            }
            weights[best] += area[i];
        }
        return (samples.ToArray(), weights);
    }

    /// <summary>Vertices nearest the flat points (k1 = k2 = 0) that lie inside the saddle, at most eight.</summary>
    private static IEnumerable<int> FlatPoints(MeshData mesh, PrincipalCurvature.Result curvature, bool[] exists)
    {
        double mean = 0;
        for (int i = 0; i < mesh.VertexCount; i++) mean += Math.Max(Math.Abs(curvature.K1[i]), Math.Abs(curvature.K2[i]));
        mean /= Math.Max(1, mesh.VertexCount);
        // flat against the surface's own curvature, and flatter than every neighbour
        var low = new bool[mesh.VertexCount];
        double K(int i) => Math.Max(Math.Abs(curvature.K1[i]), Math.Abs(curvature.K2[i]));
        for (int i = 0; i < low.Length; i++) low[i] = K(i) < 0.15 * mean;
        var touches = new int[mesh.VertexCount];
        foreach (var f in mesh.Faces)
            foreach (int i in f)
                foreach (int j in f)
                    if (i != j) { if (K(j) < K(i)) low[i] = false; if (exists[j]) touches[i]++; }
        return Enumerable.Range(0, low.Length).Where(i => low[i] && touches[i] > 0 && !exists[i]).OrderBy(K).Take(8);
    }
}
