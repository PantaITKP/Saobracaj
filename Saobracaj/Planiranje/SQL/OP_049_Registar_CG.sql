/* =====================================================================
   OP_049_Registar_CG.sql
   Registar pruga Crne Gore (ŽICG, Izjava o mreži 2026, važi za RV 2025/2026)
   i mreža CG za računanje daljina (Lead / Ponude, Planiranje).

   Izvor: izjava-o-mrezi-2026-CrnaGora.pdf, 2.596.607 bajtova,
          SHA256 778ed90814b171543487a56b6aa78290c0e8c2b457ceb009db66a7ba135b9af1
          Prilog 4 (stacionaže, dužine, Vmax), Prilog 5 (dužine vozova),
          Prilog 8 (merodavni nagibi), Prilog 14 (vrsta mesta), 3.1–3.3, 3.11, 3.12.

   Šta radi:
   1. OP_RegistarVerzija dobija kolonu Drzava (postojeći redovi = SRB), a jedinstvena
      „važeća“ verzija postaje jedna PO DRŽAVI (indeks UX_OP_RegistarVerzija_Vazeca
      na Drzava, Status). Srpska važeća verzija ostaje ista (isti ID, isti status).
   2. Nova verzija „Izjava o mreži 2026 ŽICG“ (Drzava MNE, VAZECA) sa 3 pruge:
        CG1  Vrbnica gr. – Bijelo Polje – Podgorica – Bar   (MAGISTRALNA, broj 191, elektro)
        CG3  Podgorica – Tuzi – Tuzi gr. (Bajze)           (MAGISTRALNA, broj 192, dizel)
        CG2  Nikšić – Podgorica                            (REGIONALNA,  broj 291, elektro)
      ŽICG kategorije: CG1 međunarodna glavna, CG3 međunarodna sporedna, CG2 regionalna.
   3. Stanice CG u OP_Stanice: postojeći red istog naziva van Srbije (npr. iz dbo.stanice,
      sa IzvorniID za Largo) se preuzima, ostale se dodaju. RegKljuc = 'CG:<naziv>'.
      Granica sa Srbijom je POSTOJEĆA stanica „Vrbnica gr.“ (Kod 157230, km 287+438,7
      je ista tačka u oba registra) – njen red se NE menja.
   4. OP_PrugaMesto (51 mesto) i OP_MrezaVeza (48 novih deonica, Izvor REGISTAR).
      Mreža CG je vezana za Srbiju samo u Vrbnica gr., pa se nijedna ruta unutar
      Srbije ne menja.

   Šta NE radi: ne menja nijedan red Srbije (OP_Stanice SRB, OP_Pruga/OP_PrugaMesto
   srpske verzije, postojeće veze OP_MrezaVeza) – provera 5.1 to dokazuje kontrolnim
   zbirom pre i posle, i ako se bilo šta promeni ide ROLLBACK. Ništa se ne briše; dbo se
   ne dira. Koordinate novih stanica ostaju prazne (unose se na ekranu Mreža i stanice).
   Komercijalni (DIUM) km za CG ne postoji: za deo rute u CG Lead nudi mrežni km.

   Posle COMMIT-a: pre sledećeg uvoza Registar.xlsx (Srbija) mora biti puštena verzija
   programa sa izmenom RegistarRepo (arhivira samo srpsku važeću verziju). Stari program
   bi pri uvozu pao na jedinstvenom indeksu (uvoz se vraća, ništa se ne pokvari).

   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT samo ako sve kritične provere prođu).
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_049_Registar_CG.sql [-Potvrdi]  ili SSMS.
   - #CfgCG: oznaka države za NOVE stanice (postojećim stanicama ostaje njihova).
   Baza: SQL Server 2008 R2, nivo kompatibilnosti 80 (bez MERGE, CTE i ROW_NUMBER).
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
SET ARITHABORT ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET NOEXEC OFF;
GO
-- Ponovno pokretanje u istoj konekciji (SSMS): privremene tabele prethodnog pokretanja se brišu.
-- Otvorena transakcija iz prethodnog pokretanja se NE vraća automatski – skripta staje.
IF @@TRANCOUNT > 0
BEGIN
    RAISERROR(N'OP_049: u ovoj konekciji je otvorena transakcija (@@TRANCOUNT = %d) – uradite ROLLBACK ili otvorite novi prozor.', 16, 1, @@TRANCOUNT);
    SET NOEXEC ON;
END
IF OBJECT_ID(N'tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
IF OBJECT_ID(N'tempdb..#CfgCG') IS NOT NULL DROP TABLE #CfgCG;
IF OBJECT_ID(N'tempdb..#Krit') IS NOT NULL DROP TABLE #Krit;
IF OBJECT_ID(N'tempdb..#Gotovo') IS NOT NULL DROP TABLE #Gotovo;
IF OBJECT_ID(N'tempdb..#Pre') IS NOT NULL DROP TABLE #Pre;
IF OBJECT_ID(N'tempdb..#St') IS NOT NULL DROP TABLE #St;
IF OBJECT_ID(N'tempdb..#Pr') IS NOT NULL DROP TABLE #Pr;
IF OBJECT_ID(N'tempdb..#M') IS NOT NULL DROP TABLE #M;
IF OBJECT_ID(N'tempdb..#V') IS NOT NULL DROP TABLE #V;
GO
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
CREATE TABLE #CfgCG (Drzava nvarchar(10) COLLATE DATABASE_DEFAULT NOT NULL);
INSERT #CfgCG VALUES (N'MNE');
CREATE TABLE #Krit (Provera nvarchar(300) COLLATE DATABASE_DEFAULT NOT NULL, Broj decimal(18,3) NULL);
CREATE TABLE #Gotovo (Korak int NOT NULL);
CREATE TABLE #Pre (SrbVerzijaID int NULL, SrbPruga int NULL, SrbMesta int NULL, SrbMestaChk int NULL,
                   VezaMaxID int NULL, VezaBroj int NULL, VezaChk int NULL, StaniceSrbBroj int NULL, StaniceSrbChk int NULL,
                   GranicaID int NULL);
GO
/* ---------- Preduslovi ---------- */
DECLARE @g nvarchar(400);
IF OBJECT_ID(N'planiranje.OP_RegistarVerzija', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_Pruga', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_PrugaMesto', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_MrezaVeza', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_Stanice', N'U') IS NULL
    SET @g = N'Nema tabela registra i mreže (OP_001).';
ELSE IF COL_LENGTH('planiranje.OP_Stanice', 'RegKljuc') IS NULL OR COL_LENGTH('planiranje.OP_Pruga', 'Sifra') IS NULL
     OR COL_LENGTH('planiranje.OP_MrezaVeza', 'KmIzvor') IS NULL OR COL_LENGTH('planiranje.OP_PrugaMesto', 'RegKljuc') IS NULL
    SET @g = N'Nema kolona iz OP_009_MrezaSema.sql.';
ELSE IF (SELECT COUNT(*) FROM planiranje.OP_RegistarVerzija WHERE Status = N'VAZECA') <> 1
    SET @g = N'Mora postojati tačno jedna važeća verzija Registra (srpska) – OP_049 je možda već puštena.';
ELSE IF EXISTS (SELECT 1 FROM planiranje.OP_Pruga WHERE Sifra IN (N'CG1', N'CG2', N'CG3'))
     OR EXISTS (SELECT 1 FROM planiranje.OP_Stanice WHERE RegKljuc LIKE N'CG:%')
    SET @g = N'Pruge ili stanice CG već postoje – ništa se ne menja.';
ELSE IF (SELECT COUNT(*) FROM planiranje.OP_Stanice WHERE Kod = N'157230' AND GranicniPrelaz = 1 AND DuplikatOd IS NULL) <> 1
    SET @g = N'Ne postoji tačno jedna stanica „Vrbnica gr.“ (Kod 157230, GranicniPrelaz = 1) – granica sa CG nije jednoznačna.';
ELSE IF NOT EXISTS (SELECT 1 FROM planiranje.OP_MrezaVeza v JOIN planiranje.OP_Stanice s ON s.ID IN (v.StanicaAID, v.StanicaBID)
                    WHERE s.Kod = N'157230' AND s.GranicniPrelaz = 1 AND v.Aktivna = 1)
    SET @g = N'Vrbnica gr. (Kod 157230) nema aktivnu vezu u mreži Srbije.';
IF @g IS NOT NULL
BEGIN
    RAISERROR(N'OP_049: %s', 16, 1, @g);
    SET NOEXEC ON;
END
GO
/* ---------- Stanje Srbije pre (za proveru 5.1) ---------- */
INSERT #Pre (SrbVerzijaID) SELECT ID FROM planiranje.OP_RegistarVerzija WHERE Status = N'VAZECA';
UPDATE #Pre SET
    SrbPruga    = (SELECT COUNT(*) FROM planiranje.OP_Pruga p WHERE p.RegistarVerzijaID = #Pre.SrbVerzijaID),
    SrbMesta    = (SELECT COUNT(*) FROM planiranje.OP_PrugaMesto m JOIN planiranje.OP_Pruga p ON p.ID = m.PrugaID WHERE p.RegistarVerzijaID = #Pre.SrbVerzijaID),
    SrbMestaChk = (SELECT CHECKSUM_AGG(BINARY_CHECKSUM(m.ID, m.PrugaID, m.RB, m.StanicaID, m.StacionazaM, m.RastojanjeDoSledecegM, m.Aktivno))
                   FROM planiranje.OP_PrugaMesto m JOIN planiranje.OP_Pruga p ON p.ID = m.PrugaID WHERE p.RegistarVerzijaID = #Pre.SrbVerzijaID),
    VezaMaxID   = (SELECT MAX(ID) FROM planiranje.OP_MrezaVeza),
    VezaBroj    = (SELECT COUNT(*) FROM planiranje.OP_MrezaVeza),
    VezaChk     = (SELECT CHECKSUM_AGG(BINARY_CHECKSUM(ID, StanicaAID, StanicaBID, DuzinaKm, PrugaID, Elektrificirana, Aktivna, KiM, Vmax, OsovinskoT))
                   FROM planiranje.OP_MrezaVeza),
    StaniceSrbBroj = (SELECT COUNT(*) FROM planiranje.OP_Stanice WHERE Drzava = N'SRB'),
    StaniceSrbChk  = (SELECT CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, NazivCir, Drzava, Aktivna, DuplikatOd, RegKljuc, Pruge, Granicna, GranicniPrelaz,
                                                          Latitude, Longitude, IzvorniID, Kod, UIC, VrstaKod, Izvor))
                      FROM planiranje.OP_Stanice WHERE Drzava = N'SRB'),
    GranicaID   = (SELECT ID FROM planiranje.OP_Stanice WHERE Kod = N'157230' AND GranicniPrelaz = 1 AND DuplikatOd IS NULL);
SELECT N'PRE' AS Stanje, p.*, (SELECT Naziv FROM planiranje.OP_Stanice WHERE ID = p.GranicaID) AS Granica FROM #Pre p;
GO

/* ---------- Podaci iz Izjave o mreži 2026 ---------- */
-- Stanice: Kljuc = naziv bez kvačica, velikim slovima (RegKljuc = 'CG:' + Kljuc).
-- Max dužina voza i koloseci su iz Priloga 5 za prugu Bijelo Polje – Bar (za Nikšić – Podgorica iz te pruge).
CREATE TABLE #St (
    Kljuc nvarchar(40) COLLATE DATABASE_DEFAULT NOT NULL PRIMARY KEY,
    Naziv nvarchar(100) COLLATE DATABASE_DEFAULT NOT NULL,
    NazivCir nvarchar(100) COLLATE DATABASE_DEFAULT NOT NULL,
    Alt nvarchar(100) COLLATE DATABASE_DEFAULT NULL,          -- drugi naziv za uparivanje sa postojećom stanicom
    VrstaMesta nvarchar(40) COLLATE DATABASE_DEFAULT NOT NULL,
    VrstaKod int NOT NULL,
    Granicna bit NOT NULL,
    GranicniPrelaz bit NOT NULL,
    Cvor bit NOT NULL,
    OtvorenaZa nvarchar(10) COLLATE DATABASE_DEFAULT NULL,
    Vaga nvarchar(10) COLLATE DATABASE_DEFAULT NULL,
    Pruge nvarchar(200) COLLATE DATABASE_DEFAULT NOT NULL,
    MaxAB int NULL, KolAB nvarchar(30) COLLATE DATABASE_DEFAULT NULL,
    MaxBA int NULL, KolBA nvarchar(30) COLLATE DATABASE_DEFAULT NULL,
    ID int NULL,
    Nacin nvarchar(20) COLLATE DATABASE_DEFAULT NULL,         -- SRB_GRANICA / POSTOJECA / NOVA
    Kandidata int NULL);
INSERT #St (Kljuc, Naziv, NazivCir, Alt, VrstaMesta, VrstaKod, Granicna, GranicniPrelaz, Cvor, OtvorenaZa, Vaga, Pruge, MaxAB, KolAB, MaxBA, KolBA) VALUES
(N'VRBNICA GR',        N'Vrbnica gr.',        N'Врбница гр.',        NULL,              N'drzavna granica', 15, 0, 1, 0, NULL,  NULL,    N'M7, CG1', NULL, NULL, NULL, NULL),
(N'BIJELO POLJE',      N'Bijelo Polje',       N'Бијело Поље',        N'Bjelo Polje',    N'stanica',    1, 1, 0, 0, N'P/T', N'100 t', N'CG1', 694, N'3, 4 i 5', 694, N'3, 4 i 5'),
(N'LJESNICA',          N'Lješnica',           N'Љешница',            NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG1', NULL, NULL, NULL, NULL),
(N'KRUSEVO',           N'Kruševo',            N'Крушево',            NULL,              N'ukrsnica',   2, 0, 0, 0, N'P',   NULL,    N'CG1', 657, N'2 i 3', 669, N'2 i 3'),
(N'RAVNA RIJEKA',      N'Ravna Rijeka',       N'Равна Ријека',       NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG1', NULL, NULL, NULL, NULL),
(N'SLIJEPAC MOST',     N'Slijepač Most',      N'Слијепач Мост',      NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG1', NULL, NULL, NULL, NULL),
(N'MIJATOVO KOLO',     N'Mijatovo Kolo',      N'Мијатово Коло',      NULL,              N'ukrsnica',   2, 0, 0, 0, N'P',   NULL,    N'CG1', 553, N'2 i 3', 556, N'2 i 3'),
(N'ZARI',              N'Žari',               N'Жари',               NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG1', NULL, NULL, NULL, NULL),
(N'MOJKOVAC',          N'Mojkovac',           N'Мојковац',           NULL,              N'stanica',    1, 0, 0, 0, N'P/T', NULL,    N'CG1', 505, N'2, 3 i 4', 506, N'2, 3 i 4'),
(N'STITARICKA RIJEKA', N'Štitarička Rijeka',  N'Штитаричка Ријека',  NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG1', NULL, NULL, NULL, NULL),
(N'TREBALJEVO',        N'Trebaljevo',         N'Требаљево',          NULL,              N'ukrsnica',   2, 0, 0, 0, N'P',   NULL,    N'CG1', 573, N'1 i 2', 572, N'1 i 2'),
(N'OBLUTAK',           N'Oblutak',            N'Облутак',            NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG1', NULL, NULL, NULL, NULL),
(N'KOLASIN',           N'Kolašin',            N'Колашин',            NULL,              N'stanica',    1, 0, 0, 0, N'P/T', NULL,    N'CG1', 601, N'3 i 4', 601, N'3 i 4'),
(N'PADEZ',             N'Padež',              N'Падеж',              NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG1', NULL, NULL, NULL, NULL),
(N'MATESEVO',          N'Mateševo',           N'Матешево',           NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG1', NULL, NULL, NULL, NULL),
(N'KOS',               N'Kos',                N'Кос',                NULL,              N'ukrsnica',   2, 0, 0, 0, N'P',   NULL,    N'CG1', 592, N'2 i 3', 594, N'2 i 3'),
(N'SELISTE',           N'Selište',            N'Селиште',            NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG1', NULL, NULL, NULL, NULL),
(N'TREBESICA',         N'Trebešica',          N'Требешица',          NULL,              N'stanica',    1, 0, 0, 0, N'P',   NULL,    N'CG1', 578, N'3 i 4', 577, N'3 i 4'),
(N'KRUSEVACKI POTOK',  N'Kruševački Potok',   N'Крушевачки Поток',   NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG1', NULL, NULL, NULL, NULL),
(N'LUTOVO',            N'Lutovo',             N'Лутово',             NULL,              N'ukrsnica',   2, 0, 0, 0, N'P',   NULL,    N'CG1', 532, N'2 i 3', 532, N'2 i 3'),
(N'PELEV BRIJEG',      N'Pelev Brijeg',       N'Пелев Бријег',       NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG1', NULL, NULL, NULL, NULL),
(N'BRATONOZICI',       N'Bratonožići',        N'Братоножићи',        NULL,              N'ukrsnica',   2, 0, 0, 0, N'P',   NULL,    N'CG1', 508, N'2 i 3', 509, N'2 i 3'),
(N'PODKRS',            N'Podkrš',             N'Подкрш',             NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG1', NULL, NULL, NULL, NULL),
(N'BIOCE',             N'Bioče',              N'Биоче',              NULL,              N'ukrsnica',   2, 0, 0, 0, N'P',   NULL,    N'CG1', 510, N'1 i 2', 507, N'1 i 2'),
(N'ZLATICA',           N'Zlatica',            N'Златица',            NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG1', NULL, NULL, NULL, NULL),
(N'PODGORICA',         N'Podgorica',          N'Подгорица',          N'Titograd',       N'stanica',    1, 0, 0, 1, N'P/T', NULL,    N'CG1, CG2, CG3', 665, N'4, 5, 6, 7 i 8', 635, N'3, 4, 5, 6, 7 i 8'),
(N'AERODROM',          N'Aerodrom',           N'Аеродром',           NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG1', NULL, NULL, NULL, NULL),
(N'GOLUBOVCI',         N'Golubovci',          N'Голубовци',          NULL,              N'stanica',    1, 0, 0, 0, N'P',   NULL,    N'CG1', 589, N'2, 3 i 4', 598, N'2, 3 i 4'),
(N'MORACA',            N'Morača',             N'Морача',             NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG1', NULL, NULL, NULL, NULL),
(N'ZETA',              N'Zeta',               N'Зета',               NULL,              N'ukrsnica',   2, 0, 0, 0, N'P',   NULL,    N'CG1', 595, N'2 i 3', 594, N'2 i 3'),
(N'VRANJINA',          N'Vranjina',           N'Врањина',            NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG1', NULL, NULL, NULL, NULL),
(N'VIRPAZAR',          N'Virpazar',           N'Вирпазар',           NULL,              N'stanica',    1, 0, 0, 0, N'P',   NULL,    N'CG1', 698, N'2, 3 i 4', 687, N'2, 3 i 4'),
(N'CRMNICA',           N'Crmnica',            N'Црмница',            NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG1', NULL, NULL, NULL, NULL),
(N'SUTOMORE',          N'Sutomore',           N'Сутоморе',           NULL,              N'stanica',    1, 0, 0, 0, N'P',   NULL,    N'CG1', 569, N'2 i 3', 590, N'2 i 3'),
(N'SUSANJ',            N'Šušanj',             N'Шушањ',              NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG1', NULL, NULL, NULL, NULL),
(N'BAR',               N'Bar',                N'Бар',                NULL,              N'stanica',    1, 0, 0, 0, N'P/T', N'100 t', N'CG1', 700, N'1, 2 i 3', 700, N'1, 2 i 3'),
(N'NIKSIC',            N'Nikšić',             N'Никшић',             NULL,              N'stanica',    1, 0, 0, 0, N'P/T', N'100 t', N'CG2', 610, N'2', 610, N'2'),
(N'STUBICA',           N'Stubica',            N'Стубица',            NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG2', NULL, NULL, NULL, NULL),
(N'DABOVICI',          N'Dabovići',           N'Дабовићи',           NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG2', NULL, NULL, NULL, NULL),
(N'OSTROG',            N'Ostrog',             N'Острог',             NULL,              N'ukrsnica',   2, 0, 0, 0, N'P',   NULL,    N'CG2', 532, N'3', 532, N'3'),
(N'SOBAJICI',          N'Šobajići',           N'Шобајићи',           NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG2', NULL, NULL, NULL, NULL),
(N'SUMANOVICA BARE',   N'Šumanovića Bare',    N'Шумановића Баре',    N'Bare Šumanovića',N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG2', NULL, NULL, NULL, NULL),
(N'SLAP',              N'Slap',               N'Слап',               NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG2', NULL, NULL, NULL, NULL),
(N'DANILOVGRAD',       N'Danilovgrad',        N'Даниловград',        NULL,              N'stanica',    1, 0, 0, 0, N'P/T', NULL,    N'CG2', 537, N'1, 2 i 3', 537, N'1, 2 i 3'),
(N'LJUTOTUK',          N'Ljutotuk',           N'Љутотук',            NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG2', NULL, NULL, NULL, NULL),
(N'SPUZ',              N'Spuž',               N'Спуж',               NULL,              N'ukrsnica',   2, 0, 0, 0, N'P',   NULL,    N'CG2', 620, N'3', 620, N'3'),
(N'PRICELJE',          N'Pričelje',           N'Причеље',            NULL,              N'stajaliste', 3, 0, 0, 0, N'P',   NULL,    N'CG2', NULL, NULL, NULL, NULL),
(N'TUZI',              N'Tuzi',               N'Тузи',               NULL,              N'stanica',    1, 1, 0, 0, N'T',   NULL,    N'CG3', 641, N'3', 642, N'3'),
(N'TUZI GR',           N'Tuzi gr.',           N'Тузи гр.',           N'Državna granica (Bajze)', N'drzavna granica', 15, 0, 1, 0, NULL, NULL, N'CG3', NULL, NULL, NULL, NULL);

CREATE TABLE #Pr (
    Sifra nvarchar(6) COLLATE DATABASE_DEFAULT NOT NULL PRIMARY KEY,
    RedniBroj int NOT NULL,
    Naziv nvarchar(300) COLLATE DATABASE_DEFAULT NOT NULL,
    NazivCir nvarchar(300) COLLATE DATABASE_DEFAULT NOT NULL,
    Kategorija nvarchar(20) COLLATE DATABASE_DEFAULT NOT NULL,
    KatMesta nvarchar(10) COLLATE DATABASE_DEFAULT NOT NULL,
    Elektro bit NOT NULL,
    OcekivanoKm decimal(10,3) NOT NULL,       -- zbir dužina dionica iz Priloga 4
    ID int NULL);
INSERT #Pr VALUES
(N'CG1', 191, N'(Prijepolje teretna) - Vrbnica - drzavna granica - Bijelo Polje - Podgorica - Bar', N'(Пријепоље теретна) - Врбница - државна граница - Бијело Поље - Подгорица - Бар', N'MAGISTRALNA', N'M', 1, 167.408, NULL),
(N'CG3', 192, N'Podgorica - Tuzi - drzavna granica - (Bajze)',                                   N'Подгорица - Тузи - државна граница - (Бајзе)',                                   N'MAGISTRALNA', N'M', 0,  24.741, NULL),
(N'CG2', 291, N'Niksic - Podgorica',                                                              N'Никшић - Подгорица',                                                              N'REGIONALNA',  N'R', 1,  56.216, NULL);

-- Mesta po pruzi, smer A -> B (kao naziv pruge). DoSledM = dužina dionice do sledećeg mesta (m, Prilog 4);
-- Vmax, Uspon i Pad važe za dionicu OD ovog mesta do sledećeg (Prilog 4 i Prilog 8, smer A -> B).
-- Max dužina voza i koloseci po smeru su iz Priloga 5 za tu prugu.
CREATE TABLE #M (
    Pruga nvarchar(6) COLLATE DATABASE_DEFAULT NOT NULL,
    RB int NOT NULL,
    Kljuc nvarchar(40) COLLATE DATABASE_DEFAULT NOT NULL,
    StacM decimal(12,2) NOT NULL,
    DoSledM decimal(12,2) NULL,
    Vmax int NULL,
    Uspon decimal(6,2) NULL, Pad decimal(6,2) NULL,
    MaxAB int NULL, KolAB nvarchar(30) COLLATE DATABASE_DEFAULT NULL,
    MaxBA int NULL, KolBA nvarchar(30) COLLATE DATABASE_DEFAULT NULL,
    PRIMARY KEY (Pruga, RB));
INSERT #M (Pruga, RB, Kljuc, StacM, DoSledM, Vmax, Uspon, Pad, MaxAB, KolAB, MaxBA, KolBA) VALUES
(N'CG1',  1, N'VRBNICA GR',        287438.70,  9498.80, 80,  8,  5, NULL, NULL, NULL, NULL),
(N'CG1',  2, N'BIJELO POLJE',      296937.50,  2930.50, 80, 18,  6, 694, N'3, 4 i 5', 694, N'3, 4 i 5'),
(N'CG1',  3, N'LJESNICA',          299868.00,  4369.00, 80, 18,  6, NULL, NULL, NULL, NULL),
(N'CG1',  4, N'KRUSEVO',           304237.00,  4093.00, 80, 18,  0, 657, N'2 i 3', 669, N'2 i 3'),
(N'CG1',  5, N'RAVNA RIJEKA',      308330.00,  2140.00, 80, 18,  0, NULL, NULL, NULL, NULL),
(N'CG1',  6, N'SLIJEPAC MOST',     310470.00,  3163.53, 80, 18,  0, NULL, NULL, NULL, NULL),
(N'CG1',  7, N'MIJATOVO KOLO',     313633.53,  2966.47, 80, 16, 10, 553, N'2 i 3', 556, N'2 i 3'),
(N'CG1',  8, N'ZARI',              316600.00,  4738.71, 80, 16, 10, NULL, NULL, NULL, NULL),
(N'CG1',  9, N'MOJKOVAC',          321338.71,  3077.29, 80, 18,  0, 505, N'2, 3 i 4', 506, N'2, 3 i 4'),
(N'CG1', 10, N'STITARICKA RIJEKA', 324416.00,  6699.46, 80, 18,  0, NULL, NULL, NULL, NULL),
(N'CG1', 11, N'TREBALJEVO',        331115.46,  3684.54, 80, 17,  2, 573, N'1 i 2', 572, N'1 i 2'),
(N'CG1', 12, N'OBLUTAK',           334800.00,  5849.97, 80, 17,  2, NULL, NULL, NULL, NULL),
(N'CG1', 13, N'KOLASIN',           340649.97,  3190.03, 80,  2, 17, 601, N'3 i 4', 601, N'3 i 4'),
(N'CG1', 14, N'PADEZ',             343840.00,  3310.00, 80,  2, 17, NULL, NULL, NULL, NULL),
(N'CG1', 15, N'MATESEVO',          347150.00,  4317.75, 80,  2, 17, NULL, NULL, NULL, NULL),
(N'CG1', 16, N'KOS',               351467.75,  2542.25, 80,  0, 24, 592, N'2 i 3', 594, N'2 i 3'),
(N'CG1', 17, N'SELISTE',           354010.00,  4785.25, 80,  0, 24, NULL, NULL, NULL, NULL),
(N'CG1', 18, N'TREBESICA',         358795.25,  5694.75, 50,  0, 24, 578, N'3 i 4', 577, N'3 i 4'),
(N'CG1', 19, N'KRUSEVACKI POTOK',  364490.00,  5114.39, 50,  0, 24, NULL, NULL, NULL, NULL),
(N'CG1', 20, N'LUTOVO',            369604.39,  4301.61, 50,  0, 24, 532, N'2 i 3', 532, N'2 i 3'),
(N'CG1', 21, N'PELEV BRIJEG',      373906.00,  5204.50, 50,  0, 24, NULL, NULL, NULL, NULL),
(N'CG1', 22, N'BRATONOZICI',       379110.50,  4469.50, 60,  0, 24, 508, N'2 i 3', 509, N'2 i 3'),
(N'CG1', 23, N'PODKRS',            383580.00,  5991.16, 60,  0, 24, NULL, NULL, NULL, NULL),
(N'CG1', 24, N'BIOCE',             389571.16, 10884.84, 60,  2, 25, 510, N'1 i 2', 507, N'1 i 2'),
(N'CG1', 25, N'ZLATICA',           400456.00,  4687.04, 60,  2, 25, NULL, NULL, NULL, NULL),
(N'CG1', 26, N'PODGORICA',         405143.04,  7936.96, 70,  0,  6, 665, N'4, 5, 6, 7 i 8', 635, N'3, 4, 5, 6, 7 i 8'),
(N'CG1', 27, N'AERODROM',          413080.00,  2749.50, 70,  0,  6, NULL, NULL, NULL, NULL),
(N'CG1', 28, N'GOLUBOVCI',         415829.50,  3299.50, 70,  0,  1, 589, N'2, 3 i 4', 598, N'2, 3 i 4'),
(N'CG1', 29, N'MORACA',            419129.00,  5279.00, 70,  0,  1, NULL, NULL, NULL, NULL),
(N'CG1', 30, N'ZETA',              424408.00,  3206.00, 70,  0,  1, 595, N'2 i 3', 594, N'2 i 3'),
(N'CG1', 31, N'VRANJINA',          427614.00,  6506.00, 70,  1,  2, NULL, NULL, NULL, NULL),
(N'CG1', 32, N'VIRPAZAR',          434120.00,  3425.00, 70,  8,  0, 698, N'2, 3 i 4', 687, N'2, 3 i 4'),
(N'CG1', 33, N'CRMNICA',           437545.00,  8602.80, 70,  4,  3, NULL, NULL, NULL, NULL),  -- 2.062,80 m (70 km/h) + tunel Sozina 6.540 m (80 km/h)
(N'CG1', 34, N'SUTOMORE',          446147.80,  5911.20, 70,  0,  8, 569, N'2 i 3', 590, N'2 i 3'),
(N'CG1', 35, N'SUSANJ',            452059.00,  2788.00, 70,  0,  8, NULL, NULL, NULL, NULL),
(N'CG1', 36, N'BAR',               454847.00,     NULL, NULL, NULL, NULL, 700, N'1, 2 i 3', 700, N'1, 2 i 3'),
(N'CG3',  1, N'PODGORICA',              0.00, 13683.00, 70,  6,  8, 665, N'4, 5, 6, 7 i 8', 635, N'3, 4, 5, 6, 7 i 8'),
(N'CG3',  2, N'TUZI',               13683.00, 11057.59, 70,  4,  7, 641, N'3', 642, N'3'),
(N'CG3',  3, N'TUZI GR',            24740.59,     NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL),
(N'CG2',  1, N'NIKSIC',               293.00,  8719.00, 75,  2, 25, 610, N'2', 610, N'2'),
(N'CG2',  2, N'STUBICA',             9012.00,  5428.26, 75,  2, 25, NULL, NULL, NULL, NULL),
(N'CG2',  3, N'DABOVICI',           14440.26,  2873.82, 75,  2, 25, NULL, NULL, NULL, NULL),
(N'CG2',  4, N'OSTROG',             17314.08,  3720.92, 75,  1, 25, 532, N'3', 532, N'3'),
(N'CG2',  5, N'SOBAJICI',           21035.00,  2299.24, 75,  1, 25, NULL, NULL, NULL, NULL),
(N'CG2',  6, N'SUMANOVICA BARE',    23334.24,  2283.35, 75,  1, 25, NULL, NULL, NULL, NULL),
(N'CG2',  7, N'SLAP',               25617.59,  8807.91, 75,  1, 25, NULL, NULL, NULL, NULL),
(N'CG2',  8, N'DANILOVGRAD',        34425.50,  3850.80, 60,  7,  7, 537, N'1, 2 i 3', 537, N'1, 2 i 3'),
(N'CG2',  9, N'LJUTOTUK',           38276.30,  5468.70, 60,  7,  7, NULL, NULL, NULL, NULL),
(N'CG2', 10, N'SPUZ',               43745.00,  3199.67, 60,  8,  6, 620, N'3', 620, N'3'),
(N'CG2', 11, N'PRICELJE',           46944.87,  9563.56, 60,  8,  6, NULL, NULL, NULL, NULL),
(N'CG2', 12, N'PODGORICA',          56508.43,     NULL, NULL, NULL, NULL, 628, N'4, 5, 6, 7 i 8', 632, N'3, 4, 5, 6, 7 i 8');
SELECT N'Podaci' AS Korak, (SELECT COUNT(*) FROM #St) AS Stanica, (SELECT COUNT(*) FROM #Pr) AS Pruga, (SELECT COUNT(*) FROM #M) AS Mesta,
       (SELECT COUNT(*) FROM #M m WHERE NOT EXISTS (SELECT 1 FROM #St s WHERE s.Kljuc = m.Kljuc)) AS MestaBezStanice;
GO

BEGIN TRAN;
GO
/* ---------- 1. OP_RegistarVerzija.Drzava i važeća verzija po državi ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_049: transakcija nije otvorena – ostatak se ne izvršava.', 16, 1); SET NOEXEC ON; END
GO
IF COL_LENGTH('planiranje.OP_RegistarVerzija', 'Drzava') IS NULL
BEGIN
    EXEC sys.sp_executesql N'ALTER TABLE planiranje.OP_RegistarVerzija ADD Drzava nvarchar(3) NOT NULL CONSTRAINT DF_OP_RegistarVerzija_Drzava DEFAULT (N''SRB'');';
    PRINT N'1. Dodata kolona OP_RegistarVerzija.Drzava (postojeće verzije = SRB).';
END
GO
-- Stari indeks (samo Status) dozvoljava jednu važeću verziju ukupno; novi jednu po državi.
IF EXISTS (SELECT 1 FROM sys.indexes i WHERE i.object_id = OBJECT_ID(N'planiranje.OP_RegistarVerzija') AND i.name = N'UX_OP_RegistarVerzija_Vazeca')
   AND NOT EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.indexes i ON i.object_id = ic.object_id AND i.index_id = ic.index_id
                   JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                   WHERE i.object_id = OBJECT_ID(N'planiranje.OP_RegistarVerzija') AND i.name = N'UX_OP_RegistarVerzija_Vazeca' AND c.name = N'Drzava')
BEGIN
    EXEC sys.sp_executesql N'DROP INDEX UX_OP_RegistarVerzija_Vazeca ON planiranje.OP_RegistarVerzija;';
    PRINT N'1. Uklonjen stari indeks UX_OP_RegistarVerzija_Vazeca (Status).';
END
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.OP_RegistarVerzija') AND name = N'UX_OP_RegistarVerzija_Vazeca')
BEGIN
    EXEC sys.sp_executesql N'CREATE UNIQUE INDEX UX_OP_RegistarVerzija_Vazeca ON planiranje.OP_RegistarVerzija(Drzava, Status) WHERE Status = N''VAZECA'';';
    PRINT N'1. Indeks UX_OP_RegistarVerzija_Vazeca (Drzava, Status), važeća verzija po državi.';
END
GO
/* ---------- 2. Verzija CG ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_049: transakcija nije otvorena – ostatak se ne izvršava.', 16, 1); SET NOEXEC ON; END
GO
CREATE TABLE #V (ID int NOT NULL);
EXEC sys.sp_executesql N'
INSERT planiranje.OP_RegistarVerzija (Naziv, OriginalniNaziv, Sha256, Status, BrojRedova, Izvor, Uvezao, Potvrdio, Potvrdjeno, Napomena, Drzava)
VALUES (N''Izjava o mreži 2026 ŽICG (Crna Gora)'', N''izjava-o-mrezi-2026-CrnaGora.pdf'',
        ''778ed90814b171543487a56b6aa78290c0e8c2b457ceb009db66a7ba135b9af1'', N''VAZECA'', 51, N''IZJAVA_PDF'', N''OP_049'', N''OP_049'', SYSDATETIME(),
        N''Željeznička infrastruktura Crne Gore, Izjava o mreži 2026 (RV 2025/2026, 14.12.2025–12.12.2026). Prilozi 4, 5, 8, 14. Uneto skriptom OP_049 (04.12.2026).'', N''MNE'');
INSERT #V SELECT CAST(SCOPE_IDENTITY() AS int);';
SELECT N'2. Verzija CG' AS Korak, ID FROM #V;
GO
/* ---------- 3. Stanice CG ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_049: transakcija nije otvorena – ostatak se ne izvršava.', 16, 1); SET NOEXEC ON; END
GO
-- 3a. Granica sa Srbijom: postojeća stanica Vrbnica gr. (ne menja se).
UPDATE #St SET ID = (SELECT GranicaID FROM #Pre), Nacin = N'SRB_GRANICA' WHERE Kljuc = N'VRBNICA GR';

-- 3b. Postojeća stanica van Srbije istog naziva, koja nije u Registru Srbije ni na nekoj pruzi:
--     preuzima se (zadržava ID, IzvorniID i koordinate). Kod više kandidata prednost ima onaj sa IzvorniID (veza sa Largom).
UPDATE k SET ID = x.ID, Kandidata = x.N, Nacin = N'POSTOJECA'
FROM #St k
JOIN (SELECT k2.Kljuc, ISNULL(MIN(CASE WHEN s.IzvorniID IS NOT NULL THEN s.ID END), MIN(s.ID)) AS ID, COUNT(*) AS N
      FROM #St k2
      JOIN planiranje.OP_Stanice s
        ON (LTRIM(RTRIM(s.Naziv)) COLLATE Latin1_General_CI_AI = k2.Naziv COLLATE Latin1_General_CI_AI
            OR LTRIM(RTRIM(s.Naziv)) COLLATE Latin1_General_CI_AI = k2.Alt COLLATE Latin1_General_CI_AI
            OR LTRIM(RTRIM(s.Naziv)) COLLATE Latin1_General_CI_AI LIKE k2.Naziv COLLATE Latin1_General_CI_AI + N' (%')
      WHERE k2.Nacin IS NULL
        AND s.DuplikatOd IS NULL AND s.RegKljuc IS NULL AND ISNULL(s.Drzava, N'') <> N'SRB'
        AND NOT EXISTS (SELECT 1 FROM planiranje.OP_PrugaMesto m WHERE m.StanicaID = s.ID)
      GROUP BY k2.Kljuc) x ON x.Kljuc = k.Kljuc;

SELECT N'3b. preuzeta postojeća stanica' AS Korak, k.Naziv AS NazivIzjava, s.ID, s.Naziv AS NazivSada, s.Drzava, s.IzvorniID, s.Kod, s.Aktivna, s.Latitude, s.Longitude, k.Kandidata
FROM #St k JOIN planiranje.OP_Stanice s ON s.ID = k.ID WHERE k.Nacin = N'POSTOJECA' ORDER BY k.Naziv;
SELECT N'3b. VIŠE KANDIDATA – uzet jedan, ostale proveriti (Spoji duplikate)' AS Korak, k.Naziv, s.ID, s.Naziv AS Stanica, s.Drzava, s.IzvorniID
FROM #St k JOIN planiranje.OP_Stanice s
  ON (LTRIM(RTRIM(s.Naziv)) COLLATE Latin1_General_CI_AI = k.Naziv COLLATE Latin1_General_CI_AI
      OR LTRIM(RTRIM(s.Naziv)) COLLATE Latin1_General_CI_AI = k.Alt COLLATE Latin1_General_CI_AI
      OR LTRIM(RTRIM(s.Naziv)) COLLATE Latin1_General_CI_AI LIKE k.Naziv COLLATE Latin1_General_CI_AI + N' (%')
WHERE k.Kandidata > 1 AND s.ID <> k.ID AND s.DuplikatOd IS NULL AND s.RegKljuc IS NULL AND ISNULL(s.Drzava, N'') <> N'SRB'
ORDER BY k.Naziv, s.ID;
-- Za ručnu proveru: stanice van Srbije sa sličnim nazivom koje NISU preuzete (npr. „Bijelo Polje gr.“, „Bar luka“).
SELECT N'3b. slično ime, nije preuzeto (informativno)' AS Korak, k.Naziv AS NazivIzjava, s.ID, s.Naziv, s.Drzava, s.IzvorniID, s.RegKljuc, s.Aktivna
FROM #St k JOIN planiranje.OP_Stanice s ON s.Naziv COLLATE Latin1_General_CI_AI LIKE k.Naziv COLLATE Latin1_General_CI_AI + N'%'
WHERE k.Nacin <> N'SRB_GRANICA' AND ISNULL(s.Drzava, N'') <> N'SRB' AND s.ID <> ISNULL(k.ID, -1) AND LEN(k.Naziv) >= 4
ORDER BY k.Naziv, s.ID;

-- 3c. Ažuriranje preuzetih (Drzava ostaje ako je upisana; NazivStari čuva stari naziv).
UPDATE s SET
    NazivStari = CASE WHEN LTRIM(RTRIM(s.Naziv)) COLLATE Latin1_General_CS_AS <> k.Naziv COLLATE Latin1_General_CS_AS THEN s.Naziv ELSE s.NazivStari END,
    Naziv = k.Naziv, NazivCir = k.NazivCir, NazivRegistar = k.Naziv, AltNazivi = ISNULL(s.AltNazivi, k.Alt), RegKljuc = N'CG:' + k.Kljuc,
    Drzava = CASE WHEN NULLIF(LTRIM(RTRIM(s.Drzava)), N'') IS NULL THEN (SELECT Drzava FROM #CfgCG) ELSE s.Drzava END,
    VrstaMesta = k.VrstaMesta, VrstaKod = k.VrstaKod, Granicna = CASE WHEN k.Granicna = 1 THEN 1 ELSE s.Granicna END,
    GranicniPrelaz = k.GranicniPrelaz, AdministrativnaLinija = 0, KiM = 0, Pruge = k.Pruge, Cvor = k.Cvor, OtvorenaZa = k.OtvorenaZa, Vaga = k.Vaga,
    MaxDuzinaVozaAB = k.MaxAB, KolosekAB = k.KolAB, MaxDuzinaVozaBA = k.MaxBA, KolosekBA = k.KolBA,
    Aktivna = 1, Izvor = N'REGISTAR', DatumAzuriranja = SYSDATETIME()
FROM planiranje.OP_Stanice s JOIN #St k ON k.ID = s.ID AND k.Nacin = N'POSTOJECA';
PRINT N'3c. Preuzete postojeće stanice: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N'.';

-- 3d. Nove stanice (jedna po jedna, da ID bude poznat; koordinate prazne).
DECLARE @k nvarchar(40), @id int;
SELECT @k = MIN(Kljuc) FROM #St WHERE ID IS NULL;
WHILE @k IS NOT NULL
BEGIN
    INSERT planiranje.OP_Stanice (Naziv, NazivCir, NazivRegistar, AltNazivi, RegKljuc, Drzava, VrstaMesta, VrstaKod, Granicna, GranicniPrelaz, AdministrativnaLinija, KiM,
                                  Pruge, Cvor, OtvorenaZa, Vaga, MaxDuzinaVozaAB, KolosekAB, MaxDuzinaVozaBA, KolosekBA, Aktivna, Izvor, Kreirao, DatumAzuriranja)
    SELECT k.Naziv, k.NazivCir, k.Naziv, k.Alt, N'CG:' + k.Kljuc, (SELECT Drzava FROM #CfgCG), k.VrstaMesta, k.VrstaKod, k.Granicna, k.GranicniPrelaz, 0, 0,
           k.Pruge, k.Cvor, k.OtvorenaZa, k.Vaga, k.MaxAB, k.KolAB, k.MaxBA, k.KolBA, 1, N'REGISTAR', N'OP_049', SYSDATETIME()
    FROM #St k WHERE k.Kljuc = @k;
    SET @id = CAST(SCOPE_IDENTITY() AS int);
    UPDATE #St SET ID = @id, Nacin = N'NOVA' WHERE Kljuc = @k;
    SELECT @k = MIN(Kljuc) FROM #St WHERE ID IS NULL;
END
SELECT N'3. Stanice CG' AS Korak, Nacin, COUNT(*) AS Broj FROM #St GROUP BY Nacin;
GO
/* ---------- 4. Pruge, mesta i veze mreže ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_049: transakcija nije otvorena – ostatak se ne izvršava.', 16, 1); SET NOEXEC ON; END
GO
DECLARE @v int;
SELECT @v = ID FROM #V;
INSERT planiranje.OP_Pruga (RegistarVerzijaID, RedniBroj, IdentBroj, Naziv, NazivCir, Kategorija, Elektrificirana, Aktivna, IzvorniID, Sifra, KiM)
SELECT @v, p.RedniBroj, NULL, p.Naziv, p.NazivCir, p.Kategorija, p.Elektro, 1, NULL, p.Sifra, 0 FROM #Pr p ORDER BY p.RedniBroj;
PRINT N'4. OP_Pruga: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' pruge.';
UPDATE p SET ID = x.ID FROM #Pr p JOIN planiranje.OP_Pruga x ON x.Sifra = p.Sifra AND x.RegistarVerzijaID = @v;

INSERT planiranje.OP_PrugaMesto (PrugaID, RB, StanicaID, NazivOriginal, Naziv, UIC, VrstaMesta, StacionazaKM, StacionazaM, RastojanjeDoSledecegM, Kolosecnost, Klasa, Kategorija,
       VmaxDesni, VmaxLevi, MaxDuzinaVozaAB, KoloseciAB, MaxDuzinaVozaBA, KoloseciBA, OtvorenoZa, Vaga, MerodavniUspon, MerodavniPad, OsovinskoOpterecenjeT, TovarniProfil,
       Aktivno, Promena, OpisPromene, PovezanoPo, RegKljuc, VrstaKod)
SELECT p.ID, m.RB, s.ID,
       CASE WHEN s.Kljuc = N'VRBNICA GR' THEN N'Државна граница' WHEN s.Kljuc = N'TUZI GR' THEN N'Државна граница (Бајзе)' ELSE s.NazivCir END,
       CASE WHEN s.Kljuc = N'VRBNICA GR' THEN N'Državna granica (Vrbnica gr.)' WHEN s.Kljuc = N'TUZI GR' THEN N'Državna granica (Bajze)' ELSE s.Naziv END,
       NULL, s.VrstaMesta, CAST(ROUND(m.StacM / 1000, 3) AS decimal(10,3)), CAST(ROUND(m.StacM, 0) AS int), CAST(ROUND(m.DoSledM, 0) AS int), 1, N'D4', p.KatMesta,
       m.Vmax, m.Vmax, m.MaxAB, m.KolAB, m.MaxBA, m.KolBA, s.OtvorenaZa, s.Vaga, m.Uspon, m.Pad, 22.5, N'GB',
       1, N'NOVO', N'Izjava o mreži 2026 ŽICG', N'IZJAVA', N'CG:' + s.Kljuc, s.VrstaKod
FROM #M m JOIN #Pr p ON p.Sifra = m.Pruga JOIN #St s ON s.Kljuc = m.Kljuc
ORDER BY p.ID, m.RB;
PRINT N'4. OP_PrugaMesto: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' mesta.';

-- Veza mreže = dva susedna mesta na pruzi; dužina = dužina dionice iz Priloga 4. Postojeći par se ne dira (provera 5.3).
INSERT #Krit (Provera, Broj)
SELECT N'4. par stanica već postoji u OP_MrezaVeza: ' + a.Kljuc + N' - ' + b.Kljuc, 1
FROM #M a JOIN #M b ON b.Pruga = a.Pruga AND b.RB = a.RB + 1
JOIN #St sa ON sa.Kljuc = a.Kljuc JOIN #St sb ON sb.Kljuc = b.Kljuc
WHERE EXISTS (SELECT 1 FROM planiranje.OP_MrezaVeza v WHERE (v.StanicaAID = sa.ID AND v.StanicaBID = sb.ID) OR (v.StanicaAID = sb.ID AND v.StanicaBID = sa.ID));

INSERT planiranje.OP_MrezaVeza (StanicaAID, StanicaBID, DuzinaKm, PrugaID, Elektrificirana, Izvor, Aktivna, KmIzvor, Klasa, OsovinskoT, Vmax, Dvokolosecna,
       MerodavniUspon, MerodavniPad, KiM)
SELECT sa.ID, sb.ID, CAST(ROUND(a.DoSledM / 1000, 3) AS decimal(9,3)), p.ID, p.Elektro, N'REGISTAR', 1, N'REGISTAR', N'D4', 22.5, a.Vmax, 0,
       a.Uspon, a.Pad, 0
FROM #M a JOIN #M b ON b.Pruga = a.Pruga AND b.RB = a.RB + 1
JOIN #Pr p ON p.Sifra = a.Pruga
JOIN #St sa ON sa.Kljuc = a.Kljuc JOIN #St sb ON sb.Kljuc = b.Kljuc
WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_MrezaVeza v WHERE (v.StanicaAID = sa.ID AND v.StanicaBID = sb.ID) OR (v.StanicaAID = sb.ID AND v.StanicaBID = sa.ID))
ORDER BY p.ID, a.RB;
PRINT N'4. OP_MrezaVeza: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' novih veza.';
GO

/* ---------- 5. Provere ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_049: transakcija nije otvorena – ostatak se ne izvršava.', 16, 1); SET NOEXEC ON; END
GO
DECLARE @n int, @d decimal(18,3), @chk int, @v int, @gr int;
SELECT @v = ID FROM #V;
SELECT @gr = GranicaID FROM #Pre;

-- 5.1 Srbija nepromenjena
SELECT @n = COUNT(*) FROM planiranje.OP_RegistarVerzija WHERE Status = N'VAZECA' AND ID = (SELECT SrbVerzijaID FROM #Pre);
IF @n <> 1 INSERT #Krit VALUES (N'5.1 srpska važeća verzija više nije važeća', @n);
EXEC sys.sp_executesql N'SELECT @n = COUNT(*) FROM planiranje.OP_RegistarVerzija WHERE Status = N''VAZECA'' AND Drzava = N''SRB'' AND ID = (SELECT SrbVerzijaID FROM #Pre);', N'@n int OUTPUT', @n = @n OUTPUT;
IF @n <> 1 INSERT #Krit VALUES (N'5.1 srpska važeća verzija nema Drzava = SRB', @n);
IF (SELECT COUNT(*) FROM planiranje.OP_Pruga p WHERE p.RegistarVerzijaID = (SELECT SrbVerzijaID FROM #Pre)) <> (SELECT SrbPruga FROM #Pre)
    INSERT #Krit VALUES (N'5.1 promenjen broj pruga Srbije', NULL);
SELECT @n = COUNT(*), @chk = CHECKSUM_AGG(BINARY_CHECKSUM(m.ID, m.PrugaID, m.RB, m.StanicaID, m.StacionazaM, m.RastojanjeDoSledecegM, m.Aktivno))
FROM planiranje.OP_PrugaMesto m JOIN planiranje.OP_Pruga p ON p.ID = m.PrugaID WHERE p.RegistarVerzijaID = (SELECT SrbVerzijaID FROM #Pre);
IF @n <> (SELECT SrbMesta FROM #Pre) OR ISNULL(@chk, 0) <> ISNULL((SELECT SrbMestaChk FROM #Pre), 0) INSERT #Krit VALUES (N'5.1 promenjena mesta na prugama Srbije', @n);
SELECT @n = COUNT(*), @chk = CHECKSUM_AGG(BINARY_CHECKSUM(ID, StanicaAID, StanicaBID, DuzinaKm, PrugaID, Elektrificirana, Aktivna, KiM, Vmax, OsovinskoT))
FROM planiranje.OP_MrezaVeza WHERE ID <= (SELECT VezaMaxID FROM #Pre);
IF @n <> (SELECT VezaBroj FROM #Pre) OR ISNULL(@chk, 0) <> ISNULL((SELECT VezaChk FROM #Pre), 0) INSERT #Krit VALUES (N'5.1 promenjene postojeće veze mreže', @n);
SELECT @n = COUNT(*), @chk = CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, NazivCir, Drzava, Aktivna, DuplikatOd, RegKljuc, Pruge, Granicna, GranicniPrelaz,
                                                         Latitude, Longitude, IzvorniID, Kod, UIC, VrstaKod, Izvor))
FROM planiranje.OP_Stanice WHERE Drzava = N'SRB';
IF @n <> (SELECT StaniceSrbBroj FROM #Pre) OR ISNULL(@chk, 0) <> ISNULL((SELECT StaniceSrbChk FROM #Pre), 0) INSERT #Krit VALUES (N'5.1 promenjene stanice Srbije (Drzava = SRB)', @n);
SELECT N'5.1 Srbija' AS Provera, CASE WHEN EXISTS (SELECT 1 FROM #Krit WHERE Provera LIKE N'5.1%') THEN N'PROMENJENO' ELSE N'nepromenjeno' END AS Ocena;

-- 5.2 CG: verzija, pruge, mesta, stanice
EXEC sys.sp_executesql N'SELECT @n = COUNT(*) FROM planiranje.OP_RegistarVerzija WHERE Status = N''VAZECA'' AND Drzava = N''MNE'';', N'@n int OUTPUT', @n = @n OUTPUT;
IF @n <> 1 INSERT #Krit VALUES (N'5.2 nije tačno jedna važeća verzija MNE', @n);
IF (SELECT COUNT(*) FROM planiranje.OP_Pruga WHERE RegistarVerzijaID = @v) <> 3 INSERT #Krit VALUES (N'5.2 verzija CG nema 3 pruge', NULL);
SELECT @n = COUNT(*) FROM planiranje.OP_PrugaMesto m JOIN planiranje.OP_Pruga p ON p.ID = m.PrugaID WHERE p.RegistarVerzijaID = @v;
IF @n <> 51 INSERT #Krit VALUES (N'5.2 broj mesta CG nije 51', @n);
SELECT @n = COUNT(*) FROM planiranje.OP_PrugaMesto m JOIN planiranje.OP_Pruga p ON p.ID = m.PrugaID WHERE p.RegistarVerzijaID = @v AND m.StanicaID IS NULL;
IF @n > 0 INSERT #Krit VALUES (N'5.2 mesta CG bez stanice', @n);
IF EXISTS (SELECT 1 FROM #St WHERE ID IS NULL) INSERT #Krit VALUES (N'5.2 stanica CG bez ID', NULL);
SELECT N'5.2' AS Provera, p.ID, p.Sifra, p.RedniBroj, p.Naziv, p.Kategorija, p.Elektrificirana,
       (SELECT COUNT(*) FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = p.ID) AS Mesta
FROM planiranje.OP_Pruga p WHERE p.RegistarVerzijaID = @v ORDER BY p.RedniBroj;

-- 5.3 veze: broj i dužina po pruzi prema Prilogu 4
SELECT @n = COUNT(*) FROM planiranje.OP_MrezaVeza WHERE ID > (SELECT VezaMaxID FROM #Pre);
IF @n <> 48 INSERT #Krit VALUES (N'5.3 broj novih veza nije 48', @n);
INSERT #Krit (Provera, Broj)
SELECT N'5.3 dužina pruge ' + p.Sifra + N' odstupa od Priloga 4 (očekivano ' + CAST(p.OcekivanoKm AS nvarchar(20)) + N' km)', x.Km
FROM #Pr p JOIN (SELECT PrugaID, SUM(DuzinaKm) AS Km FROM planiranje.OP_MrezaVeza WHERE ID > (SELECT VezaMaxID FROM #Pre) GROUP BY PrugaID) x ON x.PrugaID = p.ID
WHERE ABS(x.Km - p.OcekivanoKm) > 0.01;
SELECT N'5.3 km po pruzi' AS Provera, p.Sifra, p.OcekivanoKm, x.Veza, x.Km, x.KmElektro
FROM #Pr p LEFT JOIN (SELECT PrugaID, COUNT(*) AS Veza, SUM(DuzinaKm) AS Km, SUM(CASE WHEN Elektrificirana = 1 THEN DuzinaKm ELSE 0 END) AS KmElektro
                      FROM planiranje.OP_MrezaVeza WHERE ID > (SELECT VezaMaxID FROM #Pre) GROUP BY PrugaID) x ON x.PrugaID = p.ID
ORDER BY p.RedniBroj;

-- 5.4 dostupnost: svaka stanica CG se iz Vrbnica gr. dostiže po aktivnim vezama (bez KiM), kao u Lead-u
DECLARE @dost TABLE (ID int PRIMARY KEY);
INSERT @dost VALUES (@gr);
WHILE 1 = 1
BEGIN
    INSERT @dost (ID)
    SELECT DISTINCT y.ID FROM (
        SELECT v.StanicaBID AS ID FROM planiranje.OP_MrezaVeza v JOIN @dost d ON d.ID = v.StanicaAID WHERE v.Aktivna = 1 AND v.KiM = 0
        UNION SELECT v.StanicaAID FROM planiranje.OP_MrezaVeza v JOIN @dost d ON d.ID = v.StanicaBID WHERE v.Aktivna = 1 AND v.KiM = 0) y
    WHERE y.ID IN (SELECT ID FROM #St) AND y.ID NOT IN (SELECT ID FROM @dost);
    IF @@ROWCOUNT = 0 BREAK;
END
SELECT @n = COUNT(*) FROM #St WHERE ID NOT IN (SELECT ID FROM @dost);
IF @n > 0 INSERT #Krit VALUES (N'5.4 stanice CG nedostižne iz Vrbnica gr.', @n);
SELECT N'5.4 nedostižno' AS Provera, Naziv FROM #St WHERE ID NOT IN (SELECT ID FROM @dost);

-- 5.5 stanice CG vidljive u Lead-u (isti uslov kao PonudeRepo.Sifarnici)
SELECT @n = COUNT(*) FROM #St k JOIN planiranje.OP_Stanice s ON s.ID = k.ID
WHERE k.Nacin <> N'SRB_GRANICA' AND s.Aktivna = 1 AND s.DuplikatOd IS NULL
  AND EXISTS (SELECT 1 FROM planiranje.OP_MrezaVeza v WHERE v.Aktivna = 1 AND v.KiM = 0 AND (v.StanicaAID = s.ID OR v.StanicaBID = s.ID));
IF @n <> 48 INSERT #Krit VALUES (N'5.5 broj stanica CG za izbor u Lead-u nije 48', @n);
SELECT N'5.5 stanice CG u Lead-u' AS Provera, @n AS Broj;

-- 5.6 kontrolna rastojanja po pruzi (zbir veza između dva mesta iste pruge)
SELECT N'5.6 rastojanje' AS Provera, x.Od, x.Do_, x.Km, x.PremaIzjavi
FROM (
    SELECT N'Vrbnica gr.' AS Od, N'Bar' AS Do_, (SELECT SUM(DuzinaKm) FROM planiranje.OP_MrezaVeza v JOIN #Pr p ON p.ID = v.PrugaID AND p.Sifra = N'CG1') AS Km, CAST(167.408 AS decimal(9,3)) AS PremaIzjavi
    UNION ALL SELECT N'Bijelo Polje', N'Podgorica', (SELECT SUM(CAST(ROUND(a.DoSledM / 1000, 3) AS decimal(9,3))) FROM #M a WHERE a.Pruga = N'CG1' AND a.RB BETWEEN 2 AND 25), 108.206
    UNION ALL SELECT N'Podgorica', N'Bar', (SELECT SUM(CAST(ROUND(a.DoSledM / 1000, 3) AS decimal(9,3))) FROM #M a WHERE a.Pruga = N'CG1' AND a.RB BETWEEN 26 AND 35), 49.704
    UNION ALL SELECT N'Nikšić', N'Podgorica', (SELECT SUM(DuzinaKm) FROM planiranje.OP_MrezaVeza v JOIN #Pr p ON p.ID = v.PrugaID AND p.Sifra = N'CG2'), 56.215
    UNION ALL SELECT N'Podgorica', N'Tuzi', (SELECT SUM(CAST(ROUND(a.DoSledM / 1000, 3) AS decimal(9,3))) FROM #M a WHERE a.Pruga = N'CG3' AND a.RB = 1), 13.683) x;

-- 5.7 informativno: OP_Stanice.Pruge na Vrbnica gr. ostaje „M7“ (srpski red se ne menja)
SELECT N'5.7 granica' AS Provera, s.ID, s.Naziv, s.Kod, s.Drzava, s.Pruge, s.GranicniPrelaz FROM planiranje.OP_Stanice s WHERE s.ID = @gr;
SELECT N'5.8 stanice CG' AS Provera, k.Nacin, s.ID, s.Naziv, s.NazivCir, s.Drzava, s.VrstaMesta, s.Granicna, s.GranicniPrelaz, s.Pruge, s.MaxDuzinaVozaAB, s.MaxDuzinaVozaBA, s.IzvorniID, s.RegKljuc
FROM #St k JOIN planiranje.OP_Stanice s ON s.ID = k.ID ORDER BY k.Pruge, s.Naziv;

SELECT N'KRITIČNO' AS Provera, Provera AS Opis, Broj FROM #Krit;
INSERT #Gotovo VALUES (5);
GO

/* ---------- 6. COMMIT / ROLLBACK ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_049: transakcija nije otvorena – ostatak se ne izvršava.', 16, 1); SET NOEXEC ON; END
GO
SELECT N'POSLE' AS Stanje,
       (SELECT COUNT(*) FROM planiranje.OP_RegistarVerzija WHERE Status = N'VAZECA') AS VazecihVerzija,
       (SELECT COUNT(*) FROM planiranje.OP_Pruga) AS Pruga,
       (SELECT COUNT(*) FROM planiranje.OP_PrugaMesto) AS Mesto,
       (SELECT COUNT(*) FROM planiranje.OP_MrezaVeza) AS Veza,
       (SELECT COUNT(*) FROM planiranje.OP_Stanice WHERE RegKljuc LIKE N'CG:%') AS StaniceCG;
DECLARE @k int;
SELECT @k = COUNT(*) FROM #Krit;
IF NOT EXISTS (SELECT 1 FROM #Gotovo WHERE Korak = 5)
BEGIN
    INSERT #Krit VALUES (N'6. Provere nisu izvršene do kraja', 1);
    SET @k = @k + 1;
END
IF @k = 0 AND (SELECT Potvrdi FROM #Cfg) = 1
BEGIN
    COMMIT;
    PRINT N'OP_049: COMMIT (kritične provere prošle).';
END
ELSE
BEGIN
    ROLLBACK;
    IF @k > 0 PRINT N'OP_049: KRITIČNA ODSTUPANJA (' + CAST(@k AS nvarchar(10)) + N') – ROLLBACK (spisak iznad).';
    ELSE PRINT N'OP_049: PROBA – ROLLBACK (provere prošle).';
END
GO
SET NOEXEC OFF;
GO
