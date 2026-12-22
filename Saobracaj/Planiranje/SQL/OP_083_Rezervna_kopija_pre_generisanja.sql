/* =====================================================================
   OP_083_Rezervna_kopija_pre_generisanja.sql
   Mobile 019 (Stefan, 22.12.2026): snimak stanja koje menja novi plan po Excelu, PRE upisa.
   Upis plana radi Saobracaj (probni program van git-a poziva iste metode kao forma Turnusi: TurnusPlanRepo.Generisi,
   UpisiPromenu, TurnusVrsteRepo.DodajPar) i pri tome menja:
     - planiranje.OP_TurnusPomakPromena (izmene turnusa / faza od 22.12., parovi, naslednici; istorija ostaje kao trag),
     - planiranje.OP_OsobljePlan (TurnusPomak / TurnusGrupa – samo ako generator dodeli nov pomak),
     - planiranje.OP_TurnusPar (novi parovi / naslednici),
     - planiranje.OP_TurnusStanica (datum početka grupe – ostaje isti, kopija za svaki slučaj),
     - planiranje.OP_TurnusPeriodRadnik (početak bloka kod kuće, ako se pomera),
     - planiranje.OP_TurnusPlanDan i OP_Smena (nov plan) – vraća ih OP_082_Vracanje.sql (briše plan od 01.12. i vraća stari).
   Ova skripta ništa ne menja u tim tabelama: samo pravi kopije planiranje.bkp_OP083_* (kolona Serija = vreme pokretanja).
   Vraćanje: OP_083_Vracanje.sql (izmene, dodele, parovi, grupe), pa OP_082_Vracanje.sql (plan).
   Pravila: SQL Server 2008 R2, nivo 80. Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_083_Rezervna_kopija_pre_generisanja.sql [-Potvrdi].
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ARITHABORT ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI   (0 = proba / ROLLBACK, 1 = COMMIT)
GO
DECLARE @Commit bit, @Serija datetime, @a int, @b int, @c int, @d int, @e int, @greske int;
SELECT @Commit = Potvrdi FROM #Cfg;
SET @Serija = GETDATE();
SET @greske = 0;
PRINT N'=== OP_083 | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';
BEGIN TRANSACTION;
IF OBJECT_ID(N'planiranje.bkp_OP083_PomakPromena', N'U') IS NULL
    SELECT CAST(ID AS int) AS ID, DeSifra, OdDatuma, TurnusID, Pomak, Razlog, PromenioUloga, Izmenio, DatumIzmene, CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP083_PomakPromena FROM planiranje.OP_TurnusPomakPromena WHERE 1 = 0;
IF OBJECT_ID(N'planiranje.bkp_OP083_OsobljePlan', N'U') IS NULL
    SELECT DeSifra, TurnusID, TurnusPomak, TurnusGrupa, Izmenio, CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP083_OsobljePlan FROM planiranje.OP_OsobljePlan WHERE 1 = 0;
IF OBJECT_ID(N'planiranje.bkp_OP083_Par', N'U') IS NULL
    SELECT CAST(ID AS int) AS ID, DeSifraA, DeSifraB, Vrsta, TurnusID, [Od], [Do], PeriodDana, Napomena, Aktivan, Kreirao, Kreirano, Izmenio, DatumIzmene,
           CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP083_Par FROM planiranje.OP_TurnusPar WHERE 1 = 0;
IF OBJECT_ID(N'planiranje.bkp_OP083_Stanica', N'U') IS NULL
    SELECT Vrsta, MaticnaStanicaID, DatumPocetka, Izmenio, DatumIzmene, CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP083_Stanica FROM planiranje.OP_TurnusStanica WHERE 1 = 0;
IF OBJECT_ID(N'planiranje.bkp_OP083_PeriodRadnik', N'U') IS NULL
    SELECT CAST(ID AS int) AS ID, DeSifra, Godina, Mesec, PocetakJednom, Izmenio, DatumIzmene, CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP083_PeriodRadnik FROM planiranje.OP_TurnusPeriodRadnik WHERE 1 = 0;

INSERT planiranje.bkp_OP083_PomakPromena SELECT ID, DeSifra, OdDatuma, TurnusID, Pomak, Razlog, PromenioUloga, Izmenio, DatumIzmene, @Serija FROM planiranje.OP_TurnusPomakPromena;
SET @a = @@ROWCOUNT;
INSERT planiranje.bkp_OP083_OsobljePlan SELECT DeSifra, TurnusID, TurnusPomak, TurnusGrupa, Izmenio, @Serija FROM planiranje.OP_OsobljePlan;
SET @b = @@ROWCOUNT;
INSERT planiranje.bkp_OP083_Par SELECT ID, DeSifraA, DeSifraB, Vrsta, TurnusID, [Od], [Do], PeriodDana, Napomena, Aktivan, Kreirao, Kreirano, Izmenio, DatumIzmene, @Serija FROM planiranje.OP_TurnusPar;
SET @c = @@ROWCOUNT;
INSERT planiranje.bkp_OP083_Stanica SELECT Vrsta, MaticnaStanicaID, DatumPocetka, Izmenio, DatumIzmene, @Serija FROM planiranje.OP_TurnusStanica;
SET @d = @@ROWCOUNT;
INSERT planiranje.bkp_OP083_PeriodRadnik SELECT ID, DeSifra, Godina, Mesec, PocetakJednom, Izmenio, DatumIzmene, @Serija FROM planiranje.OP_TurnusPeriodRadnik;
SET @e = @@ROWCOUNT;
PRINT N'Serija ' + CONVERT(nvarchar(23), @Serija, 121) + N': PomakPromena ' + CAST(@a AS nvarchar(10)) + N', OsobljePlan ' + CAST(@b AS nvarchar(10)) +
      N', Par ' + CAST(@c AS nvarchar(10)) + N', Stanica ' + CAST(@d AS nvarchar(10)) + N', PeriodRadnik ' + CAST(@e AS nvarchar(10)) + N'.';
IF @a <> (SELECT COUNT(*) FROM planiranje.OP_TurnusPomakPromena) OR @b <> (SELECT COUNT(*) FROM planiranje.OP_OsobljePlan)
   OR @c <> (SELECT COUNT(*) FROM planiranje.OP_TurnusPar) OR @d <> (SELECT COUNT(*) FROM planiranje.OP_TurnusStanica)
   OR @e <> (SELECT COUNT(*) FROM planiranje.OP_TurnusPeriodRadnik)
BEGIN PRINT N'PROVERA: kopija nema sve redove.'; SET @greske = 1; END
SELECT N'Izmene turnusa od 22.12. (stanje pre 019)' AS Pregled, p.DeSifra, p.OdDatuma, p.TurnusID, p.Pomak, p.Razlog FROM planiranje.OP_TurnusPomakPromena p
WHERE p.OdDatuma >= '20261222' AND p.DeSifra NOT IN (298, 131) ORDER BY p.DeSifra, p.OdDatuma;

IF @greske > 0 BEGIN ROLLBACK TRANSACTION; PRINT N'PROVERA PALA – ROLLBACK.'; END
ELSE IF @Commit = 1 BEGIN COMMIT TRANSACTION; PRINT N'COMMIT – kopije bkp_OP083_* upisane.'; END
ELSE BEGIN ROLLBACK TRANSACTION; PRINT N'PROBA – ROLLBACK (provera prošla). Za upis: Pokreni-OpSql.ps1 -Fajl OP_083_Rezervna_kopija_pre_generisanja.sql -Potvrdi'; END
GO
