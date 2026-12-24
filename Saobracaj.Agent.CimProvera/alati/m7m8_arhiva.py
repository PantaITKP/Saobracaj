"""M7 i M8 (isto pravilo kao Merenje.RazlogRucne / NijeListM7) nad izlazom arhive na suvo; zajednicki deo osnove i nove verzije."""
import json, glob, os, sys, collections

LISTOVI = {"CIM", "CUV", "K501"}

def ucitaj(folder):
    rez = {}
    for f in glob.glob(os.path.join(folder, "deo_*", "izlaz", "**", "rezultati.jsonl"), recursive=True):
        for line in open(f, encoding="utf-8-sig"):
            line = line.strip()
            if not line:
                continue
            try:
                o = json.loads(line)
            except Exception:
                continue
            po = o.get("poruka") or {}
            k = (po.get("message_id") or "") + "|" + str(po.get("datum") or "")
            rez[k] = o
    return rez

def razlog(o):
    st = o.get("status") or ""
    odg = [x.get("vrsta") for x in (o.get("odgovor") or []) if isinstance(x, dict)]
    pr = o.get("provera") or {}
    rucna = "RucnaProvera" in st or st.startswith("Neprocitano") or "interna-rucna" in odg or pr.get("rucna_provera") is True
    if not rucna:
        return None
    kl = o.get("klasifikacija") or {}
    nisu = [str(x or "") for x in (kl.get("nisu_procitani") or [])]
    niska = len(kl.get("niska_pouzdanost") or [])
    listovi = [x for x in (pr.get("listovi") or []) if isinstance(x, dict)]
    if any("liči na obrazac" in x.lower() for x in nisu):
        return "naslov liči na CIM"
    if nisu:
        return "nepročitan prilog"
    if niska > 0 or any(x.get("rucna_provera") is True for x in listovi):
        return "sken niske pouzdanosti"
    return "ostalo"

def m7(o):
    odg = [x.get("vrsta") for x in (o.get("odgovor") or []) if isinstance(x, dict)]
    if not ("izvestaj" in odg or "azurirano" in odg):
        return None
    k = (o.get("klasifikacija") or {}).get("klase")
    if not k:
        return "bez klasifikatora"
    return "nije list" if not any(x.get("klasa") in LISTOVI and x.get("sigurna") for x in k) else None

osn, nova = ucitaj(sys.argv[1]), ucitaj(sys.argv[2])
zaj = sorted(set(osn) & set(nova))
print("zajednicki", len(zaj))
for ime, d in (("osnova", osn), ("nova", nova)):
    c = collections.Counter(razlog(d[k]) for k in zaj)
    c7 = collections.Counter(m7(d[k]) for k in zaj)
    ukupno = sum(v for r, v in c.items() if r)
    sop = sum(1 for k in zaj if (d[k].get("status") == "Preskoceno"))
    print(ime, "rucna", ukupno, "(%.1f %%)" % (100.0 * ukupno / max(1, len(zaj) - sop)), dict((r, v) for r, v in c.items() if r), "M7", dict((r, v) for r, v in c7.items() if r))
# primeri promena
pr = collections.Counter()
for k in zaj:
    a, b = razlog(osn[k]), razlog(nova[k])
    if a != b:
        pr[(a, b)] += 1
for (a, b), v in pr.most_common():
    print(" ", a, "->", b, v)
if len(sys.argv) > 3:
    for k in zaj:
        a, b = razlog(osn[k]), razlog(nova[k])
        if a != b and (sys.argv[3] == "*" or sys.argv[3] in str(a) + str(b)):
            print("   ", (nova[k].get("poruka") or {}).get("naslov", "")[:70], "|", a, "->", b)
