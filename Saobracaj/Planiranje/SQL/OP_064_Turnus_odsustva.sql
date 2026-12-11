/* =====================================================================
   OP_064_Turnus_odsustva.sql
   Turnusi – odsustva zaposlenih u generisanju i izmeni plana (KP-26-12-10-Turnusi odsustva).

   Izvor odsustava ostaje postojeći (nema nove tabele odsustava):
     - planiranje.OP_Odsustvo (ručni unos iz planiranja; do sada 0 redova),
     - dbo.Bolovanje i dbo.DopustStavke / dbo.Dopust (kadrovska evidencija; samo čitanje).
   1. OP_Odsustvo: nove kolone OdVreme / DoVreme time NULL (samo lekarski pregled, jedan dan), Izmenio, DatumIzmene;
      vrsta LEKARSKI (CHECK proširen); CHECK vremena; razlog „Lekarski pregled“ u OP_RazlogOdsustva.
   2. planiranje.OP_OdsustvoIstorija – kopija reda pri unosu, izmeni i brisanju (brisanje odsustva je unos korisnika).
   3. OP_TurnusPlanDan.Odsustvo char(2) NULL (GO, SD, LP, BO, OS, IL = istekao lekarski, IP = istekao periodični):
      dan plana u kome radnik ne radi; pozicija u ciklusu (StavkaRB, Tip) ostaje kakva bi bila. Isto u OP_TurnusPlanDanIstorija.
   4. Pogled planiranje.OP_vOdsustvoPlan – sva odsustva sa kodom (GO/SD/LP/BO/OS); godišnji bez statusa 1 (zahtevano)
      i 5 (odbijeno); redovi bez datuma ili sa Do < Od iz dbo se preskaču.
   5. Funkcije OP_fOdsustvoKod, OP_fOdsustvoTekst, OP_fSmenaOdsustvoTekst; pogled OP_vOsoblje: SmenaDanas / SmenaSutra
      prikazuju odsustvo („Godišnji“, „Lekarski 09–11“ …), nova kolona OdsustvoDanas (kod ili NULL).
   Postojeći plan (OP_TurnusPlanDan, OP_Smena) i ostali podaci se NE menjaju (broj redova i kontrolni zbir pre i posle).

   Pravila: SQL Server 2008 R2, nivo kompatibilnosti 80 (bez APPLY, THROW, IIF, CONCAT, FORMAT).
   Bez DROP TABLE i bez brisanja podataka (CHECK vrste se zamenjuje proširenim). Može da se pokrene više puta.

   Pokretanje (@Commit je red „INSERT #Cfg VALUES (0); -- POTVRDI“ ispod):
     0 = proba: sve se izvrši i proveri, pa ROLLBACK (podrazumevano)
     1 = COMMIT, samo ako su sve provere prošle
   Iz PowerShell-a: Pokreni-OpSql.ps1 -Fajl OP_064_Turnus_odsustva.sql [-Potvrdi]
   (izlaz u OP_064_Turnus_odsustva.proba.log / .log). Posle: OP_004_Provera.sql (provere 40–45).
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

DECLARE @n int, @m int, @x int, @greske int, @poruka nvarchar(2048), @sql nvarchar(max), @kolone nvarchar(max), @ocekivano062 nvarchar(max), @ocekivano064 nvarchar(max);
SET @greske = 0;

PRINT N'=== OP_064 | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';

/* ---------- Preduslovi: OP_007 (odsustva), OP_062 (plan), OP_063 (izmene) ---------- */
IF OBJECT_ID(N'planiranje.OP_Odsustvo', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_RazlogOdsustva', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TurnusPlanDanIstorija', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TurnusPomakPromena', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_fSmenaTekst', N'FN') IS NULL
   OR OBJECT_ID(N'planiranje.OP_vOsoblje', N'V') IS NULL
BEGIN
    RAISERROR(N'OP_064: nedostaju OP_Odsustvo / OP_RazlogOdsustva (OP_007), plan turnusa (OP_062) ili izmene plana (OP_063). Ništa nije menjano.', 16, 1);
    RETURN;
END

/* ---------- Stanje pre (podaci se ne smeju promeniti) ---------- */
CREATE TABLE #Broj (Faza nvarchar(10) COLLATE DATABASE_DEFAULT NOT NULL, Tabela nvarchar(100) COLLATE DATABASE_DEFAULT NOT NULL, Redova int NULL, Kontrola int NULL);
INSERT #Broj SELECT N'PRE', N'OP_TurnusPlanDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Napomena, MaticnaStanicaID)) FROM planiranje.OP_TurnusPlanDan;
INSERT #Broj SELECT N'PRE', N'OP_TurnusPlanDanIstorija', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, PlanDanID, Radnja, Promenio, Uloga)) FROM planiranje.OP_TurnusPlanDanIstorija;
INSERT #Broj SELECT N'PRE', N'OP_Smena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, PlanDanID)) FROM planiranje.OP_Smena;
INSERT #Broj SELECT N'PRE', N'OP_OsobljePlan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, TurnusID, TurnusPomak, MaticnaStanicaID, Aktivan, Lekarski, PeriodicniIspit)) FROM planiranje.OP_OsobljePlan;
INSERT #Broj SELECT N'PRE', N'OP_TurnusPomakPromena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, OdDatuma, TurnusID, Pomak)) FROM planiranje.OP_TurnusPomakPromena;
INSERT #Broj SELECT N'PRE', N'OP_Odsustvo', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Vrsta, [Od], [Do], Napomena, RazlogID)) FROM planiranje.OP_Odsustvo;
INSERT #Broj SELECT N'PRE', N'OP_RazlogOdsustva (postojeći)', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Vrsta, RB, Aktivan)) FROM planiranje.OP_RazlogOdsustva WHERE Vrsta <> N'LEKARSKI';
SELECT Faza, Tabela, Redova, Kontrola FROM #Broj;

BEGIN TRY
    BEGIN TRANSACTION;

    /* ================= 1. OP_Odsustvo: vreme (lekarski), izmenio, vrsta LEKARSKI ================= */
    IF COL_LENGTH(N'planiranje.OP_Odsustvo', N'OdVreme') IS NULL
    BEGIN EXEC (N'ALTER TABLE planiranje.OP_Odsustvo ADD OdVreme time(0) NULL;'); PRINT N'1. OP_Odsustvo.OdVreme dodata.'; END
    IF COL_LENGTH(N'planiranje.OP_Odsustvo', N'DoVreme') IS NULL
    BEGIN EXEC (N'ALTER TABLE planiranje.OP_Odsustvo ADD DoVreme time(0) NULL;'); PRINT N'1. OP_Odsustvo.DoVreme dodata.'; END
    IF COL_LENGTH(N'planiranje.OP_Odsustvo', N'Izmenio') IS NULL
    BEGIN EXEC (N'ALTER TABLE planiranje.OP_Odsustvo ADD Izmenio nvarchar(100) NULL;'); PRINT N'1. OP_Odsustvo.Izmenio dodata.'; END
    IF COL_LENGTH(N'planiranje.OP_Odsustvo', N'DatumIzmene') IS NULL
    BEGIN EXEC (N'ALTER TABLE planiranje.OP_Odsustvo ADD DatumIzmene datetime NULL CONSTRAINT DF_OP_Odsustvo_DatumIzmene DEFAULT (GETDATE());'); PRINT N'1. OP_Odsustvo.DatumIzmene dodata.'; END

    -- CHECK vrste: zamena proširenim (GODISNJI, BOLOVANJE, SLOBODAN, LEKARSKI, OSTALO) samo ako LEKARSKI još nije dozvoljen.
    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_Odsustvo_Vrsta' AND parent_object_id = OBJECT_ID(N'planiranje.OP_Odsustvo') AND definition LIKE N'%LEKARSKI%')
    BEGIN
        IF OBJECT_ID(N'planiranje.CK_OP_Odsustvo_Vrsta', N'C') IS NOT NULL EXEC (N'ALTER TABLE planiranje.OP_Odsustvo DROP CONSTRAINT CK_OP_Odsustvo_Vrsta;');
        EXEC (N'ALTER TABLE planiranje.OP_Odsustvo WITH CHECK ADD CONSTRAINT CK_OP_Odsustvo_Vrsta CHECK (Vrsta IN (N''GODISNJI'', N''BOLOVANJE'', N''SLOBODAN'', N''LEKARSKI'', N''OSTALO''));');
        PRINT N'1. CK_OP_Odsustvo_Vrsta: dodata vrsta LEKARSKI.';
    END
    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_RazlogOdsustva_Vrsta' AND parent_object_id = OBJECT_ID(N'planiranje.OP_RazlogOdsustva') AND definition LIKE N'%LEKARSKI%')
    BEGIN
        IF OBJECT_ID(N'planiranje.CK_OP_RazlogOdsustva_Vrsta', N'C') IS NOT NULL EXEC (N'ALTER TABLE planiranje.OP_RazlogOdsustva DROP CONSTRAINT CK_OP_RazlogOdsustva_Vrsta;');
        EXEC (N'ALTER TABLE planiranje.OP_RazlogOdsustva WITH CHECK ADD CONSTRAINT CK_OP_RazlogOdsustva_Vrsta CHECK (Vrsta IN (N''GODISNJI'', N''BOLOVANJE'', N''SLOBODAN'', N''LEKARSKI'', N''OSTALO''));');
        PRINT N'1. CK_OP_RazlogOdsustva_Vrsta: dodata vrsta LEKARSKI.';
    END
    -- Vreme samo za lekarski pregled jednog dana (oba sata, kraj posle početka); bez vremena = ceo dan.
    IF OBJECT_ID(N'planiranje.CK_OP_Odsustvo_Vreme', N'C') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_Odsustvo WITH CHECK ADD CONSTRAINT CK_OP_Odsustvo_Vreme CHECK (
            (OdVreme IS NULL AND DoVreme IS NULL)
            OR (Vrsta = N''LEKARSKI'' AND [Od] = [Do] AND OdVreme IS NOT NULL AND DoVreme IS NOT NULL AND DoVreme > OdVreme));');
        PRINT N'1. CK_OP_Odsustvo_Vreme dodat.';
    END
    IF NOT EXISTS (SELECT 1 FROM planiranje.OP_RazlogOdsustva WHERE Vrsta = N'LEKARSKI')
    BEGIN
        EXEC (N'INSERT planiranje.OP_RazlogOdsustva (Naziv, Vrsta, RB, Aktivan) SELECT N''Lekarski pregled'', N''LEKARSKI'', ISNULL(MAX(RB), 0) + 1, 1 FROM planiranje.OP_RazlogOdsustva;');
        PRINT N'1. Razlog „Lekarski pregled“ dodat.';
    END

    /* ================= 2. Istorija odsustava ================= */
    IF OBJECT_ID(N'planiranje.OP_OdsustvoIstorija', N'U') IS NULL
    BEGIN
        -- Bez FK: istorija ostaje i posle brisanja odsustva.
        EXEC (N'CREATE TABLE planiranje.OP_OdsustvoIstorija
        (
            ID             int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_OdsustvoIstorija PRIMARY KEY,
            OdsustvoID     int            NOT NULL,
            DeSifra        int            NOT NULL,
            Vrsta          nvarchar(20)   NULL,
            [Od]           date           NULL,
            [Do]           date           NULL,
            OdVreme        time(0)        NULL,
            DoVreme        time(0)        NULL,
            Napomena       nvarchar(600)  NULL,
            RazlogID       int            NULL,
            OdobrioDeSifra int            NULL,
            Kreirao        nvarchar(100)  NULL,
            Izmenio        nvarchar(100)  NULL,
            DatumIzmene    datetime       NULL,
            -- UNOS (stanje posle upisa), IZMENA i BRISANJE (stanje pre)
            Radnja         nvarchar(20)   NOT NULL CONSTRAINT CK_OP_OdsustvoIstorija_Radnja CHECK (Radnja IN (N''UNOS'', N''IZMENA'', N''BRISANJE'')),
            Promenio       nvarchar(100)  NOT NULL,
            Promenjeno     datetime       NOT NULL CONSTRAINT DF_OP_OdsustvoIstorija_Promenjeno DEFAULT (GETDATE()),
            Uloga          char(1)        NOT NULL CONSTRAINT CK_OP_OdsustvoIstorija_Uloga CHECK (Uloga IN (''P'', ''R'', ''G''))
        );');
        EXEC (N'CREATE INDEX IX_OP_OdsustvoIstorija_Osoba ON planiranje.OP_OdsustvoIstorija (DeSifra, [Od]);');
        PRINT N'2. Tabela OP_OdsustvoIstorija napravljena.';
    END
    ELSE PRINT N'2. OP_OdsustvoIstorija već postoji.';

    /* ================= 3. Oznaka odsustva u planu ================= */
    IF COL_LENGTH(N'planiranje.OP_TurnusPlanDan', N'Odsustvo') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_TurnusPlanDan ADD Odsustvo char(2) NULL
                CONSTRAINT CK_OP_TurnusPlanDan_Odsustvo CHECK (Odsustvo IN (''GO'', ''SD'', ''LP'', ''BO'', ''OS'', ''IL'', ''IP''));');
        PRINT N'3. OP_TurnusPlanDan.Odsustvo dodata.';
    END
    IF COL_LENGTH(N'planiranje.OP_TurnusPlanDanIstorija', N'Odsustvo') IS NULL
    BEGIN EXEC (N'ALTER TABLE planiranje.OP_TurnusPlanDanIstorija ADD Odsustvo char(2) NULL;'); PRINT N'3. OP_TurnusPlanDanIstorija.Odsustvo dodata.'; END

    /* ================= 4. Pogled odsustava za plan ================= */
    SET @sql = N'VIEW planiranje.OP_vOdsustvoPlan
AS
-- Ručna odsustva iz planiranja (jedina koja se menjaju iz aplikacije).
SELECT  CAST(N''PLANIRANJE'' AS nvarchar(20)) AS Izvor, o.ID AS IzvorID, o.DeSifra,
        CAST(CASE o.Vrsta WHEN N''GODISNJI'' THEN ''GO'' WHEN N''SLOBODAN'' THEN ''SD'' WHEN N''LEKARSKI'' THEN ''LP'' WHEN N''BOLOVANJE'' THEN ''BO'' ELSE ''OS'' END AS char(2)) AS Kod,
        o.[Od], o.[Do], o.OdVreme, o.DoVreme, CAST(o.Napomena AS nvarchar(600)) AS Napomena, CAST(1 AS bit) AS Izmenljiv, o.RazlogID
FROM    planiranje.OP_Odsustvo o
UNION ALL
-- Bolovanje iz kadrovske evidencije (samo čitanje).
SELECT  N''BOLOVANJE'', b.ID, b.ZaposleniID, ''BO'', CAST(b.DatumOd AS date), CAST(b.DatumDo AS date), CAST(NULL AS time(0)), CAST(NULL AS time(0)),
        CAST(b.Napomena AS nvarchar(600)), CAST(0 AS bit), CAST(NULL AS int)
FROM    dbo.Bolovanje b
WHERE   b.ZaposleniID IS NOT NULL AND b.DatumOd IS NOT NULL AND b.DatumDo IS NOT NULL AND CAST(b.DatumDo AS date) >= CAST(b.DatumOd AS date)
UNION ALL
-- Godišnji odmor iz kadrovske evidencije; zahtevano (1) i odbijeno (5) ne važe.
SELECT  N''DOPUST'', ds.ID, CAST(dz.DoSifDe AS int), ''GO'', CAST(ds.VremeOd AS date), CAST(ds.VremeDo AS date), CAST(NULL AS time(0)), CAST(NULL AS time(0)),
        CAST(ds.Napomena AS nvarchar(600)), CAST(0 AS bit), CAST(NULL AS int)
FROM    dbo.DopustStavke ds
JOIN    dbo.Dopust dz ON dz.DoStZapisa = ds.IDNadredjena
WHERE   ds.VremeOd IS NOT NULL AND ds.VremeDo IS NOT NULL AND CAST(ds.VremeDo AS date) >= CAST(ds.VremeOd AS date)
        AND ISNULL(ds.StatusGodmora, 0) NOT IN (1, 5);';
    IF OBJECT_ID(N'planiranje.OP_vOdsustvoPlan', N'V') IS NULL SET @sql = N'CREATE ' + @sql; ELSE SET @sql = N'ALTER ' + @sql;
    EXEC sp_executesql @sql;
    PRINT N'4. Pogled OP_vOdsustvoPlan postavljen.';

    /* ================= 5. Funkcije teksta i pogled OP_vOsoblje ================= */
    -- Kod odsustva radnika na dan: prvo ceo dan, pa lekarski sa vremenom.
    IF OBJECT_ID(N'planiranje.OP_fOdsustvoKod', N'FN') IS NULL
        EXEC (N'CREATE FUNCTION planiranje.OP_fOdsustvoKod (@DeSifra int, @Datum date) RETURNS char(2) AS BEGIN RETURN NULL; END');
    EXEC (N'ALTER FUNCTION planiranje.OP_fOdsustvoKod (@DeSifra int, @Datum date)
RETURNS char(2)
AS
BEGIN
    DECLARE @k char(2);
    SELECT TOP 1 @k = Kod FROM planiranje.OP_vOdsustvoPlan
    WHERE DeSifra = @DeSifra AND @Datum >= [Od] AND @Datum <= [Do]
    ORDER BY CASE WHEN OdVreme IS NULL THEN 0 ELSE 1 END, [Od] DESC, IzvorID DESC;
    RETURN @k;
END');
    -- Tekst odsustva: „Godišnji“, „Slobodan“, „Lekarski 09–11“, „Bolovanje“, „Ostalo“.
    IF OBJECT_ID(N'planiranje.OP_fOdsustvoTekst', N'FN') IS NULL
        EXEC (N'CREATE FUNCTION planiranje.OP_fOdsustvoTekst (@DeSifra int, @Datum date) RETURNS nvarchar(30) AS BEGIN RETURN NULL; END');
    EXEC (N'ALTER FUNCTION planiranje.OP_fOdsustvoTekst (@DeSifra int, @Datum date)
RETURNS nvarchar(30)
AS
BEGIN
    DECLARE @k char(2), @od time(0), @do time(0);
    SELECT TOP 1 @k = Kod, @od = OdVreme, @do = DoVreme FROM planiranje.OP_vOdsustvoPlan
    WHERE DeSifra = @DeSifra AND @Datum >= [Od] AND @Datum <= [Do]
    ORDER BY CASE WHEN OdVreme IS NULL THEN 0 ELSE 1 END, [Od] DESC, IzvorID DESC;
    IF @k IS NULL RETURN NULL;
    IF @k = ''LP'' AND @od IS NOT NULL AND @do IS NOT NULL
        RETURN N''Lekarski ''
             + CASE WHEN DATEPART(minute, @od) = 0 THEN LEFT(CONVERT(nvarchar(8), @od, 108), 2) ELSE LEFT(CONVERT(nvarchar(8), @od, 108), 5) END
             + NCHAR(8211)
             + CASE WHEN DATEPART(minute, @do) = 0 THEN LEFT(CONVERT(nvarchar(8), @do, 108), 2) ELSE LEFT(CONVERT(nvarchar(8), @do, 108), 5) END;
    RETURN CASE @k WHEN ''GO'' THEN N''Godišnji'' WHEN ''SD'' THEN N''Slobodan'' WHEN ''LP'' THEN N''Lekarski'' WHEN ''BO'' THEN N''Bolovanje'' ELSE N''Ostalo'' END;
END');
    -- Kolone Smena danas / sutra: istekao lekarski / periodični iz plana; odsustvo celog dana ili blokirana smena = tekst odsustva;
    -- smena koja ostaje uz lekarski u delu dana = „D 07–19, Lekarski 14–15“.
    IF OBJECT_ID(N'planiranje.OP_fSmenaOdsustvoTekst', N'FN') IS NULL
        EXEC (N'CREATE FUNCTION planiranje.OP_fSmenaOdsustvoTekst (@DeSifra int, @Datum date, @Odsustvo char(2), @Smena nvarchar(30), @Radna bit) RETURNS nvarchar(30) AS BEGIN RETURN NULL; END');
    EXEC (N'ALTER FUNCTION planiranje.OP_fSmenaOdsustvoTekst (@DeSifra int, @Datum date, @Odsustvo char(2), @Smena nvarchar(30), @Radna bit)
RETURNS nvarchar(30)
AS
BEGIN
    DECLARE @t nvarchar(30);
    IF @Odsustvo = ''IL'' RETURN N''Istekao lekarski'';
    IF @Odsustvo = ''IP'' RETURN N''Istekao periodični'';
    SET @t = planiranje.OP_fOdsustvoTekst(@DeSifra, @Datum);
    IF @t IS NULL
        RETURN CASE WHEN @Odsustvo IS NULL THEN @Smena
                    ELSE CASE @Odsustvo WHEN ''GO'' THEN N''Godišnji'' WHEN ''SD'' THEN N''Slobodan'' WHEN ''LP'' THEN N''Lekarski'' WHEN ''BO'' THEN N''Bolovanje'' ELSE N''Ostalo'' END END;
    IF @Odsustvo IS NOT NULL OR @Smena IS NULL OR ISNULL(@Radna, 0) = 0 RETURN @t;
    RETURN LEFT(@Smena + N'', '' + @t, 30);
END');
    PRINT N'5. Funkcije OP_fOdsustvoKod, OP_fOdsustvoTekst, OP_fSmenaOdsustvoTekst postavljene.';

    -- Pogled OP_vOsoblje se menja samo ako ima kolone posle OP_062 (ili već ove); nova kolona OdsustvoDanas na kraju.
    SET @ocekivano062 = N'DeSifra,Ime,Prezime,Naziv,Telefon,Email,Masinovodja,PregledacKola,Vozovodja,Manevrista,Aktivan,MaticnaStanicaID,UPlaniranju,Napomena,'
                      + N'MasinovodjaManevra,MasinovodjaManevre,PomocnikMasinovodje,Teren,TerenStanicaID,Auto,SamoDomicilna,Lekarski,PeriodicniIspit,Skolovanje,UPlanu,StatusDelavci,'
                      + N'TurnusID,TurnusNaziv,TurnusPocetak,TerenOd,TerenDo,SmenaDanas,SmenaSutra';
    SET @ocekivano064 = @ocekivano062 + N',OdsustvoDanas';
    SET @kolone = N'';
    SELECT @kolone = @kolone + CASE WHEN @kolone = N'' THEN N'' ELSE N',' END + c.name
    FROM sys.columns c WHERE c.object_id = OBJECT_ID(N'planiranje.OP_vOsoblje') ORDER BY c.column_id;
    IF @kolone <> @ocekivano062 AND @kolone <> @ocekivano064
    BEGIN
        SET @greske = @greske + 1;
        PRINT N'GREŠKA: pogled OP_vOsoblje nema očekivane kolone (OP_062), pa nije menjan. Kolone: ' + @kolone;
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
        -- OP_064: odsustvo (kadrovska evidencija i planiranje) i istekao lekarski iz plana.
        planiranje.OP_fSmenaOdsustvoTekst(d.DeSifra, CAST(GETDATE() AS date), d0.Odsustvo,
            planiranje.OP_fSmenaTekst(d0.Tip, r0.Tip, d0.Varijanta, d0.Status, d0.[Od], d0.[Do]),
            CASE WHEN d0.Tip IN (''D'', ''N'') AND d0.Status <> ''X'' AND d0.[Od] IS NOT NULL THEN 1 ELSE 0 END) AS SmenaDanas,
        planiranje.OP_fSmenaOdsustvoTekst(d.DeSifra, DATEADD(day, 1, CAST(GETDATE() AS date)), d1.Odsustvo,
            planiranje.OP_fSmenaTekst(d1.Tip, r1.Tip, d1.Varijanta, d1.Status, d1.[Od], d1.[Do]),
            CASE WHEN d1.Tip IN (''D'', ''N'') AND d1.Status <> ''X'' AND d1.[Od] IS NOT NULL THEN 1 ELSE 0 END) AS SmenaSutra,
        CAST(ISNULL(d0.Odsustvo, planiranje.OP_fOdsustvoKod(d.DeSifra, CAST(GETDATE() AS date))) AS char(2)) AS OdsustvoDanas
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
        PRINT N'5. Pogled OP_vOsoblje: SmenaDanas / SmenaSutra sa odsustvom, kolona OdsustvoDanas' + CASE WHEN @kolone = @ocekivano064 THEN N' (već postojala, pogled osvežen).' ELSE N' dodata.' END;
    END

    /* ================= Provere ================= */
    SELECT @n = COUNT(*) FROM sys.objects WHERE schema_id = SCHEMA_ID(N'planiranje') AND name IN (
        N'CK_OP_Odsustvo_Vrsta', N'CK_OP_RazlogOdsustva_Vrsta', N'CK_OP_Odsustvo_Vreme', N'DF_OP_Odsustvo_DatumIzmene',
        N'PK_OP_OdsustvoIstorija', N'CK_OP_OdsustvoIstorija_Radnja', N'DF_OP_OdsustvoIstorija_Promenjeno', N'CK_OP_OdsustvoIstorija_Uloga',
        N'CK_OP_TurnusPlanDan_Odsustvo', N'OP_vOdsustvoPlan', N'OP_fOdsustvoKod', N'OP_fOdsustvoTekst', N'OP_fSmenaOdsustvoTekst');
    IF @n <> 13
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: objekti (CHECK / DEFAULT / PK / pogled / funkcije): ' + CAST(@n AS nvarchar(10)) + N' od 13.'; END
    IF COL_LENGTH(N'planiranje.OP_Odsustvo', N'OdVreme') IS NULL OR COL_LENGTH(N'planiranje.OP_Odsustvo', N'DoVreme') IS NULL
       OR COL_LENGTH(N'planiranje.OP_TurnusPlanDan', N'Odsustvo') IS NULL OR COL_LENGTH(N'planiranje.OP_TurnusPlanDanIstorija', N'Odsustvo') IS NULL
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: nedostaje nova kolona (OdVreme, DoVreme, Odsustvo).'; END
    SELECT @n = COUNT(*) FROM sys.check_constraints WHERE name IN (N'CK_OP_Odsustvo_Vrsta', N'CK_OP_RazlogOdsustva_Vrsta', N'CK_OP_Odsustvo_Vreme', N'CK_OP_TurnusPlanDan_Odsustvo',
                                                                   N'CK_OP_OdsustvoIstorija_Radnja', N'CK_OP_OdsustvoIstorija_Uloga')
                                                       AND (is_disabled = 1 OR is_not_trusted = 1);
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: CHECK nije pouzdan (' + CAST(@n AS nvarchar(10)) + N').'; END
    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_Odsustvo_Vrsta' AND definition LIKE N'%LEKARSKI%' AND definition LIKE N'%GODISNJI%' AND definition LIKE N'%BOLOVANJE%' AND definition LIKE N'%SLOBODAN%' AND definition LIKE N'%OSTALO%')
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: CK_OP_Odsustvo_Vrsta nema svih pet vrsta.'; END
    IF NOT EXISTS (SELECT 1 FROM planiranje.OP_RazlogOdsustva WHERE Vrsta = N'LEKARSKI' AND Aktivan = 1)
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: nema razloga „Lekarski pregled“.'; END

    -- Pogled odsustava: po izvoru (samo čitanje).
    EXEC sp_executesql N'SELECT Izvor, COUNT(*) AS Redova, MIN([Od]) AS PrviOd, MAX([Do]) AS PoslednjiDo FROM planiranje.OP_vOdsustvoPlan GROUP BY Izvor ORDER BY Izvor';
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_vOdsustvoPlan WHERE Kod NOT IN (''GO'', ''SD'', ''LP'', ''BO'', ''OS'') OR [Od] IS NULL OR [Do] IS NULL OR [Do] < [Od]', N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_vOdsustvoPlan ima redove bez koda ili perioda (' + CAST(@n AS nvarchar(10)) + N').'; END

    -- Funkcije teksta: primeri (radnik bez odsustva: smena ostaje; istekao lekarski; kod bez evidencije).
    EXEC sp_executesql N'SELECT @x =
          CASE WHEN ISNULL(planiranje.OP_fSmenaOdsustvoTekst(-1, ''20261210'', NULL, N''D 07'' + NCHAR(8211) + N''19'', 1), N'''') = N''D 07'' + NCHAR(8211) + N''19'' THEN 0 ELSE 1 END
        + CASE WHEN ISNULL(planiranje.OP_fSmenaOdsustvoTekst(-1, ''20261210'', ''IL'', N''D 07'' + NCHAR(8211) + N''19'', 1), N'''') = N''Istekao lekarski'' THEN 0 ELSE 1 END
        + CASE WHEN ISNULL(planiranje.OP_fSmenaOdsustvoTekst(-1, ''20261210'', ''GO'', N''D 07'' + NCHAR(8211) + N''19'', 1), N'''') = N''Godišnji'' THEN 0 ELSE 1 END
        + CASE WHEN planiranje.OP_fSmenaOdsustvoTekst(-1, ''20261210'', NULL, NULL, 0) IS NULL THEN 0 ELSE 1 END
        + CASE WHEN planiranje.OP_fOdsustvoKod(-1, ''20261210'') IS NULL AND planiranje.OP_fOdsustvoTekst(-1, ''20261210'') IS NULL THEN 0 ELSE 1 END', N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: funkcije teksta odsustva ne daju očekivano (' + CAST(@n AS nvarchar(10)) + N' od 5 primera).'; END

    SET @kolone = N'';
    SELECT @kolone = @kolone + CASE WHEN @kolone = N'' THEN N'' ELSE N',' END + c.name
    FROM sys.columns c WHERE c.object_id = OBJECT_ID(N'planiranje.OP_vOsoblje') ORDER BY c.column_id;
    IF @kolone <> @ocekivano064 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: kolone OP_vOsoblje posle izmene: ' + @kolone; END
    -- Pogled mora da radi (broj redova isti kao dbo.Delavci).
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_vOsoblje', N'@x int OUTPUT', @x = @n OUTPUT;
    SELECT @m = COUNT(*) FROM dbo.Delavci;
    IF @n <> @m BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_vOsoblje vraća ' + CAST(@n AS nvarchar(10)) + N' redova, Delavci ' + CAST(@m AS nvarchar(10)) + N'.'; END

    -- Postojeći podaci nepromenjeni (broj redova i kontrolni zbir); nova kolona Odsustvo je NULL u svim redovima plana.
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPlanDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Napomena, MaticnaStanicaID)) FROM planiranje.OP_TurnusPlanDan;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPlanDanIstorija', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, PlanDanID, Radnja, Promenio, Uloga)) FROM planiranje.OP_TurnusPlanDanIstorija;
    INSERT #Broj SELECT N'POSLE', N'OP_Smena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, PlanDanID)) FROM planiranje.OP_Smena;
    INSERT #Broj SELECT N'POSLE', N'OP_OsobljePlan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, TurnusID, TurnusPomak, MaticnaStanicaID, Aktivan, Lekarski, PeriodicniIspit)) FROM planiranje.OP_OsobljePlan;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPomakPromena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, OdDatuma, TurnusID, Pomak)) FROM planiranje.OP_TurnusPomakPromena;
    INSERT #Broj SELECT N'POSLE', N'OP_Odsustvo', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Vrsta, [Od], [Do], Napomena, RazlogID)) FROM planiranje.OP_Odsustvo;
    INSERT #Broj SELECT N'POSLE', N'OP_RazlogOdsustva (postojeći)', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Vrsta, RB, Aktivan)) FROM planiranje.OP_RazlogOdsustva WHERE Vrsta <> N'LEKARSKI';
    SELECT @n = COUNT(*) FROM #Broj a JOIN #Broj p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela
    WHERE a.Faza = N'POSLE' AND (ISNULL(a.Redova, -1) <> ISNULL(p.Redova, -1) OR ISNULL(a.Kontrola, -1) <> ISNULL(p.Kontrola, -1));
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: postojeći podaci su se promenili (' + CAST(@n AS nvarchar(10)) + N' tabela).'; END
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_TurnusPlanDan WHERE Odsustvo IS NOT NULL', N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: postojeći redovi plana imaju oznaku odsustva (' + CAST(@n AS nvarchar(10)) + N').'; END

    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_OdsustvoIstorija', N'@x int OUTPUT', @x = @n OUTPUT;
    INSERT #Broj VALUES (N'POSLE', N'OP_OdsustvoIstorija', @n, NULL);
    SELECT @n = COUNT(*) FROM planiranje.OP_RazlogOdsustva;
    INSERT #Broj VALUES (N'POSLE', N'OP_RazlogOdsustva (svi)', @n, NULL);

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
        PRINT N'COMMIT – OP_064 upisana.';
    END
    ELSE
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROBA – ROLLBACK (provera prošla). Za upis postaviti @Commit = 1 (red INSERT #Cfg VALUES (1)).';
    END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    SET @poruka = N'OP_064 prekinuta, ROLLBACK: ' + ERROR_MESSAGE();
    RAISERROR(@poruka, 16, 1);
END CATCH
GO
