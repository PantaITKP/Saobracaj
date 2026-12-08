# Agent CimProvera

**Posao:** čita sanduče `agenti@kprevoz.co.rs`, proverava tovarne listove CIM/CUV (i domaći K501), šalje izveštaj o greškama i otvara poslove i teretnice u privremenim tabelama `planiranje.tmp*`. Verzija u kodu: 3.3.6.

## Tok jednog prolaza

1. Proveri prekidač (fajl `SLANJE_ZAUSTAVLJENO`, režim Test/Live). Ako blokira, ništa se ne čita, ne šalje i ne upisuje.
2. Učita stanje i pravila (`cim_validation_rules.json`).
3. Čita INBOX i Sent. Teški mailovi (mnogo skenova) idu na kraj reda.
4. Za svaku poruku: arhivira `.eml` → raspakuje priloge → razvrsta stranu po stranu → čita (tekst PDF-a, Excel, Word, Tesseract OCR, opciono Claude API) → proverava pravila.
5. Priprema odgovor i PRIMER ispravnog lista.
6. Upisuje posao, teretnicu i događaje u `planiranje.tmp*`; spaja dolazak i odlazak istih kola.
7. Piše analizu po mailu (`Analiza\<datum>\`) i jednom dnevno šalje sažetak.

Posle 3 neuspela pokušaja poruka ide na ručnu proveru i šalje se interno obaveštenje. Ako proces padne na nekom prilogu, sledeći pokušaj preskače taj prilog.

## Čovek u toku rada

- Korisnik pregleda poslove na formi frmTmpJobs.
- Prebacivanje u najavu radi **samo korisnik**, dugmetom. Agent nikad ne piše u `dbo.Najava`.
- Ručno izmenjena polja agent ne prepisuje.
- Nesiguran nalaz ide kao INTERNO, ne kao greška pošiljaocu.

## Gde je šta

| Deo | Fajlovi |
|---|---|
| Ljuska (exe) | `Program.cs`, `AgentRad.cs`, `RedPoruka.cs`, `Mail\Sanduce.cs`, `*.ps1` |
| Tok obrade | Jezgro: `ObradaPoruke.cs`, `Obrada.cs` |
| Čitanje | Jezgro: `Citanje\`, `Prilozi\` |
| Pravila | Jezgro: `Pravila\` (`Motor`, `Provere`, JSON) |
| Upis | Jezgro: `Baza\` (`UpisUBazu`, `UpisVoza`, `PosaoIzDokumenata`, `ParoviPoslova`) |
| Slanje i zaštita | Jezgro: `Mail\Prekidac.cs`, `Slanje.cs` |
| Dokumentacija | `..\CLAUDE.md`, `IZMENE.md`, `docs\ODLUKE.md`, `docs\UPUTSTVO_Ukljucivanje_3.2.md` |

## Skripte

| Skripta | Čemu služi |
|---|---|
| `Instaliraj.ps1` | servisni nalog, prava, tajne, zadatak na serveru |
| `Ukljuci-TestRezim.ps1` / `Iskljuci-Hitno.ps1` | uključivanje i hitno gašenje |
| `Azuriraj-Agenta.ps1` | nova verzija, uz rezervnu kopiju (`-Suvo`, `-Vrati`) |
| `Proveri-Testove.ps1`, `Proveri-ZlatniSkup.ps1` | uslov za postavljanje |
| `Proveri-Sanduce.ps1`, `Proveri-MrezuApi.ps1` | provere pre uključivanja |

## Na šta paziti

- Radi u režimu **Test**. Prelazak na Live je odluka korisnika.
- `CitanjeApi` je u `App.config` iz repozitorijuma isključen. Po `CLAUDE.md` skenirane strane idu na API, pa je na serveru verovatno uključen. Tada delovi dokumenata izlaze iz firme. Zaglavlje `Instaliraj.ps1` i dalje piše da ništa ne izlazi.
- Starije stavke u `ODLUKE.md` su zamenjene novijim (na primer „nikad push“ i „bez API-ja“). Važi poslednja odluka.
- `CLAUDE.md` navodi putanje sa računara korisnika Stefan. Zlatni skup i registar grešaka su tamo, nisu u repozitorijumu.
- Po `IZMENE.md` ostaje za 3.3.7: posao iz najave, x64 build i još nekoliko stavki.
