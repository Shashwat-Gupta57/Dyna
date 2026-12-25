namespace Dyna.Extensions;

/// <summary>
/// What an extension is to Dyna: a public class with an empty constructor, in a DLL in its own folder under "Extensions".
/// It provides functions; Dyna draws them. Everything may throw. <see cref="ISystemModes.Current"/> and <see cref="ISystemModes.Set"/> are called from background threads.
/// </summary>
public interface IExtension
{
    /// <summary>For the settings, for example "ASUS Armoury Crate".</summary>
    string Name { get; }

    /// <summary>Null when it works on this PC, otherwise why not, in a few words. Must not change anything, and be quick: Dyna waits for it when it starts.</summary>
    string? WhyNot();

    /// <summary>The system modes of this PC. Only used when <see cref="WhyNot"/> is null.</summary>
    ISystemModes Modes { get; }
}

public interface ISystemModes
{
    /// <summary>From quiet to strong. Up to five fit in the control panel.</summary>
    IReadOnlyList<SystemMode> All { get; }

    /// <summary>The <see cref="SystemMode.Id"/> of the current one, or null when it is none of them.</summary>
    string? Current();

    /// <summary>Returns when it is done. Does nothing when the mode isn't available now.</summary>
    void Set(string id);
}

/// <summary>
/// For an extension that can also read the sensors of this PC: its class has this next to <see cref="IExtension"/>. Asked every 15 s from a
/// background thread, so it must be quick and change nothing.
/// </summary>
public interface IHeat
{
    /// <summary>Of the processor, in °C. Null when it isn't known.</summary>
    int? CpuDegrees();

    /// <summary>Of each fan, in turns a minute, always in the same order. 0 when it rests, empty when they aren't known.</summary>
    IReadOnlyList<int> FanSpeeds();
}

/// <param name="Id">Stays the same between versions.</param>
public sealed record SystemMode(string Id, string Name, ModeLook Look);

/// <summary>How a mode is drawn, with its own colour and movement.</summary>
public enum ModeLook
{
    /// <summary>Quiet or saving power: a breathing wave.</summary>
    Calm,
    /// <summary>The everyday mode: a gauge.</summary>
    Steady,
    /// <summary>Everything the PC has: fire.</summary>
    Power,
    /// <summary>Set by the user: three controls.</summary>
    Tuned,
}
