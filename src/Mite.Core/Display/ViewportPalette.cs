using System;
using System.Collections.Generic;
using System.Linq;

// The palette as the Rhino viewport sees it: which theme to draw on a given
// background, and the roles a Grasshopper preview of a net needs (families,
// end marks, joints) and a bake writes to layers.
//
// Sources
// - W3C WCAG 2.1, SC 1.4.11 Non-text Contrast and its Understanding page:
//   graphical objects that must be perceived (the lines of a line graph) need
//   3:1 against the adjacent colour; on a gradient or a varying background
//   the least-contrasting area decides, and an area below 3:1 is to be
//   assumed invisible. Thin lines are rendered fainter than their colour and
//   should exceed the requirement.
// - Stone 2006, "Choosing Colors for Data Visualization" (Perceptual Edge):
//   legibility of a symbol, text or line is the difference in value
//   (lightness) between it and its background; hue and chroma differences
//   "do not contribute at all"; grey supporting marks on white are the most
//   effective foundation for a colour palette.
// - CIE 15:2004: L* = 50 is the middle of the lightness scale (relative
//   luminance Y = 0.1842); the theme switch sits there.
// - McNeel, RhinoCommon: DisplayPipelineAttributes.GetFill returns the four
//   corner colours the frame buffer is cleared with (solid or gradient), per
//   display mode; AppearanceSettings.ViewportBackgroundColor is the
//   application-wide default; LayerTable.AddPath creates "Mite::A" with a
//   colour and leaves existing layers' colours alone.
//
// Finding (ViewportPaletteTests.ContrastTable): against a mid grey the neon
// families of either theme have almost no lightness contrast — family B's
// relative luminance (0.23 light, 0.26 dark) is that of sRGB grey 131 / 139 —
// so on Rhino's grey viewport the lines are told apart by hue and by their
// 2 px width, not by value; a white or black viewport background gives
// 3.8 / 6.1 : 1 for B and 6.6 / 5.0 : 1 for A.

namespace Mite.Core.Display;

/// <summary>What a net preview draws in the viewport.</summary>
public enum ViewportRole
{
    /// <summary>Family A laths.</summary>
    FamilyA,
    /// <summary>Family B laths.</summary>
    FamilyB,
    /// <summary>Family G laths (geodesic diagonals), when a consumer draws them.</summary>
    FamilyG,
    /// <summary>Marks: T-junction ends (ink on a light viewport, neon yellow on a dark one).</summary>
    Mark,
    /// <summary>Warnings: free lath ends.</summary>
    Warn,
    /// <summary>Joint dots (the crossings), in ink.</summary>
    Joint,
}

/// <summary>
/// Mite's palette for the Rhino viewport: picks the light or dark theme from
/// the background a display pipeline clears to, names the colour of every
/// preview role, and the layer paths a bake writes the families to.
/// </summary>
public static class ViewportPalette
{
    /// <summary>CIE L* at which a background counts as light (the middle of the lightness scale).</summary>
    public const double LightnessThreshold = 50.0;

    /// <summary>Layer path of a baked family: "Mite::A" / "Mite::B" (Rhino's "::" separator).</summary>
    public static string LayerPath(ViewportRole family) => family switch
    {
        ViewportRole.FamilyA => "Mite::A",
        ViewportRole.FamilyB => "Mite::B",
        ViewportRole.FamilyG => "Mite::G",
        _ => throw new ArgumentOutOfRangeException(nameof(family), "Only lath families are baked to layers."),
    };

    /// <summary>The theme to draw on a solid background: Light when its L* ≥ 50, else Dark.</summary>
    public static Theme ThemeFor(Rgb background) =>
        ColourScience.Lightness(background) >= LightnessThreshold ? Theme.Light : Theme.Dark;

    /// <summary>
    /// The theme to draw on a gradient background given by its corner colours:
    /// the mean L* of the corners decides. An empty list gives Light.
    /// </summary>
    public static Theme ThemeFor(IEnumerable<Rgb> corners)
    {
        double sum = 0; int n = 0;
        foreach (var c in corners) { sum += ColourScience.Lightness(c); n++; }
        return n == 0 || sum / n >= LightnessThreshold ? Theme.Light : Theme.Dark;
    }

    /// <summary>The colour of a preview role in a theme.</summary>
    public static Rgb Colour(ViewportRole role, Theme t) => role switch
    {
        ViewportRole.FamilyA => MitePalette.FamilyA(t),
        ViewportRole.FamilyB => MitePalette.FamilyB(t),
        ViewportRole.FamilyG => MitePalette.FamilyG(t),
        ViewportRole.Mark => t == Theme.Light ? MitePalette.Ink(Theme.Light) : Rgb.FromHex("#d9ff00"),
        ViewportRole.Warn => MitePalette.Warn(t),
        ViewportRole.Joint => MitePalette.Ink(t),
        _ => throw new ArgumentOutOfRangeException(nameof(role)),
    };

    /// <summary>The colour of a preview role on a given background (theme chosen by <see cref="ThemeFor(Rgb)"/>).</summary>
    public static Rgb Colour(ViewportRole role, Rgb background) => Colour(role, ThemeFor(background));

    /// <summary>All roles.</summary>
    public static IEnumerable<ViewportRole> Roles => (ViewportRole[])Enum.GetValues(typeof(ViewportRole));

    /// <summary>WCAG contrast ratio of a role's colour against a background, in the theme the background selects.</summary>
    public static double Contrast(ViewportRole role, Rgb background) =>
        ColourScience.ContrastRatio(Colour(role, background), background);

    /// <summary>
    /// The least contrast of the lath families (A and B) against a background,
    /// in the theme the background selects — WCAG's least-contrasting-area
    /// reading applied to the two line colours.
    /// </summary>
    public static double FamilyContrast(Rgb background) =>
        Math.Min(Contrast(ViewportRole.FamilyA, background), Contrast(ViewportRole.FamilyB, background));

    /// <summary>
    /// The least contrast of the families over the corners of a gradient
    /// background, in the theme the corners select.
    /// </summary>
    public static double FamilyContrast(IReadOnlyList<Rgb> corners)
    {
        if (corners.Count == 0) return FamilyContrast(MitePalette.Paper(Theme.Light));
        var t = ThemeFor(corners);
        return corners.Min(c => Math.Min(ColourScience.ContrastRatio(Colour(ViewportRole.FamilyA, t), c),
                                         ColourScience.ContrastRatio(Colour(ViewportRole.FamilyB, t), c)));
    }
}
