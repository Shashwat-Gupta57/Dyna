using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Dyna.App;

/// <summary>An app on one day.</summary>
public sealed class AppUse
{
    /// <summary>For its icon.</summary>
    public string Program { get; set; } = "";
    public double Seconds { get; set; }
    /// <summary>Percent of a full battery, while it was in front.</summary>
    public double Battery { get; set; }
    /// <summary>Seconds by the name of the window or tab.</summary>
    public Dictionary<string, double> Windows { get; set; } = [];
}

/// <param name="Minute">Of the day.</param>
public sealed record BatteryPoint(int Minute, int Percent, bool PluggedIn);

/// <summary>What is known of one day.</summary>
public sealed class DayUse
{
    const int MostWindows = 60, Apart = 10;

    /// <summary>By name, because the folder of some apps changes with each update.</summary>
    public Dictionary<string, AppUse> Apps { get; set; } = [];
    public List<BatteryPoint> Battery { get; set; } = [];

    internal double Total => Apps.Values.Sum(a => a.Seconds);

    internal void Add(string name, string program, string? window, double seconds)
    {
        if (!Apps.TryGetValue(name, out var app)) Apps[name] = app = new();
        app.Program = program;
        app.Seconds += seconds;
        if (window is not null) app.Windows[window] = app.Windows.GetValueOrDefault(window) + seconds;
    }

    /// <summary>Only when something has changed, and now and then, so that a time without points means that the PC was off.</summary>
    internal void Look(int minute, int percent, bool pluggedIn)
    {
        if (Battery.Count == 0 || Battery[^1] is var last && (last.Percent != percent || last.PluggedIn != pluggedIn || minute - last.Minute >= Apart)) Battery.Add(new(minute, percent, pluggedIn));
    }

    /// <summary>Some apps change the name of their window all the time. The shortest are dropped; their time still counts for the app.</summary>
    internal void Trim()
    {
        foreach (var app in Apps.Values.Where(a => a.Windows.Count > MostWindows)) app.Windows = app.Windows.OrderByDescending(w => w.Value).Take(MostWindows / 2).ToDictionary();
    }
}

/// <summary>Shares out what the battery loses among the apps that were in front meanwhile. Batteries tell a new level only every few seconds to minutes.</summary>
sealed class Drain
{
    readonly Dictionary<string, double> waiting = [];
    double? level;

    /// <param name="app">Null while nobody is there: what is lost then belongs to no app.</param>
    public void Use(string? app, double seconds) => waiting[app ?? ""] = waiting.GetValueOrDefault(app ?? "") + seconds;

    public Dictionary<string, double> Look(double now, bool pluggedIn)
    {
        var shares = new Dictionary<string, double>();
        if (now == level && !pluggedIn) return shares;
        double all = waiting.Values.Sum();
        if (!pluggedIn && level - now is > 0 and var lost && all > 0)
            foreach (var (app, seconds) in waiting.Where(w => w.Key.Length > 0)) shares[app] = lost * seconds / all;
        waiting.Clear();
        level = now;
        return shares;
    }

    /// <summary>The PC was asleep.</summary>
    public void Forget()
    {
        waiting.Clear();
        level = null;
    }
}

/// <summary>Which app, window and tab is in front, and for how long: names and times that Windows tells, never pictures of the screen. It stays on this PC, in one file for each day. Only for the interface thread.</summary>
static partial class ScreenTime
{
    public const string PrivateWindow = "Private window";
    const int Away = 180_000, KeptDays = 30;
    static readonly Drain drain = new();
    static DayUse today = new();
    static DateOnly date;
    static long last, nextSave, nextBattery;
    static (nint Window, string? Program, string Name) front;
    static HashSet<string>? browsers;

    /// <summary>The uninstaller knows this folder too.</summary>
    internal static string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dyna", "screentime");

    public static void Tick(long now)
    {
        if (now - last < 1000) return;
        double seconds = (now - last) / 1000.0;
        bool slept = seconds > 10; // or Dyna has just started
        last = now;
        if (!Settings.Current.ScreenTime) return;
        if (DateOnly.FromDateTime(DateTime.Now) != date) Begin();
        if (slept)
        {
            drain.Forget();
            seconds = 0;
        }

        // With a film, nobody touches anything. Players ask Windows to keep the screen on then, music doesn't.
        bool here = Desktop.IdleFor < Away || Desktop.IsScreenKeptOn;
        var (window, title) = Desktop.Front();
        if (window != front.Window) front = Desktop.ProgramInFront(window) is { } program ? (window, program, SensorWatch.NameOf(program)) : (window, null, "");
        bool counts = here && front.Program is { } p && !IsLocked(p);
        if (counts && seconds > 0) today.Add(front.Name, front.Program!, Settings.Current.WindowNames ? NameOf(title, front.Name, IsBrowser(front.Program!)) : null, seconds);
        drain.Use(counts ? front.Name : null, seconds);

        if (now >= nextBattery && Desktop.Battery() is { } battery)
        {
            nextBattery = now + 5000;
            today.Look((int)DateTime.Now.TimeOfDay.TotalMinutes, (int)Math.Round(battery.Percent), battery.PluggedIn);
            foreach (var (app, percent) in drain.Look(battery.Percent, battery.PluggedIn))
                if (today.Apps.TryGetValue(app, out var use)) use.Battery += percent;
        }
        if (now < nextSave) return;
        nextSave = now + 60_000;
        Save();
    }

    static bool IsLocked(string program) => Path.GetFileName(program).ToLowerInvariant() is "lockapp.exe" or "logonui.exe" || program.EndsWith(".scr", StringComparison.OrdinalIgnoreCase);

    static bool IsBrowser(string program) => (browsers ??= [.. Browsers.Find().Select(b => b.Exe.ToLowerInvariant())]).Contains(program.ToLowerInvariant());

    /// <summary>The title without the name of the app, and without counters and signs that change all the time.</summary>
    internal static string? NameOf(string title, string app, bool isBrowser)
    {
        title = Signs().Replace(title.Replace("\u200B", ""), "").Trim();
        if (title.Length == 0 || title == app) return null;
        int cut = new[] { " - ", " – ", " — " }.Max(s => title.LastIndexOf(s, StringComparison.Ordinal));
        var end = cut < 0 ? title : title[(cut + 3)..].Trim();
        bool isApp = app.StartsWith(end, StringComparison.OrdinalIgnoreCase) || end.EndsWith(" " + app, StringComparison.OrdinalIgnoreCase);
        if (isBrowser)
        {
            // A normal window ends with the plain name of the browser. Private ones add a word, in the language of the PC, so whatever is different isn't kept.
            if (!isApp || title.Contains("[InPrivate]", StringComparison.OrdinalIgnoreCase)) return PrivateWindow;
            if (cut < 0) return null;
            title = EdgeExtras().Replace(title[..cut], "").Trim();
        }
        else if (isApp && cut > 0) title = title[..cut].Trim();
        return title.Length == 0 ? null : title.Length > 120 ? title[..120] : title;
    }

    [GeneratedRegex(@"^(\(\d+\+?\)\s*|[\u2800-\u28FF●•*✱✳✶✻✽✢·]\s*)+")]
    private static partial Regex Signs();

    /// <summary>Its profile, and how many other tabs there are.</summary>
    [GeneratedRegex(@"( and \d+ more pages?)?( - (Personal|Work|Profile \d+))$")]
    private static partial Regex EdgeExtras();

    /// <summary>1 h 5 min.</summary>
    public static string Text(double seconds)
    {
        int minutes = (int)(seconds / 60);
        return minutes < 1 ? "under 1 min" : minutes < 60 ? $"{minutes} min" : minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60} min";
    }

    // ---- The files

    static string FileOf(DateOnly day) => Path.Combine(Folder, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".json");

    static void Begin()
    {
        if (date != default) Save();
        date = DateOnly.FromDateTime(DateTime.Now);
        today = Read(date) ?? new();
        try
        {
            if (!Directory.Exists(Folder)) return;
            foreach (var file in Directory.GetFiles(Folder, "*.json"))
                if (DateOnly.TryParseExact(Path.GetFileNameWithoutExtension(file), "yyyy-MM-dd", out var day) && day < date.AddDays(-KeptDays)) File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // tried again tomorrow
    }

    /// <summary>Null when nothing was counted.</summary>
    public static DayUse? Of(DateOnly day) => day == date ? today : Read(day);

    static DayUse? Read(DateOnly day)
    {
        try
        {
            var use = JsonSerializer.Deserialize<DayUse>(File.ReadAllText(FileOf(day)));
            if (use is null || use.Apps is null || use.Battery is null || use.Apps.Values.Any(a => a?.Windows is null)) return null;
            return use;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    /// <summary>First beside the old file, so that a PC that goes off meanwhile doesn't lose the day.</summary>
    public static void Save()
    {
        if (date == default) return;
        today.Trim();
        try
        {
            Directory.CreateDirectory(Folder);
            var file = FileOf(date);
            File.WriteAllText(file + ".new", JsonSerializer.Serialize(today));
            File.Move(file + ".new", file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // tried again in a minute
    }

    public static void Delete()
    {
        today = new();
        drain.Forget();
        if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
    }
}
