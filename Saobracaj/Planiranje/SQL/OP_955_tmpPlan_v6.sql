/* =====================================================================
   OP_955_tmpPlan_v6.sql
   Dorada v6 forme „tmpJOBS“: novi ključ u tmpPlanParametar. Idempotentna; ne menja nijedan sačuvan plan.
   - DOLAZAK_PRE_PREUZIMANJA_MAX_H: redovni zaposleni stiže u stanicu najviše toliko sati pre preuzimanja.
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT).
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_955_tmpPlan_v6.sql [-Potvrdi]
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
GO
IF OBJECT_ID(N'tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
GO
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
GO
BEGIN TRAN;
GO
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'DOLAZAK_PRE_PREUZIMANJA_MAX_H') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'DOLAZAK_PRE_PREUZIMANJA_MAX_H', 2, N'h', N'Redovni zaposleni dolazi u stanicu najviše toliko sati pre preuzimanja; ko stanuje u tom mestu je izuzet', N'PROMPT');
GO
DECLARE @p int, @ok bit;
SELECT @p = COUNT(*) FROM planiranje.tmpPlanParametar WHERE Kljuc = N'DOLAZAK_PRE_PREUZIMANJA_MAX_H';
SET @ok = CASE WHEN @p = 1 AND @@TRANCOUNT = 1 THEN 1 ELSE 0 END;
PRINT N'Parametara: ' + CAST(@p AS nvarchar(10));
IF @ok = 1 AND (SELECT Potvrdi FROM #Cfg) = 1
BEGIN COMMIT; PRINT N'COMMIT'; END
ELSE
BEGIN IF @@TRANCOUNT > 0 ROLLBACK; PRINT CASE WHEN @ok = 1 THEN N'PROBA - ROLLBACK (provera prošla)' ELSE N'PROVERA NIJE PROŠLA - ROLLBACK' END; END
GO