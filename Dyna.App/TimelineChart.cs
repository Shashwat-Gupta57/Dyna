using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>A lane for each app: a line while it is open, a bar while it is in front. The mouse reads off a moment, and a click looks closer.</summary>
sealed class TimelineChart : FrameworkElement
{
    const double Left = 136, Right = 16, Top = 26, Lane = 26, Below = 24;
    const int MostLanes = 8;
    static readonly Brush open = Frozen(Color.FromRgb(0x63, 0x63, 0x68));
    readonly Brush front = Of("Accent"), words = Of("Muted"), bright = Of("Text"), grid = Of("Separator");
    readonly DayUse use;
    readonly int from, to;
    readonly List<(string App, ImageSource? Icon)> lanes;
    double? mouse;

    /// <summary>With the second of the day.</summary>
    public event Action<int>? Clicked;

    public TimelineChart(DayUse use, int from, int to, Func<string, ImageSource?> iconOf)
    {
        (this.use, this.from, this.to) = (use, from, to);
        lanes = [.. Lanes(use, from, to).Select(app => (app, use.Apps.TryGetValue(app, out var a) ? iconOf(a.Program) : null))];
        Height = Top + lanes.Count * Lane + Below;
        AutomationProperties.SetName(this, $"Timeline from {Time(from)} to {Time(to)}. Most in front: {string.Join(", ", lanes.Take(3).Select(l => l.App))}");
    }

    static Brush Of(string key) => (Brush)Application.Current.FindResource(key);
    static Brush Frozen(Color colour)
    {
        var brush = new SolidColorBrush(colour);
        brush.Freeze();
        return brush;
    }
    static string Time(int second) => BatteryChart.Time(second / 60);

    /// <summary>The apps that were in front the longest in this time.</summary>
    internal static List<string> Lanes(DayUse use, int from, int to) =>
        [.. use.Front.Where(s => s.To > from && s.From < to).GroupBy(s => s.App).OrderByDescending(g => g.Sum(s => Math.Min(to, s.To) - Math.Max(from, s.From))).Take(MostLanes).Select(g => g.Key)];

    double X(double second) => Left + (ActualWidth - Left - Right) * (second - from) / (to - from);
    int SecondAt(double x) => (int)Math.Clamp(from + (x - Left) / (ActualWidth - Left - Right) * (to - from), from, to - 1);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        mouse = e.GetPosition(this).X;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        mouse = null;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => Clicked?.Invoke(SecondAt(e.GetPosition(this).X));

    protected override void OnRender(DrawingContext dc)
    {
        double bottom = Top + lanes.Count * Lane, end = ActualWidth - Right;
        if (end <= Left) return;
        dc.DrawRectangle(Brushes.Transparent, null, new(RenderSize)); // for the mouse
        int step = new[] { 600, 3600, 7200, 10800, 14400, 21600 }.First(s => (to - from) / s <= 6);
        for (int at = from; at <= to; at += step)
        {
            dc.DrawRectangle(grid, null, new(Math.Round(X(at)), Top, 1, bottom - Top));
            var label = Words(Time(at), 11, words);
            dc.DrawText(label, new(Math.Min(X(at) - label.Width / 2, ActualWidth - label.Width - 2), bottom + 6));
        }

        for (int i = 0; i < lanes.Count; i++)
        {
            double middle = Top + (i + 0.5) * Lane;
            if (lanes[i].Icon is { } icon) dc.DrawImage(icon, new(6, middle - 8, 16, 16));
            var name = Words(lanes[i].App, 12, bright, Left - 40);
            dc.DrawText(name, new(28, middle - name.Height / 2));
            foreach (var span in use.Open.Where(s => s.App == lanes[i].App)) Bar(span, dc, open, middle, 3);
            foreach (var span in use.Front.Where(s => s.App == lanes[i].App)) Bar(span, dc, front, middle, 12);
        }

        if (mouse is not { } x || x < Left || x > end)
        {
            // What the two mean.
            double right = end;
            foreach (var (text, brush, height) in new[] { ("Open", open, 3.0), ("In front", front, 10.0) })
            {
                var label = Words(text, 11, words);
                dc.DrawText(label, new(right -= label.Width, 3));
                dc.DrawRoundedRectangle(brush, null, new(right -= 20, 3 + (label.Height - height) / 2, 14, height), 1.5, 1.5);
                right -= 14;
            }
            return;
        }
        dc.DrawRectangle(words, null, new(x - 0.5, Top, 1, bottom - Top));
        int second = SecondAt(x);
        var now = use.Front.FirstOrDefault(s => s.From <= second && s.To > second);
        int others = use.Open.Where(s => s.From <= second && s.To > second && s.App != now?.App).Select(s => s.App).Distinct().Count();
        var what = now is null ? others > 0 ? "away" : "off" : now.Title.Length > 0 ? $"{now.App}: {now.Title}" : now.App;
        var more = Words(others > 0 ? $"+ {others} open" : "", 12, words);
        dc.DrawText(more, new(end - more.Width, 2));
        dc.DrawText(Words($"{Time(second)}  {what}", 12, bright, Math.Max(60, end - more.Width - 18)), new(6, 2));
    }

    void Bar(Span span, DrawingContext dc, Brush brush, double middle, double height)
    {
        if (span.To <= from || span.From >= to) return;
        double start = X(Math.Max(from, span.From)), width = Math.Max(1.5, X(Math.Min(to, span.To)) - start), round = Math.Min(2, width / 2);
        dc.DrawRoundedRectangle(brush, null, new(start, middle - height / 2, width, height), round, round);
    }

    FormattedText Words(string text, double size, Brush colour, double most = 0)
    {
        var words = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new("Segoe UI Variable Text, Segoe UI"), size, colour, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (most > 0) (words.MaxTextWidth, words.MaxLineCount, words.Trimming) = (most, 1, TextTrimming.CharacterEllipsis);
        return words;
    }
}
