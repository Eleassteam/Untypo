const { test } = require("node:test");
const assert = require("node:assert/strict");
const { createEditor, siteInfo, typedBoundary, parseSnippets } = require("../../browser/engine.js");

const rules = {
  typos: { "превет": "привет", "незнаю": "не знаю", "ва скока": "во сколько", teh: "the" },
  layout: ["привет", "hello", "спасибо", "ещё", "пожалуйста", "сегодня"]
};
const { readFileSync } = require("node:fs");
const { gunzipSync } = require("node:zlib");
const { resolve } = require("node:path");

let cachedShippedRules = null;
function shippedRules() {
  if (cachedShippedRules) return cachedShippedRules;
  const base = resolve(__dirname, "../../browser");
  const rules = JSON.parse(readFileSync(resolve(base, "rules.json"), "utf8"));
  const lexicon = JSON.parse(gunzipSync(readFileSync(resolve(base, "lexicon.json.gz"))).toString("utf8"));
  cachedShippedRules = { ...rules, lexicon };
  return cachedShippedRules;
}

const edit = createEditor(rules);

test("shared grammar hints are optional, narrow and never applied implicitly", () => {
  const cases = JSON.parse(readFileSync(resolve(__dirname, "../fixtures/grammar.json"), "utf8"));
  for (const {text, expected, ...settings} of cases) {
    const correct = createEditor(shippedRules(), settings);
    assert.deepEqual(correct.hint(text), expected, text);
  }
  assert.equal(createEditor(shippedRules())("я думаю что "), null);
  assert.equal(createEditor(shippedRules(), {hints:false}).hint("I has "), null);
});

test("dictionary mode blocks guesses but keeps explicit rules and layout fixes", () => {
  const correct = createEditor(shippedRules(), { dictionaryOnly: true });
  assert.equal(correct("инфармация "), null);
  assert.equal(correct("превет ")?.after, "привет");
  assert.equal(correct("ghbdtn ")?.after, "привет");
  assert.equal(correct("rjvgm.nth ")?.after, "компьютер");
});

test("a punctuation key inside a layout word is not committed prematurely", () => {
  const correct = createEditor(shippedRules());
  for (const [keys, word] of [["cgfcb,j", "спасибо"], ["Xnj,s", "Чтобы"], ["hf,jnf.", "работаю"],
    ["nfr;t", "также"], ["ghtl]zdbnm", "предъявить"], ["clth;fnm", "сдержать"],
    ["cgfcb,", "спаси,"], ["cktle.obq", "следующий"], ["ltkf.n", "делают"]]) {
    let value = "✨ ";
    for (const key of keys + " ") {
      value += key;
      const change = correct(value);
      if (change) value = value.slice(0, change.start) + change.after + key;
    }
    assert.equal(value, "✨ " + word + " ", keys);
  }
});

test("sequential input keeps identifiers intact and corrects prose once the separator is confirmed", () => {
  for (const mode of ["cautious","balanced","aggressive"]) {
    const correct = createEditor(shippedRules(), { mode });
    for (const [raw, expected = raw] of [
      ["teh.org"], ["GHBDTN.net"], ["открой превет.txt"], ["порт teh:8080"], ["логин teh.smith@example.org"],
      ["запусти /help ghbdtn"], ["teh. превет: teh...", "the. привет: the..."], ["ghbdtn!", "привет!"]
    ]) {
      let text = "";
      for (const c of raw + " ") {
        text += c;
        if (!typedBoundary({isTrusted:true,inputType:"insertText",data:c})) continue;
        const edit = correct(text);
        if (!edit) continue;
        assert.equal(edit.start + edit.before.length, text.length - 1);
        text = text.slice(0,edit.start) + edit.after + c;
      }
      assert.equal(text, expected + " ", mode + " " + raw);
    }
  }
});

test("shipped dictionary works with layouts and mistaken Caps Lock", () => {
  const correct = createEditor(shippedRules());
  for (const [value, expected] of [["пРИВЕТ", "Привет"], ["пРЕВЕТ", "Привет"], ["hELLO", "Hello"],
    ["cgfcb,j", "спасибо"], ["превет", "привет"], ["ghbdtn", "привет"]])
    assert.equal(correct(value + " ")?.after, expected, value);
  for (const word of ["руку", "ПРИВЕТ", "iOS", "iPHONE"]) assert.equal(correct(word + " "), null);
});

test("a typed word boundary triggers one narrow replacement at the caret", () => {
  assert.deepEqual(edit("🌞 Превет привет", 10), { start: 3, before: "Превет", after: "Привет" });
  assert.deepEqual(edit("Незнаю!"), { start: 0, before: "Незнаю", after: "Не знаю" });
  assert.deepEqual(edit("ну ва скока "), { start: 3, before: "ва скока", after: "во сколько" });
  assert.equal(edit("TEH,").after, "THE");
  assert.equal(edit("превет"), null);
  assert.equal(edit("ПрЕвЕт "), null);
  assert.equal(edit("превет!abc", 7), null);
});

test("URLs, handles, code and protected words stay intact", () => {
  for (const input of ["#teh ", "@teh ", "a@teh ", "pre-teh ", "var_teh ", "/teh ",
    "teh@example.org ", "https://teh ", "example.teh ", "‘teh’s ", "a=teh ", "constructor "]) {
    assert.equal(edit(input), null, input);
  }
  const ignored = createEditor(rules, { ignored: "Превет, Teh\nghbdtn" });
  for (const word of ["превет", "TEH", "Ghbdtn"]) assert.equal(ignored(word + " "), null);
});

test("inline and fenced code are skipped through the closing delimiter", () => {
  const check = createEditor(rules, {snippets:"/brb=Back soon"});
  for (const input of ["`echo teh ", "до `foo /brb ", "``x ` тех превет ",
    "```js\nvar a = 0;\n  teh ", "```\n" + "line\n".repeat(50) + "превет ",
    "пишу `превет", "`a teh `"]) {
    const caret = input === "`a teh `" ? input.length - 1 : input.length;
    assert.equal(check(input, caret), null, input);
  }
  for (const input of ["`teh` teh ", "```js\nteh\n```\nteh ", "после `x` `y` teh "]) {
    assert.equal(check(input)?.after, "the", input);
  }
});

test("markup and URL fragments stay intact even at a quote", () => {
  const check = createEditor(rules, {snippets:"/brb=Back soon"});
  for (const input of ['<a title="teh ', '<div data-label="foo teh ', '<a href="/brb ',
    'https://exact.org/?word="teh ', 'src="teh ', '#"teh ', '@«превет '])
    assert.equal(check(input), null, input);
  assert.equal(check('Она сказала «превет ')?.after, "привет");
  assert.equal(check('<br> teh ')?.after, "the");
});

test("only recognized layout targets convert and the option can be disabled", () => {
  assert.equal(edit("Ghbdtn ").after, "Привет");
  assert.equal(edit("руддщ ").after, "hello");
  assert.equal(edit("hello "), null);
  assert.equal(edit("unknown "), null);
  assert.equal(createEditor(rules, { layout: false })("ghbdtn "), null);
});

test("layout conversion also handles punctuation on the English keyboard", () => {
  assert.equal(edit("cgfcb,j ").after, "спасибо");
  assert.equal(edit("Gj;fkeqcnf!").after, "Пожалуйста");
  assert.equal(edit("to` ").after, "ещё");
  assert.equal(edit("ctujlyz ").after, "сегодня");
});

test("snippets are literal, slash-prefixed and validated", () => {
  const personal = createEditor(rules, { snippets: "/адрес = Киев\n/brb=Back soon = 5 min" });
  assert.deepEqual(personal("/адрес "), { start: 0, before: "/адрес", after: "Киев" });
  assert.equal(personal("/brb ").after, "Back soon = 5 min");
  assert.equal(personal("адрес "), null);
  assert.equal(personal("example.org/brb "), null);
  assert.throws(() => parseSnippets("typo"));
  assert.throws(() => parseSnippets("/test =  "));
});

test("personal replacements take priority without expanding in a URL or command", () => {
  const personal = createEditor(rules, {snippets: "гитхаб=GitHub\nпревет=здарова\n/спс=Спасибо!"});
  assert.equal(personal("Гитхаб ").after, "GitHub");
  assert.equal(personal("превет ").after, "здарова");
  assert.equal(personal("/спс ").after, "Спасибо!");
  for (const word of ["мойгитхаб","@гитхаб","https://example.org/гитхаб","/гитхаб"])
    assert.equal(personal(word + " "), null);
  assert.equal(createEditor(rules, {snippets:"гитхаб=GitHub",ignored:"ГИТХАБ"})("гитхаб "),null);
  assert.throws(() => parseSnippets("гитхаб=GitHub\nГИТХАБ=Git"));
});

test("ignore paste, composition, synthetic input and non-boundaries", () => {
  const event = { isTrusted: true, data: " ", inputType: "insertText", isComposing: false };
  assert.equal(typedBoundary(event), true);
  for (const changes of [{isTrusted:false}, {inputType:"insertFromPaste"}, {isComposing:true},
    {data:"e"}, {data:"hello "}, {data:null}]) assert.equal(typedBoundary({...event, ...changes}), false);
});

test("site activation is scoped to the exact origin", () => {
  assert.equal(siteInfo("chrome://extensions"), null);
  assert.equal(siteInfo("about:blank"), null);
  assert.equal(siteInfo("file:///tmp/page"), null);
  assert.equal(siteInfo(undefined), null);
  const a = siteInfo("https://example.org:3000/x?a=1#top");
  assert.equal(a.origin, "https://example.org:3000");
  assert.equal(a.pattern, "https://example.org/*");
  assert.notEqual(a.origin, siteInfo("https://example.org:3001/").origin);
  assert.notEqual(a.pattern, siteInfo("https://m.example.org/").pattern);
});


test("shared C#/JS parity fixture produces identical narrow edits", () => {
  for (const file of ["caret_cases.json", "recognition_cases.json"]) {
    const cases = JSON.parse(readFileSync(resolve(__dirname, "../fixtures", file), "utf8"));
    for (const c of cases) {
      const edit = createEditor(shippedRules(), {
        layout: c.layout !== false, snippets: c.snippets || "", ignored: c.ignored || "",
        dictionaryOnly: c.dictionaryOnly === true, mode: c.mode
      });
      const got = edit(c.text, c.caret) ?? null;
      assert.deepEqual(got, c.expected, file + " " + JSON.stringify(c));
    }
  }
});

test("full-text dictionary without lexicon object still works for curated rules", () => {
  const plain = createEditor(require("../../browser/rules.json"));
  assert.equal(plain("превет ")?.after, "привет");
});

test("snippet key/value limits and Unicode letters match desktop validation", () => {
  assert.equal(parseSnippets("/" + "а".repeat(50) + "=ok").size, 1);
  assert.throws(() => parseSnippets("/" + "а".repeat(51) + "=ok"));
  assert.equal(parseSnippets("ў".repeat(40) + "=ok").size, 1);
  assert.throws(() => parseSnippets("ў".repeat(41) + "=ok"));
  assert.throws(() => parseSnippets("/ok=" + "x".repeat(2001)));
  assert.equal(parseSnippets("/ok=" + "x".repeat(2000)).get("/ok").length, 2000);
});

test("ignored list supports semicolon separators like desktop Preferences", () => {
  const check = createEditor(shippedRules(), { ignored: "превет; teh" });
  assert.equal(check("превет "), null);
  assert.equal(check("teh "), null);
});
