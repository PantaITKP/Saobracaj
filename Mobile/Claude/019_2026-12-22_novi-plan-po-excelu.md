# 019 – Novi plan turnusa od 22.12.2026 prema Stefanovoj tabeli (brisanje generisanog plana, raspored po Excelu, generisanje do 31.01.2027)

Datum: 22.12.2026.
Status: **urađeno 22.12.2026** (plan od 22.12.2026 do 31.01.2027 upisan u 12:34:41; nije objavljen). **Zamenjuje 018**: ako je 018 započet, iskoristi skriptu i analizu iz njega.
Repo: Saobracaj, glavni folder `C:\Users\Stefan\source\repos\Saobracaj`, grana `master`.

> **Jezik:** srpski (latinica).

---

## Početak u novom razgovoru

Ako je razgovor nov, pročitaj:
- odeljak „Početak u novom razgovoru” u `Mobile/Claude/017_…md`: gde se radi, `git pull --ff-only`, samo Debug, Release Saobracaj se ne dira, SQL 2008 R2 / compat 80;
- `018_…md`: analiza brisanja plana;
- `015_…md` (zaključani dani) i `017_…md` (vrste turnusa Na poziv i Dežurstvo 24h, parovi PAR i NASLEDNIK).

`CLAUDE.md` u korenu je za agenta CimProvera.

## Odluke i dozvole (Stefan, 22.12.2026)

- **Zadržavaju se sva pravila dana i sve definicije turnusa i dodele** kakve su sada u bazi. Stefan je jutros sam izmenio turnuse i napravio nova pravila; bivši test turnusi su sada njegovi. **Prvo pročitaj trenutno stanje** (`OP_Turnus`, stavke, `OP_TurnusPraviloDan`, `OP_TurnusVrsta`, `OP_TurnusPar`, `OP_OsobljePlan`, dodele, pomaci) i ništa od toga ne briši.
- **Briše se sav generisani plan od 01.12.2026:** `OP_TurnusPlanDan` i `OP_Smena` iz plana (`Izvor = 'TURNUS'` i sve što je vezano za obrisane dane plana), za sve turnuse.
  - **Ostaju:** odsustva (`OP_Odsustvo`, `dbo.Bolovanje`, `dbo.DopustStavke`), zahtevi i odluke, ručne smene van plana (`Izvor = 'RUCNO'`, `PlanDanID IS NULL`), istorija plana i zaključani dani za 298 (015).
- **Novi plan:** od **22.12.2026 (danas)** do **31.01.2027**, po pravilima turnusa. Polazna tačka za svakog zaposlenog je tabela ispod: smena za 22.12. i 23.12. i napomena. Faza ili pomak svakog zaposlenog u njegovom turnusu postavlja se tako da generisani 22.12. i 23.12. **budu isti kao u tabeli**, a dalje važi pravilo turnusa.
- **Puna dozvola:** **sme da pokreće sve SQL skripte (i `-Potvrdi`) bez čekanja Stefanove potvrde.** I dalje važi:
  - rezervna kopija svega što se briše ili menja (`bkp_OP082_*` / `bkp_OP083_*`) i skripta za vraćanje;
  - proba pre upisa, sa punim ispisom u `.log`;
  - bez izmena `dbo` strukture i bez brisanja `dbo` podataka;
  - **ne objavljuj turnus zaposlenima** („Objavi zaposlenima”) i ne šalji obaveštenja pravim zaposlenima. To radi Stefan kad pogleda plan.
- **Test nalozi 298 (`stefan.o`) i 131 (`panta`):** njihove test podatke ne briši i ne menjaj. kPrevozKP Code upravo testira 017 na njima. Ako su ostali u turnusu koji je sada pravi, ostavi ih i zapiši.
- Server kPrevozKP (port 5000) ne diraj.

## Tabela (Stefanov Excel `turnus - podvlacenje.xlsx`, list Sheet1, prepisano bez izmena)

**Oznake:**
- **D** = dnevna;
- **N** / „Noc” = noćna;
- **S** = slobodan;
- „iz noćne” / „izlazi iz noćne” / „iz nocna” = dan izlaska iz noćne (pravilo „Slobodan dan iz noćne” ili „Odmor iz noćne”, kako je u turnusu);
- **GO** = godišnji odmor;
- „Kuca” / „kuci” = kod kuće (pravilo „kod kuće”).

Imena su pisana slobodno, uz greške u kucanju.

| # | Zaposleni (iz Excela) | 22.12. | 23.12. | Napomena |
|---|---|---|---|---|
| 1 | Balovic |  |  | nema lekarski 30/15 |
| 2 | boskovic zoran | D | N |  |
| 3 | gogic mihailo | GO | Noc |  |
| 4 | Matic slavisa |  |  | poziv |
| 5 | milivojevic djordje | N | izlazi Iz nocne |  |
| 6 | nikolic darko | S | D |  |
| 7 | parametic sasa | N | izlazi Iz nocne | petak dnevna |
| 8 | petrovic slobodan | N | iz nocne |  |
| 9 | popovic zoran | N | iz nocne |  |
| 10 | spasic miloje | GO | N |  |
| 11 | sobot nedeljko | iz nocna | S |  |
| 12 | tamburic aleksandar |  |  | bolovanje |
| 13 | trajkovic luka | S | D |  |
| 14 | velickovic pera | iz nocne | S |  |
| 15 | vujasevic ljubisa | N | iz nocne |  |
| 16 | Vukomanovic slobodan |  |  | teren |
| 17 | Andjelkovic miroslav | D | N |  |
| 18 | zivanovic rasa | D | N |  |
| 19 | andejlkovic petar | S | D |  |
| 20 | Djurovic goran kv |  |  | od 22.12 kod kuce,prvi radni dan dnevna |
| 21 | Gazibaric stefan |  |  | dezuran 24h |
| 22 | Gocic milan |  |  | dezuran 24h |
| 23 | jovanovic dusan |  |  | dezuran 24h |
| 24 | kocevski nikola | N | iz nocne |  |
| 25 | maslakovic zoran | S | D |  |
| 26 | miladinovic predrag |  |  | dezuran24h |
| 27 | nikolic marko | iz nocne | S |  |
| 28 | nikolic martin | D | N |  |
| 29 | paunovic mirko | iz nocne | D | *teren |
| 30 | petrovic nebojsa |  |  | dezuran 24h |
| 31 | petrovic zarko | iz nocne | S |  |
| 32 | Stamenkovic mladen | N | iz nocne |  |
| 33 | Stanojevic toplica |  |  | *bolovanje |
| 34 | Velinoski jovo | D | N |  |
| 35 | vukovic milan |  |  | *nije aktivan |
| 36 | Bogdanovic srdjan |  |  | dezuran 24h |
| 37 | Bogdanovic strahinja |  |  | dezuran 24h |
| 38 | Gvoic jovan | N | iz nocne |  |
| 39 | Babic nenad | N | iz nocne |  |
| 40 | Djuricic zoran | D | N |  |
| 41 | Jevtic dragan | iz nocne | S |  |
| 42 | Kecman borko |  |  | dezuran 24h |
| 43 | Klevernic dejan | D | N |  |
| 44 | Lalic dusan | Iz nocne | S |  |
| 45 | Micic dobrivoje |  |  |  |
| 46 | Paramntije mihailo |  |  |  |
| 47 | Skrbic Lazo |  |  | dezuran 24h |
| 48 | Trifkovic veselin | Kuca |  | do 26.12 |
| 49 | Trnjanac mladen | S | D |  |
| 50 | Vejnovic milan |  |  | dezuran 24h |
| 51 | Zivakovic zeljko | S | D |  |
| 52 | Duncevic dusan |  |  | dezuran 24h |
| 53 | Milosevic mikica | kuci |  | od 21.12 -> zapocinje dnevnu |
| 54 | Stokic ratko | D | N | bio kuci od 11.12 do 20.12 |
| 55 | Janjilovic Milorad |  |  | radi drugih 15 dana |
| 56 | Tot imre |  |  | radi prvih 15 dana |
| 57 | radovac franjo |  |  | radi u paru sa imre tot |
| 58 | rondic ramiz |  |  | od 6.12 do 25.12 u Sidu-teren |
| 59 | vukov ivan |  |  | na poziv |
| 60 | Radovanov jovan |  |  | dezuran 24h |
| 61 | Zec ljubisa |  |  | par sa radovanov |
| 62 | Bojovic zoran | D | N |  |
| 63 | Dimitrijevic stevan |  |  | dezuran 24h |
| 64 | Nedeljkovic Dejan |  |  | na poziv |
| 65 | Grujic ivan |  |  | dezuran 24h / rade u paru ivan radi ponedeljak, pa je slobodan utorak, aleksandar slobodan u ponedeljak radi u utorak |
| 66 | Sabo aleksandar |  |  | dezuran 24h |
| 67 | Tejin igor |  |  | na poziv |
| 68 | Djurovic Goran | S | D |  |
| 69 | Eremic bojan | S | D |  |
| 70 | Jancic zivan | D | N |  |
| 71 | Jegarac milovan | N | Iz nocne |  |
| 72 | Kostic Dragojle | D | N |  |
| 73 | Kurucev radovan | GO | GO | odmor do 29.12, 1.1.27 D |
| 74 | Micic petar | N | iz nocne |  |
| 75 | Milosavljvic danijel | iz nocne | S |  |
| 76 | Nadlacki Goran | iz nocne | S |  |
| 77 | Pomorisac goran | D | N |  |
| 78 | Radosev dusan | N | iz nocne |  |
| 79 | Rajnovic Sinisa | iz nocne | S |  |
| 80 | Romanovic zlatko | S | D |  |
| 81 | Stankov goran | iz nocne | S |  |
| 82 | Sijacki ivica | D | N |  |
| 83 | Tomic aleksandar | N | iz nocne |  |
| 84 | Trivkovic bozidar | D | N |  |
| 85 | Trivkovic rade | S | D |  |

## Prompt / zahtev (za Claude Code)

### 1. Povezivanje imena sa zaposlenima

- Svaki red poveži sa `dbo.Delavci` (`DeSifra`), prvo među osobljem u planiranju (`planiranje.OP_OsobljePlan`).
  - Greške u kucanju („Paramntije”, „andejlkovic”, „Gvoic”, „Milosavljvic”, „parametic”, „Klevernic”…) reši poređenjem prezimena i imena.
  - **Dva Đurovića Gorana** postoje u tabeli (red 20 „kv” i red 68): razlikuj ih po turnusu ili kvalifikaciji.
- **Nesigurno povezivanje ne pogađaj.** Takav red preskoči i zapiši sa kandidatima.
- U 019 upiši tabelu: red iz Excela → DeSifra → ime iz baze → turnus → sigurnost.
- Zaposleni u planiranju koji **nisu u tabeli**: plan im generiši po važećoj dodeli i pomaku, bez promene, i zapiši spisak.

### 2. Značenje napomena (primeni ih, nejasno zapiši)

| Napomena | Šta se radi |
|---|---|
| „dezuran 24h” | turnus vrste Dežurstvo 24h, prema dodeli (ako nije dodeljen dežurstvu, zapiši; ne menjaj dodelu sam) |
| „poziv” / „na poziv” | turnus Na poziv (bez generisanog plana) |
| „teren” / „*teren” | turnus Teren; „rondic: od 6.12 do 25.12 u Šidu – teren” = teren do 25.12, a dalje po dodeli |
| „bolovanje” / „*bolovanje” | proveri `dbo.Bolovanje`; ako bolovanje nije uneto, **ne upisuj u dbo**, nego u spisak za Stefana, a plan generiši tako da ga odsustvo pokrije kad bude uneto |
| „*nije aktivan” (Vuković Milan) | ne generiši plan; zapiši (deaktiviranje osoblja radi Stefan) |
| „nema lekarski 30/15” (Balović) | ne generiši smene dok nema važeći lekarski (kao generator inače) i zapiši |
| GO u tabeli | proveri da godišnji postoji u odsustvima (DOPUST ili `OP_Odsustvo`); ako ne postoji, upiši ručno odsustvo GODIŠNJI u `OP_Odsustvo` kroz normalan tok (napomena „Excel 22.12.”), za dane iz tabele i napomene |
| Kurucev | GO do 29.12., 01.01.2027 dnevna |
| „Kuća” | Trifković: kod kuće do 26.12.; Milošević Mikica: kod kuće od 21.12., pa počinje dnevnom; Đurović Goran kv: kod kuće od 22.12., prvi radni dan dnevna. Fazu postavi tako da se to poklopi |
| „petak dnevna” (Paramentić Saša) | posle N 22.12. i izlaska 23.12., 25.12. je dnevna; proveri da generisano to daje |
| Stokić | „bio kući 11.–20.12.” je samo informacija |
| Tot Imre / Janjilović Milorad | dežurstvo po 15 dana: Tot **prvih 15** dana u mesecu, Janjilović **drugih 15** (NASLEDNIK, period 15) |
| Radovac Franjo | **PAR** sa Tot Imreom |
| Zec Ljubiša | **PAR** sa Radovanov Jovanom (dežurni 24h) |
| Grujić Ivan i Sabo Aleksandar | dežurni 24h **naizmenično po danu**: Ivan radi ponedeljkom, Aleksandar utorkom, i tako redom. 22.12.2026. je utorak, pa radi Aleksandar, a 23.12. Ivan. Napravi NASLEDNIK sa periodom 1 dan, ili kako 017 to podržava |
| Mićić Dobrivoje, Paramentije Mihailo (bez podataka) | plan po važećoj dodeli; zapiši |

Ako veza ili turnus koji napomena traži ne postoji u bazi, napravi ih kroz repozitorijume ili skripte iz 017 (parovi, vrsta). **Definicije turnusa ne menjaj.**

### 3. Brisanje i generisanje

1. Skripta brisanja (OP_082 iz 018, ili nova), sa rezervnom kopijom i skriptom za vraćanje: proba, pa `-Potvrdi`.
2. Generisanje 22.12.2026 – 31.01.2027 **kroz generator Saobracaja** (isti kod kao forma Turnusi: `TurnusPlanRepo` i generator), uz:
   - pomak ili fazu po tabeli;
   - odsustva, zaključane dane, parove i naslednike, pravila odmora i ograničenja (MS, OP, MO, MD), lekarske.

   Formu Turnusi ne otvaraj ručno, nego pozovi isti kod (probni program, kao u 015/017).
3. **Provera posle generisanja:** za svakog zaposlenog iz tabele uporedi generisano 22.12. i 23.12. sa tabelom. U 019 upiši tabelu: red → očekivano → dobijeno → OK / RAZLIKA, sa razlogom. Razlike koje su posledica napomena (npr. bolovanje koje nije uneto) označi posebno.
   Upiši i zbir po turnusu: broj dana plana, broj smena, period.
4. **Kontrola:** plan za dane pre 01.12. i ručne smene su isti kao pre. Odsustva, zahtevi i test podaci za 298 i 131 nisu dirani.

### 4. Kraj

- Popuni u 019: „Povezivanje imena”, „Izmene”, „Provera 22. i 23.12.”, „Spisak za Stefana” (nepovezani, bolovanja koja nisu uneta, nejasne napomene) i skripte sa vremenima `COMMIT`-a.
- Commit `[mobile] 019: …` (skripte i 019; `.log` ne ide u git), `git pull --ff-only`, push bez `--force`.

---

## Povezivanje imena

Urađeno 22.12.2026. Svih 85 redova je povezano sa po jednim kandidatom iz `planiranje.OP_OsobljePlan` / `dbo.Delavci`, pa **nepovezanih imena nema**. Greške u kucanju su rešene po prezimenu i imenu („Paramntije” → PARMANTIJE MIHAJLO, „Gvoic” → GVOIĆ, „Velinoski” → VELINOVSKI, „Zivakovic” → ŽIVKOVIĆ, „Milosavljvic” → MILOSAVLJEVIĆ, „parametic” → PARAMENTIĆ, „Klevernic” → KLEVERNIĆ). Dva Đurovića su razdvojena po turnusu: red 20 „kv” = 338 (turnus 20/15, kod kuće), red 68 = 18 (turnus 30/15).

Turnus je onaj koji važi 22.12. posle izmena 019. Vuković Milan (35) je dodeljen turnusu 20/15, ali od 22.12. ima izmenu na Na poziv (bez plana).

| Red (Excel) | DeSifra | Ime u bazi | Turnus (22.12.) | Sigurnost |
|---|---|---|---|---|
| 1 | 352 | BALOVIĆ VLADAN | 13 30/15 | sigurno |
| 2 | 388 | BOŠKOVIĆ ZORAN | 13 30/15 | sigurno |
| 3 | 416 | GOGIĆ MIHAILO | 13 30/15 | sigurno |
| 4 | 22 | MATIĆ SLAVIŠA | 36 Na poziv | sigurno |
| 5 | 258 | MILIVOJEVIĆ ĐORĐE | 13 30/15 | sigurno |
| 6 | 157 | NIKOLIĆ DARKO | 13 30/15 | sigurno |
| 7 | 71 | PARAMENTIĆ SAŠA | 13 30/15 | sigurno |
| 8 | 391 | PETROVIĆ SLOBODAN | 13 30/15 | sigurno |
| 9 | 393 | POPOVIĆ ZORAN | 13 30/15 | sigurno |
| 10 | 287 | SPASIĆ MILOJE | 13 30/15 | sigurno |
| 11 | 450 | ŠOBOT NEDELJKO | 13 30/15 | sigurno |
| 12 | 45 | TAMBURIĆ ALEKSANDAR | 13 30/15 | sigurno |
| 13 | 386 | TRAJKOVIĆ LUKA | 13 30/15 | sigurno |
| 14 | 21 | VELIČKOVIĆ PERA | 13 30/15 | sigurno |
| 15 | 341 | VUJAŠEVIĆ LJUBIŠA | 13 30/15 | sigurno |
| 16 | 435 | VUKOMANOVIĆ SLOBODAN | 36 Na poziv | sigurno |
| 17 | 390 | ANĐELKOVIĆ MIROSLAV | 13 30/15 | sigurno |
| 18 | 379 | ŽIVANOVIĆ RAŠA | 13 30/15 | sigurno |
| 19 | 408 | ANĐELKOVIĆ PETAR | 13 30/15 | sigurno |
| 20 | 338 | ĐUROVIĆ GORAN KV | 29 20/15 | sigurno |
| 21 | 231 | GAZIBARIĆ STEFAN | 38 Dežurstvo 24h | sigurno |
| 22 | 215 | GOCIĆ MILAN | 38 Dežurstvo 24h | sigurno |
| 23 | 398 | JOVANOVIĆ DUŠAN | 38 Dežurstvo 24h | sigurno |
| 24 | 366 | KOCEVSKI NIKOLA | 29 20/15 | sigurno |
| 25 | 350 | MASLAKOVIĆ ZORAN | 13 30/15 | sigurno |
| 26 | 332 | MILADINOVIĆ PREDRAG | 38 Dežurstvo 24h | sigurno |
| 27 | 385 | NIKOLIĆ MARKO | 13 30/15 | sigurno |
| 28 | 384 | NIKOLIĆ MARTIN | 13 30/15 | sigurno |
| 29 | 218 | PAUNOVIĆ MIRKO | 29 20/15 | sigurno |
| 30 | 140 | PETROVIĆ NEBOJŠA | 38 Dežurstvo 24h | sigurno |
| 31 | 150 | PETROVIĆ ŽARKO | 13 30/15 | sigurno |
| 32 | 255 | STAMENKOVIĆ MLADEN | 13 30/15 | sigurno |
| 33 | 326 | STANOJEVIĆ TOPLICA | 29 20/15 | sigurno |
| 34 | 365 | VELINOVSKI JOVO | 29 20/15 | sigurno |
| 35 | 461 | VUKOVIĆ MILAN | 29 20/15 → od 22.12. Na poziv | sigurno |
| 36 | 288 | BOGDANOVIĆ SRĐAN | 38 Dežurstvo 24h | sigurno |
| 37 | 315 | BOGDANOVIĆ STRAHINJA | 38 Dežurstvo 24h | sigurno |
| 38 | 141 | GVOIĆ JOVAN | 13 30/15 | sigurno |
| 39 | 155 | BABIĆ NENAD | 13 30/15 | sigurno |
| 40 | 167 | ĐURIČIĆ ZORAN | 13 30/15 | sigurno |
| 41 | 142 | JEVTIĆ DRAGAN | 13 30/15 | sigurno |
| 42 | 454 | KECMAN BORKO | 38 Dežurstvo 24h | sigurno |
| 43 | 312 | KLEVERNIĆ DEJAN | 13 30/15 | sigurno |
| 44 | 296 | LALIĆ DUŠAN | 13 30/15 | sigurno |
| 45 | 52 | MIĆIĆ DOBRIVOJE | 29 20/15 | sigurno |
| 46 | 364 | PARMANTIJE MIHAJLO | 29 20/15 | sigurno |
| 47 | 343 | ŠKRBIĆ LAZO | 38 Dežurstvo 24h | sigurno |
| 48 | 282 | TRIFKOVIĆ VESELIN | 29 20/15 | sigurno |
| 49 | 401 | TRNJANAC MLADEN | 13 30/15 | sigurno |
| 50 | 239 | VEJNOVIĆ MILAN | 38 Dežurstvo 24h | sigurno |
| 51 | 347 | ŽIVKOVIĆ ŽELJKO | 13 30/15 | sigurno |
| 52 | 273 | DUNČEVIĆ DUŠAN | 38 Dežurstvo 24h | sigurno |
| 53 | 281 | MILOŠEVIĆ MIKICA | 29 20/15 | sigurno |
| 54 | 373 | STOKIĆ RATKO | 29 20/15 | sigurno |
| 55 | 292 | JANJILOVIĆ MILORAD | 37 Dežurstvo 15 dana | sigurno |
| 56 | 272 | TOT IMRE | 37 Dežurstvo 15 dana | sigurno |
| 57 | 139 | RADOVAC FRANJO | 37 Dežurstvo 15 dana | sigurno |
| 58 | 425 | RONDIĆ RAMIZ | 14 Teren | sigurno |
| 59 | 479 | VUKOV IVAN | 36 Na poziv | sigurno |
| 60 | 438 | RADOVANOV JOVAN | 38 Dežurstvo 24h | sigurno |
| 61 | 451 | ZEC LJUBIŠA | 38 Dežurstvo 24h | sigurno |
| 62 | 198 | BOJOVIĆ ZORAN | 13 30/15 | sigurno |
| 63 | 336 | DIMITRIJEVIĆ STEVAN | 13 30/15 | sigurno |
| 64 | 23 | NEDELJKOVIĆ DEJAN | 36 Na poziv | sigurno |
| 65 | 481 | GRUJIĆ IVAN | 38 Dežurstvo 24h | sigurno |
| 66 | 480 | SABO ALEKSANDAR | 38 Dežurstvo 24h | sigurno |
| 67 | 439 | TEJIN IGOR | 36 Na poziv | sigurno |
| 68 | 18 | ĐUROVIĆ GORAN | 13 30/15 | sigurno |
| 69 | 376 | EREMIĆ BOJAN | 13 30/15 | sigurno |
| 70 | 415 | JANČIĆ ŽIVAN | 13 30/15 | sigurno |
| 71 | 53 | JEGARAC MILOVAN | 13 30/15 | sigurno |
| 72 | 437 | KOSTIĆ DRAGOJLE | 13 30/15 | sigurno |
| 73 | 26 | KURUČEV RADOVAN | 13 30/15 | sigurno |
| 74 | 25 | MICIĆ PETAR | 13 30/15 | sigurno |
| 75 | 374 | MILOSAVLJEVIĆ DANIJEL | 13 30/15 | sigurno |
| 76 | 417 | NADLAČKI GORAN | 13 30/15 | sigurno |
| 77 | 101 | POMORIŠAC GORAN | 13 30/15 | sigurno |
| 78 | 483 | RADOŠEV DUŠAN | 13 30/15 | sigurno |
| 79 | 19 | RAJNOVIĆ SINIŠA | 13 30/15 | sigurno |
| 80 | 367 | ROMANOVIĆ ZLATKO | 13 30/15 | sigurno |
| 81 | 20 | STANKOV GORAN | 13 30/15 | sigurno |
| 82 | 28 | ŠIJAČKI IVICA | 13 30/15 | sigurno |
| 83 | 339 | TOMIĆ ALEKSANDAR | 13 30/15 | sigurno |
| 84 | 197 | TRIVKOVIĆ BOŽIDAR | 13 30/15 | sigurno |
| 85 | 102 | TRIVKOVIĆ RADE | 13 30/15 | sigurno |

U planiranju, a nisu u tabeli: **427 DIVAC BOJAN** (Na poziv – nema plana; ništa nije menjano) i test nalozi **298 / 131** (grupa 148 se ne generiše; njihov plan, smene, izmene i parovi #1 i #2 nisu dirani).

## Izmene

Sve izmene su urađene kroz isti kod kao forma Turnusi (`TurnusPlanRepo`, `TurnusVrsteRepo`). Probni program `scratchpad\h019\Test019.cs` se ne čuva u repou. Program ih je pozvao preko refleksije iz `Saobracaj.exe` (Debug x86), kao korisnik „Claude 019” (kolona Izmenio). Forma Turnusi nije otvarana.

1. **Brisanje** (OP_082, COMMIT 22.12.2026 12:34:15): plan od 01.12.2026 bez 298 i 131.
   - Obrisano: 3784 dana plana (30/15: 2487, 20/15: 577, Dežurstvo 15 dana: 120, Dežurstvo 24h: 600) i 1348 smena `TURNUS`.
   - Ručna smena 6724 je odvezana (`PlanDanID = NULL`) i ostala je.
   - Među obrisanim danima su i 3 dana koja nisu „generisano/planirano”: 7472 (296, 16.12., ručna izmena „izmena turnus”), 8197 (20, 21.12., status V) i 8773 (255, 21.12., status V). Sva tri su u `bkp_OP082_PlanDan`.
2. **Sidra „kod kuće”**: ručni dani planera (uloga P, turnus 20/15, pravilo „10 dan kod kuće”, napomena „019 Excel 22.12.: kod kuće (sidro)”). Generator ih uzima kao činjenice i nastavlja blok.
   - Trifković 282: 17.–21.12. (blok 17.–26.12., 27.12. dnevna).
   - Milošević 281: 21.12. (blok 21.–30.12., 31.12. dnevna).
   - Đurović kv 338: 22.12. (blok 22.–31.12., 01.01. dnevna).
   - Stokić 373: 11.–20.12. (decembarski blok je bio; drugi se ne dodaje).
3. **Izmene turnusa / pomaka od 22.12.** (`OP_TurnusPomakPromena`, razlog „019 Excel 22.12.: …”, uloga P). Upisane su samo za radnike čija pozicija na 22.12. nije bila kao u tabeli (14 radnika):
   - 30/15: 53, 141, 150, 312, 341, 350, 374, 379, 388, 390, 416;
   - 20/15: 218, 365, 366.
   Ostalih 37 radnika u 30/15 i 20/15 je već bilo na tačnoj poziciji, pa su bez izmene.
4. **Pojedinačno**:
   - **Rondić 425:** od 22.12. Teren (pozicija 0, „12h dan ili noć” 22.–25.12.); od 26.12. nazad na 20/15, sa pozicijom grupe (26.12. slobodan, 27.12. dnevna, blok kod kuće 29.12.–07.01.).
   - **Vuković Milan 461:** od 22.12. Na poziv (bez plana) – dok ga Stefan ne deaktivira.
   - **Grujić 481 / Sabo 480:** 22.12. radi Sabo; NASLEDNIK **#8** (turnus Dezurstvo 24h, od 23.12., period 1 dan, ukrug): 23.12. Grujić, 24.12. Sabo i tako redom.
   - **Radovanov 438 / Zec 451:** PAR **#9** (od 23.12.) – Zec ima iste dane kao Radovanov.
   - **Radovac 139:** PAR sa Tot Imreom nije moguć, jer je Tot u NASLEDNIK #3 (od 01.01., bez kraja), a radnik ne sme biti u dva para u istom periodu. Zato Radovac dobija iste izmene kao Tot (Dežurstvo 15 dana: 23.12. pozicija 6, 01.01. pozicija 0) i radi iste dane. Izmena 23.12. je prepisala Stefanovu (pozicija 7 → 6; stara vrednost je u `bkp_OP083_PomakPromena`).
   - **Kocevski 366:** generator je stavio decembarski blok kod kuće od 23.12., a tabela kaže da 23.12. izlazi iz noćne. Blok je pomeren kao desnim klikom „Pomeri kod kuće na…” (`PomeriKodKuce`, `OP_TurnusPeriodRadnik`) na prvi sledeći dozvoljen dan: **26.12.–04.01.**
5. **Generisanje** (`TurnusPlanRepo.Generisi`, isti kod kao dugme „Generiši”, datum početka grupe nepromenjen) za OJ grupe 41, 71, 93, 142, 179, 190, 225, 230, 301, 309, 328, 381, od 22.12.2026 do 31.01.2027. Grupa 148 (298/131) nije generisana; grupa M 301 nema radnika. COMMIT 22.12.2026 12:34:41.
6. **Odsustva**: GO iz tabele već postoji u evidenciji (DOPUST): Gogić 16.–22.12., Spasić 16.–29.12., Veličković 21.–28.12., Kuručev 18.–29.12. U `OP_Odsustvo` ništa nije upisano. U `dbo` ništa nije upisano.
7. **Nije objavljeno** zaposlenima i nisu slata obaveštenja (`Mobile_TurnusObjava` ista pre i posle: 3 reda, nijedan od 019).

**Kontrole posle upisa** (pre → posle, sve ISTO): plan 298/131 (86), smene 298/131 (10), smene pre 01.12. (7), ručne smene (14), `OP_Odsustvo` (3), zaključani dani (13), mobilni zahtevi (22), objave (3), izmene 298/131 (5), turnusi (6), pravila dana (8). Plana pre 01.12. nema (0 → 0).

## Provera 22. i 23.12.

Oznake: D dnevna, N noćna, S slobodan, R odmor iz noćne, K kod kuće, D24 dežurstvo 24h, „/GO” i „/IL” = odsustvo tog dana (GO godišnji, IL istekao lekarski), „-” nema plana, „·” tabela ne navodi smenu. U turnusu 20/15 „iz noćne” je slobodan dan (S).

| Red | Zaposleni | 22.12. očekivano → dobijeno | 23.12. očekivano → dobijeno | Rezultat |
|---|---|---|---|---|
| 1 | BALOVIĆ VLADAN (352) | · → R | · → S | OK |
| 2 | BOŠKOVIĆ ZORAN (388) | D → D | N → N | OK |
| 3 | GOGIĆ MIHAILO (416) | GO → D/GO | N → N | OK |
| 4 | MATIĆ SLAVIŠA (22) | · → - | · → - | OK |
| 5 | MILIVOJEVIĆ ĐORĐE (258) | N → N | R → R | OK |
| 6 | NIKOLIĆ DARKO (157) | S → S | D → D | OK |
| 7 | PARAMENTIĆ SAŠA (71) | N → N/IL | R → R | RAZLIKA – istekao lekarski (IL) |
| 8 | PETROVIĆ SLOBODAN (391) | N → N | R → R | OK |
| 9 | POPOVIĆ ZORAN (393) | N → N | R → R | OK |
| 10 | SPASIĆ MILOJE (287) | GO → D/GO | N → N/GO | RAZLIKA – GO 23.12. (evidencija) |
| 11 | ŠOBOT NEDELJKO (450) | R → R | S → S | OK |
| 12 | TAMBURIĆ ALEKSANDAR (45) | · → S | · → D | OK |
| 13 | TRAJKOVIĆ LUKA (386) | S → S | D → D | OK |
| 14 | VELIČKOVIĆ PERA (21) | R → R | S → S/GO | RAZLIKA – GO 23.12. (evidencija) |
| 15 | VUJAŠEVIĆ LJUBIŠA (341) | N → N | R → R | OK |
| 16 | VUKOMANOVIĆ SLOBODAN (435) | · → - | · → - | OK |
| 17 | ANĐELKOVIĆ MIROSLAV (390) | D → D | N → N | OK |
| 18 | ŽIVANOVIĆ RAŠA (379) | D → D | N → N | OK |
| 19 | ANĐELKOVIĆ PETAR (408) | S → S | D → D | OK |
| 20 | ĐUROVIĆ GORAN KV (338) | K → K | K → K | OK |
| 21 | GAZIBARIĆ STEFAN (231) | · → S | · → D24 | OK |
| 22 | GOCIĆ MILAN (215) | · → D24 | · → S | OK |
| 23 | JOVANOVIĆ DUŠAN (398) | · → S | · → D24 | OK |
| 24 | KOCEVSKI NIKOLA (366) | N → N | R → S | OK |
| 25 | MASLAKOVIĆ ZORAN (350) | S → S | D → D | OK |
| 26 | MILADINOVIĆ PREDRAG (332) | · → S | · → D24 | OK |
| 27 | NIKOLIĆ MARKO (385) | R → R | S → S | OK |
| 28 | NIKOLIĆ MARTIN (384) | D → D | N → N | OK |
| 29 | PAUNOVIĆ MIRKO (218) | R → S | D → D | OK |
| 30 | PETROVIĆ NEBOJŠA (140) | · → D24 | · → S | OK |
| 31 | PETROVIĆ ŽARKO (150) | R → R | S → S | OK |
| 32 | STAMENKOVIĆ MLADEN (255) | N → N | R → R | OK |
| 33 | STANOJEVIĆ TOPLICA (326) | · → N/IL | · → K/IL | OK |
| 34 | VELINOVSKI JOVO (365) | D → D | N → N | OK |
| 35 | VUKOVIĆ MILAN (461) | · → - | · → - | OK |
| 36 | BOGDANOVIĆ SRĐAN (288) | · → S | · → D24 | OK |
| 37 | BOGDANOVIĆ STRAHINJA (315) | · → D24 | · → S | OK |
| 38 | GVOIĆ JOVAN (141) | N → N | R → R | OK |
| 39 | BABIĆ NENAD (155) | N → N | R → R | OK |
| 40 | ĐURIČIĆ ZORAN (167) | D → D | N → N | OK |
| 41 | JEVTIĆ DRAGAN (142) | R → R | S → S | OK |
| 42 | KECMAN BORKO (454) | · → D24 | · → S | OK |
| 43 | KLEVERNIĆ DEJAN (312) | D → D | N → N | OK |
| 44 | LALIĆ DUŠAN (296) | R → R | S → S | OK |
| 45 | MIĆIĆ DOBRIVOJE (52) | · → D | · → N | OK |
| 46 | PARMANTIJE MIHAJLO (364) | · → N | · → K | OK |
| 47 | ŠKRBIĆ LAZO (343) | · → D24 | · → S | OK |
| 48 | TRIFKOVIĆ VESELIN (282) | K → K | K → K | OK |
| 49 | TRNJANAC MLADEN (401) | S → S | D → D | OK |
| 50 | VEJNOVIĆ MILAN (239) | · → S | · → D24 | OK |
| 51 | ŽIVKOVIĆ ŽELJKO (347) | S → S | D → D | OK |
| 52 | DUNČEVIĆ DUŠAN (273) | · → S | · → D24 | OK |
| 53 | MILOŠEVIĆ MIKICA (281) | K → K | K → K | OK |
| 54 | STOKIĆ RATKO (373) | D → D | N → N | OK |
| 55 | JANJILOVIĆ MILORAD (292) | · → D24 | · → D24 | OK |
| 56 | TOT IMRE (272) | · → D24/GO | · → D24/GO | OK |
| 57 | RADOVAC FRANJO (139) | · → D24 | · → D24 | OK |
| 58 | RONDIĆ RAMIZ (425) | · → D | · → D | OK |
| 59 | VUKOV IVAN (479) | · → - | · → - | OK |
| 60 | RADOVANOV JOVAN (438) | · → S | · → D24 | OK |
| 61 | ZEC LJUBIŠA (451) | · → D24 | · → D24 | OK |
| 62 | BOJOVIĆ ZORAN (198) | D → D | N → N | OK |
| 63 | DIMITRIJEVIĆ STEVAN (336) | · → N | · → R | OK |
| 64 | NEDELJKOVIĆ DEJAN (23) | · → - | · → - | OK |
| 65 | GRUJIĆ IVAN (481) | S → S | D24 → D24 | OK |
| 66 | SABO ALEKSANDAR (480) | D24 → D24 | S → S | OK |
| 67 | TEJIN IGOR (439) | · → - | · → - | OK |
| 68 | ĐUROVIĆ GORAN (18) | S → S | D → D | OK |
| 69 | EREMIĆ BOJAN (376) | S → S | D → D | OK |
| 70 | JANČIĆ ŽIVAN (415) | D → D | N → N | OK |
| 71 | JEGARAC MILOVAN (53) | N → N | R → R | OK |
| 72 | KOSTIĆ DRAGOJLE (437) | D → D | N → N | OK |
| 73 | KURUČEV RADOVAN (26) | GO → R | GO → S/GO | RAZLIKA – 22.12. odmor iz noćne pod GO |
| 74 | MICIĆ PETAR (25) | N → N | R → R | OK |
| 75 | MILOSAVLJEVIĆ DANIJEL (374) | R → R | S → S | OK |
| 76 | NADLAČKI GORAN (417) | R → R | S → S | OK |
| 77 | POMORIŠAC GORAN (101) | D → D | N → N | OK |
| 78 | RADOŠEV DUŠAN (483) | N → N | R → R | OK |
| 79 | RAJNOVIĆ SINIŠA (19) | R → R | S → S | OK |
| 80 | ROMANOVIĆ ZLATKO (367) | S → S | D → D | OK |
| 81 | STANKOV GORAN (20) | R → R | S → S | OK |
| 82 | ŠIJAČKI IVICA (28) | D → D | N → N | OK |
| 83 | TOMIĆ ALEKSANDAR (339) | N → N | R → R | OK |
| 84 | TRIVKOVIĆ BOŽIDAR (197) | D → D | N → N | OK |
| 85 | TRIVKOVIĆ RADE (102) | S → S | D → D | OK |

**Razlike (4), sve su posledica odsustva u evidenciji, nisu greške faze:**
- 7 Paramentić Saša: lekarski mu je istekao **17.12.2026** (`dbo.ZdravPreg`), pa svaka smena od 22.12. nosi IL. Faza je tačna (22.12. N, 23.12. R, 25.12. petak D).
- 10 Spasić Miloje: GO 16.–29.12. pokriva i 23.12. (tabela: N). Faza je tačna (N/GO).
- 14 Veličković Pera: GO 21.–28.12. pokriva 23.12. (tabela: S). Faza je tačna.
- 73 Kuručev Radovan: GO 18.–29.12.; 22.12. je „odmor iz noćne” (R), koji odsustvo ne pokriva (osim bolovanja). Od 23.12. GO; 30.12. R, 31.12. S, **01.01.2027 D**, kao u tabeli.

**Ostale napomene iz tabele**, proverene i nizom 22.12.–05.01. u logu:
- 25.12. Paramentić D (IL);
- 27.12. Trifković D, 31.12. Milošević D, 01.01. Đurović kv D;
- Rondić 22.–25.12. teren;
- Tot dežura od 01.01. (prvih 15 dana), Janjilović do 31.12.; Radovac isto kao Tot;
- Grujić i Sabo naizmenično.

**Zbir po turnusu (plan od 22.12.2026 do 31.01.2027):**

| Turnus | Radnika | Dana plana | Smena (OP_Smena) | Period |
|---|---|---|---|---|
| 13 30/15 | 50 | 2050 | 935 | 22.12.2026 – 31.01.2027 |
| 14 Teren | 1 | 4 | 4 | 22.12. – 25.12.2026 |
| 29 20/15 | 11 | 447 | 150 | 22.12.2026 – 31.01.2027 |
| 37 Dežurstvo 15 dana | 3 | 123 | 0 | 22.12.2026 – 31.01.2027 |
| 38 Dezurstvo 24h smena | 15 | 615 | 0 | 22.12.2026 – 31.01.2027 |

Ukupno 3239 dana od 22.12. i 16 dana sidara pre 22.12. Dežurstvo 24h (pravilo 25, tip O) nema smenu u `OP_Smena`; tako radi i kod iz 017. Smene se prave samo za dnevne i noćne.

## Spisak za Stefana

1. **Nepovezana imena:** nema.
2. **Bolovanja koja nisu uneta** (u `dbo.Bolovanje` nema bolovanja koje pokriva 22.12.; u dbo nije ništa upisano):
   - **Tamburić Aleksandar (45)**: plan je generisan po turnusu 30/15 (22.12. S, 23.12. D). Kad uneseš bolovanje, plan ga pokriva.
   - **Stanojević Toplica (326)**: isto; on ionako ima IL (istekao lekarski) na svim smenama.
3. **Lekarski:**
   - **Paramentić Saša (71):** lekarski je istekao 17.12.2026; dok se ne unese nov pregled, sve smene su IL (u tabeli radi N 22.12.).
   - **Balović Vladan (352):** po tabeli „nema lekarski”. Poslednji pregled 30.10.2026 je upisan **sa periodom 0**. Generator takav pregled tumači kao „bez isteka” i daje smene (22.12. R, 23.12. S, 24.12. D …). Specifikacija (Zdravstveni pregledi) kaže da pregled sa periodom 0 ne važi. Kod nisam menjao. Odluka je tvoja: ispraviti zapis u `ZdravPreg` ili uskladiti generator sa specifikacijom (tada Balović dobija IL).
4. **Dodele koje se ne slažu sa napomenom** (nisam menjao dodelu):
   - Dimitrijević Stevan (336): „dežuran 24h”, a dodeljen je turnusu 30/15 (dobija 22.12. N, 23.12. R);
   - Vukomanović Slobodan (435): „teren”, a dodeljen je Na poziv;
   - Paunović Mirko (218): „*teren”, a dodeljen je 20/15 (plan po tabeli: 22.12. iz noćne, 23.12. D).
5. **Vuković Milan (461), „nije aktivan”:** od 22.12. je stavljen na Na poziv (bez plana). Deaktiviranje na Osoblju je na tebi.
6. **Radovac i Tot:** pravi PAR nije moguć dok je Tot u NASLEDNIK #3 bez kraja. Radovac ima iste izmene kao Tot. Ako Totu menjaš izmene, promeni i Radovcu.
7. **Zec i Radovanov (PAR #9):** PAR znači iste dane. Dok je Radovanov na GO (28.12.–04.01.), Zec radi po istom rasporedu, a preslikavanja nema. Ako su trebali naizmenično, kao Grujić i Sabo, par treba zatvoriti i otvoriti NASLEDNIK sa periodom 1.
8. **Kocevski (366):** decembarski blok kod kuće je pomeren na 26.12.–04.01., da bi 23.12. bio izlazak iz noćne. Ako treba drugi datum: desni klik „Pomeri kod kuće na…”.
9. **Obrisani ručni / potvrđeni dani iz decembra** (u rezervnoj kopiji): 7472 (Lalić 296, 16.12., ručna izmena), 8197 (Stankov 20, 21.12., status V), 8773 (Stamenković 255, 21.12., status V). Prošli dani 01.–21.12. su posle brisanja prazni, osim sidara kod kuće.
10. **Turnus nije objavljen.** Kad pregledaš plan: „Objavi zaposlenima”.
11. Izmene od 23.12. koje si napravio „Promenom turnusa na Osoblju” (Na poziv, Dežurstvo 15 dana, Dežurstvo 24h) su ostale; prepisane su samo Radovčeva 23.12. (zbog Tota) i izmene parova #8 i #9 od 23.12. (DodajPar).

### Skripte i vremena

| Skripta | Proba | COMMIT | Šta radi |
|---|---|---|---|
| `OP_083_Rezervna_kopija_pre_generisanja.sql` | 12:25:58 | **12:27:35** | kopije `bkp_OP083_PomakPromena` (71), `_OsobljePlan` (118), `_Par` (3), `_Stanica` (14), `_PeriodRadnik` (0) |
| `OP_082_Brisanje_plana_od_20261201.sql` | 12:24:16 | **12:34:15** | kopije `bkp_OP082_PlanDan` (3784), `bkp_OP082_Smena` (1349) i brisanje plana od 01.12. |
| probni program (Generisi, isti kod kao forma) | 12:32:04, 12:33:21 | **12:34:41** | sidra, izmene, generisanje, parovi #8 i #9, Kocevski, provera |
| `OP_083_Vracanje.sql` | 12:34:48 (prošla) | – | vraća izmene, Osoblje, parove, grupe i kod kuće iz `bkp_OP083_*` |
| `OP_082_Vracanje.sql` | 12:34:51 (prošla) | – | briše novi plan (3255 dana, 1089 smena) i vraća stari iz `bkp_OP082_*` |

Sva vremena su od 22.12.2026. Za potpuno vraćanje: prvo `OP_083_Vracanje.sql -Potvrdi`, pa `OP_082_Vracanje.sql -Potvrdi`.

Logovi su u `Saobracaj\Planiranje\SQL\*.log` i nisu u git-u:
- `OP_082_…log` i `.proba.log`;
- `OP_083_…log`;
- `OP_083_Generisanje_019.log` i `.proba.log` (ceo izlaz probnog programa).
