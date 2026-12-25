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

    /// <summary>For those who only use WhatsApp Web: its app isn't there to take the icon from. (Path from Simple Icons, CC0.)</summary>
    const string WhatsAppMark = "M17.472 14.382c-.297-.149-1.758-.867-2.03-.967-.273-.099-.471-.148-.67.15-.197.297-.767.966-.94 1.164-.173.199-.347.223-.644.075-.297-.15-1.255-.463-2.39-1.475-.883-.788-1.48-1.761-1.653-2.059-.173-.297-.018-.458.13-.606.134-.133.298-.347.446-.52.149-.174.198-.298.298-.497.099-.198.05-.371-.025-.52-.075-.149-.669-1.612-.916-2.207-.242-.579-.487-.5-.669-.51-.173-.008-.371-.01-.57-.01-.198 0-.52.074-.792.372-.272.297-1.04 1.016-1.04 2.479 0 1.462 1.065 2.875 1.213 3.074.149.198 2.096 3.2 5.077 4.487.709.306 1.262.489 1.694.625.712.227 1.36.195 1.871.118.571-.085 1.758-.719 2.006-1.413.248-.694.248-1.289.173-1.413-.074-.124-.272-.198-.57-.347m-5.421 7.403h-.004a9.87 9.87 0 0 1 -5.031-1.378l-.361-.214-3.741.982.998-3.648-.235-.374a9.86 9.86 0 0 1 -1.51-5.26c.001-5.45 4.436-9.884 9.888-9.884 2.64 0 5.122 1.03 6.988 2.898a9.825 9.825 0 0 1 2.893 6.994c-.003 5.45-4.437 9.884-9.885 9.884m8.413-18.297A11.815 11.815 0 0 0 12.05 0C5.495 0 .16 5.335.157 11.892c0 2.096.547 4.142 1.588 5.945L.057 24l6.305-1.654a11.882 11.882 0 0 0 5.683 1.448h.005c6.554 0 11.89-5.335 11.893-11.893a11.821 11.821 0 0 0 -3.48-8.413Z";

    static BitmapSource DrawWhatsApp()
    {
        var drawing = new DrawingVisual();
        using (var draw = drawing.RenderOpen())
        {
            draw.PushTransform(new ScaleTransform(64 / 24.0, 64 / 24.0));
            draw.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x25, 0xD3, 0x66)), null, Geometry.Parse(WhatsAppMark));
        }
        var picture = new RenderTargetBitmap(64, 64, 96, 96, PixelFormats.Pbgra32);
        picture.Render(drawing);
        picture.Freeze();
        return picture;
    }

    /// <summary>The app's own icon, as in the Start menu.</summary>
    public static BitmapSource? LogoOf(string app)
    {
        if (logos.TryGetValue(app, out var known)) return known;
        var id = CallApp.All.FirstOrDefault(a => a.Name == app)?.StartId;
        return logos[app] = (id is { Length: > 0 } ? Desktop.Trim(Desktop.IconOf(id)) : null) ?? (app == "WhatsApp" ? DrawWhatsApp() : null);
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
