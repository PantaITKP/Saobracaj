-- Ispravka_poslova_3.3.11_F19.sql – CimProvera 3.3.11 (PROMPT_v3.3.11 K1 / F19; COMMIT dozvoljen promptom kada proba prođe).
--  K1 (#154, odluka korisnika 12.12. u 11:12: „nema granice za tranzit ali za sada neka ostane razmak od 60 dana“): noćna provera 12.12. u 07:01 (3.3.10) je
--  spojila tranzit 2450 ← 2451 (Vt 0033 / Vt 0072, prvi prolaz 08.10.2025, povratak 30.11.2026 – razmak 418 dana, oba iz test-mailova 30.11. 21:44 / 21:52).
--  Razdvajanje vraća stanje pre 07:01 (istorija 84583–84593):
--   - 2450: kolone grupe 2 (NHM2, Bruto2, BrojKola2, Duzina2, Neto2, SerijaKola2, Tara2, PosiljalacID2, PrimalacID2) → NULL (bile prazne), StanjeGrupe2 → NIJE_POTREBNA,
--     red napomene „Spojen sa tranzitom 2451 …“ uklonjen;
--   - 2451: StanjeGrupe1 STIGLA, StanjeGrupe2 NIJE_POTREBNA, PripojenPoslu NULL, ključ bez „PRIPOJEN 2450: “, napomena „Razdvojeno …“;
--   - teretnica 2281 (Grupa 2 posla 2450, list UID 1700) → posao 2451, Grupa 1 (stanice 94 → 382 su stanice lista povratka – ostaju);
--   - dokumenti UID 1700 (15613–15618) → 2451; zapis TL r62:53-253476-3132-60615 → 2451, smer 1.
--  Ova skripta se pokreće tek POSLE postavljanja 3.3.11 (kod K1), inače bi noćna provera 3.3.10 ponovo spojila par.
-- Istorija „Ispravka 3.3.11 F19“. Rezervne kopije planiranje.bkp_3311_f19_* PRE transakcije. Pokretanje: Pokreni-OpSql.ps1 (proba), pa -Potvrdi.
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
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (2450, 2451) AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2451 AND StanjeGrupe1 = 'PRIPOJEN' AND PripojenPoslu = 2450)
BEGIN SELECT 'STOP: 2451 nije pripojen poslu 2450 (već razdvojeno?)' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2450 AND VrstaPosla = 'TRANZIT' AND StanjeGrupe2 = 'STIGLA' AND BrojKola2 = 28)
BEGIN SELECT 'STOP: 2450 nije u očekivanom stanju' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 2281 AND JobID = 2450 AND Grupa = 2 AND DokumentID = 15616)
BEGIN SELECT 'STOP: teretnica 2281 nije u očekivanom stanju' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID IN (2450, 2451) AND RucnoIzmenjeno = 1)
   OR EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE TeretnicaID = 2281 AND RucnoIzmenjeno = 1)
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsIstorija WHERE JobID IN (2450, 2451) AND Vreme > '2026-12-12T07:02:00' AND ISNULL(Napomena, N'') NOT LIKE N'Ispravka 3.3.11%')
BEGIN SELECT 'STOP: posle spajanja (12.12. 07:01) bilo je drugih izmena – proveriti ručno' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, BrojKola2, Neto2, Tara2, Bruto2, NHM2, PosiljalacID2, PrimalacID2, LEFT(KljucPosiljke, 60) KljucPosiljke FROM planiranje.tmpJobs WHERE ID IN (2450, 2451);
SELECT 'PRE' AS Stanje, ID, JobID, Grupa, DokumentID, StanicaOd, StanicaDo FROM planiranje.tmpTeretnica WHERE JobID IN (2450, 2451);
SELECT 'PRE' AS Stanje, ID, JobID, UID, ImeFajla FROM planiranje.tmpDokument WHERE JobID IN (2450, 2451);
SELECT 'PRE' AS Stanje, ID, JobID, Kolona, DokumentID FROM planiranje.tmpJobsPolje WHERE JobID IN (2450, 2451) AND Kolona LIKE 'TL:%';

-- rezervna kopija (van transakcije)
IF OBJECT_ID('planiranje.bkp_3311_f19_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3311_f19_tmpJobs FROM planiranje.tmpJobs WHERE ID IN (2450, 2451);
IF OBJECT_ID('planiranje.bkp_3311_f19_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_3311_f19_tmpTeretnica FROM planiranje.tmpTeretnica WHERE JobID IN (2450, 2451);
IF OBJECT_ID('planiranje.bkp_3311_f19_tmpDokument') IS NULL SELECT ID, UID, ImeFajla, JobID, TeretnicaID, Grupa INTO planiranje.bkp_3311_f19_tmpDokument FROM planiranje.tmpDokument WHERE JobID IN (2450, 2451);
IF OBJECT_ID('planiranje.bkp_3311_f19_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_3311_f19_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID IN (2450, 2451) AND Kolona LIKE 'TL:%';

BEGIN TRANSACTION;

DECLARE @n2450 nvarchar(2000) = (SELECT Napomena FROM planiranje.tmpJobs WHERE ID = 2450);
DECLARE @p int = CHARINDEX(N'Spojen sa tranzitom 2451', ISNULL(@n2450, N''));
IF @p > 0
BEGIN
    DECLARE @k int = CHARINDEX(NCHAR(10), @n2450 + NCHAR(10), @p);
    SET @n2450 = STUFF(@n2450, @p, @k - @p + 1, N'');
END
SET @n2450 = NULLIF(LTRIM(RTRIM(@n2450)), N'');
UPDATE planiranje.tmpJobs SET NHM2 = NULL, Bruto2 = NULL, BrojKola2 = NULL, Duzina2 = NULL, Neto2 = NULL, SerijaKola2 = NULL, Tara2 = NULL, PosiljalacID2 = NULL, PrimalacID2 = NULL,
       StanjeGrupe2 = 'NIJE_POTREBNA', Napomena = LEFT(ISNULL(@n2450 + NCHAR(10), N'') + N'Razdvojeno od tranzita 2451 (ispravka 3.3.11 F19): razmak prolaza 418 dana > 60 (odluka korisnika 12.12.) – samo predlog para', 2000),
       Izmenjeno = @Sad
WHERE ID = 2450;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (2450, 'StanjeGrupe2', 'STIGLA', 'NIJE_POTREBNA', 'PAR_GRUPA', N'Ispravka 3.3.11 F19 (K1, #154): razdvojeno od tranzita 2451 – razmak 418 dana > 60 (odluka 12.12. 11:12); kolone grupe 2 vraćene na stanje pre 12.12.2026 07:01 (prazne)', @Sad);

UPDATE planiranje.tmpJobs SET StanjeGrupe1 = 'STIGLA', StanjeGrupe2 = 'NIJE_POTREBNA', PripojenPoslu = NULL,
       KljucPosiljke = CASE WHEN KljucPosiljke LIKE N'PRIPOJEN 2450: %' THEN SUBSTRING(KljucPosiljke, LEN(N'PRIPOJEN 2450: ') + 2, 200) ELSE KljucPosiljke END,
       Napomena = LEFT(N'Razdvojeno od posla 2450 (ispravka 3.3.11 F19): razmak prolaza 418 dana > 60 (odluka korisnika 12.12.) – par tranzita je samo predlog'
                  + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenjeno = @Sad
WHERE ID = 2451;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (2451, 'StanjeGrupe1', 'PRIPOJEN', 'STIGLA', 'PAR_GRUPA', N'Ispravka 3.3.11 F19 (K1, #154): razdvojeno od 2450 – razmak 418 dana > 60 (odluka 12.12. 11:12); teretnica 2281, dokumenti UID 1700 i zapis TL vraćeni', @Sad);

UPDATE planiranje.tmpTeretnica SET JobID = 2451, Grupa = 1 WHERE ID = 2281 AND JobID = 2450;
UPDATE planiranje.tmpDokument SET JobID = 2451 WHERE JobID = 2450 AND UID = 1700 AND ID BETWEEN 15613 AND 15618;
UPDATE planiranje.tmpJobsPolje SET JobID = 2451, TekstIzDokumenta = REPLACE(TekstIzDokumenta, N'"sm":2,', N'"sm":1,')
WHERE JobID = 2450 AND TeretnicaID IS NULL AND Kolona = N'TL:r62:53-253476-3132-60615';

-- POSLE + provera
SELECT 'POSLE' AS Stanje, ID, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, BrojKola1, BrojKola2, Neto2, Tara2, Bruto2, NHM2, LEFT(KljucPosiljke, 60) KljucPosiljke FROM planiranje.tmpJobs WHERE ID IN (2450, 2451);
SELECT 'POSLE' AS Stanje, ID, JobID, Grupa, DokumentID, StanicaOd, StanicaDo FROM planiranje.tmpTeretnica WHERE JobID IN (2450, 2451);
SELECT 'POSLE' AS Stanje, JobID, COUNT(*) Dokumenata FROM planiranje.tmpDokument WHERE JobID IN (2450, 2451) GROUP BY JobID;
SELECT 'POSLE' AS Stanje, ID, JobID, Kolona, CHARINDEX(N'"sm":1,', TekstIzDokumenta) Sm1 FROM planiranje.tmpJobsPolje WHERE JobID IN (2450, 2451) AND Kolona LIKE 'TL:%';

DECLARE @Greske TABLE (Opis nvarchar(200));
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2451 AND StanjeGrupe1 = 'STIGLA' AND PripojenPoslu IS NULL AND KljucPosiljke = N'r62:53-253476-3132-60615') INSERT @Greske VALUES (N'2451 nije vraćen');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2450 AND StanjeGrupe2 = 'NIJE_POTREBNA' AND BrojKola2 IS NULL AND Neto2 IS NULL) INSERT @Greske VALUES (N'2450 grupa 2 nije vraćena');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 2281 AND JobID = 2451 AND Grupa = 1) INSERT @Greske VALUES (N'teretnica 2281 nije na 2451');
IF (SELECT COUNT(*) FROM planiranje.tmpDokument WHERE JobID = 2451) <> 6 INSERT @Greske VALUES (N'2451 nema 6 dokumenata');
IF (SELECT COUNT(*) FROM planiranje.tmpDokument WHERE JobID = 2450) <> 8 INSERT @Greske VALUES (N'2450 nema 8 dokumenata');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 2451 AND Kolona = N'TL:r62:53-253476-3132-60615' AND TekstIzDokumenta NOT LIKE N'%"sm":2,%') INSERT @Greske VALUES (N'zapis TL nije vraćen na 2451 (smer 1)');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID = 2450 AND Grupa = 2) INSERT @Greske VALUES (N'2450 još ima teretnicu grupe 2');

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
