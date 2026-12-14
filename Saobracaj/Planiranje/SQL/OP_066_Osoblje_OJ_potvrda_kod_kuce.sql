/* =====================================================================
   OP_066 – Osoblje: OJ, potvrda današnje smene, zaključani prošli dani, „kod kuće“ po kalendarskom mesecu
   (KP-26-12-11-Osoblje OJ potvrda i turnus kod kuce)

   1. OP_OsobljePlan.OJStanicaID int NULL (FK FK_OP_OsobljePlan_OJStanica na planiranje.OP_Stanice, kao MaticnaStanicaID).
   2. Pogled OP_vOsoblje: na kraj kolone OJStanicaID i OJNaziv; postojeće kolone se ne menjaju (definicija iz OP_064).
   3. OP_TurnusPlanDanIstorija: kolone Razlog nvarchar(300) NULL i Forma nvarchar(30) NULL
      (potvrda / skidanje potvrde, promena današnjeg dana – ko, kada, sa koje forme i zašto).
   4. OP_TurnusPeriodRadnik: početak bloka „kod kuće“ koji je planer pomerio za radnika u kalendarskom mesecu
      (DeSifra, Godina, Mesec, PocetakJednom, Izmenio, DatumIzmene; UNIQUE (DeSifra, Godina, Mesec)). Ponovno generisanje ga ne prepisuje.
   5. Okidači – prošli dani su zaključani i u bazi:
        TR_OP_TurnusPlanDan_ProsliDani  AFTER UPDATE, DELETE na OP_TurnusPlanDan: odbija (RAISERROR + ROLLBACK) izmenu ili brisanje reda
                                        sa Datum < danas – i izmenu samo kolone Odsustvo; i izmenu koja bi red premestila u prošlost.
        TR_OP_Smena_ProsliDani          AFTER UPDATE, DELETE na OP_Smena: isto za redove sa PlanDanID IS NOT NULL i Datum < danas
                                        (smena iz plana turnusa). Izmena samo kolone LokacijaPosleStanicaID (spajanje stanica) prolazi.
      IZUZETAK za administratorske skripte: na istoj vezi, pre izmene
            SET CONTEXT_INFO 0x4B50;   -- „KP“
      okidač tada propušta izmenu. Posle skripte vratiti: SET CONTEXT_INFO 0x;
      Aplikacija nikad ne postavlja CONTEXT_INFO (prošle dane ne menja ni generisanje, ni dopuna, ni usklađivanje odsustava).

   Postojeći plan (OP_TurnusPlanDan, OP_Smena) i ostali podaci se NE menjaju (broj redova i kontrolni zbir pre i posle).
   Pravila: SQL Server 2008 R2, nivo kompatibilnosti 80 (bez APPLY, THROW, IIF, CONCAT, FORMAT). Bez DROP TABLE i bez brisanja podataka.
   Može da se pokrene više puta (svaki korak proverava da li je već urađen; okidači se postavljaju ponovo – ALTER).

   Pokretanje (@Commit je red „INSERT #Cfg VALUES (0); -- POTVRDI“ ispod):
     0 = proba: sve se izvrši i proveri, pa ROLLBACK (podrazumevano)
     1 = COMMIT, samo ako su sve provere prošle
   Iz PowerShell-a: Pokreni-OpSql.ps1 -Fajl OP_066_Osoblje_OJ_potvrda_kod_kuce.sql [-Potvrdi]
   (izlaz u OP_066_Osoblje_OJ_potvrda_kod_kuce.proba.log / .log). Posle: OP_004_Provera.sql (provere 49–56).
   Ispravka 12.12.: okidači su koristili @@ROWCOUNT posle SET NOCOUNT ON (uvek 0 – okidač nije ništa odbijao); sada NOT EXISTS (deleted).
   Na kraju skripte (samo posle COMMIT-a) test okidača u transakciji koja se poništava.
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

DECLARE @n int, @m int, @greske int, @poruka nvarchar(2048), @sql nvarchar(max), @kolone nvarchar(max), @ocekivano064 nvarchar(max), @ocekivano066 nvarchar(max);
SET @greske = 0;

PRINT N'=== OP_066 | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';

/* ---------- Preduslovi: OP_062 (plan), OP_063 (istorija), OP_064 (pogled sa OdsustvoDanas) ---------- */
IF OBJECT_ID(N'planiranje.OP_OsobljePlan', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_Stanice', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TurnusPlanDanIstorija', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_Smena', N'U') IS NULL
   OR COL_LENGTH(N'planiranje.OP_Smena', N'PlanDanID') IS NULL
   OR COL_LENGTH(N'planiranje.OP_TurnusPlanDan', N'Odsustvo') IS NULL
   OR OBJECT_ID(N'planiranje.OP_fSmenaOdsustvoTekst', N'FN') IS NULL
   OR OBJECT_ID(N'planiranje.OP_vOsoblje', N'V') IS NULL
BEGIN
    RAISERROR(N'OP_066: nedostaje plan turnusa (OP_062), istorija (OP_063) ili odsustva (OP_064). Ništa nije menjano.', 16, 1);
    RETURN;
END

/* ---------- Stanje pre (podaci se ne smeju promeniti) ---------- */
CREATE TABLE #Broj (Faza nvarchar(10) COLLATE DATABASE_DEFAULT NOT NULL, Tabela nvarchar(100) COLLATE DATABASE_DEFAULT NOT NULL, Redova int NULL, Kontrola int NULL);
INSERT #Broj SELECT N'PRE', N'OP_TurnusPlanDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Napomena, MaticnaStanicaID, Odsustvo)) FROM planiranje.OP_TurnusPlanDan;
INSERT #Broj SELECT N'PRE', N'OP_TurnusPlanDanIstorija', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, PlanDanID, Radnja, Promenio, Uloga)) FROM planiranje.OP_TurnusPlanDanIstorija;
INSERT #Broj SELECT N'PRE', N'OP_Smena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, PlanDanID)) FROM planiranje.OP_Smena;
INSERT #Broj SELECT N'PRE', N'OP_OsobljePlan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, TurnusID, TurnusPomak, MaticnaStanicaID, Aktivan, Lekarski, PeriodicniIspit, Napomena)) FROM planiranje.OP_OsobljePlan;
INSERT #Broj SELECT N'PRE', N'OP_TurnusPomakPromena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, OdDatuma, TurnusID, Pomak)) FROM planiranje.OP_TurnusPomakPromena;
INSERT #Broj SELECT N'PRE', N'OP_Stanice', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Aktivna)) FROM planiranje.OP_Stanice;
SELECT Faza, Tabela, Redova, Kontrola FROM #Broj;

-- Samo informacija (izveštaj): potvrđeni redovi plana (V) – danas i budući; prošli dani menjani posle svog datuma (istorija).
SELECT N'Info: potvrđeni redovi (V)' AS Stavka,
       SUM(CASE WHEN Datum < CAST(GETDATE() AS date) THEN 1 ELSE 0 END) AS Prosli,
       SUM(CASE WHEN Datum = CAST(GETDATE() AS date) THEN 1 ELSE 0 END) AS Danas,
       SUM(CASE WHEN Datum > CAST(GETDATE() AS date) THEN 1 ELSE 0 END) AS Buduci
FROM planiranje.OP_TurnusPlanDan WHERE Status = 'V';
SELECT N'Info: izmena prošlog dana u istoriji (Promenjeno posle Datum)' AS Stavka, COUNT(*) AS Redova, MIN(Datum) AS PrviDan, MAX(Datum) AS PoslednjiDan
FROM planiranje.OP_TurnusPlanDanIstorija WHERE Promenjeno >= DATEADD(day, 1, Datum);

BEGIN TRY
    BEGIN TRANSACTION;

    /* ================= 1. OP_OsobljePlan.OJStanicaID ================= */
    IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'OJStanicaID') IS NULL
    BEGIN EXEC (N'ALTER TABLE planiranje.OP_OsobljePlan ADD OJStanicaID int NULL;'); PRINT N'1. OP_OsobljePlan.OJStanicaID dodata.'; END
    ELSE PRINT N'1. OP_OsobljePlan.OJStanicaID već postoji.';
    IF OBJECT_ID(N'planiranje.FK_OP_OsobljePlan_OJStanica', N'F') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_OsobljePlan WITH CHECK ADD CONSTRAINT FK_OP_OsobljePlan_OJStanica FOREIGN KEY (OJStanicaID) REFERENCES planiranje.OP_Stanice (ID);');
        PRINT N'1. FK_OP_OsobljePlan_OJStanica dodat.';
    END

    /* ================= 2. Pogled OP_vOsoblje: OJStanicaID, OJNaziv na kraju ================= */
    SET @ocekivano064 = N'DeSifra,Ime,Prezime,Naziv,Telefon,Email,Masinovodja,PregledacKola,Vozovodja,Manevrista,Aktivan,MaticnaStanicaID,UPlaniranju,Napomena,'
                      + N'MasinovodjaManevra,MasinovodjaManevre,PomocnikMasinovodje,Teren,TerenStanicaID,Auto,SamoDomicilna,Lekarski,PeriodicniIspit,Skolovanje,UPlanu,StatusDelavci,'
                      + N'TurnusID,TurnusNaziv,TurnusPocetak,TerenOd,TerenDo,SmenaDanas,SmenaSutra,OdsustvoDanas';
    SET @ocekivano066 = @ocekivano064 + N',OJStanicaID,OJNaziv';
    SET @kolone = N'';
    SELECT @kolone = @kolone + CASE WHEN @kolone = N'' THEN N'' ELSE N',' END + c.name
    FROM sys.columns c WHERE c.object_id = OBJECT_ID(N'planiranje.OP_vOsoblje') ORDER BY c.column_id;
    IF @kolone <> @ocekivano064 AND @kolone <> @ocekivano066
    BEGIN
        SET @greske = @greske + 1;
        PRINT N'GREŠKA: pogled OP_vOsoblje nema očekivane kolone (OP_064), pa nije menjan. Kolone: ' + @kolone;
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
        CAST(ISNULL(d0.Odsustvo, planiranje.OP_fOdsustvoKod(d.DeSifra, CAST(GETDATE() AS date))) AS char(2)) AS OdsustvoDanas,
        -- OP_066: organizaciona jedinica (stanica iz OP_Stanice).
        p.OJStanicaID,
        oj.Naziv AS OJNaziv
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
LEFT JOIN planiranje.OP_TurnusPraviloDan r1 ON r1.ID = d1.PraviloDanID
-- OP_066: OJ.
LEFT JOIN planiranje.OP_Stanice oj ON oj.ID = p.OJStanicaID;';
        EXEC sp_executesql @sql;
        PRINT N'2. Pogled OP_vOsoblje: kolone OJStanicaID, OJNaziv' + CASE WHEN @kolone = @ocekivano066 THEN N' (već postojale, pogled osvežen).' ELSE N' dodate na kraj.' END;
    END

    /* ================= 3. OP_TurnusPlanDanIstorija: Razlog, Forma ================= */
    IF COL_LENGTH(N'planiranje.OP_TurnusPlanDanIstorija', N'Razlog') IS NULL
    BEGIN EXEC (N'ALTER TABLE planiranje.OP_TurnusPlanDanIstorija ADD Razlog nvarchar(300) NULL;'); PRINT N'3. OP_TurnusPlanDanIstorija.Razlog dodata.'; END
    ELSE PRINT N'3. OP_TurnusPlanDanIstorija.Razlog već postoji.';
    IF COL_LENGTH(N'planiranje.OP_TurnusPlanDanIstorija', N'Forma') IS NULL
    BEGIN EXEC (N'ALTER TABLE planiranje.OP_TurnusPlanDanIstorija ADD Forma nvarchar(30) NULL;'); PRINT N'3. OP_TurnusPlanDanIstorija.Forma dodata.'; END
    ELSE PRINT N'3. OP_TurnusPlanDanIstorija.Forma već postoji.';
    -- Tooltip ćelije i „Smena danas“: poslednje promene dana (po radniku i datumu).
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.OP_TurnusPlanDanIstorija') AND name = N'IX_OP_TurnusPlanDanIstorija_RadnikDan')
    BEGIN
        EXEC (N'CREATE NONCLUSTERED INDEX IX_OP_TurnusPlanDanIstorija_RadnikDan ON planiranje.OP_TurnusPlanDanIstorija (DeSifra, Datum, Promenjeno);');
        PRINT N'3. Indeks IX_OP_TurnusPlanDanIstorija_RadnikDan dodat.';
    END

    /* ================= 4. OP_TurnusPeriodRadnik (pomeren početak bloka „kod kuće“) ================= */
    IF OBJECT_ID(N'planiranje.OP_TurnusPeriodRadnik', N'U') IS NULL
    BEGIN
        EXEC (N'CREATE TABLE planiranje.OP_TurnusPeriodRadnik (
            ID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TurnusPeriodRadnik PRIMARY KEY,
            DeSifra int NOT NULL CONSTRAINT FK_OP_TurnusPeriodRadnik_Osoba REFERENCES planiranje.OP_OsobljePlan (DeSifra),
            Godina smallint NOT NULL,
            Mesec tinyint NOT NULL,
            PocetakJednom date NOT NULL,
            Izmenio nvarchar(100) NULL,
            DatumIzmene datetime NOT NULL CONSTRAINT DF_OP_TurnusPeriodRadnik_DatumIzmene DEFAULT (GETDATE()),
            CONSTRAINT UX_OP_TurnusPeriodRadnik UNIQUE (DeSifra, Godina, Mesec),
            CONSTRAINT CK_OP_TurnusPeriodRadnik_Mesec CHECK (Mesec BETWEEN 1 AND 12 AND YEAR(PocetakJednom) = Godina AND MONTH(PocetakJednom) = Mesec)
        );');
        PRINT N'4. Tabela OP_TurnusPeriodRadnik napravljena.';
    END
    ELSE PRINT N'4. Tabela OP_TurnusPeriodRadnik već postoji.';

    /* ================= 5. Okidači: prošli dani su zaključani ================= */
    IF OBJECT_ID(N'planiranje.TR_OP_TurnusPlanDan_ProsliDani', N'TR') IS NULL
        EXEC (N'CREATE TRIGGER planiranje.TR_OP_TurnusPlanDan_ProsliDani ON planiranje.OP_TurnusPlanDan AFTER UPDATE, DELETE AS BEGIN SET NOCOUNT ON; END');
    EXEC (N'ALTER TRIGGER planiranje.TR_OP_TurnusPlanDan_ProsliDani ON planiranje.OP_TurnusPlanDan AFTER UPDATE, DELETE
AS
BEGIN
    -- OP_066: red plana sa Datum < danas se ne menja (ni samo kolona Odsustvo) i ne briše; ni izmena ne sme da premesti red u prošlost.
    -- Izuzetak samo za administratorsku skriptu: SET CONTEXT_INFO 0x4B50 na istoj vezi.
    -- (@@ROWCOUNT se ne koristi: SET NOCOUNT ON ga vraća na 0, pa bi okidač uvek izašao – ispravka 12.12.)
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM deleted) RETURN;
    IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 2) = 0x4B50 RETURN;
    DECLARE @danas datetime;
    SET @danas = DATEADD(day, DATEDIFF(day, 0, GETDATE()), 0);
    IF EXISTS (SELECT 1 FROM deleted WHERE Datum < @danas) OR EXISTS (SELECT 1 FROM inserted WHERE Datum < @danas)
    BEGIN
        RAISERROR(N''Prošli dan plana turnusa (datum pre danas) je zaključan – izmena i brisanje nisu dozvoljeni (OP_066, okidač TR_OP_TurnusPlanDan_ProsliDani).'', 16, 1);
        ROLLBACK TRANSACTION;
        RETURN;
    END
END');
    PRINT N'5. Okidač TR_OP_TurnusPlanDan_ProsliDani postavljen.';

    IF OBJECT_ID(N'planiranje.TR_OP_Smena_ProsliDani', N'TR') IS NULL
        EXEC (N'CREATE TRIGGER planiranje.TR_OP_Smena_ProsliDani ON planiranje.OP_Smena AFTER UPDATE, DELETE AS BEGIN SET NOCOUNT ON; END');
    EXEC (N'ALTER TRIGGER planiranje.TR_OP_Smena_ProsliDani ON planiranje.OP_Smena AFTER UPDATE, DELETE
AS
BEGIN
    -- OP_066: smena iz plana turnusa (PlanDanID IS NOT NULL) sa Datum < danas se ne menja i ne briše; izmena koja bi smenu plana
    -- premestila u prošlost se takođe odbija. Izmena samo kolone LokacijaPosleStanicaID (spajanje stanica) prolazi.
    -- Izuzetak samo za administratorsku skriptu: SET CONTEXT_INFO 0x4B50 na istoj vezi.
    -- (@@ROWCOUNT se ne koristi: SET NOCOUNT ON ga vraća na 0, pa bi okidač uvek izašao – ispravka 12.12.)
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM deleted) RETURN;
    IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 2) = 0x4B50 RETURN;
    DECLARE @danas datetime;
    SET @danas = DATEADD(day, DATEDIFF(day, 0, GETDATE()), 0);
    IF EXISTS (SELECT 1 FROM deleted d LEFT JOIN inserted i ON i.ID = d.ID
               WHERE d.PlanDanID IS NOT NULL AND d.Datum < @danas
                 AND (i.ID IS NULL OR i.Datum <> d.Datum OR i.DeSifra <> d.DeSifra OR ISNULL(i.Vrsta, N'''') <> ISNULL(d.Vrsta, N'''')
                      OR ISNULL(i.[Od], ''19000101'') <> ISNULL(d.[Od], ''19000101'') OR ISNULL(i.[Do], ''19000101'') <> ISNULL(d.[Do], ''19000101'')
                      OR ISNULL(i.Izvor, N'''') <> ISNULL(d.Izvor, N'''') OR ISNULL(i.PlanDanID, -1) <> d.PlanDanID))
       OR EXISTS (SELECT 1 FROM inserted i JOIN deleted d ON d.ID = i.ID
                  WHERE i.PlanDanID IS NOT NULL AND i.Datum < @danas AND (d.Datum <> i.Datum OR ISNULL(d.PlanDanID, -1) <> i.PlanDanID))
    BEGIN
        RAISERROR(N''Smena iz plana turnusa za prošli dan je zaključana – izmena i brisanje nisu dozvoljeni (OP_066, okidač TR_OP_Smena_ProsliDani).'', 16, 1);
        ROLLBACK TRANSACTION;
        RETURN;
    END
END');
    PRINT N'5. Okidač TR_OP_Smena_ProsliDani postavljen.';

    /* ================= Provere ================= */
    IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'OJStanicaID') IS NULL BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: nema kolone OP_OsobljePlan.OJStanicaID.'; END
    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_OP_OsobljePlan_OJStanica' AND parent_object_id = OBJECT_ID(N'planiranje.OP_OsobljePlan')
                   AND referenced_object_id = OBJECT_ID(N'planiranje.OP_Stanice') AND is_disabled = 0 AND is_not_trusted = 0)
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: FK_OP_OsobljePlan_OJStanica ne postoji ili nije pouzdan.'; END
    IF COL_LENGTH(N'planiranje.OP_TurnusPlanDanIstorija', N'Razlog') IS NULL OR COL_LENGTH(N'planiranje.OP_TurnusPlanDanIstorija', N'Forma') IS NULL
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: nema kolona Razlog / Forma u OP_TurnusPlanDanIstorija.'; END
    IF OBJECT_ID(N'planiranje.OP_TurnusPeriodRadnik', N'U') IS NULL OR OBJECT_ID(N'planiranje.UX_OP_TurnusPeriodRadnik', N'UQ') IS NULL
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: nema tabele OP_TurnusPeriodRadnik ili jedinstvenog ključa (DeSifra, Godina, Mesec).'; END
    SELECT @n = COUNT(*) FROM sys.triggers WHERE name IN (N'TR_OP_TurnusPlanDan_ProsliDani', N'TR_OP_Smena_ProsliDani') AND is_disabled = 0;
    IF @n <> 2 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: okidači prošlih dana nisu oba uključena (' + CAST(@n AS nvarchar(10)) + N').'; END

    SET @kolone = N'';
    SELECT @kolone = @kolone + CASE WHEN @kolone = N'' THEN N'' ELSE N',' END + c.name
    FROM sys.columns c WHERE c.object_id = OBJECT_ID(N'planiranje.OP_vOsoblje') ORDER BY c.column_id;
    IF @kolone <> @ocekivano066 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: kolone OP_vOsoblje posle izmene: ' + @kolone; END
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_vOsoblje', N'@x int OUTPUT', @x = @n OUTPUT;
    SELECT @m = COUNT(*) FROM dbo.Delavci;
    IF @n <> @m BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_vOsoblje vraća ' + CAST(@n AS nvarchar(10)) + N' redova, Delavci ' + CAST(@m AS nvarchar(10)) + N'.'; END
    -- Nova kolona OJ je prazna (ništa se ne popunjava automatski).
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_OsobljePlan WHERE OJStanicaID IS NOT NULL', N'@x int OUTPUT', @x = @n OUTPUT;
    PRINT N'Info: radnika sa OJ: ' + CAST(@n AS nvarchar(10)) + N'.';

    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPlanDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Napomena, MaticnaStanicaID, Odsustvo)) FROM planiranje.OP_TurnusPlanDan;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPlanDanIstorija', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, PlanDanID, Radnja, Promenio, Uloga)) FROM planiranje.OP_TurnusPlanDanIstorija;
    INSERT #Broj SELECT N'POSLE', N'OP_Smena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, PlanDanID)) FROM planiranje.OP_Smena;
    INSERT #Broj SELECT N'POSLE', N'OP_OsobljePlan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, TurnusID, TurnusPomak, MaticnaStanicaID, Aktivan, Lekarski, PeriodicniIspit, Napomena)) FROM planiranje.OP_OsobljePlan;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPomakPromena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, OdDatuma, TurnusID, Pomak)) FROM planiranje.OP_TurnusPomakPromena;
    INSERT #Broj SELECT N'POSLE', N'OP_Stanice', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Aktivna)) FROM planiranje.OP_Stanice;
    SELECT @n = COUNT(*) FROM #Broj a JOIN #Broj p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela
    WHERE a.Faza = N'POSLE' AND (ISNULL(a.Redova, -1) <> ISNULL(p.Redova, -1) OR ISNULL(a.Kontrola, -1) <> ISNULL(p.Kontrola, -1));
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: postojeći podaci su se promenili (' + CAST(@n AS nvarchar(10)) + N' tabela).'; END
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_TurnusPeriodRadnik', N'@x int OUTPUT', @x = @n OUTPUT;
    INSERT #Broj VALUES (N'POSLE', N'OP_TurnusPeriodRadnik', @n, NULL);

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
        PRINT N'COMMIT – OP_066 upisana.';
    END
    ELSE
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROBA – ROLLBACK (provera prošla). Za upis postaviti @Commit = 1 (red INSERT #Cfg VALUES (1)).';
    END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    SET @poruka = N'OP_066 prekinuta, ROLLBACK: ' + ERROR_MESSAGE();
    RAISERROR(@poruka, 16, 1);
END CATCH
GO

/* ---------- Test okidača (posle COMMIT-a; izmena u transakciji koja se uvek poništava) ----------
   Pokušaj „bez promene“ (Napomena = Napomena) na jednom prošlom redu plana i jednoj prošloj smeni iz plana: okidač mora da odbije.
   U probi (@Commit = 0) okidači iz ove skripte nisu upisani, pa se test preskače. */
DECLARE @Commit2 bit, @id int, @ok1 bit, @ok2 bit, @ok3 bit;
SELECT @Commit2 = Potvrdi FROM #Cfg;
IF @Commit2 = 1
BEGIN
    SET @ok1 = 0; SET @ok2 = 0; SET @ok3 = 0;
    SET CONTEXT_INFO 0x00;
    SELECT TOP 1 @id = ID FROM planiranje.OP_TurnusPlanDan WHERE Datum < DATEADD(day, DATEDIFF(day, 0, GETDATE()), 0) ORDER BY Datum DESC;
    IF @id IS NULL SET @ok1 = 1;
    ELSE
    BEGIN
        BEGIN TRY
            BEGIN TRANSACTION;
            UPDATE planiranje.OP_TurnusPlanDan SET Napomena = Napomena WHERE ID = @id;
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            IF ERROR_MESSAGE() LIKE N'%TR_OP_TurnusPlanDan_ProsliDani%' OR ERROR_NUMBER() = 3609 SET @ok1 = 1;
        END CATCH
    END
    SET @id = NULL;
    SELECT TOP 1 @id = ID FROM planiranje.OP_Smena WHERE PlanDanID IS NOT NULL AND Datum < DATEADD(day, DATEDIFF(day, 0, GETDATE()), 0) ORDER BY Datum DESC;
    IF @id IS NULL SET @ok2 = 1;
    ELSE
    BEGIN
        BEGIN TRY
            BEGIN TRANSACTION;
            UPDATE planiranje.OP_Smena SET [Do] = DATEADD(minute, 1, [Do]) WHERE ID = @id;
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            IF ERROR_MESSAGE() LIKE N'%TR_OP_Smena_ProsliDani%' OR ERROR_NUMBER() = 3609 SET @ok2 = 1;
        END CATCH
    END
    -- Izuzetak za administratorsku skriptu propušta (izmena bez promene, poništena).
    SET @id = NULL;
    SELECT TOP 1 @id = ID FROM planiranje.OP_TurnusPlanDan WHERE Datum < DATEADD(day, DATEDIFF(day, 0, GETDATE()), 0) ORDER BY Datum DESC;
    BEGIN TRY
        BEGIN TRANSACTION;
        SET CONTEXT_INFO 0x4B50;
        UPDATE planiranje.OP_TurnusPlanDan SET Napomena = Napomena WHERE ID = @id;
        SET CONTEXT_INFO 0x00;
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        SET @ok3 = 1;
    END TRY
    BEGIN CATCH
        SET CONTEXT_INFO 0x00;
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    END CATCH
    PRINT N'Test okidača: prošli dan plana ' + CASE WHEN @ok1 = 1 THEN N'odbijen (u redu)' ELSE N'NIJE ODBIJEN – GREŠKA' END +
          N'; prošla smena iz plana ' + CASE WHEN @ok2 = 1 THEN N'odbijena (u redu)' ELSE N'NIJE ODBIJENA – GREŠKA' END +
          N'; izuzetak 0x4B50 ' + CASE WHEN @ok3 = 1 THEN N'propušta (u redu)' ELSE N'NE PROPUŠTA – GREŠKA' END + N'.';
END
ELSE PRINT N'Test okidača: preskočen u probi (okidači se upisuju tek COMMIT-om).';
GO
