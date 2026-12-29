const test = require("node:test");
const assert = require("node:assert/strict");
const {createEditor} = require("../../browser/engine.js");
const lexicon = JSON.parse(require("node:zlib").gunzipSync(
  require("node:fs").readFileSync(require.resolve("../../browser/lexicon.json.gz"))));
const rules = {...require("../../browser/rules.json"), lexicon};
const edit = createEditor(rules);

test("calendar cues include dates, declined weekdays and paired alternatives", () => {
  for (const [input, expected] of [
    ["on Frifay","Friday"], ["from Tueday","Tuesday"], ["Tuesday or Wednedsay","Wednesday"],
    ["in Septmeber","September"], ["last Augsut","August"], ["25 Decmeber","December"],
    ["по воскресеньяям","воскресеньям"], ["к четверргу","четвергу"], ["до вторнкиа","вторника"],
    ["в сентяббре","сентябре"], ["12 феврлая","февраля"]
  ]) assert.equal(edit(input+" ")?.after, expected, input);
});

test("a date cannot override a name, protected word, field mode or user rule", () => {
  for (const input of ["on April","in June","in May","or Frifay","ask Frifay","call Monady",
    "Alex or Monady","on FrIFay","on Freya","on Frifay.net","git log on Frifay","`on Frifay",
    "on @Frifay","on FRIFAY","id123 Decmeber","45 Decmeber"])
    assert.equal(edit(input+" "),null,input);
  for (const setting of [{mode:"cautious"},{dictionaryOnly:true},{ignored:"Friday"},{ignored:"on Frifay"},
      {ignored:"on"},{protectedTerms:["frifay"]},{protectedTerms:["friday"]}])
    assert.equal(createEditor(rules,setting)("on Frifay "),null);
  assert.equal(createEditor(rules,{ignored:"четвергу"})("к четверргу "),null);
  assert.equal(createEditor(rules,{protectedTerms:["четвергу"]})("к четверргу "),null);
  assert.equal(createEditor(rules,{snippets:"frifay=my event"})("on Frifay ")?.after,"my event");
});


test("every correctly spelt calendar entry survives its cues", () => {
  for (const group of rules.calendar) {
    for (const cue of group.left.split(" ")) for (const word of group.right.split(" ")) {
      const value = /^[a-z]/.test(word) ? word[0].toUpperCase()+word.slice(1) : word;
      const text = (cue==="#" ? "14" : cue)+" "+value+" ";
      assert.equal(edit(text),null,text);
    }
  }
});
