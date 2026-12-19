"""Review the Greek translation (text-el) against the English (text-en) without running the game.

Checks: characters missing from the Greek fonts, event/festival script structure, leftover English,
slash gender forms like 'Αγαπητέ/ή', and the game-code validator on every line. Writes review/report.json.
"""
import json, re, sys
from collections import Counter, defaultdict
from pathlib import Path

sys.stdout.reconfigure(encoding="utf-8")
HERE = Path(__file__).parent
sys.path.insert(0, str(HERE))
import translate as T  # noqa: E402
from batch_translate import INLINE_GENDER, is_script, scope  # noqa: E402

ROOT = HERE.parent
EN, EL, BUILD = ROOT / "text-en", ROOT / "text-el", ROOT / "greek-mod-build"
fonts = {n: set((BUILD / f"{n}.chars.txt").read_text(encoding="utf-8")) for n in ("SpriteFont1", "SmallFont", "GreekTest")}
font_all = fonts["SpriteFont1"] & fonts["SmallFont"] & fonts["GreekTest"]

QUOTED = re.compile(r'"(?:[^"\\]|\\.)*"')


def commands(script):
    """Top-level '/'-separated command count, ignoring slashes inside quotes."""
    return len(QUOTED.sub('""', script).split("/"))


missing_chars = Counter()
missing_examples = {}
script_broken, english_left, slash_gender, invalid = [], [], [], []
latin_words = Counter()
total = 0
for rel in scope() + ["Strings/NPCNames.json"]:
    en_p, el_p = EN / rel, EL / rel
    if not el_p.exists():
        english_left.append((rel, "*whole file*", ""))
        continue
    en, el = json.loads(en_p.read_text(encoding="utf-8")), json.loads(el_p.read_text(encoding="utf-8"))
    for k, v in en.items():
        if not isinstance(v, str):
            continue
        g = el.get(k)
        if g is None:
            if re.search(r"[A-Za-z]{2}", v) and not (rel.startswith("Data/Festivals/") and k == "conditions"):
                english_left.append((rel, k, v[:80]))
            continue
        total += 1
        for ch in set(g):
            if ch not in font_all and ch not in "\n\r\t":
                missing_chars[ch] += 1
                missing_examples.setdefault(ch, f"{rel} {k}: {g[:60]}")
        if is_script(rel, k, v):
            if commands(v) != commands(g):
                script_broken.append((rel, k))
            texts_en = QUOTED.findall(v)
            texts_el = QUOTED.findall(g)
            if any(a == b and re.search(r"[A-Za-z]{3}", a) for a, b in zip(texts_en, texts_el)):
                english_left.append((rel, k, "(some quoted lines in English)"))
            continue
        if g == v and re.search(r"[A-Za-z]{3}", v) and not re.fullmatch(r"[\w .'\-!?]{1,20}", v):
            english_left.append((rel, k, v[:80]))
        elif g != v:
            err = T.valid(v, g, rel.startswith(("Characters/Dialogue", "Strings/schedules")), rel.startswith(INLINE_GENDER))
            if err:
                invalid.append((rel, k, err))
            if re.search(r"[α-ωά-ώ]+/[α-ωά-ώ]{1,3}\b", g):
                slash_gender.append((rel, k, g[:90]))
            for w in re.findall(r"\b[A-Za-z]{4,}\b", T.CODE.sub(" ", g)):
                latin_words[w] += 1

report = {
    "lines_checked": total,
    "chars_missing_from_fonts": {c: [n, missing_examples[c]] for c, n in missing_chars.most_common()},
    "scripts_with_changed_structure": script_broken,
    "english_left": english_left,
    "slash_gender_forms": slash_gender,
    "invalid_codes": invalid,
    "latin_words_in_greek": latin_words.most_common(60),
}
(HERE / "review").mkdir(exist_ok=True)
(HERE / "review" / "report.json").write_text(json.dumps(report, ensure_ascii=False, indent=1), encoding="utf-8")
print(f"lines checked: {total}")
print(f"chars missing from fonts: {len(missing_chars)} -> " + " ".join(f"{c!r}x{n}" for c, n in missing_chars.most_common(30)))
print(f"scripts with changed structure: {len(script_broken)}")
print(f"english left: {len(english_left)}")
print(f"slash gender forms: {len(slash_gender)}")
print(f"invalid codes: {len(invalid)}")
print("latin words:", latin_words.most_common(40))
