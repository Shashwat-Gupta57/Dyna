using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using IDataObject = System.Windows.IDataObject;

namespace Dyna.App.Phone;

/// <summary>
/// The files in something that is dragged: those on the disk, or those that only exist in another program, such as a picture in
/// a browser or the attachment of a mail. Text becomes a file too, so that every way can take it. Programs hand over the latter themselves, so nothing is downloaded.
/// </summary>
static class Dragged
{
    const string Descriptions = "FileGroupDescriptorW", Contents = "FileContents";
    const int DescriptionLength = 592, NameAt = 72, NameLength = 520; // FILEDESCRIPTORW
    const int LongestName = 120;
    const string TextMark = "-text"; // at the end of the folder of a dragged text

    static string Folder { get; } = Path.Combine(Path.GetTempPath(), "Dyna", "shared");

    /// <param name="Index">Its number in what is dragged.</param>
    readonly record struct Promised(int Index, string Name, long? Size);

    public static bool HasFiles(IDataObject data) => data.GetDataPresent(DataFormats.FileDrop) || Read(data).Count > 0;

    /// <summary>The text, or null when there is none.</summary>
    public static string? TextOf(IDataObject data)
    {
        try { return data.GetDataPresent(DataFormats.UnicodeText, true) && data.GetData(DataFormats.UnicodeText, true) is string text && !string.IsNullOrWhiteSpace(text) ? text.Trim('\0') : null; }
        catch (Exception e) when (e is COMException or NotSupportedException or OutOfMemoryException) { return null; }
    }

    /// <summary>The text these files were made of, or null when they are ordinary ones.</summary>
    public static string? TextIn(IReadOnlyList<string> files) =>
        files.Count == 1 && Path.GetDirectoryName(files[0]) is { } folder && folder.EndsWith(TextMark) && Path.GetDirectoryName(folder) == Folder && File.Exists(files[0]) ? File.ReadAllText(files[0]) : null;

    /// <summary>Text may be something private, so it isn't left behind.</summary>
    public static void Forget(IReadOnlyList<string> files)
    {
        if (TextIn(files) is null) return;
        try { Directory.Delete(Path.GetDirectoryName(files[0])!, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Clean will
    }

    /// <summary>Their paths. Those of another program are saved first, which only works while they are being dropped. Empty when there are none, or it didn't work.</summary>
    public static string[] Take(IDataObject data)
    {
        if (data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) return files;
        try
        {
            Clean();
            var promised = Read(data);
            var text = promised.Count == 0 ? TextOf(data) : null;
            var folder = Directory.CreateDirectory(Path.Combine(Folder, Guid.NewGuid().ToString("N") + (text is null ? "" : TextMark))).FullName;
            var saved = new List<string>();
            if (text is not null)
            {
                saved.Add(Path.Combine(folder, "Text.txt"));
                File.WriteAllText(saved[0], text);
            }
            foreach (var file in promised)
            {
                var path = Phones.Free(folder, file.Name);
                if (!Save(data, file, path)) return [];
                saved.Add(path);
            }
            return [.. saved];
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or NotSupportedException) { return []; }
    }

    /// <summary>Links are dragged as a file too, which is of no use on a phone.</summary>
    static List<Promised> Read(IDataObject data)
    {
        var found = new List<Promised>();
        try
        {
            if (!data.GetDataPresent(Descriptions) || data.GetData(Descriptions) is not MemoryStream stream) return found;
            var bytes = stream.ToArray();
            int count = bytes.Length < 4 ? 0 : Math.Min(BitConverter.ToInt32(bytes), (bytes.Length - 4) / DescriptionLength);
            for (int i = 0; i < count; i++)
            {
                int at = 4 + i * DescriptionLength, flags = BitConverter.ToInt32(bytes, at);
                bool isFolder = (flags & 0x4 /* has attributes */) != 0 && (BitConverter.ToInt32(bytes, at + 36) & 0x10) != 0;
                var name = NameOf(Encoding.Unicode.GetString(bytes, at + NameAt, NameLength));
                if (isFolder || Path.GetExtension(name).ToLowerInvariant() is ".url" or ".lnk" or ".website") continue;
                long size = ((long)BitConverter.ToUInt32(bytes, at + 64) << 32) | BitConverter.ToUInt32(bytes, at + 68);
                found.Add(new(i, name, (flags & 0x40 /* has a size */) != 0 ? size : null));
            }
        }
        catch (Exception e) when (e is COMException or NotSupportedException) { } // the other program doesn't give it
        return found;
    }

    /// <summary>It may come from a website, so it can't be trusted to be only a name.</summary>
    internal static string NameOf(string text)
    {
        var name = text.Split('\0')[0];
        name = string.Concat(name[(name.LastIndexOfAny(['\\', '/', ':']) + 1)..].Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim(' ', '.');
        if (name.Length == 0) return "Picture";
        var ending = Path.GetExtension(name);
        return name.Length <= LongestName || ending.Length > 10 ? name[..Math.Min(name.Length, LongestName)] : name[..(LongestName - ending.Length)] + ending;
    }

    /// <summary>Windows Presentation Foundation can't ask for one of several, so this does it itself.</summary>
    static bool Save(IDataObject data, Promised file, string path)
    {
        if (data is not System.Runtime.InteropServices.ComTypes.IDataObject source) return false;
        var wanted = new FORMATETC { cfFormat = (short)DataFormats.GetDataFormat(Contents).Id, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = file.Index, tymed = TYMED.TYMED_HGLOBAL | TYMED.TYMED_ISTREAM };
        source.GetData(ref wanted, out var given);
        try
        {
            using var to = File.Create(path);
            if (given.tymed == TYMED.TYMED_HGLOBAL)
            {
                long size = (long)GlobalSize(given.unionmember);
                nint at = GlobalLock(given.unionmember);
                if (at == 0) return false;
                // The memory may be a little larger than the file.
                try { unsafe { using var from = new UnmanagedMemoryStream((byte*)at, Math.Min(size, file.Size ?? size)); from.CopyTo(to); } }
                finally { GlobalUnlock(given.unionmember); }
            }
            else if (given.tymed == TYMED.TYMED_ISTREAM)
            {
                var from = (IStream)Marshal.GetObjectForIUnknown(given.unionmember);
                var buffer = new byte[1 << 16];
                nint read = Marshal.AllocHGlobal(sizeof(int));
                try
                {
                    for (; ; )
                    {
                        from.Read(buffer, buffer.Length, read);
                        int length = Marshal.ReadInt32(read);
                        if (length <= 0) break;
                        to.Write(buffer, 0, length);
                    }
                }
                finally { Marshal.FreeHGlobal(read); }
            }
            return to.Length > 0;
        }
        finally { ReleaseStgMedium(ref given); }
    }

    /// <summary>Those of earlier drops, which have long been sent.</summary>
    internal static void Clean()
    {
        if (!Directory.Exists(Folder)) return;
        foreach (var old in Directory.GetDirectories(Folder).Where(d => DateTime.UtcNow - Directory.GetCreationTimeUtc(d) > TimeSpan.FromHours(1)))
            try { Directory.Delete(old, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the next time
    }

    [DllImport("kernel32")] static extern nint GlobalLock(nint memory);
    [DllImport("kernel32")] static extern bool GlobalUnlock(nint memory);
    [DllImport("kernel32")] static extern nuint GlobalSize(nint memory);
    [DllImport("ole32")] static extern void ReleaseStgMedium(ref STGMEDIUM medium);
}
