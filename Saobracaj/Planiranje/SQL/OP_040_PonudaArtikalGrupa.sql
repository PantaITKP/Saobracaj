/* =====================================================================
   OP_040_PonudaArtikalGrupa.sql
   Artikli za ponude sa grupom proizvoda (zahtev korisnika 26.11.2026): za prevoz se nude samo artikli
   kod kojih je dbo.MaticniPodatki.MpSifProdSkup = 1; usluge (manevrisanje, RCH vuča ...) i dalje vide sve artikle.

   - planiranje.OP_vPonudaArtikal   pravi se ponovo, sa kolonom ProdSkup (MpSifProdSkup). Ostale kolone su iste
                                    kao u OP_034 (Sifra, Naziv, DoNaziv, Status), pa program radi i pre i posle ove skripte.
   - Bez dbo.MaticniPodatki pogled je prazan; bez kolone MpSifProdSkup ProdSkup je prazan (program tada nudi sve artikle).
   - U dbo se ništa ne menja. Može da se pokrene više puta. Pokreće se ručno, posle OP_034;
     ako se OP_034 pusti ponovo (pravi pogled bez grupe), posle nje pustiti i OP_040.
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
GO
IF OBJECT_ID(N'planiranje.OP_vPonudaArtikal', N'V') IS NOT NULL DROP VIEW planiranje.OP_vPonudaArtikal;
GO
DECLARE @sql nvarchar(max);
IF OBJECT_ID(N'dbo.MaticniPodatki') IS NOT NULL
BEGIN
    SET @sql = N'CREATE VIEW planiranje.OP_vPonudaArtikal
AS
SELECT  m.MpSifra AS Sifra,
        CAST(RTRIM(m.MpNaziv) AS nvarchar(35)) COLLATE DATABASE_DEFAULT AS Naziv,
        CAST(RTRIM(m.MpDoNaziv) AS nvarchar(60)) COLLATE DATABASE_DEFAULT AS DoNaziv,
        CAST(m.MpStatus AS int) AS Status,
        ' + CASE WHEN COL_LENGTH(N'dbo.MaticniPodatki', N'MpSifProdSkup') IS NOT NULL THEN N'CAST(m.MpSifProdSkup AS int)' ELSE N'CAST(NULL AS int)' END + N' AS ProdSkup
FROM    dbo.MaticniPodatki m';
    EXEC (@sql);
END
ELSE
    EXEC (N'CREATE VIEW planiranje.OP_vPonudaArtikal
AS
SELECT CAST(NULL AS int) AS Sifra, CAST(NULL AS nvarchar(35)) AS Naziv, CAST(NULL AS nvarchar(60)) AS DoNaziv, CAST(NULL AS int) AS Status, CAST(NULL AS int) AS ProdSkup
WHERE 1 = 0');
GO

SELECT N'Artikli po grupi proizvoda' AS Provera, ISNULL(CAST(ProdSkup AS nvarchar(10)), N'(nema)') AS ProdSkup, COUNT(*) AS Artikala,
       SUM(CASE WHEN CHARINDEX(N'-', Naziv) > 0 THEN 1 ELSE 0 END) AS SaCrticomUNazivu
FROM planiranje.OP_vPonudaArtikal GROUP BY ProdSkup ORDER BY ProdSkup;
PRINT N'OP_040 završena.';
GO

/* Poništavanje (ručno): pustiti OP_034 ponovo (pogled bez grupe). */
