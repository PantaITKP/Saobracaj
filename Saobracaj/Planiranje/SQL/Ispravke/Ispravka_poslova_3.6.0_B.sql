-- Ispravka 3.6.0, odeljak B (PROMPT_v3.6.0 C1 – invarijante teretnice; provera Claude Code 18.12.2026. na bazi i originalima). Menja samo šemu planiranje.
-- C1 4589 (UID 3131 „reexport docs_12wagons.pdf“ + „reexport docs_13wagons.pdf“, voz 119 → 378, 25 kola): dva CIM-a istog voza dala su dve aktivne teretnice
--       grupe 1 (4555 – 13 kola, 4556 – 12 kola, bez zajedničkih kola). Jedna teretnica po grupi: stavke 4556 se dopisuju u 4555 (RB 14–25, redosled kao u 4556),
--       4556 Zamenjena (ZamenjenaTeretnicaID 4555). Mase stavki se ne menjaju (4556: neto liči na bruto – navedeno u izveštaju, ručna provera).
-- Izmenio / istorija razlog ISPRAVKA. Rezervne kopije: planiranje.bkp_360_B_tmpTeretnica, bkp_360_B_tmpTeretnicaStavke.
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.6.0';

IF OBJECT_ID('planiranje.bkp_360_B_tmpTeretnica') IS NULL
    SELECT t.* INTO planiranje.bkp_360_B_tmpTeretnica FROM planiranje.tmpTeretnica t WHERE t.ID IN (4555, 4556);
IF OBJECT_ID('planiranje.bkp_360_B_tmpTeretnicaStavke') IS NULL
    SELECT s.* INTO planiranje.bkp_360_B_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice IN (4555, 4556);

SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki
FROM planiranje.tmpTeretnica t WHERE t.ID IN (4555, 4556);

BEGIN TRANSACTION;
DECLARE @n1 int, @n2 int;
DECLARE @presek int = (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke a JOIN planiranje.tmpTeretnicaStavke b ON a.BrojKola = b.BrojKola WHERE a.BrojTeretnice = 4555 AND b.BrojTeretnice = 4556);
DECLARE @max int = (SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4555);

UPDATE s SET BrojTeretnice = 4555, RB = @max + s.RB
FROM planiranje.tmpTeretnicaStavke s
WHERE s.BrojTeretnice = 4556 AND @presek = 0 AND @max = 13
  AND EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 4555 AND JobID = 4589 AND ISNULL(Zamenjena, 0) = 0)
  AND EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 4556 AND JobID = 4589 AND ISNULL(Zamenjena, 0) = 0);
SET @n1 = @@ROWCOUNT;
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 4555, Izmenjeno = SYSDATETIME() WHERE ID = 4556 AND JobID = 4589 AND ISNULL(Zamenjena, 0) = 0 AND @n1 = 12;
SET @n2 = @@ROWCOUNT;
UPDATE planiranje.tmpTeretnica SET Napomena = LEFT(N'Ispravka 3.6.0 (C1): stavke teretnice 4556 (reexport docs_12wagons.pdf, 12 kola) dopisane kao RB 14–25 – jedna teretnica grupe'
       + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE N' | ' + Napomena END, 2000), Izmenjeno = SYSDATETIME()
WHERE ID = 4555 AND @n2 = 1;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT 4589, 4556, N'Zamenjena', N'0', N'1', 30520, 'ISPRAVKA', @V + N' (C1): dva CIM-a istog voza (13 + 12 kola) – jedna teretnica grupe 1 (4555, 25 stavki)', SYSDATETIME(), 'Agent' WHERE @n2 = 1;
UPDATE planiranje.tmpJobs SET Izmenio = @V, Izmenjeno = SYSDATETIME() WHERE ID = 4589 AND @n2 = 1;

-- provere
DECLARE @e1 int = (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 4589 AND Grupa = 1 AND ISNULL(Zamenjena, 0) = 0);
DECLARE @e2 int = (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4555);
DECLARE @e3 int = (SELECT COUNT(DISTINCT RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4555);
DECLARE @e4 int = (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4556);
SELECT N'POSLE' Stanje, @presek Presek, @n1 Stavki, @n2 Ter, @e1 AktivnihTer4589G1, @e2 Stavki4555, @e3 RazlicitihRB, @e4 Stavki4556;
IF @presek <> 0 OR @n1 <> 12 OR @n2 <> 1 OR @e1 <> 1 OR @e2 <> 25 OR @e3 <> 25 OR @e4 <> 0
BEGIN ROLLBACK; RAISERROR('Provera pala – ROLLBACK.', 16, 1); RETURN; END;
IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Ishod; END ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Ishod; END
