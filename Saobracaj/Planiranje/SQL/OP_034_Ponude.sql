/* =====================================================================
   OP_034_Ponude.sql
   Ponude kupcima (SPECIFIKACIJA_PONUDE.md, faza 1): cenovnik 2027 i predponude.

   - planiranje.OP_Cenovnik          zaglavlje cenovnika (JEFTINA ili RID, važi od).
   - planiranje.OP_CenovnikStavka    ćelija cenovnika: pojas km × bruto masa → cena 2027
                                     (kolona „10%“) i cena 2026 radi provere. NULL = rupa.
   - planiranje.OP_Ponuda            predponuda (nacrt), platilac iz dbo.Partnerji.
   - planiranje.OP_PonudaStavka      jedna masa jedne relacije ili jedna usluga.
   - planiranje.OP_PonudaJob         veza JOBS → stavka ponude (jedan Job, jedna stavka).
   - planiranje.OP_PonudaDogadjaj    evidencija promena ponude.
   - planiranje.OP_vPonudaStavka     stavke sa konačnom cenom, nazivima stanica i brojem Job-ova.
   - planiranje.OP_vPonudaArtikal    artikli iz dbo.MaticniPodatki (samo čitanje).
   - planiranje.OP_vPonudaLargo      stavke ponuda iz dbo.Ponudba / PonudbaPostav (samo čitanje),
                                     NHM iz napomene stavke, km nepoznat.
   - planiranje.OP_vPonudaSlicne     naše stavke prevoza i Largo stavke za pretragu sličnih ponuda.
   - OP_Parametri: PONUDA_KOEF_PRAZNO_JEDAN_PRAVAC (0,5) i PONUDA_KM_TOLERANCIJA (15 km).
     Koeficijenti PONUDA_KOEF_PUNO_PRAZNO i PONUDA_KOEF_PUNO_PUNO se NE upisuju dok korisnik
     ne potvrdi primere iz odeljka 5.3; do tada obračun vraća osnovnu cenu uz upozorenje.
     Kad se odluči, upisuju se na ekranu Parametri.

   - Pogledi nad Largo tabelama se prave samo ako te tabele postoje; inače su prazni.
     Skripta se može pustiti ponovo: pogledi se prave iznova, a tabele i podaci ostaju.
   - U dbo se ništa ne menja (Largo tabele se samo čitaju). Može da se pokrene više puta.
   - Pokreće se ručno, posle OP_033. Program (Cenovnik, Ponude) ne radi bez nje.
   - Broj: specifikacija predviđa OP_033, ali je OP_033_SerijePogon već zauzet.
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
    RAISERROR(N'Prvo pokrenuti OP_030_Jobs.sql (i ostale skripte do OP_033).', 16, 1);
GO

/* 1. Cenovnik --------------------------------------------------------- */
IF OBJECT_ID(N'planiranje.OP_Cenovnik', N'U') IS NULL
CREATE TABLE planiranje.OP_Cenovnik
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_Cenovnik PRIMARY KEY,
    Vrsta               nvarchar(10)   NOT NULL,      -- JEFTINA ili RID
    Godina              smallint       NOT NULL,
    VaziOd              date           NOT NULL,
    VaziDo              date           NULL,
    Valuta              char(3)        NOT NULL CONSTRAINT DF_OP_Cenovnik_Valuta DEFAULT ('EUR'),
    Izvor               nvarchar(200)  NULL,          -- ime Excel fajla i list
    Izmenio             nvarchar(50)   NOT NULL CONSTRAINT DF_OP_Cenovnik_Izmenio DEFAULT (SUSER_SNAME()),
    Izmenjeno           datetime2(0)   NOT NULL CONSTRAINT DF_OP_Cenovnik_Izmenjeno DEFAULT (SYSDATETIME()),
    RowVer              rowversion     NOT NULL,
    CONSTRAINT CK_OP_Cenovnik_Vrsta CHECK (Vrsta IN (N'JEFTINA', N'RID')),
    CONSTRAINT CK_OP_Cenovnik_Period CHECK (VaziDo IS NULL OR VaziDo >= VaziOd),
    CONSTRAINT UX_OP_Cenovnik_VrstaVaziOd UNIQUE (Vrsta, VaziOd)
);
GO

-- Cene imaju 4 decimale: ćelije cenovnika su računate (npr. 14.253,855), pa se čuvaju bez zaokruživanja.
IF OBJECT_ID(N'planiranje.OP_CenovnikStavka', N'U') IS NULL
CREATE TABLE planiranje.OP_CenovnikStavka
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_CenovnikStavka PRIMARY KEY,
    CenovnikID          int            NOT NULL CONSTRAINT FK_OP_CenovnikStavka_Cenovnik REFERENCES planiranje.OP_Cenovnik(ID),
    KmOd                int            NOT NULL,      -- „do 50“ = 0–50, „51-60“ = 51–60 …
    KmDo                int            NOT NULL,
    MasaT               int            NOT NULL,      -- 1200, 1600, 1800, 2000, 2200, 2400
    Cena                decimal(14,4)  NULL,          -- cena 2027 (kolona „10%“); NULL = nema cene (rupa)
    Cena2026            decimal(14,4)  NULL,          -- radi provere (+10 %)
    CONSTRAINT CK_OP_CenovnikStavka_Km CHECK (KmOd >= 0 AND KmDo >= KmOd),
    CONSTRAINT CK_OP_CenovnikStavka_Masa CHECK (MasaT > 0),
    CONSTRAINT UX_OP_CenovnikStavka UNIQUE (CenovnikID, KmOd, MasaT)
);
GO

/* 2. Predponuda ------------------------------------------------------- */
IF OBJECT_ID(N'planiranje.OP_Ponuda', N'U') IS NULL
CREATE TABLE planiranje.OP_Ponuda
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_Ponuda PRIMARY KEY,   -- broj za prikaz: P-0001
    Datum               date           NOT NULL,
    PlatilacID          int            NOT NULL,      -- dbo.Partnerji.PaSifra (bez FK, pravilo 3.6)
    PlatilacNaziv       nvarchar(100)  NOT NULL,      -- kopija naziva u trenutku pravljenja
    Status              nvarchar(20)   NOT NULL CONSTRAINT DF_OP_Ponuda_Status DEFAULT (N'NACRT'),
    Valuta              char(3)        NOT NULL CONSTRAINT DF_OP_Ponuda_Valuta DEFAULT ('EUR'),
    Napomena            nvarchar(500)  NULL,
    LargoPonStPon       int            NULL,          -- broj ponude u Largu posle upisa (faza 4)
    Izmenio             nvarchar(50)   NOT NULL CONSTRAINT DF_OP_Ponuda_Izmenio DEFAULT (SUSER_SNAME()),
    Izmenjeno           datetime2(0)   NOT NULL CONSTRAINT DF_OP_Ponuda_Izmenjeno DEFAULT (SYSDATETIME()),
    RowVer              rowversion     NOT NULL,
    CONSTRAINT CK_OP_Ponuda_Status CHECK (Status IN (N'NACRT', N'CEKA_ARTIKAL', N'SPREMNA', N'UPISANA', N'OTKAZANA'))
);
GO

IF OBJECT_ID(N'planiranje.OP_PonudaStavka', N'U') IS NULL
CREATE TABLE planiranje.OP_PonudaStavka
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_PonudaStavka PRIMARY KEY,
    PonudaID            int            NOT NULL CONSTRAINT FK_OP_PonudaStavka_Ponuda REFERENCES planiranje.OP_Ponuda(ID),
    RB                  int            NOT NULL,
    Tip                 nvarchar(10)   NOT NULL,      -- PREVOZ ili USLUGA
    Stanica1ID          int            NULL CONSTRAINT FK_OP_PonudaStavka_Stanica1 REFERENCES planiranje.OP_Stanice(ID),
    Stanica2ID          int            NULL CONSTRAINT FK_OP_PonudaStavka_Stanica2 REFERENCES planiranje.OP_Stanice(ID),
    Stanica3ID          int            NULL CONSTRAINT FK_OP_PonudaStavka_Stanica3 REFERENCES planiranje.OP_Stanice(ID),
    Km1                 decimal(8,1)   NULL,          -- stanica 1 → 2 (ili 1 → 3 bez stanice 2), po grafu
    Km2                 decimal(8,1)   NULL,          -- stanica 2 → 3
    NHM                 nvarchar(24)   NULL,          -- broj iz dbo.NHM (Broj)
    JeRID               bit            NOT NULL CONSTRAINT DF_OP_PonudaStavka_JeRID DEFAULT (0),
    MasaT               int            NOT NULL,      -- bruto masa koju je tražio klijent (0 za uslugu)
    Pravac1Puno         bit            NULL,
    Pravac2Puno         bit            NULL,          -- NULL kad nema pravca 2
    CenovnikID          int            NULL CONSTRAINT FK_OP_PonudaStavka_Cenovnik REFERENCES planiranje.OP_Cenovnik(ID),
    KmZaCenu            int            NULL,
    OsnovnaCena         decimal(12,2)  NULL,          -- posle interpolacije, pre koeficijenta
    Koeficijent         decimal(6,4)   NULL,
    CenaIzracunata      decimal(12,2)  NULL,          -- cele EUR
    CenaRucna           decimal(12,2)  NULL,
    RazlogRucne         nvarchar(200)  NULL,
    ObjasnjenjeCene     nvarchar(500)  NULL,
    ArtikalSifra        int            NULL,          -- dbo.MaticniPodatki
    ArtikalNaziv        nvarchar(100)  NULL,
    ArtikalStatus       nvarchar(12)   NOT NULL CONSTRAINT DF_OP_PonudaStavka_ArtikalStatus DEFAULT (N'NEMA'),
    Opis                nvarchar(200)  NULL,          -- za usluge
    LargoPonPPonZap     int            NULL,          -- ključ stavke u Largu posle upisa (faza 4)
    Izmenio             nvarchar(50)   NOT NULL CONSTRAINT DF_OP_PonudaStavka_Izmenio DEFAULT (SUSER_SNAME()),
    Izmenjeno           datetime2(0)   NOT NULL CONSTRAINT DF_OP_PonudaStavka_Izmenjeno DEFAULT (SYSDATETIME()),
    RowVer              rowversion     NOT NULL,
    CONSTRAINT CK_OP_PonudaStavka_Tip CHECK (Tip IN (N'PREVOZ', N'USLUGA')),
    CONSTRAINT CK_OP_PonudaStavka_ArtikalStatus CHECK (ArtikalStatus IN (N'NADJEN', N'NEMA', N'RUCNO')),
    CONSTRAINT CK_OP_PonudaStavka_Rucna CHECK (CenaRucna IS NULL OR LEN(RazlogRucne) > 0),
    CONSTRAINT CK_OP_PonudaStavka_Masa CHECK (MasaT >= 0),
    CONSTRAINT UX_OP_PonudaStavka_RB UNIQUE (PonudaID, RB)
);
GO

-- Brisanje Job-a briše i njegovu vezu sa stavkom.
IF OBJECT_ID(N'planiranje.OP_PonudaJob', N'U') IS NULL
CREATE TABLE planiranje.OP_PonudaJob
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_PonudaJob PRIMARY KEY,
    JobID               int            NOT NULL CONSTRAINT FK_OP_PonudaJob_Job REFERENCES planiranje.OP_Jobs(ID) ON DELETE CASCADE,
    PonudaStavkaID      int            NOT NULL CONSTRAINT FK_OP_PonudaJob_Stavka REFERENCES planiranje.OP_PonudaStavka(ID),
    Izmenio             nvarchar(50)   NOT NULL CONSTRAINT DF_OP_PonudaJob_Izmenio DEFAULT (SUSER_SNAME()),
    Izmenjeno           datetime2(0)   NOT NULL CONSTRAINT DF_OP_PonudaJob_Izmenjeno DEFAULT (SYSDATETIME()),
    CONSTRAINT UX_OP_PonudaJob_Job UNIQUE (JobID)
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.OP_PonudaJob') AND name = N'IX_OP_PonudaJob_Stavka')
    CREATE INDEX IX_OP_PonudaJob_Stavka ON planiranje.OP_PonudaJob (PonudaStavkaID);
GO

IF OBJECT_ID(N'planiranje.OP_PonudaDogadjaj', N'U') IS NULL
CREATE TABLE planiranje.OP_PonudaDogadjaj
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_PonudaDogadjaj PRIMARY KEY,
    PonudaID            int            NOT NULL CONSTRAINT FK_OP_PonudaDogadjaj_Ponuda REFERENCES planiranje.OP_Ponuda(ID),
    StavkaID            int            NULL,
    Vrsta               nvarchar(30)   NOT NULL,
    Opis                nvarchar(500)  NULL,
    Json                nvarchar(max)  NULL,
    Korisnik            nvarchar(50)   NOT NULL,
    Vreme               datetime2(0)   NOT NULL CONSTRAINT DF_OP_PonudaDogadjaj_Vreme DEFAULT (SYSDATETIME()),
    CONSTRAINT CK_OP_PonudaDogadjaj_Vrsta CHECK (Vrsta IN (N'NACRT_NAPRAVLJEN', N'STAVKA_IZMENJENA', N'RUCNA_CENA', N'ARTIKAL_DODELJEN',
        N'KOMERCIJALISTA_OBAVESTEN', N'JOB_VEZAN', N'UPISANA_U_LARGO', N'PONUDA_IZMENJENA', N'PONUDA_OTKAZANA'))
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.OP_PonudaDogadjaj') AND name = N'IX_OP_PonudaDogadjaj_Ponuda')
    CREATE INDEX IX_OP_PonudaDogadjaj_Ponuda ON planiranje.OP_PonudaDogadjaj (PonudaID, Vreme);
GO

/* 3. Parametri (globalni, važe od 1.1.2000; postojeći red se ne menja) */
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri WHERE Kljuc = N'PONUDA_KOEF_PRAZNO_JEDAN_PRAVAC')
    INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, VaziOd, Izvor, Opis)
    VALUES (N'PONUDA_KOEF_PRAZNO_JEDAN_PRAVAC', 0.5, NULL, '20000101', N'RUCNO', N'Ponude: koeficijent cene za prazan prevoz u jednom pravcu');
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri WHERE Kljuc = N'PONUDA_KM_TOLERANCIJA')
    INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, VaziOd, Izvor, Opis)
    VALUES (N'PONUDA_KM_TOLERANCIJA', 15, N'km', '20000101', N'RUCNO', N'Ponude: početni opseg „Daljina“ u pretrazi sličnih ponuda (± km)');
GO

/* 4. Pogled stavki ---------------------------------------------------- */
IF OBJECT_ID(N'planiranje.OP_vPonudaStavka', N'V') IS NOT NULL
    DROP VIEW planiranje.OP_vPonudaStavka;
GO
CREATE VIEW planiranje.OP_vPonudaStavka
AS
SELECT  s.ID, s.PonudaID, N'P-' + RIGHT(N'000' + CAST(p.ID AS nvarchar(10)), CASE WHEN p.ID > 9999 THEN LEN(CAST(p.ID AS nvarchar(10))) ELSE 4 END) AS BrojPonude,
        p.Datum, p.PlatilacID, p.PlatilacNaziv, p.Status AS StatusPonude,
        s.RB, s.Tip, s.Stanica1ID, s1.Naziv AS Stanica1, s.Stanica2ID, s2.Naziv AS Stanica2, s.Stanica3ID, s3.Naziv AS Stanica3,
        s.Km1, s.Km2, s.NHM, s.JeRID, s.MasaT, s.Pravac1Puno, s.Pravac2Puno, s.CenovnikID, s.KmZaCenu,
        s.OsnovnaCena, s.Koeficijent, s.CenaIzracunata, s.CenaRucna, s.RazlogRucne,
        COALESCE(s.CenaRucna, s.CenaIzracunata) AS Cena, p.Valuta,
        s.ObjasnjenjeCene, s.ArtikalSifra, s.ArtikalNaziv, s.ArtikalStatus, s.Opis, s.LargoPonPPonZap,
        (SELECT COUNT(*) FROM planiranje.OP_PonudaJob j WHERE j.PonudaStavkaID = s.ID) AS BrojJobova,
        s.Izmenio, s.Izmenjeno
FROM    planiranje.OP_PonudaStavka s
JOIN    planiranje.OP_Ponuda p ON p.ID = s.PonudaID
LEFT JOIN planiranje.OP_Stanice s1 ON s1.ID = s.Stanica1ID
LEFT JOIN planiranje.OP_Stanice s2 ON s2.ID = s.Stanica2ID
LEFT JOIN planiranje.OP_Stanice s3 ON s3.ID = s.Stanica3ID;
GO

/* 5. Pogledi nad Largo tabelama (samo čitanje) -----------------------
   Prave se nad dbo.MaticniPodatki, dbo.Ponudba, dbo.PonudbaPostav i dbo.Partnerji ako postoje;
   na bazi bez njih (probne kopije) pogled je prazan, sa istim kolonama, da program radi. */
IF OBJECT_ID(N'planiranje.OP_vPonudaSlicne', N'V') IS NOT NULL DROP VIEW planiranje.OP_vPonudaSlicne;
IF OBJECT_ID(N'planiranje.OP_vPonudaLargo', N'V') IS NOT NULL DROP VIEW planiranje.OP_vPonudaLargo;
IF OBJECT_ID(N'planiranje.OP_vPonudaArtikal', N'V') IS NOT NULL DROP VIEW planiranje.OP_vPonudaArtikal;
GO

-- Artikli (dbo.MaticniPodatki): za prevoz naziv opisuje rutu „S1-S2-S3“; normalizacija naziva je u programu.
-- Largo objekti mogu biti tabele, pogledi ili sinonimi, pa se tip ne proverava.
IF OBJECT_ID(N'dbo.MaticniPodatki') IS NOT NULL
    EXEC (N'CREATE VIEW planiranje.OP_vPonudaArtikal
AS
SELECT  m.MpSifra AS Sifra,
        CAST(RTRIM(m.MpNaziv) AS nvarchar(35)) COLLATE DATABASE_DEFAULT AS Naziv,
        CAST(RTRIM(m.MpDoNaziv) AS nvarchar(60)) COLLATE DATABASE_DEFAULT AS DoNaziv,
        CAST(m.MpStatus AS int) AS Status
FROM    dbo.MaticniPodatki m');
ELSE
    EXEC (N'CREATE VIEW planiranje.OP_vPonudaArtikal
AS
SELECT CAST(NULL AS int) AS Sifra, CAST(NULL AS nvarchar(35)) AS Naziv, CAST(NULL AS nvarchar(60)) AS DoNaziv, CAST(NULL AS int) AS Status
WHERE 1 = 0');
GO

-- Stavke ponuda iz Larga. NHM je broj iz napomene stavke posle reči „NHM“ („NHM: 2810“, „NHM 2810 00“, „NHM-2810“);
-- razmaci, tačke, crte i dvotačka između cifara se izbacuju. Km se iz Larga ne zna.
IF OBJECT_ID(N'dbo.Ponudba') IS NOT NULL AND OBJECT_ID(N'dbo.PonudbaPostav') IS NOT NULL AND OBJECT_ID(N'dbo.Partnerji') IS NOT NULL
    EXEC (N'CREATE VIEW planiranje.OP_vPonudaLargo
AS
SELECT  p.PonStPon AS PonStPon,
        CAST(p.PonDatPon AS date) AS Datum,
        p.PonPart AS PartnerID,
        CAST(COALESCE(RTRIM(pa.PaNaziv), RTRIM(p.PonNaziv)) AS nvarchar(100)) COLLATE DATABASE_DEFAULT AS Partner,
        CAST(RTRIM(p.PonStatus) AS nvarchar(2)) COLLATE DATABASE_DEFAULT AS Status,
        s.PonPPonZap AS StavkaZap,
        s.PonPStPos AS RB,
        s.PonPSifra AS ArtikalSifra,
        CAST(RTRIM(s.PonPNaziv) AS nvarchar(70)) COLLATE DATABASE_DEFAULT AS Relacija,
        CAST(s.PonPKol2 AS decimal(12,3)) AS Masa,
        CAST(s.PonPCenaEM AS decimal(14,2)) AS Cena,
        CAST(RTRIM(p.PonValutaCene) AS nvarchar(3)) COLLATE DATABASE_DEFAULT AS Valuta,
        CAST(CASE WHEN n.i > 0 THEN NULLIF(LEFT(x.r, PATINDEX(N''%[^0-9]%'', x.r + N''x'') - 1), N'''') END AS nvarchar(24)) COLLATE DATABASE_DEFAULT AS NHM,
        CAST(NULL AS decimal(8,1)) AS Km,
        CAST(RTRIM(s.PonPOpomba) AS nvarchar(255)) COLLATE DATABASE_DEFAULT AS Napomena
FROM    dbo.Ponudba p
JOIN    dbo.PonudbaPostav s ON s.PonPStPon = p.PonStPon
LEFT JOIN dbo.Partnerji pa ON pa.PaSifra = p.PonPart
CROSS APPLY (SELECT CAST(ISNULL(s.PonPOpomba, '''') AS nvarchar(255)) AS t) o
CROSS APPLY (SELECT PATINDEX(N''%NHM%'', o.t) AS i) n
CROSS APPLY (SELECT REPLACE(REPLACE(REPLACE(REPLACE(SUBSTRING(o.t, n.i + 3, 60), N'':'', N''''), N''-'', N''''), N''.'', N''''), N'' '', N'''') AS r) x');
ELSE
    EXEC (N'CREATE VIEW planiranje.OP_vPonudaLargo
AS
SELECT CAST(NULL AS int) AS PonStPon, CAST(NULL AS date) AS Datum, CAST(NULL AS int) AS PartnerID, CAST(NULL AS nvarchar(100)) AS Partner,
       CAST(NULL AS nvarchar(2)) AS Status, CAST(NULL AS int) AS StavkaZap, CAST(NULL AS int) AS RB, CAST(NULL AS int) AS ArtikalSifra,
       CAST(NULL AS nvarchar(70)) AS Relacija, CAST(NULL AS decimal(12,3)) AS Masa, CAST(NULL AS decimal(14,2)) AS Cena,
       CAST(NULL AS nvarchar(3)) AS Valuta, CAST(NULL AS nvarchar(24)) AS NHM, CAST(NULL AS decimal(8,1)) AS Km, CAST(NULL AS nvarchar(255)) AS Napomena
WHERE 1 = 0');
GO

-- Slične ponude: naše stavke prevoza (nacrt i upisane) i stavke iz Larga, isti skup kolona.
-- Largo ponuda koja je upisana iz programa (faza 4) prikazuje se samo jednom, kao naša.
CREATE VIEW planiranje.OP_vPonudaSlicne
AS
SELECT  CAST(CASE WHEN s.StatusPonude = N'UPISANA' THEN N'UPISANA' ELSE N'NACRT' END AS nvarchar(10)) AS Izvor,
        CAST(s.BrojPonude AS nvarchar(20)) AS Ponuda,
        s.PonudaID, s.ID AS StavkaID, CAST(NULL AS int) AS LargoPonStPon,
        s.Datum, s.PlatilacID AS PartnerID, CAST(s.PlatilacNaziv AS nvarchar(100)) AS Partner,
        CAST(s.Stanica1 + ISNULL(N'-' + s.Stanica2, N'') + N'-' + s.Stanica3 AS nvarchar(200)) AS Relacija,
        s.Km1 AS Km, s.NHM, CAST(s.MasaT AS decimal(12,3)) AS Bruto, CAST(s.Cena AS decimal(14,2)) AS EUR, CAST(s.Valuta AS nvarchar(3)) AS Valuta
FROM    planiranje.OP_vPonudaStavka s
WHERE   s.Tip = N'PREVOZ' AND s.StatusPonude <> N'OTKAZANA'
UNION ALL
SELECT  N'LARGO', CAST(CAST(l.PonStPon AS nvarchar(12)) AS nvarchar(20)), NULL, NULL, l.PonStPon,
        l.Datum, l.PartnerID, l.Partner, CAST(l.Relacija AS nvarchar(200)), l.Km, l.NHM, l.Masa, l.Cena, l.Valuta
FROM    planiranje.OP_vPonudaLargo l
WHERE   NOT EXISTS (SELECT 1 FROM planiranje.OP_Ponuda p WHERE p.LargoPonStPon = l.PonStPon);
GO

PRINT N'OP_034 završena.';
GO

/* Poništavanje (ručno, po potrebi; briše i podatke):

DROP VIEW planiranje.OP_vPonudaSlicne;
DROP VIEW planiranje.OP_vPonudaLargo;
DROP VIEW planiranje.OP_vPonudaArtikal;
DROP VIEW planiranje.OP_vPonudaStavka;
DROP TABLE planiranje.OP_PonudaDogadjaj;
DROP TABLE planiranje.OP_PonudaJob;
DROP TABLE planiranje.OP_PonudaStavka;
DROP TABLE planiranje.OP_Ponuda;
DROP TABLE planiranje.OP_CenovnikStavka;
DROP TABLE planiranje.OP_Cenovnik;
DELETE planiranje.OP_Parametri WHERE Kljuc LIKE N'PONUDA[_]%';
*/
