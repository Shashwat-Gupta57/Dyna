using Microsoft.Win32;

namespace Dyna.Extensions;

/// <summary>What the firmware says about this PC. Readable without administrator rights.</summary>
public static class Pc
{
    public static string Maker { get; } = Read("SystemManufacturer");
    /// <summary>Everything that may name the series, for example "Legion 5 16IRX9".</summary>
    public static string Model { get; } = $"{Read("SystemFamily")} {Read("SystemVersion")} {Read("SystemProductName")}";

    static string Read(string name)
    {
        using var bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        return bios?.GetValue(name) as string ?? "";
    }
}

/// <summary>Answers of <see cref="IExtension.WhyNot"/> that Dyna knows.</summary>
public static class Reason
{
    /// <summary>It isn't listed then.</summary>
    public const string OtherBrand = "Made for another brand";
    /// <summary>It works once the user has let Dyna install its helper, which runs as administrator.</summary>
    public const string NotAllowed = "It needs your permission once";
}
