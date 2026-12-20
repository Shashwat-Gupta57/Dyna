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
/// A mirror ball comes down and turns. Its spots of light wander over the screen as on a wall, and what they touch is gone. When
/// nothing is left, it is pulled up again.
/// </summary>
sealed unsafe class Disco : IFading
{
    const float Down = 1.2f, Work = 4.9f, Wait = 0.35f, Up = 0.9f;
    const float Turn = 0.6f /* radians a second */, Row = 0.14f /* between two rows of mirrors, in radians */, LastOn = 4f /* a mirror starts to shine */;
    const float Reach = 0.56f /* of a spot, in rows; with more than a half, no gap is left */, Vanish = 0.16f;
    const int Mirrors = 45 /* in a row; about as far apart as the rows */, RowsAbove = 5, Rows = 18;
    const float Between = MathF.Tau / Mirrors, Radius = 62, Deep = 200;
    static readonly int[] lights = [0xFF4FA3, 0x4FC3FF, 0xFFD54F, 0x7CFF8A, 0xB78CFF, 0xFFFFFF, 0xFF8A50];
    readonly int width, height, size, columns, rows, seed;
    readonly float scale, radius, deep;
    readonly int[] picture;
    readonly float[] across, down, gone, starts, shifts;

    public double Length => Down + Work + Wait + Up;

    public Disco(int[] picture, int width, int height, double scale, int seed)
    {
        (this.picture, this.width, this.height, this.seed, this.scale) = (picture, width, height, seed, (float)scale);
        (radius, deep) = (Radius * (float)scale, (float)Math.Min(Deep * scale, height / 3.0));
        size = Math.Max(1, (int)(2 * scale));
        (columns, rows) = ((width + size - 1) / size, (height + size - 1) / size);
        (across, down, gone) = (new float[columns * rows], new float[columns * rows], new float[columns * rows]);
        var random = new Random(seed);
        shifts = [.. Enumerable.Range(0, Rows).Select(_ => random.NextSingle() * Between)];
        starts = [.. Enumerable.Range(0, Rows * Mirrors).Select(_ => MathF.Pow(random.NextSingle(), 0.4f) * LastOn)];
        Parallel.For(0, rows, Prepare);
    }

    /// <summary>How far it has turned, so long after it began. It gets going slowly.</summary>
    static float Turned(float since) => since <= 0 ? 0 : Turn * since * since / (since + 0.5f);

    /// <summary>The other way round.</summary>
    static float When(float turned) => (turned + MathF.Sqrt(turned * turned + 2 * Turn * turned)) / (2 * Turn);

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
            float first = Work - Vanish, line = high / Row + RowsAbove;
            for (int r = (int)MathF.Floor(line); r <= (int)MathF.Floor(line) + 1; r++)
            {
                float off = (line - r) / Reach;
                if ((uint)r >= Rows || MathF.Abs(off) >= 1) continue;
                float early = Between * Reach * MathF.Sqrt(1 - off * off); // its edge comes before its middle
                for (int m = 0; m < Mirrors; m++)
                {
                    float start = starts[r * Mirrors + m], from = angle - early - shifts[r] - m * Between, already = Turned(start);
                    from -= MathF.Floor(from / MathF.Tau) * MathF.Tau;
                    // Under it when it starts to shine, or reached by it later.
                    float behind = already - from;
                    behind -= MathF.Floor(behind / MathF.Tau) * MathF.Tau;
                    float hit = behind <= 2 * early ? start : When(already + MathF.Tau - behind);
                    if (hit < first) first = hit;
                }
            }
            gone[i] = Down + first;
        }
    }

    public void Draw(double time, int* target, int stride)
    {
        if (time <= 0) { Moving.Copy(picture, width, height, target, stride); return; }
        if (time >= Length) { Moving.Clear(width, height, target, stride); return; }
        nint to = (nint)target;
        Parallel.For(0, rows, row => Wall((float)time, row, (int*)to, stride));
        float lifted = Fading.Smooth((time - Down - Work - Wait) / Up), settled = 1 - MathF.Pow(1 - (float)Math.Clamp(time / (Down * 0.9), 0, 1), 3);
        float top = -radius * 1.3f, middle = top + (deep - top) * settled * (1 - lifted);
        int first = Math.Max(0, (int)(middle - radius) - 1), last = Math.Min(height, (int)(middle + radius) + 2);
        Parallel.For(0, Math.Max(0, last), y => Ball((float)time, y, middle, (int*)to + y * stride, y >= first));
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    void Wall(float time, int row, int* target, int stride)
    {
        float since = time - Down, turned = Turned(since), power = Fading.Smooth(since / 0.3) * (1 - Fading.Smooth((since - Work) / Wait));
        int y0 = row * size, high = Math.Min(size, height - y0);
        for (int column = 0; column < columns; column++)
        {
            int i = row * columns + column, x0 = column * size, wide = Math.Min(size, width - x0);
            int left = (int)(256 * (1 - Math.Clamp((time - gone[i]) / Vanish, 0, 1)));
            float bright = 0;
            int light = 0;
            if (power > 0)
            {
                float line = down[i] / Row + RowsAbove;
                for (int r = (int)MathF.Floor(line); r <= (int)MathF.Floor(line) + 1; r++)
                {
                    float off = (line - r) / Reach;
                    if ((uint)r >= Rows || MathF.Abs(off) >= 1) continue;
                    float place = (across[i] - shifts[r] - turned) / Between, nearest = MathF.Round(place), beside = (place - nearest) / Reach;
                    float inside = 1 - off * off - beside * beside;
                    if (inside <= 0) continue;
                    int mirror = r * Mirrors + (((int)nearest % Mirrors) + Mirrors) % Mirrors;
                    float strength = Fading.Smooth(inside * 1.7f) * Math.Clamp((since - starts[mirror]) / 0.15f, 0, 1) * power;
                    if (strength > bright) (bright, light) = (strength, lights[mirror * 5 % lights.Length]);
                }
            }
            if (left == 256 && bright == 0)
            {
                for (int y = y0; y < y0 + high; y++) picture.AsSpan(y * width + x0, wide).CopyTo(new(target + y * stride + x0, wide));
                continue;
            }
            // On the screen the light is strong. Where nothing is left, there is only a shimmer.
            int shimmer = Dust.Mix(0, light, (int)(120 * bright)), cover = (int)(220 * MathF.Min(1, bright * 1.6f));
            for (int y = y0; y < y0 + high; y++)
                for (int x = x0; x < x0 + wide; x++)
                    target[y * stride + x] = left == 0 ? shimmer : Dust.Mix(shimmer, bright > 0 ? Dust.Mix(picture[y * width + x], light, cover) : picture[y * width + x], left);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    void Ball(float time, int y, float middle, int* to, bool isBall)
    {
        int centre = width / 2;
        float cord = MathF.Max(1, 1.3f * scale);
        if (y < middle - radius)
            for (int x = (int)(centre - cord); x <= centre + cord; x++) to[x] = 0x8A8D96;
        // What holds it.
        if (y >= middle - radius - 7 * scale && y < middle - radius + 3 * scale)
            for (int x = (int)(centre - 9 * scale); x <= centre + 9 * scale; x++) to[x] = 0x5D6068 + 0x010101 * (int)(60 * (1 - MathF.Abs(x - centre) / (9 * scale)));
        if (!isBall) return;
        float turned = Turned(time - Down) * 2.2f + time * 0.15f, up = (y + 0.5f - middle) / radius, half = 1 - up * up;
        if (half <= 0) return;
        float lat = MathF.Asin(Math.Clamp(up, -1, 1)), tile = 0.19f;
        int line = (int)MathF.Floor(lat / tile);
        float lineCentre = (line + 0.5f) * tile, round = MathF.Max(4, MathF.Round(MathF.Tau * MathF.Cos(lineCentre) / tile)), seamY = MathF.Abs(lat / tile - line - 0.5f);
        int edge = (int)(MathF.Sqrt(half) * radius);
        for (int x = Math.Max(0, centre - edge); x <= Math.Min(width - 1, centre + edge); x++)
        {
            float side = (x - centre) / radius, front = half - side * side;
            if (front <= 0) continue;
            front = MathF.Sqrt(front);
            float around = (MathF.Atan2(side, front) - turned) / MathF.Tau * round;
            float number = MathF.Floor(around), seamX = MathF.Abs(around - number - 0.5f);
            uint chance = Dust.Hash((int)((number % round + round) % round), line + 50, seed);
            // Each mirror is tilted a little differently, so they flash one after the other.
            float tiltX = side + ((chance & 255) / 255f - 0.5f) * 0.5f, tiltY = up + ((chance >> 8 & 255) / 255f - 0.5f) * 0.5f;
            float lit = Math.Clamp(0.28f + 0.5f * (-0.5f * tiltX - 0.65f * tiltY + 0.55f * front), 0.05f, 1), flash = MathF.Max(0, MathF.Sin(tiltX * 9 + tiltY * 7 + (chance >> 16 & 255) / 40f));
            flash = flash * flash * flash * flash * flash * flash * front;
            float grey = 235 * lit + 30;
            int colour = lights[(chance >> 24) % (uint)lights.Length];
            float red = grey * 0.93f, green = grey * 0.95f, blue = grey;
            (red, green, blue) = (red + ((colour >> 16 & 255) * 1.15f - red) * flash, green + ((colour >> 8 & 255) * 1.15f - green) * flash, blue + ((colour & 255) * 1.15f - blue) * flash);
            float shade = (seamX > 0.43f || seamY > 0.43f ? 0.28f : 1) * (0.35f + 0.65f * front);
            int pixel = Math.Clamp((int)(red * shade), 0, 255) << 16 | Math.Clamp((int)(green * shade), 0, 255) << 8 | Math.Clamp((int)(blue * shade), 0, 255);
            to[x] = Dust.Mix(to[x], pixel, (int)(256 * Math.Clamp(front * radius * front / 2, 0, 1))); // a smooth edge
        }
    }
}
