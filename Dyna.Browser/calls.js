// On WhatsApp Web: tells Dyna of a call (who, ringing or talking, muted, its time) and presses the page's buttons when Dyna asks,
// so that the call can be in Dyna's island. Also notes how the call parts are built, for Dyna's call notes (calls.txt), which are only
// written when switched on in Dyna: words of call buttons, kinds of parts and their places; any other word, such as a name, becomes ….
(() => {
  if (globalThis.dynaCalls) return;
  globalThis.dynaCalls = true;
  const callish = /call|video|\bmic|mute|(^|[-_ ])end\b|decline|accept|answer|screen|share|speaker|camera|ringing|hang ?up|join|ignore/i;
  let port = null, last = '', waiting = 0;

  const words = el => (el.getAttribute('aria-label') || el.getAttribute('title') || el.textContent || '').trim();
  // Only these words are kept; any other word, such as a name, becomes …
  const vocabulary = /^(voice|video|calls?|accept|decline|answer|end|mute|unmute|microphone|mic|camera|turn|on|off|start|stop|share|sharing|screen|speakers?|hang|up|join|ignore|ringing|more|options|minimi[sz]e|maximi[sz]e|close|group|add|participants?|new|audio|cancel|leave|raise|hand|settings|full|exit|open|keypad|with|to|the|your|a)$/i;
  const told = text => `"${text.split(/\s+/).filter(Boolean).slice(0, 12).map(w => vocabulary.test(w.replace(/[^\p{L}]/gu, '')) ? w : '…').join(' ')}"`;

  /** What a part is, without what it says: its tag, role, data attributes and how much text it has. */
  function kind(el) {
    const data = [...el.attributes].filter(a => a.name.startsWith('data-') || a.name === 'role' || a.name === 'aria-modal').map(a => `${a.name}=${callish.test(a.value) || a.name === 'role' ? a.value : `(${a.value.length})`}`);
    const icon = el.querySelector(':scope > svg title, :scope > span > svg title')?.textContent;
    return `${el.tagName.toLowerCase()}${data.length ? `[${data.join(' ')}]` : ''}${icon ? ` icon ${told(icon)}` : ''}`;
  }

  /** What kind of label a video's track has: a camera's name, or an id or nothing, as a track from the call has. */
  function labelOf(video) {
    const label = video.srcObject?.getVideoTracks?.()[0]?.label ?? '';
    return !label ? 'none' : /\s/.test(label.trim()) ? 'name' : 'id'; // cameras are named in words; calls give ids
  }

  /** One's own camera: shown mirrored, or a device with a name. The other side's comes from the call. */
  function isOwn(video) {
    const track = video.srcObject?.getVideoTracks?.()[0];
    return /matrix\(-1/.test(getComputedStyle(video).transform) || !!track?.getSettings?.().deviceId && labelOf(video) === 'name';
  }

  /** A part and what is in it, a few levels down: kinds, pictures, and texts with names as …. */
  function outline(el, depth, lines) {
    if (depth > 7 || lines.length > 400) return;
    const own = [...el.childNodes].filter(n => n.nodeType === 3).map(n => n.textContent.trim()).join(' ').trim();
    const picture = el.tagName === 'IMG' ? ` img ${(el.currentSrc || el.src || '').replace(/^(\w+:\/\/[^/]+|blob:|data:).*/, '$1')} ${el.width}x${el.height}` : '';
    lines.push(`  ${'  '.repeat(depth + 1)}${kind(el)}${picture}${own ? ` text ${told(own)}` : ''}`);
    for (const child of el.children) outline(child, depth + 1, lines);
  }

  /** The call parts in one document, one line each. */
  function partsOf(document, lines) {
    const seen = new Set();
    for (const button of document.querySelectorAll('button,[role=button]')) {
      const text = words(button);
      if (!callish.test(text) || text.length > 60) continue;
      const box = button.getBoundingClientRect();
      if (box.width === 0) continue; // not shown
      const around = [];
      for (let up = button.parentElement, i = 0; up && i < 6; up = up.parentElement, i++) around.push(kind(up));
      lines.push(`  button ${told(text)} ${kind(button)}${button.disabled || button.getAttribute('aria-disabled') === 'true' ? ' disabled' : ''}${button.getAttribute('aria-pressed') ? ` pressed=${button.getAttribute('aria-pressed')}` : ''} at ${Math.round(box.x)},${Math.round(box.y)} ${Math.round(box.width)}x${Math.round(box.height)}`);
      const chain = around.join(' < ');
      if (!seen.has(chain)) { seen.add(chain); lines.push(`    in ${chain}`); }
    }
    // The card or screen of a call: around its buttons, three levels down, with names as …
    for (const bar of document.querySelectorAll('[role=toolbar]')) {
      if (![...bar.querySelectorAll('button,[role=button]')].some(b => callish.test(words(b)))) continue;
      let card = bar;
      for (let i = 0; i < 12 && card.parentElement && !card.querySelector('img'); i++) card = card.parentElement;
      lines.push('  around the call buttons:');
      outline(card, 0, lines);
    }
    // A running time, such as 0:05 or 01:02:03.
    for (const el of document.querySelectorAll('span,div')) if (el.childElementCount === 0 && /^\d{1,2}:\d{2}(:\d{2})?$/.test(el.textContent.trim())) {
      const around = [];
      for (let up = el.parentElement, i = 0; up && i < 5; up = up.parentElement, i++) around.push(kind(up));
      lines.push(`  time ${kind(el)} in ${around.join(' < ')}`);
    }
    for (const dialog of document.querySelectorAll('[role=dialog],[aria-modal=true]')) lines.push(`  dialog ${kind(dialog)} buttons ${dialog.querySelectorAll('button,[role=button]').length}`);
    for (const drawn of document.querySelectorAll('[data-testid^=voip-container] canvas')) { const box = drawn.getBoundingClientRect(); lines.push(`  canvas ${drawn.width}x${drawn.height} shown ${Math.round(box.width)}x${Math.round(box.height)} in ${kind(drawn.parentElement)}`); }
    for (const media of document.querySelectorAll('video,audio')) lines.push(`  ${media.tagName.toLowerCase()} ${media.paused ? 'paused' : 'playing'} ${media.videoWidth || 0}x${media.videoHeight || 0}${media.tagName === 'VIDEO' ? ` own=${isOwn(media)} stream=${!!media.srcObject} device=${!!media.srcObject?.getVideoTracks?.()[0]?.getSettings?.().deviceId} mirrored=${/matrix\(-1/.test(getComputedStyle(media).transform)} label=${labelOf(media)}` : ''}`);
  }

  /** The call parts on the page now, and in its picture-in-picture window, where WhatsApp moves a call when another tab is chosen. */
  function snapshot() {
    const lines = [];
    partsOf(document, lines);
    const pip = globalThis.documentPictureInPicture?.window;
    if (inCall) { const sound = new AudioContext(); lines.push(`  sound may start: ${sound.state === 'running'}, page clicked before: ${!!navigator.userActivation?.hasBeenActive}`); sound.close(); }
    if (lines.length > 0) lines.push(`  picture-in-picture: ${globalThis.documentPictureInPicture ? 'can be seen from here' : 'not seen from here'}, ${pip ? 'open' : 'none'}, video's own ${document.pictureInPictureElement ? 'open' : 'none'}`);
    if (pip) {
      lines.push(`  picture-in-picture window ${pip.innerWidth}x${pip.innerHeight}`);
      partsOf(pip.document, lines);
    }
    return lines.length === 0 ? '' : `web ${location.pathname}${window.opener ? ' popup' : ''}${document.hidden ? ' hidden' : ''} ${innerWidth}x${innerHeight}\n${lines.join('\n')}`;
  }

  // ---- The call itself

  const shown = el => el.getBoundingClientRect().width > 0;
  const time = /^\d{1,2}:\d{2}(:\d{2})?$/;
  let buttons = {}, lastCall = 'nullnull', photo = null, inCall = false, notedAt = 0;

  /** The call in one document, or null. shortcut: WhatsApp's words in English; other languages need their words for these buttons. */
  function callIn(doc) {
    const all = [...doc.querySelectorAll('button,[role=button]')].filter(shown);
    const find = words_ => all.find(b => words_.test(words(b)));
    const accept = find(/^(accept|answer)$/i), decline = find(/^(decline|reject|ignore)$/i), end = find(/^(end( call)?|leave( call)?|hang ?up)$/i);
    // Its own names first (seen in December 2026), then words.
    const byId = id => [...doc.querySelectorAll(`[data-testid=${id}]`)].find(shown);
    const mute = byId('mic-mute') ?? byId('mic-unmute') ?? find(/^(un)?mute\b/i);
    const camera = byId('camera-turn-on') ?? byId('camera-turn-off') ?? find(/^turn camera|^(start|stop|turn (on|off)) video/i), share = find(/^(share|present|stop sharing)|screen ?shar/i);
    const ringing = accept && decline;
    if (!ringing && !end) return null;
    // Around the buttons, up to where the caller's picture is.
    let card = (accept ?? end);
    for (let i = 0; i < 12 && card.parentElement && !card.querySelector('img'); i++) card = card.parentElement;
    const leaves = [...card.querySelectorAll('span,div,h1,h2,p')].filter(el => el.childElementCount === 0 && !el.closest('button,[role=button]') && shown(el)).map(el => el.textContent.trim()).filter(Boolean);
    const name = byId('voip-call-participant-info-name')?.textContent.trim() || leaves.find(text => !time.test(text) && !/^(voice|video|audio) call|^calling|^ringing|^connecting|^reconnecting|encrypted/i.test(text)) || '';
    const status = byId('voip-call-participant-info-call-state-text')?.textContent.trim() || leaves.find(text => time.test(text)) || leaves.find(text => /^(calling|ringing|connecting|reconnecting)/i.test(text)) || '';
    const label = el => el ? words(el) : '';
    const picture = doc.querySelector('[data-testid^=voip-container] img') ?? card.querySelector('img');
    photo = picture?.currentSrc || picture?.src || null;
    buttons = { accept, decline, end: end ?? decline, mute, camera, share };
    return {
      stage: ringing ? 'ringing' : 'talking', name, status,
      video: !!doc.querySelector('[data-testid=voip-container-video-call]') || /video call/i.test(leaves.join(' ')),
      canShare: !!share, canMute: !!mute, muted: /^unmute/i.test(label(mute)) || mute?.getAttribute('aria-pressed') === 'true',
      camera: camera?.getAttribute('data-testid') === 'camera-turn-off' || !!camera && /^(turn off|stop)|off$/i.test(label(camera)), sharing: !!share && /^stop/i.test(label(share)),
    };
  }

  function call() {
    const pip = globalThis.documentPictureInPicture?.window;
    return callIn(document) ?? (pip ? callIn(pip.document) : null);
  }

  // ---- The other side's video, as small pictures for Dyna's island, about 12 a second; only kept in memory there

  let filming = 0;
  const canvas = document.createElement('canvas');
  function film(on) {
    if (!on) {
      clearInterval(filming);
      filming = 0;
      return;
    }
    filming ||= setInterval(() => {
      const pip = globalThis.documentPictureInPicture?.window;
      const area = v => { const box = v.getBoundingClientRect(); return box.width * box.height; };
      // The other side's, never one's own (which may be the larger one); the largest if there are several, as in a group.
      const docs = [document, ...(pip ? [pip.document] : [])];
      // WhatsApp may draw the other side into a canvas rather than a video (seen on 2026-12-22: both videos were one's own camera).
      const video = docs.flatMap(d => [...d.querySelectorAll('video')]).filter(v => !v.paused && v.videoWidth > 0 && !isOwn(v)).sort((a, b) => area(b) - area(a))[0]
        ?? docs.flatMap(d => [...d.querySelectorAll('[data-testid=voip-container-video-call] canvas')]).filter(c => c.width >= 160 && area(c) > 0).sort((a, b) => area(b) - area(a))[0];
      if (!video) return;
      const [width, height] = video.tagName === 'VIDEO' ? [video.videoWidth, video.videoHeight] : [video.width, video.height];
      canvas.width = 480;
      canvas.height = Math.round(480 * height / width);
      canvas.getContext('2d').drawImage(video, 0, 0, canvas.width, canvas.height);
      send({ frame: canvas.toDataURL('image/jpeg', 0.6).slice('data:image/jpeg;base64,'.length) });
    }, 80);
  }

  /** Presses what Dyna asked for. */
  function act(what) {
    if (what === 'show') return; // the extension brings the tab to the front
    const button = buttons[what];
    if (button?.isConnected) button.click();
    waiting ||= setTimeout(look, 300);
  }

  // ---- Calling someone, by the name they have in WhatsApp

  const pause = ms => new Promise(done => setTimeout(done, ms));
  async function until(find, ms) {
    for (let i = 0; i < ms / 200; i++) {
      const found = find();
      if (found) return found;
      await pause(200);
    }
    return null;
  }

  /** As a click of the mouse: WhatsApp's lists react to the button going down. */
  function press(el) {
    for (const type of ['pointerdown', 'mousedown', 'pointerup', 'mouseup', 'click']) el.dispatchEvent(new MouseEvent(type, { bubbles: true, cancelable: true, view: window }));
  }

  /** As typed, also into a field that is a text editor rather than a plain input. */
  function type(box, text) {
    box.focus();
    if (box.tagName === 'INPUT') {
      Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set.call(box, text);
      box.dispatchEvent(new Event('input', { bubbles: true }));
    } else {
      document.execCommand('selectAll');
      if (text) document.execCommand('insertText', false, text);
      else document.execCommand('delete');
    }
  }

  function searchBox() {
    return [...document.querySelectorAll('input,[contenteditable=true]')].filter(shown).find(el => /search/i.test([el.getAttribute('aria-label'), el.getAttribute('placeholder'), el.getAttribute('aria-placeholder'), el.getAttribute('title')].join(' ')));
  }

  async function dial(name, video) {
    const step = what => send({ notes: `web dial: ${what}` }); // never the name
    const fail = what => { step(what); send({ dialed: false }); };
    // The page may still be loading, in a tab that was just opened for this.
    const box = await until(searchBox, 60000);
    if (!box) return fail('no search box');
    type(box, name);
    const hit = await until(() => [...document.querySelectorAll('[title]')].filter(shown).find(el => el.getAttribute('title').trim() === name && !el.closest('header')), 5000);
    if (!hit) return fail('no chat of that name');
    press(hit.closest('[role=listitem],[role=row],[role=gridcell],[tabindex]') ?? hit);
    const button = await until(() => [...document.querySelectorAll('header button,header [role=button]')].filter(shown).find(b => (video ? /video call/i : /^(voice call|audio call|call)$/i).test(words(b))), 5000);
    type(box, '');
    if (!button) return fail('no call button in the chat');
    press(button);
    // A small menu of voice or video may come first.
    const choice = await until(() => [...document.querySelectorAll('[role=menuitem],[role=button],button,li')].filter(shown).find(b => b !== button && (video ? /^video call$/i : /^voice call$/i).test(words(b))), 1500);
    if (choice) press(choice);
    step(`pressed call${choice ? ' in its menu' : ''}`);
    send({ dialed: true });
  }

  let hearing = false;
  function send(message) {
    // In Dyna's own WhatsApp Web, which has no extension: Dyna gives the page a way to talk to it.
    if (globalThis.dynaHost) {
      if (!hearing) {
        hearing = true;
        dynaHost.listen(m => typeof m.dial === 'string' ? dial(m.dial, !!m.video) : m.type === 'webdial' ? dial(m.name, !!m.video) : act(m.what));
      }
      return dynaHost.post(message);
    }
    if (!globalThis.chrome?.runtime?.id) return; // the extension was removed or reloaded
    if (!port) {
      port = chrome.runtime.connect({ name: 'call' });
      port.onMessage.addListener(m => typeof m.dial === 'string' ? dial(m.dial, !!m.video) : act(m.what));
      port.onDisconnect.addListener(() => {
        [port, lastSign, lastCall] = [null, '', 'nullnull']; // the browser ended the extension to save memory: it has to be told anew
        waiting ||= setTimeout(look, 1000);
      });
    }
    port.postMessage(message);
  }

  /** Whether WhatsApp Web is ready (its chats are there), or wants to be signed in with a code from the phone. */
  let lastSign = '';
  function sign() {
    const ready = !!searchBox(), code = !ready && [...document.querySelectorAll('canvas')].some(c => c.width >= 200 && c.width === c.height && shown(c));
    const now = ready ? 'ready' : code ? 'sign in' : 'loading';
    if (now !== lastSign) send({ state: lastSign = now });
  }

  function look() {
    waiting = 0;
    sign();
    const now = call(), told = JSON.stringify(now) + photo; // the picture may come later than the call
    inCall = !!now;
    film(now?.stage === 'talking' && now.video);
    if (told !== lastCall) {
      lastCall = told;
      send({ call: now, photo: now ? photo : null });
    }
    // Notes read the whole page: during a call, or now and then.
    if (!inCall && Date.now() - notedAt < 5000) return;
    notedAt = Date.now();
    const notes = snapshot();
    if (notes === last) return;
    last = notes;
    send({ notes: notes || 'web nothing of a call' });
  }

  // WhatsApp changes its page all the time, so it is looked at no more than about three times a second.
  const watch = target => new MutationObserver(() => { waiting ||= setTimeout(look, 300); }).observe(target, { subtree: true, childList: true, attributes: true, attributeFilter: ['aria-pressed', 'aria-label', 'disabled'] });
  watch(document);
  waiting ||= setTimeout(look, 1000); // a call may be there already
  send({ here: true }); // so that Dyna can ask this tab to call someone
  // Opened by Dyna to call someone, when no WhatsApp tab was there: web.whatsapp.com/#dyna-call=name
  const asked = /^#dyna-call=(.+)$/.exec(location.hash);
  if (asked) {
    history.replaceState(null, '', location.pathname + location.search);
    dial(decodeURIComponent(asked[1]), false);
  }
  // A browser may put a tab to sleep: then nothing rings there.
  document.addEventListener('freeze', () => send({ state: lastSign = 'asleep' }));
  document.addEventListener('resume', () => { waiting ||= setTimeout(look, 300); });
  // Its own document, which the extension's scripts don't run in, so it is watched from here.
  globalThis.documentPictureInPicture?.addEventListener('enter', event => {
    const pip = event.window;
    watch(pip.document);
    pip.addEventListener('pagehide', () => { waiting ||= setTimeout(look, 300); });
    waiting ||= setTimeout(look, 300);
  });
})();
