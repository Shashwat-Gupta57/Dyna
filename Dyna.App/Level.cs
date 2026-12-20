using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>A ruler of fine lines that is lit up to its value. The lines rise around it, higher while the mouse is there.</summary>
public sealed class Level : FrameworkElement
{
    static readonly Typeface Icons = new("Segoe Fluent Icons"), Digits = new("Segoe UI Variable Text, Segoe UI");
    const int Lines = 49;
    const double Left = 30, Right = 34, Thickness = 2; // room for the icon and the number
    static readonly Brush Unlit = Frozen(Color.FromRgb(0x48, 0x48, 0x4A)), Here = Frozen(Color.FromRgb(0x4C, 0xC2, 0xFF)), Grey = Frozen(Color.FromRgb(0xA1, 0xA1, 0xA8));
    static readonly DependencyProperty SwellProperty = DependencyProperty.Register("Swell", typeof(double), typeof(Level),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    double? wanted;
    bool applying;

    public string Icon { get; set; } = "";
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
        wanted = dragged = Math.Clamp((e.GetPosition(this).X - Left) / (ActualWidth - Left - Right), 0, 1);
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

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new(0, 0, ActualWidth, ActualHeight)); // all of it can be dragged
        double middle = ActualHeight / 2, step = (ActualWidth - Left - Right - Thickness) / (Lines - 1);
        double at = Shown * (Lines - 1), rise = 5 + 13 * (double)GetValue(SwellProperty);
        for (int i = 0; i < Lines; i++)
        {
            double away = (i - at) / 2.6, height = 7 + rise * Math.Exp(-away * away);
            var brush = i == (int)Math.Round(at) ? Here : i < at ? Brushes.White : Unlit;
            dc.DrawRoundedRectangle(brush, null, new(Left + i * step, middle - height / 2, Thickness, height), Thickness / 2, Thickness / 2);
        }
        Write(Icon, Icons, 15, Grey, 0);
        Write(Math.Round(Shown * 100).ToString(CultureInfo.CurrentCulture), Digits, 12, Brushes.White, 1);

        void Write(string text, Typeface face, double size, Brush brush, double side)
        {
            var line = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(line, new((ActualWidth - line.Width) * side, middle - line.Height / 2));
        }
    }

    static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
