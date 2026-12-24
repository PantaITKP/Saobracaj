"""S8 (3.8.0 C5): dupli i kontradiktorni nalazi po tovarnom listu u arhivi na suvo.

Upotreba: python s8_nalazi.py <folder arhive (v370c)> [izlaz.md]
- dupli: isti (pravilo, rubrika, list) više puta u nalazima jednog lista (istog maila);
- kontradiktorni u listu: isti (pravilo, rubrika) sa različitom težinom ili različitim primaocem (interno / pošiljalac) u istom listu;
  ili dva pravila iz iste grupe koja se isključuju (KP7-PLATILAC / KP7-NIJE-PLATILAC / KP7-INFO / KP7-NEJASNO);
- kontradiktorni između mailova: isti list (cela r62) u dva maila, isto pravilo sa različitom težinom/primaocem, a pečat (radna/konačna) isti;
- numeracija: redni brojevi u telu odgovora koji se ponavljaju (R4 – „8. Rubrika 7“ u više blokova).
"""
import json, sys, glob, os, collections, re

NECITLJIVO = re.compile(r"(?i)nečitljiv|nije pouzdano pročitan|proveriti ručno|ručna provera")
ISKLJUCUJU = [{"KP7-PLATILAC", "KP7-NIJE-PLATILAC", "KP7-INFO", "KP7-NEJASNO"}]


def zapisi(folder):
    for f in sorted(glob.glob(os.path.join(folder, "deo_*", "izlaz", "_Analiza", "*", "rezultati.jsonl"))):
        for line in open(f, encoding="utf-8"):
            try:
                yield json.loads(line)
            except Exception:
                continue


def r62_kljuc(l):
    r = (l.get("r62") or "").strip()
    if l.get("r62_nesigurno") or not re.match(r"^\d{2}\s?\d{5,6}.*\d{4}.*\d{5}", r):
        return None
    c = re.sub(r"\D", "", r)
    return c if len(c) >= 19 else None


def glavni(folder, izlaz=None):
    dupli = collections.Counter(); dupli_primeri = collections.defaultdict(list)
    kontra = collections.Counter(); kontra_primeri = collections.defaultdict(list)
    po_r62 = collections.defaultdict(list)
    numeracija = 0; num_primeri = []
    listova = mailova = 0
    for o in zapisi(folder):
        p = o.get("provera") or {}
        tema = ((o.get("poruka") or {}).get("tema") or "")[:70]
        uid = (o.get("poruka") or {}).get("uid") or (o.get("poruka") or {}).get("fajl") or ""
        ls = p.get("listovi") or []
        if ls: mailova += 1
        for l in ls:
            listova += 1
            c = collections.Counter(); t = collections.defaultdict(set)
            pravila = set()
            for n in l.get("nalazi") or []:
                k = (n.get("pravilo"), n.get("rubrika"))
                c[k] += 1
                t[k].add((n.get("tezina"), bool(n.get("samo_interno"))))
                pravila.add(n.get("pravilo"))
            for k, v in c.items():
                if v > 1:
                    dupli[k[0]] += 1
                    if len(dupli_primeri[k[0]]) < 3: dupli_primeri[k[0]].append(f"{uid} {tema} – {l.get('oznaka')} r{k[1]} ×{v}")
                if len(t[k]) > 1:
                    kontra[k[0]] += 1
                    if len(kontra_primeri[k[0]]) < 3: kontra_primeri[k[0]].append(f"{uid} {tema} – {l.get('oznaka')} r{k[1]}: {sorted(t[k])}")
            for g in ISKLJUCUJU:
                x = pravila & g
                if len(x) > 1:
                    key = "/".join(sorted(x)); kontra[key] += 1
                    if len(kontra_primeri[key]) < 3: kontra_primeri[key].append(f"{uid} {tema} – {l.get('oznaka')}")
            rk = r62_kljuc(l)
            if rk:
                po_r62[rk].append((uid, tema, l.get("pecat") or "", {(n.get("pravilo"), n.get("rubrika")): (n.get("tezina"), bool(n.get("samo_interno"))) for n in l.get("nalazi") or []
                                                                      if not NECITLJIVO.search(n.get("tekst") or "")}))
        for od in o.get("odgovor") or []:
            telo = od.get("telo") or ""
            # redni brojevi u istom odeljku (POTREBNE ISPRAVKE / NAPOMENE / INTERNO) moraju rasti 1, 2, 3…
            for odeljak in re.split(r"\r?\n(?=POTREBNE ISPRAVKE|NAPOMENE|INTERNO|CORRECTIONS REQUIRED|REMARKS|INTERNAL)", telo):
                # v3.8.0: numeracija od 1 po listu je namerna (2.9.3) - grupa = podnaslov "— ... —"; greska je broj koji ne raste u grupi
                grupe = re.split(r"(?m)^— .* —\s*$", odeljak)
                br = [int(x) for x in re.findall(r"(?m)^(\d{1,3})\. ", odeljak)]
                if any((lambda b: any(b[i] <= b[i-1] for i in range(1, len(b))))([int(x) for x in re.findall(r"(?m)^(\d{1,3})\. ", g)]) for g in grupe):
                    numeracija += 1
                    if len(num_primeri) < 5: num_primeri.append(f"{uid} {tema}: {br[:14]}")
                    break
    medju = collections.Counter(); medju_primeri = collections.defaultdict(list)
    for rk, v in po_r62.items():
        if len({x[0] for x in v}) < 2: continue
        for i in range(len(v)):
            for j in range(i + 1, len(v)):
                a, b = v[i], v[j]
                if a[0] == b[0] or (a[2] or "")[:7] != (b[2] or "")[:7]: continue
                for k in set(a[3]) & set(b[3]):
                    if a[3][k] != b[3][k]:
                        medju[k[0]] += 1
                        if len(medju_primeri[k[0]]) < 3: medju_primeri[k[0]].append(f"r62 {rk}: {a[0]} {a[3][k]} ↔ {b[0]} {b[3][k]}")
    red = [f"# S8 – dupli i kontradiktorni nalazi ({folder})", "", f"mailova sa listom {mailova}, listova {listova}", "",
           f"| mera | broj |", "|---|---|",
           f"| dupli (pravilo, rubrika, list) | {sum(dupli.values())} |",
           f"| kontradiktorni u listu | {sum(kontra.values())} |",
           f"| kontradiktorni između mailova (ista r62, isti pečat) | {sum(medju.values())} |",
           f"| odgovori sa ponovljenim rednim brojem | {numeracija} |", ""]
    for naslov, c, pr in (("Dupli", dupli, dupli_primeri), ("Kontradiktorni u listu", kontra, kontra_primeri), ("Između mailova", medju, medju_primeri)):
        red.append(f"## {naslov}")
        for k, v in c.most_common(25):
            red.append(f"- {k}: {v} – " + " | ".join(pr[k]))
        red.append("")
    red.append("## Numeracija"); red += ["- " + x for x in num_primeri]
    txt = "\n".join(red)
    if izlaz: open(izlaz, "w", encoding="utf-8").write(txt)
    print(txt[:6000])


if __name__ == "__main__":
    glavni(sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else None)
