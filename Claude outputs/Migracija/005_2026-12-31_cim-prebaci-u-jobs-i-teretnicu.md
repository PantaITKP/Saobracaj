# 005: CIM poslovi i CIM teretnice → JOBS i teretnica

Datum: 31.12.2026. Zahtev korisnika. Ovo zamenjuje zadatke 8 i 9 iz `000` tamo gde se razlikuju. Odluke O11, O12 i O13 = B i dalje važe.

## Šta treba

| Forma | Dugme | Radi |
|---|---|---|
| `frmTmpJobs` („CIM poslovi“) | **Prebaci u JOBS** (umesto „Prebaci u najavu“) | pravi JOBS i teretnice tog posla, u jednoj transakciji |
| `frmTmpTeretnica` („CIM teretnica“) | **Prebaci u teretnicu** | pravi `dbo.Teretnica` za tu teretnicu; ako posao još nije u JOBS-u, prvo pita da prebaci i posao |

Pravo da vidi dugme: isto kao za „Prebaci u najavu“.

## Iskoristiti postojeće (`Saobracaj.Common`)

- Priprema, izbor pravca i potvrda stanica: `NajavaIzTmp.cs`, `NajavaIzTmpIzbor.cs`, `NajavaIzTmpStanice.cs`.
- Teretnica: `NajavaIzTmpTeretnicaUpis.Pripremi` i `Upisi(c, tx, id, ...)`. Kao `najavaId` proslediti broj JOBS-a. Upisuje postojećim `dbo` procedurama.
- Umesto `NajavaIzTmpUpis` (upis u `dbo.Najava`): nov upis u `planiranje.OP_Jobs` istom logikom kao `JobsRepo.Sacuvaj`, ali na vezi i transakciji pozivaoca.

## Pravila

1. Jedan CIM posao = **jedan JOBS**, sa jednim ili dva pravca.
2. Veza: nova kolona `planiranje.tmpJobs.OpJobsID`. Broj JOBS-a upisati i u `NajavaID1` za prvu grupu i `NajavaID2` za drugu, samo za prebačenu grupu.
3. Ako je prvo prebačen jedan pravac, kasnije prebacivanje drugog **dopunjuje isti JOBS** i popunjava samo prazna polja.
4. Posao koji već ima najavu (`NajavaID` bez `OpJobsID`) ne prebacivati. Prikazati broj najave.
5. Teretnica koja već ima `TeretnicaID` i zamenjena teretnica se ne prebacuju.
6. Obavezne su stanica preuzimanja i stanica predaje. Pošiljalac i primalac se ne prenose (O1).
7. Dokumenta posla (`tmpDokument.PutanjaFajla`) upisati u `OP_JobsDokument`.
8. U `OP_JobsLog` upisati iz kog CIM posla je JOBS nastao.
9. Proveriti da su ID-jevi stanica, platioca i NHM u `tmpJobs` isti šifarnici kao u `OP_Jobs`.

## Prepreka: štampa teretnice

`dbo.SelectTeretnica` ima `inner join Najava on TeretnicaStavke.IDNajave = Najava.ID`. Teretnica sa brojem JOBS-a zato bi bila **prazna** na štampi.

- `dbo` se ne menja. Napraviti `planiranje.OP_SelectTeretnicaJobs` (skripta, pušta korisnik) sa istim kolonama. „Dokument“ i NHM uzeti iz JOBS-a.
- Za teretnicu čiji `IDNajave` postoji u `OP_Jobs` koristiti novu proceduru, inače staru.
- Isti spoj imaju i `AnalizaTrasa`, `PrekopirajTerPoNajaviSL1` i `PrekopirajTerPoNajavamaSL2`. Proveriti gde se koriste i javiti korisniku šta od toga neće videti JOBS teretnice.

## Provera

- Raditi u test okruženju ili sa ROLLBACK. Ne prebacivati prave podatke radi probe.
- Posao sa jednim i sa dva pravca: nastaje jedan JOBS, teretnice nose njegov broj, štampa teretnice nije prazna.
- Ponovni klik ne pravi duplikat.
- Greška u teretnici: ne ostaje ni JOBS.
- Postojeći testovi `NajavaIzTmpTests` i dalje prolaze.
