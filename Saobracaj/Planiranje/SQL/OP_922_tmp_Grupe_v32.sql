-- =============================================================================================
-- OP_922 – CimProvera 3.2: model posla po grupama (PROMPT_v3.2 tačka 2.2)
-- Menja SAMO privremene tabele planiranje.tmp* (dodaje kolone; podaci se ne diraju). Može više puta.
--   tmpJobs.VrstaPosla      CIM-CUV, CUV-CIM, CIM-CIM, CUV-CUV, TRANZIT, DOMACI, NEPOTPUN
--   tmpJobs.StanjeGrupe1/2  CEKA, STIGLA, NIJE_POTREBNA   (grupa 1 = dolazak, grupa 2 = odlazak)
--   tmpDokument.Grupa       1/2 – grupa posla kojoj dokument pripada
--   tmpJobsDogadjaj.Grupa   1/2 – grupa posla na koju se događaj odnosi (NULL = ceo posao)
--   (tmpTeretnica.Grupa već postoji – OP_910)
-- SQL Server 2008 R2, compat 80.
-- =============================================================================================
SET NOCOUNT ON;
IF COL_LENGTH('planiranje.tmpJobs', 'VrstaPosla') IS NULL
    ALTER TABLE planiranje.tmpJobs ADD VrstaPosla varchar(20) NULL;
IF COL_LENGTH('planiranje.tmpJobs', 'StanjeGrupe1') IS NULL
    ALTER TABLE planiranje.tmpJobs ADD StanjeGrupe1 varchar(20) NULL;
IF COL_LENGTH('planiranje.tmpJobs', 'StanjeGrupe2') IS NULL
    ALTER TABLE planiranje.tmpJobs ADD StanjeGrupe2 varchar(20) NULL;
IF COL_LENGTH('planiranje.tmpDokument', 'Grupa') IS NULL
    ALTER TABLE planiranje.tmpDokument ADD Grupa tinyint NULL;
IF COL_LENGTH('planiranje.tmpJobsDogadjaj', 'Grupa') IS NULL
    ALTER TABLE planiranje.tmpJobsDogadjaj ADD Grupa tinyint NULL;

-- istorija: novi razlog PAR_GRUPA (grupa vezana uz posao: „grupa 2 vezana uz posao N: 26/27 kola, Stanica2 Zmajevo“)
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog' AND definition NOT LIKE N'%PAR[_]GRUPA%')
    ALTER TABLE planiranje.tmpJobsIstorija DROP CONSTRAINT CK_tmpJobsIstorija_Razlog;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog')
    ALTER TABLE planiranje.tmpJobsIstorija ADD CONSTRAINT CK_tmpJobsIstorija_Razlog
        CHECK (Razlog IN ('NOVI_POSAO','NOVA_VERZIJA_CIM','SPISAK_KOLA','CIT7','POVRATAK_PRAZNIH','PONOVLJEN_MAIL','DOGADJAJ','CIT18','CIT18_BEZ_ORIGINALA','PAR_GRUPA'));

SELECT 'tmpJobs.VrstaPosla' AS Kolona, COL_LENGTH('planiranje.tmpJobs', 'VrstaPosla') AS Duzina
UNION ALL SELECT 'tmpJobs.StanjeGrupe1', COL_LENGTH('planiranje.tmpJobs', 'StanjeGrupe1')
UNION ALL SELECT 'tmpJobs.StanjeGrupe2', COL_LENGTH('planiranje.tmpJobs', 'StanjeGrupe2')
UNION ALL SELECT 'tmpDokument.Grupa', COL_LENGTH('planiranje.tmpDokument', 'Grupa')
UNION ALL SELECT 'tmpJobsDogadjaj.Grupa', COL_LENGTH('planiranje.tmpJobsDogadjaj', 'Grupa');
