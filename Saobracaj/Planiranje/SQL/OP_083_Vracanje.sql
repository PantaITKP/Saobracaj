/* =====================================================================
   OP_083_Vracanje.sql
   Vraća stanje pre novog plana po Excelu (019) iz poslednje serije planiranje.bkp_OP083_*:
     - OP_TurnusPomakPromena: redovi koji nisu u kopiji se brišu (izmene od 22.12., parovi, naslednici 019), izmenjeni se vraćaju,
       obrisani se ponovo upisuju (isti ID); istorija izmena (OP_TurnusPomakPromenaIstorija) ostaje kao trag;
     - OP_OsobljePlan: TurnusID, TurnusPomak, TurnusGrupa kao u kopiji;
     - OP_TurnusPar: parovi koji nisu u kopiji se brišu (istorija OP_TurnusParIstorija ostaje), ostali kao u kopiji;
     - OP_TurnusStanica: datum početka grupe kao u kopiji;
     - OP_TurnusPeriodRadnik: kao u kopiji.
   Plan (OP_TurnusPlanDan / OP_Smena) vraća OP_082_Vracanje.sql – pokrenuti posle ove skripte.
   Test podaci 298 i 131 se ne diraju (njihovi redovi se ne menjaju ni ovde).
   Pravila: SQL Server 2008 R2, nivo 80. Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_083_Vracanje.sql [-Potvrdi].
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
DECLARE @Commit bit, @S datetime, @n1 int, @n2 int, @n3 int, @n4 int, @n5 int, @n6 int, @n7 int, @n8 int, @greske int;
SELECT @Commit = Potvrdi FROM #Cfg;
SET @greske = 0;
PRINT N'=== OP_083_Vracanje | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';
IF OBJECT_ID(N'planiranje.bkp_OP083_PomakPromena', N'U') IS NULL
BEGIN
    PRINT N'Nema rezervne kopije bkp_OP083_* – nema šta da se vrati.';
    RETURN;
END
SELECT @S = MAX(Serija) FROM planiranje.bkp_OP083_PomakPromena;
PRINT N'Serija kopije: ' + CONVERT(nvarchar(23), @S, 121);
BEGIN TRANSACTION;

SELECT N'Izmene turnusa koje se brišu (nisu u kopiji)' AS Pregled, p.ID, p.DeSifra, p.OdDatuma, p.TurnusID, p.Pomak, p.Razlog FROM planiranje.OP_TurnusPomakPromena p
WHERE p.DeSifra NOT IN (298, 131) AND NOT EXISTS (SELECT 1 FROM planiranje.bkp_OP083_PomakPromena b WHERE b.Serija = @S AND b.ID = p.ID) ORDER BY p.DeSifra, p.OdDatuma;
DELETE p FROM planiranje.OP_TurnusPomakPromena p
WHERE p.DeSifra NOT IN (298, 131) AND NOT EXISTS (SELECT 1 FROM planiranje.bkp_OP083_PomakPromena b WHERE b.Serija = @S AND b.ID = p.ID);
SET @n1 = @@ROWCOUNT;
UPDATE p SET TurnusID = b.TurnusID, Pomak = b.Pomak, Razlog = b.Razlog, PromenioUloga = b.PromenioUloga, Izmenio = b.Izmenio, DatumIzmene = b.DatumIzmene, OdDatuma = b.OdDatuma
FROM planiranje.OP_TurnusPomakPromena p JOIN planiranje.bkp_OP083_PomakPromena b ON b.ID = p.ID AND b.Serija = @S
WHERE p.DeSifra NOT IN (298, 131) AND (p.TurnusID <> b.TurnusID OR p.Pomak <> b.Pomak OR ISNULL(p.Razlog, N'') <> ISNULL(b.Razlog, N'') OR p.OdDatuma <> b.OdDatuma);
SET @n2 = @@ROWCOUNT;
SET IDENTITY_INSERT planiranje.OP_TurnusPomakPromena ON;
INSERT planiranje.OP_TurnusPomakPromena (ID, DeSifra, OdDatuma, TurnusID, Pomak, Razlog, PromenioUloga, Izmenio, DatumIzmene)
SELECT b.ID, b.DeSifra, b.OdDatuma, b.TurnusID, b.Pomak, b.Razlog, b.PromenioUloga, b.Izmenio, b.DatumIzmene FROM planiranje.bkp_OP083_PomakPromena b
WHERE b.Serija = @S AND b.DeSifra NOT IN (298, 131) AND NOT EXISTS (SELECT 1 FROM planiranje.OP_TurnusPomakPromena p WHERE p.ID = b.ID);
SET @n3 = @@ROWCOUNT;
SET IDENTITY_INSERT planiranje.OP_TurnusPomakPromena OFF;

UPDATE o SET TurnusID = b.TurnusID, TurnusPomak = b.TurnusPomak, TurnusGrupa = b.TurnusGrupa
FROM planiranje.OP_OsobljePlan o JOIN planiranje.bkp_OP083_OsobljePlan b ON b.DeSifra = o.DeSifra AND b.Serija = @S
WHERE o.DeSifra NOT IN (298, 131) AND (ISNULL(o.TurnusID, -1) <> ISNULL(b.TurnusID, -1) OR ISNULL(o.TurnusPomak, -1) <> ISNULL(b.TurnusPomak, -1) OR ISNULL(o.TurnusGrupa, '') <> ISNULL(b.TurnusGrupa, ''));
SET @n4 = @@ROWCOUNT;

SELECT N'Parovi koji se brišu (nisu u kopiji)' AS Pregled, p.ID, p.DeSifraA, p.DeSifraB, p.Vrsta, p.TurnusID, p.[Od], p.[Do], p.Napomena FROM planiranje.OP_TurnusPar p
WHERE NOT EXISTS (SELECT 1 FROM planiranje.bkp_OP083_Par b WHERE b.Serija = @S AND b.ID = p.ID) AND p.DeSifraA NOT IN (298, 131) AND p.DeSifraB NOT IN (298, 131);
DELETE p FROM planiranje.OP_TurnusPar p
WHERE NOT EXISTS (SELECT 1 FROM planiranje.bkp_OP083_Par b WHERE b.Serija = @S AND b.ID = p.ID) AND p.DeSifraA NOT IN (298, 131) AND p.DeSifraB NOT IN (298, 131);
SET @n5 = @@ROWCOUNT;
UPDATE p SET [Do] = b.[Do], Aktivan = b.Aktivan, Napomena = b.Napomena, PeriodDana = b.PeriodDana, Izmenio = b.Izmenio, DatumIzmene = b.DatumIzmene
FROM planiranje.OP_TurnusPar p JOIN planiranje.bkp_OP083_Par b ON b.ID = p.ID AND b.Serija = @S
WHERE p.DeSifraA NOT IN (298, 131) AND p.DeSifraB NOT IN (298, 131)
  AND (ISNULL(p.[Do], '19000101') <> ISNULL(b.[Do], '19000101') OR p.Aktivan <> b.Aktivan OR ISNULL(p.PeriodDana, -1) <> ISNULL(b.PeriodDana, -1));
SET @n6 = @@ROWCOUNT;

UPDATE s SET DatumPocetka = b.DatumPocetka, Izmenio = b.Izmenio, DatumIzmene = b.DatumIzmene
FROM planiranje.OP_TurnusStanica s JOIN planiranje.bkp_OP083_Stanica b ON b.Vrsta = s.Vrsta AND b.MaticnaStanicaID = s.MaticnaStanicaID AND b.Serija = @S
WHERE s.DatumPocetka <> b.DatumPocetka;
SET @n7 = @@ROWCOUNT;

DELETE r FROM planiranje.OP_TurnusPeriodRadnik r
WHERE r.DeSifra NOT IN (298, 131) AND NOT EXISTS (SELECT 1 FROM planiranje.bkp_OP083_PeriodRadnik b WHERE b.Serija = @S AND b.ID = r.ID);
SET @n8 = @@ROWCOUNT;
UPDATE r SET PocetakJednom = b.PocetakJednom FROM planiranje.OP_TurnusPeriodRadnik r JOIN planiranje.bkp_OP083_PeriodRadnik b ON b.ID = r.ID AND b.Serija = @S
WHERE r.PocetakJednom <> b.PocetakJednom;
SET @n8 = @n8 + @@ROWCOUNT;

PRINT N'Izmene turnusa: obrisano ' + CAST(@n1 AS nvarchar(10)) + N', vraćeno ' + CAST(@n2 AS nvarchar(10)) + N', ponovo upisano ' + CAST(@n3 AS nvarchar(10)) +
      N'; Osoblje ' + CAST(@n4 AS nvarchar(10)) + N'; parovi obrisano ' + CAST(@n5 AS nvarchar(10)) + N', vraćeno ' + CAST(@n6 AS nvarchar(10)) +
      N'; grupe ' + CAST(@n7 AS nvarchar(10)) + N'; kod kuće ' + CAST(@n8 AS nvarchar(10)) + N'.';

-- Provera: posle vraćanja tabele (bez 298 i 131) su iste kao kopija.
IF EXISTS (SELECT 1 FROM planiranje.OP_TurnusPomakPromena p WHERE p.DeSifra NOT IN (298, 131) AND NOT EXISTS (SELECT 1 FROM planiranje.bkp_OP083_PomakPromena b
           WHERE b.Serija = @S AND b.ID = p.ID AND b.DeSifra = p.DeSifra AND b.OdDatuma = p.OdDatuma AND b.TurnusID = p.TurnusID AND b.Pomak = p.Pomak))
   OR EXISTS (SELECT 1 FROM planiranje.bkp_OP083_PomakPromena b WHERE b.Serija = @S AND b.DeSifra NOT IN (298, 131)
              AND NOT EXISTS (SELECT 1 FROM planiranje.OP_TurnusPomakPromena p WHERE p.ID = b.ID))
BEGIN PRINT N'PROVERA: OP_TurnusPomakPromena nije ista kao kopija.'; SET @greske = @greske + 1; END
IF EXISTS (SELECT 1 FROM planiranje.OP_OsobljePlan o JOIN planiranje.bkp_OP083_OsobljePlan b ON b.DeSifra = o.DeSifra AND b.Serija = @S
           WHERE o.DeSifra NOT IN (298, 131) AND (ISNULL(o.TurnusID, -1) <> ISNULL(b.TurnusID, -1) OR ISNULL(o.TurnusPomak, -1) <> ISNULL(b.TurnusPomak, -1)
                                                  OR ISNULL(o.TurnusGrupa, '') <> ISNULL(b.TurnusGrupa, '')))
BEGIN PRINT N'PROVERA: OP_OsobljePlan nije isti kao kopija.'; SET @greske = @greske + 1; END
IF EXISTS (SELECT 1 FROM planiranje.OP_TurnusPar p WHERE NOT EXISTS (SELECT 1 FROM planiranje.bkp_OP083_Par b WHERE b.Serija = @S AND b.ID = p.ID
           AND b.DeSifraA = p.DeSifraA AND b.DeSifraB = p.DeSifraB AND b.Vrsta = p.Vrsta AND b.Aktivan = p.Aktivan AND ISNULL(b.[Do], '19000101') = ISNULL(p.[Do], '19000101')))
BEGIN PRINT N'PROVERA: OP_TurnusPar nije isti kao kopija.'; SET @greske = @greske + 1; END

IF @greske > 0 BEGIN ROLLBACK TRANSACTION; PRINT N'PROVERA PALA (' + CAST(@greske AS nvarchar(10)) + N') – ROLLBACK.'; END
ELSE IF @Commit = 1 BEGIN COMMIT TRANSACTION; PRINT N'COMMIT – izmene, dodele, parovi i grupe vraćeni na stanje pre 019. Zatim: OP_082_Vracanje.sql.'; END
ELSE BEGIN ROLLBACK TRANSACTION; PRINT N'PROBA – ROLLBACK (provera prošla). Za upis: Pokreni-OpSql.ps1 -Fajl OP_083_Vracanje.sql -Potvrdi'; END
GO
