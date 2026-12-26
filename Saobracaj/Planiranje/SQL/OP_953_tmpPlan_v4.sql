/* =====================================================================
   OP_953_tmpPlan_v4.sql
   Dorada v4 forme „tmpJOBS“: kretanje osoblja i automobili. Idempotentna. Samo dodavanje: ranija verzija aplikacije radi i posle nje.
   - planiranje.tmpPlanPutAuto: matrica puteva stanica-stanica (km, minuti pri ograničenju, od toga gradski deo). Puni je Alati\PutAuto\Upisi-Puteve.ps1.
     tmpPlanPutStanica: mesta stanica na putu od kojih je matrica računata (koordinate u registru su za deo stanica procena).
     Podaci: © OpenStreetMap contributors, ODbL 1.0.
   - tmpPlanAutoIskljucen, tmpPlanAutoPozicija: automobili koje je korisnik isključio, odnosno ručno upisano mesto.
   - tmpPlanAutomobil, tmpPlanVoznja, tmpPlanVoznjaStanica, tmpPlanVoznjaPutnik, tmpPlanPutovanje: prevoz osoblja uz plan.
   - nove kolone mera u tmpPlan, tmpPlanOsoblje.ZastoPoziv (sve NULL) i novi ključevi u tmpPlanParametar.
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT).
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_953_tmpPlan_v4.sql [-Potvrdi]
   Poništavanje (ručno, SSMS): DROP TABLE devet novih tabela, DROP COLUMN šest novih kolona, brisanje novih ključeva.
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
IF OBJECT_ID(N'planiranje.tmpPlanPutAuto', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanPutAuto
(
    OdID int NOT NULL,
    DoID int NOT NULL,
    Km decimal(7,1) NOT NULL,
    Min decimal(7,1) NOT NULL,
    MinGrad decimal(7,1) NOT NULL CONSTRAINT DF_tmpPlanPutAuto_MinGrad DEFAULT (0),
    CONSTRAINT PK_tmpPlanPutAuto PRIMARY KEY (OdID, DoID)
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanPutStanica', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanPutStanica
(
    StanicaID int NOT NULL CONSTRAINT PK_tmpPlanPutStanica PRIMARY KEY,
    Lat float NOT NULL,
    Lon float NOT NULL
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanAutoIskljucen', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanAutoIskljucen
(
    VoziloID int NOT NULL CONSTRAINT PK_tmpPlanAutoIskljucen PRIMARY KEY,
    Razlog nvarchar(200) NULL,
    Iskljucio nvarchar(100) NOT NULL,
    Iskljuceno datetime NOT NULL CONSTRAINT DF_tmpPlanAutoIskljucen_Iskljuceno DEFAULT (GETDATE())
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanAutoPozicija', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanAutoPozicija
(
    VoziloID int NOT NULL CONSTRAINT PK_tmpPlanAutoPozicija PRIMARY KEY,
    StanicaID int NOT NULL,
    SlobodanOd datetime NOT NULL,
    Uneo nvarchar(100) NOT NULL,
    Uneto datetime NOT NULL CONSTRAINT DF_tmpPlanAutoPozicija_Uneto DEFAULT (GETDATE()),
    VaziDo datetime NOT NULL
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanAutomobil', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanAutomobil
(
    ID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanAutomobil PRIMARY KEY,
    PlanID int NOT NULL CONSTRAINT FK_tmpPlanAutomobil_Plan REFERENCES planiranje.tmpPlan (ID),
    VoziloID int NOT NULL,
    Oznaka nvarchar(60) NOT NULL,
    Model nvarchar(100) NULL,
    StanicaID int NULL,
    IzvorPozicije nvarchar(10) NULL,
    VremePozicije datetime NULL,
    KmDoStanice decimal(8,1) NULL,
    Lat float NULL,
    Lon float NULL,
    Brzina decimal(6,1) NULL,
    SlobodanOd datetime NULL,
    UPlanu bit NOT NULL,
    Razlog nvarchar(300) NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_tmpPlanAutomobil_Plan' AND object_id = OBJECT_ID(N'planiranje.tmpPlanAutomobil')) CREATE INDEX IX_tmpPlanAutomobil_Plan ON planiranje.tmpPlanAutomobil (PlanID);
GO
IF OBJECT_ID(N'planiranje.tmpPlanVoznja', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanVoznja
(
    ID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanVoznja PRIMARY KEY,
    PlanID int NOT NULL CONSTRAINT FK_tmpPlanVoznja_Plan REFERENCES planiranje.tmpPlan (ID),
    RB int NOT NULL,
    VoziloID int NULL,
    VlasnikID int NULL,
    Oznaka nvarchar(60) NOT NULL,
    Polazak datetime NOT NULL,
    Dolazak datetime NOT NULL,
    Km decimal(8,1) NOT NULL,
    Procena bit NOT NULL,
    Zakljucana bit NOT NULL,
    Rucno bit NOT NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_tmpPlanVoznja_Plan' AND object_id = OBJECT_ID(N'planiranje.tmpPlanVoznja')) CREATE INDEX IX_tmpPlanVoznja_Plan ON planiranje.tmpPlanVoznja (PlanID);
GO
IF OBJECT_ID(N'planiranje.tmpPlanVoznjaStanica', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanVoznjaStanica
(
    ID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanVoznjaStanica PRIMARY KEY,
    PlanID int NOT NULL CONSTRAINT FK_tmpPlanVoznjaStanica_Plan REFERENCES planiranje.tmpPlan (ID),
    VoznjaRB int NOT NULL,
    RB int NOT NULL,
    StanicaID int NOT NULL,
    Dolazak datetime NOT NULL,
    Polazak datetime NOT NULL,
    VozacID int NULL,
    Km decimal(8,1) NOT NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_tmpPlanVoznjaStanica_Plan' AND object_id = OBJECT_ID(N'planiranje.tmpPlanVoznjaStanica')) CREATE INDEX IX_tmpPlanVoznjaStanica_Plan ON planiranje.tmpPlanVoznjaStanica (PlanID);
GO
IF OBJECT_ID(N'planiranje.tmpPlanVoznjaPutnik', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanVoznjaPutnik
(
    ID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanVoznjaPutnik PRIMARY KEY,
    PlanID int NOT NULL CONSTRAINT FK_tmpPlanVoznjaPutnik_Plan REFERENCES planiranje.tmpPlan (ID),
    VoznjaRB int NOT NULL,
    DeSifra int NOT NULL,
    Osoba nvarchar(150) NULL,
    OdRB int NOT NULL,
    DoRB int NOT NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_tmpPlanVoznjaPutnik_Plan' AND object_id = OBJECT_ID(N'planiranje.tmpPlanVoznjaPutnik')) CREATE INDEX IX_tmpPlanVoznjaPutnik_Plan ON planiranje.tmpPlanVoznjaPutnik (PlanID);
GO
IF OBJECT_ID(N'planiranje.tmpPlanPutovanje', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanPutovanje
(
    ID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanPutovanje PRIMARY KEY,
    PlanID int NOT NULL CONSTRAINT FK_tmpPlanPutovanje_Plan REFERENCES planiranje.tmpPlan (ID),
    RB int NOT NULL,
    DeSifra int NOT NULL,
    Osoba nvarchar(150) NULL,
    Uloga nvarchar(30) NULL,
    Svrha nvarchar(12) NOT NULL,
    Nacin nvarchar(12) NOT NULL,
    OdID int NOT NULL,
    DoID int NOT NULL,
    Polazak datetime NOT NULL,
    Dolazak datetime NOT NULL,
    Rok datetime NULL,
    VoznjaRB int NULL,
    ZadatakRB int NULL,
    LokomotivaID int NULL,
    Napomena nvarchar(300) NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_tmpPlanPutovanje_Plan' AND object_id = OBJECT_ID(N'planiranje.tmpPlanPutovanje')) CREATE INDEX IX_tmpPlanPutovanje_Plan ON planiranje.tmpPlanPutovanje (PlanID);
GO
IF COL_LENGTH(N'planiranje.tmpPlan', N'NaPozivKadMoze') IS NULL ALTER TABLE planiranje.tmpPlan ADD NaPozivKadMoze int NULL;
IF COL_LENGTH(N'planiranje.tmpPlan', N'BezPovratka') IS NULL ALTER TABLE planiranje.tmpPlan ADD BezPovratka int NULL;
IF COL_LENGTH(N'planiranje.tmpPlan', N'Automobila') IS NULL ALTER TABLE planiranje.tmpPlan ADD Automobila int NULL;
IF COL_LENGTH(N'planiranje.tmpPlan', N'AutoKm') IS NULL ALTER TABLE planiranje.tmpPlan ADD AutoKm decimal(10,1) NULL;
IF COL_LENGTH(N'planiranje.tmpPlan', N'SvojAuto') IS NULL ALTER TABLE planiranje.tmpPlan ADD SvojAuto int NULL;
IF COL_LENGTH(N'planiranje.tmpPlanOsoblje', N'ZastoPoziv') IS NULL ALTER TABLE planiranje.tmpPlanOsoblje ADD ZastoPoziv nvarchar(1000) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'CEKANJE_REDOVNOG_H') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'CEKANJE_REDOVNOG_H', 2, N'h', N'Koliko lokomotiva čeka redovnog iz turnusa pre nego što se zove osoblje na poziv ili dežurni', N'KORISNIK');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'AUTO_MESTA') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'AUTO_MESTA', 5, N'', N'Najviše ljudi u automobilu, zajedno sa vozačem', N'KORISNIK');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'AUTO_FAKTOR_BRZINE') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'AUTO_FAKTOR_BRZINE', 0.85, N'', N'Prosečna brzina automobila u odnosu na ograničenje na putu', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'AUTO_GUZVA_PCT') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'AUTO_GUZVA_PCT', 10, N'%', N'Dodatak vremenu vožnje automobilom, uvek', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'AUTO_GUZVA_SPIC_PCT') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'AUTO_GUZVA_SPIC_PCT', 30, N'%', N'Dodatak za deo puta kroz Beograd, Novi Sad i Niš radnim danom 07-09 i 15-18 h', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'AUTO_SKRETANJE_MAX_MIN') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'AUTO_SKRETANJE_MAX_MIN', 30, N'min', N'Najduže skretanje automobila da usput pokupi ili ostavi kolegu', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'AUTO_STANICA_KM') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'AUTO_STANICA_KM', 5, N'km', N'Automobil dalje od najbliže stanice ne koristi se dok se mesto ne upiše', N'CLAUDE');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'AUTO_GPS_MAX_H') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'AUTO_GPS_MAX_H', 24, N'h', N'Automobil sa starijom GPS pozicijom ne koristi se dok korisnik ne potvrdi mesto', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'POVRATAK_CEKANJE_MIN') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'POVRATAK_CEKANJE_MIN', 60, N'min', N'Koliko posada najviše čeka naš voz kojim se vraća kao putnik', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'LOK_PUTNIKA_MAX') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'LOK_PUTNIKA_MAX', 2, N'', N'Najviše putnika u kabini lokomotive', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'SMENA_NAJRANIJE_MIN') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'SMENA_NAJRANIJE_MIN', 120, N'min', N'Koliko najranije pre kraja turnusa redovni može da preda lokomotivu', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'SMENA_CEKA_POSADU_MIN') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'SMENA_CEKA_POSADU_MIN', 60, N'min', N'Koliko voz najviše čeka novu posadu u stanici smene', N'PROMPT');
GO
DECLARE @t int, @k int, @p int, @ok bit;
SELECT @t = COUNT(*) FROM sys.tables WHERE object_id IN (OBJECT_ID(N'planiranje.tmpPlanPutAuto'), OBJECT_ID(N'planiranje.tmpPlanPutStanica'), OBJECT_ID(N'planiranje.tmpPlanAutoIskljucen'), OBJECT_ID(N'planiranje.tmpPlanAutoPozicija'), OBJECT_ID(N'planiranje.tmpPlanAutomobil'), OBJECT_ID(N'planiranje.tmpPlanVoznja'), OBJECT_ID(N'planiranje.tmpPlanVoznjaStanica'), OBJECT_ID(N'planiranje.tmpPlanVoznjaPutnik'), OBJECT_ID(N'planiranje.tmpPlanPutovanje'));
SELECT @k = COUNT(*) FROM sys.columns WHERE (object_id = OBJECT_ID(N'planiranje.tmpPlan') AND name = N'NaPozivKadMoze') OR (object_id = OBJECT_ID(N'planiranje.tmpPlan') AND name = N'BezPovratka') OR (object_id = OBJECT_ID(N'planiranje.tmpPlan') AND name = N'Automobila') OR (object_id = OBJECT_ID(N'planiranje.tmpPlan') AND name = N'AutoKm') OR (object_id = OBJECT_ID(N'planiranje.tmpPlan') AND name = N'SvojAuto') OR (object_id = OBJECT_ID(N'planiranje.tmpPlanOsoblje') AND name = N'ZastoPoziv');
SELECT @p = COUNT(*) FROM planiranje.tmpPlanParametar WHERE Kljuc IN (N'CEKANJE_REDOVNOG_H', N'AUTO_MESTA', N'AUTO_FAKTOR_BRZINE', N'AUTO_GUZVA_PCT', N'AUTO_GUZVA_SPIC_PCT', N'AUTO_SKRETANJE_MAX_MIN', N'AUTO_STANICA_KM', N'AUTO_GPS_MAX_H', N'POVRATAK_CEKANJE_MIN', N'LOK_PUTNIKA_MAX', N'SMENA_NAJRANIJE_MIN', N'SMENA_CEKA_POSADU_MIN');
SET @ok = CASE WHEN @t = 9 AND @k = 6 AND @p = 12 AND @@TRANCOUNT = 1 THEN 1 ELSE 0 END;
PRINT N'Novih tabela: ' + CAST(@t AS nvarchar(10)) + N', novih kolona: ' + CAST(@k AS nvarchar(10)) + N', novih parametara: ' + CAST(@p AS nvarchar(10));
IF @ok = 1 AND (SELECT Potvrdi FROM #Cfg) = 1
BEGIN COMMIT; PRINT N'COMMIT'; END
ELSE
BEGIN IF @@TRANCOUNT > 0 ROLLBACK; PRINT CASE WHEN @ok = 1 THEN N'PROBA - ROLLBACK (provera prošla)' ELSE N'PROVERA NIJE PROŠLA - ROLLBACK' END; END
GO
