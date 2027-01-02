# dyna mind map. for AI, not people. at-sign after a name: line in its own file, or File:line. filled by tools/CodeMap.cs (GONE => fix the name here)
legend: S.=Settings  UIA=UI Automation  !=trap learnt the hard way  ~>=calls/leads to  LAD=%LOCALAPPDATA%\Dyna  tick=60ms UI thread
use: find feature line -> jump. full behaviour text: FEATURES.md same heading. why: ARCHITECTURE.md. all symbols: CODEMAP.md

## spine
loop: App.Tick@412 -> List<IslandItem> -> IslandWindow.Show@172 -> IslandWindow.Fill@215 (switch per item type) -> Slot (Slot.Change@137 animates swap, Slot.Swap@129 other view)
new island kind = record in IslandItem.cs + view : IIslandView@Slot:8 + case in Fill + items.Add in Tick + Clicked/own event wired in App.Create@741 + status refresh in IslandWindow.Update@407
window: new per opening App.Create@741, App.Leave@885 ends it. !finished animations hold state, never reuse
timing rules, pure+tested: EdgeTrigger@Triggers:6 50ms rest, Stay@Triggers:18 400ms after mouse / 4s announced, Presence@Triggers:71 8s after pause, Repeats@Triggers:88 10s, Arrivals@Triggers:122 2s, Announcer@Triggers:154, Glance@Triggers:55
where: Place@9 Place.IsAsked@28; !atEdge needs over==null, so an island under the mouse blocks opening by edge
quiet (game/film/fullscreen): Desktop.DoNotDisturb@42, checked 1/s
!button in top 52px of a frameless window drags it unless named in Frameless.Apply@28
settings: Settings@34 %APPDATA%\Dyna\settings.json; new one = property there + Row in SettingsWindow page. pages: SettingsWindow.General@93 SettingsWindow.Customisation@182 (list) -> SettingsWindow.Parts@171 SettingsWindow.AudioPage@539 SettingsWindow.Notifications@554 SettingsWindow.Bluetooth@693 SettingsWindow.Extensions@753 SettingsWindow.WhatsAppPage@907 SettingsWindow.PerformancePage@943 SettingsWindow.Updates@987 ; ScreenTimePage.cs + Phone/PhoneRows.cs are partials
rows: CardWindow.Row@211 CardWindow.Choice@28 (!>5 options + note => below:true, else the note is squeezed to nothing) CardWindow.Switch@198 CardWindow.Pictures@47
motion: Motion@40 springs, Motion.Off@49 = Windows' animations off. icons Glyph.Make@55 (E708 moon E7ED bell-off EA8F bell E916 stopwatch E718/E77A pin/unpin)
exit: App.OnExit@893 must give back: notification box, call windows, Clock's timer, muted ring

## islands
status sleek StatusView@9 StatusIcons@9 ; expanded=ControlPanel@12 ControlPanel.Act@94 (top row) ControlPanel.Key@103 (toggles) ControlPanel.Arrange@65 widths 380/slim 330, PanelEditor.PanelWidth@13 must match; opened by App.OpenPanel@707 closed App.CloseStatus@704 (place=whose place it took)
audio AudioView@10 AudioView.SetOpenness@110 one spring for all; AudioView.SleekFor@90 width; sources AudioSources@4 <- Player@Media:52 (SMTC) + Vlc@Media:312 + BrowserTabs@14 ; shorts/reels: page.js.isShort (by address) -> Media.Short -> BrowserTabs.Wanted, S.ShortVideos off
 !Chrome tells new song up to 20s late => Player.Look@Media:123 polls names 2/s. hidden while its window is seen: OnScreen.Look -> AudioSources.Look, S.OnlyUnseenAudio. font of islands: IslandFont.Make (composite: scale + line height + fallback), res IslandFont/IslandDigits, S.Font S.Fonts ; !never hardcode a font in an island. bars: Bars.Move <- Hearing.Now (loopback + Spectrum, 6 parts) or Loudness, S.Bars ; demo BarsDemo. !media session answers may be null after wake-up => crash; App.StartAgain restarts after a crash. !VLC: send, never post, WM_APPCOMMAND (crash)
 loop 3 ways AudioView.OnLoop@139 -> page.js / SMTC repeat / AudioSources.Rewind@82. mute key pauses MutePause.Tick@22
notification NoticeView@9 NoticeView.Show@44 (bubble in focus) <- Inbox@Notices:57 Inbox.Tick@Notices:101 Inbox.Read@Notices:259 ; queue App.waiting@55 ; mute Settings.MuteKey@72 Settings.IsMuted@73 exact app+title ; open like Windows NoticeOpen.Open@22 (wpndatabase.db launch args)
 !box = signal: ShellExperienceHost window uncloaks; hung SEH => nothing arrives, restart it. !listener event needs package identity => poll. buttons only while box open Inbox.Press@Notices:132
 bell list RecentView@9 Inbox.Recent@Notices:311
timer TimerView@14 <- ClockTimers@31 ClockTimers.Read@90 ClockTimers.Act@176 ; shown rules App.TickTimers@669 Settings.PinTimer@69 Settings.ClockInDyna@65
 !Clock lists timers only on Timer page + not minimised => ClockTimers.remembered@43. English names only ClockTimers.Timer@153 ClockTimers.Duration@168
 !floating mini timer: no UIA, no CoreWindow, untitled frame => ClockTimers.FloatingTimers@131 hidden at -20000. !-32000 = minimised, never park there
 !FocusSessionManager tells only on/off; pause = off; end = pause then ResetButton. registry focusactivesessions blob useless
sensor SensorView@13 SensorWatch@Sensors:67 SensorLog@Sensors:45 ; mic stop = session mute, Windows persists it => Settings.Microphones@179
ram/battery alerts HeatWatch.Tick@Heat:24 S.MemoryAlerts S.BatteryAlerts Desktop.MemoryUsed@112 (battery steps as 100-left)
heat/fans HeatWatch@Heat:10: StepLog@Heat:58: <- IHeat@IExtension:35: (ASUS AsusExtension.Sense@67) S.HotCpu S.FanAlert ; asked: SetupWindow, FansAsk@8 ; !no laptop tells max rpm => user types it, never learn or guess it
charging/devices ArrivalView@10 Orbit@7 Devices@111 (!DeviceWatcher filter IssueInquiry:=False)
share Phone/: Sharing@29 ShareView@11 DragWatch@20 Dragged@14 Phones@36 LocalSend@20 ObexPush@11
focus: Settings.FocusNow@63 = own switch || ClockTimers.WindowsFocus@36 ; bell 1.5s, audio bars only, sensors signs only, timer without name
pinned/on empty desktop: S.PinStatus S.StatusOnDesktop -> Desktop.IsBare@266 -> App.Tick@412 keeps/kept ; App.RefreshNowAndThen@730 (Status.Read = 20ms cpu, never 1/s all day). !kept island never gone => update + other monitor handled by kept ; with Start menu: S.StatusWithStart Desktop.StartMenu@251 in App.Tick (!start menu is drawn above everything, hides bottom-centre island)
one island: S.OneIsland -> IslandWindow hull + Lines@10 (Lines.Pack@31 places, pure+tested) ; Slot part=true: no shape ; Slot.Final@45 Motion.GoesTo@191 ; App.Tick On()/slid mouse rules ; KeyAt nearest part. !pack final sizes, never the moving ones
size/length per kind: S.IslandSizes S.IslandLengths Settings.ScaleOf@56 Settings.LengthOf@57 -> IslandWindow.Fill@215 -> Slot.Zoom@94 (LayoutTransform) Slot.Length@68 Slot.Share@79 (inherited) -> Spread@11 (Far = first part at the end), AudioView.SleekFor@90 ; Slot.Settle@107 glides ; too large => Viewbox Holder shrinks the row ; CardWindow.Percent@111 ; notifications length = NoticeSize.Length
theme Theme.Apply@24 Theme.Accents@18 keys Accent AccentFaint IslandBack IslandEdge IslandMuted IslandTray. liquid: IslandWindow.Glaze@127 -> LiquidGlass.Look@177 (BitBlt, minus own drawing) -> LiquidLens.Take@34 LiquidLens.Soften@99 LiquidLens.Draw@222 ; !LayoutUpdated wakes it, never subscribe Rendering for good (WPF then draws always). !XAML must use DynamicResource: styles freeze StaticResource brushes. Good(green)=battery/charging, not accent. no light mode: views hold own whites

app opening: S.Opening -> Openings.Apply@72 own thread, Openings.OnEvent@163 (WinEvent shown/uncloaked) -> Openings.Play@396 loop Shot.Take@Openings:671 -> BlurStage BlurStage.Show@240 (blur = BlurStage.Deblur@129, cloth = BlurStage.Pull@167 BlurStage.Move@220 -> PullOut.Lines@Warp:50 pure+tested, always as from the bottom, PullOut.Turn@Warp:24 for other edges = Turned() in the shader, keep both alike; PullOut.Next@Warp:21 which place S.PullEdge S.PullSpot S.PullRandom S.PullLeftOut, Warp.Draw@211 D3D by vtable number) ; random: Openings.Next@31 S.OpeningLeftOut, Openings.cameBy = same way back ; S.OpeningSpeed Openings.LengthAt@627 ; new look = value in Opening + other PullOut.Lines or visuals ; dust = BlurStage.Dust@203 Warp.DrawDust@223 (grains in shader) ; build/blueprint = BlurStage.Play@189 -> Scene@19: Building@15 Drafting@10 <- Parts.Read@BuildPlan:24 (pixels only) Parts.IsSettled@BuildPlan:13 BuildPlan.Make@188 pure+tested ; closing = Openings.Leave@547 (hidden event of the front app, shot within 30ms), Scene.TakeApart@67 then time runs down: every Move must work backwards ; !fresh browsers shown behind others 50ms, Start menu covers all: wait IsSeen 800ms, Openings.OnStart@322 picture before menu ; several at once: Openings.Prepare@114 stage per app, share BlurStage.Card ; !fullscreen stage = quiet mode unless NonRudeHWND ; !WPF alias Wpf, Media is Dyna's class ; !Warp texture shared with others: never clear it ; !BlurStage capture-excluded: test with isSecret:false. !PropertyValue boxed by Windows only. !one DispatcherQueue per thread ; !BitBlt of the screen = 25-60 ms, app seen that long; !a new composition window = 50-90 ms until shown: curtain BlurStage.Hang@260 BlurStage.Drop@278 (cloaked, ready) from Openings.Glimpse@247 (click) ; card of the screen Card.Driving, !not the default one ; Openings.Minimised@339 (!windows' own flight 170ms: curtain over all, then play) ; Openings.Expect@207 has it before the app shows, Openings.Rehearse@127 at the start

## calls
types Call@Calls:19 CallStage@Calls:11 CallAct@Calls:14 ; current App.CurrentCall@626 App.Calling@38 (ICalls@WebCalls:8 CallWindows@Calls:234 x2, WebCalls@24)
desktop WhatsApp/Telegram: CallWindows.Tick@Calls:284 CallWindows.Hide@Calls:330 (alpha0 + -20000 + off taskbar) CallWindows.Read@Calls:364 CallWindows.Do@Calls:621 ; readers CallLayout.Read@Calls:82 TelegramLayout.Read@Calls:147 ; per app CallApp@Calls:182
 !WhatsApp may accept End and ignore it => retry x3. !small form lacks hangup => CallWindows.Grow@Calls:611 keep large, CallWindows.PressAt@Calls:763. !Qt: don't move Telegram off screen (CallApp MovesAway)
view CallView@9 CallScreen@9 LivePicture@12 (DWM thumbnail) ; time from the app itself CallLayout.Duration@Calls:69, words like Connecting CallLayout.IsWaiting@Calls:66
web: calls.js.callIn@97 calls.js.act@158 calls.js.film@134 (jpeg 12/s) calls.js.dial@199 -> background.js -> DynaLink -> pipe BrowserTabs.Serve@77 -> WebCalls.Update@43 ; WebFilm@WebCalls:163
background WhatsApp WebWhatsApp@18 WebWhatsApp.Start@107 WebWhatsApp.Take@236 msgs ; memory WebWhatsApp.Fit@195 low level when WebWhatsApp.Rests@192 (338->153MB on sign-in page, scripts full speed) ; App.Tidy every 10min, 1min after start, 5s after settings close: .NET 88->47MB in 11ms + WebWhatsApp.Tidy (page gc, then Normal->Low). !Low acts only when set, setting Low twice does nothing ; click on a message: App.OpenNotice@873 -> WhatsAppLink.Open@53 WhatsAppLink.Decide@24 -> WebCalls.Show@88 webshow (ext 1.11) or page
 !needs autoplay flag or call hangs in Connecting. !2nd renderer = WhatsApp's service worker, can't drop. !NotificationReceived lacks service worker ones (calls) => WebWhatsApp.TakeNotices@48 + WebWhatsApp.Tell@275, else own box bottom right. !permission never asked by itself => SetPermissionState. !first start without it => WhatsApp saves messages off (sound+calls stay on) => WebWhatsApp.TurnOn@59 once. double sound: own one ended while browser has it: WebWhatsApp.Tick@97 WebWhatsApp.Next@91 by WebCalls.TellsInBrowser@109 (ext >=1.10 sends webwhatsapp open+notices, again at hello); browser may not notify or old ext => runs muted, WebCalls.IsInBrowser@106. doubles: Copies@Triggers:101: App.Arrive@63. !suspend kills calls. !one --disable-features list, last wins
ringtone Ringtone.Tick@17 mutes app by ICalls.AppProcess@WebCalls:17 ; browser 0 => never muted
history CallHistory@16 RecentCallsView@10 LAD\recent-calls.json ; back WebCalls.Dial@112 (WhatsApp); Telegram only opens the app
phone link calls: deliberately dropped Inbox.IsCopiedCall@Notices:308 ; plan = take its toast's Answer/Decline via Inbox.Press@Notices:132, needs one real call to see it
diagnose: S.CallNotes -> LAD\calls.txt

## sleep, power, stanex
Night.Begin@125 covers + IFading@Dust:6 ; ways Fading.Make@Fadings:35 Nightfall Dust Fadings Movings Spreadings ; Night.Darken@241 !stop drawing when dark, else standby drains ; lid: Lid.Hold@40 (action=nothing before shutdown/hibernate, else standby wins the race) Lid.GiveBack@60 Lid.Late@91 + Night.Hurry@167 ; what happened: LAD\Dyna\power.txt ; Esc = hotkey id 2 Night.Quit@345
wake (same look+seed backwards) Night.ScreenOff@144 Night.ScreenOn@175 Night.Wake@275 ; covers capture-excluded 0x11 ; after hibernation Night.HandOver@297 waits event Local\Stanex.Covering max 8s
real Controls.Sleep@102 (!modern standby: SetSuspendState hibernates => monitor off) Controls.Hibernate@162 Controls.ShutDown@128
Windows' own entries SleepWatch@16 hooks only while Start/Win+X/Alt+F4 in front ; buttons PowerButton@15 <-> service ButtonService@16 ButtonActions@Buttons:24 (!must give buttons back always)
StanexSetup@13 StanexSetup.Update@64 StanexSetup.SetShell@27 StanexSetup.StartedSince@131 (Kernel-Boot 27: 0 cold 1 fast startup 2 hibernate; sleep none)

## data, system
screen time ScreenTime@281 Journal@ScreenTime:148 DayUse@ScreenTime:29 Drain@ScreenTime:249 LAD\screentime 30 days ; !names+places only, never pixels ; time machine DeskHistory@55 DeskView@8 LaneView@13 TimeMachineWindow@13
brands ExtensionList@Extensions:15 IExtension@7 Dyna.Asus/Lenovo/Hp/Samsung ; admin helper Dyna.Power Firmware@9 PowerHelper@12 ; fallback WindowsModes@7
quick settings Controls@11 ; Win32 Desktop@13 Desktop.HideBox@185 Desktop.MemoryOf@543 (private RAM; !PrivateMemorySize64 = commit, 2x too much) Meter@SettingsWindow:1025
updates: Dyna.Setup (net48, carries Dyna.exe + runtime\<.NET>) ; Installer.SmallUpdate@23 Installer.Copy@97 (runtime first, exe last) Installer.CleanUp@86 ; !never change repo name, asset name Dyna.exe, install path, Quit/Settings signals: old versions need them (ARCHITECTURE "Updates and old versions") ; !new SDK in global.json = 85 MB for everybody ; Settings.Read@227 drops only unknown choices
setup SetupWindow@13 PcCheck@12 Installer@13 ; update Updater.Start@29 Updater.Look@49 GitHub.Latest@27 GitHub.Download@55 sha256 ; browser ext BrowserSetup.Register@24 guide BrowserWindow@11 ; old ext: BrowserTabs.Checked@44 <- BrowserSetup.IsOld@41 -> App.RemindToReload@369 (!bump manifest.json version with every ext change) ; Dyna.Unins

## work
test: Dyna.Tests (no args all; `clock` = live Clock app, rings/starts sessions, reset after). !run the built exe with args, dotnet run may drop them
release: bump <Version> in Directory.Build.props, (try first: push a branch test/x, runs tools/jump.ps1 without publishing) push, tag vX.Y.Z -> .github/workflows -> GitHub release -> installed copies within 1h
!user can't update to the same number. !WPF single instance: dev copy exits while the installed one runs => render views off-screen instead, look at the picture
!Snipper stays above Dyna and may capture it: islands never capture-excluded, only Night's covers and the LiquidGlass window below the islands
docs to touch per change: FEATURES (always), README (user sees it), ARCHITECTURE (new file/why), here (new symbol/trap), then the tool
