# 008 – Saobracaj: sopstveni zvuci, bez obaveštenja za otvorenu konverzaciju, pravilo o prozorima

Datum: 17.12.2026.
Status: **završeno** (faze 0–3; „Ne uznemiravaj” i zvonce uživo čekaju Stefana, Otvorena pitanja 1–2)
Repo: **Saobracaj**, folder **`C:\Users\Stefan\source\repos\Saobracaj_mobile`**, grana **`mobile`**.
Par sa: **kPrevozKP 008** (drugi Claude Code; server i web deo).

> **Jezik:** sve na srpskom (latinica), osim naziva iz koda i komandi.

---

## Prompt / zahtev (za Claude Code)

Radiš na repozitorijumu **Saobracaj**, u folderu `Saobracaj_mobile`, na grani `mobile`. Važe pravila iz `CLAUDE.md` i iz fajla `Mobile/Claude/007_...md`:
- posle svakog završenog commita `[mobile]` prebaci na `master` (fetch, merge `origin/master`, build, `git push origin mobile:master` bez `--force`, `git push origin mobile`);
- bez upisa u bazu;
- tajne samo kroz DPAPI;
- ne diraš agente ni `Saobracaj.Common`.

### Faza 0: pravilo o prozorima (bez izuzetka)

- Automatski klik, kucanje i slike ekrana radiš **samo u prozorima koje si ti pokrenuo u ovom razgovoru**. Pre svake radnje proveri ID procesa.
- Nikad u drugim prozorima: browseri koje nisi otvorio, Saobracaj koji nisi pokrenuo, prozori drugog Claude Code razgovora. (Razlog: 17.12. je jedan klik greškom pogodio prozor „KP web – Brave” drugog razgovora.)
- **Upiši ovo pravilo u `CLAUDE.md`**, u odeljak „Pravila saradnje”, i commituj.

### Faza 1: sopstveni zvuci (odluka Stefana)

- **Fajlovi** (originale u Downloads ne menjaj, samo kopiraj u projekat, sa „Copy to Output Directory”):
  - **čet:** `C:\Users\Stefan\Downloads\app-cet.mp3`;
  - **obaveštenja (zvonce):** `C:\Users\Stefan\Downloads\app-notifikacija.mp3`.
  Isti fajlovi se koriste u mobilnoj i web aplikaciji (kPrevozKP 008).
- **Windows obaveštenja (toast) za nepakovanu aplikaciju ne mogu pouzdano da puste sopstveni zvuk iz fajla.** Zato:
  - toast se prikazuje **bez sistemskog zvuka** (`ToastAudio` sa `Silent = true`, i za „važne” Naredba/Turnus);
  - Saobracaj sam pušta odgovarajući mp3 pri prikazu toasta (npr. `System.Windows.Media.MediaPlayer` iz WPF sklopova, koje WinForms sme da referencira, ili drugi način bez novih velikih zavisnosti). Izbor obrazloži.
  - Najviše jedan zvuk u 2 s.
- **Poštuj „Ne uznemiravaj”:** ako Windows prijavljuje da korisnik ne prima obaveštenja (Focus / „Ne uznemiravaj”, igra preko celog ekrana, prezentacija), zvuk se ne pušta, a toast ide tiho u Centar obaveštenja. Npr. `SHQueryUserNotificationState`.
- Sve ovo radi samo kad je `KpServer:Enabled = true`.

### Faza 2: bez obaveštenja za konverzaciju koja je već otvorena

- Ako je ugrađeni prozor četa **aktivan** (u fokusu) i u njemu je otvorena konverzacija sa pošiljaocem nove poruke, **ne prikazuj Windows obaveštenje i ne puštaj zvuk**. Poruka se ionako vidi u prozoru.
  Ako prozor nije u fokusu ili je otvorena druga konverzacija, obaveštenje ide normalno, sa zvukom.
- Koja je konverzacija otvorena, saznaj po ugovoru: **pre ove faze ponovo pročitaj** `C:\Users\Stefan\source\repos\kPrevozKP\Docs\integracija-saobracaj.md`, jer ga drugi Code u ovoj doradi dopunjava (aktivna konverzacija, tihi push).
  Ako ugovor to ne daje, koristi ono što embed stranica već nudi, ili zapiši šta nedostaje.

### Faza 3: provera

- Za test pokreni server kPrevozKP (samo pokretanje): `cd C:\Users\Stefan\source\repos\kPrevozKP` pa `dotnet run --launch-profile kPrevozApp`. Ako port 5000 već koristi drugi Code, koristi taj server.
- Proveri (Saobracaj koji si ti pokrenuo, `stefan.o`):
  - poruka od `panta` daje toast i zvuk `app-cet`;
  - kad je ta konverzacija otvorena i aktivna u ugrađenom prozoru, nema ni toasta ni zvuka;
  - uključen „Ne uznemiravaj” znači bez zvuka.
  Poruke od `panta` šalji kroz API ili test skriptu, **ne klikom u tuđ browser prozor**.
- Toast i zvuk za zvonce (`app-notifikacija`) proveri ako drugi Code ili Stefan napravi „[TEST]” obaveštenje. Ti ne upisuješ u bazu; ako ga nema, zapiši da ostaje za Stefana.
- Slike ekrana u `Mobile\Claude\008_screens\`. Popuni „Izmene”, „Testiranje” i „Otvorena pitanja” i promeni Status, commit `[mobile]` i prebacivanje na `master`.
- Na kraju ugasi sve što si pokrenuo.

### Napomena

Provera ML formi iz 007 **nije potrebna**. Stefan je potvrdio da se ML više ne koristi.

---

## Cilj

- Saobracaj pušta KP zvukove za čet i obaveštenja i poštuje „Ne uznemiravaj”.
- Nema obaveštenja za poruku koja se već vidi u otvorenom četu.
- Pravilo o prozorima je u `CLAUDE.md`.

## Izmene

| Faza | Commit | Šta |
|---|---|---|
| 0 | `9beacb3` | Pravilo o prozorima u `CLAUDE.md` („Pravila saradnje”), uz dopunu: UI Automation pretraga uvek kreće od prozora sopstvenog procesa, nikad od korena radne površine. |
| 1 | `2c28972` | KP zvuci, tihi toast, „Ne uznemiravaj”. |
| 2 | `de3df01` | Bez obaveštenja i zvuka za konverzaciju otvorenu u aktivnom četu (ugovor 4.5). |

### Faza 1: zvuci

- `Saobracaj.KpKlijent\Zvuci\app-cet.mp3` i `app-notifikacija.mp3`: kopije iz `Downloads` (originali nisu dirani), `CopyToOutputDirectory`; završavaju u `bin\...\Zvuci\` pored `Saobracaj.exe`.
- `KpZvuci.cs` (novo):
  - **plejer: `System.Windows.Media.MediaPlayer`** iz `PresentationCore` / `WindowsBase`. Ti sklopovi su deo .NET Framework-a, pa nema novih paketa. `SoundPlayer` pušta samo `.wav`, a MCI (`winmm`) je zastareo i ne javlja greške. Plejer se pravi i koristi samo na UI niti (WinForms petlja poruka pokreće i WPF Dispatcher). Greška (npr. Windows N bez Media Feature Pack-a) ide samo u log i isključuje zvuk do kraja sesije, bez pada.
  - najviše jedan zvuk u 2 s, zajedničko za čet i zvonce;
  - **„Ne uznemiravaj”**, proverava se pri svakom obaveštenju, i dovoljan je jedan od tri izvora:
    - `SHQueryUserNotificationState` (dokumentovano): aplikacija ili igra preko celog ekrana, prezentacija, quiet time;
    - WNF stanje ljuske `WNF_SHEL_QUIETHOURS_ACTIVE_PROFILE_CHANGED` (Focus assist / „Ne uznemiravaj” na Windows 10/11; nije dokumentovano, pa svaka greška znači „nije tiho”);
    - `HKCU\...\Notifications\Settings\NOC_GLOBAL_SETTING_TOASTS_ENABLED = 0`.
- `KpWindowsObavestenja.cs`: svaki toast dobija `ToastAudio { Silent = true }`, i „važni” Naredba/Turnus. Zvuk pušta Saobracaj posle prikaza: čet `app-cet.mp3`, zvonce `app-notifikacija.mp3`. Uz „Ne uznemiravaj” nema zvuka, a toast ide sa `SuppressPopup = true` (tiho u Centar obaveštenja).
  - Log: „Windows obaveštenje <oznaka>, zvuk …” ili „bez zvuka (razlog)”, odnosno „tiho (razlog)”.
- Sve radi samo kad je `KpServer:Enabled = true`, jer se bez toga ni toast ni zvuk ne prave.

### Faza 2: otvorena konverzacija

Ugovor je ponovo pročitan: poglavlje 4.5 i poruke `kp-chat-view` / `kp-host-active` u 3.2 dodao je drugi Code u 008.

- `KpUgradjeniProzor.cs`:
  - `kp-chat-view` (`user`, `active`) se pamti po prozoru i zaboravlja kad se prozor zatvori;
  - `kp-host-active` se šalje stranici četa: `Activated` → `true`, `Deactivate` i minimizovanje → `false`, i odmah posle `kp-ready`. Šalje se samo kad se vrednost promeni.
- `VidiKonverzaciju(pošiljalac)`: prozor četa je otvoren, nije minimizovan, `Form.ActiveForm` je taj prozor **i** on je Windows prozor u prvom planu (`GetForegroundWindow`), a poslednji `kp-chat-view` ima `user` = pošiljalac i `active = true`.
- `KpWindowsObavestenja.Poruka`: u tom slučaju nema toasta ni zvuka (log „se vidi u otvorenom četu”); inače toast i zvuk normalno.
- Ako stranica još ne šalje `kp-chat-view` (server pre 008), važi ponašanje iz 007: aktivan prozor četa = poruka se vidi.

## Testiranje

Laptop STEFAN-LP, lokalni server kPrevozKP koji sam pokrenuo (`dotnet run --launch-profile kPrevozApp`, port 5000 je bio slobodan; web deo 008 drugog Code-a od 16:26). Saobracaj (`bin\x86\Debug`, PID koji sam pokrenuo), prijavljen kao `stefan.o`. Poruke od `panta` su slate preko mobilnog API-ja servera (`/api/mobile/auth/login` + `POST /api/chat/messages`), ne kroz browser. Lozinke su bile samo u promenljivoj okruženja test procesa.

**Pravilo o prozorima:** svaka radnja je išla na hwnd ili UIA element čiji je PID proveren (moj `Saobracaj.exe` ili njegov `msedgewebview2.exe`, čiji je roditelj taj Saobracaj). Prijava i klik na ikonicu su urađeni porukama (`CB_SELECTSTRING`, `WM_SETTEXT`, `PostMessage` klik) direktno na kontrole mog prozora, bez pomeranja miša. Slike ekrana su pravljene sa `PrintWindow` samo za moje prozore. Toast (prozor ljuske) nije ni kliknut ni snimljen. Dokaz za toast i zvuk je log Saobracaja.

| Provera | Rezultat (log `KpServer-20261217.log`) | Snimak |
|---|---|---|
| Build Debug\|x86 posle svake faze, Release\|x86 na kraju | prolazi, 0 grešaka | – |
| MediaPlayer na WinForms niti otvara `app-cet.mp3` | otvoren, trajanje 1,6 s | – |
| Poruka od `panta`, čet nije otvoren | 16:28:37 „Windows obaveštenje chat:panta, zvuk app-cet.mp3” | – |
| Dve poruke u razmaku 0,2 s | prva sa zvukom; druga „bez zvuka (manje od 2 s od prethodnog zvuka)”, toast zamenjen (ista oznaka) | – |
| Konverzacija sa `panta` otvorena, prozor četa aktivan | 16:29:47 „Poruka od chat:panta se vidi u otvorenom četu: bez obaveštenja i zvuka” | `02_otvorena_konverzacija_bez_toasta.png` |
| Aktivan prozor četa, otvorena **druga** konverzacija (a.petar, samo prikaz) | 16:30:19 toast i zvuk. Ovo potvrđuje da odlučuje `kp-chat-view`: rezervno ponašanje iz 007 bi ga utišalo. | `03_druga_konverzacija_toast.png` |
| Konverzacija sa `panta` otvorena, ali je aktivan Glavni meni | 16:30:39 toast i zvuk | `01_glavni_meni_kruzic.png` (kružić 1) |
| Otvaranje konverzacije u ugrađenom četu | „chat:panta uklonjeno (bilo 1, ostalo 0)” (pročitano, 007 radi i dalje) | – |
| Stanje „Ne uznemiravaj” pri testu | isključeno (WNF profil 0, `SHQueryUserNotificationState` = 5), pa je zvuk pušten | – |
| „Ne uznemiravaj” uključen → bez zvuka | **nije provereno uživo**, vidi Otvorena pitanja 1 | – |
| Zvonce: toast i `app-notifikacija.mp3` | **nije provereno uživo**, vidi Otvorena pitanja 2 | – |
| Zatvaranje glavnog prozora | „Odjava sa servera: 204”, `kp-token.bin` obrisan; zatim su ugašeni moj Saobracaj (skrivena forma prijave, 007 pitanje 5) i server | – |

Testova koji pokrivaju izmenjeni kod u repou nema (`Saobracaj.KpKlijent` nema test projekat); provera je ručna, iznad.

## Otvorena pitanja

1. **„Ne uznemiravaj” uživo.** Uključivanje traži klik u Windows panelu (Centar obaveštenja / Podešavanja), a to nije prozor koji sam ja pokrenuo, pa ga po pravilu nisam dirao. Detekcija je proverena čitanjem stanja (isključeno = 0), ali ne i sa uključenim. **Stefane:** uključi „Ne uznemiravaj”, pošalji poruku od `panta` i proveri:
   - u `%LOCALAPPDATA%\Saobracaj\Logs\KpServer-<datum>.log` treba da piše „Windows obaveštenje chat:panta tiho (ne uznemiravaj).”;
   - nema zvuka;
   - obaveštenje je samo u Centru obaveštenja.

   Ako tamo piše „zvuk app-cet.mp3”, javi: WNF vrednost na tvojoj verziji Windows-a je drugačija, i rezerva je samo registar.
2. **Zvonce (`app-notifikacija.mp3`) uživo.** Tokom testa nije stiglo „[TEST]” obaveštenje, a ja ne upisujem u bazu. Kod je isti put kao za čet. **Stefane:** pošalji jedno „[TEST]” obaveštenje za `stefan.o` dok je Saobracaj otvoren i proveri zvuk i log „Windows obaveštenje obav:<ID>, zvuk app-notifikacija.mp3”. Zajedno sa 007 pitanjem 1 (toast, klik, uklanjanje).
3. **Glasnoća.** Zvuk ide preko podrazumevanog izlaza i glasnoće Windows-a (mikser „Saobracaj”). Posebnog podešavanja u aplikaciji nema; dodati ga ako korisnici traže.
4. **„Važne” Naredba/Turnus** su i dalje scenarij „Reminder” (ostaju na ekranu), ali sada bez sistemskog zvuka, samo sa `app-notifikacija.mp3` i uz ograničenje od 2 s. Ako treba da se čuju jače ili da se zvuk ponavlja, to je nova odluka.
5. **Prijava sa automatizacijom:** UIA `Name` polja lozinke forme prijave (Syncfusion `TextBoxExt`) vraća upisani tekst čitljivo. To je postojeće ponašanje forme, nije deo ove dorade, ali čitač ekrana bi mogao da izgovori lozinku.
