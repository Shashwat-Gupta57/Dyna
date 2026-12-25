using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Dyna.App;

/// <summary>Asks once, after the update that brought it, whether and from which speed the fans are worth telling. New users are asked in the setup.</summary>
public partial class FansAsk : CardWindow
{
    int rpm = UsualFanAlert;

    protected override StackPanel Cards => Sections;

    public FansAsk()
    {
        InitializeComponent();
        Frameless.Apply(this);
        Motion.Appear(this);
        Section("From which speed");
        Row("Tell me from", FansNote(), Number(null, "Tell me from this fan speed", rpm, LeastFanAlert, MostFanAlert, 100, " RPM", v => rpm = v));
    }

    void OnYes(object sender, RoutedEventArgs e)
    {
        Keyboard.ClearFocus(); // takes what was typed
        Answer(rpm);
    }

    void OnNo(object sender, RoutedEventArgs e) => Answer(0);

    void Answer(int from)
    {
        (Settings.Current.FanAlert, Settings.Current.FansAsked) = (from, true);
        Settings.Current.Save();
        Close();
    }
}
