using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>Sets a value by dragging. A ruler of fine lines that is lit up to it and rises around it, the same bent to a dial, or a slim line.</summary>
public sealed class Level : FrameworkElement
{
    static readonly Typeface Icons = new("Segoe Fluent Icons");
    Typeface Digits => new((FontFamily)FindResource("IslandFont"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    Typeface Number => new((FontFamily)FindResource("IslandDigits"), FontStyles.Normal, FontWeights.Light, FontStretches.Normal);
    const int Lines = 49, Marks = 41; // of the ruler, and of the dial
    const double First = 135, Sweep = 270; // of the dial, in degrees, clockwise from the right
    const double Left = 30, Right = 34, Thickness = 2; // room for the icon and the number
    static readonly Brush Unlit = Frozen(Color.FromRgb(0x48, 0x48, 0x4A)), Grey = Frozen(Color.FromRgb(0xA1, 0xA1, 0xA8));
    /// <summary>The lit lines go over into blue towards the value, so that no single one sticks out.</summary>
    static readonly Brush[] near = [.. new[] { 1, 0.72, 0.46, 0.25, 0.1 }.Select(blue => Frozen(Color.FromRgb((byte)(0xFF - (0xFF - 0x4C) * blue), (byte)(0xFF - (0xFF - 0xC2) * blue), 0xFF)))];
    static Brush Lit(int line, double at) => Math.Round(at) - line is var before && before < 0 ? Unlit : before < near.Length ? near[(int)before] : Brushes.White;
    static readonly DependencyProperty SwellProperty = DependencyProperty.Register("Swell", typeof(double), typeof(Level),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    double? wanted;
    bool applying;

    public string Icon { get; set; } = "";

    internal PanelLook Look
    {
        get;
        set
        {
            field = value;
            (Width, Height) = value == PanelLook.Dials ? (128, 112) : (double.NaN, value == PanelLook.Slim ? 28 : 34);
            InvalidateVisual();
        }
    }

    /// <summary>Called on another thread, with the newest value only, as often as it can keep up.</summary>
    public Action<double>? Apply { get; set; }

    public Level()
    {
        Height = 34;
        Cursor = Cursors.Hand;
        MouseEnter += (_, _) => Motion.Spring(this, SwellProperty, true);
        MouseLeave += (_, _) => Motion.Spring(this, SwellProperty, false);
    }

    /// <summary>From 0 to 1. What Windows reports doesn't disturb a drag.</summary>
    public double Value
    {
        get;
        set
        {
            if (IsMouseCaptured || applying) return;
            field = value;
            InvalidateVisual();
        }
    }

    double Shown => IsMouseCaptured || applying ? dragged : Value;
    double dragged;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        CaptureMouse();
        Drag(e);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured) Drag(e);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        ReleaseMouseCapture();
        if (!applying) Value = dragged;
        e.Handled = true;
    }

    async void Drag(MouseEventArgs e)
    {
        var at = e.GetPosition(this);
        wanted = dragged = Look == PanelLook.Dials ? OnDial(at.X - ActualWidth / 2, at.Y - ActualHeight / 2) : Math.Clamp((at.X - Left) / (ActualWidth - Left - Right), 0, 1);
        InvalidateVisual();
        if (applying) return;
        applying = true;
        while (wanted is { } value)
        {
            wanted = null;
            await Task.Run(() => Apply?.Invoke(value));
        }
        applying = false;
        Value = dragged;
    }

    /// <summary>The value in that direction from the middle. The gap at the bottom belongs to the nearer end.</summary>
    internal static double OnDial(double x, double y)
    {
        double angle = (Math.Atan2(y, x) * 180 / Math.PI - First + 720) % 360;
        return angle <= Sweep ? angle / Sweep : angle < Sweep + (360 - Sweep) / 2 ? 1 : 0;
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new(0, 0, ActualWidth, ActualHeight)); // all of it can be dragged
        double middle = ActualHeight / 2;
        if (Look == PanelLook.Dials)
        {
            DrawDial(dc);
            return;
        }
        if (Look == PanelLook.Slim)
        {
            double thick = 3 + 2 * (double)GetValue(SwellProperty), all = ActualWidth - Left - Right;
            dc.DrawRoundedRectangle(Unlit, null, new(Left, middle - thick / 2, all, thick), thick / 2, thick / 2);
            if (Shown > 0) dc.DrawRoundedRectangle(Brushes.White, null, new(Left, middle - thick / 2, Math.Max(thick, all * Shown), thick), thick / 2, thick / 2);
            Write(Icon, Icons, 14, Grey, 0);
            Write(Math.Round(Shown * 100).ToString(CultureInfo.CurrentCulture), Digits, 12, Grey, 1);
            return;
        }
        double step = (ActualWidth - Left - Right - Thickness) / (Lines - 1);
        double at = Shown * (Lines - 1), rise = 5 + 13 * (double)GetValue(SwellProperty);
        for (int i = 0; i < Lines; i++)
        {
            double away = (i - at) / 2.6, height = 7 + rise * Math.Exp(-away * away);
            dc.DrawRoundedRectangle(Lit(i, at), null, new(Left + i * step, middle - height / 2, Thickness, height), Thickness / 2, Thickness / 2);
        }
        Write(Icon, Icons, 15, Grey, 0);
        Write(Math.Round(Shown * 100).ToString(CultureInfo.CurrentCulture), Digits, 12, Brushes.White, 1);

        void Write(string text, Typeface face, double size, Brush brush, double side)
        {
            var line = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(line, new((ActualWidth - line.Width) * side, middle - line.Height / 2));
        }
    }

    void DrawDial(DrawingContext dc)
    {
        var middle = new Point(ActualWidth / 2, ActualHeight / 2 + 2);
        double at = Shown * (Marks - 1), rise = 4 + 5 * (double)GetValue(SwellProperty);
        for (int i = 0; i < Marks; i++)
        {
            double away = (i - at) / 1.9, length = 6 + rise * Math.Exp(-away * away), angle = First + Sweep * i / (Marks - 1);
            dc.PushTransform(new RotateTransform(angle, middle.X, middle.Y));
            dc.DrawRoundedRectangle(Lit(i, at), null, new(middle.X + 40, middle.Y - Thickness / 2, length, Thickness), Thickness / 2, Thickness / 2);
            dc.Pop();
        }
        Write(Math.Round(Shown * 100).ToString(CultureInfo.CurrentCulture), Number, 24, Brushes.White, middle.Y - 3);
        Write(Icon, Icons, 14, Grey, middle.Y + 24);

        void Write(string text, Typeface face, double size, Brush brush, double y)
        {
            var line = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(line, new(middle.X - line.Width / 2, y - line.Height / 2));
        }
    }

    static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
