-- OP_927 – „Prebaci u najavu“ na formi tmpJobs (PROMPT_PrebaciUNajavu). Menja SAMO privremene tabele planiranje.tmp*; podaci se ne diraju.
-- Sme da se pokrene ponovo.
--   1. planiranje.tmpJobs.NajavaID1, NajavaID2 – najava (dbo.Najava.ID) upisana iz grupe 1 (dolazak / tranzit / domaći) i grupe 2 (odlazak);
--      NULL = grupa još nije prebačena. Grupa koja ima NajavaID se ne prebacuje ponovo.
--   2. CK_tmpJobsIstorija_Razlog – nov razlog istorije PREBACENO_U_NAJAVU (ko, kada, koja najava)
-- planiranje.OP_Jobs, dbo.* i matični podaci se ne menjaju; bez spoljnog ključa ka dbo.Najava (najava sme da se obriše na formi Najava).
-- Agent CimProvera ne koristi nove kolone (čita SELECT * u rečnik – nove kolone mu ne smetaju).
-- SQL Server 2008 R2 (compat 80).
-- Pokretanje (sysadmin):  sqlcmd -S 192.168.1.6\SQLEXPRESS2008K -d Perftech_Beograd -f 65001 -i OP_927_tmp_NajavaVeza.sql
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

IF COL_LENGTH('planiranje.tmpJobs', 'NajavaID1') IS NULL
    ALTER TABLE planiranje.tmpJobs ADD NajavaID1 int NULL;

IF COL_LENGTH('planiranje.tmpJobs', 'NajavaID2') IS NULL
    ALTER TABLE planiranje.tmpJobs ADD NajavaID2 int NULL;

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog' AND definition NOT LIKE N'%PREBACENO_U_NAJAVU%')
    ALTER TABLE planiranje.tmpJobsIstorija DROP CONSTRAINT CK_tmpJobsIstorija_Razlog;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog')
    ALTER TABLE planiranje.tmpJobsIstorija ADD CONSTRAINT CK_tmpJobsIstorija_Razlog
        CHECK (Razlog IN ('NOVI_POSAO','NOVA_VERZIJA_CIM','SPISAK_KOLA','CIT7','POVRATAK_PRAZNIH','PONOVLJEN_MAIL','DOGADJAJ','CIT18','CIT18_BEZ_ORIGINALA',
                          'PAR_GRUPA','RUCNO','IZRACUNATO','PREBACENO_U_NAJAVU'));

COMMIT TRANSACTION;

SELECT 'tmpJobs.NajavaID1' AS Stavka, COL_LENGTH('planiranje.tmpJobs', 'NajavaID1') AS Duzina
UNION ALL SELECT 'tmpJobs.NajavaID2', COL_LENGTH('planiranje.tmpJobs', 'NajavaID2')
UNION ALL SELECT 'CK_tmpJobsIstorija_Razlog (PREBACENO_U_NAJAVU)', CASE WHEN EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog'
                                                                  AND definition LIKE N'%PREBACENO_U_NAJAVU%' AND definition LIKE N'%RUCNO%' AND definition LIKE N'%IZRACUNATO%') THEN 1 ELSE 0 END;
