using System.Runtime.InteropServices;
using Windows.Networking.Connectivity;
using Windows.System.Power;

namespace Dyna.App;

/// <param name="Battery">Percent, or null on a PC without a battery.</param>
/// <param name="Saver">Windows' energy saver is on.</param>
/// <param name="Wifi">Bars from 0 to 5, or null when not connected.</param>
readonly record struct Status(int? Battery, bool PluggedIn, int? Wifi, bool Saver = false)
{
    public static Status Read() => new(
        PowerManager.BatteryStatus == BatteryStatus.NotPresent ? null : PowerManager.RemainingChargePercent,
        PowerManager.PowerSupplyStatus != PowerSupplyStatus.NotPresent,
        ReadWifi(),
        PowerManager.EnergySaverStatus == EnergySaverStatus.On);

    /// <summary>Not the internet connection: that may be a VPN on top of the Wi-Fi.</summary>
    static int? ReadWifi()
    {
        try
        {
            return NetworkInformation.GetConnectionProfiles()
                .FirstOrDefault(p => p.IsWlanConnectionProfile && p.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.None) is { } connected
                ? connected.GetSignalBars() ?? 0 : null;
        }
        catch (COMException) { return null; } // the network service is restarting
    }

    /// <summary>Calls back on any thread when something may have changed.</summary>
    public static void Watch(Action changed)
    {
        PowerManager.RemainingChargePercentChanged += (_, _) => changed();
        PowerManager.PowerSupplyStatusChanged += (_, _) => changed();
        PowerManager.BatteryStatusChanged += (_, _) => changed();
        PowerManager.EnergySaverStatusChanged += (_, _) => changed();
        NetworkInformation.NetworkStatusChanged += _ => changed();
    }
}
