using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Windows.UI.Composition;
using Color = Windows.UI.Color;
using Wpf = System.Windows.Media;

namespace Dyna.App;

/// <summary>What the compositor needs to know to show a scene.</summary>
/// <param name="Live">The app's picture, kept up to date by the stage.</param>
/// <param name="Under">The place as it was, which goes at the end. None when the app has been closed: the screen below is right.</param>
/// <param name="Place">Of the app on the stage.</param>
/// <param name="SurfaceOf">Makes one of a picture.</param>
sealed record Setting(Compositor Compositor, ContainerVisual Root, CompositionDrawingSurface Live, ContainerVisual? Under, Func<byte[], int, int, CompositionDrawingSurface> SurfaceOf, Area Place, Vector2 Stage, float Scale, float Radius);

/// <summary>An app put together from its parts (<see cref="Parts"/>), as soon as it has stopped changing. Moves only when told, so that all has one clock.</summary>
abstract class Scene : IDisposable
{
    protected const double Patience = 1500;
    protected readonly Compositor compositor;
    /// <summary>With the app's round corners, and what is drawn above it, on the whole stage.</summary>
    protected readonly ContainerVisual window, above;
    protected readonly ContainerVisual? under;
    protected readonly Vector2 origin, size, stage;
    protected readonly float scale;
    readonly Setting setting;
    readonly List<IDisposable> made = [];
    readonly Dictionary<int, CompositionColorBrush> brushes = [];
    protected Parts? parts;
    bool settled;
    SpriteVisual? whole;

    protected Scene(Setting setting)
    {
        (this.setting, compositor, under, stage, scale) = (setting, setting.Compositor, setting.Under, setting.Stage, setting.Scale);
        var place = setting.Place;
        (origin, size) = (new(place.X, place.Y), new(place.Width, place.Height));
        window = compositor.CreateContainerVisual();
        (window.Offset, window.Size) = (new(origin, 0), size);
        var round = compositor.CreateRoundedRectangleGeometry();
        (round.Size, round.CornerRadius) = (size, new(setting.Radius));
        window.Clip = compositor.CreateGeometricClip(round);
        above = compositor.CreateContainerVisual();
        setting.Root.Children.InsertAtTop(window);
        setting.Root.Children.InsertAtTop(above);
    }

    /// <summary>Still wants to know what the app looks like.</summary>
    public abstract bool IsLooking { get; }

    /// <summary>The app as it was a moment ago.</summary>
    public virtual void Look(Parts now) => (settled, parts) = (now.IsSettled(parts, scale), now);

    /// <param name="now">In ms at the usual speed.</param>
    /// <returns>Whether there is still something to do.</returns>
    public abstract bool Move(double now);

    protected bool IsReady(double now) => parts is not null && (settled || now >= Patience);

    /// <summary>The app has been closed: it is seen as it was until its parts are known, and then it is taken apart (<see cref="TakeApart"/>).</summary>
    public void Hold() => window.Children.InsertAtTop(whole = Piece(setting.Place with { X = 0, Y = 0 }, default));

    /// <summary>Everything as it is at the end. From then on the time given to <see cref="Move"/> goes down to 0.</summary>
    /// <returns>How long it takes, in ms at the usual speed.</returns>
    public double TakeApart(Parts of)
    {
        parts = of;
        double length = Finished();
        window.Children.Remove(whole!);
        return length;
    }

    protected abstract double Finished();

    /// <summary>There is no picture of it.</summary>
    protected bool IsHopeless(double now) => parts is null && now > Patience * 2;

    protected static double Soft(double x) => (x = Math.Clamp(x, 0, 1)) < 0.5 ? 4 * x * x * x : 1 - Math.Pow(2 - 2 * x, 3) / 2;

    protected SpriteVisual Patch(Area box, int colour, Vector2 from)
    {
        var patch = compositor.CreateSpriteVisual();
        (patch.Offset, patch.Size, patch.Brush) = (new(box.X - from.X, box.Y - from.Y, 0), new(box.Width, box.Height), Brush(colour));
        return patch;
    }

    /// <summary>A part of the app's live picture.</summary>
    protected SpriteVisual Piece(Area box, Vector2 from)
    {
        var brush = compositor.CreateSurfaceBrush(setting.Live);
        (brush.Stretch, brush.HorizontalAlignmentRatio, brush.VerticalAlignmentRatio, brush.Offset) = (CompositionStretch.None, 0, 0, new(-box.X, -box.Y));
        var piece = compositor.CreateSpriteVisual();
        (piece.Offset, piece.Size, piece.Brush) = (new(box.X - from.X, box.Y - from.Y, 0), new(box.Width, box.Height), brush);
        return piece;
    }

    protected CompositionColorBrush Brush(int colour)
    {
        if (!brushes.TryGetValue(colour, out var brush)) brushes[colour] = brush = compositor.CreateColorBrush(Color.FromArgb(255, (byte)(colour >> 16), (byte)(colour >> 8), (byte)colour));
        return brush;
    }

    /// <summary>Drawn once by WPF, then only moved.</summary>
    protected SpriteVisual Drawing(FrameworkElement look, float bigger = 1)
    {
        look.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        look.Arrange(new(look.DesiredSize));
        double by = scale * bigger;
        int width = (int)Math.Ceiling(look.DesiredSize.Width * by), height = (int)Math.Ceiling(look.DesiredSize.Height * by);
        var picture = new RenderTargetBitmap(width, height, 96 * by, 96 * by, Wpf.PixelFormats.Pbgra32);
        picture.Render(look);
        var pixels = new byte[width * height * 4];
        picture.CopyPixels(pixels, width * 4, 0);
        var surface = setting.SurfaceOf(pixels, width, height);
        made.Add(surface);
        var sprite = compositor.CreateSpriteVisual();
        (sprite.Size, sprite.Brush) = (new(width, height), compositor.CreateSurfaceBrush(surface));
        return sprite;
    }

    protected static Wpf.Brush Paint(string colour, byte alpha = 255)
    {
        var c = (Wpf.Color)Wpf.ColorConverter.ConvertFromString(colour);
        return new Wpf.SolidColorBrush(Wpf.Color.FromArgb(alpha, c.R, c.G, c.B));
    }

    /// <summary>A small label, dark letters on a light colour and white on a dark one.</summary>
    protected static Border Label(string text, string colour)
    {
        var c = (Wpf.Color)Wpf.ColorConverter.ConvertFromString(colour);
        return new()
        {
            Background = Paint(colour), CornerRadius = new(4), Padding = new(6, 1, 6, 2),
            Child = new TextBlock { Text = text, Foreground = Paint((c.R * .299 + c.G * .587 + c.B * .114) / 255 > .6 ? "#0c0c0e" : "#ffffff"), FontSize = 11, FontWeight = FontWeights.SemiBold, FontFamily = new("JetBrains Mono, Cascadia Mono, Consolas") },
        };
    }

    protected CompositionSpriteShape Shape(CompositionGeometry of, string colour, float thick, byte fill = 0)
    {
        var shape = compositor.CreateSpriteShape(of);
        var c = (Wpf.Color)Wpf.ColorConverter.ConvertFromString(colour);
        (shape.StrokeBrush, shape.StrokeThickness) = (compositor.CreateColorBrush(Color.FromArgb(255, c.R, c.G, c.B)), thick * scale);
        if (fill > 0) shape.FillBrush = compositor.CreateColorBrush(Color.FromArgb(fill, c.R, c.G, c.B));
        return shape;
    }

    protected ShapeVisual Shapes(params CompositionShape[] shapes)
    {
        var all = compositor.CreateShapeVisual();
        all.Size = stage;
        foreach (var shape in shapes) all.Shapes.Add(shape);
        above.Children.InsertAtBottom(all); // below the agents
        return all;
    }

    public void Dispose()
    {
        foreach (var surface in made) surface.Dispose();
    }
}
