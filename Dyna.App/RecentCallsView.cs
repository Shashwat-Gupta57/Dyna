using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dyna.App;

/// <summary>The call island the phone in the expanded status island opens: recent calls, newest first, each with its app on the left and a button to call back.</summary>
sealed class RecentCallsView : Grid, IIslandView
{
    static readonly Dictionary<string, BitmapSource?> logos = [];
    IReadOnlyList<PastCall> shown = [];

    public event Action<PastCall>? CallBack;

    public IEnumerable<FrameworkElement> Parts => [this];

    public RecentCallsView() => Background = Brushes.Transparent;

    public bool Shows(RecentCallsItem item) => item.Calls.SequenceEqual(shown);

    public void Show(RecentCallsItem item)
    {
        shown = item.Calls;
        Children.Clear();
        var all = new StackPanel { Width = 340, Margin = new(12, 12, 12, 10) };
        all.Children.Add(new TextBlock { Text = "Recent calls", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new(8, 0, 0, 6) });
        if (shown.Count == 0) all.Children.Add(new TextBlock { Text = "Calls of WhatsApp and Telegram appear here once Dyna has seen them.", FontSize = 12.5, Foreground = (Brush)FindResource("IslandMuted"), TextWrapping = TextWrapping.Wrap, Margin = new(8, 0, 8, 4) });
        foreach (var call in shown) all.Children.Add(Row(call));
        var scroll = new ScrollViewer { MaxHeight = 380, Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = all };
        SmoothScroll.Apply(scroll, 36);
        Children.Add(scroll);
    }

    /// <summary>The app's own icon, as in the Start menu.</summary>
    public static BitmapSource? LogoOf(string app)
    {
        if (logos.TryGetValue(app, out var known)) return known;
        var id = CallApp.All.FirstOrDefault(a => a.Name == app)?.StartId;
        return logos[app] = id is { Length: > 0 } ? Desktop.Trim(Desktop.IconOf(id)) : null;
    }

    public static FrameworkElement Logo(string app, FrameworkElement owner)
    {
        FrameworkElement logo = LogoOf(app) is { } icon
            ? new Image { Source = icon, Width = 22, Height = 22 }
            : new TextBlock { Style = (Style)owner.FindResource("Icon"), Text = "\uE717", FontSize = 15, Width = 22, TextAlignment = TextAlignment.Center, Foreground = (Brush)owner.FindResource("IslandMuted") };
        logo.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(logo, app);
        return logo;
    }

    FrameworkElement Row(PastCall call)
    {
        var at = call.At.ToLocalTime();
        var when = at.Date == DateTime.Today ? at.ToString("t") : $"{at:d MMM}, {at:t}"; // "t" inside a pattern is only the A or P
        var how = call.How switch { CallEnd.Missed => "Missed", CallEnd.Declined => "Declined", CallEnd.Made => "Made", _ => "Answered" };
        var back = new Button { Style = (Style)FindResource("Control"), Width = 34, Height = 34, Content = Glyph.Make("\uE717", 14) };
        AutomationProperties.SetName(back, $"Call {call.Name} back in {call.App}");
        back.Click += (_, _) => CallBack?.Invoke(call);
        DockPanel.SetDock(back, Dock.Right);
        var logo = Logo(call.App, this);
        logo.Margin = new(0, 0, 10, 0);
        DockPanel.SetDock(logo, Dock.Left);
        var words = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = call.Name.Length > 0 ? call.Name : call.App, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = $"{how} · {when}", FontSize = 12, Foreground = call.How == CallEnd.Missed ? (Brush)FindResource("Danger") : (Brush)FindResource("IslandMuted") },
            },
        };
        AutomationProperties.SetName(words, $"{call.Name}, {call.App}, {how} {when}");
        return new DockPanel { Margin = new(8, 4, 2, 4), Children = { back, logo, words } };
    }
}
