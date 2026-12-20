using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Dyna.App;

/// <summary>Guides through adding the extension to Chrome, and notices when that is done.</summary>
public partial class BrowserWindow : CardWindow
{
    const string Page = "chrome://extensions";

    protected override StackPanel Cards => Sections;

    public BrowserWindow()
    {
        InitializeComponent();
        Frameless.Apply(this);
        Motion.Appear(this);
        // At the bottom left, where it covers neither the switch nor the place to drop the folder.
        WindowStartupLocation = WindowStartupLocation.Manual;
        SizeChanged += (_, _) => (Left, Top) = (SystemParameters.WorkArea.Left + 24, SystemParameters.WorkArea.Bottom - ActualHeight - 24);

        Section("In this order");
        Row("1.  Open Chrome's extensions", $"The address is copied. Paste it at the top of Chrome: {Page}", Do("Open Chrome", OpenChrome));
        Row("2.  Switch on Developer mode", "At the top right of that page.");
        Row("3.  Drag the folder onto that page", "The folder is called Browser. Or choose Load unpacked there.", Do("Show folder", ShowFolder));

        BrowserTabs.Found += OnFound;
        Closed += (_, _) => BrowserTabs.Found -= OnFound;
    }

    Button Do(string text, Action click)
    {
        var button = new Button { Content = text, Style = (Style)FindResource("Tinted") };
        AutomationProperties.SetName(button, text);
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Chrome opens no page of its own for other programs, so the address has to be pasted.</summary>
    void OpenChrome()
    {
        try { Clipboard.SetText(Page); }
        catch (ExternalException) { } // in use by another app; it can be read here
        Open(BrowserSetup.Chrome ?? "chrome.exe", "--new-window");
    }

    void ShowFolder() => Open("explorer.exe", $"/select,\"{BrowserSetup.Folder}\"");

    void Open(string program, string arguments)
    {
        try { Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = true })?.Dispose(); }
        catch (Win32Exception e) { State.Text = e.Message; }
    }

    void OnFound() => Dispatcher.BeginInvoke(() =>
    {
        (State.Text, State.Foreground) = ("Connected. Tabs get their own audio islands now.", Brush("Good"));
        (CloseButton.Content, CloseButton.Style) = ("Done", (Style)FindResource("Filled"));
        AutomationProperties.SetName(CloseButton, "Done");
    });

    void OnClose(object sender, RoutedEventArgs e) => Close();
}
