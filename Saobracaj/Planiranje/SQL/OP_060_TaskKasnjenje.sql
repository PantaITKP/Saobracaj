/* =====================================================================
   OP_060_TaskKasnjenje.sql
   Kašnjenje taska i gantogram taskova JOBS-a (JOBS / Gantogram taskova, 10.12.2026, pravilo 8.16).

   - planiranje.OP_Task.KasnjenjeMin: ukupno kašnjenje u vožnji (minuta, >= 0). Pravilo vremena postaje
     ETA = (ATD, a bez njega ETD) + TrajanjeMin + KasnjenjeMin; sledeći otvoren task pravca bez ATD-a
     polazi kad prethodni stigne (ATA, a bez nje ETA) + svoje čekanje.
   - planiranje.OP_Task.CekanjeMin: čekanje u stanici posle dolaska prethodnog taska pravca (minuta, >= 0).
     Upisuje ga program kad se ETD otvorenog taska ručno pomeri posle dolaska prethodnog (gantogram, Vremena,
     kasni polazak), da se ne izgubi kad se niz preračuna od ranijeg taska.
   - planiranje.OP_TaskKasnjenje: svaki unos kašnjenja (vrsta POLAZAK = pomeren ETD otvorenog taska,
     VOZNJA = produžena vožnja, ETA kasnije), minuta (+ kasni, - ispravka), stanica, razlog, ko i kada.
     Briše se zajedno sa taskom (ON DELETE CASCADE); OP_990 i test okruženje ga broje kao kaskadno.
   - Program radi i bez ove skripte, ali bez unosa kašnjenja (gantogram i pomeranje ETD-a rade).
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT). Može da se pokrene više puta.
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_060_TaskKasnjenje.sql [-Potvrdi]  ili SSMS. Poništavanje je na dnu.
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOEXEC OFF;
GO
IF @@TRANCOUNT > 0
BEGIN
    RAISERROR(N'OP_060: u ovoj konekciji je otvorena transakcija – uradite ROLLBACK ili otvorite novi prozor.', 16, 1);
    SET NOEXEC ON;
END
IF OBJECT_ID(N'tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
GO
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
GO
IF OBJECT_ID(N'planiranje.OP_Task', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_Stanice', N'U') IS NULL
BEGIN
    RAISERROR(N'OP_060: nema tabele planiranje.OP_Task ili OP_Stanice. Ništa nije upisano.', 16, 1);
    SET NOEXEC ON;
END
GO
BEGIN TRANSACTION;
GO
IF COL_LENGTH(N'planiranje.OP_Task', N'KasnjenjeMin') IS NULL
BEGIN
    ALTER TABLE planiranje.OP_Task ADD KasnjenjeMin int NOT NULL CONSTRAINT DF_OP_Task_KasnjenjeMin DEFAULT (0);
    PRINT N'OP_060: OP_Task.KasnjenjeMin dodata.';
END
GO
IF OBJECT_ID(N'planiranje.CK_OP_Task_KasnjenjeMin', N'C') IS NULL
    ALTER TABLE planiranje.OP_Task ADD CONSTRAINT CK_OP_Task_KasnjenjeMin CHECK (KasnjenjeMin >= 0);
GO
IF COL_LENGTH(N'planiranje.OP_Task', N'CekanjeMin') IS NULL
BEGIN
    ALTER TABLE planiranje.OP_Task ADD CekanjeMin int NOT NULL CONSTRAINT DF_OP_Task_CekanjeMin DEFAULT (0);
    PRINT N'OP_060: OP_Task.CekanjeMin dodata.';
END
GO
IF OBJECT_ID(N'planiranje.CK_OP_Task_CekanjeMin', N'C') IS NULL
    ALTER TABLE planiranje.OP_Task ADD CONSTRAINT CK_OP_Task_CekanjeMin CHECK (CekanjeMin >= 0);
GO
IF OBJECT_ID(N'planiranje.OP_TaskKasnjenje', N'U') IS NULL
BEGIN
    CREATE TABLE planiranje.OP_TaskKasnjenje
    (
        ID          int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TaskKasnjenje PRIMARY KEY,
        TaskID      int           NOT NULL,
        Vrsta       nvarchar(10)  NOT NULL CONSTRAINT CK_OP_TaskKasnjenje_Vrsta CHECK (Vrsta IN (N'POLAZAK', N'VOZNJA')),
        Minuta      int           NOT NULL CONSTRAINT CK_OP_TaskKasnjenje_Minuta CHECK (Minuta <> 0),
        StanicaID   int           NULL CONSTRAINT FK_OP_TaskKasnjenje_Stanica REFERENCES planiranje.OP_Stanice(ID),
        Razlog      nvarchar(200) NULL,
        -- Vremena taska posle unosa (za pregled i proveru).
        ETD         datetime2(0)  NULL,
        ETA         datetime2(0)  NULL,
        Uneo        nvarchar(50)  NOT NULL,
        Uneto       datetime2(0)  NOT NULL CONSTRAINT DF_OP_TaskKasnjenje_Uneto DEFAULT (SYSDATETIME())
    );
    CREATE INDEX IX_OP_TaskKasnjenje_Task ON planiranje.OP_TaskKasnjenje(TaskID, Uneto);
    PRINT N'OP_060: OP_TaskKasnjenje napravljena.';
END
GO
-- Kaskadni ključ ide kroz EXEC jer Pokreni-OpSql.ps1 tekst „ON DELETE“ čita kao DELETE bez WHERE.
IF OBJECT_ID(N'planiranje.FK_OP_TaskKasnjenje_Task', N'F') IS NULL
    EXEC (N'ALTER TABLE planiranje.OP_TaskKasnjenje ADD CONSTRAINT FK_OP_TaskKasnjenje_Task FOREIGN KEY (TaskID) REFERENCES planiranje.OP_Task(ID) ON DELETE CASCADE;');
GO
SELECT N'Provera' AS Provera, COL_LENGTH(N'planiranje.OP_Task', N'KasnjenjeMin') AS KasnjenjeMin, COL_LENGTH(N'planiranje.OP_Task', N'CekanjeMin') AS CekanjeMin,
       OBJECT_ID(N'planiranje.OP_TaskKasnjenje') AS TabelaKasnjenja,
       (SELECT COUNT(*) FROM planiranje.OP_Task) AS Taskova;
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_060: transakcija nije otvorena.', 16, 1); SET NOEXEC ON; END
GO
IF (SELECT Potvrdi FROM #Cfg) = 1
BEGIN
    COMMIT;
    PRINT N'OP_060: COMMIT.';
END
ELSE
BEGIN
    ROLLBACK;
    PRINT N'OP_060: PROBA – ROLLBACK.';
END
GO
SET NOEXEC OFF;
GO

/* Poništavanje (ručno, po potrebi; posle toga ETA taskova i dalje sadrži upisano kašnjenje):

DROP TABLE planiranje.OP_TaskKasnjenje;
ALTER TABLE planiranje.OP_Task DROP CONSTRAINT CK_OP_Task_CekanjeMin;
ALTER TABLE planiranje.OP_Task DROP CONSTRAINT DF_OP_Task_CekanjeMin;
ALTER TABLE planiranje.OP_Task DROP COLUMN CekanjeMin;
ALTER TABLE planiranje.OP_Task DROP CONSTRAINT CK_OP_Task_KasnjenjeMin;
ALTER TABLE planiranje.OP_Task DROP CONSTRAINT DF_OP_Task_KasnjenjeMin;
ALTER TABLE planiranje.OP_Task DROP COLUMN KasnjenjeMin;
*/
