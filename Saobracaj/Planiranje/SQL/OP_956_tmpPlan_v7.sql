/* =====================================================================
   OP_956_tmpPlan_v7.sql
   Dorada v7 forme „tmpJOBS“: četiri nova ključa u tmpPlanParametar. Idempotentna; ne menja nijedan sačuvan plan.
   - PRESEDANJE_CEKANJE_MAX_MIN, PRESEDANJE_REZERVA_MIN: jedno presedanje u povratku i dolasku osoblja.
   - KOLEGA_CEKA_MAX_MIN: koliko kolega koji vozi čeka da se ne vraća prazan.
   - IZBOR_SMENA: 0 = dosadašnji izbor smena, 1 = novi (biranje celih smena); podrazumevano 1, vrednost koja već postoji se ne menja.
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT).
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_956_tmpPlan_v7.sql [-Potvrdi]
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
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'PRESEDANJE_CEKANJE_MAX_MIN') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'PRESEDANJE_CEKANJE_MAX_MIN', 60, N'min', N'Presedanje osoblja: najduže čekanje između dva dela puta', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'PRESEDANJE_REZERVA_MIN') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'PRESEDANJE_REZERVA_MIN', 30, N'min', N'Presedanje na putu na posao: najmanja rezerva između dva dela puta', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'KOLEGA_CEKA_MAX_MIN') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'KOLEGA_CEKA_MAX_MIN', 120, N'min', N'Kolega koji vozi druge čeka najviše toliko da se ne vraća prazan', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'IZBOR_SMENA') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'IZBOR_SMENA', 1, N'0/1', N'Izbor smena mašinovođa: 0 = dosadašnji, 1 = novi', N'PROMPT');
GO
DECLARE @p int, @ok bit;
SELECT @p = COUNT(*) FROM planiranje.tmpPlanParametar WHERE Kljuc IN (N'PRESEDANJE_CEKANJE_MAX_MIN', N'PRESEDANJE_REZERVA_MIN', N'KOLEGA_CEKA_MAX_MIN', N'IZBOR_SMENA');
SET @ok = CASE WHEN @p = 4 AND @@TRANCOUNT = 1 THEN 1 ELSE 0 END;
PRINT N'Parametara: ' + CAST(@p AS nvarchar(10));
IF @ok = 1 AND (SELECT Potvrdi FROM #Cfg) = 1
BEGIN COMMIT; PRINT N'COMMIT'; END
ELSE
BEGIN IF @@TRANCOUNT > 0 ROLLBACK; PRINT CASE WHEN @ok = 1 THEN N'PROBA - ROLLBACK (provera prošla)' ELSE N'PROVERA NIJE PROŠLA - ROLLBACK' END; END
GO