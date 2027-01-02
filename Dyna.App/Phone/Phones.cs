using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Devices.Enumeration;
using Windows.Networking.Sockets;
using Windows.Storage;

namespace Dyna.App.Phone;

/// <summary>In the order they are offered: the first that is there is the one Dyna suggests.</summary>
enum PhoneWay { PhoneLink, LocalSend, Bluetooth, Clipboard /* only for text */ }

/// <param name="Id">The folder for Phone Link, the fingerprint for LocalSend, the device's name for Bluetooth.</param>
sealed record PhoneTarget(PhoneWay Way, string Id, string Name)
{
    public string WayName => Way == PhoneWay.PhoneLink ? "Phone Link" : Way.ToString();
}

/// <summary>A folder on a phone of Phone Link for one type of files.</summary>
/// <param name="What">Pictures, videos, or the endings of files: ".pdf .docx".</param>
/// <param name="Folder">The way from the phone's own folder.</param>
public sealed record PhoneRule(string Phone, string What, string Folder)
{
    public const string Images = "images", Videos = "videos", Others = "";

    internal string[] Endings => What.StartsWith('.') ? What.Split(' ') : [];

    /// <summary>However somebody writes them: "pdf, .DOCX; *.zip". Empty when there is none.</summary>
    internal static string Read(string text) =>
        string.Join(' ', text.ToLowerInvariant().Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries).Select(e => e.TrimStart('*', '.')).Where(e => e.Length > 0 && e.All(char.IsLetterOrDigit)).Select(e => "." + e).Distinct());
}

/// <summary>The phones files can be sent to, and the sending. Nothing of Dyna has to be on the phone.</summary>
static class Phones
{
    /// <summary>Those that were set up. Whether one can be reached is only known when something is sent.</summary>
    public static List<PhoneTarget> Known() =>
    [
        .. LinkedFolders().Select(f => new PhoneTarget(PhoneWay.PhoneLink, f, Path.GetFileName(f))),
        .. Settings.Current.LocalSend.Select(d => new PhoneTarget(PhoneWay.LocalSend, d.Fingerprint, d.Name)),
        .. Devices.All.Where(d => d.Kind == DeviceKind.Phone).Select(d => new PhoneTarget(PhoneWay.Bluetooth, d.Name, d.Name)),
    ];

    /// <summary>Those for text. The clipboard is first, unless it isn't set up and LocalSend could do it.</summary>
    public static List<PhoneTarget> Known(bool text)
    {
        var all = Known();
        if (!text) return all;
        var clipboard = new PhoneTarget(PhoneWay.Clipboard, "", all.FirstOrDefault()?.Name ?? "Your phone");
        return [.. all.Prepend(clipboard).OrderBy(t => t.Way switch { PhoneWay.Clipboard => PassesClipboard ? 0 : 2, PhoneWay.LocalSend => 1, _ => 3 })];
    }

    /// <summary>Windows hands its clipboard on: over the Microsoft account, which SwiftKey on a phone gets, or with Phone Link, which can do it with some phones.</summary>
    public static bool PassesClipboard
    {
        get
        {
            try { if (Windows.ApplicationModel.DataTransfer.Clipboard.IsRoamingEnabled()) return true; }
            catch (COMException) { }
            using var linked = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Mobility");
            return linked?.GetValueNames().Any(n => n.StartsWith("ClipboardEnabledDevices") && linked.GetValue(n) is string { Length: > 0 }) == true;
        }
    }

    /// <summary>Into the clipboard of this PC, from where Windows sends it on. Whether it has arrived can't be told.</summary>
    static void Copy(string text)
    {
        if (!PassesClipboard) throw new IOException("Windows doesn't hand its clipboard to the phone yet. Dyna's settings, under Phone, show how.");
        var data = new System.Windows.DataObject();
        data.SetData(System.Windows.DataFormats.UnicodeText, text);
        // Asks Windows to send this one, also when it doesn't send everything that is copied.
        data.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(1)));
        try { System.Windows.Clipboard.SetDataObject(data, true); }
        catch (ExternalException) { throw new IOException("Another program is using the clipboard. Try again."); }
    }

    static (long At, bool Any) looked = (long.MinValue / 2, false);

    /// <summary>For asking often: looks only every few seconds.</summary>
    public static bool AnyKnown
    {
        get
        {
            long now = Environment.TickCount64;
            if (now - looked.At > 5000) looked = (now, Known().Count > 0 || PassesClipboard);
            return looked.Any;
        }
    }

    /// <param name="progress">From 0 to 1, or null while it can't be told.</param>
    public static Task Send(PhoneTarget to, IReadOnlyList<string> files, Action<double?> progress, CancellationToken stop)
    {
        long all = Math.Max(1, files.Sum(f => new FileInfo(f).Length));
        if (to.Way == PhoneWay.Clipboard)
        {
            try { Copy(Dragged.TextIn(files) ?? throw new IOException("Only text can go to the clipboard.")); }
            catch (IOException e) { return Task.FromException(e); }
            return Task.CompletedTask;
        }
        return to.Way switch
        {
            PhoneWay.PhoneLink => Link(to.Id, files, progress, StateOf, stop),
            PhoneWay.LocalSend => ByLocalSend(to, files, sent => progress((double)sent / all), stop),
            _ => ByBluetooth(to.Name, files, sent => progress((double)sent / all), stop),
        };
    }

    // ---- Phone Link: the phone is a folder, if its user has allowed that in Windows' settings under Mobile devices

    /// <summary>Windows keeps a list of folders that are filled by somebody else. The name of those of phones begins with CrossDevice.</summary>
    static List<string> LinkedFolders()
    {
        const string roots = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SyncRootManager";
        var found = new List<string>();
        using var all = Registry.LocalMachine.OpenSubKey(roots);
        var me = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value;
        foreach (var name in all?.GetSubKeyNames().Where(n => n.StartsWith("CrossDevice")) ?? [])
        {
            using var users = all!.OpenSubKey(name + @"\UserSyncRoots");
            if (users?.GetValue(me) is string folder && DownloadsIn(folder) is not null) found.Add(folder);
        }
        return found;
    }

    internal static string? DownloadsIn(string phone) =>
        new[] { @"storage\Download", @"storage\Downloads", "Download", "Downloads" }.Select(d => Path.Combine(phone, d)).FirstOrDefault(Directory.Exists);

    // ---- Where a file goes on it

    static readonly HashSet<string> pictures = [".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".heic", ".heif", ".avif", ".tif", ".tiff", ".svg", ".dng", ".jfif"],
        films = [".mp4", ".mkv", ".mov", ".avi", ".webm", ".m4v", ".wmv", ".3gp", ".flv", ".mpg", ".mpeg", ".mts", ".m2ts"];

    static string EndingOf(string file) => Path.GetExtension(file).ToLowerInvariant();

    static string KindOf(string file) => pictures.Contains(EndingOf(file)) ? PhoneRule.Images : films.Contains(EndingOf(file)) ? PhoneRule.Videos : PhoneRule.Others;

    /// <summary>The chosen folder for this type, as long as it is there. Otherwise Dyna in the downloads, with pictures and videos in their own inside. It may still have to be made.</summary>
    internal static string? FolderFor(string phone, string what) =>
        Chosen(phone, what) is { } way && Path.Combine(phone, way) is var folder && Directory.Exists(folder) ? folder
        : what == PhoneRule.Others ? DownloadsIn(phone) is { } downloads ? Path.Combine(downloads, "Dyna") : null
        : FolderFor(phone, PhoneRule.Others) is { } others ? Path.Combine(others, what == PhoneRule.Images ? "Images" : "Videos") : null;

    internal static string? Chosen(string phone, string what) =>
        what == PhoneRule.Others ? Settings.Current.PhoneFolders.GetValueOrDefault(phone) : Settings.Current.PhoneRules.Find(r => r.Phone == phone && r.What == what)?.Folder;

    /// <summary>Where this file goes, made if it isn't there yet. Endings that were given a folder come before pictures and videos.</summary>
    internal static string? FolderOn(string phone, string file)
    {
        var own = Settings.Current.PhoneRules.Find(r => r.Phone == phone && r.Endings.Contains(EndingOf(file)) && Directory.Exists(Path.Combine(phone, r.Folder)));
        if (own is not null) return Path.Combine(phone, own.Folder);
        var folder = FolderFor(phone, KindOf(file));
        try { return folder is null ? null : Directory.CreateDirectory(folder).FullName; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return DownloadsIn(phone); } // the phone doesn't let it
    }

    /// <summary>Remembers where files of this type go on that phone. False when the folder isn't on it.</summary>
    internal static bool Choose(string phone, string what, string folder)
    {
        var way = Path.GetRelativePath(phone, folder);
        if (way.StartsWith("..") || Path.IsPathRooted(way)) return false;
        Forget(phone, what);
        var settings = Settings.Current;
        if (what == PhoneRule.Others) settings.PhoneFolders[phone] = way;
        else
        {
            // An ending has one folder, the one that was given last.
            var rule = new PhoneRule(phone, what, way);
            settings.PhoneRules = [.. settings.PhoneRules.Select(r => r.Phone == phone && r.Endings.Length > 0 ? r with { What = string.Join(' ', r.Endings.Except(rule.Endings)) } : r).Where(r => r.What.Length > 0), rule];
        }
        return true;
    }

    internal static void Forget(string phone, string what)
    {
        if (what == PhoneRule.Others) Settings.Current.PhoneFolders.Remove(phone);
        else Settings.Current.PhoneRules = [.. Settings.Current.PhoneRules.Where(r => r.Phone != phone || r.What != what)];
    }

    /// <summary>System.StorageProviderState of a file.</summary>
    const int InSync = 2, Error = 7;

    static async Task<int?> StateOf(string path)
    {
        const string state = "System.StorageProviderState";
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            return Convert.ToInt32((await file.Properties.RetrievePropertiesAsync([state]))[state]);
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or InvalidCastException) { return null; } // just being replaced
    }

    /// <summary>Copying is done in a moment. Then Windows sends it, and only its state tells when the phone has it.</summary>
    internal static async Task Link(string phone, IReadOnlyList<string> files, Action<double?> progress, Func<string, Task<int?>> stateOf, CancellationToken stop, int patience = 30)
    {
        progress(null);
        var copies = new List<(string Path, long Length)>();
        foreach (var file in files)
        {
            var copy = await Task.Run(() =>
            {
                var free = Free(FolderOn(phone, file) ?? throw new IOException("The phone's folder isn't there."), Path.GetFileName(file));
                File.Copy(file, free);
                return free;
            }, stop);
            copies.Add((copy, new FileInfo(file).Length));
        }
        // Measured: about 4 MB a second. Waits as long as it would take at a tenth of that, and a while longer.
        double all = Math.Max(1, copies.Sum(c => c.Length));
        long until = Environment.TickCount64 + patience * 1000 + copies.Sum(c => c.Length) / 400;
        while (copies.Count > 0)
        {
            await Task.Delay(Math.Min(300, patience * 100), stop);
            for (int i = copies.Count - 1; i >= 0; i--)
                switch (await stateOf(copies[i].Path))
                {
                    case InSync:
                        copies.RemoveAt(i);
                        if (files.Count > 1) progress(1 - (double)copies.Sum(c => c.Length) / all); // of one file it can't be told
                        break;
                    case Error: throw new IOException("Phone Link could not send it.");
                }
            if (copies.Count > 0 && Environment.TickCount64 > until) throw new IOException("Phone Link isn't sending. It may follow when the phone is connected again.");
        }
    }

    internal static string Free(string folder, string name)
    {
        var path = Path.Combine(folder, name);
        for (int i = 1; File.Exists(path) || Directory.Exists(path); i++)
            path = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}");
        return path;
    }

    // ---- LocalSend

    static async Task ByLocalSend(PhoneTarget to, IReadOnlyList<string> files, Action<long> sent, CancellationToken stop)
    {
        var known = Settings.Current.LocalSend.First(d => d.Fingerprint == to.Id);
        var there = await LocalSend.Ask(known.Address, stop);
        if (there?.Fingerprint != known.Fingerprint)
        {
            // The network may have given it another address.
            there = (await LocalSend.Search(stop)).Find(d => d.Fingerprint == known.Fingerprint) ?? throw new IOException("LocalSend isn't open on the phone, or it is in another network.");
            Settings.Current.LocalSend = [.. Settings.Current.LocalSend.Select(d => d.Fingerprint == there.Fingerprint ? there : d)];
            Settings.Current.Save();
        }
        await LocalSend.Send(there, files, sent, stop, Dragged.TextIn(files));
    }

    // ---- Bluetooth

    static async Task ByBluetooth(string name, IReadOnlyList<string> files, Action<long> sent, CancellationToken stop)
    {
        try
        {
            foreach (var entry in (await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true))).Where(d => d.Name == name))
            {
                using var phone = await BluetoothDevice.FromIdAsync(entry.Id);
                if (phone is null || (await phone.GetRfcommServicesForIdAsync(RfcommServiceId.ObexObjectPush, BluetoothCacheMode.Uncached)).Services.FirstOrDefault() is not { } service) continue;
                using var socket = new StreamSocket();
                await socket.ConnectAsync(service.ConnectionHostName, service.ConnectionServiceName, SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication);
                await using var both = new Duplex(socket.InputStream.AsStreamForRead(0), socket.OutputStream.AsStreamForWrite(0));
                await ObexPush.Send(both, files.Select(f => (Path.GetFileName(f), new FileInfo(f).Length, (Func<Stream>)(() => File.OpenRead(f)))), sent, stop);
                return;
            }
        }
        catch (Exception e) when (e is COMException or EndOfStreamException) { throw new IOException("The Bluetooth connection was lost."); }
        throw new IOException("The phone can't be reached. Is its Bluetooth on?");
    }

    /// <summary>One stream for both directions.</summary>
    sealed class Duplex(Stream from, Stream to) : Stream
    {
        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => from.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken stop = default) => from.ReadAsync(buffer, stop);
        public override void Write(byte[] buffer, int offset, int count) => to.Write(buffer, offset, count);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken stop = default) => to.WriteAsync(buffer, stop);
        public override void Flush() => to.Flush();
        public override Task FlushAsync(CancellationToken stop) => to.FlushAsync(stop);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
