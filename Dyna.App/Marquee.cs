using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dyna.App;

/// <summary>One line of text. When it doesn't fit, it runs past in a loop, after resting at its beginning.</summary>
public sealed class Marquee : FrameworkElement
{
    const double Gap = 36, Speed = 30 /* a second */, FadeWidth = 10, Rest = 2 /* seconds */;
    static readonly Brush FadeLeft = Fade(1, 0), FadeRight = Fade(0, 1);
    FormattedText? line;
    BitmapSource? strip;
    TimeSpan? start;
    double offset;

    public Marquee()
    {
        ClipToBounds = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
        IsVisibleChanged += (_, _) => Run();
        SizeChanged += (_, _) => Run();
    }

    public string Text
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            (line, strip) = (null, null);
            AutomationProperties.SetName(this, value);
            InvalidateMeasure();
            Run();
        }
    } = "";

    FormattedText Line => line ??= new(Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new(TextElement.GetFontFamily(this), FontStyles.Normal, TextElement.GetFontWeight(this), FontStretches.Normal),
        TextElement.GetFontSize(this), TextElement.GetForeground(this), VisualTreeHelper.GetDpi(this).PixelsPerDip);

    bool Fits => Line.WidthIncludingTrailingWhitespace <= ActualWidth + 1; // its own width may have been rounded down

    /// <summary>The text with the gap after it, as a picture. Text itself is fitted to the pixels anew at every step, which makes it tremble.</summary>
    BitmapSource Strip
    {
        get
        {
            if (strip is not null) return strip;
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen()) dc.DrawText(Line, new(0, 0));
            var picture = new RenderTargetBitmap((int)Math.Ceiling((Line.WidthIncludingTrailingWhitespace + Gap) * dpi), (int)Math.Ceiling(Line.Height * dpi), 96 * dpi, 96 * dpi, PixelFormats.Pbgra32);
            picture.Render(visual);
            picture.Freeze();
            return strip = picture;
        }
    }

    void Run()
    {
        Pulse.Beat -= Move;
        (start, offset) = (null, 0);
        InvalidateVisual(); // or it would rest where it was when last seen
        if (IsVisible && ActualWidth > 0 && !Fits && !Motion.Off) Pulse.Beat += Move;
    }

    void Move(TimeSpan time)
    {
        double at = Math.Max(0, (time - (start ??= time)).TotalSeconds % (Rest + Strip.Width / Speed) - Rest) * Speed;
        if (at == offset) return; // resting
        offset = at;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size available) => new(Math.Min(available.Width, Line.WidthIncludingTrailingWhitespace), Line.Height);

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth == 0) return;
        if (Fits)
        {
            dc.DrawText(Line, new(0, 0));
            return;
        }
        dc.DrawImage(Strip, new(-offset, 0, Strip.Width, Strip.Height));
        dc.DrawImage(Strip, new(Strip.Width - offset, 0, Strip.Width, Strip.Height));
        // Painted over with the island's colour: real transparency would take several times the work.
        if (offset > 0) dc.DrawRectangle(FadeLeft, null, new(0, 0, FadeWidth, ActualHeight));
        dc.DrawRectangle(FadeRight, null, new(ActualWidth - FadeWidth, 0, FadeWidth, ActualHeight));
    }

    static Brush Fade(byte left, byte right)
    {
        static Color Island(byte shown) => Color.FromArgb((byte)(shown * 255), 0x0B, 0x0B, 0x0C);
        var brush = new LinearGradientBrush(Island(left), Island(right), 0);
        brush.Freeze();
        return brush;
    }
}
