# tmpJOBS – operativni plan iz poslova agenta

Forma **tmpJOBS** (`frmTmpJobsPlan`, Transport → Planiranje, pored JOBS) od poslova koje je agent upisao u `planiranje.tmpJobs` pravi predlog plana za narednih 24 h: šta vozi koja lokomotiva, kojom trasom, kada i sa kim. Plan je samo predlog: ne pravi radni nalog, najavu, task ni smenu i ništa ne šalje. Čuva se u tabelama `planiranje.tmpPlan...`; tabele agenta, `OP_*` i `dbo` se samo čitaju (izuzetak je `OP_LokomotivaGps`, koju postojeći `GpsBaza` osvežava pri čitanju GPS-a, kao i na ostalim formama).

Napravljeno po zahtevu iz decembra 2026. (faze 1–9), dorađeno 25.12.2026. (dorada v2: posada, brzina i masa, poslovi bez ETD-a, voz umesto reži vožnje, deljenje voza, tekst). Pravo pristupa je isto kao za „CIM poslovi (test)“ (`frmTmpJobs`).

## 1. Kako se koristi

| Radnja | Šta radi |
|---|---|
| Napravi plan | Čita sveže poslove i GPS, računa do 60 s i čuva **novu verziju**. Zaključani i ručni taskovi ostaju, uklonjeni se ne vraćaju. |
| Preračunaj | Isti taskovi, sveži podaci: vremena, osoblje i provere ponovo. |
| Poništi izmenu | Vraća poslednju ručnu izmenu (do 50 koraka, dok je forma otvorena). |
| Potvrdi plan | Zaključava verziju i upisuje ko i kada. Posle toga se menja samo nova verzija. |
| Prekini | Tokom računa zadržava najbolji plan do tada; tokom učitavanja odustaje. |

- **Plan:** levo lokomotive (ručna stanica važi 24 h, „Vrati na GPS“ je briše) i kartice posla; u sredini tekst po lokomotivama; desno poslovi sa taskovima. Klik na jednom mestu označava isto na ostalima. Na užem ekranu je levi deo na početku sakriven.
- **Mapa plana:** boja je lokomotiva, isprekidano je reži, crveno je samo deo bez trase. Brojevi i trase su uvek vidljivi kad se izabere lokomotiva ili posao, a inače na većem zumu. „Kopiraj ad hoc zahteve“ kopira spisak; zahtev se ne šalje i ne upisuje.
- **Gantogram lokomotiva:** prevlačenje menja vreme ili lokomotivu, razvlačenje trajanje.
- **Gantogram osoblja:** smene u pozadini, zadaci preko njih, nepopunjena mesta na dnu.
- **Problemi:** neisplanirano sa razlogom, kršenja pravila, osoblje i podaci; dvoklik vodi na mesto u planu.

U tekstu je u pasusu lokomotive samo mašinovođa (ko, OJ, od kada, smena, produžena smena). Vozovođa, pomoćnik, pregledači i manevristi su u redu „Ostalo osoblje“ ispod pasusa, po stanicama. Razlozi za prazna mesta su u oblačiću zadatka i u tabu Problemi.

Zaključan ili ručno izmenjen deo voza zadržava u novoj verziji i ostale delove istog voza, inače kola ne bi stigla do njega.

Ručna izmena koja krši pravilo se prikazuje, a ne odbija. Odbija se samo ista osoba na dva mesta; ista lokomotiva ne može na dva mesta jer se vreme pomera, uz poruku.

## 2. Kod

| Deo | Fajlovi |
|---|---|
| Račun, bez baze i ekrana | `Planiranje/TmpPlan/`: `TmpPlaner` (ulazna tačka), `TmpPoslovi` (redosled spiska), `TmpMreza` (rute, zatvori, trase), `TmpVucnaMoc`, `TmpTrajanja`, `TmpAlgoritam`, `TmpDopuna` (vremena, manevra, stajanja), `TmpPomeranje` (kasniji polazak, deljenje i spajanje vožnje zbog posade), `TmpOsoblje`, `TmpProvera` (nezavisna provera), `TmpTekst` i `TmpGenitiv`, `TmpIzmene` |
| Baza | `Planiranje/Podaci/TmpPlanUlazRepo.cs` (čitanje), `TmpPlanRepo.cs` (plan) |
| Forma | `Planiranje/Forme/frmTmpJobsPlan*.cs`, `PregledTekstaPlana.cs`, `DijalogTmpZadatak.cs`, `DijalogStanica.cs`; `Planiranje/Kontrole/KontrolaMapePlana.cs` |
| SQL | `Planiranje/SQL/OP_950_tmpPlan.sql`, pa `OP_951_tmpPlan_v2.sql` (mogu da se puste više puta; prvo proba, pa COMMIT) |
| Testovi | `Saobracaj.Planiranje.Tests` (bez baze) |

## 3. Kako algoritam radi

**Prevozi.** Grupa 1 je Stanica1 → Stanica2, grupa 2 Stanica2 → Stanica3, tranzit Stanica1 → Stanica3. Pripojeni poslovi, stanje `CEKA` i vremena starija od perioda ne ulaze. Grupa 2 čeka dolazak grupe 1 i svoj ETD. Bez ETD-a su kola koja već stoje spremna odmah, a kola koja dovozi ovaj plan `SPREMNOST_BEZ_ETD_MIN` posle dolaska (uz utovarno mesto još 2 × `MANEVRA_MIN`); uz takav prevoz piše „ETD nije upisan – proveriti da li su kola spremna“. Prevoz bez stanice, mase ili broja kola se ne planira i dobija razlog.

**Početna pozicija.** Ručna stanica, pa poslednji GPS, pa šifarnik uz upozorenje. Dalje od 2 km od stanice lokomotiva prvo ide reži do najbliže. Voz sa kolima ne polazi pre `PRIPREMA_NA_POCETKU_MIN` od početka plana.

**Izbor posla.** Prvo posao iz stanice u kojoj je lokomotiva, bez obzira na prioritete. Reži vožnja dolazi u obzir tek kad takvog nema, i to do najbliže stanice sa izvodljivim poslom (najviše 250 km). Zatim tri uporedna lanca sa fiksnim semenom menjaju prioritete i zadržavaju bolje rešenje po težinama iz parametara. Isto pravilo o stanici važi i tada.

**Voz umesto reži vožnje.** Pre svake reži vožnje traži se voz: na celom putu, na delu puta, uz obilazak do `OBILAZAK_UMESTO_REZI_KM`, pa prevoz lokomotive u drugom vozu. Provera je i u računu i posle njega, dok ima promena. Uz svaku preostalu reži vožnju u oblačiću piše „Zašto reži“.

**Brzina i masa.** Vmax je gornja granica: voz vozi najmanjom od brzina Vmax deonice, Vmax serije, `VMAX_TERETNOG_VOZA_KMH` i brzine iz tablice za tu masu i merodavni uspon. Masa je dozvoljena ako je red tablice ima bar u najmanjoj koloni; ispod nje podatka nema, pa voz ne može. Dve lokomotive su zbir × `FAKTOR_DVE_LOK`. Ispod `MIN_BRZINA_UPOZORENJE_KMH` voz ide uz upozorenje. Serija bez tablice (193) sme da vozi, uz „masa nije proverena“. Osovinsko opterećenje važi i za lokomotivu koja se prevozi.

**Pretežak voz.** Jedna lokomotiva, predaja na kraju kontaktne mreže, dve lokomotive, pa deljenje (najviše 6 delova, po stvarnim kolima iz teretnice). Delovi se biraju prema lokomotivama iz plana, mogu da budu različiti i svaki sme da vuku dve. Deo voza se ne šalje ako svi delovi ne stižu do kraja (`TmpProvera`: „deo voza“).

**Trajanje.** Osnova je istorija: prosek poslednjih 10 ispravnih prevoza bez ekstrema (ista trasa i par stanica; isti par; zbir deonica). Na 50 km i više istorijski red ne važi ako traje duže od `MAX_ODNOS_VOZ` (reži `MAX_ODNOS_REZI`) puta računatog vremena, jer je to stajanje upisano kao vožnja. Računato vreme je zbir km / brzina po deonicama + `DODATAK_POLAZAK_STAJANJE_MIN`; ne sadrži ukrštanja i čekanja, pa ne zamenjuje istoriju, ali se uzima kad je duže od nje (težak voz). Gde istorije nema: voz po brzini iz istorije te pruge, reži po računatom vremenu × koeficijent pruge (bar 10 vožnji) ili mreže. Izvor i računato vreme su u oblačiću. Keš je `tmpPlanVremeVoznje2`, jednom dnevno; `tmpPlanVremeVoznje` čita samo verzija pre dorade. Vreme ubrzanja i kočenja između deonica se ne računa.

**Trase.** Lanac trasa sa najmanje kilometara bez trase. Uzastopni delovi istog voza bez trase su jedan ad hoc zahtev.

**Prevoz lokomotive u vozu.** Zamenjuje reži vožnju kad voz ide istim putem i masa, dužina i osovinsko opterećenje dozvoljavaju. Lokomotiva sme da sačeka voz dok je ušteda veća od cene kašnjenja (najviše 6 h).

**Osoblje.** Posada se bira za ceo niz zadataka jedne lokomotive, a ne za svaki posebno. Redosled: (1) redovni iz najbliže OJ; (2) dežurni i na poziv do 20, 50, 100 km; (3) redovni do 20, 50, 100 km; (4) NEDOSTAJE sa razlogom. Mašinovođa mora da zna seriju i svaku deonicu.

- Redovni se smenjuje samo na kraju turnusa; dežurni i na poziv u bilo koje vreme (najviše `MAX_RAD_POZIV_H`).
- Smena je samo u stanici (`VrstaMesta = 'stanica'`) i traje `PRIMOPREDAJA_MIN`. Vožnja se tada u planu deli na dva zadatka.
- Posao koji prelazi kraj smene manje od `PRODUZENJE_SMENE_MAX_MIN` završava ista posada; u tekstu piše „produžena smena N min“.
- Voz sme da sačeka posadu (usred puta najviše `SMENA_CEKANJE_MAX_MIN`).
- Preračun i svaka ručna izmena prvo spoje vožnju podeljenu zbog posade, pa je dele ponovo.

**Nezavisna provera.** `TmpProvera` posle svakog računa ponovo proverava stroga pravila, bez koda algoritma. Kršenje je u „Problemi“.

**Ponovljivost.** Isti ulaz daje isti plan. Pretraga se zaustavlja po broju pokušaja (oko 40 s), a ne po satu. Izuzetak je računar na kome račun udari u granicu `RACUN_MAX_S`: tada se vraća najbolje rešenje do tada.

## 4. Tabele (`planiranje`)

| Tabela | Sadržaj |
|---|---|
| `tmpPlan` | verzija: period, status, ko i kada, mere, `RowVer` |
| `tmpPlanLokomotiva` | početna pozicija i napomena lokomotive u verziji |
| `tmpPlanZadatak`, `tmpPlanZadatakTrasa`, `tmpPlanZadatakLok`, `tmpPlanZadatakJob` | taskovi, delovi puta po trasama, lokomotive i poslovi na tasku |
| `tmpPlanOsoblje` | mesta: osoba ili NEDOSTAJE sa razlogom, OJ, udaljenost, korak |
| `tmpPlanProblem` | neisplanirano, kršenja, upozorenja |
| `tmpPlanLokPozicija` | ručne pozicije lokomotiva |
| `tmpPlanIzuzetak` | uklonjeni taskovi i izostavljeni poslovi |
| `tmpPlanVremeVoznje2` | izračunata trajanja i koeficijenti (keš, OP_951) |
| `tmpPlanVremeVoznje` | keš verzije pre dorade v2; ostaje dok je neko koristi |
| `tmpPlanNazivStanice` | ispravljeni oblici naziva u tekstu |
| `tmpPlanParametar` | parametri |
| `tmpPlanDogadjaj` | istorija: ko je šta i kada menjao |

## 5. Parametri (`tmpPlanParametar`)

Kolona `Izvor`: `KORISNIK` je zadao korisnik, `PROMPT` je početna vrednost iz zahteva, `CLAUDE` je izabrana pri izradi i treba je potvrditi. Promena važi od sledećeg „Napravi plan“ ili „Preračunaj“.

| Parametar | Vrednost | Izvor |
|---|---|---|
| `PERIOD_DANA`, `HORIZONT_H`, `PAUZA_MIN` | 15 dana, 24 h, 30 min | KORISNIK |
| `KRUG_1_KM`, `KRUG_2_KM`, `KRUG_3_KM` | 20, 50, 100 km | KORISNIK |
| `BROJ_PREVOZA`, `RUCNA_POZICIJA_H` | 10, 24 h | KORISNIK |
| `RACUN_MAX_S`, `MAX_REZI_KM_PO_POSLU` | 60 s, 250 km | PROMPT |
| `BRZINA_TABLICE_BEZ_VMAX_KMH`, `GPS_STANICA_KM` | 30 km/h, 2 km | PROMPT |
| `FAKTOR_DVE_LOK` | 0,9 | PROMPT |
| `ZADRZAVANJE_H` | 24 h; od dorade v2 se ne koristi | PROMPT |
| `EKSTREM_PCT`, `MIN_PREVOZA` | 40 %, 3 | PROMPT |
| `BRZINA_VOZ_KMH`, `BRZINA_REZI_KMH` | 40, 50 km/h | PROMPT |
| `MAX_CEKANJE_H`, `USPON_BEZ_PODATKA_PROMIL`, `MIN_DEO_PUTA_KM` | 6 h, 5 ‰, 30 km | CLAUDE |
| `MANEVRA_MIN`, `MANEVRA_KRUG_KM`, `RASPREMA_OD_H` | 120 min, 30 km, 4 h | CLAUDE |
| `BRZINA_PUTA_OSOBLJA_KMH`, `MAX_RAD_POZIV_H` | 50 km/h, 12 h | CLAUDE |
| `TEZINA_REZI`, `TEZINA_KASNJENJE`, `TEZINA_STAJANJE` | 1 po km, 3 po h, 0,2 po h i danu stajanja | CLAUDE |
| `TEZINA_NEPREVEZEN`, `TEZINA_BEZ_MASINOVODJE` | 1000, 120 | CLAUDE |
| `PRODUZENJE_SMENE_MAX_MIN`, `SMENA_CEKANJE_MAX_MIN` | 60, 120 min | `PRODUZENJE…` KORISNIK, drugi PROMPT |
| `PRIPREMA_NA_POCETKU_MIN`, `SPREMNOST_BEZ_ETD_MIN`, `DODATAK_POLAZAK_STAJANJE_MIN` | 60, 90, 5 min | PROMPT |
| `VMAX_TERETNOG_VOZA_KMH`, `MIN_BRZINA_UPOZORENJE_KMH` | 100, 25 km/h | PROMPT |
| `MAX_ODNOS_VOZ`, `MAX_ODNOS_REZI`, `OBILAZAK_UMESTO_REZI_KM` | 3, 2,5, 30 km | PROMPT |
| `PRIMOPREDAJA_MIN` | 10 min | CLAUDE |
| `TEZINA_SAT_BEZ_MASINOVODJE`, `TEZINA_PRELAZ_SMENE`, `TEZINA_SAT_VOZNJE` | 30 po h, 20, 1 po h | CLAUDE |

## 6. Održavanje

- Nova kolona ili parametar: nova OP skripta samo sa dodavanjem (IF NOT EXISTS), jer deo korisnika može da radi sa starijom verzijom, i `TmpPlanRepo`.
- `SqlBulkCopy` uvek sa `CheckConstraints`, jer servisni i korisnički nalozi nemaju ALTER.
- Boje lokomotiva su u `BojeLokomotiva`; crvena se ne dodaje, jer znači „nedostaje trasa“.
- „Otvori u CIM poslovima“ poziva privatnu metodu `frmTmpJobs.OtvoriPosao(int)`; ako se preimenuje, forma ispisuje da se posao potraži u pretrazi.
- Mapa traži internet (Leaflet i OpenStreetMap), kao i postojeća mapa.
