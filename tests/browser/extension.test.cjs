const { test } = require("node:test");
const assert = require("node:assert/strict");
const { readFileSync } = require("node:fs");
const { resolve } = require("node:path");
const { Script } = require("node:vm");
const { siteInfo } = require("../../browser/engine.js");

const read = file => readFileSync(resolve(__dirname, "../../browser", file), "utf8");

test("the extension requests no blanket install-time access or static scripts", () => {
  const manifest = JSON.parse(read("manifest.json"));
  assert.equal(manifest.manifest_version, 3);
  assert.equal(manifest.host_permissions?.length ?? 0, 0);
  assert.equal(manifest.content_scripts?.length ?? 0, 0);
  for (const name of manifest.permissions) assert.ok(["storage", "scripting", "activeTab"].includes(name));
  for (const filename of [manifest.background.service_worker, "engine.js", "fields.js", "content.js"]) {
    new Script(read(filename), { filename });
  }
  const popup = read(manifest.action.default_popup);
  for (const [, filename] of popup.matchAll(/<script src="([^"]+)"/g)) new Script(read(filename), { filename });
});

async function popup({ initial = false, permitted = true, status = {active:false}, removePermissionRejects = false } = {}) {
  const fields = {};
  const document = {
    getElementById: id => fields[id] ||= { textContent: "" }
  };
  const settings = initial ? { "https://example.org": { layout: true } } : {};
  let registration;
  const chrome = {
    commands: {getAll: async () => []},
    storage: {local:{get:async() => settings, set:async data => Object.assign(settings,data),
      remove:async key => { delete settings[key]; }}},
    permissions: {request:async() => permitted, contains:async() => permitted, remove:async () => { if (removePermissionRejects) throw Error('cannot remove'); return true; }},
    scripting: {
      getRegisteredContentScripts:async() => registration ? [registration] : [],
      registerContentScripts:async scripts => {registration = scripts[0];},
      unregisterContentScripts:async () => {registration = undefined;},
      executeScript:async() => {}
    },
    tabs: {query:async() => [{url:"https://example.org/",id:1}],sendMessage:async() => status}
  };
  await new Script(read("popup.js")).runInNewContext({document,chrome,untypoEngine:{siteInfo}});
  return { fields, settings, get registration() { return registration; } };
}

test("failed activation or navigation to another site must roll back the switch", async () => {
  for (const status of [{active:false}, {active:true, origin:"https://different.org"}]) {
    const { fields, settings } = await popup({ status });
    await fields.toggle.onclick();
    assert.equal(fields.controls.hidden, true);
    assert.deepEqual(Object.keys(settings), []);
  }
});

test("a previously enabled site can recover a missing dynamic registration", async () => {
  const p = await popup({ initial:true, status:{active:true,origin:"https://example.org"} });
  assert.equal(p.fields.controls.hidden, false);
  assert.equal(p.registration?.matches[0], "https://example.org/*");
  await p.fields.toggle.onclick();
  assert.equal(p.fields.controls.hidden, true);
  assert.equal(p.registration, undefined);
  assert.deepEqual(p.settings, {});
});

test("a stale setting alone cannot reactivate the extension after permission loss", async () => {
  const p = await popup({ initial:true, permitted:false });
  assert.equal(p.fields.controls.hidden, true);
  assert.deepEqual(p.settings, {});
  assert.equal(p.registration, undefined);
});

test("browser revocation forgets all ports of the affected host but preserves other grants", async () => {
  const settings = {
    "https://example.org:3000": {}, "https://example.org": {}, "https://keep.org": {}
  };
  const listeners = {};
  const chrome = {
    runtime:{onMessage:{addListener(){}}},
    commands:{onCommand:{addListener(){}}},
    storage:{local:{get:async()=>settings, remove:async keys=>keys.forEach(key=>delete settings[key])}},
    permissions: {
      contains:async ({origins:[pattern]}) => pattern === "https://keep.org/*",
      onRemoved:{addListener(f){listeners.removed=f;}}
    },
    scripting:{getRegisteredContentScripts:async()=>[], unregisterContentScripts:async()=>{}}
  };
  new Script(read("background.js")).runInNewContext({chrome, importScripts(){}, untypoEngine:{siteInfo}});
  await listeners.removed({origins:["*://*.example.org/*"]});
  assert.deepEqual(Object.keys(settings), ["https://keep.org"]);
});

test("dynamic registration matches its host, but document settings are scoped by port", () => {
  const a = siteInfo("https://example.org:4000/");
  assert.equal(a.id, siteInfo("https://example.org:5000/s").id);
  assert.notEqual(a.id, siteInfo("http://example.org:4000/s").id);
  const enabled = { [a.origin]: { layout: true } };
  assert.equal(enabled[siteInfo("https://example.org:5000/s").origin], undefined);
  assert.equal(enabled[siteInfo("https://example.org:4000/s").origin].layout, true);
});

test("disabling site still finishes cleanly when browser refuses to drop host permission", async () => {
  const { fields, settings } = await popup({ initial:true, status:{active:true,origin:"https://example.org"}, removePermissionRejects:true });
  await fields.toggle.onclick();
  assert.equal(fields.controls.hidden, true);
  assert.deepEqual(Object.keys(settings), []);
  assert.match(fields.toggle.textContent, /Включить/);
});
test("worker serves full dictionary with lexicon once and caches it across tabs", async () => {
  const zlib = require("node:zlib");
  const listeners = {};
  const fetchCalls = [];
  const lexPayload = { params: { margin: 14 }, candRu: "привет", candEn: "hello" };
  const gz = zlib.gzipSync(JSON.stringify(lexPayload));
  const chrome = {
    runtime: { id: "ext", getURL: f => "chrome-extension://ext/" + f, onMessage: { addListener(f) { listeners.message = f; } } },
    commands: { onCommand: { addListener() {} } },
    permissions: { onRemoved: { addListener() {} } },
    storage: { local: {} }
  };
  const context = {
    chrome, importScripts() {}, untypoEngine: { siteInfo }, DecompressionStream, Response,
    fetch: async url => {
      fetchCalls.push(String(url));
      if (String(url).endsWith("topics.json")) return {json:async()=>({gaming:["катка"]})};
      if (String(url).endsWith("rules.json")) return { json: async () => ({ typos: { teh: "the" }, layout: [] }) };
      return { body: new Response(gz).body };
    }
  };
  new Script(read("background.js")).runInNewContext(context);
  const ask = () => new Promise(resolve => listeners.message("dictionary", { id: "ext", frameId: 0 }, resolve));
  const first = await ask(), second = await ask();
  assert.equal(first.typos.teh, "the");
  assert.equal(first.lexicon.candEn, "hello");
  assert.deepEqual(JSON.parse(JSON.stringify(second)), JSON.parse(JSON.stringify(first)));
  assert.equal(first.topics.gaming[0],"катка");
  assert.equal(fetchCalls.length, 3);
});

test("a restart restores enabled origins with current modules, not revoked grants or training keys",async()=>{
 const settings={"https://example.org":{learn:true},"https://denied.org":{},"https://other.org":{},"counts:https://old.org":{rt:1}};
 const listeners={}, added=[], updated=[];
 const chrome={runtime:{id:"ext",onMessage:{addListener(){}},onInstalled:{addListener(f){listeners.update=f}},onStartup:{addListener(f){listeners.start=f}}},
   commands:{onCommand:{addListener(){}}},permissions:{onRemoved:{addListener(){}},contains:async q=>!q.origins[0].includes("denied")},
   storage:{local:{get:async()=>settings}},
   scripting:{getRegisteredContentScripts:async()=>[{id:siteInfo("https://example.org").id,js:["content.js"]}],
     updateContentScripts:async rows=>updated.push(...rows),registerContentScripts:async rows=>added.push(...rows)}};
 new Script(read("background.js")).runInNewContext({chrome,importScripts(){},untypoEngine:{siteInfo}});
 await Promise.all([listeners.start(),listeners.update()]);
 assert.equal(added.length,1);
 assert.equal(added[0].matches[0],"https://other.org/*");
 assert.equal(updated.length,1);
 assert.deepEqual([...updated[0].js],["engine.js","fields.js","topics.js","profile.js","content.js"]);
});
test("training is scoped to confirmed slips and matching opted-in origin",async()=>{
 const data={"https://example.org":{learn:true},"https://denied.org":{learn:false}};
 let message;
 const chrome={runtime:{id:"ext",onMessage:{addListener(f){message=f}}},commands:{onCommand:{addListener(){}}},
   permissions:{onRemoved:{addListener(){}}},storage:{local:{get:async()=>data,set:async rows=>Object.assign(data,rows)}}};
 new Script(read("background.js")).runInNewContext({chrome,importScripts(){},untypoEngine:{siteInfo},untypoProfile:require("../../browser/profile.js")});
 const learn=(code,url="https://example.org/chat")=>new Promise(r=>message({type:"learn",code},{id:"ext",frameId:0,url},r));
 assert.equal(await learn("приватный текст"),false);
 assert.equal(await learn("rtре","https://denied.org/page"),false);
 await Promise.all([learn("rtре"),learn("rtре")]);
 assert.equal(data["counts:https://example.org"]["rtре"],2);
 assert.equal(data["counts:https://denied.org"],undefined);
});
