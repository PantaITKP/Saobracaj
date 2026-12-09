-- OP_931 – CimProvera 3.3.7 (A3 i K2, prompt 8.12.):
--   A3: PripojenPoslu (int, NULL) – posao pripojen drugom poslu (spajanje para) se ne briše: StanjeGrupe1/2 = 'PRIPOJEN', a ova kolona čuva ID posla
--       kome je pripojen. Agent ga više ne nudi za spajanje, vezivanje spiskova ni događaja; forma ga prikazuje kao „pripojen poslu X“.
--   K2: ETA1 / ETA2 (datetime2, NULL) – ETA pravac 1 (dolazak, grupa 1) i ETA pravac 2 (odlazak, grupa 2), po srpskom vremenu.
-- Menja SAMO privremenu tabelu planiranje.tmpJobs (nove kolone NULL); postojeći podaci se ne diraju, pa rezervna kopija nije potrebna.
-- Ništa se ne briše (ni kolona ETA na relaciji). Sme da se pokrene ponovo. Agent bez ovih kolona radi kao ranije.
-- SQL Server 2008 R2 (compat 80).
-- Pokretanje:  sqlcmd -S 192.168.1.6\SQLEXPRESS2008K -d Perftech_Beograd -f 65001 -i OP_931_tmp_Pripojen_ETA.sql
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

IF COL_LENGTH('planiranje.tmpJobs', 'PripojenPoslu') IS NULL ALTER TABLE planiranje.tmpJobs ADD PripojenPoslu int NULL;
IF COL_LENGTH('planiranje.tmpJobs', 'ETA1') IS NULL ALTER TABLE planiranje.tmpJobs ADD ETA1 datetime2(0) NULL;
IF COL_LENGTH('planiranje.tmpJobs', 'ETA2') IS NULL ALTER TABLE planiranje.tmpJobs ADD ETA2 datetime2(0) NULL;

COMMIT TRANSACTION;

SELECT 'tmpJobs.PripojenPoslu' AS Stavka, COL_LENGTH('planiranje.tmpJobs', 'PripojenPoslu') AS Duzina
UNION ALL SELECT 'tmpJobs.ETA1', COL_LENGTH('planiranje.tmpJobs', 'ETA1')
UNION ALL SELECT 'tmpJobs.ETA2', COL_LENGTH('planiranje.tmpJobs', 'ETA2');
