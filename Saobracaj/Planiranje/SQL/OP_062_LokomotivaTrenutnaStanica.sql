/* OP_062_LokomotivaTrenutnaStanica.sql: trenutna stanica lokomotive bez GPS-a (zahtev korisnika 10.12.2026, pravilo 8.19). Idempotentna.
   - OP_Lokomotive.TrenutnaStanicaID (NULL, FK OP_Stanice): stanica gde je lokomotiva sada, kad se GPS pozicija ne može pročitati.
     Unosi se na šifarniku lokomotiva ili u prozoru pre planiranja (JOBS, „Test: izbor najava“), koji nudi sve aktivne
     lokomotive u planiranju bez GPS pozicije. Ponuda lokomotiva je koristi posle GPS-a, a pre matične stanice.
   - TrenutnaVreme i TrenutnaIzmenio: kad je i ko upisao stanicu.
   - Program radi i dok skripta nije puštena: trenutna stanica se ne prikazuje, a čuvanje javlja da treba pustiti ovu skriptu.
   Pokreće se posle OP_001 (OP_Lokomotive, OP_Stanice). Poništavanje je na dnu (u komentaru). */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
GO

IF COL_LENGTH(N'planiranje.OP_Lokomotive', N'TrenutnaStanicaID') IS NULL
    ALTER TABLE planiranje.OP_Lokomotive ADD TrenutnaStanicaID int NULL;
GO

IF COL_LENGTH(N'planiranje.OP_Lokomotive', N'TrenutnaVreme') IS NULL
    ALTER TABLE planiranje.OP_Lokomotive ADD TrenutnaVreme datetime2(0) NULL;
GO

IF COL_LENGTH(N'planiranje.OP_Lokomotive', N'TrenutnaIzmenio') IS NULL
    ALTER TABLE planiranje.OP_Lokomotive ADD TrenutnaIzmenio nvarchar(128) NULL;
GO

IF OBJECT_ID(N'planiranje.FK_OP_Lokomotive_TrenutnaStanica', N'F') IS NULL
    ALTER TABLE planiranje.OP_Lokomotive ADD CONSTRAINT FK_OP_Lokomotive_TrenutnaStanica FOREIGN KEY (TrenutnaStanicaID) REFERENCES planiranje.OP_Stanice(ID);
GO

-- Provera
SELECT COL_LENGTH(N'planiranje.OP_Lokomotive', N'TrenutnaStanicaID') AS TrenutnaStanicaID,
       COL_LENGTH(N'planiranje.OP_Lokomotive', N'TrenutnaVreme') AS TrenutnaVreme,
       COL_LENGTH(N'planiranje.OP_Lokomotive', N'TrenutnaIzmenio') AS TrenutnaIzmenio,
       OBJECT_ID(N'planiranje.FK_OP_Lokomotive_TrenutnaStanica', N'F') AS FK;
GO

/* Poništavanje (ručno):
ALTER TABLE planiranje.OP_Lokomotive DROP CONSTRAINT FK_OP_Lokomotive_TrenutnaStanica;
ALTER TABLE planiranje.OP_Lokomotive DROP COLUMN TrenutnaStanicaID, TrenutnaVreme, TrenutnaIzmenio;
*/
