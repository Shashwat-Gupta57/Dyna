using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Dyna.App;

/// <summary>An icon: a character of Windows' icon font, or one that is drawn here. It takes the colour of the text around it.</summary>
static class Glyph
{
    public const string Earbuds = "earbuds", Pin = "pin", Snowflake = "snowflake";
    static readonly Dictionary<string, Geometry> drawn = new()
    {
        [Snowflake] = Geometry.Parse(string.Join(' ', Enumerable.Range(0, 6).Select(i =>
        {
            // One arm with its two twigs, six times around.
            string At(double far, double turn) => FormattableString.Invariant($"{8 + far * Math.Sin(i * Math.PI / 3 + turn):0.00},{8 - far * Math.Cos(i * Math.PI / 3 + turn):0.00}");
            return $"M 8,8 L {At(6.8, 0)} M {At(6.2, 0.35)} L {At(4.2, 0)} L {At(6.2, -0.35)}";
        }))),
        [Earbuds] = Geometry.Parse("M 5,13.2 L 5,7.9 A 2.5,2.5 0 1 1 7.1,5.2 M 11,13.2 L 11,7.9 A 2.5,2.5 0 1 0 8.9,5.2"),
        [Pin] = Geometry.Parse("M 8,15 C 5.2,11.6 3.2,9 3.2,6.3 A 4.8,4.8 0 0 1 12.8,6.3 C 12.8,9 10.8,11.6 8,15 Z M 6.2,6.3 A 1.8,1.8 0 1 0 9.8,6.3 A 1.8,1.8 0 1 0 6.2,6.3"),
    };

    public static FrameworkElement Make(string glyph, double size)
    {
        if (!drawn.TryGetValue(glyph, out var shape)) return new TextBlock { Style = (Style)Application.Current.FindResource("Icon"), FontSize = size, Text = glyph, VerticalAlignment = VerticalAlignment.Center };
        var lines = new Path { Data = shape, StrokeThickness = 1.35, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
        lines.SetBinding(Shape.StrokeProperty, new Binding { Path = new(TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self });
        return new Viewbox { Width = size * 1.15, Height = size * 1.15, VerticalAlignment = VerticalAlignment.Center, Child = new Canvas { Width = 16, Height = 16, Children = { lines } } };
    }
}
