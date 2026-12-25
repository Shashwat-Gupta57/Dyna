using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace Dyna.App;

/// <summary>
/// The shape of "Pull out": the app comes out of a place at the edge of the screen like a cloth. Every line of it takes the same way, the farthest one
/// first, so that it is wide there and still narrow at the edge. Worked out as if it always were the bottom edge; <see cref="Turn"/> makes it the others.
/// </summary>
static class PullOut
{
    const double Behind = 0.75; // how much later the last line starts, in ways of one line

    static Place? last;

    /// <summary>Those that Random chooses from: all, if every one was left out.</summary>
    public static List<Place> ForRandom => Place.All.Where(p => !Settings.Current.PullLeftOut.Contains(p.Name)).ToList() is { Count: > 0 } some ? some : [.. Place.All];

    /// <summary>The chosen place, or a random one, which isn't the same twice in a row.</summary>
    public static Place Next() => Settings.Current.PullRandom ? (last = Fading.Another(ForRandom, last)).Value : new(Settings.Current.PullEdge, Settings.Current.PullSpot);

    /// <summary>An area of the screen as it is when the screen is turned so that this edge is at the bottom. Left and right also change places with top and bottom.</summary>
    public static Area Turn(Area a, Area screen, Edge edge)
    {
        var (x, y) = (a.X - screen.X, a.Y - screen.Y);
        return edge switch
        {
            Edge.Bottom => a with { X = x, Y = y },
            Edge.Top => a with { X = x, Y = screen.Height - y - a.Height },
            Edge.Right => new(y, x, a.Height, a.Width),
            _ => new(y, screen.Width - x - a.Width, a.Height, a.Width),
        };
    }

    public static Area TurnBack(Area a, Area screen, Edge edge) => edge switch
    {
        Edge.Bottom => a with { X = screen.X + a.X, Y = screen.Y + a.Y },
        Edge.Top => a with { X = screen.X + a.X, Y = screen.Y + screen.Height - a.Y - a.Height },
        Edge.Right => new(screen.X + a.Y, screen.Y + a.X, a.Height, a.Width),
        _ => new(screen.X + screen.Width - a.Y - a.Height, screen.Y + a.X, a.Height, a.Width),
    };

    /// <summary>
    /// Where the lines of the picture are at this time (0 to 1), from the top to the bottom, each as its height, middle, width, and place in the picture
    /// (0 to 1). The first and the last line only reach to the ends of the stage, outside the picture.
    /// </summary>
    /// <param name="end">Where the app will be on the stage.</param>
    /// <param name="from">The place at the edge, on the stage, and how wide the cloth is there.</param>
    public static void Lines(Span<Vector4> lines, double time, Area end, Vector3 from, int stage)
    {
        int last = lines.Length - 3;
        for (int i = 0; i <= last; i++)
        {
            double at = i / (double)last;
            double up = Soft(Math.Clamp(time * (1 + Behind) - at * Behind, 0, 1)), wide = Soft(up);
            lines[i + 1] = new((float)(from.Y + (end.Y + at * end.Height - from.Y) * up), (float)(from.X + (end.X + end.Width / 2.0 - from.X) * wide), (float)(from.Z + (end.Width - from.Z) * wide), (float)at);
        }
        var (top, bottom) = (lines[1], lines[^2]);
        lines[0] = top with { X = 0, W = -top.X / end.Height };
        lines[^1] = bottom with { X = stage, W = 1 + (stage - bottom.X) / end.Height };
    }

    static double Soft(double x) => x * x * (3 - 2 * x);
}

/// <summary>Draws a picture on the graphics card, line by line where it is wanted (<see cref="PullOut.Lines"/>). Edges and round corners are smooth.</summary>
sealed unsafe class Warp : IDisposable
{
    public const int Count = 256;
    const string Shaders = """
        cbuffer Frame : register(b0) { float4 stage; float4 look; float4 lines[256]; }
        Texture2D picture : register(t0);
        SamplerState smooth : register(s0);
        // The same as PullOut.Turn, from 0 to 1.
        float2 Turned(float2 at) { return stage.w == 1 ? at : stage.w == 0 ? float2(at.x, 1 - at.y) : stage.w == 3 ? at.yx : float2(1 - at.y, at.x); }
        struct Spot { float4 at : SV_Position; float4 on : TEXCOORD0; }; // x on the stage, and of its line the middle, width, and place in the picture
        Spot Corner(uint id : SV_VertexID)
        {
            float4 l = lines[id >> 1];
            bool mirrored = stage.w == 0 || stage.w == 3; // or it would be seen from behind, which isn't drawn
            float x = ((id & 1) != (mirrored ? 1u : 0u)) * stage.x;
            Spot spot;
            float2 at = Turned(float2(x, l.x) / stage.xy);
            spot.at = float4(at.x * 2 - 1, 1 - at.y * 2, 0, 1);
            spot.on = float4(x, l.yzw);
            return spot;
        }
        float4 Colour(Spot spot) : SV_Target
        {
            float2 at = float2((spot.on.x - spot.on.y) / spot.on.z + 0.5, spot.on.w);
            float2 half_ = look.xy / 2, q = abs(at * look.xy - half_) - half_ + look.z;
            float away = length(max(q, 0)) + min(max(q.x, q.y), 0) - look.z;
            float inside = saturate(0.5 - away / max(fwidth(away), 0.0001));
            float4 colour = 0;
            float skipped = max(0, 1 / spot.on.z - 1 / look.x); // what is squeezed would flicker, so all of it counts
            for (int i = 0; i < 16; i++) colour += picture.SampleLevel(smooth, Turned(at + float2(((i + 0.5) / 16 - 0.5) * skipped, 0)), 0);
            return colour / 16 * inside * stage.z;
        }
        """;
    /// <summary>
    /// The app out of dust: each grain is a small square of it, which flies in from the side it was blown to. Those at the chosen edge come first. When it has
    /// arrived, it is as large as its part of the picture, so that they make up the whole of it without a gap.
    /// </summary>
    const string Dust = """
        cbuffer Frame : register(b0) { float4 stage; float4 look; float4 place; }
        Texture2D picture : register(t0);
        SamplerState smooth : register(s0);
        struct Spot { float4 at : SV_Position; float3 on : TEXCOORD0; }; // the pixel of the picture, and how much it is seen
        float Chance(uint2 of, uint which)
        {
            uint h = of.x * 73856093u ^ of.y * 19349663u ^ which * 83492791u;
            h = (h ^ (h >> 15)) * 2246822519u; h = (h ^ (h >> 13)) * 3266489917u;
            return ((h ^ (h >> 16)) & 0xFFFFu) / 65536.0;
        }
        float Cloud(float2 at) // soft patches, so that the edge between dust and app isn't a line
        {
            uint2 c = (uint2)at; float2 f = frac(at); f = f * f * (3 - 2 * f);
            return lerp(lerp(Chance(c, 9), Chance(c + uint2(1, 0), 9), f.x), lerp(Chance(c + uint2(0, 1), 9), Chance(c + uint2(1, 1), 9), f.x), f.y);
        }
        Spot Grain(uint id : SV_VertexID)
        {
            float2 corners[6] = { float2(0, 0), float2(1, 0), float2(0, 1), float2(1, 0), float2(1, 1), float2(0, 1) };
            uint columns = (uint)ceil(look.x / look.w), grain = id / 6;
            uint2 cell = uint2(grain % columns, grain / columns);
            float2 corner = corners[id % 6], middle = (cell + 0.5) * look.w;
            // How far from the edge where it begins; the dust comes from the other side.
            float2 part = middle / look.xy;
            float far = stage.w == 0 ? part.y : stage.w == 1 ? 1 - part.y : stage.w == 2 ? part.x : 1 - part.x;
            float flight = 0.6, turn = far * 0.6 + Cloud(middle / (look.w * 26)) * 0.3 + Chance(cell, 1) * 0.1;
            float t = saturate((stage.z * (1 + flight) - turn) / flight), left = pow(1 - t, 3);
            float along = Chance(cell, 2) * 1.5 - 0.3, aside = 0.25 - Chance(cell, 3) * 1.2;
            float2 blown = (stage.w == 0 ? float2(aside, along) : stage.w == 1 ? float2(aside, -along) : stage.w == 2 ? float2(along, aside) : float2(-along, aside)) * place.z;
            blown += float2(sin(stage.z * 9 + middle.y * 0.02), cos(stage.z * 8 + middle.x * 0.02)) * place.z * 0.18;
            float2 at = place.xy + middle + blown * left + (corner - 0.5) * look.w * lerp(0.3, 1, t * t);
            Spot spot;
            spot.at = float4(at.x / stage.x * 2 - 1, 1 - at.y / stage.y * 2, 0, 1);
            spot.on = float3((cell + corner) * look.w, saturate(t * 3));
            return spot;
        }
        float4 GrainColour(Spot spot) : SV_Target
        {
            float2 half_ = look.xy / 2, q = abs(spot.on.xy - half_) - half_ + look.z;
            float away = length(max(q, 0)) + min(max(q.x, q.y), 0) - look.z;
            return picture.SampleLevel(smooth, spot.on.xy / look.xy, 0) * saturate(0.5 - away) * spot.on.z;
        }
        Spot Everywhere(uint id : SV_VertexID)
        {
            Spot spot;
            spot.at = float4((id & 1) * 2.0 - 1, 1 - (id >> 1) * 2.0, 0, 1);
            spot.on = 0;
            return spot;
        }
        float4 Nothing(Spot spot) : SV_Target { return 0; }
        """;
    readonly nint device, context, frame, corner, colour, grain, grainColour, everywhere, nothing, mixes;
    nint picture, view;

    /// <summary>Both belong to the stage, and stay longer than this.</summary>
    public Warp(nint device, nint context)
    {
        (this.device, this.context) = (device, context);
        uint* about = stackalloc uint[] { 16 * (2 + Count), 0, 4 /* constants */, 0, 0, 0 };
        nint made;
        Check(((delegate* unmanaged<nint, uint*, nint, nint*, int>)Of(device, 3) /* CreateBuffer */)(device, about, 0, &made));
        frame = made;
        (corner, colour) = (Shader(Shaders, "Corner", "vs_4_0", 12), Shader(Shaders, "Colour", "ps_4_0", 15));
        (grain, grainColour) = (Shader(Dust, "Grain", "vs_4_0", 12), Shader(Dust, "GrainColour", "ps_4_0", 15));
        (everywhere, nothing) = (Shader(Dust, "Everywhere", "vs_4_0", 12), Shader(Dust, "Nothing", "ps_4_0", 15));
        // One above the other, as far as it is see-through. The same for all of its eight places.
        uint* mix = stackalloc uint[2 + 8 * 8];
        new Span<uint>(mix, 66).Clear();
        uint[] one = [1, 2 /* one */, 6 /* what the source leaves */, 1 /* add */, 2, 6, 1, 15 /* all colours */];
        one.CopyTo(new Span<uint>(mix + 2, 8));
        Check(((delegate* unmanaged<nint, uint*, nint*, int>)Of(device, 20) /* CreateBlendState */)(device, mix, &made));
        mixes = made;
    }

    nint Shader(string source, string name, string kind, int create)
    {
        byte[] text = Encoding.ASCII.GetBytes(source);
        Check(D3DCompile(text, text.Length, 0, 0, 0, name, kind, 0, 0, out nint code, 0));
        try
        {
            nint made, start = ((delegate* unmanaged<nint, nint>)Of(code, 3))(code), length = ((delegate* unmanaged<nint, nint>)Of(code, 4))(code);
            Check(((delegate* unmanaged<nint, nint, nint, nint, nint*, int>)Of(device, create))(device, start, length, 0, &made));
            return made;
        }
        finally { Marshal.Release(code); }
    }

    /// <summary>Room for a picture of this size, see-through until there is one.</summary>
    public void Begin(int width, int height)
    {
        Forget();
        uint* about = stackalloc uint[] { (uint)width, (uint)height, 1, 1, 87 /* BGRA */, 1, 0, 0, 8 /* to be read by a shader */, 0, 0 };
        nint made;
        Check(((delegate* unmanaged<nint, uint*, nint, nint*, int>)Of(device, 5) /* CreateTexture2D */)(device, about, 0, &made));
        picture = made;
        Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)Of(device, 7) /* CreateShaderResourceView */)(device, picture, 0, &made));
        view = made;
        var empty = new byte[width * height * 4];
        fixed (byte* pixels = empty) Update((nint)pixels, width);
    }

    public void Update(nint pixels, int width) =>
        ((delegate* unmanaged<nint, nint, uint, int*, nint, uint, uint, void>)Of(context, 48) /* UpdateSubresource */)(context, picture, 0, null, pixels, (uint)width * 4, 0);

    /// <param name="into">Windows' texture, where the stage starts at x and y. Nothing else in it may be touched.</param>
    /// <param name="stage">Its size, turned like the end and the lines (<see cref="PullOut.Turn"/>).</param>
    public void Draw(nint into, int x, int y, (int Width, int Height) stage, Area end, Edge edge, ReadOnlySpan<Vector4> lines, float radius, float opacity)
    {
        Vector4* values = stackalloc Vector4[2 + Count];
        values[0] = new(stage.Width, stage.Height, opacity, (float)edge);
        values[1] = new(end.Width, end.Height, radius, 0);
        lines.CopyTo(new(values + 2, Count));
        var real = edge is Edge.Left or Edge.Right ? (stage.Height, stage.Width) : stage;
        Paint(into, x, y, real, values, () => Run(corner, colour, 5 /* a strip of triangles */, Count * 2));
    }

    /// <param name="time">From 0 to 1.</param>
    /// <param name="scatter">How far the dust is blown.</param>
    public void DrawDust(nint into, int x, int y, Area stage, Area end, float size, float scatter, Edge from, float radius, float time)
    {
        Vector4* values = stackalloc Vector4[2 + Count];
        values[0] = new(stage.Width, stage.Height, time, (float)from);
        values[1] = new(end.Width, end.Height, radius, size);
        values[2] = new(end.X, end.Y, scatter, 0);
        int grains = (int)Math.Ceiling(end.Width / size) * (int)Math.Ceiling(end.Height / size);
        Paint(into, x, y, (stage.Width, stage.Height), values, () =>
        {
            Run(everywhere, nothing, 5, 4);
            ((delegate* unmanaged<nint, nint, float*, uint, void>)Of(context, 35) /* OMSetBlendState */)(context, mixes, null, 0xFFFFFFFF);
            Run(grain, grainColour, 4 /* triangles */, grains * 6);
            ((delegate* unmanaged<nint, nint, float*, uint, void>)Of(context, 35))(context, 0, null, 0xFFFFFFFF);
        });
    }

    void Run(nint corners, nint colours, uint kind, int count)
    {
        ((delegate* unmanaged<nint, uint, void>)Of(context, 24) /* IASetPrimitiveTopology */)(context, kind);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)Of(context, 11) /* VSSetShader */)(context, corners, 0, 0);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)Of(context, 9) /* PSSetShader */)(context, colours, 0, 0);
        ((delegate* unmanaged<nint, uint, uint, void>)Of(context, 13) /* Draw */)(context, (uint)count, 0);
    }

    void Paint(nint into, int x, int y, (int Width, int Height) stage, Vector4* values, Action draw)
    {
        ((delegate* unmanaged<nint, nint, uint, int*, void*, uint, uint, void>)Of(context, 48) /* UpdateSubresource */)(context, frame, 0, null, values, 0, 0);
        nint target, buffer = frame, shown = view;
        Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)Of(device, 9) /* CreateRenderTargetView */)(device, into, 0, &target));
        float* port = stackalloc float[] { x, y, stage.Width, stage.Height, 0, 1 };
        ((delegate* unmanaged<nint, uint, nint*, nint, void>)Of(context, 33) /* OMSetRenderTargets */)(context, 1, &target, 0);
        ((delegate* unmanaged<nint, uint, float*, void>)Of(context, 44) /* RSSetViewports */)(context, 1, port);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)Of(context, 7) /* VSSetConstantBuffers */)(context, 0, 1, &buffer);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)Of(context, 16) /* PSSetConstantBuffers */)(context, 0, 1, &buffer);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)Of(context, 8) /* PSSetShaderResources */)(context, 0, 1, &shown);
        draw();
        ((delegate* unmanaged<nint, uint, nint*, nint, void>)Of(context, 33))(context, 0, null, 0);
        Marshal.Release(target);
    }

    void Forget()
    {
        if (view != 0) Marshal.Release(view);
        if (picture != 0) Marshal.Release(picture);
        view = picture = 0;
    }

    public void Dispose()
    {
        Forget();
        foreach (nint made in new[] { frame, corner, colour, grain, grainColour, everywhere, nothing, mixes }) if (made != 0) Marshal.Release(made);
    }

    static nint Of(nint at, int function) => (*(nint**)at)[function];
    static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    [DllImport("d3dcompiler_47", CharSet = CharSet.Ansi)] static extern int D3DCompile(byte[] text, nint length, nint name, nint defines, nint include, string entry, string target, uint flags, uint effects, out nint code, nint errors);
}
