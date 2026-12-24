# Ugovor: vrste turnusa „Na poziv” i „Dežurstvo 24h”, parovi (Saobracaj ↔ kPrevozKP)

Verzija: 017, 22.12.2026. Šema: skripta `Saobracaj/Planiranje/SQL/OP_081_Turnus_vrste_i_parovi.sql`,
izvršena na Perftech_Beograd 22.12.2026. u 11:05 (proba, pa `-Potvrdi`).

Saobracaj upisuje vrstu turnusa, potvrđene radne dane i parove. Server (telefon, web) za ovaj deo **samo čita** pogled
`planiranje.OP_vTurnusZaposlenogDan` i svoju tabelu prijava `dbo.ZaposleniPrijava`. Server ne piše u tabele iz OP_081.

## 1. Vrste turnusa

| Vrsta (`VrstaTurnusa`) | Značenje | Plan smena (`OP_TurnusPlanDan`) |
|---|---|---|
| `Redovni` | dosadašnji turnusi (sa stavkama) | da – kao do sada (ugovor 009) |
| `NaPoziv` | zaposleni je samo upisan u turnus; radi kad ga pozovu | **nema** – `PlanDanID` je NULL |
| `Dezurstvo24h` | period od `TrajanjeDana` dana u kome dežura 24 h i može da radi svakog dana, pa period odmora (isto toliko dana) | da – dan dežurstva je red plana sa pravilom „Dežurstvo 24h” (tip `O`, bez vremena smene) |

Turnus bez reda u `planiranje.OP_TurnusVrsta` je `Redovni`. Parametri odmora postoje samo za vrstu koja ih ima
(sada samo `Dezurstvo24h`: 12 h u 24 h, 6 h odmora; menja ih planer na formi Turnusi, kartica „Vrsta turnusa”, uz istoriju u `OP_TurnusVrstaIstorija`).

## 2. Pogled `planiranje.OP_vTurnusZaposlenogDan`

Jedan red po zaposlenom iz `planiranje.OP_OsobljePlan` i datumu od 01.01.2026. do 09.08.2031.
**Uvek filtrirati po zaposlenom i datumu** (`WHERE DeSifra = @ja AND Datum BETWEEN @od AND @do`); pogled nema smisla čitati bez filtera.

| Kolona | Tip | Značenje |
|---|---|---|
| `DeSifra` | int | zaposleni (`dbo.Delavci.DeSifra`) |
| `Datum` | date | dan |
| `TurnusID`, `TurnusNaziv` | int, nvarchar | turnus tog dana: turnus reda plana; bez reda – poslednja izmena turnusa (`OP_TurnusPomakPromena`) do tog dana; inače turnus radnika (`OP_OsobljePlan.TurnusID`) |
| `VrstaTurnusa` | varchar(12) | `Redovni` / `NaPoziv` / `Dezurstvo24h`; NULL = radnik bez turnusa |
| `TrajanjeDana` | int | dužina perioda dežurstva (samo `Dezurstvo24h`) |
| `SatiRadaU24h`, `MinOdmorPosleH` | decimal(5,2) | pravilo odmora (tačka 4); NULL = vrsta nema to pravilo |
| `PlanDanID`, `Tip`, `Status`, `Odsustvo` | | red plana tog dana (NULL ako ga nema). `Status` `P`/`V`/`X` kao u 009 |
| `UPerioduDezurstva` | bit | 1 = dan je dan dežurstva u planu (pravilo „Dežurstvo 24h”, nije otkazan) |
| `DezurstvoOd`, `DezurstvoDo` | date | granice neprekinutog niza dana dežurstva kome dan pripada (samo kad je `UPerioduDezurstva` = 1) |
| `PotvrdjenRadniDan` | bit | 1 = postoji aktivna potvrda radnog dana (`OP_TurnusPotvrdjenDan`, nije poništena) |
| `PotvrdjenDanID` | int | ID potvrde |
| `PotvrdjenOd`, `PotvrdjenDo` | datetime | vreme rada ako je uneto (sada uvek mogu biti NULL – kasnija dorada) |
| `PotvrdaIzvor`, `Potvrdio`, `PotvrdjenoKada` | | ko je i kad potvrdio (`Saobracaj` / `Mobilna` / `Web`) |

Napomena: dan dežurstva koji je zaključan odobrenim zahtevom (015, npr. godišnji odmor) ostaje red sa svojim tipom i prekida niz
(`UPerioduDezurstva` = 0 za taj dan). Prijave smene **nisu** u pogledu (performanse) – server ih čita iz svoje tabele.

## 3. Šta telefon i web prikazuju

| Vrsta dana | Prikaz | Izvor |
|---|---|---|
| `Redovni` | kao do sada (plan, objava, zahtevi – ugovor 009/015) | `OP_TurnusPlanDan` |
| `NaPoziv` | **samo dani kada je radio**: `PotvrdjenRadniDan = 1` (uz `PotvrdjenOd`–`PotvrdjenDo` kad postoje). Ostali dani se ne prikazuju kao smena. | pogled |
| `Dezurstvo24h` | **period dežurstva** (`DezurstvoOd`–`DezurstvoDo` za dane sa `UPerioduDezurstva = 1`) i **dani kada je radio** | pogled + `dbo.ZaposleniPrijava` |

„Radio” za dežurstvo: dan `d` ima prijavu smene zaposlenog koja ga preseca (`DatumPrijave < d + 1` i (`DatumOdjave` IS NULL ili `DatumOdjave >= d`))
**ili** `PotvrdjenRadniDan = 1`. Za „Na poziv” važi samo potvrda (odluka 017).

Za ove dve vrste **nema radnji**: telefon/web ne nudi izmenu smene (`Mobile_TurnusZahtev`) ni zamenu za dane čija je
`VrstaTurnusa` `NaPoziv` ili `Dezurstvo24h`, a server takav zahtev odbija porukom „Za turnus „Na poziv” / „Dežurstvo 24h” nema izmene smene.”
**Zahtev za odsustvo ostaje dozvoljen** za obe vrste (odluka Stefana 22.12.): „Slobodni dani” – godišnji odmor i slobodan dan –
radi kao do sada (`dbo.EvidencijaZahteva`, ugovor 015). Zabranjena je **samo izmena smene**.
- Server pri slanju zahteva (`EmployeeFreeDaysController.Save`) proverava samo zaključane dane i plan ne traži – zato radi i za „Na poziv”.
- Odobreno odsustvo na danu „Na poziv” nema red plana, pa je kolona pogleda `Odsustvo` NULL. Dan je ipak zaključan
  (`OP_vTurnusPlanDanZakljucan`) i ima red u `OP_Odsustvo` („Zahtev #N”) – server takvo odsustvo prikazuje iz zaključanih dana /
  `OP_Odsustvo`, ne iz pogleda. Na danima sa planom (dežurstvo) odsustvo je u planu kao do sada (`Odsustvo` = GO/SD).
- Proveru je 22.12. uradila proba procedure `OP_OdluciZahtevOdsustva` za 298 (SD i GO na danima „Na poziv”, odobri / naknadno odbij / odbij,
  sve u transakciji, ROLLBACK) – bez greške.

Objava (009): zaposleni na dežurstvu ima redove plana pa dobija obaveštenje „Turnus” / „TurnusPromena” kao i do sada.
Zaposleni „Na poziv” nema dane plana – objava ga preskače; potvrda radnog dana ne šalje obaveštenje.

## 4. Pravilo odmora pri prijavi smene (radi server)

Pri prijavi zaposlenog `Z` u trenutku `t` (srpsko vreme):

**Novo pravilo važi samo za prijavu na dan dežurstva** (odluka Stefana 22.12.). Za sve ostale prijave – drugi turnusi, „Na poziv”,
i dani odmora / odsustva radnika na dežurnom turnusu – ostaje staro pravilo servera (14 h / 6 h).

1. Pročitaj `UPerioduDezurstva`, `SatiRadaU24h` i `MinOdmorPosleH` iz pogleda za `DeSifra = Z` i `Datum = CAST(t AS date)`.
2. Ako je `UPerioduDezurstva` ≠ 1 ili su parametri NULL – važi postojeće pravilo servera (< 6 h od odjave posle smene ≥ 14 h).
   Pažnja: pogled daje `SatiRadaU24h`/`MinOdmorPosleH` za **svaki** dan dežurnog turnusa (i dane odmora u ciklusu), pa server
   mora da proveri `UPerioduDezurstva = 1`, ne samo da parametri nisu NULL.
3. Inače:
   - `rad` = zbir sati prijava zaposlenog u intervalu `[t − 24 h, t)`; deo prijave van intervala se ne broji, preklapanja se broje jednom,
     otvorena prijava traje do `t`;
   - `odmor` = `t` − poslednja `DatumOdjave` ≤ `t`;
   - ako je `rad ≥ SatiRadaU24h` i `odmor < MinOdmorPosleH` → **prekršaj**: prijava se odbija, upisuje se napomena dispečeru
     i šalje mejl dispečerima, isto kao kod današnjeg pravila;
   - inače je prijava dozvoljena odmah.

Primeri (12 h / 6 h): smena 08–20, prijava u 01:00 → odbijena (rad 12 h, odmor 5 h); prijava u 02:00 → dozvoljena;
smena 08–18, prijava u 20:00 → dozvoljena (rad 10 h); smene 06–12 i 13–19, prijava u 23:00 → odbijena (rad 12 h, odmor 4 h).

Saobracaj računa isto (`Saobracaj/Planiranje/Pravila/PraviloOdmora.cs`) nad `dbo.ZaposleniPrijava` i prekršaj prikazuje kao upozorenje
na danu prijave u mreži plana (forma Turnusi), samo za prijave na dan dežurstva – ne blokira ništa.

## 5. Parovi (informativno)

`planiranje.OP_TurnusPar` (+ `OP_TurnusParIstorija`): `DeSifraA`, `DeSifraB`, `Vrsta` (`PAR` | `NASLEDNIK`), `TurnusID`, `Od`, `Do`, `PeriodDana`, `Aktivan`.
Saobracaj par već upisuje u plan oba zaposlena (`OP_TurnusPlanDan`), pa server **ne mora** da čita parove: plan i pogled su dovoljni.
„Par razdvojen” (odobren zahtev jednog zaposlenog dok važi PAR) je samo oznaka u Saobracaju; zahtev i dalje važi samo za tog zaposlenog.
„Zatvori” par (odluka Stefana 22.12.) **ne vraća prethodni turnus automatski**: partner zadržava plan do datuma zatvaranja,
posle toga planer sam odlučuje. Server zato ništa posebno ne radi pri zatvaranju para – važi plan i pogled.

**Više veza po zaposlenom (020, 23.12.2026):** jedan zaposleni može imati više redova u `OP_TurnusPar` (npr. Tot 272: NASLEDNIK #3 sa Janjilovićem
i PAR #15 – Radovac 139 ga prati). Saobracaj pri upisu veze odbija: zaposlenog vezanog sa samim sobom, duplu vezu istog para u istom periodu,
PAR i NASLEDNIK istog para u istom periodu (kontradikcija), pratioca koji bi u istom periodu pratio dve osobe i krug (vođa prati svog pratioca).
Pratioci dobijaju dane vođe, naslednici se smenjuju, lanci (A → B → C) se računaju redom; kontradikcija u postojećim podacima se samo
označava upozorenjem dana i ostaje planeru. Za server se ništa ne menja: sve je već upisano u plan oba (svih) zaposlenih.

## 5a. „Kod kuće” po kalendaru (020, informativno)

`planiranje.OP_OsobljeKodKuce` (+ `OP_OsobljeKodKuceIstorija`): `DeSifra`, `DanOd`, `DanDo` (NULL = do kraja meseca; `DanOd > DanDo` = preko
granice meseca, npr. 26.–5.), `VaziOd`, `VaziDo`, `PrviDanPosle` (`D` = prvi radni dan posle perioda je dnevna), `Aktivan`.
Saobracaj po kalendaru upisuje dane „kod kuće” (pravilo 8) u `OP_TurnusPlanDan`; odsustvo ima prednost, zaključani dani se ne menjaju.
Server tabelu ne mora da čita – plan i pogled `OP_vTurnusZaposlenogDan` su dovoljni.

## 6. Primer upita (SQL Server 2008 R2, nivo 80)

```sql
-- Dani zaposlenog za prikaz meseca (telefon/web)
SELECT Datum, VrstaTurnusa, TurnusNaziv, PlanDanID, Tip, Status, UPerioduDezurstva, DezurstvoOd, DezurstvoDo,
       PotvrdjenRadniDan, PotvrdjenOd, PotvrdjenDo
FROM planiranje.OP_vTurnusZaposlenogDan
WHERE DeSifra = @ja AND Datum >= @od AND Datum < @do
ORDER BY Datum;

-- Parametri pravila odmora pri prijavi: novo pravilo samo kada je UPerioduDezurstva = 1, inače staro (14 h / 6 h)
SELECT VrstaTurnusa, UPerioduDezurstva, SatiRadaU24h, MinOdmorPosleH
FROM planiranje.OP_vTurnusZaposlenogDan
WHERE DeSifra = @ja AND Datum = CAST(@t AS date);
```

## 7. Test podaci (samo 298 `stefan.o` i 131 `panta`)

| Šta | Stanje |
|---|---|
| Turnusi | 36 „[TEST] 017 Na poziv”, 37 „[TEST] 017 Dežurstvo 15” (15 dana, 12 h / 6 h), 38 „[TEST] 017 Redovni” (D, N, S, S) |
| 298 | do 22.12.2026 turnus 29; 23.–24.12. **Na poziv** (23.12. potvrđen radni dan 08:00–16:00, ID 3; 24.12. potvrda ID 4 poništena); 25.–31.12. **PAR #1** sa 131 (31.12. zaključan – „par razdvojen”); od 01.01.2027 **dežurstvo** (NASLEDNIK #2): 01.–15.01. i od 31.01. ukrug |
| 131 | dodat u planiranje 22.12. (OJ 148, turnus 38); 25.–31.12. PAR #1 (A); od 01.01.2027 dežurstvo turnusa 37, period dežurstva 16.–30.01. |
| Objava | januar 2027 objavljen za oba (obaveštenja 137 „TurnusPromena” za 298 i 138 „Turnus” za 131, sa „[TEST]”) |
