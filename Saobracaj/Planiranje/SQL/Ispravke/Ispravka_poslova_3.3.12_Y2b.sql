-- Ispravka_poslova_3.3.12_Y2b.sql – CimProvera 3.3.12 (dopuna Y2 posle code-review): zapis TL r62 posla 3702 nosi sirovi r25 „m25“:[13375000]
--  (×10 od r25 = neto 1.337.500 kg, „ne“:1337500.0). Kasnija provera r25 ↔ neto bi dala lažno INTERNO – m25 se ispravlja na [1337500].
-- Rezervna kopija planiranje.bkp_3312_y2b_tmpJobsPolje PRE transakcije.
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

IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 3702 AND TeretnicaID IS NULL AND Kolona = N'TL:r62:22-382507-0022-151076' AND TekstIzDokumenta LIKE N'%"m25":[[]13375000]%' AND TekstIzDokumenta LIKE N'%"ne":1337500.0%')
BEGIN SELECT 'STOP: zapis TL 3702 nije u očekivanom stanju' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, Kolona, RIGHT(TekstIzDokumenta, 160) Tekst FROM planiranje.tmpJobsPolje WHERE JobID = 3702 AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%';
IF OBJECT_ID('planiranje.bkp_3312_y2b_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_3312_y2b_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID = 3702 AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%';

BEGIN TRANSACTION;
UPDATE planiranje.tmpJobsPolje SET TekstIzDokumenta = REPLACE(TekstIzDokumenta, N'"m25":[13375000]', N'"m25":[1337500]'), Izmenjeno = @Sad
WHERE JobID = 3702 AND TeretnicaID IS NULL AND Kolona = N'TL:r62:22-382507-0022-151076';
SELECT 'POSLE' AS Stanje, ID, Kolona, RIGHT(TekstIzDokumenta, 160) Tekst FROM planiranje.tmpJobsPolje WHERE JobID = 3702 AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%';

DECLARE @Greske TABLE (Opis nvarchar(200));
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 3702 AND TeretnicaID IS NULL AND Kolona = N'TL:r62:22-382507-0022-151076' AND TekstIzDokumenta LIKE N'%"m25":[[]1337500]%' AND TekstIzDokumenta LIKE N'%"n4":"1201"%') INSERT @Greske VALUES (N'm25 nije [1337500]');
IF (SELECT COUNT(*) FROM planiranje.tmpJobsPolje WHERE JobID = 3702 AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%') <> 1 INSERT @Greske VALUES (N'zapisa TL nije 1');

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
