using System.Windows;
using System.Windows.Media;
using Dyna.Extensions;

namespace Dyna.App;

/// <summary>A small drawing for each system mode, which moves the way the mode feels: a calm wave, a gauge, fire, hands on the controls.</summary>
sealed class ModeGlyph : FrameworkElement
{
    static readonly Brush Fire = Vertical("#FFFFB340", "#FFFF5A36", "#FFFF2D3F"), Core = Vertical("#FFFFFFFF", "#FFFFE08A", "#FFFFA63D"), Spark = Solid("#FFFFB35C"), Heat = HeatFrom("#FFFF5A1F");
    readonly ModeLook look;
    double time = 0.6; // a pose that looks good when still
    double lit; // when it came to life
    TimeSpan? last;

    public Brush Colour { get; }

    public ModeGlyph(ModeLook look)
    {
        this.look = look;
        Colour = Solid(look switch { ModeLook.Calm => "#FF63D8C0", ModeLook.Steady => "#FF4CC2FF", ModeLook.Power => "#FFFF4A3D", _ => "#FFBF8CFF" });
        (Width, Height) = (24, 24);
        IsVisibleChanged += (_, _) => Run();
    }

    /// <summary>Chosen, or under the mouse.</summary>
    public bool IsLive
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            lit = time;
            Run();
            InvalidateVisual();
        }
    }

    void Run()
    {
        Pulse.Beat -= Move;
        last = null;
        if (IsLive && IsVisible && !Motion.Off) Pulse.Beat += Move;
    }

    void Move(TimeSpan now)
    {
        time += (now - (last ?? now)).TotalSeconds;
        last = now;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var brush = IsLive ? Colour : Brushes.White;
        var pen = new Pen(brush, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        switch (look)
        {
            case ModeLook.Calm: // breathes
                double breath = 4.5 * (0.6 + 0.4 * Math.Sin(time * 1.1));
                dc.DrawGeometry(null, pen, Line(Enumerable.Range(0, 21).Select(i =>
                    new Point(2 + i, 12 + breath * Math.Sin(Math.PI * i / 20) * Math.Sin(i * 0.62 - time * 2.4)))));
                break;
            case ModeLook.Steady: // the needle holds its place, with a little life in it
                dc.DrawGeometry(null, pen, Arc(new(12, 14), 9, 160, 380));
                double needle = 318 + 9 * Math.Sin(time * 2.6) + 4 * Math.Sin(time * 7.1);
                dc.DrawLine(pen, new(12, 14), At(new(12, 14), 5.8, needle));
                dc.DrawEllipse(brush, null, new(12, 14), 1.6, 1.6);
                break;
            case ModeLook.Power:
                if (IsLive) Blaze(dc);
                else
                {
                    dc.DrawGeometry(brush, null, Flame(12, 22.5, 7, 20, 0.8));
                    dc.DrawGeometry(Dark, null, Flame(12, 21.5, 3.2, 9, -0.5));
                }
                break;
            case ModeLook.Tuned: // three controls being set
                for (int i = 0; i < 3; i++)
                {
                    double x = 5 + 7 * i, y = 12 + 5 * Math.Sin(time * 1.7 + i * 2.1);
                    dc.PushOpacity(0.45);
                    dc.DrawLine(pen, new(x, 4), new(x, 20));
                    dc.Pop();
                    dc.DrawEllipse(brush, null, new(x, y), 2.7, 2.7);
                }
                break;
        }
    }

    static readonly Brush Dark = Solid("#FF1A1A1C");

    /// <summary>Fire that flickers and throws sparks over the whole button, which cuts off what is too far. It starts with a burst.</summary>
    void Blaze(DrawingContext dc)
    {
        double since = time - lit, burst = Math.Exp(-since * 3);
        dc.PushOpacity(Math.Min(1, 0.55 + 0.2 * Math.Sin(time * 5) + 0.1 * Math.Sin(time * 13) + burst));
        dc.DrawRectangle(Heat, null, new(-60, -12, 220, 48));
        dc.Pop();
        if (since < 0.7)
        {
            dc.PushOpacity(1 - since / 0.7);
            dc.DrawEllipse(null, new Pen(Spark, 1.5), new(12, 12), 10 + 130 * since, 10 + 130 * since);
            dc.Pop();
        }
        for (int i = 0; i < 16; i++)
        {
            // Each spark has its own pace and path, always the same one.
            double age = (time * (0.45 + 0.07 * (i % 5)) + i * 0.618) % 1, x = -42 + 168 * (i * 0.381966 % 1) + 4 * Math.Sin(time * 2.2 + i * 1.7);
            dc.PushOpacity((1 - age) * Math.Min(1, age * 6));
            dc.DrawEllipse(Spark, null, new(x, 34 - 46 * age), 1.5 - 0.8 * age, 1.9 - 1.1 * age);
            dc.Pop();
        }
        double Flicker(double seed) => 1 + 0.07 * Math.Sin(time * 11 + seed) + 0.05 * Math.Sin(time * 17.3 + seed * 2);
        double sway = 1.3 * Math.Sin(time * 6.3) + 0.6 * Math.Sin(time * 14.1), grow = 1 + 0.35 * burst;
        dc.DrawGeometry(Fire, null, Flame(7.2, 22.5, 4.2, 11.5 * Flicker(1) * grow, sway - 1.6));
        dc.DrawGeometry(Fire, null, Flame(17, 22.5, 4.2, 13 * Flicker(4) * grow, sway + 1.4));
        dc.DrawGeometry(Fire, null, Flame(12, 23, 7.2, 22 * Flicker(0) * grow, sway));
        dc.DrawGeometry(Core, null, Flame(12, 22.5, 3.9, 12 * Flicker(2.5) * grow, sway * 0.7));
    }

    /// <summary>A tongue of fire, from its foot to its tip.</summary>
    static StreamGeometry Flame(double x, double foot, double width, double height, double sway)
    {
        var flame = new StreamGeometry();
        using (var g = flame.Open())
        {
            g.BeginFigure(new(x + sway, foot - height), true, true);
            g.BezierTo(new(x + sway * 0.6 + width * 0.35, foot - height * 0.68), new(x + width * 1.15, foot - height * 0.5), new(x + width, foot - height * 0.26), true, true);
            g.BezierTo(new(x + width * 0.9, foot - height * 0.04), new(x + width * 0.45, foot), new(x, foot), true, true);
            g.BezierTo(new(x - width * 0.45, foot), new(x - width * 0.9, foot - height * 0.04), new(x - width, foot - height * 0.26), true, true);
            g.BezierTo(new(x - width * 1.1, foot - height * 0.46), new(x + sway * 0.6 - width * 0.15, foot - height * 0.62), new(x + sway, foot - height), true, true);
        }
        return flame;
    }

    static Point At(Point centre, double radius, double degrees) =>
        new(centre.X + radius * Math.Cos(degrees * Math.PI / 180), centre.Y + radius * Math.Sin(degrees * Math.PI / 180));

    static StreamGeometry Arc(Point centre, double radius, double from, double to)
    {
        var arc = new StreamGeometry();
        using (var g = arc.Open())
        {
            g.BeginFigure(At(centre, radius, from), false, false);
            g.ArcTo(At(centre, radius, to), new(radius, radius), 0, to - from > 180, SweepDirection.Clockwise, true, false);
        }
        return arc;
    }

    static StreamGeometry Line(IEnumerable<Point> points)
    {
        var line = new StreamGeometry();
        using (var g = line.Open())
        {
            g.BeginFigure(points.First(), false, false);
            g.PolyLineTo([.. points.Skip(1)], true, true);
        }
        return line;
    }

    static Color Parse(string colour) => (Color)ColorConverter.ConvertFromString(colour);

    static Brush Solid(string colour)
    {
        var brush = new SolidColorBrush(Parse(colour));
        brush.Freeze();
        return brush;
    }

    static Brush Vertical(string top, string middle, string bottom)
    {
        var brush = new LinearGradientBrush { EndPoint = new(0, 1), GradientStops = { new(Parse(top), 0), new(Parse(middle), 0.5), new(Parse(bottom), 1) } };
        brush.Freeze();
        return brush;
    }

    static Brush HeatFrom(string colour)
    {
        var (hot, gone) = (Parse(colour), Parse(colour));
        (hot.A, gone.A) = (0x96, 0);
        var brush = new LinearGradientBrush { EndPoint = new(0, 1), GradientStops = { new(gone, 0.2), new(hot, 1) } };
        brush.Freeze();
        return brush;
    }
}
