const { test } = require("node:test");
const assert = require("node:assert/strict");
const { readFileSync } = require("node:fs");
const { resolve } = require("node:path");
const { gunzipSync } = require("node:zlib");
const { createEditor } = require("../../browser/engine.js");
const { create } = require("../../browser/profile.js");
const { preview, review } = require("../../browser/fields.js");
const lexicon = JSON.parse(gunzipSync(readFileSync(resolve(__dirname,"../../browser/lexicon.json.gz"))));
const rules = {...require("../../browser/rules.json"),lexicon};
const editor = (profile,settings) => createEditor(rules,{learn:true,personalAuto:true,profile,...settings});

test("six confirmations of the same adjacent swap promote a hint, without learning from auto edits", () => {
  const profile = create({"rtте":8,"rtер":9,"riт":9});
  const edit = editor(profile);
  for (let i=0; i<5; i++) profile.learn("превый","первый");
  assert.equal(edit.hint("размре ").after,"размер");
  assert.equal(edit("размре "),null);
  profile.learn("средце","сердце");
  const saved = profile.snapshot();
  assert.deepEqual(edit("размре "),{start:0,before:"размре",after:"размер"});
  assert.equal(edit("можте "),null);
  assert.equal(edit("отправиь "),null);
  assert.deepEqual(profile.snapshot(),saved);
  profile.reload({});
  assert.equal(edit("размре "),null);
});

test("personal auto is a separate opt-in and preserves exclusions, context and modes", () => {
  const profile = create({"rtре":6,etgn:6});
  assert.equal(createEditor(rules,{learn:true,profile})("размре "),null);
  for (const options of [{learn:false},{personalAuto:false},{dictionaryOnly:true},{mode:"cautious"},
    {ignored:"размре"},{ignored:"размер"},{protectedTerms:["размре"]}])
    assert.equal(editor(profile,options)("размре "),null,JSON.stringify(options));
  const edit = editor(profile);
  for (const text of ["Размре ","РАЗМРЕ ","https://example.org/размре ","@размре ","размре.org ",
      "git commit размре ","`размре ","ник размре "]) assert.equal(edit(text),null,text);
  assert.equal(edit("размре ",7,3),null);
  assert.equal(edit("размре."),null);
  assert.equal(edit("размре:8080 ",7),null);
  assert.equal(editor(profile,{hints:false})("размре ")?.after,"размер");
  assert.equal(edit("thigns ")?.after,"things");
});

test("manual review separates prose after a comma without splitting layout words or code", () => {
  const edit = editor(null,{ignored:"пакет",protectedTerms:["утилита"]});
  const text = "превет,как дела? ghbdtn,друг! hello,world cgfcb,j";
  assert.equal(preview(text,review(text,edit)),"привет, как дела? привет, друг! hello, world спасибо");
  assert.equal(preview("привет,я здесь",review("привет,я здесь",edit)),"привет, я здесь");
  for (const value of ["https://example.org/превет,как","@превет,как","ник превет,как",
    "git commit превет,как","`превет,как`","\n```\nпревет,как\n```","пакет,друг","друг,утилита","3,14"])
    assert.equal(preview(value,review(value,edit)),value,value);
  assert.equal(edit("превет,как "),null);
});
