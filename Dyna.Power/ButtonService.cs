using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.ServiceProcess;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Dyna.Power;

/// <summary>
/// Tells Dyna that the power button was pressed, so that its animation comes before the sleep. The button is taken from Windows only
/// as long as Dyna is connected and answers. It also starts with Windows, gives back what a power failure may have left taken, and ends.
/// </summary>
sealed class ButtonService : ServiceBase
{
    public const string Name = "DynaButton", Key = @"SOFTWARE\Dyna\Button";
    const string Pipe = "Dyna.Button";
    const byte Pressed = (byte)'P';
    static readonly TimeSpan Idle = TimeSpan.FromSeconds(20), Answer = TimeSpan.FromSeconds(2), Look = TimeSpan.FromSeconds(2);

    internal static ButtonActions Actions { get; } = new(new WindowsButtons(), Load, Save);

    public ButtonService() => (ServiceName, CanShutdown) = (Name, true);

    protected override void OnStart(string[] args) => Task.Run(Serve);
    protected override void OnStop() => Actions.GiveBack();
    protected override void OnShutdown() => Actions.GiveBack();

    void Serve()
    {
        try
        {
            Actions.GiveBack();
            while (true)
            {
                using var pipe = Program.Open(Pipe);
                var waiting = pipe.BeginWaitForConnection(null, null);
                if (!waiting.AsyncWaitHandle.WaitOne(Idle)) break;
                try
                {
                    pipe.EndWaitForConnection(waiting);
                    Hold(pipe);
                }
                catch (Exception e) when (e is IOException or InvalidOperationException or AggregateException) { } // Dyna has gone, or Windows' log can't be read
                finally { Actions.GiveBack(); }
            }
        }
        finally { Stop(); } // Windows starts it again when it is asked
    }

    static void Hold(NamedPipeServerStream pipe)
    {
        var presses = new ConcurrentQueue<uint>();
        using var log = new ButtonLog(presses.Enqueue); // first, or a press would do nothing at all
        Actions.Take();
        var buffer = new byte[16];
        var hearing = pipe.ReadAsync(buffer, 0, buffer.Length);
        Stopwatch looked = Stopwatch.StartNew(), asked = new();
        while (log.IsOpen)
        {
            if (hearing.Wait(100))
            {
                if (hearing.Result == 0) return;
                asked.Reset();
                hearing = pipe.ReadAsync(buffer, 0, buffer.Length);
            }
            if (asked.Elapsed > Answer) return; // it hangs, so the next press is for Windows again
            log.Flush();
            while (presses.TryDequeue(out uint buttons))
                if (Actions.IsOurs(buttons))
                {
                    pipe.WriteByte(Pressed);
                    if (!asked.IsRunning) asked.Start();
                }
            if (looked.Elapsed < Look) continue;
            looked.Restart();
            Actions.Check();
        }
    }

    static string? Load()
    {
        using var key = Registry.LocalMachine.OpenSubKey(Key);
        return key?.GetValue("Taken") as string;
    }

    static void Save(string? taken)
    {
        using var key = Registry.LocalMachine.CreateSubKey(Key);
        if (taken is null) key.DeleteValue("Taken", throwOnMissingValue: false);
        else
        {
            key.SetValue("Taken", taken);
            key.Flush(); // also if the power fails in the next moment
        }
    }
}
