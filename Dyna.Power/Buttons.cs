using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Dyna.Power;

/// <summary>What Windows does when a button is pressed. Another one in tests.</summary>
interface IButtonPlan
{
    Guid Active { get; }
    bool PluggedIn { get; }
    /// <summary>Null when this plan doesn't say.</summary>
    uint? Read(Guid plan, bool sleepButton, bool pluggedIn);
    void Write(Guid plan, bool sleepButton, bool pluggedIn, uint action);
    /// <summary>What was written counts from now on.</summary>
    void Apply();
}

/// <summary>
/// Takes the power button and the sleep button from Windows, where they mean sleep, and gives them back. What was taken is written down
/// before, so that it can also be given back after a power failure. Other choices, such as shutting down, are left alone.
/// </summary>
sealed class ButtonActions(IButtonPlan plan, Func<string?> load, Action<string?> save)
{
    public const uint Power = 1, Sleep = 2; // as Windows counts the buttons
    const uint Nothing = 0, ToSleep = 1;
    readonly object gate = new();
    Guid from;
    int taken; // one bit for each button, plugged in or not

    public void Take()
    {
        lock (gate)
        {
            GiveBack();
            from = plan.Active;
            int wanted = 0;
            for (int i = 0; i < 4; i++)
                if (plan.Read(from, i >= 2, i % 2 == 0) == ToSleep) wanted |= 1 << i;
            if (wanted == 0) return;
            save($"{from} {wanted}");
            for (int i = 0; i < 4; i++)
                if ((wanted & 1 << i) != 0) plan.Write(from, i >= 2, i % 2 == 0, Nothing);
            plan.Apply();
            taken = wanted;
        }
    }

    public void GiveBack()
    {
        lock (gate)
        {
            taken = 0;
            if (load()?.Split(' ') is not { Length: 2 } saved || !Guid.TryParse(saved[0], out var was) || !int.TryParse(saved[1], out int which)) return;
            for (int i = 0; i < 4; i++)
                if ((which & 1 << i) != 0 && plan.Read(was, i >= 2, i % 2 == 0) == Nothing) plan.Write(was, i >= 2, i % 2 == 0, ToSleep); // unless somebody has chosen something else since
            plan.Apply();
            save(null);
        }
    }

    /// <summary>Another power plan has buttons of its own. Some laptops change it with their modes.</summary>
    public void Check()
    {
        lock (gate)
            if (plan.Active != from) Take();
    }

    /// <summary>Whether Windows leaves this press to Dyna.</summary>
    public bool IsOurs(uint buttons)
    {
        lock (gate)
        {
            int at = plan.PluggedIn ? 1 : 2;
            return (buttons & Power) != 0 && (taken & at) != 0 || (buttons & Sleep) != 0 && (taken & at << 2) != 0;
        }
    }
}

/// <summary>The real ones.</summary>
sealed class WindowsButtons : IButtonPlan
{
    static readonly Guid group = new("4f971e89-eebd-4455-a8de-9e59040e7347"), power = new("7648efa3-dd9c-4e3e-b566-50f929386280"), sleep = new("96996bc0-ad50-47ec-923b-6f41874dd9eb");

    public Guid Active
    {
        get
        {
            if (PowerGetActiveScheme(IntPtr.Zero, out var at) != 0) return Guid.Empty;
            var plan = Marshal.PtrToStructure<Guid>(at);
            LocalFree(at);
            return plan;
        }
    }

    public bool PluggedIn => !GetSystemPowerStatus(out var status) || status.PluggedIn != 0;

    public uint? Read(Guid plan, bool sleepButton, bool pluggedIn)
    {
        var button = sleepButton ? sleep : power;
        var group = WindowsButtons.group;
        return (pluggedIn ? PowerReadACValueIndex(IntPtr.Zero, ref plan, ref group, ref button, out uint action) : PowerReadDCValueIndex(IntPtr.Zero, ref plan, ref group, ref button, out action)) == 0 ? action : null;
    }

    public void Write(Guid plan, bool sleepButton, bool pluggedIn, uint action)
    {
        var button = sleepButton ? sleep : power;
        var group = WindowsButtons.group;
        if (pluggedIn) PowerWriteACValueIndex(IntPtr.Zero, ref plan, ref group, ref button, action);
        else PowerWriteDCValueIndex(IntPtr.Zero, ref plan, ref group, ref button, action);
    }

    public void Apply()
    {
        var plan = Active;
        if (plan != Guid.Empty) PowerSetActiveScheme(IntPtr.Zero, ref plan);
    }

    [StructLayout(LayoutKind.Sequential)] struct Status { public byte PluggedIn, Flags, Percent, Saver; public int Left, Full; }
    [DllImport("kernel32")] static extern bool GetSystemPowerStatus(out Status status);
    [DllImport("kernel32")] static extern IntPtr LocalFree(IntPtr memory);
    [DllImport("powrprof")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr plan);
    [DllImport("powrprof")] static extern uint PowerSetActiveScheme(IntPtr root, ref Guid plan);
    [DllImport("powrprof")] static extern uint PowerReadACValueIndex(IntPtr root, ref Guid plan, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof")] static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid plan, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof")] static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid plan, ref Guid group, ref Guid setting, uint value);
    [DllImport("powrprof")] static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid plan, ref Guid group, ref Guid setting, uint value);
}

/// <summary>
/// Windows tells no program that a button was pressed when it does nothing itself. But its ACPI driver notes every press for diagnosis
/// (Microsoft-Windows-Kernel-Acpi, event 24), which administrators may follow. Only that driver is followed here, and only this event read.
/// </summary>
sealed class ButtonLog : IDisposable
{
    const string Session = "DynaButton";
    const int PropertiesLength = 120, LogfileLength = 448, Pressed = 24;
    const ulong Diagnostic = 1;
    static readonly Guid acpi = new("c514638f-7723-485b-bcfc-96565d735d4a");

    public delegate void Told(IntPtr record);

    readonly ulong session, reading;
    readonly Told told; // Windows calls it, so it must not be cleaned up
    readonly Thread reader;

    /// <summary>It can be followed, and still is.</summary>
    public bool IsOpen => reader.IsAlive;

    /// <param name="pressed">Which buttons. Called on a thread of its own.</param>
    public ButtonLog(Action<uint> pressed)
    {
        told = record => { if (ButtonsIn(record) is { } buttons) pressed(buttons); };
        Control(0, 1 /* stop */); // left behind by one that was killed
        var properties = Properties();
        try
        {
            uint error = StartTraceW(out session, Session, properties);
            if (error != 0) throw new InvalidOperationException($"Windows' log can't be followed ({error}).");
            var provider = acpi;
            error = EnableTraceEx2(session, ref provider, 1 /* on */, 4 /* information */, Diagnostic, 0, 0, IntPtr.Zero);
            reading = error == 0 ? Open(Session, isFile: false, told) : ulong.MaxValue;
            if (reading == ulong.MaxValue)
            {
                Control(session, 1);
                throw new InvalidOperationException($"Windows' log can't be read ({error}).");
            }
        }
        finally { Marshal.FreeHGlobal(properties); }
        reader = new Thread(() => Process(reading)) { IsBackground = true, Name = "Buttons" };
        reader.Start();
    }

    /// <summary>Windows would keep a press back for a second.</summary>
    public void Flush() => Control(session, 3);

    public void Dispose()
    {
        Control(session, 1);
        CloseTrace(reading);
        reader.Join(2000);
        GC.KeepAlive(told);
    }

    /// <summary>Which buttons were pressed, if that is what the record tells.</summary>
    internal static uint? ButtonsIn(IntPtr record)
    {
        // EVENT_RECORD: the provider at 24, the number of the event at 40, the length of its data at 86, the data at 96.
        if (Marshal.ReadInt16(record, 40) != Pressed || Marshal.PtrToStructure<Guid>(record + 24) != acpi) return null;
        int length = (ushort)Marshal.ReadInt16(record, 86);
        return length < 10 ? null : (uint)Marshal.ReadInt32(Marshal.ReadIntPtr(record, 96), length - 4); // the name of the button, what it can, and which it was
    }

    /// <summary>Returns ulong.MaxValue when it doesn't work.</summary>
    internal static ulong Open(string name, bool isFile, Told told)
    {
        IntPtr logfile = Empty(LogfileLength), text = Marshal.StringToHGlobalUni(name);
        try
        {
            // EVENT_TRACE_LOGFILEW
            Marshal.WriteIntPtr(logfile, isFile ? 0 : 8, text);
            Marshal.WriteInt32(logfile, 28, 0x10000000 /* records */ | (isFile ? 0 : 0x100 /* at once */));
            Marshal.WriteIntPtr(logfile, 424, Marshal.GetFunctionPointerForDelegate(told));
            return OpenTraceW(logfile);
        }
        finally
        {
            Marshal.FreeHGlobal(logfile);
            Marshal.FreeHGlobal(text);
        }
    }

    internal static uint Process(ulong open) => ProcessTrace(ref open, 1, IntPtr.Zero, IntPtr.Zero);

    static void Control(ulong session, uint what)
    {
        var properties = Properties();
        ControlTraceW(session, session == 0 ? Session : null, properties, what);
        Marshal.FreeHGlobal(properties);
    }

    /// <summary>EVENT_TRACE_PROPERTIES, with room for the name behind it.</summary>
    static IntPtr Properties()
    {
        int length = PropertiesLength + 2 * 64;
        var at = Empty(length);
        Marshal.WriteInt32(at, 0, length);
        Marshal.WriteInt32(at, 40, 1 /* exact time */);
        Marshal.WriteInt32(at, 44, 0x00020000 /* a session */);
        Marshal.WriteInt32(at, 48, 8 /* KB */);
        Marshal.WriteInt32(at, 64, 0x100 /* at once, no file */);
        Marshal.WriteInt32(at, 68, 1 /* second */);
        Marshal.WriteInt32(at, 116, PropertiesLength);
        return at;
    }

    static IntPtr Empty(int length)
    {
        var at = Marshal.AllocHGlobal(length);
        Marshal.Copy(new byte[length], 0, at, length);
        return at;
    }

    [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern uint StartTraceW(out ulong session, string name, IntPtr properties);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern uint ControlTraceW(ulong session, string? name, IntPtr properties, uint what);
    [DllImport("advapi32")] static extern uint EnableTraceEx2(ulong session, ref Guid provider, uint what, byte level, ulong any, ulong all, uint wait, IntPtr more);
    [DllImport("advapi32")] static extern ulong OpenTraceW(IntPtr logfile);
    [DllImport("advapi32")] static extern uint ProcessTrace(ref ulong open, uint count, IntPtr from, IntPtr to);
    [DllImport("advapi32")] static extern uint CloseTrace(ulong open);
}
