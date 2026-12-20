using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>Connected Bluetooth devices, Wi-Fi and battery.</summary>
public partial class StatusIcons : StackPanel
{
    public StatusIcons() => InitializeComponent();

    const int MostDevices = 4;
    List<(string Name, string Glyph)> shown = [];

    /// <summary>Between the parts.</summary>
    public double Gap { set => (Connected.Margin, Battery.Margin) = (new(0, 0, value, 0), new(value, 0, 0, 0)); }

    public bool HasDevices { get; set; } = true;

    /// <summary>The battery alone, always with its percentage.</summary>
    public bool BatteryOnly { get; set; }

    public IEnumerable<FrameworkElement> Parts => [Connected, Wifi, Battery];

    void ShowDevices()
    {
        List<(string Name, string Glyph)> now = HasDevices && !BatteryOnly ? [.. Devices.Shown.Select(d => (d.Name, d.Glyph))] : [];
        Connected.Visibility = now.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (now.SequenceEqual(shown)) return; // asked every second
        shown = now;
        Connected.Children.Clear();
        foreach (var (name, glyph) in now.Take(MostDevices))
        {
            var icon = new TextBlock { Style = (Style)FindResource("Icon"), FontSize = 14, Text = glyph, VerticalAlignment = VerticalAlignment.Center, Margin = new(Connected.Children.Count > 0 ? 9 : 0, 0, 0, 0) };
            AutomationProperties.SetName(icon, $"{name}, connected");
            Connected.Children.Add(icon);
        }
        if (now.Count > MostDevices) Connected.Children.Add(new TextBlock { Text = $"+{now.Count - MostDevices}", FontSize = 11, Margin = new(6, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center });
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
        Percent.Text = $"{percent}%";
        Percent.Visibility = BatteryOnly || Settings.Current.BatteryPercent ? Visibility.Visible : Visibility.Collapsed;
        Bolt.Visibility = !BatteryOnly && Settings.Current.ChargingBolt && s.PluggedIn ? Visibility.Visible : Visibility.Collapsed;
        Charge.Width = Math.Max(4, 22 * percent / 100.0);
        Charge.Background = (Brush)FindResource(s.PluggedIn ? "Good" : s.Saver ? "Saver" : percent <= 20 ? "Danger" : "Text");
    }
}
