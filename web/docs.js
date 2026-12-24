import * as sea from "./sea.js";
// The search answers from the page itself: each table row, and each part under a heading, is one answer.
const $ = (s, from = document) => from.querySelector(s), $$ = (s, from = document) => [...from.querySelectorAll(s)];
const box = $("#ask"), input = $("input", box), list = $("#found");
const same = { color: "colour", colors: "colour", center: "centre", customize: "customis", customise: "customis", theme: "accent", screenshot: "snipper", record: "snipper", remove: "uninstall", exit: "quit", stop: "quit off", turn: "switch", startup: "start", spotify: "music", song: "music song", songs: "music song", youtube: "youtube", ram: "memory", cpu: "processor", pc: "", virus: "protected signed", otp: "one-time", dnd: "focus", android: "phone", iphone: "phone" };
const small = new Set("a an and the to i do how can my it is of in on for with me you what where when does make get set want dyna dyna's".split(" "));
const plain = s => s.toLowerCase().replace(/[’']/g, "'").replace(/\s+/g, " ").trim();
const read = e => $$(".path", e).length ? [...e.childNodes].map(n => n.classList?.contains("path") ? $$("span", n).map(x => x.textContent).join(" › ") : n.nodeType === 1 ? read(n) : n.textContent).join("") : e.textContent;

const answers = [];
for (const chapter of $$(".chapter")) {
  const title = $("h2", chapter).textContent; let head = chapter, name = title, words = [];
  const add = () => { if (words.length) answers.push({ to: head, title: name, text: words.join(" "), where: name === title ? "" : title, weight: 1 }); words = []; };
  for (const e of [...chapter.children].slice(1)) {
    if (e.tagName === "H3") { add(); (head = e, name = e.textContent); continue; }
    if (!e.matches(".table")) { words.push(read(e)); continue; }
    for (const r of $$("tbody tr", e)) {
      const [first, ...rest] = [...r.children].map(read), last = $("thead th:last-child", e).textContent;
      if (last === "At first" && rest.at(-1)) rest.push(`At first: ${rest.pop()}`);
      answers.push({ to: r, near: head, title: first, text: rest.filter(Boolean).join(". "), where: `${title}${name === title ? "" : `, ${name}`}`, weight: { how: 1.6, settings: 1.1 }[chapter.id] ?? .75 });
    }
  }
  add();
}
for (const a of answers) (a.t = plain(a.title), a.all = plain(`${a.title} ${a.text} ${a.where}`));

/** The best answers for what was typed. A word that few answers have counts more: ringtone more than change. */
function find(question) {
  const asked = plain(question).split(/[^a-z0-9'%+-]+/).filter(w => w && !small.has(w));
  if (!asked.length) return [];
  const terms = asked.map(w => [w, ...(same[w] ?? "").split(" ").filter(Boolean)].map(x => x.length > 4 ? x.replace(/(ing|es|s|ed)$/, "") : x));
  const has = (s, w) => { const i = s.indexOf(w); return i < 0 ? 0 : i === 0 || /[^a-z0-9]/.test(s[i - 1]) ? 1 : .25; };
  const worth = terms.map(t => Math.log(1 + answers.length / (1 + answers.filter(a => t.some(w => has(a.all, w) === 1)).length)));
  return answers.map(a => {
    let score = 0, hit = 0;
    terms.forEach((t, n) => { const s = Math.max(...t.map((w, i) => (has(a.t, w) * 5 + has(a.all, w)) * (i ? .7 : 1))) * worth[n]; if (s) hit += worth[n]; score += s; });
    return { a, score: score * a.weight * (hit / worth.reduce((x, y) => x + y)) ** 2 / (1 + a.text.length / 1600) };
  }).filter(x => x.score > .5).sort((x, y) => y.score - x.score).slice(0, 7).map(x => x.a);
}

let at = 0, shown = [];
function show() {
  shown = find(input.value); at = 0;
  list.replaceChildren(...shown.map((a, i) => {
    const li = document.createElement("li"), link = document.createElement("a"), [b, s, w] = ["b", "span", "span"].map(t => document.createElement(t));
    li.role = "none"; link.role = "option"; link.id = `f${i}`; link.href = `#${(a.near ?? a.to).id}`; link.tabIndex = -1;
    b.textContent = a.title[0].toUpperCase() + a.title.slice(1); s.textContent = a.text.length > 170 ? a.text.slice(0, a.text.lastIndexOf(" ", 168)) + "…" : a.text; w.textContent = a.where; w.setAttribute("aria-hidden", "true");
    link.append(b, s, w); link.addEventListener("click", e => { e.preventDefault(); go(a); }); li.append(link); return li;
  }));
  if (!shown.length && input.value.trim().length > 2) { const li = document.createElement("li"); li.className = "none"; li.textContent = "Nothing found. Try one or two words, such as ringtone or battery."; list.append(li); }
  box.classList.toggle("has", !!list.children.length); input.setAttribute("aria-expanded", !!shown.length); mark();
}
function mark() { [...$$("a", list)].forEach((l, i) => { l.classList.toggle("at", i === at); l.setAttribute("aria-selected", i === at); if (i === at) l.scrollIntoView({ block: "nearest" }); }); shown.length ? input.setAttribute("aria-activedescendant", `f${at}`) : input.removeAttribute("aria-activedescendant"); }
function go(a) {
  history.pushState(null, "", `#${(a.near ?? a.to).id}`); input.blur();
  a.to.scrollIntoView({ block: a.to.tagName === "TR" ? "center" : "start" });
  a.to.animate?.([{ background: "#2447f526" }, { background: "#2447f526", offset: .5 }, { background: "#2447f500" }], 2600);
}
input.addEventListener("input", show); input.addEventListener("focus", show);
input.addEventListener("keydown", e => {
  if (e.key === "ArrowDown" || e.key === "ArrowUp") { e.preventDefault(); at = (at + (e.key === "ArrowDown" ? 1 : -1) + shown.length) % (shown.length || 1); mark(); }
  if (e.key === "Enter" && shown[at]) { e.preventDefault(); go(shown[at]); }
  if (e.key === "Escape") { input.value = ""; show(); input.blur(); }
});
list.addEventListener("pointerdown", e => e.preventDefault()); // the island stays open for the click
addEventListener("keydown", e => { if ((e.key === "/" || (e.key === "k" && (e.ctrlKey || e.metaKey))) && document.activeElement !== input) { e.preventDefault(); input.focus(); input.select(); } });

// The sea behind the title, as long as it is in sight.
const hall = $(".hall"), still = matchMedia("(prefers-reduced-motion: reduce)"), mouse = { x: .5, y: 0 };
let last = 0;
const shore = () => $(".lead", hall).offsetTop + $(".lead", hall).offsetHeight + 60;
const measure = () => sea.size(hall.clientWidth, hall.clientHeight);
const wave = now => {
  const b = box.getBoundingClientRect(), dt = still.matches ? 0 : Math.min(.05, (now - last) / 1000); last = now;
  const v = sea.between("hello", "hello", 0); (v[23] = .16, v[24] = .30);
  if (scrollY < hall.clientHeight) sea.draw(v, dt, { horizon: shore(), isle: { x: b.x + b.width / 2, y: b.y + scrollY, w: b.width, h: Math.min(b.height, 60) }, mouse, scroll: scrollY, tint: sea.hex("#30d158") });
  requestAnimationFrame(wave);
};
measure(); addEventListener("resize", measure); requestAnimationFrame(wave);
addEventListener("pointermove", e => { (mouse.x = e.clientX / hall.clientWidth, mouse.y = (e.clientY + scrollY) / hall.clientHeight); }, { passive: true });
hall.addEventListener("pointerdown", e => { if (!still.matches && e.clientY + scrollY > shore()) sea.ripple(e.clientX, e.clientY + scrollY, 1.1); });
input.addEventListener("input", () => { if (!still.matches) sea.ripple(hall.clientWidth / 2, shore() + 30, .5); }); // each letter is a drop

// Where one is in the contents.
const links = new Map($$(".contents a").map(a => [a.hash.slice(1), a]));
let here;
const look = () => {
  const c = $$(".chapter").findLast(s => s.getBoundingClientRect().top < innerHeight * .35) ?? $(".chapter"), a = links.get(c.id);
  if (a === here) return;
  here?.removeAttribute("aria-current"); a.setAttribute("aria-current", "true"); here = a;
  const n = $(".contents"); if (n.scrollHeight > n.clientHeight) n.scrollTo({ top: a.offsetTop - n.clientHeight / 2, behavior: "smooth" });
};
addEventListener("scroll", look, { passive: true }); look();
if (innerWidth <= 1000) { $(".contents").dataset.small = ""; $(".contents details").open = false; }
$(".contents").addEventListener("click", e => { if (e.target.closest("a") && innerWidth <= 1000) $(".contents details").open = false; });
