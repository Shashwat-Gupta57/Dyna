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
    /// <param name="name">For screen readers.</param>
    protected StackPanel Percent(string? label, string name, int current, int least, int most, Action<int> set)
    {
        var box = new TextBox { Text = $"{current}%", Width = 58, TextAlignment = TextAlignment.Center, Margin = new(4, 0, 4, 0), Style = (Style)FindResource("Field") };
        AutomationProperties.SetName(box, $"{name} in percent, {least} to {most}");
        void Take(int value)
        {
            value = Math.Clamp(value, least, most);
            box.Text = $"{value}%";
            if (value == current) return;
            set(current = value);
            Changed();
        }
        void Read() => Take(int.TryParse(box.Text.Trim().TrimEnd('%'), out var typed) ? typed : current);
        // Not while typing: on the way to 500 there is 50.
        box.LostKeyboardFocus += (_, _) => Read();
        box.GotKeyboardFocus += (_, _) => box.Dispatcher.BeginInvoke(box.SelectAll);
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Read();
            else if (e.Key is Key.Up or Key.Down) Take(current + (e.Key == Key.Up ? 10 : -10));
            else return;
            e.Handled = true;
        };
        var all = new StackPanel { Orientation = Orientation.Horizontal };
        if (label is not null) all.Children.Add(new TextBlock { Text = label, FontSize = 12, Foreground = Brush("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 8, 0) });
        all.Children.Add(Step("\u2212", "smaller", -10));
        all.Children.Add(box);
        all.Children.Add(Step("+", "larger", 10));
        return all;

        Button Step(string sign, string how, int by)
        {
            var button = new Button { Content = sign, Style = (Style)FindResource("Small"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(button, $"{name}: {how}");
            button.Click += (_, _) => { Read(); Take(current + by); };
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
