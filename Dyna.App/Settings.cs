using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace Dyna.App;

/// <summary>The parts of the control panel. Their order is the one they start with.</summary>
public enum Section { Clock, Levels, Modes, Switches }

public enum BarsLook { Beat, Volume }

public enum BatteryLook { Full, Detailed, Number }

/// <summary>The designs of the expanded status island.</summary>
public enum PanelLook { Lines, Dials, Slim }

/// <summary>How much of a notification its sleek island shows.</summary>
/// <param name="Length">At most, in percent of the usual one.</param>
/// <summary>Those that have a size of their own.</summary>
public enum IslandKind { Status, Audio, Notifications, Calls, Timers, Sensors, Charging, Sharing }

/// <summary>Where the first of the dust comes together. As <see cref="Edge"/>.</summary>
public enum DustEdge { Top, Bottom, Left, Right, Random }
/// <summary>How the apps open: see <see cref="Openings"/>.</summary>
public enum Opening { Off, Deblur, PullOut, Build, Dust, Blueprint, Random }

public sealed record NoticeSize(int Length, int Lines);

public /// <summary>How the screen goes dark: see <see cref="Fading"/>.</summary>
enum SleepLook { Letters, Dust, Blur, Ripple, Flash, Shred, Zip, Fall, Close, Decay, Disco, Random }

sealed class Settings
{
    static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dyna", "settings.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter(allowIntegerValues: false) } };

    public static Settings Current { get; } = Load();
    public static event Action? Changed;

    public bool TakeNotifications { get; set; } = true;
    public NoticeSize NoticeSize { get; set; } = new(100, 1);
    /// <summary>For apps that have their own, by name.</summary>
    public Dictionary<string, NoticeSize> NoticeSizes { get; set; } = [];
    /// <summary>The names of those that have sent one.</summary>
    public List<string> NoticeApps { get; set; } = [];
    /// <summary>Of the whole island with its text, in percent. Those that aren't in it have 100.</summary>
    public Dictionary<IslandKind, int> IslandSizes { get; set; } = [];
    /// <summary>Of the sleek islands, in percent. Notifications have <see cref="NoticeSize"/>.</summary>
    public Dictionary<IslandKind, int> IslandLengths { get; set; } = [];
    public const int SmallestIsland = 50, LargestIsland = 500;
    /// <summary>Only a song's title can be cut; the others are as short as they get.</summary>
    internal static int ShortestOf(IslandKind kind) => kind == IslandKind.Audio ? 50 : 100;
    /// <summary>1 for 100%. The file may have been edited.</summary>
    internal double ScaleOf(IslandKind kind) => Math.Clamp(IslandSizes.GetValueOrDefault(kind, 100), SmallestIsland, LargestIsland) / 100.0;
    internal double LengthOf(IslandKind kind) => Math.Clamp(IslandLengths.GetValueOrDefault(kind, 100), ShortestOf(kind), LargestIsland) / 100.0;
    internal NoticeSize SizeFor(string app) => NoticeSizes.GetValueOrDefault(app) ?? NoticeSize;
    public bool AutoUpdate { get; set; } = true;
    /// <summary>Focus, from the expanded status island: notifications only show a bell for a moment, audio islands only the bars, sensors only their signs.</summary>
    public bool Focus { get; set; }
    /// <summary>Dyna's Focus, or a Windows focus session, which it follows.</summary>
    internal static bool FocusNow => Current.Focus || ClockTimers.WindowsFocus;
    /// <summary>Focus sessions and timers of the Clock app in an island, instead of its small floating timer.</summary>
    public bool ClockInDyna { get; set; } = true;
    /// <summary>A sound file played while a call rings in Dyna, instead of the app's own ring (<see cref="Dyna.App.Ringtone"/>). Null: the app's own.</summary>
    public string? Ringtone { get; set; }
    /// <summary>The timer island stays on the screen. Otherwise it shows for a moment as it starts, and then with the status island.</summary>
    public bool PinTimer { get; set; }
    /// <summary>Notifications never shown again, as "app\ntitle" (the mute button of an open notification).</summary>
    public List<string> MutedNotices { get; set; } = [];
    internal static string MuteKey(Notice n) => $"{n.App}\n{n.Title}";
    internal bool IsMuted(Notice n) => MutedNotices.Contains(MuteKey(n));
    /// <summary>Stanex too, from its GitHub releases (<see cref="StanexSetup.Update"/>).</summary>
    public bool StanexAutoUpdate { get; set; } = true;
    public bool BatteryPercent { get; set; }
    public BatteryLook BatteryLook { get; set; }
    public PanelLook PanelLook { get; set; }
    /// <summary>A name of <see cref="Theme.Accents"/>.</summary>
    public string Accent { get; set; } = "Dyna";
    public IslandLook IslandLook { get; set; }
    public Edge Edge { get; set; }
    public Spot Spot { get; set; } = Spot.Middle;
    /// <summary>Of the sleek islands that have no sentences.</summary>
    public System.Windows.Controls.Orientation Orientation { get; set; }
    internal bool Upright => Orientation == System.Windows.Controls.Orientation.Vertical && !OneIsland;
    /// <summary>Everything is in one island, which gets longer and then taller, instead of several next to each other.</summary>
    public bool OneIsland { get; set; }
    /// <summary>Calls come in the island, and the window of WhatsApp for them is hidden.</summary>
    public bool Calls { get; set; } = true;
    /// <summary>Notes how a call window is built, to find out why one isn't understood.</summary>
    public bool CallNotes { get; set; }
    /// <summary>The screen goes dark in its own way before the PC sleeps.</summary>
    public bool SleepAnimation { get; set; } = true;
    /// <summary>After sleep, the screen comes back with the animation backwards.</summary>
    public bool WakeAnimation { get; set; } = true;
    public SleepLook SleepLook { get; set; }
    /// <summary>Also when Sleep is chosen in the Start menu or in the window of Alt+F4.</summary>
    public bool SleepEverywhere { get; set; } = true;
    /// <summary>Also when the power button is pressed. Needs Dyna's service for it.</summary>
    public bool SleepByButton { get; set; }
    /// <summary>Those that Random never takes.</summary>
    public List<SleepLook> SleepLeftOut { get; set; } = [];
    /// <summary>The animation over every app that opens.</summary>
    public Opening Opening { get; set; }
    /// <summary>Those that Random never takes.</summary>
    public List<Opening> OpeningLeftOut { get; set; } = [];
    /// <summary>In percent.</summary>
    public int OpeningSpeed { get; set; } = 100;
    public const int SlowestOpening = 25, FastestOpening = 300;
    /// <summary>The same animation backwards when an app is closed.</summary>
    public bool Closing { get; set; } = true;
    /// <summary>Also when an app is minimised, and brought back.</summary>
    public bool Minimising { get; set; } = true;
    public DustEdge DustFrom { get; set; } = DustEdge.Left;
    /// <summary>Where Pull out comes from.</summary>
    public Edge PullEdge { get; set; } = Edge.Bottom;
    public Spot PullSpot { get; set; } = Spot.Middle;
    /// <summary>From another place each time.</summary>
    public bool PullRandom { get; set; }
    /// <summary>The names of those that Random never takes (<see cref="Place.Name"/>).</summary>
    public List<string> PullLeftOut { get; set; } = [];
    public bool ChargingBolt { get; set; }
    /// <summary>In the small island. The open one always has it.</summary>
    public bool SongName { get; set; } = true;
    /// <summary>The islands' font, see <see cref="IslandFont"/>. Empty is Dyna's own.</summary>
    public string Font { get; set; } = "";
    /// <summary>Those that were added from a file.</summary>
    public List<string> Fonts { get; set; } = [];
    /// <summary>What the moving bars follow: each its own part of the sound (<see cref="Hearing"/>), or all of them how loud the PC is.</summary>
    public BarsLook Bars { get; set; } = BarsLook.Beat;
    /// <summary>An audio island is expanded for a moment when something new plays.</summary>
    public bool ExpandNewAudio { get; set; }
    /// <summary>No audio island for what plays in a window that is seen (<see cref="OnScreen"/>). Suggested by Akrit P. Rawat.</summary>
    public bool OnlyUnseenAudio { get; set; }
    /// <summary>The edge opens the status island also while there are audio islands. They have a way to it themselves.</summary>
    public bool StatusWithAudio { get; set; }
    /// <summary>What a click on a message of WhatsApp Web opens: empty is its own tab, or else the default browser; otherwise a browser's program, or <see cref="WhatsAppLink.Own"/>.</summary>
    public string WhatsAppBrowser { get; set; } = "";
    public string WhatsAppPage { get; set; } = WhatsAppLink.Page;
    /// <summary>Dyna keeps WhatsApp Web running in the background (<see cref="WebWhatsApp"/>), for calls and notifications without a browser.</summary>
    public bool WhatsAppBackground { get; set; }
    /// <summary>The user has been asked about it, in the setup or once after updating.</summary>
    public bool WhatsAppAsked { get; set; }
    /// <summary>Minutes between the status island showing itself; 0 is never.</summary>
    public int GlanceMinutes { get; set; }
    /// <summary>The status island never leaves, except for games, films and presentations.</summary>
    public bool PinStatus { get; set; }
    /// <summary>The edge opens the islands also over a film or a page in full screen (<see cref="Visit"/>). Suggested by Akrit P. Rawat.</summary>
    public bool OverFullScreen { get; set; }
    /// <summary>It comes with the Start menu, and leaves with it.</summary>
    public bool StatusWithStart { get; set; } = true;
    /// <summary>It is there while no window is: everything is minimised or closed.</summary>
    public bool StatusOnDesktop { get; set; }
    public bool ShowDevices { get; set; } = true;
    /// <summary>By the name of the Bluetooth device.</summary>
    public Dictionary<string, DeviceChoice> Devices { get; set; } = [];
    public List<Section> Order { get; set; } = [.. Enum.GetValues<Section>()];
    public List<Section> Hidden { get; set; } = [];
    /// <summary>The mute button pauses what plays.</summary>
    public bool MutePauses { get; set; } = true;
    /// <summary>Websites and apps that never get an audio island, by <see cref="AudioFrom.NameOf"/>. Suggested by Ishaan D. Upadhyay.</summary>
    public List<string> AudioOff { get; set; } = [];
    /// <summary>YouTube Shorts, Instagram, TikTok and Facebook Reels get an audio island too.</summary>
    public bool ShortVideos { get; set; }
    /// <summary>Off until somebody has chosen it, in the setup or the settings: an update must not start to count.</summary>
    public bool ScreenTime { get; set; }
    public bool WindowNames { get; set; } = true;
    /// <summary>Say when an app uses the microphone, the camera or the location.</summary>
    public bool ShowSensors { get; set; } = true;
    /// <summary>The sensor island says when a fan turns this many times a minute. 0 is never.</summary>
    public int FanAlert { get; set; }
    /// <summary>The user has been asked about it, in the setup or once after updating.</summary>
    public bool FansAsked { get; set; }
    /// <summary>And when the processor reaches this many °C, and each step above it (<see cref="HeatWatch.Steps"/>). 0 is never.</summary>
    public int HotCpu { get; set; }
    /// <summary>The sensor island says when the memory fills up, and when the battery runs low (<see cref="HeatWatch.Memory"/>, <see cref="HeatWatch.Battery"/>).</summary>
    public bool MemoryAlerts { get; set; } = true;
    public bool BatteryAlerts { get; set; } = true;
    /// <summary>By program: true for apps that may not hear, false for those that may again, until they have been told.</summary>
    public Dictionary<string, bool> Microphones { get; set; } = [];
    public bool SendToPhone { get; set; } = true;
    /// <summary>Devices with the LocalSend app that were chosen.</summary>
    public List<Phone.LocalSendDevice> LocalSend { get; set; } = [];
    /// <summary>The extension for browsers is wanted, so what it needs is kept up to date.</summary>
    public bool Browser { get; set; }
    /// <summary>Until 0.16, when only Chrome could have it. Now in <see cref="BrowsersAdded"/>.</summary>
    public bool BrowserAdded { get; set; }
    /// <summary>The programs of the browsers it has been heard from.</summary>
    public List<string> BrowsersAdded { get; set; } = [];
    /// <summary>Chosen in the setup, by program: a guide comes for each, one after the other.</summary>
    public List<string> BrowsersWanted { get; set; } = [];
    /// <summary>Where files go on a phone of Phone Link, by its folder: the way from there. Without one, Dyna in its downloads.</summary>
    public Dictionary<string, string> PhoneFolders { get; set; } = [];
    /// <summary>Other folders for some types of files.</summary>
    public List<Phone.PhoneRule> PhoneRules { get; set; } = [];
    /// <summary>By name.</summary>
    public List<string> ExtensionsOff { get; set; } = [];
    /// <summary>The name of the extension whose system modes are shown. Null leaves it to Dyna.</summary>
    public string? ModesFrom { get; set; }

    static Settings Load()
    {
        try
        {
            var s = Read(File.ReadAllText(FilePath));
            s.Order = Complete(s.Order);
            s.Hidden ??= [];
            s.WhatsAppBrowser ??= "";
            s.WhatsAppPage = WhatsAppLink.Clean(s.WhatsAppPage ?? "") ?? WhatsAppLink.Page;
            s.ExtensionsOff ??= [];
            s.Devices ??= [];
            s.LocalSend ??= [];
            s.Microphones ??= [];
            s.BrowsersAdded ??= [];
            s.PhoneFolders ??= [];
            s.PhoneRules ??= [];
            s.NoticeSize ??= new(100, 1);
            s.NoticeSizes ??= [];
            s.NoticeApps ??= [];
            s.IslandSizes ??= [];
            s.IslandLengths ??= [];
            return s;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    /// <summary>A choice this version doesn't know, from a newer one or a removed animation, costs only itself and not all the others.</summary>
    internal static Settings Read(string json)
    {
        try { return JsonSerializer.Deserialize<Settings>(json, Json) ?? new(); }
        catch (JsonException)
        {
            if (JsonNode.Parse(json) is not JsonObject all) throw; // Parse throws too when it isn't even JSON
            foreach (var (name, value) in all.ToList())
            {
                if (Fits(name, value)) continue;
                if (value is JsonArray list) foreach (var item in list.Where(i => !Fits(name, new JsonArray(i?.DeepClone()))).ToList()) list.Remove(item);
                if (!Fits(name, value)) all.Remove(name);
            }
            return all.Deserialize<Settings>(Json) ?? new();
        }

        static bool Fits(string name, JsonNode? value)
        {
            try { return new JsonObject { [name] = value?.DeepClone() }.Deserialize<Settings>(Json) is not null; }
            catch (JsonException) { return false; }
        }
    }

    /// <summary>The file may come from another version, or have been edited.</summary>
    internal static List<Section> Complete(List<Section>? order) => [.. (order ?? []).Concat(Enum.GetValues<Section>()).Distinct()];

    public void Save()
    {
        Changed?.Invoke();
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
    }
}

static class Autostart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "Dyna";
    public const string Argument = "--background";

    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(Name) is not null;
        }
        set => Set(value, Environment.ProcessPath!);
    }

    public static void Set(bool enabled, string exe)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(Name, $"\"{exe}\" {Argument}");
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }

    /// <summary>Follows the exe when it has been moved.</summary>
    public static void Refresh()
    {
        if (Enabled) Enabled = true;
    }
}
