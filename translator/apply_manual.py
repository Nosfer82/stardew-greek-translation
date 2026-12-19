"""Apply hand-written translations from manual.json into text-el (run after any automatic pass)."""
import json, re, sys
from pathlib import Path

sys.stdout.reconfigure(encoding="utf-8")
HERE = Path(__file__).parent
sys.path.insert(0, str(HERE))
import translate as T  # noqa: E402
import batch_translate as BT  # noqa: E402

manual = json.loads((HERE / "manual.json").read_text(encoding="utf-8"))
n = 0
for rel, entries in manual.items():
    if rel.startswith("_"):
        continue
    en = json.loads((BT.EN / rel).read_text(encoding="utf-8"))
    el_p = BT.EL / rel
    el = json.loads(el_p.read_text(encoding="utf-8")) if el_p.exists() else {}
    for key, value in entries.items():
        src = en[key]
        if isinstance(value, dict):  # script: replace quoted lines by index
            idx = iter(range(10 ** 6))
            def sub(m):
                i = next(idx)
                return '"' + value.get(f"#{i}", m.group(1)) + '"'
            new = BT.QUOTED.sub(sub, src)
        else:
            new = value
            err = T.valid(src, new, rel.startswith(("Characters/Dialogue", "Strings/schedules")), rel.startswith(BT.INLINE_GENDER))
            if err:
                print(f"WARNING {rel} {key}: {err}")
        el[key] = new
        n += 1
    el_p.write_text(json.dumps({k: el[k] for k in en if k in el}, ensure_ascii=False, indent=2), encoding="utf-8")
print(f"applied {n} manual translations")
