importScripts("engine.js");

let dictionaryPromise = null;

function loadDictionary() {
  if (!dictionaryPromise) {
    dictionaryPromise = Promise.all([
      fetch(chrome.runtime.getURL("rules.json")).then(res => res.json()),
      fetch(chrome.runtime.getURL("lexicon.json.gz")).then(res =>
        new Response(res.body.pipeThrough(new DecompressionStream("gzip"))).json())
    ]).then(([rules, lexicon]) => ({ ...rules, lexicon })).catch(error => {
      dictionaryPromise = null;
      throw error;
    });
  }
  return dictionaryPromise;
}

chrome.runtime.onMessage.addListener((message, sender, reply) => {
  if (sender.id !== chrome.runtime.id || sender.frameId !== 0 || message !== "dictionary") return;
  loadDictionary().then(reply, () => reply(null));
  return true;
});

chrome.commands.onCommand.addListener((command, tab) => {
  if (command === "undo" && tab?.id != null) {
    chrome.tabs.sendMessage(tab.id, "undo", { frameId: 0 }).catch(() => {});
  }
});

// Revoking a permission in the browser must also stop already-injected scripts.
chrome.permissions.onRemoved.addListener(async ({ origins = [] }) => {
  if (!origins.length) return;
  const settings = await chrome.storage.local.get(null);
  // Chrome may report a wildcard grant rather than the particular site.
  const sites = Object.keys(settings).map(untypoEngine.siteInfo).filter(Boolean);
  const revoked = [];
  for (const site of sites) {
    if (origins.includes(site.pattern) || !await chrome.permissions.contains({ origins: [site.pattern] }))
      revoked.push(site);
  }
  if (!revoked.length) return;
  await chrome.storage.local.remove(revoked.map(site => site.origin));
  const ids = [...new Set(revoked.map(site => site.id))];
  const registered = await chrome.scripting.getRegisteredContentScripts({ ids });
  if (registered.length) await chrome.scripting.unregisterContentScripts({ ids: registered.map(item => item.id) });
});
