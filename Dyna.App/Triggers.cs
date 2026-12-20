namespace Dyna.App;

// When the island opens, leaves and announces. Times are in milliseconds.

/// <summary>Opens when the mouse rests against the edge, not when it only passes.</summary>
sealed class EdgeTrigger
{
    long? since;

    public bool ShouldOpen(bool atEdge, long now)
    {
        since = atEdge ? since ?? now : null;
        return now - since >= 120;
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

/// <summary>What the island says for a moment in place of the time.</summary>
/// <param name="Charger">With the battery and a light around the island, instead of "Connected".</param>
sealed record Arrival(string Glyph, string Name, bool Charger = false)
{
    public static readonly Arrival Power = new("\uE945", "Plugged in", Charger: true);
}

/// <summary>Which devices have just connected. The first ones told are those that were there before.</summary>
sealed class Arrivals
{
    const int Reconnects = 30_000, Wakes = 10 * 60_000;
    readonly Dictionary<string, long> left = [];
    HashSet<string>? here;

    /// <param name="connected">Sleeps: it disconnects by itself when it isn't used, as a mouse does.</param>
    public List<string> News(IReadOnlyCollection<(string Name, bool Sleeps)> connected, long now)
    {
        var before = here;
        here = [.. connected.Select(d => d.Name)];
        if (before is null) return [];
        foreach (var name in before.Except(here)) left[name] = now;
        return [.. connected.Where(d => !before.Contains(d.Name) && !(now - left.GetValueOrDefault(d.Name, long.MinValue / 2) < (d.Sleeps ? Wakes : Reconnects))).Select(d => d.Name)];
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
