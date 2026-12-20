using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>A video call over the whole screen. Escape goes back to the island.</summary>
sealed class CallScreen : Window
{
    public CallView View { get; } = new() { IsFull = true };

    public CallScreen(Desktop.Monitor monitor)
    {
        (WindowStyle, ResizeMode, ShowInTaskbar, Topmost, WindowStartupLocation, Title) = (WindowStyle.None, ResizeMode.NoResize, false, true, WindowStartupLocation.Manual, "Dyna call");
        (Background, Foreground, FontFamily, FontSize) = (Brushes.Black, (Brush)FindResource("Text"), new("Segoe UI Variable Text, Segoe UI"), 14);
        Content = View;
        SourceInitialized += (_, _) =>
        {
            var at = monitor.Bounds;
            Desktop.Cover(new WindowInteropHelper(this).Handle, new(at.Left, at.Top, at.Right - at.Left, at.Bottom - at.Top));
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }
}
