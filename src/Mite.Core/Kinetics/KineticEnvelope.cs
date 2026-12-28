using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Geometry;

namespace Mite.Core.Kinetics;

/// <summary>
/// What a whole solved motion asks of a net, and how much of it can be used:
/// per lath the peak strain and the least clear gap to another lath of its own
/// family, with the folds where they occur; per joint the range of its scissor
/// angle and the path it travels; and the folds where every lath stays within
/// MaxStrain and clear of its neighbours.
///
/// Strain: a kinetic lath is loaded by every state it passes through, so the
/// peak over the states is what counts (<see cref="KineticStrain.Envelope"/>,
/// here over every stage of a <see cref="KineticMotion"/> and over a chosen
/// part of it).
///
/// Gap: a scissor grid is a pin-jointed net and closes until neighbouring
/// laths of one family touch, the locking of a woven fabric in shear. Hosseini,
/// Haghi Kashani, Sassani, Milani &amp; Ko 2017 ("A Mesoscopic Analytical Model
/// to Predict the Onset of Wrinkling in Plain Woven Preforms under Bias
/// Extension Shear Deformation", Materials 10(10), 1184, Eq. 1) give the
/// locking angle cos γ = (w₀ + t) / l for yarns of width w₀ and spacing l, γ
/// measured from the right angle, with the thickness t of the interlacing yarn
/// between them. Scissor laths lie in two layers and do not interlace, so t
/// drops out: a flat lattice of spacing l at scissor angle θ = 90° − γ has the
/// gap l sin θ − w and locks at sin θ = w / l, where w is the lath's size in the
/// surface (its thickness when it stands upright, its width when it lies flat).
/// On a curved net the gap is read directly: at the nearest points of two
/// laths' centre lines, the distance of their two rectangular sections, each
/// standing along its own surface normal, in the plane square to the laths
/// (separating axes, then corner to face; negative = the overlap, sideways).
/// So upright laths round a closed bundle, which stand like spokes, meet at
/// their inner edges first. It is exact where the two laths run parallel and
/// close where they nearly do; a round or custom section counts as its box.
/// Laths of one family that share a node (the rays of a flat point) are not
/// compared with each other; joints and their hardware are the user's Clearance.
///
/// The solved states are read, and the ends of the range between them
/// (<see cref="KineticMotion.At(double)"/>). The limits of the usable folds are
/// interpolated linearly per lath between states, so their error falls with the
/// square of the step.
/// </summary>
public static class KineticEnvelope
{
    public sealed class Options
    {
        /// <summary>The part of the motion to read (NaN = from its start / to its end).</summary>
        public double From { get; set; } = double.NaN;
        public double To { get; set; } = double.NaN;
        /// <summary>Clear gap (model units) the laths of one family must keep from each other.</summary>
        public double Clearance { get; set; } = 0.0;
        public Func<bool>? Cancel { get; set; }
    }

    public sealed class Result
    {
        /// <summary>The folds read, and per fold the peak utilization (NaN without a section) and the least gap (+∞ with nothing to compare).</summary>
        public double[] Folds = Array.Empty<double>();
        public double[] Utilization = Array.Empty<double>();
        public double[] Gap = Array.Empty<double>();

        /// <summary>Per lath: peak utilization, the fold where it occurs (the first on ties) and the strain that governs there. NaN without a section.</summary>
        public double[] LathUtilization = Array.Empty<double>();
        public double[] LathFold = Array.Empty<double>();
        public KineticStrain.StrainSource[] LathSource = Array.Empty<KineticStrain.StrainSource>();

        /// <summary>Per lath: least gap to another lath of its family (+∞ when there is none to compare), its fold and that lath (−1).</summary>
        public double[] LathGap = Array.Empty<double>();
        public double[] LathGapFold = Array.Empty<double>();
        public int[] LathGapWith = Array.Empty<int>();

        /// <summary>Per node: smallest and largest scissor angle (degrees, 0 … 180, measured between the laths' own directions so a scissor that passes 90° is followed). NaN at nodes that are no joint.</summary>
        public double[] AngleMin = Array.Empty<double>();
        public double[] AngleMax = Array.Empty<double>();

        /// <summary>Per node: its position at every fold read.</summary>
        public Vec3d[][] Paths = Array.Empty<Vec3d[]>();
        /// <summary>The box the centre lines sweep.</summary>
        public Vec3d BoxMin, BoxMax;

        /// <summary>The folds where every lath is within MaxStrain and keeps Clearance, as separate stretches in order.</summary>
        public List<(double from, double to)> Usable = new List<(double, double)>();
        /// <summary>True when the whole range read is usable.</summary>
        public bool AllUsable;
        public bool Cancelled;

        public int WorstLath => ArgBest(LathUtilization, (a, b) => a > b);
        public int TightestLath => ArgBest(LathGap, (a, b) => a < b);

        private static int ArgBest(double[] v, Func<double, double, bool> better)
        {
            int best = -1;
            for (int i = 0; i < v.Length; i++)
                if (!double.IsNaN(v[i]) && !double.IsInfinity(v[i]) && (best < 0 || better(v[i], v[best]))) best = i;
            return best;
        }
    }

    public static Result Analyze(KineticMotion motion, Options? options = null)
    {
        if (motion == null) throw new ArgumentNullException(nameof(motion));
        var opt = options ?? new Options();
        var net = motion.Net;
        double from = double.IsNaN(opt.From) ? motion.FirstFold : opt.From, to = double.IsNaN(opt.To) ? motion.LastFold : opt.To;
        if (from > to) (from, to) = (to, from);
        from = Math.Max(motion.FirstFold, Math.Min(motion.LastFold, from));
        to = Math.Max(motion.FirstFold, Math.Min(motion.LastFold, to));

        // the solved states inside the range, and its ends where they fall between states
        var states = motion.States.Where(s => s.Fold >= from - 1e-12 && s.Fold <= to + 1e-12).ToList();
        if (states.Count == 0 || states[0].Fold > from + 1e-12) states.Insert(0, motion.At(from));
        if (to > states[states.Count - 1].Fold + 1e-12) states.Add(motion.At(to));

        int laths = net.Laths.Count, nodes = net.Nodes.Length;
        var util = new List<double[]>(); var gaps = new List<double[]>();
        var res = new Result
        {
            LathUtilization = Fill(laths, double.NaN), LathFold = Fill(laths, double.NaN), LathSource = new KineticStrain.StrainSource[laths],
            LathGap = Fill(laths, double.PositiveInfinity), LathGapFold = Fill(laths, double.NaN), LathGapWith = Enumerable.Repeat(-1, laths).ToArray(),
            AngleMin = Fill(nodes, double.NaN), AngleMax = Fill(nodes, double.NaN),
            BoxMin = new Vec3d(double.MaxValue, double.MaxValue, double.MaxValue), BoxMax = new Vec3d(double.MinValue, double.MinValue, double.MinValue),
        };
        double across = 0, along = 0;
        if (motion.Strain != null)
        {
            var sp = motion.Strain.Profile.SectionProperties();
            bool upright = motion.Strain.Profile.Upright;
            across = 2 * (upright ? sp.ExtentB : sp.ExtentA);
            along = 2 * (upright ? sp.ExtentA : sp.ExtentB);
        }
        var pairs = Pairs(net);

        int read = 0;
        foreach (var s in states)
        {
            if (opt.Cancel != null && opt.Cancel()) { res.Cancelled = true; break; }
            read++;
            if (motion.Strain != null)
            {
                var e = KineticStrain.Analyze(net, s, motion.Strain);
                util.Add(e.LathUtilization);
                for (int l = 0; l < laths; l++)
                    if (double.IsNaN(res.LathUtilization[l]) || e.Laths[l].MaxUtilization > res.LathUtilization[l])
                    {
                        res.LathUtilization[l] = e.Laths[l].MaxUtilization; res.LathFold[l] = s.Fold; res.LathSource[l] = e.Laths[l].Governing;
                    }
            }
            var gap = Gaps(net, s, pairs, across, along, out var with);
            gaps.Add(gap);
            for (int l = 0; l < laths; l++)
                if (gap[l] < res.LathGap[l]) { res.LathGap[l] = gap[l]; res.LathGapFold[l] = s.Fold; res.LathGapWith[l] = with[l]; }
            for (int v = 0; v < nodes; v++)
            {
                var p = s.Nodes[v];
                res.BoxMin = new Vec3d(Math.Min(res.BoxMin.X, p.X), Math.Min(res.BoxMin.Y, p.Y), Math.Min(res.BoxMin.Z, p.Z));
                res.BoxMax = new Vec3d(Math.Max(res.BoxMax.X, p.X), Math.Max(res.BoxMax.Y, p.Y), Math.Max(res.BoxMax.Z, p.Z));
                double a = net.CrossingAngleSigned(s, v) * 180 / Math.PI;
                if (double.IsNaN(a)) continue;
                if (!(res.AngleMin[v] <= a)) res.AngleMin[v] = a;
                if (!(res.AngleMax[v] >= a)) res.AngleMax[v] = a;
            }
        }
        states = states.Take(read).ToList();
        res.Folds = states.Select(s => s.Fold).ToArray();
        res.Utilization = Enumerable.Range(0, read).Select(k => util.Count > 0 ? util[k].DefaultIfEmpty(0).Max() : double.NaN).ToArray();
        res.Gap = gaps.Select(g => g.DefaultIfEmpty(double.PositiveInfinity).Min()).ToArray();
        res.Paths = Enumerable.Range(0, nodes).Select(v => states.Select(s => s.Nodes[v]).ToArray()).ToArray();
        Usable(res, util, gaps, opt.Clearance);
        return res;
    }

    private static double[] Fill(int n, double v) => Enumerable.Repeat(v, n).ToArray();

    /// <summary>Pairs of laths of one family that share no node.</summary>
    private static List<(int a, int b)> Pairs(ScissorNet net)
    {
        var sets = net.Laths.Select(l => new HashSet<int>(l)).ToList();
        var pairs = new List<(int, int)>();
        for (int a = 0; a < sets.Count; a++)
            for (int b = a + 1; b < sets.Count; b++)
                if (a < net.CountA == b < net.CountA && !net.Laths[b].Any(sets[a].Contains)) pairs.Add((a, b));
        return pairs;
    }

    /// <summary>Per lath: the least gap to the laths it is paired with.</summary>
    private static double[] Gaps(ScissorNet net, ScissorNet.State s, List<(int a, int b)> pairs, double across, double along, out int[] with)
    {
        int n = net.Laths.Count;
        var gap = Fill(n, double.PositiveInfinity);
        var nearest = Enumerable.Repeat(-1, n).ToArray();
        // bounding spheres: a pair or a segment pair farther apart than both laths' best cannot lower either
        double size = Math.Sqrt(across * across + along * along);
        Vec3d Middle(int[] lath, int i) => 0.5 * (s.Nodes[lath[i]] + s.Nodes[lath[i + 1]]);
        double Half(int[] lath, int i) => 0.5 * (s.Nodes[lath[i + 1]] - s.Nodes[lath[i]]).Length;
        var centre = net.Laths.Select(l => l.Aggregate(Vec3d.Zero, (c, v) => c + s.Nodes[v]) / l.Length).ToArray();
        var radius = net.Laths.Select((l, i) => l.Max(v => (s.Nodes[v] - centre[i]).Length)).ToArray();
        foreach (var (a, b) in pairs.OrderBy(p => (centre[p.a] - centre[p.b]).LengthSquared))
        {
            double bound = Math.Max(gap[a], gap[b]);
            if ((centre[a] - centre[b]).Length - radius[a] - radius[b] - size >= bound) continue;
            int[] la = net.Laths[a], lb = net.Laths[b];
            double best = double.PositiveInfinity;
            for (int i = 0; i + 1 < la.Length; i++)
            {
                var mi = Middle(la, i); double hi = Half(la, i);
                for (int j = 0; j + 1 < lb.Length; j++)
                {
                    if ((mi - Middle(lb, j)).Length - hi - Half(lb, j) - size >= Math.Min(best, bound)) continue;
                    SegmentQueries.SegmentSegment(s.Nodes[la[i]], s.Nodes[la[i + 1]], s.Nodes[lb[j]], s.Nodes[lb[j + 1]], out double u, out double w, out var p, out var q);
                    var na = (1 - u) * s.Normals[la[i]] + u * s.Normals[la[i + 1]];
                    var nb = (1 - w) * s.Normals[lb[j]] + w * s.Normals[lb[j + 1]];
                    var ta = (s.Nodes[la[i + 1]] - s.Nodes[la[i]]).Normalized();
                    var tb = (s.Nodes[lb[j + 1]] - s.Nodes[lb[j]]).Normalized();
                    best = Math.Min(best, SectionGap(q - p, ta, tb, na, nb, across, along));
                }
            }
            if (best < gap[a]) { gap[a] = best; nearest[a] = b; }
            if (best < gap[b]) { gap[b] = best; nearest[b] = a; }
        }
        with = nearest;
        return gap;
    }

    /// <summary>
    /// Clear gap of two laths whose nearest centre-line points differ by d: the distance of their two sections, each
    /// across × along in its own frame, in the plane square to both laths, joined with what d has along them. Overlapping
    /// sections give minus the depth of the overlap sideways, in the surface: the laths of a family share a layer, and the
    /// depth over a thin lath's thickness would stop growing at once and spoil the interpolated limit of the usable folds.
    /// </summary>
    private static double SectionGap(Vec3d d, Vec3d ta, Vec3d tb, Vec3d na, Vec3d nb, double across, double along)
    {
        var t = Vec3d.Dot(ta, tb) < 0 ? ta - tb : ta + tb;
        t = t.LengthSquared > 1e-20 ? t.Normalized() : ta;
        double x = Vec3d.Dot(d, t);
        d -= x * t;
        x = Math.Abs(x) <= 1e-9 * (d.Length + across + along) ? 0 : Math.Abs(x);    // round-off along the laths is no gap
        (Vec3d g, Vec3d n) Frame(Vec3d normal)
        {
            var n = normal - Vec3d.Dot(normal, t) * t;
            if (n.LengthSquared < 1e-20) n = Math.Abs(t.X) < 0.9 ? Vec3d.Cross(t, new Vec3d(1, 0, 0)) : Vec3d.Cross(t, new Vec3d(0, 1, 0));
            n = n.Normalized();
            return (Vec3d.Cross(n, t), n);
        }
        var (ga, ua) = Frame(na); var (gb, ub) = Frame(nb);
        double hg = 0.5 * across, hn = 0.5 * along;
        // separating axes of two rectangles: the four edge directions
        double Apart(Vec3d axis) => Math.Abs(Vec3d.Dot(d, axis))
            - hg * (Math.Abs(Vec3d.Dot(ga, axis)) + Math.Abs(Vec3d.Dot(gb, axis))) - hn * (Math.Abs(Vec3d.Dot(ua, axis)) + Math.Abs(Vec3d.Dot(ub, axis)));
        double sideways = Math.Max(Apart(ga), Apart(gb));
        if (Math.Max(sideways, Math.Max(Apart(ua), Apart(ub))) <= 0) return x > 0 ? x : sideways;
        // apart: the nearest points of two convex polygons include a corner of one of them
        double Corners(Vec3d offset, Vec3d g1, Vec3d n1, Vec3d g2, Vec3d n2)
        {
            double least = double.PositiveInfinity;
            for (int i = -1; i <= 1; i += 2)
                for (int j = -1; j <= 1; j += 2)
                {
                    var c = offset + i * hg * g2 + j * hn * n2;
                    double y = Math.Max(0, Math.Abs(Vec3d.Dot(c, g1)) - hg), z = Math.Max(0, Math.Abs(Vec3d.Dot(c, n1)) - hn);
                    least = Math.Min(least, y * y + z * z);
                }
            return least;
        }
        return Math.Sqrt(x * x + Math.Min(Corners(d, ga, ua, gb, ub), Corners(-d, gb, ub, ga, ua)));
    }

    /// <summary>The folds where utilization ≤ 1 and gap ≥ clearance for every lath, each lath's values linear between neighbouring states.</summary>
    private static void Usable(Result res, List<double[]> util, List<double[]> gaps, double clearance)
    {
        int n = res.Folds.Length, laths = res.LathGap.Length;
        const double tie = 1e-9;    // a lath exactly at its limit is within it
        double slack = clearance - tie * Math.Max(Math.Abs(clearance), res.Gap.Where(g => !double.IsInfinity(g)).Select(Math.Abs).DefaultIfEmpty(0).Max());
        // excess over the limits: ≤ 0 is allowed
        IEnumerable<double> Excess(int k, int l)
        {
            if (util.Count > 0) yield return util[k][l] - 1 - tie;
            yield return double.IsInfinity(gaps[k][l]) ? -1 : slack - gaps[k][l];
        }
        bool Ok(int k) => Enumerable.Range(0, laths).All(l => Excess(k, l).All(e => e <= 0));
        var ok = Enumerable.Range(0, n).Select(Ok).ToArray();
        res.AllUsable = n > 0 && !res.Cancelled && ok.All(o => o);
        if (n == 1) { if (ok[0]) res.Usable.Add((res.Folds[0], res.Folds[0])); return; }
        for (int k = 0; k + 1 < n; k++)
        {
            double f0 = res.Folds[k], f1 = res.Folds[k + 1];
            if (!(f1 > f0)) continue;                      // two stages meet: the same fold twice
            double lo = 0, hi = 1;
            for (int l = 0; l < laths && lo < hi; l++)
                foreach (var (a, b) in Excess(k, l).Zip(Excess(k + 1, l), (a, b) => (a, b)))
                {
                    if (a <= 0 && b <= 0) continue;
                    if (a > 0 && b > 0) { hi = lo; break; }
                    double t = a / (a - b);
                    if (a > 0) lo = Math.Max(lo, t); else hi = Math.Min(hi, t);
                }
            if (!(hi > lo)) continue;
            double from = f0 + lo * (f1 - f0), to = hi >= 1 ? f1 : f0 + hi * (f1 - f0);
            int last = res.Usable.Count - 1;
            if (last >= 0 && lo == 0 && res.Usable[last].to == f0) res.Usable[last] = (res.Usable[last].from, to);
            else res.Usable.Add((from, to));
        }
    }
}
