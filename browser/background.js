importScripts("engine.js","profile.js");

let dictionaryPromise = null;

function loadDictionary() {
  if (!dictionaryPromise) {
    dictionaryPromise = Promise.all([
      fetch(chrome.runtime.getURL("rules.json")).then(res => res.json()),
      fetch(chrome.runtime.getURL("topics.json")).then(res => res.json()),
      fetch(chrome.runtime.getURL("lexicon.json.gz")).then(res =>
        new Response(res.body.pipeThrough(new DecompressionStream("gzip"))).json())
    ]).then(([rules, topics, lexicon]) => ({ ...rules, topics, lexicon })).catch(error => {
      dictionaryPromise = null;
      throw error;
    });
  }
  return dictionaryPromise;
}

// Serialize increments across tabs. The content script supplies an edit class,
// never text, a site name, or the storage key of another origin.
let learning = Promise.resolve();
async function rememberPattern(origin, code) {
  const key = "counts:"+origin;
  const local = chrome.storage.local;
  const saved = await local.get([origin,key]);
  if (!saved[origin]?.learn) return false;
  const profile = untypoProfile.create(saved[key]);
  if (!profile.add(code)) return false;
  await local.set({[key]:profile.snapshot()});
  if (!(await local.get(origin))[origin]?.learn) await local.remove(key);
  return true;
}

chrome.runtime.onMessage.addListener((message, sender, reply) => {
  if (sender.id === chrome.runtime.id && sender.frameId === 0 && message?.type === "learn") {
    const origin = untypoEngine.siteInfo(sender.url)?.origin;
    if (!origin) return;
    learning = learning.then(()=>rememberPattern(origin,message.code)).catch(()=>false);
    learning.then(reply);
    return true;
  }
  if (sender.id !== chrome.runtime.id || sender.frameId !== 0 || message !== "dictionary") return;
  loadDictionary().then(reply, () => reply(null));
  return true;
});

chrome.commands.onCommand.addListener((command, tab) => {
  if ((command === "undo" || command === "review") && tab?.id != null) {
    chrome.tabs.sendMessage(tab.id, command, { frameId: 0 }).catch(() => {});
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
  await chrome.storage.local.remove(revoked.flatMap(site => [site.origin,"counts:"+site.origin]));
  const ids = [...new Set(revoked.map(site => site.id))];
  const registered = await chrome.scripting.getRegisteredContentScripts({ ids });
  if (registered.length) await chrome.scripting.unregisterContentScripts({ ids: registered.map(item => item.id) });
});

// Chromium can discard dynamically registered scripts on extension updates.
// Restore only existing site choices with a still-valid host grant.
let restoring;
function restoreSites() {
  if (restoring) return restoring;
  restoring = (async () => {
    const settings = await chrome.storage.local.get(null);
    const sites = new Map();
    for (const [origin, value] of Object.entries(settings)) {
      const site = untypoEngine.siteInfo(origin);
      if (site && site.origin===origin && value && typeof value==="object")
        sites.set(site.id,site);
    }
    if (!sites.size) return;
    const files = ["engine.js","fields.js","topics.js","profile.js","content.js"];
    const existing = await chrome.scripting.getRegisteredContentScripts({ids:[...sites.keys()]});
    for (const {id,pattern,origin} of sites.values()) {
      if (!await chrome.permissions.contains({origins:[pattern]})) continue;
      if (!(await chrome.storage.local.get(origin))[origin]) continue;
      const current = existing.find(item => item.id===id);
      if (current && current.js?.join()===files.join()) continue;
      try {
        if (current) await chrome.scripting.updateContentScripts([{id,js:files}]);
        else await chrome.scripting.registerContentScripts([{id,matches:[pattern],js:files,runAt:"document_idle"}]);
      } catch { /* A simultaneous popup can register the same id. */ }
    }
  })().finally(()=>{restoring=undefined;});
  return restoring;
}
chrome.runtime.onInstalled?.addListener(restoreSites);
chrome.runtime.onStartup?.addListener(restoreSites);

// Some unpacked upgrades start a cold worker before the startup event.
if (chrome.runtime.getManifest) restoreSites().catch(()=>{});
