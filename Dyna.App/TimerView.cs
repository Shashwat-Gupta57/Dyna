using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Dyna.App;

/// <summary>
/// A focus session or timer of the Clock app. Sleek: a ring that fills as the time passes, the time left, and what it is. Expanded: the time
/// large, when it ends, Pause or Resume, and End. Blue for focus, orange for timers.
/// </summary>
sealed class TimerView : Grid, IIslandView
{
    Countdown countdown = null!;
    bool open, focusNow, pinned;
    Path ring = null!;
    TextBlock time = null!;
    TextBlock? ends;
    double ringSize;
    Status? status;
    StatusIcons? icons;
    TextBlock? clock;

    public event Action<TimerAct>? Asked;

    /// <summary>The time and the status icons of the expanded one, as in the audio island.</summary>
    internal void Update(Status s)
    {
        status = s;
        if (clock is not null) clock.Text = DateTime.Now.ToString("t");
        icons?.Update(s);
    }
    public IEnumerable<FrameworkElement> Parts => Children[0] is Panel row ? row.Children.OfType<FrameworkElement>() : [this];

    public TimerView() => (Cursor, Background) = (System.Windows.Input.Cursors.Hand, Brushes.Transparent);

    internal static string Format(TimeSpan t) => t.ToString(t.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss");

    /// <summary>The same island, only a second later: the time changes without the island moving.</summary>
    public bool Shows(TimerItem item) => item.Open == open && pinned == Settings.Current.PinTimer && item.Countdown.Key == countdown?.Key && item.Countdown.Paused == countdown.Paused && item.Countdown.Name == countdown.Name && item.Countdown.Live == countdown.Live && item.Countdown.CountsUp == countdown.CountsUp && focusNow == Settings.FocusNow;

    public void Show(TimerItem item)
    {
        (countdown, open, focusNow, pinned) = (item.Countdown, item.Open, Settings.FocusNow, Settings.Current.PinTimer);
        Children.Clear();
        Children.Add(open ? Expanded() : Sleek());
        Tick(Environment.TickCount64);
    }

    /// <summary>Every frame or so, from the island: the time and the ring.</summary>
    public void Tick(long now)
    {
        if (countdown is null) return;
        if (countdown.CountsUp)
        {
            // Its length isn't known: the time since it started, and the ring goes round once a minute.
            time.Text = Format(countdown.SinceStart(now));
            ring.Data = Arc(ringSize, countdown.SinceStart(now).TotalSeconds % 60 / 60);
            if (ends is not null) ends.Text = $"Started {DateTime.Now - countdown.SinceStart(now):t}";
            return;
        }
        time.Text = Format(countdown.LeftAt(now));
        ring.Data = Arc(ringSize, countdown.Done(now));
        if (ends is not null) ends.Text = countdown.Paused ? "Paused" : $"Ends {DateTime.Now + countdown.LeftAt(now):t}";
    }

    Brush Colour => (Brush)FindResource(countdown.Focus ? "Sky" : "Saver");

    Spread Sleek()
    {
        var row = new Spread { Far = focusNow ? -1 : 2, Orientation = Orientation.Horizontal, Height = 34, Margin = new(6, 0, focusNow ? 12 : 16, 0) };
        row.Children.Add(Ring(22, 2.6, countdown.Focus ? "\uE7ED" : "\uE916", 10));
        time = Text("", 14, FontWeights.SemiBold);
        time.Margin = new(8, 0, 0, 1);
        time.Opacity = countdown.Paused ? 0.6 : 1;
        row.Children.Add(time);
        // In Focus, only the ring and the time.
        if (!focusNow)
        {
            var what = Text(countdown.Focus ? "Focus" : countdown.Name, 12, FontWeights.Normal, "Muted");
            (what.Margin, what.MaxWidth) = (new(8, 0, 0, 1), 110);
            row.Children.Add(what);
        }
        AutomationProperties.SetName(row, $"{(countdown.Focus ? "Focus session" : $"Timer {countdown.Name}")}{(countdown.Paused ? ", paused" : "")}");
        return row;
    }

    StackPanel Expanded()
    {
        var all = new StackPanel { Width = 300, Margin = new(18, 16, 18, 14) };
        // Pinned, it stays on the screen; otherwise it comes with the status island.
        var pin = new Button { Style = (Style)FindResource("Control"), Width = 28, Height = 28, Content = Glyph.Make(pinned ? "\uE77A" : "\uE718", 12) };
        AutomationProperties.SetName(pin, pinned ? "Unpin: show it with the status island" : "Pin: keep it on the screen");
        pin.ToolTip = pinned ? "Unpin" : "Keep on the screen";
        pin.Click += (_, e) => { e.Handled = true; Asked?.Invoke(TimerAct.Pin); };
        // The time and the status icons, as in the audio island: a click opens the expanded status island beside this one.
        clock = Text(DateTime.Now.ToString("t"), 11.5, FontWeights.SemiBold, "Muted");
        clock.Margin = new(0, 0, 9, 0);
        icons = new StatusIcons { Gap = 9, HasDevices = false, LayoutTransform = new ScaleTransform(0.85, 0.85) };
        if (status is { } known) icons.Update(known);
        var toStatus = new Button { Style = (Style)FindResource("Tool"), Focusable = false, Height = 26, Width = double.NaN, Margin = new(0, 0, 2, 0), Content = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(10, 0, 10, 0), Children = { clock, icons } } };
        AutomationProperties.SetName(toStatus, "Open the status");
        toStatus.Click += (_, e) => { e.Handled = true; Asked?.Invoke(TimerAct.Status); };
        // A line of their own with the name, which may be as long as "Focus period (1 of 2)".
        var corner = new StackPanel { Orientation = Orientation.Horizontal, Children = { toStatus, pin } };
        DockPanel.SetDock(corner, Dock.Right);
        all.Children.Add(new DockPanel { Margin = new(0, -6, -8, 6), Children = { corner, Text(countdown.Name, 12.5, FontWeights.Normal, "Muted") } });
        var top = new StackPanel { Orientation = Orientation.Horizontal };
        top.Children.Add(Ring(60, 4, countdown.Focus ? "\uE7ED" : "\uE916", 20));
        var words = new StackPanel { Margin = new(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        time = Text("", 34, FontWeights.Light);
        time.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
        words.Children.Add(time);
        ends = Text("", 12, FontWeights.Normal, "Muted");
        words.Children.Add(ends);
        top.Children.Add(words);
        all.Children.Add(top);
        // The buttons are the Clock app's: only while its window can be read.
        if (countdown.Live)
        {
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 12, 0, 0) };
            buttons.Children.Add(Do(countdown.Paused ? "Resume" : "Pause", TimerAct.Pause));
            buttons.Children.Add(Do("End", TimerAct.End));
            all.Children.Add(buttons);
        }
        else
        {
            var how = Text("Open the Clock app to pause or end it.", 11.5, FontWeights.Normal, "Muted");
            how.Margin = new(0, 10, 0, 0);
            all.Children.Add(how);
        }
        return all;
    }

    Button Do(string text, TimerAct act)
    {
        var button = new Button { Style = (Style)FindResource("Small"), FontSize = 12, Content = text, Margin = new(6, 0, 0, 0) };
        AutomationProperties.SetName(button, $"{text} {(countdown.Focus ? "focus session" : countdown.Name)}");
        button.Click += (_, e) => { e.Handled = true; Asked?.Invoke(act); };
        return button;
    }

    /// <summary>A faint full circle, the passed time in colour over it, and the icon in the middle.</summary>
    Grid Ring(double size, double thickness, string glyph, double glyphSize)
    {
        ringSize = size;
        var faint = new Ellipse { Width = size, Height = size, Stroke = (Brush)FindResource("Line"), StrokeThickness = thickness };
        ring = new Path { Stroke = Colour, StrokeThickness = thickness, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        var icon = Glyph.Make(glyph, glyphSize);
        (icon.HorizontalAlignment, icon.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        icon.SetValue(TextElement.ForegroundProperty, Colour);
        return new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, Children = { faint, ring, icon } };
    }

    /// <summary>From the top, clockwise, this much of the circle (0 to 1).</summary>
    internal static Geometry Arc(double size, double done)
    {
        done = Math.Clamp(done, 0, 0.9999);
        double r = size / 2 - 2, c = size / 2, angle = done * 2 * Math.PI;
        var start = new Point(c, c - r);
        var end = new Point(c + r * Math.Sin(angle), c - r * Math.Cos(angle));
        var figure = new PathFigure { StartPoint = start, Segments = { new ArcSegment(end, new Size(r, r), 0, done > 0.5, SweepDirection.Clockwise, true) } };
        var geometry = new PathGeometry { Figures = { figure } };
        geometry.Freeze();
        return geometry;
    }

    TextBlock Text(string text, double size, FontWeight weight, string? colour = null)
    {
        var block = new TextBlock { Text = text, FontSize = size, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        block.SetValue(Typography.NumeralAlignmentProperty, FontNumeralAlignment.Tabular); // the width stays as the seconds change
        if (colour is not null) block.Foreground = (Brush)FindResource(colour);
        return block;
    }
}
