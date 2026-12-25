using Dyna.Extensions;

namespace Dyna.App;

/// <summary>
/// How hot the processor is and how fast the fans turn, if an extension for this brand can tell (<see cref="IHeat"/>). A laptop keeps no
/// history of it, so it is asked every 15 s, which takes about 2 ms of the processor, and once more soon after when something is near.
/// </summary>
sealed class HeatWatch
{
    const int Look = 15_000, Again = 5_000;
    readonly HeatLog log = new();
    readonly FanLog fans = new(Settings.Current.FanTops);
    long next;
    int looking;
    Tuple<int?, IReadOnlyList<int>>? read;

    /// <summary>What is worth telling now.</summary>
    /// <param name="may">Not over a game or film. It is told afterwards, if it still is so.</param>
    public List<Arrival> Tick(long now, bool may)
    {
        var s = Settings.Current;
        var told = new List<Arrival>();
        if (now >= next && (s.FansFull || s.HotCpu > 0) && ExtensionList.Heat is { } heat && Interlocked.Exchange(ref looking, 1) == 0)
        {
            next = now + Look;
            _ = Task.Run(() =>
            {
                read = new(ExtensionList.Ask(heat.CpuDegrees), ExtensionList.Ask(heat.FanSpeeds) ?? []);
                looking = 0;
            });
        }
        if (Interlocked.Exchange(ref read, null) is not var (degrees, speeds)) return told;
        if (s.HotCpu > 0 && log.IsNews(degrees, s.HotCpu, may, now)) told.Add(new(Glyph.Heat, "CPU", $"{degrees} °C", IsAlert: true));
        if (s.FansFull && fans.IsNews(speeds, may, now)) told.Add(new(Glyph.Fan, "Fans", "At full speed", IsAlert: true));
        if (fans.TakeLearned() is { } tops)
        {
            s.FanTops = tops;
            s.Save();
        }
        if (log.IsNear || fans.IsNear) next = Math.Min(next, now + Again);
        return told;
    }
}

/// <summary>Tells of each step once: a processor jumps up for a second all the time, so it takes two looks in a row.</summary>
sealed class HeatLog
{
    public static readonly int[] Steps = [75, 85, 95];
    const int Cooler = 8, Pause = 600_000;
    readonly Dictionary<int, long> last = [];
    int before, told;

    /// <summary>Another look soon decides.</summary>
    public bool IsNear { get; private set; }

    /// <param name="from">The lowest step to tell of. Those above it are told too.</param>
    public bool IsNews(int? degrees, int from, bool may, long now)
    {
        int Reached(int at) => Steps.Where(s => s >= from && at >= s).DefaultIfEmpty(0).Max();
        int step = Reached(degrees ?? 0), held = Math.Min(step, before);
        (before, IsNear) = (step, step > told && held < step);
        if (degrees < told - Cooler) told = Reached(degrees.Value + Cooler);
        if (held <= told || !may) return false;
        told = held;
        if (last.TryGetValue(held, out var at) && now - at < Pause) return false; // up and down around it
        last[held] = now;
        return true;
    }
}

/// <summary>
/// Laptops don't tell how fast their fans can turn, so the fastest that was ever seen counts, once it has stood for a few minutes.
/// </summary>
/// <param name="known">Learned before, for each fan, in turns a minute.</param>
sealed class FanLog(IReadOnlyList<int> known)
{
    /// <param>Slower is never full: many modes hold the fans at a third of what they can.</param>
    const int Least = 5000, Stands = 180_000, Pause = 600_000;
    readonly List<int> tops = [.. known];
    readonly Dictionary<int, long> raised = [];
    long last = long.MinValue / 2;
    bool before, told;
    List<int>? learned;

    public bool IsNear { get; private set; }

    public List<int>? TakeLearned() => Interlocked.Exchange(ref learned, null);

    public bool IsNews(IReadOnlyList<int> speeds, bool may, long now)
    {
        for (int i = 0; i < speeds.Count; i++)
        {
            if (i == tops.Count) tops.Add(0);
            if (speeds[i] > tops[i]) (tops[i], raised[i]) = (speeds[i], now);
            else if (raised.TryGetValue(i, out var at) && now - at >= Stands)
            {
                raised.Remove(i);
                learned = [.. tops];
            }
        }
        // One that rests, such as that of an unused graphics chip, doesn't matter.
        var turning = Enumerable.Range(0, speeds.Count).Where(i => speeds[i] > 0).ToList();
        bool full = turning.Count > 0 && turning.All(i => !raised.ContainsKey(i) && tops[i] >= Least && speeds[i] >= tops[i] * 0.97);
        IsNear = full && !before && !told;
        bool held = full && before;
        before = full;
        if (turning.All(i => speeds[i] < tops[i] * 0.9)) told = false;
        if (!held || told || !may) return false;
        told = true;
        if (now - last < Pause) return false;
        last = now;
        return true;
    }
}
