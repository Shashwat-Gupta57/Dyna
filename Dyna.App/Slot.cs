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
    readonly bool column;

    public string Key { get; set; }
    public Island Island { get; }
    /// <summary>What it shows when the control panel isn't open in its place.</summary>
    public FrameworkElement? Own { get; set; }
    public FrameworkElement? View => Island.Child as FrameworkElement;
    public bool IsLeaving { get; private set; }
    public event Action? Gone;

    readonly bool part;

    /// <param name="part">In the one island, which has the shape and the place at the edge.</param>
    public Slot(string key, Style style, Place place, bool part = false)
    {
        (Key, column, this.part) = (key, place.IsColumn, part);
        Child = Island = new Island(place.Edge) { Style = style };
        if (column) HorizontalAlignment = place.Edge == Edge.Left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        else VerticalAlignment = place.Edge == Edge.Top ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        (RenderTransformOrigin, RenderTransform) = (Island.Origin, scale);
        if (!part) return;
        (Island.Margin, Island.BorderThickness, Island.Background) = (default, default, Brushes.Transparent);
        (HorizontalAlignment, VerticalAlignment, RenderTransformOrigin) = (HorizontalAlignment.Center, VerticalAlignment.Top, new(0.5, 0.5));
    }

    /// <summary>The size it has, or is on its way to.</summary>
    public Size Final
    {
        get
        {
            var size = View is AudioView audio ? audio.Final : Motion.GoesTo(Island) ?? Island.DesiredSize;
            return new(size.Width * Zoom, size.Height * Zoom);
        }
    }

    public bool IsTall => Final.Height / Zoom > 80;

    /// <summary>For what is drawn as a picture, so that it is as sharp as the rest.</summary>
    public static readonly DependencyProperty ZoomProperty = DependencyProperty.RegisterAttached("Zoom", typeof(double), typeof(Slot),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.Inherits));
    /// <summary>Of a sleek island, 1 as long as its content.</summary>
    public static readonly DependencyProperty LengthProperty = DependencyProperty.RegisterAttached("Length", typeof(double), typeof(Slot),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure));
    /// <summary>What a stretched island may take of the row, so that a large one isn't made small again to fit.</summary>
    public static readonly DependencyProperty ShareProperty = DependencyProperty.RegisterAttached("Share", typeof(double), typeof(Slot),
        new FrameworkPropertyMetadata(double.PositiveInfinity, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure));
    double grown = 1; // since the last movement
    bool stretched;

    public double Length
    {
        get => (double)GetValue(LengthProperty);
        set
        {
            if (value == Length) return;
            SetValue(LengthProperty, value);
            stretched = true;
        }
    }

    public double Share
    {
        get => (double)GetValue(ShareProperty);
        set
        {
            if (value == Share) return;
            SetValue(ShareProperty, value);
            stretched |= Length > 1;
        }
    }

    /// <summary>The room for its content across the row.</summary>
    public double Most { get; set; } = double.PositiveInfinity;

    /// <summary>The size of all of it, from the settings. 1 as it is made.</summary>
    public double Zoom
    {
        get => (double)GetValue(ZoomProperty);
        set
        {
            if (value == Zoom) return;
            grown *= value / Zoom;
            SetValue(ZoomProperty, value);
            LayoutTransform = new ScaleTransform(value, value);
        }
    }

    /// <summary>After <see cref="Zoom"/> or <see cref="Length"/>, if nothing else has moved it to its new size.</summary>
    public void Settle()
    {
        if (grown != 1 || stretched) Change(() => (View as AudioView)?.Refit());
    }

    /// <summary>Along the row, with the gap.</summary>
    public double Taken(double least = 0) => (Math.Max(least, Island.ActualWidth) + Gap) * Zoom;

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
        var size = new Size(Island.ActualWidth / grown, Island.ActualHeight / grown); // as large on screen as before
        (grown, stretched) = (1, false);
        static bool IsLarge(Size size) => size.Height > 60 && size.Width > 60;
        bool wasLarge = IsLarge(size);
        change();
        if (!IsLoaded || View is not IIslandView view) return;
        Motion.Morph(Island, size, calm);
        // Large content comes in as one, and when there is room for all of it.
        bool large = IsLarge(Island.DesiredSize);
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
        Child.Measure(column ? new(Math.Min(Most, available.Width), double.PositiveInfinity) : new(double.PositiveInfinity, Math.Min(Most, available.Height)));
        var (width, height) = (Child.DesiredSize.Width, Child.DesiredSize.Height);
        if (part) return new(width, height);
        return column ? new(width, (height + Gap) * Room) : new((width + Gap) * Room, height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        var (width, height) = (Child.DesiredSize.Width, Child.DesiredSize.Height);
        if (part)
        {
            Child.Arrange(new(0, 0, width, height));
            return size;
        }
        Child.Arrange(column ? new(0, Start(height), width, height) : new(Start(width), 0, width, height));
        return size;

        double Start(double length) => Gap / 2 * Room + length * (Room - 1) / 2;
    }
}
