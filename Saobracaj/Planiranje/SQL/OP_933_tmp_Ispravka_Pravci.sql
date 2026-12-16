-- OP_933_tmp_Ispravka_Pravci.sql – CimProvera 3.4.0 (PROMPT_v3.4.0, P4 / registar R-L499+). POKREĆE KORISNIK (DDL) u SSMS-u. Ništa u dbo.
--  1) Razlog istorije ISPRAVKA u CK_tmpJobsIstorija_Razlog – SQL ispravke podataka (Ispravka_poslova_*.sql) do sada pišu IZRACUNATO uz Izmenio 'Ispravka 3.x';
--     posle ove skripte mogu da pišu ISPRAVKA (agent i skripte rade i pre i posle: razlog se proverava po redu-oznaci, kao PRAZNO_KANDIDAT u OP_925).
--  2) Predlog P4 (forma po pravcima): planiranje.tmpJobs.PreuzimaOdID2 i PredajeOperateruID1 (int NULL, Partnerji.PaSifra) – pravac 1 = dolazak, pravac 2 = odlazak.
--     Danas posao ima jedno PreuzimaOdID (od koga KP preuzima na ulazu) i jedno PredajeOperateruID (kome predaje na izlazu); kod spojenog posla
--     (tranzit / dolazak + odlazak) svaka grupa ima svoj par. Agent ih još ne puni (kolone NULL); forma ih prikazuje tek u sledećoj verziji.
--  Postojeći podaci se ne diraju; skripta sme da se pokrene ponovo.
--  Redosled: 1) @Potvrdi = 0 (proba, ROLLBACK) – izlaz „PROBA – ROLLBACK (provera prošla)“; 2) @Potvrdi = 1 (COMMIT).
SET NOCOUNT ON; SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;
GO
DECLARE @Potvrdi bit = 0;   -- 0 = proba (ROLLBACK), 1 = COMMIT

SELECT 'PRE' AS Stanje, name, definition FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog';

BEGIN TRANSACTION;

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog' AND definition NOT LIKE N'%ISPRAVKA%')
    ALTER TABLE planiranje.tmpJobsIstorija DROP CONSTRAINT CK_tmpJobsIstorija_Razlog;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog')
    EXEC (N'ALTER TABLE planiranje.tmpJobsIstorija WITH CHECK ADD CONSTRAINT CK_tmpJobsIstorija_Razlog
        CHECK (Razlog IN (''NOVI_POSAO'',''NOVA_VERZIJA_CIM'',''SPISAK_KOLA'',''CIT7'',''POVRATAK_PRAZNIH'',''PONOVLJEN_MAIL'',''DOGADJAJ'',''CIT18'',''CIT18_BEZ_ORIGINALA'',
                          ''PAR_GRUPA'',''RUCNO'',''IZRACUNATO'',''PREBACENO_U_NAJAVU'',''PRAZNO_KANDIDAT'',''ISPRAVKA''))');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsIstorija WHERE Razlog = 'ISPRAVKA')
    INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Izvor)
    VALUES (NULL, NULL, NULL, NULL, NULL, 'ISPRAVKA', N'OP_933: razlog dozvoljen (oznaka za agenta i skripte 3.4.0 – ne brisati)', 'Agent');

IF COL_LENGTH('planiranje.tmpJobs', 'PreuzimaOdID2') IS NULL ALTER TABLE planiranje.tmpJobs ADD PreuzimaOdID2 int NULL;
IF COL_LENGTH('planiranje.tmpJobs', 'PredajeOperateruID1') IS NULL ALTER TABLE planiranje.tmpJobs ADD PredajeOperateruID1 int NULL;

SELECT 'POSLE' AS Stanje, name, definition FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog';

DECLARE @Greske TABLE (Opis nvarchar(200));
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog' AND definition LIKE N'%ISPRAVKA%' AND definition LIKE N'%PRAZNO_KANDIDAT%' AND definition LIKE N'%NOVI_POSAO%')
    INSERT @Greske VALUES (N'CHECK nema sve razloge');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsIstorija WHERE Razlog = 'ISPRAVKA') INSERT @Greske VALUES (N'nema oznake ISPRAVKA');
IF COL_LENGTH('planiranje.tmpJobs', 'PreuzimaOdID2') IS NULL OR COL_LENGTH('planiranje.tmpJobs', 'PredajeOperateruID1') IS NULL INSERT @Greske VALUES (N'nema kolona pravca');

IF EXISTS (SELECT 1 FROM @Greske)
BEGIN
    SELECT 'PROVERA PALA' AS Rezultat, Opis FROM @Greske;
    ROLLBACK TRANSACTION;
    PRINT 'ROLLBACK (provera pala)';
END
ELSE IF @Potvrdi = 1
BEGIN
    COMMIT TRANSACTION;
    PRINT 'COMMIT';
END
ELSE
BEGIN
    ROLLBACK TRANSACTION;
    PRINT 'PROBA – ROLLBACK (provera prošla)';
END
