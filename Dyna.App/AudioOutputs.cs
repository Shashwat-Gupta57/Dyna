using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace Dyna.App;

/// <summary>The speakers and headphones of this PC, and which one is used.</summary>
static class AudioOutputs
{
    public static List<(string Id, string Name, bool IsUsed)> All()
    {
        try
        {
            using var devices = new MMDeviceEnumerator();
            string used = "";
            if (devices.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Communications, out var current)) using (current) used = current.ID;
            var all = new List<(string, string, bool)>();
            foreach (var device in devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                using (device) all.Add((device.ID, device.FriendlyName.Split(" (")[0], device.ID == used));
            return all;
        }
        catch (COMException) { return []; } // one was just disconnected
    }

    /// <summary>For everything the PC plays, as in Windows' settings. There is no documented way, but this one is the same since Windows 7.</summary>
    public static bool Use(string id)
    {
        try
        {
            var policy = (IPolicyConfig)Activator.CreateInstance(Type.GetTypeFromCLSID(new("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"))!)!;
            return Enumerable.Range(0, 3).All(role => policy.SetDefaultEndpoint(id, role) == 0);
        }
        catch (Exception e) when (e is COMException or InvalidCastException) { return false; }
    }

    /// <summary>Only the last one is used. The others are there because the order counts.</summary>
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        void GetMixFormat(); void GetDeviceFormat(); void ResetDeviceFormat(); void SetDeviceFormat(); void GetProcessingPeriod(); void SetProcessingPeriod(); void GetShareMode(); void SetShareMode(); void GetPropertyValue(); void SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}
