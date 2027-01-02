using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>
/// The font of the islands (Settings > Customisation > Font). A choice is empty for Dyna's own, the name of an installed font, or "file#name" for one that was added,
/// of which Dyna has a copy. Icons have their own font and never change.
/// </summary>
static class IslandFont
{
    const string Usual = "Segoe UI Variable Text, Segoe UI", UsualLarge = "Segoe UI Variable Display, Segoe UI";
    const string Needed = "0123456789:%abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ", Sample = "0123456789:% Dyna plays a song by someone";
    const long Largest = 60_000_000;

    internal static string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dyna", "fonts");

    /// <summary>A few that differ, and come with Windows.</summary>
    static readonly (string Name, string Font)[] ready =
        [("Dyna", ""), ("Technical", "Bahnschrift"), ("Soft", "Trebuchet MS"), ("Classic", "Georgia"), ("Code", "Cascadia Mono"), ("Typewriter", "Courier New"), ("Playful", "Comic Sans MS"), ("Handwritten", "Segoe Print")];

    public static IReadOnlyList<(string Name, string Font)> Ready { get; } = [.. ready.Where(r => r.Font.Length == 0 || Find(r.Font) is not null)];

    /// <summary>All of this PC, in the order of their names. Takes a moment the first time.</summary>
    public static List<string> Installed() =>
        [.. Fonts.SystemFontFamilies.Select(f => f.Source).Where(n => n.Length > 0 && !n.Contains("Fluent Icons") && Find(n) is { } face && CanWrite(face)).Distinct().Order(StringComparer.CurrentCultureIgnoreCase)];

    public static string NameOf(string choice) => choice.Length == 0 ? "Dyna" : choice[(choice.LastIndexOf('#') + 1)..];

    public static void Apply()
    {
        var chosen = Settings.Current.Font.Length > 0 ? Make(Settings.Current.Font) : null;
        Application.Current.Resources["IslandFont"] = chosen ?? new FontFamily(Usual);
        Application.Current.Resources["IslandDigits"] = chosen ?? new FontFamily(UsualLarge);
    }

    /// <summary>
    /// The font made to fit where Dyna's own was: as tall and about as wide, in lines of the same height. What it has no letters for comes from Windows' font.
    /// Null when it is no longer there.
    /// </summary>
    public static FontFamily? Make(string choice)
    {
        if (Find(choice) is not { } face || Find("Segoe UI Variable Text") is not { } own && (own = Find("Segoe UI")) is null) return null;
        var lines = new FontFamily(Usual);
        var target = choice.Contains('#') ? $"{new Uri(Path.Combine(Folder, choice[..choice.IndexOf('#')])).AbsoluteUri}#{Escaped(NameOf(choice))}" : Escaped(choice);
        var made = new FontFamily { LineSpacing = lines.LineSpacing, Baseline = lines.Baseline };
        made.FamilyMaps.Add(new FontFamilyMap { Target = $"{target}, {Usual}", Scale = ScaleFor(face.XHeight, WidthOf(face), own.XHeight, WidthOf(own)) });
        return made;
    }

    static string Escaped(string name) => name.Replace(",", ",,");

    /// <summary>Small letters as tall as Dyna's own, but no line more than a tenth longer.</summary>
    internal static double ScaleFor(double tall, double wide, double ownTall, double ownWide) =>
        tall <= 0 || wide <= 0 ? 1 : Math.Clamp(Math.Min(ownTall / tall, 1.1 * ownWide / wide), 0.6, 1.4);

    static double WidthOf(GlyphTypeface face) => Sample.Sum(c => face.CharacterToGlyphMap.TryGetValue(c, out ushort glyph) ? face.AdvanceWidths[glyph] : 0);

    static bool CanWrite(GlyphTypeface face) => !face.Symbol && Needed.All(c => face.CharacterToGlyphMap.ContainsKey(c));

    /// <summary>Null when there is no such font: Windows would give another one for it.</summary>
    static GlyphTypeface? Find(string choice)
    {
        try
        {
            bool added = choice.Contains('#');
            var file = added ? Path.Combine(Folder, choice[..choice.IndexOf('#')]) : "";
            if (added && !File.Exists(file)) return null;
            var family = added ? new FontFamily(new Uri(Folder + Path.DirectorySeparatorChar), $"./{Path.GetFileName(file)}#{NameOf(choice)}") : new FontFamily(Escaped(choice));
            if (!new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal).TryGetGlyphTypeface(out var face)) return null;
            if (added) return face.FontUri.IsFile && string.Equals(Path.GetFileName(face.FontUri.LocalPath), Path.GetFileName(file), StringComparison.OrdinalIgnoreCase) ? face : null;
            return face.FamilyNames.Values.Concat(face.Win32FamilyNames.Values).Any(n => n.Equals(choice, StringComparison.OrdinalIgnoreCase) || choice.StartsWith(n, StringComparison.OrdinalIgnoreCase)) ? face : null;
        }
        catch (Exception e) when (IsBad(e)) { return null; }
    }

    static bool IsBad(Exception e) => e is IOException or FileFormatException or UnauthorizedAccessException or NotSupportedException or ArgumentException or COMException or InvalidOperationException or OverflowException or IndexOutOfRangeException;

    /// <summary>Takes a copy of a font file. Gives the choice for it, or what is wrong with it, for the user.</summary>
    public static (string? Choice, string? Problem) Add(string path)
    {
        var ending = Path.GetExtension(path).ToLowerInvariant();
        if (ending is ".woff" or ".woff2") return (null, "This is a font for websites. Look for the same font as .ttf or .otf.");
        if (ending == ".zip") return (null, "Open the .zip first, and choose the .ttf or .otf file in it.");
        if (ending is not (".ttf" or ".otf" or ".ttc")) return (null, "Choose a font file: .ttf, .otf or .ttc.");
        string? copy = null;
        bool isNew = false;
        try
        {
            if (new FileInfo(path).Length > Largest) return (null, "This file is too large for a font.");
            var bytes = File.ReadAllBytes(path);
            // Named after what is in it: the same font is there once, and a strange name does no harm.
            copy = Path.Combine(Directory.CreateDirectory(Folder).FullName, Convert.ToHexString(SHA256.HashData(bytes))[..16] + ending);
            isNew = !File.Exists(copy);
            if (isNew) File.WriteAllBytes(copy, bytes);
            foreach (var family in Fonts.GetFontFamilies(copy))
            {
                var choice = $"{Path.GetFileName(copy)}#{family.Source[(family.Source.LastIndexOf('#') + 1)..]}";
                if (Find(choice) is not { } face) continue;
                if (CanWrite(face)) return (choice, null);
                Delete();
                return (null, "This font has no normal letters and numbers, only signs or another script.");
            }
        }
        catch (Exception e) when (IsBad(e)) { }
        Delete();
        return (null, "Windows can't read this font. The file may be damaged.");

        void Delete()
        {
            if (isNew) Remove(copy!);
        }
    }

    static void Remove(string file)
    {
        try { File.Delete(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Windows still has it open; Clean will at the next start
    }

    /// <summary>Copies of fonts that were taken off the list.</summary>
    public static void Clean()
    {
        if (!Directory.Exists(Folder)) return;
        var kept = Settings.Current.Fonts.Append(Settings.Current.Font).Where(f => f.Contains('#')).Select(f => f[..f.IndexOf('#')]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.GetFiles(Folder).Where(f => !kept.Contains(Path.GetFileName(f)))) Remove(file);
    }
}
