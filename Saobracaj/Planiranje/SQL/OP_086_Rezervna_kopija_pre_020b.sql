/* =====================================================================
   OP_086_Rezervna_kopija_pre_020b.sql
  Mobile 020b (odgovori Stefana, 23.12.2026): snimak stanja posle 020, PRE dopune (Zec 29.12., noćna pre odlaska kući, grupa O 225).
   Upis radi Saobracaj (probni program van git-a poziva iste metode kao forme Turnusi i Osoblje: TurnusPlanRepo.UpisiPromenu,
   Preracunaj, DodajKalendar, TurnusVrsteRepo.DodajPar / ZatvoriPar) i pri tome menja:
     - planiranje.OP_TurnusPlanDan i OP_Smena od 22.12.2026 (22. i 23.12. ručno po tabeli, od 24.12. preračun),
     - planiranje.OP_TurnusPomakPromena (faza od 24.12., parovi),
     - planiranje.OP_OsobljePlan (TurnusPomak – samo ako generator dodeli nov pomak),
     - planiranje.OP_TurnusPar (PAR #9 se zatvara, NASLEDNIK Zec/Radovanov, PAR Tot/Radovac),
     - planiranje.OP_TurnusPeriodRadnik (početak bloka kod kuće),
     - planiranje.OP_OsobljeKodKuce (kalendar „kod kuće“ za 10 zaposlenih, OP_084).
   Ova skripta ništa ne menja u tim tabelama: samo pravi kopije planiranje.bkp_OP086_* (kolona Serija = vreme pokretanja).
   Istorije (OP_TurnusPlanDanIstorija, OP_TurnusPomakPromenaIstorija, OP_TurnusParIstorija, OP_OsobljeKodKuceIstorija) ostaju kao trag.
   Test podaci 298 i 131 se ne kopiraju i ne diraju.
   Vraćanje: OP_086_Vracanje.sql.
   Pravila: SQL Server 2008 R2, nivo 80. Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_086_Rezervna_kopija_pre_020b.sql [-Potvrdi].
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
DECLARE @Commit bit, @Serija datetime, @Od datetime, @a int, @b int, @c int, @d int, @e int, @f int, @g int, @greske int;
SELECT @Commit = Potvrdi FROM #Cfg;
SET @Serija = GETDATE();
SET @Od = '20261222';
SET @greske = 0;
PRINT N'=== OP_086 | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';
IF OBJECT_ID(N'planiranje.OP_OsobljeKodKuce', N'U') IS NULL
BEGIN
    PRINT N'Nema planiranje.OP_OsobljeKodKuce – prvo OP_084. Ništa nije menjano.';
    RETURN;
END
BEGIN TRANSACTION;
IF OBJECT_ID(N'planiranje.bkp_OP086_PlanDan', N'U') IS NULL
    SELECT CAST(ID AS int) AS ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Izmenio, DatumIzmene,
           Napomena, MaticnaStanicaID, Odsustvo, OJStanicaID, CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP086_PlanDan FROM planiranje.OP_TurnusPlanDan WHERE 1 = 0;
IF OBJECT_ID(N'planiranje.bkp_OP086_Smena', N'U') IS NULL
    SELECT CAST(ID AS int) AS ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, LokacijaPosleStanicaID, Izmenio, Razlog, UmestoDeSifra, PlanDanID,
           CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP086_Smena FROM planiranje.OP_Smena WHERE 1 = 0;
IF OBJECT_ID(N'planiranje.bkp_OP086_PomakPromena', N'U') IS NULL
    SELECT CAST(ID AS int) AS ID, DeSifra, OdDatuma, TurnusID, Pomak, Razlog, PromenioUloga, Izmenio, DatumIzmene, CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP086_PomakPromena FROM planiranje.OP_TurnusPomakPromena WHERE 1 = 0;
IF OBJECT_ID(N'planiranje.bkp_OP086_OsobljePlan', N'U') IS NULL
    SELECT DeSifra, TurnusID, TurnusPomak, TurnusGrupa, Izmenio, CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP086_OsobljePlan FROM planiranje.OP_OsobljePlan WHERE 1 = 0;
IF OBJECT_ID(N'planiranje.bkp_OP086_Par', N'U') IS NULL
    SELECT CAST(ID AS int) AS ID, DeSifraA, DeSifraB, Vrsta, TurnusID, [Od], [Do], PeriodDana, Napomena, Aktivan, Kreirao, Kreirano, Izmenio, DatumIzmene,
           CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP086_Par FROM planiranje.OP_TurnusPar WHERE 1 = 0;
IF OBJECT_ID(N'planiranje.bkp_OP086_PeriodRadnik', N'U') IS NULL
    SELECT CAST(ID AS int) AS ID, DeSifra, Godina, Mesec, PocetakJednom, Izmenio, DatumIzmene, CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP086_PeriodRadnik FROM planiranje.OP_TurnusPeriodRadnik WHERE 1 = 0;
IF OBJECT_ID(N'planiranje.bkp_OP086_KodKuce', N'U') IS NULL
    SELECT CAST(ID AS int) AS ID, DeSifra, DanOd, DanDo, VaziOd, VaziDo, PrviDanPosle, Napomena, Aktivan, Kreirao, Kreirano, Izmenio, DatumIzmene,
           CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP086_KodKuce FROM planiranje.OP_OsobljeKodKuce WHERE 1 = 0;

INSERT planiranje.bkp_OP086_PlanDan SELECT pd.ID, pd.DeSifra, pd.Datum, pd.TurnusID, pd.StavkaRB, pd.PraviloDanID, pd.Varijanta, pd.Tip, pd.[Od], pd.[Do], pd.Status,
       pd.PromenioUloga, pd.Izmenio, pd.DatumIzmene, pd.Napomena, pd.MaticnaStanicaID, pd.Odsustvo, pd.OJStanicaID, @Serija
FROM planiranje.OP_TurnusPlanDan pd WHERE pd.Datum >= @Od AND pd.DeSifra NOT IN (298, 131);
SET @a = @@ROWCOUNT;
INSERT planiranje.bkp_OP086_Smena SELECT s.ID, s.DeSifra, s.Datum, s.Vrsta, s.[Od], s.[Do], s.Izvor, s.LokacijaPosleStanicaID, s.Izmenio, s.Razlog, s.UmestoDeSifra, s.PlanDanID, @Serija
FROM planiranje.OP_Smena s WHERE s.DeSifra NOT IN (298, 131) AND (s.Datum >= @Od OR s.PlanDanID IN (SELECT x.ID FROM planiranje.OP_TurnusPlanDan x WHERE x.Datum >= @Od));
SET @b = @@ROWCOUNT;
INSERT planiranje.bkp_OP086_PomakPromena SELECT ID, DeSifra, OdDatuma, TurnusID, Pomak, Razlog, PromenioUloga, Izmenio, DatumIzmene, @Serija FROM planiranje.OP_TurnusPomakPromena;
SET @c = @@ROWCOUNT;
INSERT planiranje.bkp_OP086_OsobljePlan SELECT DeSifra, TurnusID, TurnusPomak, TurnusGrupa, Izmenio, @Serija FROM planiranje.OP_OsobljePlan;
SET @d = @@ROWCOUNT;
INSERT planiranje.bkp_OP086_Par SELECT ID, DeSifraA, DeSifraB, Vrsta, TurnusID, [Od], [Do], PeriodDana, Napomena, Aktivan, Kreirao, Kreirano, Izmenio, DatumIzmene, @Serija FROM planiranje.OP_TurnusPar;
SET @e = @@ROWCOUNT;
INSERT planiranje.bkp_OP086_PeriodRadnik SELECT ID, DeSifra, Godina, Mesec, PocetakJednom, Izmenio, DatumIzmene, @Serija FROM planiranje.OP_TurnusPeriodRadnik;
SET @f = @@ROWCOUNT;
INSERT planiranje.bkp_OP086_KodKuce SELECT ID, DeSifra, DanOd, DanDo, VaziOd, VaziDo, PrviDanPosle, Napomena, Aktivan, Kreirao, Kreirano, Izmenio, DatumIzmene, @Serija FROM planiranje.OP_OsobljeKodKuce;
SET @g = @@ROWCOUNT;
PRINT N'Serija ' + CONVERT(nvarchar(23), @Serija, 121) + N': PlanDan od 22.12. ' + CAST(@a AS nvarchar(10)) + N', Smena ' + CAST(@b AS nvarchar(10)) +
      N', PomakPromena ' + CAST(@c AS nvarchar(10)) + N', OsobljePlan ' + CAST(@d AS nvarchar(10)) + N', Par ' + CAST(@e AS nvarchar(10)) +
      N', PeriodRadnik ' + CAST(@f AS nvarchar(10)) + N', KodKuce ' + CAST(@g AS nvarchar(10)) + N'.';
IF @a <> (SELECT COUNT(*) FROM planiranje.OP_TurnusPlanDan WHERE Datum >= @Od AND DeSifra NOT IN (298, 131))
   OR @c <> (SELECT COUNT(*) FROM planiranje.OP_TurnusPomakPromena) OR @d <> (SELECT COUNT(*) FROM planiranje.OP_OsobljePlan)
   OR @e <> (SELECT COUNT(*) FROM planiranje.OP_TurnusPar) OR @f <> (SELECT COUNT(*) FROM planiranje.OP_TurnusPeriodRadnik)
   OR @g <> (SELECT COUNT(*) FROM planiranje.OP_OsobljeKodKuce) OR @a = 0
BEGIN PRINT N'PROVERA: kopija nema sve redove.'; SET @greske = 1; END
SELECT N'Plan od 22.12. po danu (stanje pre 020b)' AS Pregled, Datum, COUNT(*) AS Dana, SUM(CASE WHEN PromenioUloga = 'G' THEN 0 ELSE 1 END) AS NisuGenerator
FROM planiranje.OP_TurnusPlanDan WHERE Datum BETWEEN @Od AND '20261227' AND DeSifra NOT IN (298, 131) GROUP BY Datum ORDER BY Datum;

IF @greske > 0 BEGIN ROLLBACK TRANSACTION; PRINT N'PROVERA PALA – ROLLBACK.'; END
ELSE IF @Commit = 1 BEGIN COMMIT TRANSACTION; PRINT N'COMMIT – kopije bkp_OP086_* upisane.'; END
ELSE BEGIN ROLLBACK TRANSACTION; PRINT N'PROBA – ROLLBACK (provera prošla). Za upis: Pokreni-OpSql.ps1 -Fajl OP_086_Rezervna_kopija_pre_020b.sql -Potvrdi'; END
GO
