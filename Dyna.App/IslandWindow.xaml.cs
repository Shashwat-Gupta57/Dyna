using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>What the island shows: the time, Wi-Fi and battery; the control panel; what is playing; or a notification.</summary>
enum View { Status, Panel, Media, Notice }

/// <summary>One appearance of the island. The next one gets a new window.</summary>
public partial class IslandWindow : Window
{
    readonly Desktop.Monitor monitor;
    Media? media;
    Notice? notice;
    View view;
    bool isOpen;
    Arrival? arrived;

    internal event Action? Clicked;
    internal View View => view;
    internal ControlPanel ControlPanel => Panel;
    internal event RoutedEventHandler HideClicked { add => HideButton.Click += value; remove => HideButton.Click -= value; }
    internal event Action<Notice>? Dismissed;
    internal bool IsNoticeOpen { get; private set; }

    /// <param name="announcing">It opens by itself, so it comes in more slowly.</param>
    internal IslandWindow(Desktop.Monitor monitor, Status status, Media? media, Notice? notice, View view, bool announcing)
    {
        this.monitor = monitor;
        InitializeComponent();
        Bar.Margin = new(0, Island.Gap, 0, 0);
        Update(status);
        if (media is not null) Update(media);
        else SetOpenness(0);
        if (notice is not null) Update(notice);
        SwitchTo(view);
        DismissButton.Click += (_, _) => Dismissed?.Invoke(this.notice!);
        Bar.MouseLeftButtonUp += (_, _) => Clicked?.Invoke();
        SourceInitialized += (_, _) =>
        {
            Desktop.NeverActivate(Handle);
            Place();
        };
        Motion.BeforeDrop(Bar);
        // Not Loaded: the first frame takes longest, and would swallow the start of the movement.
        ContentRendered += (_, _) =>
        {
            Place(); // being shown put it above Snipper
            Motion.Drop(Bar, Parts, calm: announcing);
        };
        SizeChanged += (_, _) => Place();
        // Landing on a monitor with another scale makes WPF resize the window.
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place);
    }

    internal Desktop.Monitor Monitor => monitor;
    IEnumerable<FrameworkElement> Parts => view switch
    {
        View.Media when isOpen => [MediaView],
        View.Media => [Cover, SmallSong, Sound],
        View.Panel => Panel.Parts,
        View.Notice => [NoticeTime, NoticeText, NoticeFrom],
        _ when arrived is not null => [ArrivalIcon, ArrivalName, ArrivalState, ArrivalBattery],
        _ => [Clock, .. Icons.Parts],
    };

    nint Handle => new WindowInteropHelper(this).Handle;

    void Place()
    {
        if (Handle != 0) Desktop.PlaceAtTop(Handle, monitor);
    }

    /// <summary>On the island, between it and the edge of the screen, or where the edge opens it.</summary>
    internal bool Contains((int X, int Y) mouse)
    {
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        return monitor.IsAtEdge(mouse) || Math.Abs(mouse.X - monitor.CentreX) <= Bar.ActualWidth * scale / 2
            && mouse.Y >= monitor.Bounds.Top && mouse.Y <= monitor.Work.Top + (Island.Gap + Bar.ActualHeight) * scale;
    }

    internal void Update(Status s)
    {
        Clock.Text = DateTime.Now.ToString("t");
        Icons.Update(s);
        SmallIcons.Update(s);
        ArrivalBattery.Update(s);
        if (view == View.Panel) Panel.Refresh(s);
    }

    internal void Update(Media m)
    {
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
        SetOpenness(Openness); // it is lower without a timeline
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

    /// <summary>Short: the code of a one-time password, or the beginning of the text.</summary>
    void Update(Notice n)
    {
        notice = n;
        NoticeTime.Text = n.At.ToLocalTime().ToString("t");
        NoticeIcon.Source = n.Icon;
        NoNoticeIcon.Visibility = n.Icon is null ? Visibility.Visible : Visibility.Collapsed;
        ShowText(full: false);
    }

    void ShowText(bool full)
    {
        IsNoticeOpen = full;
        NoticeTitle.Inlines.Clear();
        if (!full && notice!.Code is { } code)
        {
            NoticeTitle.Inlines.Add(new Run("OTP is: ") { FontWeight = FontWeights.Normal });
            NoticeTitle.Inlines.Add(new Run(code) { FontSize = 16 });
            NoticeTitle.Inlines.Add(new Run($" from {notice.Sender}") { FontWeight = FontWeights.Normal });
        }
        else
        {
            NoticeTitle.Inlines.Add(new Run(notice!.Title));
            // All on one line, as slim as the rest.
            if (!full) NoticeTitle.Inlines.Add(new Run("  " + notice.Body.ReplaceLineEndings(" ")) { FontSize = 13, FontWeight = FontWeights.Normal, Foreground = NoticeBody.Foreground });
        }
        NoticeBody.Text = notice!.Body;
        NoticeScroll.Visibility = full && notice.Body.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        NoticeTitle.TextWrapping = full ? TextWrapping.Wrap : TextWrapping.NoWrap;
        NoticeScroll.ScrollToTop();
        NoticeTime.VerticalAlignment = NoticeFrom.VerticalAlignment = NoticeText.VerticalAlignment = full ? VerticalAlignment.Top : VerticalAlignment.Center;
        NoticeText.Margin = full ? new(0, 14, 0, 18) : new(0);
        NoticeTime.Margin = new(full ? 20 : 16, full ? 18 : 0, 10, 0);
        NoticeFrom.Margin = new(12, full ? 16 : 0, full ? 0 : 14, 0);
        DismissButton.Visibility = full ? Visibility.Visible : Visibility.Collapsed;
    }

    internal void ShowNext(Notice n) => Change(() => Update(n));

    internal void OpenNotice() => Change(() => ShowText(full: true));

    /// <summary>Glides from the old content to the new.</summary>
    void Change(Action change, bool calm = false)
    {
        var size = new Size(Bar.ActualWidth, Bar.ActualHeight);
        change();
        Motion.Morph(Bar, size, calm);
        // Large content comes in as one, the panel when there is room for all of it.
        bool music = view == View.Media && isOpen, large = view == View.Panel || music;
        Motion.Pop(Parts, delay: view == View.Panel ? 120 : music ? 20 : 60, fromCentre: true, calm: calm, together: large);
    }

    /// <summary>What has just been connected, or null for the usual time, Wi-Fi and battery.</summary>
    internal void SetArrival(Arrival? arrival)
    {
        if (arrival == arrived) return;
        void Show()
        {
            arrived = arrival;
            if (arrival is not null)
            {
                (ArrivalIcon.Text, ArrivalName.Text) = (arrival.Glyph, arrival.Name);
                ArrivalIcon.Foreground = (Brush)FindResource(arrival.Charger ? "Good" : "Accent");
                ArrivalName.Visibility = ArrivalState.Visibility = arrival.Charger ? Visibility.Collapsed : Visibility.Visible;
                ArrivalBattery.Visibility = arrival.Charger ? Visibility.Visible : Visibility.Collapsed;
            }
            SwitchTo(view);
        }
        if (IsLoaded && view == View.Status) Change(Show);
        else Show();
    }

    internal void UpdateDevices(Status s)
    {
        if (IsLoaded && view == View.Status && arrived is null) Change(() => Update(s));
        else Update(s);
    }

    internal void ApplySettings(Status s) => Change(() =>
    {
        Update(s);
        Panel.Arrange();
        SetOpenness(Openness);
    });

    /// <param name="open">Media with details and controls, instead of only the cover and the bars.</param>
    internal void SetView(View wanted, bool open = false)
    {
        if (wanted == View.Media && wanted != view && open)
        {
            // Straight to the open size. Small first and then open would be two movements, the first of them cut off.
            isOpen = true;
            Motion.Slide(this, OpennessProperty, 1, animate: false);
            Change(() => SwitchTo(wanted), calm: true);
            return;
        }
        if (wanted != view) Change(() => SwitchTo(wanted));
        if (open == isOpen) return;
        isOpen = open;
        if (wanted == View.Media) Motion.Follow(Bar); // it may still be dropping
        Motion.Spring(this, OpennessProperty, open);
    }

    void SwitchTo(View wanted)
    {
        view = wanted;
        static Visibility If(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
        Light.Visibility = If(view == View.Status && arrived is { Charger: true });
        ArrivalView.Visibility = If(view == View.Status && arrived is not null);
        (Items.Visibility, MediaView.Visibility, NoticeView.Visibility, Panel.Visibility) = (If(view == View.Status && arrived is null), If(view == View.Media), If(view == View.Notice), If(view == View.Panel));
        Bar.Cursor = view is View.Status or View.Notice ? Cursors.Hand : null; // the whole of it can be clicked
    }

    static readonly DependencyProperty OpennessProperty = DependencyProperty.Register(nameof(Openness), typeof(double), typeof(IslandWindow),
        new PropertyMetadata(0.0, (d, e) => ((IslandWindow)d).SetOpenness((double)e.NewValue)));

    double Openness => (double)GetValue(OpennessProperty);

    /// <summary>One spring moves everything, so that it stays together and can turn back at any moment. It goes a little past 1.</summary>
    void SetOpenness(double openness)
    {
        double Between(double small, double large) => small + (large - small) * openness;
        Details.Height = Timeline.Visibility == Visibility.Visible ? 166 : 138;
        MediaView.Width = Between(Settings.Current.SongName ? 188 : 92, 360);
        MediaView.Height = Between(34, Details.Height);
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

    public async Task Leave()
    {
        await Motion.Retract(Bar);
        Close();
    }
}
