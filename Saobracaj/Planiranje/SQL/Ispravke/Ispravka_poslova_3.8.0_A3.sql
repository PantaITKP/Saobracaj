-- Ispravka 3.8.0, A3 (PROMPT_v3.8.0 A3, N53 – teretnica 7225): „Tovarni list ima prednost nad najavom: posao iz Frachtbrief-a (CIM) je STIGLA sa uputnom
-- iz r10 (405) … SQL: jedan posao, 7225 i ZAHTEV ZA OM vezani, ETA 19.12. 12:00“.
-- Na serveru (3.6.0/3.7.0): „exSDEE17 - Frachtbrief.pdf“ (doc 45880, UID 4070) upisan kao SPISAK_KOLA, teretnica 7225 (23 kola) bez posla, ZAHTEV ZA OM
-- (52914, UID 4349) vezan za 7225, ETA „exSDEE17 ETA Subotica 19.12. 12:00“ (događaj 14409, UID 4081) bez posla; posla nema.
-- Ponovna obrada na 3.8.0 (--proveri-folder --zadrzi, Izvor Provera, UID 4070/4081/4154/4349) daje jedan posao (CIM, STIGLA, uputna 405, 23 kola, referenca SDEE17,
-- utovarno mesto „ind.kol. PETROHEMIJE“ iz r10) – ova skripta prepisuje taj posao kao Izvor Agent, vezuje 7225, dokumente i događaj.
-- Menja samo šemu planiranje; rezervne kopije bkp_380_A3_*; @Potvrdi = 0 → ROLLBACK (proba).
SET XACT_ABORT ON;
SET NOCOUNT ON;
DECLARE @Potvrdi bit = 0;
DECLARE @V nvarchar(40) = N'Ispravka 3.8.0';

DECLARE @src int, @nSrc int;
SELECT @nSrc = COUNT(*), @src = MAX(ID) FROM planiranje.tmpJobs WHERE Izvor IN ('Alat', 'Provera') AND Referenca = 'SDEE17' AND UputnaID = 405;
IF ISNULL(@nSrc, 0) <> 1 BEGIN SELECT N'GREŠKA: posao ponovne obrade (Alat/Provera, SDEE17, 405) nije jedan: ' + CONVERT(nvarchar(10), ISNULL(@nSrc, 0)) Rezultat; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE Izvor = 'Agent' AND (Referenca = 'SDEE17' OR KljucPosiljke LIKE 'ref:SDEE17%'))
BEGIN SELECT N'GREŠKA: posao SDEE17 već postoji (Agent) – skripta je već izvršena?' Rezultat; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 7225 AND JobID IS NOT NULL)
   OR EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE ID IN (45879, 45880, 45881, 52914) AND JobID IS NOT NULL)
   OR EXISTS (SELECT 1 FROM planiranje.tmpJobsDogadjaj WHERE ID = 14409 AND JobID IS NOT NULL)
BEGIN SELECT N'GREŠKA: 7225, dokumenti ili događaj su već vezani za posao' Rezultat; RETURN; END

IF OBJECT_ID('planiranje.bkp_380_A3_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_380_A3_tmpTeretnica FROM planiranje.tmpTeretnica WHERE ID = 7225;
IF OBJECT_ID('planiranje.bkp_380_A3_tmpDokument') IS NULL SELECT * INTO planiranje.bkp_380_A3_tmpDokument FROM planiranje.tmpDokument WHERE ID IN (45879, 45880, 45881, 52914);
IF OBJECT_ID('planiranje.bkp_380_A3_tmpJobsDogadjaj') IS NULL SELECT * INTO planiranje.bkp_380_A3_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj WHERE ID = 14409;

SELECT N'PRE' Stanje, ID, JobID, Grupa, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki FROM planiranje.tmpTeretnica t WHERE ID = 7225;
SELECT N'IZVOR' Stanje, ID, StanjeGrupe1, StanjeGrupe2, OtpravnaID, UputnaID, Stanica2ID, BrojKola1, Neto1, Tara1, Bruto1, Referenca, KljucPosiljke, UtovarnoMesto1Tekst FROM planiranje.tmpJobs WHERE ID = @src;

BEGIN TRANSACTION;
DECLARE @novi int;
INSERT planiranje.tmpJobs (PlatilacID, OrganizatorID, TipPrevozaID, OtpravnaID, UputnaID, Status, Napomena, PreuzimaOdID, PredajeOperateruID, Stanica1ID, Stanica2ID, Stanica3ID, ETD,
       NHM1, Bruto1, BrojKola1, Duzina1, Neto1, RIDBroj1, OMBroj1, NHM2, Bruto2, BrojKola2, Duzina2, Neto2, RIDBroj2, OMBroj2, Kreirao, Kreirano, Izmenio, Izmenjeno,
       SerijaKola1, SerijaKola2, KljucPosiljke, Referenca, BrojPonude, Verzija, PoslednjiDokumentID, ImaGreske, KPTovarniList, PredajePartneruID, Tara1, Tara2, Izvor, VrstaPosla,
       StanjeGrupe1, StanjeGrupe2, NajavaID1, NajavaID2, PosiljalacID1, PosiljalacID2, PrimalacID1, PrimalacID2, IzmenjenoPosleNajave1, IzmenjenoPosleNajave2,
       NapomenaKorisnika1, NapomenaKorisnika2, PripojenPoslu, ETA1, ETA2, UtovarnoMesto1ID, UtovarnoMesto2ID, UtovarnoMesto1Tekst, UtovarnoMesto2Tekst, PreuzimaOdID2, PredajeOperateruID1)
SELECT PlatilacID, OrganizatorID, TipPrevozaID, OtpravnaID, UputnaID, Status,
       ISNULL(Napomena + N' | ', N'') + @V + N' (A3, N53): posao iz Frachtbrief-a exSDEE17 (UID 4070); najava 4070/4081 ne otvara poseban posao; ETA Subotica 19.12. 12:00 (UID 4081).',
       PreuzimaOdID, PredajeOperateruID, Stanica1ID, Stanica2ID, Stanica3ID, ETD,
       NHM1, Bruto1, BrojKola1, Duzina1, Neto1, RIDBroj1, OMBroj1, NHM2, Bruto2, BrojKola2, Duzina2, Neto2, RIDBroj2, OMBroj2, Kreirao, '2026-12-17T14:44:50', Izmenio, SYSDATETIME(),
       SerijaKola1, SerijaKola2, KljucPosiljke, Referenca, BrojPonude, Verzija, 45880, ImaGreske, KPTovarniList, PredajePartneruID, Tara1, Tara2, 'Agent', VrstaPosla,
       StanjeGrupe1, StanjeGrupe2, NULL, NULL, PosiljalacID1, PosiljalacID2, PrimalacID1, PrimalacID2, IzmenjenoPosleNajave1, IzmenjenoPosleNajave2,
       NULL, NULL, NULL, ISNULL(ETA1, '2026-12-19T12:00:00'), ETA2, UtovarnoMesto1ID, UtovarnoMesto2ID, ISNULL(UtovarnoMesto1Tekst, N'ind.kol. PETROHEMIJE'), UtovarnoMesto2Tekst, PreuzimaOdID2, PredajeOperateruID1
FROM planiranje.tmpJobs WHERE ID = @src;
SET @novi = SCOPE_IDENTITY();

-- polja posla (izvor vrednosti): dokument ponovne obrade → dokument servera po imenu fajla (UID 4070 / 4349)
INSERT planiranje.tmpJobsPolje (JobID, TeretnicaID, Kolona, Vrednost, TekstIzDokumenta, Rubrika, DokumentID, Pouzdanost, Kandidati, RucnoIzmenjeno, Izmenjeno, Izvor, Izmenio)
SELECT @novi, CASE WHEN p.TeretnicaID IS NULL THEN NULL ELSE 7225 END, p.Kolona, p.Vrednost, p.TekstIzDokumenta, p.Rubrika,
       (SELECT TOP 1 a.ID FROM planiranje.tmpDokument a JOIN planiranje.tmpDokument b ON b.ID = p.DokumentID WHERE a.Izvor = 'Agent' AND a.ID IN (45879, 45880, 45881, 52914) AND a.ImeFajla = b.ImeFajla),
       p.Pouzdanost, p.Kandidati, 0, SYSDATETIME(), 'Agent', p.Izmenio
FROM planiranje.tmpJobsPolje p WHERE p.JobID = @src;
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = @novi AND Kolona = 'ETA1')
    INSERT planiranje.tmpJobsPolje (JobID, Kolona, Vrednost, TekstIzDokumenta, Rubrika, DokumentID, Pouzdanost, RucnoIzmenjeno, Izmenjeno, Izvor, Izmenio)
    VALUES (@novi, 'ETA1', '2026-12-19 12:00', N'exSDEE17 ETA Subotica 19.12. 12:00. (UID 4081)', N'mail', NULL, 85, 0, SYSDATETIME(), 'Agent', 'CimProvera');

UPDATE planiranje.tmpTeretnica SET JobID = @novi, Grupa = 1 WHERE ID = 7225 AND JobID IS NULL;
UPDATE planiranje.tmpDokument SET JobID = @novi WHERE ID IN (45879, 45880, 45881, 52914) AND JobID IS NULL;
UPDATE planiranje.tmpDokument SET TipDokumenta = 'CIM' WHERE ID = 45880 AND TipDokumenta = 'SPISAK_KOLA';
UPDATE planiranje.tmpJobsDogadjaj SET JobID = @novi, Grupa = 1 WHERE ID = 14409 AND JobID IS NULL;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
VALUES (@novi, 7225, N'Posao', NULL, CONVERT(nvarchar(20), @novi), 45880, 'ISPRAVKA',
        @V + N' (A3, N53): posao iz Frachtbrief-a exSDEE17 (prepisan iz ponovne obrade 3.8.0, posao ' + CONVERT(nvarchar(10), @src) + N'); teretnica 7225, ZAHTEV ZA OM 52914 i ETA 14409 vezani', SYSDATETIME(), 'Agent');

-- provere
DECLARE @Greske TABLE (Opis nvarchar(400));
IF @novi IS NULL INSERT @Greske VALUES (N'posao nije napravljen');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = @novi AND StanjeGrupe1 = 'STIGLA' AND UputnaID = 405 AND BrojKola1 = 23) INSERT @Greske VALUES (N'posao nije STIGLA / 405 / 23 kola');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 7225 AND JobID = @novi) INSERT @Greske VALUES (N'7225 nije vezana');
IF (SELECT COUNT(*) FROM planiranje.tmpDokument WHERE ID IN (45879, 45880, 45881, 52914) AND JobID = @novi) <> 4 INSERT @Greske VALUES (N'dokumenti nisu vezani');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsDogadjaj WHERE ID = 14409 AND JobID = @novi) INSERT @Greske VALUES (N'ETA nije vezana');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = @novi AND ETA1 = '2026-12-19T12:00:00') INSERT @Greske VALUES (N'ETA1 nije 19.12. 12:00');

SELECT N'POSLE' Stanje, ID, StanjeGrupe1, StanjeGrupe2, OtpravnaID, UputnaID, Stanica2ID, BrojKola1, Neto1, Tara1, Bruto1, Referenca, ETA1, UtovarnoMesto1Tekst, Izvor FROM planiranje.tmpJobs WHERE ID = @novi;
SELECT N'POSLE' Stanje, (SELECT COUNT(*) FROM planiranje.tmpJobsPolje WHERE JobID = @novi) Polja, (SELECT COUNT(*) FROM planiranje.tmpDokument WHERE JobID = @novi) Dokumenti,
       (SELECT COUNT(*) FROM planiranje.tmpJobsDogadjaj WHERE JobID = @novi) Dogadjaji, (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = @novi) Teretnice;
IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'ROLLBACK – provera nije prošla' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat, @novi NoviPosao; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
