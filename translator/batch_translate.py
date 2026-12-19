"""Translate the whole game to Greek with one Gemini Batch API job (50% cheaper, results within 24h).

Commands (run with python -I, GEMINI_KEY_FILE pointing to the paid key):
  build   - collect every untranslated text unit into batch/units.json and batch/requests.json
  submit  - send batch/requests.json as one batch job, remember its name in batch/job.json
  status  - show the job state
  collect - download results, validate game codes, write text-el/*.json; failed units go to batch/failed.json
  retry   - translate failed units with normal (synchronous) calls

Units: for plain files a unit is a whole value; for event/festival scripts a unit is each quoted text inside the script.
"""
import json, re, sys, time, urllib.request
from pathlib import Path

sys.stdout.reconfigure(encoding="utf-8")
HERE = Path(__file__).parent
sys.path.insert(0, str(HERE))
import translate as T  # noqa: E402

ROOT = HERE.parent
EN, EL, B = ROOT / "text-en", ROOT / "text-el", HERE / "batch"
B.mkdir(exist_ok=True)
API = "https://generativelanguage.googleapis.com/v1beta"
QUOTED = re.compile(r'"((?:[^"\\]|\\.)*)"')
PER_REQUEST = 40
SKIP_FILES = {"Strings/credits.json"}
DATA_FILES = ["Data/mail.json", "Data/ExtraDialogue.json", "Data/EngagementDialogue.json"]


def scope():
    files = [p for p in sorted((EN / "Strings").rglob("*.json"))]
    files += sorted((EN / "Characters/Dialogue").glob("*.json"))
    files += sorted((EN / "Data/Events").glob("*.json")) + sorted((EN / "Data/Festivals").glob("*.json"))
    files += [EN / f for f in DATA_FILES]
    rels = [str(p.relative_to(EN)).replace("\\", "/") for p in files]
    return [r for r in rels if r not in SKIP_FILES and r != "Data/Festivals/FestivalDates.json"]


def is_script(rel, key, value):
    return rel.startswith(("Data/Events/", "Data/Festivals/")) and "/" in value


def units_of(rel, data, done):
    """Yield (unit_id, english) for every text still missing in the Greek file."""
    for key, value in data.items():
        if not isinstance(value, str) or key in done:
            continue
        if rel.startswith("Data/Festivals/") and key == "conditions":
            continue
        if is_script(rel, key, value):
            for i, m in enumerate(QUOTED.finditer(value)):
                if re.search(r"[A-Za-z]", m.group(1)):
                    yield f"{key}\u241f{i}", m.group(1)
        elif re.search(r"[A-Za-z]", value):
            yield key, value


INLINE_GENDER = ("Characters/Dialogue", "Strings/schedules", "Data/Events", "Data/Festivals", "Data/ExtraDialogue",
                 "Data/EngagementDialogue")


def prompt_for(rel, chunk):
    dialogue = rel.startswith(("Characters/Dialogue", "Strings/schedules"))
    gender = "inline" if rel.startswith(INLINE_GENDER) else "no"
    return (T.STYLE + "\nGLOSSARY:\n" + T.GLOSSARY + f"\nFILE: {rel}  DIALOGUE={'yes' if dialogue else 'no'}  GENDER={gender}\n\nINPUT JSON:\n"
            + json.dumps(chunk, ensure_ascii=False, indent=1))


def build():
    units, requests = {}, []
    for rel in scope():
        data = json.loads((EN / rel).read_text(encoding="utf-8"))
        out = EL / rel
        done = json.loads(out.read_text(encoding="utf-8")) if out.exists() else {}
        us = dict(units_of(rel, data, done))
        if not us:
            continue
        keys = list(us)
        for i in range(0, len(keys), PER_REQUEST):
            chunk = {k: us[k] for k in keys[i:i + PER_REQUEST]}
            rid = f"{rel}|{i // PER_REQUEST}"
            units[rid] = {"file": rel, "units": chunk}
            requests.append({"request": {"contents": [{"role": "user", "parts": [{"text": prompt_for(rel, chunk)}]}],
                                         "generationConfig": {"responseMimeType": "application/json", "temperature": 0.4,
                                                              "thinkingConfig": {"thinkingLevel": "low"}}},
                             "metadata": {"key": rid}})
    (B / "units.json").write_text(json.dumps(units, ensure_ascii=False), encoding="utf-8")
    (B / "requests.json").write_text(json.dumps(requests, ensure_ascii=False), encoding="utf-8")
    n = sum(len(u["units"]) for u in units.values())
    words = sum(len(re.findall(r"[A-Za-z]+", t)) for u in units.values() for t in u["units"].values())
    size = (B / "requests.json").stat().st_size
    print(f"{len(requests)} requests, {n} text units, ~{words:,} words, {size / 1e6:.1f} MB")


def http(method, url, body=None):
    req = urllib.request.Request(url, method=method, data=json.dumps(body).encode() if body is not None else None,
                                 headers={"Content-Type": "application/json", "x-goog-api-key": T.KEY})
    with urllib.request.urlopen(req, timeout=600) as r:
        return json.loads(r.read())


def submit():
    requests = json.loads((B / "requests.json").read_text(encoding="utf-8"))
    body = {"batch": {"display_name": "stardew-greek", "input_config": {"requests": {"requests": requests}}}}
    res = http("POST", f"{API}/models/{T.MODEL}:batchGenerateContent", body)
    (B / "job.json").write_text(json.dumps({"name": res["name"], "model": T.MODEL, "submitted": time.ctime()}), encoding="utf-8")
    print("submitted", res["name"], res.get("metadata", {}).get("state"))


def status():
    job = json.loads((B / "job.json").read_text())
    res = http("GET", f"{API}/{job['name']}")
    md = res.get("metadata", res)
    print(md.get("state"), json.dumps(md.get("batchStats", {})))
    return res


def apply(rel, translated):
    """Merge unit translations into text-el/<rel>, rebuilding scripts."""
    en = json.loads((EN / rel).read_text(encoding="utf-8"))
    out = EL / rel
    el = json.loads(out.read_text(encoding="utf-8")) if out.exists() else {}
    for key, value in en.items():
        if key in el or not isinstance(value, str):
            continue
        if rel.startswith("Data/Festivals/") and key == "conditions":
            el[key] = value
        elif is_script(rel, key, value):
            parts = {}
            for i, m in enumerate(QUOTED.finditer(value)):
                if re.search(r"[A-Za-z]", m.group(1)):
                    parts[i] = translated.get(f"{key}\u241f{i}")
            if any(v is None for v in parts.values()):
                continue  # incomplete script: keep English until all its lines are done
            idx = iter(range(10 ** 6))
            el[key] = QUOTED.sub(lambda m: '"' + (parts.get(next(idx)) or m.group(1)) + '"', value)
        elif key in translated:
            el[key] = translated[key]
        elif not re.search(r"[A-Za-z]", value):
            el[key] = value
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps({k: el[k] for k in en if k in el}, ensure_ascii=False, indent=2), encoding="utf-8")


def check(rel, chunk, res):
    dialogue = rel.startswith(("Characters/Dialogue", "Strings/schedules"))
    ok, bad = {}, {}
    for k, en in chunk.items():
        el = res.get(k) if isinstance(res, dict) else None
        err = T.valid(en, el, dialogue, rel.startswith(INLINE_GENDER)) if isinstance(el, str) else "missing"
        if not err and "\u241f" in k and ('"' in el or ("/" in el and "/" not in en)):
            err = "quote or slash inside event script text"
        if err:
            bad[k] = en
        else:
            ok[k] = el
    return ok, bad


def collect():
    res = status()
    if "DONE" not in json.dumps(res.get("metadata", {}).get("state", "")) and "SUCCEEDED" not in json.dumps(res):
        print("not finished yet"); return
    units = json.loads((B / "units.json").read_text(encoding="utf-8"))
    inl = (res.get("response") or res.get("metadata", {}).get("output") or {}).get("inlinedResponses", {}).get("inlinedResponses", [])
    by_file, failed = {}, {}
    for item in inl:
        rid = item.get("metadata", {}).get("key")
        u = units.get(rid)
        if not u:
            continue
        try:
            text = "".join(p.get("text", "") for p in item["response"]["candidates"][0]["content"]["parts"])
            parsed = json.loads(text)
        except Exception:
            parsed = {}
        ok, bad = check(u["file"], u["units"], parsed)
        by_file.setdefault(u["file"], {}).update(ok)
        if bad:
            failed[rid] = {"file": u["file"], "units": bad}
    seen = {i.get("metadata", {}).get("key") for i in inl}
    for rid, u in units.items():
        if rid not in seen:
            failed[rid] = u
    (B / "results.json").write_text(json.dumps(by_file, ensure_ascii=False), encoding="utf-8")
    for rel, tr in by_file.items():
        apply(rel, tr)
    (B / "failed.json").write_text(json.dumps(failed, ensure_ascii=False), encoding="utf-8")
    print(f"responses {len(inl)}/{len(units)}; units ok {sum(len(v) for v in by_file.values())}; "
          f"failed units {sum(len(v['units']) for v in failed.values())}")


def retry():
    failed = json.loads((B / "failed.json").read_text(encoding="utf-8"))
    results = json.loads((B / "results.json").read_text(encoding="utf-8")) if (B / "results.json").exists() else {}
    still = {}
    for rid, u in failed.items():
        chunk = u["units"]
        for attempt in range(3):
            res = T.call(prompt_for(u["file"], chunk))
            ok, bad = check(u["file"], chunk, res)
            results.setdefault(u["file"], {}).update(ok)
            if not bad:
                break
            chunk = bad
        if bad:
            still[rid] = {"file": u["file"], "units": bad}
        print(f"{rid}: {len(u['units']) - len(bad)}/{len(u['units'])} ok", flush=True)
    (B / "results.json").write_text(json.dumps(results, ensure_ascii=False), encoding="utf-8")
    for rel in {u["file"] for u in failed.values()}:
        apply(rel, results.get(rel, {}))
    (B / "failed.json").write_text(json.dumps(still, ensure_ascii=False), encoding="utf-8")
    print(f"still failing units: {sum(len(v['units']) for v in still.values())} (kept in English)")


if __name__ == "__main__":
    {"build": build, "submit": submit, "status": status, "collect": collect, "retry": retry}[sys.argv[1]]()
