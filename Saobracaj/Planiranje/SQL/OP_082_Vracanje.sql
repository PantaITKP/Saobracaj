/* =====================================================================
   OP_082_Vracanje.sql
   Vraća plan turnusa obrisan skriptom OP_082_Brisanje_plana_od_20261201.sql iz rezervne kopije (planiranje.bkp_OP082_PlanDan,
   planiranje.bkp_OP082_Smena), sa istim ID-jevima.

   Redosled:
   1. trenutni plan od 01.12.2026 (bez 298 i 131 – njihovi test podaci se ne diraju) i TURNUS smene tih dana se brišu
      (to je plan koji je posle brisanja generisan – 019); ručne smene vezane za te dane se samo odvezuju;
   2. redovi iz bkp_OP082_PlanDan se vraćaju (SET IDENTITY_INSERT, isti ID), pa TURNUS smene iz bkp_OP082_Smena
      (dan na kome je u međuvremenu nastala druga smena se preskače i navodi);
   3. ručne smene koje su bile vezane za vraćene dane dobijaju ponovo PlanDanID.
   Izmene turnusa, parove i sidra koje je napravio 019 vraća OP_083_Vracanje.sql (posebno, pre ili posle ove skripte).

   Provere: vraćeno dana = broj u rezervnoj kopiji; definicije turnusa, odsustva, zahtevi i 298/131 isti; okidači prošlih dana se
   propuštaju samo kroz SET CONTEXT_INFO 0x4B50 (administratorska skripta).
   Pravila: SQL Server 2008 R2, nivo 80. Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_082_Vracanje.sql [-Potvrdi].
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
CREATE TABLE #Plan (ID int NOT NULL PRIMARY KEY);
CREATE TABLE #BkpP (ID int NOT NULL PRIMARY KEY, Serija datetime NOT NULL);
CREATE TABLE #BkpS (ID int NOT NULL PRIMARY KEY, Serija datetime NOT NULL);
GO
DECLARE @Commit bit, @Od datetime, @n int;
SELECT @Commit = Potvrdi FROM #Cfg;
SET @Od = '20261201';
PRINT N'=== OP_082_Vracanje | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';
IF OBJECT_ID(N'planiranje.bkp_OP082_PlanDan', N'U') IS NULL OR OBJECT_ID(N'planiranje.bkp_OP082_Smena', N'U') IS NULL
BEGIN
    RAISERROR(N'Nema rezervne kopije bkp_OP082_* – OP_082 nije upisana, nema šta da se vrati.', 16, 1);
    SET NOEXEC ON;
END
GO
DECLARE @Od datetime;
SET @Od = '20261201';
SET CONTEXT_INFO 0x4B50;
-- Poslednja serija po ID-u (skripta OP_082 može biti pokrenuta više puta; vraća se najnoviji zapis svakog dana).
INSERT #BkpP (ID, Serija) SELECT ID, MAX(Serija) FROM planiranje.bkp_OP082_PlanDan GROUP BY ID;
INSERT #BkpS (ID, Serija) SELECT ID, MAX(Serija) FROM planiranje.bkp_OP082_Smena GROUP BY ID;
INSERT #Plan (ID) SELECT ID FROM planiranje.OP_TurnusPlanDan WHERE Datum >= @Od AND DeSifra NOT IN (298, 131);

INSERT #Stanje SELECT N'PRE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Turnus;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusStavka', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusStavka;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusPraviloDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPraviloDan;
INSERT #Stanje SELECT N'PRE', N'OP_Odsustvo', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Odsustvo;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusPlanDanZakljucan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDanZakljucan;
INSERT #Stanje SELECT N'PRE', N'Mobile_TurnusZahtev', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.Mobile_TurnusZahtev;
INSERT #Stanje SELECT N'PRE', N'Plan pre 01.12.', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDan WHERE Datum < @Od;
INSERT #Stanje SELECT N'PRE', N'Plan 298 i 131', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDan WHERE DeSifra IN (298, 131);
INSERT #Stanje SELECT N'PRE', N'Smene 298 i 131', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Smena WHERE DeSifra IN (298, 131);

SELECT N'Trenutni plan od 01.12. (briše se)' AS Pregled, COUNT(*) AS Dana, MIN(pd.Datum) AS Od, MAX(pd.Datum) AS Do FROM planiranje.OP_TurnusPlanDan pd JOIN #Plan p ON p.ID = pd.ID;
SELECT N'Rezervna kopija (vraća se)' AS Pregled, COUNT(*) AS Dana, MIN(b.Datum) AS Od, MAX(b.Datum) AS Do
FROM planiranje.bkp_OP082_PlanDan b JOIN #BkpP k ON k.ID = b.ID AND k.Serija = b.Serija;
GO
DECLARE @nObr int, @nSm int, @nOdv int, @nVr int, @nVrS int, @nVez int, @nPresk int;
BEGIN TRANSACTION;
UPDATE s SET PlanDanID = NULL FROM planiranje.OP_Smena s JOIN #Plan p ON p.ID = s.PlanDanID WHERE s.Izvor <> N'TURNUS';
SET @nOdv = @@ROWCOUNT;
DELETE s FROM planiranje.OP_Smena s JOIN #Plan p ON p.ID = s.PlanDanID WHERE s.Izvor = N'TURNUS';
SET @nSm = @@ROWCOUNT;
DELETE pd FROM planiranje.OP_TurnusPlanDan pd JOIN #Plan p ON p.ID = pd.ID WHERE pd.DeSifra NOT IN (298, 131);
SET @nObr = @@ROWCOUNT;

SET IDENTITY_INSERT planiranje.OP_TurnusPlanDan ON;
INSERT planiranje.OP_TurnusPlanDan (ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Izmenio, DatumIzmene,
                                    Napomena, MaticnaStanicaID, Odsustvo, OJStanicaID)
SELECT b.ID, b.DeSifra, b.Datum, b.TurnusID, b.StavkaRB, b.PraviloDanID, b.Varijanta, b.Tip, b.[Od], b.[Do], b.Status, b.PromenioUloga, b.Izmenio, b.DatumIzmene,
       b.Napomena, b.MaticnaStanicaID, b.Odsustvo, b.OJStanicaID
FROM planiranje.bkp_OP082_PlanDan b JOIN #BkpP k ON k.ID = b.ID AND k.Serija = b.Serija;
SET @nVr = @@ROWCOUNT;
SET IDENTITY_INSERT planiranje.OP_TurnusPlanDan OFF;

SELECT N'TURNUS smene koje se ne vraćaju (na danu je druga smena)' AS Pregled, b.ID, b.DeSifra, b.Datum, b.Vrsta
FROM planiranje.bkp_OP082_Smena b JOIN #BkpS k ON k.ID = b.ID AND k.Serija = b.Serija
WHERE b.Izvor = N'TURNUS' AND EXISTS (SELECT 1 FROM planiranje.OP_Smena s WHERE s.DeSifra = b.DeSifra AND s.Datum = b.Datum);
SET @nPresk = @@ROWCOUNT;
SET IDENTITY_INSERT planiranje.OP_Smena ON;
INSERT planiranje.OP_Smena (ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, LokacijaPosleStanicaID, Izmenio, Razlog, UmestoDeSifra, PlanDanID)
SELECT b.ID, b.DeSifra, b.Datum, b.Vrsta, b.[Od], b.[Do], b.Izvor, b.LokacijaPosleStanicaID, b.Izmenio, b.Razlog, b.UmestoDeSifra, b.PlanDanID
FROM planiranje.bkp_OP082_Smena b JOIN #BkpS k ON k.ID = b.ID AND k.Serija = b.Serija
WHERE b.Izvor = N'TURNUS' AND NOT EXISTS (SELECT 1 FROM planiranje.OP_Smena s WHERE s.DeSifra = b.DeSifra AND s.Datum = b.Datum)
  AND NOT EXISTS (SELECT 1 FROM planiranje.OP_Smena s WHERE s.ID = b.ID);
SET @nVrS = @@ROWCOUNT;
SET IDENTITY_INSERT planiranje.OP_Smena OFF;

UPDATE s SET PlanDanID = b.PlanDanID
FROM planiranje.OP_Smena s JOIN planiranje.bkp_OP082_Smena b ON b.ID = s.ID JOIN #BkpS k ON k.ID = b.ID AND k.Serija = b.Serija
WHERE b.Izvor <> N'TURNUS' AND s.PlanDanID IS NULL AND EXISTS (SELECT 1 FROM planiranje.OP_TurnusPlanDan pd WHERE pd.ID = b.PlanDanID);
SET @nVez = @@ROWCOUNT;

PRINT N'Obrisano trenutnog plana ' + CAST(@nObr AS nvarchar(10)) + N' (TURNUS smena ' + CAST(@nSm AS nvarchar(10)) + N', odvezano ručnih ' + CAST(@nOdv AS nvarchar(10)) + N').';
PRINT N'Vraćeno: dana plana ' + CAST(@nVr AS nvarchar(10)) + N', TURNUS smena ' + CAST(@nVrS AS nvarchar(10)) + N' (preskočeno ' + CAST(@nPresk AS nvarchar(10)) + N'), ponovo vezanih ručnih ' + CAST(@nVez AS nvarchar(10)) + N'.';
INSERT #Stanje VALUES (N'BROJ', N'Vraceno plan', @nVr, NULL);
INSERT #Stanje VALUES (N'BROJ', N'Vraceno smena', @nVrS, NULL);
INSERT #Stanje VALUES (N'BROJ', N'Preskoceno smena', @nPresk, NULL);
GO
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
INSERT #Stanje SELECT N'POSLE', N'OP_Odsustvo', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Odsustvo;
INSERT #Stanje SELECT N'POSLE', N'OP_TurnusPlanDanZakljucan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDanZakljucan;
INSERT #Stanje SELECT N'POSLE', N'Mobile_TurnusZahtev', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.Mobile_TurnusZahtev;
INSERT #Stanje SELECT N'POSLE', N'Plan pre 01.12.', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDan WHERE Datum < @Od;
INSERT #Stanje SELECT N'POSLE', N'Plan 298 i 131', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDan WHERE DeSifra IN (298, 131);
INSERT #Stanje SELECT N'POSLE', N'Smene 298 i 131', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Smena WHERE DeSifra IN (298, 131);
SELECT p.Stavka, p.Redova AS PreRedova, x.Redova AS PosleRedova,
       CASE WHEN p.Redova = x.Redova AND ISNULL(p.Kontrola, 0) = ISNULL(x.Kontrola, 0) THEN N'ISTO' ELSE N'RAZLIKA' END AS Provera
FROM #Stanje p JOIN #Stanje x ON x.Stavka = p.Stavka AND x.Faza = N'POSLE' WHERE p.Faza = N'PRE' ORDER BY p.Stavka;
SELECT @n = COUNT(*) FROM #Stanje p JOIN #Stanje x ON x.Stavka = p.Stavka AND x.Faza = N'POSLE'
WHERE p.Faza = N'PRE' AND NOT (p.Redova = x.Redova AND ISNULL(p.Kontrola, 0) = ISNULL(x.Kontrola, 0));
IF @n > 0 BEGIN PRINT N'PROVERA: ' + CAST(@n AS nvarchar(10)) + N' stavki se promenilo (mora 0).'; SET @greske = @greske + @n; END
SELECT @n = COUNT(*) FROM #BkpP;
IF @n <> (SELECT Redova FROM #Stanje WHERE Stavka = N'Vraceno plan')
BEGIN PRINT N'PROVERA: vraćeno dana <> broj u rezervnoj kopiji (' + CAST(@n AS nvarchar(10)) + N').'; SET @greske = @greske + 1; END
SELECT @n = COUNT(*) FROM planiranje.OP_TurnusPlanDan pd JOIN planiranje.bkp_OP082_PlanDan b ON b.ID = pd.ID JOIN #BkpP k ON k.ID = b.ID AND k.Serija = b.Serija
WHERE pd.DeSifra = b.DeSifra AND pd.Datum = b.Datum AND pd.Tip = b.Tip AND pd.TurnusID = b.TurnusID AND ISNULL(pd.Odsustvo, '') = ISNULL(b.Odsustvo, '');
IF @n <> (SELECT COUNT(*) FROM #BkpP)
BEGIN PRINT N'PROVERA: sadržaj vraćenih dana se ne slaže sa rezervnom kopijom.'; SET @greske = @greske + 1; END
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
    PRINT N'COMMIT – plan od 01.12.2026 vraćen iz bkp_OP082_*.';
END
ELSE
BEGIN
    ROLLBACK TRANSACTION;
    PRINT N'PROBA – ROLLBACK (provera prošla). Za upis: Pokreni-OpSql.ps1 -Fajl OP_082_Vracanje.sql -Potvrdi';
END
SET CONTEXT_INFO 0x00;
SET NOEXEC OFF;
GO
