using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dyna.App;

static class Fading
{
    /// <summary>All but Random.</summary>
    public static IReadOnlyList<SleepLook> All { get; } = [.. Enum.GetValues<SleepLook>().Where(l => l != SleepLook.Random)];

    /// <summary>Those Random chooses from. Kept as those left out, so that new ones are in by themselves.</summary>
    public static List<SleepLook> ForRandom => All.Except(Settings.Current.SleepLeftOut).ToList() is { Count: > 0 } some ? some : [.. All];

    static SleepLook? last;

    /// <summary>The chosen one, or a random one, which isn't the same twice in a row.</summary>
    public static SleepLook Next()
    {
        if (Settings.Current.SleepLook != SleepLook.Random) return Settings.Current.SleepLook;
        return (last = Another(ForRandom, last)).Value;
    }

    /// <summary>A random one, but not the one before, unless there is no other.</summary>
    internal static T Another<T>(List<T> some, T? before) where T : struct
    {
        if (some.Count > 1 && before is { } not) some.Remove(not);
        return some[Random.Shared.Next(some.Count)];
    }

    /// <param name="picture">Blue, green, red and an unused byte for each pixel.</param>
    /// <param name="scale">Of the monitor, 1 for 100%.</param>
    public static IFading Make(SleepLook look, int[] picture, int width, int height, double scale, int seed) => look switch
    {
        SleepLook.Dust => new Dust(picture, width, height, scale, seed),
        SleepLook.Blur => new Blurring(picture, width, height, scale),
        SleepLook.Ripple => new Ripple(picture, width, height, scale),
        SleepLook.Flash => new DarkFlash(picture, width, height, scale, seed),
        SleepLook.Shred => new Shredding(picture, width, height, scale, seed),
        SleepLook.Zip => new Zipping(picture, width, height, scale),
        SleepLook.Fall => new Falling(picture, width, height, scale),
        SleepLook.Close => new Closing(picture, width, height, scale),
        SleepLook.Decay => new Decaying(picture, width, height, scale, seed),
        SleepLook.Disco => new Disco(picture, width, height, scale, seed),
        _ => new Nightfall(picture, width, height, scale, seed),
    };

    /// <summary>From 0 to 1, without a jolt at either end.</summary>
    public static float Smooth(double at)
    {
        float t = (float)Math.Clamp(at, 0, 1);
        return t * t * (3 - 2 * t);
    }
}

/// <summary>The picture gets out of focus, and darkness closes in from the edges.</summary>
sealed unsafe class Blurring : IFading
{
    const double Unfocus = 2.4, Dim = 2.1, Centre = 1.0 /* when it gets dark there */, EdgesEarlier = 0.8;
    static readonly int[] Radii = [3, 7, 16, 34];
    readonly int width, height;
    readonly int[][] levels; // each more blurred than the one before

    public double Length => Centre + Dim + 0.1;

    public Blurring(int[] picture, int width, int height, double scale)
    {
        (this.width, this.height) = (width, height);
        levels = new int[Radii.Length + 1][];
        levels[0] = picture;
        for (int i = 0; i < Radii.Length; i++)
        {
            int radius = Math.Max(1, (int)(Radii[i] * scale));
            levels[i + 1] = Dust.Blur(Dust.Blur(levels[i], width, height, radius), height, width, radius);
        }
    }

    public void Draw(double time, int* target, int stride)
    {
        double at = Math.Clamp(time / Unfocus, 0, 1) * (levels.Length - 1);
        int level = Math.Min((int)at, levels.Length - 2), part = (int)((at - level) * 256);
        nint to = (nint)target;
        Parallel.For(0, height, y => Line(time, y, levels[level], levels[level + 1], part, (int*)to + y * stride));
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)] // it is seldom used, so the first time has to be fast
    void Line(double time, int y, int[] sharp, int[] soft, int part, int* to)
    {
        float down = 2f * y / height - 1;
        for (int x = 0, i = y * width; x < width; x++, i++)
        {
            float across = 2f * x / width - 1;
            int dark = (int)(256 * Fading.Smooth((time - Centre + EdgesEarlier * (across * across + down * down) / 2) / Dim));
            int pixel = part == 0 ? sharp[i] : Dust.Mix(sharp[i], soft[i], part);
            to[x] = dark == 0 ? pixel : Dust.Mix(pixel, 0, dark);
        }
    }
}

/// <summary>A wave spreads from the middle as on water. It bends the picture where it passes, and leaves darkness.</summary>
sealed unsafe class Ripple : IFading
{
    const double Time = 2.9;
    const float Ahead = 170, Tail = 130, Between = 52 /* two crests */, Bend = 17;
    readonly int width, height;
    readonly float scale, farthest;
    readonly int[] picture;

    public double Length => Time + 0.05;

    public Ripple(int[] picture, int width, int height, double scale)
    {
        (this.picture, this.width, this.height, this.scale) = (picture, width, height, (float)scale);
        farthest = MathF.Sqrt(width * (float)width + height * (float)height) / 2 + Tail * (float)scale + 2;
    }

    public void Draw(double time, int* target, int stride)
    {
        nint to = (nint)target;
        Parallel.For(0, height, y => Line((float)Math.Clamp(time / Time, 0, 1), y, (int*)to + y * stride));
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    void Line(float passed, int y, int* to)
    {
        var line = picture.AsSpan(y * width, width);
        float front = farthest * (0.32f * passed + 0.68f * passed * passed), outer = front + Ahead * scale, inner = front - Tail * scale;
        float down = y - height / 2f, strength = MathF.Min(1, front / (70 * scale)); // it rises as it starts
        if (passed <= 0 || MathF.Abs(down) >= outer) { line.CopyTo(new(to, width)); return; }
        for (int x = 0; x < width; x++)
        {
            float across = x - width / 2f, square = across * across + down * down;
            if (square >= outer * outer) { to[x] = line[x]; continue; }
            if (inner > 0 && square <= inner * inner) { to[x] = 0; continue; }
            float far = MathF.Sqrt(square), from = far - front;
            float height2 = strength * (from > 0 ? (1 - from / (Ahead * scale)) * (1 - from / (Ahead * scale)) : 1);
            var (slope, crest) = MathF.SinCos(from * (2 * MathF.PI / (Between * scale)));
            float way = far < 1 ? 1 : 1 + Bend * scale * height2 * slope / far;
            int sourceX = Math.Clamp((int)(width / 2f + across * way), 0, width - 1), sourceY = Math.Clamp((int)(height / 2f + down * way), 0, height - 1);
            int pixel = picture[sourceY * width + sourceX];
            float left = from >= 0 ? 1 : Fading.Smooth(1 + from / (Tail * scale)), light = left * (1 + 0.4f * height2 * crest);
            // The crests shine a little, so that the wave is seen on a dark screen too.
            float shine = crest > 0 ? 42 * left * height2 * crest * crest * crest : 0;
            int red = Math.Min(255, (int)((pixel >> 16 & 255) * light + shine * 0.75f)), green = Math.Min(255, (int)((pixel >> 8 & 255) * light + shine * 0.9f)), blue = Math.Min(255, (int)((pixel & 255) * light + shine));
            to[x] = red << 16 | green << 8 | blue;
        }
    }
}

/// <summary>
/// A light that shines darkness comes down from the top, gathers, and flashes once. What stays for a moment is what one sees after a
/// flash: the picture as a faint negative.
/// </summary>
sealed unsafe class DarkFlash : IFading
{
    const double Down = 1.1, Flash = 1.9, Spread = 0.2, Gone = 1.6 /* the negative */;
    const float Deep = 200 /* from the top */, Core = 15, Corona = 30, Reach = 95;
    readonly int width, height;
    readonly float scale, deep;
    readonly int[] picture, blurred;
    readonly byte[] rays; // how far the darkness gets in each direction

    public double Length => Flash + Spread + Gone;

    public DarkFlash(int[] picture, int width, int height, double scale, int seed)
    {
        (this.picture, this.width, this.height, this.scale) = (picture, width, height, (float)scale);
        deep = (float)Math.Min(Deep * scale, height / 3.0);
        int radius = Math.Max(1, (int)(6 * scale));
        blurred = Dust.Blur(Dust.Blur(picture, width, height, radius), height, width, radius);
        rays = new byte[width * height];
        Parallel.For(0, height, y =>
        {
            for (int x = 0; x < width; x++)
            {
                double across = x - width / 2.0, down = y - deep, far = Math.Max(1, Math.Sqrt(across * across + down * down));
                double Around(double turns, int which) => Dust.Noise(40 + turns * across / far, 40 + turns * down / far, which); // along a circle, so that it ends where it began
                rays[y * width + x] = (byte)(255 * (0.25 + 0.75 * (0.6 * Around(9, seed) + 0.4 * Around(31, seed + 1))));
            }
        });
    }

    public void Draw(double time, int* target, int stride)
    {
        nint to = (nint)target;
        Parallel.For(0, height, y => Line(time, y, (int*)to + y * stride));
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    void Line(double time, int y, int* to)
    {
        var line = picture.AsSpan(y * width, width);
        if (time <= 0) { line.CopyTo(new(to, width)); return; }
        if (time >= Length) { new Span<int>(to, width).Clear(); return; }
        float gathered = Fading.Smooth((time - Down) / (Flash - Down)), flash = (float)Math.Clamp((time - Flash) / Spread, 0, 1);
        float settle = 1 - (float)Math.Pow(1 - Math.Clamp(time / Down, 0, 1), 3); // it slows down as it arrives
        float middle = -(Core + Corona) * 2 * scale + settle * (deep + (Core + Corona) * 2 * scale);
        // Before the flash it draws its darkness in, and trembles.
        float tremble = gathered * (1 - flash) * MathF.Sin((float)time * 85) * 0.07f;
        float reach = Reach * scale * settle * (1 - 0.55f * gathered + tremble) * MathF.Exp(flash * 6.5f), all = Fading.Smooth(flash * 2 - 1);
        float core = Core * scale * (1 - 0.3f * gathered + tremble), corona = Corona * scale * (1 + 0.5f * gathered), shine = (0.55f + 0.45f * gathered + 3 * tremble) * (1 - flash);
        float after = time < Flash + Spread ? 0 : (float)(time - Flash - Spread) is var since ? 0.3f * Fading.Smooth(since / 0.12) * (float)Math.Pow(1 - since / Gone, 2) : 0;
        float down = y - middle;
        for (int x = 0; x < width; x++)
        {
            int i = y * width + x, pixel = line[x];
            float across = x - width / 2f, square = across * across + down * down;
            float ray = 1 + (rays[i] / 255f - 1) * MathF.Min(1, flash * 4), far = reach * ray, left = all >= 1 ? 0 : (1 - 1 / (1 + square / (far * far + 0.01f))) * (1 - all);
            float red = (pixel >> 16 & 255) * left, green = (pixel >> 8 & 255) * left, blue = (pixel & 255) * left;
            if (shine > 0 && square < (core + corona) * (core + corona))
            {
                float from = MathF.Sqrt(square) - core; // black inside, with a light around it, or it wouldn't be seen on a dark screen
                float glow = from < 0 ? MathF.Max(0, 1 + from / (4 * scale)) : 1 - from / corona;
                glow *= glow * shine;
                if (from < 0) (red, green, blue) = (0, 0, 0);
                (red, green, blue) = (red + 120 * glow, green + 88 * glow, blue + 225 * glow);
            }
            if (after > 0)
            {
                int soft = blurred[i];
                (red, green, blue) = (red + (255 - (soft >> 16 & 255)) * after * 0.72f, green + (255 - (soft >> 8 & 255)) * after * 0.66f, blue + (255 - (soft & 255)) * after);
            }
            to[x] = Math.Min(255, (int)red) << 16 | Math.Min(255, (int)green) << 8 | Math.Min(255, (int)blue);
        }
    }
}

/// <summary>One of them in small, again and again, on a desktop that is made up, or one after the other for Random. It only runs while it is seen.</summary>
sealed unsafe class FadingPreview : Border
{
    const int Wide = 320, High = 200;
    const double Scale = 0.36, Before = 0.7, Dark = 0.6;
    static int[]? desktop;
    readonly SleepLook look;
    IFading fading;
    int turn;
    readonly WriteableBitmap image = new(Wide, High, 96, 96, PixelFormats.Bgr32, null);
    TimeSpan? began;

    public FadingPreview(SleepLook look)
    {
        (Width, Height, CornerRadius) = (144, 90, new(8));
        desktop ??= Desktop();
        this.look = look;
        fading = Make();
        image.WritePixels(new(0, 0, Wide, High), desktop, Wide * 4, 0);
        Background = new ImageBrush(image) { Stretch = Stretch.Fill };
        if (Motion.Off) { Draw(fading.Length * 0.45); return; }
        Loaded += (_, _) => { Pulse.Beat -= Move; Pulse.Beat += Move; };
        Unloaded += (_, _) => { Pulse.Beat -= Move; began = null; };
    }

    void Move(TimeSpan now)
    {
        if (!IsSeen()) return;
        double at = (now - (began ??= now)).TotalSeconds - Before;
        if (at > fading.Length + Dark)
        {
            (began, at, turn) = (now, 0, turn + 1);
            if (look == SleepLook.Random) fading = Make();
        }
        Draw(Math.Clamp(at, 0, fading.Length));
    }

    IFading Make() => Fading.Make(look == SleepLook.Random ? Fading.ForRandom[turn % Fading.ForRandom.Count] : look, desktop!, Wide, High, Scale, 7);

    /// <summary>Not scrolled away.</summary>
    bool IsSeen()
    {
        DependencyObject? at = this;
        while (at is not (null or ScrollViewer)) at = VisualTreeHelper.GetParent(at);
        return IsVisible && (at is not ScrollViewer page || TransformToAncestor(page).TransformBounds(new(RenderSize)).IntersectsWith(new(page.RenderSize)));
    }

    void Draw(double time)
    {
        image.Lock();
        fading.Draw(time, (int*)image.BackBuffer, image.BackBufferStride / 4);
        image.AddDirtyRect(new(0, 0, Wide, High));
        image.Unlock();
    }

    static int[] Desktop()
    {
        static SolidColorBrush Of(uint colour) => new(Color.FromRgb((byte)(colour >> 16), (byte)(colour >> 8), (byte)colour));
        var drawn = new DrawingVisual();
        using (var to = drawn.RenderOpen())
        {
            to.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x1E, 0x5A, 0xB4), Color.FromRgb(0xE8, 0x7A, 0x9A), 35), null, new(0, 0, Wide, High));
            to.DrawEllipse(Of(0xFFD9A0), null, new(252, 46), 20, 20);
            to.DrawRoundedRectangle(Of(0xF6F6F8), null, new(26, 30, 168, 112), 6, 6);
            to.DrawRoundedRectangle(Of(0xD9DBE2), null, new(26, 30, 168, 13), 6, 6);
            for (int i = 0; i < 6; i++) to.DrawRoundedRectangle(Of(i == 0 ? 0x2B6BE4u : 0x8D93A1u), null, new(38, 54 + i * 13, i == 0 ? 70 : 138 - i * 31 % 50, 5), 2, 2);
            to.DrawRoundedRectangle(Of(0x1D1F26), null, new(150, 78, 144, 92), 6, 6);
            for (int i = 0; i < 5; i++) to.DrawRoundedRectangle(Of(i % 2 == 0 ? 0x62D9A0u : 0x7FB2FFu), null, new(162 + i % 3 * 9, 92 + i * 14, 92 - i * 23 % 44, 5), 2, 2);
            to.DrawRoundedRectangle(Of(0x14161C), null, new(96, 184, 128, 13), 6, 6);
            for (int i = 0; i < 6; i++) to.DrawRoundedRectangle(Of(new[] { 0x5AA9FFu, 0xFFC857u, 0x62D9A0u, 0xFF7A7Au, 0xC79BFFu, 0xF1F1F4u }[i]), null, new(112 + i * 17, 187, 8, 8), 2, 2);
        }
        var rendered = new RenderTargetBitmap(Wide, High, 96, 96, PixelFormats.Pbgra32);
        rendered.Render(drawn);
        var pixels = new int[Wide * High];
        rendered.CopyPixels(pixels, Wide * 4, 0);
        for (int i = 0; i < pixels.Length; i++) pixels[i] &= 0xFFFFFF;
        return pixels;
    }
}
