"""Razlike po mailu (status, nalazi, dokumenti) izmedju dve arhive na suvo: python razlike_v381.py <osnova> <nova> <izlaz.txt>"""
import json,sys,glob,os,collections
def uc(k):
    r={}
    for f in glob.glob(os.path.join(k,'deo_*','izlaz','_Analiza','*','rezultati.jsonl')):
        for l in open(f,encoding='utf-8'):
            try:o=json.loads(l)
            except Exception:continue
            p=o.get('poruka') or {}; r[(p.get('message_id') or '')+'|'+(p.get('datum') or '')]=o
    return r
def nal(o):
    c=collections.Counter()
    for l in (o.get('provera') or {}).get('listovi') or []:
        for n in l.get('nalazi') or []:
            if n.get('pravilo')=='INFO-API': continue
            c[(n.get('pravilo'),str(n.get('rubrika')),n.get('tezina'),bool(n.get('samo_interno')))]+=1
    return c
def dok(o): return collections.Counter((d.get('fajl') or '',d.get('opis') or d.get('tip') or '') for d in (o.get('klasifikacija') or {}).get('dokumenti') or [])
def sz(o):
    p=o.get('provera') or {}
    return (o.get('status'),tuple(sorted(x.get('vrsta','') for x in o.get('odgovor') or [])),p.get('gresaka'),p.get('upozorenja'),bool(p.get('rucna_provera')),len(p.get('listovi') or []))
def dog(o): return collections.Counter(json.dumps(x,sort_keys=True,ensure_ascii=False)[:200] for x in o.get('dogadjaji') or [])
A,B=uc(sys.argv[1]),uc(sys.argv[2]); z=sorted(set(A)&set(B)); n=0
s=collections.Counter()
with open(sys.argv[3],'w',encoding='utf-8') as f:
    for k in z:
        a,b=A[k],B[k]; r=[]
        if sz(a)!=sz(b): r.append('   stanje: %s -> %s'%(sz(a),sz(b))); s['stanje']+=1
        for i,(x,y) in enumerate(((nal(a),nal(b)),(dok(a),dok(b)),(dog(a),dog(b)))):
            if x!=y:
                s[('nalazi','dokumenti','dogadjaji')[i]]+=1
                r+=['   - %s'%(q,) for q in (x-y)]+['   + %s'%(q,) for q in (y-x)]
        if r: n+=1; f.write('== %s | %s\n%s\n'%(os.path.basename(b.get('arhiva') or a.get('arhiva') or '')[:60],((b.get('poruka') or {}).get('naslov') or '')[:70],'\n'.join(r)))
print('osnova',len(A),'nova',len(B),'zajednicki',len(z),'sa razlikom',n,dict(s))
