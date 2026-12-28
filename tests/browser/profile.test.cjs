const {test}=require("node:test");
const assert=require("node:assert/strict");
const model=require("../../browser/profile.js");
test("only one RU/EN typing slip is counted, not messages",()=>{
  const p=model.create();
  for(const pair of [["hi","ho"],["слова тут","слово тут"],["пароль1","пароль2"],["так","так"],["hello","ответ"],["letter","lots"]])
    assert.equal(p.learn(...pair),false);
  assert.deepEqual(p.snapshot(),{});
  for(const [a,b] of [["проврею","проверю"],["инфрмация","информация"],["подрруга","подруга"],["севодня","сегодня"]])assert.ok(p.learn(a,b));
  assert.equal(p.count(),4);
  assert.doesNotMatch(JSON.stringify(p.snapshot()),/проврею|проверю|информация/);
  assert.equal(model.create(p.snapshot()).count(),4);
});
test("evidence transfers across words, skips ties and unrelated scripts",()=>{
 const p=model.create(), list=[[1,200,"первый"],[1,300,"двери"]];
 assert.equal(p.choose("двреи",list),null);
 for(let i=0;i<3;i++)p.learn("проврею","проверю");
 assert.equal(p.choose("двреи",list),"двери");
 assert.equal(p.choose("wrong",[[1,12,"wrnog"]]),null);
 assert.equal(model.create({"secret word":800,"__proto__":4}).count(),0);
 assert.equal(p.choose("двреи",[[1,51000,"двери"]]),null);
});
test("a personal hint transfers to a different word and never changes auto decisions",()=>{
 const lexicon=JSON.parse(require("node:zlib").gunzipSync(require("node:fs").readFileSync(require("node:path").resolve(__dirname,"../../browser/lexicon.json.gz"))));
 const r={...require("../../browser/rules.json"),lexicon}, build=require("../../browser/engine.js").createEditor;
 const profile=model.create(), edit=build(r,{profile});
 for(let i=0;i<3;i++)profile.learn("проврею","проверю");
 assert.equal(edit("размре "),null);
 assert.equal(edit.hint("размре ").after,"размер");
 assert.equal(build(r,{profile,dictionaryOnly:true}).hint("размре "),null);
 assert.equal(build(r,{profile,ignored:"размре"}).hint("размре "),null);
 profile.reload({});
 assert.equal(edit.hint("размре "),null);
});
