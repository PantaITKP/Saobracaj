/* =====================================================================
   OP_084_Osoblje_kod_kuce_kalendar.sql
   Mobile 020 (B): „kod kuće“ po kalendaru – zaposleni je svakog meseca kod kuće istih dana (npr. 1.–10., 21.–kraj meseca, 26.–5. narednog).

   Pravi (postojeće tabele se NE menjaju – samo nove tabele):
   1. planiranje.OP_OsobljeKodKuce – kalendar po zaposlenom:
        DanOd 1–31, DanDo 1–31 ili NULL (= do kraja meseca); DanOd > DanDo = prelazak u sledeći mesec (26.–5.).
        Dan koji mesec nema (npr. 31.) znači poslednji dan tog meseca.
        VaziOd / VaziDo (NULL = bez kraja) – od kada kalendar važi; zatvaranje = VaziDo ili Aktivan = 0; redovi se ne brišu.
        PrviDanPosle – šta je prvi radni dan posle perioda (char(1), podrazumevano 'D' = dnevna; 'X' = nastavak turnusa od prve stavke).
   2. planiranje.OP_OsobljeKodKuceIstorija – stanje POSLE radnje (UNOS, IZMENA, ZATVARANJE), ko i kada.

   Rezervna kopija: nove tabele (postojeći podaci se ne menjaju) – kopija redova nije potrebna; kontrolni zbir plana pre i posle je u ispisu.
   Provere (sve moraju da prođu, inače ROLLBACK): objekti postoje; kontrolni zbir plana, smena, osoblja i izmena turnusa isti pre i posle;
   proba u tački čuvanja (samo 298): unos 1.–10., zatvaranje, istorija 2 reda; CHECK ograničenja uključena.

   Pravila: SQL Server 2008 R2, nivo kompatibilnosti 80 (bez TRY_CONVERT, IIF, THROW, CONCAT, OFFSET). dbo se samo čita.
   Bez DROP TABLE i bez brisanja podataka. Može da se pokrene više puta.
   Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_084_Osoblje_kod_kuce_kalendar.sql [-Potvrdi]  (0 = proba / ROLLBACK, 1 = COMMIT).
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ARITHABORT ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI   (@Commit: 0 = proba / ROLLBACK, 1 = COMMIT)
CREATE TABLE #Stanje (Faza nvarchar(10) NOT NULL, Tabela nvarchar(60) NOT NULL, Redova int NULL, Kontrola int NULL);
GO
DECLARE @Commit bit;
SELECT @Commit = Potvrdi FROM #Cfg;
PRINT N'=== OP_084 | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';
IF OBJECT_ID(N'planiranje.OP_OsobljePlan', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_TurnusPar', N'U') IS NULL
BEGIN
    RAISERROR(N'OP_084: nedostaju tabele plana turnusa (OP_077 / OP_081). Ništa nije menjano.', 16, 1);
    SET NOEXEC ON;
END
GO
INSERT #Stanje SELECT N'PRE', N'OP_TurnusPlanDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Odsustvo)) FROM planiranje.OP_TurnusPlanDan;
INSERT #Stanje SELECT N'PRE', N'OP_Smena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, PlanDanID)) FROM planiranje.OP_Smena;
INSERT #Stanje SELECT N'PRE', N'OP_OsobljePlan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, Aktivan, TurnusID, TurnusPomak, MaticnaStanicaID, OJStanicaID, TurnusGrupa)) FROM planiranje.OP_OsobljePlan;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusPomakPromena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, OdDatuma, TurnusID, Pomak)) FROM planiranje.OP_TurnusPomakPromena;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusPar', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPar;
GO
BEGIN TRANSACTION;
GO
/* ================= 1. Kalendar „kod kuće“ ================= */
IF OBJECT_ID(N'planiranje.OP_OsobljeKodKuce', N'U') IS NULL
BEGIN
    CREATE TABLE planiranje.OP_OsobljeKodKuce (
        ID           int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_OsobljeKodKuce PRIMARY KEY,
        DeSifra      int           NOT NULL CONSTRAINT FK_OP_OsobljeKodKuce_Osoblje REFERENCES planiranje.OP_OsobljePlan (DeSifra),
        DanOd        tinyint       NOT NULL CONSTRAINT CK_OP_OsobljeKodKuce_DanOd CHECK (DanOd BETWEEN 1 AND 31),
        -- NULL = do kraja meseca; DanDo < DanOd = prelazak u sledeći mesec.
        DanDo        tinyint       NULL CONSTRAINT CK_OP_OsobljeKodKuce_DanDo CHECK (DanDo IS NULL OR DanDo BETWEEN 1 AND 31),
        VaziOd       date          NOT NULL,
        VaziDo       date          NULL,
        -- Prvi radni dan posle perioda: 'D' = dnevna (podrazumevano), 'X' = turnus nastavlja od prve stavke.
        PrviDanPosle char(1)       NOT NULL CONSTRAINT DF_OP_OsobljeKodKuce_PrviDan DEFAULT ('D') CONSTRAINT CK_OP_OsobljeKodKuce_PrviDan CHECK (PrviDanPosle IN ('D', 'X')),
        Napomena     nvarchar(300) NULL,
        Aktivan      bit           NOT NULL CONSTRAINT DF_OP_OsobljeKodKuce_Aktivan DEFAULT (1),
        Kreirao      nvarchar(100) NOT NULL,
        Kreirano     datetime      NOT NULL CONSTRAINT DF_OP_OsobljeKodKuce_Kreirano DEFAULT (GETDATE()),
        Izmenio      nvarchar(100) NULL,
        DatumIzmene  datetime      NULL,
        CONSTRAINT CK_OP_OsobljeKodKuce_Vazi CHECK (VaziDo IS NULL OR VaziDo >= VaziOd),
        CONSTRAINT CK_OP_OsobljeKodKuce_Isti CHECK (DanDo IS NULL OR DanDo <> DanOd - 1));
    CREATE INDEX IX_OP_OsobljeKodKuce_DeSifra ON planiranje.OP_OsobljeKodKuce (DeSifra);
    PRINT N'1. Tabela planiranje.OP_OsobljeKodKuce napravljena.';
END
ELSE PRINT N'1. planiranje.OP_OsobljeKodKuce već postoji.';
IF OBJECT_ID(N'planiranje.OP_OsobljeKodKuceIstorija', N'U') IS NULL
BEGIN
    CREATE TABLE planiranje.OP_OsobljeKodKuceIstorija (
        ID           int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_OsobljeKodKuceIstorija PRIMARY KEY,
        KodKuceID    int           NOT NULL,
        DeSifra      int           NOT NULL,
        DanOd        tinyint       NOT NULL,
        DanDo        tinyint       NULL,
        VaziOd       date          NOT NULL,
        VaziDo       date          NULL,
        PrviDanPosle char(1)       NOT NULL,
        Napomena     nvarchar(300) NULL,
        Aktivan      bit           NOT NULL,
        -- Stanje POSLE radnje.
        Radnja       varchar(12)   NOT NULL CONSTRAINT CK_OP_OsobljeKodKuceIstorija_Radnja CHECK (Radnja IN ('UNOS', 'IZMENA', 'ZATVARANJE')),
        Razlog       nvarchar(300) NULL,
        Forma        nvarchar(60)  NULL,
        Promenio     nvarchar(100) NOT NULL,
        Promenjeno   datetime      NOT NULL CONSTRAINT DF_OP_OsobljeKodKuceIstorija_Promenjeno DEFAULT (GETDATE()));
    CREATE INDEX IX_OP_OsobljeKodKuceIstorija_KodKuce ON planiranje.OP_OsobljeKodKuceIstorija (KodKuceID);
    PRINT N'2. Tabela planiranje.OP_OsobljeKodKuceIstorija napravljena.';
END
ELSE PRINT N'2. planiranje.OP_OsobljeKodKuceIstorija već postoji.';
GO
IF @@TRANCOUNT = 0 SET NOEXEC ON;
GO
/* ================= Provere i proba (298) ================= */
DECLARE @Commit bit, @greske int, @n int, @m int, @poruka nvarchar(2048), @id int;
SELECT @Commit = Potvrdi FROM #Cfg;
SET @greske = 0;
BEGIN TRY
    SELECT @n = COUNT(*) FROM sys.objects WHERE schema_id = SCHEMA_ID(N'planiranje') AND name IN (N'OP_OsobljeKodKuce', N'OP_OsobljeKodKuceIstorija') AND type = 'U';
    PRINT N'Objekata OP_084: ' + CAST(@n AS nvarchar(10)) + N' (očekivano 2).';
    IF @n <> 2 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: nisu napravljeni svi objekti.'; END

    INSERT #Stanje SELECT N'POSLE', N'OP_TurnusPlanDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Odsustvo)) FROM planiranje.OP_TurnusPlanDan;
    INSERT #Stanje SELECT N'POSLE', N'OP_Smena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, PlanDanID)) FROM planiranje.OP_Smena;
    INSERT #Stanje SELECT N'POSLE', N'OP_OsobljePlan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, Aktivan, TurnusID, TurnusPomak, MaticnaStanicaID, OJStanicaID, TurnusGrupa)) FROM planiranje.OP_OsobljePlan;
    INSERT #Stanje SELECT N'POSLE', N'OP_TurnusPomakPromena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, OdDatuma, TurnusID, Pomak)) FROM planiranje.OP_TurnusPomakPromena;
    INSERT #Stanje SELECT N'POSLE', N'OP_TurnusPar', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPar;
    SELECT @n = COUNT(*) FROM #Stanje a JOIN #Stanje p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela
    WHERE a.Faza = N'POSLE' AND (ISNULL(a.Redova, -1) <> ISNULL(p.Redova, -1) OR ISNULL(a.Kontrola, -1) <> ISNULL(p.Kontrola, -1));
    SELECT a.Tabela, p.Redova AS Pre, a.Redova AS Posle, p.Kontrola AS KontrolaPre, a.Kontrola AS KontrolaPosle,
           CASE WHEN ISNULL(p.Kontrola, -1) = ISNULL(a.Kontrola, -1) AND ISNULL(p.Redova, -1) = ISNULL(a.Redova, -1) THEN N'isti' ELSE N'RAZLIČIT' END AS Stanje
    FROM #Stanje a LEFT JOIN #Stanje p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela WHERE a.Faza = N'POSLE' ORDER BY a.Tabela;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: postojeći plan nije isti kao pre (' + CAST(@n AS nvarchar(10)) + N').'; END
    ELSE PRINT N'Plan, smene, osoblje, izmene turnusa i parovi su isti kao pre.';

    SELECT @n = COUNT(*) FROM sys.check_constraints WHERE is_disabled = 0 AND parent_object_id = OBJECT_ID(N'planiranje.OP_OsobljeKodKuce');
    PRINT N'CHECK ograničenja kalendara: ' + CAST(@n AS nvarchar(10)) + N' (očekivano 5).';
    IF @n <> 5 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: CHECK ograničenja.'; END

    /* ---------- Proba u tački čuvanja (samo 298; sve se vraća) ---------- */
    SAVE TRANSACTION ProbaOP084;
    INSERT planiranje.OP_OsobljeKodKuce (DeSifra, DanOd, DanDo, VaziOd, Napomena, Kreirao) VALUES (298, 1, 10, '20270101', N'[TEST] 020 proba', N'OP_084');
    SET @id = SCOPE_IDENTITY();
    INSERT planiranje.OP_OsobljeKodKuceIstorija (KodKuceID, DeSifra, DanOd, DanDo, VaziOd, VaziDo, PrviDanPosle, Napomena, Aktivan, Radnja, Forma, Promenio)
    SELECT ID, DeSifra, DanOd, DanDo, VaziOd, VaziDo, PrviDanPosle, Napomena, Aktivan, 'UNOS', N'OP_084', N'OP_084' FROM planiranje.OP_OsobljeKodKuce WHERE ID = @id;
    UPDATE planiranje.OP_OsobljeKodKuce SET VaziDo = '20270131', Izmenio = N'OP_084', DatumIzmene = GETDATE() WHERE ID = @id;
    INSERT planiranje.OP_OsobljeKodKuceIstorija (KodKuceID, DeSifra, DanOd, DanDo, VaziOd, VaziDo, PrviDanPosle, Napomena, Aktivan, Radnja, Razlog, Forma, Promenio)
    SELECT ID, DeSifra, DanOd, DanDo, VaziOd, VaziDo, PrviDanPosle, Napomena, Aktivan, 'ZATVARANJE', N'[TEST]', N'OP_084', N'OP_084' FROM planiranje.OP_OsobljeKodKuce WHERE ID = @id;
    SELECT @n = COUNT(*) FROM planiranje.OP_OsobljeKodKuce WHERE ID = @id AND PrviDanPosle = 'D' AND Aktivan = 1 AND VaziDo = '20270131';
    SELECT @m = COUNT(*) FROM planiranje.OP_OsobljeKodKuceIstorija WHERE KodKuceID = @id;
    PRINT N'P1 kalendar 298 (1.–10., zatvoren 31.01.2027): ' + CAST(@n AS nvarchar(10)) + N' (očekivano 1), istorija ' + CAST(@m AS nvarchar(10)) + N' (očekivano 2).';
    IF @n <> 1 OR @m <> 2 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA P1.'; END
    ROLLBACK TRANSACTION ProbaOP084;
    SELECT @n = COUNT(*) FROM planiranje.OP_OsobljeKodKuce WHERE Napomena = N'[TEST] 020 proba';
    PRINT N'Posle probe: probnih redova ' + CAST(@n AS nvarchar(10)) + N' (očekivano 0).';
    IF @n <> 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: proba nije vraćena.'; END

    IF @greske > 0
    BEGIN
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        PRINT N'PROVERA PALA (' + CAST(@greske AS nvarchar(10)) + N' grešaka) – ROLLBACK. Ništa nije upisano.';
    END
    ELSE IF @Commit = 1
    BEGIN
        COMMIT TRANSACTION;
        PRINT N'COMMIT – OP_084 upisana.';
    END
    ELSE
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROBA – ROLLBACK (provera prošla). Za upis pokrenuti sa -Potvrdi (red INSERT #Cfg VALUES (1)).';
    END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    SET @poruka = N'OP_084 prekinuta, ROLLBACK: ' + ERROR_MESSAGE();
    RAISERROR(@poruka, 16, 1);
END CATCH
GO
SET NOEXEC OFF;
GO
IF @@TRANCOUNT > 0
BEGIN
    ROLLBACK TRANSACTION;
    PRINT N'GREŠKA: transakcija je ostala otvorena – ROLLBACK.';
END
IF OBJECT_ID(N'planiranje.OP_OsobljeKodKuce', N'U') IS NULL PRINT N'Stanje posle skripte: OP_OsobljeKodKuce NE postoji (proba ili greška – ništa nije upisano).';
ELSE PRINT N'Stanje posle skripte: OP_OsobljeKodKuce postoji.';
GO
