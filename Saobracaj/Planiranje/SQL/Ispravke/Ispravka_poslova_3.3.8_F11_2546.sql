-- Ispravka_poslova_3.3.8_F11_2546.sql – CimProvera 3.3.8, R-L363 (nađeno u zlatnom skupu 9.12. uveče; COMMIT dozvoljen promptom 9.12.).
--  F11 2546 (voz 06 ALRO Zvornik Novi → Slatina, TRANZIT): spisak „7.xls“ (UID 2676, 8.12., teretnica 3622) i CIM „CIM CIT23 Voz 7.pdf“ (UID 2863, 9.12.)
--      pripadaju vozu 07 (ista referenca KP 42/26 = broj ugovora, nijedna zajednička kola sa teretnicom 2154 voza 06). Agent 3.3.7 ih je upisao kao novu verziju
--      posla 2546 (veza po ključu „ref:KP4226|391|1350“ bez provere drugog obrta) – mase posla su postale mase voza 07, grupa 1 ima dve aktivne teretnice (50 kola).
--      Ispravka = ono što radi 3.3.8: voz 07 je poseban posao (kopija zaglavlja 2546, mase iz teretnice 3622), teretnica 3622 i dokumenti 24839 / 27235 idu na njega;
--      2546 dobija nazad mase voza 06 (pre 9.12.: 1.329,570 / 649,780 / 1.979,350, dužina 369,00 – istorija posla).
-- Ispravke se NE označavaju kao ručne; istorija „Ispravka 3.3.8 F11“. Rezervna kopija planiranje.bkp_338f11_* PRE transakcije; @Potvrdi = 0 proba (ROLLBACK), 1 = COMMIT.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;
DECLARE @Potvrdi bit = 0;   -- 0 = proba (ROLLBACK), 1 = COMMIT
DECLARE @Ko nvarchar(50) = N'Ispravka 3.3.8';
DECLARE @Sad datetime2(0) = SYSDATETIME();

-- zaštite
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2546 AND Izvor = 'Agent' AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND Neto1 = 1325.245 AND Tara1 = 646.005)
BEGIN SELECT 'STOP: 2546 nije u stanju od 9.12. (skripta je već izvršena ili je posao u najavi)' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 2546 AND RucnoIzmenjeno = 1)
BEGIN SELECT 'STOP: ručno menjano polje 2546' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3622 AND JobID = 2546 AND ISNULL(Zamenjena, 0) = 0)
   OR NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 2154 AND JobID = 2546 AND ISNULL(Zamenjena, 0) = 0)
   OR EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke a JOIN planiranje.tmpTeretnicaStavke b ON a.BrojKola = b.BrojKola WHERE a.BrojTeretnice = 2154 AND b.BrojTeretnice = 3622)
BEGIN SELECT 'STOP: teretnice 2154 / 3622 nisu kao 9.12.' AS Greska; RETURN; END

-- rezervna kopija (van transakcije – ostaje i posle ROLLBACK-a)
IF OBJECT_ID('planiranje.bkp_338f11_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_338f11_tmpJobs FROM planiranje.tmpJobs WHERE ID = 2546;
IF OBJECT_ID('planiranje.bkp_338f11_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_338f11_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID = 2546 OR TeretnicaID IN (2154, 3622);
IF OBJECT_ID('planiranje.bkp_338f11_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_338f11_tmpTeretnica FROM planiranje.tmpTeretnica WHERE JobID = 2546;
IF OBJECT_ID('planiranje.bkp_338f11_tmpDokument') IS NULL SELECT ID, UID, ImeFajla, TipDokumenta, JobID, TeretnicaID, Grupa, KljucPosiljke INTO planiranje.bkp_338f11_tmpDokument FROM planiranje.tmpDokument WHERE JobID = 2546;
SELECT 'rezervna kopija' AS Korak, (SELECT COUNT(*) FROM planiranje.bkp_338f11_tmpJobs) Poslova, (SELECT COUNT(*) FROM planiranje.bkp_338f11_tmpJobsPolje) Polja,
       (SELECT COUNT(*) FROM planiranje.bkp_338f11_tmpTeretnica) Teretnica, (SELECT COUNT(*) FROM planiranje.bkp_338f11_tmpDokument) Dokumenata;

BEGIN TRANSACTION;

SELECT 'PRE' AS Stanje, ID, VrstaPosla, StanjeGrupe1 S1, StanjeGrupe2 S2, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, KljucPosiljke FROM planiranje.tmpJobs WHERE ID = 2546;
SELECT 'PRE' AS Stanje, ID, JobID, Grupa, Zamenjena, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki FROM planiranje.tmpTeretnica t WHERE JobID = 2546;

-- novi posao voza 07: kopija zaglavlja 2546, mase iz teretnice 3622
INSERT planiranje.tmpJobs (PlatilacID, OrganizatorID, TipPrevozaID, OtpravnaID, UputnaID, Status, Napomena, PreuzimaOdID, PredajeOperateruID, Stanica1ID, Stanica2ID, Stanica3ID, ETD,
       NHM1, Bruto1, BrojKola1, Duzina1, Neto1, RIDBroj1, OMBroj1, NHM2, Bruto2, BrojKola2, Duzina2, Neto2, RIDBroj2, OMBroj2, Kreirao, Kreirano, Izmenio, Izmenjeno,
       SerijaKola1, SerijaKola2, KljucPosiljke, Referenca, BrojPonude, Verzija, PoslednjiDokumentID, ImaGreske, KPTovarniList, PredajePartneruID, Tara1, Tara2, Izvor,
       VrstaPosla, StanjeGrupe1, StanjeGrupe2, NajavaID1, NajavaID2, PosiljalacID1, PosiljalacID2, PrimalacID1, PrimalacID2, IzmenjenoPosleNajave1, IzmenjenoPosleNajave2,
       NapomenaKorisnika1, NapomenaKorisnika2, PripojenPoslu, ETA1, ETA2)
SELECT PlatilacID, OrganizatorID, TipPrevozaID, OtpravnaID, UputnaID, Status,
       N'Voz 07 ALRO (UID 2676 / 2863) – izdvojen iz posla 2546 (voz 06), Ispravka 3.3.8 F11 / R-L363', PreuzimaOdID, PredajeOperateruID, Stanica1ID, Stanica2ID, Stanica3ID, NULL,
       NHM1, 1971.250, 25, 410.27, 1325.245, RIDBroj1, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, Kreirao, '2026-12-08T10:23:09', @Ko, @Sad,
       SerijaKola1, NULL, N'ref:KP4226|391|1350', Referenca, BrojPonude, 1, 27235, ImaGreske, KPTovarniList, PredajePartneruID, 646.005, NULL, Izvor,
       VrstaPosla, StanjeGrupe1, StanjeGrupe2, NULL, NULL, PosiljalacID1, NULL, PrimalacID1, NULL, NULL, NULL,
       NULL, NULL, NULL, NULL, NULL
FROM planiranje.tmpJobs WHERE ID = 2546;
DECLARE @Novi int = SCOPE_IDENTITY();

UPDATE planiranje.tmpTeretnica SET JobID = @Novi, Izmenjeno = @Sad WHERE ID = 3622 AND JobID = 2546;
UPDATE planiranje.tmpDokument SET JobID = @Novi WHERE JobID = 2546 AND ID IN (24839, 27235);
INSERT planiranje.tmpJobsPolje (JobID, TeretnicaID, Kolona, Vrednost, TekstIzDokumenta, Rubrika, DokumentID, Pouzdanost, RucnoIzmenjeno, Izmenjeno, Izvor)
SELECT @Novi, NULL, v.Kolona, v.Vrednost, N'Ispravka 3.3.8 F11: voz 07 (teretnica 3622, CIM CIT23 Voz 7.pdf)', N'r25/r21', 27235, 90, 0, @Sad, 'Agent'
FROM (VALUES ('BrojKola1', '25'), ('Neto1', '1325.245'), ('Tara1', '646.005'), ('Bruto1', '1971.25'), ('Duzina1', '410.27'), ('KljucPosiljke', 'ref:KP4226|391|1350')) v(Kolona, Vrednost);
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme) VALUES
 (@Novi, NULL, NULL, NULL, 'IZRACUNATO', N'Ispravka 3.3.8 F11 (R-L363): voz 07 izdvojen iz posla 2546 – teretnica 3622 (7.xls, 25 kola) i CIM CIT23 Voz 7.pdf (UID 2863); veza po referenci KP 42/26 nije isti list', @Sad);

-- 2546: mase voza 06 (teretnica 2154)
UPDATE planiranje.tmpJobs SET Neto1 = 1329.570, Tara1 = 649.780, Bruto1 = 1979.350, Duzina1 = 369.00, PoslednjiDokumentID = 16355, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 2546;
UPDATE f SET Vrednost = v.Vrednost, TekstIzDokumenta = N'Ispravka 3.3.8 F11: vrednost voza 06 pre upisa voza 07 (R-L363)', DokumentID = 16355, Izmenjeno = @Sad
FROM planiranje.tmpJobsPolje f JOIN (VALUES ('Neto1', '1329.57'), ('Tara1', '649.78'), ('Bruto1', '1979.35'), ('Duzina1', '369')) v(Kolona, Vrednost) ON v.Kolona = f.Kolona
WHERE f.JobID = 2546 AND f.TeretnicaID IS NULL AND f.RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme) VALUES
 (2546, 'Neto1', '1325.245', '1329.57', 'IZRACUNATO', N'Ispravka 3.3.8 F11 (R-L363): voz 07 izdvojen u posao ' + CAST(@Novi AS nvarchar(10)) + N'; mase voza 06', @Sad),
 (2546, 'Tara1', '646.005', '649.78', 'IZRACUNATO', N'Ispravka 3.3.8 F11 (R-L363)', @Sad),
 (2546, 'Bruto1', '1971.25', '1979.35', 'IZRACUNATO', N'Ispravka 3.3.8 F11 (R-L363)', @Sad),
 (2546, 'Duzina1', '410.27', '369', 'IZRACUNATO', N'Ispravka 3.3.8 F11 (R-L363)', @Sad);

-- POSLE + provera
SELECT 'POSLE' AS Stanje, ID, VrstaPosla, StanjeGrupe1 S1, StanjeGrupe2 S2, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, KljucPosiljke FROM planiranje.tmpJobs WHERE ID IN (2546, @Novi);
SELECT 'POSLE' AS Stanje, ID, JobID, Grupa, Zamenjena, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki FROM planiranje.tmpTeretnica t WHERE JobID IN (2546, @Novi);
SELECT 'POSLE' AS Stanje, ID, UID, ImeFajla, JobID, TeretnicaID FROM planiranje.tmpDokument WHERE JobID IN (2546, @Novi) ORDER BY ID;

DECLARE @Greske TABLE (Opis nvarchar(200));
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 2546 AND ISNULL(Zamenjena, 0) = 0) <> 1 INSERT @Greske VALUES (N'2546 nema tačno jednu aktivnu teretnicu');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = @Novi AND ISNULL(Zamenjena, 0) = 0) <> 1 INSERT @Greske VALUES (N'novi posao nema tačno jednu aktivnu teretnicu');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (2546, @Novi) AND ABS(Bruto1 - Neto1 - Tara1) > 0.001) INSERT @Greske VALUES (N'bruto ≠ neto + tara');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs j WHERE j.ID IN (2546, @Novi) AND j.BrojKola1 <> (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0))
   INSERT @Greske VALUES (N'BrojKola1 ≠ stavki aktivne teretnice');
IF (SELECT COUNT(*) FROM planiranje.tmpDokument WHERE JobID = @Novi) <> 2 INSERT @Greske VALUES (N'dokumenti voza 07');

IF EXISTS (SELECT 1 FROM @Greske)
BEGIN
    SELECT 'PROVERA PALA' AS Rezultat, Opis FROM @Greske;
    ROLLBACK TRANSACTION;
    PRINT 'ROLLBACK (provera pala)';
END
ELSE IF @Potvrdi = 1
BEGIN
    COMMIT TRANSACTION;
    PRINT 'COMMIT';
END
ELSE
BEGIN
    ROLLBACK TRANSACTION;
    PRINT 'PROBA – ROLLBACK (provera prošla)';
END
