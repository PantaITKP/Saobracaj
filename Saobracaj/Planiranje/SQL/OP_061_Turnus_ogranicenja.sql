/* =====================================================================
   OP_061_Turnus_ogranicenja.sql
   Turnusi – ograničenja i smena po izboru (KP-26-12-09-Turnusi ograničenja).

   1. planiranje.OP_TurnusOgranicenje – šifarnik ograničenja:
        MS = najviše BrojSmena smena u bilo kojih BrojDana uzastopnih dana (klizni prozor);
        OP = posle dostignutog maksimuma (MS istog turnusa) obavezan odmor od Sati h;
        MO = najmanji odmor između kraja jedne i početka sledeće smene, Sati h;
        MD = najviše Sati h rada u bilo kojih 24 h.
      CHECK: tip, obavezna polja po tipu (polja koja tip ne koristi su NULL), opsezi.
   2. planiranje.OP_TurnusOgranicenjeVeza – ograničenja koja važe za turnus
      (PK TurnusID + OgranicenjeID, FK na oba).
   3. planiranje.OP_TurnusPraviloDan – smena po izboru (dan ili noć):
        - Tip 'I' (CHECK CK_OP_TurnusPraviloDan_Tip se zamenjuje proširenim);
        - VarijantaAID, VarijantaBID (FK na OP_TurnusPraviloDan), Podrazumevana ('A'/'B');
        - CHECK CK_OP_TurnusPraviloDan_Izbor: tip I ima obe (različite) varijante i podrazumevanu,
          bez početka i trajanja, BrojDana = 1 i Smena = 1; ostali tipovi nemaju varijante.
      Da su varijante pravila tipa D ili N (a ne I) proverava aplikacija pri čuvanju i OP_004 (29),
      jer CHECK ne vidi drugi red.
   Početni primeri se NE upisuju. Postojeći podaci (pravila, turnusi, stavke) se ne menjaju.

   Pravila: SQL Server 2008 R2, nivo kompatibilnosti 80 (bez APPLY, THROW, IIF, CONCAT, FORMAT).
   Bez DROP TABLE i bez brisanja podataka. Nove tabele i kolone kroz dinamički SQL u istoj
   transakciji. Može da se pokrene više puta.

   Pokretanje (@Commit je red „INSERT #Cfg VALUES (0); -- POTVRDI“ ispod):
     0 = proba: sve se izvrši i proveri, pa ROLLBACK (podrazumevano)
     1 = COMMIT, samo ako su sve provere prošle
   Iz PowerShell-a: Pokreni-OpSql.ps1 -Fajl OP_061_Turnus_ogranicenja.sql [-Potvrdi]
   (izlaz u OP_061_Turnus_ogranicenja.proba.log / .log). Posle: OP_004_Provera.sql.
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

DECLARE @n int, @greske int, @poruka nvarchar(2048), @definicija nvarchar(max);
SET @greske = 0;

PRINT N'=== OP_061 | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';

/* ---------- Preduslov: OP_060 ---------- */
IF OBJECT_ID(N'planiranje.OP_TurnusPraviloDan', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TurnusStavka', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_Turnus', N'U') IS NULL
BEGIN
    RAISERROR(N'OP_061: nedostaje OP_TurnusPraviloDan / OP_TurnusStavka – prvo OP_060. Ništa nije menjano.', 16, 1);
    RETURN;
END

/* ---------- Stanje pre (podaci korisnika se ne smeju promeniti) ---------- */
CREATE TABLE #Broj (Faza nvarchar(10) COLLATE DATABASE_DEFAULT NOT NULL, Tabela nvarchar(100) COLLATE DATABASE_DEFAULT NOT NULL, Redova int NULL, Kontrola int NULL);
INSERT #Broj SELECT N'PRE', N'OP_TurnusPraviloMesec', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, BrojDana, BrojSmena, Opis, Aktivan)) FROM planiranje.OP_TurnusPraviloMesec;
INSERT #Broj SELECT N'PRE', N'OP_TurnusPraviloDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Tip, Pocetak, TrajanjeH, BrojDana, Smena, Opis, Aktivan)) FROM planiranje.OP_TurnusPraviloDan;
INSERT #Broj SELECT N'PRE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Aktivan, Obrazac)) FROM planiranje.OP_Turnus;
INSERT #Broj SELECT N'PRE', N'OP_TurnusStavka', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, TurnusID, RB, PraviloDanID)) FROM planiranje.OP_TurnusStavka;
SELECT Faza, Tabela, Redova, Kontrola FROM #Broj;

BEGIN TRY
    BEGIN TRANSACTION;

    /* ================= 1. Šifarnik ograničenja ================= */
    IF OBJECT_ID(N'planiranje.OP_TurnusOgranicenje', N'U') IS NULL
    BEGIN
        EXEC (N'CREATE TABLE planiranje.OP_TurnusOgranicenje
        (
            ID           int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TurnusOgranicenje PRIMARY KEY,
            Naziv        nvarchar(100) NOT NULL,
            -- MS najviše smena u danima, OP odmor posle maksimuma, MO najmanji odmor između smena, MD najviše sati rada u 24 h
            Tip          char(2)       NOT NULL CONSTRAINT CK_OP_TurnusOgranicenje_Tip CHECK (Tip IN (''MS'', ''OP'', ''MO'', ''MD'')),
            BrojSmena    int           NULL,
            BrojDana     int           NULL,
            Sati         decimal(5,2)  NULL,
            Opis         nvarchar(500) NULL,
            Aktivan      bit           NOT NULL CONSTRAINT DF_OP_TurnusOgranicenje_Aktivan DEFAULT (1),
            Izmenio      nvarchar(50)  NULL,
            DatumIzmene  datetime      NULL CONSTRAINT DF_OP_TurnusOgranicenje_DatumIzmene DEFAULT (GETDATE()),
            -- Obavezna polja po tipu; polja koja tip ne koristi su prazna.
            CONSTRAINT CK_OP_TurnusOgranicenje_Polja CHECK (
                (Tip = ''MS'' AND BrojSmena IS NOT NULL AND BrojDana IS NOT NULL AND Sati IS NULL)
             OR (Tip IN (''OP'', ''MO'', ''MD'') AND Sati IS NOT NULL AND BrojSmena IS NULL AND BrojDana IS NULL)),
            -- Opsezi: 1–31 dan, 1..BrojDana smena, sati > 0 (najviše 24 za MD, 240 za odmor).
            CONSTRAINT CK_OP_TurnusOgranicenje_Vrednosti CHECK (
                (BrojDana IS NULL OR BrojDana BETWEEN 1 AND 31)
            AND (BrojSmena IS NULL OR (BrojSmena >= 1 AND (BrojDana IS NULL OR BrojSmena <= BrojDana)))
            AND (Sati IS NULL OR (Sati > 0 AND Sati <= 240 AND (Tip <> ''MD'' OR Sati <= 24))))
        );');
        PRINT N'1. Tabela OP_TurnusOgranicenje napravljena.';
    END
    ELSE PRINT N'1. OP_TurnusOgranicenje već postoji.';

    /* ================= 2. Veza turnus – ograničenje ================= */
    IF OBJECT_ID(N'planiranje.OP_TurnusOgranicenjeVeza', N'U') IS NULL
    BEGIN
        EXEC (N'CREATE TABLE planiranje.OP_TurnusOgranicenjeVeza
        (
            TurnusID      int NOT NULL CONSTRAINT FK_OP_TurnusOgranicenjeVeza_Turnus REFERENCES planiranje.OP_Turnus (ID),
            OgranicenjeID int NOT NULL CONSTRAINT FK_OP_TurnusOgranicenjeVeza_Ogranicenje REFERENCES planiranje.OP_TurnusOgranicenje (ID),
            CONSTRAINT PK_OP_TurnusOgranicenjeVeza PRIMARY KEY (TurnusID, OgranicenjeID)
        );');
        PRINT N'2. Tabela OP_TurnusOgranicenjeVeza napravljena.';
    END
    ELSE PRINT N'2. OP_TurnusOgranicenjeVeza već postoji.';

    /* ================= 3. Smena po izboru u OP_TurnusPraviloDan ================= */
    IF COL_LENGTH(N'planiranje.OP_TurnusPraviloDan', N'VarijantaAID') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_TurnusPraviloDan ADD VarijantaAID int NULL;');
        PRINT N'3. Kolona VarijantaAID dodata.';
    END
    IF COL_LENGTH(N'planiranje.OP_TurnusPraviloDan', N'VarijantaBID') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_TurnusPraviloDan ADD VarijantaBID int NULL;');
        PRINT N'3. Kolona VarijantaBID dodata.';
    END
    IF COL_LENGTH(N'planiranje.OP_TurnusPraviloDan', N'Podrazumevana') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_TurnusPraviloDan ADD Podrazumevana char(1) NULL;');
        PRINT N'3. Kolona Podrazumevana dodata.';
    END
    IF OBJECT_ID(N'planiranje.FK_OP_TurnusPraviloDan_VarijantaA', N'F') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_TurnusPraviloDan ADD CONSTRAINT FK_OP_TurnusPraviloDan_VarijantaA FOREIGN KEY (VarijantaAID) REFERENCES planiranje.OP_TurnusPraviloDan (ID);');
        PRINT N'3. FK_OP_TurnusPraviloDan_VarijantaA dodat.';
    END
    IF OBJECT_ID(N'planiranje.FK_OP_TurnusPraviloDan_VarijantaB', N'F') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_TurnusPraviloDan ADD CONSTRAINT FK_OP_TurnusPraviloDan_VarijantaB FOREIGN KEY (VarijantaBID) REFERENCES planiranje.OP_TurnusPraviloDan (ID);');
        PRINT N'3. FK_OP_TurnusPraviloDan_VarijantaB dodat.';
    END

    -- Tip: proširenje sa 'I'. Zamenjuje se samo CHECK (isti naziv), podaci se ne menjaju.
    SELECT @definicija = definition FROM sys.check_constraints
    WHERE parent_object_id = OBJECT_ID(N'planiranje.OP_TurnusPraviloDan') AND name = N'CK_OP_TurnusPraviloDan_Tip';
    IF @definicija IS NULL OR @definicija NOT LIKE N'%''I''%'
    BEGIN
        IF OBJECT_ID(N'planiranje.CK_OP_TurnusPraviloDan_Tip', N'C') IS NOT NULL
            EXEC (N'ALTER TABLE planiranje.OP_TurnusPraviloDan DROP CONSTRAINT CK_OP_TurnusPraviloDan_Tip;');
        EXEC (N'ALTER TABLE planiranje.OP_TurnusPraviloDan WITH CHECK ADD CONSTRAINT CK_OP_TurnusPraviloDan_Tip CHECK (Tip IN (''D'', ''N'', ''S'', ''K'', ''O'', ''I''));');
        PRINT N'3. CK_OP_TurnusPraviloDan_Tip: dodat tip I (smena po izboru).';
    END
    ELSE PRINT N'3. CK_OP_TurnusPraviloDan_Tip već dozvoljava tip I.';

    IF OBJECT_ID(N'planiranje.CK_OP_TurnusPraviloDan_Izbor', N'C') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_TurnusPraviloDan WITH CHECK ADD CONSTRAINT CK_OP_TurnusPraviloDan_Izbor CHECK (
                (Tip = ''I'' AND VarijantaAID IS NOT NULL AND VarijantaBID IS NOT NULL AND VarijantaAID <> VarijantaBID
                     AND Podrazumevana IN (''A'', ''B'') AND Pocetak IS NULL AND TrajanjeH IS NULL AND BrojDana = 1 AND Smena = 1)
             OR (Tip <> ''I'' AND VarijantaAID IS NULL AND VarijantaBID IS NULL AND Podrazumevana IS NULL));');
        PRINT N'3. CK_OP_TurnusPraviloDan_Izbor dodat.';
    END

    /* ================= Provere ================= */
    SELECT @n = COUNT(*) FROM sys.objects WHERE schema_id = SCHEMA_ID(N'planiranje') AND name IN (
        N'PK_OP_TurnusOgranicenje', N'CK_OP_TurnusOgranicenje_Tip', N'CK_OP_TurnusOgranicenje_Polja', N'CK_OP_TurnusOgranicenje_Vrednosti',
        N'PK_OP_TurnusOgranicenjeVeza', N'FK_OP_TurnusOgranicenjeVeza_Turnus', N'FK_OP_TurnusOgranicenjeVeza_Ogranicenje',
        N'FK_OP_TurnusPraviloDan_VarijantaA', N'FK_OP_TurnusPraviloDan_VarijantaB', N'CK_OP_TurnusPraviloDan_Tip', N'CK_OP_TurnusPraviloDan_Izbor');
    IF @n <> 11
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: ograničenja (PK / CHECK / FK): ' + CAST(@n AS nvarchar(10)) + N' od 11.'; END
    IF COL_LENGTH(N'planiranje.OP_TurnusPraviloDan', N'VarijantaAID') IS NULL OR COL_LENGTH(N'planiranje.OP_TurnusPraviloDan', N'VarijantaBID') IS NULL
       OR COL_LENGTH(N'planiranje.OP_TurnusPraviloDan', N'Podrazumevana') IS NULL
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: nedostaje kolona VarijantaAID / VarijantaBID / Podrazumevana.'; END
    -- Nijedan CHECK nije onemogućen ili nepouzdan (WITH CHECK nad postojećim podacima).
    SELECT @n = COUNT(*) FROM sys.check_constraints WHERE name IN (N'CK_OP_TurnusPraviloDan_Tip', N'CK_OP_TurnusPraviloDan_Izbor') AND (is_disabled = 1 OR is_not_trusted = 1);
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: CHECK na OP_TurnusPraviloDan nije pouzdan (' + CAST(@n AS nvarchar(10)) + N').'; END

    -- Podaci korisnika nepromenjeni (broj redova i kontrolni zbir).
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPraviloMesec', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, BrojDana, BrojSmena, Opis, Aktivan)) FROM planiranje.OP_TurnusPraviloMesec;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPraviloDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Tip, Pocetak, TrajanjeH, BrojDana, Smena, Opis, Aktivan)) FROM planiranje.OP_TurnusPraviloDan;
    INSERT #Broj SELECT N'POSLE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Aktivan, Obrazac)) FROM planiranje.OP_Turnus;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusStavka', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, TurnusID, RB, PraviloDanID)) FROM planiranje.OP_TurnusStavka;
    SELECT @n = COUNT(*) FROM #Broj a JOIN #Broj p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela
    WHERE a.Faza = N'POSLE' AND (ISNULL(a.Redova, -1) <> ISNULL(p.Redova, -1) OR ISNULL(a.Kontrola, -1) <> ISNULL(p.Kontrola, -1));
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: podaci korisnika su se promenili (' + CAST(@n AS nvarchar(10)) + N' tabela).'; END

    -- Nove tabele i kolone bez početnih primera (posle prvog pokretanja: koliko je korisnik uneo).
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_TurnusOgranicenje', N'@x int OUTPUT', @x = @n OUTPUT;
    INSERT #Broj VALUES (N'POSLE', N'OP_TurnusOgranicenje', @n, NULL);
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_TurnusOgranicenjeVeza', N'@x int OUTPUT', @x = @n OUTPUT;
    INSERT #Broj VALUES (N'POSLE', N'OP_TurnusOgranicenjeVeza', @n, NULL);
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_TurnusPraviloDan WHERE Tip = ''I''', N'@x int OUTPUT', @x = @n OUTPUT;
    INSERT #Broj VALUES (N'POSLE', N'OP_TurnusPraviloDan tipa I', @n, NULL);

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
        PRINT N'COMMIT – OP_061 upisana.';
    END
    ELSE
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROBA – ROLLBACK (provera prošla). Za upis postaviti @Commit = 1 (red INSERT #Cfg VALUES (1)).';
    END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    SET @poruka = N'OP_061 prekinuta, ROLLBACK: ' + ERROR_MESSAGE();
    RAISERROR(@poruka, 16, 1);
END CATCH
GO
