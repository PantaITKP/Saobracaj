-- Ispravka 3.6.0, odeljak C (PROMPT_v3.6.0 C2 – granice; provera Claude Code 19.12.2026. na bazi i originalu). Menja samo šemu planiranje.
-- C2 1865 (UID 1169 „Dokumentacija za predaju ID 1726 Subotica gr. - Presevo gr.“, 7 CIM fuvarlevél, Sajószentpéter → Thriasio, TRANZIT 30 kola):
--       Stanica3ID prazan uz napomenu „Stanica1 i Stanica3 bi bile ista stanica (329)“, a prevozni put r13 „Kelebia/Subotica gr- Presevo gr/Tabanovce gr.-Gevgelija“
--       i naslov maila navode izlaz Preševo gr. (274; kandidat 1.00). Stanica3ID = 274 (polje nije ručno menjano, posao bez NajavaID).
--       Posle ispravke noćna provera (C1, pravilo 1.1.1) vidi par tranzita 1865 + 4540 (Thriasio → Sajószentpéter, Preševo gr. → Subotica gr., 30 istih kola,
--       12 dana) – spajanje radi agent po svojim pravilima, ne ova skripta.
-- Izmenio / istorija razlog ISPRAVKA. Rezervne kopije: planiranje.bkp_360_C_tmpJobs, bkp_360_C_tmpJobsPolje.
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.6.0';

IF OBJECT_ID('planiranje.bkp_360_C_tmpJobs') IS NULL
    SELECT j.* INTO planiranje.bkp_360_C_tmpJobs FROM planiranje.tmpJobs j WHERE j.ID IN (1865);
IF OBJECT_ID('planiranje.bkp_360_C_tmpJobsPolje') IS NULL
    SELECT p.* INTO planiranje.bkp_360_C_tmpJobsPolje FROM planiranje.tmpJobsPolje p WHERE p.JobID IN (1865) AND p.Kolona = 'Stanica3ID';

SELECT N'PRE' Stanje, j.ID, j.VrstaPosla, j.Stanica1ID, j.Stanica3ID, j.NajavaID1, j.NajavaID2, p.Vrednost PoljeVrednost, p.RucnoIzmenjeno
FROM planiranje.tmpJobs j LEFT JOIN planiranje.tmpJobsPolje p ON p.JobID = j.ID AND p.Kolona = 'Stanica3ID' WHERE j.ID = 1865;

BEGIN TRANSACTION;
DECLARE @n1 int, @n2 int;
UPDATE planiranje.tmpJobs SET Stanica3ID = 274, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 1865 AND Stanica3ID IS NULL AND Stanica1ID = 329 AND VrstaPosla = 'TRANZIT' AND NajavaID1 IS NULL AND NajavaID2 IS NULL
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 1865 AND Kolona = 'Stanica3ID' AND RucnoIzmenjeno = 1);
SET @n1 = @@ROWCOUNT;
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'274', Pouzdanost = 1, Izvor = 'Agent', Izmenio = @V, Izmenjeno = SYSDATETIME(),
       Rubrika = N'r13/r50/r57/naslov (drugi prelaz u Srbiji na putu)',
       TekstIzDokumenta = LEFT(N'Ispravka 3.6.0 (C2): prevozni put „Kelebia/Subotica gr- Presevo gr/Tabanovce“ i naslov „Subotica gr. - Presevo gr.“ – ulaz Subotica gr. (329), izlaz Preševo gr. (274) | ' + ISNULL(TekstIzDokumenta, N''), 1000)
WHERE JobID = 1865 AND Kolona = 'Stanica3ID' AND ISNULL(RucnoIzmenjeno, 0) = 0 AND @n1 = 1;
SET @n2 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme, Izvor)
SELECT 1865, N'Stanica3ID', NULL, N'274', 'ISPRAVKA', @V + N' (C2): tranzit – izlazna granica Preševo gr. iz prevoznog puta (drugi prelaz u Srbiji posle ulaza Subotica gr.)', SYSDATETIME(), 'Agent' WHERE @n1 = 1;

-- provere
DECLARE @e1 int = (SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 1865 AND Stanica1ID = 329 AND Stanica3ID = 274);
DECLARE @e2 int = (SELECT COUNT(*) FROM planiranje.tmpJobsPolje WHERE JobID = 1865 AND Kolona = 'Stanica3ID' AND Vrednost = N'274');
SELECT N'POSLE' Stanje, @n1 Posao, @n2 Polje, @e1 Posao1865, @e2 Polje1865;
IF @n1 <> 1 OR @n2 <> 1 OR @e1 <> 1 OR @e2 <> 1
BEGIN ROLLBACK; RAISERROR('Provera pala – ROLLBACK.', 16, 1); RETURN; END;
IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Ishod; END ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Ishod; END
