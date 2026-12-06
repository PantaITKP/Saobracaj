/* =====================================================================
   OP_053_TurnusObrazacPremestaj.sql
   Turnus po obrascu, ručne izmene smena i premeštaj u drugu stanicu po periodu
   (ZADATAK_TURNUS_GANTOGRAM.md, odeljak 2).

   - OP_Turnus.Obrazac: oznake dana odvojene zarezom (D dnevna, N noćna,
     - slobodan), npr. D,N,-,-; najviše 31 dan. Turnus „Dan 07–19 / noć 19–07 /
     2 slobodna“ (D,N,-,-) dodaje se ako ga nema.
   - OP_Smena.Razlog i UmestoDeSifra (zamena: radnik radi umesto nekoga).
     Ručna izmena je i dalje Izvor = RUCNO; ponovno generisanje je ne dira.
   - planiranje.OP_OsobljeStanica: premeštaj (PREMESTAJ) i teren (TEREN) po
     periodu Od–Do; funkcije OP_fMaticnaNaDan i OP_fMaticnaPeriod.
   - Jednokratni prenos terena: radnik sa Teren = 1 i stanicom na terenu, a
     bez zapisa u OP_OsobljeStanica, dobija TEREN od danas, bez kraja.
     Kolone Teren i TerenStanicaID ostaju.
   - Parametar TURNUS_MIN_ODMOR_H (12 h): najkraći odmor između dve smene
     pri ručnoj izmeni na gantogramu osoblja.
   - U dbo se ništa ne upisuje.
   - Može da se pokrene više puta.
   - Pokreće se ručno, posle OP_052 (na radnoj bazi pokreće korisnik).
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ARITHABORT ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

/* 1. Obrazac turnusa ------------------------------------------------- */
-- 31 oznaka i 30 zareza = 61 znak.
IF COL_LENGTH(N'planiranje.OP_Turnus', N'Obrazac') IS NULL
BEGIN
    ALTER TABLE planiranje.OP_Turnus ADD Obrazac nvarchar(61) NULL;
    PRINT N'1. OP_Turnus.Obrazac dodat.';
END
GO

-- Prva verzija ograničenja (crtica na kraju zagrade) propuštala je druga slova; zamenjuje se.
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_Turnus_Obrazac' AND definition LIKE N'%DN,-%')
    ALTER TABLE planiranje.OP_Turnus DROP CONSTRAINT CK_OP_Turnus_Obrazac;
GO

IF OBJECT_ID(N'planiranje.CK_OP_Turnus_Obrazac', N'C') IS NULL
BEGIN
    -- Samo D, N, - i zarez; svaka oznaka je jedan znak, bez praznih oznaka; najviše 31 dan.
    -- Crtica je prva u zagradi, inače je SQL Server čita kao opseg.
    ALTER TABLE planiranje.OP_Turnus ADD CONSTRAINT CK_OP_Turnus_Obrazac CHECK (
        Obrazac IS NULL OR (
            Obrazac COLLATE Latin1_General_BIN NOT LIKE N'%[^-DN,]%'
        AND Obrazac COLLATE Latin1_General_BIN NOT LIKE N'%[-DN][-DN]%'
        AND Obrazac NOT LIKE N'%,,%'
        AND Obrazac NOT LIKE N',%'
        AND Obrazac NOT LIKE N'%,'
        AND LEN(Obrazac) > 0
        AND LEN(Obrazac) - LEN(REPLACE(Obrazac, N',', N'')) + 1 <= 31));
    PRINT N'1. CK_OP_Turnus_Obrazac dodat.';
END
GO

IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Turnus WHERE Naziv = N'Dan 07–19 / noć 19–07 / 2 slobodna')
BEGIN
    -- DanaRada/DanaOdmora zbog CK_OP_Turnus_Rad i starih ekrana; generator koristi Obrazac.
    INSERT planiranje.OP_Turnus (Naziv, Pocetak, TrajanjeMin, DanaRada, DanaOdmora, Nocna, Aktivan, Obrazac)
    VALUES (N'Dan 07–19 / noć 19–07 / 2 slobodna', CAST('07:00' AS time(0)), 720, 2, 2, 0, 1, N'D,N,-,-');
    PRINT N'1. Turnus D,N,-,- dodat.';
END
GO

/* 2. Ručne izmene smena ---------------------------------------------- */
IF COL_LENGTH(N'planiranje.OP_Smena', N'Razlog') IS NULL
BEGIN
    ALTER TABLE planiranje.OP_Smena ADD Razlog nvarchar(200) NULL;
    PRINT N'2. OP_Smena.Razlog dodat.';
END
GO

-- Bez stranog ključa: OP_Smena.DeSifra već ima kaskadno brisanje prema OP_OsobljePlan.
IF COL_LENGTH(N'planiranje.OP_Smena', N'UmestoDeSifra') IS NULL
BEGIN
    ALTER TABLE planiranje.OP_Smena ADD UmestoDeSifra int NULL;
    PRINT N'2. OP_Smena.UmestoDeSifra dodat.';
END
GO

/* 3. Premeštaj i teren po periodu ------------------------------------ */
IF OBJECT_ID(N'planiranje.OP_OsobljeStanica', N'U') IS NULL
BEGIN
    CREATE TABLE planiranje.OP_OsobljeStanica
    (
        ID          int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_OsobljeStanica PRIMARY KEY,
        DeSifra     int            NOT NULL CONSTRAINT FK_OP_OsobljeStanica_Osoba REFERENCES planiranje.OP_OsobljePlan(DeSifra) ON DELETE CASCADE,
        StanicaID   int            NOT NULL CONSTRAINT FK_OP_OsobljeStanica_Stanica REFERENCES planiranje.OP_Stanice(ID),
        [Od]        date           NOT NULL,
        [Do]        date           NULL,      -- prazno = do daljeg
        Vrsta       nvarchar(10)   NOT NULL CONSTRAINT CK_OP_OsobljeStanica_Vrsta CHECK (Vrsta IN (N'PREMESTAJ', N'TEREN')),
        Napomena    nvarchar(300)  NULL,
        Kreirao     nvarchar(50)   NOT NULL CONSTRAINT DF_OP_OsobljeStanica_Kreirao DEFAULT (SUSER_SNAME()),
        Kreirano    datetime2(0)   NOT NULL CONSTRAINT DF_OP_OsobljeStanica_Kreirano DEFAULT (SYSDATETIME()),
        CONSTRAINT CK_OP_OsobljeStanica_Period CHECK ([Do] IS NULL OR [Do] >= [Od])
    );
    PRINT N'3. OP_OsobljeStanica napravljena.';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.OP_OsobljeStanica') AND name = N'IX_OP_OsobljeStanica_Osoba')
BEGIN
    CREATE INDEX IX_OP_OsobljeStanica_Osoba ON planiranje.OP_OsobljeStanica (DeSifra, [Od], [Do]);
    PRINT N'3. IX_OP_OsobljeStanica_Osoba napravljen.';
END
GO

-- Matična stanica radnika na dan: period iz OP_OsobljeStanica koji pokriva taj dan (kasniji početak ima prednost),
-- inače stalna matična stanica iz OP_OsobljePlan.
IF OBJECT_ID(N'planiranje.OP_fMaticnaNaDan', N'FN') IS NULL
    EXEC (N'CREATE FUNCTION planiranje.OP_fMaticnaNaDan (@DeSifra int, @Datum date) RETURNS int AS BEGIN RETURN NULL; END');
GO
ALTER FUNCTION planiranje.OP_fMaticnaNaDan (@DeSifra int, @Datum date)
RETURNS int
AS
BEGIN
    DECLARE @s int;
    SELECT TOP (1) @s = x.StanicaID
    FROM   planiranje.OP_OsobljeStanica x
    WHERE  x.DeSifra = @DeSifra AND x.[Od] <= @Datum AND (x.[Do] IS NULL OR x.[Do] >= @Datum)
    ORDER  BY x.[Od] DESC, x.ID DESC;
    IF @s IS NULL
        SELECT @s = p.MaticnaStanicaID FROM planiranje.OP_OsobljePlan p WHERE p.DeSifra = @DeSifra;
    RETURN @s;
END
GO

-- Isto za period (do 10.000 dana), za brzo čitanje na gantogramu: jedan red po radniku i danu.
-- Vrsta je NULL kad važi stalna matična stanica.
IF OBJECT_ID(N'planiranje.OP_fMaticnaPeriod', N'IF') IS NULL
    EXEC (N'CREATE FUNCTION planiranje.OP_fMaticnaPeriod (@od date, @do date) RETURNS TABLE AS RETURN (SELECT 1 AS x)');
GO
ALTER FUNCTION planiranje.OP_fMaticnaPeriod (@od date, @do date)
RETURNS TABLE
AS
RETURN
(
    WITH C (x) AS (SELECT x FROM (VALUES (0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) AS v (x)),
    N (i) AS (
        SELECT TOP (CASE WHEN @do >= @od THEN DATEDIFF(day, @od, @do) + 1 ELSE 0 END)
               ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1
        FROM C a CROSS JOIN C b CROSS JOIN C c CROSS JOIN C d),
    D (Datum) AS (SELECT DATEADD(day, i, @od) FROM N)
    SELECT p.DeSifra, d.Datum, COALESCE(s.StanicaID, p.MaticnaStanicaID) AS StanicaID, s.Vrsta
    FROM   planiranje.OP_OsobljePlan p
    CROSS  JOIN D d
    OUTER  APPLY (SELECT TOP (1) x.StanicaID, x.Vrsta
                  FROM   planiranje.OP_OsobljeStanica x
                  WHERE  x.DeSifra = p.DeSifra AND x.[Od] <= d.Datum AND (x.[Do] IS NULL OR x.[Do] >= d.Datum)
                  ORDER  BY x.[Od] DESC, x.ID DESC) s
);
GO

/* 4. Jednokratni prenos postojećeg terena ---------------------------- */
-- Kolone Teren i TerenStanicaID postoje posle dorade 2 (OP_041/OP_042); na starijoj šemi korak se preskače.
IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'Teren') IS NOT NULL AND COL_LENGTH(N'planiranje.OP_OsobljePlan', N'TerenStanicaID') IS NOT NULL
BEGIN
    EXEC (N'INSERT planiranje.OP_OsobljeStanica (DeSifra, StanicaID, [Od], [Do], Vrsta, Napomena, Kreirao)
        SELECT p.DeSifra, p.TerenStanicaID, CAST(GETDATE() AS date), NULL, N''TEREN'', N''Prenos iz OP_OsobljePlan.Teren (OP_053)'', N''OP_053''
        FROM   planiranje.OP_OsobljePlan p
        WHERE  p.Teren = 1 AND p.TerenStanicaID IS NOT NULL
          AND  NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljeStanica s WHERE s.DeSifra = p.DeSifra);
        PRINT N''4. Teren prenet u OP_OsobljeStanica: '' + CAST(@@ROWCOUNT AS nvarchar(10));');
END
ELSE PRINT N'4. OP_OsobljePlan nema kolone Teren/TerenStanicaID; prenos terena preskočen.';
GO

/* 5. Parametri gantograma osoblja ------------------------------------ */
-- TURNUS_POKRIVENOST_MIN važi za sve stanice; stanica sa drugim minimumom dobija svoj red (StanicaID) na ekranu Parametri.
INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, Opis, Izmenio)
SELECT s.Kljuc, s.Vrednost, s.Jedinica, s.Opis, N'OP_053'
FROM (VALUES
    (N'TURNUS_MIN_ODMOR_H',     12.0, N'h', N'Najkraći odmor između dve smene pri ručnoj izmeni na gantogramu osoblja (kraći traži potvrdu)'),
    (N'TURNUS_POKRIVENOST_MIN',  1.0, N'br', N'Najmanje dnevnih i noćnih smena po danu u stanici, za MŠ i PM posebno (gantogram osoblja, nepopunjeno radno mesto)')
) AS s (Kljuc, Vrednost, Jedinica, Opis)
WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri t
                  WHERE t.Kljuc = s.Kljuc AND t.StanicaID IS NULL AND t.StanicaDoID IS NULL AND t.SerijaID IS NULL);
PRINT N'5. Parametri gantograma osoblja: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' novih.';
GO

PRINT N'OP_053 završena.';
GO
