// Evenly spaced curve families, webs and geodesic patterns.
//
// Sources for the geodesic layouts:
//   Jobard & Lefer 1997, "Creating evenly-spaced streamlines of arbitrary density" — the seed /
//     stop-distance scheme of the fill layout.
//   Pottmann, Huang, Deng, Schiftner, Kilian, Guibas & Wallner 2010, "Geodesic patterns", ACM TOG
//     29(4) — §2: the width of a strip between neighbouring geodesics obeys the Jacobi equation
//     w″ + K w = 0 (constant only where K = 0, so strips converge wherever K > 0); §3: evolution of
//     a geodesic 1-pattern and "broken geodesics", patterns of geodesic arcs meeting at breakpoints
//     where the width leaves W ± ε — the arcs themselves are never bent (JacobiStartAngle,
//     EndGeodesicAtNeighbours).
//   Weinand & Pirazzi 2006, "Geodesic lines on free-form surfaces — optimized grids for timber rib
//     shells", WCTE Portland — boards along geodesics stay straight and are "subjected only to
//     bending about their weak axis and to torsion": a geodesic lath has no in-surface curvature,
//     which is why a lath that meets a neighbour is cut, not bent onto it.
//   Schling, Hitrec & Barthel 2017; Schling 2018 (Repetitive Structures) — the web layout of
//     asymptotic gridshells (curves started from a guide curve or the border, run to the edge).
using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Geometry;

namespace Mite.Core.Gridshells;

/// <summary>
/// Evenly-spaced curve placement on a mesh, adapted from the Jobard-Lefer
/// streamline algorithm: trace one curve, spawn candidate seeds offset one
/// spacing to each side, keep candidates that are far enough from every
/// accepted curve, and stop traces when they close in on an existing curve.
/// Produces a complete, uniformly dense family from a single starting seed.
/// Webs (border, seed cross, guide curve) follow the layout of built
/// asymptotic gridshells: Schling, Hitrec &amp; Barthel 2017, "Designing Grid
/// Structures Using Asymptotic Curve Networks" (DMS 2017: the net drawn
/// alternately from the nodes of the other family, the node-to-node distance
/// along the curves the one repeated parameter); Schling 2018, "Repetitive
/// Structures" (TUM), §4.3. Geodesic families from a curve: Pottmann, Huang,
/// Deng, Schiftner, Kilian, Guibas &amp; Wallner 2010, "Geodesic patterns"
/// (ACM TOG 29(4)), §2 (initial tangents geodesically parallel along the
/// source curve), §3 (Jacobi-field evolution); border-seeded geodesic timber
/// shells: Pirazzi &amp; Weinand 2006 (IBOIS, EPFL).
/// </summary>
/// <summary>How a family of curves is laid out over the surface (see <see cref="EvenlySpacedNet.Options.Layout"/>).</summary>
public enum NetLayout
{
    /// <summary>Evenly spaced fill: curves inserted and stopped to keep the spacing (T-junctions).</summary>
    Fill,
    /// <summary>Web seeded every Spacing along the mesh border; every curve border to border.</summary>
    WebBorder,
    /// <summary>Web seeded every Spacing along the crossing curve through the seed; every curve border to border.</summary>
    WebCross,
    /// <summary>
    /// Evenly spaced fill by farthest-point seeding (Mebarki, Alliez &amp; Devillers
    /// 2005): every new curve starts at the point farthest from all curves and
    /// from the border, until no gap is wider than Saturation · Spacing. Direction
    /// fields only (asymptotic, principal, conjugate); geodesic families treat it
    /// as Fill.
    /// </summary>
    FillFarthest,
}

public static partial class EvenlySpacedNet
{
    public class Options
    {
        /// <summary>Target distance between adjacent curves (0 = automatic, bounding box / 30).</summary>
        public double Spacing { get; set; } = 0.0;

        /// <summary>Integration step (0 = automatic: Spacing / 10, capped at half a mesh edge).</summary>
        public double StepSize { get; set; } = 0.0;

        /// <summary>Steps per half-curve (0 = automatic, from the mesh size).</summary>
        public int MaxSteps { get; set; } = 0;

        /// <summary>Safety cap on the number of curves.</summary>
        public int MaxCurves { get; set; } = 200;

        /// <summary>
        /// Continuous curves (default): a trace runs to the mesh border, the
        /// region border or back onto itself even where it comes closer than
        /// the spacing to a neighbour; it only stops when it has practically
        /// merged with an existing curve (within MergeFactor * Spacing). Off,
        /// traces stop as soon as they come within TestFactor * Spacing of an
        /// accepted curve (classic evenly-spaced streamlines), which keeps the
        /// spacing more even but ends laths in the middle of the surface.
        /// Either way an end that stops at a neighbour is snapped onto it so
        /// it forms a clean T-junction instead of floating beside it.
        /// </summary>
        public bool Continuous { get; set; } = true;

        /// <summary>Non-continuous mode: traces stop when closer than TestFactor * Spacing to an accepted curve.</summary>
        public double TestFactor { get; set; } = 0.4;

        /// <summary>Continuous mode: traces stop when closer than MergeFactor * Spacing to an accepted curve.</summary>
        public double MergeFactor { get; set; } = 0.15;

        /// <summary>
        /// Geodesic families only. Neighbouring geodesics do not stay
        /// parallel: their separation J obeys the Jacobi equation
        /// J'' + K·J = 0, so on K &gt; 0 they converge and on K &lt; 0 they
        /// diverge. With JacobiSeeding a new geodesic does not start parallel
        /// to its neighbour but at the angle that keeps the strip between
        /// them closest to the target width along its whole length (least
        /// squares over the Jacobi field; Pottmann, Huang, Deng, Schiftner,
        /// Kilian, Guibas, Wallner 2010, "Geodesic patterns", §4). Default on.
        /// </summary>
        public bool JacobiSeeding { get; set; } = true;

        /// <summary>Largest start angle (degrees) Jacobi seeding may apply.</summary>
        public double MaxSeedAngle { get; set; } = 30.0;

        /// <summary>
        /// Geodesic families only: start the family from the mesh border
        /// instead of one interior seed — geodesics leave the longest
        /// boundary loop every Spacing at BorderAngle from the inward
        /// normal; sideways growth then fills and merges as usual. This is
        /// how geodesic timber gridshells are laid out in practice (Pirazzi
        /// &amp; Weinand 2006). Ignored on meshes without a border.
        /// </summary>
        public bool FromBorder { get; set; } = false;

        /// <summary>Angle (degrees) between the border geodesics and the inward normal of the border.</summary>
        public double BorderAngle { get; set; } = 0.0;

        /// <summary>
        /// Fill (default): evenly spaced curves grown sideways from the seed
        /// (Jobard &amp; Lefer 1997), new curves inserted wherever the spacing
        /// opens up and stopped where it closes — even spacing, T-junctions.
        /// WebBorder / WebCross: a web — every curve runs border to border and
        /// only ends early where it would touch a curve of its own family
        /// (within MergeFactor · Spacing; asymptotic curves of one family never
        /// cross, geodesics do where K &gt; 0 focuses them), seeds every Spacing along the border
        /// or along the other family's curve through the seed; the spacing
        /// elsewhere is what the surface dictates. See <see cref="TraceFieldWeb"/>.
        /// For geodesic families WebBorder seeds on the border edge nearest the
        /// seed (as FromBorder) and WebCross along the geodesic perpendicular
        /// to the first direction through the seed.
        /// </summary>
        public NetLayout Layout { get; set; } = NetLayout.Fill;

        /// <summary>
        /// Webs only: after the border / seed cross, lay further seed crosses
        /// through the farthest uncovered point until the whole region is
        /// within 0.75 Spacing of a curve (default on). Off, the web is exactly
        /// what the border or the single seed cross reaches.
        /// </summary>
        public bool WebFillGaps { get; set; } = true;

        /// <summary>
        /// FillFarthest only: Mebarki, Alliez &amp; Devillers' saturation ratio. A
        /// new curve is seeded wherever the empty disc around the farthest point
        /// has a diameter above Saturation · Spacing, so seeds start at least
        /// ½ Saturation · Spacing from every curve and, at the end, no point of
        /// the region is farther than that from a curve (default 1.6, the value
        /// of all their experiments; clamped to at least 1).
        /// </summary>
        public double Saturation { get; set; } = 1.6;

        /// <summary>
        /// Set after a FillFarthest run: the diameter of the widest gap left
        /// (twice the largest distance from a usable vertex to the nearest curve
        /// or, padded by half a Spacing, to the border), counting the
        /// neighbourhoods of seeds that could not grow a curve.
        /// </summary>
        public double LargestGap { get; internal set; }

        /// <summary>Set after a FillFarthest run: seeds whose curve was too short to keep (their neighbourhood is left empty).</summary>
        public int RejectedSeeds { get; internal set; }

        /// Guide (seed) curve as a polyline, in model space: when given (two
        /// points or more), the family is a web seeded from it instead of from
        /// the border or the seed cross, whatever Layout says. The polyline is
        /// pulled onto the mesh (every point to its closest surface point — a
        /// curve drawn off the surface, a diagonal, a projected curve all work)
        /// and nodes are placed every Spacing of arc length along the pulled
        /// curve: an open guide gets its nodes centred (equal margins at both
        /// ends), a closed one n = round(L / Spacing) nodes exactly L / n
        /// apart. One curve of the family is traced through every node, in
        /// full, so with the same guide on both families of a net every node
        /// carries a crossing — Schling's layout (Schling, Hitrec &amp; Barthel
        /// 2017: the net is drawn by alternately tracing each curve from the
        /// nodes of the other, the node-to-node distance along the curves being
        /// the one repeated parameter; Schling 2018, "Repetitive Structures",
        /// §4.3) and the origin-point strategies of the Studio X catalogue
        /// (points along a middle curve, a diagonal pulled to the surface, a
        /// projected curve). The distance between neighbouring curves is
        /// therefore Spacing · sin(angle between the family and the guide), not
        /// Spacing. A node whose curve already passes there (within
        /// MergeFactor · Spacing: a guide running along the family's own curve)
        /// adds nothing; nodes outside the usable region are skipped. Geodesic
        /// families leave the guide with the first direction carried along it by
        /// parallel transport, which is the condition for a family of geodesics
        /// emanating from a curve (Pottmann et al. 2010, "Geodesic patterns",
        /// §2: the initial tangents are geodesically parallel along the source
        /// curve); the angle to the guide is constant only when the guide is
        /// itself a geodesic. Gap filling (<see cref="WebFillGaps"/>) applies as
        /// for the other webs.
        /// </summary>
        public Vec3d[]? Guide { get; set; }

        /// <summary>Set after a run with a Guide: the nodes placed along the pulled guide (every Spacing of arc length).</summary>
        public List<Vec3d> GuideNodes { get; internal set; } = new List<Vec3d>();

        /// <summary>On-surface Laplacian fairing passes applied to each traced curve (0 disables).</summary>
        public int SmoothingPasses { get; set; } = 10;

        /// <summary>
        /// Field traces stop where the blended field magnitude drops below this
        /// fraction of unit length (0..1); only used by TraceField.
        /// </summary>
        public double MinFieldMagnitude { get; set; } = 0.3;

        /// <summary>
        /// Curves shorter than this are discarded (0 = automatic: 2 * Spacing).
        /// Prevents the stub curves that dense seeding otherwise leaves near
        /// existing curves and region borders.
        /// </summary>
        public double MinCurveLength { get; set; } = 0.0;

        /// <summary>
        /// Two-family fields (a secondary field given): when true (default),
        /// every curve follows its own family only; the secondary field still
        /// ranks seeds by how widely the families cross. This needs labels that
        /// are consistent over the surface, which the asymptotic families of
        /// <see cref="AsymptoticCurves.ComputeDirections(Curvature.PrincipalCurvature.Result, MeshData?, double)"/>
        /// are (labelled by the sign of their geodesic torsion). False restores
        /// the behaviour of Mite 1.3.0 and earlier: each sample continues in whichever
        /// family is best aligned with the travel direction — needed only for
        /// a field whose labels swap from vertex to vertex, and it lets a curve
        /// jump to the other family wherever the two are close or turn fast
        /// (next to a flat point, near a parabolic line).
        /// </summary>
        public bool LockFamily { get; set; } = true;

        /// <summary>
        /// Optional cancellation probe checked between curves; return true to
        /// stop tracing and keep the curves produced so far (e.g. wire this to
        /// the host's Esc-key check so long solves stay interruptible).
        /// </summary>
        public Func<bool>? ShouldCancel { get; set; }

        /// <summary>
        /// Optional progress sink (fraction 0..1, stage "tracing"). The
        /// fraction is the surface covered so far: every accepted curve of
        /// length L claims a strip of area L × <see cref="CoverageSpacingFactor"/> × S,
        /// and a family is complete when the strips add up to the (masked)
        /// mesh area — the saturation criterion of evenly spaced placement
        /// (Jobard &amp; Lefer 1997: seeds d_sep apart, traces stopped at
        /// d_test = ½ d_sep; Mebarki, Alliez &amp; Devillers 2005: the
        /// placement ends when no cavity wider than the separating distance
        /// is left) read as an area budget. It is clamped to 1 and reported
        /// once more as 1 when tracing ends.
        /// </summary>
        public ProgressHandler? Progress { get; set; }

        /// <summary>
        /// Set after a run: Σ curve length × <see cref="CoverageSpacingFactor"/> × spacing / masked
        /// area, unclamped — about 1 for a saturated family (0.87 … 1.03 on the
        /// asymptotic test shapes), below 1 where curves stay a full Spacing
        /// apart or the field leaves parts of the region without curves, above
        /// 1 where curves converge.
        /// </summary>
        public double CoverageEstimate { get; internal set; }

        /// <summary>Set after a run: true when the MaxCurves cap stopped growth with candidates left.</summary>
        public bool ReachedMaxCurves { get; internal set; }

        /// <summary>Set after a run: true when ShouldCancel interrupted growth.</summary>
        public bool Cancelled { get; internal set; }

        /// <summary>Set after a run: the spacing / step / step count actually used (after automatic defaults).</summary>
        public double ResolvedSpacing { get; internal set; }
        public double ResolvedStepSize { get; internal set; }
        public int ResolvedMaxSteps { get; internal set; }

        /// <summary>
        /// Filled by every run: how the curves ended (step limit, mesh border,
        /// region border, a vanished field, a neighbour, closed), how many were
        /// dropped as shorter than 2 × Spacing and how the longest of those
        /// ended, the step budget used — what <c>InputAdvice.Tracing</c> turns
        /// into a message when a family comes out empty or cut short.
        /// </summary>
        public TraceCensus Census { get; } = new TraceCensus();

        /// <summary>The ends of the last curve traced in this run (set by the trace closures, read by the loops that keep or drop it).</summary>
        internal TraceEnd LastStart { get; set; }
        internal TraceEnd LastEnd { get; set; }
    }

    private static double ArcLength(Vec3d[] line)
    {
        double len = 0;
        for (int i = 1; i < line.Length; i++) len += (line[i] - line[i - 1]).Length;
        return len;
    }

    /// <summary>
    /// Mean distance between neighbouring curves of a saturated family, as a
    /// fraction of Spacing: new curves are seeded one Spacing from an
    /// existing one and stopped at half a Spacing (Jobard &amp; Lefer 1997),
    /// and a continuous curve keeps running where its neighbour converges,
    /// so the curves of a finished family are between ½ and 1 Spacing apart.
    /// With this factor the estimate at the end of a trace is 0.87 … 1.03 on
    /// the asymptotic fills and webs of the saddle, catenoid, hyperboloid and
    /// Enneper surface and 0.90 … 0.97 on the sphere's geodesics; 0.72 … 0.75
    /// on a cylinder's helices (parallel, exactly a Spacing apart: the bar
    /// jumps from 72 to 100 at the end, an early finish) and 1.37 for
    /// geodesics seeded from a saddle's border (they converge: 100 is reached
    /// a quarter before the end). Without it the estimate ran to 1.2 … 1.35
    /// and the bar stalled at 100 % for the last fifth of every trace — the
    /// one thing a percent-done indicator must not do (Harrison et al. 2007;
    /// Nielsen).
    /// </summary>
    public const double CoverageSpacingFactor = 0.75;

    /// <summary>
    /// Area of the faces whose vertices are all inside the mask (faces cut by
    /// the mask count half): the region a family has to cover.
    /// </summary>
    public static double MaskedArea(MeshData mesh, bool[]? mask)
    {
        double area = 0;
        var V = mesh.Vertices;
        foreach (var f in mesh.Faces)
        {
            if (f.Length < 3) continue;
            double a = 0;
            for (int k = 1; k + 1 < f.Length; k++)
                a += 0.5 * Vec3d.Cross(V[f[k]] - V[f[0]], V[f[k + 1]] - V[f[0]]).Length;
            if (mask != null)
            {
                int inside = 0;
                foreach (int v in f) if (mask[v]) inside++;
                if (inside == 0) continue;
                if (inside < f.Length) a *= 0.5;
            }
            area += a;
        }
        return area;
    }

    /// <summary>
    /// Progress by coverage (see <see cref="Options.Progress"/>): the swept
    /// area of the accepted curves against the area to cover.
    /// </summary>
    private sealed class Coverage
    {
        private readonly Options _opts;
        private readonly ProgressScope _scope;
        private readonly double _perLength;
        private double _length;

        public Coverage(Options opts, MeshData mesh, bool[]? mask, double spacing)
        {
            _opts = opts;
            _scope = new ProgressScope(opts.Progress, "tracing");
            opts.CoverageEstimate = 0;
            double area = MaskedArea(mesh, mask);
            _perLength = area > 1e-300 ? CoverageSpacingFactor * spacing / area : 0;
        }

        public void Add(Vec3d[] line)
        {
            _length += ArcLength(line);
            _opts.CoverageEstimate = _perLength * _length;
            _scope.Report(_opts.CoverageEstimate);
        }

        /// <summary>Reports 1 unless the run was cancelled (a cancelled run is not finished).</summary>
        public void Done() { if (!_opts.Cancelled) _scope.Done(); }
    }

    /// <summary>
    /// Fills the surface with evenly-spaced curves following a per-vertex
    /// direction field (principal or asymptotic directions). Pass firstSeed -1
    /// to start from the masked vertex nearest the mesh centroid. A secondary
    /// field (the other asymptotic family) ranks seeds by how widely the two
    /// families cross; with <see cref="Options.LockFamily"/> off it is also a
    /// candidate for every sample.
    /// </summary>
    public static List<Vec3d[]> TraceField(
        MeshData mesh, Vec3d[] dirs, bool[]? mask, int firstSeed, Options? options = null,
        Vec3d[]? secondaryDirs = null)
    {
        options ??= new Options();
        if (HasGuide(options))
            return TraceFieldWeb(mesh, dirs, mask, firstSeed, options, secondaryDirs, WebSeeding.Guide);
        if (options.Layout == NetLayout.FillFarthest)
            return TraceFieldFarthest(mesh, dirs, mask, firstSeed, options, secondaryDirs);
        if (options.Layout != NetLayout.Fill)
            return TraceFieldWeb(mesh, dirs, mask, firstSeed, options, secondaryDirs,
                options.Layout == NetLayout.WebCross ? WebSeeding.Cross : WebSeeding.Border);
        options.ReachedMaxCurves = false;
        options.Cancelled = false;
        var proj = new MeshProjection(mesh);
        var results = new List<Vec3d[]>();

        int seed = firstSeed >= 0 && firstSeed < proj.Mesh.VertexCount
            ? firstSeed
            : DefaultSeed(proj.Mesh, mask, dirs, secondaryDirs);
        Resolve(options, proj, out double spacing, out double step, out int maxSteps);
        if (seed < 0 || (mask != null && !mask[seed])) { options.Census.OutsideRegion++; return results; }

        var registry = new PointRegistry(spacing);
        double dtest = StopDistance(options, spacing);
        Func<Vec3d, bool> stop = p => registry.HasPointWithin(p, dtest);
        var coverage = new Coverage(options, mesh, mask, spacing);

        Vec3d[] TraceFrom(Vec3d pos, int hint, Vec3d? initialDir)
        {
            var line = FieldTracer.TraceBoth(proj, pos, hint, dirs, options.LockFamily ? null : secondaryDirs, mask,
                step, maxSteps, stop, out bool startNear, out bool endNear, out TraceEnd s0, out TraceEnd s1,
                options.MinFieldMagnitude, initialDir);
            options.LastStart = s0; options.LastEnd = s1;
            line = SnapEnds(proj, registry, line, startNear, endNear, spacing);
            return line.Length > 1 ? CurveFairing.SmoothOnSurface(proj, line, options.SmoothingPasses) : line;
        }

        bool CandidateBlocked(MeshProjection.Hit chit) =>
            mask != null && !mask[chit.NearestVertex];

        // Uncovered vertex to seed a new region from: no accepted curve within
        // one spacing, well inside the region (all neighbours masked in),
        // best conditioned (families crossing widely) first
        var nbrs = proj.Mesh.BuildVertexNeighbors();
        int Refill()
        {
            int best = -1;
            double bestQ = -1;
            var V = proj.Mesh.Vertices;
            for (int i = 0; i < V.Length; i++)
            {
                if (mask != null && !mask[i]) continue;
                if (dirs[i].LengthSquared < 1e-20) continue;
                bool interior = true;
                if (mask != null) foreach (int n in nbrs[i]) if (!mask[n]) { interior = false; break; }
                if (!interior) continue;
                if (registry.HasPointWithin(V[i], spacing)) continue;
                double q = 1;
                if (secondaryDirs != null && secondaryDirs[i].LengthSquared > 1e-20)
                    q = Vec3d.Cross(dirs[i], secondaryDirs[i]).Length / Math.Sqrt(dirs[i].LengthSquared * secondaryDirs[i].LengthSquared);
                if (q > bestQ) { bestQ = q; best = i; }
            }
            return best;
        }

        Grow(proj, results, registry, options, spacing,
            TraceFrom, CandidateBlocked, null,
            proj.Mesh.Vertices[seed], seed, default, Refill, coverage: coverage);

        coverage.Done();
        return results;
    }

    /// <summary>Where a web (<see cref="TraceFieldWeb"/>) takes its seeds from.</summary>
    public enum WebSeeding
    {
        /// <summary>Every Spacing along the mesh border (all loops): complete coverage of a bordered patch.</summary>
        Border,
        /// <summary>Every Spacing along the other family's curve through the seed point (a seed cross).</summary>
        Cross,
        /// <summary>Every Spacing of arc length along <see cref="Options.Guide"/> pulled onto the mesh (a node at each, shared by both families).</summary>
        Guide,
    }

    /// <summary>
    /// A web instead of an evenly spaced fill: every curve runs border to
    /// border (or closes) and no curve ever stops on a neighbour, so there
    /// are no T-junctions and every lath is continuous. Seeds sit exactly
    /// Spacing apart — measured perpendicular to the curves — along the seed
    /// line (the border, or the other family's curve through the seed);
    /// away from it the spacing is whatever the surface dictates, e.g. on a
    /// catenoid adjacent asymptotic curves separate as cosh v. This is the
    /// layout of built asymptotic gridshells (Schling, Hitrec, Barthel 2017;
    /// Schling 2018, "Repetitive Structures", §4.3: curves started from a
    /// guide curve and run to the edge) and of geodesic timber shells seeded
    /// from the border (Pirazzi &amp; Weinand 2006). A seed whose curve would
    /// fall within half a Spacing of an existing curve is skipped, which is
    /// how a curve traced from one end of the border is not traced again
    /// from its other end.
    /// </summary>
    public static List<Vec3d[]> TraceFieldWeb(
        MeshData mesh, Vec3d[] dirs, bool[]? mask, int seed, Options? options = null,
        Vec3d[]? secondaryDirs = null, WebSeeding seeding = WebSeeding.Border)
    {
        options ??= new Options();
        options.ReachedMaxCurves = false;
        options.Cancelled = false;
        var proj = new MeshProjection(mesh);
        var results = new List<Vec3d[]>();
        Resolve(options, proj, out double spacing, out double step, out int maxSteps);
        var registry = new PointRegistry(spacing);
        double minLen = options.MinCurveLength > 0 ? options.MinCurveLength : 2.0 * spacing;
        var coverage = new Coverage(options, mesh, mask, spacing);

        // seed lines
        var seedLines = new List<Vec3d[]>();
        if (seeding == WebSeeding.Border)
        {
            foreach (var loop in BoundaryLoops(mesh))
            {
                if (loop.Count < 2) continue;
                var pts = new Vec3d[loop.Count + 1];
                for (int i = 0; i < loop.Count; i++) pts[i] = mesh.Vertices[loop[i]];
                pts[loop.Count] = pts[0];
                seedLines.Add(pts);
            }
        }
        int seedCross = -1;
        if (seeding == WebSeeding.Guide)
        {
            if (!HasGuide(options)) seeding = WebSeeding.Cross;
        }
        if (seeding != WebSeeding.Guide && (seeding == WebSeeding.Cross || seedLines.Count == 0))
        {
            // the other family's curve through the seed (closed meshes have no
            // border, so they always seed from a cross)
            int s0 = seed >= 0 && seed < mesh.VertexCount ? seed : DefaultSeed(mesh, mask, dirs, secondaryDirs);
            if (s0 >= 0 && (mask == null || mask[s0])) seedCross = s0;
        }

        var other = secondaryDirs ?? dirs;
        bool full = false;

        // one full curve through a seed point, unless a curve already passes
        // there (e.g. the same curve traced from the other end of the border);
        // guide nodes only reject a curve through the node itself, since their
        // curves are Spacing · sin(angle to the guide) apart by design
        bool TryAdd(MeshProjection.Hit hit, double clear = 0.7)
        {
            int v = hit.NearestVertex;
            if (mask != null && !mask[v]) return false;
            if (dirs[v].LengthSquared < 1e-20) return false;
            if (registry.HasPointWithin(hit.Point, clear * spacing)) return false;
            var curve = FieldTracer.TraceBoth(proj, hit.Point, v, dirs, options.LockFamily ? null : secondaryDirs, mask,
                step, maxSteps, null, out _, out _, out TraceEnd s0, out TraceEnd s1, options.MinFieldMagnitude);
            int before = curve.Length;
            curve = CutAtContact(proj, registry, curve, hit.Point, options.MergeFactor * spacing, spacing);
            if (curve.Length < before) { s0 = s1 = TraceEnd.Neighbour; }
            bool keep = curve.Length >= 3 && ArcLength(curve) >= minLen;
            options.Census.Record(curve, keep, s0, s1);
            if (!keep) return false;
            curve = CurveFairing.SmoothOnSurface(proj, curve, options.SmoothingPasses);
            results.Add(curve);
            registry.AddLine(curve, 0.02 * spacing);
            coverage.Add(curve);
            return true;
        }

        // walks a seed line and places a seed whenever the arc length since
        // the last one reaches Spacing / sin(angle between the field and the
        // seed line), so neighbouring curves start exactly Spacing apart
        int SeedAlong(Vec3d[] line, double firstDue)
        {
            int added = 0;
            double due = firstDue, acc = 0;
            for (int i = 0; i + 1 < line.Length; i++)
            {
                Vec3d a = line[i], b = line[i + 1];
                double l = (b - a).Length;
                if (l < 1e-15) continue;
                Vec3d tb = (b - a) / l;
                while (acc + l >= due)
                {
                    if (results.Count >= options.MaxCurves) { options.ReachedMaxCurves = true; full = true; return added; }
                    if (options.ShouldCancel?.Invoke() == true) { options.Cancelled = true; full = true; return added; }
                    double t = (due - acc) / l;
                    Vec3d p = a + t * (b - a);
                    var hit = proj.ClosestPoint(p, proj.NearestVertexGlobal(p));
                    Vec3d d = dirs[hit.NearestVertex];
                    double sinA = d.LengthSquared > 1e-20 ? Vec3d.Cross(d.Normalized(), tb).Length : 1.0;
                    due += spacing / Math.Max(0.2, sinA);
                    if (TryAdd(hit)) added++;
                }
                acc += l;
            }
            return added;
        }

        // a seed cross through a vertex: the other family's curve through it,
        // seeded from the vertex outward in both directions
        int SeedCross(int v, Vec3d? at = null)
        {
            Vec3d p0 = at ?? mesh.Vertices[v];
            if (mask != null && !mask[v]) return 0;
            var cross = FieldTracer.TraceBoth(proj, p0, v, other, secondaryDirs == null || options.LockFamily ? null : dirs, mask,
                step, maxSteps, null, options.MinFieldMagnitude);
            if (cross.Length < 2) return 0;
            int ic = 0; double bd = double.MaxValue;
            for (int i = 0; i < cross.Length; i++) { double dd = (cross[i] - p0).LengthSquared; if (dd < bd) { bd = dd; ic = i; } }
            var fwd = new Vec3d[cross.Length - ic];
            Array.Copy(cross, ic, fwd, 0, fwd.Length);
            var bwd = new Vec3d[ic + 1];
            for (int i = 0; i <= ic; i++) bwd[i] = cross[ic - i];
            int n = SeedAlong(fwd, 0.0);
            if (bwd.Length > 1 && !full)
            {
                Vec3d tb = bwd[1] - bwd[0];
                double sinA = tb.LengthSquared > 1e-24 && dirs[v].LengthSquared > 1e-20 ? Vec3d.Cross(dirs[v].Normalized(), tb.Normalized()).Length : 1.0;
                n += SeedAlong(bwd, spacing / Math.Max(0.2, sinA));
            }
            return n;
        }

        foreach (var line in seedLines)
        {
            if (full) break;
            SeedAlong(line, 0.5 * spacing);
        }
        if (seeding == WebSeeding.Cross && seedCross >= 0 && !full) SeedCross(seedCross);
        if (seeding == WebSeeding.Guide)
        {
            // nodes every Spacing of arc length along the pulled guide, one
            // curve of this family through each (both families share the nodes)
            var nodes = GuideSeeds(proj, options.Guide!, spacing, default, -1, Vec3d.Zero);
            options.GuideNodes = nodes.Select(n => n.pos).ToList();
            foreach (var (pos, hint, _) in nodes)
            {
                if (results.Count >= options.MaxCurves) { options.ReachedMaxCurves = true; full = true; break; }
                if (options.ShouldCancel?.Invoke() == true) { options.Cancelled = true; full = true; break; }
                TryAdd(proj.ClosestPoint(pos, hint), Math.Max(0.0, options.MergeFactor));
            }
        }

        // Gap filling: wherever the region is still farther than 0.75 Spacing
        // from every curve (behind a K = 0 line the border cannot see across,
        // a band a single cross does not reach, a separate anticlastic
        // island), a further seed cross is laid through the farthest point
        // of the gap. Curves still run border to border and never stop on a
        // neighbour, so the result stays a web.
        if (options.WebFillGaps && !full)
        {
            var nbrs = mesh.BuildVertexNeighbors();
            FillWebGaps(proj, nbrs, results, spacing, 4 * Math.Max(1, options.MaxCurves),
                v =>
                {
                    if ((mask != null && !mask[v]) || dirs[v].LengthSquared < 1e-20) return -1;
                    if (mask != null) foreach (int w in nbrs[v]) if (!mask[w]) return -1;
                    return secondaryDirs != null && secondaryDirs[v].LengthSquared > 1e-20
                        ? Vec3d.Cross(dirs[v], secondaryDirs[v]).Length / Math.Sqrt(dirs[v].LengthSquared * secondaryDirs[v].LengthSquared) : 1.0;
                },
                (h, _, _) => full ? -1 : SeedCross(h.NearestVertex, h.Point));
        }
        options.ResolvedSpacing = spacing;
        coverage.Done();
        return results;
    }

    /// <summary>
    /// Fills the surface with evenly-spaced geodesics of one family. Each new
    /// geodesic starts one spacing beside an existing one, heading in the
    /// transported direction of its neighbor.
    /// </summary>
    public static List<Vec3d[]> TraceGeodesics(
        MeshData mesh, int firstSeed, Vec3d firstDir, Options? options = null)
    {
        options ??= new Options();
        options.ReachedMaxCurves = false;
        options.Cancelled = false;
        var proj = new MeshProjection(mesh);
        var results = new List<Vec3d[]>();

        Resolve(options, proj, out double spacing, out double step, out int maxSteps);
        if (firstSeed < 0 || firstSeed >= proj.Mesh.VertexCount) return results;
        if (firstDir.LengthSquared < 1e-20) return results;

        double normalAngle = GeodesicCurves.NormalAngle(proj, firstSeed, firstDir);
        if (normalAngle < GeodesicCurves.NormalAngleTolerance) options.Census.RecordArbitraryStart(normalAngle);
        firstDir = GeodesicCurves.SeedTangent(proj, firstSeed, firstDir);
        if (firstDir.LengthSquared < 1e-20) return results;
        var registry = new PointRegistry(spacing);
        double dtest = StopDistance(options, spacing);
        Func<Vec3d, bool> stop = p => registry.HasPointWithin(p, dtest);
        var coverage = new Coverage(options, mesh, null, spacing);

        // Geodesic laths are straight boards (Pirazzi & Weinand 2006; Pottmann
        // et al. 2010): a lath is traced in full and cut where it runs into a
        // neighbour of its own family — straight, never bent sideways onto it
        // (see EndGeodesicAtNeighbours). The Jobard–Lefer stop is applied to the
        // finished trace, so the cut sits where the trace used to stop.
        Vec3d[] TraceFrom(Vec3d pos, int hint, Vec3d dir)
        {
            var line = GeodesicCurves.TraceBothFrom(proj, pos, hint, dir, step, maxSteps, null, out _, out _, out TraceEnd s0, out TraceEnd s1);
            int before = line.Length;
            line = EndGeodesicAtNeighbours(proj, registry, line, pos, dtest, spacing, false);
            if (line.Length < before) { s0 = s1 = TraceEnd.Neighbour; }
            options.LastStart = s0; options.LastEnd = s1;
            return line.Length > 1 ? CurveFairing.SmoothOnSurface(proj, line, options.SmoothingPasses) : line;
        }

        // Start angle per candidate from the Jacobi field along the parent
        double[]? K = options.JacobiSeeding ? Curvature.GaussianCurvature.Compute(proj.Mesh) : null;
        double maxAngle = Math.Max(0.0, options.MaxSeedAngle) * Math.PI / 180.0;
        Func<Vec3d[], int, Vec3d, Vec3d, Vec3d, double>? seedAngle = K == null ? null :
            (parent, index, point, tangent, side) => JacobiStartAngle(proj, K, parent, index, spacing, maxAngle);

        // FillFarthest is a fill for direction fields only: a geodesic family has
        // no direction of its own in the middle of a void (a geodesic carried
        // there parallel to its nearest neighbour crossed the others and left
        // 60 of 112 free ends on the saddle), so geodesics keep the neighbour
        // fill, where every new geodesic starts beside its parent (Jacobi angle)
        bool guided = HasGuide(options);
        bool web = options.Layout == NetLayout.WebBorder || options.Layout == NetLayout.WebCross || guided;
        var border = !guided && (options.FromBorder || options.Layout == NetLayout.WebBorder)
            ? BorderSeeds(proj, spacing, options.BorderAngle * Math.PI / 180.0, proj.Mesh.Vertices[firstSeed]) : null;
        if (guided)
        {
            // nodes every Spacing along the pulled guide; the first direction is
            // carried along the guide by parallel transport from the node nearest
            // the seed (Pottmann et al. 2010 §2: geodesics emanating from a curve
            // have geodesically parallel initial tangents)
            var nodes = GuideSeeds(proj, options.Guide!, spacing, proj.Mesh.Vertices[firstSeed], firstSeed, firstDir.Normalized());
            options.GuideNodes = nodes.Select(n => n.pos).ToList();
            border = nodes;
        }
        else if (web && options.Layout == NetLayout.WebCross)
        {
            // seeds every Spacing along the geodesic through the seed perpendicular to the first direction
            Vec3d across = Vec3d.Cross(proj.ClosestPoint(proj.Mesh.Vertices[firstSeed], firstSeed).SmoothNormal, firstDir);
            var perp = GeodesicCurves.TraceBothFrom(proj, proj.Mesh.Vertices[firstSeed], firstSeed, across.Normalized(), step, maxSteps, null, out _, out _);
            var crossSeeds = new List<(Vec3d, int, Vec3d)>();
            double acc = 0, due = 0; int h = firstSeed; Vec3d d = firstDir.Normalized();
            // transport the direction along the perpendicular so each seed starts parallel to the first geodesic
            int i0 = 0; double best = double.MaxValue;
            for (int i = 0; i < perp.Length; i++) { double dd = (perp[i] - proj.Mesh.Vertices[firstSeed]).LengthSquared; if (dd < best) { best = dd; i0 = i; } }
            foreach (int sign in new[] { 1, -1 })
            {
                acc = 0; due = sign == 1 ? 0 : spacing; d = firstDir.Normalized(); h = firstSeed;
                for (int i = i0; i + sign >= 0 && i + sign < perp.Length; i += sign)
                {
                    Vec3d a = perp[i], b = perp[i + sign];
                    var ha = proj.ClosestPoint(a, h); var hb = proj.ClosestPoint(b, ha.NearestVertex); h = hb.NearestVertex;
                    d = GeodesicCurves.Transport(d, ha.SmoothNormal, hb.SmoothNormal);
                    double l = (b - a).Length;
                    while (acc + l >= due)
                    {
                        double t = (due - acc) / Math.Max(l, 1e-300);
                        crossSeeds.Add((a + t * (b - a), h, d));
                        due += spacing;
                    }
                    acc += l;
                }
            }
            border = crossSeeds;
        }
        if (web && border != null && border.Count > 0)
        {
            double minLen = options.MinCurveLength > 0 ? options.MinCurveLength : 2.0 * spacing;
            foreach (var (pos, hint, dir) in border)
            {
                if (results.Count >= options.MaxCurves) { options.ReachedMaxCurves = true; break; }
                if (options.ShouldCancel?.Invoke() == true) { options.Cancelled = true; break; }
                if (registry.HasPointWithin(pos, (guided ? Math.Max(0.0, options.MergeFactor) : 0.7) * spacing)) continue;
                TraceEnd s0 = TraceEnd.MeshBorder, s1; // a border seed starts on the border
                var line = options.Layout == NetLayout.WebCross || guided
                    ? GeodesicCurves.TraceBothFrom(proj, pos, hint, dir, step, maxSteps, null, out _, out _, out s0, out s1)
                    : GeodesicCurves.TraceOneFrom(proj, pos, hint, dir, step, maxSteps, null, out _, out _, out s1).ToArray();
                int before = line.Length;
                line = EndGeodesicAtNeighbours(proj, registry, line, pos, options.MergeFactor * spacing, spacing, true);
                if (line.Length < before) { s0 = s1 = TraceEnd.Neighbour; }
                bool keep = line.Length >= 3 && ArcLength(line) >= minLen;
                options.Census.Record(line, keep, s0, s1);
                if (!keep) continue;
                line = CurveFairing.SmoothOnSurface(proj, line, options.SmoothingPasses);
                results.Add(line);
                registry.AddLine(line, 0.02 * spacing);
                coverage.Add(line);
            }
            // Gap filling: a geodesic through the farthest uncovered point,
            // parallel to the nearest curve there (its tangent carried into the
            // local tangent plane). A geodesic family seeded from two opposite
            // borders at the same angle would be two different families, which
            // is why the border web uses one border edge and fills from there.
            if (options.WebFillGaps && results.Count < options.MaxCurves)
            {
                var nbrs = proj.Mesh.BuildVertexNeighbors();
                var onBorder = proj.Mesh.BuildBoundaryVertexFlags();
                FillWebGaps(proj, nbrs, results, spacing, 4 * Math.Max(1, options.MaxCurves),
                    v => onBorder[v] ? -1 : 1.0,
                    (hit, t, n0) =>
                    {
                        if (results.Count >= options.MaxCurves) { options.ReachedMaxCurves = true; return -1; }
                        if (options.ShouldCancel?.Invoke() == true) { options.Cancelled = true; return -1; }
                        int v = hit.NearestVertex;
                        if (registry.HasPointWithin(hit.Point, 0.7 * spacing)) return 0;
                        Vec3d n = hit.SmoothNormal;
                        // carry the tangent by the minimal rotation between the two
                        // normals (exact on a cylinder, where it is the rotation about the axis)
                        Vec3d d = n0.LengthSquared > 1e-20 ? GeodesicCurves.Transport(t, n0.Normalized(), n) : t - Vec3d.Dot(t, n) * n;
                        if (d.LengthSquared < 1e-20) return 0;
                        var line = GeodesicCurves.TraceBothFrom(proj, hit.Point, v, d.Normalized(), step, maxSteps, null, out _, out _, out TraceEnd s0, out TraceEnd s1);
                        int before = line.Length;
                        line = EndGeodesicAtNeighbours(proj, registry, line, hit.Point, options.MergeFactor * spacing, spacing, true);
                        if (line.Length < before) { s0 = s1 = TraceEnd.Neighbour; }
                        bool keep = line.Length >= 3 && ArcLength(line) >= minLen;
                        options.Census.Record(line, keep, s0, s1);
                        if (!keep) return 0;
                        line = CurveFairing.SmoothOnSurface(proj, line, options.SmoothingPasses);
                        results.Add(line);
                        registry.AddLine(line, 0.02 * spacing);
                        coverage.Add(line);
                        return 1;
                    });
            }
            coverage.Done();
            return results;
        }
        if (border != null && border.Count > 0)
        {
            double thinGap = Math.Max(0.5 * dtest, 0.02 * spacing);
            var queueSeeds = new List<Vec3d[]>();
            foreach (var (pos, hint, dir) in border)
            {
                if (results.Count >= options.MaxCurves) break;
                var half = GeodesicCurves.TraceOneFrom(proj, pos, hint, dir, step, maxSteps, null, out _, out _, out TraceEnd s1);
                var line = EndGeodesicAtNeighbours(proj, registry, half.ToArray(), pos, dtest, spacing, false);
                TraceEnd s0 = TraceEnd.MeshBorder;
                if (line.Length < half.Count) { s0 = s1 = TraceEnd.Neighbour; }
                bool keep = line.Length >= 3 && ArcLength(line) >= 2.0 * spacing;
                options.Census.Record(line, keep, s0, s1);
                if (!keep) continue;
                line = CurveFairing.SmoothOnSurface(proj, line, options.SmoothingPasses);
                results.Add(line);
                registry.AddLine(line, thinGap);
                queueSeeds.Add(line);
                coverage.Add(line);
            }
            if (results.Count > 0)
            {
                Grow(proj, results, registry, options, spacing, null, null, TraceFrom,
                    default, -1, default, null, seedAngle, queueSeeds, coverage);
                coverage.Done();
                return results;
            }
        }

        Grow(proj, results, registry, options, spacing,
            null, null, TraceFrom,
            proj.Mesh.Vertices[firstSeed], firstSeed, firstDir.Normalized(), null, seedAngle, coverage: coverage);

        coverage.Done();
        return results;
    }

    /// <summary>
    /// Start angle for a geodesic seeded one spacing beside <paramref name="parent"/>
    /// at polyline index <paramref name="index"/>: the least-squares optimum of
    /// the Jacobi field J'' + K J = 0, J(0) = w, J'(0) = φ, measured against
    /// the target width w along the parent in both directions (the backward
    /// half sees J'(0) = −φ). Positive angles turn the new geodesic away from
    /// the parent along the parent's forward direction.
    /// </summary>
    internal static double JacobiStartAngle(MeshProjection proj, double[] K, Vec3d[] parent, int index, double w, double maxAngle)
    {
        double num = 0, den = 0;
        int hint = proj.NearestVertexGlobal(parent[Math.Max(0, Math.Min(parent.Length - 1, index))]);
        void Integrate(int dirSign)
        {
            // fundamental solutions A (1,0) and B (0,1) integrated with the
            // velocity Verlet scheme along the parent polyline
            double a = 1, ad = 0, b = 0, bd = 1;
            int i = index;
            int h = hint;
            while (true)
            {
                int j = i + dirSign;
                if (j < 0 || j >= parent.Length) break;
                double ds = (parent[j] - parent[i]).Length;
                if (ds < 1e-15) { i = j; continue; }
                var hit = proj.ClosestPoint(parent[i], h);
                h = hit.NearestVertex;
                double k = K[h];
                // step
                double aAcc = -k * a, bAcc = -k * b;
                double aNew = a + ad * ds + 0.5 * aAcc * ds * ds;
                double bNew = b + bd * ds + 0.5 * bAcc * ds * ds;
                double aAccNew = -k * aNew, bAccNew = -k * bNew;
                ad += 0.5 * (aAcc + aAccNew) * ds;
                bd += 0.5 * (bAcc + bAccNew) * ds;
                a = aNew; b = bNew;
                // residual of J = w a + s φ b against w, with s the direction sign of φ
                double sgn = dirSign;
                num += ds * (w - w * a) * (sgn * b);
                den += ds * b * b;
                i = j;
            }
        }
        Integrate(+1);
        Integrate(-1);
        if (den < 1e-18) return 0.0;
        double phi = num / den; // J'(0) ≈ tan φ for small angles
        phi = Math.Atan(phi);
        return Math.Max(-maxAngle, Math.Min(maxAngle, phi));
    }

    /// <summary>
    /// Seeds along one border edge, every spacing, heading into the mesh at
    /// the given angle from the inward normal. The boundary loop is split at
    /// its corners (turning angle above 40°) and the edge nearest
    /// <paramref name="near"/> is used — seeding all around a loop sends
    /// geodesics from opposite sides into each other. A loop without corners
    /// (a dome rim) contributes the third of its length centred nearest the
    /// seed. Empty on closed meshes.
    /// </summary>
    internal static List<(Vec3d pos, int hint, Vec3d dir)> BorderSeeds(MeshProjection proj, double spacing, double angle, Vec3d near)
    {
        var mesh = proj.Mesh;
        var loops = BoundaryLoops(mesh);
        var seeds = new List<(Vec3d, int, Vec3d)>();
        if (loops.Count == 0) return seeds;

        // pick the loop containing the boundary vertex nearest 'near'
        List<int> loop = loops[0];
        double bestD = double.MaxValue;
        foreach (var l in loops)
            foreach (int v in l)
            {
                double d = (mesh.Vertices[v] - near).LengthSquared;
                if (d < bestD) { bestD = d; loop = l; }
            }
        int n = loop.Count;

        // split at corners
        var corners = new List<int>();
        for (int i = 0; i < n; i++)
        {
            Vec3d a = mesh.Vertices[loop[(i - 1 + n) % n]], b = mesh.Vertices[loop[i]], c = mesh.Vertices[loop[(i + 1) % n]];
            Vec3d e0 = (b - a), e1 = (c - b);
            if (e0.LengthSquared < 1e-30 || e1.LengthSquared < 1e-30) continue;
            double ang = Math.Acos(Math.Max(-1, Math.Min(1, Vec3d.Dot(e0, e1) / (e0.Length * e1.Length))));
            if (ang > 40.0 * Math.PI / 180.0) corners.Add(i);
        }

        // the edge (vertex index range along the loop) to seed on
        var edge = new List<int>();
        if (corners.Count >= 2)
        {
            int bestEdge = 0; bestD = double.MaxValue;
            for (int k = 0; k < corners.Count; k++)
            {
                int i0 = corners[k], i1 = corners[(k + 1) % corners.Count];
                var idx = new List<int>();
                for (int i = i0; ; i = (i + 1) % n) { idx.Add(loop[i]); if (i == i1) break; }
                double d = idx.Min(v => (mesh.Vertices[v] - near).LengthSquared);
                if (d < bestD) { bestD = d; bestEdge = k; edge = idx; }
            }
        }
        else
        {
            int i0 = 0; bestD = double.MaxValue;
            for (int i = 0; i < n; i++) { double d = (mesh.Vertices[loop[i]] - near).LengthSquared; if (d < bestD) { bestD = d; i0 = i; } }
            double total = LoopLength(mesh, loop), want = total / 3.0, acc = 0;
            var idx = new List<int>();
            for (int i = i0; acc < want / 2 && idx.Count < n; i = (i - 1 + n) % n) { idx.Insert(0, loop[i]); acc += (mesh.Vertices[loop[i]] - mesh.Vertices[loop[(i + 1) % n]]).Length; }
            acc = 0;
            for (int i = (i0 + 1) % n; acc < want / 2 && idx.Count < n; i = (i + 1) % n) { idx.Add(loop[i]); acc += (mesh.Vertices[loop[i]] - mesh.Vertices[loop[(i - 1 + n) % n]]).Length; }
            edge = idx;
        }
        if (edge.Count < 2) return seeds;
        SeedAlong(proj, edge, spacing, angle, seeds);
        return seeds;
    }

    /// <summary>Seeds every spacing along a run of boundary vertices, heading inward at the given angle from the inward normal.</summary>
    private static void SeedAlong(MeshProjection proj, List<int> edge, double spacing, double angle, List<(Vec3d, int, Vec3d)> seeds)
    {
        var mesh = proj.Mesh;
        int count0 = seeds.Count;
        double len = 0;
        for (int i = 0; i + 1 < edge.Count; i++) len += (mesh.Vertices[edge[i + 1]] - mesh.Vertices[edge[i]]).Length;
        int count = Math.Max(1, (int)Math.Floor(len / spacing));
        double stepArc = len / count;
        double target = 0.5 * stepArc, accum = 0;
        for (int i = 0; i + 1 < edge.Count; i++)
        {
            Vec3d a = mesh.Vertices[edge[i]], b = mesh.Vertices[edge[i + 1]];
            double l = (b - a).Length;
            if (l < 1e-15) continue;
            while (accum + l >= target && seeds.Count - count0 < count)
            {
                double t = (target - accum) / l;
                Vec3d p = a + t * (b - a);
                Vec3d tb = (b - a) / l;
                var hit = proj.ClosestPoint(p, edge[i]);
                Vec3d nrm = hit.SmoothNormal;
                Vec3d inward = Vec3d.Cross(nrm, tb);
                if (inward.LengthSquared < 1e-20) { target += stepArc; continue; }
                inward = inward.Normalized();
                double probe = 0.5 * proj.AverageEdgeLength;
                var h1 = proj.ClosestPoint(p + probe * inward, hit.NearestVertex);
                var h2 = proj.ClosestPoint(p - probe * inward, hit.NearestVertex);
                if ((h2.Point - (p - probe * inward)).Length < (h1.Point - (p + probe * inward)).Length) inward = -inward;
                Vec3d dir = Math.Cos(angle) * inward + Math.Sin(angle) * Vec3d.Cross(nrm, inward).Normalized();
                seeds.Add((hit.Point, hit.NearestVertex, dir.Normalized()));
                target += stepArc;
            }
            accum += l;
        }
    }

    private static bool HasGuide(Options options) => options.Guide != null && options.Guide.Length >= 2;

    /// <summary>
    /// Nodes along a guide curve (<see cref="Options.Guide"/>): the polyline is
    /// resampled to half a mesh edge, every sample pulled to its closest point
    /// on the mesh, and nodes are placed every <paramref name="spacing"/> of
    /// arc length along the pulled curve — centred with equal margins on an
    /// open guide, n = round(L / spacing) exactly L / n apart on a closed one
    /// (first and last input point coincident). When <paramref name="dir"/> is
    /// given it is carried along the pulled guide by parallel transport
    /// (minimal rotation between the smooth normals) from the node nearest
    /// <paramref name="near"/>, and each node returns the transported vector;
    /// otherwise the returned direction is zero. The hint is the nearest mesh
    /// vertex of the node.
    /// </summary>
    public static List<(Vec3d pos, int hint, Vec3d dir)> GuideSeeds(MeshProjection proj, Vec3d[] guide, double spacing,
        Vec3d near, int nearHint, Vec3d dir)
    {
        var seeds = new List<(Vec3d, int, Vec3d)>();
        if (guide == null || guide.Length < 2 || spacing <= 0) return seeds;
        double gl = 0;
        for (int i = 1; i < guide.Length; i++) gl += (guide[i] - guide[i - 1]).Length;
        if (gl < 1e-15) return seeds;
        bool closed = (guide[guide.Length - 1] - guide[0]).Length < 1e-9 * gl;

        // dense samples pulled onto the mesh. From a point well off the
        // surface the closest point on the facets is the foot of the facet
        // normal, which lies d · tan(dihedral/2) off the ridge the smooth
        // surface would give, on whichever side round-off picks: a circle
        // 0.5 outside a catenoid's waist pulled to z = ±0.0104 in a zigzag
        // that made the pulled curve 43 % longer. So after the first hit the
        // point is slid along the surface by the component of (p − q) in the
        // smooth tangent plane until p − q is parallel to the smooth normal:
        // the foot on the smooth surface (±1e-6 there, converging by about a
        // half per step)
        double ds = Math.Max(0.5 * proj.AverageEdgeLength, 1e-9 * gl);
        double edge = proj.AverageEdgeLength;
        var P = new List<Vec3d>(); var N = new List<Vec3d>(); var H = new List<int>();
        int hint = -1;
        void Pull(Vec3d p)
        {
            var hit = hint < 0 ? proj.ClosestPointGlobal(p) : proj.ClosestPoint(p, hint);
            for (int k = 0; k < 24; k++)
            {
                Vec3d off = p - hit.Point, n = hit.SmoothNormal;
                if (n.LengthSquared < 1e-20) break;
                Vec3d slide = off - Vec3d.Dot(off, n) * n;
                if (slide.Length < 1e-9 * edge) break;
                var next = proj.ClosestPoint(hit.Point + slide, hit.NearestVertex);
                if ((next.Point - hit.Point).Length < 1e-12 * edge) break;
                hit = next;
            }
            hint = hit.NearestVertex;
            if (P.Count > 0 && (hit.Point - P[P.Count - 1]).LengthSquared < 1e-24) return;
            P.Add(hit.Point); N.Add(hit.SmoothNormal); H.Add(hint);
        }
        Pull(guide[0]);
        for (int i = 1; i < guide.Length; i++)
        {
            Vec3d a = guide[i - 1], b = guide[i];
            double l = (b - a).Length;
            int k = Math.Max(1, (int)Math.Ceiling(l / ds));
            for (int j = 1; j <= k; j++) Pull(a + (j / (double)k) * (b - a));
        }
        if (P.Count < 2) return seeds;
        int m = P.Count;
        var arc = new double[m];
        for (int i = 1; i < m; i++) arc[i] = arc[i - 1] + (P[i] - P[i - 1]).Length;
        double L = arc[m - 1];
        if (L < 1e-15) return seeds;

        // node arc positions
        var at = new List<double>();
        if (closed)
        {
            int n = Math.Max(1, (int)Math.Round(L / spacing));
            double s = L / n;
            for (int k = 0; k < n; k++) at.Add(k * s);
        }
        else
        {
            int n = (int)Math.Floor(L / spacing + 1e-9) + 1;
            double margin = 0.5 * (L - (n - 1) * spacing);
            for (int k = 0; k < n; k++) at.Add(margin + k * spacing);
        }

        // the direction carried along the pulled guide from the sample nearest
        // 'near', both ways; round a closed guide each way goes half the loop,
        // so the holonomy of a non-geodesic loop (2π cos α round a latitude
        // circle of colatitude α) shows up opposite the seed, not beside it
        Vec3d[]? D = null;
        if (dir.LengthSquared > 1e-20)
        {
            D = new Vec3d[m];
            int i0 = 0; double bd = double.MaxValue;
            for (int i = 0; i < m; i++) { double d2 = (P[i] - near).LengthSquared; if (d2 < bd) { bd = d2; i0 = i; } }
            Vec3d n0 = nearHint >= 0 ? proj.ClosestPoint(near, nearHint).SmoothNormal : N[i0];
            D[i0] = GeodesicCurves.Transport(dir, n0, N[i0]);
            if (closed && (P[m - 1] - P[0]).LengthSquared < 1e-24)
            {
                int cyc = m - 1; // distinct samples; P[m − 1] repeats P[0]
                int half = cyc / 2;
                for (int k = 1; k <= half; k++) { int i = (i0 + k) % cyc, j = (i0 + k - 1) % cyc; D[i] = GeodesicCurves.Transport(D[j], N[j], N[i]); }
                for (int k = 1; k < cyc - half; k++) { int i = (i0 - k + cyc) % cyc, j = (i0 - k + 1 + cyc) % cyc; D[i] = GeodesicCurves.Transport(D[j], N[j], N[i]); }
                D[m - 1] = D[0];
            }
            else
            {
                for (int i = i0 + 1; i < m; i++) D[i] = GeodesicCurves.Transport(D[i - 1], N[i - 1], N[i]);
                for (int i = i0 - 1; i >= 0; i--) D[i] = GeodesicCurves.Transport(D[i + 1], N[i + 1], N[i]);
            }
        }

        int seg = 0;
        foreach (double s in at)
        {
            while (seg + 2 < m && arc[seg + 1] < s) seg++;
            double l = arc[seg + 1] - arc[seg];
            double t = l > 1e-300 ? Math.Max(0.0, Math.Min(1.0, (s - arc[seg]) / l)) : 0.0;
            Vec3d p = P[seg] + t * (P[seg + 1] - P[seg]);
            var hit = proj.ClosestPoint(p, H[seg]);
            Vec3d d = Vec3d.Zero;
            if (D != null)
            {
                Vec3d dseg = t < 0.5 ? D[seg] : D[seg + 1];
                d = GeodesicCurves.Transport(dseg, t < 0.5 ? N[seg] : N[seg + 1], hit.SmoothNormal);
                if (d.LengthSquared > 1e-20) d = d.Normalized();
            }
            seeds.Add((hit.Point, hit.NearestVertex, d));
        }
        return seeds;
    }

    private static double LoopLength(MeshData mesh, List<int> loop)
    {
        double s = 0;
        for (int i = 0; i < loop.Count; i++) s += (mesh.Vertices[loop[(i + 1) % loop.Count]] - mesh.Vertices[loop[i]]).Length;
        return s;
    }

    /// <summary>Boundary edge loops as ordered vertex lists.</summary>
    public static List<List<int>> BoundaryLoops(MeshData mesh)
    {
        var use = new Dictionary<(int, int), int>();
        var directed = new Dictionary<(int, int), bool>();
        foreach (var f in mesh.Faces)
        {
            int m = f.Length;
            for (int i = 0; i < m; i++)
            {
                int a = f[i], b = f[(i + 1) % m];
                var key = a < b ? (a, b) : (b, a);
                use[key] = use.TryGetValue(key, out int c) ? c + 1 : 1;
                directed[(a, b)] = true;
            }
        }
        var next = new Dictionary<int, int>();
        foreach (var kv in use)
        {
            if (kv.Value != 1) continue;
            var (a, b) = kv.Key;
            // boundary edge in face orientation a->b; the loop follows face orientation
            if (directed.ContainsKey((a, b))) next[a] = b; else next[b] = a;
        }
        var loops = new List<List<int>>();
        var visited = new HashSet<int>();
        foreach (int start in next.Keys)
        {
            if (visited.Contains(start)) continue;
            var loop = new List<int>();
            int v = start;
            while (!visited.Contains(v) && next.ContainsKey(v))
            {
                visited.Add(v);
                loop.Add(v);
                v = next[v];
            }
            if (loop.Count >= 3) loops.Add(loop);
        }
        return loops;
    }

    private static double StopDistance(Options opts, double spacing) =>
        (opts.Continuous ? Math.Max(0.0, opts.MergeFactor) : Math.Max(0.0, opts.TestFactor)) * spacing;

    /// <summary>
    /// Pulls a trace end that stopped beside an existing curve exactly onto
    /// that curve, blending the shift over the last stretch of the trace
    /// (up to two spacings) so the T-junction carries no kink. Ends that
    /// stopped for other reasons (border, region edge, closure) are untouched.
    /// </summary>
    private static Vec3d[] SnapEnds(MeshProjection proj, PointRegistry registry, Vec3d[] line,
        bool startNear, bool endNear, double spacing)
    {
        if (line.Length < 3 || (!startNear && !endNear)) return line;
        bool closed = (line[0] - line[line.Length - 1]).LengthSquared < 1e-24;
        if (closed) return line;

        var pts = new List<Vec3d>(line);
        if (endNear && registry.TryClosestOnCurves(pts[pts.Count - 1], 2.0 * spacing, out Vec3d target))
            BlendEnd(proj, pts, target, 2.0 * spacing, fromEnd: true);
        if (startNear && registry.TryClosestOnCurves(pts[0], 2.0 * spacing, out target))
            BlendEnd(proj, pts, target, 2.0 * spacing, fromEnd: false);
        return pts.ToArray();
    }

    /// <summary>
    /// Webs: a curve is traced in full and only cut where it would touch a
    /// curve of its own family (closer than the merge distance) — two laths of
    /// one layer cannot occupy the same place. Asymptotic (and principal)
    /// curves of one family never cross, so this only acts where a family
    /// converges hard; geodesics of one family do cross wherever K &gt; 0
    /// focuses them (on a catenoid, those that cannot pass the throat turn
    /// back), and there the lath has to end. Only a near-tangent contact
    /// (within 30°) counts — a crossing at a larger angle is a joint. The cut
    /// keeps the piece through the seed and snaps its new end onto the neighbour.
    /// </summary>
    private static Vec3d[] CutAtContact(MeshProjection proj, PointRegistry registry, Vec3d[] line, Vec3d seed, double radius, double spacing)
    {
        if (line.Length < 3 || radius <= 0) return line;
        int n = line.Length, s0 = 0; double bd = double.MaxValue;
        for (int i = 0; i < n; i++) { double d = (line[i] - seed).LengthSquared; if (d < bd) { bd = d; s0 = i; } }
        // contact = closer than the radius while running within 30° of the
        // other curve (converging into it); a crossing at a larger angle is a
        // joint — near a flat point the two asymptotic "families" swap, and a
        // curve traced as family A there crosses family-A curves the way the
        // other family would
        double cos30 = Math.Cos(Math.PI / 6);
        bool Touches(int i, int j)
        {
            if (!registry.TryClosestOnCurves(line[i], radius, out _, out Vec3d t)) return false;
            Vec3d own = line[Math.Min(Math.Max(i, j), n - 1)] - line[Math.Max(Math.Min(i, j), 0)];
            if (own.LengthSquared < 1e-24 || t.LengthSquared < 1e-24) return true;
            return Math.Abs(Vec3d.Dot(own.Normalized(), t.Normalized())) > cos30;
        }
        int hi = n - 1, lo = 0;
        for (int i = s0; i < n; i++) if (Touches(i, i + 1)) { hi = i; break; }
        for (int i = s0; i >= 0; i--) if (Touches(i, i - 1)) { lo = i; break; }
        if (lo == 0 && hi == n - 1) return line;
        var cut = new Vec3d[hi - lo + 1];
        Array.Copy(line, lo, cut, 0, cut.Length);
        return SnapEnds(proj, registry, cut, lo > 0, hi < n - 1, spacing);
    }

    /// <summary>
    /// Cuts a geodesic where it runs into a lath of its own family and keeps
    /// it straight. A geodesic lath is a straight board that bends only about
    /// its weak axis and twists (Pirazzi &amp; Weinand 2006, "Geodesic lines on
    /// free-form surfaces — optimized grids for timber rib shells"); a
    /// geodesic pattern is made of geodesic arcs that meet at breakpoints, never
    /// of bent arcs (Pottmann et al. 2010, "Geodesic patterns", §3). Pulling a
    /// stopped end sideways onto the neighbour (<see cref="SnapEnds"/>) gives
    /// the lath in-surface curvature over its last two spacings (7° on a flat
    /// annulus), which is exactly what the geodesic layout exists to avoid. So,
    /// from the seed outwards, the first point within <paramref name="radius"/>
    /// of an existing curve (running within 30° of it when
    /// <paramref name="tangentOnly"/>, any approach otherwise) marks the
    /// contact; if the geodesic, continued straight, crosses that neighbour
    /// within two spacings, the lath ends exactly at the crossing (a straight
    /// T-junction); otherwise it ends at the contact with a free end — the
    /// strip width has reached the lath width, Pottmann's breakpoint. Closed
    /// loops are returned untouched.
    /// </summary>
    private static Vec3d[] EndGeodesicAtNeighbours(MeshProjection proj, PointRegistry registry, Vec3d[] line, Vec3d seed,
        double radius, double spacing, bool tangentOnly)
    {
        if (line.Length < 3 || radius <= 0) return line;
        if ((line[0] - line[line.Length - 1]).LengthSquared < 1e-24) return line;
        int n = line.Length, s0 = 0; double bd = double.MaxValue;
        for (int i = 0; i < n; i++) { double d = (line[i] - seed).LengthSquared; if (d < bd) { bd = d; s0 = i; } }
        double cos30 = Math.Cos(Math.PI / 6);
        bool Touches(int i, int j)
        {
            if (!registry.TryClosestOnCurves(line[i], radius, out _, out Vec3d t)) return false;
            if (!tangentOnly) return true;
            Vec3d own = line[Math.Min(Math.Max(i, j), n - 1)] - line[Math.Max(Math.Min(i, j), 0)];
            if (own.LengthSquared < 1e-24 || t.LengthSquared < 1e-24) return true;
            return Math.Abs(Vec3d.Dot(own.Normalized(), t.Normalized())) > cos30;
        }
        int hi = n - 1, lo = 0;
        bool cutHi = false, cutLo = false;
        for (int i = s0; i < n; i++) if (Touches(i, i + 1)) { hi = i; cutHi = true; break; }
        for (int i = s0; i >= 0; i--) if (Touches(i, i - 1)) { lo = i; cutLo = true; break; }
        if (!cutHi && !cutLo) return line;

        var pts = new List<Vec3d>();
        if (cutLo && CrossesNeighbour(registry, line, lo, -1, 2.0 * spacing, out int kLo, out Vec3d xLo))
        {
            // straight on, backwards, to the crossing: the lath ends there
            lo = kLo; pts.Add(xLo);
            // a crossing right next to a trace point replaces it: a segment
            // much shorter than the step would turn the snap's residual into a kink
            if (lo + 1 < hi && (line[lo + 1] - xLo).Length < 0.25 * (line[lo + 2] - line[lo + 1]).Length) lo++;
        }
        else if (cutLo) pts.Add(line[lo]);
        for (int i = (cutLo ? lo + 1 : lo); i < hi; i++) pts.Add(line[i]);
        if (cutHi && CrossesNeighbour(registry, line, hi, +1, 2.0 * spacing, out int kHi, out Vec3d xHi))
        {
            int last = kHi - 1;
            if (last > hi && (xHi - line[last]).Length < 0.25 * (line[last] - line[last - 1]).Length) last--;
            for (int i = hi; i <= last; i++) pts.Add(line[i]);
            pts.Add(xHi);
        }
        else pts.Add(line[hi]);
        return pts.Count >= 2 ? pts.ToArray() : line;
    }

    /// <summary>
    /// Walks <paramref name="line"/> from <paramref name="from"/> in the given
    /// direction for at most <paramref name="maxArc"/> and reports the first
    /// segment that crosses an existing curve (segment–segment distance within
    /// a tenth of the step: both polylines lie on the facets). The scan starts
    /// one point before the contact, since a steep approach can cross the
    /// neighbour within the step that brings it inside the radius. The
    /// crossing is the neighbour's own point, so the T-junction has no gap;
    /// <paramref name="k"/> is the index of the trace point beyond it.
    /// </summary>
    private static bool CrossesNeighbour(PointRegistry registry, Vec3d[] line, int from, int sign,
        double maxArc, out int k, out Vec3d crossing)
    {
        k = from; crossing = line[from];
        int n = line.Length;
        double arc = 0;
        int i0 = from - sign;
        if (i0 < 0 || i0 >= n) i0 = from;
        for (int i = i0 + sign; i >= 0 && i < n; i += sign)
        {
            Vec3d a = line[i - sign], b = line[i];
            double step = (b - a).Length;
            if ((i - from) * sign > 0) arc += step;
            if (arc > maxArc) return false;
            if (step < 1e-15) continue;
            if (registry.TryCrossing(a, b, 0.1 * step, out Vec3d x))
            {
                k = i; crossing = x;
                return true;
            }
        }
        return false;
    }

    private static void BlendEnd(MeshProjection proj, List<Vec3d> pts, Vec3d target, double blendLength, bool fromEnd)
    {
        int n = pts.Count;
        int endIdx = fromEnd ? n - 1 : 0;
        Vec3d gap = target - pts[endIdx];
        if (gap.LengthSquared < 1e-24) return;

        // Arc length measured from the moving end inward
        var arc = new double[n];
        if (fromEnd) { for (int i = n - 2; i >= 0; i--) arc[i] = arc[i + 1] + (pts[i + 1] - pts[i]).Length; }
        else { for (int i = 1; i < n; i++) arc[i] = arc[i - 1] + (pts[i] - pts[i - 1]).Length; }
        double total = arc[fromEnd ? 0 : n - 1];
        double blend = Math.Min(blendLength, 0.5 * total);
        if (blend < 1e-15) { pts[endIdx] = target; return; }

        int hint = proj.NearestVertexGlobal(pts[endIdx]);
        for (int i = 0; i < n; i++)
        {
            if (arc[i] >= blend) continue;
            double w = 1.0 - arc[i] / blend;
            w = w * w * (3 - 2 * w); // smoothstep
            if (i == endIdx) { pts[i] = target; continue; }
            var h = proj.ClosestPoint(pts[i] + w * gap, hint);
            pts[i] = h.Point;
            hint = h.NearestVertex;
        }
    }

    private static void Resolve(Options opts, MeshProjection proj,
        out double spacing, out double step, out int maxSteps)
    {
        spacing = TraceDefaults.ResolveSpacing(opts.Spacing, proj);
        step = TraceDefaults.ResolveStep(opts.StepSize, spacing, proj);
        maxSteps = TraceDefaults.ResolveMaxSteps(opts.MaxSteps, step, proj);
        opts.ResolvedSpacing = spacing;
        opts.ResolvedStepSize = step;
        opts.ResolvedMaxSteps = maxSteps;
        var census = opts.Census;
        census.Reset();
        census.MinLength = opts.MinCurveLength > 0 ? opts.MinCurveLength : 2.0 * spacing;
        census.Step = step;
        census.MaxSteps = maxSteps;
        census.MaxStepsGiven = opts.MaxSteps > 0;
        census.AutoMaxSteps = TraceDefaults.ResolveMaxSteps(0, step, proj);
        opts.LastStart = opts.LastEnd = TraceEnd.None;
    }

    // Shared Jobard-Lefer loop. Field mode passes traceField; geodesic mode
    // passes traceDirected (candidates inherit the neighbor's tangent).
    private static void Grow(
        MeshProjection proj, List<Vec3d[]> results, PointRegistry registry, Options opts, double spacing,
        Func<Vec3d, int, Vec3d?, Vec3d[]>? traceField,
        Func<MeshProjection.Hit, bool>? candidateBlocked,
        Func<Vec3d, int, Vec3d, Vec3d[]>? traceDirected,
        Vec3d firstPos, int firstHint, Vec3d firstDir = default, Func<int>? refill = null,
        Func<Vec3d[], int, Vec3d, Vec3d, Vec3d, double>? seedAngle = null, List<Vec3d[]>? initialQueue = null,
        Coverage? coverage = null)
    {
        double thinGap = Math.Max(0.5 * StopDistance(opts, spacing), 0.02 * spacing);
        double minLen = opts.MinCurveLength > 0 ? opts.MinCurveLength : 2.0 * spacing;
        var queue = new Queue<Vec3d[]>();
        opts.ReachedMaxCurves = false;
        opts.Cancelled = false;

        if (initialQueue != null)
        {
            foreach (var l in initialQueue) queue.Enqueue(l);
        }
        else
        {
            // The first curve is kept regardless of length: if it is short, the
            // traceable region is simply small, and returning it beats returning nothing
            var first = traceField != null
                ? traceField(firstPos, firstHint, null)
                : traceDirected!(firstPos, firstHint, firstDir);
            opts.Census.Record(first, first.Length >= 2, opts.LastStart, opts.LastEnd);
            if (first.Length < 2) return;

            results.Add(first);
            registry.AddLine(first, thinGap);
            queue.Enqueue(first);
            coverage?.Add(first);
        }

        while (true)
        {
        while (queue.Count > 0 && results.Count < opts.MaxCurves && !opts.Cancelled)
        {
            if (opts.ShouldCancel?.Invoke() == true) { opts.Cancelled = true; break; }
            var source = queue.Dequeue();
            int hint = proj.NearestVertexGlobal(source[0]);

            foreach (var sample in SampleAlong(source, spacing))
            {
                if (results.Count >= opts.MaxCurves) break;
                // polled per candidate, not only per source curve: a source
                // spawns up to 2 L / spacing curves, which is what Esc waited for
                if (opts.ShouldCancel?.Invoke() == true) { opts.Cancelled = true; break; }

                var hit = proj.ClosestPoint(sample.Point, hint);
                hint = hit.NearestVertex;

                Vec3d side = Vec3d.Cross(hit.SmoothNormal, sample.Tangent);
                if (side.LengthSquared < 1e-20) continue;
                side = side.Normalized();

                for (int s = -1; s <= 1; s += 2)
                {
                    // Walk one spacing sideways along the surface in a few
                    // substeps, transporting the side direction: a single
                    // tangent offset lands short of the spacing on curved
                    // surfaces (on a tube of radius r the chord is 2r sin(d/2r))
                    // and the candidate is then rejected as too close
                    if (!WalkOnSurface(proj, sample.Point, hint, s * spacing * side, 4, out var chit))
                        continue;

                    // Landed too close to an existing curve
                    if (registry.HasPointWithin(chit.Point, 0.9 * spacing)) continue;
                    if (candidateBlocked != null && candidateBlocked(chit)) continue;

                    Vec3d dir = sample.Tangent - Vec3d.Dot(sample.Tangent, chit.SmoothNormal) * chit.SmoothNormal;
                    if (dir.LengthSquared < 1e-20) continue;
                    dir = dir.Normalized();
                    if (seedAngle != null)
                    {
                        // turn the start direction away from (φ > 0) or towards the parent
                        double phi = seedAngle(source, sample.Index, chit.Point, dir, side);
                        if (Math.Abs(phi) > 1e-9)
                        {
                            Vec3d away = s * side - Vec3d.Dot(s * side, chit.SmoothNormal) * chit.SmoothNormal;
                            if (away.LengthSquared > 1e-20)
                                dir = (Math.Cos(phi) * dir + Math.Sin(phi) * away.Normalized()).Normalized();
                        }
                    }

                    // Candidates inherit the source curve's tangent so a new
                    // curve always starts in the same family as its neighbor
                    Vec3d[] line = traceField != null
                        ? traceField(chit.Point, chit.NearestVertex, dir)
                        : traceDirected!(chit.Point, chit.NearestVertex, dir);

                    bool keep = line.Length > 2 && ArcLength(line) >= minLen;
                    opts.Census.Record(line, keep, opts.LastStart, opts.LastEnd);
                    if (keep)
                    {
                        results.Add(line);
                        registry.AddLine(line, thinGap);
                        queue.Enqueue(line);
                        coverage?.Add(line);
                        if (results.Count >= opts.MaxCurves) break;
                    }
                }
            }
        }

        // Sideways growth only reaches the region connected to the first
        // seed. Regions the field also covers but that no curve has entered
        // (the other lobes of a wave, the far side of a surface split by a
        // K = 0 band) get their own seed at an uncovered vertex, until none
        // is left or the cap is hit.
        if (refill == null || opts.Cancelled || results.Count >= opts.MaxCurves) break;
        int v = refill();
        if (v < 0) break;
        var pos = proj.Mesh.Vertices[v];
        var extra = traceField != null ? traceField(pos, v, null) : traceDirected!(pos, v, firstDir);
        bool keepExtra = extra.Length > 2 && ArcLength(extra) >= minLen;
        opts.Census.Record(extra, keepExtra, opts.LastStart, opts.LastEnd);
        if (keepExtra)
        {
            results.Add(extra);
            registry.AddLine(extra, thinGap);
            queue.Enqueue(extra);
            coverage?.Add(extra);
        }
        else
        {
            registry.AddLine(new[] { pos }, thinGap); // mark as covered so it is not tried again
        }
        }

        opts.ReachedMaxCurves = results.Count >= opts.MaxCurves && queue.Count > 0;
    }

    /// <summary>
    /// Moves a point along the surface by the given tangent offset in
    /// substeps, re-flattening the remaining direction into the local tangent
    /// plane after each projection. Returns false when the walk runs off the
    /// mesh (the projection clamps the step to a boundary).
    /// </summary>
    private static bool WalkOnSurface(MeshProjection proj, Vec3d start, int hint, Vec3d offset, int substeps,
        out MeshProjection.Hit hit)
    {
        double total = offset.Length;
        Vec3d dir = offset / Math.Max(total, 1e-300);
        double step = total / substeps;
        Vec3d pos = start;
        hit = proj.ClosestPoint(start, hint);
        for (int k = 0; k < substeps; k++)
        {
            Vec3d n = hit.SmoothNormal;
            Vec3d d = dir - Vec3d.Dot(dir, n) * n;
            if (d.LengthSquared < 1e-20) return false;
            d = d.Normalized();
            Vec3d intended = pos + step * d;
            hit = proj.ClosestPoint(intended, hit.NearestVertex);
            if ((hit.Point - intended).Length > 0.5 * step) return false;
            pos = hit.Point;
            dir = d;
        }
        return true;
    }

    private static IEnumerable<(Vec3d Point, Vec3d Tangent, int Index)> SampleAlong(Vec3d[] line, double spacing)
    {
        double acc = 0;
        for (int i = 1; i < line.Length; i++)
        {
            Vec3d seg = line[i] - line[i - 1];
            double len = seg.Length;
            if (len < 1e-15) continue;
            acc += len;
            if (acc >= spacing)
            {
                acc = 0;
                yield return (line[i], seg / len, i);
            }
        }
    }

    /// <summary>
    /// Default first seed: the masked vertex nearest the centroid — but for
    /// two-family fields only among the well-conditioned vertices, where the
    /// families cross at close to their widest angle. Seeding where the
    /// families nearly coincide (K ≈ 0) starts both families on the same
    /// curve and the whole net inherits the mistake.
    /// </summary>
    private static int DefaultSeed(MeshData mesh, bool[]? mask, Vec3d[]? dirs = null, Vec3d[]? secondary = null)
    {
        Vec3d centroid = Vec3d.Zero;
        for (int i = 0; i < mesh.VertexCount; i++)
            centroid = centroid + mesh.Vertices[i];
        centroid = centroid / mesh.VertexCount;

        double[]? quality = null;
        double qMax = 0;
        if (dirs != null && secondary != null && secondary.Length == dirs.Length)
        {
            quality = new double[mesh.VertexCount];
            for (int i = 0; i < mesh.VertexCount; i++)
            {
                if (mask != null && !mask[i]) continue;
                if (dirs[i].LengthSquared < 1e-20 || secondary[i].LengthSquared < 1e-20) continue;
                // sine of the crossing angle: 1 = orthogonal families
                quality[i] = Vec3d.Cross(dirs[i], secondary[i]).Length / Math.Sqrt(dirs[i].LengthSquared * secondary[i].LengthSquared);
                qMax = Math.Max(qMax, quality[i]);
            }
        }

        int best = -1;
        double bestDist = double.MaxValue;
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            if (mask != null && !mask[i]) continue;
            if (quality != null && quality[i] < 0.85 * qMax) continue;
            double d = (mesh.Vertices[i] - centroid).LengthSquared;
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    /// <summary>
    /// Uniform-grid spatial hash over accepted curve points. Every polyline
    /// vertex is stored with its line and index so proximity tests can also
    /// return the closest point on the neighbouring polyline segments (used to
    /// snap T-junction ends exactly onto the curve they stopped at).
    /// </summary>
    /// <summary>
    /// Gap filling shared by the webs: keeps the distance from every vertex
    /// to the nearest curve (each curve point seeds the corners of its face,
    /// then Dijkstra over the edges; incremental, since distances only drop)
    /// together with the tangent of that nearest curve, and while some
    /// candidate vertex is farther than 0.8 Spacing (graph distances run a few
    /// percent long) calls seedAt(vertex, tangent, normal where the tangent was taken) at the farthest one — a region no curve
    /// reaches at all (infinite distance) goes first, best quality first. When
    /// seedAt adds nothing the neighbourhood of that vertex is retired.
    /// candidate returns a quality ≥ 0, or a negative value for vertices that
    /// must not be seeded.
    /// </summary>
    private static void FillWebGaps(MeshProjection proj, int[][] nbrs, List<Vec3d[]> results, double spacing, int maxIter,
        Func<int, double> candidate, Func<MeshProjection.Hit, Vec3d, Vec3d, int> seedAt)
    {
        var mesh = proj.Mesh;
        int nv = mesh.VertexCount;
        var dist = new double[nv];
        var tan = new Vec3d[nv];
        var nrm = new Vec3d[nv];
        var src = new Vec3d[nv];
        for (int i = 0; i < nv; i++) dist[i] = double.PositiveInfinity;
        var quality = new double[nv];
        var alive = new bool[nv];
        for (int i = 0; i < nv; i++) { quality[i] = candidate(i); alive[i] = quality[i] >= 0; }
        var heap = new MinHeap();
        int done = 0;
        double gap = 0.8 * spacing;
        for (int iter = 0; iter < maxIter; iter++)
        {
            for (; done < results.Count; done++)
            {
                var c = results[done];
                if (c.Length < 2) continue;
                int h = proj.NearestVertexGlobal(c[0]);
                for (int k = 0; k < c.Length; k++)
                {
                    var q = c[k];
                    Vec3d t = c[Math.Min(k + 1, c.Length - 1)] - c[Math.Max(k - 1, 0)];
                    var hit = proj.ClosestPoint(q, h); h = hit.NearestVertex;
                    if (hit.Face < 0) continue;
                    foreach (int w in mesh.Faces[hit.Face])
                    {
                        double d = (mesh.Vertices[w] - q).Length;
                        if (d < dist[w]) { dist[w] = d; tan[w] = t; nrm[w] = hit.SmoothNormal; src[w] = q; heap.Push(d, w); }
                    }
                }
            }
            while (heap.Count > 0)
            {
                var (du, u) = heap.Pop();
                if (du > dist[u]) continue;
                foreach (int w in nbrs[u])
                {
                    double nd = du + (mesh.Vertices[w] - mesh.Vertices[u]).Length;
                    if (nd < dist[w]) { dist[w] = nd; tan[w] = tan[u]; nrm[w] = nrm[u]; src[w] = src[u]; heap.Push(nd, w); }
                }
            }
            int best = -1; double bestKey = gap, bestQ = -1;
            for (int i = 0; i < nv; i++)
            {
                if (!alive[i]) continue;
                double key = dist[i];
                if (key > bestKey || (double.IsPositiveInfinity(key) && double.IsPositiveInfinity(bestKey) && quality[i] > bestQ))
                { bestKey = key; bestQ = quality[i]; best = i; }
            }
            if (best < 0) return;
            // The new seed goes exactly one Spacing from the nearest curve,
            // towards the gap (not into its middle): the ladder of curves
            // continues at the right spacing and the leftover ends up where
            // the gap closes. A region no curve reaches is seeded at its
            // best-conditioned vertex.
            MeshProjection.Hit at = proj.ClosestPoint(mesh.Vertices[best], best);
            if (!double.IsPositiveInfinity(dist[best]))
            {
                Vec3d q = src[best], n0 = nrm[best], t0 = tan[best];
                Vec3d towards = mesh.Vertices[best] - q;
                // perpendicular to the nearest curve, in its tangent plane, on the gap side
                Vec3d across = n0.LengthSquared > 1e-20 && t0.LengthSquared > 1e-20 ? Vec3d.Cross(n0, t0) : towards;
                if (Vec3d.Dot(across, towards) < 0) across = -across;
                double len = towards.Length;
                if (across.LengthSquared > 1e-24 && len > 1e-12)
                {
                    var h2 = proj.ClosestPoint(q + Math.Min(spacing, len) * across.Normalized(), best);
                    if (h2.Face >= 0) at = h2;
                }
            }
            int added = seedAt(at, tan[best], nrm[best]);
            // the ladder step may land where nothing can be seeded (across a
            // K = 0 line from a separate island, on a short stub): then the
            // gap is seeded at its farthest point instead
            if (added == 0 && at.NearestVertex != best)
                added = seedAt(proj.ClosestPoint(mesh.Vertices[best], best), tan[best], nrm[best]);
            if (added < 0) return;
            if (added == 0)
            {
                var stack = new Stack<int>(); stack.Push(best); alive[best] = false;
                Vec3d c0 = mesh.Vertices[best];
                while (stack.Count > 0)
                {
                    int u = stack.Pop();
                    foreach (int w in nbrs[u])
                        if (alive[w] && (mesh.Vertices[w] - c0).Length < 0.5 * spacing) { alive[w] = false; stack.Push(w); }
                }
            }
        }
    }

    /// <summary>Binary min-heap of (key, vertex) with lazy deletion, for Dijkstra (net48 has no PriorityQueue).</summary>
    private sealed class MinHeap
    {
        private readonly List<(double k, int v)> _a = new List<(double, int)>();
        public int Count => _a.Count;
        public void Push(double k, int v)
        {
            _a.Add((k, v));
            int i = _a.Count - 1;
            while (i > 0) { int p = (i - 1) / 2; if (_a[p].k <= _a[i].k) break; (_a[p], _a[i]) = (_a[i], _a[p]); i = p; }
        }
        public (double k, int v) Pop()
        {
            var top = _a[0];
            int last = _a.Count - 1;
            _a[0] = _a[last]; _a.RemoveAt(last);
            int i = 0, n = _a.Count;
            while (true)
            {
                int l = 2 * i + 1, r = l + 1, m = i;
                if (l < n && _a[l].k < _a[m].k) m = l;
                if (r < n && _a[r].k < _a[m].k) m = r;
                if (m == i) break;
                (_a[m], _a[i]) = (_a[i], _a[m]); i = m;
            }
            return top;
        }
    }

    private class PointRegistry
    {
        private readonly double _cell;
        private readonly Dictionary<(int, int, int), List<(Vec3d p, int line, int idx)>> _cells =
            new Dictionary<(int, int, int), List<(Vec3d, int, int)>>();
        private readonly List<Vec3d[]> _lines = new List<Vec3d[]>();

        public PointRegistry(double cellSize)
        {
            _cell = Math.Max(cellSize, 1e-9);
        }

        /// <summary>Stores a line; points are thinned to the gap for the proximity test, segments stay exact.</summary>
        public void AddLine(Vec3d[] line, double gap)
        {
            if (line.Length == 0) return;
            int li = _lines.Count;
            _lines.Add(line);
            Add(line[0], li, 0);
            double acc = 0;
            for (int i = 1; i < line.Length; i++)
            {
                acc += (line[i] - line[i - 1]).Length;
                if (acc >= gap || i == line.Length - 1)
                {
                    acc = 0;
                    Add(line[i], li, i);
                }
            }
        }

        private void Add(Vec3d p, int line, int idx)
        {
            var key = Key(p);
            if (!_cells.TryGetValue(key, out var list))
            {
                list = new List<(Vec3d, int, int)>();
                _cells[key] = list;
            }
            list.Add((p, line, idx));
        }

        public bool HasPointWithin(Vec3d p, double d)
        {
            int range = (int)Math.Ceiling(d / _cell);
            double d2 = d * d;
            var (kx, ky, kz) = Key(p);

            for (int dx = -range; dx <= range; dx++)
                for (int dy = -range; dy <= range; dy++)
                    for (int dz = -range; dz <= range; dz++)
                    {
                        if (!_cells.TryGetValue((kx + dx, ky + dy, kz + dz), out var list)) continue;
                        foreach (var e in list)
                            if ((e.p - p).LengthSquared < d2) return true;
                    }
            return false;
        }

        /// <summary>
        /// Closest point on any stored polyline within the search radius: the
        /// nearest stored vertices are found first, then the exact closest
        /// point on the polyline segments around each of them.
        /// </summary>
        public bool TryClosestOnCurves(Vec3d p, double radius, out Vec3d closest) =>
            TryClosestOnCurves(p, radius, out closest, out _);

        /// <summary>As above, also returning the direction of the segment the closest point lies on.</summary>
        public bool TryClosestOnCurves(Vec3d p, double radius, out Vec3d closest, out Vec3d tangent) =>
            TryClosestOnCurves(p, radius, out closest, out tangent, out _);

        /// <summary>As above, also returning which stored line the closest point lies on.</summary>
        public bool TryClosestOnCurves(Vec3d p, double radius, out Vec3d closest, out Vec3d tangent, out int lineIndex)
        {
            closest = p;
            tangent = Vec3d.Zero;
            lineIndex = -1;
            int range = (int)Math.Ceiling(radius / _cell);
            double best = radius * radius;
            bool found = false;
            var (kx, ky, kz) = Key(p);

            for (int dx = -range; dx <= range; dx++)
                for (int dy = -range; dy <= range; dy++)
                    for (int dz = -range; dz <= range; dz++)
                    {
                        if (!_cells.TryGetValue((kx + dx, ky + dy, kz + dz), out var list)) continue;
                        foreach (var e in list)
                        {
                            // vertices are thinned: search the segments between this
                            // stored vertex and the neighbouring stored ones
                            var line = _lines[e.line];
                            int lo = Math.Max(0, e.idx - 16), hi = Math.Min(line.Length - 1, e.idx + 16);
                            for (int i = lo; i < hi; i++)
                            {
                                Vec3d q = ClosestOnSegment(p, line[i], line[i + 1]);
                                double d2 = (q - p).LengthSquared;
                                if (d2 < best) { best = d2; closest = q; tangent = line[i + 1] - line[i]; lineIndex = e.line; found = true; }
                            }
                        }
                    }
            return found;
        }

        /// <summary>
        /// Crossing of the segment a–b with a stored polyline: the stored
        /// segment nearest to a–b (closest points within tol, both inside the
        /// segments; a true crossing has a gap near zero, a near miss of the
        /// neighbouring segment up to tol, so the smallest gap wins). Returns
        /// the point on the stored polyline.
        /// </summary>
        public bool TryCrossing(Vec3d a, Vec3d b, double tol, out Vec3d onCurve)
        {
            onCurve = b;
            double reach = (b - a).Length + tol;
            int range = (int)Math.Ceiling(reach / _cell);
            var (kx, ky, kz) = Key(a);
            double bestD = double.MaxValue;
            var seen = new HashSet<(int, int)>();
            for (int dx = -range; dx <= range; dx++)
                for (int dy = -range; dy <= range; dy++)
                    for (int dz = -range; dz <= range; dz++)
                    {
                        if (!_cells.TryGetValue((kx + dx, ky + dy, kz + dz), out var list)) continue;
                        foreach (var e in list)
                        {
                            var line = _lines[e.line];
                            int lo = Math.Max(0, e.idx - 16), hi = Math.Min(line.Length - 1, e.idx + 16);
                            for (int i = lo; i < hi; i++)
                            {
                                if (!seen.Add((e.line, i))) continue;
                                double d = SegmentQueries.SegmentSegment(a, b, line[i], line[i + 1], out double s, out double t, out _, out Vec3d c2);
                                if (d > tol || s <= 0 || s >= 1) continue;
                                // inside the stored segment; at its ends (a vertex of the
                                // polyline, or its free end passed closely) only when it is a
                                // crossing to rounding
                                if ((t <= 0 || t >= 1) && d > 0.01 * tol) continue;
                                if (d < bestD) { bestD = d; onCurve = c2; }
                            }
                        }
                    }
            return bestD < double.MaxValue;
        }

        private static Vec3d ClosestOnSegment(Vec3d p, Vec3d a, Vec3d b)
        {
            Vec3d ab = b - a;
            double len2 = ab.LengthSquared;
            if (len2 < 1e-30) return a;
            double t = Math.Max(0.0, Math.Min(1.0, Vec3d.Dot(p - a, ab) / len2));
            return a + t * ab;
        }

        private (int, int, int) Key(Vec3d p) =>
            ((int)Math.Floor(p.X / _cell), (int)Math.Floor(p.Y / _cell), (int)Math.Floor(p.Z / _cell));
    }
}
