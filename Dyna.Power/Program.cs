using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Management;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Dyna.Power;

/// <summary>
/// Switches the system mode on laptops that let only administrators do that. Installed once, with Windows' question.
/// Programs of the user who is at the PC may ask for the current mode and for one of the known modes, and for nothing else.
/// </summary>
sealed class Program : ServiceBase
{
    const string Name = "DynaPower", Pipe = "Dyna.Power", Key = @"SOFTWARE\Dyna\Power";
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Dyna");
    static readonly string Exe = Path.Combine(Folder, Name + ".exe");
    static readonly TimeSpan Idle = TimeSpan.FromMinutes(2);

    /// <summary>Exit codes of /install: 0 done, 3 another brand, 4 this firmware offers no modes, 1 anything else.</summary>
    static int Main(string[] args)
    {
        try
        {
            switch (args.FirstOrDefault())
            {
                case "/install": return Install();
                case "/uninstall": return Uninstall();
                default:
                    Run(new Program { ServiceName = Name });
                    return 0;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ManagementException or InvalidOperationException) { return 1; }
    }

    protected override void OnStart(string[] args) => Task.Run(Serve);

    // ---- Service

    void Serve()
    {
        var firmware = Find();
        // Whoever is at the PC, but nobody over the network, and nobody may put up a pipe of the same name next to it.
        var rights = new PipeSecurity();
        rights.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        rights.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        rights.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        try
        {
            while (true)
            {
                using var pipe = new NamedPipeServerStream(Pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 256, 256, rights);
                var waiting = pipe.BeginWaitForConnection(null, null);
                if (!waiting.AsyncWaitHandle.WaitOne(Idle)) break;
                try
                {
                    pipe.EndWaitForConnection(waiting);
                    Answer(pipe, firmware);
                }
                catch (Exception e) when (e is IOException or ManagementException or System.TimeoutException or AggregateException) { } // the other side has gone, or the firmware refused
            }
        }
        finally { Stop(); } // Windows starts it again when it is asked
    }

    static void Answer(NamedPipeServerStream pipe, Firmware? firmware)
    {
        var buffer = new byte[64];
        int length = 0;
        while (length < buffer.Length && Array.IndexOf(buffer, (byte)'\n', 0, length) < 0)
        {
            var reading = pipe.ReadAsync(buffer, length, buffer.Length - length);
            if (!reading.Wait(2000)) throw new System.TimeoutException();
            if (reading.Result == 0) return;
            length += reading.Result;
        }
        var question = Encoding.ASCII.GetString(buffer, 0, length).Split('\n')[0];
        var answer = question == "current" ? firmware?.Current() ?? ""
            : question.StartsWith("set ") && firmware?.Set(question.Substring(4)) == true ? "ok" : "no";
        var bytes = Encoding.ASCII.GetBytes(answer + "\n");
        pipe.Write(bytes, 0, bytes.Length);
        pipe.WaitForPipeDrain();
    }

    // ---- Firmware

    static Firmware? Find()
    {
        using var bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        string Read(string name) => (bios?.GetValue(name) as string ?? "").Trim();
        var maker = Read("SystemManufacturer");
        Firmware? found = maker.Equals("LENOVO", StringComparison.OrdinalIgnoreCase) ? new LenovoGaming(CallLenovo)
            : maker.Equals("HP", StringComparison.OrdinalIgnoreCase) || maker.StartsWith("Hewlett", StringComparison.OrdinalIgnoreCase)
                ? new Hp(Read("BaseBoardProduct").ToUpperInvariant(), $"{Read("SystemFamily")} {Read("SystemProductName")}", CallHp, () => ReadLast(), WriteLast)
            : null;
        return found;
    }

    static int? CallLenovo(string method, int? data)
    {
        try
        {
            using var search = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM LENOVO_GAMEZONE_DATA");
            foreach (ManagementObject one in search.Get())
                using (one)
                {
                    using var input = data is null ? null : one.GetMethodParameters(method);
                    if (input is not null) input["Data"] = data;
                    using var output = one.InvokeMethod(method, input, null);
                    return output?.Properties.Cast<PropertyData>().FirstOrDefault(p => p.Name == "Data")?.Value is { } value ? Convert.ToInt32(value) : null;
                }
        }
        catch (ManagementException) { } // not on this model
        return null;
    }

    static (int, byte[]) CallHp(uint command, uint type, byte[] data, int size)
    {
        try
        {
            using var methods = new ManagementClass(@"root\wmi", "hpqBIntM", null);
            using var dataClass = new ManagementClass(@"root\wmi", "hpqBDataIn", null);
            foreach (ManagementObject one in methods.GetInstances())
                using (one)
                {
                    using var question = dataClass.CreateInstance();
                    question["Sign"] = Encoding.ASCII.GetBytes("SECU");
                    question["Command"] = command;
                    question["CommandType"] = type;
                    question["Size"] = (uint)data.Length;
                    question["hpqBData"] = data;
                    var method = "hpqBIOSInt" + size;
                    using var input = one.GetMethodParameters(method);
                    input["InData"] = question;
                    using var output = one.InvokeMethod(method, input, null);
                    var answer = (ManagementBaseObject)output["OutData"];
                    return (Convert.ToInt32(answer["rwReturnCode"]), size == 0 ? [] : answer["Data"] as byte[] ?? []);
                }
        }
        catch (ManagementException) { } // not on this model
        return (-1, []);
    }

    static string? ReadLast()
    {
        using var key = Registry.LocalMachine.OpenSubKey(Key + @"\Last");
        return key?.GetValue("Mode") as string;
    }

    /// <summary>Gone after a restart, like the mode itself.</summary>
    static void WriteLast(string mode)
    {
        using var key = Registry.LocalMachine.CreateSubKey(Key + @"\Last", RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile);
        key.SetValue("Mode", mode);
    }

    // ---- Installing, as administrator

    static int Install()
    {
        var firmware = Find();
        if (firmware is null) return 3;
        if (firmware.Modes.Count == 0) return 4;
        if (Sc($"query {Name}") == 0) Remove();

        // Only administrators can write there, so nobody else can put another program in its place.
        Directory.CreateDirectory(Folder);
        File.Copy(Process.GetCurrentProcess().MainModule!.FileName, Exe, overwrite: true);
        if (Sc($"create {Name} binPath= \"\\\"{Exe}\\\"\" start= demand DisplayName= \"Dyna system modes\"") != 0) return 1;
        Sc($"description {Name} \"Switches the system mode for Dyna. Runs only while it is needed.\"");
        // As Windows sets it, except that the user at the PC may also start it (RP).
        if (Sc($"sdset {Name} D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWRPLOCRRC;;;IU)") != 0) return 1;
        using var key = Registry.LocalMachine.CreateSubKey(Key);
        key.SetValue("Modes", string.Join(",", firmware.Modes.Select(m => m.Name)));
        return 0;
    }

    static void Remove()
    {
        Sc($"stop {Name}");
        using (var service = new ServiceController(Name))
            try { service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15)); }
            catch (System.ServiceProcess.TimeoutException) { }
        Sc($"delete {Name}");
    }

    static int Uninstall()
    {
        if (Sc($"query {Name}") == 0) Remove();
        Registry.LocalMachine.DeleteSubKeyTree(@"SOFTWARE\Dyna", throwOnMissingSubKey: false);
        // It can't delete itself while it runs. Relative names, so nothing in the path can end up in the command.
        Process.Start(new ProcessStartInfo(InSystem("cmd.exe"), $"/c ping -n 3 127.0.0.1 >nul & del /f /q Dyna\\{Name}.exe & rd Dyna")
        {
            WorkingDirectory = Path.GetDirectoryName(Folder)!, CreateNoWindow = true, UseShellExecute = false,
        })?.Dispose();
        return 0;
    }

    static string InSystem(string program) => Path.Combine(Environment.SystemDirectory, program);

    static int Sc(string arguments)
    {
        using var sc = Process.Start(new ProcessStartInfo(InSystem("sc.exe"), arguments) { CreateNoWindow = true, UseShellExecute = false })!;
        sc.WaitForExit();
        return sc.ExitCode;
    }
}
