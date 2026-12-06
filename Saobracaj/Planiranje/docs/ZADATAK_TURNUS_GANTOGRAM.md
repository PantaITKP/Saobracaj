# Zadatak za izradu u VS Code (Claude Code): turnus po obrascu, premeštaj po periodu i gantogram kao editor

Projekat: `Saobracaj` (WinForms, .NET Framework), folder `Saobracaj\Saobracaj\Planiranje`.

Pre rada pročitaj, ovim redom:
1. `docs/SPECIFIKACIJA_PLANIRANJE.md`: pravilo 8.8 (smene iz turnusa), odeljak 13 (vremena 07–19 i 19–07), odeljak o Doradi 2 (Osoblje i kvalifikacije).
2. `docs/PLAN_RAZVOJA_OP.md`: odeljak 9b.
3. Ovaj dokument do kraja.

Postojeći kod koji se menja ili koristi:
- `Pravila/Turnusi.cs` i `Podaci/TurnusiRepo.cs`
- `Podaci/OsobljeRepo.cs` i `Podaci/OdsustvaRepo.cs`
- `Kontrole/GanttPanel.cs`
- `Forme/frmOPGanttTaskova.cs`, `Forme/frmOPOsoblje.cs` i `Forme/frmOPTurnusi.cs`
- `Pravila/PonudaOsoblja.cs`
- `Pravila/XlsxCitac.cs` i `Pravila/Latinica.cs`

Kako izgleda i kako se ponaša gotov ekran vidi se u interaktivnom prototipu: https://claude.ai/artifact/TFxZLjxRhPGgR1Trou3ACU
Celo obrazloženje je u predlogu: https://claude.ai/artifact/38GCPDURwAsmga35m4LL88
Oba linka su samo za ideju. Pravila u ovom dokumentu imaju prednost.

## 0. Pravila rada

- **Baza.** Koristi `WindowsFormsApplication1.Properties.Settings.NedraConnectionString`. Lozinku ne upisuj ni u kod, ni u dokumente, ni u komentare. Za razvoj koristi nalog sa najmanjim pravima (ne `sa`).
- **Šta se ne dira.** Ništa se ne upisuje u `dbo`. Sve nove tabele idu u šemu `planiranje`.
- **Ustaljena pravila Planiranja:**
  - `BaseForm`, izgled u `*.NoviIzgled.cs`, `PraviloPristupa`;
  - pristup bazi preko `Db.*` u repozitorijumima;
  - SQL u novoj idempotentnoj skripti (UTF-8 sa BOM, isto zaglavlje kao `OP_013`);
  - nove `.cs` datoteke dodaj u `Saobracaj.csproj`.
- **Izmene na postojećem kodu** svedi na minimum i ne briši tuđe izmene. Pre rada proveri `git status` i `git diff`.
- **`GanttPanel`** koristi i gantogram Taskova. Sve novo ponašanje kontrole mora da bude **isključeno dok ga forma ne uključi** (svojstvo `UrediSmene`, ispod), da se gantogram Taskova ne promeni.
- **Redosled pokretanja skripti.** Skripte prvo pokreni na probnoj bazi. Na radnoj bazi ih pokreće korisnik.

## 1. Podaci iz primera (Excel turnusa mašinovođa)

Ovo je izvor istine za generator i za uvoz. Primer je tabela `NOVEMBAR__2026_OJ.xlsx`; putanju traži od korisnika.

**Izgled tabele:**
- Tabela ima blokove po stanicama. Svaki blok počinje redom sa nazivom stanice i mesecom („RUMA“, „NOVEMBAR – 2026.“). Sledi red sa nazivom uloge („Mašinovođe“ ili „Pomoćnici mašinovođe“) i brojevima dana 1–30/31.
- Svaki radnik zauzima **dva reda**. Ime je u prvom redu, a kolona levo od imena je „položene serije“ (npr. `647, 647-100, 667` ili `sve dizel serije`).
- Desno je kolona „Ukupno“ = `SUM(…)/12`.
- Levo od tekućeg meseca su kolone 25–30 prethodnih meseci. One služe za nastavak, pa ih uvoz ignoriše.

**Šta znače ćelije** (ciklus od 4 dana):

| Dan ciklusa | Gornji red | Donji red | Smena u bazi |
|---|---|---|---|
| d | 12 | | `DNEVNA` 07:00–19:00, Datum = d |
| d+1 | | 6 | `NOCNA` 19:00–07:00 (sutradan), Datum = d+1 |
| d+2 | 6 | | kraj noćne; nema zapisa za ovaj dan (SLOBODAN) |
| d+3 | | | SLOBODAN |

**Raspored po stanicama.** Svaka stanica ima radnike u sve 4 faze ciklusa: Niš 1/1/1/1, Ruma 2/2/1/2, Beograd 3/2/3/3, Zrenjanin 5/4/5/5. Zato je svaki dan pokriven jednom dnevnom i jednom noćnom smenom.

**Faza radnika** = datum prve dnevne smene (prvi dan sa `12` u gornjem redu). Ciklus teče i preko granice meseca: Jevtić Dragan ima dnevnu 29.10, pa sledeću 2.11.

**Tekst u ćelijama:**
- `G.O.`, `GODIŠNJI ODMOR`, `slava` i `L.P.` su odsustva i pregledi. Oni se vode u tabeli Odsustva (`OP_vOdsustvo`) i **ne uvoze se** kao smene. Uvoz ih samo navodi u izveštaju.
- Jedan red može imati dva imena, npr. `Mrkić Đorđe /Radošev Dušan`. Uvoz takav red ne razrešava sam, već traži ručni izbor.

**Pravila koja je potvrdio korisnik:**
- Dnevna smena je 07–19, a noćna 19–07.
- Posle slave ili lekarskog pregleda smenu pokriva **neko drugi**. Ciklus osobe se ne pomera.
- Odsustvo ne menja fazu: radnik se posle odmora vraća u istu fazu (Romanović Zlatko, G.O. 2.–23.11, vraća se 25.11).
- Pomoćnik mašinovođe se raspoređuje **nezavisno** od mašinovođe, sa svojim fazama i svojom pokrivenošću.
- Odmori, slave, slobodni dani i bolovanja dolaze iz drugih tabela (`OP_vOdsustvo`); gantogram ih samo prikazuje.
- Pregledači kola, vozovođe i manevristi nemaju turnus. Oni su raspoloživi ceo dan osim kad su odsutni, a rade po taskovima.

## 2. SQL: `SQL/OP_053_TurnusObrazacPremestaj.sql`

Skripta mora da bude idempotentna: svaki korak počinje proverom `IF COL_LENGTH(...) IS NULL` ili `IF OBJECT_ID(...) IS NULL`.

### 2.1 Obrazac turnusa
- Dodaj kolonu `OP_Turnus.Obrazac nvarchar(60) NULL`: oznake dana odvojene zarezom, `D` = dnevna, `N` = noćna, `-` = slobodan, npr. `D,N,-,-`.
- Dodaj CHECK: dozvoljeni su samo `D`, `N`, `-` i zarez, najviše 31 dan.
- Ako ne postoji, dodaj turnus sa ovim vrednostima:
  - Naziv = `Dan 07–19 / noć 19–07 / 2 slobodna`
  - Pocetak = `07:00`
  - TrajanjeMin = `720`
  - DanaRada = 2, DanaOdmora = 2 (zbog CHECK-a i starih ekrana)
  - Nocna = 0
  - Obrazac = `D,N,-,-`

### 2.2 Ručne izmene smena
- Dodaj u `OP_Smena` kolone `Razlog nvarchar(200) NULL` i `UmestoDeSifra int NULL`. `UmestoDeSifra` beleži zamenu: radnik radi umesto nekoga.
- Ručna izmena ostaje kao do sada: `Izvor = N'RUCNO'`, i ponovno generisanje je ne dira (pravilo 8.8).
- `UX_OP_Smena (DeSifra, Datum)` ostaje: jedan radnik ima najviše jednu smenu koja počinje u danu.

### 2.3 Premeštaj u drugu stanicu po periodu
Napravi tabelu `planiranje.OP_OsobljeStanica`:

| Kolona | Tip | Napomena |
|---|---|---|
| ID | int IDENTITY PK | |
| DeSifra | int NOT NULL | FK → `OP_OsobljePlan(DeSifra)` ON DELETE CASCADE |
| StanicaID | int NOT NULL | FK → `OP_Stanice(ID)` |
| Od | date NOT NULL | |
| Do | date NULL | prazno = do daljeg; CHECK `Do IS NULL OR Do >= Od` |
| Vrsta | nvarchar(10) NOT NULL | CHECK `IN (N'PREMESTAJ', N'TEREN')` |
| Napomena | nvarchar(300) NULL | |
| Kreirao | nvarchar(50) NOT NULL | DEFAULT `SUSER_SNAME()` |
| Kreirano | datetime2(0) NOT NULL | DEFAULT `SYSDATETIME()` |

Dodaj indeks `IX_OP_OsobljeStanica_Osoba (DeSifra, Od, Do)`.

**Funkcija `planiranje.OP_fMaticnaNaDan(@DeSifra int, @Datum date) RETURNS int`:**
1. Ako postoji zapis iz `OP_OsobljeStanica` koji pokriva taj dan, vrati njegovu `StanicaID`.
2. Inače vrati `OP_OsobljePlan.MaticnaStanicaID`.

Napravi i inline TVF za period, za brzo čitanje na gantogramu. Primer: `planiranje.OP_fMaticnaPeriod(@od date, @do date)`, koji vraća `(DeSifra, Datum, StanicaID, Vrsta)`; `Vrsta` je NULL kad važi stalna matična.

**Jednokratni prenos postojećeg terena.** Za svakog sa `Teren = 1` i `TerenStanicaID IS NOT NULL` koji još nema zapis upiši `TEREN` od danas, bez kraja. Kolone `Teren` i `TerenStanicaID` ostaju, zbog starog koda.

## 3. Generator: `Pravila/Turnusi.cs` i `Podaci/TurnusiRepo.cs`

- Dodaj `Obrazac` u `TurnusPodaci` i u upit u `TurnusiRepo.GenerisiSmene` i `TurnusiRepo.Svi`.
- **Kad `Obrazac` postoji:**
  - n = broj oznaka;
  - indeks = `((d − Od) mod n + n) mod n`, gde je `Od` = `OP_OsobljeTurnus.Od` (početak ciklusa = prva dnevna);
  - `D` → `DNEVNA`, od = d + `Pocetak`, do = od + `TrajanjeMin`;
  - `N` → `NOCNA`, od = d + `Pocetak` + `TrajanjeMin` (07:00 + 12 h = 19:00), do = od + `TrajanjeMin`;
  - `-` → `SLOBODAN`.
- **Kad `Obrazac` nema**, sve ostaje kao danas (`JeRadni`, `DanaRada`/`DanaOdmora`).
- `frmOPTurnusi`: dodaj polje „Obrazac“ (tekst, npr. `D,N,-,-`) sa proverom formata i kratkim objašnjenjem ispod.
- Dopuni pravilo 8.8 u `SPECIFIKACIJA_PLANIRANJE.md` kao novo pravilo **8.8a Obrazac turnusa**.

## 4. Uvoz turnusa iz Excela

Dodaj dugme „Uvoz iz Excela“ na `frmOPTurnusi`. Čita se pomoću `XlsxCitac`.

1. Prepoznaj blokove. Stanica je red sa mesecom u ćeliji desno od naziva. Uloga je red „Mašinovođe“ / „Pomoćni(c)i mašinovođe“ / „MAŠINOVOĐA“; pazi na greške u kucanju u tabeli: „Pomoćnoci“, „seruje“.
2. Prepoznaj kolone dana preko reda sa brojevima 1…31 posle reda uloge. Uzmi **poslednji** (tekući) mesec u listu; blokovi 25–30 levo su prethodni meseci.
3. Za svakog radnika:
   - Upari ime sa `OP_vOsoblje`. Normalizuj razmake, velika i mala slova i latinicu preko `Latinica`. Ime u Excelu je „Prezime Ime“, isto kao u `Delavci`. Nesigurno ili višestruko poklapanje ide na ručni izbor.
   - Faza: `Od` = datum prve ćelije sa `12` u gornjem redu.
   - Proveri ceo mesec prema obrascu `D,N,-,-` od tog `Od`. Odstupanja nabroj u izveštaju, ali ih ne upisuj kao smene. Na primer, kod Nikolić Marka 24.–25.11 postoji dodatna noćna, jer je menjao Stamenkovića.
   - Uporedi „položene serije“ sa kvalifikacijama osobe i razlike samo prijavi.
   - Uporedi stanicu bloka sa `MaticnaStanicaID` i razliku samo prijavi.
4. Pre upisa prikaži pregled u tabeli sa kolonama: Stanica, Uloga, Ime iz Excela, Osoba u bazi, Od (faza), Turnus, Status (Prepoznat / Nesiguran / Nije nađen), Odstupanja.
5. „Upiši“ za izabrane redove poziva `TurnusiRepo.Dodeli(deSifra, turnusObrazacId, Od, null)`, pa `GenerisiSmene` za tekući i sledeći mesec.
6. Prihvatanje: posle uvoza novembarske tabele, generisani novembar se poklapa sa Excelom za sve radnike, osim nabrojanih odstupanja i odsustava.

## 5. Premeštaj po periodu: repozitorijum i ekran Osobe

- Novi `Podaci/OsobljeStanicaRepo.cs` sa ovim metodama:
  - `ZaOsobu(deSifra)`
  - `Dodaj(deSifra, stanicaId, od, do, vrsta, napomena)`: u transakciji skraćuje ili deli preklopljene periode iste osobe, kao `TurnusiRepo.Dodeli`;
  - `Obrisi(id)`
  - `MaticnaZaPeriod(od, do)`: vraća `Dictionary<(int DeSifra, DateTime Datum), int StanicaID>` iz TVF-a.
- `frmOPOsoblje`, tab Osobe: za izabranu osobu dodaj malu tabelu perioda (stanica, od, do, vrsta, napomena) i dugmad Dodaj / Obriši, po uzoru na dodelu turnusa.
- **Svuda gde datum ima smisla, matična stanica se računa „na dan“.** Pronađi upotrebe `MaticnaStanicaID`, `MaticnaID`, `TerenStanicaID`, `TerenID` i `SamoDomicilna` (najmanje u `PonudaOsoblja.cs`, `OsobljeRepo.cs` i `frmOPGanttTaskova.cs`). Gde se nešto računa za konkretan datum ili termin, koristi matičnu na taj dan. Posebno:
  - „Samo domicilna“ važi za matičnu na dan: dok je radnik premešten, domicilna mu je nova stanica;
  - filter „Stanica“ na tabu Osobe i na gantogramu („matična ili stanica na terenu“) obuhvata osobu ako joj je matična na bilo koji dan prikazanog perioda jednaka izabranoj.

## 6. Gantogram kao editor

### 6.1 `Kontrole/GanttPanel.cs`
Sve iz ovog odeljka radi samo kad je `UrediSmene = true`.

**Promene na `GanttTraka`:**
- `bool Pomerljiva` (smene i periodi stanice da, odsustva iz `dbo` ne);
- `bool Razvlacljiva`;
- `string Izvor` (T / R), da se crta mala oznaka u traci.

**Mišem:**
- **Premeštanje:** hvatanje trake van ivica pomera traku levo-desno (vreme) i gore-dole (drugi red). Postojeći `PrevucenaTraka` ostaje za gantogram Taskova.
- **Razvlačenje i sužavanje:** hvatanje ivice (6 px, `Theme.Dp`) menja `Od` ili `Do`. Kursor je `SizeWE`.
- **Lepljenje:** u prikazu „Po satima“ na 15 min, u dnevnom prikazu na 1 h. Sa Alt bez lepljenja. Sa Shift na ceo dan, za periode stanice.
- **Senka i opis tokom vučenja:** dok se vuče, crta se senka nove pozicije. ToolTip pokazuje `dd.MM. HH:mm – dd.MM. HH:mm (n h)` i ime novog radnika kad se menja red.
- **Kopija:** Ctrl pri puštanju pravi kopiju umesto premeštanja.
- **Nova traka:** prevlačenje po praznom delu reda pravi novu traku. Dvoklik na prazno = nova dnevna 07–19 tog dana.

**Izbor i tastatura:**
- Ctrl+klik dodaje traku u izbor.
- Strelice levo-desno pomeraju izabrane trake za jedan korak lepljenja.
- Delete ukida izabrane trake.

**Novi događaji** (kontrola ništa ne upisuje sama):
- `IzmenjenaTraka(GanttTraka t, int? noviRed, DateTime noviOd, DateTime noviDo, bool kopija)`
- `NovaTraka(int redKljuc, DateTime od, DateTime doVreme)`
- `ObrisaneTrake(IList<GanttTraka>)`
- `DesniKlikPrazno(int redKljuc, DateTime vreme, Point ekran)`

### 6.2 `Forme/frmOPGanttTaskova.cs` (prikaz osoblja)
Uključi `UrediSmene` samo u prikazu osoblja. Upis ide preko novog `Podaci/SmeneRepo.cs` (ili proširenja `TurnusiRepo`), uvek u transakciji.

**Pravila upisa** (jedna smena po osobi po danu početka, `UX_OP_Smena`):
- **Pomeranje ili promena trajanja kod istog radnika:**
  - zapis dobija novo `Od`/`Do`, `Datum = Od.Date`, `Izvor = RUCNO` i `Razlog`;
  - ako je dan početka promenjen, stari dan postaje `SLOBODAN` / `RUCNO`;
  - ako na novom danu već postoji `TURNUS` ili `SLOBODAN`, prepisuje se;
  - ako tamo već postoji `RUCNO` smena, pitaj korisnika pre upisa.
- **Prebacivanje na drugog radnika (zamena):**
  - kod novog radnika upiši smenu `RUCNO` sa `UmestoDeSifra` = stari radnik;
  - kod starog radnika taj dan postaje `SLOBODAN` / `RUCNO`;
  - u dnevnik napiši „Zamena: … prelazi sa X na Y“.
- **Kopija ili nova traka:** nova `RUCNO` smena. `Vrsta` je `NOCNA` ako počinje između 17:00 i 05:00, inače `DNEVNA`.
- **Ukidanje:** zapis postaje `SLOBODAN` / `RUCNO`.

**Desni klik:**
- na smenu: Ukini, Vrati na turnus (obriši `RUCNO` zapis i ponovo generiši taj dan), Predloži zamenu;
- na prazno: Dodaj dnevnu 07–19, Dodaj noćnu 19–07, Premesti u stanicu od–do (otvara dijalog za `OsobljeStanicaRepo.Dodaj`).

**Poništavanje:** Ctrl+Z i Ctrl+Y vraćaju poslednju izmenu. Pre svakog upisa forma čuva prethodne vrednosti pogođenih redova `OP_Smena` (ili `OP_OsobljeStanica`) i ume da ih vrati.

**Provere** pri vučenju i posle upisa (koristi postojeći `GanttTraka.Konflikt`, a razlog upiši u `Opis`):
- **Tvrda pravila** (upis se odbija uz poruku):
  - preklapanje dve smene iste osobe;
  - osoba je odsutna (`OP_vOdsustvo`);
  - osoba nema važeći lekarski (`Lekarski`) ili periodični ispit (`PeriodicniIspit`).
- **Meko pravilo:** odmor između dve smene kraći od parametra `TURNUS_MIN_ODMOR_H` (podrazumevano 12, u `ParametriRepo`). Upis se dozvoljava uz potvrdu, a traka ostaje označena.
- **Ukinute smene:** smena iz turnusa koja počinje u periodu odsustva se ne crta kao rad, već kao ukinuta (isprekidan okvir). Ne broji se u pokrivenost.

**Pokrivenost:**
- Ispod svake grupe (matična stanica na dan × uloga sa turnusom: MŠ, PM) dodaj red pokrivenosti: broj `DNEVNA` (koje pokrivaju 12:00) i `NOCNA` (koje pokrivaju 23:00) po danu.
- Dan sa 0 dobija traku „Nepopunjeno radno mesto“ (crvena isprekidana, već je u legendi).
- Klik na nju otvara **predlog zamene**. Predlažu se radnici iz iste stanice na taj dan sa tom ulogom (uključujući dvojne uloge, npr. MŠ/PM), koji:
  - imaju lekarski i periodični ispit;
  - nisu odsutni;
  - nemaju smenu koja se preklapa;
  - imaju dovoljno odmora.

  Spisak je sortiran po broju sati u mesecu, rastuće. Uz ime piše „ima auto“ kad je `Auto = 1`. Izbor upisuje `RUCNO` smenu sa `Razlog = 'Zamena'`.

**Stanica na dan:**
- Kolona „Matična stanica“ pokazuje stanicu na prvi dan prikaza. Ako se u prikazanom periodu menja, piše npr. „Zrenjanin → Ruma od 15.12.“.
- Period iz `OP_OsobljeStanica` crta se u redu radnika kao svetla pozadinska traka sa nazivom stanice. Traka se pomera i razvlači (Shift = lepljenje na dan), a upis ide preko `OsobljeStanicaRepo`.
- Grupisanje po stanici koristi matičnu na prvi dan prikaza, a pokrivenost i predlog zamene matičnu na svaki dan posebno.

**Nove oznake ispod imena:** postojeći prikaz `MŠ-A-Z-I-Š` ostaje. Slovo koje fali crta se crveno, kad je to Z ili I.

## 7. Provera i prihvatanje (na probnoj bazi)

1. Projekat se prevodi bez novih upozorenja u izmenjenim datotekama.
2. Skriptu `OP_053` pokreni dva puta zaredom, bez greške.
3. **Turnus.** Turnus `D,N,-,-` sa `Od = 02.11.2026` daje:
   - dnevne 2., 6., 10.… novembra u 07–19;
   - noćne 3., 7., 11.… u 19–07;
   - nastavak bez prekida u decembru.
4. **Uvoz.** Uvoz `NOVEMBAR__2026_OJ.xlsx` prepoznaje stanice Ruma, Beograd, Zrenjanin i Niš.
   - Prepoznaje sve radnike osim reda sa dva imena.
   - Generisani novembar se poklapa sa Excelom.
   - Odstupanja su nabrojana: slava Popović 16.11, slava Stamenković 24.11 i Nikolić Marko 24.–25.11, L.P. Trnjanac 16.11, G.O. Lalić 1.11 i Romanović 2.–23.11.
5. **Gantogram osoblja** (decembar):
   - pomeranje, razvlačenje, kopija, nova traka, prebacivanje na drugog radnika i ukidanje upisuju tačne redove u `OP_Smena`;
   - Ctrl+Z ih vraća;
   - ponovno „Generiši smene“ ne dira `RUCNO`.
6. **Odsustvo.** Za Trivković Božidara se godišnji odmor 1.–4.12 vidi kao šrafura; njegova smena iz turnusa u tom periodu je ukinuta i otvara rupu u pokrivenosti.
7. **Lekarski.** Osoba bez `Lekarski` ne može da dobije smenu i ne pojavljuje se u predlogu zamene.
8. **Premeštaj.** Pregledač premešten Zrenjanin → Ruma 10.–20.12:
   - vidi se kao traka „Ruma“ u svom redu;
   - za te dane se nudi kao zamena u Rumi, a ne u Zrenjaninu;
   - „Samo domicilna“ za te dane važi za Rumu.
9. **Gantogram Taskova** radi isto kao pre izmene.

## 8. Redosled rada

1. SQL `OP_053` (odeljak 2) na probnoj bazi.
2. Generator sa obrascem (odeljak 3) i provera 7.3.
3. Uvoz iz Excela (odeljak 4) i provera 7.4.
4. Premeštaj po periodu (odeljak 5) i provera 7.8.
5. `GanttPanel` editor (odeljak 6.1), pa forma (odeljak 6.2), i provere 7.5–7.7 i 7.9.
6. U `SPECIFIKACIJA_PLANIRANJE.md` dodaj pravila 8.8a (obrazac turnusa) i 8.10 (matična stanica na dan, premeštaj i teren po periodu) i opis editora gantograma.
7. Na kraju svake faze upiši „Urađeno“ i datum u `docs/PLAN_RAZVOJA_OP.md`. Navedi i da skriptu `OP_053` na radnoj bazi pokreće korisnik.

## 9. Šta se traži od korisnika (ne pogađaj)

- Putanja do Excela turnusa (`NOVEMBAR__2026_OJ.xlsx`) za uvoz i proveru.
- Ko je u redu „Mrkić Đorđe / Radošev Dušan“ i kako ga deliti.
- Da li postoji datum isteka lekarskog i periodičnog ispita u `dbo` ili samo oznaka Da/Ne. Ako postoji datum, provera ide po datumu smene.
- Minimum pokrivenosti po stanici: da li je uvek jedna dnevna i jedna noćna po ulozi, ili zavisi od stanice.
