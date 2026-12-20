# Extensions

What differs between PCs is in extensions, so that Dyna itself runs on every Windows 11 PC. An extension provides a function and Dyna draws it: every brand gets the same look.

## How they work

- Those for brands are carried inside `Dyna.exe`. Dyna uses the one that works on the PC; it can be turned off in the setup and in the settings.
- Others are a DLL named `Dyna.<Name>.dll` in its own folder, in `%LOCALAPPDATA%\Dyna\Extensions` or under `Extensions` next to `Dyna.exe`. One of these replaces a carried one of the same name.
- It has a public class that implements `IExtension` from `Dyna.Extensions`. `WhyNot()` says whether it works on this PC; it must not change anything.
- It is loaded when Dyna starts. A failure is shown in the settings and does not stop Dyna.
- It runs inside Dyna, with the same rights. Install only those you trust.
- So far there is one function: system modes. The first extension that works on the PC provides them; with several, the settings ask. Without any, Dyna shows the power modes of Windows.

Example: [`Dyna.Asus/AsusExtension.cs`](../Dyna.Asus/AsusExtension.cs). To carry another one, add it to the two lists in `Dyna.App.csproj`. To try one on a friend's PC without a new Dyna, build it into a folder and copy that to `%LOCALAPPDATA%\Dyna\Extensions`:

```
dotnet publish Dyna.Asus -c Release -o Asus
```

Snipper is an extension of another kind: a program of its own. The setup runs `Snipper.exe --quiet-install [--desktop] [--autostart]` and reads its exit code.

## Brands

Only ASUS has been built and tried. The rest is from the sources below and has not been run on such a PC.

| Brand | How its modes are switched | Administrator | State |
|---|---|---|---|
| ASUS | Armoury Crate, by the signal of Fn+F5 through the `\\.\ATKACPI` driver. The mode is read from the registry. | No | Works on a TUF Gaming F16 (FX608JMR) |
| Lenovo Legion, LOQ, IdeaPad Gaming | WMI `root\WMI`, class `LENOVO_GAMEZONE_DATA`: `IsSupportSmartFan`, `GetSmartFanMode`, `SetSmartFanMode` (input `Data`) | The known tool asks for it | Not built. Numbers as documented by Legion Toolkit: 1 quiet, 2 balanced, 3 performance, 255 custom; whether the call uses the same ones must be checked on a PC. |
| Other Lenovo | Nothing found | | Windows' modes |
| HP OMEN, Victus | WMI `root\wmi`, class `hpqBIntM`, method `hpqBIOSInt0`, command `0x20008`, type `0x1A`, data `FF <mode> 00 00`. Newer OMEN: default `0x30`, performance `0x31`, cool `0x50`. Older: `0x00`, `0x01`, `0x02`. | The known tool asks for it | Not built. The mode cannot be read back this way. Wrong numbers for a model are a risk, so the model has to be checked first. |
| Other HP | The Linux driver knows a command `0x4C`; nothing found for Windows | | Windows' modes |
| Samsung Galaxy Book | Known only for Linux, through the ACPI method `CSXI`, which Windows programs can't call | | Windows' modes |

Where an administrator is needed, Dyna itself should stay a normal program. The plan is a small helper that is started once, with Windows' question, and accepts nothing but the number of a mode.

## Sources

- Windows power modes: [G-Helper, PowerNative.cs](https://github.com/seerge/g-helper/blob/main/app/Mode/PowerNative.cs), [Microsoft, power slider](https://learn.microsoft.com/en-us/windows-hardware/customize/desktop/customize-power-slider)
- ASUS: [G-Helper, AsusACPI.cs](https://github.com/seerge/g-helper/blob/main/app/AsusACPI.cs)
- Lenovo: [Legion Toolkit](https://github.com/BartoszCichecki/LenovoLegionToolkit), [Linux documentation](https://docs.kernel.org/wmi/devices/lenovo-wmi-gamezone.html)
- HP: [OmenMon](https://omenmon.github.io/), [Linux driver](https://github.com/torvalds/linux/blob/master/drivers/platform/x86/hp/hp-wmi.c)
- Samsung: [Linux documentation](https://www.kernel.org/doc/html/latest/admin-guide/laptops/samsung-galaxybook.html)
