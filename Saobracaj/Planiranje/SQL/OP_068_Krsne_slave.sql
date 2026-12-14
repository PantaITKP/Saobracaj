/* =====================================================================
   OP_068_Krsne_slave.sql
   Krsne slave zaposlenih: šifarnik slava, slava radnika i dan slave kao neradni dan u turnusu (KP-26-12-14-Krsne slave).

   1. planiranje.OP_SlavaPokretna (Kod char(2), Naziv, PomakOdUskrsa): pokretni praznici kao pomak od pravoslavnog Uskrsa
      (LS = Lazareva subota, −8; ST = Svete Trojice, +49). Nov pokretni praznik = nov red (bez izmene koda i funkcija).
   2. planiranje.OP_Slava (ID, Naziv UNIQUE, Dan, Mesec, Pokretna → OP_SlavaPokretna, Aktivna, Izmenio, DatumIzmene).
      CHECK: (Dan i Mesec popunjeni i čine datum koji postoji svake godine, Pokretna NULL) ili (Dan i Mesec NULL, Pokretna popunjena).
   3. planiranje.OP_fPravoslavniUskrs(@Godina) (Meeus, julijanski + 13 dana, 1900–2099) i planiranje.OP_fDatumSlave(@SlavaID, @Godina).
   4. planiranje.OP_OsobljeSlava (DeSifra PK, SlavaID → OP_Slava, Napomena, Izmenio, DatumIzmene). dbo.Delavci se samo čita (bez FK).
   5. Šifarnik: 22 slave (samo one kojih nema, po nazivu).
   6. Uvoz slava radnika sa spiska (73 reda „Prezime Ime;DD.MM;slava“): aktivni radnici (DeSifStat A / G), bez razlike velikih
      i malih slova i kvačica (Đ = DJ, Č = Ć = C, Š = S, Ž = Z), „Prezime Ime“ ili „Ime Prezime“; dodatak u zagradi (maked, SMIT,
      KV, UE, Pesak) nije deo imena i služi samo za razlikovanje. Upisuju se samo jednoznačni; dvoznačni, nepronađeni i radnici
      koji već imaju slavu se ne upisuju (izlaz skripte).
   7. CK_OP_TurnusPlanDan_Odsustvo: dodat kod SL (Slava).
   8. Pogled planiranje.OP_vOdsustvoPlan: nov izvor SLAVA – za svaku slavu radnika jedan dan (Od = Do = datum slave) u godinama
      tekuća − 1 … tekuća + 2, Kod SL, Napomena = naziv slave, Izmenljiv 0, Potvrdjeno 1. Generisanje, dopuna i usklađivanje plana
      ga time vide kao potvrđeno odsustvo celog dana (kao SD).
   9. OP_fOdsustvoTekst: „Slava – <naziv>“ (ako stane u 30 znakova), inače „Slava“; OP_fSmenaOdsustvoTekst: SL → „Slava“.
   Postojeći plan (OP_TurnusPlanDan, OP_Smena), osoblje i odsustva se NE menjaju (broj redova i kontrolni zbir pre i posle).

   Pravila: SQL Server 2008 R2, nivo kompatibilnosti 80 (bez APPLY, THROW, IIF, CONCAT, FORMAT).
   Bez DROP TABLE i bez brisanja podataka. Može da se pokrene više puta.

   Pokretanje (@Commit je red „INSERT #Cfg VALUES (0); -- POTVRDI“ ispod):
     0 = proba: sve se izvrši i proveri, pa ROLLBACK (podrazumevano)
     1 = COMMIT, samo ako su sve provere prošle
   Iz PowerShell-a: Pokreni-OpSql.ps1 -Fajl OP_068_Krsne_slave.sql [-Potvrdi]
   (izlaz u OP_068_Krsne_slave.proba.log / .log). Posle: OP_004_Provera.sql (provere 45, 57, 58–60).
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

PRINT N'=== OP_068 | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';

/* ---------- Preduslovi: OP_062 (plan), OP_064 / OP_065 (odsustva) ---------- */
IF OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_vOdsustvoPlan', N'V') IS NULL
   OR COL_LENGTH(N'planiranje.OP_vOdsustvoPlan', N'Potvrdjeno') IS NULL
   OR OBJECT_ID(N'planiranje.OP_fOdsustvoTekst', N'FN') IS NULL
   OR OBJECT_ID(N'planiranje.OP_fSmenaOdsustvoTekst', N'FN') IS NULL
   OR OBJECT_ID(N'dbo.Delavci', N'U') IS NULL
BEGIN
    RAISERROR(N'OP_068: nedostaju plan turnusa (OP_062), odsustva (OP_064 / OP_065), OP_066 ili dbo.Delavci. Ništa nije menjano.', 16, 1);
    RETURN;
END

/* ---------- Stanje pre (podaci se ne smeju promeniti) ---------- */
CREATE TABLE #Broj (Faza nvarchar(10) COLLATE DATABASE_DEFAULT NOT NULL, Tabela nvarchar(100) COLLATE DATABASE_DEFAULT NOT NULL, Redova int NULL, Kontrola int NULL);
INSERT #Broj SELECT N'PRE', N'OP_TurnusPlanDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Napomena, MaticnaStanicaID, Odsustvo)) FROM planiranje.OP_TurnusPlanDan;
INSERT #Broj SELECT N'PRE', N'OP_TurnusPlanDanIstorija', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, PlanDanID, Radnja, Promenio, Uloga)) FROM planiranje.OP_TurnusPlanDanIstorija;
INSERT #Broj SELECT N'PRE', N'OP_Smena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, PlanDanID)) FROM planiranje.OP_Smena;
INSERT #Broj SELECT N'PRE', N'OP_OsobljePlan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, TurnusID, TurnusPomak, MaticnaStanicaID, Aktivan, Lekarski, PeriodicniIspit)) FROM planiranje.OP_OsobljePlan;
INSERT #Broj SELECT N'PRE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Aktivan, MesecPraviloID, Obrazac)) FROM planiranje.OP_Turnus;
INSERT #Broj SELECT N'PRE', N'OP_Odsustvo', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Vrsta, [Od], [Do], Napomena, RazlogID)) FROM planiranje.OP_Odsustvo;
INSERT #Broj SELECT N'PRE', N'dbo.Delavci', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, DeIme, DePriimek, DeSifStat)) FROM dbo.Delavci;
INSERT #Broj SELECT N'PRE', N'OP_vOdsustvoPlan (bez SLAVA)', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(Izvor, IzvorID, DeSifra, Kod, [Od], [Do], Potvrdjeno)) FROM planiranje.OP_vOdsustvoPlan WHERE Izvor <> N'SLAVA';
SELECT Faza, Tabela, Redova, Kontrola FROM #Broj;

/* ---------- Spisak za uvoz (korisnik, 14.12.2026) ---------- */
CREATE TABLE #Uvoz (RB int NOT NULL PRIMARY KEY, Linija nvarchar(200) COLLATE DATABASE_DEFAULT NOT NULL);
    INSERT #Uvoz (RB, Linija)
    SELECT 1, N'Anđelković Petar;19.12;Nikoljdan' UNION ALL
    SELECT 2, N'Anđelković Miroslav;14.01;Sveti Vasilije' UNION ALL
    SELECT 3, N'Babić Nenad;19.12;Nikoljdan' UNION ALL
    SELECT 4, N'Babić Predrag;LS;Lazareva subota' UNION ALL
    SELECT 5, N'Balović Vladan;27.10;Sveta Petka' UNION ALL
    SELECT 6, N'Bošković Zoran;31.10;Lučindan' UNION ALL
    SELECT 7, N'Bojović Zoran;27.01;Savindan' UNION ALL
    SELECT 8, N'Velinovski Jovo (maked);19.12;Nikoljdan' UNION ALL
    SELECT 9, N'Vukomanović Slobodan;31.10;Lučindan' UNION ALL
    SELECT 10, N'Vučković Goran;20.01;Jovandan' UNION ALL
    SELECT 11, N'Veličković Pera;19.12;Nikoljdan' UNION ALL
    SELECT 12, N'Grujić Boban;20.01;Jovandan' UNION ALL
    SELECT 13, N'Gogić Mihailo;19.12;Nikoljdan' UNION ALL
    SELECT 14, N'Gvojić Jovan;19.12;Nikoljdan' UNION ALL
    SELECT 15, N'Dimov Zoran;02.08;Ilindan' UNION ALL
    SELECT 16, N'Đorđević Boško;16.11;Đurđic' UNION ALL
    SELECT 17, N'Đuričić Zoran;16.02;Sveti Simeon' UNION ALL
    SELECT 18, N'Đurović Goran (SMIT);09.08;Pantelejmon' UNION ALL
    SELECT 19, N'Đurović Goran (KV);20.01;Jovandan' UNION ALL
    SELECT 20, N'Živanović Raša;21.11;Aranđelovdan' UNION ALL
    SELECT 21, N'Živković Željko;20.01;Jovandan' UNION ALL
    SELECT 22, N'Žikić Zoran;16.11;Đurđic' UNION ALL
    SELECT 23, N'Jevtić Dragan;LS;Lazareva subota' UNION ALL
    SELECT 24, N'Jančić Živan;20.01;Jovandan' UNION ALL
    SELECT 25, N'Jegarac Milovan;06.05;Đurđevdan' UNION ALL
    SELECT 26, N'Klevernić Dejan;20.01;Jovandan' UNION ALL
    SELECT 27, N'Kuručev Radovan;12.10;Miholjdan' UNION ALL
    SELECT 28, N'Kosić Duško;20.01;Jovandan' UNION ALL
    SELECT 29, N'Kostić Dragojle;06.05;Đurđevdan' UNION ALL
    SELECT 30, N'Kocevski Nikola (maked);19.12;Nikoljdan' UNION ALL
    SELECT 31, N'Lalić Dušan;19.12;Nikoljdan' UNION ALL
    SELECT 32, N'Maslaković Zoran;06.05;Đurđevdan' UNION ALL
    SELECT 33, N'Marković Nemanja (Pesak);06.05;Đurđevdan' UNION ALL
    SELECT 34, N'Matić Slaviša;08.11;Mitrovdan' UNION ALL
    SELECT 35, N'Milošević Mikica;16.11;Đurđic' UNION ALL
    SELECT 36, N'Milivojević Đorđe;20.01;Jovandan' UNION ALL
    SELECT 37, N'Milosavljević Danijel;21.11;Aranđelovdan' UNION ALL
    SELECT 38, N'Mrkić Đorđe;19.12;Nikoljdan' UNION ALL
    SELECT 39, N'Mićić Dobrivoje;LS;Lazareva subota' UNION ALL
    SELECT 40, N'Milošević Miloš;03.10;Sveti Evstatije' UNION ALL
    SELECT 41, N'Micić Pera;12.07;Petrovdan' UNION ALL
    SELECT 42, N'Nedeljković Dejan;20.01;Jovandan' UNION ALL
    SELECT 43, N'Nedeljković Radoica;27.10;Sveta Petka' UNION ALL
    SELECT 44, N'Nadlački Goran;31.10;Lučindan' UNION ALL
    SELECT 45, N'Nikolić Darko;19.12;Nikoljdan' UNION ALL
    SELECT 46, N'Nikolić Martin;19.12;Nikoljdan' UNION ALL
    SELECT 47, N'Nikolić Marko;19.12;Nikoljdan' UNION ALL
    SELECT 48, N'Paunović Mirko;20.01;Jovandan' UNION ALL
    SELECT 49, N'Petrović Slobodan;20.01;Jovandan' UNION ALL
    SELECT 50, N'Proševski Strahunja;14.11;Sveti vrači' UNION ALL
    SELECT 51, N'Paramentić Saša;19.12;Nikoljdan' UNION ALL
    SELECT 52, N'Petrović Žarko;19.12;Nikoljdan' UNION ALL
    SELECT 53, N'Petrović Miloš (UE);06.05;Đurđevdan' UNION ALL
    SELECT 54, N'Pomorišac Goran;21.11;Aranđelovdan' UNION ALL
    SELECT 55, N'Popović Zoran;16.11;Đurđic' UNION ALL
    SELECT 56, N'Rajnović Siniša;06.05;Đurđevdan' UNION ALL
    SELECT 57, N'Romanović Zlatko;19.12;Nikoljdan' UNION ALL
    SELECT 58, N'Sokolov Jordan;ST;Svete Trojice' UNION ALL
    SELECT 59, N'Stanojević Toplica;21.11;Aranđelovdan' UNION ALL
    SELECT 60, N'Stamenković Mladen;24.11;Mratindan' UNION ALL
    SELECT 61, N'Stokić Ratko;20.01;Jovandan' UNION ALL
    SELECT 62, N'Spasić Miloje;19.12;Nikoljdan' UNION ALL
    SELECT 63, N'Stankov Goran;16.11;Đurđic' UNION ALL
    SELECT 64, N'Trnjanac Mladen;19.12;Nikoljdan' UNION ALL
    SELECT 65, N'Trajković Luka;19.12;Nikoljdan' UNION ALL
    SELECT 66, N'Tamburić Aleksandar;19.12;Nikoljdan' UNION ALL
    SELECT 67, N'Trivković Boža;06.05;Đurđevdan' UNION ALL
    SELECT 68, N'Trivković Rade;06.05;Đurđevdan' UNION ALL
    SELECT 69, N'Tomić Aleksandar;18.12;Prepodobni Sava' UNION ALL
    SELECT 70, N'Ćebić Rade;26.11;Jovan Zlatousti' UNION ALL
    SELECT 71, N'Šijački Ivica;06.05;Đurđevdan' UNION ALL
    SELECT 72, N'Šobot Nedeljko;20.01;Jovandan' UNION ALL
    SELECT 73, N'Šimšić Aco;20.01;Jovandan';

-- Raščlanjeno: ime bez dodatka u zagradi, dodatak, datum (DD.MM ili LS / ST), naziv slave.
CREATE TABLE #Red (RB int NOT NULL PRIMARY KEY, Linija nvarchar(200) COLLATE DATABASE_DEFAULT NOT NULL,
                   Ime nvarchar(100) COLLATE DATABASE_DEFAULT NULL, Dodatak nvarchar(50) COLLATE DATABASE_DEFAULT NULL,
                   DatumTekst nvarchar(10) COLLATE DATABASE_DEFAULT NULL, Slava nvarchar(100) COLLATE DATABASE_DEFAULT NULL,
                   ImeN nvarchar(120) COLLATE Latin1_General_BIN NULL, DodatakN nvarchar(60) COLLATE Latin1_General_BIN NULL,
                   Kandidata int NULL, DeSifra int NULL, Neaktivnih int NULL, SlavaID int NULL, Status nvarchar(60) COLLATE DATABASE_DEFAULT NULL);
INSERT #Red (RB, Linija, Ime, Dodatak, DatumTekst, Slava)
SELECT  RB, Linija,
        LTRIM(RTRIM(CASE WHEN CHARINDEX(N'(', p.Deo1) > 0 THEN LEFT(p.Deo1, CHARINDEX(N'(', p.Deo1) - 1) ELSE p.Deo1 END)),
        CASE WHEN CHARINDEX(N'(', p.Deo1) > 0 AND CHARINDEX(N')', p.Deo1) > CHARINDEX(N'(', p.Deo1)
             THEN LTRIM(RTRIM(SUBSTRING(p.Deo1, CHARINDEX(N'(', p.Deo1) + 1, CHARINDEX(N')', p.Deo1) - CHARINDEX(N'(', p.Deo1) - 1))) END,
        LTRIM(RTRIM(LEFT(p.Ostatak, CHARINDEX(N';', p.Ostatak) - 1))),
        LTRIM(RTRIM(SUBSTRING(p.Ostatak, CHARINDEX(N';', p.Ostatak) + 1, 200)))
FROM (SELECT RB, Linija, LEFT(Linija, CHARINDEX(N';', Linija) - 1) AS Deo1, SUBSTRING(Linija, CHARINDEX(N';', Linija) + 1, 200) AS Ostatak FROM #Uvoz) p;
-- Poređenje bez razlike slova i kvačica: velika slova, Đ/Ð → DJ, Č/Ć → C, Š → S, Ž → Z, dvostruki razmaci → jedan.
UPDATE #Red SET
    ImeN = REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(UPPER(Ime) COLLATE Latin1_General_BIN, N'Đ', N'DJ'), N'Ð', N'DJ'), N'Č', N'C'), N'Ć', N'C'), N'Š', N'S'), N'Ž', N'Z'), N'  ', N' '),
    DodatakN = REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(UPPER(Dodatak) COLLATE Latin1_General_BIN, N'Đ', N'DJ'), N'Ð', N'DJ'), N'Č', N'C'), N'Ć', N'C'), N'Š', N'S'), N'Ž', N'Z');
CREATE TABLE #Rad (DeSifra int NOT NULL PRIMARY KEY, Aktivan bit NOT NULL, PI nvarchar(120) COLLATE Latin1_General_BIN NULL, IP nvarchar(120) COLLATE Latin1_General_BIN NULL);
INSERT #Rad (DeSifra, Aktivan, PI, IP)
SELECT  d.DeSifra, CASE WHEN d.DeSifStat IN ('A', 'G') THEN 1 ELSE 0 END,
        REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(UPPER(CAST(RTRIM(LTRIM(d.DePriimek)) + N' ' + RTRIM(LTRIM(d.DeIme)) AS nvarchar(80))) COLLATE Latin1_General_BIN, N'Đ', N'DJ'), N'Ð', N'DJ'), N'Č', N'C'), N'Ć', N'C'), N'Š', N'S'), N'Ž', N'Z'), N'  ', N' '),
        REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(UPPER(CAST(RTRIM(LTRIM(d.DeIme)) + N' ' + RTRIM(LTRIM(d.DePriimek)) AS nvarchar(80))) COLLATE Latin1_General_BIN, N'Đ', N'DJ'), N'Ð', N'DJ'), N'Č', N'C'), N'Ć', N'C'), N'Š', N'S'), N'Ž', N'Z'), N'  ', N' ')
FROM dbo.Delavci d
WHERE d.DeSifra IS NOT NULL;
CREATE TABLE #Kand (RB int NOT NULL, DeSifra int NOT NULL, PRIMARY KEY (RB, DeSifra));
INSERT #Kand (RB, DeSifra)
SELECT r.RB, d.DeSifra FROM #Red r JOIN #Rad d ON d.Aktivan = 1 AND (d.PI = r.ImeN OR d.IP = r.ImeN);
UPDATE r SET Kandidata = (SELECT COUNT(*) FROM #Kand k WHERE k.RB = r.RB),
             DeSifra = (SELECT MIN(k.DeSifra) FROM #Kand k WHERE k.RB = r.RB),
             Neaktivnih = (SELECT COUNT(*) FROM #Rad d WHERE d.Aktivan = 0 AND (d.PI = r.ImeN OR d.IP = r.ImeN))
FROM #Red r;
-- Dodatak u zagradi samo razlikuje više kandidata (kada je deo imena u Delavci); sam ne isključuje jedinog kandidata.
UPDATE r SET Kandidata = 1,
             DeSifra = (SELECT MIN(k.DeSifra) FROM #Kand k JOIN #Rad d ON d.DeSifra = k.DeSifra WHERE k.RB = r.RB AND d.PI LIKE N'%' + r.DodatakN + N'%')
FROM #Red r
WHERE r.Kandidata > 1 AND r.DodatakN IS NOT NULL
  AND (SELECT COUNT(*) FROM #Kand k JOIN #Rad d ON d.DeSifra = k.DeSifra WHERE k.RB = r.RB AND d.PI LIKE N'%' + r.DodatakN + N'%') = 1;

BEGIN TRY
    BEGIN TRANSACTION;

    /* ================= 1. Pokretni praznici ================= */
    IF OBJECT_ID(N'planiranje.OP_SlavaPokretna', N'U') IS NULL
    BEGIN
        EXEC (N'CREATE TABLE planiranje.OP_SlavaPokretna (
            Kod             char(2)       NOT NULL CONSTRAINT PK_OP_SlavaPokretna PRIMARY KEY,
            Naziv           nvarchar(100) NOT NULL,
            PomakOdUskrsa   smallint      NOT NULL CONSTRAINT CK_OP_SlavaPokretna_Pomak CHECK (PomakOdUskrsa BETWEEN -120 AND 120),
            Izmenio         nvarchar(100) NOT NULL CONSTRAINT DF_OP_SlavaPokretna_Izmenio DEFAULT (SUSER_SNAME()),
            DatumIzmene     datetime      NOT NULL CONSTRAINT DF_OP_SlavaPokretna_DatumIzmene DEFAULT (GETDATE()))');
        PRINT N'1. Tabela OP_SlavaPokretna napravljena.';
    END
    ELSE PRINT N'1. OP_SlavaPokretna već postoji.';
    EXEC (N'INSERT planiranje.OP_SlavaPokretna (Kod, Naziv, PomakOdUskrsa, Izmenio)
            SELECT x.Kod, x.Naziv, x.Pomak, N''OP_068'' FROM (SELECT ''LS'' AS Kod, N''Lazareva subota'' AS Naziv, -8 AS Pomak
                                                             UNION ALL SELECT ''ST'', N''Svete Trojice'', 49) x
            WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_SlavaPokretna p WHERE p.Kod = x.Kod);');

    /* ================= 2. Šifarnik slava ================= */
    IF OBJECT_ID(N'planiranje.OP_Slava', N'U') IS NULL
    BEGIN
        -- Datum mora postojati svake godine (29.02. nije dozvoljen).
        EXEC (N'CREATE TABLE planiranje.OP_Slava (
            ID          int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_OP_Slava PRIMARY KEY,
            Naziv       nvarchar(100) NOT NULL CONSTRAINT UQ_OP_Slava_Naziv UNIQUE,
            Dan         tinyint       NULL,
            Mesec       tinyint       NULL,
            Pokretna    char(2)       NULL CONSTRAINT FK_OP_Slava_Pokretna REFERENCES planiranje.OP_SlavaPokretna (Kod),
            Aktivna     bit           NOT NULL CONSTRAINT DF_OP_Slava_Aktivna DEFAULT (1),
            Izmenio     nvarchar(100) NOT NULL CONSTRAINT DF_OP_Slava_Izmenio DEFAULT (SUSER_SNAME()),
            DatumIzmene datetime      NOT NULL CONSTRAINT DF_OP_Slava_DatumIzmene DEFAULT (GETDATE()),
            CONSTRAINT CK_OP_Slava_Datum CHECK (
                   (Dan IS NOT NULL AND Mesec IS NOT NULL AND Pokretna IS NULL AND Mesec BETWEEN 1 AND 12
                    AND Dan BETWEEN 1 AND CASE WHEN Mesec = 2 THEN 28 WHEN Mesec IN (4, 6, 9, 11) THEN 30 ELSE 31 END)
                OR (Dan IS NULL AND Mesec IS NULL AND Pokretna IS NOT NULL)))');
        PRINT N'2. Tabela OP_Slava napravljena.';
    END
    ELSE PRINT N'2. OP_Slava već postoji.';

    /* ================= 3. Funkcije datuma ================= */
    -- Pravoslavni Uskrs: Meeus (julijanski kalendar) + 13 dana (važi 1900–2099).
    SET @sql = N'FUNCTION planiranje.OP_fPravoslavniUskrs (@Godina int)
RETURNS date
AS
BEGIN
    IF @Godina IS NULL OR @Godina < 1900 OR @Godina > 2099 RETURN NULL;
    DECLARE @a int, @b int, @c int, @d int, @e int, @mesec int, @dan int;
    SET @a = @Godina % 4;
    SET @b = @Godina % 7;
    SET @c = @Godina % 19;
    SET @d = (19 * @c + 15) % 30;
    SET @e = (2 * @a + 4 * @b - @d + 34) % 7;
    SET @mesec = (@d + @e + 114) / 31;
    SET @dan = (@d + @e + 114) % 31 + 1;
    RETURN DATEADD(day, 13, CAST(CAST(@Godina * 10000 + @mesec * 100 + @dan AS char(8)) AS date));
END';
    IF OBJECT_ID(N'planiranje.OP_fPravoslavniUskrs', N'FN') IS NULL SET @sql = N'CREATE ' + @sql; ELSE SET @sql = N'ALTER ' + @sql;
    EXEC sp_executesql @sql;
    -- Datum slave u godini: nepokretna = Dan.Mesec; pokretna = Uskrs + pomak iz OP_SlavaPokretna (NULL van 1900–2099).
    SET @sql = N'FUNCTION planiranje.OP_fDatumSlave (@SlavaID int, @Godina int)
RETURNS date
AS
BEGIN
    DECLARE @dan int, @mesec int, @pomak int, @pokretna char(2);
    IF @Godina IS NULL OR @Godina < 1900 OR @Godina > 2099 RETURN NULL;
    SELECT @dan = s.Dan, @mesec = s.Mesec, @pokretna = s.Pokretna, @pomak = p.PomakOdUskrsa
    FROM planiranje.OP_Slava s LEFT JOIN planiranje.OP_SlavaPokretna p ON p.Kod = s.Pokretna
    WHERE s.ID = @SlavaID;
    IF @mesec IS NOT NULL AND @dan IS NOT NULL AND @pokretna IS NULL
        RETURN CAST(CAST(@Godina * 10000 + @mesec * 100 + @dan AS char(8)) AS date);
    IF @pomak IS NOT NULL RETURN DATEADD(day, @pomak, planiranje.OP_fPravoslavniUskrs(@Godina));
    RETURN NULL;
END';
    IF OBJECT_ID(N'planiranje.OP_fDatumSlave', N'FN') IS NULL SET @sql = N'CREATE ' + @sql; ELSE SET @sql = N'ALTER ' + @sql;
    EXEC sp_executesql @sql;
    PRINT N'3. Funkcije OP_fPravoslavniUskrs i OP_fDatumSlave postavljene.';

    /* ================= 4. Slava radnika ================= */
    IF OBJECT_ID(N'planiranje.OP_OsobljeSlava', N'U') IS NULL
    BEGIN
        EXEC (N'CREATE TABLE planiranje.OP_OsobljeSlava (
            DeSifra     int           NOT NULL CONSTRAINT PK_OP_OsobljeSlava PRIMARY KEY,
            SlavaID     int           NOT NULL CONSTRAINT FK_OP_OsobljeSlava_Slava REFERENCES planiranje.OP_Slava (ID),
            Napomena    nvarchar(300) NULL,
            Izmenio     nvarchar(100) NOT NULL CONSTRAINT DF_OP_OsobljeSlava_Izmenio DEFAULT (SUSER_SNAME()),
            DatumIzmene datetime      NOT NULL CONSTRAINT DF_OP_OsobljeSlava_DatumIzmene DEFAULT (GETDATE()))');
        EXEC (N'CREATE INDEX IX_OP_OsobljeSlava_Slava ON planiranje.OP_OsobljeSlava (SlavaID)');
        PRINT N'4. Tabela OP_OsobljeSlava napravljena.';
    END
    ELSE PRINT N'4. OP_OsobljeSlava već postoji.';

    /* ================= 5. Šifarnik: 22 slave ================= */
    CREATE TABLE #Seed (Naziv nvarchar(100) COLLATE DATABASE_DEFAULT NOT NULL, Dan tinyint NULL, Mesec tinyint NULL, Pokretna char(2) COLLATE DATABASE_DEFAULT NULL);
    INSERT #Seed (Naziv, Dan, Mesec, Pokretna)
    SELECT N'Nikoljdan', 19, 12, NULL UNION ALL
    SELECT N'Sveti Vasilije', 14, 1, NULL UNION ALL
    SELECT N'Savindan', 27, 1, NULL UNION ALL
    SELECT N'Jovandan', 20, 1, NULL UNION ALL
    SELECT N'Sveta Petka', 27, 10, NULL UNION ALL
    SELECT N'Lučindan', 31, 10, NULL UNION ALL
    SELECT N'Ilindan', 2, 8, NULL UNION ALL
    SELECT N'Đurđic', 16, 11, NULL UNION ALL
    SELECT N'Sveti Simeon', 16, 2, NULL UNION ALL
    SELECT N'Pantelejmon', 9, 8, NULL UNION ALL
    SELECT N'Aranđelovdan', 21, 11, NULL UNION ALL
    SELECT N'Đurđevdan', 6, 5, NULL UNION ALL
    SELECT N'Miholjdan', 12, 10, NULL UNION ALL
    SELECT N'Mitrovdan', 8, 11, NULL UNION ALL
    SELECT N'Sveti Evstatije', 3, 10, NULL UNION ALL
    SELECT N'Petrovdan', 12, 7, NULL UNION ALL
    SELECT N'Sveti vrači', 14, 11, NULL UNION ALL
    SELECT N'Mratindan', 24, 11, NULL UNION ALL
    SELECT N'Prepodobni Sava', 18, 12, NULL UNION ALL
    SELECT N'Jovan Zlatousti', 26, 11, NULL UNION ALL
    SELECT N'Lazareva subota', NULL, NULL, 'LS' UNION ALL
    SELECT N'Svete Trojice', NULL, NULL, 'ST';
    SET @sql = N'INSERT planiranje.OP_Slava (Naziv, Dan, Mesec, Pokretna, Aktivna, Izmenio)
                 SELECT s.Naziv, s.Dan, s.Mesec, s.Pokretna, 1, N''OP_068'' FROM #Seed s
                 WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_Slava x WHERE x.Naziv = s.Naziv);
                 SELECT @x = @@ROWCOUNT;';
    EXEC sp_executesql @sql, N'@x int OUTPUT', @x = @n OUTPUT;
    PRINT N'5. Šifarnik slava: dodato ' + CAST(@n AS nvarchar(10)) + N' (od 22; ostale već postoje).';
    -- Postojeća slava istog naziva sa drugim datumom se ne menja (izbor korisnika), samo se navodi.
    EXEC sp_executesql N'SELECT N''Slava iz šifarnika sa drugim datumom (nije menjano)'' AS Napomena, x.ID, x.Naziv, x.Dan, x.Mesec, x.Pokretna, s.Dan AS DanSpisak, s.Mesec AS MesecSpisak, s.Pokretna AS PokretnaSpisak
        FROM planiranje.OP_Slava x JOIN #Seed s ON s.Naziv = x.Naziv
        WHERE ISNULL(x.Dan, 0) <> ISNULL(s.Dan, 0) OR ISNULL(x.Mesec, 0) <> ISNULL(s.Mesec, 0) OR ISNULL(x.Pokretna, '''') <> ISNULL(s.Pokretna, '''')';

    /* ================= 6. Uvoz slava radnika ================= */
    -- Slava po nazivu sa spiska; datum sa spiska mora odgovarati šifarniku (DD.MM ili LS / ST).
    EXEC sp_executesql N'UPDATE r SET SlavaID = s.ID FROM #Red r JOIN planiranje.OP_Slava s ON s.Naziv = r.Slava
        WHERE (s.Pokretna IS NOT NULL AND s.Pokretna = r.DatumTekst)
           OR (s.Pokretna IS NULL AND RIGHT(N''0'' + CAST(s.Dan AS nvarchar(2)), 2) + N''.'' + RIGHT(N''0'' + CAST(s.Mesec AS nvarchar(2)), 2) = r.DatumTekst)';
    -- Radnik koga pogađa više redova spiska sa različitim slavama je dvoznačan (npr. dva „Đurović Goran“, a u Delavci jedan aktivan).
    UPDATE r SET Status = CASE
            WHEN r.SlavaID IS NULL THEN N'SLAVA NIJE U ŠIFARNIKU ILI DATUM SE NE SLAŽE'
            WHEN r.Kandidata > 1 THEN N'DVOZNAČNO – više aktivnih radnika'
            WHEN r.Kandidata = 1 AND EXISTS (SELECT 1 FROM #Red r2 WHERE r2.RB <> r.RB AND r2.Kandidata = 1 AND r2.DeSifra = r.DeSifra
                                               AND ISNULL(r2.SlavaID, -1) <> ISNULL(r.SlavaID, -1))
                 THEN N'DVOZNAČNO – isti radnik u više redova sa različitom slavom'
            WHEN r.Kandidata = 1 THEN N'JEDNOZNAČNO'
            WHEN r.Neaktivnih > 0 THEN N'NIJE UPISANO – pronađen samo neaktivan radnik'
            ELSE N'NIJE PRONAĐEN' END
    FROM #Red r;
    -- Upis samo jednoznačnih; radnik koji već ima slavu se ne menja (ponovno pokretanje i izmene korisnika ostaju).
    EXEC sp_executesql N'UPDATE r SET Status = CASE WHEN o.SlavaID = r.SlavaID THEN N''VEĆ UPISANO (ista slava)'' ELSE N''NIJE UPISANO – radnik već ima drugu slavu'' END
        FROM #Red r JOIN planiranje.OP_OsobljeSlava o ON o.DeSifra = r.DeSifra WHERE r.Status = N''JEDNOZNAČNO''';
    SET @sql = N'INSERT planiranje.OP_OsobljeSlava (DeSifra, SlavaID, Napomena, Izmenio)
                 SELECT r.DeSifra, r.SlavaID, CASE WHEN r.Dodatak IS NOT NULL THEN N''Spisak: '' + r.Dodatak END, N''OP_068 uvoz''
                 FROM #Red r WHERE r.Status = N''JEDNOZNAČNO''
                   AND r.RB = (SELECT MIN(r2.RB) FROM #Red r2 WHERE r2.DeSifra = r.DeSifra AND r2.Status = N''JEDNOZNAČNO'');
                 SELECT @x = @@ROWCOUNT;';
    EXEC sp_executesql @sql, N'@x int OUTPUT', @x = @n OUTPUT;
    UPDATE #Red SET Status = N'UPISANO' WHERE Status = N'JEDNOZNAČNO';
    SELECT @m = COUNT(*) FROM #Red;
    PRINT N'6. Uvoz slava radnika: upisano ' + CAST(@n AS nvarchar(10)) + N' od ' + CAST(@m AS nvarchar(10)) + N' redova spiska.';
    SELECT Status, COUNT(*) AS Redova FROM #Red GROUP BY Status ORDER BY Status;
    SELECT N'Nije upisano' AS Uvoz, r.RB, r.Linija, r.Status, r.Kandidata AS AktivnihKandidata, r.DeSifra, r.Neaktivnih,
           (SELECT MIN(d.DeSifra) FROM #Rad d WHERE d.Aktivan = 0 AND (d.PI = r.ImeN OR d.IP = r.ImeN)) AS NeaktivanDeSifra
    FROM #Red r WHERE r.Status NOT IN (N'UPISANO', N'VEĆ UPISANO (ista slava)') ORDER BY r.Status, r.RB;

    /* ================= 7. Kod SL u planu ================= */
    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'planiranje.OP_TurnusPlanDan')
                   AND name = N'CK_OP_TurnusPlanDan_Odsustvo' AND definition LIKE N'%''SL''%')
    BEGIN
        IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'planiranje.OP_TurnusPlanDan') AND name = N'CK_OP_TurnusPlanDan_Odsustvo')
            EXEC (N'ALTER TABLE planiranje.OP_TurnusPlanDan DROP CONSTRAINT CK_OP_TurnusPlanDan_Odsustvo');
        EXEC (N'ALTER TABLE planiranje.OP_TurnusPlanDan WITH CHECK ADD CONSTRAINT CK_OP_TurnusPlanDan_Odsustvo
                CHECK (Odsustvo IN (''GO'', ''SD'', ''LP'', ''BO'', ''OS'', ''IL'', ''IP'', ''SL''))');
        PRINT N'7. CK_OP_TurnusPlanDan_Odsustvo: dodat kod SL.';
    END
    ELSE PRINT N'7. CK_OP_TurnusPlanDan_Odsustvo već ima SL.';

    /* ================= 8. Pogled odsustava: izvor SLAVA ================= */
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
                          AND CAST(ds.VremeOd AS date) <= CAST(ez.DatumDo AS date) AND CAST(ds.VremeDo AS date) >= CAST(ez.DatumOd AS date))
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
    PRINT N'8. Pogled OP_vOdsustvoPlan: izvor SLAVA (Kod SL).';

    /* ================= 9. Tekst odsustva ================= */
    EXEC (N'ALTER FUNCTION planiranje.OP_fOdsustvoTekst (@DeSifra int, @Datum date)
RETURNS nvarchar(30)
AS
BEGIN
    DECLARE @k char(2), @od time(0), @do time(0), @nap nvarchar(600);
    SELECT TOP 1 @k = Kod, @od = OdVreme, @do = DoVreme, @nap = Napomena FROM planiranje.OP_vOdsustvoPlan
    WHERE DeSifra = @DeSifra AND @Datum >= [Od] AND @Datum <= [Do] AND Potvrdjeno = 1
    ORDER BY CASE WHEN OdVreme IS NULL THEN 0 ELSE 1 END, [Od] DESC, IzvorID DESC;
    IF @k IS NULL RETURN NULL;
    IF @k = ''LP'' AND @od IS NOT NULL AND @do IS NOT NULL
        RETURN N''Lekarski ''
             + CASE WHEN DATEPART(minute, @od) = 0 THEN LEFT(CONVERT(nvarchar(8), @od, 108), 2) ELSE LEFT(CONVERT(nvarchar(8), @od, 108), 5) END
             + NCHAR(8211)
             + CASE WHEN DATEPART(minute, @do) = 0 THEN LEFT(CONVERT(nvarchar(8), @do, 108), 2) ELSE LEFT(CONVERT(nvarchar(8), @do, 108), 5) END;
    -- Krsna slava: „Slava – Nikoljdan“ kada stane u 30 znakova, inače „Slava“.
    IF @k = ''SL''
        RETURN CASE WHEN @nap IS NOT NULL AND LEN(@nap) > 0 AND LEN(@nap) <= 22 THEN N''Slava '' + NCHAR(8211) + N'' '' + @nap ELSE N''Slava'' END;
    RETURN CASE @k WHEN ''GO'' THEN N''Godišnji'' WHEN ''SD'' THEN N''Slobodan'' WHEN ''LP'' THEN N''Lekarski'' WHEN ''BO'' THEN N''Bolovanje'' ELSE N''Ostalo'' END;
END');
    EXEC (N'ALTER FUNCTION planiranje.OP_fSmenaOdsustvoTekst (@DeSifra int, @Datum date, @Odsustvo char(2), @Smena nvarchar(30), @Radna bit)
RETURNS nvarchar(30)
AS
BEGIN
    DECLARE @t nvarchar(30);
    IF @Odsustvo = ''IL'' RETURN N''Istekao lekarski'';
    IF @Odsustvo = ''IP'' RETURN N''Istekao periodični'';
    SET @t = planiranje.OP_fOdsustvoTekst(@DeSifra, @Datum);
    IF @t IS NULL
        RETURN CASE WHEN @Odsustvo IS NULL THEN @Smena
                    ELSE CASE @Odsustvo WHEN ''GO'' THEN N''Godišnji'' WHEN ''SD'' THEN N''Slobodan'' WHEN ''LP'' THEN N''Lekarski'' WHEN ''BO'' THEN N''Bolovanje''
                                        WHEN ''SL'' THEN N''Slava'' ELSE N''Ostalo'' END END;
    IF @Odsustvo IS NOT NULL OR @Smena IS NULL OR ISNULL(@Radna, 0) = 0 RETURN @t;
    RETURN LEFT(@Smena + N'', '' + @t, 30);
END');
    PRINT N'9. Funkcije OP_fOdsustvoTekst / OP_fSmenaOdsustvoTekst: kod SL.';

    /* ================= Provere ================= */
    -- Pravoslavni Uskrs (zadato): 2025 = 20.04., 2026 = 12.04., 2027 = 02.05., 2028 = 16.04.
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM (SELECT 2025 AS G, CAST(''20250420'' AS date) AS D UNION ALL SELECT 2026, ''20260412''
                         UNION ALL SELECT 2027, ''20270502'' UNION ALL SELECT 2028, ''20280416'') t
                         WHERE ISNULL(planiranje.OP_fPravoslavniUskrs(t.G), ''19000101'') <> t.D', N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: OP_fPravoslavniUskrs ne daje zadate datume (' + CAST(@n AS nvarchar(10)) + N' godina).'; END
    EXEC sp_executesql N'SELECT g.number AS Godina, CONVERT(nvarchar(10), planiranje.OP_fPravoslavniUskrs(g.number), 104) AS Uskrs,
               CONVERT(nvarchar(10), planiranje.OP_fDatumSlave((SELECT ID FROM planiranje.OP_Slava WHERE Pokretna = ''LS'' AND Naziv = N''Lazareva subota''), g.number), 104) AS LazarevaSubota,
               CONVERT(nvarchar(10), planiranje.OP_fDatumSlave((SELECT ID FROM planiranje.OP_Slava WHERE Pokretna = ''ST'' AND Naziv = N''Svete Trojice''), g.number), 104) AS SveteTrojice,
               CONVERT(nvarchar(10), planiranje.OP_fDatumSlave((SELECT ID FROM planiranje.OP_Slava WHERE Naziv = N''Nikoljdan''), g.number), 104) AS Nikoljdan
        FROM master.dbo.spt_values g WHERE g.type = ''P'' AND g.number BETWEEN 2025 AND 2028 ORDER BY g.number';
    -- Pokretne: LS = subota, ST = nedelja (DATEDIFF od poznate nedelje 07.01.1900 nezavisno od DATEFIRST).
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_Slava s JOIN master.dbo.spt_values g ON g.type = ''P'' AND g.number BETWEEN 1990 AND 2060
                         WHERE s.Pokretna IN (''LS'', ''ST'')
                           AND DATEDIFF(day, ''19000107'', planiranje.OP_fDatumSlave(s.ID, g.number)) % 7 <> CASE s.Pokretna WHEN ''LS'' THEN 6 ELSE 0 END',
                       N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: Lazareva subota nije subota ili Svete Trojice nisu nedelja (' + CAST(@n AS nvarchar(10)) + N').'; END
    -- Šifarnik: svih 22 sa datumom; nijedna slava bez datuma.
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM #Seed s WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_Slava x WHERE x.Naziv = s.Naziv)', N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: u šifarniku nedostaje ' + CAST(@n AS nvarchar(10)) + N' slava.'; END
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM planiranje.OP_Slava s WHERE planiranje.OP_fDatumSlave(s.ID, YEAR(GETDATE())) IS NULL', N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: ' + CAST(@n AS nvarchar(10)) + N' slava bez datuma ove godine.'; END
    -- Pogled: tačno 4 dana (godine) po radniku sa slavom, svi SL, potvrđeni, nepromenljivi.
    EXEC sp_executesql N'SELECT @x = (SELECT COUNT(*) * 4 FROM planiranje.OP_OsobljeSlava) - (SELECT COUNT(*) FROM planiranje.OP_vOdsustvoPlan WHERE Izvor = N''SLAVA'' AND Kod = ''SL'' AND Potvrdjeno = 1 AND Izmenljiv = 0 AND [Od] = [Do])',
                       N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n <> 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: pogled OP_vOdsustvoPlan nema 4 dana slave po radniku (razlika ' + CAST(@n AS nvarchar(10)) + N').'; END
    EXEC sp_executesql N'SELECT Izvor, Potvrdjeno, Kod, COUNT(*) AS Redova, MIN([Od]) AS PrviOd, MAX([Do]) AS PoslednjiDo FROM planiranje.OP_vOdsustvoPlan GROUP BY Izvor, Potvrdjeno, Kod ORDER BY Izvor, Potvrdjeno, Kod';
    -- Tekst: radnik sa Nikoljdanom na Nikoljdan ove godine.
    EXEC sp_executesql N'SELECT TOP 3 os.DeSifra, s.Naziv, planiranje.OP_fDatumSlave(s.ID, YEAR(GETDATE())) AS Datum,
               planiranje.OP_fOdsustvoKod(os.DeSifra, planiranje.OP_fDatumSlave(s.ID, YEAR(GETDATE()))) AS Kod,
               planiranje.OP_fOdsustvoTekst(os.DeSifra, planiranje.OP_fDatumSlave(s.ID, YEAR(GETDATE()))) AS Tekst,
               planiranje.OP_fSmenaOdsustvoTekst(os.DeSifra, planiranje.OP_fDatumSlave(s.ID, YEAR(GETDATE())), NULL, NULL, 0) AS SmenaTekst
        FROM planiranje.OP_OsobljeSlava os JOIN planiranje.OP_Slava s ON s.ID = os.SlavaID ORDER BY CASE WHEN s.Naziv = N''Nikoljdan'' THEN 0 ELSE 1 END, os.DeSifra';
    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'planiranje.OP_TurnusPlanDan') AND name = N'CK_OP_TurnusPlanDan_Odsustvo'
                   AND (definition LIKE N'%''SL''%' OR definition IS NULL))
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: CK_OP_TurnusPlanDan_Odsustvo nema SL.'; END
    IF OBJECT_ID(N'planiranje.CK_OP_Slava_Datum', N'C') IS NULL OR OBJECT_ID(N'planiranje.UQ_OP_Slava_Naziv', N'UQ') IS NULL OR OBJECT_ID(N'planiranje.FK_OP_OsobljeSlava_Slava', N'F') IS NULL
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: nedostaje CHECK, UNIQUE ili FK šifarnika slava.'; END
    -- Uvoz: upisano tačno koliko je jednoznačnih redova, nijedan dvoznačan radnik.
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM #Red r WHERE r.Status = N''UPISANO''
                           AND NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljeSlava o WHERE o.DeSifra = r.DeSifra AND o.SlavaID = r.SlavaID)', N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: ' + CAST(@n AS nvarchar(10)) + N' upisanih redova nije u OP_OsobljeSlava.'; END
    EXEC sp_executesql N'SELECT @x = COUNT(*) FROM #Red r JOIN planiranje.OP_OsobljeSlava o ON o.DeSifra = r.DeSifra
                         WHERE r.Status LIKE N''DVOZNAČNO%'' AND o.Izmenio = N''OP_068 uvoz''', N'@x int OUTPUT', @x = @n OUTPUT;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: dvoznačan radnik je upisan uvozom (' + CAST(@n AS nvarchar(10)) + N').'; END

    -- Postojeći podaci nepromenjeni (broj redova i kontrolni zbir).
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPlanDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Napomena, MaticnaStanicaID, Odsustvo)) FROM planiranje.OP_TurnusPlanDan;
    INSERT #Broj SELECT N'POSLE', N'OP_TurnusPlanDanIstorija', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, PlanDanID, Radnja, Promenio, Uloga)) FROM planiranje.OP_TurnusPlanDanIstorija;
    INSERT #Broj SELECT N'POSLE', N'OP_Smena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, PlanDanID)) FROM planiranje.OP_Smena;
    INSERT #Broj SELECT N'POSLE', N'OP_OsobljePlan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, TurnusID, TurnusPomak, MaticnaStanicaID, Aktivan, Lekarski, PeriodicniIspit)) FROM planiranje.OP_OsobljePlan;
    INSERT #Broj SELECT N'POSLE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Aktivan, MesecPraviloID, Obrazac)) FROM planiranje.OP_Turnus;
    INSERT #Broj SELECT N'POSLE', N'OP_Odsustvo', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Vrsta, [Od], [Do], Napomena, RazlogID)) FROM planiranje.OP_Odsustvo;
    INSERT #Broj SELECT N'POSLE', N'dbo.Delavci', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, DeIme, DePriimek, DeSifStat)) FROM dbo.Delavci;
    INSERT #Broj SELECT N'POSLE', N'OP_vOdsustvoPlan (bez SLAVA)', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(Izvor, IzvorID, DeSifra, Kod, [Od], [Do], Potvrdjeno)) FROM planiranje.OP_vOdsustvoPlan WHERE Izvor <> N'SLAVA';
    SELECT @n = COUNT(*) FROM #Broj a JOIN #Broj p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela
    WHERE a.Faza = N'POSLE' AND (ISNULL(a.Redova, -1) <> ISNULL(p.Redova, -1) OR ISNULL(a.Kontrola, -1) <> ISNULL(p.Kontrola, -1));
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: postojeći podaci su se promenili (' + CAST(@n AS nvarchar(10)) + N' tabela).'; END

    SELECT a.Tabela, p.Redova AS Pre, a.Redova AS Posle, CASE WHEN p.Kontrola IS NULL THEN N'' WHEN p.Kontrola = a.Kontrola THEN N'isti' ELSE N'RAZLIČIT' END AS KontrolniZbir
    FROM #Broj a LEFT JOIN #Broj p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela
    WHERE a.Faza = N'POSLE' ORDER BY a.Tabela;
    EXEC sp_executesql N'SELECT (SELECT COUNT(*) FROM planiranje.OP_SlavaPokretna) AS Pokretnih, (SELECT COUNT(*) FROM planiranje.OP_Slava) AS Slava,
                                (SELECT COUNT(*) FROM planiranje.OP_OsobljeSlava) AS RadnikaSaSlavom';

    IF @greske > 0
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROVERA PALA (' + CAST(@greske AS nvarchar(10)) + N' grešaka) – ROLLBACK. Ništa nije upisano.';
    END
    ELSE IF @Commit = 1
    BEGIN
        COMMIT TRANSACTION;
        PRINT N'COMMIT – OP_068 upisana.';
    END
    ELSE
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROBA – ROLLBACK (provera prošla). Za upis postaviti @Commit = 1 (red INSERT #Cfg VALUES (1)).';
    END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    SET @poruka = N'OP_068 prekinuta, ROLLBACK: ' + ERROR_MESSAGE();
    RAISERROR(@poruka, 16, 1);
END CATCH
GO
