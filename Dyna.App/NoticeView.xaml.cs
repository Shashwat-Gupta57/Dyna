using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Dyna.App;

/// <summary>A notification. Sleek: the code of a one-time password, or the beginning of the text, on one line. Expanded: all of it.</summary>
public partial class NoticeView : Grid, IIslandView
{
    const double Usual = 350, MostButtons = 3;
    readonly Notice notice;
    IReadOnlyList<string> buttons = [];

    internal bool IsOpen { get; private set; }
    internal event Action? Dismissed;
    /// <summary>With the number of the button.</summary>
    internal event Action<int>? Pressed;

    internal NoticeView(Notice notice)
    {
        this.notice = notice;
        InitializeComponent();
        Time.Text = notice.At.ToLocalTime().ToString("t");
        Logo.Source = notice.Icon;
        NoLogo.Visibility = notice.Icon is null ? Visibility.Visible : Visibility.Collapsed;
        Body.Text = notice.Body;
        DismissButton.Click += (_, _) => Dismissed?.Invoke();
        Show(open: false, []);
    }

    public IEnumerable<FrameworkElement> Parts => [Time, Message, Beside, From];

    internal bool Shows(bool open, IReadOnlyList<string> wanted) => open == IsOpen && wanted.SequenceEqual(buttons);

    internal void Show(bool open, IReadOnlyList<string> wanted)
    {
        (IsOpen, buttons) = (open, wanted);
        static Visibility If(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
        Heading.Inlines.Clear();
        if (!open && notice.Code is { } code)
        {
            Heading.Inlines.Add(new Run("OTP is: ") { FontWeight = FontWeights.Normal });
            Heading.Inlines.Add(new Run(code) { FontSize = 16 });
            Heading.Inlines.Add(new Run($" from {notice.Sender}") { FontWeight = FontWeights.Normal });
        }
        else
        {
            Heading.Inlines.Add(new Run(notice.Title));
            // All on one line, as slim as the rest.
            if (!open) Heading.Inlines.Add(new Run("  " + notice.Body.ReplaceLineEndings(" ")) { FontSize = 13, FontWeight = FontWeights.Normal, Foreground = Body.Foreground });
        }
        Scroll.Visibility = If(open && notice.Body.Length > 0);
        Heading.TextWrapping = open ? TextWrapping.Wrap : TextWrapping.NoWrap;
        if (open) Scroll.ScrollToTop();
        Time.VerticalAlignment = From.VerticalAlignment = Message.VerticalAlignment = open ? VerticalAlignment.Top : VerticalAlignment.Center;
        Message.Margin = open ? new(0, 14, 0, 18) : new(0);
        Time.Margin = new(open ? 20 : 16, open ? 18 : 0, 10, 0);
        From.Width = From.Height = open ? 26 : 20;
        From.Margin = new(open ? 12 : 10, open ? 12 : 0, open ? 0 : 12, 0);
        DismissButton.Visibility = If(open);

        Beside.Children.Clear();
        Below.Children.Clear();
        Beside.Visibility = If(!open && wanted.Count > 0);
        Below.Visibility = If(open && wanted.Count > 0);
        for (int i = 0; i < wanted.Count && (open || i < MostButtons); i++)
        {
            int number = i;
            var button = new Button
            {
                Style = (Style)FindResource("Small"), FontSize = open ? 12 : 10.5, Margin = open ? new(0, 0, 6, 4) : new(i > 0 ? 4 : 0, 0, 0, 0),
                Content = new TextBlock { Text = wanted[i], MaxWidth = open ? 260 : 84, TextTrimming = TextTrimming.CharacterEllipsis },
            };
            AutomationProperties.SetName(button, wanted[i]);
            button.Click += (_, _) => Pressed?.Invoke(number);
            (open ? Below.Children : Beside.Children).Add(button);
        }
        // The buttons take their own room, not that of the text.
        Beside.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        Width = Usual + (open ? 0 : Beside.DesiredSize.Width);
    }
}
