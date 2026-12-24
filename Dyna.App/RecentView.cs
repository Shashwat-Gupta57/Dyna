using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>The notification island the bell opens: Windows' list of notifications, newest first. A click opens one as Windows would.</summary>
sealed class RecentView : Grid, IIslandView
{
    IReadOnlyList<Notice> shown = [];

    public event Action<Notice>? Opened;

    public IEnumerable<FrameworkElement> Parts => [this];

    public RecentView() => Background = Brushes.Transparent;

    public bool Shows(RecentItem item) => item.Notices.SequenceEqual(shown);

    public void Show(RecentItem item)
    {
        shown = item.Notices;
        Children.Clear();
        var all = new StackPanel { Width = 340, Margin = new(12, 12, 12, 10) };
        all.Children.Add(new TextBlock { Text = shown.Count == 0 ? "No notifications" : "Notifications", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new(8, 0, 0, 6) });
        foreach (var notice in shown) all.Children.Add(Row(notice));
        var scroll = new ScrollViewer { MaxHeight = 380, Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = all };
        SmoothScroll.Apply(scroll, 36); // about two thirds of a row
        Children.Add(scroll);
    }

    Button Row(Notice notice)
    {
        var at = notice.At.ToLocalTime();
        var time = new TextBlock { Text = at.ToString(at.Date == DateTime.Today ? "t" : "d MMM"), FontSize = 11, Foreground = (Brush)FindResource("IslandMuted"), Margin = new(8, 2, 0, 0) };
        DockPanel.SetDock(time, Dock.Right);
        FrameworkElement logo = notice.Icon is { } icon
            ? new Image { Source = icon, Width = 22, Height = 22 }
            : new TextBlock { Style = (Style)FindResource("Icon"), Text = "\uEA8F", FontSize = 15, Width = 22, TextAlignment = TextAlignment.Center, Foreground = (Brush)FindResource("IslandMuted") };
        (logo.VerticalAlignment, logo.Margin) = (VerticalAlignment.Top, new(0, 2, 10, 0));
        DockPanel.SetDock(logo, Dock.Left);
        var words = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = notice.Title, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = notice.Body.ReplaceLineEndings(" ").Trim(), FontSize = 12.5, Foreground = new SolidColorBrush(Color.FromRgb(0xD0, 0xD0, 0xD4)), TextTrimming = TextTrimming.CharacterEllipsis },
            },
        };
        var button = new Button { Style = (Style)FindResource("Clickable"), Padding = new(8, 6, 8, 6), Content = new DockPanel { Children = { time, logo, words } } };
        AutomationProperties.SetName(button, $"{notice.App}: {notice.Title}. {notice.Body}");
        button.Click += (_, _) => Opened?.Invoke(notice);
        return button;
    }
}
