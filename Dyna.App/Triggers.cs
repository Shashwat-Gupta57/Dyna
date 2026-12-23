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
    static readonly int[] LowLevels = [20, 10];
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
