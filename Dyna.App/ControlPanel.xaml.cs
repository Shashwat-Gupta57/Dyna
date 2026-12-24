using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Dyna.Extensions;
using Windows.Devices.Radios;

namespace Dyna.App;

/// <summary>Quick settings: the system mode, switches, brightness and volume.</summary>
public partial class ControlPanel : StackPanel, IIslandView
{
    double SmallMode => Width < 380 ? 46 : 54;
    double ModesWidth => Width - 28;
    static ControlState known; // so that the next panel opens complete, instead of growing when Windows has answered

    readonly List<ButtonBase> described = [];
    readonly ToggleButton wifi, bluetooth, airplane;
    readonly Button music;
    readonly PanelLook? look;
    ControlState state;
    int changes;
    bool showing; // not the user, but Show is switching

    /// <summary>Something else takes over now, so the island can leave.</summary>
    internal event Action? Done;
    internal event Action? MusicWanted, SettingsWanted, NotificationsWanted, CallsWanted, FocusChanged;
    readonly ToggleButton focus;

    /// <param name="look">Null for the one chosen in the settings.</param>
    internal ControlPanel(PanelLook? look = null)
    {
        this.look = look;
        InitializeComponent();
        // Next to each other again: a click or key while the animation runs brings the PC back, so a mistake costs nothing.
        if (Controls.CanHibernate) Act(Glyph.Snowflake, "Hibernate", () => { Night.Begin(Controls.Hibernate); Done?.Invoke(); });
        Act("\uE708", "Sleep", () => { Night.Begin(Controls.Sleep); Done?.Invoke(); });
        music = Act("\uE8D6", "Show music", () => MusicWanted?.Invoke());
        Act("\uE717", "Recent calls", () => CallsWanted?.Invoke());
        Act("\uEA8F", "Notifications", () => NotificationsWanted?.Invoke());
        Act("\uE713", "Dyna settings", () => { Done?.Invoke(); SettingsWanted?.Invoke(); });

        wifi = Key("\uE701", "Wi-Fi", "Sky", on => Change(state with { Wifi = on }, () => Controls.SetRadio(RadioKind.WiFi, on)));
        bluetooth = Key("\uE702", "Bluetooth", "Sky", on => Change(state with { Bluetooth = on }, () => Controls.SetRadio(RadioKind.Bluetooth, on)));
        airplane = Key("\uE709", "Airplane", "Saver", on => Change(state with { Airplane = on }, () => Task.Run(() => Controls.SetAirplane(on))));
        focus = Key("\uE7ED", "Focus", "Sky", on =>
        {
            Settings.Current.Focus = on;
            Settings.Current.Save();
            FocusChanged?.Invoke();
        });

        Brightness.Apply = Controls.SetBrightness;
        Volume.Apply = Controls.SetVolume;
        HasMusic = false;
        Arrange();
    }

    internal bool HasMusic { set => music.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }

    public IEnumerable<FrameworkElement> Parts => Children.OfType<FrameworkElement>();

    /// <summary>As chosen in the settings.</summary>
    internal void Arrange()
    {
        var look = this.look ?? Settings.Current.PanelLook;
        Width = look == PanelLook.Slim ? 330 : 380; // room for four keys
        Brightness.Look = Volume.Look = look;
        (Levels.Orientation, Levels.HorizontalAlignment) = look == PanelLook.Dials ? (Orientation.Horizontal, HorizontalAlignment.Center) : (Orientation.Vertical, HorizontalAlignment.Stretch);
        Levels.Margin = look == PanelLook.Dials ? new(0, 2, 0, 2) : new(28, 4, 28, 2);
        (Clock.FontSize, Clock.LineHeight) = look == PanelLook.Slim ? (22, 27) : (32, 38);
        Icons.Margin = look == PanelLook.Slim ? new(0, 5, 4, 0) : new(0, 9, 4, 3);
        Modes.Background = look == PanelLook.Slim ? Brushes.Transparent : Settings.Current.IslandLook == IslandLook.Liquid ? (Brush)FindResource("IslandTray") : new SolidColorBrush(Color.FromRgb(0x1A, 0x1A, 0x1C));
        // Round keys without a name; the name is shown under the time while the mouse is on one.
        bool round = look != PanelLook.Lines;
        Switches.HorizontalAlignment = round ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        foreach (ToggleButton key in Switches.Children)
        {
            ((StackPanel)key.Content).Children[1].Visibility = round ? Visibility.Collapsed : Visibility.Visible;
            (key.Width, key.Height, key.Margin) = !round ? (double.NaN, 46, new Thickness(3, 0, 3, 0)) : look == PanelLook.Dials ? (72, 46, new(7, 0, 7, 0)) : (60, 46, new(6, 0, 6, 0));
        }
        ModeButtons.Children.Clear();
        foreach (var mode in ExtensionList.Ask(() => ExtensionList.ModeSource.Modes.All) ?? []) Mode(mode);
        Modes.Visibility = ModeButtons.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Show(known);

        Children.Clear();
        foreach (var section in Settings.Current.Order.Where(s => s == Section.Clock || !Settings.Current.Hidden.Contains(s)))
            Children.Add(section switch { Section.Clock => Top, Section.Levels => Levels, Section.Modes => Modes, _ => Switches });
        Children.Add(new Border { Height = 10 });
    }

    Button Act(string icon, string name, Action click)
    {
        var button = new Button { Style = (Style)FindResource("Control"), Width = 32, Height = 32, Margin = new(0), Content = Glyph.Make(icon, 14) };
        button.Click += (_, _) => click();
        Actions.Children.Add(button);
        Describe(button, name);
        return button;
    }

    ToggleButton Key(string icon, string name, string colour, Action<bool> change)
    {
        var button = new ToggleButton
        {
            Style = (Style)FindResource("Key"), Background = (Brush)FindResource(colour),
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Icon(icon, 15), new TextBlock { Text = name, FontSize = 12, Margin = new(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center } } },
        };
        // Not Click: screen readers switch it without clicking.
        void Changed(object sender, RoutedEventArgs e) { if (!showing) change(button.IsChecked == true); }
        button.Checked += Changed;
        button.Unchecked += Changed;
        Switches.Children.Add(button);
        Describe(button, name);
        return button;
    }

    void Mode(SystemMode mode)
    {
        var glyph = new ModeGlyph(mode.Look);
        var name = new TextBlock { Text = mode.Name, FontWeight = FontWeights.SemiBold, Margin = new(9, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        var button = new RadioButton
        {
            Style = (Style)FindResource("Mode"), Background = glyph.Colour, Tag = mode.Id, Width = SmallMode,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { glyph, name } },
        };
        button.SizeChanged += (_, e) => button.Clip = new RectangleGeometry(new(e.NewSize), 22, 22); // the fire fills all of it
        void Live() => glyph.IsLive = button.IsChecked == true || button.IsMouseOver;
        button.MouseEnter += (_, _) => Live();
        button.MouseLeave += (_, _) => Live();
        void Chosen(object sender, RoutedEventArgs e)
        {
            bool chosen = button.IsChecked == true;
            name.Visibility = chosen ? Visibility.Visible : Visibility.Collapsed;
            if (chosen) Motion.FadeIn(name);
            Live();
            FitModes();
            if (chosen && !showing) Change(state with { Mode = mode.Id }, () => Task.Run(() => ExtensionList.Ask<object>(() => { ExtensionList.ModeSource.Modes.Set(mode.Id); return null; })));
        }
        button.Checked += Chosen;
        button.Unchecked += Chosen;
        ModeButtons.Children.Add(button);
        Describe(button, $"{mode.Name} mode");
    }

    /// <summary>The chosen one takes the room the others leave.</summary>
    void FitModes()
    {
        var shown = ModeButtons.Children.OfType<RadioButton>().ToList();
        bool one = shown.Any(b => b.IsChecked == true);
        foreach (var b in shown)
            Motion.Slide(b, WidthProperty, !one ? ModesWidth / shown.Count : b.IsChecked == true ? ModesWidth - SmallMode * (shown.Count - 1) : SmallMode, IsVisible);
    }

    TextBlock Icon(string glyph, double size) => new() { Style = (Style)FindResource("Icon"), Text = glyph, FontSize = size, VerticalAlignment = VerticalAlignment.Center };

    void Describe(ButtonBase button, string name)
    {
        AutomationProperties.SetName(button, name);
        button.MouseEnter += (_, _) => ShowCaption();
        button.MouseLeave += (_, _) => ShowCaption();
        described.Add(button);
    }

    void ShowCaption() => Caption.Text = described.FirstOrDefault(b => b.IsMouseOver) switch
    {
        null => DateTime.Now.ToString(Width < 380 ? "ddd, d MMMM" : "dddd, d MMMM"),
        ToggleButton { IsChecked: var on } b and not RadioButton => $"{AutomationProperties.GetName(b)} is {(on == true ? "on" : "off")}",
        var b => AutomationProperties.GetName(b),
    };

    /// <summary>Shown at once. What Windows reports counts again when it is done.</summary>
    async void Change(ControlState wanted, Func<Task> apply)
    {
        changes++;
        Show(wanted);
        await apply();
        changes++;
    }

    internal async void Refresh(Status s)
    {
        Clock.Text = DateTime.Now.ToString("t");
        Icons.Update(s);
        ShowCaption();
        int before = changes;
        var read = await Task.Run(Controls.Read);
        if (before == changes && changes % 2 == 0) Show(read);
    }

    void Show(ControlState s)
    {
        state = known = s;
        showing = true;
        foreach (var (button, on) in new[] { (wifi, s.Wifi), (bluetooth, s.Bluetooth), (airplane, s.Airplane) })
            (button.IsEnabled, button.IsChecked) = (on is not null, on == true);
        focus.IsChecked = Settings.Current.Focus;

        foreach (var button in ModeButtons.Children.OfType<RadioButton>()) button.IsChecked = (string)button.Tag == s.Mode;
        showing = false;
        FitModes();

        Brightness.Visibility = s.Brightness is null ? Visibility.Collapsed : Visibility.Visible;
        Volume.Visibility = s.Volume is null ? Visibility.Collapsed : Visibility.Visible;
        Brightness.Value = s.Brightness ?? 0;
        Volume.Value = s.Volume ?? 0;
        ShowCaption();
    }
}
