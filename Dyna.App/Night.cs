using System.Diagnostics;
using System.Drawing.Imaging;
using PixelFormat = System.Drawing.Imaging.PixelFormat;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dyna.App;

/// <summary>
/// The way into sleep: the screen as it just was, and how it goes dark. A key or click brings it back, and the PC stays awake.
/// Whatever goes wrong, the screen is given back and the PC still goes to sleep. Once dark, nothing is drawn, so that a sleeping PC isn't kept
/// busy. When the screen comes on again, the animation runs backwards over a fresh picture of it (<see cref="Settings.WakeAnimation"/>).
/// </summary>
sealed class Night
{
    const double Back = 3.2 /* times as fast */, Waking = 1.4, Rest = 0.35, Preview = 0.8;
    const int ToSleep = 15_000 /* at most, then something has kept it awake */, Settled = 2500 /* the hand may still be on the mouse */, FirstPicture = 2000;
    const int EscapeId = 2; // PowerButton has 1
    static Night? current;

    /// <summary>The PC is about to sleep, or has just slept.</summary>
    public static bool IsDark => current?.dark == true;

    /// <summary>A picture of a monitor without Dyna's covers, which are left out of every picture. Another one in tests.</summary>
    internal static Func<Area, int[]> Capture { get; set; } = Picture;
    static bool locked, wakeWhenUnlocked;
    /// <summary>Its first cover gets the keyboard. Not in tests.</summary>
    internal static bool TakesKeys { get; set; } = true;
    internal static bool IsGoing => current is not null;

    static Night() => Microsoft.Win32.SystemEvents.SessionSwitch += (_, e) => Application.Current?.Dispatcher.BeginInvoke(() =>
    {
        if (e.Reason is Microsoft.Win32.SessionSwitchReason.SessionLock) locked = true;
        else if (e.Reason is Microsoft.Win32.SessionSwitchReason.SessionUnlock)
        {
            locked = false;
            // The sign-in screen can't be pictured, so waking waits until it has gone.
            if (wakeWhenUnlocked && current is { asleep: true } night) night.Wake();
            wakeWhenUnlocked = false;
        }
    });

    /// <summary>A window over one monitor.</summary>
    sealed class Cover : Window
    {
        IFading fall;
        readonly WriteableBitmap image;
        readonly Area place;
        readonly double scale;
        readonly SleepLook look;
        readonly int seed = Random.Shared.Next(1 << 20);

        public double Length => fall.Length;
        public Area Place => place;

        public Cover(Area place, int[] picture, double scale, SleepLook look)
        {
            (this.place, this.scale, this.look) = (place, scale, look);
            (WindowStyle, ResizeMode, ShowInTaskbar, Topmost, WindowStartupLocation, Title) = (WindowStyle.None, ResizeMode.NoResize, false, true, WindowStartupLocation.Manual, "Dyna");
            (Background, Cursor) = (Brushes.Black, Cursors.None);
            fall = Fading.Make(look, picture, place.Width, place.Height, scale, seed);
            image = new(place.Width, place.Height, 96, 96, PixelFormats.Bgr32, null);
            image.WritePixels(new(0, 0, place.Width, place.Height), picture, place.Width * 4, 0);
            var shown = new Image { Source = image, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(shown, BitmapScalingMode.NearestNeighbor);
            Content = shown;
            SourceInitialized += (_, _) =>
            {
                // Not seen before its first picture is there, or it would flash.
                Set(13 /* cloak */, 1);
                Set(3 /* no transitions */, 1);
                SetWindowDisplayAffinity(Handle, 0x11 /* left out of pictures of the screen, so that waking can picture what is under it */);
                Cling();
            };
            DpiChanged += (_, _) => Dispatcher.BeginInvoke(Cling);
        }

        nint Handle => new WindowInteropHelper(this).Handle;

        void Cling()
        {
            if (Handle != 0) SetWindowPos(Handle, -1 /* topmost */, place.X, place.Y, place.Width, place.Height, 0x0010 /* no activate */);
        }

        public void Uncover() => Set(13, 0);

        /// <summary>A fresh picture for the same animation, dark at first: for waking up, backwards.</summary>
        public void Renew(int[] picture)
        {
            fall = Fading.Make(look, picture, place.Width, place.Height, scale, seed);
            image.WritePixels(new(0, 0, place.Width, place.Height), picture, place.Width * 4, 0);
            Draw(fall.Length);
        }

        public unsafe void Draw(double time)
        {
            image.Lock();
            fall.Draw(time, (int*)image.BackBuffer, image.BackBufferStride / 4);
            image.AddDirtyRect(new(0, 0, place.Width, place.Height));
            image.Unlock();
        }

        void Set(int attribute, int value) => DwmSetWindowAttribute(Handle, attribute, ref value, sizeof(int));
    }

    readonly List<Cover> covers = [];
    Action? sleep;
    bool IsSleep => sleep == Controls.Sleep;
    nint awake; // asks Windows to let this go on when the lid is closed
    readonly Stopwatch clock = Stopwatch.StartNew();
    double time, before, speed = Back;
    int waiting; // for the first pictures
    bool started, dark, back, asleep, blackOnly;
    DateTime asleepAt; // when the screen went off
    readonly System.Windows.Threading.DispatcherTimer watch = new() { Interval = TimeSpan.FromMilliseconds(250) };
    long darkAt;
    uint inputThen;

    /// <summary>Darkness falls, and then this is done. Null only shows it.</summary>
    public static void Begin(Action? sleep)
    {
        if (current is not null) return;
        if (sleep is not null && (Motion.Off || !Settings.Current.SleepAnimation))
        {
            Task.Run(sleep);
            return;
        }
        try { Begin([.. Desktop.Screens().Select(s => (s, Capture(s)))], sleep); }
        catch (Exception e) when (e is ExternalException or ArgumentException or OutOfMemoryException or InvalidOperationException)
        {
            current?.End();
            if (sleep is not null) Task.Run(sleep);
        }
    }

    internal static Night Begin(IReadOnlyList<(Area Place, int[] Picture)> screens, Action? sleep, bool blackOnly = false) => current = new(screens, sleep, blackOnly);

    /// <summary>The screen has gone off: by Dyna's sleep, or by the lid or the timeout. Then black covers wait, to bring the screen back with the animation.</summary>
    public static void ScreenOff()
    {
        if (current is { } night)
        {
            if (!night.dark && !night.back)
            {
                // The lid closed in the middle of it. Windows sleeps already, so only what goes further is still asked for, or it would sleep again once it is opened.
                if (night.IsSleep) night.sleep = null;
                night.Darken();
            }
            if (night.dark) (night.asleep, night.asleepAt) = (true, DateTime.UtcNow);
            return;
        }
        // Also for Stanex: should this be hibernation, the screen stays black until Stanex's own black is up.
        if (!(Settings.Current.WakeAnimation && Settings.Current.SleepAnimation || StanexSetup.IsInstalled) || Motion.Off) return;
        try { Begin([.. Desktop.Screens().Select(s => (s, new int[s.Width * s.Height]))], null, blackOnly: true); }
        catch (Exception e) when (e is ExternalException or ArgumentException or OutOfMemoryException or InvalidOperationException) { current?.End(); }
    }

    /// <summary>
    /// The lid closes in the middle of the animation: Windows is about to sleep, and the rest of it, with what it is for, would only come once the PC is
    /// opened again. So the PC is shut down or hibernated now.
    /// </summary>
    public static void Hurry()
    {
        if (current is not { dark: false, back: false, sleep: not null, IsSleep: false } night) return;
        Lid.Note("the rest of the animation is skipped");
        night.Darken();
    }

    /// <summary>The screen is on again.</summary>
    public static void ScreenOn()
    {
        if (current is not { asleep: true } night) return;
        if (locked) wakeWhenUnlocked = true;
        else night.Wake();
    }

    Night(IReadOnlyList<(Area Place, int[] Picture)> screens, Action? sleep, bool blackOnly)
    {
        (this.sleep, this.blackOnly) = (sleep, blackOnly);
        watch.Tick += (_, _) => Watch();
        if (sleep is not null && !IsSleep)
        {
            awake = KeepGoing();
            holding = Task.Run(Lid.Hold); // takes 30 ms, and the lid takes longer
        }
        if (!blackOnly) TakeEscape();
        waiting = screens.Count;
        var look = Fading.Next(); // the same on all monitors
        foreach (var (place, picture) in screens)
        {
            var cover = new Cover(place, picture, Desktop.ScaleAt(place), look);
            covers.Add(cover);
            cover.ContentRendered += (_, _) => { if (--waiting == 0) Start(); };
            cover.PreviewKeyDown += (_, e) => { e.Handled = true; Cancel(); };
            cover.PreviewMouseDown += (_, e) => { e.Handled = true; Cancel(); };
            cover.Closing += (_, e) => e.Cancel = !ended; // such as Alt+F4
            cover.Show();
        }
        // Put up as the screen went off: asleep from the start, so that the screen coming on always takes them away.
        if (blackOnly)
        {
            (dark, asleep, darkAt, inputThen, asleepAt) = (true, true, Environment.TickCount64, Desktop.LastInput, DateTime.UtcNow);
            watch.Start();
        }
        else CompositionTarget.Rendering += Move;
    }

    void Start()
    {
        if (started || ended) return;
        started = true;
        foreach (var cover in covers) cover.Uncover();
        if (TakesKeys) covers[0].Activate(); // for the keys, which otherwise go to the app below
        clock.Restart();
        if (blackOnly) time = covers.Max(c => c.Length);
    }

    void Move(object? sender, EventArgs e)
    {
        if (!started)
        {
            if (clock.ElapsedMilliseconds < FirstPicture) return;
            End();
            if (sleep is not null) Task.Run(sleep);
            return;
        }
        double now = clock.Elapsed.TotalSeconds, passed = Math.Min(0.05, now - before); // it waits for a slow picture, rather than to jump
        before = now;
        double length = covers.Max(c => c.Length);
        time = back ? time - passed * speed : time + passed;
        foreach (var cover in covers) cover.Draw(Math.Clamp(time, 0, length));
        if (back && time <= 0) End();
        else if (!back && time >= length + Rest) Darken();
    }

    void Darken()
    {
        (dark, time, darkAt, inputThen) = (true, covers.Max(c => c.Length), Environment.TickCount64, Desktop.LastInput);
        // Nothing more is drawn while dark: a sleeping PC must not be kept busy.
        CompositionTarget.Rendering -= Move;
        foreach (var cover in covers) cover.Draw(cover.Length); // it may have been hurried
        watch.Start();
        if (sleep is not null) Task.Run(sleep);
    }

    /// <summary>While dark, four times a second: whether the PC has stayed awake after all.</summary>
    void Watch()
    {
        long since = Environment.TickCount64 - darkAt;
        // It comes back with the screen; and with a key or the mouse, should Windows not have told that the screen came on.
        if (asleep)
        {
            if (since > Settled && Desktop.LastInput != inputThen) Wake();
            return;
        }
        // Nothing came of it, or a key or the mouse is used.
        if (since > (sleep is null ? Preview * 1000 : ToSleep) || since > Settled && Desktop.LastInput != inputThen) Return(Back);
    }

    /// <summary>The animation backwards, until the screen is there again.</summary>
    void Return(double faster)
    {
        watch.Stop();
        (dark, back, speed, before) = (false, true, faster, clock.Elapsed.TotalSeconds);
        CompositionTarget.Rendering -= Move;
        CompositionTarget.Rendering += Move;
    }

    /// <summary>After sleep: a fresh picture of the screen comes back, with the animation it went with backwards; or at once, if that is switched off.</summary>
    void Wake()
    {
        asleep = false;
        FreeLid();
        // Woken from hibernation, Windows started anew: Stanex builds the desktop then, so this one steps aside.
        if (StanexSetup.IsInstalled && StanexSetup.StartedSince(asleepAt)) { HandOver(); return; }
        if (!started || !Settings.Current.WakeAnimation || Motion.Off) // never shown, with the screen off; or not wanted
        {
            End();
            return;
        }
        try
        {
            foreach (var cover in covers) cover.Renew(Capture(cover.Place));
            time = covers.Max(c => c.Length);
            TakeEscape();
            Return(Waking);
        }
        catch (Exception e) when (e is ExternalException or ArgumentException or OutOfMemoryException or InvalidOperationException) { End(); }
    }

    /// <summary>Stays black until Stanex's black is up over it, so the desktop isn't seen in between; at most 8 s, should Stanex not play.</summary>
    async void HandOver()
    {
        StanexSetup.Start();
        var until = Environment.TickCount64 + 8000;
        while (Environment.TickCount64 < until && !StanexSetup.IsCovering) await Task.Delay(100);
        End();
    }

    /// <summary>The PC stays awake. When it is dark already, it is asked to sleep already too. Once asleep, the screen coming on brings it back.</summary>
    void Cancel()
    {
        if (!started || asleep) return;
        if (holding is not null) Lid.Note("stopped with a key or a click");
        if (dark) Return(Back);
        else back = true;
    }

    bool ended, hasEscape;
    Task? holding; // the lid

    void FreeLid() => holding?.ContinueWith(_ => Lid.GiveBack());

    /// <summary>The PC may sleep, whatever was asked for.</summary>
    public static void LetGo()
    {
        if (current is not { awake: not 0 } night) return;
        CloseHandle(night.awake);
        night.awake = 0;
    }

    /// <summary>
    /// Esc shows the screen at once, and the PC stays on. Taken from Windows while the animation runs, as another program may have the keyboard.
    /// Once the PC is really going, it is too late.
    /// </summary>
    void TakeEscape()
    {
        if (!TakesKeys || hasEscape || !RegisterHotKey(0, EscapeId, 0x4000 /* once */, 0x1B)) return;
        hasEscape = true;
        ComponentDispatcher.ThreadFilterMessage += OnEscape;
    }

    void OnEscape(ref MSG message, ref bool handled)
    {
        if (message.message != 0x0312 /* hot key */ || message.wParam != EscapeId) return;
        handled = true;
        Quit();
    }

    internal void Quit()
    {
        if (dark && !asleep && sleep is not null) return;
        if (holding is not null) Lid.Note("stopped with Esc");
        End();
    }

    void End()
    {
        if (ended) return;
        ended = true;
        CompositionTarget.Rendering -= Move;
        watch.Stop();
        foreach (var cover in covers) cover.Close();
        if (current == this) current = null;
        if (awake != 0) CloseHandle(awake);
        awake = 0;
        FreeLid();
        if (!hasEscape) return;
        UnregisterHotKey(0, EscapeId);
        ComponentDispatcher.ThreadFilterMessage -= OnEscape;
    }

    /// <summary>With the lid closed Windows suspends programs within seconds, unless they have asked for this. Closing it takes it back.</summary>
    static nint KeepGoing()
    {
        var why = new Reason { Flags = 1 /* a text */, Text = "The PC is about to shut down or hibernate" };
        nint request = PowerCreateRequest(ref why);
        if (request is 0 or -1) return 0;
        PowerSetRequest(request, 1 /* the PC */);
        PowerSetRequest(request, 3 /* this program */);
        return request;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Reason { public uint Version, Flags; [MarshalAs(UnmanagedType.LPWStr)] public string Text; nint a, b; }
    [DllImport("kernel32")] static extern nint PowerCreateRequest(ref Reason why);
    [DllImport("kernel32")] static extern bool PowerSetRequest(nint request, int kind);
    [DllImport("kernel32")] static extern bool CloseHandle(nint handle);

    /// <summary>What is on this monitor now. It is never saved.</summary>
    static int[] Picture(Area screen)
    {
        using var bitmap = new System.Drawing.Bitmap(screen.Width, screen.Height, PixelFormat.Format32bppRgb);
        using (var to = System.Drawing.Graphics.FromImage(bitmap)) to.CopyFromScreen(screen.X, screen.Y, 0, 0, bitmap.Size);
        var pixels = new int[screen.Width * screen.Height];
        var bits = bitmap.LockBits(new(0, 0, screen.Width, screen.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        Marshal.Copy(bits.Scan0, pixels, 0, pixels.Length); // 32 bits for each pixel, so there are no gaps between the lines
        bitmap.UnlockBits(bits);
        return pixels;
    }

    [DllImport("user32")] static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32")] static extern bool UnregisterHotKey(nint window, int id);
    [DllImport("user32")] static extern bool SetWindowDisplayAffinity(nint window, uint affinity);
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("user32")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
