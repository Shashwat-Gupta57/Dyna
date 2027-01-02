// Collects what the tabs play and passes it to Dyna on this PC, through the small program Dyna installed for that.
// Nothing is sent anywhere else. Only the covers are loaded, from where the page has them.
const pages = new Map(); // id -> { port, state, tab, frame, art: the cover Dyna has }
const calls = new Map(); // tab id -> { port, call, photo, ready: signed in and awake, notices: it tells of messages }: WhatsApp Web's tabs
let dialing = null; // { name, video }: to be called once a WhatsApp Web tab is there
let dyna = null, waiting = null;

function connect() {
  clearTimeout(waiting);
  waiting = null;
  if (dyna) return;
  dyna = chrome.runtime.connectNative('com.dyna.media');
  dyna.onMessage.addListener(m => {
    if (m.type === 'hello') {
      // Dyna has just started, or this has.
      dyna.postMessage({ type: 'browser', version: chrome.runtime.getManifest().version }); // it is here, and Dyna sees whether it is an old one
      for (const [id, page] of pages) {
        page.art = undefined;
        tell(id);
      }
      tellWhatsApp();
      for (const [tab, known] of calls) tellCall(tab, known);
    } else if (m.type === 'do') pages.get(m.id)?.port.postMessage({ what: m.what, to: m.to });
    else if (m.type === 'webshow') showWhatsApp(m.url);
    else if (m.type === 'webdial') {
      const known = calls.values().next().value;
      if (known) known.port.postMessage({ dial: m.name, video: m.video });
      else {
        // In the background: WhatsApp Web asks for nothing to call someone.
        dialing = { name: m.name, video: m.video };
        chrome.tabs.create({ url: 'https://web.whatsapp.com/', active: false });
      }
    }
    else if (m.type === 'calldo') {
      const known = calls.get(Number(m.id));
      if (!known) return;
      known.port.postMessage({ what: m.what });
      // Its window and tab come to the front, for whatever can only be done there.
      if (m.what === 'show') chrome.tabs.update(known.tab, { active: true }).then(tab => chrome.windows.update(tab.windowId, { focused: true })).catch(() => { });
    }
  });
  dyna.onDisconnect.addListener(() => {
    void chrome.runtime.lastError; // Dyna isn't installed, or was removed
    dyna = null;
    if (pages.size > 0 || calls.size > 0) waiting = setTimeout(connect, 10000);
  });
}

/** The tab of WhatsApp Web comes to the front, with its window. A tab the browser has put to sleep is found by its address; without any, the page is opened. */
async function showWhatsApp(url) {
  const known = [...calls.values()].reverse();
  const tab = (known.find(c => c.ready) ?? known[0])?.tab ?? (await chrome.tabs.query({ url: 'https://web.whatsapp.com/*' }))[0]?.id;
  try {
    const { windowId } = await chrome.tabs.update(tab, { active: true });
    await chrome.windows.update(windowId, { focused: true });
  } catch {
    if (/^https?:/.test(url)) await chrome.tabs.create({ url }).catch(() => chrome.windows.create({ url }));
  }
}

/** Without anything to play, nothing has to run. */
function rest() {
  if (pages.size > 0 || calls.size > 0) return; // with WhatsApp Web open, Dyna may want to call someone
  clearTimeout(waiting);
  waiting = setTimeout(() => {
    waiting = null;
    if (pages.size > 0 || calls.size > 0) return;
    dyna?.disconnect(); // doesn't call onDisconnect
    dyna = null;
  }, 5000);
}

async function tell(id) {
  const page = pages.get(id);
  if (!page || !dyna) return;
  const state = page.state;
  let { art, named, title, artist, page: name, ...rest } = state;
  // A player inside another page, and one without a cover, are known by their tab.
  if (!named || !art || page.frame > 0) {
    const tab = await chrome.tabs.get(page.tab).catch(() => null);
    if (!dyna || pages.get(id)?.state !== state) return; // something newer is being told
    if (!named && page.frame > 0 && tab?.title) [title, artist] = [tab.title.replace(/^\(\d+\) /, ''), new URL(tab.url).hostname.replace(/^www\./, '')];
    art ??= tab?.favIconUrl;
    if (page.frame > 0) name = tab?.title;
  }
  dyna.postMessage({ type: 'tab', id, title, artist, page: name, ...rest });
  if (art === page.art) return;
  page.art = art;
  const cover = await picture(art);
  if (pages.get(id) === page && page.art === art) dyna?.postMessage({ type: 'cover', id, data: cover });
}

/** Whether WhatsApp Web runs in this browser. Dyna's own rests meanwhile, or everything would ring twice. */
function tellWhatsApp() {
  const ready = [...calls.values()].filter(c => c.ready);
  dyna?.postMessage({ type: 'webwhatsapp', open: ready.length > 0, notices: ready.some(c => c.notices) });
}

/** Runs in the page: whether its messages come as notifications, by the browser's permission and WhatsApp's own switch. */
async function givesNotices() {
  if (Notification.permission !== 'granted') return false;
  for (let i = 0; i < 10; i++) {
    try {
      const mute = require('WAWebMuteCollection').MuteCollection;
      if (mute.isGlobalSettingsRestored()) return mute.getGlobalNotificationsEnabled() !== false;
    } catch { return true; } // WhatsApp has changed: the permission has to do
    await new Promise(done => setTimeout(done, 1000));
  }
  return true;
}

/** The page says it is ready, wants a code from the phone, or is put to sleep. "loading" after "ready" is only another view in it. */
async function sign(tab, known, state) {
  if (state === 'loading') return;
  known.ready = state === 'ready';
  // shortcut: read when the page gets ready, so the switch changed later counts after a reload of the page
  if (known.ready) known.notices = await chrome.scripting.executeScript({ target: { tabId: tab }, world: 'MAIN', func: givesNotices }).then(([r]) => r.result !== false, () => true);
  if (calls.get(tab) === known) tellWhatsApp();
}

/** The call of a WhatsApp Web tab, and the caller's picture once it is known. */
async function tellCall(tab, known) {
  if (!dyna) return;
  dyna.postMessage({ type: 'webcall', id: String(tab), call: known.call });
  if (!known.call || known.photo === known.shown) return;
  known.shown = known.photo;
  const data = await picture(known.photo);
  if (calls.get(tab) === known && known.shown === known.photo) dyna?.postMessage({ type: 'webcallphoto', id: String(tab), data });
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
  // WhatsApp Web: its calls, and its call parts for Dyna's call notes.
  if (port.name === 'call') {
    const tab = port.sender.tab.id, known = { port, tab, call: null, photo: null, shown: undefined };
    calls.set(tab, known);
    if (dialing) {
      port.postMessage({ dial: dialing.name, video: dialing.video });
      dialing = null;
    }
    port.onMessage.addListener(m => {
      connect();
      if (typeof m?.frame === 'string') return dyna?.postMessage({ type: 'webcallframe', id: String(tab), data: m.frame.slice(0, 400000) });
      if (typeof m?.state === 'string') sign(tab, known, m.state);
      if (typeof m?.notes === 'string') dyna?.postMessage({ type: 'callnotes', text: m.notes.slice(0, 20000) });
      // It couldn't be done there, so the tab is shown, with the search as far as it got.
      if (m.dialed === false) chrome.tabs.update(tab, { active: true }).then(t => chrome.windows.update(t.windowId, { focused: true })).catch(() => { });
      if ('call' in m) {
        known.call = m.call;
        known.photo = m.photo;
        tellCall(tab, known);
      }
      rest();
    });
    port.onDisconnect.addListener(() => {
      if (calls.get(tab)?.port !== port) return;
      calls.delete(tab);
      tellWhatsApp(); // with the last one gone, Dyna's own starts again
      if (known.call) dyna?.postMessage({ type: 'webcall', id: String(tab), call: null });
      rest();
    });
    return;
  }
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

/** So that Dyna knows it is there. */
function greet() {
  connect();
  rest();
}
chrome.runtime.onStartup.addListener(greet);
chrome.runtime.onInstalled.addListener(async () => {
  greet();
  // Tabs that were open before.
  for (const tab of await chrome.tabs.query({ url: ['http://*/*', 'https://*/*'] })) {
    const target = { tabId: tab.id, allFrames: true };
    try {
      await chrome.scripting.executeScript({ target, files: ['relay.js'] });
      await chrome.scripting.executeScript({ target, files: ['page.js'], world: 'MAIN' });
      if (tab.url?.startsWith('https://web.whatsapp.com/')) await chrome.scripting.executeScript({ target: { tabId: tab.id }, files: ['calls.js'] });
    } catch { } // pages no extension may touch
  }
});
