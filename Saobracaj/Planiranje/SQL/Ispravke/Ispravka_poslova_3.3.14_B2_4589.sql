-- Ispravka_poslova_3.3.14_B2_4589.sql – CimProvera 3.3.14 (PROMPT_v3.3.14 tačka B2; odluka korisnika 15.12. O4: „poslednji dokument uvek ažurira prethodne“;
--  COMMIT dozvoljen promptom kada proba prođe).
--  Posao 4589: listovi 11.12. (reexport docs_12wagons / 13wagons), spisak drugog dela voza „4643.xlsx“ 13.12. 22:33 (UID 3508, dokument 35353, teretnica 4555).
--  Datum grupe za noćnu proveru kod 3.3.14 već računa iz dokumenata (13.12.); ovde se samo PoslednjiDokumentID (prikaz na formi) postavlja na 35353.
--  Rezervna kopija planiranje.bkp_3314_b2_tmpJobs PRE transakcije. Ručno menjano polje se ne dira (STOP).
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

IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4589 AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4589 AND PoslednjiDokumentID = 30521)
BEGIN SELECT 'STOP: PoslednjiDokumentID nije 30521 (već ispravljeno?)' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE ID = 35353 AND JobID = 4589 AND TeretnicaID = 4555 AND ImeFajla = N'4643.xlsx')
BEGIN SELECT 'STOP: dokument 35353 nije spisak 4643.xlsx posla 4589' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE JobID = 4589 AND Primljeno > (SELECT Primljeno FROM planiranje.tmpDokument WHERE ID = 35353))
BEGIN SELECT 'STOP: postoji kasniji dokument posla' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 4589 AND TeretnicaID IS NULL AND Kolona = 'PoslednjiDokumentID' AND RucnoIzmenjeno = 1)
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, PoslednjiDokumentID, Izmenjeno FROM planiranje.tmpJobs WHERE ID = 4589;

IF OBJECT_ID('planiranje.bkp_3314_b2_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3314_b2_tmpJobs FROM planiranje.tmpJobs WHERE ID = 4589;

BEGIN TRANSACTION;
UPDATE planiranje.tmpJobs SET PoslednjiDokumentID = 35353, Izmenjeno = @Sad WHERE ID = 4589 AND PoslednjiDokumentID = 30521;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (4589, NULL, 'PoslednjiDokumentID', '30521', '35353', 'IZRACUNATO', N'Ispravka 3.3.14 B2: spisak drugog dela voza „4643.xlsx“ (13.12.) je poslednji dokument posla (odluka korisnika 15.12., O4)', @Sad);

SELECT 'POSLE' AS Stanje, ID, PoslednjiDokumentID, Izmenjeno FROM planiranje.tmpJobs WHERE ID = 4589;

DECLARE @Greske TABLE (Opis nvarchar(200));
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4589 AND PoslednjiDokumentID = 35353) INSERT @Greske VALUES (N'PoslednjiDokumentID nije 35353');
IF (SELECT COUNT(*) FROM planiranje.tmpJobsIstorija WHERE JobID = 4589 AND Kolona = 'PoslednjiDokumentID' AND Vreme = @Sad) <> 1 INSERT @Greske VALUES (N'nema reda istorije');
SELECT Opis AS GreskaProvere FROM @Greske;
IF EXISTS (SELECT 1 FROM @Greske) BEGIN ROLLBACK; SELECT 'ROLLBACK – provera nije prošla' AS Ishod; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT 'COMMIT' AS Ishod; END
ELSE BEGIN ROLLBACK; SELECT 'PROBA – ROLLBACK (provera prošla)' AS Ishod; END
GO
