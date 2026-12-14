/* =====================================================================
   OP_067 – Brisanje svih generisanih turnusa radnika (KP-26-12-14-Turnusi minimum i brisanje plana)

   Korisnik želi da generisanje plana radnika pokrene od nule. Briše se SVE što je generisano ili podešeno za plan radnika,
   UKLJUČUJUĆI prošle dane i potvrđene smene:
     c1. planiranje.OP_Smena                 – redovi sa PlanDanID IS NOT NULL i redovi sa Izvor = 'TURNUS' (i stari bez PlanDanID);
     c2. planiranje.OP_TurnusPlanDanIstorija – svi redovi;
     c3. planiranje.OP_TurnusPlanDan         – svi redovi (i prošli i potvrđeni);
     c4. planiranje.OP_TurnusPomakPromena    – svi redovi (izmene turnusa / pomaka od datuma);
     c5. planiranje.OP_TurnusPeriodRadnik    – svi redovi (pomeranja bloka kod kuće);
     c6. planiranje.OP_TurnusStanica         – svi redovi (datum početka po stanici – automatska dopuna tada ništa ne generiše
                                               dok korisnik ne pokrene Generisanje);
     c7. druge tabele sa FK na OP_TurnusPlanDan – u bazi je samo FK_OP_Smena_PlanDan (OP_Smena, korak c1); ako se pojavi druga,
                                               skripta staje bez ikakve izmene (treba je dodati ovde).
     d.  OP_OsobljePlan.TurnusPomak = NULL   (TurnusID ostaje).
   NE briše se i NE menja (proverava se brojem redova i kontrolnim zbirom pre i posle):
     pravila i šabloni (OP_TurnusPraviloMesec, OP_TurnusPraviloDan, OP_TurnusOgranicenje, OP_TurnusOgranicenjeVeza, OP_Turnus,
     OP_TurnusStavka, OP_TurnusKorak), dodela turnusa (OP_OsobljePlan.TurnusID i sve ostale kolone osim TurnusPomak), odsustva
     (OP_Odsustvo, OP_OdsustvoIstorija, kadrovska: dbo.Bolovanje, dbo.DopustStavke, dbo.EvidencijaZahteva), ručne smene
     (OP_Smena sa Izvor <> 'TURNUS' i bez PlanDanID) i istorija izmena turnusa OP_TurnusPomakPromenaIstorija (dnevnik; nije na spisku).

   Redosled: a) pregled (broj redova po tabeli koja se briše) → BEGIN TRANSACTION → b) rezervne kopije SELECT INTO
   planiranje.<tabela>_bak_<yyyyMMdd_HHmm> (samo redovi koji se brišu / menjaju; OP_OsobljePlan cela) → c) SET CONTEXT_INFO 0x4B50
   (okidači OP_066 propuštaju prošle dane), brisanje redom zbog FK, tačno redova iz rezervne kopije (WHERE ključ IN kopija) →
   d) TurnusPomak = NULL → e) SET CONTEXT_INFO 0x (i u CATCH) → f) posle: broj redova (mora biti 0) i kontrolni zbir onoga što
   ne sme da se menja → COMMIT samo uz @Commit = 1 i bez greške provere, inače ROLLBACK.

   Pravila: SQL Server 2008 R2, nivo kompatibilnosti 80 (bez THROW, IIF, CONCAT, FORMAT, APPLY). Bez DROP TABLE.
   Idempotentna: posle COMMIT-a ponovno pokretanje ne nalazi ništa za brisanje i ne pravi nove kopije.

   Pokretanje (@Commit je red „INSERT #Cfg VALUES (0); -- POTVRDI“ ispod):
     0 = proba: sve se izvrši i proveri, pa ROLLBACK (podrazumevano; rezervne kopije se tada takođe poništavaju)
     1 = COMMIT, samo ako su sve provere prošle
   Iz PowerShell-a: Pokreni-OpSql.ps1 -Fajl OP_067_Brisanje_plana_turnusa.sql [-Potvrdi]
   (izlaz u OP_067_Brisanje_plana_turnusa.proba.log / .log). Posle: OP_004_Provera.sql.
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

DECLARE @n int, @greske int, @poruka nvarchar(2048), @sql nvarchar(max), @sufiks nvarchar(20), @kopije nvarchar(max), @t nvarchar(128);
SET @greske = 0;
SET @kopije = N'';
SET @sufiks = N'_bak_' + CONVERT(nchar(8), GETDATE(), 112) + N'_' + REPLACE(CONVERT(nchar(5), GETDATE(), 108), N':', N'');

PRINT N'=== OP_067 | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';

/* ---------- Preduslovi ---------- */
IF OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_TurnusPlanDanIstorija', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_Smena', N'U') IS NULL OR COL_LENGTH(N'planiranje.OP_Smena', N'PlanDanID') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TurnusPomakPromena', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_TurnusPeriodRadnik', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TurnusStanica', N'U') IS NULL OR COL_LENGTH(N'planiranje.OP_OsobljePlan', N'TurnusPomak') IS NULL
BEGIN
    RAISERROR(N'OP_067: nedostaju tabele plana turnusa (OP_062–OP_066). Ništa nije menjano.', 16, 1);
    RETURN;
END

-- c7: FK na OP_TurnusPlanDan osim FK_OP_Smena_PlanDan – skripta ih ne zna da obriše, pa staje.
SELECT @n = COUNT(*) FROM sys.foreign_keys fk
WHERE fk.referenced_object_id = OBJECT_ID(N'planiranje.OP_TurnusPlanDan') AND fk.parent_object_id <> OBJECT_ID(N'planiranje.OP_Smena');
DECLARE @fk int;
SELECT @fk = COUNT(*) FROM sys.foreign_keys WHERE referenced_object_id = OBJECT_ID(N'planiranje.OP_TurnusPlanDan');
PRINT N'FK na OP_TurnusPlanDan: ' + CAST(@fk AS nvarchar(10)) + N' (FK_OP_Smena_PlanDan iz OP_Smena briše korak c1; drugih: ' + CAST(@n AS nvarchar(10)) + N').';
IF @n > 0
BEGIN
    SELECT OBJECT_SCHEMA_NAME(fk.parent_object_id) + N'.' + OBJECT_NAME(fk.parent_object_id) AS Tabela, fk.name AS FK
    FROM sys.foreign_keys fk WHERE fk.referenced_object_id = OBJECT_ID(N'planiranje.OP_TurnusPlanDan') AND fk.parent_object_id <> OBJECT_ID(N'planiranje.OP_Smena');
    RAISERROR(N'OP_067: postoji FK na OP_TurnusPlanDan iz tabele koju skripta ne briše (spisak iznad). Ništa nije menjano.', 16, 1);
    RETURN;
END

/* ---------- Ključevi redova koji se brišu ---------- */
CREATE TABLE #Smena (ID int NOT NULL PRIMARY KEY);
CREATE TABLE #Istorija (ID int NOT NULL PRIMARY KEY);
CREATE TABLE #Plan (ID int NOT NULL PRIMARY KEY);
CREATE TABLE #Pomak (ID int NOT NULL PRIMARY KEY);
CREATE TABLE #Period (ID int NOT NULL PRIMARY KEY);
CREATE TABLE #Stanica (MaticnaStanicaID int NOT NULL PRIMARY KEY);
CREATE TABLE #Osoblje (DeSifra int NOT NULL PRIMARY KEY);
INSERT #Smena SELECT ID FROM planiranje.OP_Smena WHERE PlanDanID IS NOT NULL OR Izvor = N'TURNUS';
INSERT #Istorija SELECT ID FROM planiranje.OP_TurnusPlanDanIstorija;
INSERT #Plan SELECT ID FROM planiranje.OP_TurnusPlanDan;
INSERT #Pomak SELECT ID FROM planiranje.OP_TurnusPomakPromena;
INSERT #Period SELECT ID FROM planiranje.OP_TurnusPeriodRadnik;
INSERT #Stanica SELECT MaticnaStanicaID FROM planiranje.OP_TurnusStanica;
INSERT #Osoblje SELECT DeSifra FROM planiranje.OP_OsobljePlan WHERE TurnusPomak IS NOT NULL;

/* ---------- a) Pregled pre brisanja ---------- */
CREATE TABLE #Pregled (RB int NOT NULL, Tabela nvarchar(100) COLLATE DATABASE_DEFAULT NOT NULL, Uslov nvarchar(200) COLLATE DATABASE_DEFAULT NOT NULL,
                       Pre int NULL, Kopija nvarchar(200) COLLATE DATABASE_DEFAULT NULL, KopijaRedova int NULL, Obrisano int NULL, Posle int NULL);
INSERT #Pregled (RB, Tabela, Uslov, Pre) SELECT 1, N'OP_Smena', N'PlanDanID IS NOT NULL OR Izvor = TURNUS', COUNT(*) FROM #Smena;
INSERT #Pregled (RB, Tabela, Uslov, Pre) SELECT 2, N'OP_TurnusPlanDanIstorija', N'svi redovi', COUNT(*) FROM #Istorija;
INSERT #Pregled (RB, Tabela, Uslov, Pre) SELECT 3, N'OP_TurnusPlanDan', N'svi redovi (i prošli i potvrđeni)', COUNT(*) FROM #Plan;
INSERT #Pregled (RB, Tabela, Uslov, Pre) SELECT 4, N'OP_TurnusPomakPromena', N'svi redovi', COUNT(*) FROM #Pomak;
INSERT #Pregled (RB, Tabela, Uslov, Pre) SELECT 5, N'OP_TurnusPeriodRadnik', N'svi redovi', COUNT(*) FROM #Period;
INSERT #Pregled (RB, Tabela, Uslov, Pre) SELECT 6, N'OP_TurnusStanica', N'svi redovi', COUNT(*) FROM #Stanica;
INSERT #Pregled (RB, Tabela, Uslov, Pre) SELECT 7, N'OP_OsobljePlan', N'TurnusPomak IS NOT NULL → NULL (UPDATE)', COUNT(*) FROM #Osoblje;
PRINT N'a) Pregled pre brisanja:';
SELECT N'a) PREGLED' AS Faza, RB, Tabela, Uslov, Pre AS Redova FROM #Pregled ORDER BY RB;
SELECT N'a) PLAN PO STANJU' AS Faza,
       SUM(CASE WHEN Datum < DATEADD(day, DATEDIFF(day, 0, GETDATE()), 0) THEN 1 ELSE 0 END) AS ProsliDani,
       SUM(CASE WHEN Status = 'V' THEN 1 ELSE 0 END) AS Potvrdjeni, SUM(CASE WHEN Status = 'X' THEN 1 ELSE 0 END) AS Otkazani,
       SUM(CASE WHEN PromenioUloga IN ('P', 'R') THEN 1 ELSE 0 END) AS RucnoMenjani, COUNT(DISTINCT DeSifra) AS Radnika,
       MIN(Datum) AS PrviDan, MAX(Datum) AS PoslednjiDan
FROM planiranje.OP_TurnusPlanDan;

/* ---------- Stanje pre: ono što ne sme da se promeni ---------- */
CREATE TABLE #Broj (Faza nvarchar(10) COLLATE DATABASE_DEFAULT NOT NULL, Tabela nvarchar(100) COLLATE DATABASE_DEFAULT NOT NULL, Redova int NULL, Kontrola int NULL);
DECLARE @snimak nvarchar(max);
SET @snimak = N'
INSERT #Broj SELECT @f, N''OP_TurnusPraviloMesec'', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPraviloMesec;
INSERT #Broj SELECT @f, N''OP_TurnusPraviloDan'', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPraviloDan;
INSERT #Broj SELECT @f, N''OP_TurnusOgranicenje'', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusOgranicenje;
INSERT #Broj SELECT @f, N''OP_TurnusOgranicenjeVeza'', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusOgranicenjeVeza;
INSERT #Broj SELECT @f, N''OP_Turnus'', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Turnus;
INSERT #Broj SELECT @f, N''OP_TurnusStavka'', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusStavka;
INSERT #Broj SELECT @f, N''OP_TurnusKorak'', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusKorak;
INSERT #Broj SELECT @f, N''OP_TurnusPomakPromenaIstorija'', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPomakPromenaIstorija;
INSERT #Broj SELECT @f, N''OP_OsobljePlan.TurnusID'', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, TurnusID)) FROM planiranje.OP_OsobljePlan;
INSERT #Broj SELECT @f, N''OP_OsobljePlan (ostale kolone)'', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, MaticnaStanicaID, UPlaniranju, Napomena, Izmenio, Auto,
       SamoDomicilna, Lekarski, PeriodicniIspit, Skolovanje, Aktivan, Masinovodja, PregledacKola, Vozovodja, Manevrista, PomocnikMasinovodje,
       MasinovodjaManevre, Teren, TerenStanicaID, TurnusID, OJStanicaID, SamoPregled)) FROM planiranje.OP_OsobljePlan;
INSERT #Broj SELECT @f, N''OP_Odsustvo'', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Odsustvo;
INSERT #Broj SELECT @f, N''OP_OdsustvoIstorija'', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_OdsustvoIstorija;
INSERT #Broj SELECT @f, N''OP_Smena ručne (Izvor <> TURNUS, bez PlanDanID)'', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Smena
       WHERE PlanDanID IS NULL AND ISNULL(Izvor, N'''') <> N''TURNUS'';
INSERT #Broj SELECT @f, N''dbo.Bolovanje'', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM dbo.Bolovanje;
INSERT #Broj SELECT @f, N''dbo.DopustStavke'', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM dbo.DopustStavke;
INSERT #Broj SELECT @f, N''dbo.EvidencijaZahteva'', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM dbo.EvidencijaZahteva;
INSERT #Broj SELECT @f, N''OP_vOdsustvoPlan'', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(Izvor, IzvorID, DeSifra, Kod, [Od], [Do], Potvrdjeno)) FROM planiranje.OP_vOdsustvoPlan;';
EXEC sp_executesql @snimak, N'@f nvarchar(10)', @f = N'PRE';

BEGIN TRY
    BEGIN TRANSACTION;

    /* ---------- b) Rezervne kopije (samo tabele u kojima ima šta da se briše / menja) ---------- */
    DECLARE @spisak TABLE (RB int NOT NULL, Tabela nvarchar(100) NOT NULL, Kljuc nvarchar(30) NOT NULL, Privremena nvarchar(30) NOT NULL);
    INSERT @spisak VALUES (1, N'OP_Smena', N'ID', N'#Smena');
    INSERT @spisak VALUES (2, N'OP_TurnusPlanDanIstorija', N'ID', N'#Istorija');
    INSERT @spisak VALUES (3, N'OP_TurnusPlanDan', N'ID', N'#Plan');
    INSERT @spisak VALUES (4, N'OP_TurnusPomakPromena', N'ID', N'#Pomak');
    INSERT @spisak VALUES (5, N'OP_TurnusPeriodRadnik', N'ID', N'#Period');
    INSERT @spisak VALUES (6, N'OP_TurnusStanica', N'MaticnaStanicaID', N'#Stanica');
    INSERT @spisak VALUES (7, N'OP_OsobljePlan', N'DeSifra', N'');

    DECLARE @rb int, @kljuc nvarchar(30), @priv nvarchar(30), @kopija nvarchar(200), @pre int;
    SET @rb = 0;
    WHILE 1 = 1
    BEGIN
        SELECT TOP 1 @rb = s.RB, @t = s.Tabela, @kljuc = s.Kljuc, @priv = s.Privremena, @pre = p.Pre
        FROM @spisak s JOIN #Pregled p ON p.RB = s.RB WHERE s.RB > @rb ORDER BY s.RB;
        IF @@ROWCOUNT = 0 BREAK;
        IF @pre = 0 CONTINUE;
        SET @kopija = @t + @sufiks;
        IF OBJECT_ID(N'planiranje.' + @kopija, N'U') IS NOT NULL
        BEGIN
            SET @poruka = N'OP_067: rezervna kopija planiranje.' + @kopija + N' već postoji – pokrenite ponovo za minut.';
            RAISERROR(@poruka, 16, 1);
        END
        -- OP_OsobljePlan: cela tabela (UPDATE TurnusPomak); ostale: tačno redovi koji se brišu.
        SET @sql = N'SELECT * INTO planiranje.' + QUOTENAME(@kopija) + N' FROM planiranje.' + QUOTENAME(@t) +
                   CASE WHEN @priv = N'' THEN N'' ELSE N' WHERE ' + QUOTENAME(@kljuc) + N' IN (SELECT ' + QUOTENAME(@kljuc) + N' FROM ' + @priv + N')' END + N';
                    SELECT @x = COUNT(*) FROM planiranje.' + QUOTENAME(@kopija) + N';';
        EXEC sp_executesql @sql, N'@x int OUTPUT', @x = @n OUTPUT;
        UPDATE #Pregled SET Kopija = N'planiranje.' + @kopija, KopijaRedova = @n WHERE RB = @rb;
        IF (@priv <> N'' AND @n <> @pre) OR (@priv = N'' AND @n < @pre)
        BEGIN
            SET @greske = @greske + 1;
            PRINT N'GREŠKA: kopija ' + @kopija + N' ima ' + CAST(@n AS nvarchar(10)) + N' redova, očekivano ' + CAST(@pre AS nvarchar(10)) + N'.';
        END
        SET @kopije = @kopije + N'planiranje.' + @kopija + N' (' + CAST(@n AS nvarchar(10)) + N'); ';
    END
    PRINT N'b) Rezervne kopije: ' + CASE WHEN @kopije = N'' THEN N'nijedna (nema šta da se briše)' ELSE @kopije END;
    IF @greske > 0 RAISERROR(N'OP_067: rezervna kopija nije potpuna – ništa se ne briše.', 16, 1);

    /* ---------- c) Brisanje (okidači OP_066 propuštaju prošle dane samo uz CONTEXT_INFO 0x4B50) ---------- */
    SET CONTEXT_INFO 0x4B50;

    DELETE s FROM planiranje.OP_Smena s WHERE s.ID IN (SELECT ID FROM #Smena);
    UPDATE #Pregled SET Obrisano = @@ROWCOUNT WHERE RB = 1;
    DELETE h FROM planiranje.OP_TurnusPlanDanIstorija h WHERE h.ID IN (SELECT ID FROM #Istorija);
    UPDATE #Pregled SET Obrisano = @@ROWCOUNT WHERE RB = 2;
    DELETE p FROM planiranje.OP_TurnusPlanDan p WHERE p.ID IN (SELECT ID FROM #Plan);
    UPDATE #Pregled SET Obrisano = @@ROWCOUNT WHERE RB = 3;
    DELETE x FROM planiranje.OP_TurnusPomakPromena x WHERE x.ID IN (SELECT ID FROM #Pomak);
    UPDATE #Pregled SET Obrisano = @@ROWCOUNT WHERE RB = 4;
    DELETE x FROM planiranje.OP_TurnusPeriodRadnik x WHERE x.ID IN (SELECT ID FROM #Period);
    UPDATE #Pregled SET Obrisano = @@ROWCOUNT WHERE RB = 5;
    DELETE x FROM planiranje.OP_TurnusStanica x WHERE x.MaticnaStanicaID IN (SELECT MaticnaStanicaID FROM #Stanica);
    UPDATE #Pregled SET Obrisano = @@ROWCOUNT WHERE RB = 6;

    /* ---------- d) Pomak turnusa (TurnusID ostaje) ---------- */
    UPDATE o SET TurnusPomak = NULL FROM planiranje.OP_OsobljePlan o WHERE o.DeSifra IN (SELECT DeSifra FROM #Osoblje) AND o.TurnusPomak IS NOT NULL;
    UPDATE #Pregled SET Obrisano = @@ROWCOUNT WHERE RB = 7;

    /* ---------- e) Izuzetak okidača se odmah vraća ---------- */
    SET CONTEXT_INFO 0x;

    /* ---------- f) Posle: broj redova (mora biti 0) i nepromenjeni podaci ---------- */
    UPDATE #Pregled SET Posle = (SELECT COUNT(*) FROM planiranje.OP_Smena WHERE PlanDanID IS NOT NULL OR Izvor = N'TURNUS') WHERE RB = 1;
    UPDATE #Pregled SET Posle = (SELECT COUNT(*) FROM planiranje.OP_TurnusPlanDanIstorija) WHERE RB = 2;
    UPDATE #Pregled SET Posle = (SELECT COUNT(*) FROM planiranje.OP_TurnusPlanDan) WHERE RB = 3;
    UPDATE #Pregled SET Posle = (SELECT COUNT(*) FROM planiranje.OP_TurnusPomakPromena) WHERE RB = 4;
    UPDATE #Pregled SET Posle = (SELECT COUNT(*) FROM planiranje.OP_TurnusPeriodRadnik) WHERE RB = 5;
    UPDATE #Pregled SET Posle = (SELECT COUNT(*) FROM planiranje.OP_TurnusStanica) WHERE RB = 6;
    UPDATE #Pregled SET Posle = (SELECT COUNT(*) FROM planiranje.OP_OsobljePlan WHERE TurnusPomak IS NOT NULL) WHERE RB = 7;
    SELECT N'f) POSLE' AS Faza, RB, Tabela, Pre, Kopija, KopijaRedova, Obrisano, Posle FROM #Pregled ORDER BY RB;
    SELECT @n = COUNT(*) FROM #Pregled WHERE Posle <> 0 OR ISNULL(Obrisano, 0) <> Pre;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: posle brisanja nisu sve tabele prazne ili broj obrisanih nije jednak pregledu (' + CAST(@n AS nvarchar(10)) + N').'; END

    EXEC sp_executesql @snimak, N'@f nvarchar(10)', @f = N'POSLE';

    SELECT N'f) NEPROMENJENO' AS Faza, a.Tabela, a.Redova AS RedovaPre, b.Redova AS RedovaPosle, a.Kontrola AS ZbirPre, b.Kontrola AS ZbirPosle,
           CASE WHEN a.Redova = b.Redova AND ISNULL(a.Kontrola, 0) = ISNULL(b.Kontrola, 0) THEN N'isto' ELSE N'PROMENJENO' END AS Stanje
    FROM #Broj a JOIN #Broj b ON b.Tabela = a.Tabela AND b.Faza = N'POSLE' WHERE a.Faza = N'PRE' ORDER BY a.Tabela;
    SELECT @n = COUNT(*) FROM #Broj a JOIN #Broj b ON b.Tabela = a.Tabela AND b.Faza = N'POSLE'
    WHERE a.Faza = N'PRE' AND (a.Redova <> b.Redova OR ISNULL(a.Kontrola, 0) <> ISNULL(b.Kontrola, 0));
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: promenjeno je nešto što ne sme (' + CAST(@n AS nvarchar(10)) + N' tabela, spisak iznad).'; END
    SELECT @n = COUNT(*) FROM planiranje.OP_OsobljePlan WHERE TurnusPomak IS NOT NULL;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: ostalo je ' + CAST(@n AS nvarchar(10)) + N' radnika sa TurnusPomak.'; END

    IF @greske = 0 AND @Commit = 1
    BEGIN
        COMMIT TRANSACTION;
        PRINT N'COMMIT – OP_067 upisana (' + CONVERT(nvarchar(19), GETDATE(), 120) + N'). Rezervne kopije: ' + CASE WHEN @kopije = N'' THEN N'nijedna' ELSE @kopije END;
    END
    ELSE
    BEGIN
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        IF @greske = 0 PRINT N'PROBA – ROLLBACK (provera prošla)';
        ELSE PRINT N'ROLLBACK – provera NIJE prošla (' + CAST(@greske AS nvarchar(10)) + N' grešaka)';
    END
END TRY
BEGIN CATCH
    SET CONTEXT_INFO 0x;
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    SET @poruka = N'OP_067 – GREŠKA, ROLLBACK (ništa nije menjano): ' + ERROR_MESSAGE() + N' (broj ' + CAST(ERROR_NUMBER() AS nvarchar(10)) + N', red ' + CAST(ERROR_LINE() AS nvarchar(10)) + N')';
    PRINT @poruka;
    RAISERROR(@poruka, 16, 1);
END CATCH
SET CONTEXT_INFO 0x;
GO
