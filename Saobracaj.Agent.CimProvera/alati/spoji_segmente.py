"""Spaja segmenti\\S1|S2\\nove_350.json u ocekivano.json (stara kopija ocekivano_340.json); preskace stavke sa istim nazivom."""
import json, os, shutil, sys
z = os.path.join(os.environ.get("CIMPROVERA_TESTIRANJE", r"S:\Agenti\CimProvera\Testiranje"), "_ZlatniSkup", "segmenti")
for s in sys.argv[1:] or ["S1", "S2"]:
    f = os.path.join(z, s, "ocekivano.json")
    n = os.path.join(z, s, "nove_350.json")
    stara = os.path.join(z, s, "ocekivano_340.json")
    if not os.path.exists(stara):
        shutil.copy2(f, stara)
    o = json.load(open(stara, encoding="utf-8-sig"))
    nove = json.load(open(n, encoding="utf-8-sig"))["poslovi"]
    imena = {p.get("naziv") for p in o["poslovi"]}
    dodato = [p for p in nove if p.get("naziv") not in imena]
    o["poslovi"].extend(dodato)
    json.dump(o, open(f, "w", encoding="utf-8"), ensure_ascii=False, indent=2)
    print(s, "bilo", len(imena), "dodato", len(dodato), "ukupno", len(o["poslovi"]))
