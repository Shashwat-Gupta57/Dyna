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
    bool isEnding; // Windows is
    SetupWindow? setup;
    SettingsWindow? settings;
    BrowserWindow? guide;
    readonly Queue<string> oldExtensions = new(); // browsers whose extension has to be reloaded
    readonly HashSet<string> remindedOf = new(StringComparer.OrdinalIgnoreCase);
    TimeMachineWindow? machine;
    Forms.NotifyIcon? tray;
    readonly EdgeTrigger edge = new(), hover = new();
    readonly AudioSources audio = new();
    PowerButton powerButton = null!;
    Player player = null!;
    string? expanded; // the source of the expanded audio island
    string? lastOver; // the key of the island the mouse was on
    (int, int) lastMouse;
    bool slid;
    string? place; // where the status is: its own island, or the audio island it was opened from
    readonly MutePause mute = new();
    readonly Phone.DragWatch drag = new();
    readonly Phone.Sharing sharing = new(Phone.Phones.Known, Phone.Phones.Send);
    readonly ICalls[] calls = [new CallWindows(), new CallWindows(app: CallApp.Telegram), WebCalls.Instance];
    /// <summary>Of the app whose call there is now.</summary>
    ICalls? Calling => calls.FirstOrDefault(c => c.Current is not null);
    Stay? callOpen; // its buttons, while talking
    bool callOutputs;
    bool callAsks;
    CallScreen? callScreen; // a video over the whole screen
    readonly SensorWatch sensors = new();
    readonly SensorLog sensorLog = new();
    List<SensorUse> used = []; // what the sensor island says
    Stay? sensed; // for the sensor island
    bool sensorsOpen;
    Stay? recentOpen; // the bell's notification island
    Stay? callsOpen; // the phone's recent calls island
    readonly CallHistory history = CallHistory.Load();
    List<Notice> recent = [];
    readonly List<Live<Notice>> notices = [];
    readonly List<Live<Arrival>> arrivals = [];
    Inbox inbox = null!;
    readonly Queue<Notice> waiting = new(); // notifications there is no room for yet
    readonly Copies copies = new();
    readonly HeatWatch heat = new();
    bool bare; // only the desktop is seen
    bool kept; // the status island is out only because the settings keep it there, and nothing else is
    int minute;
    long nextStatus;

    void Arrive(Notice notice)
    {
        if (Settings.Current.IsMuted(notice)) return;
        bool mayBeWhatsApp = notice.App.Contains("WhatsApp") || Inbox.IsBrowser(notice.App);
        if (mayBeWhatsApp && copies.IsCopy(notice.AppId, notice.Title, notice.Body, Environment.TickCount64)) return;
        waiting.Enqueue(notice);
    }

    readonly ClockTimers clock = new();
    readonly Ringtone ringtone = new();
    IReadOnlyList<Countdown> countdowns = [];
    string? timerOpen;
    Stay? timerOpenStay, timerShown; // expanded; shown although not pinned
    Announcer announcer = null!;
    readonly Glance glance = new();
    Status status;
    IslandWindow? island;
    Stay? stay, details; // for the status island, and for the expanded audio island
    bool leaving, quiet, panel;
    readonly Visit visit = new(); // over a full-screen app
    bool hello; // shows itself once: just installed, or at a new place
    long opened, nextRead, nextCheck, nextLook, nextTidy = Environment.TickCount64 + 60_000;

    /// <summary>On screen for a while, in an island of its own.</summary>
    sealed class Live<T>(string key, T what, Stay stay)
    {
        public readonly string Key = key;
        public T What = what;
        public Stay Stay = stay;
        public bool Open, Pressable;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Contains(Lid.Argument))
        {
            Lid.GiveBack();
            Shutdown();
            return;
        }
        Theme.Apply();
        IslandFont.Apply();
        int after = Array.IndexOf(e.Args, Installer.AfterArgument);
        if (after >= 0 && after + 1 < e.Args.Length) Installer.WaitForExit(int.Parse(e.Args[after + 1]));
        // Started with Windows from where it is, it has been told before not to install.
        bool install = Installer.NeedsInstall && !e.Args.Contains(Autostart.Argument);
        var installedVersion = install ? Installer.InstalledVersion : null;
        if (installedVersion > Installer.Current || installedVersion == Installer.Current && Installer.IsWhole)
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
                if (done.Installed) Installer.StartInstalled([Installer.InstalledArgument, .. Settings.Current.Browser ? [BrowserSetup.Argument] : Array.Empty<string>()]);
                Shutdown();
            }
        };
        setup.Show();
        setup.Activate();
    }

    /// <summary>After a crash, or it would be gone until somebody notices. Not when it crashes at once, which would go on forever.</summary>
    void StartAgain()
    {
        if (isEnding || Environment.ProcessPath != Installer.Exe || DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime < TimeSpan.FromMinutes(1)) return;
        try { Installer.StartInstalled(Autostart.Argument); }
        catch (System.ComponentModel.Win32Exception) { } // it stays closed, as before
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
        player = new(playing => Dispatcher.BeginInvoke(() => audio.Report(playing)));
        player.Start();
        new SleepWatch(act => Dispatcher.BeginInvoke(() => Night.Begin(act switch
        {
            PowerAct.Hibernate => Controls.Hibernate,
            PowerAct.ShutDown => () => Controls.ShutDown(updates: false),
            PowerAct.UpdateAndShutDown => () => Controls.ShutDown(updates: true),
            _ => Controls.Sleep,
        })), () => Settings.Current is { SleepAnimation: true, SleepEverywhere: true } && !Motion.Off).Start();
        powerButton = new(() => Dispatcher.Invoke(() => Night.Begin(Controls.Sleep)));
        // Covers wait while the screen is off, and it comes back with the animation backwards.
        PowerButton.LidMoved += closed =>
        {
            Lid.Moved(closed);
            if (closed) Dispatcher.BeginInvoke(Night.Hurry, DispatcherPriority.Send);
        };
        Lid.Sleep = () => Dispatcher.BeginInvoke(() =>
        {
            Night.LetGo();
            Controls.Sleep();
        });
        Task.Run(Lid.GiveBack); // the PC was off since
        PowerButton.ScreenChanged += on => Dispatcher.BeginInvoke(() => { if (on) Night.ScreenOn(); else Night.ScreenOff(); });
        inbox = new(n => Dispatcher.BeginInvoke(() => Arrive(n)));
        inbox.Seen += app => Dispatcher.BeginInvoke(() =>
        {
            if (Settings.Current.NoticeApps.Contains(app)) return;
            Settings.Current.NoticeApps.Add(app);
            Settings.Current.Save();
        });
        inbox.TurnOn(Settings.Current.TakeNotifications);
        AppDomain.CurrentDomain.UnhandledException += (_, _) =>
        {
            try { inbox.Stop(); foreach (var c in calls) c.Stop(); clock.Restore(); }
            finally { StartAgain(); }
        };
        clock.FocusChanged += () => Dispatcher.BeginInvoke(() => { if (!leaving) island?.Rearrange(status); }); // islands take their Focus look
        // Loads and compiles what the first opening needs.
        _ = Dispatcher.BeginInvoke(() =>
        {
            var first = new IslandWindow(Desktop.MonitorAt((0, 0)), status, announcing: false);
            first.Show([new StatusItem(false), new AudioItem(new("", "", false), false, false), new ArrivalItem(Arrival.Power), new NoticeItem(new("", null, default, "", ""), false, [])]);
            first.ControlPanel.Refresh(status);
            first.Close();
            drag.Prepare();
            Phone.Dragged.Clean();
            IslandFont.Clean();
            Task.Run(() => Installer.CleanTemp((AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") as string ?? "").Split(Path.PathSeparator)));
        }, DispatcherPriority.ApplicationIdle);
        Devices.Changed += () => { if (!leaving) island?.Rearrange(status); };
        Devices.Start();
        SessionEnding += (_, e) => isEnding = true;
        SessionEnding += (_, e) => ScreenTime.Stop(e.ReasonSessionEnding == ReasonSessionEnding.Shutdown ? "shutdown" : "signed out");
        Autostart.Refresh();
        WebWhatsApp.Instance.Notified += (title, body) => Arrive(new("WhatsApp", RecentCallsView.LogoOf("WhatsApp"), DateTimeOffset.Now, title, body) { AppId = WebWhatsApp.AppId });
        Openings.Apply();
        Settings.Changed += () =>
        {
            Openings.Apply();
            if (WebWhatsApp.Instance.Now == WebWhatsApp.State.Failed) WebWhatsApp.Instance.Stop(); // tried again
            inbox.TurnOn(Settings.Current.TakeNotifications);
            if (!leaving) island?.Rearrange(status);
        };
        if (Installer.IsInstalledCopy)
        {
            // So that both are right after an update.
            try
            {
                Installer.Register();
                if (Settings.Current.Browser) BrowserSetup.Register();
            }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { } // tried again at the next start
            Updater.Start(automatic: !arguments.Contains(Installer.FailedArgument));
            // Those who had Dyna before it could: asked once whether they want it, as it takes memory all the time.
            if (!Settings.Current.WhatsAppAsked) _ = Dispatcher.BeginInvoke(() => new WhatsAppAsk().Show(), DispatcherPriority.ApplicationIdle);
            // And whether the fans are worth telling, on a laptop where that can be read.
            else if (!Settings.Current.FansAsked && ExtensionList.Heat is not null) _ = Dispatcher.BeginInvoke(() => new FansAsk().Show(), DispatcherPriority.ApplicationIdle);
        }
        // Once for each browser until Dyna starts again, however often it connects.
        BrowserTabs.Checked += (exe, old) => Dispatcher.BeginInvoke(() => { if (old && remindedOf.Add(exe)) oldExtensions.Enqueue(exe); });
        BrowserTabs.Found += exe => Dispatcher.BeginInvoke(() =>
        {
            if (Settings.Current.BrowsersAdded.Contains(exe, StringComparer.OrdinalIgnoreCase)) return;
            Settings.Current.BrowsersAdded.Add(exe);
            Settings.Current.Save();
        });
        if (arguments.Contains(BrowserSetup.Argument))
        {
            // Those chosen in the setup, one after the other. Without a choice, one browser straight away, otherwise the list of them.
            var chromium = Browsers.Find().Where(b => b.Family == BrowserFamily.Chromium).ToList();
            var wanted = chromium.Where(b => Settings.Current.BrowsersWanted.Contains(b.Exe, StringComparer.OrdinalIgnoreCase)).ToList();
            if (wanted.Count > 0) GuideThrough(new(wanted));
            else if (chromium is [var only]) OpenBrowserGuide(only);
            else OpenSettings("Extensions");
        }
        if (arguments.Contains(Installer.InstalledArgument)) hello = true;
        else if (!arguments.Contains(Autostart.Argument)) OpenSettings();

        // A timer, because a mouse hook would delay every movement of the mouse, and a window at the edge would take clicks meant for others.
        var timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(60) };
        timer.Tick += (_, _) => Tick(Environment.TickCount64);
        timer.Start();
    }

    void OpenSettings() => OpenSettings(null);

    void OpenSettings(string? page)
    {
        if (setup is not null) { setup.Activate(); return; }
        if (tray is null) return; // still being replaced
        if (settings is null)
        {
            settings = new SettingsWindow(page);
            settings.QuitClicked += Shutdown;
            settings.BrowserClicked += OpenBrowserGuide;
            settings.TimeMachineWanted += (day, second) =>
            {
                machine?.Close(); // of another time
                machine = new(day, second);
                machine.Closed += (sender, _) => { if (machine == sender) machine = null; };
                machine.BackWanted += () => OpenSettings("Screen time");
                machine.Show();
                machine.Activate();
            };
            settings.PlaceChosen += () => hello = true; // shows itself there
            settings.Closed += (_, _) => (settings, nextTidy) = (null, Environment.TickCount64 + 5000);
        }
        settings.Show();
        settings.Activate();
    }

    void GuideThrough(Queue<InstalledBrowser> browsers)
    {
        if (!browsers.TryDequeue(out var next)) return;
        OpenBrowserGuide(next);
        if (guide is { } open) open.Closed += (_, _) => Dispatcher.BeginInvoke(() => GuideThrough(browsers));
    }

    /// <summary>Browsers read an extension that lies on the disk only when they start, or when the user reloads it.</summary>
    void RemindToReload(string exe)
    {
        var browser = Browsers.Find().Find(b => b.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase)) ?? new(Path.GetFileNameWithoutExtension(exe), exe, BrowserFamily.Chromium);
        guide = new BrowserWindow(browser, reload: true) { ShowActivated = false }; // comes by itself, so it takes no typing away
        guide.Closed += (sender, _) => { if (guide == sender) guide = null; };
        guide.Show();
    }

    void OpenBrowserGuide(InstalledBrowser browser)
    {
        Settings.Current.Browser = true;
        Settings.Current.Save();
        try { BrowserSetup.Register(); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show($"The extension could not be prepared: {x.Message}", "Dyna", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        guide?.Close(); // for another browser
        guide = new BrowserWindow(browser);
        guide.Closed += (sender, _) => { if (guide == sender) guide = null; };
        guide.Show();
        guide.Activate();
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

    /// <summary>Gives memory back that nothing uses any more. By itself .NET keeps it for later: after the settings were open, 88 MB instead of 47.</summary>
    static void Tidy()
    {
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        WebWhatsApp.Instance.Tidy();
    }

    void Tick(long now)
    {
        WebWhatsApp.Instance.Tick(now);
        var mouse = Desktop.Mouse();
        var monitor = Desktop.MonitorAt(mouse);
        var over = Mouse.Captured is not null ? lastOver : leaving ? null : island?.KeyAt(mouse); // a level may be dragged past its end
        bool atEdge = over is null && (island is null || kept || monitor == island.Monitor) && Place.Chosen.IsAsked(monitor.Bounds, mouse);
        // Also while it is open, or the time from before would count the next time.
        bool asked = edge.ShouldOpen(atEdge && !Desktop.MouseButtonDown, now);
        // In the one island its parts move, and one that comes under a mouse that rests wasn't pointed at.
        if (mouse != lastMouse) slid = false;
        else if (Settings.Current.OneIsland && over != lastOver) slid = true;
        bool rested = hover.ShouldOpen(over is not null && over == lastOver && !slid && !Desktop.MouseButtonDown, now);
        (lastOver, lastMouse) = (over, mouse);
        if (visit.Tick(asked && quiet && Settings.Current.OverFullScreen && Desktop.LetsIslandsIn, asked, over is not null || atEdge, now))
        {
            quiet = Desktop.DoNotDisturb;
            if (quiet) CloseStatus();
        }
        else if (visit.Is) quiet = false;
        // There, what is open stays open while the mouse is anywhere on it.
        bool On(string? key) => over is not null && (over == key || Settings.Current.OneIsland);

        bool news = announcer.IsNews(status, now) | (hello && !leaving);
        hello &= leaving;
        if (news && announcer.ChargerCame)
        {
            news = false;
            Arrive(Arrival.Power, now);
        }
        if (!status.PluggedIn) arrivals.RemoveAll(a => a.What.Charger);
        foreach (var arrival in Devices.News(now)) Arrive(arrival, now);
        foreach (var alert in heat.Tick(now, may: !quiet && !leaving, status)) Arrive(alert, now);

        if (now >= nextCheck)
        {
            nextCheck = now + 1000;
            quiet = !visit.Is && Desktop.DoNotDisturb;
            player.Poll();
            if (!quiet && !visit.Is && guide is null && Calling is null && !Night.IsGoing && oldExtensions.TryDequeue(out var exe)) RemindToReload(exe);
        }
        // About 11 ms, so only while nobody is using an island and nothing large moves.
        if (now >= nextTidy && over is null && settings is null && Calling is null && !Night.IsGoing)
        {
            nextTidy = now + 600_000;
            Tidy();
        }
        if (now >= nextLook)
        {
            nextLook = now + 500;
            player.Look();
            Hearing.Tick(now);
            audio.Look(Settings.Current.OnlyUnseenAudio && audio.Any ? OnScreen.Look() : null);
            island?.KeepOnTop();
            bare = Settings.Current is { StatusOnDesktop: true, PinStatus: false } && Desktop.IsBare(island?.Monitor ?? Desktop.MonitorAt((0, 0)));
        }
        bool louder = Desktop.VolumeUpPressed;
        foreach (var media in mute.Tick(Settings.Current.MutePauses ? Loudness.Speaker() : null, louder, audio.All, now))
        {
            if (!media.Playing) audio.Resume(media.Source, now);
            media.Toggle!();
        }
        ScreenTime.Tick(now);
        powerButton.Tick(now, Settings.Current is { SleepAnimation: true, SleepByButton: true } && !Motion.Off && !Night.IsDark);
        foreach (var c in calls) c.Tick(now, Settings.Current.Calls);
        audio.Rewind(DateTimeOffset.Now);
        var playing = audio.Tick(over, now);
        inbox.Tick(now);
        var what = Settings.Current.SendToPhone && !quiet && Phone.Phones.AnyKnown ? drag.Tick(now) : Phone.Drag.Nothing;
        bool dragged = what != Phone.Drag.Nothing;
        if (leaving) return;
        sharing.Tick(dragged, over == ShareItem.Name, now, what == Phone.Drag.Text);

        foreach (var n in notices)
        {
            // Its buttons come with Windows' box, which may have to wait for another one. Then there must be time to press them.
            if (inbox.IsPending(n.What)) n.Stay.Announce(now, 1500);
            else if (!n.Pressable && inbox.ButtonsOf(n.What).Count > 0)
            {
                n.Pressable = true;
                n.Stay.Announce(now, 5000);
            }
        }
        TickSensors(over, now);
        bool keeps = Settings.Current.PinStatus || bare;
        TickTimers(now, over, asked || keeps && over == StatusItem.Name); // it lies on the edge, so the mouse can't get there
        if (callOpen?.ShouldLeave(On(CallItem.Name), now) == true) (callOpen, callOutputs) = (null, false);
        if (recentOpen?.ShouldLeave(On(RecentItem.Name), now) == true) recentOpen = null;
        if (callsOpen?.ShouldLeave(On(RecentCallsItem.Name), now) == true) callsOpen = null;
        arrivals.RemoveAll(a => a.Stay.ShouldLeave(over == a.Key, now));
        notices.RemoveAll(n => n.Stay.ShouldLeave(n.Open ? On(n.Key) : over == n.Key, now));
        // Next to the others, as long as there is room.
        if (waiting.Count > 0 && (notices.Count == 0 || island?.HasRoomFor(waiting.Peek()) == true))
        {
            var notice = waiting.Dequeue();
            var read = new Stay(now, announced: false);
            read.Announce(now, Settings.FocusNow ? 1500 /* a bell, and gone */ : waiting.Count > 0 ? 3000 : 6000);
            notices.RemoveAll(n => n.What.Id == notice.Id);
            notices.Add(new(NoticeItem.KeyOf(notice), notice, read));
        }

        if (glance.IsDue(Settings.Current.GlanceMinutes, island is null && !quiet, now)) news = true;
        // What is told by itself, such as a low battery, comes in any case.
        if (news || asked && (Settings.Current.StatusWithAudio || Settings.Current.OneIsland || playing.Count == 0))
        {
            stay ??= new(now, announced: news);
            place ??= StatusItem.Name;
            if (news) stay.Announce(now);
        }
        // The Windows key, but not a shortcut with it. Asked for, so also beside music, which stays as it is.
        nint menu = Settings.Current.StatusWithStart && !quiet ? Desktop.StartMenu() : 0;
        if (menu != 0)
        {
            stay ??= new(now, announced: false);
            place ??= StatusItem.Name;
            stay.Announce(now, 400);
        }
        if (stay?.ShouldLeave(On(place) || place == StatusItem.Name && atEdge, now) == true) CloseStatus();
        // The audio island it was opened from has gone.
        if (place is not null && place != StatusItem.Name && !playing.Any(m => m.Source == place)) place = StatusItem.Name;

        if (Settings.Current.ExpandNewAudio && stay is null && details is null && island is not null && now - opened >= 700 && audio.Introduce(now) is { } another) Expand(another, announced: true, now);
        else if (rested && over != place && playing.Any(m => m.Source == over) && (details is null || over != expanded)) Expand(over!, announced: false, now);
        if (!playing.Any(m => m.Source == expanded) || details?.ShouldLeave(On(expanded), now) == true) (details, expanded) = (null, null);

        // Windows has already decided that a notification may be shown now. The others keep away from games and films.
        if (island is null && !quiet && !visit.Is && (playing.Count > 0 || stay is not null || keeps || arrivals.Count > 0 || sensed is not null || sharing.Rows.Count > 0)) quiet = Desktop.DoNotDisturb;
        List<IslandItem> items = [];
        // Also over games and films: its own window would have come there too.
        var call = CurrentCall;
        ringtone.Tick(call, Calling?.AppProcess ?? 0);
        history.Track(call, DateTimeOffset.Now);
        // The browser's notification of a WhatsApp Web call, which the island has already.
        if (WebCalls.Instance.Current is not null) notices.RemoveAll(n => OneTimeCode.Call().IsMatch($"{n.What.Title}\n{n.What.Body}"));
        // A question can only be read when the picture is large.
        bool asks = call is { IsVideo: true, Asks: true };
        if (asks && !callAsks) (callOpen ??= new(now, announced: false)).Announce(now, 20_000);
        callAsks = asks;
        if (callScreen is not null)
        {
            if (call is { IsVideo: true, IsShown: false, Stage: CallStage.Talking }) callScreen.View.Show(call, callOutputs);
            else callScreen.Close();
        }
        else if (call is { IsShown: false }) items.Add(new CallItem(call, callOpen is not null, callOutputs));
        if (!quiet)
        {
            items.AddRange(playing.Select(m => new AudioItem(m, m.Source == expanded, panel && m.Source == place)));
            if (keeps || place == StatusItem.Name) items.Add(new StatusItem(panel && place == StatusItem.Name));
            if (used.Count > 0) items.Add(new SensorItem(used, sensorsOpen));
            // Pinned, or for a moment as it starts, or with the status island; and while it is open or under the mouse.
            // Pinned, or for a moment as it starts or the mouse is at the edge, or with the status island.
            bool timers = Settings.Current.PinTimer || place == StatusItem.Name || timerShown is not null;
            items.AddRange(countdowns.Where(c => timers || c.Key == timerOpen).Select(c => new TimerItem(c, c.Key == timerOpen)));
            items.AddRange(arrivals.Select(a => new ArrivalItem(a.What)));
            if (sharing.Rows is { Count: > 0 } shares) items.Add(new ShareItem(shares));
        }
        if (recentOpen is not null) items.Add(new RecentItem(recent));
        if (callsOpen is not null && call is null) items.Add(new RecentCallsItem(history.All));
        items.AddRange(notices.Select(n => new NoticeItem(n.What, n.Open, inbox.ButtonsOf(n.What))));

        if (items.Count == 0)
        {
            if (island is not null) Leave(island);
            // Nothing of Dyna is on screen, and no game or presentation is running.
            else if (!visit.Is && Updater.IsReady && settings is null && machine is null && !quiet) Updater.Install();
            return;
        }
        kept = stay is null && items is [StatusItem];
        // It would never be gone, so an update comes while nobody uses it.
        if (kept && over is null && !visit.Is && Updater.IsReady && settings is null && machine is null && !quiet)
        {
            Updater.Install();
            return;
        }
        // Monitors may be rearranged while it is open, or another place chosen, or it is kept on one monitor and wanted on another.
        if (island is not null && (asked && monitor != island.Monitor || !island.IsAsChosen || Desktop.MonitorAt((island.Monitor.Bounds.Left, island.Monitor.Bounds.Top)) != island.Monitor))
        {
            Leave(island);
            return;
        }
        bool opens = island is null;
        island ??= Create(asked || dragged ? monitor : menu != 0 && Desktop.PlaceOf(menu) is { } on ? Desktop.MonitorAt((on.X + on.Width / 2, on.Y + on.Height / 2)) : Desktop.MonitorAt((0, 0)), announcing: !asked && !dragged && menu == 0, now);
        island.ControlPanel.HasMusic = audio.Any;
        island.ShowUses(InUse, call is { Stage: CallStage.Talking });
        island.Show(items);
        if (opens) island.Show();
        island.ShowPosition();
        if (stay is not null || details is not null) RefreshEverySecond(now);
        else if (keeps) RefreshNowAndThen(now);
    }

    IReadOnlyList<SensorUse> InUse => Settings.Current.ShowSensors ? sensors.Current : [];

    void ToggleScreen()
    {
        if (callScreen is not null) { callScreen.Close(); return; }
        callScreen = new(island?.Monitor ?? Desktop.MonitorAt(Desktop.Mouse()));
        callScreen.View.Asked += Act;
        callScreen.View.FilmPressed = PressAt;
        callScreen.Closed += (_, _) => callScreen = null;
        if (CurrentCall is { } call) callScreen.View.Show(call, callOutputs);
        callScreen.Show();
        callScreen.Activate();
    }

    /// <summary>From the status island: WhatsApp's window goes, and the island is back, with its buttons.</summary>
    void ShowCall()
    {
        Calling?.Do(CallAct.Hide);
        CloseStatus();
        (callOpen = new(Environment.TickCount64, announced: false)).Announce(Environment.TickCount64, 6000);
    }

    /// <summary>In a window of WhatsApp, or else in a notification for one, such as of Telegram.</summary>
    Call? CurrentCall => !Settings.Current.Calls ? null : Calling?.Current ?? (inbox.Ringing is { Notice: var n } ? new(n.App, n.Title, false, CallStage.Ringing, false, null, null, false) { Photo = n.Icon } : null);

    bool PressAt(System.Windows.Point at, bool really) => Calling?.PressAt(at, really) == true;

    void Act(CallAct act)
    {
        long now = Environment.TickCount64;
        if (act == CallAct.Decline) history.Declined();
        if (act == CallAct.Outputs)
        {
            callOutputs = !callOutputs;
            callOpen?.Announce(now, 8000);
        }
        else if (act == CallAct.Full) ToggleScreen();
        // The call becomes its slim line, and the status island is there next to it.
        else if (act == CallAct.Status)
        {
            (callOpen, callOutputs) = (null, false);
            stay ??= new(now, announced: false);
            place ??= StatusItem.Name;
        }
        else if (Calling is { } calling)
        {
            if (act == CallAct.Show) callOpen = null;
            calling.Do(act);
        }
        else if (inbox.Ringing is { } ring && act is CallAct.Accept or CallAct.Decline) inbox.Answer(ring, act == CallAct.Accept);
    }

    /// <summary>It comes by itself when an app starts to use something. After that, the status island has an icon for as long as it does.</summary>
    void TickSensors(string? over, long now)
    {
        // Also when it isn't shown, for the apps that were stopped or allowed again.
        if (Settings.Current.ShowSensors || Settings.Current.Microphones.Count > 0) sensors.Tick(now);
        var current = InUse;
        // Not used up while a game or film is in front: then it is told afterwards, if it still goes on.
        if (!quiet && sensorLog.IsNews(current, now)) (sensed ??= new(now, announced: true)).Announce(now, 6000);
        if (sensed?.ShouldLeave(over == SensorItem.Name || sensorsOpen && Settings.Current.OneIsland && over is not null, now) == true) (sensed, sensorsOpen) = (null, false);
        used = sensed is not null ? SensorUse.Join(used, current) : [];
        if (used.Count == 0) (sensed, sensorsOpen) = (null, false); // switched off
    }

    /// <summary>The Clock app's focus session and timers; one that has just run out says so for a moment.</summary>
    void TickTimers(long now, string? over, bool asked)
    {
        bool onTimer = countdowns.Any(c => c.Key == over);
        // Also at the edge while music plays, when the status island doesn't come: the time is what one looks for then.
        if (asked && countdowns.Count > 0) (timerShown ??= new(now, announced: false)).Announce(now);
        if (timerShown?.ShouldLeave(onTimer, now) == true) timerShown = null;
        if (timerOpenStay?.ShouldLeave(over == timerOpen || Settings.Current.OneIsland && over is not null, now) == true) (timerOpen, timerOpenStay) = (null, null);
        clock.Tick(now, Settings.Current.ClockInDyna);
        var current = clock.Running;
        if (ReferenceEquals(current, countdowns)) return;
        foreach (var gone in countdowns.Where(c => current.All(n => n.Key != c.Key) && !c.Paused && c.LeftAt(now) < TimeSpan.FromSeconds(3)))
            Arrive(new(gone.Focus ? "\uE7ED" : "\uE916", gone.Focus ? "Focus" : gone.Name, "Done"), now);
        if (current.All(c => c.Key != timerOpen)) (timerOpen, timerOpenStay) = (null, null);
        if (current.Any(c => countdowns.All(o => o.Key != c.Key))) (timerShown ??= new(now, announced: true)).Announce(now);
        countdowns = current;
    }

    void Act(SensorUse use, SensorAct act)
    {
        if (act == SensorAct.Close) SensorWatch.Close(use.App);
        else if (act != SensorAct.Settings) sensors.Stop(use.App, act == SensorAct.Stop);
        else
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(use.Sensor == Sensor.Camera ? "ms-settings:privacy-webcam" : "ms-settings:privacy-location") { UseShellExecute = true })?.Dispose(); }
            catch (System.ComponentModel.Win32Exception) { } // Windows' settings are blocked on this PC
    }

    void Arrive(Arrival arrival, long now)
    {
        var key = new ArrivalItem(arrival).Key;
        arrivals.RemoveAll(a => a.Key == key); // it connected a moment ago, and its island now says the new state
        var stay = new Stay(now, announced: true);
        if (arrival.IsAlert) stay.Announce(now, 6000);
        arrivals.Add(new(key, arrival, stay));
    }

    void CloseStatus() => (stay, place, panel) = (null, null, false);

    /// <summary>The control panel, in the status island or in place of an audio island.</summary>
    void OpenPanel(string where)
    {
        long now = Environment.TickCount64;
        (stay, place, panel, nextRead) = (stay ?? new(now, announced: false), where, true, now);
        if (Settings.Current.OneIsland) stay.Announce(now, 2500); // the island may move away from under the mouse as it opens
    }

    /// <summary>One audio island at a time.</summary>
    void Expand(string source, bool announced, long now)
    {
        (expanded, details) = (source, new(now, announced));
        island!.ControlPanel.Refresh(status); // ready before the status is opened from it
    }

    /// <summary>Windows doesn't tell when the signal gets weaker, or that a minute has passed.</summary>
    void RefreshEverySecond(long now)
    {
        if (now < nextRead) return;
        nextRead = now + 1000;
        Refresh();
    }

    /// <summary>For one that is there all day: reading the battery and Wi-Fi takes about 20 ms of the processor, so every second would be 2% of it.</summary>
    void RefreshNowAndThen(long now)
    {
        if (now >= nextStatus)
        {
            nextStatus = now + 10_000;
            Refresh();
        }
        else if (DateTime.Now.Minute != minute) island?.Update(status);
        minute = DateTime.Now.Minute;
    }

    IslandWindow Create(Desktop.Monitor monitor, bool announcing, long now)
    {
        var window = new IslandWindow(monitor, status, announcing);
        (opened, nextRead) = (now, now);
        window.ControlPanel.Refresh(status); // ready before it is opened
        window.Clicked += key =>
        {
            if (key == StatusItem.Name) OpenPanel(key);
            else if (key == SensorItem.Name) sensorsOpen = !sensorsOpen;
            else if (countdowns.Any(c => c.Key == key))
                (timerOpen, timerOpenStay) = timerOpen == key ? (null, null) : (key, new Stay(Environment.TickCount64, announced: false));
            else if (key == CallItem.Name) (callOpen = callOpen is null ? new(Environment.TickCount64, announced: false) : null)?.Announce(Environment.TickCount64, 5000);
            else if (notices.Find(n => n.Key == key) is not { } notice) return;
            // A click opens it, another one puts it away.
            else if (notice.Open) notices.Remove(notice);
            else
            {
                notice.Open = true;
                notice.Stay.Announce(Environment.TickCount64, 6000);
            }
        };
        window.TimerAsked += (key, act) =>
        {
            if (act == TimerAct.Pin)
            {
                Settings.Current.PinTimer = !Settings.Current.PinTimer;
                Settings.Current.Save();
                (timerOpen, timerOpenStay) = (null, null); // the pin is for the small one, not for this
            }
            else if (act == TimerAct.Status)
            {
                // Beside it, as a click on the sleek status island would; the timer goes back to its small one to make room.
                (timerOpen, timerOpenStay) = (null, null);
                CloseStatus();
                OpenPanel(StatusItem.Name);
            }
            else if (countdowns.FirstOrDefault(c => c.Key == key) is { } c) clock.Act(c, act);
        };
        window.Muted += key =>
        {
            if (notices.Find(n => n.Key == key) is not { } notice) return;
            var mute = Settings.MuteKey(notice.What);
            if (!Settings.Current.MutedNotices.Contains(mute)) Settings.Current.MutedNotices.Add(mute);
            Settings.Current.Save();
            notices.RemoveAll(n => Settings.Current.IsMuted(n.What));
        };
        window.Dismissed += key =>
        {
            if (notices.Find(n => n.Key == key) is not { } notice) return;
            notices.Remove(notice);
            Task.Run(() => Inbox.Dismiss(notice.What));
        };
        window.Opened += key =>
        {
            if (notices.Find(n => n.Key == key) is not { } notice) return;
            notices.Remove(notice);
            OpenNotice(notice.What, () => inbox.Open(notice.What), () => inbox.Open(notice.What, orApp: false));
        };
        window.Pressed += (key, number) =>
        {
            if (notices.Find(n => n.Key == key) is not { } notice) return;
            notices.Remove(notice);
            inbox.Press(notice.What, number);
        };
        window.HideClicked += source =>
        {
            audio.Hide(source);
            (details, expanded) = (null, null);
        };
        // For as long as the mouse stays there. Then the audio island is back, because it was never hidden.
        window.StatusWanted += source =>
        {
            CloseStatus();
            (details, expanded) = (null, null);
            OpenPanel(source);
        };
        window.Dropped += sharing.Send;
        window.Retried += sharing.Retry;
        window.ShareCancelled += sharing.Cancel;
        window.SensorAsked += Act;
        window.CallAsked += Act;
        window.FilmPressed = PressAt;
        window.CallWanted += ShowCall;
        window.SensorsWanted += () =>
        {
            long clicked = Environment.TickCount64;
            (sensed ??= new(clicked, announced: true)).Announce(clicked, 6000);
            sensorsOpen = true;
        };
        window.ControlPanel.MusicWanted += () =>
        {
            // The audio island it was opened from, or else the one that is hidden or paused.
            long clicked = Environment.TickCount64;
            var source = place is not null && place != StatusItem.Name ? place : audio.Bring(clicked);
            CloseStatus();
            if (source is not null) Expand(source, announced: true, clicked);
        };
        window.ControlPanel.SettingsWanted += OpenSettings;
        window.ControlPanel.FocusChanged += () => island?.Rearrange(status);
        window.ControlPanel.NotificationsWanted += async () =>
        {
            recent = await Task.Run(() => Inbox.Recent());
            long clicked = Environment.TickCount64;
            CloseStatus();
            (recentOpen = new(clicked, announced: false)).Announce(clicked, 8000);
        };
        window.ControlPanel.CallsWanted += () =>
        {
            long clicked = Environment.TickCount64;
            CloseStatus();
            (callsOpen = new(clicked, announced: false)).Announce(clicked, 8000);
        };
        window.CallBack += past =>
        {
            callsOpen = null;
            // WhatsApp through WhatsApp Web, whose page the extension can use; the desktop app lets no program in.
            if (past.App == "WhatsApp" && WebCalls.Instance.Dial(past.Name, video: false)) return;
            // shortcut: opens the app; for Telegram, pressing its call button needs its chat's top bar read first.
            if (CallApp.All.FirstOrDefault(a => a.Name == past.App)?.StartId is { Length: > 0 } id) Task.Run(() => NoticeOpen.Open(id, 0));
        };
        window.RecentOpened += notice =>
        {
            recentOpen = null;
            void Open(bool orApp) { if (NoticeOpen.Open(notice.AppId, notice.Id, orApp)) Inbox.Dismiss(notice); }
            OpenNotice(notice, () => Open(true), () => Open(false));
        };
        window.ControlPanel.Done += CloseStatus;
        return window;
    }

    /// <summary>What it opens. One of WhatsApp Web, in a browser or in Dyna, goes where the settings say.</summary>
    /// <param name="click">As a click on Windows' own box: WhatsApp's page then opens the chat, but its browser stays where it is.</param>
    void OpenNotice(Notice notice, Action open, Action click)
    {
        void ShowOwn() => Dispatcher.BeginInvoke(WebWhatsApp.Instance.Show);
        bool isOwn = notice.AppId == WebWhatsApp.AppId;
        Task.Run(() =>
        {
            if (!isOwn && !WhatsAppLink.IsFromWeb(notice)) { open(); return; }
            if (!isOwn) click();
            WhatsAppLink.Open(isOwn ? null : notice, ShowOwn);
        });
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
        if (!isEnding) Lid.GiveBack(); // or the lid could still put the PC to sleep on its way
        inbox?.Stop();
        foreach (var c in calls) c.Stop(); // its window must not stay hidden
        clock.Restore(); // and the Clock app's small timer
        ringtone.Stop(); // and the calling app's own ring
        WebWhatsApp.Instance.Stop();
        ScreenTime.Stop("Dyna closed");
        ScreenTime.Finish();
        tray?.Dispose(); // otherwise the icon lingers until hovered
        base.OnExit(e);
    }

    record struct Throttling(uint Version, uint Control, uint State);

    [DllImport("user32")] static extern bool AllowSetForegroundWindow(int process);
    [DllImport("kernel32")] static extern nint GetCurrentProcess();
    [DllImport("kernel32")] static extern bool SetProcessInformation(nint process, int kind, ref Throttling value, int size);
}
