using System.Diagnostics;
using System.Runtime.InteropServices;
using Dyna.Extensions;
using Microsoft.Win32;

namespace Dyna.Asus;

/// <summary>
/// The modes of Armoury Crate on ASUS laptops. It does the switching itself, with its power plans and fan curves:
/// this only sends the signal of the Fn+F5 key, which goes to the next mode, until the wanted one is reached.
/// </summary>
public sealed class AsusExtension : IExtension, ISystemModes, IHeat
{
    const string Key = @"SOFTWARE\ASUS\Armoury Crate Service\ThrottlePlugin\External";

    // The numbers are those of Armoury Crate.
    static readonly (int Number, SystemMode Mode)[] Known =
    [
        (2, new("silent", "Silent", ModeLook.Calm)),
        (4, new("performance", "Performance", ModeLook.Steady)),
        (8, new("turbo", "Turbo", ModeLook.Power)),
        (16, new("manual", "Manual", ModeLook.Tuned)),
    ];

    public string Name => "ASUS Armoury Crate";

    public string? WhyNot() => !Pc.Maker.StartsWith("ASUS", StringComparison.OrdinalIgnoreCase) ? Reason.OtherBrand : Read("SelectedMode") is null ? "Armoury Crate was not found" : OpenDriver() is var driver && driver == -1 ? "The ASUS driver was not found" : Close(driver);

    public ISystemModes Modes => this;

    public IReadOnlyList<SystemMode> All => [.. Known.Where(k => (Read("EnabledModes") & k.Number) != 0).Select(k => k.Mode)];

    public string? Current() => Known.FirstOrDefault(k => k.Number == Read("SelectedMode")).Mode?.Id;

    static int? Read(string value)
    {
        using var key = Registry.LocalMachine.OpenSubKey(Key);
        return key?.GetValue(value) as int?;
    }

    /// <summary>Takes about 35 ms for each mode on the way.</summary>
    public void Set(string id)
    {
        int wanted = Known.First(k => k.Mode.Id == id).Number;
        var start = Read("SelectedMode");
        for (var mode = start; mode != wanted && mode is not null;)
        {
            if (!PressModeKey()) return;
            var waiting = Stopwatch.StartNew();
            int? next;
            while ((next = Read("SelectedMode")) == mode)
            {
                if (waiting.ElapsedMilliseconds > 2000) return; // locked, or Armoury Crate isn't running
                Thread.Sleep(10);
            }
            mode = next;
            if (mode == start) return; // all the way round: not available now, for example on battery
        }
    }

    // The numbers are those of ASUS' driver, as in G-Helper. It counts the turns of fans in hundreds.
    public int? CpuDegrees() => Sense(0x00120094) is > 0 and <= 120 and var degrees ? degrees : null;

    public IReadOnlyList<int> FanSpeeds() => [.. new uint[] { 0x00110013 /* processor */, 0x00110014 /* graphics */, 0x00110031 /* middle */ }.Select(Sense).OfType<int>().Where(s => s <= 120).Select(s => s * 100)];

    /// <summary>Only reads. Null for what this laptop doesn't have.</summary>
    static int? Sense(uint what)
    {
        nint driver = OpenDriver();
        if (driver == -1) return null;
        uint[] call = [0x53545344 /* "DSTS", get */, 8 /* bytes follow */, what, 0];
        var answer = new uint[4];
        bool sent = DeviceIoControl(driver, 0x0022240C, call, 16, answer, 16, out _, 0);
        CloseHandle(driver);
        return sent && (answer[0] & 0xFFFF0000) == 0x10000 /* it is there */ ? (int)(answer[0] & 0xFFFF) : null;
    }

    static nint OpenDriver() => CreateFileW(@"\\.\ATKACPI", 0xC0000000 /* read and write */, 3 /* shared */, 0, 3 /* existing */, 0, 0);

    static string? Close(nint driver)
    {
        CloseHandle(driver);
        return null;
    }

    static bool PressModeKey()
    {
        nint driver = OpenDriver();
        if (driver == -1) return false;
        uint[] call = [0x53564544 /* "DEVS", set */, 8 /* bytes follow */, 0x00100021 /* hotkeys */, 0xAE /* Fn+F5 */];
        var answer = new uint[4];
        bool sent = DeviceIoControl(driver, 0x0022240C, call, 16, answer, 16, out _, 0);
        CloseHandle(driver);
        return sent;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern nint CreateFileW(string name, uint access, uint share, nint security, uint how, uint flags, nint template);
    [DllImport("kernel32")] static extern bool DeviceIoControl(nint device, uint code, uint[] send, int sendLength, uint[] receive, int receiveLength, out int received, nint overlapped);
    [DllImport("kernel32")] static extern bool CloseHandle(nint handle);
}
