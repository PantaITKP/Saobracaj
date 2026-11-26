/* =====================================================================
   OP_035_FormePonude.sql
   Upisuje forme frmOPPonude (Ponude) i frmOPCenovnik (Cenovnik), Transport / Planiranje,
   u dbo.Forme i daje im ista prava koja grupe imaju na frmOPPosao (Posao).

   - Menja samo dbo.Forme i dbo.GrupeForme, i samo dodaje redove.
   - Može da se pokrene više puta: ono što već postoji se ne menja.
   - Pokreće se ručno, na bazi Perftech_Beograd, posle OP_034. Poništavanje je na dnu.
   - Broj: specifikacija predviđa OP_034, ali je pomeren za jedan (OP_033 je zauzet).
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Uzor nvarchar(50);
SET @Uzor = N'frmOPPosao';

IF NOT EXISTS (SELECT 1 FROM dbo.Forme WHERE RTRIM(Code) = @Uzor)
BEGIN
    RAISERROR(N'Forma frmOPPosao nije upisana (OP_006_Forme.sql). Ništa nije upisano.', 16, 1);
    RETURN;
END

DECLARE @Nove TABLE (Code nvarchar(50) NOT NULL, Naziv nvarchar(50) NOT NULL, RB int NOT NULL);
INSERT @Nove (Code, Naziv, RB) VALUES (N'frmOPPonude', N'Planiranje - Ponude', 1), (N'frmOPCenovnik', N'Planiranje - Cenovnik', 2);

BEGIN TRANSACTION;

-- Zaključavanje sprečava da dva upisa dobiju isti IdForme.
DECLARE @MaxId int;
SELECT @MaxId = ISNULL(MAX(IdForme), 0) FROM dbo.Forme WITH (TABLOCKX, HOLDLOCK);

INSERT dbo.Forme (IdForme, Naziv, Code)
SELECT @MaxId + ROW_NUMBER() OVER (ORDER BY n.RB), n.Naziv, n.Code
FROM @Nove n
WHERE NOT EXISTS (SELECT 1 FROM dbo.Forme f WHERE RTRIM(f.Code) = n.Code);
PRINT N'Novih formi: ' + CAST(@@ROWCOUNT AS nvarchar(10));

DECLARE @IdUzora int;
SELECT @IdUzora = IdForme FROM dbo.Forme WHERE RTRIM(Code) = @Uzor;

INSERT dbo.GrupeForme (IdGrupe, IdForme, Upis, Izmena, Brisanje)
SELECT u.IdGrupe, f.IdForme, u.Upis, u.Izmena, u.Brisanje
FROM dbo.GrupeForme u
CROSS JOIN dbo.Forme f
WHERE u.IdForme = @IdUzora
  AND RTRIM(f.Code) IN (SELECT Code FROM @Nove)
  AND NOT EXISTS (SELECT 1 FROM dbo.GrupeForme g WHERE g.IdGrupe = u.IdGrupe AND g.IdForme = f.IdForme);
PRINT N'Novih prava: ' + CAST(@@ROWCOUNT AS nvarchar(10));

COMMIT TRANSACTION;

-- Grupe sa pravom na Ponude i Cenovnik (iste kao na Poslu).
SELECT x.IdForme, RTRIM(x.Code) AS Code, g.IdGrupe, g.Upis, g.Izmena, g.Brisanje
FROM dbo.Forme x
JOIN dbo.GrupeForme g ON g.IdForme = x.IdForme
WHERE RTRIM(x.Code) IN (N'frmOPPonude', N'frmOPCenovnik')
ORDER BY x.Code, g.IdGrupe;
GO

/* Poništavanje (ručno, po potrebi):

DELETE g FROM dbo.GrupeForme g JOIN dbo.Forme f ON f.IdForme = g.IdForme WHERE RTRIM(f.Code) IN (N'frmOPPonude', N'frmOPCenovnik');
DELETE dbo.Forme WHERE RTRIM(Code) IN (N'frmOPPonude', N'frmOPCenovnik');
*/
