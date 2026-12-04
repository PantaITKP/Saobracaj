-- OP_928 – CimProvera 3.3.0 (H3, nacrt 3.2.8 tačka 3a): pošiljalac (r1; K501 r10) i primalac (r4; K501 r16) po grupi posla.
-- Menja SAMO privremenu tabelu planiranje.tmpJobs (nove kolone NULL); podaci se ne diraju. Sme da se pokrene ponovo.
--   PosiljalacID1 / PrimalacID1 – grupa 1 (dolazak / tranzit / domaći), PosiljalacID2 / PrimalacID2 – grupa 2 (odlazak); vrednost = dbo.Partnerji.PaSifra
--   (bez spoljnog ključa – dbo se ne menja). Agent bez ovih kolona radi kao ranije (kolone se upisuju samo kada postoje).
-- Ručno dugme „Prebaci u najavu“ (forma tmpJobs) koristi ove kolone za @Posiljalac / @Primalac; prazno → kao ranije.
-- SQL Server 2008 R2 (compat 80).
-- Pokretanje (sysadmin):  sqlcmd -S 192.168.1.6\SQLEXPRESS2008K -d Perftech_Beograd -f 65001 -i OP_928_tmp_Posiljalac_Primalac.sql
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

IF COL_LENGTH('planiranje.tmpJobs', 'PosiljalacID1') IS NULL ALTER TABLE planiranje.tmpJobs ADD PosiljalacID1 int NULL;
IF COL_LENGTH('planiranje.tmpJobs', 'PosiljalacID2') IS NULL ALTER TABLE planiranje.tmpJobs ADD PosiljalacID2 int NULL;
IF COL_LENGTH('planiranje.tmpJobs', 'PrimalacID1') IS NULL ALTER TABLE planiranje.tmpJobs ADD PrimalacID1 int NULL;
IF COL_LENGTH('planiranje.tmpJobs', 'PrimalacID2') IS NULL ALTER TABLE planiranje.tmpJobs ADD PrimalacID2 int NULL;

COMMIT TRANSACTION;

SELECT 'tmpJobs.PosiljalacID1' AS Stavka, COL_LENGTH('planiranje.tmpJobs', 'PosiljalacID1') AS Duzina
UNION ALL SELECT 'tmpJobs.PosiljalacID2', COL_LENGTH('planiranje.tmpJobs', 'PosiljalacID2')
UNION ALL SELECT 'tmpJobs.PrimalacID1', COL_LENGTH('planiranje.tmpJobs', 'PrimalacID1')
UNION ALL SELECT 'tmpJobs.PrimalacID2', COL_LENGTH('planiranje.tmpJobs', 'PrimalacID2');
