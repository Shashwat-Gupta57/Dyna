using System.Windows;
using System.Windows.Controls;

namespace Dyna.App;

/// <summary>
/// What is in the one island (<see cref="Settings.OneIsland"/>): next to each other, and in more lines when the edge of the screen is reached.
/// The places are worked out for the sizes the parts are going to have, and everything springs there, so nothing jumps when a part moves to another line.
/// </summary>
sealed class Lines : Panel
{
    const double Between = 2, Around = 5, Seconds = 0.4, Bounce = 0.16;

    /// <summary>How long a line gets at most.</summary>
    public double Most { get; set; } = double.PositiveInfinity;
    /// <summary>The first line is at the edge, which is below.</summary>
    public bool FromBottom { get; set; }
    /// <summary>The places have changed, and it begins to move.</summary>
    public event Action? Moving;

    sealed class Moved { public double At, Speed, To; }
    readonly Moved width = new(), height = new();
    readonly Dictionary<Slot, (Moved X, Moved Y, Size Size)> places = [];
    bool begun, moves;
    TimeSpan last;

    /// <summary>
    /// The places of all parts, and the size of it all. Small ones form lines. As soon as one is open and tall, the small ones before and after it
    /// stand below each other beside it, or there would be nothing below them.
    /// </summary>
    internal static (Rect[] Places, Size Size) Pack(IReadOnlyList<(Size Size, bool Tall)> parts, double most, bool fromBottom = false)
    {
        var places = new Rect[parts.Count];
        double tallest = parts.Where(p => p.Tall).Select(p => p.Size.Height).DefaultIfEmpty(0).Max();
        var columns = new List<(List<int> Parts, Size Size, bool Tall)>();
        for (int i = 0; i < parts.Count; i++)
        {
            var (size, tall) = parts[i];
            if (!tall && columns.Count > 0 && columns[^1] is { Tall: false } beside && beside.Size.Height + Between + size.Height <= tallest)
            {
                beside.Parts.Add(i);
                columns[^1] = beside with { Size = new(Math.Max(beside.Size.Width, size.Width), beside.Size.Height + Between + size.Height) };
            }
            else columns.Add(([i], size, tall));
        }
        var lines = new List<(List<int> Columns, Size Size)>();
        for (int i = 0; i < columns.Count; i++)
        {
            var size = columns[i].Size;
            if (lines.Count > 0 && lines[^1].Size.Width + Between + size.Width <= most)
            {
                lines[^1].Columns.Add(i);
                lines[^1] = lines[^1] with { Size = new(lines[^1].Size.Width + Between + size.Width, Math.Max(lines[^1].Size.Height, size.Height)) };
            }
            else lines.Add(([i], size));
        }
        if (lines.Count == 0) return (places, default);
        // One line is as an island always was. With more, the round corners need some room.
        double around = lines.Count > 1 ? Around : 0, wide = lines.Max(l => l.Size.Width) + 2 * around, y = around;
        foreach (var line in lines)
        {
            double x = around + (wide - 2 * around - line.Size.Width) / 2;
            foreach (var column in line.Columns.Select(c => columns[c]))
            {
                double down = y + (column.Tall ? 0 : (line.Size.Height - column.Size.Height) / 2);
                foreach (int part in column.Parts)
                {
                    var size = parts[part].Size;
                    places[part] = new(x, down, size.Width, size.Height); // their signs below each other
                    down += size.Height + Between;
                }
                x += column.Size.Width + Between;
            }
            y += line.Size.Height + Between;
        }
        double high = y - Between + around;
        if (fromBottom) for (int i = 0; i < places.Length; i++) places[i].Y = high - places[i].Y - places[i].Height;
        return (places, new(wide, high));
    }

    /// <summary>It takes over from another movement of the whole island.</summary>
    public void From(double wide, double high)
    {
        (width.At, height.At) = (wide, high);
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size available)
    {
        foreach (UIElement child in Children) child.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        var stay = Children.OfType<Slot>().Where(s => !s.IsLeaving).ToList();
        foreach (var gone in places.Keys.Where(s => !Children.Contains(s)).ToList()) places.Remove(gone);
        if (stay.Count > 0) // the last ones leave with the island
        {
            var (at, size) = Pack([.. stay.Select(s => (s.Final, s.IsTall))], Most, FromBottom);
            bool changed = Aim(width, size.Width) | Aim(height, size.Height);
            for (int i = 0; i < stay.Count; i++)
            {
                if (!places.TryGetValue(stay[i], out var place)) place = (new() { At = at[i].X }, new() { At = at[i].Y }, default); // it grows where it belongs
                changed |= Aim(place.X, at[i].X) | Aim(place.Y, at[i].Y);
                places[stay[i]] = place with { Size = at[i].Size };
            }
            if (!begun || Motion.Off) foreach (var m in All) (m.At, m.Speed) = (m.To, 0);
            else if (changed) Begin();
            begun = true;
        }
        return new(Math.Max(0, width.At), Math.Max(0, height.At));
    }

    static bool Aim(Moved what, double to)
    {
        if (Math.Abs(what.To - to) < 0.05) return false;
        what.To = to;
        return true;
    }

    IEnumerable<Moved> All => places.Values.SelectMany(p => new[] { p.X, p.Y }).Append(width).Append(height);

    protected override Size ArrangeOverride(Size size)
    {
        // The lines keep to the middle of the island while it grows.
        double aside = (size.Width - width.To) / 2, under = FromBottom ? size.Height - height.To : 0;
        foreach (Slot slot in Children)
        {
            if (!places.TryGetValue(slot, out var place)) continue;
            var now = slot.DesiredSize; // on the way to its own size
            slot.Arrange(new(aside + place.X.At + (place.Size.Width - now.Width) / 2, under + place.Y.At + (FromBottom ? place.Size.Height - now.Height : 0), now.Width, now.Height));
        }
        return size;
    }

    void Begin()
    {
        Moving?.Invoke();
        if (moves) return;
        (moves, last) = (true, default);
        Pulse.Beat += Step;
    }

    void Step(TimeSpan now)
    {
        double time = last == default ? 0.016 : Math.Min(0.05, (now - last).TotalSeconds), pull = 2 * Math.PI / Seconds;
        last = now;
        bool rests = true;
        foreach (var m in All)
        {
            for (int i = 0; i < 8; i++) // in small steps, or it would get stronger by itself
            {
                m.Speed += (pull * pull * (m.To - m.At) - 2 * (1 - Bounce) * pull * m.Speed) * time / 8;
                m.At += m.Speed * time / 8;
            }
            if (Math.Abs(m.To - m.At) > 0.1 || Math.Abs(m.Speed) > 2) rests = false;
        }
        if (rests || !IsVisible)
        {
            foreach (var m in All) (m.At, m.Speed) = (m.To, 0);
            Pulse.Beat -= Step;
            moves = false;
        }
        InvalidateMeasure();
        InvalidateArrange();
    }
}
