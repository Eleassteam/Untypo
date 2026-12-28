// Run with node tests/browser/quality.cjs. Fixed synthetic edits are not a measure
// of accuracy on live conversations. The optional argument is an extracted Browser folder.
const fs = require("node:fs");
const path = require("node:path");
const dir = path.resolve(process.argv[2] || path.join(__dirname, "../../browser"));
const lexicon = JSON.parse(require("node:zlib").gunzipSync(fs.readFileSync(path.join(dir,"lexicon.json.gz"))));
const rules = require(path.join(dir, "rules.json"));
const mode = process.env.UNTYPO_MODE || "balanced";
const edit = require(path.join(dir, "engine.js")).createEditor({...rules, lexicon}, {mode});
const parity = process.argv[3] ? [] : null;

const protectedWords = `
редита реддита редите реддиту редитом реддиты редиты иишка иишки иишке иишку иишкой иишек промт
промты промта промту промтом промте промпт промпты виндой винда винде винды винду прога проги
прогой проге прогу терария терарии террария террарии кодекс кодекса кодексу кодексе кодексом телега
телеге телеграм телеграма телеграмом дискорд дискорде дискорду телегу гитхабе гитхаб фича фичу фичи
репозиторий репозитория коммит коммиты запушить пушить фиксить ноут скрин скрины дискорда репо
нейронка нейронки нейронке нейронок пикча юзер юзеру токен токены битрейт конфиг баги сервере
рендер кэш чаты чата чатик плиз щас плз спс спасиб ахах лол ваще брат короче блин офигенно чекни
глянь скинь тесты гпт ии дс тг крч ага аха бро приветтт ооочень привееет чатгпт лайк инет браузере
youtube instagram codex chatgpt claude gmail reddit discord openai playwright vscodium vscode
python java json docker github gitlab wpf javascript firefox chromium localhost nginx http https
nodejs npm pnpm npx yarn dotnet cmake yaml ssh macos linux swift sql css docs api winui tailwind
sqlite obsidian markdown quickstart qwerty config powershell cmd cli lmao btw asap hello world
frontend backend webview github.com ghbdtn.py @ghbdtn #ghbdtn foo_bar tool123 /ghbdtn
`.trim().split(/\s+/);

let seed = Number(process.env.UNTYPO_TEST_SEED || 4545331);
function rand(n) {
  seed = (Math.imul(1664525, seed) + 1013904223) >>> 0;
  return seed % n;
}
const stats = {};
function evaluate(group, input, expected) {
  const counts = stats[group] ??= { correct: 0, skipped: 0, wrong: 0, hints: 0, matchingHints: 0 };
  const text = input + " ";
  const change = edit(text) || null;
  const guess = change?.after;
  if (parity) parity.push(JSON.stringify({mode,text,change,hint:change ? null : edit.hint(text) || null}));
  if (!guess && expected) {
    const hint = edit.hint?.(input + " ");
    if (hint) counts.hints++;
    if (hint?.after === expected) counts.matchingHints++;
  }
  if (guess === expected) counts.correct++;
  else if (guess === undefined) counts.skipped++;
  else counts.wrong++;
}

for (const word of protectedWords) evaluate("protected", word, undefined);
for (const lang of ["Ru", "En"]) {
  const all = lexicon["cand" + lang].split("\n");
  const words = all.slice(100,24500).filter(s => s.length >= 8 && s.length <= 16);
  for (const word of all.slice(0,20000)) evaluate(lang + " unchanged", word, undefined);
  for (let i = 0; i < 1500; i++) {
    const word = words[rand(words.length)], chars = word.split("");
    const j = 1 + rand(chars.length - 3);
    if (chars[j] === chars[j+1]) { i--; continue; }
    [chars[j],chars[j+1]] = [chars[j+1],chars[j]];
    evaluate(lang + " swap", chars.join(""), word);
    evaluate(lang + " omit", word.slice(0,j) + word.slice(j+1), word);
    evaluate(lang + " repeat", word.slice(0,j) + word.slice(j-1), word);
    const positions = chars.map((_,k) => k).filter(k => k > 0 && k < chars.length-1 && k !== j && k !== j+1);
    chars.splice(positions[rand(positions.length)],1);
    evaluate(lang + " swap+omit", chars.join(""), word);
  }
}
// Generate these last so older test groups keep the same sequence of inputs.
for (const lang of ["Ru", "En"]) {
  const words = lexicon["cand" + lang].split("\n").slice(250,25000)
    .filter(s => s.length >= 6 && s.length <= 14);
  const rows = lang === "Ru" ? ["йцукенгшщзхъ","фывапролджэ","ячсмитьбю"] :
    ["qwertyuiop","asdfghjkl","zxcvbnm"];
  function neighbor(c) {
    const row = rows.find(l => l.includes(c));
    if (!row) return null;
    const i = row.indexOf(c);
    return row[i+(rand(2) ? -1 : 1)] ?? row[i===0 ? 1 : i-1];
  }
  for (let i = 0; i < 1000; i++) {
    const word = words[rand(words.length)], chars = word.split("");
    const j = 1 + rand(word.length-2);
    const positions = chars.map((_,k) => k).filter(k => k>0 && k!==j && k!==j+1);
    const k = positions[rand(positions.length)];
    chars[j] = neighbor(chars[j]);
    if (!chars[j]) continue;
    evaluate(lang + " adjacent", chars.join(""), word);
    chars.splice(k,0,neighbor(chars[k-1]));
    evaluate(lang + " adjacent+extra", chars.join(""), word);
  }
}
if (parity) fs.writeFileSync(process.argv[3],parity.join("\n")+"\n");
console.table(stats);
const totals = {correct:0,skipped:0,wrong:0,hints:0,matchingHints:0};
for (const [group, result] of Object.entries(stats)) {
  if (group === "protected" || group.endsWith("unchanged")) continue;
  for (const key of Object.keys(totals)) totals[key] += result[key];
}
console.log(JSON.stringify(totals));
// Frozen balanced benchmark. Other seeds and modes have different baselines.
if (process.argv.includes("--gate") && (mode!=="balanced" ||
    Number(process.env.UNTYPO_TEST_SEED||4545331)!==4545331 || totals.correct<15158 ||
    totals.wrong>8 || totals.matchingHints<491 || totals.hints-totals.matchingHints>88))
  process.exitCode=1;
if (stats.protected.wrong || stats["Ru unchanged"].wrong || stats["En unchanged"].wrong)
  process.exitCode = 1;
