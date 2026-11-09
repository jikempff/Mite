using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Mite.Core.Display;
using Xunit;

namespace Mite.Tests;

/// <summary>
/// The palette in the Rhino viewport (Mite.Core.Display.ViewportPalette) and
/// its use by the Grasshopper plugin's Mite Net preview and bake, checked
/// against the sources: WCAG 2.1 contrast (SC 1.4.11: 3:1 for graphical
/// objects, the least-contrasting area of a gradient decides), CIE L* = 50 as
/// the middle of the lightness scale, Stone 2006 (value contrast, not hue,
/// carries legibility).
/// </summary>
public class ViewportPaletteTests
{
    private static Rgb Grey(int g) => new Rgb(g, g, g);

    [Fact]
    public void Theme_SwitchesAtMiddleLightness()
    {
        // L* = 50 ⇔ Y = ((50 + 16) / 116)³ = 0.1842 ⇔ sRGB grey between 118 and 119
        Assert.Equal(Theme.Light, ViewportPalette.ThemeFor(MitePalette.Paper(Theme.Light)));
        Assert.Equal(Theme.Dark, ViewportPalette.ThemeFor(MitePalette.Paper(Theme.Dark)));
        Assert.InRange(ColourScience.Lightness(Grey(118)), 49.0, 50.0);
        Assert.InRange(ColourScience.Lightness(Grey(119)), 50.0, 51.0);
        Assert.Equal(Theme.Dark, ViewportPalette.ThemeFor(Grey(118)));
        Assert.Equal(Theme.Light, ViewportPalette.ThemeFor(Grey(119)));
        // monotone: one switch over the grey axis
        int switches = 0;
        for (int g = 1; g < 256; g++) if (ViewportPalette.ThemeFor(Grey(g)) != ViewportPalette.ThemeFor(Grey(g - 1))) switches++;
        Assert.Equal(1, switches);
        // Rhino's light UI greys and the dark UI's near-black both resolve as expected
        Assert.Equal(Theme.Light, ViewportPalette.ThemeFor(Grey(150)));
        Assert.Equal(Theme.Dark, ViewportPalette.ThemeFor(Grey(45)));
    }

    [Fact]
    public void Theme_OnAGradientFollowsTheMeanLightness()
    {
        // Rhino's two-colour gradient: top and bottom pairs
        var white = MitePalette.Paper(Theme.Light); var black = MitePalette.Paper(Theme.Dark);
        Assert.Equal(Theme.Light, ViewportPalette.ThemeFor(new[] { white, white, Grey(200), Grey(200) }));
        Assert.Equal(Theme.Dark, ViewportPalette.ThemeFor(new[] { Grey(60), Grey(20), Grey(60), Grey(20) }));
        Assert.Equal(Theme.Light, ViewportPalette.ThemeFor(new[] { white, white, black, black })); // mean L* exactly 50 → Light
        Assert.Equal(Theme.Light, ViewportPalette.ThemeFor(Array.Empty<Rgb>()));
        // the least contrasting corner decides the reported family contrast (WCAG's gradient rule)
        double onWhite = ViewportPalette.FamilyContrast(white);
        double mixed = ViewportPalette.FamilyContrast(new[] { white, white, Grey(200), Grey(200) });
        Assert.True(mixed < onWhite, $"{mixed} < {onWhite}");
        Assert.Equal(Math.Min(ColourScience.ContrastRatio(MitePalette.FamilyA(Theme.Light), Grey(200)),
                              ColourScience.ContrastRatio(MitePalette.FamilyB(Theme.Light), Grey(200))), mixed, 12);
    }

    [Fact]
    public void Roles_AreThePaletteColours()
    {
        foreach (var t in new[] { Theme.Light, Theme.Dark })
        {
            Assert.Equal(MitePalette.FamilyA(t), ViewportPalette.Colour(ViewportRole.FamilyA, t));
            Assert.Equal(MitePalette.FamilyB(t), ViewportPalette.Colour(ViewportRole.FamilyB, t));
            Assert.Equal(MitePalette.FamilyG(t), ViewportPalette.Colour(ViewportRole.FamilyG, t));
            Assert.Equal(MitePalette.Warn(t), ViewportPalette.Colour(ViewportRole.Warn, t));
            Assert.Equal(MitePalette.Ink(t), ViewportPalette.Colour(ViewportRole.Joint, t));
        }
        // marks: ink on a light viewport, the neon yellow of the icon language on a dark one
        Assert.Equal(MitePalette.Ink(Theme.Light), ViewportPalette.Colour(ViewportRole.Mark, Theme.Light));
        Assert.Equal(Rgb.FromHex("#d9ff00"), ViewportPalette.Colour(ViewportRole.Mark, Theme.Dark));
        Assert.Equal(6, ViewportPalette.Roles.Count());
        Assert.Equal("Mite::A", ViewportPalette.LayerPath(ViewportRole.FamilyA));
        Assert.Equal("Mite::B", ViewportPalette.LayerPath(ViewportRole.FamilyB));
        Assert.Throws<ArgumentOutOfRangeException>(() => ViewportPalette.LayerPath(ViewportRole.Mark));
    }

    [Fact]
    public void OnPaper_EveryRolePassesNonTextContrast()
    {
        // WCAG 2.1 SC 1.4.11: 3:1 for the lines and marks on the page colours
        foreach (var t in new[] { Theme.Light, Theme.Dark })
        {
            var bg = MitePalette.Paper(t);
            Assert.Equal(t, ViewportPalette.ThemeFor(bg));
            foreach (var role in ViewportPalette.Roles)
                Assert.True(ViewportPalette.Contrast(role, bg) >= 3.0, $"{role} on {bg}: {ViewportPalette.Contrast(role, bg):0.00}");
        }
        // the record (the 11-07 viewer measurements): A 6.59 / 4.99, B 3.78 / 6.13, marks 19.80 / 18.25
        Assert.InRange(ViewportPalette.Contrast(ViewportRole.FamilyA, MitePalette.Paper(Theme.Light)), 6.5, 6.7);
        Assert.InRange(ViewportPalette.Contrast(ViewportRole.FamilyB, MitePalette.Paper(Theme.Light)), 3.7, 3.9);
        Assert.InRange(ViewportPalette.Contrast(ViewportRole.FamilyA, MitePalette.Paper(Theme.Dark)), 4.9, 5.1);
        Assert.InRange(ViewportPalette.Contrast(ViewportRole.FamilyB, MitePalette.Paper(Theme.Dark)), 6.0, 6.3);
        Assert.InRange(ViewportPalette.Contrast(ViewportRole.Mark, MitePalette.Paper(Theme.Light)), 19.7, 19.9);
        Assert.InRange(ViewportPalette.Contrast(ViewportRole.Mark, MitePalette.Paper(Theme.Dark)), 18.1, 18.4);
    }

    [Fact]
    public void OnMidGrey_TheFamiliesHaveNoLightnessContrast_TheFinding()
    {
        // family B's relative luminance (0.228 light / 0.256 dark) is that of sRGB grey 131 / 139:
        // on a mid-grey viewport neither theme reaches even 1.5:1 for B, and the marks are what
        // the theme choice buys (ink squares ≥ 5:1 on greys ≥ 128, neon yellow ≥ 3.4:1 below)
        double yB = ColourScience.RelativeLuminance(MitePalette.FamilyB(Theme.Light));
        Assert.InRange(yB, 0.22, 0.24);
        int same = Enumerable.Range(0, 256).OrderBy(g => Math.Abs(ColourScience.RelativeLuminance(Grey(g)) - yB)).First();
        Assert.InRange(same, 128, 137);
        foreach (int g in new[] { 118, 119, 128, 140, 150, 160 })
        {
            Assert.True(ViewportPalette.Contrast(ViewportRole.FamilyB, Grey(g)) < 1.5, $"B on grey {g}: {ViewportPalette.Contrast(ViewportRole.FamilyB, Grey(g)):0.00}");
            Assert.True(ViewportPalette.Contrast(ViewportRole.Mark, Grey(g)) >= 3.4, $"mark on grey {g}: {ViewportPalette.Contrast(ViewportRole.Mark, Grey(g)):0.00}");
        }
        // what a white / black viewport gives back for the lines
        Assert.True(ViewportPalette.FamilyContrast(MitePalette.Paper(Theme.Light)) >= 3.7);
        Assert.True(ViewportPalette.FamilyContrast(MitePalette.Paper(Theme.Dark)) >= 4.9);
        // and the theme chosen is never the worse of the two for the lines by more than the switch's own step
        for (int g = 0; g < 256; g += 5)
        {
            var bg = Grey(g);
            var t = ViewportPalette.ThemeFor(bg); var other = t == Theme.Light ? Theme.Dark : Theme.Light;
            double chosen = Math.Min(ColourScience.ContrastRatio(MitePalette.FamilyA(t), bg), ColourScience.ContrastRatio(MitePalette.FamilyB(t), bg));
            double alt = Math.Min(ColourScience.ContrastRatio(MitePalette.FamilyA(other), bg), ColourScience.ContrastRatio(MitePalette.FamilyB(other), bg));
            Assert.True(chosen >= alt - 0.25, $"grey {g}: chosen {t} {chosen:0.00} vs {alt:0.00}");
        }
    }

    // ---------- the plugin's sources ----------

    private static string Root() => ReleaseConsistencyTests.Root();
    private static string Source(params string[] rel) => File.ReadAllText(Path.Combine(new[] { Root(), "src", "Mite.Grasshopper" }.Concat(rel).ToArray()));

    [Fact]
    public void MiteNetPreview_DrawsFromTheViewportPalette()
    {
        string s = Source("MiteNet.cs");
        // no colour literal is left in the goo: every colour comes from ViewportPalette through PaletteColours
        Assert.DoesNotMatch(@"Color\.FromArgb\(\s*\d", s);
        Assert.DoesNotMatch(@"Color\.(Red|Orange|Teal|Magenta|Black|White|Green|Blue)\b", s);
        foreach (var role in new[] { "FamilyA", "FamilyB", "Mark", "Warn", "Joint" })
            Assert.Contains("ViewportRole." + role, s);
        Assert.Contains("PaletteColours.ThemeOf(pipeline)", s);
        // the bake writes the families to their layers, coloured by layer
        Assert.Contains("ViewportPalette.LayerPath", s);
        Assert.Contains("ObjectColorSource.ColorFromLayer", s);
        Assert.Contains("Layers.AddPath", s);
        // the joints are a menu toggle that survives the file
        Assert.Contains("\"Show joints\"", s);
        Assert.Contains("MiteNetShowJoints", s);
        // and the theme is read from the pipeline's fill, falling back to the application setting
        string p = Source("PaletteColours.cs");
        Assert.Contains("GetFill(", p);
        Assert.Contains("AppearanceSettings.ViewportBackgroundColor", p);
        Assert.Contains("ViewportPalette.ThemeFor", p);
    }

    private static readonly Regex OutputRx = new(
        @"(?:pManager\.Add\w+Parameter\(\s*""(?<name>[^""]+)""|(?<net>RegisterNetOutput\())",
        RegexOptions.Compiled);

    /// <summary>Outputs the Net output draws itself: the family curves and the marked ends.</summary>
    private static readonly HashSet<string> Duplicates = new(StringComparer.Ordinal)
    {
        "FamilyA", "FamilyB", "CurvesA", "CurvesB", "A", "B", "UCurves", "VCurves", "Geodesics", "LathEnds", "FreeEnds",
    };

    [Fact]
    public void EveryNetComponent_HidesThePreviewOfTheCurvesTheNetDraws()
    {
        var dir = Path.Combine(Root(), "src", "Mite.Grasshopper", "Components");
        int components = 0;
        foreach (var file in Directory.GetFiles(dir, "*Component.cs"))
        {
            string s = File.ReadAllText(file);
            int start = s.IndexOf("RegisterOutputParams", StringComparison.Ordinal);
            if (start < 0 || !s.Contains("RegisterNetOutput(")) continue;
            components++;
            // the output list in order (RegisterNetOutput adds one), stopping at the end of the method
            int end = s.IndexOf("protected override void SolveInstance", start, StringComparison.Ordinal);
            string body = s.Substring(start, (end < 0 ? s.Length : end) - start);
            var names = new List<string>();
            foreach (Match m in OutputRx.Matches(body))
                names.Add(m.Groups["net"].Success ? "Net" : m.Groups["name"].Value);
            var hidden = Regex.Matches(body, @"HideDuplicatePreviews\(pManager((?:,\s*\d+)+)\)").Cast<Match>()
                .SelectMany(m => m.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => int.Parse(x.Trim())))
                .ToHashSet();
            Assert.True(hidden.Count > 0, Path.GetFileName(file) + ": a component with a Net output hides the previews the Net duplicates");
            var expected = names.Select((n, i) => (n, i)).Where(x => Duplicates.Contains(x.n)).Select(x => x.i).ToHashSet();
            Assert.True(expected.SetEquals(hidden),
                Path.GetFileName(file) + $": hidden [{string.Join(", ", hidden.OrderBy(i => i))}] vs the duplicates [{string.Join(", ", expected.OrderBy(i => i).Select(i => i + " " + names[i]))}]");
            // never the Net itself, never the report or the mesh
            foreach (int i in hidden) Assert.True(i < names.Count && names[i] != "Net" && names[i] != "Report" && names[i] != "Mesh", Path.GetFileName(file) + ": index " + i);
        }
        Assert.Equal(7, components); // Asymptotic, Geodesic, Conjugate, Chebyshev Net, Net Kinetics, Kinetic State, Mite Net
        // the helper is Grasshopper's own: HideParameter sets the output's preview off by default
        Assert.Contains("pManager.HideParameter(i)", Source("MiteComponent.cs"));
    }
}
