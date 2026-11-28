/* OP_041_LargoAnaliza.sql
   SAMO ČITANJE (SELECT). Ništa ne menja u bazi. Pustiti u SSMS na bazi sa Largom i poslati ceo izlaz (Results to Text ili svaki grid).
   Cilj: pre prenosa ponude u Largo (SPECIFIKACIJA_PONUDE.md, odeljak 10) saznati kako Largo dodeljuje brojeve:
   PonStPon (broj ponude), PonPPonZap (ključ stavke), PonPStDokRef (broj PKU dokumenta), PonPDokZap (zajednički brojač dokumenata). */
SET NOCOUNT ON;

PRINT N'=== 1. Kolone Ponudba i PonudbaPostav (tip, NULL, identity, computed, default) ===';
SELECT  OBJECT_NAME(c.object_id) AS Tabela, c.column_id AS R, c.name AS Kolona, TYPE_NAME(c.system_type_id) AS Tip, c.max_length AS Duzina,
        c.is_nullable AS MozeNull, c.is_identity AS Identity_, c.is_computed AS Computed, dc.definition AS PodrazumevanaVrednost
FROM    sys.columns c
LEFT JOIN sys.default_constraints dc ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id
WHERE   c.object_id IN (OBJECT_ID(N'dbo.Ponudba'), OBJECT_ID(N'dbo.PonudbaPostav'))
ORDER BY Tabela, c.column_id;

PRINT N'=== 2. Primarni ključevi, jedinstveni indeksi i spoljni ključevi ===';
SELECT  OBJECT_NAME(i.object_id) AS Tabela, i.name AS Indeks, i.is_primary_key AS PK, i.is_unique AS Jedinstven,
        STUFF((SELECT N', ' + COL_NAME(ic.object_id, ic.column_id) FROM sys.index_columns ic WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id ORDER BY ic.key_ordinal FOR XML PATH(N'')), 1, 2, N'') AS Kolone
FROM    sys.indexes i
WHERE   i.object_id IN (OBJECT_ID(N'dbo.Ponudba'), OBJECT_ID(N'dbo.PonudbaPostav')) AND i.is_unique = 1;
SELECT  OBJECT_NAME(parent_object_id) AS Tabela, name AS FK, OBJECT_NAME(referenced_object_id) AS Ka FROM sys.foreign_keys
WHERE   parent_object_id IN (OBJECT_ID(N'dbo.Ponudba'), OBJECT_ID(N'dbo.PonudbaPostav')) OR referenced_object_id IN (OBJECT_ID(N'dbo.Ponudba'), OBJECT_ID(N'dbo.PonudbaPostav'));

PRINT N'=== 3. Okidači nad Ponudba i PonudbaPostav (ceo tekst) ===';
SELECT  OBJECT_NAME(t.parent_id) AS Tabela, t.name AS Okidac, t.is_disabled AS Iskljucen, OBJECT_DEFINITION(t.object_id) AS Tekst
FROM    sys.triggers t WHERE t.parent_id IN (OBJECT_ID(N'dbo.Ponudba'), OBJECT_ID(N'dbo.PonudbaPostav'));

PRINT N'=== 4. Tabele sa brojačima (naziv liči na brojač/registar) ===';
SELECT  s.name + N'.' + t.name AS Tabela FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id
WHERE   t.name LIKE N'%Stevil%' OR t.name LIKE N'%Stevec%' OR t.name LIKE N'%Counter%' OR t.name LIKE N'%Brojac%' OR t.name LIKE N'%Register%' ORDER BY 1;
IF OBJECT_ID(N'dbo.RegisterStevilk') IS NOT NULL SELECT TOP 100 * FROM dbo.RegisterStevilk;

PRINT N'=== 5. Gde još postoje kolone zajedničkog brojača dokumenata (…DokZap…) ===';
SELECT  OBJECT_NAME(c.object_id) AS Tabela, c.name AS Kolona FROM sys.columns c JOIN sys.tables t ON t.object_id = c.object_id
WHERE   c.name LIKE N'%DokZap%' ORDER BY 1, 2;

PRINT N'=== 6. Trenutni maksimumi i broj redova ===';
SELECT  (SELECT MAX(PonStPon) FROM dbo.Ponudba) AS MaxPonStPon, (SELECT COUNT(*) FROM dbo.Ponudba) AS BrojPonuda,
        (SELECT MAX(PonPPonZap) FROM dbo.PonudbaPostav) AS MaxPonPPonZap, (SELECT MAX(PonPDokZap) FROM dbo.PonudbaPostav) AS MaxPonPDokZap,
        (SELECT MAX(PonPStDokRef) FROM dbo.PonudbaPostav WHERE PonPVrstDokRef = N'PKU') AS MaxPKU;
SELECT TOP 30 PonPStPon, PonPStPos, PonPPonZap, PonPIntParent, PonPDokZap, PonPVrstDokRef, PonPStDokRef FROM dbo.PonudbaPostav ORDER BY PonPPonZap DESC;

PRINT N'=== 7. Šifarnici koje ponuda koristi (nazivi šifara 1, 3, 6, 8 itd.) ===';
SELECT  s.name + N'.' + t.name AS Tabela FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id
WHERE   t.name LIKE N'%Dobav%' OR t.name LIKE N'%Placil%' OR t.name LIKE N'%Referent%' OR t.name LIKE N'%Sifrant%' OR t.name LIKE N'%NacinOdg%' OR t.name LIKE N'%VrsteTec%' OR t.name LIKE N'%Jezik%' ORDER BY 1;
IF OBJECT_ID(N'dbo.DobavPogoji') IS NOT NULL SELECT TOP 50 * FROM dbo.DobavPogoji;
IF OBJECT_ID(N'dbo.NacinDobave') IS NOT NULL SELECT TOP 50 * FROM dbo.NacinDobave;
IF OBJECT_ID(N'dbo.MaliSifranti') IS NOT NULL SELECT TOP 100 * FROM dbo.MaliSifranti;

PRINT N'=== 8. Uzorak: poslednjih 5 ponuda sa stavkama i artikli 1845, 1401, 2964, 1641 ===';
SELECT TOP 5 * FROM dbo.Ponudba ORDER BY PonStPon DESC;
SELECT * FROM dbo.PonudbaPostav WHERE PonPStPon IN (SELECT TOP 5 PonStPon FROM dbo.Ponudba ORDER BY PonStPon DESC) ORDER BY PonPStPon, PonPStPos;
SELECT MpSifra, MpNaziv, MpDoNaziv, MpSifProdSkup, MpBarCode, MpSifEnoteMere1, MpSifEnoteMere2 FROM dbo.MaticniPodatki WHERE MpSifra IN (1845, 1401, 2964, 1641, 1502);

PRINT N'=== 9. Prava korisnika koji pušta upis (mora imati INSERT) ===';
SELECT USER_NAME() AS Korisnik, HAS_PERMS_BY_NAME(N'dbo.Ponudba', N'OBJECT', N'INSERT') AS InsertPonudba, HAS_PERMS_BY_NAME(N'dbo.PonudbaPostav', N'OBJECT', N'INSERT') AS InsertPostav;
