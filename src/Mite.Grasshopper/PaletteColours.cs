using System;
using System.Collections.Generic;
using System.Drawing;
using Mite.Core.Display;

namespace Mite.Grasshopper;

/// <summary>Mite.Core's palette (black, white and neon) as System.Drawing colours.</summary>
internal static class PaletteColours
{
    public static Color ToColor(this Rgb c) => Color.FromArgb(c.R, c.G, c.B);
    public static Rgb ToRgb(this Color c) => new Rgb(c.R, c.G, c.B);
    public static Color Utilization(double u) => MitePalette.Utilization(u).ToColor();
    public static Color Diverging(double t) => MitePalette.Sample(MitePalette.Diverging, t).ToColor();
    public static Color Sequential(double t) => MitePalette.Sample(MitePalette.Sequential, t).ToColor();

    /// <summary>
    /// The theme to draw in the viewport a pipeline is painting: Light or Dark
    /// by the lightness of the background it clears to (the four corners of a
    /// solid or gradient fill, per display mode; <see cref="ViewportPalette.ThemeFor(IEnumerable{Rgb})"/>).
    /// Falls back to the application-wide viewport background colour.
    /// </summary>
    public static Theme ThemeOf(Rhino.Display.DisplayPipeline? pipeline)
    {
        try
        {
            var attr = pipeline?.DisplayPipelineAttributes;
            if (attr != null)
            {
                attr.GetFill(out Color tl, out Color bl, out Color tr, out Color br);
                return ViewportPalette.ThemeFor(new[] { tl.ToRgb(), bl.ToRgb(), tr.ToRgb(), br.ToRgb() });
            }
        }
        catch (Exception) { /* a pipeline without attributes (e.g. printing): use the application setting */ }
        return ThemeOfApplication();
    }

    /// <summary>The theme for Rhino's application-wide viewport background (used by the bake, which has no pipeline).</summary>
    public static Theme ThemeOfApplication()
    {
        try { return ViewportPalette.ThemeFor(Rhino.ApplicationSettings.AppearanceSettings.ViewportBackgroundColor.ToRgb()); }
        catch (Exception) { return Theme.Light; }
    }

    /// <summary>A viewport role's colour in a theme.</summary>
    public static Color Viewport(ViewportRole role, Theme theme) => ViewportPalette.Colour(role, theme).ToColor();
}
