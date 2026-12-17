# 008 – Saobracaj: sopstveni zvuci, bez obaveštenja za otvorenu konverzaciju, pravilo o prozorima

Datum: 17.12.2026.
Status: **prompt spreman**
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

_(popunjava Claude Code)_

## Testiranje

_(popunjava Claude Code)_

## Otvorena pitanja

_(popunjava Claude Code)_
