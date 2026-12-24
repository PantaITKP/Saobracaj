# 3.8.0 A7: mase listova (r62 broj otpravljanja, masa r25 kg, kola) iz istorije listova arhive na suvo (v370c) -> pravila\mase_listova.csv
# Upotreba: python mase_listova_gen.py <folder arhive v370c> <izlaz csv>
import json, sys, os, re, glob

def cif(s):
    return re.sub(r"\D", "", s or "")

def main():
    koren, izlaz = sys.argv[1], sys.argv[2]
    zapisi = {}
    for f in glob.glob(os.path.join(koren, "deo_*", "izlaz", "radni", "stanje", "listovi.json")):
        with open(f, encoding="utf-8-sig") as h:
            for z in json.load(h):
                broj, masa = cif(z.get("Broj")), cif(z.get("Masa"))
                kola = sorted({k for k in (cif(x) for x in z.get("Kola") or []) if len(k) == 12})
                if len(broj) < 5 or len(masa) < 4 or len(kola) < 2:
                    continue
                kljuc = (broj, ",".join(kola))
                zapisi.setdefault(kljuc, set()).add(masa)
    redovi = []
    for (broj, kola), mase in sorted(zapisi.items()):
        if len(mase) != 1:
            continue  # ista r62 i kola sa dve mase = dve verzije lista - ne dopunjuje se
        redovi.append("%s;%s;%s" % (broj, next(iter(mase)), kola))
    with open(izlaz, "w", encoding="utf-8", newline="\r\n") as h:
        h.write("broj;masa_kg;kola\n")
        for r in redovi:
            h.write(r + "\n")
    print("zapisa", len(redovi), "od", len(zapisi))

main()
