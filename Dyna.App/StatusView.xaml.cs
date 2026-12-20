using System.Windows;
using System.Windows.Controls;

namespace Dyna.App;

/// <summary>The sleek status island: the time, connected devices, Wi-Fi and battery.</summary>
public partial class StatusView : StackPanel, IIslandView
{
    public StatusView() => InitializeComponent();

    public IEnumerable<FrameworkElement> Parts => [Clock, .. Icons.Parts];

    internal void Update(Status s)
    {
        Clock.Text = DateTime.Now.ToString("t");
        Icons.Update(s);
    }
}
