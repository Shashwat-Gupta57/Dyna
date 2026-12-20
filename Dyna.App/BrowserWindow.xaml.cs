using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Dyna.App;

/// <summary>Guides through adding the extension to a browser of the Chromium family, and notices when that is done.</summary>
public partial class BrowserWindow : CardWindow
{
    const string Address = "chrome://extensions"; // the same in all of them
    readonly InstalledBrowser browser;

    protected override StackPanel Cards => Sections;

    internal BrowserWindow(InstalledBrowser browser)
    {
        this.browser = browser;
        InitializeComponent();
        Heading.Text = $"One last step in {browser.Name}";
        Why.Text = $"It gives every tab that plays something its own audio island. {browser.Name} lets only you add an extension, no setup can do it for you.";
        State.Text = $"Waiting for {browser.Name}…";
        Frameless.Apply(this);
        Motion.Appear(this);
        // At the bottom left, where it covers neither the switch nor the place to drop the folder.
        WindowStartupLocation = WindowStartupLocation.Manual;
        SizeChanged += (_, _) => (Left, Top) = (SystemParameters.WorkArea.Left + 24, SystemParameters.WorkArea.Bottom - ActualHeight - 24);

        Section("In this order");
        Row("1.  Open its extensions", $"The address is copied. Paste it at the top of {browser.Name}: {Address}", Do("Open", OpenBrowser));
        Row("2.  Switch on Developer mode", "On that page, at the top right or on the left side.");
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

    /// <summary>Browsers open none of their own pages for other programs, so the address has to be pasted.</summary>
    void OpenBrowser()
    {
        try { Clipboard.SetText(Address); }
        catch (ExternalException) { } // in use by another app; it can be read here
        Open(browser.Exe, "--new-window");
    }

    void ShowFolder() => Open("explorer.exe", $"/select,\"{BrowserSetup.Folder}\"");

    void Open(string program, string arguments)
    {
        try { Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = true })?.Dispose(); }
        catch (Win32Exception e) { State.Text = e.Message; }
    }

    void OnFound(string exe) => Dispatcher.BeginInvoke(() =>
    {
        if (!exe.Equals(browser.Exe, StringComparison.OrdinalIgnoreCase)) return;
        (State.Text, State.Foreground) = ("Connected. Tabs get their own audio islands now.", Brush("Accent"));
        (CloseButton.Content, CloseButton.Style) = ("Done", (Style)FindResource("Filled"));
        AutomationProperties.SetName(CloseButton, "Done");
    });

    void OnClose(object sender, RoutedEventArgs e) => Close();
}
