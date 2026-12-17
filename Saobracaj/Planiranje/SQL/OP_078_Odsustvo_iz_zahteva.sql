/* =====================================================================
   OP_078_Odsustvo_iz_zahteva.sql
   Mobile 010: odobren zahtev za slobodan dan / godišnji odmor (dbo.EvidencijaZahteva) je pravo odsustvo u planiranju.

   Saobracaj pri odobrenju upisuje red u planiranje.OP_Odsustvo (TurnusPlanRepo.UpisiOdobrenZahtev, isti put kao ručni unos,
   istorija UNOS) sa Napomena = „Zahtev #<EvidencijaZahteva.ID>“ (veza sa zahtevom). Ova skripta menja samo dva pogleda da se isto
   odsustvo ne prikazuje dvaput:

   1. planiranje.OP_vOdsustvo (telefon, web, Osoblje, gantogram; kolone iste: DeSifra, Vrsta, Od, Do, Napomena, Izvor):
      red iz OP_Odsustvo vezan za zahtev („Zahtev #N“) se NE prikazuje
        a) kada kadrovska već ima DOPUST istog radnika koji se preklapa sa tim danima (isti godišnji unet kao DopustStavke), ili
        b) kada zahtev N tog radnika više nije odobren (Status <> 2) – promenjena odluka.
      Ostali redovi (ručna odsustva, BOLOVANJE, DOPUST) su isti kao pre.
   2. planiranje.OP_vOdsustvoPlan (generator, preračun, usklađivanje, OP_fOdsustvoKod / OP_fOdsustvoTekst):
      - PLANIRANJE: isto pravilo kao 1 (DOPUST kao u ovom pogledu: StatusGodmora <> 5, popunjeni datumi);
      - ZAHTEV: zahtev za koji postoji vezan red u OP_Odsustvo se ne prikazuje (odsustvo je već PLANIRANJE).
      Ostali izvori (BOLOVANJE, DOPUST, SLAVA) su isti kao pre.
   Preklapanje sa DOPUST-om gleda ceo red (kao postojeće pravilo za izvor ZAHTEV iz OP_065): ako kadrovska pokrije bar jedan dan,
   prikazuje se DOPUST.

   Rezervna kopija: definicije oba pogleda pre izmene idu u planiranje.bkp_OP078_Pogledi (Pogled, Definicija, Sacuvano, Korisnik)
   u istoj transakciji; povratak = ALTER VIEW iz te tabele ili iz komentara „STARE DEFINICIJE“ na kraju ove skripte.

   Provere (sve moraju da prođu, inače ROLLBACK):
   - broj redova i kontrolni zbir oba pogleda bez vezanih redova pre = posle (nijedan postojeći red ne nestaje);
   - broj DOPUST redova i redova po radniku (radnici bez vezanih redova) pre = posle;
   - proba u tački čuvanja (SAVE TRANSACTION, vraća se pre kraja; upisuje samo za 298):
       T1 „Zahtev #6382“ (odobren) 12.–14.01.2027 → OP_vOdsustvo jednom, OP_vOdsustvoPlan jednom (PLANIRANJE), ZAHTEV 6382 se ne vidi;
       T2 „Zahtev #6382“ na datumima postojećeg DOPUST-a radnika 298 → ne vidi se ni u jednom pogledu, DOPUST ostaje;
       T3 „Zahtev #6384“ (odbijen) → ne vidi se ni u jednom pogledu.
   Tabele se ne menjaju (dbo samo čitanje). Može da se pokrene više puta.

   Pravila: SQL Server 2008 R2, nivo kompatibilnosti 80. Bez DROP TABLE i bez brisanja podataka.
   Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_078_Odsustvo_iz_zahteva.sql [-Potvrdi]  (0 = proba / ROLLBACK, 1 = COMMIT).
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ARITHABORT ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI   (@Commit: 0 = proba / ROLLBACK, 1 = COMMIT)
GO
DECLARE @Commit bit;
SELECT @Commit = Potvrdi FROM #Cfg;

DECLARE @n int, @m int, @greske int, @poruka nvarchar(2048), @sql nvarchar(max);
SET @greske = 0;

PRINT N'=== OP_078 | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';

IF OBJECT_ID(N'planiranje.OP_vOdsustvo', N'V') IS NULL
   OR OBJECT_ID(N'planiranje.OP_vOdsustvoPlan', N'V') IS NULL
   OR COL_LENGTH(N'planiranje.OP_vOdsustvoPlan', N'Potvrdjeno') IS NULL
   OR OBJECT_ID(N'planiranje.OP_Odsustvo', N'U') IS NULL
   OR OBJECT_ID(N'dbo.EvidencijaZahteva', N'U') IS NULL
   OR OBJECT_ID(N'dbo.DopustStavke', N'U') IS NULL
BEGIN
    RAISERROR(N'OP_078: nedostaju pogledi odsustava (OP_001 / OP_064 / OP_065 / OP_068) ili dbo tabele. Ništa nije menjano.', 16, 1);
    RETURN;
END

CREATE TABLE #Broj (Faza nvarchar(10) NOT NULL, Tabela nvarchar(80) NOT NULL, Redova int NULL, Kontrola int NULL);
CREATE TABLE #Radnik (Faza nvarchar(10) NOT NULL, Pogled nvarchar(20) NOT NULL, DeSifra int NOT NULL, Redova int NOT NULL);
CREATE TABLE #Vezani (DeSifra int NOT NULL);

BEGIN TRY
    BEGIN TRANSACTION;

    /* ---------- Rezervna kopija definicija ---------- */
    IF OBJECT_ID(N'planiranje.bkp_OP078_Pogledi', N'U') IS NULL
        EXEC (N'CREATE TABLE planiranje.bkp_OP078_Pogledi (ID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_bkp_OP078_Pogledi PRIMARY KEY,
                 Pogled sysname NOT NULL, Definicija nvarchar(max) NOT NULL, Sacuvano datetime NOT NULL CONSTRAINT DF_bkp_OP078_Pogledi_Sacuvano DEFAULT (GETDATE()),
                 Korisnik nvarchar(128) NOT NULL CONSTRAINT DF_bkp_OP078_Pogledi_Korisnik DEFAULT (SUSER_SNAME()))');
    EXEC (N'INSERT planiranje.bkp_OP078_Pogledi (Pogled, Definicija)
            SELECT N''planiranje.OP_vOdsustvo'', OBJECT_DEFINITION(OBJECT_ID(N''planiranje.OP_vOdsustvo''))
            UNION ALL SELECT N''planiranje.OP_vOdsustvoPlan'', OBJECT_DEFINITION(OBJECT_ID(N''planiranje.OP_vOdsustvoPlan''))');
    EXEC sp_executesql N'SELECT @x = MAX(ID) FROM planiranje.bkp_OP078_Pogledi', N'@x int OUTPUT', @x = @n OUTPUT;
    PRINT N'Rezervna kopija definicija: planiranje.bkp_OP078_Pogledi, poslednji ID ' + CAST(@n AS nvarchar(10)) + N'.';

    /* ---------- Stanje pre (bez redova vezanih za zahtev) ---------- */
    INSERT #Vezani SELECT DISTINCT DeSifra FROM planiranje.OP_Odsustvo WHERE ISNULL(Napomena, N'') LIKE N'Zahtev #[0-9]%';
    SELECT @n = COUNT(*) FROM #Vezani;
    PRINT N'Radnika sa odsustvom vezanim za zahtev: ' + CAST(@n AS nvarchar(10)) + N'.';

    INSERT #Broj SELECT N'PRE', N'OP_vOdsustvo (bez vezanih)', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, Vrsta, [Od], [Do], Napomena, Izvor))
    FROM planiranje.OP_vOdsustvo WHERE NOT (Izvor = N'PLANIRANJE' AND ISNULL(Napomena, N'') LIKE N'Zahtev #[0-9]%');
    INSERT #Broj SELECT N'PRE', N'OP_vOdsustvo DOPUST', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, Vrsta, [Od], [Do], Napomena))
    FROM planiranje.OP_vOdsustvo WHERE Izvor = N'DOPUST';
    INSERT #Broj SELECT N'PRE', N'OP_vOdsustvoPlan (bez vezanih i ZAHTEV)', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(Izvor, IzvorID, DeSifra, Kod, [Od], [Do], Potvrdjeno))
    FROM planiranje.OP_vOdsustvoPlan WHERE Izvor <> N'ZAHTEV' AND NOT (Izvor = N'PLANIRANJE' AND ISNULL(Napomena, N'') LIKE N'Zahtev #[0-9]%');
    INSERT #Broj SELECT N'PRE', N'OP_vOdsustvoPlan ZAHTEV bez veze', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(IzvorID, DeSifra, Kod, [Od], [Do], Potvrdjeno))
    FROM planiranje.OP_vOdsustvoPlan v WHERE Izvor = N'ZAHTEV'
      AND NOT EXISTS (SELECT 1 FROM planiranje.OP_Odsustvo o WHERE o.DeSifra = v.DeSifra
                        AND (o.Napomena = N'Zahtev #' + CAST(v.IzvorID AS nvarchar(12)) OR o.Napomena LIKE N'Zahtev #' + CAST(v.IzvorID AS nvarchar(12)) + N' %'));
    INSERT #Radnik SELECT N'PRE', N'OP_vOdsustvo', DeSifra, COUNT(*) FROM planiranje.OP_vOdsustvo
    WHERE DeSifra IS NOT NULL AND DeSifra NOT IN (SELECT DeSifra FROM #Vezani) GROUP BY DeSifra;
    INSERT #Radnik SELECT N'PRE', N'OP_vOdsustvoPlan', DeSifra, COUNT(*) FROM planiranje.OP_vOdsustvoPlan
    WHERE DeSifra IS NOT NULL AND DeSifra NOT IN (SELECT DeSifra FROM #Vezani) GROUP BY DeSifra;

    /* ================= 1. OP_vOdsustvo ================= */
    SET @sql = N'ALTER VIEW planiranje.OP_vOdsustvo
AS
-- Ručna odsustva iz planiranja. Odobren zahtev sa mobilnog (Napomena „Zahtev #<ID>“, OP_078) se ne prikazuje kada isti dani već postoje
-- kao DOPUST istog radnika (kadrovska ga je unela) ili kada zahtev više nije odobren – isto odsustvo se ne broji dvaput.
SELECT  o.DeSifra, o.Vrsta, o.Od, o.Do, o.Napomena, N''PLANIRANJE'' AS Izvor
FROM    planiranje.OP_Odsustvo o
WHERE   ISNULL(o.Napomena, N'''') NOT LIKE N''Zahtev #[0-9]%''
   OR   (EXISTS (SELECT 1 FROM dbo.EvidencijaZahteva ez
                 WHERE ez.Zaposleni = o.DeSifra AND ez.Status = 2
                   AND (o.Napomena = N''Zahtev #'' + CAST(ez.ID AS nvarchar(12)) OR o.Napomena LIKE N''Zahtev #'' + CAST(ez.ID AS nvarchar(12)) + N'' %''))
         AND NOT EXISTS (SELECT 1 FROM dbo.DopustStavke ds JOIN dbo.Dopust dz ON dz.[DoStZapisa] = ds.IDNadredjena
                         WHERE CAST(dz.[DoSifDe] AS int) = o.DeSifra
                           AND CAST(ds.VremeOd AS date) <= o.[Do] AND CAST(ds.VremeDo AS date) >= o.[Od]))
UNION ALL
SELECT  b.ZaposleniID, N''BOLOVANJE'', CAST(b.DatumOd AS date), CAST(b.DatumDo AS date), CAST(b.Napomena AS nvarchar(300)), N''BOLOVANJE''
FROM    dbo.Bolovanje b
UNION ALL
SELECT  CAST(dz.[DoSifDe] AS int), N''GODISNJI'', CAST(ds.VremeOd AS date), CAST(ds.VremeDo AS date), CAST(ds.Napomena AS nvarchar(300)), N''DOPUST''
FROM    dbo.DopustStavke ds
JOIN    dbo.Dopust dz ON dz.[DoStZapisa] = ds.IDNadredjena;';
    EXEC sp_executesql @sql;
    PRINT N'1. Pogled OP_vOdsustvo: vezan red se ne ponavlja uz DOPUST i ne prikazuje se posle promene odluke.';

    /* ================= 2. OP_vOdsustvoPlan ================= */
    SET @sql = N'ALTER VIEW planiranje.OP_vOdsustvoPlan
AS
-- Ručna odsustva iz planiranja (jedina koja se menjaju iz aplikacije). Odobren zahtev sa mobilnog (Napomena „Zahtev #<ID>“, OP_078)
-- se ne prikazuje kada kadrovska ima DOPUST istih dana ili kada zahtev više nije odobren.
SELECT  CAST(N''PLANIRANJE'' AS nvarchar(20)) AS Izvor, o.ID AS IzvorID, o.DeSifra,
        CAST(CASE o.Vrsta WHEN N''GODISNJI'' THEN ''GO'' WHEN N''SLOBODAN'' THEN ''SD'' WHEN N''LEKARSKI'' THEN ''LP'' WHEN N''BOLOVANJE'' THEN ''BO'' ELSE ''OS'' END AS char(2)) AS Kod,
        o.[Od], o.[Do], o.OdVreme, o.DoVreme, CAST(o.Napomena AS nvarchar(600)) AS Napomena, CAST(1 AS bit) AS Izmenljiv, o.RazlogID,
        CAST(1 AS bit) AS Potvrdjeno, CAST(NULL AS datetime) AS DatumZahteva
FROM    planiranje.OP_Odsustvo o
WHERE   ISNULL(o.Napomena, N'''') NOT LIKE N''Zahtev #[0-9]%''
   OR   (EXISTS (SELECT 1 FROM dbo.EvidencijaZahteva ez
                 WHERE ez.Zaposleni = o.DeSifra AND ez.Status = 2
                   AND (o.Napomena = N''Zahtev #'' + CAST(ez.ID AS nvarchar(12)) OR o.Napomena LIKE N''Zahtev #'' + CAST(ez.ID AS nvarchar(12)) + N'' %''))
         AND NOT EXISTS (SELECT 1 FROM dbo.DopustStavke ds JOIN dbo.Dopust dz ON dz.DoStZapisa = ds.IDNadredjena
                         WHERE CAST(dz.DoSifDe AS int) = o.DeSifra AND ISNULL(ds.StatusGodmora, 0) <> 5
                           AND ds.VremeOd IS NOT NULL AND ds.VremeDo IS NOT NULL
                           AND CAST(ds.VremeOd AS date) <= o.[Do] AND CAST(ds.VremeDo AS date) >= o.[Od]))
UNION ALL
-- Bolovanje iz kadrovske evidencije (samo čitanje).
SELECT  N''BOLOVANJE'', b.ID, b.ZaposleniID, ''BO'', CAST(b.DatumOd AS date), CAST(b.DatumDo AS date), CAST(NULL AS time(0)), CAST(NULL AS time(0)),
        CAST(b.Napomena AS nvarchar(600)), CAST(0 AS bit), CAST(NULL AS int), CAST(1 AS bit), CAST(NULL AS datetime)
FROM    dbo.Bolovanje b
WHERE   b.ZaposleniID IS NOT NULL AND b.DatumOd IS NOT NULL AND b.DatumDo IS NOT NULL AND CAST(b.DatumDo AS date) >= CAST(b.DatumOd AS date)
UNION ALL
-- Godišnji odmor iz kadrovske evidencije: 1 = zahtevano (vidi se, ne blokira), 5 = odbijeno (ne vidi se), ostalo važi.
-- Slobodan dan (SD) kada postoji odobren zahtev za slobodan dan istog radnika sa istim datumima (Razlog ga ne razlikuje).
SELECT  N''DOPUST'', ds.ID, CAST(dz.DoSifDe AS int),
        CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.EvidencijaZahteva ez WHERE ez.Zaposleni = CAST(dz.DoSifDe AS int) AND ez.VrstaZahtevaID = 1 AND ez.Status = 2
                                 AND CAST(ez.DatumOd AS date) = CAST(ds.VremeOd AS date) AND CAST(ez.DatumDo AS date) = CAST(ds.VremeDo AS date))
                  THEN ''SD'' ELSE ''GO'' END AS char(2)),
        CAST(ds.VremeOd AS date), CAST(ds.VremeDo AS date), CAST(NULL AS time(0)), CAST(NULL AS time(0)),
        CAST(ds.Napomena AS nvarchar(600)), CAST(0 AS bit), CAST(NULL AS int),
        CAST(CASE WHEN ISNULL(ds.StatusGodmora, 0) = 1 THEN 0 ELSE 1 END AS bit), CAST(ds.DatumZahteva AS datetime)
FROM    dbo.DopustStavke ds
JOIN    dbo.Dopust dz ON dz.DoStZapisa = ds.IDNadredjena
WHERE   ds.VremeOd IS NOT NULL AND ds.VremeDo IS NOT NULL AND CAST(ds.VremeDo AS date) >= CAST(ds.VremeOd AS date)
        AND ISNULL(ds.StatusGodmora, 0) <> 5
UNION ALL
-- Zahtevi sa mobilnog (dbo.EvidencijaZahteva): 1 = slobodni dani (SD), 2 = godišnji (GO), ostalo OS; status 2 = odobreno, 0 = novo
-- (vidi se, ne blokira), 1 = odbijeno (ne vidi se). Zahtev koji je već u kadrovskoj (preklapa se sa stavkom godišnjeg) se ne ponavlja,
-- kao ni zahtev koji je Saobracaj upisao u OP_Odsustvo (Napomena „Zahtev #<ID>“, OP_078).
SELECT  N''ZAHTEV'', ez.ID, ez.Zaposleni,
        CAST(CASE ez.VrstaZahtevaID WHEN 1 THEN ''SD'' WHEN 2 THEN ''GO'' ELSE ''OS'' END AS char(2)),
        CAST(ez.DatumOd AS date), CAST(ez.DatumDo AS date), CAST(NULL AS time(0)), CAST(NULL AS time(0)),
        CAST(ez.Napomena AS nvarchar(600)), CAST(0 AS bit), CAST(NULL AS int),
        CAST(CASE WHEN ez.Status = 2 THEN 1 ELSE 0 END AS bit), ez.DatumZahteva
FROM    dbo.EvidencijaZahteva ez
WHERE   ez.Zaposleni IS NOT NULL AND ez.DatumOd IS NOT NULL AND ez.DatumDo IS NOT NULL AND CAST(ez.DatumDo AS date) >= CAST(ez.DatumOd AS date)
        AND ISNULL(ez.Status, 0) IN (0, 2)
        AND NOT EXISTS (SELECT 1 FROM dbo.DopustStavke ds JOIN dbo.Dopust dz ON dz.DoStZapisa = ds.IDNadredjena
                        WHERE CAST(dz.DoSifDe AS int) = ez.Zaposleni AND ISNULL(ds.StatusGodmora, 0) <> 5
                          AND ds.VremeOd IS NOT NULL AND ds.VremeDo IS NOT NULL
                          AND CAST(ds.VremeOd AS date) <= CAST(ez.DatumDo AS date) AND CAST(ds.VremeDo AS date) >= CAST(ez.DatumOd AS date))
        AND NOT EXISTS (SELECT 1 FROM planiranje.OP_Odsustvo o
                        WHERE o.DeSifra = ez.Zaposleni
                          AND (o.Napomena = N''Zahtev #'' + CAST(ez.ID AS nvarchar(12)) OR o.Napomena LIKE N''Zahtev #'' + CAST(ez.ID AS nvarchar(12)) + N'' %''))
UNION ALL
-- Krsna slava radnika (OP_068): jedan dan u godinama tekuća − 1 … tekuća + 2; IzvorID = DeSifra (ključ OP_OsobljeSlava),
-- Napomena = naziv slave. Ne menja se iz plana (forma Krsne slave), uvek potvrđena.
SELECT  N''SLAVA'', x.DeSifra, x.DeSifra, ''SL'', x.Datum, x.Datum, CAST(NULL AS time(0)), CAST(NULL AS time(0)),
        CAST(s.Naziv AS nvarchar(600)), CAST(0 AS bit), CAST(NULL AS int), CAST(1 AS bit), CAST(NULL AS datetime)
FROM    (SELECT os.DeSifra, os.SlavaID, planiranje.OP_fDatumSlave(os.SlavaID, YEAR(GETDATE()) - 1 + n.number) AS Datum
         FROM planiranje.OP_OsobljeSlava os
         JOIN master.dbo.spt_values n ON n.type = ''P'' AND n.number BETWEEN 0 AND 3) x
JOIN    planiranje.OP_Slava s ON s.ID = x.SlavaID
WHERE   x.Datum IS NOT NULL;';
    EXEC sp_executesql @sql;
    PRINT N'2. Pogled OP_vOdsustvoPlan: PLANIRANJE kao 1; ZAHTEV se ne ponavlja uz vezan red u OP_Odsustvo.';

    -- Zavisni pogledi (nisu vezani šemom) – osvežavanje metapodataka.
    IF OBJECT_ID(N'planiranje.OP_vOdsustvoPregled', N'V') IS NOT NULL EXEC sp_refreshview N'planiranje.OP_vOdsustvoPregled';
    IF OBJECT_ID(N'planiranje.OP_vOsobljeDan', N'V') IS NOT NULL EXEC sp_refreshview N'planiranje.OP_vOsobljeDan';

    /* ================= Provere ================= */
    INSERT #Broj SELECT N'POSLE', N'OP_vOdsustvo (bez vezanih)', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, Vrsta, [Od], [Do], Napomena, Izvor))
    FROM planiranje.OP_vOdsustvo WHERE NOT (Izvor = N'PLANIRANJE' AND ISNULL(Napomena, N'') LIKE N'Zahtev #[0-9]%');
    INSERT #Broj SELECT N'POSLE', N'OP_vOdsustvo DOPUST', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, Vrsta, [Od], [Do], Napomena))
    FROM planiranje.OP_vOdsustvo WHERE Izvor = N'DOPUST';
    INSERT #Broj SELECT N'POSLE', N'OP_vOdsustvoPlan (bez vezanih i ZAHTEV)', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(Izvor, IzvorID, DeSifra, Kod, [Od], [Do], Potvrdjeno))
    FROM planiranje.OP_vOdsustvoPlan WHERE Izvor <> N'ZAHTEV' AND NOT (Izvor = N'PLANIRANJE' AND ISNULL(Napomena, N'') LIKE N'Zahtev #[0-9]%');
    INSERT #Broj SELECT N'POSLE', N'OP_vOdsustvoPlan ZAHTEV bez veze', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(IzvorID, DeSifra, Kod, [Od], [Do], Potvrdjeno))
    FROM planiranje.OP_vOdsustvoPlan v WHERE Izvor = N'ZAHTEV';
    INSERT #Radnik SELECT N'POSLE', N'OP_vOdsustvo', DeSifra, COUNT(*) FROM planiranje.OP_vOdsustvo
    WHERE DeSifra IS NOT NULL AND DeSifra NOT IN (SELECT DeSifra FROM #Vezani) GROUP BY DeSifra;
    INSERT #Radnik SELECT N'POSLE', N'OP_vOdsustvoPlan', DeSifra, COUNT(*) FROM planiranje.OP_vOdsustvoPlan
    WHERE DeSifra IS NOT NULL AND DeSifra NOT IN (SELECT DeSifra FROM #Vezani) GROUP BY DeSifra;

    SELECT @n = COUNT(*) FROM #Broj a JOIN #Broj p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela
    WHERE a.Faza = N'POSLE' AND (ISNULL(a.Redova, -1) <> ISNULL(p.Redova, -1) OR ISNULL(a.Kontrola, -1) <> ISNULL(p.Kontrola, -1));
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: postojeći redovi pogleda su se promenili (' + CAST(@n AS nvarchar(10)) + N').'; END
    SELECT @n = COUNT(*) FROM (SELECT Pogled, DeSifra, Redova FROM #Radnik WHERE Faza = N'PRE') p
    FULL JOIN (SELECT Pogled, DeSifra, Redova FROM #Radnik WHERE Faza = N'POSLE') a ON a.Pogled = p.Pogled AND a.DeSifra = p.DeSifra
    WHERE ISNULL(a.Redova, -1) <> ISNULL(p.Redova, -1);
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: broj redova po radniku se promenio (' + CAST(@n AS nvarchar(10)) + N' radnika).'; END

    SELECT a.Tabela, p.Redova AS Pre, a.Redova AS Posle, CASE WHEN p.Kontrola = a.Kontrola OR (p.Kontrola IS NULL AND a.Kontrola IS NULL) THEN N'isti' ELSE N'RAZLIČIT' END AS KontrolniZbir
    FROM #Broj a LEFT JOIN #Broj p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela WHERE a.Faza = N'POSLE' ORDER BY a.Tabela;
    SELECT Pogled, COUNT(*) AS Radnika, SUM(Redova) AS Redova FROM #Radnik WHERE Faza = N'POSLE' GROUP BY Pogled;

    /* ---------- Proba veze (tačka čuvanja, samo 298; vraća se) ---------- */
    DECLARE @dOd date, @dDo date, @vOd int, @vPl int, @vZa int, @vDo int;
    SELECT TOP 1 @dOd = CAST(ds.VremeOd AS date), @dDo = CAST(ds.VremeDo AS date)
    FROM dbo.DopustStavke ds JOIN dbo.Dopust dz ON dz.DoStZapisa = ds.IDNadredjena
    WHERE dz.DoSifDe = 298 AND ds.VremeOd IS NOT NULL AND ds.VremeDo IS NOT NULL AND ISNULL(ds.StatusGodmora, 0) <> 5
      AND CAST(ds.VremeDo AS date) >= CAST(ds.VremeOd AS date)
    ORDER BY ds.VremeOd DESC;
    IF NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePlan WHERE DeSifra = 298)
       OR NOT EXISTS (SELECT 1 FROM dbo.EvidencijaZahteva WHERE ID = 6382 AND Zaposleni = 298 AND Status = 2)
       OR NOT EXISTS (SELECT 1 FROM dbo.EvidencijaZahteva WHERE ID = 6384 AND Zaposleni = 298 AND Status = 1)
       OR @dOd IS NULL
        PRINT N'Proba veze preskočena: nema test podataka za 298 (6382 odobren, 6384 odbijen, DOPUST).';
    ELSE
    BEGIN
        SAVE TRANSACTION ProbaOP078;
        INSERT planiranje.OP_Odsustvo (DeSifra, Vrsta, [Od], [Do], Napomena, Kreirao, Izmenio, DatumIzmene)
        VALUES (298, N'GODISNJI', '20270112', '20270114', N'Zahtev #6382', N'OP_078 proba', N'OP_078 proba', GETDATE());
        SELECT @vOd = COUNT(*) FROM planiranje.OP_vOdsustvo WHERE DeSifra = 298 AND [Od] <= '20270114' AND [Do] >= '20270112';
        SELECT @vPl = COUNT(*) FROM planiranje.OP_vOdsustvoPlan WHERE DeSifra = 298 AND [Od] <= '20270114' AND [Do] >= '20270112' AND Izvor = N'PLANIRANJE';
        SELECT @vZa = COUNT(*) FROM planiranje.OP_vOdsustvoPlan WHERE Izvor = N'ZAHTEV' AND IzvorID = 6382;
        PRINT N'T1 Zahtev #6382 12.–14.01.2027: OP_vOdsustvo ' + CAST(@vOd AS nvarchar(10)) + N', OP_vOdsustvoPlan PLANIRANJE ' + CAST(@vPl AS nvarchar(10)) + N', ZAHTEV ' + CAST(@vZa AS nvarchar(10)) + N' (očekivano 1, 1, 0).';
        IF @vOd <> 1 OR @vPl <> 1 OR @vZa <> 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: T1.'; END

        SELECT @vDo = COUNT(*) FROM planiranje.OP_vOdsustvo WHERE DeSifra = 298 AND Izvor = N'DOPUST';
        INSERT planiranje.OP_Odsustvo (DeSifra, Vrsta, [Od], [Do], Napomena, Kreirao, Izmenio, DatumIzmene)
        VALUES (298, N'GODISNJI', @dOd, @dDo, N'Zahtev #6382', N'OP_078 proba', N'OP_078 proba', GETDATE());
        SELECT @vOd = COUNT(*) FROM planiranje.OP_vOdsustvo WHERE DeSifra = 298 AND Izvor = N'PLANIRANJE' AND [Od] = @dOd AND [Do] = @dDo;
        SELECT @vPl = COUNT(*) FROM planiranje.OP_vOdsustvoPlan WHERE DeSifra = 298 AND Izvor = N'PLANIRANJE' AND [Od] = @dOd AND [Do] = @dDo;
        SELECT @n = COUNT(*) FROM planiranje.OP_vOdsustvo WHERE DeSifra = 298 AND Izvor = N'DOPUST';
        PRINT N'T2 vezan red na DOPUST-u ' + CONVERT(nvarchar(10), @dOd, 104) + N'–' + CONVERT(nvarchar(10), @dDo, 104) + N': OP_vOdsustvo ' + CAST(@vOd AS nvarchar(10)) +
              N', OP_vOdsustvoPlan ' + CAST(@vPl AS nvarchar(10)) + N', DOPUST ' + CAST(@n AS nvarchar(10)) + N' (očekivano 0, 0, ' + CAST(@vDo AS nvarchar(10)) + N').';
        IF @vOd <> 0 OR @vPl <> 0 OR @n <> @vDo BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: T2.'; END

        INSERT planiranje.OP_Odsustvo (DeSifra, Vrsta, [Od], [Do], Napomena, Kreirao, Izmenio, DatumIzmene)
        VALUES (298, N'SLOBODAN', '20270126', '20270126', N'Zahtev #6384', N'OP_078 proba', N'OP_078 proba', GETDATE());
        SELECT @vOd = COUNT(*) FROM planiranje.OP_vOdsustvo WHERE DeSifra = 298 AND Napomena = N'Zahtev #6384';
        SELECT @vPl = COUNT(*) FROM planiranje.OP_vOdsustvoPlan WHERE DeSifra = 298 AND Napomena = N'Zahtev #6384';
        PRINT N'T3 Zahtev #6384 (odbijen): OP_vOdsustvo ' + CAST(@vOd AS nvarchar(10)) + N', OP_vOdsustvoPlan ' + CAST(@vPl AS nvarchar(10)) + N' (očekivano 0, 0).';
        IF @vOd <> 0 OR @vPl <> 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: T3.'; END
        ROLLBACK TRANSACTION ProbaOP078;
        SELECT @n = COUNT(*) FROM planiranje.OP_Odsustvo WHERE Kreirao = N'OP_078 proba';
        IF @n <> 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: probni redovi nisu vraćeni.'; END
    END

    IF @greske > 0
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROVERA PALA (' + CAST(@greske AS nvarchar(10)) + N' grešaka) – ROLLBACK. Ništa nije upisano.';
    END
    ELSE IF @Commit = 1
    BEGIN
        COMMIT TRANSACTION;
        PRINT N'COMMIT – OP_078 upisana.';
    END
    ELSE
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROBA – ROLLBACK (provera prošla). Za upis postaviti @Commit = 1 (red INSERT #Cfg VALUES (1)).';
    END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    SET @poruka = N'OP_078 prekinuta, ROLLBACK: ' + ERROR_MESSAGE();
    RAISERROR(@poruka, 16, 1);
END CATCH
GO

/* ===================== STARE DEFINICIJE (pre OP_078, za povratak: CREATE → ALTER) =====================

CREATE VIEW planiranje.OP_vOdsustvo
AS
SELECT  o.DeSifra, o.Vrsta, o.Od, o.Do, o.Napomena, N'PLANIRANJE' AS Izvor
FROM    planiranje.OP_Odsustvo o
UNION ALL
SELECT  b.ZaposleniID, N'BOLOVANJE', CAST(b.DatumOd AS date), CAST(b.DatumDo AS date), CAST(b.Napomena AS nvarchar(300)), N'BOLOVANJE'
FROM    dbo.Bolovanje b
UNION ALL
SELECT  CAST(dz.[DoSifDe] AS int), N'GODISNJI', CAST(ds.VremeOd AS date), CAST(ds.VremeDo AS date), CAST(ds.Napomena AS nvarchar(300)), N'DOPUST'
FROM    dbo.DopustStavke ds
JOIN    dbo.Dopust dz ON dz.[DoStZapisa] = ds.IDNadredjena;

CREATE VIEW planiranje.OP_vOdsustvoPlan
AS
-- Rucna odsustva iz planiranja (jedina koja se menjaju iz aplikacije).
SELECT  CAST(N'PLANIRANJE' AS nvarchar(20)) AS Izvor, o.ID AS IzvorID, o.DeSifra,
        CAST(CASE o.Vrsta WHEN N'GODISNJI' THEN 'GO' WHEN N'SLOBODAN' THEN 'SD' WHEN N'LEKARSKI' THEN 'LP' WHEN N'BOLOVANJE' THEN 'BO' ELSE 'OS' END AS char(2)) AS Kod,
        o.[Od], o.[Do], o.OdVreme, o.DoVreme, CAST(o.Napomena AS nvarchar(600)) AS Napomena, CAST(1 AS bit) AS Izmenljiv, o.RazlogID,
        CAST(1 AS bit) AS Potvrdjeno, CAST(NULL AS datetime) AS DatumZahteva
FROM    planiranje.OP_Odsustvo o
UNION ALL
-- Bolovanje iz kadrovske evidencije (samo citanje).
SELECT  N'BOLOVANJE', b.ID, b.ZaposleniID, 'BO', CAST(b.DatumOd AS date), CAST(b.DatumDo AS date), CAST(NULL AS time(0)), CAST(NULL AS time(0)),
        CAST(b.Napomena AS nvarchar(600)), CAST(0 AS bit), CAST(NULL AS int), CAST(1 AS bit), CAST(NULL AS datetime)
FROM    dbo.Bolovanje b
WHERE   b.ZaposleniID IS NOT NULL AND b.DatumOd IS NOT NULL AND b.DatumDo IS NOT NULL AND CAST(b.DatumDo AS date) >= CAST(b.DatumOd AS date)
UNION ALL
-- Godisnji odmor iz kadrovske evidencije: 1 = zahtevano (vidi se, ne blokira), 5 = odbijeno (ne vidi se), ostalo vazi.
-- Slobodan dan (SD) kada postoji odobren zahtev za slobodan dan istog radnika sa istim datumima (Razlog ga ne razlikuje).
SELECT  N'DOPUST', ds.ID, CAST(dz.DoSifDe AS int),
        CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.EvidencijaZahteva ez WHERE ez.Zaposleni = CAST(dz.DoSifDe AS int) AND ez.VrstaZahtevaID = 1 AND ez.Status = 2
                                 AND CAST(ez.DatumOd AS date) = CAST(ds.VremeOd AS date) AND CAST(ez.DatumDo AS date) = CAST(ds.VremeDo AS date))
                  THEN 'SD' ELSE 'GO' END AS char(2)),
        CAST(ds.VremeOd AS date), CAST(ds.VremeDo AS date), CAST(NULL AS time(0)), CAST(NULL AS time(0)),
        CAST(ds.Napomena AS nvarchar(600)), CAST(0 AS bit), CAST(NULL AS int),
        CAST(CASE WHEN ISNULL(ds.StatusGodmora, 0) = 1 THEN 0 ELSE 1 END AS bit), CAST(ds.DatumZahteva AS datetime)
FROM    dbo.DopustStavke ds
JOIN    dbo.Dopust dz ON dz.DoStZapisa = ds.IDNadredjena
WHERE   ds.VremeOd IS NOT NULL AND ds.VremeDo IS NOT NULL AND CAST(ds.VremeDo AS date) >= CAST(ds.VremeOd AS date)
        AND ISNULL(ds.StatusGodmora, 0) <> 5
UNION ALL
-- Zahtevi sa mobilnog (dbo.EvidencijaZahteva): 1 = slobodni dani (SD), 2 = godisnji (GO), ostalo OS; status 2 = odobreno, 0 = novo
-- (vidi se, ne blokira), 1 = odbijeno (ne vidi se). Zahtev koji je vec u kadrovskoj (preklapa se sa stavkom godisnjeg) se ne ponavlja.
SELECT  N'ZAHTEV', ez.ID, ez.Zaposleni,
        CAST(CASE ez.VrstaZahtevaID WHEN 1 THEN 'SD' WHEN 2 THEN 'GO' ELSE 'OS' END AS char(2)),
        CAST(ez.DatumOd AS date), CAST(ez.DatumDo AS date), CAST(NULL AS time(0)), CAST(NULL AS time(0)),
        CAST(ez.Napomena AS nvarchar(600)), CAST(0 AS bit), CAST(NULL AS int),
        CAST(CASE WHEN ez.Status = 2 THEN 1 ELSE 0 END AS bit), ez.DatumZahteva
FROM    dbo.EvidencijaZahteva ez
WHERE   ez.Zaposleni IS NOT NULL AND ez.DatumOd IS NOT NULL AND ez.DatumDo IS NOT NULL AND CAST(ez.DatumDo AS date) >= CAST(ez.DatumOd AS date)
        AND ISNULL(ez.Status, 0) IN (0, 2)
        AND NOT EXISTS (SELECT 1 FROM dbo.DopustStavke ds JOIN dbo.Dopust dz ON dz.DoStZapisa = ds.IDNadredjena
                        WHERE CAST(dz.DoSifDe AS int) = ez.Zaposleni AND ISNULL(ds.StatusGodmora, 0) <> 5
                          AND ds.VremeOd IS NOT NULL AND ds.VremeDo IS NOT NULL
                          AND CAST(ds.VremeOd AS date) <= CAST(ez.DatumDo AS date) AND CAST(ds.VremeDo AS date) >= CAST(ez.DatumOd AS date))
UNION ALL
-- Krsna slava radnika (OP_068): jedan dan u godinama tekuca - 1 . tekuca + 2; IzvorID = DeSifra (kljuc OP_OsobljeSlava),
-- Napomena = naziv slave. Ne menja se iz plana (forma Krsne slave), uvek potvrdena.
SELECT  N'SLAVA', x.DeSifra, x.DeSifra, 'SL', x.Datum, x.Datum, CAST(NULL AS time(0)), CAST(NULL AS time(0)),
        CAST(s.Naziv AS nvarchar(600)), CAST(0 AS bit), CAST(NULL AS int), CAST(1 AS bit), CAST(NULL AS datetime)
FROM    (SELECT os.DeSifra, os.SlavaID, planiranje.OP_fDatumSlave(os.SlavaID, YEAR(GETDATE()) - 1 + n.number) AS Datum
         FROM planiranje.OP_OsobljeSlava os
         JOIN master.dbo.spt_values n ON n.type = 'P' AND n.number BETWEEN 0 AND 3) x
JOIN    planiranje.OP_Slava s ON s.ID = x.SlavaID
WHERE   x.Datum IS NOT NULL;
   ===================================================================================================== */
