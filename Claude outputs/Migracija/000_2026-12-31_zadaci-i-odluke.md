# 000 – Migracija Najave → JOBS: zadaci i odluke

Datum: 31.12.2026. Ovo je polazni fajl za VS Code. Detalji su u 001, 002 i 003 (isti folder).

## Kako koristiti

1. Upišite odluku u kolonu „Odluka“ (dovoljno „da“ ako prihvatate predlog).
2. Pustite VS Code: „Pročitaj `Claude outputs\Migracija\000_…md` i radi zadatke redom.“

**Pravilo za izradu:** zadatak koji zavisi od prazne odluke se preskače i prijavljuje. Predlog nije odluka.

## A. Odluke (korisnik, 31.12.2026)

| # | Tema | Odluka | Zadatak |
|---|---|---|---|
| O1 | Pošiljalac i Primalac na JOBS-u | **Ne upisuju se za sada.** Nema novih kolona ni polja; na štampi i mejlu ti redovi ostaju prazni. | 5, 6 |
| O2 | Broj voza i vremena | **OK:** voz iz trase pravca, prijem = najraniji `ATD`, predaja = najkasniji `ETA` | 4, 5, 6 |
| O3 | Prevozni put | **OK:** nazivi stanica pravca | 5, 6 |
| O4 | Prevoznik na međustanici | **Nema ga.** „Preuzima od“ samo na prijemu pravca 1, „Predaje operateru“ samo na predaji poslednjeg pravca, na Stanici 2 prazno. | 5 |
| O5 | Mejl po pravcu | **Da**, isti izbor kao kod štampe | 6 |
| O6 | Lista prevoznika | **Ne dodaje se** na JOBS, jer je tamo sada nema | 2 otpada |
| O7 | Predati poslovi | **Ostaviti kako je na JOBS-u** | 3 |
| O8 | Računanje kašnjenja | **Kao do sada** | 4 |
| O9 | Stari dijalozi (Dokumenta prijem, Prevoznici) | **Samo za čitanje:** nema novog unosa ni čuvanja | 7 |
| O10 | Dokumenta iz radnog naloga i evidencije rada | nije odgovoreno, ne menja se | – |
| O11 | „Prebaci u najavu“ (`frmTmpJobs`) | **Prebacuje u JOBS** | 8 |
| O12 | Teretnica | **Radi se iz JOBS-a** | 8, 9 |
| O13 | Kako agent zna da je posao prebačen u JOBS | **B**: kolona `OpJobsID`, a broj JOBS-a se upisuje i u `NajavaID1/2`; agent se ne menja | 8 |

## B. Urađeno

| Šta | Stanje |
|---|---|
| Najave: isključeni „Novi“, „Obriši“, „Sačuvaj“, dodatne usluge i deljenje voza | u kodu; build prolazi; commit 604e446 (push); nije probano |
| 0: NuGet restore (KpKlijent) i build Debug x86 u privremeni folder | build prolazi, 0 grešaka; provera dugmadi u aplikaciji čeka korisnika |
| 7: `frmDokumentaNajava` i `frmNajavaPrevoznik` samo za čitanje | u kodu; lista prevoznika se sada puni pri otvaranju (ranije tek posle čuvanja) |
| 3: „Filtriraj po platiocu“, „Poništi filtere“ briše i njega, „LOG svih“ (100) | u kodu (`frmOPJobs.Izvestaji.cs`) |
| 4: „Excel kašnjenja“ (`JobsIzvestajRepo.Kasnjenja`, Interop kao stari) | u kodu; status 3 od promene u `OP_JobsLog`, inače `NajavaLog` prenete najave, inače `Kreirano` |
| 5: „Štampaj“ po pravcu (`Jobs.rdlc`, `JobsPrim.rdlc`, ugrađeni) | u kodu |
| 6: „Pošalji email“ po pravcu (`frmOPJobsMail`), upis u `OP_JobsLog` (MAIL) | u kodu; SMTP iz `frmSendEmailWithAttacment.PosaljiKaoDispecer` |
| 3–7: commit | 604e446 (push); proba u aplikaciji čeka korisnika |
| 8 i 9 (005): „Prebaci u JOBS“ i „Prebaci u teretnicu“ | u kodu (31.12.); build prolazi; 10 novih testova (`JobsIzTmpTests`) i `NajavaIzTmpTests` prolaze; proba na `Perftech_Test` sa ROLLBACK prošla, ali bez dbo procedura teretnice (vidi napomenu ispod); skripta `OP_090_CimUJobs.sql` puštena 31.12. na Test i radnoj (provereno 02.01.); nije probano u aplikaciji, nije commit-ovano |
| 11 (006): kartice na modulu „Priprema“ | u kodu (31.12.); build prolazi; nije probano u aplikaciji, nije commit-ovano |
| 12 (007): CIM dopuna postojećeg JOBS-a | u kodu (01.01.2027); build prolazi; `JobsIzTmpTests` (11) i `NajavaIzTmpTests` prolaze; proba na `Perftech_Test` sa ROLLBACK prošla (povratni posao na pravac 2 bez novog JOBS-a, pravac 1 isti; dopuna pravca 1 menja bruto, LOG ima stare vrednosti; „Napravi nov“ kao ranije; obe grupe na isti pravac odbijene), bez upisa teretnica; nije probano u aplikaciji, nije commit-ovano. Stara automatska dopuna istog CIM posla (i „dolazak ispred odlaska“) zamenjena izborom pravca |

### Zadaci 8, 9 i 11: šta je urađeno (31.12.2026)

- **SQL `OP_090_CimUJobs.sql`** (pušta korisnik): kolona `planiranje.tmpJobs.OpJobsID` i procedura `planiranje.OP_SelectTeretnicaJobs` (iste kolone kao `dbo.SelectTeretnica`, „Dokument“ = broj JOBS-a, NHM iz JOBS-a po pravcu). Bez skripte dugme javlja da skripta nedostaje, a štampa radi kao ranije.
- **CIM poslovi:** dugme „Prebaci u JOBS“ (isto pravo kao ranije). Jedan posao = jedan JOBS sa jednim ili dva pravca, teretnice sa brojem JOBS-a, dokumenta (putanja) u `OP_JobsDokument`, red „CIM“ u `OP_JobsLog`, sve u jednoj transakciji. Drugi pravac kasnije dopunjuje isti JOBS. Posao koji je već u najavi se ne prebacuje (nudi otvaranje najave). Za prebačen posao: „prebačeno u JOBS N“ i dugme „Otvori JOBS N“.
- **CIM teretnica:** dugme „Prebaci u teretnicu“. Posao već u JOBS-u: samo ta teretnica. Inače pita da se prebaci i posao (pravac te teretnice).
- **Štampa teretnice** (`frmTeretnica`, svih 5 obrazaca): teretnica sa brojem JOBS-a ide novom procedurom, ostale starom.
- **Kartice na „Pripremi“:** CIM poslovi (za prebacivanje / sa greškom), CIM teretnice (za prebacivanje / upisane danas), CIM NT (sa razlikama / primljene ili izmenjene danas). Broj i forma otvorena sa kartice koriste isti uslov.

**Napomena o probi:** na `Perftech_Test` procedure `dbo.InsertTeretnica` (i druge dbo procedure) upisuju u `[Perftech_Beograd]`. Prva proba je zato u istoj transakciji upisala teretnicu u radnu bazu i odmah je poništila (ROLLBACK, provereno: radna baza netaknuta). Upis teretnice zato nije proban uživo; JOBS, veza, dokumenta, LOG, duplikat, dopuna drugim pravcem, greška u teretnici i štampa jesu.

**Šta ne vidi JOBS teretnice (spoj na `dbo.Najava` ili najavu radnog naloga):** pogled `dbo.AnalizaTrasa` (u aplikaciji se ne koristi), `PrekopirajTerPoNajaviSL1` i `PrekopirajTerPoNajavamaSL2` (kopiranje teretnice po radnom nalogu: najava se traži u `RadniNalogVezaNajave`, pa JOBS teretnica nije nađena; SL2 se poziva iz `frmRadniNalogTraseLok`).

### Odluka O13 za zadatak 8 (izabrano: B) (31.12.2026)

**O13 – kako agent zna da je posao prebačen u JOBS.** `tmpJobs.NajavaID1/2` čita ~15 mesta u agentu (`UpisUBazu`, `PosaoIzNajave`, `ParoviPoslova`, `UpisIdentitet`, `SpajanjeDelova`, `UpisVoza`, `NajaveZbirom`, `NtVezaPosla`) kao „posao je u najavi, ne spajati, ne pripajati, ne menjati stanice“, plus `TmpNajavaRepo`, `TmpJobsUpiti`, `NajavaIzTmp*` u aplikaciji i testovi. Nova kolona bez izmene agenta znači da agent posao prebačen u JOBS tretira kao neprebačen.

| Predlog | Šta | Posledica |
|---|---|---|
| A | nova kolona `tmpJobs.OpJobsID` (SQL), agent svuda gde proverava `NajavaID1/2` proverava i nju | izmena agenta = nova verzija po proceduri iz CLAUDE.md (testovi, zlatni skup, postavljanje) |
| B | nova kolona `OpJobsID` za vezu, a u `NajavaID1/2` se upisuje i broj JOBS-a (> 999999, ne sudara se sa najavama) | agent se ne menja; „Otvori najavu“ na `frmTmpJobs` i NT veza po broju najave ne nalaze ništa za taj posao |

**Zadatak 9, provera:** `frmTeretnica` u kodu ne čita `dbo.Najava` za `IDNajave` (samo upisuje broj). Procedure `InsertTeretnicaStavke`, `SelectTeretnica` i izveštaji K-200/KOL-65 su u bazi, ne u repou – nisu proverene.

## C. Zadaci, redom

| # | Zadatak | Stanje | Detalji | Gotovo kada |
|---|---|---|---|---|
| 0 | NuGet paketi, build, provera dugmadi na Najavama | **u kodu** (604e446), čeka probu dugmadi | 001 | build prolazi, dugmad siva |
| 1 | Proba „Dokumentacija“ na JOBS-u | **čeka probu korisnika** | 002 | dodavanje, otvaranje i brisanje rade |
| 7 | Stari dijalozi samo za čitanje | **u kodu** (604e446), čeka probu | ispod | pregled radi; dodavanje, čuvanje i brisanje ne |
| 3 | „Filtriraj po platiocu“, LOG svih poslova, „Svi JOBS“ | **u kodu** (604e446), čeka probu | 003, faza A | radi nad JOBS podacima |
| 5 | Štampa po pravcu | **u kodu** (604e446), čeka probu | 003, faza C | pravac 2 nema podatke pravca 1 |
| 2 | Prevoznici na JOBS-u | **otpada** (O6) | – | – |
| 4 | Excel kašnjenja | **u kodu** (604e446), čeka probu | 003, faza B | tri posla se slažu sa ručnim računom |
| 6 | Email po pravcu | **u kodu** (604e446), čeka probni mejl | 003, faza D | probni mejl na test adresu |
| 8 | CIM poslovi: „Prebaci u JOBS“ | **u kodu**, OP_090 puštena (31.12., Test i radna), čeka probu | 005 | nastaje jedan JOBS, bez nove najave |
| 9 | Teretnica iz JOBS-a i „Prebaci u teretnicu“ na CIM teretnici | **u kodu**; dugme „Teretnica“ na JOBS-u dodato u 008 | 005 i ispod | teretnica nosi broj JOBS-a i štampa se |
| 10 | Stavka ponude na JOBS-u iz ERP ponuda | **u kodu** (36fea3c), OP_089 puštena, čeka probu | 004 | izabrana stavka ostaje posle ponovnog otvaranja |
| 11 | Kartice na modulu „Priprema“ | **u kodu** | 006 | tri kartice, brojevi se slažu sa formama |
| 12 | CIM: dopuna postojećeg JOBS-a, izbor pravca | **u kodu** (01.01.), commitovano, čeka probu | 007 | povratak ide na pravac 2 bez novog JOBS-a |
| 13 | Teretnice po broju JOBS-a i najave | **u kodu**, OP_091 puštena, čeka probu mešovite štampe | 008 | stara teretnica se nalazi po broju najave |

### Zadatak 7: stari dijalozi samo za čitanje

- `frmDokumentaNajava`: isključiti novi, sačuvaj, brisanje i sva dugmad koja biraju, kopiraju ili upisuju fajl (i po vrsti dokumenta, koja se uključuju u konstruktoru prema tipu prevoza). Pregled i otvaranje postojećih ostaju.
- `frmNajavaPrevoznik`: isključiti novi, sačuvaj i brisanje; lista ostaje.
- Brisanje je uključeno u „samo za čitanje“.

### Zadatak 8: „Prebaci u JOBS“

Po odluci O13 (B):
- SQL skripta: nova kolona `planiranje.tmpJobs.OpJobsID int NULL` (pušta korisnik). Broj skripte: prvi slobodan posle skripti iz zadatka 10.
- Isti broj JOBS-a upisati u `NajavaID1`, a kod dva pravca i u `NajavaID2`. Pre izrade proveriti da li neki deo agenta ili aplikacije traži da ta dva broja budu različita; ako traži, javiti korisniku.
- Agent se ne menja.
- Poznata posledica: „Otvori najavu“ na `frmTmpJobs` i NT veza po broju najave ne nalaze ništa za posao sa `OpJobsID`. Na `frmTmpJobs` za takav red prikazati da je prebačen u JOBS, umesto otvaranja najave.

Sada: `NajavaIzTmpUpis` upisuje `dbo.Najava` (po jednu za svaki pravac) i vezu `tmpJobs.NajavaID1/2`.

Treba:

- Jedan posao agenta → jedan red `planiranje.OP_Jobs` sa oba pravca, preko `JobsRepo.Sacuvaj`. Nova najava se ne pravi.
- Bez Stanice 1 i Stanice 3 nema prebacivanja, uz poruku.
- Nova veza `tmpJobs` → `OP_Jobs` (nova kolona, SQL skripta) da isti posao ne ode dva puta. Pre izrade popisati sva mesta koja čitaju `NajavaID1/2` (agent, plan, poređenje) i predložiti korisniku šta sa njima.
- Posao koji već ima `NajavaID1/2` ne prebacivati ponovo bez upozorenja.
- Dokumenta posla (`tmpDokument.PutanjaFajla`) upisati u `OP_JobsDokument`.
- Pošiljalac i Primalac se ne prenose (O1).

### Zadatak 9: teretnica iz JOBS-a

- Na `frmOPJobs` dugme „Teretnica“: otvara postojeće teretnice posla ili pravi novu, po pravcu.
- Veza kao do sada: `dbo.TeretnicaStavke.IDNajave` = ID JOBS posla. Upis postojećim procedurama (`InsertTeretnica`, `InsertTeretnicaStavka`), bez izmene `dbo` šeme.
- JOBS brojevi (sada od 270001) su iznad brojeva najava (najveća 261901), pa se ne preklapaju.
- Proveriti pre izrade: da li `frmTeretnica` i izveštaji traže red u `dbo.Najava` za `IDNajave`. Ako traže, javiti korisniku.
- Predlog (nije odluka): ako posao potiče od agenta, teretnicu popuniti iz `planiranje.tmpTeretnica`, koristeći `NajavaIzTmpTeretnicaUpis`.
- Zadatak 8 sam ne pravi teretnicu.

## D. Pravila za ceo posao

- `dbo` tabele se iz JOBS-a samo čitaju, osim upisa teretnice u zadatku 9.
- SQL skripte na bazi pokreće korisnik.
- Build `Debug`, `x86`, u privremeni folder, ne u `bin`.
- Commit tek po odobrenju korisnika.
- Probni mejl ide samo na test adresu.
- Ne prenositi grešku starog mejla: red „PREVOZNIK“ ispisuje primaoca.
