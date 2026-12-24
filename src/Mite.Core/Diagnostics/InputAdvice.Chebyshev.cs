// What stopped a Chebyshev net, said with the counts that fit.
// The rule behind the fold message is Hazzidakis' formula with geodesic axes
// (see Gridshells/ChebyshevCensus.cs): a quadrant with angle α at the seed can
// enclose α of positive or π − α of negative curvature (Bakelman 1965, quoted
// by Masson & Monasse 2016), and the net folds over itself beyond (Ghys 2011).
using System;
using System.Collections.Generic;
using System.Linq;
using Mite.Core.Gridshells;

namespace Mite.Core.Diagnostics;

public static partial class InputAdvice
{
    /// <summary>Shear angle (degrees) below which a net without MinAngle gets a remark.</summary>
    public const double ChebyshevShearLimit = 20.0;

    /// <summary>
    /// Notes on a finished Chebyshev net: it folds (Warning, with the counts
    /// that fit), it shears below 20° without folding (Remark), it could not
    /// leave the seed (Warning), or one side of the seed is empty (Remark).
    /// </summary>
    public static List<Advice> Chebyshev(ChebyshevNet.Result net, ChebyshevNet.Options options)
    {
        var list = new List<Advice>();
        var c = net.Census;
        if (c == null) return list;
        int total = c.Stops.Length, placed = c.Count(ChebyshevStop.Placed);

        if (c.AxisNodes.Max() == 0)
        {
            double run = c.AxisRun.Max(), suggested = RoundDown(run);
            list.Add(new Advice("chebyshev-no-growth", AdviceLevel.Warning,
                $"The net has no node beside its seed: the surface ends after {Format(run)} at most in the four directions, " +
                $"less than one EdgeLength ({Format(options.EdgeLength)}). " +
                (suggested > 0 ? $"Lower EdgeLength below {Format(suggested)}, or move the seed away from the border." : "Move the seed away from the border."),
                options.EdgeLength, run, suggested));
            return list;
        }

        if (c.AxisNodes.Min() == 0)
        {
            var names = new[] { "+U", "−U", "+V", "−V" };
            var empty = Enumerable.Range(0, 4).Where(k => c.AxisNodes[k] == 0).ToList();
            double run = empty.Max(k => c.AxisRun[k]);
            list.Add(new Advice("chebyshev-side-empty", AdviceLevel.Remark,
                $"The net has no nodes on the {string.Join(", ", empty.Select(k => names[k]))} side of the seed: the surface ends within one EdgeLength " +
                $"({Format(options.EdgeLength)}) there. Move the seed inwards for a net on all four sides.",
                run, options.EdgeLength));
        }

        if (c.FoldedQuadrants > 0)
        {
            int u = c.FirstFold.U, v = c.FirstFold.V;
            double alpha = (u > 0) == (v > 0) ? c.SeedAngle : Math.PI - c.SeedAngle;
            double budget = c.FoldCloses ? alpha : Math.PI - alpha;
            string sign = c.FoldCloses ? "positive" : "negative";
            string where = c.FoldedQuadrants == 1 ? "one quadrant" : c.FoldedQuadrants == 4 ? "all four quadrants" : $"{c.FoldedQuadrants} of the four quadrants";
            string fit = c.FitU > 0 && c.FitV > 0
                ? $"CountU {c.FitU} and CountV {c.FitV} fit whole; or move the seed, or "
                : "Move the seed, or ";
            list.Add(new Advice("chebyshev-folds", AdviceLevel.Warning,
                $"The net stops in {where} because it would fold over itself: at node ({u}, {v}) from the seed the cells have " +
                $"{(c.FoldCloses ? "closed to 0°" : "opened to 180°")}. A quadrant that starts at {alpha * 180 / Math.PI:0.#}° can enclose only {Format(budget)} rad of {sign} " +
                $"curvature (Hazzidakis), and this surface has more. {placed} of {total} nodes were placed. " + fit +
                (options.MinAngle > 0 ? "lower the counts." : "set MinAngle (20–30°) to stop while the laths still cross."),
                total - placed, budget, Math.Min(c.FitU, c.FitV)));
        }
        else if (options.MinAngle <= 0)
        {
            double worst = 180.0;
            foreach (double w in net.ShearAngles)
                if (!double.IsNaN(w)) worst = Math.Min(worst, Math.Min(w, Math.PI - w) * 180.0 / Math.PI);
            if (worst < ChebyshevShearLimit)
                list.Add(new Advice("chebyshev-shear", AdviceLevel.Remark,
                    $"The laths cross at only {worst:0.#}° at the sharpest node, away from the seed: the angle falls with the curvature the " +
                    "cells enclose (Hazzidakis). Set MinAngle (20–30°) to stop the net before that, move the seed or lower the counts.",
                    worst, ChebyshevShearLimit, 20.0));
        }
        return list;
    }
}
