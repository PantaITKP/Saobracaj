/* =====================================================================
   OP_046_OsobljePruga_Prenos.sql
   Obnova posle OP_900, korak 3a (= 2c iz koraka 2): poznavanje pruga iz
   planiranje.OP_OsobljePruga_Excel (500 redova, izvor "Osobljen STEFAN - azurirano.xlsx",
   uvezeno skriptom korisnika) -> planiranje.OP_OsobljePruga.

   - OP_OsobljePruga dobija OdStanicaID / DoStanicaID int NULL (FK -> OP_Stanice,
     nazivi FK kao u OP_042: FK_OP_OsobljePruga_OdStanica / _DoStanica), ako ih nema.
   - PrugaID: OP_Pruga važeće verzije registra po SifraPruge (M1, R16...), pa po broju pruge
     (1xx/2xx/3xx/4xx = kategorija + RedniBroj % 100, kao OP_028 / Izvoz_Serije_Pruge.sql).
   - Od/Do: navedena stanica (OdStanicaID iz Excel tabele, inače OdTxt po nazivu u OP_Stanice)
     se svodi na glavnu stanicu (DuplikatOd) i mora biti mesto te pruge u OP_PrugaMesto;
     inače se traži po nazivu mesta u OP_PrugaMesto. Prazno Od = prvo mesto sa StanicaID po RB,
     prazno Do = poslednje mesto sa StanicaID po RB. Od = Do je dozvoljeno.
   - Upis: novi par (DeSifra, PrugaID) se dodaje; postojeći par dobija Od/Do/VaziDo iz Excel-a
     (Napomena ostaje). Postojećih 11 redova se ne briše. Samo radnici iz OP_OsobljePlan.
   - OP_OsobljePruga_Excel.PrenetoUOsobljePruga = 1 za prenete redove; nepreneti sa razlogom
     su u rezultatu (log).
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT samo ako kritične provere prođu).
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_046_OsobljePruga_Prenos.sql [-Potvrdi]
   - Ništa se ne briše; dbo se ne čita ni menja.
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ARITHABORT ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET NOEXEC OFF;
GO
-- Pomoćne tabele se ne brišu (bez DROP): skripta se pokreće u novoj konekciji.
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
CREATE TABLE #Krit (Provera nvarchar(200) COLLATE DATABASE_DEFAULT NOT NULL, Broj int NOT NULL);
GO
/* ---------- Preduslovi ---------- */
DECLARE @g nvarchar(400);
IF OBJECT_ID(N'planiranje.OP_OsobljePruga_Excel', N'U') IS NULL
    SET @g = N'Nema planiranje.OP_OsobljePruga_Excel.';
ELSE IF EXISTS (SELECT 1 FROM planiranje.OP_OsobljePruga_Excel WHERE PrenetoUOsobljePruga = 1)
    SET @g = N'OP_OsobljePruga_Excel već ima prenete redove – ništa se ne menja.';
ELSE IF NOT EXISTS (SELECT 1 FROM planiranje.OP_RegistarVerzija WHERE Status = N'VAZECA')
    SET @g = N'Nema važeće verzije registra (OP_045).';
ELSE IF (SELECT COUNT(*) FROM planiranje.OP_OsobljePruga) <> 11
    SET @g = N'OP_OsobljePruga nema očekivanih 11 redova – ništa se ne menja.';
IF @g IS NOT NULL
BEGIN
    RAISERROR(N'OP_046: %s', 16, 1, @g);
    SET NOEXEC ON;
END
GO
SELECT N'PRE' AS Stanje, (SELECT COUNT(*) FROM planiranje.OP_OsobljePruga) AS OsobljePruga,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljePruga_Excel) AS ExcelRedova,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljePruga_Excel WHERE PrenetoUOsobljePruga = 1) AS ExcelPreneto;
GO
/* ---------- 1. Prepoznavanje (samo čitanje, pre transakcije) ---------- */
CREATE TABLE #Stari (DeSifra int NOT NULL, PrugaID int NOT NULL);
INSERT #Stari SELECT DeSifra, PrugaID FROM planiranje.OP_OsobljePruga;

CREATE TABLE #R (
    ExcelID int NOT NULL PRIMARY KEY, DeSifra int NOT NULL, ImePrezime nvarchar(100) COLLATE DATABASE_DEFAULT NULL,
    SifraPruge nvarchar(6) COLLATE DATABASE_DEFAULT NULL, BrojPruge int NULL, PrugaID int NULL, PrugaPo nvarchar(10) COLLATE DATABASE_DEFAULT NULL,
    OdTxt nvarchar(60) COLLATE DATABASE_DEFAULT NULL, DoTxt nvarchar(60) COLLATE DATABASE_DEFAULT NULL, OdUlaz int NULL, DoUlaz int NULL,
    OdID int NULL, DoID int NULL, OdPo nvarchar(30) COLLATE DATABASE_DEFAULT NULL, DoPo nvarchar(30) COLLATE DATABASE_DEFAULT NULL,
    VaziDo date NULL, ExcelTekst nvarchar(60) COLLATE DATABASE_DEFAULT NULL, Razlog nvarchar(300) COLLATE DATABASE_DEFAULT NULL);
-- Oznaka da je prepoznavanje prošlo do kraja (batch prekinut greškom je ne upiše).
CREATE TABLE #Gotovo (Korak int NOT NULL);

INSERT #R (ExcelID, DeSifra, ImePrezime, SifraPruge, BrojPruge, OdTxt, DoTxt, OdUlaz, DoUlaz, VaziDo, ExcelTekst)
SELECT e.ID, e.DeSifra, e.ImePrezime, e.SifraPruge, e.BrojPruge, NULLIF(LTRIM(RTRIM(e.OdTxt)), N''), NULLIF(LTRIM(RTRIM(e.DoTxt)), N''),
       e.OdStanicaID, e.DoStanicaID, e.VaziDo, e.ExcelTekst
FROM planiranje.OP_OsobljePruga_Excel e;

-- PrugaID po šifri (važeća verzija)
UPDATE r SET PrugaID = p.ID, PrugaPo = N'SIFRA'
FROM #R r JOIN planiranje.OP_Pruga p ON p.Sifra = r.SifraPruge
JOIN planiranje.OP_RegistarVerzija v ON v.ID = p.RegistarVerzijaID AND v.Status = N'VAZECA';
-- pa po broju pruge (samo jednoznačno)
UPDATE r SET PrugaID = k.ID, PrugaPo = N'BROJ'
FROM #R r JOIN (
    SELECT CASE p.Kategorija WHEN N'MAGISTRALNA' THEN 100 WHEN N'REGIONALNA' THEN 200 WHEN N'LOKALNA' THEN 300 WHEN N'MANIPULATIVNA' THEN 400 END + p.RedniBroj % 100 AS Broj,
           MIN(p.ID) AS ID
    FROM planiranje.OP_Pruga p JOIN planiranje.OP_RegistarVerzija v ON v.ID = p.RegistarVerzijaID AND v.Status = N'VAZECA'
    GROUP BY CASE p.Kategorija WHEN N'MAGISTRALNA' THEN 100 WHEN N'REGIONALNA' THEN 200 WHEN N'LOKALNA' THEN 300 WHEN N'MANIPULATIVNA' THEN 400 END + p.RedniBroj % 100
    HAVING COUNT(*) = 1) k ON k.Broj = r.BrojPruge
WHERE r.PrugaID IS NULL;

-- Od: navedeni ID -> glavna stanica, mora biti mesto pruge
UPDATE r SET OdID = ISNULL(s.DuplikatOd, s.ID), OdPo = N'ID'
FROM #R r JOIN planiranje.OP_Stanice s ON s.ID = r.OdUlaz
WHERE r.PrugaID IS NOT NULL
  AND EXISTS (SELECT 1 FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = r.PrugaID AND m.StanicaID = ISNULL(s.DuplikatOd, s.ID));
-- Od: naziv -> OP_Stanice (jednoznačna glavna stanica), mora biti mesto pruge
UPDATE r SET OdID = k.GlavnaID, OdPo = N'NAZIV STANICE'
FROM #R r JOIN (
    SELECT r2.ExcelID, MIN(ISNULL(s.DuplikatOd, s.ID)) AS GlavnaID
    FROM #R r2 JOIN planiranje.OP_Stanice s ON s.Naziv COLLATE Latin1_General_CI_AI = r2.OdTxt COLLATE Latin1_General_CI_AI
    WHERE r2.OdID IS NULL AND r2.OdTxt IS NOT NULL AND r2.PrugaID IS NOT NULL
    GROUP BY r2.ExcelID HAVING COUNT(DISTINCT ISNULL(s.DuplikatOd, s.ID)) = 1) k ON k.ExcelID = r.ExcelID
WHERE EXISTS (SELECT 1 FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = r.PrugaID AND m.StanicaID = k.GlavnaID);
-- Od: naziv mesta u OP_PrugaMesto (jednoznačno)
UPDATE r SET OdID = k.StID, OdPo = N'NAZIV MESTA'
FROM #R r JOIN (
    SELECT r2.ExcelID, MIN(m.StanicaID) AS StID
    FROM #R r2 JOIN planiranje.OP_PrugaMesto m ON m.PrugaID = r2.PrugaID AND m.StanicaID IS NOT NULL
         AND m.Naziv COLLATE Latin1_General_CI_AI = r2.OdTxt COLLATE Latin1_General_CI_AI
    WHERE r2.OdID IS NULL AND r2.OdTxt IS NOT NULL
    GROUP BY r2.ExcelID HAVING COUNT(DISTINCT m.StanicaID) = 1) k ON k.ExcelID = r.ExcelID;
-- Od prazno: prvo mesto sa StanicaID po RB
UPDATE r SET OdID = (SELECT TOP 1 m.StanicaID FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = r.PrugaID AND m.StanicaID IS NOT NULL ORDER BY m.RB), OdPo = N'POCETAK PRUGE'
FROM #R r WHERE r.PrugaID IS NOT NULL AND r.OdTxt IS NULL AND r.OdUlaz IS NULL;

-- Do: isto
UPDATE r SET DoID = ISNULL(s.DuplikatOd, s.ID), DoPo = N'ID'
FROM #R r JOIN planiranje.OP_Stanice s ON s.ID = r.DoUlaz
WHERE r.PrugaID IS NOT NULL
  AND EXISTS (SELECT 1 FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = r.PrugaID AND m.StanicaID = ISNULL(s.DuplikatOd, s.ID));
UPDATE r SET DoID = k.GlavnaID, DoPo = N'NAZIV STANICE'
FROM #R r JOIN (
    SELECT r2.ExcelID, MIN(ISNULL(s.DuplikatOd, s.ID)) AS GlavnaID
    FROM #R r2 JOIN planiranje.OP_Stanice s ON s.Naziv COLLATE Latin1_General_CI_AI = r2.DoTxt COLLATE Latin1_General_CI_AI
    WHERE r2.DoID IS NULL AND r2.DoTxt IS NOT NULL AND r2.PrugaID IS NOT NULL
    GROUP BY r2.ExcelID HAVING COUNT(DISTINCT ISNULL(s.DuplikatOd, s.ID)) = 1) k ON k.ExcelID = r.ExcelID
WHERE EXISTS (SELECT 1 FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = r.PrugaID AND m.StanicaID = k.GlavnaID);
UPDATE r SET DoID = k.StID, DoPo = N'NAZIV MESTA'
FROM #R r JOIN (
    SELECT r2.ExcelID, MIN(m.StanicaID) AS StID
    FROM #R r2 JOIN planiranje.OP_PrugaMesto m ON m.PrugaID = r2.PrugaID AND m.StanicaID IS NOT NULL
         AND m.Naziv COLLATE Latin1_General_CI_AI = r2.DoTxt COLLATE Latin1_General_CI_AI
    WHERE r2.DoID IS NULL AND r2.DoTxt IS NOT NULL
    GROUP BY r2.ExcelID HAVING COUNT(DISTINCT m.StanicaID) = 1) k ON k.ExcelID = r.ExcelID;
UPDATE r SET DoID = (SELECT TOP 1 m.StanicaID FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = r.PrugaID AND m.StanicaID IS NOT NULL ORDER BY m.RB DESC), DoPo = N'KRAJ PRUGE'
FROM #R r WHERE r.PrugaID IS NOT NULL AND r.DoTxt IS NULL AND r.DoUlaz IS NULL;

-- Razlog neprenosenja
UPDATE #R SET Razlog = N'Radnik ne postoji u OP_OsobljePlan' WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePlan p WHERE p.DeSifra = #R.DeSifra);
UPDATE #R SET Razlog = ISNULL(Razlog + N'; ', N'') + N'Pruga nije nađena (šifra ' + ISNULL(SifraPruge, N'-') + N', broj ' + ISNULL(CAST(BrojPruge AS nvarchar(10)), N'-') + N')' WHERE PrugaID IS NULL;
UPDATE #R SET Razlog = ISNULL(Razlog + N'; ', N'') + N'Od stanica "' + ISNULL(OdTxt, CAST(OdUlaz AS nvarchar(10))) + N'" nije na pruzi ' + ISNULL(SifraPruge, N'')
WHERE PrugaID IS NOT NULL AND OdID IS NULL;
UPDATE #R SET Razlog = ISNULL(Razlog + N'; ', N'') + N'Do stanica "' + ISNULL(DoTxt, CAST(DoUlaz AS nvarchar(10))) + N'" nije na pruzi ' + ISNULL(SifraPruge, N'')
WHERE PrugaID IS NOT NULL AND DoID IS NULL;
-- Dva reda Excel-a za isti par: nijedan se ne prenosi (ne zna se koji važi)
UPDATE r SET Razlog = ISNULL(r.Razlog + N'; ', N'') + N'Više redova Excel-a za isti par (DeSifra, PrugaID)'
FROM #R r JOIN (SELECT DeSifra, PrugaID FROM #R WHERE PrugaID IS NOT NULL GROUP BY DeSifra, PrugaID HAVING COUNT(*) > 1) d
  ON d.DeSifra = r.DeSifra AND d.PrugaID = r.PrugaID;

SELECT N'1. Prepoznavanje' AS Korak, COUNT(*) AS Redova,
       SUM(CASE WHEN Razlog IS NULL THEN 1 ELSE 0 END) AS ZaPrenos, SUM(CASE WHEN Razlog IS NOT NULL THEN 1 ELSE 0 END) AS Nepreneto,
       SUM(CASE WHEN PrugaPo = N'SIFRA' THEN 1 ELSE 0 END) AS PrugaPoSifri, SUM(CASE WHEN PrugaPo = N'BROJ' THEN 1 ELSE 0 END) AS PrugaPoBroju,
       SUM(CASE WHEN Razlog IS NULL AND s.DeSifra IS NOT NULL THEN 1 ELSE 0 END) AS PostojeciPar
FROM #R LEFT JOIN #Stari s ON s.DeSifra = #R.DeSifra AND s.PrugaID = #R.PrugaID;
SELECT N'1. Od/Do po' AS Korak, ISNULL(OdPo, N'-') AS OdPo, ISNULL(DoPo, N'-') AS DoPo, COUNT(*) AS N FROM #R GROUP BY OdPo, DoPo ORDER BY OdPo, DoPo;
-- Stanica navedena tekstom, a nađena preko duplikata / naziva mesta (za proveru u izveštaju)
SELECT N'1. Tekst -> stanica' AS Korak, r.ExcelID, r.DeSifra, r.SifraPruge, r.OdTxt, r.OdPo, so.Naziv AS OdStanica, r.DoTxt, r.DoPo, sd.Naziv AS DoStanica
FROM #R r LEFT JOIN planiranje.OP_Stanice so ON so.ID = r.OdID LEFT JOIN planiranje.OP_Stanice sd ON sd.ID = r.DoID
WHERE r.OdPo IN (N'NAZIV STANICE', N'NAZIV MESTA') OR r.DoPo IN (N'NAZIV STANICE', N'NAZIV MESTA') ORDER BY r.ExcelID;
-- Od posle Do po RB (informativno: smer upisa u Excel-u; ne sprečava prenos)
SELECT N'1. Od posle Do (info)' AS Korak, r.ExcelID, r.DeSifra, r.SifraPruge, r.ExcelTekst,
       (SELECT MIN(m.RB) FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = r.PrugaID AND m.StanicaID = r.OdID) AS OdRB,
       (SELECT MIN(m.RB) FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = r.PrugaID AND m.StanicaID = r.DoID) AS DoRB
FROM #R r WHERE r.Razlog IS NULL
  AND (SELECT MIN(m.RB) FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = r.PrugaID AND m.StanicaID = r.OdID)
    > (SELECT MIN(m.RB) FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = r.PrugaID AND m.StanicaID = r.DoID);
INSERT #Gotovo VALUES (1);
GO
/* Zaštita: bez završenog prepoznavanja ili sa nepotpunim redom za prenos ništa se ne menja. */
IF OBJECT_ID(N'tempdb..#Gotovo') IS NULL OR NOT EXISTS (SELECT 1 FROM #Gotovo WHERE Korak = 1)
   OR EXISTS (SELECT 1 FROM #R WHERE Razlog IS NULL AND (PrugaID IS NULL OR OdID IS NULL OR DoID IS NULL))
BEGIN
    RAISERROR(N'OP_046: prepoznavanje nije završeno ili red za prenos nema prugu/Od/Do – ništa se ne menja.', 16, 1);
    SET NOEXEC ON;
END
GO
BEGIN TRAN;
GO
/* ---------- 2. Kolone i FK ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_046: transakcija nije otvorena – ostatak se ne izvršava.', 16, 1); SET NOEXEC ON; END
GO
IF COL_LENGTH('planiranje.OP_OsobljePruga', 'OdStanicaID') IS NULL
BEGIN
    ALTER TABLE planiranje.OP_OsobljePruga ADD OdStanicaID int NULL;
    PRINT N'2. Dodata kolona OdStanicaID.';
END
IF COL_LENGTH('planiranje.OP_OsobljePruga', 'DoStanicaID') IS NULL
BEGIN
    ALTER TABLE planiranje.OP_OsobljePruga ADD DoStanicaID int NULL;
    PRINT N'2. Dodata kolona DoStanicaID.';
END
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_046: transakcija nije otvorena – ostatak se ne izvršava.', 16, 1); SET NOEXEC ON; END
GO
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_OP_OsobljePruga_OdStanica')
BEGIN
    ALTER TABLE planiranje.OP_OsobljePruga WITH CHECK ADD CONSTRAINT FK_OP_OsobljePruga_OdStanica FOREIGN KEY (OdStanicaID) REFERENCES planiranje.OP_Stanice(ID);
    PRINT N'2. FK_OP_OsobljePruga_OdStanica.';
END
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_OP_OsobljePruga_DoStanica')
BEGIN
    ALTER TABLE planiranje.OP_OsobljePruga WITH CHECK ADD CONSTRAINT FK_OP_OsobljePruga_DoStanica FOREIGN KEY (DoStanicaID) REFERENCES planiranje.OP_Stanice(ID);
    PRINT N'2. FK_OP_OsobljePruga_DoStanica.';
END
GO
/* ---------- 3. Upis ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_046: transakcija nije otvorena – ostatak se ne izvršava.', 16, 1); SET NOEXEC ON; END
GO
UPDATE o SET OdStanicaID = r.OdID, DoStanicaID = r.DoID, VaziDo = r.VaziDo
FROM planiranje.OP_OsobljePruga o JOIN #R r ON r.DeSifra = o.DeSifra AND r.PrugaID = o.PrugaID
WHERE r.Razlog IS NULL;
PRINT N'3. Postojeći parovi dobili Od/Do/VaziDo iz Excel-a: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N'.';

INSERT planiranje.OP_OsobljePruga (DeSifra, PrugaID, VaziDo, Napomena, OdStanicaID, DoStanicaID)
SELECT r.DeSifra, r.PrugaID, r.VaziDo, N'OP_046 iz Excel-a' + ISNULL(N': ' + r.ExcelTekst, N''), r.OdID, r.DoID
FROM #R r
WHERE r.Razlog IS NULL AND NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePruga o WHERE o.DeSifra = r.DeSifra AND o.PrugaID = r.PrugaID);
PRINT N'3. Novi parovi: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N'.';

UPDATE e SET PrenetoUOsobljePruga = 1
FROM planiranje.OP_OsobljePruga_Excel e JOIN #R r ON r.ExcelID = e.ID
WHERE r.Razlog IS NULL;
PRINT N'3. OP_OsobljePruga_Excel označeno preneto: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N'.';
GO
/* ---------- 4. Provere ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_046: transakcija nije otvorena – ostatak se ne izvršava.', 16, 1); SET NOEXEC ON; END
GO
DECLARE @n int;
-- 4.1 Svih 11 starih parova postoji
SELECT @n = COUNT(*) FROM #Stari s WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePruga o WHERE o.DeSifra = s.DeSifra AND o.PrugaID = s.PrugaID);
IF @n > 0 INSERT #Krit VALUES (N'4.1 Nestao stari red OP_OsobljePruga', @n);
-- 4.2 Broj redova = stari + novi parovi
SELECT @n = (SELECT COUNT(*) FROM planiranje.OP_OsobljePruga)
          - (SELECT COUNT(*) FROM #Stari)
          - (SELECT COUNT(*) FROM #R r WHERE r.Razlog IS NULL AND NOT EXISTS (SELECT 1 FROM #Stari s WHERE s.DeSifra = r.DeSifra AND s.PrugaID = r.PrugaID));
IF @n <> 0 INSERT #Krit VALUES (N'4.2 Broj redova OP_OsobljePruga ne odgovara (razlika)', @n);
-- 4.3 Svaki preneti red Excel-a ima par sa istim Od/Do/VaziDo
SELECT @n = COUNT(*) FROM planiranje.OP_OsobljePruga_Excel e JOIN #R r ON r.ExcelID = e.ID
WHERE e.PrenetoUOsobljePruga = 1 AND NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePruga o WHERE o.DeSifra = r.DeSifra AND o.PrugaID = r.PrugaID
      AND o.OdStanicaID = r.OdID AND o.DoStanicaID = r.DoID AND ISNULL(o.VaziDo, '19000101') = ISNULL(r.VaziDo, '19000101'));
IF @n > 0 INSERT #Krit VALUES (N'4.3 Preneti red bez odgovarajućeg para', @n);
-- 4.4 Broj označenih = broj za prenos
SELECT @n = (SELECT COUNT(*) FROM planiranje.OP_OsobljePruga_Excel WHERE PrenetoUOsobljePruga = 1) - (SELECT COUNT(*) FROM #R WHERE Razlog IS NULL);
IF @n <> 0 INSERT #Krit VALUES (N'4.4 PrenetoUOsobljePruga ne odgovara (razlika)', @n);
-- 4.5 Od/Do svakog reda sa stanicama su mesta njegove pruge
SELECT @n = COUNT(*) FROM planiranje.OP_OsobljePruga o
WHERE (o.OdStanicaID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = o.PrugaID AND m.StanicaID = o.OdStanicaID))
   OR (o.DoStanicaID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = o.PrugaID AND m.StanicaID = o.DoStanicaID));
IF @n > 0 INSERT #Krit VALUES (N'4.5 Od/Do nije mesto pruge', @n);
-- 4.6 Svi radnici u OP_OsobljePlan
SELECT @n = COUNT(*) FROM planiranje.OP_OsobljePruga o WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePlan p WHERE p.DeSifra = o.DeSifra);
IF @n > 0 INSERT #Krit VALUES (N'4.6 Radnik nije u OP_OsobljePlan', @n);
-- 4.7 FK postoje i provereni
SELECT @n = 2 - COUNT(*) FROM sys.foreign_keys WHERE name IN (N'FK_OP_OsobljePruga_OdStanica', N'FK_OP_OsobljePruga_DoStanica') AND is_not_trusted = 0;
IF @n <> 0 INSERT #Krit VALUES (N'4.7 FK Od/Do stanica nedostaje ili nije proveren', @n);
-- 4.8 Ugašen duplikat kao Od/Do
SELECT @n = COUNT(*) FROM planiranje.OP_OsobljePruga o JOIN planiranje.OP_Stanice s ON s.ID IN (o.OdStanicaID, o.DoStanicaID) WHERE s.DuplikatOd IS NOT NULL;
IF @n > 0 INSERT #Krit VALUES (N'4.8 Od/Do je ugašeni duplikat', @n);

SELECT N'4. Kritično' AS Korak, Provera, Broj FROM #Krit;
SELECT N'4. Nepreneto' AS Korak, r.ExcelID, r.DeSifra, r.ImePrezime, r.SifraPruge, r.ExcelTekst, r.Razlog FROM #R r WHERE r.Razlog IS NOT NULL ORDER BY r.ExcelID;
SELECT N'4. Stari parovi posle' AS Korak, o.DeSifra, p.Sifra, o.OdStanicaID, so.Naziv AS Od, o.DoStanicaID, sd.Naziv AS Do, o.VaziDo, o.Napomena
FROM #Stari s JOIN planiranje.OP_OsobljePruga o ON o.DeSifra = s.DeSifra AND o.PrugaID = s.PrugaID
JOIN planiranje.OP_Pruga p ON p.ID = o.PrugaID LEFT JOIN planiranje.OP_Stanice so ON so.ID = o.OdStanicaID LEFT JOIN planiranje.OP_Stanice sd ON sd.ID = o.DoStanicaID
ORDER BY o.DeSifra, p.Sifra;
GO
/* ---------- 5. COMMIT / ROLLBACK ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_046: transakcija nije otvorena – ostatak se ne izvršava.', 16, 1); SET NOEXEC ON; END
GO
SELECT N'POSLE' AS Stanje, (SELECT COUNT(*) FROM planiranje.OP_OsobljePruga) AS OsobljePruga,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljePruga WHERE OdStanicaID IS NOT NULL AND DoStanicaID IS NOT NULL) AS SaOdDo,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljePruga WHERE OdStanicaID = DoStanicaID) AS OdJednakoDo,
       (SELECT COUNT(DISTINCT DeSifra) FROM planiranje.OP_OsobljePruga) AS Radnika,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljePruga_Excel WHERE PrenetoUOsobljePruga = 1) AS ExcelPreneto;
DECLARE @k int;
SELECT @k = COUNT(*) FROM #Krit;
IF @k = 0 AND (SELECT Potvrdi FROM #Cfg) = 1
BEGIN
    COMMIT;
    PRINT N'OP_046: COMMIT (kritične provere prošle).';
END
ELSE
BEGIN
    ROLLBACK;
    IF @k > 0 PRINT N'OP_046: KRITIČNA ODSTUPANJA (' + CAST(@k AS nvarchar(10)) + N') – ROLLBACK (spisak iznad).';
    ELSE PRINT N'OP_046: PROBA – ROLLBACK (provere prošle).';
END
GO
SET NOEXEC OFF;
GO
