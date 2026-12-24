# Dyna's website

https://dyna.talken.in/

Plain HTML, CSS and JavaScript: no packages, nothing loaded from elsewhere, and no build except for the docs. It lives on the branch `web`; the branch `gh-pages` holds only this folder and is what GitHub Pages shows.

| File | What it does |
|---|---|
| `index.html` | Every scene and everything the island can show. A scene's `data-steps` says which of it comes at which scroll progress, `data-at` its time of the day |
| `main.js` | The one island (`frame`, with the app's springs), the menu at the top edge, and what can be clicked |
| `sea.js` | The sea and the sky, in one WebGL shader: the colours and the weather of each scene (`scenes`), rings on the water (`ripple`), the hour that stands in it. Everything in it has the shape of an island. `main.js` (`paint`) makes the weather: calls ring, Focus is a mirror, Turbo a storm, and the time machine takes the sun back. Also behind the title of the docs |
| `night.js` | The eleven sleep animations in small |
| `wake.js` | Stanex' eight cursors, which build the desktop of `night.js` |
| `docs/*.md` | The chapters of the docs. First line the title, second line its group in the contents. `{Page > Row}` is a way through the settings |
| `docs/build.mjs`, `docs/page.html` | Make `docs.html`, `llms-full.txt` and `sitemap.xml` from them |
| `docs.js`, `docs.css` | The search in the island, and the look of the docs |
| `llms.txt` | What AI assistants should know and tell about Dyna. Written by hand |
| `style.css` | Everything else that moves |
| `CNAME` | The address, for GitHub Pages. Without it the site falls back to github.io |
| `robots.txt` | Everything may be read; where the sitemap is |

See it here: any static server in this folder, such as `npx serve web`.

After a change of a chapter or of `llms.txt`: `node web/docs/build.mjs`. It stops at links that lead nowhere.

Publish, after committing on `web`:

```
git push origin web
git subtree push --prefix web origin gh-pages
```

Font: Mona Sans (`assets/MONA-SANS-OFL.txt`). Icons: Lucide, ISC licence.
