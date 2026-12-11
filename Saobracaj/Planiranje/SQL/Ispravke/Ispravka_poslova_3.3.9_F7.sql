-- Ispravka_poslova_3.3.9_F7.sql – CimProvera 3.3.9 F7 (V7, #140; PROMPT_v3.3.9 F7; COMMIT dozvoljen promptom 11.12.).
--  Isti CUV 83 007047 3832 011469 (Ferest Busca → Ortisoara, 28 praznih kola) stigao je 10.12. u tri fajla bez pouzdane r62 (UID 2991 LDV, UID 2998 CUV
--  i „CUV za stampu“): posao 3697 je dobio BrojKola1 28 + 28 + 28 = 84, a UID 2991 je otvorio drugi posao 4542 (isti CUV, ključ r62).
--  Ispravka:
--   * 3697: BrojKola1 84 → 28 (teretnica 3614 ima 28 stavki); zapisi TL „sadrzaj:69e6…“ i „sadrzaj:8d97…“ (kopije iz UID 2998) uklonjeni – ostaje jedan zapis CUV-a;
--   * 3697: StanjeGrupe2 NIJE_POTREBNA → STIGLA – posao je TRANZIT koji po pravilu 1.1.1 drži oba smera istih kola: grupa 2 je CIM NHM 1001 Ortisoara → Busca
--     (dokument 24784, BrojKola2 28, NHM2 1001), dokument grupe 2 je stigao. Napomena: grupa 2 nema svoj zapis TL, pa izvedeno stanje grupe 2 agent može ponovo
--     da izračuna kao NIJE_POTREBNA pri sledećem dokumentu (navedeno u izveštaju 3.3.9; izmena logike tranzita → 3.3.10);
--   * 4542 pripojen poslu 3697 (StanjeGrupe1/2 PRIPOJEN, PripojenPoslu 3697, ključ „PRIPOJEN 3697: …“, ne briše se); dokumenti UID 2991 (LDV) i K200/Kol65 (UID 2998)
--     → 3697; događaji DOLAZAK/POLAZAK → 3697 (ID_NAJAVE 1788 već postoji na 3697 – red 10348 ostaje uz 4542); zapis TL r62 sa 4542 → 3697 (pravi ključ lista).
-- Ispravke se NE označavaju kao ručne; istorija „Ispravka 3.3.9 F7“. Rezervna kopija planiranje.bkp_339f7_* PRE transakcije. Pokretanje: Pokreni-OpSql.ps1 (proba), pa -Potvrdi.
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
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (3697, 4542) AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4542 AND StanjeGrupe1 = 'PRIPOJEN')
BEGIN SELECT 'STOP: 4542 je već pripojen (skripta je već izvršena?)' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID IN (3697, 4542) AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1 AND Kolona IN ('BrojKola1', 'StanjeGrupe1', 'StanjeGrupe2', 'KljucPosiljke'))
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, VrstaPosla, BrojKola1, BrojKola2, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, LEFT(KljucPosiljke, 60) KljucPosiljke FROM planiranje.tmpJobs WHERE ID IN (3697, 4542);

-- rezervna kopija (van transakcije)
IF OBJECT_ID('planiranje.bkp_339f7_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_339f7_tmpJobs FROM planiranje.tmpJobs WHERE ID IN (3697, 4542);
IF OBJECT_ID('planiranje.bkp_339f7_tmpDokument') IS NULL SELECT ID, UID, ImeFajla, JobID, TeretnicaID, Grupa INTO planiranje.bkp_339f7_tmpDokument FROM planiranje.tmpDokument WHERE JobID IN (3697, 4542);
IF OBJECT_ID('planiranje.bkp_339f7_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_339f7_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID IN (3697, 4542);
IF OBJECT_ID('planiranje.bkp_339f7_tmpJobsDogadjaj') IS NULL SELECT * INTO planiranje.bkp_339f7_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj WHERE JobID IN (3697, 4542);

BEGIN TRANSACTION;

-- 1. 3697: broj kola i stanje grupe 2
UPDATE planiranje.tmpJobs SET BrojKola1 = 28, StanjeGrupe2 = 'STIGLA', Izmenjeno = @Sad WHERE ID = 3697;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (3697, 'BrojKola1', '84', '28', 'IZRACUNATO', N'Ispravka 3.3.9 F7 (V7): isti CUV 83 007047 3832 011469 u tri fajla (UID 2991, 2998) sabran tri puta – 28 kola (teretnica 3614)', @Sad),
       (3697, 'StanjeGrupe2', 'NIJE_POTREBNA', 'STIGLA', 'IZRACUNATO', N'Ispravka 3.3.9 F7 (V7): tranzit drži oba smera istih kola (1.1.1); grupa 2 = CIM NHM 1001 Ortisoara → Busca (UID 2605) je stigao', @Sad);

-- 2. zapisi TL: kopije iz UID 2998 uklonjene; r62 lista sa 4542 → 3697
DELETE FROM planiranje.tmpJobsPolje WHERE JobID = 3697 AND TeretnicaID IS NULL AND Kolona IN ('TL:sadrzaj:69e623a55321b62e833dd47d', 'TL:sadrzaj:8d97b3d513b0355892910b9c');
UPDATE planiranje.tmpJobsPolje SET JobID = 3697 WHERE JobID = 4542 AND TeretnicaID IS NULL AND Kolona = 'TL:r62:83-007047-3832-011469'
    AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje x WHERE x.JobID = 3697 AND x.TeretnicaID IS NULL AND x.Kolona = 'TL:r62:83-007047-3832-011469');
DELETE FROM planiranje.tmpJobsPolje WHERE JobID = 4542 AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%';
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (3697, 'TL:sadrzaj', N'3 zapisa CUV', N'1 zapis + r62', 'IZRACUNATO', N'Ispravka 3.3.9 F7 (V7): kopije istog CUV-a (UID 2998, ključevi sadrzaj:69e6…, sadrzaj:8d97…) uklonjene (bkp_339f7_tmpJobsPolje); zapis r62:83-007047-3832-011469 premešten sa posla 4542', @Sad);

-- 3. dokumenti i događaji 4542 → 3697
UPDATE planiranje.tmpDokument SET JobID = 3697 WHERE ID IN (30281, 30284, 30285) AND JobID = 4542 AND Izvor = 'Agent';
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 3697 WHERE ID IN (10343, 10344) AND JobID = 4542;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (3697, 'Dokument', '4542', '3697', 'IZRACUNATO', N'Ispravka 3.3.9 F7 (V7): LDV (UID 2991), K200 i Kol65 (UID 2998) istog CUV-a premešteni sa posla 4542', @Sad),
       (3697, 'Dogadjaj', '4542', '3697', 'DOGADJAJ', N'Ispravka 3.3.9 F7: događaji DOLAZAK i POLAZAK premešteni sa posla 4542', @Sad);

-- 4. 4542 pripojen poslu 3697 (ne briše se – pravilo A iz 3.3.7)
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = 'PRIPOJEN', StanjeGrupe2 = 'PRIPOJEN', PripojenPoslu = 3697,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 3697: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 3697, ' + CONVERT(nvarchar(16), @Sad, 104) + N' (ispravka 3.3.9 F7): isti CUV 83 007047 3832 011469' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenjeno = @Sad
WHERE ID = 4542;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (4542, 'StanjeGrupe1', 'STIGLA', 'PRIPOJEN', 'IZRACUNATO', N'Ispravka 3.3.9 F7 (V7): pripojen poslu 3697 – isti CUV 83 007047 3832 011469; posao je zatvoren, nije obrisan', @Sad),
       (3697, 'PripojenPoslu', NULL, '4542', 'IZRACUNATO', N'Ispravka 3.3.9 F7 (V7): posao 4542 (isti CUV, UID 2991) pripojen ovom poslu', @Sad);

-- POSLE + provera
SELECT 'POSLE' AS Stanje, ID, VrstaPosla, BrojKola1, BrojKola2, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, LEFT(KljucPosiljke, 60) KljucPosiljke FROM planiranje.tmpJobs WHERE ID IN (3697, 4542);
SELECT 'POSLE' AS Stanje, JobID, COUNT(*) Dokumenata FROM planiranje.tmpDokument WHERE JobID IN (3697, 4542) GROUP BY JobID;
SELECT 'POSLE' AS Stanje, JobID, Kolona FROM planiranje.tmpJobsPolje WHERE JobID IN (3697, 4542) AND Kolona LIKE 'TL:%' ORDER BY JobID;

DECLARE @Greske TABLE (Opis nvarchar(200));
IF (SELECT BrojKola1 FROM planiranje.tmpJobs WHERE ID = 3697) <> (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3614) INSERT @Greske VALUES (N'3697 broj kola ≠ stavki 3614');
IF EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE JobID = 4542) INSERT @Greske VALUES (N'4542 još ima dokumente');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 4542 AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%') INSERT @Greske VALUES (N'4542 još ima zapis TL');
IF (SELECT COUNT(*) FROM planiranje.tmpJobsPolje WHERE JobID = 3697 AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%') <> 2 INSERT @Greske VALUES (N'3697 nema tačno 2 zapisa TL');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4542 AND StanjeGrupe1 = 'PRIPOJEN' AND StanjeGrupe2 = 'PRIPOJEN' AND PripojenPoslu = 3697) INSERT @Greske VALUES (N'4542 nije pripojen');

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
