/* =====================================================================
   OP_090_CimUJobs.sql
   CIM poslovi i CIM teretnice → JOBS i teretnica (zahtev 005, 31.12.2026).

   1. planiranje.tmpJobs dobija OpJobsID int NULL: JOBS (planiranje.OP_Jobs.ID)
      u koji je CIM posao prebačen. Isti broj se upisuje i u NajavaID1 / NajavaID2
      prebačene grupe (odluka O13 = B), pa agent posao vidi kao prebačen.
   2. planiranje.OP_SelectTeretnicaJobs @ID: iste kolone kao dbo.SelectTeretnica,
      za teretnicu čije stavke nose broj JOBS-a u IDNajave (dbo.SelectTeretnica
      ima INNER JOIN na dbo.Najava, pa bi takva teretnica na štampi bila prazna).
      „Dokument“ je broj JOBS-a, NHM je roba pravca JOBS-a (pravac 2 kada
      teretnica kreće iz stanice 2 JOBS-a, inače pravac 1).

   - U dbo se ništa ne menja (ni tabele ni procedure). Može da se pokrene više puta.
   - Pokreće se ručno, posle OP_030 i OP_927. Aplikacija bez nje ne nudi
     „Prebaci u JOBS“ (javlja da skripta nedostaje), a štampa teretnice radi kao ranije.
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO
IF OBJECT_ID(N'planiranje.OP_Jobs', N'U') IS NULL
    RAISERROR(N'Prvo pokrenuti OP_030_Jobs.sql.', 16, 1);
IF COL_LENGTH(N'planiranje.tmpJobs', N'NajavaID1') IS NULL
    RAISERROR(N'Prvo pokrenuti OP_927_tmp_NajavaVeza.sql.', 16, 1);
GO

-- 1. veza CIM posla sa JOBS-om
IF COL_LENGTH(N'planiranje.tmpJobs', N'OpJobsID') IS NULL
    ALTER TABLE planiranje.tmpJobs ADD OpJobsID int NULL;
GO

-- 2. štampa teretnice JOBS-a (isti redosled i nazivi kolona kao dbo.SelectTeretnica)
IF OBJECT_ID(N'planiranje.OP_SelectTeretnicaJobs', N'P') IS NOT NULL
    DROP PROCEDURE planiranje.OP_SelectTeretnicaJobs;
GO
CREATE PROCEDURE planiranje.OP_SelectTeretnicaJobs
    @ID int
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        Teretnica.ID, Teretnica.BrojTeretnice, Teretnica.StanicaOd, Teretnica.StanicaDo, Teretnica.StanicaPopisa, Teretnica.VremeOd,
        Teretnica.VremeDo, Teretnica.BrojLista, TeretnicaStavke.RB, TeretnicaStavke.BrojTeretnice AS BrojTeretniceStavke,
        stanice.Opis AS StanicaOd, stanice_1.Opis AS StanicaDo, stanice_2.Opis AS StanicaPopisa, stanice_3.Opis AS Uvrstrena,
        stanice_4.Opis AS Otkacena, stanice_5.Opis AS Otpravna, stanice_6.Opis AS Uputna, TeretnicaStavke.IDNajave,
        TeretnicaStavke.BrojKola, TeretnicaStavke.Serija, TeretnicaStavke.BrojOsovina, TeretnicaStavke.Duzina,
        TeretnicaStavke.Tara, TeretnicaStavke.Neto, TeretnicaStavke.G, TeretnicaStavke.P, TeretnicaStavke.R,
        TeretnicaStavke.RR, TeretnicaStavke.VRNP, TeretnicaStavke.Reon, TeretnicaStavke.Primedba, TeretnicaStavke.RucKoc,
        CAST(j.ID AS nvarchar(50)) AS Dokument, NHM.Naziv AS NHM,
        stanice_7.Drzava AS DrzavaOd, stanice_8.Drzava AS DrzavaDo, stanice_7.Opis AS Uvozna, stanice_8.Opis AS Izvozna,
        TeretnicaStavke.Dokument AS Dokument2, drzavaOD.DrKoda AS ZemljaOd, drzavaDo.DrKoda AS ZemljaDo
    FROM dbo.Teretnica
    INNER JOIN dbo.TeretnicaStavke ON Teretnica.ID = TeretnicaStavke.BrojTeretnice
    INNER JOIN dbo.stanice ON Teretnica.StanicaOd = stanice.ID
    INNER JOIN dbo.stanice AS stanice_1 ON Teretnica.StanicaDo = stanice_1.ID
    INNER JOIN dbo.stanice AS stanice_2 ON Teretnica.StanicaPopisa = stanice_2.ID
    INNER JOIN dbo.stanice AS stanice_3 ON TeretnicaStavke.Uvrstena = stanice_3.ID
    INNER JOIN dbo.stanice AS stanice_4 ON TeretnicaStavke.Otkacena = stanice_4.ID
    INNER JOIN dbo.stanice AS stanice_5 ON TeretnicaStavke.Otpravna = stanice_5.ID
    INNER JOIN dbo.stanice AS stanice_6 ON TeretnicaStavke.Uputna = stanice_6.ID
    INNER JOIN dbo.stanice AS stanice_7 ON TeretnicaStavke.Uvozna = stanice_7.ID
    INNER JOIN dbo.stanice AS stanice_8 ON TeretnicaStavke.Izvozna = stanice_8.ID
    INNER JOIN planiranje.OP_Jobs j ON TeretnicaStavke.IDNajave = j.ID
    LEFT JOIN dbo.NHM ON NHM.ID = CASE WHEN j.Stanica2ID IS NOT NULL AND Teretnica.StanicaOd = j.Stanica2ID THEN j.NHM2 ELSE j.NHM1 END
    INNER JOIN dbo.Drzave AS drzavaOD ON RTRIM(stanice_5.Drzava) = RTRIM(drzavaOD.DrSifra)
    INNER JOIN dbo.Drzave AS drzavaDo ON RTRIM(stanice_6.Drzava) = RTRIM(drzavaDo.DrSifra)
    WHERE Teretnica.ID = @ID
    ORDER BY TeretnicaStavke.RB;
END
GO

IF COL_LENGTH(N'planiranje.tmpJobs', N'OpJobsID') IS NULL
    RAISERROR(N'Kolona planiranje.tmpJobs.OpJobsID nije dodata.', 16, 1);
ELSE IF OBJECT_ID(N'planiranje.OP_SelectTeretnicaJobs', N'P') IS NULL
    RAISERROR(N'Procedura planiranje.OP_SelectTeretnicaJobs nije napravljena.', 16, 1);
ELSE
    PRINT N'OP_090: planiranje.tmpJobs.OpJobsID i planiranje.OP_SelectTeretnicaJobs postoje.';
GO
