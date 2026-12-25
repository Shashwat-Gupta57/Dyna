using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Dyna.Setup;

/// <summary>
/// The Dyna.exe people download, and the one every older version updates to. Unpacks Dyna and its .NET next to each other and starts Dyna,
/// which does the rest: it offers the setup, or takes the place of the installed version. Installs nothing itself.
/// </summary>
static class Program
{
    /// <summary>An installed Dyna clears it ten seconds after each start, and the uninstaller too.</summary>
    static readonly string Updates = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dyna", "update");

    [STAThread]
    static int Main(string[] args)
    {
        // Of its own for every version, because Dyna may still run from an older one.
        var to = Path.Combine(Updates, Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
        // An update comes from a running Dyna, so nobody waits for it.
        bool quiet = Application.StartupPath.StartsWith(Updates, StringComparison.OrdinalIgnoreCase);
        try
        {
            using (var one = new Mutex(false, @"Local\Dyna.Unpack")) // opened twice
            {
                try { one.WaitOne(); }
                catch (AbandonedMutexException) { } // it is ours now; what the other left half done is done again
                var work = Task.Run(() =>
                {
                    Unpack(to);
                    using var dyna = Process.Start(new ProcessStartInfo(Path.Combine(to, "Dyna.exe"), string.Join(" ", args.Select(a => $"\"{a}\""))) { UseShellExecute = false })!;
                    try { if (!quiet) dyna.WaitForInputIdle(5000); } // so that its window follows this one without a gap
                    catch (InvalidOperationException) { } // it only woke the one that runs, and has ended
                });
                if (!quiet && !work.Wait(300)) ShowUntil(work);
                work.GetAwaiter().GetResult();
                one.ReleaseMutex();
            }
            return 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show($"Dyna could not be unpacked: {e.Message}\n\nNothing was changed. It needs about 500 MB of free space for a moment.", "Dyna", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    /// <summary>Leaves what is already there, so that Dyna may be running from it.</summary>
    static void Unpack(string to)
    {
        using var zip = new ZipArchive(Assembly.GetExecutingAssembly().GetManifestResourceStream("Dyna.zip")!, ZipArchiveMode.Read);
        foreach (var entry in zip.Entries.Where(e => e.Name != ""))
        {
            var file = new FileInfo(Path.Combine(to, entry.FullName));
            if (file.Exists && file.Length == entry.Length && Math.Abs((file.LastWriteTime - entry.LastWriteTime.DateTime).TotalSeconds) < 3) continue;
            file.Directory!.Create();
            // Its time is set last, so a file that was interrupted is written again.
            entry.ExtractToFile(file.FullName, overwrite: true);
        }
    }

    static void ShowUntil(Task work)
    {
        Application.EnableVisualStyles();
        using var window = new Form
        {
            Text = "Dyna", FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.CenterScreen, AutoScaleMode = AutoScaleMode.Dpi, AutoScaleDimensions = new SizeF(96, 96),
            ClientSize = new Size(300, 84), BackColor = Color.FromArgb(0x0B, 0x0B, 0x0C), Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath),
        };
        window.Controls.Add(new Label { Text = "Dyna is getting ready…", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.White, Font = new Font("Segoe UI", 11) });
        int round = 2; // with an edge, as Windows draws it
        DwmSetWindowAttribute(window.Handle, 33, ref round, sizeof(int));
        window.Shown += async (_, _) =>
        {
            await Task.WhenAny(work); // its failure is told by Main
            window.Close();
        };
        window.FormClosing += (_, e) => e.Cancel = !work.IsCompleted;
        Application.Run(window);
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int what, ref int value, int size);
}
