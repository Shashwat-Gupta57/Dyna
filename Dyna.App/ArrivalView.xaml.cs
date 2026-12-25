using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>A device that has connected or disconnected, or the charger.</summary>
public partial class ArrivalView : Grid, IIslandView
{
    internal Arrival? Arrival { get; private set; }

    public ArrivalView() => InitializeComponent();

    public IEnumerable<FrameworkElement> Parts => [Icon, Device, State, Battery];

    internal void Update(Status s) => Battery.Update(s);

    internal void Show(Arrival arrival)
    {
        Arrival = arrival;
        static Visibility If(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
        Icon.Child = Glyph.Make(arrival.Glyph, 16);
        TextElement.SetForeground(Icon, (Brush)FindResource(arrival.IsAlert ? "Danger" : arrival.Charger ? "Good" : arrival.State == "Connected" ? "Accent" : "Muted"));
        (Device.Text, State.Text) = (arrival.Name, arrival.State ?? "");
        AutomationProperties.SetName(Device, $"{arrival.Name} {arrival.State}");
        Device.Visibility = State.Visibility = If(!arrival.Charger);
        Battery.Visibility = Light.Visibility = If(arrival.Charger);
        Line.Far = arrival.Charger ? 3 : 2; // the battery, or what it did
        Line.InvalidateMeasure();
        // A name needs its line.
        if (!arrival.Charger || !Settings.Current.Upright) return;
        (Line.Orientation, Line.Height, Line.Width, Line.Margin) = (Orientation.Vertical, double.NaN, 32, new(5, 13, 5, 14));
        (Icon.HorizontalAlignment, Battery.HorizontalAlignment, Battery.Margin) = (HorizontalAlignment.Center, HorizontalAlignment.Center, new(0, 9, 0, 0));
        Battery.StandUp(0);
    }
}
