using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Dyna.App.Phone;

/// <summary>The share island: places to drop on, and below them a line for every drop.</summary>
sealed class ShareView : Grid, IIslandView
{
    const double MostHeight = 290; // the window of the islands has room for this
    readonly StackPanel rows = new();
    readonly ScrollViewer scroll;

    /// <summary>Files were dropped on one of the places.</summary>
    public event Action<string[], PhoneTarget>? Dropped;
    public event Action<int, PhoneTarget>? Retried;
    public event Action<int>? Cancelled;

    public ShareView()
    {
        (HorizontalAlignment, VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Top);
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        Children.Add(scroll = new ScrollViewer { MaxHeight = MostHeight, Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = rows });
    }

    public IEnumerable<FrameworkElement> Parts => rows.Children.OfType<FrameworkElement>();

    /// <summary>Whether only the progress is another one, which needs no movement of the island.</summary>
    public bool IsSameAs(IReadOnlyList<ShareState> next) => next.Count == rows.Children.Count && rows.Children.OfType<ShareRow>().Zip(next).All(r => r.First.IsSameAs(r.Second));

    public void Show(IReadOnlyList<ShareState> next)
    {
        // Lines that stay are kept: something may be held over them just now.
        foreach (var gone in rows.Children.OfType<ShareRow>().Where(r => !next.Any(n => n.Id == r.Id)).ToList()) rows.Children.Remove(gone);
        for (int i = 0; i < next.Count; i++)
        {
            if (rows.Children.Count <= i || ((ShareRow)rows.Children[i]).Id != next[i].Id)
            {
                var row = new ShareRow();
                row.Dropped += (files, to) => Dropped?.Invoke(files, to);
                row.Retried += to => Retried?.Invoke(row.Id, to);
                row.Cancelled += () => Cancelled?.Invoke(row.Id);
                rows.Children.Insert(i, row);
                scroll.ScrollToTop(); // the new one is there
            }
            ((ShareRow)rows.Children[i]).Show(next[i]);
        }
        // Away from the round corners. The places to drop on have room of their own.
        rows.Margin = next.Count < 2 ? default : new(0, next[0].Stage == ShareStage.Offer ? 0 : 6, 0, 6);
    }
}

/// <summary>One line of the share island: the places to drop on, or how far a drop is, then how it ended.</summary>
sealed class ShareRow : Grid
{
    const string PhoneGlyph = "\uE8EA", DoneGlyph = "\uE73E", ProblemGlyph = "\uE7BA", CloseGlyph = "\uE711";
    const double BarWidth = 64;
    ShareState state = null!;
    Border? bar;
    TextBlock? percent;

    /// <summary>Files were dropped on one of the places.</summary>
    public event Action<string[], PhoneTarget>? Dropped;
    public event Action<PhoneTarget>? Retried;
    public event Action? Cancelled;

    public int Id => state.Id;

    /// <summary>Whether only the progress is another one.</summary>
    public bool IsSameAs(ShareState next) => state is not null && next.Id == state.Id && next.IsWaiting == state.IsWaiting && next.Stage == state.Stage && next.Title == state.Title && next.Targets.SequenceEqual(state.Targets);

    public void Show(ShareState next)
    {
        bool same = IsSameAs(next);
        state = next;
        if (!same)
        {
            Children.Clear();
            (bar, percent) = (null, null);
            Children.Add(next.Stage switch
            {
                ShareStage.Offer => Places(),
                ShareStage.Failed => Problem(),
                _ => Line(),
            });
        }
        if (bar is null) return;
        if (next.Progress is { } part)
        {
            bar.BeginAnimation(MarginProperty, null);
            (bar.Margin, bar.Width) = (new(0), BarWidth * Math.Clamp(part, 0.04, 1));
            percent!.Text = $"{part:P0}";
        }
        else if (bar.Width != BarWidth / 3)
        {
            // It can't be told how far it is, so the bar only shows that it goes on.
            bar.Width = BarWidth / 3;
            if (!Motion.Off) bar.BeginAnimation(MarginProperty, new ThicknessAnimation(new(0), new(BarWidth * 2 / 3, 0, 0, 0), TimeSpan.FromSeconds(0.9)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        }
    }

    // ---- While files are dragged

    StackPanel Places()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(8) };
        for (int i = 0; i < state.Targets.Count; i++)
        {
            var target = state.Targets[i];
            bool first = i == 0;
            bool clipboard = target.Way == PhoneWay.Clipboard, asFile = state.IsText && target.Way is PhoneWay.PhoneLink or PhoneWay.Bluetooth;
            var title = Text(clipboard && first ? "Copy to phone" : first ? "Drop to send" : target.WayName, first ? 14 : 12, FontWeights.SemiBold);
            var note = Text(clipboard ? Phones.PassesClipboard ? "To its clipboard" : "Not set up yet" : asFile ? "As a text file" : first ? $"{target.Name}, {target.WayName}" : target.Name, 11, FontWeights.Normal, "Muted");
            title.MaxWidth = note.MaxWidth = first ? 220 : 96;
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(first ? 12 : 0, 0, 0, 0), Children = { title, note } };
            var inside = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            if (first) inside.Children.Add(Glyph.Make(PhoneGlyph, 24));
            inside.Children.Add(words);
            var place = new Border
            {
                Height = 58, MinWidth = first ? 190 : 92, CornerRadius = new(24), Padding = new(first ? 18 : 13, 0, first ? 18 : 13, 0), Margin = new(first ? 0 : 6, 0, 0, 0),
                Background = (Brush)FindResource(Settings.Current.IslandLook == IslandLook.Liquid ? "IslandTray" : first ? "Card" : "Tray"), BorderThickness = new(1.5), BorderBrush = Brushes.Transparent, Child = inside, AllowDrop = true,
            };
            AutomationProperties.SetName(place, $"Drop to send to {target.Name} by {target.WayName}");
            void Over(object sender, DragEventArgs e)
            {
                bool takes = Dragged.HasFiles(e.Data) || Dragged.TextOf(e.Data) is not null;
                e.Effects = takes ? DragDropEffects.Copy & e.AllowedEffects : DragDropEffects.None;
                if (takes) place.BorderBrush = (Brush)FindResource("Accent");
                e.Handled = true;
            }
            place.DragEnter += Over;
            place.DragOver += Over;
            place.DragLeave += (_, _) => place.BorderBrush = Brushes.Transparent;
            place.Drop += (_, e) =>
            {
                e.Handled = true;
                e.Effects = DragDropEffects.Copy & e.AllowedEffects; // never moved: the file stays where it is
                Dropped?.Invoke(Dragged.Take(e.Data), target);
            };
            row.Children.Add(place);
        }
        return row;
    }

    // ---- After it was dropped

    Spread Line()
    {
        bool sending = state.Stage == ShareStage.Sending;
        var row = new Spread { Far = 2, Fills = true, Orientation = Orientation.Horizontal, Height = 34, Margin = new(16, 0, sending ? 6 : 18, 0) };
        row.Children.Add(Coloured(Glyph.Make(sending ? PhoneGlyph : DoneGlyph, 15), sending ? "Accent" : "Good"));
        var name = Text(state.Title, 14, FontWeights.SemiBold);
        (name.MaxWidth, name.Margin) = (200, new(10, 0, 0, 2));
        row.Children.Add(name);
        if (!sending)
        {
            var sent = Text(state.Done, 12, FontWeights.Normal, "Muted");
            sent.Margin = new(10, 0, 0, 1);
            row.Children.Add(sent);
            return row;
        }
        if (state.IsWaiting)
        {
            var waits = Text("Waiting", 12, FontWeights.Normal, "Muted");
            waits.Margin = new(14, 0, 6, 1);
            row.Children.Add(waits);
            row.Children.Add(Close("Don't send"));
            return row;
        }
        bar = new Border { Height = 4, CornerRadius = new(2), Background = (Brush)FindResource("Accent"), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        row.Children.Add(new Grid { Width = BarWidth, Margin = new(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { new Border { Height = 4, CornerRadius = new(2), Background = (Brush)FindResource("Line") }, bar } });
        percent = Text("", 11, FontWeights.Normal, "Muted");
        (percent.Width, percent.Margin) = (30, new(8, 0, 0, 1));
        row.Children.Add(percent);
        row.Children.Add(Close("Stop sending"));
        return row;
    }

    StackPanel Problem()
    {
        var words = Text(state.Title, 13, FontWeights.SemiBold);
        (words.TextWrapping, words.MaxWidth, words.Margin) = (TextWrapping.Wrap, 270, new(10, 0, 6, 0));
        var all = new StackPanel { Margin = new(20, 10, 12, 14), Children = { new StackPanel { Orientation = Orientation.Horizontal, Children = { Coloured(Glyph.Make(ProblemGlyph, 16), "Saver"), words, Close("Close") } } } };
        if (state.Targets.Count == 0) return all;
        var ways = new WrapPanel { MaxWidth = 330, Margin = new(26, 6, 0, 0) };
        foreach (var target in state.Targets)
        {
            var button = new Button { Style = (Style)FindResource("Small"), FontSize = 12, Margin = new(0, 0, 6, 4), Content = $"Try {target.WayName}" };
            AutomationProperties.SetName(button, $"Try {target.WayName}, to {target.Name}");
            button.Click += (_, _) => Retried?.Invoke(target);
            ways.Children.Add(button);
        }
        all.Children.Add(ways);
        return all;
    }

    Button Close(string name)
    {
        var button = new Button { Style = (Style)FindResource("Control"), Width = 26, Height = 26, Margin = new(2, 0, 0, 0), Content = Coloured(Glyph.Make(CloseGlyph, 10), "Muted") };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => Cancelled?.Invoke();
        return button;
    }

    FrameworkElement Coloured(FrameworkElement icon, string colour)
    {
        TextElement.SetForeground(icon, (Brush)FindResource(colour));
        return icon;
    }

    TextBlock Text(string text, double size, FontWeight weight, string? colour = null)
    {
        var block = new TextBlock { Text = text, FontSize = size, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (colour is not null) block.Foreground = (Brush)FindResource(colour);
        return block;
    }
}
