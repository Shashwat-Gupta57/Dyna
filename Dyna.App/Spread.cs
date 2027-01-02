using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Dyna.App;

/// <summary>
/// The line of a sleek island. When the settings want it longer (<see cref="Slot.LengthProperty"/>), what comes last in it moves to its end,
/// and the room is between.
/// </summary>
public class Spread : StackPanel
{
    double more, natural;

    /// <summary>The first part that moves to the end. None at -1: then it stays as long as its content.</summary>
    public int Far { get; set; } = -1;
    /// <summary>The end is at the end of the room it gets, as below a longer line.</summary>
    public bool Fills { get; set; }

    protected override Size MeasureOverride(Size available)
    {
        var size = base.MeasureOverride(available);
        double length = Orientation == Orientation.Horizontal ? size.Width : size.Height;
        natural = length;
        more = Far < 0 ? 0 : Math.Max(0, Math.Min(length * (double)GetValue(Slot.LengthProperty), (double)GetValue(Slot.ShareProperty)) - length);
        return Orientation == Orientation.Horizontal ? new(size.Width + more, size.Height) : new(size.Width, size.Height + more);
    }

    protected override Size ArrangeOverride(Size size)
    {
        size = base.ArrangeOverride(size);
        if (Fills && Orientation == Orientation.Horizontal) more = Math.Max(0, size.Width - natural);
        if (more > 0)
            for (int i = Far; i < Children.Count; i++)
            {
                var place = LayoutInformation.GetLayoutSlot((FrameworkElement)Children[i]);
                if (Orientation == Orientation.Horizontal) place.X += more;
                else place.Y += more;
                Children[i].Arrange(place);
            }
        return size;
    }
}
