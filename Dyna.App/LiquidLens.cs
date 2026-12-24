using System.Runtime.CompilerServices;

namespace Dyna.App;

/// <summary>
/// The optics of <see cref="IslandLook.Liquid"/>, on pixels (0xAARRGGBB) in memory: what lies under the islands, softened, then bent at the rim as by
/// a thick piece of glass, with light on its edge. Drawn by the processor like all of Dyna.
/// </summary>
sealed class LiquidLens(int width, int height)
{
    /// <summary>Of the island's own dark tint, which lies on the glass and is also there in pictures of the screen.</summary>
    public const byte Tint = 0x46;
    /// <summary>Behind white text the picture gets no brighter than this, so that it stays readable over a white page.</summary>
    const double Brightest = 0.40;
    readonly int[] under = new int[width * height];
    /// <summary>Half as wide and high: it is soft anyway, and takes a quarter of the time.</summary>
    readonly int[] soft = new int[(width / 2 + 1) * (height / 2 + 1)];
    readonly int across = width / 2 + 1, down = height / 2 + 1;
    /// <summary>Which pixels of <see cref="under"/> were seen, and not covered by the islands' own text.</summary>
    readonly bool[] known = new bool[width * height];
    int[] sums = [];

    public int Width => width;
    public int Height => height;

    /// <summary>
    /// Takes a new picture of the screen. The islands' text is in it, but it is known what they drew (<paramref name="drawn"/>, premultiplied, 0 where there
    /// is no island), so it can be taken off again. Where they cover too much, nothing is known: an older picture could still have their text in it.
    /// </summary>
    /// <param name="left">Of the picture, within all of this.</param>
    /// <param name="drawn">As large as the picture. Null while the islands move, when it isn't known what is where.</param>
    /// <param name="covered">Within the picture: where islands are.</param>
    /// <returns>How many pixels have changed.</returns>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public int Take(ReadOnlySpan<int> picture, int left, int top, int w, int h, int[]? drawn, IReadOnlyList<(int Left, int Top, int Right, int Bottom)> covered)
    {
        int changed = 0;
        if (drawn is not null) Hide(drawn, w, h);
        for (int y = 0; y < h; y++)
        {
            if (top + y < 0 || top + y >= height) continue;
            for (int x = Math.Max(0, -left); x < w && left + x < width; x++)
            {
                int at = (top + y) * width + left + x, i = y * w + x, now = picture[i] & 0xFFFFFF;
                bool seen = true;
                foreach (var c in covered)
                {
                    if (x < c.Left || x >= c.Right || y < c.Top || y >= c.Bottom) continue;
                    if (drawn is null) goto next; // stays as it was
                    if (hidden[i]) seen = false;
                    else now = Without(now, drawn[i]);
                    break;
                }
                if (seen == known[at] && (!seen || Near(under[at], now))) continue; // taking off is one off now and then
                (known[at], changed) = (seen, changed + 1);
                if (seen) under[at] = now;
                next:;
            }
        }
        return changed;
    }

    bool[] hidden = [];

    /// <summary>
    /// Finds what can't be taken off: whatever is solid, and the edges of text and icons with two pixels around them, because on the screen they may lie a
    /// little beside where they were drawn. Even, see-through areas can.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    void Hide(int[] drawn, int w, int h)
    {
        if (hidden.Length < w * h) hidden = new bool[w * h];
        Array.Clear(hidden, 0, w * h);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x, p = drawn[i];
                if ((uint)p >> 24 <= 0x90 && (x + 1 == w || Alike(p, drawn[i + 1])) && (y + 1 == h || Alike(p, drawn[i + w]))) continue;
                for (int v = Math.Max(0, y - 2); v <= Math.Min(h - 1, y + 2); v++) hidden.AsSpan(v * w + Math.Max(0, x - 2), Math.Min(w - 1, x + 2) - Math.Max(0, x - 2) + 1).Fill(true);
            }
    }

    static bool Alike(int a, int b) => a == b || Near(a, b, 10) && Math.Abs((int)((uint)a >> 24) - (int)((uint)b >> 24)) <= 10;

    /// <summary>What must have been under a see-through colour (premultiplied) to look like this.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static int Without(int seen, int drawn)
    {
        int left = 255 - (int)((uint)drawn >> 24), all = 0;
        if (left == 255) return seen;
        for (int shift = 0; shift <= 16; shift += 8)
            all |= Math.Clamp((((seen >> shift) & 255) - ((drawn >> shift) & 255)) * 255 / Math.Max(1, left), 0, 255) << shift;
        return all;
    }

    static bool Near(int a, int b, int most = 4) => Math.Abs((a & 255) - (b & 255)) <= most && Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) <= most && Math.Abs((a >> 16 & 255) - (b >> 16 & 255)) <= most;

    /// <summary>Softens a part, twice, so that it looks like frosting and not like a grid. Pixels that weren't seen take after the nearest that were.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public void Soften(int left, int top, int w, int h, int radius)
    {
        int l = Math.Max(0, left) / 2, t = Math.Max(0, top) / 2;
        (w, h) = (Math.Min(width / 2, (left + w) / 2) - l, Math.Min(height / 2, (top + h) / 2) - t);
        if (w <= 0 || h <= 0) return;
        if (sums.Length < w * h * 4) sums = new int[w * h * 4];
        for (int y = 0, o = 0; y < h; y++)
            for (int x = 0; x < w; x++, o += 4)
            {
                int at = (t + y) * 2 * width + (l + x) * 2, blue = 0, green = 0, red = 0, all = 0;
                for (int n = 0; n < 4; n++)
                {
                    int i = at + (n & 1) + (n >> 1) * width, p = under[i], much = known[i] ? 1024 : 0;
                    (blue, green, red, all) = (blue + (p & 255) * much, green + (p >> 8 & 255) * much, red + (p >> 16 & 255) * much, all + much);
                }
                (sums[o], sums[o + 1], sums[o + 2], sums[o + 3]) = (blue, green, red, all);
            }
        Fill(w, h);
        radius = Math.Max(1, radius / 2);
        var line = new int[Math.Max(w, h) * 4];
        for (int round = 0; round < 2; round++)
        {
            for (int y = 0; y < h; y++) Average(sums, y * w * 4, 4, w, radius, line);
            for (int x = 0; x < w; x++) Average(sums, x * 4, w * 4, h, radius, line);
        }
        for (int y = 0, o = 0; y < h; y++)
            for (int x = 0; x < w; x++, o += 4)
            {
                int much = sums[o + 3];
                if (much > 0) soft[(t + y) * across + l + x] = Math.Min(255, sums[o] / much) | Math.Min(255, sums[o + 1] / much) << 8 | Math.Min(255, sums[o + 2] / much) << 16;
            }
    }

    float[] fills = [];

    /// <summary>Gives <see cref="sums"/> without any seen pixel a colour from the nearest ones to the left, right, top and bottom; the nearer, the more.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    void Fill(int w, int h)
    {
        if (fills.Length < w * h * 4) fills = new float[w * h * 4];
        Array.Clear(fills, 0, w * h * 4);
        for (int y = 0; y < h; y++) { Sweep(y * w, 1, w); Sweep(y * w + w - 1, -1, w); }
        for (int x = 0; x < w; x++) { Sweep(x, w, h); Sweep((h - 1) * w + x, -w, h); }
        for (int o = 0; o < w * h * 4; o += 4)
        {
            if (sums[o + 3] > 0 || fills[o + 3] <= 0) continue;
            float much = 4096 / fills[o + 3];
            (sums[o], sums[o + 1], sums[o + 2], sums[o + 3]) = ((int)(fills[o] * much), (int)(fills[o + 1] * much), (int)(fills[o + 2] * much), 4096);
        }

        void Sweep(int from, int step, int count)
        {
            int last = -1;
            for (int n = 0, o = from * 4; n < count; n++, o += step * 4)
            {
                if (sums[o + 3] > 0) { last = n; continue; }
                if (last < 0) continue;
                int seen = (from + last * step) * 4;
                float near = 1f / (n - last), each = near / sums[seen + 3];
                fills[o] += sums[seen] * each;
                fills[o + 1] += sums[seen + 1] * each;
                fills[o + 2] += sums[seen + 2] * each;
                fills[o + 3] += near;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void Average(int[] all, int from, int step, int count, int radius, int[] line)
    {
        for (int c = 0; c < 4; c++)
        {
            int sum = 0;
            for (int i = -radius; i <= radius; i++) sum += all[from + Math.Clamp(i, 0, count - 1) * step + c];
            for (int i = 0; i < count; i++)
            {
                line[i] = sum / (2 * radius + 1);
                sum += all[from + Math.Min(i + radius + 1, count - 1) * step + c] - all[from + Math.Max(i - radius, 0) * step + c];
            }
            for (int i = 0; i < count; i++) all[from + i * step + c] = line[i];
        }
    }

    /// <summary>From 0 to 1, of what lies under an island.</summary>
    public double Brightness(int left, int top, int w, int h)
    {
        long sum = 0, n = 0;
        for (int y = Math.Max(0, top) / 2; y < Math.Min(height, top + h) / 2; y += 2)
            for (int x = Math.Max(0, left) / 2; x < Math.Min(width, left + w) / 2; x += 2, n++) sum += Light(soft[y * across + x]);
        return n == 0 ? 0 : sum / (255.0 * n);
    }

    static int Light(int p) => ((p & 255) * 18 + (p >> 8 & 255) * 183 + (p >> 16 & 255) * 55) >> 8;

    /// <summary>How much black the glass takes on, over something this bright.</summary>
    internal static double Shade(double brightness) => Math.Clamp(1 - Brightest / Math.Max(0.01, brightness * (1 - Tint / 255.0)), 0.06, 0.75);

    static readonly ParallelOptions Few = new() { MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2)) };
    const int Steps = 256;
    /// <summary>
    /// How far light is thrown inwards, from the edge (0) to where the glass is flat (1): the slope of a rounded rim, through glass of 1.5.
    /// The largest is 1.
    /// </summary>
    static readonly float[] bend = Bends();

    static float[] Bends()
    {
        var all = new float[Steps + 1];
        for (int i = 0; i <= Steps; i++)
        {
            double x = 1 - (double)i / Steps, slope = Math.Atan(x * x * x / Math.Pow(Math.Max(1e-4, 1 - x * x * x * x), 0.75));
            all[i] = (float)Math.Tan(slope - Math.Asin(Math.Sin(slope) / 1.5));
        }
        for (int i = Steps; i >= 0; i--) all[i] /= all[0];
        return all;
    }

    internal static float Bend(double depth) => bend[(int)(Math.Clamp(depth, 0, 1) * Steps)];

    /// <summary>Draws one piece of glass, with its shadow, as premultiplied pixels.</summary>
    /// <param name="to">Its first pixel is at <paramref name="atX"/>, <paramref name="atY"/> of all of this.</param>
    /// <param name="scale">Pixels for each unit of WPF.</param>
    public unsafe void Draw(int* target, int stride, int atX, int atY, int w, int h, double left, double top, double right, double bottom, double radius, double scale, double shade, double opacity)
    {
        double midX = (left + right) / 2, midY = (top + bottom) / 2, halfX = (right - left) / 2, halfY = (bottom - top) / 2;
        radius = Math.Min(radius, Math.Min(halfX, halfY));
        double rim = Math.Max(1, Math.Min(0.92 * Math.Min(halfX, halfY), 24 * scale)), far = rim * 0.86, shadow = 9 * scale;
        double flat = Math.Max(rim, 20 * scale); // from here inwards there is neither bend nor shine
        int dim = (int)((1 - shade) * 256);
        // Large ones on several cores, so that an island that opens isn't held up.
        if (h < 90) for (int y = 0; y < h; y++) Line(y);
        else Parallel.For(0, h, Few, Line);

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        void Line(int y)
        {
            var to = target;
            bool level = opacity > 0.999 && Math.Abs(atY + y + 0.5 - midY) < halfY - flat;
            int flatFrom = (int)Math.Ceiling(left + flat) - atX, flatTo = (int)Math.Floor(right - flat) - atX;
            for (int x = 0; x < w; x++)
            {
                if (level && x >= flatFrom && x < flatTo)
                {
                    to[y * stride + x] = Flat(atX + x, atY + y, dim);
                    continue;
                }
                double px = atX + x + 0.5 - midX, py = atY + y + 0.5 - midY;
                double qx = Math.Abs(px) - (halfX - radius), qy = Math.Abs(py) - (halfY - radius);
                double nx = 0, ny = 0, inside; // the way to the nearest edge, and how far it is
                if (qx > 0 && qy > 0)
                {
                    double length = Math.Sqrt(qx * qx + qy * qy);
                    (nx, ny, inside) = (qx / length * Math.Sign(px), qy / length * Math.Sign(py), radius - length);
                }
                else if (qx > qy) (nx, inside) = (Math.Sign(px), radius - qx);
                else (ny, inside) = (Math.Sign(py), radius - qy);
                double part = Math.Clamp(inside + 0.5, 0, 1), dark = 0;
                if (part < 1)
                {
                    double away = Math.Max(0, -inside - ny * 2 * scale) / shadow; // falls a little downwards
                    dark = away < 1 ? 0.20 * (1 - away) * (1 - away) : 0;
                }
                if (part <= 0)
                {
                    to[y * stride + x] = (int)(dark * opacity * 255) << 24;
                    continue;
                }
                double thrown = inside < rim ? far * Bend(inside / rim) : 0;
                double fromX = atX + x - nx * thrown, fromY = atY + y - ny * thrown, r, g, b;
                // Glass bends blue more than red: the faint colours at a rim.
                double apart = thrown * 0.045;
                r = Channel(fromX + nx * apart, fromY + ny * apart, 16);
                g = Channel(fromX, fromY, 8);
                b = Channel(fromX - nx * apart, fromY - ny * apart, 0);
                double light = 0.21 * r + 0.72 * g + 0.07 * b;
                // Livelier colours, then as dark as white text needs.
                (r, g, b) = ((light + (r - light) * 1.45) * (1 - shade), (light + (g - light) * 1.45) * (1 - shade), (light + (b - light) * 1.45) * (1 - shade));
                // Light from the top left: along the edge there, weaker on the far side where it leaves the glass, and a faint glow inside.
                double facing = nx * -0.45 + ny * -0.89, edge = inside / scale;
                double shine = Math.Exp(-Math.Max(0, edge - 0.4) * 1.25) * (0.16 + (facing > 0 ? 0.62 : 0.40) * facing * facing) + Math.Exp(-Math.Max(0, edge) * 0.2) * 0.085;
                r += (255 - r) * shine;
                g += (255 - g) * shine;
                b += (255 - b) * shine;
                double full = part * opacity, a = part + dark * (1 - part);
                to[y * stride + x] = (int)(a * opacity * 255) << 24 | Byte(r * full) << 16 | Byte(g * full) << 8 | Byte(b * full);
            }
        }
    }

    static int Byte(double v) => (int)Math.Clamp(v, 0, 255);

    /// <summary>One colour between four pixels of the soft picture.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    double Channel(double x, double y, int shift)
    {
        x = Math.Clamp(x / 2 - 0.25, 0, across - 2.001);
        y = Math.Clamp(y / 2 - 0.25, 0, down - 2.001);
        int left = (int)x, top = (int)y, at = top * across + left;
        double dx = x - left, dy = y - top;
        return ((soft[at] >> shift & 255) * (1 - dx) + (soft[at + 1] >> shift & 255) * dx) * (1 - dy) + ((soft[at + across] >> shift & 255) * (1 - dx) + (soft[at + across + 1] >> shift & 255) * dx) * dy;
    }

    /// <summary>In the middle of a piece: the same colours without bending, in whole numbers. The four pixels weigh 9, 3, 3 and 1.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    int Flat(int x, int y, int dim)
    {
        int left = Math.Clamp(x / 2, 1, across - 2), top = Math.Clamp(y / 2, 1, down - 2), at = top * across + left, side = (x & 1) * 2 - 1, up = ((y & 1) * 2 - 1) * across;
        int p = soft[at], q = soft[at + side], u = soft[at + up], v = soft[at + up + side];
        int b = (p & 255) * 9 + ((q & 255) + (u & 255)) * 3 + (v & 255), g = (p >> 8 & 255) * 9 + ((q >> 8 & 255) + (u >> 8 & 255)) * 3 + (v >> 8 & 255), r = (p >> 16 & 255) * 9 + ((q >> 16 & 255) + (u >> 16 & 255)) * 3 + (v >> 16 & 255);
        int light = (r * 54 + g * 184 + b * 18) >> 8;
        (r, g, b) = ((light + (r - light) * 93 / 64) * dim >> 12, (light + (g - light) * 93 / 64) * dim >> 12, (light + (b - light) * 93 / 64) * dim >> 12);
        return unchecked((int)0xFF000000) | Math.Clamp(r, 0, 255) << 16 | Math.Clamp(g, 0, 255) << 8 | Math.Clamp(b, 0, 255);
    }
}
