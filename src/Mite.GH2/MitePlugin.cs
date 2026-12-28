using System.Collections.Concurrent;
using System.Reflection;
using Grasshopper2.UI.Icon;

namespace Mite.GH2;

/// <summary>What Grasshopper 2 shows about the plugin (name, version and description come from the project file).</summary>
public sealed class MitePlugin : Grasshopper2.Framework.Plugin
{
    public override string Name => "Mite";
    public override string Author => "Mite Contributors";
    public override string Contact => "https://github.com/jikempff/Mite";
    public override string Website => "https://github.com/jikempff/Mite";
    public override IIcon Icon => MiteIcons.Get("Mite_Tab")!;
}

/// <summary>The Grasshopper 1 plugin's PNG icons as Grasshopper 2 icons, each loaded once.</summary>
internal static class MiteIcons
{
    private static readonly ConcurrentDictionary<string, IIcon?> Loaded = new();

    public static IIcon? Get(string name) => Loaded.GetOrAdd(name, n =>
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Mite.GH2.Resources." + n + ".png");
        return stream == null ? null : AbstractIcon.FromBitmap(new Eto.Drawing.Bitmap(stream));
    });
}
