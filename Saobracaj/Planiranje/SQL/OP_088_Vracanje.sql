/* =====================================================================
   OP_088_Vracanje.sql
   Vraća stanje pre upisa 022b iz poslednje serije planiranje.bkp_OP088_* (OP_088_Rezervna_kopija_pre_022b.sql):
     1. plan od 22.12.2026 (bez 298 i 131): trenutni dani i njihove TURNUS smene se brišu, ručne smene se odvezuju;
        dani iz kopije se vraćaju sa istim ID (IDENTITY_INSERT), pa TURNUS smene i veze ručnih smena;
     2. OP_TurnusPomakPromena: redovi koji nisu u kopiji se brišu, izmenjeni se vraćaju, obrisani se ponovo upisuju (isti ID);
     3. OP_OsobljePlan: TurnusID, TurnusPomak, TurnusGrupa kao u kopiji;
     4. OP_TurnusPar: veze koje nisu u kopiji se brišu, ostale kao u kopiji;
     5. OP_TurnusPeriodRadnik i OP_OsobljeKodKuce (kalendar „kod kuće“): kao u kopiji.
     6. OP_TurnusPotvrdjenDan: potvrde kojih nema u kopiji i koje je upisala Dorada 022 poništavaju se (red ostaje, istorija PONISTENJE).
   Istorije ostaju kao trag. Test podaci 298 i 131 se ne diraju. Okidači prošlih dana se propuštaju samo kroz SET CONTEXT_INFO 0x4B50.
   Provere: vraćeno dana = broj u kopiji, sadržaj isti; definicije turnusa, odsustva, zahtevi, plan pre 22.12. i 298/131 isti.
   Pravila: SQL Server 2008 R2, nivo 80. Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_088_Vracanje.sql [-Potvrdi].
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
CREATE TABLE #S (S datetime NULL);
GO
DECLARE @Commit bit;
SELECT @Commit = Potvrdi FROM #Cfg;
PRINT N'=== OP_088_Vracanje | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';
IF OBJECT_ID(N'planiranje.bkp_OP088_PlanDan', N'U') IS NULL OR OBJECT_ID(N'planiranje.bkp_OP088_KodKuce', N'U') IS NULL
BEGIN
    RAISERROR(N'Nema rezervne kopije bkp_OP088_* – nema šta da se vrati.', 16, 1);
    SET NOEXEC ON;
END
GO
DECLARE @S datetime;
SELECT @S = MAX(Serija) FROM planiranje.bkp_OP088_PlanDan;
INSERT #S VALUES (@S);
PRINT N'Serija kopije: ' + CONVERT(nvarchar(23), @S, 121);
SET CONTEXT_INFO 0x4B50;
INSERT #Plan (ID) SELECT ID FROM planiranje.OP_TurnusPlanDan WHERE Datum >= '20261222' AND DeSifra NOT IN (298, 131);
INSERT #Stanje SELECT N'PRE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Turnus;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusStavka', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusStavka;
INSERT #Stanje SELECT N'PRE', N'OP_Odsustvo', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Odsustvo;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusPlanDanZakljucan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDanZakljucan;
INSERT #Stanje SELECT N'PRE', N'Mobile_TurnusZahtev', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.Mobile_TurnusZahtev;
INSERT #Stanje SELECT N'PRE', N'Plan pre 22.12.', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDan WHERE Datum < '20261222';
INSERT #Stanje SELECT N'PRE', N'Plan 298 i 131', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDan WHERE DeSifra IN (298, 131);
INSERT #Stanje SELECT N'PRE', N'Smene 298 i 131', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Smena WHERE DeSifra IN (298, 131);
SELECT N'Trenutni plan od 22.12. (briše se)' AS Pregled, COUNT(*) AS Dana FROM #Plan;
SELECT N'Rezervna kopija (vraća se)' AS Pregled, COUNT(*) AS Dana, MIN(Datum) AS Od, MAX(Datum) AS Do FROM planiranje.bkp_OP088_PlanDan WHERE Serija = @S;
GO
DECLARE @S datetime, @n1 int, @n2 int, @n3 int, @n4 int, @n5 int, @n6 int, @n7 int, @n8 int, @n9 int, @n10 int, @nObr int, @nSm int, @nOdv int, @nVr int, @nVrS int, @nVez int;
SELECT @S = S FROM #S;
BEGIN TRANSACTION;
-- 1. Plan od 22.12.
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
FROM planiranje.bkp_OP088_PlanDan b WHERE b.Serija = @S;
SET @nVr = @@ROWCOUNT;
SET IDENTITY_INSERT planiranje.OP_TurnusPlanDan OFF;
SET IDENTITY_INSERT planiranje.OP_Smena ON;
INSERT planiranje.OP_Smena (ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, LokacijaPosleStanicaID, Izmenio, Razlog, UmestoDeSifra, PlanDanID)
SELECT b.ID, b.DeSifra, b.Datum, b.Vrsta, b.[Od], b.[Do], b.Izvor, b.LokacijaPosleStanicaID, b.Izmenio, b.Razlog, b.UmestoDeSifra, b.PlanDanID
FROM planiranje.bkp_OP088_Smena b WHERE b.Serija = @S AND b.Izvor = N'TURNUS'
  AND NOT EXISTS (SELECT 1 FROM planiranje.OP_Smena s WHERE s.ID = b.ID) AND NOT EXISTS (SELECT 1 FROM planiranje.OP_Smena s WHERE s.DeSifra = b.DeSifra AND s.Datum = b.Datum);
SET @nVrS = @@ROWCOUNT;
SET IDENTITY_INSERT planiranje.OP_Smena OFF;
UPDATE s SET PlanDanID = b.PlanDanID FROM planiranje.OP_Smena s JOIN planiranje.bkp_OP088_Smena b ON b.ID = s.ID AND b.Serija = @S
WHERE b.Izvor <> N'TURNUS' AND ISNULL(s.PlanDanID, -1) <> ISNULL(b.PlanDanID, -1) AND (b.PlanDanID IS NULL OR EXISTS (SELECT 1 FROM planiranje.OP_TurnusPlanDan pd WHERE pd.ID = b.PlanDanID));
SET @nVez = @@ROWCOUNT;

-- 2. Izmene turnusa
DELETE p FROM planiranje.OP_TurnusPomakPromena p
WHERE p.DeSifra NOT IN (298, 131) AND NOT EXISTS (SELECT 1 FROM planiranje.bkp_OP088_PomakPromena b WHERE b.Serija = @S AND b.ID = p.ID);
SET @n1 = @@ROWCOUNT;
UPDATE p SET TurnusID = b.TurnusID, Pomak = b.Pomak, Razlog = b.Razlog, PromenioUloga = b.PromenioUloga, Izmenio = b.Izmenio, DatumIzmene = b.DatumIzmene, OdDatuma = b.OdDatuma
FROM planiranje.OP_TurnusPomakPromena p JOIN planiranje.bkp_OP088_PomakPromena b ON b.ID = p.ID AND b.Serija = @S
WHERE p.DeSifra NOT IN (298, 131) AND (p.TurnusID <> b.TurnusID OR p.Pomak <> b.Pomak OR ISNULL(p.Razlog, N'') <> ISNULL(b.Razlog, N'') OR p.OdDatuma <> b.OdDatuma);
SET @n2 = @@ROWCOUNT;
SET IDENTITY_INSERT planiranje.OP_TurnusPomakPromena ON;
INSERT planiranje.OP_TurnusPomakPromena (ID, DeSifra, OdDatuma, TurnusID, Pomak, Razlog, PromenioUloga, Izmenio, DatumIzmene)
SELECT b.ID, b.DeSifra, b.OdDatuma, b.TurnusID, b.Pomak, b.Razlog, b.PromenioUloga, b.Izmenio, b.DatumIzmene FROM planiranje.bkp_OP088_PomakPromena b
WHERE b.Serija = @S AND b.DeSifra NOT IN (298, 131) AND NOT EXISTS (SELECT 1 FROM planiranje.OP_TurnusPomakPromena p WHERE p.ID = b.ID);
SET @n3 = @@ROWCOUNT;
SET IDENTITY_INSERT planiranje.OP_TurnusPomakPromena OFF;

-- 3. Osoblje
UPDATE o SET TurnusID = b.TurnusID, TurnusPomak = b.TurnusPomak, TurnusGrupa = b.TurnusGrupa
FROM planiranje.OP_OsobljePlan o JOIN planiranje.bkp_OP088_OsobljePlan b ON b.DeSifra = o.DeSifra AND b.Serija = @S
WHERE o.DeSifra NOT IN (298, 131) AND (ISNULL(o.TurnusID, -1) <> ISNULL(b.TurnusID, -1) OR ISNULL(o.TurnusPomak, -1) <> ISNULL(b.TurnusPomak, -1) OR ISNULL(o.TurnusGrupa, '') <> ISNULL(b.TurnusGrupa, ''));
SET @n4 = @@ROWCOUNT;

-- 4. Veze
SELECT N'Veze koje se brišu (nisu u kopiji)' AS Pregled, p.ID, p.DeSifraA, p.DeSifraB, p.Vrsta, p.TurnusID, p.[Od], p.[Do], p.Napomena FROM planiranje.OP_TurnusPar p
WHERE NOT EXISTS (SELECT 1 FROM planiranje.bkp_OP088_Par b WHERE b.Serija = @S AND b.ID = p.ID) AND p.DeSifraA NOT IN (298, 131) AND p.DeSifraB NOT IN (298, 131);
DELETE p FROM planiranje.OP_TurnusPar p
WHERE NOT EXISTS (SELECT 1 FROM planiranje.bkp_OP088_Par b WHERE b.Serija = @S AND b.ID = p.ID) AND p.DeSifraA NOT IN (298, 131) AND p.DeSifraB NOT IN (298, 131);
SET @n5 = @@ROWCOUNT;
UPDATE p SET [Do] = b.[Do], Aktivan = b.Aktivan, Napomena = b.Napomena, PeriodDana = b.PeriodDana, Izmenio = b.Izmenio, DatumIzmene = b.DatumIzmene
FROM planiranje.OP_TurnusPar p JOIN planiranje.bkp_OP088_Par b ON b.ID = p.ID AND b.Serija = @S
WHERE p.DeSifraA NOT IN (298, 131) AND p.DeSifraB NOT IN (298, 131)
  AND (ISNULL(p.[Do], '19000101') <> ISNULL(b.[Do], '19000101') OR p.Aktivan <> b.Aktivan OR ISNULL(p.PeriodDana, -1) <> ISNULL(b.PeriodDana, -1));
SET @n6 = @@ROWCOUNT;

-- 5. Kod kuće
DELETE r FROM planiranje.OP_TurnusPeriodRadnik r
WHERE r.DeSifra NOT IN (298, 131) AND NOT EXISTS (SELECT 1 FROM planiranje.bkp_OP088_PeriodRadnik b WHERE b.Serija = @S AND b.ID = r.ID);
SET @n7 = @@ROWCOUNT;
UPDATE r SET PocetakJednom = b.PocetakJednom FROM planiranje.OP_TurnusPeriodRadnik r JOIN planiranje.bkp_OP088_PeriodRadnik b ON b.ID = r.ID AND b.Serija = @S
WHERE r.PocetakJednom <> b.PocetakJednom;
SET @n7 = @n7 + @@ROWCOUNT;
DELETE k FROM planiranje.OP_OsobljeKodKuce k
WHERE k.DeSifra NOT IN (298, 131) AND NOT EXISTS (SELECT 1 FROM planiranje.bkp_OP088_KodKuce b WHERE b.Serija = @S AND b.ID = k.ID);
SET @n8 = @@ROWCOUNT;
UPDATE k SET DanOd = b.DanOd, DanDo = b.DanDo, VaziOd = b.VaziOd, VaziDo = b.VaziDo, PrviDanPosle = b.PrviDanPosle, Napomena = b.Napomena, Aktivan = b.Aktivan,
             Izmenio = b.Izmenio, DatumIzmene = b.DatumIzmene
FROM planiranje.OP_OsobljeKodKuce k JOIN planiranje.bkp_OP088_KodKuce b ON b.ID = k.ID AND b.Serija = @S;
SET @n9 = @@ROWCOUNT;

-- 6. Potvrđeni radni dani (redovi se ne brišu: poništenje uz istoriju)
CREATE TABLE #Pot (ID int NOT NULL PRIMARY KEY);
INSERT #Pot (ID) SELECT p.ID FROM planiranje.OP_TurnusPotvrdjenDan p
WHERE p.Forma = N'Dorada 022b' AND p.Ponisteno IS NULL AND p.DeSifra NOT IN (298, 131)
  AND NOT EXISTS (SELECT 1 FROM planiranje.bkp_OP088_PotvrdjenDan b WHERE b.Serija = @S AND b.ID = p.ID);
UPDATE p SET Ponisteno = GETDATE(), Ponistio = N'OP_088_Vracanje', RazlogPonistenja = N'Vraćanje stanja pre 022b'
FROM planiranje.OP_TurnusPotvrdjenDan p JOIN #Pot x ON x.ID = p.ID;
SET @n10 = @@ROWCOUNT;
INSERT planiranje.OP_TurnusPotvrdjenDanIstorija (PotvrdjenDanID, DeSifra, Datum, TurnusID, [Od], [Do], Izvor, Forma, Radnja, Razlog, Promenio)
SELECT p.ID, p.DeSifra, p.Datum, p.TurnusID, p.[Od], p.[Do], p.Izvor, p.Forma, 'PONISTENJE', N'Vraćanje stanja pre 022b', N'OP_088_Vracanje'
FROM planiranje.OP_TurnusPotvrdjenDan p JOIN #Pot x ON x.ID = p.ID;
PRINT N'Potvrđeni radni dani: poništeno ' + CAST(@n10 AS nvarchar(10)) + N'.';

PRINT N'Plan: obrisano ' + CAST(@nObr AS nvarchar(10)) + N' (TURNUS smena ' + CAST(@nSm AS nvarchar(10)) + N', odvezano ručnih ' + CAST(@nOdv AS nvarchar(10)) +
      N'), vraćeno dana ' + CAST(@nVr AS nvarchar(10)) + N', TURNUS smena ' + CAST(@nVrS AS nvarchar(10)) + N', veza ručnih ' + CAST(@nVez AS nvarchar(10)) + N'.';
PRINT N'Izmene turnusa: obrisano ' + CAST(@n1 AS nvarchar(10)) + N', vraćeno ' + CAST(@n2 AS nvarchar(10)) + N', ponovo upisano ' + CAST(@n3 AS nvarchar(10)) +
      N'; Osoblje ' + CAST(@n4 AS nvarchar(10)) + N'; veze obrisano ' + CAST(@n5 AS nvarchar(10)) + N', vraćeno ' + CAST(@n6 AS nvarchar(10)) +
      N'; period radnik ' + CAST(@n7 AS nvarchar(10)) + N'; kalendar obrisano ' + CAST(@n8 AS nvarchar(10)) + N', vraćeno ' + CAST(@n9 AS nvarchar(10)) + N'.';
INSERT #Stanje VALUES (N'BROJ', N'Vraceno plan', @nVr, NULL);
GO
DECLARE @Commit bit, @S datetime, @greske int, @n int;
SELECT @Commit = Potvrdi FROM #Cfg;
SELECT @S = S FROM #S;
SET @greske = 0;
IF @@TRANCOUNT = 0 BEGIN PRINT N'GREŠKA: transakcija nije otvorena (prethodni deo je pao) – ništa nije upisano.'; SET @greske = 1; END
ELSE
BEGIN
INSERT #Stanje SELECT N'POSLE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Turnus;
INSERT #Stanje SELECT N'POSLE', N'OP_TurnusStavka', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusStavka;
INSERT #Stanje SELECT N'POSLE', N'OP_Odsustvo', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Odsustvo;
INSERT #Stanje SELECT N'POSLE', N'OP_TurnusPlanDanZakljucan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDanZakljucan;
INSERT #Stanje SELECT N'POSLE', N'Mobile_TurnusZahtev', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.Mobile_TurnusZahtev;
INSERT #Stanje SELECT N'POSLE', N'Plan pre 22.12.', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDan WHERE Datum < '20261222';
INSERT #Stanje SELECT N'POSLE', N'Plan 298 i 131', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_TurnusPlanDan WHERE DeSifra IN (298, 131);
INSERT #Stanje SELECT N'POSLE', N'Smene 298 i 131', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_Smena WHERE DeSifra IN (298, 131);
SELECT p.Stavka, p.Redova AS PreRedova, x.Redova AS PosleRedova,
       CASE WHEN p.Redova = x.Redova AND ISNULL(p.Kontrola, 0) = ISNULL(x.Kontrola, 0) THEN N'ISTO' ELSE N'RAZLIKA' END AS Provera
FROM #Stanje p JOIN #Stanje x ON x.Stavka = p.Stavka AND x.Faza = N'POSLE' WHERE p.Faza = N'PRE' ORDER BY p.Stavka;
SELECT @n = COUNT(*) FROM #Stanje p JOIN #Stanje x ON x.Stavka = p.Stavka AND x.Faza = N'POSLE'
WHERE p.Faza = N'PRE' AND NOT (p.Redova = x.Redova AND ISNULL(p.Kontrola, 0) = ISNULL(x.Kontrola, 0));
IF @n > 0 BEGIN PRINT N'PROVERA: ' + CAST(@n AS nvarchar(10)) + N' stavki se promenilo (mora 0).'; SET @greske = @greske + @n; END
SELECT @n = COUNT(*) FROM planiranje.OP_TurnusPlanDan pd JOIN planiranje.bkp_OP088_PlanDan b ON b.ID = pd.ID AND b.Serija = @S
WHERE pd.DeSifra = b.DeSifra AND pd.Datum = b.Datum AND pd.Tip = b.Tip AND pd.TurnusID = b.TurnusID AND pd.StavkaRB = b.StavkaRB AND pd.Status = b.Status
  AND ISNULL(pd.Odsustvo, '') = ISNULL(b.Odsustvo, '');
IF @n <> (SELECT COUNT(*) FROM planiranje.bkp_OP088_PlanDan WHERE Serija = @S)
BEGIN PRINT N'PROVERA: sadržaj vraćenih dana se ne slaže sa rezervnom kopijom.'; SET @greske = @greske + 1; END
IF (SELECT COUNT(*) FROM planiranje.OP_TurnusPlanDan WHERE Datum >= '20261222' AND DeSifra NOT IN (298, 131)) <> (SELECT COUNT(*) FROM planiranje.bkp_OP088_PlanDan WHERE Serija = @S)
BEGIN PRINT N'PROVERA: broj dana plana od 22.12. <> kopija.'; SET @greske = @greske + 1; END
IF EXISTS (SELECT 1 FROM planiranje.OP_TurnusPomakPromena p WHERE p.DeSifra NOT IN (298, 131) AND NOT EXISTS (SELECT 1 FROM planiranje.bkp_OP088_PomakPromena b
           WHERE b.Serija = @S AND b.ID = p.ID AND b.DeSifra = p.DeSifra AND b.OdDatuma = p.OdDatuma AND b.TurnusID = p.TurnusID AND b.Pomak = p.Pomak))
BEGIN PRINT N'PROVERA: OP_TurnusPomakPromena nije ista kao kopija.'; SET @greske = @greske + 1; END
IF EXISTS (SELECT 1 FROM planiranje.OP_TurnusPar p WHERE NOT EXISTS (SELECT 1 FROM planiranje.bkp_OP088_Par b WHERE b.Serija = @S AND b.ID = p.ID
           AND b.Aktivan = p.Aktivan AND ISNULL(b.[Do], '19000101') = ISNULL(p.[Do], '19000101')))
BEGIN PRINT N'PROVERA: OP_TurnusPar nije isti kao kopija.'; SET @greske = @greske + 1; END
IF EXISTS (SELECT 1 FROM planiranje.OP_TurnusPotvrdjenDan p WHERE p.Forma = N'Dorada 022b' AND p.Ponisteno IS NULL
           AND NOT EXISTS (SELECT 1 FROM planiranje.bkp_OP088_PotvrdjenDan b WHERE b.Serija = @S AND b.ID = p.ID))
BEGIN PRINT N'PROVERA: ostale su potvrde radnog dana iz 022.'; SET @greske = @greske + 1; END
IF (SELECT COUNT(*) FROM planiranje.OP_OsobljeKodKuce) <> (SELECT COUNT(*) FROM planiranje.bkp_OP088_KodKuce WHERE Serija = @S)
BEGIN PRINT N'PROVERA: OP_OsobljeKodKuce nije isti kao kopija.'; SET @greske = @greske + 1; END
END

IF @greske > 0
BEGIN
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    PRINT N'PROVERA PALA (' + CAST(@greske AS nvarchar(10)) + N') – ROLLBACK. Ništa nije upisano.';
END
ELSE IF @Commit = 1
BEGIN
    COMMIT TRANSACTION;
    PRINT N'COMMIT – stanje pre 022b vraćeno iz bkp_OP088_*.';
END
ELSE
BEGIN
    ROLLBACK TRANSACTION;
    PRINT N'PROBA – ROLLBACK (provera prošla). Za upis: Pokreni-OpSql.ps1 -Fajl OP_088_Vracanje.sql -Potvrdi';
END
SET CONTEXT_INFO 0x00;
SET NOEXEC OFF;
GO
