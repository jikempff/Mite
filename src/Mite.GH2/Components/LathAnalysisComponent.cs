using System;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino.Geometry;
using Mite.Core.Geometry;
using Mite.Core.Gridshells;
using Mite.Grasshopper;

namespace Mite.GH2.Components;

[IoId("B1C2D3E4-F5A6-7890-1234-567890ABCDEA")]
public sealed class LathAnalysisComponent : MiteComponent
{
    private const string Title = "Lath Analysis";

    public LathAnalysisComponent()
        : base(Title,
            "Checks whether gridshell laths can be physically bent along curves on a mesh. " +
            "Decomposes each curve into geodesic curvature (in-surface bend), normal curvature " +
            "(out-of-surface bend), and geodesic torsion (twist), then compares the resulting " +
            "bending strains of a rectangular strip against an allowable material strain.",
            "Analysis") { }

    public LathAnalysisComponent(IReader reader) : base(reader) { }

    protected override string IconName => "LathAnalysis";

    protected override void AddInputs(InputAdder inputs)
    {
        inputs.AddMesh("Mesh", "M",
            "Mesh the laths lie on", requirement: Requirement.MayBeMissing);
        inputs.AddCurve("Laths", "C",
            "Lath curves on the mesh (e.g. from Asymptotic Net or Geodesic Net)", Access.Twig, requirement: Requirement.MayBeMissing);
        var upright = inputs.AddBoolean("Upright", "U",
            "False: strip lies flat on the surface (geodesic gridshells). " +
            "True: strip stands upright, perpendicular to the surface (asymptotic gridshells).");
        upright.Set(false);
        AddModePresets(Title, upright, "Upright");
        inputs.AddNumber("Width", "W",
            "Strip width, across the curve (default 0.1)").Set(0.1);
        inputs.AddNumber("Thickness", "T",
            "Strip thickness (default 0.01)").Set(0.01);
        inputs.AddNumber("MaxStrain", "E",
            "Allowable bending strain, e.g. sigma/E (default 0.005 ≈ timber; 0.002 steel, 0.008 GFRP)").Set(0.005);
        inputs.AddNumber("Sampling", "S",
            "Chord deviation for curve sampling (0 = automatic from the mesh edge length)").Set(0.0);
        inputs.AddNumber("Window", "Wn",
            "Arc length over which curvature is measured (0 = automatic: twice the mesh edge length). Larger windows smooth out facet-scale spikes").Set(0.0);
        AddSectionInputs(Title, inputs);
        AddNetInput(inputs, "Each family is checked with the net's profile for it unless U / W / T / Shape / Section are wired");
    }

    protected override void AddOutputs(OutputAdder outputs)
    {
        outputs.AddBoolean("Buildable", "B",
            "True if the lath stays within the strain limit (one per input curve)", Access.Twig);
        outputs.AddNumber("MaxUtilization", "U",
            "Peak strain / allowable strain per lath (>1 fails)", Access.Twig);
        outputs.AddNumber("Utilization", "u",
            "Strain utilization per point along each lath", Access.Tree);
        outputs.AddNumber("GeodesicCurvature", "Kg",
            "In-surface bending per point", Access.Tree);
        outputs.AddNumber("NormalCurvature", "Kn",
            "Out-of-surface bending per point (surface normal curvature along the lath; 0 on asymptotic curves)", Access.Tree);
        outputs.AddNumber("GeodesicTorsion", "Tg",
            "Twist rate per point", Access.Tree);
        outputs.AddPoint("Points", "P",
            "Sample points the per-point values refer to", Access.Tree);
    }

    private protected override void Solve(Run run)
    {
        var net = run.Net(10);
        var input = run.MeshOrNet(0, net);
        if (input == null) return;
        var curves = run.CurvesOrNet(1, net, out bool fromNet);
        if (curves.Count == 0) return;
        bool upright = run.Item(2, false);
        double width = run.Item(3, 0.1), thickness = run.Item(4, 0.01), maxStrain = run.Item(5, 0.005);
        double sampling = run.Item(6, 0.0), window = run.Item(7, 0.0);
        int shape = run.Item(8, 0);

        if (width <= 0 || thickness <= 0 || maxStrain <= 0)
        {
            run.Error("Width, Thickness, and MaxStrain must be positive.");
            return;
        }
        run.CheckSection(width, thickness, curves);
        var section = run.Profile(shape, run.Curve(9), width, thickness, upright, 0.0, 1.0, curves.Count);
        if (section == null) return;

        var proj = new MeshProjection(input.Data);
        double chord = Run.Sampling(sampling, proj);

        int n = curves.Count, skipped = 0;
        var buildable = new bool[n];
        var maxUtilization = new double[n];
        double[][] utilization = new double[n][], kg = new double[n][], kn = new double[n][], tg = new double[n][];
        var points = new Point3d[n][];
        var progress = run.Progress();

        for (int c = 0; c < n; c++)
        {
            run.StopIfCancelled();
            var line = curves[c] == null ? null : CurveSample.ToPolyline(curves[c]!, chord);
            if (line == null || line.Length < 2)
            {
                skipped++;
                maxUtilization[c] = double.NaN;
                utilization[c] = kg[c] = kn[c] = tg[c] = Array.Empty<double>();
                points[c] = Array.Empty<Point3d>();
                continue;
            }

            var profile = run.NetProfile(net, fromNet ? c : 0, 2, 3, 4, 8, 9) ?? section.Value;
            var result = LathAnalysis.Analyze(proj, line,
                new LathAnalysis.Options { Profile = profile, MaxStrain = maxStrain, Window = window });
            buildable[c] = result.Buildable;
            maxUtilization[c] = result.MaxUtilization;
            utilization[c] = result.Utilization;
            kg[c] = result.GeodesicCurvature;
            kn[c] = result.NormalCurvature;
            tg[c] = result.GeodesicTorsion;
            points[c] = Array.ConvertAll(line, MeshConvert.ToRhinoPoint);
            progress((c + 1.0) / n, "");
        }

        if (skipped > 0)
            run.Remark($"{skipped} null or degenerate curve(s) reported as not buildable (NaN utilization).");

        run.Access.SetTwig(0, buildable);
        run.Access.SetTwig(1, maxUtilization);
        run.SetBranches(2, utilization);
        run.SetBranches(3, kg);
        run.SetBranches(4, kn);
        run.SetBranches(5, tg);
        run.SetBranches(6, points);
    }
}
