# Poredjenje arhive na suvo: osnova (3.4.0) prema novoj (3.5.0), po mailu (message_id + datum).
# Upotreba: python uporedi_arhive.py <osnova_dir> <nova_dir> <izlaz.md>
import glob, json, os, sys, collections

def ucitaj(koren):
    rez = {}
    for f in sorted(glob.glob(os.path.join(koren, 'deo_*', 'izlaz', '_Analiza', '*', 'rezultati.jsonl'))):
        deo = f.split(os.sep)[-5]
        for l in open(f, encoding='utf-8'):
            l = l.strip()
            if not l:
                continue
            try:
                o = json.loads(l)
            except Exception:
                continue
            p = o.get('poruka') or {}
            k = (p.get('message_id') or '') + '|' + (p.get('datum') or '')
            o['_deo'] = deo
            rez[k] = o
    return rez

def sazmi(o):
    pr = o.get('provera') or {}
    kl = o.get('klasifikacija') or {}
    return {
        'status': o.get('status'),
        'odgovor': tuple(sorted(x.get('vrsta', '') for x in (o.get('odgovor') or []))),
        'gresaka': pr.get('gresaka'),
        'upozorenja': pr.get('upozorenja'),
        'rucna': bool(pr.get('rucna_provera')),
        'listova': len(pr.get('listovi') or []),
        'nisu_procitani': len(kl.get('nisu_procitani') or []),
        'trajanje': (o.get('trajanje') or {}).get('ukupno') or 0,
        'naslov': ((o.get('poruka') or {}).get('naslov') or '')[:60],
        'arhiva': os.path.basename(o.get('arhiva') or ''),
    }

def main(a, b, izlaz):
    A, B = ucitaj(a), ucitaj(b)
    zaj = sorted(set(A) & set(B))
    raz = collections.Counter(); primeri = collections.defaultdict(list)
    prelaz = collections.Counter()
    tA = []; tB = []
    for k in zaj:
        x, y = sazmi(A[k]), sazmi(B[k])
        tA.append(x['trajanje']); tB.append(y['trajanje'])
        for polje in ('status', 'odgovor', 'gresaka', 'upozorenja', 'rucna', 'listova', 'nisu_procitani'):
            if x[polje] != y[polje]:
                raz[polje] += 1
                if len(primeri[polje]) < 25:
                    primeri[polje].append((y['arhiva'] or k[:40], x[polje], y[polje]))
        if x['status'] != y['status']:
            prelaz[(x['status'], y['status'])] += 1
    def p95(l):
        l = sorted(l); return l[int(0.95 * (len(l) - 1))] if l else 0
    with open(izlaz, 'w', encoding='utf-8') as f:
        f.write('# Arhiva na suvo – osnova prema 3.5.0\n\n')
        f.write('- osnova: `%s` (%d mailova)\n- nova: `%s` (%d mailova)\n- zajednički deo: **%d** mailova\n\n' % (a, len(A), b, len(B), len(zaj)))
        f.write('| mera | osnova | 3.5.0 |\n|---|---|---|\n')
        for s in ('rucna', ):
            f.write('| ručna provera (mailova) | %d | %d |\n' % (sum(sazmi(A[k])['rucna'] for k in zaj), sum(sazmi(B[k])['rucna'] for k in zaj)))
        izv = lambda D: sum(1 for k in zaj if 'izvestaj' in sazmi(D[k])['odgovor'])
        f.write('| izveštaj pošiljaocu (mailova) | %d | %d |\n' % (izv(A), izv(B)))
        f.write('| nepročitani prilozi (zbir) | %d | %d |\n' % (sum(sazmi(A[k])['nisu_procitani'] for k in zaj), sum(sazmi(B[k])['nisu_procitani'] for k in zaj)))
        f.write('| trajanje p95 (s, offline, keš) | %.1f | %.1f |\n\n' % (p95(tA), p95(tB)))
        f.write('## Razlike po polju (zajednički deo)\n\n| polje | mailova sa razlikom |\n|---|---|\n')
        for polje, n in raz.most_common():
            f.write('| %s | %d |\n' % (polje, n))
        f.write('\n## Prelazi statusa\n\n| osnova | 3.5.0 | mailova |\n|---|---|---|\n')
        for (s1, s2), n in prelaz.most_common():
            f.write('| %s | %s | %d |\n' % (s1, s2, n))
        for polje, l in primeri.items():
            f.write('\n### Primeri: %s\n\n| mail | osnova | 3.5.0 |\n|---|---|---|\n' % polje)
            for m, v1, v2 in l:
                f.write('| %s | %s | %s |\n' % (m, v1, v2))
        # D3.8: nepoznati obrasci (3.5.0) – strane OSTALO bez sigurne klase, grupisane po obliku imena fajla (cifre -> #)
        import re
        grupe = collections.defaultdict(list)
        for k, o in B.items():
            uid = os.path.basename(o.get('arhiva') or '')[:15]
            for kl in ((o.get('klasifikacija') or {}).get('klase') or []):
                if kl.get('klasa') == 'OSTALO' and not kl.get('sigurna'):
                    ime = os.path.basename((kl.get('fajl') or '').replace('/', os.sep))
                    oblik = re.sub(r'\d+', '#', os.path.splitext(ime)[0].lower())
                    oblik = re.sub(r'[\s_\-.]+', ' ', oblik).strip()[:50]
                    grupe[oblik].append((uid, ime, kl.get('strana')))
        f.write('\n## D3.8 Nepoznati obrasci (3.5.0, strane OSTALO bez sigurne klase, >= 3 pojavljivanja)\n\n| oblik imena | strana | mailova | primeri |\n|---|---|---|---|\n')
        for oblik, l in sorted(grupe.items(), key=lambda x: -len(x[1])):
            mailova = len(set(x[0] for x in l))
            if mailova < 3:
                continue
            f.write('| %s | %d | %d | %s |\n' % (oblik or '(bez imena)', len(l), mailova, '; '.join(sorted(set('%s %s' % (x[0], x[1]) for x in l))[:3])))
    print('zajednicki', len(zaj), 'razlike', dict(raz))

if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2], sys.argv[3])
