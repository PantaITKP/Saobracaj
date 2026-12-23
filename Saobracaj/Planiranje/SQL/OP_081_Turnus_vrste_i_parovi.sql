/* =====================================================================
   OP_081_Turnus_vrste_i_parovi.sql
   Mobile 017: vrste turnusa (Redovni, Na poziv, Dežurstvo 24h), potvrđeni radni dani, parovi (PAR, NASLEDNIK) i pogled za server.

   Pravi (postojeće tabele se NE menjaju – samo nove tabele, nov red šifarnika pravila dana i nov pogled):
   1. planiranje.OP_TurnusVrsta (+ OP_TurnusVrstaIstorija) – vrsta turnusa i parametri. Turnus bez reda = 'Redovni' (kao do sada).
        Vrsta 'NaPoziv'      – bez plana smena (generator ga preskače: turnus nema stavki).
        Vrsta 'Dezurstvo24h' – TrajanjeDana (period dežurstva), stavke = N dana „Dežurstvo 24h“ + N dana „Slobodan dan“;
                               DezurstvoPraviloID = pravilo dana dežurstva (dan u periodu dežurstva).
        SatiRadaU24h / MinOdmorPosleH – pravilo odmora (12 h rada u poslednjih 24 h → najmanje 6 h odmora posle odjave), čita ga server pri prijavi smene.
   2. planiranje.OP_TurnusPotvrdjenDan (+ OP_TurnusPotvrdjenDanIstorija) – potvrđen radni dan (Osoblje → „Potvrđena“, Turnusi) za zaposlene
      „Na poziv“ i „Dežurstvo 24h“: jedan aktivan red po radniku i danu (UNIQUE (DeSifra, Datum, Ponisteno), Ponisteno IS NULL = aktivno);
      redovi se ne brišu (poništenje = Ponisteno, Ponistio, RazlogPonistenja). Od / Do = vreme rada (kasnija dorada, može prazno).
   3. planiranje.OP_TurnusPar (+ OP_TurnusParIstorija) – veze zaposlenih: 'PAR' (rade zajedno, isti turnus i dani) i 'NASLEDNIK' (B preuzima posle A;
      kod dežurstva smena po periodu PeriodDana, ukrug). Važenje Od / Do; zatvaranje = Do ili Aktivan = 0; redovi se ne brišu.
   4. Pravilo dana „Dežurstvo 24h“ (Tip O – ostalo, bez vremena, ne broji se kao smena) u planiranje.OP_TurnusPraviloDan, ako ga nema.
   5. planiranje.OP_vTurnusZaposlenogDan – za zaposlenog i datum (2026-01-01 … 2031-08-09): turnus, vrsta, period dežurstva, potvrđen radni dan,
      parametri odmora (ugovor Mobile/UGOVOR_turnusi_vrste.md). Server čita samo ovaj pogled.

   Rezervna kopija: definicije objekata sa istim nazivom (ponovno pokretanje) u planiranje.bkp_OP081_Objekti. Postojeći podaci se ne menjaju
   (osim jednog novog reda šifarnika pravila dana), pa kopija redova nije potrebna; kontrolni zbir plana i pogleda pre i posle je u ispisu.

   Provere (sve moraju da prođu, inače ROLLBACK):
   - objekti postoje; pravilo „Dežurstvo 24h“ postoji tačno jednom;
   - kontrolni zbir postojećih tabela plana (OP_TurnusPlanDan, OP_Smena, OP_OsobljePlan, OP_Turnus, OP_TurnusStavka, OP_TurnusPomakPromena,
     OP_TurnusPraviloDan bez novog reda) i pogleda (OP_vOsoblje, OP_vOdsustvo, OP_vTurnusPlanDanZakljucan) isti pre i posle;
   - pogled: svi postojeći zaposleni su 'Redovni' (nema vrste), nijedan dan nije potvrđen ni u dežurstvu; broj redova za 298 u januaru 2027 = 31;
   - proba u tački čuvanja (samo 298, sve se vraća): turnus „[TEST] 017 proba“ (NaPoziv), potvrđen dan 298 → pogled: NaPoziv, PotvrdjenRadniDan = 1;
     poništenje → PotvrdjenRadniDan = 0 i istorija 2 reda.

   Pravila: SQL Server 2008 R2, nivo kompatibilnosti 80 (bez TRY_CONVERT, IIF, THROW, CONCAT, OFFSET, APPLY, CTE). dbo se samo čita.
   Bez DROP TABLE i bez brisanja podataka. Može da se pokrene više puta.
   Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_081_Turnus_vrste_i_parovi.sql [-Potvrdi]  (0 = proba / ROLLBACK, 1 = COMMIT).
   Delovi skripte su odvojeni sa GO i rade u istoj transakciji; ako jedan deo padne, ostali se samo kompajliraju (SET NOEXEC ON).
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ARITHABORT ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI   (@Commit: 0 = proba / ROLLBACK, 1 = COMMIT)
CREATE TABLE #Stanje (Faza nvarchar(10) NOT NULL, Tabela nvarchar(60) NOT NULL, Redova int NULL, Kontrola int NULL);
GO
DECLARE @Commit bit;
SELECT @Commit = Potvrdi FROM #Cfg;
PRINT N'=== OP_081 | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';

IF OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_Turnus', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_TurnusPraviloDan', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_TurnusPomakPromena', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_vTurnusPlanDanZakljucan', N'V') IS NULL OR OBJECT_ID(N'planiranje.OP_vOsoblje', N'V') IS NULL
   OR OBJECT_ID(N'planiranje.OP_vOdsustvo', N'V') IS NULL OR COL_LENGTH(N'planiranje.OP_OsobljePlan', N'TurnusGrupa') IS NULL
BEGIN
    RAISERROR(N'OP_081: nedostaju tabele plana turnusa ili OP_077 / OP_080. Ništa nije menjano.', 16, 1);
    SET NOEXEC ON;
END
GO
/* ---------- Stanje pre (kontrolni zbir postojećih tabela i pogleda) ---------- */
INSERT #Stanje SELECT N'PRE', N'OP_TurnusPlanDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Odsustvo, MaticnaStanicaID, OJStanicaID)) FROM planiranje.OP_TurnusPlanDan;
INSERT #Stanje SELECT N'PRE', N'OP_Smena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, PlanDanID)) FROM planiranje.OP_Smena;
INSERT #Stanje SELECT N'PRE', N'OP_OsobljePlan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, Aktivan, TurnusID, TurnusPomak, MaticnaStanicaID, OJStanicaID, TurnusGrupa)) FROM planiranje.OP_OsobljePlan;
INSERT #Stanje SELECT N'PRE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Aktivan, MesecPraviloID, Obrazac)) FROM planiranje.OP_Turnus;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusStavka', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, TurnusID, RB, PraviloDanID)) FROM planiranje.OP_TurnusStavka;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusPomakPromena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, OdDatuma, TurnusID, Pomak)) FROM planiranje.OP_TurnusPomakPromena;
INSERT #Stanje SELECT N'PRE', N'OP_TurnusPraviloDan (postojeći)', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Tip, Pocetak, TrajanjeH, BrojDana, Smena, Aktivan)) FROM planiranje.OP_TurnusPraviloDan;
INSERT #Stanje SELECT N'PRE', N'OP_vOsoblje', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_vOsoblje;
INSERT #Stanje SELECT N'PRE', N'OP_vOdsustvo', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_vOdsustvo;
INSERT #Stanje SELECT N'PRE', N'OP_vTurnusPlanDanZakljucan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, ZahtevID, Poruka)) FROM planiranje.OP_vTurnusPlanDanZakljucan;
SELECT Faza, Tabela, Redova, Kontrola FROM #Stanje ORDER BY Tabela;
GO
BEGIN TRANSACTION;
PRINT N'Transakcija otvorena.';
/* ---------- Rezervna kopija definicija (ponovno pokretanje) ---------- */
IF OBJECT_ID(N'planiranje.bkp_OP081_Objekti', N'U') IS NULL
    CREATE TABLE planiranje.bkp_OP081_Objekti (ID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_bkp_OP081_Objekti PRIMARY KEY,
        Objekat sysname NOT NULL, Definicija nvarchar(max) NULL, Sacuvano datetime NOT NULL CONSTRAINT DF_bkp_OP081_Objekti_Sacuvano DEFAULT (GETDATE()),
        Korisnik nvarchar(128) NOT NULL CONSTRAINT DF_bkp_OP081_Objekti_Korisnik DEFAULT (SUSER_SNAME()));
INSERT planiranje.bkp_OP081_Objekti (Objekat, Definicija)
SELECT N'planiranje.' + o.name, OBJECT_DEFINITION(o.object_id) FROM sys.objects o
WHERE o.schema_id = SCHEMA_ID(N'planiranje') AND o.name IN (N'OP_vTurnusZaposlenogDan');
PRINT N'Rezervna kopija definicija postojećih objekata (ponovno pokretanje): ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' u planiranje.bkp_OP081_Objekti.';

/* ================= 1. Vrsta turnusa ================= */
IF OBJECT_ID(N'planiranje.OP_TurnusVrsta', N'U') IS NULL
BEGIN
    CREATE TABLE planiranje.OP_TurnusVrsta (
        TurnusID           int          NOT NULL CONSTRAINT PK_OP_TurnusVrsta PRIMARY KEY
                                        CONSTRAINT FK_OP_TurnusVrsta_Turnus REFERENCES planiranje.OP_Turnus (ID),
        Vrsta              varchar(12)  NOT NULL CONSTRAINT CK_OP_TurnusVrsta_Vrsta CHECK (Vrsta IN ('Redovni', 'NaPoziv', 'Dezurstvo24h')),
        TrajanjeDana       int          NULL CONSTRAINT CK_OP_TurnusVrsta_Trajanje CHECK (TrajanjeDana IS NULL OR TrajanjeDana BETWEEN 1 AND 31),
        SatiRadaU24h       decimal(5,2) NULL CONSTRAINT CK_OP_TurnusVrsta_Sati CHECK (SatiRadaU24h IS NULL OR (SatiRadaU24h > 0 AND SatiRadaU24h <= 24)),
        MinOdmorPosleH     decimal(5,2) NULL CONSTRAINT CK_OP_TurnusVrsta_Odmor CHECK (MinOdmorPosleH IS NULL OR (MinOdmorPosleH > 0 AND MinOdmorPosleH <= 48)),
        DezurstvoPraviloID int          NULL CONSTRAINT FK_OP_TurnusVrsta_Pravilo REFERENCES planiranje.OP_TurnusPraviloDan (ID),
        Izmenio            nvarchar(100) NULL,
        DatumIzmene        datetime     NULL CONSTRAINT DF_OP_TurnusVrsta_DatumIzmene DEFAULT (GETDATE()),
        -- Dežurstvo ima trajanje, pravilo dana i oba parametra odmora; ostale vrste nemaju trajanje ni pravilo dežurstva.
        CONSTRAINT CK_OP_TurnusVrsta_Polja CHECK (
            (Vrsta = 'Dezurstvo24h' AND TrajanjeDana IS NOT NULL AND DezurstvoPraviloID IS NOT NULL AND SatiRadaU24h IS NOT NULL AND MinOdmorPosleH IS NOT NULL)
         OR (Vrsta <> 'Dezurstvo24h' AND TrajanjeDana IS NULL AND DezurstvoPraviloID IS NULL)),
        -- Parametri odmora idu zajedno (oba ili nijedan).
        CONSTRAINT CK_OP_TurnusVrsta_Odmor2 CHECK ((SatiRadaU24h IS NULL AND MinOdmorPosleH IS NULL) OR (SatiRadaU24h IS NOT NULL AND MinOdmorPosleH IS NOT NULL)));
    PRINT N'1. Tabela planiranje.OP_TurnusVrsta napravljena.';
END
ELSE PRINT N'1. planiranje.OP_TurnusVrsta već postoji.';
IF OBJECT_ID(N'planiranje.OP_TurnusVrstaIstorija', N'U') IS NULL
BEGIN
    CREATE TABLE planiranje.OP_TurnusVrstaIstorija (
        ID                 int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TurnusVrstaIstorija PRIMARY KEY,
        TurnusID           int          NOT NULL,
        Vrsta              varchar(12)  NOT NULL,
        TrajanjeDana       int          NULL,
        SatiRadaU24h       decimal(5,2) NULL,
        MinOdmorPosleH     decimal(5,2) NULL,
        DezurstvoPraviloID int          NULL,
        -- Stanje POSLE radnje (UNOS, IZMENA).
        Radnja             varchar(10)  NOT NULL CONSTRAINT CK_OP_TurnusVrstaIstorija_Radnja CHECK (Radnja IN ('UNOS', 'IZMENA')),
        Promenio           nvarchar(100) NOT NULL,
        Promenjeno         datetime     NOT NULL CONSTRAINT DF_OP_TurnusVrstaIstorija_Promenjeno DEFAULT (GETDATE()));
    CREATE INDEX IX_OP_TurnusVrstaIstorija_Turnus ON planiranje.OP_TurnusVrstaIstorija (TurnusID);
    PRINT N'1. Tabela planiranje.OP_TurnusVrstaIstorija napravljena.';
END

/* ================= 2. Potvrđeni radni dani (Na poziv, Dežurstvo 24h) ================= */
IF OBJECT_ID(N'planiranje.OP_TurnusPotvrdjenDan', N'U') IS NULL
BEGIN
    CREATE TABLE planiranje.OP_TurnusPotvrdjenDan (
        ID               int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TurnusPotvrdjenDan PRIMARY KEY,
        DeSifra          int           NOT NULL CONSTRAINT FK_OP_TurnusPotvrdjenDan_Osoba REFERENCES planiranje.OP_OsobljePlan (DeSifra),
        Datum            date          NOT NULL,
        TurnusID         int           NULL CONSTRAINT FK_OP_TurnusPotvrdjenDan_Turnus REFERENCES planiranje.OP_Turnus (ID),
        [Od]             datetime      NULL,
        [Do]             datetime      NULL,
        Izvor            nvarchar(20)  NOT NULL CONSTRAINT CK_OP_TurnusPotvrdjenDan_Izvor CHECK (Izvor IN (N'Saobracaj', N'Mobilna', N'Web')),
        Forma            nvarchar(30)  NULL,
        Potvrdio         nvarchar(100) NOT NULL,
        PotvrdioDeSifra  int           NULL,
        Kada             datetime      NOT NULL CONSTRAINT DF_OP_TurnusPotvrdjenDan_Kada DEFAULT (GETDATE()),
        Napomena         nvarchar(300) NULL,
        Ponisteno        datetime      NULL,
        Ponistio         nvarchar(100) NULL,
        PonistioDeSifra  int           NULL,
        RazlogPonistenja nvarchar(300) NULL,
        CONSTRAINT CK_OP_TurnusPotvrdjenDan_Vreme CHECK ([Od] IS NULL OR [Do] IS NULL OR [Do] > [Od]),
        CONSTRAINT CK_OP_TurnusPotvrdjenDan_Ponisteno CHECK ((Ponisteno IS NULL AND Ponistio IS NULL) OR (Ponisteno IS NOT NULL AND Ponistio IS NOT NULL)),
        -- Jedan aktivan red (Ponisteno IS NULL) po radniku i danu: UNIQUE tretira NULL kao jednu vrednost.
        CONSTRAINT UQ_OP_TurnusPotvrdjenDan_Aktivan UNIQUE (DeSifra, Datum, Ponisteno));
    PRINT N'2. Tabela planiranje.OP_TurnusPotvrdjenDan napravljena.';
END
ELSE PRINT N'2. planiranje.OP_TurnusPotvrdjenDan već postoji.';
IF OBJECT_ID(N'planiranje.OP_TurnusPotvrdjenDanIstorija', N'U') IS NULL
BEGIN
    CREATE TABLE planiranje.OP_TurnusPotvrdjenDanIstorija (
        ID               int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TurnusPotvrdjenDanIstorija PRIMARY KEY,
        PotvrdjenDanID   int           NOT NULL,
        DeSifra          int           NOT NULL,
        Datum            date          NOT NULL,
        TurnusID         int           NULL,
        [Od]             datetime      NULL,
        [Do]             datetime      NULL,
        Izvor            nvarchar(20)  NOT NULL,
        Forma            nvarchar(30)  NULL,
        -- POTVRDA (nov red), PONISTENJE, IZMENA (Od / Do / napomena) – stanje posle radnje.
        Radnja           varchar(12)   NOT NULL CONSTRAINT CK_OP_TurnusPotvrdjenDanIstorija_Radnja CHECK (Radnja IN ('POTVRDA', 'PONISTENJE', 'IZMENA')),
        Razlog           nvarchar(300) NULL,
        Promenio         nvarchar(100) NOT NULL,
        PromenioDeSifra  int           NULL,
        Promenjeno       datetime      NOT NULL CONSTRAINT DF_OP_TurnusPotvrdjenDanIstorija_Promenjeno DEFAULT (GETDATE()));
    CREATE INDEX IX_OP_TurnusPotvrdjenDanIstorija_Radnik ON planiranje.OP_TurnusPotvrdjenDanIstorija (DeSifra, Datum);
    PRINT N'2. Tabela planiranje.OP_TurnusPotvrdjenDanIstorija napravljena.';
END

/* ================= 3. Parovi (PAR, NASLEDNIK) ================= */
IF OBJECT_ID(N'planiranje.OP_TurnusPar', N'U') IS NULL
BEGIN
    CREATE TABLE planiranje.OP_TurnusPar (
        ID          int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TurnusPar PRIMARY KEY,
        DeSifraA    int           NOT NULL CONSTRAINT FK_OP_TurnusPar_A REFERENCES planiranje.OP_OsobljePlan (DeSifra),
        DeSifraB    int           NOT NULL CONSTRAINT FK_OP_TurnusPar_B REFERENCES planiranje.OP_OsobljePlan (DeSifra),
        Vrsta       varchar(10)   NOT NULL CONSTRAINT CK_OP_TurnusPar_Vrsta CHECK (Vrsta IN ('PAR', 'NASLEDNIK')),
        TurnusID    int           NOT NULL CONSTRAINT FK_OP_TurnusPar_Turnus REFERENCES planiranje.OP_Turnus (ID),
        [Od]        date          NOT NULL,
        [Do]        date          NULL,
        PeriodDana  int           NULL CONSTRAINT CK_OP_TurnusPar_Period CHECK (PeriodDana IS NULL OR PeriodDana BETWEEN 1 AND 366),
        Napomena    nvarchar(300) NULL,
        Aktivan     bit           NOT NULL CONSTRAINT DF_OP_TurnusPar_Aktivan DEFAULT (1),
        Kreirao     nvarchar(100) NOT NULL,
        Kreirano    datetime      NOT NULL CONSTRAINT DF_OP_TurnusPar_Kreirano DEFAULT (GETDATE()),
        Izmenio     nvarchar(100) NULL,
        DatumIzmene datetime      NULL,
        CONSTRAINT CK_OP_TurnusPar_Razliciti CHECK (DeSifraA <> DeSifraB),
        CONSTRAINT CK_OP_TurnusPar_Period2 CHECK ([Do] IS NULL OR [Do] >= [Od]),
        CONSTRAINT CK_OP_TurnusPar_PeriodVrsta CHECK (Vrsta = 'NASLEDNIK' OR PeriodDana IS NULL));
    CREATE INDEX IX_OP_TurnusPar_A ON planiranje.OP_TurnusPar (DeSifraA);
    CREATE INDEX IX_OP_TurnusPar_B ON planiranje.OP_TurnusPar (DeSifraB);
    PRINT N'3. Tabela planiranje.OP_TurnusPar napravljena.';
END
ELSE PRINT N'3. planiranje.OP_TurnusPar već postoji.';
IF OBJECT_ID(N'planiranje.OP_TurnusParIstorija', N'U') IS NULL
BEGIN
    CREATE TABLE planiranje.OP_TurnusParIstorija (
        ID          int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TurnusParIstorija PRIMARY KEY,
        ParID       int           NOT NULL,
        DeSifraA    int           NOT NULL,
        DeSifraB    int           NOT NULL,
        Vrsta       varchar(10)   NOT NULL,
        TurnusID    int           NOT NULL,
        [Od]        date          NOT NULL,
        [Do]        date          NULL,
        PeriodDana  int           NULL,
        Napomena    nvarchar(300) NULL,
        Aktivan     bit           NOT NULL,
        -- Stanje POSLE radnje: UNOS, IZMENA, ZATVARANJE.
        Radnja      varchar(12)   NOT NULL CONSTRAINT CK_OP_TurnusParIstorija_Radnja CHECK (Radnja IN ('UNOS', 'IZMENA', 'ZATVARANJE')),
        Razlog      nvarchar(300) NULL,
        Promenio    nvarchar(100) NOT NULL,
        Promenjeno  datetime      NOT NULL CONSTRAINT DF_OP_TurnusParIstorija_Promenjeno DEFAULT (GETDATE()));
    CREATE INDEX IX_OP_TurnusParIstorija_Par ON planiranje.OP_TurnusParIstorija (ParID);
    PRINT N'3. Tabela planiranje.OP_TurnusParIstorija napravljena.';
END

/* ================= 4. Pravilo dana „Dežurstvo 24h“ ================= */
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_TurnusPraviloDan WHERE Naziv = N'Dežurstvo 24h')
BEGIN
    INSERT planiranje.OP_TurnusPraviloDan (Naziv, Tip, Pocetak, TrajanjeH, BrojDana, Smena, Opis, Aktivan, Izmenio, DatumIzmene)
    VALUES (N'Dežurstvo 24h', 'O', NULL, NULL, 1, 0, N'017: dan u periodu dežurstva (24 h, bez fiksne smene; radni dan = prijava smene ili potvrda).', 1, N'OP_081', GETDATE());
    PRINT N'4. Pravilo dana „Dežurstvo 24h“ dodato (ID ' + CAST(SCOPE_IDENTITY() AS nvarchar(10)) + N').';
END
ELSE PRINT N'4. Pravilo dana „Dežurstvo 24h“ već postoji.';
GO
IF @@TRANCOUNT = 0 SET NOEXEC ON;
GO
IF OBJECT_ID(N'planiranje.OP_vTurnusZaposlenogDan', N'V') IS NOT NULL DROP VIEW planiranje.OP_vTurnusZaposlenogDan;
GO
/* ================= 5. Pogled za server ================= */
CREATE VIEW planiranje.OP_vTurnusZaposlenogDan
AS
-- Jedan red po zaposlenom iz planiranje.OP_OsobljePlan i datumu od 2026-01-01 (master.dbo.spt_values, 2048 dana – do 2031-08-09).
-- Uvek filtrirati po DeSifra i Datum (WHERE DeSifra = @ja AND Datum BETWEEN @od AND @do).
--  TurnusID: turnus reda plana tog dana; bez reda – poslednja izmena turnusa (OP_TurnusPomakPromena) od tog dana, pa turnus radnika (OP_OsobljePlan).
--  VrstaTurnusa: 'Redovni' | 'NaPoziv' | 'Dezurstvo24h' (NULL = radnik bez turnusa).
--  UPerioduDezurstva: dan plana je „Dežurstvo 24h“ (pravilo dežurstva turnusa), nije otkazan; DezurstvoOd / DezurstvoDo = granice tog niza dana u planu.
--  PotvrdjenRadniDan: aktivna potvrda radnog dana (OP_TurnusPotvrdjenDan, Ponisteno IS NULL); PotvrdjenOd / PotvrdjenDo = vreme rada (može prazno).
--  SatiRadaU24h / MinOdmorPosleH: pravilo odmora vrste turnusa (NULL = nema pravila za ovu vrstu).
SELECT  p.DeSifra,
        k.Datum,
        t.ID AS TurnusID,
        t.Naziv AS TurnusNaziv,
        CAST(CASE WHEN t.ID IS NULL THEN NULL ELSE ISNULL(v.Vrsta, 'Redovni') END AS varchar(12)) AS VrstaTurnusa,
        v.TrajanjeDana,
        v.SatiRadaU24h,
        v.MinOdmorPosleH,
        pd.ID AS PlanDanID,
        pd.Tip,
        pd.Status,
        pd.Odsustvo,
        CAST(CASE WHEN v.Vrsta = 'Dezurstvo24h' AND pd.PraviloDanID = v.DezurstvoPraviloID AND pd.Status <> 'X' THEN 1 ELSE 0 END AS bit) AS UPerioduDezurstva,
        CASE WHEN v.Vrsta = 'Dezurstvo24h' AND pd.PraviloDanID = v.DezurstvoPraviloID AND pd.Status <> 'X' THEN
            (SELECT MIN(x.Datum) FROM planiranje.OP_TurnusPlanDan x
             WHERE x.DeSifra = p.DeSifra AND x.Datum <= k.Datum AND x.PraviloDanID = v.DezurstvoPraviloID AND x.Status <> 'X'
               AND NOT EXISTS (SELECT 1 FROM planiranje.OP_TurnusPlanDan y WHERE y.DeSifra = p.DeSifra AND y.Datum > x.Datum AND y.Datum <= k.Datum
                                AND (y.PraviloDanID <> v.DezurstvoPraviloID OR y.Status = 'X'))) END AS DezurstvoOd,
        CASE WHEN v.Vrsta = 'Dezurstvo24h' AND pd.PraviloDanID = v.DezurstvoPraviloID AND pd.Status <> 'X' THEN
            (SELECT MAX(x.Datum) FROM planiranje.OP_TurnusPlanDan x
             WHERE x.DeSifra = p.DeSifra AND x.Datum >= k.Datum AND x.PraviloDanID = v.DezurstvoPraviloID AND x.Status <> 'X'
               AND NOT EXISTS (SELECT 1 FROM planiranje.OP_TurnusPlanDan y WHERE y.DeSifra = p.DeSifra AND y.Datum < x.Datum AND y.Datum >= k.Datum
                                AND (y.PraviloDanID <> v.DezurstvoPraviloID OR y.Status = 'X'))) END AS DezurstvoDo,
        CAST(CASE WHEN pt.ID IS NULL THEN 0 ELSE 1 END AS bit) AS PotvrdjenRadniDan,
        pt.ID AS PotvrdjenDanID,
        pt.[Od] AS PotvrdjenOd,
        pt.[Do] AS PotvrdjenDo,
        pt.Izvor AS PotvrdaIzvor,
        pt.Potvrdio,
        pt.Kada AS PotvrdjenoKada
FROM    planiranje.OP_OsobljePlan p
CROSS JOIN (SELECT CAST(DATEADD(day, n.number, CAST('20260101' AS datetime)) AS date) AS Datum FROM master.dbo.spt_values n WHERE n.type = 'P') k
LEFT JOIN planiranje.OP_TurnusPlanDan pd ON pd.DeSifra = p.DeSifra AND pd.Datum = k.Datum
LEFT JOIN planiranje.OP_Turnus t ON t.ID = COALESCE(pd.TurnusID,
        (SELECT TOP 1 x.TurnusID FROM planiranje.OP_TurnusPomakPromena x WHERE x.DeSifra = p.DeSifra AND x.OdDatuma <= k.Datum ORDER BY x.OdDatuma DESC),
        p.TurnusID)
LEFT JOIN planiranje.OP_TurnusVrsta v ON v.TurnusID = t.ID
LEFT JOIN planiranje.OP_TurnusPotvrdjenDan pt ON pt.DeSifra = p.DeSifra AND pt.Datum = k.Datum AND pt.Ponisteno IS NULL
GO
IF @@TRANCOUNT = 0 SET NOEXEC ON;
GO
/* ================= Provere i proba (298) ================= */
DECLARE @Commit bit, @greske int, @n int, @m int, @poruka nvarchar(2048), @dez int, @tt int, @pid int;
SELECT @Commit = Potvrdi FROM #Cfg;
SET @greske = 0;
BEGIN TRY
    SELECT @n = COUNT(*) FROM sys.objects WHERE schema_id = SCHEMA_ID(N'planiranje') AND name IN (N'OP_TurnusVrsta', N'OP_TurnusVrstaIstorija',
           N'OP_TurnusPotvrdjenDan', N'OP_TurnusPotvrdjenDanIstorija', N'OP_TurnusPar', N'OP_TurnusParIstorija', N'OP_vTurnusZaposlenogDan');
    PRINT N'Objekata OP_081: ' + CAST(@n AS nvarchar(10)) + N' (očekivano 7).';
    IF @n <> 7 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: nisu napravljeni svi objekti.'; END
    SELECT @n = COUNT(*), @dez = MIN(ID) FROM planiranje.OP_TurnusPraviloDan WHERE Naziv = N'Dežurstvo 24h' AND Tip = 'O' AND Aktivan = 1 AND Smena = 0;
    PRINT N'Pravilo „Dežurstvo 24h“: ' + CAST(@n AS nvarchar(10)) + N' (ID ' + ISNULL(CAST(@dez AS nvarchar(10)), N'-') + N').';
    IF @n <> 1 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: pravilo „Dežurstvo 24h“ nije tačno jedno.'; END

    /* ---------- Stanje posle (postojeće tabele i pogledi) ---------- */
    INSERT #Stanje SELECT N'POSLE', N'OP_TurnusPlanDan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Odsustvo, MaticnaStanicaID, OJStanicaID)) FROM planiranje.OP_TurnusPlanDan;
    INSERT #Stanje SELECT N'POSLE', N'OP_Smena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Vrsta, [Od], [Do], Izvor, PlanDanID)) FROM planiranje.OP_Smena;
    INSERT #Stanje SELECT N'POSLE', N'OP_OsobljePlan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(DeSifra, Aktivan, TurnusID, TurnusPomak, MaticnaStanicaID, OJStanicaID, TurnusGrupa)) FROM planiranje.OP_OsobljePlan;
    INSERT #Stanje SELECT N'POSLE', N'OP_Turnus', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Aktivan, MesecPraviloID, Obrazac)) FROM planiranje.OP_Turnus;
    INSERT #Stanje SELECT N'POSLE', N'OP_TurnusStavka', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, TurnusID, RB, PraviloDanID)) FROM planiranje.OP_TurnusStavka;
    INSERT #Stanje SELECT N'POSLE', N'OP_TurnusPomakPromena', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, OdDatuma, TurnusID, Pomak)) FROM planiranje.OP_TurnusPomakPromena;
    INSERT #Stanje SELECT N'POSLE', N'OP_TurnusPraviloDan (postojeći)', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Naziv, Tip, Pocetak, TrajanjeH, BrojDana, Smena, Aktivan)) FROM planiranje.OP_TurnusPraviloDan WHERE ISNULL(Izmenio, N'') <> N'OP_081';
    INSERT #Stanje SELECT N'POSLE', N'OP_vOsoblje', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_vOsoblje;
    INSERT #Stanje SELECT N'POSLE', N'OP_vOdsustvo', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM planiranje.OP_vOdsustvo;
    INSERT #Stanje SELECT N'POSLE', N'OP_vTurnusPlanDanZakljucan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, ZahtevID, Poruka)) FROM planiranje.OP_vTurnusPlanDanZakljucan;
    SELECT @n = COUNT(*) FROM #Stanje a JOIN #Stanje p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela
    WHERE a.Faza = N'POSLE' AND (ISNULL(a.Redova, -1) <> ISNULL(p.Redova, -1) OR ISNULL(a.Kontrola, -1) <> ISNULL(p.Kontrola, -1));
    SELECT a.Tabela, p.Redova AS Pre, a.Redova AS Posle, p.Kontrola AS KontrolaPre, a.Kontrola AS KontrolaPosle,
           CASE WHEN ISNULL(p.Kontrola, -1) = ISNULL(a.Kontrola, -1) AND ISNULL(p.Redova, -1) = ISNULL(a.Redova, -1) THEN N'isti' ELSE N'RAZLIČIT' END AS Stanje
    FROM #Stanje a LEFT JOIN #Stanje p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela WHERE a.Faza = N'POSLE' ORDER BY a.Tabela;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: postojeći plan ili pogledi nisu isti kao pre (' + CAST(@n AS nvarchar(10)) + N').'; END
    ELSE PRINT N'Postojeći plan, smene, turnusi, izmene turnusa i pogledi (OP_vOsoblje, OP_vOdsustvo, OP_vTurnusPlanDanZakljucan) su isti kao pre.';

    /* ---------- Pogled za postojeće zaposlene ---------- */
    SELECT @n = COUNT(*) FROM planiranje.OP_vTurnusZaposlenogDan WHERE Datum BETWEEN '20261201' AND '20270228' AND (VrstaTurnusa <> 'Redovni' OR UPerioduDezurstva = 1 OR PotvrdjenRadniDan = 1);
    PRINT N'Pogled, dec. 2026 – feb. 2027: redova koji nisu „Redovni“ / dežurstvo / potvrđeni: ' + CAST(@n AS nvarchar(10)) + N' (očekivano 0).';
    IF @n <> 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: pogled za postojeće zaposlene nije „Redovni“.'; END
    SELECT @n = COUNT(*), @m = SUM(CASE WHEN PlanDanID IS NOT NULL THEN 1 ELSE 0 END) FROM planiranje.OP_vTurnusZaposlenogDan WHERE DeSifra = 298 AND Datum >= '20270101' AND Datum < '20270201';
    PRINT N'Pogled 298, januar 2027: ' + CAST(@n AS nvarchar(10)) + N' redova (očekivano 31), sa redom plana ' + CAST(ISNULL(@m, 0) AS nvarchar(10)) + N'.';
    IF @n <> 31 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: pogled nema 31 dan za 298 u januaru 2027.'; END
    SELECT @n = COUNT(*) FROM planiranje.OP_vTurnusZaposlenogDan v JOIN planiranje.OP_TurnusPlanDan pd ON pd.ID = v.PlanDanID
    WHERE v.Datum BETWEEN '20261201' AND '20270228' AND (v.TurnusID <> pd.TurnusID OR v.Tip <> pd.Tip);
    PRINT N'Pogled ↔ plan (dec.–feb.): neslaganja turnusa / tipa: ' + CAST(@n AS nvarchar(10)) + N' (očekivano 0).';
    IF @n <> 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: pogled se ne slaže sa planom.'; END
    SELECT VrstaTurnusa, COUNT(*) AS Dana, COUNT(DISTINCT DeSifra) AS Radnika, SUM(CASE WHEN PlanDanID IS NULL THEN 0 ELSE 1 END) AS SaPlanom
    FROM planiranje.OP_vTurnusZaposlenogDan WHERE Datum BETWEEN '20261201' AND '20270131' GROUP BY VrstaTurnusa ORDER BY VrstaTurnusa;

    /* ---------- Proba u tački čuvanja (samo 298; sve se vraća) ---------- */
    SAVE TRANSACTION ProbaOP081;
    INSERT planiranje.OP_Turnus (Naziv, Pocetak, TrajanjeMin, DanaRada, DanaOdmora, Nocna, Aktivan, Opis, Izmenio, DatumIzmene)
    VALUES (N'[TEST] 017 proba OP_081', '07:00', 720, 1, 1, 0, 0, N'Proba skripte – vraća se.', N'OP_081', GETDATE());
    SET @tt = SCOPE_IDENTITY();
    INSERT planiranje.OP_TurnusVrsta (TurnusID, Vrsta, Izmenio) VALUES (@tt, 'NaPoziv', N'OP_081');
    INSERT planiranje.OP_TurnusPotvrdjenDan (DeSifra, Datum, TurnusID, Izvor, Forma, Potvrdio, PotvrdioDeSifra, Napomena)
    VALUES (298, '20260601', @tt, N'Saobracaj', N'OP_081', N'OP_081', 131, N'[TEST] 017 proba');
    SET @pid = SCOPE_IDENTITY();
    INSERT planiranje.OP_TurnusPotvrdjenDanIstorija (PotvrdjenDanID, DeSifra, Datum, TurnusID, Izvor, Forma, Radnja, Promenio, PromenioDeSifra)
    VALUES (@pid, 298, '20260601', @tt, N'Saobracaj', N'OP_081', 'POTVRDA', N'OP_081', 131);
    -- Pogled: dan bez reda plana, turnus iz potvrde nije turnus radnika – vrsta se čita iz turnusa radnika; potvrda se vidi.
    SELECT @n = COUNT(*) FROM planiranje.OP_vTurnusZaposlenogDan WHERE DeSifra = 298 AND Datum = '20260601' AND PotvrdjenRadniDan = 1 AND PotvrdjenDanID = @pid;
    PRINT N'P1 potvrđen dan 298 01.06.2026 u pogledu: ' + CAST(@n AS nvarchar(10)) + N' (očekivano 1).';
    IF @n <> 1 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA P1.'; END
    -- Ograničenja (XACT_ABORT ON: prekršaj se ne proba u transakciji – proverava se da ograničenje postoji i da je uključeno).
    SELECT @n = COUNT(*) FROM sys.key_constraints WHERE name = N'UQ_OP_TurnusPotvrdjenDan_Aktivan' AND parent_object_id = OBJECT_ID(N'planiranje.OP_TurnusPotvrdjenDan');
    SELECT @m = COUNT(*) FROM sys.check_constraints WHERE is_disabled = 0 AND name IN (N'CK_OP_TurnusPar_Razliciti', N'CK_OP_TurnusPar_Period2', N'CK_OP_TurnusPar_PeriodVrsta',
           N'CK_OP_TurnusVrsta_Polja', N'CK_OP_TurnusVrsta_Odmor2', N'CK_OP_TurnusVrsta_Vrsta', N'CK_OP_TurnusPotvrdjenDan_Izvor', N'CK_OP_TurnusPotvrdjenDan_Ponisteno');
    PRINT N'P2 ograničenja: jedan aktivan potvrđen dan ' + CAST(@n AS nvarchar(10)) + N' (očekivano 1), CHECK par / vrsta / potvrda ' + CAST(@m AS nvarchar(10)) + N' (očekivano 8).';
    IF @n <> 1 OR @m <> 8 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA P2.'; END
    SELECT @n = COUNT(*) FROM planiranje.OP_TurnusPotvrdjenDan WHERE DeSifra = 298 AND Datum = '20260601' AND Ponisteno IS NULL;
    IF @n <> 1 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA P2: aktivnih potvrda istog dana ' + CAST(@n AS nvarchar(10)) + N'.'; END
    UPDATE planiranje.OP_TurnusPotvrdjenDan SET Ponisteno = GETDATE(), Ponistio = N'OP_081', PonistioDeSifra = 131, RazlogPonistenja = N'[TEST] 017 proba' WHERE ID = @pid;
    INSERT planiranje.OP_TurnusPotvrdjenDanIstorija (PotvrdjenDanID, DeSifra, Datum, TurnusID, Izvor, Forma, Radnja, Razlog, Promenio, PromenioDeSifra)
    VALUES (@pid, 298, '20260601', @tt, N'Saobracaj', N'OP_081', 'PONISTENJE', N'[TEST] 017 proba', N'OP_081', 131);
    SELECT @n = COUNT(*) FROM planiranje.OP_vTurnusZaposlenogDan WHERE DeSifra = 298 AND Datum = '20260601' AND PotvrdjenRadniDan = 0;
    SELECT @m = COUNT(*) FROM planiranje.OP_TurnusPotvrdjenDanIstorija WHERE PotvrdjenDanID = @pid;
    PRINT N'P3 poništen dan: pogled ' + CAST(@n AS nvarchar(10)) + N' (očekivano 1), istorija ' + CAST(@m AS nvarchar(10)) + N' (očekivano 2).';
    IF @n <> 1 OR @m <> 2 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA P3.'; END
    -- Ponovna potvrda posle poništenja je dozvoljena (nov aktivan red).
    INSERT planiranje.OP_TurnusPotvrdjenDan (DeSifra, Datum, TurnusID, Izvor, Potvrdio) VALUES (298, '20260601', @tt, N'Saobracaj', N'OP_081');
    PRINT N'P4 ponovna potvrda posle poništenja upisana.';
    -- Dežurstvo sa trajanjem i parametrima + par NASLEDNIK 298 → 131 nije moguć dok 131 nema red u OP_OsobljePlan (FK) – zato par 298 sam sa periodom.
    UPDATE planiranje.OP_TurnusVrsta SET Vrsta = 'Dezurstvo24h', TrajanjeDana = 15, SatiRadaU24h = 12, MinOdmorPosleH = 6, DezurstvoPraviloID = @dez WHERE TurnusID = @tt;
    SELECT @n = COUNT(*) FROM planiranje.OP_vTurnusZaposlenogDan WHERE DeSifra = 298 AND Datum = '20260601' AND VrstaTurnusa IS NOT NULL;
    PRINT N'P5 dežurstvo 15 dana, 12 h / 6 h upisano; pogled 298 01.06.2026 ima vrstu: ' + CAST(@n AS nvarchar(10)) + N' (očekivano 1).';
    IF @n <> 1 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA P5.'; END
    ROLLBACK TRANSACTION ProbaOP081;
    SELECT @n = COUNT(*) FROM planiranje.OP_Turnus WHERE Naziv = N'[TEST] 017 proba OP_081';
    SELECT @m = COUNT(*) FROM planiranje.OP_TurnusPotvrdjenDan;
    PRINT N'Posle probe: probni turnus ' + CAST(@n AS nvarchar(10)) + N' (očekivano 0), potvrđenih dana ' + CAST(@m AS nvarchar(10)) + N'.';
    IF @n <> 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: proba nije vraćena.'; END

    IF @greske > 0
    BEGIN
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        PRINT N'PROVERA PALA (' + CAST(@greske AS nvarchar(10)) + N' grešaka) – ROLLBACK. Ništa nije upisano.';
    END
    ELSE IF @Commit = 1
    BEGIN
        COMMIT TRANSACTION;
        PRINT N'COMMIT – OP_081 upisana.';
    END
    ELSE
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROBA – ROLLBACK (provera prošla). Za upis pokrenuti sa -Potvrdi (red INSERT #Cfg VALUES (1)).';
    END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    SET @poruka = N'OP_081 prekinuta, ROLLBACK: ' + ERROR_MESSAGE();
    RAISERROR(@poruka, 16, 1);
END CATCH
GO
SET NOEXEC OFF;
GO
IF @@TRANCOUNT > 0
BEGIN
    ROLLBACK TRANSACTION;
    PRINT N'GREŠKA: transakcija je ostala otvorena – ROLLBACK.';
END
IF OBJECT_ID(N'planiranje.OP_vTurnusZaposlenogDan', N'V') IS NULL PRINT N'Stanje posle skripte: pogled OP_vTurnusZaposlenogDan NE postoji (proba ili greška – ništa nije upisano).';
ELSE PRINT N'Stanje posle skripte: OP_081 postoji (tabele, pravilo „Dežurstvo 24h“, pogled OP_vTurnusZaposlenogDan).';
GO
