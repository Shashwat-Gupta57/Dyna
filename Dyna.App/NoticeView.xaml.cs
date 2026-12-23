using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Dyna.App;

/// <summary>A notification. Sleek: the code of a one-time password, or the beginning of the text, on one line. Expanded: all of it.</summary>
public partial class NoticeView : Grid, IIslandView
{
    const double Usual = 350, MostButtons = 3, Logos = 42 /* with the room around it */;
    internal const double LineHeight = 19;
    readonly double longest;
    readonly Notice notice;
    IReadOnlyList<string> buttons = [];

    internal bool IsOpen { get; private set; }
    internal event Action? Dismissed, Muted;
    /// <summary>Its logo was clicked: as if it had been Windows' notification.</summary>
    internal event Action? Opened;
    /// <summary>With the number of the button.</summary>
    internal event Action<int>? Pressed;

    /// <param name="longest">The room there is on the screen.</param>
    internal NoticeView(Notice notice, double longest)
    {
        (this.notice, this.longest) = (notice, longest);
        InitializeComponent();
        Time.Text = notice.At.ToLocalTime().ToString("t");
        Logo.Source = notice.Icon;
        NoLogo.Visibility = notice.Icon is null ? Visibility.Visible : Visibility.Collapsed;
        Body.Text = notice.Body;
        DismissButton.Click += (_, _) => Dismissed?.Invoke();
        MuteButton.Click += (_, _) => Muted?.Invoke();
        OpenButton.Click += (_, _) => Opened?.Invoke();
        AutomationProperties.SetName(OpenButton, $"Open in {notice.App}");
        Show(open: false, []);
    }

    public IEnumerable<FrameworkElement> Parts => [Time, Message, Beside, OpenButton];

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
            if (!open) Heading.Inlines.Add(new Run("  " + notice.Body.ReplaceLineEndings(" ").Trim()) { FontSize = 13, FontWeight = FontWeights.Normal, Foreground = Body.Foreground });
        }
        Scroll.Visibility = If(open && notice.Body.Length > 0);
        var size = Settings.Current.SizeFor(notice.App);
        // First as long as it may be, and only then on more lines.
        Heading.TextWrapping = TextWrapping.NoWrap;
        (Heading.MaxHeight, Heading.LineHeight) = (double.PositiveInfinity, double.NaN);
        Heading.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        double words = Heading.DesiredSize.Width;
        Heading.UseLayoutRounding = false; // rounded down by a fraction of a pixel, the last line would be left out
        bool several = !open && size.Lines > 1 && notice.Code is null;
        if (several) (Heading.MaxHeight, Heading.LineHeight, Heading.LineStackingStrategy) = (size.Lines * LineHeight + 1, LineHeight, LineStackingStrategy.BlockLineHeight);
        Heading.TextWrapping = open || several ? TextWrapping.Wrap : TextWrapping.NoWrap;
        if (open) Scroll.ScrollToTop();
        Time.VerticalAlignment = OpenButton.VerticalAlignment = Message.VerticalAlignment = open ? VerticalAlignment.Top : VerticalAlignment.Center;
        Message.Margin = open ? new(0, 14, 0, 18) : several ? new(0, 6, 0, 8) : new(0);
        Time.Margin = new(open ? 20 : 16, open ? 18 : 0, 10, 0);
        From.Width = From.Height = open ? 26 : 20;
        OpenButton.Margin = open ? new(6, 8, -2, 0) : new(3, 0, 5, 0);
        Corner.Visibility = If(open);
        // Focus: only a bell, for a moment. A click still opens all of it.
        bool bubble = !open && Settings.Current.Focus;
        Time.Visibility = Message.Visibility = If(!bubble);
        Logo.Visibility = If(!bubble);
        NoLogo.Visibility = If(bubble || notice.Icon is null);
        if (bubble)
        {
            (Beside.Visibility, Below.Visibility, OpenButton.Margin) = (Visibility.Collapsed, Visibility.Collapsed, new(4, 0, 4, 0));
            Width = 42;
            return;
        }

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
        Time.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        double buttonsWidth = open ? 0 : Beside.DesiredSize.Width, most = open ? Usual : Math.Max(Usual, Math.Min(Usual * size.Length / 100, longest - buttonsWidth));
        Width = Math.Clamp(Math.Ceiling(Time.DesiredSize.Width + words + Logos), Usual, most) + buttonsWidth;
    }
}
