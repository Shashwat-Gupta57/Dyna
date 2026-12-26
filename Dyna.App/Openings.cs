using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;
using static Dyna.App.LiquidGlass;

namespace Dyna.App;

/// <summary>
/// Plays the chosen animation (<see cref="Settings.Opening"/>) over every app that opens, and backwards when one is closed. The app itself is never touched: a window above it, which
/// lets the mouse through, shows a live picture of it, blurred or pulled out by the graphics card (<see cref="BlurStage"/>). So when Dyna stops
/// halfway, only that window is gone. The pictures are only in memory, and gone with the animation. Has a thread of its own, so that it is quick.
/// </summary>
sealed class Openings
{
    /// <summary>Its windows are left out of pictures of the screen. Not in tests, which look at them.</summary>
    internal static bool IsSecret { get; set; } = true;

    const int Length = 650, FadesOut = 90, Settling = 250, Comes = 800 /* to the front */, Flight = 200 /* of Windows' own animation to the taskbar and back */, Most = 4 /* at once */, Fresh = 1500 /* a picture of the screen */; // ms, the first at 100%; many apps go to their real place just after they have shown up
    static Openings? running;

    public static IReadOnlyList<Opening> All { get; } = [.. Enum.GetValues<Opening>().Where(o => o is not (Opening.Off or Opening.Random))];

    /// <summary>Those Random chooses from. Kept as those left out, so that new ones are in by themselves.</summary>
    public static List<Opening> ForRandom => All.Except(Settings.Current.OpeningLeftOut).ToList() is { Count: > 0 } some ? some : [.. All];

    static Opening? last;

    /// <summary>The chosen one, or a random one, which isn't the same twice in a row.</summary>
    internal static Opening Next() => Settings.Current.Opening == Opening.Random ? (last = Fading.Another(ForRandom, last)).Value : Settings.Current.Opening;

    /// <param name="From">For Pull out.</param>
    /// <param name="Dust">Where it begins.</param>
    internal readonly record struct Way(Opening How, Place From, Edge Dust)
    {
        public static Way Next() => new(Openings.Next(), PullOut.Next(), DustFrom);

        /// <summary>An app leaves the way it came, as far as that was by chance; what is chosen may be another by now.</summary>
        public Way Back()
        {
            var (s, now) = (Settings.Current, Next());
            return new(s.Opening == Opening.Random ? How : now.How, s.PullRandom ? From : now.From, s.DustFrom == DustEdge.Random ? Dust : now.Dust);
        }
    }

    readonly Dictionary<nint, Way> cameBy = [];

    readonly HashSet<nint> known = []; // have been open: when they come back uncloaked, that is another virtual desktop
    readonly WinEventProc onEvent;
    readonly Dispatcher dispatcher;
    readonly HashSet<nint> playing = []; // several at once, when several apps open
    readonly Dictionary<nint, BlurStage> covers = []; // of those that open
    readonly Stack<BlurStage> free = new();
    readonly List<BlurStage> stages = []; // all
    BlurStage.Card? card;
    (nint Window, Area Place) newest;
    int failures;
    (nint Window, Area Place, bool IsFull) front; // the app that was in front a moment ago: once it is closed, nobody can tell where it was
    Shot? beforeStart; // the screen as it was when the Start menu opened, which still covers an app that is started from it
    nint start;
    long startGone, glimpsed;
    BlurStage? curtain; // has the picture ahead, on the graphics card
    int drops;
    Shot? ahead; // the screen just before the next app shows up, or the one in front goes
    long aheadAt, changedAt; // changed: an app came or went, so a picture that was being taken then may be of both
    readonly bool[] down = new bool[Keys.Length];
    nint expected; // made last, and not shown yet
    Task looking = Task.CompletedTask; // for that picture

    /// <summary>As the settings say, and Windows' own switch for animations.</summary>
    public static void Apply()
    {
        bool wanted = Settings.Current.Opening != Opening.Off && !Motion.Off;
        if (wanted == running is not null) return;
        if (!wanted) running!.dispatcher.InvokeShutdown();
        running = wanted ? new() : null;
    }

    Openings()
    {
        onEvent = OnEvent;
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Run();
        }) { IsBackground = true, Name = "Openings", Priority = ThreadPriority.Highest /* the app that starts wants all of the processor */ };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        dispatcher = ready.Task.Result;
    }

    void Run()
    {
        known.UnionWith(Desktop.Windows(_ => true));
        nint[] hooks = [Hook(0x0016 /* minimised */, 0x0017 /* brought back */), Hook(0x8000 /* made */, 0x8002 /* destroyed, shown */), Hook(0x8003 /* hidden */, 0x8004 /* order */), Hook(0x8017 /* cloaked */, 0x8018 /* uncloaked */)];
        dispatcher.BeginInvoke(Rehearse); // the first app shouldn't have to wait for it
        var keys = new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Input, (_, _) => { if (IsPressed()) Glimpse(); }, dispatcher);
        var watch = new DispatcherTimer(TimeSpan.FromMilliseconds(300), DispatcherPriority.Background, (_, _) => Watch(), dispatcher);
        Dispatcher.Run();
        keys.Stop();
        watch.Stop();
        beforeStart?.Dispose();
        ahead?.Dispose();
        foreach (var hook in hooks) UnhookWinEvent(hook);
        foreach (var stage in stages) stage.Dispose();
        curtain?.Dispose();

        nint Hook(uint from, uint to) => SetWinEventHook(from, to, 0, onEvent, 0, 0, 2 /* not Dyna's own */);
    }

    /// <summary>Has a stage ready, one more than are playing.</summary>
    void Prepare()
    {
        if (free.Count > 0 || stages.Count == Most || failures >= 3) return;
        try
        {
            var stage = new BlurStage(card ??= new(), IsSecret);
            stages.Add(stage);
            free.Push(stage);
        }
        catch (Exception e) when (IsOfGraphics(e)) { (failures, card) = (failures + 1, null); } // tried again with the next app, but not for ever
    }

    /// <summary>All that is done for the first time takes long, so that is done before, where nobody sees it.</summary>
    async void Rehearse()
    {
        Prepare();
        if (!free.TryPeek(out var stage)) return;
        var nowhere = new Area(-32000, -32000, 400, 300);
        using var nothing = new Shot(nowhere);
        await Look(ScreenOf(default));
        if (free.Count == 0) return; // an app was quicker
        try
        {
            foreach (var how in Settings.Current.Opening == Opening.Random ? ForRandom : [Settings.Current.Opening]) Set(stage, how, nothing, nowhere, nowhere, new(Edge.Bottom, Spot.Middle), Edge.Bottom, 1, 1, 8);
            stage.End();
        }
        catch (Exception e) when (IsOfGraphics(e))
        {
            free.Pop();
            Forget(stage);
        }
    }

    /// <summary>The graphics card has let go of everything that was made with it. Those that still play notice it themselves.</summary>
    void Forget(BlurStage broken)
    {
        foreach (var stage in free.Append(broken))
        {
            stages.Remove(stage);
            stage.Dispose();
        }
        free.Clear();
        curtain?.Dispose();
        (card, curtain, drops) = (null, null, 0);
    }

    /// <summary>The driver was updated, the graphics card changed, or Windows is too old for something.</summary>
    static bool IsOfGraphics(Exception e) => e is COMException or InvalidCastException or NotSupportedException or ObjectDisposedException or EntryPointNotFoundException or UnauthorizedAccessException or ArgumentException;

    void OnEvent(nint hook, uint what, nint window, int part, int child, uint thread, uint time)
    {
        if (what == 0x8004)
        {
            foreach (var (app, stage) in covers) stage.StayAbove(app);
            return;
        }
        if (part != 0 || child != 0 || window == 0) return;
        if (what == 0x8000)
        {
            Expect(window);
            return;
        }
        if (what is 0x0016 or 0x0017)
        {
            Minimised(window, isBack: what == 0x0017);
            return;
        }
        if (what is 0x8001 or 0x8003 && window == front.Window && !(what == 0x8003 && IsWindowVisible(window)))
        {
            var closed = front;
            front = default;
            changedAt = Environment.TickCount64;
            if (Settings.Current.Closing && !playing.Contains(window) && IsLarge(closed.Place) && !Night.IsGoing && !Desktop.DoNotDisturb)
                Leave(window, closed.Place, closed.IsFull, cameBy.TryGetValue(window, out var way) ? way.Back() : Way.Next());
        }
        if (what is 0x8017 or 0x8018) OnStart(window, opens: what == 0x8018);
        if (what == 0x8001)
        {
            known.Remove(window);
            cameBy.Remove(window);
        }
        else if (what is 0x8002 or 0x8018 && !playing.Contains(window) && IsApp(window) && Desktop.PlaceOf(window) is { } place)
        {
            if (!known.Add(window) && what == 0x8018 || !IsLarge(place) || Night.IsGoing || Desktop.DoNotDisturb) return;
            changedAt = Environment.TickCount64;
            Play(window);
        }
    }

    /// <summary>
    /// A window is made some time before it is shown. A picture of the screen takes 25 to 60 ms, and that long the app would be seen before its animation.
    /// So there is one by then, taken anew until the app comes.
    /// </summary>
    async void Expect(nint window)
    {
        if (GetAncestor(window, 2 /* root */) != window || !HasFrame(GetWindowLongW(window, -16), GetWindowLongW(window, -20)) || GetWindow(window, 4 /* owner */) != 0) return;
        if (Night.IsGoing || Desktop.DoNotDisturb) return;
        expected = window;
        bool isHidden = false;
        Prepare(); // also when others are playing
        for (long until = Environment.TickCount64 + 3000; expected == window && Environment.TickCount64 < until; await Task.Delay(200))
        {
            if (Desktop.PlaceOf(window) is not null || !GetWindowRect(window, out var at)) return;
            var place = new Area(at.Left, at.Top, at.Right - at.Left, at.Bottom - at.Top);
            await Look(ScreenOf(place));
            // Already now, if somebody has just asked for something: it is the same picture as what is there, and no app can be faster.
            if (!isHidden && expected == window && IsLarge(place) && Environment.TickCount64 - glimpsed < 5000)
            {
                isHidden = true;
                Drop(place, 400);
            }
        }
    }

    /// <summary>Mouse buttons, Enter, Ctrl, Alt, Esc and Windows: what apps are opened and closed with. No other key is looked at.</summary>
    static readonly int[] Keys = [1, 2, 4, 0x0D, 0x11, 0x12, 0x1B, 0x5B];

    bool IsPressed()
    {
        bool any = false;
        for (int i = 0; i < Keys.Length; i++)
        {
            short now = GetAsyncKeyState(Keys[i]);
            any |= (now & 1) != 0 || now < 0 && !down[i]; // also a short one between two looks
            down[i] = now < 0;
        }
        return any;
    }

    /// <summary>
    /// Something may open or close now. Once an app has gone, it is too late for a picture of it: the desktop would be seen, and then the app again.
    /// Twice, because the first has the pressed button in it.
    /// </summary>
    async void Glimpse()
    {
        long asked = glimpsed = Environment.TickCount64;
        if (Night.IsGoing || Desktop.DoNotDisturb) return;
        for (int i = 0; i < 2 && glimpsed == asked; i++)
        {
            if (i > 0) await Task.Delay(150);
            Note();
            await Look(front.Place is { Width: > 0 } place ? ScreenOf(place) : ScreenOf(new(Desktop.Mouse().X, Desktop.Mouse().Y, 1, 1)));
        }
    }

    /// <summary>Takes the picture ahead anew.</summary>
    async Task Look(Area screen)
    {
        while (!looking.IsCompleted) await looking;
        var next = new Shot(screen);
        long began = Environment.TickCount64;
        var taking = Task.Run(next.Take);
        looking = taking;
        if (!await taking || changedAt >= began && ahead is not null)
        {
            next.Dispose();
            return;
        }
        ahead?.Dispose();
        (ahead, aheadAt) = (next, Environment.TickCount64);
        if (drops > 0 || failures >= 3) return; // it is seen just now
        try { (curtain ??= new BlurStage(card ??= new(), IsSecret)).Hang(ahead); }
        catch (Exception e) when (IsOfGraphics(e))
        {
            curtain?.Dispose();
            (failures, curtain) = (failures + 1, null);
        }
    }

    /// <summary>Hides what happens at this place behind the picture ahead, for so long at most. Returns what takes it away sooner.</summary>
    /// <param name="all">The whole screen: a window flies across it to the taskbar.</param>
    Action Drop(Area place, int most, bool all = false)
    {
        if (curtain is not { } hung || Environment.TickCount64 - aheadAt > Fresh || !hung.Drop(all ? ScreenOf(place) : Around(place, ScreenOf(place), (int)(90 * Desktop.ScaleAt(place)) /* for the shadow */))) return () => { };
        bool isOver = false;
        drops++;
        _ = Task.Delay(most).ContinueWith(_ => dispatcher.BeginInvoke(Raise));
        return Raise;

        void Raise()
        {
            if (isOver) return;
            isOver = true;
            if (curtain == hung && --drops == 0) hung.Raise();
        }
    }

    void Note()
    {
        nint window = GetForegroundWindow();
        if (IsApp(window) && Desktop.PlaceOf(window) is { } place) front = (window, place, IsZoomed(window));
    }

    void Watch()
    {
        if (ahead is not null && looking.IsCompleted && Environment.TickCount64 - aheadAt > Fresh)
        {
            ahead.Dispose();
            ahead = null;
        }
        if (ahead is null && drops == 0) curtain?.End();
        Note();
        if (beforeStart is null || start != 0 || Environment.TickCount64 - startGone < 2000) return;
        beforeStart.Dispose();
        beforeStart = null;
    }

    /// <summary>The Start menu, the search and the like. When they are uncloaked, nothing of them is seen yet.</summary>
    void OnStart(nint window, bool opens)
    {
        if (!opens)
        {
            if (window == start) (start, startGone) = (0, Environment.TickCount64);
            return;
        }
        if (ClassOf(window) != "Windows.UI.Core.CoreWindow" || start != 0 || Desktop.PlaceOf(window) is not { } place || !IsLarge(place)) return;
        beforeStart?.Dispose();
        beforeStart = new(ScreenOf(place));
        start = window;
        if (beforeStart.Take()) return;
        beforeStart.Dispose();
        beforeStart = null;
    }

    /// <summary>To the taskbar or back from there. Only the one in front goes with it: Win+D and the like minimise all of them at once.</summary>
    void Minimised(nint window, bool isBack)
    {
        if (!Settings.Current.Minimising || playing.Contains(window) || Night.IsGoing || Desktop.DoNotDisturb) return;
        if (isBack)
        {
            if (!IsApp(window) || Desktop.PlaceOf(window) is { } place && !IsLarge(place)) return;
            changedAt = Environment.TickCount64;
            Play(window, isBack: true);
        }
        else if (window == front.Window && IsLarge(front.Place))
        {
            var gone = front;
            front = default;
            changedAt = Environment.TickCount64;
            Leave(window, gone.Place, gone.IsFull, (cameBy[window] = cameBy.TryGetValue(window, out var way) ? way.Back() : Way.Next()), isMinimised: true);
        }
    }

    static Area ScreenOf(Area place)
    {
        var bounds = Desktop.MonitorAt((place.X + place.Width / 2, place.Y + place.Height / 2)).Bounds;
        return new(bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
    }

    /// <summary>With a title bar or a frame and no owner. So no menus, hints, splash screens, dialogs, or parts of Windows.</summary>
    static bool IsApp(nint window)
    {
        if (!IsWindowVisible(window) || GetAncestor(window, 2 /* root */) != window || GetWindow(window, 4 /* owner */) != 0) return false;
        if (!HasFrame(GetWindowLongW(window, -16), GetWindowLongW(window, -20))) return false;
        return ClassOf(window) is not ("Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow" or "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd");
    }

    static int ProcessOf(nint window)
    {
        GetWindowThreadProcessId(window, out int process);
        return process;
    }

    static string ClassOf(nint window)
    {
        var type = new StringBuilder(64);
        GetClassNameW(window, type, type.Capacity);
        return type.ToString();
    }

    internal static bool HasFrame(int style, int extended) =>
        (style & (0x00C00000 /* title bar */ | 0x00040000 /* can be resized */)) != 0 && (extended & (0x80 /* tool window */ | 0x20 /* lets the mouse through */ | 0x08000000 /* never active */)) == 0;

    internal static bool IsLarge(Area place) => place is { Width: >= 200, Height: >= 120 };

    /// <summary>With some room, but only on its own monitor.</summary>
    internal static Area Around(Area place, Area screen, int room)
    {
        int left = Math.Max(screen.X, place.X - room), top = Math.Max(screen.Y, place.Y - room);
        return new(left, top, Math.Min(screen.X + screen.Width, place.X + place.Width + room) - left, Math.Min(screen.Y + screen.Height, place.Y + place.Height + room) - top);
    }

    async void Play(nint window, bool isBack = false)
    {
        Prepare();
        if (!free.TryPop(out var stage)) return;
        playing.Add(window);
        var (how, from, dustFrom) = cameBy[window] = isBack && cameBy.TryGetValue(window, out var left) ? left.Back() : Way.Next();
        Action raise = () => { };
        Shot? was = null; // the screen without the app: one picture for all, as the app is there when it has moved
        BlurStage? before = null;
        try
        {
            long began = Environment.TickCount64, asked = began;
            for (bool again = true, first = true; again; first = false)
            {
                again = false;
                if (Desktop.PlaceOf(window) is not { } place) break;
                newest = (window, place);
                var over = raise;
                var enough = raise = Drop(place, 3000, all: isBack && Environment.TickCount64 - asked < Flight); // on a busy PC the cover of the animation takes its time
                over();
                await Dispatcher.Yield(DispatcherPriority.Send); // that comes first
                float scale = (float)Desktop.ScaleAt(place), radius = IsZoomed(window) ? 0 : 8 * scale;
                var screen = ScreenOf(place);
                var spot = Around(place, screen, 0);
                if (spot.Width < 2 || spot.Height < 2) break;
                if (was?.Place != screen)
                {
                    was?.Dispose();
                    if (ahead?.Place != screen || Environment.TickCount64 - aheadAt > Fresh) await looking;
                    if (beforeStart?.Place == screen) (was, beforeStart, start) = (beforeStart, null, 0);
                    else if (ahead?.Place == screen && Environment.TickCount64 - aheadAt <= Fresh) (was, ahead) = (ahead, null);
                    else
                    {
                        was = new(screen);
                        if (!was.Take()) break;
                    }
                }
                var (length, rate) = LengthOf(how);
                if (isBack) rate *= 2; // this happens often
                if (!first)
                {
                    // It has moved, as many do just after they have shown up. The old cover stays until the new one is there, or the app is seen in between.
                    Prepare();
                    if (free.TryPop(out var next)) (before, stage) = (stage, next);
                }
                var scene = Set(stage, how, was, screen, spot, from, dustFrom, length, scale, radius);
                covers[window] = stage;
                stage.StayAbove(window);
                await stage.Shown();
                _ = Task.Delay(300).ContinueWith(_ => dispatcher.BeginInvoke(enough)); // nobody sees it under there
                using var shot = new Shot(spot) { Only = IsSecret ? 0 : window };
                Parts? parts = null;
                bool looks = false, wasInFront = false, isCovered = false;
                bool Take()
                {
                    if (!shot.Take()) return false;
                    if (looks) parts = shot.Read(scale);
                    return true;
                }
                Task<bool>? taking = null; // nothing to picture before it is in front
                bool isSeen = false;
                try
                {
                    var clock = Stopwatch.StartNew();
                    for (bool fades = false; !isSeen || scene is not null || clock.ElapsedMilliseconds < length + (how == Opening.Deblur ? 0 : FadesOut);)
                    {
                        await Task.Run(DwmFlush); // until Windows has drawn a frame
                        stage.StayAbove(window);
                        if (before is not null)
                        {
                            await Task.Run(DwmFlush); // the new cover is really on the screen
                            Return(ref before);
                        }
                        if (!IsWindowVisible(window) || Desktop.PlaceOf(window) is not { } now) break;
                        if (now != place)
                        {
                            again = !isSeen && clock.ElapsedMilliseconds < Comes || Environment.TickCount64 - began < Settling;
                            break;
                        }
                        if (!isSeen)
                        {
                            // Often it is behind others at first, or under the Start menu it was started from. Until then its place looks as it was.
                            if (!IsSeen(window, place))
                            {
                                if (clock.ElapsedMilliseconds > Comes) break;
                                continue;
                            }
                            if (isBack && Environment.TickCount64 - asked < Flight) continue; // it is still on its way, and would be pictured small
                            if (isBack) raise(); // the rest of the screen lives on
                            isSeen = true;
                            began = Environment.TickCount64;
                            clock.Restart();
                            taking = Task.Run(Take);
                        }
                        if (taking is { IsCompleted: true } && !isCovered)
                        {
                            if (!taking.Result) break;
                            stage.Show(shot);
                            if (parts is not null) scene?.Look(parts);
                            // Not before Windows' own animation of a new window is over.
                            (parts, looks) = (null, scene?.IsLooking == true && clock.ElapsedMilliseconds > 200);
                            // One that has opened over it since would be in its picture, already finished.
                            isCovered |= newest.Window != window && newest.Place.Meets(place);
                            if (!isCovered) taking = Task.Run(Take);
                        }
                        if (scene is not null)
                        {
                            // It takes a while, so a click ends it, and so does another window that comes to the front.
                            nint front = GetForegroundWindow();
                            bool isInFront = front == window, isClicked = clock.ElapsedMilliseconds > 500 && Desktop.MouseButtonDown && Desktop.Mouse() is var (x, y) && new Area(x, y, 1, 1).Meets(place);
                            bool isUnwanted = isClicked || wasInFront && front != 0 && front != newest.Window && ProcessOf(front) != ProcessOf(window); // its own dialogs and further windows are fine
                            wasInFront |= isInFront;
                            if (isUnwanted || !scene.Move(clock.Elapsed.TotalMilliseconds * rate)) break;
                            continue;
                        }
                        double time = Math.Min(1, clock.Elapsed.TotalMilliseconds / length);
                        stage.Move(time);
                        if (time < 1 || how == Opening.Deblur || fades) continue;
                        fades = true;
                        raise();
                        stage.Fade(FadesOut);
                    }
                }
                finally { if (taking is not null) await taking; } // it still writes into the picture
            }
        }
        catch (Exception e) when (IsOfGraphics(e))
        {
            Forget(stage);
            stage = null;
        }
        finally
        {
            raise();
            was?.Dispose();
            playing.Remove(window);
            covers.Remove(window);
            Return(ref before);
        }
        Return(ref stage);
    }

    void Return(ref BlurStage? stage)
    {
        if (stage is null || !stages.Contains(stage)) return; // the graphics card has let go of it
        stage.End();
        free.Push(stage);
        stage = null;
    }

    /// <summary>The app that was here has just been closed. Windows fades it out for a moment, long enough for a picture of it.</summary>
    async void Leave(nint window, Area place, bool isFull, Way way, bool isMinimised = false)
    {
        long asked = Environment.TickCount64;
        Prepare();
        if (!free.TryPop(out var stage)) return;
        Action raise = () => { };
        try
        {
            var screen = ScreenOf(place);
            var spot = Around(place, screen, 0);
            raise = Drop(place, 3000, all: isMinimised); // the app is still in that picture
            await Dispatcher.Yield(DispatcherPriority.Send);
            using var shot = new Shot(spot);
            // Also from a moment ago: this one is too late, the app has gone already.
            if (spot is { Width: > 1, Height: > 1 } && (ahead is not null && Environment.TickCount64 - aheadAt <= Fresh && shot.Take(ahead) || shot.Take()))
            {
                float scale = (float)Desktop.ScaleAt(place);
                var how = way.How;
                var (length, rate) = LengthOf(how);
                var scene = Set(stage, how, null, screen, spot, way.From, way.Dust, length, scale, isFull ? 0 : 8 * scale);
                stage.Show(shot);
                double all = Length;
                if (scene is not null)
                {
                    scene.Hold();
                    var parts = await Task.Run(() => shot.Read(scale));
                    all = scene.TakeApart(parts);
                    scene.Move(all); // all of it is there before the curtain opens
                    rate *= 2; // nobody waits for it, but it shouldn't be in the way for long
                }
                else stage.Move(1);
                await stage.Shown();
                if (isMinimised) await Task.Delay((int)Math.Max(0, asked + Flight - Environment.TickCount64));
                raise();
                var clock = Stopwatch.StartNew();
                for (double left = 1; left > 0 && !playing.Contains(window) /* it is back already */;)
                {
                    await Task.Run(DwmFlush);
                    double gone = clock.Elapsed.TotalMilliseconds;
                    left = scene is null ? 1 - gone / length : all - gone * rate;
                    if (scene is null) stage.Move(Math.Max(0, left));
                    else scene.Move(Math.Max(0, left));
                }
            }
        }
        catch (Exception e) when (IsOfGraphics(e))
        {
            Forget(stage);
            return;
        }
        raise();
        stage.End();
        free.Push(stage);
    }

    /// <summary>In ms, and how fast the time of a <see cref="Scene"/> passes.</summary>
    static (int Length, double Rate) LengthOf(Opening how)
    {
        int length = LengthAt(Settings.Current.OpeningSpeed);
        return (how == Opening.Dust ? length * 2 : length, (double)Length / length);
    }

    static Edge DustFrom => Settings.Current.DustFrom is var from && from == DustEdge.Random ? (Edge)Random.Shared.Next(4) : (Edge)from;

    /// <param name="was">Null for an app that has been closed.</param>
    /// <returns>Those that take their time.</returns>
    static Scene? Set(BlurStage stage, Opening how, Shot? was, Area screen, Area spot, Place from, Edge dustFrom, int length, float scale, float radius)
    {
        var hidden = Around(spot, screen, (int)((how == Opening.Dust ? 190 : 90 /* for the shadow */) * scale));
        switch (how)
        {
            case Opening.Build or Opening.Blueprint: return stage.Play(how, was, screen, spot, hidden, scale, radius);
            case Opening.PullOut: stage.Pull(was, screen, spot, hidden, from, 70 * scale, radius); break;
            case Opening.Dust: stage.Dust(was, spot, hidden, dustFrom, scale, radius); break;
            default: stage.Deblur(was, spot, length, 34 * scale, radius); break;
        }
        return null;
    }

    /// <summary>In milliseconds. The file may have been edited.</summary>
    internal static int LengthAt(int speed) => Length * 100 / Math.Clamp(speed, Settings.SlowestOpening, Settings.FastestOpening);

    /// <summary>One that opens behind others isn't animated, or those would be blurred.</summary>
    static bool IsSeen(nint window, Area place) => GetAncestor(WindowFromPoint(new() { X = place.X + place.Width / 2, Y = place.Y + place.Height / 2 }), 2 /* root */) == window;

    delegate void WinEventProc(nint hook, uint what, nint window, int part, int child, uint thread, uint time);
    struct POINT { public int X, Y; }

    [DllImport("user32")] static extern nint SetWinEventHook(uint from, uint to, nint module, WinEventProc called, int process, uint thread, uint flags);
    [DllImport("user32")] static extern bool UnhookWinEvent(nint hook);
    [DllImport("dwmapi")] static extern int DwmFlush();
    [DllImport("user32")] static extern int GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32")] static extern bool GetWindowRect(nint window, out Desktop.RECT at);
    [DllImport("user32")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern bool IsZoomed(nint window);
    [DllImport("user32")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] static extern nint GetAncestor(nint window, int which);
    [DllImport("user32")] static extern nint GetWindow(nint window, int which);
    [DllImport("user32")] static extern int GetWindowLongW(nint window, int index);
    [DllImport("user32")] static extern nint WindowFromPoint(POINT at);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint window, StringBuilder name, int size);
}

/// <summary>A picture of one place of the screen, taken anew as often as wanted into the same memory.</summary>
sealed unsafe class Shot : IDisposable
{
    readonly nint memory, bitmap, before;
    [DllImport("user32")] static extern bool PrintWindow(nint window, nint into, uint how);
    public Area Place { get; }
    public nint Pixels { get; }
    /// <summary>In tests the stage would be in the picture: then this window alone.</summary>
    public nint Only { get; init; }

    public Shot(Area place)
    {
        Place = place;
        memory = CreateCompatibleDC(0);
        var about = new BITMAPINFO { Size = 40, Width = place.Width, Height = -place.Height /* from the top */, Planes = 1, Bits = 32 };
        bitmap = CreateDIBSection(memory, ref about, 0, out nint pixels, 0, 0);
        (Pixels, before) = (pixels, SelectObject(memory, bitmap));
    }

    /// <summary>False when the screen can't be read now.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)] // or it is slow for the first pictures
    public bool Take()
    {
        if (bitmap == 0) return false;
        nint screen = GetDC(0);
        bool told = Only != 0 ? PrintWindow(Only, memory, 2 /* also what the graphics card draws */) : BitBlt(memory, 0, 0, Place.Width, Place.Height, screen, Place.X, Place.Y, 0x00CC0020 /* copy */);
        ReleaseDC(0, screen);
        // The screen has no transparency, and leaves 0 there.
        var all = MemoryMarshal.Cast<int, System.Numerics.Vector<int>>(new Span<int>((void*)Pixels, Place.Width * Place.Height));
        var solid = new System.Numerics.Vector<int>(unchecked((int)0xFF000000));
        for (int i = 0; i < all.Length; i++) all[i] |= solid;
        for (int i = all.Length * System.Numerics.Vector<int>.Count; i < Place.Width * Place.Height; i++) ((int*)Pixels)[i] |= unchecked((int)0xFF000000);
        return told;
    }

    /// <summary>A part of another picture. False when it isn't in there.</summary>
    public bool Take(Shot from) => from.Place.X <= Place.X && from.Place.Y <= Place.Y && from.Place.X + from.Place.Width >= Place.X + Place.Width && from.Place.Y + from.Place.Height >= Place.Y + Place.Height
        && BitBlt(memory, 0, 0, Place.Width, Place.Height, from.memory, Place.X - from.Place.X, Place.Y - from.Place.Y, 0x00CC0020);

    /// <summary>What is in it.</summary>
    public Parts Read(float scale) => Parts.Read(new((void*)Pixels, Place.Width * Place.Height), Place.Width, Place.Height, scale);

    public void Dispose()
    {
        SelectObject(memory, before);
        if (bitmap != 0) DeleteObject(bitmap);
        DeleteDC(memory);
    }
}
