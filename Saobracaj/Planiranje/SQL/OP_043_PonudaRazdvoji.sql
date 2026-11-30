/* OP_043_PonudaRazdvoji.sql: pravilo cene koje je korisnik doneo 28.11.2026. Idempotentna, nivo kompatibilnosti 80.
   - Jedan pravac prazno: 1/2 cene za 1600 t (masa iz parametra PONUDA_MASA_PRAZNO_T), a ne za unetu tonažu.
     Parametri važe od 2000-01-01, a program i bez parametra uzima 1600 t: pravilo važi i za starije predponude kad se ponovo računaju.
   - Dva pravca puno-prazno ili prazno-puno uz čekiranje „Razdvoji“: svaka masa daje dve stavke, pun pravac 2/3
     (PONUDA_KOEF_RAZDVOJENO_PUNO), prazan 1/3 (PONUDA_KOEF_RAZDVOJENO_PRAZNO). To su udeli koeficijenta puno-prazno
     (PONUDA_KOEF_PUNO_PRAZNO, OP_037), pa zbir udela mora biti 1; program prazan deo računa kao celu cenu minus pun deo.
   - OP_PonudaStavka.RazdvojeniPravac: 1 ili 2 kod razdvojene stavke, NULL inače. Razdvojena stavka je samo prevoz
     u dva pravca kad je jedan pun a drugi prazan; jedna ponuda ima najviše jedan deo po masi i pravcu.
   - Broj u pogledu je „L-0001“ (Lead, od 30.11.2026; ranije „P-0001“): ako je skripta puštena ranije, pustiti je ponovo.
   - Pogledi OP_vPonudaStavka (nova kolona RazdvojeniPravac) i OP_vPonudaSlicne (razdvojena stavka je jedan red sa zbirom
     oba dela) prave se ponovo. Pokreće se posle OP_037; ako se OP_034 ili OP_037 puste ponovo, posle njih pustiti i OP_043. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
GO

/* 1. Kolona, ograničenje i jedinstvenost ------------------------------- */
IF COL_LENGTH(N'planiranje.OP_PonudaStavka', N'RazdvojeniPravac') IS NULL
    ALTER TABLE planiranje.OP_PonudaStavka ADD RazdvojeniPravac tinyint NULL;
GO
-- Prva verzija ograničenja proveravala je samo 1 ili 2; zamenjuje se strožom.
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_PonudaStavka_Razdvojeni' AND definition NOT LIKE N'%Pravac2Puno%')
    ALTER TABLE planiranje.OP_PonudaStavka DROP CONSTRAINT CK_OP_PonudaStavka_Razdvojeni;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_PonudaStavka_Razdvojeni')
    ALTER TABLE planiranje.OP_PonudaStavka ADD CONSTRAINT CK_OP_PonudaStavka_Razdvojeni CHECK
        (RazdvojeniPravac IS NULL OR (RazdvojeniPravac IN (1, 2) AND Tip = N'PREVOZ' AND Stanica2ID IS NOT NULL
         AND Pravac1Puno IS NOT NULL AND Pravac2Puno IS NOT NULL AND Pravac1Puno <> Pravac2Puno));
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_OP_PonudaStavka_Razdvojeni' AND object_id = OBJECT_ID(N'planiranje.OP_PonudaStavka'))
    CREATE UNIQUE INDEX UX_OP_PonudaStavka_Razdvojeni ON planiranje.OP_PonudaStavka(PonudaID, MasaT, RazdvojeniPravac) WHERE RazdvojeniPravac IS NOT NULL;
GO

/* 2. Parametri ------------------------------------------------------------ */
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri WHERE Kljuc = N'PONUDA_MASA_PRAZNO_T')
    INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, VaziOd, Izvor, Opis)
    VALUES (N'PONUDA_MASA_PRAZNO_T', 1600, N't', '20000101', N'RUCNO', N'Ponude: prazno u jednom pravcu se računa po ceni za ovu masu, a ne po brutu');
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri WHERE Kljuc = N'PONUDA_KOEF_RAZDVOJENO_PUNO')
    INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, VaziOd, Izvor, Opis)
    VALUES (N'PONUDA_KOEF_RAZDVOJENO_PUNO', 0.6667, NULL, '20000101', N'RUCNO', N'Ponude: razdvojeno puno-prazno, udeo punog pravca u ceni puno-prazno (2/3)');
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri WHERE Kljuc = N'PONUDA_KOEF_RAZDVOJENO_PRAZNO')
    INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, VaziOd, Izvor, Opis)
    VALUES (N'PONUDA_KOEF_RAZDVOJENO_PRAZNO', 0.3333, NULL, '20000101', N'RUCNO', N'Ponude: razdvojeno puno-prazno, udeo praznog pravca u ceni puno-prazno (1/3)');

-- Opisi iz prve verzije skripte (vrednosti se ne diraju).
UPDATE planiranje.OP_Parametri SET Opis = N'Ponude: prazno u jednom pravcu se računa po ceni za ovu masu, a ne po brutu'
WHERE Kljuc = N'PONUDA_MASA_PRAZNO_T' AND Opis = N'Ponude: prazno u jednom pravcu se računa po ceni za ovu masu (1/2 cene za 1600 t)';
UPDATE planiranje.OP_Parametri SET Opis = N'Ponude: razdvojeno puno-prazno, udeo punog pravca u ceni puno-prazno (2/3)'
WHERE Kljuc = N'PONUDA_KOEF_RAZDVOJENO_PUNO' AND Opis = N'Ponude: razdvojeno puno-prazno, deo za pun pravac (2/3)';
UPDATE planiranje.OP_Parametri SET Opis = N'Ponude: razdvojeno puno-prazno, udeo praznog pravca u ceni puno-prazno (1/3)'
WHERE Kljuc = N'PONUDA_KOEF_RAZDVOJENO_PRAZNO' AND Opis = N'Ponude: razdvojeno puno-prazno, deo za prazan pravac (1/3)';
GO

/* 3. Pogledi (isti kao u OP_037, uz razdvojene stavke) ------------------ */
IF OBJECT_ID(N'planiranje.OP_vPonudaSlicne', N'V') IS NOT NULL DROP VIEW planiranje.OP_vPonudaSlicne;
IF OBJECT_ID(N'planiranje.OP_vPonudaStavka', N'V') IS NOT NULL DROP VIEW planiranje.OP_vPonudaStavka;
GO
CREATE VIEW planiranje.OP_vPonudaStavka
AS
SELECT  s.ID, s.PonudaID, N'L-' + RIGHT(N'000' + CAST(p.ID AS nvarchar(10)), CASE WHEN p.ID > 9999 THEN LEN(CAST(p.ID AS nvarchar(10))) ELSE 4 END) AS BrojPonude,
        p.Datum, p.PlatilacID, p.PlatilacNaziv, p.Status AS StatusPonude,
        s.RB, s.Tip, s.Stanica1ID, s1.Naziv AS Stanica1, s.Stanica2ID, s2.Naziv AS Stanica2, s.Stanica3ID, s3.Naziv AS Stanica3,
        s.Km1, s.Km2, s.KmOsnov, s.KmKom1, s.KmKom2, s.KmKomIzvor,
        s.NHM, s.JeRID, s.MasaT, s.Pravac1Puno, s.Pravac2Puno, s.RazdvojeniPravac, s.CenovnikID, s.KmZaCenu,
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
-- Razdvojena stavka je jedan red (prvi deo) sa zbirom oba dela, jer deo nije cena prevoza; kad jedan deo nema cenu, ni zbira nema.
CREATE VIEW planiranje.OP_vPonudaSlicne
AS
SELECT  CAST(CASE WHEN s.StatusPonude = N'UPISANA' THEN N'UPISANA' ELSE N'NACRT' END AS nvarchar(10)) AS Izvor,
        CAST(s.BrojPonude AS nvarchar(20)) AS Ponuda,
        s.PonudaID, s.ID AS StavkaID, CAST(NULL AS int) AS LargoPonStPon,
        s.Datum, s.PlatilacID AS PartnerID, CAST(s.PlatilacNaziv AS nvarchar(100)) AS Partner,
        CAST(s.Stanica1 + ISNULL(N'-' + s.Stanica2, N'') + N'-' + s.Stanica3 AS nvarchar(200)) AS Relacija,
        CAST(s.KmZaCenu AS decimal(8,1)) AS Km, CAST(s.KmOsnov AS nvarchar(12)) AS KmOsnov,
        s.NHM, CAST(s.MasaT AS decimal(12,3)) AS Bruto,
        CAST(CASE WHEN s.RazdvojeniPravac IS NULL THEN s.Cena ELSE d.Cena END AS decimal(14,2)) AS EUR, CAST(s.Valuta AS nvarchar(3)) AS Valuta
FROM    planiranje.OP_vPonudaStavka s
LEFT JOIN (SELECT x.PonudaID, x.MasaT, MIN(x.RazdvojeniPravac) AS PrviPravac,
                  CASE WHEN SUM(CASE WHEN COALESCE(x.CenaRucna, x.CenaIzracunata) IS NULL THEN 1 ELSE 0 END) = 0
                       THEN SUM(COALESCE(x.CenaRucna, x.CenaIzracunata, 0)) END AS Cena
           FROM   planiranje.OP_PonudaStavka x
           WHERE  x.Tip = N'PREVOZ' AND x.RazdvojeniPravac IS NOT NULL
           GROUP BY x.PonudaID, x.MasaT) d ON s.RazdvojeniPravac IS NOT NULL AND d.PonudaID = s.PonudaID AND d.MasaT = s.MasaT
WHERE   s.Tip = N'PREVOZ' AND s.StatusPonude <> N'OTKAZANA'
  AND   (s.RazdvojeniPravac IS NULL OR s.RazdvojeniPravac = d.PrviPravac)
UNION ALL
SELECT  N'LARGO', CAST(CAST(l.PonStPon AS nvarchar(12)) AS nvarchar(20)), NULL, NULL, l.PonStPon,
        l.Datum, l.PartnerID, l.Partner, CAST(l.Relacija AS nvarchar(200)), l.Km, CAST(NULL AS nvarchar(12)), l.NHM, l.Masa, l.Cena, l.Valuta
FROM    planiranje.OP_vPonudaLargo l
WHERE   NOT EXISTS (SELECT 1 FROM planiranje.OP_Ponuda p WHERE p.LargoPonStPon = l.PonStPon);
GO

/* 4. Provera --------------------------------------------------------------- */
SELECT N'Parametri cene (OP_043)' AS Provera, Kljuc, Vrednost, VaziOd
FROM planiranje.OP_Parametri WHERE Kljuc IN (N'PONUDA_MASA_PRAZNO_T', N'PONUDA_KOEF_RAZDVOJENO_PUNO', N'PONUDA_KOEF_RAZDVOJENO_PRAZNO', N'PONUDA_KOEF_PRAZNO_JEDAN_PRAVAC')
ORDER BY Kljuc;

-- Skripta ne menja vrednost parametra koji već postoji; ovde se vidi ako se razlikuje od odluke.
SELECT N'Parametar drugačiji od odluke 28.11.2026 (nije menjan)' AS Provera, p.Kljuc, p.Vrednost, o.Vrednost AS Odluka, p.VaziOd
FROM planiranje.OP_Parametri p
JOIN (SELECT N'PONUDA_MASA_PRAZNO_T' AS Kljuc, CAST(1600 AS decimal(18,4)) AS Vrednost
      UNION ALL SELECT N'PONUDA_KOEF_RAZDVOJENO_PUNO', 0.6667
      UNION ALL SELECT N'PONUDA_KOEF_RAZDVOJENO_PRAZNO', 0.3333
      UNION ALL SELECT N'PONUDA_KOEF_PRAZNO_JEDAN_PRAVAC', 0.5) o ON o.Kljuc = p.Kljuc
WHERE p.Vrednost <> o.Vrednost;

-- Udeli su trećine na četiri decimale; zbir 0,6667 + 0,3333 = 1. Drugi zbir znači da delovi ne daju cenu cele stavke.
SELECT N'Zbir udela razdvojenog puno-prazno nije 1' AS Provera, pu.Vrednost AS Puno, pr.Vrednost AS Prazno
FROM       (SELECT TOP 1 Vrednost FROM planiranje.OP_Parametri WHERE Kljuc = N'PONUDA_KOEF_RAZDVOJENO_PUNO'   AND StanicaID IS NULL ORDER BY VaziOd DESC) pu
CROSS JOIN (SELECT TOP 1 Vrednost FROM planiranje.OP_Parametri WHERE Kljuc = N'PONUDA_KOEF_RAZDVOJENO_PRAZNO' AND StanicaID IS NULL ORDER BY VaziOd DESC) pr
WHERE ABS(pu.Vrednost + pr.Vrednost - 1) > 0.0002;
GO

PRINT N'OP_043 završena.';
GO

/* Poništavanje (ručno, po potrebi): pustiti OP_037 ponovo (pogledi bez razdvojenih stavki), pa

DROP INDEX UX_OP_PonudaStavka_Razdvojeni ON planiranje.OP_PonudaStavka;
ALTER TABLE planiranje.OP_PonudaStavka DROP CONSTRAINT CK_OP_PonudaStavka_Razdvojeni;
ALTER TABLE planiranje.OP_PonudaStavka DROP COLUMN RazdvojeniPravac;
DELETE planiranje.OP_Parametri WHERE Kljuc IN (N'PONUDA_MASA_PRAZNO_T', N'PONUDA_KOEF_RAZDVOJENO_PUNO', N'PONUDA_KOEF_RAZDVOJENO_PRAZNO');
*/
