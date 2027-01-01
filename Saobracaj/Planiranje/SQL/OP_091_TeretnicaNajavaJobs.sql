/* =====================================================================
   OP_091_TeretnicaNajavaJobs.sql
   Teretnice po broju JOBS-a i po broju najave (zahtev 008, 01.01.2027).

   - planiranje.OP_vTeretnicaNajava (zbir teretnica po broju u
     dbo.TeretnicaStavke.IDNajave) dobija i redove za JOBS prenet iz najave
     koji nema svoju teretnicu: takav JOBS dobija zbir teretnica izvorne
     najave (OP_Jobs.IzvornaNajavaID). Inače planiranje ne vidi mase
     prenetih poslova.
   - JOBS sa svojom teretnicom ostaje na svom zbiru (bez sabiranja sa najavom).
   - Stari IDNajave se ne menja. Kolone pogleda ostaju iste
     (NajavaID, BrutoZbir, DuzinaM, BrojKola).

   - U dbo se ništa ne menja. Može da se pokrene više puta.
   - Pokreće se ručno, posle OP_030 (i OP_043). Aplikacija radi i bez nje
     (JOBS bez svoje teretnice tada nema zbir teretnice).
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO
IF OBJECT_ID(N'planiranje.OP_Jobs', N'U') IS NULL
    RAISERROR(N'Prvo pokrenuti OP_030_Jobs.sql.', 16, 1);
IF COL_LENGTH(N'planiranje.OP_Jobs', N'IzvornaNajavaID') IS NULL
    RAISERROR(N'Kolona planiranje.OP_Jobs.IzvornaNajavaID ne postoji.', 16, 1);
IF COL_LENGTH(N'dbo.TeretnicaStavke', N'IDNajave') IS NULL OR COL_LENGTH(N'dbo.TeretnicaStavke', N'Tara') IS NULL OR COL_LENGTH(N'dbo.TeretnicaStavke', N'Neto') IS NULL
    RAISERROR(N'dbo.TeretnicaStavke nema kolone IDNajave, Tara i Neto.', 16, 1);
GO

DECLARE @duz nvarchar(100), @telo nvarchar(max), @sql nvarchar(max);
SET @duz = CASE WHEN COL_LENGTH('dbo.TeretnicaStavke','Duzina') IS NOT NULL THEN N'SUM(CAST(ts.Duzina AS decimal(10,2)))' ELSE N'CAST(NULL AS decimal(10,2))' END;
SET @telo = N'
AS
WITH t AS (
    SELECT  ts.IDNajave AS NajavaID,
            SUM(ISNULL(CAST(ts.Tara AS decimal(12,3)), 0) + ISNULL(CAST(ts.Neto AS decimal(12,3)), 0)) AS BrutoZbir,   -- jedinica kao u Teretnici
            ' + @duz + N' AS DuzinaM,
            COUNT(*) AS BrojKola
    FROM    dbo.TeretnicaStavke ts
    WHERE   ts.IDNajave IS NOT NULL
    GROUP BY ts.IDNajave
)
SELECT  t.NajavaID, t.BrutoZbir, t.DuzinaM, t.BrojKola
FROM    t
UNION ALL
-- zahtev 008: JOBS prenet iz najave, bez svoje teretnice – zbir teretnica izvorne najave
SELECT  j.ID, t.BrutoZbir, t.DuzinaM, t.BrojKola
FROM    planiranje.OP_Jobs j
JOIN    t ON t.NajavaID = j.IzvornaNajavaID
WHERE   j.IzvornaNajavaID <> j.ID
  AND   NOT EXISTS (SELECT 1 FROM t AS t2 WHERE t2.NajavaID = j.ID);';
SET @sql = CASE WHEN OBJECT_ID(N'planiranje.OP_vTeretnicaNajava', N'V') IS NULL THEN N'CREATE' ELSE N'ALTER' END + N' VIEW planiranje.OP_vTeretnicaNajava' + @telo;
EXEC sys.sp_executesql @sql;
PRINT N'OP_091: planiranje.OP_vTeretnicaNajava – JOBS bez svoje teretnice dobija zbir izvorne najave.';
GO

/* Provera (samo čitanje): JOBS preneti iz najave i zbir koji sada vide */
SELECT TOP 20 j.ID AS JOBS, j.IzvornaNajavaID AS Najava, v.BrutoZbir, v.DuzinaM, v.BrojKola,
       CASE WHEN EXISTS (SELECT 1 FROM dbo.TeretnicaStavke s WHERE s.IDNajave = j.ID) THEN N'svoja' ELSE N'izvorne najave' END AS Teretnica
FROM   planiranje.OP_Jobs j
LEFT JOIN planiranje.OP_vTeretnicaNajava v ON v.NajavaID = j.ID
WHERE  j.IzvornaNajavaID IS NOT NULL
ORDER BY j.ID DESC;
GO
