using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>The desktop as it was, drawn from places and sizes: a plain box with the icon for each window. Never a picture of the screen.</summary>
sealed class DeskView : FrameworkElement
{
    static readonly Brush screen = Frozen(0x0B, 0x0B, 0x0C), behind = Frozen(0x1B, 0x1B, 0x1D), bar = Frozen(0x26, 0x26, 0x29), front = Frozen(0x24, 0x2A, 0x26), frontBar = Frozen(0x23, 0x4A, 0x2F);
    static readonly Pen edge = Line(Frozen(0x3E, 0x3E, 0x42), 1), rim = Line(Frozen(0x3A, 0x3A, 0x3D), 2);
    readonly Brush accent = Of("Accent"), words = Of("Muted"), bright = Of("Text");
    readonly Pen lit;

    public DeskView()
    {
        lit = Line(accent, 2);
        ClipToBounds = true;
    }

    public Func<string, ImageSource?> IconOf { get; set; } = _ => null;

    public DeskState State
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            InvalidateVisual();
        }
    } = new();

    static Brush Of(string key) => (Brush)Application.Current.FindResource(key);
    static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
    static Pen Line(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 80 || ActualHeight < 60) return;
        bool known = State is { On: true, HasPlaces: true, Screens.Count: > 0 };
        var screens = known ? State.Screens : [new Area(0, 0, 16, 10)]; // only a frame for the words then
        int left = screens.Min(s => s.X), top = screens.Min(s => s.Y), width = screens.Max(s => s.X + s.Width) - left, height = screens.Max(s => s.Y + s.Height) - top;
        double scale = Math.Min((ActualWidth - 4) / width, (ActualHeight - 4) / height);
        var origin = new Point((ActualWidth - width * scale) / 2, (ActualHeight - height * scale) / 2);
        Rect To(Area a) => new(origin.X + (a.X - left) * scale, origin.Y + (a.Y - top) * scale, a.Width * scale, a.Height * scale);

        foreach (var s in screens) dc.DrawRoundedRectangle(screen, rim, To(s), 12, 12);
        if (!known)
        {
            Say(dc, To(screens[0]));
            return;
        }
        var all = new GeometryGroup { FillRule = FillRule.Nonzero };
        foreach (var s in screens) all.Children.Add(new RectangleGeometry(To(s), 12, 12));
        dc.PushClip(all);
        foreach (var window in State.Windows) Draw(dc, window, To(window.Place));
        dc.Pop();
        foreach (var s in screens) dc.DrawRoundedRectangle(null, rim, To(s), 12, 12);
        if (State.Away) Pill(dc, "Away", To(screens[0]));
    }

    void Draw(DrawingContext dc, DeskWindow window, Rect box)
    {
        bool isFront = window.Id == State.Front?.Id;
        double round = Math.Min(7, Math.Min(box.Width, box.Height) / 4), title = Math.Min(20, box.Height);
        dc.PushClip(new RectangleGeometry(box, round, round));
        dc.DrawRectangle(isFront ? front : behind, null, box);
        dc.DrawRectangle(isFront ? frontBar : bar, null, new(box.X, box.Y, box.Width, title));
        var icon = IconOf(window.App);
        if (icon is not null && box.Width > 18 && title >= 16) dc.DrawImage(icon, new(box.X + 6, box.Y + 4, 12, 12));
        if (box.Width > 60 && title >= 16)
        {
            var name = Words(isFront && State.Front is { Title.Length: > 0 } f ? $"{window.App}  {f.Title}" : window.App, 10.5, isFront ? bright : words, box.Width - 30);
            dc.DrawText(name, new(box.X + 23, box.Y + (title - name.Height) / 2));
        }
        double big = Math.Min(40, Math.Min(box.Width, box.Height - title) * 0.4);
        if (icon is not null && big >= 14)
        {
            dc.PushOpacity(isFront ? 1 : 0.55);
            dc.DrawImage(icon, new(box.X + (box.Width - big) / 2, box.Y + title + (box.Height - title - big) / 2, big, big));
            dc.Pop();
        }
        dc.Pop();
        dc.DrawRoundedRectangle(null, isFront ? lit : edge, box, round, round);
    }

    /// <summary>Why there is nothing to see, with the apps that were open where that is known.</summary>
    void Say(DrawingContext dc, Rect box)
    {
        var what = Words(State.On ? "Where the windows were wasn't kept at that time" : State.Off, 14, bright, box.Width - 40);
        double middle = box.Y + box.Height / 2;
        dc.DrawText(what, new(box.X + (box.Width - what.Width) / 2, middle - what.Height - 4));
        if (!State.On || State.Apps.Count == 0) return;
        double at = box.X + (box.Width - State.Apps.Count * 34 + 10) / 2;
        foreach (var app in State.Apps)
        {
            if (IconOf(app) is { } icon) dc.DrawImage(icon, new(at, middle + 10, 24, 24));
            if (app == State.Front?.App) dc.DrawRoundedRectangle(accent, null, new(at + 4, middle + 38, 16, 3), 1.5, 1.5);
            at += 34;
        }
    }

    void Pill(DrawingContext dc, string text, Rect box)
    {
        var what = Words(text, 13, bright, box.Width);
        var pill = new Rect(box.X + (box.Width - what.Width) / 2 - 16, box.Y + 14, what.Width + 32, 30);
        dc.DrawRoundedRectangle(screen, edge, pill, 15, 15);
        dc.DrawText(what, new(pill.X + 16, pill.Y + (30 - what.Height) / 2));
    }

    FormattedText Words(string text, double size, Brush colour, double most) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new("Segoe UI Variable Text, Segoe UI"), size, colour, VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = Math.Max(1, most), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
}
