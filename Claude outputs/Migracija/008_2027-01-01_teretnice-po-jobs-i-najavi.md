# 008: Teretnice po broju JOBS-a i po broju najave

Datum: 01.01.2027. Zahtev korisnika: prelazi se na teretnice vezane za broj JOBS-a, a stare moraju da se pozovu po broju najave.

## Stanje (baza, 01.01.2027)

- Veza je `dbo.TeretnicaStavke.IDNajave`. U nju sada ide i broj najave i broj JOBS-a (od 270001; najveća najava 261901).
- Stare: 24.806 teretnica sa postojećom najavom; 29 teretnica pokazuje na najavu koje više nema.
- 641 teretnica ima stavke sa više brojeva.
- `frmTeretnicePregled` učitava samo 3000 najnovijih i nema polje za traženje po broju.
- `frmOPJobs` nema dugme „Teretnica“ (deo zadatka 9).
- JOBS prenet iz najave ima `IzvornaNajavaID`, a teretnice su mu ostale pod brojem najave (sada 4).

## Pravilo

Stari `IDNajave` se **ne prepisuje**. Broj se traži u oba smera:

| Uneto | Traži se `IDNajave` |
|---|---|
| broj najave | ta najava + JOBS poslovi sa `IzvornaNajavaID` = taj broj |
| broj JOBS-a | taj JOBS + njegova `IzvornaNajavaID` |

## Šta uraditi

1. `frmTeretnicePregled`: polje „Broj najave / JOBS“ i dugme „Traži“. Traži po **celoj** tabeli, ne samo po 3000 najnovijih. Prazno polje = kao sada.

```sql
WHERE EXISTS (SELECT 1 FROM dbo.TeretnicaStavke s
              WHERE s.BrojTeretnice = d1.ID
                AND (s.IDNajave = @br
                     OR s.IDNajave IN (SELECT j.ID FROM planiranje.OP_Jobs j WHERE j.IzvornaNajavaID = @br)
                     OR s.IDNajave IN (SELECT j.IzvornaNajavaID FROM planiranje.OP_Jobs j WHERE j.ID = @br)))
```

2. Kolonu „Najave“ preimenovati u „Najava / JOBS“.
3. `frmOPJobs`: dugme „Teretnica“ prikazuje teretnice posla po istom pravilu; iz liste se otvara ili pravi nova (nova nosi broj JOBS-a).
4. `planiranje.OP_vTeretnicaNajava` (skripta, pušta korisnik): JOBS bez svoje teretnice dobija zbir teretnica izvorne najave. Inače planiranje ne vidi mase prenetih poslova.
5. Štampa: proveriti staru teretnicu, JOBS teretnicu i teretnicu sa više brojeva (među njima i mešovitu, najava + JOBS).

## Poziv teretnice sa JOBS-a i sa CIM teretnice

- `frmOPJobs`, dugme „Teretnica“: jedna teretnica se otvara odmah (`frmTmpJobs.OtvoriTeretnicuNajave(id)`, tj. `frmTeretnica`), više njih daje listu (broj teretnice, voz, relacija, datum, iz kog broja). Bez teretnice: poruka i ponuda za novu.
- `frmTmpTeretnica`, dugme „Otvori teretnicu N“: vidljivo kada tmp teretnica ima `TeretnicaID`. Sada se prava teretnica otvara samo kroz pitanje iza „Prebaci u teretnicu“.
- Isto na `frmTmpTeretnica`: „Otvori JOBS“ kada posao ima `OpJobsID`.
- Na `frmTmpJobs` dugme „Otvori teretnicu N“ već postoji; ostaje.

## Gotovo kada

- Po broju najave nalazi se i teretnica starija od poslednjih 3000.
- Po broju JOBS-a prenetog iz najave vide se stare teretnice.
- Nijedan postojeći `IDNajave` nije promenjen.

## Urađeno (01.01.2027, necommitovano)

- `Planiranje/Podaci/TeretniceJobsRepo.cs`: pravilo u oba smera (`BrojeviZa`, `UslovTeretnice`), lista teretnica za JOBS, nova teretnica za JOBS (zaglavlje kroz `dbo.InsertTeretnica`: stanica 1 → 3, vreme ETD, Carinska = 1 kao kod „Prebaci u teretnicu“).
- `frmTeretnicePregled`: kartica „Teretnice po broju“ (polje + „Traži“, Enter). Sa brojem: cela tabela bez TOP, važi i za Prijemne/Prevozne/Komercijalne/Predajne. Pet istih upita spojeno u `Prikazi`. Kolona „Najava / JOBS“.
- `frmOPJobs`: dugme „Teretnica“ i „Teretnica…“ u meniju tabele (`frmOPJobs.Teretnice.cs`). Nova teretnica se otvara sa brojem JOBS-a u polju „Broj najave“.
- `frmTmpTeretnica`: „Otvori teretnicu N“ i „Otvori JOBS N“, vidljivi samo kada veza postoji.
- Štampa (`StampaTeretnice`): mešovita teretnica je ranije išla samo kroz `OP_SelectTeretnicaJobs`, pa bi stavke najave ispale. Sada se spajaju obe procedure. RB u dbo nije jedinstven (166 parova), pa je ključ RB + broj + kola.
- `SQL/OP_091_TeretnicaNajavaJobs.sql`: `OP_vTeretnicaNajava` dobija redove za JOBS bez svoje teretnice. Puštena 01.01.2027. na Perftech_Test i Perftech_Beograd bez greške (logovi `OP_091_TeretnicaNajavaJobs.<baza>.log`); na radnoj JOBS 270001 = 1123,02 t / 56 kola, 270003 = 1070,12 t / 54 kola.

Provera na Perftech_Beograd (samo čitanje): najava 771 → teretnice 814 i 813 (granica 3000 je ID 22999), 237 ms. JOBS 270003 → teretnice 26088 i 26087 najave 261862, isto i obrnuto. Pogled kao SELECT: 270001 = 1123,02 t / 56 kola, 270003 = 1070,12 t / 54 kola. Mešovitih teretnica na bazi još nema, pa štampa mešovite nije proverena na podacima.
