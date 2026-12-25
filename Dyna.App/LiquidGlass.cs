using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dyna.App;

/// <summary>
/// The glass under the islands (<see cref="IslandLook.Liquid"/>): a window right below theirs, in which <see cref="LiquidLens"/> draws what lies behind.
/// It is left out of pictures of the screen, or it would see itself. The islands above stay in them, with their light tint, so Snipper still captures them.
/// The pictures are only in memory, and gone with the islands.
/// </summary>
sealed class LiquidGlass
{
    const int Shadow = 11, Around = 6; // in units of WPF
    readonly IslandWindow islands;
    readonly Func<IEnumerable<(Island Island, double Opacity)>> all;
    readonly Canvas canvas = new();
    readonly Window window;
    readonly Dictionary<Island, Piece> pieces = [];
    LiquidLens? lens;
    int originX, originY, version;
    long nextLook, nextWide, changedAt, movedAt;
    bool looking, awake;
    readonly System.Windows.Threading.DispatcherTimer rest = new() { Interval = TimeSpan.FromMilliseconds(160) };

    /// <summary>The picture of one piece of glass.</summary>
    sealed class Piece
    {
        public readonly Image Image = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
        public WriteableBitmap? Bitmap;
        public Rect Place;
        public double Opacity, Shade = -1, WantedShade = 0.3;
        public int Version = -1;
        public long MovedAt;
    }

    LiquidGlass(IslandWindow islands, Func<IEnumerable<(Island, double)>> all)
    {
        (this.islands, this.all) = (islands, all);
        window = new Window
        {
            Title = "Dyna glass", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = null, Topmost = true,
            ShowActivated = false, ShowInTaskbar = false, Focusable = false, IsHitTestVisible = false, Left = -32000, Top = 0, Width = 10, Height = 10, Content = canvas,
        };
    }

    /// <summary>Null where Windows can't leave a window out of pictures; the islands are then only see-through.</summary>
    public static LiquidGlass? Under(IslandWindow islands, Func<IEnumerable<(Island, double)>> all)
    {
        var glass = new LiquidGlass(islands, all);
        glass.window.SourceInitialized += (_, _) => Desktop.NeverActivate(glass.Handle);
        glass.window.Show();
        if (!SetWindowDisplayAffinity(glass.Handle, 0x11 /* left out */))
        {
            glass.window.Close();
            return null;
        }
        glass.Follow();
        islands.LayoutUpdated += glass.Wake;
        glass.rest.Tick += glass.OnFrame;
        glass.Wake(null, EventArgs.Empty);
        return glass;
    }

    nint Handle => new WindowInteropHelper(window).Handle;
    nint Above => new WindowInteropHelper(islands).Handle;

    /// <summary>Every frame while something moves; else a look now and then is enough, because asking for frames makes WPF draw all the time.</summary>
    void Wake(object? sender, EventArgs e)
    {
        movedAt = Environment.TickCount64;
        if (awake) return;
        awake = true;
        rest.Stop();
        CompositionTarget.Rendering += OnFrame;
    }

    void Rest()
    {
        awake = false;
        CompositionTarget.Rendering -= OnFrame;
        rest.Start();
    }

    public void Close()
    {
        islands.LayoutUpdated -= Wake;
        rest.Stop();
        CompositionTarget.Rendering -= OnFrame;
        window.Close();
    }

    /// <summary>Exactly under the islands' window, also after that was moved or raised.</summary>
    public void Follow()
    {
        if (Above == 0 || !GetWindowRect(Above, out var r)) return;
        SetWindowPos(Handle, Above, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, 0x0010 /* no activate */);
        (originX, originY) = (r.Left, r.Top);
        if (lens is null || lens.Width != r.Right - r.Left || lens.Height != r.Bottom - r.Top) lens = new(Math.Max(2, r.Right - r.Left), Math.Max(2, r.Bottom - r.Top));
    }

    double Scale => VisualTreeHelper.GetDpi(islands).DpiScaleX;

    void OnFrame(object? sender, EventArgs e)
    {
        if (lens is null || Night.IsGoing) return;
        long now = Environment.TickCount64;
        double scale = Scale;
        if (awake && now - movedAt > 700 && now - changedAt > 700) Rest();
        var seen = new List<(Island Island, Piece Piece)>();
        foreach (var (island, opacity) in all())
        {
            if (island.ActualWidth < 1 || PresentationSource.FromVisual(island) is null) continue;
            if (!pieces.TryGetValue(island, out var piece))
            {
                pieces[island] = piece = new();
                canvas.Children.Add(piece.Image);
            }
            var place = island.TransformToAncestor(islands).TransformBounds(new(0, 0, island.ActualWidth, island.ActualHeight));
            place.Scale(scale, scale);
            if (Differs(place, piece.Place)) (piece.MovedAt, movedAt, piece.Version) = (now, now, -1);
            if (Math.Abs(opacity - piece.Opacity) > 0.004) piece.Version = -1;
            (piece.Place, piece.Opacity) = (place, opacity);
            seen.Add((island, piece));
        }
        foreach (var gone in pieces.Keys.Except(seen.Select(s => s.Island)).ToList())
        {
            canvas.Children.Remove(pieces[gone].Image);
            pieces.Remove(gone);
        }
        foreach (var (island, piece) in seen)
        {
            // The tint follows slowly, or a flashing video would make the glass flash.
            double shade = piece.Shade < 0 ? piece.WantedShade : piece.Shade + (piece.WantedShade - piece.Shade) * 0.12;
            if (Math.Abs(shade - piece.Shade) > 0.004) (piece.Shade, piece.Version) = (shade, -1);
            if (piece.Version != version) Draw(island, piece, scale);
        }
        // Half of all frames while something changes behind, and six times a second while nothing does.
        if (!looking && now >= nextLook && seen.Count > 0) Look(seen, now, scale);
    }

    static bool Differs(Rect a, Rect b) => Math.Abs(a.Left - b.Left) + Math.Abs(a.Top - b.Top) + Math.Abs(a.Right - b.Right) + Math.Abs(a.Bottom - b.Bottom) > 0.05;

    unsafe void Draw(Island island, Piece piece, double scale)
    {
        piece.Version = version;
        int around = (int)(Shadow * scale), left = (int)Math.Floor(piece.Place.Left) - around, top = (int)Math.Floor(piece.Place.Top) - around;
        int w = (int)Math.Ceiling(piece.Place.Right) + around - left, h = (int)Math.Ceiling(piece.Place.Bottom) + around - top;
        if (piece.Place.Width < 2 || piece.Place.Height < 2 || piece.Opacity < 0.01)
        {
            piece.Image.Visibility = Visibility.Collapsed;
            return;
        }
        // While it grows, one picture with room to spare, instead of a new one for each frame.
        if (piece.Bitmap is not { } bitmap || bitmap.PixelWidth < w || bitmap.PixelHeight < h || bitmap.PixelWidth > w + 400)
        {
            piece.Image.Source = piece.Bitmap = bitmap = new(w + 48, h + 48, 96, 96, PixelFormats.Pbgra32, null);
            (piece.Image.Width, piece.Image.Height) = (bitmap.PixelWidth / scale, bitmap.PixelHeight / scale);
        }
        bitmap.Lock();
        int stride = bitmap.BackBufferStride / 4;
        var to = (int*)bitmap.BackBuffer;
        new Span<int>(to, stride * bitmap.PixelHeight).Clear();
        lens!.Draw(to, stride, left, top, w, h, piece.Place.Left, piece.Place.Top, piece.Place.Right, piece.Place.Bottom,
            island.CornerRadius.TopLeft * piece.Place.Width / island.ActualWidth, scale, Math.Max(0, piece.Shade), piece.Opacity);
        bitmap.AddDirtyRect(new(0, 0, bitmap.PixelWidth, bitmap.PixelHeight));
        bitmap.Unlock();
        Canvas.SetLeft(piece.Image, left / scale);
        Canvas.SetTop(piece.Image, top / scale);
        piece.Image.Visibility = Visibility.Visible;
    }

    /// <summary>Takes a picture of what lies behind, away from the window thread.</summary>
    async void Look(List<(Island Island, Piece Piece)> seen, long now, double scale)
    {
        looking = true;
        try
        {
            // Now and then with room around, for the moment an island opens.
            bool wide = now >= nextWide;
            if (wide) nextWide = now + 700;
            int more = (int)(Around * scale), below = (int)((wide ? 190 : Around) * scale), beside = (int)((wide ? 130 : Around) * scale);
            int left = (int)seen.Min(s => s.Piece.Place.Left) - beside, right = (int)seen.Max(s => s.Piece.Place.Right) + beside;
            int top = (int)seen.Min(s => s.Piece.Place.Top) - below, bottom = (int)seen.Max(s => s.Piece.Place.Bottom) + below;
            (left, top) = (Math.Max(0, left), Math.Max(0, top));
            var into = lens!;
            int w = Math.Min(into.Width, right) - left, h = Math.Min(into.Height, bottom) - top;
            if (w <= 0 || h <= 0) return;
            bool still = seen.All(s => now - s.Piece.MovedAt > 60);
            var drawn = still ? new int[w * h] : null;
            var covered = new List<(int, int, int, int)>();
            int spare = still ? 2 : (int)(10 * scale); // it moves on until the picture is taken
            var places = seen.Select(s => (s.Piece, s.Piece.Place)).ToList();
            foreach (var (island, piece) in seen)
            {
                if (piece.Opacity < 0.01) continue;
                var p = piece.Place;
                int l = (int)Math.Floor(p.Left) - left, t = (int)Math.Floor(p.Top) - top;
                covered.Add((l - spare, t - spare, (int)Math.Ceiling(p.Right) - left + spare, (int)Math.Ceiling(p.Bottom) - top + spare));
                if (drawn is not null) Picture(island, p, drawn, w, h, left, top);
            }
            int x = originX + left, y = originY + top;
            int changed = await Task.Run(() =>
            {
                if (Screen(x, y, w, h) is not { } picture || into.Take(picture, left, top, w, h, drawn, covered) is not (> 0 and var pixels)) return 0;
                into.Soften(left, top, w, h, Math.Max(1, (int)Math.Round(2.6 * scale)));
                foreach (var (piece, p) in places) piece.WantedShade = LiquidLens.Shade(into.Brightness((int)p.Left, (int)p.Top, (int)p.Width, (int)p.Height));
                return pixels;
            });
            now = Environment.TickCount64;
            if (changed > 0) version++;
            // A few pixels are a blinking cursor, or what a moving bar of the island itself uncovers.
            if (changed > Math.Max(60, w * h / 50))
            {
                changedAt = now;
                Wake(null, EventArgs.Empty);
            }
            nextLook = now + (!still || now - changedAt < 700 ? 25 : 160);
        }
        finally { looking = false; }
    }

    /// <summary>What an island itself draws: its tint, its text, everything.</summary>
    static void Picture(Island island, Rect place, int[] to, int w, int h, int left, int top)
    {
        int pw = (int)Math.Ceiling(place.Width), ph = (int)Math.Ceiling(place.Height);
        if (pw < 1 || ph < 1) return;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var size = new Rect(0, 0, island.ActualWidth, island.ActualHeight);
            var seen = island.TransformToAncestor((Visual)VisualTreeHelper.GetParent(island)).TransformBounds(size); // a brush has it where its parent has it
            dc.DrawRectangle(new VisualBrush(island) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = seen }, null, size);
        }
        var bitmap = new RenderTargetBitmap(pw, ph, 96 * place.Width / island.ActualWidth, 96 * place.Height / island.ActualHeight, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels = new int[pw * ph];
        bitmap.CopyPixels(pixels, pw * 4, 0);
        int l = (int)Math.Round(place.Left) - left, t = (int)Math.Round(place.Top) - top;
        for (int y = Math.Max(0, -t); y < ph && t + y < h; y++)
            for (int x = Math.Max(0, -l); x < pw && l + x < w; x++) to[(t + y) * w + l + x] = pixels[y * pw + x];
    }

    /// <summary>Null when the screen can't be read now, for example while Windows asks for a password.</summary>
    static unsafe int[]? Screen(int x, int y, int w, int h)
    {
        nint screen = GetDC(0), memory = CreateCompatibleDC(screen), bitmap = 0;
        try
        {
            var about = new BITMAPINFO { Size = 40, Width = w, Height = -h /* from the top */, Planes = 1, Bits = 32 };
            bitmap = CreateDIBSection(memory, ref about, 0, out nint pixels, 0, 0);
            if (bitmap == 0) return null;
            nint before = SelectObject(memory, bitmap);
            bool told = BitBlt(memory, 0, 0, w, h, screen, x, y, 0x00CC0020 /* copy */);
            SelectObject(memory, before);
            return told ? new Span<int>((void*)pixels, w * h).ToArray() : null;
        }
        finally
        {
            if (bitmap != 0) DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(0, screen);
        }
    }

    internal struct BITMAPINFO { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, X, Y, Used, Important, Colours; }

    [DllImport("user32")] static extern bool SetWindowDisplayAffinity(nint window, uint affinity);
    [DllImport("user32")] static extern bool GetWindowRect(nint window, out Desktop.RECT rect);
    [DllImport("user32")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32")] internal static extern nint GetDC(nint window);
    [DllImport("user32")] internal static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32")] internal static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] internal static extern nint CreateDIBSection(nint dc, ref BITMAPINFO about, uint usage, out nint pixels, nint section, uint offset);
    [DllImport("gdi32")] internal static extern nint SelectObject(nint dc, nint thing);
    [DllImport("gdi32")] internal static extern bool BitBlt(nint to, int x, int y, int w, int h, nint from, int fromX, int fromY, uint how);
    [DllImport("gdi32")] internal static extern bool DeleteObject(nint thing);
    [DllImport("gdi32")] internal static extern bool DeleteDC(nint dc);
}
