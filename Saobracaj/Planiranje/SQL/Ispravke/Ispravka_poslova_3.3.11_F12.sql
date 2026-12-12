-- Ispravka_poslova_3.3.11_F12.sql – CimProvera 3.3.11 (PROMPT_v3.3.11 V11 / F12; COMMIT dozvoljen promptom kada proba prođe).
--  V11: posao 3484 (CUV Vreoci → Malaszewicze, r62 72-152504-3212-172800): svih 6 CUV-ova (UID 2187, 2336, 2346, 2554, 3064) imaju ISTI pun r62 – isti list
--  (#139), pa NOVA_VERZIJA sme da menja polja. PredajeOperateruID se menjao 1643 → 1641 → 1692 → 1641 zbog šifarnika: dokument kaže „CER HU UIC 3085“,
--  RICS 3085 = CER CO (Central European Railway, HU), a u Partnerji je UIC 3085 upisan na 1641 „CER Slovakia a.s.“ (RICS CER Slovakia je 3250).
--  Ispravno je 1692 CER Hungary. Šifarnik (UIC na 1641/1692) menja korisnik – navedeno u izveštaju 3.3.11. Ručno menjano polje se ne dira.
-- Rezervne kopije planiranje.bkp_3311_f12_* PRE transakcije.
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

IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3484 AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3484 AND PredajeOperateruID = 1641)
BEGIN SELECT 'STOP: 3484 nije u očekivanom stanju (PredajeOperateruID nije 1641)' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 3484 AND TeretnicaID IS NULL AND Kolona = 'PredajeOperateruID' AND (RucnoIzmenjeno = 1 OR ISNULL(Izmenio, N'') NOT IN (N'', N'CimProvera')))
BEGIN SELECT 'STOP: PredajeOperateruID ručno menjan' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM dbo.Partnerji WHERE PaSifra = 1692 AND PaNaziv = N'CER Hungary')
BEGIN SELECT 'STOP: 1692 nije CER Hungary' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, PredajeOperateruID, UputnaID, Stanica3ID FROM planiranje.tmpJobs WHERE ID = 3484;
SELECT 'PRE' AS Stanje, ID, Kolona, Vrednost, Pouzdanost, LEFT(TekstIzDokumenta, 120) Tekst FROM planiranje.tmpJobsPolje WHERE JobID = 3484 AND TeretnicaID IS NULL AND Kolona = 'PredajeOperateruID';

IF OBJECT_ID('planiranje.bkp_3311_f12_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3311_f12_tmpJobs FROM planiranje.tmpJobs WHERE ID = 3484;
IF OBJECT_ID('planiranje.bkp_3311_f12_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_3311_f12_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID = 3484 AND TeretnicaID IS NULL AND Kolona = 'PredajeOperateruID';

BEGIN TRANSACTION;

UPDATE planiranje.tmpJobs SET PredajeOperateruID = 1692, Izmenjeno = @Sad WHERE ID = 3484 AND PredajeOperateruID = 1641;
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1692', Pouzdanost = 90, Kandidati = N'1692 CER Hungary (HU) – „CER HU UIC 3085“, RICS 3085 = CER CO HU (ispravka 3.3.11 F12)', Izmenjeno = @Sad
WHERE JobID = 3484 AND TeretnicaID IS NULL AND Kolona = 'PredajeOperateruID' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (3484, 'PredajeOperateruID', '1641', '1692', 'IZRACUNATO', N'Ispravka 3.3.11 F12 (V11): isti list (isti pun r62); „CER HU UIC 3085“ = CER Hungary – u Partnerji je UIC 3085 pogrešno na 1641 CER Slovakia (RICS 3250) – šifarnik proveriti', @Sad);

SELECT 'POSLE' AS Stanje, ID, PredajeOperateruID, UputnaID, Stanica3ID FROM planiranje.tmpJobs WHERE ID = 3484;
SELECT 'POSLE' AS Stanje, ID, Kolona, Vrednost, Pouzdanost, Kandidati FROM planiranje.tmpJobsPolje WHERE JobID = 3484 AND TeretnicaID IS NULL AND Kolona = 'PredajeOperateruID';

DECLARE @Greske TABLE (Opis nvarchar(200));
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3484 AND PredajeOperateruID = 1692 AND UputnaID = 1166 AND Stanica3ID = 329) INSERT @Greske VALUES (N'3484 PredajeOperateruID nije 1692 ili su se menjala druga polja');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 3484 AND TeretnicaID IS NULL AND Kolona = 'PredajeOperateruID' AND Vrednost = N'1692') INSERT @Greske VALUES (N'polje PredajeOperateruID nije 1692');
IF (SELECT COUNT(*) FROM planiranje.tmpJobsIstorija WHERE JobID = 3484 AND Napomena LIKE N'Ispravka 3.3.11 F12%') <> 1 INSERT @Greske VALUES (N'istorija F12 nije tačno jedan red');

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
