// Collects what the tabs play and passes it to Dyna on this PC, through the small program Dyna installed for that.
// Nothing is sent anywhere else. Only the covers are loaded, from where the page has them.
const pages = new Map(); // id -> { port, state, tab, frame, art: the cover Dyna has }
let dyna = null, waiting = null;

const brands = navigator.userAgentData?.brands.map(b => b.brand) ?? [];
// The names these browsers have in Windows' media controls.
const browser = brands.includes('Microsoft Edge') ? 'MSEdge' : brands.includes('Brave') ? 'Brave' : 'Chrome';

function connect() {
  clearTimeout(waiting);
  waiting = null;
  if (dyna) return;
  dyna = chrome.runtime.connectNative('com.dyna.media');
  dyna.onMessage.addListener(m => {
    if (m.type === 'hello') {
      // Dyna has just started, or this has.
      dyna.postMessage({ type: 'browser', name: browser });
      for (const [id, page] of pages) {
        page.art = undefined;
        tell(id);
      }
    } else if (m.type === 'do') pages.get(m.id)?.port.postMessage({ what: m.what, to: m.to });
  });
  dyna.onDisconnect.addListener(() => {
    void chrome.runtime.lastError; // Dyna isn't installed, or was removed
    dyna = null;
    if (pages.size > 0) waiting = setTimeout(connect, 10000);
  });
}

/** Without anything to play, nothing has to run. */
function rest() {
  if (pages.size > 0) return;
  clearTimeout(waiting);
  waiting = setTimeout(() => {
    waiting = null;
    if (pages.size > 0) return;
    dyna?.disconnect(); // doesn't call onDisconnect
    dyna = null;
  }, 5000);
}

async function tell(id) {
  const page = pages.get(id);
  if (!page || !dyna) return;
  const state = page.state;
  let { art, named, title, artist, ...rest } = state;
  // A player inside another page, and one without a cover, are known by their tab.
  if (!named || !art) {
    const tab = await chrome.tabs.get(page.tab).catch(() => null);
    if (!dyna || pages.get(id)?.state !== state) return; // something newer is being told
    if (!named && page.frame > 0 && tab?.title) [title, artist] = [tab.title.replace(/^\(\d+\) /, ''), new URL(tab.url).hostname.replace(/^www\./, '')];
    art ??= tab?.favIconUrl;
  }
  dyna.postMessage({ type: 'tab', id, title, artist, ...rest });
  if (art === page.art) return;
  page.art = art;
  const cover = await picture(art);
  if (pages.get(id) === page && page.art === art) dyna?.postMessage({ type: 'cover', id, data: cover });
}

/** Small, and drawn anew, so that Dyna never gets a file from a website. */
async function picture(url) {
  if (!url || !/^(https:|data:image\/)/.test(url)) return null;
  try {
    const answer = await fetch(url, { credentials: 'omit' });
    if (!answer.ok) return null;
    const image = await createImageBitmap(await answer.blob());
    const height = 120, width = Math.min(400, Math.round(image.width * height / image.height));
    const canvas = new OffscreenCanvas(width, height);
    canvas.getContext('2d').drawImage(image, 0, 0, width, height);
    const bytes = new Uint8Array(await (await canvas.convertToBlob({ type: 'image/jpeg', quality: 0.88 })).arrayBuffer());
    return btoa(String.fromCharCode(...bytes));
  } catch { return null; }
}

chrome.runtime.onConnect.addListener(port => {
  const id = `${port.sender.tab.id}.${port.sender.frameId}`;
  const gone = () => {
    if (pages.get(id)?.port !== port) return;
    pages.delete(id);
    dyna?.postMessage({ type: 'gone', id });
    rest();
  };
  port.onMessage.addListener(state => {
    if (!state) return gone();
    const page = pages.get(id);
    // The same object for as long as the page is there, or a cover that is still loading would be lost.
    if (page?.port === port) page.state = state;
    else pages.set(id, { port, state, tab: port.sender.tab.id, frame: port.sender.frameId });
    connect();
    tell(id);
  });
  port.onDisconnect.addListener(gone);
});

chrome.runtime.onInstalled.addListener(async () => {
  connect(); // so that Dyna knows it is there
  rest();
  // Tabs that were open before.
  for (const tab of await chrome.tabs.query({ url: ['http://*/*', 'https://*/*'] })) {
    const target = { tabId: tab.id, allFrames: true };
    try {
      await chrome.scripting.executeScript({ target, files: ['relay.js'] });
      await chrome.scripting.executeScript({ target, files: ['page.js'], world: 'MAIN' });
    } catch { } // pages no extension may touch
  }
});
