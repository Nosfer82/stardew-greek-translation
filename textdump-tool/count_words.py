"""Count translatable English words in the extracted Stardew Valley text (text-en)."""
import json, re, sys
from pathlib import Path
from collections import defaultdict

ROOT = Path(sys.argv[1])
DATA_LOCALIZED = {"Achievements", "Boots", "Bundles", "EngagementDialogue", "ExtraDialogue", "hats",
                  "mail", "Monsters", "NPCGiftTastes", "Quests", "SecretNotes"}

WORD = re.compile(r"[A-Za-z][A-Za-z'\-]*")
QUOTED = re.compile(r'"((?:[^"\\]|\\.)*)"')


def clean(s: str) -> str:
    s = re.sub(r"\[LocalizedText[^\]]*\]", " ", s)           # references, not text
    s = re.sub(r"\$q -?\d+ \S+#", " ", s)                       # question header
    s = re.sub(r"\$r -?\d+ -?\d+ \S+(?: \S+)?#", " ", s)        # response header
    s = re.sub(r"\$(?:[a-z]\b|\d+|e|b|k|c|d|p)", " ", s)        # portrait/flow codes
    s = re.sub(r"%\w+", " ", s)                                 # %fork, %revealtaste, ...
    s = re.sub(r"\[\d+[^\]]*\]", " ", s)                        # item drops in dialogue
    return s.replace("#", " ").replace("^", " ")


def category(rel: str):
    p = rel.replace("\\", "/")
    if p.startswith("Characters/Dialogue/"):
        return "Character dialogue"
    if p.startswith("Strings/schedules/"):
        return "Schedule dialogue"
    if p.startswith("Data/Events/"):
        return "Events (cutscenes)"
    if p.startswith("Data/Festivals/"):
        return "Festivals"
    if p.startswith("Data/TV/"):
        return "TV channels"
    if p.startswith("Strings/"):
        name = p.split("/")[1][:-5]
        if name in ("Objects", "BigCraftables", "Furniture", "Weapons", "Tools", "Shirts", "Pants",
                    "MovieConcessions", "Buildings", "FarmAnimals"):
            return "Item names & descriptions"
        if name in ("StringsFromCSFiles", "UI", "1_6_Strings", "Locations", "StringsFromMaps", "WorldMap"):
            return "UI, menus & system text"
        return "Other strings (quests, movies, notes, credits...)"
    if p.startswith("Data/"):
        name = p.split("/")[1][:-5]
        if name in DATA_LOCALIZED:
            return "Mail, quests & other data text"
    return None


def strings_of(obj):
    if isinstance(obj, str):
        yield obj
    elif isinstance(obj, dict):
        for v in obj.values():
            yield from strings_of(v)
    elif isinstance(obj, list):
        for v in obj:
            yield from strings_of(v)


def texts_in(cat, value):
    if cat in ("Events (cutscenes)", "Festivals") and ("/" in value and '"' in value):
        return [m.group(1) for m in QUOTED.finditer(value)]
    if cat == "Mail, quests & other data text" and "/" in value and not value.strip().endswith("[#]"):
        # slash-delimited records: keep fields that look like prose
        return [f for f in value.split("/") if " " in f.strip() or len(WORD.findall(f)) == 1]
    return [value]


words = defaultdict(int)
chars = defaultdict(int)
seen = set()
gender_split = name_insert = 0
dup_words = 0
for f in sorted(ROOT.rglob("*.json")):
    rel = str(f.relative_to(ROOT))[:]
    cat = category(rel)
    if not cat:
        continue
    data = json.loads(f.read_text(encoding="utf-8"))
    for v in strings_of(data):
        for t in texts_in(cat, v):
            c = clean(t)
            w = WORD.findall(c)
            if not w:
                continue
            key = c.strip()
            if key in seen:
                dup_words += len(w)
                continue
            seen.add(key)
            words[cat] += len(w)
            chars[cat] += len(c.strip())
            gender_split += t.count("^")
            name_insert += len(re.findall(r"@|\{0\}|\{1\}", t))

total = sum(words.values())
print(f"{'Category':52} {'words':>9} {'chars':>10}")
for cat, n in sorted(words.items(), key=lambda x: -x[1]):
    print(f"{cat:52} {n:9,} {chars[cat]:10,}")
print(f"{'TOTAL (unique strings)':52} {total:9,} {sum(chars.values()):10,}")
print(f"duplicate words skipped: {dup_words:,}")
print(f"unique strings: {len(seen):,}")
print(f"male^female splits: {gender_split:,}   name/number inserts (@, {{0}}): {name_insert:,}")
