using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>Wi-Fi and battery.</summary>
public partial class StatusIcons : StackPanel
{
    public StatusIcons() => InitializeComponent();

    /// <summary>Between the two.</summary>
    public double Gap { set => Battery.Margin = new(value, 0, 0, 0); }

    public IEnumerable<FrameworkElement> Parts => [Wifi, Battery];

    internal void Update(Status s)
    {
        WifiBars.Text = s.Wifi switch { null => "", <= 1 => "\uE872", 2 => "\uE873", 3 => "\uE874", _ => "\uE701" };
        WifiOff.Visibility = s.Wifi is null ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(Wifi, s.Wifi is { } bars ? $"Wi-Fi, {bars} of 5 bars" : "Wi-Fi not connected");

        Battery.Visibility = s.Battery is null ? Visibility.Collapsed : Visibility.Visible;
        if (s.Battery is not { } percent) return;
        AutomationProperties.SetName(Battery, $"Battery {percent}%{(s.PluggedIn ? ", plugged in" : s.Saver ? ", energy saver" : "")}");
        Percent.Text = $"{percent}%";
        Percent.Visibility = Settings.Current.BatteryPercent ? Visibility.Visible : Visibility.Collapsed;
        Bolt.Visibility = Settings.Current.ChargingBolt && s.PluggedIn ? Visibility.Visible : Visibility.Collapsed;
        Charge.Width = Math.Max(2, 16 * percent / 100.0);
        Charge.Background = (Brush)FindResource(s.PluggedIn ? "Good" : s.Saver ? "Saver" : percent <= 20 ? "Danger" : "Text");
    }
}
