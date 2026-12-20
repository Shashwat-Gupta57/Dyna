using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>
/// Shows another window here, as it is at the moment, also when that one is hidden. Windows and the graphics card draw it, above everything
/// else in this window; Dyna never gets the picture.
/// </summary>
sealed class LivePicture : FrameworkElement
{
    nint picture, owner;
    Properties last;

    /// <summary>The window that is shown.</summary>
    public nint Source { get; init; }
    /// <summary>What is left out at its top, at 100%.</summary>
    public double Above { get; init; }
    /// <summary>And at its bottom.</summary>
    public double Below { get; init; }

    /// <summary>Given a place in the window that is shown: whether something can be pressed there, and presses it if the second is true.</summary>
    public Func<Point, bool, bool>? Press { get; set; }

    public LivePicture()
    {
        MouseMove += (_, e) => Cursor = Press?.Invoke(InSource(e.GetPosition(this)), false) == true ? System.Windows.Input.Cursors.Hand : null;
        MouseLeftButtonUp += (_, e) => e.Handled = Press?.Invoke(InSource(e.GetPosition(this)), true) == true;
        Loaded += (_, _) => { CompositionTarget.Rendering -= Follow; CompositionTarget.Rendering += Follow; };
        Unloaded += (_, _) => { CompositionTarget.Rendering -= Follow; Release(); };
    }

    /// <summary>Nothing is seen of it, but the mouse finds it.</summary>
    protected override void OnRender(DrawingContext to) => to.DrawRectangle(Brushes.Transparent, null, new(RenderSize));

    internal Point InSource(Point here)
    {
        if (last.From.Right <= last.From.Left || ActualWidth < 2 || ActualHeight < 2) return new(-1, -1);
        GetWindowRect(Source, out var window);
        // The picture is only of what is inside the frame.
        var inside = new Size2();
        ClientToScreen(Source, ref inside);
        return new(inside.X - window.Left + last.From.Left + here.X / ActualWidth * (last.From.Right - last.From.Left), inside.Y - window.Top + last.From.Top + here.Y / ActualHeight * (last.From.Bottom - last.From.Top));
    }

    void Release()
    {
        if (picture != 0) DwmUnregisterThumbnail(picture);
        (picture, last) = (0, default);
    }

    /// <summary>It isn't a part of the island, so it has to be told where that is while it moves.</summary>
    void Follow(object? sender, EventArgs e)
    {
        if (PresentationSource.FromVisual(this) is not HwndSource { CompositionTarget: { } target } host || ActualWidth < 2) { Release(); return; }
        if (picture == 0 || owner != host.Handle)
        {
            Release();
            owner = host.Handle;
            if (DwmRegisterThumbnail(owner, Source, out picture) != 0) { picture = 0; return; }
        }
        if (DwmQueryThumbnailSourceSize(picture, out var size) != 0 || size.X < 10) { Release(); return; } // it was closed
        var place = TransformToAncestor(host.RootVisual).TransformBounds(new(RenderSize));
        var toPixels = target.TransformToDevice;
        place = new(place.X * toPixels.M11, place.Y * toPixels.M22, place.Width * toPixels.M11, place.Height * toPixels.M22);
        if (place.Width < 2 || place.Height < 2) return;
        double shown = 1;
        for (DependencyObject? at = this; at is UIElement part; at = VisualTreeHelper.GetParent(at)) shown *= Math.Clamp(part.Opacity, 0, 1);
        var now = new Properties
        {
            Flags = 1 | 2 | 4 | 8 | 16, Opacity = (byte)(255 * shown), Visible = 1, ClientOnly = 1,
            To = new() { Left = (int)place.Left, Top = (int)place.Top, Right = (int)place.Right, Bottom = (int)place.Bottom },
            From = Cut(size.X, size.Y, (int)(Above * toPixels.M22), (int)(Below * toPixels.M22), place.Width / place.Height),
        };
        if (now.Equals(last)) return;
        last = now;
        DwmUpdateThumbnailProperties(picture, ref now);
    }

    /// <summary>The largest part in the middle, between what is left out, that has this shape.</summary>
    internal static Desktop.RECT Cut(int width, int height, int above, int below, double shape)
    {
        if (above + below > height / 3) (above, below) = (0, 0);
        int free = height - above - below, wide = (int)Math.Min(width, free * shape), high = (int)Math.Min(free, width / shape);
        int left = (width - wide) / 2, top = above + (free - high) / 2;
        return new() { Left = left, Top = top, Right = left + wide, Bottom = top + high };
    }

    [StructLayout(LayoutKind.Sequential)] struct Size2 { public int X, Y; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Properties { public int Flags; public Desktop.RECT To, From; public byte Opacity; public int Visible, ClientOnly; }

    [DllImport("user32")] static extern bool ClientToScreen(nint window, ref Size2 point);
    [DllImport("user32")] static extern bool GetWindowRect(nint window, out Desktop.RECT at);
    [DllImport("dwmapi")] static extern int DwmRegisterThumbnail(nint to, nint from, out nint picture);
    [DllImport("dwmapi")] static extern int DwmUnregisterThumbnail(nint picture);
    [DllImport("dwmapi")] static extern int DwmUpdateThumbnailProperties(nint picture, ref Properties properties);
    [DllImport("dwmapi")] static extern int DwmQueryThumbnailSourceSize(nint picture, out Size2 size);
}
