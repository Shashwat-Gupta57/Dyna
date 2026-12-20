using System.Runtime.CompilerServices;

namespace Dyna.App;

/// <summary>What the ways have in common in which the picture is moved away as a thing, and black is behind it.</summary>
static unsafe class Moving
{
    /// <summary>The picture between its pixels, so that slanted lines are smooth. Black outside.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int At(int* from, int width, int height, float x, float y)
    {
        if (!(x > -1 && y > -1 && x < width && y < height)) return 0;
        int left = (int)MathF.Floor(x), top = (int)MathF.Floor(y), across = (int)((x - left) * 256), down = (int)((y - top) * 256);
        int Pixel(int column, int row) => (uint)column < (uint)width && (uint)row < (uint)height ? from[row * width + column] : 0;
        return Dust.Mix(Dust.Mix(Pixel(left, top), Pixel(left + 1, top), across), Dust.Mix(Pixel(left, top + 1), Pixel(left + 1, top + 1), across), down);
    }

    /// <param name="light">1 as it is, 0 black.</param>
    public static int Lit(int pixel, float light) => light >= 1 ? pixel : light <= 0 ? 0 : Dust.Mix(0, pixel, (int)(light * 256));

    public static void Copy(int[] picture, int width, int height, int* target, int stride)
    {
        for (int y = 0; y < height; y++) picture.AsSpan(y * width, width).CopyTo(new(target + y * stride, width));
    }

    public static void Clear(int width, int height, int* target, int stride)
    {
        for (int y = 0; y < height; y++) new Span<int>(target + y * stride, width).Clear();
    }
}

/// <summary>The screen is fed through a shredder: it goes in as paper and comes out in strips, which fall.</summary>
sealed unsafe class Shredding : IFading
{
    const double Cut = 0.45 /* the cuts run down */, Through = 1.5 /* the paper, after that */, Late = 0.35 /* a strip may hang on */, Drop = 0.65;
    const float Strip = 26, Mouth = 5 /* half as high */;

    readonly record struct Piece(float Turn, float Pace, float Depth, float Delay);

    readonly int width, height;
    readonly float scale, strip, slot;
    readonly int[] picture;
    readonly Piece[] pieces;

    public double Length => Cut + Through + Late + Drop;

    public Shredding(int[] picture, int width, int height, double scale, int seed)
    {
        (this.picture, this.width, this.height, this.scale) = (picture, width, height, (float)scale);
        (strip, slot) = (Math.Max(5, Strip * (float)scale), MathF.Round(height * 0.42f));
        var random = new Random(seed);
        pieces = [.. Enumerable.Range(0, (int)(width / strip) + 3).Select(_ => new Piece(random.NextSingle() * MathF.Tau, 2.5f + 2 * random.NextSingle(), random.NextSingle(), (float)Late * random.NextSingle()))];
    }

    public void Draw(double time, int* target, int stride)
    {
        if (time <= 0) { Moving.Copy(picture, width, height, target, stride); return; }
        if (time >= Length) { Moving.Clear(width, height, target, stride); return; }
        nint to = (nint)target;
        Parallel.For(0, height, y => Line((float)time, y, (int*)to + y * stride));
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)] // it is seldom used, so the first time has to be fast
    void Line(float time, int y, int* to)
    {
        float pace = slot / ((float)Through - 0.15f), since = MathF.Max(0, time - (float)Cut), fed = since < 0.3f ? pace * since * since / 0.6f : pace * (since - 0.15f);
        bool runs = since > 0 && since < Through;
        fixed (int* from = picture)
        {
            if (y < slot)
            {
                int row = (int)(y - fed), shake = runs ? (int)(MathF.Sin(time * 115) * 1.3f * scale) : 0;
                float shadow = 1 - 0.5f * Fading.Smooth(time / 0.3) * MathF.Max(0, 1 - (slot - y) / (34 * scale));
                for (int x = 0; x < width; x++) to[x] = y < fed ? 0 : Moving.Lit(from[row * width + Math.Clamp(x + shake, 0, width - 1)], shadow);
            }
            else
            {
                float below = (y - slot) / (height - slot);
                if (below > time / Cut) new Span<int>(from + y * width, width).CopyTo(new(to, width));
                else Strips(time, y, below, fed, from, to);
            }
        }
        // The mouth of the machine.
        float from2 = MathF.Abs(y - slot) / (Mouth * scale);
        if (from2 >= 1) return;
        int there = (int)(256 * Fading.Smooth(time / 0.2) * (1 - Fading.Smooth((since - Through) / 0.4)));
        int grey = (int)(y < slot ? 70 - 40 * (1 - from2) : 16);
        for (int x = 0; x < width; x++) to[x] = Dust.Mix(to[x], grey << 16 | grey << 8 | grey + 3, there);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    void Strips(float time, int y, float below, float fed, int* from, int* to)
    {
        float spread = Fading.Smooth((time - 0.1) / 1.2) * MathF.Min(1, below * 1.6f), free = time - (float)(Cut + Through);
        int count = pieces.Length;
        float* middle = stackalloc float[count], half = stackalloc float[count], fallen = stackalloc float[count];
        for (int i = 0; i < count; i++)
        {
            ref readonly var piece = ref pieces[i];
            float loose = MathF.Max(0, free - piece.Delay);
            middle[i] = (i - 0.5f) * strip + spread * strip * 0.95f * MathF.Sin(piece.Turn + time * piece.Pace + below * 2.5f);
            half[i] = strip / 2 * (0.95f - 0.4f * spread * MathF.Abs(MathF.Sin(piece.Turn * 3 + time * 2.2f + below * 3)));
            fallen[i] = y - fed - 1.5f * height * loose * loose;
        }
        for (int x = 0; x < width; x++)
        {
            int at = (int)(x / strip) + 1, best = -1;
            for (int i = Math.Max(0, at - 1); i <= Math.Min(count - 1, at + 1); i++)
                if (fallen[i] >= 0 && MathF.Abs(x - middle[i]) < half[i] && (best < 0 || pieces[i].Depth > pieces[best].Depth)) best = i;
            if (best < 0) { to[x] = 0; continue; }
            float across = (x - middle[best]) / half[best];
            int column = Math.Clamp((int)((best - 0.5f + across / 2) * strip), 0, width - 1);
            // Each is bent a little, and those behind are darker.
            to[x] = Moving.Lit(from[(int)fallen[best] * width + column], 1 - spread * (0.5f * across * across + 0.3f * (1 - pieces[best].Depth)));
        }
    }
}

/// <summary>A zip from the bottom left to the top right is opened, and the two halves of the screen part.</summary>
sealed unsafe class Zipping : IFading
{
    const double Begin = 0.3, Open = 1.7, Part = 0.85;
    const float Tape = 12, Tooth = 7.5f, Pitch = 12;
    readonly int width, height;
    readonly float scale, length, farthest;
    readonly int[] picture;

    public double Length => Begin + Open + Part;

    public Zipping(int[] picture, int width, int height, double scale)
    {
        (this.picture, this.width, this.height, this.scale) = (picture, width, height, (float)scale);
        length = MathF.Sqrt(width * (float)width + height * (float)height);
        farthest = width * (float)height / length; // from the zip to the corners beside it
    }

    public void Draw(double time, int* target, int stride)
    {
        if (time <= 0) { Moving.Copy(picture, width, height, target, stride); return; }
        if (time >= Length) { Moving.Clear(width, height, target, stride); return; }
        nint to = (nint)target;
        Parallel.For(0, height, y => Line(time, y, (int*)to + y * stride));
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    void Line(double time, int y, int* to)
    {
        float seen = Fading.Smooth(time / Begin), moved = Fading.Smooth((time - Begin * 0.7) / Open), slider = -20 * scale + moved * (length + 130 * scale);
        float parted = Fading.Smooth((time - Begin - Open * 0.82) / (Part + Open * 0.18)), apart = parted * parted * farthest * 1.12f;
        float alongX = width / length, alongY = -height / length; // beside it is (-alongY, alongX)
        fixed (int* from = picture)
            for (int x = 0; x < width; x++)
            {
                float along = x * alongX + (y - height) * alongY, beside = -x * alongY + (y - height) * alongX;
                float side = beside < 0 ? -1 : 1, behind = slider - along, gap = (behind > 0 ? 0.4f * behind * behind / (behind + 190 * scale) : 0) + apart;
                float edge = side * beside - gap;
                int pixel = 0;
                if (edge >= 0)
                {
                    // The cloth is pushed aside.
                    pixel = gap <= 0 ? from[y * width + x] : Moving.At(from, width, height, x + side * gap * alongY, y - side * gap * alongX);
                    if (gap > 0) pixel = Moving.Lit(pixel, 1 - 0.45f * MathF.Max(0, 1 - edge / (60 * scale)) * MathF.Min(1, gap / (30 * scale)));
                    if (edge < Tape * scale)
                    {
                        float tooth = along / (Pitch * scale) + (side > 0 ? 0.5f : 0);
                        tooth -= MathF.Floor(tooth);
                        bool isTooth = edge < Tooth * scale && tooth < 0.52f;
                        int bright = isTooth ? 120 + (int)(110 * MathF.Sin(tooth / 0.52f * MathF.PI)) : 30;
                        pixel = Dust.Mix(pixel, bright << 16 | bright << 8 | Math.Min(255, bright + 8), (int)(256 * seen));
                    }
                }
                // The slider, with the part one pulls.
                float ahead = -behind / scale, off = MathF.Abs(beside) / scale;
                if (off < 26 && ahead is > -84 and < 18)
                {
                    float wide = 12 - MathF.Min(0, ahead) * 0.28f;
                    if (ahead > -36 && off < wide) pixel = Metal(1 - off / wide * 0.55f - (ahead is < -32 or > 14 || off > wide - 2 ? 0.35f : 0));
                    if (ahead is > -80 and < -14 && off < 7 && !(ahead < -62 && ahead > -75 && off < 3)) pixel = Metal(1.12f - off / 7 * 0.4f - (off > 5.4f ? 0.3f : 0));
                }
                to[x] = pixel;
            }

        int Metal(float light) => Dust.Mix(0, (int)Math.Clamp(205 * light, 0, 255) << 16 | (int)Math.Clamp(209 * light, 0, 255) << 8 | (int)Math.Clamp(220 * light, 0, 255), (int)(256 * seen));
    }
}

/// <summary>One corner of the screen comes loose. It swings on the other one like a picture on the wall, and falls.</summary>
sealed unsafe class Falling : IFading
{
    const float Loose = 0.15f, Swing = 1.45f, Drop = 0.9f;
    readonly int width, height;
    readonly float nailX, nailY;
    readonly int[] picture;

    public double Length => Loose + Swing + Drop;

    public Falling(int[] picture, int width, int height, double scale)
    {
        (this.picture, this.width, this.height) = (picture, width, height);
        (nailX, nailY) = (width - 16 * (float)scale, 16 * (float)scale);
    }

    public void Draw(double time, int* target, int stride)
    {
        if (time <= Loose) { Moving.Copy(picture, width, height, target, stride); return; }
        if (time >= Length) { Moving.Clear(width, height, target, stride); return; }
        float since = (float)time - Loose, falls = MathF.Max(0, since - Swing);
        float angle = 0.17f * (1 - MathF.Exp(-1.7f * since) * MathF.Cos(6.4f * since)) + 0.45f * falls, fallen = 1.75f * height * falls * falls;
        var (sin, cos) = MathF.SinCos(angle);
        nint to = (nint)target;
        Parallel.For(0, height, y => Line(sin, cos, y - nailY - fallen, (int*)to + y * stride));
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    void Line(float sin, float cos, float down, int* to)
    {
        fixed (int* from = picture)
            for (int x = 0; x < width; x++)
            {
                float across = x - nailX;
                to[x] = Moving.At(from, width, height, nailX + across * cos - down * sin, nailY + across * sin + down * cos);
            }
    }
}

/// <summary>The screen closes like the lid of a laptop: it turns around its bottom edge, towards whoever sits there.</summary>
sealed unsafe class Closing : IFading
{
    const double Time = 1.8;
    const float Distance = 2.1f; // of the eye, in heights of the screen
    readonly int width, height;
    readonly int[] picture, blurred;

    public double Length => Time;

    public Closing(int[] picture, int width, int height, double scale)
    {
        (this.picture, this.width, this.height) = (picture, width, height);
        int radius = Math.Max(1, (int)(3 * scale));
        blurred = Dust.Blur(Dust.Blur(picture, width, height, radius), height, width, radius);
    }

    public void Draw(double time, int* target, int stride)
    {
        if (time <= 0) { Moving.Copy(picture, width, height, target, stride); return; }
        if (time >= Length) { Moving.Clear(width, height, target, stride); return; }
        var (sin, cos) = MathF.SinCos(Fading.Smooth(time / Time) * MathF.PI / 2);
        nint to = (nint)target;
        Parallel.For(0, height, y => Line(sin, cos, y, (int*)to + y * stride));
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    void Line(float sin, float cos, int y, int* to)
    {
        // All of a line is at the same height of the lid, and so at the same distance.
        float far = Distance * height, up = height - y, below = cos * far + (up - height / 2f) * sin, high = far * up / below;
        if (below <= 0 || high > height + 1) { new Span<int>(to, width).Clear(); return; }
        float nearer = (far - high * sin) / far, row = height - high;
        float light = (0.12f + 0.88f * cos) * (1 - 0.3f * sin * high / height);
        // Where many lines become one, the blurred picture doesn't flicker.
        float squeezed = far * (far * cos - height / 2f * sin) / (below * below);
        int soft = (int)(256 * Math.Clamp(squeezed - 1.1f, 0, 1));
        fixed (int* sharp = picture, dim = blurred)
            for (int x = 0; x < width; x++)
            {
                float column = width / 2f + (x - width / 2f) * nearer;
                int pixel = Moving.At(sharp, width, height, column, row);
                if (soft > 0) pixel = Dust.Mix(pixel, Moving.At(dim, width, height, column, row), soft);
                to[x] = Moving.Lit(pixel, light);
            }
    }
}
