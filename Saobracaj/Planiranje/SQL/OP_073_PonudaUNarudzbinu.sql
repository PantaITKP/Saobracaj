/* =====================================================================
   OP_073_PonudaUNarudzbinu.sql
   Prenos stavki ponude u zadnju porudžbinu platioca (docs/ZADATAK_PONUDA_U_NARUDZBINU.md, 07.12.2026).

   - Upisuje formu frmOPPonudaUNarudzbinu (Prodaja / Ponude / Ponude u porudžbinu) u dbo.Forme
     i daje joj ista prava koja grupe imaju na frmOPPonude (Leadovi), isto kao OP_035.
   - Parametar NARUDZBINA_IZ_PONUDE_UPIS u planiranje.OP_Parametri (isti oblik kao OP_042):
     0 = samo probni upis (transakcija se poništava), 1 = stvarni upis posle probe i potvrde.
   - Menja samo dbo.Forme, dbo.GrupeForme i planiranje.OP_Parametri, i samo dodaje redove.
   - Može da se pokrene više puta: ono što već postoji se ne menja.
   - Pokreće se ručno (na radnoj bazi pokreće korisnik), posle OP_035 i OP_042. Poništavanje je na dnu.
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Uzor nvarchar(50);
SET @Uzor = N'frmOPPonude';

IF NOT EXISTS (SELECT 1 FROM dbo.Forme WHERE RTRIM(Code) = @Uzor)
BEGIN
    RAISERROR(N'Forma frmOPPonude nije upisana (OP_035_FormePonude.sql). Ništa nije upisano.', 16, 1);
    RETURN;
END

DECLARE @Nove TABLE (Code nvarchar(50) NOT NULL, Naziv nvarchar(50) NOT NULL, RB int NOT NULL);
INSERT @Nove (Code, Naziv, RB) VALUES (N'frmOPPonudaUNarudzbinu', N'Prodaja - Ponude u porudžbinu', 1);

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

-- Prekidač stvarnog upisa: počinje kao 0 (samo probni upis).
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri WHERE Kljuc = N'NARUDZBINA_IZ_PONUDE_UPIS')
BEGIN
    INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, VaziOd, Izvor, Opis)
    VALUES (N'NARUDZBINA_IZ_PONUDE_UPIS', 0, NULL, '20000101', N'RUCNO',
            N'Ponude u porudžbinu: 1 = dozvoljen stvarni upis u Largo (dbo.NarociloPostav), 0 = samo probni upis sa poništavanjem');
    PRINT N'Parametar NARUDZBINA_IZ_PONUDE_UPIS upisan (0).';
END

COMMIT TRANSACTION;

-- Grupe sa pravom na Ponude u porudžbinu (iste kao na Leadovima) i parametar.
SELECT x.IdForme, RTRIM(x.Code) AS Code, g.IdGrupe, g.Upis, g.Izmena, g.Brisanje
FROM dbo.Forme x
JOIN dbo.GrupeForme g ON g.IdForme = x.IdForme
WHERE RTRIM(x.Code) = N'frmOPPonudaUNarudzbinu'
ORDER BY g.IdGrupe;
SELECT Kljuc, Vrednost, VaziOd, Opis FROM planiranje.OP_Parametri WHERE Kljuc = N'NARUDZBINA_IZ_PONUDE_UPIS';
GO

/* Uključenje stvarnog upisa (tek posle probnog upisa na radnoj bazi i pisane potvrde korisnika):

UPDATE planiranje.OP_Parametri SET Vrednost = 1 WHERE Kljuc = N'NARUDZBINA_IZ_PONUDE_UPIS';
*/

/* Poništavanje (ručno, po potrebi):

DELETE g FROM dbo.GrupeForme g JOIN dbo.Forme f ON f.IdForme = g.IdForme WHERE RTRIM(f.Code) = N'frmOPPonudaUNarudzbinu';
DELETE dbo.Forme WHERE RTRIM(Code) = N'frmOPPonudaUNarudzbinu';
DELETE planiranje.OP_Parametri WHERE Kljuc = N'NARUDZBINA_IZ_PONUDE_UPIS';
*/
