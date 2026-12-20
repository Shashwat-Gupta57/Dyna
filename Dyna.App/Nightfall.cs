using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dyna.App;

/// <summary>
/// Letters of darkness that fall over a picture until nothing is left of it. What it looks like depends only on the time, so it can
/// run backwards just as well. The picture is only in memory.
/// </summary>
sealed unsafe class Nightfall
{
    const string Letters = "ｱｲｳｴｵｶｷｸｹｺｻｼｽｾｿﾀﾁﾂﾃﾄﾅﾆﾇﾈﾉﾊﾋﾌﾍﾎﾏﾐﾑﾒﾓﾔﾕﾖﾗﾘﾙﾚﾛﾜﾝ0123456789ACDEFHKLMNRTXYZ";
    const double Fall = 3.4, Appear = 0.07, GlowTime = 1.15, Change = 11 /* new letters a second, at the head */;
    const int GlowRed = 104, GlowGreen = 205, GlowBlue = 142; // only where the picture is darker than that

    readonly int width, height, cellWidth, cellHeight, columns, rows;
    readonly int[] picture;
    readonly (double Start, double End, double Tail)[] falls;
    readonly int[] seeds;
    readonly byte[][] masks, glows;
    /// <summary>What was drawn last: nothing, all dark, or something in between.</summary>
    readonly byte[] drawn;

    /// <summary>In seconds, until everything is dark.</summary>
    public double Length { get; }

    /// <param name="picture">Blue, green, red and an unused byte for each pixel.</param>
    /// <param name="scale">Of the monitor, 1 for 100%.</param>
    public Nightfall(int[] picture, int width, int height, double scale, int seed)
    {
        (this.picture, this.width, this.height) = (picture, width, height);
        (cellWidth, cellHeight) = (Math.Max(8, (int)Math.Round(15 * scale)), Math.Max(10, (int)Math.Round(18 * scale)));
        (columns, rows) = ((width + cellWidth - 1) / cellWidth, (height + cellHeight - 1) / cellHeight);
        (masks, glows) = Draw(cellWidth, cellHeight);
        var random = new Random(seed);
        falls = [.. Enumerable.Range(0, columns).Select(_ =>
        {
            double start = Math.Pow(random.NextDouble(), 1.4) * 0.34;
            return (start * Fall, (0.6 + random.NextDouble() * 0.28) * Fall, 0.95 + random.NextDouble() * 0.45);
        })];
        seeds = [.. Enumerable.Range(0, columns * rows).Select(_ => random.Next())];
        drawn = new byte[columns * rows];
        Length = falls.Max(f => f.End + f.Tail) + 0.05;
    }

    /// <summary>When the head of the column gets to this row. It starts slowly.</summary>
    double ComesTo(int column, int row)
    {
        var (start, end, _) = falls[column];
        return start + (end - start) * Math.Pow((row + 0.5) / rows, 0.72);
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
                for (int column = 0; column < columns; column++) Cell(time, column, row, (int*)source, (int*)at, stride);
            });
        }
    }

    void Cell(double time, int column, int row, int* source, int* target, int stride)
    {
        int cell = row * columns + column;
        double age = time - ComesTo(column, row), tail = falls[column].Tail;
        byte state = age <= 0 ? (byte)0 : age >= tail ? (byte)1 : (byte)2;
        if (state != 2 && drawn[cell] == state) return;
        drawn[cell] = state;
        int left = column * cellWidth, top = row * cellHeight, right = Math.Min(width, left + cellWidth), bottom = Math.Min(height, top + cellHeight);
        if (state != 2)
        {
            for (int y = top; y < bottom; y++)
            {
                var to = new Span<int>(target + y * stride + left, right - left);
                if (state == 0) new Span<int>(source + y * width + left, right - left).CopyTo(to);
                else to.Clear();
            }
            return;
        }

        double part = age / tail;
        int light = (int)(256 * (1 - part * part * (3 - 2 * part)));
        int letter = (int)(256 * Math.Min(1, age / Appear));
        double glowing = Math.Max(0, 1 - age / GlowTime);
        int glow = (int)(256 * glowing * glowing * Math.Min(1, age / Appear));
        // The head keeps changing its letters, and a few go on behind it.
        int seed = seeds[cell];
        int which = age < 0.4 || seed % 9 == 0 ? Math.Abs(seed + (int)(time * Change + (seed & 7)) * 7919) : seed;
        byte[] mask = masks[which % masks.Length], soft = glows[which % glows.Length];
        for (int y = top; y < bottom; y++)
        {
            int* from = source + y * width + left, to = target + y * stride + left;
            int m = (y - top) * cellWidth;
            for (int x = left; x < right; x++, m++)
            {
                int pixel = *from++;
                int blue = ((pixel & 255) * light) >> 8, green = ((pixel >> 8 & 255) * light) >> 8, red = ((pixel >> 16 & 255) * light) >> 8;
                if (glow > 0)
                {
                    int shine = glow * soft[m];
                    (red, green, blue) = (Math.Max(red, shine * GlowRed >> 16), Math.Max(green, shine * GlowGreen >> 16), Math.Max(blue, shine * GlowBlue >> 16));
                }
                int left2 = 65536 - letter * mask[m] * 257 / 256;
                *to++ = (blue * left2 >> 16) | (green * left2 >> 16) << 8 | (red * left2 >> 16) << 16;
            }
        }
    }

    static (int Width, int Height, byte[][] Masks, byte[][] Glows) last;

    /// <summary>How much of each pixel the letter covers, and the same blurred, for the light around it.</summary>
    static (byte[][], byte[][]) Draw(int width, int height)
    {
        if (last.Width == width && last.Height == height) return (last.Masks, last.Glows);
        var masks = new byte[Letters.Length][];
        var glows = new byte[Letters.Length][];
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
            glows[i] = Blur(mask, width, height, Math.Max(2, width / 5));
        }
        last = (width, height, masks, glows);
        return (masks, glows);
    }

    static byte[] Blur(byte[] mask, int width, int height, int radius)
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
                // Nothing is left of it at the border of its cell, or one would see the cells.
                double edge = Math.Min(Math.Min(x + 0.5, width - x - 0.5) / (width * 0.22), Math.Min(y + 0.5, height - y - 0.5) / (height * 0.16));
                soft[y * width + x] = sum / all * Math.Min(1, edge);
            }
        double most = Math.Max(1, soft.Max());
        return [.. soft.Select(s => (byte)(s / most * 255))];
    }
}
