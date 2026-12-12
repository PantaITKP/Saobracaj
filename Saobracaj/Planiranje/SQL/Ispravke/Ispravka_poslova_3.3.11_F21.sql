-- Ispravka_poslova_3.3.11_F21.sql – CimProvera 3.3.11 (PROMPT_v3.3.11 T4 / F21; COMMIT dozvoljen promptom kada proba prođe).
--  T4: posao 4934 (UID 3291, 11.12., voz 009NISBAR26, Niš → Bar): uputna „Industrijski kolosek luke Bar … MONTENEGRO“ je 27 Bar (MNE) po pravilu tačne reči
--  (0,92 – iznad praga 0,88), ali ju je sito „samo približno ime“ (0,95, v3.2.6 B2) odbacilo, pa je UputnaID ostao prazan. Ispravljeno u kodu 3.3.11
--  (Pogodak.Osnov = TacnaRec). Upisuje se UputnaID = 27 samo ako je prazan i polje nije ručno menjano (zaštita). Istorija „Ispravka 3.3.11 F21“.
-- Rezervne kopije planiranje.bkp_3311_f21_* PRE transakcije.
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

IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4934 AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4934 AND UputnaID IS NULL AND OtpravnaID = 225)
BEGIN SELECT 'STOP: 4934 nije u očekivanom stanju (UputnaID već upisan?)' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 4934 AND TeretnicaID IS NULL AND Kolona = 'UputnaID' AND (RucnoIzmenjeno = 1 OR ISNULL(Izmenio, N'') NOT IN (N'', N'CimProvera')))
BEGIN SELECT 'STOP: UputnaID ručno menjan' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice WHERE ID = 27 AND Naziv = N'Bar' AND Drzava = N'MNE')
BEGIN SELECT 'STOP: stanica 27 nije Bar (MNE)' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, OtpravnaID, UputnaID, Stanica2ID, Stanica3ID FROM planiranje.tmpJobs WHERE ID = 4934;
SELECT 'PRE' AS Stanje, ID, Kolona, Vrednost, Pouzdanost, LEFT(TekstIzDokumenta, 120) Tekst FROM planiranje.tmpJobsPolje WHERE JobID = 4934 AND TeretnicaID IS NULL AND Kolona = 'UputnaID';

IF OBJECT_ID('planiranje.bkp_3311_f21_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3311_f21_tmpJobs FROM planiranje.tmpJobs WHERE ID = 4934;
IF OBJECT_ID('planiranje.bkp_3311_f21_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_3311_f21_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID = 4934 AND TeretnicaID IS NULL AND Kolona = 'UputnaID';

BEGIN TRANSACTION;

UPDATE planiranje.tmpJobs SET UputnaID = 27, Izmenjeno = @Sad WHERE ID = 4934 AND UputnaID IS NULL;
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'27', Pouzdanost = 92, Kandidati = N'27 Bar (MNE) 0.92 – tačna reč „BAR“ uz državu MONTENEGRO (ispravka 3.3.11 F21)', Izmenjeno = @Sad
WHERE JobID = 4934 AND TeretnicaID IS NULL AND Kolona = 'UputnaID' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (4934, 'UputnaID', NULL, '27', 'IZRACUNATO', N'Ispravka 3.3.11 F21 (T4): „Industrijski kolosek luke Bar … MONTENEGRO“ → 27 Bar (MNE) 0,92 po pravilu tačne reči uz državu; sito „približno ime“ ga je pogrešno odbacilo', @Sad);

SELECT 'POSLE' AS Stanje, ID, OtpravnaID, UputnaID, Stanica2ID, Stanica3ID FROM planiranje.tmpJobs WHERE ID = 4934;
SELECT 'POSLE' AS Stanje, ID, Kolona, Vrednost, Pouzdanost, Kandidati FROM planiranje.tmpJobsPolje WHERE JobID = 4934 AND TeretnicaID IS NULL AND Kolona = 'UputnaID';

DECLARE @Greske TABLE (Opis nvarchar(200));
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4934 AND UputnaID = 27 AND OtpravnaID = 225 AND Stanica2ID = 225 AND Stanica3ID = 802) INSERT @Greske VALUES (N'4934 UputnaID nije 27 ili su se menjala druga polja');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 4934 AND TeretnicaID IS NULL AND Kolona = 'UputnaID' AND Vrednost = N'27') INSERT @Greske VALUES (N'polje UputnaID nije 27');
IF (SELECT COUNT(*) FROM planiranje.tmpJobsIstorija WHERE JobID = 4934 AND Napomena LIKE N'Ispravka 3.3.11 F21%') <> 1 INSERT @Greske VALUES (N'istorija F21 nije tačno jedan red');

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
