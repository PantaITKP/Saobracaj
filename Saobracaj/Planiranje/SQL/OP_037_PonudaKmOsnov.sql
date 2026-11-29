/* =====================================================================
   OP_037_PonudaKmOsnov.sql
   Izbor mrežnog ili komercijalnog km u ponudi (DORADA_KOMERCIJALNI_KM.md, odeljak 3).

   - planiranje.OP_PonudaStavka: KmOsnov (MREZNI / KOMERCIJALNI), KmKom1, KmKom2, KmKomIzvor.
     Km1, Km2 (mrežni) i KmZaCenu već postoje (OP_034). Postojeće stavke dobijaju KmOsnov = MREZNI,
     jer im je cena do sada računata po mrežnom km.
   - planiranje.OP_vPonudaStavka   pravi se ponovo, sa novim kolonama.
   - planiranje.OP_vPonudaSlicne   pravi se ponovo: Km je km na osnovu kog je nađena cena (KmZaCenu),
                                   uz KmOsnov, da pretraga po daljini poredi km iste osnove.
   - OP_Parametri: PONUDA_KOM_NAJBLIZA_MAX_KM (50 km). Stanica koja nije u DIUM dobija komercijalni km
     najbliže DIUM stanice po mreži (odluka korisnika 26.11.2026), ako je ta stanica najviše toliko daleko.
   - OP_Parametri: koeficijenti cene (odluka korisnika 26.11.2026): PONUDA_KOEF_PUNO_JEDAN_PRAVAC 2/3,
     PONUDA_KOEF_PUNO_PRAZNO 1, PONUDA_KOEF_PUNO_PUNO 4/3 (PONUDA_KOEF_PRAZNO_JEDAN_PRAVAC 1/2 je iz OP_034).

   - Može da se pokrene više puta. Pokreće se ručno, posle OP_034 i OP_036.
   - Ako se OP_034 pusti ponovo (ona pravi poglede bez novih kolona), posle nje pustiti i OP_037.
   - Ako se OP_037 pusti ponovo, posle nje pustiti i OP_043 (pogledi sa razdvojenim stavkama puno-prazno).
   - Broj: dorada predviđa OP_036, ali je OP_036 dobila komercijalna rastojanja (OP_035 je bio zauzet).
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
IF OBJECT_ID(N'planiranje.OP_PonudaStavka', N'U') IS NULL
    RAISERROR(N'Prvo pokrenuti OP_034_Ponude.sql.', 16, 1);
GO

/* 1. Kolone stavke ------------------------------------------------------ */
-- Podrazumevana vrednost popunjava postojeće redove sa MREZNI; program uvek upisuje izabranu osnovu.
IF COL_LENGTH(N'planiranje.OP_PonudaStavka', N'KmOsnov') IS NULL
    ALTER TABLE planiranje.OP_PonudaStavka ADD KmOsnov nvarchar(12) NOT NULL CONSTRAINT DF_OP_PonudaStavka_KmOsnov DEFAULT (N'MREZNI');
IF COL_LENGTH(N'planiranje.OP_PonudaStavka', N'KmKom1') IS NULL
    ALTER TABLE planiranje.OP_PonudaStavka ADD KmKom1 decimal(8,1) NULL;          -- komercijalni km, pravac 1
IF COL_LENGTH(N'planiranje.OP_PonudaStavka', N'KmKom2') IS NULL
    ALTER TABLE planiranje.OP_PonudaStavka ADD KmKom2 decimal(8,1) NULL;          -- komercijalni km, pravac 2
IF COL_LENGTH(N'planiranje.OP_PonudaStavka', N'KmKomIzvor') IS NULL
    ALTER TABLE planiranje.OP_PonudaStavka ADD KmKomIzvor nvarchar(20) NULL;      -- DIUM, MREZA_KOM ili RUCNO
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_PonudaStavka_KmOsnov')
    ALTER TABLE planiranje.OP_PonudaStavka ADD CONSTRAINT CK_OP_PonudaStavka_KmOsnov CHECK (KmOsnov IN (N'MREZNI', N'KOMERCIJALNI'));
-- Izvor komercijalnog km: DIUM; DIUM_NAJBLIZA (stanica van DIUM, važi najbliža DIUM stanica po mreži);
-- STP34 (ST 34 između DIUM stanica, gde se slaže sa DIUM); MREZA_KOM; RUCNO. Starija verzija ograničenja se zamenjuje.
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_PonudaStavka_KmKomIzvor' AND definition NOT LIKE N'%STP34%')
    ALTER TABLE planiranje.OP_PonudaStavka DROP CONSTRAINT CK_OP_PonudaStavka_KmKomIzvor;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_PonudaStavka_KmKomIzvor')
    ALTER TABLE planiranje.OP_PonudaStavka ADD CONSTRAINT CK_OP_PonudaStavka_KmKomIzvor
        CHECK (KmKomIzvor IS NULL OR KmKomIzvor IN (N'DIUM', N'DIUM_NAJBLIZA', N'STP34', N'MREZA_KOM', N'RUCNO'));
GO

/* 1a. Parametri (globalni, važe od 1.1.2000; postojeći red se ne menja) */
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri WHERE Kljuc = N'PONUDA_KOM_NAJBLIZA_MAX_KM')
    INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, VaziOd, Izvor, Opis)
    VALUES (N'PONUDA_KOM_NAJBLIZA_MAX_KM', 50, N'km', '20000101', N'RUCNO',
            N'Ponude: stanica van DIUM dobija komercijalni km najbliže DIUM stanice ako je ona najviše ovoliko km daleko po mreži');

-- Koeficijenti cene (odluka korisnika 26.11.2026): cena iz cenovnika važi za puno-prazno i prazno-puno (1/1);
-- jedan pravac puno 2/3, jedan pravac prazno 1/2 (već upisan u OP_034), puno-puno 4/3.
-- Trećine se upisuju na četiri decimale, a program ih računa kao tačne trećine.
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri WHERE Kljuc = N'PONUDA_KOEF_PUNO_JEDAN_PRAVAC')
    INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, VaziOd, Izvor, Opis)
    VALUES (N'PONUDA_KOEF_PUNO_JEDAN_PRAVAC', 0.6667, NULL, '20000101', N'RUCNO', N'Ponude: koeficijent cene za pun prevoz u jednom pravcu (2/3)');
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri WHERE Kljuc = N'PONUDA_KOEF_PUNO_PRAZNO')
    INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, VaziOd, Izvor, Opis)
    VALUES (N'PONUDA_KOEF_PUNO_PRAZNO', 1, NULL, '20000101', N'RUCNO', N'Ponude: koeficijent cene za dva pravca, puno-prazno ili prazno-puno (1/1)');
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri WHERE Kljuc = N'PONUDA_KOEF_PUNO_PUNO')
    INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, VaziOd, Izvor, Opis)
    VALUES (N'PONUDA_KOEF_PUNO_PUNO', 1.3333, NULL, '20000101', N'RUCNO', N'Ponude: koeficijent cene za dva pravca, puno-puno (4/3)');

SELECT N'Koeficijent drugačiji od odluke 26.11.2026 (nije menjan)' AS Provera, p.Kljuc, p.Vrednost, o.Vrednost AS Odluka, p.VaziOd
FROM planiranje.OP_Parametri p
JOIN (SELECT N'PONUDA_KOEF_PUNO_JEDAN_PRAVAC' AS Kljuc, CAST(0.6667 AS decimal(18,4)) AS Vrednost
      UNION ALL SELECT N'PONUDA_KOEF_PRAZNO_JEDAN_PRAVAC', 0.5
      UNION ALL SELECT N'PONUDA_KOEF_PUNO_PRAZNO', 1
      UNION ALL SELECT N'PONUDA_KOEF_PUNO_PUNO', 1.3333) o ON o.Kljuc = p.Kljuc
WHERE p.Vrednost <> o.Vrednost;
GO

/* 2. Pogledi ------------------------------------------------------------ */
IF OBJECT_ID(N'planiranje.OP_vPonudaSlicne', N'V') IS NOT NULL DROP VIEW planiranje.OP_vPonudaSlicne;
IF OBJECT_ID(N'planiranje.OP_vPonudaStavka', N'V') IS NOT NULL DROP VIEW planiranje.OP_vPonudaStavka;
GO
CREATE VIEW planiranje.OP_vPonudaStavka
AS
SELECT  s.ID, s.PonudaID, N'P-' + RIGHT(N'000' + CAST(p.ID AS nvarchar(10)), CASE WHEN p.ID > 9999 THEN LEN(CAST(p.ID AS nvarchar(10))) ELSE 4 END) AS BrojPonude,
        p.Datum, p.PlatilacID, p.PlatilacNaziv, p.Status AS StatusPonude,
        s.RB, s.Tip, s.Stanica1ID, s1.Naziv AS Stanica1, s.Stanica2ID, s2.Naziv AS Stanica2, s.Stanica3ID, s3.Naziv AS Stanica3,
        s.Km1, s.Km2, s.KmOsnov, s.KmKom1, s.KmKom2, s.KmKomIzvor,
        s.NHM, s.JeRID, s.MasaT, s.Pravac1Puno, s.Pravac2Puno, s.CenovnikID, s.KmZaCenu,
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

-- Slične ponude: naše stavke prevoza (nacrt i upisane) i stavke iz Larga, isti skup kolona.
-- Km je km na osnovu kog je nađena cena (KmZaCenu), a KmOsnov kaže koji je to km; Largo stavke nemaju ni jedno ni drugo.
-- Largo ponuda koja je upisana iz programa (faza 4) prikazuje se samo jednom, kao naša.
CREATE VIEW planiranje.OP_vPonudaSlicne
AS
SELECT  CAST(CASE WHEN s.StatusPonude = N'UPISANA' THEN N'UPISANA' ELSE N'NACRT' END AS nvarchar(10)) AS Izvor,
        CAST(s.BrojPonude AS nvarchar(20)) AS Ponuda,
        s.PonudaID, s.ID AS StavkaID, CAST(NULL AS int) AS LargoPonStPon,
        s.Datum, s.PlatilacID AS PartnerID, CAST(s.PlatilacNaziv AS nvarchar(100)) AS Partner,
        CAST(s.Stanica1 + ISNULL(N'-' + s.Stanica2, N'') + N'-' + s.Stanica3 AS nvarchar(200)) AS Relacija,
        CAST(s.KmZaCenu AS decimal(8,1)) AS Km, CAST(s.KmOsnov AS nvarchar(12)) AS KmOsnov,
        s.NHM, CAST(s.MasaT AS decimal(12,3)) AS Bruto, CAST(s.Cena AS decimal(14,2)) AS EUR, CAST(s.Valuta AS nvarchar(3)) AS Valuta
FROM    planiranje.OP_vPonudaStavka s
WHERE   s.Tip = N'PREVOZ' AND s.StatusPonude <> N'OTKAZANA'
UNION ALL
SELECT  N'LARGO', CAST(CAST(l.PonStPon AS nvarchar(12)) AS nvarchar(20)), NULL, NULL, l.PonStPon,
        l.Datum, l.PartnerID, l.Partner, CAST(l.Relacija AS nvarchar(200)), l.Km, CAST(NULL AS nvarchar(12)), l.NHM, l.Masa, l.Cena, l.Valuta
FROM    planiranje.OP_vPonudaLargo l
WHERE   NOT EXISTS (SELECT 1 FROM planiranje.OP_Ponuda p WHERE p.LargoPonStPon = l.PonStPon);
GO

PRINT N'OP_037 završena.';
GO

/* Poništavanje (ručno, po potrebi): pustiti OP_034 ponovo (pogledi bez novih kolona), pa

ALTER TABLE planiranje.OP_PonudaStavka DROP CONSTRAINT CK_OP_PonudaStavka_KmKomIzvor, CK_OP_PonudaStavka_KmOsnov, DF_OP_PonudaStavka_KmOsnov;
ALTER TABLE planiranje.OP_PonudaStavka DROP COLUMN KmOsnov, KmKom1, KmKom2, KmKomIzvor;
*/
