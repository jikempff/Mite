using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;
using Mite.Core.Kinetics;

namespace Mite.Grasshopper.Components;

/// <summary>
/// What a whole solved motion asks of a net and which part of it can be used
/// (core <see cref="KineticEnvelope"/>): peak strain and least gap per lath,
/// the turn of every scissor, the paths of the joints and the usable folds.
/// </summary>
public class MotionEnvelopeComponent : MiteComponent
{
    public MotionEnvelopeComponent()
        : base("Motion Envelope", "Envelope",
            "Checks a whole motion solved by Net Kinetics at once: wire its Motion output here. Per lath you get the peak strain over every state and the fold where it occurs, " +
            "and the least clear gap to the next lath of its family — a scissor grid closes until neighbouring laths touch (a flat grid of spacing l and lath size w in the surface at sin θ = w / l). " +
            "Usable lists the folds where every lath stays within MaxStrain and keeps the Clearance: the travel you can really use. " +
            "Also the turn of every scissor (for the joint's hardware), the path of every joint and the box the net sweeps. " +
            "A motion solved with Flatten and Deploy is checked from the press to the deployed net.",
            "Kinetics", "MotionEnvelope") { }

    public override Guid ComponentGuid => new("8E1F5B0C-3D47-4A92-B6E8-2C9A70D41F35");

    protected override void RegisterInputParams(GH_InputParamManager pManager)
    {
        pManager.AddGenericParameter("Motion", "Mo", "A solved motion: Net Kinetics' Motion output", GH_ParamAccess.item);
        pManager.AddIntervalParameter("Range", "Ra", "The folds to check (empty = the whole motion). A press before a deployment lies at −1 … 0", GH_ParamAccess.item);
        pManager.AddNumberParameter("Clearance", "Cl", "Clear gap that laths of one family must keep, in model units (0 = they may touch): room for bolts, tolerances, fingers", GH_ParamAccess.item, 0.0);
        pManager[1].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager pManager)
    {
        pManager.AddNumberParameter("LathUtil", "Ul", "Per lath: peak strain utilization over the motion (A laths first, then B; 1 = MaxStrain) — wire into Lath Preview", GH_ParamAccess.list);
        pManager.AddNumberParameter("UtilFold", "Uf", "Per lath: the fold where that peak occurs — wire one into Kinetic State to see it", GH_ParamAccess.list);
        pManager.AddTextParameter("Governs", "Go", "Per lath: what strains it there — bending kn, bending kg or twist", GH_ParamAccess.list);
        pManager.AddNumberParameter("Gap", "Gp", "Per lath: least clear gap to another lath of its family over the motion, in model units, with the section taken off (negative = they overlap by that much). NaN when there is none to compare; laths that share a joint are not compared", GH_ParamAccess.list);
        pManager.AddNumberParameter("GapFold", "Gf", "Per lath: the fold where that gap occurs", GH_ParamAccess.list);
        pManager.AddIntervalParameter("Usable", "Us", "The folds where every lath is within MaxStrain and keeps Clearance, one domain per stretch (empty = none)", GH_ParamAccess.list);
        pManager.AddBooleanParameter("Ok", "Ok", "True when the whole range is usable", GH_ParamAccess.item);
        pManager.AddIntervalParameter("Angles", "An", "Per joint: smallest to largest scissor angle in degrees, 0 … 180, followed past 90° — its length is the turn the joint must allow", GH_ParamAccess.list);
        pManager.AddCurveParameter("Paths", "Pa", "Per joint: the path it travels (null for a joint that stays where it is)", GH_ParamAccess.list);
        pManager.AddBoxParameter("Box", "Bx", "The box the net's centre lines sweep", GH_ParamAccess.item);
        pManager.AddTextParameter("Report", "R", "Summary of the check", GH_ParamAccess.item);
    }

    protected override void SolveInstance(IGH_DataAccess DA)
    {
        IGH_Goo? goo = null;
        var range = Interval.Unset;
        double clearance = 0;
        if (!DA.GetData(0, ref goo) || goo == null) return;
        bool ranged = DA.GetData(1, ref range) && range.IsValid;
        DA.GetData(2, ref clearance);
        if (goo is not KineticMotionGoo mg || mg.Value == null)
        {
            AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"Motion expects Net Kinetics' Motion output, got {goo.TypeName}.");
            return;
        }
        if (double.IsNaN(clearance) || clearance < 0)
        {
            AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Clearance must be 0 or more.");
            return;
        }
        var motion = mg.Value;
        var net = motion.Net;
        if (ranged && (range.Min < motion.FirstFold - 1e-9 || range.Max > motion.LastFold + 1e-9))
            AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, $"Range {range.Min:0.###} … {range.Max:0.###} goes past the solved run ({motion.FirstFold:0.##} … {motion.LastFold:0.##}): only the solved part is checked.");
        var r = KineticEnvelope.Analyze(motion, new KineticEnvelope.Options
        {
            From = ranged ? range.Min : double.NaN, To = ranged ? range.Max : double.NaN, Clearance = clearance, Cancel = Cancelled,
        });
        if (r.Cancelled)
        {
            AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Cancelled with Esc: nothing is checked.");
            return;
        }

        string Lath(int l) => l < net.CountA ? $"A{l}" : $"B{l - net.CountA}";
        double Finite(double g) => double.IsInfinity(g) ? double.NaN : g;
        var sb = new StringBuilder();
        sb.AppendLine($"Motion Envelope: Fold {r.Folds[0]:0.###} … {r.Folds[r.Folds.Length - 1]:0.###}, {r.Folds.Length} states, {net.Laths.Count} laths");
        int worst = r.WorstLath, tight = r.TightestLath;
        if (motion.Strain == null) sb.AppendLine("The motion carries no section: no strain, and gaps are between centre lines.");
        else if (worst >= 0)
            sb.AppendLine($"Strain: {r.LathUtilization.Count(u => u <= 1)} of {net.Laths.Count} laths within MaxStrain; peak utilization {r.LathUtilization[worst]:0.00} on {Lath(worst)} at Fold {r.LathFold[worst]:0.###}, {Words(r.LathSource[worst])}");
        if (tight >= 0)
            sb.AppendLine($"Gap: least {r.LathGap[tight]:G3} between {Lath(tight)} and {Lath(r.LathGapWith[tight])} at Fold {r.LathGapFold[tight]:0.###}{(r.LathGap[tight] < 0 ? " — they overlap" : "")}");
        else sb.AppendLine("Gap: no two laths of one family to compare");

        var angles = new List<Interval?>(); var paths = new List<Curve?>();
        double turn = 0, least = double.PositiveInfinity;
        for (int v = 0; v < net.Nodes.Length; v++)
        {
            if (!net.IsJoint[v]) continue;
            bool scissor = !double.IsNaN(r.AngleMin[v]);
            angles.Add(scissor ? new Interval(r.AngleMin[v], r.AngleMax[v]) : (Interval?)null);
            if (scissor) { turn = Math.Max(turn, r.AngleMax[v] - r.AngleMin[v]); least = Math.Min(least, Math.Min(r.AngleMin[v], 180 - r.AngleMax[v])); }
            var path = r.Paths[v].Select(MeshConvert.ToRhinoPoint).ToList();
            for (int i = path.Count - 1; i > 0; i--) if (path[i].DistanceTo(path[i - 1]) <= 1e-9 * net.Scale) path.RemoveAt(i);
            paths.Add(path.Count > 1 ? new PolylineCurve(path) : null);
        }
        if (!double.IsInfinity(least)) sb.AppendLine($"Joints: a scissor turns by up to {turn:0.#}°, the sharpest angle is {least:0.#}°");
        var box = new BoundingBox(MeshConvert.ToRhinoPoint(r.BoxMin), MeshConvert.ToRhinoPoint(r.BoxMax));
        sb.AppendLine($"Sweeps {box.Diagonal.X:G4} × {box.Diagonal.Y:G4} × {box.Diagonal.Z:G4} (centre lines)");
        string usable = string.Join(", ", r.Usable.Select(u => $"{u.from:0.###} … {u.to:0.###}"));
        sb.Append(r.AllUsable ? "Usable: the whole range" : r.Usable.Count > 0 ? $"Usable: Fold {usable}" : "Usable: no fold");

        if (!r.AllUsable)
        {
            var why = new List<string>();
            if (worst >= 0 && r.LathUtilization[worst] > 1) why.Add($"{Lath(worst)} reaches {r.LathUtilization[worst]:0.00} × MaxStrain at Fold {r.LathFold[worst]:0.###}");
            if (tight >= 0 && r.LathGap[tight] < clearance) why.Add($"{Lath(tight)} and {Lath(r.LathGapWith[tight])} come to {r.LathGap[tight]:G3} of each other at Fold {r.LathGapFold[tight]:0.###}{(clearance > 0 ? $" (Clearance {clearance:G3})" : "")}");
            AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, $"{string.Join("; ", why)}. {(r.Usable.Count > 0 ? $"Usable: Fold {usable}." : "No fold is usable: take a thinner lath or a wider net.")}");
        }

        DA.SetDataList(0, r.LathUtilization);
        DA.SetDataList(1, r.LathFold);
        DA.SetDataList(2, r.LathSource.Select(Words));
        DA.SetDataList(3, r.LathGap.Select(Finite));
        DA.SetDataList(4, r.LathGapFold);
        DA.SetDataList(5, r.Usable.Select(u => new Interval(u.from, u.to)));
        DA.SetData(6, r.AllUsable);
        DA.SetDataList(7, angles.Select(a => a.HasValue ? new GH_Interval(a.Value) : null));
        DA.SetDataList(8, paths);
        DA.SetData(9, new Box(box));
        DA.SetData(10, sb.ToString());
    }

    private static string Words(KineticStrain.StrainSource s) => s switch
    {
        KineticStrain.StrainSource.NormalCurvature => "bending kn",
        KineticStrain.StrainSource.GeodesicCurvature => "bending kg",
        KineticStrain.StrainSource.Twist => "twist",
        _ => "unstrained",
    };
}
