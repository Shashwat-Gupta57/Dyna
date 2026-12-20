using System.Runtime.InteropServices;
using Dyna.Extensions;

namespace Dyna.App;

/// <summary>The power mode in Windows' settings. On many laptops it also decides about fans and heat. Used where no extension knows better.</summary>
sealed class WindowsModes : IExtension, ISystemModes
{
    // The functions are not documented, but Windows' settings use them, and they need no administrator.
    static readonly (Guid Id, SystemMode Mode)[] Known =
    [
        (new("961cc777-2547-4f9d-8174-7d86181b8a7a"), new("efficiency", "Efficiency", ModeLook.Calm)),
        (Guid.Empty, new("balanced", "Balanced", ModeLook.Steady)),
        (new("ded574b5-45a0-4f42-8737-46345c09c238"), new("performance", "Performance", ModeLook.Power)),
    ];

    public string Name => "Windows power modes";
    public string? WhyNot() => PowerGetActualOverlayScheme(out _) == 0 ? null : "Windows has no power modes here";
    public ISystemModes Modes => this;
    public IReadOnlyList<SystemMode> All { get; } = [.. Known.Select(k => k.Mode)];

    public string? Current() => PowerGetActualOverlayScheme(out var id) == 0 ? Known.FirstOrDefault(k => k.Id == id).Mode?.Id : null;

    public void Set(string id) => PowerSetActiveOverlayScheme(Known.First(k => k.Mode.Id == id).Id);

    [DllImport("powrprof")] static extern uint PowerGetActualOverlayScheme(out Guid id);
    [DllImport("powrprof")] static extern uint PowerSetActiveOverlayScheme(Guid id);
}
