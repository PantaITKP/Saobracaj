# 002 – JOBS: dokumenta i prevoznici

Datum: 31.12.2026

## Zahtev korisnika

Dva dijaloga sa forme Najave („Dokumenta prijem“ i „Prevoznici“) treba napraviti na formi JOBS.

## Stanje (provereno čitanjem koda i baze)

„Forma JOBS“ je `frmOPJobs` (dugme JOBS u Transport / Planiranje).

| Dijalog | Na JOBS-u | Posao |
|---|---|---|
| Dokumenta | **postoji**: dugme „Dokumentacija“, `frmOPJobsDokumenta`, `JobsDokumentaRepo`, tabela `planiranje.OP_JobsDokument` (OP_046, ima je u bazi) | samo provera |
| Prevoznici | ne postoji (ima samo polja „Preuzima od“ i „Predaje operateru“) | napraviti |

## Zadatak 1: Dokumenta – samo provera

Ne pisati novi dijalog. Proveriti u aplikaciji:

- [ ] Dodavanje za svaku vrstu (Tovarni list, CIM, CIT 23, Račun, Prijemna teretnica, Ostalo); fajl stiže u `\\192.168.1.6\Saobracaj\JOBS\<posao>\<vrsta>`.
- [ ] Otvaranje i brisanje.
- [ ] Posao prenet iz najave vidi dokumenta izvorne najave, bez mogućnosti izmene.

Ako nešto ne radi, prvo javiti korisniku šta, pa tek onda menjati.

## Zadatak 2: Prevoznici – otpada

Odluka korisnika (O6): prevoznici se ne dodaju na JOBS. `OP_089` i novi dijalog se ne prave.

## Pravila

- `dbo` tabele se iz JOBS-a samo čitaju.
- SQL skriptu na bazi pokreće korisnik.
- Build: `Debug`, `x86`, u privremeni folder. Bez commita dok korisnik ne odobri.
- Stare dijaloge na Najavama menja zadatak 7 (fajl 000).
