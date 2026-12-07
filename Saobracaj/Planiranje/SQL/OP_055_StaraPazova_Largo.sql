/* =====================================================================
   OP_055_StaraPazova_Largo.sql
   Ispravka veze Stara Pazova ↔ Largo (dbo.stanice).

   Problem: stanica 324 „Stara Pazova“ (Registar, M1/M4) ima IzvorniID = 323, a u Largu je
   323 „Stari Popovac“ (Stara Pazova je 322). Red je nastao iz Larga kao Stari Popovac, Registar
   ga je preimenovao u Stara Pazova, a veza je ostala. Zato Lead/Ponude za Staru Pazovu pišu
   Largo naziv „Stari Popovac“ (relacija, artikal), a stari naziv „Stari Popovac“ vodi na Pazovu.
   Najave (Otpravna/Uputna = 322) već idu preko duplikata 323 (IzvorniID 322, DuplikatOd 324).

   Šta radi:
   - 324 Stara Pazova: IzvorniID = NULL (veza 322 ide preko duplikata 323, kao u PonudeRepo/JobsRepo),
     NazivStari = NULL.
   - 1709 Stari Popovac (Registar, MP11): IzvorniID = 323 (Largo „Stari Popovac“), ako je slobodan.
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT samo ako provere prođu).
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_055_StaraPazova_Largo.sql [-Potvrdi]  ili SSMS.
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
    RAISERROR(N'OP_055: u ovoj konekciji je otvorena transakcija – uradite ROLLBACK ili otvorite novi prozor.', 16, 1);
    SET NOEXEC ON;
END
IF OBJECT_ID(N'tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
GO
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
GO
-- Očekivano stanje pre ispravke; ako nije takvo, ništa se ne menja.
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice WHERE ID = 324 AND Naziv = N'Stara Pazova' AND IzvorniID = 323)
   OR NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice WHERE ID = 323 AND IzvorniID = 322 AND DuplikatOd = 324)
   OR NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice WHERE ID = 1709 AND Naziv = N'Stari Popovac' AND IzvorniID IS NULL)
   OR NOT EXISTS (SELECT 1 FROM dbo.stanice WHERE ID = 322 AND RTRIM(Opis) = N'Stara Pazova')
   OR NOT EXISTS (SELECT 1 FROM dbo.stanice WHERE ID = 323 AND RTRIM(Opis) = N'Stari Popovac')
BEGIN
    RAISERROR(N'OP_055: stanje nije kao očekivano (324/323/1709 ili dbo.stanice 322/323) – ništa se ne menja.', 16, 1);
    SET NOEXEC ON;
END
GO
SELECT N'Pre' AS Provera, s.ID, s.Naziv, s.NazivStari, s.IzvorniID, RTRIM(ds.Opis) AS NazivLargo, s.DuplikatOd, s.Aktivna
FROM planiranje.OP_Stanice s LEFT JOIN dbo.stanice ds ON ds.ID = s.IzvorniID
WHERE s.ID IN (323, 324, 1709) ORDER BY s.ID;
GO
BEGIN TRAN;
GO
UPDATE planiranje.OP_Stanice SET IzvorniID = NULL, NazivStari = NULL, DatumAzuriranja = SYSDATETIME() WHERE ID = 324 AND IzvorniID = 323;
PRINT N'OP_055: Stara Pazova (324) – ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' red.';
UPDATE planiranje.OP_Stanice SET IzvorniID = 323, DatumAzuriranja = SYSDATETIME() WHERE ID = 1709 AND IzvorniID IS NULL;
PRINT N'OP_055: Stari Popovac (1709) – ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' red.';

-- Kao PonudeRepo: Largo naziv preko stanice ili njenog duplikata.
SELECT N'Posle' AS Provera, s.ID, s.Naziv, s.NazivStari, COALESCE(s.IzvorniID, d.IzvorniID) AS IzvorniID, RTRIM(ds.Opis) AS NazivLargo
FROM planiranje.OP_Stanice s
OUTER APPLY (SELECT TOP 1 x.IzvorniID FROM planiranje.OP_Stanice x WHERE x.DuplikatOd = s.ID AND x.IzvorniID IS NOT NULL ORDER BY x.ID) d
LEFT JOIN dbo.stanice ds ON ds.ID = COALESCE(s.IzvorniID, d.IzvorniID)
WHERE s.ID IN (324, 1709) ORDER BY s.ID;
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_055: transakcija nije otvorena.', 16, 1); SET NOEXEC ON; END
GO
DECLARE @ok bit;
SET @ok = CASE WHEN EXISTS (
        SELECT 1 FROM planiranje.OP_Stanice s
        JOIN planiranje.OP_Stanice d ON d.DuplikatOd = s.ID AND d.IzvorniID = 322
        WHERE s.ID = 324 AND s.IzvorniID IS NULL)
    AND EXISTS (SELECT 1 FROM planiranje.OP_Stanice WHERE ID = 1709 AND IzvorniID = 323)
    THEN 1 ELSE 0 END;
IF @ok = 1 AND (SELECT Potvrdi FROM #Cfg) = 1
BEGIN
    COMMIT;
    PRINT N'OP_055: COMMIT.';
END
ELSE
BEGIN
    ROLLBACK;
    IF @ok = 0 PRINT N'OP_055: provera posle ispravke nije prošla – ROLLBACK.';
    ELSE PRINT N'OP_055: PROBA – ROLLBACK (provere prošle).';
END
GO
SET NOEXEC OFF;
GO
