// Why a traced curve ended, counted over a family, so a component can say
// what happened instead of "no curves traced".
//
// The endings are the stopping rules of evenly spaced streamline placement
// (Jobard & Lefer 1997, "Creating evenly-spaced streamlines of arbitrary
// density", §2: a streamline is integrated "backward and forward until either
// it goes too close from another streamlines or it leaves the 2D domain";
// §2.1: d_test, the distance below which "the integration of the streamline
// will be stopped in the current direction", 0.5 d_sep) plus the ones a mesh
// tracer adds: the step budget, the usable region's edge (a K = 0 line), a
// direction field that fades below the support threshold, a closed loop, and
// a seed where no direction exists. Jobard & Lefer keep every streamline;
// the stub rule — a curve shorter than 2 × Spacing is dropped — is Mite's own
// (EvenlySpacedNet.Options.MinCurveLength), and is therefore named in the
// message whenever it is what removed the curves (Nielsen 1994, heuristic 9:
// "precisely indicate the problem, and constructively suggest a solution";
// Shneiderman 1982: specific, constructive).
using System;
using Mite.Core.Geometry;

namespace Mite.Core.Gridshells;

/// <summary>Why one end of a traced curve stopped.</summary>
public enum TraceEnd
{
    /// <summary>Not recorded.</summary>
    None = 0,
    /// <summary>The step budget (MaxSteps) ran out: the curve is cut short.</summary>
    StepLimit,
    /// <summary>The trace left the mesh across its border.</summary>
    MeshBorder,
    /// <summary>The trace left the usable region (the mask: a K = 0 line, a masked band).</summary>
    RegionBorder,
    /// <summary>The direction field faded below the support threshold (an umbilic, a flat spot, a region corner).</summary>
    FieldVanished,
    /// <summary>The trace came within the stop distance of a curve already placed.</summary>
    Neighbour,
    /// <summary>The curve closed on itself.</summary>
    Closed,
    /// <summary>The trace stalled (a projected step shorter than a tenth of a step).</summary>
    Stalled,
    /// <summary>No direction at the start point: the field is undefined there, or the start point is off the mesh.</summary>
    NoStart,
}

/// <summary>
/// Counts of how the curves of one family ended and which were dropped,
/// filled by the tracers (<see cref="EvenlySpacedNet.Options.Census"/>,
/// <see cref="GeodesicCurves.Options.Census"/>, <see cref="AsymptoticCurves.Options.Census"/>)
/// and read by <c>InputAdvice.Tracing</c>.
/// </summary>
public sealed class TraceCensus
{
    /// <summary>Number of <see cref="TraceEnd"/> values.</summary>
    public const int EndKinds = 9;

    /// <summary>Curves traced (kept or dropped).</summary>
    public int Traced { get; private set; }
    /// <summary>Curves kept.</summary>
    public int Accepted { get; private set; }
    /// <summary>Curves dropped as shorter than <see cref="MinLength"/> (or with fewer than three points).</summary>
    public int Discarded { get; private set; }
    /// <summary>The length a curve must reach to be kept (2 × Spacing unless set); 0 when no rule applied.</summary>
    public double MinLength { get; set; }
    /// <summary>Length of the longest dropped curve and how its two ends stopped.</summary>
    public double LongestDiscarded { get; private set; }
    public TraceEnd LongestDiscardedStart { get; private set; }
    public TraceEnd LongestDiscardedEnd { get; private set; }
    /// <summary>Length of the longest kept curve.</summary>
    public double LongestAccepted { get; private set; }
    /// <summary>How the ends of the kept curves stopped (two per open curve, one per closed), by <see cref="TraceEnd"/>.</summary>
    public int[] AcceptedEnds { get; } = new int[EndKinds];
    /// <summary>How the ends of the dropped curves stopped, by <see cref="TraceEnd"/>.</summary>
    public int[] DiscardedEnds { get; } = new int[EndKinds];
    /// <summary>Kept curves with at least one end at the step limit (cut short).</summary>
    public int StepLimited { get; private set; }
    /// <summary>Dropped curves with at least one end at the step limit.</summary>
    public int StepLimitedDiscarded { get; private set; }
    /// <summary>Seeds at which no curve could start (<see cref="TraceEnd.NoStart"/> on the first step).</summary>
    public int NoStart { get; private set; }
    /// <summary>Seeds skipped because they lie outside the usable region.</summary>
    public int OutsideRegion { get; set; }
    /// <summary>
    /// Geodesic seeds whose requested direction lay along the surface normal,
    /// so the start tangent was chosen arbitrarily; <see cref="WorstNormalAngle"/>
    /// is the smallest angle (degrees) between a requested direction and the normal.
    /// </summary>
    public int ArbitraryStarts { get; private set; }
    public double WorstNormalAngle { get; private set; } = 90.0;

    /// <summary>The step used and the step budget per half-curve, as resolved.</summary>
    public double Step { get; set; }
    public int MaxSteps { get; set; }
    /// <summary>True when the caller set MaxSteps (0 = automatic).</summary>
    public bool MaxStepsGiven { get; set; }
    /// <summary>The automatic step budget for this mesh and step (<see cref="TraceDefaults.ResolveMaxSteps"/>).</summary>
    public int AutoMaxSteps { get; set; }

    public void Reset()
    {
        Traced = Accepted = Discarded = 0;
        MinLength = 0;
        LongestDiscarded = LongestAccepted = 0;
        LongestDiscardedStart = LongestDiscardedEnd = TraceEnd.None;
        Array.Clear(AcceptedEnds, 0, EndKinds);
        Array.Clear(DiscardedEnds, 0, EndKinds);
        StepLimited = StepLimitedDiscarded = NoStart = OutsideRegion = ArbitraryStarts = 0;
        WorstNormalAngle = 90.0;
    }

    /// <summary>Records one traced curve (its polyline length) with the way its two ends stopped.</summary>
    public void Record(Vec3d[] line, bool kept, TraceEnd start, TraceEnd end)
    {
        Traced++;
        double len = 0;
        for (int i = 1; i < line.Length; i++) len += (line[i] - line[i - 1]).Length;
        if (line.Length < 2 || start == TraceEnd.NoStart || end == TraceEnd.NoStart)
        {
            NoStart++;
            if (!kept) { Discarded++; DiscardedEnds[(int)TraceEnd.NoStart]++; }
            else { Accepted++; AcceptedEnds[(int)TraceEnd.NoStart]++; }
            return;
        }
        bool closed = end == TraceEnd.Closed;
        var ends = kept ? AcceptedEnds : DiscardedEnds;
        ends[(int)end]++;
        if (!closed) ends[(int)start]++;
        bool stepLimited = end == TraceEnd.StepLimit || (!closed && start == TraceEnd.StepLimit);
        if (kept)
        {
            Accepted++;
            if (stepLimited) StepLimited++;
            if (len > LongestAccepted) LongestAccepted = len;
        }
        else
        {
            Discarded++;
            if (stepLimited) StepLimitedDiscarded++;
            if (len > LongestDiscarded)
            {
                LongestDiscarded = len;
                LongestDiscardedStart = closed ? end : start;
                LongestDiscardedEnd = end;
            }
        }
    }

    /// <summary>Records a seed whose direction lay within <paramref name="angleDeg"/> of the surface normal.</summary>
    public void RecordArbitraryStart(double angleDeg)
    {
        ArbitraryStarts++;
        if (angleDeg < WorstNormalAngle) WorstNormalAngle = angleDeg;
    }

    /// <summary>Merges another census into this one (e.g. both families of a net).</summary>
    public void Add(TraceCensus other)
    {
        Traced += other.Traced; Accepted += other.Accepted; Discarded += other.Discarded;
        if (other.MinLength > MinLength) MinLength = other.MinLength;
        if (other.LongestDiscarded > LongestDiscarded)
        {
            LongestDiscarded = other.LongestDiscarded;
            LongestDiscardedStart = other.LongestDiscardedStart;
            LongestDiscardedEnd = other.LongestDiscardedEnd;
        }
        if (other.LongestAccepted > LongestAccepted) LongestAccepted = other.LongestAccepted;
        for (int i = 0; i < EndKinds; i++) { AcceptedEnds[i] += other.AcceptedEnds[i]; DiscardedEnds[i] += other.DiscardedEnds[i]; }
        StepLimited += other.StepLimited; StepLimitedDiscarded += other.StepLimitedDiscarded;
        NoStart += other.NoStart; OutsideRegion += other.OutsideRegion;
        ArbitraryStarts += other.ArbitraryStarts;
        if (other.WorstNormalAngle < WorstNormalAngle) WorstNormalAngle = other.WorstNormalAngle;
        if (other.Step > 0) { Step = other.Step; MaxSteps = other.MaxSteps; MaxStepsGiven = other.MaxStepsGiven; AutoMaxSteps = other.AutoMaxSteps; }
    }

    public TraceCensus Clone()
    {
        var c = new TraceCensus();
        c.Add(this);
        c.MinLength = MinLength;
        return c;
    }
}
