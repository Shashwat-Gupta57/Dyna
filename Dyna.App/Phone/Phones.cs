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
enum PhoneWay { PhoneLink, LocalSend, Bluetooth }

/// <param name="Id">The folder for Phone Link, the fingerprint for LocalSend, the device's name for Bluetooth.</param>
sealed record PhoneTarget(PhoneWay Way, string Id, string Name)
{
    public string WayName => Way == PhoneWay.PhoneLink ? "Phone Link" : Way.ToString();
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

    static (long At, bool Any) looked = (long.MinValue / 2, false);

    /// <summary>For asking often: looks only every few seconds.</summary>
    public static bool AnyKnown
    {
        get
        {
            long now = Environment.TickCount64;
            if (now - looked.At > 5000) looked = (now, Known().Count > 0);
            return looked.Any;
        }
    }

    /// <param name="progress">From 0 to 1, or null while it can't be told.</param>
    public static Task Send(PhoneTarget to, IReadOnlyList<string> files, Action<double?> progress, CancellationToken stop)
    {
        long all = Math.Max(1, files.Sum(f => new FileInfo(f).Length));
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

    /// <summary>The chosen one, as long as it is there, or else the downloads.</summary>
    internal static string? FolderOn(string phone) =>
        Settings.Current.PhoneFolders.TryGetValue(phone, out var chosen) && Path.Combine(phone, chosen) is var folder && Directory.Exists(folder) ? folder : DownloadsIn(phone);

    /// <summary>Remembers where files go on that phone. False when the folder isn't on it.</summary>
    internal static bool Choose(string phone, string folder)
    {
        var way = Path.GetRelativePath(phone, folder);
        if (way.StartsWith("..") || Path.IsPathRooted(way)) return false;
        Settings.Current.PhoneFolders[phone] = way;
        return true;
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
        var folder = FolderOn(phone) ?? throw new IOException("The phone's folder isn't there.");
        progress(null);
        var copies = new List<(string Path, long Length)>();
        foreach (var file in files)
        {
            var copy = Free(folder, Path.GetFileName(file));
            await Task.Run(() => File.Copy(file, copy), stop);
            copies.Add((copy, new FileInfo(file).Length));
        }
        // Measured: about 4 MB a second. Waits as long as it would take at a tenth of that, and a while longer.
        long until = Environment.TickCount64 + patience * 1000 + copies.Sum(c => c.Length) / 400;
        while (copies.Count > 0)
        {
            await Task.Delay(Math.Min(300, patience * 100), stop);
            for (int i = copies.Count - 1; i >= 0; i--)
                switch (await stateOf(copies[i].Path))
                {
                    case InSync: copies.RemoveAt(i); break;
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
        await LocalSend.Send(there, files, sent, stop);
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
