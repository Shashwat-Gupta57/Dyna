# Build and change it
group: For developers

Dyna is open source under GPL-3.0. You may use, study, share and change it. If you share a changed version, it has to stay under the same licence.

### Build it
You need Windows 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
git clone https://github.com/Shashwat-Gupta57/Dyna
cd Dyna
dotnet publish Dyna.App -c Release -o dist
dotnet run --project Dyna.Tests
```

The first command after `cd` makes `dist\Dyna.exe`. The second runs about 200 checks. Quit the installed Dyna before you start your own, because only one runs at a time.

### Find your way

| Folder | What is in it |
|---|---|
| `Dyna.App` | The app itself |
| `Dyna.Browser`, `Dyna.Link` | The browser extension, and the small program it talks to |
| `Dyna.Extensions` | What an extension has to provide |
| `Dyna.Asus`, `Dyna.Lenovo`, `Dyna.Hp`, `Dyna.Samsung` | The brands |
| `Dyna.Power` | The helper for modes and buttons |
| `Dyna.Tests` | The checks |
| `docs` | Notes for developers. `CODEMAP.md` lists every function with its line |
| `web`, on the branch `web` | This website |

### Write an extension for your laptop
An extension is one DLL with a public class that implements `IExtension`. It provides the modes, and Dyna draws them.

```
public sealed class MyLaptop : IExtension
{
    public string Name => "My laptop";
    public string? WhyNot() => IsMine() ? null : "another brand";
    public ISystemModes Modes => new MyModes();
}
```

`ISystemModes` has three parts: `All` lists the modes from quiet to strong, `Current()` says which one is on, and `Set(id)` switches. Name it `Dyna.<Name>.dll` and put it into its own folder in `%LOCALAPPDATA%\Dyna\Extensions`. `WhyNot()` must not change anything. [More about extensions](https://github.com/Shashwat-Gupta57/Dyna/blob/main/docs/EXTENSIONS.md).

### Send a change
Fork the repository, make your change, run the checks, and open a pull request. If it changes what a feature does, change its section in `docs/FEATURES.md` too.

### Change these docs
Each chapter is a Markdown file in `web/docs` on the branch `web`. After an edit, run `node web/docs/build.mjs`. It makes this page and `llms-full.txt` anew.
