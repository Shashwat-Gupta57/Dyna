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
    public const string Earbuds = "earbuds", Pin = "pin", Snowflake = "snowflake", Heat = "heat", Fan = "fan", Memory = "memory";

    /// <summary>A battery that is so full, from Windows' font.</summary>
    public static string BatteryAt(int percent) => ((char)(0xE850 + Math.Clamp(percent / 10, 0, 9))).ToString();

    /// <summary>Solid ones for calls, in a field of 24.</summary>
    public const string Answer = "answer", HangUp = "hang up", Camera = "camera", Person = "person";
    static readonly Dictionary<string, Geometry> solid = Solid();

    static Dictionary<string, Geometry> Solid()
    {
        const string receiver = "M 12,8.2 C 7.2,8.2 3.4,9.9 1.6,12.4 C 1.1,13.1 1.2,13.9 1.7,14.5 L 3.6,16.5 C 4.1,17 4.8,17.1 5.4,16.7 L 8,15 C 8.5,14.7 8.8,14.2 8.8,13.6 L 8.8,11.9 C 10.8,11.4 13.2,11.4 15.2,11.9 L 15.2,13.6 C 15.2,14.2 15.5,14.7 16,15 L 18.6,16.7 C 19.2,17.1 19.9,17 20.4,16.5 L 22.3,14.5 C 22.8,13.9 22.9,13.1 22.4,12.4 C 20.6,9.9 16.8,8.2 12,8.2 Z";
        var all = new Dictionary<string, Geometry>
        {
            [HangUp] = Geometry.Parse(receiver).Clone(),
            [Answer] = Geometry.Parse(receiver).Clone(),
            [Camera] = Geometry.Parse("M 4,6.5 H 13 A 2.2,2.2 0 0 1 15.2,8.7 V 15.3 A 2.2,2.2 0 0 1 13,17.5 H 4 A 2.2,2.2 0 0 1 1.8,15.3 V 8.7 A 2.2,2.2 0 0 1 4,6.5 Z M 16.6,10.6 L 21,7.6 C 21.6,7.2 22.2,7.5 22.2,8.2 V 15.8 C 22.2,16.5 21.6,16.8 21,16.4 L 16.6,13.4 Z"),
            [Person] = Geometry.Parse("M 7.6,8 A 4.4,4.4 0 1 1 16.4,8 A 4.4,4.4 0 1 1 7.6,8 Z M 3.4,21 C 3.4,16.6 7,14.2 12,14.2 C 17,14.2 20.6,16.6 20.6,21 Z"),
        };
        all[Answer].Transform = new RotateTransform(225, 12, 12); // the same one, picked up
        return all;
    }
    static readonly Dictionary<string, Geometry> drawn = new()
    {
        [Snowflake] = Geometry.Parse(string.Join(' ', Enumerable.Range(0, 6).Select(i =>
        {
            // One arm with its two twigs, six times around.
            string At(double far, double turn) => FormattableString.Invariant($"{8 + far * Math.Sin(i * Math.PI / 3 + turn):0.00},{8 - far * Math.Cos(i * Math.PI / 3 + turn):0.00}");
            return $"M 8,8 L {At(6.8, 0)} M {At(6.2, 0.35)} L {At(4.2, 0)} L {At(6.2, -0.35)}";
        }))),
        [Heat] = Geometry.Parse("M 6,9.4 L 6,3.4 A 2,2 0 0 1 10,3.4 L 10,9.4 A 3.2,3.2 0 1 1 6,9.4 M 8,12 L 8,6"),
        [Memory] = Geometry.Parse("M 1.6,4.2 H 14.4 V 11 H 1.6 Z M 4.4,6.4 V 8.6 M 8,6.4 V 8.6 M 11.6,6.4 V 8.6 M 3.6,11 V 13 M 6.5,11 V 13 M 9.5,11 V 13 M 12.4,11 V 13"),
        [Fan] = Geometry.Parse("M 6.7,8 A 1.3,1.3 0 1 0 9.3,8 A 1.3,1.3 0 1 0 6.7,8 " + string.Join(' ', Enumerable.Range(0, 3).Select(i =>
        {
            // One blade, three times around.
            string At(double far, double turn) => FormattableString.Invariant($"{8 + far * Math.Sin(i * Math.PI * 2 / 3 + turn):0.00},{8 - far * Math.Cos(i * Math.PI * 2 / 3 + turn):0.00}");
            return $"M {At(1.3, -0.2)} C {At(4, -0.75)} {At(7.4, -0.5)} {At(6.7, 0.15)} C {At(6.2, 0.75)} {At(3.8, 0.75)} {At(1.3, 0.7)}";
        }))),
        [Earbuds] = Geometry.Parse("M 5,13.2 L 5,7.9 A 2.5,2.5 0 1 1 7.1,5.2 M 11,13.2 L 11,7.9 A 2.5,2.5 0 1 0 8.9,5.2"),
        [Pin] = Geometry.Parse("M 8,15 C 5.2,11.6 3.2,9 3.2,6.3 A 4.8,4.8 0 0 1 12.8,6.3 C 12.8,9 10.8,11.6 8,15 Z M 6.2,6.3 A 1.8,1.8 0 1 0 9.8,6.3 A 1.8,1.8 0 1 0 6.2,6.3"),
    };

    public static FrameworkElement Make(string glyph, double size)
    {
        if (solid.TryGetValue(glyph, out var filled))
        {
            var area = new Path { Data = filled };
            area.SetBinding(Shape.FillProperty, new Binding { Path = new(TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self });
            return new Viewbox { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, Child = new Canvas { Width = 24, Height = 24, Children = { area } } };
        }
        if (!drawn.TryGetValue(glyph, out var shape)) return new TextBlock { Style = (Style)Application.Current.FindResource("Icon"), FontSize = size, Text = glyph, VerticalAlignment = VerticalAlignment.Center };
        var lines = new Path { Data = shape, StrokeThickness = 1.35, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
        lines.SetBinding(Shape.StrokeProperty, new Binding { Path = new(TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self });
        return new Viewbox { Width = size * 1.15, Height = size * 1.15, VerticalAlignment = VerticalAlignment.Center, Child = new Canvas { Width = 16, Height = 16, Children = { lines } } };
    }
}
