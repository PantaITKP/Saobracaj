/* =====================================================================
   OP_960_DispMain_Dorade.sql
   Dorada forme DispMain (29.12.2026): nove kolone u dbo.OperativniPlanVozovi.
   - Announcement...2: druga najava istog voza (isti tipovi kao prva).
   - IsIZS: ručna trasa koju daje infrastruktura (IŽS); IsAdHoc za nju ostaje 0.
   - DissolvedMailUtc: kada je raspušten voz prvi put javljen u mailu.
   Skripta samo dodaje kolone i može da se pokrene više puta. Stara verzija aplikacije radi i posle nje.
   Pokretanje: @Potvrdi = 0 je proba (ROLLBACK), 1 je upis (COMMIT). Pokreće je korisnik u SSMS-u.
   Pokretati kada niko ne čuva vozove: dodavanje kolona kratko zaključava tabelu (čeka najviše 15 s, pa odustaje).
   Poništavanje je na dnu.
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
SET LOCK_TIMEOUT 15000;

DECLARE @Potvrdi bit;
SET @Potvrdi = 0;   -- 0 = proba, 1 = upis

DECLARE @pre int, @posle int, @redova int, @redovaPosle int, @greska nvarchar(2000);

IF DB_NAME() <> N'Perftech_Beograd'
    PRINT N'PAŽNJA: baza je ' + DB_NAME() + N', a ne Perftech_Beograd.';
IF OBJECT_ID(N'dbo.OperativniPlanVozovi', N'U') IS NULL
BEGIN
    RAISERROR(N'Tabela dbo.OperativniPlanVozovi ne postoji u ovoj bazi.', 16, 1);
    RETURN;
END;

BEGIN TRY
    BEGIN TRAN;

    SELECT @redova = COUNT(*) FROM dbo.OperativniPlanVozovi;
    SELECT @pre = COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.OperativniPlanVozovi')
        AND name IN (N'AnnouncementFullId2', N'AnnouncementNumber2', N'AnnouncementPayer2', N'AnnouncementWagons2', N'IsIZS', N'DissolvedMailUtc');

    IF COL_LENGTH(N'dbo.OperativniPlanVozovi', N'AnnouncementFullId2') IS NULL
        ALTER TABLE dbo.OperativniPlanVozovi ADD AnnouncementFullId2 nvarchar(100) NULL;
    IF COL_LENGTH(N'dbo.OperativniPlanVozovi', N'AnnouncementNumber2') IS NULL
        ALTER TABLE dbo.OperativniPlanVozovi ADD AnnouncementNumber2 nvarchar(100) NULL;
    IF COL_LENGTH(N'dbo.OperativniPlanVozovi', N'AnnouncementPayer2') IS NULL
        ALTER TABLE dbo.OperativniPlanVozovi ADD AnnouncementPayer2 nvarchar(500) NULL;
    IF COL_LENGTH(N'dbo.OperativniPlanVozovi', N'AnnouncementWagons2') IS NULL
        ALTER TABLE dbo.OperativniPlanVozovi ADD AnnouncementWagons2 nvarchar(200) NULL;
    IF COL_LENGTH(N'dbo.OperativniPlanVozovi', N'IsIZS') IS NULL
        ALTER TABLE dbo.OperativniPlanVozovi ADD IsIZS bit NOT NULL CONSTRAINT DF_OperativniPlanVozovi_IsIZS DEFAULT (0);
    IF COL_LENGTH(N'dbo.OperativniPlanVozovi', N'DissolvedMailUtc') IS NULL
        ALTER TABLE dbo.OperativniPlanVozovi ADD DissolvedMailUtc datetime NULL;

    -- Provera: svih šest kolona sa očekivanim tipom i isti broj redova.
    SELECT @posle = COUNT(*)
    FROM sys.columns k JOIN sys.types t ON t.user_type_id = k.user_type_id
    WHERE k.object_id = OBJECT_ID(N'dbo.OperativniPlanVozovi') AND
        (  (k.name = N'AnnouncementFullId2' AND t.name = N'nvarchar' AND k.max_length = 200 AND k.is_nullable = 1)
        OR (k.name = N'AnnouncementNumber2' AND t.name = N'nvarchar' AND k.max_length = 200 AND k.is_nullable = 1)
        OR (k.name = N'AnnouncementPayer2'  AND t.name = N'nvarchar' AND k.max_length = 1000 AND k.is_nullable = 1)
        OR (k.name = N'AnnouncementWagons2' AND t.name = N'nvarchar' AND k.max_length = 400 AND k.is_nullable = 1)
        OR (k.name = N'IsIZS'               AND t.name = N'bit' AND k.is_nullable = 0 AND k.default_object_id <> 0)
        OR (k.name = N'DissolvedMailUtc'    AND t.name = N'datetime' AND k.is_nullable = 1));
    SELECT @redovaPosle = COUNT(*) FROM dbo.OperativniPlanVozovi;

    PRINT N'Kolona pre: ' + CAST(@pre AS nvarchar(10)) + N' od 6, posle: ' + CAST(@posle AS nvarchar(10)) + N' od 6. Vozova: ' + CAST(@redovaPosle AS nvarchar(10)) + N'.';

    IF @posle <> 6 OR @redova <> @redovaPosle
    BEGIN
        ROLLBACK;
        PRINT N'PROVERA NIJE PROŠLA - ROLLBACK. Ništa nije promenjeno.';
    END
    ELSE IF @Potvrdi = 1
    BEGIN
        COMMIT;
        PRINT N'COMMIT - kolone su dodate.';
    END
    ELSE
    BEGIN
        ROLLBACK;
        PRINT N'PROBA - ROLLBACK (provera prošla). Za upis postavite @Potvrdi = 1.';
    END;
END TRY
BEGIN CATCH
    SET @greska = ERROR_MESSAGE();
    IF XACT_STATE() <> 0 ROLLBACK;
    RAISERROR(N'Skripta nije izvršena, ništa nije promenjeno: %s', 16, 1, @greska);
END CATCH;

/* ---------------------------------------------------------------------
   PONIŠTAVANJE (samo ako se vraća stara verzija aplikacije; briše drugu najavu, oznaku IŽS i oznaku maila)
   Prvo proveriti ima li podataka:
     SELECT COUNT(*) FROM dbo.OperativniPlanVozovi WHERE AnnouncementFullId2 IS NOT NULL OR IsIZS = 1 OR DissolvedMailUtc IS NOT NULL;

   BEGIN TRAN;
   ALTER TABLE dbo.OperativniPlanVozovi DROP CONSTRAINT DF_OperativniPlanVozovi_IsIZS;
   ALTER TABLE dbo.OperativniPlanVozovi DROP COLUMN AnnouncementFullId2, AnnouncementNumber2, AnnouncementPayer2, AnnouncementWagons2, IsIZS, DissolvedMailUtc;
   COMMIT;
   --------------------------------------------------------------------- */
