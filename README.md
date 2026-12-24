# Dyna's website

https://shashwat-gupta57.github.io/Dyna/

Plain HTML, CSS and JavaScript: no build, no packages, nothing loaded from elsewhere. It lives on the branch `web`; the branch `gh-pages` holds only this folder and is what GitHub Pages shows.

| File | What it does |
|---|---|
| `index.html` | Every scene and everything the island can show. A scene's `data-steps` says which of it comes at which scroll progress, `data-at` its time of the day |
| `main.js` | The one island (`frame`, with the app's springs), the menu at the top edge, and what can be clicked |
| `sky.js` | The background: colours and lines of each scene. The lines must never cross: keep their width factor above 0 |
| `night.js` | The eleven sleep animations in small |
| `style.css` | Everything else that moves |

See it here: any static server in this folder, such as `npx serve web`.

Publish, after committing on `web`:

```
git push origin web
git subtree push --prefix web origin gh-pages
```

Font: Mona Sans (`assets/MONA-SANS-OFL.txt`). Icons: Lucide, ISC licence.
