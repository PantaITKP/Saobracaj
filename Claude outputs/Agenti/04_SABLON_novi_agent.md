# Šablon za novi agent

Zameniti sve u `<...>`.

---

## A. Prvi zahtev za Claude Code (`PROMPT_<Naziv>_v1.md`)

```markdown
# Novi agent: Saobracaj.Agent.<Naziv>

## Cilj
<jedna do dve rečenice: koji ručni posao zamenjuje i ko koristi rezultat>

## Ulaz
- Izvor: <sanduče / folder / tabela>
- Primeri: <folder sa stvarnim primerima>
- Učestalost: <svaka 2 min / dnevno>

## Izlaz
| Slučaj | Šta agent radi |
|---|---|
| <slučaj 1> | <upis u tabelu ...> |
| <slučaj 2> | <samo arhiva> |
| nije sigurno | status NeedsReview, bez upisa |

## Granice (nikad)
- <npr. ne šalje mail van kprevoz.co.rs>
- <npr. ne menja ručno unete redove>
- Ništa ne briše iz izvora.

## Baza
- Čita: <tabele>
- Piše: <tabele>
- Nove tabele/kolone: <spisak ili „predloži“>

## Merilo uspeha
<npr. svi primeri daju isti rezultat kao ručni unos; 0 pogrešnih upisa>

## Način rada
- Pročitaj `Saobracaj.Agent.TelegramiImport` kao uzor i principe iz `03_PRINCIPI.md`.
- Prvo napiši plan i pitanja; kod tek posle odgovora.
- Ništa ne postavljaj na server i ne radi push bez dozvole.
```

---

## B. `Saobracaj.Agent.<Naziv>\CLAUDE.md`

```markdown
# CLAUDE.md – agent <Naziv>
Jezik: srpski, latinica. Kratko i konkretno.

## Sistem
- Projekti: Saobracaj.Agent.<Naziv>, .Tests; deljeno: Saobracaj.Common
- Server: \\192.168.1.6\Cloude\Agenti\<Naziv>\, zadatak Saobracaj\Agent <Naziv>
- Baza: test Perftech2, produkcija Perftech_Beograd

## Pravila posla
- <pravilo> (odluka <datum>)

## Bezbednosne granice (bez izuzetka)
1. Izvor se samo čita.
2. Upis samo u: <tabele>.
3. Tajne samo DPAPI.
4. Podrazumevano DryRun / Test.
5. Ručno unete podatke ne dirati.
6. Skripte nad podacima: kopija → proba → COMMIT; pokreće ih korisnik.

## Build i testovi
dotnet build Saobracaj.Agent.<Naziv> -c Release
dotnet test Saobracaj.Agent.<Naziv>.Tests

## Poznate zamke
- net462 (TLS 1.0 na SQL 2008 R2)

## Istorija verzija
| Verzija | Datum na serveru | Glavno |
|---|---|---|
```

---

## C. `README.md`

```markdown
# Saobracaj.Agent.<Naziv>
<šta radi, u dve rečenice>

## Šta radi
| Ulaz | Akcija |

## Build
## Baza (jednom, pre prvog pokretanja)
## Instalacija na serveru
## Lozinke
## Prvo puštanje (DryRun)
## Komande
| Argument | Značenje |
## Praćenje
SELECT TOP 20 * FROM dbo.AgentRunLog WHERE Agent = N'<Naziv>' ORDER BY ID DESC;
## Hitno gašenje
```

---

## D. Provera pre puštanja

- [ ] Drugo pokretanje nad istim ulazom ne pravi nove redove
- [ ] Greška u jednoj stavci ne zaustavlja ostale
- [ ] `--dry-run` ne ostavlja trag u poslovnim tabelama
- [ ] Nema lozinke u repozitorijumu ni u logu
- [ ] Servisni nalog ima samo potrebna prava
- [ ] Upozorenje stiže kada agent ne može da radi
- [ ] Hitno gašenje isprobano
- [ ] README i CLAUDE.md dopunjeni
