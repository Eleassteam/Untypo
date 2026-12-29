const get = id => document.getElementById(id);
const notify = text => { get("feedback").textContent = text; };
const toggle = get("toggle");
const files = ["engine.js", "fields.js", "topics.js", "profile.js", "content.js"];
const packs = ["gaming", "development", "ai", "internet", "custom"];
let latest="none", count=0, resetting=false;
let site, tabId, enabled, shortcut = "", reviewShortcut = "";
const ui = get("language");
ui.value = (chrome.i18n?.getUILanguage?.() || "ru").startsWith("ru") ? "ru" : "en";
const tr = (ru,en) => ui.value === "ru" ? ru : en;

function translate() {
  if (document.documentElement) document.documentElement.lang = ui.value;
  const labels = {
    ownership:["Если пользуешься только расширением, выключи «Браузеры» в Untypo для Windows, чтобы избежать двойных правок.",
      "If you only use the extension, turn off Browsers in Untypo for Windows to avoid duplicate edits."],
    reviewTitle:reviewShortcut ? ["Проверить всё сообщение","Review entire message"] :
      ["Назначь сочетание для проверки сообщения в настройках расширений браузера.","Set a message review shortcut in your browser’s extension settings."],
    modeTitle:["Режим","Mode"],cautious:["Осторожный","Cautious"],balanced:["Сбалансированный","Balanced"],
    aggressive:["Агрессивный","Aggressive"],layoutTitle:["Исправлять раскладку","Correct keyboard layout"],
    dictTitle:["Опечатки только по словарю","Dictionary corrections only"],
    hintsTitle:["Подсказки у курсора","Show suggestions by the caret"],
    help:["Tab принимает подсказку, Esc закрывает её.","Tab accepts a suggestion. Esc dismisses it."],
    commands:["Личные замены и команды","Personal corrections and snippets"],
    privacy:["По одной записи в строке. Не сохраняйте секреты.","One entry per line. Keep secrets out of this list."],
    topicsTitle:["Тематические словари","Topic dictionaries"],
    topicsHelp:["Выберите темы, чтобы сохранить термины. Для своего набора укажите название и до 1 024 слов.","Select terms to protect. Give your custom set a name and up to 1,024 words."],
    gamingTitle:["Игры","Gaming"],developmentTitle:["Разработка","Development"],
    aiTitle:["Нейросети","AI"],internetTitle:["Интернет","Internet"],customTitle:["Свой словарь","Custom dictionary"],
    importPack:["Импорт","Import"],exportPack:["Экспорт","Export"],clearPack:["Очистить","Clear"],
    learnTitle:["Личные подсказки","Personal suggestions"],
    learnEnable:["Учиться на принятых подсказках","Learn from accepted suggestions"],
    learnInfo:["Для этого сайта храним только счётчики по буквам и типам опечаток.","Only counts by letter and typo type are saved locally for this site."],
    autoEnable:["Автоматически исправлять перестановки","Automatically fix swapped letters"],
    autoInfo:["После 6 подтверждений одной перестановки в словах от 6 строчных букв. Нужны обучение и режим «Сбалансированный» или «Агрессивный» без ограничения по словарю.",
      "After 6 confirmations of the same swap, fix words of 6 or more lowercase letters. Requires learning and Balanced or Aggressive mode with dictionary-only corrections off."],
    resetLearn:["Сбросить обучение","Reset learning"],
    save:["Сохранить настройки","Save settings"],exceptions:["Исключения","Exceptions"]
  };
  for (const [id,pair] of Object.entries(labels)) get(id).textContent = tr(...pair);
  get("reviewShortcut").textContent = reviewShortcut;
  get("packName").placeholder=tr("Название словаря","Dictionary name");
  get("packWords").placeholder=tr("Слова через пробел или запятую","Words separated by spaces or commas");
  get("patternCount").textContent=resetting?tr("Сохраните для сброса.","Save to reset.") : tr("Учтено примеров · ","Examples learned · ")+count;
  const reasons={
    none:["В этой вкладке пока нет проверок.","No checks in this tab yet."],
    skipped:["Нет безопасной правки. Проверьте режим и словари.","No safe edit found. Check mode and dictionaries."],
    unsupported:["Поле защищено или содержит сложную разметку.","Protected field or unsupported formatting."],
    changed:["Редактор отклонил правку или текст изменился.","The editor rejected the edit or the text changed."],
    corrected:["Последняя правка применена.","Last correction applied."],
    reviewed:["Выбранные правки применены.","Selected changes applied."],
    tooLong:["Можно проверить до 6 000 символов за раз.","Review up to 6,000 characters at a time."],
    hidden:["Есть вариант, но подсказки выключены.","A suggestion was available. Suggestions are off."],
    suggested:["Найден вариант для подтверждения.","Suggestion ready for review."],
    undone:["Правка отменена.","Correction undone."]
  };
  get("lastCheck").textContent=tr(...(reasons[latest]||reasons.none));
  get("ignored").placeholder = tr("Через пробел или запятую","Separate with a space or comma");
  get("snippets").placeholder = tr("гитхаб=GitHub\n/пока=До встречи!", "github=GitHub\n/brb=Be right back");
  get("undo").textContent = tr("Отменить правку","Undo correction") + shortcut;
  toggle.textContent = enabled ? tr("Отключить и забыть сайт","Disable and forget site") : tr("Включить на этом сайте","Enable on this site");
  toggle.className = enabled ? "" : "start";
}
ui.onchange = () => { translate(); notify(""); };
translate();

function syncPersonalAuto() {
  const auto = get("personalAuto");
  auto.disabled = resetting || !get("learn").checked || get("dictionaryOnly").checked || get("mode").value === "cautious";
  if (auto.disabled) auto.checked = false;
}
for (const id of ["learn","dictionaryOnly","mode"]) get(id).onchange = syncPersonalAuto;

function render(settings) {
  enabled = !!settings;
  get("controls").hidden = !enabled;
  if (["en","ru"].includes(settings?.language)) ui.value = settings.language;
  get("mode").value = settings?.mode || "balanced";
  resetting=false;
  get("learn").checked=settings?.learn===true;
  for(const key of packs) get(key).checked=(settings?.topics||"").split(" ").includes(key);
  showPack(settings?.customTopic?untypoTopics.parse(settings.customTopic):null);
  translate();
  get("layout").checked = settings?.layout !== false;
  get("dictionaryOnly").checked = settings?.dictionaryOnly === true;
  get("personalAuto").checked = settings?.personalAuto === true;
  syncPersonalAuto();
  get("hints").checked = settings?.hints !== false;
  get("ignored").value = settings?.ignored || "";
  get("snippets").value = settings?.snippets || "";
  toggle.disabled = false;
}

async function ensureRegistration() {
  const registrations = await chrome.scripting.getRegisteredContentScripts({ ids: [site.id] });
  if (registrations.length && registrations[0].js?.join()!==files.join()) {
    await chrome.scripting.updateContentScripts([{id:site.id,js:files}]);
  } else if (!registrations.length) {
    await chrome.scripting.registerContentScripts([{
      id: site.id, matches: [site.pattern], js: files, runAt: "document_idle"
    }]);
  }
}

async function attach() {
  await chrome.scripting.executeScript({ target: { tabId }, files });
  const status = await chrome.tabs.sendMessage(tabId, "status", { frameId: 0 });
  latest=status?.latest||"none";
  translate();
  get("undo").disabled = !status?.canUndo;
  if (!status?.active || status.origin !== site.origin) throw Error("inactive");
}

async function disable() {
  await chrome.storage.local.remove(site.origin);
  await chrome.storage.local.remove("counts:"+site.origin);
  count=0;latest="none";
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

function showPack(pack) {
  get("packName").value=pack?.name||"";
  get("packWords").value=pack?.words.join(" ")||"";
}
function customPack(required) {
  const name=get("packName").value.trim(), words=get("packWords").value.trim();
  if(!required && !name && !words && !get("custom").checked) return "";
  return untypoTopics.export(untypoTopics.create(name,words));
}
function invalidPack(){
  get("topicsPanel").open=true;
  get("packStatus").textContent=tr("Проверьте название и слова по 2–40 символов. Нужен словарь Untypo JSON до 128 КиБ.","Check the name and terms of 2–40 characters. Use an Untypo JSON file up to 128 KiB.");
}
get("clearPack").onclick=()=>{ showPack(null);get("custom").checked=false;get("packStatus").textContent=""; };
get("resetLearn").onclick=()=>{resetting=true;syncPersonalAuto();translate();};
get("importPack").onclick=()=>get("openPack").click();
get("openPack").onchange=async e=>{
  const file=e.target.files[0];
  e.target.value="";
  if(!file)return;
  try{
    if(file.size>untypoTopics.maxBytes)throw Error();
    showPack(untypoTopics.parse(await file.text()));
    get("custom").checked=true;
    get("packStatus").textContent=tr("Проверьте слова и сохраните.","Check the words and save.");
  }catch{invalidPack();}
};
get("exportPack").onclick=()=>{
  try{
    const link=document.createElement("a");
    link.href=URL.createObjectURL(new Blob([customPack(true)],{type:"application/json"}));
    link.download="Untypo-words.json";link.click();
    setTimeout(()=>URL.revokeObjectURL(link.href),1500);
    get("packStatus").textContent="";
  }catch{invalidPack();}
};

get("options").onsubmit = async event => {
  event.preventDefault();
  syncPersonalAuto();
  const settings = { mode:get("mode").value, language:ui.value, layout: get("layout").checked, dictionaryOnly: get("dictionaryOnly").checked,
    hints: get("hints").checked, learn:get("learn").checked, personalAuto:get("personalAuto").checked,
    topics:packs.filter(key=>get(key).checked).join(" "),
    ignored: get("ignored").value, snippets: get("snippets").value };
  try {
    untypoEngine.parseSnippets(settings.snippets);
  } catch (error) {
    notify(tr(error.message, "Use one unique word=replacement or /command=text per line."));
    get("snippets").focus();
    return;
  }
  try { settings.customTopic=customPack(false); } catch {invalidPack();return;}
  try {
    if (!enabled || !await chrome.permissions.contains({ origins:[site.pattern] })) {
      render(null);
      notify(tr("Доступ к сайту отозван.","Site access revoked."));
      return;
    }
    await chrome.storage.local.set({ [site.origin]: settings });
    if (resetting){
      await chrome.storage.local.remove("counts:"+site.origin);
      resetting=false;count=0;syncPersonalAuto();translate();
    }
    get("packStatus").textContent="";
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
  const commands = await chrome.commands.getAll();
  reviewShortcut = commands.find(c => c.name === "review")?.shortcut || "";
  const command = commands.find(c => c.name === "undo");
  if (command?.shortcut) shortcut = " · " + command.shortcut;
  const settings = (await chrome.storage.local.get(site.origin))[site.origin];
  if (settings && !await chrome.permissions.contains({ origins: [site.pattern] })) {
    await chrome.storage.local.remove(site.origin);
    await chrome.storage.local.remove("counts:"+site.origin);
    render(null);
    notify(tr("Доступ к сайту отозван.","Site access revoked."));
    return;
  }
  if(settings && globalThis.untypoProfile){
    const key="counts:"+site.origin;
    count=untypoProfile.create((await chrome.storage.local.get(key))[key]).count();
  }
  render(settings);
  if (settings) {
    await ensureRegistration();
    await attach();
  }
}

init().catch(() => notify(tr("Не удалось подключиться к странице. Проверь доступ в браузере.","Could not connect. Check site access.")));
