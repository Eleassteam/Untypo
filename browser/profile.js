(() => {
  const valid = /^(?:r(?:[ts][а-яё]{2}|[di][а-яё])|e(?:[ts][a-z]{2}|[di][a-z]))$/u;
  function classify(before,after) {
    if (![before,after].every(s => typeof s==="string" && s.length>=4 && s.length<=24) ||
        Math.abs(before.length-after.length)>1) return null;
    const a=before.toLowerCase(), b=after.toLowerCase();
    const lang=/^[a-z]+$/.test(a+b)?"e":/^[а-яё]+$/u.test(a+b)?"r":null;
    if (!lang) return null;
    let i=0;
    while(i<Math.min(a.length,b.length) && a[i]===b[i]) i++;
    if(a.length>b.length) return a.slice(i+1)===b.slice(i)?lang+"d"+a[i]:null;
    if(b.length>a.length) return b.slice(i+1)===a.slice(i)?lang+"i"+b[i]:null;
    if(i===a.length) return null;
    if(a.slice(i+1)===b.slice(i+1)) return lang+"s"+a[i]+b[i];
    return i+1<a.length && a[i]===b[i+1] && a[i+1]===b[i] && a.slice(i+2)===b.slice(i+2)
      ?lang+"t"+a[i]+a[i+1]:null;
  }
  function create(data) {
    const counts=new Map();
    for(const [k,v] of Object.entries(data||{})){
      if(counts.size>=384) break;
      if(valid.test(k) && Number.isInteger(v) && v>0 && v<=255) counts.set(k,v);
    }
    function add(k) {
      if(typeof k!=="string" || !valid.test(k) || (counts.size>=384 && !counts.has(k)))return false;
      const n=counts.get(k)||0;
      if(n>=255)return false;
      counts.set(k,n+1);
      return true;
    }
    function choose(typed,sorted) {
      if(!counts.size||!sorted.length)return null;
      let highest=0,winner=null;
      for(const [cost,rank,word] of sorted.slice(0,8)) {
        if(rank>=12000 || cost>sorted[0][0]+2)continue;
        const key=classify(typed,word);
        if(!key)continue;
        const exact=counts.get(key)||0;
        let kind=0;
        for(const [other,n] of counts)if(other.startsWith(key.slice(0,2)))kind+=n;
        if(exact<3 && kind<6)continue;
        const score=4*Math.min(exact,12)+Math.min(kind,12);
        if(score===highest)winner=null;
        if(score>highest){highest=score;winner=word;}
      }
      return winner;
    }
    function reload(data) {
      const clean=create(data).snapshot();
      counts.clear();
      for(const [key,n] of Object.entries(clean))counts.set(key,n);
    }
    function frequentSwap(before,after) {
      const key = classify(before,after);
      return key?.[1] === "t" && counts.get(key) >= 6;
    }
    return {add,choose,reload,frequentSwap,learn:(a,b)=>add(classify(a,b)),snapshot:()=>Object.fromEntries(counts),
      count:()=>Array.from(counts.values()).reduce((a,b)=>a+b,0)};
  }
  const api={create,classify};
  if(typeof module!=="undefined" && module.exports)module.exports=api;
  else globalThis.untypoProfile=api;
})();
