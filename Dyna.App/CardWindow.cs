using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>A window of titled cards with rows, as in Snipper's settings.</summary>
public abstract partial class CardWindow : Window
{
    /// <summary>The one rows are being added to.</summary>
    protected StackPanel card = null!;

    protected abstract StackPanel Cards { get; }

    /// <summary>After a switch or choice was changed.</summary>
    protected virtual void Changed() { }

    protected void Section(string title)
    {
        Cards.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Foreground = Brush("Muted"), Margin = new(14, 12, 0, 5) });
        card = new StackPanel();
        Cards.Children.Add(new Border { Background = Brush("Card"), CornerRadius = new(12), Child = card });
    }

    /// <param name="below">Under the words, for so many that beside them they would leave the words no room.</param>
    protected void Choice<T>(string label, (string Text, T Value)[] options, T current, Action<T> set, string? note = null, string? of = null, bool below = false)
    {
        var name = of is null ? label : $"{of}, {label}";
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (text, value) in options)
        {
            var button = new RadioButton { Content = text, GroupName = name, IsChecked = Equals(value, current), Style = (Style)FindResource("Segment") };
            AutomationProperties.SetName(button, $"{name}: {text}");
            button.Checked += (_, _) => { set(value); Changed(); };
            panel.Children.Add(button);
        }
        Row(label, note, new Segmented { Child = panel });
        if (!below) return;
        var right = (StackPanel)((DockPanel)card.Children[^1]).Children[0];
        DockPanel.SetDock(right, Dock.Bottom);
        right.Margin = new(0, 2, 0, 12);
    }

    /// <summary>A choice that is made by looking: each value as it will be.</summary>
    protected void Pictures<T>(string label, T current, Action<T> set, Func<T, FrameworkElement> draw, double height, int columns = 0) where T : struct, Enum
    {
        var row = new System.Windows.Controls.Primitives.UniformGrid { Rows = columns == 0 ? 1 : 0, Columns = columns, Margin = new(10, 8, 10, 10) };
        foreach (var value in Enum.GetValues<T>())
        {
            var picture = draw(value);
            (picture.HorizontalAlignment, picture.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
            var content = new StackPanel
            {
                Children =
                {
                    new Grid { Height = height, IsHitTestVisible = false, Children = { picture } },
                    new TextBlock { Text = value.ToString(), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 4, 0, 0) },
                },
            };
            KeyboardNavigation.SetTabNavigation(content, KeyboardNavigationMode.None);
            var button = new RadioButton { Content = content, GroupName = label, IsChecked = Equals(value, current), Style = (Style)FindResource("Picture"), Margin = new(4, 0, 4, columns == 0 ? 0 : 8) };
            AutomationProperties.SetName(button, $"{label}: {value}");
            button.Checked += (_, e) =>
            {
                if (e.OriginalSource != button) return; // a picture may have such buttons itself
                set(value);
                Changed();
            };
            row.Children.Add(button);
        }
        card.Children.Add(new TextBlock { Text = label, Margin = new(14, 10, 14, 0) });
        card.Children.Add(row);
    }

    /// <summary>What the bars of the audio island follow, shown with a made-up song.</summary>
    protected void BarsChoice(BarsLook current, Action<BarsLook> set)
    {
        Row("The moving bars", "The small bars that dance in the audio island while something plays. Watch the drum: with Beat, the bars on the left jump with every hit. With Volume, they only move more when it gets louder.");
        Pictures("What they follow", current, set, look => new BarsDemo(look), 112);
        card.Children.Add(new TextBlock { Text = "For Beat, Dyna hears what this PC plays, never the microphone. Nothing is saved or sent. Suggested by Ishaan D. Upadhyay.", FontSize = 11.5, Foreground = Brush("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new(14, 0, 14, 12) });
    }

    /// <summary>How often the status island shows itself: never, a preset, or any number of minutes.</summary>
    protected void Glances(int current, Action<int> set)
    {
        const string label = "Every so often";
        bool custom = current is not (0 or 15 or 30 or 60);
        var box = new TextBox { Text = custom ? current.ToString() : "45", Width = 52, Margin = new(8, 0, 0, 0), Visibility = custom ? Visibility.Visible : Visibility.Collapsed, Style = (Style)FindResource("Field") };
        AutomationProperties.SetName(box, "Show the status island every how many minutes");
        void Take() { if (int.TryParse(box.Text, out var m) && m is >= 1 and <= 1440) { set(m); Changed(); } }
        box.TextChanged += (_, _) => { if (box.IsVisible) Take(); };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (text, value) in new[] { ("Off", 0), ("15 min", 15), ("30 min", 30), ("1 h", 60), ("Custom", -1) })
        {
            var button = new RadioButton { Content = text, GroupName = label, IsChecked = custom ? value == -1 : value == current, Style = (Style)FindResource("Segment") };
            AutomationProperties.SetName(button, $"Show the status island by itself: {text}");
            button.Checked += (_, _) =>
            {
                box.Visibility = value == -1 ? Visibility.Visible : Visibility.Collapsed;
                if (value == -1) Take();
                else { set(value); Changed(); }
            };
            panel.Children.Add(button);
        }
        Row(label, "Shows the status island for a few seconds, when no other island is out. Custom is in minutes.", new Segmented { Child = panel }, box);
    }

    /// <summary>Any number of percent: typed, or in steps of ten.</summary>
    protected StackPanel Percent(string? label, string name, int current, int least, int most, Action<int> set) => Number(label, name, current, least, most, 10, "%", set);

    protected const int UsualFanAlert = 6000, LeastFanAlert = 1000, MostFanAlert = 12000;

    protected static string FansNote() =>
        (ExtensionList.Heat is { } heat && ExtensionList.Ask(heat.FanSpeeds) is { Count: > 0 } speeds ? $"Right now they turn at {string.Join(" and ", speeds.Select(s => $"{s:N0}"))} RPM. " : "")
        + "Your laptop's own app, such as Armoury Crate, shows how fast they can get.";

    /// <summary>Whether the fans are worth telling, and from which speed. 0 is off.</summary>
    protected void Fans(int current, Action<int> set)
    {
        int rpm = current > 0 ? current : UsualFanAlert;
        var number = Number(null, "Tell me from this fan speed", rpm, LeastFanAlert, MostFanAlert, 100, " RPM", v => set(rpm = v));
        number.Visibility = current > 0 ? Visibility.Visible : Visibility.Collapsed;
        number.Margin = new(0, 0, 12, 0);
        Row("Tell me when the fans are fast", FansNote(), number, Switch("Tell me when the fans are fast", current > 0, on =>
        {
            number.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            set(on ? rpm : 0);
        }));
    }

    /// <summary>A line to type in.</summary>
    /// <param name="read">What it is taken as; null for what can't be, and then the last one comes back.</param>
    protected TextBox Line(string name, string current, Func<string, string?> read, Action<string> set)
    {
        var box = new TextBox { Text = current, Width = 260, Style = (Style)FindResource("Field") };
        AutomationProperties.SetName(box, name);
        void Take()
        {
            var value = read(box.Text) ?? current;
            box.Text = value;
            if (value == current) return;
            set(current = value);
            Changed();
        }
        box.LostKeyboardFocus += (_, _) => Take();
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            Take();
            e.Handled = true;
        };
        return box;
    }

    /// <summary>Typed, or in steps.</summary>
    /// <param name="name">For screen readers.</param>
    protected StackPanel Number(string? label, string name, int current, int least, int most, int by, string unit, Action<int> set)
    {
        var box = new TextBox { Text = $"{current}{unit}", Width = unit.Length > 1 ? 86 : 58, TextAlignment = TextAlignment.Center, Margin = new(4, 0, 4, 0), Style = (Style)FindResource("Field") };
        AutomationProperties.SetName(box, $"{name}, {least} to {most}{unit}");
        void Take(int value)
        {
            value = Math.Clamp(value, least, most);
            box.Text = $"{value}{unit}";
            if (value == current) return;
            set(current = value);
            Changed();
        }
        void Read() => Take(int.TryParse(string.Concat(box.Text.Where(char.IsAsciiDigit)), out var typed) ? typed : current);
        // Not while typing: on the way to 500 there is 50.
        box.LostKeyboardFocus += (_, _) => Read();
        box.GotKeyboardFocus += (_, _) => box.Dispatcher.BeginInvoke(box.SelectAll);
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Read();
            else if (e.Key is Key.Up or Key.Down) Take(current + (e.Key == Key.Up ? by : -by));
            else return;
            e.Handled = true;
        };
        var all = new StackPanel { Orientation = Orientation.Horizontal };
        if (label is not null) all.Children.Add(new TextBlock { Text = label, FontSize = 12, Foreground = Brush("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 8, 0) });
        all.Children.Add(Step("\u2212", "smaller", -by));
        all.Children.Add(box);
        all.Children.Add(Step("+", "larger", by));
        return all;

        Button Step(string sign, string how, int change)
        {
            var button = new Button { Content = sign, Style = (Style)FindResource("Small"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(button, $"{name}: {how}");
            button.Click += (_, _) => { Read(); Take(current + change); };
            return button;
        }
    }

    protected CheckBox Switch(string label, bool current, Action<bool> set)
    {
        var box = new CheckBox { IsChecked = current, Style = (Style)FindResource("Switch") };
        AutomationProperties.SetName(box, label);
        // Not Click: screen readers switch it without clicking.
        void Set(object sender, RoutedEventArgs e) { set(box.IsChecked == true); Changed(); }
        box.Checked += Set;
        box.Unchecked += Set;
        return box;
    }

    protected Brush Brush(string key) => (Brush)FindResource(key);

    protected void Row(string label, string? note, params FrameworkElement[] controls)
    {
        if (card.Children.Count > 0) card.Children.Add(new Border { Height = 1, Background = Brush("Separator"), Margin = new(14, 0, 0, 0) });
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var c in controls)
        {
            c.VerticalAlignment = VerticalAlignment.Center;
            right.Children.Add(c);
        }
        DockPanel.SetDock(right, Dock.Right);
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 6, 16, 6), Children = { new TextBlock { Text = label } } };
        if (note is not null) left.Children.Add(new TextBlock { Text = note, FontSize = 11.5, Foreground = Brush("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new(0, 2, 0, 0) });
        card.Children.Add(new DockPanel { MinHeight = 42, Margin = new(14, 0, 12, 0), Children = { right, left } });
    }
}
