#!/usr/bin/env python3
"""Build browser/lexicon.json.gz shared by C# (Untypo.Rules.dll) and browser/engine.js.

Optional lexicon rebuild:
  pip install wordfreq==3.1.1
  python scripts/build-lexicon.py --cache <dir-for-source-files>

Downloads the pinned LibreOffice Hunspell files (verified by SHA-256) and uses
wordfreq==3.1.1. Writes deterministic gzip (mtime=0). Correction rules run offline.

Data licenses (full texts and attribution in THIRD_PARTY_NOTICES.md):
- wordfreq data: CC BY-SA 4.0 (code Apache-2.0), Robyn Speer / Luminoso / Exquisite Corpus.
- ru_RU Hunspell: Lebedev terms (including the modification notice), Copyright 1997-2008 Alexander I. Lebedev.
- en_US Hunspell (SCOWL): permissive Kevin Atkinson / Geoff Kuenning notices.
"""
from __future__ import annotations

import argparse
import base64
import gzip
import hashlib
import json
import os
import re
import urllib.request
from importlib.metadata import version as pkg_version

LO_BASE = "https://raw.githubusercontent.com/LibreOffice/dictionaries/79195b017e6d70151337856c59e7d13d311d6630/"
EXPECTED_WF_VERSION = "3.1.1"
EXPECTED_SHA256 = {
    "ru_RU/ru_RU.dic": "f6047416a0204adbecf3a451b874ec8a97ee37e2cbc714466ef04d8dbcc0d6fc",
    "ru_RU/ru_RU.aff": "38ce7d4af78e211e9bafe4bf7e3d6a2c420591136cb738ec6648f8fdf6524cd7",
    "en/en_US.dic": "f0b1a234bd178bdd01875b2a392a9647f888b8fe879f79c52aae62c2759b3647",
    "en/en_US.aff": "e746c882dd6f303c2c46e7452804b9201115a6942cfeb15f18f8edf774d2e24e",
}

# Integer-only scorer parameters read identically by C# and JS (parity by construction).
PARAMS = {
    "candCap": 25000,
    "layoutCap": 30000,
    "minLen": 4,
    "maxLen": 24,
    "cDel": 32,
    "cTrans": 26,
    "cSubk": 28,
    "cSubv": 34,
    "cInsk": 30,
    "cInsn": 38,
    "dupInsPenalty": 0,
    "margin": 14,
    "maxScore": 54,
}

NEVER_RU = (
    "норм жиза сорян пжлст имба крип крипи чилл кринж хайп скилл скиллы буст баг баги "
    "фича фичи гайд гайды туториал лайк лайки дизлайк репост подписка стрим стримы стример "
    "донат донаты эмодзи смайл смайлик "
    "пушу войс фейл шортс тыща вебка вебку вебки вебке этож внатуре ржака харош ладн"
).split()
NEVER_EN = (
    "nerf buff noob pls plz thx thnx imho imo idk tbh brb afk lmao rofl bruh yeet poggers "
    "cringe sus chad laggy noobish ollama oauth nodejs winforms"
).split()

PAT_RU = re.compile(r"^[а-яё]+$")
PAT_EN = re.compile(r"^[a-z]+$")

EXTRA_RU = (
    "скриншот скриншоты скриншотов скриншотом вайфай айфон андроид ноутбук ноутбуки "
    "смартфон смартфоны планшет планшеты гарнитура гарнитуры наушники наушников"
).split()
EXTRA_EN = (
    "screenshot screenshots wifi smartphone smartphones laptop laptops earbuds "
    "username usernames logout signin signup"
).split()


def fetch_verified(rel: str, cache_dir: str) -> bytes:
    os.makedirs(cache_dir, exist_ok=True)
    dst = os.path.join(cache_dir, rel.replace("/", "_"))
    if os.path.exists(dst):
        data = open(dst, "rb").read()
        if hashlib.sha256(data).hexdigest() == EXPECTED_SHA256[rel]:
            return data
    data = urllib.request.urlopen(LO_BASE + rel, timeout=60).read()
    actual = hashlib.sha256(data).hexdigest()
    if actual != EXPECTED_SHA256[rel]:
        raise RuntimeError(f"SHA-256 mismatch for {rel}: {actual}")
    with open(dst, "wb") as f:
        f.write(data)
    return data


def parse_aff(text: str):
    cross, rules = {}, {}
    nosug_flag = None
    lines = text.splitlines()
    for line in lines:
        p = line.split()
        if len(p) >= 2 and p[0] == "NOSUGGEST":
            nosug_flag = p[1]
        if len(p) == 4 and p[0] in ("PFX", "SFX") and p[2] in ("Y", "N") and p[3].isdigit():
            cross[(p[0], p[1])] = p[2] == "Y"
    for line in lines:
        p = line.split()
        if len(p) < 5 or p[0] not in ("PFX", "SFX"):
            continue
        kind, flag, sr, af, cond = p[:5]
        strip = "" if sr == "0" else sr
        add = "" if af == "0" else af.split("/")[0]
        rules.setdefault((kind, flag), []).append((cross.get((kind, flag), False), strip, add, cond))
    return rules, nosug_flag


def expand_dic(dic_bytes: bytes, aff_bytes: bytes, lang: str, dotted=None):
    rules, nosug_flag = parse_aff(aff_bytes.decode("utf-8"))
    entries = []
    for line in dic_bytes.decode("utf-8").splitlines()[1:]:
        raw = line.strip()
        if not raw:
            continue
        stem, fl = raw.split("/", 1) if "/" in raw else (raw, "")
        flags = set(fl)
        if nosug_flag and nosug_flag in flags:
            continue
        entries.append((stem, flags))
    pat = PAT_RU if lang == "ru" else PAT_EN
    cache = {}

    def cond_ok(cond, s):
        rgx = cache.get(cond)
        if rgx is None:
            rgx = cache[cond] = re.compile(f"(?:{cond})$")
        return bool(rgx.search(s))

    lower_stems = {s for s, _ in entries if s == s.lower() and pat.match(s.lower())}
    canon, proper_only = set(), set()
    for stem, flags in entries:
        proper = stem != stem.lower()
        low_stem = stem.lower()
        words = {low_stem}
        pref_stems = [stem]
        for fl in flags:
            for cross, strip, add, cond in rules.get(("PFX", fl), ()):
                if cond_ok(cond, stem):
                    st = add + (stem[len(strip):] if strip else stem)
                    words.add(st.lower())
                    if cross:
                        pref_stems.append(st)
        for fl in flags:
            for cross, strip, add, cond in rules.get(("SFX", fl), ()):
                if not cond_ok(cond, stem):
                    continue
                for pst in (pref_stems if cross else pref_stems[:1]):
                    words.add(((pst[:len(pst) - len(strip)] if strip else pst) + add).lower())
        for w in words:
            if 3 <= len(w) <= 26 and pat.match(w):
                c = w.replace("ё", "е")
                canon.add(c)
                if dotted is not None and not proper and c != w:
                    dotted.add(w)
                if proper and low_stem not in lower_stems:
                    proper_only.add(c)
    return canon, proper_only


def hash32(s: str, seed: int) -> int:
    h = (2166136261 ^ seed) & 0xFFFFFFFF
    for ch in s:
        h = ((h ^ ord(ch)) * 16777619) & 0xFFFFFFFF
    h ^= h >> 16
    h = (h * 0x85EBCA6B) & 0xFFFFFFFF
    h ^= h >> 13
    h = (h * 0xC2B2AE35) & 0xFFFFFFFF
    h ^= h >> 16
    return h & 0xFFFFFFFF


def build_bloom(words, bits_per_word: int = 16, k: int = 7):
    num_bits = max(64, len(words) * bits_per_word)
    arr = bytearray((num_bits + 7) // 8)
    for w in words:
        h1 = hash32(w, 0)
        h2 = hash32(w, 0x9E3779B9) or 1
        for i in range(k):
            pos = ((h1 + ((i * h2) & 0xFFFFFFFF)) & 0xFFFFFFFF) % num_bits
            arr[pos >> 3] |= 1 << (pos & 7)
    return num_bits, base64.b64encode(bytes(arr)).decode("ascii")


def add_forms(payload, lang, words, proper, dotted):
    """Store exact lower-case dictionary forms in sorted fixed-width blocks.

    Use the same frequency filter as the original package. Bloom hits alone
    never qualify an invented spelling as a dictionary entry.
    """
    tag = lang.title()
    ranked = set(payload["cand" + tag].splitlines())
    never = set(payload["never" + tag].splitlines())
    bloom = base64.b64decode(payload["known" + tag + "Bloom"])
    bits = payload["bloomBits" + tag]

    def eligible(w):
        if w in ranked:
            return True
        first, step = hash32(w, 0), hash32(w, 0x9E3779B9) or 1
        for i in range(payload["bloomK"]):
            pos = ((first + i * step) & 0xFFFFFFFF) % bits
            if not bloom[pos >> 3] & (1 << (pos & 7)):
                return False
        return True

    forms = [[] for _ in range(25)]
    for word in words:
        # Three-letter forms protect real words in the context checker only.
        if (3 <= len(word) <= 24 and word not in proper and word not in never
                and (len(word) == 3 or eligible(word))):
            forms[len(word)].append(word)
    payload["forms" + tag] = ["".join(sorted(group)) for group in forms]
    if lang == "ru":
        payload["dottedRu"] = "\n".join(sorted(w for w in dotted if
            4 <= len(w) <= 24 and w.replace("ё", "е") not in proper and eligible(w.replace("ё", "е"))))
    print("Verified forms", tag, sum(map(len, forms)))


def save_lexicon(payload, path):
    raw = json.dumps(payload, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    with open(path, "wb") as f:
        f.write(gzip.compress(raw, compresslevel=9, mtime=0))


def main():
    parser = argparse.ArgumentParser()
    base = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
    parser.add_argument("--cache", default=os.path.join(base, ".lexicon-cache"))
    parser.add_argument("--out", default=os.path.join(base, "browser", "lexicon.json.gz"))
    parser.add_argument("--refresh-forms", action="store_true",
                        help="Refresh only exact matches in an existing package, without wordfreq")
    args = parser.parse_args()
    dotted = set()
    if args.refresh_forms:
        with gzip.open(args.out, "rt", encoding="utf-8") as f:
            payload = json.load(f)
        for lang, name in (("ru", "ru_RU/ru_RU"), ("en", "en/en_US")):
            words, proper = expand_dic(fetch_verified(name + ".dic", args.cache),
                                       fetch_verified(name + ".aff", args.cache), lang, dotted)
            add_forms(payload, lang, words, proper, dotted)
            del words, proper
        save_lexicon(payload, args.out)
        return

    import wordfreq
    from wordfreq import top_n_list, zipf_frequency

    wf_ver = pkg_version("wordfreq")
    if wf_ver != EXPECTED_WF_VERSION:
        raise RuntimeError(f"Expected wordfreq {EXPECTED_WF_VERSION}, got {wf_ver}")

    seq = {}
    for lang, pat in (("ru", PAT_RU), ("en", PAT_EN)):
        seen, items = set(), []
        for w in top_n_list(lang, 500000):
            wl = w.lower()
            if not pat.match(wl) or not (3 <= len(wl) <= 26):
                continue
            c = wl.replace("ё", "е")
            if c not in seen:
                seen.add(c)
                items.append(c)
        seq[lang] = items

    ru_hs, ru_prop = expand_dic(
        fetch_verified("ru_RU/ru_RU.dic", args.cache),
        fetch_verified("ru_RU/ru_RU.aff", args.cache),
        "ru", dotted,
    )
    en_hs, en_prop = expand_dic(
        fetch_verified("en/en_US.dic", args.cache),
        fetch_verified("en/en_US.aff", args.cache),
        "en",
    )

    never_ru = {w.replace("ё", "е") for w in NEVER_RU}
    never_en = set(NEVER_EN)

    def top_cands(seq_items, hs_set, prop_set, extra, never, pat):
        out = []
        seen = set()
        for c in seq_items:
            if len(out) >= 40000:
                break
            if not (4 <= len(c) <= 24) or c in seen or c in prop_set or c in never or c not in hs_set:
                continue
            seen.add(c)
            out.append(c)
        for e in extra:
            ec = e.replace("ё", "е")
            if ec not in seen and 4 <= len(ec) <= 24 and ec not in prop_set and ec not in never and pat.match(ec):
                seen.add(ec)
                out.append(ec)
        return out

    cand_ru = top_cands(seq["ru"], ru_hs, ru_prop, EXTRA_RU, never_ru, PAT_RU)
    cand_en = top_cands(seq["en"], en_hs, en_prop, EXTRA_EN, never_en, PAT_EN)
    cr_set, ce_set = set(cand_ru), set(cand_en)

    zmap_ru = {c: int(round(zipf_frequency(c, "ru") * 10)) for c in seq["ru"]}
    zmap_en = {c: int(round(zipf_frequency(c, "en") * 10)) for c in seq["en"]}
    kr_extra = (
        {c for c in ru_hs if 4 <= len(c) <= 24 and c in zmap_ru}
        | {c for c, z in zmap_ru.items() if z >= 23 and 4 <= len(c) <= 24}
        | {w for w in ru_prop if 4 <= len(w) <= 24}
    ) - cr_set - never_ru
    ke_extra = (
        {c for c in en_hs if 4 <= len(c) <= 24}
        | {c for c, z in zmap_en.items() if z >= 23 and 4 <= len(c) <= 24}
        | {w for w in en_prop if 4 <= len(w) <= 24}
    ) - ce_set - never_en

    rules = json.loads(open(os.path.join(base, "browser", "rules.json"), encoding="utf-8").read())
    for w in rules.get("layout", []) + list(rules.get("typos", {}).values()):
        wl = w.lower().replace("ё", "е")
        if PAT_RU.match(wl) and wl not in cr_set:
            kr_extra.add(wl)
        if PAT_EN.match(wl) and wl not in ce_set:
            ke_extra.add(wl)
    kr_extra = sorted(set(kr_extra) - cr_set - never_ru)
    ke_extra = sorted(set(ke_extra) - ce_set - never_en)

    nb_ru, bloom_ru = build_bloom(kr_extra, 16, 7)
    nb_en, bloom_en = build_bloom(ke_extra, 16, 7)

    payload = {
        "format": 1,
        "license": "CC BY-SA 4.0 (lexicon data); dictionary inputs under Lebedev and SCOWL terms. See THIRD_PARTY_NOTICES.md",
        "attribution": (
            "wordfreq 3.1.1 (Robyn Speer / Luminoso Exquisite Corpus, CC BY-SA 4.0; sources include Wikipedia, "
            "Google Books Ngram Viewer http://books.google.com/ngrams, OpenSubtitles http://www.opensubtitles.org, "
            "SUBTLEX Marc Brysbaert et al. (freely available data), OSCAR/NewsCrawl); "
            "ru_RU Hunspell (c) 1997-2008 Alexander I. Lebedev (modified data, see notices); "
            "en_US SCOWL (c) 2000-2018 Kevin Atkinson and contributors"
        ),
        "params": PARAMS,
        "candRu": "\n".join(cand_ru),
        "candEn": "\n".join(cand_en),
        "neverRu": "\n".join(sorted(never_ru)),
        "neverEn": "\n".join(sorted(never_en)),
        "bloomBitsRu": nb_ru,
        "bloomBitsEn": nb_en,
        "bloomK": 7,
        "knownRuBloom": bloom_ru,
        "knownEnBloom": bloom_en,
    }
    add_forms(payload, "ru", ru_hs, ru_prop, dotted)
    add_forms(payload, "en", en_hs, en_prop, dotted)
    out_path = os.path.abspath(args.out)
    save_lexicon(payload, out_path)
    print(f"Wrote {out_path}: cand {len(cand_ru)}/{len(cand_en)}, extraBloom {len(kr_extra)}/{len(ke_extra)}, gzip={os.path.getsize(out_path)} bytes")


if __name__ == "__main__":
    main()
