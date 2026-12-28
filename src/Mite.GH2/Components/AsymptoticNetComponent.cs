using System;
using System.Collections.Generic;
using System.Linq;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino.Geometry;
using Mite.Core.Curvature;
using Mite.Core.Diagnostics;
using Mite.Core.Geometry;
using Mite.Core.Gridshells;
using Mite.Grasshopper;

namespace Mite.GH2.Components;

[IoId("B1C2D3E4-F5A6-7890-1234-567890ABCDE8")]
public sealed class AsymptoticNetComponent : MiteComponent
{
    private const string Title = "Asymptotic Net";

    public AsymptoticNetComponent()
        : base(Title,
            "Traces both families of asymptotic curves (zero normal curvature) for gridshell design. " +
            "Asymptotic curves only exist where Gaussian curvature is negative; with AutoSpace the " +
            "whole anticlastic region is filled with evenly spaced curves grown from one seed.",
            "Gridshells") { }

    public AsymptoticNetComponent(IReader reader) : base(reader) { }

    protected override string IconName => "AsymptoticNet";

    protected override void AddInputs(InputAdder inputs)
    {
        inputs.AddMesh("Mesh", "M",
            "Input mesh");
        inputs.AddInteger("Seeds", "S",
            "Seed vertex indices (optional with AutoSpace: the first one starts the net)", Access.Twig, requirement: Requirement.MayBeMissing);
        inputs.AddNumber("Step", "St",
            "Integration step (0 = automatic: Spacing / 10, or from the mesh edge length)").Set(0.0);
        inputs.AddInteger("MaxSteps", "N",
            "Maximum steps per curve half (0 = automatic from the mesh size)").Set(0);
        var autoSpace = inputs.AddBoolean("AutoSpace", "A",
            "Fill the anticlastic region with evenly-spaced curves instead of tracing only from seeds");
        autoSpace.Set(true);
        AddModePresets(Title, autoSpace, "AutoSpace");
        inputs.AddNumber("Spacing", "Sp",
            "Target distance between adjacent curves (AutoSpace; 0 = automatic, bounding box / 30)").Set(0.0);
        inputs.AddPoint("SeedPoints", "P",
            "Seed points (nearest vertex is used); may be combined with Seeds", Access.Twig, requirement: Requirement.MayBeMissing);
        inputs.AddInteger("MaxCurves", "Mx",
            "Cap on curves per family (AutoSpace, default 200)").Set(200);
        var continuous = inputs.AddBoolean("Continuous", "Ct",
            "Continuous curves: run to the border even where they come closer than Spacing to a neighbour; only near-coincident traces stop, ending on the neighbour. False stops traces at 0.4 x Spacing for a more even but interrupted layout");
        continuous.Set(true);
        AddModePresets(Title, continuous, "Continuous");
        inputs.AddNumber("MinAngle", "An",
            "Minimum crossing angle between the two families (degrees). Near the K = 0 line the families collapse onto each other; vertices below this angle are left out of the net and of the Anticlastic mask (default 15, 0 = raw K < 0 region)").Set(15.0);
        var layout = inputs.AddInteger("Layout", "Ly",
            "Layout of the family: 0 = evenly spaced fill (curves inserted and stopped to keep the spacing; T-junctions), 1 = web from the border (every curve border to border, seeds every Spacing along the border), 2 = web from the seed cross (seeds along the crossing curve through the seed), 3 = farthest-point fill (each new curve starts in the middle of the widest gap left, Mebarki et al. 2005: no gap wider than 1.6 x Spacing, fewer T-junctions, gaps less uniform than 0). Webs never merge; their spacing away from the seed line is what the surface dictates");
        layout.Set(0);
        AddModePresets(Title, layout, "Layout");
        layout.Presets.Add("Farthest-point fill", "Each new curve starts in the middle of the widest gap left", 3);
        AddGuideInput(inputs, "each family");
    }

    protected override void AddOutputs(OutputAdder outputs)
    {
        outputs.AddCurve("FamilyA", "A",
            "Right-handed asymptotic family (geodesic torsion +√−K)", Access.Twig);
        outputs.AddCurve("FamilyB", "B",
            "Left-handed asymptotic family (geodesic torsion −√−K)", Access.Twig);
        outputs.AddBoolean("Anticlastic", "K",
            "Per input vertex: true where asymptotic directions exist (K < 0)", Access.Twig);
        AddNetOutput(outputs);
    }

    private protected override void Solve(Run run)
    {
        var input = run.Mesh(0);
        if (input == null) return;
        var seedIndices = run.List<int>(1);
        double step = run.Item(2, 0.0);
        int maxSteps = run.Item(3, 0);
        bool autoSpace = run.Item(4, true);
        double spacing = run.Item(5, 0.0);
        var seedPoints = run.List<Point3d>(6);
        int maxCurves = run.Item(7, 200);
        bool continuous = run.Item(8, true);
        double minAngle = run.Item(9, 15.0);
        var layout = Run.Layout(run.Item(10, 0));

        var data = input.Data;
        var proj = new MeshProjection(data);
        var guide = run.Guide(11, proj);
        var seeds = run.Seeds(input, proj, seedIndices, seedPoints);
        var curvature = PrincipalCurvature.Compute(data);
        var field = AsymptoticCurves.ComputeDirections(curvature, data, minAngle);
        run.StopIfCancelled();

        var region = InputAdvice.SaddleRegion(curvature, minAngle, data.BoundingBoxDiagonal());
        run.Report(region);
        if (!field.Exists.Contains(true))
        {
            if (region.Count == 0)
                run.Warning("The mesh has no anticlastic (K < 0) region, so no asymptotic curves exist.");
            run.Access.SetTwig(2, new bool[input.RhinoVertexCount]);
            return;
        }

        List<Vec3d[]> familyA, familyB;
        double netSpacing = 0;
        if (autoSpace)
        {
            int firstSeed = -1;
            foreach (int s in seeds) if (field.Exists[s]) { firstSeed = s; break; }
            if (seeds.Count > 0 && firstSeed < 0)
                run.Remark("No seed lies in the anticlastic region; starting from the region nearest the centroid instead.");

            EvenlySpacedNet.Options Options(double from, double to) => new()
            {
                Spacing = spacing, StepSize = step, MaxSteps = maxSteps, MaxCurves = Math.Max(1, maxCurves),
                Continuous = continuous, Layout = layout, Guide = guide,
                ShouldCancel = run.Cancelled, Progress = run.Progress(from, to)
            };
            var optsA = Options(0.02, 0.5);
            familyA = EvenlySpacedNet.TraceField(data, field.Family1, field.Exists, firstSeed, optsA, field.Family2);
            run.StopIfCancelled();
            run.ReportTracing(optsA, "Family A", proj, field.Exists);
            var optsB = Options(0.5, 1);
            familyB = EvenlySpacedNet.TraceField(data, field.Family2, field.Exists, firstSeed, optsB, field.Family1);
            run.StopIfCancelled();
            run.ReportTracing(optsB, "Family B", proj, field.Exists);
            run.ReportGuide(optsA, "Guide");
            netSpacing = optsA.ResolvedSpacing;
            if (spacing <= 0) run.Remark($"Automatic spacing: {netSpacing:G4}");
        }
        else
        {
            if (guide != null) run.Remark("Guide is used with AutoSpace only.");
            if (seeds.Count == 0)
            {
                run.Warning("Provide Seeds / SeedPoints, or enable AutoSpace.");
                return;
            }
            if (seeds.Count > 100)
                run.Warning($"{seeds.Count} seeds = up to {2 * seeds.Count} traced curves - this can take a long time. " +
                    "For a full, evenly spaced net use AutoSpace with a single seed instead.");

            var opts = new AsymptoticCurves.Options
            {
                StepSize = step, MaxSteps = maxSteps, MinCrossingAngle = minAngle,
                ShouldCancel = run.Cancelled, Progress = run.Progress(0.02, 0.5)
            };
            familyA = AsymptoticCurves.Trace(data, seeds.ToArray(), curvature, false, opts);
            run.StopIfCancelled();
            var censusA = opts.Census.Clone();
            opts.Progress = run.Progress(0.5, 1);
            familyB = AsymptoticCurves.Trace(data, seeds.ToArray(), curvature, true, opts);
            run.StopIfCancelled();
            run.ReportTracing(censusA, "Family A");
            run.ReportTracing(opts.Census, "Family B");
        }

        if (familyA.Count == 0 && familyB.Count == 0 && !run.HasWarning)
            run.Warning("No asymptotic curves traced. Seeds may lie in regions of non-negative Gaussian curvature, " +
                "or the Spacing may be too large for the anticlastic region.");

        run.Access.SetTwig(0, MeshConvert.ToCurves(familyA).ToArray());
        run.Access.SetTwig(1, MeshConvert.ToCurves(familyB).ToArray());
        run.Access.SetTwig(2, Array.ConvertAll(input.TopoOfVertex, t => field.Exists[t]));
        run.Access.SetItem(3, new LathNet(data, familyA, familyB, NetKind.Asymptotic, netSpacing));
    }
}
