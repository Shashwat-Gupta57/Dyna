using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Dyna.App;

/// <summary>The sleek status island: the time, the day, connected devices, Wi-Fi and battery.</summary>
public partial class StatusView : StackPanel, IIslandView
{
    public StatusView() => InitializeComponent();

    public IEnumerable<FrameworkElement> Parts => [Clock, Day, Tray];

    internal void Update(Status s)
    {
        var now = DateTime.Now;
        // Without AM and PM: one knows, and it is in the expanded one.
        var pattern = CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Replace("tt", "").Trim();
        Clock.Text = now.ToString(pattern);
        Day.Text = now.ToString("ddd d");
        AutomationProperties.SetName(Clock, now.ToString("t"));
        Icons.Update(s);
    }
}
