-- Ispravka_poslova_3.3.13_B4_1852.sql – CimProvera 3.3.13 (PROMPT_v3.3.13 tačka B4; COMMIT dozvoljen promptom kada proba prođe).
--  Voz 287 Šid (Kukujevci) → Venezia Marghera: posao 3489 (UID 2205, 4.12.) ima samo radnu verziju CIM-a 287F (r62 „… 02515 … 16513-4“, bez kola i masa).
--  Konačni list (UID 3630, 14.12., r62 83 02515-5 2026 16513-4 – isti broj otpravljanja) je upisan u posao 1852 (grupa 2, 27 kola, teretnica 5743),
--  a 3489 je ostao kao duplikat (4.12. par odbijen zbog Stanice2 381/1572; 14.12. „drugi obrt“ zbog radne verzije bez sadržaja – ispravljeno u kodu 3.3.13).
--  UID 3609 (K200/KOL-65 PDF): kolona „Dokument“ (178200) pročitana kao NHM – VRNP 26 stavki teretnice 5743 1001 → 1782 (istorija 99536–99561); vraća se 1001.
--  Ispravka: 3489 → PRIPOJEN (PripojenPoslu 1852, red se ne briše), dokument 23087 → 1852, VRNP stavki 5743 1782 → 1001. bkp_3313_b4_* PRE transakcije.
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
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3489 AND StanjeGrupe2 = 'STIGLA' AND PripojenPoslu IS NULL)
BEGIN SELECT 'STOP: 3489 nije u očekivanom stanju (već ispravljen?)' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID = 3489) OR (SELECT COUNT(*) FROM planiranje.tmpDokument WHERE JobID = 3489) <> 1
BEGIN SELECT 'STOP: 3489 ima teretnicu ili više dokumenata' AS Greska; RETURN; END
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5743 AND VRNP = '1782') <> 26
BEGIN SELECT 'STOP: 5743 nema 26 stavki VRNP 1782' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID IN (1852, 3489) AND RucnoIzmenjeno = 1)
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, StanjeGrupe1, StanjeGrupe2, PripojenPoslu FROM planiranje.tmpJobs WHERE ID IN (1852, 3489);
SELECT 'PRE' AS Stanje, VRNP, COUNT(*) Stavki FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5743 GROUP BY VRNP;

IF OBJECT_ID('planiranje.bkp_3313_b4_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3313_b4_tmpJobs FROM planiranje.tmpJobs WHERE ID IN (1852, 3489);
IF OBJECT_ID('planiranje.bkp_3313_b4_tmpDokument') IS NULL SELECT * INTO planiranje.bkp_3313_b4_tmpDokument FROM planiranje.tmpDokument WHERE JobID = 3489;
IF OBJECT_ID('planiranje.bkp_3313_b4_tmpTeretnicaStavke') IS NULL SELECT * INTO planiranje.bkp_3313_b4_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5743;

BEGIN TRANSACTION;

UPDATE planiranje.tmpJobs SET StanjeGrupe1 = 'PRIPOJEN', StanjeGrupe2 = 'PRIPOJEN', PripojenPoslu = 1852, Izmenjeno = @Sad WHERE ID = 3489;
UPDATE planiranje.tmpDokument SET JobID = 1852 WHERE ID = 23087 AND JobID = 3489;
UPDATE planiranje.tmpTeretnicaStavke SET VRNP = '1001' WHERE BrojTeretnice = 5743 AND VRNP = '1782';
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (3489, NULL, 'StanjeGrupe2', 'STIGLA', 'PRIPOJEN', 'IZRACUNATO', N'Ispravka 3.3.13 B4: radna verzija CIM-a 287F (r62 … 16513-4) – isti list kao konačni u poslu 1852; pripojen poslu 1852', @Sad),
       (1852, 5743, 'VRNP', '1782', '1001', 'IZRACUNATO', N'Ispravka 3.3.13 B4: 26 stavki – kolona „Dokument“ (178200) K200/KOL-65 nije NHM; roba pšenica 100100', @Sad);

SELECT 'POSLE' AS Stanje, ID, StanjeGrupe1, StanjeGrupe2, PripojenPoslu FROM planiranje.tmpJobs WHERE ID IN (1852, 3489);
SELECT 'POSLE' AS Stanje, VRNP, COUNT(*) Stavki FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5743 GROUP BY VRNP;

DECLARE @Greske TABLE (Opis nvarchar(200));
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5743 AND VRNP <> '1001') INSERT @Greske VALUES (N'VRNP 5743 nije svuda 1001');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3489 AND PripojenPoslu = 1852 AND StanjeGrupe2 = 'PRIPOJEN') INSERT @Greske VALUES (N'3489 nije pripojen');
IF EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE JobID = 3489) INSERT @Greske VALUES (N'dokument ostao u 3489');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 1852 AND StanjeGrupe1 = 'STIGLA' AND StanjeGrupe2 = 'STIGLA') INSERT @Greske VALUES (N'1852 promenjen');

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
