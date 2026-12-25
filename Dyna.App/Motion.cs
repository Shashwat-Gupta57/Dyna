using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Dyna.App;

/// <summary>
/// A damped spring described the way Apple does: how long it seems to take, and how much it bounces.
/// 0 is smooth, 0.3 clearly bouncy; more feels exaggerated in an interface.
/// </summary>
sealed class SpringEase : EasingFunctionBase
{
    readonly double seconds, bounce;

    public SpringEase(double seconds, double bounce)
    {
        (this.seconds, this.bounce) = (seconds, bounce);
        EasingMode = EasingMode.EaseIn; // the curve as it is, not mirrored
        Freeze();
    }

    /// <summary>The tail is longer than the time it seems to take.</summary>
    public TimeSpan Length => TimeSpan.FromSeconds(seconds * 1.6);

    protected override double EaseInCore(double progress)
    {
        double t = progress * Length.TotalSeconds, omega = 2 * Math.PI / seconds, zeta = 1 - bounce;
        if (zeta >= 1) return 1 - Math.Exp(-omega * t) * (1 + omega * t);
        double damped = omega * Math.Sqrt(1 - zeta * zeta);
        return 1 - Math.Exp(-zeta * omega * t) * (Math.Cos(damped * t) + zeta * omega / damped * Math.Sin(damped * t));
    }

    protected override Freezable CreateInstanceCore() => new SpringEase(seconds, bounce);
}

/// <summary>
/// The movement of the island at the edge of the screen. Nothing waits for it: controls work from the first frame.
/// With Windows' animation effects turned off, everything is simply there.
/// </summary>
static class Motion
{
    const double CapsuleLength = 110, SmallScale = 0.6;
    static readonly SpringEase Open = new(0.42, 0.28), Glide = new(0.36, 0.14), Shut = new(0.26, 0), Bounce = new(0.32, 0.34);
    // For when it opens by itself.
    static readonly SpringEase CalmOpen = new(0.72, 0.2), CalmBounce = new(0.55, 0.24), CalmGlide = new(0.55, 0.12);
    static readonly IEasingFunction Smooth = Frozen(new QuinticEase { EasingMode = EasingMode.EaseOut });
    static readonly IEasingFunction Leave = Frozen(new CubicEase { EasingMode = EasingMode.EaseIn });

    public static bool Off => !SystemParameters.ClientAreaAnimation;

    static IEasingFunction Frozen(EasingFunctionBase ease) { ease.Freeze(); return ease; }

    static DoubleAnimation To(double? from, double to, int ms, IEasingFunction ease, int delay = 0) =>
        new() { From = from, To = to, Duration = TimeSpan.FromMilliseconds(ms), EasingFunction = ease, BeginTime = TimeSpan.FromMilliseconds(delay) };

    static DoubleAnimation To(double? from, double to, SpringEase spring, int delay = 0) =>
        To(from, to, (int)spring.Length.TotalMilliseconds, spring, delay);

    /// <summary>Puts the island out of sight beyond its edge, until <see cref="Drop"/>.</summary>
    public static void BeforeDrop(Island island)
    {
        if (Off) return;
        Place(island);
        island.Opacity = 0;
        island.Child.Opacity = 0;
    }

    /// <summary>Comes in over its edge as a small capsule, opens to its full length, and its items pop in.</summary>
    public static void Drop(Island island, IEnumerable<FrameworkElement> items, bool calm = false)
    {
        if (Off) return;
        var (scale, move) = Place(island);
        island.Opacity = 1;
        var spring = calm ? CalmOpen : Open;
        var (axis, outside) = Outside(island);
        move.BeginAnimation(axis, To(outside, 0, spring));
        Scale(scale, SmallScale, 1, spring);
        if (island.IsUpright) Resize(island, FrameworkElement.HeightProperty, Math.Min(CapsuleLength, island.ActualHeight), island.ActualHeight, spring, delay: calm ? 180 : 60);
        else Resize(island, FrameworkElement.WidthProperty, CapsuleLength, island.ActualWidth, spring, delay: calm ? 180 : 60);
        island.Child.Opacity = 1;
        Pop(items, delay: calm ? 300 : 100, fromCentre: true, calm);
    }

    /// <summary>
    /// The way it came: the items shrink away, the island closes to a capsule and slips over its edge.
    /// Takes a fixed time, so a window closing meanwhile can't leave the caller waiting.
    /// </summary>
    public static async Task Retract(Island island)
    {
        if (Off) return;
        var (scale, move) = Place(island);
        if (island.Child is FrameworkElement content)
        {
            content.BeginAnimation(UIElement.OpacityProperty, To(null, 0, 110, Smooth));
            Scale(ScaleOf(content), null, 0.85, 140, Smooth);
        }
        if (island.IsUpright) island.BeginAnimation(FrameworkElement.HeightProperty, To(island.ActualHeight, Math.Min(CapsuleLength, island.ActualHeight), Shut));
        else island.BeginAnimation(FrameworkElement.WidthProperty, To(island.ActualWidth, Math.Min(CapsuleLength, island.ActualWidth), Shut));
        Scale(scale, null, SmallScale, 230, Leave, 90);
        var (axis, outside) = Outside(island);
        move.BeginAnimation(axis, To(null, outside, 230, Leave, 90));
        await Task.Delay(330);
    }

    /// <summary>Just out of sight at its small size, so that it comes into view at once.</summary>
    static (DependencyProperty Axis, double At) Outside(Island island)
    {
        bool side = island.Edge is Edge.Left or Edge.Right;
        double away = (side ? Math.Min(CapsuleLength, island.ActualWidth) : island.IsUpright ? Math.Min(CapsuleLength, island.ActualHeight) : island.ActualHeight) * SmallScale + Island.Gap + 2;
        return (side ? TranslateTransform.XProperty : TranslateTransform.YProperty, island.Edge is Edge.Top or Edge.Left ? -away : away);
    }

    static (ScaleTransform Scale, TranslateTransform Move) Place(Island island)
    {
        if (island.RenderTransform is TransformGroup { IsFrozen: false } g) return ((ScaleTransform)g.Children[0], (TranslateTransform)g.Children[1]);
        var (scale, move) = (new ScaleTransform(), new TranslateTransform());
        // It shrinks towards its edge.
        island.RenderTransformOrigin = island.Origin;
        island.RenderTransform = new TransformGroup { Children = { scale, move } };
        return (scale, move);
    }
    static ScaleTransform ScaleOf(FrameworkElement element)
    {
        if (element.RenderTransform is ScaleTransform { IsFrozen: false } existing) return existing;
        var scale = new ScaleTransform();
        element.RenderTransformOrigin = new(0.5, 0.5);
        element.RenderTransform = scale;
        return scale;
    }

    static void Scale(ScaleTransform scale, double? from, double to, SpringEase spring, int delay = 0) =>
        Scale(scale, from, to, (int)spring.Length.TotalMilliseconds, spring, delay);

    static void Scale(ScaleTransform scale, double? from, double to, int ms, IEasingFunction ease, int delay = 0)
    {
        var animation = To(from, to, ms, ease, delay);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }

    /// <summary>Items spring up one shortly after the other, in the direction the space for them opens.</summary>
    public static void Pop(IEnumerable<FrameworkElement> items, int delay = 0, bool fromCentre = false, bool calm = false, bool together = false)
    {
        if (Off) return;
        var visible = items.Where(i => i.Visibility == Visibility.Visible).ToList();
        for (int i = 0; i < visible.Count; i++)
        {
            var item = visible[i];
            int wait = delay + (int)((together ? 0 : calm ? 40 : 18) * (fromCentre ? 1.4 * Math.Abs(i - (visible.Count - 1) / 2.0) : i));
            var scale = ScaleOf(item);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            scale.ScaleX = scale.ScaleY = 1;
            Scale(scale, 0.3, 1, calm ? CalmBounce : Bounce, wait);
            item.Opacity = 0; // until its turn
            var appear = To(0, 1, calm ? 240 : 110, Smooth, wait);
            appear.Completed += (_, _) =>
            {
                // Back to normal, or a disabled button could not look disabled.
                item.BeginAnimation(UIElement.OpacityProperty, null);
                item.ClearValue(UIElement.OpacityProperty);
            };
            item.BeginAnimation(UIElement.OpacityProperty, appear);
        }
    }

    /// <summary>Lets the island take the size of its content, from whatever it was doing.</summary>
    public static void Follow(Island island)
    {
        foreach (var size in new[] { FrameworkElement.WidthProperty, FrameworkElement.HeightProperty })
        {
            island.BeginAnimation(size, null);
            island.ClearValue(size);
        }
    }

    /// <summary>Glides from an earlier size to that of its content.</summary>
    public static void Morph(Island island, Size from, bool calm = false)
    {
        Follow(island);
        island.UpdateLayout();
        var to = new Size(island.ActualWidth, island.ActualHeight);
        island.SetValue(GoalProperty, to);
        if (Math.Abs(to.Width - from.Width) > 1) Resize(island, FrameworkElement.WidthProperty, from.Width, to.Width, calm ? CalmGlide : Glide, 0);
        if (Math.Abs(to.Height - from.Height) > 1) Resize(island, FrameworkElement.HeightProperty, from.Height, to.Height, calm ? CalmGlide : Glide, 0);
    }

    static readonly DependencyProperty GoalProperty = DependencyProperty.RegisterAttached("Goal", typeof(Size), typeof(Motion));

    /// <summary>The size it glides to. Null when it doesn't.</summary>
    public static Size? GoesTo(Island island) =>
        island.ReadLocalValue(FrameworkElement.WidthProperty) == DependencyProperty.UnsetValue && island.ReadLocalValue(FrameworkElement.HeightProperty) == DependencyProperty.UnsetValue ? null : (Size)island.GetValue(GoalProperty);

    /// <summary>Springs to 1 or back to 0, from wherever it is.</summary>
    public static void Spring(UIElement element, DependencyProperty property, bool open)
    {
        if (Off) element.SetValue(property, open ? 1.0 : 0.0);
        else element.BeginAnimation(property, To(null, open ? 1 : 0, open ? Open : Glide));
    }

    public static void Slide(UIElement element, DependencyProperty property, double to, bool animate)
    {
        element.BeginAnimation(property, animate && !Off ? To((double)element.GetValue(property), to, Glide) : null);
        element.SetValue(property, to);
    }

    public static void FadeIn(UIElement element)
    {
        if (!Off) element.BeginAnimation(UIElement.OpacityProperty, To(0.2, 1, 300, Smooth));
    }

    static void Resize(FrameworkElement element, DependencyProperty size, double from, double to, SpringEase spring, int delay)
    {
        if (Off) return;
        element.SetValue(size, from); // holds through the delay
        var animation = To(from, to, spring, delay);
        animation.FillBehavior = FillBehavior.Stop;
        animation.Completed += (_, _) => element.ClearValue(size);
        element.BeginAnimation(size, animation);
    }

    public static void Fade(UIElement element, double from, double to, int ms = 180)
    {
        if (Off) element.Opacity = to;
        else element.BeginAnimation(UIElement.OpacityProperty, To(from, to, ms, Smooth));
    }

    /// <summary>A window's content rises gently into place.</summary>
    public static void Appear(Window window)
    {
        if (Off || window.Content is not UIElement content) return;
        var move = new TranslateTransform(0, 10);
        content.RenderTransform = move;
        content.Opacity = 0;
        window.ContentRendered += (_, _) =>
        {
            Fade(content, 0, 1, 200);
            move.BeginAnimation(TranslateTransform.YProperty, To(10, 0, 260, Smooth));
        };
    }
}
