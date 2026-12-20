using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>Microphone, camera and location in use, connected Bluetooth devices, Wi-Fi and battery.</summary>
public partial class StatusIcons : StackPanel
{
    internal event Action? SensorsWanted, CallWanted;

    public StatusIcons()
    {
        InitializeComponent();
        Sensing.Click += (_, _) => SensorsWanted?.Invoke();
        Calling.Click += (_, _) => CallWanted?.Invoke();
        Calling.Content = Glyph.Make(Glyph.Answer, 15);
        System.Windows.Documents.TextElement.SetForeground((UIElement)Calling.Content, (Brush)FindResource("Accent"));
    }

    const int MostDevices = 4;
    List<(string Name, string Glyph)> shown = [];

    /// <summary>Between the parts.</summary>
    public double Gap { set => (Calling.Margin, Sensing.Margin, Connected.Margin, Battery.Margin) = (new(0, 0, value, 0), new(0, 0, value, 0), new(0, 0, value, 0), new(value, 0, 0, 0)); }

    /// <summary>All of it below each other.</summary>
    internal void StandUp(double gap)
    {
        Orientation = Connected.Orientation = Sensors.Orientation = Battery.Orientation = Orientation.Vertical;
        foreach (FrameworkElement part in Children.OfType<FrameworkElement>().Concat(Battery.Children.OfType<FrameworkElement>())) part.HorizontalAlignment = HorizontalAlignment.Center;
        (Calling.Margin, Sensing.Margin, Connected.Margin, Battery.Margin) = (new(0, 0, 0, gap), new(0, 0, 0, gap), new(0, 0, 0, gap), new(0, BatteryOnly ? 0 : gap, 0, 0));
        (Calling.Height, Sensing.Height, Percent.FontSize) = (double.NaN, double.NaN, 10.5);
        UseLayoutRounding = false; // it would cut off the edge of the battery
        (Percent.Margin, Bolt.Margin) = (new(0, 0, 0, 3), new(0, 0, 0, 3));
    }

    Thickness Beside(Panel others, double gap) => others.Children.Count == 0 ? new(0) : Orientation == Orientation.Vertical ? new(0, gap, 0, 0) : new(gap, 0, 0, 0);

    public bool HasDevices { get; set; } = true;

    /// <summary>Null for the one chosen in the settings.</summary>
    public BatteryLook? Look { get; set; }

    /// <summary>The battery alone, always with its percentage.</summary>
    public bool BatteryOnly { get; set; }

    public IEnumerable<FrameworkElement> Parts => [Calling, Sensing, Connected, Wifi, Battery];

    /// <param name="sensors">Whether each is heard, or only gets silence.</param>
    internal void Show(IReadOnlyList<(Sensor Sensor, bool Lit)> sensors, bool isCalling)
    {
        Calling.Visibility = isCalling ? Visibility.Visible : Visibility.Collapsed;
        Sensors.Children.Clear();
        foreach (var (sensor, lit) in sensors)
        {
            var icon = Glyph.Make(SensorView.GlyphOf(sensor), 14);
            icon.Margin = Beside(Sensors, 7);
            System.Windows.Documents.TextElement.SetForeground(icon, (Brush)FindResource(lit ? "Accent" : "Muted"));
            Sensors.Children.Add(icon);
        }
        Sensing.Visibility = sensors.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(Sensing, $"In use: {string.Join(", ", sensors.Select(s => s.Sensor))}. Show by which app");
    }

    void ShowDevices()
    {
        List<(string Name, string Glyph)> now = HasDevices && !BatteryOnly ? [.. Devices.Shown.Select(d => (d.Name, d.Glyph))] : [];
        Connected.Visibility = now.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (now.SequenceEqual(shown)) return; // asked every second
        shown = now;
        Connected.Children.Clear();
        foreach (var (name, glyph) in now.Take(MostDevices))
        {
            var icon = Glyph.Make(glyph, 14);
            icon.Margin = Beside(Connected, 9);
            AutomationProperties.SetName(icon, $"{name}, connected");
            Connected.Children.Add(icon);
        }
        if (now.Count > MostDevices) Connected.Children.Add(new TextBlock { Text = $"+{now.Count - MostDevices}", FontSize = 11, Margin = Beside(Connected, 5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
    }

    internal void Update(Status s)
    {
        ShowDevices();
        Wifi.Visibility = BatteryOnly ? Visibility.Collapsed : Visibility.Visible;
        WifiBars.Text = s.Wifi switch { null => "", <= 1 => "\uE872", 2 => "\uE873", 3 => "\uE874", _ => "\uE701" };
        WifiOff.Visibility = s.Wifi is null ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(Wifi, s.Wifi is { } bars ? $"Wi-Fi, {bars} of 5 bars" : "Wi-Fi not connected");

        Battery.Visibility = s.Battery is null ? Visibility.Collapsed : Visibility.Visible;
        if (s.Battery is not { } percent) return;
        AutomationProperties.SetName(Battery, $"Battery {percent}%{(s.PluggedIn ? ", plugged in" : s.Saver ? ", energy saver" : "")}");
        var look = Look ?? Settings.Current.BatteryLook;
        static Visibility If(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
        (Full.Visibility, Detailed.Visibility, Number.Visibility) = (If(look == BatteryLook.Full), If(look == BatteryLook.Detailed), If(look == BatteryLook.Number));
        Percent.Text = $"{percent}%";
        Percent.Visibility = If(look != BatteryLook.Number && (BatteryOnly || Settings.Current.BatteryPercent));
        Bolt.Visibility = If(!BatteryOnly && Settings.Current.ChargingBolt && s.PluggedIn);
        Inside.Text = percent.ToString();
        (FullCharge.Width, DetailedCharge.Width, NumberCharge.Width) = (Math.Max(4, 22 * percent / 100.0), Math.Max(2, 16 * percent / 100.0), 28 * percent / 100.0);
        FullCharge.Background = DetailedCharge.Background = NumberCharge.Background = (Brush)FindResource(s.PluggedIn ? "Good" : s.Saver ? "Saver" : percent <= 20 ? "Danger" : "Text");
    }
}
