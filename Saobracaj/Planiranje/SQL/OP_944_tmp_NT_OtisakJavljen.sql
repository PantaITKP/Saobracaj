/* =====================================================================
   OP_944_tmp_NT_OtisakJavljen.sql – NT1 deo 2 (23.12.2026), odluka 6 iz PROMPT_NT1_deo2
   planiranje.tmpNTPosiljka.OtisakJavljen: otisak skupa crvenih redova o kome je INTERNO „Razlika“ poslat.
   Agent šalje „Razlika“ dok je OtisakCrvenih <> OtisakJavljen i upisuje OtisakJavljen tek posle uspešnog slanja –
   poruka izgubljena padom između COMMIT-a i slanja ide sa sledećim upisom pošiljke.
   Postojeće pošiljke (Agent, Arhiva) dobijaju OtisakJavljen = OtisakCrvenih, da se stare razlike iz arhive ne pošalju.
   Samo šema planiranje. Rezervna kopija planiranje.bkp_nt1_tmpNTPosiljka (pre transakcije, jednom).
   Jedna transakcija; @Potvrdi iz #Cfg (Pokreni-OpSql.ps1). Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_944_tmp_NT_OtisakJavljen.sql [-Potvrdi]
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON;
IF OBJECT_ID('tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
DECLARE @Potvrdi bit;
SELECT @Potvrdi = Potvrdi FROM #Cfg;

IF OBJECT_ID(N'planiranje.tmpNTPosiljka', N'U') IS NULL
BEGIN
    RAISERROR(N'planiranje.tmpNTPosiljka ne postoji – prvo OP_940', 16, 1);
    RETURN;
END

-- rezervna kopija (pre transakcije; samo prvi put)
IF OBJECT_ID(N'planiranje.bkp_nt1_tmpNTPosiljka', N'U') IS NULL
    SELECT ID, Kljuc, Izvor, Status, BrojCrvenih, OtisakCrvenih, SYSDATETIME() AS Kopirano
    INTO planiranje.bkp_nt1_tmpNTPosiljka
    FROM planiranje.tmpNTPosiljka;
SELECT COUNT(*) AS RedovaURezervnojKopiji FROM planiranje.bkp_nt1_tmpNTPosiljka;

-- pre
SELECT Izvor, COUNT(*) AS Posiljki, SUM(CASE WHEN OtisakCrvenih IS NOT NULL THEN 1 ELSE 0 END) AS SaCrvenim
FROM planiranje.tmpNTPosiljka GROUP BY Izvor;

BEGIN TRANSACTION;

IF COL_LENGTH(N'planiranje.tmpNTPosiljka', N'OtisakJavljen') IS NULL
    EXEC(N'ALTER TABLE planiranje.tmpNTPosiljka ADD OtisakJavljen varchar(64) NULL');

DECLARE @Upisano int = 0;
EXEC sp_executesql N'UPDATE planiranje.tmpNTPosiljka SET OtisakJavljen = OtisakCrvenih
                     WHERE Izvor IN (''Agent'', ''Arhiva'') AND OtisakCrvenih IS NOT NULL AND OtisakJavljen IS NULL;
                     SET @n = @@ROWCOUNT;', N'@n int OUTPUT', @n = @Upisano OUTPUT;

-- provera: kolona postoji i nijedna pošiljka (Agent, Arhiva) nema neprijavljen skup crvenih redova
DECLARE @Ima int = CASE WHEN COL_LENGTH(N'planiranje.tmpNTPosiljka', N'OtisakJavljen') IS NULL THEN 0 ELSE 1 END;
DECLARE @Razlicitih int = -1;
IF @Ima = 1
    EXEC sp_executesql N'SELECT @r = COUNT(*) FROM planiranje.tmpNTPosiljka
                         WHERE Izvor IN (''Agent'', ''Arhiva'') AND ISNULL(OtisakCrvenih, '''') <> ISNULL(OtisakJavljen, '''') AND OtisakCrvenih IS NOT NULL;',
                       N'@r int OUTPUT', @r = @Razlicitih OUTPUT;
SELECT @Ima AS KolonaOtisakJavljen, @Upisano AS UpisanoOtisakJavljen, @Razlicitih AS NeprijavljenihRazlika;

IF @Ima = 1 AND @Razlicitih = 0 AND @Potvrdi = 1
BEGIN
    COMMIT TRANSACTION;
    SELECT N'UPISANO (COMMIT)' AS Rezultat;
END
ELSE
BEGIN
    ROLLBACK TRANSACTION;
    SELECT CASE WHEN @Ima = 1 AND @Razlicitih = 0 THEN N'PROBA – ROLLBACK (provera prošla)' ELSE N'GREŠKA – ROLLBACK' END AS Rezultat;
END
