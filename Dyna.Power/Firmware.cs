using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Dyna.Power;

/// <summary>The modes of one firmware. The names are those Dyna sends; everything else is refused.</summary>
abstract class Firmware
{
    /// <summary>From quiet to strong.</summary>
    public IReadOnlyList<(string Name, int Value)> Modes { get; protected set; } = [];
    public abstract string? Current();
    protected abstract void Write(int value);

    public bool Set(string name)
    {
        var mode = Modes.FirstOrDefault(m => m.Name == name);
        if (mode.Name is null) return false;
        Write(mode.Value);
        return true;
    }

    protected string? NameOf(int? value) => Modes.FirstOrDefault(m => m.Value == value).Name;
}

/// <summary>
/// Lenovo Legion, LOQ and IdeaPad Gaming: the WMI class LENOVO_GAMEZONE_DATA. The numbers and the detour are those of Legion Toolkit.
/// </summary>
/// <param name="call">A method of the class and its "Data", returning the "Data" that comes back.</param>
sealed class LenovoGaming : Firmware
{
    readonly Func<string, int?, int?> call;

    public LenovoGaming(Func<string, int?, int?> call)
    {
        this.call = call;
        if (call("IsSupportSmartFan", null) > 0) Modes = [("quiet", 1), ("balanced", 2), ("performance", 3)];
    }

    /// <summary>Null also for the custom mode, which only Lenovo's own app can set up.</summary>
    public override string? Current() => NameOf(call("GetSmartFanMode", null));

    protected override void Write(int value)
    {
        if (value == 3 && call("GetSmartFanMode", null) == 1)
        {
            // Some firmware gets stuck between these two.
            call("SetSmartFanMode", 2);
            Thread.Sleep(500);
        }
        call("SetSmartFanMode", value);
    }
}

/// <summary>
/// HP. Gaming laptops take command 0x1A, with values that differ between mainboards; others take 0x4C, which can be read back.
/// The boards and values are those of the Linux driver hp-wmi. A gaming laptop that isn't listed there is left alone: nothing is guessed.
/// </summary>
sealed class Hp : Firmware
{
    /// <summary>Command, type, data, and the size of the answer (0, 4 or 128). Returns HP's result code, 0 for success, and the answer.</summary>
    public delegate (int Code, byte[] Answer) Bios(uint command, uint type, byte[] data, int size);

    const uint Gaming = 0x20008, Read = 1, Change = 2, SetMode = 0x1A, DesignData = 0x28, Profile = 0x4C;

    static readonly HashSet<string> omen = new(("84DA 84DB 84DC 8572 8573 8574 8575 8600 8601 8602 8603 8604 8605 8606 8607 860A 8746 8747 8748 8749 874A 8786 8787 8788 878A " +
        "878B 878C 87B5 886B 886C 88C8 88CB 88D1 88D2 88F4 88F5 88F6 88F7 88FD 88FE 88FF 8900 8901 8902 8912 8917 8918 8949 894A 89EB 8A18 8A43 8C58").Split(' '));
    static readonly HashSet<string> omenOld = new("8607 8746 8747 8748 8749 874A".Split(' '));
    static readonly HashSet<string> omenNew = new(("8A44 8A4D 8BAA 8BA9 8BAB 8BB3 8BC2 8BCA 8BCD 8C76 8C77 8C78 8D26 8D3F 8D40 8D41 8D42 8D87 8D88 8DD0 8DD6 8E35 8E41 8F1C").Split(' '));
    static readonly HashSet<string> victus = new("88EE 88F8 8A25 8A26".Split(' '));
    static readonly HashSet<string> victusS = new("8A3D 8B2F 8BBE 8BD4 8BD5 8C99 8C9C 8DE1".Split(' '));
    // 8A15, 8A17, 8A42 and 8BAD go back to balanced by a timer in the embedded controller, which can't be reached from here.

    readonly Bios bios;
    readonly bool gaming;
    readonly Func<string?> remembered;
    readonly Action<string> remember;

    /// <param name="remembered">What was set last since the PC was started: the gaming command can't be read back.</param>
    public Hp(string board, string model, Bios bios, Func<string?> remembered, Action<string> remember)
    {
        (this.bios, this.remembered, this.remember) = (bios, remembered, remember);
        gaming = true;
        if (omen.Contains(board))
        {
            if (omenOld.Contains(board)) Modes = [("cool", 2), ("balanced", 0), ("performance", 1)];
            else
            {
                var (code, data) = bios(Gaming, DesignData, new byte[4], 128);
                // Some answer with nothing but zeros, which must not be taken for version 0.
                if (code == 0 && data.Length > 3 && data.Any(b => b != 0))
                    Modes = data[3] == 0 ? [("cool", 2), ("balanced", 0), ("performance", 1)] : data[3] == 1 ? [("cool", 0x50), ("balanced", 0x30), ("performance", 0x31)] : [];
            }
        }
        else if (omenNew.Contains(board)) Modes = [("balanced", 0x30), ("performance", 0x31)];
        else if (victus.Contains(board)) Modes = [("quiet", 3), ("balanced", 0), ("performance", 1)];
        else if (victusS.Contains(board)) Modes = [("balanced", 0), ("performance", 1)];
        else if (model.IndexOf("OMEN", StringComparison.OrdinalIgnoreCase) < 0 && model.IndexOf("Victus", StringComparison.OrdinalIgnoreCase) < 0)
        {
            gaming = false;
            if (ReadProfile() is >= 0 and <= 3) Modes = [("quiet", 3), ("cool", 2), ("balanced", 1), ("performance", 0)];
        }
    }

    int? ReadProfile()
    {
        var (code, data) = bios(Read, Profile, new byte[4], 4);
        return code == 0 && data.Length >= 4 ? BitConverter.ToInt32(data, 0) : null;
    }

    public override string? Current() => gaming ? remembered() : NameOf(ReadProfile());

    protected override void Write(int value)
    {
        var (code, _) = gaming ? bios(Gaming, SetMode, [0xFF, (byte)value, 0, 0], 0) : bios(Change, Profile, BitConverter.GetBytes(value), 0);
        if (code == 0 && gaming) remember(NameOf(value)!);
    }
}
