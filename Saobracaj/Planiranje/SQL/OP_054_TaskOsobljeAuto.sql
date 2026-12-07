/* =====================================================================
   OP_054_TaskOsobljeAuto.sql
   Automatska radna mesta taska (docs/RESENJE_RADNA_MESTA_TASKA.md, 06.12.2026).

   - planiranje.OP_TaskVrsta: vrste taska (vuča vozova i ostalo), 9 vrsta.
   - planiranje.OP_TaskVrstaOsoblje: pravila (39) – koja radna mesta vrsta taska traži,
     u kojoj stanici rad počinje (POLAZNA / KRAJNJA) i kada (Termin). Pravila se
     upisuju samo za vrstu koja ih još nema, pa ponovno pokretanje ne briše izmene.
   - OP_Task.VrstaTaska, OsobljePopunjeno, OsobljePopunio: vrsta i oznaka da je
     task jednom popunjen po pravilima (posle toga ga program ne popunjava sam).
   - OP_TaskOsoblje.Izvor (AUTO / RUCNO) i LokomotivaID (mašinovođa dodatne lokomotive).
   - Nova uloga POMOCNIK_MASINOVODJE u CK_OP_TaskOsoblje_Uloga i CK_OP_Zadatak_Uloga.
   - U dbo se ništa ne menja. Može da se pokrene više puta.
   - Pokreće se ručno, posle OP_053 (na radnoj bazi pokreće korisnik).
     Program radi i bez nje, ali bez automatskih radnih mesta.
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ARITHABORT ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO
IF OBJECT_ID(N'planiranje.OP_TaskOsoblje', N'U') IS NULL
    RAISERROR(N'Prvo pokrenuti OP_025_TaskOsoblje.sql i OP_027_TaskOsobljeUloge.sql.', 16, 1);
GO

/* 1. Vrste taska ------------------------------------------------------ */
IF OBJECT_ID(N'planiranje.OP_TaskVrsta', N'U') IS NULL
BEGIN
    CREATE TABLE planiranje.OP_TaskVrsta
    (
        Sifra       nvarchar(20)   NOT NULL CONSTRAINT PK_OP_TaskVrsta PRIMARY KEY,
        Naziv       nvarchar(100)  NOT NULL,
        Grupa       nvarchar(10)   NOT NULL CONSTRAINT CK_OP_TaskVrsta_Grupa CHECK (Grupa IN (N'VUCA', N'OSTALO')),
        RB          int            NOT NULL,
        Aktivna     bit            NOT NULL CONSTRAINT DF_OP_TaskVrsta_Aktivna DEFAULT (1)
    );
    PRINT N'1. OP_TaskVrsta napravljena.';
END
GO

DECLARE @v TABLE (Sifra nvarchar(20), Naziv nvarchar(100), Grupa nvarchar(10), RB int);
INSERT @v VALUES (N'TRANZIT',     N'Voz u tranzitu',                N'VUCA',   10);
INSERT @v VALUES (N'PRIJEM_GR',   N'Prijem GR / Predaja UN',        N'VUCA',   20);
INSERT @v VALUES (N'PRIJEM_UN',   N'Prijem UN / Predaja UN',        N'VUCA',   30);
INSERT @v VALUES (N'PREDAJA_GR',  N'Prijem UN / Predaja GR',        N'VUCA',   40);
INSERT @v VALUES (N'MANEVRA',     N'Manevra',                       N'OSTALO', 50);
INSERT @v VALUES (N'IND_KOLOSEK', N'Industrijski kolosek',          N'OSTALO', 55);
INSERT @v VALUES (N'VAGANJE',     N'Vaganje',                       N'OSTALO', 60);
INSERT @v VALUES (N'TEH_PREGLED', N'Tehnički pregled',              N'OSTALO', 70);
INSERT @v VALUES (N'KOM_PREGLED', N'Komercijalni pregled',          N'OSTALO', 80);
INSERT planiranje.OP_TaskVrsta (Sifra, Naziv, Grupa, RB)
SELECT v.Sifra, v.Naziv, v.Grupa, v.RB FROM @v v
WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_TaskVrsta x WHERE x.Sifra = v.Sifra);
IF @@ROWCOUNT > 0 PRINT N'1. Vrste taska upisane.';
GO

/* 2. Nova uloga: pomoćnik mašinovođe ---------------------------------- */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_TaskOsoblje_Uloga' AND definition LIKE N'%POMOCNIK_MASINOVODJE%')
BEGIN
    BEGIN TRAN;
    ALTER TABLE planiranje.OP_TaskOsoblje DROP CONSTRAINT CK_OP_TaskOsoblje_Uloga;
    ALTER TABLE planiranje.OP_TaskOsoblje ADD CONSTRAINT CK_OP_TaskOsoblje_Uloga
        CHECK (Uloga IN (N'MASINOVODJA', N'PREGLEDAC_PRIJEM', N'PREGLEDAC_PREDAJA', N'MANEVRISTA', N'VOZOVODJA', N'MASINOVODJA_MANEVRA', N'OSTALO',
                         N'POMOCNIK_MASINOVODJE'));
    COMMIT;
    PRINT N'2. Uloge radnih mesta taska: dodat pomoćnik mašinovođe.';
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OP_Zadatak_Uloga' AND definition LIKE N'%POMOCNIK_MASINOVODJE%')
BEGIN
    BEGIN TRAN;
    ALTER TABLE planiranje.OP_Zadatak DROP CONSTRAINT CK_OP_Zadatak_Uloga;
    ALTER TABLE planiranje.OP_Zadatak ADD CONSTRAINT CK_OP_Zadatak_Uloga
        CHECK (Uloga IN (N'MASINOVODJA', N'PREGLEDAC_PRIJEM', N'PREGLEDAC_PREDAJA', N'PREVOZ_MASINOVODJA', N'PREVOZ_PRIJEM', N'PREVOZ_PREDAJA',
                         N'MANEVRISTA', N'VOZOVODJA', N'MASINOVODJA_MANEVRA', N'OSTALO', N'POMOCNIK_MASINOVODJE'));
    COMMIT;
    PRINT N'2. Uloge zadataka: dodat pomoćnik mašinovođe.';
END
GO

/* 3. Pravila: radna mesta po vrsti taska ------------------------------- */
IF OBJECT_ID(N'planiranje.OP_TaskVrstaOsoblje', N'U') IS NULL
BEGIN
    CREATE TABLE planiranje.OP_TaskVrstaOsoblje
    (
        ID          int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TaskVrstaOsoblje PRIMARY KEY,
        VrstaTaska  nvarchar(20)   NOT NULL CONSTRAINT FK_OP_TaskVrstaOsoblje_Vrsta REFERENCES planiranje.OP_TaskVrsta(Sifra),
        Uloga       nvarchar(20)   NOT NULL,
        Broj        int            NOT NULL CONSTRAINT DF_OP_TaskVrstaOsoblje_Broj DEFAULT (1)
                                   CONSTRAINT CK_OP_TaskVrstaOsoblje_Broj CHECK (Broj BETWEEN 1 AND 9),
        Stanica     nvarchar(10)   NOT NULL CONSTRAINT CK_OP_TaskVrstaOsoblje_Stanica CHECK (Stanica IN (N'POLAZNA', N'KRAJNJA')),
        Termin      nvarchar(20)   NOT NULL CONSTRAINT CK_OP_TaskVrstaOsoblje_Termin CHECK (Termin IN (N'PRE_POLASKA', N'VOZNJA', N'POSLE_DOLASKA', N'TRAJANJE_TASKA')),
        TrajanjeMin int            NOT NULL CONSTRAINT DF_OP_TaskVrstaOsoblje_TrajanjeMin DEFAULT (60)
                                   CONSTRAINT CK_OP_TaskVrstaOsoblje_TrajanjeMin CHECK (TrajanjeMin > 0),
        -- Prazno: uvek; E ili D: samo kad je vučna lokomotiva taska te vrste vuče.
        Pogon       char(1)        NULL CONSTRAINT CK_OP_TaskVrstaOsoblje_Pogon CHECK (Pogon IN ('E', 'D')),
        RB          int            NOT NULL,
        Napomena    nvarchar(200)  NULL,
        Aktivno     bit            NOT NULL CONSTRAINT DF_OP_TaskVrstaOsoblje_Aktivno DEFAULT (1),
        CONSTRAINT CK_OP_TaskVrstaOsoblje_Uloga CHECK (Uloga IN (N'MASINOVODJA', N'PREGLEDAC_PRIJEM', N'PREGLEDAC_PREDAJA', N'MANEVRISTA', N'VOZOVODJA',
                                                                N'MASINOVODJA_MANEVRA', N'OSTALO', N'POMOCNIK_MASINOVODJE'))
    );
    CREATE UNIQUE INDEX UX_OP_TaskVrstaOsoblje_RB ON planiranje.OP_TaskVrstaOsoblje(VrstaTaska, RB);
    PRINT N'3. OP_TaskVrstaOsoblje napravljena.';
END
GO

-- Pravila iz tabele „Tabela_za_Pantu.xlsx“ sa odgovorima od 06.12.2026; vrsta koja već ima pravila se ne dira.
DECLARE @p TABLE (VrstaTaska nvarchar(20), RB int, Uloga nvarchar(20), Stanica nvarchar(10), Termin nvarchar(20), Pogon char(1), Napomena nvarchar(200));
DECLARE @vuca TABLE (Sifra nvarchar(20));
INSERT @vuca VALUES (N'TRANZIT');
INSERT @vuca VALUES (N'PRIJEM_GR');
INSERT @vuca VALUES (N'PRIJEM_UN');
INSERT @vuca VALUES (N'PREDAJA_GR');
-- Vuča vozova: posada voza, pregledač na prijemu i predaji; osim tranzita i dva manevrista na prijemu.
INSERT @p SELECT Sifra, 10, N'MASINOVODJA',          N'POLAZNA', N'VOZNJA',        NULL, NULL FROM @vuca;
INSERT @p SELECT Sifra, 20, N'POMOCNIK_MASINOVODJE', N'POLAZNA', N'VOZNJA',        'D',  NULL FROM @vuca;
INSERT @p SELECT Sifra, 30, N'VOZOVODJA',            N'POLAZNA', N'VOZNJA',        NULL, NULL FROM @vuca;
INSERT @p SELECT Sifra, 40, N'PREGLEDAC_PRIJEM',     N'POLAZNA', N'PRE_POLASKA',   NULL, NULL FROM @vuca;
INSERT @p SELECT Sifra, 50, N'PREGLEDAC_PREDAJA',    N'KRAJNJA', N'POSLE_DOLASKA', NULL, NULL FROM @vuca;
INSERT @p SELECT Sifra, 60, N'MANEVRISTA',           N'POLAZNA', N'PRE_POLASKA',   NULL, N'Rukovalac manevre' FROM @vuca WHERE Sifra <> N'TRANZIT';
INSERT @p SELECT Sifra, 70, N'MANEVRISTA',           N'POLAZNA', N'PRE_POLASKA',   NULL, NULL FROM @vuca WHERE Sifra <> N'TRANZIT';
-- Manevra: tim za vreme taska u polaznoj stanici; od mašinovođa samo mašinovođa na manevri (odluka 06.12.2026).
INSERT @p VALUES (N'MANEVRA', 20, N'MASINOVODJA_MANEVRA', N'POLAZNA', N'TRAJANJE_TASKA', NULL, NULL);
INSERT @p VALUES (N'MANEVRA', 30, N'VOZOVODJA',           N'POLAZNA', N'TRAJANJE_TASKA', NULL, NULL);
INSERT @p VALUES (N'MANEVRA', 40, N'MANEVRISTA',          N'POLAZNA', N'TRAJANJE_TASKA', NULL, N'Rukovalac manevre');
INSERT @p VALUES (N'MANEVRA', 50, N'MANEVRISTA',          N'POLAZNA', N'TRAJANJE_TASKA', NULL, NULL);
-- Industrijski kolosek (postavka na kolosek klijenta i izvlačenje; odluka 06.12.2026 po analizi evidencije rada):
-- mašinovođa na manevri i manevrista za vreme taska u polaznoj stanici.
INSERT @p VALUES (N'IND_KOLOSEK', 10, N'MASINOVODJA_MANEVRA', N'POLAZNA', N'TRAJANJE_TASKA', NULL, NULL);
INSERT @p VALUES (N'IND_KOLOSEK', 20, N'MANEVRISTA',          N'POLAZNA', N'TRAJANJE_TASKA', NULL, NULL);
-- Vaganje: isto kao manevra, bez običnog mašinovođe (odluka 06.12.2026).
INSERT @p SELECT N'VAGANJE', RB, Uloga, Stanica, Termin, Pogon, Napomena FROM @p WHERE VrstaTaska = N'MANEVRA';
INSERT @p VALUES (N'TEH_PREGLED', 10, N'PREGLEDAC_PRIJEM', N'POLAZNA', N'TRAJANJE_TASKA', NULL, NULL);
INSERT @p VALUES (N'KOM_PREGLED', 10, N'VOZOVODJA',        N'POLAZNA', N'TRAJANJE_TASKA', NULL, NULL);
INSERT @p VALUES (N'KOM_PREGLED', 20, N'PREGLEDAC_PRIJEM', N'POLAZNA', N'TRAJANJE_TASKA', NULL, NULL);

INSERT planiranje.OP_TaskVrstaOsoblje (VrstaTaska, Uloga, Stanica, Termin, Pogon, RB, Napomena)
SELECT p.VrstaTaska, p.Uloga, p.Stanica, p.Termin, p.Pogon, p.RB, p.Napomena FROM @p p
WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_TaskVrstaOsoblje x WHERE x.VrstaTaska = p.VrstaTaska);
IF @@ROWCOUNT > 0 PRINT N'3. Pravila radnih mesta upisana.';
GO

/* 4. Task: vrsta i oznaka popunjavanja --------------------------------- */
IF COL_LENGTH(N'planiranje.OP_Task', N'VrstaTaska') IS NULL
BEGIN
    ALTER TABLE planiranje.OP_Task ADD VrstaTaska nvarchar(20) NULL
        CONSTRAINT FK_OP_Task_Vrsta REFERENCES planiranje.OP_TaskVrsta(Sifra);
    PRINT N'4. OP_Task.VrstaTaska dodata.';
END
GO
IF COL_LENGTH(N'planiranje.OP_Task', N'OsobljePopunjeno') IS NULL
BEGIN
    ALTER TABLE planiranje.OP_Task ADD OsobljePopunjeno datetime2(0) NULL, OsobljePopunio nvarchar(50) NULL;
    PRINT N'4. OP_Task.OsobljePopunjeno i OsobljePopunio dodati.';
END
GO

/* 5. Radno mesto: izvor i lokomotiva ------------------------------------ */
IF COL_LENGTH(N'planiranje.OP_TaskOsoblje', N'Izvor') IS NULL
BEGIN
    ALTER TABLE planiranje.OP_TaskOsoblje ADD Izvor nvarchar(10) NOT NULL
        CONSTRAINT DF_OP_TaskOsoblje_Izvor DEFAULT (N'RUCNO')
        CONSTRAINT CK_OP_TaskOsoblje_Izvor CHECK (Izvor IN (N'AUTO', N'RUCNO'));
    PRINT N'5. OP_TaskOsoblje.Izvor dodat.';
END
GO
-- Bez stranog ključa: lokomotiva taska je u OP_TaskLokomotiva, a mesto ostaje i kad se lokomotiva skine (zadatak već poslat).
IF COL_LENGTH(N'planiranje.OP_TaskOsoblje', N'LokomotivaID') IS NULL
BEGIN
    ALTER TABLE planiranje.OP_TaskOsoblje ADD LokomotivaID int NULL;
    PRINT N'5. OP_TaskOsoblje.LokomotivaID dodata.';
END
GO

/* Provera -------------------------------------------------------------- */
SELECT N'Pravila po vrsti taska (OP_054)' AS Provera, v.RB, v.Sifra, v.Naziv,
       (SELECT COUNT(*) FROM planiranje.OP_TaskVrstaOsoblje p WHERE p.VrstaTaska = v.Sifra AND p.Aktivno = 1) AS RadnihMesta
FROM planiranje.OP_TaskVrsta v ORDER BY v.RB;
SELECT N'Ukupno pravila (očekivano 39)' AS Provera, COUNT(*) AS Broj FROM planiranje.OP_TaskVrstaOsoblje;
GO

PRINT N'OP_054 završena.';
GO

/* Poništavanje (ručno, po potrebi):

ALTER TABLE planiranje.OP_TaskOsoblje DROP CONSTRAINT CK_OP_TaskOsoblje_Izvor;
ALTER TABLE planiranje.OP_TaskOsoblje DROP CONSTRAINT DF_OP_TaskOsoblje_Izvor;
ALTER TABLE planiranje.OP_TaskOsoblje DROP COLUMN Izvor, LokomotivaID;
ALTER TABLE planiranje.OP_Task DROP CONSTRAINT FK_OP_Task_Vrsta;
ALTER TABLE planiranje.OP_Task DROP COLUMN VrstaTaska, OsobljePopunjeno, OsobljePopunio;
DROP TABLE planiranje.OP_TaskVrstaOsoblje;
DROP TABLE planiranje.OP_TaskVrsta;
-- Uloga POMOCNIK_MASINOVODJE ostaje u ograničenjima (vraća se samo ako je nijedno mesto ni zadatak nema).
*/
