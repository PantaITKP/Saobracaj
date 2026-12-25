/* =====================================================================
   OP_088_Rezervna_kopija_pre_022b.sql
   Mobile 022b – Gvoić Jovan (141), N 24.12. (Stefan, 25.12.2026): snimak stanja PRE upisa stvarnih smena za 23. i 24.12. i nastavka turnusa od 25.12.
   Upis radi Saobracaj (probni program van git-a poziva iste metode kao forme Turnusi i Osoblje: TurnusPlanRepo.UpisiPromenu,
   Preracunaj, TurnusVrsteRepo.PotvrdiRadniDan) i pri tome menja:
     - planiranje.OP_TurnusPlanDan i OP_Smena (23. i 24.12. ručno po spisku, od 25.12. preračun),
     - planiranje.OP_TurnusPomakPromena (faza od 25.12.),
     - planiranje.OP_TurnusPotvrdjenDan (potvrđen radni dan za Na poziv i Dežurstvo 24h).
   Ostale tabele (OP_OsobljePlan, OP_TurnusPar, OP_TurnusPeriodRadnik, OP_OsobljeKodKuce) kopiraju se kao i u OP_086, radi vraćanja.
   Ova skripta ništa ne menja u tim tabelama: samo pravi kopije planiranje.bkp_OP088_* (kolona Serija = vreme pokretanja).
   Istorije ostaju kao trag. Test podaci 298 i 131 se ne kopiraju i ne diraju.
   Vraćanje: OP_088_Vracanje.sql.
   Pravila: SQL Server 2008 R2, nivo 80. Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_088_Rezervna_kopija_pre_022b.sql [-Potvrdi].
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
DECLARE @Commit bit, @Serija datetime, @Od datetime, @a int, @b int, @c int, @d int, @e int, @f int, @g int, @h int, @greske int;
SELECT @Commit = Potvrdi FROM #Cfg;
SET @Serija = GETDATE();
SET @Od = '20261222';
SET @greske = 0;
PRINT N'=== OP_088 | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';
IF OBJECT_ID(N'planiranje.OP_OsobljeKodKuce', N'U') IS NULL
BEGIN
    PRINT N'Nema planiranje.OP_OsobljeKodKuce – prvo OP_084. Ništa nije menjano.';
    RETURN;
END
BEGIN TRANSACTION;
IF OBJECT_ID(N'planiranje.bkp_OP088_PlanDan', N'U') IS NULL
    SELECT CAST(ID AS int) AS ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Izmenio, DatumIzmene,
           Napomena, MaticnaStanicaID, Odsustvo, OJStanicaID, CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP088_PlanDan FROM planiranje.OP_TurnusPlanDan WHERE 1 = 0;
IF OBJECT_ID(N'planiranje.bkp_OP088_Smena', N'U') IS NULL
    SELECT CAST(ID AS int) AS ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, LokacijaPosleStanicaID, Izmenio, Razlog, UmestoDeSifra, PlanDanID,
           CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP088_Smena FROM planiranje.OP_Smena WHERE 1 = 0;
IF OBJECT_ID(N'planiranje.bkp_OP088_PomakPromena', N'U') IS NULL
    SELECT CAST(ID AS int) AS ID, DeSifra, OdDatuma, TurnusID, Pomak, Razlog, PromenioUloga, Izmenio, DatumIzmene, CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP088_PomakPromena FROM planiranje.OP_TurnusPomakPromena WHERE 1 = 0;
IF OBJECT_ID(N'planiranje.bkp_OP088_OsobljePlan', N'U') IS NULL
    SELECT DeSifra, TurnusID, TurnusPomak, TurnusGrupa, Izmenio, CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP088_OsobljePlan FROM planiranje.OP_OsobljePlan WHERE 1 = 0;
IF OBJECT_ID(N'planiranje.bkp_OP088_Par', N'U') IS NULL
    SELECT CAST(ID AS int) AS ID, DeSifraA, DeSifraB, Vrsta, TurnusID, [Od], [Do], PeriodDana, Napomena, Aktivan, Kreirao, Kreirano, Izmenio, DatumIzmene,
           CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP088_Par FROM planiranje.OP_TurnusPar WHERE 1 = 0;
IF OBJECT_ID(N'planiranje.bkp_OP088_PeriodRadnik', N'U') IS NULL
    SELECT CAST(ID AS int) AS ID, DeSifra, Godina, Mesec, PocetakJednom, Izmenio, DatumIzmene, CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP088_PeriodRadnik FROM planiranje.OP_TurnusPeriodRadnik WHERE 1 = 0;
IF OBJECT_ID(N'planiranje.bkp_OP088_KodKuce', N'U') IS NULL
    SELECT CAST(ID AS int) AS ID, DeSifra, DanOd, DanDo, VaziOd, VaziDo, PrviDanPosle, Napomena, Aktivan, Kreirao, Kreirano, Izmenio, DatumIzmene,
           CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP088_KodKuce FROM planiranje.OP_OsobljeKodKuce WHERE 1 = 0;
IF OBJECT_ID(N'planiranje.bkp_OP088_PotvrdjenDan', N'U') IS NULL
    SELECT CAST(ID AS int) AS ID, DeSifra, Datum, TurnusID, [Od], [Do], Izvor, Forma, Potvrdio, Kada, Napomena, Ponisteno, Ponistio, RazlogPonistenja,
           CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP088_PotvrdjenDan FROM planiranje.OP_TurnusPotvrdjenDan WHERE 1 = 0;

INSERT planiranje.bkp_OP088_PlanDan SELECT pd.ID, pd.DeSifra, pd.Datum, pd.TurnusID, pd.StavkaRB, pd.PraviloDanID, pd.Varijanta, pd.Tip, pd.[Od], pd.[Do], pd.Status,
       pd.PromenioUloga, pd.Izmenio, pd.DatumIzmene, pd.Napomena, pd.MaticnaStanicaID, pd.Odsustvo, pd.OJStanicaID, @Serija
FROM planiranje.OP_TurnusPlanDan pd WHERE pd.Datum >= @Od AND pd.DeSifra NOT IN (298, 131);
SET @a = @@ROWCOUNT;
INSERT planiranje.bkp_OP088_Smena SELECT s.ID, s.DeSifra, s.Datum, s.Vrsta, s.[Od], s.[Do], s.Izvor, s.LokacijaPosleStanicaID, s.Izmenio, s.Razlog, s.UmestoDeSifra, s.PlanDanID, @Serija
FROM planiranje.OP_Smena s WHERE s.DeSifra NOT IN (298, 131) AND (s.Datum >= @Od OR s.PlanDanID IN (SELECT x.ID FROM planiranje.OP_TurnusPlanDan x WHERE x.Datum >= @Od));
SET @b = @@ROWCOUNT;
INSERT planiranje.bkp_OP088_PomakPromena SELECT ID, DeSifra, OdDatuma, TurnusID, Pomak, Razlog, PromenioUloga, Izmenio, DatumIzmene, @Serija FROM planiranje.OP_TurnusPomakPromena;
SET @c = @@ROWCOUNT;
INSERT planiranje.bkp_OP088_OsobljePlan SELECT DeSifra, TurnusID, TurnusPomak, TurnusGrupa, Izmenio, @Serija FROM planiranje.OP_OsobljePlan;
SET @d = @@ROWCOUNT;
INSERT planiranje.bkp_OP088_Par SELECT ID, DeSifraA, DeSifraB, Vrsta, TurnusID, [Od], [Do], PeriodDana, Napomena, Aktivan, Kreirao, Kreirano, Izmenio, DatumIzmene, @Serija FROM planiranje.OP_TurnusPar;
SET @e = @@ROWCOUNT;
INSERT planiranje.bkp_OP088_PeriodRadnik SELECT ID, DeSifra, Godina, Mesec, PocetakJednom, Izmenio, DatumIzmene, @Serija FROM planiranje.OP_TurnusPeriodRadnik;
SET @f = @@ROWCOUNT;
INSERT planiranje.bkp_OP088_KodKuce SELECT ID, DeSifra, DanOd, DanDo, VaziOd, VaziDo, PrviDanPosle, Napomena, Aktivan, Kreirao, Kreirano, Izmenio, DatumIzmene, @Serija FROM planiranje.OP_OsobljeKodKuce;
SET @g = @@ROWCOUNT;
INSERT planiranje.bkp_OP088_PotvrdjenDan SELECT ID, DeSifra, Datum, TurnusID, [Od], [Do], Izvor, Forma, Potvrdio, Kada, Napomena, Ponisteno, Ponistio, RazlogPonistenja, @Serija
FROM planiranje.OP_TurnusPotvrdjenDan;
SET @h = @@ROWCOUNT;
PRINT N'Serija ' + CONVERT(nvarchar(23), @Serija, 121) + N': PlanDan od 22.12. ' + CAST(@a AS nvarchar(10)) + N', Smena ' + CAST(@b AS nvarchar(10)) +
      N', PomakPromena ' + CAST(@c AS nvarchar(10)) + N', OsobljePlan ' + CAST(@d AS nvarchar(10)) + N', Par ' + CAST(@e AS nvarchar(10)) +
      N', PeriodRadnik ' + CAST(@f AS nvarchar(10)) + N', KodKuce ' + CAST(@g AS nvarchar(10)) + N', PotvrdjenDan ' + CAST(@h AS nvarchar(10)) + N'.';
IF @a <> (SELECT COUNT(*) FROM planiranje.OP_TurnusPlanDan WHERE Datum >= @Od AND DeSifra NOT IN (298, 131))
   OR @c <> (SELECT COUNT(*) FROM planiranje.OP_TurnusPomakPromena) OR @d <> (SELECT COUNT(*) FROM planiranje.OP_OsobljePlan)
   OR @e <> (SELECT COUNT(*) FROM planiranje.OP_TurnusPar) OR @f <> (SELECT COUNT(*) FROM planiranje.OP_TurnusPeriodRadnik)
   OR @g <> (SELECT COUNT(*) FROM planiranje.OP_OsobljeKodKuce) OR @a = 0
   OR @h <> (SELECT COUNT(*) FROM planiranje.OP_TurnusPotvrdjenDan)
BEGIN PRINT N'PROVERA: kopija nema sve redove.'; SET @greske = 1; END
SELECT N'Plan od 22.12. po danu (stanje pre 022b)' AS Pregled, Datum, COUNT(*) AS Dana, SUM(CASE WHEN PromenioUloga = 'G' THEN 0 ELSE 1 END) AS NisuGenerator
FROM planiranje.OP_TurnusPlanDan WHERE Datum BETWEEN @Od AND '20261228' AND DeSifra NOT IN (298, 131) GROUP BY Datum ORDER BY Datum;

IF @greske > 0 BEGIN ROLLBACK TRANSACTION; PRINT N'PROVERA PALA – ROLLBACK.'; END
ELSE IF @Commit = 1 BEGIN COMMIT TRANSACTION; PRINT N'COMMIT – kopije bkp_OP088_* upisane.'; END
ELSE BEGIN ROLLBACK TRANSACTION; PRINT N'PROBA – ROLLBACK (provera prošla). Za upis: Pokreni-OpSql.ps1 -Fajl OP_088_Rezervna_kopija_pre_022b.sql -Potvrdi'; END
GO
