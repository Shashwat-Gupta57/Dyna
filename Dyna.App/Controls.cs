using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using Windows.Devices.Radios;

namespace Dyna.App;

/// <summary>What the control panel shows. Null when this PC doesn't have it. Brightness and volume are from 0 to 1.</summary>
readonly record struct ControlState(bool? Wifi, bool? Bluetooth, bool? Airplane, double? Brightness, double? Volume, string? Mode);

/// <summary>Windows' quick settings. None of it needs an administrator. Call from a background thread.</summary>
static class Controls
{
    public static async Task<ControlState> Read()
    {
        var radios = await Radios();
        bool? IsOn(RadioKind kind) => radios.FirstOrDefault(r => r.Kind == kind) is { } radio ? radio.State == RadioState.On : null;
        return new(IsOn(RadioKind.WiFi), IsOn(RadioKind.Bluetooth), ReadAirplane(), ReadBrightness(), ReadVolume(), ExtensionList.Ask(() => ExtensionList.ModeSource.Modes.Current()));
    }

    static async Task<IReadOnlyList<Radio>> Radios()
    {
        try { return await Radio.GetRadiosAsync(); }
        catch (COMException) { return []; }
    }

    public static async Task SetRadio(RadioKind kind, bool on)
    {
        try
        {
            if (await Radio.RequestAccessAsync() == RadioAccessStatus.Allowed && (await Radios()).FirstOrDefault(r => r.Kind == kind) is { } radio)
                await radio.SetStateAsync(on ? RadioState.On : RadioState.Off);
        }
        catch (COMException) { } // the panel shows how it is a second later
    }

    // Not documented by Microsoft; what Windows' own quick settings use.
    [ComImport, Guid("db3afbfb-08e6-46c6-aa70-bf9a34c30ab7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IRadioManager
    {
        [PreserveSig] int IsRMSupported(out uint state);
        [PreserveSig] int GetUIRadioInstances(out nint instances);
        [PreserveSig] int GetSystemRadioState(out int enabled, out int unknown, out int reason);
        [PreserveSig] int SetSystemRadioState(int enabled);
    }

    static IRadioManager? RadioManager()
    {
        try { return (IRadioManager)Activator.CreateInstance(Type.GetTypeFromCLSID(new("581333f6-28db-41be-bc7a-ff201f12f3f6"))!)!; }
        catch (Exception e) when (e is COMException or InvalidCastException) { return null; }
    }

    static bool? ReadAirplane() => RadioManager()?.GetSystemRadioState(out int enabled, out _, out _) == 0 ? enabled == 0 : null;

    public static void SetAirplane(bool on) => RadioManager()?.SetSystemRadioState(on ? 0 : 1);

    /// <summary>Only for the built-in screen.</summary>
    static double? ReadBrightness()
    {
        var level = new byte[3]; // which of the two counts, then on mains and on battery
        return Lcd(0x230498 /* query */, null, level) ? level[level[0] == 1 ? 1 : 2] / 100.0 : null;
    }

    public static void SetBrightness(double value)
    {
        byte level = (byte)Math.Round(Math.Clamp(value, 0, 1) * 100);
        Lcd(0x23049C /* set */, [3 /* both */, level, level], null);
    }

    static bool Lcd(uint code, byte[]? send, byte[]? receive)
    {
        nint lcd = CreateFileW(@"\\.\LCD", 0xC0000000 /* read and write */, 3 /* shared */, 0, 3 /* existing */, 0, 0);
        if (lcd == -1) return false;
        bool done = DeviceIoControl(lcd, code, send, send?.Length ?? 0, receive, receive?.Length ?? 0, out _, 0);
        CloseHandle(lcd);
        return done;
    }

    static double? ReadVolume()
    {
        double? volume = null;
        WithSpeaker(s => volume = s.Mute ? 0 : s.MasterVolumeLevelScalar);
        return volume;
    }

    public static void SetVolume(double value) => WithSpeaker(s =>
    {
        s.MasterVolumeLevelScalar = (float)Math.Clamp(value, 0, 1);
        s.Mute = value <= 0;
    });

    static void WithSpeaker(Action<AudioEndpointVolume> use)
    {
        try
        {
            using var devices = new MMDeviceEnumerator();
            if (!devices.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var device)) return;
            using (device) use(device.AudioEndpointVolume);
        }
        catch (COMException) { } // just disconnected
    }

    public static void Sleep()
    {
        // PCs with modern standby have none of the old ways to sleep. Asked for one, Windows hibernates instead (seen on 2026-12-20). They sleep when the screen turns off.
        if (!HasOldSleep || !SetSuspendState(false, false, false)) PostMessageW(0xFFFF /* everyone */, 0x0112 /* WM_SYSCOMMAND */, 0xF170 /* monitor power */, 2 /* off */);
    }

    /// <summary>The PC can do it, and it is switched on in Windows.</summary>
    public static bool CanHibernate { get; } = ReadCanHibernate();

    /// <summary>S1, S2 or S3.</summary>
    internal static bool HasOldSleep
    {
        get
        {
            var can = new byte[256];
            return GetPwrCapabilities(can) != 0 && can[3..6].Any(state => state != 0);
        }
    }

    static bool ReadCanHibernate()
    {
        var can = new byte[256]; // SYSTEM_POWER_CAPABILITIES is shorter
        return GetPwrCapabilities(can) != 0 && can[6] != 0 /* S4 */ && can[8] != 0 /* its file is there */;
    }

    /// <summary>As Windows' own Shut down: with fast startup when that is switched on, and installing waiting updates when asked to.</summary>
    public static void ShutDown(bool updates)
    {
        bool fast = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0) is 1;
        Allow("SeShutdownPrivilege");
        uint how = 0x8 /* power off */ | (updates ? 0x40u /* install updates */ : fast ? 0x200u /* hybrid, for fast startup */ : 0);
        uint told = InitiateShutdownW(null, null, 0, how, 0x80000000 /* planned */);
        Lid.Note($"shut down, Windows says {told}");
        if (told == 0) return;
        // Windows' own command, should it be refused.
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/s /t 0") { CreateNoWindow = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { }
    }

    /// <summary>Every user may shut down, but a program has to switch that right on for itself first.</summary>
    static void Allow(string privilege)
    {
        if (!OpenProcessToken(System.Diagnostics.Process.GetCurrentProcess().Handle, 0x20 /* adjust */ | 0x8 /* query */, out nint token)) return;
        try
        {
            if (!LookupPrivilegeValueW(null, privilege, out long id)) return;
            var wanted = new TOKEN_PRIVILEGES { Count = 1, Id = id, Attributes = 2 /* enabled */ };
            AdjustTokenPrivileges(token, false, ref wanted, 0, 0, 0);
        }
        finally { CloseHandle(token); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct TOKEN_PRIVILEGES { public int Count; public long Id; public int Attributes; }
    [DllImport("advapi32", SetLastError = true)] static extern bool OpenProcessToken(nint process, int access, out nint token);
    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool LookupPrivilegeValueW(string? system, string name, out long id);
    [DllImport("advapi32", SetLastError = true)] static extern bool AdjustTokenPrivileges(nint token, bool none, ref TOKEN_PRIVILEGES wanted, int size, nint before, nint length);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern uint InitiateShutdownW(string? machine, string? message, uint wait, uint how, uint reason);
    [DllImport("kernel32")] static extern bool CloseHandle(nint handle);

    /// <summary>Everything that is open is saved to the disk, and the PC goes off.</summary>
    public static void Hibernate()
    {
        Lid.Note("hibernate");
        if (SetSuspendState(true, false, false)) return;
        Lid.Note($"hibernating was refused: {Marshal.GetLastPInvokeError()}");
        // Windows' own command, should it be refused.
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/h") { CreateNoWindow = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { }
    }

    [DllImport("powrprof")] static extern byte GetPwrCapabilities(byte[] capabilities);
    [DllImport("powrprof", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] static extern bool SetSuspendState([MarshalAs(UnmanagedType.U1)] bool hibernate, [MarshalAs(UnmanagedType.U1)] bool force, [MarshalAs(UnmanagedType.U1)] bool noWake);
    [DllImport("user32")] static extern bool PostMessageW(nint window, int message, nint w, nint l);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern nint CreateFileW(string name, uint access, uint share, nint security, uint how, uint flags, nint template);
    [DllImport("kernel32")] static extern bool DeviceIoControl(nint device, uint code, byte[]? send, int sendLength, byte[]? receive, int receiveLength, out int received, nint overlapped);
}
