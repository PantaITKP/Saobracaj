/* =====================================================================
   OP_060_Turnus_pravila.sql
   Turnusi – novi izgled (KP-26-12-09-Turnusi pravila): šifarnik pravila
   (mesečna i dnevna), stavke turnusa, turnus radnika u OP_OsobljePlan.

   0. BRISANJE POSTOJEĆIH TURNUSA (samo pri prvom pokretanju, dok tabela
      planiranje.OP_TurnusStavka ne postoji; ponovno pokretanje ništa ne briše):
      - rezervne kopije (SELECT INTO) <tabela>_bak_<yyyyMMdd_HHmm>: OP_Turnus,
        OP_TurnusKorak, OP_OsobljeTurnus i svaka druga tabela sa FK na OP_Turnus
        (i kolone turnusa iz OP_OsobljePlan, ako postoje);
      - brišu se svi redovi iz OP_TurnusKorak, OP_OsobljeTurnus i OP_Turnus;
      - kolone turnusa u OP_OsobljePlan (TurnusID, TurnusPraviloID,
        TurnusPocetak, ako postoje) dobijaju NULL;
      - druga tabela sa FK na OP_Turnus: kolona koja dozvoljava NULL dobija NULL;
        ako ne dozvoljava, taj turnus se NE briše nego dobija Aktivan = 0 i ispiše se.
      - broj redova po tabeli pre i posle.
   1. planiranje.OP_TurnusPraviloMesec – pravila na nivou meseca
      (BrojSmena = najmanje smena u BrojDana dana).
   2. planiranje.OP_TurnusPraviloDan – pravila na nivou dana (stavke):
      Tip D dnevna, N noćna, S slobodan, K kod kuće, O ostalo.
   3. OP_Turnus.MesecPraviloID (FK → OP_TurnusPraviloMesec).
   4. planiranje.OP_TurnusStavka – stavke turnusa redom (RB), UNIQUE (TurnusID, RB).
   5. OP_OsobljePlan.TurnusID (FK → OP_Turnus) – turnus radnika (tab Osobe).
   6. Pogled OP_vOsoblje: TurnusID i TurnusNaziv iz OP_OsobljePlan.TurnusID;
      TurnusPocetak (OP_OsobljeTurnus), TerenOd, TerenDo ostaju; ostale kolone iste.
   Početni primeri se NE upisuju: nove tabele ostaju prazne.

   Pravila: SQL Server 2008 R2, nivo kompatibilnosti 80 (bez APPLY, THROW, IIF,
   CONCAT, FORMAT). Bez DROP TABLE. U dbo se ništa ne upisuje. Nove kolone i
   tabele kroz dinamički SQL u istoj transakciji. Može da se pokrene više puta.

   Pokretanje (@Commit je red „INSERT #Cfg VALUES (0); -- POTVRDI“ ispod):
     0 = proba: sve se izvrši i proveri, pa ROLLBACK (podrazumevano)
     1 = COMMIT, samo ako su sve provere prošle
   Iz PowerShell-a: Pokreni-OpSql.ps1 -Fajl OP_060_Turnus_pravila.sql [-Potvrdi]
   (izlaz u OP_060_Turnus_pravila.proba.log / .log). Posle: OP_004_Provera.sql.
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

DECLARE @sql nvarchar(max), @n int, @m int, @greske int, @brisanje bit, @sufiks nvarchar(20),
        @tabela nvarchar(300), @kopija nvarchar(300), @kolona sysname, @nullable bit, @fk sysname,
        @kolone nvarchar(max), @ocekivano042 nvarchar(max), @ocekivano056 nvarchar(max), @pogled bit, @poruka nvarchar(2048);
SET @greske = 0;
SET @pogled = 0;
SET @sufiks = N'_bak_' + CONVERT(nchar(8), GETDATE(), 112) + N'_' + REPLACE(CONVERT(nchar(5), GETDATE(), 108), N':', N'');

PRINT N'=== OP_060 | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';

/* ---------- Preduslovi (OP_001, OP_042, OP_053) ---------- */
IF OBJECT_ID(N'planiranje.OP_Turnus', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_OsobljeTurnus', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_OsobljePlan', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_OsobljeStanica', N'U') IS NULL
   OR COL_LENGTH(N'planiranje.OP_Turnus', N'Obrazac') IS NULL
   OR OBJECT_ID(N'planiranje.OP_vOsoblje', N'V') IS NULL
BEGIN
    RAISERROR(N'OP_060: nedostaje OP_Turnus.Obrazac, OP_OsobljeStanica ili OP_vOsoblje – prvo OP_053/OP_056. Ništa nije menjano.', 16, 1);
    RETURN;
END

-- Brisanje (tačka 0) samo pri prvom pokretanju.
SET @brisanje = CASE WHEN OBJECT_ID(N'planiranje.OP_TurnusStavka', N'U') IS NULL THEN 1 ELSE 0 END;
IF @brisanje = 0 PRINT N'0. OP_TurnusStavka već postoji – brisanje turnusa je urađeno ranije i preskače se.';

CREATE TABLE #FK (Tabela nvarchar(300) COLLATE DATABASE_DEFAULT NOT NULL, Kolona sysname COLLATE DATABASE_DEFAULT NOT NULL, Nullable bit NOT NULL, FK sysname COLLATE DATABASE_DEFAULT NOT NULL);
CREATE TABLE #Tabele (RB int IDENTITY(1,1), Tabela nvarchar(300) COLLATE DATABASE_DEFAULT NOT NULL);
CREATE TABLE #Broj (Faza nvarchar(10) COLLATE DATABASE_DEFAULT NOT NULL, Tabela nvarchar(300) COLLATE DATABASE_DEFAULT NOT NULL, Redova int NULL);
CREATE TABLE #Bak (Tabela nvarchar(300) COLLATE DATABASE_DEFAULT NOT NULL, Kopija nvarchar(300) COLLATE DATABASE_DEFAULT NOT NULL, Redova int NULL);
CREATE TABLE #Zadrzi (TurnusID int NOT NULL PRIMARY KEY, Razlog nvarchar(400) COLLATE DATABASE_DEFAULT NULL);

-- Svi strani ključevi koji pokazuju na OP_Turnus (jedna kolona po ključu).
INSERT #FK (Tabela, Kolona, Nullable, FK)
SELECT QUOTENAME(OBJECT_SCHEMA_NAME(fk.parent_object_id)) + N'.' + QUOTENAME(OBJECT_NAME(fk.parent_object_id)), c.name, c.is_nullable, fk.name
FROM   sys.foreign_keys fk
JOIN   sys.foreign_key_columns fc ON fc.constraint_object_id = fk.object_id
JOIN   sys.columns c ON c.object_id = fc.parent_object_id AND c.column_id = fc.parent_column_id
WHERE  fk.referenced_object_id = OBJECT_ID(N'planiranje.OP_Turnus');

SELECT N'FK na OP_Turnus' AS Provera, Tabela, Kolona, Nullable, FK FROM #FK ORDER BY Tabela, Kolona;

-- Tabele za brojanje i rezervne kopije: OP_Turnus, OP_TurnusKorak, OP_OsobljeTurnus i ostale sa FK na OP_Turnus.
INSERT #Tabele (Tabela) VALUES (N'[planiranje].[OP_Turnus]');
IF OBJECT_ID(N'planiranje.OP_TurnusKorak', N'U') IS NOT NULL INSERT #Tabele (Tabela) VALUES (N'[planiranje].[OP_TurnusKorak]');
INSERT #Tabele (Tabela) VALUES (N'[planiranje].[OP_OsobljeTurnus]');
INSERT #Tabele (Tabela)
SELECT DISTINCT f.Tabela FROM #FK f WHERE NOT EXISTS (SELECT 1 FROM #Tabele t WHERE t.Tabela = f.Tabela);

/* ---------- Stanje pre ---------- */
DECLARE cur CURSOR LOCAL FAST_FORWARD FOR SELECT Tabela FROM #Tabele ORDER BY RB;
OPEN cur;
FETCH NEXT FROM cur INTO @tabela;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'SELECT @x = COUNT(*) FROM ' + @tabela;
    EXEC sp_executesql @sql, N'@x int OUTPUT', @x = @n OUTPUT;
    INSERT #Broj (Faza, Tabela, Redova) VALUES (N'PRE', @tabela, @n);
    FETCH NEXT FROM cur INTO @tabela;
END
CLOSE cur; DEALLOCATE cur;
INSERT #Broj (Faza, Tabela, Redova) SELECT N'PRE', N'[planiranje].[OP_OsobljePlan]', COUNT(*) FROM planiranje.OP_OsobljePlan;
IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'TurnusID') IS NOT NULL
BEGIN
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_OsobljePlan WHERE TurnusID IS NOT NULL', N'@x int OUTPUT', @x = @n OUTPUT;
    INSERT #Broj (Faza, Tabela, Redova) VALUES (N'PRE', N'OP_OsobljePlan sa TurnusID', @n);
END
INSERT #Broj (Faza, Tabela, Redova) SELECT N'PRE', N'OP_Smena (samo pregled, ne menja se)', COUNT(*) FROM planiranje.OP_Smena;
SELECT Faza, Tabela, Redova FROM #Broj WHERE Faza = N'PRE';
SELECT N'Turnusi pre' AS Stanje, ID, Naziv, Aktivan, Obrazac FROM planiranje.OP_Turnus ORDER BY ID;

BEGIN TRY
    BEGIN TRANSACTION;

    /* ================= 0. Brisanje postojećih turnusa ================= */
    IF @brisanje = 1
    BEGIN
        -- 0a. Rezervne kopije celih tabela.
        DECLARE curB CURSOR LOCAL FAST_FORWARD FOR SELECT Tabela FROM #Tabele ORDER BY RB;
        OPEN curB;
        FETCH NEXT FROM curB INTO @tabela;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            -- [planiranje].[OP_Turnus] → [planiranje].[OP_Turnus_bak_yyyyMMdd_HHmm]
            SET @kopija = LEFT(@tabela, LEN(@tabela) - 1) + @sufiks + N']';
            IF OBJECT_ID(@kopija, N'U') IS NOT NULL
            BEGIN
                SET @greske = @greske + 1;
                PRINT N'GREŠKA: rezervna kopija ' + @kopija + N' već postoji (pokrenuti ponovo za minut).';
            END
            ELSE
            BEGIN
                SET @sql = N'SELECT * INTO ' + @kopija + N' FROM ' + @tabela + N'; SELECT @x = @@ROWCOUNT;';
                EXEC sp_executesql @sql, N'@x int OUTPUT', @x = @n OUTPUT;
                INSERT #Bak (Tabela, Kopija, Redova) VALUES (@tabela, @kopija, @n);
                PRINT N'0a. Rezervna kopija ' + @kopija + N': ' + CAST(@n AS nvarchar(10)) + N' redova.';
            END
            FETCH NEXT FROM curB INTO @tabela;
        END
        CLOSE curB; DEALLOCATE curB;

        -- 0b. Kolone turnusa u OP_OsobljePlan (ako postoje): kopija (DeSifra + kolone), pa NULL.
        SET @kolone = N'';
        IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'TurnusID') IS NOT NULL SET @kolone = @kolone + N', TurnusID';
        IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'TurnusPraviloID') IS NOT NULL SET @kolone = @kolone + N', TurnusPraviloID';
        IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'TurnusPocetak') IS NOT NULL SET @kolone = @kolone + N', TurnusPocetak';
        IF @kolone = N''
            PRINT N'0b. OP_OsobljePlan nema kolone turnusa (TurnusID, TurnusPraviloID, TurnusPocetak) – ništa za NULL.';
        ELSE
        BEGIN
            SET @kopija = N'[planiranje].[OP_OsobljePlan_turnus' + @sufiks + N']';
            SET @sql = N'SELECT DeSifra' + @kolone + N' INTO ' + @kopija + N' FROM planiranje.OP_OsobljePlan WHERE '
                     + REPLACE(STUFF(@kolone, 1, 2, N''), N', ', N' IS NOT NULL OR ') + N' IS NOT NULL; SELECT @x = @@ROWCOUNT;';
            EXEC sp_executesql @sql, N'@x int OUTPUT', @x = @n OUTPUT;
            INSERT #Bak (Tabela, Kopija, Redova) VALUES (N'[planiranje].[OP_OsobljePlan] (kolone turnusa)', @kopija, @n);
            SET @sql = N'UPDATE planiranje.OP_OsobljePlan SET ' + REPLACE(STUFF(@kolone, 1, 2, N''), N', ', N' = NULL, ') + N' = NULL WHERE '
                     + REPLACE(STUFF(@kolone, 1, 2, N''), N', ', N' IS NOT NULL OR ') + N' IS NOT NULL; SELECT @x = @@ROWCOUNT;';
            EXEC sp_executesql @sql, N'@x int OUTPUT', @x = @n OUTPUT;
            PRINT N'0b. OP_OsobljePlan: kolone turnusa (' + STUFF(@kolone, 1, 2, N'') + N') = NULL u ' + CAST(@n AS nvarchar(10)) + N' redova.';
        END

        -- 0c. Ostale tabele sa FK na OP_Turnus (osim OP_TurnusKorak, OP_OsobljeTurnus i OP_OsobljePlan, urađenih gore):
        --     kolona sa NULL → NULL; bez NULL → turnus se zadržava (Aktivan = 0).
        DECLARE curF CURSOR LOCAL FAST_FORWARD FOR
            SELECT Tabela, Kolona, Nullable, FK FROM #FK
            WHERE Tabela NOT IN (N'[planiranje].[OP_TurnusKorak]', N'[planiranje].[OP_OsobljeTurnus]', N'[planiranje].[OP_OsobljePlan]');
        OPEN curF;
        FETCH NEXT FROM curF INTO @tabela, @kolona, @nullable, @fk;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            IF @nullable = 1
            BEGIN
                SET @sql = N'UPDATE ' + @tabela + N' SET ' + QUOTENAME(@kolona) + N' = NULL WHERE ' + QUOTENAME(@kolona) + N' IS NOT NULL; SELECT @x = @@ROWCOUNT;';
                EXEC sp_executesql @sql, N'@x int OUTPUT', @x = @n OUTPUT;
                PRINT N'0c. ' + @tabela + N'.' + @kolona + N' = NULL (veza raskinuta): ' + CAST(@n AS nvarchar(10)) + N' redova.';
            END
            ELSE
            BEGIN
                SET @sql = N'INSERT #Zadrzi (TurnusID, Razlog) SELECT DISTINCT x.' + QUOTENAME(@kolona) + N', @r FROM ' + @tabela + N' x '
                         + N'WHERE x.' + QUOTENAME(@kolona) + N' IS NOT NULL AND NOT EXISTS (SELECT 1 FROM #Zadrzi z WHERE z.TurnusID = x.' + QUOTENAME(@kolona) + N'); SELECT @x = @@ROWCOUNT;';
                EXEC sp_executesql @sql, N'@r nvarchar(400), @x int OUTPUT', @r = @tabela, @x = @n OUTPUT;
                PRINT N'0c. ' + @tabela + N'.' + @kolona + N' ne dozvoljava NULL: turnusa koji se ne brišu: ' + CAST(@n AS nvarchar(10)) + N'.';
            END
            FETCH NEXT FROM curF INTO @tabela, @kolona, @nullable, @fk;
        END
        CLOSE curF; DEALLOCATE curF;

        -- 0d. Brisanje redova.
        IF OBJECT_ID(N'planiranje.OP_TurnusKorak', N'U') IS NOT NULL
        BEGIN
            EXEC sp_executesql N'DELETE FROM planiranje.OP_TurnusKorak WHERE TurnusID IS NOT NULL; SELECT @x = @@ROWCOUNT;', N'@x int OUTPUT', @x = @n OUTPUT;
            PRINT N'0d. Obrisano iz OP_TurnusKorak: ' + CAST(@n AS nvarchar(10)) + N'.';
        END
        DELETE FROM planiranje.OP_OsobljeTurnus WHERE TurnusID IS NOT NULL;
        PRINT N'0d. Obrisano iz OP_OsobljeTurnus: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N'.';
        DELETE t FROM planiranje.OP_Turnus t WHERE NOT EXISTS (SELECT 1 FROM #Zadrzi z WHERE z.TurnusID = t.ID);
        PRINT N'0d. Obrisano iz OP_Turnus: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N'.';
        UPDATE t SET Aktivan = 0 FROM planiranje.OP_Turnus t JOIN #Zadrzi z ON z.TurnusID = t.ID;
        IF @@ROWCOUNT > 0
            SELECT N'Turnus NIJE obrisan (FK bez NULL) – Aktivan = 0' AS Provera, t.ID, t.Naziv, z.Razlog
            FROM planiranje.OP_Turnus t JOIN #Zadrzi z ON z.TurnusID = t.ID;
    END

    /* ================= 1. Pravila na nivou meseca ================= */
    IF OBJECT_ID(N'planiranje.OP_TurnusPraviloMesec', N'U') IS NULL
    BEGIN
        EXEC (N'CREATE TABLE planiranje.OP_TurnusPraviloMesec
        (
            ID           int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TurnusPraviloMesec PRIMARY KEY,
            Naziv        nvarchar(100) NOT NULL,
            BrojDana     int           NOT NULL CONSTRAINT CK_OP_TurnusPraviloMesec_BrojDana CHECK (BrojDana BETWEEN 1 AND 31),
            BrojSmena    int           NOT NULL,
            Opis         nvarchar(500) NULL,
            Aktivan      bit           NOT NULL CONSTRAINT DF_OP_TurnusPraviloMesec_Aktivan DEFAULT (1),
            Izmenio      nvarchar(50)  NULL,
            DatumIzmene  datetime      NULL CONSTRAINT DF_OP_TurnusPraviloMesec_DatumIzmene DEFAULT (GETDATE()),
            -- BrojSmena je NAJMANJI broj smena u BrojDana dana.
            CONSTRAINT CK_OP_TurnusPraviloMesec_BrojSmena CHECK (BrojSmena >= 0 AND BrojSmena <= BrojDana)
        );');
        PRINT N'1. Tabela OP_TurnusPraviloMesec napravljena.';
    END

    /* ================= 2. Pravila na nivou dana (stavke) ================= */
    IF OBJECT_ID(N'planiranje.OP_TurnusPraviloDan', N'U') IS NULL
    BEGIN
        EXEC (N'CREATE TABLE planiranje.OP_TurnusPraviloDan
        (
            ID           int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TurnusPraviloDan PRIMARY KEY,
            Naziv        nvarchar(100) NOT NULL,
            -- D dnevna, N noćna, S slobodan, K kod kuće, O ostalo
            Tip          char(1)       NOT NULL CONSTRAINT CK_OP_TurnusPraviloDan_Tip CHECK (Tip IN (''D'', ''N'', ''S'', ''K'', ''O'')),
            Pocetak      time(0)       NULL,
            TrajanjeH    decimal(5,2)  NULL CONSTRAINT CK_OP_TurnusPraviloDan_Trajanje CHECK (TrajanjeH IS NULL OR (TrajanjeH > 0 AND TrajanjeH <= 24)),
            BrojDana     int           NOT NULL CONSTRAINT DF_OP_TurnusPraviloDan_BrojDana DEFAULT (1)
                                       CONSTRAINT CK_OP_TurnusPraviloDan_BrojDana CHECK (BrojDana BETWEEN 1 AND 31),
            Smena        bit           NOT NULL CONSTRAINT DF_OP_TurnusPraviloDan_Smena DEFAULT (0),
            Opis         nvarchar(500) NULL,
            Aktivan      bit           NOT NULL CONSTRAINT DF_OP_TurnusPraviloDan_Aktivan DEFAULT (1),
            Izmenio      nvarchar(50)  NULL,
            DatumIzmene  datetime      NULL CONSTRAINT DF_OP_TurnusPraviloDan_DatumIzmene DEFAULT (GETDATE()),
            -- Dnevna i noćna moraju imati početak i trajanje.
            CONSTRAINT CK_OP_TurnusPraviloDan_Radna CHECK (Tip NOT IN (''D'', ''N'') OR (Pocetak IS NOT NULL AND TrajanjeH IS NOT NULL))
        );');
        PRINT N'2. Tabela OP_TurnusPraviloDan napravljena.';
    END

    /* ================= 3. OP_Turnus.MesecPraviloID ================= */
    IF COL_LENGTH(N'planiranje.OP_Turnus', N'MesecPraviloID') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_Turnus ADD MesecPraviloID int NULL;');
        PRINT N'3. Kolona OP_Turnus.MesecPraviloID dodata.';
    END
    IF OBJECT_ID(N'planiranje.FK_OP_Turnus_MesecPravilo', N'F') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_Turnus ADD CONSTRAINT FK_OP_Turnus_MesecPravilo FOREIGN KEY (MesecPraviloID) REFERENCES planiranje.OP_TurnusPraviloMesec (ID);');
        PRINT N'3. FK_OP_Turnus_MesecPravilo dodat.';
    END

    /* ================= 4. Stavke turnusa ================= */
    IF OBJECT_ID(N'planiranje.OP_TurnusStavka', N'U') IS NULL
    BEGIN
        EXEC (N'CREATE TABLE planiranje.OP_TurnusStavka
        (
            ID            int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TurnusStavka PRIMARY KEY,
            TurnusID      int NOT NULL CONSTRAINT FK_OP_TurnusStavka_Turnus REFERENCES planiranje.OP_Turnus (ID),
            RB            int NOT NULL CONSTRAINT CK_OP_TurnusStavka_RB CHECK (RB >= 1),
            PraviloDanID  int NOT NULL CONSTRAINT FK_OP_TurnusStavka_PraviloDan REFERENCES planiranje.OP_TurnusPraviloDan (ID),
            CONSTRAINT UX_OP_TurnusStavka_RB UNIQUE (TurnusID, RB)
        );');
        PRINT N'4. Tabela OP_TurnusStavka napravljena.';
    END

    /* ================= 5. OP_OsobljePlan.TurnusID ================= */
    IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'TurnusID') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_OsobljePlan ADD TurnusID int NULL;');
        PRINT N'5. Kolona OP_OsobljePlan.TurnusID dodata.';
    END
    IF OBJECT_ID(N'planiranje.FK_OP_OsobljePlan_Turnus', N'F') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_OsobljePlan ADD CONSTRAINT FK_OP_OsobljePlan_Turnus FOREIGN KEY (TurnusID) REFERENCES planiranje.OP_Turnus (ID);');
        PRINT N'5. FK_OP_OsobljePlan_Turnus dodat.';
    END

    /* ================= 6. Pogled OP_vOsoblje ================= */
    -- Menja se samo ako su kolone tačno kao posle OP_042 ili OP_056 (iste kolone, istim redom; nove na kraju).
    SET @ocekivano042 = N'DeSifra,Ime,Prezime,Naziv,Telefon,Email,Masinovodja,PregledacKola,Vozovodja,Manevrista,Aktivan,MaticnaStanicaID,UPlaniranju,Napomena,'
                      + N'MasinovodjaManevra,MasinovodjaManevre,PomocnikMasinovodje,Teren,TerenStanicaID,Auto,SamoDomicilna,Lekarski,PeriodicniIspit,Skolovanje,UPlanu,StatusDelavci';
    SET @ocekivano056 = @ocekivano042 + N',TurnusID,TurnusNaziv,TurnusPocetak,TerenOd,TerenDo';
    SET @kolone = N'';
    SELECT @kolone = @kolone + CASE WHEN @kolone = N'' THEN N'' ELSE N',' END + c.name
    FROM sys.columns c WHERE c.object_id = OBJECT_ID(N'planiranje.OP_vOsoblje') ORDER BY c.column_id;

    IF @kolone <> @ocekivano042 AND @kolone <> @ocekivano056
    BEGIN
        SET @greske = @greske + 1;
        PRINT N'GREŠKA: pogled OP_vOsoblje nema očekivane kolone (OP_042 / OP_056), pa nije menjan. Kolone: ' + @kolone;
    END
    ELSE
    BEGIN
        SET @sql = N'ALTER VIEW planiranje.OP_vOsoblje
AS
SELECT  d.DeSifra,
        RTRIM(d.DeIme) AS Ime, RTRIM(d.DePriimek) AS Prezime,
        RTRIM(d.DePriimek) + N'' '' + RTRIM(d.DeIme) AS Naziv,
        RTRIM(d.DeTelefon1) AS Telefon,
        RTRIM(d.DeEMail) AS Email,
        CAST(ISNULL(p.Masinovodja, 0) AS bit)         AS Masinovodja,
        CAST(ISNULL(p.PregledacKola, 0) AS bit)       AS PregledacKola,
        CAST(ISNULL(p.Vozovodja, 0) AS bit)           AS Vozovodja,
        CAST(ISNULL(p.Manevrista, 0) AS bit)          AS Manevrista,
        CAST(ISNULL(p.Aktivan, 0) AS bit)             AS Aktivan,
        p.MaticnaStanicaID,
        CAST(ISNULL(p.UPlaniranju, 0) AS bit)         AS UPlaniranju,
        p.Napomena,
        CAST(ISNULL(p.MasinovodjaManevre, 0) AS bit)  AS MasinovodjaManevra,
        CAST(ISNULL(p.MasinovodjaManevre, 0) AS bit)  AS MasinovodjaManevre,
        CAST(ISNULL(p.PomocnikMasinovodje, 0) AS bit) AS PomocnikMasinovodje,
        CAST(ISNULL(p.Teren, 0) AS bit)               AS Teren,
        p.TerenStanicaID,
        CAST(ISNULL(p.Auto, 0) AS bit)                AS Auto,
        CAST(ISNULL(p.SamoDomicilna, 0) AS bit)       AS SamoDomicilna,
        CAST(ISNULL(p.Lekarski, 0) AS bit)            AS Lekarski,
        CAST(ISNULL(p.PeriodicniIspit, 0) AS bit)     AS PeriodicniIspit,
        CAST(ISNULL(p.Skolovanje, 0) AS bit)          AS Skolovanje,
        CAST(CASE WHEN p.DeSifra IS NULL THEN 0 ELSE 1 END AS bit) AS UPlanu,
        RTRIM(d.DeSifStat) AS StatusDelavci,
        p.TurnusID,
        t.Naziv AS TurnusNaziv,
        ot.[Od] AS TurnusPocetak,
        os.[Od] AS TerenOd,
        os.[Do] AS TerenDo
FROM    dbo.Delavci d
LEFT JOIN planiranje.OP_OsobljePlan p ON p.DeSifra = d.DeSifra
-- Turnus radnika (OP_060): OP_OsobljePlan.TurnusID.
LEFT JOIN planiranje.OP_Turnus t ON t.ID = p.TurnusID
-- Početak iz stare dodele (OP_OsobljeTurnus, generator smena): tekuća ili sledeća dodela.
LEFT JOIN planiranje.OP_OsobljeTurnus ot ON ot.ID =
        (SELECT TOP 1 x.ID FROM planiranje.OP_OsobljeTurnus x
         WHERE x.DeSifra = d.DeSifra AND (x.[Do] IS NULL OR x.[Do] >= CAST(GETDATE() AS date))
         ORDER BY x.[Od], x.ID)
-- Zapis TEREN koji važi danas.
LEFT JOIN planiranje.OP_OsobljeStanica os ON os.ID =
        (SELECT TOP 1 y.ID FROM planiranje.OP_OsobljeStanica y
         WHERE y.DeSifra = d.DeSifra AND y.Vrsta = N''TEREN''
           AND y.[Od] <= CAST(GETDATE() AS date) AND (y.[Do] IS NULL OR y.[Do] >= CAST(GETDATE() AS date))
         ORDER BY y.[Od] DESC, y.ID DESC);';
        EXEC sp_executesql @sql;
        SET @pogled = 1;
        PRINT N'6. Pogled OP_vOsoblje: TurnusID i TurnusNaziv iz OP_OsobljePlan.TurnusID' + CASE WHEN @kolone = @ocekivano042 THEN N' (dodate kolone turnusa i terena).' ELSE N' (kolone iste kao pre).' END;
    END

    /* ================= Provere ================= */
    IF OBJECT_ID(N'planiranje.OP_TurnusPraviloMesec', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_TurnusPraviloDan', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_TurnusStavka', N'U') IS NULL
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: nedostaje neka od tabela OP_TurnusPraviloMesec / OP_TurnusPraviloDan / OP_TurnusStavka.'; END
    IF COL_LENGTH(N'planiranje.OP_Turnus', N'MesecPraviloID') IS NULL OR COL_LENGTH(N'planiranje.OP_OsobljePlan', N'TurnusID') IS NULL
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: nedostaje OP_Turnus.MesecPraviloID ili OP_OsobljePlan.TurnusID.'; END
    SELECT @n = COUNT(*) FROM sys.objects WHERE schema_id = SCHEMA_ID(N'planiranje') AND name IN (
        N'CK_OP_TurnusPraviloMesec_BrojDana', N'CK_OP_TurnusPraviloMesec_BrojSmena', N'CK_OP_TurnusPraviloDan_Tip', N'CK_OP_TurnusPraviloDan_Trajanje',
        N'CK_OP_TurnusPraviloDan_BrojDana', N'CK_OP_TurnusPraviloDan_Radna', N'FK_OP_Turnus_MesecPravilo', N'FK_OP_TurnusStavka_Turnus',
        N'FK_OP_TurnusStavka_PraviloDan', N'UX_OP_TurnusStavka_RB', N'CK_OP_TurnusStavka_RB', N'FK_OP_OsobljePlan_Turnus');
    IF @n <> 12
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: ograničenja (CHECK / FK / UNIQUE): ' + CAST(@n AS nvarchar(10)) + N' od 12.'; END

    IF @brisanje = 1
    BEGIN
        -- Rezervne kopije imaju onoliko redova koliko je tabela imala pre brisanja.
        SELECT @n = COUNT(*) FROM #Bak b JOIN #Broj p ON p.Faza = N'PRE' AND p.Tabela = b.Tabela WHERE ISNULL(b.Redova, -1) <> ISNULL(p.Redova, -2);
        IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: rezervna kopija nema isti broj redova kao tabela pre brisanja (' + CAST(@n AS nvarchar(10)) + N').'; END
        SELECT @n = COUNT(*) FROM #Tabele t WHERE t.Tabela IN (N'[planiranje].[OP_Turnus]', N'[planiranje].[OP_TurnusKorak]', N'[planiranje].[OP_OsobljeTurnus]')
            AND NOT EXISTS (SELECT 1 FROM #Bak b WHERE b.Tabela = t.Tabela);
        IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: nedostaje rezervna kopija (' + CAST(@n AS nvarchar(10)) + N' tabela).'; END
        IF OBJECT_ID(N'planiranje.OP_TurnusKorak', N'U') IS NOT NULL
        BEGIN
            EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_TurnusKorak', N'@x int OUTPUT', @x = @n OUTPUT;
            IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_TurnusKorak nije prazna.'; END
        END
        IF EXISTS (SELECT 1 FROM planiranje.OP_OsobljeTurnus) BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_OsobljeTurnus nije prazna.'; END
        SELECT @n = COUNT(*) FROM planiranje.OP_Turnus t WHERE NOT EXISTS (SELECT 1 FROM #Zadrzi z WHERE z.TurnusID = t.ID) OR t.Aktivan = 1;
        IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: u OP_Turnus je ostalo ' + CAST(@n AS nvarchar(10)) + N' turnusa koji je trebalo obrisati.'; END
        -- Bez početnih primera: nove tabele su prazne.
        EXEC sp_executesql N'SELECT @x = (SELECT COUNT(*) FROM planiranje.OP_TurnusPraviloMesec) + (SELECT COUNT(*) FROM planiranje.OP_TurnusPraviloDan) + (SELECT COUNT(*) FROM planiranje.OP_TurnusStavka)',
            N'@x int OUTPUT', @x = @n OUTPUT;
        IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: nove tabele nisu prazne (' + CAST(@n AS nvarchar(10)) + N' redova).'; END
        EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_OsobljePlan WHERE TurnusID IS NOT NULL', N'@x int OUTPUT', @x = @n OUTPUT;
        IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_OsobljePlan.TurnusID nije prazan (' + CAST(@n AS nvarchar(10)) + N').'; END
    END

    IF @pogled = 1
    BEGIN
        EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_vOsoblje v JOIN planiranje.OP_OsobljePlan p ON p.DeSifra = v.DeSifra
                             WHERE v.Aktivan <> p.Aktivan OR ISNULL(v.MaticnaStanicaID, -1) <> ISNULL(p.MaticnaStanicaID, -1) OR ISNULL(v.TurnusID, -1) <> ISNULL(p.TurnusID, -1)',
            N'@x int OUTPUT', @x = @n OUTPUT;
        IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: pogled OP_vOsoblje se ne slaže sa OP_OsobljePlan (' + CAST(@n AS nvarchar(10)) + N' redova).'; END
        EXEC sp_executesql N'SELECT @x = COUNT(*) - COUNT(DISTINCT DeSifra) FROM planiranje.OP_vOsoblje', N'@x int OUTPUT', @x = @n OUTPUT;
        IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: pogled OP_vOsoblje ima duple radnike.'; END
        SELECT @n = COUNT(*) FROM dbo.Delavci;
        EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_vOsoblje', N'@x int OUTPUT', @x = @m OUTPUT;
        IF @n <> @m BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: pogled OP_vOsoblje ima ' + CAST(@m AS nvarchar(10)) + N' redova, Delavci ' + CAST(@n AS nvarchar(10)) + N'.'; END
        SET @kolone = N'';
        SELECT @kolone = @kolone + CASE WHEN @kolone = N'' THEN N'' ELSE N',' END + c.name
        FROM sys.columns c WHERE c.object_id = OBJECT_ID(N'planiranje.OP_vOsoblje') ORDER BY c.column_id;
        IF @kolone <> @ocekivano056 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: kolone pogleda posle izmene: ' + @kolone; END
    END

    /* ---------- Stanje posle ---------- */
    DECLARE curP CURSOR LOCAL FAST_FORWARD FOR SELECT Tabela FROM #Tabele ORDER BY RB;
    OPEN curP;
    FETCH NEXT FROM curP INTO @tabela;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @sql = N'SELECT @x = COUNT(*) FROM ' + @tabela;
        EXEC sp_executesql @sql, N'@x int OUTPUT', @x = @n OUTPUT;
        INSERT #Broj (Faza, Tabela, Redova) VALUES (N'POSLE', @tabela, @n);
        FETCH NEXT FROM curP INTO @tabela;
    END
    CLOSE curP; DEALLOCATE curP;
    INSERT #Broj (Faza, Tabela, Redova) SELECT N'POSLE', N'[planiranje].[OP_OsobljePlan]', COUNT(*) FROM planiranje.OP_OsobljePlan;
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_OsobljePlan WHERE TurnusID IS NOT NULL', N'@x int OUTPUT', @x = @n OUTPUT;
    INSERT #Broj (Faza, Tabela, Redova) VALUES (N'POSLE', N'OP_OsobljePlan sa TurnusID', @n);
    INSERT #Broj (Faza, Tabela, Redova) SELECT N'POSLE', N'OP_Smena (samo pregled, ne menja se)', COUNT(*) FROM planiranje.OP_Smena;
    EXEC sp_executesql N'INSERT #Broj (Faza, Tabela, Redova) SELECT N''POSLE'', N''[planiranje].[OP_TurnusPraviloMesec]'', COUNT(*) FROM planiranje.OP_TurnusPraviloMesec;
                         INSERT #Broj (Faza, Tabela, Redova) SELECT N''POSLE'', N''[planiranje].[OP_TurnusPraviloDan]'', COUNT(*) FROM planiranje.OP_TurnusPraviloDan;
                         INSERT #Broj (Faza, Tabela, Redova) SELECT N''POSLE'', N''[planiranje].[OP_TurnusStavka]'', COUNT(*) FROM planiranje.OP_TurnusStavka;';
    SELECT a.Tabela, p.Redova AS Pre, a.Redova AS Posle
    FROM #Broj a LEFT JOIN #Broj p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela
    WHERE a.Faza = N'POSLE' ORDER BY a.Tabela;
    SELECT N'Rezervne kopije' AS Stanje, Tabela, Kopija, Redova FROM #Bak ORDER BY Tabela;

    IF @greske > 0
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROVERA PALA (' + CAST(@greske AS nvarchar(10)) + N' grešaka) – ROLLBACK. Ništa nije upisano.';
    END
    ELSE IF @Commit = 1
    BEGIN
        COMMIT TRANSACTION;
        PRINT N'COMMIT – OP_060 upisana.';
    END
    ELSE
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROBA – ROLLBACK (provera prošla). Za upis postaviti @Commit = 1 (red INSERT #Cfg VALUES (1)).';
    END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    SET @poruka = N'OP_060 prekinuta, ROLLBACK: ' + ERROR_MESSAGE();
    RAISERROR(@poruka, 16, 1);
END CATCH
GO
