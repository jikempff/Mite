// The Mite Net data type: a GH_Goo around the core's immutable LathNet and
// the parameter that carries it (McNeel, Grasshopper SDK: "Simple Data
// Types" — derive from GH_Goo<T>; "Simple Parameters" — derive from
// GH_Param<T>, never implement IGH_Param directly). The goo previews the
// families in Mite's palette (Mite.Core.Display.ViewportPalette: neon blue A,
// neon red B, the theme picked from the background the pipeline clears to;
// T-junction ends as ink / neon-yellow squares, free ends as red crosses,
// joints as ink dots when the parameter's "Show joints" is on) and bakes each
// family onto the layers Mite::A / Mite::B in its colour; internalised data is
// stored as LathNet.ToBytes().
//
// Sources: McNeel, RhinoCommon — DisplayPipelineAttributes.GetFill (the frame
// buffer's clear colours, per display mode), LayerTable.AddPath ("Mite::A",
// existing layers keep their colour), ObjectColorSource.ColorFromLayer;
// Grasshopper SDK — IGH_PreviewData / IGH_PreviewObject, IGH_BakeAwareData,
// GH_DocumentObject.Menu_AppendItem for the parameter's context menu;
// W3C WCAG 2.1 SC 1.4.11 and Stone 2006 for the lightness rule behind the
// theme choice (see ViewportPalette.cs).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using GH_IO.Serialization;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;
using Mite.Core.Display;
using Mite.Core.Geometry;
using Mite.Core.Gridshells;

namespace Mite.Grasshopper;

/// <summary>One Mite Net value on a Grasshopper wire.</summary>
public sealed class MiteNetGoo : GH_Goo<LathNet>, IGH_PreviewData, IGH_BakeAwareData
{
    /// <summary>Family colours of the light theme (the palette's; the preview picks the theme from the viewport).</summary>
    public static Color ColorA => PaletteColours.Viewport(ViewportRole.FamilyA, Theme.Light);
    public static Color ColorB => PaletteColours.Viewport(ViewportRole.FamilyB, Theme.Light);
    /// <summary>Mark colour of T-junction ends (light theme: ink).</summary>
    public static Color ColorOnLath => PaletteColours.Viewport(ViewportRole.Mark, Theme.Light);
    /// <summary>Colour of free ends (light theme: the warning red).</summary>
    public static Color ColorFree => PaletteColours.Viewport(ViewportRole.Warn, Theme.Light);

    /// <summary>Marker sizes in pixels: T-junction squares, free-end crosses, joint dots.</summary>
    public const int MarkSize = 7, WarnSize = 9, JointSize = 3;

    // Preview cache, built once per value (the joints only when asked for)
    private Polyline[]? _a, _b;
    private Point3d[]? _onLath, _free, _joints;
    private BoundingBox _box = BoundingBox.Unset;

    public MiteNetGoo() { }
    public MiteNetGoo(LathNet net) : base(net) { }

    public override bool IsValid => Value != null && Value.LathCount > 0;
    public override string IsValidWhyNot => Value == null ? "No net." : Value.LathCount == 0 ? "The net has no laths." : string.Empty;
    public override string TypeName => "Mite Net";
    public override string TypeDescription => "A gridshell net: surface, lath families A and B and their profiles";

    // LathNet is immutable, so sharing it is a valid duplicate
    public override IGH_Goo Duplicate() => new MiteNetGoo(Value);

    public override string ToString()
    {
        if (Value == null) return "Null Mite Net";
        string kind = Value.Kind == NetKind.Custom ? "" : " " + Value.Kind.ToString().ToLowerInvariant();
        return $"Mite Net{kind} ({Value.CountA} A + {Value.CountB} B laths{(Value.Surface != null ? ", surface" : "")})";
    }

    public override bool CastTo<Q>(ref Q target)
    {
        if (Value == null) return false;
        // a net plugged into a Mesh input gives its surface
        if (typeof(Q).IsAssignableFrom(typeof(GH_Mesh)) && Value.Surface != null)
        {
            target = (Q)(object)new GH_Mesh(MeshConvert.ToRhinoMesh(Value.Surface));
            return true;
        }
        return false;
    }

    public override bool CastFrom(object source)
    {
        if (source is LathNet net) { Value = net; return true; }
        if (source is MiteNetGoo goo) { Value = goo.Value; return true; }
        return false;
    }

    public override bool Write(GH_IWriter writer)
    {
        if (Value != null) writer.SetByteArray("MiteNet", Value.ToBytes());
        return true;
    }

    public override bool Read(GH_IReader reader)
    {
        if (!reader.ItemExists("MiteNet")) { Value = null!; return true; }
        try { Value = LathNet.FromBytes(reader.GetByteArray("MiteNet")); return true; }
        catch (Exception) { Value = null!; return false; }
    }

    // ---------- preview ----------

    private void EnsureCache()
    {
        if (_a != null || Value == null) return;
        _a = Value.FamilyA.Select(ToPolyline).ToArray();
        _b = Value.FamilyB.Select(ToPolyline).ToArray();
        var onLath = new List<Point3d>(); var free = new List<Point3d>();
        foreach (var e in Value.Ends())
        {
            if (e.Kind == LathEndKind.OnLath) onLath.Add(MeshConvert.ToRhinoPoint(e.Point));
            else if (e.Kind == LathEndKind.Free) free.Add(MeshConvert.ToRhinoPoint(e.Point));
        }
        _onLath = onLath.ToArray(); _free = free.ToArray();
        var box = BoundingBox.Empty;
        foreach (var pl in _a.Concat(_b)) box.Union(pl.BoundingBox);
        _box = box;
    }

    private static Polyline ToPolyline(Vec3d[] line) => new Polyline(line.Select(MeshConvert.ToRhinoPoint));

    private Point3d[] Joints()
    {
        if (_joints == null)
            _joints = Value == null ? Array.Empty<Point3d>()
                : Value.Joints().Select(c => MeshConvert.ToRhinoPoint(c.Point)).ToArray();
        return _joints;
    }

    public BoundingBox ClippingBox { get { EnsureCache(); return _box; } }

    public void DrawViewportWires(GH_PreviewWireArgs args) => Draw(args.Pipeline, null, args.Thickness, false);

    /// <summary>
    /// Draws the families in the palette's colours for the theme the viewport
    /// background selects (or all in <paramref name="selected"/> when the owner
    /// is selected), marks T-junction ends with squares and free ends with
    /// crosses, and the joints with dots when <paramref name="showJoints"/>;
    /// border ends need no marker.
    /// </summary>
    public void Draw(Rhino.Display.DisplayPipeline pipeline, Color? selected, int thickness, bool showJoints)
    {
        EnsureCache();
        if (_a == null) return;
        var theme = PaletteColours.ThemeOf(pipeline);
        Color ca = selected ?? PaletteColours.Viewport(ViewportRole.FamilyA, theme);
        Color cb = selected ?? PaletteColours.Viewport(ViewportRole.FamilyB, theme);
        int w = Math.Max(2, thickness);
        foreach (var pl in _a) pipeline.DrawPolyline(pl, ca, w);
        foreach (var pl in _b!) pipeline.DrawPolyline(pl, cb, w);
        if (showJoints)
        {
            var joints = Joints();
            if (joints.Length > 0) pipeline.DrawPoints(joints, Rhino.Display.PointStyle.RoundSimple, JointSize, PaletteColours.Viewport(ViewportRole.Joint, theme));
        }
        if (_onLath!.Length > 0) pipeline.DrawPoints(_onLath, Rhino.Display.PointStyle.Square, MarkSize, PaletteColours.Viewport(ViewportRole.Mark, theme));
        if (_free!.Length > 0) pipeline.DrawPoints(_free, Rhino.Display.PointStyle.X, WarnSize, PaletteColours.Viewport(ViewportRole.Warn, theme));
    }

    public void DrawViewportMeshes(GH_PreviewMeshArgs args) { }

    // ---------- bake: one group, each family on its layer (Mite::A, Mite::B) in its colour ----------

    public bool BakeGeometry(RhinoDoc doc, ObjectAttributes att, out Guid obj_guid)
    {
        obj_guid = Guid.Empty;
        var ids = BakeAll(doc, att);
        if (ids.Count == 0) return false;
        obj_guid = ids[0];
        return true;
    }

    /// <summary>
    /// Bakes every lath as a polyline named A0, A1, … / B0, … in one group, on
    /// the layers "Mite::A" and "Mite::B" (created with the family colour of the
    /// theme Rhino's viewport background selects; existing layers keep their
    /// colour), coloured by layer — so the families can be switched, locked and
    /// recoloured in the Layers panel.
    /// </summary>
    public List<Guid> BakeAll(RhinoDoc doc, ObjectAttributes? att)
    {
        var ids = new List<Guid>();
        if (Value == null) return ids;
        att ??= doc.CreateDefaultAttributes();
        var theme = PaletteColours.ThemeOfApplication();
        int group = doc.Groups.Add();
        foreach (var (family, role, name) in new[] { (Value.FamilyA, ViewportRole.FamilyA, "A"), (Value.FamilyB, ViewportRole.FamilyB, "B") })
        {
            if (family.Count == 0) continue;
            int layer = FamilyLayer(doc, role, theme);
            for (int i = 0; i < family.Count; i++)
            {
                var a = att.Duplicate();
                if (layer >= 0)
                {
                    a.LayerIndex = layer;
                    a.ColorSource = ObjectColorSource.ColorFromLayer;
                }
                else
                {
                    a.ColorSource = ObjectColorSource.ColorFromObject;
                    a.ObjectColor = PaletteColours.Viewport(role, theme);
                }
                a.Name = name + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                a.AddToGroup(group);
                var id = doc.Objects.AddPolyline(family[i].Select(MeshConvert.ToRhinoPoint), a);
                if (id != Guid.Empty) ids.Add(id);
            }
        }
        return ids;
    }

    /// <summary>The index of the family's layer (<see cref="ViewportPalette.LayerPath"/>), created when missing; −1 when the document refuses.</summary>
    public static int FamilyLayer(RhinoDoc doc, ViewportRole family, Theme theme)
    {
        string path = ViewportPalette.LayerPath(family);
        int index = doc.Layers.FindByFullPath(path, RhinoMath.UnsetIntIndex);
        if (index == RhinoMath.UnsetIntIndex || index < 0)
            index = doc.Layers.AddPath(path, PaletteColours.Viewport(family, theme));
        return index == RhinoMath.UnsetIntIndex ? -1 : index;
    }
}

/// <summary>The Mite Net parameter (Params › Mite): carries, previews and bakes nets.</summary>
public sealed class MiteNetParameter : GH_Param<MiteNetGoo>, IGH_PreviewObject, IGH_BakeAwareObject
{
    public MiteNetParameter()
        : base("Mite Net", "Net",
            "A gridshell net: reference surface, lath families A and B and their profiles. " +
            "Produced by the net components (Asymptotic, Geodesic, Conjugate, Chebyshev Net, Net Kinetics) " +
            "and by Mite Net; taken by the fabrication and analysis components in place of Mesh + Curves.",
            "Mite", "Gridshells", GH_ParamAccess.item) { }

    public override Guid ComponentGuid => new("7A3C9E21-5B84-4F0D-9C6A-2E1D8B4F6A30");

    protected override Bitmap? Icon
    {
        get
        {
            var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Mite.Grasshopper.Resources.MiteNetParam.png");
            return stream != null ? new Bitmap(stream) : null;
        }
    }

    public bool Hidden { get; set; }
    /// <summary>Draw a dot at every joint (A × B crossing); off by default, toggled in the parameter's menu.</summary>
    public bool ShowJoints { get; set; }
    public bool IsPreviewCapable => true;
    public BoundingBox ClippingBox => Preview_ComputeClippingBox();
    public void DrawViewportWires(IGH_PreviewArgs args)
    {
        if (Locked || VolatileData.IsEmpty) return;
        bool selected = Attributes?.GetTopLevel?.Selected ?? false;
        int thickness = args.DefaultCurveThickness + (selected ? 1 : 0);
        foreach (var goo in VolatileData.AllData(true).OfType<MiteNetGoo>())
            goo.Draw(args.Display, selected ? args.WireColour_Selected : (Color?)null, thickness, ShowJoints);
    }

    public override void AppendAdditionalMenuItems(System.Windows.Forms.ToolStripDropDown menu)
    {
        base.AppendAdditionalMenuItems(menu);
        var item = Menu_AppendItem(menu, "Show joints", (s, e) =>
        {
            RecordUndoEvent("Show joints");
            ShowJoints = !ShowJoints;
            ExpirePreview(true);
        }, true, ShowJoints);
        item.ToolTipText = "Draw a dot in ink at every crossing of the two families (the joints)";
    }

    public override bool Write(GH_IWriter writer)
    {
        writer.SetBoolean("MiteNetShowJoints", ShowJoints);
        writer.SetBoolean("MiteNetHidden", Hidden);
        return base.Write(writer);
    }

    public override bool Read(GH_IReader reader)
    {
        bool v = false;
        if (reader.TryGetBoolean("MiteNetShowJoints", ref v)) ShowJoints = v;
        if (reader.TryGetBoolean("MiteNetHidden", ref v)) Hidden = v;
        return base.Read(reader);
    }
    public void DrawViewportMeshes(IGH_PreviewArgs args) => Preview_DrawMeshes(args);

    public bool IsBakeCapable => !VolatileData.IsEmpty;
    public void BakeGeometry(RhinoDoc doc, List<Guid> obj_ids) => BakeGeometry(doc, null!, obj_ids);
    public void BakeGeometry(RhinoDoc doc, ObjectAttributes att, List<Guid> obj_ids)
    {
        foreach (var goo in VolatileData.AllData(true).OfType<MiteNetGoo>())
            obj_ids.AddRange(goo.BakeAll(doc, att));
    }
}
