(() => {
  const maxBytes = 128 * 1024, maxWords = 1024, maxName = 48, maxWord = 40;
  const split = text => text.split(/[ ,\t\r\n]+/).filter(Boolean);
  const invalid = () => { throw new TypeError("Invalid Untypo topic pack"); };
  function checkSize(text) {
    if (typeof text !== "string" || !text || text.length > maxBytes ||
        new TextEncoder().encode(text).length > maxBytes) invalid();
  }
  function unique(words) {
    const seen = new Set();
    return words.filter(word => {
      const key = word.toLowerCase();
      if (seen.has(key)) return false;
      seen.add(key);
      return true;
    });
  }
  function validate(name, words) {
    if (typeof name !== "string" || name.length > maxName || !name.trim() ||
        /[^A-Za-zА-Яа-яЁё0-9 ._()-]/.test(name) ||
        !Array.isArray(words) || !words.length || words.length > maxWords) invalid();
    for (const word of words) {
      if (typeof word !== "string" || word.length < 2 || word.length > maxWord ||
          !/[A-Za-zА-Яа-яЁё]/.test(word) ||
          !/^[A-Za-zА-Яа-яЁё0-9]+(?:[-_][A-Za-zА-Яа-яЁё0-9]+)*$/.test(word)) invalid();
    }
    return {version:1, name:name.trim(), words:unique(words)};
  }
  function create(name, words) {
    checkSize(words);
    return validate(name, split(words));
  }
  function parse(json) {
    checkSize(json);
    const pack = JSON.parse(json.replace(/^\ufeff/, ""));
    // These data-only files allow three keys and no embedded quotes or colons in values.
    if (pack?.version !== 1 || Object.keys(pack).length !== 3 || json.match(/"\s*:/g)?.length !== 3) invalid();
    return validate(pack.name, pack.words);
  }
  function words(catalog, enabled, customJson = "") {
    if (!enabled) return [];
    const result = [];
    for (const key of new Set(split(enabled))) {
      if (key === "custom" && customJson) result.push(...parse(customJson).words);
      else if (Object.hasOwn(catalog,key)) result.push(...catalog[key]);
    }
    return unique(result);
  }
  const api = {maxBytes, maxWords, maxName, maxWord, create, parse, words,
    export: pack => JSON.stringify(validate(pack.name,pack.words), null, 2)};
  if (typeof module !== "undefined" && module.exports) module.exports = api;
  else globalThis.untypoTopics = api;
})();
