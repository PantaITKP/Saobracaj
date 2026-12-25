/* =====================================================================
   OP_951_tmpPlan_v2.sql
   Dorada v2 forme „tmpJOBS“. Idempotentna. Samo dodavanje: ranija verzija aplikacije radi i posle nje.
   - planiranje.tmpPlanVremeVoznje2: proseci iz istorije po novim pravilima (bez stajanja upisanih kao vožnja) i koeficijenti
     istorija / računato (Vrsta KOEF; PrugaID 0 = cela mreža). Stara tmpPlanVremeVoznje ostaje ranijoj verziji.
   - novi ključevi u tmpPlanParametar (samo kad ne postoje; izmene korisnika ostaju). Postojeći ključevi se ne menjaju.
   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT).
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_951_tmpPlan_v2.sql [-Potvrdi]
   Poništavanje (ručno, SSMS): DROP TABLE planiranje.tmpPlanVremeVoznje2; i brisanje ključeva navedenih ispod.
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
IF OBJECT_ID(N'planiranje.tmpPlanVremeVoznje2', N'U') IS NULL
CREATE TABLE planiranje.tmpPlanVremeVoznje2
(
    ID              int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpPlanVremeVoznje2 PRIMARY KEY,
    Vrsta           nvarchar(6)    NOT NULL CONSTRAINT CK_tmpPlanVremeVoznje2_Vrsta CHECK (Vrsta IN (N'TRASA', N'PAR', N'PRUGA', N'KOEF')),
    TrasaBroj       nvarchar(50)   NOT NULL CONSTRAINT DF_tmpPlanVremeVoznje2_Trasa DEFAULT (N''),
    OdID            int            NOT NULL CONSTRAINT DF_tmpPlanVremeVoznje2_Od DEFAULT (0),
    DoID            int            NOT NULL CONSTRAINT DF_tmpPlanVremeVoznje2_Do DEFAULT (0),
    PrugaID         int            NOT NULL CONSTRAINT DF_tmpPlanVremeVoznje2_Pruga DEFAULT (0),
    Rezi            bit            NOT NULL,
    Vrednost        decimal(10,2)  NOT NULL,      -- minuta, za PRUGA km/h, za KOEF odnos istorija / računato
    Nivo            int            NOT NULL,      -- 1 trasa i par, 2 par, 4 pruga i koeficijent
    Koriscenih      int            NOT NULL,
    Izbacenih       int            NOT NULL,
    Osvezeno        datetime       NOT NULL,
    CONSTRAINT UX_tmpPlanVremeVoznje2 UNIQUE (Vrsta, TrasaBroj, OdID, DoID, PrugaID, Rezi)
);
GO
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'PRODUZENJE_SMENE_MAX_MIN') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'PRODUZENJE_SMENE_MAX_MIN', 60, N'min', N'Posada završava započetu vožnju ako stiže manje od ovoga posle kraja smene', N'KORISNIK');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'SMENA_CEKANJE_MAX_MIN') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'SMENA_CEKANJE_MAX_MIN', 120, N'min', N'Najduže čekanje lokomotive na novu smenu', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'PRIMOPREDAJA_MIN') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'PRIMOPREDAJA_MIN', 10, N'min', N'Stajanje voza za smenu posade', N'CLAUDE');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'PRIPREMA_NA_POCETKU_MIN') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'PRIPREMA_NA_POCETKU_MIN', 60, N'min', N'Voz sa kolima ne polazi pre početka plana + ovo (pregled i manevra)', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'VMAX_TERETNOG_VOZA_KMH') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'VMAX_TERETNOG_VOZA_KMH', 100, N'km/h', N'Najveća brzina teretnog voza', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'MIN_BRZINA_UPOZORENJE_KMH') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'MIN_BRZINA_UPOZORENJE_KMH', 25, N'km/h', N'Upozorenje kad voz na nekoj deonici ide sporije', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'DODATAK_POLAZAK_STAJANJE_MIN') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'DODATAK_POLAZAK_STAJANJE_MIN', 5, N'min', N'Računato vreme: dodatak za polazak i zaustavljanje, po vožnji', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'MAX_ODNOS_VOZ') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'MAX_ODNOS_VOZ', 3, N'', N'Istorija voza od 50 km i više ne važi preko ovoliko puta računatog vremena', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'MAX_ODNOS_REZI') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'MAX_ODNOS_REZI', 2.5, N'', N'Istorija reži vožnje od 50 km i više ne važi preko ovoliko puta računatog vremena', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'SPREMNOST_BEZ_ETD_MIN') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'SPREMNOST_BEZ_ETD_MIN', 90, N'min', N'Kola bez ETD-a dovezena u ovom planu: spremna posle dolaska', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'OBILAZAK_UMESTO_REZI_KM') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'OBILAZAK_UMESTO_REZI_KM', 30, N'km', N'Koliko duži put sme voz umesto reži vožnje', N'PROMPT');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'TEZINA_SAT_BEZ_MASINOVODJE') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'TEZINA_SAT_BEZ_MASINOVODJE', 30, N'/h', N'Cilj: sat vožnje bez mašinovođe', N'CLAUDE');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'TEZINA_PRELAZ_SMENE') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'TEZINA_PRELAZ_SMENE', 20, N'', N'Cilj: vožnja koja prelazi kraj smene redovnih', N'CLAUDE');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpPlanParametar WHERE Kljuc = N'TEZINA_SAT_VOZNJE') INSERT planiranje.tmpPlanParametar (Kljuc, Vrednost, Jedinica, Opis, Izvor) VALUES (N'TEZINA_SAT_VOZNJE', 1, N'/h', N'Cilj: sat vožnje voza (uz jednak reži bira se brža lokomotiva)', N'CLAUDE');
GO
DECLARE @n int, @p int, @ok bit;
SELECT @n = COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID(N'planiranje.tmpPlanVremeVoznje2', N'U');
SELECT @p = COUNT(*) FROM planiranje.tmpPlanParametar WHERE Kljuc IN (N'PRODUZENJE_SMENE_MAX_MIN', N'SMENA_CEKANJE_MAX_MIN', N'PRIMOPREDAJA_MIN', N'PRIPREMA_NA_POCETKU_MIN', N'VMAX_TERETNOG_VOZA_KMH', N'MIN_BRZINA_UPOZORENJE_KMH', N'DODATAK_POLAZAK_STAJANJE_MIN', N'MAX_ODNOS_VOZ', N'MAX_ODNOS_REZI', N'SPREMNOST_BEZ_ETD_MIN', N'OBILAZAK_UMESTO_REZI_KM', N'TEZINA_SAT_BEZ_MASINOVODJE', N'TEZINA_PRELAZ_SMENE', N'TEZINA_SAT_VOZNJE');
SET @ok = CASE WHEN @n = 12 AND @p = 14 AND @@TRANCOUNT = 1 THEN 1 ELSE 0 END;
PRINT N'Kolona u tmpPlanVremeVoznje2: ' + CAST(@n AS nvarchar(10)) + N', novih parametara: ' + CAST(@p AS nvarchar(10));
IF @ok = 1 AND (SELECT Potvrdi FROM #Cfg) = 1
BEGIN COMMIT; PRINT N'COMMIT'; END
ELSE
BEGIN IF @@TRANCOUNT > 0 ROLLBACK; PRINT CASE WHEN @ok = 1 THEN N'PROBA - ROLLBACK (provera prošla)' ELSE N'PROVERA NIJE PROŠLA - ROLLBACK' END; END
GO
