using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>What an island can show.</summary>
interface IIslandView
{
    /// <summary>What comes in one after the other.</summary>
    IEnumerable<FrameworkElement> Parts { get; }
}

/// <summary>Room for one island next to the others. The room opens and closes with the island, so that the others move aside.</summary>
sealed class Slot : Decorator
{
    public const double Gap = 8;
    readonly ScaleTransform scale = new();

    public string Key { get; set; }
    public Island Island { get; }
    /// <summary>What it shows when the control panel isn't open in its place.</summary>
    public FrameworkElement? Own { get; set; }
    public FrameworkElement? View => Island.Child as FrameworkElement;
    public bool IsLeaving { get; private set; }
    public event Action? Gone;

    public Slot(string key, Style style)
    {
        Key = key;
        Child = Island = new Island { Style = style, Margin = new(0, Island.Gap, 0, 0) };
        (VerticalAlignment, RenderTransformOrigin, RenderTransform) = (VerticalAlignment.Top, new(0.5, 0), scale);
    }

    /// <summary>Comes in next to islands that are there already, or makes room for them.</summary>
    public void Enter()
    {
        Motion.Slide(this, RoomProperty, 0, animate: false);
        Show(true);
    }

    public void Show(bool shown)
    {
        IsLeaving = !shown;
        Motion.Spring(this, RoomProperty, shown);
    }

    /// <summary>Puts something else into the island, which glides to its size.</summary>
    public void Swap(FrameworkElement view, bool calm = false)
    {
        if (view.Parent is Island other) other.Child = null;
        if (View is null) Island.Child = view;
        else Change(() => Island.Child = view, calm);
    }

    /// <summary>Glides from the old content to the new.</summary>
    public void Change(Action change, bool calm = false)
    {
        var size = new Size(Island.ActualWidth, Island.ActualHeight);
        bool wasLarge = size.Height > 60;
        change();
        if (!IsLoaded || View is not IIslandView view) return;
        Motion.Morph(Island, size, calm);
        // Large content comes in as one, and when there is room for all of it.
        bool large = Island.DesiredSize.Height > 60;
        Motion.Pop(large ? [View!] : view.Parts, delay: large && !wasLarge ? 120 : large ? 20 : 60, fromCentre: true, calm: calm, together: large);
    }

    /// <summary>From 0, not there, to 1.</summary>
    static readonly DependencyProperty RoomProperty = DependencyProperty.Register("Room", typeof(double), typeof(Slot),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsMeasure, (d, e) =>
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
        Child.Arrange(new(Gap / 2 * Room + width * (Room - 1) / 2, 0, width, Child.DesiredSize.Height));
        return size;
    }
}
