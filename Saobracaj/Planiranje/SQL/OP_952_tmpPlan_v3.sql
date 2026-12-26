/* =====================================================================
   OP_952_tmpPlan_v3.sql
   Dorada v3 forme „tmpJOBS“. Idempotentna. Samo dodavanje: ranija verzija aplikacije radi i posle nje.
   - planiranje.tmpPlanLokIskljucena: lokomotive koje je korisnik isključio iz plana, dok ih neko ne vrati.
   - planiranje.tmpPlanSpoj: spojne deonice koje mašinovođa vozi bez položenog znanja (uz plan).
   - tmpPlan: CekaMasinovodju, Smenjivanja; tmpPlanZadatak: ZatvorMin, ZatvorOpis (sve NULL).
   - novi ključevi u tmpPlanParametar (samo kad ne postoje) i PAUZA_MIN = 180 (izričit zahtev korisnika).
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT).
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_952_tmpPlan_v3.sql [-Potvrdi]
   Poništavanje (ručno, SSMS): DROP TABLE obe nove tabele, DROP COLUMN četiri nove kolone, brisanje novih ključeva, PAUZA_MIN = 30.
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
IF OBJECT_ID(N'planiranje.tmpPlanLokIskljucena', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanLokIskljucena
(
    LokomotivaID    int            NOT NULL CONSTRAINT PK_tmpPlanLokIskljucena PRIMARY KEY,
    Razlog          nvarchar(200)  NULL,
    Iskljucio       nvarchar(100)  NOT NULL,
    Iskljuceno      datetime       NOT NULL CONSTRAINT DF_tmpPlanLokIskljucena_Iskljuceno DEFAULT (GETDATE())
);
GO
IF OBJECT_ID(N'planiranje.tmpPlanSpoj', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanSpoj
(
    ID              int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanSpoj PRIMARY KEY,
    PlanID          int            NOT NULL CONSTRAINT FK_tmpPlanSpoj_Plan REFERENCES planiranje.tmpPlan (ID),
    ZadatakRB       int            NOT NULL,
    LokomotivaID    int            NULL,
    DeSifra         int            NOT NULL,
    Osoba           nvarchar(150)  NULL,
    PrugaID         int            NULL,
    OdID            int            NOT NULL,
    DoID            int            NOT NULL,
    Km              decimal(8,1)   NOT NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_tmpPlanSpoj_Plan' AND object_id = OBJECT_ID(N'planiranje.tmpPlanSpoj')) CREATE INDEX IX_tmpPlanSpoj_Plan ON planiranje.tmpPlanSpoj (PlanID);
GO
IF COL_LENGTH(N'planiranje.tmpPlan', N'CekaMasinovodju') IS NULL ALTER TABLE planiranje.tmpPlan ADD CekaMasinovodju int NULL;
IF COL_LENGTH(N'planiranje.tmpPlan', N'Smenjivanja') IS NULL ALTER TABLE planiranje.tmpPlan ADD Smenjivanja int NULL;
IF COL_LENGTH(N'planiranje.tmpPlanZadatak', N'ZatvorMin') IS NULL ALTER TABLE planiranje.tmpPlanZadatak ADD ZatvorMin int NULL;
IF COL_LENGTH(N'planiranje.tmpPlanZadatak', N'ZatvorOpis') IS NULL ALTER TABLE planiranje.tmpPlanZadatak ADD ZatvorOpis nvarchar(500) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'DESNI_KOLOSEK_RAST_STACIONAZE') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'DESNI_KOLOSEK_RAST_STACIONAZE', 1, N'', N'1 = desni kolosek je za vožnju u smeru rasta stacionaže, a levi za suprotan smer; 0 = obrnuto', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'ZATVOR_KOLOSEKA_DODATAK_MIN') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'ZATVOR_KOLOSEKA_DODATAK_MIN', 15, N'min', N'Zatvoren kolosek suprotnog pravca: dodatak vremenu vožnje, jednom po telegramu', N'KORISNIK');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'SPOJ_BEZ_ZNANJA_KM') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'SPOJ_BEZ_ZNANJA_KM', 25, N'km', N'Najduži spoj dve poznate pruge koji mašinovođa vozi bez položenog znanja', N'KORISNIK');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'STAJANJE_KOLA_BEZ_ETD_MIN') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'STAJANJE_KOLA_BEZ_ETD_MIN', 180, N'min', N'Kola bez ETD-a dovezena u ovom planu: spremna posle dolaska, ukupno (zamenjuje SPREMNOST_BEZ_ETD_MIN)', N'KORISNIK');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'TEZINA_DIZEL_POD_MREZOM_KM') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'TEZINA_DIZEL_POD_MREZOM_KM', 0.5, N'/km', N'Cilj: kilometar dizel lokomotive pod kontaktnom mrežom', N'CLAUDE');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'TEZINA_SMENJIVANJE') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'TEZINA_SMENJIVANJE', 5, N'', N'Cilj: svaka smena mašinovođe na lokomotivi', N'CLAUDE');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'MIN_VOZNJA_PRELAZ_H') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'MIN_VOZNJA_PRELAZ_H', 2, N'h', N'Prelazak na drugu lokomotivu u istoj smeni samo kad na njoj ima bar ovoliko vožnje', N'PROMPT');
UPDATE planiranje.tmpPlanParametar SET Vrednost = 180, Izvor = N'KORISNIK' WHERE Kljuc = N'PAUZA_MIN' AND Vrednost <> 180;
GO
DECLARE @t int, @k int, @p int, @pauza decimal(18,4), @ok bit;
SELECT @t = COUNT(*) FROM sys.tables WHERE object_id IN (OBJECT_ID(N'planiranje.tmpPlanLokIskljucena'), OBJECT_ID(N'planiranje.tmpPlanSpoj'));
SELECT @k = COUNT(*) FROM sys.columns WHERE (object_id = OBJECT_ID(N'planiranje.tmpPlan') AND name IN (N'CekaMasinovodju', N'Smenjivanja')) OR (object_id = OBJECT_ID(N'planiranje.tmpPlanZadatak') AND name IN (N'ZatvorMin', N'ZatvorOpis'));
SELECT @p = COUNT(*) FROM planiranje.tmpPlanParametar WHERE Kljuc IN (N'DESNI_KOLOSEK_RAST_STACIONAZE', N'ZATVOR_KOLOSEKA_DODATAK_MIN', N'SPOJ_BEZ_ZNANJA_KM', N'STAJANJE_KOLA_BEZ_ETD_MIN', N'TEZINA_DIZEL_POD_MREZOM_KM', N'TEZINA_SMENJIVANJE', N'MIN_VOZNJA_PRELAZ_H');
SELECT @pauza = Vrednost FROM planiranje.tmpPlanParametar WHERE Kljuc = N'PAUZA_MIN';
SET @ok = CASE WHEN @t = 2 AND @k = 4 AND @p = 7 AND @pauza = 180 AND @@TRANCOUNT = 1 THEN 1 ELSE 0 END;
PRINT N'Novih tabela: ' + CAST(@t AS nvarchar(10)) + N', novih kolona: ' + CAST(@k AS nvarchar(10)) + N', novih parametara: ' + CAST(@p AS nvarchar(10)) + N', PAUZA_MIN: ' + CAST(@pauza AS nvarchar(20));
IF @ok = 1 AND (SELECT Potvrdi FROM #Cfg) = 1
BEGIN COMMIT; PRINT N'COMMIT'; END
ELSE
BEGIN IF @@TRANCOUNT > 0 ROLLBACK; PRINT CASE WHEN @ok = 1 THEN N'PROBA - ROLLBACK (provera prošla)' ELSE N'PROVERA NIJE PROŠLA - ROLLBACK' END; END
GO
