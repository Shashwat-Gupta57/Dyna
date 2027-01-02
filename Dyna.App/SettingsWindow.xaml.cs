using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>
/// The settings, in pages like those of a phone. Every change is saved and applied as it is made. Closes when another app is clicked.
/// </summary>
public partial class SettingsWindow : CardWindow
{
    static string lastPage = "General"; // opened again where it was left

    readonly Dictionary<string, StackPanel> pages = [];
    StackPanel page = null!;
    Settings s = Settings.Current;
    Action? order; // draws the parts of the status island anew

    protected override StackPanel Cards => page;
    protected override void Changed() => Settings.Current.Save();

    internal event Action? QuitClicked;
    internal event Action<InstalledBrowser>? BrowserClicked;
    internal event Action? PlaceChosen;
    /// <summary>For this day, and a second of it.</summary>
    internal event Action<DateOnly, int?>? TimeMachineWanted;

    /// <param name="open">The name of a page, or null for the last one.</param>
    public SettingsWindow(string? open = null)
    {
        InitializeComponent();
        Frameless.Apply(this, BackButton, ToOverview);
        Motion.Appear(this);
        SmoothScroll.Apply(Page);
        ClickedAway.Watch(this, Close);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };

        foreach (var (name, icon, build) in new (string, string, Action)[]
        {
            ("General", "\uE713", General),
            ("Customisation", "\uE790", Customisation),
            ("Screen time", "\uE916", ScreenTimePage),
            ("Audio", "\uE8D6", AudioPage),
            ("Notifications", "\uEA8F", Notifications),
            ("Phone", "\uE8EA", PhoneCard),
            ("Bluetooth", "\uE702", Bluetooth),
            ("WhatsApp", "\uE8BD", WhatsAppPage),
            ("Extensions", "\uEA86", Extensions),
            ("Performance", "\uE9D9", PerformancePage),
            ("Updates", "\uE777", Updates),
        })
        {
            var sign = new TextBlock { Style = (Style)FindResource("Icon"), FontSize = 16, Text = icon, VerticalAlignment = VerticalAlignment.Center };
            var tab = new RadioButton { Style = (Style)FindResource("Tab"), GroupName = "Pages", Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { sign, new TextBlock { Text = name, FontSize = 13.5, Margin = new(13, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center } } } };
            AutomationProperties.SetName(tab, name);
            double top = Tabs.Children.Count * tab.Height;
            tab.Checked += (_, _) =>
            {
                sign.Foreground = Brush("Accent");
                Motion.Slide(Here, Canvas.TopProperty, top, animate: IsLoaded);
                Open(name, build);
            };
            if (name == Overview) tab.Click += (_, _) => { if (lastPage != name) Open(name, build); }; // from one of its pages
            tab.Unchecked += (_, _) => sign.ClearValue(TextBlock.ForegroundProperty);
            Tabs.Children.Add(tab);
            var wanted = open ?? lastPage;
            bool isPart = name == Overview && Parts.Any(p => p.Name == wanted);
            if (name != wanted && !isPart) continue;
            tab.IsChecked = true;
            if (isPart) OpenPart(wanted);
        }
    }

    void Open(string name, Action build)
    {
        lastPage = PageTitle.Text = name;
        if (!pages.TryGetValue(name, out var known))
        {
            pages[name] = page = known = new StackPanel { Margin = new(20, 0, 20, 20) };
            build();
        }
        ToOverview.Visibility = Parts.Any(p => p.Name == name) ? Visibility.Visible : Visibility.Collapsed;
        Page.Content = page = known;
        Page.ScrollToTop();
        Motion.FadeIn(known);
    }

    // ---- Pages

    void General()
    {
        Section("Dyna");
        Row("Start with Windows", null, Switch("Start with Windows", Autostart.Enabled, v => Autostart.Enabled = v));
        var quit = new Button { Content = "Quit Dyna", Style = (Style)FindResource("Tinted") };
        AutomationProperties.SetName(quit, "Quit Dyna");
        quit.Click += (_, _) => QuitClicked?.Invoke();
        Row("Dyna runs in the background", "Open it again from the Start menu.", quit);
        Section("This PC");
        Row(PcCheck.Model, $"Dyna {Installer.Current}");
    }

    /// <summary>The power button: the question for permission, and after that a switch.</summary>
    void ShowButton(StackPanel place)
    {
        var outer = card;
        card = place;
        card.Children.Clear();
        card.Children.Add(new Border { Height = 1, Background = Brush("Separator"), Margin = new(14, 0, 0, 0) });
        const string name = "Also for the power and sleep buttons";
        if (PowerButton.IsInstalled) Row(name, "Windows has them back whenever Dyna isn't running, and on the lock screen.", Switch("Animation also for the power and sleep buttons", s.SleepByButton, v => s.SleepByButton = v));
        else
        {
            var answer = new TextBlock { Foreground = Brush("Muted"), MaxWidth = 160, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right };
            AutomationProperties.SetLiveSetting(answer, AutomationLiveSetting.Polite);
            var allow = new Button { Content = "Allow", Style = (Style)FindResource("Tinted"), Margin = new(10, 0, 0, 0) };
            AutomationProperties.SetName(allow, "Allow the animation for the power and sleep buttons");
            allow.Click += async (_, _) =>
            {
                allow.IsEnabled = false;
                if (await PowerSetup.InstallButton() is { } problem) (answer.Text, allow.IsEnabled) = (problem, true);
                else
                {
                    s.SleepByButton = true;
                    Changed();
                    ShowButton(place);
                }
            };
            Row(name, "Needs your permission once, for a small helper. Windows has them back whenever Dyna isn't running, and on the lock screen.", answer, allow);
        }
        card = outer;
    }

    /// <summary>Which animations Random chooses from.</summary>
    /// <param name="mixed">Those that are in now.</param>
    StackPanel RandomMix<T>(IEnumerable<T> every, Func<List<T>> mixed, List<T> leftOut, Action? changed = null) where T : struct, Enum
    {
        var all = new WrapPanel { Margin = new(10, 4, 10, 8) };
        foreach (var look in every)
        {
            var name = look is Opening.PullOut ? "Pull out" : look.ToString();
            var button = new Button { Style = (Style)FindResource("Small"), FontSize = 12, Margin = new(4, 0, 4, 8) };
            void Show()
            {
                bool isIn = mixed().Contains(look);
                var sign = new TextBlock { Style = (Style)FindResource("Icon"), FontSize = 10, Text = isIn ? "\uE73E" : "\uE711", VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 6, 0), Foreground = Brush(isIn ? "Accent" : "Muted") };
                button.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { sign, new TextBlock { Text = name, Foreground = Brush(isIn ? "Text" : "Muted") } } };
                AutomationProperties.SetName(button, isIn ? $"{name}, chosen. Leave it out" : $"{name}, left out. Choose it");
            }
            Show();
            button.Click += (_, _) =>
            {
                var chosen = mixed();
                if (!chosen.Contains(look)) leftOut.Remove(look);
                else if (chosen.Count > 1) leftOut.Add(look);
                else return; // one has to be left
                Show();
                changed?.Invoke();
                Changed();
            };
            all.Children.Add(button);
        }
        return new() { Children = { new TextBlock { Text = "Random chooses from", Margin = new(14, 0, 14, 6) }, all } };
    }

    const string Overview = "Customisation";

    /// <summary>The pages under Customisation, which would be too long as one.</summary>
    (string Name, string Icon, string What, Action Build)[] Parts =>
    [
        ("Place and layout", "\uE7F4", "Where the islands are, one or several, upright or not", PlacePart),
        ("Theme", "\uE771", "Accent colour, and what the islands are made of", ThemePart),
        ("Font", "\uE8D2", "Of the text in the islands: a few to choose from, all of this PC, or your own file", FontPart),
        ("Size and length", "\uE740", "For each kind of island", SizePart),
        ("Status island", "\uE823", "When it shows, its battery, and its controls when expanded", StatusPart),
        ("Opening apps", "\uE8A7", "An animation for every app you open", OpeningPart),
        ("Sleep", "\uE708", "The animations before sleep and when waking up", SleepPart),
    ];

    void Customisation()
    {
        card = new StackPanel();
        Cards.Children.Add(new Border { Background = Brush("Card"), CornerRadius = new(12), Child = card, Margin = new(0, 12, 0, 0) });
        foreach (var (name, icon, what, _) in Parts)
        {
            if (card.Children.Count > 0) card.Children.Add(new Border { Height = 1, Background = Brush("Separator"), Margin = new(52, 0, 0, 0) });
            TextBlock Sign(string sign, double size, string colour) => new() { Style = (Style)FindResource("Icon"), Text = sign, FontSize = size, Foreground = Brush(colour), VerticalAlignment = VerticalAlignment.Center };
            var (left, right) = (Sign(icon, 18, "Accent"), Sign("\uE76C", 11, "Muted"));
            left.Width = 38;
            DockPanel.SetDock(left, Dock.Left);
            DockPanel.SetDock(right, Dock.Right);
            var words = new StackPanel { Children = { new TextBlock { Text = name }, new TextBlock { Text = what, FontSize = 11.5, Foreground = Brush("Muted"), Margin = new(0, 2, 0, 0) } } };
            var link = new Button { Style = (Style)FindResource("Link"), Content = new DockPanel { Children = { left, right, words } } };
            AutomationProperties.SetName(link, $"{name}: {what}");
            link.Click += (_, _) =>
            {
                OpenPart(name);
                ToOverview.Focus();
            };
            card.Children.Add(link);
        }
    }

    void OpenPart(string name) => Open(name, Parts.First(p => p.Name == name).Build);

    void OnOverview(object sender, RoutedEventArgs e) => Open(Overview, Customisation);

    void OpeningPart()
    {
        List<UIElement> places = [], dust = [];
        StackPanel? mix = null;
        mix = RandomMix(Openings.All, () => Openings.ForRandom, s.OpeningLeftOut, () => ShowPlaces());
        Section("When an app opens");
        Choice("Animation", [("Off", Opening.Off), ("Deblur", Opening.Deblur), ("Pull out", Opening.PullOut), ("Build", Opening.Build), ("Dust", Opening.Dust), ("Blueprint", Opening.Blueprint), ("Random", Opening.Random)], s.Opening, v => { s.Opening = v; ShowPlaces(); },
            "Deblur: out of a blur. Pull out: out of the edge of the screen like a cloth, from the place you choose. Build: cursors put it together, as Stanex does with your desktop. Dust: it comes together out of dust. Blueprint: it is drawn on a grid first. Random: another one each time. Open any app to see it; a click skips the long ones. Games, films and presentations are left alone. The picture of your screen that it needs is never saved.", below: true);
        card.Children.Add(mix);
        Row("Speed", "Above 100% it is faster, below it is slower.", Percent(null, "Speed of the opening animation", Math.Clamp(s.OpeningSpeed, Settings.SlowestOpening, Settings.FastestOpening), Settings.SlowestOpening, Settings.FastestOpening, v => s.OpeningSpeed = v));
        Row("Also when an app closes", "The same animation, backwards.", Switch("Animation also when an app closes", s.Closing, v => s.Closing = v));
        Row("Also when an app is minimised", "Backwards when it goes to the taskbar, and forwards when it comes back. Build and Blueprint are twice as fast then.", Switch("Animation also when an app is minimised", s.Minimising, v => s.Minimising = v));
        if (Motion.Off) Row("Windows' animations are off", "So Dyna plays none either. They are in Windows' settings under Accessibility, Visual effects.");
        int before = Cards.Children.Count;
        Section("Where apps are pulled out of");
        PullPlaces();
        places = Cards.Children.Cast<UIElement>().Skip(before).ToList();
        Section("Where the dust begins");
        Choice("Direction", [("Left", DustEdge.Left), ("Right", DustEdge.Right), ("Top", DustEdge.Top), ("Bottom", DustEdge.Bottom), ("Random", DustEdge.Random)], s.DustFrom, v => s.DustFrom = v, "The side of the app that comes together first.", below: true);
        dust = Cards.Children.Cast<UIElement>().Skip(before + places.Count).ToList();
        ShowPlaces();
        void ShowPlaces()
        {
            Visibility If(Opening how) => s.Opening == how || s.Opening == Opening.Random && Openings.ForRandom.Contains(how) ? Visibility.Visible : Visibility.Collapsed;
            places.ForEach(p => p.Visibility = If(Opening.PullOut));
            dust.ForEach(p => p.Visibility = If(Opening.Dust));
            mix!.Visibility = s.Opening == Opening.Random ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    void PlacePart()
    {
        Section("Place on the screen");
        Places();
        Choice("Islands at once", [("Several", false), ("One", true)], s.OneIsland, v => s.OneIsland = v,
            "One: the time, music, notifications, calls and everything else share one island. It gets longer when something joins, and taller when the screen isn't wide enough.");
        Choice("Orientation", [("Horizontal", Orientation.Horizontal), ("Vertical", Orientation.Vertical)], s.Orientation, v =>
        {
            s.Orientation = v;
            PlaceChosen?.Invoke();
        }, "Vertical stands the sleek status, audio and charging islands upright. Those with sentences, such as notifications, stay horizontal, and so does one island for everything.");
    }

    void ThemePart()
    {
        Section("Colours");
        Choice("Accent", [.. Theme.Accents.Select(a => (a.Name, a.Name))], s.Accent, v => { s.Accent = v; Theme.Apply(); }, "For switches, chosen buttons and what is in use. Windows: the accent colour of Windows' own settings.", below: true);
        Choice("Islands", [("Black", IslandLook.Black), ("Graphite", IslandLook.Graphite), ("Glass", IslandLook.Glass), ("Wallpaper", IslandLook.Wallpaper), ("Liquid glass", IslandLook.Liquid)], s.IslandLook, v => { s.IslandLook = v; Theme.Apply(); },
            "Black as Dyna's icon, a softer graphite, see-through glass, a dark tint of your wallpaper's colour, or liquid glass, which bends and softens what is behind it. That one takes more of the processor while something moves behind an island.", below: true);
    }

    void FontPart()
    {
        Section("Font of the islands");
        var tiles = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new(10, 10, 10, 4) };
        foreach (var (name, font) in IslandFont.Ready) tiles.Children.Add(FontTile(name, font));
        card.Children.Add(tiles);
        card.Children.Add(new TextBlock { Text = "Every font is fitted to the islands, and letters it doesn't have, such as Hindi, come from Windows' own. Icons stay as they are. For larger text, see Size and length. Suggested by Ishaan D. Upadhyay.", FontSize = 11.5, Foreground = Brush("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new(14, 0, 14, 12) });

        Section("Your own");
        var own = card;
        ShowOwn(null);

        Section("All fonts on this PC");
        var find = new TextBox { Width = 200, Style = (Style)FindResource("Field") };
        AutomationProperties.SetName(find, "Find a font by its name");
        Row("Find", "Also those you install in Windows later.", find);
        var list = new StackPanel { Margin = new(10, 4, 10, 10) };
        card.Children.Add(list);
        const int Step = 8;
        int most = Step;
        List<string> all = [];
        find.TextChanged += (_, _) => { most = Step; ShowAll(); };
        list.Children.Add(new TextBlock { Text = "Looking…", Foreground = Brush("Muted"), Margin = new(4, 4, 4, 4) });
        // After the page is there: looking at every font takes a moment.
        Dispatcher.BeginInvoke(() => { all = IslandFont.Installed(); ShowAll(); }, System.Windows.Threading.DispatcherPriority.ContextIdle);

        void ShowAll()
        {
            var found = all.Where(n => n.Contains(find.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToList();
            list.Children.Clear();
            foreach (var name in found.Take(most)) list.Children.Add(FontLine(name, name));
            if (found.Count == 0) list.Children.Add(new TextBlock { Text = "No font with this name.", Foreground = Brush("Muted"), Margin = new(4, 4, 4, 4) });
            if (found.Count <= most) return;
            var more = new Button { Content = $"Show more ({found.Count - most})", Style = (Style)FindResource("Tinted"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new(4, 8, 0, 0) };
            more.Click += (_, _) => { most += 3 * Step; ShowAll(); };
            list.Children.Add(more);
        }

        void ShowOwn(string? problem)
        {
            card = own;
            own.Children.Clear();
            var add = new Button { Content = "Add a font…", Style = (Style)FindResource("Tinted") };
            AutomationProperties.SetName(add, "Add a font file");
            add.Click += (_, _) =>
            {
                var pick = new Microsoft.Win32.OpenFileDialog { Title = "Font for the islands", Filter = "Fonts|*.ttf;*.otf;*.ttc|All files|*.*" };
                if (pick.ShowDialog(this) != true) return;
                var (choice, wrong) = IslandFont.Add(pick.FileName);
                if (choice is not null)
                {
                    if (!s.Fonts.Contains(choice)) s.Fonts.Add(choice);
                    Choose(choice);
                }
                ShowOwn(wrong);
            };
            Row("From a file", "A .ttf or .otf file, such as one you downloaded. Dyna keeps a copy, so you can delete the file.", add);
            if (problem is not null)
            {
                var words = new TextBlock { Text = problem, Foreground = Brush("Saver"), TextWrapping = TextWrapping.Wrap, Margin = new(14, 0, 14, 12) };
                AutomationProperties.SetLiveSetting(words, AutomationLiveSetting.Assertive);
                own.Children.Add(words);
            }
            foreach (var choice in s.Fonts.ToList())
            {
                var remove = new Button { Content = "Remove", Style = (Style)FindResource("Small"), FontSize = 12, Margin = new(8, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(remove, $"Remove {IslandFont.NameOf(choice)}");
                remove.Click += (_, _) =>
                {
                    s.Fonts.Remove(choice);
                    if (s.Font == choice) ((RadioButton)tiles.Children[0]).IsChecked = true; // back to Dyna's own
                    Changed();
                    ShowOwn(null);
                };
                DockPanel.SetDock(remove, Dock.Right);
                own.Children.Add(new DockPanel { Margin = new(10, 0, 8, 8), Children = { remove, FontLine(IslandFont.NameOf(choice), choice) } });
            }
        }
    }

    void Choose(string font)
    {
        if (s.Font == font) return;
        s.Font = font;
        IslandFont.Apply();
        Changed();
        PlaceChosen?.Invoke(); // the island comes and shows it
    }

    RadioButton FontTile(string name, string font)
    {
        var made = font.Length == 0 ? new FontFamily("Segoe UI Variable Text, Segoe UI") : IslandFont.Make(font);
        var content = new StackPanel
        {
            Margin = new(0, 2, 0, 0),
            Children =
            {
                new TextBlock { Text = "10:24", FontSize = 19, FontWeight = FontWeights.SemiBold, FontFamily = made ?? FontFamily, HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock { Text = "Song name", FontSize = 12.5, FontFamily = made ?? FontFamily, HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock { Text = name, FontSize = 11.5, Foreground = Brush("Muted"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 7, 0, 0) },
            },
        };
        return FontButton(content, name, font, new(4, 0, 4, 8));
    }

    RadioButton FontLine(string name, string font)
    {
        var made = IslandFont.Make(font);
        var sample = new TextBlock { Text = made is null ? "No longer there" : "10:24  Song name", FontSize = 14, FontFamily = made ?? FontFamily, Foreground = Brush(made is null ? "Muted" : "Text"), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(sample, Dock.Right);
        var button = FontButton(new DockPanel { Margin = new(10, 1, 10, 0), Children = { sample, new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0) } } }, name, font, new(0, 0, 0, 4));
        (button.HorizontalContentAlignment, button.IsEnabled) = (HorizontalAlignment.Stretch, made is not null);
        return button;
    }

    RadioButton FontButton(FrameworkElement content, string name, string font, Thickness margin)
    {
        var button = new RadioButton { Content = content, GroupName = "Font", IsChecked = s.Font == font, Style = (Style)FindResource("Picture"), Margin = margin };
        AutomationProperties.SetName(button, $"Font: {name}");
        button.Checked += (_, _) => Choose(font);
        return button;
    }

    void SizePart()
    {
        Section("Each kind of island");
        Row("Size and length", "Size is all of it, with its text and icons. Length is only that of the slim ones. When together they would be too large for the screen, they become smaller. Large ones take more of the processor.");
        foreach (var (kind, label) in new[]
        {
            (IslandKind.Status, "Status"), (IslandKind.Audio, "Audio"), (IslandKind.Notifications, "Notifications"), (IslandKind.Calls, "Calls"), (IslandKind.Timers, "Timers"),
            (IslandKind.Sensors, "Microphone, camera"), (IslandKind.Charging, "Charging, devices"), (IslandKind.Sharing, "Sharing"),
        })
        {
            bool notices = kind == IslandKind.Notifications;
            void See() { if (kind == IslandKind.Status) PlaceChosen?.Invoke(); }
            Row(label, null,
                Percent("Size", $"{label}, size", (int)Math.Round(s.ScaleOf(kind) * 100), Settings.SmallestIsland, Settings.LargestIsland, v => { s.IslandSizes[kind] = v; See(); }),
                new Border { Width = 18 },
                Percent("Length", $"{label}, length", notices ? s.NoticeSize.Length : (int)Math.Round(s.LengthOf(kind) * 100), Settings.ShortestOf(kind), Settings.LargestIsland,
                    v => { if (notices) s.NoticeSize = s.NoticeSize with { Length = v }; else s.IslandLengths[kind] = v; See(); }));
        }
    }

    void StatusPart()
    {
        Section("When it shows");
        Row("Always on the screen", "Pinned: it stays there, also over your windows. Only games, films and presentations have the screen to themselves.", Switch("Status island always on the screen", s.PinStatus, v => s.PinStatus = v));
        Row("With the Windows key", "It comes with the Start menu, beside the islands that are out already, and leaves with it. The Start button does the same.", Switch("Status island with the Start menu", s.StatusWithStart, v => s.StatusWithStart = v));
        Row("At the edge over full-screen apps", "Rest the mouse at the edge and Dyna comes down over a film or video in full screen, such as in VLC or on YouTube. It leaves with the mouse. Games that have the screen to themselves are left alone. Suggested by Akrit P. Rawat.", Switch("Open at the edge over full-screen apps", s.OverFullScreen, v => s.OverFullScreen = v));
        Row("On the empty desktop", "It comes when every window is minimised or closed, and leaves when you open one.", Switch("Status island on the empty desktop", s.StatusOnDesktop, v => s.StatusOnDesktop = v));
        Glances(s.GlanceMinutes, v => s.GlanceMinutes = v);
        var status = Status.Read(); // once for all pictures
        Section("Battery");
        Pictures("Looks", s.BatteryLook, v => s.BatteryLook = v, look =>
        {
            var battery = new StatusIcons { BatteryOnly = true, Look = look, LayoutTransform = new ScaleTransform(1.35, 1.35) };
            battery.Update(new(status.Battery ?? 70, false, null));
            return battery;
        }, 34);
        Row("Percentage next to the battery", null, Switch("Percentage next to the battery", s.BatteryPercent, v => s.BatteryPercent = v));
        Row("Lightning while charging", "The battery is green then in any case.", Switch("Lightning while charging", s.ChargingBolt, v => s.ChargingBolt = v));
        Section("Expanded");
        Pictures("Design", s.PanelLook, v =>
        {
            s.PanelLook = v;
            Dispatcher.BeginInvoke(() => order?.Invoke());
        }, look =>
        {
            var panel = new ControlPanel(look);
            panel.Refresh(status);
            return new Border { Background = Brushes.Black, CornerRadius = new(30), Child = panel, LayoutTransform = new ScaleTransform(0.42, 0.42) };
        }, 134);
        var parts = new StackPanel();
        card.Children.Add(parts);
        order = () =>
        {
            parts.Children.Clear();
            parts.Children.Add(new TextBlock { Text = "Drag the parts into the order you like. What is switched off isn't shown in the panel.", FontSize = 11.5, Foreground = Brush("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new(14, 9, 14, 0) });
            parts.Children.Add(new PanelEditor(Switch) { Margin = new(0, 10, 0, 14) });
        };
        order();
    }

    void SleepPart()
    {
        Section("Animations");
        var preview = new Button { Content = "Try it", Style = (Style)FindResource("Tinted"), Margin = new(0, 0, 12, 0) };
        AutomationProperties.SetName(preview, "Show the animation without sleeping");
        preview.Click += (_, _) => Night.Begin(null);
        Row("Animation", "Before the PC sleeps. Any key or click stops it. The picture of your screen is never saved.", preview, Switch("Animation before sleep", s.SleepAnimation, v => s.SleepAnimation = v));
        Row("Animation when waking up", "The screen comes back the way it went: the animation backwards, over what is on it now. Also after closing the lid. After signing in, if the PC was locked.", Switch("Animation when waking up", s.WakeAnimation, v => s.WakeAnimation = v));
        Row("Also for Windows' own Sleep and Shut down", "When you choose Sleep, Hibernate or Shut down in the Start menu, or in the window that Alt+F4 opens on the desktop. Restart is left alone, and closing the lid goes straight to sleep.", Switch("Animation also for Windows' own Sleep, Hibernate and Shut down", s.SleepEverywhere, v => s.SleepEverywhere = v));
        var button = new StackPanel();
        card.Children.Add(button);
        ShowButton(button);
        var mix = RandomMix(Fading.All, () => Fading.ForRandom, s.SleepLeftOut);
        Pictures("Style", s.SleepLook, v =>
        {
            s.SleepLook = v;
            mix.Visibility = v == SleepLook.Random ? Visibility.Visible : Visibility.Collapsed;
        }, look => new FadingPreview(look), 94, columns: 3);
        mix.Visibility = s.SleepLook == SleepLook.Random ? Visibility.Visible : Visibility.Collapsed;
        card.Children.Add(mix);
    }

    void Places()
    {
        (TextBlock Name, TextBlock How) words = (null!, null!);
        words = Screen(place =>
        {
            var spot = new RadioButton { GroupName = "Place", IsChecked = place == Place.Chosen };
            spot.Checked += (_, _) =>
            {
                (s.Edge, s.Spot) = (place.Edge, place.Spot);
                Changed();
                Show();
                PlaceChosen?.Invoke();
            };
            return spot;
        });
        Show();

        void Show() => (words.Name.Text, words.How.Text) = (Place.Chosen.Name, $"Push the mouse against this part of the {Place.Chosen.Edge.ToString().ToLowerInvariant()} edge to open it.");
    }

    /// <summary>One place for Pull out, or for Random as many as are wanted.</summary>
    void PullPlaces()
    {
        var spots = new Dictionary<Place, CheckBox>();
        (TextBlock Name, TextBlock How) words = (null!, null!);
        Choice("Place", [("Always the same", false), ("Random", true)], s.PullRandom, v => { s.PullRandom = v; Show(); }, "Random: from another place each time.");
        words = Screen(place =>
        {
            var spot = spots[place] = new CheckBox();
            spot.Click += (_, _) =>
            {
                if (!s.PullRandom) (s.PullEdge, s.PullSpot) = (place.Edge, place.Spot);
                else if (!PullOut.ForRandom.Contains(place)) s.PullLeftOut.Remove(place.Name);
                else if (PullOut.ForRandom.Count > 1) s.PullLeftOut.Add(place.Name); // one has to be left
                Show();
                Changed();
            };
            return spot;
        });
        Show();

        void Show()
        {
            var chosen = s.PullRandom ? PullOut.ForRandom : [new(s.PullEdge, s.PullSpot)];
            foreach (var (place, spot) in spots) spot.IsChecked = chosen.Contains(place);
            (words.Name.Text, words.How.Text) = s.PullRandom
                ? ($"Random, from {chosen.Count} of {spots.Count}", "Click a place to leave it out, or to take it in again.")
                : (chosen[0].Name, "Click the place your apps should come from.");
        }
    }

    /// <summary>A small screen with the places at its edges, and two texts in its middle.</summary>
    (TextBlock Name, TextBlock How) Screen(Func<Place, System.Windows.Controls.Primitives.ToggleButton> make)
    {
        var screen = new Grid { Width = 400, Height = 208 };
        var name = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetLiveSetting(name, AutomationLiveSetting.Polite);
        var how = new TextBlock { FontSize = 11.5, Foreground = Brush("Muted"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Width = 210, Margin = new(0, 3, 0, 0) };
        screen.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, how } });
        foreach (var place in Place.All)
        {
            var spot = make(place);
            spot.Style = (Style)FindResource("Spot");
            spot.HorizontalAlignment = place.Edge switch { Edge.Left => HorizontalAlignment.Left, Edge.Right => HorizontalAlignment.Right, _ => (HorizontalAlignment)(int)place.Spot };
            spot.VerticalAlignment = place.Edge switch { Edge.Top => VerticalAlignment.Top, Edge.Bottom => VerticalAlignment.Bottom, _ => (VerticalAlignment)(int)place.Spot };
            spot.Margin = place.IsColumn ? new(0, 34, 0, 34) : new(14, 0, 14, 0); // the sides start below the corners
            AutomationProperties.SetName(spot, place.Name);
            screen.Children.Add(spot);
        }
        card.Children.Add(new Border { Child = screen, Background = Brush("Page"), BorderBrush = Brush("Separator"), BorderThickness = new(2), CornerRadius = new(16), HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 16, 0, 16) });
        return (name, how);
    }

    void AudioPage()
    {
        Section("Audio island");
        Row("Song name in the sleek audio island", "Without it, the island is half as long.", Switch("Song name in the sleek audio island", s.SongName, v => s.SongName = v));
        Row("Expand for something new", "Shows the cover and the buttons for a few seconds when another app or tab starts to play. When off, the island stays sleek until the mouse rests on it.", Switch("Expand the audio island for something new", s.ExpandNewAudio, v => s.ExpandNewAudio = v));
        Row("Only when its window is out of sight", "No audio island while you can see the app or browser tab that plays. It comes when that is minimised, covered by other windows, or behind another tab. Suggested by Akrit P. Rawat.", Switch("Audio island only when its window is out of sight", s.OnlyUnseenAudio, v => s.OnlyUnseenAudio = v));
        Row("Status island next to it", "When off, the edge of the screen doesn't open it while something plays. Rest the mouse on the audio island and click the icons at its top right instead.", Switch("Status island next to the audio island", s.StatusWithAudio, v => s.StatusWithAudio = v));
        Row("Mute button pauses the music", "What was playing goes on when you press it again, but not when you turn the volume up.", Switch("Mute button pauses the music", s.MutePauses, v => s.MutePauses = v));
        Section("Visualiser");
        BarsChoice(s.Bars, v => s.Bars = v);
        Section("Browsers");
        Row("An island for every tab", "With the extension for your browser, on the page Extensions. Without it, Windows tells of only one tab.");
        Row("Short videos", "An island also for YouTube Shorts, Instagram, TikTok and Facebook Reels. Only the browser extension can tell them apart from other videos.", Switch("Audio island for short videos", s.ShortVideos, v => s.ShortVideos = v));
        Section("Audio island for");
        Row("Switch off what you never want there", "It still plays, it only gets no island. Websites can be told apart only with Dyna's browser extension. Instagram and TikTok also need Short videos to be on. Another app or website is listed here while it plays. Suggested by Ishaan D. Upadhyay.");
        foreach (var from in AudioFrom.Known.Concat(s.AudioOff).Concat(AudioFrom.Playing).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
            Row(from, null, Switch($"Audio island for {from}", !s.AudioOff.Contains(from, StringComparer.OrdinalIgnoreCase), on =>
            {
                s.AudioOff.RemoveAll(o => o.Equals(from, StringComparison.OrdinalIgnoreCase));
                if (!on) s.AudioOff.Add(from);
            }));
    }

    void Notifications()
    {
        Section("Notifications");
        Row("Show notifications in Dyna", "When off, Windows shows its own boxes again.", Switch("Show notifications in Dyna", s.TakeNotifications, v => s.TakeNotifications = v));
        Row("Focus", "Notifications only show a bell for a moment, audio islands only their bars, sensors only their signs. Also in the expanded status island.", Switch("Focus", s.Focus, v => s.Focus = v));
        Row("Timers and focus sessions in Dyna", "The Clock app's focus session or timer shows in an island, with Pause and End, instead of its small floating timer. A Windows focus session also turns on Focus.", Switch("Timers and focus sessions in Dyna", s.ClockInDyna, v => s.ClockInDyna = v));
        Section("Muted notifications");
        var muted = card;
        ShowMuted();
        void ShowMuted()
        {
            card = muted;
            card.Children.Clear();
            if (s.MutedNotices.Count == 0) Row("None", "Open a notification and press the bell with a line through it, and those with the same title from that app aren't shown again.");
            foreach (var key in s.MutedNotices.ToList())
            {
                var parts = key.Split('\n', 2);
                var unmute = new Button { Content = "Unmute", Style = (Style)FindResource("Tinted") };
                AutomationProperties.SetName(unmute, $"Unmute {parts[^1]}");
                unmute.Click += (_, _) => { s.MutedNotices.Remove(key); s.Save(); ShowMuted(); };
                Row(parts[^1], parts[0], unmute);
            }
        }
        Section("Calls");
        Row("Calls in Dyna", "Answer and hang up in the island. The call window of WhatsApp is hidden then, also for videos, which are shown in the island. Other apps work if they tell Windows about a call.", Switch("Calls in Dyna", s.Calls, v => s.Calls = v));
        var ringCard = card;
        MediaPlayer? trying = null;
        Closed += (_, _) => trying?.Close();
        ShowRingtone();
        void ShowRingtone()
        {
            // Rebuilt in place: the row is the second of the card, after "Calls in Dyna".
            if (ringCard.Children.Count > 2) ringCard.Children.RemoveRange(1, ringCard.Children.Count - 1);
            card = ringCard;
            var choose = new Button { Content = "Choose…", Style = (Style)FindResource("Tinted"), Margin = new(8, 0, 0, 0) };
            AutomationProperties.SetName(choose, "Choose a ringtone");
            choose.Click += (_, _) =>
            {
                var pick = new Microsoft.Win32.OpenFileDialog { Title = "Ringtone", Filter = "Sounds|*.mp3;*.wav;*.m4a;*.aac;*.wma;*.flac|All files|*.*" };
                if (pick.ShowDialog(this) != true) return;
                s.Ringtone = pick.FileName;
                s.Save();
                ShowRingtone();
            };
            var controls = new List<FrameworkElement>();
            if (s.Ringtone is { } file)
            {
                var hear = new Button { Content = "Try", Style = (Style)FindResource("Tinted") };
                AutomationProperties.SetName(hear, "Try the ringtone");
                hear.Click += (_, _) =>
                {
                    if (trying is not null) { trying.Close(); (trying, hear.Content) = (null, "Try"); return; }
                    if (!System.IO.File.Exists(file)) return;
                    (trying, hear.Content) = (Ringtone.Play(file), "Stop");
                };
                var own = new Button { Content = "App's own", Style = (Style)FindResource("Tinted"), Margin = new(8, 0, 0, 0) };
                AutomationProperties.SetName(own, "Use the app's own ring");
                own.Click += (_, _) => { trying?.Close(); trying = null; s.Ringtone = null; s.Save(); ShowRingtone(); };
                controls.AddRange([hear, own]);
            }
            controls.Add(choose);
            Row("Ringtone", s.Ringtone is { } chosen ? $"{System.IO.Path.GetFileName(chosen)}, while a call rings in Dyna. The app's own ring is muted meanwhile (not a browser's)." : "The app's own ring. Choose any sound to ring with it instead.", [.. controls]);
            Row("Note how call windows are built", "Only if a call isn't recognised: for finding out why. Keeps names of buttons, never who calls, in calls.txt in Dyna's folder.", Switch("Note how call windows are built", s.CallNotes, v => s.CallNotes = v));
        }
        Section("Sleek notifications");
        Size(null);
        Section("Apps with their own length");
        var apps = card;
        string? choosing = null; // the app whose choices are open
        ShowApps();
        Section("Sensor alerts");
        Row("RAM is filling up", $"The sensor island tells at 75, 90, 95 and 100%. Now {Desktop.MemoryUsed}% is used.", Switch("Tell when the RAM is filling up", s.MemoryAlerts, v => s.MemoryAlerts = v));
        Row("Battery is running low", "The sensor island tells when 50, 30 and 10% are left.", Switch("Tell when the battery is running low", s.BatteryAlerts, v => s.BatteryAlerts = v));
        if (ExtensionList.Heat is { } heat)
        {
            var now = ExtensionList.Ask(heat.CpuDegrees) is { } degrees ? $" Now it is at {degrees} °C." : "";
            Choice("CPU temperature", [("Off", 0), .. HeatWatch.Steps.Select(d => ($"{d} °C", d))], s.HotCpu, v => s.HotCpu = v, "The sensor island tells when it gets that hot, and again at each step above." + now);
            Fans(s.FanAlert, v => s.FanAlert = v);
        }
        else Row("CPU temperature and fans", "This PC doesn't tell Dyna about them. So far it works on ASUS laptops with Armoury Crate.");
        Section("Microphone, camera and location");
        Row("Say when an app uses them", "The sensor island comes once when an app starts. Click it to stop the app.", Switch("Say when an app uses the microphone, the camera or the location", s.ShowSensors, v => s.ShowSensors = v));
        foreach (var app in s.Microphones.Where(m => m.Value).Select(m => m.Key).ToList())
        {
            var name = SensorWatch.NameOf(app);
            var allow = new Button { Content = "Allow", Style = (Style)FindResource("Tinted") };
            AutomationProperties.SetName(allow, $"Let {name} use the microphone again");
            allow.Click += (_, _) =>
            {
                s.Microphones[app] = false;
                Changed();
                allow.IsEnabled = false;
                allow.Content = "Allowed";
            };
            Row(name, "Stopped by you: it hears only silence, also when Dyna isn't running.", allow);
        }

        // For all, or for one app.
        void Size(string? app)
        {
            void Set(Func<NoticeSize, NoticeSize> change)
            {
                if (app is null) s.NoticeSize = change(s.NoticeSize);
                else s.NoticeSizes[app] = change(s.SizeFor(app));
            }
            var size = app is null ? s.NoticeSize : s.SizeFor(app);
            Row("Length", app is null ? "At most, if the text needs it. Their size is on the page Customisation." : null, Percent(null, $"{app ?? "Notifications"}, length", size.Length, 100, Settings.LargestIsland, v => Set(now => now with { Length = v })));
            Choice("Lines", [.. new[] { 1, 2, 3 }.Select(l => (l.ToString(), l))], size.Lines, v => Set(now => now with { Lines = v }), app is null ? "When it is longer than that. A click still shows all of it." : null, app ?? "Notifications");
        }

        void ShowApps()
        {
            var settings = card;
            card = apps;
            card.Children.Clear();
            var names = s.NoticeApps.Union(s.NoticeSizes.Keys).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
            if (names.Count == 0) Row("No app yet", "Apps appear here once they have sent a notification.");
            foreach (var app in names)
            {
                bool own = s.NoticeSizes.ContainsKey(app), open = choosing == app;
                var size = s.SizeFor(app);
                var controls = new List<FrameworkElement>();
                if (own) controls.Add(Do("As above", $"{app}: as all others", "Plain", () => { s.NoticeSizes.Remove(app); s.Save(); choosing = null; }));
                controls.Add(Do(open ? "Done" : "Change", $"{app}: {(open ? "done" : "change its length")}", "Tinted", () => choosing = open ? null : app));
                Row(app, own ? $"Up to {size.Length}%, {(size.Lines == 1 ? "1 line" : $"{size.Lines} lines")}" : "As above", [.. controls]);
                if (open) Size(app);
            }
            card = settings;
        }

        Button Do(string text, string name, string style, Action click)
        {
            var button = new Button { Content = text, Style = (Style)FindResource(style) };
            AutomationProperties.SetName(button, name);
            button.Click += (_, _) => { click(); ShowApps(); };
            return button;
        }
    }

    void Bluetooth()
    {
        Section("Devices");
        var devices = card;
        string? choosing = null; // the device whose choices are open
        ShowDevices();
        Devices.Changed += ShowDevices;
        Closed += (_, _) => Devices.Changed -= ShowDevices;

        void ShowDevices()
        {
            card = devices;
            card.Children.Clear();
            Row("Show connected devices", "As icons next to the time, and by name when one connects or disconnects.", Switch("Show connected devices", s.ShowDevices, v => s.ShowDevices = v));
            if (Devices.All.Count == 0) Row("No Bluetooth device is paired", null);
            foreach (var d in Devices.All.OrderByDescending(d => d.Connected).ThenByDescending(d => d.NeedsAnswer).ThenBy(d => d.Name))
            {
                var label = d.NeedsAnswer ? "Choose" : d.Icon ?? d.Kind.ToString();
                var open = new Button { Style = (Style)FindResource("Tinted"), Content = Label(d.Glyph, label) };
                AutomationProperties.SetName(open, $"{d.Name}: {label}");
                open.Click += (_, _) => { choosing = choosing == d.Name ? null : d.Name; ShowDevices(); };
                var notes = new[] { d.Connected ? "Connected" : null, d.NeedsAnswer ? "Dyna isn't sure what this is." : null }.OfType<string>().ToList();
                Row(d.Name, notes.Count > 0 ? string.Join(". ", notes) : null, open);
                if (choosing == d.Name) card.Children.Add(Choices(d));
            }
        }

        StackPanel Choices(Device d)
        {
            var kinds = new WrapPanel();
            var icons = new WrapPanel();
            var automatic = d with { Name = "" }; // nothing is chosen for that name
            Add(kinds, $"Automatic: {automatic.Kind}", Label(automatic.Glyph, "Automatic"), !d.IsChosen, null);
            foreach (var kind in Enum.GetValues<DeviceKind>())
                Add(kinds, kind.ToString(), Label(Device.GlyphOf(kind), kind.ToString()), d.IsChosen && d.Icon is null && d.Kind == kind, new(kind, null));
            foreach (var (name, glyph) in Device.Library)
                Add(icons, name, Glyph(glyph), d.Icon == name, new(s.Devices.GetValueOrDefault(d.Name)?.Kind, name));
            return new() { Margin = new(14, 2, 6, 8), Children = { Heading("What is it?"), kinds, Heading("Or give it an icon of its own"), icons } };

            void Add(Panel to, string name, object content, bool chosen, DeviceChoice? choice)
            {
                var button = new Button { Style = (Style)FindResource(chosen ? "Filled" : "Tinted"), Content = content, Padding = new(11, 5, 11, 6), Margin = new(0, 0, 6, 6), FontWeight = FontWeights.Normal };
                if (!chosen) (button.Background, button.Foreground) = (Brush("Separator"), Brush("Text"));
                AutomationProperties.SetName(button, chosen ? $"{name}, chosen" : name);
                button.Click += (_, _) =>
                {
                    if (choice is null) s.Devices.Remove(d.Name); else s.Devices[d.Name] = choice;
                    s.Save();
                    ShowDevices();
                };
                to.Children.Add(button);
            }
            TextBlock Heading(string text) => new() { Text = text, FontSize = 11.5, Foreground = Brush("Muted"), Margin = new(0, 2, 0, 6) };
        }

        FrameworkElement Glyph(string glyph) => Dyna.App.Glyph.Make(glyph, 15);

        StackPanel Label(string glyph, string text) => new() { Orientation = Orientation.Horizontal, Children = { Glyph(glyph), new TextBlock { Text = text, Margin = new(7, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center } } };
    }

    void Extensions()
    {
        Section("System modes of this laptop");
        var modes = card;
        ShowModes(modes);
        Section("Browsers");
        var browsers = card;
        ShowBrowsers(browsers);
        BrowserTabs.Found += Found;
        Closed += (_, _) => BrowserTabs.Found -= Found;
        Section("Snipper");
        var snipper = card;
        ShowSnipper(snipper);
        Section("Stanex");
        var stanex = card;
        ShowStanex(stanex);

        void Found(string exe) => Dispatcher.BeginInvoke(() => ShowBrowsers(browsers)); // it has been saved by then

        void ShowModes(StackPanel modes)
        {
            card = modes;
            card.Children.Clear();
            foreach (var e in ExtensionList.All.Where(e => e.WhyNot != Dyna.Extensions.Reason.OtherBrand))
            {
                if (PowerSetup.IsWanted(e))
                {
                    var answer = new TextBlock { Foreground = Brush("Muted"), MaxWidth = 220, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right };
                    AutomationProperties.SetLiveSetting(answer, AutomationLiveSetting.Polite);
                    var allow = new Button { Content = "Allow", Style = (Style)FindResource("Tinted"), Margin = new(10, 0, 0, 0) };
                    AutomationProperties.SetName(allow, $"Allow the system modes of {e.Name}");
                    allow.Click += async (_, _) =>
                    {
                        allow.IsEnabled = false;
                        var problem = await PowerSetup.Install();
                        if (problem is not null) (answer.Text, allow.IsEnabled) = (problem, true);
                        else
                        {
                            s.Save(); // the status island takes the new modes
                            ShowModes(modes);
                            order?.Invoke();
                        }
                    };
                    Row(e.Name, "Its system modes need your permission once, for a small helper.", answer, allow);
                    continue;
                }
                var on = Switch(e.Name, e.IsOn, v =>
                {
                    if (v) s.ExtensionsOff.Remove(e.Name); else s.ExtensionsOff.Add(e.Name);
                    Dispatcher.BeginInvoke(() => { ShowModes(modes); order?.Invoke(); }); // after it has been saved
                });
                on.IsEnabled = e.WhyNot is null;
                Row(e.Version is null ? e.Name : $"{e.Name} {e.Version}", e.WhyNot is null ? "Works on this PC." : $"Not for this PC: {e.WhyNot}.", on);
            }
            if (card.Children.Count == 0) Row("Windows power modes", "There is no extension for this brand yet, so you get the modes of Windows.");
            // Only a question when there is more than one answer.
            var sources = ExtensionList.ModeSources.ToList();
            if (sources.Count > 1)
                Choice("System modes from", [.. sources.Select(m => (m.Name, m.Name))], ExtensionList.ModeSource.Name, v => { s.ModesFrom = v; Dispatcher.BeginInvoke(() => order?.Invoke()); });
        }

        void ShowBrowsers(StackPanel browsers)
        {
            card = browsers;
            card.Children.Clear();
            if (!Installer.IsInstalledCopy)
            {
                Row("An audio island for every tab", "The extension for browsers needs Dyna to be installed: open its file again and choose Install.");
                return;
            }
            foreach (var browser in Browsers.Find())
            {
                if (browser.Family == BrowserFamily.Firefox)
                {
                    Row(browser.Name, "Takes only extensions that Mozilla has signed. Dyna's is ready for it, but not signed yet.", new TextBlock { Text = "Not yet", Foreground = Brush("Muted") });
                    continue;
                }
                var add = new Button { Content = browser.IsAdded ? "Added" : "Add", Style = (Style)FindResource(browser.IsAdded ? "Plain" : "Tinted") };
                AutomationProperties.SetName(add, browser.IsAdded ? $"{browser.Name}, added. Show how again" : $"Add to {browser.Name}");
                add.Click += (_, _) => { BrowserClicked?.Invoke(browser); Close(); };
                Row(browser.Name, "An audio island for every tab that plays something.", add);
            }
            if (card.Children.Count == 0) Row("No browser was found", null);
        }

        void ShowStanex(StackPanel stanex)
        {
            card = stanex;
            card.Children.Clear();
            const string what = "After each power-on, from shutdown or hibernation, your desktop builds itself: eight cursors drag, wipe and type it together.";
            if (StanexSetup.IsInstalled)
            {
                var play = new Button { Content = "Try it", Style = (Style)FindResource("Tinted") };
                AutomationProperties.SetName(play, "Play Stanex now");
                play.Click += (_, _) => { Close(); StanexSetup.Try(); }; // over the desktop, not over the settings
                var checkStatus = new TextBlock { Foreground = Brush("Muted"), MaxWidth = 200, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right, Margin = new(0, 0, 10, 0) };
                AutomationProperties.SetLiveSetting(checkStatus, AutomationLiveSetting.Polite);
                var check = new Button { Content = "Check for updates", Style = (Style)FindResource("Tinted"), Margin = new(0, 0, 8, 0) };
                check.Click += async (_, _) => await StanexSetup.CheckNow();
                var shown = StanexSetup.InstalledVersion;
                void ShowUpdate()
                {
                    (check.IsEnabled, checkStatus.Text) = (!StanexSetup.IsBusy, StanexSetup.Status);
                    if (StanexSetup.IsBusy || StanexSetup.InstalledVersion == shown) return;
                    StanexSetup.Changed -= ShowUpdate;
                    ShowStanex(stanex); // with the new version
                }
                StanexSetup.Changed += ShowUpdate;
                Closed += (_, _) => StanexSetup.Changed -= ShowUpdate;
                ShowUpdate();
                Row($"Stanex {shown?.ToString(3)}", what + " Remove it in Windows' Apps.", checkStatus, check, play);
                Row("Keep Stanex up to date", "Once an hour, from its GitHub releases. Not on metered connections.", Switch("Keep Stanex up to date", s.StanexAutoUpdate, v => s.StanexAutoUpdate = v));
                var shellStatus = new TextBlock { Foreground = Brush("Muted"), MaxWidth = 200, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 10, 0) };
                Row("Black before the desktop", "After a start from shutdown, Stanex starts before Explorer when you sign in, so your desktop isn't seen before it is built. Off: it is seen for a few seconds first.",
                    shellStatus, Switch("Black before the desktop", StanexSetup.IsShell, async v => shellStatus.Text = await StanexSetup.SetShell(v) ?? ""));
                return;
            }
            var status = new TextBlock { Foreground = Brush("Muted"), MaxWidth = 240, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right };
            AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
            var get = new Button { Content = "Install", Style = (Style)FindResource("Tinted"), Margin = new(10, 0, 0, 0) };
            AutomationProperties.SetName(get, "Install Stanex");
            get.Click += async (_, _) =>
            {
                get.IsEnabled = false;
                var problem = await StanexSetup.Install(new Progress<string>(p => status.Text = p), CancellationToken.None);
                if (problem is null) ShowStanex(stanex);
                else (status.Text, get.IsEnabled) = (problem, true);
            };
            Row("Stanex", what, status, get);
        }

        void ShowSnipper(StackPanel snipper)
        {
            card = snipper;
            card.Children.Clear();
            if (SnipperSetup.IsInstalled) Row("Snipper", "Screenshots and screen recording.", new TextBlock { Text = "Installed", Foreground = Brush("Muted") });
            else
            {
                var status = new TextBlock { Foreground = Brush("Muted"), MaxWidth = 240, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right };
                AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
                var get = new Button { Content = "Install", Style = (Style)FindResource("Tinted"), Margin = new(10, 0, 0, 0) };
                AutomationProperties.SetName(get, "Install Snipper");
                get.Click += async (_, _) =>
                {
                    get.IsEnabled = false;
                    var problem = await SnipperSetup.Install(new Progress<string>(p => status.Text = p), desktop: false, autostart: Autostart.Enabled, CancellationToken.None);
                    if (problem is null) ShowSnipper(snipper);
                    else (status.Text, get.IsEnabled) = (problem, true);
                };
                Row("Snipper", "Screenshots and screen recording.", status, get);
            }
        }
    }

    void WhatsAppPage()
    {
        Section("In the background");
        Row("Keep WhatsApp Web running", WebWhatsApp.Explanation, Switch("Keep WhatsApp Web running in the background", s.WhatsAppBackground, v => (s.WhatsAppBackground, s.WhatsAppAsked) = (v, true)));
        TextBlock state = Reading(), usage = Reading();
        Row("State", null, state);
        Row("Memory and processor", "Its browser and the browser's helpers (Edge WebView2).", usage);
        var show = new Button { Style = (Style)FindResource("Tinted"), Content = "Show" };
        AutomationProperties.SetName(show, "Show the window of WhatsApp Web");
        show.Click += (_, _) => WebWhatsApp.Instance.Show();
        Row("Its window", "To sign in again with the QR code, or to look at WhatsApp Web there.", show);
        Section("When you click a message");
        List<(string, string)> choices = [("Automatic", ""), .. Browsers.Find().Select(b => (b.Name.Replace("Google ", "").Replace("Microsoft ", "").Replace("Mozilla ", ""), b.Exe)), ("Dyna's window", WhatsAppLink.Own)];
        Choice("Open it in", [.. choices], choices.Any(c => c.Item2 == s.WhatsAppBrowser) ? s.WhatsAppBrowser : "", v => s.WhatsAppBrowser = v,
            "Of WhatsApp Web, in a browser or in Dyna. Automatic: the tab it runs in comes to the front, or else your default browser opens. With Dyna's extension the tab is found; without it, the page is opened anew.", below: true);
        Row("Page", "What is opened when there is no tab of WhatsApp Web. With another page than WhatsApp's, always that one.", Line("Page for messages of WhatsApp", s.WhatsAppPage, WhatsAppLink.Clean, v => s.WhatsAppPage = v));
        Section("Good to know");
        Row("The WhatsApp app for Windows", "Dyna can only receive its calls. Calling back from the recent calls needs WhatsApp Web: here, or in a browser with Dyna's extension.");
        Row("Signing in", "Once, with WhatsApp on your phone: Linked devices, then Link a device. It stays signed in when switched off, and counts as one of your linked devices.");
        var meter = new Meter(() => WebWhatsApp.Instance.Usage());
        Live(() =>
        {
            state.Text = WebWhatsApp.Instance.Now switch
            {
                WebWhatsApp.State.Off => "Off",
                WebWhatsApp.State.Starting => "Starting…",
                WebWhatsApp.State.InBrowser => "Resting: WhatsApp Web is open in your browser. Starts again when you close it there.",
                WebWhatsApp.State.SignIn => "Waiting for you to sign in: scan the code with your phone",
                WebWhatsApp.State.Ready => "Signed in, calls and notifications come",
                _ => "Couldn't start. Edge WebView2 may be missing.",
            };
            usage.Text = meter.Read();
            show.IsEnabled = WebWhatsApp.Instance.Now is not (WebWhatsApp.State.Off or WebWhatsApp.State.InBrowser);
        });
    }

    void PerformancePage()
    {
        Section("Right now");
        TextBlock self = Reading(), link = Reading(), whatsApp = Reading(), together = Reading();
        Row("Dyna", "The islands, screen time, calls and all else Dyna does.", self);
        Row("Browser link", "DynaLink, which each browser with Dyna's extension starts.", link);
        Row("WhatsApp in the background", "Only while it is switched on, under WhatsApp.", whatsApp);
        Row("Together", "Memory is what they hold in RAM for themselves, as in Task Manager; processor is the share of all its cores.", together);
        static (long, TimeSpan) Own()
        {
            using var dyna = System.Diagnostics.Process.GetCurrentProcess();
            return (Desktop.MemoryOf(dyna), dyna.TotalProcessorTime);
        }
        static (long, TimeSpan) Links()
        {
            long bytes = 0;
            var time = TimeSpan.Zero;
            foreach (var one in System.Diagnostics.Process.GetProcessesByName("DynaLink"))
                using (one)
                    try { (bytes, time) = (bytes + Desktop.MemoryOf(one), time + one.TotalProcessorTime); }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } // just gone
            return (bytes, time);
        }
        var meters = new (TextBlock Shows, Meter Meter)[]
        {
            (self, new(Own)), (link, new(Links)), (whatsApp, new(() => WebWhatsApp.Instance.Usage())),
            (together, new(() => { var (a, b, c) = (Own(), Links(), WebWhatsApp.Instance.Usage()); return (a.Item1 + b.Item1 + c.Bytes, a.Item2 + b.Item2 + c.Processor); })),
        };
        Live(() => { foreach (var (shows, meter) in meters) shows.Text = meter.Read(); });
    }

    TextBlock Reading() => new() { Foreground = Brush("Muted"), MinWidth = 170, TextAlignment = TextAlignment.Right };

    /// <summary>Kept up to date once a second while its page is the one shown.</summary>
    void Live(Action update)
    {
        var mine = page;
        update();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => { if (Page.Content == mine) update(); };
        timer.Start();
        Closed += (_, _) => timer.Stop();
    }

    void Updates()
    {
        Section("Version");
        if (Installer.IsInstalledCopy) ShowUpdates();
        else Row($"Version {Installer.Current}", "Updates need Dyna to be installed: open its file again and choose Install.");

        void ShowUpdates()
        {
            var status = new TextBlock { Foreground = Brush("Muted"), MaxWidth = 240, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right };
            AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
            var button = new Button { Margin = new(10, 0, 0, 0) };
            button.Click += (_, _) => Updater.Next();
            Row($"Version {Installer.Current}", null, status, button);
            Row("Update automatically", "New versions are downloaded at once, and installed when nothing of Dyna is on screen.", Switch("Update automatically", s.AutoUpdate, v =>
            {
                s.AutoUpdate = v;
                if (v) Updater.Look();
            }));
            Updater.Changed += Show;
            Closed += (_, _) => Updater.Changed -= Show;
            Show();

            void Show()
            {
                status.Text = Updater.Status;
                var text = Updater.IsReady ? "Restart to update" : Updater.Found is { } found ? $"Update to {found.Version}" : "Check for updates";
                button.Content = text;
                AutomationProperties.SetName(button, text);
                button.Style = (Style)FindResource(Updater.Found is null ? "Tinted" : "Filled");
                button.IsEnabled = !Updater.IsBusy;
            }
        }
    }

    void OnBack(object sender, RoutedEventArgs e) => Close();
}

/// <summary>Memory and the share of the processor since the last reading, for the settings.</summary>
sealed class Meter(Func<(long Bytes, TimeSpan Processor)> read)
{
    TimeSpan lastTime;
    long lastAt;

    public string Read() => Read(read(), Environment.TickCount64, Environment.ProcessorCount);

    internal string Read((long Bytes, TimeSpan Processor) now, long at, int cores)
    {
        double share = lastAt == 0 || at <= lastAt ? 0 : (now.Processor - lastTime).TotalMilliseconds / (at - lastAt) / cores * 100;
        (lastTime, lastAt) = (now.Processor, at);
        return now.Bytes == 0 ? "Not running" : $"{now.Bytes / 1048576.0:0} MB · processor {Math.Max(0, share):0.0}%";
    }
}
