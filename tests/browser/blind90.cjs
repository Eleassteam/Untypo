// node tests/browser/blind90.cjs [browser [parity.jsonl]] [--unseen | --check | --validation] [--gate]
// Frozen before engine inspection. 249 synthetic scenarios × 5 variants plus
// 50 individual messages. Related variants aren't independent user samples.
// Both were unseen on their initial replays and later informed debugging.
// Keep the original --unseen flag to reproduce the second set by name.
// check90 was independently generated after the second benchmark was opened. Its first\n// replay also informed further work. All three sets now measure regressions.
// validation90 was first evaluated after the engine was frozen at 41a6574.
const validation = process.argv.includes("--validation");
const check = process.argv.includes("--check") || validation;
const unseen = process.argv.includes("--unseen") || check;
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const dir = path.resolve(process.argv[2] || path.join(__dirname, "../../browser"));
const {createEditor, typedBoundary} = require(path.join(dir, "engine.js"));
const lexicon = JSON.parse(require("node:zlib").gunzipSync(fs.readFileSync(path.join(dir, "lexicon.json.gz"))));
const mode = process.env.UNTYPO_MODE || "balanced";
const edit = createEditor({...require(path.join(dir, "rules.json")), lexicon}, {mode});
const parity = process.argv[3] && !process.argv[3].startsWith("--") ? [] : null;
const fixture = fs.readFileSync(path.join(__dirname, validation ? "../fixtures/validation90.txt" : check ? "../fixtures/check90.txt" : unseen ? "../fixtures/unseen90.txt" : "../fixtures/blind90.txt"), "utf8").replaceAll("\r\n", "\n");
assert.equal(require("node:crypto").createHash("sha256").update(fixture).digest("hex"),
  validation ? "5def595cd2d1cd74fd2798fa6cd399c671048a102008402398d48d622a16ee41" : check ? "4d123a5dbf4ea7c5c1a23aa4b3aeb511a57a3db6c770bdc9b8fadd5fb2ef02af" : unseen ? "4d422f0cf950549a5fe1f1b5c3767c35137c1adc80b35a8ca58f142cd80363db" : "a16ca17685c3194c4a71aab6a9d744db0bd5cfe19b983123cda66eac8f6e3b95", "Changed frozen corpus");

function replay(input) {
  let text = "";
  for (const data of input + " ") {
    text += data;
    if (!typedBoundary({isTrusted:true, inputType:"insertText", isComposing:false, data})) continue;
    const change = edit(text) || null;
    if (parity) {
      const hint = change ? null : edit.hint(text) || null;
      parity.push(JSON.stringify({mode, text, change, hint}));
    }
    if (!change) continue;
    const {start, before, after} = change;
    assert(Number.isInteger(start) && start >= 0 && start + before.length <= text.length);
    assert.equal(text.slice(start, start + before.length), before);
    text = text.slice(0, start) + after + text.slice(start + before.length);
  }
  assert(text.endsWith(" "), "Lost final separator");
  return text.slice(0, -1);
}

// Exact full-message scoring. "wrong" includes partial fixes.
// Clean controls are scored separately and never inflate "correct".
const counts = () => ({total:0, correct:0, skipped:0, wrong:0, controls:0, damaged:0});
const groups = {}, totals = counts();
for (const line of fixture.trimEnd().split("\n")) {
  const [group, input, target] = line.split("|");
  const actual = replay(input);
  for (const n of [groups[group] ??= counts(), totals]) {
    n.total++;
    if (!target) {
      n.controls++;
      if (actual !== input) n.damaged++;
    } else if (actual === target) n.correct++;
    else if (actual === input) n.skipped++;
    else n.wrong++;
  }
}
assert.equal(totals.correct + totals.skipped + totals.wrong, unseen ? 650 : 1030);
assert.equal(totals.controls, unseen ? 405 : 265);
if (parity) fs.writeFileSync(process.argv[3], parity.join("\n") + "\n");
console.table(groups);
console.log(JSON.stringify({mode, ...totals, corrections:totals.total - totals.controls}));

if (process.argv.includes("--gate")) {
  assert.equal(mode, "balanced");
  assert.equal(totals.damaged,0,"Clean messages must be preserved");
  if (unseen) assert.ok(totals.correct>=580,"Need 580 complete messages out of 650");
}
