const get = id => document.getElementById(id);
const notify = text => { get("feedback").textContent = text; };
const toggle = get("toggle");
const files = ["engine.js", "fields.js", "content.js"];
let site, tabId, enabled, shortcut = "";
const ui = get("language");
ui.value = (chrome.i18n?.getUILanguage?.() || "ru").startsWith("ru") ? "ru" : "en";
const tr = (ru,en) => ui.value === "ru" ? ru : en;

function translate() {
  if (document.documentElement) document.documentElement.lang = ui.value;
  const labels = {
    modeTitle:["Режим","Mode"],cautious:["Осторожный","Cautious"],balanced:["Сбалансированный","Balanced"],
    aggressive:["Агрессивный","Aggressive"],layoutTitle:["Исправлять раскладку","Correct keyboard layout"],
    dictTitle:["Опечатки только по словарю","Dictionary corrections only"],
    hintsTitle:["Подсказки у курсора","Show suggestions by the caret"],
    help:["Tab принимает подсказку, Esc закрывает её.","Tab accepts a suggestion. Esc dismisses it."],
    commands:["Личные замены и команды","Personal corrections and snippets"],
    privacy:["По одной записи в строке. Не сохраняйте секреты.","One entry per line. Keep secrets out of this list."],
    save:["Сохранить настройки","Save settings"],exceptions:["Исключения","Exceptions"]
  };
  for (const [id,pair] of Object.entries(labels)) get(id).textContent = tr(...pair);
  get("ignored").placeholder = tr("Через пробел или запятую","Separate with a space or comma");
  get("snippets").placeholder = tr("гитхаб=GitHub\\n/пока=До встречи!", "github=GitHub\\n/brb=Be right back");
  get("undo").textContent = tr("Отменить правку","Undo correction") + shortcut;
  toggle.textContent = enabled ? tr("Отключить и забыть сайт","Disable and forget site") : tr("Включить на этом сайте","Enable on this site");
  toggle.className = enabled ? "" : "start";
}
ui.onchange = () => { translate(); notify(""); };
translate();

function render(settings) {
  enabled = !!settings;
  get("controls").hidden = !enabled;
  if (["en","ru"].includes(settings?.language)) ui.value = settings.language;
  get("mode").value = settings?.mode || "balanced";
  translate();
  get("layout").checked = settings?.layout !== false;
  get("dictionaryOnly").checked = settings?.dictionaryOnly === true;
  get("hints").checked = settings?.hints !== false;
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
  notify(tr("Правки отключены. Настройки этого сайта удалены.","Disabled. Site settings removed."));
}

toggle.onclick = async () => {
  toggle.disabled = true;
  try {
    if (enabled) return await disable();
    if (!await chrome.permissions.request({ origins: [site.pattern] })) {
      notify(tr("Доступ не выдан. Исправления выключены.","Permission denied. Corrections are off."));
      return;
    }
    await ensureRegistration();
    const settings = { layout: true, language:ui.value, mode:"balanced" };
    await chrome.storage.local.set({ [site.origin]: settings });
    await attach();
    render(settings);
    notify(tr("Готово. Попробуй набрать «превет» и пробел.","Try typing “teh” or “ghbdtn” and a space."));
  } catch {
    if (!enabled) await disable().catch(() => {});
    notify(tr("Не удалось изменить доступ. Проверь разрешения сайта в браузере.","Check site permissions in your browser."));
  } finally {
    toggle.disabled = false;
  }
};

get("options").onsubmit = async event => {
  event.preventDefault();
  const settings = { mode:get("mode").value, language:ui.value, layout: get("layout").checked, dictionaryOnly: get("dictionaryOnly").checked,
    hints: get("hints").checked,
    ignored: get("ignored").value, snippets: get("snippets").value };
  try {
    untypoEngine.parseSnippets(settings.snippets);
  } catch (error) {
    notify(tr(error.message, "Use one unique word=replacement or /command=text per line."));
    get("snippets").focus();
    return;
  }
  try {
    if (!enabled || !await chrome.permissions.contains({ origins:[site.pattern] })) {
      render(null);
      notify(tr("Доступ к сайту отозван.","Site access revoked."));
      return;
    }
    await chrome.storage.local.set({ [site.origin]: settings });
    get("undo").disabled = true;
    notify(tr("Настройки сохранены.","Settings saved."));
  } catch {
    notify(tr("Не удалось сохранить настройки.","Could not save settings."));
  }
};

get("undo").onclick = async () => {
  const ok = await chrome.tabs.sendMessage(tabId, "undo", { frameId: 0 }).catch(() => false);
  get("undo").disabled = true;
  notify(ok ? tr("Вернул исходный текст.","Original restored.") : tr("Текст или позиция курсора изменились.","The text or caret changed."));
};

async function init() {
  const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
  site = untypoEngine.siteInfo(tab?.url);
  if (!site) {
    get("site").textContent = tr("Открой обычную веб-страницу.","Open a regular web page.");
    return;
  }
  tabId = tab.id;
  get("site").textContent = site.origin;
  const command = (await chrome.commands.getAll()).find(c => c.name === "undo");
  if (command?.shortcut) shortcut = " · " + command.shortcut;
  const settings = (await chrome.storage.local.get(site.origin))[site.origin];
  if (settings && !await chrome.permissions.contains({ origins: [site.pattern] })) {
    await chrome.storage.local.remove(site.origin);
    render(null);
    notify(tr("Доступ к сайту отозван.","Site access revoked."));
    return;
  }
  render(settings);
  if (settings) {
    await ensureRegistration();
    await attach();
  }
}

init().catch(() => notify(tr("Не удалось подключиться к странице. Проверь доступ в браузере.","Could not connect. Check site access.")));
