/* =====================================================================
   OP_941_tmp_NT_Forma.sql   (obrazac: OP_912_tmp_Forme.sql)
   Upisuje 2 forme u dbo.Forme i daje pravo pristupa grupi u dbo.GrupeForme:
     - frmTmpNT                – kontrola dokumenata za NT (meni „tmpNT“)
     - frmOPCarinskeIspostave  – šifarnik carinskih ispostava
   Pokreće KORISNIK u SSMS-u, na bazi Perftech_Beograd (dbo se menja samo ručno).
     1) @Potvrdi = 0 – proba: prikazuje rezultat i sve poništava (ROLLBACK)
     2) @Potvrdi = 1 – upis (COMMIT)
   Samo dodaje redove; može da se pokrene više puta.
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Potvrdi bit;
SET @Potvrdi = 0;          -- 0 = proba, 1 = upis

DECLARE @IdGrupe int;
SET @IdGrupe = 1;          -- 1 = Admin

DECLARE @Forme TABLE (RB int IDENTITY(1,1), Code nvarchar(50) COLLATE DATABASE_DEFAULT, Naziv nvarchar(50) COLLATE DATABASE_DEFAULT);
INSERT @Forme (Code, Naziv) VALUES (N'frmTmpNT',               N'Planiranje - tmpNT (test)');
INSERT @Forme (Code, Naziv) VALUES (N'frmOPCarinskeIspostave', N'Planiranje - Carinske ispostave');

IF NOT EXISTS (SELECT 1 FROM dbo.GrupeKorisnik WHERE IdGrupe = @IdGrupe)
BEGIN
    RAISERROR(N'Grupa ne postoji u dbo.GrupeKorisnik. Ništa nije upisano.', 16, 1);
    RETURN;
END

BEGIN TRANSACTION;

-- Zaključavanje sprečava da dva upisa dobiju isti IdForme.
DECLARE @MaxId int;
SELECT @MaxId = ISNULL(MAX(IdForme), 0) FROM dbo.Forme WITH (TABLOCKX, HOLDLOCK);

DECLARE @Nove TABLE (RB int IDENTITY(1,1), Code nvarchar(50) COLLATE DATABASE_DEFAULT, Naziv nvarchar(50) COLLATE DATABASE_DEFAULT);
INSERT @Nove (Code, Naziv)
SELECT f.Code, f.Naziv FROM @Forme f
WHERE NOT EXISTS (SELECT 1 FROM dbo.Forme x WHERE RTRIM(x.Code) = f.Code COLLATE DATABASE_DEFAULT)
ORDER BY f.RB;

INSERT dbo.Forme (IdForme, Naziv, Code)
SELECT @MaxId + n.RB, n.Naziv, n.Code FROM @Nove n;
PRINT N'Novih formi: ' + CAST(@@ROWCOUNT AS nvarchar(10));

INSERT dbo.GrupeForme (IdGrupe, IdForme, Upis, Izmena, Brisanje)
SELECT @IdGrupe, x.IdForme, 0, 0, 0
FROM dbo.Forme x
JOIN @Forme f ON RTRIM(x.Code) = f.Code COLLATE DATABASE_DEFAULT
WHERE NOT EXISTS (SELECT 1 FROM dbo.GrupeForme g WHERE g.IdGrupe = @IdGrupe AND g.IdForme = x.IdForme);
PRINT N'Novih prava: ' + CAST(@@ROWCOUNT AS nvarchar(10));

-- Mora da vrati 2 reda sa popunjenom grupom.
SELECT x.IdForme, RTRIM(x.Code) AS Code, RTRIM(x.Naziv) AS Naziv, g.IdGrupe
FROM dbo.Forme x
JOIN @Forme f ON RTRIM(x.Code) = f.Code COLLATE DATABASE_DEFAULT
LEFT JOIN dbo.GrupeForme g ON g.IdForme = x.IdForme AND g.IdGrupe = @IdGrupe
ORDER BY f.RB;

IF @Potvrdi = 1
BEGIN
    COMMIT TRANSACTION;
    PRINT N'UPISANO.';
END
ELSE
BEGIN
    ROLLBACK TRANSACTION;
    PRINT N'PROBA – ništa nije upisano. Za upis postavite @Potvrdi = 1.';
END
GO
