-- Ispravka 3.6.0, odeljak D (code-review 19.12.2026. nad SQL C). Menja samo šemu planiranje.
-- SQL C je u tmpJobsPolje za 1865 / Stanica3ID upisao Pouzdanost = 1, a agent čuva pouzdanost na skali 0–100 (kandidat 1.00 = 100).
-- Polje bi na formi i u merenju izgledalo kao nesigurno (1 %). Pouzdanost = 100 (samo red koji je upisala Ispravka 3.6.0, nije ručno menjan).
-- Rezervna kopija: planiranje.bkp_360_D_tmpJobsPolje. Istorija razlog ISPRAVKA.
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.6.0';

IF OBJECT_ID('planiranje.bkp_360_D_tmpJobsPolje') IS NULL
    SELECT p.* INTO planiranje.bkp_360_D_tmpJobsPolje FROM planiranje.tmpJobsPolje p WHERE p.JobID IN (1865) AND p.Kolona = 'Stanica3ID' AND p.TeretnicaID IS NULL;

SELECT N'PRE' Stanje, p.ID, p.JobID, p.Kolona, p.Vrednost, p.Pouzdanost, p.RucnoIzmenjeno, p.Izmenio
FROM planiranje.tmpJobsPolje p WHERE p.JobID = 1865 AND p.Kolona = 'Stanica3ID' AND p.TeretnicaID IS NULL;

BEGIN TRANSACTION;
DECLARE @n1 int;
UPDATE planiranje.tmpJobsPolje SET Pouzdanost = 100, Izmenjeno = SYSDATETIME()
WHERE JobID = 1865 AND Kolona = 'Stanica3ID' AND TeretnicaID IS NULL AND Vrednost = N'274' AND Pouzdanost = 1 AND Izmenio = @V AND ISNULL(RucnoIzmenjeno, 0) = 0;
SET @n1 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme, Izvor)
SELECT 1865, N'Stanica3ID', N'274', N'274', 'ISPRAVKA', @V + N' (D): pouzdanost polja 1 → 100 (skala 0–100; SQL C upisao 1)', SYSDATETIME(), 'Agent' WHERE @n1 = 1;

-- provere
DECLARE @e1 int = (SELECT COUNT(*) FROM planiranje.tmpJobsPolje WHERE JobID = 1865 AND Kolona = 'Stanica3ID' AND TeretnicaID IS NULL AND Vrednost = N'274' AND Pouzdanost = 100);
DECLARE @e2 int = (SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 1865 AND Stanica3ID = 274);
SELECT N'POSLE' Stanje, @n1 Polje, @e1 Polje100, @e2 Posao274;
IF @n1 <> 1 OR @e1 <> 1 OR @e2 <> 1
BEGIN ROLLBACK; RAISERROR('Provera pala – ROLLBACK.', 16, 1); RETURN; END;
IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Ishod; END ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Ishod; END
