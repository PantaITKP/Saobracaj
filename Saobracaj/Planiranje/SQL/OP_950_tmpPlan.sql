/* =====================================================================
   OP_950_tmpPlan.sql
   Tabele forme „tmpJOBS“ (automatski operativni plan za 24 h iz planiranje.tmpJobs). Idempotentna.
   - Samo nove tabele planiranje.tmpPlan...; ne menja tabele agenta (tmpJobs, tmpTeretnica, tmpNT ...), OP_* ni dbo.
   - Veza na tmpJobs je bez stranog ključa, da agent slobodno radi.
   - tmpPlanParametar: početne vrednosti se upisuju samo kad ključ ne postoji (izmene korisnika ostaju).
   - Prava: uloga planiranje_app ima prava na celoj šemi planiranje; pa ih nove tabele nasleđuju (skripta ih samo ispisuje).
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT).
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_950_tmpPlan.sql [-Potvrdi]
   Poništavanje (ručno, SSMS), ovim redom:
     DROP TABLE planiranje.tmpPlanDogadjaj;
     DROP TABLE planiranje.tmpPlanParametar;
     DROP TABLE planiranje.tmpPlanNazivStanice;
     DROP TABLE planiranje.tmpPlanVremeVoznje;
     DROP TABLE planiranje.tmpPlanProblem;
     DROP TABLE planiranje.tmpPlanIzuzetak;
     DROP TABLE planiranje.tmpPlanOsoblje;
     DROP TABLE planiranje.tmpPlanZadatakJob;
     DROP TABLE planiranje.tmpPlanZadatakLok;
     DROP TABLE planiranje.tmpPlanZadatakTrasa;
     DROP TABLE planiranje.tmpPlanZadatak;
     DROP TABLE planiranje.tmpPlanLokPozicija;
     DROP TABLE planiranje.tmpPlanLokomotiva;
     DROP TABLE planiranje.tmpPlan;
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
GO
IF OBJECT_ID(N'tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
GO
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
GO
BEGIN TRAN;
GO
IF OBJECT_ID(N'planiranje.tmpPlan', N'U') IS NULL
CREATE TABLE planiranje.tmpPlan
(
    ID              int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlan PRIMARY KEY,
    Verzija         int            NOT NULL CONSTRAINT UX_tmpPlan_Verzija UNIQUE,
    PeriodOd        datetime       NOT NULL,
    PeriodDo        datetime       NOT NULL,
    DanaUnazad      int            NOT NULL,
    Status          nvarchar(12)   NOT NULL CONSTRAINT DF_tmpPlan_Status DEFAULT (N'NACRT') CONSTRAINT CK_tmpPlan_Status CHECK (Status IN (N'NACRT', N'POTVRDJEN')),
    ReziKm          decimal(10,1)  NULL,
    VozKm           decimal(10,1)  NULL,
    Poslova         int            NULL,          -- prevoza u spisku
    Isplanirano     int            NULL,
    KasnjenjeH      decimal(10,1)  NULL,
    BrojLokomotiva  int            NULL,
    Nepopunjeno     int            NULL,          -- mesta NEDOSTAJE
    TrajanjeRacunaS decimal(8,1)   NULL,
    Napomena        nvarchar(500)  NULL,
    Kreirao         nvarchar(100)  NOT NULL,
    Kreirano        datetime       NOT NULL CONSTRAINT DF_tmpPlan_Kreirano DEFAULT (GETDATE()),
    Potvrdio        nvarchar(100)  NULL,
    Potvrdjeno      datetime       NULL,
    Izmenio         nvarchar(100)  NULL,
    Izmenjeno       datetime       NULL,
    RowVer          rowversion     NOT NULL
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanLokomotiva', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanLokomotiva
(
    ID              int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanLokomotiva PRIMARY KEY,
    PlanID          int            NOT NULL CONSTRAINT FK_tmpPlanLokomotiva_Plan REFERENCES planiranje.tmpPlan (ID),
    LokomotivaID    int            NOT NULL,
    Broj            nvarchar(20)   NOT NULL,
    StanicaID       int            NULL,          -- početna stanica
    IzvorPozicije   nvarchar(20)   NULL,          -- GPS, RUCNO, TRENUTNA, MATICNA
    VremePozicije   datetime       NULL,
    KmDoStanice     decimal(8,1)   NULL,
    UPlanu          bit            NOT NULL,
    Razlog          nvarchar(300)  NULL,          -- zašto ne ulazi u plan / upozorenje
    Napomena        nvarchar(1000) NULL,          -- korisnik, na kraju pasusa
    CONSTRAINT UX_tmpPlanLokomotiva UNIQUE (PlanID, LokomotivaID)
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanLokPozicija', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanLokPozicija
(
    LokomotivaID    int            NOT NULL CONSTRAINT PK_tmpPlanLokPozicija PRIMARY KEY,
    StanicaID       int            NOT NULL,
    Uneo            nvarchar(100)  NOT NULL,
    Uneto           datetime       NOT NULL CONSTRAINT DF_tmpPlanLokPozicija_Uneto DEFAULT (GETDATE()),
    VaziDo          datetime       NOT NULL
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanZadatak', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanZadatak
(
    ID              int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanZadatak PRIMARY KEY,
    PlanID          int            NOT NULL CONSTRAINT FK_tmpPlanZadatak_Plan REFERENCES planiranje.tmpPlan (ID),
    RB              int            NOT NULL,      -- broj zadatka u planu (veza sa ostalim tabelama plana)
    Vrsta           nvarchar(10)   NOT NULL CONSTRAINT CK_tmpPlanZadatak_Vrsta CHECK (Vrsta IN (N'PREVOZ', N'REZI', N'MANEVRA', N'RASPREMA', N'CEKANJE', N'PAUZA')),
    OdID            int            NOT NULL,
    DoID            int            NOT NULL,
    Polazak         datetime       NOT NULL,
    Dolazak         datetime       NOT NULL,
    PauzaMin        int            NOT NULL CONSTRAINT DF_tmpPlanZadatak_Pauza DEFAULT (0),
    TrajanjeMin     int            NOT NULL,
    Km              decimal(8,1)   NOT NULL,
    KmNajkrace      decimal(8,1)   NULL,
    ViaID           int            NULL,
    MasaT           decimal(10,2)  NULL,
    DozvoljenaMasaT decimal(10,2)  NULL,
    MasaOpis        nvarchar(500)  NULL,
    DuzinaM         decimal(8,1)   NULL,
    Ruta            varchar(max)   NULL,          -- ID veza mreže redom, odvojeni zarezom
    TrajanjeNivo    int            NULL,          -- 1-5, izvor trajanja
    TrajanjeUzoraka int            NULL,
    TrajanjeIzbaceno int           NULL,
    TrajanjeOpis    nvarchar(300)  NULL,
    Krajnji         bit            NOT NULL CONSTRAINT DF_tmpPlanZadatak_Krajnji DEFAULT (0), -- završava u krajnjoj stanici prevoza
    Rucno           bit            NOT NULL CONSTRAINT DF_tmpPlanZadatak_Rucno DEFAULT (0),
    Zakljucan       bit            NOT NULL CONSTRAINT DF_tmpPlanZadatak_Zakljucan DEFAULT (0),
    Predlog         bit            NOT NULL CONSTRAINT DF_tmpPlanZadatak_Predlog DEFAULT (0),
    ManevraOpis     nvarchar(300)  NULL,
    Upozorenje      nvarchar(1000) NULL,
    CONSTRAINT UX_tmpPlanZadatak UNIQUE (PlanID, RB)
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanZadatakTrasa', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanZadatakTrasa
(
    ID              int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanZadatakTrasa PRIMARY KEY,
    PlanID          int            NOT NULL CONSTRAINT FK_tmpPlanZadatakTrasa_Plan REFERENCES planiranje.tmpPlan (ID),
    ZadatakRB       int            NOT NULL,
    RB              int            NOT NULL,
    OdID            int            NOT NULL,
    DoID            int            NOT NULL,
    TrasaID         int            NULL,          -- negativan = red vožnje DispMain; NULL = nedostaje trasa (ad hoc)
    TrasaBroj       nvarchar(50)   NULL,
    Km              decimal(8,1)   NOT NULL,
    ZeljeniPolazak  datetime       NULL
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanZadatakLok', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanZadatakLok
(
    ID              int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanZadatakLok PRIMARY KEY,
    PlanID          int            NOT NULL CONSTRAINT FK_tmpPlanZadatakLok_Plan REFERENCES planiranje.tmpPlan (ID),
    ZadatakRB       int            NOT NULL,
    LokomotivaID    int            NOT NULL,
    Uloga           nvarchar(10)   NOT NULL CONSTRAINT CK_tmpPlanZadatakLok_Uloga CHECK (Uloga IN (N'VUCNA', N'DRUGA', N'PREVOZI_SE'))
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanZadatakJob', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanZadatakJob
(
    ID              int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanZadatakJob PRIMARY KEY,
    PlanID          int            NOT NULL CONSTRAINT FK_tmpPlanZadatakJob_Plan REFERENCES planiranje.tmpPlan (ID),
    ZadatakRB       int            NOT NULL,
    JobID           int            NOT NULL,      -- planiranje.tmpJobs.ID, namerno bez stranog ključa
    Grupa           int            NOT NULL,
    Deo             int            NOT NULL CONSTRAINT DF_tmpPlanZadatakJob_Deo DEFAULT (1),
    Delova          int            NOT NULL CONSTRAINT DF_tmpPlanZadatakJob_Delova DEFAULT (1),
    BrojKola        int            NULL,
    Serija          nvarchar(50)   NULL,
    Tovareno        bit            NULL,
    BrutoT          decimal(10,2)  NULL,
    Otisak          nvarchar(400)  NULL           -- prepis bitnih podataka posla: „posao izmenjen“
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanOsoblje', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanOsoblje
(
    ID              int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanOsoblje PRIMARY KEY,
    PlanID          int            NOT NULL CONSTRAINT FK_tmpPlanOsoblje_Plan REFERENCES planiranje.tmpPlan (ID),
    RB              int            NOT NULL,
    ZadatakRB       int            NOT NULL,      -- prvi zadatak na kome osoba radi
    LokomotivaID    int            NULL,
    Uloga           nvarchar(30)   NOT NULL,
    DeSifra         int            NULL,
    Osoba           nvarchar(150)  NULL,
    OJStanicaID     int            NULL,
    UdaljenostKm    decimal(8,1)   NULL,
    Korak           int            NULL,          -- 1 redovni najbliža OJ, 2 dežurni/na poziv, 3 redovni u krugu, 4 niko
    KrugKm          int            NULL,
    Od              datetime       NOT NULL,
    Do              datetime       NOT NULL,
    SmenaOd         datetime       NULL,
    SmenaDo         datetime       NULL,
    StanicaOdID     int            NOT NULL,
    StanicaDoID     int            NOT NULL,
    MenjaRB         int            NULL,          -- red osobe koju menja (smena posade)
    Izvor           nvarchar(12)   NOT NULL CONSTRAINT CK_tmpPlanOsoblje_Izvor CHECK (Izvor IN (N'TURNUS', N'NA_POZIV', N'DEZURSTVO', N'RUCNO', N'NEDOSTAJE')),
    Razlog          nvarchar(500)  NULL
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanIzuzetak', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanIzuzetak
(
    ID              int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanIzuzetak PRIMARY KEY,
    Vrsta           nvarchar(10)   NOT NULL CONSTRAINT CK_tmpPlanIzuzetak_Vrsta CHECK (Vrsta IN (N'POSAO', N'ZADATAK', N'MANEVRA')),
    JobID           int            NOT NULL,
    Grupa           int            NOT NULL CONSTRAINT DF_tmpPlanIzuzetak_Grupa DEFAULT (0), -- 0 = ceo posao
    Aktivan         bit            NOT NULL CONSTRAINT DF_tmpPlanIzuzetak_Aktivan DEFAULT (1),
    Uneo            nvarchar(100)  NOT NULL,
    Uneto           datetime       NOT NULL CONSTRAINT DF_tmpPlanIzuzetak_Uneto DEFAULT (GETDATE()),
    CONSTRAINT UX_tmpPlanIzuzetak UNIQUE (Vrsta, JobID, Grupa)
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanProblem', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanProblem
(
    ID              int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanProblem PRIMARY KEY,
    PlanID          int            NOT NULL CONSTRAINT FK_tmpPlanProblem_Plan REFERENCES planiranje.tmpPlan (ID),
    Vrsta           nvarchar(30)   NOT NULL,      -- NEISPLANIRAN, PODACI, KRSENJE, OSOBLJE, UPOZORENJE
    Razlog          nvarchar(60)   NULL,
    JobID           int            NULL,
    Grupa           int            NULL,
    ZadatakRB       int            NULL,
    LokomotivaID    int            NULL,
    Opis            nvarchar(1000) NOT NULL
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanVremeVoznje', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanVremeVoznje
(
    ID              int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanVremeVoznje PRIMARY KEY,
    Vrsta           nvarchar(6)    NOT NULL CONSTRAINT CK_tmpPlanVremeVoznje_Vrsta CHECK (Vrsta IN (N'TRASA', N'PAR', N'PRUGA')),
    TrasaBroj       nvarchar(50)   NOT NULL CONSTRAINT DF_tmpPlanVremeVoznje_Trasa DEFAULT (N''),
    OdID            int            NOT NULL CONSTRAINT DF_tmpPlanVremeVoznje_Od DEFAULT (0),
    DoID            int            NOT NULL CONSTRAINT DF_tmpPlanVremeVoznje_Do DEFAULT (0),
    PrugaID         int            NOT NULL CONSTRAINT DF_tmpPlanVremeVoznje_Pruga DEFAULT (0),
    Rezi            bit            NOT NULL,
    Vrednost        decimal(10,2)  NOT NULL,      -- minuta, a za PRUGA km/h
    Nivo            int            NOT NULL,      -- 1 trasa i par, 2 par, 4 pruga
    Koriscenih      int            NOT NULL,
    Izbacenih       int            NOT NULL,
    Osvezeno        datetime       NOT NULL,
    CONSTRAINT UX_tmpPlanVremeVoznje UNIQUE (Vrsta, TrasaBroj, OdID, DoID, PrugaID, Rezi)
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanNazivStanice', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanNazivStanice
(
    StanicaID       int            NOT NULL CONSTRAINT PK_tmpPlanNazivStanice PRIMARY KEY,
    Naziv           nvarchar(150)  NOT NULL,
    Genitiv         nvarchar(150)  NOT NULL,
    Rucno           bit            NOT NULL CONSTRAINT DF_tmpPlanNazivStanice_Rucno DEFAULT (0),
    Izmenio         nvarchar(100)  NULL,
    Izmenjeno       datetime       NULL
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanParametar', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanParametar
(
    Kljuc           nvarchar(50)   NOT NULL CONSTRAINT PK_tmpPlanParametar PRIMARY KEY,
    Vrednost        decimal(12,3)  NOT NULL,
    Jedinica        nvarchar(20)   NULL,
    Opis            nvarchar(300)  NOT NULL,
    Izvor           nvarchar(20)   NOT NULL,      -- KORISNIK, PROMPT, CLAUDE
    Izmenio         nvarchar(100)  NULL,
    Izmenjeno       datetime       NULL
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanDogadjaj', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanDogadjaj
(
    ID              int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanDogadjaj PRIMARY KEY,
    PlanID          int            NULL,
    Vreme           datetime       NOT NULL CONSTRAINT DF_tmpPlanDogadjaj_Vreme DEFAULT (GETDATE()),
    Korisnik        nvarchar(100)  NOT NULL,
    Vrsta           nvarchar(30)   NOT NULL,
    Opis            nvarchar(1000) NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_tmpPlanZadatakTrasa_Plan')
    CREATE INDEX IX_tmpPlanZadatakTrasa_Plan ON planiranje.tmpPlanZadatakTrasa (PlanID, ZadatakRB, RB);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_tmpPlanZadatakLok_Plan')
    CREATE INDEX IX_tmpPlanZadatakLok_Plan ON planiranje.tmpPlanZadatakLok (PlanID, ZadatakRB);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_tmpPlanZadatakJob_Plan')
    CREATE INDEX IX_tmpPlanZadatakJob_Plan ON planiranje.tmpPlanZadatakJob (PlanID, ZadatakRB);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_tmpPlanOsoblje_Plan')
    CREATE INDEX IX_tmpPlanOsoblje_Plan ON planiranje.tmpPlanOsoblje (PlanID, RB);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_tmpPlanProblem_Plan')
    CREATE INDEX IX_tmpPlanProblem_Plan ON planiranje.tmpPlanProblem (PlanID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_tmpPlanDogadjaj_Plan')
    CREATE INDEX IX_tmpPlanDogadjaj_Plan ON planiranje.tmpPlanDogadjaj (PlanID, Vreme);
GO
-- Početni parametri (postojeći se ne menjaju)
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'PERIOD_DANA') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'PERIOD_DANA', 15, N'dana', N'Period poslova unazad', N'KORISNIK');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'HORIZONT_H') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'HORIZONT_H', 24, N'h', N'Dužina plana od trenutka generisanja', N'KORISNIK');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'PAUZA_MIN') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'PAUZA_MIN', 30, N'min', N'Pauza posle prevoza kola u krajnju stanicu', N'KORISNIK');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'KRUG_1_KM') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'KRUG_1_KM', 20, N'km', N'Osoblje: prvi krug pretrage OJ', N'KORISNIK');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'KRUG_2_KM') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'KRUG_2_KM', 50, N'km', N'Osoblje: drugi krug pretrage OJ', N'KORISNIK');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'KRUG_3_KM') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'KRUG_3_KM', 100, N'km', N'Osoblje: treći krug pretrage OJ', N'KORISNIK');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'BROJ_PREVOZA') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'BROJ_PREVOZA', 10, N'', N'Trajanje: broj poslednjih ispravnih prevoza', N'KORISNIK');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'RACUN_MAX_S') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'RACUN_MAX_S', 60, N's', N'Granica računa', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'MAX_REZI_KM_PO_POSLU') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'MAX_REZI_KM_PO_POSLU', 250, N'km', N'Najduža reži vožnja do posla', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'BRZINA_TABLICE_BEZ_VMAX_KMH') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'BRZINA_TABLICE_BEZ_VMAX_KMH', 30, N'km/h', N'Brzina za tablicu opterećenja na deonici bez Vmax-a', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'GPS_STANICA_KM') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'GPS_STANICA_KM', 2, N'km', N'Dalje od ovoga lokomotiva nije u stanici', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'FAKTOR_DVE_LOK') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'FAKTOR_DVE_LOK', 0.9, N'', N'Zbir dozvoljenih masa dve lokomotive množi se ovim', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'ZADRZAVANJE_H') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'ZADRZAVANJE_H', 24, N'h', N'Zadržavanje u Stanici2 kad ETD nije upisan', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'EKSTREM_PCT') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'EKSTREM_PCT', 40, N'%', N'Trajanje: odstupanje od medijane koje se izbacuje', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'MIN_PREVOZA') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'MIN_PREVOZA', 3, N'', N'Trajanje: najmanje prevoza posle izbacivanja ekstrema', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'BRZINA_VOZ_KMH') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'BRZINA_VOZ_KMH', 40, N'km/h', N'Brzina voza kad nema istorije', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'BRZINA_REZI_KMH') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'BRZINA_REZI_KMH', 50, N'km/h', N'Brzina reži vožnje kad nema istorije', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'RUCNA_POZICIJA_H') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'RUCNA_POZICIJA_H', 24, N'h', N'Koliko važi ručno uneta stanica lokomotive', N'KORISNIK');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'MAX_CEKANJE_H') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'MAX_CEKANJE_H', 6, N'h', N'Najduže čekanje lokomotive na kola pre drugog posla', N'CLAUDE');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'USPON_BEZ_PODATKA_PROMIL') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'USPON_BEZ_PODATKA_PROMIL', 5, N'‰', N'Uspon na deonici bez podatka kad ga nema ni ostatak pruge', N'CLAUDE');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'MIN_DEO_PUTA_KM') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'MIN_DEO_PUTA_KM', 30, N'km', N'Najkraći deo puta do promene lokomotive', N'CLAUDE');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'MANEVRA_MIN') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'MANEVRA_MIN', 120, N'min', N'Trajanje predložene postavke ili izvlačenja', N'CLAUDE');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'MANEVRA_KRUG_KM') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'MANEVRA_KRUG_KM', 30, N'km', N'Lokomotiva za manevru: najviše km od stanice', N'CLAUDE');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'RASPREMA_OD_H') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'RASPREMA_OD_H', 4, N'h', N'Razmak između zadataka od koga se lokomotiva rasprema', N'CLAUDE');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'BRZINA_PUTA_OSOBLJA_KMH') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'BRZINA_PUTA_OSOBLJA_KMH', 50, N'km/h', N'Put osoblja od OJ do lokomotive', N'CLAUDE');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'MAX_RAD_POZIV_H') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'MAX_RAD_POZIV_H', 12, N'h', N'Najduži rad dežurnog i radnika na poziv', N'CLAUDE');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'TEZINA_REZI') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'TEZINA_REZI', 1, N'/km', N'Cilj: reži kilometar', N'CLAUDE');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'TEZINA_KASNJENJE') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'TEZINA_KASNJENJE', 3, N'/h', N'Cilj: sat kašnjenja prema ETA/ETD', N'CLAUDE');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'TEZINA_STAJANJE') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'TEZINA_STAJANJE', 0.2, N'/h/dan', N'Cilj: sat do polaska, za svaki dan koji posao već stoji (najviše 15)', N'CLAUDE');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'TEZINA_NEPREVEZEN') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'TEZINA_NEPREVEZEN', 1000, N'', N'Cilj: neisplaniran prevoz', N'CLAUDE');
-- 300 je bilo manje od najduže reži vožnje (250 km) sa kaznom za mašinovođu, pa je lokomotiva ostajala bez posla koji može da odveze.
UPDATE planiranje.tmpPlanParametar SET Vrednost = 1000 WHERE Kljuc = N'TEZINA_NEPREVEZEN' AND Vrednost = 300 AND Izvor = N'CLAUDE';
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'TEZINA_BEZ_MASINOVODJE') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'TEZINA_BEZ_MASINOVODJE', 120, N'', N'Cilj: zadatak bez mašinovođe', N'CLAUDE');
GO
-- Prava: uloga aplikacije ih ima na nivou šeme (samo provera)
SELECT permission_name AS PravoNaSemi FROM sys.database_permissions WHERE class = 3 AND major_id = SCHEMA_ID(N'planiranje') AND grantee_principal_id = DATABASE_PRINCIPAL_ID(N'planiranje_app') AND state = 'G';
GO
SELECT o.name AS Tabela, (SELECT COUNT(*) FROM sys.columns c WHERE c.object_id = o.object_id) AS Kolona FROM sys.objects o
WHERE o.schema_id = SCHEMA_ID(N'planiranje') AND o.type = 'U' AND o.name LIKE N'tmpPlan%' ORDER BY o.name;
GO
DECLARE @n int, @p int, @ok bit;
SELECT @n = COUNT(*) FROM sys.objects WHERE schema_id = SCHEMA_ID(N'planiranje') AND type = 'U' AND name LIKE N'tmpPlan%';
SELECT @p = COUNT(*) FROM planiranje.tmpPlanParametar;
SET @ok = CASE WHEN @n >= 14 AND @p >= 31 AND @@TRANCOUNT = 1 THEN 1 ELSE 0 END;
PRINT N'Tabela tmpPlan: ' + CAST(@n AS nvarchar(10)) + N', parametara: ' + CAST(@p AS nvarchar(10));
IF @ok = 1 AND (SELECT Potvrdi FROM #Cfg) = 1
BEGIN COMMIT; PRINT N'COMMIT'; END
ELSE
BEGIN IF @@TRANCOUNT > 0 ROLLBACK; PRINT CASE WHEN @ok = 1 THEN N'PROBA - ROLLBACK (provera prošla)' ELSE N'PROVERA NIJE PROŠLA - ROLLBACK' END; END
GO
