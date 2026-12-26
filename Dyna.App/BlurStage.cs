using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Windows.Graphics.DirectX;
using Windows.Graphics.Effects;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;
using Forms = System.Windows.Forms;

namespace Dyna.App;

/// <summary>
/// A window drawn by Windows' own compositor, so that a blur (or <see cref="Warp"/>) of the whole screen runs on the graphics card at its full rate, also while the processor
/// is busy with starting an app. WPF can't: Dyna draws in software. Below is the place as it was, above it the live picture, which gets sharp or is pulled out.
/// It is left out of pictures of the screen, or it would see itself. Belongs to the thread that made it, which has to handle messages. Each app that
/// opens has one of its own; they share the <see cref="Card"/>.
/// </summary>
sealed unsafe class BlurStage : Forms.NativeWindow, IDisposable
{
    /// <summary>The compositor and the graphics card. Takes a moment to make, and goes with the last stage that uses it.</summary>
    internal sealed class Card
    {
        public const string Amount = "Blur.BlurAmount";
        [ThreadStatic] static object? queue; // one for each thread, also for the next card on it
        public readonly nint Device, Context;
        public readonly Compositor Compositor;
        public readonly CompositionGraphicsDevice Graphics;
        public readonly CompositionEffectFactory Blurs;
        int users;

        public Card()
        {
            if (queue is null)
            {
                Check(CreateDispatcherQueueController(new() { Size = sizeof(QueueOptions), Thread = 2 /* this one */, Apartment = 0 }, out nint controller));
                queue = Take(controller, MarshalInspectable<object>.FromAbi);
            }
            Compositor = new();
            nint adapter = Driving();
            int told = D3D11CreateDevice(adapter, adapter == 0 ? 1 /* the graphics card */ : 0 /* that one */, 0, 0x20 /* for BGRA */, 0, 0, 7, out Device, 0, out Context);
            if (adapter != 0) Marshal.Release(adapter);
            Check(told);
            nint made;
            using (var interop = Ask(Compositor, new("25297D5C-3AD4-4C9C-B5CF-E36A38512330")))
                Check(((delegate* unmanaged<nint, nint, nint*, int>)interop[5])(interop.At, Device, &made));
            Graphics = Take(made, CompositionGraphicsDevice.FromAbi);
            Blurs = Compositor.CreateEffectFactory(new Blur(), [Amount]);
        }

        /// <summary>
        /// The card the main screen is connected to, or 0. A laptop with two gives programs the strong one, which sleeps on battery: waking it takes up to
        /// seconds, and every picture has to go from one to the other.
        /// </summary>
        static nint Driving()
        {
            var screen = new DisplayAdapter();
            var name = Forms.Screen.PrimaryScreen?.DeviceName ?? "";
            for (int i = 0; i < Math.Min(31, name.Length); i++) screen.Name[i] = name[i];
            if (D3DKMTOpenAdapterFromGdiDisplayName(&screen) != 0) return 0;
            uint opened = screen.Adapter;
            D3DKMTCloseAdapter(&opened);
            if (CreateDXGIFactory1(new("1BC6EA02-EF36-464F-BF0C-21CA39E5168A"), out nint factory) != 0) return 0;
            nint found;
            Guid adapter = new("2411E7E1-12AC-4CCF-BD14-9798E8534DC0");
            int told = ((delegate* unmanaged<nint, long, Guid*, nint*, int>)(*(nint**)factory)[26] /* EnumAdapterByLuid */)(factory, screen.Luid, &adapter, &found);
            Marshal.Release(factory);
            return told == 0 ? found : 0;
        }

        public Card Use()
        {
            users++;
            return this;
        }

        public void Leave()
        {
            if (--users > 0) return;
            Blurs.Dispose();
            Graphics.Dispose();
            Compositor.Dispose();
            Marshal.Release(Context);
            Marshal.Release(Device);
        }
    }

    static readonly HashSet<nint> stages = []; // the windows
    readonly Card card;
    nint context => card.Context;
    Compositor compositor => card.Compositor;
    readonly DesktopWindowTarget target;
    readonly bool isSecret;
    readonly ContainerVisual root;
    readonly Warp warp;
    readonly System.Numerics.Vector4[] lines = new System.Numerics.Vector4[Warp.Count];
    CompositionDrawingSurface? live;
    Action? start; // the blur, which then moves by itself
    Scene? scene;
    (Area Screen, InsetClip Part)? curtain;
    (Area Stage, Area End, float Grain, float Scatter, Edge From, float Radius)? dust;
    (Area Stage, Area End, System.Numerics.Vector3 From, Edge Edge, float Radius)? pull; // null while it is a blur

    /// <param name="isSecret">Left out of pictures of the screen. Not in tests, which look at it.</param>
    public BlurStage(Card? card = null, bool isSecret = true)
    {
        (this.card, this.isSecret) = ((card ?? new()).Use(), isSecret);
        CreateHandle(new()
        {
            Caption = "Dyna opening", Style = unchecked((int)0x80000000) /* popup */, X = -32000, Width = 1, Height = 1,
            ExStyle = 0x08000000 /* never active */ | 0x00200000 /* drawn by the compositor */ | 0x80000 /* layered */ | 0x80 /* tool window */ | 0x20 /* lets the mouse through */ | 0x8 /* topmost */,
        });
        SetLayeredWindowAttributes(Handle, 0, 255, 2);
        if (isSecret && !SetWindowDisplayAffinity(Handle, 0x11 /* left out */)) throw new NotSupportedException();
        SetPropW(Handle, "NonRudeHWND", 1); // or Windows takes it for a full-screen game, and Dyna leaves it alone
        stages.Add(Handle);
        nint made;
        using (var interop = Ask(compositor, new("29E691FA-4567-4DCA-B319-D0F207EB6807")))
            Check(((delegate* unmanaged<nint, nint, int, nint*, int>)interop[3])(interop.At, Handle, 0, &made));
        target = Take(made, DesktopWindowTarget.FromAbi);
        target.Root = root = compositor.CreateContainerVisual();
        warp = new(this.card.Device, context);
    }

    /// <summary>
    /// Covers this place with the picture of how it was, and lets what comes there get sharp. Nothing around it is touched. As with all of them, nothing
    /// moves before <see cref="Move"/>. Without that picture the app has just been closed: then it is the only thing shown, and it goes backwards.
    /// </summary>
    /// <param name="radius">Of the app's round corners.</param>
    public void Deblur(Shot? was, Area place, int length, float amount, float radius)
    {
        Clear();
        var size = new System.Numerics.Vector2(place.Width, place.Height);
        var round = compositor.CreateRoundedRectangleGeometry();
        (round.Size, round.CornerRadius) = (size, new(radius));
        root.Clip = compositor.CreateGeometricClip(round);
        live = Surface(place);
        if (was is not null)
        {
            Draw(live, was, place);
            Below(was, place, place);
        }
        var blur = card.Blurs.CreateBrush();
        blur.SetSourceParameter("picture", compositor.CreateSurfaceBrush(live));
        var above = compositor.CreateSpriteVisual();
        (above.Size, above.Brush, above.Opacity) = (size, blur, was is null ? 1 : 0);
        root.Children.InsertAtTop(above);
        Put(place);
        start = () =>
        {
            var ease = compositor.CreateCubicBezierEasingFunction(new(0.45f, 0), new(0.3f, 1));
            var sharpen = compositor.CreateScalarKeyFrameAnimation();
            sharpen.InsertKeyFrame(0, was is null ? 0 : amount);
            sharpen.InsertKeyFrame(1, was is null ? amount : 0, ease);
            sharpen.Duration = TimeSpan.FromMilliseconds(length * 0.92); // sharp for a moment before the real one is seen again
            blur.Properties.StartAnimation(Card.Amount, sharpen);
            var appear = compositor.CreateScalarKeyFrameAnimation();
            appear.InsertKeyFrame(0, was is null ? 1 : 0);
            appear.InsertKeyFrame(1, was is null ? 0 : 1, compositor.CreateLinearEasingFunction());
            appear.Duration = TimeSpan.FromMilliseconds(length * 0.3);
            if (was is null) (appear.DelayTime, appear.Duration) = (TimeSpan.FromMilliseconds(length * 0.4), TimeSpan.FromMilliseconds(length * 0.55));
            above.StartAnimation("Opacity", appear);
        };
    }

    /// <summary>Hides the app with its shadow behind the picture of how it was there, until it has come out of this place at the edge of the screen.</summary>
    /// <param name="hidden">The app's place with room for its shadow.</param>
    public void Pull(Shot? was, Area screen, Area place, Area hidden, Place from, float neck, float radius)
    {
        Clear();
        // All as if the edge were at the bottom.
        var (all, end, room) = (PullOut.Turn(screen, screen, from.Edge), PullOut.Turn(place, screen, from.Edge), PullOut.Turn(hidden, screen, from.Edge));
        int middle = all.Width * (1 + 2 * (int)from.Spot) / 6, half = (int)Math.Ceiling(neck / 2);
        int left = Math.Min(room.X, middle - half), right = Math.Max(room.X + room.Width, middle + half);
        var turned = new Area(left, room.Y, right - left, all.Height - room.Y);
        pull = (turned, end with { X = end.X - turned.X, Y = end.Y - turned.Y }, new(middle - turned.X, turned.Height, neck), from.Edge, radius);
        var stage = PullOut.TurnBack(turned, screen, from.Edge);
        warp.Begin(place.Width, place.Height);
        live = Surface(stage);
        Move(0);
        if (was is not null) Below(was, hidden, stage);
        var above = compositor.CreateSpriteVisual();
        (above.Size, above.Brush) = (new(stage.Width, stage.Height), compositor.CreateSurfaceBrush(live));
        root.Children.InsertAtTop(above);
        Put(stage);
    }

    /// <summary>Hides the app with its shadow behind the picture of how it was there, while it is put together on the whole screen.</summary>
    /// <param name="hidden">The app's place with room for its shadow.</param>
    public Scene Play(Opening how, Shot? was, Area stage, Area place, Area hidden, float scale, float radius)
    {
        Clear();
        live = Surface(place);
        var under = was is null ? null : Below(was, hidden, stage);
        Setting setting = new(compositor, root, live, under, Surface, place with { X = place.X - stage.X, Y = place.Y - stage.Y }, new(stage.Width, stage.Height), scale, radius);
        scene = how == Opening.Blueprint ? new Drafting(setting) : new Building(setting);
        Put(stage);
        return scene;
    }

    /// <summary>Hides the app with its shadow behind the picture of how it was there, until it has come together out of dust.</summary>
    /// <param name="around">The app's place with room for its shadow and the dust.</param>
    /// <param name="from">Where the first of it comes together.</param>
    public void Dust(Shot? was, Area place, Area around, Edge from, float scale, float radius)
    {
        Clear();
        // Never too many grains for a small graphics card.
        float grain = MathF.Ceiling(Math.Max(3 * scale, MathF.Sqrt((float)place.Width * place.Height / 140_000)));
        dust = (around, place with { X = place.X - around.X, Y = place.Y - around.Y }, grain, 170 * scale, from, radius);
        warp.Begin(place.Width, place.Height);
        live = Surface(around);
        Move(0);
        if (was is not null) Below(was, around, around);
        var above = compositor.CreateSpriteVisual();
        (above.Size, above.Brush) = (new(around.Width, around.Height), compositor.CreateSurfaceBrush(live));
        root.Children.InsertAtTop(above);
        Put(around);
    }

    /// <summary>How far it is pulled out or come together, from 0 to 1. The blur moves by itself.</summary>
    public void Move(double time)
    {
        start?.Invoke();
        start = null;
        if (live is not null && dust is { } d) Into(live, (into, x, y) => warp.DrawDust(into, x, y, d.Stage, d.End, d.Grain, d.Scatter, d.From, d.Radius, (float)time));
        if (live is null || pull is not { } p) return;
        PullOut.Lines(lines, time, p.End, p.From, p.Stage.Height);
        Into(live, (into, x, y) => warp.Draw(into, x, y, (p.Stage.Width, p.Stage.Height), p.End, p.Edge, lines, p.Radius, (float)Math.Min(1, time / 0.12)));
    }

    /// <summary>Gives way to the real app below, which looks the same but has a shadow.</summary>
    public void Fade(int length)
    {
        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(1, 0, compositor.CreateLinearEasingFunction());
        fade.Duration = TimeSpan.FromMilliseconds(length);
        root.StartAnimation("Opacity", fade);
    }

    /// <summary>The app as it looks now.</summary>
    public void Show(Shot shot)
    {
        if (pull is not null || dust is not null) warp.Update(shot.Pixels, shot.Place.Width);
        else if (live is not null) Draw(live, shot, shot.Place);
    }

    SpriteVisual Below(Shot was, Area place, Area stage)
    {
        var surface = Surface(place);
        Draw(surface, was, place);
        var below = compositor.CreateSpriteVisual();
        (below.Size, below.Offset, below.Brush) = (new(place.Width, place.Height), new(place.X - stage.X, place.Y - stage.Y, 0), compositor.CreateSurfaceBrush(surface));
        root.Children.InsertAtBottom(below);
        return below;
    }

    /// <summary>
    /// A picture of a whole screen, on the graphics card but not seen yet. Windows takes about 50 ms to show anything new, more on battery, but
    /// <see cref="Drop"/> needs only its next frame.
    /// </summary>
    public void Hang(Shot picture)
    {
        if (curtain?.Screen != picture.Place)
        {
            Clear();
            live = Surface(picture.Place);
            var all = compositor.CreateSpriteVisual();
            (all.Size, all.Brush) = (new(picture.Place.Width, picture.Place.Height), compositor.CreateSurfaceBrush(live));
            root.Children.InsertAtTop(all);
            curtain = (picture.Place, compositor.CreateInsetClip());
            root.Clip = curtain.Value.Part;
            Cloak(true);
            Put(picture.Place);
        }
        Draw(live!, picture, picture.Place);
    }

    /// <summary>Shows this part of it, above all that plays. False when it is a picture of another screen.</summary>
    public bool Drop(Area part)
    {
        if (curtain is not var (screen, shown) || part != Openings.Around(part, screen, 0)) return false;
        shown.LeftInset = part.X - screen.X;
        shown.TopInset = part.Y - screen.Y;
        shown.RightInset = screen.X + screen.Width - part.X - part.Width;
        shown.BottomInset = screen.Y + screen.Height - part.Y - part.Height;
        Put(screen);
        Cloak(false);
        return true;
    }

    public void Raise() => Cloak(true);

    /// <summary>Until what was put on it is really on the screen.</summary>
    public Task Shown() => compositor.RequestCommitAsync().AsTask().ContinueWith(_ => { DwmFlush(); DwmFlush(); }, TaskScheduler.Default);

    void Cloak(bool on)
    {
        int value = on ? 1 : 0;
        DwmSetWindowAttribute(Handle, 13 /* cloak */, ref value, sizeof(int));
    }

    void Put(Area stage)
    {
        root.Size = new(stage.Width, stage.Height);
        // The app that opened last is in front, and so is its stage: above the others.
        SetWindowPos(Handle, isSecret ? Desktop.LowestTopmost(but: stages) : -1 /* tests are above all */, stage.X, stage.Y, stage.Width, stage.Height, 0x0050 /* no activate, show */);
    }

    /// <summary>
    /// Many apps are on top of all for a moment to get to the front, Chrome and those made like it for example, and then above this cover too.
    /// It goes right above the app, so that taskbar and islands stay above both.
    /// </summary>
    public void StayAbove(nint app)
    {
        if ((GetWindowLongW(app, -20) & 8 /* topmost */) == 0) return;
        nint above = GetWindow(app, 3 /* the one above */);
        for (nint w = above; w != 0; w = GetWindow(w, 3)) if (w == Handle) return;
        SetWindowPos(Handle, above == 0 ? -1 : above, 0, 0, 0, 0, 0x0013 /* no move, no size, no activate */);
    }

    public void End()
    {
        ShowWindow(Handle, 0);
        Clear();
    }

    void Clear()
    {
        foreach (var visual in root.Children.ToList())
        {
            ((visual as SpriteVisual)?.Brush as CompositionSurfaceBrush)?.Surface.As<IDisposable>().Dispose();
            visual.Dispose();
        }
        live?.Dispose();
        scene?.Dispose();
        (live, pull, dust, scene, start, root.Clip, curtain) = (null, null, null, null, null, null, null);
        root.StopAnimation("Opacity");
        root.Opacity = 1;
    }

    CompositionDrawingSurface Surface(Area size) => card.Graphics.CreateDrawingSurface(new(size.Width, size.Height), DirectXPixelFormat.B8G8R8A8UIntNormalized, DirectXAlphaMode.Premultiplied);

    /// <summary>A small picture, from the top left, four bytes for each pixel.</summary>
    CompositionDrawingSurface Surface(byte[] pixels, int width, int height)
    {
        var surface = Surface(new Area(0, 0, width, height));
        fixed (byte* from = pixels) Draw(surface, (nint)from, width, width, height);
        return surface;
    }

    /// <summary>This place out of the picture, which has to contain it.</summary>
    void Draw(CompositionDrawingSurface surface, Shot shot, Area place) =>
        Draw(surface, shot.Pixels + ((place.Y - shot.Place.Y) * shot.Place.Width + place.X - shot.Place.X) * 4, shot.Place.Width, place.Width, place.Height);

    void Draw(CompositionDrawingSurface surface, nint pixels, int line, int width, int height) => Into(surface, (into, x, y) =>
    {
        int* box = stackalloc int[] { x, y, 0, x + width, y + height, 1 };
        ((delegate* unmanaged<nint, nint, uint, int*, nint, uint, uint, void>)(*(nint**)context)[48] /* UpdateSubresource */)(context, into, 0, box, pixels, (uint)line * 4, 0);
    });

    void Into(CompositionDrawingSurface surface, Action<nint, int, int> draw)
    {
        using var interop = Ask(surface, new("FD04E6E3-FE0C-4C3C-AB19-A07601A576EE"));
        Guid texture = new("6F15AAF2-D208-4E89-9AB4-489535D34F9C");
        nint into;
        int* offset = stackalloc int[2]; // Windows keeps several surfaces in one texture
        Check(((delegate* unmanaged<nint, nint, Guid*, nint*, int*, int>)interop[3])(interop.At, 0, &texture, &into, offset));
        try { draw(into, offset[0], offset[1]); }
        finally
        {
            Marshal.Release(into);
            Check(((delegate* unmanaged<nint, int>)interop[4])(interop.At));
        }
    }

    public void Dispose()
    {
        root?.Dispose();
        live?.Dispose();
        warp?.Dispose();
        scene?.Dispose();
        target?.Dispose();
        card.Leave();
        stages.Remove(Handle);
        DestroyHandle();
    }

    static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    /// <summary>From here on .NET holds it.</summary>
    static T Take<T>(nint made, Func<nint, T> from)
    {
        try { return from(made); }
        finally { Marshal.Release(made); }
    }

    static Interop Ask(object of, Guid id)
    {
        nint from = MarshalInspectable<object>.FromManaged(of);
        try
        {
            Check(Marshal.QueryInterface(from, in id, out nint at));
            return new(at);
        }
        finally { Marshal.Release(from); }
    }

    /// <summary>One of Windows' interfaces that .NET doesn't know, called by the number of the function.</summary>
    readonly struct Interop(nint at) : IDisposable
    {
        public nint At => at;
        public nint this[int function] => (*(nint**)at)[function];
        public void Dispose() => Marshal.Release(at);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct DisplayAdapter { public fixed char Name[32]; public uint Adapter; public long Luid; public uint Source; }

    [DllImport("gdi32")] static extern int D3DKMTOpenAdapterFromGdiDisplayName(DisplayAdapter* screen);
    [DllImport("gdi32")] static extern int D3DKMTCloseAdapter(uint* adapter);
    [DllImport("dxgi")] static extern int CreateDXGIFactory1(in Guid what, out nint factory);

    [StructLayout(LayoutKind.Sequential)]
    struct QueueOptions { public int Size, Thread, Apartment; }

    [DllImport("coremessaging")] static extern int CreateDispatcherQueueController(QueueOptions options, out nint controller);
    [DllImport("d3d11")] static extern int D3D11CreateDevice(nint adapter, int driver, nint software, uint flags, nint levels, uint count, uint sdk, out nint device, nint level, out nint context);
    [DllImport("user32")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool SetPropW(nint window, string name, nint value);
    [DllImport("dwmapi")] static extern int DwmFlush();
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("user32")] static extern nint GetWindow(nint window, uint which);
    [DllImport("user32")] static extern int GetWindowLongW(nint window, int index);
    [DllImport("user32")] static extern bool ShowWindow(nint window, int how);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);
    [DllImport("user32")] static extern bool SetWindowDisplayAffinity(nint window, uint affinity);
}

/// <summary>Direct2D's Gaussian blur, described for the compositor. Only a large package has this ready made.</summary>
sealed class Blur : IGraphicsEffect, ICustomQueryInterface
{
    static readonly StrategyBasedComWrappers wrappers = new();
    readonly BlurDescription description = new();

    public string Name { get; set; } = "Blur";

    CustomQueryInterfaceResult ICustomQueryInterface.GetInterface(ref Guid id, out nint found)
    {
        found = 0;
        if (id != typeof(IGraphicsEffectD2D1Interop).GUID) return CustomQueryInterfaceResult.NotHandled;
        nint any = wrappers.GetOrCreateComInterfaceForObject(description, CreateComInterfaceFlags.None);
        Marshal.QueryInterface(any, in id, out found);
        Marshal.Release(any);
        return CustomQueryInterfaceResult.Handled;
    }
}

[GeneratedComInterface, Guid("2FC57384-A068-44D7-A331-30982FCF7177")]
partial interface IGraphicsEffectD2D1Interop
{
    Guid GetEffectId();
    void GetNamedPropertyMapping([MarshalAs(UnmanagedType.LPWStr)] string name, out uint index, out int mapping);
    uint GetPropertyCount();
    nint GetProperty(uint index);
    nint GetSource(uint index);
    uint GetSourceCount();
}

[GeneratedComClass]
sealed partial class BlurDescription : IGraphicsEffectD2D1Interop
{
    static readonly Guid propertyValue = new("4BD682DD-7554-40E9-9A9B-82654EDE7E62");
    readonly IGraphicsEffectSource source = new CompositionEffectSourceParameter("picture");

    public Guid GetEffectId() => new("1FEB6D69-2FE6-4AC9-8C58-1D7F93E7A6A5");
    public void GetNamedPropertyMapping(string name, out uint index, out int mapping) => (index, mapping) = (0, 1 /* as it is */); // only the amount is asked for
    public uint GetPropertyCount() => 3;
    public uint GetSourceCount() => 1;
    public nint GetSource(uint index) => MarshalInterface<IGraphicsEffectSource>.FromManaged(source);

    public unsafe nint GetProperty(uint index)
    {
        // Boxed by Windows: the compositor doesn't take .NET's boxes ("Unexpected property type").
        using var boxes = ActivationFactory.Get("Windows.Foundation.PropertyValue", new("629BDBC8-D932-4FF4-96B9-8D96C5C1E858"));
        nint at = boxes.ThisPtr, any;
        // The amount; balanced between speed and quality; hard at the edges, or they would let the place as it was through.
        Marshal.ThrowExceptionForHR(index == 0
            ? ((delegate* unmanaged<nint, float, nint*, int>)(*(nint**)at)[14])(at, 0, &any)
            : ((delegate* unmanaged<nint, uint, nint*, int>)(*(nint**)at)[11])(at, 1, &any));
        try
        {
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(any, in propertyValue, out nint found));
            return found;
        }
        finally { Marshal.Release(any); }
    }
}
