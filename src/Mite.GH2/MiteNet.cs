// The Mite Net on a Grasshopper 2 wire. Grasshopper 2 needs no wrapper around
// a data type (GH_Goo in Grasshopper 1): the core's immutable LathNet travels
// as it is, a type assistant tells Grasshopper how to describe, store and
// measure it, a parameter previews and bakes it, and a conversion lets it
// into Mesh inputs. Grasshopper 2 finds all three by their base classes.
//
// Colours and bake layers are those of the Grasshopper 1 plugin: family A
// neon blue on Mite::A, family B neon red on Mite::B, T-junction ends as
// squares in the mark colour, free ends as crosses in the warning red. They
// are given as meta data on the display items.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using Grasshopper2.Bake;
using Grasshopper2.Data;
using Grasshopper2.Data.Meta;
using Grasshopper2.Display;
using Grasshopper2.Parameters;
using Grasshopper2.Parameters.Standard;
using Grasshopper2.Types.Assistant;
using Grasshopper2.Types.Colour;
using Grasshopper2.Types.Conversion;
using Grasshopper2.UI;
using Grasshopper2.UI.Icon;
using GrasshopperIO;
using Rhino.Geometry;
using Mite.Core.Display;
using Mite.Core.Geometry;
using Mite.Core.Gridshells;
using Mite.Grasshopper;
using MetaNames = Grasshopper2.Data.Meta.StandardNames;

namespace Mite.GH2;

/// <summary>Describes, stores and measures a <see cref="LathNet"/> for Grasshopper 2.</summary>
public sealed class MiteNetAssistant : TypeAssistant<LathNet>
{
    public MiteNetAssistant() : base("mite net") { }

    public override IIcon Icon => MiteIcons.Get("MiteNetParam") ?? base.Icon;

    // LathNet is immutable, so sharing it is a valid copy
    public override LathNet Copy(LathNet instance) => instance;

    public override bool Same(LathNet a, LathNet b) =>
        ReferenceEquals(a, b) || (a != null && b != null && a.ToBytes().SequenceEqual(b.ToBytes()));

    public override int Hash(LathNet instance)
    {
        if (instance == null) return 0;
        unchecked
        {
            int hash = 17;
            foreach (byte b in instance.ToBytes()) hash = hash * 31 + b;
            return hash;
        }
    }

    public override bool Test(LathNet instance, out string invalidReason)
    {
        invalidReason = instance == null ? "No net." : instance.LathCount == 0 ? "The net has no laths." : "";
        return invalidReason.Length == 0;
    }

    public override string DescribePrimary(Pear<LathNet> pear)
    {
        var net = pear?.Item;
        if (net == null) return "Null Mite Net";
        string kind = net.Kind == NetKind.Custom ? "" : " " + net.Kind.ToString().ToLowerInvariant();
        return $"Mite Net{kind} ({net.CountA} A + {net.CountB} B laths{(net.Surface != null ? ", surface" : "")})";
    }

    public override bool Write(IWriter writer, Name location, LathNet instance)
    {
        if (instance == null) return false;
        writer.Integer8Array(location, instance.ToBytes());
        return true;
    }

    public override bool Read(IReader reader, Name location, out LathNet instance)
    {
        instance = null!;
        if (!reader.HasItem(location)) return false;
        try { instance = LathNet.FromBytes(reader.Integer8Array(location)); return true; }
        catch (Exception) { return false; }
    }

    public override void Draw(Pear<LathNet> pear, DisplayBag bag)
    {
        if (pear?.Item != null) NetShapes.Draw(pear.Item, bag);
    }

    public override IEnumerable<GeometryBase> ToGeometry(Pear<LathNet> pear) =>
        pear?.Item == null ? Enumerable.Empty<GeometryBase>() : pear.Item.Laths().Select(MeshConvert.ToPolylineCurve);

    public override BoundingBox BoundingBox(LathNet instance)
    {
        var box = Rhino.Geometry.BoundingBox.Empty;
        if (instance != null)
            foreach (var lath in instance.Laths())
                foreach (var p in lath) box.Union(MeshConvert.ToRhinoPoint(p));
        return box;
    }
}

/// <summary>Lets a Mite Net into other inputs.</summary>
public sealed class MiteNetConversions : ConversionRepository
{
    /// <summary>A net plugged into a Mesh input gives its surface.</summary>
    [Merit(Merit.Fair)]
    public static void Convert(LathNet source, out Mesh target)
    {
        if (source.Surface == null)
            throw CustomError(typeof(LathNet), typeof(Mesh), "The Mite Net carries no surface.");
        target = MeshConvert.ToRhinoMesh(source.Surface);
    }
}

/// <summary>The Mite Net parameter: carries, previews and bakes nets.</summary>
[IoId("7A3C9E21-5B84-4F0D-9C6A-2E1D8B4F6A30")]
public sealed class MiteNetParameter : Parameter<LathNet>, IBakeAware
{
    public MiteNetParameter()
        : base(new Nomen("Mite Net",
            "A gridshell net: reference surface, lath families A and B and their profiles. " +
            "Produced by the net components and taken by the analysis components in place of Mesh + Curves.",
            "Mite", "Gridshells")) { }

    /// <summary>As an input or output of a component.</summary>
    public MiteNetParameter(string name, string code, string info) : base(name, code, info) { }

    public MiteNetParameter(IReader reader) : base(reader) { }

    protected override IIcon IconInternal => MiteIcons.Get("MiteNetParam") ?? base.IconInternal;

    public override bool DisplayCapable => true;

    public bool BakeCapable => State?.Data?.Tree() is Tree<LathNet> nets && nets.NonNullItems.Any(n => n.LathCount > 0);

    protected override void CreateDisplayFromTree(Tree<LathNet> tree, DisplayBag bag, CancellationToken token)
    {
        foreach (var net in tree.NonNullItems)
        {
            token.ThrowIfCancellationRequested();
            NetShapes.Draw(net, bag);
        }
    }

    /// <summary>
    /// Bakes every lath as a polyline named A0, A1, … / B0, B1, … on the
    /// layers Mite::A and Mite::B.
    /// </summary>
    public string[] BakeShapes(BakeContext context, BakeUpdateMode mode)
    {
        if (State?.Data?.Tree() is not Tree<LathNet> nets) return Array.Empty<string>();
        var laths = Garden.TreeFromPears(nets.NonNullItems.SelectMany(NetShapes.ForBaking));
        if (context.TargetDocument != null)
        {
            // create the layers in the family colours before Grasshopper makes them in black
            foreach (var (path, role) in new[] { (NetShapes.LayerA, ViewportRole.FamilyA), (NetShapes.LayerB, ViewportRole.FamilyB) })
                if (context.TargetDocument.Layers.FindByFullPath(path, -1) < 0)
                    context.TargetDocument.Layers.AddPath(path, ViewportColours.OfApplication(role));
        }
        return context.BakeTree(laths, mode);
    }
}

/// <summary>A net as coloured polylines and end marks.</summary>
internal static class NetShapes
{
    public const string LayerA = "Mite::A", LayerB = "Mite::B";

    public static void Draw(LathNet net, DisplayBag bag)
    {
        var colours = ViewportColours.For(ViewportColours.ApplicationBackground());
        bag.AddCurves(Family(net.FamilyA, colours[(int)ViewportRole.FamilyA]));
        bag.AddCurves(Family(net.FamilyB, colours[(int)ViewportRole.FamilyB]));

        var onLath = Mark(colours[(int)ViewportRole.Mark], Rhino.Display.PointStyle.Square);
        var free = Mark(colours[(int)ViewportRole.Warn], Rhino.Display.PointStyle.X);
        var marks = new List<Pear<Point3d>>();
        foreach (var end in net.Ends())
            if (end.Kind == LathEndKind.OnLath) marks.Add(Garden.Pear(MeshConvert.ToRhinoPoint(end.Point), onLath));
            else if (end.Kind == LathEndKind.Free) marks.Add(Garden.Pear(MeshConvert.ToRhinoPoint(end.Point), free));
        if (marks.Count > 0) bag.AddPoints(marks);
    }

    public static IEnumerable<Pear<Polyline>> ForBaking(LathNet net) =>
        Named(net.FamilyA, "A", LayerA).Concat(Named(net.FamilyB, "B", LayerB));

    private static MetaData Mark(Color colour, Rhino.Display.PointStyle style) =>
        MetaData.Empty.Add(MetaNames.Display.Colour, Colour.FromGdi(colour)).Add(MetaNames.Display.Symbol, (int)style);

    private static IEnumerable<Pear<Polyline>> Family(IEnumerable<Vec3d[]> laths, Color colour)
    {
        var meta = MetaData.Empty.Add(MetaNames.Display.Colour, Colour.FromGdi(colour));
        return laths.Select(l => Garden.Pear(ToPolyline(l), meta));
    }

    private static IEnumerable<Pear<Polyline>> Named(IEnumerable<Vec3d[]> laths, string family, string layer) =>
        laths.Select((l, i) => Garden.Pear(ToPolyline(l), MetaData.Empty
            .Add(MetaNames.Rhino.Layer, layer)
            .Add(MetaNames.Rhino.Name, family + i.ToString(CultureInfo.InvariantCulture))));

    private static Polyline ToPolyline(Vec3d[] line) => new(line.Select(MeshConvert.ToRhinoPoint));
}
