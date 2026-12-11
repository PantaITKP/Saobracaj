/* =====================================================================
   OP_063_Turnus_izmena_plana.sql
   Turnusi – ručna izmena predloga plana (KP-26-12-10-Turnusi izmena plana).

   1. planiranje.OP_TurnusPomakPromena – izmena turnusa / pomaka radnika od datuma:
        ID, DeSifra (FK OP_OsobljePlan), OdDatuma date, TurnusID (FK OP_Turnus),
        Pomak int (dan ciklusa, od 0, koji radnik ima na OdDatuma), Razlog nvarchar(200) NULL,
        PromenioUloga char(1) (P planer / R radnik / G generator), Izmenio, DatumIzmene;
        UNIQUE (DeSifra, OdDatuma).
      Generator (Generiši, automatska dopuna, preračun posle izmene) za radnika i dan d koristi poslednji red sa
      OdDatuma <= d; bez takvog reda važe OP_OsobljePlan.TurnusID / TurnusPomak (od datuma početka stanice) kao do sada.
      Upisuju ga: „od ovog dana nadalje“ (pomeranje i zamena), ± pomak na tabu Generisanje i promena turnusa na Osoblju.
   2. planiranje.OP_TurnusPomakPromenaIstorija – kopija reda pre izmene i brisanja (posle prvog upisa) + radnja, ko, kada, uloga.
   Postojeći plan (OP_TurnusPlanDan, OP_Smena) i ostali podaci se NE menjaju (broj redova i kontrolni zbir pre i posle).

   Pravila: SQL Server 2008 R2, nivo kompatibilnosti 80 (bez APPLY, THROW, IIF, CONCAT, FORMAT).
   Bez DROP TABLE i bez brisanja podataka. Nove tabele kroz dinamički SQL u istoj transakciji. Može da se pokrene više puta.

   Pokretanje (@Commit je red „INSERT #Cfg VALUES (0); -- POTVRDI“ ispod):
     0 = proba: sve se izvrši i proveri, pa ROLLBACK (podrazumevano)
     1 = COMMIT, samo ako su sve provere prošle
   Iz PowerShell-a: Pokreni-OpSql.ps1 -Fajl OP_063_Turnus_izmena_plana.sql [-Potvrdi]
   (izlaz u OP_063_Turnus_izmena_plana.proba.log / .log). Posle: OP_004_Provera.sql (provere 36–39).
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ARITHABORT ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI   (@Commit: 0 = proba / ROLLBACK, 1 = COMMIT)
GO
DECLARE @Commit bit;
SELECT @Commit = Potvrdi FROM #Cfg;

DECLARE @n int, @m int, @greske int, @poruka nvarchar(2048);
SET @greske = 0;

PRINT N'=== OP_063 | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';

/* ---------- Preduslov: OP_062 ---------- */
IF OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TurnusPlanDanIstorija', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TurnusStanica', N'U') IS NULL
   OR COL_LENGTH(N'planiranje.OP_OsobljePlan', N'TurnusPomak') IS NULL
   OR COL_LENGTH(N'planiranje.OP_Smena', N'PlanDanID') IS NULL
BEGIN
    RAISERROR(N'OP_063: nedostaju tabele OP_062 (OP_TurnusPlanDan, OP_TurnusStanica, OP_OsobljePlan.TurnusPomak) – prvo OP_062. Ništa nije menjano.', 16, 1);
    RETURN;
END

/* ---------- Stanje pre (podaci se ne smeju promeniti) ---------- */
CREATE TABLE #Broj (Faza nvarchar(10) COLLATE DATABASE_DEFAULT NOT NULL, Tabela nvarchar(100) COLLATE DATABASE_DEFAULT NOT NULL, Redova int NULL, Kontrola int NULL);
INSERT #Broj SELECT N'PRE', N'OP_TurnusPlanDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Napomena, MaticnaStanicaID)) FROM planiranje.OP_TurnusPlanDan;
INSERT #Broj SELECT N'PRE', N'OP_TurnusPlanDanIstorija', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, PlanDanID, Radnja, Promenio, Uloga)) FROM planiranje.OP_TurnusPlanDanIstorija;
INSERT #Broj SELECT N'PRE', N'OP_Smena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, PlanDanID)) FROM planiranje.OP_Smena;
INSERT #Broj SELECT N'PRE', N'OP_OsobljePlan (turnus, pomak, stanica, aktivan)', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, TurnusID, TurnusPomak, MaticnaStanicaID, Aktivan)) FROM planiranje.OP_OsobljePlan;
INSERT #Broj SELECT N'PRE', N'OP_TurnusStanica', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(MaticnaStanicaID, DatumPocetka)) FROM planiranje.OP_TurnusStanica;
INSERT #Broj SELECT N'PRE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Aktivan, Obrazac, MesecPraviloID)) FROM planiranje.OP_Turnus;
INSERT #Broj SELECT N'PRE', N'OP_TurnusStavka', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, TurnusID, RB, PraviloDanID)) FROM planiranje.OP_TurnusStavka;
SELECT Faza, Tabela, Redova, Kontrola FROM #Broj;

BEGIN TRY
    BEGIN TRANSACTION;

    /* ================= 1. Izmena turnusa / pomaka od datuma ================= */
    IF OBJECT_ID(N'planiranje.OP_TurnusPomakPromena', N'U') IS NULL
    BEGIN
        EXEC (N'CREATE TABLE planiranje.OP_TurnusPomakPromena
        (
            ID            int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TurnusPomakPromena PRIMARY KEY,
            DeSifra       int           NOT NULL CONSTRAINT FK_OP_TurnusPomakPromena_Osoba REFERENCES planiranje.OP_OsobljePlan (DeSifra),
            -- Od ovog dana (uključivo) do sledećeg reda istog radnika.
            OdDatuma      date          NOT NULL,
            TurnusID      int           NOT NULL CONSTRAINT FK_OP_TurnusPomakPromena_Turnus REFERENCES planiranje.OP_Turnus (ID),
            -- Dan ciklusa (od 0) koji radnik ima na OdDatuma.
            Pomak         int           NOT NULL CONSTRAINT CK_OP_TurnusPomakPromena_Pomak CHECK (Pomak >= 0),
            Razlog        nvarchar(200) NULL,
            -- P planer, R radnik (tražio promenu), G generator
            PromenioUloga char(1)       NOT NULL CONSTRAINT DF_OP_TurnusPomakPromena_Uloga DEFAULT (''P'')
                                        CONSTRAINT CK_OP_TurnusPomakPromena_Uloga CHECK (PromenioUloga IN (''P'', ''R'', ''G'')),
            Izmenio       nvarchar(50)  NULL,
            DatumIzmene   datetime      NULL CONSTRAINT DF_OP_TurnusPomakPromena_DatumIzmene DEFAULT (GETDATE()),
            CONSTRAINT UX_OP_TurnusPomakPromena UNIQUE (DeSifra, OdDatuma)
        );');
        PRINT N'1. Tabela OP_TurnusPomakPromena napravljena.';
    END
    ELSE PRINT N'1. OP_TurnusPomakPromena već postoji.';

    /* ================= 2. Istorija izmena ================= */
    IF OBJECT_ID(N'planiranje.OP_TurnusPomakPromenaIstorija', N'U') IS NULL
    BEGIN
        -- Bez FK: istorija ostaje i kad se red izmene ukloni („Vrati na predlog“, poništavanje).
        EXEC (N'CREATE TABLE planiranje.OP_TurnusPomakPromenaIstorija
        (
            ID            int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TurnusPomakPromenaIstorija PRIMARY KEY,
            PromenaID     int           NULL,
            DeSifra       int           NOT NULL,
            OdDatuma      date          NOT NULL,
            TurnusID      int           NULL,
            Pomak         int           NULL,
            Razlog        nvarchar(200) NULL,
            PromenioUloga char(1)       NULL,
            Izmenio       nvarchar(50)  NULL,
            DatumIzmene   datetime      NULL,
            -- POMERANJE, ZAMENA, POMAK, TURNUS (Osoblje), PREDLOG (vrati na predlog), PONISTI
            Radnja        nvarchar(20)  NOT NULL,
            Promenio      nvarchar(50)  NOT NULL,
            Promenjeno    datetime      NOT NULL CONSTRAINT DF_OP_TurnusPomakPromenaIstorija_Promenjeno DEFAULT (GETDATE()),
            Uloga         char(1)       NOT NULL CONSTRAINT CK_OP_TurnusPomakPromenaIstorija_Uloga CHECK (Uloga IN (''P'', ''R'', ''G''))
        );');
        PRINT N'2. Tabela OP_TurnusPomakPromenaIstorija napravljena.';
    END
    ELSE PRINT N'2. OP_TurnusPomakPromenaIstorija već postoji.';
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.OP_TurnusPomakPromenaIstorija') AND name = N'IX_OP_TurnusPomakPromenaIstorija_Osoba')
    BEGIN
        EXEC (N'CREATE INDEX IX_OP_TurnusPomakPromenaIstorija_Osoba ON planiranje.OP_TurnusPomakPromenaIstorija (DeSifra, OdDatuma);');
        PRINT N'2. IX_OP_TurnusPomakPromenaIstorija_Osoba napravljen.';
    END

    /* ================= Provere ================= */
    SELECT @n = COUNT(*) FROM sys.objects WHERE schema_id = SCHEMA_ID(N'planiranje') AND name IN (
        N'PK_OP_TurnusPomakPromena', N'FK_OP_TurnusPomakPromena_Osoba', N'FK_OP_TurnusPomakPromena_Turnus', N'CK_OP_TurnusPomakPromena_Pomak',
        N'DF_OP_TurnusPomakPromena_Uloga', N'CK_OP_TurnusPomakPromena_Uloga', N'DF_OP_TurnusPomakPromena_DatumIzmene', N'UX_OP_TurnusPomakPromena',
        N'PK_OP_TurnusPomakPromenaIstorija', N'DF_OP_TurnusPomakPromenaIstorija_Promenjeno', N'CK_OP_TurnusPomakPromenaIstorija_Uloga');
    IF @n <> 11
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: objekti (PK / FK / CHECK / DEFAULT / UNIQUE): ' + CAST(@n AS nvarchar(10)) + N' od 11.'; END
    SELECT @n = COUNT(*) FROM sys.check_constraints WHERE name IN (N'CK_OP_TurnusPomakPromena_Pomak', N'CK_OP_TurnusPomakPromena_Uloga', N'CK_OP_TurnusPomakPromenaIstorija_Uloga')
                                                       AND (is_disabled = 1 OR is_not_trusted = 1);
    SELECT @m = COUNT(*) FROM sys.foreign_keys WHERE name IN (N'FK_OP_TurnusPomakPromena_Osoba', N'FK_OP_TurnusPomakPromena_Turnus') AND (is_disabled = 1 OR is_not_trusted = 1);
    IF @n + @m > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: CHECK / FK nije pouzdan (' + CAST(@n + @m AS nvarchar(10)) + N').'; END

    -- UNIQUE (DeSifra, OdDatuma): jedan red po radniku i danu.
    SELECT @n = COUNT(*) FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.OP_TurnusPomakPromena') AND is_unique_constraint = 1;
    IF @n <> 1 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: UNIQUE (DeSifra, OdDatuma) nedostaje.'; END
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM sys.index_columns ic JOIN sys.indexes i ON i.object_id = ic.object_id AND i.index_id = ic.index_id
                         WHERE i.object_id = OBJECT_ID(N''planiranje.OP_TurnusPomakPromena'') AND i.is_unique_constraint = 1', N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n <> 2 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: UNIQUE nema tačno kolone DeSifra i OdDatuma.'; END

    -- Podaci nepromenjeni (broj redova i kontrolni zbir).
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPlanDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Napomena, MaticnaStanicaID)) FROM planiranje.OP_TurnusPlanDan;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPlanDanIstorija', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, PlanDanID, Radnja, Promenio, Uloga)) FROM planiranje.OP_TurnusPlanDanIstorija;
    INSERT #Broj SELECT N'POSLE', N'OP_Smena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, PlanDanID)) FROM planiranje.OP_Smena;
    INSERT #Broj SELECT N'POSLE', N'OP_OsobljePlan (turnus, pomak, stanica, aktivan)', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, TurnusID, TurnusPomak, MaticnaStanicaID, Aktivan)) FROM planiranje.OP_OsobljePlan;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusStanica', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(MaticnaStanicaID, DatumPocetka)) FROM planiranje.OP_TurnusStanica;
    INSERT #Broj SELECT N'POSLE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Aktivan, Obrazac, MesecPraviloID)) FROM planiranje.OP_Turnus;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusStavka', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, TurnusID, RB, PraviloDanID)) FROM planiranje.OP_TurnusStavka;
    SELECT @n = COUNT(*) FROM #Broj a JOIN #Broj p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela
    WHERE a.Faza = N'POSLE' AND (ISNULL(a.Redova, -1) <> ISNULL(p.Redova, -1) OR ISNULL(a.Kontrola, -1) <> ISNULL(p.Kontrola, -1));
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: postojeći podaci su se promenili (' + CAST(@n AS nvarchar(10)) + N' tabela).'; END

    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_TurnusPomakPromena', N'@x int OUTPUT', @x = @n OUTPUT;
    INSERT #Broj VALUES (N'POSLE', N'OP_TurnusPomakPromena', @n, NULL);
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_TurnusPomakPromenaIstorija', N'@x int OUTPUT', @x = @n OUTPUT;
    INSERT #Broj VALUES (N'POSLE', N'OP_TurnusPomakPromenaIstorija', @n, NULL);

    SELECT a.Tabela, p.Redova AS Pre, a.Redova AS Posle, CASE WHEN p.Kontrola IS NULL THEN N'' WHEN p.Kontrola = a.Kontrola THEN N'isti' ELSE N'RAZLIČIT' END AS KontrolniZbir
    FROM #Broj a LEFT JOIN #Broj p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela
    WHERE a.Faza = N'POSLE' ORDER BY a.Tabela;

    IF @greske > 0
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROVERA PALA (' + CAST(@greske AS nvarchar(10)) + N' grešaka) – ROLLBACK. Ništa nije upisano.';
    END
    ELSE IF @Commit = 1
    BEGIN
        COMMIT TRANSACTION;
        PRINT N'COMMIT – OP_063 upisana.';
    END
    ELSE
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROBA – ROLLBACK (provera prošla). Za upis postaviti @Commit = 1 (red INSERT #Cfg VALUES (1)).';
    END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    SET @poruka = N'OP_063 prekinuta, ROLLBACK: ' + ERROR_MESSAGE();
    RAISERROR(@poruka, 16, 1);
END CATCH
GO
