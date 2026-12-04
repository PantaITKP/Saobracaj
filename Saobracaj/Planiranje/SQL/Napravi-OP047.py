# Pravi OP_047_MrezaVeza_Obnova.sql iz OP_047_sablon.sqlt i bloka #Grana iz OP_010_MrezaPodaci.sql.
# Pomocni alat (ne pokrece se na bazi). Pokretanje: python Napravi-OP047.py
import io, os

ovde = os.path.dirname(os.path.abspath(__file__))
podaci = io.open(os.path.join(ovde, 'OP_010_MrezaPodaci.sql'), encoding='utf-8-sig').read().split('\n')
podaci = [l.rstrip('\r') for l in podaci]

# CREATE TABLE #Grana (bez reda IF ... DROP TABLE #Grana)
poc = next(i for i, l in enumerate(podaci) if l.startswith('CREATE TABLE #Grana'))
kraj = next(i for i in range(poc, len(podaci)) if podaci[i].startswith(');'))
sema = podaci[poc:kraj + 1]

# INSERT #Grana ... do prvog GO posle njih
prvi = next(i for i, l in enumerate(podaci) if l.startswith('INSERT #Grana'))
go = next(i for i in range(prvi, len(podaci)) if podaci[i].strip() == 'GO')
redovi = podaci[prvi:go]

assert not any('DROP' in l.upper() and l.upper().startswith('IF OBJECT_ID') for l in sema + redovi)
broj = sum(1 for l in redovi if l.startswith("(N'"))
assert broj == 812, broj

blok = '\n'.join(['-- OP_010_MrezaPodaci.sql, redovi %d-%d i %d-%d (%d grana)' % (poc + 1, kraj + 1, prvi + 1, go, broj)] + sema + redovi)
sablon = io.open(os.path.join(ovde, 'OP_047_sablon.sqlt'), encoding='utf-8').read()
assert sablon.count('--@@GRANA@@') == 1
izlaz = sablon.replace('--@@GRANA@@', blok)
io.open(os.path.join(ovde, 'OP_047_MrezaVeza_Obnova.sql'), 'w', encoding='utf-8-sig', newline='\r\n').write(izlaz)
print('OP_047_MrezaVeza_Obnova.sql: %d grana, %d bajtova' % (broj, len(izlaz.encode('utf-8'))))
