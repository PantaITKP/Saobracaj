/* =====================================================================
   OP_077_Turnus_odmor_iz_nocne_i_OJ.sql
   Odmor iz noćne (tip R) i generisanje plana turnusa po matičnoj stanici ili po OJ (KP-26-12-15).

   1. Rezervne kopije: planiranje.bkp_OP077_TurnusPraviloDan (pravila „Slobodan dan iz noćne“ pre izmene) i
      planiranje.bkp_OP077_TurnusStanica (cela tabela). Prave se samo prvi put.
   2. Tip R (odmor iz noćne): CK_OP_TurnusPraviloDan_Tip i CK_OP_TurnusPlanDan_Tip dobijaju R.
   3. Postojeće pravilo „Slobodan dan iz noćne“ (Tip O) postaje Tip R: Smena 0, bez početka i trajanja (ceo dan), BrojDana 1.
      Naziv i Aktivan ostaju (pravilo se ne briše).
   4. CK_OP_TurnusPraviloDan_Odmor: R = bez početka i trajanja, BrojDana 1, Smena 0.
   5. OP_TurnusStanica: kolona Vrsta char(1) NOT NULL ('M' = matična stanica, 'O' = OJ; postojeći redovi 'M'),
      CHECK, primarni ključ (Vrsta, MaticnaStanicaID). Datum početka se pamti po grupi.
   6. OP_OsobljePlan.TurnusGrupa char(1) NULL: grupa u kojoj je radnik poslednji put generisan (NULL = matična).
   7. OP_TurnusPlanDan.OJStanicaID int NULL (FK → OP_Stanice): OJ radnika u trenutku generisanja (Pregled po OJ).
   8. OP_fSmenaTekst: R → „Odm. noć“.
   Postojeći plan (OP_TurnusPlanDan, OP_Smena), turnusi, stavke, osoblje i datumi početka se NE menjaju
   (broj redova i kontrolni zbir pre i posle).

   Pravila: SQL Server 2008 R2, nivo kompatibilnosti 80 (bez APPLY, THROW, IIF, CONCAT, FORMAT).
   Bez brisanja tabela, kolona i podataka. Može da se pokrene više puta.

   Pokretanje (@Commit je red „INSERT #Cfg VALUES (0); -- POTVRDI“ ispod):
     0 = proba: sve se izvrši i proveri, pa ROLLBACK (podrazumevano)
     1 = COMMIT, samo ako su sve provere prošle
   Iz PowerShell-a: Pokreni-OpSql.ps1 -Fajl OP_077_Turnus_odmor_iz_nocne_i_OJ.sql [-Potvrdi]
   (izlaz u .proba.log / .log). Posle: OP_004_Provera.sql (provere 53, 57, 61).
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

DECLARE @n int, @greske int, @poruka nvarchar(2048), @sql nvarchar(max);
SET @greske = 0;

PRINT N'=== OP_077 | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';

/* ---------- Preduslovi: OP_062 (plan), OP_066 (OJ) ---------- */
IF OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TurnusStanica', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TurnusPraviloDan', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_fSmenaTekst', N'FN') IS NULL
   OR COL_LENGTH(N'planiranje.OP_OsobljePlan', N'OJStanicaID') IS NULL
BEGIN
    RAISERROR(N'OP_077: nedostaju plan turnusa (OP_062) ili OJ radnika (OP_066). Ništa nije menjano.', 16, 1);
    RETURN;
END

/* ---------- Stanje pre (podaci se ne smeju promeniti) ---------- */
CREATE TABLE #Broj (Faza nvarchar(10) COLLATE DATABASE_DEFAULT NOT NULL, Tabela nvarchar(100) COLLATE DATABASE_DEFAULT NOT NULL, Redova int NULL, Kontrola int NULL);
INSERT #Broj SELECT N'PRE', N'OP_TurnusPlanDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Napomena, MaticnaStanicaID, Odsustvo)) FROM planiranje.OP_TurnusPlanDan;
INSERT #Broj SELECT N'PRE', N'OP_TurnusPlanDanIstorija', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, PlanDanID, Radnja, Promenio, Uloga)) FROM planiranje.OP_TurnusPlanDanIstorija;
INSERT #Broj SELECT N'PRE', N'OP_Smena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, PlanDanID)) FROM planiranje.OP_Smena;
INSERT #Broj SELECT N'PRE', N'OP_OsobljePlan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, TurnusID, TurnusPomak, MaticnaStanicaID, OJStanicaID, Aktivan, Lekarski, PeriodicniIspit)) FROM planiranje.OP_OsobljePlan;
INSERT #Broj SELECT N'PRE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Aktivan, MesecPraviloID, Obrazac)) FROM planiranje.OP_Turnus;
INSERT #Broj SELECT N'PRE', N'OP_TurnusStavka', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusStavka;
INSERT #Broj SELECT N'PRE', N'OP_TurnusStanica', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(MaticnaStanicaID, DatumPocetka, Izmenio, DatumIzmene)) FROM planiranje.OP_TurnusStanica;
INSERT #Broj SELECT N'PRE', N'OP_TurnusPraviloDan (osim iz noćne)', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Tip, Pocetak, TrajanjeH, BrojDana, Smena, Aktivan, VarijantaAID, VarijantaBID, Podrazumevana))
FROM planiranje.OP_TurnusPraviloDan WHERE NOT (Tip IN ('O', 'R') AND Naziv LIKE N'Slobodan dan iz no%');
SELECT Faza, Tabela, Redova, Kontrola FROM #Broj;
SELECT N'Pre' AS Faza, ID, Naziv, Tip, Pocetak, TrajanjeH, BrojDana, Smena, Aktivan FROM planiranje.OP_TurnusPraviloDan WHERE Naziv LIKE N'Slobodan dan iz no%' OR Tip = 'R';

BEGIN TRY
    BEGIN TRANSACTION;

    /* ================= 1. Rezervne kopije ================= */
    IF OBJECT_ID(N'planiranje.bkp_OP077_TurnusPraviloDan', N'U') IS NULL
    BEGIN
        EXEC (N'SELECT * INTO planiranje.bkp_OP077_TurnusPraviloDan FROM planiranje.OP_TurnusPraviloDan WHERE Naziv LIKE N''Slobodan dan iz no%'' OR Tip = ''R''');
        PRINT N'1. Rezervna kopija planiranje.bkp_OP077_TurnusPraviloDan napravljena.';
    END
    ELSE PRINT N'1. planiranje.bkp_OP077_TurnusPraviloDan već postoji (nije menjana).';
    IF OBJECT_ID(N'planiranje.bkp_OP077_TurnusStanica', N'U') IS NULL
    BEGIN
        EXEC (N'SELECT * INTO planiranje.bkp_OP077_TurnusStanica FROM planiranje.OP_TurnusStanica');
        PRINT N'1. Rezervna kopija planiranje.bkp_OP077_TurnusStanica napravljena.';
    END
    ELSE PRINT N'1. planiranje.bkp_OP077_TurnusStanica već postoji (nije menjana).';

    /* ================= 2. Tip R u CHECK ograničenjima ================= */
    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'planiranje.OP_TurnusPraviloDan')
                   AND name = N'CK_OP_TurnusPraviloDan_Tip' AND definition LIKE N'%''R''%')
    BEGIN
        IF OBJECT_ID(N'planiranje.CK_OP_TurnusPraviloDan_Tip', N'C') IS NOT NULL
            EXEC (N'ALTER TABLE planiranje.OP_TurnusPraviloDan DROP CONSTRAINT CK_OP_TurnusPraviloDan_Tip');
        EXEC (N'ALTER TABLE planiranje.OP_TurnusPraviloDan WITH CHECK ADD CONSTRAINT CK_OP_TurnusPraviloDan_Tip CHECK (Tip IN (''D'', ''N'', ''I'', ''S'', ''K'', ''O'', ''R''))');
        PRINT N'2. CK_OP_TurnusPraviloDan_Tip: dodat R.';
    END
    ELSE PRINT N'2. CK_OP_TurnusPraviloDan_Tip već ima R.';
    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'planiranje.OP_TurnusPlanDan')
                   AND name = N'CK_OP_TurnusPlanDan_Tip' AND definition LIKE N'%''R''%')
    BEGIN
        IF OBJECT_ID(N'planiranje.CK_OP_TurnusPlanDan_Tip', N'C') IS NOT NULL
            EXEC (N'ALTER TABLE planiranje.OP_TurnusPlanDan DROP CONSTRAINT CK_OP_TurnusPlanDan_Tip');
        EXEC (N'ALTER TABLE planiranje.OP_TurnusPlanDan WITH CHECK ADD CONSTRAINT CK_OP_TurnusPlanDan_Tip CHECK (Tip IN (''D'', ''N'', ''S'', ''K'', ''O'', ''R''))');
        PRINT N'2. CK_OP_TurnusPlanDan_Tip: dodat R.';
    END
    ELSE PRINT N'2. CK_OP_TurnusPlanDan_Tip već ima R.';

    /* ================= 3. „Slobodan dan iz noćne“ → R ================= */
    EXEC sp_executesql N'UPDATE planiranje.OP_TurnusPraviloDan
        SET Tip = ''R'', Smena = 0, Pocetak = NULL, TrajanjeH = NULL, BrojDana = 1, Izmenio = N''OP_077'', DatumIzmene = GETDATE()
        WHERE Tip = ''O'' AND Naziv LIKE N''Slobodan dan iz no%'';
        SELECT @x = @@ROWCOUNT;', N'@x int OUTPUT', @x = @n OUTPUT;
    PRINT N'3. Pravilo „Slobodan dan iz noćne“ prebačeno u tip R: ' + CAST(@n AS nvarchar(10)) + N' red(a).';

    /* ================= 4. Pravilo R: ceo dan, bez smene ================= */
    IF OBJECT_ID(N'planiranje.CK_OP_TurnusPraviloDan_Odmor', N'C') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_TurnusPraviloDan WITH CHECK ADD CONSTRAINT CK_OP_TurnusPraviloDan_Odmor
                CHECK (Tip <> ''R'' OR (Pocetak IS NULL AND TrajanjeH IS NULL AND BrojDana = 1 AND Smena = 0))');
        PRINT N'4. CK_OP_TurnusPraviloDan_Odmor dodat.';
    END
    ELSE PRINT N'4. CK_OP_TurnusPraviloDan_Odmor već postoji.';

    /* ================= 5. OP_TurnusStanica.Vrsta i ključ (Vrsta, MaticnaStanicaID) ================= */
    IF COL_LENGTH(N'planiranje.OP_TurnusStanica', N'Vrsta') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_TurnusStanica ADD Vrsta char(1) NOT NULL CONSTRAINT DF_OP_TurnusStanica_Vrsta DEFAULT (''M'')');
        PRINT N'5. Kolona OP_TurnusStanica.Vrsta dodata (postojeći redovi = M).';
    END
    ELSE PRINT N'5. Kolona OP_TurnusStanica.Vrsta već postoji.';
    IF OBJECT_ID(N'planiranje.CK_OP_TurnusStanica_Vrsta', N'C') IS NULL
        EXEC (N'ALTER TABLE planiranje.OP_TurnusStanica WITH CHECK ADD CONSTRAINT CK_OP_TurnusStanica_Vrsta CHECK (Vrsta IN (''M'', ''O''))');
    -- Primarni ključ se menja samo ako još nije (Vrsta, MaticnaStanicaID).
    SELECT @n = COUNT(*) FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
    JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
    WHERE i.object_id = OBJECT_ID(N'planiranje.OP_TurnusStanica') AND i.is_primary_key = 1 AND c.name = N'Vrsta';
    IF @n = 0
    BEGIN
        IF OBJECT_ID(N'planiranje.PK_OP_TurnusStanica', N'PK') IS NOT NULL
            EXEC (N'ALTER TABLE planiranje.OP_TurnusStanica DROP CONSTRAINT PK_OP_TurnusStanica');
        EXEC (N'ALTER TABLE planiranje.OP_TurnusStanica ADD CONSTRAINT PK_OP_TurnusStanica PRIMARY KEY (Vrsta, MaticnaStanicaID)');
        PRINT N'5. PK_OP_TurnusStanica = (Vrsta, MaticnaStanicaID).';
    END
    ELSE PRINT N'5. PK_OP_TurnusStanica već sadrži Vrsta.';

    /* ================= 6. OP_OsobljePlan.TurnusGrupa ================= */
    IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'TurnusGrupa') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_OsobljePlan ADD TurnusGrupa char(1) NULL');
        PRINT N'6. Kolona OP_OsobljePlan.TurnusGrupa dodata (NULL = matična).';
    END
    ELSE PRINT N'6. Kolona OP_OsobljePlan.TurnusGrupa već postoji.';
    IF OBJECT_ID(N'planiranje.CK_OP_OsobljePlan_TurnusGrupa', N'C') IS NULL
        EXEC (N'ALTER TABLE planiranje.OP_OsobljePlan WITH CHECK ADD CONSTRAINT CK_OP_OsobljePlan_TurnusGrupa CHECK (TurnusGrupa IS NULL OR TurnusGrupa IN (''M'', ''O''))');

    /* ================= 7. OP_TurnusPlanDan.OJStanicaID ================= */
    IF COL_LENGTH(N'planiranje.OP_TurnusPlanDan', N'OJStanicaID') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_TurnusPlanDan ADD OJStanicaID int NULL');
        PRINT N'7. Kolona OP_TurnusPlanDan.OJStanicaID dodata (postojeći redovi NULL = trenutni OJ radnika).';
    END
    ELSE PRINT N'7. Kolona OP_TurnusPlanDan.OJStanicaID već postoji.';
    IF OBJECT_ID(N'planiranje.FK_OP_TurnusPlanDan_OJStanica', N'F') IS NULL
        EXEC (N'ALTER TABLE planiranje.OP_TurnusPlanDan WITH CHECK ADD CONSTRAINT FK_OP_TurnusPlanDan_OJStanica FOREIGN KEY (OJStanicaID) REFERENCES planiranje.OP_Stanice (ID)');

    /* ================= 8. Tekst smene: R ================= */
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
    -- OP_077: R = odmor iz noćne (dan posle noćne, neradni).
    RETURN CASE @Tip WHEN ''D'' THEN N''Dnevna'' WHEN ''N'' THEN N''Noćna'' WHEN ''S'' THEN N''Slobodan'' WHEN ''K'' THEN N''Kod kuće''
                     WHEN ''R'' THEN N''Odm. noć'' ELSE N''Ostalo'' END;
END');
    PRINT N'8. Funkcija OP_fSmenaTekst: R → „Odm. noć“.';

    /* ================= Provere ================= */
    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_TurnusPraviloDan_Tip' AND definition LIKE N'%''R''%')
       OR NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_TurnusPlanDan_Tip' AND definition LIKE N'%''R''%')
       OR OBJECT_ID(N'planiranje.CK_OP_TurnusPraviloDan_Odmor', N'C') IS NULL
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: CHECK ograničenja za tip R nisu postavljena.'; END
    -- I/O/K/S/N/D i dalje dozvoljeni (postojeća ograničenja nisu suzila postojeće tipove).
    IF EXISTS (SELECT 1 FROM sys.check_constraints c WHERE c.name IN (N'CK_OP_TurnusPraviloDan_Tip', N'CK_OP_TurnusPlanDan_Tip') AND c.is_not_trusted = 1)
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: CHECK tipa nije proveren nad postojećim redovima (is_not_trusted).'; END
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_TurnusPraviloDan WHERE Naziv LIKE N''Slobodan dan iz no%'' AND (Tip <> ''R'' OR Smena <> 0 OR Pocetak IS NOT NULL)',
                       N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: pravilo „Slobodan dan iz noćne“ nije tip R bez smene.'; END
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_TurnusStanica WHERE Vrsta <> ''M'' AND DatumIzmene < ''20261215''', N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: postojeći redovi OP_TurnusStanica nisu M.'; END
    SELECT @n = COUNT(*) FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
    JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
    WHERE i.object_id = OBJECT_ID(N'planiranje.OP_TurnusStanica') AND i.is_primary_key = 1 AND c.name IN (N'Vrsta', N'MaticnaStanicaID');
    IF @n <> 2 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: PK_OP_TurnusStanica nije (Vrsta, MaticnaStanicaID).'; END
    IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'TurnusGrupa') IS NULL OR COL_LENGTH(N'planiranje.OP_TurnusPlanDan', N'OJStanicaID') IS NULL
       OR OBJECT_ID(N'planiranje.FK_OP_TurnusPlanDan_OJStanica', N'F') IS NULL OR OBJECT_ID(N'planiranje.CK_OP_OsobljePlan_TurnusGrupa', N'C') IS NULL
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: nedostaje TurnusGrupa, OJStanicaID ili njihovo ograničenje.'; END
    EXEC sp_executesql N'SELECT @x = CASE WHEN planiranje.OP_fSmenaTekst(''R'', ''R'', NULL, ''P'', NULL, NULL) = N''Odm. noć''
                                            AND planiranje.OP_fSmenaTekst(''K'', ''K'', NULL, ''P'', NULL, NULL) = N''Kod kuće''
                                            AND planiranje.OP_fSmenaTekst(''N'', ''N'', NULL, ''P'', ''20261215 19:00'', ''20261216 07:00'') = N''N 19'' + NCHAR(8211) + N''07'' THEN 0 ELSE 1 END',
                       N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_fSmenaTekst ne daje očekivane tekstove.'; END
    -- Pravilo R mora odbiti vreme ili smenu (provera ograničenja u ugnježdenoj tački čuvanja).
    -- XACT_ABORT je za ovaj korak isključen, da odbijen INSERT ne poništi celu transakciju.
    SET XACT_ABORT OFF;
    SAVE TRANSACTION OP077_Test;
    BEGIN TRY
        EXEC (N'INSERT planiranje.OP_TurnusPraviloDan (Naziv, Tip, Pocetak, TrajanjeH, BrojDana, Smena, Aktivan, Izmenio) VALUES (N''OP_077 test'', ''R'', ''07:00'', 17, 1, 1, 0, N''OP_077'')');
        SET @greske = @greske + 1; PRINT N'GREŠKA: pravilo R sa vremenom i smenom je prihvaćeno.';
    END TRY
    BEGIN CATCH
        IF ERROR_MESSAGE() LIKE N'%CK_OP_TurnusPraviloDan_Odmor%' PRINT N'Provera: pravilo R sa vremenom i smenom odbijeno ograničenjem CK_OP_TurnusPraviloDan_Odmor (očekivano).';
        ELSE BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: test pravila R pao iz drugog razloga: ' + ERROR_MESSAGE(); END
    END CATCH
    IF XACT_STATE() = 1 ROLLBACK TRANSACTION OP077_Test;
    SET XACT_ABORT ON;
    IF XACT_STATE() <> 1 RAISERROR(N'Transakcija nije upotrebljiva posle testa pravila R.', 16, 1);

    -- Postojeći podaci nepromenjeni (broj redova i kontrolni zbir).
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPlanDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Napomena, MaticnaStanicaID, Odsustvo)) FROM planiranje.OP_TurnusPlanDan;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPlanDanIstorija', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, PlanDanID, Radnja, Promenio, Uloga)) FROM planiranje.OP_TurnusPlanDanIstorija;
    INSERT #Broj SELECT N'POSLE', N'OP_Smena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, PlanDanID)) FROM planiranje.OP_Smena;
    INSERT #Broj SELECT N'POSLE', N'OP_OsobljePlan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, TurnusID, TurnusPomak, MaticnaStanicaID, OJStanicaID, Aktivan, Lekarski, PeriodicniIspit)) FROM planiranje.OP_OsobljePlan;
    INSERT #Broj SELECT N'POSLE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Aktivan, MesecPraviloID, Obrazac)) FROM planiranje.OP_Turnus;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusStavka', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusStavka;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusStanica', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(MaticnaStanicaID, DatumPocetka, Izmenio, DatumIzmene)) FROM planiranje.OP_TurnusStanica;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPraviloDan (osim iz noćne)', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Tip, Pocetak, TrajanjeH, BrojDana, Smena, Aktivan, VarijantaAID, VarijantaBID, Podrazumevana))
    FROM planiranje.OP_TurnusPraviloDan WHERE NOT (Tip IN ('O', 'R') AND Naziv LIKE N'Slobodan dan iz no%');
    SELECT @n = COUNT(*) FROM #Broj a JOIN #Broj p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela
    WHERE a.Faza = N'POSLE' AND (ISNULL(a.Redova, -1) <> ISNULL(p.Redova, -1) OR ISNULL(a.Kontrola, -1) <> ISNULL(p.Kontrola, -1));
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: postojeći podaci su se promenili (' + CAST(@n AS nvarchar(10)) + N' tabela).'; END

    SELECT a.Tabela, p.Redova AS Pre, a.Redova AS Posle, CASE WHEN p.Kontrola IS NULL THEN N'' WHEN p.Kontrola = a.Kontrola THEN N'isti' ELSE N'RAZLIČIT' END AS KontrolniZbir
    FROM #Broj a LEFT JOIN #Broj p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela
    WHERE a.Faza = N'POSLE' ORDER BY a.Tabela;
    SELECT N'Posle' AS Faza, ID, Naziv, Tip, Pocetak, TrajanjeH, BrojDana, Smena, Aktivan FROM planiranje.OP_TurnusPraviloDan WHERE Naziv LIKE N'Slobodan dan iz no%' OR Tip = 'R';
    EXEC sp_executesql N'SELECT Vrsta, MaticnaStanicaID, DatumPocetka, Izmenio FROM planiranje.OP_TurnusStanica ORDER BY Vrsta, MaticnaStanicaID';
    -- Turnusi sa noćnom bez odmora iz noćne odmah posle (samo informacija; isto i OP_004, provera 61).
    EXEC sp_executesql N'SELECT t.ID AS TurnusID, t.Naziv AS Turnus, s.RB, p.Naziv AS Pravilo, N''noćna bez odmora iz noćne posle (info)'' AS Napomena
        FROM planiranje.OP_TurnusStavka s JOIN planiranje.OP_Turnus t ON t.ID = s.TurnusID JOIN planiranje.OP_TurnusPraviloDan p ON p.ID = s.PraviloDanID
        WHERE p.Tip = ''N'' AND ISNULL(s.JednomUPeriodu, 0) = 0
          AND NOT EXISTS (SELECT 1 FROM planiranje.OP_TurnusStavka s2 JOIN planiranje.OP_TurnusPraviloDan p2 ON p2.ID = s2.PraviloDanID
                          WHERE s2.TurnusID = s.TurnusID AND p2.Tip = ''R''
                            AND s2.RB = CASE WHEN s.RB = (SELECT MAX(x.RB) FROM planiranje.OP_TurnusStavka x WHERE x.TurnusID = s.TurnusID)
                                             THEN (SELECT MIN(x.RB) FROM planiranje.OP_TurnusStavka x WHERE x.TurnusID = s.TurnusID) ELSE s.RB + 1 END)
        ORDER BY t.Naziv, s.RB';

    IF @greske > 0
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROVERA PALA (' + CAST(@greske AS nvarchar(10)) + N' grešaka) – ROLLBACK. Ništa nije upisano.';
    END
    ELSE IF @Commit = 1
    BEGIN
        COMMIT TRANSACTION;
        PRINT N'COMMIT – OP_077 upisana.';
    END
    ELSE
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROBA – ROLLBACK (provera prošla). Za upis postaviti @Commit = 1 (red INSERT #Cfg VALUES (1)).';
    END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    SET @poruka = N'OP_077 prekinuta, ROLLBACK: ' + ERROR_MESSAGE();
    RAISERROR(@poruka, 16, 1);
END CATCH
GO
