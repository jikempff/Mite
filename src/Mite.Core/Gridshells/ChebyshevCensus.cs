// Where a Chebyshev net stopped, and why, node by node.
//
// With the two axes geodesic the angle ω between the families is constant
// along each axis (Ghys 2011, "Sur la coupe des vêtements": the geodesic
// curvature of the coordinate curves is ∂ω/∂v and −∂ω/∂u), so Hazzidakis'
// formula over the rectangle from the seed to a node reads
//   ω(node) = ω(seed) − ∬ K dA.
// A quadrant therefore closes (ω = 0) when it has enclosed as much positive
// curvature as its angle α at the seed, and opens flat (ω = π) when it has
// enclosed π − α of negative curvature. These are Bakelman's (1965) bounds for
// a sector, ∫K⁺ < α and ∫K⁻ < π − α, as quoted by Masson & Monasse 2016
// ("Existence of global Chebyshev nets on surfaces of absolute Gaussian
// curvature less than 2π"). Beyond that line the parametrisation is no longer
// a diffeomorphism: it folds ("plis") or cusps ("fronces") and covers the
// same surface again (Ghys 2011). At a closing cell the two spheres of the
// compass step still meet, so only the cell's orientation shows it; at a cell
// that opens flat the two parents are 2 L apart and the spheres part.
// Closed form used by the tests: on the unit sphere with orthogonal axes ω
// depends on x = uv alone, x ω'' + ω' + sin ω = 0, ω(0) = π/2 (a Painlevé III
// equation), first zero ζ₀ = 1.861591679 (Ghys 2011).
using System;

namespace Mite.Core.Gridshells;

/// <summary>What became of one node of a Chebyshev net.</summary>
public enum ChebyshevStop
{
    /// <summary>The node is on the surface and part of the net.</summary>
    Placed = 0,
    /// <summary>The axis or the compass step reached the mesh border.</summary>
    Border,
    /// <summary>The cell would turn over: its angle has passed 0° or 180° (the curvature enclosed has used up the quadrant's angle).</summary>
    Folded,
    /// <summary>The cell would cross below <see cref="ChebyshevNet.Options.MinAngle"/>.</summary>
    Refused,
    /// <summary>No surface point lies one edge length from both parents, away from the border (an edge longer than the shape's features).</summary>
    NoPoint,
    /// <summary>The axis geodesic closed on itself before its count was reached.</summary>
    AxisClosed,
    /// <summary>Not tried: a neighbour towards the seed is missing.</summary>
    Behind,
}

/// <summary>Per-node endings of a <see cref="ChebyshevNet"/> and what they say about the net; read by <c>InputAdvice.Chebyshev</c>.</summary>
public sealed class ChebyshevCensus
{
    /// <summary>Number of <see cref="ChebyshevStop"/> values.</summary>
    public const int StopKinds = 7;

    internal ChebyshevCensus(int nu, int nv, int originU, int originV, double seedAngle)
    {
        Stops = new ChebyshevStop[nu, nv];
        OriginU = originU; OriginV = originV; SeedAngle = seedAngle;
    }

    /// <summary>What became of every node, indexed [u, v] like the net's points.</summary>
    public ChebyshevStop[,] Stops { get; }
    public int OriginU { get; }
    public int OriginV { get; }
    /// <summary>Angle between the families at the seed in radians: the angle of the (+U, +V) and (−U, −V) quadrants; the other two have π minus it.</summary>
    public double SeedAngle { get; }
    /// <summary>Nodes per <see cref="ChebyshevStop"/>.</summary>
    public int[] Counts { get; } = new int[StopKinds];
    /// <summary>Nodes placed along the four half axes: +U, −U, +V, −V.</summary>
    public int[] AxisNodes { get; } = new int[4];
    /// <summary>Length of the four half-axis geodesics traced: +U, −U, +V, −V (up to twice the length asked for).</summary>
    public double[] AxisRun { get; } = new double[4];
    /// <summary>The folded node nearest the seed, as signed offsets from it; (0, 0) when none folded.</summary>
    public (int U, int V) FirstFold { get; private set; }
    /// <summary>True when that cell closed (angle → 0°, positive curvature), false when it opened flat (→ 180°, negative curvature).</summary>
    public bool FoldCloses { get; private set; }
    /// <summary>Quadrants (0–4) with at least one folded node.</summary>
    public int FoldedQuadrants { get; private set; }
    /// <summary>Counts per side whose whole patch, all four quadrants, was placed: the largest in the proportions asked for.</summary>
    public int FitU { get; private set; }
    public int FitV { get; private set; }

    public int Count(ChebyshevStop stop) => Counts[(int)stop];

    private int _foldQuadrants;

    internal void Fold(int i, int j, bool closes)
    {
        Stops[i, j] = ChebyshevStop.Folded;
        int u = i - OriginU, v = j - OriginV;
        _foldQuadrants |= 1 << ((u > 0 ? 0 : 1) + (v > 0 ? 0 : 2));
        int far = Math.Abs(u) + Math.Abs(v), best = Math.Abs(FirstFold.U) + Math.Abs(FirstFold.V);
        bool nearer = best == 0 || far < best ||
                      (far == best && Math.Abs(Math.Abs(u) - Math.Abs(v)) < Math.Abs(Math.Abs(FirstFold.U) - Math.Abs(FirstFold.V)));
        if (nearer) { FirstFold = (u, v); FoldCloses = closes; }
    }

    internal void Finish()
    {
        int nu = Stops.GetLength(0), nv = Stops.GetLength(1);
        Array.Clear(Counts, 0, StopKinds);
        foreach (var s in Stops) Counts[(int)s]++;
        FoldedQuadrants = 0;
        for (int q = 0; q < 4; q++) if ((_foldQuadrants & (1 << q)) != 0) FoldedQuadrants++;

        // reach = how far in V the rows −a … a are complete on both sides. The
        // best patch keeps the proportions asked for (the larger of the smaller
        // shares of CountU and CountV), then holds the most nodes
        int bestNodes = 0, reach = OriginV; double bestShare = -1;
        for (int a = 0; a <= OriginU; a++)
        {
            foreach (int i in new[] { OriginU - a, OriginU + a })
            {
                int b = 0;
                if (Stops[i, OriginV] != ChebyshevStop.Placed) { reach = -1; break; }
                while (b < reach && Stops[i, OriginV + b + 1] == ChebyshevStop.Placed &&
                       Stops[i, OriginV - b - 1] == ChebyshevStop.Placed) b++;
                reach = b;
            }
            if (reach < 0) break;
            int nodes = (2 * a + 1) * (2 * reach + 1);
            double share = Math.Min(a / (double)OriginU, reach / (double)OriginV);
            if (share > bestShare || (share == bestShare && nodes > bestNodes))
            { bestShare = share; bestNodes = nodes; FitU = a; FitV = reach; }
        }
    }

    /// <summary>One line: nodes placed and, for the rest, how many stopped for which reason.</summary>
    public string Summary()
    {
        int nu = Stops.GetLength(0), nv = Stops.GetLength(1);
        string text = $"Nodes {Count(ChebyshevStop.Placed)} of {nu * nv}";
        void Add(ChebyshevStop s, string what) { if (Count(s) > 0) text += $"; {Count(s)} {what}"; }
        Add(ChebyshevStop.Folded, "where the net would fold over");
        Add(ChebyshevStop.Refused, "refused by MinAngle");
        Add(ChebyshevStop.Border, "past the mesh border");
        Add(ChebyshevStop.NoPoint, "with no surface point one edge from both neighbours");
        Add(ChebyshevStop.AxisClosed, "on an axis that closed on itself");
        Add(ChebyshevStop.Behind, "behind those");
        return text;
    }
}
