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
/// Whatever goes wrong, the screen is given back and the PC still goes to sleep.
/// </summary>
sealed class Night
{
    const double Back = 3.2 /* times as fast */, Rest = 0.35, Preview = 0.8;
    const int ToSleep = 15_000 /* at most, then something has kept it awake */, Settled = 2500 /* the hand may still be on the mouse */, FirstPicture = 2000;
    static Night? current;

    /// <summary>The PC is about to sleep, or has just slept.</summary>
    public static bool IsDark => current?.dark == true;

    /// <summary>A window over one monitor.</summary>
    sealed class Cover : Window
    {
        readonly IFading fall;
        readonly WriteableBitmap image;
        readonly Area place;

        public double Length => fall.Length;

        public Cover(Area place, int[] picture, double scale, SleepLook look)
        {
            this.place = place;
            (WindowStyle, ResizeMode, ShowInTaskbar, Topmost, WindowStartupLocation, Title) = (WindowStyle.None, ResizeMode.NoResize, false, true, WindowStartupLocation.Manual, "Dyna");
            (Background, Cursor) = (Brushes.Black, Cursors.None);
            fall = Fading.Make(look, picture, place.Width, place.Height, scale, Random.Shared.Next(1 << 20));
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
    readonly Action? sleep;
    readonly Stopwatch clock = Stopwatch.StartNew();
    double time, before;
    int waiting; // for the first pictures
    bool started, dark, back;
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
        try { Begin([.. Desktop.Screens().Select(s => (s, Picture(s)))], sleep); }
        catch (Exception e) when (e is ExternalException or ArgumentException or OutOfMemoryException or InvalidOperationException)
        {
            current?.End();
            if (sleep is not null) Task.Run(sleep);
        }
    }

    internal static Night Begin(IReadOnlyList<(Area Place, int[] Picture)> screens, Action? sleep) => current = new(screens, sleep);

    Night(IReadOnlyList<(Area Place, int[] Picture)> screens, Action? sleep)
    {
        this.sleep = sleep;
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
        CompositionTarget.Rendering += Move;
    }

    void Start()
    {
        if (started || ended) return;
        started = true;
        foreach (var cover in covers) cover.Uncover();
        covers[0].Activate(); // for the keys, which otherwise go to the app below
        clock.Restart();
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
        if (dark)
        {
            long since = Environment.TickCount64 - darkAt;
            // Awake again, or nothing came of it.
            if (since > (sleep is null ? Preview * 1000 : ToSleep) || since > Settled && Desktop.LastInput != inputThen) (dark, back) = (false, true);
            return;
        }
        double length = covers.Max(c => c.Length);
        time = back ? time - passed * Back : time + passed;
        foreach (var cover in covers) cover.Draw(Math.Clamp(time, 0, length));
        if (back && time <= 0) End();
        else if (!back && time >= length + Rest) Darken();
    }

    void Darken()
    {
        (dark, time, darkAt, inputThen) = (true, covers.Max(c => c.Length), Environment.TickCount64, Desktop.LastInput);
        if (sleep is not null) Task.Run(sleep);
    }

    /// <summary>The PC stays awake. When it is dark already, it is asked to sleep already too.</summary>
    void Cancel()
    {
        if (started) (dark, back) = (false, true);
    }

    bool ended;

    void End()
    {
        if (ended) return;
        ended = true;
        CompositionTarget.Rendering -= Move;
        foreach (var cover in covers) cover.Close();
        if (current == this) current = null;
    }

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

    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("user32")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
