-- OP_934 – CimProvera 3.5.0 (D3.1, potvrda 17.12. t. 2): klasa dokumenta iz jedinstvenog klasifikatora.
--   tmpDokument.Klasa (nvarchar(20), NULL)       – CIM, CUV, K501, CIT23, CIT7, K200, NAJAVA, UGOVOR, DOZVOLA, FAKTURA, CARINSKI, EUR1, SERTIFIKAT, PONUDA, PLAN, SLIKA, OSTALO
--   tmpDokument.KlasaOcena (decimal(4,2), NULL)  – ocena klasifikatora 0–1 (najniža ocena strana te klase)
--   tmpDokument.KlasaRazlozi (nvarchar(1000), NULL) – razlozi po stranama („str.1 CIM 0.92: …“)
-- TipDokumenta i CK_tmpDokument_Tip se NE menjaju (EUR.1/faktura/ugovor/dozvola/sertifikat/ponuda ostaju OSTALO; EX/VDD/TAD → JCI; T2 → T1; plan → NAJAVA).
-- Menja SAMO privremenu tabelu planiranje.tmpDokument (nove kolone NULL); postojeći podaci se ne diraju. Sme da se pokrene ponovo. Ništa u dbo.
-- Agent radi i bez ove skripte (kolone proverava sa COL_LENGTH i tada ih ne puni).
-- SQL Server 2008 R2 (compat 80). Pokreće korisnik.
-- Pokretanje:  sqlcmd -S 192.168.1.6\SQLEXPRESS2008K -d Perftech_Beograd -f 65001 -i OP_934_tmp_Dokument_Klasa.sql
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

IF COL_LENGTH('planiranje.tmpDokument', 'Klasa') IS NULL ALTER TABLE planiranje.tmpDokument ADD Klasa nvarchar(20) NULL;
IF COL_LENGTH('planiranje.tmpDokument', 'KlasaOcena') IS NULL ALTER TABLE planiranje.tmpDokument ADD KlasaOcena decimal(4, 2) NULL;
IF COL_LENGTH('planiranje.tmpDokument', 'KlasaRazlozi') IS NULL ALTER TABLE planiranje.tmpDokument ADD KlasaRazlozi nvarchar(1000) NULL;

COMMIT TRANSACTION;

SELECT 'tmpDokument.Klasa' AS Stavka, COL_LENGTH('planiranje.tmpDokument', 'Klasa') AS Duzina
UNION ALL SELECT 'tmpDokument.KlasaOcena', COL_LENGTH('planiranje.tmpDokument', 'KlasaOcena')
UNION ALL SELECT 'tmpDokument.KlasaRazlozi', COL_LENGTH('planiranje.tmpDokument', 'KlasaRazlozi');
