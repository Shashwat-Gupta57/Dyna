using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.Media.Control;
using Windows.UI.Notifications.Management;

namespace Dyna.App;

/// <param name="Problem">Why it doesn't work on this PC, or null when it does.</param>
sealed record Feature(string Name, string? Problem);

/// <summary>Tells before installing what Dyna can do on this PC.</summary>
static class PcCheck
{
    /// <summary>For example "ASUS TUF Gaming F16 FX608JMR". Nothing that identifies the owner, such as a serial number.</summary>
    public static string Model { get; } = ReadModel();

    static string ReadModel()
    {
        using var bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        return Describe(bios?.GetValue("SystemManufacturer") as string, bios?.GetValue("SystemProductName") as string);
    }

    /// <summary>Product names often repeat the maker or end with the same model number twice.</summary>
    internal static string Describe(string? maker, string? product)
    {
        maker = (maker ?? "").Replace("ASUSTeK COMPUTER INC.", "ASUS").Trim();
        product = (product ?? "").Split('_')[0].Trim();
        return product.StartsWith(maker, StringComparison.OrdinalIgnoreCase) ? product.Length > 0 ? product : "This PC" : $"{maker} {product}".Trim();
    }

    /// <summary>Call from the interface thread: Windows may have to ask about notifications.</summary>
    public static async Task<List<Feature>> Run()
    {
        var notifications = await ReadNotifications();
        var music = await ReadMusic();
        var s = await Task.Run(Controls.Read);
        var status = await Task.Run(Status.Read);
        bool brand = ExtensionList.All.Any(e => e.WhyNot is null || PowerSetup.IsWanted(e));
        return
        [
            new("Notifications", notifications),
            new("Music", music),
            new("Battery", status.Battery is null ? "This PC has no battery." : null),
            new("Wi-Fi", s.Wifi is null ? "No Wi-Fi was found." : null),
            new("Bluetooth", s.Bluetooth is null ? "No Bluetooth was found." : null),
            new("Airplane mode", s.Airplane is null ? "Windows doesn't offer it here." : null),
            new("Brightness", s.Brightness is null ? "Only a built-in screen can be changed." : null),
            new("Volume", s.Volume is null ? "No speaker or headphones were found." : null),
            new("System modes", brand ? null : "There is no extension for this brand yet, so you get the power modes of Windows."),
        ];
    }

    static async Task<string?> ReadNotifications()
    {
        try
        {
            return await UserNotificationListener.Current.RequestAccessAsync() == UserNotificationListenerAccessStatus.Allowed
                ? null : "Windows doesn't let apps read them. Allow it in Windows settings, Privacy & security, Notifications.";
        }
        catch (COMException) { return "Windows doesn't offer them to other apps here."; }
    }

    static async Task<string?> ReadMusic()
    {
        try
        {
            await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            return null;
        }
        catch (COMException) { return "Windows doesn't say here what is playing. VLC still works."; }
    }

    /// <summary>What to send the developer. The user sees it before sending.</summary>
    public static string Request(IEnumerable<Feature> features) => $"""
        Please add support for my PC.

        PC: {Model}
        Windows: {Environment.OSVersion.Version}
        Dyna: {Installer.Current}

        Not available:
        {string.Join("\n", features.Where(f => f.Problem is not null).Select(f => $"- {f.Name}: {f.Problem}"))}
        """;
}
