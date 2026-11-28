-- OP_923 – dopuna planiranje.OP_Stanice stanicama iz dbo.stanice koje nemaju par (CimProvera 3.2, odluka korisnika 24.11.2026)
-- Samo INSERT novih redova. Postojeći redovi OP_Stanice se ne menjaju i ne brišu.
-- Red se upisuje samo ako u OP_Stanice nema iste stanice po IzvorniID, po Kod-u (cifre) ni po nazivu.
-- Kolone koje dbo.stanice nema (UIC, GranicniPrelaz, VrstaMesta …) ostaju NULL.
-- Pokretanje (sysadmin ili korisnik sa INSERT nad planiranje.OP_Stanice):
--   sqlcmd -S <server> -d Perftech_Beograd -f 65001 -i OP_923_OP_Stanice_dopuna.sql
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON;

BEGIN TRANSACTION;

DECLARE @upisano int; SET @upisano = 0;

-- 1) Hulín (CZ) – dbo.stanice 1506, Kod „54 33985-3“
--    Koordinate iz dbo.stanice (45.48 / 18.96) su iste kao za ZABRZE BISKUPICE (1504) i nisu u Češkoj – ne prenose se (NULL).
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice WHERE IzvorniID = 1506)
   AND NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice WHERE REPLACE(REPLACE(ISNULL(Kod, ''), ' ', ''), '-', '') = '54339853'
                                                         OR REPLACE(REPLACE(ISNULL(UIC, ''), ' ', ''), '-', '') IN ('5433985', '54339853'))
   AND NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice WHERE Naziv IN (N'Hulín', N'Hulin'))
BEGIN
    INSERT INTO planiranje.OP_Stanice (Naziv, UIC, Kod, Drzava, Granicna, GranicniPrelaz, Latitude, Longitude, Aktivna, Izvor, IzvorniID, Kreirano, Kreirao)
    SELECT RTRIM(d.Opis), NULL, RTRIM(d.Kod), RTRIM(d.Drzava), CASE WHEN d.Granicna = 1 THEN 1 ELSE 0 END, NULL, NULL, NULL, 1, N'STANICE', d.ID, GETDATE(), N'OP_923'
    FROM dbo.stanice d WHERE d.ID = 1506;
    SET @upisano = @upisano + @@ROWCOUNT;
END

PRINT 'OP_923: upisano redova u planiranje.OP_Stanice: ' + CAST(@upisano AS varchar(10));

-- kontrola: novi red(ovi)
SELECT ID, Naziv, Kod, UIC, Drzava, Granicna, GranicniPrelaz, Aktivna, Izvor, IzvorniID, Kreirao
FROM planiranje.OP_Stanice WHERE Kreirao = N'OP_923';

COMMIT TRANSACTION;
