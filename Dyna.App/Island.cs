using System.Windows;
using System.Windows.Controls;

namespace Dyna.App;

/// <summary>The black island at an edge of the screen.</summary>
public sealed class Island : Border
{
    /// <summary>Between the island and the edge of the screen.</summary>
    public const double Gap = 4;

    public Edge Edge { get; }
    /// <summary>Sleek and upright, so it opens downwards and not sideways.</summary>
    public bool IsUpright => ActualHeight > ActualWidth && ActualWidth < 60;
    /// <summary>The point at its edge, towards which it shrinks.</summary>
    public Point Origin => Edge switch { Edge.Top => new(0.5, 0), Edge.Bottom => new(0.5, 1), Edge.Left => new(0, 0.5), _ => new(1, 0.5) };

    /// <summary>Half circles while it is low. A fixed larger radius would draw them as ellipses.</summary>
    public Island(Edge edge)
    {
        Edge = edge;
        Margin = edge switch { Edge.Top => new(0, Gap, 0, 0), Edge.Bottom => new(0, 0, 0, Gap), Edge.Left => new(Gap, 0, 0, 0), _ => new(0, 0, Gap, 0) };
        SizeChanged += (_, e) => CornerRadius = new(Math.Min(36, Math.Min(e.NewSize.Width, e.NewSize.Height) / 2));
    }
}
