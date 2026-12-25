# Extensions

What differs between PCs is in extensions, so that Dyna itself runs on every Windows 11 PC. An extension provides a function and Dyna draws it: every brand gets the same look.

## How they work

- Those for brands are carried inside `Dyna.exe`. Dyna uses the one that works on the PC; it can be turned off in the setup and in the settings.
- Others are a DLL named `Dyna.<Name>.dll` in its own folder, in `%LOCALAPPDATA%\Dyna\Extensions` or under `Extensions` next to `Dyna.exe`. One of these replaces a carried one of the same name.
- It has a public class that implements `IExtension` from `Dyna.Extensions`. `WhyNot()` says whether it works on this PC; it must not change anything, and be quick, because Dyna waits for it when it starts.
- It is loaded when Dyna starts. A failure is shown in the settings and does not stop Dyna.
- It runs inside Dyna, with the same rights. Install only those you trust.
- `WhyNot()` may answer with a `Reason`: `OtherBrand` keeps it out of the lists, `NotAllowed` makes Dyna offer its helper.
- So far there is one function: system modes. The first extension that works on the PC provides them; with several, Settings > Extensions > System modes from chooses. Without any, Dyna shows the power modes of Windows.

## Write your own

Tried on 2026-12-24 with these files, outside Dyna's folder: it builds, loads and switches.

### 1. Get Dyna's code
The contract, `Dyna.Extensions`, isn't a package to download, so your project points at it. You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
git clone https://github.com/Shashwat-Gupta57/Dyna
mkdir MyLaptop
```

### 2. `MyLaptop/Dyna.MyLaptop.csproj`
The name must begin with `Dyna.`, or Dyna doesn't look at the DLL.

```
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net10.0-windows</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <Version>1.0.0</Version>
  </PropertyGroup>

  <ItemGroup>
    <!-- Dyna brings this one, so it isn't copied. -->
    <ProjectReference Include="..\Dyna\Dyna.Extensions\Dyna.Extensions.csproj" Private="false" ExcludeAssets="runtime" />
  </ItemGroup>

</Project>
```

### 3. `MyLaptop/MyLaptop.cs`

```
using Dyna.Extensions;

public sealed class MyLaptop : IExtension
{
    public string Name => "My laptop";

    // Null when it works on this PC. Only look, change nothing, and be quick: Dyna waits for it when it starts.
    public string? WhyNot() => Pc.Maker.Contains("My brand", StringComparison.OrdinalIgnoreCase) ? null : Reason.OtherBrand;

    public ISystemModes Modes { get; } = new MyModes();
}

sealed class MyModes : ISystemModes
{
    string now = "balanced";

    // From quiet to strong, up to five.
    public IReadOnlyList<SystemMode> All { get; } =
    [
        new("quiet", "Quiet", ModeLook.Calm),
        new("balanced", "Balanced", ModeLook.Steady),
        new("turbo", "Turbo", ModeLook.Power),
    ];

    // Ask the laptop here. Null when it is in none of them.
    public string? Current() => now;

    // Tell the laptop here.
    public void Set(string id) => now = id;
}
```

### 4. Build it into Dyna's folder
In PowerShell, inside `MyLaptop`:

```
dotnet publish -c Release -o "$env:LOCALAPPDATA\Dyna\Extensions\MyLaptop"
```

The DLL has to be in a folder of its own there, not in `Extensions` itself. Quit Dyna with its icon in the notification area before you build again, because it keeps the DLL open.

### 5. Start Dyna

It is in Settings > Extensions. If your laptop's brand has one too, choose yours under **System modes from**. It isn't listed when `WhyNot()` answers `Reason.OtherBrand`, so the example shows nothing until "My brand" is part of your PC's maker (`Pc.Maker`; `Pc.Model` names the series). When it throws, the settings show what went wrong.

A library of its own is copied next to it by `publish` and loaded from there. `Current()` and `Set()` are called from background threads. For a mode that needs an administrator, see the helper below.

A real one: [`Dyna.Asus/AsusExtension.cs`](../Dyna.Asus/AsusExtension.cs). To carry another one, add it to the two lists in `Dyna.App.csproj`. To try one on a friend's PC, copy its folder to `%LOCALAPPDATA%\Dyna\Extensions` there.

Snipper is an extension of another kind: a program of its own. The setup runs `Snipper.exe --quiet-install [--desktop] [--autostart]` and reads its exit code.

## Temperature and fans

An extension that can read them has `IHeat` next to `IExtension` on the same class: `CpuDegrees()` and `FanSpeeds()`. Dyna then offers the sensor alerts in its settings. So far only the one for ASUS does, through the same driver as the modes (`DSTS`, which only reads: `0x00120094` temperature, `0x00110013`, `0x00110014` and `0x00110031` fans in hundreds).

## Brands

Only ASUS has been tried on a real laptop. The others are built from the sources below and tested against imitations of their firmware and services (`Dyna.Tests`), so the first run on such a PC is still a test. Where nothing is found, Windows' own modes are used.

| Brand | How its modes are switched | Administrator |
|---|---|---|
| ASUS | Armoury Crate, by the signal of Fn+F5 through the `\\.\ATKACPI` driver. The mode is read from the registry. Works on a TUF Gaming F16 (FX608JMR). | No |
| Lenovo Legion, LOQ, IdeaPad Gaming | WMI `LENOVO_GAMEZONE_DATA`: `GetSmartFanMode`, `SetSmartFanMode` with 1 quiet, 2 balanced, 3 performance. The custom mode (255) is left to Lenovo's app. | Yes, by the helper |
| Other Lenovo | Lenovo's power service, `LenovoProcessManagement` or the older `LITSSVC`, with numbers as service commands. The mode is read from the registry. | No |
| HP OMEN, Victus | WMI `hpqBIntM`, command `0x20008`, type `0x1A`, data `FF <mode> 00 00`. The values depend on the mainboard, from the lists of the Linux driver. It can't be read back, so Dyna knows only what it set since the PC was started. | Yes, by the helper |
| Other HP | The same class, type `0x4C`, which can be read back | Yes, by the helper |
| Samsung Galaxy Book | Samsung's service `SamsungSystemSupportEngine`, by its pipe, as Samsung Settings does. Some versions answer only programs signed by Samsung. | No |

An HP gaming laptop whose mainboard isn't in the lists is not even asked: a wrong value would go straight to its firmware. Four boards (8A15, 8A17, 8A42, 8BAD) are left out because a timer in them goes back to balanced.

### The helper

`DynaPower.exe` is a Windows service for the two brands that need an administrator. Dyna itself stays a normal program.

- It is installed when the user allows it, in the setup or in the settings, and Windows asks. It lies in `Program Files\Dyna`, where only administrators can write.
- It takes only `current` and `set <mode>`, with the names of modes it found itself, and only from the user at the PC, not over the network.
- It runs only while it is needed: Windows starts it when it is asked, and it ends after two minutes.
- The uninstaller removes it, after Windows has asked. A silent uninstall leaves it, because it can't ask.

## Sources

- Windows power modes: [G-Helper, PowerNative.cs](https://github.com/seerge/g-helper/blob/main/app/Mode/PowerNative.cs), [Microsoft, power slider](https://learn.microsoft.com/en-us/windows-hardware/customize/desktop/customize-power-slider)
- ASUS: [G-Helper, AsusACPI.cs](https://github.com/seerge/g-helper/blob/main/app/AsusACPI.cs)
- Lenovo: [Legion Toolkit](https://github.com/LenovoLegionToolkit-Team/LenovoLegionToolkit), [Linux documentation](https://docs.kernel.org/wmi/devices/lenovo-wmi-gamezone.html)
- HP: [OmenMon](https://omenmon.github.io/), [Ohman](https://github.com/P4R1H/ohman), [Linux driver](https://github.com/torvalds/linux/blob/master/drivers/platform/x86/hp/hp-wmi.c)
- Samsung: [OneTaskBar](https://github.com/Bundelldebug/OneTaskBar), [Linux documentation](https://www.kernel.org/doc/html/latest/admin-guide/laptops/samsung-galaxybook.html)
