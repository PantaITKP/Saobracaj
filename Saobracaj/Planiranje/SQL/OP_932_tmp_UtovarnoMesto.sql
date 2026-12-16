-- OP_932 – CimProvera 3.3.14.1 (B1, korisnik 16.12. 09:14 / 09:27): utovarno mesto po pravcu.
--   „X (u.m. Y)“ → stanica pravca = X, utovarno mesto pravca = Y (npr. „Sombor (u.m. Bukovački Salaši)“, „Šid (u.m. Kukujevci)“).
--   UtovarnoMesto1ID / UtovarnoMesto2ID (int, NULL) – planiranje.OP_Stanice.ID (isti šifarnik kao Stanica1/2/3), pravac 1 = dolazak, pravac 2 = odlazak.
--   UtovarnoMesto1Tekst / UtovarnoMesto2Tekst (nvarchar(200), NULL) – naziv kada mesta nema u šifarniku (i izvorni tekst).
-- Ime: prompt navodi OP_930, ali OP_930_tmp_TeretnicaVeza.sql već postoji – zato OP_932 (posle OP_931).
-- Menja SAMO privremenu tabelu planiranje.tmpJobs (nove kolone NULL); postojeći podaci se ne diraju. Sme da se pokrene ponovo. Ništa u dbo.
-- tmpJobsPolje / tmpJobsIstorija nemaju CHECK na nazivu kolone – nove kolone (UtovarnoMesto1ID …) ne traže izmenu ograničenja.
-- SQL Server 2008 R2 (compat 80).
-- Pokretanje:  sqlcmd -S 192.168.1.6\SQLEXPRESS2008K -d Perftech_Beograd -f 65001 -i OP_932_tmp_UtovarnoMesto.sql
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

IF COL_LENGTH('planiranje.tmpJobs', 'UtovarnoMesto1ID') IS NULL ALTER TABLE planiranje.tmpJobs ADD UtovarnoMesto1ID int NULL;
IF COL_LENGTH('planiranje.tmpJobs', 'UtovarnoMesto2ID') IS NULL ALTER TABLE planiranje.tmpJobs ADD UtovarnoMesto2ID int NULL;
IF COL_LENGTH('planiranje.tmpJobs', 'UtovarnoMesto1Tekst') IS NULL ALTER TABLE planiranje.tmpJobs ADD UtovarnoMesto1Tekst nvarchar(200) NULL;
IF COL_LENGTH('planiranje.tmpJobs', 'UtovarnoMesto2Tekst') IS NULL ALTER TABLE planiranje.tmpJobs ADD UtovarnoMesto2Tekst nvarchar(200) NULL;

COMMIT TRANSACTION;

SELECT 'tmpJobs.UtovarnoMesto1ID' AS Stavka, COL_LENGTH('planiranje.tmpJobs', 'UtovarnoMesto1ID') AS Duzina
UNION ALL SELECT 'tmpJobs.UtovarnoMesto2ID', COL_LENGTH('planiranje.tmpJobs', 'UtovarnoMesto2ID')
UNION ALL SELECT 'tmpJobs.UtovarnoMesto1Tekst', COL_LENGTH('planiranje.tmpJobs', 'UtovarnoMesto1Tekst')
UNION ALL SELECT 'tmpJobs.UtovarnoMesto2Tekst', COL_LENGTH('planiranje.tmpJobs', 'UtovarnoMesto2Tekst');
