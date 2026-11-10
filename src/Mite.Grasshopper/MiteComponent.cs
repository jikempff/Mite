using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using Grasshopper;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Data;
using Rhino;
using Rhino.Geometry;
using Mite.Core.Diagnostics;
using Mite.Core;
using Mite.Core.Geometry;
using Mite.Core.Fabrication;
using Mite.Core.Gridshells;

namespace Mite.Grasshopper;

/// <summary>
/// Shared plumbing for Mite components: icon loading, welded mesh intake with
/// diagnostics, Esc cancellation, seed resolution, scale-aware sampling and
/// unit conversion.
/// </summary>
public abstract partial class MiteComponent : GH_Component
{
    private readonly string _iconResource;

    protected MiteComponent(string name, string nickname, string description, string subCategory, string iconResource)
        : base(name, nickname, description, "Mite", subCategory)
    {
        _iconResource = iconResource;
        _modeKey = name;
        HidePreviewsBehindNet();
    }

    /// <summary>
    /// On a component with a <c>Net</c> output the plain curve outputs (A, B, G,
    /// Cu, Cv) and the marked lath ends (Mite Net's El, Ef) start with their
    /// preview off: the Mite Net preview draws the same curves in the palette's
    /// family colours and the same ends as squares and crosses, which
    /// Grasshopper's own red would otherwise cover. New instances only — a saved
    /// definition keeps each output's own Preview setting; right-click an output
    /// › Preview shows it again, and hiding the Net output shows the plain
    /// geometry alone.
    /// </summary>
    private void HidePreviewsBehindNet()
    {
        if (!Params.Output.OfType<MiteNetParameter>().Any()) return;
        foreach (var p in Params.Output)
        {
            if (p.Access != GH_ParamAccess.list || !HiddenBehindNet.Contains(p.NickName)) continue;
            if (p is Param_Curve c) c.Hidden = true;
            else if (p is Param_Point pt) pt.Hidden = true;
        }
    }

    /// <summary>Nicknames of the curve outputs (and Mite Net's marked-end point outputs) the Net output previews in colour.</summary>
    internal static readonly string[] HiddenBehindNet = { "A", "B", "G", "Cu", "Cv", "El", "Ef" };

    protected override Bitmap? Icon
    {
        get
        {
            var stream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("Mite.Grasshopper.Resources." + _iconResource + ".png");
            return stream != null ? new Bitmap(stream) : null;
        }
    }

    /// <summary>True while the user holds Esc (the core solvers poll this between curves / iterations).</summary>
    protected static bool Cancelled() => GH_Document.IsEscapeKeyDown();

    // ---- progress in the Message line ------------------------------------
    //
    // A solve runs on the UI thread, so nothing repaints by itself until it
    // ends. The core solvers report their progress between units of work;
    // the handler below writes it into the component's Message ("tracing A
    // 42 %") and paints the canvas at once with Instances.RedrawCanvas(),
    // which "immediately invalidates and paints the canvas" (David Rutten,
    // McNeel forum, "A very difficult problem for UI", 2019) — throttled to
    // one paint per PaintInterval so a tight loop does not spend its time
    // painting. Following Nielsen's response-time limits (Usability
    // Engineering, 1993: nothing under 1 s, percent-done past 10 s; Myers
    // 1985 for the percentage itself) nothing is shown during the first
    // second, so quick solves never flicker. The Message the component had
    // when the first report arrived (a mode word set before or during the
    // solve, say) is put back afterwards.

    /// <summary>Milliseconds between two canvas paints while a solve reports progress.</summary>
    public static int PaintInterval { get; set; } = 250;

    /// <summary>Milliseconds a solve must have run before its progress is shown.</summary>
    public static int ShowAfter { get; set; } = 1000;

    private string? _messageBeforeSolve;
    private bool _progressShown;
    private readonly Stopwatch _solveClock = new Stopwatch();
    private long _lastPaint = -1;
    private string _lastShown = "";

    protected override void BeforeSolveInstance()
    {
        base.BeforeSolveInstance();
        _progressShown = false;
        _lastPaint = -1;
        _lastShown = "";
        _solveClock.Restart();
    }

    protected override void AfterSolveInstance()
    {
        if (_progressShown)
        {
            Message = _messageBeforeSolve;
            _progressShown = false;
            try { Attributes?.ExpireLayout(); } catch { }
        }
        _solveClock.Stop();
        base.AfterSolveInstance();
        ShowModes();
    }

    /// <summary>
    /// A progress handler for one stage of this solve, covering the window
    /// [from, to] of the whole. <paramref name="stage"/> replaces the stage
    /// word the core sends (null keeps it). Pass it as the Progress option
    /// of a core solver.
    /// </summary>
    protected ProgressHandler Progress(string? stage = null, double from = 0.0, double to = 1.0)
    {
        double a = Math.Min(from, to), b = Math.Max(from, to);
        return (f, coreStage) => ShowProgress(a + (b - a) * Math.Max(0, Math.Min(1, f)), stage ?? coreStage);
    }

    /// <summary>Progress of a per-item loop in the component itself: <paramref name="done"/> of <paramref name="total"/> items.</summary>
    protected void ReportProgress(string stage, int done, int total) =>
        ShowProgress(total > 0 ? (double)done / total : 1.0, stage);

    private void ShowProgress(double fraction, string stage)
    {
        long now = _solveClock.ElapsedMilliseconds;
        if (now < ShowAfter) return;
        if (_lastPaint >= 0 && now - _lastPaint < PaintInterval && fraction < 1) return;
        string text = ProgressScope.Text(fraction, stage);
        if (text == _lastShown) return;
        if (!_progressShown) _messageBeforeSolve = Message;
        _lastShown = text;
        _lastPaint = now;
        Message = text;
        _progressShown = true;
        try
        {
            Attributes?.ExpireLayout();
            if (Instances.ActiveCanvas != null) Instances.RedrawCanvas();
        }
        catch
        {
            // no canvas (headless Rhino.Compute, a closed document): the
            // message is still set and shows when the canvas next paints
        }
    }

    /// <summary>
    /// Appends the shared Shape / Section inputs (see <see cref="SectionInput"/>)
    /// — always last, so existing definitions keep their wiring.
    /// </summary>
    protected static void RegisterSectionInputs(GH_InputParamManager pManager)
    {
        pManager.AddIntegerParameter("Shape", "Sh", SectionInput.ShapeDescription, GH_ParamAccess.item, 0);
        pManager.AddCurveParameter("Section", "Sc", SectionInput.SectionDescription, GH_ParamAccess.item);
        pManager[pManager.ParamCount - 1].Optional = true;
    }

    public const string NetInputDescription =
        "Mite Net (from a net component or Mite Net): supplies the surface, the laths and — when it carries one — " +
        "the profile in one wire. Anything wired beside it (Mesh, Curves, section inputs) overrides that part of the net";

    /// <summary>Appends the optional Net input (always last, so saved definitions keep their wiring).</summary>
    protected static void RegisterNetInput(GH_InputParamManager pManager, string? extra = null)
    {
        pManager.AddParameter(new MiteNetParameter(), "Net", "Nt",
            NetInputDescription + (extra != null ? ". " + extra : ""), GH_ParamAccess.item);
        pManager[pManager.ParamCount - 1].Optional = true;
    }

    /// <summary>Appends the Net output (always last).</summary>
    protected static void RegisterNetOutput(GH_OutputParamManager pManager, string? extra = null)
    {
        pManager.AddParameter(new MiteNetParameter(), "Net", "Nt",
            "The whole net in one wire (surface + both families): plug it into Net Joints, Net Topology, Lath Sweep, " +
            "Lath Analysis, Gridshell Analysis, Lath Segment, Lath Unroll, Lath Labels or Net Kinetics; Mite Net adds a profile and reports the lath ends" +
            (extra != null ? ". " + extra : ""), GH_ParamAccess.item);
    }

    /// <summary>The net at the given input, or null when nothing is wired.</summary>
    internal static LathNet? GetNet(IGH_DataAccess DA, int index)
    {
        MiteNetGoo? goo = null;
        return DA.GetData(index, ref goo) && goo?.Value != null ? goo.Value : null;
    }

    /// <summary>True when the input has a wire (persistent values do not count).</summary>
    internal bool IsWired(int index) => Params.Input[index].SourceCount > 0;

    /// <summary>
    /// The net's profile for global lath <paramref name="lath"/> when the net
    /// carries one and none of the given section inputs is wired; otherwise null
    /// (the component's own section inputs apply).
    /// </summary>
    internal LathProfile? NetProfile(LathNet? net, int lath, params int[] sectionInputs)
    {
        if (net == null || net.ProfileA == null) return null;
        foreach (int i in sectionInputs) if (IsWired(i)) return null;
        return lath < net.LathCount ? net.ProfileOf(lath) : net.ProfileA;
    }

    /// <summary>
    /// The mesh input when wired, else the Net's surface; reports an error
    /// when neither is there and <paramref name="required"/> is set.
    /// </summary>
    internal MeshInput? LoadMeshOrNet(IGH_DataAccess DA, int index, LathNet? net, bool required = true)
    {
        var input = LoadMesh(DA, index);
        if (input != null) return input;
        if (net?.Surface != null) return MeshConvert.FromData(net.Surface);
        if (required)
            AddRuntimeMessage(GH_RuntimeMessageLevel.Warning,
                net != null ? "The Net carries no surface: wire a Mesh." : "Wire a Mesh, or a Mite Net that carries its surface.");
        return null;
    }

    /// <summary>
    /// Curves from the input when wired; else the Net's laths as exact
    /// polylines (family 0 = A, 1 = B, -1 = A then B). Returns false (with a
    /// warning when <paramref name="required"/>) when there are none.
    /// </summary>
    internal bool ReadCurvesOrNet(IGH_DataAccess DA, int index, LathNet? net, List<Curve> curves, int family, bool required = true) =>
        ReadCurvesOrNet(DA, index, net, curves, family, out _, required);

    /// <inheritdoc cref="ReadCurvesOrNet(IGH_DataAccess, int, LathNet?, List{Curve}, int, bool)"/>
    /// <param name="fromNet">True when the curves are the net's laths (so curve i is global lath i for family -1).</param>
    internal bool ReadCurvesOrNet(IGH_DataAccess DA, int index, LathNet? net, List<Curve> curves, int family, out bool fromNet, bool required = true)
    {
        fromNet = false;
        curves.Clear();
        if (DA.GetDataList(index, curves) && curves.Count > 0) return true;
        curves.Clear();
        if (net != null)
        {
            IEnumerable<Vec3d[]> laths = family == 0 ? net.FamilyA : family == 1 ? net.FamilyB : net.Laths();
            foreach (var l in laths) curves.Add(MeshConvert.ToPolylineCurve(l));
            fromNet = true;
            if (curves.Count > 0 || family == 1) return true;
        }
        if (required)
            AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Wire the curves, or a Mite Net.");
        return false;
    }

    /// <summary>
    /// Reads and welds the mesh at the given input; reports empty meshes as
    /// errors and welded seams as a remark. Returns null when unusable.
    /// </summary>
    internal MeshInput? LoadMesh(IGH_DataAccess DA, int index, bool keepQuads = false)
    {
        Mesh? mesh = null;
        if (!DA.GetData(index, ref mesh) || mesh == null) return null;

        var input = MeshConvert.Load(mesh, keepQuads);
        if (input == null)
        {
            AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "The mesh has no faces.");
            return null;
        }
        if (input.Welded)
            AddRuntimeMessage(GH_RuntimeMessageLevel.Remark,
                $"Welded {input.RhinoVertexCount - input.Data.VertexCount} coincident vertices " +
                "(seams / duplicate vertices) so the algorithms see one connected surface.");
        // What welding cannot mend: non-manifold edges, mixed winding, several parts (→ Mesh Cleanup)
        Report(InputAdvice.MeshIntake(MeshCleanup.Inspect(input.Data), input.Data.FaceCount));
        return input;
    }

    /// <summary>
    /// Combines vertex-index seeds (original mesh indices) and point seeds
    /// into unique welded vertex indices, reporting skipped entries.
    /// </summary>
    internal List<int> ResolveSeeds(MeshInput input, MeshProjection proj,
        IReadOnlyList<int>? indices, IReadOnlyList<Point3d>? points)
    {
        var seeds = new List<int>();
        var seen = new HashSet<int>();
        var outOfRange = new List<int>();

        if (indices != null)
            foreach (int s in indices)
            {
                int t = input.ToTopo(s);
                if (t < 0) { outOfRange.Add(s); continue; }
                if (seen.Add(t)) seeds.Add(t);
            }

        if (points != null)
            for (int i = 0; i < points.Count; i++)
            {
                int t = SeedPointVertex(proj, points[i], i);
                if (t < 0) continue;
                if (seen.Add(t)) seeds.Add(t);
            }

        Report(InputAdvice.SeedIndices(outOfRange, input.RhinoVertexCount));
        return seeds;
    }

    /// <summary>
    /// Registers the optional Guide input of the net components (appended
    /// last so saved definitions keep their wiring).
    /// </summary>
    protected static void RegisterGuideInput(GH_InputParamManager pManager, string family)
    {
        int i = pManager.AddCurveParameter("Guide", "Gd",
            $"Guide (seed) curve: when given, {family} is a web seeded from it instead of the border or the seed cross, whatever Layout says. " +
            "The curve is pulled onto the mesh and nodes are placed every Spacing of arc length along it (centred on an open curve; " +
            "L / round(L / Spacing) apart on a closed one); one curve runs through every node, border to border, so both families of a net " +
            "cross at every node — Schling's layout (the node distance along the seed curve is the repeated parameter). Neighbouring curves " +
            "are then Spacing × sin(angle to the guide) apart. A guide along one family's own curve seeds only the other family. " +
            "Geodesics leave the guide with the first Direction carried along it by parallel transport (Pottmann et al. 2010). " +
            "Gaps elsewhere are filled as for the other webs.", GH_ParamAccess.item);
        pManager[i].Optional = true;
    }

    /// <summary>Reads the Guide input as a polyline for the core (null when unset).</summary>
    protected Vec3d[]? ReadGuide(IGH_DataAccess DA, int index, MeshProjection proj)
    {
        Curve? guide = null;
        if (!DA.GetData(index, ref guide) || guide == null) return null;
        var line = CurveSample.ToPolyline(guide, ResolveSampling(0, proj));
        if (line == null || line.Length < 2)
        {
            AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "Guide curve could not be sampled; using Layout instead.");
            return null;
        }
        double len = 0;
        for (int i = 1; i < line.Length; i++) len += (line[i] - line[i - 1]).Length;
        if (len < 1e-9 * proj.AverageEdgeLength) return null;
        return line;
    }

    /// <summary>Remark on where the guide nodes landed (count and spacing).</summary>
    protected void ReportGuide(EvenlySpacedNet.Options opts, string family)
    {
        if (opts.Guide == null) return;
        if (opts.GuideNodes.Count == 0)
            AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, $"{family}: the guide is shorter than Spacing or lies outside the usable region; no node could be placed.");
        else
            AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, $"{family}: {opts.GuideNodes.Count} node(s) along the guide, {opts.ResolvedSpacing:G4} apart.");
    }

    /// <summary>
    /// Nearest welded vertex of a seed point; adds a note (with the distance)
    /// when the point lies well off the mesh.
    /// </summary>
    internal int SeedPointVertex(MeshProjection proj, Point3d point, int index)
    {
        var p = MeshConvert.ToVec3d(point);
        int t = proj.NearestVertexGlobal(p);
        if (t < 0) return t;
        var hit = proj.ClosestPoint(p, t);
        Report(InputAdvice.SeedPoint(index, (hit.Point - p).Length, proj.AverageEdgeLength, proj.Mesh.BoundingBoxDiagonal()));
        return t;
    }

    /// <summary>Adds an advice as a runtime message of its level, once per solve.</summary>
    internal void Report(Advice? advice)
    {
        if (advice == null) return;
        var level = advice.Level == AdviceLevel.Error ? GH_RuntimeMessageLevel.Error
            : advice.Level == AdviceLevel.Warning ? GH_RuntimeMessageLevel.Warning
            : GH_RuntimeMessageLevel.Remark;
        if (RuntimeMessages(level).Contains(advice.Message)) return;
        AddRuntimeMessage(level, advice.Message);
    }

    /// <summary>Adds every advice of the list (see <see cref="Report(Advice?)"/>).</summary>
    internal void Report(IEnumerable<Advice> advice)
    {
        foreach (var a in advice) Report(a);
    }

    /// <summary>
    /// Checks a lath section against the lengths of the laths it is applied
    /// to, so unit slips (millimetres in a metre model) are named with the
    /// value to enter. Thickness NaN for components with a width only.
    /// </summary>
    internal void CheckSection(double width, double thickness, IEnumerable<Curve?> curves)
    {
        var lengths = new List<double>();
        foreach (var c in curves) if (c != null && c.IsValid) lengths.Add(c.GetLength());
        var doc = RhinoDoc.ActiveDoc;
        string unit = doc != null ? doc.ModelUnitSystem.ToString() : "model units";
        Report(InputAdvice.SectionScale(width, thickness, lengths, ModelToMeters(), unit));
    }

    /// <summary>The Layout input of the field-based net components: 0 fill, 1 border web, 2 cross web, 3 farthest-point fill.</summary>
    protected static NetLayout ToNetLayout(int layout) =>
        layout == 1 ? NetLayout.WebBorder : layout == 2 ? NetLayout.WebCross : layout == 3 ? NetLayout.FillFarthest : NetLayout.Fill;

    /// <summary>
    /// Warns when the evenly-spaced tracer stopped early (cap or Esc); with the
    /// projection, also checks Spacing and Step against the mesh edge and the
    /// size of the region the family can fill (<paramref name="region"/>: the
    /// usable vertices, all when null).
    /// </summary>
    /// <param name="census">Also read the options' trace census (false when the caller reports one census per family itself).</param>
    protected void ReportTracing(EvenlySpacedNet.Options opts, string what, MeshProjection? proj = null, bool[]? region = null, bool census = true)
    {
        if (opts.Layout == NetLayout.FillFarthest && opts.RejectedSeeds > 0)
            AddRuntimeMessage(GH_RuntimeMessageLevel.Remark,
                $"{what}: {opts.RejectedSeeds} farthest-point seed(s) could not grow a curve of the minimum length (2 x Spacing); those gaps stay open, up to {opts.LargestGap:G3} wide.");
        if (opts.Cancelled)
            AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, $"{what}: cancelled with Esc, output is partial.");
        if (opts.ReachedMaxCurves)
            AddRuntimeMessage(GH_RuntimeMessageLevel.Warning,
                $"{what}: stopped at the MaxCurves cap ({opts.MaxCurves}); increase MaxCurves or Spacing for full coverage.");
        if (proj != null)
            Report(InputAdvice.Spacing(opts.ResolvedSpacing, opts.Spacing > 0, opts.ResolvedStepSize, opts.StepSize > 0,
                proj.AverageEdgeLength, InputAdvice.RegionSize(proj.Mesh, region)));
        if (census) ReportTracing(opts.Census, what, opts.ResolvedSpacing);
    }

    /// <summary>
    /// Says why a family came out empty, as one curve or cut short, from the
    /// tracer's census (the step limit with the budget to set, the stub rule
    /// with the length the longest dropped trace reached and where it ended,
    /// a seed where no direction exists, a direction along the normal).
    /// </summary>
    protected void ReportTracing(TraceCensus? census, string what, double spacing = 0) =>
        Report(InputAdvice.Tracing(census ?? new TraceCensus(), what, spacing));

    /// <summary>True when any message of Warning level or above was added to this instance.</summary>
    protected bool HasWarning() => RuntimeMessages(GH_RuntimeMessageLevel.Warning).Count > 0 || RuntimeMessages(GH_RuntimeMessageLevel.Error).Count > 0;

    /// <summary>Chord tolerance for sampling curves onto a mesh (0 = automatic, 2% of the average edge length).</summary>
    /// <summary>Align input (0 outside, 1 centred, 2 inside) → <see cref="Mite.Core.Fabrication.LathAlign"/>.</summary>
    protected static Mite.Core.Fabrication.LathAlign AlignOf(int align) => align switch
    {
        1 => Mite.Core.Fabrication.LathAlign.Centred,
        2 => Mite.Core.Fabrication.LathAlign.Inside,
        _ => Mite.Core.Fabrication.LathAlign.Outside,
    };

    protected static double ResolveSampling(double sampling, MeshProjection proj) =>
        sampling > 0 ? sampling : Math.Max(0.02 * proj.AverageEdgeLength, 1e-9);

    /// <summary>Factor converting model units to metres for SI material inputs.</summary>
    protected static double ModelToMeters()
    {
        var doc = RhinoDoc.ActiveDoc;
        if (doc == null) return 1.0;
        double scale = RhinoMath.UnitScale(doc.ModelUnitSystem, UnitSystem.Meters);
        return scale > 0 && !double.IsNaN(scale) ? scale : 1.0;
    }

    /// <summary>Output path for branch i that respects the input's tree structure.</summary>
    protected static GH_Path BranchPath(IGH_DataAccess DA, int i) =>
        DA.ParameterTargetPath(0).AppendElement(i);
}
