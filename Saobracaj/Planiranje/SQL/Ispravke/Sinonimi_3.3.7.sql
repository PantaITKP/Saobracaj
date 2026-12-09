-- Sinonimi_3.3.7.sql – CimProvera 3.3.7 (PROMPT_v3.3.7 K15, korisnik dozvolio 8.12.): dva sinonima partnera u planiranje.tmpSinonimi.
--   „DP World Serbia“ (i „DP World Serbia, Carinska 1 Novi Sad“) → Partnerji 3366 DP WORLD (normalizovano: DP WORLD)
--   „Borsodchem Zrt“ → Partnerji 1670 BorsodChem Zrt. (1743 BORSODCHEM Zrt se ne koristi; normalizovano: BORSODCHEM)
-- Samo INSERT (ništa se ne briše); rezervna kopija planiranje.bkp_337_tmpSinonimi pre transakcije; @Potvrdi = 0 proba (ROLLBACK), 1 = COMMIT.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;
GO
DECLARE @Potvrdi bit = 0;
IF OBJECT_ID('planiranje.bkp_337_tmpSinonimi') IS NULL SELECT * INTO planiranje.bkp_337_tmpSinonimi FROM planiranje.tmpSinonimi;
SELECT 'rezervna kopija' AS Korak, COUNT(*) AS Redova FROM planiranje.bkp_337_tmpSinonimi;
SELECT 'PRE' AS Stanje, COUNT(*) AS Redova FROM planiranje.tmpSinonimi;

BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpSinonimi WHERE Tip = 'PARTNER' AND TekstNormalizovan = N'DP WORLD')
    INSERT planiranje.tmpSinonimi (Tip, TekstNormalizovan, CiljniID, Izvor, Kreirano) VALUES ('PARTNER', N'DP WORLD', 3366, N'odluka 08.12.2026 (DP World Serbia  3366, CimProvera 3.3.7 K15)', SYSDATETIME());
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpSinonimi WHERE Tip = 'PARTNER' AND TekstNormalizovan = N'BORSODCHEM')
    INSERT planiranje.tmpSinonimi (Tip, TekstNormalizovan, CiljniID, Izvor, Kreirano) VALUES ('PARTNER', N'BORSODCHEM', 1670, N'odluka 08.12.2026 (Borsodchem Zrt  1670, ne 1743; CimProvera 3.3.7 K15)', SYSDATETIME());

SELECT 'POSLE' AS Stanje, ID, Tip, TekstNormalizovan, CiljniID, Izvor FROM planiranje.tmpSinonimi WHERE TekstNormalizovan IN (N'DP WORLD', N'BORSODCHEM');
DECLARE @g int = 0;
IF (SELECT COUNT(*) FROM planiranje.tmpSinonimi WHERE Tip = 'PARTNER' AND TekstNormalizovan = N'DP WORLD' AND CiljniID = 3366) <> 1 SET @g = 1;
IF (SELECT COUNT(*) FROM planiranje.tmpSinonimi WHERE Tip = 'PARTNER' AND TekstNormalizovan = N'BORSODCHEM' AND CiljniID = 1670) <> 1 SET @g = 1;
IF (SELECT COUNT(*) FROM planiranje.tmpSinonimi) - (SELECT COUNT(*) FROM planiranje.bkp_337_tmpSinonimi) NOT IN (0, 1, 2) SET @g = 1;
IF @g = 1 BEGIN ROLLBACK TRANSACTION; PRINT 'ROLLBACK (provera pala)'; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT TRANSACTION; PRINT 'COMMIT'; END
ELSE BEGIN ROLLBACK TRANSACTION; PRINT 'PROBA – ROLLBACK (provera prošla)'; END
