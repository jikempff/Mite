using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters.Standard;
using Rhino.Geometry;
using Mite.Core;
using Mite.Core.Diagnostics;
using Mite.Core.Fabrication;
using Mite.Core.Geometry;
using Mite.Core.Gridshells;
using Mite.Grasshopper;

namespace Mite.GH2;

/// <summary>
/// One iteration of a Mite component: reading inputs, messages, progress and
/// cancellation. Belongs to one thread and is dropped after the iteration.
/// </summary>
internal sealed class Run
{
    private readonly Component _component;
    private readonly HashSet<string> _said = new();

    public Run(Component component, IDataAccess access)
    {
        _component = component;
        Access = access;
        Token = access.Solution.Token;
    }

    public IDataAccess Access { get; }
    public CancellationToken Token { get; }

    // ---- cancellation and progress ----------------------------------------

    /// <summary>For the core solvers' ShouldCancel option.</summary>
    public bool Cancelled() => Token.IsCancellationRequested;

    /// <summary>
    /// Leaves the iteration when the solution was cancelled. The core solvers
    /// return a partial result then; a cancelled Grasshopper 2 solution is
    /// solved again, so the partial result is dropped, never shown.
    /// </summary>
    public void StopIfCancelled() => Token.ThrowIfCancellationRequested();

    /// <summary>A progress handler for one stage, covering [from, to] of this iteration.</summary>
    public ProgressHandler Progress(double from = 0, double to = 1)
    {
        int shown = -1;
        return (f, _) =>
        {
            int percent = (int)(100 * (from + (to - from) * Math.Max(0, Math.Min(1, f))));
            if (percent == shown) return;
            shown = percent;
            Access.SetProgress(percent);
        };
    }

    // ---- messages (each once per iteration) -------------------------------

    /// <summary>True when any warning or error was reported.</summary>
    public bool HasWarning { get; private set; }

    public void Remark(string text)
    {
        if (_said.Add(text)) Access.AddRemark(text, "");
    }

    public void Warning(string text)
    {
        HasWarning = true;
        if (_said.Add(text)) Access.AddWarning(text, "");
    }

    public void Error(string text)
    {
        HasWarning = true;
        if (_said.Add(text)) Access.AddError(text, "");
    }

    public void Report(Advice? advice)
    {
        if (advice == null) return;
        if (advice.Level == AdviceLevel.Error) Error(advice.Message);
        else if (advice.Level == AdviceLevel.Warning) Warning(advice.Message);
        else Remark(advice.Message);
    }

    public void Report(IEnumerable<Advice> advice)
    {
        foreach (var a in advice) Report(a);
    }

    // ---- plain inputs ------------------------------------------------------

    /// <summary>The value of an item input, or <paramref name="fallback"/> when it is null.</summary>
    public T Item<T>(int index, T fallback) => Access.GetItem(index, out T value) ? value : fallback;

    /// <summary>The non-null values of a twig input; empty when nothing is there.</summary>
    public List<T> List<T>(int index) =>
        Access.GetTwig(index, out Twig<T> twig) && twig != null ? twig.NonNullItems.ToList() : new List<T>();

    /// <summary>
    /// A curve input as a Rhino curve, or null. Grasshopper 2 keeps lines,
    /// arcs and polylines as their own types on a curve wire.
    /// </summary>
    public Curve? Curve(int index) =>
        Access.GetIPear(index, out IPear pear) && pear?.Item != null ? CurveBroker.ToRhinoCurve(pear.Item) : null;

    /// <summary>The curves of a twig input; a null stays in the list as null, so results keep matching their inputs.</summary>
    public List<Curve?> Curves(int index)
    {
        var curves = new List<Curve?>();
        if (Access.GetITwig(index, out ITwig twig) && twig != null)
            for (int i = 0; i < twig.LeafCount; i++)
                curves.Add(twig.NullAt(i) ? null : CurveBroker.ToRhinoCurve(twig.ItemAt(i)));
        return curves;
    }

    /// <summary>True when the input has a wire (values set on the input itself do not count).</summary>
    public bool IsWired(int index) => _component.Parameters.Input(index).Inputs.Count > 0;

    // ---- mesh, net, curves -------------------------------------------------

    /// <summary>Reads and welds the mesh at the given input, with the intake diagnostics; null when unusable.</summary>
    public MeshInput? Mesh(int index, bool keepQuads = false) => Mesh(index, out _, keepQuads);

    /// <inheritdoc cref="Mesh(int, bool)"/>
    /// <param name="copy">This iteration's own copy of the input mesh.</param>
    public MeshInput? Mesh(int index, out Mesh? copy, bool keepQuads = false)
    {
        copy = null;
        if (!Access.GetItem(index, out Mesh mesh) || mesh == null) return null;
        // The item is shared with every other component on the wire, and Rhino
        // builds the topology the welding reads on first use: work on a copy.
        copy = mesh.DuplicateMesh();
        var input = MeshConvert.Load(copy, keepQuads);
        if (input == null)
        {
            Error("The mesh has no faces.");
            return null;
        }
        if (input.Welded)
            Remark($"Welded {input.RhinoVertexCount - input.Data.VertexCount} coincident vertices " +
                   "(seams / duplicate vertices) so the algorithms see one connected surface.");
        Report(InputAdvice.MeshIntake(MeshCleanup.Inspect(input.Data), input.Data.FaceCount));
        return input;
    }

    /// <summary>The net at the given input, or null.</summary>
    public LathNet? Net(int index) => Access.GetItem(index, out LathNet net) ? net : null;

    /// <summary>The mesh input when given, else the net's surface.</summary>
    public MeshInput? MeshOrNet(int index, LathNet? net)
    {
        var input = Mesh(index);
        if (input != null) return input;
        if (net?.Surface != null) return MeshConvert.FromData(net.Surface);
        if (!HasWarning)
            Warning(net != null ? "The Net carries no surface: wire a Mesh." : "Wire a Mesh, or a Mite Net that carries its surface.");
        return null;
    }

    /// <summary>The curves of the input when there are any, else the net's laths (A then B) as exact polylines; empty after a warning.</summary>
    public List<Curve?> CurvesOrNet(int index, LathNet? net, out bool fromNet)
    {
        var curves = Curves(index);
        fromNet = curves.Count == 0 && net != null;
        if (fromNet)
            foreach (var lath in net!.Laths()) curves.Add(MeshConvert.ToPolylineCurve(lath));
        if (curves.Count == 0) Warning("Wire the curves, or a Mite Net.");
        return curves;
    }

    /// <summary>
    /// The net's profile for global lath <paramref name="lath"/> when the net
    /// carries one and none of the given section inputs is wired; else null.
    /// </summary>
    public LathProfile? NetProfile(LathNet? net, int lath, params int[] sectionInputs)
    {
        if (net?.ProfileA == null || sectionInputs.Any(IsWired)) return null;
        return lath < net.LathCount ? net.ProfileOf(lath) : net.ProfileA;
    }

    // ---- seeds and guide ---------------------------------------------------

    /// <summary>Vertex-index seeds (of the input mesh) and point seeds as unique welded vertex indices.</summary>
    public List<int> Seeds(MeshInput input, MeshProjection proj, IReadOnlyList<int> indices, IReadOnlyList<Point3d> points)
    {
        var seeds = new List<int>();
        var seen = new HashSet<int>();
        var outOfRange = new List<int>();
        foreach (int s in indices)
        {
            int t = input.ToTopo(s);
            if (t < 0) outOfRange.Add(s);
            else if (seen.Add(t)) seeds.Add(t);
        }
        for (int i = 0; i < points.Count; i++)
        {
            var p = MeshConvert.ToVec3d(points[i]);
            int t = proj.NearestVertexGlobal(p);
            if (t < 0) continue;
            var hit = proj.ClosestPoint(p, t);
            Report(InputAdvice.SeedPoint(i, (hit.Point - p).Length, proj.AverageEdgeLength, proj.Mesh.BoundingBoxDiagonal()));
            if (seen.Add(t)) seeds.Add(t);
        }
        Report(InputAdvice.SeedIndices(outOfRange, input.RhinoVertexCount));
        return seeds;
    }

    /// <summary>The Guide input as a polyline for the core (null when unset).</summary>
    public Vec3d[]? Guide(int index, MeshProjection proj)
    {
        var guide = Curve(index);
        if (guide == null) return null;
        var line = CurveSample.ToPolyline(guide, Sampling(0, proj));
        if (line == null || line.Length < 2)
        {
            Remark("Guide curve could not be sampled; using Layout instead.");
            return null;
        }
        double length = 0;
        for (int i = 1; i < line.Length; i++) length += (line[i] - line[i - 1]).Length;
        return length < 1e-9 * proj.AverageEdgeLength ? null : line;
    }

    public void ReportGuide(EvenlySpacedNet.Options opts, string family)
    {
        if (opts.Guide == null) return;
        if (opts.GuideNodes.Count == 0)
            Warning($"{family}: the guide is shorter than Spacing or lies outside the usable region; no node could be placed.");
        else
            Remark($"{family}: {opts.GuideNodes.Count} node(s) along the guide, {opts.ResolvedSpacing:G4} apart.");
    }

    // ---- tracing -----------------------------------------------------------

    /// <summary>The Layout input: 0 fill, 1 border web, 2 cross web, 3 farthest-point fill.</summary>
    public static NetLayout Layout(int layout) =>
        layout == 1 ? NetLayout.WebBorder : layout == 2 ? NetLayout.WebCross : layout == 3 ? NetLayout.FillFarthest : NetLayout.Fill;

    /// <summary>Says where the evenly-spaced tracer stopped early, and checks Spacing and Step against the mesh.</summary>
    public void ReportTracing(EvenlySpacedNet.Options opts, string what, MeshProjection proj, bool[] region)
    {
        if (opts.Layout == NetLayout.FillFarthest && opts.RejectedSeeds > 0)
            Remark($"{what}: {opts.RejectedSeeds} farthest-point seed(s) could not grow a curve of the minimum length (2 x Spacing); those gaps stay open, up to {opts.LargestGap:G3} wide.");
        if (opts.ReachedMaxCurves)
            Warning($"{what}: stopped at the MaxCurves cap ({opts.MaxCurves}); increase MaxCurves or Spacing for full coverage.");
        Report(InputAdvice.Spacing(opts.ResolvedSpacing, opts.Spacing > 0, opts.ResolvedStepSize, opts.StepSize > 0,
            proj.AverageEdgeLength, InputAdvice.RegionSize(proj.Mesh, region)));
        ReportTracing(opts.Census, what, opts.ResolvedSpacing);
    }

    /// <summary>Says why a family came out empty or cut short, from the tracer's census.</summary>
    public void ReportTracing(TraceCensus? census, string what, double spacing = 0) =>
        Report(InputAdvice.Tracing(census ?? new TraceCensus(), what, spacing));

    /// <summary>Chord tolerance for sampling curves onto a mesh (0 = automatic, 2% of the average edge length).</summary>
    public static double Sampling(double sampling, MeshProjection proj) =>
        sampling > 0 ? sampling : Math.Max(0.02 * proj.AverageEdgeLength, 1e-9);

    // ---- sections and units ------------------------------------------------

    /// <summary>Metres per model unit, from the document being solved.</summary>
    public double ModelToMeters()
    {
        // GetUnitScaling gives model units per base unit
        if (!Access.GetUnitScaling(Rhino.UnitSystem.Meters, out double perMetre)) return 1.0;
        return perMetre > 0 && !double.IsNaN(perMetre) && !double.IsInfinity(perMetre) ? 1.0 / perMetre : 1.0;
    }

    /// <summary>Checks a lath section against the lengths of its laths, so unit slips are named.</summary>
    public void CheckSection(double width, double thickness, IEnumerable<Curve?> curves)
    {
        var lengths = new List<double>();
        foreach (var c in curves) if (c != null && c.IsValid) lengths.Add(c.GetLength());
        string unit = Access.GetUnitSystem(out var system) && system != null ? system.ToString() : "model units";
        Report(InputAdvice.SectionScale(width, thickness, lengths, ModelToMeters(), unit));
    }

    /// <summary>The profile of the Shape / Section inputs; null after an error (Grasshopper 1: SectionInput.TryBuild).</summary>
    public LathProfile? Profile(int shape, Curve? section, double width, double thickness, bool upright, double offset, double scale, int curveCount)
    {
        if (shape == 1)
        {
            if (upright) Remark("Round sections have no upright/flat distinction; Upright is ignored.");
            return LathProfile.Round(width * scale, 24, offset * scale);
        }
        if (shape != 2) return new LathProfile(width * scale, thickness * scale, upright, offset * scale);

        if (section == null || !section.IsClosed || !section.TryGetPlane(out Plane plane))
        {
            Error("Shape 2 needs a closed planar Section curve.");
            return null;
        }
        var polygon = section.ToPolyline(0, 0, 0.05, 0.0, 0.0, Math.Max(1e-6, 0.01 * section.GetLength()), 0.0, 0.0, true)?.ToPolyline();
        if (polygon == null || polygon.Count < 4)
        {
            Error("Section curve could not be converted to a polygon.");
            return null;
        }
        var points = new List<(double, double)>();
        foreach (var p in polygon)
        {
            plane.ClosestParameter(p, out double x, out double y);
            points.Add((x * scale, y * scale));
        }
        try
        {
            var profile = LathProfile.Custom(points, upright, offset * scale);
            Remark($"Custom section {profile.Width / scale:G4} × {profile.Thickness / scale:G4} (plane X × plane Y) applied to all {curveCount} curves.");
            return profile;
        }
        catch (ArgumentException ex)
        {
            Error(ex.Message);
            return null;
        }
    }

    // ---- outputs -----------------------------------------------------------

    /// <summary>
    /// Per-lath lists as a tree, one branch {iteration; lath} each (empty
    /// lists keep their branch). The iteration in the path keeps the trees of
    /// different iterations apart, which SetTree leaves to the component.
    /// </summary>
    public void SetBranches<T>(int index, IReadOnlyList<T[]> branches)
    {
        var paths = new Path[branches.Count];
        for (int i = 0; i < paths.Length; i++) paths[i] = new Path(Access.Index, i);
        Access.SetTree(index, Garden.TreeFromTwigs(new Paths(paths), branches.Select(b => Garden.TwigFromList(b))));
    }

    /// <summary>Core vectors as Rhino vectors.</summary>
    public void SetVectors(int index, IEnumerable<Vec3d> vectors) =>
        Access.SetTwig(index, vectors.Select(MeshConvert.ToRhinoVector).ToArray());
}
