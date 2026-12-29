const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs"), zlib = require("node:zlib");
const {createEditor, typedBoundary} = require("../../browser/engine.js");
const rules = {...require("../../browser/rules.json"),
  lexicon: JSON.parse(zlib.gunzipSync(fs.readFileSync(require.resolve("../../browser/lexicon.json.gz"))))};
const edit = createEditor(rules);

function replay(input, editor = edit) {
  let text = "";
  for (const data of input + " ") {
    text += data;
    if (!typedBoundary({isTrusted:true, inputType:"insertText", data})) continue;
    const change = editor(text);
    if (!change) continue;
    const {start,before,after} = change;
    assert.equal(text.slice(start,start+before.length),before);
    text = text.slice(0,start) + after + text.slice(start+before.length);
  }
  return text;
}

test("keep expressive vowels in short chat words, including hints", () => {
  for (const word of ["вооот","coool","дааа","noooo","ууух","heeeey"]) {
    assert.equal(replay(word),word+" ");
    assert.equal(edit.hint(word+" "),null);
  }
});

test("a modal verb and plural subject disambiguate inflection errors", () => {
  for (const [input,expected] of [
    ["можно добавиь папку", "можно добавить папку"],
    ["нужно обновиь страницу", "нужно обновить страницу"],
    ["вы провериил ссылку", "вы проверили ссылку"],
    ["они сделаил выбор", "они сделали выбор"],
    ["буду тестиорвать заново", "буду тестировать заново"],
    ["они провериил и решили обновить", "они проверили и решили обновить"]
  ]) assert.equal(replay(input),expected+" ");
});

test("short repairs require conversational context", () => {
  for (const [input,expected] of [
    ["гле встречаемся", "где встречаемся"],
    ["знаешь кгда вернёмся", "знаешь когда вернёмся"],
    ["встреть мня вечером", "встреть меня вечером"],
    ["мы тбя оень ждём", "мы тебя очень ждём"],
    ["пора домй", "пора домой"],
    ["please chek the address", "please check the address"],
    ["let me chek first", "let me check first"],
    ["let us chek again", "let us check again"]
  ]) assert.equal(replay(input),expected+" ");
});

test("mixed keyboard, visual and transliteration slips need a unique dictionary reading", () => {
  for (const [input,expected] of [
    ["спасиbо за пoмoщь", "спасибо за помощь"],
    ["зaвтрa утром", "завтра утром"],
    ["аnswеr soon", "answer soon"],
    ["ghjdth. позже", "проверю позже"]
  ]) assert.equal(replay(input),expected+" ");
});

test("ambiguous names, technical text and deliberate exceptions stay untouched", () => {
  for (const input of ["встреть Барта", "барт", "я мгу", "это МГУ", "эт норм", "Гле", "парк Гле",
    "я встретил Chek", "зови мня_42", "tell me chek", "npm install chek", "let us chek.json",
    "мы закончил", "они начали", "я увидел провериил", "привет ChatГПТ", "прoеKT",
    "мой ник пpoект", "почта спасиbо@example.test", "https://example.org/пpoект", "@зaвтрa"])
    assert.equal(replay(input),input+" ");
  for (const settings of [{layout:false}, {dictionaryOnly:true}, {mode:"cautious"}, {ignored:"проект"},
      {protectedTerms:["пpoект"]}]) assert.equal(replay("пpoект",createEditor(rules,settings)),"пpoект ");
  for (const settings of [{dictionaryOnly:true}, {mode:"cautious"}, {ignored:"проверили"},
      {protectedTerms:["провериил"]}]) assert.equal(replay("вы провериил",createEditor(rules,settings)),"вы провериил ");
});

test("short names, file formats and competing script readings cannot trigger an automatic guess", () => {
  for (const input of ["Тайр приехал", "учитывай EXIF", "пишу в docx", "AVIF", "heif", "AppX", "apng",
      "вопроce", "ceтки", "ukаза"]) assert.equal(replay(input), input+" ");
  assert.equal(replay("Превет, сохрани docx"), "Привет, сохрани docx ");
});

test("declarations protect their first identifier before the operator is typed", () => {
  for (const text of ["let ghbdtn = false", "const teh = 21", "class prevet extends Base",
      "var превет = 42", "def teh(x)", "  function ghbdtn () {}"]) assert.equal(replay(text),text+" ");
  assert.equal(replay("let us sned it"),"let us send it ");
});

test("recover key repeats and unambiguous short swaps in ordinary prose", () => {
  for (const [input,output] of [["we fflash twice", "we flash twice"], ["I bbring snacks", "I bring snacks"],
      ["они ттут", "они тут"], ["ББудем рядом", "Будем рядом"], ["Close tthe door", "Close the door"],
      ["надо вписывать нномер", "надо вписывать номер"], ["Видел ррыбу", "Видел рыбу"]])
    assert.equal(replay(input),output+" ");
  for (const input of ["наш поезд ввезут завтра", "we use ssh", "мы ооочень рады", "hey @bbring", "I use AWS",
      "они жж", "js npm", "java spring", "Привет, Тайр", "он ввёл ответ", "мне нравится CMake", "foo bbring.org"])
    assert.equal(replay(input),input+" ");
  for (const settings of [{dictionaryOnly:true},{mode:"cautious"},{ignored:"bring"},{ignored:"bbring"},{protectedTerms:["bbring"]}])
    assert.equal(replay("you bbring",createEditor(rules,settings)),"you bbring ");
});

test("an accidental space can only be repaired across unprotected word fragments", () => {
  for (const [input,output] of [["they wi ndow shop", "they window shop"], ["we tr avel often", "we travel often"],
      ["открой окн о", "открой окно"], ["встретимся за втра", "встретимся завтра"],
      ["скажи се годня", "скажи сегодня"], ["let us dra w", "let us draw"]])
    assert.equal(replay(input),output+" ");
  for (const text of ["a way out", "the rapist", "he is at home", "on line", "I am here", "на встречу", "по этому делу", "за то",
      "мы с тобой", "в окно", "стоит на месте", "мы за шлифт", "in  side", "https://wi.ndow","the ID"])
    assert.equal(replay(text),text+" ");
  for (const settings of [{dictionaryOnly:true},{mode:"cautious"},{ignored:"window"},{ignored:"wi"},{protectedTerms:["wi"]}])
    assert.equal(replay("they wi ndow",createEditor(rules,settings)),"they wi ndow ");
});

test("separate fused function words only when there is one reading", () => {
  for (const [input,output] of [["theycan help", "they can help"],["we do needthe report","we do need the report"],
    ["почемуони молчат", "почему они молчат"], ["сегоднямы идём", "сегодня мы идём"]])
    assert.equal(replay(input),output+" ");
  for (const input of ["their report", "without you", "wherever", "мысль", "чтение", "someone", "wethink42",
    "I needto", "http://theycan.net", "my nick theycan", "see readme", "check justfile", "our codeowners",
    "open dockerfile", "покажи роут", "we use whereis"]) assert.equal(replay(input),input+" ");
});

test("each enabled topic protects all its forms during typing and leaves nearby prose editable", () => {
  const catalog = require("../../browser/topics.json");
  for (const [group,word] of Object.entries({gaming:"квестами",development:"пайплайнах",ai:"инференсом",internet:"реакциями"})) {
    const protectedTerms=catalog[group];
    assert.ok(protectedTerms.includes(word), group);
    const editor=createEditor(rules,{protectedTerms});
    for (const term of protectedTerms) {
      assert.equal(replay("севодня про "+term,editor),"сегодня про "+term+" ");
      assert.equal(editor.hint("про "+term+" "),null,term);
    }
  }
});

test("small words need a grammatical or conversational cue", () => {
  for (const [text,expected] of [
    ["we must tke care","we must take care"], ["you could sve that","you could save that"],
    ["i saw yur ticket","i saw your ticket"], ["last wek in town","last week in town"],
    ["хочу вернуься","хочу вернуться"], ["ты взл куртку","ты взял куртку"],
    ["можно подключиься","можно подключиться"], ["по-моемк","по-моему"],
    ["whaat’s up","what’s up"], ["thhey're on time","they're on time"]
  ]) assert.equal(replay(text),expected+" ");
  for (const input of ["tke","sve","my LTE","you can see","you can sew","we must ski","the fund",
    "a fight","код tke","we must @tke", "пёс моешь", "открой tke.io", "npm run tke"])
    assert.equal(replay(input),input+" ");
  for (const pref of [{mode:"cautious"},{dictionaryOnly:true},{ignored:"take"},{ignored:"tke"},{protectedTerms:["tke"]}])
    assert.equal(replay("we must tke",createEditor(rules,pref)),"we must tke ");
});

test("rank supported spelling repairs in ordinary prose", () => {
  for (const [input,out] of [
    ["только что ншаёл адрес","только что нашёл адрес"],
    ["вернись вчреа","вернись вчера"],
    ["холодный дждь","холодный дождь"],
    ["потом скачаал оба файла","потом скачал оба файла"],
    ["did you mean riht now","did you mean right now"],
    ["we bought a mvie","we bought a movie"],
    ["the light is bsck","the light is back"],
    ["let me check the sharnig settings","let me check the sharing settings"]
  ]) assert.equal(replay(input),out+" ");
  for (const input of ["ахаах","он купил Редита","это Мёд","переход в API","is this your GitHub","new CSS file","join the discord","name Coool","мой ник подскажы"])
    assert.equal(replay(input),input+" ");
  for (const settings of [{mode:"cautious"}, {dictionaryOnly:true}, {ignored:"дождь"}, {protectedTerms:["дждь"]}])
    assert.equal(replay("это дждь",createEditor(rules,settings)),"это дждь ");
});

test("short real words, chat phrases and technical names survive in full sentences", () => {
  for (const input of ["after the reboot", "you can sew","he will sip", "the sow", "they said yup",
      "your CPU", "our gpu", "я из конфы","ты из нового чата","милота","после ребута всё нормально",
      "пора чилить","откати до мержа","помоги с LDAP","this is my LTE","дома есть кот"])
    assert.equal(replay(input),input+" ");
});
