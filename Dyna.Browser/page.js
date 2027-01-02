// Runs in the page itself, because only there the page's own controls (previous, next) can be reached.
// Reports what this page plays, and does what Dyna asks for. It reads nothing else.
(() => {
  const mark = Symbol.for('dyna.media');
  if (window[mark]) return;
  Object.defineProperty(window, mark, { value: true });

  const handlers = new Map();
  const session = navigator.mediaSession;
  let media = null; // the player that was last heard
  let last = null, lastAt = 0, queued = false;
  let loops = false; // asked for by Dyna: also for the next player of this page, and if the page switches it off

  if (session) {
    const set = MediaSession.prototype.setActionHandler;
    MediaSession.prototype.setActionHandler = function (action, handler) {
      set.call(this, action, handler);
      if (handler) handlers.set(action, handler); else handlers.delete(action);
      look();
    };
    const metadata = Object.getOwnPropertyDescriptor(MediaSession.prototype, 'metadata');
    Object.defineProperty(MediaSession.prototype, 'metadata', {
      ...metadata,
      set(value) {
        metadata.set.call(this, value);
        look();
      },
    });
  }

  // Short ones are sounds of the page, not something to listen to. Muted ones are previews.
  const heard = m => !m.paused && !m.ended && !m.muted && m.volume > 0 && !(m.duration < 5);

  // YouTube Shorts, Instagram, TikTok and Facebook Reels: Dyna shows them only if it is told to. Asked each time, as these sites change the address without loading a page.
  const isShort = ({ hostname, pathname }) => /(^|\.)(instagram|tiktok)\.com$/.test(hostname)
    || /(^|\.)youtube\.com$/.test(hostname) && pathname.startsWith('/shorts/')
    || /(^|\.)facebook\.com$/.test(hostname) && /^\/reels?\//.test(pathname);

  const events = ['play', 'playing', 'pause', 'ended', 'seeked', 'ratechange', 'durationchange', 'volumechange', 'emptied'];
  const listen = target => events.forEach(e => target.addEventListener(e, look, true));
  listen(document);

  // A player that isn't part of the page sends its events to nobody else.
  const known = new WeakSet();
  const play = HTMLMediaElement.prototype.play;
  HTMLMediaElement.prototype.play = function () {
    if (!this.isConnected && !known.has(this)) {
      known.add(this);
      events.forEach(e => this.addEventListener(e, look));
    }
    return play.apply(this, arguments);
  };

  function look(event) {
    const m = event?.target;
    if (m instanceof HTMLMediaElement && heard(m)) media = m;
    if (queued) return;
    queued = true;
    queueMicrotask(report); // not a timer: Chrome slows those down in tabs that are not seen
  }

  function read() {
    if (!media || !heard(media)) media = [...document.querySelectorAll('video, audio')].find(heard) ?? media;
    if (!media || media.readyState === 0) return null;
    if (loops) media.loop = true;
    const about = session?.metadata;
    const size = a => parseInt(a.sizes) || 0;
    return {
      title: about?.title || document.title.replace(/^\(\d+\) /, ''),
      artist: about?.artist || location.hostname.replace(/^www\./, ''),
      named: !!about?.title,
      art: [...(about?.artwork ?? [])].sort((a, b) => size(b) - size(a))[0]?.src ?? null,
      playing: heard(media),
      length: Number.isFinite(media.duration) ? media.duration : 0,
      rate: media.playbackRate,
      previous: handlers.has('previoustrack'),
      next: handlers.has('nexttrack'),
      loop: media.loop,
      short: isShort(location),
      site: location.hostname,
      page: document.title,
      floats: !!document.pictureInPictureElement || !!window.documentPictureInPicture?.window,
      position: media.currentTime,
    };
  }

  function report() {
    queued = false;
    const now = read();
    if (!now && !last) return;
    // The position goes on by itself. Only a jump is worth telling.
    const expected = last ? last.position + (last.playing ? (performance.now() - lastAt) / 1000 * last.rate : 0) : 0;
    if (now && last && Math.abs(now.position - expected) < 1.5 && JSON.stringify({ ...now, position: 0 }) === JSON.stringify({ ...last, position: 0 })) return;
    [last, lastAt] = [now, performance.now()];
    document.dispatchEvent(new CustomEvent('dyna-media', { detail: JSON.stringify(now) }));
  }

  // No event tells that a page has changed its title.
  setInterval(() => { if (media && !queued) report(); }, 1000);

  document.addEventListener('dyna-do', event => {
    const { what, to } = JSON.parse(event.detail);
    if (!media) return;
    const ask = (action, otherwise, details) => {
      const handler = handlers.get(action);
      if (handler) handler({ action, ...details }); else otherwise?.();
    };
    if (what === 'toggle') media.paused ? ask('play', () => media.play().catch(() => { })) : ask('pause', () => media.pause());
    else if (what === 'previous') ask('previoustrack');
    else if (what === 'next') ask('nexttrack');
    else if (what === 'seek' && Number.isFinite(to)) ask('seekto', () => { media.currentTime = to; }, { seekTime: to });
    else if (what === 'loop') {
      media.loop = loops = to === true;
      look();
    }
  });

  look(); // it may have been playing before the extension came
})();
