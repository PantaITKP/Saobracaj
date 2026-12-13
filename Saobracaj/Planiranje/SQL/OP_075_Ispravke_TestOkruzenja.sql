/* =====================================================================
   OP_075_Ispravke_TestOkruzenja.sql
   Ispravke iz zbirnog izveštaja test okruženja (odluke korisnika 11.–13.12.2026). Idempotentna.
   1. planiranje.OP_LokomotivaGps: poslednja GPS pozicija svakog vozila (program je upisuje pri svakom čitanju GPS-a,
      a koristi je kad GPS servis ne odgovara ili vozilo nema zapis).
   2. UX_OP_Zadatak_Aktivan: jedinstvenost (posao, task, uloga, radnik) umesto (posao, uloga, radnik), da isti vozovođa
      (ili mašinovođa posle rezi vožnje) može na više delova istog voza. U jednom tasku ostaje isto ograničenje;
      zadaci bez taska (TaskID NULL) ostaju jedinstveni po (posao, uloga, radnik) kao do sada.
   3. OP_Parametri (raspored po smenama): SMENA_MAX_H 12, SMENA_MAX_H_MASINOVODJA 13, SMENA_MAX_H_PREGLEDAC 13,
      MAX_PUT_DO_SMENE_MIN 180, STALNI_PREGLEDAC (Prijepolje teretna 277 → 427).
      Ne upisuje red koji već postoji (isti ključ, opseg i VaziOd – indeks UX_OP_Parametri_Kljuc).
   3a. OP_OsobljePlan.SamoPregled (bit, podrazumevano 0): radnik se raspoređuje samo kao pregledač; 1 za 140, 215, 231, 398.
   4. OP_TaskVrstaOsoblje: „Manevristi ako su potrebni, dovoljan je jedan“ – drugi red MANEVRISTA (bez napomene
      „Rukovalac manevre“) se isključuje (Aktivno = 0) za vrste koje imaju dva. Kopija pre izmene:
      planiranje.bkp_OP075_TaskVrstaOsoblje.
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT). Može da se pokrene više puta.
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_075_Ispravke_TestOkruzenja.sql [-Potvrdi]  ili SSMS.
   Poništavanje (ručno, SSMS):
     DROP TABLE planiranje.OP_LokomotivaGps;
     DROP INDEX UX_OP_Zadatak_Aktivan ON planiranje.OP_Zadatak;
     CREATE UNIQUE INDEX UX_OP_Zadatak_Aktivan ON planiranje.OP_Zadatak(PosaoID, Uloga, DeSifra) WHERE Status IN (N'PREDLOZEN', N'POSLAT', N'PRIHVACEN');
     DELETE planiranje.OP_Parametri WHERE Izvor = N'OP_075';
     ALTER TABLE planiranje.OP_OsobljePlan DROP CONSTRAINT DF_OP_OsobljePlan_SamoPregled;
     ALTER TABLE planiranje.OP_OsobljePlan DROP COLUMN SamoPregled;
     UPDATE v SET Aktivno = b.Aktivno FROM planiranje.OP_TaskVrstaOsoblje v JOIN planiranje.bkp_OP075_TaskVrstaOsoblje b ON b.ID = v.ID;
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
IF @@TRANCOUNT = 0 BEGIN PRINT N'OP_075: transakcija je prekinuta greškom – ostatak skripte se ne izvršava, ništa nije upisano.'; SET NOEXEC ON; END;
-- 1. Poslednja GPS pozicija
IF OBJECT_ID(N'planiranje.OP_LokomotivaGps', N'U') IS NULL
    CREATE TABLE planiranje.OP_LokomotivaGps
    (
        IdVozila int NOT NULL CONSTRAINT PK_OP_LokomotivaGps PRIMARY KEY,
        Oznaka nvarchar(100) NOT NULL,
        Model nvarchar(100) NULL,
        Lat float NOT NULL,
        Lon float NOT NULL,
        Vreme datetime2(0) NULL,
        Brzina float NULL,
        Smer float NULL,
        Upisano datetime2(0) NOT NULL CONSTRAINT DF_OP_LokomotivaGps_Upisano DEFAULT (SYSDATETIME())
    );
GO
IF @@TRANCOUNT = 0 BEGIN PRINT N'OP_075: transakcija je prekinuta greškom – ostatak skripte se ne izvršava, ništa nije upisano.'; SET NOEXEC ON; END;
-- 2. Jedinstven aktivan zadatak po tasku
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_OP_Zadatak_Aktivan' AND object_id = OBJECT_ID(N'planiranje.OP_Zadatak'))
   AND NOT EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.indexes i ON i.object_id = ic.object_id AND i.index_id = ic.index_id
                   JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                   WHERE i.name = N'UX_OP_Zadatak_Aktivan' AND i.object_id = OBJECT_ID(N'planiranje.OP_Zadatak') AND c.name = N'TaskID')
    DROP INDEX UX_OP_Zadatak_Aktivan ON planiranje.OP_Zadatak;
GO
IF @@TRANCOUNT = 0 BEGIN PRINT N'OP_075: transakcija je prekinuta greškom – ostatak skripte se ne izvršava, ništa nije upisano.'; SET NOEXEC ON; END;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_OP_Zadatak_Aktivan' AND object_id = OBJECT_ID(N'planiranje.OP_Zadatak'))
    CREATE UNIQUE INDEX UX_OP_Zadatak_Aktivan ON planiranje.OP_Zadatak(PosaoID, TaskID, Uloga, DeSifra) WHERE Status IN (N'PREDLOZEN', N'POSLAT', N'PRIHVACEN');
GO
IF @@TRANCOUNT = 0 BEGIN PRINT N'OP_075: transakcija je prekinuta greškom – ostatak skripte se ne izvršava, ništa nije upisano.'; SET NOEXEC ON; END;
-- 3. Parametri rasporeda po smenama
DECLARE @p TABLE (Kljuc nvarchar(100), StanicaID int NULL, Vrednost decimal(18, 4), Jedinica nvarchar(20), Opis nvarchar(600));
-- Kompatibilnost 80: bez višerednog VALUES.
INSERT @p
SELECT N'SMENA_MAX_H', NULL, 12, N'h', N'Najduža smena (od prvog početka do poslednjeg kraja) za raspored po smenama.'
UNION ALL SELECT N'SMENA_MAX_H_MASINOVODJA', NULL, 13, N'h', N'Najduža smena mašinovođe (odluka 11.12.2026).'
UNION ALL SELECT N'SMENA_MAX_H_PREGLEDAC', NULL, 13, N'h', N'Najduža smena pregledača kola (odluka 11.12.2026).'
UNION ALL SELECT N'MAX_PUT_DO_SMENE_MIN', NULL, 180, N'min', N'Najduži put od polazne (matične) stanice do početka smene.'
UNION ALL SELECT N'STALNI_PREGLEDAC', 277, 427, N'DeSifra', N'Pregledač koji radi svaki voz na čvoru stanice (Prijepolje teretna, odluka 11.12.2026).';
-- UX_OP_Parametri_Kljuc: jedan red po ključu, opsegu (stanica, stanica do, serija) i datumu VaziOd; postojeći se ne dira.
INSERT planiranje.OP_Parametri (Kljuc, StanicaID, Vrednost, Jedinica, Opis, Izvor, VaziOd)
SELECT p.Kljuc, p.StanicaID, p.Vrednost, p.Jedinica, p.Opis, N'OP_075', '2026-01-01'
FROM @p p
WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri x WHERE x.Kljuc = p.Kljuc AND ISNULL(x.StanicaID, -1) = ISNULL(p.StanicaID, -1)
                  AND x.StanicaDoID IS NULL AND x.SerijaID IS NULL AND x.VaziOd = '2026-01-01');
GO
IF @@TRANCOUNT = 0 BEGIN PRINT N'OP_075: transakcija je prekinuta greškom – ostatak skripte se ne izvršava, ništa nije upisano.'; SET NOEXEC ON; END;
-- 3a. Samo pregled: oznaka radnika (kao „Samo domicilna“), jug – 140, 215, 231, 398 (odluka 11.12.2026)
IF COL_LENGTH(N'planiranje.OP_OsobljePlan', N'SamoPregled') IS NULL
    ALTER TABLE planiranje.OP_OsobljePlan ADD SamoPregled bit NOT NULL CONSTRAINT DF_OP_OsobljePlan_SamoPregled DEFAULT (0);
GO
IF @@TRANCOUNT = 0 BEGIN PRINT N'OP_075: transakcija je prekinuta greškom – ostatak skripte se ne izvršava, ništa nije upisano.'; SET NOEXEC ON; END;
UPDATE planiranje.OP_OsobljePlan SET SamoPregled = 1 WHERE DeSifra IN (140, 215, 231, 398) AND SamoPregled = 0;
GO
IF @@TRANCOUNT = 0 BEGIN PRINT N'OP_075: transakcija je prekinuta greškom – ostatak skripte se ne izvršava, ništa nije upisano.'; SET NOEXEC ON; END;
-- 4. Jedan manevrista po vrsti taska
IF OBJECT_ID(N'planiranje.bkp_OP075_TaskVrstaOsoblje', N'U') IS NULL
    SELECT * INTO planiranje.bkp_OP075_TaskVrstaOsoblje FROM planiranje.OP_TaskVrstaOsoblje WHERE Uloga = N'MANEVRISTA';
GO
IF @@TRANCOUNT = 0 BEGIN PRINT N'OP_075: transakcija je prekinuta greškom – ostatak skripte se ne izvršava, ništa nije upisano.'; SET NOEXEC ON; END;
UPDATE v SET Aktivno = 0
FROM planiranje.OP_TaskVrstaOsoblje v
WHERE v.Uloga = N'MANEVRISTA' AND v.Aktivno = 1 AND ISNULL(v.Napomena, N'') <> N'Rukovalac manevre'
  AND EXISTS (SELECT 1 FROM planiranje.OP_TaskVrstaOsoblje d WHERE d.VrstaTaska = v.VrstaTaska AND d.Uloga = N'MANEVRISTA' AND d.Aktivno = 1 AND d.ID <> v.ID);
GO
IF @@TRANCOUNT = 0 BEGIN PRINT N'OP_075: transakcija je prekinuta greškom – ostatak skripte se ne izvršava, ništa nije upisano.'; SET NOEXEC ON; END;
-- Provera
SELECT OBJECT_ID(N'planiranje.OP_LokomotivaGps', N'U') AS OP_LokomotivaGps;
SELECT c.name AS KolonaIndeksa FROM sys.index_columns ic JOIN sys.indexes i ON i.object_id = ic.object_id AND i.index_id = ic.index_id
JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE i.name = N'UX_OP_Zadatak_Aktivan' AND i.object_id = OBJECT_ID(N'planiranje.OP_Zadatak') ORDER BY ic.key_ordinal;
SELECT Kljuc, StanicaID, Vrednost FROM planiranje.OP_Parametri WHERE Izvor = N'OP_075' ORDER BY Kljuc, Vrednost;
SELECT DeSifra, SamoPregled FROM planiranje.OP_OsobljePlan WHERE SamoPregled = 1;
SELECT VrstaTaska, COUNT(*) AS AktivnihManevrista FROM planiranje.OP_TaskVrstaOsoblje WHERE Uloga = N'MANEVRISTA' AND Aktivno = 1 GROUP BY VrstaTaska;
GO
IF @@TRANCOUNT = 0 BEGIN PRINT N'OP_075: transakcija je prekinuta greškom – ostatak skripte se ne izvršava, ništa nije upisano.'; SET NOEXEC ON; END;
IF (SELECT Potvrdi FROM #Cfg) = 1
BEGIN
    COMMIT;
    PRINT N'OP_075: COMMIT – ispravke test okruženja su upisane.';
END
ELSE
BEGIN
    ROLLBACK;
    PRINT N'OP_075: PROBA – ROLLBACK (provera prošla). Za upis pokrenuti sa -Potvrdi.';
END
GO
SET NOEXEC OFF;
GO
