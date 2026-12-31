/* =====================================================================
   OP_089_JobsStavkaPonude.sql
   JOBS: stavka ponude iz ERP-a (zahtev 004, 31.12.2026).

   - planiranje.OP_Jobs dobija PonPPonZap int NULL: stavka ponude
     (dbo.PonudbaPostav.PonPPonZap) koju je korisnik izabrao na ekranu JOBS.
   - Bez stranog ključa na dbo; dbo tabele se samo čitaju.
   - Stara veza sa ekranom „Ponude“ (planiranje.OP_PonudaJob) ostaje.

   - U dbo se ništa ne menja. Može da se pokrene više puta.
   - Pokreće se ručno, posle OP_030. Ekran JOBS radi i bez nje (polje prazno).
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO
IF OBJECT_ID(N'planiranje.OP_Jobs', N'U') IS NULL
    RAISERROR(N'Prvo pokrenuti OP_030_Jobs.sql.', 16, 1);
GO

IF COL_LENGTH(N'planiranje.OP_Jobs', N'PonPPonZap') IS NULL
    ALTER TABLE planiranje.OP_Jobs ADD PonPPonZap int NULL;
GO

IF COL_LENGTH(N'planiranje.OP_Jobs', N'PonPPonZap') IS NULL
    RAISERROR(N'Kolona planiranje.OP_Jobs.PonPPonZap nije dodata.', 16, 1);
ELSE
    PRINT N'OP_089: planiranje.OP_Jobs.PonPPonZap postoji.';
GO
