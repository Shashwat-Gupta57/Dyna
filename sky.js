// The background: the light of the day, and one ribbon of lines that changes its character with each scene.
const canvas = document.getElementById("sky"), c = canvas.getContext("2d", { alpha: false });

// top and bottom of the sky, two colours of the lines, then: height on the page, width of the ribbon, waves, speed, strength of the lines,
// and how much they fade on the left and on the right, where the words are
const scenes = {
  hello:   ["#f6f8fd", "#dfe9fb", "#2f5bff", "#ff9a76", .94, .40, .07, 1.0, .40, 0, 0],
  music:   ["#eff4ff", "#cfdfff", "#2447f5", "#8f5bff", .66, .50, .17, 2.4, .60, .9, 0],
  read:    ["#f4fbff", "#d3ecf8", "#0a84c6", "#3ec7b4", .56, .70, .08, 1.0, .54, 0, .9],
  call:    ["#ffffff", "#dff2ea", "#19a463", "#3f8cff", .55, .18, .10, 1.9, .46, 0, 0],
  focus:   ["#ffffff", "#fcfdff", "#7f95bd", "#a9bbdb", .86, .13, .00, .35, .34, 0, 0],
  send:    ["#fffaf8", "#ffdccb", "#ff6a3d", "#e0508f", .50, .74, .10, 1.2, .54, .9, 0],
  panel:   ["#ffdcc7", "#ff9f86", "#c22a5b", "#fff1d8", .62, .66, .10, 1.0, .60, .9, 0],
  places:  ["#f4a99c", "#b79ae6", "#6d2ca3", "#fff0dc", .50, .80, .08, .9, .46, 0, 0],
  machine: ["#1b1945", "#4c2f78", "#ff8f8f", "#8f8bff", .60, .70, .10, .8, .46, .9, 0],
  more:    ["#0d0f2c", "#1d2258", "#4cc2ff", "#8f7bff", .60, .60, .12, .8, .46, .8, 0],
  sleep:   ["#04050b", "#0a0e2a", "#3b52d9", "#39305f", .78, .24, .05, .4, .40, 0, 0],
  wake:    ["#020207", "#1a1540", "#ff9a76", "#6f7bff", .82, .34, .07, .8, .46, .85, 0],
  get:     ["#f1f5fe", "#ffe6da", "#2f5bff", "#ff8a5c", .66, .60, .08, .9, .19, 0, 0], // the next morning
};
const hex = h => [1, 3, 5].map(i => parseInt(h.slice(i, i + 2), 16));
const keys = Object.fromEntries(Object.entries(scenes).map(([id, s]) => [id, [...s.slice(0, 4).flatMap(hex), ...s.slice(4)]]));
const mix = (a, b, t) => a.map((v, i) => v + (b[i] - v) * t);
const rgb = (v, i, a = 1) => `rgb(${v[i] | 0} ${v[i + 1] | 0} ${v[i + 2] | 0} / ${a})`;
const light = v => .2126 * v[0] + .7152 * v[1] + .0722 * v[2];

let W = 0, H = 0, phase = 0;
export function size() {
  const dpr = Math.min(devicePixelRatio || 1, 1.5);
  (W = innerWidth, H = innerHeight);
  (canvas.width = W * dpr, canvas.height = H * dpr);
  c.setTransform(dpr, 0, 0, dpr, 0, 0);
}

/** Draws between two scenes and says whether it is dark there. */
export function draw(from, to, t, dt, scroll, mouse, loud) {
  const s = mix(keys[from], keys[to], t * t * (3 - 2 * t));
  let [y0, width, waves, speed, strength, left, right] = s.slice(12);
  if (W < 861) left = right = Math.max(left, right, .3) * .85; // on a phone the words are as wide as the page
  phase += dt * speed * .22;
  const g = c.createLinearGradient(0, 0, 0, H);
  g.addColorStop(0, rgb(s, 0)); g.addColorStop(1, rgb(s, 3));
  c.fillStyle = g; c.fillRect(0, 0, W, H);

  const lines = W < 700 ? 30 : 46, step = Math.max(14, W / 90), amp = H * waves * (.35 + loud * 1.2), drift = scroll * .0011;
  const stroke = c.createLinearGradient(0, 0, W, 0);
  stroke.addColorStop(0, rgb(s, 6, 0)); stroke.addColorStop(.2, rgb(s, 6, strength * (1 - left))); stroke.addColorStop(.42, rgb(s, 6, strength * (1 - left))); stroke.addColorStop(.58, rgb(s, 9, strength * (1 - right))); stroke.addColorStop(.8, rgb(s, 9, strength * (1 - right))); stroke.addColorStop(1, rgb(s, 9, 0));
  c.strokeStyle = stroke; c.lineWidth = 1; c.lineCap = "round";
  const mx = mouse.x * W, my = mouse.y * H;
  for (let i = 0; i < lines; i++) {
    const across = i / (lines - 1) - .5;
    const at = x => {
      const u = x / W;
      let y = H * y0 + Math.sin(u * 3.1 + phase + drift) * amp + Math.sin(u * 6.1 - phase * 1.4 + across * .5) * amp * .3
        + across * H * width * (.6 + .4 * Math.sin(u * 3.4 + phase * .55 + drift + across * .5)); // wider and narrower, but never folded: the lines must not cross
      // They give way to the mouse, less the closer they are to its height, so that they keep their order.
      const dx = x - mx, dy = y - my;
      return y + dy * .9 * Math.exp(-(dx * dx + dy * dy) / 30000);
    };
    c.beginPath();
    let before = at(-step); c.moveTo(-step, before);
    for (let x = 0; x <= W + step; x += step) { const y = at(x); c.quadraticCurveTo(x - step, before, x - step / 2, (before + y) / 2); before = y; }
    c.stroke();
    if (i % 6 === 2) { // a light runs along some of them
      const head = ((phase * .55 + i * .137) % 1.3) * W;
      c.lineWidth = 2.2; c.beginPath();
      for (let k = 0; k <= 8; k++) c.lineTo(head - k * 12, at(head - k * 12));
      c.stroke(); c.lineWidth = 1;
    }
  }
  return light(s) * .5 + light(s.slice(3)) * .5 < 128;
}
