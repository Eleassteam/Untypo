// Replay actual typed separators, applying each edit before the next character.
// Usage: node tests/browser/sequential.cjs browser output.jsonl [--baseline]
const fs=require("node:fs"), path=require("node:path"), zlib=require("node:zlib");
const dir=path.resolve(process.argv[2]||"browser");
const {createEditor,typedBoundary}=require(path.join(dir,"engine.js"));
const lexicon=JSON.parse(zlib.gunzipSync(fs.readFileSync(path.join(dir,"lexicon.json.gz"))));
const edit=createEditor({...require(path.join(dir,"rules.json")),lexicon},{mode:"balanced"});
const records=[];
function replay(input) {
  let text="";
  for(const c of input+" "){
    text+=c;
    if(!typedBoundary({isTrusted:true,inputType:"insertText",isComposing:false,data:c}))continue;
    const change=edit(text)||null;
    const hint=!change && edit.hint(text)||null;
    records.push({mode:"balanced",text,change,hint});
    if(!change) continue;
    const {start,before,after}=change;
    if(start<0 || text.slice(start,start+before.length)!==before) throw Error("Invalid edit range");
    text=text.slice(0,start)+after+text.slice(start+before.length);
  }
  if(!text.endsWith(" "))throw Error("Lost trailing separator");
  return text.slice(0,-1);
}
function score(file,required,shortMinimum,expectedTotal,expectedControl){
  let total=0,exact=0,short=0,controls=0,damaged=0;
  const changes=[];
  for(const line of fs.readFileSync(path.join(__dirname,"../fixtures",file),"utf8").trimEnd().split(/\r?\n/)){
    const [group,input,target]=line.split("|");
    if(!input || target===undefined)throw Error("Bad fixture row "+line);
    const actual=replay(input);
    if(!target){controls++;if(actual!==input)damaged++;}
    else {total++;if(actual===target){exact++;if(group==="short")short++;}}
    if(actual!==(target||input))changes.push({input,expected:target||input,actual});
  }
  console.log(JSON.stringify({file,total,exact,short,controls,damaged}));
  if((total!==expectedTotal || controls!==expectedControl || damaged || exact<required || short<shortMinimum) &&
     !process.argv.includes("--baseline")){
    console.error(changes);
    process.exitCode=1;
  }
}
score("sequential10.txt",78,16,80,80);
score("second10.txt",30,11,32,32);
if(process.argv[3])fs.writeFileSync(process.argv[3],records.map(x=>JSON.stringify(x)).join("\n")+"\n");
