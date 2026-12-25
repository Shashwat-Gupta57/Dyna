using Dyna.Extensions;

namespace Dyna.App;

/// <summary>
/// What the sensor island warns of: the memory is full, the battery low; and how hot the processor is and how fast the fans turn, if an extension
/// for this brand can tell (<see cref="IHeat"/>). A laptop keeps no history of it, so it is asked every 15 s, which takes about 2 ms of the
/// processor, and once more soon after when something is near.
/// </summary>
sealed class HeatWatch
{
    public static readonly int[] Steps = [75, 85, 95], Memory = [75, 90, 95, 100], Battery = [50, 30, 10];
    const int Look = 15_000, Again = 5_000;
    StepLog hot = new(0), fast = new(0);
    readonly StepLog full = new(cooler: 5), empty = new(cooler: 3, startsQuietly: true);
    long nextOwn;
    int from, rpm;
    long next;
    int looking;
    Tuple<int?, int?>? read;

    /// <summary>What is worth telling now.</summary>
    /// <param name="may">Not over a game or film. It is told afterwards, if it still is so.</param>
    public List<Arrival> Tick(long now, bool may, Status status)
    {
        var s = Settings.Current;
        var told = new List<Arrival>();
        if (s.HotCpu != from) (from, hot) = (s.HotCpu, new(cooler: 8));
        if (s.FanAlert != rpm) (rpm, fast) = (s.FanAlert, new(cooler: 500));
        if (now >= next && (from > 0 || rpm > 0) && ExtensionList.Heat is { } heat && Interlocked.Exchange(ref looking, 1) == 0)
        {
            next = now + Look;
            _ = Task.Run(() =>
            {
                read = new(ExtensionList.Ask(heat.CpuDegrees), ExtensionList.Ask(heat.FanSpeeds)?.Cast<int?>().Max());
                looking = 0;
            });
        }
        if (now >= nextOwn)
        {
            if (s.MemoryAlerts && Desktop.MemoryUsed is var used && full.IsNews(used, Memory, may, now)) told.Add(new(Glyph.Memory, "RAM", $"{used}% used", IsAlert: true));
            // Its steps go down, and a log only knows up. Charging, it is nothing to warn of.
            int? left = status.PluggedIn ? null : status.Battery;
            if (s.BatteryAlerts && empty.IsNews(100 - left, Battery.Select(b => 100 - b), may, now)) told.Add(new(Glyph.BatteryAt(left!.Value), "Battery", $"{left}% left", IsAlert: true));
            nextOwn = now + (full.IsNear || empty.IsNear ? Again : Look);
        }
        if (Interlocked.Exchange(ref read, null) is not var (degrees, turns)) return told;
        if (from > 0 && hot.IsNews(degrees, Steps.Where(d => d >= from), may, now)) told.Add(new(Glyph.Heat, "CPU", $"{degrees} °C", IsAlert: true));
        if (rpm > 0 && fast.IsNews(turns, [rpm], may, now)) told.Add(new(Glyph.Fan, "Fans", $"{turns:N0} RPM", IsAlert: true));
        if (hot.IsNear || fast.IsNear) next = Math.Min(next, now + Again);
        return told;
    }
}

/// <summary>Tells of each step once. A processor jumps up for a second all the time, so it takes two looks in a row.</summary>
/// <param name="cooler">This far below a step, reaching it again is news.</param>
/// <param name="startsQuietly">What it is at first is no news.</param>
sealed class StepLog(int cooler, bool startsQuietly = false)
{
    const int Pause = 600_000;
    readonly Dictionary<int, long> last = [];
    int before, told;
    bool quiet = startsQuietly;

    /// <summary>Another look soon decides.</summary>
    public bool IsNear { get; private set; }

    public bool IsNews(int? value, IEnumerable<int> steps, bool may, long now)
    {
        int Reached(int at) => steps.Where(s => at >= s).DefaultIfEmpty(0).Max();
        if (quiet && value is { } first) (quiet, told, before) = (false, Reached(first), Reached(first));
        int step = Reached(value ?? 0), held = Math.Min(step, before);
        (before, IsNear) = (step, step > told && held < step);
        if (value < told - cooler) told = Reached(value.Value + cooler);
        if (held <= told || !may) return false;
        told = held;
        if (last.TryGetValue(held, out var at) && now - at < Pause) return false; // up and down around it
        last[held] = now;
        return true;
    }
}
