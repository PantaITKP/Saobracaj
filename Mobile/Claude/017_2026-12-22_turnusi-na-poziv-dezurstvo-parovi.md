# 017 – Saobracaj: nove vrste turnusa (Na poziv, Dežurstvo 24h) i Parovi (par, naslednik)

Datum: 22.12.2026.
Status: **prompt spreman**. **Ti radiš prvi**: kPrevozKP 017 čeka tvoj ugovor `Mobile/UGOVOR_turnusi_vrste.md`.
Repo: **Saobracaj**, folder `C:\Users\Stefan\source\repos\Saobracaj_mobile`, grana `mobile`.

> **Jezik:** sve na srpskom (latinica): odgovori, komentari, dokumentacija.

---

## Početak u novom razgovoru (pročitaj prvo)

Ovo je **nov razgovor**. Prethodni Code-ovi su uradili dorade 007–015, a sve je na `master`-u.

**Gde si:**
- `CLAUDE.md` u korenu je za **agenta CimProvera**, ne za ovaj posao. Agente i `Saobracaj.Common` ne diraš.
- Radiš u worktree-u `C:\Users\Stefan\source\repos\Saobracaj_mobile`, grana **`mobile`**. Glavni folder `C:\Users\Stefan\source\repos\Saobracaj` (grana `novi-izgled`) i folderi `Saobracaj_wt_*` se ne diraju.
- Posle svakog commita: `git push origin mobile:master` (samo fast-forward, bez `--force`).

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
5. Popuni „Izmene”, „Testiranje” (ID-jevi) i „Otvorena pitanja” i promeni Status. Ovaj fajl dodaj u commit `[mobile]`, pa `master`.

---

## Izmene

_(popunjava Claude Code)_

## Testiranje

_(popunjava Claude Code)_

## Otvorena pitanja

_(popunjava Claude Code)_
