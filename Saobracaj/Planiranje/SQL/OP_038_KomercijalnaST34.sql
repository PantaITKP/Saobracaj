/* =====================================================================
   OP_038_KomercijalnaST34.sql
   ST 34 (JŽ, 2001), deo III: stacionaže stanica po prugama, za komercijalni km u ponudama.
   Odluka korisnika 26.11.2026: ST 34 se uvodi tamo gde se slaže sa DIUM.

   - planiranje.OP_KomST34   očišćen OCR (docs/ulaz/STP34_2001_ociscen.csv): pruga, dužina pruge,
                             km od početka pruge, stanica, granična tačka za krajeve pruge na granici.
                             Uvode se samo redovi kojima je zbir km od početka i od kraja jednak dužini
                             pruge (OK), krajevi pruge iz zaglavlja (KRAJ), DIUM stanice kojima zbir
                             ne odgovara (SIDRO: koriste se samo kao DIUM tačke) i krajevi pruge koji nisu
                             u OCR-u, a slažu se sa DIUM (IZVEDENO). Nejasni redovi nisu uvedeni.
   - planiranje.OP_vKomST34  pogled za program.
   - Komercijalni km iz ST 34 računa program (Pravila/KomercijalnoST34.cs): na istoj pruzi, između dve
     tačke za koje DIUM daje tačno istu razliku km kao ST 34 (za tu graničnu tačku), stanica dobija
     km tačke uvećan ili umanjen za razliku po ST 34. Gde se ST 34 ne slaže sa DIUM, ne koristi se.

   - Veza sa stanicom: po petocifrenoj UIC šifri kad je stanica jedna; kad šifru ima više stanica,
     po šifri i nazivu; bez šifre po nazivu (bez obzira na velika slova i kvačice). Upisuje se samo
     prazna veza, pa ručno upisana ostaje. Nepovezani redovi su u izveštaju na kraju.
   - Postojeće kolone i tabele se ne menjaju; OP_MrezaVeza.KmKomercijalno i OP_PrugaMesto.StacionazaKomKM
     ostaju prazne (ST 34 ima svoje pruge, koje se ne poklapaju sa prugama registra).
   - Podaci između oznaka <ST34> se ne menjaju ručno: pravi ih Alati/Gen_OP_038_ST34.ps1 iz CSV-a.
   - Može da se pokrene više puta. Pokreće se ručno, posle OP_036.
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
IF OBJECT_ID(N'planiranje.OP_KomGranica', N'U') IS NULL
    RAISERROR(N'Prvo pokrenuti OP_036_KomercijalnaRastojanja.sql.', 16, 1);
GO

/* 1. Tabela ------------------------------------------------------------ */
IF OBJECT_ID(N'planiranje.OP_KomST34', N'U') IS NULL
CREATE TABLE planiranje.OP_KomST34
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_KomST34 PRIMARY KEY,
    Pruga               nvarchar(80)   NOT NULL,      -- naziv pruge u ST 34 (ili opis strane kad zaglavlje nije pročitano)
    Strana              smallint       NOT NULL,      -- strana PDF-a
    Duzina              int            NOT NULL,      -- dužina pruge, km
    Km                  int            NOT NULL,      -- km od početka pruge
    Vrsta               nvarchar(10)   NOT NULL,      -- OK, KRAJ, SIDRO, IZVEDENO
    GranicaSifra        char(3)        NULL,          -- kraj pruge na graničnoj tački DIUM (711 ...)
    NazivOCR            nvarchar(100)  NULL,
    Naziv               nvarchar(100)  NOT NULL,      -- naziv stanice kao u OP_Stanice
    Kod                 nvarchar(5)    NULL,          -- petocifrena UIC šifra stanice
    Napomena            nvarchar(300)  NULL,
    StanicaID           int            NULL,          -- planiranje.OP_Stanice.ID (glavna stanica)
    Izvor               nvarchar(30)   NOT NULL,      -- STP34_2001
    Izmenio             nvarchar(50)   NOT NULL CONSTRAINT DF_OP_KomST34_Izmenio DEFAULT (SUSER_SNAME()),
    Izmenjeno           datetime2(0)   NOT NULL CONSTRAINT DF_OP_KomST34_Izmenjeno DEFAULT (SYSDATETIME()),
    RowVer              rowversion     NOT NULL,
    CONSTRAINT CK_OP_KomST34_Vrsta CHECK (Vrsta IN (N'OK', N'KRAJ', N'SIDRO', N'IZVEDENO')),
    CONSTRAINT CK_OP_KomST34_Km CHECK (Km >= 0 AND Km <= Duzina),
    CONSTRAINT UX_OP_KomST34 UNIQUE (Pruga, Duzina, Km, Naziv)
);
GO

/* 2. Podaci ------------------------------------------------------------- */
IF OBJECT_ID(N'tempdb..#st34') IS NOT NULL DROP TABLE #st34;
CREATE TABLE #st34 (Pruga nvarchar(80) COLLATE DATABASE_DEFAULT NOT NULL, Strana smallint NOT NULL, Duzina int NOT NULL, Km int NOT NULL,
    Vrsta nvarchar(10) COLLATE DATABASE_DEFAULT NOT NULL, GranicaSifra char(3) COLLATE DATABASE_DEFAULT NULL, NazivOCR nvarchar(100) COLLATE DATABASE_DEFAULT NULL,
    Naziv nvarchar(100) COLLATE DATABASE_DEFAULT NOT NULL, Kod nvarchar(5) COLLATE DATABASE_DEFAULT NULL, Napomena nvarchar(300) COLLATE DATABASE_DEFAULT NULL);

/* <ST34> */
-- Iz STP34_2001_ociscen.csv: 218 redova.
INSERT #st34 (Pruga, Strana, Duzina, Km, Vrsta, GranicaSifra, NazivOCR, Naziv, Kod, Napomena) VALUES
    (N'Beograd ranžirna – Niš', 19, 246, 0, N'KRAJ', NULL, N'Београд ранжирна (zaglavlje)', N'Beograd ranžirna A', N'16201', N'početak pruge iz zaglavlja; Beograd ranžirna = A (odluka korisnika)'),
    (N'Beograd ranžirna – Niš', 19, 246, 19, N'OK', NULL, N'Рипа. с', N'Ripanj', N'15402', NULL),
    (N'Beograd ranžirna – Niš', 19, 246, 39, N'OK', NULL, N'Сопот космаски', N'Sopot Kosmajski', N'15406', NULL),
    (N'Beograd ranžirna – Niš', 19, 246, 46, N'OK', NULL, N'Влашко Поле', N'Vlaško Polje', N'15407', NULL),
    (N'Beograd ranžirna – Niš', 19, 246, 51, N'OK', NULL, N'МЛАДЕНОВАЦ', N'Mladenovac', N'15460', NULL),
    (N'Beograd ranžirna – Niš', 19, 246, 66, N'OK', NULL, N'Кусадак. ее', N'Kusadak', N'13703', NULL),
    (N'Beograd ranžirna – Niš', 19, 246, 172, N'OK', NULL, N'‘ВиВевац', N'Ćićevac', N'13313', NULL),
    (N'Beograd ranžirna – Niš', 19, 246, 207, N'OK', NULL, N'Корман', N'Korman', N'12507', NULL),
    (N'Beograd ranžirna – Niš', 19, 246, 212, N'OK', NULL, N'Адровац', N'Adrovac', N'12509', NULL),
    (N'Beograd ranžirna – Niš', 19, 246, 216, N'OK', NULL, N'Алексинац', N'Aleksinac', N'12510', NULL),
    (N'Beograd ranžirna – Niš', 19, 246, 227, N'OK', NULL, N'Греач...:...:...-', N'Grejač', N'12513', NULL),
    (N'Beograd ranžirna – Niš', 19, 246, 246, N'KRAJ', NULL, N'Ниш (zaglavlje)', N'Niš', N'12551', N'kraj pruge iz zaglavlja'),
    (N'Markovac – Resavica', 19, 57, 0, N'KRAJ', NULL, N'Марковац (podnaslov)', N'Markovac', N'13404', N'početak ogranka iz podnaslova'),
    (N'Markovac – Resavica', 19, 57, 11, N'OK', NULL, N'Свиланац', N'Svilajnac', N'13901', NULL),
    (N'Markovac – Resavica', 19, 57, 57, N'KRAJ', NULL, N'Ресавица (podnaslov)', N'Resavica', N'13909', N'kraj ogranka iz podnaslova'),
    (N'Niš – Preševo gr.', 21, 161, 0, N'KRAJ', NULL, N'Ниш (zaglavlje)', N'Niš', N'12551', NULL),
    (N'Niš – Preševo gr.', 21, 161, 24, N'OK', NULL, N'Брестовац', N'Brestovac', N'11004', NULL),
    (N'Niš – Preševo gr.', 21, 161, 33, N'OK', NULL, N'Печеъевие', N'Pečenjevce', N'11006', NULL),
    (N'Niš – Preševo gr.', 21, 161, 46, N'SIDRO', NULL, N'Лесковац', N'Leskovac', N'11050', N'zbir ne odgovara (km od kraja pročitan 1); ulazi samo kao DIUM tačka, proverava se sa DIUM'),
    (N'Niš – Preševo gr.', 21, 161, 59, N'OK', NULL, N'Грделица', N'Grdelica', N'11011', NULL),
    (N'Niš – Preševo gr.', 21, 161, 71, N'OK', NULL, N'Предеане', N'Predejane', N'11013', NULL),
    (N'Niš – Preševo gr.', 21, 161, 88, N'OK', NULL, N'Владичин Хан', N'Vladičin Han', N'11016', NULL),
    (N'Niš – Preševo gr.', 21, 161, 93, N'OK', NULL, N'Сува Морава', N'Suva Morava', N'11017', NULL),
    (N'Niš – Preševo gr.', 21, 161, 107, N'OK', NULL, N'Враъска Бава', N'Vranjska Banja', N'11020', NULL),
    (N'Niš – Preševo gr.', 21, 161, 114, N'OK', NULL, N'Враье', N'Vranje', N'11021', NULL),
    (N'Niš – Preševo gr.', 21, 161, 125, N'OK', NULL, N'Ристовац', N'Ristovac', N'11023', NULL),
    (N'Niš – Preševo gr.', 21, 161, 134, N'OK', NULL, N'Буановац', N'Bujanovac', N'11024', NULL),
    (N'Niš – Preševo gr.', 21, 161, 154, N'OK', NULL, N'ПРЕШЕВО', N'Preševo', N'11027', NULL),
    (N'Niš – Preševo gr.', 21, 161, 161, N'KRAJ', '676', N'Прешево гр. (zaglavlje)', N'Preševo gr.', N'11028', N'granična tačka 676'),
    (N'Velika Plana – Smederevo', 22, 46, 0, N'KRAJ', NULL, N'Велика Плана (zaglavlje)', N'Velika Plana', N'13401', NULL),
    (N'Velika Plana – Smederevo', 22, 46, 9, N'OK', NULL, N'Велико Ораше.....-', N'Veliko Orašje', N'13507', NULL),
    (N'Velika Plana – Smederevo', 22, 46, 19, N'OK', NULL, N'Лозовик-Сараорци', N'Lozovik-Saraorci', N'13504', NULL),
    (N'Velika Plana – Smederevo', 22, 46, 27, N'OK', NULL, N'Осипаоница', N'Osipaonica stajalište', N'13501', N'dva stajališta istog naziva; ovo je ono između Skobalja i Male Krsne'),
    (N'Velika Plana – Smederevo', 22, 46, 46, N'KRAJ', NULL, N'Смедерево (zaglavlje)', N'Smederevo', N'13670', NULL),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 0, N'KRAJ', NULL, N'Београд ранжирна (zaglavlje)', N'Beograd ranžirna A', N'16201', N'Beograd ranžirna = A (odluka korisnika)'),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 18, N'OK', NULL, N'Бели Поток', N'Beli Potok', N'15603', NULL),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 28, N'OK', NULL, N'Врчин. еее', N'Vrčin', N'15605', NULL),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 51, N'OK', NULL, N'Умчари', N'Umčari', N'15611', NULL),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 64, N'OK', NULL, N'Колари', N'Kolari', N'15614', NULL),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 105, N'OK', NULL, N'Стиг', N'Stig', N'14505', NULL),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 126, N'OK', NULL, N'Чешлева Бара', N'Češljeva Bara', N'14509', NULL),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 130, N'OK', NULL, N'Раброво Клеье.....-', N'Rabrovo-Klenje', N'14510', NULL),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 149, N'SIDRO', NULL, N'Каона', N'Kaona', N'14514', N'zbir ne odgovara; samo DIUM tačka'),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 154, N'OK', NULL, N'Кучево', N'Kučevo', N'14515', NULL),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 170, N'OK', NULL, N'Бродица', N'Brodica', N'14519', NULL),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 186, N'SIDRO', NULL, N'Маданпек', N'Majdanpek', N'14401', N'zbir ne odgovara; samo DIUM tačka'),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 202, N'OK', NULL, N'Лесково', N'Leskovo', N'14402', NULL),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 220, N'OK', NULL, N'Влаоле', N'Vlaole', N'14404', NULL),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 254, N'OK', NULL, N'Мали Кривеь', N'Mali Krivelj', N'14407', NULL),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 265, N'OK', NULL, N'Бор', N'Bor', N'14350', NULL),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 285, N'OK', NULL, N'Заграфе (...-', N'Zagrađe', N'14303', NULL),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 292, N'OK', NULL, N'Рготина. .....-', N'Rgotina', N'14302', NULL),
    (N'Beograd ranžirna – Vražogrnac', 23, 300, 300, N'KRAJ', NULL, N'ВРАЖОГРНАЦ', N'Vražogrnac', N'14301', NULL),
    (N'Niš – Dimitrovgrad gr.', 24, 110, 0, N'KRAJ', NULL, N'Ниш (zaglavlje)', N'Niš', N'12551', NULL),
    (N'Niš – Dimitrovgrad gr.', 24, 110, 6, N'OK', NULL, N'Пеле Кула', N'Ćele kula', N'12402', NULL),
    (N'Niš – Dimitrovgrad gr.', 24, 110, 12, N'OK', NULL, N'Нишка Бава', N'Niška Banja', N'12404', NULL),
    (N'Niš – Dimitrovgrad gr.', 24, 110, 18, N'OK', NULL, N'Сибево', N'Sićevo', N'12406', NULL),
    (N'Niš – Dimitrovgrad gr.', 24, 110, 24, N'OK', NULL, N'Островица', N'Ostrovica', N'12407', NULL),
    (N'Niš – Dimitrovgrad gr.', 24, 110, 39, N'OK', NULL, N'Црвена Река', N'Crvena Reka', N'12411', NULL),
    (N'Niš – Dimitrovgrad gr.', 24, 110, 48, N'OK', NULL, N'Бела Паланка', N'Bela Palanka', N'12413', NULL),
    (N'Niš – Dimitrovgrad gr.', 24, 110, 77, N'OK', NULL, N'Пирот. с: -', N'Pirot', N'12420', NULL),
    (N'Niš – Dimitrovgrad gr.', 24, 110, 92, N'OK', NULL, N'Суково. (', N'Sukovo', N'12423', NULL),
    (N'Niš – Dimitrovgrad gr.', 24, 110, 104, N'OK', NULL, N'Димитровград', N'Dimitrovgrad', N'12499', NULL),
    (N'Niš – Dimitrovgrad gr.', 24, 110, 110, N'KRAJ', '620', N'ДИМИТРОВГРАД ГР', N'Dimitrovgrad gr.', N'12498', N'granična tačka 620'),
    (N'Stalać – Požega', 25, 156, 0, N'KRAJ', NULL, N'Сталаь (zaglavlje)', N'Stalać', N'13352', NULL),
    (N'Stalać – Požega', 25, 156, 13, N'OK', NULL, N'Дедина', N'Dedina', N'12203', NULL),
    (N'Stalać – Požega', 25, 156, 16, N'OK', NULL, N'Крушевац', N'Kruševac', N'12204', NULL),
    (N'Stalać – Požega', 25, 156, 23, N'OK', NULL, N'Кошеви', N'Koševi', N'12205', NULL),
    (N'Stalać – Požega', 25, 156, 32, N'OK', NULL, N'Стопаьа', N'Stopanja', N'12207', NULL),
    (N'Stalać – Požega', 25, 156, 53, N'OK', NULL, N'Врьачка Бава', N'Vrnjačka Banja', N'12211', NULL),
    (N'Stalać – Požega', 25, 156, 61, N'OK', NULL, N'Подунавци', N'Podunavci', N'12213', NULL),
    (N'Stalać – Požega', 25, 156, 70, N'OK', NULL, N'Ратина. (с', N'Ratina', N'12215', NULL),
    (N'Stalać – Požega', 25, 156, 76, N'OK', NULL, N'КРАЛЕВОР', N'Kraljevo', N'13251', NULL),
    (N'Stalać – Požega', 25, 156, 84, N'OK', NULL, N'Адрани', N'Adrani', N'13001', NULL),
    (N'Stalać – Požega', 25, 156, 90, N'OK', NULL, N'Самаила..........-', N'Samaila', N'13003', NULL),
    (N'Stalać – Požega', 25, 156, 123, N'OK', NULL, N'Приевор', N'Prijevor', N'13007', NULL),
    (N'Stalać – Požega', 25, 156, 143, N'OK', NULL, N'Драгачево. ...:....-', N'Dragačevo', N'13009', NULL),
    (N'Stalać – Požega', 25, 156, 156, N'KRAJ', NULL, N'ПОЖЕГА', N'Požega', N'15150', NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 0, N'KRAJ', NULL, N'Лапово (zaglavlje)', N'Lapovo', N'13450', NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 3, N'OK', NULL, N'Баточина', N'Batočina', N'13201', NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 13, N'OK', NULL, N'Бадъевац', N'Badnjevac', N'13203', NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 30, N'OK', NULL, N'Крагуевац', N'Kragujevac', N'13250', NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 49, N'OK', NULL, N'Книв', N'Knić', N'13213', NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 63, N'OK', NULL, N'Губеревац', N'Guberevac', N'13215', NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 68, N'OK', NULL, N'Витковац', N'Vitkovac', N'13216', N'dve stanice istog naziva; ova je na pruzi Kragujevac – Kraljevo'),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 76, N'OK', NULL, N'Витановац', N'Vitanovac', N'13218', NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 87, N'OK', NULL, N'КРАЛЕВОЗ', N'Kraljevo', N'13251', NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 96, N'OK', NULL, N'Матарушка Баъа', N'Mataruška Banja', N'12101', NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 104, N'OK', NULL, N'Богутовачка Бава', N'Bogutovačka Banja', N'12103', NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 131, N'OK', NULL, N'Ушве', N'Ušće', N'12106', NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 140, N'OK', NULL, N']ошаничка Баъа', N'Jošanička Banja', N'12107', NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 143, N'OK', NULL, N'Пискаьа', N'Piskanja', N'12108', NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 148, N'OK', NULL, N'Брвеник', N'Brvenik', N'12109', NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 157, N'SIDRO', NULL, N'Рашка', N'Raška', N'12111', N'zbir ne odgovara; samo DIUM tačka'),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 166, N'OK', NULL, N'Рудница', N'Rudnica', N'12113', NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 178, N'OK', NULL, N'Лешак', N'Lešak', NULL, NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 192, N'OK', NULL, N'`Лепосавий', N'Leposavić', NULL, NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 206, N'OK', NULL, N'Ибарска Слатина', N'Ibarska Slatina', NULL, NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 218, N'OK', NULL, N'Баъска', N'Banjska', NULL, NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 228, N'OK', NULL, N'Валач', N'Valač', NULL, NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 231, N'SIDRO', NULL, N'Звечан', N'Zvečan', NULL, N'zbir ne odgovara; samo DIUM tačka'),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 236, N'OK', NULL, N'Косовска Митровица', N'Kosovska Mitrovica', NULL, NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 249, N'OK', NULL, N'Вучитрн', N'Vučitrn', NULL, NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 267, N'SIDRO', NULL, N'Прилуже', N'Prilužje', NULL, N'zbir ne odgovara; samo DIUM tačka'),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 276, N'OK', NULL, N'Обилив', N'Obilić', NULL, NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 340, N'OK', NULL, N'Грлица', N'Grlica', NULL, NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 354, N'OK', NULL, N'Качаник: че тень', N'Kačanik', NULL, NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 370, N'OK', NULL, N'Тенерал Ганковий', N'Đeneral Janković', NULL, NULL),
    (N'Lapovo – Đeneral Janković gr.', 26, 372, 372, N'KRAJ', '678', N'|Ъенерал Уанковий гр. |', N'Đeneral Janković gr.', NULL, N'granična tačka 678'),
    (N'Niš – Peć', 27, 284, 0, N'KRAJ', NULL, N'Ниш (zaglavlje)', N'Niš', N'12551', NULL),
    (N'Niš – Peć', 27, 284, 41, N'OK', NULL, N'Прокупье', N'Prokuplje', N'11106', NULL),
    (N'Niš – Peć', 27, 284, 52, N'OK', NULL, N'Топличка Мала Плана', N'Toplička Mala Plana', N'11107', NULL),
    (N'Niš – Peć', 27, 284, 58, N'OK', NULL, N'Белоъин', N'Beloljin', N'11109', NULL),
    (N'Niš – Peć', 27, 284, 64, N'OK', NULL, N'Плочник', N'Pločnik', N'11110', NULL),
    (N'Niš – Peć', 27, 284, 68, N'OK', NULL, N'Барлово', N'Barlovo', N'11111', NULL),
    (N'Niš – Peć', 27, 284, 77, N'OK', NULL, N'Куршумлиа', N'Kuršumlija', N'11113', NULL),
    (N'Niš – Peć', 27, 284, 118, N'OK', NULL, N'Подуево', N'Podujevo', NULL, NULL),
    (N'Niš – Peć', 27, 284, 141, N'OK', NULL, N'уг Богдан', N'Jug Bogdan', NULL, NULL),
    (N'Niš – Peć', 27, 284, 151, N'OK', NULL, N'Девет Луговива', N'Devet Jugovića', NULL, NULL),
    (N'Niš – Peć', 27, 284, 161, N'OK', NULL, N'Приштина', N'Priština', NULL, NULL),
    (N'Niš – Peć', 27, 284, 179, N'OK', NULL, N'Белавевац', N'Belaćevac', NULL, NULL),
    (N'Niš – Peć', 27, 284, 202, N'OK', NULL, N'Дреница', N'Drenica', NULL, NULL),
    (N'Niš – Peć', 27, 284, 231, N'OK', NULL, N'Добра Вода', N'Dobra Voda', NULL, NULL),
    (N'Niš – Peć', 27, 284, 284, N'KRAJ', NULL, N'Пек (zaglavlje)', N'Peć', NULL, NULL),
    (N'Metohija – Prizren', 27, 80, 0, N'KRAJ', NULL, N'Метохиja (podnaslov)', N'Metohija', NULL, NULL),
    (N'Metohija – Prizren', 27, 80, 11, N'OK', NULL, N'Волуак', N'Volujak', NULL, NULL),
    (N'Metohija – Prizren', 27, 80, 61, N'OK', NULL, N'Мала Круша', N'Mala Kruša', NULL, NULL),
    (N'Metohija – Prizren', 27, 80, 80, N'KRAJ', NULL, N'Призрен (podnaslov)', N'Prizren', NULL, NULL),
    (N'Niš – Prahovo pristanište', 28, 196, 0, N'KRAJ', NULL, N'Ниш (zaglavlje)', N'Niš', N'12551', NULL),
    (N'Niš – Prahovo pristanište', 28, 196, 14, N'OK', NULL, N'Матеевац', N'Matejevac', N'14001', NULL),
    (N'Niš – Prahovo pristanište', 28, 196, 33, N'OK', NULL, N'Грамада', N'Gramada', N'14005', NULL),
    (N'Niš – Prahovo pristanište', 28, 196, 42, N'OK', NULL, N'Свръиг', N'Svrljig', N'14007', NULL),
    (N'Niš – Prahovo pristanište', 28, 196, 73, N'OK', NULL, N'Кнажевац', N'Knjaževac', N'14013', NULL),
    (N'Niš – Prahovo pristanište', 28, 196, 103, N'OK', NULL, N'Вратарница', N'Vratarnica', N'14019', NULL),
    (N'Niš – Prahovo pristanište', 28, 196, 110, N'OK', NULL, N'Гран', N'Grljan', N'14021', N'OCR „Гран“: pretpostavka Grljan (proverava se po mreži)'),
    (N'Niš – Prahovo pristanište', 28, 196, 140, N'OK', NULL, N'Соколовица', N'Sokolovica', N'14103', NULL),
    (N'Niš – Prahovo pristanište', 28, 196, 145, N'OK', NULL, N'Табаковац', N'Tabakovac', N'14104', NULL),
    (N'Niš – Prahovo pristanište', 28, 196, 155, N'OK', NULL, N'Брусник', N'Brusnik', N'14106', NULL),
    (N'Niš – Prahovo pristanište', 28, 196, 163, N'OK', NULL, N'РАЦ: гал нныз', N'Rajac', N'14109', N'OCR „РАЦ“: pretpostavka Rajac (proverava se po mreži)'),
    (N'Niš – Prahovo pristanište', 28, 196, 166, N'OK', NULL, N'Роглево', N'Rogljevo', N'14110', NULL),
    (N'Niš – Prahovo pristanište', 28, 196, 178, N'OK', NULL, N'Кобишница', N'Kobišnica', N'14113', NULL),
    (N'Niš – Prahovo pristanište', 28, 196, 186, N'OK', NULL, N'Неготин: еее', N'Negotin', N'14114', NULL),
    (N'Niš – Prahovo pristanište', 28, 196, 194, N'OK', NULL, N'Прахово', N'Prahovo', N'14115', NULL),
    (N'Niš – Prahovo pristanište', 28, 196, 196, N'KRAJ', NULL, N'ПРАХОВОПРИСТАНИШТЕ', N'Prahovo pristanište', N'14170', NULL),
    (N'Beograd ranžirna – Subotica gr.', 30, 200, 0, N'KRAJ', NULL, N'Београд ранжирна (zaglavlje)', N'Beograd ranžirna A', N'16201', N'Beograd ranžirna = A (odluka korisnika); strane 30 i 32 su ista pruga'),
    (N'Beograd ranžirna – Subotica gr.', 30, 200, 34, N'OK', NULL, N'Нова Пазова', N'Nova Pazova', N'16501', NULL),
    (N'Beograd ranžirna – Subotica gr.', 32, 200, 60, N'OK', NULL, N'Бешка', N'Beška', N'16802', NULL),
    (N'Beograd ranžirna – Subotica gr.', 30, 200, 65, N'OK', NULL, N'Чортановци. .-..°°', N'Čortanovci', N'16803', NULL),
    (N'Beograd ranžirna – Subotica gr.', 30, 200, 90, N'SIDRO', NULL, N'НОВИ САД РАНЖИРНА', N'Novi Sad ranžirna', N'16871', N'zbir ne odgovara; samo DIUM tačka'),
    (N'Beograd ranžirna – Subotica gr.', 30, 200, 105, N'OK', NULL, N'Кисач', N'Kisač', N'23302', NULL),
    (N'Beograd ranžirna – Subotica gr.', 30, 200, 143, N'OK', NULL, N'Ловйенац. .......''', N'Lovćenac', N'23401', NULL),
    (N'Beograd ranžirna – Subotica gr.', 30, 200, 159, N'OK', NULL, N'Бачка Топола. .....°’', N'Bačka Topola', N'23404', NULL),
    (N'Beograd ranžirna – Subotica gr.', 30, 200, 174, N'OK', NULL, N'Жедник', N'Žednik', N'23407', NULL),
    (N'Beograd ranžirna – Subotica gr.', 32, 200, 183, N'OK', NULL, N'Наумовийево', N'Naumovićevo', N'23409', NULL),
    (N'Beograd ranžirna – Subotica gr.', 30, 200, 200, N'KRAJ', '711', N'СУБОТИЦА ГР', N'Subotica gr.', N'23499', N'granična tačka 711'),
    (N'Ogranak do Beočina', 32, 20, 5, N'OK', NULL, N'Сремска Каменица. ...-', N'Sremska Kamenica', NULL, NULL),
    (N'Ogranak do Beočina', 32, 20, 20, N'KRAJ', NULL, N'БЕОЧИН', N'Beočin', NULL, NULL),
    (N'Novi Sad ranžirna – Bečej', 31, 72, 0, N'KRAJ', NULL, N'Нови Сад ранжирна (zaglavlje)', N'Novi Sad ranžirna', N'16871', N'strane 31 i 33 su ista pruga'),
    (N'Novi Sad ranžirna – Bečej', 31, 72, 20, N'OK', NULL, N'Бачки фарак', N'Bački Jarak', N'23002', NULL),
    (N'Novi Sad ranžirna – Bečej', 31, 72, 23, N'OK', NULL, N'Темерин..:......-', N'Temerin', N'23003', NULL),
    (N'Novi Sad ranžirna – Bečej', 31, 72, 39, N'OK', NULL, N'Жаба. гена', N'Žabalj', N'23005', NULL),
    (N'Novi Sad ranžirna – Bečej', 31, 72, 59, N'OK', NULL, N'Бачко Градиште', N'Bačko Gradište', N'23007', NULL),
    (N'Novi Sad ranžirna – Bečej', 31, 72, 72, N'KRAJ', NULL, N'Бечеј (zaglavlje)', N'Bečej', N'23008', NULL),
    (N'Novi Sad ranžirna – Tomaševac', 31, 83, 0, N'KRAJ', NULL, N'Нови Сад ранжирна (zaglavlje)', N'Novi Sad ranžirna', N'16871', NULL),
    (N'Novi Sad ranžirna – Tomaševac', 31, 83, 83, N'KRAJ', NULL, N'ТОМАШЕВАЦ', N'Tomaševac', N'22202', NULL),
    (N'(pruga od 100 km, strana 34)', 34, 100, 28, N'OK', NULL, N'Србобран', N'Srbobran', NULL, NULL),
    (N'(pruga od 100 km, strana 34)', 34, 100, 61, N'OK', NULL, N'ЦРВЕНКА .......-', N'Crvenka', N'24203', NULL),
    (N'(pruga od 100 km, strana 34)', 34, 100, 84, N'OK', NULL, N'Клаивево. .......°', N'Kljajićevo', N'24206', NULL),
    (N'(pruga od 100 km, strana 34)', 34, 100, 88, N'OK', NULL, N'Чонопьа ...::::.-', N'Čonoplja', N'24207', NULL),
    (N'(pruga od 100 km, strana 34)', 34, 100, 100, N'IZVEDENO', NULL, N'(nije u OCR-u)', N'Sombor', N'25550', N'kraj pruge nije u OCR-u; Sombor jer se slaže sa DIUM (Crvenka – Sombor 39 km do Bogojeva gr.)'),
    (N'Sombor – Apatin fabrika', 34, 23, 0, N'KRAJ', NULL, N'Сомбор (podnaslov)', N'Sombor', N'25550', NULL),
    (N'Sombor – Apatin fabrika', 34, 23, 11, N'OK', NULL, N'Купусина', N'Kupusina', NULL, NULL),
    (N'Sombor – Apatin fabrika', 34, 23, 19, N'OK', NULL, N'Апатин', N'Apatin', NULL, NULL),
    (N'Sombor – Apatin fabrika', 34, 23, 23, N'KRAJ', NULL, N'АПАТИН ФАБРИКА', N'Apatin fabrika', NULL, NULL),
    (N'Novi Sad ranžirna – Bogojevo', 35, 83, 0, N'KRAJ', NULL, N'Нови Сад ранжирна (zaglavlje)', N'Novi Sad ranžirna', N'16871', NULL),
    (N'Novi Sad ranžirna – Bogojevo', 35, 83, 83, N'KRAJ', NULL, N'Богоjево (zaglavlje)', N'Bogojevo', N'25470', NULL),
    (N'Karavukovo – Bač', 35, 13, 0, N'KRAJ', NULL, N'Каравуково (podnaslov)', N'Karavukovo', N'25402', NULL),
    (N'Karavukovo – Bač', 35, 13, 5, N'OK', NULL, N'Дерове', N'Deronje', N'25305', NULL),
    (N'Karavukovo – Bač', 35, 13, 13, N'KRAJ', NULL, N'Бач (podnaslov)', N'Bač', N'25304', NULL),
    (N'Horgoš gr. – Bogojevo gr.', 36, 132, 0, N'KRAJ', '712', N'Хоргош гр. (zaglavlje)', N'Horgoš gr.', N'23199', N'granična tačka 712'),
    (N'Horgoš gr. – Bogojevo gr.', 36, 132, 19, N'OK', NULL, N'Хадуково. .::...°', N'Hajdukovo', N'23703', NULL),
    (N'Horgoš gr. – Bogojevo gr.', 36, 132, 40, N'OK', NULL, N'Шебеший . .:.::..`', N'Šebešić', N'24408', NULL),
    (N'Horgoš gr. – Bogojevo gr.', 36, 132, 60, N'OK', NULL, N'Бамок. т °', N'Bajmok', N'24404', NULL),
    (N'Horgoš gr. – Bogojevo gr.', 36, 132, 69, N'OK', NULL, N'Алекса Шантив', N'Aleksa Šantić', N'24403', NULL),
    (N'Horgoš gr. – Bogojevo gr.', 36, 132, 84, N'OK', NULL, N'Светозар Милетий', N'Svetozar Miletić', N'24401', NULL),
    (N'Horgoš gr. – Bogojevo gr.', 36, 132, 102, N'OK', NULL, N'Буковачки Салаши', N'Bukovački salaši', N'25503', NULL),
    (N'Horgoš gr. – Bogojevo gr.', 36, 132, 109, N'OK', NULL, N'Пригревица. .:...°', N'Prigrevica', N'25502', NULL),
    (N'Horgoš gr. – Bogojevo gr.', 36, 132, 132, N'KRAJ', '502', N'Богојево гр. (zaglavlje)', N'Bogojevo gr.', N'25471', N'granična tačka 502'),
    (N'(pruga od 210 km, strana 37)', 37, 210, 0, N'IZVEDENO', NULL, N'(nije u OCR-u)', N'Beograd ranžirna A', N'16201', N'početak pruge nije u OCR-u; Beograd ranžirna jer se slaže sa DIUM (do Kikinde gr. 210 km)'),
    (N'(pruga od 210 km, strana 37)', 37, 210, 50, N'OK', NULL, N'Лабука', N'Jabuka', N'22002', N'OCR „Лабука“ = Јабука'),
    (N'(pruga od 210 km, strana 37)', 37, 210, 54, N'OK', NULL, N'Качарево', N'Kačarevo', N'22003', NULL),
    (N'(pruga od 210 km, strana 37)', 37, 210, 69, N'OK', NULL, N'Дебеъача', N'Debeljača', N'22005', NULL),
    (N'(pruga od 210 km, strana 37)', 37, 210, 74, N'OK', NULL, N'КОВАЧИЦА', N'Kovačica', N'22006', NULL),
    (N'(pruga od 210 km, strana 37)', 37, 210, 116, N'OK', NULL, N'Зреъанин Фабрика', N'Zrenjanin fabrika', N'22501', NULL),
    (N'(pruga od 210 km, strana 37)', 37, 210, 128, N'OK', NULL, N'Елемир', N'Elemir', N'22503', NULL),
    (N'(pruga od 210 km, strana 37)', 37, 210, 137, N'OK', NULL, N'Меленци. ..''', N'Melenci', N'22504', NULL),
    (N'(pruga od 210 km, strana 37)', 37, 210, 144, N'OK', NULL, N'Кумане', N'Kumane', N'22505', NULL),
    (N'(pruga od 210 km, strana 37)', 37, 210, 154, N'OK', NULL, N'Нови Бече}', N'Novi Bečej', N'22506', NULL),
    (N'(pruga od 210 km, strana 37)', 37, 210, 171, N'OK', NULL, N'Банат. Милошево поле', N'Banatsko Miloševo polje', N'22508', NULL),
    (N'(pruga od 210 km, strana 37)', 37, 210, 210, N'IZVEDENO', '660', N'(nije u OCR-u)', N'Banatsko Veliko Selo gr.', N'22899', N'kraj pruge nije u OCR-u; Kikinda granica (660) jer se slaže sa DIUM (Zrenjanin fabrika 94, Elemir 82 km)');
INSERT #st34 (Pruga, Strana, Duzina, Km, Vrsta, GranicaSifra, NazivOCR, Naziv, Kod, Napomena) VALUES
    (N'Beograd ranžirna – Vršac gr.', 38, 130, 0, N'KRAJ', NULL, N'Београд ранжирна (zaglavlje)', N'Beograd ranžirna A', N'16201', N'Beograd ranžirna = A (odluka korisnika)'),
    (N'Beograd ranžirna – Vršac gr.', 38, 130, 24, N'OK', NULL, N'Београд Дунав', N'Beograd dunav', N'16005', NULL),
    (N'Beograd ranžirna – Vršac gr.', 38, 130, 45, N'OK', NULL, N'ПАНЧЕВО ВАРОШ', N'Pančevo varoš', N'21001', NULL),
    (N'Beograd ranžirna – Vršac gr.', 38, 130, 61, N'OK', NULL, N'Банатско Ново Село', N'Banatsko Novo Selo', N'21002', NULL),
    (N'Beograd ranžirna – Vršac gr.', 38, 130, 74, N'OK', NULL, N'Владимировац', N'Vladimirovac', N'21003', NULL),
    (N'Beograd ranžirna – Vršac gr.', 38, 130, 82, N'OK', NULL, N'Алибунар........-', N'Alibunar', N'21004', NULL),
    (N'Beograd ranžirna – Vršac gr.', 38, 130, 88, N'OK', NULL, N'Банатски Карловац', N'Banatski Karlovac', N'21005', NULL),
    (N'Beograd ranžirna – Vršac gr.', 38, 130, 130, N'KRAJ', '661', N'Вршац гр. (zaglavlje)', N'Vršac gr.', N'21099', N'granična tačka 661'),
    (N'(pruga od 134 km, strana 39)', 39, 134, 4, N'OK', NULL, N'Зреъанин фабрика', N'Zrenjanin fabrika', N'22501', NULL),
    (N'(pruga od 134 km, strana 39)', 39, 134, 42, N'OK', NULL, N'Бока', N'Boka', N'21611', NULL),
    (N'(pruga od 134 km, strana 39)', 39, 134, 65, N'OK', NULL, N'Велика Греда', N'Velika Greda', N'21606', NULL),
    (N'(pruga od 134 km, strana 39)', 39, 134, 71, N'OK', NULL, N'Банатско Пландиште', N'Banatsko Plandište', N'21605', NULL),
    (N'(pruga od 134 km, strana 39)', 39, 134, 108, N'OK', NULL, N'Потпораь', N'Potporanj', N'21301', NULL),
    (N'(pruga od 134 km, strana 39)', 39, 134, 132, N'OK', NULL, N'Бела Црква', N'Bela Crkva', N'21305', NULL),
    (N'Banatsko Miloševo – Subotica', 40, 84, 0, N'KRAJ', NULL, N'Банатско Милошево (zaglavlje)', N'Banatsko Miloševo', N'22509', NULL),
    (N'Banatsko Miloševo – Subotica', 40, 84, 27, N'OK', NULL, N'Остодмйево', N'Ostojićevo', N'22604', NULL),
    (N'Banatsko Miloševo – Subotica', 40, 84, 71, N'OK', NULL, N'Биково. .’..-', N'Bikovo', N'23807', NULL),
    (N'Banatsko Miloševo – Subotica', 40, 84, 84, N'KRAJ', NULL, N'Суботица (zaglavlje)', N'Subotica', N'23450', NULL);
/* </ST34> */

DECLARE @izvor nvarchar(30) = N'STP34_2001';
DECLARE @n int;

-- Ispravljena šifra u CSV-u briše staru vezu sa stanicom, pa korak 3 povezuje ponovo po novoj šifri.
UPDATE t SET Strana = s.Strana, Vrsta = s.Vrsta, GranicaSifra = s.GranicaSifra, NazivOCR = s.NazivOCR, Kod = s.Kod, Napomena = s.Napomena,
             StanicaID = CASE WHEN ISNULL(t.Kod, N'') <> ISNULL(s.Kod, N'') THEN NULL ELSE t.StanicaID END,
             Izvor = @izvor, Izmenio = SUSER_SNAME(), Izmenjeno = SYSDATETIME()
FROM planiranje.OP_KomST34 t JOIN #st34 s ON s.Pruga = t.Pruga AND s.Duzina = t.Duzina AND s.Km = t.Km AND s.Naziv = t.Naziv
WHERE t.Strana <> s.Strana OR t.Vrsta <> s.Vrsta OR ISNULL(t.GranicaSifra, '') <> ISNULL(s.GranicaSifra, '') OR ISNULL(t.NazivOCR, N'') <> ISNULL(s.NazivOCR, N'')
   OR ISNULL(t.Kod, N'') <> ISNULL(s.Kod, N'') OR ISNULL(t.Napomena, N'') <> ISNULL(s.Napomena, N'') OR t.Izvor <> @izvor;
SET @n = @@ROWCOUNT;
IF @n > 0 PRINT N'OP_KomST34: osveženo ' + CAST(@n AS nvarchar(10));

INSERT planiranje.OP_KomST34 (Pruga, Strana, Duzina, Km, Vrsta, GranicaSifra, NazivOCR, Naziv, Kod, Napomena, Izvor)
SELECT s.Pruga, s.Strana, s.Duzina, s.Km, s.Vrsta, s.GranicaSifra, s.NazivOCR, s.Naziv, s.Kod, s.Napomena, @izvor FROM #st34 s
WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_KomST34 t WHERE t.Pruga = s.Pruga AND t.Duzina = s.Duzina AND t.Km = s.Km AND t.Naziv = s.Naziv);
SET @n = @@ROWCOUNT;
IF @n > 0 PRINT N'OP_KomST34: dodato ' + CAST(@n AS nvarchar(10));

-- Redovi kojih više nema u CSV-u (ispravljen naziv ili km) se brišu, da ne ostanu kao pogrešne tačke.
DELETE t FROM planiranje.OP_KomST34 t
WHERE NOT EXISTS (SELECT 1 FROM #st34 s WHERE s.Pruga = t.Pruga AND s.Duzina = t.Duzina AND s.Km = t.Km AND s.Naziv = t.Naziv);
SET @n = @@ROWCOUNT;
IF @n > 0 PRINT N'OP_KomST34: obrisano ' + CAST(@n AS nvarchar(10));
DROP TABLE #st34;
GO

/* 3. Veza sa stanicama -------------------------------------------------- */
IF OBJECT_ID(N'tempdb..#st') IS NOT NULL DROP TABLE #st;
SELECT  COALESCE(s.DuplikatOd, s.ID) AS StanicaID, s.Naziv,
        CAST(CASE WHEN LEN(d.c) = 7 AND LEFT(d.c, 2) = N'72' THEN RIGHT(d.c, 5)
                  WHEN LEN(d.c) = 8 AND LEFT(d.c, 2) = N'72' THEN SUBSTRING(d.c, 3, 5)
                  WHEN LEN(d.c) = 6 THEN LEFT(d.c, 5)
                  WHEN LEN(d.c) = 5 THEN d.c END AS nvarchar(5)) COLLATE DATABASE_DEFAULT AS Kod
INTO    #st
FROM    planiranje.OP_Stanice s
CROSS APPLY (SELECT CASE WHEN s.UIC NOT LIKE N'%[^0-9 -]%' THEN REPLACE(REPLACE(s.UIC, N'-', N''), N' ', N'') END AS c) d;

IF OBJECT_ID(N'tempdb..#kand') IS NOT NULL DROP TABLE #kand;
CREATE TABLE #kand (ID int NOT NULL, StanicaID int NOT NULL, Nacin tinyint NOT NULL);
-- 1: po šifri; 2: po šifri i nazivu; 3: po nazivu
INSERT #kand (ID, StanicaID, Nacin)
SELECT DISTINCT t.ID, s.StanicaID, 1 FROM planiranje.OP_KomST34 t JOIN #st s ON s.Kod = t.Kod WHERE t.Kod IS NOT NULL;
INSERT #kand (ID, StanicaID, Nacin)
SELECT DISTINCT t.ID, s.StanicaID, 2 FROM planiranje.OP_KomST34 t JOIN #st s ON s.Kod = t.Kod
WHERE t.Kod IS NOT NULL AND s.Naziv COLLATE Latin1_General_CI_AI = t.Naziv COLLATE Latin1_General_CI_AI;
INSERT #kand (ID, StanicaID, Nacin)
SELECT DISTINCT t.ID, s.StanicaID, 3 FROM planiranje.OP_KomST34 t JOIN #st s ON s.Naziv COLLATE Latin1_General_CI_AI = t.Naziv COLLATE Latin1_General_CI_AI;

UPDATE t SET StanicaID = k.StanicaID, Izmenio = SUSER_SNAME(), Izmenjeno = SYSDATETIME()
FROM planiranje.OP_KomST34 t
CROSS APPLY (SELECT TOP 1 x.StanicaID FROM (SELECT Nacin, MIN(StanicaID) AS StanicaID FROM #kand WHERE ID = t.ID GROUP BY Nacin HAVING COUNT(DISTINCT StanicaID) = 1) x
             ORDER BY x.Nacin) k
WHERE t.StanicaID IS NULL;
GO

/* 4. Pogled ------------------------------------------------------------- */
IF OBJECT_ID(N'planiranje.OP_vKomST34', N'V') IS NOT NULL
    DROP VIEW planiranje.OP_vKomST34;
GO
CREATE VIEW planiranje.OP_vKomST34
AS
SELECT  t.ID, t.Pruga, t.Strana, t.Duzina, t.Km, t.Vrsta, t.GranicaSifra, t.Naziv, t.StanicaID, t.Izvor
FROM    planiranje.OP_KomST34 t;
GO

/* 5. Izveštaj ----------------------------------------------------------- */
SELECT N'Broj redova' AS Provera, COUNT(*) AS Redova, COUNT(DISTINCT Pruga + N'|' + CAST(Duzina AS nvarchar(10))) AS Pruga,
       SUM(CASE WHEN StanicaID IS NOT NULL THEN 1 ELSE 0 END) AS Povezano,
       SUM(CASE WHEN StanicaID IS NULL AND GranicaSifra IS NULL THEN 1 ELSE 0 END) AS Nepovezano
FROM planiranje.OP_KomST34;

SELECT N'ST 34 stanica bez veze sa OP_Stanice' AS Provera, t.Pruga, t.Km, t.Naziv, t.Kod,
       (SELECT COUNT(DISTINCT k.StanicaID) FROM #kand k WHERE k.ID = t.ID) AS Kandidata
FROM planiranje.OP_KomST34 t WHERE t.StanicaID IS NULL AND t.GranicaSifra IS NULL ORDER BY t.Pruga, t.Km;

DROP TABLE #kand;
DROP TABLE #st;
PRINT N'OP_038 završena.';
GO

/* Poništavanje (ručno, po potrebi; briše i podatke):

DROP VIEW planiranje.OP_vKomST34;
DROP TABLE planiranje.OP_KomST34;
*/
