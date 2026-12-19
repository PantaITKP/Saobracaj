# Ugovor: odluka o zahtevima zaposlenih i zaključani dani (Saobracaj ↔ kPrevozKP)

Verzija: 015, 18.12.2026. Šema: skripta `Saobracaj/Planiranje/SQL/OP_080_Odluke_u_procedurama_i_zakljucavanje.sql`,
izvršena na Perftech_Beograd 18.12.2026. u 20:20 (proba, pa `-Potvrdi`).

Saobracaj od 015 odlučuje samo kroz ove dve procedure. Server (telefon, web) ih poziva isto, pa je logika jedna. Server ne piše sam
status zahteva, `OP_Odsustvo`, plan, istoriju, zaključavanje ni obaveštenje o odluci: sve to radi procedura.

## 1. Procedure

### 1.1 `planiranje.OP_OdluciZahtevOdsustva` – slobodan dan, godišnji, ostalo (`dbo.EvidencijaZahteva`)

| Parametar | Tip | Značenje |
|---|---|---|
| `@ZahtevID` | int | `dbo.EvidencijaZahteva.ID` |
| `@Odluka` | int | `2` = odobri, `1` = odbij. Odbijanje odobrenog zahteva je **naknadno odbijanje**. |
| `@OdlucioDeSifra` | int | DeSifra onoga ko odlučuje. Mora biti `dbo.Delavci.DeOdobrava` zaposlenog. |
| `@Napomena` | nvarchar(250) = NULL | Razlog za zaposlenog. Pri odbijanju je obavezan (najmanje 3 znaka) i ide u obaveštenje i u `EvidencijaZahteva.Napomena`. Pri odobrenju se ne šalje (NULL); napomena zahteva ostaje. |
| `@Izvor` | nvarchar(20) = 'Saobracaj' | `'Saobracaj'`, `'Mobilna'` ili `'Web'`. Upisuje se u istoriju plana (kolona `Forma`). |
| `@Korisnik` | nvarchar(100) = NULL | Ko je odlučio (istorija, `Izmenio`, `OdlukuJavio`). NULL = `dbo.Korisnici.Korisnik` nadređenog. Predlog za server: korisničko ime prijave (`panta`). |
| `@TestOznaka` | bit = 0 | `1` = tekst obaveštenja počinje sa „[TEST] ”. |
| `@OutUspeh`, `@OutPoruka`, `@OutNotifikacijaID`, `@OutDanaPromenjeno` | OUTPUT | Isto što i vraćeni red. Služe samo pozivaocu u T-SQL-u (u `INSERT … EXEC` procedura ne može da radi). Server ih ne mora slati. |

### 1.2 `planiranje.OP_OdluciZahtevTurnusa` – izmena smene (`planiranje.Mobile_TurnusZahtev`)

| Parametar | Tip | Značenje |
|---|---|---|
| `@ZahtevID` | int | `Mobile_TurnusZahtev.ID` |
| `@Odluka` | char(1) | `'O'` = odobri, `'N'` = odbij. Odbijanje odobrenog zahteva je **naknadno odbijanje**. |
| `@OdlucioDeSifra` | int | Mora biti `dbo.Delavci.DeOdobrava` zaposlenog (ne više planer koji je objavio turnus). |
| `@Napomena` | nvarchar(1000) = NULL | Pri odbijanju obavezna (najmanje 3 znaka): ide u `NapomenaOdluke` i u obaveštenje. |
| `@Izvor`, `@Korisnik`, `@TestOznaka` | | Isto kao u 1.1. |
| `@PraviloDanID` | int = NULL | Pravilo dana kojim se odobrava. **Server šalje NULL**: procedura sama bira pravilo kao Saobracaj (`MobilniTurnus.PravilaZaZahtev`). Ako postoji više jednako dobrih pravila, odobrenje se odbija porukom (tačka 3) i bira se u Saobracaju. |
| `@Varijanta` | char(1) = NULL | `'A'` / `'B'` samo uz `@PraviloDanID` pravila „dan ili noć”. Server šalje NULL. |
| `@Out…` | OUTPUT | Kao u 1.1. |

### 1.3 Poziv

- `CommandType.StoredProcedure`, imenovani parametri. Procedura vraća **tačno jedan red**:

  | Kolona | Tip | Značenje |
  |---|---|---|
  | `Uspeh` | bit | `1` = odluka upisana, `0` = ništa nije upisano |
  | `Poruka` | nvarchar | Pri uspehu opis za korisnika (šta je urađeno, ID obaveštenja); pri neuspehu tekst greške za korisnika (tačka 3) – prikazati ga takvog kakav jeste |
  | `NotifikacijaID` | int NULL | `dbo.Notifikacije.ID` poslatog obaveštenja (NULL ako ga nije bilo) |
  | `DanaPromenjeno` | int | Broj promenjenih redova `OP_TurnusPlanDan` |

- **Poslovna greška ne baca SQL izuzetak**: dolazi kao red sa `Uspeh = 0`. SQL izuzetak znači tehnički kvar (veza, prava).
- **Transakcija:** bez spoljne transakcije procedura otvara svoju (sve ili ništa). U spoljnoj transakciji koristi savepoint: pri neuspehu
  vraća samo svoj deo, spoljna transakcija ostaje upotrebljiva (procedura interno radi sa `XACT_ABORT OFF`).
- **Test režim:** procedura ne čita `Lozinke.config` niti podešavanja servera. Ograničenje na 298 i 131 sprovodi pozivalac
  (Saobracaj `KpServer:TestSamoZaposleni`, server svoje podešavanje), a pozivalac šalje i `@TestOznaka`.

## 2. Šta procedura radi (u jednoj transakciji)

### 2.1 Odsustvo

| Odluka | Upis |
|---|---|
| Odobri (zahtev čeka, Status 0) | `dbo.UpdateEvidencijaZahteva` (Status 2, Odobrio); red `planiranje.OP_Odsustvo` sa napomenom „Zahtev #N” (+ `OP_OdsustvoIstorija` UNOS), osim kada se period preklapa sa drugim potvrđenim odsustvom ili bolovanjem (tada se red ne pravi, a poruka to kaže); dani plana dobijaju oznaku odsustva (`OP_TurnusPlanDan.Odsustvo`, istorija `PRERACUN` / `ODSUSTVO`, `Forma` = `@Izvor`, Razlog „Odobren zahtev #N: …”); smene (`OP_Smena`) se usklađuju; **svi dani perioda se zaključavaju**; obaveštenje `OdsustvoOdgovor`. |
| Odobri već odobren zahtev bez reda u `OP_Odsustvo` (odobren pre 010) | Samo dopuna: red „Zahtev #N”, dani, zaključavanje. Bez novog obaveštenja. |
| Odbij zahtev koji čeka | Status 1 i napomena; obaveštenje. Plan se ne menja. |
| Naknadno odbij odobren (Status 2) | Status 1; vezani red „Zahtev #N” se briše (`OP_OdsustvoIstorija` BRISANJE); dani dobijaju oznaku po preostaloj evidenciji, smene se vraćaju; **dani se otključavaju** (`Otkljucano`, `OtkljucaoDeSifra`); obaveštenje. |

Red `planiranje.Mobile_ZahtevOdsustvaObavestenje` zahteva dobija `OdlukaStatus`, `OdlukaJavljena`, `OdlukuJavio` i `OdlukaNotifikacijaID`.
Zato tok servera koji javlja odluke donete mimo njega (gleda `OdlukaJavljena`) ne šalje drugo obaveštenje. Ako za zahtev nema tog reda
(stariji zahtev, nije stigao preko servera), status se upisuje, a obaveštenje se ne šalje (poruka to kaže).

Tekst obaveštenja (`dbo.Notifikacije`, `VrstaObavestenja = 'OdsustvoOdgovor'`, `Putanja = 'kp://odsustvo-zahtev/<ID>'`, `Korisnik` = DeSifra zaposlenog,
`Kreirao` = nadređeni):
- „Zahtev za slobodan dan 24.01. je odobren.” (godišnji: „godišnji odmor od 12.01. do 14.01.”; više slobodnih: „slobodne dane od … do …”)
- „Zahtev za … je odbijen: <napomena>”
- „Odobreni zahtev za … je naknadno odbijen: <napomena>”

### 2.2 Izmena smene

| Odluka | Upis |
|---|---|
| Odobri (Status C) | Dan plana dobija izabrano pravilo (Tip, Od, Do, `PromenioUloga = 'R'`), istorija `PROMENA` sa Razlogom „Zahtev zaposlenog #N: <razlog>” i `Forma` = `@Izvor`; smena se usklađuje; **dan se zaključava**; Status O; obaveštenje `TurnusOdgovor`. |
| Odbij (Status C) | Status N, `NapomenaOdluke`; obaveštenje. Plan se ne menja. |
| Naknadno odbij (Status O) | Dan se vraća na stanje iz poslednje istorije `PROMENA` tog zahteva (istorija `VRATI`, Razlog „Naknadno odbijen zahtev zaposlenog #N: <napomena>”); smena se vraća; **dan se otključava**; Status N; obaveštenje. |

`Mobile_TurnusZahtev` dobija `Odlucio`, `OdlucioKorisnik`, `Odluceno`, `NapomenaOdluke` i `OdgovorJavljen`. Obaveštenje: `VrstaObavestenja = 'TurnusOdgovor'`,
`Putanja = 'kp://turnus-zahtev/<ID>'`, tekst „Zahtev za 15.01. (dnevna → noćna) je odobren.”, „… je odbijen: <napomena>”,
„Odobreni zahtev za 15.01. (dnevna → noćna) je naknadno odbijen: <napomena>”.

## 3. Poruke grešaka (`Uspeh = 0`)

Zajedničke:
- „Niste nadređeni ovom zaposlenom.” – `@OdlucioDeSifra` nije `DeOdobrava` zaposlenog (i kada je NULL).
- „Zahtev #N ne postoji.”, „Zahtev #N je već odbijen.”, „Zahtev #N je već odobren.”
- „Za odbijanje je obavezna napomena za zaposlenog (najmanje 3 znaka).”
- „Izvor mora biti Saobracaj, Mobilna ili Web.”
- „dd.MM.yyyy.: Dan je zaključan: odobren zahtev #M (nadređeni Ime Prezime). Menja se samo naknadnim odbijanjem zahteva.” – odobrenje bi
  promenilo dan koji je zaključao drugi odobren zahtev (kod izmene smene bez datuma na početku).

Odsustvo:
- „Odluka mora biti 2 (odobri) ili 1 (odbij).”, „Zahtev #N ima nepoznat status X.”
- Greška iz plana, npr. dan potvrđen (`V`) u periodu.

Izmena smene:
- „Odluka mora biti O (odobri) ili N (odbij).”
- „Zahtev #N više ne čeka (zaposleni ga je povukao).”, „Zahtev #N više ne čeka. Osvežite spisak.”, „Zahtev #N je u međuvremenu promenjen. Osvežite spisak.”
- „Zahtev #N: Slobodan dan se traži kroz zahtev za odsustvo. Zahtev može samo da se odbije.”
- „Dan nema red u planu turnusa – zahtev se ne može odobriti (odbijte ga uz napomenu).”
- „Dan je zaključan (prošao je ili je smena već počela) – zahtev se ne može odobriti. Odbijte ga uz napomenu.”
- „Dan je potvrđen – prvo skinite potvrdu smene (Osoblje ili Turnusi), pa ponovo odobrite.” (naknadno: „…, pa ponovo odbijte.”)
- „Dan je prošao ili je smena već počela – naknadno odbijanje više ne može da vrati dan.”
- „Za zahtev #N postoji više mogućih smena (n) – izaberite smenu u Saobracaju („Zahtevi zaposlenih”).”
- „Nema aktivnog pravila dana tipa „noćna” …”, „Izabrano pravilo nema dnevnu ni noćnu smenu za ovaj dan.”,
  „Smena dd.MM. HH:mm bi već počela – izaberite drugi dan ili pravilo.”
- uz `@PraviloDanID`: „Pravilo dana ne postoji ili nije aktivno (osvežite prikaz).”, „Za pravilo „dan ili noć” izaberite dnevnu ili noćnu (varijanta A ili B).”

## 4. Ko sme da odlučuje (prikaz dugmadi)

Dugmad „Odobri” / „Odbij” prikazati samo kada je prijavljeni zaposleni nadređeni podnosioca:
`SELECT 1 FROM dbo.Delavci WHERE DeSifra = <podnosilac> AND DeOdobrava = <prijavljeni DeSifra>`.
Procedura to proverava i sama, pa je prikaz samo pomoć. Naknadno odbijanje nudi se za odobrene zahteve
(odsustvo `Status = 2`, izmena smene `Status = 'O'`), uz obavezan razlog.

## 5. Zaključani dani

- **Tabela:** `planiranje.OP_TurnusPlanDanZakljucan` (`ID`, `DeSifra`, `Datum` date, `ZahtevVrsta` 'odsustvo' | 'turnus', `ZahtevID`, `ZakljucaoDeSifra`,
  `Zakljucano`, `Otkljucano`, `OtkljucaoDeSifra`). Aktivan red = `Otkljucano IS NULL`; najviše jedan aktivan red po radniku i danu. Redovi se ne brišu.
- **Pogled za čitanje:** `planiranje.OP_vTurnusPlanDanZakljucan` – samo aktivni redovi, sa kolonama `ID, DeSifra, Datum, ZahtevVrsta, ZahtevID,
  ZakljucaoDeSifra, Nadredjeni` („Ime Prezime”), `Zakljucano, Poruka` (isti tekst koji Saobracaj prikazuje).
- **Telefon i web** označavaju kao zaključane tačno dane iz pogleda:
  `SELECT Datum, ZahtevVrsta, ZahtevID, Nadredjeni, Poruka FROM planiranje.OP_vTurnusPlanDanZakljucan WHERE DeSifra = @ja AND Datum BETWEEN @od AND @do`.
  Predlog prikaza: katanac na danu kalendara i tekst iz `Poruka`. Sa `ZahtevVrsta`/`ZahtevID` dan vodi na zahtev
  (`kp://odsustvo-zahtev/<ID>` ili `kp://turnus-zahtev/<ID>`).
- **Značenje:** dan je odobren zahtevom i u Saobracaju se ne menja ni ručno („Promeni u”, „Vrati na plan”, pomeranje turnusa, gantogram,
  unos/brisanje odsustva na Osoblju) ni preračunom, generatorom i usklađivanjem. Menja se samo naknadnim odbijanjem tog zahteva
  (procedura iz tačke 1, isti nadređeni). Nov zahtev zaposlenog za zaključan dan se može poslati, ali ga procedura neće odobriti
  (poruka iz tačke 3); server može dan odmah da prikaže kao zaključan i da ne nudi zahtev.
- Zaključavanje je vezano za radnika i dan, ne za red plana: važi i kada se plan ponovo generiše.

## 6. Prava naloga servera

Procedure i pogled su u šemi `planiranje`. Nalog sa kojim server radi mora da ima `EXECUTE` na obe procedure i `SELECT` na pogled
(ako prava nisu data na nivou šeme). Procedure same pozivaju `dbo.UpdateEvidencijaZahteva` i `dbo.InsertNotifikacije`.
