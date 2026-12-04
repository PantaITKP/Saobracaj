/* =====================================================================
   OP_043_Obnova_posle_OP900.sql   (NIJE puštana – pokreće korisnik u SSMS-u)
   Obnova objekata šeme [planiranje] obrisanih skriptom OP_900_Ukloni.sql
   (incident 03.12.2026). Konačan oblik je izveden iz OP_001–OP_040
   (katalog: katalog_obnova.md), a imena DEFAULT-a OP_OsobljePlan iz OP_041.

   Deo A (van transakcije):
       - zaštita: šema planiranje i preživele/vraćene tabele moraju postojati;
       - rezervna kopija planiranje.bkp_OP043_OP_OsobljePlan (ako je nema);
       - #OP043: @Potvrdi, @AktivanZaNull, brojač grešaka, broj redova pre.
   Deo B (sve ostalo u JEDNOJ transakciji):
     B1) Vraćene tabele (samo dodavanje, podaci se ne brišu):
         OP_OsobljePlan     NULL u Aktivan/ulogama -> vrednost, NOT NULL,
                            DEFAULT-i, FK MaticnaStanica i TerenStanica;
         OP_OsobljeLokomotiva, OP_OsobljePruga: FK prema OP_OsobljePlan,
                            OP_Lokomotive (samo bez siročadi);
         OP_MrezaVeza       PK, KmKomercijalno/KmKomIzvor, DEFAULT-i, CHECK-ovi,
                            UX_OP_MrezaVeza_Par, FK A/B.
         FK prema OP_Pruga (OP_MrezaVeza, OP_OsobljePruga) se prave samo ako
         svi PrugaID postoje u OP_Pruga – sada NE (OP_Pruga je prazna), čeka fazu 2.
     B2) 20 obrisanih tabela u konačnom obliku (IF OBJECT_ID IS NULL), sa
         istim imenima ograničenja i indeksa.
     B3) Početni podaci (samo u praznu tabelu): OP_RazlogOdsustva (5),
         OP_Parametri (19), OP_Turnus (3), OP_OsobljeSerija (prenos kao OP_029).
     B4) 9 pogleda (IF OBJECT_ID IS NULL), konačni tekst, kroz sp_executesql.
     B5) Provere i spisak objekata, pa COMMIT / ROLLBACK.
   Promenljive su na vrhu dela A:
       @Potvrdi = 0       proba: sve se izvrši i proveri, pa ROLLBACK (podrazumevano),
       @Potvrdi = 1       COMMIT, samo ako su sve provere prošle;
       @AktivanZaNull = 1 vrednost Aktivan za radnike sa NULL (vidi deo A).
   - U dbo se ništa ne menja. Ništa se ne briše (ni redovi ni objekti).
   - OP_Pruga, OP_PrugaMesto, OP_RegistarVerzija ostaju PRAZNE: pune se u
     fazi 2 (ponovni uvoz Registar.xlsx sa istim ID 99–189; rezervne kopije nema).
   - Ništa iz OP_042 se ne dodaje (CK Teren, FK Od/Do stanica OP_OsobljePruga,
     pogledi iz OP_042) – vidi „Šta skripta NE vraća“ na kraju.
   - Pokreće se JEDNOM, ručno, posle OP_900 incidenta 03.12.2026, na bazi
     Perftech_Beograd. Prvo @Potvrdi = 0 (proba), pa @Potvrdi = 1.
     Pre toga napraviti rezervnu kopiju baze.
   - Ako se ne ispiše ni „COMMIT“ ni „PROBA – ROLLBACK“, skripta je prekinuta
     (greška u nekom delu) i ništa iz dela B nije upisano.
   Baza: SQL Server 2008 R2, nivo kompatibilnosti 80.
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ARITHABORT ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET NOEXEC OFF;
GO

/* =====================================================================
   DEO A – zaštita, rezervna kopija, promenljive
   ===================================================================== */

/* ---------- A0. Zaštita (samo RAISERROR + NOEXEC) ---------- */
IF SCHEMA_ID(N'planiranje') IS NULL
BEGIN
    RAISERROR(N'OP_043: šema planiranje ne postoji u bazi %s. Ništa nije menjano.', 16, 1, N'?') WITH NOWAIT;
    SET NOEXEC ON;
END
GO
IF DB_NAME() <> N'Perftech_Beograd'
    PRINT N'OP_043: UPOZORENJE – baza nije Perftech_Beograd (' + DB_NAME() + N'); nastavlja se jer šema planiranje postoji.';

-- Preživele tabele (fk_sada.txt) i 4 vraćene tabele moraju postojati, sa kolonama koje skripta koristi
-- (inače bi se delovi skripte prevodili sa greškom).
IF OBJECT_ID(N'planiranje.OP_Stanice', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_SerijeLokomotiva', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_Lokomotive', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_Posao', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_Trase', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_Task', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TaskOsoblje', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_Jobs', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_vJobPravac', N'V') IS NULL OR COL_LENGTH('planiranje.OP_Jobs', 'SerijaKola1') IS NULL
   OR OBJECT_ID(N'planiranje.OP_OsobljePlan', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_OsobljeLokomotiva', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_OsobljePruga', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_MrezaVeza', N'U') IS NULL
   OR OBJECT_ID(N'dbo.Delavci', N'U') IS NULL
BEGIN
    RAISERROR(N'OP_043: nedostaje preživela ili vraćena tabela (vidi fk_sada.txt). Ništa nije menjano.', 16, 1) WITH NOWAIT;
    SET NOEXEC ON;
END
ELSE IF OBJECTPROPERTY(OBJECT_ID(N'planiranje.OP_OsobljePlan'), N'TableHasPrimaryKey') = 0
     OR OBJECTPROPERTY(OBJECT_ID(N'planiranje.OP_OsobljeLokomotiva'), N'TableHasPrimaryKey') = 0
     OR OBJECTPROPERTY(OBJECT_ID(N'planiranje.OP_OsobljePruga'), N'TableHasPrimaryKey') = 0
BEGIN
    RAISERROR(N'OP_043: vraćene OP_OsobljePlan / OP_OsobljeLokomotiva / OP_OsobljePruga moraju imati PK. Ništa nije menjano.', 16, 1) WITH NOWAIT;
    SET NOEXEC ON;
END
ELSE IF EXISTS (SELECT 1 FROM (SELECT N'OP_OsobljePlan' AS T, N'DeSifra' AS K UNION ALL SELECT N'OP_OsobljePlan', N'MaticnaStanicaID'
        UNION ALL SELECT N'OP_OsobljePlan', N'UPlaniranju' UNION ALL SELECT N'OP_OsobljePlan', N'Napomena' UNION ALL SELECT N'OP_OsobljePlan', N'Izmenio'
        UNION ALL SELECT N'OP_OsobljePlan', N'RowVer' UNION ALL SELECT N'OP_OsobljePlan', N'Auto' UNION ALL SELECT N'OP_OsobljePlan', N'SamoDomicilna'
        UNION ALL SELECT N'OP_OsobljePlan', N'Lekarski' UNION ALL SELECT N'OP_OsobljePlan', N'PeriodicniIspit' UNION ALL SELECT N'OP_OsobljePlan', N'Skolovanje'
        UNION ALL SELECT N'OP_OsobljePlan', N'Aktivan' UNION ALL SELECT N'OP_OsobljePlan', N'Masinovodja' UNION ALL SELECT N'OP_OsobljePlan', N'PregledacKola'
        UNION ALL SELECT N'OP_OsobljePlan', N'Vozovodja' UNION ALL SELECT N'OP_OsobljePlan', N'Manevrista' UNION ALL SELECT N'OP_OsobljePlan', N'PomocnikMasinovodje'
        UNION ALL SELECT N'OP_OsobljePlan', N'MasinovodjaManevre' UNION ALL SELECT N'OP_OsobljePlan', N'Teren' UNION ALL SELECT N'OP_OsobljePlan', N'TerenStanicaID'
        UNION ALL SELECT N'OP_OsobljeLokomotiva', N'DeSifra' UNION ALL SELECT N'OP_OsobljeLokomotiva', N'LokomotivaID'
        UNION ALL SELECT N'OP_OsobljeLokomotiva', N'VaziDo' UNION ALL SELECT N'OP_OsobljeLokomotiva', N'Napomena'
        UNION ALL SELECT N'OP_OsobljePruga', N'DeSifra' UNION ALL SELECT N'OP_OsobljePruga', N'PrugaID'
        UNION ALL SELECT N'OP_MrezaVeza', N'ID' UNION ALL SELECT N'OP_MrezaVeza', N'StanicaAID' UNION ALL SELECT N'OP_MrezaVeza', N'StanicaBID'
        UNION ALL SELECT N'OP_MrezaVeza', N'DuzinaKm' UNION ALL SELECT N'OP_MrezaVeza', N'PrugaID' UNION ALL SELECT N'OP_MrezaVeza', N'Izvor'
        UNION ALL SELECT N'OP_MrezaVeza', N'Aktivna' UNION ALL SELECT N'OP_MrezaVeza', N'KiM') x
        WHERE COL_LENGTH(N'planiranje.' + x.T, x.K) IS NULL)
BEGIN
    RAISERROR(N'OP_043: vraćenoj tabeli nedostaje kolona (vidi spisak u delu A0). Ništa nije menjano.', 16, 1) WITH NOWAIT;
    SET NOEXEC ON;
END
GO

/* ---------- A1. Promenljive, rezervna kopija, početak transakcije ---------- */
DECLARE @Potvrdi bit, @AktivanZaNull bit;
SET @Potvrdi = 0;        -- 0 = proba (ROLLBACK), 1 = upis (COMMIT, samo ako su provere prošle)
SET @AktivanZaNull = 1;  -- Stanje pre OP_900: kolona Aktivan je bila NOT NULL DEFAULT (1) (OP_041:30),
                         -- pa su 25 radnika koji sada imaju NULL tada imali Aktivan = 1.
                         -- Uloge (Masinovodja ... MasinovodjaManevre) su bile NOT NULL DEFAULT (0), pa NULL -> 0.

IF OBJECT_ID('tempdb..#OP043') IS NOT NULL DROP TABLE #OP043;
CREATE TABLE #OP043
(
    Potvrdi              bit NOT NULL,
    AktivanZaNull        bit NOT NULL,
    Greske               int NOT NULL,
    PreOsobljePlan       int NULL,
    PreOsobljeLokomotiva int NULL,
    PreOsobljePruga      int NULL,
    PreMrezaVeza         int NULL
);
INSERT #OP043 (Potvrdi, AktivanZaNull, Greske, PreOsobljePlan, PreOsobljeLokomotiva, PreOsobljePruga, PreMrezaVeza)
SELECT @Potvrdi, @AktivanZaNull, 0,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljePlan),
       (SELECT COUNT(*) FROM planiranje.OP_OsobljeLokomotiva),
       (SELECT COUNT(*) FROM planiranje.OP_OsobljePruga),
       (SELECT COUNT(*) FROM planiranje.OP_MrezaVeza);

SELECT N'PRE' AS Stanje, PreOsobljePlan, PreOsobljeLokomotiva, PreOsobljePruga, PreMrezaVeza FROM #OP043;

-- Rezervna kopija (van transakcije, ostaje i posle ROLLBACK-a). Stil kao OP_042 deo 1.
IF OBJECT_ID(N'planiranje.bkp_OP043_OP_OsobljePlan', N'U') IS NULL
BEGIN
    SELECT DeSifra, MaticnaStanicaID, UPlaniranju, Napomena, Izmenio, CAST(RowVer AS binary(8)) AS RowVerBilo,
           Auto, SamoDomicilna, Lekarski, PeriodicniIspit, Skolovanje,
           Aktivan, Masinovodja, PregledacKola, Vozovodja, Manevrista, PomocnikMasinovodje, MasinovodjaManevre,
           Teren, TerenStanicaID, SYSDATETIME() AS Kopirano
    INTO   planiranje.bkp_OP043_OP_OsobljePlan
    FROM   planiranje.OP_OsobljePlan;
    PRINT N'Rezervna kopija bkp_OP043_OP_OsobljePlan: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' redova.';
END
ELSE PRINT N'Rezervna kopija bkp_OP043_OP_OsobljePlan već postoji (nije menjana).';

BEGIN TRANSACTION;
PRINT N'OP_043: transakcija otvorena.';
GO

/* =====================================================================
   DEO B1 – VRAĆENE TABELE (samo dodavanje)
   ===================================================================== */

/* ---------- B1.1 OP_OsobljePlan: NULL u Aktivan i ulogama ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
DECLARE @a bit;
SELECT @a = AktivanZaNull FROM #OP043;

SELECT N'NULL pre ispravke' AS Stanje,
       SUM(CASE WHEN Aktivan IS NULL THEN 1 ELSE 0 END) AS Aktivan,
       SUM(CASE WHEN Masinovodja IS NULL THEN 1 ELSE 0 END) AS Masinovodja,
       SUM(CASE WHEN PregledacKola IS NULL THEN 1 ELSE 0 END) AS PregledacKola,
       SUM(CASE WHEN Vozovodja IS NULL THEN 1 ELSE 0 END) AS Vozovodja,
       SUM(CASE WHEN Manevrista IS NULL THEN 1 ELSE 0 END) AS Manevrista,
       SUM(CASE WHEN PomocnikMasinovodje IS NULL THEN 1 ELSE 0 END) AS PomocnikMasinovodje,
       SUM(CASE WHEN MasinovodjaManevre IS NULL THEN 1 ELSE 0 END) AS MasinovodjaManevre
FROM   planiranje.OP_OsobljePlan;

UPDATE planiranje.OP_OsobljePlan
SET    Aktivan             = ISNULL(Aktivan, @a),
       Masinovodja         = ISNULL(Masinovodja, 0),
       PregledacKola       = ISNULL(PregledacKola, 0),
       Vozovodja           = ISNULL(Vozovodja, 0),
       Manevrista          = ISNULL(Manevrista, 0),
       PomocnikMasinovodje = ISNULL(PomocnikMasinovodje, 0),
       MasinovodjaManevre  = ISNULL(MasinovodjaManevre, 0)
WHERE  Aktivan IS NULL OR Masinovodja IS NULL OR PregledacKola IS NULL OR Vozovodja IS NULL
   OR  Manevrista IS NULL OR PomocnikMasinovodje IS NULL OR MasinovodjaManevre IS NULL;
PRINT N'B1.1 OP_OsobljePlan: popunjeno NULL u ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' redova (Aktivan = ' + CAST(@a AS nvarchar(1)) + N', uloge = 0).';
GO

/* ---------- B1.2 OP_OsobljePlan: NOT NULL (OP_041:30-42 – kolone su bile bit NOT NULL) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
DECLARE @k TABLE (RB int IDENTITY(1,1), Kolona sysname);
INSERT @k (Kolona) VALUES (N'Aktivan');
INSERT @k (Kolona) VALUES (N'Masinovodja');
INSERT @k (Kolona) VALUES (N'PregledacKola');
INSERT @k (Kolona) VALUES (N'Vozovodja');
INSERT @k (Kolona) VALUES (N'Manevrista');
INSERT @k (Kolona) VALUES (N'PomocnikMasinovodje');
INSERT @k (Kolona) VALUES (N'MasinovodjaManevre');
INSERT @k (Kolona) VALUES (N'Teren');
INSERT @k (Kolona) VALUES (N'Auto');
INSERT @k (Kolona) VALUES (N'SamoDomicilna');
INSERT @k (Kolona) VALUES (N'Lekarski');
INSERT @k (Kolona) VALUES (N'PeriodicniIspit');
INSERT @k (Kolona) VALUES (N'Skolovanje');
INSERT @k (Kolona) VALUES (N'UPlaniranju');
DECLARE @i int, @max int, @n sysname, @sql nvarchar(500);
SELECT @i = 1, @max = MAX(RB) FROM @k;
WHILE @i <= @max
BEGIN
    SELECT @n = Kolona FROM @k WHERE RB = @i;
    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'planiranje.OP_OsobljePlan') AND name = @n AND is_nullable = 1)
    BEGIN
        SET @sql = N'ALTER TABLE planiranje.OP_OsobljePlan ALTER COLUMN ' + QUOTENAME(@n) + N' bit NOT NULL;';
        EXEC sys.sp_executesql @sql;
        PRINT N'B1.2 OP_OsobljePlan.' + @n + N' -> bit NOT NULL.';
    END
    SET @i = @i + 1;
END
GO

/* ---------- B1.3 DEFAULT-i vraćenih tabela (ADD CONSTRAINT … FOR kolona) ----------
   OP_OsobljePlan: OP_001:109,111 (UPlaniranju, Izmenio); OP_041:30-54 i 64 (Aktivan, uloge, Teren, Auto,
   SamoDomicilna, PeriodicniIspit, Skolovanje, Lekarski). Kolona se zove Lekarski (OP_041:58-63) – ne preimenuje se.
   OP_MrezaVeza: OP_001:221-222 (Izvor, Aktivna), OP_009:63 (KiM).
   Dodaje se samo ako kolona nema nikakav DEFAULT i ime nije zauzeto. */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
DECLARE @d TABLE (RB int IDENTITY(1,1), Tabela sysname, Kolona sysname, Ime sysname, Izraz nvarchar(100));
INSERT @d (Tabela, Kolona, Ime, Izraz) VALUES (N'OP_OsobljePlan', N'UPlaniranju',         N'DF_OP_OsobljePlan_UPlaniranju',         N'(1)');
INSERT @d (Tabela, Kolona, Ime, Izraz) VALUES (N'OP_OsobljePlan', N'Izmenio',             N'DF_OP_OsobljePlan_Izmenio',             N'(SUSER_SNAME())');
INSERT @d (Tabela, Kolona, Ime, Izraz) VALUES (N'OP_OsobljePlan', N'Aktivan',             N'DF_OP_OsobljePlan_Aktivan',             N'(1)');
INSERT @d (Tabela, Kolona, Ime, Izraz) VALUES (N'OP_OsobljePlan', N'Masinovodja',         N'DF_OP_OsobljePlan_Masinovodja',         N'(0)');
INSERT @d (Tabela, Kolona, Ime, Izraz) VALUES (N'OP_OsobljePlan', N'PregledacKola',       N'DF_OP_OsobljePlan_PregledacKola',       N'(0)');
INSERT @d (Tabela, Kolona, Ime, Izraz) VALUES (N'OP_OsobljePlan', N'Vozovodja',           N'DF_OP_OsobljePlan_Vozovodja',           N'(0)');
INSERT @d (Tabela, Kolona, Ime, Izraz) VALUES (N'OP_OsobljePlan', N'Manevrista',          N'DF_OP_OsobljePlan_Manevrista',          N'(0)');
INSERT @d (Tabela, Kolona, Ime, Izraz) VALUES (N'OP_OsobljePlan', N'PomocnikMasinovodje', N'DF_OP_OsobljePlan_PomocnikMasinovodje', N'(0)');
INSERT @d (Tabela, Kolona, Ime, Izraz) VALUES (N'OP_OsobljePlan', N'MasinovodjaManevre',  N'DF_OP_OsobljePlan_MasinovodjaManevre',  N'(0)');
INSERT @d (Tabela, Kolona, Ime, Izraz) VALUES (N'OP_OsobljePlan', N'Teren',               N'DF_OP_OsobljePlan_Teren',               N'(0)');
INSERT @d (Tabela, Kolona, Ime, Izraz) VALUES (N'OP_OsobljePlan', N'Auto',                N'DF_OP_OsobljePlan_Auto',                N'(0)');
INSERT @d (Tabela, Kolona, Ime, Izraz) VALUES (N'OP_OsobljePlan', N'SamoDomicilna',       N'DF_OP_OsobljePlan_SamoDomicilna',       N'(0)');
INSERT @d (Tabela, Kolona, Ime, Izraz) VALUES (N'OP_OsobljePlan', N'Lekarski',            N'DF_OP_OsobljePlan_Lekarski',            N'(0)');
INSERT @d (Tabela, Kolona, Ime, Izraz) VALUES (N'OP_OsobljePlan', N'PeriodicniIspit',     N'DF_OP_OsobljePlan_PeriodicniIspit',     N'(0)');
INSERT @d (Tabela, Kolona, Ime, Izraz) VALUES (N'OP_OsobljePlan', N'Skolovanje',          N'DF_OP_OsobljePlan_Skolovanje',          N'(0)');
INSERT @d (Tabela, Kolona, Ime, Izraz) VALUES (N'OP_MrezaVeza',   N'Izvor',               N'DF_OP_MrezaVeza_Izvor',                 N'(N''MREZA'')');
INSERT @d (Tabela, Kolona, Ime, Izraz) VALUES (N'OP_MrezaVeza',   N'Aktivna',             N'DF_OP_MrezaVeza_Aktivna',               N'(1)');
INSERT @d (Tabela, Kolona, Ime, Izraz) VALUES (N'OP_MrezaVeza',   N'KiM',                 N'DF_OP_MrezaVeza_KiM',                   N'(0)');
DECLARE @i int, @max int, @t sysname, @c sysname, @ime sysname, @izraz nvarchar(100), @sql nvarchar(800);
SELECT @i = 1, @max = MAX(RB) FROM @d;
WHILE @i <= @max
BEGIN
    SELECT @t = Tabela, @c = Kolona, @ime = Ime, @izraz = Izraz FROM @d WHERE RB = @i;
    IF COL_LENGTH(N'planiranje.' + @t, @c) IS NULL
    BEGIN
        UPDATE #OP043 SET Greske = Greske + 1;
        PRINT N'GREŠKA B1.3: kolona ' + @t + N'.' + @c + N' ne postoji.';
    END
    ELSE IF EXISTS (SELECT 1 FROM sys.default_constraints dc JOIN sys.columns sc ON sc.object_id = dc.parent_object_id AND sc.column_id = dc.parent_column_id
                    WHERE dc.parent_object_id = OBJECT_ID(N'planiranje.' + @t) AND sc.name = @c)
        PRINT N'B1.3 ' + @t + N'.' + @c + N' već ima DEFAULT (nije menjano).';
    ELSE IF OBJECT_ID(N'planiranje.' + @ime) IS NOT NULL
    BEGIN
        UPDATE #OP043 SET Greske = Greske + 1;
        PRINT N'GREŠKA B1.3: ime ' + @ime + N' je zauzeto drugim objektom.';
    END
    ELSE
    BEGIN
        SET @sql = N'ALTER TABLE planiranje.' + QUOTENAME(@t) + N' ADD CONSTRAINT ' + QUOTENAME(@ime) + N' DEFAULT ' + @izraz + N' FOR ' + QUOTENAME(@c) + N';';
        EXEC sys.sp_executesql @sql;
        PRINT N'B1.3 DEFAULT ' + @ime + N'.';
    END
    SET @i = @i + 1;
END
GO

/* ---------- B1.4 OP_OsobljePlan: FK prema OP_Stanice ----------
   FK_OP_OsobljePlan_MaticnaStanica (OP_001:108), FK_OP_OsobljePlan_TerenStanica (OP_041:67-69).
   Siročad su GREŠKA (stanice nisu brisane, pa siročadi ne bi smelo biti). */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
DECLARE @n int;
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_OP_OsobljePlan_MaticnaStanica')
BEGIN
    SELECT @n = COUNT(*) FROM planiranje.OP_OsobljePlan p
    WHERE p.MaticnaStanicaID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice s WHERE s.ID = p.MaticnaStanicaID);
    IF @n = 0
    BEGIN
        ALTER TABLE planiranje.OP_OsobljePlan WITH CHECK ADD CONSTRAINT FK_OP_OsobljePlan_MaticnaStanica
            FOREIGN KEY (MaticnaStanicaID) REFERENCES planiranje.OP_Stanice(ID);
        PRINT N'B1.4 FK_OP_OsobljePlan_MaticnaStanica.';
    END
    ELSE
    BEGIN
        UPDATE #OP043 SET Greske = Greske + 1;
        PRINT N'GREŠKA B1.4: ' + CAST(@n AS nvarchar(10)) + N' radnika ima nepostojeću MaticnaStanicaID – FK nije napravljen.';
    END
END
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_OP_OsobljePlan_TerenStanica')
BEGIN
    SELECT @n = COUNT(*) FROM planiranje.OP_OsobljePlan p
    WHERE p.TerenStanicaID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice s WHERE s.ID = p.TerenStanicaID);
    IF @n = 0
    BEGIN
        ALTER TABLE planiranje.OP_OsobljePlan WITH CHECK ADD CONSTRAINT FK_OP_OsobljePlan_TerenStanica
            FOREIGN KEY (TerenStanicaID) REFERENCES planiranje.OP_Stanice(ID);
        PRINT N'B1.4 FK_OP_OsobljePlan_TerenStanica.';
    END
    ELSE
    BEGIN
        UPDATE #OP043 SET Greske = Greske + 1;
        PRINT N'GREŠKA B1.4: ' + CAST(@n AS nvarchar(10)) + N' radnika ima nepostojeću TerenStanicaID – FK nije napravljen.';
    END
END
GO

/* ---------- B1.5 OP_OsobljeLokomotiva i OP_OsobljePruga: FK (samo bez siročadi; inače samo upozorenje) ----------
   FK_OP_OsobljeLokomotiva_Osoba / _Lok (OP_007:28-29: _Lok -> OP_Lokomotive);
   FK_OP_OsobljePruga_Osoba (OP_007:17). FK_OP_OsobljePruga_Pruga je u B1.8.
   NESIGURNO: OP_041:80-101 prevezuje FK_OP_OsobljeLokomotiva_Lok na OP_SerijeLokomotiva (LokomotivaID = serija).
   Po odluci koordinatora podaci su stari (LokomotivaID = lokomotiva), pa FK ide na OP_Lokomotive.
   Provera siročadi ne razlikuje ova dva slučaja ako se ID-jevi preklapaju – zato se ispisuju oba broja. */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
DECLARE @n int;
SELECT N'OP_OsobljeLokomotiva.LokomotivaID' AS Provera,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljeLokomotiva) AS Redova,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljeLokomotiva k WHERE EXISTS (SELECT 1 FROM planiranje.OP_Lokomotive l WHERE l.ID = k.LokomotivaID)) AS PostojiKaoLokomotiva,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljeLokomotiva k WHERE EXISTS (SELECT 1 FROM planiranje.OP_SerijeLokomotiva s WHERE s.ID = k.LokomotivaID)) AS PostojiKaoSerija;

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_OP_OsobljeLokomotiva_Osoba')
BEGIN
    SELECT @n = COUNT(*) FROM planiranje.OP_OsobljeLokomotiva k WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePlan p WHERE p.DeSifra = k.DeSifra);
    IF @n = 0
    BEGIN
        ALTER TABLE planiranje.OP_OsobljeLokomotiva WITH CHECK ADD CONSTRAINT FK_OP_OsobljeLokomotiva_Osoba
            FOREIGN KEY (DeSifra) REFERENCES planiranje.OP_OsobljePlan(DeSifra);
        PRINT N'B1.5 FK_OP_OsobljeLokomotiva_Osoba.';
    END
    ELSE PRINT N'UPOZORENJE B1.5: ' + CAST(@n AS nvarchar(10)) + N' redova OP_OsobljeLokomotiva bez radnika u OP_OsobljePlan – FK_OP_OsobljeLokomotiva_Osoba nije napravljen.';
END
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_OP_OsobljeLokomotiva_Lok')
BEGIN
    SELECT @n = COUNT(*) FROM planiranje.OP_OsobljeLokomotiva k WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_Lokomotive l WHERE l.ID = k.LokomotivaID);
    IF @n = 0
    BEGIN
        ALTER TABLE planiranje.OP_OsobljeLokomotiva WITH CHECK ADD CONSTRAINT FK_OP_OsobljeLokomotiva_Lok
            FOREIGN KEY (LokomotivaID) REFERENCES planiranje.OP_Lokomotive(ID);
        PRINT N'B1.5 FK_OP_OsobljeLokomotiva_Lok -> OP_Lokomotive.';
    END
    ELSE PRINT N'UPOZORENJE B1.5: ' + CAST(@n AS nvarchar(10)) + N' redova OP_OsobljeLokomotiva sa LokomotivaID kog nema u OP_Lokomotive – FK_OP_OsobljeLokomotiva_Lok nije napravljen.';
END
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_OP_OsobljePruga_Osoba')
BEGIN
    SELECT @n = COUNT(*) FROM planiranje.OP_OsobljePruga k WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePlan p WHERE p.DeSifra = k.DeSifra);
    IF @n = 0
    BEGIN
        ALTER TABLE planiranje.OP_OsobljePruga WITH CHECK ADD CONSTRAINT FK_OP_OsobljePruga_Osoba
            FOREIGN KEY (DeSifra) REFERENCES planiranje.OP_OsobljePlan(DeSifra);
        PRINT N'B1.5 FK_OP_OsobljePruga_Osoba.';
    END
    ELSE PRINT N'UPOZORENJE B1.5: ' + CAST(@n AS nvarchar(10)) + N' redova OP_OsobljePruga bez radnika u OP_OsobljePlan – FK_OP_OsobljePruga_Osoba nije napravljen.';
END
GO

/* ---------- B1.6 OP_MrezaVeza: PK, nove kolone, DuzinaKm ----------
   PK_OP_MrezaVeza (OP_001:215); KmKomercijalno, KmKomIzvor (OP_036:43-46); DuzinaKm decimal(9,3) NOT NULL (OP_009:93-98). */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
DECLARE @n int;
IF OBJECTPROPERTY(OBJECT_ID(N'planiranje.OP_MrezaVeza'), N'TableHasPrimaryKey') = 0
BEGIN
    SELECT @n = COUNT(*) FROM (SELECT ID FROM planiranje.OP_MrezaVeza GROUP BY ID HAVING COUNT(*) > 1) x;
    IF @n = 0 AND NOT EXISTS (SELECT 1 FROM planiranje.OP_MrezaVeza WHERE ID IS NULL)
    BEGIN
        ALTER TABLE planiranje.OP_MrezaVeza ADD CONSTRAINT PK_OP_MrezaVeza PRIMARY KEY (ID);
        PRINT N'B1.6 PK_OP_MrezaVeza.';
    END
    ELSE
    BEGIN
        UPDATE #OP043 SET Greske = Greske + 1;
        PRINT N'GREŠKA B1.6: OP_MrezaVeza.ID ima duplikate ili NULL – PK nije napravljen.';
    END
END
ELSE PRINT N'B1.6 OP_MrezaVeza već ima PK.';

IF COL_LENGTH(N'planiranje.OP_MrezaVeza', N'KmKomercijalno') IS NULL
BEGIN
    ALTER TABLE planiranje.OP_MrezaVeza ADD KmKomercijalno decimal(8,2) NULL;      -- tarifni km deonice (ST 34)
    PRINT N'B1.6 OP_MrezaVeza.KmKomercijalno.';
END
IF COL_LENGTH(N'planiranje.OP_MrezaVeza', N'KmKomIzvor') IS NULL
BEGIN
    ALTER TABLE planiranje.OP_MrezaVeza ADD KmKomIzvor nvarchar(20) NULL;          -- STP34 / DIUM / RUCNO
    PRINT N'B1.6 OP_MrezaVeza.KmKomIzvor.';
END

-- DuzinaKm: konačno decimal(9,3) NOT NULL (OP_009:96). Menja se samo ako tip ili NULL ne odgovara.
IF EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = OBJECT_ID(N'planiranje.OP_MrezaVeza') AND c.name = N'DuzinaKm'
           AND (c.is_nullable = 1 OR c.precision <> 9 OR c.scale <> 3 OR TYPE_NAME(c.system_type_id) <> N'decimal'))
BEGIN
    IF EXISTS (SELECT 1 FROM planiranje.OP_MrezaVeza WHERE DuzinaKm IS NULL)
    BEGIN
        UPDATE #OP043 SET Greske = Greske + 1;
        PRINT N'GREŠKA B1.6: OP_MrezaVeza.DuzinaKm ima NULL – kolona nije menjana.';
    END
    ELSE
    BEGIN
        EXEC sys.sp_executesql N'ALTER TABLE planiranje.OP_MrezaVeza ALTER COLUMN DuzinaKm decimal(9,3) NOT NULL;';
        PRINT N'B1.6 OP_MrezaVeza.DuzinaKm -> decimal(9,3) NOT NULL.';
    END
END
GO

/* ---------- B1.7 OP_MrezaVeza: CHECK, UX, FK A/B ----------
   CK_OP_MrezaVeza_Razlicite, CK_OP_MrezaVeza_Duzina (OP_001:223-224, OP_009:97), UX_OP_MrezaVeza_Par (OP_001:227-228),
   FK_OP_MrezaVeza_A / _B (OP_001:216-217). Kršenje je GREŠKA (stanice nisu brisane). */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
DECLARE @n int;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_MrezaVeza_Razlicite')
BEGIN
    SELECT @n = COUNT(*) FROM planiranje.OP_MrezaVeza WHERE StanicaAID = StanicaBID;
    IF @n = 0
        ALTER TABLE planiranje.OP_MrezaVeza WITH CHECK ADD CONSTRAINT CK_OP_MrezaVeza_Razlicite CHECK (StanicaAID <> StanicaBID);
    ELSE BEGIN UPDATE #OP043 SET Greske = Greske + 1; PRINT N'GREŠKA B1.7: ' + CAST(@n AS nvarchar(10)) + N' veza sa StanicaAID = StanicaBID.'; END
END
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_MrezaVeza_Duzina')
BEGIN
    SELECT @n = COUNT(*) FROM planiranje.OP_MrezaVeza WHERE NOT (DuzinaKm > 0);
    IF @n = 0
        ALTER TABLE planiranje.OP_MrezaVeza WITH CHECK ADD CONSTRAINT CK_OP_MrezaVeza_Duzina CHECK (DuzinaKm > 0);
    ELSE BEGIN UPDATE #OP043 SET Greske = Greske + 1; PRINT N'GREŠKA B1.7: ' + CAST(@n AS nvarchar(10)) + N' veza sa DuzinaKm <= 0.'; END
END
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_OP_MrezaVeza_Par')
BEGIN
    SELECT @n = COUNT(*) FROM (SELECT StanicaAID, StanicaBID FROM planiranje.OP_MrezaVeza GROUP BY StanicaAID, StanicaBID HAVING COUNT(*) > 1) x;
    IF @n = 0
        CREATE UNIQUE INDEX UX_OP_MrezaVeza_Par ON planiranje.OP_MrezaVeza(StanicaAID, StanicaBID);
    ELSE BEGIN UPDATE #OP043 SET Greske = Greske + 1; PRINT N'GREŠKA B1.7: ' + CAST(@n AS nvarchar(10)) + N' dupliranih parova stanica – UX_OP_MrezaVeza_Par nije napravljen.'; END
END
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_OP_MrezaVeza_A')
BEGIN
    SELECT @n = COUNT(*) FROM planiranje.OP_MrezaVeza v WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice s WHERE s.ID = v.StanicaAID);
    IF @n = 0
        ALTER TABLE planiranje.OP_MrezaVeza WITH CHECK ADD CONSTRAINT FK_OP_MrezaVeza_A FOREIGN KEY (StanicaAID) REFERENCES planiranje.OP_Stanice(ID);
    ELSE BEGIN UPDATE #OP043 SET Greske = Greske + 1; PRINT N'GREŠKA B1.7: ' + CAST(@n AS nvarchar(10)) + N' veza sa nepostojećom StanicaAID.'; END
END
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_OP_MrezaVeza_B')
BEGIN
    SELECT @n = COUNT(*) FROM planiranje.OP_MrezaVeza v WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice s WHERE s.ID = v.StanicaBID);
    IF @n = 0
        ALTER TABLE planiranje.OP_MrezaVeza WITH CHECK ADD CONSTRAINT FK_OP_MrezaVeza_B FOREIGN KEY (StanicaBID) REFERENCES planiranje.OP_Stanice(ID);
    ELSE BEGIN UPDATE #OP043 SET Greske = Greske + 1; PRINT N'GREŠKA B1.7: ' + CAST(@n AS nvarchar(10)) + N' veza sa nepostojećom StanicaBID.'; END
END
PRINT N'B1.7 OP_MrezaVeza: CHECK, UX i FK A/B obrađeni.';
GO

/* =====================================================================
   DEO B2 – 20 OBRISANIH TABELA, konačni oblik
   (OP_001 + kasniji ALTER-i uključeni u CREATE; imena ograničenja ista)
   ===================================================================== */

/* ---------- B2.1 OP_RegistarVerzija (OP_001:120-141) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_RegistarVerzija', N'U') IS NULL
CREATE TABLE planiranje.OP_RegistarVerzija
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_RegistarVerzija PRIMARY KEY,
    Naziv               nvarchar(200)  NOT NULL,
    OriginalniNaziv     nvarchar(260)  NULL,
    Sha256              char(64)       NULL,
    Sadrzaj             varbinary(max) NULL,          -- originalna datoteka
    Status              nvarchar(10)   NOT NULL CONSTRAINT DF_OP_RegistarVerzija_Status DEFAULT (N'NACRT')
                        CONSTRAINT CK_OP_RegistarVerzija_Status CHECK (Status IN (N'NACRT', N'VAZECA', N'ARHIVA', N'ODBACENA')),
    BrojRedova          int            NULL,
    Izvor               nvarchar(20)   NOT NULL CONSTRAINT DF_OP_RegistarVerzija_Izvor DEFAULT (N'EXCEL'), -- EXCEL / MIGRACIJA
    Uvezao              nvarchar(50)   NOT NULL CONSTRAINT DF_OP_RegistarVerzija_Uvezao DEFAULT (SUSER_SNAME()),
    Uvezeno             datetime2(0)   NOT NULL CONSTRAINT DF_OP_RegistarVerzija_Uvezeno DEFAULT (SYSDATETIME()),
    Potvrdio            nvarchar(50)   NULL,
    Potvrdjeno          datetime2(0)   NULL,
    Napomena            nvarchar(1000) NULL
);
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_OP_RegistarVerzija_Vazeca')
    CREATE UNIQUE INDEX UX_OP_RegistarVerzija_Vazeca ON planiranje.OP_RegistarVerzija(Status) WHERE Status = N'VAZECA';
GO

/* ---------- B2.2 OP_Pruga (OP_001:143-160 + OP_009:50-51 Sifra, KiM) – ostaje prazna (faza 2) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_Pruga', N'U') IS NULL
CREATE TABLE planiranje.OP_Pruga
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_Pruga PRIMARY KEY,
    RegistarVerzijaID   int            NOT NULL CONSTRAINT FK_OP_Pruga_Verzija REFERENCES planiranje.OP_RegistarVerzija(ID),
    RedniBroj           int            NULL,          -- redni broj u Registru (1, 2, 29...); OP_028: 1xx/2xx/3xx/4xx
    IdentBroj           nvarchar(10)   NULL,          -- identifikacioni broj iz knjižica (102, 125...)
    Naziv               nvarchar(300)  NOT NULL,
    NazivCir            nvarchar(300)  NULL,
    Kategorija          nvarchar(20)   NULL,          -- MAGISTRALNA / REGIONALNA / LOKALNA / MANIPULATIVNA
    Elektrificirana     bit            NULL,
    Aktivna             bit            NOT NULL CONSTRAINT DF_OP_Pruga_Aktivna DEFAULT (1),
    IzvorniID           int            NULL,          -- dbo.Pruga.ID
    Sifra               nvarchar(6)    NULL,          -- M1, R11, L14, MP3 (OP_009:50)
    KiM                 bit            NOT NULL CONSTRAINT DF_OP_Pruga_KiM DEFAULT (0)   -- OP_009:51
);
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OP_Pruga_Verzija')
    CREATE INDEX IX_OP_Pruga_Verzija ON planiranje.OP_Pruga(RegistarVerzijaID, RedniBroj);
GO

/* ---------- B2.3 OP_PrugaMesto (OP_001:162-210 + OP_009:53-54 + OP_036:47-48) – ostaje prazna (faza 2) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_PrugaMesto', N'U') IS NULL
CREATE TABLE planiranje.OP_PrugaMesto
(
    ID                      int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_PrugaMesto PRIMARY KEY,
    PrugaID                 int            NOT NULL CONSTRAINT FK_OP_PrugaMesto_Pruga REFERENCES planiranje.OP_Pruga(ID) ON DELETE CASCADE,
    RB                      int            NOT NULL,  -- redosled na pruzi
    StanicaID               int            NULL CONSTRAINT FK_OP_PrugaMesto_Stanica REFERENCES planiranje.OP_Stanice(ID),
    NazivOriginal           nvarchar(150)  NULL,      -- kako piše u Registru (ćirilica)
    Naziv                   nvarchar(150)  NOT NULL,  -- latinica
    UIC                     nvarchar(10)   NULL,
    VrstaMesta              nvarchar(40)   NULL,
    StacionazaKM            decimal(10,3)  NULL,
    StacionazaM             int            NULL,
    RastojanjeDoSledecegM   int            NULL,      -- m do sledećeg mesta na pruzi
    Kolosecnost             tinyint        NULL,      -- 1 jednokolosečna, 2 dvokolosečna
    Klasa                   nvarchar(10)   NULL,      -- D4, D3...
    Kategorija              nvarchar(10)   NULL,      -- M, R, L
    VmaxDesni               int            NULL,
    VmaxLevi                int            NULL,
    MaxDuzinaVozaAB         int            NULL,      -- m, smer A-B
    KoloseciAB              nvarchar(30)   NULL,
    MaxDuzinaVozaBA         int            NULL,      -- m, smer B-A
    KoloseciBA              nvarchar(30)   NULL,
    NacinRegulisanja        nvarchar(50)   NULL,
    NacinOsiguranja         nvarchar(50)   NULL,
    Vaga                    nvarchar(20)   NULL,
    Rampa                   nvarchar(20)   NULL,
    Posednutost             nvarchar(10)   NULL,
    OtvorenoZa              nvarchar(10)   NULL,      -- P / T / P/T
    MinPoluprecnikM         int            NULL,
    NagibStanice            decimal(6,2)   NULL,      -- promila
    MerodavniUspon          decimal(6,2)   NULL,
    MerodavniPad            decimal(6,2)   NULL,
    MerodavniOtporUspon     decimal(8,2)   NULL,      -- daN
    MerodavniOtporPad       decimal(8,2)   NULL,
    OsovinskoOpterecenjeT   decimal(6,2)   NULL,
    TovarniProfil           nvarchar(20)   NULL,
    NadmorskaVisina         decimal(8,2)   NULL,
    OsOtpor                 nvarchar(50)   NULL,      -- kolona iz dbo.PrugaStavke, značenje proveriti
    Aktivno                 bit            NOT NULL CONSTRAINT DF_OP_PrugaMesto_Aktivno DEFAULT (1),
    Promena                 nvarchar(20)   NULL,      -- NOVO / IZMENJENO / NEMA_U_DATOTECI (pregled razlika)
    OpisPromene             nvarchar(400)  NULL,
    PovezanoPo              nvarchar(10)   NULL,      -- NAZIV / KOORDINATA / RUCNO / REGISTAR (veza sa OP_Stanice)
    RegKljuc                nvarchar(80)   NULL,      -- OP_009:53
    VrstaKod                int            NULL,      -- OP_009:54
    StacionazaKomKM         decimal(10,3)  NULL,      -- OP_036:47-48, tarifni km od početka pruge (ST 34)
    CONSTRAINT UX_OP_PrugaMesto_RB UNIQUE (PrugaID, RB)
);
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OP_PrugaMesto_Stanica')
    CREATE INDEX IX_OP_PrugaMesto_Stanica ON planiranje.OP_PrugaMesto(StanicaID) INCLUDE (PrugaID, RB);
GO

/* ---------- B2.4 OP_TrasaStanice (OP_001:312-321) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_TrasaStanice', N'U') IS NULL
CREATE TABLE planiranje.OP_TrasaStanice
(
    TrasaID             int            NOT NULL CONSTRAINT FK_OP_TrasaStanice_Trasa REFERENCES planiranje.OP_Trase(ID) ON DELETE CASCADE,
    RB                  int            NOT NULL,
    StanicaID           int            NOT NULL CONSTRAINT FK_OP_TrasaStanice_Stanica REFERENCES planiranje.OP_Stanice(ID),
    PrugaID             int            NULL CONSTRAINT FK_OP_TrasaStanice_Pruga REFERENCES planiranje.OP_Pruga(ID),
    CONSTRAINT PK_OP_TrasaStanice PRIMARY KEY (TrasaID, RB)
);
GO

/* ---------- B2.5 OP_Parametri (OP_001:327-348) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_Parametri', N'U') IS NULL
CREATE TABLE planiranje.OP_Parametri
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_Parametri PRIMARY KEY,
    Kljuc               nvarchar(50)   NOT NULL,      -- OBRADA_PRIJEM_MIN, VOZNJA_MIN...
    StanicaID           int            NULL CONSTRAINT FK_OP_Parametri_Stanica REFERENCES planiranje.OP_Stanice(ID),
    StanicaDoID         int            NULL CONSTRAINT FK_OP_Parametri_StanicaDo REFERENCES planiranje.OP_Stanice(ID),
    SerijaID            int            NULL CONSTRAINT FK_OP_Parametri_Serija REFERENCES planiranje.OP_SerijeLokomotiva(ID),
    Vrednost            decimal(18,4)  NOT NULL,
    Jedinica            nvarchar(10)   NULL,
    Opis                nvarchar(300)  NULL,
    Izvor               nvarchar(20)   NULL,          -- RUCNO / KNJIZICA (vreme po relaciji iz knjižica reda vožnje)
    VaziOd              date           NOT NULL CONSTRAINT DF_OP_Parametri_VaziOd DEFAULT ('2000-01-01'), -- verzije parametra
    VaziDo              date           NULL,
    Izmenio             nvarchar(50)   NOT NULL CONSTRAINT DF_OP_Parametri_Izmenio DEFAULT (SUSER_SNAME()),
    Izmenjeno           datetime2(0)   NOT NULL CONSTRAINT DF_OP_Parametri_Izmenjeno DEFAULT (SYSDATETIME()),
    RowVer              rowversion     NOT NULL
);
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_OP_Parametri_Kljuc')
    CREATE UNIQUE INDEX UX_OP_Parametri_Kljuc ON planiranje.OP_Parametri(Kljuc, StanicaID, StanicaDoID, SerijaID, VaziOd);
GO

/* ---------- B2.6 OP_TablicaMasa (OP_001:350-370) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_TablicaMasa', N'U') IS NULL
CREATE TABLE planiranje.OP_TablicaMasa
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TablicaMasa PRIMARY KEY,
    SerijaID            int            NOT NULL CONSTRAINT FK_OP_TablicaMasa_Serija REFERENCES planiranje.OP_SerijeLokomotiva(ID),
    PrugaID             int            NULL CONSTRAINT FK_OP_TablicaMasa_Pruga REFERENCES planiranje.OP_Pruga(ID),
    StanicaOdID         int            NULL CONSTRAINT FK_OP_TablicaMasa_Od REFERENCES planiranje.OP_Stanice(ID),
    StanicaDoID         int            NULL CONSTRAINT FK_OP_TablicaMasa_Do REFERENCES planiranje.OP_Stanice(ID),
    Smer                char(2)        NULL CONSTRAINT CK_OP_TablicaMasa_Smer CHECK (Smer IN ('AB','BA')),
    BrojLokomotiva      tinyint        NOT NULL CONSTRAINT DF_OP_TablicaMasa_Broj DEFAULT (1),
    Sloj                nvarchar(10)   NOT NULL CONSTRAINT DF_OP_TablicaMasa_Sloj DEFAULT (N'RUCNA')
                        CONSTRAINT CK_OP_TablicaMasa_Sloj CHECK (Sloj IN (N'RUCNA', N'FIZIKA', N'NAUCENA')), -- 3 sloja; ručna ima prednost
    MaxMasaT            decimal(10,2)  NOT NULL,
    VaziOd              date           NULL,
    VaziDo              date           NULL,
    Napomena            nvarchar(300)  NULL,
    RowVer              rowversion     NOT NULL,
    CONSTRAINT CK_OP_TablicaMasa_Opseg CHECK (PrugaID IS NOT NULL OR (StanicaOdID IS NOT NULL AND StanicaDoID IS NOT NULL)),
    CONSTRAINT CK_OP_TablicaMasa_Masa CHECK (MaxMasaT > 0)
);
GO

/* ---------- B2.7 OP_LokomotivaZauzetost (OP_001:372-390) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_LokomotivaZauzetost', N'U') IS NULL
CREATE TABLE planiranje.OP_LokomotivaZauzetost
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_LokomotivaZauzetost PRIMARY KEY,
    LokomotivaID        int            NOT NULL CONSTRAINT FK_OP_LokomotivaZauzetost_Lok REFERENCES planiranje.OP_Lokomotive(ID),
    Vrsta               nvarchar(10)   NOT NULL CONSTRAINT CK_OP_LokomotivaZauzetost_Vrsta CHECK (Vrsta IN (N'SERVIS', N'NAMENSKA', N'PROJEKAT', N'OSTALO')),
    Od                  datetime2(0)   NOT NULL,
    Do                  datetime2(0)   NOT NULL,
    Projekat            nvarchar(100)  NULL,          -- za NAMENSKA/PROJEKAT: samo poslovi tog projekta
    Napomena            nvarchar(300)  NULL,
    Kreirao             nvarchar(50)   NOT NULL CONSTRAINT DF_OP_LokomotivaZauzetost_Kreirao DEFAULT (SUSER_SNAME()),
    Kreirano            datetime2(0)   NOT NULL CONSTRAINT DF_OP_LokomotivaZauzetost_Kreirano DEFAULT (SYSDATETIME()),
    RowVer              rowversion     NOT NULL,
    CONSTRAINT CK_OP_LokomotivaZauzetost_Period CHECK (Do > Od)
);
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OP_LokomotivaZauzetost_Lok')
    CREATE INDEX IX_OP_LokomotivaZauzetost_Lok ON planiranje.OP_LokomotivaZauzetost(LokomotivaID, Od, Do);
GO

/* ---------- B2.8 OP_PosaoLokomotiva (OP_001:430-449) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_PosaoLokomotiva', N'U') IS NULL
CREATE TABLE planiranje.OP_PosaoLokomotiva
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_PosaoLokomotiva PRIMARY KEY,
    PosaoID             int            NOT NULL CONSTRAINT FK_OP_PosaoLokomotiva_Posao REFERENCES planiranje.OP_Posao(ID) ON DELETE CASCADE,
    LokomotivaID        int            NOT NULL CONSTRAINT FK_OP_PosaoLokomotiva_Lok REFERENCES planiranje.OP_Lokomotive(ID),
    RB                  tinyint        NOT NULL CONSTRAINT DF_OP_PosaoLokomotiva_RB DEFAULT (1), -- "1 od 2"
    Vucna               bit            NOT NULL CONSTRAINT DF_OP_PosaoLokomotiva_Vucna DEFAULT (1),
    Od                  datetime2(0)   NOT NULL,      -- zauzetost sa obradom
    Do                  datetime2(0)   NOT NULL,
    PraznaVoznjaMin     int            NULL,
    Potvrdio            nvarchar(50)   NULL,
    Potvrdjeno          datetime2(0)   NULL,
    CONSTRAINT UX_OP_PosaoLokomotiva UNIQUE (PosaoID, LokomotivaID),
    CONSTRAINT CK_OP_PosaoLokomotiva_Period CHECK (Do > Od)
);
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OP_PosaoLokomotiva_Lok')
    CREATE INDEX IX_OP_PosaoLokomotiva_Lok ON planiranje.OP_PosaoLokomotiva(LokomotivaID, Od, Do);
GO

/* ---------- B2.9 OP_PosaoRuta (OP_001:452-468) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_PosaoRuta', N'U') IS NULL
CREATE TABLE planiranje.OP_PosaoRuta
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_PosaoRuta PRIMARY KEY,
    PosaoID             int            NOT NULL CONSTRAINT FK_OP_PosaoRuta_Posao REFERENCES planiranje.OP_Posao(ID) ON DELETE CASCADE,
    RB                  int            NOT NULL,
    StanicaOdID         int            NOT NULL CONSTRAINT FK_OP_PosaoRuta_Od REFERENCES planiranje.OP_Stanice(ID),
    StanicaDoID         int            NOT NULL CONSTRAINT FK_OP_PosaoRuta_Do REFERENCES planiranje.OP_Stanice(ID),
    PrugaID             int            NULL CONSTRAINT FK_OP_PosaoRuta_Pruga REFERENCES planiranje.OP_Pruga(ID),
    DuzinaKm            decimal(8,2)   NULL,
    TrasaID             int            NULL CONSTRAINT FK_OP_PosaoRuta_Trasa REFERENCES planiranje.OP_Trase(ID),
    Stanje              nvarchar(15)   NOT NULL CONSTRAINT DF_OP_PosaoRuta_Stanje DEFAULT (N'IMA_TRASU')
                        CONSTRAINT CK_OP_PosaoRuta_Stanje CHECK (Stanje IN (N'IMA_TRASU', N'NEMAMO_TRASU', N'ZAHTEV_ADHOC', N'ZATVOR')),
    Napomena            nvarchar(300)  NULL,          -- npr. broj telegrama o zatvoru
    CONSTRAINT UX_OP_PosaoRuta UNIQUE (PosaoID, RB)
);
GO

/* ---------- B2.10 OP_PlanVerzija (OP_001:470-488) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_PlanVerzija', N'U') IS NULL
CREATE TABLE planiranje.OP_PlanVerzija
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_PlanVerzija PRIMARY KEY,
    Vrsta               nvarchar(10)   NOT NULL CONSTRAINT CK_OP_PlanVerzija_Vrsta CHECK (Vrsta IN (N'NEDELJNI', N'OPERATIVNI')),
    PeriodOd            date           NOT NULL,
    PeriodDo            date           NOT NULL,
    BrojVerzije         int            NOT NULL,
    Status              nvarchar(10)   NOT NULL CONSTRAINT DF_OP_PlanVerzija_Status DEFAULT (N'NACRT')
                        CONSTRAINT CK_OP_PlanVerzija_Status CHECK (Status IN (N'NACRT', N'POTVRDJEN', N'ARHIVA')),
    Napomena            nvarchar(1000) NULL,
    Kreirao             nvarchar(50)   NOT NULL CONSTRAINT DF_OP_PlanVerzija_Kreirao DEFAULT (SUSER_SNAME()),
    Kreirano            datetime2(0)   NOT NULL CONSTRAINT DF_OP_PlanVerzija_Kreirano DEFAULT (SYSDATETIME()),
    Potvrdio            nvarchar(50)   NULL,
    Potvrdjeno          datetime2(0)   NULL,
    CONSTRAINT UX_OP_PlanVerzija UNIQUE (Vrsta, PeriodOd, BrojVerzije),
    CONSTRAINT CK_OP_PlanVerzija_Period CHECK (PeriodDo >= PeriodOd)
);
GO

/* ---------- B2.11 OP_PlanVerzijaStavka (OP_001:491-505) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_PlanVerzijaStavka', N'U') IS NULL
CREATE TABLE planiranje.OP_PlanVerzijaStavka
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_PlanVerzijaStavka PRIMARY KEY,
    PlanVerzijaID       int            NOT NULL CONSTRAINT FK_OP_PlanVerzijaStavka_Verzija REFERENCES planiranje.OP_PlanVerzija(ID) ON DELETE CASCADE,
    PosaoID             int            NOT NULL CONSTRAINT FK_OP_PlanVerzijaStavka_Posao REFERENCES planiranje.OP_Posao(ID),
    LokomotivaID        int            NULL CONSTRAINT FK_OP_PlanVerzijaStavka_Lok REFERENCES planiranje.OP_Lokomotive(ID), -- NULL = bez lokomotive
    RB                  tinyint        NULL,
    Od                  datetime2(0)   NULL,
    Do                  datetime2(0)   NULL
);
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OP_PlanVerzijaStavka_Verzija')
    CREATE INDEX IX_OP_PlanVerzijaStavka_Verzija ON planiranje.OP_PlanVerzijaStavka(PlanVerzijaID);
GO

/* ---------- B2.12 OP_OsobljeKvalifikacija (OP_001:511-527) – ostaje prazna (od OP_008 zastarela) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_OsobljeKvalifikacija', N'U') IS NULL
CREATE TABLE planiranje.OP_OsobljeKvalifikacija
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_OsobljeKvalifikacija PRIMARY KEY,
    DeSifra             int            NOT NULL CONSTRAINT FK_OP_OsobljeKvalifikacija_Osoba REFERENCES planiranje.OP_OsobljePlan(DeSifra) ON DELETE CASCADE,
    Vrsta               nvarchar(10)   NOT NULL CONSTRAINT CK_OP_OsobljeKvalifikacija_Vrsta CHECK (Vrsta IN (N'SERIJA', N'PRUGA')),
    SerijaID            int            NULL CONSTRAINT FK_OP_OsobljeKvalifikacija_Serija REFERENCES planiranje.OP_SerijeLokomotiva(ID),
    PrugaID             int            NULL CONSTRAINT FK_OP_OsobljeKvalifikacija_Pruga REFERENCES planiranje.OP_Pruga(ID),
    VaziDo              date           NULL,
    Napomena            nvarchar(300)  NULL,
    CONSTRAINT CK_OP_OsobljeKvalifikacija_Jedno CHECK ((Vrsta = N'SERIJA' AND SerijaID IS NOT NULL AND PrugaID IS NULL)
                                                    OR (Vrsta = N'PRUGA' AND PrugaID IS NOT NULL AND SerijaID IS NULL))
);
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_OP_OsobljeKvalifikacija')
    CREATE UNIQUE INDEX UX_OP_OsobljeKvalifikacija ON planiranje.OP_OsobljeKvalifikacija(DeSifra, Vrsta, SerijaID, PrugaID);
GO

/* ---------- B2.13 OP_OsobljeSerija (OP_029:27-36) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_OsobljeSerija', N'U') IS NULL
CREATE TABLE planiranje.OP_OsobljeSerija
(
    DeSifra     int            NOT NULL CONSTRAINT FK_OP_OsobljeSerija_Osoba REFERENCES planiranje.OP_OsobljePlan(DeSifra),
    SerijaID    int            NOT NULL CONSTRAINT FK_OP_OsobljeSerija_Serija REFERENCES planiranje.OP_SerijeLokomotiva(ID),
    VaziDo      date           NULL,          -- NULL = trajno
    Napomena    nvarchar(300)  NULL,
    CONSTRAINT PK_OP_OsobljeSerija PRIMARY KEY (DeSifra, SerijaID)
);
GO

/* ---------- B2.14 OP_Turnus (OP_001:529-542) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_Turnus', N'U') IS NULL
CREATE TABLE planiranje.OP_Turnus
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_Turnus PRIMARY KEY,
    Naziv               nvarchar(100)  NOT NULL,      -- "Dnevna 07–19, 2 rada / 2 odmor"
    Pocetak             time(0)        NOT NULL,
    TrajanjeMin         int            NOT NULL CONSTRAINT CK_OP_Turnus_Trajanje CHECK (TrajanjeMin BETWEEN 1 AND 1440),
    DanaRada            tinyint        NOT NULL CONSTRAINT CK_OP_Turnus_Rad CHECK (DanaRada >= 1),
    DanaOdmora          tinyint        NOT NULL,
    Nocna               bit            NOT NULL CONSTRAINT DF_OP_Turnus_Nocna DEFAULT (0),
    Aktivan             bit            NOT NULL CONSTRAINT DF_OP_Turnus_Aktivan DEFAULT (1),
    CONSTRAINT UX_OP_Turnus_Naziv UNIQUE (Naziv)
);
GO

/* ---------- B2.15 OP_OsobljeTurnus (OP_001:544-554) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_OsobljeTurnus', N'U') IS NULL
CREATE TABLE planiranje.OP_OsobljeTurnus
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_OsobljeTurnus PRIMARY KEY,
    DeSifra             int            NOT NULL CONSTRAINT FK_OP_OsobljeTurnus_Osoba REFERENCES planiranje.OP_OsobljePlan(DeSifra) ON DELETE CASCADE,
    TurnusID            int            NOT NULL CONSTRAINT FK_OP_OsobljeTurnus_Turnus REFERENCES planiranje.OP_Turnus(ID),
    Od                  date           NOT NULL,      -- prvi radni dan ciklusa
    Do                  date           NULL,
    CONSTRAINT CK_OP_OsobljeTurnus_Period CHECK (Do IS NULL OR Do >= Od)
);
GO

/* ---------- B2.16 OP_Smena (OP_001:556-571) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_Smena', N'U') IS NULL
CREATE TABLE planiranje.OP_Smena
(
    ID                      int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_Smena PRIMARY KEY,
    DeSifra                 int            NOT NULL CONSTRAINT FK_OP_Smena_Osoba REFERENCES planiranje.OP_OsobljePlan(DeSifra) ON DELETE CASCADE,
    Datum                   date           NOT NULL,
    Vrsta                   nvarchar(10)   NOT NULL CONSTRAINT CK_OP_Smena_Vrsta CHECK (Vrsta IN (N'DNEVNA', N'NOCNA', N'SLOBODAN')),
    Od                      datetime2(0)   NULL,
    Do                      datetime2(0)   NULL,
    Izvor                   nvarchar(10)   NOT NULL CONSTRAINT DF_OP_Smena_Izvor DEFAULT (N'TURNUS')
                            CONSTRAINT CK_OP_Smena_Izvor CHECK (Izvor IN (N'TURNUS', N'RUCNO')),
    LokacijaPosleStanicaID  int            NULL CONSTRAINT FK_OP_Smena_Lokacija REFERENCES planiranje.OP_Stanice(ID),
    Izmenio                 nvarchar(50)   NULL,
    CONSTRAINT UX_OP_Smena UNIQUE (DeSifra, Datum)
);
GO

/* ---------- B2.17 OP_RazlogOdsustva (OP_007:36-45) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_RazlogOdsustva', N'U') IS NULL
CREATE TABLE planiranje.OP_RazlogOdsustva
(
    ID       int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_RazlogOdsustva PRIMARY KEY,
    Naziv    nvarchar(50)   NOT NULL CONSTRAINT UX_OP_RazlogOdsustva_Naziv UNIQUE,
    Vrsta    nvarchar(10)   NOT NULL CONSTRAINT CK_OP_RazlogOdsustva_Vrsta CHECK (Vrsta IN (N'GODISNJI', N'BOLOVANJE', N'SLOBODAN', N'OSTALO')),
    RB       int            NOT NULL,
    Aktivan  bit            NOT NULL CONSTRAINT DF_OP_RazlogOdsustva_Aktivan DEFAULT (1)
);
GO

/* ---------- B2.18 OP_Odsustvo (OP_001:574-589 + OP_007:60-65 RazlogID, OdobrioDeSifra) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_Odsustvo', N'U') IS NULL
CREATE TABLE planiranje.OP_Odsustvo
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_Odsustvo PRIMARY KEY,
    DeSifra             int            NOT NULL CONSTRAINT FK_OP_Odsustvo_Osoba REFERENCES planiranje.OP_OsobljePlan(DeSifra) ON DELETE CASCADE,
    Vrsta               nvarchar(10)   NOT NULL CONSTRAINT CK_OP_Odsustvo_Vrsta CHECK (Vrsta IN (N'GODISNJI', N'BOLOVANJE', N'SLOBODAN', N'OSTALO')),
    Od                  date           NOT NULL,
    Do                  date           NOT NULL,
    Napomena            nvarchar(300)  NULL,
    Kreirao             nvarchar(50)   NOT NULL CONSTRAINT DF_OP_Odsustvo_Kreirao DEFAULT (SUSER_SNAME()),
    RazlogID            int            NULL CONSTRAINT FK_OP_Odsustvo_Razlog REFERENCES planiranje.OP_RazlogOdsustva(ID),  -- OP_007:61
    OdobrioDeSifra      int            NULL,          -- dbo.Delavci.DeSifra (OP_007:64)
    CONSTRAINT CK_OP_Odsustvo_Period CHECK (Do >= Od)
);
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OP_Odsustvo_Osoba')
    CREATE INDEX IX_OP_Odsustvo_Osoba ON planiranje.OP_Odsustvo(DeSifra, Od, Do);
GO

/* ---------- B2.19 OP_Zadatak (OP_001:592-618; CHECK Uloga konačno OP_027:34-37; TaskID/TaskOsobljeID OP_025:110-118) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_Zadatak', N'U') IS NULL
CREATE TABLE planiranje.OP_Zadatak
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_Zadatak PRIMARY KEY,
    PosaoID             int            NOT NULL CONSTRAINT FK_OP_Zadatak_Posao REFERENCES planiranje.OP_Posao(ID) ON DELETE CASCADE,
    DeSifra             int            NOT NULL CONSTRAINT FK_OP_Zadatak_Osoba REFERENCES planiranje.OP_OsobljePlan(DeSifra),
    Uloga               nvarchar(20)   NOT NULL CONSTRAINT CK_OP_Zadatak_Uloga
                        CHECK (Uloga IN (N'MASINOVODJA', N'PREGLEDAC_PRIJEM', N'PREGLEDAC_PREDAJA', N'PREVOZ_MASINOVODJA', N'PREVOZ_PRIJEM', N'PREVOZ_PREDAJA',
                                         N'MANEVRISTA', N'VOZOVODJA', N'MASINOVODJA_MANEVRA', N'OSTALO')),
    StanicaID           int            NULL CONSTRAINT FK_OP_Zadatak_Stanica REFERENCES planiranje.OP_Stanice(ID),
    Od                  datetime2(0)   NOT NULL,
    Do                  datetime2(0)   NOT NULL,
    Status              nvarchar(10)   NOT NULL CONSTRAINT DF_OP_Zadatak_Status DEFAULT (N'PREDLOZEN')
                        CONSTRAINT CK_OP_Zadatak_Status CHECK (Status IN (N'PREDLOZEN', N'POSLAT', N'PRIHVACEN', N'ODBIJEN', N'OTKAZAN')),
    RazlogOdbijanja     nvarchar(200)  NULL,
    NapomenaZaOsobu     nvarchar(1000) NULL,
    Poslao              nvarchar(50)   NULL,
    Poslato             datetime2(0)   NULL,
    Odgovoreno          datetime2(0)   NULL,
    UneoOdgovor         nvarchar(50)   NULL,
    RowVer              rowversion     NOT NULL,
    -- Bez kaskadnog brisanja: zadatak se ne briše sa taskom ni sa radnim mestom (OP_025:109).
    TaskID              int            NULL CONSTRAINT FK_OP_Zadatak_Task REFERENCES planiranje.OP_Task(ID),
    TaskOsobljeID       int            NULL CONSTRAINT FK_OP_Zadatak_TaskOsoblje REFERENCES planiranje.OP_TaskOsoblje(ID),
    CONSTRAINT CK_OP_Zadatak_Period CHECK (Do > Od)
);
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OP_Zadatak_Osoba')
    CREATE INDEX IX_OP_Zadatak_Osoba ON planiranje.OP_Zadatak(DeSifra, Od, Do) INCLUDE (Status);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_OP_Zadatak_Aktivan')
    CREATE UNIQUE INDEX UX_OP_Zadatak_Aktivan ON planiranje.OP_Zadatak(PosaoID, Uloga, DeSifra) WHERE Status IN (N'PREDLOZEN', N'POSLAT', N'PRIHVACEN');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OP_Zadatak_Task')
    CREATE INDEX IX_OP_Zadatak_Task ON planiranje.OP_Zadatak(TaskID) INCLUDE (TaskOsobljeID, Status);   -- OP_025:116-117
GO

/* ---------- B2.20 OP_PosaoDogadjaj (OP_001:624-638) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_PosaoDogadjaj', N'U') IS NULL
CREATE TABLE planiranje.OP_PosaoDogadjaj
(
    ID                  bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_PosaoDogadjaj PRIMARY KEY,
    PosaoID             int            NOT NULL CONSTRAINT FK_OP_PosaoDogadjaj_Posao REFERENCES planiranje.OP_Posao(ID) ON DELETE CASCADE,
    Vreme               datetime2(0)   NOT NULL CONSTRAINT DF_OP_PosaoDogadjaj_Vreme DEFAULT (SYSDATETIME()),
    Tip                 nvarchar(30)   NOT NULL,      -- NAJAVA, LOKOMOTIVE_POTVRDJENE, ZADATAK_POSLAT, ODGOVOR, FAZA, TERETNICA...
    Opis                nvarchar(500)  NOT NULL,
    Korisnik            nvarchar(50)   NOT NULL CONSTRAINT DF_OP_PosaoDogadjaj_Korisnik DEFAULT (SUSER_SNAME()),
    PodaciJson          nvarchar(max)  NULL
);
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OP_PosaoDogadjaj_Posao')
    CREATE INDEX IX_OP_PosaoDogadjaj_Posao ON planiranje.OP_PosaoDogadjaj(PosaoID, Vreme);
GO

/* ---------- B1.8 FK prema OP_Pruga sa vraćenih tabela (posle B2.2) ----------
   FK_OP_MrezaVeza_Pruga (OP_001:219), FK_OP_OsobljePruga_Pruga (OP_007:18).
   Prave se samo ako svi PrugaID postoje u OP_Pruga. Sada je OP_Pruga prazna -> „čeka fazu 2“ (nije greška).
   FK sa PREŽIVELIH tabela prema obnovljenim tabelama: po OP_001–040 ne postoji nijedan (katalog, odeljak 5);
   svi FK prema OP_OsobljePlan su na vraćenim/novim tabelama (B1.5, B2). */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
DECLARE @n int;
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_OP_MrezaVeza_Pruga')
BEGIN
    SELECT @n = COUNT(*) FROM planiranje.OP_MrezaVeza v
    WHERE v.PrugaID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM planiranje.OP_Pruga p WHERE p.ID = v.PrugaID);
    IF @n = 0
    BEGIN
        ALTER TABLE planiranje.OP_MrezaVeza WITH CHECK ADD CONSTRAINT FK_OP_MrezaVeza_Pruga FOREIGN KEY (PrugaID) REFERENCES planiranje.OP_Pruga(ID);
        PRINT N'B1.8 FK_OP_MrezaVeza_Pruga.';
    END
    ELSE PRINT N'B1.8 FK_OP_MrezaVeza_Pruga čeka fazu 2: ' + CAST(@n AS nvarchar(10)) + N' veza ima PrugaID kog nema u OP_Pruga.';
END
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_OP_OsobljePruga_Pruga')
BEGIN
    SELECT @n = COUNT(*) FROM planiranje.OP_OsobljePruga o
    WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_Pruga p WHERE p.ID = o.PrugaID);
    IF @n = 0
    BEGIN
        ALTER TABLE planiranje.OP_OsobljePruga WITH CHECK ADD CONSTRAINT FK_OP_OsobljePruga_Pruga FOREIGN KEY (PrugaID) REFERENCES planiranje.OP_Pruga(ID);
        PRINT N'B1.8 FK_OP_OsobljePruga_Pruga.';
    END
    ELSE PRINT N'B1.8 FK_OP_OsobljePruga_Pruga čeka fazu 2: ' + CAST(@n AS nvarchar(10)) + N' redova ima PrugaID kog nema u OP_Pruga.';
END
GO

/* =====================================================================
   DEO B3 – POČETNI PODACI (samo u praznu tabelu)
   NE pune se:
   - OP_RegistarVerzija, OP_Pruga, OP_PrugaMesto: važeća verzija je bila iz uvoza Registar.xlsx
     (OP_010:40-45), ne iz skripti; vraćaju se u fazi 2 ponovnim uvozom Registar.xlsx sa istim ID (rezervne kopije nema).
     Migracija iz dbo.Pruga (OP_002:122-147) bi napravila POGREŠNU važeću verziju (bez Sifra i mesta).
   - OP_OsobljeKvalifikacija: od OP_007/OP_008 zamenjena sa OP_OsobljePruga/OP_OsobljeLokomotiva/
     OP_OsobljeSerija; program je više ne koristi, a deo za pruge zavisi od OP_Pruga.IzvorniID.
   - Ostale tabele (TablicaMasa, Smena, Odsustvo, Zadatak, ...) nemaju podatke u skriptama.
   ===================================================================== */

/* ---------- B3.1 OP_RazlogOdsustva (OP_007:47-57) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_RazlogOdsustva)
BEGIN
    INSERT planiranje.OP_RazlogOdsustva (Naziv, Vrsta, RB) VALUES (N'Godišnji odmor', N'GODISNJI', 1);
    INSERT planiranje.OP_RazlogOdsustva (Naziv, Vrsta, RB) VALUES (N'Bolovanje', N'BOLOVANJE', 2);
    INSERT planiranje.OP_RazlogOdsustva (Naziv, Vrsta, RB) VALUES (N'Slobodan dan', N'SLOBODAN', 3);
    INSERT planiranje.OP_RazlogOdsustva (Naziv, Vrsta, RB) VALUES (N'Službeni put', N'OSTALO', 4);
    INSERT planiranje.OP_RazlogOdsustva (Naziv, Vrsta, RB) VALUES (N'Ostalo', N'OSTALO', 5);
    PRINT N'B3.1 OP_RazlogOdsustva: 5 redova.';
END
ELSE PRINT N'B3.1 OP_RazlogOdsustva nije prazna (nije menjana).';
GO

/* ---------- B3.2 OP_Parametri (19 globalnih; OP_002:312-330, OP_024:32-37, OP_034:175-180, OP_037:57-72) ----------
   Vrednosti su konačne (kasnije skripte ih ne menjaju; OP_037:75-81 samo proverava).
   Redovi iz OP_002: Izvor NULL, VaziOd = DEFAULT 2000-01-01; ostali: Izvor RUCNO, VaziOd 2000-01-01.
   Izmenio = N'OP_043' (odluka: trag obnove; izvorno OP_002 ili SUSER_SNAME()). */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri)
BEGIN
    INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, VaziOd, Izvor, Opis, Izmenio)
    SELECT s.Kljuc, s.Vrednost, s.Jedinica, '20000101', s.Izvor, s.Opis, N'OP_043'
    FROM (
        -- OP_002:315-325
        SELECT N'OBRADA_PRIJEM_MIN' AS Kljuc, CAST(60.0 AS decimal(18,4)) AS Vrednost, N'min' AS Jedinica, CAST(NULL AS nvarchar(20)) AS Izvor, N'Vreme obrade pri prijemu, ako za stanicu nije zadato drugačije' AS Opis
        UNION ALL SELECT N'OBRADA_PREDAJA_MIN',        60.0, N'min',  NULL, N'Vreme obrade pri predaji, ako za stanicu nije zadato drugačije'
        UNION ALL SELECT N'BRZINA_PRAZNE_VOZNJE_KMH',  50.0, N'km/h', NULL, N'Prosečna brzina prazne vožnje lokomotive za proračun'
        UNION ALL SELECT N'GPS_STAROST_MAX_MIN',       60.0, N'min',  NULL, N'Starija GPS pozicija se ne koristi u proračunu'
        UNION ALL SELECT N'ODMOR_POSLE_SMENE_H',       12.0, N'h',    NULL, N'Najkraći odmor osoblja između dve smene'
        UNION ALL SELECT N'MAX_RAD_H',                 12.0, N'h',    NULL, N'Najduže trajanje rada mašinovođe u jednoj smeni'
        UNION ALL SELECT N'PLAN_HORIZONT_DANA',         7.0, N'dan',  NULL, N'Dužina nedeljnog plana'
        UNION ALL SELECT N'REZERVA_PRE_POLASKA_MIN',   30.0, N'min',  NULL, N'Upozorenje dispečeru ako osoblje nije potvrdilo zadatak pre polaska'
        UNION ALL SELECT N'TEZINA_RAVNOMERNOST',       30.0, N'min',  NULL, N'Ocena ponude lokomotiva: dodatak po poslu iznad proseka nedelje'
        UNION ALL SELECT N'TEZINA_SERVIS',            120.0, N'min',  NULL, N'Ocena ponude lokomotiva: dodatak ako je servis u roku od 48 h posle posla'
        UNION ALL SELECT N'MASA_LOK_U_VUCI',            0.0, N'0/1',  NULL, N'1 = masa lokomotive se dodaje bruto masi voza pri proveri vuče (otvoreno pitanje)'
        -- OP_024:32-37
        UNION ALL SELECT N'TASK_OBRADA_MIN',          180,    N'min',  N'RUCNO', N'Trajanje taska: obrada uz vožnju (3 h)'
        UNION ALL SELECT N'BRZINA_VOZA_KMH',           40,    N'km/h', N'RUCNO', N'Trajanje taska: brzina vožnje po pruzi'
        -- OP_034:175-180
        UNION ALL SELECT N'PONUDA_KOEF_PRAZNO_JEDAN_PRAVAC', 0.5, NULL, N'RUCNO', N'Ponude: koeficijent cene za prazan prevoz u jednom pravcu'
        UNION ALL SELECT N'PONUDA_KM_TOLERANCIJA',      15,    N'km',   N'RUCNO', N'Ponude: početni opseg „Daljina“ u pretrazi sličnih ponuda (± km)'
        -- OP_037:57-72
        UNION ALL SELECT N'PONUDA_KOM_NAJBLIZA_MAX_KM', 50,    N'km',   N'RUCNO', N'Ponude: stanica van DIUM dobija komercijalni km najbliže DIUM stanice ako je ona najviše ovoliko km daleko po mreži'
        UNION ALL SELECT N'PONUDA_KOEF_PUNO_JEDAN_PRAVAC', 0.6667, NULL, N'RUCNO', N'Ponude: koeficijent cene za pun prevoz u jednom pravcu (2/3)'
        UNION ALL SELECT N'PONUDA_KOEF_PUNO_PRAZNO',     1,     NULL,    N'RUCNO', N'Ponude: koeficijent cene za dva pravca, puno-prazno ili prazno-puno (1/1)'
        UNION ALL SELECT N'PONUDA_KOEF_PUNO_PUNO',       1.3333, NULL,   N'RUCNO', N'Ponude: koeficijent cene za dva pravca, puno-puno (4/3)'
    ) s;
    PRINT N'B3.2 OP_Parametri: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' redova.';
END
ELSE PRINT N'B3.2 OP_Parametri nije prazna (nije menjana).';
GO

/* ---------- B3.3 OP_Turnus (OP_002:333-342, vremena posle OP_013:20-27: 07–19 / 19–07) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Turnus)
BEGIN
    INSERT planiranje.OP_Turnus (Naziv, Pocetak, TrajanjeMin, DanaRada, DanaOdmora, Nocna)
    SELECT N'Dnevna 07–19, 2 rada / 2 odmor', CAST('07:00' AS time(0)), 720, 2, 2, 0
    UNION ALL SELECT N'Noćna 19–07, 2 rada / 2 odmor',  CAST('19:00' AS time(0)), 720, 2, 2, 1
    UNION ALL SELECT N'Dnevna 07–19, 5 rada / 2 odmor', CAST('07:00' AS time(0)), 720, 5, 2, 0;
    PRINT N'B3.3 OP_Turnus: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' redova.';
END
ELSE PRINT N'B3.3 OP_Turnus nije prazna (nije menjana).';
GO

/* ---------- B3.4 OP_OsobljeSerija: prenos iz OP_OsobljeLokomotiva (OP_029:39-48) ----------
   NESIGURNO: pretpostavlja da je OP_OsobljeLokomotiva.LokomotivaID = OP_Lokomotive.ID (kao OP_007).
   Ako su podaci po OP_041 (LokomotivaID = serija), prenos je pogrešan – proveriti ispis B1.5 pre COMMIT-a. */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljeSerija)
BEGIN
    INSERT planiranje.OP_OsobljeSerija (DeSifra, SerijaID, VaziDo, Napomena)
    SELECT k.DeSifra, l.SerijaID,
           CASE WHEN MAX(CASE WHEN k.VaziDo IS NULL THEN 1 ELSE 0 END) = 1 THEN NULL ELSE MAX(k.VaziDo) END,
           N'Preneto iz poznavanja lokomotiva'
    FROM   planiranje.OP_OsobljeLokomotiva k
    JOIN   planiranje.OP_Lokomotive l ON l.ID = k.LokomotivaID
    WHERE  l.SerijaID IS NOT NULL
      AND  EXISTS (SELECT 1 FROM planiranje.OP_OsobljePlan p WHERE p.DeSifra = k.DeSifra)   -- dodato: FK_OP_OsobljeSerija_Osoba
      AND  NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljeSerija s WHERE s.DeSifra = k.DeSifra AND s.SerijaID = l.SerijaID)
    GROUP BY k.DeSifra, l.SerijaID;
    PRINT N'B3.4 OP_OsobljeSerija: preneto ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' znanja serija.';
END
ELSE PRINT N'B3.4 OP_OsobljeSerija nije prazna (nije menjana).';
GO

/* =====================================================================
   DEO B4 – POGLEDI (IF OBJECT_ID IS NULL, CREATE kroz sp_executesql)
   Redosled: OP_vNajava, OP_vPosao (posle OP_vJobPravac), OP_vTelegram, OP_vTeretnicaNajava,
   OP_vOsoblje, OP_vOdsustvo, OP_vOdsustvoPregled, OP_vLokomotivaKalendar, OP_vOsobljeDan.
   ===================================================================== */

/* ---------- B4.1 OP_vNajava – konačno OP_032:96-134 (ALTER -> CREATE) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_vNajava', N'V') IS NULL
BEGIN
    DECLARE @sql nvarchar(max);
    SET @sql = N'CREATE VIEW planiranje.OP_vNajava
AS
SELECT  j.ID                    AS NajavaID,
        CAST(j.ID AS nvarchar(20)) AS BrojNajave,
        j.Stanica1ID            AS OtpravnaID,
        j.Stanica3ID            AS UputnaID,
        CAST(NULL AS int)       AS OtpravnaGrID,
        CAST(NULL AS int)       AS UputnaGrID,
        j.Stanica1ID            AS PlanOtpravnaID,
        j.Stanica3ID            AS PlanUputnaID,
        RTRIM(s1.Opis)          AS PlanOtpravna,
        RTRIM(s3.Opis)          AS PlanUputna,
        RTRIM(s1.Opis)          AS Otpravna,
        RTRIM(s3.Opis)          AS Uputna,
        CAST(NULL AS nvarchar(100)) AS OtpravnaGr,
        CAST(NULL AS nvarchar(100)) AS UputnaGr,
        j.PlatilacID,
        j.PreuzimaOdID          AS PrevoznikID,
        j.Bruto1                AS BrutoT,
        j.Duzina1               AS DuzinaM,
        j.BrojKola1             AS BrojKola,
        CAST(j.SerijaKola1 AS nvarchar(50)) AS SerijaVagona,
        CAST(NULL AS int)       AS Tovareno,
        j.RIDBroj1              AS RID,
        CAST(NULL AS bit)       AS AdHoc,
        j.ETD                   AS PredvidjenoPrimanje,
        CAST(NULL AS datetime2(0)) AS StvarnoPrimanje,
        CAST(NULL AS datetime2(0)) AS PredvidjenaPredaja,
        CAST(NULL AS datetime2(0)) AS StvarnaPredaja,
        j.Status                AS StatusNajave,
        @STATUS@                AS StatusOpis,
        j.Napomena              AS NapomenaPriprema
FROM    planiranje.OP_Jobs j
LEFT JOIN dbo.stanice s1 ON s1.ID = j.Stanica1ID
LEFT JOIN dbo.stanice s3 ON s3.ID = j.Stanica3ID@SPOJ@;';
    SET @sql = REPLACE(@sql, N'@STATUS@', CASE WHEN OBJECT_ID(N'dbo.StatusVoza', N'U') IS NULL THEN N'CAST(NULL AS nvarchar(100))' ELSE N'RTRIM(st.Opis)' END);
    SET @sql = REPLACE(@sql, N'@SPOJ@', CASE WHEN OBJECT_ID(N'dbo.StatusVoza', N'U') IS NULL THEN N'' ELSE N' LEFT JOIN dbo.StatusVoza st ON st.ID = j.Status' END);
    EXEC sys.sp_executesql @sql;
    PRINT N'B4.1 OP_vNajava.';
END
GO

/* ---------- B4.2 OP_vPosao – konačno OP_030:197-215 (ALTER -> CREATE; čita OP_vJobPravac) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_vPosao', N'V') IS NULL
BEGIN
    DECLARE @sql nvarchar(max);
    SET @sql = N'CREATE VIEW planiranje.OP_vPosao
AS
SELECT  p.ID, p.NajavaID, p.RBDeonice, p.Faza, p.Status, p.TrasaID,
        p.PrijemStanicaID, p.PredajaStanicaID,
        p.PlaniraniPrijem, p.PlaniraniPolazak, p.PlaniraniDolazak, p.PlaniranaPredaja,
        p.StvarniPolazak, p.StvarniDolazak,
        p.PotrebnoLokomotiva, p.Projekat, p.OperativniVozID, p.Napomena,
        n.BrojNajave, n.Otpravna AS NajavaOtpravna, n.Uputna AS NajavaUputna,
        n.OtpravnaGr AS NajavaOtpravnaGr, n.UputnaGr AS NajavaUputnaGr,
        n.PlanOtpravnaID, n.PlanUputnaID, n.PlanOtpravna, n.PlanUputna,
        n.StatusNajave, n.StatusOpis,
        n.BrutoT AS NajavaBrutoT, n.DuzinaM AS NajavaDuzinaM, n.BrojKola AS NajavaBrojKola,
        n.SerijaVagona AS NajavaSerijaVagona, n.Tovareno AS NajavaTovareno, n.RID AS NajavaRID,
        n.PredvidjenoPrimanje, n.PredvidjenaPredaja, n.StvarnoPrimanje, n.StvarnaPredaja,
        p.RowVer
FROM    planiranje.OP_Posao p
LEFT JOIN planiranje.OP_vJobPravac n ON n.NajavaID = p.NajavaID AND n.Pravac = p.RBDeonice;';
    EXEC sys.sp_executesql @sql;
    PRINT N'B4.2 OP_vPosao.';
END
GO

/* ---------- B4.3 OP_vTelegram – OP_001:712-732 (dinamički; bez dbo.Telegrami se ne pravi -> provera B5 pada) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_vTelegram', N'V') IS NULL
BEGIN
    IF OBJECT_ID(N'dbo.Telegrami', N'U') IS NOT NULL
    BEGIN
        DECLARE @broj nvarchar(100), @od nvarchar(100), @do nvarchar(100), @sql nvarchar(max);
        SET @broj = CASE WHEN COL_LENGTH('dbo.Telegrami','BrojTelegrama') IS NOT NULL THEN N't.BrojTelegrama'
                         WHEN COL_LENGTH('dbo.Telegrami','BrTelegrama')   IS NOT NULL THEN N't.BrTelegrama' ELSE N'NULL' END;
        SET @od = CASE WHEN COL_LENGTH('dbo.Telegrami','TrajeOd') IS NOT NULL THEN N't.TrajeOd' ELSE N'NULL' END;
        SET @do = CASE WHEN COL_LENGTH('dbo.Telegrami','TrajeDo') IS NOT NULL THEN N't.TrajeDo' ELSE N'NULL' END;
        SET @sql = N'CREATE VIEW planiranje.OP_vTelegram
AS
SELECT  t.ID AS TelegramID, ' + @broj + N' AS BrojTelegrama, t.PrugaID AS IzvornaPrugaID,
        t.OdStanice AS IzvornaStanicaOdID, t.DoStanice AS IzvornaStanicaDoID,
        RTRIM(t.Kolosek) AS Kolosek,
        CASE WHEN LOWER(RTRIM(t.Kolosek)) LIKE N''%pruga%'' THEN N''ZATVOR'' ELSE N''UPOZORENJE'' END AS Vrsta,
        t.VaziOd, t.VaziDo, ' + @od + N' AS TrajeOd, ' + @do + N' AS TrajeDo,
        t.Napomena, t.Aktivan
FROM    dbo.Telegrami t;';
        EXEC sys.sp_executesql @sql;
        PRINT N'B4.3 OP_vTelegram.';
    END
    ELSE PRINT N'dbo.Telegrami ne postoji, pogled OP_vTelegram nije napravljen.';
END
GO

/* ---------- B4.4 OP_vTeretnicaNajava – OP_001:735-755 (dinamički) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_vTeretnicaNajava', N'V') IS NULL
BEGIN
    IF OBJECT_ID(N'dbo.TeretnicaStavke', N'U') IS NOT NULL
       AND COL_LENGTH('dbo.TeretnicaStavke','IDNajave') IS NOT NULL
       AND COL_LENGTH('dbo.TeretnicaStavke','Tara') IS NOT NULL
       AND COL_LENGTH('dbo.TeretnicaStavke','Neto') IS NOT NULL
    BEGIN
        DECLARE @duz nvarchar(100), @sql nvarchar(max);
        SET @duz = CASE WHEN COL_LENGTH('dbo.TeretnicaStavke','Duzina') IS NOT NULL THEN N'SUM(CAST(ts.Duzina AS decimal(10,2)))' ELSE N'NULL' END;
        SET @sql = N'CREATE VIEW planiranje.OP_vTeretnicaNajava
AS
SELECT  ts.IDNajave AS NajavaID,
        SUM(ISNULL(CAST(ts.Tara AS decimal(12,3)), 0) + ISNULL(CAST(ts.Neto AS decimal(12,3)), 0)) AS BrutoZbir,   -- jedinica kao u Teretnici (proveriti: t ili kg)
        ' + @duz + N' AS DuzinaM,
        COUNT(*) AS BrojKola
FROM    dbo.TeretnicaStavke ts
WHERE   ts.IDNajave IS NOT NULL
GROUP BY ts.IDNajave;';
        EXEC sys.sp_executesql @sql;
        PRINT N'B4.4 OP_vTeretnicaNajava.';
    END
    ELSE PRINT N'dbo.TeretnicaStavke nema očekivane kolone, pogled OP_vTeretnicaNajava nije napravljen.';
END
GO

/* ---------- B4.5 OP_vOsoblje – OP_001:757-788 + umetanje MasinovodjaManevra iz OP_027:45-68 ----------
   Umesto OBJECT_DEFINITION + STUFF (OP_027) kolona se piše odmah ispred FROM, istim izrazom
   (OP_027:47-49): iz dbo.Delavci.MasinovodjaManevra ako postoji, inače CAST(0 AS bit).
   NESIGURNO: OP_042:142-172 je pogled prepisao (uloge iz OP_OsobljePlan, kolone PomocnikMasinovodje,
   MasinovodjaManevre, Teren, Lekarski, UPlanu, StatusDelavci ...). Po uputstvu se ništa iz OP_042 ne
   uzima; ako je OP_042 bila potvrđena (COMMIT) pre OP_900 i nova verzija programa čita te kolone,
   ovaj pogled treba zameniti tekstom iz OP_042 f) (i OP_vOdsustvoPregled tekstom iz OP_042 g). */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_vOsoblje', N'V') IS NULL
BEGIN
    DECLARE @f TABLE (Kolona sysname PRIMARY KEY, Izraz nvarchar(200));
    INSERT @f VALUES (N'Masinovodja',        N'CASE WHEN d.Masinovodja > 0 THEN 1 ELSE 0 END');
    INSERT @f VALUES (N'PregledacKola',      N'CASE WHEN d.PregledacKola > 0 THEN 1 ELSE 0 END');
    INSERT @f VALUES (N'Pregledac',          N'CASE WHEN d.Pregledac > 0 THEN 1 ELSE 0 END');
    INSERT @f VALUES (N'Vozovodja',          N'CASE WHEN d.Vozovodja > 0 THEN 1 ELSE 0 END');
    INSERT @f VALUES (N'Manevrista',         N'CASE WHEN d.Manevrista > 0 THEN 1 ELSE 0 END');
    INSERT @f VALUES (N'MasinovodjaManevra', N'CASE WHEN d.MasinovodjaManevra > 0 THEN 1 ELSE 0 END');   -- OP_027:47-49
    INSERT @f VALUES (N'DeTelefon1',         N'RTRIM(d.DeTelefon1)');
    INSERT @f VALUES (N'DeEMail',            N'RTRIM(d.DeEMail)');
    INSERT @f VALUES (N'DeSifStat',          N'd.DeSifStat');
    UPDATE @f SET Izraz = CASE WHEN Kolona IN (N'DeTelefon1', N'DeEMail', N'DeSifStat') THEN N'CAST(NULL AS nvarchar(100))' ELSE N'0' END
    WHERE COL_LENGTH('dbo.Delavci', Kolona) IS NULL;
    DECLARE @sql nvarchar(max);
    SET @sql = N'CREATE VIEW planiranje.OP_vOsoblje
AS
SELECT  d.DeSifra,
        RTRIM(d.DeIme) AS Ime, RTRIM(d.DePriimek) AS Prezime,
        RTRIM(d.DePriimek) + N'' '' + RTRIM(d.DeIme) AS Naziv,
        ' + (SELECT Izraz FROM @f WHERE Kolona = N'DeTelefon1') + N' AS Telefon,
        ' + (SELECT Izraz FROM @f WHERE Kolona = N'DeEMail') + N' AS Email,
        CAST(' + (SELECT Izraz FROM @f WHERE Kolona = N'Masinovodja') + N' AS bit) AS Masinovodja,
        CAST(CASE WHEN (' + (SELECT Izraz FROM @f WHERE Kolona = N'PregledacKola') + N') = 1 OR (' + (SELECT Izraz FROM @f WHERE Kolona = N'Pregledac') + N') = 1 THEN 1 ELSE 0 END AS bit) AS PregledacKola,
        CAST(' + (SELECT Izraz FROM @f WHERE Kolona = N'Vozovodja') + N' AS bit) AS Vozovodja,
        CAST(' + (SELECT Izraz FROM @f WHERE Kolona = N'Manevrista') + N' AS bit) AS Manevrista,
        CAST(CASE WHEN ISNULL(' + (SELECT Izraz FROM @f WHERE Kolona = N'DeSifStat') + N', N'''') <> N''P'' THEN 1 ELSE 0 END AS bit) AS Aktivan,
        p.MaticnaStanicaID, CAST(ISNULL(p.UPlaniranju, 0) AS bit) AS UPlaniranju, p.Napomena
        , CAST(' + (SELECT Izraz FROM @f WHERE Kolona = N'MasinovodjaManevra') + N' AS bit) AS MasinovodjaManevra
FROM    dbo.Delavci d
LEFT JOIN planiranje.OP_OsobljePlan p ON p.DeSifra = d.DeSifra;';
    EXEC sys.sp_executesql @sql;
    PRINT N'B4.5 OP_vOsoblje (OP_001 + OP_027).';
END
GO

/* ---------- B4.6 OP_vOdsustvo – OP_001:790-834 (dinamički) ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_vOdsustvo', N'V') IS NULL
BEGIN
    DECLARE @sql nvarchar(max), @rad sysname, @kljuc sysname;
    SET @sql = N'CREATE VIEW planiranje.OP_vOdsustvo
AS
SELECT  o.DeSifra, o.Vrsta, o.Od, o.Do, o.Napomena, N''PLANIRANJE'' AS Izvor
FROM    planiranje.OP_Odsustvo o';
    IF OBJECT_ID(N'dbo.Bolovanje', N'U') IS NOT NULL
       AND COL_LENGTH('dbo.Bolovanje', 'ZaposleniID') IS NOT NULL
       AND COL_LENGTH('dbo.Bolovanje', 'DatumOd') IS NOT NULL
       AND COL_LENGTH('dbo.Bolovanje', 'DatumDo') IS NOT NULL
        SET @sql = @sql + N'
UNION ALL
SELECT  b.ZaposleniID, N''BOLOVANJE'', CAST(b.DatumOd AS date), CAST(b.DatumDo AS date), '
            + CASE WHEN COL_LENGTH('dbo.Bolovanje', 'Napomena') IS NOT NULL THEN N'CAST(b.Napomena AS nvarchar(300))' ELSE N'CAST(NULL AS nvarchar(300))' END
            + N', N''BOLOVANJE''
FROM    dbo.Bolovanje b';
    SET @rad =
        CASE WHEN COL_LENGTH('dbo.Dopust', 'DeSifra')     IS NOT NULL THEN N'DeSifra'
             WHEN COL_LENGTH('dbo.Dopust', 'DoSifDel')    IS NOT NULL THEN N'DoSifDel'
             WHEN COL_LENGTH('dbo.Dopust', 'DoSifDe')     IS NOT NULL THEN N'DoSifDe'
             WHEN COL_LENGTH('dbo.Dopust', 'DoDelavec')   IS NOT NULL THEN N'DoDelavec'
             WHEN COL_LENGTH('dbo.Dopust', 'ZaposleniID') IS NOT NULL THEN N'ZaposleniID'
             WHEN COL_LENGTH('dbo.Dopust', 'Zaposleni')   IS NOT NULL THEN N'Zaposleni' END;
    SET @kljuc =
        CASE WHEN COL_LENGTH('dbo.Dopust', 'ID')         IS NOT NULL THEN N'ID'
             WHEN COL_LENGTH('dbo.Dopust', 'DoStZapisa') IS NOT NULL THEN N'DoStZapisa' END;
    IF @rad IS NOT NULL AND @kljuc IS NOT NULL AND OBJECT_ID(N'dbo.DopustStavke', N'U') IS NOT NULL
       AND COL_LENGTH('dbo.DopustStavke', 'IDNadredjena') IS NOT NULL
       AND COL_LENGTH('dbo.DopustStavke', 'VremeOd') IS NOT NULL
       AND COL_LENGTH('dbo.DopustStavke', 'VremeDo') IS NOT NULL
        SET @sql = @sql + N'
UNION ALL
SELECT  CAST(dz.' + QUOTENAME(@rad) + N' AS int), N''GODISNJI'', CAST(ds.VremeOd AS date), CAST(ds.VremeDo AS date), '
            + CASE WHEN COL_LENGTH('dbo.DopustStavke', 'Napomena') IS NOT NULL THEN N'CAST(ds.Napomena AS nvarchar(300))' ELSE N'CAST(NULL AS nvarchar(300))' END
            + N', N''DOPUST''
FROM    dbo.DopustStavke ds
JOIN    dbo.Dopust dz ON dz.' + QUOTENAME(@kljuc) + N' = ds.IDNadredjena';
    ELSE PRINT N'Godišnji odmori (dbo.Dopust) nisu povezani: kolona radnika nije prepoznata. Dopuniti OP_vOdsustvo.';
    SET @sql = @sql + N';';
    EXEC sys.sp_executesql @sql;
    PRINT N'B4.6 OP_vOdsustvo.';
END
GO

/* ---------- B4.7 OP_vOdsustvoPregled – OP_007:67-88 ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_vOdsustvoPregled', N'V') IS NULL
BEGIN
    DECLARE @sql nvarchar(max);
    SET @sql = N'CREATE VIEW planiranje.OP_vOdsustvoPregled
AS
SELECT  v.DeSifra, s.Naziv AS Zaposleni, v.Od, v.Do,
        CAST(CASE v.Vrsta WHEN N''BOLOVANJE'' THEN N''Bolovanje'' WHEN N''GODISNJI'' THEN N''Godišnji odmor'' ELSE v.Vrsta END AS nvarchar(50)) AS Razlog,
        CAST(NULL AS nvarchar(100)) AS Odobrio, CAST(v.Napomena AS nvarchar(300)) AS Napomena, v.Izvor,
        s.Masinovodja, s.PregledacKola, s.Vozovodja, s.Manevrista
FROM    planiranje.OP_vOdsustvo v
JOIN    planiranje.OP_vOsoblje s ON s.DeSifra = v.DeSifra
WHERE   v.Izvor <> N''PLANIRANJE''
UNION ALL
SELECT  o.DeSifra, s.Naziv, o.Od, o.Do,
        CAST(ISNULL(r.Naziv, o.Vrsta) AS nvarchar(50)),
        CAST(a.Naziv AS nvarchar(100)), o.Napomena, N''PLANIRANJE'',
        s.Masinovodja, s.PregledacKola, s.Vozovodja, s.Manevrista
FROM    planiranje.OP_Odsustvo o
JOIN    planiranje.OP_vOsoblje s ON s.DeSifra = o.DeSifra
LEFT JOIN planiranje.OP_RazlogOdsustva r ON r.ID = o.RazlogID
LEFT JOIN planiranje.OP_vOsoblje a ON a.DeSifra = o.OdobrioDeSifra;';
    EXEC sys.sp_executesql @sql;
    PRINT N'B4.7 OP_vOdsustvoPregled.';
END
GO

/* ---------- B4.8 OP_vLokomotivaKalendar – OP_001:836-848 ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_vLokomotivaKalendar', N'V') IS NULL
BEGIN
    DECLARE @sql nvarchar(max);
    SET @sql = N'CREATE VIEW planiranje.OP_vLokomotivaKalendar
AS
SELECT  pl.LokomotivaID, N''POSAO'' AS Vrsta, pl.PosaoID, pl.RB, pl.Vucna,
        pl.Od, pl.Do, CAST(NULL AS nvarchar(100)) AS Projekat, CAST(NULL AS nvarchar(300)) AS Napomena
FROM    planiranje.OP_PosaoLokomotiva pl
JOIN    planiranje.OP_Posao p ON p.ID = pl.PosaoID AND p.Status <> N''OTKAZAN''
UNION ALL
SELECT  z.LokomotivaID, z.Vrsta, NULL, NULL, NULL, z.Od, z.Do, z.Projekat, z.Napomena
FROM    planiranje.OP_LokomotivaZauzetost z;';
    EXEC sys.sp_executesql @sql;
    PRINT N'B4.8 OP_vLokomotivaKalendar.';
END
GO

/* ---------- B4.9 OP_vOsobljeDan – OP_001:850-863 ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
IF OBJECT_ID(N'planiranje.OP_vOsobljeDan', N'V') IS NULL
BEGIN
    DECLARE @sql nvarchar(max);
    SET @sql = N'CREATE VIEW planiranje.OP_vOsobljeDan
AS
SELECT  s.DeSifra, s.Datum, s.Vrsta AS Smena, s.Od, s.Do,
        o.Vrsta AS Odsustvo,
        (SELECT COUNT(*) FROM planiranje.OP_Zadatak z
          WHERE z.DeSifra = s.DeSifra AND z.Status IN (N''POSLAT'', N''PRIHVACEN'')
            AND z.Od < DATEADD(day, 1, CAST(s.Datum AS datetime2(0))) AND z.Do > CAST(s.Datum AS datetime2(0))) AS BrojZadataka
FROM    planiranje.OP_Smena s
OUTER APPLY (SELECT TOP 1 x.Vrsta FROM planiranje.OP_vOdsustvo x
             WHERE x.DeSifra = s.DeSifra AND s.Datum BETWEEN x.Od AND x.Do ORDER BY x.Od DESC) o;';
    EXEC sys.sp_executesql @sql;
    PRINT N'B4.9 OP_vOsobljeDan.';
END
GO

/* =====================================================================
   DEO B5 – PROVERE, SPISAK OBJEKATA, COMMIT / ROLLBACK
   ===================================================================== */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_043: transakcija nije otvorena (ranija greška) – ostatak se ne izvršava.',16,1); SET NOEXEC ON; END
GO
DECLARE @Potvrdi bit, @greske int, @n int, @ime sysname, @i int, @max int;
SELECT @Potvrdi = Potvrdi FROM #OP043;
SET @greske = 0;

-- 1. Svih 20 tabela i 9 pogleda postoje
DECLARE @o TABLE (RB int IDENTITY(1,1), Ime sysname, Tip char(1));
INSERT @o (Ime, Tip) VALUES (N'OP_RegistarVerzija', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_Pruga', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_PrugaMesto', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_TrasaStanice', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_Parametri', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_TablicaMasa', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_LokomotivaZauzetost', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_PosaoLokomotiva', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_PosaoRuta', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_PlanVerzija', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_PlanVerzijaStavka', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_OsobljeKvalifikacija', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_OsobljeSerija', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_Turnus', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_OsobljeTurnus', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_Smena', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_RazlogOdsustva', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_Odsustvo', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_Zadatak', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_PosaoDogadjaj', 'U');
INSERT @o (Ime, Tip) VALUES (N'OP_vNajava', 'V');
INSERT @o (Ime, Tip) VALUES (N'OP_vPosao', 'V');
INSERT @o (Ime, Tip) VALUES (N'OP_vTelegram', 'V');
INSERT @o (Ime, Tip) VALUES (N'OP_vTeretnicaNajava', 'V');
INSERT @o (Ime, Tip) VALUES (N'OP_vOsoblje', 'V');
INSERT @o (Ime, Tip) VALUES (N'OP_vOdsustvo', 'V');
INSERT @o (Ime, Tip) VALUES (N'OP_vOdsustvoPregled', 'V');
INSERT @o (Ime, Tip) VALUES (N'OP_vLokomotivaKalendar', 'V');
INSERT @o (Ime, Tip) VALUES (N'OP_vOsobljeDan', 'V');
SELECT @i = 1, @max = MAX(RB) FROM @o;
WHILE @i <= @max
BEGIN
    SELECT @ime = Ime FROM @o WHERE RB = @i;
    IF OBJECT_ID(N'planiranje.' + @ime, (SELECT Tip FROM @o WHERE RB = @i)) IS NULL
    BEGIN
        SET @greske = @greske + 1;
        PRINT N'GREŠKA: ne postoji planiranje.' + @ime + N'.';
    END
    SET @i = @i + 1;
END

-- 2. OP_OsobljePlan: bez NULL u Aktivan/ulogama, kolone NOT NULL, najmanje 116 redova
SELECT @n = COUNT(*) FROM planiranje.OP_OsobljePlan
WHERE Aktivan IS NULL OR Masinovodja IS NULL OR PregledacKola IS NULL OR Vozovodja IS NULL
   OR Manevrista IS NULL OR PomocnikMasinovodje IS NULL OR MasinovodjaManevre IS NULL;
IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_OsobljePlan ima NULL u Aktivan/ulogama u ' + CAST(@n AS nvarchar(10)) + N' redova.'; END
SELECT @n = COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID(N'planiranje.OP_OsobljePlan') AND is_nullable = 1
   AND name IN (N'Aktivan', N'Masinovodja', N'PregledacKola', N'Vozovodja', N'Manevrista', N'PomocnikMasinovodje', N'MasinovodjaManevre');
IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: ' + CAST(@n AS nvarchar(10)) + N' kolona Aktivan/uloga u OP_OsobljePlan je i dalje NULL.'; END
SELECT @n = COUNT(*) FROM planiranje.OP_OsobljePlan;
IF @n < 116 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_OsobljePlan ima ' + CAST(@n AS nvarchar(10)) + N' redova (očekivano 116 ili više).'; END

-- 3. OP_MrezaVeza: PK i 1136 redova
IF OBJECTPROPERTY(OBJECT_ID(N'planiranje.OP_MrezaVeza'), N'TableHasPrimaryKey') = 0
BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_MrezaVeza nema PK.'; END
SELECT @n = COUNT(*) FROM planiranje.OP_MrezaVeza;
IF @n <> 1136 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_MrezaVeza ima ' + CAST(@n AS nvarchar(10)) + N' redova (očekivano 1136).'; END
IF COL_LENGTH(N'planiranje.OP_MrezaVeza', N'KmKomercijalno') IS NULL OR COL_LENGTH(N'planiranje.OP_MrezaVeza', N'KmKomIzvor') IS NULL
BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_MrezaVeza nema KmKomercijalno/KmKomIzvor.'; END

-- 4. Broj redova vraćenih tabela nije manji nego na početku
IF (SELECT COUNT(*) FROM planiranje.OP_OsobljePlan)       < (SELECT PreOsobljePlan FROM #OP043)
   OR (SELECT COUNT(*) FROM planiranje.OP_OsobljeLokomotiva) < (SELECT PreOsobljeLokomotiva FROM #OP043)
   OR (SELECT COUNT(*) FROM planiranje.OP_OsobljePruga)      < (SELECT PreOsobljePruga FROM #OP043)
   OR (SELECT COUNT(*) FROM planiranje.OP_MrezaVeza)         < (SELECT PreMrezaVeza FROM #OP043)
BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: neka vraćena tabela ima manje redova nego na početku.'; END

-- 5. OP_RazlogOdsustva = 5
SELECT @n = COUNT(*) FROM planiranje.OP_RazlogOdsustva;
IF @n <> 5 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_RazlogOdsustva ima ' + CAST(@n AS nvarchar(10)) + N' redova (očekivano 5).'; END

-- 6. Greške iz ranijih delova
SET @greske = @greske + (SELECT Greske FROM #OP043);

-- Spisak: tabele šeme planiranje sa brojem redova
SELECT t.name AS Tabela, SUM(p.rows) AS Redova,
       CASE WHEN o.Ime IS NOT NULL THEN N'OBNOVLJENA' WHEN t.name IN (N'OP_OsobljePlan', N'OP_OsobljeLokomotiva', N'OP_OsobljePruga', N'OP_MrezaVeza') THEN N'VRAĆENA' ELSE N'' END AS Napomena
FROM   sys.tables t
JOIN   sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
LEFT JOIN @o o ON o.Ime = t.name AND o.Tip = 'U'
WHERE  t.schema_id = SCHEMA_ID(N'planiranje') AND t.name LIKE N'OP[_]%'
GROUP BY t.name, o.Ime
ORDER BY t.name;

-- Spisak: pogledi
SELECT v.name AS Pogled, CASE WHEN o.Ime IS NOT NULL THEN N'OBNOVLJEN' ELSE N'' END AS Napomena
FROM   sys.views v LEFT JOIN @o o ON o.Ime = v.name AND o.Tip = 'V'
WHERE  v.schema_id = SCHEMA_ID(N'planiranje')
ORDER BY v.name;

-- Spisak: FK na obnovljenim i vraćenim tabelama (i prema njima)
SELECT fk.name AS FK, OBJECT_NAME(fk.parent_object_id) AS Tabela, OBJECT_NAME(fk.referenced_object_id) AS Referenca,
       fk.delete_referential_action_desc AS OnDelete, fk.is_not_trusted AS NijeProveren
FROM   sys.foreign_keys fk
WHERE  fk.schema_id = SCHEMA_ID(N'planiranje')
  AND (OBJECT_NAME(fk.parent_object_id) IN (SELECT Ime FROM @o WHERE Tip = 'U')
       OR OBJECT_NAME(fk.referenced_object_id) IN (SELECT Ime FROM @o WHERE Tip = 'U')
       OR OBJECT_NAME(fk.parent_object_id) IN (N'OP_OsobljePlan', N'OP_OsobljeLokomotiva', N'OP_OsobljePruga', N'OP_MrezaVeza'))
ORDER BY OBJECT_NAME(fk.parent_object_id), fk.name;

SELECT N'POSLE' AS Stanje,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljePlan) AS OsobljePlan,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljePlan WHERE Aktivan = 1) AS Aktivnih,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljeLokomotiva) AS OsobljeLokomotiva,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljePruga) AS OsobljePruga,
       (SELECT COUNT(*) FROM planiranje.OP_MrezaVeza) AS MrezaVeza,
       (SELECT COUNT(*) FROM planiranje.OP_Parametri) AS Parametri,
       (SELECT COUNT(*) FROM planiranje.OP_Turnus) AS Turnusi,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljeSerija) AS OsobljeSerija;

IF @greske > 0
BEGIN
    ROLLBACK TRANSACTION;
    PRINT N'PROVERA PALA (' + CAST(@greske AS nvarchar(10)) + N' grešaka) – ROLLBACK. Ništa iz dela B nije upisano (rezervna kopija bkp_OP043_OP_OsobljePlan ostaje).';
END
ELSE IF @Potvrdi = 1
BEGIN
    COMMIT TRANSACTION;
    PRINT N'COMMIT – OP_043 upisana.';
END
ELSE
BEGIN
    ROLLBACK TRANSACTION;
    PRINT N'PROBA – ROLLBACK (provera prošla). Za upis postaviti @Potvrdi = 1.';
END
GO
SET NOEXEC OFF;
GO
IF @@TRANCOUNT > 0
BEGIN
    ROLLBACK TRANSACTION;
    PRINT N'OP_043: otvorena transakcija je vraćena (ROLLBACK) – skripta nije stigla do kraja.';
END
GO

/* =====================================================================
   Poništavanje (ručno, po potrebi, posle COMMIT-a; briše SAMO objekte koje je OP_043 napravila,
   redom suprotnim od pravljenja – podaci u njima se gube):

DROP VIEW planiranje.OP_vOsobljeDan;
DROP VIEW planiranje.OP_vLokomotivaKalendar;
DROP VIEW planiranje.OP_vOdsustvoPregled;
DROP VIEW planiranje.OP_vOdsustvo;
DROP VIEW planiranje.OP_vOsoblje;
DROP VIEW planiranje.OP_vTeretnicaNajava;
DROP VIEW planiranje.OP_vTelegram;
DROP VIEW planiranje.OP_vPosao;
DROP VIEW planiranje.OP_vNajava;
ALTER TABLE planiranje.OP_OsobljePruga DROP CONSTRAINT FK_OP_OsobljePruga_Pruga;   -- ako je napravljen
ALTER TABLE planiranje.OP_MrezaVeza    DROP CONSTRAINT FK_OP_MrezaVeza_Pruga;      -- ako je napravljen
DROP TABLE planiranje.OP_PosaoDogadjaj;
DROP TABLE planiranje.OP_Zadatak;
DROP TABLE planiranje.OP_Odsustvo;
DROP TABLE planiranje.OP_RazlogOdsustva;
DROP TABLE planiranje.OP_Smena;
DROP TABLE planiranje.OP_OsobljeTurnus;
DROP TABLE planiranje.OP_Turnus;
DROP TABLE planiranje.OP_OsobljeSerija;
DROP TABLE planiranje.OP_OsobljeKvalifikacija;
DROP TABLE planiranje.OP_PlanVerzijaStavka;
DROP TABLE planiranje.OP_PlanVerzija;
DROP TABLE planiranje.OP_PosaoRuta;
DROP TABLE planiranje.OP_PosaoLokomotiva;
DROP TABLE planiranje.OP_LokomotivaZauzetost;
DROP TABLE planiranje.OP_TablicaMasa;
DROP TABLE planiranje.OP_Parametri;
DROP TABLE planiranje.OP_TrasaStanice;
DROP TABLE planiranje.OP_PrugaMesto;
DROP TABLE planiranje.OP_Pruga;
DROP TABLE planiranje.OP_RegistarVerzija;
-- Vraćene tabele (ograničenja; podaci ostaju):
ALTER TABLE planiranje.OP_MrezaVeza DROP CONSTRAINT FK_OP_MrezaVeza_A, FK_OP_MrezaVeza_B, CK_OP_MrezaVeza_Razlicite, CK_OP_MrezaVeza_Duzina,
      DF_OP_MrezaVeza_Izvor, DF_OP_MrezaVeza_Aktivna, DF_OP_MrezaVeza_KiM, PK_OP_MrezaVeza;
DROP INDEX UX_OP_MrezaVeza_Par ON planiranje.OP_MrezaVeza;
ALTER TABLE planiranje.OP_MrezaVeza DROP COLUMN KmKomercijalno, KmKomIzvor;
ALTER TABLE planiranje.OP_OsobljePruga DROP CONSTRAINT FK_OP_OsobljePruga_Osoba;
ALTER TABLE planiranje.OP_OsobljeLokomotiva DROP CONSTRAINT FK_OP_OsobljeLokomotiva_Osoba, FK_OP_OsobljeLokomotiva_Lok;
ALTER TABLE planiranje.OP_OsobljePlan DROP CONSTRAINT FK_OP_OsobljePlan_MaticnaStanica, FK_OP_OsobljePlan_TerenStanica,
      DF_OP_OsobljePlan_UPlaniranju, DF_OP_OsobljePlan_Izmenio, DF_OP_OsobljePlan_Aktivan, DF_OP_OsobljePlan_Masinovodja,
      DF_OP_OsobljePlan_PregledacKola, DF_OP_OsobljePlan_Vozovodja, DF_OP_OsobljePlan_Manevrista, DF_OP_OsobljePlan_PomocnikMasinovodje,
      DF_OP_OsobljePlan_MasinovodjaManevre, DF_OP_OsobljePlan_Teren, DF_OP_OsobljePlan_Auto, DF_OP_OsobljePlan_SamoDomicilna,
      DF_OP_OsobljePlan_Lekarski, DF_OP_OsobljePlan_PeriodicniIspit, DF_OP_OsobljePlan_Skolovanje;
-- NULL vrednosti Aktivan/uloga: vratiti iz planiranje.bkp_OP043_OP_OsobljePlan (posle ALTER COLUMN … bit NULL).

   Šta OP_043 NE vraća:
   - Podatke OP_Pruga, OP_PrugaMesto, OP_RegistarVerzija (faza 2: ponovni uvoz Registar.xlsx, isti ID 99–189),
     pa ni FK_OP_MrezaVeza_Pruga i FK_OP_OsobljePruga_Pruga (prave se posle faze 2 – isti uslov kao B1.8).
   - Podatke tabela koje je punio program: OP_TablicaMasa, OP_LokomotivaZauzetost, OP_PosaoLokomotiva, OP_PosaoRuta,
     OP_PosaoDogadjaj, OP_PlanVerzija(Stavka), OP_OsobljeTurnus, OP_Smena, OP_Odsustvo, OP_Zadatak, OP_TrasaStanice,
     ručno dodate razloge odsustva, turnuse i parametre po stanici/seriji.
   - OP_OsobljeKvalifikacija (zastarela od OP_008) i migraciju iz dbo (OP_002 koraci 4 i 9).
   - Ništa iz OP_042: CK_OP_OsobljePlan_TerenStanica, FK_OP_OsobljePruga_OdStanica / _DoStanica,
     pogledi OP_vOsoblje i OP_vOdsustvoPregled u obliku iz OP_042 f) i g).
   - FK_OP_OsobljeLokomotiva_Lok prema OP_SerijeLokomotiva (OP_041:80-101) – ovde ide prema OP_Lokomotive (odluka).
   - Rezervne kopije bkp_OP042_* (obrisane u OP_900).
   - Prava: nisu potrebna (OP_005:22 GRANT na nivou šeme planiranje).
   ===================================================================== */
