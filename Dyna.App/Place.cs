namespace Dyna.App;

public enum Edge { Top, Bottom, Left, Right }

/// <summary>Along the edge, from the left or from the top.</summary>
public enum Spot { Start, Middle, End }

/// <summary>Where on the screen the islands are.</summary>
readonly record struct Place(Edge Edge, Spot Spot)
{
    public static Place Chosen => new(Settings.Current.Edge, Settings.Current.Spot);
    public static IEnumerable<Place> All => from edge in Enum.GetValues<Edge>() from spot in Enum.GetValues<Spot>() select new Place(edge, spot);

    /// <summary>At the sides, the islands stand below each other.</summary>
    public bool IsColumn => Edge is Edge.Left or Edge.Right;

    public string Name => $"{Edge}, {(Spot, IsColumn) switch { (Spot.Middle, _) => "centre", (Spot.Start, true) => "top", (Spot.End, true) => "bottom", (Spot.Start, _) => "left", _ => "right" }}";

    /// <summary>Kept free in the corners at the top, for the buttons of a window that fills the screen.</summary>
    public (double Top, double Right) Free => (Edge, Spot) switch
    {
        (Edge.Top, Spot.End) => (0, 142),
        (Edge.Left or Edge.Right, Spot.Start) => (48, 0),
        _ => default,
    };

    /// <summary>The outermost row of pixels, at this part of it. Not the corners, where other things are.</summary>
    public bool IsAsked(Desktop.RECT screen, (int X, int Y) mouse)
    {
        bool atEdge = Edge switch
        {
            Edge.Top => mouse.Y == screen.Top,
            Edge.Bottom => mouse.Y == screen.Bottom - 1,
            Edge.Left => mouse.X == screen.Left,
            _ => mouse.X == screen.Right - 1,
        };
        double along = IsColumn ? (double)(mouse.Y - screen.Top) / (screen.Bottom - screen.Top) : (double)(mouse.X - screen.Left) / (screen.Right - screen.Left);
        return atEdge && Spot switch { Spot.Start => along is >= 0.08 and <= 0.3, Spot.Middle => along is >= 0.3 and <= 0.7, _ => along is >= 0.7 and <= 0.92 };
    }
}
