// Dyna's eleven ways to go dark, in small. Each draws the desktop at t: 0 is untouched, 1 is black. Waking up runs t backwards.
const canvas = document.getElementById("night"), c = canvas.getContext("2d");
export const W = canvas.width, H = canvas.height;
const layer = (w = W, h = H) => Object.assign(document.createElement("canvas"), { width: w, height: h });
const clamp = x => Math.min(1, Math.max(0, x)), smooth = x => (x = clamp(x), x * x * (3 - 2 * x));
const rnd = Array.from({ length: 9000 }, (_, i) => { const x = Math.sin(i * 127.1 + 3) * 43758.5453; return x - Math.floor(x); });

// An invented desktop, drawn here in three layers. Stanex builds the same one (wake.js).
const boxes = g => (x, y, w, h, fill, r = 12) => { g.fillStyle = fill; g.beginPath(); g.roundRect(x, y, w, h, r); g.fill(); };
export function paper(g) {
  const sky = g.createLinearGradient(0, 0, W, H);
  [["#1c2a78", 0], ["#6a4fc4", .45], ["#f08a86", .8], ["#ffd0a0", 1]].forEach(([k, at]) => sky.addColorStop(at, k));
  g.fillStyle = sky; g.fillRect(0, 0, W, H);
  g.strokeStyle = "#ffffff38"; g.lineWidth = 1.5;
  for (let i = 0; i < 34; i++) { g.beginPath(); for (let x = 0; x <= W; x += 16) g.lineTo(x, 330 + Math.sin(x / 210) * 60 + (i - 17) * 15 * Math.sin(x / 300 + .6)); g.stroke(); }
}
export function windows(g, shadow = true) {
  const box = boxes(g);
  if (shadow) (g.shadowColor = "#0008", g.shadowBlur = 40, g.shadowOffsetY = 18);
  box(110, 96, 470, 320, "#f7f8fc"); box(500, 190, 340, 250, "#171923");
  g.shadowColor = "#0000";
  box(110, 96, 470, 30, "#e6e9f4", [12, 12, 0, 0]); box(140, 156, 190, 18, "#1a2140", 5);
  for (let i = 0; i < 9; i++) box(140, 194 + i * 21, 250 + rnd[i] * 90, 8, "#c3c9dd", 4);
  ["#ff7b72", "#d2a8ff", "#7ee787", "#79c0ff", "#ffa657", "#79c0ff", "#d2a8ff"].forEach((k, i) => { box(526 + (i % 3) * 18, 226 + i * 27, 60 + rnd[i + 20] * 70, 8, k, 4); box(526 + (i % 3) * 18 + 140, 226 + i * 27, 40 + rnd[i + 40] * 60, 8, "#8b93a8", 4); });
}
export function bar(g) {
  const box = boxes(g);
  box(0, H - 38, W, 38, "#10142acc", 0);
  ["#4cc2ff", "#ffb84d", "#7ee787", "#ff7b9c", "#c4a5ff"].forEach((k, i) => box(W / 2 - 88 + i * 37, H - 29, 20, 20, k, 6));
  box(W / 2 - 62, 8, 124, 28, "#0b0b0c", 14);
  g.fillStyle = "#fff"; g.font = "600 14px 'Mona Sans', sans-serif"; g.textAlign = "center"; g.fillText((new Date().toTimeString().slice(0,5)), W / 2, 27);
}
const desk = layer(), dg = desk.getContext("2d"); paper(dg); windows(dg); bar(dg);
const tiny = layer(W / 16, Math.ceil(H / 16)); tiny.getContext("2d").drawImage(desk, 0, 0, tiny.width, tiny.height);
const shade = layer(), sc = shade.getContext("2d");
const black = a => { c.fillStyle = `rgb(0 0 0 / ${clamp(a)})`; c.fillRect(0, 0, W, H); };
const whole = () => c.drawImage(desk, 0, 0);

// The order in which the blocks fall ill: by the distance to a few places, and some luck.
const cols = tiny.width, rows = tiny.height, ill = (() => {
  const seeds = [[8, 9], [44, 6], [30, 27], [54, 25]], all = [];
  for (let i = 0; i < cols * rows; i++) all[i] = Math.min(...seeds.map(([x, y], k) => Math.hypot(i % cols - x, (i / cols | 0) - y) + k * 4)) + rnd[i] * 9;
  const most = Math.max(...all); return all.map(v => v / most);
})();

const ways = {
  Dust(t) {
    const s = 8, front = t * 1.5;
    for (let y = 0; y < H; y += s) for (let x = 0, i = y / s * 7; x < W; x += s, i++) {
      const age = (front - x / W * .8 - rnd[i % 9000] * .22) / .42;
      if (age <= 0) { c.drawImage(desk, x, y, s, s, x, y, s, s); continue; }
      if (age >= 1) continue;
      const k = s * (1 - age * .75), r = rnd[(i + 77) % 9000];
      c.globalAlpha = 1 - age;
      c.drawImage(desk, x, y, s, s, x + age * age * (90 + r * 130), y - age * (20 + r * 110) + Math.sin(age * 6 + r * 9) * 9, k, k);
    }
    c.globalAlpha = 1;
  },
  Letters(t) {
    whole(); const w = 14; c.font = "700 16px monospace"; c.textAlign = "center";
    for (let i = 0; i * w < W; i++) {
      const head = (t * 1.75 - rnd[i] * .6) * (H + 60) - 30;
      c.fillStyle = "#000"; c.fillRect(i * w, 0, w + .5, head);
      for (let k = 0; k < 14; k++) { const y = Math.floor(head / 17) * 17 + k * 17; if (rnd[(i * 31 + k * 7) % 9000] > k / 14) c.fillText(String.fromCharCode(65 + rnd[(i * 13 + y | 0) & 4095] * 26), i * w + w / 2, y); }
    }
  },
  Blur(t) {
    const k = 1 + 70 * t * t, w = Math.max(6, W / k | 0), h = Math.max(4, H / k | 0);
    sc.clearRect(0, 0, W, H); sc.drawImage(desk, 0, 0, w, h);
    c.imageSmoothingQuality = "high"; c.drawImage(shade, .5, .5, w - 1, h - 1, 0, 0, W, H); black(smooth((t - .35) / .65));
  },
  Ripple(t) {
    whole(); const r = t * 720;
    for (let k = 12; k >= 0; k--) { // rings of the wave, each a little larger than the picture under it
      const at = r + k * 9, z = 1 + Math.sin(k / 12 * Math.PI) * .13;
      c.save(); c.beginPath(); c.arc(W / 2, H / 2, at, 0, 7); c.clip(); c.translate(W / 2, H / 2); c.scale(z, z); c.drawImage(desk, -W / 2, -H / 2); c.restore();
    }
    c.fillStyle = "#000"; c.beginPath(); c.arc(W / 2, H / 2, r, 0, 7); c.fill();
    c.strokeStyle = `rgb(255 255 255 / ${.5 * (1 - t)})`; c.lineWidth = 3; c.beginPath(); c.arc(W / 2, H / 2, r + 50, 0, 7); c.stroke();
    black((t - .9) * 10);
  },
  Flash(t) {
    whole(); const y = smooth(t / .6) * H * 1.4, g = c.createLinearGradient(0, y - 260, 0, y);
    g.addColorStop(0, "#000"); g.addColorStop(.75, "#0b0730d0"); g.addColorStop(.95, "#8f7bff90"); g.addColorStop(1, "#8f7bff00");
    c.fillStyle = g; c.fillRect(0, 0, W, H);
    const f = clamp(1 - Math.abs(t - .68) / .1); // one soft flash
    if (t > .6) black(1);
    const b = c.createRadialGradient(W / 2, 0, 0, W / 2, 0, W * .8); b.addColorStop(0, `rgb(196 186 255 / ${f * .75})`); b.addColorStop(1, "#0000"); c.fillStyle = b; c.fillRect(0, 0, W, H);
  },
  Shred(t) {
    const slit = H * .55, down = t * (H * 1.25), n = 40, w = W / n;
    c.save(); c.beginPath(); c.rect(0, 0, W, slit); c.clip(); c.drawImage(desk, 0, down); c.restore();
    for (let i = 0; i < n; i++) {
      const fall = Math.max(0, down - H * .4) * (.1 + rnd[i]) * .9;
      c.save(); c.beginPath(); c.rect(0, slit, W, H); c.clip(); c.translate(i * w + w / 2, slit + fall); c.rotate((rnd[i + 50] - .5) * Math.min(1, down / 300) * .16);
      c.drawImage(desk, i * w, 0, w - 2, H, -w / 2, down - slit, w - 2.5, H); c.restore();
    }
    c.fillStyle = "#23252e"; c.fillRect(0, slit - 5, W, 10); c.fillStyle = "#4c7dff"; c.fillRect(0, slit - 1, W * clamp(1 - t), 2);
    black((t - .85) * 7);
  },
  Zip(t) {
    const pull = smooth(t / .75) * (H + 40), s = 5;
    for (let y = 0; y < H; y += s) {
      const gap = Math.max(0, pull - y) ** 1.45 * .028 * (1 + t * 1.6) + Math.max(0, t - .65) * 2200 * .7;
      c.drawImage(desk, 0, y, W / 2, s, -gap, y, W / 2, s); c.drawImage(desk, W / 2, y, W / 2, s, W / 2 + gap, y, W / 2, s);
      if (gap < W / 2) { c.fillStyle = "#d9deea"; const l = y / s % 2 ? 7 : 0; c.fillRect(W / 2 - gap - l, y, 7, 3); c.fillRect(W / 2 + gap - 7 + l, y, 7, 3); }
    }
    c.fillStyle = "#f3f5fb"; c.beginPath(); c.roundRect(W / 2 - 9, pull - 8, 18, 34, 7); c.fill();
  },
  Fall(t) {
    const a = t < .55 ? Math.sin(Math.min(1, t / .5) * Math.PI * .72) * .34 + t * .2 : .34 + (t - .5) * .8, d = Math.max(0, t - .5);
    c.save(); c.translate(24, 18 + d * d * 4400); c.rotate(a * smooth(t * 5)); c.drawImage(desk, -24, -18); c.restore();
  },
  Close(t) {
    const h = Math.cos(t * Math.PI / 2) * H, s = 4;
    for (let y = 0; y < H; y += s) { const k = y / H, lean = (1 - k) * Math.sin(t * Math.PI / 2) * 130; c.drawImage(desk, 0, y, W, s, -lean, H - h + k * h, W + lean * 2, s * h / H + 1); }
    black(t * .9);
  },
  Decay(t) {
    whole(); const s = 16;
    for (let i = 0; i < ill.length; i++) {
      const age = (t * 1.25 - ill[i] ** .7) / .2; if (age <= 0) continue;
      const x = i % cols, y = i / cols | 0;
      c.globalAlpha = clamp(age * 3); c.imageSmoothingEnabled = false; c.drawImage(tiny, x, y, 1, 1, x * s, y * s, s, s);
      c.globalAlpha = clamp(age * 1.5) * .55; c.fillStyle = "#5a1030"; c.fillRect(x * s, y * s, s, s);
      c.globalAlpha = clamp(age); c.fillStyle = "#000"; c.fillRect(x * s, y * s, s, s);
    }
    c.globalAlpha = 1; c.imageSmoothingEnabled = true;
  },
  Disco(t) {
    whole(); sc.globalCompositeOperation = "source-over"; sc.clearRect(0, 0, W, H);
    sc.fillStyle = `rgb(3 3 10 / ${smooth(t * 3)})`; sc.fillRect(0, 0, W, H); sc.globalCompositeOperation = "destination-out";
    c.globalCompositeOperation = "source-over";
    const spots = [];
    for (let i = 0; i < 90; i++) {
      const a = rnd[i] * 6.28 + t * 3.2, r = 60 + rnd[i + 100] * 560, x = W / 2 + Math.cos(a) * r, y = 80 + Math.sin(a) * r * .7, k = 26 * (1 - smooth((t - .45) / .5)) * (.5 + rnd[i + 200]);
      if (k > .5) { spots.push([x, y, k, i]); sc.beginPath(); sc.ellipse(x, y, k * 1.4, k, a, 0, 7); sc.fill(); }
    }
    sc.globalCompositeOperation = "source-over"; c.drawImage(shade, 0, 0);
    for (const [x, y, k, i] of spots) { c.fillStyle = `hsl(${i * 47 % 360} 95% 70% / ${.3 * smooth(t * 3)})`; c.beginPath(); c.ellipse(x, y, k * 1.4, k, 0, 0, 7); c.fill(); }
    black((t - .92) * 13);
  },
};
export const names = Object.keys(ways);

export function draw(name, t) {
  c.clearRect(0, 0, W, H); c.fillStyle = "#000"; c.fillRect(0, 0, W, H);
  if (t <= 0) whole(); else if (t < 1) ways[name](t);
}

let run = 0;
/** Goes dark, stays so for a moment, and wakes up the same way backwards. */
export function play(name, seconds = 2.6) {
  const mine = ++run, start = performance.now(), down = seconds, back = seconds * .7;
  const frame = now => {
    if (mine !== run) return;
    const t = (now - start) / 1000;
    draw(name, t < down ? t / down : t < down + .9 ? 1 : 1 - (t - down - .9) / back);
    if (t < down + .9 + back) requestAnimationFrame(frame);
  };
  requestAnimationFrame(frame);
}
draw(names[0], 0);
