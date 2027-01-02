namespace Dyna.App;

// When the island opens, leaves and announces. Times are in milliseconds.

/// <summary>Opens when the mouse rests against the edge, not when it only passes.</summary>
sealed class EdgeTrigger
{
    long? since;

    public bool ShouldOpen(bool atEdge, long now)
    {
        since = atEdge ? since ?? now : null;
        return now - since >= 50; // one more look (every 60 ms): passing doesn't open it, resting opens it at once
    }
}

/// <summary>Stays while the mouse is on it, and a moment longer.</summary>
sealed class Stay
{
    const int AfterMouse = 400, Announced = 4000;
    long until;

    public Stay(long now, bool announced) => until = now + (announced ? Announced : AfterMouse);

    public void Announce(long now, int length = Announced) => until = Math.Max(until, now + length);

    public bool ShouldLeave(bool mouseOn, long now)
    {
        if (mouseOn) until = Math.Max(until, now + AfterMouse);
        return now >= until;
    }
}

/// <summary>Over a full-screen app the islands come when the mouse asks for them, if that is wanted, and only for as long as it stays.</summary>
sealed class Visit
{
    Stay? stay;

    public bool Is => stay is not null;

    /// <param name="may">It is wanted, and the app in front allows it.</param>
    /// <param name="asked">The mouse rests at the edge.</param>
    /// <param name="mouseOn">The mouse is at the edge or on an island.</param>
    /// <returns>Whether it has just ended.</returns>
    public bool Tick(bool may, bool asked, bool mouseOn, long now)
    {
        if (asked && may) stay ??= new(now, announced: false);
        if (stay?.ShouldLeave(mouseOn, now) != true) return false;
        stay = null;
        return true;
    }
}

/// <summary>Shows the status island by itself every so many minutes, counted from when nothing was out.</summary>
sealed class Glance
{
    long next = long.MaxValue;
    int every;

    public bool IsDue(int minutes, bool nothingOut, long now)
    {
        if (minutes <= 0) return false;
        if (minutes != every || !nothingOut) (every, next) = (minutes, now + minutes * 60_000L);
        if (now < next) return false;
        next = now + minutes * 60_000L;
        return true;
    }
}

/// <summary>Music is here while it plays, and for a while after, so that it can be resumed.</summary>
sealed class Presence
{
    const int Paused = 8000, Gone = 1500; // some apps vanish for a moment between two songs
    long? last;

    /// <summary>Asked for, however long it has been paused.</summary>
    public void Bring(long now) => last = now;

    public bool IsHere(bool exists, bool playing, bool mouseOn, long now)
    {
        if (playing || exists && mouseOn && last is not null) last = now;
        if (now - last >= (exists ? Paused : Gone)) last = null;
        return last is not null;
    }
}

/// <summary>Phone Link sends the same notification two or three times within seconds.</summary>
sealed class Repeats
{
    const int Window = 10000;
    readonly Dictionary<string, long> seen = [];

    public bool IsRepeat(string content, long now)
    {
        foreach (var old in seen.Where(s => now - s.Value >= Window).ToList()) seen.Remove(old.Key);
        return !seen.TryAdd(content, now);
    }
}

/// <summary>The same message from two places: WhatsApp Web runs in Dyna and also in a browser, or its app does. It is shown once.</summary>
sealed class Copies
{
    const int Window = 15000;
    readonly List<(string Source, string Title, string Text, long At)> seen = [];

    public bool IsCopy(string source, string title, string text, long now)
    {
        (title, text) = (Plain(title), Plain(text));
        seen.RemoveAll(s => now - s.At >= Window);
        // One of them may have more below it, such as the page's address.
        int other = seen.FindIndex(s => s.Source != source && s.Title == title && (s.Text == text || s.Text.Length > 0 && text.Length > 0 && (s.Text.StartsWith(text) || text.StartsWith(s.Text))));
        if (other < 0) seen.Add((source, title, text, now));
        else seen.RemoveAt(other); // "ok" twice is two messages, each with its copy
        return other >= 0;
    }

    /// <summary>Without spaces and marks nobody sees, which differ.</summary>
    static string Plain(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c) && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format));
}

/// <summary>Which devices have just connected or disconnected. The first ones told are those that were there before.</summary>
sealed class Arrivals
{
    const int Interruption = 2000; // shorter ones are not worth telling
    readonly Dictionary<string, long> missing = [];
    HashSet<string>? told;

    public List<(string Name, bool Connected)> News(IReadOnlyCollection<string> connected, long now)
    {
        if (told is null)
        {
            told = [.. connected];
            return [];
        }
        var news = new List<(string, bool)>();
        foreach (var name in connected)
        {
            missing.Remove(name);
            if (told.Add(name)) news.Add((name, true));
        }
        foreach (var name in told.Except(connected).ToList())
        {
            missing.TryAdd(name, now);
            if (now - missing[name] < Interruption) continue;
            missing.Remove(name);
            told.Remove(name);
            news.Add((name, false));
        }
        return news;
    }
}

/// <summary>Finds the changes worth showing without being asked.</summary>
sealed class Announcer(Status first)
{
    /// <summary>At 10% the sensor island says it, if it may.</summary>
    static int[] LowLevels => Settings.Current.BatteryAlerts ? [20] : [20, 10];
    bool pluggedIn = first.PluggedIn, wifi = first.Wifi is not null;
    int warned = Level(first);
    long? wifiChanged;

    /// <summary>The last news was that the charger was connected.</summary>
    public bool ChargerCame { get; private set; }

    /// <summary>The lowest level the battery has reached.</summary>
    static int Level(Status s) => s.PluggedIn || s.Battery is null ? 100 : LowLevels.Where(l => s.Battery <= l).Append(100).Min();

    public bool IsNews(Status s, long now)
    {
        bool news = false;
        if (s.Battery is not null && s.PluggedIn != pluggedIn) news = true;
        ChargerCame = news && s.PluggedIn;
        pluggedIn = s.PluggedIn;

        // Only downwards, or a reading that wavers around a level would announce it again and again.
        if (s.PluggedIn) warned = 100;
        else if (Level(s) < warned) (warned, news) = (Level(s), true);

        // Wi-Fi often drops for a moment, for example when changing between access points.
        if (s.Wifi is not null == wifi) wifiChanged = null;
        else if (now - (wifiChanged ??= now) >= 3000) (wifi, wifiChanged, news) = (!wifi, null, true);
        return news;
    }
}
