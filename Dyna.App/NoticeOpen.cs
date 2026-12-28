using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;

namespace Dyna.App;

/// <summary>
/// Does what a click on a notification does, when Windows' box for it has gone already: Windows keeps what each one opens,
/// and each app has told Windows whom to call for it. Where that isn't known, the app is opened.
/// </summary>
static class NoticeOpen
{
    const string AppsFolder = @"shell:AppsFolder\";

    /// <param name="orApp">Where that isn't known. Not for a browser whose tab is shown anyway: it would open another window.</param>
    /// <returns>False when not even the app could be opened.</returns>
    public static bool Open(string app, uint id, bool orApp = true)
    {
        if (app.Length == 0) return false;
        AllowSetForegroundWindow(-1 /* anyone: the app has to come to the front, and the user has just clicked */);
        var (launch, isAddress) = Describe(id) is { } description ? Read(description) ?? default : default;
        if (launch is { Length: > 0 })
        {
            if (isAddress) return Start(launch);
            if (CallbackOf(app) is { } callback && Call(callback, app, launch)) return true;
        }
        return orApp && (app.Contains('!') && Activate(app, launch ?? "") || Start(AppsFolder + app));
    }

    /// <summary>An address such as ms-settings:… is opened by whatever Windows opens it with, but never a file.</summary>
    static bool Start(string what)
    {
        if (!what.StartsWith(AppsFolder) && !IsAddress(what)) return false;
        try { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true })?.Dispose(); return true; }
        catch (Exception e) when (e is Win32Exception or FileNotFoundException) { return false; }
    }

    internal static bool IsAddress(string text) => Uri.TryCreate(text, UriKind.Absolute, out var address) && address is { IsFile: false, IsUnc: false };

    /// <summary>What a notification opens, from its description.</summary>
    internal static (string Launch, bool IsAddress)? Read(string description)
    {
        try
        {
            var xml = new XmlDocument();
            xml.LoadXml(description);
            var toast = xml.DocumentElement;
            return (toast.GetAttribute("launch"), toast.GetAttribute("activationType").Equals("protocol", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception e) when (e is COMException or ArgumentException or NullReferenceException) { return null; }
    }

    /// <summary>From the file in which Windows keeps those of its notification center. Not documented by Microsoft, so it may be gone one day; only single ones are read: one that was clicked, and new ones to see whether they are calls.</summary>
    internal static string? Describe(uint id)
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Notifications\wpndatabase.db");
        nint database = 0, query = 0;
        try
        {
            if (sqlite3_open_v2(Encoding.UTF8.GetBytes(file + '\0'), out database, 1 /* read only */, 0) != 0) return null;
            sqlite3_busy_timeout(database, 500);
            if (sqlite3_prepare_v2(database, Encoding.UTF8.GetBytes($"SELECT Payload FROM Notification WHERE Id = {id}\0"), -1, out query, 0) != 0 || sqlite3_step(query) != 100 /* a row */) return null;
            var bytes = new byte[sqlite3_column_bytes(query, 0)];
            if (bytes.Length == 0) return null;
            Marshal.Copy(sqlite3_column_blob(query, 0), bytes, 0, bytes.Length);
            return Encoding.UTF8.GetString(bytes);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return null; }
        finally
        {
            if (query != 0) sqlite3_finalize(query);
            if (database != 0) sqlite3_close(database);
        }
    }

    /// <summary>The class an app has registered for clicks: in the registry, with its link in the Start menu, or in its package.</summary>
    internal static Guid? CallbackOf(string app)
    {
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
            using (var key = root.OpenSubKey(@"Software\Classes\AppUserModelId\" + app))
                if (Guid.TryParse(key?.GetValue("CustomActivator") as string, out var registered)) return registered;
        return app.Split('!') is [var family, var name] ? InPackage(family, name) : InStartMenu(app);
    }

    static Guid? InStartMenu(string app)
    {
        var appId = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");
        PropertyKey id = new(appId, 5), activator = new(appId, 26);
        var kind = typeof(IShellItem2).GUID;
        foreach (var folder in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms })
            foreach (var link in Directory.EnumerateFiles(Environment.GetFolderPath(folder), "*.lnk", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
            {
                if (SHCreateItemFromParsingName(link, 0, ref kind, out var item) != 0 || ((IShellItem2)item).GetString(ref id, out nint text) != 0) continue;
                var name = Marshal.PtrToStringUni(text);
                Marshal.FreeCoTaskMem(text);
                if (name == app) return ((IShellItem2)item).GetCLSID(ref activator, out var linked) == 0 && linked != Guid.Empty ? linked : null;
            }
        return null;
    }

    static Guid? InPackage(string family, string app)
    {
        try
        {
            if (new Windows.Management.Deployment.PackageManager().FindPackagesForUser("", family).FirstOrDefault()?.InstalledPath is not { } folder) return null;
            var manifest = XDocument.Load(Path.Combine(folder, "AppxManifest.xml"));
            var activation = manifest.Descendants().Where(e => e.Name.LocalName == "Application" && (string?)e.Attribute("Id") == app).Descendants().FirstOrDefault(e => e.Name.LocalName == "ToastNotificationActivation");
            return Guid.TryParse((string?)activation?.Attribute("ToastActivatorCLSID"), out var found) ? found : null;
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or System.Xml.XmlException) { return null; }
    }

    static bool Call(Guid callback, string app, string launch)
    {
        var kind = typeof(ICallback).GUID;
        if (CoCreateInstance(ref callback, 0, 4 /* in its own process, which is started if need be */, ref kind, out var created) != 0) return false;
        CoAllowSetForegroundWindow(created, 0);
        try { return ((ICallback)created).Activate(app, launch, 0, 0) == 0; }
        catch (Exception e) when (e is COMException or InvalidCastException) { return false; } // it has just ended
    }

    static bool Activate(string app, string launch)
    {
        try { return ((IActivationManager)Activator.CreateInstance(Type.GetTypeFromCLSID(new("45BA127D-10A8-46EA-8AB7-56EA9078943C"))!)!).ActivateApplication(app, launch, 0, out _) == 0; }
        catch (Exception e) when (e is COMException or InvalidCastException) { return false; }
    }

    [ComImport, Guid("53E31837-6600-4A81-9395-75CFFE746F94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ICallback
    {
        [PreserveSig] int Activate([MarshalAs(UnmanagedType.LPWStr)] string app, [MarshalAs(UnmanagedType.LPWStr)] string launch, nint typed, uint count);
    }

    [ComImport, Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivationManager
    {
        [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string app, [MarshalAs(UnmanagedType.LPWStr)] string launch, int options, out uint process);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    readonly struct PropertyKey(Guid format, int id) { readonly Guid format = format; readonly int id = id; }

    /// <summary>Only two are used. The others are there because the order counts.</summary>
    [ComImport, Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem2
    {
        void BindToHandler(); void GetParent(); void GetDisplayName(); void GetAttributes(); void Compare();
        void GetPropertyStore(); void GetPropertyStoreWithCreateObject(); void GetPropertyStoreForKeys(); void GetPropertyDescriptionList(); void Update(); void GetProperty();
        [PreserveSig] int GetCLSID(ref PropertyKey key, out Guid value);
        void GetFileTime(); void GetInt32();
        [PreserveSig] int GetString(ref PropertyKey key, out nint value);
    }

    [DllImport("user32")] static extern bool AllowSetForegroundWindow(int process);
    [DllImport("ole32")] static extern int CoAllowSetForegroundWindow([MarshalAs(UnmanagedType.IUnknown)] object to, nint reserved);
    [DllImport("ole32")] static extern int CoCreateInstance(ref Guid type, nint outer, int where, ref Guid kind, [MarshalAs(UnmanagedType.IUnknown)] out object created);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string name, nint context, ref Guid kind, [MarshalAs(UnmanagedType.IUnknown)] out object item);
    [DllImport("winsqlite3")] static extern int sqlite3_open_v2(byte[] file, out nint database, int flags, nint vfs);
    [DllImport("winsqlite3")] static extern int sqlite3_busy_timeout(nint database, int milliseconds);
    [DllImport("winsqlite3")] static extern int sqlite3_prepare_v2(nint database, byte[] sql, int length, out nint query, nint tail);
    [DllImport("winsqlite3")] static extern int sqlite3_step(nint query);
    [DllImport("winsqlite3")] static extern nint sqlite3_column_blob(nint query, int column);
    [DllImport("winsqlite3")] static extern int sqlite3_column_bytes(nint query, int column);
    [DllImport("winsqlite3")] static extern int sqlite3_finalize(nint query);
    [DllImport("winsqlite3")] static extern int sqlite3_close(nint database);
}
