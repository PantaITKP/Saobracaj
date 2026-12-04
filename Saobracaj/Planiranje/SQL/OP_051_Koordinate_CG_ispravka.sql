/* =====================================================================
   OP_051_Koordinate_CG_ispravka.sql
   Ispravka koordinata stanica Crne Gore posle OP_050.

   Problem: OP_049 je stanice CG koje već postoje u Largu (dbo.stanice: Bijelo Polje,
   Podgorica, Bar, Nikšić…) preuzeo SA KOORDINATAMA IZ LARGA, a tamo su širina i dužina
   zamenjene (Latitude ≈ 19, Longitude ≈ 42). OP_010 je to ispravio samo za Srbiju.
   OP_050 je te stanice preskočio („već imaju koordinate“), pa se na mapi crtaju kod
   Crvenog mora i od njih idu duge linije preko Grčke.

   Šta radi: svim stanicama CG (RegKljuc LIKE 'CG:%') upisuje koordinate iz OSM-a
   (iste kao OP_050), osim ručno unetih (KoordIzvor = 'RUCNO') koje su unutar Crne Gore.
   Stanica sa koordinatama van Crne Gore (zamenjene ili pogrešne) se ispravlja uvek.
   Informativno ispisuje i ostale stanice van Srbije koje izgledaju zamenjeno – ne menja ih.
   Vrbnica gr. (srpski red) se ne dira.
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT samo ako su posle sve stanice CG u Crnoj Gori).
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_051_Koordinate_CG_ispravka.sql [-Potvrdi]  ili SSMS.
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
    RAISERROR(N'OP_051: u ovoj konekciji je otvorena transakcija – uradite ROLLBACK ili otvorite novi prozor.', 16, 1);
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
    RAISERROR(N'OP_051: nema stanica CG (prvo pustiti OP_049).', 16, 1);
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

-- Pre: stanice CG van Crne Gore (širina 41,8–43,6, dužina 18,4–20,4) – to su zamenjene koordinate iz Larga.
SELECT N'Pre: van Crne Gore' AS Provera, s.ID, s.Naziv, s.Latitude, s.Longitude, s.KoordIzvor, s.IzvorniID
FROM planiranje.OP_Stanice s
WHERE s.RegKljuc LIKE N'CG:%' AND (s.Latitude IS NULL OR s.Longitude IS NULL OR s.Latitude NOT BETWEEN 41.8 AND 43.6 OR s.Longitude NOT BETWEEN 18.4 AND 20.4)
ORDER BY s.Naziv;
GO
BEGIN TRAN;
GO
UPDATE s SET Latitude = k.Lat, Longitude = k.Lon, KoordIzvor = k.Izvor, DatumAzuriranja = SYSDATETIME()
FROM planiranje.OP_Stanice s JOIN #K k ON k.RegKljuc = s.RegKljuc
WHERE (ISNULL(s.KoordIzvor, '') <> 'RUCNO'
       OR s.Latitude IS NULL OR s.Longitude IS NULL OR s.Latitude NOT BETWEEN 41.8 AND 43.6 OR s.Longitude NOT BETWEEN 18.4 AND 20.4)
  AND (ISNULL(s.Latitude, -1) <> k.Lat OR ISNULL(s.Longitude, -1) <> k.Lon);
PRINT N'OP_051: ispravljene koordinate za ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' stanica CG.';

SELECT N'Posle' AS Provera, s.ID, s.Naziv, s.Latitude, s.Longitude, s.KoordIzvor
FROM planiranje.OP_Stanice s WHERE s.RegKljuc LIKE N'CG:%' ORDER BY s.Latitude DESC;
-- Informativno: ostale stanice van Srbije koje izgledaju zamenjeno (Balkan: širina 39–47, dužina 13–24) – ne menjaju se.
SELECT N'Info: van Srbije, verovatno zamenjeno' AS Provera, s.ID, s.Naziv, s.Drzava, s.Latitude, s.Longitude, s.KoordIzvor, s.Aktivna
FROM planiranje.OP_Stanice s
WHERE ISNULL(s.Drzava, N'') NOT IN (N'', N'SRB', N'RS', N'SRBIJA') AND ISNULL(s.RegKljuc, N'') NOT LIKE N'CG:%'
  AND s.Latitude BETWEEN 13 AND 24 AND s.Longitude BETWEEN 39 AND 47
ORDER BY s.Drzava, s.Naziv;
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_051: transakcija nije otvorena.', 16, 1); SET NOEXEC ON; END
GO
DECLARE @van int;
SELECT @van = COUNT(*) FROM planiranje.OP_Stanice
WHERE RegKljuc LIKE N'CG:%' AND (Latitude IS NULL OR Longitude IS NULL OR Latitude NOT BETWEEN 41.8 AND 43.6 OR Longitude NOT BETWEEN 18.4 AND 20.4);
IF @van = 0 AND (SELECT Potvrdi FROM #Cfg) = 1
BEGIN
    COMMIT;
    PRINT N'OP_051: COMMIT.';
END
ELSE
BEGIN
    ROLLBACK;
    IF @van > 0 PRINT N'OP_051: posle ispravke ' + CAST(@van AS nvarchar(10)) + N' stanica CG je i dalje van Crne Gore – ROLLBACK.';
    ELSE PRINT N'OP_051: PROBA – ROLLBACK (sve stanice CG su u Crnoj Gori).';
END
GO
SET NOEXEC OFF;
GO
