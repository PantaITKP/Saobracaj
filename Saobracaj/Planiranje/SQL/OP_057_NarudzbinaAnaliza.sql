/* =====================================================================
   OP_057_NarudzbinaAnaliza.sql
   Analiza Larga za prenos stavki ponude u zadnju porudžbinu platioca
   (docs/ZADATAK_PONUDA_U_NARUDZBINU.md, odeljak 4.2, 07.12.2026).

   - SAMO ČITANJE: ništa se ne menja ni u dbo ni u planiranje.
   - Pokreće se na radnoj bazi (Perftech_Beograd); izlaz (svih 6 delova) se šalje
     uz izveštaj, jer se po njemu završava kod (identity, okidači, semafor Larga).
   ===================================================================== */
SET NOCOUNT ON;
SET ARITHABORT ON;
GO

/* 1. Identity ključevi ---------------------------------------------------- */
SELECT N'1. Identity' AS Deo, x.Tabela, x.Kolona,
       COLUMNPROPERTY(OBJECT_ID(N'dbo.' + x.Tabela), x.Kolona, 'IsIdentity') AS IsIdentity,
       CASE WHEN OBJECT_ID(N'dbo.' + x.Tabela) IS NULL THEN N'tabela ne postoji' ELSE N'' END AS Napomena
FROM (SELECT N'NarociloPostav' AS Tabela, N'NaPNarZap' AS Kolona
      UNION ALL SELECT N'Narocilo', N'NaStNar'
      UNION ALL SELECT N'Povezave', N'PovStZapisa'
      UNION ALL SELECT N'PonudbaPostav', N'PonPPonZap') x;
GO

/* 2. Kolone -------------------------------------------------------------- */
SELECT N'2. Kolone' AS Deo, t.name AS Tabela, c.column_id AS RB, c.name AS Kolona, ty.name AS Tip,
       CASE WHEN ty.name IN (N'nvarchar', N'nchar') AND c.max_length > 0 THEN c.max_length / 2 ELSE c.max_length END AS Duzina,
       c.precision AS Prec, c.scale AS Skala, c.is_nullable AS MozeNull, c.is_identity AS Ident, c.is_computed AS Racunata,
       dc.definition AS Podrazumevano
FROM sys.tables t
JOIN sys.columns c ON c.object_id = t.object_id
JOIN sys.types ty ON ty.user_type_id = c.user_type_id
LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id
WHERE t.schema_id = SCHEMA_ID(N'dbo') AND t.name IN (N'NarociloPostav', N'Narocilo', N'Povezave', N'PonudbaPostav')
ORDER BY t.name, c.column_id;
GO

/* 3. Okidači -------------------------------------------------------------- */
SELECT N'3. Okidači' AS Deo, OBJECT_NAME(tr.parent_id) AS Tabela, tr.name AS Okidac, tr.is_disabled AS Iskljucen,
       CAST(m.definition AS nvarchar(4000)) AS Definicija
FROM sys.triggers tr
LEFT JOIN sys.sql_modules m ON m.object_id = tr.object_id
WHERE tr.parent_id IN (OBJECT_ID(N'dbo.Narocilo'), OBJECT_ID(N'dbo.NarociloPostav'), OBJECT_ID(N'dbo.Povezave'), OBJECT_ID(N'dbo.PonudbaPostav'))
ORDER BY 2, 3;
GO

/* 4. Arhive stavki porudžbine (tabele Narocilo% sa kolonom NaPNarZap) -------- */
SELECT N'4. Arhive' AS Deo, t.name AS Tabela,
       (SELECT SUM(p.rows) FROM sys.partitions p WHERE p.object_id = t.object_id AND p.index_id IN (0, 1)) AS Redova
FROM sys.tables t
JOIN sys.columns c ON c.object_id = t.object_id AND c.name = N'NaPNarZap'
WHERE t.schema_id = SCHEMA_ID(N'dbo') AND t.name LIKE N'Narocilo%'
ORDER BY t.name;
DECLARE @sql nvarchar(4000);
SET @sql = N'';
SELECT @sql = @sql + CASE WHEN @sql = N'' THEN N'' ELSE N' UNION ALL ' END
            + N'SELECT N''' + t.name + N''' AS Tabela, MAX(NaPNarZap) AS NajveciNaPNarZap FROM dbo.[' + t.name + N']'
FROM sys.tables t
JOIN sys.columns c ON c.object_id = t.object_id AND c.name = N'NaPNarZap'
WHERE t.schema_id = SCHEMA_ID(N'dbo') AND t.name LIKE N'Narocilo%';
IF @sql <> N'' EXEC (N'SELECT N''4. Najveći ključ'' AS Deo, * FROM (' + @sql + N') x');
IF OBJECT_ID(N'dbo.Povezave') IS NOT NULL
    EXEC (N'SELECT N''4. Povezave'' AS Deo, COUNT(*) AS Redova, MAX(PovStZapisa) AS NajveciPovStZapisa FROM dbo.Povezave');
GO

/* 5. Kandidati za semafor Larga (Prod30_NAR_<NaStNar>) ----------------------- */
SELECT N'5. Semafor' AS Deo, s.name AS Sema, t.name AS Tabela,
       (SELECT SUM(p.rows) FROM sys.partitions p WHERE p.object_id = t.object_id AND p.index_id IN (0, 1)) AS Redova
FROM sys.tables t
JOIN sys.schemas s ON s.schema_id = t.schema_id
WHERE t.name LIKE N'%Semaf%' OR t.name LIKE N'%Lock%' OR t.name LIKE N'%Zaklep%'
ORDER BY t.name;
SELECT N'5. Kolone semafora' AS Deo, t.name AS Tabela, c.name AS Kolona, ty.name AS Tip
FROM sys.tables t
JOIN sys.columns c ON c.object_id = t.object_id
JOIN sys.types ty ON ty.user_type_id = c.user_type_id
WHERE t.name LIKE N'%Semaf%' OR t.name LIKE N'%Lock%' OR t.name LIKE N'%Zaklep%'
ORDER BY t.name, c.column_id;
-- Sadržaj (do 50 redova) svake takve tabele: pokrenuti dok je neka porudžbina otvorena za izmenu (Popravi) u Largu.
DECLARE @t sysname, @s sysname, @q nvarchar(1000);
DECLARE k CURSOR LOCAL FAST_FORWARD FOR
    SELECT s.name, t.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id
    WHERE t.name LIKE N'%Semaf%' OR t.name LIKE N'%Lock%' OR t.name LIKE N'%Zaklep%';
OPEN k;
FETCH NEXT FROM k INTO @s, @t;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @q = N'SELECT TOP 50 N''5. Sadržaj ' + REPLACE(@t, N'''', N'''''') + N''' AS Deo, * FROM ' + QUOTENAME(@s) + N'.' + QUOTENAME(@t);
    EXEC (@q);
    FETCH NEXT FROM k INTO @s, @t;
END
CLOSE k;
DEALLOCATE k;
-- Aplikativna zaključavanja u ovom trenutku (ako Largo koristi sp_getapplock).
SELECT N'5. Aplikativna zaključavanja' AS Deo, l.request_session_id AS Sesija, l.resource_description AS Resurs, l.request_mode AS Mod
FROM sys.dm_tran_locks l
WHERE l.resource_type = N'APPLICATION';
GO

/* 6. Kako Largo puni vezu iz ponude: poslednjih 20 stavki porudžbine sa NaPVrstDokRef = 'PON' -- */
SELECT TOP 20 N'6. Veza PON' AS Deo,
       np.NaPStNar, np.NaPStPos, np.NaPNarZap, np.NaPIntParent, RTRIM(np.NaPOznaka) AS NaPOznaka, np.NaPSifra,
       RTRIM(np.NaPStatus) AS NaPStatus, np.NaPKolNar, np.NaPKolNar2, np.NaPCenaEM, np.NaPProcPopusta,
       np.NaPZnesPopusta, np.NaPZnesDavka, np.NaPZnesPost, np.NaPZnesSk,
       RTRIM(np.NaPVrstDokRef) AS NaPVrstDokRef, np.NaPStDokRef, np.NaPDokZap,
       RTRIM(np.NaPVrstDokVez) AS NaPVrstDokVez, np.NaPStDokVez, np.NaPDokVezZap,
       RTRIM(n.NaValutaCene) AS NaValuta, n.NaZnes,
       pp.PonPStPon, pp.PonPStPos, pp.PonPIntParent, RTRIM(pp.PonPOznaka) AS PonPOznaka,
       pp.PonPKol, pp.PonPKol2, pp.PonPCenaEM, pp.PonPProcPopusta, pp.PonPZnesPopusta, pp.PonPZnesDavka, pp.PonPZnesPost, pp.PonPZnesSk,
       RTRIM(pp.PonPVrstDokVez) AS PonPVrstDokVez, pp.PonPStDokVez, pp.PonPDokVezZap, RTRIM(po.PonValutaCene) AS PonValuta
FROM dbo.NarociloPostav np
JOIN dbo.Narocilo n ON n.NaStNar = np.NaPStNar
LEFT JOIN dbo.PonudbaPostav pp ON pp.PonPPonZap = np.NaPDokZap
LEFT JOIN dbo.Ponudba po ON po.PonStPon = pp.PonPStPon
WHERE RTRIM(np.NaPVrstDokRef) = N'PON'
ORDER BY np.NaPNarZap DESC;
-- Povezave za iste stavke (ako tabela postoji): da li ih Largo piše pri uvozu ponude.
IF OBJECT_ID(N'dbo.Povezave') IS NOT NULL
    EXEC (N'SELECT TOP 20 N''6. Povezave PON-NAR'' AS Deo, v.* FROM dbo.Povezave v
            WHERE RTRIM(v.PovSifVrDokNad) = N''PON'' AND RTRIM(v.PovSifVrDokPod) = N''NAR'' ORDER BY v.PovStZapisa DESC');
IF OBJECT_ID(N'dbo.Povezave') IS NOT NULL
    EXEC (N'SELECT N''6. Povezave po vrsti'' AS Deo, RTRIM(PovSifVrDokNad) AS Nad, RTRIM(PovSifVrDokPod) AS Pod, COUNT(*) AS Redova
            FROM dbo.Povezave GROUP BY RTRIM(PovSifVrDokNad), RTRIM(PovSifVrDokPod) ORDER BY 4 DESC');
-- Zadnje porudžbine: statusi, valute i broj stavki.
SELECT TOP 20 N'6. Zadnje porudžbine' AS Deo, n.NaStNar, n.NaDatNar, n.NaPartPlac, RTRIM(n.NaStatus) AS NaStatus, RTRIM(n.NaAliasStatus) AS NaAliasStatus,
       RTRIM(n.NaModul) AS NaModul, n.NaStNarModul, RTRIM(n.NaValutaCene) AS NaValuta, n.NaZnes, s.Stavki, s.Zbir
FROM dbo.Narocilo n
LEFT JOIN (SELECT NaPStNar, COUNT(*) AS Stavki, SUM(NaPZnesPost) AS Zbir FROM dbo.NarociloPostav GROUP BY NaPStNar) s ON s.NaPStNar = n.NaStNar
ORDER BY n.NaDatNar DESC, n.NaStNar DESC;
GO

PRINT N'OP_057 završena (samo čitanje).';
GO
