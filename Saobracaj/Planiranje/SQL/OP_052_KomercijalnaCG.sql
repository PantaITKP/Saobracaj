/* =====================================================================
   OP_052_KomercijalnaCG.sql
   Komercijalne (tarifne) dužine za Crnu Goru, za komercijalni km u Lead-u (Ponude).

   Izvor: daljinar ST 34, strana 35, pruga 14 „Beograd ranžirna – Resnik – Požega – Priboj –
   Podgorica – Bar km 528“ sa ogrankom a) Podgorica – Nikšić km 70 i b) Podgorica – Tuzi gr. km 31
   (snimak korisnika 04.12.2026).

   Tarifna tačka granice je Vrbnica gr. (granica DIUM 671 „Prijepolje teretna granica“):
   po ST 34 je na km 326 od Beograda ranžirne, jer je
     Prijepolje teretna 294 + DIUM 32 = 326  i  Valjevo 94 + DIUM 232 = 326
   (ST 34: Vrbnica 324, granica 2 km dalje, kao i po mreži 2,245 km).
   Tarifni km od Vrbnica gr. = km iz ST 34 − 326:
     CG1: Bijelo Polje 15, Kruševo 24, Mojkovac 45, Trebaljevo 58, Kolašin 70, Trebešica 92,
          Podgorica 145, Golubovci 158, Virpazar 179, Sutomore 192, Bar 202.
     CG2 (od Nikšića): Nikšić 0, Ostrog 22, Danilovgrad 43, Spuž 54, Podgorica 70.
     CG3 (od Podgorice): Tuzi 17, Tuzi gr. 31.
   Mesta kojih nema u ST 34 (stajališta, ukrsnice) su IZVEDENA: srazmerno stacionaži iz Izjave
   o mreži ŽICG između dve susedne stanice iz ST 34 (dve decimale). Zbir po deonicama između
   dve stanice iz ST 34 je zato tačno tarifni km iz ST 34.

   Šta radi (samo CG, Srbija se ne menja):
   - OP_PrugaMesto.StacionazaKomKM: tarifni km mesta od početka pruge CG1/CG2/CG3 (51 mesto);
   - OP_MrezaVeza.KmKomercijalno = razlika tarifnih km susednih mesta, KmKomIzvor = 'ST34_CG'
     (48 deonica CG; te kolone su do sada svuda prazne);
   - provere: broj redova, zbir po pruzi (202 / 70 / 31), kontrolne relacije, Srbija nepromenjena
     (kontrolni zbir svih ostalih veza i mesta). Svako odstupanje = ROLLBACK.
   Može da se pokrene više puta (upisuje iste vrednosti).

   Program: PonudeRepo.KomRastojanja učitava KmKomercijalno veza 'ST34_CG', a PonudeKm.SaDelomBezDium
   deo rute u CG računa po tarifnim km umesto po mrežnim (izvor STP34). Bez ove skripte ostaje mrežni km.

   - #Cfg: 0 = proba (ROLLBACK), 1 = upis (COMMIT samo ako sve provere prođu).
     Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_052_KomercijalnaCG.sql [-Potvrdi]  ili SSMS.
   Baza: SQL Server 2008 R2, nivo kompatibilnosti 80.
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET NOEXEC OFF;
GO
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
CREATE TABLE #Krit (Provera nvarchar(300) COLLATE DATABASE_DEFAULT NOT NULL, Broj decimal(18,3) NULL);
CREATE TABLE #Gotovo (Korak int NOT NULL);
CREATE TABLE #Pre (VezaChk int NULL, VezaBroj int NULL, MestoChk int NULL, MestoBroj int NULL);
GO
/* ---------- Preduslovi ---------- */
DECLARE @g nvarchar(400);
IF @@TRANCOUNT > 0
    SET @g = N'u ovoj konekciji je otvorena transakcija – uradite ROLLBACK ili otvorite novi prozor.';
ELSE IF COL_LENGTH('planiranje.OP_MrezaVeza', 'KmKomercijalno') IS NULL OR COL_LENGTH('planiranje.OP_MrezaVeza', 'KmKomIzvor') IS NULL
     OR COL_LENGTH('planiranje.OP_PrugaMesto', 'StacionazaKomKM') IS NULL
    SET @g = N'nema kolona KmKomercijalno / KmKomIzvor / StacionazaKomKM (OP_036).';
ELSE IF (SELECT COUNT(*) FROM planiranje.OP_Pruga WHERE Sifra IN (N'CG1', N'CG2', N'CG3')) <> 3
    SET @g = N'nema tačno tri pruge CG1, CG2, CG3 (prvo OP_049).';
IF @g IS NOT NULL
BEGIN
    RAISERROR(N'OP_052: %s', 16, 1, @g);
    SET NOEXEC ON;
END
GO
/* ---------- Tarifni km mesta (ST 34; IZVEDENO = srazmerno stacionaži) ---------- */
CREATE TABLE #T (
    Pruga nvarchar(6) COLLATE DATABASE_DEFAULT NOT NULL,
    RegKljuc nvarchar(80) COLLATE DATABASE_DEFAULT NOT NULL,
    Km decimal(10,2) NOT NULL,
    Izvor varchar(10) COLLATE DATABASE_DEFAULT NOT NULL,
    PRIMARY KEY (Pruga, RegKljuc));
INSERT #T (Pruga, RegKljuc, Km, Izvor) VALUES
(N'CG1', N'CG:VRBNICA GR',       0, 'ST34'),
(N'CG1', N'CG:BIJELO POLJE',      15, 'ST34'),
(N'CG1', N'CG:LJESNICA',   18.61, 'IZVEDENO'),
(N'CG1', N'CG:KRUSEVO',      24, 'ST34'),
(N'CG1', N'CG:RAVNA RIJEKA',   29.03, 'IZVEDENO'),
(N'CG1', N'CG:SLIJEPAC MOST',   31.65, 'IZVEDENO'),
(N'CG1', N'CG:MIJATOVO KOLO',   35.54, 'IZVEDENO'),
(N'CG1', N'CG:ZARI',   39.18, 'IZVEDENO'),
(N'CG1', N'CG:MOJKOVAC',      45, 'ST34'),
(N'CG1', N'CG:STITARICKA RIJEKA',   49.09, 'IZVEDENO'),
(N'CG1', N'CG:TREBALJEVO',      58, 'ST34'),
(N'CG1', N'CG:OBLUTAK',   62.64, 'IZVEDENO'),
(N'CG1', N'CG:KOLASIN',      70, 'ST34'),
(N'CG1', N'CG:PADEZ',   73.87, 'IZVEDENO'),
(N'CG1', N'CG:MATESEVO',   77.88, 'IZVEDENO'),
(N'CG1', N'CG:KOS',   83.12, 'IZVEDENO'),
(N'CG1', N'CG:SELISTE',   86.20, 'IZVEDENO'),
(N'CG1', N'CG:TREBESICA',      92, 'ST34'),
(N'CG1', N'CG:KRUSEVACKI POTOK',   98.51, 'IZVEDENO'),
(N'CG1', N'CG:LUTOVO',  104.36, 'IZVEDENO'),
(N'CG1', N'CG:PELEV BRIJEG',  109.28, 'IZVEDENO'),
(N'CG1', N'CG:BRATONOZICI',  115.23, 'IZVEDENO'),
(N'CG1', N'CG:PODKRS',  120.34, 'IZVEDENO'),
(N'CG1', N'CG:BIOCE',  127.19, 'IZVEDENO'),
(N'CG1', N'CG:ZLATICA',  139.64, 'IZVEDENO'),
(N'CG1', N'CG:PODGORICA',     145, 'ST34'),
(N'CG1', N'CG:AERODROM',  154.66, 'IZVEDENO'),
(N'CG1', N'CG:GOLUBOVCI',     158, 'ST34'),
(N'CG1', N'CG:MORACA',  161.79, 'IZVEDENO'),
(N'CG1', N'CG:ZETA',  167.85, 'IZVEDENO'),
(N'CG1', N'CG:VRANJINA',  171.53, 'IZVEDENO'),
(N'CG1', N'CG:VIRPAZAR',     179, 'ST34'),
(N'CG1', N'CG:CRMNICA',  182.70, 'IZVEDENO'),
(N'CG1', N'CG:SUTOMORE',     192, 'ST34'),
(N'CG1', N'CG:SUSANJ',  198.80, 'IZVEDENO'),
(N'CG1', N'CG:BAR',     202, 'ST34'),
(N'CG2', N'CG:NIKSIC',       0, 'ST34'),
(N'CG2', N'CG:STUBICA',   11.27, 'IZVEDENO'),
(N'CG2', N'CG:DABOVICI',   18.29, 'IZVEDENO'),
(N'CG2', N'CG:OSTROG',      22, 'ST34'),
(N'CG2', N'CG:SOBAJICI',   26.57, 'IZVEDENO'),
(N'CG2', N'CG:SUMANOVICA BARE',   29.39, 'IZVEDENO'),
(N'CG2', N'CG:SLAP',   32.19, 'IZVEDENO'),
(N'CG2', N'CG:DANILOVGRAD',      43, 'ST34'),
(N'CG2', N'CG:LJUTOTUK',   47.55, 'IZVEDENO'),
(N'CG2', N'CG:SPUZ',      54, 'ST34'),
(N'CG2', N'CG:PRICELJE',   58.01, 'IZVEDENO'),
(N'CG2', N'CG:PODGORICA',      70, 'ST34'),
(N'CG3', N'CG:PODGORICA',       0, 'ST34'),
(N'CG3', N'CG:TUZI',      17, 'ST34'),
(N'CG3', N'CG:TUZI GR',      31, 'ST34');

-- Mesta CG i njihov tarifni km
CREATE TABLE #M (PrugaID int NOT NULL, Sifra nvarchar(6) COLLATE DATABASE_DEFAULT NOT NULL, RB int NOT NULL, MestoID int NOT NULL, StanicaID int NULL,
                 Naziv nvarchar(150) COLLATE DATABASE_DEFAULT NULL, Km decimal(10,2) NULL, Izvor varchar(10) COLLATE DATABASE_DEFAULT NULL, PRIMARY KEY (PrugaID, RB));
INSERT #M (PrugaID, Sifra, RB, MestoID, StanicaID, Naziv, Km, Izvor)
SELECT p.ID, p.Sifra, m.RB, m.ID, m.StanicaID, m.Naziv, t.Km, t.Izvor
FROM planiranje.OP_Pruga p
JOIN planiranje.OP_PrugaMesto m ON m.PrugaID = p.ID
LEFT JOIN #T t ON t.Pruga = p.Sifra AND t.RegKljuc = m.RegKljuc
WHERE p.Sifra IN (N'CG1', N'CG2', N'CG3');
-- Deonice: susedna mesta na pruzi -> veza mreže (bilo kog smera)
CREATE TABLE #D (VezaID int NULL, Sifra nvarchar(6) COLLATE DATABASE_DEFAULT NOT NULL, RB int NOT NULL, Od nvarchar(150) COLLATE DATABASE_DEFAULT NULL,
                 Do_ nvarchar(150) COLLATE DATABASE_DEFAULT NULL, KmTarifa decimal(8,2) NULL, KmMreza decimal(9,3) NULL);
INSERT #D (VezaID, Sifra, RB, Od, Do_, KmTarifa, KmMreza)
SELECT v.ID, a.Sifra, a.RB, a.Naziv, b.Naziv, ABS(b.Km - a.Km), v.DuzinaKm
FROM #M a JOIN #M b ON b.PrugaID = a.PrugaID AND b.RB = a.RB + 1
LEFT JOIN planiranje.OP_MrezaVeza v ON (v.StanicaAID = a.StanicaID AND v.StanicaBID = b.StanicaID) OR (v.StanicaAID = b.StanicaID AND v.StanicaBID = a.StanicaID);
SELECT N'Podaci' AS Korak, (SELECT COUNT(*) FROM #T) AS TarifaMesta, (SELECT COUNT(*) FROM #M) AS MestaCG,
       (SELECT COUNT(*) FROM #M WHERE Km IS NULL) AS MestaBezTarife, (SELECT COUNT(*) FROM #D) AS Deonica,
       (SELECT COUNT(*) FROM #D WHERE VezaID IS NULL) AS DeonicaBezVeze, (SELECT COUNT(DISTINCT VezaID) FROM #D) AS RazlicitihVeza;

-- Stanje ostatka mreže pre (sve veze i mesta van CG)
INSERT #Pre (VezaChk, VezaBroj, MestoChk, MestoBroj)
SELECT (SELECT CHECKSUM_AGG(BINARY_CHECKSUM(ID, KmKomercijalno, KmKomIzvor, DuzinaKm)) FROM planiranje.OP_MrezaVeza WHERE ID NOT IN (SELECT VezaID FROM #D WHERE VezaID IS NOT NULL)),
       (SELECT COUNT(*) FROM planiranje.OP_MrezaVeza WHERE ID NOT IN (SELECT VezaID FROM #D WHERE VezaID IS NOT NULL)),
       (SELECT CHECKSUM_AGG(BINARY_CHECKSUM(ID, StacionazaKomKM, StacionazaKM)) FROM planiranje.OP_PrugaMesto WHERE ID NOT IN (SELECT MestoID FROM #M)),
       (SELECT COUNT(*) FROM planiranje.OP_PrugaMesto WHERE ID NOT IN (SELECT MestoID FROM #M));
GO
BEGIN TRAN;
GO
/* ---------- Upis ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_052: transakcija nije otvorena – ostatak se ne izvršava.', 16, 1); SET NOEXEC ON; END
GO
UPDATE m SET StacionazaKomKM = x.Km
FROM planiranje.OP_PrugaMesto m JOIN #M x ON x.MestoID = m.ID
WHERE x.Km IS NOT NULL;
PRINT N'OP_PrugaMesto.StacionazaKomKM: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' mesta CG.';
UPDATE v SET KmKomercijalno = d.KmTarifa, KmKomIzvor = N'ST34_CG'
FROM planiranje.OP_MrezaVeza v JOIN #D d ON d.VezaID = v.ID
WHERE d.KmTarifa IS NOT NULL;
PRINT N'OP_MrezaVeza.KmKomercijalno: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' deonica CG.';
GO
/* ---------- Provere ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_052: transakcija nije otvorena – ostatak se ne izvršava.', 16, 1); SET NOEXEC ON; END
GO
DECLARE @n int, @chk int;
SELECT @n = COUNT(*) FROM #M;
IF @n <> 51 INSERT #Krit VALUES (N'broj mesta CG nije 51', @n);
SELECT @n = COUNT(*) FROM #M WHERE Km IS NULL;
IF @n > 0 INSERT #Krit VALUES (N'mesta CG bez tarifnog km (RegKljuc ne odgovara)', @n);
SELECT @n = COUNT(*) FROM #D WHERE VezaID IS NULL;
IF @n > 0 INSERT #Krit VALUES (N'deonice CG bez veze u OP_MrezaVeza', @n);
SELECT @n = COUNT(*) FROM #D;
IF @n <> 48 INSERT #Krit VALUES (N'broj deonica CG nije 48', @n);
IF (SELECT COUNT(DISTINCT VezaID) FROM #D) <> 48 INSERT #Krit VALUES (N'ista veza na dve deonice CG', NULL);
SELECT @n = COUNT(*) FROM planiranje.OP_MrezaVeza WHERE KmKomIzvor = N'ST34_CG';
IF @n <> 48 INSERT #Krit VALUES (N'broj veza sa KmKomIzvor = ST34_CG nije 48', @n);
-- tarifni km ne sme biti manji od mrežnog ni veći od 2 x mrežni (brdska pruga)
INSERT #Krit (Provera, Broj)
SELECT N'deonica ' + d.Sifra + N' ' + d.Od + N' – ' + d.Do_ + N': tarifni km van 1,0–2,0 x mrežni (' + CAST(d.KmMreza AS nvarchar(20)) + N')', d.KmTarifa
FROM #D d WHERE d.KmTarifa < d.KmMreza OR d.KmTarifa > 2 * d.KmMreza;
-- zbir po pruzi = dužina pruge po ST 34
INSERT #Krit (Provera, Broj)
SELECT N'zbir tarifnih km pruge ' + x.Sifra + N' nije ' + CAST(x.Ocekivano AS nvarchar(10)), x.Km
FROM (SELECT d.Sifra, SUM(v.KmKomercijalno) AS Km, CASE d.Sifra WHEN N'CG1' THEN 202 WHEN N'CG2' THEN 70 ELSE 31 END AS Ocekivano
      FROM #D d JOIN planiranje.OP_MrezaVeza v ON v.ID = d.VezaID GROUP BY d.Sifra) x
WHERE x.Km <> x.Ocekivano;
-- ostatak mreže nepromenjen
SELECT @n = COUNT(*), @chk = CHECKSUM_AGG(BINARY_CHECKSUM(ID, KmKomercijalno, KmKomIzvor, DuzinaKm)) FROM planiranje.OP_MrezaVeza WHERE ID NOT IN (SELECT VezaID FROM #D WHERE VezaID IS NOT NULL);
IF @n <> (SELECT VezaBroj FROM #Pre) OR ISNULL(@chk, 0) <> ISNULL((SELECT VezaChk FROM #Pre), 0) INSERT #Krit VALUES (N'promenjene veze van CG', @n);
SELECT @n = COUNT(*), @chk = CHECKSUM_AGG(BINARY_CHECKSUM(ID, StacionazaKomKM, StacionazaKM)) FROM planiranje.OP_PrugaMesto WHERE ID NOT IN (SELECT MestoID FROM #M);
IF @n <> (SELECT MestoBroj FROM #Pre) OR ISNULL(@chk, 0) <> ISNULL((SELECT MestoChk FROM #Pre), 0) INSERT #Krit VALUES (N'promenjena mesta van CG', @n);

SELECT N'Deonice CG' AS Provera, d.Sifra, d.RB, d.Od, d.Do_, d.KmMreza, v.KmKomercijalno AS KmTarifa,
       CAST(v.KmKomercijalno / NULLIF(d.KmMreza, 0) AS decimal(6,2)) AS Odnos, v.KmKomIzvor
FROM #D d LEFT JOIN planiranje.OP_MrezaVeza v ON v.ID = d.VezaID ORDER BY d.Sifra, d.RB;
SELECT N'Mesta CG' AS Provera, Sifra, RB, Naziv, Km AS TarifniKm, CAST(ROUND(Km, 0) AS int) AS Zaokruzeno, Izvor FROM #M ORDER BY Sifra, RB;
-- kontrolne relacije (zbir tarifnih km duž pruge)
SELECT N'Kontrola' AS Provera, x.Relacija, x.Km, x.PoST34
FROM (
    SELECT N'Vrbnica gr. – Bar' AS Relacija, (SELECT SUM(KmTarifa) FROM #D WHERE Sifra = N'CG1') AS Km, 202 AS PoST34
    UNION ALL SELECT N'Bijelo Polje – Podgorica', (SELECT SUM(KmTarifa) FROM #D WHERE Sifra = N'CG1' AND RB BETWEEN 2 AND 25), 130
    UNION ALL SELECT N'Podgorica – Bar', (SELECT SUM(KmTarifa) FROM #D WHERE Sifra = N'CG1' AND RB BETWEEN 26 AND 35), 57
    UNION ALL SELECT N'Nikšić – Podgorica', (SELECT SUM(KmTarifa) FROM #D WHERE Sifra = N'CG2'), 70
    UNION ALL SELECT N'Nikšić – Bar (preko Podgorice)', (SELECT SUM(KmTarifa) FROM #D WHERE Sifra = N'CG2') + (SELECT SUM(KmTarifa) FROM #D WHERE Sifra = N'CG1' AND RB BETWEEN 26 AND 35), 127
    UNION ALL SELECT N'Podgorica – Tuzi gr.', (SELECT SUM(KmTarifa) FROM #D WHERE Sifra = N'CG3'), 31) x;
INSERT #Krit (Provera, Broj)
SELECT N'kontrolna relacija ' + x.Relacija + N' nije ' + CAST(x.PoST34 AS nvarchar(10)), x.Km
FROM (
    SELECT N'Bijelo Polje – Podgorica' AS Relacija, (SELECT SUM(KmTarifa) FROM #D WHERE Sifra = N'CG1' AND RB BETWEEN 2 AND 25) AS Km, 130 AS PoST34
    UNION ALL SELECT N'Podgorica – Bar', (SELECT SUM(KmTarifa) FROM #D WHERE Sifra = N'CG1' AND RB BETWEEN 26 AND 35), 57) x
WHERE ISNULL(x.Km, -1) <> x.PoST34;

SELECT N'KRITIČNO' AS Provera, Provera AS Opis, Broj FROM #Krit;
INSERT #Gotovo VALUES (1);
GO
/* ---------- COMMIT / ROLLBACK ---------- */
IF @@TRANCOUNT = 0 BEGIN RAISERROR(N'OP_052: transakcija nije otvorena – ostatak se ne izvršava.', 16, 1); SET NOEXEC ON; END
GO
DECLARE @k int;
SELECT @k = COUNT(*) FROM #Krit;
IF NOT EXISTS (SELECT 1 FROM #Gotovo) BEGIN INSERT #Krit VALUES (N'provere nisu izvršene do kraja', 1); SET @k = @k + 1; END
IF @k = 0 AND (SELECT Potvrdi FROM #Cfg) = 1
BEGIN
    COMMIT;
    PRINT N'OP_052: COMMIT (provere prošle).';
END
ELSE
BEGIN
    ROLLBACK;
    IF @k > 0 PRINT N'OP_052: ODSTUPANJA (' + CAST(@k AS nvarchar(10)) + N') – ROLLBACK (spisak iznad).';
    ELSE PRINT N'OP_052: PROBA – ROLLBACK (provere prošle).';
END
GO
SET NOEXEC OFF;
GO
