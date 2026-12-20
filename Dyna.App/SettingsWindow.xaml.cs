using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>Every change is saved and applied as it is made. Closes when another app is clicked.</summary>
public partial class SettingsWindow : CardWindow
{
    protected override StackPanel Cards => Sections;
    protected override void Changed() => Settings.Current.Save();

    public event Action? QuitClicked, BrowserClicked;

    public SettingsWindow()
    {
        InitializeComponent();
        Frameless.Apply(this, BackButton);
        Motion.Appear(this);
        SmoothScroll.Apply(Page);
        ClickedAway.Watch(this, Close);
        MaxHeight = SystemParameters.WorkArea.Height;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        var s = Settings.Current;

        Section("Island");
        Pictures("Battery", s.BatteryLook, v => s.BatteryLook = v, look =>
        {
            var battery = new StatusIcons { BatteryOnly = true, Look = look, LayoutTransform = new ScaleTransform(1.35, 1.35) };
            battery.Update(new(Status.Read().Battery ?? 70, false, null));
            return battery;
        }, 34);
        Row("Percentage next to the battery", null, Switch("Percentage next to the battery", s.BatteryPercent, v => s.BatteryPercent = v));
        Row("Lightning while charging", "The battery is green then in any case.", Switch("Lightning while charging", s.ChargingBolt, v => s.ChargingBolt = v));
        Row("Song name in the sleek audio island", "Without it, the island is half as long.", Switch("Song name in the sleek audio island", s.SongName, v => s.SongName = v));

        Row("Mute button pauses the music", "What was playing goes on when you press it again, but not when you turn the volume up.", Switch("Mute button pauses the music", s.MutePauses, v => s.MutePauses = v));

        Section("Notifications");
        Row("Show notifications in Dyna", "When off, Windows shows its own boxes again.", Switch("Show notifications in Dyna", s.TakeNotifications, v => s.TakeNotifications = v));

        PhoneCard();

        Section("Bluetooth devices");
        var devices = card;
        string? choosing = null; // the device whose choices are open
        ShowDevices();
        Devices.Changed += ShowDevices;
        Closed += (_, _) => Devices.Changed -= ShowDevices;

        Section("Status island, expanded");
        var order = new StackPanel();
        Pictures("Design", s.PanelLook, v =>
        {
            s.PanelLook = v;
            Dispatcher.BeginInvoke(() => ShowOrder());
        }, look =>
        {
            var panel = new ControlPanel(look);
            panel.Refresh(Status.Read());
            return new Border { Background = Brushes.Black, CornerRadius = new(30), Child = panel, LayoutTransform = new ScaleTransform(0.42, 0.42) };
        }, 134);
        card.Children.Add(order);
        ShowOrder();

        Section("Extensions");
        ShowExtensions(card);

        Section("General");
        Row("Start with Windows", null, Switch("Start with Windows", Autostart.Enabled, v => Autostart.Enabled = v));

        Section("About");
        if (Installer.IsInstalledCopy) ShowUpdates();
        else Row($"Version {Installer.Current}", "Updates need Dyna to be installed: open its file again and choose Install.");
        var quit = new Button { Content = "Quit Dyna", Style = (Style)FindResource("Destructive"), Margin = new(10, 0, 0, 0) };
        AutomationProperties.SetName(quit, "Quit Dyna");
        quit.Click += (_, _) => QuitClicked?.Invoke();
        Row("Dyna runs in the background", null, quit);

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

        void ShowExtensions(StackPanel extensions)
        {
            card = extensions;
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
                            ShowExtensions(extensions);
                            ShowOrder();
                        }
                    };
                    Row(e.Name, "Its system modes need your permission once, for a small helper.", answer, allow);
                    continue;
                }
                var on = Switch(e.Name, e.IsOn, v =>
                {
                    if (v) s.ExtensionsOff.Remove(e.Name); else s.ExtensionsOff.Add(e.Name);
                    Dispatcher.BeginInvoke(() => { ShowExtensions(extensions); ShowOrder(); }); // after it has been saved
                });
                on.IsEnabled = e.WhyNot is null;
                Row(e.Version is null ? e.Name : $"{e.Name} {e.Version}", e.WhyNot is null ? "Works on this PC." : $"Not for this PC: {e.WhyNot}.", on);
            }
            if (BrowserSetup.Chrome is not null && Installer.IsInstalledCopy)
            {
                var add = new Button { Content = s.BrowserAdded ? "Added" : "Add to Chrome", Style = (Style)FindResource(s.BrowserAdded ? "Plain" : "Tinted") };
                AutomationProperties.SetName(add, s.BrowserAdded ? "Chrome, added. Show how again" : "Add to Chrome");
                add.Click += (_, _) => { BrowserClicked?.Invoke(); Close(); };
                Row("Chrome", "An audio island for every tab that plays something.", add);
            }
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
                    if (problem is null) ShowExtensions(extensions);
                    else (status.Text, get.IsEnabled) = (problem, true);
                };
                Row("Snipper", "Screenshots and screen recording.", status, get);
            }
            // Only a question when there is more than one answer.
            var sources = ExtensionList.ModeSources.ToList();
            if (sources.Count > 1)
                Choice("System modes from", [.. sources.Select(m => (m.Name, m.Name))], ExtensionList.ModeSource.Name, v => { s.ModesFrom = v; Dispatcher.BeginInvoke(ShowOrder); });
        }

        // Anew when the system modes come from elsewhere.
        void ShowOrder()
        {
            order.Children.Clear();
            order.Children.Add(new TextBlock { Text = "Drag the parts into the order you like. What is switched off isn't shown in the panel.", FontSize = 11.5, Foreground = Brush("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new(14, 9, 14, 0) });
            order.Children.Add(new PanelEditor(Switch) { Margin = new(0, 10, 0, 14) });
        }
    }

    void OnBack(object sender, RoutedEventArgs e) => Close();
}
