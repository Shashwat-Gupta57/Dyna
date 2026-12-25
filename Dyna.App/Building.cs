using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using Windows.UI.Composition;
using Color = Windows.UI.Color;
using Wpf = System.Windows.Media;

namespace Dyna.App;

/// <summary>
/// "Build": the app is put together by cursors, as Stanex does with the whole desktop. One drags its window out as a flat surface; panes are dragged in,
/// writing is typed, icons pop in; at last one right-clicks and adds the shadow. The app's real, live picture is there from the start, under
/// patches in the colour behind each piece, which the agents take away.
/// </summary>
sealed class Building : Scene
{
    static readonly string[] colours = ["#9b8cff", "#5b9bff", "#ff6a3d", "#3ddc84", "#ffc247", "#f472b6", "#22d3ee", "#ef4444"];
    static readonly string[] menu = ["Copy", "Paste", "-", "Add shadow", "Round corners", "Add animation", "-", "Write code…"];
    const double Comes = 340, Drawn = Comes + 420 /* the window */, Pops = 220, Ending = 480;

    readonly SpriteVisual flat;
    Agent[] agents = [];
    readonly List<(InsetClip Clip, float Width)> layers = [];
    readonly List<SpriteVisual> covers = []; // where a pane will be
    readonly List<(SpriteVisual Patch, Vector2 At, float Width)> texts = [];
    readonly List<(SpriteVisual Patch, SpriteVisual Icon)> icons = [];
    BuildPlan? plan;
    int[] states = []; // of panes, texts and icons
    double began = double.MaxValue; // the plan
    Finisher? finisher;
    bool isBackwards;

    public Building(Setting setting) : base(setting) => window.Children.InsertAtTop(flat = compositor.CreateSpriteVisual());

    /// <summary>Only with the first frame: until then the app would be seen as it is, because this takes a moment.</summary>
    void Arrive()
    {
        // Fewer for a small window, or they would hide it.
        int count = Math.Clamp((int)(3 + size.X * size.Y / (100_000 * scale * scale)), 4, colours.Length);
        agents = [.. Enumerable.Range(0, count).Select(i =>
        {
            var (sin, cos) = Math.SinCos((i + 0.5) * Math.Tau / count + Math.PI);
            var towards = new Vector2((float)cos, (float)sin);
            var middle = origin + size / 2;
            var agent = new Agent(this, colours[i]);
            agent.Ways.Add(new(0, Comes, middle + towards * stage.Length() * 0.55f, i == 0 ? origin : Vector2.Clamp(middle + towards * size * 0.4f, default, stage)));
            return agent;
        })];
        agents[0].Ways.Add(new(Comes, Drawn, origin, origin + size));
    }

    public override void Look(Parts now)
    {
        base.Look(now);
        flat.Brush = Brush(now.Colour);
    }

    public override bool IsLooking => plan is null;

    public override bool Move(double now)
    {
        if (agents.Length == 0) Arrive();
        if (IsHopeless(now)) return false;
        if (now < began)
        {
            double drawn = Soft((now - Comes) / (Drawn - Comes));
            flat.Size = size * (float)drawn;
            if (now >= Comes) agents[0].Select(Comes, origin, flat.Size, size, now, Drawn);
            if (now >= Drawn && IsReady(now)) Begin(now);
        }
        if (plan is not null) Build(now, now - began);
        foreach (var agent in agents) agent.Move(now);
        return finisher is null || now < finisher.Ends;
    }

    /// <summary>Without the right-click: the agents come from both sides and take away what they had built.</summary>
    protected override double Finished()
    {
        Arrive();
        flat.Brush = Brush(parts!.Colour);
        foreach (var agent in agents) agent.Move(Drawn);
        Begin(Drawn);
        double end = Drawn + plan!.Length;
        foreach (var agent in agents)
        {
            agent.Move(end);
            agent.Ways.Add(new(end, end + Ending, agent.At, new(agent.At.X < origin.X + size.X / 2 ? -60 * scale : stage.X + 60 * scale, agent.At.Y)));
        }
        isBackwards = true;
        return end + Ending;
    }

    void Begin(double now)
    {
        plan = BuildPlan.Make(parts!, origin, [.. agents.Select(a => a.At)], scale);
        began = now;
        states = new int[plan.Panes.Length + plan.Texts.Length + plan.Icons.Length];
        for (int i = 0; i < agents.Length; i++) agents[i].Ways.AddRange(plan.Ways[i].Select(w => w with { Start = w.Start + now, End = w.End + now }));

        var boxes = parts!.Panes.Select(p => p.Box).Prepend(new(0, 0, (int)size.X, (int)size.Y)).ToList();
        var holders = new List<ContainerVisual>();
        foreach (var box in boxes)
        {
            var holder = compositor.CreateContainerVisual();
            var clip = compositor.CreateInsetClip();
            (holder.Offset, holder.Size, holder.Clip, clip.RightInset) = (new(box.X, box.Y, 0), new(box.Width, box.Height), clip, box.Width);
            holder.Children.InsertAtTop(Piece(box, new(box.X, box.Y)));
            layers.Add((clip, box.Width));
            holders.Add(holder);
            window.Children.InsertAtTop(holder);
        }
        foreach (var pane in parts.Panes)
        {
            var cover = Patch(pane.Box, parts.Colour, default);
            covers.Add(cover);
            holders[0].Children.InsertAtTop(cover);
        }
        foreach (var text in parts.Texts)
        {
            var from = boxes[text.Layer];
            var patch = Patch(text.Box with { X = text.Box.X - 1, Y = text.Box.Y - 1, Width = text.Box.Width + 2, Height = text.Box.Height + 2 }, text.Colour, new(from.X, from.Y));
            holders[text.Layer].Children.InsertAtTop(patch);
            texts.Add((patch, new(patch.Offset.X, patch.Offset.Y), patch.Size.X));
        }
        foreach (var icon in parts.Icons)
        {
            var from = boxes[icon.Layer];
            var patch = Patch(icon.Box with { X = icon.Box.X - 1, Y = icon.Box.Y - 1, Width = icon.Box.Width + 2, Height = icon.Box.Height + 2 }, icon.Colour, new(from.X, from.Y));
            var piece = Piece(icon.Box, new(from.X, from.Y));
            (piece.CenterPoint, piece.Scale) = (new(piece.Size / 2, 0), default);
            holders[icon.Layer].Children.InsertAtTop(patch);
            holders[icon.Layer].Children.InsertAtTop(piece);
            icons.Add((patch, piece));
        }
    }

    /// <summary>Not begun or over, as at the time before: there is nothing to change. Backwards too.</summary>
    bool Stays(int part, double t, double start, double end)
    {
        int state = t < start ? 1 : t < end ? 2 : 3;
        bool stays = state != 2 && states[part] == state;
        states[part] = state;
        return stays;
    }

    void Build(double now, double t)
    {
        layers[0].Clip.RightInset = layers[0].Width * (float)(1 - Soft(t / BuildPlan.Wipe));
        for (int i = 0; i < plan!.Panes.Length; i++)
        {
            var (start, end, agent) = plan.Panes[i];
            if (Stays(i, t, start, end)) continue;
            float done = (float)Soft((t - start) / (end - start));
            var box = parts!.Panes[i].Box;
            layers[i + 1].Clip.RightInset = layers[i + 1].Width * (1 - done);
            if (t >= start) agents[agent].Select(began + start, origin + new Vector2(box.X, box.Y), new Vector2(box.Width, box.Height) * done, new(box.Width, box.Height), now, began + end);
            covers[i].IsVisible = t < end;
        }
        for (int i = 0; i < texts.Count; i++)
        {
            var (start, end) = plan.Texts[i];
            var (patch, at, width) = texts[i];
            if (Stays(covers.Count + i, t, start, end)) continue;
            float typed = width * (float)Math.Clamp((t - start) / (end - start), 0, 1);
            (patch.Offset, patch.Size, patch.IsVisible) = (new(at.X + typed, at.Y, 0), patch.Size with { X = width - typed }, t < end);
        }
        for (int i = 0; i < icons.Count; i++)
        {
            if (Stays(covers.Count + texts.Count + i, t, plan.Icons[i], plan.Icons[i] + Pops)) continue;
            double since = Math.Max(0, (t - plan.Icons[i]) / Pops);
            var (patch, icon) = icons[i];
            // A little too large, and back. The patch stays below, as the picture under it is the same.
            icon.Scale = new(new Vector2((float)(since < 0.7 ? since / 0.7 * 1.12 : since < 1 ? 1.12 - (since - 0.7) / 0.3 * 0.12 : 1)), 1);
            patch.IsVisible = since < 1;
        }
        if (t < plan.Length || isBackwards) return;
        finisher ??= new(this, now);
        finisher.Move(now);
    }

    /// <summary>An arrow in its colour with a white edge, or a text cursor while it types, and a frame around what it drags out.</summary>
    sealed class Agent
    {
        const float Edge = 8; // room for the shadow
        readonly Building of;
        readonly SpriteVisual arrow, beam;
        readonly string colour;
        ShapeVisual? selection;
        CompositionRectangleGeometry? frame;
        readonly List<CompositionSpriteShape> handles = [];
        SpriteVisual? label;
        double selectedFrom, selectedUntil;
        int next; // of the ways

        public readonly List<Way> Ways = [];
        public Vector2 At { get; private set; }
        public string Colour => colour;
        public float Opacity { set => arrow.Opacity = value; }

        public Agent(Building of, string colour)
        {
            (this.of, this.colour) = (of, colour);
            var shape = Wpf.Geometry.Parse("M0,0 L15,6 L7.5,8 L5.5,15.5 Z");
            arrow = of.Drawing(new Border
            {
                Padding = new(Edge), Child = new System.Windows.Shapes.Path
                {
                    Data = shape, Fill = Paint(colour), Stroke = Wpf.Brushes.White, StrokeThickness = 1.6, StrokeLineJoin = Wpf.PenLineJoin.Round,
                    Effect = new Wpf.Effects.DropShadowEffect { Color = Wpf.Colors.Black, Opacity = .45, BlurRadius = 6, ShadowDepth = 2, Direction = 270 },
                },
            });
            var line = Wpf.Geometry.Parse("M5,2 L5,18 M1,1 L9,1 M1,19 L9,19");
            beam = of.Drawing(new Grid
            {
                Width = 11, Height = 21,
                Children = { new System.Windows.Shapes.Path { Data = line, Stroke = Wpf.Brushes.White, StrokeThickness = 3.4 }, new System.Windows.Shapes.Path { Data = line, Stroke = Paint(colour), StrokeThickness = 1.6 } },
            });
            beam.IsVisible = false;
            of.above.Children.InsertAtTop(arrow);
            of.above.Children.InsertAtTop(beam);
        }

        public void Move(double now)
        {
            while (next < Ways.Count - 1 && now >= Ways[next + 1].Start) next++;
            while (next > 0 && now < Ways[next].Start) next--;
            var way = Ways[next];
            double t = Math.Clamp((now - way.Start) / (way.End - way.Start), 0, 1);
            At = Vector2.Lerp(way.From, way.To, (float)(way.IsSteady ? t : Soft(t)));
            // Waiting for something, a hand on a mouse isn't still.
            double until = next + 1 < Ways.Count ? Ways[next + 1].Start : double.MaxValue, still = Math.Clamp(Math.Min(now - way.End, until - now) / 200, 0, 1);
            var drift = new Vector2(MathF.Sin((float)now / 310 + Ways[0].To.X), MathF.Cos((float)now / 370 + Ways[0].To.Y)) * (float)(still * 5 * of.scale);
            bool types = way.Types && t < 1;
            if (arrow.IsVisible == types) (arrow.IsVisible, beam.IsVisible) = (!types, types);
            var at = At + drift;
            if (types) beam.Offset = new(at - beam.Size / 2, 0);
            else arrow.Offset = new(at - new Vector2(Edge * of.scale), 0);
            if (selection is null) return;
            float left = now < selectedFrom ? 0 : (float)Math.Clamp((selectedUntil + 380 - now) / 380, 0, 1);
            if (selection.Opacity != left) selection.Opacity = label!.Opacity = left;
        }

        /// <summary>The frame around what it drags, with handles and its size, which goes once that is done.</summary>
        public void Select(double from, Vector2 at, Vector2 size, Vector2 whole, double now, double until)
        {
            if (now > until + 40) return;
            if (selection is null)
            {
                selection = of.Shapes(of.Shape(frame = of.compositor.CreateRectangleGeometry(), colour, 1.5f, fill: 18));
                for (int i = 0; i < 4; i++)
                {
                    var square = of.compositor.CreateRectangleGeometry();
                    square.Size = new(7 * of.scale);
                    var handle = of.Shape(square, colour, 1.2f);
                    handle.FillBrush = of.compositor.CreateColorBrush(Color.FromArgb(255, 255, 255, 255));
                    handles.Add(handle);
                    selection.Shapes.Add(handle);
                }
            }
            if (until != selectedUntil)
            {
                (selectedFrom, selectedUntil) = (from, until);
                label?.Dispose();
                label = null;
            }
            (frame!.Offset, frame.Size) = (at, size);
            for (int i = 0; i < 4; i++) handles[i].Offset = at + size * new Vector2(i & 1, i >> 1) - new Vector2(3.5f * of.scale);
            if (label is null)
            {
                label = of.Drawing(Label($"{Math.Round(whole.X)} × {Math.Round(whole.Y)}", colour));
                of.above.Children.InsertAtTop(label);
            }
            label.Offset = new(at.X + size.X / 2 - label.Size.X / 2, at.Y + size.Y + 7 * of.scale, 0);
        }
    }

    /// <summary>Right-click, "Add shadow", and the agents leave while the real window with its shadow comes through.</summary>
    sealed class Finisher
    {
        readonly Building of;
        readonly Agent agent;
        readonly double arrives, picks, leaves;
        readonly Vector2 at;
        readonly CompositionEllipseGeometry ripple;
        readonly ShapeVisual ripples;
        readonly SpriteVisual says, list, chosen;
        ShapeVisual? ring;
        CompositionRoundedRectangleGeometry? round;
        SpriteVisual? done;

        public double Ends => leaves + Ending;

        public Finisher(Building of, double now)
        {
            this.of = of;
            float scale = of.scale;
            at = of.origin + new Vector2(of.size.X / 2, Math.Min(of.size.Y * 0.4f, 200 * scale));
            agent = of.agents.MinBy(a => Vector2.Distance(a.At, at))!;
            arrives = now + Math.Min(300, BuildPlan.Travel(agent.At, at, scale));
            agent.Ways.Add(new(now, arrives, agent.At, at));

            ripple = of.compositor.CreateEllipseGeometry();
            ripple.Center = at;
            ripples = of.Shapes(of.Shape(ripple, agent.Colour, 2));
            says = of.Drawing(Label("Right-click", "#ffffff"));
            says.Offset = new(at - new Vector2(says.Size.X + 6 * scale, 0), 0);
            var rows = new StackPanel { MinWidth = 180 };
            foreach (var item in menu)
                rows.Children.Add(item == "-" ? new Border { Height = 1, Background = Paint("#ffffff", 0x26), Margin = new(4) }
                    : new Border { Padding = new(10, 5, 10, 6), Height = 28, Child = new TextBlock { Text = item, Foreground = Wpf.Brushes.White, FontSize = 12.5, FontFamily = new("Segoe UI Variable Text, Segoe UI") } });
            list = of.Drawing(new Border { Background = Paint("#1c1c22", 0xF6), BorderBrush = Paint("#ffffff", 0x2A), BorderThickness = new(1), CornerRadius = new(8), Padding = new(4), Child = rows });
            var corner = Vector2.Clamp(at + new Vector2(6 * scale), default, Vector2.Max(default, of.stage - list.Size));
            list.Offset = new(corner, 0);
            chosen = of.Drawing(new Border { Background = Paint(agent.Colour, 0x55), CornerRadius = new(5), Width = 180, Height = 28 });
            float below = 5 + 28 * 2 + 9; // the two above it and the line
            chosen.Offset = new(corner + new Vector2(5, below) * scale, 0);
            picks = arrives + 220;
            leaves = picks + 180 + 110;
            agent.Ways.Add(new(picks, picks + 180, at, corner + new Vector2(60, below + 14) * scale));
            foreach (var part in new[] { list, chosen, says })
            {
                part.Opacity = 0;
                of.above.Children.InsertBelow(part, of.above.Children.Last(v => v is SpriteVisual)); // the cursor stays above
            }
            of.above.Children.Remove(chosen);
            of.above.Children.InsertAbove(chosen, list);
        }

        public void Move(double now)
        {
            if (now < arrives) return;
            double since = Math.Clamp((now - arrives) / 380, 0, 1);
            (ripple.Radius, ripples.Opacity) = (new((float)(4 + since * 14) * of.scale), (float)(1 - since));
            bool open = now < leaves;
            says.Opacity = open && now < picks + 60 ? 1 : 0;
            list.Opacity = open ? (float)Math.Min(1, (now - arrives) / 120) : 0;
            chosen.Opacity = open && now >= picks + 150 ? 1 : 0;
            if (open) return;
            if (ring is null)
            {
                ring = of.Shapes(of.Shape(round = of.compositor.CreateRoundedRectangleGeometry(), agent.Colour, 2));
                round.CornerRadius = new(10 * of.scale);
                done = of.Drawing(Label("shadow · corners", agent.Colour));
                done.Offset = new(of.origin.X, Math.Max(0, of.origin.Y - 26 * of.scale), 0);
                of.above.Children.InsertAtBottom(done);
                for (int i = 0; i < of.agents.Length; i++)
                    of.agents[i].Ways.Add(new(now, now + Ending, of.agents[i].At, new(of.agents[i].At.X < of.origin.X + of.size.X / 2 ? -60 * of.scale : of.stage.X + 60 * of.scale, of.agents[i].At.Y)));
            }
            float gone = (float)Math.Clamp((now - leaves) / Ending, 0, 1), wide = (4 + 6 * gone) * of.scale;
            (round!.Offset, round.Size, ring.Opacity, done!.Opacity) = (of.origin - new Vector2(wide), of.size + new Vector2(wide * 2), 1 - gone, 1 - gone);
            // The real window is exactly below: only its shadow is new.
            if (of.under is not null) of.under.Opacity = 1 - gone;
            foreach (var a in of.agents) a.Opacity = Math.Min(1, (1 - gone) * 2.5f);
        }
    }
}
