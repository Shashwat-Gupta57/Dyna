using System.Windows.Controls;

namespace Dyna.App;

/// <summary>The black island at the top of the screen.</summary>
public sealed class Island : Border
{
    /// <summary>Between the island and the edge of the screen.</summary>
    public const double Gap = 4;

    /// <summary>Half circles while it is low. A fixed larger radius would draw them as ellipses.</summary>
    public Island() => SizeChanged += (_, e) => CornerRadius = new(Math.Min(36, e.NewSize.Height / 2));
}
