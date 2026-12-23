/* =====================================================================
   OP_082_Brisanje_plana_od_20261201.sql
   Mobile 018 / 019 (Stefan, 22.12.2026): briše se sav plan turnusa od 01.12.2026 (i prošli dani), da bi se plan generisao ponovo
   od 22.12.2026 po Stefanovoj tabeli (019). Zamenjuje predlog iz 018 (019: Claude sme sam da pokrene i -Potvrdi).

   Briše se (samo Datum >= 01.12.2026, svi turnusi, svi zaposleni OSIM 298 i 131 – test podaci 017 se ne diraju):
   1. planiranje.OP_Smena sa Izvor = 'TURNUS' vezane za te dane plana;
   2. ručne smene (Izvor <> 'TURNUS') vezane za te dane se NE brišu – samo se odvezuju (PlanDanID = NULL);
   3. planiranje.OP_TurnusPlanDan – ti redovi (generisani, potvrđeni i ručni; spisak ne-G redova ide u ispis).

   Ostaje (provera pre/posle, kontrolni zbir): definicije turnusa (OP_Turnus, stavke, pravila dana, vrste, ograničenja),
   dodele i pomaci (OP_OsobljePlan, OP_TurnusPomakPromena, OP_TurnusStanica, OP_TurnusPeriodRadnik), parovi (OP_TurnusPar),
   odsustva (OP_Odsustvo), zaključani dani (OP_TurnusPlanDanZakljucan), zahtevi (dbo.EvidencijaZahteva, Mobile_TurnusZahtev),
   objave, istorija plana (OP_TurnusPlanDanIstorija – ostaje kao trag), plan pre 01.12.2026, plan i smene 298 i 131, ručne smene.

   Prošli dani: okidači TR_OP_TurnusPlanDan_ProsliDani i TR_OP_Smena_ProsliDani propuštaju samo administratorsku skriptu
   (SET CONTEXT_INFO 0x4B50 na istoj vezi) – skripta ga postavlja na početku i briše na kraju. Okidači se ne menjaju.

   Rezervna kopija (u istoj transakciji, pre brisanja): planiranje.bkp_OP082_PlanDan i planiranje.bkp_OP082_Smena (kolona Serija = vreme
   pokretanja). Vraćanje: OP_082_Vracanje.sql (proba, pa -Potvrdi).

   Pravila: SQL Server 2008 R2, nivo kompatibilnosti 80 (bez TRY_CONVERT, IIF, THROW, CONCAT, OFFSET, APPLY, CTE).
   dbo se samo čita. Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_082_Brisanje_plana_od_20261201.sql [-Potvrdi] (0 = proba / ROLLBACK, 1 = COMMIT).
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ARITHABORT ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI   (0 = proba / ROLLBACK, 1 = COMMIT)
CREATE TABLE #Stanje (Faza nvarchar(10) NOT NULL, Stavka nvarchar(80) NOT NULL, Redova int NULL, Kontrola int NULL);
CREATE TABLE #Brise (ID int NOT NULL PRIMARY KEY);
GO
DECLARE @Commit bit, @Od datetime, @Serija datetime, @n int;
SELECT @Commit = Potvrdi FROM #Cfg;
SET @Od = '20261201';
SET @Serija = GETDATE();
PRINT N'=== OP_082 | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';
SET CONTEXT_INFO 0x4B50;

-- ---------- Stanje PRE ----------
INSERT #Stanje SELECT N'PRE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Turnus;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusStavka', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusStavka;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusPraviloDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPraviloDan;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusVrsta', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusVrsta;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusOgranicenjeVeza', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusOgranicenjeVeza;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusPar', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPar;
INSERT #Stanje SELECT N'PRE', N'OP_OsobljePlan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, TurnusID, TurnusPomak, TurnusGrupa, OJStanicaID, MaticnaStanicaID, Aktivan, UPlaniranju)) FROM planiranje.OP_OsobljePlan;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusPomakPromena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPomakPromena;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusStanica', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusStanica;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusPeriodRadnik', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPeriodRadnik;
INSERT #Stanje SELECT N'PRE', N'OP_Odsustvo', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Odsustvo;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusPlanDanZakljucan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDanZakljucan;
INSERT #Stanje SELECT N'PRE', N'Mobile_TurnusZahtev', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.Mobile_TurnusZahtev;
INSERT #Stanje SELECT N'PRE', N'Mobile_TurnusObjava', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.Mobile_TurnusObjava;
INSERT #Stanje SELECT N'PRE', N'dbo.EvidencijaZahteva', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID)) FROM dbo.EvidencijaZahteva;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusPlanDanIstorija', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDanIstorija;
INSERT #Stanje SELECT N'PRE', N'Plan pre 01.12.', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDan WHERE Datum < @Od;
INSERT #Stanje SELECT N'PRE', N'Plan 298 i 131', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDan WHERE DeSifra IN (298, 131);
INSERT #Stanje SELECT N'PRE', N'Smene 298 i 131', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Smena WHERE DeSifra IN (298, 131);
INSERT #Stanje SELECT N'PRE', N'Smene pre 01.12.', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Smena WHERE Datum < @Od;
INSERT #Stanje SELECT N'PRE', N'Rucne smene (bez PlanDanID)', COUNT(*),
       CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, LokacijaPosleStanicaID, Izmenio, Razlog, UmestoDeSifra))
       FROM planiranje.OP_Smena WHERE Izvor <> N'TURNUS';

-- ---------- Šta se briše ----------
INSERT #Brise (ID) SELECT ID FROM planiranje.OP_TurnusPlanDan WHERE Datum >= @Od AND DeSifra NOT IN (298, 131);
SELECT @n = COUNT(*) FROM #Brise;
PRINT N'Dana plana za brisanje (od 01.12.2026, bez 298 i 131): ' + CAST(@n AS nvarchar(10));

SELECT N'Po turnusu' AS Pregled, pd.TurnusID, t.Naziv, COUNT(*) AS Dana, COUNT(DISTINCT pd.DeSifra) AS Radnika, MIN(pd.Datum) AS Od, MAX(pd.Datum) AS Do,
       SUM(CASE WHEN pd.Datum < CAST(CONVERT(char(8), GETDATE(), 112) AS datetime) THEN 1 ELSE 0 END) AS ProslihDana
FROM planiranje.OP_TurnusPlanDan pd JOIN #Brise b ON b.ID = pd.ID LEFT JOIN planiranje.OP_Turnus t ON t.ID = pd.TurnusID
GROUP BY pd.TurnusID, t.Naziv ORDER BY pd.TurnusID;

SELECT N'Nisu G/P (ručni ili potvrđeni) – brišu se, ostaju u rezervnoj kopiji' AS Pregled, pd.ID, pd.DeSifra, pd.Datum, pd.TurnusID, pd.Tip, pd.Status, pd.PromenioUloga, pd.Izmenio, pd.Napomena
FROM planiranje.OP_TurnusPlanDan pd JOIN #Brise b ON b.ID = pd.ID WHERE NOT (pd.PromenioUloga = 'G' AND pd.Status = 'P') ORDER BY pd.Datum, pd.DeSifra;

SELECT N'Smene vezane za te dane' AS Pregled, s.Izvor, COUNT(*) AS Smena FROM planiranje.OP_Smena s JOIN #Brise b ON b.ID = s.PlanDanID GROUP BY s.Izvor;
SELECT N'Rucne smene koje se odvezuju (PlanDanID = NULL)' AS Pregled, s.ID, s.DeSifra, s.Datum, s.Vrsta, s.Izvor, s.PlanDanID, s.Razlog
FROM planiranje.OP_Smena s JOIN #Brise b ON b.ID = s.PlanDanID WHERE s.Izvor <> N'TURNUS';
SELECT N'Zahtevi izmene smene koji pokazuju na brisani dan (TrenutniPlanDanID ostaje kao trag)' AS Pregled, z.ID, z.DeSifra, z.TrenutniPlanDanID, z.Status
FROM planiranje.Mobile_TurnusZahtev z JOIN #Brise b ON b.ID = z.TrenutniPlanDanID;
GO
DECLARE @Commit bit, @Serija datetime, @nPlan int, @nSmena int, @nOdv int, @nBkpP int, @nBkpS int;
SELECT @Commit = Potvrdi FROM #Cfg;
SET @Serija = GETDATE();
BEGIN TRANSACTION;

-- ---------- Rezervna kopija ----------
IF OBJECT_ID(N'planiranje.bkp_OP082_PlanDan', N'U') IS NULL
    SELECT CAST(ID AS int) AS ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Izmenio, DatumIzmene,
           Napomena, MaticnaStanicaID, Odsustvo, OJStanicaID, CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP082_PlanDan FROM planiranje.OP_TurnusPlanDan WHERE 1 = 0;
IF OBJECT_ID(N'planiranje.bkp_OP082_Smena', N'U') IS NULL
    SELECT CAST(ID AS int) AS ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, LokacijaPosleStanicaID, Izmenio, Razlog, UmestoDeSifra, PlanDanID,
           CAST(NULL AS datetime) AS Serija
    INTO planiranje.bkp_OP082_Smena FROM planiranje.OP_Smena WHERE 1 = 0;

INSERT planiranje.bkp_OP082_PlanDan (ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Izmenio, DatumIzmene,
                                     Napomena, MaticnaStanicaID, Odsustvo, OJStanicaID, Serija)
SELECT pd.ID, pd.DeSifra, pd.Datum, pd.TurnusID, pd.StavkaRB, pd.PraviloDanID, pd.Varijanta, pd.Tip, pd.[Od], pd.[Do], pd.Status, pd.PromenioUloga, pd.Izmenio, pd.DatumIzmene,
       pd.Napomena, pd.MaticnaStanicaID, pd.Odsustvo, pd.OJStanicaID, @Serija
FROM planiranje.OP_TurnusPlanDan pd JOIN #Brise b ON b.ID = pd.ID;
SET @nBkpP = @@ROWCOUNT;
INSERT planiranje.bkp_OP082_Smena (ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, LokacijaPosleStanicaID, Izmenio, Razlog, UmestoDeSifra, PlanDanID, Serija)
SELECT s.ID, s.DeSifra, s.Datum, s.Vrsta, s.[Od], s.[Do], s.Izvor, s.LokacijaPosleStanicaID, s.Izmenio, s.Razlog, s.UmestoDeSifra, s.PlanDanID, @Serija
FROM planiranje.OP_Smena s JOIN #Brise b ON b.ID = s.PlanDanID;
SET @nBkpS = @@ROWCOUNT;
PRINT N'Rezervna kopija (serija ' + CONVERT(nvarchar(23), @Serija, 121) + N'): bkp_OP082_PlanDan ' + CAST(@nBkpP AS nvarchar(10)) + N', bkp_OP082_Smena ' + CAST(@nBkpS AS nvarchar(10)) + N'.';

-- ---------- Brisanje ----------
UPDATE s SET PlanDanID = NULL FROM planiranje.OP_Smena s JOIN #Brise b ON b.ID = s.PlanDanID WHERE s.Izvor <> N'TURNUS';
SET @nOdv = @@ROWCOUNT;
DELETE s FROM planiranje.OP_Smena s JOIN #Brise b ON b.ID = s.PlanDanID WHERE s.Izvor = N'TURNUS';
SET @nSmena = @@ROWCOUNT;
DELETE pd FROM planiranje.OP_TurnusPlanDan pd JOIN #Brise b ON b.ID = pd.ID WHERE pd.DeSifra NOT IN (298, 131);
SET @nPlan = @@ROWCOUNT;
PRINT N'Obrisano: OP_TurnusPlanDan ' + CAST(@nPlan AS nvarchar(10)) + N', OP_Smena (TURNUS) ' + CAST(@nSmena AS nvarchar(10)) + N'; odvezano ručnih smena ' + CAST(@nOdv AS nvarchar(10)) + N'.';
INSERT #Stanje VALUES (N'BROJ', N'Obrisano plan', @nPlan, NULL);
INSERT #Stanje VALUES (N'BROJ', N'Obrisano smena', @nSmena, NULL);
INSERT #Stanje VALUES (N'BROJ', N'Rezerva plan', @nBkpP, NULL);
INSERT #Stanje VALUES (N'BROJ', N'Rezerva smena', @nBkpS, NULL);
INSERT #Stanje VALUES (N'BROJ', N'Odvezano rucnih', @nOdv, NULL);
GO
-- ---------- Stanje POSLE i provere ----------
DECLARE @Commit bit, @Od datetime, @greske int, @n int;
SELECT @Commit = Potvrdi FROM #Cfg;
SET @Od = '20261201';
SET @greske = 0;
IF @@TRANCOUNT = 0 BEGIN PRINT N'GREŠKA: transakcija nije otvorena (prethodni deo je pao) – ništa nije upisano.'; SET @greske = 1; END
ELSE
BEGIN
INSERT #Stanje SELECT N'POSLE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Turnus;
INSERT #Stanje SELECT N'POSLE', N'OP_TurnusStavka', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusStavka;
INSERT #Stanje SELECT N'POSLE', N'OP_TurnusPraviloDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPraviloDan;
INSERT #Stanje SELECT N'POSLE', N'OP_TurnusVrsta', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusVrsta;
INSERT #Stanje SELECT N'POSLE', N'OP_TurnusOgranicenjeVeza', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusOgranicenjeVeza;
INSERT #Stanje SELECT N'POSLE', N'OP_TurnusPar', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPar;
INSERT #Stanje SELECT N'POSLE', N'OP_OsobljePlan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, TurnusID, TurnusPomak, TurnusGrupa, OJStanicaID, MaticnaStanicaID, Aktivan, UPlaniranju)) FROM planiranje.OP_OsobljePlan;
INSERT #Stanje SELECT N'POSLE', N'OP_TurnusPomakPromena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPomakPromena;
INSERT #Stanje SELECT N'POSLE', N'OP_TurnusStanica', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusStanica;
INSERT #Stanje SELECT N'POSLE', N'OP_TurnusPeriodRadnik', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPeriodRadnik;
INSERT #Stanje SELECT N'POSLE', N'OP_Odsustvo', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Odsustvo;
INSERT #Stanje SELECT N'POSLE', N'OP_TurnusPlanDanZakljucan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDanZakljucan;
INSERT #Stanje SELECT N'POSLE', N'Mobile_TurnusZahtev', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.Mobile_TurnusZahtev;
INSERT #Stanje SELECT N'POSLE', N'Mobile_TurnusObjava', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.Mobile_TurnusObjava;
INSERT #Stanje SELECT N'POSLE', N'dbo.EvidencijaZahteva', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID)) FROM dbo.EvidencijaZahteva;
INSERT #Stanje SELECT N'POSLE', N'OP_TurnusPlanDanIstorija', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDanIstorija;
INSERT #Stanje SELECT N'POSLE', N'Plan pre 01.12.', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDan WHERE Datum < @Od;
INSERT #Stanje SELECT N'POSLE', N'Plan 298 i 131', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDan WHERE DeSifra IN (298, 131);
INSERT #Stanje SELECT N'POSLE', N'Smene 298 i 131', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Smena WHERE DeSifra IN (298, 131);
INSERT #Stanje SELECT N'POSLE', N'Smene pre 01.12.', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Smena WHERE Datum < @Od;
INSERT #Stanje SELECT N'POSLE', N'Rucne smene (bez PlanDanID)', COUNT(*),
       CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, LokacijaPosleStanicaID, Izmenio, Razlog, UmestoDeSifra))
       FROM planiranje.OP_Smena WHERE Izvor <> N'TURNUS';

SELECT p.Stavka, p.Redova AS PreRedova, x.Redova AS PosleRedova, p.Kontrola AS PreZbir, x.Kontrola AS PosleZbir,
       CASE WHEN p.Redova = x.Redova AND ISNULL(p.Kontrola, 0) = ISNULL(x.Kontrola, 0) THEN N'ISTO' ELSE N'RAZLIKA' END AS Provera
FROM #Stanje p JOIN #Stanje x ON x.Stavka = p.Stavka AND x.Faza = N'POSLE' WHERE p.Faza = N'PRE' ORDER BY p.Stavka;
SELECT @n = COUNT(*) FROM #Stanje p JOIN #Stanje x ON x.Stavka = p.Stavka AND x.Faza = N'POSLE'
WHERE p.Faza = N'PRE' AND NOT (p.Redova = x.Redova AND ISNULL(p.Kontrola, 0) = ISNULL(x.Kontrola, 0));
IF @n > 0 BEGIN PRINT N'PROVERA: ' + CAST(@n AS nvarchar(10)) + N' stavki se promenilo (mora 0).'; SET @greske = @greske + @n; END

SELECT @n = COUNT(*) FROM planiranje.OP_TurnusPlanDan WHERE Datum >= @Od AND DeSifra NOT IN (298, 131);
IF @n <> 0 BEGIN PRINT N'PROVERA: posle brisanja ostalo ' + CAST(@n AS nvarchar(10)) + N' dana plana (mora 0).'; SET @greske = @greske + 1; END
SELECT @n = COUNT(*) FROM planiranje.OP_Smena s WHERE s.Izvor = N'TURNUS' AND s.Datum >= @Od AND s.DeSifra NOT IN (298, 131);
IF @n <> 0 BEGIN PRINT N'PROVERA: ostalo ' + CAST(@n AS nvarchar(10)) + N' TURNUS smena od 01.12. (mora 0).'; SET @greske = @greske + 1; END
IF (SELECT Redova FROM #Stanje WHERE Stavka = N'Obrisano plan') <> (SELECT Redova FROM #Stanje WHERE Stavka = N'Rezerva plan')
BEGIN PRINT N'PROVERA: broj obrisanih dana <> broj u rezervnoj kopiji.'; SET @greske = @greske + 1; END
IF (SELECT Redova FROM #Stanje WHERE Stavka = N'Obrisano smena') + (SELECT Redova FROM #Stanje WHERE Stavka = N'Odvezano rucnih') <> (SELECT Redova FROM #Stanje WHERE Stavka = N'Rezerva smena')
BEGIN PRINT N'PROVERA: broj obrisanih + odvezanih smena <> broj u rezervnoj kopiji.'; SET @greske = @greske + 1; END
SELECT Stavka, Redova FROM #Stanje WHERE Faza = N'BROJ';
END

IF @greske > 0
BEGIN
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    PRINT N'PROVERA PALA (' + CAST(@greske AS nvarchar(10)) + N') – ROLLBACK. Ništa nije upisano.';
END
ELSE IF @Commit = 1
BEGIN
    COMMIT TRANSACTION;
    PRINT N'COMMIT – plan od 01.12.2026 (bez 298 i 131) obrisan, rezervna kopija u bkp_OP082_PlanDan / bkp_OP082_Smena.';
END
ELSE
BEGIN
    ROLLBACK TRANSACTION;
    PRINT N'PROBA – ROLLBACK (provera prošla). Za upis: Pokreni-OpSql.ps1 -Fajl OP_082_Brisanje_plana_od_20261201.sql -Potvrdi';
END
SET CONTEXT_INFO 0x00;
GO
