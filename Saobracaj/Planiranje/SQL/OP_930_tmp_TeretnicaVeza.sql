-- OP_930 – „Prebaci u najavu“ prenosi i teretnicu (PROMPT_PrebaciUNajavu_teretnica, 8.12.2026).
-- Menja SAMO privremenu tabelu planiranje.tmpTeretnica (nove kolone NULL, ALTER ADD); postojeći podaci se ne diraju, pa rezervna kopija nije potrebna.
-- Bez DROP-a. Sme da se pokrene ponovo.
--   1. TeretnicaID      int NULL         – dbo.Teretnica.ID upisana iz ove tmp teretnice dugmetom „Prebaci u najavu“ (frmTmpJobs); NULL = nije prebačena.
--                                          Tmp teretnica sa TeretnicaID se ne prebacuje ponovo. Bez spoljnog ključa ka dbo.Teretnica (teretnica sme da se obriše
--                                          na formi Teretnica).
--   2. TeretnicaOtisak  varchar(40) NULL – otisak (SHA-1) tmp teretnice u trenutku prenosa: kada ga agent kasnije izmeni (nova verzija, CIT 23, ispravka),
--                                          forma tmpJobs pokazuje „TERETNICA PROMENJENA POSLE PREBACIVANJA“; dbo teretnica se ne menja automatski.
-- Razlog istorije PREBACENO_U_NAJAVU već postoji (OP_927). dbo.*, procedure i agent CimProvera se ne menjaju (agent upisuje teretnice sa listom kolona).
-- SQL Server 2008 R2 (compat 80).
-- Pokretanje:  sqlcmd -S 192.168.1.6\SQLEXPRESS2008K -d Perftech_Beograd -f 65001 -i OP_930_tmp_TeretnicaVeza.sql
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

IF COL_LENGTH('planiranje.tmpTeretnica', 'TeretnicaID') IS NULL
    ALTER TABLE planiranje.tmpTeretnica ADD TeretnicaID int NULL;

IF COL_LENGTH('planiranje.tmpTeretnica', 'TeretnicaOtisak') IS NULL
    ALTER TABLE planiranje.tmpTeretnica ADD TeretnicaOtisak varchar(40) NULL;

COMMIT TRANSACTION;

SELECT 'tmpTeretnica.TeretnicaID' AS Stavka, COL_LENGTH('planiranje.tmpTeretnica', 'TeretnicaID') AS Duzina
UNION ALL SELECT 'tmpTeretnica.TeretnicaOtisak', COL_LENGTH('planiranje.tmpTeretnica', 'TeretnicaOtisak')
UNION ALL SELECT 'CK_tmpJobsIstorija_Razlog (PREBACENO_U_NAJAVU)', CASE WHEN EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog'
                                                                  AND definition LIKE N'%PREBACENO_U_NAJAVU%') THEN 1 ELSE 0 END;
