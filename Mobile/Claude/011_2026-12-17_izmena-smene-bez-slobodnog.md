# 011 – Saobracaj: slobodan dan samo kroz zahtev za odsustvo i odgovori na pitanja iz 010

Datum: 17.12.2026.
Status: **završeno** (A, B, C; OP_079 COMMIT 17.12.2026 20:13:48)
Repo: **Saobracaj**, folder `C:\Users\Stefan\source\repos\Saobracaj_mobile`, grana `mobile`.
Par sa: **kPrevozKP 011** (forma na telefonu i webu više ne nudi „Slobodan”; ručna provera varijante na danu 8992).

> **Jezik:** sve na srpskom (latinica), osim naziva iz koda i komandi.

---

## Prompt / zahtev (za Claude Code)

Važe sva pravila iz `CLAUDE.md` i `Mobile/Claude/007`–`010`:
- grana `mobile` → `master` posle svakog commita, bez `--force`;
- klik, kucanje i slike ekrana samo u tvojim prozorima;
- upisi samo za 298 i 131;
- server na portu 5000 je drugog Code-a: koristi ga, ne gasi ga.

Ovaj fajl (011) dodaj u svoj commit.

### A. Zahtev za izmenu smene ne može da odobri slobodan dan

**Problem (provereno u bazi 17.12.2026):**
- Odobren zahtev za izmenu smene sa `TrazeniTip = 'S'` upisuje se samo u plan. Primer: zahtev #2, 298, 27.01.2027 → `OP_TurnusPlanDan` 9001, a **nema** reda u `dbo.EvidencijaZahteva` ni u `planiranje.OP_Odsustvo`.
- Tako slobodan dan zaobilazi evidenciju slobodnih dana i godišnjih.

**Odluka (Stefan):** slobodni dani i godišnji se traže i odobravaju **samo** kroz zahtev za odsustvo (`EvidencijaZahteva` → odobrenje → red u `OP_Odsustvo`, 010).

1. **`frmZahteviZaposlenih` / `MobilniTurnusRepo.Zahtevi`:** zahtev na čekanju sa `TrazeniTip = 'S'` **ne može da se odobri**.
   - „Odobri” je onemogućeno, uz objašnjenje: „Slobodan dan se traži kroz zahtev za odsustvo.”
   - Može samo da se **odbije**, sa unapred popunjenom napomenom istog teksta. Zaposleni dobija obaveštenje kao i do sada.
2. Već odobreni test zahtevi sa `'S'` (#1 i #2, oba 298) se **ne diraju**. Zapiši ih u spisak za prelazak na produkciju (brišu se sa test podacima).
3. Izmena smene ostaje samo dnevna ↔ noćna (sa varijantom). Ako server ipak pošalje novi `'S'`, važi tačka 1.
4. Proveri za 298: odobren **slobodan dan** iz `EvidencijaZahteva` upisuje red u `OP_Odsustvo` sa „Zahtev #ID” i u planu je SD, isto kao godišnji.

### B. Odluke na pitanja 2–6 iz 010

- **Pitanje 2 (promenjena odluka se ponovo javlja zaposlenom):** prihvaćeno, ostaje tako. Ugovor 10.4 dopunjuje kPrevozKP Code u svom 011.
- **Pitanje 3 (kadrovska unese godišnji samo za deo perioda):** **ne prihvata se.** Odobren dan nikad ne sme da nestane iz plana.
  - Pravilo u oba pogleda (`OP_vOdsustvo`, `OP_vOdsustvoPlan`): red „Zahtev #N” se sakriva **samo kad DOPUST istog radnika pokriva sve njegove dane** (može i više DOPUST stavki zajedno; proveri po danima, npr. preko `master.dbo.spt_values` kao u OP_068).
  - Kod **delimičnog** preklapanja prikazuju se i red zahteva i DOPUST. Isti dan može biti dvaput, ali nijedan odobren dan se ne gubi.
  - Na formi gde planer vidi odsustva (Osoblje) dodaj upozorenje: „Zahtev #N delimično pokriven godišnjim iz kadrovske”.
  - **Nova skripta `OP_079_...sql`** sa istim zaštitama kao OP_078: rezervna kopija definicija, provere pre i posle (postojeći redovi ostaju), probe u tački čuvanja samo za 298 (pun, delimičan i bez DOPUST-a), proba pa `-Potvrdi`. **Ne sakrivaj ispis** (bez `> /dev/null`); log ide u `.log` fajl, kao kod OP_078.
- **Pitanje 4 (veza je tekst u napomeni):** na Osoblju je deo napomene „Zahtev #N” **zaključan**. Planer može da dopiše tekst iza njega, ali ne može da ga promeni ili obriše. Repozitorijum pri upisu odbija izmenu koja kvari prefiks. Bez izmene tabele.
- **Pitanje 5 (red „Zahtev #…” se može obrisati na Osoblju):** **ne sme.** Red vezan za zahtev se na Osoblju ne briše i ne menjaju mu se datumi ni vrsta.
  - Poruka: „Odsustvo je iz zahteva #N. Menja se odlukom o zahtevu (odbij naknadno).”
  - Promena ide samo kroz odluku o zahtevu, sa istorijom, kao u Fazi 3 iz 010.
- **Pitanje 6 (prva objava meseca):** ostaje za februar 2027. Zapiši za Stefana.

### C. Usput

- **Kartice nisu reagovale:** posle preračuna u prvoj instanci kartice na gornjoj traci nisu reagovale. Pokušaj da ponoviš (preračun za 298, pa klik na kartice). Ako se ponovi, pronađi uzrok (npr. modalni prozor ili zaključan UI posle preračuna) i ispravi. Ako se ne ponovi, zapiši u „Otvorena pitanja”.
- **Dan 8992** (298, 18.01.2027, pravilo 15) ostaje postavljen dok kPrevozKP Code ne završi ručnu proveru u svom 011. Ne vraćaj ga. Upiši ga u spisak za prelazak („Vrati na plan”).

### Test i dokumentacija

- Samo 298 i 131.
- Popuni „Izmene”, „Testiranje” (ID-jevi), „Otvorena pitanja” i promeni Status. Commit `[mobile]` i `master`.

### Pravila

- Bez izmena `dbo` i bez izmene tabela `planiranje.Mobile_TurnusZahtev` i `planiranje.OP_Odsustvo`.
- Pogledi se menjaju samo skriptom, uz rezervnu kopiju i proveru da se ništa postojeće ne gubi.
- Plan i odsustva samo kroz postojeće repozitorijume, sa istorijom.

---

## Cilj

- Slobodan dan i godišnji imaju jedan ulaz i jednu evidenciju.
- Odobren dan se nikad ne gubi.
- Veza sa zahtevom ne može slučajno da se pokvari ili obriše.

## Izmene

### A. Zahtev za izmenu smene ne odobrava slobodan dan

- `MobilniTurnusRepo.Zahtevi.cs`:
  - nova konstanta `PorukaSlobodanDan` („Slobodan dan se traži kroz zahtev za odsustvo.”) i svojstvo `ZahtevSmene.TraziSlobodan` (`TrazeniTip = 'S'`);
  - `Odluci(...)` odbija odobrenje takvog zahteva (izuzetak pre bilo kakvog upisa). Odbijanje radi kao i do sada, sa obaveštenjem zaposlenom.
- `frmZahteviZaposlenih.cs`:
  - kada je izabran zahtev za slobodan dan, „Odobri…” je onemogućeno, a ispod stanja piše „Slobodan dan se traži kroz zahtev za odsustvo. Zahtev može samo da se odbije („Odbij…”).”;
  - dvoklik na takav red ne pokreće odobrenje; i sama radnja „Odobri” još jednom proverava (poruka umesto odobrenja);
  - „Odbij…” otvara dijalog sa unapred popunjenom napomenom „Slobodan dan se traži kroz zahtev za odsustvo.” (planer može da je promeni).
- `DijalogRazloga.Pitaj(..., pocetni)`: opcioni početni tekst (ostali pozivi isti).
- Zahtevi #1 (povučen, status P – ne O kako piše u zadatku) i #2 (odobren) nisu dirani; upisani su u `Mobile/README.md`, spisak za prelazak.
- Izmena smene ostaje dnevna ↔ noćna; server (kPrevozKP 011) već odbija novi `'S'` sa „Slobodan dan i godišnji odmor se traže kroz Zahtev za odsustvo.” (kod `slobodan`).

### B. Odluke na pitanja 2–6 iz 010

- **Pitanje 3 – `OP_079_Odsustvo_iz_zahteva_pun_DOPUST.sql`** (nova): u oba pogleda (`OP_vOdsustvo`, `OP_vOdsustvoPlan`) vezan red „Zahtev #N” se sakriva
  samo kada DOPUST istog radnika pokriva **sve** njegove dane. Provera ide po danima (`master.dbo.spt_values`, type P, kao OP_068), pa važi i za više DOPUST stavki zajedno.
  - DOPUST se u svakom pogledu računa kao do sada: u `OP_vOdsustvo` sve stavke, a u `OP_vOdsustvoPlan` `StatusGodmora <> 5` sa popunjenim datumima.
  - Ostalo je kao posle OP_078.
  - Rezervna kopija je `planiranje.bkp_OP079_Pogledi` (ID 1, 2), a stare definicije su i u komentaru na kraju skripte.
- **Pitanje 3 – odobrenje uz delimičan godišnji** (`TurnusPlanRepo.UpisiOdobrenZahtev`, `SacuvajOdsustvoU`, `ProbaOdobrenogZahteva`): DOPUST više nije prepreka za vezan red.
  Ranije se kod preklapanja sa DOPUST-om red nije pravio, pa bi dani van godišnjeg nestali. Sada se red pravi uvek, a pogled odlučuje šta se prikazuje.
  Preklapanje sa drugim odsustvom iz planiranja ili bolovanjem je i dalje prepreka, kao pre.
- **Pitanje 3 – upozorenje na Osoblju** (`frmOPOsoblje.Odsustva.cs`, `TurnusPlanRepo.UpozorenjeDelimicnogGodisnjeg`):
  - u koloni „Izvor” vezanog reda piše „UPOZORENJE: Zahtev #N delimično pokriven godišnjim iz kadrovske”;
  - red je obojen kao „ističe”;
  - isti tekst je u poruci panela.
- **Pitanje 4 – zaključan prefiks**:
  - Na Osoblju početak napomene „Zahtev #N” ne može da se promeni ni obriše: izmena koja ga kvari se vraća, a tekst prilepljen odmah iza dobija razmak.
  - Repozitorijum (`SacuvajOdsustvoU`) odbija čuvanje vezanog reda bez prefiksa.
  - Repozitorijum odbija i nov ili nevezan red čija napomena počinje sa „Zahtev #<broj>” („rezervisano za odsustvo iz odobrenog zahteva”).
  - Tabela se ne menja.
  - Ponovno odobrenje istog zahteva čuva tekst koji je planer dopisao.
- **Pitanje 5 – vezan red se ne briše i ne menja na Osoblju**:
  - Na formi su Vrsta, Od, Do i lekarski deo dana onemogućeni, kao i „Obriši”; poruka je „Odsustvo je iz zahteva #N. Menja se odlukom o zahtevu (odbij naknadno).”
  - Repozitorijum odbija izmenu vrste i datuma i brisanje (`ObrisiOdsustvo`) mimo odluke o zahtevu.
  - Brisanje iz `UkloniOdobrenZahtev` (odluka) ide kao u 010.
  - `OdsustvoTok.Obrisi` ima istu proveru, za sve forme.
- **Pitanje 2** prihvaćeno, bez izmene. **Pitanje 6** ostaje za februar 2027 (vidi Otvorena pitanja).

### C. Usput

- **Kartice nisu reagovale – uzrok i ispravka** (`Sifarnici/frmLogovanje.cs`):
  - Dugme „Prijava” ima dva povezana rukovaoca, `Click` i `Enter` (fokus), i oba otvaraju `MainP`. Klik mišem pokreće oba.
  - Posledica su **dva glavna menija jedan preko drugog** i dve prijave na KpServer (videlo se i u ovoj sesiji: dva prozora „Glavni meni”).
  - Klik po koordinatama ide u gornji prozor, a forma (Turnusi) je bila otvorena u donjem. Zato je izgledalo kao da kartice ne reaguju, iako aplikacija radi.
  - Ispravka: jedna prijava otvara samo jedan glavni meni (`OtvoriGlavni`, `GlavniOtvoren`); drugi poziv samo aktivira postojeći. Posle zatvaranja glavnog menija prijava ponovo radi.
  - Posle ispravke: jedan „Glavni meni”; preračun za 298 (Pomeri ▶ od 31.12., pa Poništi); kartice Pravila → Pregled → Generisanje i gornja traka (početna, nazad) reaguju.
- **Dan 8992** nije diran (posle svih testova: pravilo 15, varijanta A, napomena „[TEST] 010…”). Upisan je u `Mobile/README.md` („Vrati na plan” posle provere kPrevozKP).
- `Mobile/README.md`: OP_079 u spisku skripti; spisak test podataka za prelazak (#1, #2, vezani redovi, dan 8992).

## Testiranje

Saobracaj je pokrenut iz `bin\x86\Debug` posle build-a (PID 4480 za prvi pokušaj, ugašen; PID 25060 za testove, ugašen), prijava kao panta.
Zahtevi su poslati kao stefan.o, preko servera na portu 5000 (drugog Code-a; nisam ga dirao, kratko nije odgovarao, pa sam sačekao).

### OP_079 (17.12.2026)

| Korak | Rezultat |
|---|---|
| Proba 1 (20:13:13) | **pala**, greška u samoj skripti: T1 je brojao i postojeći red 23 (isti datumi), a ime rezervne kopije je ostalo `bkp_OP078_Pogledi`; ROLLBACK, ništa nije upisano. Ispravljeni T1 (01.–02.02.2027) i ime tabele. |
| Proba 2 (20:13:33) | PROBA – ROLLBACK (provera prošla), log `OP_079_…proba.log` |
| `-Potvrdi` (20:13:46) | **COMMIT – OP_079 upisana**, log `OP_079_…log` |

Provere (proba 2 i COMMIT, iste vrednosti):

| Provera | Pre | Posle |
|---|---|---|
| OP_vOdsustvo bez vezanih | 4468 | 4468, kontrolni zbir isti |
| OP_vOdsustvo DOPUST | 3918 | 3918, isti |
| OP_vOdsustvoPlan bez vezanih i ZAHTEV | 4679 | 4679, isti |
| OP_vOdsustvoPlan ZAHTEV bez veze | 2802 | 2802, isti |
| Redovi po radniku (bez vezanih) | 271 / 276 radnika | isto |
| Vezani redovi vidljivi | 2 | 2, nestalo 0 |

Probe u tački čuvanja (298, „Zahtev #6382” odobren / „#6384” odbijen; DOPUST 298: 07.–17.09. i 18.–27.09.2026):

| Proba | OP_vOdsustvo / Plan / ZAHTEV / DOPUST | Očekivano |
|---|---|---|
| T1 bez DOPUST-a 01.–02.02.2027 | 1 / 1 / 0 / 25 | vidi se |
| T2 pun, jedna stavka 08.–10.09.2026 | 0 / 0 / 0 / 25 | ne vidi se |
| T3 pun, dve stavke 16.–19.09.2026 | 0 / 0 / 0 / 25 | ne vidi se |
| T4 delimičan 26.–29.09.2026 | 1 / 1 / 0 / 25 | vidi se |
| T5 delimičan, prvi dan van 06.–08.09.2026 | 1 / 1 / 0 / 25 | vidi se |
| T6 odbijen zahtev 26.01.2027 | 0 / 0 / 0 / 25 | ne vidi se |

Probni redovi su vraćeni (u `OP_Odsustvo` nema „OP_079 proba”). Posle COMMIT-a SELECT potvrđuje: oba pogleda imaju novi uslov, a red 23 se vidi.

### A, B, C u aplikaciji

| # | Korak | Rezultat |
|---|---|---|
| 1 | Nov zahtev za izmenu smene „S” za 298 (24.01.2027) preko servera | server vraća 400: „Slobodan dan i godišnji odmor se traže kroz Zahtev za odsustvo.” (kod `slobodan`); red nije napravljen (poslednji `Mobile_TurnusZahtev` ostaje 6) |
| 2 | Forma „Zahtevi zaposlenih” sa zahtevom „S” na čekanju | nije moguće probati na pravim podacima: nema zahteva „S” na čekanju, a server ga više ne prima (vidi Otvorena pitanja 1); provereno build-om i pregledom koda |
| 3 | Zahtev za odsustvo, slobodan dan 30.01.2027 (web, stefan.o) | `dbo.EvidencijaZahteva` **6386**, Status 0; server obaveštenje 100 (planeru 131) |
| 4 | „Mobilni obrada” → 6386 → Odobri → Yes | „Odobren zahtev #6386: Slobodan 30.01. (odsustvo ID 43)”; `OP_Odsustvo` **43** „Zahtev #6386”, SLOBODAN; istorija odsustva **20** UNOS; plan 9004 (30.01.) `Odsustvo = SD`, istorija plana **8489** PRERACUN, forma „Mobilni obrada”; obaveštenje **101** „[TEST] Zahtev za slobodan dan 30.01. je odobren.” Stara ponuda „Potrebno je da evidentirate GO i izdate rešenje?” → No |
| 5 | Pogledi posle odobrenja | `OP_vOdsustvo` i `OP_vOdsustvoPlan`: 23 (GO 12.–14.01.) i 43 (SD 30.01.) po jednom; ZAHTEV 6386 se ne vidi |
| 6 | API `GET /api/mobile/turnus?godina=2027&mesec=1` (stefan.o) | 12.–14.01. odsustvo GO, 30.01. odsustvo SD (`mozeZahtev` false), 18.01. dnevna (`mozeZahtev` true) |
| 7 | Osoblje → 298 → Odsustva → red „Zahtev #6382” | Vrsta, Od, Do onemogućeni; „Obriši” onemogućeno; poruka „Odsustvo je iz zahteva #6382. Menja se odlukom o zahtevu (odbij naknadno). Napomena se može dopuniti iza „Zahtev #6382“.” |
| 8 | Napomena prepisana tekstom „[TEST] prepisano bez veze” | vraćeno na „Zahtev #6382” |
| 9 | Napomena „Zahtev #6382[TEST] 011: dopuna planera” | postalo „Zahtev #6382 [TEST] 011: dopuna planera” (razmak dodat) |
| 10 | Sačuvaj (panel odsustava) | „Izmenjeno odsustvo: Godišnji 12.01.2027. – 14.01.2027.”, preračunato 0; `OP_Odsustvo` 23 napomena dopunjena, datumi i vrsta isti; istorija odsustva **21** IZMENA. (Pre toga sam greškom kliknuo gornje „Sačuvaj” tabele osoblja – „Nema izmena”, ništa nije upisano.) |
| 11 | Upozorenje za delimičan godišnji (`UpozorenjeDelimicnogGodisnjeg`, refleksija nad `Saobracaj.exe`, bez baze; DOPUST 07.–17.09. + 18.–27.09.2026) | pun sa dve stavke: bez upozorenja; delimičan kraj i delimičan početak: „Zahtev #6382 delimično pokriven godišnjim iz kadrovske”; bez DOPUST-a: bez upozorenja. Na pravim podacima nema delimično pokrivenog reda (DOPUST se ne pravi u testu) |
| 12 | Prefiks (`ZahtevIzNapomene`, `NapomenaCuvaVezu`) | „Zahtev #6382” i „Zahtev #6382 x” → 6382, veza čuvana; „Zahtev #63821” → drugi zahtev; „Zahtev #6382x”, „xZahtev #6382”, „Zahtev #” → bez veze |
| 13 | C: prijava posle ispravke | jedan prozor „Glavni meni” (pre ispravke: dva) |
| 14 | C: Turnusi, OJ Inđija, 298: Pomeri ▶ od 31.12. → U redu → Poništi (Ctrl+Z) | `OP_TurnusPomakPromena` 92 upisan i poništen (istorija promene **159** POMERANJE, **160** PONISTI); istorija plana **8471–8488**; ručni dani (18.01. = 8992, 21.01., 27.01.) ostali. Kartice Pravila / Pregled / Generisanje i gornja traka (početna, nazad) reaguju |
| 15 | Dan 8992 posle svih testova | PraviloDanID 15, Varijanta A, Tip D, napomena „[TEST] 010: …” – nepromenjen |

**Upisi u bazu (sve za 298, odluke 131):**
- **Pogledi:** OP_079 COMMIT; rezervna kopija `planiranje.bkp_OP079_Pogledi` 1, 2.
- **Zahtev i obaveštenja:** `dbo.EvidencijaZahteva` **6386** (web, „[TEST] 011…”, odobren); `dbo.Notifikacije` **101** (moje), **100** (server).
- **Odsustva:** `OP_Odsustvo` **43** (nov, „Zahtev #6386”), **23** (napomena dopunjena); `OP_OdsustvoIstorija` **20**, **21**.
- **Turnus:** `OP_TurnusPlanDanIstorija` **8471–8489**; `OP_TurnusPomakPromena` **92** (upisan i poništen; istorija promene 159, 160).

Build: `Saobracaj.csproj` Debug x86 bez grešaka. Moje instance aplikacije su ugašene; server na portu 5000 nisam dirao.

## Otvorena pitanja

1. **Forma „Zahtevi zaposlenih” za zahtev „S” nije probana na pravim podacima.**
   - Nema zahteva „S” na čekanju (#1 povučen, #2 odobren, #6 povučen – #6 nije moj), a server ga od kPrevozKP 011 ne prima.
   - Zabrana važi u repozitorijumu (`Odluci`) i na formi. Proveri je ako se ikad pojavi stari zahtev „S” koji čeka.
2. **Zahtev #1** je povučen (P), a ne odobren kako piše u zadatku. Nisam ga dirao; u spisku za prelazak je kao „povučen”.
3. **Izvor ZAHTEV (nevezani, odobreni pre 010)** i dalje se sakriva čim se DOPUST preklopi i sa jednim danom (pravilo iz OP_065).
   - OP_079 je, po zadatku, menjao samo vezane redove „Zahtev #N”.
   - Takav je npr. 6363 (298, 11.12.2026, prošao dan). Ako i za njih važi „odobren dan se nikad ne gubi”, treba isto pravilo po danima i za izvor ZAHTEV.
   - To menja i postojeće redove (vraća sakrivene dane), pa traži posebnu odluku.
4. **Dvostruko odsustvo istog dana kod delimičnog godišnjeg:**
   - Generator i preračun biraju jedno odsustvo po danu (prvo celodnevno, novije `Od`), pa je oznaka dana GO ili SD.
   - Ako zahtev i DOPUST imaju različitu vrstu (npr. SD iz zahteva i GO iz kadrovske), oznaka dana zavisi od datuma početka.
   - Na pravim podacima nisam mogao da probam (DOPUST se ne pravi u testu).
5. **Prva mesečna objava (pitanje 6 iz 010)** ostaje za februar 2027: Stefan proverava kada se generiše plan za februar 2027 („Objavi zaposlenima…” na Turnusima, mesec bez ranije objave).
6. **Panel „Odsustva” na Osoblju na ekranu 1920×1080** prikazuje samo jedan red liste: kartica polja zauzima ceo panel, a razdelnik ne ide više.
   Liste sam čitao pomeranjem točkićem. Postojeće ponašanje, nije deo 011; predlog je manja kartica ili veći panel.
7. **Stara ponuda posle odobrenja** „Potrebno je da evidentirate GO i izdate rešenje?” javlja se i za slobodan dan (6386). Ostavio sam je kako jeste (stari tok kadrovske); da li je za SD potrebna?
