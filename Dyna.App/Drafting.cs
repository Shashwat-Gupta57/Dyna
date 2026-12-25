using System.Numerics;
using Windows.UI.Composition;

namespace Dyna.App;

/// <summary>
/// "Blueprint": a grid is drawn where the app will be, and on it the app's panes, writing and icons as plain shapes. Then the app itself appears, square
/// by square, and the lines of the grid get shorter until they are gone.
/// </summary>
sealed class Drafting(Setting setting) : Scene(setting)
{
    const int Paper = 0x0C2A55, Ink = 0x6FB1FF;
    const double Drawn = 600, Draws = 280, Sketched = 420, Shows = 240, Goes = 900 /* the grid */, Withdraws = 380, Leaves = 1250, Ends = 1650;

    /// <summary>A line that is drawn from one end.</summary>
    /// <param name="When">Among the others, from 0 to 1.</param>
    /// <param name="ToEnd">Where it goes to in the end.</param>
    sealed record Line(SpriteVisual Look, Vector2 At, float Length, bool IsUpright, double When, bool ToEnd)
    {
        (double, double) shown;

        public void Show(double from, double to)
        {
            if (shown == (from, to)) return;
            shown = (from, to);
            var (at, long_) = ((float)from * Length, (float)Math.Max(0, to - from) * Length);
            Look.Offset = new(At + (IsUpright ? new Vector2(0, at) : new(at, 0)), 0);
            Look.Size = IsUpright ? Look.Size with { Y = long_ } : Look.Size with { X = long_ };
        }
    }

    readonly List<Line> grid = [], frame = [], sketch = [];
    readonly List<(SpriteVisual Look, double When)> squares = [];
    SpriteVisual? paper, label;
    double began = double.MaxValue;

    public override bool IsLooking => began == double.MaxValue;

    /// <summary>Only with the first frame: until then the app would be seen as it is, because this takes a moment.</summary>
    void Arrive()
    {
        paper = Patch(new(0, 0, (int)size.X, (int)size.Y), Paper, default);
        window.Children.InsertAtTop(paper);
        float step = Step, thin = Math.Max(1, MathF.Round(scale));
        for (int upright = 0; upright < 2; upright++)
        {
            var (along, across) = upright == 1 ? (size.Y, size.X) : (size.X, size.Y);
            for (int i = 1; i * step < across; i++)
                grid.Add(Draw(window, upright == 1 ? new(i * step, 0) : new(0, i * step), along, upright == 1, thin, i % 4 == 0 ? 0.85f : 0.45f, i * step / across, i % 2 == 0));
        }
        // The outline goes a little too far at the corners, as on a drawing.
        float over = 14 * scale, thick = 2 * thin;
        for (int i = 0; i < 2; i++)
        {
            frame.Add(Draw(above, origin + new Vector2(-over, i * size.Y - thick / 2), size.X + 2 * over, false, thick, 1, 0, i == 0));
            frame.Add(Draw(above, origin + new Vector2(i * size.X - thick / 2, -over), size.Y + 2 * over, true, thick, 1, 0, i == 0));
        }
        label = Drawing(Label($"{size.X:0} × {size.Y:0}", "#6fb1ff"));
        label.Offset = new(origin.X + (size.X - label.Size.X) / 2, Math.Min(origin.Y + size.Y + 7 * scale, stage.Y - label.Size.Y), 0);
        above.Children.InsertAtTop(label);
    }

    /// <summary>Between two lines of the grid. Wider for a large window, so that there are never too many.</summary>
    float Step => MathF.Round(Math.Max(30 * scale, Math.Max(size.X, size.Y) / 44));

    Line Draw(ContainerVisual on, Vector2 at, float length, bool upright, float thick, float opacity, double when, bool toEnd)
    {
        var look = compositor.CreateSpriteVisual();
        (look.Brush, look.Opacity, look.Size) = (Brush(Ink), opacity, new(upright ? thick : 0, upright ? 0 : thick));
        on.Children.InsertAtTop(look);
        return new(look, at, length, upright, when, toEnd);
    }

    void Begin(double now)
    {
        began = now;
        // Below the grid: first the squares of the app, and below them the sketch.
        var (shapes, app) = (compositor.CreateContainerVisual(), compositor.CreateContainerVisual());
        window.Children.InsertAbove(shapes, paper);
        window.Children.InsertAbove(app, shapes);
        foreach (var (box, _) in parts!.Panes) sketch.Add(Bar(box, 0.16f));
        foreach (var text in parts.Texts) sketch.Add(Bar(text.Box, 0.5f));
        foreach (var icon in parts.Icons) sketch.Add(Bar(icon.Box, 0.85f));
        int side = (int)Step * 4;
        for (int y = 0; y < size.Y; y += side)
            for (int x = 0; x < size.X; x += side)
            {
                var square = Piece(new(x, y, Math.Min(side, (int)size.X - x), Math.Min(side, (int)size.Y - y)), default);
                square.Opacity = 0;
                app.Children.InsertAtTop(square);
                squares.Add((square, ((x + y) / (size.X + size.Y) * 0.7) + Random.Shared.NextDouble() * 0.3));
            }

        Line Bar(Area box, float opacity) => Draw(shapes, new(box.X, box.Y), box.Width, false, box.Height, opacity, (box.X + box.Y) / (size.X + size.Y), true);
    }

    protected override double Finished()
    {
        Arrive();
        Begin(Drawn);
        return Drawn + Ends;
    }

    public override bool Move(double now)
    {
        if (IsHopeless(now)) return false;
        if (paper is null) Arrive();
        paper!.Opacity = (float)Math.Min(0.95, now / 170);
        double t = now - began;
        if (t < Goes)
        {
            foreach (var line in frame) line.Show(0, Soft(now / Drawn));
            foreach (var line in grid) line.Show(0, Soft((now - line.When * (Drawn - Draws)) / Draws));
            label!.Opacity = (float)Math.Clamp((now - 200) / 200, 0, 1);
        }
        if (IsLooking)
        {
            if (now >= Drawn && IsReady(now)) Begin(now);
            return true;
        }

        foreach (var line in sketch) line.Show(0, Soft((t - line.When * Sketched / 2) / (Sketched / 2)));
        foreach (var (look, when) in squares)
        {
            float seen = (float)Math.Clamp((t - Sketched * 0.8 - when * (Goes - Sketched)) / Shows, 0, 1);
            if (look.Opacity != seen) look.Opacity = seen;
        }
        if (t < Goes) return true;
        foreach (var line in grid) Withdraw(line, (t - Goes - line.When * (Leaves - Goes)) / Withdraws);
        foreach (var line in frame) Withdraw(line, (t - Leaves) / Withdraws);
        label!.Opacity = (float)Math.Clamp((Leaves + 100 - t) / 200, 0, 1);
        // The real app is exactly below: only its shadow is new.
        if (under is not null) under.Opacity = (float)Math.Clamp((Ends - t) / (Ends - Leaves), 0, 1);
        return t < Ends;

        static void Withdraw(Line line, double gone)
        {
            gone = Soft(gone);
            line.Show(line.ToEnd ? gone : 0, line.ToEnd ? 1 : 1 - gone);
        }
    }
}
