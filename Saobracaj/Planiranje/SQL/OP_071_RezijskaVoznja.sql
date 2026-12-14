/* =====================================================================
   OP_071_RezijskaVoznja.sql
   Režijska vožnja (Taskovi / dodela lokomotive, 10.12.2026, pravilo 8.17).

   Kad se tasku dodeli lokomotiva koja nije u njegovoj polaznoj stanici, ispred taska se umeće task
   vrste REZI (Nastanak = REZI): lokomotiva sama vozi od svoje stanice do polazne stanice taska,
   sa rutom i trasama, i za to vreme je zauzeta (OP_TaskLokomotiva na REZI tasku).

   - planiranje.OP_TaskVrsta: vrsta REZI „Režijska vožnja“ (grupa VUCA).
   - planiranje.OP_TaskVrstaOsoblje: REZI traži mašinovođu u polaznoj stanici za vreme vožnje.
   - planiranje.OP_Task: CK_OP_Task_Nastanak dobija REZI.
   - planiranje.OP_RezijskaVoznja: evidencija režijskih vožnji (lokomotiva, REZI task, task zbog koga
     se vozi, od stanice do stanice, km, polazak i dolazak). Red se briše sa REZI taskom (ON DELETE CASCADE);
     task zbog koga se vozi nema kaskadu (dve veze na OP_Task), pa ga OP_990 i program brišu prvo.
   - Program radi i bez ove skripte, ali tada ne pravi režijsku vožnju (samo dodeli lokomotivu).
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT). Može da se pokrene više puta.
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_071_RezijskaVoznja.sql [-Potvrdi]  ili SSMS. Poništavanje je na dnu.
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOEXEC OFF;
GO
IF @@TRANCOUNT > 0
BEGIN
    RAISERROR(N'OP_071: u ovoj konekciji je otvorena transakcija – uradite ROLLBACK ili otvorite novi prozor.', 16, 1);
    SET NOEXEC ON;
END
IF OBJECT_ID(N'tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
GO
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
GO
IF OBJECT_ID(N'planiranje.OP_Task', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_TaskVrsta', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TaskVrstaOsoblje', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_Lokomotive', N'U') IS NULL
BEGIN
    RAISERROR(N'OP_071: nema tabele OP_Task, OP_TaskVrsta, OP_TaskVrstaOsoblje ili OP_Lokomotive (prvo OP_022 i OP_054). Ništa nije upisano.', 16, 1);
    SET NOEXEC ON;
END
GO
BEGIN TRANSACTION;
GO
/* 1. Vrsta taska i radno mesto ----------------------------------------- */
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_TaskVrsta WHERE Sifra = N'REZI')
BEGIN
    INSERT planiranje.OP_TaskVrsta (Sifra, Naziv, Grupa, RB) VALUES (N'REZI', N'Režijska vožnja', N'VUCA', 5);
    PRINT N'OP_071: vrsta taska REZI upisana.';
END
GO
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_TaskVrstaOsoblje WHERE VrstaTaska = N'REZI')
BEGIN
    INSERT planiranje.OP_TaskVrstaOsoblje (VrstaTaska, Uloga, Stanica, Termin, Pogon, RB, Napomena)
    VALUES (N'REZI', N'MASINOVODJA', N'POLAZNA', N'VOZNJA', NULL, 10, N'Režijska vožnja');
    PRINT N'OP_071: pravilo radnog mesta za REZI upisano (mašinovođa, vožnja).';
END
GO
/* 2. Nastanak taska REZI ---------------------------------------------- */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_Task_Nastanak' AND definition LIKE N'%REZI%')
BEGIN
    IF OBJECT_ID(N'planiranje.CK_OP_Task_Nastanak', N'C') IS NOT NULL
        ALTER TABLE planiranje.OP_Task DROP CONSTRAINT CK_OP_Task_Nastanak;
    ALTER TABLE planiranje.OP_Task ADD CONSTRAINT CK_OP_Task_Nastanak
        CHECK (Nastanak IN (N'RUTA', N'SPLIT_RUTE', N'SPLIT_BRUTO', N'SPAJANJE', N'REZI'));
    PRINT N'OP_071: CK_OP_Task_Nastanak dobio REZI.';
END
GO
/* 3. Evidencija režijskih vožnji ---------------------------------------- */
IF OBJECT_ID(N'planiranje.OP_RezijskaVoznja', N'U') IS NULL
BEGIN
    CREATE TABLE planiranje.OP_RezijskaVoznja
    (
        ID            int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_RezijskaVoznja PRIMARY KEY,
        -- Task vrste REZI (sama vožnja lokomotive).
        TaskID        int            NOT NULL,
        -- Task zbog koga lokomotiva dolazi u njegovu polaznu stanicu.
        ZbogTaskID    int            NOT NULL CONSTRAINT FK_OP_RezijskaVoznja_Zbog REFERENCES planiranje.OP_Task(ID),
        LokomotivaID  int            NOT NULL CONSTRAINT FK_OP_RezijskaVoznja_Lok REFERENCES planiranje.OP_Lokomotive(ID),
        StanicaOdID   int            NOT NULL CONSTRAINT FK_OP_RezijskaVoznja_Od REFERENCES planiranje.OP_Stanice(ID),
        StanicaDoID   int            NOT NULL CONSTRAINT FK_OP_RezijskaVoznja_Do REFERENCES planiranje.OP_Stanice(ID),
        Km            decimal(9,3)   NOT NULL CONSTRAINT DF_OP_RezijskaVoznja_Km DEFAULT (0),
        -- Vremena REZI taska (stvarna, a bez njih planirana); program ih usklađuje pri svakoj izmeni taska.
        Polazak       datetime2(0)   NULL,
        Dolazak       datetime2(0)   NULL,
        -- Odakle je poznata stanica lokomotive (Task N, Posao (plan), Ručno, GPS, Matična stanica).
        IzvorLokacije nvarchar(60)   NULL,
        Kreirao       nvarchar(50)   NOT NULL,
        Kreirano      datetime2(0)   NOT NULL CONSTRAINT DF_OP_RezijskaVoznja_Kreirano DEFAULT (SYSDATETIME()),
        CONSTRAINT CK_OP_RezijskaVoznja_Stanice CHECK (StanicaOdID <> StanicaDoID),
        CONSTRAINT CK_OP_RezijskaVoznja_Taskovi CHECK (TaskID <> ZbogTaskID)
    );
    CREATE UNIQUE INDEX UX_OP_RezijskaVoznja_Task ON planiranje.OP_RezijskaVoznja(TaskID);
    CREATE INDEX IX_OP_RezijskaVoznja_Zbog ON planiranje.OP_RezijskaVoznja(ZbogTaskID);
    CREATE INDEX IX_OP_RezijskaVoznja_Lok ON planiranje.OP_RezijskaVoznja(LokomotivaID, Polazak);
    PRINT N'OP_071: OP_RezijskaVoznja napravljena.';
END
GO
-- Kaskadni ključ ide kroz EXEC jer Pokreni-OpSql.ps1 tekst „ON DELETE“ čita kao DELETE bez WHERE.
IF OBJECT_ID(N'planiranje.FK_OP_RezijskaVoznja_Task', N'F') IS NULL
    EXEC (N'ALTER TABLE planiranje.OP_RezijskaVoznja ADD CONSTRAINT FK_OP_RezijskaVoznja_Task FOREIGN KEY (TaskID) REFERENCES planiranje.OP_Task(ID) ON DELETE CASCADE;');
GO
SELECT N'Provera' AS Provera,
       (SELECT COUNT(*) FROM planiranje.OP_TaskVrsta WHERE Sifra = N'REZI') AS VrstaREZI,
       (SELECT COUNT(*) FROM planiranje.OP_TaskVrstaOsoblje WHERE VrstaTaska = N'REZI') AS PravilaREZI,
       (SELECT COUNT(*) FROM sys.check_constraints WHERE name = N'CK_OP_Task_Nastanak' AND definition LIKE N'%REZI%') AS NastanakREZI,
       OBJECT_ID(N'planiranje.OP_RezijskaVoznja') AS TabelaRezije,
       OBJECT_ID(N'planiranje.FK_OP_RezijskaVoznja_Task') AS KljucTaska;
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_071: transakcija nije otvorena.', 16, 1); SET NOEXEC ON; END
GO
IF (SELECT Potvrdi FROM #Cfg) = 1
BEGIN
    COMMIT;
    PRINT N'OP_071: COMMIT.';
END
ELSE
BEGIN
    ROLLBACK;
    PRINT N'OP_071: PROBA – ROLLBACK.';
END
GO
SET NOEXEC OFF;
GO

/* Poništavanje (ručno, po potrebi; REZI taskovi prvo moraju da se obrišu ili storniraju):

DROP TABLE planiranje.OP_RezijskaVoznja;
ALTER TABLE planiranje.OP_Task DROP CONSTRAINT CK_OP_Task_Nastanak;
ALTER TABLE planiranje.OP_Task ADD CONSTRAINT CK_OP_Task_Nastanak CHECK (Nastanak IN (N'RUTA', N'SPLIT_RUTE', N'SPLIT_BRUTO', N'SPAJANJE'));
DELETE planiranje.OP_TaskVrstaOsoblje WHERE VrstaTaska = N'REZI';
DELETE planiranje.OP_TaskVrsta WHERE Sifra = N'REZI';
*/
