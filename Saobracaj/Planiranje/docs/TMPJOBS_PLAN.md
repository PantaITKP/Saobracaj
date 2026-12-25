# tmpJOBS – operativni plan iz poslova agenta

Forma **tmpJOBS** (`frmTmpJobsPlan`, Transport → Planiranje, pored JOBS) od poslova koje je agent upisao u `planiranje.tmpJobs` pravi predlog plana za narednih 24 h: šta vozi koja lokomotiva, kojom trasom, kada i sa kim. Plan je samo predlog: ne pravi radni nalog, najavu, task ni smenu i ništa ne šalje. Čuva se u tabelama `planiranje.tmpPlan...`; tabele agenta, `OP_*` i `dbo` se samo čitaju (izuzetak je `OP_LokomotivaGps`, koju postojeći `GpsBaza` osvežava pri čitanju GPS-a, kao i na ostalim formama).

Napravljeno po zahtevu iz decembra 2026. (faze 1–9). Pravo pristupa je isto kao za „CIM poslovi (test)“ (`frmTmpJobs`).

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

Ručna izmena koja krši pravilo se prikazuje, a ne odbija. Odbija se samo ista osoba na dva mesta; ista lokomotiva ne može na dva mesta jer se vreme pomera, uz poruku.

## 2. Kod

| Deo | Fajlovi |
|---|---|
| Račun, bez baze i ekrana | `Planiranje/TmpPlan/`: `TmpPlaner` (ulazna tačka), `TmpPoslovi` (redosled spiska), `TmpMreza` (rute, zatvori, trase), `TmpVucnaMoc`, `TmpTrajanja`, `TmpAlgoritam`, `TmpDopuna` (vremena, manevra, stajanja), `TmpOsoblje`, `TmpProvera` (nezavisna provera), `TmpTekst` i `TmpGenitiv`, `TmpIzmene` |
| Baza | `Planiranje/Podaci/TmpPlanUlazRepo.cs` (čitanje), `TmpPlanRepo.cs` (plan) |
| Forma | `Planiranje/Forme/frmTmpJobsPlan*.cs`, `PregledTekstaPlana.cs`, `DijalogTmpZadatak.cs`, `DijalogStanica.cs`; `Planiranje/Kontrole/KontrolaMapePlana.cs` |
| SQL | `Planiranje/SQL/OP_950_tmpPlan.sql` (može da se pusti više puta; prvo proba, pa COMMIT) |
| Testovi | `Saobracaj.Planiranje.Tests` (bez baze) |

## 3. Kako algoritam radi

**Prevozi.** Grupa 1 je Stanica1 → Stanica2, grupa 2 Stanica2 → Stanica3, tranzit Stanica1 → Stanica3. Pripojeni poslovi, stanje `CEKA` i vremena starija od perioda ne ulaze. Grupa 2 čeka dolazak grupe 1 i ETD; bez ETD-a kola stoje `ZADRZAVANJE_H`. Prevoz bez stanice, mase ili broja kola se ne planira i dobija razlog.

**Početna pozicija.** Ručna stanica, pa poslednji GPS, pa šifarnik uz upozorenje. Dalje od 2 km od stanice lokomotiva prvo ide reži do najbliže.

**Izbor posla.** Prvo posao iz stanice u kojoj je lokomotiva, bez obzira na prioritete. Reži vožnja dolazi u obzir tek kad takvog nema, i to do najbliže stanice sa izvodljivim poslom (najviše 250 km). Zatim tri uporedna lanca sa fiksnim semenom menjaju prioritete i zadržavaju bolje rešenje po težinama iz parametara. Isto pravilo o stanici važi i tada.

**Masa.** Najmanja dozvoljena masa po deonicama rute, za merodavni uspon u smeru vožnje i Vmax deonice. Pretežak voz: jača lokomotiva, pa dve, pa deljenje (najviše 6 delova, po stvarnim kolima iz teretnice). Osovinsko opterećenje važi i za lokomotivu koja se prevozi.

**Trajanje.** Prosek poslednjih 10 ispravnih prevoza bez ekstrema, u pet nivoa: ista trasa i par stanica; isti par; zbir deonica; brzina na pruzi; brzina iz parametara. Nivo i broj uzoraka su u oblačiću. Keš je `tmpPlanVremeVoznje`, jednom dnevno.

**Trase.** Lanac trasa sa najmanje kilometara bez trase. Uzastopni delovi istog voza bez trase su jedan ad hoc zahtev.

**Prevoz lokomotive u vozu.** Zamenjuje reži vožnju kad voz ide istim putem i masa, dužina i osovinsko opterećenje dozvoljavaju. Lokomotiva sme da sačeka voz dok je ušteda veća od cene kašnjenja (najviše 6 h).

**Osoblje.** (1) redovni iz najbliže OJ; (2) dežurni i na poziv do 20, 50, 100 km; (3) redovni do 20, 50, 100 km; (4) NEDOSTAJE sa razlogom. Mašinovođa mora da zna seriju i svaku deonicu. Smena dežurnog i radnika na poziv traje najviše `MAX_RAD_POZIV_H` od njegovog najranijeg zadatka. Kad smena ističe na putu, planira se smena posade sa vremenom i stanicom.

**Nezavisna provera.** `TmpProvera` posle svakog računa ponovo proverava stroga pravila, bez koda algoritma. Kršenje je u „Problemi“.

**Ponovljivost.** Isti ulaz daje isti plan. Izuzetak je sporiji računar na kome račun udari u granicu od 60 s: tada se vraća najbolje rešenje do tada.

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
| `tmpPlanVremeVoznje` | izračunata trajanja (keš) |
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
| `FAKTOR_DVE_LOK`, `ZADRZAVANJE_H` | 0,9, 24 h | PROMPT |
| `EKSTREM_PCT`, `MIN_PREVOZA` | 40 %, 3 | PROMPT |
| `BRZINA_VOZ_KMH`, `BRZINA_REZI_KMH` | 40, 50 km/h | PROMPT |
| `MAX_CEKANJE_H`, `USPON_BEZ_PODATKA_PROMIL`, `MIN_DEO_PUTA_KM` | 6 h, 5 ‰, 30 km | CLAUDE |
| `MANEVRA_MIN`, `MANEVRA_KRUG_KM`, `RASPREMA_OD_H` | 120 min, 30 km, 4 h | CLAUDE |
| `BRZINA_PUTA_OSOBLJA_KMH`, `MAX_RAD_POZIV_H` | 50 km/h, 12 h | CLAUDE |
| `TEZINA_REZI`, `TEZINA_KASNJENJE`, `TEZINA_STAJANJE` | 1 po km, 3 po h, 0,2 po h i danu stajanja | CLAUDE |
| `TEZINA_NEPREVEZEN`, `TEZINA_BEZ_MASINOVODJE` | 1000, 120 | CLAUDE |

## 6. Održavanje

- Nova kolona ili parametar: dopuniti `OP_950_tmpPlan.sql` (IF NOT EXISTS) i `TmpPlanRepo`.
- `SqlBulkCopy` uvek sa `CheckConstraints`, jer servisni i korisnički nalozi nemaju ALTER.
- Boje lokomotiva su u `BojeLokomotiva`; crvena se ne dodaje, jer znači „nedostaje trasa“.
- „Otvori u CIM poslovima“ poziva privatnu metodu `frmTmpJobs.OtvoriPosao(int)`; ako se preimenuje, forma ispisuje da se posao potraži u pretrazi.
- Mapa traži internet (Leaflet i OpenStreetMap), kao i postojeća mapa.
