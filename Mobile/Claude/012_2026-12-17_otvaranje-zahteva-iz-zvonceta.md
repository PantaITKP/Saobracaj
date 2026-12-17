# 012 – Saobracaj: otvaranje zahteva iz zvonceta i odluke na pitanja iz 011

Datum: 17.12.2026.
Status: **završeno** (A, B, dopuna: zvonce se zatvara posle otvaranja zahteva; kPrevozKP 012 spojen u njihov master `325cd65`)
Repo: **Saobracaj**, folder `C:\Users\Stefan\source\repos\Saobracaj_mobile`, grana `mobile`.
Par sa: **kPrevozKP 012** (obaveštenja iz novih tokova se ne potvrđuju; zahtev ostaje u zvoncetu dok se ne odluči).

> **Jezik:** sve na srpskom (latinica), osim naziva iz koda i komandi.

---

## Početak u novom razgovoru (pročitaj prvo)

Ovo je **nov razgovor**. Prethodni Code je uradio 007–011, a ti nastavljaš.

**Gde si i šta smeš:**
- `CLAUDE.md` u korenu opisuje **agenta CimProvera**, ne ovaj posao. Za ovaj posao merodavni su `Mobile/README.md` i `Mobile/Claude/007`–`012`. Agente i `Saobracaj.Common` ne diraš.
- Radiš u worktree-u `C:\Users\Stefan\source\repos\Saobracaj_mobile`, grana **`mobile`**. Glavni folder `C:\Users\Stefan\source\repos\Saobracaj` (grana `novi-izgled`) i folderi `Saobracaj_wt_*` se **ne diraju**.

**Pre rada pročitaj:**
1. `Mobile/README.md`: podešavanja `Lozinke.config` pored `Saobracaj.exe` (`bin\x86\Debug`, nije u git-u). Tamo su `KpServer:Enabled = true` i `KpServer:TestSamoZaposleni = 298,131`.
2. `Mobile/Claude/007_…md`: ugovor sa kPrevozKP serverom, embed, SignalR, toast.
3. `Mobile/Claude/009_…md`, `010_…md`, `011_…md`: objava turnusa, odobravanje, odsustvo u `OP_Odsustvo`, skripte OP_078/OP_079. Build i pokretanje uradi kao u odeljcima „Testiranje” tih fajlova.
4. Ugovor na strani servera: `C:\Users\Stefan\source\repos\kPrevozKP\Docs\integracija-saobracaj.md`. Tu samo čitaš.

**Najvažnija pravila:**
- Svi odgovori, komentari i dokumentacija su na srpskom (latinica).
- Baza `Perftech_Beograd` je **produkcija**:
  - bez izmena `dbo` strukture i bez brisanja `dbo` podataka;
  - upisi u `dbo` samo za **298 (`stefan.o`) i 131 (`panta`)**; test tekstovi počinju sa „[TEST]”.
- `planiranje` objekti se menjaju samo SQL skriptom `Saobracaj\Planiranje\SQL\OP_0xx_*.sql`: prvo proba, pa `-Potvrdi`, uz rezervnu kopiju i provere. Ispis se ne sakriva.
- Lozinke nikad u git, log ili fajl.
- Klik, kucanje i slike ekrana **samo u prozorima koje si ti pokrenuo**. Instance Saobracaja koje pokreneš, na kraju ugasi.
- Posle svakog commita: `git push origin mobile:master` (samo fast-forward, bez `--force`).
- **Server kPrevozKP na portu 5000** je drugog Code-a: koristiš ga, ne gasiš ga i ne pokrećeš drugi. Ako ne odgovara, zapiši i javi Stefanu.
- Prijava u Saobracaj i na telefon: test nalozi `panta` i `stefan.o`, lozinke ti daje Stefan u poruci.

## Prompt / zahtev (za Claude Code)

Važe sva pravila iz odeljka iznad, `Mobile/README.md` i `Mobile/Claude/007`–`011`:
- grana `mobile` → `master` posle svakog commita, bez `--force`;
- klik, kucanje i slike ekrana samo u tvojim prozorima;
- upisi samo za 298 i 131;
- server na portu 5000 je drugog Code-a.

Ovaj fajl (012) dodaj u svoj commit.

### A. Zvonce: zahtev se otvara u Saobracaju i ne potvrđuje se

**Odluka (Stefan):**
- Obaveštenja iz novih tokova (`Putanja` počinje sa `kp://`) **ne traže „Potvrđujem”**.
- **Zahtev za odlučivanje** (`OdsustvoZahtev`, `TurnusZahtev`) stoji u zvoncetu nadređenog ili planera sa dugmetom **„Otvori zahtev”**, dok se ne odobri ili odbije. Posle odluke server ga sam zatvara i nestaje svuda.
- **Odgovor zaposlenom** je samo tekst.

Server i embed radi kPrevozKP 012. Tvoj deo:

1. **Prijem poruke iz embeda.** Kad embed `/embed/obavestenja` pošalje `kp-open-request` sa `{ vrsta: "odsustvo" | "turnus", id }` (format u `Docs/integracija-saobracaj.md` u kPrevozKP repou, posle njihovog 012), Saobracaj otvara svoju formu za odlučivanje **na tom zahtevu**:
   - `odsustvo`: forma za odobravanje zahteva za slobodan dan / godišnji (`EvidencijaZahteva`), sa izabranim zahtevom `id`;
   - `turnus`: `frmZahteviZaposlenih`, sa izabranim zahtevom `id`.

   Ako je zahtev već rešen, prikaži ga sa statusom i porukom „Zahtev je već rešen.”.
2. **Klik na Windows toast** za ove vrste radi isto kao „Otvori zahtev”.
3. **Posle odluke** ništa ne označavaš kao pročitano: server to radi sam (proverava status). Ako embed u Saobracaju i dalje prikazuje obaveštenje, osveži ga posle odluke (postojeći događaj ili ponovno učitavanje).
4. **Usklađivanje sa kPrevozKP:** ako kPrevozKP 012 još nije spojen, a format poruke nije u ugovoru, uradi prijem prema formatu iz ovog fajla i zapiši u „Otvorena pitanja” da treba uskladiti.

### B. Odluke na pitanja iz 011

- **Forma za zahtev „S” na čekanju:** nije potrebna dalja provera. Zabrana u repozitorijumu je dovoljna.
- **Zahtev #1** je povučen (P), a ne odobren. Moja greška u 011. U spisku za prelazak zapiši tačno stanje.
- **Stari odobreni zahtevi bez vezanog reda** (npr. 6363, izvor ZAHTEV, sakrivaju se čim ih DOPUST dodirne i jednim danom): **ostaje kako jeste.** U starom toku kadrovska je ta koja konačno unosi godišnji, pa je njen DOPUST merodavan, i kad je kraći od zahteva. Pravilo „odobren dan se ne gubi” važi za novi tok, gde odluku donosi Saobracaj.
- **Ponuda „Potrebno je da evidentirate GO i izdate rešenje?”** posle odobrenja:
  - za **godišnji** ostaje;
  - za **slobodan dan** (`VrstaZahtevaID = 1`) se **ne prikazuje**, jer GO i rešenje o godišnjem nisu za slobodan dan.

  Izmena važi samo za tu proveru; ostalo ponašanje forme ostaje isto.
- **Zahtev 6387** (298, slobodan dan 28.01.2027, napravio ga je kPrevozKP Code sa telefona): odobri ga i proveri:
  - red u `OP_Odsustvo` sa „Zahtev #6387”;
  - u planu SD;
  - nema ponude za GO;
  - zaposleni dobija obaveštenje.

  Ako kPrevozKP 012 već radi, proveri i da Pantino obaveštenje 103 nestane samo.

### Test i dokumentacija

- Samo 298 i 131.
- Popuni „Izmene”, „Testiranje” (ID-jevi), „Otvorena pitanja” i promeni Status.
- Commit `[mobile]` i `master`.

---

## Cilj

- Nadređeni otvara zahtev iz zvonceta pravo na formu za odluku.
- Posle odluke nema ničeg za potvrđivanje.
- Slobodan dan ne traži rešenje o godišnjem.

## Izmene

### A. Zvonce: „Otvori zahtev” otvara formu za odluku

- `Saobracaj.KpKlijent\KpUgradjeniProzor.cs`:
  - nova poruka stranice **`kp-open-request`** `{ type, vrsta: "odsustvo" | "turnus", id, notificationId }` (oblik iz kPrevozKP 012: `kp-embed-notifications.js` i ugovor 3.2 / 10.8);
    `id` može biti broj ili tekst sa brojem, a ako `vrsta` / `id` nisu na vrhu, čitaju se iz ugnježdenog objekta (`data`, `payload`, `zahtev`, `request`) – rezerva ako se oblik promeni.
    Neispravna poruka samo ide u log („kp-open-request bez ispravne vrste ili ID-ja.”);
  - `OtvoriZahtev` (povratni poziv glavnog prozora, kao `OtvoriUSaobracaju` za Windows obaveštenja);
  - `OsveziObavestenja()`: ako je `/embed/obavestenja` otvoren, šalje mu `kp-refresh` (ugovor 3.2). Saobracaj ništa ne označava kao pročitano.
- `Saobracaj\MainP.KpServer.cs`: `OtvoriZahtevIzZvonceta` – glavni prozor ide ispred, pa `odsustvo` → „Mobilni obrada” (`frmSlobodniDani`) na zahtevu `id`, `turnus` → „Zahtevi zaposlenih” na zahtevu `id`.
  Iste metode (`OtvoriZahtevOdsustva`, `OtvoriZahtevSmene`) koristi i klik na Windows obaveštenje (009), pa tačka 2 važi bez posebne izmene.
  Pri zatvaranju glavnog prozora povratni pozivi se brišu samo ako pripadaju tom prozoru.
- `Saobracaj\Mobile\frmSlobodniDani.Mobilni.cs` / `.cs`:
  - **ispravka greške iz 009:** forma otvorena na zahtevu (Windows obaveštenje, sada i zvonce) birala je red samo vizuelno – „Zahtev ID” i napomena su ostajali prazni (izbor iz koda ne javlja `RedIzabran`),
    a Syncfusion tabela pri prvom prikazu gubi izbor napravljen iz koda (`SelectedRecords` prazan). „Odobri” bi tada palo ili javilo „Niste nadređeni” (zaposleni 0).
    Sada se polja pune iz podataka (`PopuniPolja`), a izbor reda se ponavlja kada je forma prikazana;
  - zahtev koji je već rešen: red je izabran (lista ima kolonu Status), uz poruku **„Zahtev je već rešen.”** i opis („OBRADOVIĆ STEFAN, slobodan dan 30.01. (zahtev #6386): odobren.”);
  - posle odobrenja i odbijanja u novom toku: `KpUgradjeniProzor.OsveziObavestenja()`.
- `Saobracaj\Planiranje\Forme\frmZahteviZaposlenih.cs`:
  - lista ima samo zahteve na čekanju, pa se rešen zahtev prikazuje ispod spiska („Zahtev je već rešen. Zahtev #2: …, sre 27.01.2027., dnevna 07:00–19:00 → slobodan – odobren.”) i u poruci;
  - zahtev na čekanju čiji je primalac drugi planer: prikaz se sam prebacuje na „Svi koji čekaju” i bira ga;
  - posle odluke: `OsveziObavestenja()`.

### Dopuna (odluka Stefana na pitanje 2): zvonce se zatvara posle otvaranja zahteva

- `KpUgradjeniProzor.Zatvori(vrsta)`: zatvara ugrađeni prozor kroz `BeginInvoke` (poziv dolazi iz `WebMessageReceived` tog prozora); u log „Prozor obavestenja zatvoren posle otvaranja zahteva.”.
- `MainP.ZatvoriZvonceZaZahtev()`: posle otvaranja forme za odluku zatvara prozor zvonceta i ponovo aktivira glavni prozor, da forma ostane u prvom planu.
  Poziva se iz „Otvori zahtev” (`kp-open-request`) i iz klika na Windows obaveštenje `OdsustvoZahtev` / `TurnusZahtev` (samo kada je putanja zahteva prepoznata; nepoznata putanja i dalje otvara zvonce).

### B. Odluke na pitanja iz 011

- **Ponuda „Potrebno je da evidentirate GO i izdate rešenje?”** (`frmSlobodniDani.metroButton2_Click`): za `VrstaZahtevaID = 1` (slobodan dan) se ne prikazuje (`JeSlobodanDan`, čita `dbo.EvidencijaZahteva`).
  Za godišnji i ostale vrste ostaje; ako vrsta ne može da se pročita, ponuda ostaje kao do sada. Važi za stari i novi tok, ostalo ponašanje forme je isto.
- **Forma za „S” na čekanju:** bez dalje provere (odluka Stefana).
- **Zahtev #1:** u `Mobile/README.md` je već upisan tačno – „#1 – povučen” (status P); dopunjen je spisak test odsustava (#6387) i lista dorada (012).
- **Stari odobreni zahtevi bez vezanog reda (6363, izvor ZAHTEV):** ostaje kako jeste, bez izmene.

## Testiranje

Saobracaj iz `Saobracaj_mobile\Saobracaj\bin\x86\Debug` (build Debug x86, 0 grešaka), prijava **panta (131)**; moje instance PID 17584, 36452, 3640, 13004, 13960, 23244, 7720 (svaka posle build-a, sve ugašene; poslednja uredno, „Odjava sa servera: 204”).
Server na portu 5000 je drugog Code-a (PID 17448, pa posle njegovog ponovnog pokretanja novi); nisam ga dirao. Oko 23:05 je pokrenut sa kPrevozKP 012, a oko 23:10 kratko nije odgovarao (ponovo pokretan) – sačekao sam.

**Kako je pokretan `kp-open-request`:** moja instanca je pokrenuta sa `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=9333` (samo taj proces). Preko CDP-a (`127.0.0.1:9333`) u **mojoj** ugrađenoj stranici:
pre kPrevozKP 012 – `window.chrome.webview.postMessage({ type: "kp-open-request", … })`; posle – pravi klik na dugme „Otvori zahtev” (`.kp-embed-open-request`). Klikovi na forme preko `Vodi.exe` (UIA, samo moj PID).

| # | Korak | Rezultat | Snimak |
|---|---|---|---|
| 1 | `kp-open-request` odsustvo **6387** (čeka), poruka iz stranice | log „kp-open-request: odsustvo #6387”; glavni prozor ispred, „Mobilni obrada” na redu 6387. Prvi pokušaj: red izabran, ali **„Zahtev ID” prazan** (greška iz 009, vidi Izmene) – ispravljeno, posle ispravke „Zahtev ID” = 6387, napomena „[TEST] 011: slobodan dan iz kalendara turnusa” | 01 |
| 2 | Pravi klik na „Otvori zahtev” (kPrevozKP 012 na serveru, 23:07) | isto kao 1 (log 23:07:43); zvonce: „Čeka odluku” + „Otvori zahtev”, ostali zahtevi „Zatvoreno 23:05” | 02 |
| 3 | „Odobri” na 6387 | potvrda „Odobriti: OBRADOVIĆ STEFAN, slobodan dan 28.01. (zahtev #6387)? Smene koje se ukidaju: čet 28.01. N 19-07” → Yes; „Zahtev #6387 je ODOBREN. Zaposleni je obavešten (Notifikacije ID 105). … (odsustvo ID 44)”; **posle „OK” nema ponude za GO** | 03, 04 |
| 4 | Baza posle odobrenja | `EvidencijaZahteva` 6387 Status 2, Odobrio 131; `Mobile_ZahtevOdsustvaObavestenje` (ZahtevID 6387) OdlukaStatus 2, OdlukaNotifikacijaID **105**; `OP_Odsustvo` **44** SLOBODAN 28.01.2027 „Zahtev #6387”, OdobrioDeSifra 131; `OP_OdsustvoIstorija` **22**; plan **9002** (28.01.) `Odsustvo = SD`; istorija plana **8490** PRERACUN „Odobren zahtev #6387: Slobodan 28.01.”, Forma „Mobilni obrada”; `OP_Smena` 298 za 28.01.: 0 | – |
| 5 | Obaveštenja | **105** (298, `OdsustvoOdgovor`) „[TEST] Zahtev za slobodan dan 28.01. je odobren.”; Pantino **103** (`OdsustvoZahtev`) `Procitao = 1`, 23:08:18 – **zatvorio ga je server sam** 4 s posle odluke (23:08:14); log Saobracaja „Obavestenja osvezena posle odluke (kp-refresh).”; u zvoncetu „Zatvoreno 17.12.2026. 23:08”, nepotvrđenih 2 → 1 | 05 |
| 6 | `kp-open-request` odsustvo **6386** (odobren u 011) | „Mobilni obrada” na 6386, poruka „Zahtev je već rešen. OBRADOVIĆ STEFAN, slobodan dan 30.01. (zahtev #6386): odobren.”; izbor reda ostao | 06 |
| 7 | `kp-open-request` turnus **#2** (odobren) | „Zahtevi zaposlenih”, poruka i red ispod spiska „Zahtev je već rešen. Zahtev #2: OBRADOVIĆ STEFAN, sre 27.01.2027., dnevna 07:00–19:00 → slobodan – odobren.” | 07, 08 |
| 8 | `kp-open-request` turnus **#8** (`id` kao tekst „8”, forma već otvorena) | „Zahtev je već rešen.” (zaposleni ga je povukao) | – |
| 9 | Neispravne poruke (`vrsta: "nesto"`; bez `id`) | samo log „kp-open-request bez ispravne vrste ili ID-ja.”, bez prozora | – |
| 10 | Završni build: `kp-open-request` odsustvo **6385** (odbijen) | poruka „Zahtev je već rešen.”, „Zahtev ID” = 6385 (pročitano iz prozora) | – |

### Dopuna: zatvaranje zvonceta (17.12.2026, 23:52–23:54)

Moja instanca PID 24256 (build posle izmene, 0 grešaka), prijava panta; ugašena uredno („Odjava sa servera: 204”). Zahtevi **6383** i **6388** su samo otvoreni, **ne odlučivani** (posle testa oba Status 0, obaveštenja 91 i 108 nepročitana).

| # | Korak | Rezultat | Snimak |
|---|---|---|---|
| 11 | Zvonce: dva zahteva sa „Otvori zahtev” (6388 GO 22.–24.02.2027, 6383 SD 15.02.2027); pravi klik na „Otvori zahtev” za **6388** | log „kp-open-request: odsustvo #6388” (23:53:15), pa „Prozor obavestenja zatvoren posle otvaranja zahteva.” (23:53:21); prozor „Obaveštenja” više ne postoji; **prvi plan: „Mobilni obrada” (moj PID)**; „Zahtev ID” = 6388 | 09, 10 |
| 12 | Zvonce ponovo otvoreno, pa klik na Windows obaveštenje za **6383** (obaveštenje 91) | zvonce zatvoreno (23:54:02), „Mobilni obrada” na 6383, „Zahtev ID” = 6383 | 11 |

Kako je „kliknut” toast u koraku 12: Centar obaveštenja nije moj prozor, pa sam pozvao isto što Windows poziva pri kliku – `INotificationActivationCallback.Activate` na COM aktivatoru moje instance (CLSID iz `HKCU\Software\Classes\AppUserModelId\<putanja Saobracaj_mobile exe>`, bez `LocalServer32`, pa se veže samo za pokrenut proces), sa argumentima toasta `vrsta=obav;id=91;kind=odsustvozahtev`.
U tom koraku forma **nije** preuzela prvi plan od VS Code-a drugog razgovora: Windows procesu bez korisnikovog unosa ne daje prvi plan, a moj COM poziv tu dozvolu ne prenosi. Pri pravom kliku na toast dozvolu daje shell. Prvi plan je zato potvrđen samo u koraku 11.

**Upisi u bazu (sve za 298, odluka 131):** `dbo.EvidencijaZahteva` **6387** (odobren); `dbo.Notifikacije` **105** (moje, odluka), **103** zatvorio server; `planiranje.Mobile_ZahtevOdsustvaObavestenje` red za 6387 (odluka); `OP_Odsustvo` **44**; `OP_OdsustvoIstorija` **22**; `OP_TurnusPlanDanIstorija` **8490** (plan 9002).
Ostali koraci su samo otvaranje formi i čitanje. Dan 8992 nije diran.

**Nije posebno klikano:** Windows obaveštenje (toast) – Centar obaveštenja nije moj prozor. Klik ide istim metodama (`OtvoriZahtevOdsustva` / `OtvoriZahtevSmene`) kao „Otvori zahtev”, provereno u koracima 1–10.
Testova u repou za ovaj kod nema; provera je ručna, iznad.

## Otvorena pitanja

1. ~~Usklađivanje sa kPrevozKP 012~~ – **zatvoreno:** kPrevozKP 012 je spojen u njihov master (`325cd65`), oblik `kp-open-request` je usklađen (Stefan, 17.12.2026).
2. ~~Ugrađeni prozor obaveštenja ostaje otvoren~~ – **zatvoreno:** odluka Stefana – zvonce se zatvara posle „Otvori zahtev” i posle klika na Windows obaveštenje zahteva (Dopuna, koraci 11–12). Prvi plan posle pravog klika na toast nisam mogao da potvrdim (vidi korak 12).
3. **Greška iz 009 (prazan „Zahtev ID” pri otvaranju na zahtevu)** je ispravljena ovde. Odluke iz 009/010 su donošene posle ručnog klika na red, pa nisu pogođene.
4. **Pantino „Nepotvrđenih: 1”** posle testa je obaveštenje **91** za zahtev **6383** (298, slobodan dan 15.02.2027, iz 009), koji još čeka odluku – zato ostaje otvoren, kako i treba. Nisam ga odlučivao; ide u test podatke za brisanje (README, tačka 3).
