const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const {createEditor,typedBoundary} = require("../../browser/engine.js");
const rules = {...require("../../browser/rules.json"),
  lexicon: JSON.parse(require("node:zlib").gunzipSync(fs.readFileSync(require.resolve("../../browser/lexicon.json.gz"))))};
const edit = createEditor(rules);

function type(input) {
  let text = "";
  for (const data of input + " ") {
    text += data;
    if (!typedBoundary({isTrusted:true,inputType:"insertText",data})) continue;
    const item = edit(text);
    if (!item) continue;
    assert.equal(text.slice(item.start,item.start+item.before.length),item.before);
    text = text.slice(0,item.start) + item.after + text.slice(item.start+item.before.length);
  }
  return text.slice(0,-1);
}

test("defer uncertain layout fragments until a surrounding word provides evidence", () => {
  for (const [typed,intended] of [
    ["егкт щт ьн сфьукф","turn on my camera"],
    ["цу туув ф ешслуе","we need a ticket"],
    ["пщ ещ ыдууз","go to sleep"],
    ["ьщму ф дще","move a lot"],
    ["gbie bp ljvf","пишу из дома"],
    ["hf,jnf. d jabct","работаю в офисе"],
    ["ctujlyz yt hf,jnf.","сегодня не работаю"],
    ["ыутв ьу ф ьуыыфпу!","send me a message!"]
  ]) assert.equal(type(typed),intended,typed);
  assert.deepEqual(edit("turn щт ьн сфьукф "),{start:5,before:"щт ьн сфьукф",after:"on my camera"});
});

test("a layout run does not swallow valid words, identifiers, rejected edits or exceptions", () => {
  for (const word of ["d","e","yt","lj","bp","ф","шт","ше","ьн","рук","дще","фе","екн"])
    assert.equal(edit(word+" "),null,word);
  for (const input of ["D jabct","x_yt jabct","i jabct","@d jabct","d jabct","d /jabct","тг сфьукф"])
    assert.ok((edit(input+" ")?.start ?? 1)>0,input);
  for (const input of ["рук сфьукф","лун сфьукф","пара шт сфьукф","2 шт сфьукф","ваши и мои рук сфьукф"])
    assert.equal(edit(input+" ")?.before,"сфьукф",input);
  for (const input of ["git upload d jabct ","`пщ ещ ыдууз ","const ьн сфьукф ","@пщ.еще "])
    assert.equal(edit(input),null,input);
  for (const opt of [{ignored:"yt"},{ignored:"не"},{protectedTerms:["yt"]},{snippets:"yt=Видео"},
    {dictionaryOnly:true},{mode:"cautious"}])
    assert.equal(createEditor(rules,opt)("я yt ljvf ")?.before,"ljvf",JSON.stringify(opt));
  assert.equal(createEditor(rules,{layout:false})("я yt ljvf "),null);
});

test("long improbable letter sequences may map to rare, attested words", () => {
  assert.equal(type("pfukzyb"),"загляни");
  assert.equal(type("gjldbym"),"подвинь");
  for (const opt of [{ignored:"загляни"},{ignored:"pfukzyb"},{mode:"cautious"},{dictionaryOnly:true},{layout:false}])
    assert.equal(createEditor(rules,opt)("pfukzyb "),null,JSON.stringify(opt));
});

test("a missing layout switch can put a letter and sentence punctuation on the same key", () => {
  assert.equal(type("vtxnf.. Xbnf.. jnghfdkz.. pfdthif.!"),"мечтаю. Читаю. отправляю. завершаю!");
  assert.equal(type("Pfukzyb, ghbdtn..."),"Загляни, привет...");
  for (const typed of ["hello..", "npm test vtxnf..", "user.name", "my.vtxnf.", "https://test.local/x", "file.html.."])
    assert.equal(type(typed),typed);
});

test("safe layout onsets require inflection or a second corroborating word", () => {
  for (const [source,target] of [
    ["yf vjht","на море"],["yf cdzpb","на связи"],["yt jnrhjtncz","не откроется"],
    ["z ghj vepsre","я про музыку"],["z pf ghjtrn","я за проект"],["dsqlb","выйди"],
    ["пшму ше","give it"],["сфдд ьу","call me"],["пщщв ощи","good job"]
  ]) assert.equal(type(source),target,source);
  for (const settings of [{layout:false},{dictionaryOnly:true},{mode:"cautious"},{ignored:"ьу"},{ignored:"me"}])
    assert.equal(createEditor(rules,settings)("call ьу "),null);
});

test("normal names, small words, mixed languages and code are preserved", () => {
  for (const source of [
    "это не на английском","я не в Риме","Jon и Max на месте","Ли и Ян","ты на связи?",
    "Anna, позови Max","Mark живёт в Петербурге","Tim is in Berlin","Mark is on my team",
    "Пётр and Jane","have you met Иван?","он в Лондоне","по пути с Max","Даня и Jon на связи",
    "Jon ше","Mark ше","Mark ощи","Tim ьу","try гы","send гы","да это код на C","I like C and R",
    "open ру","name Ше","check Ше","я за проект","мы не против","use x in R",
    "git checkout yf vjht","let z = 1","const yt = 3","`yf cdzpb`","z","e","d","yt","yf"
  ]) assert.equal(type(source),source,source);
  for (const source of ["z ghbdtn","e vtyz","d ghbdtn","yt ghbdtn","yt ghtdtn","YF vjht","vs ghbdtn"])
    assert.ok((edit(source+" ")?.start ?? 1)>0,source);
});

test("ordinary RU, EN and mixed messages keep names and surrounding short words intact", () => {
  const names = [
    "Tim Max Jo Anna Mary Ken Marc Dani Sean Li May Kyle Mei Jacob Jane Jade Rose Gary Penny Peter Amy William Alex",
    "Jackson Bob Natalie Rion Ana Eva Rebecca James Grace Luke Sarah Ben Cole Tom Mia Liam Sophia Mark Kai John Adam Olga Sofia Leon Lily Ian",
    "Диана Алина Майя Артём Денис Дима Лера Нина Виктор Никита Анна Пётр Мария Ян Глеб Люк Света Ваня Илья Соня Олег",
    "Павел Роман Сергей Егор Катя Даша Рита Аня Тина Ник Лиза Саша Тим Ксюша Ольга Ева Оля Марк Даня"
  ].join(" ").split(" ");
  for (const name of names) for (const line of [
    "@","@ и я","@ не на месте","@ на связи","я и @","@ is here","do you know @?",
    "@ in Berlin","@ и Max","говорил с @","@ и Jon","call @","ask @ first"
  ]) {
    const input = line.replace("@",name);
    assert.equal(type(input),input,input);
  }
});
