/* =====================================================================
   OP_942_CarinskeIspostave.sql – NT1 (22.12.2026), odeljak H
   Stalan šifarnik carinskih ispostava planiranje.OP_CarinskeIspostave (nije tmp – koristiće se na više mesta;
   korisnik 22.12. u 22:47). Naziv kao planiranje.OP_Stanice. Bez kolona vezanih samo za NT.
   dbo.Carinarnice (forma Uvoz: samo ID i Naziv, bez šifre) se ne menja i ne vezuje.
   - Sifra: 2 slova zemlje + 6 znakova (RS: 6 cifara), jedinstvena.
   - Stanje: NOVO (dodao agent, čeka potvrdu) | POTVRDJENO | ODBACENO.
   - Početni podaci: „NT pravila“, odeljak 11 – 15 POTVRDJENO, 5 NOVO (RS013021, RS015075, RS015288, RS022292, RS046060).
     Postojeći red se ne menja (ponovno pokretanje ne prepisuje potvrđene ni ručno menjane redove).
   - Prava: svc_cimprovera SELECT, INSERT, UPDATE (bez DELETE), ako korisnik baze postoji.
   SQL Server 2008 R2 (compat 80). Jedna transakcija; @Potvrdi iz #Cfg (Pokreni-OpSql.ps1).
   Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_942_CarinskeIspostave.sql [-Potvrdi]
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON;   -- compat 80: filtrirani indeksi (DDL kroz EXEC posle ovog reda)
IF OBJECT_ID('tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
DECLARE @Potvrdi bit;
SELECT @Potvrdi = Potvrdi FROM #Cfg;

BEGIN TRANSACTION;

IF OBJECT_ID(N'planiranje.OP_CarinskeIspostave', N'U') IS NULL
EXEC(N'CREATE TABLE planiranje.OP_CarinskeIspostave
(
    ID              int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_CarinskeIspostave PRIMARY KEY,
    Sifra           varchar(8)     NOT NULL,
    Zemlja          char(2)        NOT NULL,
    Naziv           nvarchar(200)  NULL,
    NazivPredlog    nvarchar(200)  NULL,          -- drugačiji naziv pročitan sa dokumenta (potvrđen naziv se ne prepisuje)
    Stanje          varchar(12)    NOT NULL CONSTRAINT DF_OP_CarinskeIspostave_Stanje DEFAULT (''NOVO''),
    Izvor           nvarchar(100)  NULL,          -- odakle je red došao (NT pravila, NT 17 05, EX 17 01, mail …)
    PrviDokumentID  int            NULL,          -- planiranje.tmpDokument.ID (bez FK)
    PrviPut         datetime2(0)   NOT NULL CONSTRAINT DF_OP_CarinskeIspostave_PrviPut DEFAULT (SYSDATETIME()),
    PoslednjiPut    datetime2(0)   NOT NULL CONSTRAINT DF_OP_CarinskeIspostave_PoslednjiPut DEFAULT (SYSDATETIME()),
    RucnoIzmenjeno  bit            NOT NULL CONSTRAINT DF_OP_CarinskeIspostave_Rucno DEFAULT (0),
    Potvrdio        nvarchar(100)  NULL,
    Potvrdjeno      datetime2(0)   NULL,
    Napomena        nvarchar(500)  NULL,
    CONSTRAINT CK_OP_CarinskeIspostave_Stanje CHECK (Stanje IN (''NOVO'',''POTVRDJENO'',''ODBACENO'')),
    CONSTRAINT CK_OP_CarinskeIspostave_Sifra CHECK (LEN(Sifra) = 8)
)');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.OP_CarinskeIspostave') AND name = N'UX_OP_CarinskeIspostave_Sifra')
    EXEC(N'CREATE UNIQUE INDEX UX_OP_CarinskeIspostave_Sifra ON planiranje.OP_CarinskeIspostave (Sifra)');

IF OBJECT_ID('tempdb..#Pocetne') IS NOT NULL DROP TABLE #Pocetne;
CREATE TABLE #Pocetne (Sifra varchar(8) COLLATE DATABASE_DEFAULT, Naziv nvarchar(200) COLLATE DATABASE_DEFAULT, Stanje varchar(12) COLLATE DATABASE_DEFAULT);
INSERT #Pocetne VALUES ('RS011029', N'Luka Beograd', 'POTVRDJENO');
INSERT #Pocetne VALUES ('RS011096', N'Ranžirna železnička stanica Makiš – Beograd', 'POTVRDJENO');
INSERT #Pocetne VALUES ('RS011118', N'Železnička stanica – Beograd', 'POTVRDJENO');
INSERT #Pocetne VALUES ('RS011134', N'Skladišta (Beograd)', 'POTVRDJENO');
INSERT #Pocetne VALUES ('RS011568', N'Terminal Beograd', 'POTVRDJENO');
INSERT #Pocetne VALUES ('RS012041', N'Prahovo', 'POTVRDJENO');
INSERT #Pocetne VALUES ('RS015121', N'Vranje', 'POTVRDJENO');
INSERT #Pocetne VALUES ('RS017043', N'Železnička stanica Kragujevac (referat)', 'POTVRDJENO');
INSERT #Pocetne VALUES ('RS021016', N'Luka i skladišta Novi Sad', 'POTVRDJENO');
INSERT #Pocetne VALUES ('RS021083', N'Železnička stanica Šid', 'POTVRDJENO');
INSERT #Pocetne VALUES ('RS023035', N'Železnička stanica Vršac', 'POTVRDJENO');
INSERT #Pocetne VALUES ('RS025046', N'Železnička stanica Subotica', 'POTVRDJENO');
INSERT #Pocetne VALUES ('RS025054', N'Terminal – Kelebija', 'POTVRDJENO');
INSERT #Pocetne VALUES ('RS042153', N'Mali Zvornik', 'POTVRDJENO');
INSERT #Pocetne VALUES ('RS046035', N'Požega (referat)', 'POTVRDJENO');
INSERT #Pocetne VALUES ('RS013021', N'Dimitrovgrad', 'NOVO');
INSERT #Pocetne VALUES ('RS015075', N'Niš', 'NOVO');
INSERT #Pocetne VALUES ('RS015288', N'Ristovac', 'NOVO');
INSERT #Pocetne VALUES ('RS022292', N'Bogojevo', 'NOVO');
INSERT #Pocetne VALUES ('RS046060', N'Prijepolje – Kolovrat', 'NOVO');

-- dinamički SQL: tabela možda nastaje u ovoj istoj seriji
EXEC(N'
INSERT planiranje.OP_CarinskeIspostave (Sifra, Zemlja, Naziv, Stanje, Izvor, Potvrdio, Potvrdjeno)
SELECT p.Sifra, LEFT(p.Sifra, 2), p.Naziv, p.Stanje, N''NT pravila v0.2, odeljak 11'',
       CASE WHEN p.Stanje = ''POTVRDJENO'' THEN N''NT pravila (početni podaci)'' END,
       CASE WHEN p.Stanje = ''POTVRDJENO'' THEN SYSDATETIME() END
FROM #Pocetne p
WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_CarinskeIspostave x WHERE x.Sifra = p.Sifra);
PRINT N''Novih ispostava: '' + CAST(@@ROWCOUNT AS nvarchar(10));');

IF DATABASE_PRINCIPAL_ID(N'svc_cimprovera') IS NOT NULL
BEGIN
    EXEC(N'GRANT SELECT, INSERT, UPDATE ON planiranje.OP_CarinskeIspostave TO [svc_cimprovera]');
    PRINT N'Prava svc_cimprovera: OP_CarinskeIspostave (SELECT, INSERT, UPDATE; bez DELETE).';
END
ELSE PRINT N'Korisnik baze svc_cimprovera ne postoji – prava nisu data.';

-- Provera: svih 20 početnih šifara postoji, nijedna dupla, agent nema DELETE
DECLARE @Ima int, @Dupli int, @Brisanje int;
EXEC sp_executesql N'SELECT @a = COUNT(*) FROM planiranje.OP_CarinskeIspostave x JOIN #Pocetne p ON p.Sifra = x.Sifra;
                     SELECT @b = COUNT(*) FROM (SELECT Sifra FROM planiranje.OP_CarinskeIspostave GROUP BY Sifra HAVING COUNT(*) > 1) d;',
     N'@a int OUTPUT, @b int OUTPUT', @a = @Ima OUTPUT, @b = @Dupli OUTPUT;
SELECT @Brisanje = COUNT(*) FROM sys.database_permissions p
WHERE p.grantee_principal_id = DATABASE_PRINCIPAL_ID(N'svc_cimprovera') AND p.permission_name = 'DELETE'
  AND p.major_id = OBJECT_ID(N'planiranje.OP_CarinskeIspostave');
EXEC(N'SELECT Stanje, COUNT(*) AS Broj FROM planiranje.OP_CarinskeIspostave GROUP BY Stanje ORDER BY Stanje');
SELECT @Ima AS PocetnihUTabeli, @Dupli AS Duplih, @Brisanje AS PravoBrisanja;

IF @Ima <> 20 OR @Dupli <> 0 OR @Brisanje <> 0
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
