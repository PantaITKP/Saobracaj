/* =====================================================================
   OP_050_Koordinate_CG.sql
   Koordinate stanica Crne Gore (OP_049 ih je uneo bez koordinata), da bi se
   mreža CG videla na mapi (Lead, Mreža i stanice, Taskovi). Mapa crta deonicu
   samo kad obe stanice imaju koordinate (StaniceRepo.Veze).

   Izvor: OpenStreetMap (Overpass, railway=station/halt, preuzeto 04.12.2026) -> KoordIzvor = 'OSM'.
   Pelev Brijeg, Podkrš i Tuzi gr. (Bajze) nisu u OSM-u: računate po stacionaži
   između susednih stanica (Tuzi gr. između Tuzi i Bajze u Albaniji) -> KoordIzvor = 'PROCENA'.
   Mogu se pomeriti na ekranu Mreža i stanice.

   Menja samo stanice CG (RegKljuc LIKE 'CG:%') koje NEMAJU koordinate i nisu ručno unete.
   Vrbnica gr. (srpski red) se ne dira.
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT).
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_050_Koordinate_CG.sql [-Potvrdi]  ili SSMS.
   Baza: SQL Server 2008 R2, nivo kompatibilnosti 80.
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
SET ARITHABORT ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET NOEXEC OFF;
GO
IF @@TRANCOUNT > 0
BEGIN
    RAISERROR(N'OP_050: u ovoj konekciji je otvorena transakcija – uradite ROLLBACK ili otvorite novi prozor.', 16, 1);
    SET NOEXEC ON;
END
IF OBJECT_ID(N'tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
IF OBJECT_ID(N'tempdb..#K') IS NOT NULL DROP TABLE #K;
GO
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
GO
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice WHERE RegKljuc LIKE N'CG:%')
BEGIN
    RAISERROR(N'OP_050: nema stanica CG (prvo pustiti OP_049).', 16, 1);
    SET NOEXEC ON;
END
GO
CREATE TABLE #K (RegKljuc nvarchar(60) COLLATE DATABASE_DEFAULT NOT NULL PRIMARY KEY, Lat float NOT NULL, Lon float NOT NULL, Izvor varchar(20) COLLATE DATABASE_DEFAULT NOT NULL);
INSERT #K VALUES
(N'CG:BIJELO POLJE',      43.054348, 19.769432, 'OSM'),
(N'CG:LJESNICA',          43.037453, 19.746053, 'OSM'),   -- OSM: „Bijelo Polje Lješnica“
(N'CG:KRUSEVO',           43.002352, 19.735084, 'OSM'),
(N'CG:RAVNA RIJEKA',      42.986996, 19.710145, 'OSM'),
(N'CG:SLIJEPAC MOST',     42.989673, 19.685912, 'OSM'),
(N'CG:MIJATOVO KOLO',     42.984431, 19.652474, 'OSM'),
(N'CG:ZARI',              42.984994, 19.617932, 'OSM'),
(N'CG:MOJKOVAC',          42.952844, 19.586367, 'OSM'),
(N'CG:STITARICKA RIJEKA', 42.928945, 19.572320, 'OSM'),
(N'CG:TREBALJEVO',        42.888299, 19.542149, 'OSM'),
(N'CG:OBLUTAK',           42.863684, 19.536033, 'OSM'),
(N'CG:KOLASIN',           42.819552, 19.537350, 'OSM'),
(N'CG:PADEZ',             42.793520, 19.548422, 'OSM'),
(N'CG:MATESEVO',          42.768876, 19.533854, 'OSM'),
(N'CG:KOS',               42.742294, 19.496225, 'OSM'),
(N'CG:SELISTE',           42.726147, 19.484457, 'OSM'),
(N'CG:TREBESICA',         42.686076, 19.475566, 'OSM'),
(N'CG:KRUSEVACKI POTOK',  42.663514, 19.413719, 'OSM'),
(N'CG:LUTOVO',            42.627998, 19.385698, 'OSM'),
(N'CG:PELEV BRIJEG',      42.595590, 19.369080, 'PROCENA'),  -- Lutovo–Bratonožići po stacionaži
(N'CG:BRATONOZICI',       42.556374, 19.348975, 'OSM'),
(N'CG:PODKRS',            42.544160, 19.356810, 'PROCENA'),  -- Bratonožići–Bioče po stacionaži
(N'CG:BIOCE',             42.527794, 19.367311, 'OSM'),
(N'CG:ZLATICA',           42.469034, 19.295464, 'OSM'),
(N'CG:PODGORICA',         42.432008, 19.269415, 'OSM'),
(N'CG:AERODROM',          42.365309, 19.234513, 'OSM'),
(N'CG:GOLUBOVCI',         42.343645, 19.218265, 'OSM'),
(N'CG:MORACA',            42.315513, 19.206719, 'OSM'),
(N'CG:ZETA',              42.295626, 19.158574, 'OSM'),
(N'CG:VRANJINA',          42.278469, 19.129255, 'OSM'),
(N'CG:VIRPAZAR',          42.239667, 19.084163, 'OSM'),
(N'CG:CRMNICA',           42.210818, 19.075049, 'OSM'),
(N'CG:SUTOMORE',          42.139723, 19.050222, 'OSM'),
(N'CG:SUSANJ',            42.110444, 19.100024, 'OSM'),
(N'CG:BAR',               42.087261, 19.105491, 'OSM'),
(N'CG:NIKSIC',            42.770466, 18.944533, 'OSM'),
(N'CG:STUBICA',           42.704207, 18.971103, 'OSM'),
(N'CG:DABOVICI',          42.675934, 19.017054, 'OSM'),
(N'CG:OSTROG',            42.653941, 19.030647, 'OSM'),
(N'CG:SOBAJICI',          42.632304, 19.061573, 'OSM'),
(N'CG:SUMANOVICA BARE',   42.619312, 19.078025, 'OSM'),
(N'CG:SLAP',              42.604215, 19.088808, 'OSM'),
(N'CG:DANILOVGRAD',       42.559372, 19.113739, 'OSM'),
(N'CG:LJUTOTUK',          42.550428, 19.158204, 'OSM'),
(N'CG:SPUZ',              42.513437, 19.201483, 'OSM'),
(N'CG:PRICELJE',          42.503901, 19.223189, 'OSM'),
(N'CG:TUZI',              42.361324, 19.337940, 'OSM'),
(N'CG:TUZI GR',           42.293950, 19.404940, 'PROCENA');  -- Tuzi–Bajza (AL), blizu granice

SELECT N'Stanice CG' AS Provera,
       (SELECT COUNT(*) FROM planiranje.OP_Stanice WHERE RegKljuc LIKE N'CG:%') AS UBazi,
       (SELECT COUNT(*) FROM #K) AS SaKoordinatama,
       (SELECT COUNT(*) FROM #K k WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice s WHERE s.RegKljuc = k.RegKljuc)) AS NemaUBazi,
       (SELECT COUNT(*) FROM planiranje.OP_Stanice s WHERE s.RegKljuc LIKE N'CG:%' AND NOT EXISTS (SELECT 1 FROM #K k WHERE k.RegKljuc = s.RegKljuc)) AS BezKoordinata;
GO
BEGIN TRAN;
GO
UPDATE s SET Latitude = k.Lat, Longitude = k.Lon, KoordIzvor = k.Izvor, DatumAzuriranja = SYSDATETIME()
FROM planiranje.OP_Stanice s JOIN #K k ON k.RegKljuc = s.RegKljuc
WHERE (s.Latitude IS NULL OR s.Longitude IS NULL) AND ISNULL(s.KoordIzvor, '') <> 'RUCNO';
PRINT N'OP_050: upisane koordinate za ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' stanica CG.';

SELECT N'Posle' AS Provera, s.ID, s.Naziv, s.Latitude, s.Longitude, s.KoordIzvor
FROM planiranje.OP_Stanice s WHERE s.RegKljuc LIKE N'CG:%' ORDER BY s.Latitude DESC;
SELECT N'Deonice CG na mapi' AS Provera, COUNT(*) AS Broj
FROM planiranje.OP_MrezaVeza v JOIN planiranje.OP_Stanice a ON a.ID = v.StanicaAID JOIN planiranje.OP_Stanice b ON b.ID = v.StanicaBID
WHERE v.Aktivna = 1 AND (a.RegKljuc LIKE N'CG:%' OR b.RegKljuc LIKE N'CG:%') AND a.Latitude IS NOT NULL AND b.Latitude IS NOT NULL;
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_050: transakcija nije otvorena.', 16, 1); SET NOEXEC ON; END
GO
IF (SELECT Potvrdi FROM #Cfg) = 1
BEGIN
    COMMIT;
    PRINT N'OP_050: COMMIT.';
END
ELSE
BEGIN
    ROLLBACK;
    PRINT N'OP_050: PROBA – ROLLBACK.';
END
GO
SET NOEXEC OFF;
GO
