/* OP_045_TaskAktivanPlan.sql: task, polje „Aktivan za planiranje“ (zahtev korisnika 01.12.2026). Idempotentna, nivo kompatibilnosti 80.
   - OP_Task.AktivanPlan (bit, podrazumevano 1): nov task je aktivan. Neaktivan task se vidi na ekranima Taskovi i JOBS (siv),
     ali ne ulazi u gantograme lokomotiva i osoblja ni u Ponudu osoblja, ne može da se lansira i ne dobija lokomotive ni osoblje.
   - Isključuje se samo otvoren task; postojeći taskovi dobijaju 1, pa se ništa ne menja dok korisnik ne isključi task.
   - Program radi i dok skripta nije puštena: svi taskovi su aktivni, a promena polja javlja da treba pustiti ovu skriptu.
   Pokreće se posle OP_022 (Taskovi). */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
GO

IF COL_LENGTH(N'planiranje.OP_Task', N'AktivanPlan') IS NULL
    ALTER TABLE planiranje.OP_Task ADD AktivanPlan bit NOT NULL CONSTRAINT DF_OP_Task_AktivanPlan DEFAULT (1);
GO

/* Provera ------------------------------------------------------------------ */
SELECT N'Taskovi po aktivnosti za planiranje (OP_045)' AS Provera, Status,
       SUM(CASE WHEN AktivanPlan = 1 THEN 1 ELSE 0 END) AS Aktivnih,
       SUM(CASE WHEN AktivanPlan = 0 THEN 1 ELSE 0 END) AS Neaktivnih
FROM planiranje.OP_Task GROUP BY Status ORDER BY Status;
GO

PRINT N'OP_045 završena.';
GO

/* Poništavanje (ručno, po potrebi):

ALTER TABLE planiranje.OP_Task DROP CONSTRAINT DF_OP_Task_AktivanPlan;
ALTER TABLE planiranje.OP_Task DROP COLUMN AktivanPlan;
*/
