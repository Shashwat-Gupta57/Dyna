using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using Dyna.Extensions;

namespace Dyna.App;

/// <summary>Installs Dyna's helper service, for brands that let only administrators switch the system mode.</summary>
static class PowerSetup
{
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dyna", "power");

    /// <summary>An extension for this PC is waiting for it.</summary>
    public static bool IsWanted(Extension e) => e.WhyNot == Reason.NotAllowed;

    /// <summary>Windows asks the user. Returns what went wrong, or null.</summary>
    public static async Task<string?> Install()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var exe = Path.Combine(Folder, "DynaPower.exe");
            using (var from = Assembly.GetExecutingAssembly().GetManifestResourceStream("DynaPower.exe")!)
            using (var to = File.Create(exe)) from.CopyTo(to);
            using var setup = Process.Start(new ProcessStartInfo(exe, "/install") { UseShellExecute = true, Verb = "runas" })!;
            await setup.WaitForExitAsync();
            ExtensionList.Recheck();
            return setup.ExitCode switch
            {
                0 => null,
                4 => "This model isn't known yet, so Windows' power modes stay.",
                _ => "The helper could not be installed.",
            };
        }
        catch (Win32Exception e) { return e.NativeErrorCode == 1223 ? "You didn't allow it." : e.Message; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
        finally
        {
            try { Directory.Delete(Folder, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the next time
        }
    }
}
