# 007 – Saobracaj: čet i obaveštenja iz kPrevozKP servera (desktop klijent)

Datum: 17.12.2026.
Status: **završeno** (faze 1–6; obaveštenje zvonceta uživo čeka test, Otvorena pitanja 1)
Repo: **Saobracaj** (`PantaITKP/Saobracaj`), radni folder **`C:\Users\Stefan\source\repos\Saobracaj_mobile`**, grana **`mobile`**.
Par sa: **kPrevozKP 007** (server deo, drugi Claude Code razgovor). Server i ugovor su u repou kPrevozKP: `C:\Users\Stefan\source\repos\kPrevozKP`.

> **Jezik:** svi odgovori Stefanu, izveštaji, pitanja, poruke commitova i tekst u ovom fajlu na **srpskom jeziku (latinica)**. Na engleskom ostaju samo nazivi iz koda i komande.

---

## Prompt / zahtev (za Claude Code)

Radiš na repozitorijumu **Saobracaj** (centralna desktop aplikacija, WinForms). Zadatak je da Saobracaj postane još jedan klijent servera **kPrevozKP**, uz web i mobilnu aplikaciju:
- **čet** sa korisnicima iz `dbo.Korisnici`, u ugrađenom prozoru;
- **obaveštenja (zvonce)**;
- **Windows obaveštenja** kad stigne poruka ili obaveštenje;
- **uklanjanje obaveštenja** kad se pročita na drugom uređaju.

Saobracaj **ne šalje push i ne piše logiku četa**. To radi server; Saobracaj samo prikazuje i javlja.

### Obavezno pre početka

1. Pročitaj **`CLAUDE.md`** u korenu repoa. Njegova pravila važe i ovde, posebno:
   - tajne samo kroz DPAPI;
   - `dbo` samo za čitanje;
   - postavljanje agenta samo skriptom.
   Ova dorada **ne dira agente** (CimProvera, TelegramiImport) i ne postavlja ništa na server.
2. Pročitaj ugovor **`C:\Users\Stefan\source\repos\kPrevozKP\Docs\integracija-saobracaj.md`** i **`...\kPrevozKP\Docs\obavestenja-za-centralnu-aplikaciju.md`**.
   **Ugovor je merodavan.** Ne pretpostavljaj ništa što u njemu ne piše.
   - Repo kPrevozKP **samo čitaš i pokrećeš**, ne menjaš ga.
   - Ako ugovoru nešto nedostaje, zapiši tačno šta u „Otvorena pitanja” i nastavi sa ostalim.
3. Drugi Code paralelno dopunjuje ugovor (događaj „procitano”, oznake obaveštenja). **Pre Faze 5 ponovo pročitaj ugovor.**

### Grana, commit i spajanje u `master` (odluka Stefana)

- Radiš **isključivo u folderu `C:\Users\Stefan\source\repos\Saobracaj_mobile`**, na grani **`mobile`**.
  Glavni folder `C:\Users\Stefan\source\repos\Saobracaj` (grana `novi-izgled`) i worktree-ove `Saobracaj_wt_*` **ne diraš**: tu Stefan radi paralelno.
- **Posle svakog završenog commita prebaci sve na `master`:**
  1. `git fetch origin`;
  2. ako se `origin/master` pomerio, `git merge origin/master` u `mobile`. Ako ima konflikata, **stani**, ne pushuj, i zapiši to u „Otvorena pitanja”;
  3. build glavne aplikacije mora proći, a ako postoje testovi koji pokrivaju izmenjen kod, i oni;
  4. `git push origin mobile:master`, samo fast-forward, **nikad `--force`**;
  5. `git push origin mobile`.
- Commit poruke na srpskom, sa oznakom `[mobile]` na početku.

### Prekidač: sve novo je podrazumevano isključeno

- U `App.config` glavne aplikacije dodaj:
  - `KpServer:Enabled` = **`false`**;
  - `KpServer:BaseUrl` = `http://localhost:5000`.
- Kad je `Enabled = false`, Saobracaj radi **potpuno isto kao danas**: nema ikonica, nema veze sa serverom, nema grešaka.
- Za lokalno testiranje uključi ga u **lokalnoj** konfiguraciji (npr. `App.Local.config` ili korisnička podešavanja van git-a), ne u commitovanom `App.config`.

### Baza

- Saobracaj radi na `Perftech_Beograd` (produkcija). **Ova dorada ne upisuje ništa u bazu.** Sve ide preko servera.
- Test obaveštenja za zvonce pravi drugi Code (kPrevozKP), ne ti.
- Test nalozi za prijavu: `stefan.o` i `panta`. Lozinke ti daje Stefan u poruci. **Nikad u git, log ili fajl**; token čuvaj samo kroz DPAPI, kao što `CLAUDE.md` traži.

### Faze

**Faza 1: glavna aplikacija na .NET Framework 4.8**
- Samo `Saobracaj\Saobracaj.csproj` i `GanttChart` (ako ga koristi samo glavna aplikacija): `TargetFrameworkVersion` `v4.6.1` → **`v4.8`**.
- **`Saobracaj.Common` i svi `Saobracaj.Agent.*` projekti ostaju na sadašnjoj verziji.** Common koriste i agenti, koji su na net462. Glavna aplikacija na 4.8 sme da referencira Common na net461.
- Proveri i popravi posledice: NuGet paketi, `App.config` (`supportedRuntime`), binding redirects, Syncfusion i druge biblioteke.
- Build Debug i Release bez grešaka, a aplikacija se pokreće i otvara glavni prozor.
- Zapiši šta treba za razvoj na drugim računarima (.NET 4.8 Developer Pack, ako nije u Visual Studio-u).
- Commit, pa prebacivanje na `master`.

**Faza 2: prijava na server**
- Pronađi gde se korisnik prijavljuje u Saobracaj i kako se proverava (`dbo.Korisnici`).
- Kad je `KpServer:Enabled = true`, posle uspešne prijave Saobracaj **istim korisničkim imenom i lozinkom** u pozadini traži token od servera (`/api/desktop/auth/login` iz ugovora).
  - Neuspeh servera **ne sme** da spreči rad u Saobracaju. Ikonice ostaju sive, a u log ide kratka poruka bez lozinke.
- Refresh token se čuva samo kroz **DPAPI** (`%LOCALAPPDATA%\Saobracaj\...`); lozinka se ne čuva nigde.
- Pri odjavi ili zatvaranju: `/logout` po ugovoru.

**Faza 3: ikonice i ugrađeni prozori**
- U glavnom prozoru, na vidljivom mestu u traci: ikonica **čet** i ikonica **zvonce**, sa **žutim kružićem (`#f2c200`) i crvenim brojem (`#791a28`)**. Kad je broj 0, kružić se **ne prikazuje** (pravilo iz dizajn sistema kPrevozKP).
- Početni brojevi dolaze sa `GET /api/desktop/counts`, a posle se ažuriraju preko SignalR događaja.
- Klik na čet otvara prozor sa **WebView2**, koji prikazuje `/embed/chat` preko jednokratnog koda (`/account/desktop-sso`, po ugovoru). Isto za zvonce i `/embed/obavestenja`.
  - Jedan prozor po vrsti (ponovni klik ga samo aktivira), veličine oko 900×600, sa promenljivom veličinom.
- Ako WebView2 Runtime nije instaliran, prikaži jasnu poruku sa linkom, bez pada aplikacije.

**Faza 4: SignalR i Windows obaveštenja**
- `Microsoft.AspNetCore.SignalR.Client`, u verziji koja podržava .NET Framework (proveri).
- Veza sa hubom po ugovoru, sa tokenom i automatskim ponovnim povezivanjem. Kad je server nedostupan, ikonice su sive, bez blokiranja rada.
- **Windows obaveštenja (odluka Stefana): prava Windows 10/11 obaveštenja** (toast, ostaju u Centru obaveštenja), npr. preko `Microsoft.Toolkit.Uwp.Notifications` (`ToastNotificationManagerCompat`), a ne stari balon iz trake.
  - Nova poruka: naslov „Nova poruka od Ime Prezime”, ispod početak poruke.
  - Novo obaveštenje: naslov po vrsti („Novo saopštenje” / „Nova naredba” / „Novi turnus”), ispod početak teksta.
  - Klik na obaveštenje otvara odgovarajući ugrađeni prozor (konverzaciju ili obaveštenje).
  - Svako obaveštenje dobija **oznaku (tag) iz ugovora** (npr. `chat:<username>`, `obav:<ID>`), da bi moglo da se ukloni.
  - Proveri šta je potrebno da toast radi za nepakovanu WinForms aplikaciju (AUMID, prečica u Start meniju) i uradi to bez administratorskih prava.

**Faza 5: uklanjanje kad se pročita na drugom uređaju**
- **Ponovo pročitaj ugovor.** Drugi Code ga je dopunio događajem „procitano” i šemom oznaka.
- Kad stigne „procitano”, ukloni Windows obaveštenje sa tom oznakom (`ToastNotificationManagerCompat.History.Remove(tag, group)`) i ažuriraj kružiće.
- Kad korisnik pročita u ugrađenom prozoru, server to zna sam (embed stranica je deo servera); Saobracaj samo uklanja svoje obaveštenje kad stigne događaj.
- Ako ugovor za ovo još nije gotov, uradi sve ostalo, a ovaj deo zapiši u „Otvorena pitanja”.

**Faza 6: provera**
- Za test pokreni lokalno server kPrevozKP, samo pokretanje bez izmena:
  `cd C:\Users\Stefan\source\repos\kPrevozKP` pa `dotnet run --launch-profile kPrevozApp` (`http://localhost:5000`).
  Ako port 5000 već zauzima drugi Code, koristi taj server.
- Proveri sa nalozima `stefan.o` (Saobracaj) i `panta` (web na `http://localhost:5000` u browseru, ili emulator ako radi):
  - prijava;
  - kružići;
  - čet u ugrađenom prozoru;
  - Windows obaveštenje za poruku, i klik na njega;
  - test obaveštenje (napravi ga drugi Code ili Stefan) i Windows obaveštenje;
  - čitanje na webu uklanja Windows obaveštenje;
  - server ugašen → Saobracaj radi normalno, ikonice sive;
  - `Enabled = false` → nema ničeg novog.
- Slike ekrana u `Mobile\Claude\007_screens\`.
- Popuni „Izmene”, „Testiranje” i „Otvorena pitanja” u ovom fajlu, promeni Status, commit i prebacivanje na `master`.

### Pravila

- Važe pravila iz `CLAUDE.md` repoa. Ova dorada:
  - **ne dira agente** i ne postavlja ništa;
  - **ne upisuje u bazu**;
  - **ne menja `dbo`**.
- Tajne i lozinke nikad u git, log ili chat izveštaj. Token samo kroz DPAPI.
- Glavni folder `Saobracaj` i `Saobracaj_wt_*` worktree-ovi se ne diraju.
- `--force` push je zabranjen.
- Stani i pitaj Stefana ako:
  - prelazak na 4.8 lomi nešto što ne može da se popravi bez većih izmena;
  - spajanje sa `origin/master` ima konflikte;
  - ugovor traži nešto što bi menjalo bazu.

---

## Cilj

- Saobracaj (glavna aplikacija na .NET 4.8) ima čet i zvonce iz kPrevozKP servera, sa žutim kružićima, ugrađenim prozorima i pravim Windows obaveštenjima koja nestaju kad se pročita na drugom uređaju.
- Sve je iza prekidača `KpServer:Enabled` (podrazumevano isključen), pa Saobracaj bez njega radi isto kao danas.
- Svaki završen commit je prebačen na `master` bez `--force`.

## Izmene

### Faza 1: .NET Framework 4.8

- `Saobracaj\Saobracaj.csproj` i `GanttChart\GanttChart.csproj`: `TargetFrameworkVersion` `v4.6.1` → `v4.8` (GanttChart koristi samo glavna aplikacija).
- `Saobracaj\App.config`: `supportedRuntime` → `.NETFramework,Version=v4.8`; dodati ključevi `KpServer:Enabled=false`, `KpServer:BaseUrl=http://localhost:5000`, `KpServer:TimeoutSeconds=10` (unutar postojećeg `<appSettings file="Lozinke.config">`).
- `Saobracaj.Common` (net461) i svi `Saobracaj.Agent.*` (net462) nisu dirani.
- NuGet paketi i binding redirect-i: bez izmena; build Debug|x86 i Release|x86 prolazi bez grešaka (upozorenja su ista vrsta kao na 4.6.1: Syncfusion 18/19 MSB3277, NU190x ranjivosti postojećih paketa; ukupno manje nego na 4.6.1).
- Aplikacija se pokreće na 4.8, prijava radi i otvara „Glavni meni” (`007_screens\01_net48_glavni_prozor.png`).

**Razvoj na drugom računaru:** Visual Studio 2022/2026 sa komponentom „.NET Framework 4.8 targeting pack” (u VS 2026 je podrazumevano). Bez Visual Studio-a: „.NET Framework 4.8 Developer Pack”. Korisnicima treba samo .NET Framework 4.8 runtime (Windows 10 1903+ i Windows 11 ga već imaju).
Napomena za novi worktree: `packages\` nije u git-u – `MSBuild Saobracaj.sln -t:restore -p:RestorePackagesConfig=true`, i kopija `Saobracaj\SqlServerTypes\x86|x64`.

### Faza 2: prijava na server

- Nova biblioteka **`Saobracaj.KpKlijent`** (SDK-stil, `net48`, PackageReference): sav kod za server je ovde, a glavna aplikacija je referencira (`ProjectReference`). Agenti i `Saobracaj.Common` je ne vide.
  - `KpPodesavanja` – `KpServer:Enabled/BaseUrl/TimeoutSeconds` iz `App.config`; `Lozinke.config` pored exe-a ima prednost (tu se lokalno uključuje, van git-a). Neispravan `BaseUrl` = isključeno.
  - `KpApi` – `login`, `refresh`, `logout`, `counts`, `web-session`, `chat/users/{u}`; timeout iz podešavanja; mrežna greška = „server nedostupan” bez izuzetka.
  - `KpTokenSkladiste` – refresh token samo kroz DPAPI (`CurrentUser`, uz entropiju) u `%LOCALAPPDATA%\Saobracaj\kp-token.bin`; access token samo u memoriji; lozinka se ne čuva nigde (samo u memoriji tekuće sesije, za ponovni login kad refresh vrati 401, ugovor 2.2).
  - `KpSesija` – pozadinska petlja (30 s kad server ne odgovara, 60 s kad radi), obnova tokena 2 min pre isteka ili posle 401, samo jedna nit istovremeno (`SemaphoreSlim`); 401/403 pri prijavi = bez novih pokušaja do sledeće prijave u Saobracaj; token iz ranijeg pokretanja (npr. posle pada) se pri pokretanju opoziva (`logout`).
  - `KpLog` – `%LOCALAPPDATA%\Saobracaj\Logs\KpServer-yyyyMMdd.log`: samo opis, HTTP status i poruka servera, naziv izuzetka; nikad lozinka ni token.
- `Sifarnici\frmLogovanje.cs`: posle uspešne prijave (oba postojeća puta, `Click` i `Enter`) `PrijaviNaKpServer` → `KpSesija.Pokreni(korisnik, lozinka, glavniProzor)`; ponovni poziv za istog korisnika ništa ne radi (forma prijave ume da otvori dva glavna prozora).
- `MainP.KpServer.cs` (novi deo `MainP`): kad se zatvori poslednji glavni prozor, `logout` (najviše 3 s čekanja), brisanje tokena; isto pri `Application.ApplicationExit`.
- Paketi glavne aplikacije podignuti na verzije koje traži SignalR 10.0.16 (inače bi u bin ostale stare i SignalR ne bi radio): System.Text.Json 6.0.2 → 10.0.16, Microsoft.Bcl.AsyncInterfaces 6.0.0 → 10.0.16, System.Text.Encodings.Web 6.0.0 → 10.0.16, System.Diagnostics.DiagnosticSource 6.0.0 → 10.0.16, System.Threading.Channels 8.0.0 → 10.0.16, System.Memory 4.6.0 → 4.6.3, System.Buffers 4.6.0 → 4.6.1, System.Numerics.Vectors 4.6.0 → 4.6.1, System.Runtime.CompilerServices.Unsafe 6.1.0 → 6.1.2, System.Threading.Tasks.Extensions 4.5.4 → 4.6.3, System.ValueTuple 4.5.0 → 4.6.2, novi System.IO.Pipelines 10.0.16; binding redirect-i u `App.config` prema tim verzijama (redirect za System.Text.Encodings.Web je ranije pokazivao na 4.0.5.1, a u bin je bila 6.0 – sada je tačan).

### Faza 3: ikonice i ugrađeni prozori

- `Saobracaj\KpServer\KpIkonice.cs`: ikonice **čet** i **zvonce** u bočnom meniju, u redu korisnika (vide se na Dashboard-u i dok je otvorena forma; u skupljenom meniju jedna ispod druge iznad korisnika). Žuti kružić `#f2c200` sa crvenim brojem `#791a28` (99+), bez kružića kad je broj 0; sive ikonice i opis „Server nije dostupan” kad veza ne radi. Napravljene se samo kad je `KpServer:Enabled = true`.
- `Tema\Ikone.cs`: nove linijske ikone `Cet` i `Zvono` (isti stil 24×24); `Tema\Controls\GlavniMeni.cs` (`SideMenu`): događaj `Rasporedjen`, `RezervaKorisnika` (ime korisnika se skraćuje ranije), `VrhKorisnika`, `PrikazujeTekst` – bez promene izgleda kad nema ikonica.
- `Saobracaj.KpKlijent\KpUgradjeniProzor.cs`: WebView2 prozor `/embed/chat` i `/embed/obavestenja` preko jednokratnog koda (`web-session` neposredno pre `Navigate`), jedan prozor po vrsti (ponovni klik ga aktivira), 900×600, promenljive veličine. Folder podataka `%LOCALAPPDATA%\Saobracaj\WebView2`; kolačići se brišu pri svakom otvaranju (ulaz je uvek preko novog koda) i pri odjavi. Navigacija samo na `BaseUrl`, ostalo i `target=_blank` u podrazumevani browser. Poruke stranice: `kp-chat-unread`, `kp-notifications-unread` (kružići), `kp-auth-expired` (nov kod, najviše jednom u 30 s), `kp-ready`; Saobracaj šalje `kp-open-chat` / `kp-open-notification` kad je prozor već otvoren.
- Bez WebView2 Runtime-a: poruka u prozoru i link na Evergreen instalaciju, bez pada; bez servera: „Server nije dostupan.” i dugme „Pokušaj ponovo”.
- `WebView2Loader.dll` (x86 i x64) ide u `runtimes\win-*\native` pored exe-a (stavke biblioteke sa `CopyToOutputDirectory`).
- Stranica četa označava pročitano tek kad ima fokus (`document.hasFocus()`), pa prozor pri aktiviranju i posle učitavanja prebacuje fokus u WebView2.

### Faza 4: SignalR i Windows obaveštenja

- `Microsoft.AspNetCore.SignalR.Client` **10.0.16** (cilj `net462`, radi na 4.8; isti paket i verzija kao u ugovoru). Sve zavisnosti (Microsoft.Extensions.*, System.Net.ServerSentEvents, Microsoft.Bcl.TimeProvider …) RAR kopira iz bin-a biblioteke u bin aplikacije.
- `KpSesija.Dogadjaji.cs`: hub `BaseUrl/hubs/chat?fg=0`, token iz `AccessTokenProvider` (obnova pre isteka), `WithAutomaticReconnect(0, 2, 10, 30 s)`; posle `Reconnected` i posle `StartAsync` ponovo `GET /api/desktop/counts`; `Closed` (i istek tokena) → petlja na 30 s ponovo zove `StartAsync`; `StartAsync` sa 401 → obnova tokena. Ikonice su u boji samo dok je hub povezan.
  - `message`: Windows obaveštenje samo kad `from` ≠ prijavljeni korisnik; naslov „Nova poruka od <displayName>” (`GET /api/chat/users/{u}`, pamti se), ispod prvih 100 znakova; ne prikazuje se dok je prozor četa aktivan.
  - `unread` → kružić četa; `notifications` → kružić zvonceta, a za `added` (nepročitano) Windows obaveštenje sa `added.title` / `added.preview`; Naredba i Turnus ostaju na ekranu dok se ne zatvore (scenarij „Reminder”, dugmad Otvori/Zatvori).
- `KpWindowsObavestenja.cs`: prava Windows 10/11 obaveštenja preko `Microsoft.Toolkit.Uwp.Notifications` 7.1.3 (`ToastNotificationManagerCompat`), ostaju u Centru obaveštenja. Za nepakovanu WinForms aplikaciju biblioteka sama upisuje AUMID i COM aktivator u `HKCU` (bez administratorskih prava, bez prečice u Start meniju); u zaglavlju obaveštenja piše „Saobracaj”.
  - Oznake po ugovoru 4.4: `chat:<pošiljalac malim slovima>` (nova poruka istog pošiljaoca zamenjuje prethodnu) i `obav:<ID>`, grupa `kp`.
  - Klik na obaveštenje otvara ugrađeni prozor: `/embed/chat?chat=<pošiljalac>` ili `/embed/obavestenja?notification=<id>`; ako je prozor već otvoren, šalje `kp-open-chat` / `kp-open-notification`.
  - Pri pokretanju sesije uklanjaju se obaveštenja ranije sesije (drugi korisnik ne vidi tuđa).

### Faza 5: pročitano na drugom uređaju

- Ugovor ponovo pročitan (4.4, dopuna 007): događaj `procitano` `{tag, type, user|id}` stiže posle `unread` / `notifications`, ponavlja se bez štete.
- `KpSesija.Dogadjaji.cs`: `procitano` → `ToastNotificationManagerCompat.History.Remove(tag, "kp")`; bez `tag` oznaka se slaže iz `type` + `user` / `id`. Kružići se ažuriraju iz `unread` / `notifications` koji stižu pre njega.
- Posle ponovnog povezivanja (i svakog `GET /api/desktop/counts`): `chatUnread = 0` → uklanjaju se sva `chat:` obaveštenja, `notificationsUnread = 0` → sva `obav:` (za `procitano` propušten dok veza nije radila).
- `SetActive` se ne poziva (ugovor); pročitano se označava samo kroz ugrađene stranice.
- Log beleži samo oznaku i broj obaveštenja pre i posle uklanjanja.

## Testiranje

Laptop STEFAN-LP, Windows 11, .NET Framework 4.8; lokalni server kPrevozKP (`dotnet run --launch-profile kPrevozApp`, `http://localhost:5000`, baza `Perftech_Beograd`). Saobracaj prijavljen kao `stefan.o`, druga strana `panta` preko mobilnog API-ja servera (umesto ručnog rada u web-u). Lokalno uključenje: `Lozinke.config` pored exe-a u `bin` (van git-a). Lozinke samo u promenljivoj okruženja test procesa, nigde u fajlu.

| Provera | Rezultat | Snimak |
|---|---|---|
| Build Debug\|x86 i Release\|x86 posle svake faze | prolazi, 0 grešaka | – |
| Pokretanje na 4.8 i prijava u Saobracaj | radi | `01_net48_glavni_prozor.png` |
| Prijava na server u pozadini (posle prijave u Saobracaj) | log „Prijava na server: stefan.o”; `kp-token.bin` šifrovan (DPAPI, nema čitljivog teksta) | – |
| Kružići: nova poruka od `panta` | žuti kružić „1” na četu, zvonce bez kružića | `05_kruzic_cet_1.png` |
| Windows obaveštenje za poruku | „Nova poruka od Pantelija Petrović” + početak teksta, u Centru obaveštenja | `04_windows_obavestenje_poruka.png` |
| Klik na obaveštenje | otvara ugrađeni prozor „Čet” sa razgovorom `panta` | `06_klik_na_obavestenje_otvara_cet.png` |
| Ugrađeni čet i obaveštenja (server radi) | jednokratni kod, stranica se učitava prijavljena, bez druge prijave | `08_ugradjeni_cet.png`, `09_ugradjena_obavestenja.png` |
| Pročitano na drugom uređaju (`stefan.o` čita preko mobilnog API-ja) | `procitano` stiglo, log „chat:panta uklonjeno (bilo 1, ostalo 0)”, kružić nestao | `07_procitano_na_drugom_uredjaju_kruzic_0.png` |
| Server ugašen (pre i posle uključenja hub-a) | Saobracaj radi normalno, ikonice sive; klik na čet: „Server nije dostupan.” + „Pokušaj ponovo”; bez pada | `02_ikonice_sive_server_nedostupan.png`, `03_cet_server_nedostupan.png`, `10_server_ugasen_sive_ikonice.png` |
| Server ponovo podignut | veza sa hub-om sama uspostavljena (~35 s), ikonice ponovo u boji | – |
| Zatvaranje glavnog prozora | „Odjava sa servera: 204”, `kp-token.bin` obrisan, ugrađeni prozori zatvoreni | – |
| `KpServer:Enabled=false` | nema ikonica, nema reda u logu, nema tokena, nema veze ka serveru, SignalR DLL se ni ne učitava | `11_iskljuceno_bez_ikonica.png` |
| Windows obaveštenje za novo obaveštenje (zvonce) | **nije provereno uživo** – vidi Otvorena pitanja 1 | – |

Testova koji pokrivaju izmenjeni kod u repou nema (agenti i `Saobracaj.Common` nisu dirani); provera je ručna, iznad.

## Otvorena pitanja

1. **Obaveštenje (zvonce) kao Windows obaveštenje nije provereno uživo.** Za to treba novo obaveštenje u `dbo.Notifikacije` dok je Saobracaj prijavljen, a ova dorada ne upisuje u bazu. Kod je isti put kao za poruku (`obav:<ID>`, klik otvara `/embed/obavestenja?notification=<id>`). Stefane: pošalji jedno `[TEST]` obaveštenje za `stefan.o` dok je Saobracaj otvoren i proveri obaveštenje, klik i uklanjanje kad ga pročitaš na telefonu.
2. **Pročitano u ugrađenom četu samo uz fokus.** Stranica četa označava pročitano tek kad prozor ima fokus (`document.hasFocus()`); dodato je prebacivanje fokusa u WebView2 pri aktiviranju prozora, ali nije ponovo provereno ručnim čitanjem (nisam hteo da otimam fokus sa tvog ekrana).
3. **Klik na obaveštenje kad Saobracaj nije pokrenut** pokreće Saobracaj normalno (forma prijave), bez otvaranja razgovora. Obaveštenja ranije sesije se brišu pri sledećoj prijavi.
4. **Paketi podignuti zbog SignalR-a** (System.Text.Json 6 → 10 i ostali, Faza 2): proverena su pokretanje, prijava i glavni prozor; forme koje koriste ML.NET i druge delove sa tim paketima nisu ručno prolažene. Preporuka: pre isporuke korisnicima otvoriti nekoliko formi koje koriste ML i Identity.
5. **Postojeće ponašanje (nije menjano):** prijava ponekad otvori dva „Glavni meni” prozora (Enter i Click na dugmetu); posle zatvaranja glavnog prozora forma prijave ostaje skrivena i proces radi dalje. Sesija servera je zbog toga vezana za poslednji zatvoreni glavni prozor.
6. **Nenamerna radnja tokom testa:** pri pokušaju automatskog klika na Windows obaveštenje (UI Automation) pretraga je prvo pogodila element sa tekstom „Pantelija” u otvorenom prozoru „KP web – Brave” (web sesija `panta` drugog Code razgovora) i pozvala ga (Invoke) – verovatno samo navigacija na dashboard-u, bez upisa. Posle toga je pretraga ograničena na prozore obaveštenja. Ako je drugi razgovor tada nešto video neobično, to je uzrok.
7. `App.config` već sadrži lozinke u connection string-ovima (postojeće, nije dirano) – nije za ovu doradu, ali vredi ih prebaciti u `Lozinke.config`.
