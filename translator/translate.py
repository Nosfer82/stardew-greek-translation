"""Translate Stardew Valley text files (extracted JSON) to Greek with Gemini, keeping game codes intact.

Usage: python -I translate.py <src_root> <out_root> <relative json path> [more paths...]
Needs GEMINI_API_KEY in the environment. Already-translated keys in the output file are kept (resumable).
"""
import json, os, re, sys, time, urllib.request, urllib.error
from collections import Counter
from pathlib import Path

MODEL = os.environ.get("GEMINI_MODEL", "gemini-flash-latest")
BATCH = 40
KEY = (Path(os.environ["GEMINI_KEY_FILE"]).read_text().strip() if os.environ.get("GEMINI_KEY_FILE")
       else os.environ["GEMINI_API_KEY"])
HERE = Path(__file__).parent
GLOSSARY = (HERE / "glossary.txt").read_text(encoding="utf-8")

STYLE = """You are the Greek localizer of the farming game Stardew Valley. Translate each English value into natural, warm, modern Greek
as a professional game localizer would (not word-for-word). Villagers speak casually; keep each character's personality and tone.
Address the player in the singular (εσύ). Use proper Greek accents (τόνος) and punctuation (Greek question mark may be ';').

STRICT RULES - the game parses these codes, so copy them EXACTLY and keep them in a sensible position:
- Portrait/flow codes: $h $s $a $u $l $e $b $k $c $d $p $0-$9 $8 etc. (usually at the end of a sentence) and separators #$b# #$e# # .
- @ is the player's name. %adj %noun %place %name %spouse %kid1 %kid2 %pet %farm %favorite %fork %revealtaste etc. stay as-is.
- {0} {1} ... are inserted values. [LocalizedText ...] and anything in square brackets with ids/numbers stay unchanged.
- Question/response codes like "$q 123 null#" and "$r 123 10 Event_x#" : keep the code part unchanged, translate only the text after '#'.
- ^ separates a MALE^FEMALE version of the line (by player gender). Keep every existing ^ split. ${word^word}$ is an inline
  male/female choice: keep the ${...^...}$ syntax and translate both words.
- Greek words that depend on the PLAYER's gender: in files marked GENDER=inline, write them as ${male^female}$ right where the word is,
  e.g. "Πρέπει να είσαι ${κουρασμένος^κουρασμένη}$" or "${Αγαπητέ^Αγαπητή}$ @". Always close with }$ . In files marked GENDER=no,
  never add ^ or ${ }$ ; use neutral wording instead.
- In mail, "%item ... %%" is an attachment code (copy exactly) and the text after "[#]" is the letter's title (translate it).
- Line breaks \\n stay. Keep leading/trailing spaces. Do not translate keys.
- Names of people and places follow the glossary below (transliterated). Unknown names: transliterate phonetically.
Return ONLY a JSON object mapping each key to its Greek value.
"""

PCT = "adj|noun|place|name|spouse|kid1|kid2|pet|farm|favorite|fork|revealtaste|book|firstnameletter|time|band|noturn|year|season|endearmentlower|endearment|rival|nextseason"
CODE = re.compile(r"%item [^%]*%%|\$q [^#]*#|\$r [^#]*#|#\$[a-z]#|\$[a-zA-Z0-9]\b|\{\d+\}|%(?:" + PCT + r")\b|@|\[[^\]]*\]|\\n|\n|\$\{|\}\$")


def codes(s: str) -> Counter:
    c = Counter(m.group(0) for m in CODE.finditer(s))
    c["%"] = s.count("%")  # '%' at line start = narration marker
    return c


FOREIGN = re.compile(r"[\u0300-\u036f\u0400-\u04ff\u0500-\u052f\u0590-\u05ff\u0600-\u06ff\u0750-\u077f\u0e00-\u0e7f\u3040-\u30ff\u3400-\u9fff\uac00-\ud7af]")
GENDER_INLINE = re.compile(r"\$\{[^{}^$]*\^[^{}^$]*\}\$")


def valid(en: str, el: str, dialogue: bool, inline_gender: bool = False) -> str | None:
    """Return an error message if the translation broke game codes, else None.
    inline_gender: the text is shown through the game's Dialogue class, so added ${male^female}$ blocks are fine."""
    if not el or not el.strip():
        return "empty"
    if FOREIGN.search(el):
        return "letters from another alphabet (Arabic/Cyrillic/...) or a combining accent"
    if inline_gender:
        added = len(GENDER_INLINE.findall(el)) - len(GENDER_INLINE.findall(en))
        if added > 0:
            el = GENDER_INLINE.sub("G", el)
            en = GENDER_INLINE.sub("G", en)
    a, b = codes(en), codes(el)
    n_en, n_el = en.count("^"), el.count("^")
    if n_el != n_en:
        if not (dialogue and n_en == 0 and n_el == 1):
            return f"^ count {n_en}->{n_el}"
        # line was split by gender: every code must appear in both halves
        for half in el.split("^"):
            if codes(half) != a:
                return f"codes differ in gender half: {dict(a)} vs {dict(codes(half))}"
        return None
    if a != b:
        return f"codes differ: missing {dict(a - b)} extra {dict(b - a)}"
    return None


def call(prompt: str) -> dict:
    url = f"https://generativelanguage.googleapis.com/v1beta/models/{MODEL}:generateContent"
    body = {"contents": [{"role": "user", "parts": [{"text": prompt}]}],
            "generationConfig": {"responseMimeType": "application/json", "temperature": 0.4,
                                 **({"thinkingConfig": {"thinkingLevel": "low"}} if "gemini-3" in MODEL else {})}}
    for attempt in range(6):
        req = urllib.request.Request(url, data=json.dumps(body).encode(), method="POST",
                                     headers={"Content-Type": "application/json", "x-goog-api-key": KEY})
        try:
            with urllib.request.urlopen(req, timeout=300) as r:
                data = json.loads(r.read())
            text = "".join(p.get("text", "") for p in data["candidates"][0]["content"]["parts"])
            return json.loads(text)
        except urllib.error.HTTPError as e:
            msg = e.read().decode(errors="replace")[:300]
            wait = 30 * (attempt + 1) if e.code in (429, 500, 503) else 5
            print(f"  HTTP {e.code}: {msg.splitlines()[0] if msg else ''} - retry in {wait}s", flush=True)
            time.sleep(wait)
        except (KeyError, json.JSONDecodeError, TimeoutError, urllib.error.URLError) as e:
            print(f"  bad response ({type(e).__name__}) - retry", flush=True)
            time.sleep(5)
    raise RuntimeError("Gemini failed repeatedly")


def translate_file(src_root: Path, out_root: Path, rel: str):
    src = json.loads((src_root / rel).read_text(encoding="utf-8"))
    out_path = out_root / rel
    done = json.loads(out_path.read_text(encoding="utf-8")) if out_path.exists() else {}
    dialogue = rel.replace("\\", "/").startswith(("Characters/Dialogue", "Strings/schedules"))
    todo = {k: v for k, v in src.items() if isinstance(v, str) and k not in done and re.search(r"[A-Za-z]", v)}
    for k, v in src.items():  # values with no letters (numbers, codes only) stay as they are
        if isinstance(v, str) and k not in done and k not in todo:
            done[k] = v
    print(f"{rel}: {len(todo)} to translate ({len(done)} done)", flush=True)
    keys = list(todo)
    for i in range(0, len(keys), BATCH):
        chunk = {k: todo[k] for k in keys[i:i + BATCH]}
        for attempt in range(3):
            prompt = (STYLE + "\nGLOSSARY:\n" + GLOSSARY + f"\nFILE: {rel}  DIALOGUE={'yes' if dialogue else 'no'}\n\nINPUT JSON:\n"
                      + json.dumps(chunk, ensure_ascii=False, indent=1))
            res = call(prompt)
            bad = {}
            for k, en in chunk.items():
                el = res.get(k) if isinstance(res, dict) else None
                err = valid(en, el, dialogue) if isinstance(el, str) else "missing"
                if err:
                    bad[k] = err
                else:
                    done[k] = el
            if not bad:
                break
            print(f"  {len(bad)} invalid, retrying: {list(bad.items())[:2]}", flush=True)
            chunk = {k: chunk[k] for k in bad}
        else:
            for k, err in bad.items():
                print(f"  GAVE UP on {k}: {err} (kept English)", flush=True)
                done[k] = chunk[k]
        out_path.parent.mkdir(parents=True, exist_ok=True)
        out_path.write_text(json.dumps(done, ensure_ascii=False, indent=2), encoding="utf-8")
        print(f"  {min(i + BATCH, len(keys))}/{len(keys)}", flush=True)
    # keep original key order
    ordered = {k: done[k] for k in src if k in done}
    out_path.write_text(json.dumps(ordered, ensure_ascii=False, indent=2), encoding="utf-8")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    src_root, out_root = Path(sys.argv[1]), Path(sys.argv[2])
    for rel in sys.argv[3:]:
        translate_file(src_root, out_root, rel)
