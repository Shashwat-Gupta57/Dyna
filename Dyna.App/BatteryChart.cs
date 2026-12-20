using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>The battery over one day. The mouse reads off a moment.</summary>
sealed class BatteryChart : FrameworkElement
{
    const double Left = 40, Right = 14, Top = 26, Below = 34, Gap = 15 /* minutes without a point: the PC was off */, Day = 24 * 60;
    readonly List<BatteryPoint> points;
    readonly Brush line = (Brush)Application.Current.FindResource("Accent"), words = (Brush)Application.Current.FindResource("Muted"), bright = (Brush)Application.Current.FindResource("Text"), grid = (Brush)Application.Current.FindResource("Separator");
    BatteryPoint? read;

    public BatteryChart(List<BatteryPoint> points)
    {
        (this.points, Height) = (points, 176);
        AutomationProperties.SetName(this, $"Battery: {points[0].Percent}% at {Time(points[0].Minute)}, {points[^1].Percent}% at {Time(points[^1].Minute)}, lowest {points.Min(p => p.Percent)}%");
    }

    static string Time(int minute) => DateTime.Today.AddMinutes(minute).ToString("t", CultureInfo.CurrentCulture);

    double X(double minute) => Left + (ActualWidth - Left - Right) * minute / Day;
    double Y(double percent) => Top + (ActualHeight - Top - Below) * (1 - percent / 100);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        double minute = (e.GetPosition(this).X - Left) / (ActualWidth - Left - Right) * Day;
        read = points.MinBy(p => Math.Abs(p.Minute - minute));
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        read = null;
        InvalidateVisual();
    }

    /// <summary>The stretches in which the PC was on.</summary>
    internal static List<List<BatteryPoint>> Stretches(IEnumerable<BatteryPoint> points)
    {
        var all = new List<List<BatteryPoint>>();
        foreach (var point in points)
            if (all.Count > 0 && point.Minute - all[^1][^1].Minute <= Gap) all[^1].Add(point);
            else all.Add([point]);
        return all;
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new(RenderSize)); // for the mouse
        foreach (int percent in new[] { 0, 50, 100 })
        {
            dc.DrawRectangle(grid, null, new(Left, Math.Round(Y(percent)), Math.Max(0, ActualWidth - Left - Right), 1));
            var label = Words($"{percent}%", 11, words);
            dc.DrawText(label, new(Left - 8 - label.Width, Y(percent) - label.Height / 2));
        }
        foreach (int hour in new[] { 0, 6, 12, 18, 24 })
        {
            var label = Words(DateTime.Today.AddHours(hour).ToString("t", CultureInfo.CurrentCulture), 11, words);
            dc.DrawText(label, new(Math.Clamp(X(hour * 60) - label.Width / 2, Left - 8, ActualWidth - label.Width - 2), ActualHeight - label.Height - 4));
        }

        var fill = line.Clone();
        fill.Opacity = 0.12;
        var pen = new Pen(line, 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        foreach (var stretch in Stretches(points))
        {
            for (int i = 1; i < stretch.Count; i++)
                if (stretch[i - 1].PluggedIn) dc.DrawRectangle(bright, null, new(X(stretch[i - 1].Minute), Y(0) + 5, Math.Max(1, X(stretch[i].Minute) - X(stretch[i - 1].Minute)) + 0.7, 3));
            if (stretch.Count == 1) { dc.DrawEllipse(line, null, At(stretch[0]), 2, 2); continue; }
            dc.DrawGeometry(fill, null, Along(stretch, closed: true));
            dc.DrawGeometry(null, pen, Along(stretch, closed: false));
        }
        // What the white line at the bottom means.
        if (points.Any(p => p.PluggedIn))
        {
            var label = Words("Plugged in", 11, words);
            dc.DrawText(label, new(ActualWidth - Right - label.Width, 3));
            dc.DrawRectangle(bright, null, new(ActualWidth - Right - label.Width - 20, 3 + label.Height / 2 - 1, 14, 3));
        }

        if (read is null) return;
        var at = At(read);
        dc.DrawRectangle(words, null, new(at.X - 0.5, Y(100), 1, Y(0) - Y(100)));
        dc.DrawEllipse(line, new((Brush)Application.Current.FindResource("Card"), 2), at, 5, 5);
        dc.DrawText(Words($"{read.Percent}%  {Time(read.Minute)}{(read.PluggedIn ? ", plugged in" : "")}", 12, bright), new(Left, 2));
    }

    Point At(BatteryPoint point) => new(X(point.Minute), Y(point.Percent));

    StreamGeometry Along(List<BatteryPoint> stretch, bool closed)
    {
        var shape = new StreamGeometry();
        using (var to = shape.Open())
        {
            to.BeginFigure(closed ? new(X(stretch[0].Minute), Y(0)) : At(stretch[0]), closed, closed);
            to.PolyLineTo([.. stretch.Select(At)], true, true);
            if (closed) to.LineTo(new(X(stretch[^1].Minute), Y(0)), true, true);
        }
        shape.Freeze();
        return shape;
    }

    FormattedText Words(string text, double size, Brush colour) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new("Segoe UI Variable Text, Segoe UI"), size, colour, VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
