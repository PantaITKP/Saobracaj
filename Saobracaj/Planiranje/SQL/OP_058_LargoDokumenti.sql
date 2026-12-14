/* =====================================================================
   OP_058_LargoDokumenti.sql
   Ponude i porudžbine Larga: unos i izmena (docs/LARGO_DOKUMENTI.md, 07.12.2026).

   - Upisuje formu frmOPLargoDokumenti (Prodaja / Ponude / Ponude i porudžbine) u dbo.Forme
     i daje joj ista prava koja grupe imaju na frmOPPonude (Leadovi), isto kao OP_035 i OP_073.
   - Parametar LARGO_DOKUMENTI_UPIS u planiranje.OP_Parametri (isti oblik kao OP_042 i OP_073):
     0 = samo probni upis (transakcija se poništava), 1 = stvarni upis posle probe i potvrde.
   - Menja samo dbo.Forme, dbo.GrupeForme i planiranje.OP_Parametri, i samo dodaje redove.
   - Može da se pokrene više puta: ono što već postoji se ne menja.
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT).
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_058_LargoDokumenti.sql [-Potvrdi]  ili SSMS. Poništavanje je na dnu.
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET NOEXEC OFF;
GO
IF @@TRANCOUNT > 0
BEGIN
    RAISERROR(N'OP_058: u ovoj konekciji je otvorena transakcija – uradite ROLLBACK ili otvorite novi prozor.', 16, 1);
    SET NOEXEC ON;
END
IF OBJECT_ID(N'tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
GO
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
GO
IF NOT EXISTS (SELECT 1 FROM dbo.Forme WHERE RTRIM(Code) = N'frmOPPonude')
BEGIN
    RAISERROR(N'OP_058: forma frmOPPonude nije upisana (OP_035_FormePonude.sql). Ništa nije upisano.', 16, 1);
    SET NOEXEC ON;
END
GO
BEGIN TRANSACTION;

DECLARE @Nove TABLE (Code nvarchar(50) NOT NULL, Naziv nvarchar(50) NOT NULL, RB int NOT NULL);
INSERT @Nove (Code, Naziv, RB) VALUES (N'frmOPLargoDokumenti', N'Prodaja - Ponude i porudžbine', 1);

-- Zaključavanje sprečava da dva upisa dobiju isti IdForme.
DECLARE @MaxId int;
SELECT @MaxId = ISNULL(MAX(IdForme), 0) FROM dbo.Forme WITH (TABLOCKX, HOLDLOCK);

INSERT dbo.Forme (IdForme, Naziv, Code)
SELECT @MaxId + ROW_NUMBER() OVER (ORDER BY n.RB), n.Naziv, n.Code
FROM @Nove n
WHERE NOT EXISTS (SELECT 1 FROM dbo.Forme f WHERE RTRIM(f.Code) = n.Code);
PRINT N'OP_058: novih formi: ' + CAST(@@ROWCOUNT AS nvarchar(10));

DECLARE @IdUzora int;
SELECT @IdUzora = IdForme FROM dbo.Forme WHERE RTRIM(Code) = N'frmOPPonude';

INSERT dbo.GrupeForme (IdGrupe, IdForme, Upis, Izmena, Brisanje)
SELECT u.IdGrupe, f.IdForme, u.Upis, u.Izmena, u.Brisanje
FROM dbo.GrupeForme u
CROSS JOIN dbo.Forme f
WHERE u.IdForme = @IdUzora
  AND RTRIM(f.Code) IN (SELECT Code FROM @Nove)
  AND NOT EXISTS (SELECT 1 FROM dbo.GrupeForme g WHERE g.IdGrupe = u.IdGrupe AND g.IdForme = f.IdForme);
PRINT N'OP_058: novih prava: ' + CAST(@@ROWCOUNT AS nvarchar(10));

-- Prekidač stvarnog upisa: počinje kao 0 (samo probni upis).
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri WHERE Kljuc = N'LARGO_DOKUMENTI_UPIS')
BEGIN
    INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, VaziOd, Izvor, Opis)
    VALUES (N'LARGO_DOKUMENTI_UPIS', 0, NULL, '20000101', N'RUCNO',
            N'Ponude i porudžbine: 1 = dozvoljen stvarni upis u Largo (Ponudba, Narocilo i stavke), 0 = samo probni upis sa poništavanjem');
    PRINT N'OP_058: parametar LARGO_DOKUMENTI_UPIS upisan (0).';
END

SELECT N'Prava' AS Provera, x.IdForme, RTRIM(x.Code) AS Code, g.IdGrupe, g.Upis, g.Izmena, g.Brisanje
FROM dbo.Forme x
JOIN dbo.GrupeForme g ON g.IdForme = x.IdForme
WHERE RTRIM(x.Code) = N'frmOPLargoDokumenti'
ORDER BY g.IdGrupe;
SELECT N'Parametar' AS Provera, Kljuc, Vrednost, VaziOd FROM planiranje.OP_Parametri WHERE Kljuc = N'LARGO_DOKUMENTI_UPIS';
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_058: transakcija nije otvorena.', 16, 1); SET NOEXEC ON; END
GO
IF (SELECT Potvrdi FROM #Cfg) = 1
BEGIN
    COMMIT;
    PRINT N'OP_058: COMMIT.';
END
ELSE
BEGIN
    ROLLBACK;
    PRINT N'OP_058: PROBA – ROLLBACK.';
END
GO
SET NOEXEC OFF;
GO

/* Uključenje stvarnog upisa (posle probnog upisa na radnoj bazi i pisane potvrde korisnika):

UPDATE planiranje.OP_Parametri SET Vrednost = 1 WHERE Kljuc = N'LARGO_DOKUMENTI_UPIS';
*/

/* Poništavanje (ručno, po potrebi):

DELETE g FROM dbo.GrupeForme g JOIN dbo.Forme f ON f.IdForme = g.IdForme WHERE RTRIM(f.Code) = N'frmOPLargoDokumenti';
DELETE dbo.Forme WHERE RTRIM(Code) = N'frmOPLargoDokumenti';
DELETE planiranje.OP_Parametri WHERE Kljuc = N'LARGO_DOKUMENTI_UPIS';
*/
