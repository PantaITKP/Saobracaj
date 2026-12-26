"""Matrica drumskih puteva stanica - stanica za tmpJOBS (planiranje.tmpPlanPutAuto).

Izvor puteva: (c) OpenStreetMap contributors, ODbL 1.0, izvod Geofabrik (serbia-latest.osm.pbf).
Pokrece se rucno, van aplikacije. Nista ne salje na mrezu i ne cita bazu: ulaz su PBF i CSV stanica, izlaz je CSV.

  python -I matrica_puteva.py serbia-latest.osm.pbf stanice.csv izlaz.csv

stanice.csv: ID;Naziv;Lat;Lon        izlaz.csv: OdID;DoID;Km;Min;MinGrad;PrilazM
Min je vreme po ogranicenjima, bez faktora prosecne brzine i guzve (njih dodaje aplikacija). MinGrad je deo Min kroz
Beograd, Novi Sad i Nis. Biblioteke: osmium, numpy, scipy.
"""
import csv, math, multiprocessing as mp, os, sys, time
import numpy as np

# Brzine gde na mapi nema ogranicenja (km/h): autoput, put za motorna vozila, van naselja, u naselju, lokalni.
AUTOPUT, MOTORNI, VAN, NASELJE, LOKALNI = 130, 100, 80, 50, 40
VRSTE = {'motorway', 'trunk', 'primary', 'secondary', 'tertiary', 'unclassified', 'residential', 'living_street', 'road', 'service',
         'motorway_link', 'trunk_link', 'primary_link', 'secondary_link', 'tertiary_link'}
GRADOVI = [(44.805, 20.455, 11.0), (45.255, 19.840, 5.5), (43.320, 21.900, 5.5)]   # Beograd, Novi Sad, Nis: sredina i poluprecnik u km
CLAT, CLON = 0.0020, 0.0028                                                        # polje oko 220 m za prepoznavanje naselja


def polje(lat, lon):
    return int(lat / CLAT) * 100000 + int(lon / CLON)


def km(a, b, c, d):
    x = math.radians(d - b) * math.cos(math.radians((a + c) / 2))
    return 6371.0 * math.hypot(x, math.radians(c - a))


def ogranicenje(t):
    v = (t.get('maxspeed') or '').split(';')[0].strip()
    if v.isdigit() and 5 <= int(v) <= 130:
        return int(v)
    z = v + ' ' + (t.get('maxspeed:type') or '') + ' ' + (t.get('zone:traffic') or '')
    if 'RS:motorway' in z:
        return AUTOPUT
    if 'RS:trunk' in z:
        return MOTORNI
    if 'RS:urban' in z:
        return NASELJE
    if 'RS:rural' in z:
        return VAN
    return 0


def procitaj(pbf):
    import osmium
    putevi, brojac, naselje = [], {}, set()
    fp = osmium.FileProcessor(pbf, osmium.osm.NODE | osmium.osm.WAY).with_locations().with_filter(osmium.filter.EntityFilter(osmium.osm.WAY)).with_filter(osmium.filter.KeyFilter('highway'))
    for w in fp:
        t = {k: w.tags.get(k) for k in ('highway', 'oneway', 'junction', 'maxspeed', 'maxspeed:type', 'zone:traffic', 'access', 'motor_vehicle', 'motorcar', 'motorroad', 'service', 'area')}
        h = t['highway']
        if h not in VRSTE or t['area'] == 'yes' or t['service'] in ('parking_aisle', 'drive-through'):
            continue
        dozvola = t['motorcar'] or t['motor_vehicle'] or t['access']
        if dozvola in ('no', 'private', 'agricultural', 'forestry', 'emergency'):
            continue
        cvorovi = [(n.ref, n.location.lat, n.location.lon) for n in w.nodes if n.location.valid()]
        if len(cvorovi) < 2:
            continue
        smer = 1 if t['oneway'] in ('yes', '1', 'true') or t['junction'] in ('roundabout', 'circular') or (h == 'motorway' and t['oneway'] != 'no') else -1 if t['oneway'] == '-1' else 0
        if h in ('residential', 'living_street'):
            naselje.update(polje(a, o) for _, a, o in cvorovi)
        for i, (r, _, _) in enumerate(cvorovi):
            brojac[r] = brojac.get(r, 0) + (2 if i in (0, len(cvorovi) - 1) else 1)
        putevi.append((h, smer, ogranicenje(t), t['motorroad'] == 'yes', cvorovi))
    return putevi, brojac, naselje


def brzina(h, zadata, motorni, lat, lon, naselje):
    if zadata:
        return zadata
    o = h.replace('_link', '')
    if o == 'motorway':
        return 60 if h.endswith('_link') else AUTOPUT
    if motorni:
        return MOTORNI
    if o in ('unclassified', 'service', 'road', 'living_street'):
        return LOKALNI if h != 'living_street' else 20
    u_naselju = o == 'residential' or polje(lat, lon) in naselje
    return NASELJE if u_naselju or h.endswith('_link') else VAN


def graf(putevi, brojac, naselje):
    ids, lat, lon, prilaz = {}, [], [], []
    a, b, sek, m, grad = [], [], [], [], []
    def cvor(r, x, y, sme):
        i = ids.get(r)
        if i is None:
            i = ids[r] = len(lat); lat.append(x); lon.append(y); prilaz.append(False)
        if sme:
            prilaz[i] = True
        return i
    for h, smer, zadata, motorni, c in putevi:
        # Stanica se ne vezuje za autoput i motorni put (nema skretanja u dvoriste).
        sme = not motorni and not h.startswith(('motorway', 'trunk'))
        p = cvor(*c[0], sme); s = d = g = 0.0
        for (r0, x0, y0), (r1, x1, y1) in zip(c, c[1:]):
            k = km(x0, y0, x1, y1); mx, my = (x0 + x1) / 2, (y0 + y1) / 2
            t = 3600 * k / brzina(h, zadata, motorni, mx, my, naselje)
            s += t; d += 1000 * k
            if any(km(mx, my, q, w) <= r for q, w, r in GRADOVI):
                g += t
            if brojac[r1] > 1:
                n = cvor(r1, x1, y1, sme)
                if n != p:
                    for od, do, ok in ((p, n, smer >= 0), (n, p, smer <= 0)):
                        if ok:
                            a.append(od); b.append(do); sek.append(max(s, 0.01)); m.append(d); grad.append(g)
                p = n; s = d = g = 0.0
    return np.array(lat), np.array(lon), np.array(prilaz), np.array(a), np.array(b), np.array(sek), np.array(m), np.array(grad)


def priprema(d):
    global G, IVICA, METRI, GRAD, CILJ, N
    from scipy.sparse import csr_matrix
    z = np.load(d)
    N = int(z['n']); METRI, GRAD, CILJ = z['m'], z['g'], z['cilj']
    G = csr_matrix((z['s'], (z['a'], z['b'])), shape=(N, N))
    IVICA = csr_matrix((np.arange(1, len(z['s']) + 1), (z['a'], z['b'])), shape=(N, N))


def iz(i):
    from scipy.sparse.csgraph import dijkstra
    s0 = int(CILJ[i])
    dist, pred = dijkstra(G, indices=s0, return_predecessors=True)
    zbir = {s0: (0.0, 0.0)}
    red = []
    for c in CILJ:
        c = int(c); niz = []; x = c
        if not np.isfinite(dist[c]):
            red.append(None); continue
        while x not in zbir:
            niz.append(x); x = int(pred[x])
        mm, gg = zbir[x]
        for y in reversed(niz):
            o, k = IVICA.indptr[x], IVICA.indptr[x + 1]
            e = IVICA.data[o:k][np.nonzero(IVICA.indices[o:k] == y)[0][0]] - 1
            mm += METRI[e]; gg += GRAD[e]; zbir[y] = (mm, gg); x = y
        red.append((mm / 1000, dist[c] / 60, gg / 60))
    return i, red


def main(pbf, stanice, izlaz):
    from scipy.sparse import csr_matrix
    from scipy.sparse.csgraph import connected_components
    t0 = time.time()
    lat, lon, prilaz, a, b, s, m, g = graf(*procitaj(pbf))
    print(f'graf: {len(lat)} cvorova, {len(a)} ivica, {time.time() - t0:.0f} s', flush=True)
    # Paralelne veze istog para: ostaje najbrza.
    red = np.lexsort((s, b, a)); a, b, s, m, g = a[red], b[red], s[red], m[red], g[red]
    prva = np.r_[True, (a[1:] != a[:-1]) | (b[1:] != b[:-1])]; a, b, s, m, g = a[prva], b[prva], s[prva], m[prva], g[prva]
    _, deo = connected_components(csr_matrix((s, (a, b)), shape=(len(lat), len(lat))), directed=True, connection='strong')
    glavni = deo == np.bincount(deo).argmax()
    moze = np.nonzero(glavni & prilaz)[0]
    st = []
    with open(stanice, encoding='utf-8-sig', newline='') as f:
        for r in csv.DictReader(f, delimiter=';'):
            x, y = float(r['Lat']), float(r['Lon'])
            d = 6371000 * np.hypot(np.radians(lon[moze] - y) * math.cos(math.radians(x)), np.radians(lat[moze] - x))
            k = int(d.argmin())
            if d[k] > 3000:
                print('van mape, izostavljena:', r['ID'], r['Naziv'], int(d[k]), 'm'); continue
            st.append((int(r['ID']), int(moze[k]), int(d[k])))
    # Cvorovi van glavne mreze samo smetaju racunu.
    novi = np.cumsum(glavni) - 1; ok = glavni[a] & glavni[b]
    d = izlaz + '.graf.npz'
    np.savez(d, n=int(glavni.sum()), a=novi[a[ok]], b=novi[b[ok]], s=s[ok], m=m[ok], g=g[ok], cilj=np.array([novi[c] for _, c, _ in st]))
    with mp.Pool(min(8, os.cpu_count() or 1), priprema, (d,)) as pool, open(izlaz, 'w', newline='') as f:
        w = csv.writer(f, delimiter=';'); w.writerow(['OdID', 'DoID', 'Km', 'Min', 'MinGrad', 'PrilazM'])
        for i, r in pool.imap(iz, range(len(st)), chunksize=4):
            for j, x in enumerate(r):
                if i != j and x is not None:
                    w.writerow([st[i][0], st[j][0], f'{x[0]:.1f}', f'{x[1]:.1f}', f'{x[2]:.1f}', st[i][2] + st[j][2]])
    os.remove(d)
    print(f'{len(st)} stanica, {time.time() - t0:.0f} s')


if __name__ == '__main__':
    main(*sys.argv[1:4])
