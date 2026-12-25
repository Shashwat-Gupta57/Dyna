namespace Dyna.App;

/// <summary>In pixels of the whole desktop.</summary>
readonly record struct Area(int X, int Y, int Width, int Height)
{
    public override string ToString() => $"{X},{Y},{Width},{Height}";

    public bool Meets(Area other) => X < other.X + other.Width && other.X < X + Width && Y < other.Y + other.Height && other.Y < Y + Height;

    public static Area? Read(string text) =>
        text.Split(',') is [var x, var y, var w, var h] && int.TryParse(x, out int left) && int.TryParse(y, out int top) && int.TryParse(w, out int width) && int.TryParse(h, out int height) && width > 0 && height > 0
            ? new(left, top, width, height) : null;
}

/// <summary>A window as it is at the moment. The number tells it from others for as long as it is open.</summary>
/// <param name="Hidden">Minimised, or on another virtual desktop.</param>
readonly record struct WindowSeen(int Id, string App, Area Place, bool Hidden);

/// <summary>A window on the desktop as it was.</summary>
sealed record DeskWindow(int Id, string App, Area Place);

/// <summary>What the desktop looked like at one moment. Only what was kept, nothing is made up.</summary>
sealed class DeskState
{
    /// <summary>The PC was on, and Dyna counted.</summary>
    public bool On;
    /// <summary>Why not.</summary>
    public string Off = "Nothing was counted yet";
    public bool Away;
    public (string App, string Title, int? Id)? Front;
    /// <summary>From the back to the front.</summary>
    public List<DeskWindow> Windows = [];
    /// <summary>The apps of hidden windows.</summary>
    public List<string> Hidden = [];
    /// <summary>All apps that were open.</summary>
    public List<string> Apps = [];
    public List<Area> Screens = [];
    /// <summary>Dyna keeps the places of windows since 2.7.</summary>
    public bool HasPlaces;
    public (int Percent, bool PluggedIn)? Battery;
}

/// <summary>One window in the timeline. The second window of an app has the number 2, whichever it was.</summary>
sealed class DeskLane(string app, int number)
{
    public string App { get; } = app;
    public int Number { get; } = number;
    public string Name => Number == 1 ? App : $"{App} {Number}";
    public List<(int From, int To)> Open { get; } = [];
    public List<(int From, int To)> Front { get; } = [];
    internal int InFront => Front.Sum(f => f.To - f.From);
}

/// <summary>Reads the journal of a day as a history of the desktop, and tells how it was at any second.</summary>
sealed class DeskHistory
{
    readonly List<(int At, string[] Parts)> events = [];
    readonly int end;

    public List<DeskLane> Lanes { get; } = [];
    public Dictionary<string, string> Programs { get; } = [];
    /// <summary>When the PC was on.</summary>
    public List<(int From, int To)> On { get; } = [];
    public bool IsEmpty => On.Count == 0;
    public int First => IsEmpty ? 0 : On[0].From;
    public int Last => IsEmpty ? 0 : On[^1].To;

    /// <param name="until">For today: now. The last line goes on until then.</param>
    public DeskHistory(IEnumerable<string> journal, int? until = null)
    {
        int last = 0;
        foreach (var line in journal)
        {
            var parts = line.Split('\t');
            if (parts.Length < 2 || Journal.SecondOf(parts[0]) is not { } at) continue;
            last = Math.Max(last, at); // the clock may have been set back
            events.Add((last, parts));
        }
        end = Math.Max(last, until ?? 0);
        FindLanes();
        Lanes.Sort((a, b) => b.InFront.CompareTo(a.InFront));
    }

    void FindLanes()
    {
        var lanes = new Dictionary<(string, int), DeskLane>();
        var windows = new Dictionary<int, (DeskLane Lane, int Since)>();
        var apps = new Dictionary<string, int>();
        (DeskLane Lane, int Since)? front = null;
        int? on = null;
        bool places = false; // of this stretch; days before 2.7 only know apps
        for (int i = 0; i < events.Count; i++)
        {
            var (at, parts) = events[i];
            switch (parts[1])
            {
                case "open" when parts.Length > 3:
                    Programs[parts[2]] = parts[3];
                    if (!places) apps.TryAdd(parts[2], at);
                    break;
                case "close" when parts.Length > 2:
                    if (apps.Remove(parts[2], out int since)) Lane(parts[2], 1).Open.Add((since, at));
                    break;
                case "window" when parts.Length > 4 && int.TryParse(parts[2], out int id) && !windows.ContainsKey(id):
                    int number = 1;
                    while (windows.Values.Any(w => w.Lane.App == parts[3] && w.Lane.Number == number)) number++;
                    windows[id] = (Lane(parts[3], number), at);
                    break;
                case "gone" when parts.Length > 2 && int.TryParse(parts[2], out int id): Close(id, at); break;
                case "front" when parts.Length > 3:
                    Leave(at);
                    front = (parts.Length > 4 && int.TryParse(parts[4], out int which) && windows.TryGetValue(which, out var window) ? window.Lane : Lane(parts[2], 1), at);
                    break;
                case "away": Leave(at); break;
                case var mark when Journal.IsMark(mark):
                    End(at);
                    if (!Journal.IsBegin(mark)) break;
                    on = at;
                    places = events.Skip(i + 1).TakeWhile(e => !Journal.IsMark(e.Parts[1])).Any(e => e.Parts[1] == "window");
                    break;
            }
        }
        End(end);

        DeskLane Lane(string app, int number)
        {
            if (!lanes.TryGetValue((app, number), out var lane)) Lanes.Add(lanes[(app, number)] = lane = new(app, number));
            return lane;
        }
        void Close(int id, int at)
        {
            if (windows.Remove(id, out var window) && at > window.Since) window.Lane.Open.Add((window.Since, at));
        }
        void Leave(int at)
        {
            if (front is { } f && at > f.Since) f.Lane.Front.Add((f.Since, at));
            front = null;
        }
        void End(int at)
        {
            Leave(at);
            foreach (int id in windows.Keys.ToList()) Close(id, at);
            foreach (var (app, since) in apps) if (at > since) Lane(app, 1).Open.Add((since, at));
            apps.Clear();
            if (on is { } from && at > from) On.Add((from, at));
            on = null;
        }
    }

    // ---- Going to a moment. Forwards goes on from the last one, so playing is quick.

    readonly Dictionary<int, (string App, Area Place, bool Hidden)> placed = [];
    readonly List<string> opened = [];
    int[] order = [];
    int next;
    int shown = -1;
    DeskState state = new();

    /// <summary>The same object as long as nothing has changed.</summary>
    public DeskState At(int second)
    {
        if (second < shown)
        {
            Clear();
            (next, state) = (0, new());
        }
        shown = second;
        bool changed = false;
        for (; next < events.Count && events[next].At <= second; next++)
        {
            if (!changed) state = new() { On = state.On, Off = state.Off, Away = state.Away, Front = state.Front, Screens = state.Screens, HasPlaces = state.HasPlaces, Battery = state.Battery };
            changed = true;
            Take(events[next].Parts);
        }
        if (changed)
        {
            // What isn't in the order, such as a window that has just come, is in front of the others.
            state.Windows = [.. placed.Where(p => !p.Value.Hidden).OrderByDescending(p => Array.IndexOf(order, p.Key)).Select(p => new DeskWindow(p.Key, p.Value.App, p.Value.Place))];
            state.Hidden = [.. placed.Values.Where(p => p.Hidden).Select(p => p.App).Distinct()];
            state.Apps = [.. opened];
        }
        return state;
    }

    void Clear()
    {
        placed.Clear();
        opened.Clear();
        order = [];
    }

    void Take(string[] parts)
    {
        switch (parts[1])
        {
            case "open" when parts.Length > 2: if (!opened.Contains(parts[2])) opened.Add(parts[2]); break;
            case "close" when parts.Length > 2: opened.Remove(parts[2]); break;
            case "screens" when parts.Length > 2: state.Screens = [.. parts[2].Split(';').Select(Area.Read).OfType<Area>()]; break;
            case "window" when parts.Length > 4 && int.TryParse(parts[2], out int id) && Area.Read(parts[4]) is var place && (place is not null || parts[4] == Journal.Hidden):
                placed[id] = (parts[3], place ?? default, place is null);
                state.HasPlaces = true;
                break;
            case "hide" when parts.Length > 2 && int.TryParse(parts[2], out int id) && placed.TryGetValue(id, out var window): placed[id] = window with { Hidden = true }; break;
            case "gone" when parts.Length > 2 && int.TryParse(parts[2], out int id): placed.Remove(id); break;
            case "order" when parts.Length > 2: order = [.. parts[2].Split(' ').Select(p => int.TryParse(p, out int id) ? id : -1)]; break;
            case "front" when parts.Length > 3: (state.Away, state.Front) = (false, (parts[2], parts[3], parts.Length > 4 && int.TryParse(parts[4], out int which) ? which : null)); break;
            case "away": (state.Away, state.Front) = (true, null); break;
            case "battery" when parts.Length > 2 && int.TryParse(parts[2], out int percent): state.Battery = (percent, parts.Length > 3); break;
            case var mark when Journal.IsMark(mark):
                Clear();
                state = new() { On = Journal.IsBegin(mark), Off = mark.Trim('=') switch { "sleep" => "The PC was asleep", "shutdown" => "The PC was off", "signed out" => "Signed out", "midnight" => "", _ => "Nothing was counted" } };
                break;
        }
    }
}
