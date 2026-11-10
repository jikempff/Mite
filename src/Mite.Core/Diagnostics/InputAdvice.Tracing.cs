// Runtime messages that name why a family of curves came out empty or cut
// short, from the tracers' own census (Gridshells/TraceCensus.cs) instead of
// a guess.
//
// Sources:
//   Nielsen 1994, "10 usability heuristics for user interface design", #9:
//     error messages "expressed in plain language (no error codes)", that
//     "precisely indicate the problem, and constructively suggest a solution".
//   Shneiderman 1982, "Designing computer system messages" (Commun. ACM
//     25(9)): specific, constructive, positive tone.
//   Neusesser & Sunwall 2023 (NN/g), "Error-message guidelines": precise,
//     constructive, by impact — a message that names the wrong cause is worse
//     than none, which is why the census records what the tracer saw.
//   Jobard & Lefer 1997, "Creating evenly-spaced streamlines of arbitrary
//     density", §2 and §2.1: a streamline is integrated "backward and forward
//     until either it goes too close from another streamlines or it leaves
//     the 2D domain"; d_test = 0.5 d_sep. They keep every streamline; the stub
//     rule (a curve shorter than 2 × Spacing is dropped) is Mite's own and is
//     therefore named whenever it is what removed the curves.
using System;
using System.Collections.Generic;
using Mite.Core.Gridshells;

namespace Mite.Core.Diagnostics;

public static partial class InputAdvice
{
    /// <summary>
    /// Why a family came out empty, as a single curve, or cut short, from the
    /// tracer's census. At most one Warning about the curves plus the remarks
    /// (a direction along the normal). Empty when the family is complete.
    /// </summary>
    /// <param name="census">The census the tracer filled.</param>
    /// <param name="what">The family's name in the message ("Family A", "Geodesics", "Streamlines").</param>
    /// <param name="spacing">The resolved Spacing (0 when the tracer has no stub rule: seeds traced one by one).</param>
    /// <param name="spacingName">The spacing input's name ("Spacing").</param>
    public static List<Advice> Tracing(TraceCensus census, string what, double spacing, string spacingName = "Spacing")
    {
        var list = new List<Advice>();
        if (census == null) return list;
        var c = census;
        double minLen = c.MinLength;
        string stepBudget = $"MaxSteps {c.MaxSteps} × Step {Format(c.Step)} = {Format(c.MaxSteps * c.Step)} per half";
        string autoBudget = c.AutoMaxSteps > 0 ? $"0 (automatic: {c.AutoMaxSteps} steps, three mesh diagonals)" : "0 (automatic)";
        // steps per half that let a curve traced from the border (one half only) reach the stub length
        int needed = c.Step > 0 && minLen > 0 ? (int)Math.Ceiling(minLen / c.Step) : 0;

        if (c.Accepted == 0 && c.Traced > 0)
        {
            if (c.NoStart == c.Traced)
            {
                list.Add(new Advice("trace-no-start", AdviceLevel.Warning,
                    $"{what}: no curve could start. The direction field is undefined at every seed tried ({c.Traced}): " +
                    "the surface is curved evenly there (k1 = k2, an umbilic or a flat spot, where no principal or asymptotic " +
                    "direction exists) or the seed sits off the usable region. Move the seed to a vertex where the two " +
                    "principal curvatures differ, or let the component pick one (Seed −1 / no SeedPoints).",
                    c.Traced));
            }
            else if (c.Discarded == c.Traced && c.LongestDiscarded > 0)
            {
                bool stepLimited = c.LongestDiscardedStart == TraceEnd.StepLimit || c.LongestDiscardedEnd == TraceEnd.StepLimit;
                if (stepLimited && c.MaxStepsGiven)
                {
                    list.Add(new Advice("trace-stubs-step-limit", AdviceLevel.Warning,
                        $"{what}: no curve was kept. Every trace was dropped as shorter than 2 × {spacingName} = {Format(minLen)} " +
                        $"(the stub rule), and the longest ({Format(c.LongestDiscarded)}) stopped at the step limit: {stepBudget}. " +
                        $"Set MaxSteps to {autoBudget} or to at least {needed}, or {spacingName} below {Format(RoundDown(0.5 * c.LongestDiscarded))}.",
                        c.LongestDiscarded, minLen, needed));
                }
                else
                {
                    string ends = Describe(c.LongestDiscardedStart, c.LongestDiscardedEnd);
                    list.Add(new Advice("trace-stubs", AdviceLevel.Warning,
                        $"{what}: no curve was kept. Every trace was dropped as shorter than 2 × {spacingName} = {Format(minLen)} " +
                        $"(the stub rule): the longest {ends} after {Format(c.LongestDiscarded)}. " +
                        $"{Reason(c.LongestDiscardedStart, c.LongestDiscardedEnd, spacingName)} " +
                        $"Lower {spacingName} to {Format(RoundDown(0.5 * c.LongestDiscarded))} or less to keep curves of that length.",
                        c.LongestDiscarded, minLen, RoundDown(0.5 * c.LongestDiscarded)));
                }
            }
        }
        else if (c.Accepted == 0 && c.Traced == 0 && c.OutsideRegion > 0)
        {
            list.Add(new Advice("trace-seeds-outside-region", AdviceLevel.Warning,
                $"{what}: the {(c.OutsideRegion == 1 ? "seed lies" : c.OutsideRegion + " seeds lie")} outside the usable region, " +
                "so nothing was traced. Pick a seed inside it (the Region output marks it), or let the component choose one.",
                c.OutsideRegion));
        }
        else if (c.Accepted > 0)
        {
            if (c.StepLimited > 0 && c.MaxStepsGiven)
            {
                list.Add(new Advice("trace-cut-by-step-limit", AdviceLevel.Warning,
                    $"{what}: {c.StepLimited} of {c.Accepted} curves end at the step limit ({stepBudget}) before reaching " +
                    "the border or a neighbour, so they are cut short. " +
                    $"Set MaxSteps to {autoBudget}, which runs every curve out to the border, onto a neighbour or round the surface.",
                    c.StepLimited, c.MaxSteps, c.AutoMaxSteps));
            }
            else if (c.StepLimited > 0)
            {
                list.Add(new Advice("trace-at-auto-step-limit", AdviceLevel.Remark,
                    $"{what}: {c.StepLimited} of {c.Accepted} curves used up the automatic step budget ({c.MaxSteps} steps of " +
                    $"{Format(c.Step)}, three mesh diagonals) without reaching a border or closing: they wind round the surface " +
                    "(helices, spirals). Set MaxSteps higher if they should go on.",
                    c.StepLimited, c.MaxSteps));
            }
            else if (c.Discarded > 0 && c.StepLimitedDiscarded > 0 && c.MaxStepsGiven)
            {
                list.Add(new Advice("trace-stubs-step-limit", AdviceLevel.Warning,
                    $"{what}: {c.Accepted} curves kept, but {c.Discarded} traces were dropped as shorter than 2 × {spacingName} = " +
                    $"{Format(minLen)} (the stub rule), {(c.StepLimitedDiscarded == c.Discarded ? "all" : c.StepLimitedDiscarded.ToString())} of them " +
                    $"stopped at the step limit ({stepBudget}), so the family is incomplete. " +
                    $"Set MaxSteps to {autoBudget} or to at least {needed}.",
                    c.Discarded, minLen, needed));
            }
            else if (c.Accepted == 1 && c.Discarded > 0 && c.LongestAccepted > 0)
            {
                // the first curve is kept whatever its length, so its length is the
                // run the family has; the candidates beside it mostly end the same way
                var dominant = Dominant(c.DiscardedEnds);
                double suggested = RoundDown(0.5 * c.LongestAccepted);
                list.Add(new Advice("trace-single-curve", AdviceLevel.Warning,
                    $"{what}: only the first curve was kept ({Format(c.LongestAccepted)} long; the first is kept whatever its length). " +
                    $"The {c.Discarded} candidates beside it were dropped as shorter than 2 × {spacingName} = {Format(minLen)} " +
                    $"(the stub rule); most ended at {EndName(dominant)}. {Reason(dominant, dominant, spacingName)} " +
                    $"Lower {spacingName} to {Format(suggested)} or less (half the first curve) for a family.",
                    c.LongestAccepted, minLen, suggested));
            }
        }

        if (c.ArbitraryStarts > 0)
        {
            list.Add(new Advice("direction-along-normal", AdviceLevel.Remark,
                $"{(c.ArbitraryStarts == 1 ? "One seed direction lies" : c.ArbitraryStarts + " seed directions lie")} within " +
                $"{Format(c.WorstNormalAngle)}° of the surface normal, which has no component along the surface: the geodesic " +
                "starts along a tangent chosen by the mesh (the normal crossed with the world Y axis), not by Direction. " +
                "Give a direction along the surface — any vector in the tangent plane, e.g. the chord to a neighbouring vertex.",
                c.WorstNormalAngle, GeodesicCurves.NormalAngleTolerance));
        }
        return list;
    }

    /// <summary>Rounds down to two significant digits (a suggested bound the message must honour).</summary>
    private static double RoundDown(double v)
    {
        if (!(v > 0)) return v;
        double scale = Math.Pow(10, Math.Floor(Math.Log10(v)) - 1);
        return RoundSignificant(Math.Floor(v / scale + 1e-9) * scale, 2);
    }

    /// <summary>The ending most of the dropped curves had.</summary>
    private static TraceEnd Dominant(int[] ends)
    {
        int best = 0;
        for (int i = 1; i < ends.Length; i++) if (ends[i] > ends[best]) best = i;
        return (TraceEnd)best;
    }

    private static string EndName(TraceEnd e) => e switch
    {
        TraceEnd.StepLimit => "the step limit",
        TraceEnd.MeshBorder => "the mesh border",
        TraceEnd.RegionBorder => "the edge of the usable region",
        TraceEnd.FieldVanished => "a vanishing direction field",
        TraceEnd.Neighbour => "a curve already placed",
        TraceEnd.Closed => "its own start",
        TraceEnd.Stalled => "a stall",
        TraceEnd.NoStart => "its start",
        _ => "an unknown end",
    };

    /// <summary>"ran from the mesh border to the mesh border" / "closed on itself" / "ran from … to …".</summary>
    private static string Describe(TraceEnd start, TraceEnd end)
    {
        if (end == TraceEnd.Closed) return "closed on itself";
        if (start == end && start == TraceEnd.StepLimit) return "ran out of steps at both ends";
        if (start == end && start == TraceEnd.MeshBorder) return "ran border to border";
        return $"ran from {EndName(start)} to {EndName(end)}";
    }

    /// <summary>The sentence explaining what the two endings mean for the family.</summary>
    private static string Reason(TraceEnd start, TraceEnd end, string spacingName)
    {
        bool has(TraceEnd e) => start == e || end == e;
        if (has(TraceEnd.RegionBorder) && !has(TraceEnd.MeshBorder))
            return $"The usable region is narrower than two {spacingName}s across this family: widen it (a lower MinAngle keeps more of the saddle) or space the curves closer.";
        if (has(TraceEnd.RegionBorder))
            return $"Between the mesh border and the edge of the usable region the family has less than two {spacingName}s of run.";
        if (has(TraceEnd.MeshBorder))
            return $"The mesh is narrower than two {spacingName}s across this family.";
        if (has(TraceEnd.FieldVanished))
            return "The direction field fades within that distance (an umbilic or a flat zone, where the two principal curvatures are equal and no direction is defined).";
        if (has(TraceEnd.Neighbour))
            return "It ran into a curve already placed before it was two spacings long.";
        if (has(TraceEnd.Stalled))
            return "The trace stalled against the mesh (a step that projects back onto its own start: a crease or a border vertex).";
        return "";
    }
}
