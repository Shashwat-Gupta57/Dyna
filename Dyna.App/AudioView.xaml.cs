using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>What one app plays: the content of an audio island, sleek or expanded.</summary>
public partial class AudioView : Grid, IIslandView
{
    /// <summary>Sleek: with the title, with only the cover and the bars, and with only the cover.</summary>
    const double WithTitle = 188, WithBars = 92, ShortestTitle = 130;
    internal const double Smallest = 42;
    Media? media;

    internal event Action<string>? HideClicked, StatusClicked;
    internal string? Source => media?.Source;
    internal bool IsOpen { get; private set; }
    public IEnumerable<FrameworkElement> Parts => IsOpen ? [this] : [Cover, SmallSong, Sound];

    public AudioView()
    {
        InitializeComponent();
        HideGlyph.Text = Place.Chosen.Edge switch { Edge.Top => "\uE70E", Edge.Bottom => "\uE70D", Edge.Left => "\uE76B", _ => "\uE76C" }; // where it goes
        HideButton.Click += (_, _) => HideClicked?.Invoke(Source!);
        StatusButton.Click += (_, _) => StatusClicked?.Invoke(Source!);
        Refit();
    }

    internal void Update(Status s)
    {
        SmallClock.Text = DateTime.Now.ToString("t");
        SmallIcons.Update(s);
    }

    internal void Update(Media m)
    {
        if (m == media) return;
        bool another = media is not null && (m.Title != media.Title || m.Artist != media.Artist);
        media = m;
        Song.Text = SmallSong.Text = m.Title;
        Artist.Text = m.Artist;
        Cover.Background = m.Cover is null ? (Brush)FindResource("IslandTray") : new ImageBrush(m.Cover) { Stretch = Stretch.UniformToFill };
        NoCover.Visibility = m.Cover is null ? Visibility.Visible : Visibility.Collapsed;
        if (another) Motion.FadeIn(Cover);
        Sound.Fill = m.Tint;
        Sound.Playing = m.Playing;
        ToggleGlyph.Data = Geometry.Parse(m.Playing ? "M 0,0 H 5 V 22 H 0 Z M 12,0 H 17 V 22 H 12 Z" : "M 0,0 L 19,11 L 0,22 Z");
        AutomationProperties.SetName(ToggleButton, m.Playing ? "Pause" : "Play");
        (PreviousButton.IsEnabled, ToggleButton.IsEnabled, NextButton.IsEnabled) = (m.Previous is not null, m.Toggle is not null, m.Next is not null);
        LoopButton.Visibility = m.Loop is null ? Visibility.Collapsed : Visibility.Visible;
        LoopButton.Background = m.Looping ? (Brush)FindResource("IslandTray") : Brushes.Transparent;
        LoopGlyph.Foreground = m.Looping ? m.Tint : (Brush)FindResource("IslandMuted");
        AutomationProperties.SetName(LoopButton, m.Looping ? "Stop looping" : "Loop");
        Timeline.Visibility = m.Length > TimeSpan.Zero ? Visibility.Visible : Visibility.Collapsed;
        Refit(); // it is lower without a timeline
        ShowPosition();
    }

    internal void ShowPosition()
    {
        if (media is not { Length.Ticks: > 0 } m) return;
        var position = m.PositionNow(DateTimeOffset.Now);
        Elapsed.Text = Format(position);
        Remaining.Text = "-" + Format(m.Length - position);
        Played.Width = Math.Max(6, Track.ActualWidth * (position / m.Length));
    }

    static string Format(TimeSpan t) => t.ToString(t.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss");

    internal void SetOpen(bool open, bool animate = true)
    {
        if (open == IsOpen) return;
        IsOpen = open;
        if (animate) Motion.Spring(this, OpennessProperty, open);
        else Motion.Slide(this, OpennessProperty, open ? 1 : 0, animate: false);
    }

    /// <summary>The size it has, or is on its way to.</summary>
    internal Size Final => IsOpen ? new(360, Details.Height) : new(sleek, 34);

    /// <summary>Takes the size that fits its content and the settings.</summary>
    internal void Refit() => SetOpenness(Openness);

    static double Usual => Settings.Current.SongName ? WithTitle : WithBars;

    /// <summary>How wide a sleek one is when it gets this much room.</summary>
    /// <param name="length">From the settings, 1 as usual.</param>
    internal static double SleekFor(double room, double length = 1) => Settings.FocusNow ? Smallest : room >= Math.Floor(Usual * length) ? Math.Floor(Usual * length) : room >= ShortestTitle && Settings.Current.SongName ? Math.Floor(room) : room >= WithBars ? WithBars : Smallest;

    internal void SetSleek(double width, bool animate)
    {
        if (width == sleek) return;
        if (animate) SetValue(SleekProperty, sleek); // where the movement begins
        sleek = width;
        Motion.Slide(this, SleekProperty, width, animate);
    }

    double sleek = Usual;
    static readonly DependencyProperty SleekProperty = DependencyProperty.Register("Sleek", typeof(double), typeof(AudioView),
        new PropertyMetadata(0.0, (d, e) => ((AudioView)d).Refit()));

    static readonly DependencyProperty OpennessProperty = DependencyProperty.Register(nameof(Openness), typeof(double), typeof(AudioView),
        new PropertyMetadata(0.0, (d, e) => ((AudioView)d).SetOpenness((double)e.NewValue)));

    double Openness => (double)GetValue(OpennessProperty);

    /// <summary>One spring moves everything, so that it stays together and can turn back at any moment. It goes a little past 1.</summary>
    void SetOpenness(double openness)
    {
        double Between(double small, double large) => small + (large - small) * openness;
        Details.Height = Timeline.Visibility == Visibility.Visible ? 166 : 138;
        bool upright = Settings.Current.Upright; // the cover with the bars below it
        double small = upright ? 42 : (double)GetValue(SleekProperty) is > 0 and var fitted ? fitted : sleek;
        Width = Between(small, 360);
        double tall = Math.Max(78, Math.Min(78 * (double)GetValue(Slot.LengthProperty), (double)GetValue(Slot.ShareProperty)));
        Height = Between(upright ? tall : 34, Details.Height);
        Cover.Width = Cover.Height = Between(24, 58);
        Cover.Margin = new(Between(Math.Min(8, (small - 24) / 2), 20), Between(upright ? 9 : 5, 20), 0, 0);
        Cover.CornerRadius = new(Between(7, 13));
        Sound.Margin = new(0, Between(upright ? tall - 33 : 8, 34), Between(upright ? (small - Sound.Width) / 2 : 13, 24), 0);
        SmallSong.Margin = new(Between(40, 90), Between(8, 30), 0, 0);
        SmallSong.Width = Math.Max(0, small - 86);
        bool focus = Settings.FocusNow && !upright; // only the bars, in the middle
        if (focus) Sound.Margin = new(0, Between(8, 34), Between((small - Sound.Width) / 2, 24), 0);
        Cover.Opacity = focus ? Math.Clamp((openness - 0.3) / 0.4, 0, 1) : 1;
        Sound.Visibility = small < 80 && !upright && !focus && openness < 0.5 ? Visibility.Hidden : Visibility.Visible;
        SmallSong.Visibility = openness < 0.3 && small >= ShortestTitle - 8 ? Visibility.Visible : Visibility.Hidden;
        Details.Opacity = Math.Clamp((openness - 0.55) / 0.4, 0, 1);
        Details.Visibility = Details.Opacity > 0 ? Visibility.Visible : Visibility.Hidden;
        double scale = Between(0.8, 1);
        Details.RenderTransform = new ScaleTransform(scale, scale, Details.Width / 2, 0);
    }

    void OnPrevious(object sender, RoutedEventArgs e) => media?.Previous?.Invoke();
    void OnToggle(object sender, RoutedEventArgs e) => media?.Toggle?.Invoke();
    void OnNext(object sender, RoutedEventArgs e) => media?.Next?.Invoke();
    void OnLoop(object sender, RoutedEventArgs e) => media?.Loop?.Invoke(!media.Looping);

    void OnSeek(object sender, MouseButtonEventArgs e) =>
        media?.Seek?.Invoke(media.Length * Math.Clamp(e.GetPosition(Track).X / Track.ActualWidth, 0, 1));
}
