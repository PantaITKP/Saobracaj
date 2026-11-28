/* =====================================================================
   OP_920_tmp_v31.sql
   CimProvera 3.1 (PROMPT_v3.1 tačka 3 i DOPUNA_v3.1_OP_Stanice). Menja SAMO planiranje.tmp*:

   1. Kolona Izvor: nova vrednost 'Provera' (provera ispravki na laptopu, --proveri-folder; redovi se posle izveštaja brišu).
        * varchar(5) → varchar(10); CHECK ('Agent', 'Alat', 'Provera');
        * podrazumevana vrednost: CONTEXT_INFO „Alat“ (0x416C6174) → 'Alat', „Prov“ (0x50726F76) → 'Provera', inače 'Agent'.
   2. Stanice: agent od 3.1 koristi planiranje.OP_Stanice (samo čitanje) umesto dbo.stanice. ID-jevi se razlikuju.
        * planiranje.tmpPrevodStanica: staro (dbo.stanice.ID) → novo (OP_Stanice: IzvorniID, uz COALESCE(DuplikatOd, ID)), sa nazivima.
          Stara stanica bez para ostaje sa NoviID = NULL (ne pogađa se).
        * tmpSinonimi tipova STANICA i GRANICA i redovi Izvor = 'Agent' u tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpJobsDogadjaj,
          tmpJobsPolje i tmpJobsIstorija (kolone stanica) prevode se JEDNOM (oznaka u planiranje.tmpMigracija). Stanica bez para → NULL.
        * Redovi 'Alat' se ne prevode (brišu se – PROMPT_v3.1 tačka 2.3), redovi 'Provera' nastaju tek sa OP_Stanice.
   - dbo.*, planiranje.OP_* se NE menjaju (samo čitanje). SQL Server 2008 R2 (compat 80): bez JSON, STRING_AGG, TRY_CONVERT, IIF.
   - Može da se pokrene više puta. Pokreće se ručno (sysadmin), posle OP_919, na bazi Perftech_Beograd:
       sqlcmd -S 192.168.1.6\SQLEXPRESS2008K -d Perftech_Beograd -f 65001 -i OP_920_tmp_v31.sql
   - Prava naloga svc_cimprovera za čitanje planiranje.OP_Stanice daje OP_921_tmp_Prava_v31.sql (pokreće korisnik).
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;
GO
IF OBJECT_ID(N'planiranje.tmpJobs', N'U') IS NULL OR COL_LENGTH(N'planiranje.tmpJobs', N'Izvor') IS NULL OR OBJECT_ID(N'planiranje.OP_Stanice', N'U') IS NULL
BEGIN
    RAISERROR(N'Prvo pokrenuti OP_910, OP_918 i OP_919 (kolona Izvor); planiranje.OP_Stanice mora da postoji. Ništa nije urađeno.', 16, 1);
    SET NOEXEC ON;
END
GO
/* ---------------------------------------------------------------- 1. Izvor: 'Provera' */
DECLARE @t sysname, @sql nvarchar(max);
DECLARE t CURSOR LOCAL FAST_FORWARD FOR
    SELECT x FROM (SELECT N'tmpJobs' AS x UNION ALL SELECT N'tmpJobsPolje' UNION ALL SELECT N'tmpJobsIstorija' UNION ALL SELECT N'tmpJobsDogadjaj'
                   UNION ALL SELECT N'tmpTeretnica' UNION ALL SELECT N'tmpTeretnicaStavke' UNION ALL SELECT N'tmpDokument') a;
OPEN t;
FETCH NEXT FROM t INTO @t;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_' + @t + N'_Izvor' AND definition NOT LIKE N'%Provera%')
    BEGIN
        SET @sql = N'ALTER TABLE planiranje.' + @t + N' DROP CONSTRAINT CK_' + @t + N'_Izvor;';
        EXEC (@sql);
    END
    IF EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = N'DF_' + @t + N'_Izvor' AND definition NOT LIKE N'%50726F76%')
    BEGIN
        SET @sql = N'ALTER TABLE planiranje.' + @t + N' DROP CONSTRAINT DF_' + @t + N'_Izvor;';
        EXEC (@sql);
    END
    -- indeksi koji sadrže Izvor moraju da se uklone pre promene dužine kolone i vrate posle
    IF COL_LENGTH(N'planiranje.' + @t, N'Izvor') < 10
    BEGIN
        DECLARE @ix TABLE (Ime sysname, Def nvarchar(max));
        DELETE FROM @ix;
        INSERT @ix
        SELECT i.name,
               N'CREATE ' + CASE WHEN i.is_unique = 1 THEN N'UNIQUE ' ELSE N'' END + N'INDEX ' + QUOTENAME(i.name) + N' ON planiranje.' + @t + N' ('
               + STUFF((SELECT N', ' + QUOTENAME(c.name) FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                        WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 0 ORDER BY ic.key_ordinal FOR XML PATH('')), 1, 2, N'') + N')'
               + ISNULL(N' WHERE ' + i.filter_definition, N'') + N';'
        FROM sys.indexes i
        WHERE i.object_id = OBJECT_ID(N'planiranje.' + @t) AND i.is_primary_key = 0
          AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                      WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND c.name = N'Izvor');
        DECLARE @ime sysname, @def nvarchar(max);
        DECLARE x CURSOR LOCAL FAST_FORWARD FOR SELECT Ime FROM @ix;
        OPEN x; FETCH NEXT FROM x INTO @ime;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            SET @sql = N'DROP INDEX ' + QUOTENAME(@ime) + N' ON planiranje.' + @t + N';'; EXEC (@sql);
            FETCH NEXT FROM x INTO @ime;
        END
        CLOSE x; DEALLOCATE x;
        SET @sql = N'ALTER TABLE planiranje.' + @t + N' ALTER COLUMN Izvor varchar(10) NOT NULL;';
        EXEC (@sql);
        DECLARE y CURSOR LOCAL FAST_FORWARD FOR SELECT Def FROM @ix;
        OPEN y; FETCH NEXT FROM y INTO @def;
        WHILE @@FETCH_STATUS = 0 BEGIN EXEC (@def); FETCH NEXT FROM y INTO @def; END
        CLOSE y; DEALLOCATE y;
        PRINT N'planiranje.' + @t + N': Izvor varchar(10)';
    END
    IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = N'DF_' + @t + N'_Izvor')
    BEGIN
        SET @sql = N'ALTER TABLE planiranje.' + @t + N' ADD CONSTRAINT DF_' + @t + N'_Izvor DEFAULT (CASE WHEN SUBSTRING(CONTEXT_INFO(), 1, 4) = 0x416C6174 THEN ''Alat'''
                 + N' WHEN SUBSTRING(CONTEXT_INFO(), 1, 4) = 0x50726F76 THEN ''Provera'' ELSE ''Agent'' END) FOR Izvor;';
        EXEC (@sql);
    END
    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_' + @t + N'_Izvor')
    BEGIN
        SET @sql = N'ALTER TABLE planiranje.' + @t + N' ADD CONSTRAINT CK_' + @t + N'_Izvor CHECK (Izvor IN (''Agent'', ''Alat'', ''Provera''));';
        EXEC (@sql);
    END
    FETCH NEXT FROM t INTO @t;
END
CLOSE t; DEALLOCATE t;
GO
/* ---------------------------------------------------------------- 2. prevod ID-jeva stanica (dbo.stanice → planiranje.OP_Stanice) */
IF OBJECT_ID(N'planiranje.tmpMigracija', N'U') IS NULL
    CREATE TABLE planiranje.tmpMigracija (Naziv varchar(50) NOT NULL CONSTRAINT PK_tmpMigracija PRIMARY KEY, Vreme datetime2(0) NOT NULL CONSTRAINT DF_tmpMigracija_Vreme DEFAULT (SYSDATETIME()), Napomena nvarchar(400) NULL);
IF OBJECT_ID(N'planiranje.tmpPrevodStanica', N'U') IS NULL
    CREATE TABLE planiranje.tmpPrevodStanica
    (
        StariID    int           NOT NULL CONSTRAINT PK_tmpPrevodStanica PRIMARY KEY,   -- dbo.stanice.ID
        StariNaziv nvarchar(200) NULL,
        NoviID     int           NULL,                                                   -- planiranje.OP_Stanice.ID (COALESCE(DuplikatOd, ID)); NULL = bez para
        NoviNaziv  nvarchar(200) NULL,
        Napomena   nvarchar(400) NULL
    );
GO
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpMigracija WHERE Naziv = 'STANICE_OP_PREVOD')
BEGIN
    DELETE FROM planiranje.tmpPrevodStanica;
    INSERT planiranje.tmpPrevodStanica (StariID, StariNaziv, NoviID, NoviNaziv, Napomena)
    SELECT s.ID, RTRIM(s.Opis), COALESCE(o.DuplikatOd, o.ID), g.Naziv,
           CASE WHEN o.ID IS NULL THEN N'bez para u OP_Stanice'
                WHEN o.DuplikatOd IS NOT NULL THEN N'duplikat ' + CAST(o.ID AS nvarchar(10)) + N' „' + o.Naziv + N'“ → glavna stanica'
                ELSE NULL END
    FROM dbo.stanice s
    LEFT JOIN planiranje.OP_Stanice o ON o.IzvorniID = s.ID
    LEFT JOIN planiranje.OP_Stanice g ON g.ID = COALESCE(o.DuplikatOd, o.ID);
    PRINT N'planiranje.tmpPrevodStanica: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' starih stanica.';
END
GO
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpMigracija WHERE Naziv = 'STANICE_OP_PREVOD')
BEGIN
    BEGIN TRAN;
    DECLARE @n TABLE (Tabela nvarchar(60), Redova int);
    -- tmpSinonimi STANICA i GRANICA (zajednički; bez kolone Izvor)
    UPDATE x SET CiljniID = p.NoviID FROM planiranje.tmpSinonimi x JOIN planiranje.tmpPrevodStanica p ON p.StariID = x.CiljniID
    WHERE x.Tip IN ('STANICA', 'GRANICA') AND p.NoviID IS NOT NULL;
    INSERT @n VALUES (N'tmpSinonimi (STANICA, GRANICA)', @@ROWCOUNT);
    -- sinonim bez para se ne pogađa: ostaje zapis u Napomena tabele prevoda, sinonim se briše (agent ga ne bi našao u OP_Stanice)
    DELETE x FROM planiranje.tmpSinonimi x JOIN planiranje.tmpPrevodStanica p ON p.StariID = x.CiljniID WHERE x.Tip IN ('STANICA', 'GRANICA') AND p.NoviID IS NULL;
    INSERT @n VALUES (N'tmpSinonimi bez para (obrisano)', @@ROWCOUNT);
    -- redovi agenta (Izvor = 'Agent'); stanica bez para → NULL
    UPDATE j SET OtpravnaID = (SELECT p.NoviID FROM planiranje.tmpPrevodStanica p WHERE p.StariID = j.OtpravnaID),
                 UputnaID   = (SELECT p.NoviID FROM planiranje.tmpPrevodStanica p WHERE p.StariID = j.UputnaID),
                 Stanica1ID = (SELECT p.NoviID FROM planiranje.tmpPrevodStanica p WHERE p.StariID = j.Stanica1ID),
                 Stanica2ID = (SELECT p.NoviID FROM planiranje.tmpPrevodStanica p WHERE p.StariID = j.Stanica2ID),
                 Stanica3ID = (SELECT p.NoviID FROM planiranje.tmpPrevodStanica p WHERE p.StariID = j.Stanica3ID)
    FROM planiranje.tmpJobs j
    WHERE j.Izvor = 'Agent' AND (j.OtpravnaID IS NOT NULL OR j.UputnaID IS NOT NULL OR j.Stanica1ID IS NOT NULL OR j.Stanica2ID IS NOT NULL OR j.Stanica3ID IS NOT NULL);
    INSERT @n VALUES (N'tmpJobs', @@ROWCOUNT);
    UPDATE t SET StanicaOd = (SELECT p.NoviID FROM planiranje.tmpPrevodStanica p WHERE p.StariID = t.StanicaOd),
                 StanicaDo = (SELECT p.NoviID FROM planiranje.tmpPrevodStanica p WHERE p.StariID = t.StanicaDo),
                 StanicaPopisa = (SELECT p.NoviID FROM planiranje.tmpPrevodStanica p WHERE p.StariID = t.StanicaPopisa)
    FROM planiranje.tmpTeretnica t
    WHERE t.Izvor = 'Agent' AND (t.StanicaOd IS NOT NULL OR t.StanicaDo IS NOT NULL OR t.StanicaPopisa IS NOT NULL);
    INSERT @n VALUES (N'tmpTeretnica', @@ROWCOUNT);
    UPDATE s SET Otpravna = (SELECT p.NoviID FROM planiranje.tmpPrevodStanica p WHERE p.StariID = s.Otpravna),
                 Uputna   = (SELECT p.NoviID FROM planiranje.tmpPrevodStanica p WHERE p.StariID = s.Uputna),
                 Izvozna  = (SELECT p.NoviID FROM planiranje.tmpPrevodStanica p WHERE p.StariID = s.Izvozna),
                 Uvozna   = (SELECT p.NoviID FROM planiranje.tmpPrevodStanica p WHERE p.StariID = s.Uvozna)
    FROM planiranje.tmpTeretnicaStavke s
    WHERE s.Izvor = 'Agent' AND (s.Otpravna IS NOT NULL OR s.Uputna IS NOT NULL OR s.Izvozna IS NOT NULL OR s.Uvozna IS NOT NULL);
    INSERT @n VALUES (N'tmpTeretnicaStavke', @@ROWCOUNT);
    UPDATE e SET MestoID = (SELECT p.NoviID FROM planiranje.tmpPrevodStanica p WHERE p.StariID = e.MestoID)
    FROM planiranje.tmpJobsDogadjaj e WHERE e.Izvor = 'Agent' AND e.MestoID IS NOT NULL;
    INSERT @n VALUES (N'tmpJobsDogadjaj', @@ROWCOUNT);
    -- poreklo i istorija: vrednosti kolona stanica (tekst ID-ja)
    UPDATE f SET Vrednost = (SELECT CAST(p.NoviID AS nvarchar(20)) FROM planiranje.tmpPrevodStanica p WHERE CAST(p.StariID AS nvarchar(20)) = f.Vrednost)
    FROM planiranje.tmpJobsPolje f
    WHERE f.Izvor = 'Agent' AND f.Kolona IN ('OtpravnaID', 'UputnaID', 'Stanica1ID', 'Stanica2ID', 'Stanica3ID') AND f.Vrednost IS NOT NULL;
    INSERT @n VALUES (N'tmpJobsPolje', @@ROWCOUNT);
    UPDATE h SET StaraVrednost = (SELECT CAST(p.NoviID AS nvarchar(20)) FROM planiranje.tmpPrevodStanica p WHERE CAST(p.StariID AS nvarchar(20)) = h.StaraVrednost),
                 NovaVrednost  = (SELECT CAST(p.NoviID AS nvarchar(20)) FROM planiranje.tmpPrevodStanica p WHERE CAST(p.StariID AS nvarchar(20)) = h.NovaVrednost)
    FROM planiranje.tmpJobsIstorija h
    WHERE h.Izvor = 'Agent' AND h.Kolona IN ('OtpravnaID', 'UputnaID', 'Stanica1ID', 'Stanica2ID', 'Stanica3ID');
    INSERT @n VALUES (N'tmpJobsIstorija', @@ROWCOUNT);
    INSERT planiranje.tmpMigracija (Naziv, Napomena) VALUES ('STANICE_OP_PREVOD', N'v3.1: dbo.stanice → planiranje.OP_Stanice (tmpSinonimi i redovi Agent)');
    COMMIT;
    SELECT Tabela, Redova AS [ažurirano redova] FROM @n;
END
ELSE PRINT N'Prevod stanica je već urađen (planiranje.tmpMigracija: STANICE_OP_PREVOD) – preskočeno.';
GO
/* ---------------------------------------------------------------- provera */
SELECT p.StariID, p.StariNaziv, p.NoviID, p.NoviNaziv, p.Napomena
FROM planiranje.tmpPrevodStanica p
WHERE p.StariID IN (SELECT CiljniID FROM planiranje.tmpSinonimi WHERE Tip IN ('STANICA', 'GRANICA')) OR p.NoviID IN (SELECT CiljniID FROM planiranje.tmpSinonimi WHERE Tip IN ('STANICA', 'GRANICA'))
   OR p.NoviID IS NULL OR p.Napomena IS NOT NULL
ORDER BY p.StariID;
SELECT Tip, TekstNormalizovan, CiljniID, o.Naziv FROM planiranje.tmpSinonimi x LEFT JOIN planiranje.OP_Stanice o ON o.ID = x.CiljniID WHERE Tip IN ('STANICA', 'GRANICA') ORDER BY Tip, CiljniID;
GO
SET NOEXEC OFF;
GO
