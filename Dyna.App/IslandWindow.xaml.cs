using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Dyna.App;

/// <summary>All islands that are on screen, next to each other. It leaves with the last one, and the next one gets a new window.</summary>
public partial class IslandWindow : Window
{
    const double Margins = 40, NoticeWidth = 440 /* with buttons */, NoticeHeight = 60, Widest = 600, Highest = 330, WithFilm = 520, MoreLines = 110 /* below an open one */;
    bool hasFilm; // until it leaves, or the film would be cut off while it closes
    readonly Place place = Place.Chosen;
    readonly bool upright = Settings.Current.Upright;
    readonly string font = Settings.Current.Font;
    /// <summary>All in one: its shape, and what is in it. Null when each has its own island.</summary>
    readonly Island? hull;
    readonly Lines? lines;
    readonly Panel row;
    readonly Desktop.Monitor monitor;
    readonly bool announcing;
    readonly ControlPanel panel = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
    Status status;
    bool dropped;

    /// <summary>With the key of the island.</summary>
    internal event Action<string>? Clicked, Dismissed, Opened, Muted;
    internal event Action<string, TimerAct>? TimerAsked;
    internal event Action<string, int>? Pressed;
    /// <summary>With the source of the audio island.</summary>
    internal event Action<string>? HideClicked, StatusWanted;
    /// <summary>Files were dropped on the share island, for this phone; another way was chosen; it was closed.</summary>
    internal event Action<string[], Phone.PhoneTarget>? Dropped;
    internal event Action<int, Phone.PhoneTarget>? Retried;
    internal event Action<int>? ShareCancelled;
    internal event Action<SensorUse, SensorAct>? SensorAsked;
    internal event Action<CallAct>? CallAsked;
    internal event Action<Notice>? RecentOpened;
    internal event Action<PastCall>? CallBack;
    internal Func<Point, bool, bool>? FilmPressed { get; set; }
    /// <summary>Their icon in the status island was clicked.</summary>
    internal event Action? SensorsWanted, CallWanted;
    bool calling;
    IReadOnlyList<(Sensor Sensor, bool Lit)> sensing = [];
    internal ControlPanel ControlPanel => panel;
    internal Desktop.Monitor Monitor => monitor;
    /// <summary>Where and how the settings want it.</summary>
    internal bool IsAsChosen => place == Place.Chosen && upright == Settings.Current.Upright && font == Settings.Current.Font && hull is not null == Settings.Current.OneIsland;

    /// <param name="announcing">It opens by itself, so it comes in more slowly.</param>
    internal IslandWindow(Desktop.Monitor monitor, Status status, bool announcing)
    {
        (this.monitor, this.status, this.announcing) = (monitor, status, announcing);
        InitializeComponent();
        panel.Icons.SensorsWanted += () => SensorsWanted?.Invoke();
        panel.Icons.CallWanted += () => CallWanted?.Invoke();
        if (place.IsColumn) (Holder.HorizontalAlignment, Holder.VerticalAlignment) = (place.Edge == Edge.Left ? HorizontalAlignment.Left : HorizontalAlignment.Right, (VerticalAlignment)(int)place.Spot);
        else (Row.Orientation, Holder.VerticalAlignment, Holder.HorizontalAlignment) = (Orientation.Horizontal, place.Edge == Edge.Top ? VerticalAlignment.Top : VerticalAlignment.Bottom, (HorizontalAlignment)(int)place.Spot);
        Holder.Margin = new(0, place.Free.Top, place.Free.Right, 0);
        row = Row;
        if (Settings.Current.OneIsland)
        {
            row = lines = new Lines { FromBottom = place.Edge == Edge.Bottom,  HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = place.Edge == Edge.Bottom ? VerticalAlignment.Bottom : VerticalAlignment.Top };
            Holder.Child = hull = new Island(place.Edge) { Style = (Style)FindResource("Island"), Child = lines };
            // It may still be dropping, with a size of its own.
            lines.Moving += () => Dispatcher.BeginInvoke(() =>
            {
                if (Motion.GoesTo(hull) is null) return;
                lines.From(hull.ActualWidth - 2, hull.ActualHeight - 2);
                Motion.Follow(hull);
            });
        }
        SourceInitialized += (_, _) =>
        {
            Desktop.NeverActivate(Handle);
            MoveToEdge();
            TakeSize();
        };
        // Not Loaded: the first frame takes longest, and would swallow the start of the movement.
        ContentRendered += (_, _) =>
        {
            MoveToEdge(); // being shown put it above Snipper
            dropped = true;
            Glaze();
            if (hull is not null) Motion.Drop(hull, Slots.SelectMany(s => ((IIslandView)s.View!).Parts), calm: announcing);
            else foreach (var slot in Slots) Motion.Drop(slot.Island, ((IIslandView)slot.View!).Parts, calm: announcing);
        };
        SizeChanged += (_, _) => MoveToEdge();
        Closed += (_, _) => Unglaze();
        // Landing on a monitor with another scale makes WPF resize the window.
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            TakeSize();
            MoveToEdge();
        });
    }

    nint Handle => new WindowInteropHelper(this).Handle;

    void MoveToEdge()
    {
        if (Handle != 0) Desktop.PlaceAt(Handle, monitor, place.Edge);
        glass?.Follow();
    }

    internal void KeepOnTop()
    {
        if (Handle != 0) Desktop.KeepOnTop(Handle);
        glass?.Follow();
    }

    /// <summary>Of the islands there have been in this window, which needs room for the largest. Not of all in the settings: a large window takes more work.</summary>
    double largest = 1;

    void TakeSize()
    {
        var (work, scale) = (monitor.Work, VisualTreeHelper.GetDpi(this).DpiScaleX);
        var (wide, high) = ((work.Right - work.Left) / scale, (work.Bottom - work.Top) / scale);
        (Width, Height) = place.IsColumn ? (Math.Min(wide, Widest * largest), high) : (wide, Math.Min(high, ((hasFilm ? WithFilm : Highest) + (hull is null ? 0 : MoreLines)) * largest));
        if (lines is not null) lines.Most = (place.IsColumn ? Width : Room) - 10;
    }

    LiquidGlass? glass;
    bool glassTried;

    /// <summary>The look can be changed while islands are out.</summary>
    void Glaze()
    {
        bool liquid = Settings.Current.IslandLook == IslandLook.Liquid;
        if (liquid && !glassTried && dropped) (glassTried, glass) = (true, LiquidGlass.Under(this, () => hull is not null ? [(hull, hull.Opacity)] : Slots.Select(s => (s.Island, s.Opacity * s.Island.Opacity))));
        else if (!liquid && glassTried) Unglaze();
    }

    void Unglaze()
    {
        glass?.Close();
        (glassTried, glass) = (false, null);
    }

    List<Slot> Slots => [.. row.Children.OfType<Slot>()];

    /// <summary>The key of the island the mouse is on, or over which it is at the edge of the screen.</summary>
    internal string? KeyAt((int X, int Y) mouse)
    {
        if (hull is null) return Slots.Find(s => !s.IsLeaving && IsOver(s.Island, mouse))?.Key;
        if (!IsOver(hull, mouse)) return null;
        // Also between its parts, and beside the last one: the nearest.
        return Slots.Where(s => !s.IsLeaving && PresentationSource.FromVisual(s.Island) is not null).MinBy(s =>
        {
            var (from, to) = (s.Island.PointToScreen(new(0, 0)), s.Island.PointToScreen(new(s.Island.ActualWidth, s.Island.ActualHeight)));
            return Math.Max(0, Math.Max(from.X - mouse.X, mouse.X - to.X)) + Math.Max(0, Math.Max(from.Y - mouse.Y, mouse.Y - to.Y));
        })?.Key;
    }

    bool IsOver(Island island, (int X, int Y) mouse)
    {
        if (PresentationSource.FromVisual(island) is null) return false; // not on screen yet, or no longer
        var (from, to) = (island.PointToScreen(new(0, 0)), island.PointToScreen(new(island.ActualWidth, island.ActualHeight)));
        // Up to the edge of the screen, but a taskbar there doesn't count.
        var work = monitor.Work;
        switch (place.Edge)
        {
            case Edge.Top: from.Y = work.Top; break;
            case Edge.Bottom: to.Y = work.Bottom - 1; break;
            case Edge.Left: from.X = work.Left; break;
            case Edge.Right: to.X = work.Right - 1; break;
        }
        return mouse.X >= from.X && mouse.X <= to.X && mouse.Y >= from.Y && mouse.Y <= to.Y;
    }

    /// <summary>Brings in what is new, takes away what is gone, and changes the rest. Asked many times a second, so it does nothing when nothing has changed.</summary>
    internal void Show(IReadOnlyList<IslandItem> items)
    {
        Glaze();
        if (!hasFilm && items.Any(i => i is CallItem { Open: true, Call.IsVideo: true }))
        {
            hasFilm = true;
            TakeSize();
        }
        if (items.Select(i => Settings.Current.ScaleOf(i.Kind)).DefaultIfEmpty(1).Max() is var most && most > largest)
        {
            largest = most;
            TakeSize();
        }
        var slots = Slots;
        var gone = slots.Where(s => !s.IsLeaving && !items.Any(i => i.Key == s.Key)).ToList();
        foreach (var item in items)
        {
            var slot = slots.Find(s => s.Key == item.Key);
            if (slot is null && item is AudioItem && gone.Find(s => s.Key == StatusItem.Name) is { } status)
            {
                // Asked for in the status island, which turns into it.
                gone.Remove(status);
                (slot, status.Key, status.Own) = (status, item.Key, null);
            }
            if (slot is null)
            {
                slot = new Slot(item.Key, (Style)FindResource("Island"), place, part: hull is not null);
                Fill(slot, item, items.Count);
                slot.Gone += () => row.Children.Remove(slot);
                slot.Island.MouseLeftButtonUp += (_, _) => Clicked?.Invoke(slot.Key);
                // In the one island the time is always at its beginning.
                row.Children.Insert(hull is not null && item is StatusItem ? 0 : row.Children.Count, slot);
                if (dropped) slot.Enter(); else Motion.BeforeDrop(hull ?? slot.Island);
                continue;
            }
            if (slot.IsLeaving) slot.Show(true);
            Fill(slot, item, items.Count);
        }
        foreach (var slot in gone) slot.Show(false);
        if (gone.Count > 0) lines?.InvalidateMeasure();
        Fit(items);
    }

    void Fill(Slot slot, IslandItem item, int count)
    {
        (slot.Zoom, slot.Length, slot.Most) = (Settings.Current.ScaleOf(item.Kind), Settings.Current.LengthOf(item.Kind), place.IsColumn ? Widest : hasFilm ? WithFilm : Highest);
        slot.Share = Along / (hull is null ? count : 1) / slot.Zoom - Slot.Gap - 40; // what is round its line
        switch (item)
        {
            case StatusItem s:
                if (slot.Own is not StatusView time)
                {
                    slot.Own = time = new StatusView { Cursor = System.Windows.Input.Cursors.Hand };
                    time.Icons.SensorsWanted += () => SensorsWanted?.Invoke();
                    time.Icons.CallWanted += () => CallWanted?.Invoke();
                    time.Icons.Show(sensing, calling);
                    time.Update(status);
                }
                Turn(slot, s.Panel ? panel : time);
                break;
            case AudioItem a:
                if (slot.Own is not AudioView audio)
                {
                    slot.Own = audio = new AudioView();
                    audio.HideClicked += source => HideClicked?.Invoke(source);
                    audio.StatusClicked += source => StatusWanted?.Invoke(source);
                    audio.Update(status);
                }
                audio.Update(a.Media);
                if (slot.View == audio)
                {
                    if (!a.Panel)
                    {
                        if (audio.IsOpen != a.Open) Motion.Follow(slot.Island); // it may still be dropping
                        audio.SetOpen(a.Open);
                    }
                    else
                    {
                        Turn(slot, panel, calm: audio.IsOpen);
                        audio.SetOpen(false, animate: false);
                    }
                }
                else if (a.Panel) Turn(slot, panel);
                else
                {
                    // Straight to its size. Sleek first and then expanded would be two movements, the first of them cut off.
                    audio.SetOpen(a.Open, animate: false);
                    Turn(slot, audio, calm: a.Open);
                }
                break;
            case ArrivalItem a:
                if (slot.Own is not ArrivalView arrival)
                {
                    slot.Own = arrival = new ArrivalView();
                    arrival.Update(status);
                    arrival.Show(a.Arrival);
                    Turn(slot, arrival);
                }
                else if (arrival.Arrival != a.Arrival) slot.Change(() => arrival.Show(a.Arrival));
                break;
            case ShareItem s:
                if (slot.Own is not Phone.ShareView share)
                {
                    slot.Own = share = new Phone.ShareView();
                    share.Dropped += (files, to) => Dropped?.Invoke(files, to);
                    share.Retried += (id, to) => Retried?.Invoke(id, to);
                    share.Cancelled += id => ShareCancelled?.Invoke(id);
                    share.Show(s.Rows);
                    Turn(slot, share);
                }
                else if (share.IsSameAs(s.Rows)) share.Show(s.Rows);
                else slot.Change(() => share.Show(s.Rows));
                break;
            case CallItem c:
                if (slot.Own is not CallView call)
                {
                    slot.Own = call = new CallView { FilmPressed = FilmPressed };
                    call.Asked += act => CallAsked?.Invoke(act);
                    call.Show(c);
                    Turn(slot, call);
                }
                else if (call.ShowsApartFromPhoto(c)) call.Show(c); // which comes a moment later
                else if (!call.Shows(c)) slot.Change(() => call.Show(c));
                else call.ShowTime();
                break;
            case SensorItem s:
                if (slot.Own is not SensorView sensors)
                {
                    slot.Own = sensors = new SensorView();
                    sensors.Asked += (use, act) => SensorAsked?.Invoke(use, act);
                    sensors.Show(s);
                    Turn(slot, sensors);
                }
                else if (!sensors.Shows(s)) slot.Change(() => sensors.Show(s));
                break;
            case TimerItem t:
                if (slot.Own is not TimerView timer)
                {
                    slot.Own = timer = new TimerView();
                    timer.Asked += act => TimerAsked?.Invoke(slot.Key, act);
                    timer.Update(status);
                    timer.Show(t);
                    Turn(slot, timer);
                }
                else if (!timer.Shows(t)) slot.Change(() => timer.Show(t));
                else timer.Tick(Environment.TickCount64);
                break;
            case RecentCallsItem c:
                if (slot.Own is not RecentCallsView calls)
                {
                    slot.Own = calls = new RecentCallsView();
                    calls.CallBack += call => CallBack?.Invoke(call);
                    calls.Show(c);
                    Turn(slot, calls);
                }
                else if (!calls.Shows(c)) slot.Change(() => calls.Show(c));
                break;
            case RecentItem r:
                if (slot.Own is not RecentView recent)
                {
                    slot.Own = recent = new RecentView();
                    recent.Opened += notice => RecentOpened?.Invoke(notice);
                    recent.Show(r);
                    Turn(slot, recent);
                }
                else if (!recent.Shows(r)) slot.Change(() => recent.Show(r));
                break;
            case NoticeItem n:
                if (slot.Own is not NoticeView notice)
                {
                    slot.Own = notice = new NoticeView(n.Notice, LongestNotice / slot.Zoom);
                    notice.Dismissed += () => Dismissed?.Invoke(slot.Key);
                    notice.Muted += () => Muted?.Invoke(slot.Key);
                    notice.Opened += () => Opened?.Invoke(slot.Key);
                    notice.Pressed += number => Pressed?.Invoke(slot.Key, number);
                    notice.Show(n.Open, n.Buttons);
                    Turn(slot, notice);
                }
                else if (!notice.Shows(n.Open, n.Buttons)) slot.Change(() => notice.Show(n.Open, n.Buttons));
                break;
        }
        slot.Settle();
    }

    static void Turn(Slot slot, FrameworkElement view, bool calm = false)
    {
        if (slot.View != view) slot.Swap(view, calm);
    }

    /// <summary>The more there are, the less room each sleek audio island takes: first it loses its title, then its bars.</summary>
    void Fit(IReadOnlyList<IslandItem> items)
    {
        var sleek = Slots.Where(s => !s.IsLeaving && s.View is AudioView { IsOpen: false }).ToList();
        if (sleek.Count == 0 || upright) return;
        double width = AudioView.SleekFor(hull is not null || place.IsColumn ? Widest - 20 : (Room - Others(sleek)) / sleek.Count / sleek[0].Zoom - Slot.Gap, sleek[0].Length);
        foreach (var slot in sleek) ((AudioView)slot.View!).SetSleek(width, animate: dropped);
    }

    double Room => Width - Margins - place.Free.Right;

    double Others(List<Slot> except) => Slots.Where(s => !s.IsLeaving && !except.Contains(s))
        .Sum(s => s.Taken(least: s.View is AudioView { IsOpen: true } ? 360 : 0));

    /// <summary>The length of the row. Also before the window has its size.</summary>
    double Along => place.IsColumn ? (monitor.Work.Bottom - monitor.Work.Top) / VisualTreeHelper.GetDpi(this).DpiScaleX - Margins - place.Free.Top : LongestNotice;

    /// <summary>Also before the window has its size.</summary>
    double LongestNotice => place.IsColumn ? Widest - 20 : (monitor.Work.Right - monitor.Work.Left) / VisualTreeHelper.GetDpi(this).DpiScaleX - Margins - place.Free.Right;

    /// <summary>For one more notification, when the audio islands are as small as they get.</summary>
    internal bool HasRoomFor(Notice notice)
    {
        var size = Settings.Current.SizeFor(notice.App);
        double zoom = Settings.Current.ScaleOf(IslandKind.Notifications);
        if (hull is not null) return hull.ActualHeight + NoticeHeight * zoom < Height * 0.7; // there is always another line
        if (place.IsColumn) return Height - Margins - place.Free.Top - Slots.Where(s => !s.IsLeaving).Sum(s => (s.Island.ActualHeight + Slot.Gap) * s.Zoom) >= Math.Min(Height / 2, (NoticeHeight + (size.Lines - 1) * NoticeView.LineHeight) * zoom);
        var sleek = Slots.Where(s => s.View is AudioView { IsOpen: false }).ToList();
        return Room - Others(sleek) - sleek.Sum(s => (AudioView.Smallest + Slot.Gap) * s.Zoom) >= Math.Min(Room / 2 /* or a long one would never come while music plays; they all shrink to fit */, NoticeWidth * zoom * size.Length / 100);
    }

    /// <summary>As small icons in the status island. Asked many times a second.</summary>
    internal void ShowUses(IReadOnlyList<SensorUse> uses, bool isCalling)
    {
        var now = uses.GroupBy(u => u.Sensor).OrderBy(g => g.Key).Select(g => (g.Key, g.Any(u => !u.Stopped))).ToList();
        if (now.SequenceEqual(sensing) && calling == isCalling) return;
        (sensing, calling) = (now, isCalling);
        panel.Icons.Show(now, calling);
        foreach (var slot in Slots)
            if (slot.Own is StatusView time)
            {
                if (slot.View == time) slot.Change(() => time.Icons.Show(now, calling));
                else time.Icons.Show(now, calling);
            }
    }

    internal void Update(Status s)
    {
        status = s;
        foreach (var slot in Slots) Update(slot.Own);
        if (panel.IsVisible) panel.Refresh(s);
    }

    void Update(FrameworkElement? view)
    {
        if (view is StatusView time) time.Update(status);
        else if (view is AudioView audio) audio.Update(status);
        else if (view is ArrivalView arrival) arrival.Update(status);
        else if (view is TimerView timer) timer.Update(status);
    }

    /// <summary>After the settings or the connected devices have changed.</summary>
    internal void Rearrange(Status s)
    {
        status = s;
        panel.Arrange();
        foreach (var slot in Slots)
        {
            if (slot.View is AudioView audio) audio.Refit();
            if (slot.View is StatusView || slot.View == panel) slot.Change(() => Update(slot.Own));
            else Update(slot.Own);
        }
        if (panel.IsVisible) panel.Refresh(s);
    }

    internal void ShowPosition()
    {
        foreach (var slot in Slots) (slot.View as AudioView)?.ShowPosition();
    }

    public async Task Leave()
    {
        await Task.WhenAll((hull is not null ? [hull] : Slots.Select(s => s.Island)).Select(Motion.Retract));
        Close();
    }
}
