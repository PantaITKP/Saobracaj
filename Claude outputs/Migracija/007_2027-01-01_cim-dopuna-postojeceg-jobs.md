# 007: CIM → dopuna postojećeg JOBS-a umesto novog

Datum: 01.01.2027. Zahtev korisnika. Dopunjuje zadatak `005`.

## Problem

Čitanje CIM-a nekada napravi nov posao, a treba da dopuni postojeći JOBS. Sada `CimUJobsRepo.Predlog` dopunjuje JOBS samo kada isti CIM posao već ima `OpJobsID`. Svaki drugi CIM posao pravi nov JOBS.

## Šta treba

Kod „Prebaci u JOBS“ i „Prebaci u teretnicu“, pre upisa, kada CIM posao nema `OpJobsID`:

1. Potražiti postojeće JOBS poslove koji liče na CIM posao.
2. Pitati: **„Da li želite da dopunite postojeći JOBS?“** Izbor: dopuni izabrani / napravi nov / odustani.
3. Dozvoliti i ručni unos broja JOBS-a, kada predlog nije dobar ili ga nema.
4. Kod dopune korisnik **štiklira Pravac 1 ili Pravac 2**, na koji se upisuju podaci. Ako CIM posao ima dve grupe, pravac se bira za svaku, i ne mogu obe na isti.
5. Pre upisa prikazati po polju: sada u JOBS-u → novo iz CIM-a.

## Predlog kandidata (korisnik može da promeni)

Aktivni JOBS (nije predat ni otkazan), poređano po jačini:

| Znak | Jačina |
|---|---|
| isti brojevi kola (teretnica CIM posla i teretnica JOBS-a) | jak |
| ista referenca / ključ pošiljke | jak |
| iste stanice, i u obrnutom smeru (povratak) | srednji |
| isti platilac, blizak ETD (± 7 dana) | slab |

Uz svakog kandidata prikazati broj, platioca, relaciju, ETD, kola i bruto po pravcu, i zašto je predložen.

## Upis na izabrani pravac

- Polja pravca: NHM, bruto, broj kola, serija kola, dužina, neto, RID broj, OM broj.
- Neprazna vrednost iz CIM-a zamenjuje postojeću, posle prikaza iz tačke 5. Prazna iz CIM-a ne briše ništa.
- Drugi pravac se ne menja. Zaglavlje (platilac, stanice, ETD) popunjava se samo gde je prazno.
- Ako JOBS ima jedan pravac, a bira se Pravac 2: prikazati nove stanice (stara stanica predaje postaje stanica 2) i tražiti potvrdu.
- Stare vrednosti upisati u `OP_JobsLog`.
- Ako pravac već ima taskove, upozoriti da se taskovi provere.
- Ako pravac već ima teretnicu, pitati da li se dodaje nova ili se ne prenosi.
- Veza: `tmpJobs.OpJobsID` = izabrani JOBS, kao u `005`.

**Paziti:** postojeći kod pretpostavlja da je CIM grupa 1 = pravac 1. Ovde grupa 1 može da ode na pravac 2, pa to proveriti kod kasnije dopune istog CIM posla i kod teretnica.

## Provera (test okruženje ili ROLLBACK)

- Povratni CIM posao ide na Pravac 2 postojećeg JOBS-a: ne nastaje nov JOBS, Pravac 1 ostaje isti.
- Dopuna Pravca 1 menja bruto i kola, LOG ima stare vrednosti.
- „Napravi nov“ radi kao do sada.
