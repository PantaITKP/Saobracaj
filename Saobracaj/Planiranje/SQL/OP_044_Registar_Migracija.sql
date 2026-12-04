/* =====================================================================
   OP_044_Registar_Migracija.sql   (obnova posle OP_900, korak 2)
   Vraća verziju Registra "Migracija iz dbo.Pruga" kako ju je napravio
   OP_002 (deo 4): samo zaglavlja pruga iz dbo.Pruga, bez mesta.

   Zašto: pre OP_900 je ova verzija imala ID 1 i pruge 1–98, pa je uvoz
   Registar.xlsx dobio verziju 2 i pruge 99–189. Na te ID-jeve upućuju
   OP_MrezaVeza.PrugaID, OP_TaskStanica.PrugaID i OP_OsobljePruga.PrugaID.
   Posle ove skripte je sledeći ID pruge ponovo 99.

   - ID verzije = 1, ID pruge = dbo.Pruga.ID (SET IDENTITY_INSERT), IzvorniID = dbo.Pruga.ID.
   - Status ARHIVA (pre OP_900 je bila arhivirana uvozom Registra);
     važeća verzija dolazi tek iz ponovnog uvoza Registar.xlsx (OP_045).
   - Samo INSERT u praznu oblast ID-jeva; ništa se ne briše; dbo se samo čita.
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT, samo ako provere prođu).
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_044_Registar_Migracija.sql [-Potvrdi]
   Baza: SQL Server 2008 R2, nivo kompatibilnosti 80.
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ARITHABORT ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET NOEXEC OFF;
GO
-- #Cfg se ne briše (bez DROP): skripta se pokreće u novoj konekciji.
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
GO
/* ---------- Preduslovi ---------- */
DECLARE @g nvarchar(400);
IF OBJECT_ID(N'planiranje.OP_RegistarVerzija', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_Pruga', N'U') IS NULL
    SET @g = N'Nema OP_RegistarVerzija ili OP_Pruga (prvo OP_043).';
ELSE IF OBJECT_ID(N'dbo.Pruga', N'U') IS NULL
    SET @g = N'Nema dbo.Pruga.';
ELSE IF EXISTS (SELECT 1 FROM planiranje.OP_RegistarVerzija WHERE ID = 1)
    SET @g = N'OP_RegistarVerzija ID 1 već postoji – ništa se ne menja.';
ELSE IF EXISTS (SELECT 1 FROM planiranje.OP_Pruga WHERE ID <= 98 OR IzvorniID IS NOT NULL)
    SET @g = N'OP_Pruga već ima ID 1–98 ili pruge sa IzvorniID – ništa se ne menja.';
ELSE IF (SELECT COUNT(*) FROM dbo.Pruga) <> 98 OR (SELECT MIN(ID) FROM dbo.Pruga) <> 1 OR (SELECT MAX(ID) FROM dbo.Pruga) <> 98
    SET @g = N'dbo.Pruga nema tačno ID 1–98 – raspored ID-jeva ne bi bio isti kao pre OP_900.';
IF @g IS NOT NULL
BEGIN
    RAISERROR(N'OP_044: %s', 16, 1, @g);
    SET NOEXEC ON;
END
GO
SELECT N'PRE' AS Stanje,
       (SELECT COUNT(*) FROM planiranje.OP_RegistarVerzija) AS Verzija,
       (SELECT COUNT(*) FROM planiranje.OP_Pruga) AS Pruga,
       (SELECT COUNT(*) FROM planiranje.OP_PrugaMesto) AS Mesto,
       IDENT_CURRENT('planiranje.OP_Pruga') AS IdentPruga;
GO
BEGIN TRAN;
GO
/* ---------- 1. Verzija 1 (OP_002:130-133) ---------- */
SET IDENTITY_INSERT planiranje.OP_RegistarVerzija ON;
INSERT planiranje.OP_RegistarVerzija (ID, Naziv, Status, Izvor, Napomena, Uvezao, Potvrdio, Potvrdjeno)
VALUES (1, N'Migracija iz dbo.Pruga (samo zaglavlja)', N'ARHIVA', N'MIGRACIJA',
        N'Početno stanje pre prvog uvoza Registra.xlsx (OP_002). Vraćeno skriptom OP_044 posle OP_900 (03.12.2026).',
        N'OP_044', N'OP_044', SYSDATETIME());
PRINT N'1. OP_RegistarVerzija: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' red (ID 1, ARHIVA).';
SET IDENTITY_INSERT planiranje.OP_RegistarVerzija OFF;
GO
/* ---------- 2. Pruge 1–98 (OP_002:137-141) ---------- */
DECLARE @sql nvarchar(max);
SET @sql = N'
INSERT planiranje.OP_Pruga (ID, RegistarVerzijaID, IdentBroj, Naziv, Elektrificirana, IzvorniID)
SELECT  p.ID, 1, NULLIF(RTRIM(p.Oznaka), N''''), ISNULL(NULLIF(RTRIM(p.Opis), N''''), N''Pruga '' + CAST(p.ID AS nvarchar(10))),
        ' + CASE WHEN COL_LENGTH('dbo.Pruga', 'Elektrificirana') IS NOT NULL THEN N'CASE WHEN p.Elektrificirana > 0 THEN 1 ELSE 0 END' ELSE N'NULL' END + N',
        p.ID
FROM    dbo.Pruga p
ORDER BY p.ID;
PRINT N''2. OP_Pruga: '' + CAST(@@ROWCOUNT AS nvarchar(10)) + N'' redova (ID = dbo.Pruga.ID).'';';
SET IDENTITY_INSERT planiranje.OP_Pruga ON;
EXEC sys.sp_executesql @sql;
SET IDENTITY_INSERT planiranje.OP_Pruga OFF;
GO
/* ---------- 3. Provere i COMMIT / ROLLBACK ---------- */
DECLARE @greske int, @n int;
SET @greske = 0;
SELECT @n = COUNT(*) FROM planiranje.OP_Pruga WHERE RegistarVerzijaID = 1;
IF @n <> 98 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: verzija 1 ima ' + CAST(@n AS nvarchar(10)) + N' pruga (očekivano 98).'; END
SELECT @n = COUNT(*) FROM planiranje.OP_Pruga p JOIN dbo.Pruga d ON d.ID = p.ID WHERE p.IzvorniID = d.ID AND p.RegistarVerzijaID = 1;
IF @n <> 98 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: ID ili IzvorniID ne odgovara dbo.Pruga.ID (' + CAST(@n AS nvarchar(10)) + N').'; END
IF IDENT_CURRENT('planiranje.OP_Pruga') <> 98 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: IDENT_CURRENT(OP_Pruga) nije 98.'; END
IF EXISTS (SELECT 1 FROM planiranje.OP_RegistarVerzija WHERE Status = N'VAZECA') PRINT N'NAPOMENA: postoji važeća verzija.';

SELECT N'POSLE' AS Stanje,
       (SELECT COUNT(*) FROM planiranje.OP_RegistarVerzija) AS Verzija,
       (SELECT COUNT(*) FROM planiranje.OP_Pruga) AS Pruga,
       (SELECT MIN(ID) FROM planiranje.OP_Pruga) AS MinID,
       (SELECT MAX(ID) FROM planiranje.OP_Pruga) AS MaxID,
       (SELECT COUNT(*) FROM planiranje.OP_Pruga WHERE Elektrificirana = 1) AS Elektrificiranih,
       IDENT_CURRENT('planiranje.OP_Pruga') AS IdentPruga;
SELECT TOP 5 ID, RegistarVerzijaID, IdentBroj, Naziv, Elektrificirana, IzvorniID FROM planiranje.OP_Pruga ORDER BY ID;

IF @greske = 0 AND (SELECT Potvrdi FROM #Cfg) = 1
BEGIN
    COMMIT;
    PRINT N'OP_044: COMMIT (provere prošle).';
END
ELSE
BEGIN
    ROLLBACK;
    IF @greske > 0 PRINT N'OP_044: PROVERA PALA (' + CAST(@greske AS nvarchar(10)) + N') – ROLLBACK.';
    ELSE PRINT N'OP_044: PROBA – ROLLBACK (provera prošla).';
END
GO
SET NOEXEC OFF;
GO
