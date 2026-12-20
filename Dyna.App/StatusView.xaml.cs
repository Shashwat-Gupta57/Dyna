using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Dyna.App;

/// <summary>The sleek status island: the time, the day, connected devices, Wi-Fi and battery.</summary>
public partial class StatusView : StackPanel, IIslandView
{
    readonly bool upright = Settings.Current.Upright;

    public StatusView()
    {
        InitializeComponent();
        if (!upright) return;
        (Orientation, Height, Margin) = (Orientation.Vertical, double.NaN, new(5, 11, 5, 5));
        foreach (var (text, line, below) in new[] { (Clock, 17.0, 5.0), (Day, 13.0, 9.0) })
        {
            (text.TextAlignment, text.LineHeight, text.LineStackingStrategy) = (TextAlignment.Center, line, LineStackingStrategy.BlockLineHeight);
            (text.HorizontalAlignment, text.Margin) = (HorizontalAlignment.Center, new(0, 0, 0, below));
        }
        Day.FontSize = 10.5;
        (Tray.Width, Tray.Height, Tray.Padding, Tray.CornerRadius) = (32, double.NaN, new(0, 11, 0, 11), new(16));
        Icons.StandUp(9);
    }

    public IEnumerable<FrameworkElement> Parts => [Clock, Day, Tray];

    internal void Update(Status s)
    {
        var now = DateTime.Now;
        // Without AM and PM: one knows, and it is in the expanded one.
        var pattern = CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Replace("tt", "").Trim();
        Clock.Text = upright ? string.Join('\n', now.ToString(pattern).Split([.. ":.- "], StringSplitOptions.RemoveEmptyEntries)) : now.ToString(pattern);
        Day.Text = now.ToString(upright ? "ddd'\n'd" : "ddd d");
        AutomationProperties.SetName(Clock, now.ToString("t"));
        Icons.Update(s);
    }
}
