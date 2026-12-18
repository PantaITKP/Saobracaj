# 015 – Saobracaj: jedna logika odluke (procedure), zaključavanje odobrenih dana, redosled zahteva

Datum: 18.12.2026.
Status: **urađeno** (18.12.2026, Claude Code) – procedure i zaključavanje u bazi (OP_080 COMMIT 20:20), Saobracaj na procedurama, ugovor `Mobile/UGOVOR_odluke.md`; odgovori na otvorena pitanja (18.12. uveče) i tačka 4 urađeni
Repo: **Saobracaj**, folder `C:\Users\Stefan\source\repos\Saobracaj_mobile`, grana `mobile`.
Par sa: **kPrevozKP 015** (odobravanje na telefonu i webu poziva procedure iz ovog zadatka). **Ti radiš prvi**: kPrevozKP čeka tvoj ugovor.

> **Jezik:** srpski (latinica).

---

## Početak u novom razgovoru

Ovo je **nov razgovor**. Prethodni Code-ovi su uradili 007–012, a sve je na `master`-u. Pre rada pročitaj:
1. odeljak „Početak u novom razgovoru” u `Mobile/Claude/012_…md`: gde si, šta smeš, `Mobile/README.md`, pravila;
2. `Mobile/Claude/009_…md` (objava, zahtevi za izmenu smene, `MobilniTurnusRepo`), `010_…md` i `011_…md` (odobreno odsustvo u `OP_Odsustvo` „Zahtev #N”, skripte `OP_078` i `OP_079`, zaključan prefiks i zabrana brisanja na Osoblju), pa `012_…md` (otvaranje zahteva iz zvonceta, bez ponude GO za slobodan dan). Procedure moraju da rade isto što ovi tokovi rade danas.
3. Baza je SQL Server 2008 R2, nivo kompatibilnosti 80: u procedurama bez `TRY_CONVERT`, `IIF`, `THROW`, `CONCAT`, `OFFSET` i sličnog.

**Server kPrevozKP (port 5000)** je drugog Code-a. Od 014 prima prijavu **samo od `stefan.o` i `panta`** (nalog `admin` dobija 403) i piše samo za 298 i 131. Za čet, zvonce i embed u Saobracaju prijavljuj se kao `panta` ili `stefan.o`. Ako server ne radi, zapiši i javi; ne pokreći ga sam.

Važe sva pravila iz 007–012:
- `CLAUDE.md` u korenu je za agenta CimProvera;
- produkciona baza, upisi samo za 298 i 131;
- `planiranje` objekti samo skriptom (proba, pa `-Potvrdi`, bez sakrivanja ispisa);
- samo tvoji prozori;
- `push mobile:master`, bez `--force`;
- server na portu 5000 je drugog Code-a.

---

## Odluke (Stefan, 18.12.2026)

1. **Redosled:** liste zahteva za godišnji i slobodan dan idu **od najnovijeg ka najstarijem**. Isto važi i za zahteve za izmenu smene.
2. **Odobravanje i na telefonu i webu**, ali **samo nadređeni** (`dbo.Delavci.DeOdobrava` zaposlenog), za **oba** zahteva:
   - zahtev za odsustvo (slobodan dan, godišnji);
   - zahtev za izmenu smene. Ranije je o njemu odlučivao planer koji je objavio turnus; sada odlučuje nadređeni.

   Saobracaj i dalje može da odlučuje, ali i tu samo nadređeni tog zaposlenog.
3. **Svaka odluka se beleži isto kao u Saobracaju:** status zahteva, `OP_Odsustvo` „Zahtev #N”, plan, istorija i obaveštenje zaposlenom. Mesto odluke (Saobracaj, telefon, web) ne menja ništa.
4. **Zaključavanje:** posle **svakog** odobrenja (bilo gde) dani iz zahteva su **zaključani** u planu:
   - niko ne može da ih menja u Saobracaju, ni ručno ni preračunom ili generatorom;
   - promena je moguća **samo** kad isti nadređeni **naknadno odbije** taj zahtev. Tada se dani otključavaju, uz istoriju.

## Prompt / zahtev (za Claude Code)

### A. Redosled

- **Forme:** „Mobilni obrada” (zahtevi za odsustvo) i „Zahtevi zaposlenih” (izmena smene) prikazuju zahteve **od najnovijeg ka najstarijem** (`DatumZahteva DESC, ID DESC`).
- **Ručna promena:** ako korisnik promeni redosled klikom na kolonu, to važi samo dok je forma otvorena.

### B. Jedna logika odluke: procedure u šemi `planiranje`

Server kPrevozKP ne sme da ponavlja logiku Saobracaja. Zato logiku odluke premesti u **procedure** koje koriste i Saobracaj i server.

1. **Analiza:** pronađi šta Saobracaj sada radi pri odobrenju, odbijanju i naknadnom odbijanju:
   - za zahtev za odsustvo (`EvidencijaZahteva`, „Mobilni obrada”, `UpisiOdobrenZahtev`, `OdsustvoTok`);
   - za zahtev za izmenu smene (`MobilniTurnusRepo.Zahtevi`).

   Zapiši korake u 015.
2. **Procedure** (nazivi su predlog):
   - `planiranje.OP_OdluciZahtevOdsustva @ZahtevID, @Odluka (2 = odobri, 1 = odbij), @OdlucioDeSifra, @Napomena, @Izvor ('Saobracaj' | 'Mobilna' | 'Web'), @Korisnik, @TestOznaka bit`
   - `planiranje.OP_OdluciZahtevTurnusa @ZahtevID, @Odluka ('O' | 'N'), …` (isti parametri)

   Obe rade sve u **jednoj transakciji**:
   - proveru prava: `@OdlucioDeSifra` mora biti `DeOdobrava` zaposlenog, inače greška „Niste nadređeni ovom zaposlenom.”;
   - proveru stanja: zahtev čeka; ili je odobren, pa je ovo naknadno odbijanje;
   - status zahteva;
   - za odsustvo: red u `OP_Odsustvo`, dani u planu, istorija (`Forma` = izvor);
   - za izmenu smene: izmenu dana u planu, sa istorijom;
   - zaključavanje ili otključavanje (tačka C);
   - obaveštenje zaposlenom kroz `dbo.InsertNotifikacije`, sa „[TEST] ” kad je `@TestOznaka = 1`.

   Procedura vraća jedan red: `Uspeh`, `Poruka`, `NotifikacijaID`, `DanaPromenjeno`.
3. **Ako deo logike postoji samo u C#** (npr. preračun ili generator), ne prepisuj ceo generator u SQL. Procedura menja tačno one dane koje menja i Saobracaj pri odluci. Ako to nije moguće bez generatora, zapiši u „Otvorena pitanja”, sa predlogom.
4. **Saobracaj prelazi na procedure:** forme „Mobilni obrada” i „Zahtevi zaposlenih” pozivaju procedure, pa ostaje **jedna** logika. Ponuda „Potrebno je da evidentirate GO i izdate rešenje?” ostaje u formi, samo za godišnji, kao u 012.
5. **Test režim:** procedure ne čitaju `Lozinke.config`. Ograničenje na 298 i 131 sprovode pozivaoci (Saobracaj `TestSamoZaposleni`, server svoje podešavanje).

### C. Zaključavanje odobrenih dana

- **Nova tabela** (bez `ALTER` postojećih tabela), npr. `planiranje.OP_TurnusPlanDanZakljucan`:
  - kolone: `DeSifra`, `Datum`, `ZahtevVrsta` ('odsustvo' | 'turnus'), `ZahtevID`, `ZakljucaoDeSifra`, `Zakljucano`, `Otkljucano`, `OtkljucaoDeSifra`;
  - jedan aktivan red po radniku i danu.
- **Zaključava se:**
  - za odsustvo: svi dani perioda;
  - za izmenu smene: taj dan.
- **Svi putevi u Saobracaju koji menjaju dan plana** proveravaju zaključavanje:
  - „Promeni u”, „Vrati na plan”, pomeranje turnusa, preračun i generator, unos ili brisanje odsustva na Osoblju, usklađivanje.

  Zaključan dan se **ne menja**: generator i preračun ga preskaču i ostavljaju kakav jeste, a ručna izmena dobija poruku „Dan je zaključan: odobren zahtev #N (nadređeni Ime Prezime). Menja se samo naknadnim odbijanjem zahteva.”
- **Turnusi:** zaključan dan ima vidljivu oznaku (npr. katanac ili ivicu) i opis u tooltip-u.
- **Otključavanje:** isključivo kroz proceduru, naknadnim odbijanjem od strane nadređenog.
- **Postojeći odobreni test zahtevi za 298** (6382, 6386, 6387 i odobreni zahtevi za izmenu smene): zaključaj ih skriptom i zapiši ID-jeve. Za ostale zaposlene se ništa ne zaključava unazad.

### D. Skripta i ugovor

- Sve u novoj skripti `OP_080_…sql` (sledeći slobodan broj): tabela, procedure, rezervna kopija, provere, proba za 298. Prvo proba, pa `-Potvrdi`, sa punim ispisom u `.log`.
- **Ugovor za server:** `Mobile/UGOVOR_odluke.md`. Sadrži:
  - nazive i parametre procedura;
  - šta vraćaju, poruke grešaka i šta zaključavanje znači za prikaz (koje dane telefon označava kao zaključane i iz koje tabele ili pogleda ih čita).

  kPrevozKP Code ga čita iz tvog foldera.

### Test (samo 298 i 131; `panta` je nadređeni `stefan.o`-u)

1. Odobri u Saobracaju (kroz procedure) jedan zahtev za odsustvo i jedan za izmenu smene. Proveri status, `OP_Odsustvo`, plan, istoriju, zaključavanje i obaveštenje.
2. Pokušaj da menjaš zaključan dan na svaki od puteva iz tačke C: odbijeno, sa porukom. Preračun ga ne menja.
3. Naknadno odbij: dani se otključavaju i vraćaju, a zaposleni dobija obaveštenje.
4. Odluka sa korisnikom koji nije nadređeni: odbijena.
5. Popuni „Izmene”, „Testiranje” (ID-jevi) i „Otvorena pitanja” i promeni Status. Ovaj fajl dodaj u commit `[mobile]`, pa `master`.

---

## Izmene

### Analiza (B.1): šta je Saobracaj radio pre 015

**Zahtev za odsustvo** („Mobilni obrada”, `frmSlobodniDani.Mobilni.cs`):
1. Odobri: pregled promena plana (`TurnusPlanRepo.ProbaOdobrenogZahteva`) i potvrde u formi; `MobilniTurnus.OdluciOdsustvo` –
   `dbo.UpdateEvidencijaZahteva` (Status 2, Odobrio), `Mobile_ZahtevOdsustvaObavestenje` (OdlukaStatus, OdlukaJavljena, OdlukuJavio),
   `dbo.InsertNotifikacije` (`OdsustvoOdgovor`, „[TEST] ” u test režimu); zatim `TurnusPlanRepo.UpisiOdobrenZahtev` – red `OP_Odsustvo`
   „Zahtev #N” (bez reda kada se preklapa sa drugim potvrđenim odsustvom ili bolovanjem; DOPUST i SLAVA nisu prepreka), oznaka odsustva
   na danima plana (`TurnusPlan.Blokira`, istorija PRERACUN za G/P, ODSUSTVO za ručne), usklađivanje `OP_Smena`; ponuda GO/rešenja (samo godišnji).
2. Odbij zahtev koji čeka: status 1 i napomena, obaveštenje; plan se ne menja.
3. Naknadno odbij odobren: status 1, obaveštenje, `UkloniOdobrenZahtev` – brisanje reda „Zahtev #N” (istorija BRISANJE), dani dobijaju
   oznaku po preostaloj evidenciji, smene se vraćaju.
4. Dopuna (odobren pre 010 bez reda „Zahtev #N”): samo red, dani i smene, bez obaveštenja.

**Zahtev za izmenu smene** („Zahtevi zaposlenih”, `MobilniTurnusRepo.Zahtevi`):
1. Spisak: zahtevi čiji je primalac planer koji je objavio turnus (`Primalac`), od najstarijeg.
2. Odobri: izbor pravila (`PravilaZaZahtev`, više kandidata → izbor planera), dan plana dobija pravilo (`PromenioUloga = 'R'`), istorija
   PROMENA „Zahtev zaposlenog #N: <razlog>”, smena, Status O, obaveštenje `TurnusOdgovor`. Slobodan dan nije mogao da se odobri (011).
3. Odbij: Status N, `NapomenaOdluke`, obaveštenje. Naknadnog odbijanja nije bilo.

### Baza – `OP_080_Odluke_u_procedurama_i_zakljucavanje.sql` (nova)

- `planiranje.OP_TurnusPlanDanZakljucan` (nova tabela, bez ALTER postojećih): jedan aktivan red po radniku i danu (UNIQUE `DeSifra, Datum, Otkljucano`),
  redovi se ne brišu (otključavanje = `Otkljucano`, `OtkljucaoDeSifra`).
- `planiranje.OP_vTurnusPlanDanZakljucan`: aktivni redovi + `Nadredjeni` i `Poruka` („Dan je zaključan: odobren zahtev #N (nadređeni Ime Prezime). Menja se samo naknadnim odbijanjem zahteva.”).
- `planiranje.OP_fZahtevOdsustvoDana` (isto što `TurnusPlan.Blokira`), `OP_ZahtevUskladiSmenu` (smena dana prema planu),
  `OP_ZahtevPrimeniOdsustvo` (oznaka odsustva na danima perioda, istorija, smene; preskače dane zaključane istim zahtevom, odbija dan zaključan drugim i potvrđen dan).
- `planiranje.OP_OdluciZahtevOdsustva` i `planiranje.OP_OdluciZahtevTurnusa`: sve iz analize u jednoj transakciji (savepoint ako pozivalac ima svoju), prava
  (`DeOdobrava`), stanje (čeka / naknadno), zaključavanje i otključavanje, obaveštenje; vraćaju jedan red `Uspeh, Poruka, NotifikacijaID, DanaPromenjeno`
  (i OUTPUT parametre za T-SQL pozivaoce). Generator nije prepisan u SQL: procedura menja tačno dane koje je menjao Saobracaj
  (oznaka odsustva na postojećim redovima plana; jedan dan za izmenu smene; naknadno odbijanje vraća dan iz istorije PROMENA tog zahteva).
- Rezervne kopije `planiranje.bkp_OP080_Objekti` (0 redova – objekti nisu postojali) i `planiranje.bkp_OP080_PlanDan` (7 redova plana 298 koji se zaključavaju).
- Zaključani postojeći odobreni test zahtevi 298 (C): vidi Testiranje.
- Ispis: `Saobracaj/Planiranje/SQL/OP_080_…proba.log` i `OP_080_….log` (lokalno; `*.log` je u `.gitignore`).

### Saobracaj

- **A – redosled:** „Mobilni obrada” `ORDER BY DatumZahteva DESC, ID DESC`; „Zahtevi zaposlenih” `ORDER BY Kreirano DESC, ID DESC`. Klik na kolonu važi dok je forma otvorena (DataGridView, ništa se ne pamti).
- **B – procedure:** nov `Planiranje/Podaci/MobilniTurnusRepo.Odluke.cs` (`OdluciOdsustvoProcedurom`, `OdluciTurnusProcedurom`, `@Izvor = 'Saobracaj'`,
  `@TestOznaka` iz `TestRezim`). `frmSlobodniDani.Mobilni.cs` (Odobri, Odbij, naknadno Odbij, dopuna) i `MobilniTurnusRepo.Zahtevi.Odluci` pozivaju samo procedure;
  stari C# upis odluke je uklonjen (`MobilniTurnus.OdluciOdsustvo`, `TurnusPlanRepo.UpisiOdobrenZahtev`/`UkloniOdobrenZahtev`). Pregled promena i ponuda GO/rešenja ostali su u formi (samo godišnji).
- **„Zahtevi zaposlenih”:** nov izbor „Odobreni – naknadno odbijanje” (od danas nadalje) sa dugmetom „Odbij” kao naknadnim odbijanjem. „Moji” – vidi Dopunu (tačka 4).
- **C – zaključavanje u svim putevima plana** (`TurnusPlanRepo*`): `DanPlana.Zakljucan*` iz pogleda; `Prepisiv` = false za zaključan dan (generator, preračun, pomak, usklađivanje ga preskaču);
  ručne radnje dobijaju poruku zaključavanja: „Promeni u”, pomeranje smene (dan i „od dana”), „Vrati na plan”, gantogram (`Izmeni`, osim napomene),
  Ctrl+Z (`Ponisti`), unos/izmena/brisanje odsustva na Osoblju (`SacuvajOdsustvo` – poruka zaključavanja ide ispred poruke o preklapanju, `RucniDani`), usklađivanje (zaključan dan je na spisku ručnih).
- **Turnusi:** zaključan dan ima tamnoplavu tačkastu ivicu i katanac u uglu; tooltip „🔒 Dan je zaključan: …” i „Zaključano odobrenim zahtevom – ne menja se ni ručno ni preračunom.”
- **Objava:** dani promenjeni odlukom o zahtevu (Razlog „Zahtev zaposlenog #”/„Naknadno odbijen zahtev zaposlenog #”) ne traže novu objavu, kao i pre.
- **Dokumenti:** `Mobile/UGOVOR_odluke.md` (ugovor za kPrevozKP), `Mobile/README.md` (OP_080 u spisku za produkciju, zaključani test dani).

### Dopuna 18.12. uveče – odgovori na otvorena pitanja

Stefan je odgovorio: 1. okidač se ne dodaje; 2. ručnu proveru katanca i spiska „Odobreni” radi Stefan; 3. prava za server proverava kPrevozKP Code;
4. „Moji” = zaposleni kojima sam nadređeni; stari zahtevi gde je planer samo primalac su samo za čitanje, uz „Odlučuje nadređeni: Ime Prezime”.

Tačka 4 (`MobilniTurnusRepo.Zahtevi.cs`, `frmZahteviZaposlenih.cs`):
- `ZahtevSmene` nosi `Nadredjeni` (`Delavci.DeOdobrava`), `NadredjeniNaziv` („Ime Prezime”) i `MogaOdluka` (prijavljeni korisnik je nadređeni); `KoOdlucuje` = „ja” ili „Odlučuje nadređeni: Ime Prezime”.
- „Moji (zaposleni kojima sam nadređeni)”: zahtevi mojih zaposlenih, plus stari zahtevi na čekanju gde sam samo primalac – oni su samo za čitanje.
  U „Svi koji čekaju” i „Odobreni – naknadno odbijanje” je takođe samo za čitanje svaki zahtev o kome ne odlučujem.
- Zahtev samo za čitanje: siv red, kolona „Odlučuje”, napomena ispod dugmadi („Zahtev #N je samo za čitanje. Odlučuje nadređeni: …”), „Odobri” i „Odbij” onemogućeni,
  dvoklik ne otvara odobrenje, a i provera pre odluke (`IzabranSvez`) odbija. Planer više ne odlučuje; procedura i dalje odbija svakoga ko nije nadređeni.

## Testiranje

Sve na produkcionoj bazi, samo 298 (stefan.o) i 131 (panta, nadređeni 298). Build Debug x86: 0 grešaka.

**OP_080** – proba (ROLLBACK), pa `-Potvrdi` (COMMIT 18.12. 20:20:29); u obe probe P1–P6 prošle: P1 odobrenje odsustva, P2 298 odlučuje sam → „Niste nadređeni ovom zaposlenom.”,
P3 naknadno odbijanje (red obrisan, dan otključan, smena vraćena), P4 odobrenje izmene smene (N 19:00, uloga R, zaključano), P5 odsustvo na zaključanom danu odbijeno porukom,
P6 naknadno odbijanje izmene smene (D 07:00, uloga G); kontrolni zbir plana i zahteva 298 isti pre i posle. Probni redovi su vraćeni, ali su potrošili brojače:
`EvidencijaZahteva` 6392–6398, `Mobile_TurnusZahtev` 16–18, `OP_TurnusPlanDanZakljucan` 1–2 (praznine, ne postoje u bazi).

**Zaključani postojeći test zahtevi (C)**, `planiranje.OP_TurnusPlanDanZakljucan`, zaključao 131: ID 3, 4, 5 = #6382 (GO 12.–14.01.2027), 6 = #6386 (30.01.), 7 = #6387 (28.01.),
8 = izmena smene #2 (27.01.), 9 = izmena smene #14 (31.12.2026). Aktivni.

**Novi test zahtevi** (stefan.o preko servera, port 5000): izmena smene #19 (15.01.2027 D → N, „[TEST] 015: izmena smene za proveru zakljucavanja”, obaveštenje panti 118)
i slobodan dan `EvidencijaZahteva` 6399 (24.01.2027, „[TEST] 015: slobodan dan za proveru zakljucavanja”, obaveštenje panti 119).

Test kroz iste C# metode koje pozivaju forme (probni program u 32-bitnom PowerShell-u, korisnik `panta`, test režim 298/131):

| # | Korak | Rezultat |
|---|---|---|
| 4 | 298 odlučuje o 6399 i o #19 | odbijeno: „Niste nadređeni ovom zaposlenom.” (oba) |
| 1 | panta odobrava 6399 | Status 2, Odobrio 131; `OP_Odsustvo` 49 „Zahtev #6399” (SLOBODAN 24.01.); dan 8998 Odsustvo SD, smena 24.01. obrisana; istorija 8506 PRERACUN, Forma Saobracaj; zaključavanje 10; obaveštenje 120 „[TEST] Zahtev za slobodan dan 24.01. je odobren.”; `Mobile_ZahtevOdsustvaObavestenje` 14: OdlukaStatus 2, OdlukaNotifikacijaID 120 |
| 1 | panta odobrava #19 | dan 8989 N 19:00, uloga R; smena 7779 NOCNA; istorija 8507 PROMENA „Zahtev zaposlenog #19: …”, Forma Saobracaj; zaključavanje 11; Status O; obaveštenje 121 |
| 2 | „Promeni u”, pomeri smenu (dan), pomeri turnus od dana, „Vrati na plan”, unos GO na Osoblju – 24.01. i 15.01. | sve odbijeno porukom „…: Dan je zaključan: odobren zahtev #6399 / #19 (nadređeni PANTELIJA PETROVIĆ). Menja se samo naknadnim odbijanjem zahteva.” |
| 2 | gantogram VRATI / OTKAZ / IZBOR – redovi 8998 i 8989 | odbijeno istom porukom |
| 2 | preračun (pomak +1 od 16.01. i od 22.01.), pa Ctrl+Z | zaključani 24.01., 27.01., 28.01., 30.01. nepromenjeni; Ctrl+Z vratio plan; `OP_TurnusPomakPromena` 298 = 0 redova |
| 2 | usklađivanje odsustava | 0 promena |
| 3 | panta naknadno odbija #19 (napomena „[TEST] 015: naknadno odbijanje (proba otkljucavanja)”) | dan 8989 vraćen na D 07:00, uloga G; smena DNEVNA; istorija 8520 VRATI; zaključavanje 11 otključano; Status N; obaveštenje 122 |
| 3 | panta naknadno odbija 6399 | Status 1; `OP_Odsustvo` 49 obrisan; dan 8998 bez SD; smena 7843 DNEVNA vraćena; istorija 8521 PRERACUN; zaključavanje 10 otključano; obaveštenje 123 |

Napomena o toku testa: prvi preračun je pokrenut dok je u probnom programu Ctrl+Z imao pogrešan tip argumenta, pa je plan 298 od 16.01. ostao pomeren
oko minut; vraćen je „Vrati na plan” (red pomaka 93 obrisan), plan 15.–31.01. i smene provereni – isti kao pre. Zatim je preračun ponovljen dva puta sa ispravnim Ctrl+Z.

Forme nisu klikane u ovom zadatku (nisam pokretao Saobracaj); katanac i tooltip na Turnusima su provereni samo build-om i kodom – videti Otvorena pitanja.

**Test podaci koji ostaju** (za čišćenje pre produkcije, radi korisnik): obaveštenja 118–123; zahtevi 6399 (odbijen) i #19 (odbijen); zaključavanja 3–9 (aktivna) i 10–11 (otključana);
istorija plana 298 (8506, 8507, 8520, 8521 i redovi preračuna/vraćanja 16.–23.01. od 20:34–20:38).

**Dopuna – tačka 4** (18.12. 21:00–21:04; build Debug x86 bez grešaka):
- Spiskovi kroz C# metode forme: `panta` – Moji 1 (#15 „ja”), Svi koji čekaju 1 (#15 „ja”), Odobreni 2 (#14, #2 „ja”); `stefan.o` – Moji 0, Svi koji čekaju 1
  (#15, „Odlučuje nadređeni: PANTELIJA PETROVIĆ”, samo za čitanje), Odobreni 2 (#14, #2 isto); odbijanje #15 kao 298 kroz proceduru → „Niste nadređeni ovom zaposlenom.” (ništa upisano).
- Forma u mom primerku Saobracaja (pokrenut iz `bin\x86\Debug`, prijava `stefan.o`, pa `panta`; klik i slike samo u tom procesu): kao `stefan.o` „Svi koji čekaju” i „Odobreni” –
  sivi redovi, kolona „Odlučuje”, napomena, dugmad „Odobri…” i „Odbij…” onemogućena (proveren `IsWindowEnabled`); kao `panta` „Moji” – #15 „ja”, dugmad omogućena.
  Nijedna odluka nije donesena (#15 je test drugog Code-a). Primerci su zatvoreni.
- Slučaj „samo primalac, a nadređeni je drugi” nema podatke u bazi (svi zahtevi 298 imaju primaoca i nadređenog 131); novi nisam pravio, jer bi obaveštenje otišlo
  stvarnom nadređenom 131 (DeSifra 2). Pravo se računa samo iz `DeOdobrava`, pa je takav zahtev samo za čitanje isto kao kod `stefan.o`.

## Otvorena pitanja

_Odgovoreno 18.12. (vidi Dopunu): 1 – okidač ne; 2 – Stefan; 3 – kPrevozKP Code; 4 – urađeno; 5 = 4._

1. **Zaključavanje važi samo kroz Saobracaj i procedure.** Na `OP_TurnusPlanDan` nema okidača: neki treći program (ili ručni SQL) bi mogao da promeni zaključan dan.
   Predlog: okidač INSTEAD OF / AFTER UPDATE koji odbija izmenu zaključanog dana osim iz procedura (npr. `CONTEXT_INFO`) – posebna skripta, ako želiš jaču garanciju.
2. **Preračun posle zaključanog dana:** generator zaključan dan preskače kao ručni dan; ciklus posle njega ostaje kako ga generator računa (isto kao kod ručnih dana).
   U probi se pomak +1 od 22.01. zaustavio na 24.01. – to je postojeće ponašanje ručnih dana, ne novo.
3. **Ručna provera forme:** treba jednom otvoriti Turnusi za 298 (januar 2027) i pogledati katanac/tooltip na 12.–14.01., 27.01., 28.01., 30.01. i 31.12.2026,
   pa u „Zahtevi zaposlenih” → „Odobreni – naknadno odbijanje” videti #14 i #2. Nisam radio klikom (u ovom razgovoru nisam pokretao Saobracaj).
4. **Prava naloga servera:** ako kPrevozKP radi sa nalogom koji nema prava na šemu `planiranje`, treba mu dati `EXECUTE` na obe procedure i `SELECT` na `OP_vTurnusPlanDanZakljucan` (radi korisnik/DBA; zapisano u ugovoru, tačka 6).
5. **„Moji” u „Zahtevi zaposlenih”** prikazuje i zahteve gde sam samo primalac (planer koji je objavio turnus), da stari zahtevi ne nestanu iz spiska.
   O njima odlučuje samo nadređeni (procedura odbija ostale). Ako planeri ne treba da ih vide, „Moji” da bude samo nadređeni.
6. **Zahtev #15** (298, 23.01.2027 S → D, čeka) nije diran – pripada testu drugog Code-a.
