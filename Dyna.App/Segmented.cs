using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>A row of choices on one track, with a highlight that slides to the chosen one. Its child is a panel of radio buttons.</summary>
public sealed class Segmented : Border
{
    const double Inset = 2;
    static readonly Brush Thumb = Frozen(Color.FromRgb(0x63, 0x63, 0x66));

    public static readonly DependencyProperty ThumbLeftProperty = DependencyProperty.Register(nameof(ThumbLeft), typeof(double), typeof(Segmented),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ThumbWidthProperty = DependencyProperty.Register(nameof(ThumbWidth), typeof(double), typeof(Segmented),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double ThumbLeft { get => (double)GetValue(ThumbLeftProperty); set => SetValue(ThumbLeftProperty, value); }
    public double ThumbWidth { get => (double)GetValue(ThumbWidthProperty); set => SetValue(ThumbWidthProperty, value); }

    public Segmented()
    {
        Background = Frozen(Color.FromArgb(0x3D, 0x76, 0x76, 0x80)); // see-through, so it shows on any background
        CornerRadius = new(9);
        Padding = new(Inset);
        HorizontalAlignment = HorizontalAlignment.Left;
        AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler((_, _) => MoveThumb(IsLoaded)));
        Loaded += (_, _) => MoveThumb(false);
        SizeChanged += (_, _) => MoveThumb(false);
    }

    static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    void MoveThumb(bool slide)
    {
        if (Child is not Panel panel || panel.Children.OfType<RadioButton>().FirstOrDefault(b => b.IsChecked == true) is not { } chosen) return;
        var slot = LayoutInformation.GetLayoutSlot(chosen);
        Motion.Slide(this, ThumbLeftProperty, Padding.Left + slot.X, slide);
        Motion.Slide(this, ThumbWidthProperty, slot.Width, slide);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double height = ActualHeight - 2 * Inset;
        if (ThumbWidth > 0 && height > 0)
            dc.DrawRoundedRectangle(Thumb, null, new Rect(ThumbLeft, Inset, ThumbWidth, height), 7, 7);
    }
}
