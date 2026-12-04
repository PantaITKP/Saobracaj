/* =====================================================================
   OP_041_Osoblje_Excel_sema.sql
   Dorada 2 (KP-26-12-03): šema posle ručnog uvoza zaposlenih, poznavanja
   pruga i poznavanja serija iz Excel-a (3.12.2026).

   Ova skripta je zapis za istoriju. Na bazi Perftech_Beograd šema je već
   ovakva (uvoz je urađen ručnim skriptama), pa ovde ne menja ništa.
   Na novoj bazi dovodi šemu u isto stanje.

   - OP_OsobljePlan je izvor istine za uloge i podatke radnika:
     Aktivan, Masinovodja, PregledacKola, Vozovodja, Manevrista,
     PomocnikMasinovodje, MasinovodjaManevre, Teren, TerenStanicaID (FK na
     OP_Stanice), Lekarski (ranije LekarskiPregled iz OP_029).
   - OP_OsobljePruga dobija OdStanicaID i DoStanicaID (deo pruge) i FK
     FK_OP_OsobljePruga_OdStanica / _DoStanica prema OP_Stanice. Na
     Perftech_Beograd ih je već dodala OP_046 (obnova 04.12.2026).
   - OP_OsobljeLokomotiva.LokomotivaID je serija (FK_OP_OsobljeLokomotiva_Serija
     prema OP_SerijeLokomotiva). Ovde se FK prevezuje samo kad je tabela prazna.
     Ako ima redova po lokomotivi (Perftech_Beograd posle obnove: 8 redova),
     skripta to samo javlja – redove pretvara u serije i FK prevezuje OP_042,
     u transakciji, uz rezervnu kopiju.
   - CHECK VrstaVuce (E/D) i Vlasnistvo (SOPSTVENA/ZAKUP) na seriji.
   - Bez podataka. Ništa se ne briše. Može da se pokrene više puta.
   - Pokreće se ručno, posle OP_040. Posle nje ide OP_042.
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

/* ---------- OP_OsobljePlan ---------- */
IF COL_LENGTH('planiranje.OP_OsobljePlan', 'Aktivan') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD Aktivan bit NOT NULL CONSTRAINT DF_OP_OsobljePlan_Aktivan DEFAULT (1);
IF COL_LENGTH('planiranje.OP_OsobljePlan', 'Masinovodja') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD Masinovodja bit NOT NULL CONSTRAINT DF_OP_OsobljePlan_Masinovodja DEFAULT (0);
IF COL_LENGTH('planiranje.OP_OsobljePlan', 'PregledacKola') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD PregledacKola bit NOT NULL CONSTRAINT DF_OP_OsobljePlan_PregledacKola DEFAULT (0);
IF COL_LENGTH('planiranje.OP_OsobljePlan', 'Vozovodja') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD Vozovodja bit NOT NULL CONSTRAINT DF_OP_OsobljePlan_Vozovodja DEFAULT (0);
IF COL_LENGTH('planiranje.OP_OsobljePlan', 'Manevrista') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD Manevrista bit NOT NULL CONSTRAINT DF_OP_OsobljePlan_Manevrista DEFAULT (0);
IF COL_LENGTH('planiranje.OP_OsobljePlan', 'PomocnikMasinovodje') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD PomocnikMasinovodje bit NOT NULL CONSTRAINT DF_OP_OsobljePlan_PomocnikMasinovodje DEFAULT (0);
IF COL_LENGTH('planiranje.OP_OsobljePlan', 'MasinovodjaManevre') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD MasinovodjaManevre bit NOT NULL CONSTRAINT DF_OP_OsobljePlan_MasinovodjaManevre DEFAULT (0);
IF COL_LENGTH('planiranje.OP_OsobljePlan', 'Teren') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD Teren bit NOT NULL CONSTRAINT DF_OP_OsobljePlan_Teren DEFAULT (0);
IF COL_LENGTH('planiranje.OP_OsobljePlan', 'TerenStanicaID') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD TerenStanicaID int NULL;
IF COL_LENGTH('planiranje.OP_OsobljePlan', 'Auto') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD Auto bit NOT NULL CONSTRAINT DF_OP_OsobljePlan_Auto DEFAULT (0);
IF COL_LENGTH('planiranje.OP_OsobljePlan', 'SamoDomicilna') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD SamoDomicilna bit NOT NULL CONSTRAINT DF_OP_OsobljePlan_SamoDomicilna DEFAULT (0);
IF COL_LENGTH('planiranje.OP_OsobljePlan', 'PeriodicniIspit') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD PeriodicniIspit bit NOT NULL CONSTRAINT DF_OP_OsobljePlan_PeriodicniIspit DEFAULT (0);
IF COL_LENGTH('planiranje.OP_OsobljePlan', 'Skolovanje') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD Skolovanje bit NOT NULL CONSTRAINT DF_OP_OsobljePlan_Skolovanje DEFAULT (0);
GO

-- OP_029 je dodala LekarskiPregled; posle uvoza kolona se zove Lekarski.
IF COL_LENGTH('planiranje.OP_OsobljePlan', 'Lekarski') IS NULL AND COL_LENGTH('planiranje.OP_OsobljePlan', 'LekarskiPregled') IS NOT NULL
BEGIN
    EXEC sp_rename N'planiranje.OP_OsobljePlan.LekarskiPregled', N'Lekarski', N'COLUMN';
    PRINT N'Kolona LekarskiPregled preimenovana u Lekarski.';
END
IF COL_LENGTH('planiranje.OP_OsobljePlan', 'Lekarski') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD Lekarski bit NOT NULL CONSTRAINT DF_OP_OsobljePlan_Lekarski DEFAULT (0);
GO

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_OP_OsobljePlan_TerenStanica' AND parent_object_id = OBJECT_ID(N'planiranje.OP_OsobljePlan'))
    ALTER TABLE planiranje.OP_OsobljePlan WITH CHECK ADD CONSTRAINT FK_OP_OsobljePlan_TerenStanica
        FOREIGN KEY (TerenStanicaID) REFERENCES planiranje.OP_Stanice(ID);
GO

/* ---------- OP_OsobljePruga: deo pruge ---------- */
IF COL_LENGTH('planiranje.OP_OsobljePruga', 'OdStanicaID') IS NULL
    ALTER TABLE planiranje.OP_OsobljePruga ADD OdStanicaID int NULL;   -- StanicaID iz OP_PrugaMesto te pruge
IF COL_LENGTH('planiranje.OP_OsobljePruga', 'DoStanicaID') IS NULL
    ALTER TABLE planiranje.OP_OsobljePruga ADD DoStanicaID int NULL;   -- StanicaID iz OP_PrugaMesto te pruge
GO
-- Ista imena kao u OP_046 (obnova) i ranijoj OP_042. CHECK Od <> Do se NE dodaje (odluka 3.12.).
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_OP_OsobljePruga_OdStanica')
    ALTER TABLE planiranje.OP_OsobljePruga WITH CHECK ADD CONSTRAINT FK_OP_OsobljePruga_OdStanica FOREIGN KEY (OdStanicaID) REFERENCES planiranje.OP_Stanice(ID);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_OP_OsobljePruga_DoStanica')
    ALTER TABLE planiranje.OP_OsobljePruga WITH CHECK ADD CONSTRAINT FK_OP_OsobljePruga_DoStanica FOREIGN KEY (DoStanicaID) REFERENCES planiranje.OP_Stanice(ID);
GO

/* ---------- OP_OsobljeLokomotiva: LokomotivaID = serija ---------- */
DECLARE @fk sysname, @ref nvarchar(256), @redova int, @sql nvarchar(max);
SELECT @fk = fk.name, @ref = OBJECT_SCHEMA_NAME(fk.referenced_object_id) + N'.' + OBJECT_NAME(fk.referenced_object_id)
FROM   sys.foreign_keys fk
JOIN   sys.foreign_key_columns fc ON fc.constraint_object_id = fk.object_id
WHERE  fk.parent_object_id = OBJECT_ID(N'planiranje.OP_OsobljeLokomotiva')
  AND  COL_NAME(fc.parent_object_id, fc.parent_column_id) = N'LokomotivaID';
SELECT @redova = COUNT(*) FROM planiranje.OP_OsobljeLokomotiva;

IF @ref = N'planiranje.OP_SerijeLokomotiva'
    PRINT N'OP_OsobljeLokomotiva.LokomotivaID već upućuje na OP_SerijeLokomotiva (' + @fk + N').';
ELSE IF @redova > 0
    PRINT N'OP_OsobljeLokomotiva ima ' + CAST(@redova AS nvarchar(10)) + N' redova po lokomotivi (FK ' + ISNULL(@fk, N'-')
        + N'). FK se ovde ne dira: redove u serije pretvara i FK prevezuje OP_042.';
ELSE
BEGIN
    IF @fk IS NOT NULL
    BEGIN
        SET @sql = N'ALTER TABLE planiranje.OP_OsobljeLokomotiva DROP CONSTRAINT ' + QUOTENAME(@fk);
        EXEC sp_executesql @sql;
    END
    ALTER TABLE planiranje.OP_OsobljeLokomotiva WITH CHECK ADD CONSTRAINT FK_OP_OsobljeLokomotiva_Serija
        FOREIGN KEY (LokomotivaID) REFERENCES planiranje.OP_SerijeLokomotiva(ID);
    PRINT N'FK OP_OsobljeLokomotiva.LokomotivaID prevezan na OP_SerijeLokomotiva.';
END
GO

/* ---------- OP_SerijeLokomotiva: CHECK ograničenja ---------- */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_SerijeLokomotiva_Vuca')
    ALTER TABLE planiranje.OP_SerijeLokomotiva WITH CHECK ADD CONSTRAINT CK_OP_SerijeLokomotiva_Vuca CHECK (VrstaVuce IN ('E', 'D'));
IF COL_LENGTH('planiranje.OP_SerijeLokomotiva', 'MasaPoOsovini') IS NULL
    ALTER TABLE planiranje.OP_SerijeLokomotiva ADD MasaPoOsovini decimal(5,2) NULL;
IF COL_LENGTH('planiranje.OP_SerijeLokomotiva', 'Vlasnistvo') IS NULL
    ALTER TABLE planiranje.OP_SerijeLokomotiva ADD Vlasnistvo nvarchar(10) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_SerijeLokomotiva_Vlasnistvo')
    ALTER TABLE planiranje.OP_SerijeLokomotiva WITH CHECK ADD CONSTRAINT CK_OP_SerijeLokomotiva_Vlasnistvo CHECK (Vlasnistvo IN (N'SOPSTVENA', N'ZAKUP'));
GO

PRINT N'OP_041 završena.';
GO

/* Poništavanje: nema. Kolone su podaci uvoza iz Excel-a i ne uklanjaju se. */
