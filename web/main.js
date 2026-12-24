import * as sea from "./sea.js";
import * as night from "./night.js";
import * as wake from "./wake.js";

const $ = (s, from = document) => from.querySelector(s), $$ = (s, from = document) => [...from.querySelectorAll(s)];
const root = document.documentElement, body = document.body, isle = $("#isle"), still = matchMedia("(prefers-reduced-motion: reduce)");
const clamp = (x, a = 0, b = 1) => Math.min(b, Math.max(a, x)), mmss = s => `${s / 60 | 0}:${String(s % 60 | 0).padStart(2, "0")}`;
const hhmm = m => `${String((m / 60 | 0) % 24).padStart(2, "0")}:${String(m % 60 | 0).padStart(2, "0")}`;
const text = (s, value) => $$(s).forEach(e => { if (e.textContent !== value) e.textContent = value; });

// ---- the island ----
/** The app's spring (Motion.cs): how long it seems to take, and how much it bounces. */
class Spring {
  constructor(x, seconds, bounce) { this.x = this.to = x; this.v = 0; this.w = 2 * Math.PI / seconds; this.z = 1 - bounce; }
  step(dt) {
    if (still.matches) { this.x = this.to; this.v = 0; return; }
    for (let n = Math.ceil(dt / .004), h = dt / n; n--;) { this.v += (this.w * this.w * (this.to - this.x) - 2 * this.z * this.w * this.v) * h; this.x += this.v * h; }
  }
  get rests() { return Math.abs(this.to - this.x) < .005 && Math.abs(this.v) < .01; }
}
const offX = new Spring(0, .7, .16), offY = new Spring(-260, .72, .2), wide = new Spring(11, .5, .24), high = new Spring(2.6, .46, .2), font = new Spring(15, .6, .1);
const views = Object.fromEntries($$(".v").map(v => [v.dataset.v, v]));
let view = null, scene = null, own = null /* what the visitor made of this scene's island */, docked = false, hover = false;
offY.to = 0;
const at = { x: innerWidth / 2, y: 0 };

function show(name) {
  if (name === view) return;
  if (view && !still.matches) splash(.55);
  view = name; isle.dataset.view = name;
  for (const v in views) { views[v].classList.toggle("on", v === name); views[v].inert = v !== name; }
  measure();
}
/** In em, so that it stays right while the island is scaled. */
function measure() {
  if (!view) return;
  const v = views[view], em = parseFloat(getComputedStyle(isle).fontSize);
  (wide.to = v.offsetWidth / em, high.to = v.offsetHeight / em);
}

// ---- scenes ----
const scenes = $$(".scene").map(el => ({
  el, id: el.id, slot: $(".slot", el), heads: $$("h1, h2:not(.hush)", el), p: 0,
  steps: el.dataset.steps.split(" ").map(s => s.split(":")).map(([p, v]) => [+p, v]),
  at: el.dataset.at.split(":").reduce((h, m) => h * 60 + +m),
}));
const byId = Object.fromEntries(scenes.map(s => [s.id, s]));

function target() {
  const r = scene.slot?.getBoundingClientRect(), v = views[view];
  away = !r || r.bottom < 40;
  if (away) return { x: innerWidth / 2, y: 10, fs: 13 };
  // As large as asked, if it fits.
  const fs = Math.min(+scene.slot.dataset.fs * Math.max(1, Math.min(innerWidth / 1440, innerHeight / 810)), (Math.min(innerWidth, r.width + 40) - 32) / wide.to * ("shore" in scene.slot.dataset ? .74 : 1) || 15, "shore" in scene.slot.dataset ? innerHeight * .043 : 99);
  if ("shore" in scene.slot.dataset) return { x: r.left + r.width / 2, y: r.top - high.x * font.x * .8 + (still.matches ? 0 : Math.sin(last / 900) * 4), fs }; // it lies in the water
  return { x: r.left + r.width / 2, y: r.top + Math.max(0, (r.height - high.to * fs) / 2) * (r.height > 90 ? 1 : 0), fs: v ? fs : 15 };
}

let away = false; // no place for it in this scene: it waits at the edge
let last = 0, minute = 0, mouse = { x: .5, y: .3, sx: .5, sy: .3 }, loud = .55, dark = null, frames = 0;
function frame(now) {
  const dt = Math.min(.05, (now - last) / 1000 || .016); last = now;
  const H = innerHeight, mid = scenes.findLast(s => s.el.offsetTop <= scrollY + H * .5) ?? scenes[0];
  mouse.sx += (mouse.x - mouse.sx) * Math.min(1, dt * 5); mouse.sy += (mouse.y - mouse.sy) * Math.min(1, dt * 5);

  if (mid !== scene) {
    scene = mid; own = null;
    enter(scene);
  }
  const top = scene.el.offsetTop, room = Math.max(1, scene.el.offsetHeight - H);
  scene.p = clamp((scrollY - top) / room);
  const want = own ?? scene.steps.findLast(([p]) => scene.p >= p)[1];
  show(want === "tune" && hover ? "song" : want);

  // Where it belongs now. What is missing to it is a spring that goes to nothing, so it can turn back at any moment.
  const t = target();
  if (away !== docked) { docked = away; body.classList.toggle("docked", docked); placed = null; offX.x = at.x - t.x; offY.x = at.y - t.y; placed = scene.id; }
  if (placed !== scene.id) { offX.x = placed ? at.x - t.x : 0; offY.x = placed ? at.y - t.y : -260; placed = scene.id; }
  font.to = t.fs; [offX, offY, wide, high, font].forEach(s => s.step(dt));
  (at.x = t.x + offX.x, at.y = t.y + offY.x);
  const fs = font.x, w = Math.max(2, wide.x) * fs, h = Math.max(2, high.x) * fs, tilt = docked || still.matches ? 0 : 1;
  isle.style.fontSize = `${fs.toFixed(2)}px`; isle.style.width = `${w.toFixed(1)}px`; isle.style.height = `${h.toFixed(1)}px`;
  isle.style.borderRadius = `${Math.min(h / 2, 1.9 * fs).toFixed(1)}px`;
  isle.style.transform = `translate(${(at.x - w / 2).toFixed(2)}px, ${at.y.toFixed(2)}px) perspective(1200px) rotateX(${((.5 - mouse.sy) * 7 * tilt).toFixed(2)}deg) rotateY(${((mouse.sx - .5) * 9 * tilt).toFixed(2)}deg)`;
  isle.classList.toggle("moving", !wide.rests || !high.rests);
  isle.style.opacity = at.y < 130 && body.classList.contains("open") ? 0 : 1;

  // The sky between this scene and its neighbour.
  const i = scenes.indexOf(scene), edge = (scrollY + H * .5 - top) / H, left = (top + scene.el.offsetHeight - scrollY - H * .5) / H;
  let from = scene, to = scene, mix = 0;
  if (edge < .5 && i) { from = scenes[i - 1]; mix = .5 + edge; } else if (left < .5 && scenes[i + 1]) { to = scenes[i + 1]; mix = .5 - left; }
  const night = paint(from, to, mix, still.matches ? 0 : dt, H, { x: at.x, y: at.y, w, h }, now);
  if (night !== dark) { dark = night; body.classList.toggle("dark", dark); }

  // Headlines open as the island does.
  for (const s of scenes) {
    const r = s.el.getBoundingClientRect(); if (r.bottom < 0 || r.top > H) continue;
    // Words belong to the sky: they come and go before they would lie on the water.
    if (!s.slot || !("shore" in s.slot.dataset)) s.el.firstElementChild.style.setProperty("--here", Math.min(clamp((.5 - r.top / H) * 3), clamp((r.bottom / H - .62) * 4)).toFixed(2));
    for (const h of s.heads) stretch(h, s, dt);
  }

  const next = scenes[Math.min(i + 1, scenes.length - 1)], time = Math.round(scene.at + (next.at - scene.at) * scene.p * .95);
  if (time !== minute) { minute = time; text("[data-clock]", hhmm(time)); }
  if (frames++ % 12 === 0) tick(now);
  requestAnimationFrame(frame);
}
let placed = null; // the scene it last belonged to

// ---- the sea: what happens on the island happens to the weather ----
const colour = c => c.startsWith("#") ? sea.hex(c) : [.043, .043, .047];
const weather = { swell: new Spring(1, 1.4, 0), chop: new Spring(1, 1.4, 0), speed: new Spring(1, 1.4, 0), back: new Spring(1225, .9, 0) };
const modes = { Silent: [.15, .35, .4], Balanced: [1, 1, 1], Turbo: [6, 1.25, 3.4], Manual: [2.6, 1, 1.6] };
let shore = innerHeight, flash = 0, glow = [1, 1, 1], ringing = 0, topped = "";
/** A touch of the water below the island. */
function splash(strength, light = glow) { sea.ripple(at.x, shore + (innerHeight - shore) * .14, strength, light); }
function paint(from, to, mix, dt, H, box, now) {
  const v = sea.between(from.id, to.id, mix), on = scene.id, more = { hour: hhmm(minute), clear: clamp(hourly(from.id) * (1 - mix) + hourly(to.id) * mix) };
  if (innerWidth < 861) v[23] += v[26] * .15; // and the moon goes above them
  if (innerWidth < 861) v[21] += .3 * clamp(v[21] - .6, 0, .2); // the words need more sky there
  let horizon = v[21] * H;
  if (on === "get") { const under = Math.max(0, scrollY - scene.el.offsetTop); horizon -= under; more.deep = clamp(under / H); }

  // The sun goes back with the time machine.
  weather.back.to = on === "machine" ? +slider.value : 1225; weather.back.step(dt || .016);
  const back = weather.back.x;
  if (on === "machine") more.hour = hhmm(back);
  if (back < 1215) {
    const n = Math.max(0, hours.findLastIndex(([m]) => m <= back)), [m, a] = hours[n], [m2, b] = hours[Math.min(n + 1, hours.length - 1)];
    const then = sea.between(a, b, clamp((back - m) / Math.max(1, m2 - m))), day = clamp((1215 - back) / 60), at = (back - 540) / 690;
    then[22] = .08 + .84 * at; then[23] = Math.sin(at * 3.3) * .66; then[24] = .12;
    for (let i = 0; i < 32; i++) if (i !== 21) v[i] += (then[i] - v[i]) * day;
  }
  // The modes and the volume make waves, music too.
  const mode = on === "panel" ? modes[$(".modes [aria-pressed=true]").textContent] : modes.Balanced;
  (weather.swell.to = mode[0] * (on === "panel" ? .3 + loud * 1.3 : 1), weather.chop.to = mode[1], weather.speed.to = mode[2]);
  for (const k of ["swell", "chop", "speed"]) weather[k].step(dt || .016);
  const beat = on === "music" && !song.paused ? 1 + 1.6 * Math.pow(Math.abs(Math.sin(now / 1000 * Math.PI * 1.03)), 6) : 1;

  flash *= Math.exp(-dt * 3.2);
  glow = colour(on === "music" ? songs[song.n][3] : on === "call" ? view === "ended" ? "#ff453a" : "#e6ff9c" : on === "more" ? lights[view] ?? "#4cc2ff" : getComputedStyle(root).getPropertyValue("--accent").trim());
  if (view === "ring" && dt && now - ringing > 1600) { ringing = now; splash(1.25); }
  shore = horizon;
  sea.draw(v, dt, { ...more, isle: box, mouse: { x: mouse.sx, y: mouse.sy }, scroll: scrollY, horizon, back: colour(getComputedStyle(root).getPropertyValue("--back").trim()), tint: glow, flash, swell: v[27] * weather.swell.x * beat, chop: Math.min(1.4, v[28] * weather.chop.x), speed: v[29] * weather.speed.x });

  const top = sea.css(v, 0);
  if (top !== topped) { topped = top; root.style.setProperty("--top", top); $("meta[name=theme-color]").content = top; }
  $("#hello .water").style.opacity = 1 - clamp(scrollY / (H * .3));
  return v[31] > .5 || horizon < 30;
}
const hours = [[540, "hello"], [581, "music"], [680, "read"], [785, "call"], [970, "send"], [1065, "panel"], [1150, "places"], [1225, "machine"]];
/** Where the hour stands in the sea. */
const hourly = id => ["hello", "get", "focus", "places", "sleep", "wake"].includes(id) ? 0 : 1;
const lights = { charge: "#30d158", buds: "#4cc2ff", mic: "#c77dff", timer: "#ff9f0a", code: "#ffe066", low: "#ff453a" };

const widths = new WeakMap();
function stretch(h, s, dt) {
  if (!widths.has(h)) widths.set(h, new Spring(still.matches ? 108 : 75, 1.1, .3));
  const w = widths.get(h), r = h.getBoundingClientRect(), seen = r.top < innerHeight * .86 && r.bottom > 0;
  w.to = seen ? 106 + (s.id === "hello" ? (mouse.sx - .5) * 16 : 0) : r.top > 0 ? 75 : w.to; // the first one also follows the mouse
  if (w.rests && w.shown) return;
  w.step(dt); w.shown = true; h.style.setProperty("--w", `${clamp(w.x, 75, 125).toFixed(1)}%`);
}

function enter(s) {
  if (s.id === "call") talk.from = 0;
  if (s.id === "send") reset();
  if (s.id === "more") say(0);
  if (s.id === "sleep") setTimeout(() => scene === s && sleep(night.names[0]), 900);
  if (s.id === "wake" && !still.matches) { wake.draw(0); setTimeout(() => scene === s && wake.play(), 500); }
  if (s.id === "machine") { slider.value = 1225; back(1225); }
  $("#dim").style.opacity = s.id === "panel" ? dimmed() : 0; // brightness is for its scene only
}

// ---- what plays ----
const songs = [["Slow Light", "Harbour Lines", 240, "#7aa2ff", "#ff9a8b", "#5b3df5"], ["Paper Lanterns", "June Okoro", 198, "#ffb35c", "#ffd36e", "#e8486a"], ["Northbound", "The Quiet Mile", 274, "#5fe0c0", "#8ef0c8", "#14539a"]];
const song = { n: 0, at: 72, paused: false, loop: false };
function tune(n) {
  song.n = (n + songs.length) % songs.length; const [title, artist, , tint, c1, c2] = songs[song.n];
  text("[data-song]", title); text("[data-artist]", artist);
  for (const [k, v] of [["--tint", tint], ["--c1", c1], ["--c2", c2]]) isle.style.setProperty(k, v);
}
const talk = { from: 0 }, focusEnd = 24 * 60 + 18, began = performance.now();
let ticked = 0;
function tick(now) {
  const dt = (now - ticked) / 1000; ticked = now;
  const length = songs[song.n][2];
  if (!song.paused && dt < 2) song.at += dt;
  if (song.at >= length) { song.at = 0; if (!song.loop) tune(song.n + 1); }
  text("[data-passed]", mmss(song.at)); text("[data-left]", "-" + mmss(length - song.at));
  const bar = $("[data-do=seek]"); if (bar !== document.activeElement || !song.held) { bar.value = song.at / length * 1000; bar.style.setProperty("--at", `${song.at / length * 100}%`); }
  if (talk.from) text("[data-talk]", mmss((now - talk.from) / 1000));
  const left = Math.max(0, focusEnd - (now - began) / 1000); text("[data-focus]", mmss(left)); $("[data-ring]").style.strokeDasharray = `${100 - left / 1500 * 100} 100`;
}

// ---- clicks in the island ----
const press = b => b.setAttribute("aria-pressed", b.getAttribute("aria-pressed") !== "true");
const dimmed = () => (100 - $("[data-do=light]").value) / 100 * .7;
const slid = i => { const p = i.closest(".level"); p.style.setProperty("--at", `${i.value}%`); $("output", p).value = i.value; };
const acts = {
  menu: () => open(true),
  loop: b => { press(b); song.loop = !song.loop; },
  prev: () => { song.at < 4 ? tune(song.n - 1) : 0; song.at = 0; }, next: () => { tune(song.n + 1); song.at = 0; },
  toggle: b => { song.paused = !song.paused; isle.classList.toggle("paused", song.paused); b.setAttribute("aria-label", song.paused ? "Play" : "Pause"); },
  tuck: () => { hover = false; own = "tune"; }, read: () => own = "letter", fold: () => own = "note", mute: press, press,
  accept: () => { talk.from = performance.now(); own = "talk"; },
  decline: () => { text("[data-ended]", talk.from ? `Call ended, ${mmss((performance.now() - talk.from) / 1000)}` : "Call declined"); talk.from = 0; own = "ended"; const s = scene; setTimeout(() => { if (scene === s && own === "ended") own = null; }, 2600); },
  mode: b => $$(".modes button").forEach(m => m.setAttribute("aria-pressed", m === b)),
};
isle.addEventListener("click", e => {
  const b = e.target.closest("button[data-do]");
  if (b) {
    const had = b === document.activeElement; acts[b.dataset.do](b);
    if (had && !still.matches) requestAnimationFrame(() => requestAnimationFrame(() => { if (views[view].inert === false && !views[view].contains(document.activeElement)) $("button", views[view])?.focus({ preventScroll: true }); }));
  } else if (view === "tune" && scene.id === "music") own = "song"; // touch
});
isle.addEventListener("pointerenter", e => { if (e.pointerType === "mouse") hover = true; });
isle.addEventListener("pointerleave", () => hover = false);
isle.addEventListener("input", e => {
  const i = e.target, k = i.dataset.do;
  if (k === "seek") { song.at = i.value / 1000 * songs[song.n][2]; i.style.setProperty("--at", `${i.value / 10}%`); }
  if (k === "light" || k === "loud") slid(i);
  if (k === "light") $("#dim").style.opacity = dimmed();
  if (k === "loud") loud = i.value / 100;
});

// ---- the edge: rest the mouse at the top, as in the app ----
let resting = 0, leaving = 0;
function open(yes) {
  clearTimeout(leaving); leaving = 0; if (body.classList.contains("open") === yes) return;
  body.classList.toggle("open", yes); $("#handle").setAttribute("aria-expanded", yes);
}
const leave = (ms = 400) => { clearTimeout(leaving); leaving = setTimeout(() => open(false), ms); };
addEventListener("pointermove", e => {
  (mouse.x = e.clientX / innerWidth, mouse.y = e.clientY / innerHeight);
  if (e.pointerType !== "mouse" || e.buttons) return;
  const there = e.clientY < 8 && Math.abs(e.clientX - innerWidth / 2) < 240;
  if (there && !resting) resting = setTimeout(() => open(true), 50); else if (!there) { clearTimeout(resting); resting = 0; }
  // Asked of where the mouse is, not of enter and leave: the menu itself slides past a mouse that rests at the edge.
  if (there || e.target.closest?.("#edge, #handle")) { clearTimeout(leaving); leaving = 0; } else if (body.classList.contains("open") && !leaving) leave();
}, { passive: true });
root.addEventListener("mouseleave", e => { if (e.clientY <= 0 && Math.abs(e.clientX - innerWidth / 2) < 240 && !e.buttons) { open(true); leave(2200); } });
$("#edge").addEventListener("click", e => { if (e.target.closest("a")) leave(250); });
$("#handle").addEventListener("click", () => { if (!body.classList.contains("open")) open(true); });
$("#edge").addEventListener("focusout", e => { if (!$("#edge").contains(e.relatedTarget) && e.relatedTarget) open(false); });
addEventListener("keydown", e => { if (e.key === "Escape" && body.classList.contains("open")) { open(false); $("#handle").focus(); } });
addEventListener("pointerdown", e => {
  if (!e.target.closest("#edge, #handle, #isle")) open(false);
  if (!still.matches && e.clientY > shore && !e.target.closest("button, a, input, #isle, .monitor, .screen")) sea.ripple(e.clientX, e.clientY, 1.1);
});

// ---- buttons that lean toward the mouse ----
if (matchMedia("(hover: hover)").matches && !still.matches) for (const p of $$(".pill")) {
  p.addEventListener("pointermove", e => { const r = p.getBoundingClientRect(); p.style.setProperty("--mx", `${(e.clientX - r.left - r.width / 2) * .14}px`); p.style.setProperty("--my", `${(e.clientY - r.top - r.height / 2) * .3}px`); });
  p.addEventListener("pointerleave", () => { p.style.removeProperty("--mx"); p.style.removeProperty("--my"); });
}

// ---- send to the phone ----
const file = $(".file"); let held = null, sending = 0;
function reset() { clearTimeout(sending); file.classList.remove("gone", "held"); $(".phone").classList.remove("arrived"); isle.classList.remove("near"); drag(0, 0); held = null; }
const drag = (x, y) => { file.style.setProperty("--dx", `${x}px`); file.style.setProperty("--dy", `${y}px`); };
const over = e => { const r = isle.getBoundingClientRect(), m = 34; return e.clientX > r.left - m && e.clientX < r.right + m && e.clientY > r.top - m && e.clientY < r.bottom + m; };
function send() {
  if (file.classList.contains("gone")) return;
  file.classList.add("gone"); own = "sending"; const ring = $("[data-send]"), start = performance.now(), s = scene;
  const run = now => {
    if (scene !== s) return;
    const p = clamp((now - start) / 1500); ring.style.strokeDasharray = `${p * 100} 100`;
    if (p < 1) return requestAnimationFrame(run);
    own = "sent"; $(".phone").classList.add("arrived");
    sending = setTimeout(() => { if (scene === s) { own = null; reset(); } }, 4200);
  };
  requestAnimationFrame(run);
}
file.addEventListener("pointerdown", e => { held = { x: e.clientX, y: e.clientY }; file.setPointerCapture(e.pointerId); file.classList.add("held"); });
file.addEventListener("pointermove", e => { if (!held) return; drag(e.clientX - held.x, e.clientY - held.y); isle.classList.toggle("near", over(e)); });
const drop = e => { if (!held) return; held = null; file.classList.remove("held"); isle.classList.remove("near"); if (e.type === "pointerup" && over(e)) send(); else drag(0, 0); };
file.addEventListener("pointerup", drop); file.addEventListener("pointercancel", drop);
file.addEventListener("click", e => { if (e.detail === 0) send(); }); // by keyboard

// ---- choosing ----
/** Buttons of which one is on. */
function choices(parent, list, first, build, chosen) {
  list.forEach((item, i) => {
    const b = document.createElement("button"); b.type = "button"; build(b, item); b.setAttribute("aria-pressed", i === first);
    b.addEventListener("click", () => { $$(":scope > button", parent).forEach(o => o.setAttribute("aria-pressed", o === b)); chosen(item, b); });
    parent.append(b);
  });
}
choices($("#accents"), [["Dyna", "#30d158"], ["Blue", "#0a84ff"], ["Purple", "#bf5af2"], ["Pink", "#ff375f"], ["Orange", "#ff9f0a"], ["Red", "#ff453a"], ["Teal", "#40c8e0"]], 0,
  (b, [name, colour]) => { b.style.setProperty("--c", colour); b.setAttribute("aria-label", name); b.title = name; }, ([, colour]) => root.style.setProperty("--accent", colour));
choices($("#looks"), [["Black", "#0b0b0c", "#2a2a2c"], ["Graphite", "#1c1c1e", "#3a3a3c"], ["Glass", "rgb(11 11 12 / .58)", "rgb(255 255 255 / .25)"], ["Wallpaper", "#4a1c30", "#7d3a55"]], 0,
  (b, [name, back]) => { b.textContent = name; b.style.setProperty("--c", back); }, ([name, back, edge]) => { root.style.setProperty("--back", back); root.style.setProperty("--edge", edge); body.classList.toggle("glass", name === "Glass"); });

// ---- twelve places ----
const mini = $(".mini"), spots = ["Top", "Right", "Bottom", "Left"].flatMap(edge => [0, 1, 2].map(n => ({ edge, n })));
const put = ({ edge, n }) => { // kept inside the edges by its own size
  const side = edge === "Left" || edge === "Right", along = [side ? "25cqh" : "17cqw", side ? "50cqh" : "50cqw", side ? "75cqh" : "83cqw"][n];
  mini.classList.toggle("up", side);
  mini.style.left = side ? (edge === "Left" ? "41px" : "calc(100cqw - 41px)") : along; mini.style.top = side ? along : edge === "Top" ? "31px" : "calc(100cqh - 31px)";
};
choices($("#monitor"), spots, 1, (b, { edge, n }) => {
  const side = edge === "Left" || edge === "Right", along = [side ? "25%" : "17%", "50%", side ? "75%" : "83%"][n];
  b.className = "spot"; b.setAttribute("aria-label", `${edge}, ${side ? ["upper", "middle", "lower"][n] : ["left", "middle", "right"][n]}`);
  b.style.left = side ? (edge === "Left" ? "34px" : "calc(100% - 34px)") : along; b.style.top = side ? along : edge === "Top" ? "32px" : "calc(100% - 32px)";
}, put);
put(spots[1]);

// ---- the time machine: an invented day. Per window: its name, colour, and from when to when it was where (left, top, width, height in %) ----
const day = [
  ["Mail", "#6db3ff", [[540, 600, 8, 14, 46, 62], [780, 830, 8, 12, 40, 56]]],
  ["Browser", "#ff9e7a", [[560, 780, 42, 10, 52, 72], [820, 1010, 48, 9, 47, 80], [1100, 1230, 14, 10, 70, 78]]],
  ["Editor", "#a78bff", [[600, 770, 5, 9, 55, 80], [830, 1080, 5, 9, 60, 80]]],
  ["Music", "#5fe0b0", [[640, 1000, 66, 52, 29, 38], [1140, 1230, 62, 48, 33, 42]]],
  ["Chat", "#ff7fb2", [[720, 800, 24, 24, 34, 58], [1010, 1150, 58, 16, 34, 66]]],
];
const past = $("#past"), lanes = $("#lanes"), slider = $("#minute"), pc = m => (m - 540) / 690 * 100;
for (const w of day) {
  w.box = Object.assign(document.createElement("div"), { className: "win off", textContent: w[0] }); w.box.style.setProperty("--c", w[1]); past.append(w.box);
  const lane = Object.assign(document.createElement("div"), { className: "lane", innerHTML: `<span>${w[0]}</span>` }); lane.style.setProperty("--c", w[1]);
  for (const [a, b] of w[2]) { const i = document.createElement("i"); i.style.left = `${pc(a)}%`; i.style.width = `${pc(b) - pc(a)}%`; lane.append(i); }
  lanes.append(lane);
}
const now = Object.assign(document.createElement("div"), { className: "now" }); lanes.append(now);
function back(m) {
  let front = null, since = -1;
  for (const w of day) {
    const at = w[2].find(([a, b]) => m >= a && m < b); w.box.classList.toggle("off", !at); w.box.classList.remove("front"); if (!at) continue;
    ["left", "top", "width", "height"].forEach((k, i) => w.box.style[k] = `${at[i + 2]}%`);
    if (at[0] > since) (front = w, since = at[0]); // the one opened last is in front
  }
  front?.box.classList.add("front"); now.style.left = `${pc(m)}%`; slider.style.setProperty("--at", `${pc(m)}%`); $("#minuteOut").value = hhmm(m); slider.setAttribute("aria-valuetext", hhmm(m));
}
let replay = 0;
slider.addEventListener("input", () => { replay++; back(+slider.value); });
$("#replay").addEventListener("click", () => {
  const mine = ++replay, from = +slider.value > 1200 ? 540 : +slider.value, start = performance.now();
  const run = t => { if (mine !== replay) return; const m = Math.min(1230, from + (t - start) / 1000 * 75); slider.value = m; back(m); if (m < 1230) requestAnimationFrame(run); };
  requestAnimationFrame(run);
});
back(1225);

// ---- it speaks up, and goodnight ----
const speak = $$("#speak button");
function say(n) { speak.forEach((b, i) => b.classList.toggle("on", i === n)); own = speak[n].dataset.say; if (!still.matches) { flash = own === "charge" ? 1.6 : .5; const light = colour(lights[own]); setTimeout(() => splash(1.2, light), at.y < 60 ? 420 : 0); } }
speak.forEach((b, i) => { for (const e of ["pointerenter", "focus", "click"]) b.addEventListener(e, () => scene?.id === "more" && say(i)); });
choices($("#ways"), night.names, 0, (b, name) => b.textContent = name, name => night.play(name));
$("#again").addEventListener("click", wake.play);
function sleep(name) { if (!still.matches) night.play(name); }

// ---- begin ----
for (const i of $$(".level input")) slid(i);
text("[data-date]", new Date().toLocaleDateString("en-GB", { weekday: "long", day: "numeric", month: "long" }));
tune(0); sea.size();
addEventListener("resize", () => { sea.size(); measure(); });
document.fonts.ready.then(() => { measure(); isle.classList.add("on"); requestAnimationFrame(frame); if (!still.matches) setTimeout(() => splash(1.4), 430); });
