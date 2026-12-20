using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>Room for one more audio island next to the first. The room opens and closes with the island, so that the others move aside.</summary>
sealed class Slot : Decorator
{
    public const double Gap = 8;
    readonly ScaleTransform scale = new(0, 0);

    public AudioView Audio { get; }
    public Island Island { get; }
    public bool IsLeaving { get; private set; }
    public event Action? Gone;

    public Slot(AudioView audio, Style style)
    {
        Audio = audio;
        Child = Island = new Island { Style = style, Child = audio, Margin = new(0, Island.Gap, 0, 0) };
        (VerticalAlignment, RenderTransformOrigin, RenderTransform, Opacity) = (VerticalAlignment.Top, new(0.5, 0), scale, 0);
    }

    public void Show(bool shown)
    {
        IsLeaving = !shown;
        Motion.Spring(this, RoomProperty, shown);
    }

    /// <summary>From 0, not there, to 1.</summary>
    static readonly DependencyProperty RoomProperty = DependencyProperty.Register("Room", typeof(double), typeof(Slot),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure, (d, e) =>
        {
            var (slot, room) = ((Slot)d, Math.Max(0, (double)e.NewValue));
            slot.scale.ScaleX = slot.scale.ScaleY = room;
            slot.Opacity = Math.Min(1, room);
            if (slot.IsLeaving && room < 0.001) slot.Dispatcher.BeginInvoke(() => { if (slot.IsLeaving) slot.Gone?.Invoke(); });
        }));

    double Room => Math.Max(0, (double)GetValue(RoomProperty));

    protected override Size MeasureOverride(Size available)
    {
        Child.Measure(new(double.PositiveInfinity, available.Height));
        return new((Child.DesiredSize.Width + Gap) * Room, Child.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double width = Child.DesiredSize.Width;
        Child.Arrange(new(Gap * Room + width * (Room - 1) / 2, 0, width, Child.DesiredSize.Height));
        return size;
    }
}
