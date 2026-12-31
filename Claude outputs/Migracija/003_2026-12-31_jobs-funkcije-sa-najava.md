# 003 – JOBS: funkcije sa forme Najave

Datum: 31.12.2026. Status: **plan**, kod nije menjan. Odluke se upisuju u 000.

## Zahtev korisnika

Na JOBS-u (`frmOPJobs`) obezbediti iste funkcije kao na Najavama (dugmad 1–7 na slici), nad JOBS podacima.

## Pregled

| # | Funkcija | Na JOBS-u | Posao |
|---|---|---|---|
| 1 | Dokumenta prijem | postoji („Dokumentacija“) | provera (zadatak 002) |
| 2 | Pošalji email | nema | napraviti |
| 3 | Štampaj izveštaj | nema | napraviti |
| 4 | Excel kašnjenja | nema | napraviti |
| 5 | LOG | postoji za izabrani posao | dopuna: pregled svih |
| 6 | Sve najave | postoji („Svi JOBS“, „Ponisti filtere“) | provera |
| 7 | Filtriraj po platiocu | postoji (Excel filter kolone Platilac) | dugme za jedan klik |

## Izvor podataka (odluke O1–O3)

| Podatak | Izvor na JOBS-u |
|---|---|
| Pošiljalac, Primalac | ne upisuju se za sada, red ostaje prazan |
| Broj voza | trasa posla pravca (`OP_Posao.TrasaID`) |
| Prevozni put | nazivi stanica pravca (od – do) |
| Stvarni prijem | najraniji `ATD` taskova pravca |
| Predaja | najkasniji `ETA` taskova pravca |

## Faza A: male izmene (5, 6, 7)

- **7:** dugme „Filtriraj po platiocu“ za platioca izabranog posla. `JobsRepo.Lista` već prima `platilac`.
- **6:** „Ponisti filtere“ briše i filter iz tačke 7. Razlika: Najave po pravilu prikazuju i predate bez fakture, a JOBS skriva sve predate (JOBS nema polje Faktura).
- **5:** uz LOG posla dodati „poslednjih 100 za sve poslove“ iz `planiranje.OP_JobsLog`.

## Faza B: Excel kašnjenja (4)

- Stara logika: status 3 → vreme od prvog upisa statusa 3 u `NajavaLog`; statusi 2, 4, 5 → vreme od stvarnog prijema. Format dani:sati:minuti.
- JOBS: ista logika nad stvarnim prijemom iz tabele iznad. Za status 3 bez prijema potreban je trenutak promene statusa; proveriti šta `OP_JobsLog` čuva.
- Iste kolone kao stari izveštaj. Nova biblioteka se ne uvodi.

## Faza C: Štampa po pravcu (3)

Zahtev korisnika: štampa mora da radi po pravcu.

JOBS ima jedan ili dva pravca (`BrojPravaca`, `OdPravca`, `DoPravca`):

| | Pravac 1 | Pravac 2 (samo kada postoji Stanica 2) |
|---|---|---|
| Od – do | Stanica 1 → Stanica 2 (bez nje → Stanica 3) | Stanica 2 → Stanica 3 |
| Roba i kola | `NHM1`, `Bruto1`, `BrojKola1`, `Duzina1`, `RIDBroj1` | `NHM2`, `Bruto2`, `BrojKola2`, `Duzina2`, `RIDBroj2` |
| Vremena i voz | `OP_Posao` sa `RBDeonice = 1` i njegovi taskovi | isto za `RBDeonice = 2` |

- Sa dva pravca pre štampe pitati: pravac 1, pravac 2 ili oba (dva dokumenta). Sa jednim pravcem ne pitati.
- Zatim kao sada: prijem ili predaja. Kopije `Najava.rdlc` i `NajavaPrim.rdlc` u `Jobs.rdlc` i `JobsPrim.rdlc`; originali se ne menjaju.
- Sve na dokumentu (stanice, roba, kola, težina, dužina, RID, vremena, broj voza) uzima se samo iz izabranog pravca.
- Prevoznik (O4): „Preuzima od“ samo na prijemu pravca 1, „Predaje operateru“ samo na predaji poslednjeg pravca. Na međustanici polje ostaje prazno.

### Provera štampe po pravcu

- [ ] Posao sa jednim pravcem: nema pitanja o pravcu, podaci su iz kolona `…1`.
- [ ] Posao sa dva pravca i različitom robom: dokument pravca 2 nema nijedan podatak pravca 1.
- [ ] „Oba“ daje dva dokumenta.
- [ ] Pravac bez taskova: prazno vreme uz upozorenje, bez vremena drugog pravca.

## Faza D: Email (2)

- Po pravcu (O5): sa dva pravca bira se pravac 1, 2 ili oba (dva mejla); podaci samo iz izabranog pravca.

- Uzor: `frmSendEmailWithAttacment`. Primalac: e-mail platioca, CC: e-mail operatera kome se predaje, prilozi po izboru.
- Ponuditi priloge iz dokumentacije posla (`OP_JobsDokument`).
- **Greška u starom mejlu:** red „PREVOZNIK“ ispisuje primaoca (`Expr3`). Ne prenositi.
- Upisati slanje u `OP_JobsLog`.

## Pravila

- `dbo` se samo čita. SQL skripte na bazi pokreće korisnik.
- Forma Najave se u ovom zadatku ne menja.
- Build `Debug`, `x86`, u privremeni folder. Commit tek po odobrenju.

## Gotovo kada

- [ ] Za posao prenet iz najave štampa i mejl se slažu sa najavom, osim pošiljaoca, primaoca (prazni) i ispravke prevoznika.
- [ ] Za nov posao bez izvorne najave nijedno obavezno polje nije prazno bez upozorenja.
- [ ] Excel se otvara i kašnjenje se slaže sa ručnim računom za tri posla.
- [ ] Probni mejl ide samo na test adresu.
