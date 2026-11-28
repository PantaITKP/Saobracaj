/* =====================================================================
   OP_039_SlicneFakture.sql
   Slične fakture u ponudama (zahtev korisnika 26.11.2026): stavke Largo faktura (dbo.Faktur, dbo.FakturPostav),
   samo čitanje, za poređenje sa predponudom kao „Slične ponude“.

   - planiranje.OP_vFakturaLargo   stavke faktura: broj, datum, partner, artikal, naziv sa fakture,
                                   današnji naziv artikla iz dbo.MaticniPodatki (relacija), količine sa jedinicama mere,
                                   masa (količina sa jedinicom „T“), cena, NHM.
     Naziv artikla na fakturi može biti izmenjen, pa se relacija (ruta, stanice) uzima iz dbo.MaticniPodatki
     po šifri artikla; naziv sa fakture se prikazuje pored nje.

   - Nazivi kolona Larga se proveravaju u bazi: za svako polje skripta uzima prvu postojeću kolonu sa spiska
     (po uzoru na Ponudba / PonudbaPostav: FakStFak, FakDatFak, FakPart, FakPStFak, FakPSifra, FakPCenaEM ...).
     Ako obavezna kolona ne postoji, pogled je prazan (program radi, a faktura nema), a izveštaj na kraju
     ispisuje stvarne kolone tabela Faktur i FakturPostav: pošaljite ga, da se spisak dopuni.
   - U dbo se ništa ne menja. Može da se pokrene više puta (pogled se pravi iznova). Pokreće se ručno, posle OP_034.
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
SET NOCOUNT ON;
GO
IF OBJECT_ID(N'planiranje.OP_vFakturaLargo', N'V') IS NOT NULL DROP VIEW planiranje.OP_vFakturaLargo;
GO

/* 1. Kolone Larga: prva postojeća sa spiska ------------------------------- */
IF OBJECT_ID(N'tempdb..#kolona') IS NOT NULL DROP TABLE #kolona;
CREATE TABLE #kolona (Polje nvarchar(30) COLLATE DATABASE_DEFAULT NOT NULL, Tabela nvarchar(30) COLLATE DATABASE_DEFAULT NOT NULL,
    Kolona nvarchar(128) COLLATE DATABASE_DEFAULT NOT NULL, Redosled int NOT NULL, Obavezno bit NOT NULL);
INSERT #kolona (Polje, Tabela, Kolona, Redosled, Obavezno) VALUES
    (N'Broj',       N'dbo.Faktur',       N'FakStFak',      1, 1),
    (N'Broj',       N'dbo.Faktur',       N'FakStevilka',   2, 1),
    (N'Datum',      N'dbo.Faktur',       N'FakDatFak',     1, 1),
    (N'Datum',      N'dbo.Faktur',       N'FakDatum',      2, 1),
    (N'Datum',      N'dbo.Faktur',       N'FakDatDok',     3, 1),
    (N'Datum',      N'dbo.Faktur',       N'FakDatIzd',     4, 1),
    (N'Partner',    N'dbo.Faktur',       N'FakPart',       1, 1),
    (N'Partner',    N'dbo.Faktur',       N'FakPartPlac',   2, 1),
    (N'Partner',    N'dbo.Faktur',       N'FakKupec',      3, 1),
    (N'NazivPart',  N'dbo.Faktur',       N'FakNaziv',      1, 0),
    (N'Valuta',     N'dbo.Faktur',       N'FakValutaCene', 1, 0),
    (N'Valuta',     N'dbo.Faktur',       N'FakValuta',     2, 0),
    (N'Status',     N'dbo.Faktur',       N'FakStatus',     1, 0),
    (N'Faktura',    N'dbo.FakturPostav', N'FakPStFak',     1, 1),
    (N'Faktura',    N'dbo.FakturPostav', N'FakPStevilka',  2, 1),
    (N'Zap',        N'dbo.FakturPostav', N'FakPFakZap',    1, 0),
    (N'Zap',        N'dbo.FakturPostav', N'FakPZap',       2, 0),
    (N'RB',         N'dbo.FakturPostav', N'FakPStPos',     1, 0),
    (N'Sifra',      N'dbo.FakturPostav', N'FakPSifra',     1, 1),
    (N'Naziv',      N'dbo.FakturPostav', N'FakPNaziv',     1, 0),
    (N'Kol',        N'dbo.FakturPostav', N'FakPKol',       1, 0),
    (N'Kol2',       N'dbo.FakturPostav', N'FakPKol2',      1, 0),
    (N'EM',         N'dbo.FakturPostav', N'FakPEM',        1, 0),
    (N'EM2',        N'dbo.FakturPostav', N'FakPEM2',       1, 0),
    (N'Cena',       N'dbo.FakturPostav', N'FakPCenaEM',    1, 1),
    (N'Cena',       N'dbo.FakturPostav', N'FakPCena',      2, 1),
    (N'Napomena',   N'dbo.FakturPostav', N'FakPOpomba',    1, 0);

IF OBJECT_ID(N'tempdb..#izbor') IS NOT NULL DROP TABLE #izbor;
SELECT  p.Polje, p.Tabela, MAX(CAST(p.Obavezno AS int)) AS Obavezno,
        (SELECT TOP 1 k.Kolona FROM #kolona k WHERE k.Polje = p.Polje AND COL_LENGTH(k.Tabela, k.Kolona) IS NOT NULL ORDER BY k.Redosled) AS Kolona
INTO    #izbor
FROM    #kolona p
GROUP BY p.Polje, p.Tabela;

/* 2. Pogled ------------------------------------------------------------- */
DECLARE @k nvarchar(max), @sql nvarchar(max), @masa nvarchar(max), @kada nvarchar(max);
DECLARE @broj sysname, @datum sysname, @partner sysname, @nazivPart sysname, @valuta sysname, @faktura sysname, @zap sysname, @rb sysname,
        @sifra sysname, @naziv sysname, @kol sysname, @kol2 sysname, @em sysname, @em2 sysname, @cena sysname, @napomena sysname;
SELECT @broj = MAX(CASE WHEN Polje = N'Broj' THEN Kolona END), @datum = MAX(CASE WHEN Polje = N'Datum' THEN Kolona END),
       @partner = MAX(CASE WHEN Polje = N'Partner' THEN Kolona END), @nazivPart = MAX(CASE WHEN Polje = N'NazivPart' THEN Kolona END),
       @valuta = MAX(CASE WHEN Polje = N'Valuta' THEN Kolona END), @faktura = MAX(CASE WHEN Polje = N'Faktura' THEN Kolona END),
       @zap = MAX(CASE WHEN Polje = N'Zap' THEN Kolona END), @rb = MAX(CASE WHEN Polje = N'RB' THEN Kolona END),
       @sifra = MAX(CASE WHEN Polje = N'Sifra' THEN Kolona END), @naziv = MAX(CASE WHEN Polje = N'Naziv' THEN Kolona END),
       @kol = MAX(CASE WHEN Polje = N'Kol' THEN Kolona END), @kol2 = MAX(CASE WHEN Polje = N'Kol2' THEN Kolona END),
       @cena = MAX(CASE WHEN Polje = N'Cena' THEN Kolona END), @napomena = MAX(CASE WHEN Polje = N'Napomena' THEN Kolona END),
       @em = MAX(CASE WHEN Polje = N'EM' THEN Kolona END), @em2 = MAX(CASE WHEN Polje = N'EM2' THEN Kolona END)
FROM #izbor;

-- Masa (bruto, t): količina čija je jedinica mere „T“ (kao PonPEM2 = 'T' uz PonPKol2 u ponudama). Kad jedinica mere
-- postoji, a nijedna nije „T“, masa nije poznata; kad jedinica mere ne postoji, uzima se druga količina (pretpostavka).
SET @kada = N'';
IF @em2 IS NOT NULL AND @kol2 IS NOT NULL
    SET @kada = @kada + N' WHEN UPPER(RTRIM(CAST(s.' + QUOTENAME(@em2) + N' AS nvarchar(10)))) IN (N''T'', N''TONA'') THEN CAST(s.' + QUOTENAME(@kol2) + N' AS decimal(14,3))';
IF @em IS NOT NULL AND @kol IS NOT NULL
    SET @kada = @kada + N' WHEN UPPER(RTRIM(CAST(s.' + QUOTENAME(@em) + N' AS nvarchar(10)))) IN (N''T'', N''TONA'') THEN CAST(s.' + QUOTENAME(@kol) + N' AS decimal(14,3))';
SET @masa = CASE WHEN @em IS NULL AND @em2 IS NULL AND @kol2 IS NOT NULL THEN N'CAST(s.' + QUOTENAME(@kol2) + N' AS decimal(14,3))' ELSE N'CAST(NULL AS decimal(14,3))' END;
IF @kada <> N'' SET @masa = N'CASE' + @kada + N' ELSE ' + @masa + N' END';

IF OBJECT_ID(N'dbo.Faktur') IS NOT NULL AND OBJECT_ID(N'dbo.FakturPostav') IS NOT NULL AND OBJECT_ID(N'dbo.MaticniPodatki') IS NOT NULL
   AND OBJECT_ID(N'dbo.Partnerji') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM #izbor WHERE Obavezno = 1 AND Kolona IS NULL)
BEGIN
    SET @k = CASE WHEN @napomena IS NULL THEN N'CAST(N'''' AS nvarchar(255))' ELSE N'CAST(ISNULL(s.' + QUOTENAME(@napomena) + N', N'''') AS nvarchar(255))' END;
    SET @sql = N'CREATE VIEW planiranje.OP_vFakturaLargo
AS
SELECT  CAST(CAST(f.' + QUOTENAME(@broj) + N' AS nvarchar(20)) AS nvarchar(20)) COLLATE DATABASE_DEFAULT AS Faktura,
        CAST(f.' + QUOTENAME(@datum) + N' AS date) AS Datum,
        CAST(f.' + QUOTENAME(@partner) + N' AS int) AS PartnerID,
        CAST(' + CASE WHEN @nazivPart IS NULL THEN N'RTRIM(pa.PaNaziv)' ELSE N'COALESCE(RTRIM(pa.PaNaziv), RTRIM(f.' + QUOTENAME(@nazivPart) + N'))' END + N' AS nvarchar(100)) COLLATE DATABASE_DEFAULT AS Partner,
        ' + ISNULL(N'CAST(s.' + QUOTENAME(@zap) + N' AS int)', N'CAST(NULL AS int)') + N' AS StavkaZap,
        ' + ISNULL(N'CAST(s.' + QUOTENAME(@rb) + N' AS int)', N'CAST(NULL AS int)') + N' AS RB,
        CAST(s.' + QUOTENAME(@sifra) + N' AS int) AS ArtikalSifra,
        ' + ISNULL(N'CAST(RTRIM(s.' + QUOTENAME(@naziv) + N') AS nvarchar(100))', N'CAST(NULL AS nvarchar(100))') + N' COLLATE DATABASE_DEFAULT AS NazivNaFakturi,
        CAST(RTRIM(m.MpNaziv) + CASE WHEN ISNULL(RTRIM(m.MpDoNaziv), N'''') IN (N'''', RTRIM(m.MpNaziv)) THEN N'''' ELSE N'' '' + RTRIM(m.MpDoNaziv) END AS nvarchar(100)) COLLATE DATABASE_DEFAULT AS NazivArtikla,
        CAST(RTRIM(m.MpNaziv) AS nvarchar(35)) COLLATE DATABASE_DEFAULT AS ArtikalNaziv,
        CAST(RTRIM(m.MpDoNaziv) AS nvarchar(60)) COLLATE DATABASE_DEFAULT AS ArtikalDoNaziv,
        ' + ISNULL(N'CAST(s.' + QUOTENAME(@kol) + N' AS decimal(14,3))', N'CAST(NULL AS decimal(14,3))') + N' AS Kolicina,
        ' + ISNULL(N'CAST(s.' + QUOTENAME(@kol2) + N' AS decimal(14,3))', N'CAST(NULL AS decimal(14,3))') + N' AS Kolicina2,
        ' + ISNULL(N'CAST(RTRIM(s.' + QUOTENAME(@em) + N') AS nvarchar(10))', N'CAST(NULL AS nvarchar(10))') + N' COLLATE DATABASE_DEFAULT AS JM,
        ' + ISNULL(N'CAST(RTRIM(s.' + QUOTENAME(@em2) + N') AS nvarchar(10))', N'CAST(NULL AS nvarchar(10))') + N' COLLATE DATABASE_DEFAULT AS JM2,
        ' + @masa + N' AS Masa,
        CAST(s.' + QUOTENAME(@cena) + N' AS decimal(14,2)) AS Cena,
        ' + ISNULL(N'CAST(RTRIM(f.' + QUOTENAME(@valuta) + N') AS nvarchar(3))', N'CAST(NULL AS nvarchar(3))') + N' COLLATE DATABASE_DEFAULT AS Valuta,
        CAST(CASE WHEN n.i > 0 THEN NULLIF(LEFT(x.r, PATINDEX(N''%[^0-9]%'', x.r + N''x'') - 1), N'''') END AS nvarchar(24)) COLLATE DATABASE_DEFAULT AS NHM,
        o.t COLLATE DATABASE_DEFAULT AS Napomena
FROM    dbo.Faktur f
JOIN    dbo.FakturPostav s ON s.' + QUOTENAME(@faktura) + N' = f.' + QUOTENAME(@broj) + N'
LEFT JOIN dbo.Partnerji pa ON pa.PaSifra = f.' + QUOTENAME(@partner) + N'
LEFT JOIN dbo.MaticniPodatki m ON m.MpSifra = s.' + QUOTENAME(@sifra) + N'
CROSS APPLY (SELECT ' + @k + N' AS t) o
CROSS APPLY (SELECT PATINDEX(N''%NHM%'', o.t) AS i) n
CROSS APPLY (SELECT REPLACE(REPLACE(REPLACE(REPLACE(SUBSTRING(o.t, n.i + 3, 60), N'':'', N''''), N''-'', N''''), N''.'', N''''), N'' '', N'''') AS r) x';
END
-- Prazan pogled (iste kolone) kad nema tabela Larga, kad kolone nisu prepoznate ili kad pravljenje pogleda ne uspe.
DECLARE @prazan nvarchar(max) = N'CREATE VIEW planiranje.OP_vFakturaLargo
AS
SELECT CAST(NULL AS nvarchar(20)) AS Faktura, CAST(NULL AS date) AS Datum, CAST(NULL AS int) AS PartnerID, CAST(NULL AS nvarchar(100)) AS Partner,
       CAST(NULL AS int) AS StavkaZap, CAST(NULL AS int) AS RB, CAST(NULL AS int) AS ArtikalSifra, CAST(NULL AS nvarchar(100)) AS NazivNaFakturi,
       CAST(NULL AS nvarchar(100)) AS NazivArtikla, CAST(NULL AS nvarchar(35)) AS ArtikalNaziv, CAST(NULL AS nvarchar(60)) AS ArtikalDoNaziv,
       CAST(NULL AS decimal(14,3)) AS Kolicina, CAST(NULL AS decimal(14,3)) AS Kolicina2,
       CAST(NULL AS nvarchar(10)) AS JM, CAST(NULL AS nvarchar(10)) AS JM2, CAST(NULL AS decimal(14,3)) AS Masa,
       CAST(NULL AS decimal(14,2)) AS Cena, CAST(NULL AS nvarchar(3)) AS Valuta, CAST(NULL AS nvarchar(24)) AS NHM, CAST(NULL AS nvarchar(255)) AS Napomena
WHERE 1 = 0';
IF @sql IS NOT NULL
BEGIN
    BEGIN TRY
        EXEC (@sql);
        PRINT N'OP_vFakturaLargo: napravljen nad dbo.Faktur i dbo.FakturPostav.';
    END TRY
    BEGIN CATCH
        PRINT N'OP_vFakturaLargo: pravljenje nije uspelo (' + ERROR_MESSAGE() + N'); napravljen je PRAZAN pogled. Pošaljite izveštaj ispod.';
        IF OBJECT_ID(N'planiranje.OP_vFakturaLargo', N'V') IS NULL EXEC (@prazan);
    END CATCH
END
ELSE
BEGIN
    EXEC (@prazan);
    PRINT N'OP_vFakturaLargo: PRAZAN. Nema tabela Larga ili nisu prepoznate kolone: pošaljite izveštaj ispod.';
END
GO

/* 3. Izveštaj ----------------------------------------------------------- */
SELECT N'Kolona Larga za pogled' AS Provera, Polje, Tabela, ISNULL(Kolona, N'(nema)') AS Kolona,
       CASE WHEN Obavezno = 1 THEN N'obavezna' ELSE N'' END AS Obavezno
FROM #izbor ORDER BY Tabela, Polje;

SELECT N'Kolone tabela Larga' AS Provera, OBJECT_SCHEMA_NAME(c.object_id) + N'.' + OBJECT_NAME(c.object_id) AS Tabela, c.column_id, c.name AS Kolona,
       TYPE_NAME(c.user_type_id) AS Tip, c.max_length
FROM sys.columns c
WHERE c.object_id IN (OBJECT_ID(N'dbo.Faktur'), OBJECT_ID(N'dbo.FakturPostav'))
ORDER BY 2, 3;

SELECT N'Stavki faktura u pogledu' AS Provera, COUNT(*) AS Stavki, MIN(Datum) AS Od, MAX(Datum) AS Do,
       SUM(CASE WHEN NazivArtikla IS NULL THEN 1 ELSE 0 END) AS BezArtiklaUMaticnim,
       SUM(CASE WHEN NazivNaFakturi IS NOT NULL AND NazivArtikla IS NOT NULL AND NazivNaFakturi <> NazivArtikla THEN 1 ELSE 0 END) AS NazivNaFakturiDrugaciji
FROM planiranje.OP_vFakturaLargo;

-- Gde je masa: jedinice mere uz prvu i drugu količinu (Masa je količina sa jedinicom „T“).
SELECT TOP 20 N'Jedinice mere na stavkama' AS Provera, ISNULL(JM, N'(nema)') AS JM, ISNULL(JM2, N'(nema)') AS JM2, COUNT(*) AS Stavki,
       SUM(CASE WHEN Masa IS NOT NULL THEN 1 ELSE 0 END) AS SaMasom, MIN(Kolicina) AS MinKol, MAX(Kolicina) AS MaxKol, MIN(Kolicina2) AS MinKol2, MAX(Kolicina2) AS MaxKol2
FROM planiranje.OP_vFakturaLargo GROUP BY JM, JM2 ORDER BY COUNT(*) DESC;

DROP TABLE #izbor;
DROP TABLE #kolona;
PRINT N'OP_039 završena.';
GO

/* Poništavanje (ručno): DROP VIEW planiranje.OP_vFakturaLargo; */
