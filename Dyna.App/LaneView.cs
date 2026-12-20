using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>
/// 24 hours with a lane for each window: a line while it was open, a bar while it was in front. Dragging moves the time. The wheel scrolls,
/// with Ctrl it zooms, and over the names it goes through the lanes. The strip at the bottom is the whole day, with the part that is seen.
/// </summary>
sealed class LaneView : FrameworkElement
{
    const double Names = 170, Right = 14, Ruler = 30, Lane = 26, Map = 18, MapGap = 10;
    const int Day = 86400;
    static readonly Brush open = Frozen(0x63, 0x63, 0x68), seen = Frozen(0x3A, 0x3A, 0x3E), strip = Frozen(0x1F, 0x1F, 0x21);
    readonly Brush front = Of("Accent"), words = Of("Muted"), bright = Of("Text"), grid = Of("Separator"), page = Of("Page");
    double perSecond = 150.0 / 3600, from; // the second at the left
    int top; // the first lane that is seen
    bool onMap;
    readonly DrawingVisual hand = new(); // the time, on its own, so that the lanes needn't be drawn again while it moves
    string lit = "";

    public DeskHistory? History { get; private set; }
    public Func<string, ImageSource?> IconOf { get; set; } = _ => null;
    /// <summary>Somebody has chosen another second.</summary>
    public event Action<double>? Moved;

    public LaneView()
    {
        (Focusable, ClipToBounds, Cursor) = (true, true, Cursors.Hand);
        FocusVisualStyle = (Style)Application.Current.FindResource("FocusRing");
        AutomationProperties.SetName(this, "Timeline. The arrow keys move by a minute, with Shift by ten seconds");
        SizeChanged += (_, e) => Scroll(e.PreviousSize.Width == 0 ? Now - Span / 2 : from); // before, its size wasn't known
        AddVisualChild(hand);
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => hand;

    public void Show(DeskHistory history, double now)
    {
        (History, top) = (history, 0);
        Now = now;
        Scroll(now - Span / 2);
    }

    /// <summary>The second of the day.</summary>
    public double Now
    {
        get;
        set
        {
            field = Math.Clamp(value, 0, Day);
            if (Lit() != lit) InvalidateVisual(); // another window is in front, or open
            else DrawHand();
        }
    }

    double Room => Math.Max(1, ActualWidth - Names - Right);
    double Span => Room / perSecond;
    double Bottom => ActualHeight - Map - MapGap;
    int Visible => Math.Max(1, (int)((Bottom - Ruler) / Lane));
    double X(double second) => Names + (second - from) * perSecond;
    double MapX(double second) => Names + Room * second / Day;

    void Scroll(double to)
    {
        from = Math.Clamp(to, 0, Math.Max(0, Day - Span));
        InvalidateVisual();
    }

    /// <summary>While it plays.</summary>
    public void Follow()
    {
        if (Now < from || Now > from + Span * 0.85) Scroll(Now - Span * 0.15);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        var at = e.GetPosition(this);
        if (at.X < Names - 8) return;
        onMap = at.Y > Bottom;
        CaptureMouse();
        Drag(at);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured) Drag(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    void Drag(Point at)
    {
        if (onMap)
        {
            Scroll((at.X - Names) / Room * Day - Span / 2);
            return;
        }
        // Past the ends, the hours come along.
        if (at.X < Names) Scroll(from - (Names - at.X) / perSecond / 4);
        else if (at.X > Names + Room) Scroll(from + (at.X - Names - Room) / perSecond / 4);
        Move(from + (Math.Clamp(at.X, Names, Names + Room) - Names) / perSecond);
    }

    void Move(double to)
    {
        Now = to;
        Moved?.Invoke(Now);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        e.Handled = true;
        double x = e.GetPosition(this).X;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            double at = from + (Math.Max(x, Names) - Names) / perSecond;
            perSecond = Math.Clamp(perSecond * Math.Pow(1.2, e.Delta / 120.0), Room / Day, 0.6);
            Scroll(at - (Math.Max(x, Names) - Names) / perSecond);
        }
        else if (x < Names && History is not null)
        {
            top = Math.Clamp(top - Math.Sign(e.Delta), 0, Math.Max(0, History.Lanes.Count - Visible));
            InvalidateVisual();
        }
        else Scroll(from - e.Delta / 120.0 * Span / 8);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 60;
        double? to = e.Key switch { Key.Left => Now - step, Key.Right => Now + step, Key.Home => History?.First, Key.End => History?.Last, _ => null };
        if (e.Key is Key.Up or Key.Down && History is not null)
        {
            top = Math.Clamp(top + (e.Key == Key.Up ? -1 : 1), 0, Math.Max(0, History.Lanes.Count - Visible));
            InvalidateVisual();
            e.Handled = true;
        }
        if (to is not { } second) return;
        e.Handled = true;
        Move(Math.Clamp(second, 0, Day));
        if (Now < from || Now > from + Span) Scroll(Now - Span / 2);
    }

    /// <summary>Which lanes are seen as open and in front.</summary>
    string Lit() => History is null ? "" : string.Concat(History.Lanes.Skip(top).Take(Visible).Select(l => IsIn(l.Front) ? 'f' : IsIn(l.Open) ? 'o' : '-'));

    bool IsIn(List<(int From, int To)> spans)
    {
        foreach (var (a, b) in spans) if (a <= Now && b > Now) return true;
        return false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        lit = Lit();
        DrawHand();
        dc.DrawRectangle(Brushes.Transparent, null, new(RenderSize));
        if (History is null || ActualWidth < Names + 60 || ActualHeight < 90) return;

        // The hours
        int step = new[] { 60, 300, 600, 900, 1800, 3600, 7200, 10800, 21600 }.FirstOrDefault(s => s * perSecond >= 74, 21600);
        dc.PushClip(new RectangleGeometry(new(Names - 1, 0, Room + Right, Bottom)));
        for (int at = (int)(from / step) * step; at <= from + Span && at <= Day; at += step)
        {
            dc.DrawRectangle(grid, null, new(Math.Round(X(at)), Ruler, 1, Math.Max(0, Bottom - Ruler)));
            var label = Words(BatteryChart.Time(at / 60), 11, words);
            dc.DrawText(label, new(X(at) - label.Width / 2, 8));
        }
        dc.Pop();

        for (int i = 0; i < Visible && top + i < History.Lanes.Count; i++)
        {
            var lane = History.Lanes[top + i];
            double middle = Ruler + (i + 0.5) * Lane;
            bool isFront = IsIn(lane.Front), isOpen = isFront || IsIn(lane.Open);
            if (IconOf(lane.App) is { } icon) dc.DrawImage(icon, new(4, middle - 8, 16, 16));
            var name = Words(lane.Name, 12, isOpen ? bright : words, Names - 44);
            dc.DrawText(name, new(28, middle - name.Height / 2));
            if (isFront) dc.DrawEllipse(front, null, new(Names - 10, middle), 3, 3);
            dc.PushClip(new RectangleGeometry(new(Names, middle - Lane / 2, Room, Lane)));
            foreach (var (a, b) in lane.Open) Bar(a, b, open, 3);
            foreach (var (a, b) in lane.Front) Bar(a, b, front, 12);
            dc.Pop();

            void Bar(int a, int b, Brush brush, double height)
            {
                if (b < from || a > from + Span) return;
                double start = X(a), width = Math.Max(1.5, X(b) - start), round = Math.Min(2.5, width / 2);
                dc.DrawRoundedRectangle(brush, null, new(start, middle - height / 2, width, height), round, round);
            }
        }
        if (History.Lanes.Count > Visible)
        {
            double all = Bottom - Ruler, part = all * Visible / History.Lanes.Count;
            dc.DrawRoundedRectangle(open, null, new(0, Ruler + all * top / History.Lanes.Count, 2, part), 1, 1);
        }

        // The whole day
        double y = ActualHeight - Map;
        dc.DrawRoundedRectangle(strip, null, new(Names, y, Room, Map), 6, 6);
        dc.DrawRoundedRectangle(seen, null, new(MapX(from), y, Math.Max(8, Room * Math.Min(1, Span / Day)), Map), 6, 6);
        foreach (var (a, b) in History.On) dc.DrawRoundedRectangle(open, null, new(MapX(a), y + Map / 2 - 1.5, Math.Max(1.5, MapX(b) - MapX(a)), 3), 1.5, 1.5);
        var whole = Words("Whole day", 11, words);
        dc.DrawText(whole, new(28, y + (Map - whole.Height) / 2));

    }

    /// <summary>The time itself, above the lanes and in the strip.</summary>
    void DrawHand()
    {
        using var dc = hand.RenderOpen();
        if (History is null || ActualWidth < Names + 60 || ActualHeight < 90) return;
        dc.DrawRectangle(front, null, new(MapX(Now) - 1, ActualHeight - Map + 3, 2, Map - 6));
        double x = X(Now);
        if (x < Names - 1 || x > Names + Room + 1) return;
        dc.DrawRectangle(bright, null, new(x - 0.75, Ruler - 4, 1.5, Math.Max(0, Bottom - Ruler + 4)));
        var time = Words(DateTime.Today.AddSeconds(Math.Min(Now, Day - 1)).ToString("T", CultureInfo.CurrentCulture), 11.5, page);
        double wide = time.Width + 18, pill = Math.Clamp(x - wide / 2, Names - 4, ActualWidth - wide);
        dc.DrawRoundedRectangle(bright, null, new(pill, 4, wide, 22), 11, 11);
        dc.DrawText(time, new(pill + 9, 4 + (22 - time.Height) / 2));
    }

    static Brush Of(string key) => (Brush)Application.Current.FindResource(key);
    static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    FormattedText Words(string text, double size, Brush colour, double most = 0)
    {
        var text1 = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new("Segoe UI Variable Text, Segoe UI"), size, colour, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (most > 0) (text1.MaxTextWidth, text1.MaxLineCount, text1.Trimming) = (most, 1, TextTrimming.CharacterEllipsis);
        return text1;
    }
}
