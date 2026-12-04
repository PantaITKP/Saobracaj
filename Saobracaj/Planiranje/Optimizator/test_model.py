"""Provera modela bez baze: python -m pytest test_model.py"""
from datetime import datetime, timedelta

from model import Lokomotiva, Osoba, Posao, Ulaz, Zauzetost, resi, zna_deonicu

D = datetime(2026, 11, 2)
A, B, C = 1, 2, 3


def minuta(a, b):
    if a is None or b is None or a == b:
        return 0
    return {frozenset((A, B)): 120, frozenset((B, C)): 120, frozenset((A, C)): 240}[frozenset((a, b))]


def posao(i, sat, sati=6, potrebno=None, od=A, do=B, **k):
    return Posao(i, D + timedelta(hours=sat), D + timedelta(hours=sat + sati), od, do, potrebno or {185: 1}, **k)


# Pruga 7: mesta A (RB 1), B (RB 2), C (RB 3), stanica 4 (RB 4).
RB = {(7, A): 1, (7, B): 2, (7, C): 3, (7, 4): 4}


def ulaz(poslovi, lokomotive, zauzetosti=(), osobe=(), rb_mesta=None):
    return Ulaz(list(poslovi), list(lokomotive), list(zauzetosti), list(osobe), minuta, vreme_resavanja_s=10, rb_mesta=dict(RB if rb_mesta is None else rb_mesta))


def lok(i, serija=185, vuca="E", maticna=A):
    return Lokomotiva(i, serija, vuca, maticna)


def osoba(s, smena=True, pruge=None, vazi_do=None):
    """Zna serije lokomotiva 10–12 i 100–138 (rok vazi_do) i celu prugu 7, osim ako su zadate pruge {pruga: [(od, do, važi do)]}."""
    lok = {l: vazi_do for l in list(range(10, 13)) + list(range(100, 139))}
    o = Osoba(s, lokomotive=lok, pruge=pruge if pruge is not None else {7: [(None, None, None)]})
    if smena:
        o.smene.append((D, D + timedelta(days=7)))
    return o


def test_preklapanje_nije_moguce():
    r = resi(ulaz([posao(1, 8), posao(2, 9)], [lok(10)]))
    assert len(r.dodele) == 1 and len(r.nedodeljeni) == 1


def test_oba_posla_dobijaju_razlicite_lokomotive():
    r = resi(ulaz([posao(1, 8), posao(2, 9)], [lok(10), lok(11)]))
    assert not r.nedodeljeni
    assert {tuple(d.lokomotive) for d in r.dodele} == {(10,), (11,)}


def test_prazna_voznja_izmedju_poslova():
    # Posao 1 završava u B u 14:00, posao 2 kreće iz A: 2 h prazne vožnje ne staje pre 15:00.
    r = resi(ulaz([posao(1, 8), posao(2, 15, od=A, do=C)], [lok(10)]))
    assert len(r.dodele) == 1
    r = resi(ulaz([posao(1, 8), posao(2, 17, od=A, do=C)], [lok(10)]))
    assert len(r.dodele) == 2


def test_bira_blizu_lokomotivu():
    r = resi(ulaz([posao(1, 8)], [lok(10, maticna=C), lok(11, maticna=A)]))
    assert r.dodele[0].lokomotive == [11]
    assert r.dodele[0].prazna_voznja_min == 0


def test_dvostruka_vuca_iste_serije():
    r = resi(ulaz([posao(1, 8, potrebno={185: 2})], [lok(10), lok(11, serija=193), lok(12)]))
    assert sorted(r.dodele[0].lokomotive) == [10, 12]


def test_servis_iskljucuje():
    z = Zauzetost(10, "SERVIS", D, D + timedelta(days=1))
    r = resi(ulaz([posao(1, 8)], [lok(10)], [z]))
    assert r.nedodeljeni == [1]


def test_namenska_samo_za_svoj_projekat():
    z = Zauzetost(10, "NAMENSKA", D, D + timedelta(days=1), "X")
    assert resi(ulaz([posao(1, 8)], [lok(10)], [z])).nedodeljeni == [1]
    assert not resi(ulaz([posao(1, 8, projekat="X")], [lok(10)], [z])).nedodeljeni


def test_vrsta_vuce():
    r = resi(ulaz([posao(1, 8, samo_dizel=True)], [lok(10), lok(11, vuca="D")]))
    assert r.dodele[0].lokomotive == [11]


def test_masinovodja_sa_kvalifikacijom_i_smenom():
    o1, o2 = osoba(1, smena=False), osoba(2)
    r = resi(ulaz([posao(1, 8, deonice=[(7, A, B)])], [lok(10)], osobe=[o1, o2]))
    assert r.dodele[0].masinovodja == 2


def test_bez_kvalifikacije_za_prugu():
    o = osoba(1)
    r = resi(ulaz([posao(1, 8, deonice=[(99, A, B)])], [lok(10)], osobe=[o]))
    assert r.dodele[0].masinovodja is None


def test_odmor_masinovodje():
    r = resi(ulaz([posao(1, 8, deonice=[(7, A, B)]), posao(2, 16, deonice=[(7, A, B)])], [lok(10), lok(11)], osobe=[osoba(1)]))
    assert len(r.dodele) == 2
    assert sum(1 for d in r.dodele if d.masinovodja == 1) == 1


def test_veliki_plan_u_roku():
    poslovi = [posao(i, (i * 3) % 150) for i in range(1, 81)]
    lokomotive = [lok(100 + i, maticna=[A, B, C][i % 3]) for i in range(39)]
    osobe = [osoba(i) for i in range(1, 31)]
    u = ulaz(poslovi, lokomotive, osobe=osobe)
    u.vreme_resavanja_s = 25
    r = resi(u)
    assert r.status in ("OPTIMAL", "FEASIBLE")
    po_lok = {}
    for d in r.dodele:
        for l in d.lokomotive:
            po_lok.setdefault(l, []).append(d.posao)
    po_id = {p.id: p for p in poslovi}
    for l, lista in po_lok.items():
        izabrani = sorted((po_id[i] for i in lista), key=lambda p: p.prijem)
        for a, b in zip(izabrani, izabrani[1:]):
            assert a.predaja + timedelta(minutes=minuta(a.predaja_stanica, b.prijem_stanica)) <= b.prijem


# ---- Dorada 2: deo pruge, Od = Do, istekao rok ----

def test_deo_pruge_pokriva_samo_svoje_deonice():
    o = osoba(1, pruge={7: [(A, B, None)]})
    u = ulaz([], [], osobe=[o])
    assert zna_deonicu(u, o, (7, A, B), D)
    assert zna_deonicu(u, o, (7, B, A), D)          # smer nije bitan
    assert not zna_deonicu(u, o, (7, B, C), D)      # C je van Od–Do
    r = resi(ulaz([posao(1, 8, deonice=[(7, A, B), (7, B, C)])], [lok(10)], osobe=[o]))
    assert r.dodele[0].masinovodja is None
    r = resi(ulaz([posao(1, 8, deonice=[(7, A, B)])], [lok(10)], osobe=[o]))
    assert r.dodele[0].masinovodja == 1


def test_deo_pruge_obrnut_redosled_od_do():
    o = osoba(1, pruge={7: [(C, A, None)]})
    assert zna_deonicu(ulaz([], []), o, (7, A, B), D)


def test_od_jednako_do_pokriva_samo_tu_stanicu():
    o = osoba(1, pruge={7: [(B, B, None)]})
    u = ulaz([], [])
    assert not zna_deonicu(u, o, (7, A, B), D)
    assert not zna_deonicu(u, o, (7, B, C), D)


def test_vise_delova_iste_pruge():
    o = osoba(1, pruge={7: [(A, B, None), (C, 4, None)]})
    u = ulaz([], [])
    assert zna_deonicu(u, o, (7, A, B), D) and zna_deonicu(u, o, (7, C, 4), D)
    assert not zna_deonicu(u, o, (7, B, C), D)


def test_istekla_pruga_se_ne_racuna():
    o = osoba(1, pruge={7: [(None, None, D - timedelta(days=1))]})
    r = resi(ulaz([posao(1, 8, deonice=[(7, A, B)])], [lok(10)], osobe=[o]))
    assert r.dodele[0].masinovodja is None
    o = osoba(1, pruge={7: [(None, None, D)]})            # važi i na sam dan isteka
    r = resi(ulaz([posao(1, 8, deonice=[(7, A, B)])], [lok(10)], osobe=[o]))
    assert r.dodele[0].masinovodja == 1


def test_istekla_serija_se_ne_racuna():
    r = resi(ulaz([posao(1, 8, deonice=[(7, A, B)])], [lok(10)], osobe=[osoba(1, vazi_do=D - timedelta(days=1))]))
    assert r.dodele[0].masinovodja is None
    r = resi(ulaz([posao(1, 8, deonice=[(7, A, B)])], [lok(10)], osobe=[osoba(1, vazi_do=D + timedelta(days=30))]))
    assert r.dodele[0].masinovodja == 1


def test_deonica_bez_rb_traze_celu_prugu():
    # Stanica 9 nije mesto pruge 7 (npr. veza iz naziva): deo se ne može proveriti, pa važi samo znanje cele pruge.
    deo, cela = osoba(1, pruge={7: [(A, B, None)]}), osoba(2, pruge={7: [(A, 4, None)]})
    u = ulaz([], [])
    assert not zna_deonicu(u, deo, (7, B, 9), D)
    assert zna_deonicu(u, cela, (7, B, 9), D)
    assert zna_deonicu(u, osoba(3), (7, B, 9), D)        # bez Od/Do = cela pruga


def test_stanica_vise_puta_na_pruzi():
    # Pruga 8 je petlja: stanica 1 je na RB 1 i RB 9; stanica 2 je RB 2, stanica 3 je RB 8.
    u = ulaz([], [], rb_mesta={(8, 1): [1, 9], (8, 2): 2, (8, 3): 8})
    # Deonica 3–1 uzima susedne RB 8–9 (ne 8–1).
    assert zna_deonicu(u, osoba(1, pruge={8: [(2, 1, None)]}), (8, 3, 1), D)       # Od 2, Do 1: najširi opseg RB 2–9
    assert not zna_deonicu(u, osoba(2, pruge={8: [(2, 3, None)]}), (8, 3, 1), D)   # RB 2–8 ne sadrži 9
    # Deonica 1–2 uzima RB 1–2.
    assert zna_deonicu(u, osoba(3, pruge={8: [(1, 3, None)]}), (8, 1, 2), D)       # Od 1, Do 3: najširi opseg RB 1–8
    assert not zna_deonicu(u, osoba(1, pruge={8: [(2, 1, None)]}), (8, 1, 2), D)   # RB 2–9 ne sadrži RB 1 (posledica pravila „najširi“)
    # Od = Do ne pokriva nijednu deonicu, iako je stanica na dva mesta pruge.
    assert not zna_deonicu(u, osoba(4, pruge={8: [(1, 1, None)]}), (8, 3, 1), D)
