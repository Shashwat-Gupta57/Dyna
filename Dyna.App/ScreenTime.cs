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
/// <param name="Last">The PC went off or to sleep then.</param>
public sealed record BatteryPoint(int Minute, int Percent, bool PluggedIn, bool Last = false);

/// <summary>An app was open, or in front with this window, from one second of the day to another.</summary>
public sealed record Span(string App, string Title, int From, int To);

/// <summary>One day, added up.</summary>
public sealed class DayUse
{
    /// <summary>By name, because the folder of some apps changes with each update.</summary>
    public Dictionary<string, AppUse> Apps { get; set; } = [];
    public List<BatteryPoint> Battery { get; set; } = [];

    /// <summary>In the order they came. Days of 2.3.0 have none.</summary>
    internal List<Span> Front { get; } = [];
    internal List<Span> Open { get; } = [];

    internal double Total => Apps.Values.Sum(a => a.Seconds);

    AppUse App(string name)
    {
        if (!Apps.TryGetValue(name, out var app)) Apps[name] = app = new();
        return app;
    }

    /// <summary>Adds what a journal tells. Every line goes on until the next one.</summary>
    /// <param name="until">Seconds of the day, for a day that isn't over.</param>
    internal DayUse Add(IEnumerable<string> journal, int? until = null)
    {
        var drain = new Drain();
        (string App, string Title)? front = null;
        (int Percent, bool PluggedIn)? battery = null;
        var since = new Dictionary<string, int>(); // the apps that are open
        bool on = false;
        int last = 0;
        foreach (var line in journal)
        {
            var parts = line.Split('\t');
            if (parts.Length < 2 || Journal.SecondOf(parts[0]) is not { } at) continue; // cut off when the power went
            Advance(at);
            switch (parts[1])
            {
                case "open" when parts.Length > 3:
                    App(parts[2]).Program = parts[3];
                    since.TryAdd(parts[2], at);
                    break;
                case "close" when parts.Length > 2: Close(parts[2], at); break;
                case "front" when parts.Length > 3: front = (parts[2], parts[3]); break;
                case "away": front = null; break;
                case "battery" when parts.Length > 2 && int.TryParse(parts[2], out int percent):
                    battery = (percent, parts.Length > 3);
                    Battery.Add(new(at / 60, percent, parts.Length > 3));
                    foreach (var (app, lost) in drain.Look(percent, parts.Length > 3)) App(app).Battery += lost;
                    break;
                case var mark when Journal.IsMark(mark):
                    if (on) Off(at);
                    on = Journal.IsBegin(mark);
                    break;
            }
        }
        if (until is { } now && on)
        {
            Advance(now);
            Off(now);
        }
        foreach (var unused in Apps.Where(a => a.Value.Seconds == 0).ToList()) Apps.Remove(unused.Key); // only open
        return this;

        void Advance(int at)
        {
            int seconds = Math.Max(0, at - last); // less when the clock was set back
            last = at;
            if (!on || seconds == 0) return;
            drain.Use(front?.App, seconds);
            if (front is not { } use) return;
            if (Front.Count > 0 && Front[^1] is var before && before.To == at - seconds && (before.App, before.Title) == use) Front[^1] = before with { To = at };
            else Front.Add(new(use.App, use.Title, at - seconds, at));
            var app = App(use.App);
            app.Seconds += seconds;
            if (use.Title.Length > 0) app.Windows[use.Title] = app.Windows.GetValueOrDefault(use.Title) + seconds;
        }

        void Close(string app, int at)
        {
            if (since.Remove(app, out int from) && at > from) Open.Add(new(app, "", from, at));
        }

        void Off(int at)
        {
            foreach (var app in since.Keys.ToList()) Close(app, at);
            if (battery is { } b) Battery.Add(new(at / 60, b.Percent, b.PluggedIn, Last: true));
            drain.Forget();
            (front, battery) = (null, null);
        }
    }
}

/// <summary>From when to when an app was used, as a person would tell it: a quick look at something else in between doesn't count.</summary>
static class Sessions
{
    const int Short = 60;

    /// <summary>With the title that was there the longest.</summary>
    public static List<Span> Of(IEnumerable<Span> front, int from, int to)
    {
        var parts = front.Where(s => s.To > from && s.From < to).Select(s => s with { From = Math.Max(s.From, from), To = Math.Min(s.To, to) }).ToList();
        var runs = Join(parts.Select(p => new List<Span> { p }), gap: 0).Where(r => r[^1].To - r[0].From >= Short);
        return [.. Join(runs, gap: Short).Select(r => new Span(r[0].App, r.GroupBy(s => s.Title).MaxBy(g => g.Sum(s => s.To - s.From))!.Key, r[0].From, r[^1].To))];
    }

    /// <summary>Those of the same app that follow each other.</summary>
    static List<List<Span>> Join(IEnumerable<List<Span>> runs, int gap)
    {
        var joined = new List<List<Span>>();
        foreach (var run in runs)
            if (joined.Count > 0 && joined[^1][^1] is var last && last.App == run[0].App && run[0].From - last.To <= gap) joined[^1].AddRange(run);
            else joined.Add([.. run]);
        return joined;
    }
}

/// <summary>
/// Turns what is seen every second into lines, one for each change: an app opened or closed, another window or tab in front, the battery.
/// Together they tell what was open and in front at any moment. Each line is the time, what happened, and to what, with tabs between.
/// </summary>
/// <param name="write">The second of the day, and the rest of the line.</param>
sealed class Journal(Action<int, string> write)
{
    public const string Started = "Dyna started", Startup = "startup", Awake = "awake", NewDay = "new day", Hidden = "hidden";
    const int Settled = 3; // titles that keep changing, such as a progress or a clock, would fill the file
    readonly HashSet<string> open = [];
    readonly Dictionary<int, WindowSeen> placed = [];
    readonly Dictionary<int, Area> moving = [];
    string order = "", screens = "";
    (string App, string Title, int? Window)? front;
    (string Title, int Since)? next;
    (int Percent, bool PluggedIn)? battery;
    bool away;

    static string Mark(string what) => $"======{what}======";
    internal static bool IsMark(string kind) => kind.StartsWith("======");
    internal static bool IsBegin(string mark) => mark.Trim('=') is Started or Startup or Awake or NewDay;
    internal static string TimeOf(int second) => $"{second / 3600:00}:{second / 60 % 60:00}:{second % 60:00}"; // up to 24:00:00
    internal static int? SecondOf(string time) =>
        time.Split(':') is [var h, var m, var s] && int.TryParse(h, out int hour) && int.TryParse(m, out int minute) && int.TryParse(s, out int second) ? hour * 3600 + minute * 60 + second : null;

    /// <summary>The PC or Dyna starts or stops, with it everything begins anew: all apps count as closed.</summary>
    public void Break(int at, string what)
    {
        write(at, Mark(what));
        open.Clear();
        placed.Clear();
        moving.Clear();
        (order, screens) = ("", "");
        (front, next, battery, away) = (null, null, null, false);
    }

    /// <param name="app">In front, or null while nobody is there.</param>
    /// <param name="apps">All that have a window, with their programs.</param>
    /// <param name="window">The number of the one in front.</param>
    /// <param name="windows">From the front to the back.</param>
    public void Look(int at, string? app, string title, IReadOnlyDictionary<string, string> apps, (int Percent, bool PluggedIn)? power, int? window = null, IReadOnlyList<WindowSeen>? windows = null, string monitors = "")
    {
        foreach (var gone in open.Where(o => !apps.ContainsKey(o)).ToList())
        {
            open.Remove(gone);
            write(at, $"close\t{gone}");
        }
        foreach (var (name, program) in apps)
            if (open.Add(name)) write(at, $"open\t{name}\t{program}");
        Arrange(at, windows ?? [], monitors);
        if (power is { } p && power != battery)
        {
            battery = power;
            write(at, $"battery\t{p.Percent}{(p.PluggedIn ? "\tplugged in" : "")}");
        }

        if (app is null)
        {
            if (!away) write(at, "away");
            (away, front, next) = (true, null, null);
            return;
        }
        if (front?.App == app && front?.Window == window)
        {
            if (front?.Title == title) { next = null; return; }
            if (next?.Title != title) next = (title, at);
            if (at - next!.Value.Since < Settled) return;
        }
        (away, front, next) = (false, (app, title, window), null);
        write(at, $"front\t{app}\t{title}{(window is null ? "" : $"\t{window}")}");
    }

    /// <summary>Where the windows are, and which is before which.</summary>
    void Arrange(int at, IReadOnlyList<WindowSeen> windows, string monitors)
    {
        if (monitors.Length > 0 && monitors != screens) write(at, $"screens\t{screens = monitors}");
        foreach (int gone in placed.Keys.Where(id => !windows.Any(w => w.Id == id)).ToList())
        {
            placed.Remove(gone);
            moving.Remove(gone);
            write(at, $"gone\t{gone}");
        }
        foreach (var now in windows)
        {
            bool known = placed.TryGetValue(now.Id, out var before);
            if (known && now.Hidden == before.Hidden && (now.Hidden || now.Place == before.Place))
            {
                moving.Remove(now.Id);
                continue;
            }
            // One that is being dragged is written where it is let go.
            if (known && !now.Hidden && !before.Hidden && (!moving.TryGetValue(now.Id, out var place) || place != now.Place))
            {
                moving[now.Id] = now.Place;
                continue;
            }
            moving.Remove(now.Id);
            placed[now.Id] = now;
            write(at, known && now.Hidden ? $"hide\t{now.Id}" : $"window\t{now.Id}\t{now.App}\t{(now.Hidden ? Hidden : now.Place)}");
        }
        var ids = string.Join(' ', windows.Where(w => !w.Hidden).Select(w => w.Id));
        if (ids != order) write(at, $"order\t{order = ids}");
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

/// <summary>
/// Which app, window and tab is in front, which are open, and where: names, times and places that Windows tells, never pictures of the screen.
/// It stays on this PC, in one file for each day. Only for the interface thread.
/// </summary>
static partial class ScreenTime
{
    public const string PrivateWindow = "Private window";
    const string Desk = "Desktop";
    const int Away = 180_000;
    internal const int KeptDays = 30;
    static readonly Journal journal = new((at, what) => Write(date, $"{Journal.TimeOf(at)}\t{what}\r\n"));
    static readonly Dictionary<nint, (string? Program, string Name, int Id)> windows = [];
    static int windowsSeen;
    static DateOnly date;
    static bool counting;
    static long last, nextBeat;
    static int lastSecond;
    static (nint Window, string? Program, string Name) front;
    static HashSet<string>? browsers;

    /// <summary>The uninstaller knows this folder too.</summary>
    internal static string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dyna", "screentime");

    static int Second => (int)DateTime.Now.TimeOfDay.TotalSeconds;

    public static void Tick(long now)
    {
        if (now - last < 1000) return;
        bool slept = counting && now - last > 10_000;
        last = now;
        if (!Settings.Current.ScreenTime)
        {
            Stop("counting switched off");
            return;
        }
        var day = DateOnly.FromDateTime(DateTime.Now);
        if (slept) journal.Break(lastSecond, "sleep"); // in the file of the day it began
        if (!counting) Begin(day, now < 300_000 ? Journal.Startup : Journal.Started); // since the PC was started
        else if (day != date)
        {
            if (!slept) journal.Break(86400, "midnight");
            Begin(day, slept ? Journal.Awake : Journal.NewDay);
        }
        else if (slept) journal.Break(Second, Journal.Awake);
        lastSecond = Second;

        var (window, title) = Desktop.Front();
        if (window != front.Window) front = Known(window);
        // With a film, nobody touches anything. Players ask Windows to keep the screen on then, music doesn't.
        bool here = front.Program is { } p && !IsLocked(p) && (Desktop.IdleFor < Away || Desktop.IsScreenKeptOn);
        var (apps, places) = Open();
        if (here && front.Name != Desk) apps[front.Name] = front.Program!;
        title = front.Name == Desk ? "" : !Settings.Current.WindowNames ? "" : NameOf(title, front.Name, here && IsBrowser(front.Program!)) ?? "";
        journal.Look(lastSecond, here ? front.Name : null, title, apps, Desktop.Battery() is { } b ? ((int)Math.Round(b.Percent), b.PluggedIn) : null,
            here && front.Name != Desk && windows.TryGetValue(Desktop.OwnerWindow(window), out var known) ? known.Id : null, places, string.Join(';', Desktop.Screens()));

        if (now < nextBeat) return;
        // Nothing is written, only the time of the file: if the power fails, this is when it was.
        nextBeat = now + 60_000;
        Write(date, "");
    }

    /// <summary>All apps count as closed from here on.</summary>
    public static void Stop(string why)
    {
        if (!counting) return;
        counting = false;
        journal.Break(Second, why);
    }

    /// <summary>Waits until everything is in the file.</summary>
    public static void Finish() => writing.Wait(3000);

    static void Begin(DateOnly day, string how)
    {
        if (!counting)
        {
            Finish(); // an end that was just written must be there
            Repair();
        }
        (date, counting) = (day, true);
        journal.Break(Second, how);
        try
        {
            if (!Directory.Exists(Folder)) return;
            foreach (var file in Directory.GetFiles(Folder))
                if (DayOf(file) is { } old && old < date.AddDays(-KeptDays)) File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // tried again tomorrow
    }

    /// <summary>The apps with a window. One that was seen stays, also on another virtual desktop, until it is closed.</summary>
    static (Dictionary<string, string> Apps, List<WindowSeen> Windows) Open()
    {
        var all = Desktop.Windows(windows.ContainsKey);
        foreach (var closed in windows.Keys.Except(all).ToList()) windows.Remove(closed);
        var apps = new Dictionary<string, string>();
        var places = new List<WindowSeen>();
        foreach (var window in all)
        {
            if (!windows.TryGetValue(window, out var app))
            {
                var (_, program, name) = Known(window);
                windows[window] = app = (program, name, ++windowsSeen);
            }
            if (app.Program is null || app.Name == Desk || IsLocked(app.Program)) continue;
            apps[app.Name] = app.Program;
            var place = Desktop.PlaceOf(window);
            places.Add(new(app.Id, app.Name, place ?? default, place is null));
        }
        return (apps, places);
    }

    static (nint, string?, string) Known(nint window)
    {
        if (Desktop.ProgramInFront(window) is not { } program) return (window, null, "");
        // The desktop, the taskbar, the Start menu and the like. Folders are windows of their own.
        bool shell = !IsLocked(program) && (program.Contains(@"\SystemApps\", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(program).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) && !Desktop.IsFolder(window));
        return (window, program, shell ? Desk : SensorWatch.NameOf(program).ReplaceLineEndings(" ").Replace('\t', ' '));
    }

    static bool IsLocked(string program) => Path.GetFileName(program).ToLowerInvariant() is "lockapp.exe" or "logonui.exe" || program.EndsWith(".scr", StringComparison.OrdinalIgnoreCase);

    static bool IsBrowser(string program) => (browsers ??= [.. Browsers.Find().Select(b => b.Exe.ToLowerInvariant())]).Contains(program.ToLowerInvariant());

    /// <summary>The title without the name of the app, and without counters and signs that change all the time.</summary>
    internal static string? NameOf(string title, string app, bool isBrowser)
    {
        title = Signs().Replace(title.Replace("\u200B", "").ReplaceLineEndings(" ").Replace('\t', ' '), "").Trim();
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

    static readonly Queue<(DateOnly Day, string Text)> unwritten = [];
    static Task writing = Task.CompletedTask;

    static string FileOf(DateOnly day, string type = ".txt") => Path.Combine(Folder, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + type);
    static DateOnly? DayOf(string file) => DateOnly.TryParseExact(Path.GetFileNameWithoutExtension(file), "yyyy-MM-dd", out var day) ? day : null;

    /// <summary>On another thread, because a disk may have to wake up. What can't be written now is kept for the next time.</summary>
    static void Write(DateOnly day, string text)
    {
        lock (unwritten) unwritten.Enqueue((day, text));
        writing = writing.ContinueWith(_ =>
        {
            for (; ; )
            {
                (DateOnly Day, string Text) line;
                lock (unwritten) if (!unwritten.TryPeek(out line)) return;
                try
                {
                    Directory.CreateDirectory(Folder);
                    if (line.Text.Length > 0) File.AppendAllText(FileOf(line.Day), line.Text);
                    else if (File.Exists(FileOf(line.Day))) File.SetLastWriteTime(FileOf(line.Day), DateTime.Now);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
                lock (unwritten) unwritten.Dequeue();
            }
        }, TaskScheduler.Default);
    }

    /// <summary>Without an end, the power failed or Dyna was killed. It is added, at the last time it was known to run.</summary>
    internal static void Repair()
    {
        try
        {
            if (!Directory.Exists(Folder) || Directory.GetFiles(Folder, "*.txt").Where(f => DayOf(f) is not null).Max() is not { } file) return;
            var end = File.ReadAllLines(file).LastOrDefault(l => l.Length > 0)?.Split('\t');
            if (end is [_, var kind, ..] && Journal.IsMark(kind) && !Journal.IsBegin(kind)) return;
            var at = File.GetLastWriteTime(file);
            int second = DateOnly.FromDateTime(at) == DayOf(file) ? (int)at.TimeOfDay.TotalSeconds : 86400;
            File.AppendAllText(file, $"\r\n{Journal.TimeOf(second)}\t======stopped without an end======\r\n"); // the last line may be cut off
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // that day then ends with its last line
    }

    /// <summary>Null when nothing was counted.</summary>
    public static DayUse? Of(DateOnly day)
    {
        if (day == date) Finish();
        var before = ReadOld(day);
        try { return (before ?? new()).Add(File.ReadLines(FileOf(day)), day == date && counting ? Second : null); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return before; }
    }

    /// <summary>For looking at any moment of it.</summary>
    internal static DeskHistory History(DateOnly day)
    {
        if (day == date) Finish();
        try { return new(File.ReadLines(FileOf(day)), day == date && counting ? Second : null); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new([]); }
    }

    /// <summary>On the disk, and for how many days.</summary>
    internal static (long Bytes, int Days) Size()
    {
        Finish();
        try
        {
            var files = new DirectoryInfo(Folder).GetFiles();
            return (files.Sum(f => f.Length), files.Select(f => DayOf(f.Name)).OfType<DateOnly>().Distinct().Count());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return default; } // there is none yet
    }

    /// <summary>Dyna 2.3.0 kept only sums. Can go when those days are over, at the end of January 2027.</summary>
    static DayUse? ReadOld(DateOnly day)
    {
        try
        {
            var use = JsonSerializer.Deserialize<DayUse>(File.ReadAllText(FileOf(day, ".json")));
            return use is null || use.Apps is null || use.Battery is null || use.Apps.Values.Any(a => a?.Windows is null) ? null : use;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    /// <summary>Counting begins anew with the next look.</summary>
    public static void Delete()
    {
        Stop("deleted");
        Finish();
        if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
    }
}
