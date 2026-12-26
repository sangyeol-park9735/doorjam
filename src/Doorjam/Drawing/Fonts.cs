namespace Doorjam.Drawing;

/// <summary>Lettering for the canvases. A browser has no system fonts to fall back on, so these travel with the app.</summary>
public static class Fonts
{
    public static readonly SKTypeface Tall = Open("BarlowCondensed-Bold.ttf");
    public static readonly SKTypeface Plain = Open("Barlow-SemiBold.ttf");

    private static SKTypeface Open(string file)
    {
        using var s = typeof(Fonts).Assembly.GetManifestResourceStream(file);
        return s is null ? SKTypeface.Default : SKTypeface.FromStream(s);
    }
}
