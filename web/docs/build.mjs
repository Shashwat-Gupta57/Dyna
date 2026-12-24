// Makes docs.html, llms-full.txt and sitemap.xml from the chapters here: node web/docs/build.mjs
import fs from "node:fs"; import path from "node:path"; import { fileURLToPath } from "node:url";
const here = path.dirname(fileURLToPath(import.meta.url)), out = path.join(here, ".."), site = "https://shashwat-gupta57.github.io/Dyna/";
const esc = s => s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");
const slug = s => s.toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, "");

/** **bold**, *italic*, `code`, [link](to) and {Settings > Page}. */
function inline(s) {
  const code = [];
  s = esc(s).replace(/`([^`]+)`/g, (_, c) => `\0${code.push(c) - 1}\0`);
  s = s.replace(/\{([^}]+)\}/g, (_, p) => `<span class="path">${p.split(" &gt; ").map(x => `<span>${x}</span>`).join("")}</span>`)
    .replace(/\[([^\]]+)\]\(([^)]+)\)/g, '<a href="$2">$1</a>').replace(/\*\*([^*]+)\*\*/g, "<b>$1</b>").replace(/\*([^*]+)\*/g, "<em>$1</em>");
  return s.replace(/\0(\d+)\0/g, (_, i) => `<code>${code[i]}</code>`);
}
function html(md, chapter) {
  const lines = md.split("\n"), h = []; let i = 0;
  const take = re => { const got = []; while (i < lines.length && re.test(lines[i])) got.push(lines[i++]); return got; };
  while (i < lines.length) {
    const l = lines[i];
    if (!l.trim()) i++;
    else if (l.startsWith("```")) { i++; const c = take(/^(?!```)/); i++; h.push(`<pre tabindex="0"><code>${esc(c.join("\n"))}</code></pre>`); }
    else if (l.startsWith("### ")) { const t = l.slice(4), id = `${chapter}-${slug(t)}`; h.push(`<h3 id="${id}"><a href="#${id}">${inline(t)}</a></h3>`); i++; }
    else if (l.startsWith("|")) {
      const [head, , ...rows] = take(/^\|/).map(r => r.replace(/^\||\|$/g, "").split("|").map(x => inline(x.trim())));
      h.push(`<div class="table"><table><thead><tr>${head.map(x => `<th scope="col">${x}</th>`).join("")}</tr></thead><tbody>${rows.map(r => `<tr>${r.map((x, n) => n ? `<td>${x}</td>` : `<th scope="row">${x}</th>`).join("")}</tr>`).join("\n")}</tbody></table></div>`);
    }
    else if (/^- /.test(l)) h.push(`<ul>${take(/^- /).map(x => `<li>${inline(x.slice(2))}</li>`).join("")}</ul>`);
    else if (/^\d+\. /.test(l)) h.push(`<ol>${take(/^\d+\. /).map(x => `<li>${inline(x.replace(/^\d+\. /, ""))}</li>`).join("")}</ol>`);
    else if (l.startsWith("> ")) h.push(`<p class="note">${inline(take(/^> /).map(x => x.slice(2)).join(" "))}</p>`);
    else h.push(`<p>${inline(take(/^(?!### |\||- |\d+\. |> |```)\S/).join(" "))}</p>`);
  }
  return h.join("\n");
}

const chapters = fs.readdirSync(here).filter(f => f.endsWith(".md")).sort().map(f => {
  const [title, group, ...rest] = fs.readFileSync(path.join(here, f), "utf8").replace(/\r/g, "").split("\n");
  return { id: f.slice(3, -3), title: title.slice(2), group: group.replace("group: ", ""), md: rest.join("\n").trim() };
});
const groups = [...new Set(chapters.map(c => c.group))];
const page = fs.readFileSync(path.join(here, "page.html"), "utf8")
  .replace("{{contents}}", groups.map(g => `<p>${g}</p><ul>${chapters.filter(c => c.group === g).map(c => `<li><a href="#${c.id}">${esc(c.title)}</a></li>`).join("")}</ul>`).join("\n"))
  .replace("{{chapters}}", chapters.map(c => `<section id="${c.id}" class="chapter"><h2>${esc(c.title)}</h2>\n${html(c.md, c.id)}\n</section>`).join("\n\n"));

// Every #link has to lead somewhere.
const ids = new Set([...page.matchAll(/ id="([^"]+)"/g)].map(m => m[1])), lost = [...page.matchAll(/href="#([^"]*)"/g)].map(m => m[1]).filter(x => !ids.has(x));
if (lost.length) { console.error("Links that lead nowhere:", lost); process.exit(1); }

fs.writeFileSync(path.join(out, "docs.html"), page);
fs.writeFileSync(path.join(out, "llms-full.txt"), fs.readFileSync(path.join(out, "llms.txt"), "utf8").trim() + "\n\n---\n\n# The whole documentation\n\nText in {braces} is the way through Dyna's settings: page, then section or row.\n\n"
  + chapters.map(c => `## ${c.title}\n${site}docs.html#${c.id}\n\n${c.md.replace(/\]\(#/g, `](${site}docs.html#`)}`).join("\n\n") + "\n");
fs.writeFileSync(path.join(out, "sitemap.xml"), `<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">\n${["", "docs.html", "llms.txt", "llms-full.txt"].map(p => `<url><loc>${site}${p}</loc></url>`).join("\n")}\n</urlset>\n`);
console.log(chapters.length, "chapters,", ids.size, "places to link to");
