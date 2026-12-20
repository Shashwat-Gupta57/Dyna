using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Dyna.App;

public partial class App : Application
{
    const string OpenEvent = @"Local\Dyna.Settings", QuitEvent = @"Local\Dyna.Quit";
    EventWaitHandle? openSignal, quitSignal;
    SetupWindow? setup;
    SettingsWindow? settings;
    Forms.NotifyIcon? tray;
    readonly EdgeTrigger edge = new(), hover = new();
    readonly Presence presence = new();
    Player player = null!;
    Media? media;
    Inbox inbox = null!;
    readonly Queue<Notice> notices = new();
    Announcer announcer = null!;
    Status status;
    IslandWindow? island;
    Stay? stay, details, reading; // for the time, Wi-Fi and battery; for the music being open; for a notification
    bool leaving, quiet, introduced, panel;
    bool hello; // shows itself once: just installed, or a device has connected
    Arrival? arrival;
    long arrivalEnds;
    bool musicHidden; // until it stops, or is asked for in the control panel
    long opened, nextRead, nextCheck;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        int after = Array.IndexOf(e.Args, Installer.AfterArgument);
        if (after >= 0 && after + 1 < e.Args.Length) Installer.WaitForExit(int.Parse(e.Args[after + 1]));
        // Started with Windows from where it is, it has been told before not to install.
        bool install = Installer.NeedsInstall && !e.Args.Contains(Autostart.Argument);
        var installedVersion = install ? Installer.InstalledVersion : null;
        if (installedVersion >= Installer.Current)
        {
            // A downloaded exe opened again: the installed one does the work.
            AllowSetForegroundWindow(-1);
            Installer.StartInstalled();
            Shutdown();
            return;
        }
        openSignal = new EventWaitHandle(false, EventResetMode.AutoReset, OpenEvent, out bool first);
        if (!first && install)
        {
            openSignal.Dispose();
            if (!CloseRunning())
            {
                MessageBox.Show("Dyna is already running. Exit it from its icon in the notification area, then open this again.", "Dyna", MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown();
                return;
            }
            openSignal = new EventWaitHandle(false, EventResetMode.AutoReset, OpenEvent, out first);
        }
        if (!first)
        {
            // Opened again: the running copy shows its settings, and may come to the front.
            AllowSetForegroundWindow(-1);
            openSignal.Set();
            Shutdown();
            return;
        }
        // Drawn by the processor: a graphics driver costs over 100 MB, and the island is small.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        // Windows slows down programs without a visible window, and the mouse should be answered at once.
        var throttling = new Throttling(1, 0x1 | 0x4 /* execution speed, timer resolution */, 0 /* none of them */);
        SetProcessInformation(GetCurrentProcess(), 4 /* ProcessPowerThrottling */, ref throttling, Marshal.SizeOf<Throttling>());

        quitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEvent);
        ThreadPool.RegisterWaitForSingleObject(quitSignal, (_, _) => Dispatcher.BeginInvoke(Shutdown), null, -1, false);
        ThreadPool.RegisterWaitForSingleObject(openSignal, (_, _) => Dispatcher.BeginInvoke(OpenSettings), null, -1, false);
        ExtensionList.Load();
        if (!install) Begin(e.Args);
        else if (installedVersion is null) OpenSetup(e.Args);
        else Replace();
    }

    void OpenSetup(string[] arguments)
    {
        setup = new SetupWindow();
        setup.Closed += (_, _) =>
        {
            var done = setup;
            setup = null;
            if (done.RunHere) Begin(arguments);
            else
            {
                if (done.Installed) Installer.StartInstalled(Installer.InstalledArgument);
                Shutdown();
            }
        };
        setup.Show();
        setup.Activate();
    }

    /// <summary>This is a newer download. Settings and links stay as they are.</summary>
    async void Replace()
    {
        try
        {
            await Task.Run(Installer.Copy);
            Installer.Finish(firstTime: false, desktop: false, autostart: null);
            Installer.StartInstalled(Installer.InstalledArgument);
            Shutdown();
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or COMException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show($"Dyna could not be updated: {x.Message}\n\nYour current version still works.", "Dyna", MessageBoxButton.OK, MessageBoxImage.Error);
            // Told not to try again by itself, or it would download and fail forever.
            try { Installer.StartInstalled(Autostart.Argument, Installer.FailedArgument); }
            catch (System.ComponentModel.Win32Exception) { } // the message has been shown
            Shutdown();
        }
    }

    /// <summary>Asks the running copy to quit. Versions before 0.8 can't be asked.</summary>
    static bool CloseRunning()
    {
        for (int i = 0; i < 60; i++)
        {
            if (!EventWaitHandle.TryOpenExisting(OpenEvent, out var open)) return true;
            open.Dispose();
            if (EventWaitHandle.TryOpenExisting(QuitEvent, out var quit))
                using (quit) quit.Set();
            else if (i > 12) return false;
            Thread.Sleep(250);
        }
        return false;
    }

    void Begin(string[] arguments)
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Settings", null, (_, _) => OpenSettings());
        menu.Items.Add("Exit", null, (_, _) => Shutdown());
        tray = new Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Text = "Dyna", ContextMenuStrip = menu, Visible = true,
        };
        tray.MouseClick += (_, x) => { if (x.Button == Forms.MouseButtons.Left) OpenSettings(); };

        status = Status.Read();
        announcer = new(status);
        Status.Watch(Refresh);
        player = new(m => Dispatcher.BeginInvoke(() =>
        {
            media = m;
            if (m is not null) island?.Update(m);
        }));
        player.Start();
        inbox = new(n => Dispatcher.BeginInvoke(() => notices.Enqueue(n)));
        inbox.TurnOn(Settings.Current.TakeNotifications);
        AppDomain.CurrentDomain.UnhandledException += (_, _) => inbox.Stop();
        // Loads and compiles what the first opening needs.
        _ = Dispatcher.BeginInvoke(() =>
        {
            var first = new IslandWindow(Desktop.MonitorAt((0, 0)), status, null, null, View.Media, announcing: false);
            first.ControlPanel.Refresh(status);
            first.Close();
        }, DispatcherPriority.ApplicationIdle);
        Devices.Changed += () => { if (!leaving) island?.UpdateDevices(status); };
        Devices.Arrived += d => (arrival, arrivalEnds, hello) = (new(d.Glyph, d.Name), Environment.TickCount64 + 3200, true);
        Devices.Start();
        Autostart.Refresh();
        Settings.Changed += () =>
        {
            inbox.TurnOn(Settings.Current.TakeNotifications);
            if (!leaving) island?.ApplySettings(status);
        };
        if (Installer.IsInstalledCopy)
        {
            // So that both are right after an update.
            try { Installer.Register(); }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { } // tried again at the next start
            Updater.Start(automatic: !arguments.Contains(Installer.FailedArgument));
        }
        if (arguments.Contains(Installer.InstalledArgument)) hello = true;
        else if (!arguments.Contains(Autostart.Argument)) OpenSettings();

        // A timer, because a mouse hook would delay every movement of the mouse, and a window at the edge would take clicks meant for others.
        var timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(60) };
        timer.Tick += (_, _) => Tick(Environment.TickCount64);
        timer.Start();
    }

    void OpenSettings()
    {
        if (setup is not null) { setup.Activate(); return; }
        if (tray is null) return; // still being replaced
        if (settings is null)
        {
            settings = new SettingsWindow();
            settings.QuitClicked += Shutdown;
            settings.Closed += (_, _) => settings = null;
        }
        settings.Show();
        settings.Activate();
    }

    /// <summary>Reading can take a while, so it happens on another thread.</summary>
    void Refresh() => Task.Run(() =>
    {
        var read = Status.Read();
        Dispatcher.BeginInvoke(() =>
        {
            status = read;
            island?.Update(read);
        });
    });

    void Tick(long now)
    {
        var mouse = Desktop.Mouse();
        bool mouseOn = island?.Contains(mouse) == true || Mouse.Captured is not null; // a level may be dragged past its end
        bool news = announcer.IsNews(status, now) | hello;
        hello = false;
        if (news && announcer.ChargerCame) (arrival, arrivalEnds) = (Arrival.Power, now + 4000); // then the island leaves
        if (now >= arrivalEnds || arrival is { Charger: true } && !status.PluggedIn) arrival = null;
        var monitor = Desktop.MonitorAt(mouse);
        // Also while it is open, or the time from before would count the next time.
        bool asked = edge.ShouldOpen(monitor.IsAtEdge(mouse) && !Desktop.MouseButtonDown, now);
        bool rested = hover.ShouldOpen(mouseOn && !Desktop.MouseButtonDown, now);
        if (now >= nextCheck)
        {
            nextCheck = now + 1000;
            quiet = Desktop.DoNotDisturb;
            player.Poll();
        }
        bool music = presence.IsHere(media is not null, media is { Playing: true }, mouseOn, now);
        if (!music) introduced = musicHidden = false;
        music &= !musicHidden;

        inbox.Tick(now);

        if (island is null)
        {
            // Windows has already decided that a notification may be shown now.
            if (notices.Count > 0) Open(Desktop.MonitorAt((0, 0)), View.Notice, announcing: true, now);
            else if ((asked || news || music && media is not null) && !Desktop.DoNotDisturb)
                Open(asked ? monitor : Desktop.MonitorAt((0, 0)), asked || news ? View.Status : View.Media, announcing: !asked, now);
            // Nothing of Dyna is on screen, and no game or presentation is running.
            else if (Updater.IsReady && settings is null && !quiet) Updater.Install();
            return;
        }
        if (leaving) return;

        if (reading?.ShouldLeave(mouseOn, now) == true) (reading, opened) = (null, now);
        if (reading is null && notices.TryDequeue(out var next))
        {
            reading = StayFor(now);
            island.ShowNext(next);
        }
        if (reading is not null)
        {
            island.SetView(View.Notice);
            return;
        }

        if (news) (stay ??= new(now, announced: true)).Announce(now);
        if (stay?.ShouldLeave(mouseOn, now) == true) (stay, panel, opened) = (null, false, now);
        if (stay is not null)
        {
            // Its icon is seen among the others before the island leaves.
            if (arrival is { Charger: false }) stay.Announce(arrivalEnds, 1800);
            island.SetArrival(arrival);
            if (panel && island.View != View.Panel) nextRead = now;
            island.ControlPanel.HasMusic = media is not null;
            island.SetView(panel ? View.Panel : View.Status);
            RefreshEverySecond(now);
            return;
        }
        // Monitors may be rearranged while it is open.
        var place = island.Monitor;
        if (!music || quiet || Desktop.MonitorAt((place.CentreX, place.Bounds.Top)) != place)
        {
            Leave(island);
            return;
        }
        if (!introduced && now - opened >= 700)
        {
            introduced = true;
            details = new(now, announced: true);
        }
        else if (rested) details ??= new(now, announced: false);
        if (details?.ShouldLeave(mouseOn, now) == true) details = null;
        island.SetView(View.Media, open: details is not null);
        if (details is null) return;
        island.ShowPosition();
        RefreshEverySecond(now);
    }

    /// <summary>Windows doesn't tell when the signal gets weaker, or that a minute has passed.</summary>
    void RefreshEverySecond(long now)
    {
        if (now < nextRead) return;
        nextRead = now + 1000;
        Refresh();
    }

    /// <summary>Shorter while others are waiting.</summary>
    Stay StayFor(long now)
    {
        var stay = new Stay(now, announced: false);
        stay.Announce(now, notices.Count > 0 ? 3000 : 6000);
        return stay;
    }

    void Open(Desktop.Monitor monitor, View view, bool announcing, long now)
    {
        var notice = view == View.Notice ? notices.Dequeue() : null;
        island = new IslandWindow(monitor, status, media, notice, view, announcing);
        island.Clicked += () =>
        {
            if (island.View == View.Status) panel = stay is not null;
            else if (island.View != View.Notice) return;
            // A click opens it, another one puts it away.
            else if (island.IsNoticeOpen) (reading, opened) = (null, Environment.TickCount64);
            else
            {
                island.OpenNotice();
                reading?.Announce(Environment.TickCount64, 6000);
            }
        };
        island.Dismissed += n =>
        {
            (reading, opened) = (null, Environment.TickCount64);
            Task.Run(() => Inbox.Dismiss(n));
        };
        island.HideClicked += (_, _) => (musicHidden, details) = (true, null);
        island.ControlPanel.MusicWanted += () =>
        {
            presence.Bring(Environment.TickCount64);
            (musicHidden, introduced, stay, panel, details) = (false, true, null, false, new(Environment.TickCount64, announced: true));
        };
        island.ControlPanel.SettingsWanted += OpenSettings;
        island.SetArrival(arrival);
        if (view == View.Status) island.ControlPanel.Refresh(status); // ready before it is clicked
        island.ControlPanel.Done += () => (stay, panel) = (null, false);
        reading = notice is null ? null : StayFor(now);
        stay = view == View.Status ? new(now, announcing) : null;
        (details, panel) = (null, false);
        (opened, nextRead) = (now, now);
        island.Show();
    }

    async void Leave(IslandWindow window)
    {
        leaving = true;
        await window.Leave();
        island = null;
        leaving = false;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        inbox?.Stop();
        tray?.Dispose(); // otherwise the icon lingers until hovered
        base.OnExit(e);
    }

    record struct Throttling(uint Version, uint Control, uint State);

    [DllImport("user32")] static extern bool AllowSetForegroundWindow(int process);
    [DllImport("kernel32")] static extern nint GetCurrentProcess();
    [DllImport("kernel32")] static extern bool SetProcessInformation(nint process, int kind, ref Throttling value, int size);
}
