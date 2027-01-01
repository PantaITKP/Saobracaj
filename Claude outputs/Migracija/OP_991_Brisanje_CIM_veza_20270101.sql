/* Brise tragove prebacivanja CIM -> JOBS (dopuna OP_990). @Potvrdi = 0: proba (ROLLBACK). Kopije: planiranje.bkp_991_* */
SET ANSI_NULLS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_PADDING ON; SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON; SET ARITHABORT ON; SET NUMERIC_ROUNDABORT OFF; SET NOCOUNT ON; SET XACT_ABORT ON;
GO
DECLARE @Potvrdi bit; SET @Potvrdi = 0;   -- 0 = proba (ROLLBACK), 1 = brisanje

DECLARE @ter TABLE (ID int PRIMARY KEY);
INSERT @ter SELECT DISTINCT BrojTeretnice FROM dbo.TeretnicaStavke WHERE IDNajave >= 270000;

IF EXISTS (SELECT 1 FROM dbo.TeretnicaStavke WHERE BrojTeretnice IN (SELECT ID FROM @ter) AND ISNULL(IDNajave, 0) < 270000)
   OR EXISTS (SELECT 1 FROM dbo.PopisTeretnica WHERE TeretnicaId IN (SELECT ID FROM @ter))
   OR EXISTS (SELECT 1 FROM dbo.TeretnicaIskljuceniVagoni WHERE IDTeretnice IN (SELECT ID FROM @ter))
BEGIN
    RAISERROR(N'Teretnica ima i druge veze (stavke najave, popis ili iskljucene vagone) - nista nije obrisano.', 16, 1);
    RETURN;
END

IF OBJECT_ID(N'planiranje.bkp_991_Teretnica') IS NULL
BEGIN
    SELECT * INTO planiranje.bkp_991_Teretnica FROM dbo.Teretnica WHERE ID IN (SELECT ID FROM @ter);
    SELECT * INTO planiranje.bkp_991_TeretnicaStavke FROM dbo.TeretnicaStavke WHERE BrojTeretnice IN (SELECT ID FROM @ter);
    SELECT ID, OpJobsID, NajavaID1, NajavaID2, IzmenjenoPosleNajave1, IzmenjenoPosleNajave2 INTO planiranje.bkp_991_tmpJobs
      FROM planiranje.tmpJobs WHERE OpJobsID IS NOT NULL OR NajavaID1 >= 270000 OR NajavaID2 >= 270000;
    SELECT ID, JobID, TeretnicaID INTO planiranje.bkp_991_tmpTeretnica
      FROM planiranje.tmpTeretnica WHERE TeretnicaID IN (SELECT ID FROM @ter);
END

BEGIN TRAN;
UPDATE planiranje.tmpTeretnica SET TeretnicaID = NULL, TeretnicaOtisak = NULL WHERE TeretnicaID IN (SELECT ID FROM @ter);
PRINT N'tmpTeretnica ocisceno: ' + CAST(@@ROWCOUNT AS nvarchar(10));
UPDATE planiranje.tmpJobs SET
    IzmenjenoPosleNajave1 = CASE WHEN NajavaID1 >= 270000 THEN NULL ELSE IzmenjenoPosleNajave1 END,
    IzmenjenoPosleNajave2 = CASE WHEN NajavaID2 >= 270000 THEN NULL ELSE IzmenjenoPosleNajave2 END,
    NajavaID1 = CASE WHEN NajavaID1 >= 270000 THEN NULL ELSE NajavaID1 END,
    NajavaID2 = CASE WHEN NajavaID2 >= 270000 THEN NULL ELSE NajavaID2 END,
    OpJobsID = NULL
  WHERE OpJobsID IS NOT NULL OR NajavaID1 >= 270000 OR NajavaID2 >= 270000;
PRINT N'tmpJobs ocisceno: ' + CAST(@@ROWCOUNT AS nvarchar(10));
DELETE dbo.TeretnicaStavke WHERE BrojTeretnice IN (SELECT ID FROM @ter);
PRINT N'TeretnicaStavke obrisano: ' + CAST(@@ROWCOUNT AS nvarchar(10));
DELETE dbo.Teretnica WHERE ID IN (SELECT ID FROM @ter);
PRINT N'Teretnica obrisano: ' + CAST(@@ROWCOUNT AS nvarchar(10));

IF @Potvrdi = 1 BEGIN COMMIT; PRINT N'COMMIT'; END
ELSE BEGIN ROLLBACK; PRINT N'PROBA - ROLLBACK'; END
GO
