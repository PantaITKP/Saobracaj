-- OP_929 – CimProvera 3.3.6 (M i O, odluke korisnika 5.12.):
--   M: IzmenjenoPosleNajave1 / IzmenjenoPosleNajave2 (datetime2, NULL) – vreme kada je agent ažurirao grupu posla koja je već prebačena u najavu
--      (NajavaID1 / NajavaID2). Oznaka ostaje dok korisnik na formi tmpJobs ne potvrdi „Najava usklađena“ (forma vraća NULL i upisuje istoriju).
--   O: NapomenaKorisnika1 / NapomenaKorisnika2 (nvarchar(1000), NULL) – napomena korisnika po grupi; agent ih NIKAD ne piše.
-- Menja SAMO privremenu tabelu planiranje.tmpJobs (nove kolone NULL); postojeći podaci se ne diraju, pa rezervna kopija nije potrebna.
-- Sme da se pokrene ponovo. Agent bez ovih kolona radi kao ranije (oznaka samo u istoriji i INTERNO poruci).
-- SQL Server 2008 R2 (compat 80).
-- Pokretanje:  sqlcmd -S 192.168.1.6\SQLEXPRESS2008K -d Perftech_Beograd -f 65001 -i OP_929_tmp_PosleNajave_Napomena.sql
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

IF COL_LENGTH('planiranje.tmpJobs', 'IzmenjenoPosleNajave1') IS NULL ALTER TABLE planiranje.tmpJobs ADD IzmenjenoPosleNajave1 datetime2(0) NULL;
IF COL_LENGTH('planiranje.tmpJobs', 'IzmenjenoPosleNajave2') IS NULL ALTER TABLE planiranje.tmpJobs ADD IzmenjenoPosleNajave2 datetime2(0) NULL;
IF COL_LENGTH('planiranje.tmpJobs', 'NapomenaKorisnika1') IS NULL ALTER TABLE planiranje.tmpJobs ADD NapomenaKorisnika1 nvarchar(1000) NULL;
IF COL_LENGTH('planiranje.tmpJobs', 'NapomenaKorisnika2') IS NULL ALTER TABLE planiranje.tmpJobs ADD NapomenaKorisnika2 nvarchar(1000) NULL;

COMMIT TRANSACTION;

SELECT 'tmpJobs.IzmenjenoPosleNajave1' AS Stavka, COL_LENGTH('planiranje.tmpJobs', 'IzmenjenoPosleNajave1') AS Duzina
UNION ALL SELECT 'tmpJobs.IzmenjenoPosleNajave2', COL_LENGTH('planiranje.tmpJobs', 'IzmenjenoPosleNajave2')
UNION ALL SELECT 'tmpJobs.NapomenaKorisnika1', COL_LENGTH('planiranje.tmpJobs', 'NapomenaKorisnika1')
UNION ALL SELECT 'tmpJobs.NapomenaKorisnika2', COL_LENGTH('planiranje.tmpJobs', 'NapomenaKorisnika2');
