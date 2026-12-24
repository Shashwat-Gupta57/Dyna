// The sea the island lives in, in one shader. Everything in it has the island's shape: the glints on the water, the reflections, the clouds.
const canvas = document.getElementById("sea");
const gl = canvas.getContext("webgl", { alpha: false, antialias: false, powerPreference: "low-power" });

// The colours of the day: sky above, sky at the horizon, sun, clouds, sea at the horizon, sea in front, glints on it.
// Then: where the horizon is, the sun's place across and above the horizon (in heights of the page), its size, clouds, stars,
// swell, how broken the water is (0 is a mirror), its speed, glints, and 1 where words in the sky are light.
export const scenes = {
  hello:   ["#9fd0ff", "#ffe9dc", "#ff4326", "#fff6ef", "#2458f5", "#0a1f8f", "#8fb8ff", .60, .50, .06, .27, .9, 0, .25, .8, 1.0, .75, 0],
  music:   ["#ffd23f", "#fff0b8", "#ff5a36", "#fff7d6", "#8a35ff", "#3a0b9e", "#ffb3f0", .80, .16, .52, .13, .7, 0, .55, 1., 1.6, .90, 0],
  read:    ["#bff0e2", "#f3ffe6", "#ffb700", "#ffffff", "#00a58e", "#00483f", "#b6ffe4", .80, .82, .60, .10, .9, 0, .20, .8, .9, .70, 0],
  call:    ["#dff5c9", "#fbffe8", "#ffcc00", "#ffffff", "#10b455", "#04552d", "#c6ff8f", .80, .50, .66, .09, .5, 0, .25, .8, 1.0, .60, 0],
  focus:   ["#dfe5ee", "#fbfcfe", "#ffffff", "#ffffff", "#cdd7e5", "#93a5bd", "#ffffff", .66, .50, .30, .16, .0, 0, .00, .0, .15, .10, 0],
  send:    ["#ffc56b", "#fff0c4", "#ff4d1a", "#fff8e4", "#12a5dd", "#064f86", "#d9f6ff", .78, .30, .40, .12, .8, 0, .35, .9, 1.2, .85, 0],
  panel:   ["#ff7a3d", "#ffcf87", "#e8112d", "#ffb26b", "#b5123f", "#4f052b", "#ffb08a", .82, .24, .12, .20, .7, 0, .35, .9, 1.0, .85, 0],
  places:  ["#8d2f96", "#ff8d5c", "#ffe07a", "#d0588c", "#5a1a85", "#1f0745", "#ff9d7a", .84, .50, -.02, .22, .8, .15, .3, .9, .9, .85, 1],
  machine: ["#1b1457", "#7a3da6", "#ffb199", "#43268a", "#2c1c80", "#0d0836", "#b48cff", .86, .86, -.16, .14, .7, .6, .3, .9, .9, .75, 1],
  more:    ["#050a2b", "#1f3190", "#fff3cf", "#142069", "#0f1c6e", "#040824", "#5d7dff", .82, .80, .58, .055, .5, 1, .25, .9, .8, .65, 1],
  sleep:   ["#010208", "#0a1138", "#e9ecff", "#070d2b", "#070d33", "#010208", "#3a4c9e", .88, .12, .74, .03, .3, 1, .06, .5, .3, .35, 1],
  wake:    ["#07040f", "#4a1a3c", "#ff4326", "#1f0c2b", "#2a0f3d", "#05020b", "#ff8a6b", .86, .50, -.10, .12, .4, .5, .15, .8, .6, .60, 1],
  get:     ["#ffb38a", "#fff0d9", "#ff3a1f", "#fff8ee", "#2458f5", "#071563", "#9cc0ff", .60, .50, .12, .32, .9, 0, .25, .8, 1.0, .75, 0], // the next morning
};
const hex = h => [1, 3, 5].map(i => parseInt(h.slice(i, i + 2), 16) / 255);
const keys = Object.fromEntries(Object.entries(scenes).map(([id, s]) => [id, [...s.slice(0, 7).flatMap(hex), ...s.slice(7)]]));
const mix = (a, b, t) => a.map((v, i) => v + (b[i] - v) * t);
export { hex, mix };
/** The look of the page between two scenes. */
export const between = (from, to, t) => mix(keys[from], keys[to], t * t * (3 - 2 * t));
export const css = (v, i, white = 0) => `rgb(${[0, 1, 2].map(k => (v[i + k] + (1 - v[i + k]) * white) * 255 | 0).join(" ")})`;

const code = `precision highp float;
uniform vec2 size; uniform float time, flow, horizon, clouds, stars, swell, chop, dens, deep, flash, look, hush;
uniform vec3 top, low, sunC, cloudC, far, near, glint, tint, isleC;
uniform vec3 sun;   // across, above the horizon, radius; px
uniform vec4 isle;  // middle, half width, its bottom and top above the horizon; px
uniform vec2 mouse;
uniform sampler2D word; uniform vec4 hour; // the time of the day in letters: its left, width, height above the horizon in px, and how clear
uniform vec4 ring[6]; uniform vec3 ringC[6]; // across, below the horizon (heights), age, strength
const float C = 15., L = .115;
float h1(float n) { return fract(sin(mod(n, 7919.) * 127.1) * 43758.547); }
float h2(vec2 p) { return fract(sin(dot(mod(p, 1733.), vec2(127.1, 311.7))) * 43758.547); }
float pill(vec2 p, float half_, float r) { p.x = max(abs(p.x) - max(half_ - r, 0.), 0.); return length(p) - r; }
float ink(float d) { return clamp(.5 - d, 0., 1.); }

float letters(vec2 p, float h) {
  vec2 q = vec2((p.x - hour.x) / hour.y, 1. - (h + hour.z * .16 - p.y) / hour.z);
  return q.x < 0. || q.x > 1. || q.y < 0. || q.y > 1. || hour.w < .01 ? 0. : texture2D(word, q).a * hour.w;
}
vec3 sky(vec2 p, float h) {
  float up = clamp(p.y / max(h, 1.), 0., 1.);
  vec3 c = mix(top, low, pow(up, 1.25));
  if (stars > .01) {
    vec2 g = floor(p / 46.), f = p - (g + .5) * 46.; float n = h2(g);
    f -= (vec2(h2(g + 7.), h2(g + 13.)) - .5) * 30.;
    c += stars * step(.72, n) * (1. - up * .8) * ink(pill(f, 1. + 3.5 * step(.96, n), 1.)) * (.55 + .45 * sin(time * (.4 + n) + n * 40.));
  }
  c = mix(c, cloudC, letters(p, h) * .62);
  float d = length(vec2(p.x - sun.x, h - p.y - sun.y)) - sun.z;
  c = mix(c, sunC, ink(d));
  c += sunC * .16 * exp(-max(d, 0.) / (sun.z * .9 + 1.)) * (1. - ink(d)) * (1. - stars * .5);
  c = min(c, 1.);
  // Clouds: stacks of islands, as the mist in old prints.
  for (int i = 0; i < 6; i++) {
    float n = float(i), w = size.y * (.17 + .16 * h1(n + 3.)), r = size.y * (.010 + .008 * h1(n + 5.)), span = size.x + w * 5.;
    vec2 at = vec2(mod(h1(n + 1.) * span + time * (3. + 5. * h1(n)) - look * (10. + 24. * h1(n)), span) - w * 2.5, h * (.10 + .15 * n + .05 * h1(n + 9.)));
    vec2 q = p - at;
    float s = min(pill(q, w, r), min(pill(q - vec2(w * .55, r * 2.), w * .8, r), pill(q - vec2(-w * .35, -r * 2.), w * .55, r)));
    c = mix(c, cloudC, ink(s) * clouds * .62);
  }
  return c;
}

void main() {
  vec2 p = vec2(gl_FragCoord.x, size.y - gl_FragCoord.y);
  float wave = sin(p.x / size.y * 5. + time * 1.1) * .6 + sin(p.x / size.y * 11. - time * 1.7) * .4;
  float h = horizon + wave * swell * size.y * .012;
  if (p.y < h) { gl_FragColor = vec4(sky(p, h) + flash * tint * .22 * p.y / h, 1.); return; }

  float d0 = p.y - h, d = d0;
  // The water rises and falls, more in front.
  d += (sin(p.x / size.y * 3.3 + time * .9 + d0 / size.y * 9.) + sin(p.x / size.y * 7.1 - time * 1.3)) * swell * d0 * .055;
  d = max(d, 0.);
  // The mouse pushes a dent into it.
  vec2 m = p - mouse; float near1 = exp(-(m.x * m.x + m.y * m.y * 5.) / (size.y * size.y * .016)) * step(h, mouse.y);
  float lift = 0.; vec3 lit = vec3(0.);
  float Z = 1. / (d0 / size.y + .045), X = (p.x - size.x * .5) / size.y * Z;
  for (int i = 0; i < 6; i++) {
    if (ring[i].w < .01) continue;
    float z = 1. / (ring[i].y + .045), x = (ring[i].x - size.x * .5) / size.y * z, r = length(vec2(X - x, (Z - z) * 1.1)), at = ring[i].z * 2.6;
    float b = exp(-pow((r - at) / (.22 + at * .07), 2.)) * ring[i].w * exp(-ring[i].z * .55) * smoothstep(0., .12, ring[i].z);
    lift += b; lit += ringC[i] * b;
  }
  lift = min(lift, 1.4);
  d += lift * d0 * .05;

  // Rows, each a little higher than the one behind it, that drift toward us.
  float v = log(1. + d / C) / L - flow, i = floor(v), f = v - i, dc = C * (exp((i + .5 + flow) * L) - 1.), hi = (max(dc, 0.) + C) * L;
  float depth = clamp(d0 / (size.y * .5), 0., 1.), y = (f - .5) * hi;
  vec3 sea = mix(far, near, pow(depth, .7));
  sea = mix(sea, near * .45, clamp((d0 - size.y * .55) / (size.y * 1.6), 0., 1.) * deep);
  vec3 c = sea;

  // Shadows and glints: islands that grow and shrink.
  float show = 1. - smoothstep(.45, 1.0, d0 / size.y) * deep;
  float n = h1(i + 11.), cw = hi * mix(7., 13., n), x = p.x + n * 900. + sin(time * .13 + n * 6.) * cw * .5;
  float j = floor(x / cw), k = h2(vec2(i, j)), px = x - (j + .5) * cw, life = sin(time * (.35 + k * .5) + k * 40.);
  c = mix(c, near, ink(pill(vec2(px, y), cw * .47 * smoothstep(-.6, .7, life), hi * .30)) * step(-.3, life) * .55 * min(1., chop * 1.4) * show);
  float cw2 = hi * mix(5., 10., k * 0. + h1(i + 57.)), x2 = p.x + h1(i + 31.) * 700. - sin(time * .17 + n * 9.) * cw2 * .4;
  float j2 = floor(x2 / cw2), k2 = h2(vec2(i + 401., j2)), life2 = sin(time * (.5 + k2 * .7) + k2 * 50.) + (dens - 1.) * 1.1 + lift * 2.2 + near1 * 1.5;
  float g = ink(pill(vec2(x2 - (j2 + .5) * cw2, y), cw2 * .44 * smoothstep(.1, 1.1, life2), hi * .20));
  g *= step(hi * .2, cw2 * .44 * smoothstep(.1, 1.1, life2));
  float by = exp(-abs(p.x - isle.x) / (isle.y * 1.5 + 40.)) * exp(-d0 / (size.y * .5));
  vec3 gc = mix(glint, tint, clamp(by * 1.3, 0., 1.));
  if (lift > .02) gc = mix(gc, lit / max(lift, .02), min(1., lift * 1.6));
  c = mix(c, gc, g * mix(.75, .32, depth) * show * max(min(chop * 2., 1.), lift));

  // Reflections, cut into islands by the water, and whole when it is still.
  float K = max(1., horizon * .95 / max(size.y - horizon, size.y * .25)), up = dc * K, still = 1. - smoothstep(0., .5, chop);
  float jag = (h1(i + 3.) - .5 + .5 * sin(time * (.8 + n) + n * 30.)) * chop;
  float s = up - sun.y, chord = sqrt(max(0., sun.z * sun.z - s * s)), tail = sun.z * .75 * exp(-max(0., up - max(sun.y, 0.)) / (sun.z * 1.6 + size.y * .1)) * step(0., s) * chop;
  float half_ = max(chord, tail) * (1. + jag * .55);
  if (half_ > hi * .3 && sun.y + sun.z > 0.) c = mix(c, sunC, ink(pill(vec2(p.x - sun.x - jag * hi * 1.5, y), half_, hi * .36)) * mix(.95, .7, depth) * (1. - hush * smoothstep(.12, .3, depth)) * show * (1. - still));
  c = mix(c, mix(cloudC, sea, .35), letters(vec2(p.x + jag * hi * 2., h - max(0., up * .8)), h) * ink(abs(y) - hi * .34) * .6 * show * (1. - still));
  float mid = (isle.z + isle.w) * .5, tall = (isle.w - isle.z) * .5, r = min(tall, isle.y), a = abs(up - mid);
  if (a < tall + hi * .4) {
    float e = max(0., min(a, tall) - (tall - r)), w = isle.y - r + sqrt(max(0., r * r - e * e));
    c = mix(c, isleC, ink(pill(vec2(p.x - isle.x - jag * hi * 1.2, y), w * (1. + jag * .22), hi * .40)) * .88 * show * (1. - still));
  }
  c = mix(c, lit / max(lift, .02), min(1., lift * 1.3) * ink(abs(y) - hi * .26) * smoothstep(.12, .3, lift)); // rings on the water
  if (still > .01) {
    vec2 q = vec2(p.x, h - d0 * K); vec3 glass = mix(sky(q, h), sea, .35 + .3 * depth);
    vec2 b = vec2(p.x - isle.x, d0 * K - mid); b = abs(b) - vec2(isle.y - r, tall - r);
    glass = mix(glass, isleC, ink(length(max(b, 0.)) + min(max(b.x, b.y), 0.) - r) * .8);
    glass += lift * .25;
    c = mix(c, glass, still);
  }
  c = mix(c, low, .5 * exp(-d0 / (size.y * .012)) * (1. - deep * .5)); // the far edge of the sea is pale
  // Down there, what Dyna has seen sinks: small islands, on their way to the bottom.
  if (deep > .01) for (int k = 0; k < 3; k++) {
    float n = float(k), s = size.y * (.13 + .07 * n); vec2 q = vec2(p.x + n * 317., d0 - time * size.y * (.012 + .010 * n)), g = floor(q / s); float a = h2(g + n * 57.);
    q = q - (g + .5) * s - (vec2(h2(g + 3.), h2(g + 5.)) - .5) * s * .5; float t = sin(time * (.3 + a * .4) + a * 50.) * .35; q = mat2(cos(t), sin(t), -sin(t), cos(t)) * q;
    c = mix(c, glint, ink(pill(q, s * (.10 + .10 * a), s * .045)) * step(.62, a) * deep * smoothstep(.55, 1.1, d0 / size.y) * (.16 + .10 * n));
  }
  gl_FragColor = vec4(c + flash * tint * .18, 1.);
}`;

let W = 0, H = 0, D = 1, at = {}, clock = 0, flow = 0, slow = 0, sharp = 1, given = null;
if (gl) {
  const make = (type, text) => { const s = gl.createShader(type); gl.shaderSource(s, text); gl.compileShader(s); return s; };
  const program = gl.createProgram();
  gl.attachShader(program, make(gl.VERTEX_SHADER, "attribute vec2 p; void main() { gl_Position = vec4(p, 0., 1.); }"));
  gl.attachShader(program, make(gl.FRAGMENT_SHADER, code)); gl.linkProgram(program);
  if (!gl.getProgramParameter(program, gl.LINK_STATUS)) console.error(gl.getShaderInfoLog(gl.getAttachedShaders(program)[1]) || gl.getProgramInfoLog(program));
  gl.useProgram(program); gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer());
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW);
  gl.enableVertexAttribArray(0); gl.bindAttribLocation(program, 0, "p"); gl.vertexAttribPointer(gl.getAttribLocation(program, "p"), 2, gl.FLOAT, false, 0, 0);
  for (const name of "size time flow horizon clouds stars swell chop dens deep flash look hush top low sunC cloudC far near glint tint isleC sun isle mouse ring ringC word hour".split(" ")) at[name] = gl.getUniformLocation(program, name);
}

export function size(w = innerWidth, h = innerHeight) {
  (given = [w, h], W = w, H = h, D = Math.min(devicePixelRatio || 1, 1.5) * sharp);
  (canvas.width = Math.round(W * D), canvas.height = Math.round(H * D));
  gl?.viewport(0, 0, canvas.width, canvas.height);
}

// The hour is written once a minute and handed to the shader.
const page = document.createElement("canvas"), ink = page.getContext("2d"), wide = 1536, tall = 440; (page.width = wide, page.height = tall);
let written = "", word;
function write(text) {
  if (text === written) return; written = text;
  ink.clearRect(0, 0, wide, tall); ink.font = "860 520px 'Mona Sans', sans-serif"; ink.fontStretch = "expanded"; ink.fillStyle = "#fff"; ink.textBaseline = "alphabetic"; ink.letterSpacing = "-26px";
  const w = ink.measureText("00:00").width; ink.save(); ink.scale(wide * .985 / w, 1.13); ink.textAlign = "center"; ink.fillText(text, w / 2 + 6, tall / 1.13 - 6); ink.restore();
  if (!word) { word = gl.createTexture(); gl.bindTexture(gl.TEXTURE_2D, word); for (const [k, v] of [[gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE], [gl.TEXTURE_MIN_FILTER, gl.LINEAR]]) gl.texParameteri(gl.TEXTURE_2D, k, v); }
  gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, page);
}

const rings = [];
/** Something touches the water: across and down the page in px, how hard, and its light. */
export function ripple(x, y, strength = 1, colour = [1, 1, 1]) { rings.unshift({ x, y, strength, colour, age: 0 }); rings.length = Math.min(rings.length, 6); }

/**
 * v: a look from between(). isle: its box on the page, colour and light. more: what the scene does to the weather.
 * @returns the horizon, in px
 */
export function draw(v, dt, { isle, mouse, scroll = 0, horizon = v[21] * H, back = [.043, .043, .047], tint = [1, 1, 1], flash = 0, swell = v[27], chop = v[28], speed = v[29], deep = 0, hour = "", clear = 0 }) {
  clock += dt; flow += dt * speed * .42; rings.forEach(r => r.age += dt);
  while (rings.length && rings.at(-1).age > 7) rings.pop();
  if (!gl) return plain(v, horizon);
  // Too much for this PC: fewer pixels.
  if (dt > .024 && dt < .05) { if (++slow > 50 && sharp > .5) { sharp *= .8; slow = 0; size(...given); } } else if (slow > 0) slow -= .5;
  const f = (n, ...a) => gl[`uniform${a.length}f`](at[n], ...a);
  f("size", W * D, H * D); f("time", clock); f("flow", flow); f("horizon", horizon * D); f("look", scroll * .12 * D); f("hush", W < 861 ? .62 : 0); // on a phone the words lie on it
  ["top", "low", "sunC", "cloudC", "far", "near", "glint"].forEach((n, i) => f(n, v[i * 3], v[i * 3 + 1], v[i * 3 + 2]));
  f("tint", ...tint); f("isleC", ...back);
  f("sun", v[22] * W * D, v[23] * H * D, Math.min(v[24] * H, W * .37) * D); f("clouds", v[25]); f("stars", v[26]);
  f("swell", swell); f("chop", chop); f("dens", v[30]); f("deep", deep); f("flash", flash);
  f("isle", isle.x * D, isle.w / 2 * D, (horizon - isle.y - isle.h) * D, (horizon - isle.y) * D);
  if (clear > .01) write(hour);
  const long = Math.min(W * .92, H * 2.1); f("hour", (W - long) / 2 * D, long * D, long / 3.5 * D, clear);
  f("mouse", mouse.x * W * D, mouse.y * H * D);
  const a = new Float32Array(24), b = new Float32Array(18);
  rings.forEach((r, i) => { a.set([r.x * D, Math.max(.02, (r.y - horizon) / H), r.age, r.strength], i * 4); b.set(r.colour, i * 3); });
  gl.uniform4fv(at.ring, a); gl.uniform3fv(at.ringC, b);
  gl.drawArrays(gl.TRIANGLES, 0, 3);
  return horizon;
}

/** Without WebGL: the same colours, and the sun. */
function plain(v, horizon) {
  const c = canvas.getContext("2d"); if (!c) return horizon;
  c.setTransform(D, 0, 0, D, 0, 0);
  const band = (y, h, a, b) => { const g = c.createLinearGradient(0, y, 0, y + h); g.addColorStop(0, css(v, a)); g.addColorStop(1, css(v, b)); c.fillStyle = g; c.fillRect(0, y, W, h); };
  band(0, Math.max(1, horizon), 0, 3);
  c.fillStyle = css(v, 6); c.beginPath(); c.arc(v[22] * W, horizon - v[23] * H, v[24] * H, 0, 7); c.fill();
  band(horizon, Math.max(1, H - horizon), 12, 15);
  return horizon;
}
