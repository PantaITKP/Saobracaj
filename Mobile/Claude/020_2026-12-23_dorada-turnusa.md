# 020 – Dorada turnusa: ispravka 22. i 23.12. po tabeli, „kod kuće” po kalendaru, Radovanov/Zec kao naslednik, više veza po zaposlenom (Radovac prati Tota), filter po zvanju

Datum: 23.12.2026.
Status: **prompt spreman**
Repo: Saobracaj, glavni folder `C:\Users\Stefan\source\repos\Saobracaj`, grana `master`.

> **Jezik:** srpski (latinica).

---

## Početak u novom razgovoru

Ako je razgovor nov, pročitaj:
- odeljak „Početak u novom razgovoru” u `Mobile/Claude/017_…md`: gde se radi, `git pull --ff-only`, samo Debug, Release Saobracaj se ne dira, SQL 2008 R2 / compat 80;
- **`019_…md`** (kako je juče napravljen plan od 22.12., povezivanje imena, skripte OP_082/083);
- `015_…md` (zaključani dani) i `017_…md` (vrste turnusa, parovi PAR i NASLEDNIK).

`CLAUDE.md` u korenu je za agenta CimProvera.

## Dozvole (Stefan, 23.12.2026), iste kao u 019

- **Sme da pokreće sve SQL skripte, i `-Potvrdi`, bez čekanja Stefanove potvrde.** Obavezno: rezervna kopija svega što se menja, proba pre upisa sa punim `.log`-om i skripta za vraćanje.
- Bez izmena `dbo` strukture i bez brisanja `dbo` podataka.
- **Turnus se ne objavljuje zaposlenima**, a pravim zaposlenima ne idu obaveštenja.
- Test podaci za 298 i 131 se ne diraju.
- Server kPrevozKP (port 5000) se ne dira.
- Formu Turnusi ne otvaraj ručno (dopunjava plan svih grupa). Plan menjaj kroz isti kod (repozitorijumi i generator), kao u 019.

## A. Ispravka 22.12. (juče) i 23.12. (danas) po Stefanovoj tabeli

Izvor: `C:\Users\Stefan\Desktop\Dorada turnus.xlsx` (Sheet1), prepisano ovde:

| Zaposleni (iz Excela) | 22.12. (juče) | 23.12. (danas) |
|---|---|---|
| Zivanovic Rasa |  | D |
| Boskovic Zoran |  | Otkazao smenu |
| Kocevski Nikola |  | N |
| Pomorisac Goran | N | izlazi iz nocne |
| Romanovic Zlatko | N | N |
| Trifkovic Boza | D | D |
| Micic Dobrivoje |  | D |
| Zivkovic Zeljko | D | N |
| Popovic Zoran |  | D |
| Petrovic Slobodan |  | D |
| Milosavljevic Danijel |  | N |
| Nadlacki Goran | D | D |
| Jancic Zivan |  | D |
| Klevernic Dejan | N |  |
| Jegarac Milovan |  | N |
| Micic Petar |  | N |
| Eremic Bojan | D | D |
| Paunovic Mirko |  | N |
| Nikolic Marko |  | D |
| Andjelkovic Petar |  | N |
| Petrovic Zarko |  | N |
| Djurovic Goran KV |  | N |
| Paramantije Mihailo |  | D |
| Dimitrijevic Stevan |  | D |
| Radovanov Jovan |  | Dezuran |

**Pravila:**
- **Povezivanje imena** kao u 019 (koristi tabelu povezivanja iz 019). „Trifkovic Boza” je verovatno Trivković Božidar, a „Zivkovic Zeljko” verovatno Živaković Željko. Nesigurno ne pogađaj, nego zapiši.
- **Prazno polje** znači da za taj dan nema podatka: taj dan se ne menja.
- **„Otkazao smenu”** (Bošković, danas): dan dobija status otkazane smene (postojeći status u planu, npr. `TurnusPlan.Otkazano`), sa napomenom. Ne briše se.
- **Upis:** dani 22. i 23.12. se upisuju kao **ručna izmena planera** (sa istorijom, `Forma` = „Dorada 020”), da ih preračun posle ne prepiše.
- **Dalje od 24.12.:** svakom zaposlenom iz tabele **prilagodi fazu turnusa po poslednjoj smeni iz tabele**. Ako je danas N, sutra je dan izlaska iz noćne prema pravilima njegovog turnusa, i tako dalje. Ponovo generiši od 24.12. do 31.01.2027, uz sva pravila (odsustva, zaključani dani, parovi i naslednici, ograničenja MS, OP, MO, MD, lekarski) i uz „kod kuće” iz tačke B.
- **Provera:** za svaki red tabele upiši u 020 očekivano i dobijeno za 22. i 23.12. i prve 4 dana posle (24.–27.12.).

## B. „Kod kuće” po kalendaru, svakog meseca isto

Ovi zaposleni su kod kuće **u istim danima svakog meseca**. Ostale dane rade po svom turnusu.

| Zaposleni | Kod kuće |
|---|---|
| Paramantije Mihailo | od 1. do 10. |
| Trifković Veselin | od 21. do kraja meseca |
| Mićić Dobrivoje | od 1. do 10. |
| Stokić Ratko | od 11. do 20. |
| Milošević Mikica | od 21. do kraja meseca |
| Đurović Goran KV | od 1. do 10. |
| Kocevski Nikola | od 1. do 10. |
| Paunović Mirko | od 11. do 20. |
| Rondić Ramiz | od 26. do 5. narednog meseca (prelazi u sledeći mesec) |
| Velinoski Jovo | od 1. do 10. |

**Zadatak:**
1. **Model:** po zaposlenom se čuva „kod kuće po kalendaru” (dan od, dan do, sa prelaskom u sledeći mesec i „do kraja meseca”), sa važenjem od datuma i istorijom. Npr. tabela `planiranje.OP_OsobljeKodKuce`, kroz skriptu `OP_08x`. Unos i izmena idu na formi **Osoblje** ili **Turnusi** (deo zaposlenog), gde je prirodnije.
2. **Generator i preračun:** u tim danima zaposleni dobija pravilo „kod kuće” (postojeće pravilo dana). Smene se ne planiraju, a odmor pre i posle se računa kao inače.
   - **Prvi radni dan posle „kod kuće” je dnevna**, a dalje se nastavlja rotacija njegovog turnusa.
   - Ako Stefan drugačije odluči, to je parametar. Zapiši pretpostavku.
3. **Odnos prema drugim pravilima:**
   - odsustvo (GO, bolovanje) ima prednost i ne briše se;
   - zaključani dani (015) se ne menjaju;
   - ako je zaposleni u PAR-u, zapiši šta se dešava sa partnerom („par razdvojen” u tim danima).
4. **Upis:** unesi ovih 10 zaposlenih (povezivanje imena kao u 019) i **ponovo generiši od 24.12. do 31.01.2027**, zajedno sa tačkom A.

## C. Radovanov Jovan i Zec Ljubiša: nije PAR nego NASLEDNIK

- Postojeću vezu **PAR (ID 9: 438 Radovanov – 451 Zec, turnus 38)** zatvori kroz postojeći tok, sa istorijom.
- Napravi **NASLEDNIK sa periodom 1 dan**, isto kao veza 8 (Grujić/Sabo): jedan dežura, drugi je slobodan, naizmenično. **Danas (23.12.) radi Radovanov**, sutra Zec, i tako redom.
- Ponovo generiši njihove dane od 23.12. (danas Radovanov „Dežuran”, kao u tabeli A).

## C2. Jedan zaposleni može da ima više veza (PAR i NASLEDNIK)

**Odluka (Stefan, 23.12.):** trenutno ograničenje da zaposleni sme da ima **samo jednu** vezu sa drugim zaposlenim **nije ispravno**. Za jednog zaposlenog može da se veže **više** zaposlenih koji ga **prate** (PAR: rade iste dane) ili **dopunjuju** (NASLEDNIK: rade kad on ne radi).

- **Uzrok:** u bazi nema jedinstvenog indeksa na `planiranje.OP_TurnusPar` (indeksi `IX_OP_TurnusPar_A` i `_B` nisu jedinstveni). Ograničenje je u kodu: repozitorijum parova, forma, provera u 017 ili `CHECK` ograničenja (`CK_OP_TurnusPar_*`). Pronađi ga i ukloni.
- **Šta i dalje mora da se odbija** (sa jasnom porukom):
  - ista veza dvaput (isti par, ista vrsta, preklopljeno važenje);
  - zaposleni vezan sam sa sobom;
  - **krug** (A prati B, B prati A preko treće osobe, ili lanac koji se vraća na početak);
  - **kontradikcija:** dve veze daju istom zaposlenom za isti dan različit raspored (npr. PAR sa X i NASLEDNIK sa X). Generator tada ne pogađa, nego takav dan označava upozorenjem na Turnusima i ostavlja ga za planera.
- **Generator i preračun** rade sa više veza:
  - svi koji **prate** istog zaposlenog dobijaju njegove dane;
  - **naslednici** se smenjuju po periodu;
  - lanci rade redom: npr. Tot ↔ Janjilović kao NASLEDNIK, a Radovac **prati** Tota kao PAR, pa Radovac radi kad i Tot;
  - zaključani dani i odsustva i dalje imaju prednost;
  - oznaka „par razdvojen” važi po vezi.
- **Kartica „Parovi”** na Turnusima prikazuje sve veze zaposlenog: lista, dodavanje više veza, zatvaranje pojedinačne.
- **Napravi vezu PAR: Radovac Franjo prati Imre Tota** (iz Stefanove tabele 019: „radi u paru sa Imre Tot”). Tot ostaje i NASLEDNIK sa Janjilovićem. Ako se ime Radovac Franjo ne poveže sigurno sa `DeSifra`, zapiši i ne pravi vezu.
- **Ugovor:** dopuni `Mobile/UGOVOR_turnusi_vrste.md`. Zaposleni može da ima više veza; server čita samo rezultat iz pogleda.
- **Test:**
  - Tot sa dve veze (NASLEDNIK Janjilović, PAR Radovac): generisan januar 2027 za sva tri zaposlena;
  - pokušaj duple veze, kruga i kontradikcije se odbija ili označava;
  - ostali parovi (Grujić/Sabo, Radovanov/Zec iz tačke C) rade isto kao pre.

## D. Filter po zvanju na formama Turnusi i Osoblje

- Na obe forme dodaj filter sa **dva checkbox-a**:
  - **„Mašinovođe i pomoćnici mašinovođe”**;
  - **„Ostalo”** (svi ostali).
- Podrazumevano su oba uključena (vide se svi). Isključen checkbox sakriva tu grupu.
- **Zvanje:** pronađi odakle se čita (verovatno `dbo.Delavci.DeSifDelMes` → `dbo.DelovnaMesta`, ili šifarnik zvanja koji Saobracaj već koristi za mašinovođe). Grupu „mašinovođe i pomoćnici” odredi po šiframa radnog mesta (spisak šifara u 020), a ne po delu naziva, ako postoji jasna šifra.
- Filter važi za prikaz (mreža plana i spisak osoblja). Ne menja generator ni podatke.
- Izbor se pamti po korisniku dok je forma otvorena. Pamćenje između pokretanja je opciono.

## Test i kraj

1. **Skripte:** proba, pa `-Potvrdi`, sa punim logovima. Rezervna kopija i vraćanje kao u 019.
2. **Provera:**
   - tabela A (22.–27.12.);
   - za svakog iz tabele B prikaz januara 2027 (dani „kod kuće” i prvi radni dan posle);
   - Radovanov i Zec 23.–30.12.;
   - spisak šifara zvanja za filter.
3. **Kontrola:** plan pre 22.12., odsustva, zahtevi i test podaci za 298 i 131 nisu dirani. Zaposleni van tabela A i B i van veze iz C su isti kao pre (kontrolni zbir).
4. Popuni u 020: „Izmene”, „Povezivanje imena”, „Provera”, „Spisak za Stefana” i vremena `COMMIT`-a.
5. Commit `[mobile] 020: …` (skripte, kod, 020; `.log` ne ide u git), `git pull --ff-only`, push bez `--force`. Build Debug mora da prođe.

---

## Izmene

**Baza (Perftech_Beograd, šema `planiranje`; dbo se samo čita):**

| Vreme | Skripta / program | Šta | Log |
|---|---|---|---|
| 23.12. 11:48 | `OP_084_Osoblje_kod_kuce_kalendar.sql` -Potvrdi | nove tabele `OP_OsobljeKodKuce` (kalendar „kod kuće”: DanOd, DanDo – prazno = kraj meseca, DanOd > DanDo = preko granice meseca, VaziOd/VaziDo, PrviDanPosle D/X) i `OP_OsobljeKodKuceIstorija`; proba na 298 u SAVE TRANSACTION | `.proba.log`, `.log` (lokalno, ne u git-u) |
| 23.12. 12:07:25 | `OP_085_Rezervna_kopija_pre_020.sql` -Potvrdi | rezervna kopija `bkp_OP085_PlanDan` (3239 dana od 22.12., bez 298/131), `_Smena` (1087), `_PomakPromena` (94), `_OsobljePlan` (118), `_Par` (5), `_PeriodRadnik` (1), `_KodKuce` (0); serija 2026-12-23 12:07:25.307 | isto |
| 23.12. 12:08:09 | probni program `Test020` (potvrdi) – isti kod kao forme (repozitorijumi i generator) | ceo zadatak A, B, C, C2 u jednoj transakciji (posle probe u 12:05, 0 grešaka) | scratchpad `h020\potvrdi.log` |
| 23.12. 12:08:21 | `OP_085_Vracanje.sql` – **samo proba** (ROLLBACK, provera prošla) | vraća plan od 22.12., izmene turnusa, osoblje, veze, period radnika i kalendar iz kopije; briše veze #14 i #15 i 10 kalendara | `OP_085_Vracanje.proba.log` |

Šta je upisano (Test020):
- **A:** 29 dana kao ručna izmena planera (uloga P, `Izmenio = Claude 020`) za 22. i 23.12., uz istoriju (`Forma = Dorada 020`, razlog „tabela dd.MM.: X”) i smenu iz plana; Bošković 23.12. ostaje X, samo napomena „Dorada 020: otkazao smenu”; 19 izmena turnusa od 24.12. (faza po poslednjoj smeni), pa preračun od 24.12. do 31.01.2027.
- **B:** 10 kalendara (ID 2–11) sa VaziOd 24.12.2026, prvi dan posle = dnevna; preračun od 24.12. za svakog.
- **C:** PAR #9 (438–451) zatvoren sa važenjem do 23.12. (razlog „prelaze u NASLEDNIK”); nova veza **#14 NASLEDNIK** A = Zec 451, B = Radovanov 438, turnus 38, period 1, od 24.12. (Zec 24.12., Radovanov 25.12., ukrug; Radovanov je 23.12. dežuran po tabeli A).
- **C2:** nova veza **#15 PAR** Tot 272 → Radovac 139, turnus 37, od 24.12. Tot sada ima dve veze (#3 NASLEDNIK sa Janjilovićem od 01.01. i #15 PAR).
- Istorija plana: 933 reda sa `Forma = Dorada 020`; istorija kalendara 10 redova (UNOS).

**Kod (Saobracaj, Debug x86 prolazi):**
- `Pravila/KodKuce.cs` – `KalendarKodKuce` (period u mesecu, preko granice meseca, dan koji mesec nema = poslednji dan); simulacija: kalendarski blok traje dok traje kalendar, zatim prvi radni dan = dnevna; „mesec bez bloka” i pravilo početka bloka se ne primenjuju na kalendar.
- `Podaci/TurnusPlanRepo.Kalendar.cs` (novo) – čitanje, `DodajKalendar` / `IzmeniKalendar` / `ZatvoriKalendar` uz istoriju i preračun od sutra (ili od VaziOd); odbija ceo mesec, preklapanje i prošle datume.
- `Podaci/TurnusPlanRepo.KodKuce.cs`, `TurnusPlanRepo.cs` – generator koristi kalendar; upozorenje za kalendar na turnusu bez „kod kuće”; `RadnikTurnusa.Zvanje`.
- `Podaci/TurnusVrsteRepo.cs` – više veza po zaposlenom: `VezeRadnika`, `ProveriVezu` (sam sa sobom, dupla, kontradikcija PAR/NASLEDNIK istog para, zaposleni prati najviše jednog vođu, krug), `KontradikcijeVeza` za postojeće podatke, `ZatvoriPar` u transakciji.
- `Podaci/TurnusPlanRepo.Parovi.cs` – lanci veza (`LanacPara`, `TopoloskiRed`): pratioci dobijaju dane vođe, lanci redom; dani kalendara oba zaposlena = „par razdvojen”.
- `Forme/frmOPTurnusi.Parovi.cs` – kartica „Parovi”: izbor zaposlenog prikazuje sve njegove veze, „Zatvori” zatvara izabranu vezu; oznaka dana „Kod kuće po kalendaru” i upozorenje „Veze (020): kontradikcija”.
- `Forme/frmOPTurnusi.Plan.cs`, `Forme/frmOPOsoblje*.cs`, `Podaci/OsobljeRepo.cs`, `Pravila/ZvanjeOsoblja.cs` (novo) – filter po zvanju (dva polja, oba uključena, pamti se dok je forma otvorena, samo prikaz); na Osoblju dugme „Kod kuće (kalendar)…”.
- `Mobile/UGOVOR_turnusi_vrste.md` – dopuna: više veza po zaposlenom i kalendar „kod kuće”.

## Povezivanje imena

| U tabeli | U bazi (DeSifra) | Napomena |
|---|---|---|
| Živanović | ŽIVANOVIĆ RAŠA (379) | |
| Bošković | BOŠKOVIĆ ZORAN (388) | |
| Kocevski | KOCEVSKI NIKOLA (366), t.29 | |
| Pomorišac | POMORIŠAC GORAN (101) | |
| Romanović | ROMANOVIĆ ZLATKO (367) | |
| Trivković Božidar | TRIVKOVIĆ BOŽIDAR (197) | ≠ Trifković Veselin (282) |
| Mićić Dobrivoje / Mićić D. | MIĆIĆ DOBRIVOJE (52), t.29 | ≠ Micić Petar (25) |
| Živković | ŽIVKOVIĆ ŽELJKO (347) | |
| Popović Zoran | POPOVIĆ ZORAN (393) | |
| Petrović Slobodan | PETROVIĆ SLOBODAN (391) | |
| Milosavljević | MILOSAVLJEVIĆ DANIJEL (374) | |
| Nadlački | NADLAČKI GORAN (417) | |
| Jančić | JANČIĆ ŽIVAN (415) | |
| Klevernić | KLEVERNIĆ DEJAN (312) | |
| Jegarac | JEGARAC MILOVAN (53) | |
| Micić Petar | MICIĆ PETAR (25) | |
| Eremić | EREMIĆ BOJAN (376) | |
| Paunović | PAUNOVIĆ MIRKO (218), t.29 | |
| Nikolić Marko | NIKOLIĆ MARKO (385) | |
| Anđelković | ANĐELKOVIĆ PETAR (408) | |
| Petrović Žarko | PETROVIĆ ŽARKO (150) | |
| Đurović kv | ĐUROVIĆ GORAN KV (338), t.29 | |
| Parmantije | PARMANTIJE MIHAJLO (364), t.29 | |
| Dimitrijević | DIMITRIJEVIĆ STEVAN (336), t.13 | |
| Radovanov | RADOVANOV JOVAN (438), t.38 | |
| Zec | ZEC LJUBIŠA (451), t.38 | |
| Trifković Veselin | TRIFKOVIĆ VESELIN (282), t.29 | |
| Stokić | STOKIĆ RATKO (373), t.29 | |
| Milošević | MILOŠEVIĆ MIKICA (281), t.29 | |
| Rondić | RONDIĆ RAMIZ (425), t.14 do 25.12., od 26.12. t.29 | |
| Velinoski | VELINOVSKI JOVO (365), t.29 | u bazi „Velinovski” |
| Tot | TOT IMRE (272), t.37 | |
| Janjilović | JANJILOVIĆ MILORAD (292), t.37 | |
| Radovac | RADOVAC FRANJO (139), t.37 | |

Sva imena su povezana jednoznačno; nijedno ime nije ostalo nepovezano.

## Provera

Proba 12:05 (ROLLBACK, 0 grešaka), potvrda 12:08:09 (iste provere u istoj transakciji pre COMMIT-a, 0 grešaka), SELECT posle COMMIT-a: istorija 933, kalendara 10, izmena turnusa 116 (94 + 22), ručnih dana 22./23.12. 29, objave 3 i push obaveštenja 66 (isto kao pre).

**Tabela A, 22.–27.12.** (R = odmor iz noćne, Ž = dežurstvo 24h, K = kod kuće, X = otkazan; očekivano 24.–27. = niz turnusa posle poslednje smene):

| DeSifra | Zaposleni | Bilo 22.–27. | Dobijeno 22.–27. | Očekivano 24.–27. | |
|---|---|---|---|---|---|
| 379 | Živanović | D N R S D N | D **D** N R S D | N R S D | OK |
| 388 | Bošković | D X(N) R S D N | D X(N) R S D N | (bez izmene) | OK |
| 366 | Kocevski | N K K K K K | N **N** S D N S | S D N S | OK |
| 101 | Pomorišac | D N R S D N | **N R** S D N R | S D N R | OK |
| 367 | Romanović | S D N R S D | **N N** R S D N | R S D N | OK |
| 197 | Trivković B. | D N R S D N | D **D** N R S D | N R S D | OK |
| 52 | Mićić D. | D N K K K K | D **D** N S D N | N S D N | OK |
| 347 | Živković | S D N R S D | **D N** R S D N | R S D N | OK |
| 393 | Popović Z. | N R S D N R | N **D** N R S D | N R S D | OK |
| 391 | Petrović S. | N R S D N R | N **D** N R S D | N R S D | OK |
| 374 | Milosavljević | R S D N R S | R **N** R S D N | R S D N | OK |
| 417 | Nadlački | R S D N R S | **D D** N R S D | N R S D | OK |
| 415 | Jančić | D N R S D N | D **D** N R S D | N R S D | OK |
| 312 | Klevernić | D N R S D N | **N** N R S D N | R S D N | OK |
| 53 | Jegarac | N R S D N R | N **N** R S D N | R S D N | OK |
| 25 | Micić P. | N R S D N R | N **N** R S D N | R S D N | OK |
| 376 | Eremić | S D N R S D | **D** D N R S D | N R S D | OK |
| 218 | Paunović | S D N K K K | S **N** S D N S | S D N S | OK |
| 385 | Nikolić M. | R S N R S D | R **D** N R S D | N R S D | OK |
| 408 | Anđelković | S D N R S D | S **N** R S D N | R S D N | OK |
| 150 | Petrović Ž. | R R S D N R | R **N** R S D N | R S D N | OK |
| 338 | Đurović kv | K K K K K K | K **N** S D N S | S D N S | OK |
| 364 | Parmantije | N K K K K K | N **D** N S D N | N S D N | OK |
| 336 | Dimitrijević | N R S D N R | N **D** N R S D | N R S D | OK |
| 438 | Radovanov | S S Ž S Ž S | S **Ž** S Ž S Ž | S Ž S Ž | OK |

**Tabela B, januar 2027** (01.–31.; „(il)”, „(sl)” = oznaka odsustva koja je već bila u planu):

| DeSifra | Zaposleni | Kod kuće | Januar 2027 | |
|---|---|---|---|---|
| 364 | Parmantije | 1.–10. | K×10, od 11.: D N S … | OK |
| 282 | Trifković V. | 21.–kraj | D N S … do 20., K 21.–31. | OK |
| 52 | Mićić D. | 1.–10. | K×10, od 11.: D N S D, od 15. sa oznakom (il) | OK |
| 373 | Stokić | 11.–20. | N S D … do 10., K 11.–20. (20. sa (sl)), 21.: D | OK |
| 281 | Milošević | 21.–kraj | D N S … do 20., K 21.–31. | OK |
| 338 | Đurović kv | 1.–10. | K×10, od 11.: D N S … | OK |
| 366 | Kocevski | 1.–10. | K×10, od 11.: D N S … | OK |
| 218 | Paunović | 11.–20. | N S D … do 10., K 11.–20. (20. sa (sl)), 21.: D | OK |
| 425 | Rondić | 26.–5. | K 1.–5., 6.: D N S …, K 26.–31. | OK |
| 365 | Velinovski | 1.–10. | K×10, od 11.: D N S … | OK |

Decembar 24.–31.: Trifković V. i Milošević K (21.–31.); Rondić D D (teren 14), od 26.12. K; ostali rade (S D N …).

**C – Radovanov / Zec 23.–30.12.:**

| | 23 | 24 | 25 | 26 | 27 | 28 | 29 | 30 |
|---|---|---|---|---|---|---|---|---|
| Radovanov 438 | Ž | S | Ž | S | Ž | S (go) | Ž (go) | S (go) |
| Zec 451 | S | Ž | S | Ž | S | Ž | S | Ž |

**C2 – januar 2027:** Tot 272: Ž 1.–15., S 16.–30., Ž 31.; Janjilović 292: S 1.–15., Ž 16.–30., S 31.; Radovac 139: isto kao Tot (0 razlika). Tot i Janjilović nikad isti dan (0). Ostali parovi rade kao pre (#8 481/480 i 298/131 u kontrolnom zbiru – isto).

**C2 – odbijanje:** dupla veza (Tot → Radovac još jednom), kontradikcija (Tot – Radovac kao NASLEDNIK), Radovac bi pratio i Janjilovića (dva vođe), sam sa sobom, obrnut smer iste veze – sve odbijeno i ništa nije upisano; krug 1 → 2 → 3 → 1 (sintetički) odbijen; ista veza van perioda i lanac 1 → 2 → 3 → 4 dozvoljeni; kontradikcija u postojećim podacima se označava upozorenjem dana.

**Kontrola (kontrolni zbir pre → posle, ISTO):** plan pre 22.12. (22), plan ostalih zaposlenih od 22.12. (1925), njihove smene (592) i izmene turnusa (56), plan i smene 298/131 (86/10), smene pre 22.12. (16), OP_Odsustvo (3), zaključani dani (13), mobilni zahtevi (22), objave (3), push obaveštenja (66), obaveštenja odsustva (11), turnusi, stavke, pravila dana, grupe, ostale veze. Turnus nije objavljen i nijedno obaveštenje nije poslato.

**Generator posle 020 (proba po grupama, bez upisa):** sve grupe 0 promena, osim O 225 (6 izmena za 326 – nije iz 020) i M 301 (155, 167, 312 – oni su u grupi O 301, gde je 0 promena; grupu M 301 vide samo zato što im je i matična stanica 301).

**Šifre zvanja za filter** (`dbo.Delavci.DeSifDelMes` → `dbo.DelovnaMesta`):
- „Mašinovođe i pomoćnici mašinovođe”: 9 Mašinovođa otvorene pruge, 10 Mašinovođa na manevri, 11 Pomoćnik mašinovođe – otkazano, 19 Mašinovođa (53 u planiranju), 20 Mašinovođa u Smederevu, 31 Pripravnik mašinovođa, 35 Pomoćnik mašinovođe – staro, 76 Pomoć mašinovođe (6), 77 Pripravnik pomoćnik mašinovođe.
- „Ostalo”: sve druge šifre i zaposleni bez šifre – u planiranju 6 Šef sekcije (1), 7 Manevrista (1), 8 Vozovođa (10), 22 Pregledač kola (14), 24 Programer (1), 70 Šef OJ IT (1).

## Spisak za Stefana

1. **Radovanov je na godišnjem 28.–30.12.**, a po smeni sa Zecom dežura 29.12. Taj dan nema dežurnog (Zec je slobodan). Generator to ne rešava sam – odluka je na planeru (npr. Zec 29.12.).
2. **Tot je na godišnjem 24.–31.12.** (dežurstvo sa oznakom „go”), a Radovac po PAR-u dežura tih dana sam. Proveri da li je tako i zamišljeno.
3. **Klevernić 22. i 23.12.:** po tabeli 22.12. N, a 23.12. prazno (ostalo N). Ako 23.12. nije radio noćnu, 23.12. treba R, a od 24.12. S.
4. **Romanović:** po tabeli N i 22. i 23.12. (dve noćne zaredom) – upisano tako, od 24.12. R.
5. **Bošković 23.12.:** dan je ostao X (otkazan, ranije upisao admin „Bolestan”) uz napomenu „otkazao smenu”; faza od 24.12. nije menjana (R S D N).
6. **Novi kalendari menjaju decembar:** Velinovski, Mićić, Kocevski, Parmantije i Đurović više nisu kod kuće 24.–31.12. (njihov period je 1.–10.), nego rade. Trifković V. i Milošević su kod kuće 21.–31.12.
7. **Kocevski:** stari red u `OP_TurnusPeriodRadnik` (pomeren blok kod kuće) više se ne koristi, jer važi kalendar.
8. **Oznake odsustva iz plana:** Mićić D. od 15.01. „il”, Stokić i Paunović 20.01. „sl” – bile su u planu i ranije; kalendar ih nije menjao.
9. **Admin izmene od jutros (10:17–10:52)** za zaposlene iz tabele A su zamenjene tabelom 22./23.12. i preračunom od 24.12. (u istoriji ostaje stanje pre).
10. **Grupa O 225:** generator bi zaposlenom 326 promenio 6 dana – nije deo 020, nije dirano.
11. **NASLEDNIK i pratilac:** pravilo „zaposleni prati najviše jednog vođu” pokriva PAR; zaposleni koji je pratilac u jednom PAR-u a član NASLEDNIK veze sa drugim nije posebno zabranjen – generator tada daje upozorenje dana (kontradikcija), a ne odbija vezu.
12. **Vraćanje:** `OP_085_Vracanje.sql -Potvrdi` vraća sve iz kopije `bkp_OP085_*` (serija 12:07:25.307). Proba je prošla; ne pokretati bez potrebe.

## Odgovori Stefana (23.12.) i dopuna 020b

| # | Odgovor | Urađeno |
|---|---|---|
| 1 | Za vreme godišnjeg dežura Zec, posle godišnjeg po pravilu. | Radovanov je na godišnjem **28.12.–04.01.** (ne samo do 30.12.). Zec dežura svih 8 dana, a Radovanovljeva dežurstva 29.12., 31.12., 02.01. i 04.01. upisana su kao ručna izmena planera (Zec Ž, Radovanov S). Od 05.01. važi redovno smenjivanje: 05.01. Zec, 06.01. Radovanov … |
| 2 | Radovac dežura sam, prati turnus bez obzira na godišnje. | Tako je već bilo – bez izmene. |
| 3 | Klevernić – sam odluči. | Ostaje 22.12. N, 23.12. N, od 24.12. R S D N (isto kao Romanović po odgovoru 4). |
| 4 | Ako je danas noćna u Excelu, a po turnusu je juče trebalo da bude noćna, ostaje tako. | Romanović N, N – bez izmene. |
| 5, 7, 8 | Tako je. | Bez izmene. |
| 6 | Menjaj po današnjem radu i po pravilima za odlazak kući. | Pravilo „blok kod kuće počinje posle noćne” sada važi i za kalendar: dnevna dan pre kalendarskog bloka postaje noćna (`KodKuce.Korak`). Promenjeno 31.12.: Đurović, Kocevski i Velinovski D → **N**, pa 01.01. odlaze kući. Ostali već odlaze posle noćne (ili posle odmora iz noćne). Rondić do 25.12. radi na terenu (turnus 14), pa je ostao izuzetak. |
| 9 | Zadrži današnje izmene, turnus nadalje po pravilu od prve smene od danas. | Jutrošnje admin izmene za 20, 140 i 258 su netaknute. Za zaposlene iz tabele važi tabela 22./23.12., a turnus nadalje ide od današnje smene (to je već urađeno u 020). Kod 385 se tabela i admin izmena poklapaju; kod 150 tabela kaže 23.12. N (admin je stavio R) – važi tabela. |
| 10 | 326 – izmeni. | Grupa O 225 generisana: 326 ima 6 promenjenih dana (blok kod kuće u januaru pomeren sa 16.–25.01. na 19.–28.01. po pravilu generatora; ceo period je i dalje sa oznakom odsustva „il”). |
| 11 | Neka ostane upozorenje. | Bez izmene. |

**Upis 020b (23.12.):**
- **13:12:45** – `OP_086_Rezervna_kopija_pre_020b.sql` -Potvrdi; serija 13:12:45.750: PlanDan 3239, Smena 1118, PomakPromena 116, Par 7, KodKuce 10;
- **13:12:49** – Test020b potvrdi: 0 grešaka. Istorija ima 17 redova sa `Forma = Dorada 020b`. Kontrolni zbir svih ostalih zaposlenih, 298/131, odsustava, zahteva, objava i obaveštenja je isti;
- **13:12:51** – `OP_086_Vracanje.sql`, samo proba (ROLLBACK, provera prošla).

Posle 020b je generator po svim grupama O usklađen (0 promena). Grupa M 301 i dalje „vidi” 155, 167 i 312, koji su u grupi O 301 (vidi gore).

| Radovanov / Zec | 23 | 24 | 25 | 26 | 27 | 28 | 29 | 30 | 31 | 01 | 02 | 03 | 04 | 05 | 06 |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Radovanov 438 | Ž | S | Ž | S | Ž | go | go | go | go | go | go | go | go | S | Ž |
| Zec 451 | S | Ž | S | Ž | S | Ž | Ž | Ž | Ž | Ž | Ž | Ž | Ž | Ž | S |

## Dopuna D (Stefan 23.12.): dva odvojena spiska na Generisanju

Mreža plana na Generisanju (i na Pregledu) sada prikazuje zaposlene kao **dva odvojena spiska**: prvo naslov „Mašinovođe i pomoćnici mašinovođe (N)” i ti zaposleni, pa naslov „Ostalo (N)” i ostali. Redosled unutar grupe je isti kao pre. Polja za izbor (oba uključena) i dalje skrivaju celu grupu. Naslov grupe je red bez dana: ne bira se, ne prevlači se i nema menija; strelice gore i dole ga preskaču. Pokrivenost D / N se i dalje računa nad svima. Primer (OJ 225): 11 mašinovođa i pomoćnika, pa 5 ostalih. Izmene: `Kontrole/PlanTurnusa.cs` (`RedPlanaTurnusa.Naslov`), `Forme/frmOPTurnusi.Plan.cs` (`PoZvanju`). Baza nije menjana.
