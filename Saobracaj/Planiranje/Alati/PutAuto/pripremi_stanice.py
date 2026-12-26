"""Koordinate stanica za matrica_puteva.py. Procenjene koordinate iz registra (KoordIzvor EKSTRAPOL i sl.) promase i po 40 km,
pa se za njih mesto trazi po nazivu na mapi: zeleznicka stanica, a zatim naselje. (c) OpenStreetMap contributors, ODbL 1.0.

  python -I pripremi_stanice.py serbia-latest.osm.pbf stanice.csv izlaz.csv

stanice.csv (zarez): ID,Naziv,Latitude,Longitude,KoordIzvor. Izlaz: ID;Naziv;Lat;Lon i spisak ispravki na ekranu.
"""
import csv, math, re, sys
import osmium

CIR = dict(zip('абвгдђежзијклљмнњопрстћуфхцчџшАБВГДЂЕЖЗИЈКЛЉМНЊОПРСТЋУФХЦЧЏШ',
               'a b v g d đ e ž z i j k l lj m n nj o p r s t ć u f h c č dž š'.split() * 2))
RUCNO = {41: (44.79363, 20.453128), 1345: (44.6565, 20.2100)}   # Beograd Centar (kao stanica 1703), Obrenovac


def norm(s):
    s = ''.join(CIR.get(c, c) for c in s).lower()
    for a, b in (('đ', 'dj'), ('ž', 'z'), ('ć', 'c'), ('č', 'c'), ('š', 's')):
        s = s.replace(a, b)
    s = re.sub(r'\b(zeleznicka stanica|stajaliste|teretna|fabrika|ranzirna|rasputnica|gr\.|bolnica|vasariste|predgradje|lozionica|spoljna|dunav)', ' ', s)
    return re.sub(r'[^a-z0-9]+', ' ', s).strip()


def km(a, b, c, d):
    return 6371 * math.hypot(math.radians(d - b) * math.cos(math.radians(a)), math.radians(c - a))


def main(pbf, ulaz, izlaz):
    st, nas = {}, {}
    for o in osmium.FileProcessor(pbf, osmium.osm.NODE).with_filter(osmium.filter.KeyFilter('railway', 'place')):
        t = o.tags
        n = t.get('name')
        if not n:
            continue
        if t.get('railway') in ('station', 'halt', 'yard'):
            st.setdefault(norm(n), []).append((o.location.lat, o.location.lon))
        elif t.get('place') in ('city', 'town', 'village', 'suburb'):
            nas.setdefault(norm(n), []).append((o.location.lat, o.location.lon))
    with open(ulaz, encoding='utf-8-sig', newline='') as f, open(izlaz, 'w', encoding='utf-8', newline='') as g:
        w = csv.writer(g, delimiter=';')
        w.writerow(['ID', 'Naziv', 'Lat', 'Lon'])
        for r in csv.DictReader(f):
            i, x, y, iz = int(r['ID']), float(r['Latitude'] or 0), float(r['Longitude'] or 0), r['KoordIzvor']
            if i in RUCNO:
                x, y = RUCNO[i]
            elif x == 0 or iz.startswith('EKSTRAPOL'):
                nadji = st.get(norm(r['Naziv'])) or nas.get(norm(r['Naziv']))
                if nadji and x:
                    c = min(nadji, key=lambda q: km(x, y, *q))
                elif nadji and len(nadji) == 1:
                    c = nadji[0]
                else:
                    c = None
                if c:
                    d = km(x, y, *c) if x else -1
                    # Granicna tacka i deo velikog cvora ostaju gde su kad su blizu svog mesta.
                    if d < 0 or d > 8:
                        print(f"{i} {r['Naziv']}: {'bez koordinata' if d < 0 else f'pomereno {d:.0f} km'}")
                        x, y = c
                else:
                    print(f"{i} {r['Naziv']}: procena, na mapi nema tog naziva")
            if x:
                w.writerow([i, r['Naziv'], x, y])


if __name__ == '__main__':
    main(*sys.argv[1:4])
