/* =====================================================================
   OP_059_VazecaPorudzbina.sql
   Važeća porudžbina po platiocu (Prodaja / Ponude / Važeće porudžbine, 08.12.2026).

   - planiranje.OP_VazecaPorudzbina: najviše jedna važeća porudžbina (dbo.Narocilo.NaStNar) po platiocu;
     ključ je PlatilacID, pa baza sama ne dozvoljava dve važeće. Obeležavanje druge porudžbine istog
     platioca zamenjuje prethodnu (radi program, u jednoj transakciji).
   - planiranje.OP_VazecaPorudzbinaIstorija: ko je i kada obeležio ili skinuo važeću porudžbinu.
   - Forma frmOPVazecePorudzbine u dbo.Forme, sa istim pravima grupa kao frmOPPonude (Leadovi), kao OP_073.
   - Largo tabele (dbo.Narocilo…) se ne menjaju. Važeće porudžbine se ne popunjavaju same: obeležava ih korisnik.
   - Ponude u porudžbinu (frmOPPonudaUNarudzbinu) od ove verzije prenosi stavke samo u važeću porudžbinu.
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT). Može da se pokrene više puta.
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_059_VazecaPorudzbina.sql [-Potvrdi]  ili SSMS. Poništavanje je na dnu.
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOEXEC OFF;
GO
IF @@TRANCOUNT > 0
BEGIN
    RAISERROR(N'OP_059: u ovoj konekciji je otvorena transakcija – uradite ROLLBACK ili otvorite novi prozor.', 16, 1);
    SET NOEXEC ON;
END
IF OBJECT_ID(N'tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
GO
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
GO
IF NOT EXISTS (SELECT 1 FROM dbo.Forme WHERE RTRIM(Code) = N'frmOPPonude')
BEGIN
    RAISERROR(N'OP_059: forma frmOPPonude nije upisana (OP_035_FormePonude.sql). Ništa nije upisano.', 16, 1);
    SET NOEXEC ON;
END
GO
BEGIN TRANSACTION;
GO
IF OBJECT_ID(N'planiranje.OP_VazecaPorudzbina', N'U') IS NULL
BEGIN
    CREATE TABLE planiranje.OP_VazecaPorudzbina
    (
        PlatilacID  int           NOT NULL CONSTRAINT PK_OP_VazecaPorudzbina PRIMARY KEY,
        NaStNar     int           NOT NULL,
        Izmenio     nvarchar(50)  NOT NULL,
        Izmenjeno   datetime2(0)  NOT NULL CONSTRAINT DF_OP_VazecaPorudzbina_Izmenjeno DEFAULT (SYSDATETIME())
    );
    CREATE UNIQUE INDEX UX_OP_VazecaPorudzbina_NaStNar ON planiranje.OP_VazecaPorudzbina(NaStNar);
    PRINT N'OP_059: OP_VazecaPorudzbina napravljena.';
END
GO
IF OBJECT_ID(N'planiranje.OP_VazecaPorudzbinaIstorija', N'U') IS NULL
BEGIN
    CREATE TABLE planiranje.OP_VazecaPorudzbinaIstorija
    (
        ID          int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_VazecaPorudzbinaIstorija PRIMARY KEY,
        PlatilacID  int           NOT NULL,
        NaStNar     int           NOT NULL,
        Vazeca      bit           NOT NULL,
        Izmenio     nvarchar(50)  NOT NULL,
        Izmenjeno   datetime2(0)  NOT NULL CONSTRAINT DF_OP_VazecaPorudzbinaIstorija_Izmenjeno DEFAULT (SYSDATETIME())
    );
    CREATE INDEX IX_OP_VazecaPorudzbinaIstorija_Platilac ON planiranje.OP_VazecaPorudzbinaIstorija(PlatilacID, Izmenjeno);
    PRINT N'OP_059: OP_VazecaPorudzbinaIstorija napravljena.';
END
GO
DECLARE @Nove TABLE (Code nvarchar(50) NOT NULL, Naziv nvarchar(50) NOT NULL, RB int NOT NULL);
INSERT @Nove (Code, Naziv, RB) VALUES (N'frmOPVazecePorudzbine', N'Prodaja - Važeće porudžbine', 1);

-- Zaključavanje sprečava da dva upisa dobiju isti IdForme.
DECLARE @MaxId int;
SELECT @MaxId = ISNULL(MAX(IdForme), 0) FROM dbo.Forme WITH (TABLOCKX, HOLDLOCK);

INSERT dbo.Forme (IdForme, Naziv, Code)
SELECT @MaxId + ROW_NUMBER() OVER (ORDER BY n.RB), n.Naziv, n.Code
FROM @Nove n
WHERE NOT EXISTS (SELECT 1 FROM dbo.Forme f WHERE RTRIM(f.Code) = n.Code);
PRINT N'OP_059: novih formi: ' + CAST(@@ROWCOUNT AS nvarchar(10));

DECLARE @IdUzora int;
SELECT @IdUzora = IdForme FROM dbo.Forme WHERE RTRIM(Code) = N'frmOPPonude';

INSERT dbo.GrupeForme (IdGrupe, IdForme, Upis, Izmena, Brisanje)
SELECT u.IdGrupe, f.IdForme, u.Upis, u.Izmena, u.Brisanje
FROM dbo.GrupeForme u
CROSS JOIN dbo.Forme f
WHERE u.IdForme = @IdUzora
  AND RTRIM(f.Code) IN (SELECT Code FROM @Nove)
  AND NOT EXISTS (SELECT 1 FROM dbo.GrupeForme g WHERE g.IdGrupe = u.IdGrupe AND g.IdForme = f.IdForme);
PRINT N'OP_059: novih prava: ' + CAST(@@ROWCOUNT AS nvarchar(10));

SELECT N'Prava' AS Provera, x.IdForme, RTRIM(x.Code) AS Code, g.IdGrupe, g.Upis, g.Izmena, g.Brisanje
FROM dbo.Forme x JOIN dbo.GrupeForme g ON g.IdForme = x.IdForme
WHERE RTRIM(x.Code) = N'frmOPVazecePorudzbine' ORDER BY g.IdGrupe;
SELECT N'Tabele' AS Provera, OBJECT_ID(N'planiranje.OP_VazecaPorudzbina') AS Vazeca, OBJECT_ID(N'planiranje.OP_VazecaPorudzbinaIstorija') AS Istorija,
       (SELECT COUNT(*) FROM planiranje.OP_VazecaPorudzbina) AS Obelezeno;
GO
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_059: transakcija nije otvorena.', 16, 1); SET NOEXEC ON; END
GO
IF (SELECT Potvrdi FROM #Cfg) = 1
BEGIN
    COMMIT;
    PRINT N'OP_059: COMMIT.';
END
ELSE
BEGIN
    ROLLBACK;
    PRINT N'OP_059: PROBA – ROLLBACK.';
END
GO
SET NOEXEC OFF;
GO

/* Poništavanje (ručno, po potrebi):

DELETE g FROM dbo.GrupeForme g JOIN dbo.Forme f ON f.IdForme = g.IdForme WHERE RTRIM(f.Code) = N'frmOPVazecePorudzbine';
DELETE dbo.Forme WHERE RTRIM(Code) = N'frmOPVazecePorudzbine';
DROP TABLE planiranje.OP_VazecaPorudzbinaIstorija;
DROP TABLE planiranje.OP_VazecaPorudzbina;
*/
