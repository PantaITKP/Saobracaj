/* 1/2: veze CIM i teretnica; 2/2: OP_990 (svi JOBS). Na OBA mesta @Potvrdi: 0 = proba, 1 = brisanje. */
/* Brise tragove prebacivanja CIM -> JOBS (dopuna OP_990). @Potvrdi = 0: proba (ROLLBACK). Kopije: planiranje.bkp_991_* */
SET ANSI_NULLS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_PADDING ON; SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON; SET ARITHABORT ON; SET NUMERIC_ROUNDABORT OFF; SET NOCOUNT ON; SET XACT_ABORT ON;
GO
DECLARE @Potvrdi bit; SET @Potvrdi = 0;   -- 0 = proba (ROLLBACK), 1 = brisanje

DECLARE @ter TABLE (ID int PRIMARY KEY);
INSERT @ter SELECT DISTINCT BrojTeretnice FROM dbo.TeretnicaStavke WHERE IDNajave >= 270000;

IF EXISTS (SELECT 1 FROM dbo.TeretnicaStavke WHERE BrojTeretnice IN (SELECT ID FROM @ter) AND ISNULL(IDNajave, 0) < 270000)
   OR EXISTS (SELECT 1 FROM dbo.PopisTeretnica WHERE TeretnicaId IN (SELECT ID FROM @ter))
   OR EXISTS (SELECT 1 FROM dbo.TeretnicaIskljuceniVagoni WHERE IDTeretnice IN (SELECT ID FROM @ter))
BEGIN
    RAISERROR(N'Teretnica ima i druge veze (stavke najave, popis ili iskljucene vagone) - nista nije obrisano.', 16, 1);
    RETURN;
END

IF OBJECT_ID(N'planiranje.bkp_991_Teretnica') IS NULL
BEGIN
    SELECT * INTO planiranje.bkp_991_Teretnica FROM dbo.Teretnica WHERE ID IN (SELECT ID FROM @ter);
    SELECT * INTO planiranje.bkp_991_TeretnicaStavke FROM dbo.TeretnicaStavke WHERE BrojTeretnice IN (SELECT ID FROM @ter);
    SELECT ID, OpJobsID, NajavaID1, NajavaID2, IzmenjenoPosleNajave1, IzmenjenoPosleNajave2 INTO planiranje.bkp_991_tmpJobs
      FROM planiranje.tmpJobs WHERE OpJobsID IS NOT NULL OR NajavaID1 >= 270000 OR NajavaID2 >= 270000;
    SELECT ID, JobID, TeretnicaID INTO planiranje.bkp_991_tmpTeretnica
      FROM planiranje.tmpTeretnica WHERE TeretnicaID IN (SELECT ID FROM @ter);
END

BEGIN TRAN;
UPDATE planiranje.tmpTeretnica SET TeretnicaID = NULL, TeretnicaOtisak = NULL WHERE TeretnicaID IN (SELECT ID FROM @ter);
PRINT N'tmpTeretnica ocisceno: ' + CAST(@@ROWCOUNT AS nvarchar(10));
UPDATE planiranje.tmpJobs SET
    IzmenjenoPosleNajave1 = CASE WHEN NajavaID1 >= 270000 THEN NULL ELSE IzmenjenoPosleNajave1 END,
    IzmenjenoPosleNajave2 = CASE WHEN NajavaID2 >= 270000 THEN NULL ELSE IzmenjenoPosleNajave2 END,
    NajavaID1 = CASE WHEN NajavaID1 >= 270000 THEN NULL ELSE NajavaID1 END,
    NajavaID2 = CASE WHEN NajavaID2 >= 270000 THEN NULL ELSE NajavaID2 END,
    OpJobsID = NULL
  WHERE OpJobsID IS NOT NULL OR NajavaID1 >= 270000 OR NajavaID2 >= 270000;
PRINT N'tmpJobs ocisceno: ' + CAST(@@ROWCOUNT AS nvarchar(10));
DELETE dbo.TeretnicaStavke WHERE BrojTeretnice IN (SELECT ID FROM @ter);
PRINT N'TeretnicaStavke obrisano: ' + CAST(@@ROWCOUNT AS nvarchar(10));
DELETE dbo.Teretnica WHERE ID IN (SELECT ID FROM @ter);
PRINT N'Teretnica obrisano: ' + CAST(@@ROWCOUNT AS nvarchar(10));

IF @Potvrdi = 1 BEGIN COMMIT; PRINT N'COMMIT'; END
ELSE BEGIN ROLLBACK; PRINT N'PROBA - ROLLBACK'; END
GO

GO
/* =====================================================================
   OP_990_Test_Brisanje.sql
   TEST OKRUZENJE, korak 1: brise SVE poslove (JOBS) i taskove sa svim vezama
   (lokomotive, radna mesta, zadaci radnika, rute, dogadjaji, snimci plana).
   Posle nje se pravi 5 test poslova (JOBS, dugme "Test: 5 poslova iz najava").

   BRISE SE (sema planiranje):
     OP_Zadatak, OP_TaskVeza, OP_RezijskaVoznja, OP_PlanVerzijaStavka, OP_PlanVerzija,
     OP_Task (+ OP_TaskNajava, OP_TaskStanica, OP_TaskLokomotiva, OP_TaskOsoblje, OP_TaskKasnjenje),
     OP_Posao (+ OP_PosaoLokomotiva, OP_PosaoRuta, OP_PosaoDogadjaj),
     OP_Jobs (+ OP_JobsDokument, OP_PonudaJob), OP_JobsLog.
   NE DIRA SE: sifarnici i maticni podaci (lokomotive, zauzetost lokomotiva,
     osoblje, kvalifikacije, turnusi, smene, odsustva, vrste taska i pravila
     radnih mesta, stanice, pruge, trase, tablica masa, parametri, ponude),
     tmp* tabele agenta CimProvera i sve u dbo (dbo.Najava ostaje).
   Fajlovi dokumenata JOBS-a na disku ostaju.

   Pokretanje (SSMS, baza Perftech_Beograd):
     1. @Potvrdi = 0  -> PROBA: sve se obrise u transakciji pa ROLLBACK.
     2. @Potvrdi = 1  -> brisanje (COMMIT) i brojaci od pocetka
                         (task 1, posao 1, JOBS 1.000.000).
   @Kopija = 1: pre brisanja kopija svih tabela u planiranje.bkp_test_<tabela>
   (prethodna kopija se zamenjuje). Moze da se pokrece koliko god puta.
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

DECLARE @Potvrdi bit;  SET @Potvrdi = 0;   -- 0 = proba (ROLLBACK), 1 = brisanje
DECLARE @Kopija  bit;  SET @Kopija  = 1;   -- 1 = kopija pre brisanja

/* Tabele koje se brisu (redosled brisanja = RB). Deca sa kaskadnim brisanjem su u listi samo zbog brojanja i kopije. */
DECLARE @t TABLE (RB int, Tabela sysname, Brise bit, Pre int NULL, Posle int NULL);
INSERT @t (RB, Tabela, Brise) VALUES ( 1, N'OP_Zadatak',           1);
INSERT @t (RB, Tabela, Brise) VALUES ( 2, N'OP_TaskVeza',          1);
INSERT @t (RB, Tabela, Brise) VALUES ( 3, N'OP_RezijskaVoznja',    1);
INSERT @t (RB, Tabela, Brise) VALUES ( 4, N'OP_PlanVerzijaStavka', 1);
INSERT @t (RB, Tabela, Brise) VALUES ( 5, N'OP_PlanVerzija',       1);
INSERT @t (RB, Tabela, Brise) VALUES ( 6, N'OP_TaskOsoblje',       0);
INSERT @t (RB, Tabela, Brise) VALUES ( 7, N'OP_TaskLokomotiva',    0);
INSERT @t (RB, Tabela, Brise) VALUES ( 8, N'OP_TaskStanica',       0);
INSERT @t (RB, Tabela, Brise) VALUES ( 9, N'OP_TaskNajava',        0);
INSERT @t (RB, Tabela, Brise) VALUES (10, N'OP_TaskKasnjenje',     0);
INSERT @t (RB, Tabela, Brise) VALUES (11, N'OP_Task',              1);
INSERT @t (RB, Tabela, Brise) VALUES (12, N'OP_PosaoLokomotiva',   0);
INSERT @t (RB, Tabela, Brise) VALUES (13, N'OP_PosaoRuta',         0);
INSERT @t (RB, Tabela, Brise) VALUES (14, N'OP_PosaoDogadjaj',     0);
INSERT @t (RB, Tabela, Brise) VALUES (15, N'OP_Posao',             1);
INSERT @t (RB, Tabela, Brise) VALUES (16, N'OP_JobsDokument',      0);
INSERT @t (RB, Tabela, Brise) VALUES (17, N'OP_PonudaJob',         0);
INSERT @t (RB, Tabela, Brise) VALUES (18, N'OP_Jobs',              1);
INSERT @t (RB, Tabela, Brise) VALUES (19, N'OP_JobsLog',           1);

-- Tabela koje nema na bazi (skripta OP_0xx nije pustena) se preskace.
DELETE @t WHERE OBJECT_ID(N'planiranje.' + Tabela, N'U') IS NULL;

/* 0. Provera: strani kljuc na neku od ovih tabela iz tabele koja NIJE na listi (nova veza) zaustavlja skriptu. */
DECLARE @strani nvarchar(4000);
SET @strani = N'';
SELECT @strani = @strani + SCHEMA_NAME(o.schema_id) + N'.' + o.name + N' -> ' + r.name + N'; '
FROM sys.foreign_keys fk
JOIN sys.objects o ON o.object_id = fk.parent_object_id
JOIN sys.objects r ON r.object_id = fk.referenced_object_id
WHERE SCHEMA_NAME(r.schema_id) = N'planiranje'
  AND r.name IN (SELECT Tabela FROM @t)
  AND NOT (SCHEMA_NAME(o.schema_id) = N'planiranje' AND o.name IN (SELECT Tabela FROM @t));
IF LEN(@strani) > 0
BEGIN
    RAISERROR(N'Postoji veza koju skripta ne poznaje (prvo dopuniti listu): %s', 16, 1, @strani);
    RETURN;
END

/* 1. Stanje pre */
DECLARE @rb int, @tab sysname, @sql nvarchar(4000), @n int;
SET @rb = 0;
WHILE 1 = 1
BEGIN
    SELECT TOP 1 @rb = RB, @tab = Tabela FROM @t WHERE RB > @rb ORDER BY RB;
    IF @@ROWCOUNT = 0 BREAK;
    SET @sql = N'SELECT @n = COUNT(*) FROM planiranje.' + QUOTENAME(@tab);
    EXEC sys.sp_executesql @sql, N'@n int OUTPUT', @n = @n OUTPUT;
    UPDATE @t SET Pre = @n WHERE RB = @rb;
END

/* 2. Kopija (pre transakcije) */
IF @Kopija = 1
BEGIN
    SET @rb = 0;
    WHILE 1 = 1
    BEGIN
        SELECT TOP 1 @rb = RB, @tab = Tabela FROM @t WHERE RB > @rb ORDER BY RB;
        IF @@ROWCOUNT = 0 BREAK;
        SET @sql = N'IF OBJECT_ID(N''planiranje.bkp_test_' + @tab + N''', N''U'') IS NOT NULL DROP TABLE planiranje.' + QUOTENAME(N'bkp_test_' + @tab) + N'; '
                 + N'SELECT * INTO planiranje.' + QUOTENAME(N'bkp_test_' + @tab) + N' FROM planiranje.' + QUOTENAME(@tab) + N';';
        EXEC sys.sp_executesql @sql;
    END
    PRINT N'2. Kopija napravljena: planiranje.bkp_test_<tabela>.';
END

/* 3. Brisanje u transakciji */
BEGIN TRAN;

SET @rb = 0;
WHILE 1 = 1
BEGIN
    SELECT TOP 1 @rb = RB, @tab = Tabela FROM @t WHERE RB > @rb AND Brise = 1 ORDER BY RB;
    IF @@ROWCOUNT = 0 BREAK;
    SET @sql = N'DELETE planiranje.' + QUOTENAME(@tab) + N';';
    EXEC sys.sp_executesql @sql;
END

/* 4. Stanje posle i provera (sve mora biti 0) */
SET @rb = 0;
WHILE 1 = 1
BEGIN
    SELECT TOP 1 @rb = RB, @tab = Tabela FROM @t WHERE RB > @rb ORDER BY RB;
    IF @@ROWCOUNT = 0 BREAK;
    SET @sql = N'SELECT @n = COUNT(*) FROM planiranje.' + QUOTENAME(@tab);
    EXEC sys.sp_executesql @sql, N'@n int OUTPUT', @n = @n OUTPUT;
    UPDATE @t SET Posle = @n WHERE RB = @rb;
END

SELECT RB, Tabela, CASE WHEN Brise = 1 THEN N'DELETE' ELSE N'kaskadno' END AS Nacin, Pre, Posle FROM @t ORDER BY RB;

IF EXISTS (SELECT 1 FROM @t WHERE ISNULL(Posle, 0) <> 0)
BEGIN
    ROLLBACK;
    RAISERROR(N'NIJE OBRISANO: neka tabela nije prazna posle brisanja - ROLLBACK.', 16, 1);
    RETURN;
END

IF @Potvrdi = 0
BEGIN
    ROLLBACK;
    PRINT N'PROBA - ROLLBACK (provera prosla). Za brisanje postaviti @Potvrdi = 1.';
    RETURN;
END

COMMIT;
PRINT N'3. Obrisano (COMMIT).';

/* 5. Brojaci od pocetka (posle COMMIT-a, jer se promena brojaca ne vraca ROLLBACK-om).
      Samo za tabelu koja je imala redove: posle DELETE-a sledeci broj je RESEED + 1. */
IF EXISTS (SELECT 1 FROM @t WHERE Tabela = N'OP_Task' AND Pre > 0)        DBCC CHECKIDENT (N'planiranje.OP_Task', RESEED, 0) WITH NO_INFOMSGS;
IF EXISTS (SELECT 1 FROM @t WHERE Tabela = N'OP_Posao' AND Pre > 0)       DBCC CHECKIDENT (N'planiranje.OP_Posao', RESEED, 0) WITH NO_INFOMSGS;
IF EXISTS (SELECT 1 FROM @t WHERE Tabela = N'OP_Jobs' AND Pre > 0)        DBCC CHECKIDENT (N'planiranje.OP_Jobs', RESEED, 270000) WITH NO_INFOMSGS;
IF EXISTS (SELECT 1 FROM @t WHERE Tabela = N'OP_Zadatak' AND Pre > 0)     DBCC CHECKIDENT (N'planiranje.OP_Zadatak', RESEED, 0) WITH NO_INFOMSGS;
IF EXISTS (SELECT 1 FROM @t WHERE Tabela = N'OP_TaskOsoblje' AND Pre > 0) DBCC CHECKIDENT (N'planiranje.OP_TaskOsoblje', RESEED, 0) WITH NO_INFOMSGS;
PRINT N'5. Brojaci: task od 1, posao od 1, JOBS od 270.001.';
PRINT N'OP_990 zavrsena. Sledece: JOBS -> "Test: 5 poslova iz najava".';
GO

/* Vracanje iz kopije (rucno, po potrebi): tabele roditelja pre dece, sa SET IDENTITY_INSERT ON,
   npr. INSERT planiranje.OP_Jobs (<kolone bez RowVer>) SELECT <kolone> FROM planiranje.bkp_test_OP_Jobs; */
