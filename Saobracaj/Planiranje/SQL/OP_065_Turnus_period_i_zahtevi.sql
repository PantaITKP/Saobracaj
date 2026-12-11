/* =====================================================================
   OP_065_Turnus_period_i_zahtevi.sql
   Turnusi – period turnusa (stavka jednom u periodu), promena tipa dana i odsustva iz zahteva
   (KP-26-12-10-Turnusi period i promena dana).

   1. OP_TurnusStavka.JednomUPeriodu bit NOT NULL DEFAULT 0: stavka se u periodu (BrojDana mesečnog pravila turnusa) javlja
      samo jednom, u prvom prolazu; ostale stavke se ponavljaju do kraja perioda (poslednja se skraćuje), pa period kreće od RB 1.
      Turnus 29 (20/15: D, N, S, 10 dana kod kuće): stavka „kod kuće“ dobija JednomUPeriodu = 1 (odluka; vidi izveštaj).
      Postojeći plan se NE menja (prikazuje se u OP_004, provera 38 / 49, dok se plan ne generiše ponovo).
   2. Pogled planiranje.OP_vTurnusSablon (TurnusID, Ciklus, Dan, Poz, PraviloDanID, Prvi, Broji): sadržaj svakog dana perioda /
      ciklusa (isto pravilo kao forma Turnusi, TurnusStavke.SablonPerioda). Koriste ga provere OP_004 24, 31, 38 i nove.
   3. Pogled planiranje.OP_vOdsustvoPlan: nove kolone Potvrdjeno bit i DatumZahteva;
      - novi izvor ZAHTEV = dbo.EvidencijaZahteva (mobilni zahtevi; samo čitanje): vrsta 1 → SD, 2 → GO, ostalo → OS;
        Status 2 (odobreno) → Potvrdjeno 1, 0 (novo) → Potvrdjeno 0, 1 (odbijeno) se ne vidi; Do < Od se preskače;
        zahtev koji se preklapa sa stavkom godišnjeg (dbo.DopustStavke) istog radnika se ne vidi (važi kadrovska evidencija);
      - DOPUST: StatusGodmora 1 (zahtevano) → Potvrdjeno 0 (vidi se, ne blokira), 5 (odbijeno) se ne vidi, ostalo → 1;
        kod SD kada postoji odobren zahtev za slobodan dan (vrsta 1, status 2) istog radnika sa istim datumima, inače GO
        (kolona Razlog ne razlikuje slobodan dan od godišnjeg – vidi izveštaj);
      - BOLOVANJE i PLANIRANJE → Potvrdjeno 1.
   4. Funkcije OP_fOdsustvoKod / OP_fOdsustvoTekst gledaju samo potvrđena odsustva.
   Postojeći plan (OP_TurnusPlanDan, OP_Smena) i ostali podaci se NE menjaju (broj redova i kontrolni zbir pre i posle),
   osim OP_TurnusStavka.JednomUPeriodu (nova kolona).

   Pravila: SQL Server 2008 R2, nivo kompatibilnosti 80 (bez APPLY, THROW, IIF, CONCAT, FORMAT).
   Bez DROP TABLE i bez brisanja podataka. Može da se pokrene više puta.

   Pokretanje (@Commit je red „INSERT #Cfg VALUES (0); -- POTVRDI“ ispod):
     0 = proba: sve se izvrši i proveri, pa ROLLBACK (podrazumevano)
     1 = COMMIT, samo ako su sve provere prošle
   Iz PowerShell-a: Pokreni-OpSql.ps1 -Fajl OP_065_Turnus_period_i_zahtevi.sql [-Potvrdi]
   (izlaz u OP_065_Turnus_period_i_zahtevi.proba.log / .log). Posle: OP_004_Provera.sql (provere 24, 31, 38, 41–42, 45–50).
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

PRINT N'=== OP_065 | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';

/* ---------- Preduslovi: OP_060 (stavke), OP_062 (plan), OP_064 (odsustva) ---------- */
IF OBJECT_ID(N'planiranje.OP_TurnusStavka', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TurnusPraviloMesec', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_vOdsustvoPlan', N'V') IS NULL
   OR OBJECT_ID(N'planiranje.OP_fOdsustvoKod', N'FN') IS NULL
   OR OBJECT_ID(N'dbo.EvidencijaZahteva', N'U') IS NULL
BEGIN
    RAISERROR(N'OP_065: nedostaju stavke turnusa (OP_060), plan (OP_062), odsustva (OP_064) ili dbo.EvidencijaZahteva. Ništa nije menjano.', 16, 1);
    RETURN;
END

/* ---------- Stanje pre (podaci se ne smeju promeniti) ---------- */
CREATE TABLE #Broj (Faza nvarchar(10) COLLATE DATABASE_DEFAULT NOT NULL, Tabela nvarchar(100) COLLATE DATABASE_DEFAULT NOT NULL, Redova int NULL, Kontrola int NULL);
INSERT #Broj SELECT N'PRE', N'OP_TurnusPlanDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Napomena, MaticnaStanicaID, Odsustvo)) FROM planiranje.OP_TurnusPlanDan;
INSERT #Broj SELECT N'PRE', N'OP_TurnusPlanDanIstorija', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, PlanDanID, Radnja, Promenio, Uloga)) FROM planiranje.OP_TurnusPlanDanIstorija;
INSERT #Broj SELECT N'PRE', N'OP_Smena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, PlanDanID)) FROM planiranje.OP_Smena;
INSERT #Broj SELECT N'PRE', N'OP_OsobljePlan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, TurnusID, TurnusPomak, MaticnaStanicaID, Aktivan, Lekarski, PeriodicniIspit)) FROM planiranje.OP_OsobljePlan;
INSERT #Broj SELECT N'PRE', N'OP_TurnusStavka (bez nove kolone)', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, TurnusID, RB, PraviloDanID)) FROM planiranje.OP_TurnusStavka;
INSERT #Broj SELECT N'PRE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Aktivan, MesecPraviloID, Obrazac)) FROM planiranje.OP_Turnus;
INSERT #Broj SELECT N'PRE', N'OP_Odsustvo', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Vrsta, [Od], [Do], Napomena, RazlogID)) FROM planiranje.OP_Odsustvo;
SELECT Faza, Tabela, Redova, Kontrola FROM #Broj;

BEGIN TRY
    BEGIN TRANSACTION;

    /* ================= 1. Stavka jednom u periodu ================= */
    IF COL_LENGTH(N'planiranje.OP_TurnusStavka', N'JednomUPeriodu') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE planiranje.OP_TurnusStavka ADD JednomUPeriodu bit NOT NULL CONSTRAINT DF_OP_TurnusStavka_JednomUPeriodu DEFAULT (0);');
        PRINT N'1. OP_TurnusStavka.JednomUPeriodu dodata (postojeće stavke = 0).';
        -- Turnus 29 (20/15): „10 dana kod kuće“ jednom u periodu od 20 dana (zbir jednom-stavki < BrojDana, ima stavki koje se ponavljaju).
        -- Samo pri dodavanju kolone (ponovno pokretanje ne menja izbor korisnika).
        EXEC (N'UPDATE s SET JednomUPeriodu = 1
                FROM planiranje.OP_TurnusStavka s
                JOIN planiranje.OP_TurnusPraviloDan d ON d.ID = s.PraviloDanID
                JOIN planiranje.OP_Turnus t ON t.ID = s.TurnusID
                JOIN planiranje.OP_TurnusPraviloMesec m ON m.ID = t.MesecPraviloID
                WHERE s.TurnusID = 29 AND d.Tip = ''K''
                  AND d.BrojDana < m.BrojDana
                  AND EXISTS (SELECT 1 FROM planiranje.OP_TurnusStavka x JOIN planiranje.OP_TurnusPraviloDan xd ON xd.ID = x.PraviloDanID
                              WHERE x.TurnusID = s.TurnusID AND xd.Tip <> ''K'');');
        EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_TurnusStavka WHERE JednomUPeriodu = 1', N'@x int OUTPUT', @x = @n OUTPUT;
        PRINT N'1. Stavki „jednom u periodu“: ' + CAST(@n AS nvarchar(10)) + N' (turnus 29, kod kuće).';
    END
    ELSE PRINT N'1. OP_TurnusStavka.JednomUPeriodu već postoji (izbor korisnika se ne menja).';

    /* ================= 2. Šablon perioda / ciklusa ================= */
    -- Stavka zauzima max(BrojDana, 1) dana. Turnus bez stavke JednomUPeriodu: ciklus = zbir dana, dan d → stavka čiji opseg sadrži d.
    -- Turnus sa njom: ciklus = BrojDana mesečnog pravila (P); prvi prolaz = sve stavke redom (Sve dana); d >= Sve → e = (d − Sve) mod R
    -- u nizu stavki bez JednomUPeriodu (R = zbir njihovih dana); poslednja stavka perioda se skraćuje na P.
    -- Prvi = 1 na prvom danu pojave stavke; Broji = smena (Smena = 1 ili tip I); Poz = redni broj stavke (StavkaRB u planu).
    SET @sql = N'VIEW planiranje.OP_vTurnusSablon
AS
SELECT  z.TurnusID, z.Ciklus, n.number AS Dan, z.Poz, z.PraviloDanID, z.Jednom,
        CAST(CASE WHEN n.number < z.Sve THEN CASE WHEN n.number = z.Poc THEN 1 ELSE 0 END
                  ELSE CASE WHEN (n.number - z.Sve) % NULLIF(z.R, 0) = z.PocR THEN 1 ELSE 0 END END AS bit) AS Prvi,
        z.Broji
FROM (
    SELECT  y.*, CASE WHEN y.ImaJednom = 1 THEN y.Period ELSE y.Sve END AS Ciklus
    FROM (
        SELECT  s.TurnusID, s.PraviloDanID, s.JednomUPeriodu AS Jednom,
                CAST(CASE WHEN d.Smena = 1 OR d.Tip = ''I'' THEN 1 ELSE 0 END AS bit) AS Broji,
                CASE WHEN d.BrojDana > 1 THEN d.BrojDana ELSE 1 END AS Dana,
                (SELECT COUNT(*) FROM planiranje.OP_TurnusStavka s2 WHERE s2.TurnusID = s.TurnusID AND s2.RB <= s.RB) AS Poz,
                ISNULL((SELECT SUM(CASE WHEN d2.BrojDana > 1 THEN d2.BrojDana ELSE 1 END) FROM planiranje.OP_TurnusStavka s2
                        JOIN planiranje.OP_TurnusPraviloDan d2 ON d2.ID = s2.PraviloDanID WHERE s2.TurnusID = s.TurnusID AND s2.RB < s.RB), 0) AS Poc,
                ISNULL((SELECT SUM(CASE WHEN d2.BrojDana > 1 THEN d2.BrojDana ELSE 1 END) FROM planiranje.OP_TurnusStavka s2
                        JOIN planiranje.OP_TurnusPraviloDan d2 ON d2.ID = s2.PraviloDanID
                        WHERE s2.TurnusID = s.TurnusID AND s2.RB < s.RB AND s2.JednomUPeriodu = 0), 0) AS PocR,
                (SELECT SUM(CASE WHEN d2.BrojDana > 1 THEN d2.BrojDana ELSE 1 END) FROM planiranje.OP_TurnusStavka s2
                 JOIN planiranje.OP_TurnusPraviloDan d2 ON d2.ID = s2.PraviloDanID WHERE s2.TurnusID = s.TurnusID) AS Sve,
                ISNULL((SELECT SUM(CASE WHEN d2.BrojDana > 1 THEN d2.BrojDana ELSE 1 END) FROM planiranje.OP_TurnusStavka s2
                        JOIN planiranje.OP_TurnusPraviloDan d2 ON d2.ID = s2.PraviloDanID WHERE s2.TurnusID = s.TurnusID AND s2.JednomUPeriodu = 0), 0) AS R,
                CASE WHEN EXISTS (SELECT 1 FROM planiranje.OP_TurnusStavka s2 WHERE s2.TurnusID = s.TurnusID AND s2.JednomUPeriodu = 1) THEN 1 ELSE 0 END AS ImaJednom,
                m.BrojDana AS Period
        FROM    planiranje.OP_TurnusStavka s
        JOIN    planiranje.OP_TurnusPraviloDan d ON d.ID = s.PraviloDanID
        JOIN    planiranje.OP_Turnus t ON t.ID = s.TurnusID
        LEFT JOIN planiranje.OP_TurnusPraviloMesec m ON m.ID = t.MesecPraviloID
    ) y
) z
JOIN master.dbo.spt_values n ON n.type = ''P'' AND n.number < z.Ciklus
WHERE  (n.number < z.Sve AND n.number >= z.Poc AND n.number < z.Poc + z.Dana)
    OR (n.number >= z.Sve AND z.Jednom = 0 AND z.R > 0
        AND (n.number - z.Sve) % NULLIF(z.R, 0) >= z.PocR AND (n.number - z.Sve) % NULLIF(z.R, 0) < z.PocR + z.Dana);';
    IF OBJECT_ID(N'planiranje.OP_vTurnusSablon', N'V') IS NULL SET @sql = N'CREATE ' + @sql; ELSE SET @sql = N'ALTER ' + @sql;
    EXEC sp_executesql @sql;
    PRINT N'2. Pogled OP_vTurnusSablon postavljen.';

    /* ================= 3. Pogled odsustava: zahtevi i potvrda ================= */
    SET @sql = N'ALTER VIEW planiranje.OP_vOdsustvoPlan
AS
-- Ručna odsustva iz planiranja (jedina koja se menjaju iz aplikacije).
SELECT  CAST(N''PLANIRANJE'' AS nvarchar(20)) AS Izvor, o.ID AS IzvorID, o.DeSifra,
        CAST(CASE o.Vrsta WHEN N''GODISNJI'' THEN ''GO'' WHEN N''SLOBODAN'' THEN ''SD'' WHEN N''LEKARSKI'' THEN ''LP'' WHEN N''BOLOVANJE'' THEN ''BO'' ELSE ''OS'' END AS char(2)) AS Kod,
        o.[Od], o.[Do], o.OdVreme, o.DoVreme, CAST(o.Napomena AS nvarchar(600)) AS Napomena, CAST(1 AS bit) AS Izmenljiv, o.RazlogID,
        CAST(1 AS bit) AS Potvrdjeno, CAST(NULL AS datetime) AS DatumZahteva
FROM    planiranje.OP_Odsustvo o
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
-- (vidi se, ne blokira), 1 = odbijeno (ne vidi se). Zahtev koji je već u kadrovskoj (preklapa se sa stavkom godišnjeg) se ne ponavlja.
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
                          AND CAST(ds.VremeOd AS date) <= CAST(ez.DatumDo AS date) AND CAST(ds.VremeDo AS date) >= CAST(ez.DatumOd AS date));';
    EXEC sp_executesql @sql;
    PRINT N'3. Pogled OP_vOdsustvoPlan: izvor ZAHTEV, kolone Potvrdjeno i DatumZahteva, slobodan dan iz kadrovske kao SD.';

    /* ================= 4. Funkcije: samo potvrđena odsustva ================= */
    EXEC (N'ALTER FUNCTION planiranje.OP_fOdsustvoKod (@DeSifra int, @Datum date)
RETURNS char(2)
AS
BEGIN
    DECLARE @k char(2);
    SELECT TOP 1 @k = Kod FROM planiranje.OP_vOdsustvoPlan
    WHERE DeSifra = @DeSifra AND @Datum >= [Od] AND @Datum <= [Do] AND Potvrdjeno = 1
    ORDER BY CASE WHEN OdVreme IS NULL THEN 0 ELSE 1 END, [Od] DESC, IzvorID DESC;
    RETURN @k;
END');
    EXEC (N'ALTER FUNCTION planiranje.OP_fOdsustvoTekst (@DeSifra int, @Datum date)
RETURNS nvarchar(30)
AS
BEGIN
    DECLARE @k char(2), @od time(0), @do time(0);
    SELECT TOP 1 @k = Kod, @od = OdVreme, @do = DoVreme FROM planiranje.OP_vOdsustvoPlan
    WHERE DeSifra = @DeSifra AND @Datum >= [Od] AND @Datum <= [Do] AND Potvrdjeno = 1
    ORDER BY CASE WHEN OdVreme IS NULL THEN 0 ELSE 1 END, [Od] DESC, IzvorID DESC;
    IF @k IS NULL RETURN NULL;
    IF @k = ''LP'' AND @od IS NOT NULL AND @do IS NOT NULL
        RETURN N''Lekarski ''
             + CASE WHEN DATEPART(minute, @od) = 0 THEN LEFT(CONVERT(nvarchar(8), @od, 108), 2) ELSE LEFT(CONVERT(nvarchar(8), @od, 108), 5) END
             + NCHAR(8211)
             + CASE WHEN DATEPART(minute, @do) = 0 THEN LEFT(CONVERT(nvarchar(8), @do, 108), 2) ELSE LEFT(CONVERT(nvarchar(8), @do, 108), 5) END;
    RETURN CASE @k WHEN ''GO'' THEN N''Godišnji'' WHEN ''SD'' THEN N''Slobodan'' WHEN ''LP'' THEN N''Lekarski'' WHEN ''BO'' THEN N''Bolovanje'' ELSE N''Ostalo'' END;
END');
    PRINT N'4. Funkcije OP_fOdsustvoKod / OP_fOdsustvoTekst: samo potvrđena odsustva.';

    /* ================= Provere ================= */
    IF COL_LENGTH(N'planiranje.OP_TurnusStavka', N'JednomUPeriodu') IS NULL OR OBJECT_ID(N'planiranje.DF_OP_TurnusStavka_JednomUPeriodu', N'D') IS NULL
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: nema kolone JednomUPeriodu ili podrazumevane vrednosti.'; END
    IF COL_LENGTH(N'planiranje.OP_vOdsustvoPlan', N'Potvrdjeno') IS NULL OR COL_LENGTH(N'planiranje.OP_vOdsustvoPlan', N'DatumZahteva') IS NULL
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_vOdsustvoPlan nema kolone Potvrdjeno / DatumZahteva.'; END

    -- Pogled odsustava po izvoru i potvrdi (samo čitanje).
    EXEC sp_executesql N'SELECT Izvor, Potvrdjeno, Kod, COUNT(*) AS Redova, MIN([Od]) AS PrviOd, MAX([Do]) AS PoslednjiDo FROM planiranje.OP_vOdsustvoPlan GROUP BY Izvor, Potvrdjeno, Kod ORDER BY Izvor, Potvrdjeno, Kod';
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_vOdsustvoPlan WHERE Kod NOT IN (''GO'', ''SD'', ''LP'', ''BO'', ''OS'') OR [Od] IS NULL OR [Do] IS NULL OR [Do] < [Od] OR Potvrdjeno IS NULL', N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_vOdsustvoPlan ima redove bez koda, perioda ili potvrde (' + CAST(@n AS nvarchar(10)) + N').'; END
    -- Odsustva od danas u stanicama sa planom (pregled).
    EXEC sp_executesql N'SELECT a.Izvor, a.IzvorID, a.DeSifra, p.MaticnaStanicaID, a.Kod, a.[Od], a.[Do], a.Potvrdjeno, a.DatumZahteva
        FROM planiranje.OP_vOdsustvoPlan a JOIN planiranje.OP_OsobljePlan p ON p.DeSifra = a.DeSifra
        JOIN planiranje.OP_TurnusStanica ts ON ts.MaticnaStanicaID = p.MaticnaStanicaID
        WHERE a.[Do] >= CAST(GETDATE() AS date) ORDER BY a.DeSifra, a.[Od]';
    -- Zahtev 6363 (OBRADOVIĆ STEFAN, 11.12.2026, odobren) mora biti potvrđen slobodan dan.
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_vOdsustvoPlan WHERE Izvor = N''ZAHTEV'' AND IzvorID = 6363 AND Kod = ''SD'' AND Potvrdjeno = 1', N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n <> 1 AND EXISTS (SELECT 1 FROM dbo.EvidencijaZahteva WHERE ID = 6363 AND Status = 2 AND VrstaZahtevaID = 1)
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: zahtev 6363 (slobodan dan, odobren) nije u pogledu kao potvrđen SD.'; END

    -- Šablon: za svaki turnus sa stavkama tačno jedan red po danu ciklusa / perioda.
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM (SELECT TurnusID, Dan FROM planiranje.OP_vTurnusSablon GROUP BY TurnusID, Dan HAVING COUNT(*) <> 1) x', N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_vTurnusSablon ima ' + CAST(@n AS nvarchar(10)) + N' dana sa više od jedne stavke.'; END
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM (SELECT TurnusID, MAX(Ciklus) AS C, COUNT(*) AS Dana FROM planiranje.OP_vTurnusSablon GROUP BY TurnusID) x WHERE x.C <> x.Dana', N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_vTurnusSablon: broj dana nije jednak ciklusu kod ' + CAST(@n AS nvarchar(10)) + N' turnusa.'; END
    -- Turnus bez stavke jednom: šablon isti kao dosadašnji ciklus (dužina = zbir dana stavki).
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM (SELECT s.TurnusID, SUM(CASE WHEN d.BrojDana > 1 THEN d.BrojDana ELSE 1 END) AS C FROM planiranje.OP_TurnusStavka s
                         JOIN planiranje.OP_TurnusPraviloDan d ON d.ID = s.PraviloDanID GROUP BY s.TurnusID HAVING MAX(CAST(s.JednomUPeriodu AS int)) = 0) a
                         LEFT JOIN (SELECT TurnusID, COUNT(*) AS Dana FROM planiranje.OP_vTurnusSablon GROUP BY TurnusID) b ON b.TurnusID = a.TurnusID
                         WHERE ISNULL(b.Dana, -1) <> a.C', N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: šablon turnusa bez stavke jednom se razlikuje od ciklusa (' + CAST(@n AS nvarchar(10)) + N' turnusa).'; END
    -- Šablon turnusa sa stavkom jednom (pregled: dan, stavka, pravilo).
    EXEC sp_executesql N'SELECT v.TurnusID, v.Ciklus, v.Dan + 1 AS DanPerioda, v.Poz, d.Naziv AS Pravilo, d.Tip, v.Prvi, v.Broji, v.Jednom
        FROM planiranje.OP_vTurnusSablon v JOIN planiranje.OP_TurnusPraviloDan d ON d.ID = v.PraviloDanID
        WHERE EXISTS (SELECT 1 FROM planiranje.OP_TurnusStavka s WHERE s.TurnusID = v.TurnusID AND s.JednomUPeriodu = 1)
        ORDER BY v.TurnusID, v.Dan';

    -- Postojeći podaci nepromenjeni (broj redova i kontrolni zbir).
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPlanDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Napomena, MaticnaStanicaID, Odsustvo)) FROM planiranje.OP_TurnusPlanDan;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPlanDanIstorija', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, PlanDanID, Radnja, Promenio, Uloga)) FROM planiranje.OP_TurnusPlanDanIstorija;
    INSERT #Broj SELECT N'POSLE', N'OP_Smena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, PlanDanID)) FROM planiranje.OP_Smena;
    INSERT #Broj SELECT N'POSLE', N'OP_OsobljePlan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, TurnusID, TurnusPomak, MaticnaStanicaID, Aktivan, Lekarski, PeriodicniIspit)) FROM planiranje.OP_OsobljePlan;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusStavka (bez nove kolone)', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, TurnusID, RB, PraviloDanID)) FROM planiranje.OP_TurnusStavka;
    INSERT #Broj SELECT N'POSLE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Aktivan, MesecPraviloID, Obrazac)) FROM planiranje.OP_Turnus;
    INSERT #Broj SELECT N'POSLE', N'OP_Odsustvo', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Vrsta, [Od], [Do], Napomena, RazlogID)) FROM planiranje.OP_Odsustvo;
    SELECT @n = COUNT(*) FROM #Broj a JOIN #Broj p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela
    WHERE a.Faza = N'POSLE' AND (ISNULL(a.Redova, -1) <> ISNULL(p.Redova, -1) OR ISNULL(a.Kontrola, -1) <> ISNULL(p.Kontrola, -1));
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: postojeći podaci su se promenili (' + CAST(@n AS nvarchar(10)) + N' tabela).'; END

    SELECT a.Tabela, p.Redova AS Pre, a.Redova AS Posle, CASE WHEN p.Kontrola IS NULL THEN N'' WHEN p.Kontrola = a.Kontrola THEN N'isti' ELSE N'RAZLIČIT' END AS KontrolniZbir
    FROM #Broj a LEFT JOIN #Broj p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela
    WHERE a.Faza = N'POSLE' ORDER BY a.Tabela;

    IF @greske > 0
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROVERA PALA (' + CAST(@greske AS nvarchar(10)) + N' grešaka) – ROLLBACK. Ništa nije upisano.';
    END
    ELSE IF @Commit = 1
    BEGIN
        COMMIT TRANSACTION;
        PRINT N'COMMIT – OP_065 upisana.';
    END
    ELSE
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROBA – ROLLBACK (provera prošla). Za upis postaviti @Commit = 1 (red INSERT #Cfg VALUES (1)).';
    END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    SET @poruka = N'OP_065 prekinuta, ROLLBACK: ' + ERROR_MESSAGE();
    RAISERROR(@poruka, 16, 1);
END CATCH
GO
