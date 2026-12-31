# 006: Kartice na modulu „Priprema“

Datum: 31.12.2026. Zahtev korisnika: „Dodaj u Pripremu Kartice“.

## Šta treba

Kada je izabran modul „Priprema“, na početnom ekranu prikazati kartice, isto kao na „Transport“ (`MainP.Kartice.cs`, `KarticaStanja`, `KarticeRepo`).

| Kartica | Klik otvara | Broj A | Broj B |
|---|---|---|---|
| CIM poslovi | `frmTmpJobs` | za prebacivanje | sa greškom (`ImaGreske = 1`) |
| CIM teretnice | `frmTmpTeretnica` | za prebacivanje | upisane danas |
| CIM NT | `frmTmpNT` | pošiljke sa razlikama | pošiljke primljene danas |

Sadržaj brojeva je predlog; korisnik ga može promeniti.

## Pravila

- „Za prebacivanje“ posao: nema `NajavaID1`, `NajavaID2` (ni `OpJobsID` kada kolona postoji) i nije pripojen drugom poslu (`PripojenPoslu`).
- „Za prebacivanje“ teretnica: nema `TeretnicaID` i nije zamenjena.
- Brojevi moraju da se slažu sa brojem redova na formi kada se otvori sa istim filterom. Za NT uzeti isto pravilo za „razliku“ koje koristi `frmTmpNT`.
- Klik na broj otvara formu sa tim filterom.
- Kartica se otvara samo ako korisnik ima pravo na formu, kao na Transportu.
- Osvežavanje kao na Transportu (60 s, samo dok se kartice vide). Samo čitanje.
- Kartice na „Transport“ ostaju kakve su.

## Gotovo kada

- Na „Priprema“ se vide tri kartice, na „Transport“ četiri kao pre.
- Brojevi se slažu sa formama.
