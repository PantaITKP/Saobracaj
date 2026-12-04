/* =====================================================================
   OP_042_Osoblje_dorada2.sql
   Dorada 2 (KP-26-12-03): OP_OsobljePlan je izvor istine za uloge.

   Deo 1 (uvek): rezervne kopije pogođenih tabela, ako ih još nema:
       planiranje.bkp_OP042_OP_OsobljePlan
       planiranje.bkp_OP042_OP_OsobljeLokomotiva
       planiranje.bkp_OP042_OP_OsobljeSerija
       planiranje.bkp_OP042_OP_OsobljePruga (samo redovi bez Od ili Do)
   Deo 2 (u jednoj transakciji):
     a) UPlaniranju = Aktivan (jednokratno; program posle toga piše obe kolone
        istom vrednošću). Perftech_Beograd posle obnove: 99 redova.
     b0) OP_OsobljeLokomotiva po lokomotivi -> po seriji (samo ako FK na
        LokomotivaID još upućuje na OP_Lokomotive; stanje posle obnove 04.12.):
        LokomotivaID = OP_Lokomotive.SerijaID; više lokomotiva iste serije kod
        istog radnika postaje jedan red (VaziDo: trajno ako je bilo koji red
        trajan, inače najkasniji datum). Stari FK se uklanja (ALTER TABLE DROP
        CONSTRAINT), novi FK_OP_OsobljeLokomotiva_Serija -> OP_SerijeLokomotiva.
        Lokomotiva bez serije = greška, ROLLBACK. Perftech_Beograd: 8 redova
        (lokomotive 1, 2, 3 = serija 185; 15 = serija 441) -> 6 redova.
     b) Poznavanje serija: redovi iz OP_OsobljeSerija kojih nema u
        OP_OsobljeLokomotiva (LokomotivaID = SerijaID) se prenose. Program
        posle ove skripte čita samo OP_OsobljeLokomotiva; OP_OsobljeSerija
        ostaje dok se brisanje ne potvrdi.
     b1) Stari redovi OP_OsobljePruga bez Od/Do (pre Excel-a; Perftech_Beograd
        posle obnove: 9 redova na M1, M2, M4, M5) dobijaju celu prugu:
        Od = prvo, Do = poslednje mesto pruge sa StanicaID po RB
        (odluka 04.12.), da provera 15 u OP_004 i matrica nemaju izuzetak.
        Pruga bez ijednog mesta sa stanicom = greška, ROLLBACK.
     c) FK OP_OsobljePruga.OdStanicaID / DoStanicaID -> OP_Stanice (na
        Perftech_Beograd već postoje iz OP_046 – ne radi se ništa).
        CHECK Od <> Do se NE dodaje (dva reda imaju Od = Do; odluka 3.12.).
     d) CHECK: stanica na terenu samo kad je Teren = 1.
     e) Ponovna provera (WITH CHECK) stranih ključeva prema OP_OsobljePlan,
        koji su posle ponovnog pravljenja tabele ostali „not trusted“.
     f) Pogled OP_vOsoblje: uloge, Aktivan i ostali podaci iz OP_OsobljePlan;
        ime, telefon i e-mail iz dbo.Delavci. Radnik bez reda u planu ima
        Aktivan = 0 i sve uloge 0. Kolona MasinovodjaManevra ostaje (isto što
        i MasinovodjaManevre) da stari kod ne bi pao.
     g) Pogled OP_vOdsustvoPregled: dodate uloge PomocnikMasinovodje i
        MasinovodjaManevre.
   Promenljiva @Potvrdi je na početku dela 2:
       @Potvrdi = 0  proba: sve se izvrši i proveri, pa ROLLBACK (podrazumevano),
       @Potvrdi = 1  COMMIT, samo ako su sve provere prošle.
   - U dbo se ništa ne menja. Ništa se ne briše. Može da se pokrene više puta.
   - Pokreće se ručno, posle OP_041. Nova verzija programa ne radi bez nje.
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ARITHABORT ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

/* ---------- Preduslovi (OP_041) ---------- */
IF COL_LENGTH('planiranje.OP_OsobljePlan', 'Lekarski') IS NULL
   OR COL_LENGTH('planiranje.OP_OsobljePlan', 'PomocnikMasinovodje') IS NULL
   OR COL_LENGTH('planiranje.OP_OsobljePlan', 'TerenStanicaID') IS NULL
   OR COL_LENGTH('planiranje.OP_OsobljePruga', 'OdStanicaID') IS NULL
   OR NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE parent_object_id = OBJECT_ID(N'planiranje.OP_OsobljeLokomotiva')
                  AND referenced_object_id IN (OBJECT_ID(N'planiranje.OP_SerijeLokomotiva'), OBJECT_ID(N'planiranje.OP_Lokomotive')))
   OR COL_LENGTH('planiranje.OP_Lokomotive', 'SerijaID') IS NULL
BEGIN
    RAISERROR(N'Šema nije spremna: prvo pokrenuti OP_041. Ništa nije menjano.', 16, 1);
    SET NOEXEC ON;   -- ostatak skripte se ne izvršava
END
GO

/* ---------- Deo 1: rezervne kopije ---------- */
IF OBJECT_ID(N'planiranje.bkp_OP042_OP_OsobljePlan', N'U') IS NULL
BEGIN
    SELECT DeSifra, Aktivan, MaticnaStanicaID, Masinovodja, PregledacKola, Vozovodja, Manevrista, PomocnikMasinovodje, MasinovodjaManevre,
           Teren, TerenStanicaID, Auto, SamoDomicilna, Lekarski, PeriodicniIspit, Skolovanje, UPlaniranju, Napomena, Izmenio,
           CAST(RowVer AS binary(8)) AS RowVerBilo, SYSDATETIME() AS Kopirano
    INTO   planiranje.bkp_OP042_OP_OsobljePlan
    FROM   planiranje.OP_OsobljePlan;
    PRINT N'Rezervna kopija bkp_OP042_OP_OsobljePlan: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' redova.';
END
ELSE PRINT N'Rezervna kopija bkp_OP042_OP_OsobljePlan već postoji (nije menjana).';

IF OBJECT_ID(N'planiranje.bkp_OP042_OP_OsobljeLokomotiva', N'U') IS NULL
BEGIN
    SELECT DeSifra, LokomotivaID, VaziDo, Napomena, SYSDATETIME() AS Kopirano
    INTO   planiranje.bkp_OP042_OP_OsobljeLokomotiva
    FROM   planiranje.OP_OsobljeLokomotiva;
    PRINT N'Rezervna kopija bkp_OP042_OP_OsobljeLokomotiva: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' redova.';
END
ELSE PRINT N'Rezervna kopija bkp_OP042_OP_OsobljeLokomotiva već postoji (nije menjana).';

IF OBJECT_ID(N'planiranje.OP_OsobljeSerija', N'U') IS NOT NULL AND OBJECT_ID(N'planiranje.bkp_OP042_OP_OsobljeSerija', N'U') IS NULL
BEGIN
    SELECT DeSifra, SerijaID, VaziDo, Napomena, SYSDATETIME() AS Kopirano
    INTO   planiranje.bkp_OP042_OP_OsobljeSerija
    FROM   planiranje.OP_OsobljeSerija;
    PRINT N'Rezervna kopija bkp_OP042_OP_OsobljeSerija: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' redova.';
END
GO

IF OBJECT_ID(N'planiranje.bkp_OP042_OP_OsobljePruga', N'U') IS NULL
BEGIN
    SELECT DeSifra, PrugaID, VaziDo, Napomena, OdStanicaID, DoStanicaID, SYSDATETIME() AS Kopirano
    INTO   planiranje.bkp_OP042_OP_OsobljePruga
    FROM   planiranje.OP_OsobljePruga
    WHERE  OdStanicaID IS NULL OR DoStanicaID IS NULL;
    PRINT N'Rezervna kopija bkp_OP042_OP_OsobljePruga: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' redova.';
END
ELSE PRINT N'Rezervna kopija bkp_OP042_OP_OsobljePruga već postoji (nije menjana).';
GO

/* ---------- Deo 2: izmene u transakciji ---------- */
DECLARE @Potvrdi bit;
SET @Potvrdi = 0;

DECLARE @sql nvarchar(max), @n int, @greske int, @prenetoSerija int, @uskladjeno int, @fkLok sysname, @pretvoreno int, @celaPruga int;
SET @greske = 0;
SET @pretvoreno = 0;
SET @celaPruga = 0;
-- FK na LokomotivaID koji još upućuje na pojedinačne lokomotive (stanje posle obnove).
SELECT @fkLok = fk.name
FROM   sys.foreign_keys fk JOIN sys.foreign_key_columns fc ON fc.constraint_object_id = fk.object_id
WHERE  fk.parent_object_id = OBJECT_ID(N'planiranje.OP_OsobljeLokomotiva')
  AND  COL_NAME(fc.parent_object_id, fc.parent_column_id) = N'LokomotivaID'
  AND  fk.referenced_object_id = OBJECT_ID(N'planiranje.OP_Lokomotive');
CREATE TABLE #Ser (DeSifra int NOT NULL, SerijaID int NOT NULL, VaziDo date NULL, Napomena nvarchar(300) COLLATE DATABASE_DEFAULT NULL, PRIMARY KEY (DeSifra, SerijaID));

-- Stanje pre
SELECT N'PRE' AS Stanje,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljePlan) AS OsobljePlan,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljePlan WHERE Aktivan = 1) AS Aktivnih,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljePlan WHERE UPlaniranju = 1) AS UPlaniranju1,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljePlan WHERE UPlaniranju <> Aktivan) AS UPlaniranjuRazlicito,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljeLokomotiva) AS ZnanjaSerija,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljePruga WHERE OdStanicaID IS NULL OR DoStanicaID IS NULL) AS PrugaBezOdDo,
       (SELECT COUNT(*) FROM sys.foreign_keys WHERE referenced_object_id = OBJECT_ID(N'planiranje.OP_OsobljePlan') AND is_not_trusted = 1) AS FkNeprovereno;

BEGIN TRY
    BEGIN TRANSACTION;

    -- a) UPlaniranju = Aktivan
    UPDATE planiranje.OP_OsobljePlan SET UPlaniranju = Aktivan WHERE UPlaniranju <> Aktivan;
    SET @uskladjeno = @@ROWCOUNT;
    PRINT N'a) UPlaniranju usklađeno sa Aktivan: ' + CAST(@uskladjeno AS nvarchar(10)) + N' redova.';

    -- b0) OP_OsobljeLokomotiva: lokomotiva -> serija
    IF @fkLok IS NOT NULL
    BEGIN
        -- Rezervna kopija mora postojati i biti jednaka tabeli (redovi se brišu i upisuju ponovo).
        IF OBJECT_ID(N'planiranje.bkp_OP042_OP_OsobljeLokomotiva', N'U') IS NULL
            RAISERROR(N'b0) Nema rezervne kopije bkp_OP042_OP_OsobljeLokomotiva.', 16, 1);
        EXEC sp_executesql N'SELECT @x = (SELECT COUNT(*) FROM planiranje.OP_OsobljeLokomotiva o WHERE NOT EXISTS (SELECT 1 FROM planiranje.bkp_OP042_OP_OsobljeLokomotiva b
                 WHERE b.DeSifra = o.DeSifra AND b.LokomotivaID = o.LokomotivaID))
              + ABS((SELECT COUNT(*) FROM planiranje.OP_OsobljeLokomotiva) - (SELECT COUNT(*) FROM planiranje.bkp_OP042_OP_OsobljeLokomotiva));',
             N'@x int OUTPUT', @x = @n OUTPUT;
        IF @n <> 0
            RAISERROR(N'b0) Rezervna kopija bkp_OP042_OP_OsobljeLokomotiva se razlikuje od tabele (%d) – ništa se ne menja.', 16, 1, @n);
        SELECT @n = COUNT(*) FROM planiranje.OP_OsobljeLokomotiva o LEFT JOIN planiranje.OP_Lokomotive l ON l.ID = o.LokomotivaID WHERE l.SerijaID IS NULL;
        IF @n > 0
        BEGIN
            SELECT N'b0) Lokomotiva bez serije' AS Greska, o.DeSifra, o.LokomotivaID, l.Broj
            FROM planiranje.OP_OsobljeLokomotiva o LEFT JOIN planiranje.OP_Lokomotive l ON l.ID = o.LokomotivaID WHERE l.SerijaID IS NULL;
            RAISERROR(N'b0) %d znanja upućuje na lokomotivu bez serije – ništa se ne menja.', 16, 1, @n);
        END

        INSERT #Ser (DeSifra, SerijaID, VaziDo, Napomena)
        SELECT o.DeSifra, l.SerijaID,
               CASE WHEN COUNT(*) <> COUNT(o.VaziDo) THEN NULL ELSE MAX(o.VaziDo) END,
               MIN(o.Napomena)
        FROM   planiranje.OP_OsobljeLokomotiva o JOIN planiranje.OP_Lokomotive l ON l.ID = o.LokomotivaID
        GROUP BY o.DeSifra, l.SerijaID;
        SELECT N'b0) lokomotiva -> serija' AS Korak, o.DeSifra, o.LokomotivaID, l.Broj, s.Oznaka AS Serija, o.VaziDo
        FROM planiranje.OP_OsobljeLokomotiva o JOIN planiranje.OP_Lokomotive l ON l.ID = o.LokomotivaID JOIN planiranje.OP_SerijeLokomotiva s ON s.ID = l.SerijaID
        ORDER BY o.DeSifra, o.LokomotivaID;

        SET @sql = N'ALTER TABLE planiranje.OP_OsobljeLokomotiva DROP CONSTRAINT ' + QUOTENAME(@fkLok) + N';';
        EXEC sp_executesql @sql;
        -- Brišu se samo redovi koji su u rezervnoj kopiji (provereno gore: to su svi redovi).
        EXEC sp_executesql N'DELETE o FROM planiranje.OP_OsobljeLokomotiva o
             WHERE EXISTS (SELECT 1 FROM planiranje.bkp_OP042_OP_OsobljeLokomotiva b WHERE b.DeSifra = o.DeSifra AND b.LokomotivaID = o.LokomotivaID);';
        INSERT planiranje.OP_OsobljeLokomotiva (DeSifra, LokomotivaID, VaziDo, Napomena)
        SELECT DeSifra, SerijaID, VaziDo, Napomena FROM #Ser;
        SET @pretvoreno = @@ROWCOUNT;
        PRINT N'b0) OP_OsobljeLokomotiva pretvorena u serije: ' + CAST(@pretvoreno AS nvarchar(10)) + N' redova (FK ' + @fkLok + N' uklonjen).';
    END
    ELSE PRINT N'b0) OP_OsobljeLokomotiva je već po seriji.';
    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE parent_object_id = OBJECT_ID(N'planiranje.OP_OsobljeLokomotiva')
                   AND referenced_object_id = OBJECT_ID(N'planiranje.OP_SerijeLokomotiva'))
    BEGIN
        ALTER TABLE planiranje.OP_OsobljeLokomotiva WITH CHECK ADD CONSTRAINT FK_OP_OsobljeLokomotiva_Serija
            FOREIGN KEY (LokomotivaID) REFERENCES planiranje.OP_SerijeLokomotiva(ID);
        PRINT N'b0) FK_OP_OsobljeLokomotiva_Serija -> OP_SerijeLokomotiva.';
    END

    -- Info: isto znanje u obe tabele, a različit rok (važi OP_OsobljeLokomotiva; ništa se ne menja)
    IF OBJECT_ID(N'planiranje.OP_OsobljeSerija', N'U') IS NOT NULL
        SELECT N'Info: različit VaziDo' AS Napomena, l.DeSifra, l.LokomotivaID AS SerijaID, l.VaziDo AS VaziDoOsobljeLokomotiva, s.VaziDo AS VaziDoOsobljeSerija
        FROM planiranje.OP_OsobljeLokomotiva l JOIN planiranje.OP_OsobljeSerija s ON s.DeSifra = l.DeSifra AND s.SerijaID = l.LokomotivaID
        WHERE ISNULL(l.VaziDo, '99991231') <> ISNULL(s.VaziDo, '99991231');

    -- b) Poznavanje serija: OP_OsobljeSerija -> OP_OsobljeLokomotiva
    SET @prenetoSerija = 0;
    IF OBJECT_ID(N'planiranje.OP_OsobljeSerija', N'U') IS NOT NULL
    BEGIN
        INSERT planiranje.OP_OsobljeLokomotiva (DeSifra, LokomotivaID, VaziDo, Napomena)
        SELECT s.DeSifra, s.SerijaID, s.VaziDo, s.Napomena
        FROM   planiranje.OP_OsobljeSerija s
        WHERE  NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljeLokomotiva l WHERE l.DeSifra = s.DeSifra AND l.LokomotivaID = s.SerijaID);
        SET @prenetoSerija = @@ROWCOUNT;
    END
    PRINT N'b) Preneto poznavanja serija iz OP_OsobljeSerija: ' + CAST(@prenetoSerija AS nvarchar(10)) + N'.';

    -- b1) Stari redovi bez Od/Do: cela pruga (prvo i poslednje mesto sa StanicaID po RB)
    -- Prikaz pre izmene: šta dobija koji red.
    SELECT N'b1) cela pruga' AS Korak, o.DeSifra, p.Sifra AS Pruga, o.OdStanicaID AS OdBilo, o.DoStanicaID AS DoBilo,
           (SELECT TOP 1 m.StanicaID FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = o.PrugaID AND m.StanicaID IS NOT NULL ORDER BY m.RB) AS OdNovo,
           (SELECT TOP 1 m.StanicaID FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = o.PrugaID AND m.StanicaID IS NOT NULL ORDER BY m.RB DESC) AS DoNovo
    FROM   planiranje.OP_OsobljePruga o JOIN planiranje.OP_Pruga p ON p.ID = o.PrugaID
    WHERE  o.OdStanicaID IS NULL OR o.DoStanicaID IS NULL
    ORDER BY o.DeSifra, p.Sifra;
    IF EXISTS (SELECT 1 FROM planiranje.OP_OsobljePruga o
               WHERE (o.OdStanicaID IS NULL OR o.DoStanicaID IS NULL)
                 AND NOT EXISTS (SELECT 1 FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = o.PrugaID AND m.StanicaID IS NOT NULL))
        RAISERROR(N'b1) Pruga bez ijednog mesta sa stanicom – red bez Od/Do se ne može dopuniti.', 16, 1);
    -- Oba kraja se upisuju zajedno: red kome fali samo jedan kraj dobija celu prugu (u podacima ga nema).
    UPDATE o
    SET    OdStanicaID = (SELECT TOP 1 m.StanicaID FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = o.PrugaID AND m.StanicaID IS NOT NULL ORDER BY m.RB),
           DoStanicaID = (SELECT TOP 1 m.StanicaID FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = o.PrugaID AND m.StanicaID IS NOT NULL ORDER BY m.RB DESC)
    FROM   planiranje.OP_OsobljePruga o
    WHERE  o.OdStanicaID IS NULL OR o.DoStanicaID IS NULL;
    SET @celaPruga = @@ROWCOUNT;
    PRINT N'b1) Redova bez Od/Do dopunjeno celom prugom: ' + CAST(@celaPruga AS nvarchar(10)) + N'.';

    -- c) FK Od/Do stanice dela pruge
    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_OP_OsobljePruga_OdStanica')
        ALTER TABLE planiranje.OP_OsobljePruga WITH CHECK ADD CONSTRAINT FK_OP_OsobljePruga_OdStanica FOREIGN KEY (OdStanicaID) REFERENCES planiranje.OP_Stanice(ID);
    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_OP_OsobljePruga_DoStanica')
        ALTER TABLE planiranje.OP_OsobljePruga WITH CHECK ADD CONSTRAINT FK_OP_OsobljePruga_DoStanica FOREIGN KEY (DoStanicaID) REFERENCES planiranje.OP_Stanice(ID);
    PRINT N'c) FK Od/Do stanice dela pruge.';

    -- d) Stanica na terenu samo uz Teren = 1
    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_OsobljePlan_TerenStanica')
        ALTER TABLE planiranje.OP_OsobljePlan WITH CHECK ADD CONSTRAINT CK_OP_OsobljePlan_TerenStanica CHECK (Teren = 1 OR TerenStanicaID IS NULL);
    PRINT N'd) CHECK Teren / TerenStanicaID.';

    -- e) Ponovna provera FK prema OP_OsobljePlan
    SET @sql = N'';
    SELECT @sql = @sql + N'ALTER TABLE ' + QUOTENAME(OBJECT_SCHEMA_NAME(parent_object_id)) + N'.' + QUOTENAME(OBJECT_NAME(parent_object_id))
                + N' WITH CHECK CHECK CONSTRAINT ' + QUOTENAME(name) + N'; '
    FROM   sys.foreign_keys
    WHERE  referenced_object_id = OBJECT_ID(N'planiranje.OP_OsobljePlan') AND is_not_trusted = 1 AND is_disabled = 0;
    IF LEN(@sql) > 0 EXEC sp_executesql @sql;
    PRINT N'e) FK prema OP_OsobljePlan ponovo provereni.';

    -- f) Pogled OP_vOsoblje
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
        RTRIM(d.DeSifStat) AS StatusDelavci
FROM    dbo.Delavci d
LEFT JOIN planiranje.OP_OsobljePlan p ON p.DeSifra = d.DeSifra;';
    EXEC sp_executesql @sql;
    PRINT N'f) Pogled OP_vOsoblje čita uloge iz OP_OsobljePlan.';

    -- g) Pogled OP_vOdsustvoPregled
    SET @sql = N'ALTER VIEW planiranje.OP_vOdsustvoPregled
AS
SELECT  v.DeSifra, s.Naziv AS Zaposleni, v.Od, v.Do,
        CAST(CASE v.Vrsta WHEN N''BOLOVANJE'' THEN N''Bolovanje'' WHEN N''GODISNJI'' THEN N''Godišnji odmor'' ELSE v.Vrsta END AS nvarchar(50)) AS Razlog,
        CAST(NULL AS nvarchar(100)) AS Odobrio, CAST(v.Napomena AS nvarchar(300)) AS Napomena, v.Izvor,
        s.Masinovodja, s.PregledacKola, s.Vozovodja, s.Manevrista, s.PomocnikMasinovodje, s.MasinovodjaManevre
FROM    planiranje.OP_vOdsustvo v
JOIN    planiranje.OP_vOsoblje s ON s.DeSifra = v.DeSifra
WHERE   v.Izvor <> N''PLANIRANJE''
UNION ALL
SELECT  o.DeSifra, s.Naziv, o.Od, o.Do,
        CAST(ISNULL(r.Naziv, o.Vrsta) AS nvarchar(50)),
        CAST(a.Naziv AS nvarchar(100)), o.Napomena, N''PLANIRANJE'',
        s.Masinovodja, s.PregledacKola, s.Vozovodja, s.Manevrista, s.PomocnikMasinovodje, s.MasinovodjaManevre
FROM    planiranje.OP_Odsustvo o
JOIN    planiranje.OP_vOsoblje s ON s.DeSifra = o.DeSifra
LEFT JOIN planiranje.OP_RazlogOdsustva r ON r.ID = o.RazlogID
LEFT JOIN planiranje.OP_vOsoblje a ON a.DeSifra = o.OdobrioDeSifra;';
    EXEC sp_executesql @sql;
    PRINT N'g) Pogled OP_vOdsustvoPregled dobio nove uloge.';

    /* ---------- Provere ---------- */
    SELECT @n = COUNT(*) FROM planiranje.OP_OsobljePlan WHERE UPlaniranju <> Aktivan;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: UPlaniranju <> Aktivan u ' + CAST(@n AS nvarchar(10)) + N' redova.'; END

    IF OBJECT_ID(N'planiranje.OP_OsobljeSerija', N'U') IS NOT NULL
    BEGIN
        SELECT @n = COUNT(*) FROM planiranje.OP_OsobljeSerija s
        WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljeLokomotiva l WHERE l.DeSifra = s.DeSifra AND l.LokomotivaID = s.SerijaID);
        IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: ' + CAST(@n AS nvarchar(10)) + N' znanja iz OP_OsobljeSerija nije preneto.'; END
    END

    SELECT @n = COUNT(*) FROM planiranje.OP_OsobljeLokomotiva l
    WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_SerijeLokomotiva s WHERE s.ID = l.LokomotivaID);
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: ' + CAST(@n AS nvarchar(10)) + N' znanja upućuje na nepostojeću seriju.'; END

    SELECT @n = COUNT(*) FROM sys.foreign_keys WHERE parent_object_id = OBJECT_ID(N'planiranje.OP_OsobljeLokomotiva')
           AND referenced_object_id = OBJECT_ID(N'planiranje.OP_Lokomotive');
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_OsobljeLokomotiva i dalje ima FK prema OP_Lokomotive.'; END
    SELECT @n = COUNT(*) FROM sys.foreign_keys WHERE parent_object_id = OBJECT_ID(N'planiranje.OP_OsobljeLokomotiva')
           AND referenced_object_id = OBJECT_ID(N'planiranje.OP_SerijeLokomotiva') AND is_not_trusted = 0;
    IF @n <> 1 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: FK OP_OsobljeLokomotiva -> OP_SerijeLokomotiva nedostaje ili nije proveren.'; END

    -- Svako znanje iz rezervne kopije (po lokomotivi) postoji kao znanje serije te lokomotive.
    IF @fkLok IS NOT NULL
    BEGIN
        EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.bkp_OP042_OP_OsobljeLokomotiva b JOIN planiranje.OP_Lokomotive k ON k.ID = b.LokomotivaID
             WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljeLokomotiva l WHERE l.DeSifra = b.DeSifra AND l.LokomotivaID = k.SerijaID);',
             N'@x int OUTPUT', @x = @n OUTPUT;
        IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: ' + CAST(@n AS nvarchar(10)) + N' znanja po lokomotivi nema kao znanje serije.'; END
    END

    SELECT @n = COUNT(*) FROM sys.foreign_keys WHERE referenced_object_id = OBJECT_ID(N'planiranje.OP_OsobljePlan') AND is_not_trusted = 1;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: ' + CAST(@n AS nvarchar(10)) + N' FK prema OP_OsobljePlan i dalje nije proveren.'; END

    -- Pogled mora dati iste uloge i Aktivan kao tabela. Nove kolone pogleda se čitaju dinamički (batch se prevodi pre ALTER VIEW).
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_OsobljePlan p JOIN planiranje.OP_vOsoblje v ON v.DeSifra = p.DeSifra
    WHERE v.Masinovodja <> p.Masinovodja OR v.PregledacKola <> p.PregledacKola OR v.Vozovodja <> p.Vozovodja OR v.Manevrista <> p.Manevrista
       OR v.PomocnikMasinovodje <> p.PomocnikMasinovodje OR v.MasinovodjaManevre <> p.MasinovodjaManevre OR v.Aktivan <> p.Aktivan;', N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: pogled OP_vOsoblje se ne slaže sa OP_OsobljePlan u ' + CAST(@n AS nvarchar(10)) + N' redova.'; END

    SELECT @n = COUNT(*) FROM planiranje.OP_OsobljePlan p WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_vOsoblje v WHERE v.DeSifra = p.DeSifra);
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: ' + CAST(@n AS nvarchar(10)) + N' radnika iz OP_OsobljePlan nema u dbo.Delavci.'; END

    -- b1: nijedan red OP_OsobljePruga bez Od/Do; dopunjeni redovi su tačno oni iz rezervne kopije.
    SELECT @n = COUNT(*) FROM planiranje.OP_OsobljePruga WHERE OdStanicaID IS NULL OR DoStanicaID IS NULL;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: ' + CAST(@n AS nvarchar(10)) + N' redova OP_OsobljePruga i dalje bez Od/Do.'; END
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.bkp_OP042_OP_OsobljePruga b
    WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePruga o WHERE o.DeSifra = b.DeSifra AND o.PrugaID = b.PrugaID);', N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: ' + CAST(@n AS nvarchar(10)) + N' redova iz bkp_OP042_OP_OsobljePruga nema u tabeli.'; END

    -- Stanje posle
    SELECT N'POSLE' AS Stanje,
           (SELECT COUNT(*) FROM planiranje.OP_OsobljePlan) AS OsobljePlan,
           (SELECT COUNT(*) FROM planiranje.OP_OsobljePlan WHERE Aktivan = 1) AS Aktivnih,
           (SELECT COUNT(*) FROM planiranje.OP_OsobljePlan WHERE UPlaniranju = 1) AS UPlaniranju1,
           (SELECT COUNT(*) FROM planiranje.OP_OsobljePlan WHERE UPlaniranju <> Aktivan) AS UPlaniranjuRazlicito,
           (SELECT COUNT(*) FROM planiranje.OP_OsobljeLokomotiva) AS ZnanjaSerija,
           @pretvoreno AS PretvorenoULokSerija, @prenetoSerija AS PrenetoIzOsobljeSerija, @celaPruga AS CelaPrugaDopunjeno,
           (SELECT COUNT(*) FROM planiranje.OP_OsobljePruga WHERE OdStanicaID IS NULL OR DoStanicaID IS NULL) AS PrugaBezOdDo,
           (SELECT COUNT(*) FROM sys.foreign_keys WHERE referenced_object_id = OBJECT_ID(N'planiranje.OP_OsobljePlan') AND is_not_trusted = 1) AS FkNeprovereno,
           (SELECT COUNT(*) FROM planiranje.OP_vOsoblje WHERE Aktivan = 1) AS AktivnihUPogledu;

    -- Za izveštaj: Od = Do (ostaju kako jesu, odluka 3.12.) i aktivni u planu sa statusom P u Delavci (ne menjaju se).
    SELECT N'Od = Do' AS Napomena, o.DeSifra, v.Naziv, o.PrugaID, s.Naziv AS Stanica
    FROM   planiranje.OP_OsobljePruga o JOIN planiranje.OP_vOsoblje v ON v.DeSifra = o.DeSifra LEFT JOIN planiranje.OP_Stanice s ON s.ID = o.OdStanicaID
    WHERE  o.OdStanicaID = o.DoStanicaID;
    EXEC sp_executesql N'SELECT N''Aktivan u planu, status P u Delavci'' AS Napomena, v.DeSifra, v.Naziv, v.StatusDelavci
    FROM   planiranje.OP_vOsoblje v WHERE v.Aktivan = 1 AND v.StatusDelavci = N''P'' ORDER BY v.Naziv;';

    IF @greske > 0
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROVERA PALA (' + CAST(@greske AS nvarchar(10)) + N' grešaka) – ROLLBACK. Ništa nije upisano.';
    END
    ELSE IF @Potvrdi = 1
    BEGIN
        COMMIT TRANSACTION;
        PRINT N'COMMIT – OP_042 upisana.';
    END
    ELSE
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROBA – ROLLBACK (provera prošla). Za upis postaviti @Potvrdi = 1.';
    END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    DECLARE @poruka nvarchar(2048);
    SET @poruka = N'OP_042 prekinuta, ROLLBACK: ' + ERROR_MESSAGE();
    RAISERROR(@poruka, 16, 1);
END CATCH
GO
SET NOEXEC OFF;
GO

/* Poništavanje (ručno, po potrebi; podaci se vraćaju iz bkp_OP042_*):

-- FK Od/Do stanica NE uklanjati: napravila ih je OP_046 (obnova), ne ova skripta.
ALTER TABLE planiranje.OP_OsobljePlan  DROP CONSTRAINT CK_OP_OsobljePlan_TerenStanica;
-- OP_OsobljeLokomotiva nazad po lokomotivi (samo ako je b0 radio):
ALTER TABLE planiranje.OP_OsobljeLokomotiva DROP CONSTRAINT FK_OP_OsobljeLokomotiva_Serija;
DELETE l FROM planiranje.OP_OsobljeLokomotiva l WHERE l.DeSifra IS NOT NULL;
INSERT planiranje.OP_OsobljeLokomotiva (DeSifra, LokomotivaID, VaziDo, Napomena)
SELECT DeSifra, LokomotivaID, VaziDo, Napomena FROM planiranje.bkp_OP042_OP_OsobljeLokomotiva;
ALTER TABLE planiranje.OP_OsobljeLokomotiva WITH CHECK ADD CONSTRAINT FK_OP_OsobljeLokomotiva_Lok FOREIGN KEY (LokomotivaID) REFERENCES planiranje.OP_Lokomotive(ID);
UPDATE p SET UPlaniranju = b.UPlaniranju FROM planiranje.OP_OsobljePlan p JOIN planiranje.bkp_OP042_OP_OsobljePlan b ON b.DeSifra = p.DeSifra;
-- b1: Od/Do nazad na NULL za redove iz rezervne kopije:
UPDATE o SET OdStanicaID = b.OdStanicaID, DoStanicaID = b.DoStanicaID
FROM planiranje.OP_OsobljePruga o JOIN planiranje.bkp_OP042_OP_OsobljePruga b ON b.DeSifra = o.DeSifra AND b.PrugaID = o.PrugaID;
-- Pogledi: prethodne definicije su u OP_007 (OP_vOdsustvoPregled) i OP_001 + OP_027 (OP_vOsoblje).
*/
