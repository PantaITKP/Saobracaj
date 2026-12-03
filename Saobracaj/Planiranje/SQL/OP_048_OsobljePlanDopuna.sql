/* OP_048_OsobljePlanDopuna.sql: dopuna OP_OsobljePlan posle izmene šeme 03.12.2026. Idempotentna, nivo kompatibilnosti 80.
   Tabela je 03.12.2026 u 14:57 napravljena ponovo sa ulogama i Terenom (Aktivan, Masinovodja, ..., Teren, TerenStanicaID),
   a LekarskiPregled je preimenovan u Lekarski. Ta šema i njeni podaci se zadržavaju (odluka korisnika 03.12.2026).
   - Vraćaju se kolone koje program koristi: UPlaniranju, Napomena, Izmenio, RowVer. Bez njih pogled OP_vOsoblje ne radi
     („Invalid column name 'UPlaniranju'“), a time ni Osoblje, Taskovi, Zadaci i sve što čita osoblje.
   - Vrednosti UPlaniranju, Napomena i Izmenio uzimaju se iz rezerve OP_OsobljePlan_pre_drop_20261203_1457 (116 redova).
     Ostale kolone postojećih redova se ne menjaju.
   - Redovi kojih nema u novoj tabeli (30 osoba) vraćaju se iz rezerve sa svim kolonama. Stanica koje više nema postaje NULL.
   - Baza sa starom šemom (npr. Planiranje_Proba): LekarskiPregled se preimenuje u Lekarski, da program radi isto svuda.
   - Na kraju se pogled OP_vOsoblje osvežava. Rezervne tabele ostaju.
   - U dbo se ništa ne menja. Pokreće se posle OP_029. */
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

IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'Lekarski') IS NULL AND COL_LENGTH(N'planiranje.OP_OsobljePlan', N'LekarskiPregled') IS NOT NULL
    EXEC sys.sp_rename N'planiranje.OP_OsobljePlan.LekarskiPregled', N'Lekarski', N'COLUMN';
GO

IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'UPlaniranju') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD UPlaniranju bit NOT NULL CONSTRAINT DF_OP_OsobljePlan_UPlaniranju DEFAULT (1);
GO

IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'Napomena') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD Napomena nvarchar(300) NULL;
GO

IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'Izmenio') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD Izmenio nvarchar(50) NOT NULL CONSTRAINT DF_OP_OsobljePlan_Izmenio DEFAULT (SUSER_SNAME());
GO

IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'RowVer') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD RowVer rowversion NOT NULL;
GO

/* Vrednosti iz rezerve. Dinamički SQL: rezerve nema na drugim bazama. */
IF OBJECT_ID(N'planiranje.OP_OsobljePlan_pre_drop_20261203_1457', N'U') IS NULL
    PRINT N'Rezerve OP_OsobljePlan_pre_drop_20261203_1457 nema: vrednosti se ne vraćaju (nove kolone imaju podrazumevane vrednosti).';
ELSE
BEGIN
    EXEC sys.sp_executesql N'
    UPDATE n SET UPlaniranju = r.UPlaniranju, Napomena = r.Napomena, Izmenio = r.Izmenio
    FROM   planiranje.OP_OsobljePlan n
    JOIN   planiranje.OP_OsobljePlan_pre_drop_20261203_1457 r ON r.DeSifra = n.DeSifra
    WHERE  n.UPlaniranju <> r.UPlaniranju OR ISNULL(n.Napomena, N'''') <> ISNULL(r.Napomena, N'''') OR n.Izmenio <> r.Izmenio;
    PRINT N''Vraćene vrednosti UPlaniranju/Napomena/Izmenio: '' + CAST(@@ROWCOUNT AS nvarchar(10));

    INSERT planiranje.OP_OsobljePlan (DeSifra, Aktivan, MaticnaStanicaID, Masinovodja, PregledacKola, Vozovodja, Manevrista,
           PomocnikMasinovodje, MasinovodjaManevre, Teren, TerenStanicaID, Auto, SamoDomicilna, Lekarski, PeriodicniIspit, Skolovanje,
           UPlaniranju, Napomena, Izmenio)
    SELECT r.DeSifra, ISNULL(r.Aktivan, 1),
           CASE WHEN EXISTS (SELECT 1 FROM planiranje.OP_Stanice s WHERE s.ID = r.MaticnaStanicaID) THEN r.MaticnaStanicaID END,
           ISNULL(r.Masinovodja, 0), ISNULL(r.PregledacKola, 0), ISNULL(r.Vozovodja, 0), ISNULL(r.Manevrista, 0),
           ISNULL(r.PomocnikMasinovodje, 0), ISNULL(r.MasinovodjaManevre, 0), ISNULL(r.Teren, 0),
           CASE WHEN EXISTS (SELECT 1 FROM planiranje.OP_Stanice s WHERE s.ID = r.TerenStanicaID) THEN r.TerenStanicaID END,
           ISNULL(r.Auto, 0), ISNULL(r.SamoDomicilna, 0), ISNULL(r.Lekarski, 0), ISNULL(r.PeriodicniIspit, 0), ISNULL(r.Skolovanje, 0),
           r.UPlaniranju, r.Napomena, r.Izmenio
    FROM   planiranje.OP_OsobljePlan_pre_drop_20261203_1457 r
    WHERE  NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePlan n WHERE n.DeSifra = r.DeSifra);
    PRINT N''Vraćenih redova iz rezerve: '' + CAST(@@ROWCOUNT AS nvarchar(10));';
END
GO

IF OBJECT_ID(N'planiranje.OP_vOsoblje', N'V') IS NOT NULL
    EXEC sys.sp_refreshview N'planiranje.OP_vOsoblje';
GO

/* Provera ------------------------------------------------------------------ */
SELECT N'OP_OsobljePlan (OP_048)' AS Provera, COUNT(*) AS Redova,
       SUM(CASE WHEN UPlaniranju = 1 THEN 1 ELSE 0 END) AS UPlaniranju,
       SUM(CASE WHEN Napomena IS NOT NULL AND Napomena <> N'' THEN 1 ELSE 0 END) AS SaNapomenom,
       SUM(CASE WHEN Lekarski = 1 THEN 1 ELSE 0 END) AS Lekarski
FROM planiranje.OP_OsobljePlan;
SELECT N'Pogled OP_vOsoblje' AS Provera, COUNT(*) AS Redova, SUM(CASE WHEN UPlaniranju = 1 THEN 1 ELSE 0 END) AS UPlaniranju FROM planiranje.OP_vOsoblje;
SELECT N'Kvalifikacije bez osobe u OP_OsobljePlan' AS Provera, COUNT(*) AS Redova
FROM planiranje.OP_OsobljeKvalifikacija k WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePlan p WHERE p.DeSifra = k.DeSifra);
GO

PRINT N'OP_048 završena.';
GO

/* Poništavanje (ručno, po potrebi; vraćeni redovi ostaju):

ALTER TABLE planiranje.OP_OsobljePlan DROP CONSTRAINT DF_OP_OsobljePlan_UPlaniranju;
ALTER TABLE planiranje.OP_OsobljePlan DROP CONSTRAINT DF_OP_OsobljePlan_Izmenio;
ALTER TABLE planiranje.OP_OsobljePlan DROP COLUMN UPlaniranju, Napomena, Izmenio, RowVer;
*/
