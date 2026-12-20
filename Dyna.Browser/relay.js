// Between the page and the extension: a page can't talk to the extension, and the extension can't reach the page's controls.
(() => {
  if (globalThis.dynaRelay) return;
  globalThis.dynaRelay = true;
  let port = null, last = null;

  function send() {
    if (!chrome.runtime?.id) return; // the extension was removed or reloaded; a new page gets the new one
    if (!port) {
      if (!last) return;
      port = chrome.runtime.connect({ name: 'media' });
      port.onMessage.addListener(m => document.dispatchEvent(new CustomEvent('dyna-do', { detail: JSON.stringify(m) })));
      port.onDisconnect.addListener(() => {
        port = null;
        if (last) setTimeout(send, 1000); // Chrome ended the extension to save memory
      });
    }
    port.postMessage(last);
  }

  document.addEventListener('dyna-media', event => {
    last = JSON.parse(event.detail);
    send();
  });
  // A page that is left may be kept, and come back as it was.
  addEventListener('pageshow', event => { if (event.persisted) send(); });
})();
