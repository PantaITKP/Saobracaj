/* =====================================================================
   OP_945_tmp_Sds.sql – CimProvera 3.8.4 (28.12.2026): bezbednosni listovi (SDS) RID vozova
   Jedna NOVA tabela u šemi planiranje; postojeće tabele se ne menjaju. Ništa u dbo.
     planiranje.tmpSds, Vrsta = 'ROBA' – RID roba voza (posao + pravac, UN + NHM); DokumentID = SDS koji je pokriva, NULL = nedostaje
     planiranje.tmpSds, Vrsta = 'SDS'  – primljen bezbednosni list (proizvod, dobavljač, UN, klasa, grupa pakovanja, revizija, verzija, jezik)
   Veze JobID → tmpJobs.ID i DokumentID → tmpDokument.ID su BEZ FK (kao tmpDokument.JobID; brisanje probnih redova – R-L497).
   Prava: svc_cimprovera dobija SELECT/INSERT/UPDATE/DELETE samo na ovoj tabeli, ako korisnik baze postoji.
   Program radi i pre ove skripte (samo ne upisuje i ne prikazuje SDS).
   Pokretanje (laptop, Konekcija.dpapi):
     powershell -ExecutionPolicy Bypass -File Saobracaj\Planiranje\SQL\Pokreni-OpSql.ps1 -Fajl Saobracaj\Planiranje\SQL\OP_945_tmp_Sds.sql           (proba, ROLLBACK)
     powershell -ExecutionPolicy Bypass -File Saobracaj\Planiranje\SQL\Pokreni-OpSql.ps1 -Fajl Saobracaj\Planiranje\SQL\OP_945_tmp_Sds.sql -Potvrdi  (COMMIT)
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON;
IF OBJECT_ID('tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
DECLARE @Potvrdi bit;
SELECT @Potvrdi = Potvrdi FROM #Cfg;

BEGIN TRANSACTION;

IF OBJECT_ID(N'planiranje.tmpSds', N'U') IS NULL
EXEC(N'CREATE TABLE planiranje.tmpSds
(
    ID              int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpSds PRIMARY KEY,
    Vrsta           varchar(4)     NOT NULL,          -- ROBA | SDS
    JobID           int            NOT NULL,          -- planiranje.tmpJobs.ID (bez FK)
    Grupa           tinyint        NOT NULL,          -- 1 = dolazak, 2 = odlazak
    DokumentID      int            NULL,              -- planiranje.tmpDokument.ID; ROBA: NULL = SDS nedostaje
    ImeFajla        nvarchar(400)  NULL,
    Proizvod        nvarchar(200)  NULL,              -- ROBA: naziv iz r21; SDS: odeljak 1
    Dobavljac       nvarchar(200)  NULL,
    UN              varchar(4)     NULL,
    NHM             varchar(8)     NULL,
    BrojKola        int            NULL,
    Klasa           varchar(20)    NULL,
    GrupaPakovanja  varchar(10)    NULL,
    DatumRevizije   datetime       NULL,
    Verzija         nvarchar(30)   NULL,
    Jezik           varchar(10)    NULL,
    Pouzdanost      decimal(5,3)   NULL,
    Napomena        nvarchar(400)  NULL,              -- zašto se ne traži od pošiljaoca / kada je traženo
    Izvor           varchar(20)    NOT NULL CONSTRAINT DF_tmpSds_Izvor DEFAULT (''Agent''),
    Kreirano        datetime       NOT NULL CONSTRAINT DF_tmpSds_Kreirano DEFAULT (GETDATE()),
    CONSTRAINT CK_tmpSds_Vrsta CHECK (Vrsta IN (''ROBA'',''SDS'')),
    CONSTRAINT CK_tmpSds_Grupa CHECK (Grupa IN (1, 2))
)');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.tmpSds') AND name = N'IX_tmpSds_Job')
    EXEC(N'CREATE INDEX IX_tmpSds_Job ON planiranje.tmpSds (JobID, Grupa)');

IF DATABASE_PRINCIPAL_ID(N'svc_cimprovera') IS NOT NULL
BEGIN
    EXEC(N'GRANT SELECT, INSERT, UPDATE, DELETE ON planiranje.tmpSds TO [svc_cimprovera]');
    PRINT N'Prava svc_cimprovera: tmpSds (SELECT, INSERT, UPDATE, DELETE).';
END
ELSE PRINT N'Korisnik baze svc_cimprovera ne postoji – prava nisu data.';

DECLARE @Tabela int, @Prava int;
SELECT @Tabela = CASE WHEN OBJECT_ID(N'planiranje.tmpSds', N'U') IS NULL THEN 0 ELSE 1 END;
SELECT @Prava = COUNT(*) FROM sys.database_permissions p
WHERE p.grantee_principal_id = DATABASE_PRINCIPAL_ID(N'svc_cimprovera') AND p.major_id = OBJECT_ID(N'planiranje.tmpSds')
  AND p.permission_name IN ('SELECT', 'INSERT', 'UPDATE', 'DELETE');
SELECT @Tabela AS Tabela, @Prava AS Prava;

IF @Tabela <> 1 OR (DATABASE_PRINCIPAL_ID(N'svc_cimprovera') IS NOT NULL AND @Prava <> 4)
BEGIN
    ROLLBACK TRANSACTION;
    PRINT N'PROVERA PALA – ROLLBACK.';
END
ELSE IF @Potvrdi = 1
BEGIN
    COMMIT TRANSACTION;
    PRINT N'UPISANO (COMMIT).';
END
ELSE
BEGIN
    ROLLBACK TRANSACTION;
    PRINT N'PROBA – ROLLBACK (provera prošla).';
END
