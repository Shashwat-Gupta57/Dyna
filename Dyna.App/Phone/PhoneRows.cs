using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Dyna.App.Phone;

namespace Dyna.App;

// The card about the phone, the same in the setup and in the settings.
public abstract partial class CardWindow
{
    /// <summary>The ways to the phone: which are ready, and how the others are set up.</summary>
    protected void PhoneCard()
    {
        Section("Your phone");
        var rows = new StackPanel();
        Row("Send files by dragging", "Drag files in Explorer or any other file manager, and an island comes down to drop them on. No app of Dyna is needed on the phone. With more than one way, the others help out when one doesn't work.",
            Switch("Send files by dragging", Settings.Current.SendToPhone, on => Settings.Current.SendToPhone = on));
        card.Children.Add(rows);

        IReadOnlyList<LocalSendDevice> found = [];
        bool searching = false;
        string? searched = null;
        Show();
        Activated += Again; // back from Windows' settings
        Devices.Changed += Show;
        Closed += (_, _) => Devices.Changed -= Show;

        void Again(object? sender, EventArgs e) => Show();

        void Show()
        {
            var outer = card;
            card = rows;
            card.Children.Clear();
            var known = Phones.Known();

            var linked = known.Where(t => t.Way == PhoneWay.PhoneLink).ToList();
            if (linked.Count > 0) 
            {
                Row("Phone Link", $"{Names(linked)}. Over Wi-Fi.", Ready());
                foreach (var phone in linked)
                {
                    var folder = Phones.FolderOn(phone.Id)!;
                    var controls = new List<FrameworkElement> { Do("Choose", $"Choose the folder on {phone.Name}", () => ChooseFolder(phone)) };
                    if (Settings.Current.PhoneFolders.ContainsKey(phone.Id))
                    {
                        var back = Do("Downloads", $"Use the downloads of {phone.Name} again", () => { Settings.Current.PhoneFolders.Remove(phone.Id); Changed(); Show(); });
                        (back.Style, back.Margin) = ((Style)FindResource("Plain"), new(0, 0, 4, 0));
                        controls.Insert(0, back);
                    }
                    // The way on the phone, without the folder that holds its storage.
                    var way = System.IO.Path.GetRelativePath(phone.Id, folder).Split('\\').SkipWhile(f => f == "storage");
                    Row(linked.Count > 1 ? $"Folder on {phone.Name}" : "Folder on the phone", $"{string.Join(" › ", way)}. With LocalSend and Bluetooth, the phone decides.", [.. controls]);
                }
            }

            else Row("Phone Link", "The easiest way. In Windows' settings, add your phone under Mobile devices, and switch on Show mobile device in File Explorer. The phone needs Microsoft's Link to Windows.", Do("Set up", "Set up Phone Link", () => Open("ms-settings:mobile-devices")));

            var search = Do(searching ? "Looking…" : "Find", "Find LocalSend devices", Search);
            search.IsEnabled = !searching;
            Row("LocalSend", searched ?? "Fast, over Wi-Fi. Open the free LocalSend app on the phone, also each time you send.", search);
            foreach (var device in Settings.Current.LocalSend)
                Row(device.Name, "Added. It has to be open on the phone.", Do("Remove", $"Remove {device.Name}", () => Change([.. Settings.Current.LocalSend.Where(d => d != device)])));
            foreach (var device in found.Where(f => !Settings.Current.LocalSend.Any(d => d.Fingerprint == f.Fingerprint)))
                Row(device.Name, "Found in your network.", Do("Use", $"Use {device.Name}", () => Change([.. Settings.Current.LocalSend, device])));

            var paired = known.Where(t => t.Way == PhoneWay.Bluetooth).ToList();
            Row("Bluetooth", paired.Count > 0 ? $"{Names(paired)}. Slow, for small files. Its Bluetooth has to be on." : "Slow, for small files, but works without Wi-Fi. The phone has to be paired with this PC.",
                paired.Count > 0 ? Ready() : Do("Pair", "Pair a phone", () => Open("ms-settings:bluetooth")));
            card = outer;
        }

        static string Names(IEnumerable<PhoneTarget> targets) => string.Join(", ", targets.Select(t => t.Name).Distinct());

        TextBlock Ready() => new() { Text = "Ready", Foreground = Brush("Good") };

        Button Do(string text, string name, Action click)
        {
            var button = new Button { Content = text, Style = (Style)FindResource("Tinted") };
            AutomationProperties.SetName(button, name);
            button.Click += (_, _) => click();
            return button;
        }

        void Change(List<LocalSendDevice> devices)
        {
            Settings.Current.LocalSend = devices;
            Changed();
            Show();
        }

        void ChooseFolder(PhoneTarget phone)
        {
            var picker = new Microsoft.Win32.OpenFolderDialog { Title = $"Where files go on {phone.Name}", InitialDirectory = Phones.FolderOn(phone.Id) ?? phone.Id };
            if (picker.ShowDialog(this) != true) return;
            if (!Phones.Choose(phone.Id, picker.FolderName))
            {
                MessageBox.Show(this, $"This folder isn't on {phone.Name}.", "Dyna", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            Changed();
            Show();
        }

        async void Search()
        {
            (searching, searched) = (true, "Looking for LocalSend in your network…");
            Show();
            found = await LocalSend.Search(CancellationToken.None);
            searching = false;
            searched = found.Count == 0 ? "Nothing was found. Is LocalSend open on the phone, and is it in the same Wi-Fi?" : null;
            Show();
        }

        static void Open(string settings)
        {
            try { Process.Start(new ProcessStartInfo(settings) { UseShellExecute = true })?.Dispose(); }
            catch (Win32Exception) { }
        }
    }
}
