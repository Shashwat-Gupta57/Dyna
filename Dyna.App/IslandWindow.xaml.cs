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
    const int MostAudio = 4; // as many as the window has room for with one of them expanded
    readonly Desktop.Monitor monitor;
    Notice? notice;
    Status status;
    View view;
    Arrival? arrived;

    internal event Action? Clicked;
    internal View View => view;
    internal ControlPanel ControlPanel => Panel;
    /// <summary>With the source of the audio island it was in.</summary>
    internal event Action<string>? HideClicked, StatusWanted;
    internal event Action<Notice>? Dismissed;
    internal bool IsNoticeOpen { get; private set; }

    /// <param name="announcing">It opens by itself, so it comes in more slowly.</param>
    internal IslandWindow(Desktop.Monitor monitor, Status status, IReadOnlyList<Media> playing, Notice? notice, View view, bool announcing)
    {
        this.monitor = monitor;
        InitializeComponent();
        Bar.Margin = new(0, Island.Gap, 0, 0);
        Update(status);
        Listen(Audio);
        if (playing.Count > 0) Audio.Update(playing[0]); // the others come when it has dropped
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
        View.Media => Audio.Parts,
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

    /// <summary>On an island, between it and the edge of the screen, or where the edge opens it.</summary>
    internal bool Contains((int X, int Y) mouse) => monitor.IsAtEdge(mouse) || IsOver(Bar, mouse) || Slots.Any(s => IsOver(s.Island, mouse));

    /// <summary>The source of the audio island the mouse is on. The edge belongs to the first.</summary>
    internal string? AudioAt((int X, int Y) mouse) => view != View.Media ? null
        : Slots.Find(s => !s.IsLeaving && IsOver(s.Island, mouse)) is { } slot ? slot.Audio.Source
        : Contains(mouse) ? Audio.Source : null;

    internal bool IsBeside(string source) => Audio.Source != source;

    bool IsOver(Island island, (int X, int Y) mouse)
    {
        if (PresentationSource.FromVisual(island) is null) return false; // not on screen yet, or no longer
        var (from, to) = (island.PointToScreen(new(0, 0)), island.PointToScreen(new(island.ActualWidth, island.ActualHeight)));
        return mouse.X >= from.X && mouse.X <= to.X && mouse.Y >= monitor.Bounds.Top && mouse.Y <= to.Y;
    }

    internal void Update(Status s)
    {
        status = s;
        Clock.Text = DateTime.Now.ToString("t");
        Icons.Update(s);
        Audio.Update(s);
        foreach (var slot in Slots) slot.Audio.Update(s);
        ArrivalBattery.Update(s);
        if (view == View.Panel) Panel.Refresh(s);
    }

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
        bool music = view == View.Media && Audio.IsOpen, large = view == View.Panel || music;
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
        Audio.Refit();
        foreach (var slot in Slots) slot.Audio.Refit();
    });

    /// <param name="open">The source whose island is expanded.</param>
    internal void SetAudio(IReadOnlyList<Media> playing, string? open)
    {
        Audio.Update(playing[0]);
        bool first = Audio.Source == open;
        if (view != View.Media)
            // Straight to its size. Sleek first and then expanded would be two movements, the first of them cut off.
            Change(() =>
            {
                Audio.SetOpen(first, animate: false);
                SwitchTo(View.Media);
            }, calm: first);
        else if (Audio.IsOpen != first)
        {
            Motion.Follow(Bar); // it may still be dropping
            Audio.SetOpen(first);
        }
        ShowOthers([.. playing.Skip(1).Take(MostAudio - 1)], open);
    }

    internal void SetView(View wanted)
    {
        if (wanted != view) Change(() => SwitchTo(wanted), calm: wanted == View.Panel && Audio.IsOpen);
    }

    List<Slot> Slots => [.. Row.Children.OfType<Slot>()];

    void ShowOthers(List<Media> others, string? open)
    {
        var slots = Slots;
        foreach (var slot in slots.Where(s => !s.IsLeaving && !others.Any(m => m.Source == s.Audio.Source))) slot.Show(false);
        foreach (var media in others)
        {
            var slot = slots.Find(s => s.Audio.Source == media.Source);
            if (slot is null)
            {
                var audio = new AudioView();
                Listen(audio);
                audio.Update(status);
                slot = new Slot(audio, (Style)FindResource("Island"));
                slot.Gone += () => Row.Children.Remove(slot);
                Row.Children.Add(slot);
                slot.Show(true);
            }
            else if (slot.IsLeaving) slot.Show(true);
            slot.Audio.Update(media);
            slot.Audio.SetOpen(media.Source == open);
        }
    }

    void Listen(AudioView audio)
    {
        audio.HideClicked += source => HideClicked?.Invoke(source);
        audio.StatusClicked += source => StatusWanted?.Invoke(source);
    }

    internal void ShowPosition()
    {
        Audio.ShowPosition();
        foreach (var slot in Slots) slot.Audio.ShowPosition();
    }

    void SwitchTo(View wanted)
    {
        view = wanted;
        if (view != View.Media)
        {
            // Only next to each other.
            Audio.SetOpen(false, animate: false);
            ShowOthers([], null);
        }
        static Visibility If(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
        Light.Visibility = If(view == View.Status && arrived is { Charger: true });
        ArrivalView.Visibility = If(view == View.Status && arrived is not null);
        (Items.Visibility, Audio.Visibility, NoticeView.Visibility, Panel.Visibility) = (If(view == View.Status && arrived is null), If(view == View.Media), If(view == View.Notice), If(view == View.Panel));
        Bar.Cursor = view is View.Status or View.Notice ? Cursors.Hand : null; // the whole of it can be clicked
    }

    public async Task Leave()
    {
        foreach (var slot in Slots) slot.Show(false);
        await Motion.Retract(Bar);
        Close();
    }
}
