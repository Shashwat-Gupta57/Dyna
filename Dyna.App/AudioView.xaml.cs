using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>What one app plays: the content of an audio island, sleek or expanded.</summary>
public partial class AudioView : Grid
{
    Media? media;

    internal event Action<string>? HideClicked, StatusClicked;
    internal string? Source => media?.Source;
    internal bool IsOpen { get; private set; }
    internal IEnumerable<FrameworkElement> Parts => IsOpen ? [this] : [Cover, SmallSong, Sound];

    public AudioView()
    {
        InitializeComponent();
        HideButton.Click += (_, _) => HideClicked?.Invoke(Source!);
        StatusButton.Click += (_, _) => StatusClicked?.Invoke(Source!);
        Refit();
    }

    internal void Update(Status s) => SmallIcons.Update(s);

    internal void Update(Media m)
    {
        if (m == media) return;
        bool another = media is not null && (m.Title != media.Title || m.Artist != media.Artist);
        media = m;
        Song.Text = SmallSong.Text = m.Title;
        Artist.Text = m.Artist;
        Cover.Background = m.Cover is null ? (Brush)FindResource("Card") : new ImageBrush(m.Cover) { Stretch = Stretch.UniformToFill };
        NoCover.Visibility = m.Cover is null ? Visibility.Visible : Visibility.Collapsed;
        if (another) Motion.FadeIn(Cover);
        Sound.Fill = m.Tint;
        Sound.Playing = m.Playing;
        ToggleGlyph.Data = Geometry.Parse(m.Playing ? "M 0,0 H 5 V 22 H 0 Z M 12,0 H 17 V 22 H 12 Z" : "M 0,0 L 19,11 L 0,22 Z");
        AutomationProperties.SetName(ToggleButton, m.Playing ? "Pause" : "Play");
        (PreviousButton.IsEnabled, ToggleButton.IsEnabled, NextButton.IsEnabled) = (m.Previous is not null, m.Toggle is not null, m.Next is not null);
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

    /// <summary>Takes the size that fits its content and the settings.</summary>
    internal void Refit() => SetOpenness(Openness);

    static readonly DependencyProperty OpennessProperty = DependencyProperty.Register(nameof(Openness), typeof(double), typeof(AudioView),
        new PropertyMetadata(0.0, (d, e) => ((AudioView)d).SetOpenness((double)e.NewValue)));

    double Openness => (double)GetValue(OpennessProperty);

    /// <summary>One spring moves everything, so that it stays together and can turn back at any moment. It goes a little past 1.</summary>
    void SetOpenness(double openness)
    {
        double Between(double small, double large) => small + (large - small) * openness;
        Details.Height = Timeline.Visibility == Visibility.Visible ? 166 : 138;
        Width = Between(Settings.Current.SongName ? 188 : 92, 360);
        Height = Between(34, Details.Height);
        Cover.Width = Cover.Height = Between(24, 58);
        Cover.Margin = new(Between(8, 20), Between(5, 20), 0, 0);
        Cover.CornerRadius = new(Between(7, 13));
        Sound.Margin = new(0, Between(8, 34), Between(13, 24), 0);
        SmallSong.Margin = new(Between(40, 90), Between(8, 30), 0, 0);
        SmallSong.Visibility = openness < 0.3 && Settings.Current.SongName ? Visibility.Visible : Visibility.Hidden;
        Details.Opacity = Math.Clamp((openness - 0.55) / 0.4, 0, 1);
        Details.Visibility = Details.Opacity > 0 ? Visibility.Visible : Visibility.Hidden;
        double scale = Between(0.8, 1);
        Details.RenderTransform = new ScaleTransform(scale, scale, Details.Width / 2, 0);
    }

    void OnPrevious(object sender, RoutedEventArgs e) => media?.Previous?.Invoke();
    void OnToggle(object sender, RoutedEventArgs e) => media?.Toggle?.Invoke();
    void OnNext(object sender, RoutedEventArgs e) => media?.Next?.Invoke();

    void OnSeek(object sender, MouseButtonEventArgs e) =>
        media?.Seek?.Invoke(media.Length * Math.Clamp(e.GetPosition(Track).X / Track.ActualWidth, 0, 1));
}
