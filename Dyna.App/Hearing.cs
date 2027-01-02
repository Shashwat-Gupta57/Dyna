using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Wave;

namespace Dyna.App;

/// <summary>
/// Splits sound into six parts, from the kick of a drum to cymbals, and says how much each of them moves. Quiet and loud music move the same.
/// </summary>
sealed class Spectrum
{
    public const int Rate = 48000, Parts = 6;
    const int Window = 2048, Power = 11; // 43 ms: long enough to tell a kick from a voice
    const double Silence = 0.00002;
    static readonly double[] Limits = [35, 110, 260, 800, 2500, 6000, 14000]; // in hertz
    static readonly float[] Shape = [.. Enumerable.Range(0, Window).Select(i => (float)FastFourierTransform.HannWindow(i, Window))];

    readonly float[] heard = new float[1 << 15]; // the last 0.7 s, in a circle
    readonly Complex[] work = new Complex[Window];
    readonly double[] most = new double[Parts], usual = new double[Parts];
    long count;

    /// <param name="sound">Left and right in turn.</param>
    public void Add(ReadOnlySpan<float> sound)
    {
        for (int i = 0; i + 1 < sound.Length; i += 2) heard[count++ & (heard.Length - 1)] = (sound[i] + sound[i + 1]) / 2;
    }

    public void AddSilence(int frames)
    {
        for (int i = 0; i < Math.Min(frames, heard.Length); i++) heard[count++ & (heard.Length - 1)] = 0;
    }

    /// <summary>From 0 to 1 for each part, from low to high.</summary>
    /// <param name="ago">In seconds: headphones without a wire are heard later.</param>
    /// <param name="passed">Seconds since the last time.</param>
    public double[] Read(double ago, double passed)
    {
        long start = count - Window - Math.Clamp((long)(ago * Rate), 0, heard.Length - Window);
        for (int i = 0; i < Window; i++) work[i] = new() { X = start + i < 0 ? 0 : heard[(start + i) & (heard.Length - 1)] * Shape[i] };
        FastFourierTransform.FFT(true, Power, work);
        var levels = new double[Parts];
        for (int part = 0; part < Parts; part++)
        {
            int from = (int)Math.Ceiling(Limits[part] * Window / Rate), to = (int)(Limits[part + 1] * Window / Rate);
            double sum = 0;
            for (int i = from; i <= to; i++) sum += work[i].X * work[i].X + work[i].Y * work[i].Y;
            double now = Math.Sqrt(sum);
            // Measured against the loudest of the last seconds and against what is usual, so that a hit stands out from a sound that goes on.
            most[part] = Math.Max(now, most[part] * Math.Exp(-passed / 6));
            usual[part] += (now - usual[part]) * (1 - Math.Exp(-passed / 0.8));
            if (most[part] < Silence) continue;
            double whole = now / most[part], above = Math.Max(0, now - usual[part]) / Math.Max(most[part] - usual[part], most[part] * 0.15);
            levels[part] = Math.Clamp(0.4 * whole + 0.6 * Math.Min(1, above), 0, 1);
        }
        return levels;
    }
}

/// <summary>
/// Hears what the PC plays, for bars that follow the beat (<see cref="BarsLook.Beat"/>). Only while such bars move. Not the microphone: this is what goes to
/// the speakers. The last 0.7 s are in memory, and nothing is kept or passed on.
/// </summary>
static class Hearing
{
    const int Rest = 3000;
    const double Wireless = 0.15; // about what Bluetooth takes until it is heard
    static readonly Lock gate = new();
    static WasapiRecorder? recorder;
    static Spectrum spectrum = new();
    static double[]? levels;
    static string device = "";
    static double late;
    static long wanted = long.MinValue / 2, read, came, again;
    static bool busy;

    /// <summary>The six parts, or null as long as nothing can be heard. Only for the interface thread.</summary>
    public static double[]? Now()
    {
        long now = Environment.TickCount64;
        wanted = now;
        if (recorder is null)
        {
            if (!busy && now >= again) Switch(on: true);
            return null;
        }
        if (levels is not null && now - read < 25) return levels; // for several islands once
        lock (gate)
        {
            // Nothing comes while nothing plays.
            if (now - came > 120) spectrum.AddSilence((int)Math.Min(now - Math.Max(came, read), 700) * Spectrum.Rate / 1000);
            levels = spectrum.Read(late, Math.Clamp((now - read) / 1000.0, 0.01, 1));
        }
        read = now;
        return levels;
    }

    /// <summary>Stops when no bars have asked for a while, and moves to another output. Has to be asked regularly.</summary>
    public static void Tick(long now)
    {
        if (busy || recorder is null) return;
        if (now - wanted > Rest) Switch(on: false);
        else if (now >= again) Switch(on: true);
    }

    /// <summary>On a thread of its own: opening an output may take a moment.</summary>
    static void Switch(bool on)
    {
        busy = true;
        Task.Run(() =>
        {
            try
            {
                if (!on) Close();
                else Open();
            }
            catch (Exception e) when (e is COMException or InvalidOperationException or NotSupportedException or ArgumentException or UnauthorizedAccessException) { Close(); } // no output, or one that another program has for itself
            finally { (again, busy) = (Environment.TickCount64 + 2000, false); }
        });
    }

    static void Open()
    {
        using var devices = new MMDeviceEnumerator();
        if (!devices.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var output))
        {
            Close();
            return;
        }
        if (recorder is not null && output.ID == device)
        {
            output.Dispose();
            return;
        }
        Close();
        late = IsWireless(output) ? Wireless : 0;
        var made = new WasapiRecorderBuilder().WithDevice(output).WithLoopbackCapture().WithSharedMode().WithEventSync().WithBufferLength(40).WithFormat(WaveFormat.CreateIeeeFloatWaveFormat(Spectrum.Rate, 2)).Build();
        try
        {
            made.DataAvailable += (buffer, flags, _, _) =>
            {
                lock (gate)
                {
                    came = Environment.TickCount64;
                    if (flags.HasFlag(AudioClientBufferFlags.Silent)) spectrum.AddSilence(buffer.Length / 8);
                    else spectrum.Add(MemoryMarshal.Cast<byte, float>(buffer));
                }
            };
            made.RecordingStopped += (_, e) => { if (e.Exception is not null && recorder == made) Switch(on: false); }; // the output was unplugged
            made.StartRecording();
        }
        catch
        {
            made.Dispose();
            throw;
        }
        lock (gate) spectrum = new();
        (device, recorder) = (output.ID, made);
    }

    static void Close()
    {
        var old = recorder;
        (recorder, device, levels) = (null, "", null);
        old?.Dispose();
        lock (gate) spectrum = new(); // nothing of it is left
    }

    static bool IsWireless(MMDevice output)
    {
        var bus = new PropertyKey(new("a45c254e-df1c-4efd-8020-67d146a850e0"), 24);
        return output.Properties.Contains(bus) && output.Properties[bus].Value is string name && name.StartsWith("BTH");
    }
}
