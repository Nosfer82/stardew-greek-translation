"""Find bad Greek lines, remove them, and retranslate them with synchronous Gemini calls.

Bad = letters from other scripts (Arabic, Cyrillic, ...) or combining accents, still English, or a slash gender form
(σίγουρος/η) in a file where the game supports ${male^female}$. Usage: python -I fix_pass.py [--dry]
"""
import json, re, sys, unicodedata
from pathlib import Path

sys.stdout.reconfigure(encoding="utf-8")
HERE = Path(__file__).parent
sys.path.insert(0, str(HERE))
import batch_translate as BT  # noqa: E402

FOREIGN = re.compile(r"[\u0300-\u036f\u0400-\u04ff\u0500-\u052f\u0590-\u05ff\u0600-\u06ff\u0750-\u077f\u0e00-\u0e7f\u3040-\u30ff\u3400-\u9fff\uac00-\ud7af]")
SLASH = re.compile(r"[α-ωά-ώ]+/[α-ωά-ώ]{1,3}\b")
QUOTED = re.compile(r'"(?:[^"\\]|\\.)*"')


def bad_reason(rel, k, en, el):
    if FOREIGN.search(unicodedata.normalize("NFC", el)):
        return "foreign letters"
    if BT.is_script(rel, k, en):
        if any(a == b and re.search(r"[A-Za-z]{3}", a) for a, b in zip(QUOTED.findall(en), QUOTED.findall(el))):
            return "english inside script"
    elif el == en and re.search(r"[A-Za-z]{3}", en) and not re.fullmatch(r"[\w .'\-!?]{1,20}", en):
        return "english"
    if rel.startswith(BT.INLINE_GENDER) and SLASH.search(el):
        return "slash gender"
    return None


def main(dry):
    results_p = BT.B / "results.json"
    results = json.loads(results_p.read_text(encoding="utf-8")) if results_p.exists() else {}
    found = {}
    for rel in BT.scope():
        el_p = BT.EL / rel
        if not el_p.exists():
            continue
        en = json.loads((BT.EN / rel).read_text(encoding="utf-8"))
        el = json.loads(el_p.read_text(encoding="utf-8"))
        changed = False
        for k in list(el):
            v = el[k]
            if isinstance(v, str) and unicodedata.normalize("NFC", v) != v:
                el[k] = v = unicodedata.normalize("NFC", v)
                changed = True
            if k not in en or not isinstance(en[k], str):
                continue
            r = bad_reason(rel, k, en[k], v)
            if r:
                found.setdefault(rel, []).append((k, r))
                if not dry:
                    del el[k]
                    changed = True
                    # forget old unit results so a failed retry can't bring the bad text back
                    for uk in list(results.get(rel, {})):
                        if uk == k or uk.startswith(k + "\u241f"):
                            del results[rel][uk]
        if changed and not dry:
            el_p.write_text(json.dumps(el, ensure_ascii=False, indent=2), encoding="utf-8")
    n = sum(len(v) for v in found.values())
    by_reason = {}
    for rel, items in found.items():
        for k, r in items:
            by_reason[r] = by_reason.get(r, 0) + 1
    print(f"bad lines: {n} {by_reason}")
    for rel, items in sorted(found.items(), key=lambda x: -len(x[1]))[:15]:
        print(f"  {rel}: {len(items)}")
    if dry:
        return
    results_p.write_text(json.dumps(results, ensure_ascii=False), encoding="utf-8")
    BT.build()  # units for every missing line (removed ones + old failures)
    units = json.loads((BT.B / "units.json").read_text(encoding="utf-8"))
    (BT.B / "failed.json").write_text(json.dumps(units, ensure_ascii=False), encoding="utf-8")
    BT.retry()


if __name__ == "__main__":
    main("--dry" in sys.argv)
