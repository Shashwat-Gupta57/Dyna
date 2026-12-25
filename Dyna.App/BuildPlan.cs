using System.Numerics;

namespace Dyna.App;

/// <summary>What an app's window consists of, found only from its pixels, so it works for every app: large panes, writing and icons, each with the colour behind it.</summary>
/// <param name="Colour">Behind most of it.</param>
/// <param name="Cells">The coarse colours, to see whether the app is still changing.</param>
sealed record Parts(int Colour, List<(Area Box, int Colour)> Panes, List<Part> Texts, List<Part> Icons, int[] Cells)
{
    const int Most = 600, MostIcons = 150;

    /// <summary>Nothing has changed but a cursor or a small picture, and there is something below the title bar.</summary>
    public bool IsSettled(Parts? before, float scale) =>
        before?.Cells.Length == Cells.Length && Cells.Zip(before.Cells).Count(c => Far(c.First, c.Second) > 30) <= Cells.Length / 40
        && (Texts.Any(t => t.Box.Y > 48 * scale) || Icons.Any(i => i.Box.Y > 48 * scale));

    static int Far(int a, int b) => Math.Abs((a >> 16 & 255) - (b >> 16 & 255)) + Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) + Math.Abs((a & 255) - (b & 255));

    /// <summary>
    /// First the backgrounds: cells whose main colours are alike and that touch are one region. Then the ink: what differs clearly from its region.
    /// Ink close together on a row joins up, and touching ink is one piece. As tall as a line of text, it is writing, or an icon when about square;
    /// smaller ones are specks, taller ones pictures, which come with their pane. The ink is found as in Stanex.
    /// </summary>
    public static Parts Read(ReadOnlySpan<int> pixels, int width, int height, float scale)
    {
        int cell = Math.Max(8, (int)(14 * scale)), columns = (width + cell - 1) / cell, rows = (height + cell - 1) / cell;
        var cells = new int[columns * rows];
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
                cells[row * columns + column] = MainColour(pixels, width, column * cell, row * cell, Math.Min(width, (column + 1) * cell), Math.Min(height, (row + 1) * cell));

        var (region, regions) = Regions(cells, columns, rows);
        int largest = Enumerable.Range(0, regions.Count).MaxBy(i => regions[i].Cells);

        var panes = new List<(Area Box, int Colour)>();
        foreach (var r in regions.Where((_, i) => i != largest).OrderByDescending(r => r.Cells))
        {
            int x = r.Left * cell, y = r.Top * cell;
            var box = new Area(x, y, Math.Min(width, (r.Right + 1) * cell) - x, Math.Min(height, (r.Bottom + 1) * cell) - y);
            double share = (double)box.Width * box.Height / width / height;
            bool isFull = r.Cells >= 0.7 * (r.Right - r.Left + 1) * (r.Bottom - r.Top + 1);
            if (isFull && share is >= 0.03 and <= 0.85 && panes.Count < 6 && panes.All(p => Overlap(p.Box, box) == 0)) panes.Add((box, r.Colour));
        }

        // Ink on each row, gaps of a few pixels bridged, as between letters.
        int gap = (int)Math.Ceiling(6 * scale);
        var runs = new List<(int Y, int From, int To, int Region)>();
        var first = new int[height + 1];
        for (int y = 0; y < height; y++)
        {
            first[y] = runs.Count;
            int start = -1, last = -1, of = -1, rowOf = y / cell * columns;
            for (int x = 0; x < width; x++)
            {
                int at = region[rowOf + x / cell];
                if (Far(pixels[y * width + x], regions[at].Colour) <= 60) continue;
                if (start >= 0 && (x - last > gap || at != of)) { runs.Add((y, start, last, of)); start = -1; }
                if (start < 0) (start, of) = (x, at);
                last = x;
            }
            if (start >= 0) runs.Add((y, start, last, of));
        }
        first[height] = runs.Count;

        var parent = Enumerable.Range(0, runs.Count).ToArray();
        int Root(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        for (int y = 1; y < height; y++)
            for (int a = first[y - 1], b = first[y]; a < first[y] && b < first[y + 1];)
            {
                if (runs[a].To >= runs[b].From && runs[b].To >= runs[a].From && runs[a].Region == runs[b].Region) parent[Root(a)] = Root(b);
                if (runs[a].To < runs[b].To) a++; else b++;
            }

        var pieces = new Dictionary<int, (int Left, int Top, int Right, int Bottom, int Region)>();
        for (int i = 0; i < runs.Count; i++)
        {
            var (y, from, to, of) = runs[i];
            pieces[Root(i)] = pieces.TryGetValue(Root(i), out var p) ? (Math.Min(p.Left, from), p.Top, Math.Max(p.Right, to), y, of) : (from, y, to, y, of);
        }
        var (texts, icons) = (new List<Part>(), new List<Part>());
        foreach (var p in pieces.Values.OrderBy(p => p.Top).ThenBy(p => p.Left))
        {
            var box = new Area(p.Left, p.Top, p.Right - p.Left + 1, p.Bottom - p.Top + 1);
            if (box.Height < 5 * scale || box.Width < 3 * scale || box.Height > 40 * scale) continue;
            int pane = panes.FindIndex(q => Overlap(q.Box, box) > 0);
            if (pane >= 0 && Overlap(panes[pane].Box, box) < box.Width * box.Height) continue; // on the line between two
            bool isIcon = box.Height >= 12 * scale && box.Width <= box.Height * 1.6;
            if (isIcon && icons.Count < MostIcons) icons.Add(new(box, regions[p.Region].Colour, pane + 1));
            else if (!isIcon && texts.Count < Most) texts.Add(new(box, regions[p.Region].Colour, pane + 1));
        }
        return new(regions[largest].Colour, panes, texts, icons, cells);
    }

    static long Overlap(Area a, Area b) =>
        (long)Math.Max(0, Math.Min(a.X + a.Width, b.X + b.Width) - Math.Max(a.X, b.X)) * Math.Max(0, Math.Min(a.Y + a.Height, b.Y + b.Height) - Math.Max(a.Y, b.Y));

    /// <summary>Which region each cell is in. Those smaller than six cells belong to the one before them: they are the inside of an icon or a button.</summary>
    static (int[] Region, List<(int Colour, int Cells, int Left, int Top, int Right, int Bottom)> All) Regions(int[] cells, int columns, int rows)
    {
        var region = new int[cells.Length];
        Array.Fill(region, -1);
        var all = new List<(int, int, int, int, int, int)>();
        var open = new Stack<int>();
        var members = new List<int>();
        for (int seed = 0; seed < cells.Length; seed++)
        {
            if (region[seed] >= 0) continue;
            members.Clear();
            var (left, top, right, bottom) = (columns, rows, 0, 0);
            var colours = new Dictionary<int, int>();
            open.Push(seed);
            region[seed] = all.Count;
            while (open.TryPop(out int at))
            {
                members.Add(at);
                var (x, y) = (at % columns, at / columns);
                (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
                colours[cells[at]] = colours.GetValueOrDefault(cells[at]) + 1;
                if (x > 0) Look(at - 1);
                if (x < columns - 1) Look(at + 1);
                if (y > 0) Look(at - columns);
                if (y < rows - 1) Look(at + columns);
            }
            if (members.Count < 6 && all.Count > 0)
            {
                int next = seed % columns > 0 ? region[seed - 1] : region[seed - columns];
                foreach (int m in members) region[m] = next;
            }
            else all.Add((colours.MaxBy(c => c.Value).Key, members.Count, left, top, right, bottom));

            void Look(int at)
            {
                if (region[at] >= 0 || Far(cells[at], cells[seed]) > 14) return; // a sidebar is often only a little darker
                region[at] = all.Count;
                open.Push(at);
            }
        }
        return (region, all);
    }

    /// <summary>The colour that is there most often, looked at in every other pixel.</summary>
    static int MainColour(ReadOnlySpan<int> pixels, int width, int left, int top, int right, int bottom)
    {
        Span<short> keys = stackalloc short[32], counts = stackalloc short[32];
        Span<int> seen = stackalloc int[32];
        int kinds = 0, best = 0;
        for (int y = top; y < bottom; y += 2)
            for (int x = left; x < right; x += 2)
            {
                int c = pixels[y * width + x];
                short key = (short)((c >> 20 & 15) << 8 | (c >> 12 & 15) << 4 | c >> 4 & 15);
                int i = keys[..kinds].IndexOf(key);
                if (i < 0)
                {
                    if (kinds == 32) continue;
                    (keys[i = kinds++], seen[i]) = (key, c);
                }
                if (++counts[i] > counts[best]) best = i;
            }
        return seen[best] & 0xFFFFFF;
    }
}

/// <param name="Layer">0 for the window itself, 1 for the first pane, and so on.</param>
readonly record struct Part(Area Box, int Colour, int Layer);

/// <summary>One way of an agent, in ms.</summary>
/// <param name="IsSteady">At one speed, as while typing; otherwise it starts and stops softly.</param>
readonly record struct Way(double Start, double End, Vector2 From, Vector2 To, bool IsSteady = false, bool Types = false);

/// <summary>When which agent does what: panes are dragged out, then writing is typed line by line and icons are put in, each by whoever is there first.</summary>
sealed class BuildPlan
{
    public const double Wipe = 260;
    const double Drag = 300, Longest = 1700;

    public required List<Way>[] Ways { get; init; }
    public required (double Start, double End, int Agent)[] Panes { get; init; }
    public required (double Start, double End)[] Texts { get; init; }
    public required double[] Icons { get; init; }
    public double Length { get; private set; }

    /// <summary>As in Stanex: quicker the closer it is.</summary>
    public static double Travel(Vector2 from, Vector2 to, float scale) => Math.Clamp(180 + Vector2.Distance(from, to) / scale * 0.3, 180, 480);

    /// <param name="origin">Of the window; the parts are inside it.</param>
    /// <param name="agents">Where they are now.</param>
    public static BuildPlan Make(Parts parts, Vector2 origin, IReadOnlyList<Vector2> agents, float scale)
    {
        var plan = new BuildPlan
        {
            Ways = [.. agents.Select(_ => new List<Way>())], Panes = new (double, double, int)[parts.Panes.Count],
            Texts = new (double, double)[parts.Texts.Count], Icons = new double[parts.Icons.Count],
        };
        var at = agents.ToArray();
        var free = new double[at.Length];
        var ready = new double[parts.Panes.Count + 1]; // when something can be put into a layer
        ready[0] = Wipe;

        for (int i = 0; i < parts.Panes.Count; i++)
        {
            var box = parts.Panes[i].Box;
            var from = origin + new Vector2(box.X, box.Y);
            int a = Come(from, Wipe * 0.6);
            plan.Panes[i] = (free[a], free[a] + Drag, a);
            Go(a, from + new Vector2(box.Width, box.Height), Drag);
            ready[i + 1] = free[a];
        }

        foreach (var (layer, isText, chunk) in Chunks(parts.Texts, 4, true).Concat(Chunks(parts.Icons, 8, false)).OrderBy(c => ready[c.Layer]).ThenBy(c => Box(c).Y).ToList())
        {
            Area Of(int i) => (isText ? parts.Texts : parts.Icons)[i].Box;
            Vector2 Entry(int i) => origin + new Vector2(isText ? Of(i).X : Of(i).X + Of(i).Width / 2f, Of(i).Y + Of(i).Height / 2f);
            int a = Come(Entry(chunk[0]), ready[layer]);
            foreach (int i in chunk)
            {
                if (at[a] != Entry(i)) Go(a, Entry(i), isText ? 70 : 110);
                if (!isText) { plan.Icons[i] = free[a]; continue; }
                double start = free[a];
                Go(a, Entry(i) + new Vector2(Of(i).Width, 0), Math.Clamp(Of(i).Width / scale * 0.35, 50, 200), types: true);
                plan.Texts[i] = (start, free[a]);
            }
        }
        plan.Length = Math.Max(Wipe, free.Max());
        if (plan.Length > Longest) plan.Quicken(Longest / plan.Length);
        return plan;

        Area Box((int Layer, bool IsText, int[] Chunk) c) => (c.IsText ? parts.Texts : parts.Icons)[c.Chunk[0]].Box;

        // The one that is there first. It may set out before it can begin.
        int Come(Vector2 to, double when)
        {
            int a = Enumerable.Range(0, at.Length).MinBy(i => (Math.Max(when, free[i] + Travel(at[i], to, scale)), Vector2.Distance(at[i], to)));
            double travel = Travel(at[a], to, scale), arrives = Math.Max(when, free[a] + travel);
            free[a] = arrives - travel;
            Go(a, to, travel);
            return a;
        }

        void Go(int a, Vector2 to, double length, bool types = false)
        {
            plan.Ways[a].Add(new(free[a], free[a] += length, at[a], to, types, types));
            at[a] = to;
        }
    }

    /// <summary>What one agent does at once: a few that lie together.</summary>
    static IEnumerable<(int Layer, bool IsText, int[] Chunk)> Chunks(List<Part> parts, int least, bool isText) =>
        from layer in parts.Select((p, i) => (p.Layer, i)).GroupBy(p => p.Layer)
        from chunk in layer.Select(p => p.i).Chunk(Math.Max(least, layer.Count() / 12))
        select (layer.Key, isText, chunk);

    /// <summary>A full window must not take longer than this, so everybody hurries.</summary>
    void Quicken(double by)
    {
        foreach (var ways in Ways) for (int i = 0; i < ways.Count; i++) ways[i] = ways[i] with { Start = ways[i].Start * by, End = ways[i].End * by };
        for (int i = 0; i < Panes.Length; i++) Panes[i] = (Panes[i].Start * by, Panes[i].End * by, Panes[i].Agent);
        for (int i = 0; i < Texts.Length; i++) Texts[i] = (Texts[i].Start * by, Texts[i].End * by);
        for (int i = 0; i < Icons.Length; i++) Icons[i] *= by;
        Length *= by;
    }
}
