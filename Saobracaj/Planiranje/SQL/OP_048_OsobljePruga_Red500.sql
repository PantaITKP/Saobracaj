/* =====================================================================
   OP_048_OsobljePruga_Red500.sql
   Obnova posle OP_900, dopuna koraka 3 (odluka korisnika 04.12.2026, tačka 1):
   red 500 iz OP_OsobljePruga_Excel (radnik 102, R18, "Niš - Prokuplje") se prenosi
   kao Od = Doljevac (122), Do = Prokuplje (283) na pruzi R18 važeće verzije.
   - Dodaje se par (102, R18) ako ne postoji; VaziDo iz Excel-a.
   - OP_OsobljePruga_Excel red 500: PrenetoUOsobljePruga = 1 (tekst Excel-a se ne menja).
   - Deonica Niš - Doljevac je na M2; radnik 102 nema M2 – samo se prijavljuje, ne dodaje.
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT samo ako provere prođu do kraja).
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_048_OsobljePruga_Red500.sql [-Potvrdi]
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ARITHABORT ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET NOEXEC OFF;
GO
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
CREATE TABLE #Krit (Provera nvarchar(200) COLLATE DATABASE_DEFAULT NOT NULL, Broj int NOT NULL);
CREATE TABLE #Gotovo (Korak int NOT NULL);
GO
DECLARE @g nvarchar(400), @pruga int;
SELECT @pruga = p.ID FROM planiranje.OP_Pruga p JOIN planiranje.OP_RegistarVerzija v ON v.ID = p.RegistarVerzijaID AND v.Status = N'VAZECA' WHERE p.Sifra = N'R18';
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePruga_Excel WHERE ID = 500 AND DeSifra = 102 AND SifraPruge = N'R18' AND PrenetoUOsobljePruga = 0)
    SET @g = N'Red 500 nije (102, R18, nepreneto) – ništa se ne menja.';
ELSE IF @pruga IS NULL
    SET @g = N'R18 nije u važećoj verziji.';
ELSE IF NOT EXISTS (SELECT 1 FROM planiranje.OP_PrugaMesto WHERE PrugaID = @pruga AND StanicaID = 122)
     OR NOT EXISTS (SELECT 1 FROM planiranje.OP_PrugaMesto WHERE PrugaID = @pruga AND StanicaID = 283)
    SET @g = N'Doljevac (122) ili Prokuplje (283) nije mesto R18.';
ELSE IF COL_LENGTH('planiranje.OP_OsobljePruga', 'OdStanicaID') IS NULL
    SET @g = N'Nema kolone OdStanicaID (prvo OP_046).';
IF @g IS NOT NULL
BEGIN
    RAISERROR(N'OP_048: %s', 16, 1, @g);
    SET NOEXEC ON;
END
GO
SELECT N'PRE' AS Stanje, (SELECT COUNT(*) FROM planiranje.OP_OsobljePruga) AS OsobljePruga,
       (SELECT COUNT(*) FROM planiranje.OP_OsobljePruga_Excel WHERE PrenetoUOsobljePruga = 1) AS ExcelPreneto;
-- Prijava: da li radnik 102 ima M2 (deonica Niš - Doljevac); ništa se ne dodaje.
SELECT N'Info: radnik 102 na M2' AS Provera, COUNT(*) AS Broj
FROM planiranje.OP_OsobljePruga o JOIN planiranje.OP_Pruga p ON p.ID = o.PrugaID WHERE o.DeSifra = 102 AND p.Sifra = N'M2';
GO
BEGIN TRAN;
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_048: transakcija nije otvorena – ostatak se ne izvršava.', 16, 1); SET NOEXEC ON; END
GO
DECLARE @pruga int;
SELECT @pruga = p.ID FROM planiranje.OP_Pruga p JOIN planiranje.OP_RegistarVerzija v ON v.ID = p.RegistarVerzijaID AND v.Status = N'VAZECA' WHERE p.Sifra = N'R18';
UPDATE o SET OdStanicaID = 122, DoStanicaID = 283, VaziDo = e.VaziDo
FROM planiranje.OP_OsobljePruga o JOIN planiranje.OP_OsobljePruga_Excel e ON e.ID = 500
WHERE o.DeSifra = 102 AND o.PrugaID = @pruga;
PRINT N'Postojeći par dopunjen: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N'.';
INSERT planiranje.OP_OsobljePruga (DeSifra, PrugaID, VaziDo, Napomena, OdStanicaID, DoStanicaID)
SELECT 102, @pruga, e.VaziDo, N'OP_048 iz Excel-a: ' + ISNULL(e.ExcelTekst, N'') + N' (odluka 04.12.: Od = Doljevac)', 122, 283
FROM planiranje.OP_OsobljePruga_Excel e
WHERE e.ID = 500 AND NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePruga o WHERE o.DeSifra = 102 AND o.PrugaID = @pruga);
PRINT N'Novi par: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N'.';
UPDATE planiranje.OP_OsobljePruga_Excel SET PrenetoUOsobljePruga = 1 WHERE ID = 500;
PRINT N'Excel red 500 označen: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N'.';
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_048: transakcija nije otvorena – ostatak se ne izvršava.', 16, 1); SET NOEXEC ON; END
GO
DECLARE @n int, @pruga int;
SELECT @pruga = p.ID FROM planiranje.OP_Pruga p JOIN planiranje.OP_RegistarVerzija v ON v.ID = p.RegistarVerzijaID AND v.Status = N'VAZECA' WHERE p.Sifra = N'R18';
SELECT @n = COUNT(*) FROM planiranje.OP_OsobljePruga WHERE DeSifra = 102 AND PrugaID = @pruga AND OdStanicaID = 122 AND DoStanicaID = 283;
IF @n <> 1 INSERT #Krit VALUES (N'Par (102, R18) Doljevac - Prokuplje nije upisan', @n);
SELECT @n = 509 - COUNT(*) FROM planiranje.OP_OsobljePruga;
IF @n <> 0 INSERT #Krit VALUES (N'OP_OsobljePruga nema 509 redova (razlika)', @n);
SELECT @n = 500 - COUNT(*) FROM planiranje.OP_OsobljePruga_Excel WHERE PrenetoUOsobljePruga = 1;
IF @n <> 0 INSERT #Krit VALUES (N'Excel: nije svih 500 preneto (razlika)', @n);
SELECT N'Kritično' AS Korak, Provera, Broj FROM #Krit;
SELECT N'Red' AS Korak, o.DeSifra, p.Sifra, so.Naziv AS Od, sd.Naziv AS Do, o.VaziDo, o.Napomena
FROM planiranje.OP_OsobljePruga o JOIN planiranje.OP_Pruga p ON p.ID = o.PrugaID
LEFT JOIN planiranje.OP_Stanice so ON so.ID = o.OdStanicaID LEFT JOIN planiranje.OP_Stanice sd ON sd.ID = o.DoStanicaID
WHERE o.DeSifra = 102 AND o.PrugaID = @pruga;
INSERT #Gotovo VALUES (4);
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_048: transakcija nije otvorena – ostatak se ne izvršava.', 16, 1); SET NOEXEC ON; END
GO
DECLARE @k int;
SELECT @k = COUNT(*) FROM #Krit;
IF NOT EXISTS (SELECT 1 FROM #Gotovo WHERE Korak = 4)
BEGIN
    INSERT #Krit VALUES (N'Provere nisu izvršene do kraja', 1);
    SET @k = @k + 1;
END
IF @k = 0 AND (SELECT Potvrdi FROM #Cfg) = 1
BEGIN
    COMMIT;
    PRINT N'OP_048: COMMIT (provere prošle).';
END
ELSE
BEGIN
    ROLLBACK;
    IF @k > 0 PRINT N'OP_048: KRITIČNA ODSTUPANJA (' + CAST(@k AS nvarchar(10)) + N') – ROLLBACK.';
    ELSE PRINT N'OP_048: PROBA – ROLLBACK (provere prošle).';
END
GO
SET NOEXEC OFF;
GO
