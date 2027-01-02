using System.IO;
using System.Text.RegularExpressions;

namespace Dyna.App;

/// <summary>An open window, as far as it matters for what plays in it.</summary>
/// <param name="Ids">What Windows calls its app: a window of a Store app and one of Chrome have a name of their own.</param>
readonly record struct AppWindow(Area Place, string Program, IReadOnlyList<string> Ids, string Title);

/// <summary>
/// Whether the window something plays in can be seen. When that can't be told, it counts as not seen: then the audio island is there, as it is without this.
/// Only for the interface thread.
/// </summary>
static partial class OnScreen
{
    /// <summary>A few pixels beside another window are not seeing it. Two limits, so that a window at the limit doesn't make the island come and go.</summary>
    const double Enough = 0.3, TooLittle = 0.2;

    static readonly Dictionary<nint, (int Process, string Program, string[] Ids)> known = [];
    static HashSet<string>? browsers;

    /// <summary>The windows as they are now, for one look at everything that plays.</summary>
    public static Func<Media, bool, bool> Look()
    {
        var all = Desktop.Windows(_ => false); // from the top down
        foreach (var gone in known.Keys.Except(all).ToList()) known.Remove(gone);
        var windows = all.Where(w => !Desktop.IsOverlay(w)).Select(w => Desktop.PlaceOf(w) is { } place && About(w) is { } app ? new AppWindow(place, app.Program, app.Ids, Desktop.TitleOf(w)) : default).Where(w => w.Ids is not null).ToList();
        var screens = Desktop.Screens();
        browsers ??= [.. Browsers.Find().Select(b => Path.GetFileName(b.Exe).ToLowerInvariant())];
        return (media, was) => IsSeen(media, was, windows, screens, browsers);
    }

    static (int Process, string Program, string[] Ids)? About(nint window)
    {
        int process = Desktop.ProcessOf(window);
        if (known.TryGetValue(window, out var about) && about.Process == process) return about;
        if (Desktop.ProgramInFront(window) is not { } program) return null;
        return known[window] = (process, program, [.. new[] { Desktop.AppOfWindow(window), Desktop.AppOfProcess(process) }.OfType<string>()]);
    }

    /// <param name="was">Whether it was seen the last time.</param>
    /// <param name="windows">From the top down.</param>
    internal static bool IsSeen(Media media, bool was, IReadOnlyList<AppWindow> windows, IReadOnlyList<Area> screens, IReadOnlySet<string> browsers)
    {
        if (media.Floats) return true; // the little window above all others
        for (int i = 0; i < windows.Count; i++)
            if (Plays(media, windows[i], browsers) && Uncovered(windows[i].Place, windows.Take(i).Select(w => w.Place), screens) >= (was ? TooLittle : Enough)) return true;
        return false;
    }

    /// <summary>A browser's window shows only one of its tabs, which gives the window its title.</summary>
    static bool Plays(Media media, AppWindow window, IReadOnlySet<string> browsers)
    {
        if (media.App.Length == 0 || !IsOf(media.App, window)) return false;
        if (media.Page is null && !browsers.Contains(Path.GetFileName(window.Program).ToLowerInvariant())) return true;
        var page = Plain(media.Page ?? media.Title);
        return page.Length > 0 && Plain(window.Title).Contains(page, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Apps are told by the name they have in Windows, by their program, or by something like com.squirrel.TIDAL.TIDAL, which has the program's name in it.</summary>
    internal static bool IsOf(string app, AppWindow window)
    {
        if (window.Ids.Contains(app, StringComparer.OrdinalIgnoreCase) || app.Equals(window.Program, StringComparison.OrdinalIgnoreCase)) return true;
        if (app.Contains('\\') && app.Contains(':')) return false; // a whole path is exact
        var program = Path.GetFileName(window.Program);
        if (Path.GetFileName(app).Equals(program, StringComparison.OrdinalIgnoreCase)) return true;
        var name = Letters(Path.GetFileNameWithoutExtension(program));
        return name.Length >= 4 && Letters(app).Contains(name);
    }

    static string Letters(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    /// <summary>Without the number of messages in front, which changes, and with single spaces, as browsers write it.</summary>
    static string Plain(string title) => Spaces().Replace(Number().Replace(title, ""), " ").Trim();

    [GeneratedRegex(@"^\s*\(\d+\+?\)\s*")] private static partial Regex Number();
    [GeneratedRegex(@"[\s\p{Cf}]+")] private static partial Regex Spaces();

    /// <summary>The part of a window that is on a monitor and under no other window, from 0 to 1.</summary>
    internal static double Uncovered(Area window, IEnumerable<Area> above, IReadOnlyList<Area> screens)
    {
        List<Area> left = [.. screens.Select(s => Common(window, s)).OfType<Area>()];
        foreach (var cover in above)
        {
            if (left.Count == 0) return 0;
            left = [.. left.SelectMany(piece => Without(piece, cover))];
        }
        return left.Sum(p => (double)p.Width * p.Height) / ((double)window.Width * window.Height);
    }

    static Area? Common(Area a, Area b)
    {
        int x = Math.Max(a.X, b.X), y = Math.Max(a.Y, b.Y), right = Math.Min(a.X + a.Width, b.X + b.Width), bottom = Math.Min(a.Y + a.Height, b.Y + b.Height);
        return right > x && bottom > y ? new(x, y, right - x, bottom - y) : null;
    }

    /// <summary>What is left of a piece: above, below, left and right of the cover.</summary>
    static IEnumerable<Area> Without(Area piece, Area cover)
    {
        if (Common(piece, cover) is not { } c) return [piece];
        return new Area[]
        {
            new(piece.X, piece.Y, piece.Width, c.Y - piece.Y), new(piece.X, c.Y + c.Height, piece.Width, piece.Y + piece.Height - c.Y - c.Height),
            new(piece.X, c.Y, c.X - piece.X, c.Height), new(c.X + c.Width, c.Y, piece.X + piece.Width - c.X - c.Width, c.Height),
        }.Where(p => p.Width > 0 && p.Height > 0);
    }
}
