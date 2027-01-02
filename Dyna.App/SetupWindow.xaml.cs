using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Dyna.App;

/// <summary>Checks the PC, asks what to install, and installs it. Nothing is changed before Install is clicked.</summary>
public partial class SetupWindow : CardWindow
{
    const string Issues = "https://github.com/Shashwat-Gupta57/Dyna/issues/new";

    readonly CancellationTokenSource skip = new();
    readonly HashSet<string> off = [];
    bool stanex; // only if wanted: it plays at every power-on
    bool helper, snipper, button = true, desktop, autostart = true, busy, installed;
    /// <summary>Those the extension is wanted for. Only browsers of the Chromium family take it yet.</summary>
    readonly List<InstalledBrowser> browsers = [.. Browsers.Find().Where(b => b.Family == BrowserFamily.Chromium)];

    protected override StackPanel Cards => Sections;

    /// <summary>How it ended: installed, or running from where it is. Closing the window is neither.</summary>
    public bool Installed => installed;
    bool screenTime = true;
    int glance = 15;
    int fanAlert;
    BarsLook bars = BarsLook.Beat;
    bool whatsApp; // only if wanted: it takes memory all the time
    public bool RunHere { get; private set; }

    internal SetupWindow()
    {
        InitializeComponent();
        Frameless.Apply(this);
        Motion.Appear(this);
        SmoothScroll.Apply(Page);
        MaxHeight = SystemParameters.WorkArea.Height;
        // Copying and installing must not be left halfway. The download can be skipped.
        Closing += (_, e) => e.Cancel = busy;

        Section($"This PC: {PcCheck.Model}");
        var pc = card;
        pc.Children.Add(new TextBlock { Text = "Checking what works here…", Foreground = Brush("Muted"), Margin = new(14, 12, 14, 12) });

        Section("Extensions");
        var extensions = ExtensionList.All.Where(e => e.WhyNot is null).ToList();
        foreach (var e in extensions)
            Row(e.Name, "Made for this PC.", Switch(e.Name, true, on => { if (on) off.Remove(e.Name); else off.Add(e.Name); }));
        foreach (var e in ExtensionList.All.Where(PowerSetup.IsWanted))
        {
            helper = true;
            Row(e.Name, "Made for this PC. Windows asks you once for permission.", Switch(e.Name, true, on => helper = on));
        }
        if (extensions.Count > 1)
            Choice("System modes from", [.. extensions.Select(m => (m.Name, m.Name))], extensions[0].Name, v => Settings.Current.ModesFrom = v);
        if (SnipperSetup.IsInstalled) Row("Snipper", "Screenshots and screen recording.", new TextBlock { Text = "Already installed", Foreground = Brush("Muted") });
        else OfferSnipper();
        if (StanexSetup.IsInstalled) Row("Stanex", "Your desktop builds itself after a power-on.", new TextBlock { Text = "Already installed", Foreground = Brush("Muted") });
        else Row("Also install Stanex", "After each power-on, from shutdown or hibernation, your desktop builds itself: eight cursors drag, wipe and type it together. From its GitHub page.", Switch("Also install Stanex", false, on => stanex = on));

        // An audio island for every tab. Browsers let only their user add an extension, so a short guide follows the setup for each.
        if (browsers.Count > 0)
        {
            Section("Browser extension");
            foreach (var b in browsers.ToList())
                Row(b.Name, "An audio island for every tab that plays something. After the setup, a short guide shows the last step in the browser.", Switch($"Browser extension for {b.Name}", true, on => { if (on) browsers.Add(b); else browsers.Remove(b); }));
        }

        Section("Visualiser");
        BarsChoice(bars, v => bars = v);

        Section("Sleep");
        Row("Power and sleep buttons", "Your chosen animation comes before the PC sleeps, also when you press them. Windows asks you once for permission, for a small helper. Windows has the buttons back whenever Dyna isn't running.", Switch("Animation also for the power and sleep buttons", true, on => button = on));

        Section("WhatsApp");
        Row("Keep WhatsApp Web running", WebWhatsApp.Explanation + " It takes about 400 MB all the time. The WhatsApp app for Windows can only receive calls in Dyna; making calls needs WhatsApp Web.", Switch("Keep WhatsApp Web running in the background", false, on => whatsApp = on));

        if (ExtensionList.Heat is not null)
        {
            Section("Fans");
            Fans(fanAlert, v => fanAlert = v);
        }

        Devices.Start(); // for the phones among them
        PhoneCard();

        Section("Options");
        Row("Start with Windows", null, Switch("Start with Windows", autostart, on => autostart = on));
        Row("Screen time", "Counts how long each app and window is in front. No screenshots, and only on this PC.", Switch("Screen time", true, on => screenTime = on));
        Glances(glance, v => glance = v);
        Row("Desktop shortcut", null, Switch("Desktop shortcut", desktop, on => desktop = on));

        Loaded += async (_, _) => ShowFeatures(pc, await PcCheck.Run());
    }

    async void OfferSnipper()
    {
        var note = new TextBlock { Text = "Looking for it…", Foreground = Brush("Muted") };
        var box = Switch("Also install Snipper", false, on => snipper = on);
        box.IsEnabled = false;
        Row("Also install Snipper", "Screenshots and screen recording, from its GitHub page.", note, box);
        box.Margin = new(10, 0, 0, 0);
        var (release, problem) = await SnipperSetup.Find(skip.Token);
        note.Text = release is null ? problem : $"{release.Size / 1_000_000} MB";
        (note.MaxWidth, note.TextWrapping) = (220, TextWrapping.Wrap);
        box.IsEnabled = box.IsChecked == true || release is not null;
        box.IsChecked = release is not null;
    }

    void ShowFeatures(StackPanel pc, List<Feature> features)
    {
        pc.Children.Clear();
        var grid = new UniformGrid { Columns = 3, Margin = new(14, 10, 14, 8) };
        foreach (var f in features)
        {
            var mark = new TextBlock { Style = (Style)FindResource("Icon"), FontSize = 12, Text = f.Problem is null ? "\uE73E" : "\uE738", Foreground = Brush(f.Problem is null ? "Accent" : "Muted"), VerticalAlignment = VerticalAlignment.Center };
            var name = new TextBlock { Text = f.Name, Margin = new(8, 0, 0, 0) };
            AutomationProperties.SetName(name, f.Problem is null ? $"{f.Name}: works" : $"{f.Name}: {f.Problem}");
            grid.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 5, 0, 5), Children = { mark, name } });
        }
        pc.Children.Add(grid);

        var missing = features.Where(f => f.Problem is not null).ToList();
        if (missing.Count == 0) return;
        card = pc;
        foreach (var f in missing) Row(f.Name, f.Problem);
        var ask = new Button { Content = "Ask the developer", Style = (Style)FindResource("Tinted") };
        AutomationProperties.SetName(ask, "Ask the developer");
        ask.Click += (_, _) => Ask(PcCheck.Request(features));
        Row("Missing something?", "Opens a request on GitHub with your PC's model and this list. You can read it before you send it. It is also copied.", ask);
    }

    static void Ask(string request)
    {
        try { Clipboard.SetText(request); }
        catch (ExternalException) { } // in use by another app; the page has it too
        try { Process.Start(new ProcessStartInfo($"{Issues}?title={Uri.EscapeDataString("Support for " + PcCheck.Model)}&body={Uri.EscapeDataString(request)}") { UseShellExecute = true })?.Dispose(); }
        catch (Win32Exception) { }
    }

    void OnLater(object sender, RoutedEventArgs e)
    {
        if (busy)
        {
            skip.Cancel(); // the Snipper download
            LaterButton.IsEnabled = false;
            return;
        }
        RunHere = !installed;
        Close();
    }

    async void OnInstall(object sender, RoutedEventArgs e)
    {
        if (installed) { Close(); return; } // "Finish", after a problem with Snipper was read
        busy = true;
        InstallButton.IsEnabled = LaterButton.IsEnabled = Sections.IsEnabled = false;
        Progress.Text = "Installing Dyna…";
        var s = Settings.Current;
        s.ExtensionsOff = [.. off];
        s.ScreenTime = screenTime;
        s.GlanceMinutes = glance;
        s.Bars = bars;
        (s.WhatsAppBackground, s.WhatsAppAsked) = (whatsApp, true);
        (s.FanAlert, s.FansAsked) = (fanAlert, ExtensionList.Heat is not null);
        (s.Browser, s.BrowsersAdded, s.BrowserAdded, s.BrowsersWanted) = (browsers.Count > 0, [], false, [.. browsers.Select(b => b.Exe)]);
        try
        {
            s.Save();
            await Task.Run(() => Installer.Copy());
            Installer.Finish(firstTime: true, desktop, autostart);
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or COMException)
        {
            busy = false;
            InstallButton.IsEnabled = LaterButton.IsEnabled = Sections.IsEnabled = true;
            Progress.Text = $"Dyna could not be installed: {x.Message}";
            return;
        }
        installed = true;
        if (helper || button)
        {
            Progress.Text = "Waiting for your permission…";
            // Without it, Windows' modes are used, the buttons go straight to sleep, and the settings offer both again.
            await (helper && button ? PowerSetup.InstallBoth() : helper ? PowerSetup.Install() : PowerSetup.InstallButton());
            if (button)
            {
                s.SleepByButton = PowerButton.IsInstalled;
                s.Save();
            }
        }
        string? problem = null;
        if (snipper)
        {
            (LaterButton.Content, LaterButton.IsEnabled) = ("Skip Snipper", true);
            AutomationProperties.SetName(LaterButton, "Skip Snipper");
            var progress = new Progress<string>(p =>
            {
                Progress.Text = $"Snipper: {p}";
                if (p.StartsWith("Installing")) LaterButton.IsEnabled = false;
            });
            problem = await SnipperSetup.Install(progress, desktop, autostart, skip.Token);
        }
        if (stanex && !skip.IsCancellationRequested && problem is null)
        {
            var progress = new Progress<string>(p => Progress.Text = $"Stanex: {p}");
            if (await StanexSetup.Install(progress, skip.Token) is { } missed) problem = $"Stanex: {missed}";
        }
        busy = false;
        if (problem is null || skip.IsCancellationRequested) { Close(); return; }
        Progress.Text = problem.StartsWith("Stanex") ? $"Dyna is installed, but not Stanex. {problem[8..]} You can try again in Dyna's settings." : $"Dyna is installed, but Snipper is not. {problem} You can try again in Dyna's settings.";
        LaterButton.Visibility = Visibility.Collapsed;
        (InstallButton.Content, InstallButton.IsEnabled) = ("Finish", true);
        AutomationProperties.SetName(InstallButton, "Finish");
    }
}
