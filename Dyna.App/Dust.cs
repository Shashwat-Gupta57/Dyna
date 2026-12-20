using System.Runtime.CompilerServices;

namespace Dyna.App;

/// <summary>A way for the screen to go dark. What it looks like depends only on the time, so it can run backwards just as well.</summary>
unsafe interface IFading
{
    /// <summary>In seconds, until everything is dark.</summary>
    double Length { get; }
    /// <param name="target">Has to hold the picture before the first time.</param>
    void Draw(double time, int* target, int stride);
}

/// <summary>
/// The picture turns to dust from the top left corner on. Before a place dissolves it blurs, then its grains are carried off in
/// streams, spread and fade. The picture is only in memory.
/// </summary>
sealed unsafe class Dust : IFading
{
    const double Sweep = 4.2 /* until the far corner dissolves */, Ragged = 1.3 /* how uneven the edge is */, Scatter = 0.45 /* of single grains */;
    const double Soften = 0.8, Shortest = 0.7, Longest = 2.1 /* a grain is in the air */;

    /// <summary>When a grain leaves, for how long it flies, and where to, in pixels after a second.</summary>
    readonly record struct Grain(float Start, float Life, float X, float Y, float Blurs);

    readonly int width, height, size, columns, rows;
    readonly int[] picture, blurred;
    readonly Grain[] grains;

    public double Length => Sweep + Ragged + Scatter + Longest;

    /// <param name="picture">Blue, green, red and an unused byte for each pixel.</param>
    /// <param name="scale">Of the monitor, 1 for 100%.</param>
    public Dust(int[] picture, int width, int height, double scale, int seed)
    {
        (this.picture, this.width, this.height) = (picture, width, height);
        size = Math.Max(2, (int)Math.Round(2 * scale, MidpointRounding.ToZero));
        (columns, rows) = ((width + size - 1) / size, (height + size - 1) / size);
        blurred = Blur(Blur(picture, width, height, (int)(5 * scale)), height, width, (int)(5 * scale)); // each turns it by a quarter
        grains = new Grain[columns * rows];
        double cell = size / scale; // so that it looks the same on every monitor
        Parallel.For(0, rows, row =>
        {
            for (int column = 0; column < columns; column++)
            {
                double x = column * cell, y = row * cell;
                double far = ((column + 0.5) / columns + (row + 0.5) / rows) / 2;
                double edge = Sweep * far + Ragged * (0.65 * Noise(x / 170, y / 170, seed) + 0.35 * Noise(x / 45, y / 45, seed + 1));
                uint chance = Hash(column, row, seed + 2);
                double a = (chance & 1023) / 1023.0, b = (chance >> 10 & 1023) / 1023.0, c = (chance >> 20 & 1023) / 1023.0;
                // Neighbours fly nearly the same way, which makes streams. Up and away over what is dark already.
                double streamX = Noise(x / 120, y / 120, seed + 3) - 0.5 + 0.6 * (Noise(x / 32, y / 32, seed + 4) - 0.5);
                double streamY = Noise(x / 120, y / 120, seed + 5) - 0.5 + 0.6 * (Noise(x / 32, y / 32, seed + 6) - 0.5);
                grains[row * columns + column] = new((float)(edge + Scatter * a), (float)(Shortest + (Longest - Shortest) * b * b),
                    (float)((-45 + 190 * streamX + 34 * (c - 0.5)) * scale), (float)((-80 + 190 * streamY + 34 * (a - 0.5)) * scale), (float)Math.Max(0, edge - Soften)); // it begins with the sharp picture
            }
        });
    }

    public void Draw(double time, int* target, int stride)
    {
        nint at = (nint)target;
        Parallel.For(0, rows, row => Rest((float)time, row, (int*)at, stride));
        // Two threads may meet at one pixel. Then one grain is missing there for one picture, which nobody sees.
        Parallel.For(0, rows, row => Fly((float)time, row, (int*)at, stride));
    }

    /// <summary>What hasn't dissolved yet, sharp or blurring, and darkness where the grains have left.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)] // it is seldom used, so the first time has to be fast
    void Rest(float time, int row, int* target, int stride)
    {
        fixed (int* sharp = picture, soft = blurred)
        fixed (Grain* line = &grains[row * columns])
            for (int y = row * size, end = Math.Min(height, y + size); y < end; y++)
            {
                int* from = sharp + y * width, dim = soft + y * width, to = target + y * stride;
                for (int column = 0, x = 0; column < columns; column++)
                {
                    int stop = Math.Min(width, x + size), part = (int)((time - line[column].Blurs) / (float)Soften * 256);
                    if (time >= line[column].Start && time > 0) for (; x < stop; x++) to[x] = 0;
                    else if (part <= 0) for (; x < stop; x++) to[x] = from[x];
                    else for (part = Math.Min(256, part); x < stop; x++) to[x] = Mix(from[x], dim[x], part);
                }
            }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    void Fly(float time, int row, int* target, int stride)
    {
        int middle = Math.Min(height - 1, row * size + size / 2);
        for (int column = 0; column < columns; column++)
        {
            ref readonly var grain = ref grains[row * columns + column];
            float age = time - grain.Start;
            if (age <= 0 || age >= grain.Life) continue;
            float left = 1 - age / grain.Life, way = age * MathF.Sqrt(age); // it is picked up slowly
            // Later it is wider and thinner, so that the dust gets blurred too.
            int wide = age > grain.Life * 0.45f ? size * 2 : size;
            int strength = (int)(256 * MathF.Min(1, left * 1.5f) * (wide > size ? 0.42f : 0.95f));
            int x = column * size + (int)MathF.Round(grain.X * way), y = row * size + (int)MathF.Round(grain.Y * way);
            int colour = blurred[middle * width + Math.Min(width - 1, column * size + size / 2)];
            for (int line = Math.Max(0, y), bottom = Math.Min(height, y + wide); line < bottom; line++)
                for (int i = Math.Max(0, x), right = Math.Min(width, x + wide); i < right; i++)
                    target[line * stride + i] = Mix(target[line * stride + i], colour, strength);
        }
    }

    /// <param name="part">Of the second, up to 256.</param>
    internal static int Mix(int first, int second, int part)
    {
        uint a = (uint)first, b = (uint)second, p = (uint)part, q = 256 - p;
        return (int)(((a & 0xFF00FF) * q + (b & 0xFF00FF) * p) >> 8 & 0xFF00FF | ((a & 0xFF00) * q + (b & 0xFF00) * p) >> 8 & 0xFF00);
    }

    /// <summary>Blurs along the lines, twice for a soft look, and gives the picture back with lines and columns swapped.</summary>
    internal static int[] Blur(int[] from, int width, int height, int radius)
    {
        var to = new int[from.Length];
        Parallel.For(0, height, y =>
        {
            int[] line = from.AsSpan(y * width, width).ToArray(), next = new int[width];
            for (int turn = 0; turn < 2; turn++, (line, next) = (next, line))
            {
                int red = 0, green = 0, blue = 0, all = 2 * radius + 1;
                void Add(int pixel, int times) => (red, green, blue) = (red + (pixel >> 16 & 255) * times, green + (pixel >> 8 & 255) * times, blue + (pixel & 255) * times);
                for (int i = -radius; i <= radius; i++) Add(line[Math.Clamp(i, 0, width - 1)], 1);
                for (int x = 0; x < width; x++)
                {
                    next[x] = red / all << 16 | green / all << 8 | blue / all;
                    Add(line[Math.Min(width - 1, x + radius + 1)], 1);
                    Add(line[Math.Max(0, x - radius)], -1);
                }
            }
            for (int x = 0; x < width; x++) to[x * height + y] = line[x];
        });
        return to;
    }

    internal static uint Hash(int x, int y, int seed)
    {
        uint h = (uint)x * 374761393 + (uint)y * 668265263 + (uint)seed * 2246822519;
        h = (h ^ h >> 13) * 1274126177;
        return h ^ h >> 16;
    }

    /// <summary>Random, but without jumps: from 0 to 1.</summary>
    internal static double Noise(double x, double y, int seed)
    {
        int left = (int)x, top = (int)y;
        double u = x - left, v = y - top;
        (u, v) = (u * u * (3 - 2 * u), v * v * (3 - 2 * v));
        double At(int dx, int dy) => (Hash(left + dx, top + dy, seed) & 65535) / 65535.0;
        double above = At(0, 0) + (At(1, 0) - At(0, 0)) * u, below = At(0, 1) + (At(1, 1) - At(0, 1)) * u;
        return above + (below - above) * v;
    }
}
