using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>What can be done about it. Only a microphone can be taken from a single app by another program.</summary>
enum SensorAct { Stop, Allow, Settings, Close }

/// <summary>The sensor island. Sleek: what is used, and by whom, on one line. Expanded: each app, with a way to stop it.</summary>
sealed class SensorView : Grid, IIslandView
{
    IReadOnlyList<SensorUse> uses = [];
    bool open;

    public event Action<SensorUse, SensorAct>? Asked;

    public IEnumerable<FrameworkElement> Parts => Children[0] is Panel row ? row.Children.OfType<FrameworkElement>() : [this];

    public SensorView() => (Cursor, Background) = (System.Windows.Input.Cursors.Hand, Brushes.Transparent);

    public static string GlyphOf(Sensor sensor) => sensor switch { Sensor.Microphone => "\uE720", Sensor.Camera => "\uE722", _ => Glyph.Pin };

    public bool Shows(SensorItem item) => item.Open == open && item.Uses.SequenceEqual(uses);

    public void Show(SensorItem item)
    {
        (uses, open) = (item.Uses, item.Open);
        Children.Clear();
        Children.Add(open ? Expanded() : Sleek());
    }

    Spread Sleek()
    {
        var (who, what) = SensorUse.Say(uses);
        bool bubble = Settings.FocusNow; // only the signs
        var row = new Spread { Orientation = Orientation.Horizontal, Height = 34, Margin = bubble ? new(5, 0, 1, 0) : new(5, 0, 18, 0) };
        foreach (var sensor in uses.Select(u => u.Sensor).Distinct().Order())
            row.Children.Add(Sign(sensor, 24, 13, uses.Any(u => u.Sensor == sensor && !u.Stopped), new(0, 0, 4, 0)));
        if (bubble) return row;
        var name = Text(who, 13.5, FontWeights.SemiBold);
        (name.MaxWidth, name.Margin) = (200, new(6, 0, 6, 2));
        var words = Text(what, 12, FontWeights.Normal, "Muted");
        words.Margin = new(0, 0, 0, 1);
        AutomationProperties.SetLiveSetting(name, AutomationLiveSetting.Assertive);
        AutomationProperties.SetName(name, $"{who} {what}");
        row.Children.Add(name);
        row.Far = row.Children.Add(words);
        return row;
    }

    ScrollViewer Expanded()
    {
        var all = new StackPanel { Width = 320, Margin = new(20, 14, 16, 12) };
        foreach (var app in uses.GroupBy(u => u.App))
        {
            var first = app.First();
            var head = new DockPanel { Height = 32, Margin = new(4, all.Children.Count > 0 ? 10 : 0, 0, 2) };
            if (first.CanClose) head.Children.Add(Docked(CloseButton(first)));
            head.Children.Add(Text(first.Name, 15, FontWeights.SemiBold));
            all.Children.Add(head);
            foreach (var use in app.OrderBy(u => u.Sensor))
            {
                var row = new DockPanel { Height = 40 };
                bool microphone = use.Sensor == Sensor.Microphone;
                var act = microphone ? use.Stopped ? SensorAct.Allow : SensorAct.Stop : SensorAct.Settings;
                var button = Do(act == SensorAct.Settings ? "Block in Windows" : act.ToString(), $"{act}: {use.Sensor}, {use.Name}", () => Asked?.Invoke(use, act));
                // Without its program there is nobody to stop, and one that has finished is stopped already.
                if (!microphone || use.InUse || use.Stopped) row.Children.Add(Docked(button));
                row.Children.Add(Sign(use.Sensor, 28, 14, !use.Stopped, new(0, 0, 11, 0)));
                var state = use.Stopped ? "Stopped, hears only silence" : use.InUse && use.Sensor != Sensor.Location ? "In use now" : use.App.Length == 0 ? "Windows doesn't say who" : "Used just now";
                row.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text(use.Sensor.ToString(), 13.5, FontWeights.Normal), Text(state, 11.5, FontWeights.Normal, "Muted") } });
                all.Children.Add(row);
            }
        }
        return new() { MaxHeight = 300, Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = all };
    }

    /// <summary>The only way that surely ends everything, and not one to press by accident.</summary>
    Button CloseButton(SensorUse use)
    {
        bool sure = false;
        Button button = null!;
        button = Do("Close app", $"Close {use.Name}", () =>
        {
            if (sure) { Asked?.Invoke(use, SensorAct.Close); return; }
            sure = true;
            button.Content = "Close without saving?";
            button.Foreground = (Brush)FindResource("Danger");
            AutomationProperties.SetName(button, $"Really close {use.Name}? What isn't saved is lost");
        });
        return button;
    }

    static UIElement Docked(FrameworkElement element)
    {
        DockPanel.SetDock(element, Dock.Right);
        element.VerticalAlignment = VerticalAlignment.Center;
        return element;
    }

    Button Do(string text, string name, Action click)
    {
        var button = new Button { Style = (Style)FindResource("Small"), FontSize = 12, Content = text };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => click();
        return button;
    }

    Border Sign(Sensor sensor, double size, double glyph, bool lit, Thickness margin)
    {
        var icon = Glyph.Make(GlyphOf(sensor), glyph);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var accent = (SolidColorBrush)FindResource("Accent");
        var sign = new Border { Width = size, Height = size, CornerRadius = new(size / 2), Margin = margin, VerticalAlignment = VerticalAlignment.Center, Child = icon, Background = lit ? new SolidColorBrush(accent.Color) { Opacity = 0.2 } : (Brush)FindResource("IslandTray") };
        TextElement.SetForeground(sign, lit ? accent : (Brush)FindResource("IslandMuted"));
        return sign;
    }

    TextBlock Text(string text, double size, FontWeight weight, string? colour = null)
    {
        var block = new TextBlock { Text = text, FontSize = size, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (colour is not null) block.Foreground = (Brush)FindResource(colour);
        return block;
    }
}
