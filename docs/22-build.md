# Build and change it
group: For developers

Dyna is open source under GPL-3.0. You may use, study, share and change it. If you share a changed version, it has to stay under the same licence.

### Build it
You need Windows 11 and the [.NET SDK](https://dotnet.microsoft.com/download/dotnet/10.0) in exactly the version that is in `global.json`.

```
git clone https://github.com/Shashwat-Gupta57/Dyna
cd Dyna
dotnet publish Dyna.Setup -c Release -o dist
dotnet run --project Dyna.Tests
```

The first command after `cd` makes `dist\Dyna.exe`, which holds everything, and the small file for updates. The second runs about 200 checks. Quit the installed Dyna before you start your own, because only one runs at a time.

### Find your way

| Folder | What is in it |
|---|---|
| `Dyna.App` | The app itself |
| `Dyna.Setup` | The file people download. It unpacks Dyna and its .NET and starts it |
| `Dyna.Browser`, `Dyna.Link` | The browser extension, and the small program it talks to |
| `Dyna.Extensions` | What an extension has to provide |
| `Dyna.Asus`, `Dyna.Lenovo`, `Dyna.Hp`, `Dyna.Samsung` | The brands |
| `Dyna.Power` | The helper for modes and buttons |
| `Dyna.Tests` | The checks |
| `docs` | Notes for developers. `CODEMAP.md` lists every function with its line |
| `web`, on the branch `web` | This website |

### Write an extension for your laptop
An extension is one DLL with a public class that implements `IExtension`. It provides the modes, and Dyna draws them. This example is complete.

**1. Get Dyna's code**

The contract, `Dyna.Extensions`, isn't a package to download, so your project points at it. You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
git clone https://github.com/Shashwat-Gupta57/Dyna
mkdir MyLaptop
```

**2. `MyLaptop/Dyna.MyLaptop.csproj`**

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

**3. `MyLaptop/MyLaptop.cs`**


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

**4. Build it into Dyna's folder**

In PowerShell, inside `MyLaptop`:

```
dotnet publish -c Release -o "$env:LOCALAPPDATA\Dyna\Extensions\MyLaptop"
```

The DLL has to be in a folder of its own there, not in `Extensions` itself. Quit Dyna with its icon in the notification area before you build again, because it keeps the DLL open.

**5. Start Dyna**

Your modes are in the controls. If your laptop's brand has an extension too, choose yours in {Extensions > System modes from}. Replace "My brand" with a part of your PC's maker, or the example is taken for one of another brand and isn't listed. [More about extensions](https://github.com/Shashwat-Gupta57/Dyna/blob/main/docs/EXTENSIONS.md).

### Send a change
Fork the repository, make your change, run the checks, and open a pull request. If it changes what a feature does, change its section in `docs/FEATURES.md` too.

### Change these docs
Each chapter is a Markdown file in `web/docs` on the branch `web`. After an edit, run `node web/docs/build.mjs`. It makes this page and `llms-full.txt` anew.
