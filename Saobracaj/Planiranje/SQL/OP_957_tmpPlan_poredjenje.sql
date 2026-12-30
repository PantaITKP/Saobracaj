/* =====================================================================
   OP_957_tmpPlan_poredjenje.sql
   Forma „tmpJOBS“, „Uporedi sa planom operatike“: jedno poređenje (dva sačuvana plana) i odgovori operatike po najavi. Idempotentna.
   Postojeće tabele i planovi se ne menjaju.
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT).
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_957_tmpPlan_poredjenje.sql [-Potvrdi]
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
GO
IF OBJECT_ID(N'tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
GO
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
GO
BEGIN TRAN;
GO
IF OBJECT_ID(N'planiranje.tmpPlanPoredjenje', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanPoredjenje
(
    ID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanPoredjenje PRIMARY KEY,
    PlanCovekaID int NOT NULL CONSTRAINT FK_tmpPlanPoredjenje_Covek REFERENCES planiranje.tmpPlan (ID),
    PlanProgramaID int NOT NULL CONSTRAINT FK_tmpPlanPoredjenje_Program REFERENCES planiranje.tmpPlan (ID),
    PeriodOd datetime NOT NULL,
    PeriodDo datetime NOT NULL,
    IzvorTeksta nvarchar(200) NULL,
    Kreirao nvarchar(100) NOT NULL,
    Kreirano datetime NOT NULL CONSTRAINT DF_tmpPlanPoredjenje_Kreirano DEFAULT (GETDATE())
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanPoredjenjeStavka', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanPoredjenjeStavka
(
    ID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanPoredjenjeStavka PRIMARY KEY,
    PoredjenjeID int NOT NULL CONSTRAINT FK_tmpPlanPoredjenjeStavka_Poredjenje REFERENCES planiranje.tmpPlanPoredjenje (ID),
    Datum datetime NOT NULL,
    NajavaID int NOT NULL,
    LokCovekID int NULL,
    LokProgramID int NULL,
    Vrsta nvarchar(60) NULL,
    Razlog nvarchar(1000) NULL,
    Potvrda nvarchar(1000) NULL,
    Zasto nvarchar(1000) NULL,
    Upisao nvarchar(100) NULL,
    Upisano datetime NULL,
    CONSTRAINT UX_tmpPlanPoredjenjeStavka UNIQUE (PoredjenjeID, NajavaID)
);
GO
DECLARE @t int, @k int, @ok bit;
SELECT @t = COUNT(*) FROM sys.tables WHERE object_id IN (OBJECT_ID(N'planiranje.tmpPlanPoredjenje'), OBJECT_ID(N'planiranje.tmpPlanPoredjenjeStavka'));
SELECT @k = COUNT(*) FROM sys.columns WHERE object_id IN (OBJECT_ID(N'planiranje.tmpPlanPoredjenje'), OBJECT_ID(N'planiranje.tmpPlanPoredjenjeStavka'));
SET @ok = CASE WHEN @t = 2 AND @k = 20 AND @@TRANCOUNT = 1 THEN 1 ELSE 0 END;
PRINT N'Tabela: ' + CAST(@t AS nvarchar(10)) + N', kolona: ' + CAST(@k AS nvarchar(10));
IF @ok = 1 AND (SELECT Potvrdi FROM #Cfg) = 1
BEGIN COMMIT; PRINT N'COMMIT'; END
ELSE
BEGIN IF @@TRANCOUNT > 0 ROLLBACK; PRINT CASE WHEN @ok = 1 THEN N'PROBA - ROLLBACK (provera prošla)' ELSE N'PROVERA NIJE PROŠLA - ROLLBACK' END; END
GO