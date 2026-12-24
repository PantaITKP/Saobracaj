"""Za zadate delove imena maila: nalazi (pravilo, tezina, interno) u osnovi i u novoj verziji."""
import json, sys, glob, os, collections

def ucitaj(folder):
    rez = {}
    for f in glob.glob(os.path.join(folder, "deo_*", "izlaz", "**", "rezultati.jsonl"), recursive=True):
        for line in open(f, encoding="utf-8"):
            try:
                o = json.loads(line)
            except Exception:
                continue
            mid = (o.get("poruka") or {}).get("message_id") or ""
            ime = os.path.basename(os.path.dirname(f))
            rez[mid] = o
    return rez

def nalazi(o):
    c = collections.Counter()
    for l in (o.get("provera") or {}).get("listovi") or []:
        for n in l.get("nalazi") or []:
            c[(n.get("pravilo"), n.get("tezina"), bool(n.get("samo_interno")))] += 1
    return c

osn, nova = ucitaj(sys.argv[1]), ucitaj(sys.argv[2])
kljucevi = sys.argv[3:]
for mid, o in nova.items():
    tema = (o.get("poruka") or {}).get("tema") or (o.get("poruka") or {}).get("naslov") or ""
    if not any(k in tema or k in mid for k in kljucevi):
        continue
    a = nalazi(osn.get(mid, {})); b = nalazi(o)
    print("==", tema[:80])
    for k in sorted(set(a) | set(b), key=str):
        if a[k] != b[k]:
            print("  ", k, a[k], "->", b[k])
