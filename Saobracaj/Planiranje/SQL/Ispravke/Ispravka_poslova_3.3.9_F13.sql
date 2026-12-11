-- Ispravka_poslova_3.3.9_F13.sql – CimProvera 3.3.9 F13 (V13, #108; PROMPT_v3.3.9 F13; COMMIT dozvoljen promptom 11.12.).
--  UID 3090 „AM03 LOADING INSTRUCTIONS“ (Viglienzone, Word obrazac CIM-a AM03.docx, r62 bez broja otpravljanja) je instrukcija za utovar, ne tovarni list.
--  Agent 3.3.8 je otvorio posao 4547 kao iz tovarnog lista (ImaGreske, zapis TL „sadrzaj:8db3…“). Po A (3.3.9) instrukcija je najava:
--   * StanjeGrupe2 → NAJAVLJENO, StanjeGrupe1 → CEKA (kao posao iz najave koji 3.3.9 otvara za isti mail – provereno ponovnom obradom UID 3090);
--   * Napomena „iz najave – mail (UID 3090, vmorato@viglienzone.it, 10.12.2026 15:53, instrukcija za utovar)“; ImaGreske → 0 (nalazi rubrika obrasca nisu nalazi posla);
--   * ključ pošiljke „najava:381|381||20261217“ (kao 3.3.9), zapis TL instrukcije uklonjen (bkp) – prvi CIM istog voza dopunjuje posao iz najave (N5);
--   * istorija se ne briše.
-- Ispravke se NE označavaju kao ručne; istorija „Ispravka 3.3.9 F13“. Rezervna kopija planiranje.bkp_339f13_* PRE transakcije. Pokretanje: Pokreni-OpSql.ps1 (proba), pa -Potvrdi.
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

IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4547 AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4547 AND StanjeGrupe2 = 'NAJAVLJENO')
BEGIN SELECT 'STOP: 4547 je već NAJAVLJENO (skripta je već izvršena?)' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE JobID = 4547 AND UID <> 3090)
BEGIN SELECT 'STOP: posao 4547 ima dokument drugog maila (stigao je CIM?) – ne menjati' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 4547 AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1 AND Kolona IN ('StanjeGrupe1', 'StanjeGrupe2', 'Napomena', 'ImaGreske', 'KljucPosiljke'))
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, VrstaPosla, OtpravnaID, Stanica2ID, Stanica3ID, BrojKola2, StanjeGrupe1, StanjeGrupe2, ImaGreske, LEFT(KljucPosiljke, 50) KljucPosiljke, LEFT(Napomena, 120) Napomena FROM planiranje.tmpJobs WHERE ID = 4547;

IF OBJECT_ID('planiranje.bkp_339f13_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_339f13_tmpJobs FROM planiranje.tmpJobs WHERE ID = 4547;
IF OBJECT_ID('planiranje.bkp_339f13_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_339f13_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID = 4547;

BEGIN TRANSACTION;

DECLARE @s1 varchar(20), @s2 varchar(20), @k nvarchar(200), @g bit;
SELECT @s1 = StanjeGrupe1, @s2 = StanjeGrupe2, @k = KljucPosiljke, @g = ImaGreske FROM planiranje.tmpJobs WHERE ID = 4547;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = 'CEKA', StanjeGrupe2 = 'NAJAVLJENO', ImaGreske = 0, KljucPosiljke = N'najava:381|381||20261217',
       Napomena = LEFT(N'iz najave – mail (UID 3090, vmorato@viglienzone.it, 10.12.2026 15:53, instrukcija za utovar „AM03 LOADING INSTRUCTIONS“: Šid, utovar 17.12., 26 kola, neto 1705 t, max. bruto 2240 t)'
                       + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenjeno = @Sad
WHERE ID = 4547;
DELETE FROM planiranje.tmpJobsPolje WHERE JobID = 4547 AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%';
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (4547, 'StanjeGrupe2', @s2, 'NAJAVLJENO', 'IZRACUNATO', N'Ispravka 3.3.9 F13 (V13): AM03.docx je instrukcija za utovar (#108), ne tovarni list – posao iz najave, čeka dokumentaciju', @Sad),
       (4547, 'StanjeGrupe1', @s1, 'CEKA', 'IZRACUNATO', N'Ispravka 3.3.9 F13 (V13): posao iz najave', @Sad),
       (4547, 'ImaGreske', CAST(@g AS varchar(1)), '0', 'IZRACUNATO', N'Ispravka 3.3.9 F13 (V13): nalazi rubrika obrasca instrukcije nisu nalazi posla', @Sad),
       (4547, 'KljucPosiljke', @k, N'najava:381|381||20261217', 'IZRACUNATO', N'Ispravka 3.3.9 F13 (V13): ključ posla iz najave; zapis TL instrukcije uklonjen (bkp_339f13_tmpJobsPolje)', @Sad);

SELECT 'POSLE' AS Stanje, ID, VrstaPosla, OtpravnaID, Stanica2ID, Stanica3ID, BrojKola2, StanjeGrupe1, StanjeGrupe2, ImaGreske, LEFT(KljucPosiljke, 50) KljucPosiljke, LEFT(Napomena, 120) Napomena FROM planiranje.tmpJobs WHERE ID = 4547;

DECLARE @Greske TABLE (Opis nvarchar(200));
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4547 AND StanjeGrupe2 = 'NAJAVLJENO' AND ImaGreske = 0 AND Napomena LIKE N'iz najave – mail%') INSERT @Greske VALUES (N'4547 nije NAJAVLJENO');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 4547 AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%') INSERT @Greske VALUES (N'4547 još ima zapis TL');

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
