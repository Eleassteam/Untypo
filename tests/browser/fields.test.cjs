const { test } = require("node:test");
const assert = require("node:assert/strict");
const { safeField, apply, canUndo, reverse } = require("../../browser/fields.js");

test("accept ordinary fields and reject sensitive field metadata before reading their value", () => {
  const text = { kind: "input", type: "text", autocomplete: "", metadata: "", inputMode: "" };
  assert.equal(safeField(text), true);
  assert.equal(safeField({ ...text, kind: "textarea" }), true);
  assert.equal(safeField({ ...text, kind: "plain" }), true);
  for (const attrs of [
    {type:"password"}, {type:"email"}, {type:"number"}, {type:"tel"}, {type:"url"}, {kind:"rich"},
    {privateContext:true}, {inputMode:"numeric"}, {masked:true}, {autocomplete:"one-time-code"},
    {autocomplete:"section-a billing cc-name"}, {autocomplete:"new-password"}, {autocomplete:"username"},
    {metadata:"Повторите пароль"}, {metadata:"Код из СМС"}, {metadata:"номер карты"},
    {metadata:"API_KEY"}, {metadata:"recoveryPhrase"}, {metadata:"secret-token"}, {metadata:"otpCode"}
  ]) {
    assert.equal(safeField({ ...text, ...attrs, get value() { throw Error("protected"); } }), false, JSON.stringify(attrs));
  }
});

const field = {};
const state = { field, text:"я незнаю сегодня", caret:9, maxLength:50 };
const edit = { start:2, before:"незнаю", after:"не знаю" };

test("edits adjust the caret by the actual length delta and leave the suffix unchanged", () => {
  const changes = [];
  const undo = apply(state, edit, change => changes.push(change));
  assert.equal(changes.length, 1);
  assert.deepEqual(changes[0], {start:2, end:8, text:"не знаю", caret:10});
  const after = {field, text:"я не знаю сегодня", caret:10, maxLength:50};
  assert.equal(canUndo(after, undo), true);
  assert.equal(reverse(after, undo, change => changes.push(change)), true);
  assert.deepEqual(changes[1], {start:2, end:9, text:"незнаю", caret:9});
});

test("undo refuses moved carets, changed words, different fields and changed lengths", () => {
  const undo = apply(state, edit, () => {});
  const after = {field, text:"я не знаю сегодня", caret:10, maxLength:50};
  for (const other of [null, {...after, field:{}}, {...after, caret:9}, {...after, text:"я не могу сегодня"},
    {...after, text:"я не знаю!сегодня"}, {...after, text:after.text+"!"}]) {
    assert.equal(reverse(other, undo, () => assert.fail("stale write")), false);
  }
  assert.equal(canUndo(after, null), false);
});

test("maximum length and stale input prevent replacement", () => {
  const fail = () => assert.fail("invalid write");
  assert.equal(apply({...state, maxLength:16}, edit, fail), null);
  assert.equal(apply({...state, text:"я молчу  сегодня"}, edit, fail), null);
});
