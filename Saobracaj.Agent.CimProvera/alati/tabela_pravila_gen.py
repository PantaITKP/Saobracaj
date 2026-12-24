"""v3.8.0 C1: jednokratno pravi pravila\\tabela_pravila.csv iz cim_validation_rules.json + skupova iz Provere.cs + odluka (CLAUDE.md, ODLUKE)."""
import json, sys

json_put, izlaz = sys.argv[1], sys.argv[2]
d = json.load(open(json_put, encoding="utf-8"))
pravila = []
def walk(x):
    if isinstance(x, dict):
        if "id" in x and ("severity" in x or "field" in x or "message" in x):
            pravila.append(x)
        for v in x.values():
            walk(v)
    elif isinstance(x, list):
        for v in x:
            walk(v)
walk(d)

SAMO_KP = {"R49", "R50"}
UVEK_VAZI = {"KP57", "R58A", "R62", "R62-OBLIK", "KP2"}
ZAVISI_OD_VRSTE = {"R30", "KP7-PLATILAC", "KP3", "KP57", "KP7"}
SAMO_CIM = {"KP7-PLATILAC", "KP7-NEJASNO", "KP3", "KP7"}
# odluka 2.12. / CLAUDE.md „Pečat“: bez pečata (radna verzija) su ovo upozorenja, sa pečatom greške; R62 je uvek GREŠKA (B7)
PRE_OVERE = {"R16", "R25-MASA", "R29", "X26", "KP7", "KP3", "KP57"}
# prioritetne rubrike (2.12., B4) – na skenu važi API ≥ 0,70
PRIORITETNE = {"1", "4", "7", "10", "13", "16", "18", "21", "23", "24", "57", "62", "58a"}

def rubrika(p):
    f = str(p.get("field") or "")
    pid = p["id"]
    if not f and pid.startswith("R"):
        f = pid[1:].split("-")[0].lower()
    if not f and pid.startswith("KP"):
        f = pid[2:].split("-")[0]
    import re
    m = re.match(r"^r?(\d+[a-z]?)", f.lower())
    return m.group(1) if m else f

red = ["id;tezina;primalac;pre_overe;kp_list;sken;samo_kp;uvek_vazi;zavisi_od_vrste;samo_cim;napomena"]
for p in pravila:
    pid = p["id"]
    t = p.get("severity") or ""
    prim = "interno" if p.get("samo_interno") is True or pid in SAMO_KP or pid == "KP7-INFO" else ("-" if not t else "posiljalac")
    pre = "upozorenje" if pid in PRE_OVERE else ("greska" if pid in ("R62",) else "-")
    kp = "interno" if t else "-"
    rb = rubrika(p)
    if not t:
        sken = "-"
    elif pid == "R62":
        sken = "nesigurno procitana -> INTERNO"
    elif pid == "R58A":
        sken = "pecat ispod 0,75 -> samo INTERNO (3.6.0 A2)"
    elif rb in PRIORITETNE:
        sken = "API >= 0,70 (prioritetna r" + rb + "), inace INTERNO"
    else:
        sken = "API ili >= 0,90, inace INTERNO"
    nap = ""
    if pid in ("KP7-PLATILAC", "KP7-NIJE-PLATILAC"): nap = "KP kao platilac kroz Srbiju = GRESKA (odluka 1.12.)"
    elif pid == "KP7-INFO": nap = "platilac i provera ponude - samo INTERNO (3.3.10 C4)"
    elif pid == "R62": nap = "uvek GRESKA i na radnoj verziji (2.12., B7)"
    elif pid in ("R49", "R50"): nap = "rubrike prevozioca - samo KP list / INTERNO"
    def b(x): return "da" if x else "-"
    red.append(";".join([pid, t or "-", prim, pre, kp, sken, b(pid in SAMO_KP), b(pid in UVEK_VAZI), b(pid in ZAVISI_OD_VRSTE), b(pid in SAMO_CIM), nap]))

open(izlaz, "w", encoding="utf-8", newline="\r\n").write("\n".join(red) + "\n")
print(len(red) - 1, "pravila")
