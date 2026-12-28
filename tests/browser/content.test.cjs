const { readFileSync } = require("node:fs");
const { resolve } = require("node:path");
const { runInNewContext } = require("node:vm");
const { test } = require("node:test");
const assert = require("node:assert/strict");

const content = readFileSync(resolve(__dirname, "../../browser/content.js"), "utf8");

// Isolated boundary for Chrome APIs. No browser, site or personal profile is opened.
async function page(enabled = true, options = {}) {
  const origin = "https://example.org";
  const settings = enabled ? { [origin]: options } : {};
  const listeners = {};
  const field = {
    classList: Object.assign(new Set(), { remove: Set.prototype.delete }), isConnected: true, localName: "input", type: "text", maxLength: -1,
    closest: selector => field.role === "code" && selector.includes("role") ? field : null,
    getAttribute: key => field[key] ?? null, dispatchEvent: () => true,
    setRangeText(text, start, end) { this.value = this.value.slice(0,start) + text + this.value.slice(end); },
    setSelectionRange(start, end) { this.selectionStart = start; this.selectionEnd = end; }
  };
  const document = {
    activeElement: field,
    addEventListener(name, f) { listeners[name] = f; },
    removeEventListener(name) { delete listeners[name]; }
  };
  const selection = {
    isCollapsed: true, rangeCount: 1,
    collapse(node, offset) { this.anchorNode = this.focusNode = node; this.anchorOffset = this.focusOffset = offset; }
  };
  const window = { getSelection: () => selection };
  window.top = window;
  const context = {
    untypoEngine: require("../../browser/engine.js"), untypoFields: require("../../browser/fields.js"),
    document, window, Node: { TEXT_NODE: 3, ELEMENT_NODE: 1 }, location: { origin }, getComputedStyle: () => ({}), InputEvent: class {},
    chrome: {
      storage: {
        local: { get: async () => settings },
        onChanged: { addListener(f) { listeners.change = f; } }
      },
      runtime: {
        id: "test", onMessage: { addListener(f) { listeners.message = f; } },
        sendMessage: async () => ({typos: { "незнаю": "не знаю" }, layout:[]})
      }
    }
  };
  await runInNewContext(content, context);
  return {
    field, selection, document,
    focus(target) { document.activeElement = target; listeners.focusin?.({target}); },
    fire(data = " ") { listeners.input?.({target:field, data, inputType:"insertText", isTrusted:true}); },
    input() {
      field.value = "я незнаю сегодня";
      field.setSelectionRange(9,9);
      this.fire();
    },
    revoke() {
      delete settings[origin];
      listeners.change({ [origin]: {} }, "local");
    },
    async enable() {
      settings[origin] = options;
      await context.untypoReady();
    },
    undo() {
      let result;
      listeners.message("undo", {id:"test"}, value => { result = value; });
      return result;
    }
  };
}

test("browser ownership tracks only an enabled focused field and disappears on revoke", async () => {
  const p = await page(false), marker = "untypo-extension-active";
  assert(!p.field.classList.has(marker));
  await p.enable();
  assert(p.field.classList.has(marker));
  p.focus({});
  assert(!p.field.classList.has(marker));
  p.focus(p.field);
  assert(p.field.classList.has(marker));
  p.revoke();
  assert(!p.field.classList.has(marker));
});

test("undo after a new typed letter retains the letter, suffix and caret", async () => {
  const p = await page();
  p.input();
  p.field.value = "я не знаю хсегодня";
  p.field.setSelectionRange(11,11);
  p.fire("х");
  assert.equal(p.undo(), true);
  assert.equal(p.field.value, "я незнаю хсегодня");
  assert.equal(p.field.selectionStart,10);
});

test("two successful undos suppress only that word in the current page until disabled", async () => {
  const p = await page();
  p.input();
  assert.equal(p.undo(), true);
  p.input();
  assert.equal(p.undo(), true);
  p.field.value = "я НЕЗНАЮ сегодня";
  p.field.setSelectionRange(9, 9);
  p.fire();
  assert.equal(p.field.value, "я НЕЗНАЮ сегодня");
  assert.equal(p.undo(), false);
  const other = await page();
  other.input();
  assert.equal(other.field.value, "я не знаю сегодня");
  p.revoke();
  await p.enable();
  p.input();
  assert.equal(p.field.value, "я не знаю сегодня");
});

test("a rejected undo does not teach an exception and explicit commands stay available", async () => {
  const p = await page(true, { snippets: "/ok=готово" });
  p.input();
  p.field.setSelectionRange(0, 0);
  assert.equal(p.undo(), false);
  p.input();
  assert.equal(p.undo(), true);
  p.input();
  assert.equal(p.field.value, "я не знаю сегодня");
  for (let i = 0; i < 3; i++) {
    p.field.value = "/ok ";
    p.field.setSelectionRange(4, 4);
    p.fire();
    assert.equal(p.field.value, "готово ");
    assert.equal(p.undo(), true);
  }
});

function textNode(data) {
  return {
    nodeType: 3, data,
    replaceData(start, count, replacement) {
      this.data = this.data.slice(0,start) + replacement + this.data.slice(start + count);
    }
  };
}

function block(localName, ...children) {
  const el = {
    nodeType: 1, localName, childNodes: children, firstChild: children[0],
    closest: () => null, getAttribute: name => el[name] ?? null,
    hasAttribute: name => Object.hasOwn(el, name)
  };
  for (const child of children) child.parentElement = el;
  return el;
}

async function editable(...children) {
  const pageState = await page();
  const { field } = pageState;
  Object.assign(field, { isContentEditable: true, localName: "div", childNodes: children, firstChild: children[0] });
  for (const child of children) child.parentElement = field;
  return pageState;
}

test("ProseMirror only permits plain paragraphs at an editable root", async () => {
  for (const mode of ["plain", "readonly", "nested", "markup"]) {
    const word = textNode("незнаю ");
    const p = await editable(block("p",mode === "markup" ? block("strong",word) : word));
    p.field.closest = selector => selector === ".ProseMirror" ? (mode === "nested" ? {} : p.field) : null;
    p.field.contenteditable = mode === "readonly" ? "false" : "true";
    p.selection.collapse(word,7);
    p.fire();
    assert.equal(word.data, mode === "plain" ? "не знаю " : "незнаю ");
  }
});

test("multiline editors replace only the selected text node and undo in place", async () => {
  for (const name of ["p", "div"]) {
    const node = textNode("🌐 незнаю сегодня");
    const first = textNode("первая строка");
    const last = textNode("последняя строка");
    const row = block(name, node);
    const p = await editable(block(name, first), row, block(name, last));
    p.selection.collapse(node, 10);
    p.fire();
    assert.equal(node.data, "🌐 не знаю сегодня");
    assert.equal(p.selection.anchorNode, node);
    assert.equal(p.selection.anchorOffset, 11);
    assert.equal(p.field.childNodes[1], row);
    assert.equal(first.data, "первая строка");
    assert.equal(last.data, "последняя строка");
    assert.equal(p.undo(), true);
    assert.equal(node.data, "🌐 незнаю сегодня");
    assert.equal(p.selection.anchorOffset, 10);
  }
});

test("plain lines separated by br are editable, but code across blocks is protected", async () => {
  const node = textNode("я незнаю сегодня");
  const p = await editable(textNode("первая"), block("br"), node);
  p.selection.collapse(node, 9);
  p.fire();
  assert.equal(node.data, "я не знаю сегодня");

  const item = textNode("я незнаю сегодня");
  const fenced = await editable(block("div", textNode("```js")), block("div", item));
  fenced.selection.collapse(item, 9);
  fenced.fire();
  assert.equal(item.data, "я незнаю сегодня");
});

test("identical sibling paragraphs can never consume the previous paragraph's undo", async () => {
  const a = textNode("я незнаю сегодня");
  const b = textNode("я не знаю сегодня");
  const p = await editable(block("p", a), block("p", b));
  p.selection.collapse(a, 9);
  p.fire();
  assert.equal(a.data, b.data);
  p.selection.collapse(b, 10);
  assert.equal(p.undo(), false);
  assert.equal(b.data, "я не знаю сегодня");
});

test("avoid rich markup, private and code regions, adjacent text fragments and foreign selections", async () => {
  for (const tag of ["a", "strong", "code", "pre", "span"]) {
    const node = textNode("я незнаю сегодня");
    const p = await editable(block(tag, textNode("X")), node);
    p.selection.collapse(node, 9);
    p.fire();
    assert.equal(node.data, "я незнаю сегодня", tag);
  }
  for (const metadata of [{role:"code"}, {"data-private":""}, {contenteditable:"false"}, {"aria-label":"Пароль"}]) {
    const node = textNode("я незнаю сегодня");
    const p = await editable(Object.assign(block("p", node), metadata));
    p.selection.collapse(node, 9);
    p.fire();
    assert.equal(node.data, "я незнаю сегодня", JSON.stringify(metadata));
  }
  const foreign = textNode("я незнаю сегодня");
  const p = await editable(textNode("ок"));
  p.selection.collapse(foreign, 9);
  p.fire();
  assert.equal(foreign.data, "я незнаю сегодня");
  const fragment = textNode("незнаю ");
  const split = await editable(textNode("https://"), fragment);
  split.selection.collapse(fragment, 7);
  split.fire();
  assert.equal(fragment.data, "незнаю ");
  const code = await page();
  code.field.role = "code";
  code.input();
  assert.equal(code.field.value, "я незнаю сегодня");
});

test("a focus switch and a browser permission removal both invalidate undo", async () => {
  const p = await page();
  p.input();
  p.focus({});
  p.focus(p.field);
  assert.equal(p.undo(), false);
  p.input();
  p.revoke();
  assert.equal(p.undo(), false);
});

test("aria restrictions in editable lines and linked sensitive labels prevent edits", async () => {
  const node = textNode("я незнаю сегодня");
  const area = await editable(Object.assign(block("p", node), {"aria-readonly":"true"}));
  area.selection.collapse(node, 9);
  area.fire();
  assert.equal(node.data, "я незнаю сегодня");
  const p = await page();
  p.field["aria-labelledby"] = "user-pin";
  p.document.getElementById = () => ({textContent:"Код подтверждения"});
  p.input();
  assert.equal(p.field.value, "я незнаю сегодня");
});

test("rerender or moved selection during beforeinput cancels a pending edit", async () => {
  const node = textNode("я незнаю сегодня");
  const other = textNode(node.data);
  const p = await editable(block("p", node), block("p", other));
  p.selection.collapse(node, 9);
  p.field.dispatchEvent = () => { p.selection.collapse(other, 9); return true; };
  p.fire();
  assert.equal(node.data, "я незнаю сегодня");
  assert.equal(other.data, "я незнаю сегодня");
  assert.equal(p.undo(), false);
});

test("the content script corrects one range then supports exactly one undo", async () => {
  const p = await page();
  p.input();
  assert.equal(p.field.value, "я не знаю сегодня");
  assert.equal(p.field.selectionStart, 10);
  assert.equal(p.undo(), true);
  assert.equal(p.field.value, "я незнаю сегодня");
  assert.equal(p.field.selectionStart, 9);
  assert.equal(p.undo(), false);
});

test("a revoked or never-enabled site receives no edits", async () => {
  for (const enabled of [false, true]) {
    const p = await page(enabled);
    if (enabled) p.revoke();
    p.input();
    assert.equal(p.field.value, "я незнаю сегодня");
  }
});

test("the content script respects page veto and changed content before applying", async () => {
  const p = await page();
  p.field.dispatchEvent = () => false;
  p.input();
  assert.equal(p.field.value, "я незнаю сегодня");
  p.field.dispatchEvent = () => { p.field.value = "новый текст"; return true; };
  p.input();
  assert.equal(p.field.value, "новый текст");
  assert.equal(p.undo(), false);
});

test("never inspect a protected field value or surrounding label text", async () => {
  const p = await page();
  p.field.type = "password";
  p.field.labels = [{ get textContent() { throw Error("sensitive label"); } }];
  Object.defineProperty(p.field,"value",{ set() {}, get() { throw Error("sensitive value"); } });
  p.input();
});
