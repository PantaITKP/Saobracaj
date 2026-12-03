/* OP_047_LokomotivaPlaniranje.sql: lokomotiva, „Planiranje“ i ručna lokacija (zahtev korisnika 03.12.2026). Idempotentna, nivo kompatibilnosti 80.
   - OP_Lokomotive.UPlaniranju (bit, podrazumevano 1): lokomotiva ulazi u planiranje. Lokomotiva koja ne ulazi ne vidi se
     u ponudi lokomotiva za task (Taskovi, Dodaj vučnu/potisak). Postojeće lokomotive dobijaju 1, pa se ništa ne menja.
   - OP_Lokomotive.StatusPlana (NULL, U_PUTU, RASFORMIRANA) i LokacijaStanicaID: lokomotiva u putu ili rasformirana u stanici.
     Sa unetom stanicom ponuda je računa kao ručnu lokaciju (km i vreme dolaska od te stanice), umesto GPS-a i matične stanice.
   - LokacijaVreme i LokacijaIzmenio: kad je i ko upisao status i lokaciju.
   - Program radi i dok skripta nije puštena: sve aktivne lokomotive se planiraju, a čuvanje javlja da treba pustiti ovu skriptu.
   Pokreće se posle OP_001 (OP_Lokomotive, OP_Stanice). */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
GO

IF COL_LENGTH(N'planiranje.OP_Lokomotive', N'UPlaniranju') IS NULL
    ALTER TABLE planiranje.OP_Lokomotive ADD UPlaniranju bit NOT NULL CONSTRAINT DF_OP_Lokomotive_UPlaniranju DEFAULT (1);
GO

IF COL_LENGTH(N'planiranje.OP_Lokomotive', N'StatusPlana') IS NULL
    ALTER TABLE planiranje.OP_Lokomotive ADD StatusPlana nvarchar(20) NULL;
GO

IF COL_LENGTH(N'planiranje.OP_Lokomotive', N'LokacijaStanicaID') IS NULL
    ALTER TABLE planiranje.OP_Lokomotive ADD LokacijaStanicaID int NULL;
GO

IF COL_LENGTH(N'planiranje.OP_Lokomotive', N'LokacijaVreme') IS NULL
    ALTER TABLE planiranje.OP_Lokomotive ADD LokacijaVreme datetime2(0) NULL;
GO

IF COL_LENGTH(N'planiranje.OP_Lokomotive', N'LokacijaIzmenio') IS NULL
    ALTER TABLE planiranje.OP_Lokomotive ADD LokacijaIzmenio nvarchar(128) NULL;
GO

IF OBJECT_ID(N'planiranje.CK_OP_Lokomotive_StatusPlana', N'C') IS NULL
    ALTER TABLE planiranje.OP_Lokomotive ADD CONSTRAINT CK_OP_Lokomotive_StatusPlana CHECK (StatusPlana IS NULL OR StatusPlana IN (N'U_PUTU', N'RASFORMIRANA'));
GO

IF OBJECT_ID(N'planiranje.FK_OP_Lokomotive_LokacijaStanica', N'F') IS NULL
    ALTER TABLE planiranje.OP_Lokomotive ADD CONSTRAINT FK_OP_Lokomotive_LokacijaStanica FOREIGN KEY (LokacijaStanicaID) REFERENCES planiranje.OP_Stanice (ID);
GO

/* Provera ------------------------------------------------------------------ */
SELECT N'Lokomotive po planiranju (OP_047)' AS Provera, Aktivna,
       SUM(CASE WHEN UPlaniranju = 1 THEN 1 ELSE 0 END) AS UPlaniranju,
       SUM(CASE WHEN UPlaniranju = 0 THEN 1 ELSE 0 END) AS NePlaniraSe,
       SUM(CASE WHEN StatusPlana IS NOT NULL THEN 1 ELSE 0 END) AS SaStatusom
FROM planiranje.OP_Lokomotive GROUP BY Aktivna ORDER BY Aktivna DESC;
GO

PRINT N'OP_047 završena.';
GO

/* Poništavanje (ručno, po potrebi):

ALTER TABLE planiranje.OP_Lokomotive DROP CONSTRAINT FK_OP_Lokomotive_LokacijaStanica;
ALTER TABLE planiranje.OP_Lokomotive DROP CONSTRAINT CK_OP_Lokomotive_StatusPlana;
ALTER TABLE planiranje.OP_Lokomotive DROP CONSTRAINT DF_OP_Lokomotive_UPlaniranju;
ALTER TABLE planiranje.OP_Lokomotive DROP COLUMN UPlaniranju, StatusPlana, LokacijaStanicaID, LokacijaVreme, LokacijaIzmenio;
*/
