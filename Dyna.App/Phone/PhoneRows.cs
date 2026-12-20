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
        Row("Send files by dragging", "Drag files in Explorer or any other file manager, a picture in a browser, or selected text, and an island comes to drop them on. No app of Dyna is needed on the phone. With more than one way, the others help out when one doesn't work.",
            Switch("Send files by dragging", Settings.Current.SendToPhone, on => Settings.Current.SendToPhone = on));
        card.Children.Add(rows);

        IReadOnlyList<LocalSendDevice> found = [];
        bool searching = false;
        var typed = ""; // the endings for a new folder; the rows are made anew now and then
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
                Row("Phone Link", $"{Names(linked)}. Over Wi-Fi, sorted into folders by type. With LocalSend and Bluetooth, the phone decides.", Ready());
                if (this is SettingsWindow)
                    foreach (var phone in linked) Folders(phone, linked.Count > 1 ? $" on {phone.Name}" : "");
            }

            else Row("Phone Link", "The easiest way. In Windows' settings, add your phone under Mobile devices, and switch on Show mobile device in File Explorer. The phone needs Microsoft's Link to Windows.", Do("Set up", "Set up Phone Link", () => Open("ms-settings:mobile-devices")));

            var search = Do(searching ? "Looking…" : "Find", "Find LocalSend devices", Search);
            search.IsEnabled = !searching;
            Row("LocalSend", searched ?? "Fast, over Wi-Fi. Open the free LocalSend app on the phone, also each time you send.", search);
            foreach (var device in Settings.Current.LocalSend)
                Row(device.Name, "Added. It has to be open on the phone.", Do("Remove", $"Remove {device.Name}", () => Change([.. Settings.Current.LocalSend.Where(d => d != device)])));
            foreach (var device in found.Where(f => !Settings.Current.LocalSend.Any(d => d.Fingerprint == f.Fingerprint)))
                Row(device.Name, "Found in your network.", Do("Use", $"Use {device.Name}", () => Change([.. Settings.Current.LocalSend, device])));

            Row("Clipboard", Phones.PassesClipboard ? "For text: what you drop on Copy to phone goes to the phone's clipboard. Windows sends it on."
                : "For text. In Windows' settings, switch on Sync across your devices; with Manually sync, only what you drop goes out. On the phone, use the Microsoft SwiftKey keyboard with clipboard sync and the same Microsoft account. It goes through Microsoft's servers.",
                Phones.PassesClipboard ? Ready() : Do("Set up", "Set up the clipboard", () => Open("ms-settings:clipboard")));

            var paired = known.Where(t => t.Way == PhoneWay.Bluetooth).ToList();
            Row("Bluetooth", paired.Count > 0 ? $"{Names(paired)}. Slow, for small files. Its Bluetooth has to be on." : "Slow, for small files, but works without Wi-Fi. The phone has to be paired with this PC.",
                paired.Count > 0 ? Ready() : Do("Pair", "Pair a phone", () => Open("ms-settings:bluetooth")));
            card = outer;
        }

        // Which files go where.
        void Folders(PhoneTarget phone, string on)
        {
            Kind(PhoneRule.Images, "Images");
            Kind(PhoneRule.Videos, "Videos");
            Kind(PhoneRule.Others, "Other files");
            foreach (var rule in Settings.Current.PhoneRules.Where(r => r.Phone == phone.Id && r.Endings.Length > 0).ToList())
            {
                bool there = System.IO.Directory.Exists(System.IO.Path.Combine(phone.Id, rule.Folder));
                Row(string.Join(", ", rule.Endings) + on, there ? Way(phone, System.IO.Path.Combine(phone.Id, rule.Folder)) : "This folder is gone, so they go where the others go.",
                    Quiet("Remove", $"Remove the folder for {rule.What}", () => Forget(rule.What)), Do("Choose", $"Choose the folder for {rule.What}", () => ChooseFolder(phone, rule.What)));
            }
            var field = new TextBox { Style = (Style)FindResource("Field"), Text = typed, Width = 130 };
            AutomationProperties.SetName(field, "Endings of files, such as pdf, docx");
            field.TextChanged += (_, _) => typed = field.Text;
            var add = Do("Choose folder", "Choose a folder for these endings", Add);
            add.Margin = new(8, 0, 0, 0);
            field.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Add(); };
            Row($"A folder for certain files{on}", "Type their endings, such as pdf, docx.", field, add);

            void Add()
            {
                var endings = PhoneRule.Read(typed);
                if (endings.Length == 0) { field.Focus(); return; }
                typed = "";
                ChooseFolder(phone, endings);
            }

            void Kind(string what, string name)
            {
                var controls = new List<FrameworkElement> { Do("Choose", $"Choose the folder for {name}{on}", () => ChooseFolder(phone, what)) };
                if (Phones.Chosen(phone.Id, what) is not null) controls.Insert(0, Quiet("Default", $"Use the default folder for {name}{on}", () => Forget(what)));
                Row(name + on, Phones.FolderFor(phone.Id, what) is { } folder ? Way(phone, folder) : null, [.. controls]);
            }

            void Forget(string what)
            {
                Phones.Forget(phone.Id, what);
                Changed();
                Show();
            }

            Button Quiet(string text, string label, Action click)
            {
                var button = Do(text, label, click);
                (button.Style, button.Margin) = ((Style)FindResource("Plain"), new(0, 0, 4, 0));
                return button;
            }
        }

        // As on the phone, without the folder that holds its storage.
        static string Way(PhoneTarget phone, string folder) => string.Join(" › ", System.IO.Path.GetRelativePath(phone.Id, folder).Split('\\').SkipWhile(f => f == "storage"));

        static string Names(IEnumerable<PhoneTarget> targets) => string.Join(", ", targets.Select(t => t.Name).Distinct());

        TextBlock Ready() => new() { Text = "Ready", Foreground = Brush("Accent") };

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

        void ChooseFolder(PhoneTarget phone, string what)
        {
            var now = Phones.FolderFor(phone.Id, what.StartsWith('.') ? PhoneRule.Others : what);
            var picker = new Microsoft.Win32.OpenFolderDialog { Title = $"Where {(what.Length > 0 ? what : "other files")} go on {phone.Name}", InitialDirectory = System.IO.Directory.Exists(now) ? now : Phones.DownloadsIn(phone.Id) ?? phone.Id };
            if (picker.ShowDialog(this) != true) return;
            if (!Phones.Choose(phone.Id, what, picker.FolderName))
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
