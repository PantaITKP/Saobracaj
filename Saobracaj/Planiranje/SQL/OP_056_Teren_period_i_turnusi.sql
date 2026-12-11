/* =====================================================================
   OP_056_Teren_period_i_turnusi.sql
   Odsečci turnusa i prikaz tekućeg turnusa i terena u OP_vOsoblje
   (zahtev „Nove izmene – Osoblje (tab Osobe) i Turnusi“, 07.12.2026).

   Odluke korisnika (07.12.):
   - Teren po periodu ostaje u planiranje.OP_OsobljeStanica (Vrsta TEREN, OP_053).
     Kolone TerenOd/TerenDo u OP_OsobljePlan se NE dodaju.
   - Turnus: odsečci (D dnevna, N noćna, O odmor između smena, S slobodan, u
     satima) vezani za postojeći OP_Turnus. Dodela radniku ostaje u
     OP_OsobljeTurnus (Od = početak turnusa). Turnus bez odsečaka radi kao do
     sada (Obrazac dana / Dana rada i odmora).

   Šta radi:
   1. OP_Turnus: kolone Opis nvarchar(500), Izmenio nvarchar(50), DatumIzmene
      datetime (NULL). Naziv i Pocetak (početak ciklusa) već postoje.
   2. Nova tabela planiranje.OP_TurnusKorak (odsečci): TurnusID, RB, Tip
      (D/N/O/S), TrajanjeH > 0; UNIQUE (TurnusID, RB).
   3. Početni turnusi T1 i T2 sa odsečcima (samo ako turnusa sa tim nazivom nema):
      - T1 „12 dan / 12 noć / 24 slobodno“, 07:00: D 12, N 12, S 24 (48 h).
        Obrazac dana ne može da ga opiše (dve smene počinju istog dana), pa je
        Obrazac NULL – generator smena ga još ne zna (vidi izveštaj).
      - T2 „12 dan / 12 dan / 24 slobodno“, 07:00: D 12, O 12, D 12, S 36 (72 h);
        Obrazac dana D,D,-. Trajanje slobodnog (36 h) čeka potvrdu (Stefan).
   4. Pogled OP_vOsoblje dobija na kraju kolone TurnusID, TurnusNaziv,
      TurnusPocetak (tekuća ili sledeća dodela turnusa) i TerenOd, TerenDo
      (zapis TEREN iz OP_OsobljeStanica koji važi danas). Postojeće kolone
      ostaju iste: pogled se menja samo ako ima tačno očekivane kolone
      (definicija iz OP_042); inače se ne menja i to se ispiše.

   Pravila: SQL Server 2008 R2 (nivo kompatibilnosti 80: bez APPLY, THROW,
   IIF, CONCAT, FORMAT). Samo CREATE TABLE / ALTER TABLE ADD; nema DROP ni
   brisanja podataka. Nove kolone i tabela se koriste kroz dinamički SQL u
   istoj transakciji. Može da se pokrene više puta.

   Pokretanje (korisnik, posle OP_055):
     @Commit = 0  proba: sve se izvrši i proveri, pa ROLLBACK (podrazumevano)
     @Commit = 1  COMMIT, samo ako su sve provere prošle
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ARITHABORT ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

DECLARE @Commit bit;
SET @Commit = 0;          -- 0 = proba (ROLLBACK), 1 = COMMIT

DECLARE @sql nvarchar(max), @n int, @greske int, @pogled bit, @ocekivano nvarchar(max), @kolone nvarchar(max);
SET @greske = 0;
SET @pogled = 0;

/* ---------- Preduslovi (OP_001, OP_053) ---------- */
IF OBJECT_ID(N'planiranje.OP_Turnus', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_OsobljeTurnus', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_OsobljeStanica', N'U') IS NULL
   OR COL_LENGTH(N'planiranje.OP_Turnus', N'Obrazac') IS NULL
   OR OBJECT_ID(N'planiranje.OP_vOsoblje', N'V') IS NULL
BEGIN
    RAISERROR(N'OP_056: nedostaje OP_Turnus.Obrazac ili OP_OsobljeStanica – prvo pokrenuti OP_053. Ništa nije menjano.', 16, 1);
    RETURN;
END

-- Stanje pre
SELECT N'PRE' AS Stanje,
       (SELECT COUNT(*) FROM planiranje.OP_Turnus) AS Turnusa,
       CAST(CASE WHEN OBJECT_ID(N'planiranje.OP_TurnusKorak', N'U') IS NULL THEN 0 ELSE 1 END AS bit) AS ImaOdsecke,
       CAST(CASE WHEN COL_LENGTH(N'planiranje.OP_Turnus', N'Opis') IS NULL THEN 0 ELSE 1 END AS bit) AS ImaOpis,
       CAST(CASE WHEN COL_LENGTH(N'planiranje.OP_vOsoblje', N'TurnusID') IS NULL THEN 0 ELSE 1 END AS bit) AS PogledImaTurnus;

BEGIN TRY
    BEGIN TRANSACTION;

    /* 1. Kolone OP_Turnus */
    IF COL_LENGTH(N'planiranje.OP_Turnus', N'Opis') IS NULL
    BEGIN
        ALTER TABLE planiranje.OP_Turnus ADD Opis nvarchar(500) NULL;
        PRINT N'1. OP_Turnus.Opis dodat.';
    END
    IF COL_LENGTH(N'planiranje.OP_Turnus', N'Izmenio') IS NULL
    BEGIN
        ALTER TABLE planiranje.OP_Turnus ADD Izmenio nvarchar(50) NULL;
        PRINT N'1. OP_Turnus.Izmenio dodat.';
    END
    IF COL_LENGTH(N'planiranje.OP_Turnus', N'DatumIzmene') IS NULL
    BEGIN
        ALTER TABLE planiranje.OP_Turnus ADD DatumIzmene datetime NULL;
        PRINT N'1. OP_Turnus.DatumIzmene dodat.';
    END

    /* 2. Odsečci turnusa */
    IF OBJECT_ID(N'planiranje.OP_TurnusKorak', N'U') IS NULL
    BEGIN
        CREATE TABLE planiranje.OP_TurnusKorak
        (
            ID          int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TurnusKorak PRIMARY KEY,
            TurnusID    int           NOT NULL CONSTRAINT FK_OP_TurnusKorak_Turnus REFERENCES planiranje.OP_Turnus(ID),
            RB          int           NOT NULL,
            Tip         char(1)       NOT NULL CONSTRAINT CK_OP_TurnusKorak_Tip CHECK (Tip IN ('D', 'N', 'O', 'S')),
            TrajanjeH   decimal(5,2)  NOT NULL CONSTRAINT CK_OP_TurnusKorak_Trajanje CHECK (TrajanjeH > 0),
            CONSTRAINT UX_OP_TurnusKorak_RB UNIQUE (TurnusID, RB)
        );
        PRINT N'2. Tabela OP_TurnusKorak napravljena.';
    END

    /* 3. Početni turnusi T1 i T2 (samo ako ih nema) */
    SET @sql = N'
    IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Turnus WHERE Naziv = N''T1 – 12 dan / 12 noć / 24 slobodno'')
    BEGIN
        INSERT planiranje.OP_Turnus (Naziv, Pocetak, TrajanjeMin, DanaRada, DanaOdmora, Nocna, Aktivan, Obrazac, Opis, Izmenio, DatumIzmene)
        VALUES (N''T1 – 12 dan / 12 noć / 24 slobodno'', ''07:00'', 720, 1, 1, 0, 1, NULL,
                N''Dnevna 07–19, odmah noćna 19–07, pa 24 h slobodno; ciklus 48 h. Obrazac dana ne može da opiše dve smene istog dana, pa ga generator smena još ne prati.'',
                N''OP_056'', GETDATE());
        PRINT N''3. Turnus T1 dodat.'';
    END
    IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Turnus WHERE Naziv = N''T2 – 12 dan / 12 dan / 24 slobodno'')
    BEGIN
        INSERT planiranje.OP_Turnus (Naziv, Pocetak, TrajanjeMin, DanaRada, DanaOdmora, Nocna, Aktivan, Obrazac, Opis, Izmenio, DatumIzmene)
        VALUES (N''T2 – 12 dan / 12 dan / 24 slobodno'', ''07:00'', 720, 2, 1, 0, 1, N''D,D,-'',
                N''Dnevna 07–19, odmor 12 h, dnevna 07–19, pa slobodno do jutra trećeg dana u 07:00; ciklus 72 h. Trajanje slobodnog (36 h) čeka potvrdu – proverava Stefan.'',
                N''OP_056'', GETDATE());
        PRINT N''3. Turnus T2 dodat.'';
    END

    DECLARE @t1 int, @t2 int;
    SELECT @t1 = ID FROM planiranje.OP_Turnus WHERE Naziv = N''T1 – 12 dan / 12 noć / 24 slobodno'';
    SELECT @t2 = ID FROM planiranje.OP_Turnus WHERE Naziv = N''T2 – 12 dan / 12 dan / 24 slobodno'';
    IF @t1 IS NOT NULL AND NOT EXISTS (SELECT 1 FROM planiranje.OP_TurnusKorak WHERE TurnusID = @t1)
    BEGIN
        INSERT planiranje.OP_TurnusKorak (TurnusID, RB, Tip, TrajanjeH) VALUES (@t1, 1, ''D'', 12);
        INSERT planiranje.OP_TurnusKorak (TurnusID, RB, Tip, TrajanjeH) VALUES (@t1, 2, ''N'', 12);
        INSERT planiranje.OP_TurnusKorak (TurnusID, RB, Tip, TrajanjeH) VALUES (@t1, 3, ''S'', 24);
        PRINT N''3. Odsečci T1: D 12, N 12, S 24.'';
    END
    IF @t2 IS NOT NULL AND NOT EXISTS (SELECT 1 FROM planiranje.OP_TurnusKorak WHERE TurnusID = @t2)
    BEGIN
        INSERT planiranje.OP_TurnusKorak (TurnusID, RB, Tip, TrajanjeH) VALUES (@t2, 1, ''D'', 12);
        INSERT planiranje.OP_TurnusKorak (TurnusID, RB, Tip, TrajanjeH) VALUES (@t2, 2, ''O'', 12);
        INSERT planiranje.OP_TurnusKorak (TurnusID, RB, Tip, TrajanjeH) VALUES (@t2, 3, ''D'', 12);
        INSERT planiranje.OP_TurnusKorak (TurnusID, RB, Tip, TrajanjeH) VALUES (@t2, 4, ''S'', 36);
        PRINT N''3. Odsečci T2: D 12, O 12, D 12, S 36.'';
    END';
    EXEC sp_executesql @sql;

    /* 4. Pogled OP_vOsoblje: nove kolone na kraju, samo ako su postojeće kolone tačno kao u OP_042 */
    SET @ocekivano = N'DeSifra,Ime,Prezime,Naziv,Telefon,Email,Masinovodja,PregledacKola,Vozovodja,Manevrista,Aktivan,MaticnaStanicaID,UPlaniranju,Napomena,'
                   + N'MasinovodjaManevra,MasinovodjaManevre,PomocnikMasinovodje,Teren,TerenStanicaID,Auto,SamoDomicilna,Lekarski,PeriodicniIspit,Skolovanje,UPlanu,StatusDelavci';
    SET @kolone = N'';
    SELECT @kolone = @kolone + CASE WHEN @kolone = N'' THEN N'' ELSE N',' END + c.name
    FROM sys.columns c WHERE c.object_id = OBJECT_ID(N'planiranje.OP_vOsoblje') ORDER BY c.column_id;

    IF @kolone = @ocekivano + N',TurnusID,TurnusNaziv,TurnusPocetak,TerenOd,TerenDo'
        PRINT N'4. Pogled OP_vOsoblje već ima kolone turnusa i terena (nije menjan).';
    ELSE IF @kolone <> @ocekivano
        PRINT N'4. UPOZORENJE: pogled OP_vOsoblje nema očekivane kolone iz OP_042, pa NIJE menjan (program ga za turnus i teren ne koristi). Kolone: ' + @kolone;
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
        ot.TurnusID,
        t.Naziv AS TurnusNaziv,
        ot.[Od] AS TurnusPocetak,
        os.[Od] AS TerenOd,
        os.[Do] AS TerenDo
FROM    dbo.Delavci d
LEFT JOIN planiranje.OP_OsobljePlan p ON p.DeSifra = d.DeSifra
-- Tekuća dodela turnusa (ili sledeća, ako tekuće nema): najraniji nezavršen zapis.
LEFT JOIN planiranje.OP_OsobljeTurnus ot ON ot.ID =
        (SELECT TOP 1 x.ID FROM planiranje.OP_OsobljeTurnus x
         WHERE x.DeSifra = d.DeSifra AND (x.[Do] IS NULL OR x.[Do] >= CAST(GETDATE() AS date))
         ORDER BY x.[Od], x.ID)
LEFT JOIN planiranje.OP_Turnus t ON t.ID = ot.TurnusID
-- Zapis TEREN koji važi danas.
LEFT JOIN planiranje.OP_OsobljeStanica os ON os.ID =
        (SELECT TOP 1 y.ID FROM planiranje.OP_OsobljeStanica y
         WHERE y.DeSifra = d.DeSifra AND y.Vrsta = N''TEREN''
           AND y.[Od] <= CAST(GETDATE() AS date) AND (y.[Do] IS NULL OR y.[Do] >= CAST(GETDATE() AS date))
         ORDER BY y.[Od] DESC, y.ID DESC);';
        EXEC sp_executesql @sql;
        SET @pogled = 1;
        PRINT N'4. Pogled OP_vOsoblje: dodate kolone TurnusID, TurnusNaziv, TurnusPocetak, TerenOd, TerenDo.';
    END

    /* ---------- Provere ---------- */
    IF OBJECT_ID(N'planiranje.OP_TurnusKorak', N'U') IS NULL
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: tabela OP_TurnusKorak ne postoji.'; END
    IF COL_LENGTH(N'planiranje.OP_Turnus', N'Opis') IS NULL
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: kolona OP_Turnus.Opis ne postoji.'; END
    IF OBJECT_ID(N'planiranje.CK_OP_TurnusKorak_Tip', N'C') IS NULL OR OBJECT_ID(N'planiranje.CK_OP_TurnusKorak_Trajanje', N'C') IS NULL
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: nedostaje CHECK na OP_TurnusKorak.'; END

    SET @sql = N'SELECT @x = COUNT(*) FROM planiranje.OP_TurnusKorak k JOIN planiranje.OP_Turnus t ON t.ID = k.TurnusID
                 WHERE t.Naziv IN (N''T1 – 12 dan / 12 noć / 24 slobodno'', N''T2 – 12 dan / 12 dan / 24 slobodno'')';
    EXEC sp_executesql @sql, N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n < 7
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: T1 i T2 imaju ' + CAST(@n AS nvarchar(10)) + N' odsečaka (očekivano bar 7).'; END

    -- Ciklus T1 = 48 h, T2 = 72 h (ako su odsečci iz ove skripte).
    SET @sql = N'SELECT @x = COUNT(*) FROM (SELECT t.Naziv, SUM(k.TrajanjeH) AS Ciklus FROM planiranje.OP_TurnusKorak k JOIN planiranje.OP_Turnus t ON t.ID = k.TurnusID
                 WHERE t.Naziv IN (N''T1 – 12 dan / 12 noć / 24 slobodno'', N''T2 – 12 dan / 12 dan / 24 slobodno'') GROUP BY t.Naziv) z
                 WHERE NOT ((z.Naziv LIKE N''T1%'' AND z.Ciklus = 48) OR (z.Naziv LIKE N''T2%'' AND z.Ciklus = 72))';
    EXEC sp_executesql @sql, N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 PRINT N'NAPOMENA: ciklus T1 ili T2 nije 48 / 72 h (odsečci su ranije menjani na formi – nije greška).';

    IF @pogled = 1
    BEGIN
        SET @sql = N'SELECT @x = COUNT(*) FROM planiranje.OP_vOsoblje v JOIN planiranje.OP_OsobljePlan p ON p.DeSifra = v.DeSifra
                     WHERE v.Aktivan <> p.Aktivan OR ISNULL(v.MaticnaStanicaID, -1) <> ISNULL(p.MaticnaStanicaID, -1)';
        EXEC sp_executesql @sql, N'@x int OUTPUT', @x = @n OUTPUT;
        IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: pogled OP_vOsoblje se posle izmene ne slaže sa OP_OsobljePlan (' + CAST(@n AS nvarchar(10)) + N' redova).'; END
        SET @sql = N'SELECT @x = COUNT(*) - COUNT(DISTINCT DeSifra) FROM planiranje.OP_vOsoblje';
        EXEC sp_executesql @sql, N'@x int OUTPUT', @x = @n OUTPUT;
        IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: pogled OP_vOsoblje ima duple radnike posle izmene.'; END
    END

    -- Stanje posle
    SET @sql = N'SELECT N''POSLE'' AS Stanje, t.ID, t.Naziv, CONVERT(varchar(5), t.Pocetak, 108) AS Pocetak, t.Obrazac,
                        (SELECT COUNT(*) FROM planiranje.OP_TurnusKorak k WHERE k.TurnusID = t.ID) AS Odsecaka,
                        (SELECT SUM(k.TrajanjeH) FROM planiranje.OP_TurnusKorak k WHERE k.TurnusID = t.ID) AS CiklusH, t.Aktivan
                 FROM planiranje.OP_Turnus t ORDER BY t.Naziv';
    EXEC sp_executesql @sql;

    IF @greske > 0
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROVERA PALA (' + CAST(@greske AS nvarchar(10)) + N' grešaka) – ROLLBACK. Ništa nije upisano.';
    END
    ELSE IF @Commit = 1
    BEGIN
        COMMIT TRANSACTION;
        PRINT N'COMMIT – OP_056 upisana.';
    END
    ELSE
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROBA – ROLLBACK (provera prošla). Za upis postaviti @Commit = 1.';
    END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    DECLARE @poruka nvarchar(2048);
    SET @poruka = N'OP_056 prekinuta, ROLLBACK: ' + ERROR_MESSAGE();
    RAISERROR(@poruka, 16, 1);
END CATCH
GO
