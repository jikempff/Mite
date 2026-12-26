// Runtime messages of the asymptotic web and its AAG version: why it is empty,
// why it has no cells, how much of the saddle its seed decides, and whether the
// AAG solve ran out of iterations or out of surface. See Gridshells/WebReach.cs
// for the reach and InputAdvice.cs for the sources on message wording.
//
// The rule behind the reach message: "The designer can only pick a starting
// point, but cannot alter their path" (Schling, Hitrec, Schikore & Barthel
// 2017, §3.3). The start is therefore the one thing the message can offer.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Mite.Core.Curvature;
using Mite.Core.Geometry;
using Mite.Core.Gridshells;

namespace Mite.Core.Diagnostics;

public static partial class InputAdvice
{
    /// <summary>Below this share of the saddle a web counts as leaving a part of the surface without a net.</summary>
    public const double ReachComplete = 0.9;

    /// <summary>A better seed is named when it reaches at least this much more of the saddle.</summary>
    public const double ReachGain = 0.1;

    /// <summary>
    /// The AAG solve is settled after this many iterations where the surface
    /// carries such a web (catenoid, Enneper 3, ruled patch, monkey saddle: the
    /// errors at 8 and at 16 agree within 0.1°). Where it does not (saddle,
    /// classical Enneper) the errors wander and stay above 1° up to 64.
    /// </summary>
    public const int AagSettled = 8;

    /// <summary>A point as a Grasshopper panel reads it: {x, y, z} with decimal points in every culture.</summary>
    public static string PointText(Vec3d p)
    {
        string N(double v)
        {
            double r = Math.Abs(v) < 1e-9 ? 0 : RoundSignificant(v, 4);
            return r.ToString("0.##########", CultureInfo.InvariantCulture);
        }
        return $"{{{N(p.X)}, {N(p.Y)}, {N(p.Z)}}}";
    }

    private static string Percent(double share) => $"{Math.Round(100 * share)} %";

    /// <summary>
    /// What stands between the user and a full asymptotic web: a seed without
    /// asymptotic directions, a Spacing longer than the seed curves, a seed
    /// whose curves miss a part of the saddle, a seed Mite moved, curves cut at
    /// the step budget. Empty for a complete web.
    /// </summary>
    /// <param name="web">The web as built.</param>
    /// <param name="reach">Its reach (<see cref="WebReach.Measure"/>); null skips the advice on the seed.</param>
    /// <param name="minCrossingAngle">The web's own threshold (<see cref="AsymptoticWeb.Options.MinCrossingAngle"/>).</param>
    public static List<Advice> Web(MeshData mesh, PrincipalCurvature.Result curvature, AsymptoticWeb.Result web,
        WebReach.Result? reach, double minCrossingAngle = 10.0)
    {
        var list = new List<Advice>();
        if (web.RotationalWeb) return list;
        bool best = reach != null && reach.BestVertex >= 0;
        string bestText = best
            ? $"{PointText(reach!.BestSeed)}{(reach.BestIsFlatPoint ? " (a flat point, where several laths meet)" : "")}, from where the web reaches {Percent(reach.BestShare)} of the saddle-shaped part"
            : "";

        if (web.SeedCurves.Count == 0)
        {
            var region = SaddleRegion(curvature, 0, mesh.BoundingBoxDiagonal());
            if (region.Any(a => a.Level == AdviceLevel.Warning)) return region;
            var exists = AsymptoticCurves.ComputeDirections(curvature, mesh, minCrossingAngle).Exists;
            double near = double.MaxValue;
            for (int i = 0; i < exists.Length; i++)
                if (exists[i]) near = Math.Min(near, (mesh.Vertices[i] - web.Seed).Length);
            if (near == double.MaxValue)
            {
                list.Add(new Advice("web-crossings-too-flat", AdviceLevel.Warning,
                    $"No web: everywhere on the saddle-shaped part the two asymptotic families cross at less than {Format(minCrossingAngle)}°, " +
                    "too flat for a joint. Make the saddle stronger, so that the surface bends up as much as it bends down.",
                    CountSaddle(curvature, minCrossingAngle).MaxCrossing, minCrossingAngle));
                return list;
            }
            int v = web.SeedVertex;
            string why = "";
            if (v >= 0 && v < curvature.K1.Length)
            {
                double k1 = curvature.K1[v], k2 = curvature.K2[v];
                why = k1 * k2 < 0
                    ? $"there the two asymptotic families cross at {Format(AsymptoticCrossingAngle(k1, k2))}°, under the {Format(minCrossingAngle)}° a joint needs"
                    : $"there the surface does not bend both ways (k1 = {Format(k1)}, k2 = {Format(k2)}) and has no asymptotic directions";
            }
            list.Add(new Advice("web-seed-outside-saddle", AdviceLevel.Warning,
                $"No web: the seed is at {PointText(web.Seed)}, and {why}. The nearest point where a web can start is {Format(near)} away. " +
                (best ? $"Set Seed to {bestText}." : "Move Seed onto the saddle-shaped part."),
                near, 0, best ? reach!.BestShare : double.NaN));
            return list;
        }

        if (web.SeedMoved)
            list.Add(new Advice("web-seed-moved", AdviceLevel.Remark,
                $"No Seed is given and the middle of the mesh has no asymptotic directions, so the web starts at {PointText(web.Seed)}, the nearest point that has them."));

        bool better = best && !double.IsNaN(reach!.Share) && reach.BestShare - reach.Share >= ReachGain;
        bool noCells = web.Quads.Count == 0;
        if (noCells)
        {
            // the seed curve with the shorter longest half limits the web: rays k and k + 2 share a curve
            double even = 0, odd = 0;
            for (int k = 0; k < web.RayEnds.Count; k++)
                if (k % 2 == 0) even = Math.Max(even, web.RayEnds[k].Length); else odd = Math.Max(odd, web.RayEnds[k].Length);
            double run = Math.Min(even, odd);
            double edge = new MeshProjection(mesh).AverageEdgeLength;
            double three = RoundDown(run / 3);
            string text = $"The web has {(web.Nodes.Count == 1 ? "one node" : web.Nodes.Count + " nodes")} and no cells: ";
            if (run < web.Spacing)
                text += $"one of the two curves through the seed runs only {Format(run)} from it, less than one Spacing ({Format(web.Spacing)}). ";
            else
                text += $"no four curves close at Spacing {Format(web.Spacing)}. ";
            double suggested = double.NaN;
            if (run < web.Spacing && three < edge)
                text += better ? $"Move Seed to {bestText}." : "Move Seed further inside the saddle-shaped part.";
            else
            {
                suggested = run < web.Spacing ? three : RoundDown(0.5 * web.Spacing);
                text += $"Lower Spacing to {Format(suggested)} or less" + (run < web.Spacing ? " for three nodes on that curve" : "") +
                        (better ? $", and move Seed to {bestText}." : ".");
            }
            list.Add(new Advice("web-no-cells", AdviceLevel.Warning, text, run, web.Spacing, suggested));
        }
        else if (reach != null && reach.Share < ReachComplete)
        {
            string text = $"The web reaches about {Percent(reach.Share)} of the saddle-shaped part. The rest gets laths of one family or none, at any Spacing: " +
                "a lath is drawn only where it crosses one of the two curves through the seed. ";
            text += better
                ? $"Set Seed to {bestText}."
                : $"No other seed reaches clearly more ({Percent(reach.BestShare)} at best), so covering all of it takes a second web or a trimmed surface.";
            list.Add(new Advice("web-reach", better && reach.Share < 0.5 ? AdviceLevel.Warning : AdviceLevel.Remark,
                text, reach.Share, ReachComplete, reach.BestShare));
        }

        int cut = web.CurveEnds[(int)TraceEnd.StepLimit] + web.RayEnds.Count(r => r.End == TraceEnd.StepLimit);
        if (cut > 0)
            list.Add(new Advice("web-cut-by-step-limit", AdviceLevel.Remark,
                $"{cut} lath ends stop at the step limit, not at a border: these curves wind round the surface or the limit was set low.", cut));
        return list;
    }

    /// <summary>The reach and the lath ends as one line of the component's Report.</summary>
    public static string ReachLine(AsymptoticWeb.Result web, WebReach.Result reach)
    {
        var ends = new int[TraceCensus.EndKinds];
        for (int i = 0; i < ends.Length; i++) ends[i] = web.CurveEnds[i] + web.RayEnds.Count(r => (int)r.End == i);
        var parts = Enumerable.Range(0, ends.Length).Where(i => ends[i] > 0).OrderByDescending(i => ends[i])
            .Select(i => $"{ends[i]} at {EndName((TraceEnd)i)}");
        return $"reach: {Percent(reach.Share)} of the saddle-shaped part (best seed {PointText(reach.BestSeed)}: {Percent(reach.BestShare)}) · curve ends: {string.Join(", ", parts)}";
    }

    /// <summary>
    /// Why an AAG web is not one: no cells to optimise, too few iterations, or
    /// a surface that carries none. Null when all errors are at most 1°.
    /// </summary>
    /// <param name="geodesic">Geodesic error after the solve (degrees).</param>
    /// <param name="star">Star planarity error (degrees).</param>
    /// <param name="asymptotic">Asymptotic error at the midpoints of a tri-hex web (degrees; 0 for a node web).</param>
    /// <param name="iterations">Iterations run.</param>
    /// <param name="angle">Target crossing angle (0 = free).</param>
    /// <param name="cells">Cells of the web.</param>
    public static Advice? Aag(double geodesic, double star, double asymptotic, int iterations, double angle, int cells)
    {
        if (cells == 0)
            return new Advice("aag-no-cells", AdviceLevel.Remark, "AAG was skipped: it adjusts the cells of the web, and this web has none.", 0);
        double worst = Math.Max(geodesic, Math.Max(star, asymptotic));
        if (!(worst > 1)) return null;
        string measured = $"after {iterations} iterations the web is still {Format(worst)}° off " +
            (worst == geodesic ? "geodesic diagonals" : worst == star ? "planar joints" : "asymptotic laths at the midpoints");
        if (iterations < AagSettled)
            return new Advice("aag-few-iterations", AdviceLevel.Warning,
                $"Not an AAG web yet: {measured}. The solve needs about {AagSettled} iterations to settle: set Iterations to 16.",
                worst, 1, 16);
        return new Advice("aag-none-nearby", AdviceLevel.Warning, angle > 0
            ? $"No AAG web with {angle:0.#}° crossings exists near this surface: {measured}. A constant angle needs k1/k2 = −{Math.Tan(angle * Math.PI / 360):0.###}² everywhere. " +
              "Set Angle to 0, or lower Proximity to let the surface change more."
            : $"The surface carries no AAG web close to it: {measured}, and more iterations do not help. " +
              "Try the other Diagonal, lower Proximity to let the surface change more, or start from a surface of revolution.",
            worst, 1);
    }
}
