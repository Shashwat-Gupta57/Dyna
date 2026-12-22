using System.Windows;
using System.Windows.Controls;

namespace Dyna.App;

/// <summary>Asks once, after the update that brought it, whether Dyna should keep WhatsApp Web running. New users are asked in the setup.</summary>
public partial class WhatsAppAsk : CardWindow
{
    protected override StackPanel Cards => Sections;

    public WhatsAppAsk()
    {
        InitializeComponent();
        Why.Text = WebWhatsApp.Explanation;
        Frameless.Apply(this);
        Motion.Appear(this);
        Section("What it means");
        Row("Calls and notifications at all times", "Also while your browser is closed. You sign in once, with the QR code, on your phone.");
        Row("Making calls from Dyna", "Calling back from the recent calls needs WhatsApp Web. The WhatsApp app for Windows can only receive calls in Dyna.");
        Row("Memory", "It takes about 400 MB all the time. Settings > WhatsApp shows how much, and switches it off.");
    }

    void OnYes(object sender, RoutedEventArgs e) => Answer(true);

    void OnNo(object sender, RoutedEventArgs e) => Answer(false);

    void Answer(bool keep)
    {
        (Settings.Current.WhatsAppBackground, Settings.Current.WhatsAppAsked) = (keep, true);
        Settings.Current.Save();
        Close();
    }
}
