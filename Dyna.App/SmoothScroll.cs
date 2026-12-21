using System.Windows.Controls;

namespace Dyna.App;

/// <summary>The wheel moves a page in smaller steps than usual, and it glides there.</summary>
static class SmoothScroll
{
    /// <param name="step">For one notch of the wheel.</param>
    public static void Apply(ScrollViewer page, double step = 70)
    {
        double wanted = 0;
        bool moving = false;
        page.PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            wanted = Math.Clamp((moving ? wanted : page.VerticalOffset) - e.Delta / 120.0 * step, 0, page.ScrollableHeight);
            if (Motion.Off) page.ScrollToVerticalOffset(wanted);
            else if (!moving)
            {
                moving = true;
                Pulse.Beat += Move;
            }
        };
        // Moved another way, for example by its bar.
        page.PreviewMouseLeftButtonDown += (_, _) => Stop();
        page.Unloaded += (_, _) => Stop();

        void Move(TimeSpan time)
        {
            double left = wanted - page.VerticalOffset;
            if (Math.Abs(left) < 0.6) Stop();
            page.ScrollToVerticalOffset(Math.Abs(left) < 0.6 ? wanted : page.VerticalOffset + left * 0.16);
        }

        void Stop()
        {
            if (moving) Pulse.Beat -= Move;
            moving = false;
        }
    }
}
