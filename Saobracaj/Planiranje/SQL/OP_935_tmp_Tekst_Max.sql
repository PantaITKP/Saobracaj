-- OP_935 – CimProvera 3.6.0 (B / T1, korisnik 17.12. u 19:15, povod R-L571): tekstovi agenta u šemi planiranje na nvarchar(max).
--   Kada tekst pređe dužinu kolone, ranije se poništavao ceo upis maila (8152). Od 3.6.0 agent skraćuje tekst na stvarnu dužinu kolone
--   (INTERNO „tekst skraćen“) – radi i pre i posle ove skripte; posle nje tekstovi agenta ostaju celi.
--   Na nvarchar(max) idu (sve su NULL kolone, bez indeksa, podrazumevanih vrednosti i zavisnih objekata – provereno 18.12.):
--     tmpJobs.Napomena (2000), tmpTeretnica.Napomena (512), tmpJobsIstorija.Napomena (400) / StaraVrednost (2000) / NovaVrednost (2000),
--     tmpJobsPolje.TekstIzDokumenta (1000) / Kandidati (1000), tmpTeretnicaStavke.OpisNepravilnosti (1024),
--     tmpDokument.KlasaRazlozi (1000, analiza klasifikatora – OP_934), tmpJobsDogadjaj.Recenica (1000).
--   NE menjaju se kolone koje „Prebaci u najavu“ prenosi u dbo: tmpTeretnicaStavke.Primedba (100), tmpJobs.NapomenaKorisnika1/2 (1000),
--   ni ključevi/vrednosti (tmpJobsPolje.Vrednost 400, KljucPosiljke …).
-- Menja SAMO tabele šeme planiranje; podaci se ne menjaju (proširenje tipa). Ništa u dbo. Sme da se pokrene ponovo (kolona koja je već max se preskače).
-- SQL Server 2008 R2 (compat 80). Pokreće korisnik.
--   1. PROBA:   @Potvrdi = 0 → ispis dužina pre, ALTER, ispis posle, ROLLBACK („PROBA – ROLLBACK (provera prošla)“)
--   2. COMMIT:  @Potvrdi = 1 (samo ako je proba prošla)
-- Pokretanje:  sqlcmd -S 192.168.1.6\SQLEXPRESS2008K -d Perftech_Beograd -f 65001 -i OP_935_tmp_Tekst_Max.sql
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Potvrdi bit = 0;   -- 0 = proba (ROLLBACK), 1 = COMMIT

DECLARE @k TABLE (Tabela sysname NOT NULL, Kolona sysname NOT NULL);
INSERT @k VALUES ('tmpJobs', 'Napomena');
INSERT @k VALUES ('tmpTeretnica', 'Napomena');
INSERT @k VALUES ('tmpJobsIstorija', 'Napomena');
INSERT @k VALUES ('tmpJobsIstorija', 'StaraVrednost');
INSERT @k VALUES ('tmpJobsIstorija', 'NovaVrednost');
INSERT @k VALUES ('tmpJobsPolje', 'TekstIzDokumenta');
INSERT @k VALUES ('tmpJobsPolje', 'Kandidati');
INSERT @k VALUES ('tmpTeretnicaStavke', 'OpisNepravilnosti');
INSERT @k VALUES ('tmpDokument', 'KlasaRazlozi');
INSERT @k VALUES ('tmpJobsDogadjaj', 'Recenica');

-- PRE: stvarne dužine (-1 = max)
SELECT 'PRE' AS Faza, c.TABLE_NAME, c.COLUMN_NAME, c.DATA_TYPE, c.CHARACTER_MAXIMUM_LENGTH, c.IS_NULLABLE
FROM INFORMATION_SCHEMA.COLUMNS c JOIN @k k ON k.Tabela = c.TABLE_NAME AND k.Kolona = c.COLUMN_NAME
WHERE c.TABLE_SCHEMA = 'planiranje' ORDER BY c.TABLE_NAME, c.COLUMN_NAME;

-- Ne smeju da postoje indeksi ni zavisni objekti nad kolonama (inače ALTER pada – skripta staje pre izmene).
IF EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
           JOIN sys.tables t ON t.object_id = ic.object_id JOIN @k k ON k.Tabela = t.name AND k.Kolona = c.name WHERE SCHEMA_NAME(t.schema_id) = 'planiranje')
BEGIN RAISERROR('OP_935: nad kolonom postoji indeks – skripta se ne izvršava.', 16, 1); RETURN; END;

BEGIN TRANSACTION;

DECLARE @t sysname, @c sysname, @n varchar(8), @sql nvarchar(max), @broj int = 0;   -- v3.7.0 (A10, R-L618): varchar(3) je skracivao 'NULL' na 'NUL' (Msg 515)
DECLARE k CURSOR LOCAL FAST_FORWARD FOR
    SELECT c.TABLE_NAME, c.COLUMN_NAME, CASE c.IS_NULLABLE WHEN 'YES' THEN 'NULL' ELSE 'NOT' END
    FROM INFORMATION_SCHEMA.COLUMNS c JOIN @k k ON k.Tabela = c.TABLE_NAME AND k.Kolona = c.COLUMN_NAME
    WHERE c.TABLE_SCHEMA = 'planiranje' AND c.CHARACTER_MAXIMUM_LENGTH <> -1;
OPEN k;
FETCH NEXT FROM k INTO @t, @c, @n;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'ALTER TABLE planiranje.' + QUOTENAME(@t) + N' ALTER COLUMN ' + QUOTENAME(@c) + N' nvarchar(max) ' + CASE @n WHEN 'NULL' THEN N'NULL' ELSE N'NOT NULL' END + N';';
    EXEC sp_executesql @sql;
    SET @broj = @broj + 1;
    FETCH NEXT FROM k INTO @t, @c, @n;
END;
CLOSE k; DEALLOCATE k;

-- POSLE + provera: sve kolone iz liste su nvarchar(max), nullability ista
SELECT 'POSLE' AS Faza, c.TABLE_NAME, c.COLUMN_NAME, c.DATA_TYPE, c.CHARACTER_MAXIMUM_LENGTH, c.IS_NULLABLE
FROM INFORMATION_SCHEMA.COLUMNS c JOIN @k k ON k.Tabela = c.TABLE_NAME AND k.Kolona = c.COLUMN_NAME
WHERE c.TABLE_SCHEMA = 'planiranje' ORDER BY c.TABLE_NAME, c.COLUMN_NAME;

DECLARE @lose int = (SELECT COUNT(*) FROM @k k LEFT JOIN INFORMATION_SCHEMA.COLUMNS c ON c.TABLE_SCHEMA = 'planiranje' AND c.TABLE_NAME = k.Tabela AND c.COLUMN_NAME = k.Kolona
                     WHERE c.COLUMN_NAME IS NULL OR c.CHARACTER_MAXIMUM_LENGTH <> -1 OR c.DATA_TYPE <> 'nvarchar');
-- kolone koje se prenose u dbo ostaju iste
DECLARE @dbo int = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = 'planiranje'
                    AND ((TABLE_NAME = 'tmpTeretnicaStavke' AND COLUMN_NAME = 'Primedba' AND CHARACTER_MAXIMUM_LENGTH = 100)
                      OR (TABLE_NAME = 'tmpJobs' AND COLUMN_NAME IN ('NapomenaKorisnika1', 'NapomenaKorisnika2') AND CHARACTER_MAXIMUM_LENGTH = 1000)));

IF @lose = 0 AND @dbo = 3
BEGIN
    IF @Potvrdi = 1 BEGIN COMMIT TRANSACTION; SELECT 'COMMIT – izmenjeno kolona: ' + CAST(@broj AS varchar(10)) AS Ishod; END
    ELSE BEGIN ROLLBACK TRANSACTION; SELECT 'PROBA – ROLLBACK (provera prošla), kolona za izmenu: ' + CAST(@broj AS varchar(10)) AS Ishod; END
END
ELSE
BEGIN
    ROLLBACK TRANSACTION;
    SELECT 'GREŠKA – ROLLBACK (provera nije prošla: kolona nije max ' + CAST(@lose AS varchar(10)) + ', dbo kolone ' + CAST(@dbo AS varchar(10)) + '/3)' AS Ishod;
END;
