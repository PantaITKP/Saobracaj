-- Ispravka 3.8.1, B3 (N63): voz SURC017 (Gdynia Port – Subotica – Surčin, 36× HB, ETA Subotica 26.12.2026) dobija posao iz najave i svoje događaje.
-- Izvor: ponovna obrada mailova UID 3916 i 3933 (--proveri-folder --zadrzi, Izvor 'Provera') programom 3.8.1 – posao prelazi u Izvor 'Agent'.
-- Pre pokretanja: u bazi je tačno jedan Provera posao iz najave sa Stanicom2 332 (Surčin). Događaji 13839–13841 i 16134 (Izvor Agent) vezuju se za njega.
-- Menja samo šemu planiranje. Rezervne kopije: planiranje.bkp_381_B3_tmpJobs (Provera red pre izmene) i planiranje.bkp_381_B3_tmpJobsDogadjaj.
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(60) = N'Ispravka 3.8.1 (B3, N63): voz SURC017, mailovi 3916/3933';
DECLARE @Greske TABLE (Opis nvarchar(400));
DECLARE @Dog TABLE (ID int PRIMARY KEY);
INSERT @Dog VALUES (13839), (13840), (13841), (16134);
DECLARE @br int = (SELECT COUNT(*) FROM planiranje.tmpJobs WHERE Izvor = 'Provera' AND Stanica2ID = 332 AND KljucPosiljke LIKE N'najava:332|%' AND PripojenPoslu IS NULL);
DECLARE @J int = (SELECT MAX(ID) FROM planiranje.tmpJobs WHERE Izvor = 'Provera' AND Stanica2ID = 332 AND KljucPosiljke LIKE N'najava:332|%' AND PripojenPoslu IS NULL);
IF @br <> 1 INSERT @Greske VALUES (N'Provera poslova iz najave za Surčin: ' + CONVERT(nvarchar(10), @br) + N', očekivano 1');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs a JOIN planiranje.tmpJobs p ON p.ID = @J AND a.KljucPosiljke = p.KljucPosiljke WHERE a.Izvor = 'Agent')
    INSERT @Greske VALUES (N'posao iz iste najave već postoji (Izvor Agent)');
IF (SELECT COUNT(*) FROM planiranje.tmpJobsDogadjaj e JOIN @Dog d ON d.ID = e.ID WHERE e.JobID IS NULL AND e.Izvor = 'Agent') <> 4 INSERT @Greske VALUES (N'događaji 13839–13841 i 16134 nisu više nevezani');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID = @J) INSERT @Greske VALUES (N'posao iz najave ima teretnicu – nije očekivano');
IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; SELECT N'GREŠKA – ništa nije menjano' Rezultat; RETURN; END

IF OBJECT_ID('planiranje.bkp_381_B3_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_381_B3_tmpJobs FROM planiranje.tmpJobs WHERE ID = @J;
IF OBJECT_ID('planiranje.bkp_381_B3_tmpJobsDogadjaj') IS NULL SELECT e.* INTO planiranje.bkp_381_B3_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj e WHERE e.JobID = @J OR e.ID IN (SELECT ID FROM @Dog);
SELECT N'PRE' Stanje, ID, Izvor, KljucPosiljke, Status, Stanica1ID, Stanica2ID, BrojKola1, Duzina1, ETA1, ETD, StanjeGrupe1 FROM planiranje.tmpJobs WHERE ID = @J;

BEGIN TRANSACTION;
-- isti događaji već postoje kao Izvor Agent (13839–13841, 16134)
DELETE FROM planiranje.tmpJobsDogadjaj WHERE JobID = @J AND Izvor = 'Provera';
DECLARE @obrisano int = @@ROWCOUNT;
-- probni dokumenti ne ostaju uz posao Agenta (brišu se pri sledećoj proveri)
UPDATE h SET DokumentID = NULL FROM planiranje.tmpJobsIstorija h JOIN planiranje.tmpDokument d ON d.ID = h.DokumentID WHERE h.JobID = @J AND d.Izvor = 'Provera';
UPDATE f SET DokumentID = NULL FROM planiranje.tmpJobsPolje f JOIN planiranje.tmpDokument d ON d.ID = f.DokumentID WHERE f.JobID = @J AND d.Izvor = 'Provera';
UPDATE d SET JobID = NULL FROM planiranje.tmpDokument d WHERE d.JobID = @J AND d.Izvor = 'Provera';
UPDATE j SET Izvor = 'Agent', PoslednjiDokumentID = CASE WHEN d.Izvor = 'Provera' THEN NULL ELSE j.PoslednjiDokumentID END
FROM planiranje.tmpJobs j LEFT JOIN planiranje.tmpDokument d ON d.ID = j.PoslednjiDokumentID WHERE j.ID = @J;
UPDATE planiranje.tmpJobsIstorija SET Izvor = 'Agent' WHERE JobID = @J;
UPDATE planiranje.tmpJobsPolje SET Izvor = 'Agent' WHERE JobID = @J;
UPDATE e SET JobID = @J, Grupa = 1 FROM planiranje.tmpJobsDogadjaj e JOIN @Dog d ON d.ID = e.ID WHERE e.JobID IS NULL;
DECLARE @n int = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT @J, NULL, N'Dogadjaj', NULL, CONVERT(nvarchar(20), ID), NULL, 'ISPRAVKA', @V, SYSDATETIME(), 'Agent' FROM @Dog;

IF @n <> 4 INSERT @Greske VALUES (N'vezano događaja ' + CONVERT(nvarchar(10), @n) + N', očekivano 4');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsDogadjaj WHERE JobID = @J AND Izvor <> 'Agent') OR EXISTS (SELECT 1 FROM planiranje.tmpJobsIstorija WHERE JobID = @J AND Izvor <> 'Agent')
   OR EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = @J AND Izvor <> 'Agent') INSERT @Greske VALUES (N'uz posao su ostali probni redovi');
SELECT N'POSLE' Stanje, j.ID, j.Izvor, j.KljucPosiljke, j.Stanica2ID, j.BrojKola1, j.ETA1, @obrisano ObrisanoProbnihDogadjaja, @n VezanoDogadjaja FROM planiranje.tmpJobs j WHERE j.ID = @J;
IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
