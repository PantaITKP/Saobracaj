-- Ispravka 3.8.0, B1 (M6): nevezani događaji šatla Novi Sad – Herne (SAD-HER / HER-SAD N) vezuju se za posao svoje oznake – isto pravilo kao kod 3.8.0
-- (UpisUBazu.PosaoSatla): oznaka iz rečenice događaja = referenca posla ili oznaka teretnice grupe („Novi Sad-Herne 92“); pripojen posao → posao kome je pripojen;
-- sve oznake rečenice → tačno jedan posao; grupa HER-SAD = 1 (dolazak), SAD-HER = 2 (odlazak). Spisak (40 događaja) je izračunat 22.12. 18:56 iz baze (Claude 3.8.0).
-- Menja samo planiranje.tmpJobsDogadjaj (JobID, Grupa) – polja posla (ETA) se ne menjaju. Rezervna kopija: planiranje.bkp_380_B1_tmpJobsDogadjaj.
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.0';
DECLARE @Veze TABLE (DogadjajID int PRIMARY KEY, JobID int, Grupa tinyint NULL, Oznaka nvarchar(40));
INSERT @Veze VALUES
(5712, 1858, 1, N'HERSAD86'),
(5713, 1858, 1, N'HERSAD86'),
(5714, 1858, 1, N'HERSAD86'),
(5715, 1937, 2, N'SADHER85'),
(5716, 1937, 2, N'SADHER85'),
(5888, 1858, 2, N'SADHER86'),
(5945, 1858, 2, N'SADHER86'),
(8041, 1858, 2, N'SADHER86'),
(8042, 1858, 2, N'SADHER86'),
(8046, 1858, 2, N'SADHER86'),
(8076, 3481, 1, N'HERSAD89'),
(8749, 3481, 2, N'SADHER89'),
(9455, 3710, 1, N'HERSAD91'),
(9459, 2023, 1, N'HERSAD87'),
(9466, 3481, 2, N'SADHER89'),
(10787, 2023, 2, N'SADHER88'),
(10788, 4550, 1, N'HERSAD92'),
(10789, 4550, 1, N'HERSAD92'),
(10790, 4550, 1, N'HERSAD92'),
(10791, 3481, 2, N'SADHER89'),
(10792, 3481, 2, N'SADHER89'),
(10793, 5105, 1, N'HERSAD93'),
(10971, 5105, 1, N'HERSAD93'),
(10972, 4550, 1, N'HERSAD92'),
(12156, 3710, 1, N'HERSAD91'),
(12160, 3710, 2, N'SADHER92'),
(12180, 3710, 2, N'SADHER92'),
(12429, 3710, 2, N'SADHER92'),
(12430, 3710, 2, N'SADHER92'),
(13331, 3710, 2, N'SADHER92'),
(13332, 3710, 2, N'SADHER92'),
(13333, 3710, 2, N'SADHER92'),
(13822, 4550, 2, N'SADHER93'),
(14977, 5105, 2, N'SADHER94'),
(15569, 7554, 1, N'HERSAD95'),
(15581, 5105, 2, N'SADHER94'),
(15798, 8647, 1, N'HERSAD96'),
(15799, 8647, 1, N'HERSAD96'),
(15800, 5105, 2, N'SADHER94'),
(15801, 5105, 2, N'SADHER94');

IF OBJECT_ID('planiranje.bkp_380_B1_tmpJobsDogadjaj') IS NULL
    SELECT e.* INTO planiranje.bkp_380_B1_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj e WHERE e.ID IN (SELECT DogadjajID FROM @Veze);

DECLARE @pre int = (SELECT COUNT(*) FROM planiranje.tmpJobsDogadjaj WHERE JobID IS NOT NULL);
DECLARE @uk int = (SELECT COUNT(*) FROM planiranje.tmpJobsDogadjaj);
SELECT N'PRE' Stanje, @uk Ukupno, @pre Vezani, CAST(100.0 * @pre / NULLIF(@uk, 0) AS decimal(5, 1)) Procenat;

BEGIN TRANSACTION;
UPDATE e SET JobID = v.JobID, Grupa = v.Grupa
FROM planiranje.tmpJobsDogadjaj e JOIN @Veze v ON v.DogadjajID = e.ID
JOIN planiranje.tmpJobs j ON j.ID = v.JobID AND j.PripojenPoslu IS NULL
WHERE e.JobID IS NULL;
DECLARE @n int = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT v.JobID, NULL, N'Dogadjaj', NULL, CONVERT(nvarchar(20), v.DogadjajID), e.DokumentID, 'ISPRAVKA', @V + N' (B1, M6): događaj šatla ' + v.Oznaka + N' vezan po oznaci iz rečenice', SYSDATETIME(), 'Agent'
FROM @Veze v JOIN planiranje.tmpJobsDogadjaj e ON e.ID = v.DogadjajID AND e.JobID = v.JobID;

DECLARE @posle int = (SELECT COUNT(*) FROM planiranje.tmpJobsDogadjaj WHERE JobID IS NOT NULL);
SELECT N'POSLE' Stanje, @uk Ukupno, @posle Vezani, CAST(100.0 * @posle / NULLIF(@uk, 0) AS decimal(5, 1)) Procenat, @n Vezano;
DECLARE @Greske TABLE (Opis nvarchar(400));
IF @n < 40 - 5 INSERT @Greske VALUES (N'vezano manje od očekivanog: ' + CONVERT(nvarchar(10), @n));
IF @posle - @pre <> @n INSERT @Greske VALUES (N'razlika vezanih ≠ broj izmena');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsDogadjaj e JOIN @Veze v ON v.DogadjajID = e.ID JOIN planiranje.tmpJobs j ON j.ID = e.JobID WHERE j.PripojenPoslu IS NOT NULL)
    INSERT @Greske VALUES (N'događaj vezan za pripojen posao');
IF EXISTS (SELECT 1 FROM @Greske) SELECT * FROM @Greske;
IF EXISTS (SELECT 1 FROM @Greske) BEGIN ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
