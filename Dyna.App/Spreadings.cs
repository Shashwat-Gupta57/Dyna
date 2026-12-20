using System.Runtime.CompilerServices;

namespace Dyna.App;

/// <summary>The screen falls ill: from a few places on, block after block turns into one colour, fades and is gone, and infects those beside it.</summary>
sealed unsafe class Decaying : IFading
{
    const double Spread = 5.6, Ill = 0.6 /* before a block is gone */, Clean = 0.1;
    const int Block = 16, Places = 6;
    readonly int width, height, size, columns, rows;
    readonly int[] picture, colours;
    readonly float[] gone;

    public double Length => Clean + Ill + Spread + 0.1;

    public Decaying(int[] picture, int width, int height, double scale, int seed)
    {
        (this.picture, this.width, this.height) = (picture, width, height);
        size = Math.Clamp((int)(Block * scale), 4, Block); // in pixels; smaller only in the preview
        (columns, rows) = ((width + size - 1) / size, (height + size - 1) / size);
        (colours, gone) = (new int[columns * rows], new float[columns * rows]);
        Parallel.For(0, rows, row =>
        {
            for (int column = 0; column < columns; column++) colours[row * columns + column] = Average(column * size, row * size);
        });

        // Each block catches it from the neighbour that is ill first, some sooner and some later, which makes ragged growths.
        Array.Fill(gone, float.MaxValue);
        var random = new Random(seed);
        var next = new PriorityQueue<int, float>();
        for (int i = 0; i < Places; i++) next.Enqueue(random.Next(gone.Length), i == 0 ? 0 : random.NextSingle() * (columns + rows) * 0.12f);
        while (next.TryDequeue(out int at, out float when))
        {
            if (gone[at] <= when) continue;
            gone[at] = when;
            int column = at % columns, row = at / columns;
            foreach (var (x, y) in new[] { (column - 1, row), (column + 1, row), (column, row - 1), (column, row + 1) })
            {
                if (x < 0 || y < 0 || x >= columns || y >= rows || gone[y * columns + x] != float.MaxValue) continue;
                float hard = random.NextSingle();
                next.Enqueue(y * columns + x, when + 0.2f + 2.4f * hard * hard * hard);
            }
        }
        // In that order, but few at first and more and more later.
        var order = Enumerable.Range(0, gone.Length).OrderBy(i => gone[i]).ToArray();
        for (int i = 0; i < order.Length; i++) gone[order[i]] = (float)(Clean + Ill + Spread * Math.Pow((i + 1.0) / order.Length, 0.55));
    }

    int Average(int x0, int y0)
    {
        int red = 0, green = 0, blue = 0, count = 0;
        for (int y = y0; y < Math.Min(height, y0 + size); y++)
            for (int x = x0; x < Math.Min(width, x0 + size); x++, count++)
            {
                int pixel = picture[y * width + x];
                (red, green, blue) = (red + (pixel >> 16 & 255), green + (pixel >> 8 & 255), blue + (pixel & 255));
            }
        return red / count << 16 | green / count << 8 | blue / count;
    }

    public void Draw(double time, int* target, int stride)
    {
        nint to = (nint)target;
        Parallel.For(0, rows, row => Row((float)time, row, (int*)to, stride));
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)] // it is seldom used, so the first time has to be fast
    void Row(float time, int row, int* target, int stride)
    {
        for (int column = 0; column < columns; column++)
        {
            int i = row * columns + column, x0 = column * size, wide = Math.Min(size, width - x0);
            float ill = 1 - (gone[i] - time) / (float)Ill; // from 0, when it catches it, to 1
            int part = (int)(256 * Fading.Smooth(ill / 0.35)), dark = (int)(256 * Fading.Smooth((ill - 0.35) / 0.65));
            // It gets a bruise before it goes.
            int colour = Dust.Mix(Dust.Mix(colours[i], 0x5A1030, part * 2 / 5), 0, dark);
            for (int y = row * size, end = Math.Min(height, y + size); y < end; y++)
            {
                var from = picture.AsSpan(y * width + x0, wide);
                var to = new Span<int>(target + y * stride + x0, wide);
                if (ill <= 0) from.CopyTo(to);
                else if (ill >= 1) to.Clear();
                else if (part >= 256) to.Fill(colour);
                else for (int x = 0; x < wide; x++) to[x] = Dust.Mix(from[x], colour, part);
            }
        }
    }
}

/// <summary>
/// The room gets darker, a mirror ball comes down and turns. Its small warm spots wander over the screen as over a wall, and where they
/// have been, it melts away. When nothing is left, the light goes out and the ball is pulled up again.
/// </summary>
sealed unsafe class Disco : IFading
{
    const float Down = 1.7f, Work = 5.1f, Wait = 0.7f, Up = 1.3f;
    const float Turn = 0.42f /* radians a second */, Row = 0.085f /* between two rows of mirrors, in radians */, LastOn = 3.9f /* a mirror starts to shine */, Melt = 1.0f;
    const float Reach = 0.56f /* of what a spot takes, in rows; with more than a half, no gap is left */, Spot = 0.31f /* what is seen of it */, Uneven = 0.17f;
    const int Mirrors = 74 /* in a row; about as far apart as the rows */, RowsAbove = 8, Rows = 30, Beams = 1024;
    const float Between = MathF.Tau / Mirrors, Radius = 62, Deep = 200;
    readonly int width, height, size, columns, rows, seed;
    readonly float scale, radius, deep;
    readonly int[] picture;
    readonly float[] across, down, gone, starts, shifts, beams, towards, haze;

    public double Length => Down + Work + Wait + Up;

    public Disco(int[] picture, int width, int height, double scale, int seed)
    {
        (this.picture, this.width, this.height, this.seed, this.scale) = (picture, width, height, seed, (float)scale);
        (radius, deep) = (Radius * (float)scale, (float)Math.Min(Deep * scale, height / 3.0));
        size = Math.Max(1, (int)(2 * scale));
        (columns, rows) = ((width + size - 1) / size, (height + size - 1) / size);
        (across, down, gone, towards, haze) = (new float[columns * rows], new float[columns * rows], new float[columns * rows], new float[columns * rows], new float[columns * rows]);
        var random = new Random(seed);
        shifts = [.. Enumerable.Range(0, Rows).Select(_ => random.NextSingle() * Between)];
        starts = [.. Enumerable.Range(0, Rows * Mirrors).Select(_ => MathF.Pow(random.NextSingle(), 0.45f) * LastOn)];
        beams = [.. Enumerable.Range(0, Beams).Select(i =>
        {
            double angle = i * Math.Tau / Beams;
            double Around(double turns) => Dust.Noise(80 + turns * Math.Cos(angle), 80 + turns * Math.Sin(angle), seed);
            return (float)Math.Pow(0.6 * Around(11) + 0.4 * Around(27), 3);
        })];
        Parallel.For(0, rows, Prepare);
        // No hard edges: the ends of the traces run into each other.
        int soft = Math.Max(1, (int)(13 * scale / size));
        gone = Soften(Soften(gone, columns, rows, soft), rows, columns, soft);
    }

    /// <summary>How far it has turned, so long after it began. It gets going slowly.</summary>
    static float Turned(float since) => since <= 0 ? 0 : Turn * since * since / (since + 0.9f);

    /// <summary>The other way round.</summary>
    static float When(float turned) => (turned + MathF.Sqrt(turned * turned + 3.6f * Turn * turned)) / (2 * Turn);

    /// <summary>In which direction each place is, seen from the ball, and when the first spot gets there.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    void Prepare(int row)
    {
        float wall = 0.36f * width;
        for (int column = 0; column < columns; column++)
        {
            float x = (column + 0.5f) * size - width / 2f, y = (row + 0.5f) * size - deep, angle = MathF.Atan2(x, wall), high = MathF.Atan2(y, MathF.Sqrt(x * x + wall * wall));
            int i = row * columns + column;
            (across[i], down[i]) = (angle, high);
            float far = MathF.Sqrt(x * x + y * y);
            towards[i] = (MathF.Atan2(y, x) / MathF.Tau + 1) * Beams;
            haze[i] = MathF.Exp(-far / (0.3f * width)) * Math.Clamp(far / (radius * 1.6f) - 0.5f, 0, 1);
            float first = Work - Melt, line = high / Row + RowsAbove;
            for (int r = (int)MathF.Floor(line); r <= (int)MathF.Floor(line) + 1; r++)
            {
                float off = (line - r) / Reach;
                if ((uint)r >= Rows || MathF.Abs(off) >= 1) continue;
                float early = Between * Reach * MathF.Sqrt(1 - off * off); // its edge comes before its middle
                for (int m = 0; m < Mirrors; m++)
                {
                    float start = starts[r * Mirrors + m];
                    if (start >= first) continue;
                    // Under it when it starts to shine, or reached by it later.
                    float behind = Turned(start) - (angle - early - shifts[r] - m * Between);
                    behind -= MathF.Floor(behind / MathF.Tau) * MathF.Tau;
                    float hit = behind <= 2 * early ? start : When(Turned(start) + MathF.Tau - behind);
                    if (hit < first) first = hit;
                }
            }
            gone[i] = first;
        }
    }

    /// <summary>Along the lines, and gives them back as columns.</summary>
    static float[] Soften(float[] from, int width, int height, int radius)
    {
        var to = new float[from.Length];
        Parallel.For(0, height, y =>
        {
            float sum = 0;
            for (int i = -radius; i <= radius; i++) sum += from[y * width + Math.Clamp(i, 0, width - 1)];
            for (int x = 0; x < width; x++)
            {
                to[x * height + y] = sum / (2 * radius + 1);
                sum += from[y * width + Math.Min(width - 1, x + radius + 1)] - from[y * width + Math.Max(0, x - radius)];
            }
        });
        return to;
    }

    public void Draw(double time, int* target, int stride)
    {
        if (time <= 0) { Moving.Copy(picture, width, height, target, stride); return; }
        if (time >= Length) { Moving.Clear(width, height, target, stride); return; }
        nint to = (nint)target;
        Parallel.For(0, rows, row => Wall((float)time, row, (int*)to, stride));
        float lifted = Fading.Smooth((time - Down - Work - Wait * 0.6) / Up), settled = Fading.Smooth(Math.Pow(Math.Min(1, time / Down), 0.8));
        float top = -radius * 1.4f, middle = top + (deep - top) * settled * (1 - lifted);
        // It swings a little as it comes to rest.
        float swing = 13 * scale * settled * (1 - lifted) * MathF.Exp(-0.75f * (float)time) * MathF.Sin(2.3f * (float)time);
        int last = Math.Min(height, (int)(middle + radius) + 2);
        Parallel.For(0, Math.Max(0, last), y => Ball((float)time, y, middle, swing, (int*)to + y * stride));
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    void Wall(float time, int row, int* target, int stride)
    {
        float since = time - Down * 0.85f, turned = Turned(since), power = Fading.Smooth(since / 1.1) * (1 - Fading.Smooth((time - Down - Work) / Wait));
        float room = 1 - 0.45f * Fading.Smooth((time - 0.25) / 1.7), turnedBeams = turned / MathF.Tau * Beams;
        int y0 = row * size, high = Math.Min(size, height - y0);
        for (int column = 0; column < columns; column++)
        {
            int i = row * columns + column, x0 = column * size, wide = Math.Min(size, width - x0);
            float left = 1 - Fading.Smooth((since - gone[i]) / Melt), spot = 0, warmth = 0.7f;
            if (power > 0)
            {
                float line = down[i] / Row + RowsAbove, place = (across[i] - shifts[Math.Clamp((int)(line + 0.5f), 0, Rows - 1)] - turned) / Between;
                int r = (int)(line + 0.5f), nearest = (int)MathF.Round(place), mirror = r * Mirrors + (nearest % Mirrors + Mirrors) % Mirrors;
                if ((uint)r < Rows)
                {
                    uint chance = Dust.Hash(mirror, 3, seed);
                    float x = place - nearest - ((chance & 255) / 255f - 0.5f) * 2 * Uneven, y = line - r - ((chance >> 8 & 255) / 255f - 0.5f) * 2 * Uneven, inside = 1 - (x * x + y * y) / (Spot * Spot);
                    if (inside > 0)
                    {
                        spot = inside * inside * (3 - 2 * inside) * Fading.Smooth((since - starts[mirror]) / 0.6) * power * (0.45f + 0.55f * (chance >> 16 & 255) / 255f);
                        warmth = (chance >> 24) / 255f;
                    }
                }
            }
            // The beams are seen in the air, the spots on what is still there. On nothing, they are only a hint.
            float beam = power > 0 ? Beam(towards[i] - turnedBeams) * haze[i] * power * 85 : 0, shine = spot * (34 + 92 * left) + beam;
            float keep = left * room * (1 + 0.9f * spot), red = shine * (0.86f + 0.14f * warmth), green = shine * 0.91f, blue = shine * (1 - 0.24f * warmth);
            for (int y = y0; y < y0 + high; y++)
                for (int x = x0; x < x0 + wide; x++)
                {
                    int pixel = picture[y * width + x];
                    target[y * stride + x] = Math.Min(255, (int)((pixel >> 16 & 255) * keep + red)) << 16 | Math.Min(255, (int)((pixel >> 8 & 255) * keep + green)) << 8 | Math.Min(255, (int)((pixel & 255) * keep + blue));
                }
        }
    }

    float Beam(float at)
    {
        int left = (int)MathF.Floor(at);
        float part = at - left;
        return beams[(left % Beams + Beams) % Beams] * (1 - part) + beams[((left + 1) % Beams + Beams) % Beams] * part;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    void Ball(float time, int y, float middle, float swing, int* to)
    {
        float centre = width / 2f + swing * Math.Clamp(y / MathF.Max(1, middle), 0, 1), cord = MathF.Max(0.8f, 0.9f * scale); // the cord slants with it
        if (y < middle - radius)
            for (int x = (int)(centre - cord - 1); x <= centre + cord + 1; x++)
                to[x] = Dust.Mix(to[x], 0x77797F, (int)(256 * Math.Clamp(cord + 0.5f - MathF.Abs(x - centre), 0, 1)));
        if (y >= middle - radius - 6 * scale && y < middle - radius + 3 * scale)
            for (int x = (int)(centre - 8 * scale); x <= centre + 8 * scale; x++) to[x] = 0x3A3B40 + 0x010101 * (int)(90 * MathF.Pow(1 - MathF.Abs(x - centre) / (9 * scale), 2));
        float turned = Turned(time - Down * 0.85f) + time * 0.12f, up = (y + 0.5f - middle) / radius, half = 1 - up * up;
        if (half <= 0) return;
        float lat = MathF.Asin(Math.Clamp(up, -1, 1)), tile = 0.145f;
        int line = (int)MathF.Floor(lat / tile);
        float round = MathF.Max(4, MathF.Round(MathF.Tau * MathF.Cos((line + 0.5f) * tile) / tile)), seamY = MathF.Abs(lat / tile - line - 0.5f);
        int edge = (int)(MathF.Sqrt(half) * radius);
        for (int x = Math.Max(0, (int)centre - edge); x <= Math.Min(width - 1, (int)centre + edge); x++)
        {
            float side = (x - centre) / radius, front = half - side * side;
            if (front <= 0) continue;
            front = MathF.Sqrt(front);
            float around = (MathF.Atan2(side, front) - turned) / MathF.Tau * round, number = MathF.Floor(around), seamX = MathF.Abs(around - number - 0.5f);
            uint chance = Dust.Hash((int)((number % round + round) % round), line + 50, seed);
            // Each mirror is tilted a little differently. Most show the dark room, some a lamp, and those flare up as they pass it.
            float tiltX = side + ((chance & 255) / 255f - 0.5f) * 0.42f, tiltY = up + ((chance >> 8 & 255) / 255f - 0.5f) * 0.42f;
            float lampX = tiltX + 0.38f, lampY = tiltY + 0.42f, lamp = MathF.Exp(-(lampX * lampX + lampY * lampY) * 9), other = MathF.Exp(-((tiltX - 0.5f) * (tiltX - 0.5f) + (tiltY - 0.15f) * (tiltY - 0.15f)) * 16);
            float room = 0.16f + 0.2f * front + 0.16f * MathF.Sin(tiltX * 6 + (chance >> 16 & 255) / 50f) * front, light = Math.Clamp(room + 1.15f * lamp + 0.55f * other, 0.03f, 1.3f);
            float shade = (seamX > 0.45f || seamY > 0.45f ? 0.32f : 1) * (0.45f + 0.55f * front) * 235 * light;
            int pixel = Math.Min(255, (int)(shade * (0.93f + 0.1f * lamp))) << 16 | Math.Min(255, (int)(shade * 0.95f)) << 8 | Math.Min(255, (int)(shade * (1.02f - 0.16f * lamp)));
            to[x] = Dust.Mix(to[x], pixel, (int)(256 * Math.Clamp(front * front * radius / 2, 0, 1))); // a smooth edge
        }
    }
}
