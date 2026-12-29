const { test } = require("node:test");
const assert = require("node:assert/strict");
const { readFileSync } = require("node:fs");
const { resolve } = require("node:path");
const { runInNewContext } = require("node:vm");
const { createEditor } = require("../../browser/engine.js");
const fields = require("../../browser/fields.js");
const rules = {
  typos: { "превет":"привет", "незнаю":"не знаю", teh:"the" },
  layout: ["привет"], review: { "я думаю что":"я думаю, что" }
};

test("review includes hints, spelling, layout and the final word, preserving punctuation and unselected text", () => {
  const text = "🌐 я думаю что превет!\nghbdtn. незнаю";
  assert.equal(typeof fields.review, "function");
  const rows = fields.review(text,createEditor(rules));
  assert.deepEqual(rows.map(r => r.before), ["я думаю что","превет","ghbdtn.","незнаю"]);
  assert.equal(fields.preview(text,rows), "🌐 я думаю, что привет!\nпривет. не знаю");
  assert.equal(fields.preview(text,[rows[1],rows[3]]), "🌐 я думаю что привет!\nghbdtn. не знаю");
  assert.equal(fields.preview(text,[]),text);
});

test("review leaves technical strings, commands, code blocks and excluded terms alone", () => {
  const text = ["teh.org https://teh.org/teh user@teh.org teh:8080 @teh #teh /ok",
    "git commit -m 'teh'", "`teh`", "```js", "teh", "```",
    "превет ghbdtn незнаю", "teh."].join("\n");
  const edit = createEditor(rules,{ignored:"превет", protectedTerms:["незнаю"],layout:false,snippets:"/ok=teh"});
  assert.equal(typeof fields.review, "function");
  assert.equal(fields.preview(text,fields.review(text,edit)),text.slice(0,-4)+"the.");
});

test("the review command targets only the current top frame and forwards no text", () => {
  const read = name => readFileSync(resolve(__dirname,"../../browser",name),"utf8");
  const { commands } = JSON.parse(read("manifest.json"));
  const registered = Object.entries(commands).find(([,c]) => c.suggested_key.default === "Alt+Shift+G");
  assert.ok(registered, "missing review shortcut");
  let send;
  const sent = [];
  const chrome = {
    runtime:{onMessage:{addListener(){}}},
    commands:{onCommand:{addListener(f){send=f}}},
    permissions:{onRemoved:{addListener(){}}},
    tabs:{sendMessage:async (id,msg,opts)=>sent.push([id,msg,opts.frameId])}
  };
  runInNewContext(read("background.js"),{chrome,importScripts(){}});
  send(registered[0],{id:17});
  send(registered[0],undefined);
  send("unknown",{id:17});
  assert.deepEqual(sent,[[17,"review",0]]);
});
