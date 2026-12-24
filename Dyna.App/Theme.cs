using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dyna.App;

/// <summary>Of the islands: black as Dyna's icon, a softer graphite, see-through glass, a dark tint of the wallpaper, or liquid glass (<see cref="LiquidGlass"/>).</summary>
public enum IslandLook { Black, Graphite, Glass, Wallpaper, Liquid }

/// <summary>
/// The accent colour and the islands' colour (Settings > Customisation > Theme). The styles look them up as they change (DynamicResource), so
/// islands that are out change at once; what code colours with them changes with the next island.
/// </summary>
static class Theme
{
    /// <summary>Null: Windows' own accent colour.</summary>
    internal static readonly (string Name, Color? Colour)[] Accents =
    [
        ("Dyna", Color.FromRgb(0x30, 0xD1, 0x58)), ("Windows", null), ("Blue", Color.FromRgb(0x0A, 0x84, 0xFF)), ("Purple", Color.FromRgb(0xBF, 0x5A, 0xF2)),
        ("Pink", Color.FromRgb(0xFF, 0x37, 0x5F)), ("Orange", Color.FromRgb(0xFF, 0x9F, 0x0A)), ("Red", Color.FromRgb(0xFF, 0x45, 0x3A)), ("Teal", Color.FromRgb(0x40, 0xC8, 0xE0)),
    ];

    public static void Apply()
    {
        var accent = AccentOf(Settings.Current.Accent);
        Set("Accent", accent);
        Set("AccentFaint", Color.FromArgb(0x24, accent.R, accent.G, accent.B)); // behind tinted buttons
        var (back, edge) = Settings.Current.IslandLook switch
        {
            IslandLook.Graphite => (Color.FromRgb(0x1C, 0x1C, 0x1E), Color.FromRgb(0x3A, 0x3A, 0x3C)),
            IslandLook.Glass => (Color.FromArgb(0xB8, 0x0B, 0x0B, 0x0C), Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            IslandLook.Wallpaper when WallpaperColour() is { } tint => (Darkened(tint, 0x30), Darkened(tint, 0x58)),
            IslandLook.Liquid => (Color.FromArgb(LiquidLens.Tint, 0x08, 0x08, 0x0A), Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
            _ => (Color.FromRgb(0x0B, 0x0B, 0x0C), Color.FromRgb(0x2A, 0x2A, 0x2C)),
        };
        Set("IslandBack", back);
        Set("IslandEdge", edge);
        bool liquid = Settings.Current.IslandLook == IslandLook.Liquid; // brighter on it, and see-through
        Set("IslandMuted", liquid ? Color.FromRgb(0xDC, 0xDC, 0xE2) : Color.FromRgb(0xA1, 0xA1, 0xA8));
        Set("IslandTray", liquid ? Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF) : Color.FromRgb(0x1E, 0x1E, 0x20));
    }

    internal static Color AccentOf(string name) => Accents.FirstOrDefault(a => a.Name == name) switch
    {
        (_, { } colour) => colour,
        ("Windows", null) => WindowsAccent() ?? Accents[0].Colour!.Value,
        _ => Accents[0].Colour!.Value,
    };

    static Color? WindowsAccent()
    {
        try
        {
            var c = new global::Windows.UI.ViewManagement.UISettings().GetColorValue(global::Windows.UI.ViewManagement.UIColorType.AccentLight1); // the light one reads on black
            return Color.FromRgb(c.R, c.G, c.B);
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException) { return null; }
    }

    // shortcut: the wallpaper is read when the theme is applied (at start and in the settings), not when it changes later. Upgrade with a watch on the file.
    /// <summary>The wallpaper's average colour, from Windows' own copy of it, read small. Null without one.</summary>
    static Color? WallpaperColour()
    {
        string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
        try
        {
            var small = new BitmapImage();
            small.BeginInit();
            (small.UriSource, small.DecodePixelWidth, small.CacheOption) = (new Uri(file), 32, BitmapCacheOption.OnLoad);
            small.EndInit();
            var pixels = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
            var bytes = new byte[pixels.PixelWidth * pixels.PixelHeight * 4];
            pixels.CopyPixels(bytes, pixels.PixelWidth * 4, 0);
            long r = 0, g = 0, b = 0, n = bytes.Length / 4;
            for (int i = 0; i < bytes.Length; i += 4) (b, g, r) = (b + bytes[i], g + bytes[i + 1], r + bytes[i + 2]);
            return Color.FromRgb((byte)(r / n), (byte)(g / n), (byte)(b / n));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or System.Runtime.InteropServices.COMException) { return null; }
    }

    /// <summary>The same hue, so dark that white text reads on it: its brightest channel at this much.</summary>
    internal static Color Darkened(Color c, byte brightest)
    {
        double scale = brightest / (double)Math.Max((byte)1, Math.Max(c.R, Math.Max(c.G, c.B)));
        return Color.FromRgb((byte)(c.R * scale), (byte)(c.G * scale), (byte)(c.B * scale));
    }

    /// <summary>A new brush: the styles take it at once (DynamicResource); what code makes takes it from then on.</summary>
    static void Set(string key, Color colour)
    {
        var brush = new SolidColorBrush(colour);
        brush.Freeze();
        Application.Current.Resources[key] = brush;
    }
}
