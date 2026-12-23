using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace Dyna.App;

/// <summary>A focus session or a timer of the Clock app, as it was read.</summary>
/// <param name="Name">"Focus period (1 of 2)", or the timer's name such as "5 min".</param>
/// <param name="Live">Read from the Clock app's window just now, so that its buttons can be pressed. Otherwise counted on from memory.</param>
sealed record Countdown(string Key, bool Focus, string Name, TimeSpan Left, TimeSpan Total, bool Paused, long ReadAt, bool Live = true)
{
    /// <summary>A focus session whose length is unknown: it counts up from its start (<see cref="ReadAt"/>).</summary>
    public bool CountsUp => Total == TimeSpan.Zero;
    public TimeSpan SinceStart(long now) => TimeSpan.FromMilliseconds(Math.Max(0, now - ReadAt));
    /// <summary>Counted down between reads, so that it moves every second.</summary>
    public TimeSpan LeftAt(long now) => Paused ? Left : TimeSpan.FromTicks(Math.Max(0, (Left - TimeSpan.FromMilliseconds(now - ReadAt)).Ticks));
    public double Done(long now) => Total.Ticks <= 0 ? 0 : 1 - LeftAt(now) / Total;
}

/// <summary>Pin keeps the island on the screen (<see cref="Settings.PinTimer"/>); it isn't the Clock app's.</summary>
/// <summary>Status opens the expanded status island beside it.</summary>
enum TimerAct { Pause, End, Pin, Status }

/// <summary>
/// The Clock app's focus session and running timers, read from its window by UI Automation once a second (Windows tells only whether a focus
/// session runs: FocusSessionManager). Its small floating timer is hidden while Dyna shows the time, and given back after. Pause and End press
/// the Clock app's own buttons. Only interface text is read.
/// </summary>
sealed class ClockTimers
{
    /// <summary>Only while the Clock app has its window: closed, it says nothing (its timers then end with Windows' notification).</summary>
    public IReadOnlyList<Countdown> Running { get; private set; } = [];
    /// <summary>A Windows focus session runs; Dyna's own Focus follows it (<see cref="Settings.FocusNow"/>).</summary>
    public static bool WindowsFocus { get; private set; }
    /// <summary>From another thread.</summary>
    public event Action? FocusChanged;

    readonly global::Windows.UI.Shell.FocusSessionManager? manager = Ask(() => global::Windows.UI.Shell.FocusSessionManager.IsSupported ? global::Windows.UI.Shell.FocusSessionManager.GetDefault() : null);
    readonly Dictionary<nint, (int X, int Y)> hidden = [];
    Countdown? lastFocus; // as last read live
    readonly Dictionary<string, Countdown> remembered = []; // timers, as last read live: the Clock app shows them only on its Timer page, and not when minimised
    long focusSince;
    long nextRead;
    int reading;

    public void Tick(long now, bool show)
    {
        if (now < nextRead) return;
        nextRead = now + 1000;
        if (Interlocked.Exchange(ref reading, 1) == 0) Task.Run(() =>
        {
            bool focus = Ask(() => manager?.IsFocusActive) == true;
            if (focus != WindowsFocus)
            {
                (WindowsFocus, focusSince) = (focus, now);
                if (!focus) lastFocus = null;
                FocusChanged?.Invoke(); // on this thread
            }
            try { Running = show ? Read(now) : []; }
            finally { reading = 0; }
            if (Running.Count == 0) Restore(); // its session is over, or the island isn't wanted
        });
    }

    /// <summary>The Clock app's windows: ApplicationFrameWindows whose app is Time.exe. The small ones are its floating timers.</summary>
    static List<(nint Frame, bool Small)> ClockWindows()
    {
        var found = new List<(nint, bool)>();
        if (Process.GetProcessesByName("Time") is not { Length: > 0 } running) return found;
        var ids = running.Select(p => p.Id).ToHashSet();
        foreach (var p in running) p.Dispose();
        EnumWindows((window, _) =>
        {
            var type = new StringBuilder(64);
            GetClassNameW(window, type, 64);
            if (type.ToString() != "ApplicationFrameWindow") return true;
            nint core = FindWindowExW(window, 0, "Windows.UI.Core.CoreWindow", null);
            if (core == 0) return true;
            GetWindowThreadProcessId(core, out int owner);
            if (!ids.Contains(owner)) return true;
            GetWindowRect(window, out var r);
            found.Add((window, r.Right - r.Left < 640 && r.Bottom - r.Top < 520));
            return true;
        }, 0);
        return found;
    }

    List<Countdown> Read(long now)
    {
        var all = new List<Countdown>();
        var reset = new HashSet<string>();
        foreach (var (frame, small) in ClockWindows())
        {
            var parts = Ask(() => AutomationElement.FromHandle(frame).FindAll(TreeScope.Descendants, Wanted).Cast<AutomationElement>()
                .Select(e => (Id: e.Current.AutomationId, Name: e.Current.Name)).ToList());
            if (parts is null) continue;
            string? title = parts.FirstOrDefault(p => p.Id == "TitleTextBlock").Name, play = parts.FirstOrDefault(p => p.Id == "FocusSessionPlayPauseButton").Name;
            if (parts.FirstOrDefault(p => p.Id == "TickTimer").Name is { } tick && Remaining(tick) is var (left, total) && play is not null)
                all.Add(new("focus", true, title ?? "Focus", left, total, play.Contains("Resume", StringComparison.OrdinalIgnoreCase), now));
            foreach (var grid in parts.Where(p => p.Id == "TimerViewGrid"))
                if (Timer(grid.Name, now) is { } timer && all.All(t => t.Key != timer.Key)) all.Add(timer);
                else if (grid.Name.Split(", ") is [_, var name, "Not Started", ..]) reset.Add("timer " + name);
            // Its small floating timer, now that the island shows the time.
            if (small && all.Count > 0) Hide(frame);
        }
        // Timers that can't be seen now go on from memory, until they run out, are reset, or (paused) the Clock app has closed.
        foreach (var timer in all.Where(c => !c.Focus)) remembered[timer.Key] = timer;
        bool clockRuns = Process.GetProcessesByName("Time") is { Length: > 0 } clocks && clocks.All(p => { p.Dispose(); return true; });
        foreach (var (key, timer) in remembered.ToList())
        {
            if (all.Any(c => c.Key == key)) continue;
            if (reset.Contains(key) || (timer.Paused ? !clockRuns : timer.LeftAt(now) <= TimeSpan.Zero)) remembered.Remove(key);
            else all.Add(timer with { Live = false });
        }
        if (all.FirstOrDefault(c => c.Focus) is { } read) lastFocus = read;
        else if (WindowsFocus)
        {
            // The Clock app is closed, or only its small floating timer is there, which can't be read: from memory, or counted up from the start.
            all.Insert(0, lastFocus is { Paused: false } last && last.LeftAt(now) > TimeSpan.Zero ? last with { Live = false } : new("focus", true, "Focus", TimeSpan.Zero, TimeSpan.Zero, false, focusSince, Live: false));
            foreach (var frame in FloatingTimers()) Hide(frame);
        }
        return all;
    }

    /// <summary>
    /// The Clock app's small floating timer ("Keep on top", or as a focus session starts) shows nothing of itself to UI Automation and has no
    /// CoreWindow inside: a small frame without a title, while the Clock app runs and a focus session is on.
    /// </summary>
    static List<nint> FloatingTimers()
    {
        var found = new List<nint>();
        if (Process.GetProcessesByName("Time") is not { Length: > 0 } running) return found;
        foreach (var p in running) p.Dispose();
        EnumWindows((window, _) =>
        {
            var type = new StringBuilder(64);
            GetClassNameW(window, type, 64);
            if (type.ToString() != "ApplicationFrameWindow" || !IsWindowVisible(window) || GetWindowTextLengthW(window) > 0 || FindWindowExW(window, 0, "Windows.UI.Core.CoreWindow", null) != 0) return true;
            GetWindowRect(window, out var r);
            if (r.Left > -10000 && r.Right - r.Left is > 0 and < 640 && r.Bottom - r.Top is > 0 and < 520) found.Add(window);
            return true;
        }, 0);
        return found;
    }

    static readonly Condition Wanted = new OrCondition([.. new[] { "TickTimer", "TitleTextBlock", "FocusSessionPlayPauseButton", "TimerViewGrid" }
        .Select(id => new PropertyCondition(AutomationElement.AutomationIdProperty, id))]);

    // shortcut: reads the Clock app's English names ("Running", "5 minutes 0 seconds"); in other languages nothing is shown. Upgrade with each language's words.
    /// <summary>"Edit timer, 5 min, Running, 4 minutes 58 seconds, Remaining Of, 5 minutes 0 seconds, 11:56 AM", or Paused. Not Started: null.</summary>
    internal static Countdown? Timer(string name, long now)
    {
        var parts = name.Split(", ");
        if (parts.Length < 6 || parts[2] is not ("Running" or "Paused") || Duration(parts[3]) is not { } left || Duration(parts[5]) is not { } total) return null;
        return new("timer " + parts[1], false, parts[1], left, total, parts[2] == "Paused", now);
    }

    /// <summary>"19 minutes 59 seconds, Remaining Of, 20 minutes 0 seconds".</summary>
    internal static (TimeSpan Left, TimeSpan Total)? Remaining(string name)
    {
        var parts = name.Split(", Remaining Of, ");
        return parts.Length == 2 && Duration(parts[0]) is { } left && Duration(parts[1]) is { } total ? (left, total) : null;
    }

    /// <summary>"1 hour 2 minutes 3 seconds", "58 seconds".</summary>
    internal static TimeSpan? Duration(string text)
    {
        var found = Regex.Matches(text, @"(\d+)\s*(hour|minute|second)");
        if (found.Count == 0) return null;
        return TimeSpan.FromSeconds(found.Sum(m => int.Parse(m.Groups[1].Value) * (m.Groups[2].Value switch { "hour" => 3600, "minute" => 60, _ => 1 })));
    }

    /// <summary>Presses the Clock app's button: pause or go on, or end (a focus session ends with Reset, which comes once it is paused).</summary>
    public void Act(Countdown countdown, TimerAct act) => Task.Run(() =>
    {
        foreach (var (frame, _) in ClockWindows())
            Ask(() =>
            {
                var root = AutomationElement.FromHandle(frame);
                AutomationElement? Find(AutomationElement within, string id) => within.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));
                void Press(AutomationElement? button) { if (button?.GetCurrentPattern(InvokePattern.Pattern) is InvokePattern invoke) invoke.Invoke(); }
                if (countdown.Focus)
                {
                    if (act == TimerAct.Pause || !countdown.Paused) Press(Find(root, "FocusSessionPlayPauseButton"));
                    if (act == TimerAct.End)
                    {
                        Thread.Sleep(600);
                        Press(Find(root, "ResetButton"));
                    }
                }
                else if (root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "TimerViewGrid")).Cast<AutomationElement>()
                    .FirstOrDefault(g => Timer(g.Current.Name, 0)?.Key == countdown.Key) is { } grid)
                    Press(Find(grid, act == TimerAct.Pause ? "TimerPlayPauseButton" : "TimerResetButton"));
                return true;
            });
        nextRead = 0; // read again at once
    });

    /// <summary>See-through and off the screen, as call windows: moved only, so that it keeps running.</summary>
    void Hide(nint frame)
    {
        lock (hidden)
        {
            if (hidden.ContainsKey(frame)) return;
            GetWindowRect(frame, out var r);
            hidden[frame] = (r.Left, r.Top);
        }
        Desktop.HideBox(frame, true);
        SetWindowPos(frame, 0, -20000, y: GetWindowRect(frame, out var at) ? at.Top : 0, 0, 0, 0x4000 | 0x0015 /* async, keep size and order, no activate */);
    }

    /// <summary>Everything is given back: when Dyna closes, or isn't to show timers.</summary>
    public void Restore()
    {
        List<KeyValuePair<nint, (int X, int Y)>> all;
        lock (hidden)
        {
            all = [.. hidden];
            hidden.Clear();
        }
        foreach (var (frame, (x, y)) in all)
        {
            SetWindowPos(frame, 0, x, y, 0, 0, 0x4000 | 0x0015);
            Desktop.HideBox(frame, false);
        }
    }

    static T? Ask<T>(Func<T> ask)
    {
        try { return ask(); }
        catch (Exception e) when (e is ElementNotAvailableException or COMException or InvalidOperationException or UnauthorizedAccessException) { return default; }
    }

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    delegate bool EachWindow(nint window, nint data);
    [DllImport("user32")] static extern bool EnumWindows(EachWindow each, nint data);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint window, StringBuilder name, int length);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindowExW(nint parent, nint after, string? type, string? title);
    [DllImport("user32")] static extern int GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32")] static extern bool GetWindowRect(nint window, out RECT r);
    [DllImport("user32")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] static extern int GetWindowTextLengthW(nint window);
    [DllImport("user32")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
