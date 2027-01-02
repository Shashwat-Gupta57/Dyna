using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>What the bars of the audio island do with a made-up song, for those who have never heard of a visualiser: a drum lights up with every hit, above the bars.</summary>
sealed class BarsDemo : FrameworkElement
{
    const double Bar = 9, Gap = 7, Tall = 46, Top = 34;
    readonly BarsLook look;
    readonly double[] levels = new double[Spectrum.Parts], wanted = new double[Spectrum.Parts];
    TimeSpan began, last;

    public BarsDemo(BarsLook look)
    {
        this.look = look;
        (Width, Height) = (200, 108);
        IsVisibleChanged += (_, _) =>
        {
            Pulse.Beat -= Move;
            if (IsVisible && !Motion.Off) Pulse.Beat += Move;
        };
        if (Motion.Off) Step(0.04, 1); // one moment of it: the drum has just been hit
    }

    /// <summary>The song at this second: how hard the drum, the voice and the cymbals are heard.</summary>
    internal static (double Drum, double Voice, double Cymbal) Song(double at)
    {
        double beat = at % 0.6, half = (at + 0.3) % 0.6;
        return (Math.Exp(-beat * 9), 0.45 + 0.4 * Math.Sin(at * 2.1) * Math.Sin(at * 5.3), 0.9 * Math.Exp(-half * 14));
    }

    void Move(TimeSpan time)
    {
        if (began == default) began = time;
        double passed = Math.Clamp((time - last).TotalSeconds, 0, 0.1);
        last = time;
        Step((time - began).TotalSeconds, passed * 14);
        InvalidateVisual();
    }

    void Step(double at, double speed)
    {
        var (drum, voice, cymbal) = Song(at);
        now = drum;
        double[] parts = [drum, drum * 0.8, voice, voice * 0.8 + 0.1, cymbal * 0.8, cymbal];
        double loudness = 0.4 + 0.3 * voice + 0.15 * drum;
        bool next = (int)(at / 0.13) != turn;
        turn = (int)(at / 0.13);
        for (int i = 0; i < levels.Length; i++)
        {
            if (next) wanted[i] = 0.35 + 0.65 * Random.Shared.NextDouble();
            double to = look == BarsLook.Beat ? parts[i] : wanted[i] * loudness;
            levels[i] += (to - levels[i]) * Math.Min(1, look == BarsLook.Beat && to > levels[i] ? speed * 3 : speed);
        }
    }

    double now;
    int turn = -1;

    protected override void OnRender(DrawingContext dc)
    {
        Brush accent = (Brush)FindResource("Accent"), text = (Brush)FindResource("Text"), muted = (Brush)FindResource("Muted");
        double wide = Spectrum.Parts * (Bar + Gap) - Gap, left = (ActualWidth - wide) / 2;
        // The drum
        double x = left + Bar + Gap / 2, size = 5 + 4 * now;
        dc.PushOpacity(0.35 + 0.65 * now);
        dc.DrawEllipse(accent, null, new(x, 14), size, size);
        dc.Pop();
        Write(dc, "drum", x + 14, 7, muted, centred: false);
        for (int i = 0; i < levels.Length; i++)
        {
            double height = Math.Max(Bar, levels[i] * Tall);
            dc.DrawRoundedRectangle(look == BarsLook.Beat && i < 2 ? accent : text, null, new(left + i * (Bar + Gap), Top + (Tall - height) / 2, Bar, height), Bar / 2, Bar / 2);
        }
        if (look == BarsLook.Beat)
            for (int i = 0; i < 3; i++) Write(dc, new[] { "drums", "voices", "cymbals" }[i], left + Bar + Gap / 2 + (i - 1) * 14 + i * 2 * (Bar + Gap), Top + Tall + 8, i == 0 ? accent : muted, centred: true);
        else Write(dc, "all bars the same sound", ActualWidth / 2, Top + Tall + 8, muted, centred: true);
    }

    void Write(DrawingContext dc, string what, double x, double y, Brush colour, bool centred)
    {
        var words = new FormattedText(what, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new("Segoe UI Variable Text, Segoe UI"), 11, colour, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(words, new(centred ? x - words.Width / 2 : x, y));
    }
}
