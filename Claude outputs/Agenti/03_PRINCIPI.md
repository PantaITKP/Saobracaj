# Principi za pisanje novog agenta

Izvedeno iz TelegramiImport i CimProvera.

## 1. Pre koda: pet pitanja

| Pitanje | Primer odgovora |
|---|---|
| Odakle dolaze podaci? | sanduče, folder, baza |
| Šta je rezultat? | red u tabeli, mail, izveštaj |
| Šta agent **nikad** ne sme? | slanje van firme, brisanje, upis u `dbo` |
| Šta radi kada nije siguran? | status „na pregled“, ne pogađa |
| Kako znamo da je tačno? | poređenje sa ručnim unosom |

Ako na neko nema odgovora, agent još nije spreman za pisanje.

## 2. Pravila koja važe uvek

1. **Jedan prolaz pa izlaz.** Task Scheduler pokreće `--once`; „Do not start a new instance“. Izlazni kod 0 uspeh, 1 greška.
2. **Jedna instanca** preko `SqlDb.TryLockSession` (`sp_getapplock`). Štiti celu mrežu; `Mutex` samo jedan računar.
3. **Izvor se samo čita.** IMAP `ReadOnly`; ništa se ne briše, ne premešta, ne označava.
4. **Ista stavka jednom.** Ključ `Folder + UIDVALIDITY + UID`, pa `Message-ID` (heš za priloge).
5. **Jedna stavka = jedna transakcija.** Greška u jednoj ne zaustavlja ostale i ne vrti se u krug (status greške ili ograničen broj pokušaja).
6. **Sve ili ništa kod nesigurnog.** Bolje „na pregled“ nego pogrešan upis.
7. **Čovek ima prednost.** Ručni unos se ne prepisuje i ne duplira; nepovratne korake radi korisnik.
8. **Probni režim je podrazumevan.** Nov agent kreće sa `DryRun = true`; ako šalje mail, samo na test adresu.
9. **Hitno gašenje.** Fajl ili skripta koja zaustavlja agenta bez builda.
10. **Tajne samo DPAPI**, pod nalogom koji pokreće agent. Nikad u kodu, repozitorijumu, logu ili chatu.
11. **Najmanja prava u bazi.** Poseban servisni nalog, samo tabele koje mu trebaju. Nikad `sa`.
12. **SQL migracije samo dodaju** i mogu se pokrenuti više puta. Ispravke podataka: rezervna kopija → proba sa ROLLBACK → COMMIT.
13. **Trag rada.** Log po danu (bez lozinki i sadržaja dokumenata), red u `dbo.AgentRunLog` po pokretanju.
14. **Neko mora da sazna kada stane.** Upozorenje mailom ili dnevni sažetak, uz ograničenje učestalosti.

## 3. Tehnička ograničenja

- `net462`, ne 4.7+: SQL Server 2008 R2 podržava samo TLS 1.0.
- `PlatformTarget` x86, kao postojeći agenti.
- SQL Express nema SQL Agent; periodične poslove radi agent.
- Na serveru koristiti `.\SQLEXPRESS2008K` (Windows prijava preko IP adrese ne prolazi).
- `.ps1` bez slova sa kvačicama (PowerShell 5.1).
- Novu biblioteku prvo odobriti; licenca mora dozvoliti komercijalnu upotrebu.

## 4. Struktura

```
Saobracaj.Agent.<Naziv>\
  Program.cs        argumenti, zaključavanje, petlja
  Obrada.cs         jedna stavka u jednoj transakciji
  AgentConfig.cs    App.config + DPAPI
  Log.cs
  Mail\ (ili izvor)
  Parsing\          čista logika, bez baze i mreže (zbog testova)
  Data\             sav SQL
  Sql\001_*.sql
  App.config
  README.md         šta radi, instalacija, komande, praćenje
  CLAUDE.md         pravila za Claude Code
  docs\ODLUKE.md    odluke korisnika sa datumom
  IZMENE.md         po verziji
Saobracaj.Agent.<Naziv>.Tests\
```

Server: `\\192.168.1.6\Cloude\Agenti\<Naziv>\`, zadatak `Saobracaj\Agent <Naziv>`.

Posebno jezgro (biblioteka) praviti tek kada istu logiku koriste bar dva programa.

## 5. Redosled rada

1. Popuniti zahtev (`04_SABLON_novi_agent.md`, deo A).
2. Skupiti stvarne primere (20–50) sa očekivanim rezultatom.
3. Parser i testovi nad primerima, bez baze.
4. Upis u test bazu (`Perftech2`), uz `DryRun`.
5. Poređenje sa ručnim unosom; razlike objasniti.
6. Server: servisni nalog, prava, tajne, zadatak.
7. Probni rad nekoliko dana, pa odluka korisnika o produkciji.
8. Svaka greška dobija test pre ispravke.

## 6. Dokumenti i čemu služe

| Fajl | Sadrži | Kada se menja |
|---|---|---|
| `README.md` | kako radi i kako se instalira | kada se promeni ponašanje |
| `CLAUDE.md` | pravila i granice za Claude Code | posle svake verzije |
| `docs\ODLUKE.md` | šta je korisnik odlučio i kada | kod svake odluke |
| `IZMENE.md` | šta je urađeno po verziji | svaka verzija |
| `PROMPT_v<n>.md` | zadatak za jednu verziju | nov za svaku |

**Preporuka:** koreni `CLAUDE.md` je sada ceo o CimProvera, pa ga Claude čita i kada radi na drugom agentu. U koren ostaviti samo zajednička pravila, a deo o CimProvera premestiti u njegov folder.
