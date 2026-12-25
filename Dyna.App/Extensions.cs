using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using Dyna.Extensions;

namespace Dyna.App;

/// <param name="WhyNot">Null when it works on this PC.</param>
sealed record Extension(IExtension? Itself, string Name, string? Version, string? WhyNot)
{
    public bool IsOn => WhyNot is null && !Settings.Current.ExtensionsOff.Contains(Name);
}

/// <summary>Finds and loads extensions, and keeps their failures to themselves.</summary>
static class ExtensionList
{
    static readonly WindowsModes windows = new();

    /// <summary>Next to Dyna.exe, and those installed for the user, which survive an update.</summary>
    static readonly string[] Folders =
    [
        Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "Extensions"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dyna", "Extensions"),
    ];

    /// <summary>Without Windows' own modes.</summary>
    public static IReadOnlyList<Extension> All { get; private set; } = [];

    /// <summary>Those that can provide the system modes. Windows is always the last.</summary>
    public static IEnumerable<IExtension> ModeSources => All.Where(e => e.IsOn).Select(e => e.Itself!).Append(windows);

    /// <summary>The one that can read the temperature and the fans of this PC, if any.</summary>
    public static IHeat? Heat => All.Where(e => e.IsOn).Select(e => e.Itself).OfType<IHeat>().FirstOrDefault();

    /// <summary>The chosen one, or else the first: an extension made for this PC knows it better than Windows.</summary>
    public static IExtension ModeSource => Choose([.. ModeSources], Settings.Current.ModesFrom);

    internal static IExtension Choose(IReadOnlyList<IExtension> sources, string? wanted) => sources.FirstOrDefault(s => s.Name == wanted) ?? sources[0];

    /// <summary>One in a folder comes before the one of the same name that Dyna carries: it may be newer.</summary>
    public static void Load() =>
        All = [.. Folders.Where(Directory.Exists).SelectMany(Directory.GetDirectories).SelectMany(LoadFolder).Concat(LoadCarried()).DistinctBy(e => e.Name)];

    /// <summary>After something has changed that decides whether they work.</summary>
    public static void Recheck() => All = [.. All.Select(e => e.Itself is null ? e : e with { WhyNot = Ask(() => e.Itself.WhyNot() ?? "") is { Length: > 0 } why ? why : null })];

    static IEnumerable<Extension> LoadCarried()
    {
        var dyna = Assembly.GetExecutingAssembly();
        return dyna.GetManifestResourceNames().Where(n => n.StartsWith("Extensions/")).SelectMany(n => Inspect(Path.GetFileNameWithoutExtension(n), () =>
        {
            using var dll = dyna.GetManifestResourceStream(n)!;
            return new AssemblyLoadContext(n).LoadFromStream(dll);
        }));
    }

    static IEnumerable<Extension> LoadFolder(string folder) =>
        Directory.GetFiles(folder, "Dyna.*.dll").Where(f => Path.GetFileName(f) != "Dyna.Extensions.dll")
            .SelectMany(f => Inspect(Path.GetFileNameWithoutExtension(f), () => new Own(f).LoadFromAssemblyPath(f)));

    static List<Extension> Inspect(string name, Func<Assembly> load)
    {
        var found = new List<Extension>();
        try
        {
            var assembly = load();
            foreach (var type in assembly.GetTypes().Where(t => typeof(IExtension).IsAssignableFrom(t) && !t.IsAbstract))
            {
                var extension = (IExtension)Activator.CreateInstance(type)!;
                name = extension.Name;
                found.Add(new(extension, name, assembly.GetName().Version?.ToString(3), extension.WhyNot()));
            }
        }
        // Whatever goes wrong in it must not stop Dyna.
        catch (Exception e) { found.Add(new(null, name, null, $"It failed: {(e is TargetInvocationException { InnerException: { } inner } ? inner : e).Message}")); }
        return found;
    }

    /// <summary>Extensions may bring their own libraries, but share Dyna's side of the contract.</summary>
    sealed class Own(string file) : AssemblyLoadContext(Path.GetFileNameWithoutExtension(file))
    {
        readonly string folder = Path.GetDirectoryName(file)!;

        protected override Assembly? Load(AssemblyName name)
        {
            var own = Path.Combine(folder, name.Name + ".dll");
            return name.Name != "Dyna.Extensions" && File.Exists(own) ? LoadFromAssemblyPath(own) : null;
        }
    }

    /// <summary>Calls into an extension. When it fails, that is like having no answer.</summary>
    public static T? Ask<T>(Func<T?> question)
    {
        try { return question(); }
        catch (Exception) { return default; }
    }
}
