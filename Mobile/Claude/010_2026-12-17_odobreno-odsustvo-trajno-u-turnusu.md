# 010 – Saobracaj: odobreno odsustvo mora trajno da ostane u turnusu i da se vidi svuda

Datum: 17.12.2026.
Status: **završeno** (Faze 1–3, `OP_078` COMMIT 17.12.2026 19:34, testirano na 298 / 131); otvorena pitanja 2–6 čekaju odluku
Repo: **Saobracaj**, folder `C:\Users\Stefan\source\repos\Saobracaj_mobile`, grana `mobile`.
Par sa: **kPrevozKP 010** (kalendar na telefonu i webu čita odsustvo i iz plana).

> **Jezik:** sve na srpskom (latinica), osim naziva iz koda i komandi.

---

## Prompt / zahtev (za Claude Code)

Važe sva pravila iz `CLAUDE.md` i fajlova `Mobile/Claude/007`–`009`:
- grana `mobile` → `master` posle svakog commita, bez `--force`;
- klik, kucanje i slike ekrana samo u tvojim prozorima;
- upisi tokom testa samo za 298 i 131;
- server na portu 5000 ne gasiš i ne pokrećeš drugi.

### Problem (provereno u bazi 17.12.2026, test zahtev 6382, `stefan.o`, GO 12.–14.01.2027)

- Posle odobrenja dani 12.–14.01. u `OP_TurnusPlanDan` imaju `Odsustvo = 'GO'`, a smene su uklonjene. **Ali** redovi su i dalje `PromenioUloga = 'G'`, `Status = 'P'`, odnosno redovi generatora.
- `OP_Odsustvo` za 298 **nema** red, a `planiranje.OP_vOdsustvo` **ne prikazuje** ovaj godišnji. Pogled ima samo ručna odsustva i „DOPUST” iz kadrovske evidencije: za 298 to je 25 starih godišnjih, izvor `DOPUST`.
- **Posledice:**
  1. Generator i **preračun** plana čitaju odsustva iz `OP_vOdsustvo`. Pri sledećem preračunu (`PRERACUN`, uloga G) oznaka GO na tim danima verovatno nestaje i smene se vraćaju. **Proveri to prvo**, čitanjem koda i probom samo za 298.
  2. Telefon i web ne prikazuju ovaj godišnji kao odsustvo, jer čitaju `OP_vOdsustvo`.
  3. Gantogram, pokrivenost i drugi izveštaji koji koriste `OP_vOdsustvo` ga ne vide.
- Razlog iz 009 („da isto odsustvo ne bude upisano dvaput”) je opravdan. Kadrovska služba kasnije možda unese isti godišnji kao „DOPUST” u `dbo`. Rešenje mora da spreči dupli prikaz, ali **odsustvo mora postojati u izvoru koji generator i pogled čitaju**.

### Zadatak

**Faza 1: provera i odluka o rešenju**
- U kodu pronađi kako `OP_vOdsustvo` nastaje (SQL skripta pogleda u repou, npr. `OP_0xx`) i odakle dolazi „DOPUST”. Dobra je i tabela i procedura u `dbo` koja ga puni (samo čitanje).
- Proveri da li i kako „DOPUST” nastaje iz odobrenih zahteva u starom toku. Na primer, da li ga kadrovska služba unosi ručno posle odobrenja.
- Proveri da li preračun briše GO na danima 12.–14.01. za 298. Ako je potrebno, pokreni preračun **samo za 298** i vrati stanje.

**Faza 2: ispravka (predlog; drugačije samo uz obrazloženje)**
- **Pri odobrenju** zahteva (slobodan dan ili godišnji) odsustvo se upisuje **standardnim putem**: red u `planiranje.OP_Odsustvo` kroz `SacuvajOdsustvo` / `OdsustvoTok`, isto kao kod ručnog unosa odsustva.
  - Vrsta po `VrstaZahtevaID`; `OdobrioDeSifra` je odobravalac.
  - **Napomena: „Zahtev #<ID iz EvidencijaZahteva>”**, kao veza sa zahtevom.
  - Kreirao je korisnik Saobracaja.
  - Tako ga vide generator, preračun, gantogram, telefon i web, i ne nestaje pri preračunu.
- **Bez duplog prikaza:** u pogledu `planiranje.OP_vOdsustvo` (planiranje objekat, `dbo` se ne menja) red iz `OP_Odsustvo` sa vezom „Zahtev #…” se ne prikazuje za dane koje već pokriva „DOPUST” istog radnika (kadrovska služba ga je unela). Tako se isti dan ne broji dvaput.
  - Izmenu pogleda zapiši kao SQL skriptu po pravilima repoa (`SQL\OP_0xx_...`). Pokreni je na `Perftech_Beograd` uz rezervnu kopiju definicije, i zapiši ID i naziv.
  - Pre izmene sačuvaj staru definiciju pogleda u istoj skripti, kao komentar za povratak.
- **Odbijanje ranije odobrenog zahteva**, ili promena statusa sa „odobreno” na „odbijeno”: odsustvo iz `OP_Odsustvo` sa vezom na taj zahtev se uklanja kroz postojeći tok (`OdsustvoTok`, brisanje uz istoriju). Plan se preračunava, a zaposleni dobija obaveštenje `OdsustvoOdgovor`.
- **Postojeći test zahtev 6382 (298, 12.–14.01.2027):** prevedi ga na ispravno stanje novim putem (red u `OP_Odsustvo` sa „Zahtev #6382”). Zapiši ID.
- Ručno izmenjeni dani (uloga P ili R) u periodu odsustva: ponašanje isto kao kod ručnog unosa odsustva (upozorenje i potvrda), kako je već urađeno u 009.

**Faza 3: provera (samo 298 i 131)**
- Odobri novi test zahtev za 298 (napravi ga kroz API kPrevozKP kao `stefan.o`, test skripta).
  - Proveri: red u `OP_Odsustvo` sa „Zahtev #id”; `OP_vOdsustvo` ga prikazuje **jednom**; plan ima odsustvo.
  - **Pokreni preračun za 298**: odsustvo **ostaje**, smene se ne vraćaju.
  - Kalendar na telefonu i webu prikazuje odsustvo; proveri kroz API kPrevozKP `GET /api/mobile/turnus`.
- Odbij taj zahtev posle odobrenja: odsustvo nestaje, smene se vraćaju, a zaposleni dobija obaveštenje.
- Simulacija „DOPUST” iz kadrovske službe se **ne radi** (to je `dbo`). Deduplikaciju pogleda proveri samo upitom nad postojećim „DOPUST” redovima: nijedan postojeći red u pogledu ne sme da nestane, a broj redova za druge radnike mora ostati isti pre i posle izmene pogleda.
- Popuni „Izmene”, „Testiranje” (svi upisi sa ID-jevima) i „Otvorena pitanja” i promeni Status. Commit `[mobile]` i `master`.

### Usput (male stvari iz 009)

- **Lokalni `Lozinke.config`:** `KpServer:TestSamoZaposleni = 298,131` ostaje za razvoj. U README Mobile dela (ili u 009/010) jasno zapiši da se pri prelasku na produkciju **briše**.
- **Prva objava meseca** (obaveštenje `Turnus`) nije testirana, jer su decembar i januar već objavljeni. Testiraj kad bude generisan februar 2027, samo za 298, ili zapiši za Stefana.

### Pravila

- Bez izmena `dbo` strukture, procedura i podataka van normalnog toka aplikacije.
- Plan i odsustva samo kroz postojeće repozitorijume, sa istorijom.
- Pogled `OP_vOdsustvo` se menja samo skriptom, uz staru definiciju sačuvanu za povratak, i samo uz proveru da se ništa postojeće ne gubi.

---

## Cilj

Odobreno odsustvo je pravo odsustvo u turnusu:
- vidi se u Saobracaju, na telefonu i na webu;
- ne nestaje pri preračunu;
- ne broji se dvaput kad ga kadrovska služba unese kao „DOPUST”;
- uklanja se ako se odluka promeni.

## Izmene

### Faza 1: provera (17.12.2026)

- **Pogledi:**
  - `planiranje.OP_vOdsustvo` (OP_001) = `OP_Odsustvo` + `dbo.Bolovanje` + `dbo.DopustStavke` (izvor DOPUST), bez zahteva. Čitaju ga telefon i web (kPrevozKP `RosterAbsence`), a u bazi i `OP_vOdsustvoPregled` i `OP_vOsobljeDan`.
  - `planiranje.OP_vOdsustvoPlan` (OP_064 / OP_065 / OP_068) čitaju generator, preračun, dopuna i usklađivanje (`TurnusPlanRepo.Odsustva`), kao i `OP_fOdsustvoKod` / `OP_fOdsustvoTekst`. **On već sadrži izvor ZAHTEV**: odobren zahtev iz `dbo.EvidencijaZahteva` je potvrđeno odsustvo, osim kad ga pokriva DOPUST.
- **Odakle DOPUST:** posle „Odobri” u `frmSlobodniDani` stari tok pita „Potrebno je da evidentirate GO i izdate rešenje?”. „Da” otvara `frmEvidencijaGodišnjihOdmora`, gde kadrovska ručno unosi `dbo.Dopust` / `DopustStavke` (procedura `InsertEvidencijaGodisnjihOdmora`). Automatski iz zahteva ne nastaje.
- **Preračun za 298 (stari pogledi), proveren pravim preračunom:**
  1. „Pomeri ▶” od 31.12. (turnus +1 dan, PRERACUN): sadržaj dana se pomerio, a GO je **ostao** na 12.–14.01.
  2. „Vrati na predlog od ovog dana” na 31.12. (PRERACUN): plan je kao pre, GO ostaje.
  - Istorija 8414–8437 (24 reda PRERACUN, panta). `OP_TurnusPomakPromena` za 298 je posle toga prazna.
- **Zaključak:**
  - Tvrdnja „preračun briše GO” ne važi za plan, jer generator čita `OP_vOdsustvoPlan` sa izvorom ZAHTEV.
  - Ostala dva problema važe: `OP_vOdsustvo` (telefon, web, izveštaji) godišnji ne prikazuje, i u `OP_Odsustvo` nema reda.
  - Rešenje je zato po predlogu iz prompta: red u `OP_Odsustvo` i deduplikacija oba pogleda.

### Faza 2: ispravka

- **`Planiranje\Podaci\TurnusPlanRepo.Zahtevi.cs`**
  - `UpisiOdobrenZahtev`: posle odobrenja (zahtev je već Status 2), u sopstvenoj transakciji, upisuje red u `OP_Odsustvo` **standardnim putem** (`SacuvajOdsustvoU`: istorija `UNOS` u `OP_OdsustvoIstorija`, preračun plana, ručni dani).
    - Vrsta po `VrstaZahtevaID` (1 SLOBODAN, 2 GODISNJI, ostalo OSTALO); razlog je podrazumevani za vrstu.
    - `OdobrioDeSifra` = odobravalac; `Kreirao` / `Izmenio` = korisnik Saobracaja.
    - **Napomena „Zahtev #<ID>”.**
  - Ako za zahtev već postoji vezan red, on se menja; drugi se ne pravi.
  - Ako se odsustvo preklapa sa drugim potvrđenim odsustvom (npr. DOPUST koji je kadrovska već unela), red se ne pravi, a plan se samo preračuna. Razlog je u poruci.
  - `UkloniOdobrenZahtev`: odluka promenjena u „odbijeno” briše vezan red kroz `ObrisiOdsustvoU` (istorija `BRISANJE`, preračun, ručnim danima se skida oznaka).
  - `OdsustvaZahteva` (pronalazi vezan red), `NapomenaZahteva`. `ProbaOdobrenogZahteva` ne računa vezan red istog zahteva kao preklapanje.
  - Uklonjen je `PrimeniOdobrenZahtev` (009).
- **`TurnusPlanRepo.Odsustva.cs`:** `SacuvajOdsustvo(c, tx, …)` / `SacuvajOdsustvoU` imaju opcioni `zahtevId`: red ZAHTEV tog zahteva nije preklapanje sam sa sobom. Ostali pozivi su nepromenjeni.
- **`Mobile\frmSlobodniDani.Mobilni.cs`:**
  - „Odobri” posle odluke zove `UpisiOdobrenZahtev`; „Odbij” ranije odobrenog zahteva zove `UkloniOdobrenZahtev`.
  - Za **već odobren zahtev bez reda u `OP_Odsustvo`** (odobren pre 010, kao 6382), „Odobri” nudi da se odsustvo upiše. Nema nove odluke i obaveštenja. Tim putem se prevodi 6382.
  - Poruka o grešci kaže kako se ispravlja: ponoviti „Odobri” ili ručno na Osoblju.
- **`MobilniTurnusRepo.Odsustva.cs` (`OdluciOdsustvo`):** promenjena odluka se javlja ponovo. `UPDATE … WHERE OdlukaJavljena IS NULL OR OdlukaStatus <> @s`: ista odluka nikad dvaput, a odobreno → odbijeno da.
  - Tekst: „Odobreni zahtev za godišnji odmor od … je naknadno odbijen: <razlog>” (vidi Otvorena pitanja 2).
- **`Planiranje\SQL\OP_078_Odsustvo_iz_zahteva.sql`** (samo pogledi; tabele se ne menjaju):
  - `OP_vOdsustvo`: red iz `OP_Odsustvo` sa „Zahtev #N” se ne prikazuje kada isti radnik ima DOPUST koji se preklapa sa tim danima, ili kada zahtev N više nije odobren (Status ≠ 2). Ostali redovi su isti.
  - `OP_vOdsustvoPlan`: PLANIRANJE isto pravilo (DOPUST kao u tom pogledu, bez statusa 5). ZAHTEV se ne prikazuje kada postoji vezan red u `OP_Odsustvo`.
  - Posle izmene se osvežavaju `OP_vOdsustvoPregled` i `OP_vOsobljeDan` (`sp_refreshview`).
  - Rezervna kopija definicija je u `planiranje.bkp_OP078_Pogledi`, u istoj transakciji; stare definicije su i u komentaru na kraju skripte.
- **`Mobile\README.md`** (novo): `KpServer:TestSamoZaposleni` je samo za razvoj i **briše se pri prelasku na produkciju**, uz ostale korake.

## Testiranje

| Korak | Rezultat |
|---|---|
| Build Debug x86 | prošao (0 grešaka) |
| Faza 1: preračun 298 sa starim pogledima | GO na 12.–14.01. ostaje; stanje vraćeno (istorija 8414–8437) |
| `OP_078` proba (`@Potvrdi = 0`, ROLLBACK) | **prošla**: `OP_vOdsustvo` 4468 = 4468 redova i isti kontrolni zbir; DOPUST 3918 = 3918; `OP_vOdsustvoPlan` bez ZAHTEV 4679 = 4679; ZAHTEV 2803 = 2803; broj redova po radniku isti (272 radnika `OP_vOdsustvo`, 277 `OP_vOdsustvoPlan`) |
| `OP_078` proba veze (tačka čuvanja, samo 298, vraćeno) | T1 „Zahtev #6382” 12.–14.01.: `OP_vOdsustvo` 1, `OP_vOdsustvoPlan` PLANIRANJE 1, ZAHTEV 0; T2 vezan red na DOPUST-u 18.–27.09.2026: 0 / 0, DOPUST 25 = 25; T3 „Zahtev #6384” (odbijen): 0 / 0 |
| `OP_078` COMMIT (`-Potvrdi`, 17.12. 19:34) | **prošao**: iste provere kao proba (4468 / 3918 / 4679 / 2803, isti kontrolni zbir, broj redova po radniku isti; T1–T3 ispravni), „COMMIT – OP_078 upisana”. Rezervna kopija `planiranje.bkp_OP078_Pogledi` ID 1 (`OP_vOdsustvo`), 2 (`OP_vOdsustvoPlan`). Log: `Saobracaj\Planiranje\SQL\OP_078_Odsustvo_iz_zahteva.log` (nije u git-u) |

### Faza 3 (Saobracaj prijavljen kao panta, zahtevi kao stefan.o)

| # | Korak | Očekivano | Rezultat | Slika |
|---|---|---|---|---|
| 1 | 6382 (odobren u 009, bez reda) → „Odobri” na Mobilni obrada | ponuda da se odsustvo upiše, bez nove odluke i obaveštenja | `OP_Odsustvo` **23** „Zahtev #6382” (GODISNJI 12.–14.01., Odobrio 131, Kreirao panta), `OP_OdsustvoIstorija` 17 UNOS; oba pogleda ga prikazuju **jednom** (PLANIRANJE), ZAHTEV 6382 se više ne vidi; plan nepromenjen (GO 8986–8988); novo obaveštenje nije poslato | 01, 02 |
| 2 | Novi zahtev GO 22.–25.01.2027 (stefan.o, web `employeefreedays/save`) | `EvidencijaZahteva` + javljanje nadređenom | **6385**, server: `Mobile_ZahtevOdsustvaObavestenje` 4, obaveštenje 97 pantiji (`OdsustvoZahtev`) | – |
| 3 | Odobri 6385 | potvrda sa smenama koje se ukidaju; red u `OP_Odsustvo`; obaveštenje | potvrda (22.01. N, 24.01. D, 25.01. N); `OP_Odsustvo` **24** „Zahtev #6385”, istorija 18 UNOS; `OP_vOdsustvo` i `OP_vOdsustvoPlan` po jedan red; plan 8996–8999 GO, `OP_Smena` 0 redova; istorija plana 8438–8441 PRERACUN, Razlog „Odobren zahtev #6385…”, **Forma „Mobilni obrada”** (ispravka iz 009 potvrđena); obaveštenje **98** „[TEST] Zahtev za godišnji odmor od 22.01. do 25.01. je odobren.”; staro pitanje „evidentirati GO” → Ne | 03, 04, 05 |
| 4 | Preračun za 298: „Pomeri ▶” od 31.12. | GO ostaje, smene se ne vraćaju | 12 dana generatora preračunato (istorija 8442–8453), sadržaj pomeren, **GO ostao** na 12.–14. i 22.–25.01., `OP_Smena` tih dana 0 | 06, 07 |
| 5 | „Vrati na predlog od ovog dana” na 31.12. | plan kao pre | istorija 8454–8465, `OP_TurnusPomakPromena` 91 obrisan (istorija promene 157 POMERANJE, 158 PREDLOG); plan isti kao pre koraka 4, GO ostaje | – |
| 6 | `GET /api/mobile/turnus?godina=2027&mesec=1` (stefan.o) | kalendar prikazuje odsustvo | 12.–14. i 22.–25.01.: `vrsta` „odsustvo”, `oznaka` GO, „Godišnji odmor”, `mozeZahtev` false; ostali dani smene | – |
| 7 | Odbij 6385 posle odobrenja (razlog „[TEST] 010: posle odobrenja - potreban na smeni”) | odsustvo nestaje, smene se vraćaju, obaveštenje | `OP_Odsustvo` 24 obrisan, istorija 19 BRISANJE; pogledi bez 22.–25.01.; plan 8996–8999 bez odsustva, `OP_Smena` 22.01. noćna, 24.01. dnevna, 25.01. noćna (TURNUS); istorija 8466–8469 „Odbijen ranije odobren zahtev #6385…”, Forma „Mobilni obrada”; `EvidencijaZahteva` 6385 Status 1; `Mobile_ZahtevOdsustvaObavestenje` OdlukaStatus 1, OdlukaNotifikacijaID **99**: „[TEST] Odobreni zahtev za godišnji odmor od 22.01. do 25.01. je naknadno odbijen: …” | 08, 09 |
| 8 | API posle odbijanja | 22.–25.01. smene | 22. N, 23. S, 24. D, 25. N; GO samo 12.–14.01. | – |

### Dan sa izborom varijante za kPrevozKP (17.12.2026 19:58)

Ovaj dan služi kPrevozKP Code-u za ručnu proveru forme zahteva sa varijantama (A/B).

| Šta | Vrednost |
|---|---|
| Radnik | 298 (`stefan.o`) |
| Dan plana | `planiranje.OP_TurnusPlanDan` **ID 8992**, 18.01.2027 (ponedeljak), turnus 29 „20/15”, StavkaRB 1 |
| Pre | pravilo 5 „12h dan” (D 07–19), red generatora |
| Posle | **PraviloDanID 15 „12h dan ili noć” (tip I)**, Varijanta **A**, Tip D 07:00–19:00, Status P, PromenioUloga P, Izmenio panta, napomena „[TEST] 010: dan sa izborom varijante (tip I) za proveru kPrevozKP” |
| Kako | Turnusi → Generisanje, OJ Inđija, desni klik na 18.01. → Promeni u → „12h dan ili noć” → Dnevna → traži planer → napomena → U redu |
| Istorija | `OP_TurnusPlanDanIstorija` **8470** (PROMENA, Forma „Turnusi”, staro stanje: pravilo 5) |
| API (`GET /api/mobile/turnus?godina=2027&mesec=1`, stefan.o) | 18.01.: `tip` D, `varijanta` A, `mozeZahtev` true, `varijante`: A „Dnevna 07:00–19:00” (`trenutna` true), B „Noćna 19:00–07:00” |

Planer u meniju bira podrazumevanu varijantu (Dnevna ili Noćna); izabrao sam Dnevnu. Zaposleni na telefonu bi za taj dan tražio B. Dan sam ostavio tako da kPrevozKP Code može da ga proveri. Vraćanje: desni klik → „Vrati na plan”.

**Upisi u bazu (sve za 298, odluke 131):**
- **Turnus, Faza 1:** `OP_TurnusPlanDanIstorija` 8414–8437; `OP_TurnusPomakPromena` 90 (upisan i obrisan; istorija promene 155, 156).
- **Turnus, Faza 3:** `OP_TurnusPlanDanIstorija` 8438–8469; `OP_TurnusPomakPromena` 91 (upisan i obrisan; istorija promene 157, 158).
- **Turnus, dan za kPrevozKP:** `OP_TurnusPlanDan` 8992 (pravilo 15, ostaje), istorija 8470.
- **Odsustva:**
  - `OP_Odsustvo` 23 (ostaje, 6382) i 24 (obrisan);
  - `OP_OdsustvoIstorija` 17, 18, 19.
- **Zahtev i obaveštenja:**
  - `dbo.EvidencijaZahteva` 6385 (web API kao stefan.o, „[TEST] 010…”, odbijen);
  - `dbo.Notifikacije` 98 i 99 (moje), 97 (server).
- **Rezervna kopija:** `planiranje.bkp_OP078_Pogledi` 1, 2.

Saobracaj sam pokretao dva puta (PID 22068 i 13828), a za dan kPrevozKP još jednom (PID 30904, ugašen). U prvoj instanci, posle preračuna, kartice gornje trake nisu reagovale na klik iz alata (aplikacija je odgovarala), pa je drugo pokretanje samo nastavak testa. Obe instance su ugašene, server na portu 5000 nisam dirao.

## Otvorena pitanja

1. ~~COMMIT `OP_078`~~: urađen 17.12. 19:34, uz dozvolu korisnika. Zahtev 6363 (298, slobodan dan 11.12.2026, „TEST Turnus”, nije moj) je odobren pre 010 i nema red u `OP_Odsustvo`; dan je prošao, pa ga nisam dirao.
2. **Promenjena odluka i ugovor 10.4 (kPrevozKP `Docs/integracija-saobracaj.md`):**
   - Ugovor kaže `UPDATE … WHERE OdlukaJavljena IS NULL`. Da bi zaposleni dobio obaveštenje kad se odobren zahtev odbije (zahtev 010), Saobracaj sada javlja i **promenjenu** odluku (`OdlukaStatus <> nova`).
   - `OdlukaJavljena` i `OdlukaNotifikacijaID` tada pokazuju poslednju odluku.
   - Drugi Code treba da dopuni ugovor (server ta polja samo čita).
3. **Delimično preklapanje sa DOPUST-om:**
   - Ako kadrovska unese DOPUST koji pokriva samo deo dana zahteva, ceo red „Zahtev #…” se ne prikazuje, pa preostali dani nisu odsustvo.
   - Isto pravilo već važi za izvor ZAHTEV (OP_065). Deljenje po danima u pogledu bi bilo znatno složenije.
   - Da li je ovo u redu, ili kadrovska uvek unosi ceo period?
4. **Veza preko napomene:**
   - Veza je tekst „Zahtev #<ID>” u `OP_Odsustvo.Napomena`, kako prompt traži.
   - Ako planer na Osoblju promeni napomenu, veza se gubi. Odobren zahtev se tada u planu vidi i kao ZAHTEV, pored reda PLANIRANJE.
   - Sigurnije bi bilo posebno polje (npr. `OP_Odsustvo.ZahtevID`, planiranje šema) ili zaključan red na Osoblju. Treba li?
5. **Brisanje vezanog reda na Osoblju:** red „Zahtev #…” se na Osoblju može obrisati kao svako ručno odsustvo. Zahtev ostaje odobren, pa ga plan i dalje vidi kao ZAHTEV (`OP_vOdsustvoPlan`), ali `OP_vOdsustvo` više ne. Treba li tamo brisanje zabraniti uz poruku „odbijte zahtev na Mobilni obrada”?
6. **Prva objava meseca** (obaveštenje `Turnus`) i dalje nije testirana: decembar i januar su objavljeni, a februar 2027 još nije generisan. Kad bude generisan, test samo za 298: objava februara → `Turnus`, ne `TurnusPromena`.
