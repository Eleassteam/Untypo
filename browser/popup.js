const get = id => document.getElementById(id);
const notify = text => { get("feedback").textContent = text; };
const toggle = get("toggle");
const files = ["engine.js", "fields.js", "content.js"];
let site, tabId, enabled;

function render(settings) {
  enabled = !!settings;
  get("controls").hidden = !enabled;
  toggle.textContent = enabled ? "Отключить и забыть сайт" : "Включить на этом сайте";
  get("layout").checked = settings?.layout !== false;
  get("dictionaryOnly").checked = settings?.dictionaryOnly === true;
  get("ignored").value = settings?.ignored || "";
  get("snippets").value = settings?.snippets || "";
  toggle.disabled = false;
}

async function ensureRegistration() {
  const registrations = await chrome.scripting.getRegisteredContentScripts({ ids: [site.id] });
  if (!registrations.length) {
    await chrome.scripting.registerContentScripts([{
      id: site.id, matches: [site.pattern], js: files, runAt: "document_idle"
    }]);
  }
}

async function attach() {
  await chrome.scripting.executeScript({ target: { tabId }, files });
  const status = await chrome.tabs.sendMessage(tabId, "status", { frameId: 0 });
  get("undo").disabled = !status?.canUndo;
  if (!status?.active || status.origin !== site.origin) throw Error("inactive");
}

async function disable() {
  await chrome.storage.local.remove(site.origin);
  const remaining = Object.keys(await chrome.storage.local.get(null));
  if (!remaining.some(key => untypoEngine.siteInfo(key)?.pattern === site.pattern)) {
    const filter = { ids: [site.id] };
    if ((await chrome.scripting.getRegisteredContentScripts(filter)).length)
      await chrome.scripting.unregisterContentScripts(filter);
    await chrome.permissions.remove({ origins: [site.pattern] }).catch(() => false);
  }
  render(null);
  notify("Правки отключены. Настройки этого сайта удалены.");
}

toggle.onclick = async () => {
  toggle.disabled = true;
  try {
    if (enabled) return await disable();
    if (!await chrome.permissions.request({ origins: [site.pattern] })) {
      notify("Доступ не выдан. Исправления выключены.");
      return;
    }
    await ensureRegistration();
    const settings = { layout: true };
    await chrome.storage.local.set({ [site.origin]: settings });
    await attach();
    render(settings);
    notify("Готово. Попробуй набрать «превет» и пробел.");
  } catch {
    if (!enabled) await disable().catch(() => {});
    notify("Не удалось изменить доступ. Проверь разрешения сайта в браузере.");
  } finally {
    toggle.disabled = false;
  }
};

get("options").onsubmit = async event => {
  event.preventDefault();
  const settings = { layout: get("layout").checked, dictionaryOnly: get("dictionaryOnly").checked,
    ignored: get("ignored").value, snippets: get("snippets").value };
  try {
    untypoEngine.parseSnippets(settings.snippets);
  } catch (error) {
    notify(error.message);
    get("snippets").focus();
    return;
  }
  try {
    if (!enabled || !await chrome.permissions.contains({ origins:[site.pattern] })) {
      render(null);
      notify("Доступ к сайту отозван.");
      return;
    }
    await chrome.storage.local.set({ [site.origin]: settings });
    get("undo").disabled = true;
    notify("Настройки сохранены.");
  } catch {
    notify("Не удалось сохранить настройки.");
  }
};

get("undo").onclick = async () => {
  const ok = await chrome.tabs.sendMessage(tabId, "undo", { frameId: 0 }).catch(() => false);
  get("undo").disabled = true;
  notify(ok ? "Вернул исходный текст." : "Текст или позиция курсора изменились.");
};

async function init() {
  const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
  site = untypoEngine.siteInfo(tab?.url);
  if (!site) {
    get("site").textContent = "Открой обычную веб-страницу.";
    return;
  }
  tabId = tab.id;
  get("site").textContent = site.origin;
  const command = (await chrome.commands.getAll()).find(c => c.name === "undo");
  if (command?.shortcut) get("undo").textContent += " · " + command.shortcut;
  const settings = (await chrome.storage.local.get(site.origin))[site.origin];
  if (settings && !await chrome.permissions.contains({ origins: [site.pattern] })) {
    await chrome.storage.local.remove(site.origin);
    render(null);
    notify("Доступ к сайту отозван.");
    return;
  }
  render(settings);
  if (settings) {
    await ensureRegistration();
    await attach();
  }
}

init().catch(() => notify("Не удалось подключиться к странице. Проверь доступ в браузере."));
