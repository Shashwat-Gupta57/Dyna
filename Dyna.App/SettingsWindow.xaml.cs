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

    public event Action? QuitClicked;

    public SettingsWindow()
    {
        InitializeComponent();
        Frameless.Apply(this, BackButton);
        Motion.Appear(this);
        ClickedAway.Watch(this, Close);
        MaxHeight = SystemParameters.WorkArea.Height;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        var s = Settings.Current;

        Section("Island");
        Choice("Battery", [("Icon", false), ("Icon and %", true)], s.BatteryPercent, v => s.BatteryPercent = v);
        Row("Lightning while charging", "The battery is green then in any case.", Switch("Lightning while charging", s.ChargingBolt, v => s.ChargingBolt = v));
        Row("Song name in the small island", "Without it, the island is half as long.", Switch("Song name in the small island", s.SongName, v => s.SongName = v));

        Section("Notifications");
        Row("Show notifications in Dyna", "When off, Windows shows its own boxes again.", Switch("Show notifications in Dyna", s.TakeNotifications, v => s.TakeNotifications = v));

        Section("Control panel, from top to bottom");
        var order = card;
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
            foreach (var e in ExtensionList.All)
            {
                var on = Switch(e.Name, e.IsOn, v =>
                {
                    if (v) s.ExtensionsOff.Remove(e.Name); else s.ExtensionsOff.Add(e.Name);
                    Dispatcher.BeginInvoke(() => { ShowExtensions(extensions); ShowOrder(); }); // after it has been saved
                });
                on.IsEnabled = e.WhyNot is null;
                Row(e.Version is null ? e.Name : $"{e.Name} {e.Version}", e.WhyNot is null ? "Works on this PC." : $"Not for this PC: {e.WhyNot}.", on);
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

        void ShowOrder()
        {
            card = order;
            card.Children.Clear();
            foreach (var part in s.Order)
            {
                var (name, note) = part switch
                {
                    Dyna.App.Section.Clock => ("Clock, sleep and settings", "Always shown."),
                    Dyna.App.Section.Levels => ("Brightness and volume", null),
                    Dyna.App.Section.Modes => ("System mode", (string?)$"From {ExtensionList.ModeSource.Name}."),
                    _ => ("Wi-Fi, Bluetooth and airplane mode", (string?)null),
                };
                int at = s.Order.IndexOf(part);
                var controls = new List<FrameworkElement> { Mover("\uE70E", $"Move up: {name}", at - 1), Mover("\uE70D", $"Move down: {name}", at + 1) };
                var shown = Switch($"Show: {name}", !s.Hidden.Contains(part), on => { if (on) s.Hidden.Remove(part); else s.Hidden.Add(part); });
                shown.Margin = new(8, 0, 0, 0);
                if (part == Dyna.App.Section.Clock) shown.Visibility = Visibility.Hidden; // keeps its room
                Row(name, note, [.. controls, shown]);

                Button Mover(string icon, string label, int to)
                {
                    var button = new Button { Style = (Style)FindResource("Tool"), Width = 34, Height = 34, IsEnabled = to >= 0 && to < s.Order.Count, Content = new TextBlock { Style = (Style)FindResource("Icon"), FontSize = 12, Text = icon } };
                    AutomationProperties.SetName(button, label);
                    button.Click += (_, _) =>
                    {
                        s.Order.Remove(part);
                        s.Order.Insert(to, part);
                        s.Save();
                        ShowOrder();
                    };
                    return button;
                }
            }
        }
    }

    void OnBack(object sender, RoutedEventArgs e) => Close();
}
