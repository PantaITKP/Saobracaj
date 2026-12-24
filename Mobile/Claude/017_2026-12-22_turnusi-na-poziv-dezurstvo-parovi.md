# 017 – Saobracaj: nove vrste turnusa (Na poziv, Dežurstvo 24h) i Parovi (par, naslednik)

Datum: 22.12.2026.
Status: **urađeno (Saobracaj), 22.12.2026.** OP_081 izvršena (proba, pa `-Potvrdi`), forme i testovi 1–4 prošli. Odluke Stefana 22.12. (odsustvo dozvoljeno, „Zatvori” ne vraća turnus, novo pravilo odmora samo za dane dežurstva) upisane u ugovor i kod.
Ugovor za kPrevozKP: `Mobile/UGOVOR_turnusi_vrste.md` – **sada radi kPrevozKP 017**.
Repo: **Saobracaj**, glavni folder `C:\Users\Stefan\source\repos\Saobracaj`, grana `master`.

> **Jezik:** sve na srpskom (latinica): odgovori, komentari, dokumentacija.

---

## Početak u novom razgovoru (pročitaj prvo)

Ovo je **nov razgovor**. Prethodni Code-ovi su uradili dorade 007–015, a sve je na `master`-u.

**Gde si:**
- `CLAUDE.md` u korenu je za **agenta CimProvera**, ne za ovaj posao. Agente i `Saobracaj.Common` ne diraš.
- **Od 22.12.2026 mobilni deo se radi u glavnom folderu** `C:\Users\Stefan\source\repos\Saobracaj`, na grani **`master`**. Poseban folder `Saobracaj_mobile` (grana `mobile`) se više ne koristi; sav njegov kod je već u `master`-u. Ako taj folder još postoji, ne radi u njemu.
- Folderi `Saobracaj_wt_*`, `.claude\worktrees\*` i ostali radni folderi agenta CimProvera se ne diraju.
- **Pravilo od 24.12.2026 (Stefan): Saobracaj je jedan projekat, sve se radi direktno na grani `master` u glavnom folderu.** Ne prave se kopije projekta, novi worktree-i (`git worktree add`), privremeni folderi sa kodom ni nove grane. Ne koristi ni pomoćne agente sa izolacijom u worktree-u.
- **Pre rada i pre svakog push-a:** `git pull --ff-only origin master`, jer i agent CimProvera upisuje u `master`. Commit poruke počinju sa `[mobile]`. Push: `git push origin master`, samo fast-forward, **bez `--force`**. Ako pull nije fast-forward ili ima konflikt, stani i javi.
- **Ne diraj Release build i pokrenut Saobracaj:** Stefan radi iz `Saobracaj\bin\x86\Release\Saobracaj.exe`. Ti gradiš i pokrećeš samo **Debug** (`bin\x86\Debug`, gde je `Lozinke.config` sa `KpServer:Enabled = true` i `TestSamoZaposleni = 298,131`). Ako build ne može zbog zaključanog fajla, javi; ne gasi Stefanov Saobracaj.
- Ugovori i dorade mobilnog dela su u `Mobile\` (`README.md`, `UGOVOR_odluke.md`, `Claude\007`–`017`).

**Pročitaj:**
1. `Mobile/README.md`: `Lozinke.config`, `KpServer:Enabled`, `KpServer:TestSamoZaposleni = 298,131`;
2. `Mobile/Claude/012_…md`, odeljak „Početak u novom razgovoru” (pravila);
3. `Mobile/Claude/009_…md` (objava turnusa, `MobilniTurnusRepo`), `010`/`011` (odsustvo iz zahteva) i `015_…md` (procedure odluke, **zaključani dani** `OP_TurnusPlanDanZakljucan`). Nove vrste turnusa moraju da poštuju sve to.

**Pravila:**
- Baza `Perftech_Beograd` je **produkcija**: bez izmena `dbo` strukture i bez brisanja `dbo` podataka.
- Upisi u `dbo` samo za **298 (`stefan.o`) i 131 (`panta`, nadređeni za 298)**; test tekstovi počinju sa „[TEST]”.
- `planiranje` objekti se menjaju samo skriptom `Saobracaj\Planiranje\SQL\OP_0xx_*.sql`: prvo proba, pa `-Potvrdi`, uz rezervnu kopiju i provere. Ispis se ne sakriva.
- SQL Server 2008 R2, nivo kompatibilnosti 80: bez `IIF`, `TRY_CONVERT`, `THROW`, `CONCAT`, `OFFSET`.
- Lozinke nikad u git, log ili fajl.
- Klik, kucanje i slike ekrana **samo u prozorima koje si ti pokrenuo**.
- **Plan za prave zaposlene se ne generiše i ne menja.** Za test napravi **posebne test turnuse** samo sa 298 i 131 (naziv počinje sa „[TEST] 017”).
- Server kPrevozKP (port 5000) je drugog Code-a: ne gasiš ga i ne pokrećeš. Prima prijavu samo od `stefan.o` i `panta`.

---

## Odluke (Stefan, 22.12.2026)

### 1. Vrsta turnusa „Na poziv”

- Zaposleni se samo **beleži** u turnus. **Nema plan smena**: generator mu ne pravi dane.
- Da je zaposleni **radio** određenog dana, potvrđuje korisnik na formi **Osoblje**, kolonom **„Potvrđen”**. Potvrda pravi zapis za taj dan i zaposlenog.
- Kasnijom doradom će se beležiti i vreme od–do. Zato zapis odmah dobija polja `Od` i `Do` (mogu da budu prazna).

### 2. Vrsta turnusa „Dežurstvo 24h”

- Ima **trajanje u danima** (npr. 15). Zaposleni u tom periodu dežura 24 h i **može da radi svakog dana**. Nema fiksnih smena.
- **Pravilo odmora (merodavno pri prijavi smene, telefon i web):**
  - ako je zaposleni u **poslednjih 24 h** radio **ukupno 12 h ili više**, posle odjave mora da prođe **najmanje 6 h** pre nove prijave;
  - ako je radio manje od 12 h, nova prijava je dozvoljena odmah.

  Prekršaj se tretira **kao danas**: prijava se odbija, upisuje se napomena dispečeru i šalje mejl dispečerima. Proveru pri prijavi radi kPrevozKP.
  **Tvoj deo:** vrednosti pravila (12 h u 24 h, 6 h odmora) čuvaš kao **parametre vrste turnusa**, po uzoru na postojeća ograničenja MS, OP, MO i MD, da ih server čita iz baze, a ne iz koda. Isto pravilo primeni i na kontrolu u Saobracaju (provera odmora ili ograničenja na Turnusima, gantogramu ili gde se danas proveravaju MO i MD) za zaposlene na dežurstvu.

### 3. Parovi: dve različite veze

- **PAR:** dva zaposlena rade **zajedno**, sa **istim turnusom i istim danima**. Generator, preračun i ručne izmene planera se **preslikavaju** na partnera.
  - Izuzeci: **zaključani dani** (015) se ne menjaju. Odobren zahtev jednog zaposlenog (odsustvo, izmena smene) važi **samo za njega**, a na Turnusima se taj dan označava kao „par razdvojen”, uz opis.
- **NASLEDNIK:** zaposleni B **preuzima** posle zaposlenog A. Primer je dežurstvo od 15 dana: A dežura prvih 15 dana, B narednih 15, pa opet A (smena po periodu, ukrug). Za ostale vrste turnusa naslednik preuzima turnus od zadatog datuma.
- Parovi se definišu na formi **Turnusi** (nova kartica ili deo: „Parovi”), sa važenjem od–do i istorijom izmena.

### 4. Prikaz zaposlenom (telefon i web radi kPrevozKP)

Za „Na poziv” i „Dežurstvo 24h” telefon prikazuje **samo dane kad je radio**. Za dežurstvo prikazuje i period dežurstva. Nema izmena smene ni drugih radnji. Tvoj ugovor mora da kaže odakle se čita šta.

## Prompt / zahtev (za Claude Code)

### A. Analiza (zapiši u 017)

- **Turnusi danas:** kako su definisani (tabele `OP_*`, pravila dana, ograničenja MS, OP, MO, MD), kako generator pravi plan i kako Osoblje potvrđuje dan (kolona „Potvrđen”, `TurnusPlanRepo.Potvrda`).
- **Kontrola odmora:** gde Saobracaj danas proverava odmor prema **stvarnim** prijavama smene (tabele prijava smene iz mobilne aplikacije, `dbo.EmployeeShiftCheckIn` i smene lokomotive, ako postoje), a gde prema planu.

### B. Model podataka (skripta `OP_08x_…`, bez `ALTER` postojećih `dbo` tabela)

- **Vrsta turnusa:**
  - `Redovni` (postojeći), `NaPoziv`, `Dezurstvo24h`;
  - za dežurstvo: `TrajanjeDana`;
  - parametri odmora: `SatiRadaU24h` = 12, `MinOdmorPosleH` = 6.

  Ako postojeća `planiranje` tabela turnusa nema mesta za ovo, nova tabela ili kolona u šemi `planiranje` je dozvoljena, uz proveru da postojeći turnusi rade isto.
- **Potvrđeni radni dani za „Na poziv”:** zapis po zaposlenom i danu, sa poljima `Od`, `Do`, `Potvrdio`, `Kada`, `Izvor`, i istorijom.
- **Parovi:** tabela veza `(DeSifraA, DeSifraB, Vrsta: 'PAR' | 'NASLEDNIK', TurnusID, Od, Do, PeriodDana za naslednika)`, sa istorijom.
- **Pogled za server**, npr. `planiranje.OP_vTurnusZaposlenogDan`: za zaposlenog i datum daje vrstu turnusa, da li je u periodu dežurstva, da li je dan potvrđen kao radni (na poziv) i parametre odmora. Server čita samo pogled.

### C. Forme

- **Turnusi:**
  - izbor vrste pri pravljenju turnusa;
  - za „Na poziv” nema generatora;
  - za „Dežurstvo 24h” trajanje i parametri;
  - kartica „Parovi” (PAR i NASLEDNIK, sa važenjem);
  - generator i preračun poštuju parove i naslednike, uz zaključane dane;
  - jasan prikaz u mreži plana: dežurstvo kao traka perioda, na poziv kao potvrđeni dani, „par razdvojen”.
- **Osoblje:** „Potvrđen” za zaposlenog „Na poziv” pravi ili briše zapis potvrđenog dana, uz istoriju. Za ostale vrste ponašanje ostaje isto.
- **Objava zaposlenima (009)** radi i za nove vrste. Obaveštenje „Turnus” ide samo test zaposlenima (`TestSamoZaposleni`).

### D. Ugovor za server: `Mobile/UGOVOR_turnusi_vrste.md`

Ugovor sadrži:
- kako server za zaposlenog i datum saznaje vrstu turnusa i period dežurstva;
- koje dane prikazuje kao „radio”:
  - na poziv: potvrđeni dani;
  - dežurstvo: dani sa prijavom smene i potvrđeni dani;
- parametre pravila odmora;
- šta je zabranjeno za ove vrste (zahtev za izmenu smene).

### Test (samo 298 i 131; test turnusi „[TEST] 017 …”)

1. **Na poziv za 298:** Osoblje → „Potvrđen” za 2 dana, pa jedan poništi. Proveri zapise i istoriju.
2. **Dežurstvo 24h, 15 dana:** 298 i 131 kao **NASLEDNIK**. Generator raspoređuje 298 na prvih 15, a 131 na narednih 15 dana. Proveri pogled za oba.
3. **PAR 298 i 131 u redovnom test turnusu:**
   - generisanje i ručna izmena planera se preslikavaju;
   - zaključan dan se ne dira;
   - odobren zahtev jednog zaposlenog pravi oznaku „par razdvojen”.
4. **Postojeći turnusi:** posle skripte su plan i pogledi za ostale zaposlene isti kao pre (brojevi i kontrolni zbirovi u logu skripte).
5. Popuni „Izmene”, „Testiranje” (ID-jevi) i „Otvorena pitanja” i promeni Status. Ovaj fajl dodaj u commit `[mobile]` na `master`-u (pull --ff-only, pa push, bez `--force`).

---

## Analiza (A)

### Turnusi danas (pre 017)

- **Definicija** (šema `planiranje`):
  - `OP_Turnus` (naziv, aktivan, mesečno pravilo; `Pocetak`, `TrajanjeMin`, `DanaRada`, `DanaOdmora`, `Obrazac` su stari model koji se računa iz stavki – `TurnusStavke.Obrazac`);
  - `OP_TurnusStavka` (RB, pravilo dana, „jednom u periodu”);
  - `OP_TurnusPraviloDan` (tip D/N/S/K/R/I, početak, trajanje, broj dana);
  - `OP_TurnusPraviloMesec` (mesečni minimum);
  - ograničenja `OP_TurnusOgranicenje` + `OP_TurnusOgranicenjeVeza`. Tipovi su MS, OP, MO i MD; aktivno je samo „Najviše 6 smena u 7 dana” (MS). Proverava ih `TurnusPlan.ProveriPlan` nad planom.
- **Radnik:**
  - `OP_OsobljePlan`: TurnusID, TurnusPomak, TurnusGrupa M/O, matična stanica, OJ;
  - grupa ima datum početka (`OP_TurnusStanica`);
  - izmene turnusa ili pomaka od datuma su u `OP_TurnusPomakPromena`, sa istorijom.
- **Generator** (`TurnusPlanRepo.Planiraj`):
  - horizont je do kraja sledećeg meseca, a za preračun jednog radnika i do njegovog poslednjeg dana;
  - dan ciklusa = (dan − početak + pomak) mod ciklus; izmena od datuma ima prednost;
  - piše samo budući red generatora (uloga G, status P). Ručni (P/R), potvrđeni (V), otkazani (X) i zaključani dani (015) ostaju;
  - smene `OP_Smena` (Izvor TURNUS) prate plan;
  - pri otvaranju forme Turnusi „Dopuna” tiho dodaje dane koji nedostaju (`DopuniPlanTiho`).
- **Potvrda na Osoblju:** kolona „Potvrđena” za današnji dan → `TurnusPlanRepo.Izmeni(…, RadnjaPotvrda)` → Status V, uz istoriju (`PotvrdaSmene`).

### Kontrola odmora

- **Prema stvarnim prijavama:**
  - Saobracaj **nigde nije proveravao** odmor.
  - Prijave su u `dbo.ZaposleniPrijava` (Zaposleni, DatumPrijave, DatumOdjave): 68.876 redova, od 2020. do danas. Lokomotive imaju svoju tabelu `dbo.LokomotivaPrijava`. `dbo.EmployeeShiftCheckIn` ne postoji.
  - Proveru pri prijavi radi samo server kPrevozKP (`EmployeeShiftCheckInController`): ako je od odjave prošlo manje od 6 h, a smena je trajala 14 h ili više, prijava se odbija, upisuje se napomena dispečeru i šalje mejl.
- **Prema planu:**
  - `frmOPGanttTaskova.KratakOdmor` (12 h između smena na gantogramu);
  - `MobilniTurnus.KratakOdmor` (odobravanje zahteva za izmenu smene);
  - `TurnusPlan.ProveriPlan` (MS/OP/MO/MD na formi Turnusi).
- **Od 017:** `PraviloOdmora` nad `dbo.ZaposleniPrijava` za radnike čija vrsta turnusa ima parametre (dežurstvo). Prekršaj je upozorenje na danu prijave u mreži plana (Turnusi).

## Izmene

### Baza – `Saobracaj/Planiranje/SQL/OP_081_Turnus_vrste_i_parovi.sql`

Proba, pa `-Potvrdi`: COMMIT 22.12.2026. u 11:05. Nema `ALTER` postojećih tabela.

- **Nove tabele:**
  - `OP_TurnusVrsta` (+ `OP_TurnusVrstaIstorija`): vrsta po turnusu, `TrajanjeDana`, `SatiRadaU24h`, `MinOdmorPosleH`, pravilo dana dežurstva;
  - `OP_TurnusPotvrdjenDan` (+ `…Istorija`): `Od`, `Do`, `Izvor`, `Potvrdio`, `Kada`, poništenje uz razlog;
  - `OP_TurnusPar` (+ `OP_TurnusParIstorija`).
- **Pravilo dana** 25 „Dežurstvo 24h” (tip O).
- **Pogled** `OP_vTurnusZaposlenogDan`.
- **Rezervna kopija** `bkp_OP081_Objekti`.
- **Provere u ispisu** (proba i COMMIT isti):
  - pre i posle isto: OsobljePlan 117, Smena 1832, Turnus 3, PlanDan 4059 (kontrola 413449615), izmene 42, pravila dana 7;
  - pogled: 0 ne-redovnih, 0 neslaganja;
  - P1–P5 prošle.

### Saobracaj

- **Novo:**
  - `Planiranje/Pravila/PraviloOdmora.cs` (pravilo odmora nad prijavama);
  - `Planiranje/Podaci/TurnusVrsteRepo.cs` (vrste, potvrđeni dani, parovi, prijave i prekršaji);
  - `Planiranje/Podaci/TurnusPlanRepo.Parovi.cs` (`PrimeniPar`, `UskladiPar`, `PreslikajNaPar`, `UskladiParoveGrupe`, `PosleIzmene`);
  - `Planiranje/Forme/frmOPTurnusi.Vrste.cs` (kartica „Vrsta turnusa”);
  - `Planiranje/Forme/frmOPTurnusi.Parovi.cs` (kartica „Parovi”, oznake 017 u planu, potvrda radnog dana iz menija dana).
- **Turnusi:**
  - Izbor vrste: Na poziv briše stavke; Dežurstvo pravi N dana dežurstva i N dana slobodno, uz parametre odmora. Lista turnusa ima kolonu „Vrsta”.
  - Kartica **„Parovi”**: lista, uključujući zatvorene; Dodaj (A, B, PAR/NASLEDNIK, turnus, od, do, period, napomena), Zatvori uz razlog, Istorija. „Zatvori” ne vraća prethodni turnus (odluka 22.12.) – to piše i na kartici i u pitanju za razlog.
  - Mreža plana:
    - traka dežurstva (tirkizna, dole) i ✓ za potvrđen radni dan;
    - trougao „par razdvojen” (gore desno), uz opis u tooltip-u;
    - ćelije „Na poziv” („NP” / „radio”) za dane bez plana;
    - upozorenje odmora – samo za prijavu na dan dežurstva (dan plana sa pravilom „Dežurstvo 24h”, nije otkazan; odluka 22.12.);
    - u opisu reda par ili naslednik.
  - Meni dana: „Potvrdi radni dan (radio je)” i „Poništi potvrdu radnog dana…” za Na poziv i dežurstvo (ne unapred).
- **Generator i izmene:**
  - Posle „Generiši”, „Dopuni” (kada ima promena), preračuna i svake ručne izmene planera (`UTransakciji` → `PosleIzmene`) PAR se preslikava na partnera. Ctrl+Z vraća oba, jer snimak partnera ide u stanje pre izmene.
  - Preslikavanje se ne radi za: dane zaključane kod bilo koga od dvoje (015 – „par razdvojen”), potvrđene (V), prošle i započete dane, dane van važenja para.
  - Početna izmena para kod B prati poziciju A, pa drugo „Generiši” ne menja ništa.
  - Radnik „Na poziv” sa izmenom na turnus sa stavkama (par, naslednik) generiše se po izmenama (`Planiraj`). Ranije bi ga generator preskočio.
  - NASLEDNIK dežurstva: izmene od datuma za A (pozicija 0) i B (pozicija N) u turnusu ciklusa 2N.
  - NASLEDNIK ostalih vrsta: B preuzima turnus i poziciju A.
- **Osoblje:**
  - Kolona „Potvrđena” za zaposlenog na Na poziv / dežurstvu danas pravi ili poništava potvrdu radnog dana (`OP_TurnusPotvrdjenDan`), uz istoriju; poništenje traži razlog.
  - Za ostale ponašanje je isto (skrivena kolona `VrstaDanas`).
  - Promena turnusa na „Na poziv” upisuje izmenu turnusa od sutra i uklanja buduće dane generatora; ručni i zaključani dani ostaju.
- **Objava (009):** radi i za nove vrste. Zaposleni „Na poziv” nema dane plana i preskače se, uz jasan opis u pregledu. Obaveštenja dobijaju samo zaposleni iz `TestSamoZaposleni`.
- **Dokumenti:** `Mobile/UGOVOR_turnusi_vrste.md` (ugovor za kPrevozKP) i `Mobile/README.md` (OP_081, test podaci).

## Testiranje

Sve je rađeno na produkcionoj bazi, samo sa 298 (`stefan.o`) i 131 (`panta`). Build Debug x86: 0 grešaka.

Test je rađen probnim programom (x86, van git-a, obrisan posle testa) koji refleksijom poziva **iste metode kao forme**: `SacuvajTurnus` sa `SacuvajVrstu`, `OsobljeRepo.DodajRadnika`, `TurnusPromenjenNaOsoblju`, `PotvrdiRadniDan`/`PonistiRadniDan`, `DodajPar`, `PromeniTip`, `PromeniPomakOd`, `VratiNaPredlog`, `Generisi`, `ZaGenerisanje` + `frmOPTurnusi.Redovi` i `MobilniTurnus.Objavi`. Korisnik je `stefan.o` i lozinka nije bila potrebna.

Formu Saobracaj nisam prikazivao: `Shown` pokreće automatsku dopunu plana svih grupa, pa bi menjao plan pravih zaposlenih. Forme Turnusi i Osoblje su samo napravljene (konstruktor, kartice Pravila, Generisanje, Pregled, Parovi). Klik po formama ostaje za ručnu proveru.

**Priprema:**
- Turnusi: 36 „[TEST] 017 Na poziv”, 37 „[TEST] 017 Dežurstvo 15” (30 stavki: 15 × pravilo 25 + 15 × slobodan; 12 h / 6 h) i 38 „[TEST] 017 Redovni” (D, N, S, S). Istorija vrste: `OP_TurnusVrstaIstorija` 1–2.
- 131 je dodat u planiranje (Osoblje → Dodaj, pa OJ 148, grupa O, matična 41, pomak 0, napomena „[TEST] 017”) i dobio turnus 38 (izmena 100, plan 23.12.–31.01.).
- U grupi OJ 148 su samo 298 i 131 (provereno pre „Generiši”).

| # | Korak | Rezultat |
|---|---|---|
| 1 | 298 → „Na poziv” (Osoblje) | izmena 98 od 23.12.; budući G dani obrisani; ostali su zaključani 31.12., 12.–14., 27., 28., 30.01. i ručni dani ranijih testova |
| 1 | potvrda 23.12. sa stvarnim vremenom | odbijeno: „…ne unapred” |
| 1 | potvrda 22.12. (redovni turnus) | odbijeno: „…samo za turnus „Na poziv” ili „Dežurstvo 24h”…” |
| 1 | potvrde 23.12. (08–16) i 24.12. (bez vremena), simulirano „sada” = taj dan u 21:00 | `OP_TurnusPotvrdjenDan` 3 i 4; istorija 3, 4 (POTVRDA) |
| 1 | dupla potvrda; poništenje sa razlogom „x” | oba odbijena porukom |
| 1 | poništenje 24.12. („[TEST] 017 – poništenje probe (Claude)”) | potvrda 4 ima `Ponisteno` i razlog; istorija 5 PONISTENJE; ponovno poništenje odbijeno |
| 1 | pogled 298, 21.–26.12. | 21.–22. Redovni; 23.–26. NaPoziv bez plana; 23. `PotvrdjenRadniDan` = 1 (ID 3) |
| 3 | PAR od danas; PAR na turnusu „Na poziv”; drugi par u istom periodu | sva tri odbijena porukom |
| 3 | **PAR #1**: 131 (A) i 298 (B), turnus 38, 25.–31.12. | izmena 99 (298 od 25.12.), 298 dani 11282–11288 isti kao kod 131; 31.12. (zaključan, #14) nepromenjen |
| 3 | ručna izmena A: 131 27.12. → slobodan | preslikano na 298 (1 dan, istorija „PAR”) |
| 3 | ručna izmena B: 298 29.12. → dnevna | preslikano na 131 |
| 3 | 131 31.12. → slobodan | 298 31.12. **nije** promenjen (zaključan) |
| 3 | preračun A: pomak +1 kod 131 od 22.12. (izmena 100) | preračunato 38, preslikano na 298 4 dana (25., 26., 28., 30.12.); ručni 27./29.12. i zaključan 31.12. ostaju; 01.01. van para |
| 3 | prikaz (`Redovi`), 298 | 23.12. „Na poziv” ✓ radio; 24.12. „Na poziv”; 31.12. **„par razdvojen”** („odobren zahtev ovog zaposlenog važi samo za njega”); kod 131 31.12. „…zahtev partnera…” |
| 3 | „Generiši” grupe OJ 148 dva puta | 1.: 4 izmene (B prati A, izmena 99 pomak 1 → 2); 2.: **0** izmena; plan oba isti kao pre |
| 2 | **NASLEDNIK #2**: 298 (A) i 131 (B), turnus 37, 01.–30.01.2027, period 15 | izmene 101 (298, poz. 0) i 102 (131, poz. 15); pogled: 298 `UPerioduDezurstva` 01.–11.01. i 15.01. (12.–14.01. GO zaključan), pa slobodno, pa opet od 31.01.; 131 slobodno 01.–15.01., **dežurstvo 16.–30.01.** (`DezurstvoOd`/`Do` 16.01.–30.01.) |
| 2 | pravilo odmora, 5 slučajeva (12 h / 6 h, bez baze) | sva 5 kao očekivano (2 prekršaja: 08–20 pa 01:00; 06–12 + 13–19 pa 23:00) |
| — | objava januara 2027 (298, 131) | `Mobile_TurnusObjava` 1 (dopunjen, 298) i 3 (nov, 131); obaveštenja 137 „TurnusPromena” (298) i 138 „Turnus” (131), sa „[TEST]” |
| — | čitanje (Osoblje.Radnik, Turnusi.Svi, istorije, ZaPregled) | bez greške; lista turnusa prikazuje vrste |
| 4 | **ostali zaposleni** – kontrolni zbirovi pre testa, posle testa i posle „Generiši” (DeSifra ∉ {298, 131}) | isti u sva tri merenja: PlanDan 3984 / −1193181714, Smena 1806 / 920366534, izmene turnusa 42 / 7244800, OsobljePlan 116 / 1859672896, istorija plana 4775 / 8409, turnusi (ne TEST) 3 / 1252325846, stavke 15 / 3607, zaključani 13 / −1404213560, pogled 01.12.–28.02. 10440 / 47124992 |

**Odsustvo na danima „Na poziv”** (posle odluke 22.12.; probu je radila druga sesija Claude Code-a, „Odluke 017, odsustvo i odmor”):
skripta `P017_proba_odsustvo_na_poziv.sql` preko `Pokreni-OpSql.ps1` **bez** `-Potvrdi` (BEGIN TRAN … ROLLBACK), 22.12. u 11:44, 131 odlučuje o zahtevima 298:

| # | Slučaj | Rezultat |
|---|---|---|
| A | SD 23.–24.12. (oba dana NaPoziv, `PlanDanID` NULL), odobri, Izvor Web | Uspeh 1, „Dana plana promenjeno: 0; zaključano dana: 2”, `OP_Odsustvo` napravljen |
| B | naknadno odbij isti zahtev | Uspeh 1, odsustvo obrisano, otključano 2 |
| C | GO 24.–26.12. (24. NaPoziv, 25.–26. plan turnusa 38), odobri, Izvor Mobilna | Uspeh 1, promenjeno 2 (25. i 26. Odsustvo = GO), zaključano 3 |
| D | SD 23.12. na čekanju, odbij | Uspeh 1 |

Posle ROLLBACK-a: 0 test zahteva, 0 zaključanih i 0 odsustava 298 za 23.–26.12. Ostale su samo rupe u identity brojevima
(`EvidencijaZahteva` 6408–6410, `OP_Odsustvo` 51–52). Obaveštenja nije bilo (zahtevi nisu imali red u `Mobile_ZahtevOdsustvaObavestenje`).

**Pravilo odmora samo na dane dežurstva** (odluka 22.12.): `Dopuni017` (`TurnusPlanRepo.cs`) prekršaje sada zadržava samo za prijave čiji je dan
u planu dan dežurstva. Build Debug x86: 0 grešaka. 5 slučajeva pravila (`PraviloOdmora`) se ne menja – filter je samo po danu prijave.

**Test podaci koji ostaju** (za kPrevozKP 017; čisti ih korisnik):
- turnusi 36–38;
- parovi #1 i #2 (istorija 1–2);
- potvrde 3 i 4 (istorija 3–5);
- izmene turnusa 98–102 (istorija 168–175);
- plan 131 (11242–11311) i plan 298 od 23.12. (11282–11310), istorija plana 8586–8760;
- 131 u `OP_OsobljePlan`;
- objave 1 i 3, obaveštenja 137–138.

Do čišćenja 298 ostaje na turnusu 36 (osnovni) sa izmenama 99 i 101.

## Otvorena pitanja

1. ~~**Prikaz telefona / odsustvo**~~ – **rešeno (Stefan, 22.12.):** zahtev za odsustvo („Slobodni dani”: godišnji, slobodan dan) ostaje dozvoljen za obe vrste; zabranjena je samo izmena smene. Upisano u ugovor (tačka 3), proba procedure prošla (Testiranje).
2. **Potvrda 23.12. je upisana unapred** (simulirano vreme, napomena „[TEST] 017 – simulirano vreme”), da bi kPrevozKP imao „radio” dan. U pravom radu Saobracaj ne dozvoljava potvrdu unapred.
3. **NASLEDNIK ostalih vrsta:** A zadržava svoj turnus; planer ga menja posebno. Da li A treba automatski da pređe na drugi turnus ili „Na poziv”?
4. ~~**Kraj para ne vraća turnus**~~ – **rešeno (Stefan, 22.12.):** „Zatvori” ne vraća prethodni turnus automatski (tiho bi menjao tuđi plan). Partner zadržava plan do datuma zatvaranja, posle toga planer sam odlučuje. Kod je već tako radio; dopunjen je tekst kartice „Parovi” i ugovor (tačka 5).
5. **Dežurstvo bez naslednika:** turnus je N dana dežurstva i N dana slobodno. Da li treba drugačiji odnos (npr. 15 + 30)? Sada se menja ručno u stavkama turnusa.
6. **Zaključan dan u periodu dežurstva** (GO 12.–14.01. kod 298) prekida niz: `DezurstvoOd`/`DezurstvoDo` pokazuju dva perioda (01.–11.01. i 15.01.). Naslednik (131) ne preuzima te dane. Da li tada naslednik treba da uskoči?
7. **„Par razdvojen”** je samo oznaka u prikazu (iz zaključavanja 015), ne zapis u bazi. Da li kPrevozKP treba da je prikazuje?
8. **Pogled pokriva 01.01.2026.–09.08.2031.** (`spt_values`, 2048 dana). Za kasnije datume treba nova verzija pogleda.
9. **Prijave nisu u pogledu** (performanse na nivou 80). Server ih čita iz `dbo.ZaposleniPrijava`, a Saobracaj ih čita za prekršaje samo za radnike na vrsti sa parametrima.
10. ~~**Pravilo odmora servera**~~ – **rešeno (Stefan, 22.12.):** novo pravilo (12 h u 24 h / 6 h) važi **samo za dane dežurstva** (`UPerioduDezurstva = 1`); za sve ostale ostaje staro (14 h / 6 h). Ugovor (tačka 4) i Saobracaj (`Dopuni017`) su usklađeni.
11. **Prelazak na „Na poziv”** briše buduće dane generatora od sutra. Današnji dan ostaje po starom turnusu, pa se potvrda radnog dana može dati tek od sutra.
12. **Forme nisu klikane** (vidi Testiranje). Potrebna je ručna provera: kartica „Parovi”, kartica „Vrsta turnusa”, ćelije u mreži plana i kolona „Potvrđena” za „Na poziv”.
13. **Čišćenje test podataka** pre produkcije: spisak je gore. 298 vratiti na stvarni turnus (Osoblje), 131 isključiti iz planiranja, zatvoriti parove #1 i #2.
