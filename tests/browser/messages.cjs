// Score each whitespace boundary once against the unmodified synthetic prefix.
// No training or rule generation. Optional JSONL output for the desktop parity runner.
const fs = require("node:fs"), path = require("node:path");
const dir = path.resolve(process.argv[2] || path.join(__dirname, "../../browser"));
const rules = require(path.join(dir, "rules.json"));
const lexicon = JSON.parse(require("node:zlib").gunzipSync(fs.readFileSync(path.join(dir,"lexicon.json.gz"))));
const {createEditor} = require(path.join(dir, "engine.js"));
const corpus = process.argv.includes("--independent") ? "independent9.txt" : process.argv.includes("--holdout") ? "holdout.txt" : "messages.tsv";
const messages = fs.readFileSync(path.join(__dirname,"../fixtures",corpus),"utf8")
  .split(/\r?\n/).filter(l => l && !l.startsWith("# "));
const rows = [];
for (const mode of ["cautious","balanced","aggressive"]) {
  const edit = createEditor({...rules,lexicon}, {mode});
  const stats = {mode, messages:messages.length, correct:0, wrong:0, missed:0, kept:0, damaged:0, hints:0, matchingHints:0};
  for (const message of messages) {
    let text = "";
    for (const token of message.split(" ")) {
      const [input,encoded] = token.split("→");
      const expected = encoded?.replaceAll("_"," ");
      const start = text.length;
      text += input + " ";
      const change = edit(text), hint = !change && edit.hint(text) || null;
      const matches = e => e && e.start === start && e.before === input && e.after === expected;
      if (hint) stats.hints++;
      if (expected && matches(hint)) stats.matchingHints++;
      if (!expected) change ? stats.damaged++ : stats.kept++;
      else if (!change) stats.missed++;
      else if (matches(change)) stats.correct++;
      else stats.wrong++;
      rows.push(JSON.stringify({mode,text,change,hint}));
    }
  }
  console.log(JSON.stringify(stats));
}
if (process.argv[3] && process.argv[3] !== "--holdout") fs.writeFileSync(process.argv[3], rows.join("\n")+"\n");
