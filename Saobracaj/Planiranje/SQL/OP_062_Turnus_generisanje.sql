/* =====================================================================
   OP_062_Turnus_generisanje.sql
   Turnusi – generisanje plana po matičnoj stanici (KP-26-12-09-Turnusi generisanje).

   1. planiranje.OP_TurnusStanica – datum početka turnusa po matičnoj stanici
      (MaticnaStanicaID PK, FK na OP_Stanice kao OP_OsobljePlan.MaticnaStanicaID).
   2. OP_OsobljePlan.TurnusPomak – dan ciklusa (od 0) koji radnik ima na DatumPocetka svoje stanice.
   3. planiranje.OP_TurnusPlanDan – plan po radniku i danu (UNIQUE DeSifra + Datum):
        TurnusID, StavkaRB, PraviloDanID (stavka iz šablona), Varijanta (A/B, samo uz pravilo I; NULL = podrazumevana),
        Tip (D/N/S/K/O posle izbora varijante), Od/Do (vreme smene), Status (P planirano / V potvrđeno / X otkazano),
        PromenioUloga (P planer / R radnik / G generator), Napomena, MaticnaStanicaID (stanica u trenutku generisanja).
   4. planiranje.OP_TurnusPlanDanIstorija – kopija reda pre svake izmene + ko, kada, uloga, radnja.
   5. OP_Smena.PlanDanID (FK na OP_TurnusPlanDan) – smena napravljena iz plana (Izvor = TURNUS).
   6. Funkcija planiranje.OP_fSmenaTekst i pogled OP_vOsoblje: nove kolone SmenaDanas i SmenaSutra
      („D 07–19“, „N 19–07“, „D/N“, „Slobodan“, „Kod kuće“, „Otkazano“, prazno bez plana). Postojeće kolone se ne menjaju.
   Plan se NE generiše ovde (to radi forma Turnusi, tab Generisanje). Podaci turnusa, ograničenja, OP_OsobljePlan i OP_Smena
   se ne menjaju (proverava se broj redova i kontrolni zbir pre i posle).

   Pravila: SQL Server 2008 R2, nivo kompatibilnosti 80 (bez APPLY, THROW, IIF, CONCAT, FORMAT).
   Bez DROP TABLE i bez brisanja podataka. Nove tabele i kolone kroz dinamički SQL u istoj transakciji.
   Može da se pokrene više puta.

   Pokretanje (@Commit je red „INSERT #Cfg VALUES (0); -- POTVRDI“ ispod):
     0 = proba: sve se izvrši i proveri, pa ROLLBACK (podrazumevano)
     1 = COMMIT, samo ako su sve provere prošle
   Iz PowerShell-a: Pokreni-OpSql.ps1 -Fajl OP_062_Turnus_generisanje.sql [-Potvrdi]
   (izlaz u OP_062_Turnus_generisanje.proba.log / .log). Posle: OP_004_Provera.sql.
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

DECLARE @n int, @m int, @greske int, @poruka nvarchar(2048), @sql nvarchar(max), @kolone nvarchar(max),
        @ocekivano056 nvarchar(max), @ocekivano062 nvarchar(max), @pogled bit;
SET @greske = 0;
SET @pogled = 0;

PRINT N'=== OP_062 | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';

/* ---------- Preduslov: OP_060 i OP_061 ---------- */
IF OBJECT_ID(N'planiranje.OP_TurnusStavka', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TurnusPraviloDan', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TurnusOgranicenjeVeza', N'U') IS NULL
   OR COL_LENGTH(N'planiranje.OP_OsobljePlan', N'TurnusID') IS NULL
   OR COL_LENGTH(N'planiranje.OP_TurnusPraviloDan', N'VarijantaAID') IS NULL
   OR OBJECT_ID(N'planiranje.OP_Smena', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_vOsoblje', N'V') IS NULL
BEGIN
    RAISERROR(N'OP_062: nedostaju tabele OP_060 / OP_061 (OP_TurnusStavka, OP_TurnusOgranicenjeVeza, OP_OsobljePlan.TurnusID) – prvo OP_060 i OP_061. Ništa nije menjano.', 16, 1);
    RETURN;
END

/* ---------- Stanje pre (podaci korisnika se ne smeju promeniti) ---------- */
CREATE TABLE #Broj (Faza nvarchar(10) COLLATE DATABASE_DEFAULT NOT NULL, Tabela nvarchar(100) COLLATE DATABASE_DEFAULT NOT NULL, Redova int NULL, Kontrola int NULL);
INSERT #Broj SELECT N'PRE', N'OP_TurnusPraviloMesec', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, BrojDana, BrojSmena, Opis, Aktivan)) FROM planiranje.OP_TurnusPraviloMesec;
INSERT #Broj SELECT N'PRE', N'OP_TurnusPraviloDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Tip, Pocetak, TrajanjeH, BrojDana, Smena, Opis, Aktivan, VarijantaAID, VarijantaBID, Podrazumevana)) FROM planiranje.OP_TurnusPraviloDan;
INSERT #Broj SELECT N'PRE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Aktivan, Obrazac, MesecPraviloID)) FROM planiranje.OP_Turnus;
INSERT #Broj SELECT N'PRE', N'OP_TurnusStavka', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, TurnusID, RB, PraviloDanID)) FROM planiranje.OP_TurnusStavka;
INSERT #Broj SELECT N'PRE', N'OP_TurnusOgranicenje', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Tip, BrojSmena, BrojDana, Sati, Aktivan)) FROM planiranje.OP_TurnusOgranicenje;
INSERT #Broj SELECT N'PRE', N'OP_TurnusOgranicenjeVeza', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(TurnusID, OgranicenjeID)) FROM planiranje.OP_TurnusOgranicenjeVeza;
INSERT #Broj SELECT N'PRE', N'OP_OsobljePlan (TurnusID, stanica, aktivan)', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, TurnusID, MaticnaStanicaID, Aktivan)) FROM planiranje.OP_OsobljePlan;
INSERT #Broj SELECT N'PRE', N'OP_Smena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor)) FROM planiranje.OP_Smena;
SELECT Faza, Tabela, Redova, Kontrola FROM #Broj;

BEGIN TRY
    BEGIN TRANSACTION;

    /* ================= 1. Datum početka po matičnoj stanici ================= */
    IF OBJECT_ID(N'planiranje.OP_TurnusStanica', N'U') IS NULL
    BEGIN
        EXEC (N'CREATE TABLE planiranje.OP_TurnusStanica
        (
            MaticnaStanicaID int          NOT NULL CONSTRAINT PK_OP_TurnusStanica PRIMARY KEY
                                          CONSTRAINT FK_OP_TurnusStanica_Stanica REFERENCES planiranje.OP_Stanice (ID),
            -- Važi za sve radnike te stanice: dan ciklusa radnika na ovaj datum je njegov TurnusPomak.
            DatumPocetka     date         NOT NULL,
            Izmenio          nvarchar(50) NULL,
            DatumIzmene      datetime     NULL CONSTRAINT DF_OP_TurnusStanica_DatumIzmene DEFAULT (GETDATE())
        );');
        PRINT N'1. Tabela OP_TurnusStanica napravljena.';
    END
    ELSE PRINT N'1. OP_TurnusStanica već postoji.';

    /* ================= 2. OP_OsobljePlan.TurnusPomak ================= */
    IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'TurnusPomak') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_OsobljePlan ADD TurnusPomak int NULL;');
        PRINT N'2. Kolona OP_OsobljePlan.TurnusPomak dodata.';
    END
    ELSE PRINT N'2. OP_OsobljePlan.TurnusPomak već postoji.';
    IF OBJECT_ID(N'planiranje.CK_OP_OsobljePlan_TurnusPomak', N'C') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_OsobljePlan WITH CHECK ADD CONSTRAINT CK_OP_OsobljePlan_TurnusPomak CHECK (TurnusPomak IS NULL OR TurnusPomak >= 0);');
        PRINT N'2. CK_OP_OsobljePlan_TurnusPomak dodat.';
    END

    /* ================= 3. Plan po radniku i danu ================= */
    IF OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') IS NULL
    BEGIN
        EXEC (N'CREATE TABLE planiranje.OP_TurnusPlanDan
        (
            ID               int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TurnusPlanDan PRIMARY KEY,
            DeSifra          int           NOT NULL CONSTRAINT FK_OP_TurnusPlanDan_Osoba REFERENCES planiranje.OP_OsobljePlan (DeSifra),
            Datum            date          NOT NULL,
            TurnusID         int           NOT NULL CONSTRAINT FK_OP_TurnusPlanDan_Turnus REFERENCES planiranje.OP_Turnus (ID),
            StavkaRB         int           NOT NULL CONSTRAINT CK_OP_TurnusPlanDan_StavkaRB CHECK (StavkaRB >= 1),
            PraviloDanID     int           NOT NULL CONSTRAINT FK_OP_TurnusPlanDan_PraviloDan REFERENCES planiranje.OP_TurnusPraviloDan (ID),
            -- Samo uz pravilo tipa I (proverava aplikacija i OP_004); NULL = podrazumevana varijanta.
            Varijanta        char(1)       NULL CONSTRAINT CK_OP_TurnusPlanDan_Varijanta CHECK (Varijanta IS NULL OR Varijanta IN (''A'', ''B'')),
            -- Tip posle izbora varijante: D dnevna, N noćna, S slobodan, K kod kuće, O ostalo.
            Tip              char(1)       NOT NULL CONSTRAINT CK_OP_TurnusPlanDan_Tip CHECK (Tip IN (''D'', ''N'', ''S'', ''K'', ''O'')),
            [Od]             datetime      NULL,
            [Do]             datetime      NULL,
            -- P planirano, V potvrđeno, X otkazano
            Status           char(1)       NOT NULL CONSTRAINT DF_OP_TurnusPlanDan_Status DEFAULT (''P'')
                                           CONSTRAINT CK_OP_TurnusPlanDan_Status CHECK (Status IN (''P'', ''V'', ''X'')),
            -- P planer, R radnik (tražio promenu), G generator
            PromenioUloga    char(1)       NOT NULL CONSTRAINT DF_OP_TurnusPlanDan_Uloga DEFAULT (''G'')
                                           CONSTRAINT CK_OP_TurnusPlanDan_Uloga CHECK (PromenioUloga IN (''P'', ''R'', ''G'')),
            Izmenio          nvarchar(50)  NULL,
            DatumIzmene      datetime      NULL CONSTRAINT DF_OP_TurnusPlanDan_DatumIzmene DEFAULT (GETDATE()),
            Napomena         nvarchar(500) NULL,
            -- Matična stanica u trenutku generisanja (pregled prošlih meseci i kad radnik promeni matičnu).
            MaticnaStanicaID int           NULL CONSTRAINT FK_OP_TurnusPlanDan_Stanica REFERENCES planiranje.OP_Stanice (ID),
            CONSTRAINT UX_OP_TurnusPlanDan UNIQUE (DeSifra, Datum),
            CONSTRAINT CK_OP_TurnusPlanDan_Vreme CHECK (([Od] IS NULL AND [Do] IS NULL) OR ([Od] IS NOT NULL AND [Do] > [Od]))
        );');
        PRINT N'3. Tabela OP_TurnusPlanDan napravljena.';
    END
    ELSE PRINT N'3. OP_TurnusPlanDan već postoji.';
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.OP_TurnusPlanDan') AND name = N'IX_OP_TurnusPlanDan_Stanica')
    BEGIN
        EXEC (N'CREATE INDEX IX_OP_TurnusPlanDan_Stanica ON planiranje.OP_TurnusPlanDan (MaticnaStanicaID, Datum);');
        PRINT N'3. IX_OP_TurnusPlanDan_Stanica napravljen.';
    END

    /* ================= 4. Istorija izmena plana ================= */
    IF OBJECT_ID(N'planiranje.OP_TurnusPlanDanIstorija', N'U') IS NULL
    BEGIN
        -- Bez FK na OP_TurnusPlanDan: istorija ostaje i kad aplikacija ukloni budući red plana (radnik bez turnusa).
        EXEC (N'CREATE TABLE planiranje.OP_TurnusPlanDanIstorija
        (
            ID               int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TurnusPlanDanIstorija PRIMARY KEY,
            PlanDanID        int           NOT NULL,
            DeSifra          int           NOT NULL,
            Datum            date          NOT NULL,
            TurnusID         int           NULL,
            StavkaRB         int           NULL,
            PraviloDanID     int           NULL,
            Varijanta        char(1)       NULL,
            Tip              char(1)       NULL,
            [Od]             datetime      NULL,
            [Do]             datetime      NULL,
            Status           char(1)       NULL,
            PromenioUloga    char(1)       NULL,
            Izmenio          nvarchar(50)  NULL,
            DatumIzmene      datetime      NULL,
            Napomena         nvarchar(500) NULL,
            MaticnaStanicaID int           NULL,
            -- Šta je urađeno posle kopije: IZBOR, POTVRDA, OTKAZ, VRATI, NAPOMENA, GENERISANJE, BRISANJE
            Radnja           nvarchar(20)  NOT NULL,
            Promenio         nvarchar(50)  NOT NULL,
            Promenjeno       datetime      NOT NULL CONSTRAINT DF_OP_TurnusPlanDanIstorija_Promenjeno DEFAULT (GETDATE()),
            Uloga            char(1)       NOT NULL CONSTRAINT CK_OP_TurnusPlanDanIstorija_Uloga CHECK (Uloga IN (''P'', ''R'', ''G''))
        );');
        PRINT N'4. Tabela OP_TurnusPlanDanIstorija napravljena.';
    END
    ELSE PRINT N'4. OP_TurnusPlanDanIstorija već postoji.';
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.OP_TurnusPlanDanIstorija') AND name = N'IX_OP_TurnusPlanDanIstorija_Plan')
    BEGIN
        EXEC (N'CREATE INDEX IX_OP_TurnusPlanDanIstorija_Plan ON planiranje.OP_TurnusPlanDanIstorija (PlanDanID);');
        PRINT N'4. IX_OP_TurnusPlanDanIstorija_Plan napravljen.';
    END

    /* ================= 5. OP_Smena.PlanDanID ================= */
    IF COL_LENGTH(N'planiranje.OP_Smena', N'PlanDanID') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_Smena ADD PlanDanID int NULL;');
        PRINT N'5. Kolona OP_Smena.PlanDanID dodata.';
    END
    ELSE PRINT N'5. OP_Smena.PlanDanID već postoji.';
    IF OBJECT_ID(N'planiranje.FK_OP_Smena_PlanDan', N'F') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_Smena WITH CHECK ADD CONSTRAINT FK_OP_Smena_PlanDan FOREIGN KEY (PlanDanID) REFERENCES planiranje.OP_TurnusPlanDan (ID);');
        PRINT N'5. FK_OP_Smena_PlanDan dodat.';
    END
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.OP_Smena') AND name = N'IX_OP_Smena_PlanDan')
    BEGIN
        EXEC (N'CREATE INDEX IX_OP_Smena_PlanDan ON planiranje.OP_Smena (PlanDanID);');
        PRINT N'5. IX_OP_Smena_PlanDan napravljen.';
    END

    /* ================= 6. Tekst smene i pogled OP_vOsoblje ================= */
    -- Isti tekst kao forma Osoblje i gantogram turnusa (TurnusPlan.Tekst u aplikaciji).
    IF OBJECT_ID(N'planiranje.OP_fSmenaTekst', N'FN') IS NULL
        EXEC (N'CREATE FUNCTION planiranje.OP_fSmenaTekst (@Tip char(1), @PraviloTip char(1), @Varijanta char(1), @Status char(1), @Od datetime, @Do datetime) RETURNS nvarchar(30) AS BEGIN RETURN NULL; END');
    EXEC (N'ALTER FUNCTION planiranje.OP_fSmenaTekst (@Tip char(1), @PraviloTip char(1), @Varijanta char(1), @Status char(1), @Od datetime, @Do datetime)
RETURNS nvarchar(30)
AS
BEGIN
    -- Bez reda plana: prazno.
    IF @Tip IS NULL RETURN NULL;
    IF @Status = ''X'' RETURN N''Otkazano'';
    -- Smena po izboru bez izabrane varijante.
    IF @PraviloTip = ''I'' AND @Varijanta IS NULL RETURN N''D/N'';
    -- „D 07–19“, „N 19–07“; minuti samo kad nisu 00 („D 07:30–19:30“).
    IF @Tip IN (''D'', ''N'') AND @Od IS NOT NULL AND @Do IS NOT NULL
        RETURN @Tip + N'' ''
             + CASE WHEN DATEPART(minute, @Od) = 0 THEN LEFT(CONVERT(nvarchar(5), @Od, 108), 2) ELSE CONVERT(nvarchar(5), @Od, 108) END
             + NCHAR(8211)
             + CASE WHEN DATEPART(minute, @Do) = 0 THEN LEFT(CONVERT(nvarchar(5), @Do, 108), 2) ELSE CONVERT(nvarchar(5), @Do, 108) END;
    RETURN CASE @Tip WHEN ''D'' THEN N''Dnevna'' WHEN ''N'' THEN N''Noćna'' WHEN ''S'' THEN N''Slobodan'' WHEN ''K'' THEN N''Kod kuće'' ELSE N''Ostalo'' END;
END');
    PRINT N'6. Funkcija OP_fSmenaTekst postavljena.';

    -- Pogled se menja samo ako ima tačno kolone posle OP_060 (ili već ove, pri ponovnom pokretanju); nove kolone na kraju.
    SET @ocekivano056 = N'DeSifra,Ime,Prezime,Naziv,Telefon,Email,Masinovodja,PregledacKola,Vozovodja,Manevrista,Aktivan,MaticnaStanicaID,UPlaniranju,Napomena,'
                      + N'MasinovodjaManevra,MasinovodjaManevre,PomocnikMasinovodje,Teren,TerenStanicaID,Auto,SamoDomicilna,Lekarski,PeriodicniIspit,Skolovanje,UPlanu,StatusDelavci,'
                      + N'TurnusID,TurnusNaziv,TurnusPocetak,TerenOd,TerenDo';
    SET @ocekivano062 = @ocekivano056 + N',SmenaDanas,SmenaSutra';
    SET @kolone = N'';
    SELECT @kolone = @kolone + CASE WHEN @kolone = N'' THEN N'' ELSE N',' END + c.name
    FROM sys.columns c WHERE c.object_id = OBJECT_ID(N'planiranje.OP_vOsoblje') ORDER BY c.column_id;

    IF @kolone <> @ocekivano056 AND @kolone <> @ocekivano062
    BEGIN
        SET @greske = @greske + 1;
        PRINT N'GREŠKA: pogled OP_vOsoblje nema očekivane kolone (OP_060), pa nije menjan. Kolone: ' + @kolone;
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
        os.[Do] AS TerenDo,
        planiranje.OP_fSmenaTekst(d0.Tip, r0.Tip, d0.Varijanta, d0.Status, d0.[Od], d0.[Do]) AS SmenaDanas,
        planiranje.OP_fSmenaTekst(d1.Tip, r1.Tip, d1.Varijanta, d1.Status, d1.[Od], d1.[Do]) AS SmenaSutra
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
         ORDER BY y.[Od] DESC, y.ID DESC)
-- Plan turnusa danas i sutra (OP_062; jedan red po radniku i danu).
LEFT JOIN planiranje.OP_TurnusPlanDan d0 ON d0.DeSifra = d.DeSifra AND d0.Datum = CAST(GETDATE() AS date)
LEFT JOIN planiranje.OP_TurnusPraviloDan r0 ON r0.ID = d0.PraviloDanID
LEFT JOIN planiranje.OP_TurnusPlanDan d1 ON d1.DeSifra = d.DeSifra AND d1.Datum = DATEADD(day, 1, CAST(GETDATE() AS date))
LEFT JOIN planiranje.OP_TurnusPraviloDan r1 ON r1.ID = d1.PraviloDanID;';
        EXEC sp_executesql @sql;
        SET @pogled = 1;
        PRINT N'6. Pogled OP_vOsoblje: dodate kolone SmenaDanas i SmenaSutra' + CASE WHEN @kolone = @ocekivano062 THEN N' (već postojale, pogled osvežen).' ELSE N'.' END;
    END

    /* ================= Provere ================= */
    SELECT @n = COUNT(*) FROM sys.objects WHERE schema_id = SCHEMA_ID(N'planiranje') AND name IN (
        N'PK_OP_TurnusStanica', N'FK_OP_TurnusStanica_Stanica', N'CK_OP_OsobljePlan_TurnusPomak',
        N'PK_OP_TurnusPlanDan', N'FK_OP_TurnusPlanDan_Osoba', N'FK_OP_TurnusPlanDan_Turnus', N'FK_OP_TurnusPlanDan_PraviloDan', N'FK_OP_TurnusPlanDan_Stanica',
        N'CK_OP_TurnusPlanDan_StavkaRB', N'CK_OP_TurnusPlanDan_Varijanta', N'CK_OP_TurnusPlanDan_Tip', N'CK_OP_TurnusPlanDan_Status', N'CK_OP_TurnusPlanDan_Uloga',
        N'CK_OP_TurnusPlanDan_Vreme', N'UX_OP_TurnusPlanDan', N'PK_OP_TurnusPlanDanIstorija', N'CK_OP_TurnusPlanDanIstorija_Uloga', N'FK_OP_Smena_PlanDan',
        N'OP_fSmenaTekst');
    IF @n <> 19
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: objekti (PK / FK / CHECK / UNIQUE / funkcija): ' + CAST(@n AS nvarchar(10)) + N' od 19.'; END
    IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'TurnusPomak') IS NULL OR COL_LENGTH(N'planiranje.OP_Smena', N'PlanDanID') IS NULL
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: nedostaje OP_OsobljePlan.TurnusPomak ili OP_Smena.PlanDanID.'; END
    SELECT @n = COUNT(*) FROM sys.check_constraints WHERE name IN (N'CK_OP_OsobljePlan_TurnusPomak') AND (is_disabled = 1 OR is_not_trusted = 1);
    SELECT @m = COUNT(*) FROM sys.foreign_keys WHERE name = N'FK_OP_Smena_PlanDan' AND (is_disabled = 1 OR is_not_trusted = 1);
    IF @n + @m > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: CHECK / FK nad postojećim podacima nije pouzdan (' + CAST(@n + @m AS nvarchar(10)) + N').'; END

    -- Funkcija teksta: primeri (ista pravila kao forma). Dinamički SQL: funkcija je napravljena u ovom batch-u.
    EXEC sp_executesql N'SELECT @x =
          CASE WHEN ISNULL(planiranje.OP_fSmenaTekst(''D'', ''D'', NULL, ''P'', ''20261209 07:00'', ''20261209 19:00''), N'''') = N''D 07'' + NCHAR(8211) + N''19'' THEN 0 ELSE 1 END
        + CASE WHEN ISNULL(planiranje.OP_fSmenaTekst(''N'', ''I'', ''B'', ''V'', ''20261209 19:00'', ''20261210 07:00''), N'''') = N''N 19'' + NCHAR(8211) + N''07'' THEN 0 ELSE 1 END
        + CASE WHEN ISNULL(planiranje.OP_fSmenaTekst(''D'', ''I'', NULL, ''P'', ''20261209 07:00'', ''20261209 19:00''), N'''') = N''D/N'' THEN 0 ELSE 1 END
        + CASE WHEN ISNULL(planiranje.OP_fSmenaTekst(''S'', ''S'', NULL, ''P'', NULL, NULL), N'''') = N''Slobodan'' THEN 0 ELSE 1 END
        + CASE WHEN ISNULL(planiranje.OP_fSmenaTekst(''K'', ''K'', NULL, ''P'', NULL, NULL), N'''') = N''Kod kuće'' THEN 0 ELSE 1 END
        + CASE WHEN ISNULL(planiranje.OP_fSmenaTekst(''D'', ''D'', NULL, ''X'', ''20261209 07:00'', ''20261209 19:00''), N'''') = N''Otkazano'' THEN 0 ELSE 1 END
        + CASE WHEN planiranje.OP_fSmenaTekst(NULL, NULL, NULL, NULL, NULL, NULL) IS NULL THEN 0 ELSE 1 END', N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_fSmenaTekst ne daje očekivani tekst (' + CAST(@n AS nvarchar(10)) + N' od 7 primera).'; END

    IF @pogled = 1
    BEGIN
        SET @kolone = N'';
        SELECT @kolone = @kolone + CASE WHEN @kolone = N'' THEN N'' ELSE N',' END + c.name
        FROM sys.columns c WHERE c.object_id = OBJECT_ID(N'planiranje.OP_vOsoblje') ORDER BY c.column_id;
        IF @kolone <> @ocekivano062 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: kolone pogleda posle izmene: ' + @kolone; END
        SELECT @n = COUNT(*) FROM dbo.Delavci;
        EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_vOsoblje', N'@x int OUTPUT', @x = @m OUTPUT;
        IF @n <> @m BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: pogled OP_vOsoblje ima ' + CAST(@m AS nvarchar(10)) + N' redova, Delavci ' + CAST(@n AS nvarchar(10)) + N'.'; END
        EXEC sp_executesql N'SELECT @x = COUNT(*) - COUNT(DISTINCT DeSifra) FROM planiranje.OP_vOsoblje', N'@x int OUTPUT', @x = @n OUTPUT;
        IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: pogled OP_vOsoblje ima duple radnike.'; END
        EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_vOsoblje v JOIN planiranje.OP_OsobljePlan p ON p.DeSifra = v.DeSifra
                             WHERE v.Aktivan <> p.Aktivan OR ISNULL(v.MaticnaStanicaID, -1) <> ISNULL(p.MaticnaStanicaID, -1) OR ISNULL(v.TurnusID, -1) <> ISNULL(p.TurnusID, -1)',
            N'@x int OUTPUT', @x = @n OUTPUT;
        IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: pogled OP_vOsoblje se ne slaže sa OP_OsobljePlan (' + CAST(@n AS nvarchar(10)) + N' redova).'; END
    END

    -- Podaci korisnika nepromenjeni (broj redova i kontrolni zbir).
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPraviloMesec', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, BrojDana, BrojSmena, Opis, Aktivan)) FROM planiranje.OP_TurnusPraviloMesec;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPraviloDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Tip, Pocetak, TrajanjeH, BrojDana, Smena, Opis, Aktivan, VarijantaAID, VarijantaBID, Podrazumevana)) FROM planiranje.OP_TurnusPraviloDan;
    INSERT #Broj SELECT N'POSLE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Aktivan, Obrazac, MesecPraviloID)) FROM planiranje.OP_Turnus;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusStavka', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, TurnusID, RB, PraviloDanID)) FROM planiranje.OP_TurnusStavka;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusOgranicenje', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Tip, BrojSmena, BrojDana, Sati, Aktivan)) FROM planiranje.OP_TurnusOgranicenje;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusOgranicenjeVeza', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(TurnusID, OgranicenjeID)) FROM planiranje.OP_TurnusOgranicenjeVeza;
    INSERT #Broj SELECT N'POSLE', N'OP_OsobljePlan (TurnusID, stanica, aktivan)', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, TurnusID, MaticnaStanicaID, Aktivan)) FROM planiranje.OP_OsobljePlan;
    INSERT #Broj SELECT N'POSLE', N'OP_Smena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor)) FROM planiranje.OP_Smena;
    SELECT @n = COUNT(*) FROM #Broj a JOIN #Broj p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela
    WHERE a.Faza = N'POSLE' AND (ISNULL(a.Redova, -1) <> ISNULL(p.Redova, -1) OR ISNULL(a.Kontrola, -1) <> ISNULL(p.Kontrola, -1));
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: podaci korisnika su se promenili (' + CAST(@n AS nvarchar(10)) + N' tabela).'; END

    -- Nove tabele i kolone (posle prvog pokretanja: koliko je forma upisala; skripta ništa ne upisuje).
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_TurnusStanica', N'@x int OUTPUT', @x = @n OUTPUT;
    INSERT #Broj VALUES (N'POSLE', N'OP_TurnusStanica', @n, NULL);
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_TurnusPlanDan', N'@x int OUTPUT', @x = @n OUTPUT;
    INSERT #Broj VALUES (N'POSLE', N'OP_TurnusPlanDan', @n, NULL);
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_TurnusPlanDanIstorija', N'@x int OUTPUT', @x = @n OUTPUT;
    INSERT #Broj VALUES (N'POSLE', N'OP_TurnusPlanDanIstorija', @n, NULL);
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_OsobljePlan WHERE TurnusPomak IS NOT NULL', N'@x int OUTPUT', @x = @n OUTPUT;
    INSERT #Broj VALUES (N'POSLE', N'OP_OsobljePlan sa TurnusPomak', @n, NULL);
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_Smena WHERE PlanDanID IS NOT NULL', N'@x int OUTPUT', @x = @n OUTPUT;
    INSERT #Broj VALUES (N'POSLE', N'OP_Smena sa PlanDanID', @n, NULL);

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
        PRINT N'COMMIT – OP_062 upisana.';
    END
    ELSE
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROBA – ROLLBACK (provera prošla). Za upis postaviti @Commit = 1 (red INSERT #Cfg VALUES (1)).';
    END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    SET @poruka = N'OP_062 prekinuta, ROLLBACK: ' + ERROR_MESSAGE();
    RAISERROR(@poruka, 16, 1);
END CATCH
GO
