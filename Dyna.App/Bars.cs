using System.Windows;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>
/// The beat for what moves as long as music plays: in step with the screen, but at most 60 times a second.
/// Everything moves on the same beat, so the island is drawn once for all of it.
/// </summary>
static class Pulse
{
    static Action<TimeSpan>? beat;
    static TimeSpan last;

    public static event Action<TimeSpan> Beat
    {
        add
        {
            if (beat is null) CompositionTarget.Rendering += OnFrame;
            beat += value;
        }
        remove
        {
            if (beat is null) return;
            beat -= value;
            if (beat is null) CompositionTarget.Rendering -= OnFrame;
        }
    }

    static void OnFrame(object? sender, EventArgs e)
    {
        var time = ((RenderingEventArgs)e).RenderingTime;
        if ((time - last).TotalMilliseconds is >= 0 and < 15) return; // every third frame of a 165 Hz screen
        last = time;
        beat?.Invoke(time);
    }
}

/// <summary>Bars that move with the sound, and rest as dots when it is paused.</summary>
public sealed class Bars : FrameworkElement
{
    const double Thickness = 2.5, Gap = 1.5;
    static readonly double[] Shape = [0.5, 0.8, 1, 0.75, 0.95, 0.55];
    readonly double[] levels = new double[Shape.Length], wanted = new double[Shape.Length];
    int step;

    public bool Playing { get; set; }
    public Brush Fill { get; set { field = value; InvalidateVisual(); } } = Brushes.White;

    public Bars()
    {
        (Width, Height) = (Shape.Length * (Thickness + Gap) - Gap, 18);
        IsVisibleChanged += (_, _) =>
        {
            Pulse.Beat -= Move;
            if (IsVisible) Pulse.Beat += Move;
        };
    }

    void Move(TimeSpan time)
    {
        if (step++ % 2 != 0) return; // half as often is enough for them
        if (!Playing && levels.All(l => l < 0.01)) return;
        // Each bar its own part of the sound. Until it is heard, and where it can't be, they follow the loudness.
        if (Playing && !Motion.Off && Settings.Current.Bars == BarsLook.Beat && Hearing.Now() is { } parts)
        {
            for (int i = 0; i < levels.Length; i++) levels[i] += (parts[i] - levels[i]) * (parts[i] > levels[i] ? 0.75 : 0.3); // up with the hit, and down slower
            InvalidateVisual();
            return;
        }
        double loudness = !Playing ? 0 : Motion.Off ? 0.4 : Math.Sqrt(Loudness.Now());
        bool next = step % 8 == 1;
        for (int i = 0; i < levels.Length; i++)
        {
            // Windows gives one loudness for everything, so each bar follows it in its own way.
            if (next) wanted[i] = Shape[i] * (Motion.Off ? 1 : 0.35 + 0.65 * Random.Shared.NextDouble());
            levels[i] += (wanted[i] * loudness - levels[i]) * 0.35;
        }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        for (int i = 0; i < levels.Length; i++)
        {
            double height = Math.Max(Thickness, levels[i] * ActualHeight);
            dc.DrawRoundedRectangle(Fill, null, new(i * (Thickness + Gap), (ActualHeight - height) / 2, Thickness, height), Thickness / 2, Thickness / 2);
        }
    }
}
