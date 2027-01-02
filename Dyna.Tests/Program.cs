using System.Net.Http;
using Dyna.App.Phone;
using System.IO;
using Dyna.App;
using Rect = System.Windows.Rect;
using Size = System.Windows.Size;
using Dyna.Extensions;

int failures = 0;
void Check(bool ok, string what)
{
    if (!ok) failures++;
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")}  {what}");
}

foreach (var (seconds, bounce) in new[] { (0.42, 0.28), (0.26, 0.0), (0.72, 0.2) })
{
    var e = new SpringEase(seconds, bounce);
    double peak = Enumerable.Range(0, 1001).Max(i => e.Ease(i / 1000.0));
    Check(Math.Abs(e.Ease(0)) < 1e-6 && Math.Abs(e.Ease(1) - 1) < 0.005 && (bounce == 0 ? peak <= 1 : peak is > 1 and < 1.15), $"spring with bounce {bounce} starts at 0, settles at 1");
}

var edge = new EdgeTrigger();
Check(!edge.ShouldOpen(true, 0) && !edge.ShouldOpen(true, 40) && edge.ShouldOpen(true, 60), "opens after resting at the edge, at the next look");
Check(!edge.ShouldOpen(false, 180) && !edge.ShouldOpen(true, 240), "passing the edge starts over");

var stay = new Stay(0, announced: false);
Check(!stay.ShouldLeave(true, 1000) && !stay.ShouldLeave(false, 1399) && stay.ShouldLeave(false, 1400), "leaves 400 ms after the mouse");
stay = new Stay(0, announced: true);
Check(!stay.ShouldLeave(true, 100) && !stay.ShouldLeave(false, 3999) && stay.ShouldLeave(false, 4000), "an announcement stays 4 s, also when the mouse brushes it");

Check(Inbox.IsCopiedCall("Microsoft.YourPhone_8wekyb3d8bbwe!YourPhoneNotifications_org.telegram.messenger", ["Telegram", "Someone", "Incoming call"]), "a call Phone Link copies from the phone is left out");
Check(!Inbox.IsCopiedCall("Microsoft.YourPhone_8wekyb3d8bbwe!YourPhoneNotifications_org.telegram.messenger", ["Someone", "Missed call"]) && !Inbox.IsCopiedCall("Telegram.Desktop", ["Incoming call"]), "but not its messages, nor the call of an app on the PC");

var unpacked = Path.Combine(Path.GetTempPath(), $"dyna-temp-{Guid.NewGuid():N}");
foreach (var version in new[] { "now", "old", "used" }) File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(unpacked, ".net", "Dyna", version)).FullName, "a.dll"), "");
Installer.CleanTemp([unpacked, Path.Combine(unpacked, ".net")]);
bool leftAlone = Directory.GetDirectories(Path.Combine(unpacked, ".net", "Dyna")).Length == 3;
using (File.OpenRead(Path.Combine(unpacked, ".net", "Dyna", "used", "a.dll"))) Installer.CleanTemp(["", unpacked, Path.Combine(unpacked, ".net", "Dyna", "now") + "\\"]);
Check(leftAlone && Directory.GetDirectories(Path.Combine(unpacked, ".net", "Dyna")).Select(Path.GetFileName).Order().SequenceEqual(["now", "used"]), "older versions' libraries are cleared out of Temp, but not its own nor those in use, and nothing when it runs from elsewhere");
Directory.Delete(unpacked, true);

// Liquid glass, on a grey screen with a white half.
int Grey(int v) => v << 16 | v << 8 | v;
int Over(int under, int drawn) { int o = 0; for (int s = 0; s <= 16; s += 8) o |= ((under >> s & 255) * (255 - (int)((uint)drawn >> 24)) / 255 + (drawn >> s & 255)) << s; return o; }
int glassTint = LiquidLens.Tint << 24 | 0x020202;
Check(new[] { 0, 0x336699, 0xFFFFFF, 0x10F080 }.All(c => { int back = LiquidLens.Without(Over(c, glassTint), glassTint); return new[] { 0, 8, 16 }.All(s => Math.Abs((back >> s & 255) - (c >> s & 255)) <= 2); }), "the island's own tint is taken off the picture of the screen again");
Check(LiquidLens.Bend(0) == 1 && LiquidLens.Bend(1) == 0 && Enumerable.Range(0, 100).All(i => LiquidLens.Bend(i / 100.0) >= LiquidLens.Bend((i + 1) / 100.0)), "liquid glass bends most at its edge, and not at all inside");
Check(new[] { 0.0, 0.3, 0.7, 1 }.All(b => b * (1 - LiquidLens.Tint / 255.0) * (1 - LiquidLens.Shade(b)) <= 0.401), "over anything as bright as white, it stays dark enough for white text");
var lens = new LiquidLens(200, 80);
var behind = Enumerable.Range(0, 200 * 80).Select(i => Grey(i % 200 < 100 ? 40 : 255)).ToArray();
Check(lens.Take(behind, 0, 0, 200, 80, null, []) == 200 * 80 && lens.Take(behind, 0, 0, 200, 80, null, []) == 0, "the same picture again is no change, so the glass can rest");
var letters = new int[200 * 80]; for (int y = 30; y < 50; y++) for (int x = 20; x < 60; x++) letters[y * 200 + x] = unchecked((int)0xFFFFFFFF);
var withLetters = behind.Select((p, i) => Over(p, letters[i])).ToArray();
lens.Take(withLetters, 0, 0, 200, 80, null, []); // caught in the picture while the island was moving
int again = lens.Take(withLetters, 0, 0, 200, 80, letters, [(0, 0, 200, 80)]);
Check(again > 0 && lens.Take(withLetters, 0, 0, 200, 80, letters, [(0, 0, 200, 80)]) == 0, "the island's own text is taken out again, and then the glass can rest");
lens.Soften(0, 0, 200, 80, 4);
var glassy = new int[200 * 80];
unsafe { fixed (int* to = glassy) lens.Draw(to, 200, 0, 0, 200, 80, 20, 20, 180, 60, 20, 1, 0.3, 1); }
int Blue(int x, int y) => glassy[y * 200 + x] & 255;
Check(glassy[0] == 0 && (uint)glassy[40 * 200 + 100] >> 24 == 255 && Blue(45, 40) < 60 && Blue(140, 40) is > 150 and < 190, "it is drawn within its rounded edge, darkened, with what is behind where it belongs");

CallHistory.File = Path.Combine(Path.GetTempPath(), $"dyna-calls-{Guid.NewGuid():N}.json");
var history = CallHistory.Load();
var day = new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
Call Ringing(string name, string app = "WhatsApp") => new(app, name, false, CallStage.Ringing, false, null, null, true);
Call Talking(string name, string app = "WhatsApp") => new(app, name, false, CallStage.Talking, true, false, 1, true);
PastCall? Through(params Call?[] calls) { PastCall? last = null; foreach (var c in calls) last = history.Track(c, day) ?? last; return last; }
Check(Through(Ringing("Ann"), Ringing("Ann"), null) is { How: CallEnd.Missed, Name: "Ann", App: "WhatsApp" }, "a call that only rang was missed");
Check(Through(Ringing(""), Talking("Ann"), null) is { How: CallEnd.Answered, Name: "Ann" }, "one that was answered, with the name it got later");
Check(Through(Talking("Bob", "Telegram"), null) is { How: CallEnd.Made, App: "Telegram" }, "one that never rang was made from here");
history.Track(Ringing("Cy"), day); history.Declined();
Check(history.Track(null, day) is { How: CallEnd.Declined } && history.Track(null, day) is null, "one declined is not missed, and each is kept once");
Check(CallHistory.Load().All.Select(c => c.Name).SequenceEqual(["Cy", "Bob", "Ann", "Ann"]), "kept on disk, newest first");
for (int i = 0; i < 60; i++) Through(Ringing($"P{i}"), null);
Check(history.All.Count == 50 && history.All[0].Name == "P59", "at most the last 50");
File.Delete(CallHistory.File);

Check(SleepWatch.ActOf("Sleep") == PowerAct.Sleep && SleepWatch.ActOf("&Hibernate") == PowerAct.Hibernate && SleepWatch.ActOf("Sh&ut down") == PowerAct.ShutDown && SleepWatch.ActOf("Update and shut down") == PowerAct.UpdateAndShutDown, "knows Windows' Sleep, Hibernate and Shut down by its own words");
Check(SleepWatch.ActOf("Restart") is null && SleepWatch.ActOf("Sign out") is null && SleepWatch.ActOf("Shut down or sign out") is null, "and leaves Restart and the rest to Windows");

var notesBefore = CallWindows.NotesFile;
CallWindows.NotesFile = Path.Combine(Path.GetTempPath(), $"dyna-notes-{Guid.NewGuid():N}", "calls.txt");
CallWindows.AppendNotes(new string('x', 300_000));
CallWindows.AppendNotes("newest");
Check(File.ReadAllText(CallWindows.NotesFile) == "newest" && new FileInfo(Path.ChangeExtension(CallWindows.NotesFile, ".old.txt")).Length == 300_000, "full call notes are moved aside, and the newest are kept");
Directory.Delete(Path.GetDirectoryName(CallWindows.NotesFile)!, true);
CallWindows.NotesFile = notesBefore;

var web = WebCalls.Instance;
var webAsked = new List<string>();
System.Text.Json.JsonElement Web(string json) => System.Text.Json.JsonDocument.Parse(json).RootElement;
web.Update("1.7", Web("""{"stage":"ringing","name":"Ann","status":"","canMute":true,"muted":false}"""), webAsked.Add);
Check(web.Current is { App: "WhatsApp", Name: "Ann", Stage: CallStage.Ringing, Since: null }, "a WhatsApp Web call rings in the island");
web.Do(CallAct.Accept); web.Do(CallAct.Decline);
Check(webAsked.SequenceEqual(["accept", "decline"]), "and its buttons are pressed in the page");
web.Update("1.7", Web("""{"stage":"talking","name":"Ann","status":"Connecting...","canMute":true,"muted":true}"""), webAsked.Add);
Check(web.Current is { Stage: CallStage.Talking, Since: null, Status: "Connecting...", Muted: true }, "while it connects, the page's words in place of a time");
web.Update("1.7", Web("""{"stage":"talking","name":"Ann","status":"0:05","canMute":true}"""), webAsked.Add);
Check(web.Current is { Since: { } since, Status: null } && Math.Abs(Environment.TickCount64 - since - 5000) < 1000, "then the time the page shows");
web.Gone("1.");
Check(web.Current is null, "and nothing once its browser has gone");
web.Update("1.8", Web("""{"stage":"ringing","name":"Bo","video":true}"""), _ => { });
var ringingVideo = web.Current;
web.Update("1.8", Web("""{"stage":"talking","name":"Bo","video":true,"status":"0:01"}"""), _ => { });
Check(ringingVideo is { IsVideo: true, Name: "Bo" } && web.Current is { IsVideo: false, Stage: CallStage.Talking }, "a video call rings as one, and is a voice call until pictures of its video come");
var frameEncoder = new System.Windows.Media.Imaging.JpegBitmapEncoder();
frameEncoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(System.Windows.Media.Imaging.BitmapSource.Create(16, 9, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, new int[16 * 9], 64)));
var jpeg = new MemoryStream(); frameEncoder.Save(jpeg);
web.Frame("1.8", jpeg.ToArray());
Check(web.Current is { IsVideo: true, Film.IsComing: true } && WebFilm.Decode([1, 2, 3]) is null, "then its video is in the island, and a broken picture is left out");
web.Gone("1.");
web.Update("1.9", Web("""{"stage":"talking","name":"Cy","status":"0:01"}"""), _ => { });
web.Photo("1.9", frameEncoder.Frames[0]);
web.Update("1.9", Web("null"), _ => { });
web.Update("1.9", Web("""{"stage":"talking","name":"Cy","status":"0:01"}"""), _ => { });
var sameFace = web.Current?.Photo;
web.Update("1.9", Web("null"), _ => { });
web.Update("1.9", Web("""{"stage":"talking","name":"Di","status":"0:01"}"""), _ => { });
Check(sameFace is not null && web.Current is { Name: "Di", Photo: null }, "who calls again has their face again, and nobody else has it");
web.Gone("1.");
var opened = new List<string>();
web.Open = address => { opened.Add(address); return true; }; // never a real browser in a test
Check(web.Dial("Ann B", false) && opened is ["https://web.whatsapp.com/#dyna-call=Ann%20B"] && !web.Dial("", false), "without a browser that has the extension running, WhatsApp Web is opened to call");
var toPlain = new List<string>(); var toWhatsApp = new List<string>();
web.Browser("2.", m => toPlain.Add(System.Text.Json.JsonSerializer.Serialize(m)));
web.Browser("3.", m => toWhatsApp.Add(System.Text.Json.JsonSerializer.Serialize(m)));
web.HasWhatsApp("3.");
Check(web.Dial("Ann B", false) && toWhatsApp is ["{\"type\":\"webdial\",\"name\":\"Ann B\",\"video\":false}"] && toPlain.Count == 0, "calling back goes to the browser where WhatsApp Web is open");
var browserChanges = 0; web.BrowsersChanged += () => browserChanges++;
Check(web.IsInBrowser(except: "wv.") && !web.IsInBrowser(except: "3."), "Dyna's own WhatsApp is silent for messages while a browser has it open");
web.HasWhatsApp("3."); web.HasWhatsApp("3.", false);
Check(!web.IsInBrowser(except: "wv.") && browserChanges == 1, "and not any more when its last tab is closed");
web.HasWhatsApp("3.", notices: false);
Check(web.IsInBrowser(except: "wv.") && !web.TellsInBrowser(except: "wv."), "a browser whose WhatsApp may not notify isn't enough for the messages");
web.HasWhatsApp("3.");
Check(web.TellsInBrowser(except: "wv."), "one that may, is");
web.Gone("2."); web.Gone("3.");
Check(!web.TellsInBrowser(except: "wv."), "and not once it is closed");
WebWhatsApp.State? Then(WebWhatsApp.State now, bool wanted = true, bool inBrowser = false, bool busy = false, long since = 60000) => WebWhatsApp.Next(now, wanted, inBrowser, busy, since);
Check(Then(WebWhatsApp.State.Ready, inBrowser: true) == WebWhatsApp.State.InBrowser && Then(WebWhatsApp.State.InBrowser, inBrowser: true) is null && Then(WebWhatsApp.State.Ready, inBrowser: true, busy: true) is null, "Dyna's own WhatsApp rests while a browser has it open, but never leaves a call");
Check(Then(WebWhatsApp.State.InBrowser, since: 5000) is null && Then(WebWhatsApp.State.InBrowser) == WebWhatsApp.State.Starting && Then(WebWhatsApp.State.Off) == WebWhatsApp.State.Starting, "it starts again when the browser's is gone, not when that is only loaded anew");
Check(Then(WebWhatsApp.State.Ready, wanted: false) == WebWhatsApp.State.Off && Then(WebWhatsApp.State.Off, wanted: false) is null && Then(WebWhatsApp.State.Ready) is null && Then(WebWhatsApp.State.Failed) is null, "off when not wanted, and what failed isn't started over and over");
Check(RecentCallsView.LogoOf("WhatsApp") is { PixelWidth: > 0 }, "WhatsApp has its icon, also without its app");

using (var self = System.Diagnostics.Process.GetCurrentProcess())
    Check(Desktop.MemoryOf(self) is > 1_000_000 and var held && held <= self.WorkingSet64 * 1.1, "the memory shown is what is held in RAM, not what is only reserved");
Check(WebWhatsApp.Rests(WebWhatsApp.State.Ready, false, false) && !WebWhatsApp.Rests(WebWhatsApp.State.Ready, true, false) && !WebWhatsApp.Rests(WebWhatsApp.State.Ready, false, true) && !WebWhatsApp.Rests(WebWhatsApp.State.SignIn, false, false), "the background WhatsApp gives memory back only when signed in, out of sight and without a call");
var meter = new Meter(() => default);
var firstReading = meter.Read((100L << 20, TimeSpan.Zero), 1000, 4);
Check(firstReading == "100 MB · processor 0.0%" && meter.Read((100L << 20, TimeSpan.FromMilliseconds(400)), 2000, 4) == "100 MB · processor 10.0%" && meter.Read((0, TimeSpan.Zero), 3000, 4) == "Not running", "the settings show memory, and the share of all cores since the last second");

Check(StanexSetup.StartedSince(DateTime.UtcNow.AddDays(-30)) && !StanexSetup.StartedSince(DateTime.UtcNow.AddMinutes(1)), "knows from Windows' log whether it started anew since, as after hibernation");

var glance = new Glance();
Check(!glance.IsDue(0, true, 0) && !glance.IsDue(0, true, 10_000_000), "no glance when off");
Check(!glance.IsDue(15, true, 0) && !glance.IsDue(15, true, 899_999) && glance.IsDue(15, true, 900_000) && !glance.IsDue(15, true, 900_100), "glances every 15 minutes");
Check(!glance.IsDue(15, false, 1_700_000) && !glance.IsDue(15, true, 1_800_000) && glance.IsDue(15, true, 2_600_000), "an island out starts the count over");
Check(!glance.IsDue(1, true, 2_600_001) && glance.IsDue(1, true, 2_660_001), "a new period counts from the change");

var normal = new Status(50, false, 4);
Settings.Current.BatteryAlerts = false;
var a = new Announcer(normal);
Check(!a.IsNews(normal, 0), "nothing changed");
Check(a.IsNews(normal with { PluggedIn = true }, 1) && !a.IsNews(normal with { PluggedIn = true }, 2), "charger connected, once");
Check(a.IsNews(normal, 3), "charger disconnected");
Check(!a.IsNews(normal with { Battery = 21 }, 4) && a.IsNews(normal with { Battery = 20 }, 5), "battery reaches 20%");
Check(!a.IsNews(normal with { Battery = 21 }, 6) && !a.IsNews(normal with { Battery = 20 }, 7), "wavering around 20% is announced once");
Check(a.IsNews(normal with { Battery = 9 }, 8) && !a.IsNews(normal with { Battery = 8 }, 9), "battery falls past 10%");
a.IsNews(normal with { PluggedIn = true }, 10);
a.IsNews(normal, 11);
Check(a.IsNews(normal with { Battery = 20 }, 12), "announced again after charging");
Check(!new Announcer(normal with { Battery = 15 }).IsNews(normal with { Battery = 15 }, 0), "starting with a low battery is not news");
Settings.Current.BatteryAlerts = true;
a = new Announcer(normal);
Check(a.IsNews(normal with { Battery = 20 }, 0) && !a.IsNews(normal with { Battery = 9 }, 1), "at 10% only the sensor island says it, if it may");

a = new Announcer(normal);
var offline = normal with { Wifi = null };
Check(!a.IsNews(offline, 0) && !a.IsNews(offline, 2000) && !a.IsNews(normal, 2500) && !a.IsNews(offline, 3500), "a short Wi-Fi drop stays quiet");
Check(a.IsNews(offline, 6500) && !a.IsNews(offline, 9600), "lost Wi-Fi is announced once");
Check(!a.IsNews(normal, 10000) && a.IsNews(normal, 13000), "Wi-Fi is back");
Check(!a.IsNews(normal with { Wifi = 1 }, 20000), "a weaker signal is not news");
var paused = new Presence();
bool before = paused.IsHere(true, false, true, 0);
paused.Bring(60_000);
Check(!before && paused.IsHere(true, false, false, 60_060) && !paused.IsHere(true, false, false, 70_000), "music paused long ago comes when asked for, and leaves again");
a = new Announcer(normal with { PluggedIn = false });
Check(a.IsNews(normal with { PluggedIn = true }, 0) && a.ChargerCame && !a.IsNews(normal with { PluggedIn = true }, 60) && !a.ChargerCame && a.IsNews(normal with { PluggedIn = false }, 120) && !a.ChargerCame, "the charger coming is told from it going");
double round = Orbit.Length(200, 34, 17), longest = 0;
bool onEdge = true;
for (double d = 0; d < round; d++)
{
    var (p, next) = (Orbit.PointAt(d, 200, 34, 17), Orbit.PointAt(d + 1, 200, 34, 17));
    longest = Math.Max(longest, (next - p).Length);
    double side = Math.Clamp(p.X, 17, 183) - p.X;
    onEdge &= Math.Abs(Math.Sqrt(side * side + (p.Y - 17) * (p.Y - 17)) - 17) < 0.01;
}
Check(onEdge && longest < 1.01 && (Orbit.PointAt(-1, 200, 34, 17) - Orbit.PointAt(round - 1, 200, 34, 17)).Length < 0.01, "the light stays on the edge and never jumps");
Check(!new Announcer(new(null, true, 4)).IsNews(new(null, false, 4), 0), "no charger news without a battery");

var here = new Presence();
Check(!here.IsHere(true, false, true, 0), "a paused player is not shown by itself");
Check(here.IsHere(true, true, false, 100) && here.IsHere(true, false, false, 8099) && !here.IsHere(true, false, false, 8100), "music stays 8 s after pausing");
here.IsHere(true, true, false, 10000);
Check(here.IsHere(true, false, true, 17000) && here.IsHere(true, false, false, 24999) && !here.IsHere(true, false, false, 25000), "and as long as the mouse is on it");
here.IsHere(true, true, false, 40000);
Check(here.IsHere(false, false, false, 41000) && here.IsHere(true, true, false, 41400) && here.IsHere(false, false, true, 42000) && !here.IsHere(false, false, true, 43000), "bridges the gap between songs, then leaves when the player is gone");

var audio = new AudioSources();
Media Plays(string source, bool playing = true) => new(source, "", playing) { Source = source };
string Shown(string? mouse, long at) => string.Join(" ", audio.Tick(mouse, at).Select(m => m.Source));
audio.Report([Plays("Chrome"), Plays("Old", false)]);
Check(Shown(null, 0) == "Chrome" && audio.Introduce(600) is null && audio.Introduce(700) == "Chrome" && audio.Introduce(800) is null, "one app that plays gets one audio island, expanded once");
audio.Report([Plays("Spotify"), Plays("Chrome"), Plays("Old", false)]);
Check(Shown(null, 1000) == "Chrome Spotify" && audio.Introduce(1700) == "Spotify", "a second one comes next to it, whichever Windows prefers");
audio.Hide("Chrome");
Check(Shown(null, 2000) == "Spotify" && audio.Bring(2100) == "Chrome" && Shown(null, 2200) == "Chrome Spotify", "each is hidden on its own, and comes back when asked for");
audio.Report([Plays("Spotify"), Plays("Chrome", false), Plays("Old", false)]);
Check(Shown("Spotify", 10_300) == "Spotify" && audio.Any, "a paused one leaves after 8 s, the other stays");
audio.Report([Plays("Old", false)]);
Check(Shown(null, 10_400) == "Spotify" && Shown(null, 12_000) == "" && audio.Bring(12_100) == "Old" && Shown(null, 12_200) == "Old", "an app that closed is gone, and one paused long ago comes when asked for");

audio = new AudioSources();
audio.Report([new("Song", "", true) { Source = "Chrome 0" }]);
Shown(null, 0);
audio.Introduce(700);
audio.Report([new("Song", "", true) { Source = "tab 1 5.0" }, new("Other", "", true) { Source = "tab 1 6.0" }]);
Check(Shown(null, 800) == "Chrome 0 tab 1 6.0" && audio.Introduce(800) is null, "a song the extension takes over from Windows keeps its island, and the second tab gets one");
audio.Report([new("Next", "", true) { Source = "tab 1 5.0" }]);
Check(audio.Tick(null, 900)[0] is { Title: "Next", Source: "Chrome 0" }, "and goes on in it");

// Websites and apps without an audio island
string PlaysFrom(string site, string app = "") => AudioFrom.NameOf(Plays("x") with { Site = site, App = app });
Check(PlaysFrom("www.youtube.com") == "YouTube" && PlaysFrom("m.youtube.com") == "YouTube" && PlaysFrom("www.youtube-nocookie.com") == "YouTube" && PlaysFrom("music.youtube.com") == "YouTube Music" && PlaysFrom("player.twitch.tv") == "Twitch" && PlaysFrom("www.instagram.com") == "Instagram", "websites are known by their names, and YouTube Music isn't YouTube");
Check(PlaysFrom("notyoutube.com") == "notyoutube.com" && PlaysFrom("www.netflix.com.evil.example") == "netflix.com.evil.example" && PlaysFrom("www.Example.org") == "example.org" && PlaysFrom("x.com") == "X" && PlaysFrom("max.com") == "max.com", "and no other for one of them");
Check(PlaysFrom("", "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify") == "Spotify" && PlaysFrom("", "Spotify.exe") == "Spotify" && PlaysFrom("open.spotify.com", @"C:\x\chrome.exe") == "Spotify" && PlaysFrom("", "com.github.th-ch.youtube-music") == "YouTube Music" && PlaysFrom("", "vlc.exe") == "VLC", "an app and its website are one");
Check(PlaysFrom("", "Maker.ZunePlayer_8wekyb3d8bbwe!App") == "ZunePlayer" && PlaysFrom("", "foobar2000.exe") == "foobar2000" && PlaysFrom("", "Chrome") == "Chrome", "apps nobody has heard of have a name too");
Settings.Current.AudioOff = ["YouTube"];
Check(AudioFrom.IsOff(Plays("x") with { Site = "www.youtube.com" }) && !AudioFrom.IsOff(Plays("x") with { Site = "music.youtube.com" }) && !AudioFrom.IsOff(Plays("x")), "what is switched off has no island, and the others have");
Settings.Current.AudioOff = [];

// The font of the islands
IslandFont.Folder = Path.Combine(Path.GetTempPath(), "Dyna Tests é " + Guid.NewGuid().ToString("N")); // many user names have a space or an accent
var fontsOfWindows = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
var (georgia, noProblem) = IslandFont.Add(Path.Combine(fontsOfWindows, "georgia.ttf"));
Check(georgia is not null && noProblem is null && IslandFont.NameOf(georgia) == "Georgia" && File.Exists(Path.Combine(IslandFont.Folder, georgia[..georgia.IndexOf('#')])), "a font file is taken, and Dyna has a copy");
Check(IslandFont.Add(Path.Combine(fontsOfWindows, "georgia.ttf")).Choice == georgia && Directory.GetFiles(IslandFont.Folder).Length == 1, "the same one again is the same");
var notFont = Path.Combine(IslandFont.Folder, "..", "Dyna.Tests.not a font.ttf");
File.WriteAllText(notFont, "This is no font.");
Check(IslandFont.Add(notFont) is { Choice: null, Problem: { } damaged } && damaged.Contains("can't read") && IslandFont.Add("x.woff2").Problem!.Contains("websites") && IslandFont.Add("x.zip").Problem!.Contains(".zip") && IslandFont.Add(Path.Combine(fontsOfWindows, "gone.ttf")).Choice is null, "what is no font is refused, and it says why");
Check(IslandFont.Add(Path.Combine(fontsOfWindows, "webdings.ttf")).Problem?.Contains("no normal letters") == true && Directory.GetFiles(IslandFont.Folder).Length <= 2, "so is one with signs only");
File.Delete(notFont);
double Wide(System.Windows.Media.FontFamily family, string text) => new System.Windows.Media.FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight, new(family, System.Windows.FontStyles.Normal, System.Windows.FontWeights.Normal, System.Windows.FontStretches.Normal), 14, System.Windows.Media.Brushes.White, 1).Width;
var dynas = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI");
foreach (var (fontName, font) in IslandFont.Ready.Skip(1).Append(("file", georgia!)))
{
    var fitted = IslandFont.Make(font)!;
    double part = Wide(fitted, "10:24 Midnight City") / Wide(dynas, "10:24 Midnight City");
    Check(Math.Abs(fitted.LineSpacing - dynas.LineSpacing) < 0.001 && part is > 0.7 and < 1.25 && Math.Abs(part - 1) > 0.0001, $"{fontName} fits where Dyna's own font was ({part:0.00} as wide)");
}
Check(Math.Abs(Wide(IslandFont.Make("Georgia")!, "Midnight") - Wide(IslandFont.Make(georgia!)!, "Midnight")) < 0.01, "the added one is really used, not another in its place");
var print = IslandFont.Add(Path.Combine(fontsOfWindows, "segoepr.ttf")).Choice!;
Check(IslandFont.NameOf(print) == "Segoe Print" && Math.Abs(Wide(IslandFont.Make(print)!, "Midnight") - Wide(IslandFont.Make("Segoe Print")!, "Midnight")) < 0.01 && Wide(IslandFont.Make(print)!, "तुम") > 5, "also one with a space in its name, and what it can't write comes from Windows");
Check(IslandFont.Make("No Such Font") is null && IslandFont.Make("gone.ttf#Gone") is null, "one that is gone isn't used");
Check(IslandFont.ScaleFor(0.5, 10, 0.5, 10) == 1 && IslandFont.ScaleFor(0.25, 10, 0.5, 10) == 1.1 && IslandFont.ScaleFor(1, 50, 0.5, 10) == 0.6 && IslandFont.ScaleFor(0, 0, 0.5, 10) == 1, "small ones are fitted larger, and wide ones smaller");
try { Directory.Delete(IslandFont.Folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Windows has them open until this ends

// Bars that follow the beat
double[][] Hear(Func<double, double> sound, double seconds)
{
    var ears = new Spectrum();
    var moments = new List<double[]>();
    const int step = Spectrum.Rate / 30;
    for (int at = 0; at < seconds * Spectrum.Rate; at += step)
    {
        var part = new float[step * 2];
        for (int i = 0; i < step; i++) part[2 * i] = part[2 * i + 1] = (float)sound((at + i) / (double)Spectrum.Rate);
        ears.Add(part);
        moments.Add(ears.Read(0, 1 / 30.0));
    }
    return [.. moments];
}
double Tone(double hertz, double at) => Math.Sin(2 * Math.PI * hertz * at);
double Kick(double at) => Math.Exp(-(at % 0.5) * 18) * Tone(60, at % 0.5);
double Singing(double at) => 0.5 * Tone(500, at) + 0.3 * Tone(1500, at);
var songBars = Hear(at => 0.5 * Kick(at) + 0.4 * Singing(at), 6)[90..]; // after 3 s it knows the song
double[] Of(int part) => [.. songBars.Select(m => m[part])];
var onKick = songBars.Chunk(15).Average(beat => beat[..3].Max(m => m[0])); // two kicks a second
var between = songBars.Where((_, i) => i % 15 is >= 9 and <= 13).Average(m => m[0]);
Check(onKick > 0.7 && between < 0.2, $"the first bar jumps with every kick, also under a voice ({onKick:0.00} and {between:0.00})");
Check(Of(2).Max() - Of(2).Min() < 0.15 && Of(3).Max() - Of(3).Min() < 0.15, "and the bars for the voice don't");
var quietly = Hear(at => 0.01 * (0.5 * Kick(at) + 0.4 * Singing(at)), 6)[90..];
Check(quietly.Zip(songBars).All(m => Math.Abs(m.First[0] - m.Second[0]) < 0.05), "quiet music moves them as much as loud music");
Check(Hear(_ => 0, 1).All(m => m.All(l => l == 0)) && Hear(at => Tone(9000, at), 1)[^1] is [< 0.5, .., > 0.3], "silence moves nothing, and a high sound the last bar");
Check(Enumerable.Range(0, 300).Select(i => BarsDemo.Song(i / 50.0)).All(s => s.Drum is >= 0 and <= 1 && s.Voice is >= 0 and <= 1 && s.Cymbal is >= 0 and <= 1), "the song of the picture stays within the bars");

// Over a full-screen app
var visit = new Visit();
Check(!visit.Tick(false, true, true, 0) && !visit.Is, "over a full-screen app nothing comes unless it is wanted");
visit.Tick(true, true, true, 0);
bool camesIn = visit.Is;
visit.Tick(false, false, true, 5000); // on the island, which the app in front no longer counts for
bool staysOn = visit.Is && !visit.Tick(false, false, false, 5300) && visit.Is;
Check(camesIn && staysOn && visit.Tick(false, false, false, 5500) && !visit.Is, "it comes when the mouse rests at the edge, and leaves a moment after the mouse");
Check(Desktop.MayOpenOver(2, true) && Desktop.MayOpenOver(4, true) && !Desktop.MayOpenOver(2, false) && !Desktop.MayOpenOver(3, true) && !Desktop.MayOpenOver(1, true), "not over a game that has the screen or hides the mouse, nor the lock screen");

// Only what plays in a window that isn't seen
bool inSight = true;
audio = new AudioSources();
void LookAt(int times) { for (int i = 0; i < times; i++) audio.Look((_, _) => inSight); }
audio.Look((_, _) => inSight);
audio.Report([Plays("Spotify")]);
Check(Shown(null, 0) == "" && audio.Any, "before anybody has looked at its window, no island flashes up");
LookAt(1);
Check(Shown(null, 500) == "" && audio.Introduce(5000) is null, "what plays in a window that is seen has no island");
inSight = false;
LookAt(2);
bool tooSoon = Shown(null, 1500) == "";
LookAt(1);
Check(tooSoon && Shown(null, 2000) == "Spotify", "it comes when the window stays out of sight");
inSight = true;
LookAt(4);
Check(Shown("Spotify", 4000) == "Spotify" && Shown(null, 4060) == "", "and goes when the window is back, but not from under the mouse");
audio.Bring(4100);
Check(Shown(null, 4200) == "Spotify", "asked for, it comes although the window is seen");
audio.Hide("Spotify");
Check(Shown(null, 4300) == "", "and can be put away again");
audio.Look(null);
audio.Report([Plays("Spotify"), Plays("VLC")]);
Check(Shown(null, 4400) == "VLC", "without the option the window doesn't matter");

Area[] oneScreen = [new(0, 0, 1920, 1080)], twoScreens = [.. oneScreen, new(1920, 0, 1920, 1080)];
Area wholeScreen = new(0, 0, 1920, 1080), leftHalf = new(0, 0, 960, 1080), rightHalf = new(960, 0, 960, 1080);
double Free(Area w, Area[] above, Area[]? on = null) => Math.Round(OnScreen.Uncovered(w, above, on ?? oneScreen), 3);
Check(Free(wholeScreen, []) == 1 && Free(wholeScreen, [wholeScreen]) == 0 && Free(wholeScreen, [leftHalf]) == 0.5 && Free(wholeScreen, [leftHalf, rightHalf]) == 0 && Free(wholeScreen, [leftHalf, leftHalf]) == 0.5, "counts what other windows leave of a window, and two that overlap only once");
Check(Free(wholeScreen, [new(480, 270, 960, 540)]) == 0.75 && Free(new(1900, 0, 1000, 1000), []) == 0.02 && Free(new(1900, 0, 1000, 1000), [], twoScreens) == 1 && Free(new(-5000, 0, 800, 600), []) == 0, "with a window in the middle, over the edge of the screen, and on the second monitor");
HashSet<string> someBrowsers = ["chrome.exe"];
AppWindow spotify = new(wholeScreen, @"C:\Apps\Spotify.exe", [], "Ann - Song"), editor = new(new(0, 0, 1900, 1080), @"C:\Apps\Code.exe", [], "x"), chromeWindow = new(wholeScreen, @"C:\Apps\chrome.exe", ["Chrome"], "(2) Song  One - YouTube - Google Chrome");
bool Sees(Media m, bool was, params AppWindow[] w) => OnScreen.IsSeen(m, was, w, oneScreen, someBrowsers);
Media ofSpotify = Plays("a") with { App = "Spotify.exe" };
Check(Sees(ofSpotify, false, spotify) && !Sees(ofSpotify, true, editor, spotify) && Sees(ofSpotify, false, spotify, editor) && !Sees(ofSpotify, false, editor), "a strip of a few pixels beside another window isn't seeing it, and neither is a closed window");
AppWindow quarter = editor with { Place = new(0, 0, 1440, 1080) };
Check(Sees(ofSpotify, true, quarter, spotify) && !Sees(ofSpotify, false, quarter, spotify), "a window at the limit stays what it was");
Media webTab = Plays("b") with { App = @"C:\Apps\chrome.exe", Page = "(3) Song One - YouTube" };
Check(Sees(webTab, false, chromeWindow) && !Sees(webTab, true, chromeWindow with { Title = "Mail - Google Chrome" }) && Sees(webTab with { Floats = true }, false, editor), "a tab is seen only when it is the one in front, or in the little window above all others");
Check(Sees(webTab with { Page = null, App = "Chrome", Title = "Song One" }, false, chromeWindow) && !Sees(webTab with { Page = null, App = "Chrome", Title = "Another" }, true, chromeWindow) && !Sees(webTab with { App = "" }, true, chromeWindow), "without the extension the name of the song has to do, and what isn't known counts as not seen");
Check(OnScreen.IsOf("SpotifyAB.SpotifyMusic_z!Spotify", spotify) && OnScreen.IsOf("com.squirrel.TIDAL.TIDAL", spotify with { Program = @"C:\x\TIDAL.exe" }) && OnScreen.IsOf("Com.Github.youtube-music", spotify with { Program = @"C:\x\YouTube Music.exe" }) && !OnScreen.IsOf("Spotify.exe", editor) && OnScreen.IsOf("A_b!App", new(wholeScreen, @"C:\x\Microsoft.Media.Player.exe", ["A_b!App"], "")), "apps are known by any of their names");

audio = new AudioSources();
int jumps = 0;
var began = DateTimeOffset.Now;
Media Long(string title, double at, double from) => new(title, "", true) { Source = "Chrome", Length = TimeSpan.FromSeconds(60), Position = TimeSpan.FromSeconds(at), PositionAt = began.AddSeconds(from), Seek = _ => jumps++ };
void Until(double second) => audio.Rewind(began.AddSeconds(second));
audio.Report([Long("Song", 0, 0)]);
Until(10); Until(59.7);
Check(jumps == 0 && audio.All[0] is { Looping: false, Loop: not null }, "nothing loops by itself");
audio.All[0].Loop!(true);
Until(50); Until(59.2);
Check(jumps == 0 && audio.All[0].Looping, "an app that can't loop is left alone until the end");
Until(59.5); Until(59.6); Until(70);
Check(jumps == 1, "then Dyna jumps back, once");
audio.Report([Long("Song", 0, 60)]);
Until(61); Until(119.5);
Check(jumps == 2 && audio.All[0].Looping, "and again the next time");
audio.Report([Long("Song", 0, 120)]);
Until(121); audio.All[0].Loop!(false); Until(179.5);
Check(jumps == 2 && !audio.All[0].Looping, "until it is switched off");
audio.Report([Long("Song", 0, 180)]);
Until(238);
audio.All[0].Loop!(true);
Until(239.5);
Check(jumps == 3, "also when it is switched on just before the end");
int toggled = 0;
audio.Report([Long("Song", 0, 240)]);
Until(241);
audio.Report([Long("Song", 60, 300) with { Playing = false, Toggle = () => toggled++ }]);
Until(300); Until(300.1);
Check(jumps == 4 && toggled == 1, "and starts it again when it has already stopped at the end");
var wishes = new List<bool>();
audio.Report([Long("Song", 5, 300) with { Loop = wishes.Add }]);
audio.Report([Long("Song", 5, 300) with { Loop = wishes.Add, Looping = true }]);
Until(301); Until(354.8);
Check(wishes.SequenceEqual([true]) && jumps == 4, "an app that can do it itself takes over");
audio.Report([Plays("VLC")]);
Check(audio.All[^1].Loop is null, "no loop where no position can be set");

var sent = new List<string>();
Media FromTab(string json) { using var page = System.Text.Json.JsonDocument.Parse(json); return BrowserTabs.Describe(page.RootElement, sent.Add, to => sent.Add($"seek {to.TotalSeconds}"), on => sent.Add($"loop {on}")); }
var tab = FromTab("""{"title":"A\nB","artist":"C","playing":true,"length":100,"rate":1,"previous":false,"next":true,"position":10}""");
tab.Next!(); tab.Seek!(TimeSpan.FromSeconds(50));
Check(tab is { Title: "A B", Artist: "C", Playing: true, Previous: null, Length.TotalSeconds: 100 } && sent.SequenceEqual(["next", "seek 50"]), "reads what a tab plays, and controls it");
Check(FromTab($$"""{"title":"{{new string('x', 5000)}}","artist":null,"playing":false,"length":1e300,"rate":-5,"previous":false,"next":false,"position":-3}""") is { Title.Length: 300, Rate: 0, Position.Ticks: 0 } && FromTab("""{"title":"","artist":"site.com","playing":true,"length":0,"rate":1,"previous":false,"next":false,"position":5}""") is { Title: "site.com", Seek: null }, "nonsense from a page does no harm");
Check(tab is { Page: null, Floats: false } && FromTab("""{"title":"A","artist":"C","playing":true,"length":100,"rate":1,"previous":false,"next":true,"position":10,"page":"(1) A - Site","floats":true}""") is { Page: "(1) A - Site", Floats: true }, "the extension tells the tab's title and picture in picture, and an older one doesn't");
var looped = FromTab("""{"title":"A","artist":"C","playing":true,"length":100,"rate":1,"previous":false,"next":true,"position":10,"loop":true}""");
Check(FromTab("""{"title":"A","artist":"C","playing":true,"length":100,"rate":1,"previous":false,"next":true,"position":10,"site":"www.twitch.tv"}""") is { Site: "www.twitch.tv" } && looped.Site == "", "the extension tells the website, and an older one doesn't");
looped.Loop!(false);
Check(looped.Looping && sent[^1] == "loop False" && tab is { Loop: null, Looping: false }, "a tab loops by itself, unless its extension is an older one");
var aShort = FromTab("""{"title":"A","artist":"C","playing":true,"length":30,"rate":1,"previous":false,"next":true,"position":1,"short":true}""");
Check(aShort.Short && !tab.Short && BrowserTabs.Wanted([aShort, tab], false).SequenceEqual([tab]) && BrowserTabs.Wanted([aShort, tab], true).Count() == 2 && !new Settings().ShortVideos, "short videos get no island unless they are wanted, and what an older extension tells still does");
Check(BrowserTabs.Covers((["Chrome"], [aShort]), new("Anything", "", true) { Source = "Chrome 0" }), "a hidden short video doesn't come back through Windows");
string manifest = new StreamReader(typeof(BrowserSetup).Assembly.GetManifestResourceStream("Browser/manifest.json")!).ReadToEnd();
var keyHash = System.Security.Cryptography.SHA256.HashData(Convert.FromBase64String(System.Text.Json.JsonDocument.Parse(manifest).RootElement.GetProperty("key").GetString()!));
Check(string.Concat(Convert.ToHexString(keyHash)[..32].Select(c => (char)('a' + Convert.ToInt32(c.ToString(), 16)))) == BrowserSetup.ExtensionId, "Chrome's number for the extension is the one Dyna lets in");

var start = DateTimeOffset.Now;
var song = new Media("a", "b", true) { Position = TimeSpan.FromSeconds(10), Length = TimeSpan.FromSeconds(60), PositionAt = start };
Check(song.PositionNow(start.AddSeconds(5)) == TimeSpan.FromSeconds(15) && song.PositionNow(start.AddSeconds(99)) == song.Length, "position counts on, up to the end");
Check((song with { Playing = false }).PositionNow(start.AddSeconds(5)).TotalSeconds == 10 && (song with { PositionAt = default }).PositionNow(start).TotalSeconds == 10, "but not when paused, or when the app gave no time");

foreach (var (text, code) in new (string, string?)[]
{
    ("482913 is your OTP for login. Do not share it.", "482913"),
    ("Your OTP for txn of Rs 5000 on card ending 9876 is 739201. Valid for 10 min.", "739201"),
    ("Dear customer, OTP is 4821 for a/c XX3456. Call 1800-123-4567 for help.", "4821"),
    ("G-284511 is your Google verification code.", "284511"),
    ("Your WhatsApp code: 123-456", "123456"),
    ("Use verification code 0042 before 20-12-2026 10:30", "0042"),
    ("INR 2500 was debited from a/c 1234 on 20-12-2026", null),
    ("Meeting at 1400 in room 2045", null),
    ("Never share your OTP with anyone.", null),
    ("Your promo code is 2026, 50% off", null),
    ("OTP: call +919876543210", null),
})
    Check(OneTimeCode.In(text) == code, $"code in \"{text}\": {code ?? "none"}");
Check(new Notice("Messages", null, start, "VM-HDFCBK", "123456 is your OTP").Sender == "VM-HDFCBK" && new Notice("Google", null, start, "123456 is your verification code", "").Sender == "Google", "the sender is the title, or the app when the title is the message");

Check(NoticeOpen.Read("<toast launch='chat=5&amp;x=1'><visual/></toast>") == ("chat=5&x=1", false) && NoticeOpen.Read("<toast activationType='protocol' launch='ms-settings:display'/>") == ("ms-settings:display", true) && NoticeOpen.Read("<toast/>") == ("", false) && NoticeOpen.Read("nonsense") is null, "reads what a notification opens");
Check(NoticeOpen.IsAddress("https://example.com/a") && NoticeOpen.IsAddress("ms-settings:display") && !NoticeOpen.IsAddress(@"C:\Windows\System32\calc.exe") && !NoticeOpen.IsAddress("file:///C:/a.exe") && !NoticeOpen.IsAddress(@"\\server\a.exe") && !NoticeOpen.IsAddress("calc"), "opens addresses, but no files");
Check(!NoticeOpen.Open("", 0) && NoticeOpen.CallbackOf("No.Such.App") is null, "and nothing without an app");
CallPart Part(string id, string type = "Text", string text = "", bool unseen = false, bool? on = null, params string[] inside) => new(id, type, text, unseen, on, inside);
CallPart[] frame = [Part("Minimize", "Button", "Minimise"), Part("Close", "Button", "Close"), Part("ParticipantNameLabel", text: "Ann"), Part("NewVideoDevicesButton", "Button")];
Check(CallLayout.Read([.. frame, Part("PeerName", text: "Ann B"), Part("", "Button", "Annehmen"), Part("", "Button", "Ablehnen")]) is { Stage: CallStage.Ringing, Name: "Ann B", Accept: 5, Decline: 6 } && CallLayout.Read([.. frame, Part("", "Button", "Decline"), Part("", "Button", "Accept")]) is { Accept: 5, Decline: 4 }, "finds the buttons of a call that comes in, by their words");
Check(CallLayout.Read([.. frame, Part("", "Button", "??"), Part("", "Button", "???", inside: ["AcceptCallButtonText"])]) is { Accept: 5, Decline: 4 }, "or by what is inside, in any language");
Check(CallLayout.Read([.. frame, Part("", "Button", "??"), Part("", "Button", "???")]) is null && CallLayout.Read([.. frame, Part("", "Button", "Accept", unseen: true), Part("", "Button", "Decline", unseen: true)]) is null && CallLayout.Read([Part("SearchBox"), Part("", "Button", "Accept"), Part("", "Button", "Decline")]) is null, "and leaves a window alone that it doesn't understand, or that isn't a call");
// As noted from a real call on 2026-12-20
CallPart[] Real(string device, string accept, string decline, string mute = "VoiceOnlyMicMuteBUtton") => [Part("", "Pane"), Part("Minimize", "Button", "Minimize"), Part("Maximize", "Button", "Maximize"), Part("Close", "Button", "Close"), Part("WhatsAppLabel", text: "WhatsApp"), Part("ConvoName", text: "Ann"), Part("CallType", text: "Voice call"),
    Part(mute, "Button", "Mute microphone"), Part("", "Button", device), Part("", "Button", accept, inside: ["AcceptCallButtonText"]), Part("AcceptCallButtonText", text: "Accept"), Part("", "Button", decline), Part("Close", "Button", "Close", unseen: true)];
Check(CallLayout.Read(Real("Device settings", "Accept call", "Decline call")) is { Stage: CallStage.Ringing, Name: "Ann", Accept: 9, Decline: 11, IsVideo: false } && CallLayout.Read(Real("?", "??", "???", "MicMuteBUtton")) is { Accept: 9, Decline: 11, IsVideo: true }, "understands a real call of WhatsApp, in any language");
CallPart[] talk = [Part("Close", "Button", "Close"), Part("", text: "End-to-end encrypted"), Part("CallerTextBlock", text: "Ann"), Part("CallStatusText", text: "0:05"), Part("NewVideoMuteButton", "Button", "Turn on camera"), Part("NewMicMuteButton", "Button", "Mute microphone"), Part("NewScreenShareButton", "CheckBox", "Start screen sharing", on: true), Part("NewEndCallButton", "Button", "End call")];
Check(CallLayout.Read(talk) is { Stage: CallStage.Talking, Name: "Ann", End: 7, Mute: 5, Muted: null, MuteText: "Mute microphone", CameraText: "Turn on camera", IsSharing: false, IsChoosing: true, IsVideo: false }, "reads a real call that goes on, with its name");
Check(CallLayout.Read([Part("Close", "Button", "Close"), Part("ParticipantList", "List"), Part("CallerTextBlock", text: "Ann"), Part("MicMuteButton", "CheckBox", "Mute microphone", unseen: true, on: false)]) is { Stage: CallStage.Talking, Name: "Ann", End: null, Mute: 3, Muted: false }, "also in the small window, which has no button to hang up");
Check(CallLayout.Read([.. talk, Part("MainStreamContainer")]) is { IsVideo: true } && CallLayout.Read([.. talk, Part("RequestText")]) is { Asks: true }, "knows a video, and when it asks something");
Check(CallLayout.Read([.. talk, Part("StopSharingButton", "Button", "Stop")]) is { IsSharing: true, IsChoosing: false } && CallLayout.Read([.. talk, Part("ReconnectingIconVideoTextBlock", unseen: true), Part("", "Window", "Popup")]) is { IsVideo: true, Asks: true } && CallLayout.Read([.. talk, Part("", "Window", "Popup", unseen: true)]) is { Asks: false }, "tells sharing from choosing what to share, and a question from a tooltip");
Check(CallLayout.Read([Part("CallerTextBlock", text: "\u200eAnn\u200f "), Part("NewEndCallButton", "Button", "End")]) is { Name: "Ann" }, "a name is without unseen marks");
CallPart[] over = [Part("Close", "Button", "Close"), Part("WhatsAppLabel", text: "WhatsApp"), Part("CallerTextBlock", text: "Ann"), Part("CallStatusText", text: "Call ended")];
Check(CallLayout.IsEnd(over) && CallLayout.IsEnd([Part("CalleeLabel", text: "Ann"), Part("InitialCallState", text: "Call ended")]), "knows when a call is over, while WhatsApp still shows it");
Check(!CallLayout.IsEnd(talk) && !CallLayout.IsEnd([.. over[..3], Part("CallStatusText", text: "0:05")]) && !CallLayout.IsEnd([Part("CallerTextBlock", text: "Ann"), Part("MicMuteButton", "CheckBox", "Mute", unseen: true)]) && !CallLayout.IsEnd(Real("a", "b", "c")), "and doesn't take one for over that goes on, also in the small window");
// Telegram 6 (Qt), as its call window was seen.
const string tgWindow = "class Core::Sandbox.class Ui::RpWindow.class Ui::RpWidget", tgButton = tgWindow + ".class Ui::CallButton", tgFaded = tgWindow + ".class Ui::FadeWrap<class Ui::CallButton>.class Ui::CallButton";
CallPart[] tgTop = [Part("class Core::Sandbox.class Ui::RpWindow.class Ui::Platform::TitleWidget.class Ui::RpWidget.class Ui::IconButton", "Button", "Close"), Part(tgWindow + ".class Ui::FlatLabel", text: "Ann")];
CallPart TgStatus(string text) => Part(tgWindow + ".class Ui::FlatLabel", text: text);
CallPart[] tgRing = [.. tgTop, TgStatus("is calling you..."), Part(tgWindow + ".class Ui::RpWidget", "Group") with { At = new(350, 127, 200, 200) }, Part(tgButton, "Button", "Accept"), Part(tgButton + ".class Ui::FlatLabel", text: "Accept"),
    Part(tgFaded, "Button", "Decline"), Part(tgButton, "Button", "Start Video"), Part(tgButton + ".class Ui::CallButton", "Button", "Camera"), Part(tgFaded, "Button", "Mute"), Part(tgFaded + ".class Ui::CallButton", "Button", "Speakers and headphones")];
Check(TelegramLayout.Read(tgRing) is { Stage: CallStage.Ringing, Name: "Ann", Accept: 4, Decline: 6 } && tgRing.Index().Single(p => TelegramLayout.IsPhoto(p.Item)).Index == 3, "reads Telegram's call that rings, with its picture");
CallPart[] tgTalk = [.. tgTop, TgStatus("00:05"), Part(tgButton, "Button", "Screencast"), Part(tgButton, "Button", "End Call"), Part(tgButton, "Button", "Start Video"), Part(tgButton + ".class Ui::CallButton", "Button", "Camera"), Part(tgFaded, "Button", "Mute"), Part(tgButton, "Button", "Add People")];
Check(TelegramLayout.Read(tgTalk) is { Stage: CallStage.Talking, Name: "Ann", End: 4, Mute: 7, Muted: null, CameraText: "Start Video" } && TelegramLayout.ButtonFor(CallAct.Mute, tgTalk) == 7 && TelegramLayout.ButtonFor(CallAct.Camera, tgTalk) == 5 && TelegramLayout.ButtonFor(CallAct.Share, tgTalk) == 3, "and one that goes on, with its buttons");
Check(TelegramLayout.Read([.. tgTalk[..2], TgStatus("exchanging encryption keys..."), .. tgTalk[3..]]) is { Status: "exchanging encryption keys...", IsWaiting: true } && TelegramLayout.Read(tgTalk) is { Status: "00:05", IsWaiting: false }, "Telegram's status: words while it connects, then the time");
Check(CallLayout.Duration("0:05") == TimeSpan.FromSeconds(5) && CallLayout.Duration("00:05") == TimeSpan.FromSeconds(5) && CallLayout.Duration("1:02:03") == new TimeSpan(1, 2, 3) && CallLayout.Duration("12:40") == new TimeSpan(0, 12, 40) && CallLayout.Duration("Reconnecting...") is null && CallLayout.Duration("") is null, "reads the time an app shows for a call");
Check(CallLayout.Read([.. talk[..3], Part("CallStatusText", text: "Reconnecting..."), .. talk[4..]]) is { IsWaiting: true, Status: "Reconnecting..." } && CallLayout.Read(talk) is { IsWaiting: false, Status: "0:05" } && CallLayout.Read([Part("CallerTextBlock", text: "Ann"), Part("NewEndCallButton", "Button", "End")]) is { IsWaiting: false, Status: "" }, "and WhatsApp's: reconnecting is no time, and its small window shows none");
Check(TelegramLayout.IsEnd([.. tgTop, TgStatus("hanging up...")]) && !TelegramLayout.IsEnd(tgTalk) && !TelegramLayout.IsEnd([.. tgTop, TgStatus("exchanging encryption keys...")]) && !TelegramLayout.IsEnd(tgRing), "knows when Telegram's call is over");
Check(TelegramLayout.Read([.. tgTop, TgStatus("is calling you...")]) is null && !TelegramLayout.HasSigns([Part("class Core::Sandbox.class Ui::RpWindow.class Ui::FlatLabel", text: "Chats")]), "and leaves its other windows alone");
Check(CallApp.Telegram.IsWindow("Qt6121QWindowIcon", "Ann") && !CallApp.Telegram.IsWindow("Qt6121QWindowIcon", "Telegram (88)") && !CallApp.Telegram.IsWindow("Qt6121QWindowToolSaveBits", "Ann") && CallApp.WhatsApp.IsWindow("WinUIDesktopWin32WindowClass", ""), "Telegram's main window and popups are not calls");

CallPart[] placed = [Part("Below", "Button") with { At = new(0, 0, 400, 300) }, Part("", "Window") with { At = new(50, 50, 300, 200) }, Part("Share", "Button") with { At = new(100, 100, 80, 30) }, Part("Gone", "Button", unseen: true) with { At = new(110, 105, 5, 5) }];
Check(CallPart.Under(placed, new(112, 107)) == 2 && CallPart.Under(placed, new(10, 10)) == 0 && CallPart.Under(placed, new(500, 10)) is null, "a click on the video finds the button under it");
Check(LivePicture.Cut(1280, 840, 40, 0, 1.6) is { Left: 0, Top: 40, Right: 1280, Bottom: 840 } && LivePicture.Cut(1000, 600, 40, 60, 1) is { Left: 250, Top: 40, Right: 750, Bottom: 540 } && LivePicture.Cut(400, 1040, 40, 0, 2) is { Left: 0, Top: 440, Right: 400, Bottom: 640 }, "cuts the middle out of a video");
Check(AudioOutputs.All().Count(o => o.IsUsed) <= 1, "knows which speaker is used");
Check(CallLayout.Read([.. frame, Part("NewMicMuteButton", "CheckBox", "Mute", on: true), Part("NewEndCallButton", "Button", "End")]) is { Stage: CallStage.Talking, End: 5, Mute: 4, Muted: true, IsVideo: false } && CallLayout.Read([.. frame, Part("VideoGrid"), Part("NewEndCallButton", "Button", "End")]) is { IsVideo: true, Mute: null }, "knows a call that goes on, and whether it is muted");
string Ringer(string actions, string scenario = "incomingCall") => $"<toast scenario='{scenario}'><actions>{actions}</actions></toast>";
Check(CallWords.InNotification(Ringer("<action content='x' arguments='a' hint-buttonStyle='Success'/><action content='y' arguments='b' hint-buttonStyle='Critical'/>")) == (0, 1) && CallWords.InNotification(Ringer("<action content='?' arguments='declineCall'/><action content='?' arguments='answer_call'/>")) == (1, 0) && CallWords.InNotification(Ringer("<action content='Reply' arguments='r' hint-inputId='t'/><action content='Decline' arguments='1'/><action content='Accept' arguments='2'/>")) == (1, 0), "reads the notification of a call, whichever button is first");
Check(CallWords.InNotification(Ringer("<action content='Accept' arguments='1'/><action content='Decline' arguments='2'/>", "reminder")) is null && CallWords.InNotification(Ringer("<action content='Snooze' arguments='1'/><action content='OK' arguments='2'/>")) is null && CallWords.InNotification("nonsense") is null, "and no other one");
var truecaller = new Notice("Phone Link", null, start, "Truecaller", "156542\nOTP • Aadhaar");
Check(truecaller.Code == "156542" && truecaller.Sender == "Aadhaar", "Truecaller names the sender in the text");
int[] degrees = [75, 85, 95];
var hot = new StepLog(cooler: 8);
Check(!hot.IsNews(80, degrees, true, 0) && hot.IsNear && hot.IsNews(80, degrees, true, 5_000) && !hot.IsNews(81, degrees, true, 20_000), "a processor at 80 °C is told at the second look, and once");
Check(!hot.IsNews(97, degrees, true, 35_000) && hot.IsNews(97, degrees, true, 40_000), "then at 95 again");
Check(!hot.IsNews(70, degrees, true, 50_000) && !hot.IsNews(76, degrees, true, 65_000) && !hot.IsNews(76, degrees, true, 70_000), "around a step it isn't told over and over");
Check(!hot.IsNews(50, degrees, true, 80_000) && !hot.IsNews(78, degrees, true, 900_000) && hot.IsNews(78, degrees, true, 905_000), "but it is after it was cool for a while");
var battery = new StepLog(cooler: 3, startsQuietly: true); // as what is gone: 50, 70 and 90%
int[] gone = [50, 70, 90];
bool First(int left, long at) => battery.IsNews(100 - left, gone, true, at);
Check(!First(48, 0) && !First(47, 15_000) && !First(30, 30_000) && First(30, 35_000) && !First(29, 50_000), "the battery is told at 30%, but not that it was below 50% at the start");
Check(!battery.IsNews(null, gone, true, 60_000) && !First(80, 9_000_000) && !First(80, 9_015_000) && !First(50, 9_030_000) && First(50, 9_035_000), "after charging it starts anew");
var memory = new StepLog(cooler: 5);
Check(!memory.IsNews(76, HeatWatch.Memory, true, 0) && memory.IsNews(77, HeatWatch.Memory, true, 5_000) && !memory.IsNews(92, HeatWatch.Memory, true, 20_000) && memory.IsNews(92, HeatWatch.Memory, true, 25_000) && !memory.IsNews(100, HeatWatch.Memory, true, 40_000) && memory.IsNews(100, HeatWatch.Memory, true, 45_000), "full memory is told at each step");
Check(Desktop.MemoryUsed is > 1 and <= 100, "and Windows knows how full it is");
var burst = new StepLog(cooler: 8);
Check(!burst.IsNews(96, degrees, true, 0) && !burst.IsNews(60, degrees, true, 5_000) && !burst.IsNews(null, degrees, true, 25_000), "a jump of a second isn't told");
var inGame = new StepLog(cooler: 8);
Check(!inGame.IsNews(88, degrees, false, 0) && !inGame.IsNews(88, degrees, false, 5_000) && inGame.IsNews(88, degrees, true, 20_000), "during a game it waits, and is told afterwards");
var fanSteps = new StepLog(cooler: 500);
Check(!fanSteps.IsNews(5900, [6600], true, 0) && !fanSteps.IsNews(6600, [6600], true, 15_000) && fanSteps.IsNews(6600, [6600], true, 20_000) && !fanSteps.IsNews(6500, [6600], true, 35_000) && !fanSteps.IsNews(6600, [6600], true, 1_000_000) && !fanSteps.IsNews(6600, [6600], true, 1_015_000), "fans are told at the chosen speed, once as long as they stay near it");
(Size, bool) Small(double width) => (new(width, 34), false);
var alone = Lines.Pack([Small(180)], 1000);
Check(alone.Size == new Size(180, 34) && alone.Places[0] == new Rect(0, 0, 180, 34), "one thing in the one island looks as its own island does");
var inLine = Lines.Pack([Small(180), Small(190), Small(300)], 1000);
Check(inLine.Size.Height == 34 && inLine.Places[1].X == 182 && inLine.Places[2].X == 374, "more of them make it longer");
var wrapped = Lines.Pack([Small(400), Small(400), Small(300)], 1000);
Check(wrapped.Size == new Size(812, 80) && wrapped.Places[2].Y > wrapped.Places[0].Bottom && Math.Abs(wrapped.Places[2].X + 150 - 406) < 1, "and at the edge of the screen they go on in the next line, in the middle");
Check(Lines.Pack([Small(400), Small(400), Small(300)], 1000, fromBottom: true).Places is [var below, _, var above] && below.Y > above.Bottom, "at the bottom the first line is the lowest");
var beside = Lines.Pack([(new(380, 260), true), Small(190), Small(210), Small(140)], 1000);
Check(beside.Size == new Size(592, 260) && beside.Places[1].X == 382 && beside.Places[2].X == 382 && beside.Places[2].Y == beside.Places[1].Bottom + 2, "beside an open one the small ones stand below each other");
var everything = Lines.Pack([.. Enumerable.Range(0, 12).Select(i => i == 4 ? (new Size(360, 168), true) : Small(150 + i * 20))], 900);
Check(everything.Places.All(p => p.Left >= 0 && p.Top >= 0 && p.Right <= everything.Size.Width && p.Bottom <= everything.Size.Height) && everything.Size.Width <= 910
    && !everything.Places.Any(p => everything.Places.Any(q => p != q && p.Left < q.Right && q.Left < p.Right && p.Top < q.Bottom && q.Top < p.Bottom)), "nothing sticks out or lies over another");
Check(Lines.Pack([], 1000).Size == default && Lines.Pack([Small(2000)], 1000).Size.Width == 2000, "nothing at all, or one longer than the screen, is no problem");
var monitorOne = new Desktop.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
var monitorTwo = new Desktop.RECT { Left = 1920, Top = 0, Right = 3840, Bottom = 1080 };
Check(Desktop.Meets(new(100, 100, 800, 600), monitorOne) && !Desktop.Meets(new(100, 100, 800, 600), monitorTwo), "a window is on the monitor it is seen on");
Check(Desktop.Meets(new(-8, -8, 1936, 1096), monitorOne) && !Desktop.Meets(new(-8, -8, 1936, 1096), monitorTwo), "a maximised one that reaches over by a few pixels isn't on the next");
Check(Openings.HasFrame(0x10CF0000, 0x100) && !Openings.HasFrame(unchecked((int)0x90000000), 0) && !Openings.HasFrame(0x10CF0000, 0x80) && !Openings.HasFrame(0x10CF0000, 0x08000000), "an app has a frame; a menu, a splash screen, a tool window and an island are none");
Check(Openings.IsLarge(new(0, 0, 200, 120)) && !Openings.IsLarge(new(0, 0, 1900, 40)), "and it isn't only a strip");
Check(Openings.Around(new(100, 100, 400, 300), new(0, 0, 1920, 1080), 40) == new Area(60, 60, 480, 380) && Openings.Around(new(-8, -8, 1936, 1096), new(0, 0, 1920, 1080), 40) == new Area(0, 0, 1920, 1080), "the app's shadow has room around it, but never on another monitor");
Check(Openings.LengthAt(100) == 650 && Openings.LengthAt(200) == 325 && Openings.LengthAt(0) == 2600 && Openings.LengthAt(9999) == 216, "the opening animation has the chosen speed, also when the file says nonsense");
{
    var (cloth, end, bottom) = (new System.Numerics.Vector4[Warp.Count], new Area(300, 40, 800, 600), new System.Numerics.Vector3(900, 1000, 70));
    PullOut.Lines(cloth, 0, end, bottom, 1000);
    Check(cloth[1..^1].All(l => l.X == 1000 && l.Y == 900 && l.Z == 70), "an app is pulled out of the bottom centre");
    PullOut.Lines(cloth, 1, end, bottom, 1000);
    Check(cloth[1] == new System.Numerics.Vector4(40, 700, 800, 0) && cloth[^2] == new System.Numerics.Vector4(640, 700, 800, 1), "and ends exactly where it really is");
    bool isCloth = true;
    for (int t = 0; t <= 50; t++)
    {
        PullOut.Lines(cloth, t / 50.0, end, bottom, 1000);
        for (int i = 1; i < cloth.Length; i++) isCloth &= cloth[i].X >= cloth[i - 1].X && cloth[i].Z <= cloth[i - 1].Z;
    }
    Check(isCloth, "on the way it never folds, and is never wider below than above");

    var (screen, app) = (new Area(1920, -200, 1000, 600), new Area(2000, 100, 300, 250)); // on another monitor
    bool returns = Enum.GetValues<Edge>().All(e => PullOut.TurnBack(PullOut.Turn(app, screen, e), screen, e) == app);
    Check(returns && PullOut.Turn(app, screen, Edge.Bottom) == new Area(80, 300, 300, 250) && PullOut.Turn(app, screen, Edge.Top) == new Area(80, 50, 300, 250)
        && PullOut.Turn(app, screen, Edge.Left) == new Area(300, 620, 250, 300) && PullOut.Turn(app, screen, Edge.Right) == new Area(300, 80, 250, 300), "it can come out of every edge, which is turned to the bottom for it");
    var set = Settings.Current;
    (set.PullEdge, set.PullSpot, set.PullRandom) = (new Settings().PullEdge, new Settings().PullSpot, false); // the user's own may be another
    Check(PullOut.Next() == new Place(Edge.Bottom, Spot.Middle), "out of the bottom centre, unless another place is chosen");
    (set.PullRandom, set.PullLeftOut) = (true, [.. Place.All.Where(p => p.Edge != Edge.Left).Select(p => p.Name)]);
    var pulls = Enumerable.Range(0, 100).Select(_ => PullOut.Next()).ToList();
    Check(pulls.Distinct().Count() == 3 && pulls.All(p => p.Edge == Edge.Left) && pulls.Zip(pulls.Skip(1)).All(p => p.First != p.Second), "Random takes only the places that aren't left out, and never the same twice in a row");
    set.PullLeftOut = [.. Place.All.Select(p => p.Name)];
    Check(PullOut.ForRandom.Count == 12, "with none left it takes them all");
    (set.PullRandom, set.PullLeftOut) = (false, []);
    (set.Opening, set.OpeningLeftOut) = (Opening.Random, [Opening.Build, Opening.Dust, Opening.Blueprint]);
    var tried = Enumerable.Range(0, 60).Select(_ => Openings.Next()).ToList();
    Check(tried.Distinct().Count() == 2 && tried.All(w => w is Opening.Deblur or Opening.PullOut) && tried.Zip(tried.Skip(1)).All(w => w.First != w.Second), "a random opening is one of those that aren't left out, and never the same twice in a row");
    var came = new Openings.Way(Opening.Deblur, new(Edge.Left, Spot.End), Edge.Top);
    bool sameBack = came.Back().How == Opening.Deblur;
    set.OpeningLeftOut = [.. Openings.All];
    Check(sameBack && Openings.ForRandom.Count == 5, "an app that came by chance leaves the same way; with all left out, all are in");
    (set.Opening, set.OpeningLeftOut) = (Opening.Dust, []);
    Check(Openings.Next() == Opening.Dust && came.Back() is { How: Opening.Dust, From: { Edge: Edge.Bottom, Spot: Spot.Middle } }, "but with what is chosen now, if something is chosen");
    set.Opening = Opening.Off;
}
{
    // An app painted by hand: a darker sidebar with an icon and a line, and two lines on white.
    const int wide = 800, high = 500;
    var app = new int[wide * high];
    void Fill(int x, int y, int w, int h, int colour) { for (int j = y; j < y + h; j++) app.AsSpan(j * wide + x, w).Fill(colour); }
    void Write(int x, int y, int letters) { for (int i = 0; i < letters; i++) Fill(x + i * 7, y, 4, 12, 0x202020); }
    Fill(0, 0, wide, high, 0xFFFFFF);
    Fill(0, 0, 196, high, 0xEAEEF6);
    Fill(20, 40, 20, 20, 0x008080);
    Write(60, 44, 12);
    Write(300, 100, 30);
    Write(300, 140, 20);
    var found = Parts.Read(app, wide, high, 1);
    Check(found.Colour == 0xFFFFFF && found.Panes is [{ Box: (0, 0, 196, 500), Colour: 0xEAEEF6 }], "an app's sidebar is found by its colour");
    Check(found.Icons is [{ Box: (20, 40, 20, 20), Layer: 1, Colour: 0xEAEEF6 }] && found.Texts is [{ Box: (60, 44, 81, 12), Layer: 1 }, { Box: (300, 100, 207, 12), Layer: 0 }, { Layer: 0 }], "and its writing and icons, each in its pane");
    Check(!found.IsSettled(null, 1) && found.IsSettled(Parts.Read(app, wide, high, 1), 1), "it is built once it has stopped changing");
    Fill(0, 0, wide, high, 0xFFFFFF);
    Check(!Parts.Read(app, wide, high, 1).IsSettled(Parts.Read(app, wide, high, 1), 1) && Parts.Read(app, wide, high, 1) is { Panes: [], Texts: [], Icons: [] }, "but not while it is still empty");

    var agents = Enumerable.Range(0, 6).Select(i => new System.Numerics.Vector2(i * 200, 0)).ToArray();
    var plan = BuildPlan.Make(found, new(100, 50), agents, 1);
    bool follows = plan.Ways.Zip(agents).All(w => w.First.Count == 0 || w.First[0].From == w.Second && w.First.Zip(w.First.Skip(1)).All(p => p.First.To == p.Second.From && p.First.End <= p.Second.Start + 0.001));
    Check(follows && plan.Ways.Sum(w => w.Count) > 4, "an agent does one thing after the other, and never jumps");
    Check(plan.Texts[0].Start >= plan.Panes[0].End && plan.Icons[0] >= plan.Panes[0].End && plan.Texts.All(t => t.End <= plan.Length), "a pane is there before what is in it");
    var page = found with { Texts = [.. Enumerable.Range(0, 600).Select(i => new Part(new(20 + i % 4 * 180, 20 + i / 4 * 3, 170, 10), 0, 0))] };
    Check(BuildPlan.Make(page, default, agents, 1).Length <= 1700.001, "a full page doesn't take longer");
}
var copies = new Copies();
Check(!copies.IsCopy("dyna.whatsapp", "Ann", " हाय\u200e there", 0) && copies.IsCopy("Chrome", "Ann", "हाय there\nweb.whatsapp.com", 900), "a message that also comes from the browser is shown once");
Check(!copies.IsCopy("Chrome", "Ann", "ok", 1000) && !copies.IsCopy("Chrome", "Ann", "ok", 2000) && copies.IsCopy("dyna.whatsapp", "Ann", "ok", 2100) && copies.IsCopy("dyna.whatsapp", "Ann", "ok", 2200) && !copies.IsCopy("dyna.whatsapp", "Ann", "ok", 2300), "\"ok\" sent twice is two messages, also with copies");
Check(!copies.IsCopy("dyna.whatsapp", "Ann", "later", 3000) && !copies.IsCopy("Chrome", "Ben", "later", 3100) && !copies.IsCopy("Chrome", "Ann", "later", 30000), "somebody else's, or one long after, is no copy");
var repeats = new Repeats();
Check(!repeats.IsRepeat("a", 0) && repeats.IsRepeat("a", 1000) && repeats.IsRepeat("a", 2000) && !repeats.IsRepeat("b", 2000) && !repeats.IsRepeat("a", 10000), "the same notification within 10 s is shown once");
Check(OneTimeCode.Call().IsMatch("Mum\nIncoming video call") && !OneTimeCode.Call().IsMatch("Call me when the incoming goods are here"), "recognises a ringing call");

Settings.Current.NoticeSizes["Chat"] = new(350, 3);
Check(Settings.Current.SizeFor("Chat") == new NoticeSize(350, 3) && Settings.Current.SizeFor("Mail") == Settings.Current.NoticeSize, "an app with its own length has it, the others have that of all");
Settings.Current.NoticeSizes.Remove("Chat");
var sized = new Settings { IslandSizes = { [IslandKind.Audio] = 125, [IslandKind.Calls] = 9000 }, IslandLengths = { [IslandKind.Audio] = 50, [IslandKind.Status] = 50 } };
Check(sized.ScaleOf(IslandKind.Audio) == 1.25 && sized.ScaleOf(IslandKind.Status) == 1 && sized.ScaleOf(IslandKind.Calls) == 5 && sized.LengthOf(IslandKind.Audio) == 0.5 && sized.LengthOf(IslandKind.Status) == 1, "each kind of island has its own size, within limits");
Check(new StatusItem(true).Kind == IslandKind.Status && new NoticeItem(new("", null, default, "", ""), false, []).Kind == IslandKind.Notifications, "and is known by what it shows");
double up = Orbit.Length(42, 90, 21);
Check(Enumerable.Range(0, (int)up).All(d => (Orbit.PointAt(d + 1, 42, 90, 21) - Orbit.PointAt(d, 42, 90, 21)).Length < 1.01), "the light goes around an upright island too");

Check(Settings.Complete([Section.Modes, Section.Modes, Section.Clock]).SequenceEqual([Section.Modes, Section.Clock, Section.Levels, Section.Switches]) && Settings.Complete(null).Count == 4, "an incomplete order of the control panel is completed");

DeviceKind? Sure(string name, int? major = null, int? minor = null, int? appearance = null) => Device.Identify(name, major, minor, appearance) is { Sure: true } found ? found.Kind : null;
Check(Sure("AB24XTK01", appearance: 961) == DeviceKind.Keyboard && Sure("FLOW", appearance: 962) == DeviceKind.Mouse && Sure("Xbox Wireless Controller", appearance: 964) == DeviceKind.Gamepad && Sure("Redmi Note 11 Pro", 2, 3) == DeviceKind.Phone, "believes what keyboards, mice, gamepads and phones say they are");
Check(Sure("Old keyboard", 5, 0x10) == DeviceKind.Keyboard && Sure("Old mouse", 5, 0x20) == DeviceKind.Mouse && Sure("Old pad", 5, 2) == DeviceKind.Gamepad, "also over classic Bluetooth");
Check(Sure("Shashwat\u2019s buds", 4, 1) == DeviceKind.Earbuds && Sure("AirPods Pro", 4, 6) == DeviceKind.Earbuds && Sure("AirPods Max", 4, 6) == DeviceKind.Headphones && Sure("boAt Rockerz 450", 4, 1) == DeviceKind.Headphones && Sure("Wireless Mic", 4, 1) == DeviceKind.Microphone, "tells sound devices apart by their names");
Check(Device.Identify("Audio Array", 4, 1, null) == (DeviceKind.Headset, false) && Device.Identify("X1", null, null, null) == (DeviceKind.Other, false), "isn't sure when neither says it");
Check(Devices.Merge([new("Mouse", false, DeviceKind.Mouse, true), new("Mouse", true, DeviceKind.Other, false), new("", true, DeviceKind.Other, false)]) is [{ Name: "Mouse", Connected: true, Kind: DeviceKind.Mouse }], "several entries of one device are one");
var arrivals = new Arrivals();
string Told(long at, params string[] connected) => string.Join(" ", arrivals.News(connected, at).Select(n => (n.Connected ? "+" : "-") + n.Name));
Check(Told(0, "Mouse") == "" && Told(1000, "Mouse", "Buds") == "+Buds" && Told(1100, "Mouse", "Buds") == "", "a device that connects is news, one that was there before isn't");
Check(Told(5000, "Mouse") == "" && Told(6000, "Mouse", "Buds") == "" && Told(7000, "Mouse") == "" && Told(8900, "Mouse") == "" && Told(9000, "Mouse") == "-Buds" && Told(9100, "Mouse") == "" && Told(9200, "Mouse", "Buds") == "+Buds", "one that disconnects is news after 2 s, a short interruption isn't");

Check(Level.OnDial(-1, 1) is < 0.01 && Level.OnDial(0, -1) is > 0.49 and < 0.51 && Level.OnDial(1, 1) is > 0.99 && Level.OnDial(0.1, 1) == 1 && Level.OnDial(-0.1, 1) == 0, "a dial goes from the bottom left over the top to the bottom right");
Check(AudioView.SleekFor(500) == 188 && AudioView.SleekFor(150.7) == 150 && AudioView.SleekFor(120) == 92 && AudioView.SleekFor(50) == AudioView.Smallest, "sleek audio islands get smaller when there are many");

double[] parts = [90, 60, 50];
Check(PanelEditor.Slot(parts, 0) == 0 && PanelEditor.Slot(parts, 44) == 0 && PanelEditor.Slot(parts, 46) == 1 && PanelEditor.Slot(parts, 130) == 2 && PanelEditor.Slot(parts, 200) == 3, "a dragged part goes to the nearest place");

SensorUse Uses(string app, Sensor sensor, bool now = true, bool stopped = false) => new(app, app, sensor, now, stopped);
var sensorLog = new SensorLog();
Check(sensorLog.IsNews([Uses("Chat", Sensor.Microphone)], 0) && !Enumerable.Range(1, 60).Any(s => sensorLog.IsNews([Uses("Chat", Sensor.Microphone)], s * 1000)) && sensorLog.IsNews([Uses("Chat", Sensor.Microphone), Uses("Chat", Sensor.Camera)], 61_000), "an app that starts to listen is told once, and its camera when that comes");
Check(!sensorLog.IsNews([], 65_000) && !sensorLog.IsNews([Uses("Chat", Sensor.Microphone)], 70_000) && sensorLog.IsNews([Uses("Chat", Sensor.Microphone)], 80_000), "a short pause is not told again, a longer one is");
Check(sensorLog.IsNews([Uses("Map", Sensor.Location)], 100_000) && !sensorLog.IsNews([Uses("Map", Sensor.Location)], 3_000_000) && sensorLog.IsNews([Uses("Map", Sensor.Location)], 3_700_000), "a location that is asked for again and again is told once an hour");
Check(sensorLog.IsNews([Uses("", Sensor.Location)], 0) && !sensorLog.IsNews([Uses("", Sensor.Location)], 14_000_000) && sensorLog.IsNews([Uses("", Sensor.Location)], 14_400_000), "every four hours when nobody knows who it was");
Check(SensorUse.Say([Uses("Chat", Sensor.Location), Uses("Chat", Sensor.Microphone), Uses("Chat", Sensor.Camera)]) == ("Chat", "is using your microphone, camera and location") && SensorUse.Say([Uses("Chat", Sensor.Microphone), Uses("Web", Sensor.Camera)]) == ("Chat and Web", "are using your microphone and camera"), "says who uses what, all in one");
Check(SensorUse.Say([Uses("Map", Sensor.Location)]) == ("Map", "used your location") && SensorUse.Say([Uses("Chat", Sensor.Camera, now: false)]) == ("Chat", "used your camera") && SensorUse.Say([Uses("Chat", Sensor.Microphone, stopped: true)]) == ("Chat", "Microphone stopped"), "also what is over, or stopped");
Check(SensorUse.Join([Uses("Chat", Sensor.Microphone)], [Uses("Chat", Sensor.Camera)]).SequenceEqual([Uses("Chat", Sensor.Microphone, now: false), Uses("Chat", Sensor.Camera)]), "what comes while the island is there joins it");
var asked = new LocationWatch();
string Located(long at, uint? count, params (string, long)[] entries) => string.Join(" ", asked.News(at, count, entries.ToDictionary(e => e.Item1, e => e.Item2)).Select(a => a.Length == 0 ? "?" : a));
Check(Located(0, 5, ("Map", 1)) == "" && Located(1000, 6, ("Map", 2)) == "Map" && Located(2000, 7, ("Map", 2)) == "" && Located(9000, 7, ("Map", 2)) == "", "tells who asked for the location, and not a second time without a name");
Check(Located(10_000, 8, ("Map", 2)) == "" && Located(13_000, 8, ("Map", 2)) == "?" && Located(14_000, 8, ("Map", 2)) == "", "only that somebody did, where Windows doesn't say who");
Check(Located(20_000, 9, ("Map", 2), ("*service", 1)) == "" && Located(30_000, 9, ("Map", 2), ("*service", 1)) == "" && Located(31_000, null, ("Map", 3), ("*service", 1)) == "Map", "services of the PC are left out, and it works without the counter");
Check(!new SensorUse(@"C:\Windows\explorer.exe", "", Sensor.Camera, true).CanClose && !new SensorUse("", "", Sensor.Location, true).CanClose && new SensorUse(@"D:\Chat\chat.exe", "", Sensor.Camera, true).CanClose, "offers to close apps, but nothing of Windows");

foreach (var (title, app, browser, name) in new (string, string, bool, string?)[]
{
    ("(3) Inbox - Google Chrome", "Google Chrome", true, "Inbox"),
    ("Cats - YouTube - Google Chrome", "Google Chrome", true, "Cats - YouTube"),
    ("Secret - Google Chrome (Incognito)", "Google Chrome", true, ScreenTime.PrivateWindow),
    ("Geheim - Google Chrome (Inkognito)", "Google Chrome", true, ScreenTime.PrivateWindow),
    ("News and 3 more pages - Personal - Microsoft\u200B Edge", "Microsoft Edge", true, "News"),
    ("New tab - [InPrivate] - Microsoft\u200B Edge", "Microsoft Edge", true, ScreenTime.PrivateWindow),
    ("Wiki — Mozilla Firefox", "Firefox", true, "Wiki"),
    ("Wiki — Mozilla Firefox Private Browsing", "Firefox", true, ScreenTime.PrivateWindow),
    ("Page - Brave", "Brave Browser", true, "Page"),
    ("Page - Brave (Private)", "Brave Browser", true, ScreenTime.PrivateWindow),
    ("● Program.cs - Dyna - Visual Studio Code", "Visual Studio Code", false, "Program.cs - Dyna"),
    ("#general | Friends - Discord", "Discord", false, "#general | Friends"),
    ("Downloads", "Windows Explorer", false, "Downloads"),
    ("Discord", "Discord", false, null),
    ("", "Discord", false, null),
})
    Check(ScreenTime.NameOf(title, app, browser) == name, $"window \"{title}\": {name ?? "none"}");
Check(ScreenTime.Text(30) == "under 1 min" && ScreenTime.Text(59 * 60 + 59) == "59 min" && ScreenTime.Text(7200) == "2 h" && ScreenTime.Text(3900) == "1 h 5 min", "writes times");
var drain = new Drain();
drain.Use("Game", 10);
Check(drain.Look(80, false).Count == 0, "what was before the first level is unknown");
drain.Use("Game", 30); drain.Use("Chat", 10); drain.Use(null, 10);
Check(drain.Look(80, false).Count == 0 && drain.Look(75, false) is { Count: 2 } lost && Math.Abs(lost["Game"] - 3) < 1e-9 && Math.Abs(lost["Chat"] - 1) < 1e-9, "shares out what the battery lost by time, also to nobody");
drain.Use("Game", 10);
Check(drain.Look(74, true).Count == 0 && drain.Look(90, true).Count == 0 && drain.Look(90, false).Count == 0, "nothing while plugged in");
drain.Use("Game", 10); drain.Forget();
Check(drain.Look(40, false).Count == 0, "nor what was lost asleep");
var lines = new List<string>();
var journal = new Journal((at, what) => lines.Add($"{Journal.TimeOf(at)}\t{what}"));
Dictionary<string, string> Apps(params string[] names) => names.ToDictionary(n => n, n => n + ".exe");
void Watch(int from, int to, string? app, string title, int percent, params string[] apps) { for (int at = from; at < to; at++) journal.Look(at, app, title, Apps(apps), (percent, false)); }
journal.Break(3600, Journal.Startup);
Watch(3600, 4200, "Chrome", "YouTube", 80, "Chrome");
Watch(4200, 4800, "Chrome", "Mail", 78, "Chrome", "Code");
Watch(4800, 5400, "Code", "a.cs", 78, "Chrome", "Code");
Watch(5400, 5700, null, "", 78, "Chrome", "Code");
for (int at = 5700; at < 6000; at++) journal.Look(at, "Code", $"{at} of 9000", Apps("Code"), (77, false)); // a title that never rests
journal.Break(6000, "shutdown");
Check(lines.SequenceEqual([
    "01:00:00\t======startup======", "01:00:00\topen\tChrome\tChrome.exe", "01:00:00\tbattery\t80", "01:00:00\tfront\tChrome\tYouTube",
    "01:10:00\topen\tCode\tCode.exe", "01:10:00\tbattery\t78", "01:10:03\tfront\tChrome\tMail", "01:20:00\tfront\tCode\ta.cs", "01:30:00\taway",
    "01:35:00\tclose\tChrome", "01:35:00\tbattery\t77", "01:35:00\tfront\tCode\t5700 of 9000", "01:40:00\t======shutdown======"]), "2400 looks become 13 lines, one for each change");
var use = new DayUse().Add(lines);
Check(use.Total == 2100 && use.Apps["Chrome"] is { Seconds: 1200, Program: "Chrome.exe" } chrome && chrome.Windows["YouTube"] == 603 && chrome.Windows["Mail"] == 597 && use.Apps["Code"].Seconds == 900, "and the day is added up from them");
Check(Math.Abs(use.Apps["Chrome"].Battery - 2 - 600 / 1500.0) < 1e-9 && Math.Abs(use.Apps["Code"].Battery - 600 / 1500.0) < 1e-9 && use.Battery[^1] is { Minute: 100, Percent: 77, Last: true }, "with the battery");
Check(use.Front.Select(s => (s.App, s.Title, s.From, s.To)).SequenceEqual([("Chrome", "YouTube", 3600, 4203), ("Chrome", "Mail", 4203, 4800), ("Code", "a.cs", 4800, 5400), ("Code", "5700 of 9000", 5700, 6000)])
    && use.Open.Select(s => (s.App, s.From, s.To)).SequenceEqual([("Chrome", 3600, 5700), ("Code", 4200, 6000)]), "tells from when to when each app was open, and in front");
Check(TimelineChart.Lanes(use, 0, 86400).SequenceEqual(["Chrome", "Code"]) && TimelineChart.Lanes(use, 4700, 5400).SequenceEqual(["Code", "Chrome"]) && TimelineChart.Lanes(use, 7200, 10800).Count == 0, "the apps that were in front the longest come first");
Span F(string app, string title, int from, int to) => new(app, title, from, to);
Check(Sessions.Of([F("A", "x", 0, 300), F("A", "y", 300, 900), F("B", "", 900, 930), F("A", "x", 930, 1200), F("B", "", 1200, 1500), F("A", "x", 4000, 4200)], 100, 4100).SequenceEqual([F("A", "y", 100, 1200), F("B", "", 1200, 1500), F("A", "x", 4000, 4100)]), "a quick look at another app doesn't split a session");
lines.AddRange(["02:00:00\t======awake======", "02:00:00\tbattery\t70", "02:00:00\tfront\tChrome\tMail", "02:0"]);
use = new DayUse().Add(lines, until: 7260);
Check(use.Apps["Chrome"].Seconds == 1260 && use.Total == 2160 && BatteryChart.Stretches(use.Battery).Count == 2, "a shutdown closes everything, and a cut off line does no harm");
var desk = new List<string>();
journal = new Journal((at, what) => desk.Add($"{Journal.TimeOf(at)}\t{what}"));
Area full = new(0, 0, 1920, 1080), half = new(0, 0, 960, 1080), rest = new(960, 0, 960, 1080);
void Put(int at, string app, int? id, params WindowSeen[] windows) => journal.Look(at, app, "", windows.Select(w => w.App).Append(app).Distinct().ToDictionary(n => n, n => n + ".exe"), null, id, windows, "0,0,1920,1080");
journal.Break(100, Journal.Started);
Put(100, "Web", 1, new(1, "Web", full, false), new(2, "Code", default, true));
Put(101, "Web", 1, new(1, "Web", full, false), new(2, "Code", default, true));
for (int i = 0; i < 20; i++) Put(110 + i, "Web", 1, new WindowSeen(1, "Web", new(i * 10, 0, 960, 1080), false), new(2, "Code", default, true)); // dragged
Put(130, "Web", 1, new(1, "Web", half, false), new(2, "Code", default, true));
Put(131, "Web", 1, new(1, "Web", half, false), new(2, "Code", default, true));
Put(200, "Code", 2, new(2, "Code", rest, false), new(1, "Web", half, false));
Put(300, "Web", 3, new(3, "Web", full, false), new(2, "Code", rest, false), new(1, "Web", half, false));
Put(400, "Code", 2, new(2, "Code", rest, false), new(1, "Web", default, true));
journal.Break(500, "sleep");
Check(desk.Count(l => l.Contains("\twindow\t1\t")) == 2 && desk.Count == 20, "a window that is dragged is written once, where it is let go");
var past = new DeskHistory(desk);
string Seen(int at) => string.Join(" ", past.At(at).Windows.Select(w => $"{w.Id}@{w.Place.X},{w.Place.Width}")) + (past.At(at).Front is { } f ? $" front {f.Id}" : "") + (past.At(at).Hidden.Count > 0 ? " hidden " + string.Join(",", past.At(at).Hidden) : "");
Check(Seen(100) == "1@0,1920 front 1 hidden Code" && Seen(150) == "1@0,960 front 1 hidden Code" && Seen(250) == "1@0,960 2@960,960 front 2" && Seen(350) == "1@0,960 2@960,960 3@0,1920 front 3" && Seen(450) == "2@960,960 front 2 hidden Web", "the desktop of any moment comes back, from the back to the front");
Check(Seen(250) == "1@0,960 2@960,960 front 2" && past.At(250) == past.At(260) && past.At(250).Screens.Single() == full, "also backwards, and it is the same as long as nothing changes");
Check(past.At(50) is { On: false, Windows.Count: 0 } && past.At(600) is { On: false, Windows.Count: 0, Off: "The PC was asleep" }, "nothing is made up for the time before and after");
Check(past.Lanes.Select(l => l.Name).SequenceEqual(["Code", "Web", "Web 2"]) && past.Lanes[1].Open.SequenceEqual([(100, 500)]) && past.Lanes[1].Front.SequenceEqual([(100, 200)]) && past.Lanes[2].Open.SequenceEqual([(300, 400)]) && past.Lanes[0].Front.SequenceEqual([(200, 300), (400, 500)]), "each window has a lane, also the second one of an app");
var apps26 = new DeskHistory(lines, 7260);
Check(apps26.At(4000) is { On: true, HasPlaces: false, Windows.Count: 0, Apps: ["Chrome"] } && apps26.Lanes.Single(l => l.App == "Code").Open.SequenceEqual([(4200, 6000)]), "days from before have their apps, but no places");
Check(new DeskHistory([]).IsEmpty && new DeskHistory(["nonsense", "10:00:00\twindow\tx\ty\tz", "10:00:00\torder"]).At(40000).Windows.Count == 0 && Area.Read("1,2,0,4") is null, "a damaged file does no harm");
Check(new DayUse().Add(desk).Total == 400, "and the sums stay the same");
ScreenTime.Folder = Path.Combine(Path.GetTempPath(), "dyna-test-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(ScreenTime.Folder);
var dayFile = Path.Combine(ScreenTime.Folder, "2026-01-05.txt");
File.WriteAllLines(dayFile, ["10:00:00\t======startup======", "10:00:00\tfront\tChat\t"]);
File.SetLastWriteTime(dayFile, new DateTime(2026, 1, 5, 10, 5, 0));
ScreenTime.Repair();
ScreenTime.Repair();
Check(File.ReadAllLines(dayFile).Count(l => l.Length > 0) == 3 && ScreenTime.Of(new(2026, 1, 5)) is { Total: 300 }, "after a power failure, the day ends when the PC was last known to run");
Directory.Delete(ScreenTime.Folder, true);
Check(Desktop.Battery() is null or { Percent: >= 0 and <= 100 } && Desktop.IdleFor < 1_000_000_000, "reads the battery and how long nobody was there");

var bright = Enumerable.Repeat(0x00E0E0E0, 400 * 300).ToArray();
var canvas = (int[])bright.Clone();
var night = new Nightfall(bright, 400, 300, 1, 5);
void Paint(double at) { unsafe { fixed (int* to = canvas) night.Draw(at, to, 400); } }
double Light() => canvas.Average(p => p & 255);
Paint(0);
bool untouched = canvas.SequenceEqual(bright);
var falling = new List<double>();
for (double at = 0; at <= night.Length; at += 0.1) { Paint(at); falling.Add(Light()); }
Paint(night.Length);
Check(untouched && canvas.All(p => p == 0) && falling.Zip(falling.Skip(1)).All(p => p.Second <= p.First + 1) && night.Length is > 4.5 and < 6, "darkness falls over the whole picture, and only gets darker");
Paint(0); Paint(1.4);
Check(canvas.Count(p => (p & 255) > 215) > canvas.Length / 4 && canvas.Count(p => p == 0) > canvas.Length / 20, "a letter burns only its own shape, and between them the picture stays as it was");
for (double at = night.Length; at > 0; at -= 0.16) Paint(at);
Paint(0);
Check(canvas.SequenceEqual(bright), "and gives all of it back when it is stopped");

var dust = new Dust(bright, 400, 300, 1, 5);
void Blow(double at) { unsafe { fixed (int* to = canvas) dust.Draw(at, to, 400); } }
double Patch(int x, int y) { double sum = 0; for (int i = 0; i < 80 * 60; i++) sum += canvas[(y + i / 80) * 400 + x + i % 80] & 255; return sum / 4800; }
Blow(0);
bool whole = canvas.SequenceEqual(bright);
Blow(2.6);
Check(whole && Patch(0, 0) < 60 && Patch(320, 240) == 0xE0 && Light() is > 60 and < 200, "the screen turns to dust from the top left corner on");
Blow(dust.Length);
bool nothing = canvas.All(p => p == 0);
Blow(0);
Check(nothing && canvas.SequenceEqual(bright), "until nothing is left, and all of it comes back when it is stopped");

void On(IFading way, double at) { unsafe { fixed (int* to = canvas) way.Draw(at, to, 400); } }
foreach (var look in Fading.All)
{
    var pattern = Enumerable.Range(0, 400 * 300).Select(i => i / 4 % 2 == 0 ? 0xF0F0F0 : 0x203040).ToArray();
    var way = Fading.Make(look, (int[])pattern.Clone(), 400, 300, 0.5, 3);
    var seen = (int[])pattern.Clone();
    void Show(double at) { unsafe { fixed (int* to = seen) way.Draw(at, to, 400); } }
    Show(0);
    bool same = seen.SequenceEqual(pattern);
    for (double at = 0; at < way.Length; at += 0.1) Show(at);
    Show(way.Length);
    bool black = seen.All(p => p == 0);
    for (double at = way.Length; at > 0; at -= 0.16) Show(at);
    Show(0);
    Check(same && black && seen.SequenceEqual(pattern) && way.Length is > 1.5 and < 9, $"{look}: begins with the screen as it is, ends in the dark, and gives it back");
}
var kept = (Settings.Current.SleepLook, Settings.Current.SleepLeftOut); // in memory only
Settings.Current.SleepLook = SleepLook.Random;
Settings.Current.SleepLeftOut = [.. Fading.All.Skip(3)];
var picks = Enumerable.Range(0, 200).Select(_ => Fading.Next()).ToList();
Check(picks.Distinct().Order().SequenceEqual(Fading.All.Take(3)) && picks.Zip(picks.Skip(1)).All(p => p.First != p.Second), "random takes only those that were chosen, and never the same twice in a row");
Settings.Current.SleepLeftOut = [.. Fading.All.Skip(1)];
bool onlyOne = Enumerable.Range(0, 5).All(_ => Fading.Next() == Fading.All[0]);
Settings.Current.SleepLeftOut = [.. Fading.All];
Check(onlyOne && Fading.ForRandom.Count == Fading.All.Count, "a single one is taken again and again, and with none left all are");
(Settings.Current.SleepLook, Settings.Current.SleepLeftOut) = kept;
IFading shred = Fading.Make(SleepLook.Shred, bright, 400, 300, 0.5, 1), zip = Fading.Make(SleepLook.Zip, bright, 400, 300, 0.5, 1), fall = Fading.Make(SleepLook.Fall, bright, 400, 300, 0.5, 1), close = Fading.Make(SleepLook.Close, bright, 400, 300, 0.5, 1);
On(shred, 1.4);
bool shredded = Patch(0, 0) == 0 && Patch(160, 60) > 150 && canvas.Skip(280 * 400).Take(400).Count(p => p == 0) > 20;
On(zip, 1.2);
bool zipped = canvas[285 * 400 + 25] == 0 && canvas[0] == bright[0] && canvas[60 * 400 + 340] == bright[0];
On(fall, 2.2);
bool fell = Patch(160, 0) == 0 && Light() > 5;
On(close, 1.1);
Check(shredded && zipped && fell && Patch(160, 0) == 0 && Patch(160, 235) > 20, "it is shredded from the middle down, unzipped from the bottom left, falls, and closes downwards");
IFading decay = Fading.Make(SleepLook.Decay, bright, 400, 300, 1, 1), disco = Fading.Make(SleepLook.Disco, bright, 400, 300, 0.5, 1);
On(decay, 3);
var blocks = Enumerable.Range(0, 25 * 18).Select(i => Enumerable.Range(0, 256).Select(p => canvas[(i / 25 * 16 + p / 16) * 400 + i % 25 * 16 + p % 16]).Distinct().Count()).ToList();
bool sick = blocks.All(b => b == 1) && canvas.Contains(0) && canvas.Contains(bright[0]);
On(disco, 1.5);
bool untouchedYet = (canvas[299 * 400] & 255) is > 110 and < 0xE0;
On(disco, 3.8);
int holes = canvas.Count(p => (p & 255) < 60);
On(disco, 7.1);
Check(sick && untouchedYet && holes is > 5_000 and < 110_000 && Patch(0, 200) < 60 && Patch(160, 70) > 25, "it decays in blocks of 16, and the room gets darker and the light of the mirror ball takes all of it, while the ball is still there");
IFading ripple = Fading.Make(SleepLook.Ripple, bright, 400, 300, 0.5, 1), flash = Fading.Make(SleepLook.Flash, bright, 400, 300, 0.5, 1);
On(ripple, 1.7);
Check(Patch(160, 120) == 0 && canvas[0] == bright[0] && canvas[^1] == bright[^1], "the wave wipes from the middle outwards");
On(flash, 1.1);
bool only = canvas[100 * 400 + 200] >> 8 == 0 && (canvas[299 * 400] & 255) > 190;
On(flash, 2.11);
Check(only && Light() < 60, "the dark light is only near the top at first, then darkens everything at once");

IExtension brand = new Fake("Brand"), other = new Fake("Other"), windows = new Fake("Windows");
Check(ExtensionList.Choose([brand, windows], null) == brand && ExtensionList.Choose([brand, other, windows], "Other") == other && ExtensionList.Choose([windows], "Brand") == windows, "modes come from the chosen extension, else the first, else Windows");
Check(ExtensionList.Ask<string>(() => throw new InvalidOperationException()) is null, "a failing extension is like one without an answer");

var second = new Desktop.RECT { Left = 1920, Top = 100, Right = 2920, Bottom = 800 };
var top = new Place(Edge.Top, Spot.Middle);
Check(top.IsAsked(second, (2220, 100)) && top.IsAsked(second, (2620, 100)) && !top.IsAsked(second, (2219, 100)) && !top.IsAsked(second, (2621, 100)) && !top.IsAsked(second, (2420, 101)), "the middle 40% of the top edge opens it, also on a second screen");
string Asked(int x, int y) => string.Join(" ", Place.All.Where(p => p.IsAsked(second, (x, y))).Select(p => p.Name));
Check(Asked(2100, 100) == "Top, left" && Asked(2750, 799) == "Bottom, right" && Asked(1920, 450) == "Left, centre" && Asked(2919, 650) == "Right, bottom" && Asked(1920, 250) == "Left, top", "every place is opened at its own part of the edge");
Check(Asked(1920, 100) == "" && Asked(2919, 100) == "" && Asked(2919, 799) == "" && Asked(2400, 400) == "" && Place.All.Count() == 12, "the corners and the middle of the screen open nothing");

string Json(string version, string name, string url, string digest) => $$"""{"tag_name":"{{version}}","assets":[{"name":"LICENSE","browser_download_url":"x","size":1},{"name":"{{name}}","browser_download_url":"{{url}}","digest":"{{digest}}","size":188}]}""";
Release? Take(string json) => SnipperSetup.Choose(GitHub.Read(json, "Snipper"));
const string from = "https://github.com/Shashwat-Gupta57/Snipper/releases/download/v2.5.0/Snipper.exe";
Check(Take(Json("v2.5.0", "Snipper.exe", from, "sha256:ab")) is { Sha256: "ab", Size: 188 } && Take(Json("v3.0.1", "Snipper.exe", from, "sha256:ab")) is not null, "takes Snipper 2.5.0 and newer");
Check(Take(Json("v2.4.0", "Snipper.exe", from, "sha256:ab")) is null, "not an older one, which would open its windows");
Check(Take(Json("v2.5.0", "Snipper.exe", from, "")) is null && Take(Json("v2.5.0", "Snipper.exe", "https://example.com/Snipper.exe", "sha256:ab")) is null && Take(Json("v2.5.0", "Other.exe", from, "sha256:ab")) is null, "nor one without a checksum, from elsewhere, or still being built");
Release? Update(string? rather, params string[] names) => GitHub.Read($$"""{"tag_name":"v7.0.0","assets":[{{string.Join(",", names.Select(n => $$"""{"name":"{{n}}","browser_download_url":"https://github.com/Shashwat-Gupta57/Dyna/releases/download/v7.0.0/{{n}}","digest":"sha256:ab","size":1}"""))}}]}""", "Dyna", rather);
Check(Update("Dyna-update-10.0.15.zip", "Dyna.exe", "Dyna-update-10.0.15.zip")!.Url.EndsWith("/Dyna-update-10.0.15.zip"), "an update is the small file where it fits the installed .NET");
Check(Update("Dyna-update-10.0.15.zip", "Dyna-update-10.0.16.zip", "Dyna.exe")!.Url.EndsWith("/Dyna.exe") && Update(null, "Dyna-update-10.0.15.zip", "Dyna.exe")!.Url.EndsWith("/Dyna.exe"), "and the complete one for another .NET, and for all versions that don't know the small one");
var halves = Directory.CreateTempSubdirectory("dyna-net-").FullName;
foreach (var (file, text) in new[] { (@"from\same", "1234"), (@"from\deep\cut", "1234"), (@"from\deep\gone", "1"), (@"to\same", "1234"), (@"to\deep\cut", "12"), (@"to\more", "") }) { Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(halves, file))!); File.WriteAllText(Path.Combine(halves, file), text); }
Check(Installer.Missing(Path.Combine(halves, "from"), Path.Combine(halves, "to")).Order().SequenceEqual([@"deep\cut", @"deep\gone"]) && Installer.Missing(Path.Combine(halves, "from"), Path.Combine(halves, "none")).Count() == 3, "a .NET that was copied halfway is made whole");
Directory.Delete(halves, true);
using (Shot screenful = new(new(0, 0, 40, 30)), part = new(new(10, 5, 20, 10)), besides = new(new(30, 5, 20, 10)))
{
    unsafe { ((int*)screenful.Pixels)[5 * 40 + 10] = 0x123456; }
    bool isIn = part.Take(screenful);
    unsafe { Check(isIn && ((int*)part.Pixels)[0] == 0x123456 && !besides.Take(screenful), "an app that has closed is cut out of the picture from the click before, but not out of one of another screen"); }
}
Check(Desktop.IsStart(@"C:\Windows\SystemApps\Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy\StartMenuExperienceHost.exe") && Desktop.IsStart("searchhost.exe") && !Desktop.IsStart(@"C:\Windows\explorer.exe") && !Desktop.IsStart(null), "the status island comes with the Start menu and its search, and with nothing else");
// The lid does nothing while the PC goes off, and what it did before comes back in any case.
var lid = new FakeLid();
(Lid.IPlan realLid, string realFolder, Action realSleep) = (Lid.Plan, Lid.Folder, Lid.Sleep);
(Lid.Plan, Lid.Folder) = (lid, Directory.CreateTempSubdirectory("dyna-lid-").FullName);
int slept = 0;
Lid.Sleep = () => slept++;
Lid.Hold();
bool heldLid = lid.Now == (0, 0);
Lid.Hold(); // again, as after a crash: it must not take "nothing" for the choice
Lid.GiveBack();
Check(heldLid && lid.Now == (1, 2) && !File.Exists(Path.Combine(Lid.Folder, "lid.txt")), "closing the lid does nothing while the PC is about to go off, and then what it did before");
Lid.Hold();
lid.Now = (3, 0); // chosen by somebody meanwhile
Lid.GiveBack();
Check(lid.Now == (3, 2), "but not over something that was chosen meanwhile");
lid.Now = (1, 1);
Lid.Moved(true);
Lid.Late();
bool leftAlone2 = slept == 0;
Lid.Moved(false);
Lid.Hold();
Lid.Moved(true);
Lid.Late();
bool saved2 = slept == 1 && lid.Now == (1, 1);
Lid.Hold();
Lid.Moved(true);
Lid.Moved(false);
Lid.Late();
Check(saved2 && slept == 1, "a PC that is still on in a closed bag sleeps after all, and one that was opened doesn't");
Lid.GiveBack();
lid.Now = (0, 0);
Lid.Hold();
Check(!File.Exists(Path.Combine(Lid.Folder, "lid.txt")) && lid.Now == (0, 0), "a lid that does nothing anyway is left alone");
Lid.GiveBack();
Directory.Delete(Lid.Folder, true);
(Lid.Plan, Lid.Folder, Lid.Sleep) = (realLid, realFolder, realSleep);
// A download whose connection dies in the middle.
var dying = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
dying.Start();
_ = Task.Run(async () =>
{
    using var guest = await dying.AcceptTcpClientAsync();
    await guest.GetStream().WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 1000\r\n\r\nhalf"u8.ToArray());
    await Task.Delay(5000);
});
var patient = GitHub.Stalled;
GitHub.Stalled = TimeSpan.FromMilliseconds(400);
var halfFile = Path.Combine(Path.GetTempPath(), $"dyna-half-{Guid.NewGuid():N}", "a.exe");
bool gaveUp = false;
try { await GitHub.Download(new(new(1, 0, 0), $"http://127.0.0.1:{((System.Net.IPEndPoint)dying.LocalEndpoint).Port}/", "ab", 1000), halfFile, new Progress<int>(), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(4)); }
catch (System.Net.Http.HttpRequestException) { gaveUp = true; }
catch (TimeoutException) { }
GitHub.Stalled = patient;
dying.Stop();
Directory.Delete(Path.GetDirectoryName(halfFile)!, true);
Check(gaveUp, "a download that stands still is given up, instead of waiting forever");
const string chromeExe = @"C:\Program Files\Google\Chrome\Application\chrome.exe", edgeExe = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", waPage = WhatsAppLink.Page;
WhatsAppLink.Tab inChrome = new("1.", chromeExe, true), inEdge = new("2.", edgeExe, true), oldEdge = new("2.", edgeExe, false);
WhatsAppLink.Target To(string chosen, string? from, bool own = false, string page = waPage, params WhatsAppLink.Tab[] open) => WhatsAppLink.Decide(chosen, page, own, from, chromeExe, open);
Check(To("", edgeExe, open: [inChrome, inEdge]).Tab == "2." && To("", null, true, open: [inEdge, inChrome]).Tab == "1." && To("", null, true, open: [inEdge]).Tab == "2.", "a click on a message shows the tab it came from; one of Dyna's own the tab in the default browser, or else in another");
Check(To("", edgeExe, open: [oldEdge, inChrome]) == new WhatsAppLink.Target(null, false, edgeExe) && To("", null, true) == new WhatsAppLink.Target(null, false, null), "without a tab that can be shown, the page is opened there, or in the default browser");
Check(To(WhatsAppLink.Own, null, true, open: [inChrome]).IsOwn && To(WhatsAppLink.Own, chromeExe, open: [inChrome]).Tab == "1." && To(edgeExe, chromeExe, open: [inChrome]) == new WhatsAppLink.Target(null, false, edgeExe) && To(edgeExe, chromeExe, open: [inChrome, inEdge]).Tab == "2.", "or where the settings say");
Check(To("", chromeExe, page: "https://example.com/", open: [inChrome]) == new WhatsAppLink.Target(null, false, chromeExe), "another page is opened, also with WhatsApp in a tab");
Check(WhatsAppLink.Clean(" web.whatsapp.com ") == waPage && WhatsAppLink.Clean("") == waPage && WhatsAppLink.Clean("http://example.com/a?b=1") == "http://example.com/a?b=1" && WhatsAppLink.Clean("file:///C:/x.exe") is null && WhatsAppLink.Clean("C:\\x.exe") is null && WhatsAppLink.Clean("javascript:1") is null && WhatsAppLink.Clean("ms-settings://x.y") is null, "a page can be typed without https, and only a web page is taken");
InstalledBrowser[] both = [new("Google Chrome", chromeExe, BrowserFamily.Chromium), new("Microsoft Edge", edgeExe, BrowserFamily.Chromium)];
Check(WhatsAppLink.ProgramOf(new("Google Chrome", null, default, "Ann", "Hi") { AppId = "Chrome" }, both) == chromeExe && WhatsAppLink.ProgramOf(new("Microsoft Edge", null, default, "Ann", "Hi") { AppId = "MSEdge" }, both) == edgeExe && WhatsAppLink.IsFromWeb(new("Google Chrome", null, default, "Ann", "Hi\nweb.whatsapp.com")) && !WhatsAppLink.IsFromWeb(new("WhatsApp", null, default, "Ann", "web.whatsapp.com")), "the browser a message came through is known");
var shownIn = new List<object>();
web.Browser("9.", shownIn.Add);
web.Program("9.", chromeExe, true);
web.HasWhatsApp("9.");
Check(web.OpenTabs.Contains(new("9.", chromeExe, true)) && web.Show("9.", waPage) == chromeExe && System.Text.Json.JsonSerializer.Serialize(shownIn.Single()) == """{"type":"webshow","url":"https://web.whatsapp.com/"}""", "its extension is asked to show the tab");
web.Gone("9.");
Check(!web.OpenTabs.Any(t => t.Browser == "9.") && web.Show("9.", waPage) is null, "and not once it is closed");
var strange = Settings.Read("""{"Opening":"Teleport","OpeningLeftOut":["Dust","Teleport","Build"],"OpeningSpeed":140,"Closing":false,"FromTheFuture":{"a":1}}""");
Check(strange is { OpeningSpeed: 140, Closing: false } && strange.Opening == new Settings().Opening && strange.OpeningLeftOut.SequenceEqual([Opening.Dust, Opening.Build]), "a choice this version doesn't know costs only itself, not all settings");
bool broken = false;
try { Settings.Read("{ \"Opening\": "); } catch (System.Text.Json.JsonException) { broken = true; }
Check(broken, "a file cut short is still told apart");
Check(Updater.IsNewer(new(new(0, 10, 0), "", "", 0), new(0, 9, 1)) && !Updater.IsNewer(new(new(0, 9, 1), "", "", 0), new(0, 9, 1)) && !Updater.IsNewer(new(new(0, 9, 0), "", "", 0), new(0, 9, 1)) && !Updater.IsNewer(null, new(0, 9, 1)), "only a newer Dyna is an update");
var shell = Path.Combine(Environment.SystemDirectory, "cmd.exe");
Check(SnipperSetup.Explain(await SnipperSetup.Run(shell, ["/c", "exit 0"])) is null, "exit code 0 is success");
Check(SnipperSetup.Explain(await SnipperSetup.Run(shell, ["/c", "echo The disk is full 1>&2& exit 1"])) == "The disk is full", "exit code 1 gives the reason");
Check(SnipperSetup.Explain(await SnipperSetup.Run(shell, ["/c", "exit 2"]))!.StartsWith("The running Snipper"), "exit code 2 says that it was running");
Check(PcCheck.Describe("ASUSTeK COMPUTER INC.", "ASUS TUF Gaming F16 FX608JMR_FX608JMR") == "ASUS TUF Gaming F16 FX608JMR" && PcCheck.Describe("LENOVO", "82JQ") == "LENOVO 82JQ" && PcCheck.Describe("HP", "HP OMEN 16") == "HP OMEN 16" && PcCheck.Describe(null, null) == "This PC", "names the PC");
ExtensionList.Load();
Check(new[] { "ASUS Armoury Crate", "Lenovo", "HP", "Samsung" }.All(n => ExtensionList.All.Any(e => e.Name == n && e.Version is not null)), "carries the extensions for ASUS, Lenovo, HP and Samsung");

// ---- Brands, without such a PC: their firmware and services are played here.

int legion = 1;
var told = new List<string>();
// The power button
var plans = new FakeButtons();
string? ledger = null;
var hands = new Dyna.Power.ButtonActions(plans, () => ledger, w => ledger = w);
(Guid balanced, Guid quieter) = (plans.Active, Guid.NewGuid());
plans.Set(balanced, 1, 1, 1, 3);
plans.Set(quieter, 1, 2, 1, 1);
hands.Take();
Check(plans.Of(balanced) == "0 0 0 3" && ledger is not null && hands.IsOurs(1) && hands.IsOurs(2) && plans.Applied == 1, "the buttons are taken where they mean sleep, and other choices are left");
plans.PluggedIn = false;
Check(hands.IsOurs(1) && !hands.IsOurs(2) && !hands.IsOurs(4), "a press that Windows still answers itself is not for Dyna, nor the lid");
plans.Active = quieter;
hands.Check();
Check(plans.Of(balanced) == "1 1 1 3" && plans.Of(quieter) == "0 2 0 0" && !hands.IsOurs(1), "another power plan gives back the first one");
var after = new Dyna.Power.ButtonActions(plans, () => ledger, w => ledger = w); // as after a power failure
after.GiveBack();
Check(plans.Of(quieter) == "1 2 1 1" && ledger is null && !after.IsOurs(2), "what was left taken is given back at the next start");
after.Take();
plans.Set(quieter, 3, 2, 0, 0);
after.GiveBack();
Check(plans.Of(quieter) == "3 2 1 1", "but not over something that was chosen meanwhile");
nint Record(Guid provider, short number, byte[] data)
{
    nint record = System.Runtime.InteropServices.Marshal.AllocHGlobal(112), at = System.Runtime.InteropServices.Marshal.AllocHGlobal(Math.Max(1, data.Length));
    System.Runtime.InteropServices.Marshal.Copy(new byte[112], 0, record, 112);
    System.Runtime.InteropServices.Marshal.Copy(data, 0, at, data.Length);
    System.Runtime.InteropServices.Marshal.StructureToPtr(provider, record + 24, false);
    System.Runtime.InteropServices.Marshal.WriteInt16(record, 40, number);
    System.Runtime.InteropServices.Marshal.WriteInt16(record, 86, (short)data.Length);
    System.Runtime.InteropServices.Marshal.WriteIntPtr(record, 96, at);
    return record;
}
Guid acpi = new("c514638f-7723-485b-bcfc-96565d735d4a");
byte[] press = [10, 0, .. System.Text.Encoding.Unicode.GetBytes(@"\_SB.PWRB"), 1, 0, 0, 0x80, 1, 0, 0, 0]; // as noted on 2026-12-21
Check(Dyna.Power.ButtonLog.ButtonsIn(Record(acpi, 24, press)) == 1 && Dyna.Power.ButtonLog.ButtonsIn(Record(acpi, 25, press)) is null && Dyna.Power.ButtonLog.ButtonsIn(Record(Guid.NewGuid(), 24, press)) is null && Dyna.Power.ButtonLog.ButtonsIn(Record(acpi, 24, [1])) is null, "reads a press of the power button from Windows' log, and nothing else");

var lenovo = new Dyna.Power.LenovoGaming((method, data) =>
{
    if (method == "SetSmartFanMode") { told.Add($"{data}"); legion = data!.Value; return null; }
    return method == "IsSupportSmartFan" ? 1 : legion;
});
Check(lenovo.Current() == "quiet" && lenovo.Set("performance") && told.SequenceEqual(["2", "3"]) && lenovo.Current() == "performance" && lenovo.Set("quiet") && legion == 1, "Lenovo gaming: switches, from quiet to performance over balanced");
legion = 255;
Check(lenovo.Current() is null && !lenovo.Set("turbo") && !lenovo.Set("255") && legion == 255, "its custom mode is none of them, and an unknown name does nothing");
Check(new Dyna.Power.LenovoGaming((_, _) => null).Modes.Count == 0, "no modes on a Lenovo without them");

var sent2 = new List<string>();
string? last = null;
Dyna.Power.Hp Hp(string board, string model, int policy = 1, int profile = -1) => new(board, model, (command, type, data, size) =>
{
    sent2.Add($"{command:X} {type:X} {Convert.ToHexString(data)} {size}");
    if (type == 0x28) return (0, policy < 0 ? new byte[128] : [0x8C, 0, 0x35, (byte)policy, 1, 0x9F, 0, 3, 0x1E]);
    if (type == 0x4C && command == 1) return profile < 0 ? (4, []) : (0, BitConverter.GetBytes(profile));
    if (type == 0x4C) profile = BitConverter.ToInt32(data);
    return (0, []);
}, () => last, m => last = m);
string Names(Dyna.Power.Hp hp) => string.Join(" ", hp.Modes.Select(m => $"{m.Name}={m.Value:X}"));
Check(Names(Hp("88F7", "OMEN by HP")) == "cool=50 balanced=30 performance=31" && Names(Hp("88F7", "OMEN by HP", policy: 0)) == "cool=2 balanced=0 performance=1" && Names(Hp("8746", "OMEN by HP")) == "cool=2 balanced=0 performance=1", "HP OMEN: the values follow the version of the firmware, except where it is known to be wrong");
Check(Names(Hp("8A25", "Victus by HP")) == "quiet=3 balanced=0 performance=1" && Names(Hp("8BBE", "Victus by HP")) == "balanced=0 performance=1" && Names(Hp("8C77", "OMEN Transcend")) == "balanced=30 performance=31", "HP Victus and newer OMEN: the values of their mainboard");
sent2.Clear();
Check(Names(Hp("9999", "OMEN by HP")) == "" && Names(Hp("9999", "HP Victus 15")) == "" && Names(Hp("8A15", "OMEN by HP")) == "" && sent2.Count == 0, "an HP gaming laptop that isn't known is not even asked");
Check(Names(Hp("88F7", "OMEN by HP", policy: -1)) == "" && Names(Hp("88F7", "OMEN by HP", policy: 7)) == "", "an empty or unknown answer is not taken for a version");
var omen = Hp("88F7", "OMEN by HP");
sent2.Clear();
Check(omen.Current() is null && omen.Set("performance") && sent2.SequenceEqual(["20008 1A FF310000 0"]) && omen.Current() == "performance", "HP gaming: sends exactly what HP's own app sends, and remembers it");
var envy = Hp("8888", "HP ENVY", profile: 1);
sent2.Clear();
Check(envy.Current() == "balanced" && envy.Set("quiet") && sent2.Contains("2 4C 03000000 0") && envy.Current() == "quiet" && Hp("8888", "HP ENVY").Modes.Count == 0, "other HP: reads and writes the profile, where the firmware has one");

var registry = new Dictionary<string, int>();
int? FromRegistry(string path, string name) => registry.TryGetValue(name, out var value) ? value : null;
Check(Dyna.Lenovo.PowerService.Current(FromRegistry) is null, "no Lenovo power service, no modes");
registry = new() { ["Version"] = 8192, ["ITS_FN_Capability"] = 0x10, ["ITS_CurrentSetting"] = 0, ["ITS_CurrentSettingV"] = 3 };
Check(Dyna.Lenovo.PowerService.Current(FromRegistry) == "extreme" && Dyna.Lenovo.PowerService.CommandsFor("saver", FromRegistry) is ("LenovoProcessManagement", [164]), "the newer Lenovo service");
registry = new() { ["AutomaticModeSetting"] = 1, ["CurrentSetting"] = 1 };
Check(Dyna.Lenovo.PowerService.Current(FromRegistry) == "saver" && Dyna.Lenovo.PowerService.CommandsFor("extreme", FromRegistry) is ("LITSSVC", [134, 148]), "the older Lenovo service");

var book = new Dictionary<string, object?> { ["Support"] = 1, ["ModeList"] = """["0","2","3"]""", ["Value"] = 2 };
string refusal = "";
var pipeName = $"DynaTest.Samsung.{Environment.ProcessId}";
_ = Task.Run(async () =>
{
    while (true)
    {
        using var pipe = new System.IO.Pipes.NamedPipeServerStream(pipeName, System.IO.Pipes.PipeDirection.InOut, 1, System.IO.Pipes.PipeTransmissionMode.Message, System.IO.Pipes.PipeOptions.Asynchronous);
        await pipe.WaitForConnectionAsync();
        var buffer = new byte[4096];
        var question = System.Text.Encoding.Unicode.GetString(buffer, 0, await pipe.ReadAsync(buffer));
        using var asked = System.Text.Json.JsonDocument.Parse(question);
        if (refusal == "" && asked.RootElement.GetProperty("Key").GetString() == "Value") book["Value"] = int.Parse(asked.RootElement.GetProperty("Input").GetString()!) is 3 ? 6 : 2;
        await pipe.WriteAsync(System.Text.Encoding.Unicode.GetBytes(refusal != "" ? refusal : question.Replace("\"Output\":\"\"", "\"Output\":\"1\"") + "\0"));
        pipe.WaitForPipeDrain();
    }
});
var samsung = new Dyna.Samsung.SamsungExtension(pipeName, name => book.GetValueOrDefault(name));
Check(samsung.Check() is null && string.Join(" ", samsung.All.Select(m => m.Id)) == "silent optimized performance" && samsung.Current() == "optimized", "Samsung: asks its service, and offers the modes it names");
samsung.Set("performance");
Check((int)book["Value"]! == 6 && samsung.Current() == "performance", "and switches through it; with the fan at its highest it is still performance");
refusal = "No Verify Client";
Check(samsung.Check()?.Contains("only from Samsung") == true, "a Samsung service that refuses other apps is told as such");
book["ModeList"] = "nonsense";
Check(samsung.All.Count == 0 && samsung.Check() is not null && new Dyna.Samsung.SamsungExtension("none", _ => null).Check() is not null, "no modes without Samsung Settings");
Check(new Dyna.Lenovo.LenovoExtension().WhyNot() == Reason.OtherBrand || Pc.Maker == "LENOVO", "extensions of other brands stay out of the way");

// ---- The phone, played here

var folder = Directory.CreateTempSubdirectory("dyna-phone").FullName;
string FileOf(string name, int size) { var path = Path.Combine(folder, name); File.WriteAllBytes(path, [.. Enumerable.Range(0, size).Select(i => (byte)(i * 7))]); return path; }
string photo = FileOf("photo.jpg", 200_000), little = FileOf("note.txt", 10), empty = FileOf("empty.txt", 0);
bool Same(string a, byte[] b) => File.ReadAllBytes(a).AsSpan().SequenceEqual(b);
async Task<string> Fails(Task t) { try { await t; return ""; } catch (IOException e) { return e.Message; } }

// Phone Link
var phone = Directory.CreateDirectory(Path.Combine(folder, "Any phone", "storage", "Download")).FullName;
var linkedPhone = Path.Combine(folder, "Any phone");
var asked2 = new Dictionary<string, int>();
Task<int?> Arrives(string path) => Task.FromResult<int?>((asked2[path] = asked2.GetValueOrDefault(path) + 1) < 3 ? 4 : 2);
await Phones.Link(linkedPhone, [photo], _ => { }, Arrives, default, patience: 1);
var parts2 = new List<double?>();
await Phones.Link(linkedPhone, [photo, little], parts2.Add, Arrives, default, patience: 1);
Check(parts2 is [null, > 0 and < 1, 1.0], "of several files, those that have arrived are counted");
Check(Phones.DownloadsIn(linkedPhone) == phone && Same(photo, File.ReadAllBytes(Path.Combine(phone, "Dyna", "Images", "photo (1).jpg"))) && File.Exists(Path.Combine(phone, "Dyna", "note.txt")) && asked2.Values.All(n => n == 3), "Phone Link: copies, never over another file, and waits until Windows says that the phone has it");
Check((await Fails(Phones.Link(linkedPhone, [little], _ => { }, _ => Task.FromResult<int?>(4), default, patience: 1))).Contains("isn't sending") && (await Fails(Phones.Link(linkedPhone, [little], _ => { }, _ => Task.FromResult<int?>(7), default, patience: 1))).Contains("could not") && Phones.DownloadsIn(folder) is null, "and doesn't claim that it was sent when it wasn't");

string photos = Directory.CreateDirectory(Path.Combine(linkedPhone, "storage", "Pictures", "From PC")).FullName;
string film = FileOf("film.MP4", 10), paper = FileOf("paper.PDF", 10);
string Goes(string file) => Path.GetRelativePath(linkedPhone, Phones.FolderOn(linkedPhone, file)!);
Check(Goes(photo) == @"storage\Download\Dyna\Images" && Goes(film) == @"storage\Download\Dyna\Videos" && Goes(little) == @"storage\Download\Dyna", "pictures, videos and other files each have a folder on the phone");
bool onIt = Phones.Choose(linkedPhone, PhoneRule.Images, photos), elsewhere = Phones.Choose(linkedPhone, PhoneRule.Images, folder);
await Phones.Link(linkedPhone, [photo, film], _ => { }, Arrives, default, patience: 1);
Check(onIt && !elsewhere && File.Exists(Path.Combine(photos, "photo.jpg")) && File.Exists(Path.Combine(phone, "Dyna", "Videos", "film.MP4")), "and each can be another one, but only on the phone");
string papers = Directory.CreateDirectory(Path.Combine(linkedPhone, "storage", "Papers")).FullName;
Phones.Choose(linkedPhone, PhoneRule.Read("pdf, .JPG; *.docx ?"), papers);
Check(PhoneRule.Read("pdf, .JPG; *.docx ?") == ".pdf .jpg .docx" && PhoneRule.Read(" , ") == "" && Goes(paper) == @"storage\Papers" && Goes(photo) == @"storage\Papers", "own endings come first, however they are written");
Phones.Choose(linkedPhone, ".jpg", photos);
Check(Goes(photo) == @"storage\Pictures\From PC" && Goes(paper) == @"storage\Papers" && Phones.Chosen(linkedPhone, ".pdf .docx") is not null, "an ending has only the folder it was given last");
Directory.Delete(photos, true);
Directory.Delete(papers, true);
Check(Goes(photo) == @"storage\Download\Dyna\Images" && Goes(paper) == @"storage\Download\Dyna", "without a folder that is gone, they go where the others go");
string mixed = Directory.CreateDirectory(Path.Combine(linkedPhone, "storage", "From PC")).FullName;
Phones.Choose(linkedPhone, PhoneRule.Others, mixed);
Phones.Forget(linkedPhone, PhoneRule.Images);
Check(Goes(little) == @"storage\From PC" && Goes(photo) == @"storage\From PC\Images", "a folder that was chosen for everything before keeps it, with pictures in their own inside");
Settings.Current.PhoneFolders.Clear();
Settings.Current.PhoneRules.Clear();

// Bluetooth: the other side of OBEX
async Task<(List<(string Name, int Length, byte[] Body)> Got, string Problem)> Push(int longest, byte answerToFirst, params string[] paths)
{
    var got = new List<(string, int, byte[])>();
    using var listener = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp);
    listener.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
    listener.Listen(1);
    using var client = new System.Net.Sockets.TcpClient();
    var connecting = client.ConnectAsync((System.Net.IPEndPoint)listener.LocalEndPoint!);
    using var server = new System.Net.Sockets.NetworkStream(listener.Accept(), true);
    await connecting;
    var playing = Task.Run(async () =>
    {
        string name = ""; int length = 0; var body = new List<byte>();
        while (true)
        {
            var head = new byte[3];
            if (await server.ReadAtLeastAsync(head, 3, false) < 3) return;
            int size = head[1] << 8 | head[2];
            if (size > longest) throw new InvalidOperationException("packet too long");
            var packet = new byte[size - 3];
            await server.ReadExactlyAsync(packet);
            byte answer = 0xA0;
            if (head[0] == 0x80) { await server.WriteAsync(new byte[] { 0xA0, 0, 7, 0x10, 0, (byte)(longest >> 8), (byte)longest }); continue; }
            if (head[0] is 0x02 or 0x82)
            {
                bool first = false;
                for (int i = 0; i < packet.Length;)
                {
                    if (packet[i] == 0xC3) { length = packet[i + 1] << 24 | packet[i + 2] << 16 | packet[i + 3] << 8 | packet[i + 4]; i += 5; first = true; continue; }
                    int part = packet[i + 1] << 8 | packet[i + 2];
                    if (packet[i] == 0x01) name = System.Text.Encoding.BigEndianUnicode.GetString(packet, i + 3, part - 5);
                    else body.AddRange(packet.AsSpan(i + 3, part - 3));
                    i += part;
                }
                answer = first ? answerToFirst : (byte)0x90;
                if (head[0] == 0x82) { got.Add((name, length, [.. body])); body.Clear(); answer = 0xA0; }
            }
            await server.WriteAsync(new byte[] { answer, 0, 3 });
        }
    });
    long told = 0;
    var problem = await Fails(ObexPush.Send(client.GetStream(), paths.Select(p => (Path.GetFileName(p), new FileInfo(p).Length, (Func<Stream>)(() => File.OpenRead(p)))), n => told = n, default));
    client.Close();
    await playing;
    if (problem == "" && told != paths.Sum(p => new FileInfo(p).Length)) problem = "progress is wrong";
    return (got, problem);
}
var (pushed, trouble) = await Push(1024, 0x90, photo, little, empty);
Check(trouble == "" && pushed is [("photo.jpg", 200_000, _), ("note.txt", 10, _), ("empty.txt", 0, _)] && Same(photo, pushed[0].Body) && Same(little, pushed[1].Body), "Bluetooth: several files arrive whole, in packets as long as the phone takes");
Check((await Push(65535, 0xC3, photo)) is { Got: [], Problem: var declined } && declined.Contains("declined"), "and it is told when the phone's user declines");

// LocalSend: a server with a certificate of its own
using var keys = System.Security.Cryptography.RSA.Create(2048);
using var made = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=LocalSend User", keys, System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1).CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(1));
using var certificate = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadPkcs12(made.Export(System.Security.Cryptography.X509Certificates.X509ContentType.Pkcs12), null);
var tcp = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
tcp.Start();
var uploaded = new Dictionary<string, byte[]>();
string prepare = "200 OK", prepared = "";
_ = Task.Run(async () =>
{
    while (true)
    {
        var connection = await tcp.AcceptTcpClientAsync();
        _ = Task.Run(async () =>
        {
            try
            {
                using var tls = new System.Net.Security.SslStream(connection.GetStream());
                await tls.AuthenticateAsServerAsync(certificate);
                while (true)
                {
                    var head = new List<byte>();
                    while (head.Count < 4 || !head[^4..].SequenceEqual("\r\n\r\n"u8.ToArray())) { int b = tls.ReadByte(); if (b < 0) return; head.Add((byte)b); }
                    var lines = System.Text.Encoding.ASCII.GetString([.. head]).Split("\r\n");
                    var path = lines[0].Split(' ')[1];
                    var length = lines.FirstOrDefault(l => l.StartsWith("Content-Length", StringComparison.OrdinalIgnoreCase)) is { } l ? int.Parse(l.Split(':')[1]) : 0;
                    byte[] body;
                    if (lines.Any(x => x.StartsWith("Transfer-Encoding", StringComparison.OrdinalIgnoreCase)))
                    {
                        var whole = new List<byte>();
                        while (true)
                        {
                            var line = ""; for (int b; (b = tls.ReadByte()) != '\n';) line += (char)b;
                            int size = Convert.ToInt32(line.Trim(), 16); var chunk = new byte[size + 2]; await tls.ReadExactlyAsync(chunk); whole.AddRange(chunk[..size]);
                            if (size == 0) break;
                        }
                        body = [.. whole];
                    }
                    else { body = new byte[length]; await tls.ReadExactlyAsync(body); }
                    var (status, answer) = ("200 OK", "");
                    if (path.EndsWith("/info")) answer = """{"alias":"Nice Phone","version":"2.1","fingerprint":"x"}""";
                    else if (path.EndsWith("/prepare-upload")) { prepared = System.Text.Encoding.UTF8.GetString(body); (status, answer) = (prepare, prepare[0] == '2' ? """{"sessionId":"s 1","files":{"f0":"t0","f1":"t1"}}""" : "{}"); }
                    else if (path.Contains("/upload?")) uploaded[path[(path.IndexOf('?') + 1)..]] = body;
                    await tls.WriteAsync(System.Text.Encoding.UTF8.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: application/json\r\nContent-Length: {System.Text.Encoding.UTF8.GetByteCount(answer)}\r\n\r\n{answer}"));
                }
            }
            catch (Exception e) when (e is IOException or System.Security.Authentication.AuthenticationException) { }
        });
    }
});
var here2 = $"127.0.0.1:{((System.Net.IPEndPoint)tcp.LocalEndpoint).Port}";
var device = await LocalSend.Ask(here2, default);
Check(device is { Name: "Nice Phone", Secure: true } && device.Fingerprint == Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(certificate.RawData)), "LocalSend: knows a device by its certificate, not by what it says");
long done2 = 0;
await LocalSend.Send(device!, [photo, little], n => done2 = n, default);
Check(Same(photo, uploaded["sessionId=s%201&fileId=f0&token=t0"]) && Same(little, uploaded["sessionId=s%201&fileId=f1&token=t1"]) && done2 == 200_010 && prepared.Contains("\"fileName\":\"photo.jpg\"") && !prepared.Contains(Environment.UserName + "\\"), "sends the files, and only their names, not where they are");
prepare = "204 No Content";
await LocalSend.Send(device!, [little], _ => { }, default, "Hi \"you\"");
using (var written = System.Text.Json.JsonDocument.Parse(prepared))
    Check(written.RootElement.GetProperty("files").GetProperty("f0") is var message && message.GetProperty("preview").GetString() == "Hi \"you\"" && message.GetProperty("fileType").GetString() == "text/plain", "text goes to LocalSend as a message, which needs no file");
prepare = "403 Forbidden";
Check((await Fails(LocalSend.Send(device!, [little], _ => { }, default))).Contains("declined"), "is told when it is declined");
bool stranger = false;
try { await LocalSend.Send(device! with { Fingerprint = "00" }, [little], _ => { }, default); } catch (HttpRequestException) { stranger = true; }
Check(stranger && await LocalSend.Ask("127.0.0.1:1", default) is null, "and nothing is sent to another device at the same address");
tcp.Stop();

// The share island
PhoneTarget one = new(PhoneWay.PhoneLink, "a", "A"), two = new(PhoneWay.Bluetooth, "b", "B");
IReadOnlyList<PhoneTarget> ways = [one, two];
var work = new TaskCompletionSource();
PhoneTarget? usedWay = null;
bool askedForText = false;
var sharing = new Sharing(text => { askedForText = text; return ways; }, (to, _, progress, stop) => { usedWay = to; progress(0.5); stop.Register(() => work.TrySetCanceled(stop)); return work.Task; });
sharing.Tick(true, false, 0);
bool early = sharing.Rows.FirstOrDefault() is null;
sharing.Tick(true, false, 250);
bool offered = sharing.Rows.FirstOrDefault() is { Stage: ShareStage.Offer, Targets.Count: 2 };
sharing.Tick(false, false, 300);
sharing.Tick(false, false, 700);
bool waits = sharing.Rows.FirstOrDefault() is not null;
sharing.Tick(false, false, 900);
Check(early && offered && waits && sharing.Rows.FirstOrDefault() is null, "the share island comes with a drag, waits a moment for the drop, and goes");
sharing.Send([photo], one);
Check(sharing.Rows.FirstOrDefault() is { Stage: ShareStage.Sending, Title: "photo.jpg" } && usedWay == one, "a dropped file is being sent");
work.SetException(new IOException("No Wi-Fi."));
await Task.Delay(50);
Check(sharing.Rows.FirstOrDefault() is { Stage: ShareStage.Failed, Title: "No Wi-Fi.", Targets: [{ Way: PhoneWay.Bluetooth }] }, "when a way fails, the others are offered");
work = new();
sharing.Retry(1, two);
work.SetResult();
await Task.Delay(50);
Check(usedWay == two && sharing.Rows.FirstOrDefault()?.Stage == ShareStage.Sent, "and send the same file");
work = new();
sharing.Send([photo, little], one);
sharing.Cancel(2);
await Task.Delay(50);
Check(sharing.Rows is [{ Id: 1, Stage: ShareStage.Sent }], "sending can be stopped");
sharing.Send([folder], one);
Check(sharing.Rows.FirstOrDefault() is { Stage: ShareStage.Failed, Targets: [] }, "a folder is refused");
var words = Dragged.Take(new System.Windows.DataObject(System.Windows.DataFormats.UnicodeText, "Grüße,\r\n  from here"));
Check(Dragged.TextIn(words) == "Grüße,\r\n  from here" && Dragged.TextIn([photo]) is null && Dragged.TextOf(new System.Windows.DataObject(System.Windows.DataFormats.UnicodeText, "  ")) is null, "dragged text can be sent like a file, and is told from one");
work = new();
sharing.Cancel(1);
sharing.Cancel(3);
sharing.Tick(true, false, 0, isText: true);
sharing.Tick(true, false, 250, isText: true);
Check(askedForText && sharing.Rows.FirstOrDefault() is { Stage: ShareStage.Offer, IsText: true }, "for text, other places are offered");
var toClipboard = new PhoneTarget(PhoneWay.Clipboard, "", "A");
sharing.Send(words, toClipboard);
bool named = sharing.Rows.FirstOrDefault() is { Stage: ShareStage.Sending, Title: "Grüße, from here" };
await Task.Delay(50); // its progress comes on another thread here, which the app has only one of
work.SetResult();
await Task.Delay(50);
Check(named && sharing.Rows.FirstOrDefault() is { Stage: ShareStage.Sent, Done: "Copied" } && !File.Exists(words[0]), "it says what was copied, and leaves nothing behind");
sharing.Cancel(4);

// Several drops at once
var jobs = new List<(PhoneTarget To, TaskCompletionSource Work)>();
var stack = new Sharing(_ => ways, (to, _, _, stop) => { var job = new TaskCompletionSource(); stop.Register(() => job.TrySetCanceled(stop)); jobs.Add((to, job)); return job.Task; });
stack.Send([photo], one);
stack.Tick(true, false, 0);
stack.Tick(true, false, 250);
Check(stack.Rows is [{ Stage: ShareStage.Offer, Id: 0 }, { Stage: ShareStage.Sending, Id: 1 }], "while something is being sent, more can be dropped");
stack.Send([photo, little], one);
stack.Tick(true, false, 260);
Check(stack.Rows is [{ Id: 2, Title: "2 files", IsWaiting: false }, { Id: 1 }] && jobs.Count == 2, "every drop has its line, the newest first, and Phone Link gets them at once");
stack.Send([photo], two);
stack.Send([photo], two);
stack.Send([little], two);
Check(stack.Rows is [{ Id: 5, IsWaiting: true }, { Id: 4, IsWaiting: true }, { Id: 3, IsWaiting: false }, ..] && jobs.Count == 3, "Bluetooth takes one after the other");
stack.Cancel(4);
await Task.Delay(50);
Check(stack.Rows.Count == 4 && stack.Rows[0].IsWaiting && jobs.Count == 3, "one that waits can be taken back, and the next one still waits");
jobs[2].Work.SetException(new IOException("Lost."));
await Task.Delay(50);
Check(stack.Rows is [{ Id: 5, IsWaiting: false }, { Id: 3, Stage: ShareStage.Failed }, ..] && jobs.Count == 4, "after a failure the next one is sent");
jobs[0].Work.SetResult();
await Task.Delay(50);
stack.Tick(false, false, Environment.TickCount64 + 5000);
Check(stack.Rows.Select(r => r.Id).SequenceEqual([5, 3, 2]), "one that is done goes, and the others stay");
var textWays = Phones.Known(true);
Check(textWays.Count(t => t.Way == PhoneWay.Clipboard) == 1 && Phones.Known().All(t => t.Way != PhoneWay.Clipboard), "the clipboard is only for text");
ways = [];
var picture = Enumerable.Range(0, 70_001).Select(i => (byte)(i * 31)).ToArray();
System.Windows.DataObject From(params Promise[] promised) => new(new Browser(promised));
var taken = Dragged.Take(From(new("a photo.webp", picture, false), new(@"..\..\evil?.png", picture, true)));
Check(taken.Length == 2 && Path.GetFileName(taken[0]) == "a photo.webp" && Path.GetFileName(taken[1]) == "evil_.png" && Path.GetDirectoryName(taken[0]) == Path.GetDirectoryName(taken[1]) && taken.All(t => Same(t, picture)), "takes pictures from a browser, as memory or as a stream, under a harmless name");
Check(Dragged.HasFiles(From(new Promise("cat.jpg", picture, false))) && !Dragged.HasFiles(From(new Promise("A page.url", picture, false))) && !Dragged.HasFiles(From()) && !Dragged.HasFiles(new System.Windows.DataObject(System.Windows.DataFormats.UnicodeText, "text")), "a picture is something to send, a link or text isn't");
Check(Dragged.HasFiles(new System.Windows.DataObject(System.Windows.DataFormats.FileDrop, new[] { photo })) && Dragged.Take(new System.Windows.DataObject(System.Windows.DataFormats.FileDrop, new[] { photo })).SequenceEqual([photo]), "files on the disk are sent from where they are");
Check(Dragged.Take(From(new Promise("gone.png", null, false))).Length == 0 && Dragged.NameOf("") == "Picture" && Dragged.NameOf(new string('x', 300) + ".jpeg") is { Length: 120 } longName && longName.EndsWith(".jpeg"), "nothing comes of a picture that isn't handed over");
Directory.Delete(Path.GetDirectoryName(taken[0])!, true);

var nobody = new Sharing(_ => ways, (_, _, _, _) => Task.CompletedTask);
nobody.Tick(true, false, 0);
nobody.Tick(true, false, 5000);
Check(nobody.Rows.Count == 0, "without a phone nothing comes");
Directory.Delete(folder, recursive: true);

// ---- A title that is too long
var painted = new int[80 * 24];
var titleThread = new Thread(() =>
{
    var title = new Marquee { Text = "A title that is much too long for its place", Width = 80, Height = 24 };
    System.Windows.Documents.TextElement.SetForeground(title, System.Windows.Media.Brushes.White);
    title.Measure(new(80, 24)); title.Arrange(new(0, 0, 80, 24));
    var picture = new System.Windows.Media.Imaging.RenderTargetBitmap(80, 24, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
    picture.Render(title); picture.CopyPixels(painted, 80 * 4, 0);
});
var spread = (Long: 0.0, First: 0.0, Last: 0.0, Usual: 0.0, Shared: 0.0, Narrow: 0.0);
var spreadThread = new Thread(() =>
{
    Spread Line(double length, double share = double.PositiveInfinity)
    {
        var line = new Spread { Far = 1, Orientation = System.Windows.Controls.Orientation.Horizontal, Children = { new System.Windows.Controls.Border { Width = 60 }, new System.Windows.Controls.Border { Width = 40 } } };
        line.SetValue(Slot.LengthProperty, length); line.SetValue(Slot.ShareProperty, share);
        line.Measure(new(double.PositiveInfinity, 34)); line.Arrange(new(line.DesiredSize));
        return line;
    }
    double At(Spread line, int part) => System.Windows.Media.VisualTreeHelper.GetOffset(line.Children[part] as System.Windows.Media.Visual).X;
    var three = Line(3);
    spread = (three.DesiredSize.Width, At(three, 0), At(three, 1), Line(1).DesiredSize.Width, Line(5, 250).DesiredSize.Width, Line(5, 50).DesiredSize.Width);
});
spreadThread.SetApartmentState(ApartmentState.STA); spreadThread.Start(); spreadThread.Join();
Check(spread == (300, 0, 260, 100, 250, 100), $"a longer island keeps its beginning, what is last moves to its end, and it takes no more than its share of the row {spread}");
titleThread.SetApartmentState(ApartmentState.STA); titleThread.Start(); titleThread.Join();
Check(painted.Any(p => (uint)p >> 24 > 200) && painted.All(p => Math.Abs((p & 255) - (int)((uint)p >> 24)) <= 2), "a long title fades out by itself, and nothing dark is painted over its end");

// ---- Browsers
const string ready = """{"version":"1.10.0"}""";
Check(BrowserSetup.IsOld(null, ready) && BrowserSetup.IsOld("1.9.1", ready) && !BrowserSetup.IsOld("1.10.0", ready) && !BrowserSetup.IsOld("2.0", ready), "an extension older than the one in place, or one that doesn't tell its version, has to be reloaded");

var browserFolder = Directory.CreateTempSubdirectory("dyna-browsers").FullName;
string Browser(string name, params string[] files)
{
    foreach (var f in files) { var path = Path.Combine(browserFolder, name, f); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, ""); }
    return Path.Combine(browserFolder, name, "browser.exe");
}
Check(Browsers.FamilyOf(Browser("new", "browser.exe", @"200.1\brandnew_elf.dll")) == BrowserFamily.Chromium && Browsers.FamilyOf(Browser("zen", "xul.dll")) == BrowserFamily.Firefox && Browsers.FamilyOf(Browser("old", "iexplore.dll")) == BrowserFamily.Unknown && Browsers.FamilyOf(@"C:\nowhere\x.exe") == BrowserFamily.Unknown, "tells the family of a browser by its engine, whatever its name is");
Check(Browsers.ProgramIn("\"C:\\a b\\x.exe\" -url") == "C:\\a b\\x.exe" && Browsers.ProgramIn(@"C:\a b\x.exe --single") == @"C:\a b\x.exe" && Browsers.ProgramIn(null) is null && Browsers.ProgramIn("\"") is null, "reads the program out of a command");
Directory.Delete(browserFolder, true);
Media Tab(string title, string source) => new(title, "", true) { Source = source };
(HashSet<string>, List<Media>) told2 = (["MSEdge"], [Tab("Song", "tab 1 1.0")]);
Check(BrowserTabs.Covers(told2, Tab("Anything", "MSEdge 0")) && BrowserTabs.Covers(told2, Tab("Song", "Zen.1234 0")) && !BrowserTabs.Covers(told2, Tab("Other", "Chrome 0")) && !BrowserTabs.Covers(told2, Tab("Other", "Spotify.exe 0")), "what Windows tells of a browser is dropped only for that browser, or for the same song");

// ---- The mute button

Media Song(string source, bool playing) => new(source, "", playing) { Source = source, Toggle = () => { } };
string Names2(IEnumerable<Media> media) => string.Join(" ", media.Select(m => m.Source));
var button = new MutePause();
Speaker loud = new("speaker", false, 0.4), silent = new("speaker", true, 0.4);
List<Media> songs = [Song("A", true), Song("B", true), Song("C", false), Song("D", false), Song("E", false)];
button.Tick(loud, false, songs, 0);
string onMute = Names2(button.Tick(silent, false, songs, 100));
List<Media> resting = [Song("A", false), Song("B", false), Song("C", false), Song("D", false), Song("E", false)];
button.Tick(silent, false, resting, 5000);
bool waitsFirst = button.Tick(loud, false, resting, 60_000).Count == 0;
Check(onMute == "A B" && waitsFirst && Names2(button.Tick(loud, false, resting, 60_200)) == "A B" && button.Tick(loud, false, resting, 60_300).Count == 0, "muting pauses the two that play, and the button lets only those go on");
button.Tick(silent, false, songs, 70_000);
button.Tick(silent, false, resting, 71_000);
button.Tick(new("speaker", false, 0.42), false, resting, 72_000);
Check(button.Tick(new("speaker", false, 0.42), false, resting, 73_000).Count == 0, "turning the volume up lets nothing go on");
button.Tick(loud, false, songs, 74_000); button.Tick(silent, false, songs, 74_100); button.Tick(silent, false, resting, 75_000); button.Tick(loud, false, resting, 76_000);
Check(button.Tick(new("speaker", false, 0.42), false, resting, 76_060).Count == 0 && button.Tick(new("speaker", false, 0.42), false, resting, 76_500).Count == 0, "also when the volume follows a moment later");
button.Tick(silent, false, songs, 80_000); button.Tick(silent, false, resting, 81_000); button.Tick(loud, true, resting, 82_000);
Check(button.Tick(loud, false, resting, 83_000).Count == 0, "or is at its highest already");
button.Tick(silent, false, songs, 90_000); button.Tick(silent, false, resting, 91_000);
List<Media> started = [Song("A", true), Song("B", false)];
button.Tick(new("speaker", true, 0.3), false, started, 92_000); button.Tick(new("speaker", false, 0.3), false, started, 93_000);
Check(Names2(button.Tick(new("speaker", false, 0.3), false, started, 93_200)) == "B", "what the user has started meanwhile is left alone, and a volume changed while muted doesn't matter");
button.Tick(silent with { Volume = 0.3 }, false, songs, 100_000); button.Tick(loud with { Volume = 0.3 }, false, songs, 100_300);
Check(Names2(button.Tick(loud with { Volume = 0.3 }, false, songs, 100_500)) == "A B", "pressed twice quickly, before the apps have answered, everything goes on");
button.Tick(new("speaker", true, 0), false, songs, 110_000);
Check(button.Tick(new("headphones", true, 0.5), false, songs, 111_000).Count == 0 && button.Tick(new("headphones", true, 0.5), false, songs, 111_100).Count == 0, "a volume drawn to nothing isn't the button, nor are other headphones");
Check(Loudness.Speaker() is null or { Volume: >= 0 and <= 1 }, "reads this PC's speaker");

// The Clock app's names, as read on 2026-12-23.
var running = ClockTimers.Timer("Edit timer, 1 min, Running, 58 seconds, Remaining Of, 1 minute 0 seconds, ‎11‎:‎56‎ ‎AM", 1000);
var pausedTimer = ClockTimers.Timer("Edit timer, 1 min, Paused, 57 seconds, Remaining Of, 1 minute 0 seconds, ", 0);
Check(running is { Key: "timer 1 min", Name: "1 min", Focus: false, Paused: false } && running.Left == TimeSpan.FromSeconds(58) && running.Total == TimeSpan.FromMinutes(1) && pausedTimer is { Paused: true } && ClockTimers.Timer("Edit timer, 1 min, Not Started, 1 minute 0 seconds", 0) is null, "the Clock app's timers are read: running and paused, not those not started");
Check(ClockTimers.Remaining("19 minutes 59 seconds, Remaining Of, 20 minutes 0 seconds") == (TimeSpan.FromSeconds(1199), TimeSpan.FromMinutes(20)) && ClockTimers.Duration("1 hour 2 minutes 3 seconds") == TimeSpan.FromSeconds(3723) && ClockTimers.Duration("soon") is null, "a focus session's time left and its length");
Check(running!.LeftAt(3500) == TimeSpan.FromSeconds(55.5) && running.LeftAt(100_000) == TimeSpan.Zero && pausedTimer!.LeftAt(99_999) == TimeSpan.FromSeconds(57) && Math.Abs(running.Done(1000) - 2 / 60.0) < 1e-9, "between reads it counts down by itself, never below nothing, and not while pausedTimer");
Check(TimerView.Format(TimeSpan.FromSeconds(75)) == "1:15" && TimerView.Format(TimeSpan.FromSeconds(3725)) == "1:02:05", "the time is written as the Clock app does");

Check(Theme.Darkened(System.Windows.Media.Color.FromRgb(200, 100, 50), 0x30) == System.Windows.Media.Color.FromRgb(48, 24, 12) && Theme.Darkened(System.Windows.Media.Colors.Black, 0x30) == System.Windows.Media.Colors.Black, "a wallpaper's colour is darkened keeping its hue, so that white reads on it");
Check(Theme.AccentOf("Blue") == System.Windows.Media.Color.FromRgb(0x0A, 0x84, 0xFF) && Theme.AccentOf("Nothing") == Theme.AccentOf("Dyna"), "an accent by its name, and Dyna's green for one that isn't known");
if (args.Contains("clock")) ClockCheck.Run(Check);

Console.WriteLine(failures == 0 ? "All passed" : $"{failures} failed");
return failures == 0 ? 0 : 1;

sealed class Fake(string name) : IExtension
{
    public string Name => name;
    public string? WhyNot() => null;
    public ISystemModes Modes => throw new NotSupportedException();
}

record Promise(string Name, byte[]? Content, bool AsStream);

/// <summary>Hands over pictures the way Chromium does: described all at once, and each given only under its own number.</summary>
sealed class Browser(Promise[] promised) : System.Runtime.InteropServices.ComTypes.IDataObject
{
    static readonly short descriptions = (short)System.Windows.DataFormats.GetDataFormat("FileGroupDescriptorW").Id, contents = (short)System.Windows.DataFormats.GetDataFormat("FileContents").Id;

    public int QueryGetData(ref System.Runtime.InteropServices.ComTypes.FORMATETC format) => promised.Length > 0 && (format.cfFormat == descriptions || format.cfFormat == contents && format.lindex >= 0 && format.lindex < promised.Length) ? 0 : unchecked((int)0x80040064);

    public void GetData(ref System.Runtime.InteropServices.ComTypes.FORMATETC format, out System.Runtime.InteropServices.ComTypes.STGMEDIUM medium)
    {
        System.Runtime.InteropServices.Marshal.ThrowExceptionForHR(QueryGetData(ref format));
        medium = new() { tymed = System.Runtime.InteropServices.ComTypes.TYMED.TYMED_HGLOBAL };
        if (format.cfFormat == descriptions)
        {
            var all = new byte[4 + 592 * promised.Length];
            BitConverter.GetBytes(promised.Length).CopyTo(all, 0);
            for (int i = 0; i < promised.Length; i++)
            {
                BitConverter.GetBytes(0x40).CopyTo(all, 4 + i * 592);
                BitConverter.GetBytes(promised[i].Content?.Length ?? 0).CopyTo(all, 4 + i * 592 + 68);
                System.Text.Encoding.Unicode.GetBytes(promised[i].Name).CopyTo(all, 4 + i * 592 + 72);
            }
            medium.unionmember = Memory(all, 0);
            return;
        }
        var content = promised[format.lindex].Content ?? throw new System.Runtime.InteropServices.COMException("", unchecked((int)0x80040064));
        if (!promised[format.lindex].AsStream) medium.unionmember = Memory(content, 100); // larger than the file
        else (medium.tymed, medium.unionmember) = (System.Runtime.InteropServices.ComTypes.TYMED.TYMED_ISTREAM, SHCreateMemStream(content, content.Length));
    }

    static nint Memory(byte[] bytes, int more)
    {
        nint memory = System.Runtime.InteropServices.Marshal.AllocHGlobal(bytes.Length + more);
        System.Runtime.InteropServices.Marshal.Copy(bytes, 0, memory, bytes.Length);
        return memory;
    }

    public System.Runtime.InteropServices.ComTypes.IEnumFORMATETC EnumFormatEtc(System.Runtime.InteropServices.ComTypes.DATADIR direction) => throw new NotImplementedException();
    public void GetDataHere(ref System.Runtime.InteropServices.ComTypes.FORMATETC format, ref System.Runtime.InteropServices.ComTypes.STGMEDIUM medium) => throw new NotImplementedException();
    public int GetCanonicalFormatEtc(ref System.Runtime.InteropServices.ComTypes.FORMATETC wanted, out System.Runtime.InteropServices.ComTypes.FORMATETC same) => throw new NotImplementedException();
    public void SetData(ref System.Runtime.InteropServices.ComTypes.FORMATETC format, ref System.Runtime.InteropServices.ComTypes.STGMEDIUM medium, bool release) => throw new NotImplementedException();
    public int DAdvise(ref System.Runtime.InteropServices.ComTypes.FORMATETC format, System.Runtime.InteropServices.ComTypes.ADVF how, System.Runtime.InteropServices.ComTypes.IAdviseSink sink, out int connection) => throw new NotImplementedException();
    public void DUnadvise(int connection) => throw new NotImplementedException();
    public int EnumDAdvise(out System.Runtime.InteropServices.ComTypes.IEnumSTATDATA? all) => throw new NotImplementedException();

    [System.Runtime.InteropServices.DllImport("shlwapi")] static extern nint SHCreateMemStream(byte[] content, int length);
}

/// <summary>Power plans with the actions of the buttons: power plugged in, power on battery, sleep plugged in, sleep on battery.</summary>
sealed class FakeButtons : Dyna.Power.IButtonPlan
{
    readonly Dictionary<Guid, uint[]> all = [];
    public Guid Active { get; set; } = Guid.NewGuid();
    public bool PluggedIn { get; set; } = true;
    public int Applied;
    public void Set(Guid plan, params uint[] actions) => all[plan] = actions;
    public string Of(Guid plan) => string.Join(" ", all[plan]);
    static int At(bool sleepButton, bool pluggedIn) => (sleepButton ? 2 : 0) + (pluggedIn ? 0 : 1);
    public uint? Read(Guid plan, bool sleepButton, bool pluggedIn) => all.TryGetValue(plan, out var actions) ? actions[At(sleepButton, pluggedIn)] : null;
    public void Write(Guid plan, bool sleepButton, bool pluggedIn, uint action) => all[plan][At(sleepButton, pluggedIn)] = action;
    public void Apply() => Applied++;
}


// With the Clock app open: dotnet run --project Dyna.Tests -- clock. Starts its first timer and a focus session, reads them as the island does, and ends both.
static class ClockCheck
{
    public static void Run(Action<bool, string> check)
    {
        var frame = System.Windows.Automation.AutomationElement.RootElement.FindAll(System.Windows.Automation.TreeScope.Children, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ClassNameProperty, "ApplicationFrameWindow")).Cast<System.Windows.Automation.AutomationElement>().First(e => e.Current.Name == "Clock");
        System.Windows.Automation.AutomationElement Id(string id) => frame.FindFirst(System.Windows.Automation.TreeScope.Descendants, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.AutomationIdProperty, id));
        void Press(string id) => ((System.Windows.Automation.InvokePattern)Id(id).GetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern)).Invoke();
        var clock = new ClockTimers();
        IReadOnlyList<Countdown> Read() { Thread.Sleep(1100); clock.Tick(Environment.TickCount64, true); Thread.Sleep(900); return clock.Running; }
        ((System.Windows.Automation.SelectionItemPattern)Id("TimerButton").GetCurrentPattern(System.Windows.Automation.SelectionItemPattern.Pattern)).Select();
        Thread.Sleep(800);
        Press("TimerResetButton"); // a run that stopped halfway may have left it completed
        Thread.Sleep(500);
        Press("TimerPlayPauseButton");
        var seen = Read();
        check(seen.Any(c => !c.Focus && !c.Paused && c.Left > TimeSpan.Zero), $"a running timer is read ({seen.Count})");
        var visual = (System.Windows.Automation.WindowPattern)frame.GetCurrentPattern(System.Windows.Automation.WindowPattern.Pattern);
        visual.SetWindowVisualState(System.Windows.Automation.WindowVisualState.Minimized);
        var hidden = Read();
        check(hidden.Any(c => !c.Focus && !c.Live && c.LeftAt(Environment.TickCount64) > TimeSpan.Zero), $"with the Clock app minimised, the timer goes on from memory ({hidden.Count})");
        visual.SetWindowVisualState(System.Windows.Automation.WindowVisualState.Normal);
        Thread.Sleep(1500);
        seen = Read();
        clock.Act(seen.First(c => !c.Focus), TimerAct.Pause);
        check(Read().Any(c => !c.Focus && c.Paused), "Pause pauses it");
        clock.Act(clock.Running.First(c => !c.Focus), TimerAct.End);
        check(Read().All(c => c.Focus), "End resets it");
        ((System.Windows.Automation.SelectionItemPattern)Id("FocusButton").GetCurrentPattern(System.Windows.Automation.SelectionItemPattern.Pattern)).Select();
        Thread.Sleep(800);
        Press("StartButton");
        seen = Read();
        check(ClockTimers.WindowsFocus && seen.Any(c => c.Focus && !c.Paused && c.Total > TimeSpan.Zero), "a focus session is read, and Windows says it runs");
        clock.Act(seen.First(c => c.Focus), TimerAct.End);
        Thread.Sleep(1200);
        check(Read().All(c => !c.Focus) && !ClockTimers.WindowsFocus, "End ends the focus session");
        // Again, now with its small floating timer, which can't be read: from memory, and hidden. Then the Clock app starts over to end it.
        Press("StartButton");
        Read();
        Press("AotButton");
        Thread.Sleep(1500);
        seen = Read(); seen = Read();
        bool floatingHidden = FloatingAway();
        check(seen.Any(c => c.Focus && !c.Live && c.Total > TimeSpan.Zero) && floatingHidden, $"its small floating timer is hidden, and the island counts on from memory ({floatingHidden})");
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("Time")) p.Kill();
        Thread.Sleep(1500);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-clock:") { UseShellExecute = true });
        Thread.Sleep(5000);
        frame = System.Windows.Automation.AutomationElement.RootElement.FindAll(System.Windows.Automation.TreeScope.Children, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ClassNameProperty, "ApplicationFrameWindow")).Cast<System.Windows.Automation.AutomationElement>().First(e => e.Current.Name == "Clock");
        ((System.Windows.Automation.SelectionItemPattern)Id("FocusButton").GetCurrentPattern(System.Windows.Automation.SelectionItemPattern.Pattern)).Select();
        Thread.Sleep(1500);
        seen = Read();
        if (seen.FirstOrDefault(c => c.Focus && c.Live) is { } live) clock.Act(live, TimerAct.End);
        Thread.Sleep(1500);
        check(Read().All(c => !c.Focus) && !ClockTimers.WindowsFocus, "and ends from the Clock app again");
        clock.Restore();
    }

    /// <summary>A small frame without a title off the screen: the hidden floating timer.</summary>
    static bool FloatingAway()
    {
        bool away = false;
        EnumWindows((w, _) => { var c = new System.Text.StringBuilder(64); GetClassNameW(w, c, 64); if (c.ToString() == "ApplicationFrameWindow" && GetWindowTextLengthW(w) == 0 && GetWindowRect(w, out var r) && r.Left <= -10000) away = true; return true; }, 0);
        return away;
    }

    delegate bool Each(nint w, nint d);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct Box { public int Left, Top, Right, Bottom; }
    [System.Runtime.InteropServices.DllImport("user32")] static extern bool GetWindowRect(nint window, out Box r);
    [System.Runtime.InteropServices.DllImport("user32")] static extern bool EnumWindows(Each e, nint d);
    [System.Runtime.InteropServices.DllImport("user32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetClassNameW(nint w, System.Text.StringBuilder s, int n);
    [System.Runtime.InteropServices.DllImport("user32")] static extern int GetWindowTextLengthW(nint w);
}

sealed class FakeLid : Lid.IPlan
{
    public (uint PluggedIn, uint Battery) Now = (1, 2);
    public Guid Active { get; } = Guid.NewGuid();
    public (uint, uint)? Read(Guid plan) => plan == Active ? Now : null;
    public uint Write(Guid plan, (uint, uint) action) { Now = action; return 0; }
}
