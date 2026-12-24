/* =====================================================================
   OP_943_tmp_NT_Podaci.sql – NT1 (22.12.2026), dopuna OP_940
   planiranje.tmpNTDokument.Podaci: ceo pročitan dokument (JSON) – poređenje pošiljke se ponovo računa iz baze
   kada stigne novi dokument (kurs i osnovica TCD-a, UCR spisak Ladeliste, strane polja, ispostave …).
   Forma ne čita ovu kolonu. Samo šema planiranje. Jedna transakcija; @Potvrdi iz #Cfg (Pokreni-OpSql.ps1).
   Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_943_tmp_NT_Podaci.sql [-Potvrdi]
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON;
IF OBJECT_ID('tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
DECLARE @Potvrdi bit;
SELECT @Potvrdi = Potvrdi FROM #Cfg;

BEGIN TRANSACTION;

IF OBJECT_ID(N'planiranje.tmpNTDokument', N'U') IS NULL
BEGIN
    RAISERROR(N'planiranje.tmpNTDokument ne postoji – prvo OP_940', 16, 1);
END
ELSE IF COL_LENGTH(N'planiranje.tmpNTDokument', N'Podaci') IS NULL
    EXEC(N'ALTER TABLE planiranje.tmpNTDokument ADD Podaci nvarchar(max) NULL');

-- provera
DECLARE @Ima int = CASE WHEN COL_LENGTH(N'planiranje.tmpNTDokument', N'Podaci') IS NULL THEN 0 ELSE 1 END;
SELECT @Ima AS KolonaPodaci;

IF @Ima = 1 AND @Potvrdi = 1
BEGIN
    COMMIT TRANSACTION;
    SELECT N'UPISANO (COMMIT)' AS Rezultat;
END
ELSE
BEGIN
    ROLLBACK TRANSACTION;
    SELECT CASE WHEN @Ima = 1 THEN N'PROBA – ROLLBACK (provera prošla)' ELSE N'GREŠKA – ROLLBACK' END AS Rezultat;
END
