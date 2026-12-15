-- OP_925_PRAZNO_KANDIDAT.sql – CimProvera 3.3.13 (PROMPT_v3.3.13 tačka C6, odluka korisnika 14.12. O6 = A). POKREĆE KORISNIK (DDL) u SSMS-u.
--  Dodaje razlog istorije PRAZNO_KANDIDAT u CK_tmpJobsIstorija_Razlog: agent beleži polje partnera/stanice koje je ostavio prazno, sa do 3 kandidata i izvorom.
--  Agent radi i pre i posle ove skripte: pre – isti tekst ide sa razlogom IZRACUNATO; posle – PRAZNO_KANDIDAT. Nalog servera ne vidi definiciju CHECK-a,
--  zato skripta upisuje jedan red istorije (JobID NULL, Razlog PRAZNO_KANDIDAT) – po njemu agent zna da je razlog dozvoljen.
--  Redosled: 1) @Potvrdi = 0 (proba, ROLLBACK) – izlaz „PROBA – ROLLBACK (provera prošla)“; 2) @Potvrdi = 1 (COMMIT).
SET NOCOUNT ON; SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;
GO
DECLARE @Potvrdi bit = 0;   -- 0 = proba (ROLLBACK), 1 = COMMIT

SELECT 'PRE' AS Stanje, name, definition FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog';

BEGIN TRANSACTION;

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog' AND definition NOT LIKE N'%PRAZNO_KANDIDAT%')
    ALTER TABLE planiranje.tmpJobsIstorija DROP CONSTRAINT CK_tmpJobsIstorija_Razlog;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog')
    EXEC (N'ALTER TABLE planiranje.tmpJobsIstorija WITH CHECK ADD CONSTRAINT CK_tmpJobsIstorija_Razlog
        CHECK (Razlog IN (''NOVI_POSAO'',''NOVA_VERZIJA_CIM'',''SPISAK_KOLA'',''CIT7'',''POVRATAK_PRAZNIH'',''PONOVLJEN_MAIL'',''DOGADJAJ'',''CIT18'',''CIT18_BEZ_ORIGINALA'',
                          ''PAR_GRUPA'',''RUCNO'',''IZRACUNATO'',''PREBACENO_U_NAJAVU'',''PRAZNO_KANDIDAT''))');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsIstorija WHERE Razlog = 'PRAZNO_KANDIDAT')
    INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena)
    VALUES (NULL, NULL, NULL, NULL, NULL, 'PRAZNO_KANDIDAT', N'OP_925_PRAZNO_KANDIDAT: razlog dozvoljen (oznaka za agenta 3.3.13 – ne brisati)');

SELECT 'POSLE' AS Stanje, name, definition FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog';

DECLARE @Greske TABLE (Opis nvarchar(200));
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog' AND definition LIKE N'%PRAZNO_KANDIDAT%' AND definition LIKE N'%PREBACENO_U_NAJAVU%' AND definition LIKE N'%NOVI_POSAO%')
    INSERT @Greske VALUES (N'CHECK nema sve razloge');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsIstorija WHERE Razlog = 'PRAZNO_KANDIDAT') INSERT @Greske VALUES (N'nema oznake PRAZNO_KANDIDAT');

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
