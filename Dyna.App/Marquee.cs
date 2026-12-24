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
    FormattedText? line;
    BitmapSource? strip;
    TimeSpan? start;
    double offset;
    Brush? resting, moving; // what is seen of it: fading out at the right, or at both ends

    public Marquee()
    {
        ClipToBounds = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
        IsVisibleChanged += (_, _) => Run();
        SizeChanged += (_, _) =>
        {
            (resting, moving) = (null, null);
            Run();
        };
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

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == Slot.ZoomProperty) strip = null;
    }

    /// <summary>The text with the gap after it, as a picture. Text itself is fitted to the pixels anew at every step, which makes it tremble.</summary>
    BitmapSource Strip
    {
        get
        {
            if (strip is not null) return strip;
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip * (double)GetValue(Slot.ZoomProperty);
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
        // The text itself fades. Painting over it with the island's colour would show on every look that isn't black.
        dc.PushOpacityMask(offset > 0 ? moving ??= Seen(true) : resting ??= Seen(false));
        dc.DrawImage(Strip, new(-offset, 0, Strip.Width, Strip.Height));
        dc.DrawImage(Strip, new(Strip.Width - offset, 0, Strip.Width, Strip.Height));
        dc.Pop();
    }

    Brush Seen(bool both)
    {
        double fade = Math.Min(0.5, FadeWidth / ActualWidth);
        var brush = new LinearGradientBrush([new(both ? Colors.Transparent : Colors.Black, 0), new(Colors.Black, fade), new(Colors.Black, 1 - fade), new(Colors.Transparent, 1)], new(0, 0), new(ActualWidth, 0)) { MappingMode = BrushMappingMode.Absolute };
        brush.Freeze();
        return brush;
    }
}
