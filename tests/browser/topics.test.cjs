const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs"), zlib = require("node:zlib");
const engine = require("../../browser/engine.js");
const rules = require("../../browser/rules.json");
const lexicon = JSON.parse(zlib.gunzipSync(fs.readFileSync(require.resolve("../../browser/lexicon.json.gz"))));
const topics = require("../../browser/topics.js");
const catalog = require("../../browser/topics.json");

test("selected topics protect their exact terms across both languages", () => {
  assert.deepEqual(topics.words(catalog, ""), []);
  const words = topics.words(catalog, "gaming,development ai internet");
  assert.equal(words.length, new Set(words).size);
  for (const word of ["катку", "нерфа", "апнуть", "loot", "мержа", "коммитом", "commits",
    "промптами", "embeddings", "редита", "редиты", "кринжа", "reddit"]) assert.ok(words.includes(word), word);
  assert.ok(!topics.words(catalog, "gaming").includes("мержа"));
  assert.deepEqual(topics.words(catalog, "constructor __proto__ *"), []);
  for (const word of words) {
    assert.equal(Object.hasOwn(rules.typos, word), false, word);
    assert.equal(Object.hasOwn(rules.context, word), false, word);
  }
  const edit = engine.createEditor({...rules, lexicon}, {protectedTerms: words});
  for (const text of ["откат до мержа ", "статус РОУТА ", "с редита ", "пару промптов "]) {
    assert.equal(edit(text), null, text);
    assert.equal(edit.hint(text), null, text);
  }
  assert.equal(edit("после мержа севодня ").after, "сегодня");
  assert.equal(edit("открой репо ghbdtn ").after, "привет");
  assert.equal(edit("превет ").after, "привет");
});

test("import/export preserves spelling and selected custom words only", () => {
  const pack = topics.create("Моя игра", "Лютик,лютик \nЛютика\tPvP-2,1С");
  assert.deepEqual(pack.words, ["Лютик", "Лютика", "PvP-2", "1С"]);
  const json = topics.export(pack);
  assert.deepEqual(JSON.parse(json), {version:1, name:"Моя игра", words:pack.words});
  assert.deepEqual(topics.parse("\ufeff"+json), pack);
  assert.deepEqual(topics.words(catalog,"custom",json), pack.words);
  assert.deepEqual(topics.words(catalog,"custom",""), []);
  assert.deepEqual(topics.words(catalog,"gaming","{"), topics.words(catalog,"gaming"));
  assert.throws(() => topics.words(catalog,"custom","{"));
  const edit = engine.createEditor({...rules, lexicon}, {protectedTerms: topics.words(catalog,"custom",
    topics.export(topics.create("Ник","превет")))});
  assert.equal(edit("Превет "), null);
  assert.equal(edit("севодня ").after, "сегодня");
});

test("invalid or oversized imports cannot introduce actions or silently drop entries", () => {
  const valid = {version:1,name:"Клуб",words:["герой"]};
  for (const value of [null, [], {}, {...valid,version:2}, {...valid,run:"echo"}, {...valid,words:"герой"},
      {...valid,name:"   "}, {...valid,name:"<html>"}, {...valid,name:"a".repeat(49)},
      ...[[], [null], ["слово фраза"], ["id/arg"], ["привет","/run"], ["."], ["123"],
        ["сло\u202eво"], ["_слово"], ["ab-"], ["a".repeat(41)], Array(1025).fill("ok")].map(words => ({...valid,words}))])
    assert.throws(() => topics.parse(JSON.stringify(value)));
  assert.throws(() => topics.parse('{"version":1,"name":"A","words":["yes"],"name":"B"}'));
  assert.throws(() => topics.parse(" ".repeat(131072)+JSON.stringify(valid)));
  assert.throws(() => topics.create("Клуб","я".repeat(40).padEnd(131072)));
  assert.throws(() => topics.export({...valid,words:["!"]}));
  const limit = topics.create("A".repeat(48),Array.from({length:1024}, (_,i) => "я".repeat(36)+i).join(" "));
  assert.equal(topics.parse(topics.export(limit)).words.length,1024);
});

test("terms protect the source only, while the user's explicit replacements take priority", () => {
  const protectedTerms = topics.words(catalog, "ai development").concat(["врят", "privet"]);
  const edit = engine.createEditor({...rules, lexicon},{protectedTerms});
  assert.equal(edit("trasnformers ").after,"transformers");
  assert.equal(edit("кодеска ").after,"кодекса");
  assert.equal(edit("врят ли "),null);
  assert.equal(edit.hint("privet "),null);
  const personal = engine.createEditor({...rules, lexicon},{protectedTerms, snippets:"мержа=слияния"});
  assert.equal(personal("после мержа ").after,"слияния");
});
