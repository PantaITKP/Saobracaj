/* =====================================================================
   OP_954_tmpPlan_v5.sql
   Dorada v5 forme „tmpJOBS“: izvor plana (Plan, Plan iz najave, Plan-Operatika). Idempotentna. Postojeći planovi, zadaci i izuzeci dobijaju izvor CIM.
   - tmpPlan.Izvor: verzije se broje posebno za svaki izvor (UX_tmpPlan_Verzija je sada Izvor + Verzija).
   - tmpPlanZadatakJob.Izvor i Oznaka, tmpPlanProblem.Izvor, tmpPlanIzuzetak.Izvor (UX_tmpPlanIzuzetak je sada Izvor + Vrsta + JobID + Grupa).
     Ranija verzija aplikacije radi i posle nje: nove kolone imaju podrazumevanu vrednost CIM.
   - tmpPlanZadatak.TekstRB, Najranije, NaPoziv: veza zadatka sa rečenicom nalepljenog teksta (Plan-Operatika).
   - tmpPlanOperatika: nalepljen tekst uz plan, tačno kako je nalepljen. tmpPlanOperatikaStavka: potvrde i ispravke korisnika uz taj tekst.
     tmpPlanOperatikaPojam: naziv iz teksta koji je korisnik jednom vezao za stanicu; važi za sve naredne tekstove.
   - novi ključevi u tmpPlanParametar.
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT).
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_954_tmpPlan_v5.sql [-Potvrdi]
   Poništavanje (ručno, SSMS): prvo obrisati planove izvora NAJAVA i OPERATIKA, pa vratiti stare ključeve, nove kolone i tri nove tabele ukloniti.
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
IF COL_LENGTH(N'planiranje.tmpPlan', N'Izvor') IS NULL ALTER TABLE planiranje.tmpPlan ADD Izvor nvarchar(10) NOT NULL CONSTRAINT DF_tmpPlan_Izvor DEFAULT (N'CIM') CONSTRAINT CK_tmpPlan_Izvor CHECK (Izvor IN (N'CIM', N'NAJAVA', N'OPERATIKA'));
IF COL_LENGTH(N'planiranje.tmpPlanZadatakJob', N'Izvor') IS NULL ALTER TABLE planiranje.tmpPlanZadatakJob ADD Izvor nvarchar(10) NOT NULL CONSTRAINT DF_tmpPlanZadatakJob_Izvor DEFAULT (N'CIM') CONSTRAINT CK_tmpPlanZadatakJob_Izvor CHECK (Izvor IN (N'CIM', N'NAJAVA', N'OPERATIKA'));
IF COL_LENGTH(N'planiranje.tmpPlanZadatakJob', N'Oznaka') IS NULL ALTER TABLE planiranje.tmpPlanZadatakJob ADD Oznaka nvarchar(30) NULL;
IF COL_LENGTH(N'planiranje.tmpPlanProblem', N'Izvor') IS NULL ALTER TABLE planiranje.tmpPlanProblem ADD Izvor nvarchar(10) NULL;
IF COL_LENGTH(N'planiranje.tmpPlanIzuzetak', N'Izvor') IS NULL ALTER TABLE planiranje.tmpPlanIzuzetak ADD Izvor nvarchar(10) NOT NULL CONSTRAINT DF_tmpPlanIzuzetak_Izvor DEFAULT (N'CIM') CONSTRAINT CK_tmpPlanIzuzetak_Izvor CHECK (Izvor IN (N'CIM', N'NAJAVA', N'OPERATIKA'));
IF COL_LENGTH(N'planiranje.tmpPlanZadatak', N'TekstRB') IS NULL ALTER TABLE planiranje.tmpPlanZadatak ADD TekstRB int NULL;
IF COL_LENGTH(N'planiranje.tmpPlanZadatak', N'Najranije') IS NULL ALTER TABLE planiranje.tmpPlanZadatak ADD Najranije datetime NULL;
IF COL_LENGTH(N'planiranje.tmpPlanZadatak', N'NaPoziv') IS NULL ALTER TABLE planiranje.tmpPlanZadatak ADD NaPoziv bit NULL;
GO
-- Jedinstvenost verzije i izuzetka uključuje izvor; stari ključ se menja samo kad ga još nema u novom obliku.
IF NOT EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.indexes i ON i.object_id = ic.object_id AND i.index_id = ic.index_id JOIN sys.columns k ON k.object_id = ic.object_id AND k.column_id = ic.column_id WHERE i.object_id = OBJECT_ID(N'planiranje.tmpPlan') AND i.name = N'UX_tmpPlan_Verzija' AND k.name = N'Izvor')
BEGIN
    IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.tmpPlan') AND name = N'UX_tmpPlan_Verzija') ALTER TABLE planiranje.tmpPlan DROP CONSTRAINT UX_tmpPlan_Verzija;
    ALTER TABLE planiranje.tmpPlan ADD CONSTRAINT UX_tmpPlan_Verzija UNIQUE (Izvor, Verzija);
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.indexes i ON i.object_id = ic.object_id AND i.index_id = ic.index_id JOIN sys.columns k ON k.object_id = ic.object_id AND k.column_id = ic.column_id WHERE i.object_id = OBJECT_ID(N'planiranje.tmpPlanIzuzetak') AND i.name = N'UX_tmpPlanIzuzetak' AND k.name = N'Izvor')
BEGIN
    IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.tmpPlanIzuzetak') AND name = N'UX_tmpPlanIzuzetak') ALTER TABLE planiranje.tmpPlanIzuzetak DROP CONSTRAINT UX_tmpPlanIzuzetak;
    ALTER TABLE planiranje.tmpPlanIzuzetak ADD CONSTRAINT UX_tmpPlanIzuzetak UNIQUE (Izvor, Vrsta, JobID, Grupa);
END
GO
IF OBJECT_ID(N'planiranje.tmpPlanOperatika', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanOperatika
(
    PlanID int NOT NULL CONSTRAINT PK_tmpPlanOperatika PRIMARY KEY CONSTRAINT FK_tmpPlanOperatika_Plan REFERENCES planiranje.tmpPlan (ID),
    Tekst nvarchar(max) NOT NULL,
    Pocetak datetime NOT NULL
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanOperatikaStavka', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanOperatikaStavka
(
    ID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanOperatikaStavka PRIMARY KEY,
    PlanID int NOT NULL CONSTRAINT FK_tmpPlanOperatikaStavka_Plan REFERENCES planiranje.tmpPlan (ID),
    Vrsta nvarchar(20) NOT NULL,
    Kljuc nvarchar(400) NOT NULL,
    Vrednost nvarchar(1000) NULL,
    Rucno bit NOT NULL CONSTRAINT DF_tmpPlanOperatikaStavka_Rucno DEFAULT (0)
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_tmpPlanOperatikaStavka_Plan' AND object_id = OBJECT_ID(N'planiranje.tmpPlanOperatikaStavka')) CREATE INDEX IX_tmpPlanOperatikaStavka_Plan ON planiranje.tmpPlanOperatikaStavka (PlanID);
GO
IF OBJECT_ID(N'planiranje.tmpPlanOperatikaPojam', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanOperatikaPojam
(
    Pojam nvarchar(120) NOT NULL CONSTRAINT PK_tmpPlanOperatikaPojam PRIMARY KEY,
    StanicaID int NOT NULL,
    Uneo nvarchar(100) NOT NULL,
    Uneto datetime NOT NULL CONSTRAINT DF_tmpPlanOperatikaPojam_Uneto DEFAULT (GETDATE())
);
GO
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'NAJAVA_MIN_T_PO_KOLIMA') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'NAJAVA_MIN_T_PO_KOLIMA', 8, N't', N'Najmanja bruto masa po kolima; najava ispod toga ne ulazi u plan dok se masa ne proveri', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'NAJAVA_MAX_T_PO_KOLIMA') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'NAJAVA_MAX_T_PO_KOLIMA', 125, N't', N'Najveća bruto masa po kolima; najava iznad toga ne ulazi u plan dok se masa ne proveri', N'PROMPT');
-- Prva verzija skripte je upisala 100 t; zglobna kola imaju do 120 t bruto (76 najava iz 2025. i 2026).
UPDATE planiranje.tmpPlanParametar SET Vrednost = 125, Izvor = N'NAJAVE' WHERE Kljuc = N'NAJAVA_MAX_T_PO_KOLIMA' AND Vrednost = 100 AND Izvor = N'PROMPT';
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'OPERATIKA_VECE_H') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'OPERATIKA_VECE_H', 19, N'h', N'Vreme za „večeras“ i „veče“ u nalepljenom planu', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'OPERATIKA_SUTRA_H') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'OPERATIKA_SUTRA_H', 7, N'h', N'Vreme za „sutra“ bez sata u nalepljenom planu', N'PROMPT');
GO
DECLARE @t int, @k int, @p int, @u int, @ok bit;
SELECT @t = COUNT(*) FROM sys.tables WHERE object_id IN (OBJECT_ID(N'planiranje.tmpPlanOperatika'), OBJECT_ID(N'planiranje.tmpPlanOperatikaStavka'), OBJECT_ID(N'planiranje.tmpPlanOperatikaPojam'));
SELECT @k = COUNT(*) FROM sys.columns WHERE (name = N'Izvor' AND object_id IN (OBJECT_ID(N'planiranje.tmpPlan'), OBJECT_ID(N'planiranje.tmpPlanZadatakJob'), OBJECT_ID(N'planiranje.tmpPlanProblem'), OBJECT_ID(N'planiranje.tmpPlanIzuzetak'))) OR (name = N'Oznaka' AND object_id = OBJECT_ID(N'planiranje.tmpPlanZadatakJob')) OR (name IN (N'TekstRB', N'Najranije', N'NaPoziv') AND object_id = OBJECT_ID(N'planiranje.tmpPlanZadatak'));
SELECT @p = COUNT(*) FROM planiranje.tmpPlanParametar WHERE Kljuc IN (N'NAJAVA_MIN_T_PO_KOLIMA', N'NAJAVA_MAX_T_PO_KOLIMA', N'OPERATIKA_VECE_H', N'OPERATIKA_SUTRA_H');
SELECT @u = COUNT(*) FROM sys.index_columns ic JOIN sys.indexes i ON i.object_id = ic.object_id AND i.index_id = ic.index_id JOIN sys.columns k ON k.object_id = ic.object_id AND k.column_id = ic.column_id WHERE i.name IN (N'UX_tmpPlan_Verzija', N'UX_tmpPlanIzuzetak') AND i.is_unique = 1 AND k.name = N'Izvor';
SET @ok = CASE WHEN @t = 3 AND @k = 8 AND @p = 4 AND @u = 2 AND NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanZadatakJob j JOIN planiranje.tmpPlan p ON p.ID = j.PlanID WHERE j.Izvor <> p.Izvor) AND @@TRANCOUNT = 1 THEN 1 ELSE 0 END;
PRINT N'Tabela: ' + CAST(@t AS nvarchar(10)) + N', kolona: ' + CAST(@k AS nvarchar(10)) + N', parametara: ' + CAST(@p AS nvarchar(10)) + N', kljuceva sa izvorom: ' + CAST(@u AS nvarchar(10));
IF @ok = 1 AND (SELECT Potvrdi FROM #Cfg) = 1
BEGIN COMMIT; PRINT N'COMMIT'; END
ELSE
BEGIN IF @@TRANCOUNT > 0 ROLLBACK; PRINT CASE WHEN @ok = 1 THEN N'PROBA - ROLLBACK (provera prošla)' ELSE N'PROVERA NIJE PROŠLA - ROLLBACK' END; END
GO
