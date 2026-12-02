/* OP_046_JobsDokumenta.sql: dokumentacija JOBS-a, kao dokumenta najave (dbo.NajavaDokumenta) (zahtev korisnika 01.12.2026).
   Idempotentna, nivo kompatibilnosti 80.
   - planiranje.OP_JobsDokument: jedan red po fajlu. Fajl se kopira u \\192.168.1.6\Saobracaj\JOBS\<posao>\<vrsta>
     (vrste kao na najavi: TovarniList, CIM, CIT23, Racuni, PrijemnaTeretnica, Ostalo).
   - Brisanje reda ne briše fajl (kao na najavi). Brisanje JOBS-a briše njegove redove (ON DELETE CASCADE), a fajlovi ostaju.
   - Dokumenta izvorne najave (prenet JOBS) čitaju se iz dbo.NajavaDokumenta i ne menjaju se.
   Pokreće se posle OP_030 (JOBS). */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
GO

IF OBJECT_ID(N'planiranje.OP_JobsDokument', N'U') IS NULL
    CREATE TABLE planiranje.OP_JobsDokument
    (
        ID          int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_JobsDokument PRIMARY KEY,
        JobID       int NOT NULL CONSTRAINT FK_OP_JobsDokument_Job REFERENCES planiranje.OP_Jobs (ID) ON DELETE CASCADE,
        Vrsta       nvarchar(30) NOT NULL,
        NazivFajla  nvarchar(260) NOT NULL,
        Putanja     nvarchar(500) NOT NULL,
        Napomena    nvarchar(200) NULL,
        Dodao       nvarchar(50) NOT NULL,
        Dodato      datetime2(0) NOT NULL CONSTRAINT DF_OP_JobsDokument_Dodato DEFAULT (SYSDATETIME())
    );
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OP_JobsDokument_Job' AND object_id = OBJECT_ID(N'planiranje.OP_JobsDokument'))
    CREATE INDEX IX_OP_JobsDokument_Job ON planiranje.OP_JobsDokument (JobID);
GO

/* Provera ------------------------------------------------------------------ */
SELECT N'Dokumentacija JOBS (OP_046)' AS Provera, COUNT(*) AS Dokumenata, COUNT(DISTINCT JobID) AS Poslova FROM planiranje.OP_JobsDokument;
GO

PRINT N'OP_046 završena.';
GO

/* Poništavanje (ručno, po potrebi; fajlovi na disku ostaju):

DROP TABLE planiranje.OP_JobsDokument;
*/
