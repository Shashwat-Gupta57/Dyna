// What Stanex does, in small: eight cursors build the desktop of night.js on a black canvas.
import { paper, windows, bar, W, H } from "./night.js";
const canvas = document.getElementById("wake-screen"), c = canvas.getContext("2d");
const colours = ["#9b8cff", "#5b9bff", "#ff6a3d", "#3ddc84", "#ffc247", "#f472b6", "#22d3ee", "#ef4444"]; // Stanex' own
const layer = paint => { const l = Object.assign(document.createElement("canvas"), { width: W, height: H }); paint(l.getContext("2d")); return l; };
const back = layer(paper), front = layer(g => windows(g, false)), done = layer(g => { paper(g); windows(g); bar(g); }), task = layer(bar);
const clamp = x => Math.min(1, Math.max(0, x)), ease = x => (x = clamp(x), x < .5 ? 4 * x ** 3 : 1 - (2 - 2 * x) ** 3 / 2), pop = x => (x = clamp(x), 1 + 2.2 * (x - 1) ** 3 + 1.2 * (x - 1) ** 2);

// Who does what, from when, for how long: drag a window open, type a line, wipe or pop something in.
const jobs = [];
const job = (who, at, long, what, x, y, w, h, from = front) => jobs.push({ who, at, long, what, x, y, w, h, from });
job(0, .3, .8, "drag", 110, 96, 470, 320); job(5, .7, .8, "drag", 500, 190, 340, 250);
job(1, 1.1, .4, "type", 110, 96, 470, 30); job(1, 1.6, .5, "type", 140, 156, 190, 18);
for (let i = 0; i < 9; i++) job([2, 3, 4][i % 3], 1.35 + (i / 3 | 0) * .55 + i % 3 * .1, .45, "type", 140, 194 + i * 21, 350, 8);
for (let i = 0; i < 7; i++) job([6, 7, 0][i % 3], 1.75 + (i / 3 | 0) * .5 + i % 3 * .12, .42, "type", 520, 226 + i * 27, 300, 8);
job(5, 3.4, .75, "toss", 0, 0, W, H, back);
job(2, 4.15, .5, "type", 0, H - 38, W, 38, task);
for (let i = 0; i < 5; i++) job([3, 4, 6, 7, 1][i], 4.6 + i * .11, .4, "pop", W / 2 - 88 + i * 37, H - 29, 20, 20, task);
job(0, 5.15, .5, "pop", W / 2 - 62, 8, 124, 28, task);
const end = 6.3;

const piece = (j, p) => {
  const { x, y, w, h, from } = j;
  if (j.what === "drag") { const k = ease(p); c.fillStyle = x < 200 ? "#f7f8fc" : "#171923"; c.beginPath(); c.roundRect(x, y, Math.max(2, w * k), Math.max(2, h * k), 12); c.fill(); if (p < 1) { c.strokeStyle = colours[j.who]; c.lineWidth = 2; c.stroke(); } }
  if (j.what === "type") { const n = p >= 1 ? w : Math.floor(w * p / 9) * 9; if (n > 0) c.drawImage(from, x, y, n, h, x, y, n, h); }
  if (j.what === "pop") { const k = pop(p), m = 2; c.save(); c.translate(x + w / 2, y + h / 2); c.scale(k, k); c.drawImage(from, x - m, y - m, w + 2 * m, h + 2 * m, -w / 2 - m, -h / 2 - m, w + 2 * m, h + 2 * m); c.restore(); }
  if (j.what === "toss") { const k = ease(p); c.save(); c.globalAlpha = clamp(p * 3); c.translate(W / 2 + (1 - k) * 500, H / 2 - (1 - k) * 420); c.rotate((1 - k) * .5); c.scale(.4 + k * .6, .4 + k * .6); c.drawImage(from, -W / 2, -H / 2); c.restore(); }
};
/** Where a cursor holds what it is doing. */
const hold = (j, p) => j.what === "drag" ? [j.x + j.w * ease(p), j.y + j.h * ease(p)] : j.what === "type" ? [j.x + j.w * clamp(p), j.y + j.h / 2] : j.what === "toss" ? [W / 2 + (1 - ease(p)) * 500, H / 2 - (1 - ease(p)) * 420] : [j.x + j.w / 2, j.y + j.h / 2];
const home = who => { const a = who / 8 * 6.283 + .4; return [W / 2 + Math.cos(a) * 640, H / 2 + Math.sin(a) * 420]; };

function cursor(who, t) {
  const mine = jobs.filter(j => j.who === who).sort((a, b) => a.at - b.at), now = mine.find(j => t >= j.at && t < j.at + j.long);
  let x, y;
  if (now) [x, y] = hold(now, (t - now.at) / now.long);
  else {
    const before = mine.findLast(j => t >= j.at + j.long), next = mine.find(j => t < j.at);
    const a = before ? hold(before, 1) : home(who), b = next ? hold(next, 0) : home(who + 2), from = before ? before.at + before.long : 0, to = next ? next.at : Math.min(from + .9, end);
    const k = ease((t - from) / Math.max(.01, to - from)); (x = a[0] + (b[0] - a[0]) * k, y = a[1] + (b[1] - a[1]) * k - Math.sin(k * Math.PI) * 16);
  }
  c.save(); c.translate(x, y); if (now) c.scale(.92, .92);
  c.beginPath(); c.moveTo(0, 0); c.lineTo(0, 25); c.lineTo(6.5, 19); c.lineTo(11, 28.5); c.lineTo(15.5, 26.4); c.lineTo(11.2, 17.2); c.lineTo(20, 16.6); c.closePath();
  c.fillStyle = colours[who]; c.fill(); c.strokeStyle = "#fff"; c.lineWidth = 1.8; c.lineJoin = "round"; c.stroke(); c.restore();
}
export function draw(t) {
  c.clearRect(0, 0, W, H); c.fillStyle = "#000"; c.fillRect(0, 0, W, H);
  if (t >= end) return c.drawImage(done, 0, 0);
  // The wallpaper lies behind, whenever it comes; then the left window with what is in it, the right one over it, the taskbar on top.
  const depth = j => j.from === back ? 0 : j.from === task ? 3 : j.x < 500 ? 1 : 2;
  for (const j of [...jobs].sort((a, b) => depth(a) - depth(b) || a.at - b.at)) if (t >= j.at) piece(j, clamp((t - j.at) / j.long));
  const ready = clamp((t - 5.5) / .6); if (ready) { c.globalAlpha = ready; c.drawImage(done, 0, 0); c.globalAlpha = 1; } // shadows
  for (let i = 0; i < 8; i++) cursor(i, t);
}
let run = 0;
export function play() {
  const mine = ++run, start = performance.now();
  const frame = now => { if (mine !== run) return; const t = Math.max(0, now - start) / 1000; draw(t); if (t < end) requestAnimationFrame(frame); };
  requestAnimationFrame(frame);
}
draw(end);
