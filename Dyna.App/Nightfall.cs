using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dyna.App;

/// <summary>
/// Letters of darkness that fall over a picture, one series after the other. Each letter burns its shape into the picture and nothing
/// else, so what is left gets less with every series, until the last one closes the gaps. What it looks like depends only on the time,
/// so it can run backwards just as well. The picture is only in memory.
/// </summary>
sealed unsafe class Nightfall : IFading
{
    const string Letters = "ｱｲｳｴｵｶｷｸｹｺｻｼｽｾｿﾀﾁﾂﾃﾄﾅﾆﾇﾈﾉﾊﾋﾌﾍﾎﾏﾐﾑﾒﾓﾔﾕﾖﾗﾘﾙﾚﾛﾜﾝ0123456789ACDEFHKLMNRTXYZ";
    const int Series = 7;
    const double Between = 0.5, Appear = 0.07, Restless = 0.22 /* the head keeps changing its letter */, GlowTime = 0.8, Closing = 0.35 /* of the last series */;
    const double Settled = GlowTime; // after that a letter doesn't change any more
    const int GlowRed = 104, GlowGreen = 205, GlowBlue = 142; // around new letters, only where it is darker than that

    /// <summary>How much wider than their shape the letters of each series burn. The last one only has crumbs left.</summary>
    static readonly int[] Bold = [0, 0, 130, 300, 520, 800, 800];

    /// <summary>One column of one series: when it starts and how long it falls, and how far it is shifted up.</summary>
    readonly record struct Fall(double Start, double Time, int Up, int Seed);

    readonly int width, height, cellWidth, cellHeight, columns, rows;
    readonly int[] picture;
    readonly Fall[][] falls;
    readonly int[] shifts; // of each series, to the left
    readonly byte[][] masks, glows, swollen;
    /// <summary>For each part of the picture, how many letters had settled when it was drawn. 0 for never, -1 while something moves.</summary>
    readonly int[] drawn;
    /// <summary>What the settled letters have left of each part, and how many they were. They are most of them, and don't change.</summary>
    readonly int[] kept, keptOf;
    readonly double[] way; // how much of its time a letter needs to each line

    readonly record struct Letter(int Series, int Column, int Line, int X, int Y, double Age);

    /// <summary>In seconds, until everything is dark.</summary>
    public double Length { get; }

    /// <param name="picture">Blue, green, red and an unused byte for each pixel.</param>
    /// <param name="scale">Of the monitor, 1 for 100%.</param>
    public Nightfall(int[] picture, int width, int height, double scale, int seed)
    {
        (this.picture, this.width, this.height) = (picture, width, height);
        (cellWidth, cellHeight) = (Math.Max(8, (int)Math.Round(20 * scale)), Math.Max(10, (int)Math.Round(24 * scale)));
        (columns, rows) = ((width + cellWidth - 1) / cellWidth, (height + cellHeight - 1) / cellHeight);
        (masks, glows, swollen) = Draw(cellWidth, cellHeight);
        var random = new Random(seed);
        // Spread evenly, so that a series falls where the ones before have left something.
        shifts = [.. Enumerable.Range(0, Series).Select(s => (int)(s * 0.618 % 1 * cellWidth))];
        var ups = Enumerable.Range(0, columns + 2).Select(_ => random.NextDouble()).ToArray();
        falls = [.. Enumerable.Range(0, Series).Select(s => ups.Select(up =>
            new Fall(s * Between + random.NextDouble() * 0.45, 1.15 + random.NextDouble() * 0.75, (int)((up + s * 0.618) % 1 * cellHeight), random.Next())).ToArray())];
        drawn = new int[columns * rows];
        (kept, keptOf) = (new int[columns * rows * cellWidth * cellHeight], new int[columns * rows]);
        way = [.. Enumerable.Range(0, rows + 3).Select(line => Math.Pow(line / (double)rows, 0.8))]; // it starts slowly
        Length = falls[^1].Max(f => f.Start + f.Time) + Closing + 0.1;
    }

    /// <param name="target">Has to hold the picture before the first time. Only what changes is written.</param>
    public void Draw(double time, int* target, int stride)
    {
        nint at = (nint)target;
        fixed (int* from = picture)
        {
            nint source = (nint)from;
            Parallel.For(0, rows, row =>
            {
                int* left = stackalloc int[cellWidth * cellHeight], shine = stackalloc int[cellWidth * cellHeight];
                Span<Letter> letters = stackalloc Letter[Series * 4];
                for (int column = 0; column < columns; column++) Part(time, column, row, (int*)source, (int*)at, stride, left, shine, letters);
            });
        }
    }

    /// <param name="left">How much of the picture is left at each pixel, of 65536.</param>
    /// <param name="shine">The light around new letters.</param>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)] // it is seldom used, so the first time has to be fast
    void Part(double time, int column, int row, int* source, int* target, int stride, int* left, int* shine, Span<Letter> letters)
    {
        int x0 = column * cellWidth, y0 = row * cellHeight, wide = Math.Min(cellWidth, width - x0), high = Math.Min(cellHeight, height - y0);
        int count = 0, moving = 0, settled = 0;
        bool closed = true;
        for (int s = 0; s < Series; s++)
        {
            // Those that touch this part: at most two columns with two lines each.
            int shift = shifts[s];
            for (int c = (x0 + shift) / cellWidth; c * cellWidth - shift < x0 + cellWidth; c++)
            {
                ref readonly var fall = ref falls[s][c];
                for (int line = (y0 + fall.Up) / cellHeight; line * cellHeight - fall.Up < y0 + cellHeight; line++)
                {
                    double age = time - fall.Start - fall.Time * way[line];
                    if (s == Series - 1 && age < Closing) closed = false;
                    if (age <= 0) continue;
                    if (age < Settled) moving++; else settled++;
                    letters[count++] = new(s, c, line, c * cellWidth - shift - x0, line * cellHeight - fall.Up - y0, age);
                }
            }
        }
        int index = row * columns + column, state = closed ? int.MaxValue : moving > 0 ? -1 : settled + 1;
        if (drawn[index] == state && state != -1 || drawn[index] == 0 && state == 1) return;
        drawn[index] = state;
        if (closed || moving + settled == 0)
        {
            for (int y = 0; y < high; y++)
            {
                var to = new Span<int>(target + (y0 + y) * stride + x0, wide);
                if (closed) to.Clear(); else new Span<int>(source + (y0 + y) * width + x0, wide).CopyTo(to);
            }
            return;
        }

        int all = cellWidth * cellHeight;
        fixed (int* before = &kept[index * all])
        {
            if (keptOf[index] != settled + 1)
            {
                keptOf[index] = settled + 1;
                for (int i = 0; i < all; i++) before[i] = 65536;
                foreach (ref readonly var letter in letters[..count]) if (letter.Age >= Settled) Burn(letter, before, shine);
            }
            for (int i = 0; i < all; i++) (left[i], shine[i]) = (before[i], 0);
        }
        foreach (ref readonly var letter in letters[..count]) if (letter.Age < Settled) Burn(letter, left, shine);
        for (int y = 0; y < high; y++)
        {
            int* from = source + (y0 + y) * width + x0, to = target + (y0 + y) * stride + x0;
            for (int x = 0, i = y * cellWidth; x < wide; x++, i++)
            {
                int pixel = *from++, l = left[i], light = shine[i];
                int blue = (pixel & 255) * l >> 16, green = (pixel >> 8 & 255) * l >> 16, red = (pixel >> 16 & 255) * l >> 16;
                if (light > 0) (red, green, blue) = (Math.Max(red, light * GlowRed >> 16), Math.Max(green, light * GlowGreen >> 16), Math.Max(blue, light * GlowBlue >> 16));
                *to++ = blue | green << 8 | red << 16;
            }
        }
    }

    /// <summary>A letter takes its shape out of what is left. Those of later series are bolder, and those of the last one grow until they touch.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    void Burn(in Letter letter, int* left, int* shine)
    {
        var (series, column, line, atX, atY, age) = letter;
        int seed = (falls[series][column].Seed ^ line * 7919) & int.MaxValue;
        int which = (age < Restless ? (seed + (int)(age * 22) * 31) & int.MaxValue : seed) % Letters.Length;
        byte[] mask = masks[which], soft = glows[which], swell = swollen[which];
        int strength = (int)(256 * Math.Min(1, age / Appear));
        double growth = series == Series - 1 ? Math.Min(1, age / Closing) : 0;
        int grown = (int)(255 * growth * growth), wider = Bold[series] + (int)(700 * growth);
        double fading = Math.Max(0, 1 - age / GlowTime);
        int glow = (int)(256 * fading * fading * Math.Min(1, age / Appear) * (1 - growth));
        int fromX = Math.Max(0, atX), toX = Math.Min(cellWidth, atX + cellWidth), fromY = Math.Max(0, atY), toY = Math.Min(cellHeight, atY + cellHeight);
        for (int y = fromY; y < toY; y++)
            for (int x = fromX, i = y * cellWidth + fromX, m = (y - atY) * cellWidth + fromX - atX; x < toX; x++, i++, m++)
            {
                int covers = Math.Min(255, mask[m] + (swell[m] * wider >> 8) + grown);
                if (covers > 0) left[i] = (int)((long)left[i] * (65536 - strength * covers * 257 / 256) >> 16);
                if (glow > 0) shine[i] = Math.Max(shine[i], glow * soft[m] * (255 - mask[m]) / 255);
            }
    }

    static (int Width, int Height, byte[][] Masks, byte[][] Glows, byte[][] Swollen) last;

    /// <summary>How much of each pixel the letter covers, the same blurred for the light around it, and blurred further for bold ones.</summary>
    static (byte[][], byte[][], byte[][]) Draw(int width, int height)
    {
        if (last.Width == width && last.Height == height) return (last.Masks, last.Glows, last.Swollen);
        var masks = new byte[Letters.Length][];
        var glows = new byte[Letters.Length][];
        var swollen = new byte[Letters.Length][];
        var typeface = new Typeface(new("Consolas, MS Gothic, Yu Gothic UI, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
            for (int i = 0; i < Letters.Length; i++)
            {
                var text = new FormattedText(Letters[i].ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, height * 0.92, Brushes.White, 1);
                dc.DrawText(text, new(i * width + (width - text.Width) / 2, (height - text.Height) / 2));
            }
        var all = new RenderTargetBitmap(width * Letters.Length, height, 96, 96, PixelFormats.Pbgra32);
        all.Render(visual);
        var pixels = new int[width * Letters.Length * height];
        all.CopyPixels(pixels, width * Letters.Length * 4, 0);
        for (int i = 0; i < Letters.Length; i++)
        {
            var mask = masks[i] = new byte[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++) mask[y * width + x] = (byte)(pixels[y * width * Letters.Length + i * width + x] >> 24 & 255);
            glows[i] = Blur(mask, width, height, Math.Max(2, width / 5), toEdge: false);
            swollen[i] = Blur(mask, width, height, Math.Max(2, width / 4), toEdge: true);
        }
        last = (width, height, masks, glows, swollen);
        return (masks, glows, swollen);
    }

    static byte[] Blur(byte[] mask, int width, int height, int radius, bool toEdge)
    {
        var soft = new double[mask.Length];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                double sum = 0, all = 0;
                for (int dy = -radius; dy <= radius; dy++)
                    for (int dx = -radius; dx <= radius; dx++)
                    {
                        double weight = Math.Max(0, 1 - Math.Sqrt(dx * dx + dy * dy) / (radius + 1));
                        all += weight;
                        if (x + dx >= 0 && x + dx < width && y + dy >= 0 && y + dy < height) sum += weight * mask[(y + dy) * width + x + dx];
                    }
                // No light at the border of its cell, or one would see the cells.
                double edge = toEdge ? 1 : Math.Min(Math.Min(x + 0.5, width - x - 0.5) / (width * 0.22), Math.Min(y + 0.5, height - y - 0.5) / (height * 0.16));
                soft[y * width + x] = sum / all * Math.Min(1, edge);
            }
        double most = Math.Max(1, soft.Max());
        return [.. soft.Select(s => (byte)(s / most * 255))];
    }
}
