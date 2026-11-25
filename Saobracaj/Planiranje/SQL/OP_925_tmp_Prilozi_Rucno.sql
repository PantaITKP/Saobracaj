-- OP_925 – CimProvera 3.2.3 (PROMPT_v3.2.3 B i C). Menja SAMO privremene tabele planiranje.tmp*; podaci se ne diraju. Sme da se pokrene ponovo.
--   1. planiranje.tmpDokument.PutanjaFajla  – putanja priloga u folderu posla (\\192.168.1.6\ai\Agent CIM\<ID posla>\<ime>)
--   2. planiranje.tmpJobsPolje.Izmenio      – ko je ručno uneo / ispravio polje na formi tmpJobs (kada: Izmenjeno; poreklo: Rubrika = 'Ručno')
--   3. CK_tmpJobsIstorija_Razlog            – novi razlozi istorije: RUCNO (ručni unos na formi), IZRACUNATO (treća masa iz dve poznate)
-- planiranje.OP_Jobs, dbo.* i matični podaci se ne menjaju. SQL Server 2008 R2 (compat 80).
-- Pokretanje (sysadmin):  sqlcmd -S 192.168.1.6\SQLEXPRESS2008K -d Perftech_Beograd -f 65001 -i OP_925_tmp_Prilozi_Rucno.sql
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

IF COL_LENGTH('planiranje.tmpDokument', 'PutanjaFajla') IS NULL
    ALTER TABLE planiranje.tmpDokument ADD PutanjaFajla nvarchar(500) NULL;

IF COL_LENGTH('planiranje.tmpJobsPolje', 'Izmenio') IS NULL
    ALTER TABLE planiranje.tmpJobsPolje ADD Izmenio nvarchar(128) NULL;

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog' AND (definition NOT LIKE N'%RUCNO%' OR definition NOT LIKE N'%IZRACUNATO%'))
    ALTER TABLE planiranje.tmpJobsIstorija DROP CONSTRAINT CK_tmpJobsIstorija_Razlog;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog')
    ALTER TABLE planiranje.tmpJobsIstorija ADD CONSTRAINT CK_tmpJobsIstorija_Razlog
        CHECK (Razlog IN ('NOVI_POSAO','NOVA_VERZIJA_CIM','SPISAK_KOLA','CIT7','POVRATAK_PRAZNIH','PONOVLJEN_MAIL','DOGADJAJ','CIT18','CIT18_BEZ_ORIGINALA','PAR_GRUPA','RUCNO','IZRACUNATO'));

COMMIT TRANSACTION;

SELECT 'tmpDokument.PutanjaFajla' AS Kolona, COL_LENGTH('planiranje.tmpDokument', 'PutanjaFajla') AS Duzina
UNION ALL SELECT 'tmpJobsPolje.Izmenio', COL_LENGTH('planiranje.tmpJobsPolje', 'Izmenio')
UNION ALL SELECT 'CK_tmpJobsIstorija_Razlog (RUCNO, IZRACUNATO)', CASE WHEN EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog'
                                                                  AND definition LIKE N'%RUCNO%' AND definition LIKE N'%IZRACUNATO%') THEN 1 ELSE 0 END;
