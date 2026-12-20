using System.Windows;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>A small light with a tail that runs along the edge of the island for as long as the charger is announced.</summary>
public sealed class Orbit : FrameworkElement
{
    /// <summary>In seconds. It starts when the island has dropped.</summary>
    const double Round = 1.5, Start = 0.35, Fade = 0.4, End = 3.9;
    const double Tail = 80, Inset = 1;
    const int Pieces = 28;
    static readonly Pen[] line = Pens();
    static readonly Brush bright = Glow(0x78), faint = Glow(0x3C);
    TimeSpan? began;
    double time;

    public Orbit()
    {
        IsHitTestVisible = false;
        IsVisibleChanged += (_, _) =>
        {
            Pulse.Beat -= Move;
            (began, time) = (null, 0);
            if (IsVisible && !Motion.Off) Pulse.Beat += Move;
        };
    }

    /// <summary>From the end of the tail, in the colour of the edge, over green to the head, which is nearly white. Not see-through, so that the pieces can overlap without seams.</summary>
    static Pen[] Pens() => [.. Enumerable.Range(1, Pieces).Select(i =>
    {
        double t = (double)i / Pieces, green = t * t, white = 0.75 * Math.Pow(t, 5);
        byte Mix(int edge, int colour) => (byte)(edge + (colour - edge) * green + (255 - colour) * white);
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(Mix(0x20, 0x30), Mix(0x20, 0xD1), Mix(0x21, 0x58))), 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    })];

    static RadialGradientBrush Glow(byte strength)
    {
        var brush = new RadialGradientBrush(Color.FromArgb(strength, 0x30, 0xD1, 0x58), Color.FromArgb(0, 0x30, 0xD1, 0x58));
        brush.Freeze();
        return brush;
    }

    void Move(TimeSpan now)
    {
        time = (now - (began ??= now)).TotalSeconds;
        InvalidateVisual();
        if (time > End) Pulse.Beat -= Move;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double strength = Math.Min((time - Start) / Fade, (End - time) / Fade);
        double width = ActualWidth - 2 * Inset, height = ActualHeight - 2 * Inset;
        if (strength <= 0 || width <= 0 || height <= 0) return;
        double radius = Math.Min(36, Math.Min(ActualWidth, ActualHeight) / 2);
        // The glow falls on the island only, not on what is behind its round corners.
        dc.PushClip(new RectangleGeometry(new(0, 0, ActualWidth, ActualHeight), radius, radius));
        dc.PushOpacity(Math.Min(1, strength));
        double around = Length(width, height, radius - Inset), head = (time - Start) / Round * around;
        dc.DrawEllipse(faint, null, At(head - 26), 20, 20);
        dc.DrawEllipse(bright, null, At(head - 4), 18, 18);
        var from = At(head - Tail);
        for (int i = 0; i < Pieces; i++)
        {
            var to = At(head - Tail + Tail * (i + 1) / Pieces);
            dc.DrawLine(line[i], from, to);
            from = to;
        }
        dc.Pop();
        dc.Pop();

        Point At(double distance) => PointAt(distance, width, height, radius - Inset) + new Vector(Inset, Inset);
    }

    internal static double Length(double width, double height, double radius) => 2 * (width + height) - 8 * radius + 2 * Math.PI * radius;

    /// <summary>Clockwise from the left end of the top edge.</summary>
    internal static Point PointAt(double distance, double width, double height, double radius)
    {
        double around = Length(width, height, radius), corner = Math.PI / 2 * radius;
        distance = (distance % around + around) % around;
        // Each side with the corner after it: where it starts, its direction, and its length.
        foreach (var (start, along, side) in new[]
        {
            (new Point(radius, 0), new Vector(1, 0), width - 2 * radius),
            (new Point(width, radius), new Vector(0, 1), height - 2 * radius),
            (new Point(width - radius, height), new Vector(-1, 0), width - 2 * radius),
            (new Point(0, height - radius), new Vector(0, -1), height - 2 * radius),
        })
        {
            if (distance <= side) return start + along * distance;
            distance -= side;
            var inward = new Vector(-along.Y, along.X);
            if (distance <= corner)
            {
                double angle = distance / radius;
                return start + along * (side + radius * Math.Sin(angle)) + inward * (radius * (1 - Math.Cos(angle)));
            }
            distance -= corner;
        }
        return new(radius, 0); // rounding, at the very end
    }
}
