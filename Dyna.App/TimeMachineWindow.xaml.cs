using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace Dyna.App;

/// <summary>Goes back to any moment of a day: which windows were where, and which was in front.</summary>
public partial class TimeMachineWindow : Window
{
    const int BasicSpeed = 60; // seconds of the day for each second, at 1×
    DeskHistory history = null!;
    DateOnly day;
    double now;
    int speed = 1;
    bool playing;
    TimeSpan? beat;
    DeskState? shown;

    /// <summary>To the settings, where it was opened.</summary>
    internal event Action? BackWanted;

    internal TimeMachineWindow(DateOnly day, int? at)
    {
        InitializeComponent();
        Frameless.Apply(this, BackButton, CloseButton, EarlierButton, LaterButton);
        WindowChrome.GetWindowChrome(this).ResizeBorderThickness = new(6);
        Motion.Appear(this);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 16);
        Desk.IconOf = Lanes.IconOf = app => history.Programs.TryGetValue(app, out var program) ? SettingsWindow.IconOf(program) : null;
        foreach (int times in new[] { 1, 2, 5, 10 })
        {
            var choice = new RadioButton { Content = $"{times}×", GroupName = "Speed", IsChecked = times == speed, Style = (Style)FindResource("Segment"), Focusable = false };
            AutomationProperties.SetName(choice, $"Speed {times} times");
            choice.Checked += (_, _) => speed = times;
            SpeedChoices.Children.Add(choice);
        }
        Lanes.Moved += to => Go(to);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key != Key.Space) return;
            else Play(!playing);
            e.Handled = true;
        };
        Loaded += (_, _) => Lanes.Focus();
        Closed += (_, _) => Play(false);
        Open(day, at);
    }

    void Open(DateOnly which, int? at)
    {
        Play(false);
        (day, shown) = (which, null);
        history = ScreenTime.History(day);
        var today = DateOnly.FromDateTime(DateTime.Now);
        DayName.Text = day == today ? "Today" : day == today.AddDays(-1) ? "Yesterday" : day.ToString("ddd, d MMMM", CultureInfo.CurrentCulture);
        (EarlierButton.IsEnabled, LaterButton.IsEnabled) = (day > today.AddDays(-ScreenTime.KeptDays), day < today);
        PlayButton.IsEnabled = !history.IsEmpty;
        now = at ?? Math.Max(history.First, history.Last - 1);
        Lanes.Show(history, now);
        Go(now);
    }

    /// <summary>Everything in the window is as it was at that second.</summary>
    void Go(double second)
    {
        now = second;
        Clock.Text = DateTime.Today.AddSeconds(Math.Min(now, 86399)).ToString("T", CultureInfo.CurrentCulture);
        // Today has an end that is still to come.
        var state = !history.IsEmpty && now >= history.Last && day == DateOnly.FromDateTime(DateTime.Now) ? history.At(Math.Max(0, history.Last - 1)) : history.At((int)now);
        if (state == shown) return;
        Desk.State = shown = state;
        Front.Inlines.Clear();
        if (state.Front is { } front)
        {
            Front.Inlines.Add(new Run(front.App) { FontWeight = FontWeights.SemiBold });
            if (front.Title.Length > 0) Front.Inlines.Add(new Run("   " + front.Title) { Foreground = (Brush)FindResource("Muted") });
        }
        else Front.Inlines.Add(new Run(!state.On ? state.Off : state.Away ? "Away" : "") { Foreground = (Brush)FindResource("Muted") });
        Hidden.Children.Clear();
        foreach (var app in state.Hidden.Take(8))
            Hidden.Children.Add(new Image { Source = Desk.IconOf(app), Width = 18, Height = 18, Margin = new(0, 0, 6, 0), ToolTip = app });
        HiddenLabel.Visibility = state.Hidden.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Charge.Text = state.Battery is { } battery ? $"{battery.Percent}%{(battery.PluggedIn ? ", plugged in" : "")}" : "";
        AutomationProperties.SetName(Desk, $"The desktop then: {(state.Windows.Count > 0 ? string.Join(", ", state.Windows.AsEnumerable().Reverse().Select(w => w.App)) : "no windows known")}");
    }

    // ---- Playing

    void Play(bool play)
    {
        if (play == playing) return;
        playing = play;
        Pulse.Beat -= Move;
        beat = null;
        PlayGlyph.Text = play ? "\uE769" : "\uE768";
        AutomationProperties.SetName(PlayButton, play ? "Pause" : "Play");
        if (!play) return;
        if (now >= history.Last - 1) Go(history.First); // from the beginning
        Pulse.Beat += Move;
    }

    void Move(TimeSpan time)
    {
        double passed = Math.Min(0.25, (time - (beat ?? time)).TotalSeconds);
        beat = time;
        double to = now + passed * BasicSpeed * speed;
        // Over the time in which the PC was off.
        if (!history.On.Any(o => o.From <= to && to < o.To))
        {
            var next = history.On.FindIndex(o => o.From > to);
            to = next < 0 ? history.Last : history.On[next].From;
        }
        Go(to);
        Lanes.Now = to;
        Lanes.Follow();
        if (to >= history.Last) Play(false);
    }

    void OnPlay(object sender, RoutedEventArgs e) => Play(!playing);
    void OnEarlier(object sender, RoutedEventArgs e) => Open(day.AddDays(-1), null);
    void OnLater(object sender, RoutedEventArgs e) => Open(day.AddDays(1), null);
    void OnBack(object sender, RoutedEventArgs e)
    {
        Close();
        BackWanted?.Invoke();
    }

    void OnClose(object sender, RoutedEventArgs e) => Close();
}
