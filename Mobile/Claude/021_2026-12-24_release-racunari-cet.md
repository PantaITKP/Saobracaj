# 021 – Saobracaj Release na više računara sa četom (server na KPSRV-NOVI)

Datum: 24.12.2026.
Status: **urađeno 24.12.2026.** (tačke 1–4). Release i kopiranje na računare radi Stefan.
Repo: Saobracaj, glavni folder `C:\Users\Stefan\source\repos\Saobracaj`, grana `master`.

> **Jezik:** srpski (latinica).

---

## Početak u novom razgovoru

Ako je razgovor nov, pročitaj odeljak „Početak u novom razgovoru” u `Mobile/Claude/017_…md`: glavni folder, `git pull --ff-only`, samo Debug, Release se ne gradi bez potrebe, Stefanov pokrenut Saobracaj se ne dira. Pročitaj i `Mobile/README.md` i `Mobile/Claude/007_…md` (čet, zvonce, desktop prijava, toast). `CLAUDE.md` u korenu je za agenta CimProvera.

**Saobracaj je jedan projekat (Stefan, 24.12.2026).** Sve radiš **direktno na grani `master`** u `C:\Users\Stefan\source\repos\Saobracaj`. **Ne pravi kopije projekta**, nove worktree-e (`git worktree add`), privremene foldere sa kodom ni nove grane, i ne koristi pomoćne agente sa izolacijom u worktree-u. Postojeće foldere `Saobracaj_wt_*`, `Saobracaj_mobile` i `.claude\worktrees\*` ne diraj i ne radi u njima.

## Odluka (Stefan, 24.12.2026)

- Stefan postavlja **Release Saobracaj na nekoliko računara** u firmi i na njima treba da radi **čet**.
- Server novog sistema radi na **KPSRV-NOVI**, `http://192.168.1.6:5000` (kPrevozKP 021). Čet iz Saobracaja je otvoren **za sve korisnike**.
- **Sve ostalo** (novi tok turnusa, zahtevi, odluke, obaveštenja zaposlenima) **ostaje samo za test naloge 298 i 131.** Na tim računarima zato važi `KpServer:TestSamoZaposleni = 298,131`, a za sve ostale zaposlene Saobracaj radi starim putem.

## Prompt / zahtev (za Claude Code)

1. **Analiza (zapiši u 021):** šta se tačno menja na računaru kad je `KpServer:Enabled = true`, a `TestSamoZaposleni = 298,131`:
   - kartice i dugmad (čet, zvonce, objava turnusa, zahtevi, odobravanje);
   - šta korisnik vidi i šta se upisuje u bazu za zaposlene van spiska.

   Potvrdi da za zaposlene van spiska ništa od novog toka ne upisuje i ne šalje. Ako nešto upisuje, ispravi ili zapiši.
2. **Desktop prijava u čet:** proveri kako Saobracaj prijavljuje korisnika na server (nalog kojim je ušao u Saobracaj, DPAPI, jednokratni SSO).
   - Šta se dešava kad korisnik nema `DeSifra` u `Korisnici`?
   - Šta kad server ne radi? Saobracaj mora da radi normalno, samo bez četa, uz kratku poruku i bez grešaka koje blokiraju rad.
3. **Paket za Release računare:**
   - **Šablon** `Mobile/Lozinke.config.release-primer` (bez lozinki), sa ključevima `KpServer:Enabled = true`, `KpServer:BaseUrl = http://192.168.1.6:5000` i `KpServer:TestSamoZaposleni = 298,131`, uz kratko objašnjenje;
   - **Uputstvo za Stefana** u 021 i u `Mobile/README.md`: kako se Release kopira na računar, gde ide `Lozinke.config` i koja 3 ključa se dodaju u postojeći fajl, šta treba od prerequisites (WebView2 runtime, .NET 4.8) i kako se proverava da čet radi;
   - **Release build** iz `master`-a: samo ako ga Stefan traži, ili ako postoji ustaljen postupak objave u repou (npr. folder `09_Izdanja` na `\\192.168.1.6\Cloude`). Ne prepisuj Stefanov `bin\x86\Release` dok je Saobracaj pokrenut.
4. **Provera, kad kPrevozKP 021 servis radi na KPSRV:** Debug Saobracaj sa `BaseUrl = http://192.168.1.6:5000`:
   - prijava kao `panta`, pa kao jedan korisnik koji **nije** test nalog (Stefan ti daje nalog ili lozinku u poruci; ne zapisuj je);
   - poruka između njih u oba smera, zvonce se otvara;
   - za zaposlenog van spiska nema novih obaveštenja.

   Slike samo u tvom prozoru.
5. Popuni „Izmene”, „Testiranje” i „Uputstvo” i promeni Status. Commit `[mobile] 021: …`, `git pull --ff-only`, push bez `--force`.

Server na KPSRV i laptopu ne pokreći i ne gasi: to je kPrevozKP. Bez izmena baze.

---

## Izmene

### 1. Analiza: `KpServer:Enabled = true` i `TestSamoZaposleni = 298,131`

**Zaključak: za zaposlene van spiska novi tok ništa ne upisuje i ne šalje.** Svaki upis novog toka u Saobracaju prolazi kroz `MobilniTurnus.ProveriDozvoljen` ili `Dozvoljen` pre poziva baze. Kod za ovo nije menjan.

| Mesto | Šta korisnik vidi | Upis za zaposlenog van spiska |
|---|---|---|
| Bočni meni | ikonice **čet** i **zvonce** (novo za sve) | Saobracaj ne upisuje; poruke i „Potvrđujem” upisuje server |
| Windows obaveštenja | nova poruka u četu; novo obaveštenje iz `dbo.Notifikacije` za prijavljenog korisnika | nema upisa |
| Turnusi → Generisanje | „Mesec za objavu”, stanje objave, „Objavi zaposlenima…” | ne može: u dijalogu piše „test režim: nije test nalog, preskače se”, red ne može da se štiklira, a `Objavi` još jednom proverava u transakciji |
| Planiranje → „Zahtevi zaposlenih” | nova stavka; forma traži pravo pristupa | ne može: `OdluciTurnusProcedurom` odbija pre poziva procedure („Test režim … nije dozvoljen”). Server i ne pravi takve zahteve van spiska |
| Mobilni obrada (slobodni dani / GO), Odobri i Odbij | isto kao ranije | **stari put**: `UpdateEvidencijaZahteva` menja samo Napomenu, Odobrio i Status; ne šalje obaveštenje i ne dira turnus (procedura pročitana u bazi, na tabelama nema trigera) |
| Isto, za 298 i 131 | nove potvrde i poruke | novi put: `OP_OdluciZahtevOdsustva`, obaveštenje sa „[TEST]” |

- Presudan je **zaposleni na koga se zahtev odnosi**, a ne ko je prijavljen: kada 131 odlučuje o nekome van spiska, ide stari put.
- **Ne zavisi od ovih ključeva**: vrste turnusa, parovi i potvrda radnog dana (017), i zaključani dani (015). To radi isto i sa `Enabled = false`.
- Obaveštenja koja Saobracaj i danas upisuje starim putem (`InsertObavestenje`, npr. saopštenja) ostaju ista. Novo je samo što ih primalac vidi i na zvoncetu. Za korisnike van spiska zvonce nije u realnom vremenu: broj se osvežava pri prijavi i otvaranju (kPrevozKP 021, otvoreno pitanje 5). Čet jeste.
- **Ako se `TestSamoZaposleni` izostavi, novi tok važi za sve.** Prazna vrednost znači isto. Vrednost bez ijednog ispravnog broja znači „nikome”.

### 2. Prijava u čet

Posle uspešne prijave u Saobracaj, isto ime i lozinka idu serveru **u pozadini** (`/api/desktop/auth/login`). Lozinka ostaje samo u memoriji, a token za obnovu se čuva šifrovan (DPAPI) u `%LOCALAPPDATA%\Saobracaj\kp-token.bin` i briše pri zatvaranju. Čet i zvonce se otvaraju jednokratnim kodom (60 s), bez druge prijave.

| Situacija | Ponašanje |
|---|---|
| Server ne radi | Saobracaj radi normalno, ikonice su sive, novi pokušaj na 30 s, bez iskačućih poruka. Klik na čet: „Server nije dostupan. Saobracaj radi normalno, samo bez četa i obaveštenja.” i „Pokušaj ponovo” |
| Korisnik bez `DeSifra` | Server odbija nalog, Saobracaj radi normalno. **Ispravljeno:** ranije je klik na čet razlog prepisao sa „Server nije dostupan” i nudio „Pokušaj ponovo”; sada piše „Čet i obaveštenja nisu dostupni za ovaj nalog…” sa razlogom, bez dugmeta |
| Nema WebView2 | poruka u prozoru četa sa linkom za instalaciju; ostalo radi |

- U `Korisnici` (24.12.2026) od 183 naloga dva nemaju `DeSifra`: **`goran.s`** i **`Korisnik`**. Oni neće imati čet dok se ne povežu sa zaposlenim.
- Ugovor za takav nalog predviđa 403, ali po kodu servera (`User.EmployeeId` je obavezan, pa je veza sa `Delavci` INNER JOIN) verovatno stiže 401 „Pogrešno korisničko ime ili lozinka”. Zato Saobracaj za 401 prikazuje svoj tekst. Na pravom serveru još nije provereno.
- Posle ispravke naloga korisnik mora ponovo da pokrene Saobracaj.

Izmenjeni fajlovi: `Saobracaj.KpKlijent\KpSesija.cs`, `Saobracaj.KpKlijent\KpUgradjeniProzor.cs`.

### 3. Paket

- Nov šablon `Mobile/Lozinke.config.release-primer` (bez lozinki).
- `Mobile/README.md`: ključ `KpServer:BaseUrl` i odeljak „Release računari sa četom”.
- **Release nije građen.** Folder `\\192.168.1.6\Cloude\09_Izdanja` postoji, ali je prazan (samo `_README.md`), pa ustaljenog postupka objave nema.

## Testiranje

24.12.2026, laptop, Debug x86, nalog `stefan.o`. Slike: `021_screens`.

| Provera | Rezultat |
|---|---|
| Build Debug x86 | prošao, bez grešaka |
| Server ne radi (`localhost:5000` ugašen) | prošlo: glavni meni za 0,9 s, poruka i „Pokušaj ponovo”, aplikacija odgovara (`01_server_ne_radi.png`) |
| Server odbija nalog (lokalni lažni odgovor 401) | prošlo: glavni meni za 0,8 s, razlog bez dugmeta, aplikacija odgovara (`02_nalog_odbijen.png`) |
| Tabela iz tačke 1 | pregled koda i procedure `UpdateEvidencijaZahteva`; dugmad nisu probana na pravim zaposlenima |
| Računar bez WebView2 | nije probano |

### Tačka 4: čet preko `http://192.168.1.6:5000` (24.12.2026, 11:51–11:53)

Debug Saobracaj, prijavljen kao `panta`, pa kao `a.petar` (72, nije test nalog). Druga strana je u oba slučaja bila prijavljena preko istog API-ja (desktop prijava), jer dva Saobracaja pod istim Windows nalogom dele token i kolačiće.

| Provera | `panta` | `a.petar` |
|---|---|---|
| Prijava i veza sa serverom | prošlo | prošlo |
| Poruka dok je čet zatvoren | Windows obaveštenje | Windows obaveštenje i broj 1 na ikonici |
| Ista poruka vidi se u prozoru četa | prošlo | prošlo (`03_cet_kpsrv_a.petar.png`) |
| Slanje iz prozora, druga strana prima | prošlo | prošlo |
| Poruka uživo u otvorenom razgovoru | prošlo, bez obaveštenja | prošlo, bez obaveštenja |
| Zvonce | nije otvarano (ima 7 nepročitanih, označila bi se kao viđena) | otvara se, „Nema obaveštenja.” (`04_zvonce_a.petar.png`) |
| Odjava pri zatvaranju | 204 | 204 |

- **Za zaposlenog van spiska nema novih obaveštenja:** `dbo.Notifikacije` za 72 ima 0 redova pre i posle, a poslednji ID u tabeli je ostao 138.
- **Upis u bazu:** 11 poruka u `planiranje.Mobile_ChatPoruke` (ID 42–52, počinju sa „[TEST] 021”), sve između `panta` i `a.petar`, i redovi prijave u `Mobile_RefreshTokeni`. Poruka 51 je kod `a.petar` ostala nepročitana.
- Ako poruka stigne dok se prozor četa još učitava (oko jedne sekunde), nema Windows obaveštenja, ali se poruka vidi u listi. Nije menjano.
- **Nije probano:** dva računara istovremeno, računar bez WebView2 i nalog bez `DeSifra` na pravom serveru.
- `Lozinke.config` u Debug-u je vraćen na `localhost`.

## Uputstvo za Stefana

**Pre kopiranja**
1. Servis na KPSRV-NOVI radi: `http://192.168.1.6:5000/api/ping` se otvara **sa tog računara**. Ako radi samo na nekima, proveri firewall pravilo na serveru (pušta lokalnu mrežu i VPN).
2. Zatvori svoj Saobracaj, povuci `master` i izgradi **Release | x86**. Release od 24.12. u 10:31 nema ispravku poruka iz ove dorade.

**Na svakom računaru**
1. Potrebno je:
   - **.NET Framework 4.8** (Windows 11 i Windows 10 od verzije 1903 ga već imaju);
   - **Microsoft Edge WebView2 Runtime** (Windows 11 ga ima; inače „Evergreen Bootstrapper” sa https://developer.microsoft.com/microsoft-edge/webview2/).
2. Zatvori Saobracaj i sačuvaj kopiju postojećeg foldera.
3. Kopiraj **ceo** sadržaj `Saobracaj\bin\x86\Release`, sa podfolderima (`runtimes` treba za čet) i `Saobracaj.exe.config`, ali **bez `Lozinke.config`**. Tvoj pokazuje na `localhost`, a na računaru bi prepisao postojeći:

   `robocopy "<Release folder>" "<folder na računaru>" /E /XF Lozinke.config`
4. `Lozinke.config` stoji pored `Saobracaj.exe`. Ako postoji, dodaj ova tri reda unutar `<appSettings>`; ako ne postoji, kopiraj `Mobile\Lozinke.config.release-primer` pod tim imenom:

   ```xml
   <add key="KpServer:Enabled" value="true" />
   <add key="KpServer:BaseUrl" value="http://192.168.1.6:5000" />
   <add key="KpServer:TestSamoZaposleni" value="298,131" />
   ```
   **Treći red ne izostavljaj**: bez njega novi tok turnusa važi za sve zaposlene.
5. I na svom laptopu, u Release `Lozinke.config`, promeni `BaseUrl` sa `localhost` na `http://192.168.1.6:5000`.

**Provera da čet radi**
1. Prijavi se u Saobracaj. Za nekoliko sekundi ikonice čet i zvonce dole levo više nisu sive.
2. Otvori čet, pošalji poruku kolegi na drugom računaru i neka ti odgovori. Kada prozor četa nije otvoren, stiže Windows obaveštenje.
3. Na Turnusima, „Objavi zaposlenima…” mora da piše „TEST REŽIM: dozvoljeni su samo zaposleni 298, 131”. Zatvori sa „Odustani”.

**Ako ne radi:** zadrži miša na sivoj ikonici (piše razlog) ili pogledaj `%LOCALAPPDATA%\Saobracaj\Logs\KpServer-<datum>.log`.
Čet se isključuje sa `KpServer:Enabled` = `false` i ponovnim pokretanjem.
