-- =============================================================================================
-- Sinonim_Bar_3.2.6.sql – CimProvera 3.2.6 (odluka korisnika 28.11.): pravilo B2 ostaje strogo (stanica iz približnog imena ispod 0,95 bez šifre se ne prihvata);
-- za uputnu „Industrijski kolosek luke Bar“ (krug: „Voz 005NISBAR26“, „Dokumentacija za predaju ID 1625 Niš ranžirna - Bar“) dodaje se sinonim → stanica 27 Bar (MNE).
--
-- NE POKRETATI BEZ ODOBRENJA KORISNIKA.
-- - Jedan INSERT u planiranje.tmpSinonimi (Tip STANICA), samo ako takav sinonim već ne postoji; matični podaci (OP_Stanice) se samo čitaju.
-- - TekstNormalizovan je oblik koji agent pravi iz teksta dokumenta (Slicnost.Stanica): „Industrijski kolosek luke Bar“ → „INDUSTRIJSKI KOLOSEK LUKE BAR“
--   (proveren pozivom iz Jezgro.dll 3.2.6). Agent sinonim čita na početku obrade – važi od sledećeg prolaza; sinonim ima ocenu 1,01 (prolazi prag 0,95).
-- - Proverava da stanica 27 postoji i da je Bar (MNE); inače ništa ne upisuje.
-- =============================================================================================
SET NOCOUNT ON;
SET ARITHABORT ON;
SET ANSI_WARNINGS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

DECLARE @Tekst nvarchar(200), @Stanica int, @Izvor nvarchar(100);
SELECT @Tekst = N'INDUSTRIJSKI KOLOSEK LUKE BAR', @Stanica = 27, @Izvor = N'odluka 28.11.2026 (Industrijski kolosek luke Bar → Bar, CimProvera 3.2.6)';

-- stanje pre
SELECT 'PRE' AS Stanje, ID, Tip, TekstNormalizovan, CiljniID, Izvor FROM planiranje.tmpSinonimi WHERE Tip = 'STANICA' AND (TekstNormalizovan = @Tekst OR CiljniID = @Stanica);
SELECT ID, Naziv, Drzava, Kod FROM planiranje.OP_Stanice WHERE ID = @Stanica;

BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice WHERE ID = @Stanica AND Naziv = N'Bar' AND Drzava = 'MNE')
BEGIN
    ROLLBACK TRANSACTION;
    RAISERROR(N'Stanica %d nije Bar (MNE) – sinonim nije upisan.', 16, 1, @Stanica);
    RETURN;
END
IF EXISTS (SELECT 1 FROM planiranje.tmpSinonimi WHERE Tip = 'STANICA' AND TekstNormalizovan = @Tekst)
    PRINT N'Sinonim „' + @Tekst + N'“ već postoji – ništa se ne upisuje.';
ELSE
    INSERT planiranje.tmpSinonimi (Tip, TekstNormalizovan, CiljniID, Izvor) VALUES ('STANICA', @Tekst, @Stanica, @Izvor);

-- stanje posle (unutar transakcije)
SELECT 'POSLE' AS Stanje, ID, Tip, TekstNormalizovan, CiljniID, Izvor FROM planiranje.tmpSinonimi WHERE Tip = 'STANICA' AND (TekstNormalizovan = @Tekst OR CiljniID = @Stanica);
COMMIT TRANSACTION;   -- za probu: ROLLBACK TRANSACTION
GO
