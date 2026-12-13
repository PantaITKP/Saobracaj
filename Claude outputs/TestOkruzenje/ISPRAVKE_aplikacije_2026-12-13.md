# Ispravke aplikacije po zbirnom izveštaju (13.12.2026)

**Grana:** `ispravke-test-okruzenje` (od `master`). Izmene nisu commit-ovane ni push-ovane. Build (Debug x64) prolazi.

## Šta je urađeno

| # | Greška iz izveštaja | Ispravka | Fajlovi |
|---|---|---|---|
| 1 | Ponuda računa km EL lokomotive po svim prugama | **Pravilo D:** km i vreme dolaska EL lokomotive se računaju samo po elektrificiranim deonicama (isto kao rezi vožnja). | `Pravila\PonudaLokomotivaTaska.cs`, `Pravila\ProverePosla.cs` (graf `GrafElektro`) |
| 2 | EL lokomotiva se šalje van mreže | EL lokomotiva do koje nema puta pod mrežom ponuda prikazuje kao „Nedostupna: nema puta pod kontaktnom mrežom“ i ne bira se. | `Pravila\PonudaLokomotivaTaska.cs` |
| 1+ | (pravilo F) | **Lanac lokomotiva:** test okruženje pravi plan za sve taskove odjednom, tako da lokomotiva nastavlja tamo gde je završila prethodni posao. Plan se primenjuje redom polazaka. Ako planirana lokomotiva u tom trenutku nije slobodna, bira se po pravilu D i to se upisuje u izveštaj. Dizel sme na EL rutu samo kad nema druge. | `Pravila\LanacLokomotiva.cs`, `Pravila\Madjarski.cs`, `Podaci\TestOkruzenje.cs` |
| 3 | Radna mesta se ne pomeraju sa ETD | Kad se task pomeri automatski (niz pravca, dolazak rezi vožnje, pomeranje rezi vožnje), automatska radna mesta (Izvor AUTO) i predlozi radnika (PREDLOZEN) prate task. Račun je isti kao u dijalogu Radna mesta. Ručna mesta i poslati zadaci se ne diraju, ali se navode u događaju taska. | `Podaci\TaskRepo.cs` (`PratiRadnaMesta`) |
| 4 | Isti čovek na dva voza u isto vreme | Tačka 3 (tačna vremena) plus raspored po smenama (tačka 5). Smene se po konstrukciji ne preklapaju, osim vozovođe i pregledača na istom čvoru (pravilo 8.18 i tvoja odluka). | (isto) |
| 5 | Mesta se popunjavaju jedno po jedno | **Prvo smene, pa raspored** (korak 6 „Test: izbor najava“), detalji ispod. | `Pravila\SmeneOsoblja.cs`, `Podaci\TestOkruzenje.cs`, `Pravila\PonudaOsoblja.cs` |
| 6 | GPS se ne čuva u bazi | Svako čitanje GPS-a upisuje poslednju poziciju u `planiranje.OP_LokomotivaGps`. Kad servis ne odgovara, vraćaju se sačuvane pozicije. Vozilo bez zapisa u servisu dobija sačuvanu poziciju. Ponuda tada piše „GPS, poslednja poznata dd.MM. HH:mm“. | `Podaci\GpsBaza.cs`, `Podaci\GpsLokomotive.cs` |

## Raspored po smenama (tačka 5)

**Struke:** mašinovođa (i rezi vožnje), pomoćnik, vozovođa, pregledač i manevrista. Mašinovođa dodatne lokomotive, mašinovođa na manevri i „ostali“ biraju se kao do sada, mesto po mesto.

**Smene:**
- Vozovođa i pregledač na istom čvoru (stanice do 15 km, pravilo 8.18) rade više vozova istovremeno.
- Mesta se nižu u smene: najmanje smena, pohlepno, pa pretraga sa vraćanjem u okviru budžeta.
- Stanična mesta do kojih niko ne stiže idu u posebne smene.

**Raspored:**
- Svi ljudi i sve smene se raspoređuju odjednom, mađarskim algoritmom.
- Bira se najmanji put od polazne (matične) stanice i nazad.
- Ljudi sa više kvalifikacija ostaju za kraj.
- Mašinovođa mora da zna serije lokomotiva i pruge svih vozova smene.
- Smena bez čoveka ide u izveštaj kao „Nedostaje …“ sa razlogom.

**Parametri (OP_Parametri, menjaju se bez programa):**

| Ključ | Vrednost | Šta je |
|---|---|---|
| SMENA_MAX_H | 12 | najduža smena (ostale struke) |
| SMENA_MAX_H_MASINOVODJA | 13 | tvoja odluka |
| SMENA_MAX_H_PREGLEDAC | 13 | tvoja odluka |
| MAX_PUT_DO_SMENE_MIN | 180 | najduži put od matične do početka smene |
| STALNI_PREGLEDAC | stanica 277 → 427 | pregledač radi svaki voz na svom čvoru (Prijepolje) |

**„Samo pregled“** je oznaka radnika u `OP_OsobljePlan.SamoPregled`, kao „Samo domicilna“, a ne parametar. Postavljena je za 140, 215, 231 i 398.
- Indeks parametara dozvoljava samo jedan red po ključu i datumu, pa spisak radnika ne može biti parametar.
- Na formi osoblja oznaka se još ne vidi. Menja se SQL-om.

## SQL skripta `OP_075_Ispravke_TestOkruzenja.sql` (pustiti pre testa)

1. Tabela `planiranje.OP_LokomotivaGps`.
2. Indeks `UX_OP_Zadatak_Aktivan`: (posao, **task**, uloga, radnik) umesto (posao, uloga, radnik).
   - Bez ove promene isti vozovođa ne može na dva dela istog voza, niti mašinovođa na rezi vožnju i na voz istog posla.
   - Zadaci bez taska ostaju jedinstveni kao do sada.
3. Parametri iz tabele iznad (Izvor = `OP_075`).
4. **Jedan manevrista po vrsti taska:** drugi red MANEVRISTA (bez napomene „Rukovalac manevre“) dobija Aktivno = 0. Kopija pre izmene je u `planiranje.bkp_OP075_TaskVrstaOsoblje`.

Pokretanje: najpre proba (`#Cfg` = 0, ROLLBACK), pa upis sa `-Potvrdi`. Poništavanje je opisano u zaglavlju skripte.

**Prvo puštanje (13.12. 20:56)** je palo na indeksu parametara (SAMO_PREGLED).
- Tabela, indeks i parametri su vraćeni.
- Korak 4 (jedan manevrista) se ipak upisao, jer SSMS posle greške nastavlja bez transakcije. Rezervna kopija `bkp_OP075_TaskVrstaOsoblje` je ispravna: 11 redova, svi bili aktivni.
- Skripta sada posle greške ne izvršava ništa dalje (`SET NOEXEC ON`).

## Kako proveriti

1. Pustiti `OP_075` (proba, pa upis).
2. „Test: obriši JOBS i taskove“, pa „Test: izbor najava“ sa istih 11 najava.
3. U izveštaju proveriti tri stvari:
   - **LOKOMOTIVE:** red „Plan lanca (pravilo F): … rezi vožnji N (… km)“ i kod svakog taska „lanac: …“ ili „pravilo D“;
   - **RADNICI:** smene po struci, sa „pokriveno / nedostaje“;
   - **Nepopunjena mesta po razlogu.**
4. Očekivanje po proračunu (11.12.): oko 20 rezi vožnji i oko 1.800 km; osoblja fali oko 16 smena (Brasina, Dimitrovgrad, Prijepolje, Niš/Stalać/Kraljevo). Brojevi mogu malo da odstupaju, jer aplikacija proverava i znanje pruga i serija, što proračun nije radio.

## Napomene

- GPS servis već traži poziciju do 90 dana unazad. Sedam lokomotiva bez pozicije (16, 18, 26, 27, 32, 33, 35) nema nijedan zapis u tom periodu, pa ih čuvanje u bazi ne rešava. Za njih treba uneti „Trenutnu stanicu“ (pravilo 8.19).
- `GpsLokomotive.cs` već od ranije sadrži tajnu za GPS servis (client_secret) zapisanu u kodu. Po pravilu repoa (tajne samo DPAPI) to treba preseliti. Ovom izmenom to nije menjano.
