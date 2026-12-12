-- Ispravka_poslova_3.3.10_F14_F15_F17.sql – CimProvera 3.3.10 (PROMPT_v3.3.10 F14, F15, F17; COMMIT dozvoljen promptom kada proba prođe).
--  F14 (S2, #148): teretnica 4515 (voz 291, premeštena u posao 1931 kao grupa 2 spajanjem 1931 ← 4543 11.12. 07:01) zadržala je stanice posla 3488
--       (StanicaOd 88, stavke Otpravna/Izvozna 88, Uputna/Uvozna 979). Treba deo puta grupe 2 posla 1931 (Stanica2 276 → Stanica3 52), Izvozna = OtpravnaID 564,
--       Uputna/Uvozna = UputnaID 400 – isto što 3.3.10 radi pri spajanju (StaniceTeretnicePosla). VRNP i ostala polja stavki se ne diraju.
--  F15 (S3, #149): najava UID 3219 (posao 4931, NAJAVLJENO, Zrenjanin Fabrika → Poggio Rusco, predaja Šid 15.12. 08:00, broj voza „naknadno“) i CIM 297F
--       (posao 4836, UID 3192, radna verzija bez kola, ista relacija, NHM 230630, primalac Borsari) su isti voz → 4931 PRIPOJEN 4836 (ne briše se);
--       4836 dobija samo prazna polja iz najave (ETA2 15.12. 08:00, Duzina2 450) – kao IzmeniPosaoNajave za posao iz dokumenta; dokument najave → 4836.
--  F17 (E1, #145): ETA1 posla 3473 = 11.12. 12:00 upisano 11.12. 06:53 iz „Dobova handover is today at 12:00“ (UID 3118, strana stanica) – vraća se
--       vrednost pre toga iz istorije: 10.12.2026 15:00 (polje nije ručno menjano).
-- Ispravke se NE označavaju kao ručne; istorija „Ispravka 3.3.10 F…“. Rezervne kopije planiranje.bkp_3310_* PRE transakcije. Pokretanje: Pokreni-OpSql.ps1 (proba), pa -Potvrdi.
SET NOCOUNT ON; SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;
GO
IF OBJECT_ID('tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
CREATE TABLE #Cfg (Potvrdi bit);
INSERT #Cfg VALUES (0); -- POTVRDI
GO
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @Potvrdi bit = (SELECT TOP 1 Potvrdi FROM #Cfg);
DECLARE @Sad datetime2(0) = SYSDATETIME();

-- zaštite
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (1931, 4836, 4931, 3473) AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4931 AND (StanjeGrupe2 = 'PRIPOJEN' OR PripojenPoslu IS NOT NULL))
BEGIN SELECT 'STOP: 4931 je već pripojen (skripta je već izvršena?)' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4931 AND StanjeGrupe2 = 'NAJAVLJENO' AND Stanica2ID = 143 AND UputnaID = 480)
   OR NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4836 AND StanjeGrupe2 = 'STIGLA' AND Stanica2ID = 143 AND UputnaID = 480 AND ISNULL(BrojKola2, 0) = 0 AND ISNULL(StanjeGrupe1, '') <> 'PRIPOJEN')
BEGIN SELECT 'STOP: 4836 / 4931 nisu u očekivanom stanju' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 4515 AND JobID = 1931 AND Grupa = 2 AND ISNULL(Zamenjena, 0) = 0 AND StanicaOd = 88)
BEGIN SELECT 'STOP: teretnica 4515 nije u očekivanom stanju (već ispravljena?)' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3473 AND ETA1 = '2026-12-11T12:00:00')
BEGIN SELECT 'STOP: ETA1 posla 3473 nije 11.12.2026 12:00' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE (JobID IN (1931, 4836, 4931, 3473) AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1 AND Kolona IN ('ETA1', 'ETA2', 'Duzina2', 'StanjeGrupe2', 'Napomena', 'KljucPosiljke'))
           OR (TeretnicaID = 4515 AND RucnoIzmenjeno = 1))
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, ETA1, ETA2, Duzina2, BrojKola2, LEFT(KljucPosiljke, 60) KljucPosiljke FROM planiranje.tmpJobs WHERE ID IN (1931, 3473, 4836, 4931);
SELECT 'PRE' AS Stanje, t.ID, t.JobID, t.Grupa, t.StanicaOd, t.StanicaDo, s.Otpravna, s.Uputna, s.Izvozna, s.Uvozna, COUNT(*) Stavki
FROM planiranje.tmpTeretnica t JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.ID = 4515 GROUP BY t.ID, t.JobID, t.Grupa, t.StanicaOd, t.StanicaDo, s.Otpravna, s.Uputna, s.Izvozna, s.Uvozna;
SELECT 'PRE' AS Stanje, ID, JobID, UID, ImeFajla FROM planiranje.tmpDokument WHERE JobID IN (4836, 4931);

-- rezervna kopija (van transakcije)
IF OBJECT_ID('planiranje.bkp_3310_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3310_tmpJobs FROM planiranje.tmpJobs WHERE ID IN (1931, 3473, 4836, 4931);
IF OBJECT_ID('planiranje.bkp_3310_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_3310_tmpTeretnica FROM planiranje.tmpTeretnica WHERE ID = 4515;
IF OBJECT_ID('planiranje.bkp_3310_tmpTeretnicaStavke') IS NULL SELECT * INTO planiranje.bkp_3310_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4515;
IF OBJECT_ID('planiranje.bkp_3310_tmpDokument') IS NULL SELECT ID, UID, ImeFajla, JobID, TeretnicaID, Grupa INTO planiranje.bkp_3310_tmpDokument FROM planiranje.tmpDokument WHERE JobID IN (4836, 4931);

BEGIN TRANSACTION;

-- F14: stanice teretnice 4515 = deo puta grupe 2 posla 1931 (Stanica2 → Stanica3)
DECLARE @od int, @do int, @otp int, @up int;
SELECT @od = Stanica2ID, @do = Stanica3ID, @otp = OtpravnaID, @up = UputnaID FROM planiranje.tmpJobs WHERE ID = 1931;
UPDATE planiranje.tmpTeretnica SET StanicaOd = @od, StanicaDo = @do WHERE ID = 4515;
UPDATE planiranje.tmpTeretnicaStavke SET Otpravna = @od, Uputna = COALESCE(@up, @do), Izvozna = @otp, Uvozna = @up WHERE BrojTeretnice = 4515;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (1931, 4515, 'StanicaOd', '88', CAST(@od AS nvarchar(12)), 'IZRACUNATO', N'Ispravka 3.3.10 F14 (S2, #148): teretnica 4515 premeštena u posao 1931 (grupa 2) dobija stanice tog posla: Od ' + CAST(@od AS nvarchar(12)) + N', Do ' + CAST(@do AS nvarchar(12)) + N'; stavke Otpravna ' + CAST(@od AS nvarchar(12)) + N', Uputna/Uvozna ' + CAST(@up AS nvarchar(12)) + N', Izvozna ' + CAST(@otp AS nvarchar(12)) + N' (bilo 88 / 979 – stanice posla 3488)', @Sad);

-- F15: 4931 (najava) pripojen poslu 4836 (CIM 297F); 4836 dobija samo prazna polja
UPDATE planiranje.tmpJobs SET ETA2 = ISNULL(ETA2, '2026-12-15T08:00:00'), Duzina2 = ISNULL(Duzina2, 450),
       Napomena = LEFT(ISNULL(Napomena + NCHAR(10), N'') + N'Najava UID 3219 (disp@, 11.12.2026 12:56, Najava voza Zrenjanin Fabrika - Poggio Rusco.xlsx): predaja Šid 15.12.2026 08:00, 30 kola, bruto 2000 t, primalac BORSARI – isti voz 297F (ispravka 3.3.10 F15; posao 4931 pripojen)', 2000),
       Izmenjeno = @Sad
WHERE ID = 4836;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (4836, 'ETA2', NULL, '15.12.2026 08:00', 'IZRACUNATO', N'Ispravka 3.3.10 F15 (S3, #149): najava UID 3219 je isti voz 297F – ETA2 iz najave (polje je bilo prazno)', @Sad),
       (4836, 'Duzina2', NULL, '450', 'IZRACUNATO', N'Ispravka 3.3.10 F15 (S3): dužina iz najave UID 3219 (polje je bilo prazno)', @Sad);
UPDATE planiranje.tmpDokument SET JobID = 4836 WHERE JobID = 4931 AND Izvor = 'Agent';
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = 'PRIPOJEN', StanjeGrupe2 = 'PRIPOJEN', PripojenPoslu = 4836,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 4836: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 4836, ' + CONVERT(nvarchar(16), @Sad, 104) + N' (ispravka 3.3.10 F15): najava i CIM 297F su isti voz Zrenjanin Fabrika → Poggio Rusco' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenjeno = @Sad
WHERE ID = 4931;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (4931, 'StanjeGrupe2', 'NAJAVLJENO', 'PRIPOJEN', 'IZRACUNATO', N'Ispravka 3.3.10 F15 (S3, #149): pripojen poslu 4836 (CIM 297F, ista relacija, NHM 230630, primalac Borsari); posao je zatvoren, nije obrisan', @Sad);

-- F17: ETA1 posla 3473 vraćen na vrednost pre 11.12. 06:53
UPDATE planiranje.tmpJobs SET ETA1 = '2026-12-10T15:00:00', Izmenjeno = @Sad WHERE ID = 3473;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (3473, 'ETA1', '11.12.2026 12:00', '10.12.2026 15:00', 'IZRACUNATO', N'Ispravka 3.3.10 F17 (E1, #145): „Dobova handover is today at 12:00“ (UID 3118) je strana stanica – ne menja ETA posla; vraćena vrednost pre 11.12.2026 06:53', @Sad);

-- POSLE + provera
SELECT 'POSLE' AS Stanje, ID, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, ETA1, ETA2, Duzina2, BrojKola2, LEFT(KljucPosiljke, 60) KljucPosiljke FROM planiranje.tmpJobs WHERE ID IN (1931, 3473, 4836, 4931);
SELECT 'POSLE' AS Stanje, t.ID, t.JobID, t.Grupa, t.StanicaOd, t.StanicaDo, s.Otpravna, s.Uputna, s.Izvozna, s.Uvozna, COUNT(*) Stavki
FROM planiranje.tmpTeretnica t JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.ID = 4515 GROUP BY t.ID, t.JobID, t.Grupa, t.StanicaOd, t.StanicaDo, s.Otpravna, s.Uputna, s.Izvozna, s.Uvozna;
SELECT 'POSLE' AS Stanje, ID, JobID, UID, ImeFajla FROM planiranje.tmpDokument WHERE JobID IN (4836, 4931);

DECLARE @Greske TABLE (Opis nvarchar(200));
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4515 AND (Otpravna <> 276 OR Izvozna <> 564 OR Uputna <> 400 OR Uvozna <> 400)) INSERT @Greske VALUES (N'stavke 4515 nisu 276 / 564 / 400');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4515) <> 28 INSERT @Greske VALUES (N'teretnica 4515 nema 28 stavki');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 4515 AND StanicaOd = 276 AND StanicaDo = 52 AND JobID = 1931) INSERT @Greske VALUES (N'teretnica 4515 nema stanice 276 → 52');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4931 AND StanjeGrupe2 = 'PRIPOJEN' AND PripojenPoslu = 4836) INSERT @Greske VALUES (N'4931 nije pripojen');
IF EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE JobID = 4931) INSERT @Greske VALUES (N'4931 još ima dokumente');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4836 AND ETA2 = '2026-12-15T08:00:00' AND StanjeGrupe2 = 'STIGLA') INSERT @Greske VALUES (N'4836 ETA2 / stanje nije kako treba');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3473 AND ETA1 = '2026-12-10T15:00:00') INSERT @Greske VALUES (N'3473 ETA1 nije 10.12.2026 15:00');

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
