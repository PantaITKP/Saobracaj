-- Ispravka 3.8.1, B6 (M6): nevezani događaji vozova Gdynia Port – Surčin (Rail & Sea) vezuju se za posao svog voza.
-- Dokaz: naslov niti maila („… SURC 015“, „… (SURC016) + empty train S15“, „Surcin 558m“) i nazivi dokumenata poslova:
--   2612 = SURC015 (grupa 1 dolazak punih 02.12., grupa 2 povratak praznih S15), 5103 = SURC016 (grupa 1). SURC017 (13839–13841, 16134) – skripta B3.
-- 15844 i 15931 („ETA Sturovo“ 22.12. 23:00/23:30) su prazan S15 na povratku, a agent ih je vezao za 5103: SURC016 je tog dana već bio u Kelebiji.
-- Menja samo planiranje.tmpJobsDogadjaj (JobID, Grupa); polja poslova se ne menjaju. Rezervna kopija: planiranje.bkp_381_B6_tmpJobsDogadjaj.
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.1';
DECLARE @Veze TABLE (DogadjajID int PRIMARY KEY, JobID int, Grupa tinyint NULL, Oznaka nvarchar(40));
INSERT @Veze VALUES
(4281, 2612, 1, N'SURC015'),
(4282, 2612, 1, N'SURC015'),
(4742, 2612, 1, N'SURC015'),
(4743, 2612, 1, N'SURC015'),
(5695, 2612, 1, N'SURC015'),
(5725, 2612, 1, N'SURC015'),
(5941, 2612, 1, N'SURC015'),
(5942, 2612, 1, N'SURC015'),
(5948, 2612, 1, N'SURC015'),
(14410, 2612, 2, N'S15 prazan'),
(14411, 2612, 2, N'S15 prazan'),
(14968, 2612, 2, N'S15 prazan'),
(14972, 2612, 2, N'S15 prazan'),
(14973, 2612, 2, N'S15 prazan'),
(15588, 2612, 2, N'S15 prazan'),
(15679, 2612, 2, N'S15 prazan'),
(15710, 2612, 2, N'S15 prazan'),
(10371, 2612, 2, N'S15 prazan'),
(10413, 2612, 2, N'S15 prazan'),
(14434, 5103, 1, N'SURC016'),
(14458, 5103, 1, N'SURC016'),
(14499, 5103, 1, N'SURC016'),
(14966, 5103, 1, N'SURC016'),
(15572, 5103, 1, N'SURC016'),
(15574, 5103, 1, N'SURC016'),
(15575, 5103, 1, N'SURC016'),
(11510, 5103, 1, N'SURC016'),
(11513, 5103, 1, N'SURC016'),
(9497, 5103, 1, N'SURC016');
DECLARE @Premesti TABLE (DogadjajID int PRIMARY KEY, Stari int, JobID int, Grupa tinyint);
INSERT @Premesti VALUES (15844, 5103, 2612, 2), (15931, 5103, 2612, 2);

IF OBJECT_ID('planiranje.bkp_381_B6_tmpJobsDogadjaj') IS NULL
    SELECT e.* INTO planiranje.bkp_381_B6_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj e
    WHERE e.ID IN (SELECT DogadjajID FROM @Veze) OR e.ID IN (SELECT DogadjajID FROM @Premesti);

DECLARE @pre int = (SELECT COUNT(*) FROM planiranje.tmpJobsDogadjaj WHERE JobID IS NOT NULL);
DECLARE @uk int = (SELECT COUNT(*) FROM planiranje.tmpJobsDogadjaj);
SELECT N'PRE' Stanje, @uk Ukupno, @pre Vezani, CAST(100.0 * @pre / NULLIF(@uk, 0) AS decimal(5, 1)) Procenat;

BEGIN TRANSACTION;
UPDATE e SET JobID = v.JobID, Grupa = v.Grupa
FROM planiranje.tmpJobsDogadjaj e JOIN @Veze v ON v.DogadjajID = e.ID
JOIN planiranje.tmpJobs j ON j.ID = v.JobID AND j.PripojenPoslu IS NULL AND j.Izvor = 'Agent'
WHERE e.JobID IS NULL;
DECLARE @n int = @@ROWCOUNT;
UPDATE e SET JobID = p.JobID, Grupa = p.Grupa
FROM planiranje.tmpJobsDogadjaj e JOIN @Premesti p ON p.DogadjajID = e.ID AND e.JobID = p.Stari;
DECLARE @p int = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT v.JobID, NULL, N'Dogadjaj', NULL, CONVERT(nvarchar(20), v.DogadjajID), e.DokumentID, 'ISPRAVKA', @V + N' (B6, M6): događaj voza ' + v.Oznaka + N' vezan po oznaci voza u naslovu niti', SYSDATETIME(), 'Agent'
FROM @Veze v JOIN planiranje.tmpJobsDogadjaj e ON e.ID = v.DogadjajID AND e.JobID = v.JobID
UNION ALL
SELECT p.JobID, NULL, N'Dogadjaj', CONVERT(nvarchar(20), p.Stari), CONVERT(nvarchar(20), p.DogadjajID), e.DokumentID, 'ISPRAVKA', @V + N' (B6): događaj praznog S15 premešten sa posla 5103 (SURC016)', SYSDATETIME(), 'Agent'
FROM @Premesti p JOIN planiranje.tmpJobsDogadjaj e ON e.ID = p.DogadjajID AND e.JobID = p.JobID;

DECLARE @posle int = (SELECT COUNT(*) FROM planiranje.tmpJobsDogadjaj WHERE JobID IS NOT NULL);
SELECT N'POSLE' Stanje, @uk Ukupno, @posle Vezani, CAST(100.0 * @posle / NULLIF(@uk, 0) AS decimal(5, 1)) Procenat, @n Vezano, @p Premesteno;
DECLARE @Greske TABLE (Opis nvarchar(400));
IF @n <> 29 INSERT @Greske VALUES (N'vezano ' + CONVERT(nvarchar(10), @n) + N', očekivano 29');
IF @p <> 2 INSERT @Greske VALUES (N'premešteno ' + CONVERT(nvarchar(10), @p) + N', očekivano 2');
IF @posle - @pre <> @n INSERT @Greske VALUES (N'razlika vezanih ≠ broj izmena');
IF EXISTS (SELECT 1 FROM @Greske) SELECT * FROM @Greske;
IF EXISTS (SELECT 1 FROM @Greske) BEGIN ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
