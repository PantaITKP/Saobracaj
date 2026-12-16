-- Ispravka_poslova_3.3.14_B1_1852.sql – CimProvera 3.3.14 (PROMPT_v3.3.14 tačka B1; odluka korisnika 15.12. O1: „Ukoliko je napisano npr. stanica Sid (U.M Kukujevci)
--  onda je stanica Sid, a ako pise samo kukujevci onda je to stanica“; COMMIT dozvoljen promptom kada proba prođe).
--  Posao 1852 (voz 287, ← 3489 PRIPOJEN): r10 lista dolaska i r16 lista odlaska glase „SID (U.M. KUKUJEVCI)“ → Stanica2 je Šid (381), ne Kukujevci – Erdevik (1572).
--  Pripajanje 1852 ← 3489 ostaje (ista kola, 1.1.1); menja se samo stanica: tmpJobs.Stanica2ID (1852, 3489) i StanicaOd teretnice grupe 2 (5743).
--  Rezervne kopije planiranje.bkp_3314_b1_* PRE transakcije. Ručno menjana polja se ne diraju (STOP).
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

IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (1852, 3489) AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF (SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID IN (1852, 3489) AND Stanica2ID = 1572) <> 2
BEGIN SELECT 'STOP: Stanica2 nije 1572 (već ispravljeno?)' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID IN (1852, 3489) AND TeretnicaID IS NULL AND Kolona = 'Stanica2ID' AND RucnoIzmenjeno = 1)
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice WHERE ID = 381 AND Naziv LIKE N'_id' AND UNICODE(Naziv) = 352)
BEGIN SELECT 'STOP: 381 nije Šid' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, Stanica1ID, Stanica2ID, Stanica3ID, OtpravnaID, UputnaID, StanjeGrupe1 FROM planiranje.tmpJobs WHERE ID IN (1852, 3489);
SELECT 'PRE' AS Stanje, ID, JobID, Grupa, StanicaOd, StanicaDo FROM planiranje.tmpTeretnica WHERE ID = 5743;

IF OBJECT_ID('planiranje.bkp_3314_b1_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3314_b1_tmpJobs FROM planiranje.tmpJobs WHERE ID IN (1852, 3489);
IF OBJECT_ID('planiranje.bkp_3314_b1_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_3314_b1_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID IN (1852, 3489) AND Kolona = 'Stanica2ID';
IF OBJECT_ID('planiranje.bkp_3314_b1_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_3314_b1_tmpTeretnica FROM planiranje.tmpTeretnica WHERE ID = 5743;

BEGIN TRANSACTION;
UPDATE planiranje.tmpJobs SET Stanica2ID = 381, Izmenjeno = @Sad WHERE ID IN (1852, 3489) AND Stanica2ID = 1572;
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'381', TekstIzDokumenta = LEFT(N'SID (U.M. KUKUJEVCI) – stanica je Šid (odluka 15.12., O1); ispravka 3.3.14 B1', 1000), Izmenjeno = @Sad
WHERE JobID IN (1852, 3489) AND TeretnicaID IS NULL AND Kolona = 'Stanica2ID' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpTeretnica SET StanicaOd = 381, Izmenjeno = @Sad WHERE ID = 5743 AND StanicaOd = 1572;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (1852, NULL, 'Stanica2ID', '1572', '381', 'IZRACUNATO', N'Ispravka 3.3.14 B1: „SID (U.M. KUKUJEVCI)“ – stanica je Šid (odluka korisnika 15.12., O1)', @Sad),
       (3489, NULL, 'Stanica2ID', '1572', '381', 'IZRACUNATO', N'Ispravka 3.3.14 B1: „SID (U.M. KUKUJEVCI)“ – stanica je Šid (odluka korisnika 15.12., O1)', @Sad),
       (1852, 5743, 'StanicaOd', '1572', '381', 'IZRACUNATO', N'Ispravka 3.3.14 B1: teretnica grupe 2 polazi iz Stanice2 (Šid)', @Sad);

SELECT 'POSLE' AS Stanje, ID, Stanica1ID, Stanica2ID, Stanica3ID, OtpravnaID, UputnaID, StanjeGrupe1 FROM planiranje.tmpJobs WHERE ID IN (1852, 3489);
SELECT 'POSLE' AS Stanje, ID, JobID, Grupa, StanicaOd, StanicaDo FROM planiranje.tmpTeretnica WHERE ID = 5743;

DECLARE @Greske TABLE (Opis nvarchar(200));
IF (SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID IN (1852, 3489) AND Stanica2ID = 381) <> 2 INSERT @Greske VALUES (N'Stanica2 nije 381');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 5743 AND StanicaOd = 381) INSERT @Greske VALUES (N'5743 StanicaOd nije 381');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3489 AND StanjeGrupe1 = 'PRIPOJEN') INSERT @Greske VALUES (N'3489 više nije PRIPOJEN');
SELECT Opis AS GreskaProvere FROM @Greske;
IF EXISTS (SELECT 1 FROM @Greske) BEGIN ROLLBACK; SELECT 'ROLLBACK – provera nije prošla' AS Ishod; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT 'COMMIT' AS Ishod; END
ELSE BEGIN ROLLBACK; SELECT 'PROBA – ROLLBACK (provera prošla)' AS Ishod; END
GO
