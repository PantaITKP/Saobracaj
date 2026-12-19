/* =====================================================================
   OP_080_Odluke_u_procedurama_i_zakljucavanje.sql
   Mobile 015: jedna logika odluke o zahtevima (Saobracaj, telefon, web) i zaključavanje odobrenih dana u planu turnusa.

   Pravi (tabele se NE menjaju, samo nova tabela i novi objekti):
   1. planiranje.OP_TurnusPlanDanZakljucan – zaključani dani plana (jedan aktivan red po radniku i danu: UNIQUE (DeSifra, Datum, Otkljucano),
      Otkljucano IS NULL = aktivno). Red pravi samo odobrenje zahteva, a otključava samo naknadno odbijanje (procedure ispod).
   2. planiranje.OP_vTurnusPlanDanZakljucan – aktivni zaključani dani sa imenom nadređenog i porukom (čitaju telefon, web i Saobracaj).
   3. planiranje.OP_fZahtevOdsustvoDana – oznaka odsustva za dan plana (isto pravilo kao TurnusPlan.Blokira u Saobracaju).
   4. planiranje.OP_ZahtevUskladiSmenu – smena dana u OP_Smena prema redu plana (isto kao TurnusPlanRepo.UskladiSmenu / UpisiSmenuIzPlana).
   5. planiranje.OP_ZahtevPrimeniOdsustvo – oznaka odsustva za dane perioda (red plana, istorija, smena), kao preračun pri odluci u Saobracaju.
   6. planiranje.OP_OdluciZahtevOdsustva – odluka o zahtevu za slobodan dan / godišnji (dbo.EvidencijaZahteva).
   7. planiranje.OP_OdluciZahtevTurnusa – odluka o zahtevu za izmenu smene (planiranje.Mobile_TurnusZahtev).
   Obe procedure rade sve u jednoj transakciji i vraćaju jedan red: Uspeh, Poruka, NotifikacijaID, DanaPromenjeno (ugovor Mobile/UGOVOR_odluke.md).

   Pre izmene: definicije objekata sa istim nazivom (ako postoje – ponovno pokretanje) idu u planiranje.bkp_OP080_Objekti, a redovi plana
   dana koji se zaključavaju (test zahtevi 298) u planiranje.bkp_OP080_PlanDan.

   Zaključavanje postojećih odobrenih test zahteva (samo 298; za ostale zaposlene se ništa ne zaključava unazad):
   odsustvo 6382 (12.–14.01.2027), 6386 (30.01.2027), 6387 (28.01.2027); izmena smene #2 (27.01.2027) i #14 (31.12.2026).

   Provere (sve moraju da prođu, inače ROLLBACK):
   - objekti postoje i kompajlirani su;
   - proba u tački čuvanja (SAVE TRANSACTION, vraća se posle svake probe; samo 298, odluka 131): probni zahtevi se prave u tački čuvanja
     (dbo.EvidencijaZahteva, planiranje.Mobile_TurnusZahtev) i nestaju sa njom:
       P1 odobrenje odsustva (slobodan dan) → Uspeh 1, red „Zahtev #N“, dan plana SD, zaključan, obaveštenje „[TEST] …“;
       P2 odluka korisnika koji nije nadređeni (298 o svom zahtevu) → Uspeh 0, „Niste nadređeni ovom zaposlenom.“;
       P3 naknadno odbijanje → red obrisan, dan bez odsustva, otključan, obaveštenje;
       P4 odobrenje izmene smene → dan promenjen (uloga R), zaključan;
       P5 odobrenje odsustva na dan zaključan izmenom smene → Uspeh 0, „Dan je zaključan: …“;
       P6 naknadno odbijanje izmene smene → dan vraćen kao pre odobrenja, otključan;
     posle svih proba stanje 298 (plan, odsustva, smene, zahtevi, obaveštenja) mora biti isto kao pre (kontrolni zbir).
   - zaključano tačno 5 + 1 + 1 + 1 + 1 = 7 dana test zahteva (6382: 3, 6386: 1, 6387: 1, #2: 1, #14: 1).

   Pravila: SQL Server 2008 R2, nivo kompatibilnosti 80 (bez TRY_CONVERT, IIF, THROW, CONCAT, OFFSET, APPLY, CTE).
   dbo se samo čita, osim dbo.UpdateEvidencijaZahteva / dbo.InsertNotifikacije u procedurama (isto kao Saobracaj) i probe u tački čuvanja.
   Bez DROP TABLE i bez brisanja podataka van procedura. Može da se pokrene više puta.
   Pokretanje: Pokreni-OpSql.ps1 -Fajl OP_080_Odluke_u_procedurama_i_zakljucavanje.sql [-Potvrdi]  (0 = proba / ROLLBACK, 1 = COMMIT).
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
DECLARE @Commit bit, @n int;
SELECT @Commit = Potvrdi FROM #Cfg;
PRINT N'=== OP_080 | ' + CONVERT(nvarchar(19), GETDATE(), 120) + N' | baza ' + DB_NAME() + N' | ' + CASE WHEN @Commit = 1 THEN N'COMMIT (1)' ELSE N'PROBA (0)' END + N' ===';

IF OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_TurnusPlanDanIstorija', N'U') IS NULL
   OR COL_LENGTH(N'planiranje.OP_TurnusPlanDanIstorija', N'Forma') IS NULL OR OBJECT_ID(N'planiranje.OP_Odsustvo', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.OP_vOdsustvoPlan', N'V') IS NULL OR OBJECT_ID(N'planiranje.Mobile_TurnusZahtev', N'U') IS NULL
   OR OBJECT_ID(N'planiranje.Mobile_ZahtevOdsustvaObavestenje', N'U') IS NULL OR OBJECT_ID(N'dbo.UpdateEvidencijaZahteva', N'P') IS NULL
   OR OBJECT_ID(N'dbo.InsertNotifikacije', N'P') IS NULL OR OBJECT_ID(N'dbo.ZdravPreg', N'U') IS NULL
   OR OBJECT_DEFINITION(OBJECT_ID(N'planiranje.OP_vOdsustvoPlan')) NOT LIKE N'%spt_values%'
BEGIN
    RAISERROR(N'OP_080: nedostaju tabele plana, Mobile_* tabele, dbo procedure ili OP_079. Ništa nije menjano.', 16, 1);
    SET NOEXEC ON;
END
GO
BEGIN TRANSACTION;
PRINT N'Transakcija otvorena.';
/* ---------- Rezervna kopija ---------- */
IF OBJECT_ID(N'planiranje.bkp_OP080_Objekti', N'U') IS NULL
    CREATE TABLE planiranje.bkp_OP080_Objekti (ID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_bkp_OP080_Objekti PRIMARY KEY,
        Objekat sysname NOT NULL, Definicija nvarchar(max) NULL, Sacuvano datetime NOT NULL CONSTRAINT DF_bkp_OP080_Objekti_Sacuvano DEFAULT (GETDATE()),
        Korisnik nvarchar(128) NOT NULL CONSTRAINT DF_bkp_OP080_Objekti_Korisnik DEFAULT (SUSER_SNAME()));
INSERT planiranje.bkp_OP080_Objekti (Objekat, Definicija)
SELECT N'planiranje.' + o.name, OBJECT_DEFINITION(o.object_id) FROM sys.objects o
WHERE o.schema_id = SCHEMA_ID(N'planiranje') AND o.name IN (N'OP_vTurnusPlanDanZakljucan', N'OP_fZahtevOdsustvoDana', N'OP_ZahtevUskladiSmenu',
      N'OP_ZahtevPrimeniOdsustvo', N'OP_OdluciZahtevOdsustva', N'OP_OdluciZahtevTurnusa');
PRINT N'Rezervna kopija definicija postojećih objekata (ponovno pokretanje): ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' u planiranje.bkp_OP080_Objekti.';
IF OBJECT_ID(N'planiranje.bkp_OP080_PlanDan', N'U') IS NULL
    CREATE TABLE planiranje.bkp_OP080_PlanDan (BkpID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_bkp_OP080_PlanDan PRIMARY KEY,
        ID int NOT NULL, DeSifra int NOT NULL, Datum date NOT NULL, TurnusID int NULL, StavkaRB int NULL, PraviloDanID int NULL, Varijanta char(1) NULL,
        Tip char(1) NULL, [Od] datetime NULL, [Do] datetime NULL, Status char(1) NULL, PromenioUloga char(1) NULL, Izmenio nvarchar(100) NULL,
        DatumIzmene datetime NULL, Napomena nvarchar(1000) NULL, Odsustvo char(2) NULL, Sacuvano datetime NOT NULL CONSTRAINT DF_bkp_OP080_PlanDan_Sacuvano DEFAULT (GETDATE()));
INSERT planiranje.bkp_OP080_PlanDan (ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Izmenio, DatumIzmene, Napomena, Odsustvo)
SELECT ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Izmenio, DatumIzmene, Napomena, Odsustvo
FROM planiranje.OP_TurnusPlanDan WHERE DeSifra = 298 AND Datum IN ('20270112', '20270113', '20270114', '20270130', '20270128', '20270127', '20261231');
PRINT N'Rezervna kopija dana plana 298 koji se zaključavaju: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' redova u planiranje.bkp_OP080_PlanDan.';

/* ---------- Tabela zaključanih dana ---------- */
IF OBJECT_ID(N'planiranje.OP_TurnusPlanDanZakljucan', N'U') IS NULL
BEGIN
    CREATE TABLE planiranje.OP_TurnusPlanDanZakljucan (
        ID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_TurnusPlanDanZakljucan PRIMARY KEY,
        DeSifra int NOT NULL,
        Datum date NOT NULL,
        ZahtevVrsta varchar(10) NOT NULL CONSTRAINT CK_OP_TurnusPlanDanZakljucan_Vrsta CHECK (ZahtevVrsta IN ('odsustvo', 'turnus')),
        ZahtevID int NOT NULL,
        ZakljucaoDeSifra int NOT NULL,
        Zakljucano datetime NOT NULL CONSTRAINT DF_OP_TurnusPlanDanZakljucan_Zakljucano DEFAULT (GETDATE()),
        Otkljucano datetime NULL,
        OtkljucaoDeSifra int NULL,
        CONSTRAINT CK_OP_TurnusPlanDanZakljucan_Otkljucano CHECK ((Otkljucano IS NULL AND OtkljucaoDeSifra IS NULL) OR (Otkljucano IS NOT NULL AND OtkljucaoDeSifra IS NOT NULL)),
        -- Jedan aktivan red (Otkljucano IS NULL) po radniku i danu: UNIQUE tretira NULL kao jednu vrednost.
        CONSTRAINT UQ_OP_TurnusPlanDanZakljucan_Aktivan UNIQUE (DeSifra, Datum, Otkljucano));
    CREATE INDEX IX_OP_TurnusPlanDanZakljucan_Zahtev ON planiranje.OP_TurnusPlanDanZakljucan (ZahtevVrsta, ZahtevID);
    PRINT N'Tabela planiranje.OP_TurnusPlanDanZakljucan napravljena.';
END
ELSE PRINT N'Tabela planiranje.OP_TurnusPlanDanZakljucan već postoji.';
GO
IF @@TRANCOUNT = 0 SET NOEXEC ON;
GO
IF OBJECT_ID(N'planiranje.OP_vTurnusPlanDanZakljucan', N'V') IS NOT NULL DROP VIEW planiranje.OP_vTurnusPlanDanZakljucan;
IF OBJECT_ID(N'planiranje.OP_OdluciZahtevOdsustva', N'P') IS NOT NULL DROP PROCEDURE planiranje.OP_OdluciZahtevOdsustva;
IF OBJECT_ID(N'planiranje.OP_OdluciZahtevTurnusa', N'P') IS NOT NULL DROP PROCEDURE planiranje.OP_OdluciZahtevTurnusa;
IF OBJECT_ID(N'planiranje.OP_ZahtevPrimeniOdsustvo', N'P') IS NOT NULL DROP PROCEDURE planiranje.OP_ZahtevPrimeniOdsustvo;
IF OBJECT_ID(N'planiranje.OP_ZahtevUskladiSmenu', N'P') IS NOT NULL DROP PROCEDURE planiranje.OP_ZahtevUskladiSmenu;
IF OBJECT_ID(N'planiranje.OP_fZahtevOdsustvoDana', N'FN') IS NOT NULL DROP FUNCTION planiranje.OP_fZahtevOdsustvoDana;
GO
/* ================= 2. Pogled aktivnih zaključanih dana ================= */
CREATE VIEW planiranje.OP_vTurnusPlanDanZakljucan
AS
-- Aktivno zaključani dani (Otkljucano IS NULL). Nadredjeni = „Ime Prezime“ iz dbo.Delavci; Poruka = tekst za korisnika (isti u Saobracaju).
SELECT  z.ID, z.DeSifra, z.Datum, z.ZahtevVrsta, z.ZahtevID, z.ZakljucaoDeSifra,
        CAST(RTRIM(ISNULL(d.DeIme, N'')) + N' ' + RTRIM(ISNULL(d.DePriimek, N'')) AS nvarchar(100)) AS Nadredjeni,
        z.Zakljucano,
        CAST(N'Dan je zaključan: odobren zahtev #' + CAST(z.ZahtevID AS nvarchar(12)) + N' (nadređeni ' +
             RTRIM(ISNULL(d.DeIme, N'')) + N' ' + RTRIM(ISNULL(d.DePriimek, N'')) + N'). Menja se samo naknadnim odbijanjem zahteva.' AS nvarchar(300)) AS Poruka
FROM    planiranje.OP_TurnusPlanDanZakljucan z
LEFT JOIN dbo.Delavci d ON d.DeSifra = z.ZakljucaoDeSifra
WHERE   z.Otkljucano IS NULL
GO
IF @@TRANCOUNT = 0 SET NOEXEC ON;
GO
/* ================= 3. Oznaka odsustva za dan (TurnusPlan.Blokira) ================= */
CREATE FUNCTION planiranje.OP_fZahtevOdsustvoDana (@DeSifra int, @Datum date, @Tip char(1), @Od datetime, @Do datetime)
RETURNS char(2)
AS
BEGIN
    -- Isto kao TurnusPlan.Blokira: dan „odmor iz noćne“ (R) troši samo bolovanje; istekao lekarski (dan posle isteka) = IL;
    -- odsustvo celog dana (potvrđeno; najnovije Od, pa IzvorID); lekarski u delu dana koji se ± 1 h preklapa sa smenom = LP.
    DECLARE @k char(2), @istek datetime;
    IF @Tip = 'R'
    BEGIN
        IF EXISTS (SELECT 1 FROM planiranje.OP_vOdsustvoPlan WHERE DeSifra = @DeSifra AND Potvrdjeno = 1 AND (OdVreme IS NULL OR DoVreme IS NULL)
                   AND Kod = 'BO' AND [Od] <= @Datum AND [Do] >= @Datum)
            RETURN 'BO';
        RETURN NULL;
    END
    SELECT TOP 1 @istek = CASE WHEN z.ZpObdobjPreglM > 0 THEN DATEADD(month, z.ZpObdobjPreglM, z.ZpDatPregleda) END
    FROM dbo.ZdravPreg z WHERE z.ZpSifDe = @DeSifra ORDER BY z.ZpDatPregleda DESC, z.ZpStZapisa DESC;
    IF @istek IS NOT NULL AND @Datum > CAST(@istek AS date) RETURN 'IL';
    SELECT TOP 1 @k = Kod FROM planiranje.OP_vOdsustvoPlan
    WHERE DeSifra = @DeSifra AND Potvrdjeno = 1 AND (OdVreme IS NULL OR DoVreme IS NULL) AND [Od] <= @Datum AND [Do] >= @Datum
    ORDER BY [Od] DESC, IzvorID DESC;
    IF @k IS NOT NULL RETURN @k;
    IF @Od IS NOT NULL AND @Do IS NOT NULL
       AND EXISTS (SELECT 1 FROM planiranje.OP_vOdsustvoPlan o
                   WHERE o.DeSifra = @DeSifra AND o.Potvrdjeno = 1 AND o.OdVreme IS NOT NULL AND o.DoVreme IS NOT NULL
                     AND o.[Od] >= DATEADD(day, -1, @Datum) AND o.[Od] <= DATEADD(day, 1, @Datum)
                     AND @Od < DATEADD(hour, 1, CAST(o.[Od] AS datetime) + CAST(o.DoVreme AS datetime))
                     AND @Do > DATEADD(hour, -1, CAST(o.[Od] AS datetime) + CAST(o.OdVreme AS datetime)))
        RETURN 'LP';
    RETURN NULL;
END
GO
IF @@TRANCOUNT = 0 SET NOEXEC ON;
GO
/* ================= 4. Smena dana prema planu (UskladiSmenu) ================= */
CREATE PROCEDURE planiranje.OP_ZahtevUskladiSmenu @PlanDanID int, @Korisnik nvarchar(100)
AS
BEGIN
    -- Smena postoji samo za Status <> X, D/N sa vremenom i bez odsustva. Menja se / briše samo TURNUS smena ovog reda plana;
    -- ručna (RUCNO) ili tuđa smena na istom danu se ne dira (isto kao TurnusPlanRepo.UskladiSmenu).
    SET NOCOUNT ON;
    DECLARE @d int, @dat date, @tip char(1), @od datetime, @do datetime, @st char(1), @ods char(2), @treba bit, @nasa bit,
            @sID int, @sIzvor nvarchar(20), @sPlan int, @vrsta nvarchar(20);
    SELECT @d = DeSifra, @dat = Datum, @tip = Tip, @od = [Od], @do = [Do], @st = Status, @ods = Odsustvo
    FROM planiranje.OP_TurnusPlanDan WHERE ID = @PlanDanID;
    IF @d IS NULL RETURN;
    SET @treba = CASE WHEN @st <> 'X' AND @tip IN ('D', 'N') AND @od IS NOT NULL AND @do IS NOT NULL AND @ods IS NULL THEN 1 ELSE 0 END;
    SELECT TOP 1 @sID = ID, @sIzvor = Izvor, @sPlan = PlanDanID FROM planiranje.OP_Smena WHERE DeSifra = @d AND Datum = @dat ORDER BY ID;
    SET @nasa = CASE WHEN @sID IS NOT NULL AND @sIzvor = N'TURNUS' AND @sPlan = @PlanDanID THEN 1 ELSE 0 END;
    IF @sID IS NOT NULL AND @nasa = 0 RETURN;
    SET @vrsta = CASE WHEN @tip = 'N' THEN N'NOCNA' ELSE N'DNEVNA' END;
    IF @treba = 1 AND @sID IS NULL
        INSERT planiranje.OP_Smena (DeSifra, Datum, Vrsta, [Od], [Do], Izvor, Izmenio, PlanDanID) VALUES (@d, @dat, @vrsta, @od, @do, N'TURNUS', @Korisnik, @PlanDanID);
    ELSE IF @treba = 1
        UPDATE planiranje.OP_Smena SET Vrsta = @vrsta, [Od] = @od, [Do] = @do, Izmenio = @Korisnik WHERE ID = @sID AND Izvor = N'TURNUS' AND PlanDanID = @PlanDanID;
    ELSE IF @nasa = 1
        DELETE FROM planiranje.OP_Smena WHERE ID = @sID AND Izvor = N'TURNUS' AND PlanDanID = @PlanDanID;
END
GO
IF @@TRANCOUNT = 0 SET NOEXEC ON;
GO
/* ================= 5. Oznaka odsustva za dane perioda ================= */
CREATE PROCEDURE planiranje.OP_ZahtevPrimeniOdsustvo
    @DeSifra int, @Od date, @Do date, @Razlog nvarchar(300), @Forma nvarchar(30), @Korisnik nvarchar(100), @Uloga char(1), @Promenjeno int OUTPUT
AS
BEGIN
    -- Isto što Saobracaj menja pri odluci o odsustvu (TurnusPlanRepo.PrimeniNaPlan): dani perioda od prvog dana koji se sme menjati
    -- (danas samo dok smena nije počela) dobijaju oznaku odsustva po evidenciji (OP_fZahtevOdsustvoDana); sadržaj dana (turnus) ostaje.
    -- Red generatora (G, P) dobija istoriju PRERACUN, ručni red istoriju ODSUSTVO; potvrđen dan se ne menja (greška). Smena se usklađuje.
    -- Dani koje zaključava DRUGI zahtev se ne menjaju (greška); dani ovog zahteva su zaključani tek posle ove procedure.
    SET NOCOUNT ON;
    DECLARE @id int, @dat date, @tip char(1), @dOd datetime, @dDo datetime, @st char(1), @ul char(1), @ods char(2), @nova char(2), @sada datetime, @msg nvarchar(600);
    SET @Promenjeno = 0;
    SET @sada = GETDATE();
    SET @id = 0;
    WHILE 1 = 1
    BEGIN
        SET @dat = NULL;
        SELECT TOP 1 @id = ID, @dat = Datum, @tip = Tip, @dOd = [Od], @dDo = [Do], @st = Status, @ul = PromenioUloga, @ods = Odsustvo
        FROM planiranje.OP_TurnusPlanDan WITH (UPDLOCK)
        WHERE DeSifra = @DeSifra AND Datum >= @Od AND Datum <= @Do AND ID > @id
          AND (Datum > CAST(@sada AS date) OR (Datum = CAST(@sada AS date) AND ([Od] IS NULL OR [Od] > @sada)))
        ORDER BY ID;
        IF @dat IS NULL BREAK;
        SET @nova = planiranje.OP_fZahtevOdsustvoDana(@DeSifra, @dat, @tip, @dOd, @dDo);
        IF ISNULL(@nova, '') = ISNULL(@ods, '') CONTINUE;
        IF @st = 'V'
        BEGIN
            SET @msg = N'Odsustvo obuhvata potvrđen dan ' + CONVERT(nvarchar(10), @dat, 104) + N'. – prvo skinite potvrdu smene (Osoblje ili Turnusi).';
            RAISERROR(@msg, 16, 1);
            RETURN;
        END
        IF EXISTS (SELECT 1 FROM planiranje.OP_TurnusPlanDanZakljucan WHERE DeSifra = @DeSifra AND Datum = @dat AND Otkljucano IS NULL)
        BEGIN
            SELECT TOP 1 @msg = Poruka FROM planiranje.OP_vTurnusPlanDanZakljucan WHERE DeSifra = @DeSifra AND Datum = @dat;
            SET @msg = REPLACE(CONVERT(nvarchar(10), @dat, 104) + N'.: ' + @msg, N'%', N'%%');
            RAISERROR(@msg, 16, 1);
            RETURN;
        END
        INSERT planiranje.OP_TurnusPlanDanIstorija (PlanDanID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga,
               Izmenio, DatumIzmene, Napomena, MaticnaStanicaID, Radnja, Promenio, Promenjeno, Uloga, Odsustvo, Razlog, Forma)
        SELECT ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Izmenio, DatumIzmene, Napomena, MaticnaStanicaID,
               CASE WHEN @ul = 'G' AND @st = 'P' THEN N'PRERACUN' ELSE N'ODSUSTVO' END, @Korisnik, GETDATE(), @Uloga, Odsustvo, @Razlog, @Forma
        FROM planiranje.OP_TurnusPlanDan WHERE ID = @id;
        UPDATE planiranje.OP_TurnusPlanDan SET Odsustvo = @nova, Izmenio = @Korisnik, DatumIzmene = GETDATE() WHERE ID = @id;
        EXEC planiranje.OP_ZahtevUskladiSmenu @id, @Korisnik;
        SET @Promenjeno = @Promenjeno + 1;
    END
END
GO
IF @@TRANCOUNT = 0 SET NOEXEC ON;
GO
/* ================= 6. Odluka o zahtevu za odsustvo ================= */
CREATE PROCEDURE planiranje.OP_OdluciZahtevOdsustva
    @ZahtevID int,
    @Odluka int,                         -- 2 = odobri, 1 = odbij (i naknadno odbijanje odobrenog)
    @OdlucioDeSifra int,                 -- mora biti dbo.Delavci.DeOdobrava zaposlenog
    @Napomena nvarchar(250) = NULL,      -- napomena zahteva (dbo.UpdateEvidencijaZahteva); pri odbijanju obavezna (razlog, ide i u obaveštenje)
    @Izvor nvarchar(20) = N'Saobracaj',  -- 'Saobracaj' | 'Mobilna' | 'Web' – Forma u istoriji plana
    @Korisnik nvarchar(100) = NULL,      -- ko je odlučio (istorija, Izmenio); NULL = dbo.Korisnici.Korisnik nadređenog
    @TestOznaka bit = 0,                 -- 1 = obaveštenje počinje sa „[TEST] “
    @OutUspeh bit = NULL OUTPUT,         -- isto što i vraćeni red (za pozivaoca u T-SQL-u, gde INSERT … EXEC nije moguć)
    @OutPoruka nvarchar(1000) = NULL OUTPUT,
    @OutNotifikacijaID int = NULL OUTPUT,
    @OutDanaPromenjeno int = NULL OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET ARITHABORT ON;
    -- Poslovna greška (RAISERROR) ne sme da učini transakciju pozivaoca neupotrebljivom: sa XACT_ABORT ON svaka uhvaćena greška je čini takvom.
    -- SET u proceduri važi samo do njenog kraja.
    SET XACT_ABORT OFF;
    DECLARE @tc int, @msg nvarchar(1000), @zap int, @vrsta int, @zOd date, @zDo date, @status int, @staraNap nvarchar(500), @nad int,
            @naknadno bit, @dopuna bit, @kod char(2), @vrstaOds nvarchar(20), @opis nvarchar(200), @period nvarchar(40), @poruka nvarchar(500),
            @notID int, @dana int, @n int, @odsID int, @razlogID int, @razlog nvarchar(300), @preklapanje nvarchar(300), @rez nvarchar(1000),
            @vezaOd date, @vezaDo date, @putanja nvarchar(300), @sada datetime;
    SET @tc = @@TRANCOUNT;
    SET @dana = 0;
    SET @sada = GETDATE();
    BEGIN TRY
        IF @tc = 0 BEGIN TRANSACTION; ELSE SAVE TRANSACTION OdlukaOdsustva;
        IF @Odluka NOT IN (1, 2) RAISERROR(N'Odluka mora biti 2 (odobri) ili 1 (odbij).', 16, 1);
        IF ISNULL(@Izvor, N'') NOT IN (N'Saobracaj', N'Mobilna', N'Web') RAISERROR(N'Izvor mora biti Saobracaj, Mobilna ili Web.', 16, 1);
        IF @Korisnik IS NULL OR LTRIM(RTRIM(@Korisnik)) = N''
            SELECT TOP 1 @Korisnik = RTRIM(Korisnik) FROM dbo.Korisnici WHERE DeSifra = @OdlucioDeSifra ORDER BY Korisnik;
        IF @Korisnik IS NULL SET @Korisnik = SUSER_SNAME();
        SET @Napomena = NULLIF(LTRIM(RTRIM(@Napomena)), N'');

        SELECT @zap = Zaposleni, @vrsta = VrstaZahtevaID, @zOd = CAST(DatumOd AS date), @zDo = CAST(DatumDo AS date), @status = ISNULL(Status, 0), @staraNap = Napomena
        FROM dbo.EvidencijaZahteva WITH (UPDLOCK, HOLDLOCK) WHERE ID = @ZahtevID;
        IF @zap IS NULL BEGIN SET @msg = N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) + N' ne postoji.'; RAISERROR(@msg, 16, 1); END
        SELECT @nad = DeOdobrava FROM dbo.Delavci WHERE DeSifra = @zap;
        IF @nad IS NULL OR @OdlucioDeSifra IS NULL OR @nad <> @OdlucioDeSifra RAISERROR(N'Niste nadređeni ovom zaposlenom.', 16, 1);

        -- Vezan red u OP_Odsustvo („Zahtev #N“ ili „Zahtev #N <dopisani tekst>“).
        SELECT TOP 1 @odsID = ID, @vezaOd = [Od], @vezaDo = [Do] FROM planiranje.OP_Odsustvo WITH (UPDLOCK)
        WHERE DeSifra = @zap AND (Napomena = N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) OR Napomena LIKE N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) + N' %')
        ORDER BY ID;
        SET @naknadno = 0; SET @dopuna = 0;
        IF @status = 1 BEGIN SET @msg = N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) + N' je već odbijen.'; RAISERROR(@msg, 16, 1); END
        IF @status = 2 AND @Odluka = 1 SET @naknadno = 1;
        IF @status = 2 AND @Odluka = 2
        BEGIN
            -- Odobren pre 010 bez reda u evidenciji: dopisuje se odsustvo (bez nove odluke i obaveštenja), kao „Odobri“ u Saobracaju.
            IF @odsID IS NOT NULL BEGIN SET @msg = N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) + N' je već odobren.'; RAISERROR(@msg, 16, 1); END
            SET @dopuna = 1;
        END
        IF @status NOT IN (0, 2) BEGIN SET @msg = N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) + N' ima nepoznat status ' + CAST(@status AS nvarchar(12)) + N'.'; RAISERROR(@msg, 16, 1); END
        IF @Odluka = 1 AND LEN(ISNULL(@Napomena, N'')) < 3 RAISERROR(N'Za odbijanje je obavezna napomena za zaposlenog (najmanje 3 znaka).', 16, 1);

        SET @kod = CASE @vrsta WHEN 1 THEN 'SD' WHEN 2 THEN 'GO' ELSE 'OS' END;
        SET @vrstaOds = CASE @kod WHEN 'SD' THEN N'SLOBODAN' WHEN 'GO' THEN N'GODISNJI' ELSE N'OSTALO' END;
        SET @period = CASE WHEN @zOd = @zDo THEN LEFT(CONVERT(nvarchar(10), @zOd, 104), 6)
                           ELSE N'od ' + LEFT(CONVERT(nvarchar(10), @zOd, 104), 6) + N' do ' + LEFT(CONVERT(nvarchar(10), @zDo, 104), 6) END;
        SET @opis = CASE WHEN @vrsta = 2 THEN N'godišnji odmor' WHEN @vrsta = 1 THEN CASE WHEN @zOd = @zDo THEN N'slobodan dan' ELSE N'slobodne dane' END ELSE N'odsustvo' END + N' ' + @period;
        SET @razlog = CASE WHEN @Odluka = 2 THEN N'Odobren zahtev #' ELSE N'Odbijen ranije odobren zahtev #' END + CAST(@ZahtevID AS nvarchar(12)) + N': ' +
                      CASE @kod WHEN 'SD' THEN N'Slobodan' WHEN 'GO' THEN N'Godišnji' ELSE N'Ostalo' END + N' ' + LEFT(CONVERT(nvarchar(10), @zOd, 104), 6) +
                      CASE WHEN @zOd = @zDo THEN N'' ELSE N'–' + LEFT(CONVERT(nvarchar(10), @zDo, 104), 6) END +
                      CASE WHEN @Odluka = 1 THEN N' (' + @Napomena + N')' ELSE N'' END;
        SET @razlog = LEFT(@razlog, 300);

        /* --- Status zahteva i obaveštenje zaposlenom (kao MobilniTurnus.OdluciOdsustvo) --- */
        IF @dopuna = 0
        BEGIN
            DECLARE @napZ nvarchar(250);
            SET @napZ = LEFT(ISNULL(@Napomena, ISNULL(@staraNap, N'')), 250);
            EXEC dbo.UpdateEvidencijaZahteva @ID = @ZahtevID, @Napomena = @napZ, @Odobrio = @OdlucioDeSifra, @Status = @Odluka;
            UPDATE planiranje.Mobile_ZahtevOdsustvaObavestenje SET OdlukaStatus = @Odluka, OdlukaJavljena = SYSDATETIME(), OdlukuJavio = @Korisnik
            WHERE ZahtevID = @ZahtevID AND (OdlukaJavljena IS NULL OR ISNULL(OdlukaStatus, 0) <> @Odluka);
            SET @n = @@ROWCOUNT;
            IF @n = 1
            BEGIN
                SET @poruka = CASE WHEN @naknadno = 1 THEN N'Odobreni zahtev za ' ELSE N'Zahtev za ' END + @opis +
                              CASE WHEN @Odluka = 2 THEN N' je odobren.' ELSE CASE WHEN @naknadno = 1 THEN N' je naknadno odbijen: ' ELSE N' je odbijen: ' END + @Napomena END;
                SET @poruka = LEFT(CASE WHEN @TestOznaka = 1 THEN N'[TEST] ' ELSE N'' END + @poruka, 500);
                SET @putanja = N'kp://odsustvo-zahtev/' + CAST(@ZahtevID AS nvarchar(12));
                EXEC dbo.InsertNotifikacije @Kreirao = @OdlucioDeSifra, @Korisnik = @zap, @Poruka = @poruka, @DatumSlanja = @sada, @Procitao = 0,
                     @DatumCitanja = @sada, @VrstaObavestenja = N'OdsustvoOdgovor', @Putanja = @putanja, @DatumVazenja = '29000101';
                SELECT @notID = MAX(ID) FROM dbo.Notifikacije WHERE Korisnik = @zap AND VrstaObavestenja = N'OdsustvoOdgovor' AND Putanja = @putanja;
                UPDATE planiranje.Mobile_ZahtevOdsustvaObavestenje SET OdlukaNotifikacijaID = @notID WHERE ZahtevID = @ZahtevID;
                SET @rez = N'Zaposleni je obavešten (Notifikacije ID ' + CAST(@notID AS nvarchar(12)) + N').';
            END
            ELSE IF EXISTS (SELECT 1 FROM planiranje.Mobile_ZahtevOdsustvaObavestenje WHERE ZahtevID = @ZahtevID)
                SET @rez = N'Odluka je zaposlenom već javljena ranije – novo obaveštenje se ne šalje.';
            ELSE SET @rez = N'Zahtev nije stigao preko servera (stariji zahtev) – obaveštenje se ne šalje.';
        END
        ELSE SET @rez = N'Zahtev je već bio odobren – upisano je samo odsustvo, bez novog obaveštenja.';

        /* --- Evidencija odsustava, plan i zaključavanje --- */
        IF @Odluka = 2
        BEGIN
            -- Dan zaključan drugim zahtevom se ne menja.
            SELECT TOP 1 @msg = CONVERT(nvarchar(10), v.Datum, 104) + N'.: ' + v.Poruka FROM planiranje.OP_vTurnusPlanDanZakljucan v
            WHERE v.DeSifra = @zap AND v.Datum >= @zOd AND v.Datum <= @zDo AND NOT (v.ZahtevVrsta = 'odsustvo' AND v.ZahtevID = @ZahtevID) ORDER BY v.Datum;
            IF @@ROWCOUNT > 0 BEGIN SET @msg = REPLACE(@msg, N'%', N'%%'); RAISERROR(@msg, 16, 1); END
            -- Preklapanje sa drugim potvrđenim odsustvom iz planiranja ili bolovanjem (DOPUST nije prepreka, OP_079): red se ne pravi, kao u Saobracaju.
            SELECT TOP 1 @preklapanje = N'Preklapa se sa odsustvom ' + LOWER(CASE v.Kod WHEN 'GO' THEN N'Godišnji' WHEN 'SD' THEN N'Slobodan' WHEN 'LP' THEN N'Lekarski'
                         WHEN 'BO' THEN N'Bolovanje' WHEN 'SL' THEN N'Slava' ELSE N'Ostalo' END) + N' ' + CONVERT(nvarchar(10), v.[Od], 104) + N'.' +
                         CASE WHEN v.[Do] = v.[Od] THEN N'' ELSE N' – ' + CONVERT(nvarchar(10), v.[Do], 104) + N'.' END +
                         CASE WHEN v.Izvor = N'PLANIRANJE' THEN N'' ELSE N' (kadrovska evidencija)' END
            FROM planiranje.OP_vOdsustvoPlan v
            WHERE v.DeSifra = @zap AND v.Potvrdjeno = 1 AND v.Izvor NOT IN (N'DOPUST', N'SLAVA') AND v.[Od] <= @zDo AND v.[Do] >= @zOd   -- kao TurnusPlan.ProveriOdsustvo
              AND NOT (v.Izvor = N'ZAHTEV' AND v.IzvorID = @ZahtevID) AND NOT (v.Izvor = N'PLANIRANJE' AND v.IzvorID = ISNULL(@odsID, -1))
            ORDER BY v.[Od];
            IF @preklapanje IS NULL AND @odsID IS NOT NULL
            BEGIN
                -- Vezan red već postoji (npr. upisan pa zahtev vraćen na čekanje): menja se na period i vrstu zahteva (istorija IZMENA), tekst iza „Zahtev #N“ ostaje.
                INSERT planiranje.OP_OdsustvoIstorija (OdsustvoID, DeSifra, Vrsta, [Od], [Do], OdVreme, DoVreme, Napomena, RazlogID, OdobrioDeSifra, Kreirao, Izmenio, DatumIzmene,
                       Radnja, Promenio, Promenjeno, Uloga)
                SELECT ID, DeSifra, Vrsta, [Od], [Do], OdVreme, DoVreme, Napomena, RazlogID, OdobrioDeSifra, Kreirao, Izmenio, DatumIzmene, N'IZMENA', @Korisnik, GETDATE(), 'P'
                FROM planiranje.OP_Odsustvo WHERE ID = @odsID;
                UPDATE planiranje.OP_Odsustvo SET Vrsta = @vrstaOds, [Od] = @zOd, [Do] = @zDo, OdVreme = NULL, DoVreme = NULL, OdobrioDeSifra = @OdlucioDeSifra,
                       Izmenio = @Korisnik, DatumIzmene = GETDATE()
                WHERE ID = @odsID;
            END
            ELSE IF @preklapanje IS NULL
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePlan WHERE DeSifra = @zap)
                    INSERT planiranje.OP_OsobljePlan (DeSifra, Aktivan, UPlaniranju, Izmenio) VALUES (@zap, 0, 0, @Korisnik);
                SELECT TOP 1 @razlogID = ID FROM planiranje.OP_RazlogOdsustva WHERE Vrsta = @vrstaOds AND Aktivan = 1 ORDER BY RB, ID;
                INSERT planiranje.OP_Odsustvo (DeSifra, Vrsta, [Od], [Do], OdVreme, DoVreme, Napomena, Kreirao, RazlogID, OdobrioDeSifra, Izmenio, DatumIzmene)
                VALUES (@zap, @vrstaOds, @zOd, @zDo, NULL, NULL, N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)), @Korisnik, @razlogID, @OdlucioDeSifra, @Korisnik, GETDATE());
                SET @odsID = SCOPE_IDENTITY();
                INSERT planiranje.OP_OdsustvoIstorija (OdsustvoID, DeSifra, Vrsta, [Od], [Do], OdVreme, DoVreme, Napomena, RazlogID, OdobrioDeSifra, Kreirao, Izmenio, DatumIzmene,
                       Radnja, Promenio, Promenjeno, Uloga)
                SELECT ID, DeSifra, Vrsta, [Od], [Do], OdVreme, DoVreme, Napomena, RazlogID, OdobrioDeSifra, Kreirao, Izmenio, DatumIzmene, N'UNOS', @Korisnik, GETDATE(), 'P'
                FROM planiranje.OP_Odsustvo WHERE ID = @odsID;
            END
            EXEC planiranje.OP_ZahtevPrimeniOdsustvo @zap, @zOd, @zDo, @razlog, @Izvor, @Korisnik, 'P', @dana OUTPUT;
            INSERT planiranje.OP_TurnusPlanDanZakljucan (DeSifra, Datum, ZahtevVrsta, ZahtevID, ZakljucaoDeSifra, Zakljucano)
            SELECT @zap, DATEADD(day, n.number, @zOd), 'odsustvo', @ZahtevID, @OdlucioDeSifra, GETDATE()
            FROM master.dbo.spt_values n
            WHERE n.type = 'P' AND n.number BETWEEN 0 AND DATEDIFF(day, @zOd, @zDo)
              AND NOT EXISTS (SELECT 1 FROM planiranje.OP_TurnusPlanDanZakljucan z WHERE z.DeSifra = @zap AND z.Datum = DATEADD(day, n.number, @zOd) AND z.Otkljucano IS NULL);
            SET @n = @@ROWCOUNT;
            SET @msg = N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) + CASE WHEN @dopuna = 1 THEN N' je odobren. ' ELSE N' je ODOBREN. ' END + @rez +
                       CASE WHEN @preklapanje IS NULL THEN N' Odsustvo ID ' + CAST(@odsID AS nvarchar(12)) + N'.'
                            ELSE N' Red u evidenciji odsustava nije napravljen: ' + @preklapanje END +
                       N' Dana plana promenjeno: ' + CAST(@dana AS nvarchar(12)) + N'; zaključano dana: ' + CAST(@n AS nvarchar(12)) + N'.';
        END
        ELSE
        BEGIN
            -- Odbijanje: zahtev na čekanju – plan se ne menja. Naknadno odbijanje: dani se otključavaju, vezani red se briše (istorija BRISANJE),
            -- a dani perioda dobijaju oznaku po preostaloj evidenciji (smene se vraćaju).
            UPDATE planiranje.OP_TurnusPlanDanZakljucan SET Otkljucano = GETDATE(), OtkljucaoDeSifra = @OdlucioDeSifra
            WHERE ZahtevVrsta = 'odsustvo' AND ZahtevID = @ZahtevID AND Otkljucano IS NULL;
            SET @n = @@ROWCOUNT;
            IF @naknadno = 1
            BEGIN
                DECLARE @pOd date, @pDo date, @obrisano nvarchar(200);
                SET @pOd = @zOd; SET @pDo = @zDo; SET @obrisano = N'';
                WHILE 1 = 1
                BEGIN
                    SET @odsID = NULL;
                    SELECT TOP 1 @odsID = ID, @vezaOd = [Od], @vezaDo = [Do] FROM planiranje.OP_Odsustvo
                    WHERE DeSifra = @zap AND (Napomena = N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) OR Napomena LIKE N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) + N' %')
                    ORDER BY ID;
                    IF @odsID IS NULL BREAK;
                    IF @vezaOd < @pOd SET @pOd = @vezaOd;
                    IF @vezaDo > @pDo SET @pDo = @vezaDo;
                    INSERT planiranje.OP_OdsustvoIstorija (OdsustvoID, DeSifra, Vrsta, [Od], [Do], OdVreme, DoVreme, Napomena, RazlogID, OdobrioDeSifra, Kreirao, Izmenio, DatumIzmene,
                           Radnja, Promenio, Promenjeno, Uloga)
                    SELECT ID, DeSifra, Vrsta, [Od], [Do], OdVreme, DoVreme, Napomena, RazlogID, OdobrioDeSifra, Kreirao, Izmenio, DatumIzmene, N'BRISANJE', @Korisnik, GETDATE(), 'P'
                    FROM planiranje.OP_Odsustvo WHERE ID = @odsID;
                    DELETE FROM planiranje.OP_Odsustvo WHERE ID = @odsID;
                    SET @obrisano = @obrisano + CASE WHEN @obrisano = N'' THEN N'' ELSE N', ' END + CAST(@odsID AS nvarchar(12));
                END
                EXEC planiranje.OP_ZahtevPrimeniOdsustvo @zap, @pOd, @pDo, @razlog, @Izvor, @Korisnik, 'P', @dana OUTPUT;
                SET @msg = N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) + N' je ODBIJEN (naknadno). ' + @rez +
                           CASE WHEN @obrisano = N'' THEN N'' ELSE N' Obrisano odsustvo ID ' + @obrisano + N'.' END +
                           N' Dana plana promenjeno: ' + CAST(@dana AS nvarchar(12)) + N'; otključano dana: ' + CAST(@n AS nvarchar(12)) + N'.';
            END
            ELSE SET @msg = N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) + N' je odbijen. ' + @rez;
        END

        IF @tc = 0 COMMIT TRANSACTION;
        SET @OutUspeh = 1; SET @OutPoruka = @msg; SET @OutNotifikacijaID = @notID; SET @OutDanaPromenjeno = @dana;
        SELECT CAST(1 AS bit) AS Uspeh, @msg AS Poruka, @notID AS NotifikacijaID, @dana AS DanaPromenjeno;
    END TRY
    BEGIN CATCH
        SET @msg = ERROR_MESSAGE();
        IF @tc = 0 AND @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        ELSE IF @tc > 0 AND XACT_STATE() = 1 ROLLBACK TRANSACTION OdlukaOdsustva;
        SET @OutUspeh = 0; SET @OutPoruka = @msg; SET @OutNotifikacijaID = NULL; SET @OutDanaPromenjeno = 0;
        SELECT CAST(0 AS bit) AS Uspeh, @msg AS Poruka, CAST(NULL AS int) AS NotifikacijaID, 0 AS DanaPromenjeno;
    END CATCH
END
GO
IF @@TRANCOUNT = 0 SET NOEXEC ON;
GO
/* ================= 7. Odluka o zahtevu za izmenu smene ================= */
CREATE PROCEDURE planiranje.OP_OdluciZahtevTurnusa
    @ZahtevID int,
    @Odluka char(1),                     -- 'O' = odobri, 'N' = odbij (i naknadno odbijanje odobrenog)
    @OdlucioDeSifra int,                 -- mora biti dbo.Delavci.DeOdobrava zaposlenog
    @Napomena nvarchar(1000) = NULL,     -- pri odbijanju obavezna (ide u obaveštenje i NapomenaOdluke)
    @Izvor nvarchar(20) = N'Saobracaj',  -- 'Saobracaj' | 'Mobilna' | 'Web' – Forma u istoriji plana
    @Korisnik nvarchar(100) = NULL,      -- NULL = dbo.Korisnici.Korisnik nadređenog
    @TestOznaka bit = 0,                 -- 1 = obaveštenje počinje sa „[TEST] “
    @PraviloDanID int = NULL,            -- pravilo dana kojim se odobrava (Saobracaj: izbor planera); NULL = bira procedura
    @Varijanta char(1) = NULL,           -- 'A' / 'B' za pravilo „dan ili noć“ (tip I) uz @PraviloDanID
    @OutUspeh bit = NULL OUTPUT,         -- isto što i vraćeni red (za pozivaoca u T-SQL-u, gde INSERT … EXEC nije moguć)
    @OutPoruka nvarchar(1000) = NULL OUTPUT,
    @OutNotifikacijaID int = NULL OUTPUT,
    @OutDanaPromenjeno int = NULL OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET ARITHABORT ON;
    -- Poslovna greška (RAISERROR) ne sme da učini transakciju pozivaoca neupotrebljivom: sa XACT_ABORT ON svaka uhvaćena greška je čini takvom.
    -- SET u proceduri važi samo do njenog kraja.
    SET XACT_ABORT OFF;
    DECLARE @tc int, @msg nvarchar(1000), @zap int, @dat date, @trTip char(1), @trTip0 char(1), @trVar char(1), @trOd datetime, @status char(1), @razlogZ nvarchar(1000),
            @nad int, @naknadno bit, @planID int, @pTip char(1), @pOd datetime, @pDo datetime, @pSt char(1), @pPravilo int, @pTurnus int, @pVar char(1),
            @izabran int, @izVar char(1), @gTip char(1), @gOd datetime, @gDo datetime, @ods char(2), @razlog nvarchar(300), @opis nvarchar(200),
            @poruka nvarchar(500), @putanja nvarchar(300), @notID int, @dana int, @n int, @sada datetime, @prio int, @izOpis nvarchar(300), @istID int;
    DECLARE @K TABLE (RB int IDENTITY(1,1) NOT NULL, PraviloDanID int NOT NULL, Varijanta char(1) NULL, Prio int NOT NULL);
    SET @tc = @@TRANCOUNT;
    SET @dana = 0;
    SET @sada = GETDATE();
    BEGIN TRY
        IF @tc = 0 BEGIN TRANSACTION; ELSE SAVE TRANSACTION OdlukaTurnusa;
        IF ISNULL(@Odluka, '') NOT IN ('O', 'N') RAISERROR(N'Odluka mora biti O (odobri) ili N (odbij).', 16, 1);
        IF ISNULL(@Izvor, N'') NOT IN (N'Saobracaj', N'Mobilna', N'Web') RAISERROR(N'Izvor mora biti Saobracaj, Mobilna ili Web.', 16, 1);
        IF @Korisnik IS NULL OR LTRIM(RTRIM(@Korisnik)) = N''
            SELECT TOP 1 @Korisnik = RTRIM(Korisnik) FROM dbo.Korisnici WHERE DeSifra = @OdlucioDeSifra ORDER BY Korisnik;
        IF @Korisnik IS NULL SET @Korisnik = SUSER_SNAME();
        SET @Napomena = NULLIF(LTRIM(RTRIM(@Napomena)), N'');

        SELECT @zap = DeSifra, @dat = Datum, @trTip = TrenutniTip, @trVar = TrazenaVarijanta, @trOd = TrazenoOd, @status = Status, @razlogZ = Razlog
        FROM planiranje.Mobile_TurnusZahtev WITH (UPDLOCK, HOLDLOCK) WHERE ID = @ZahtevID;
        IF @zap IS NULL BEGIN SET @msg = N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) + N' ne postoji.'; RAISERROR(@msg, 16, 1); END
        SELECT @trTip0 = TrazeniTip FROM planiranje.Mobile_TurnusZahtev WHERE ID = @ZahtevID;
        SELECT @nad = DeOdobrava FROM dbo.Delavci WHERE DeSifra = @zap;
        IF @nad IS NULL OR @OdlucioDeSifra IS NULL OR @nad <> @OdlucioDeSifra RAISERROR(N'Niste nadređeni ovom zaposlenom.', 16, 1);
        SET @naknadno = 0;
        IF @status = 'P' BEGIN SET @msg = N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) + N' više ne čeka (zaposleni ga je povukao).'; RAISERROR(@msg, 16, 1); END
        IF @status = 'N' BEGIN SET @msg = N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) + N' je već odbijen.'; RAISERROR(@msg, 16, 1); END
        IF @status = 'O' AND @Odluka = 'O' BEGIN SET @msg = N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) + N' je već odobren.'; RAISERROR(@msg, 16, 1); END
        IF @status = 'O' AND @Odluka = 'N' SET @naknadno = 1;
        IF @Odluka = 'N' AND LEN(ISNULL(@Napomena, N'')) < 3 RAISERROR(N'Za odbijanje je obavezna napomena za zaposlenog (najmanje 3 znaka).', 16, 1);
        IF @Odluka = 'O' AND @trTip0 = 'S'
        BEGIN
            SET @msg = N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) + N': Slobodan dan se traži kroz zahtev za odsustvo. Zahtev može samo da se odbije.';
            RAISERROR(@msg, 16, 1);
        END
        -- „noćna → dnevna“
        SET @opis = N'Zahtev za ' + LEFT(CONVERT(nvarchar(10), @dat, 104), 6) + N' (' +
                    CASE @trTip WHEN 'D' THEN N'dnevna' WHEN 'N' THEN N'noćna' WHEN 'S' THEN N'slobodan' WHEN 'K' THEN N'kod kuće' WHEN 'R' THEN N'odmor iz noćne'
                                WHEN NULL THEN N'bez plana' ELSE CASE WHEN @trTip IS NULL THEN N'bez plana' ELSE N'ostalo' END END + N' → ' +
                    CASE @trTip0 WHEN 'D' THEN N'dnevna' WHEN 'N' THEN N'noćna' WHEN 'S' THEN N'slobodan' ELSE N'ostalo' END + N')';

        SELECT @planID = ID, @pTip = Tip, @pOd = [Od], @pDo = [Do], @pSt = Status, @pPravilo = PraviloDanID, @pTurnus = TurnusID, @pVar = Varijanta
        FROM planiranje.OP_TurnusPlanDan WITH (UPDLOCK) WHERE DeSifra = @zap AND Datum = @dat;

        IF @Odluka = 'O'
        BEGIN
            IF @planID IS NULL RAISERROR(N'Dan nema red u planu turnusa – zahtev se ne može odobriti (odbijte ga uz napomenu).', 16, 1);
            IF @dat < CAST(@sada AS date) OR (@dat = CAST(@sada AS date) AND @pOd IS NOT NULL AND @pOd <= @sada)
                RAISERROR(N'Dan je zaključan (prošao je ili je smena već počela) – zahtev se ne može odobriti. Odbijte ga uz napomenu.', 16, 1);
            IF @pSt = 'V' RAISERROR(N'Dan je potvrđen – prvo skinite potvrdu smene (Osoblje ili Turnusi), pa ponovo odobrite.', 16, 1);
            SELECT TOP 1 @msg = Poruka FROM planiranje.OP_vTurnusPlanDanZakljucan WHERE DeSifra = @zap AND Datum = @dat;
            IF @@ROWCOUNT > 0 BEGIN SET @msg = REPLACE(@msg, N'%', N'%%'); RAISERROR(@msg, 16, 1); END

            /* --- Pravilo dana: izbor pozivaoca, inače kao MobilniTurnus.PravilaZaZahtev (najbolja grupa mora biti jednoznačna) --- */
            IF @PraviloDanID IS NOT NULL
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM planiranje.OP_TurnusPraviloDan WHERE ID = @PraviloDanID AND Aktivan = 1)
                    RAISERROR(N'Pravilo dana ne postoji ili nije aktivno (osvežite prikaz).', 16, 1);
                IF EXISTS (SELECT 1 FROM planiranje.OP_TurnusPraviloDan WHERE ID = @PraviloDanID AND Tip = 'I') AND ISNULL(@Varijanta, '') NOT IN ('A', 'B')
                    RAISERROR(N'Za pravilo „dan ili noć“ izaberite dnevnu ili noćnu (varijanta A ili B).', 16, 1);
                INSERT @K (PraviloDanID, Varijanta, Prio)
                SELECT @PraviloDanID, CASE WHEN Tip = 'I' THEN @Varijanta END, 0 FROM planiranje.OP_TurnusPraviloDan WHERE ID = @PraviloDanID;
            END
            ELSE
            BEGIN
                -- 1. dan je „dan ili noć“: isto pravilo, tražena varijanta (ili ona koja daje traženi tip)
                INSERT @K (PraviloDanID, Varijanta, Prio)
                SELECT p.ID, CASE WHEN @trVar IS NOT NULL THEN @trVar WHEN va.Tip = @trTip0 THEN 'A' WHEN vb.Tip = @trTip0 THEN 'B' END, 1
                FROM planiranje.OP_TurnusPraviloDan p
                LEFT JOIN planiranje.OP_TurnusPraviloDan va ON va.ID = p.VarijantaAID
                LEFT JOIN planiranje.OP_TurnusPraviloDan vb ON vb.ID = p.VarijantaBID
                WHERE p.ID = @pPravilo AND p.Tip = 'I' AND p.Aktivan = 1 AND @trTip0 IN ('D', 'N')
                  AND (@trVar IS NOT NULL OR va.Tip = @trTip0 OR vb.Tip = @trTip0);
                -- 2. pravila iz turnusa radnika traženog tipa (jedan dan) i „dan ili noć“ sa tom varijantom
                INSERT @K (PraviloDanID, Varijanta, Prio)
                SELECT DISTINCT p.ID, CASE WHEN p.Tip = 'I' THEN CASE WHEN @trVar IS NOT NULL THEN @trVar WHEN va.Tip = @trTip0 THEN 'A' WHEN vb.Tip = @trTip0 THEN 'B' END END, 2
                FROM planiranje.OP_TurnusStavka s
                JOIN planiranje.OP_TurnusPraviloDan p ON p.ID = s.PraviloDanID
                LEFT JOIN planiranje.OP_TurnusPraviloDan va ON va.ID = p.VarijantaAID
                LEFT JOIN planiranje.OP_TurnusPraviloDan vb ON vb.ID = p.VarijantaBID
                WHERE s.TurnusID = @pTurnus AND p.Aktivan = 1
                  AND ((p.Tip = 'I' AND @trTip0 IN ('D', 'N') AND (@trVar IS NOT NULL OR va.Tip = @trTip0 OR vb.Tip = @trTip0))
                       OR (p.Tip <> 'I' AND p.Tip = @trTip0 AND p.BrojDana <= 1))
                  AND NOT EXISTS (SELECT 1 FROM @K k WHERE k.PraviloDanID = p.ID);
                -- 3. šifarnik: aktivna pravila tog tipa (jedan dan)
                IF NOT EXISTS (SELECT 1 FROM @K)
                    INSERT @K (PraviloDanID, Varijanta, Prio)
                    SELECT p.ID, NULL, 3 FROM planiranje.OP_TurnusPraviloDan p
                    WHERE p.Aktivan = 1 AND p.Tip <> 'I' AND p.Tip = @trTip0 AND p.BrojDana <= 1
                    ORDER BY p.Naziv;
            END
            -- Vreme izabrane varijante / pravila na datum; tačno traženo vreme (ako ga zahtev ima) zadržava samo pravila sa tim početkom.
            DECLARE @V TABLE (RB int NOT NULL, PraviloDanID int NOT NULL, Varijanta char(1) NULL, Prio int NOT NULL, Tip char(1) NULL, [Od] datetime NULL, [Do] datetime NULL);
            INSERT @V (RB, PraviloDanID, Varijanta, Prio, Tip, [Od], [Do])
            SELECT k.RB, k.PraviloDanID, k.Varijanta, k.Prio, v.Tip,
                   CASE WHEN v.Tip IN ('D', 'N') AND v.Pocetak IS NOT NULL AND v.TrajanjeH > 0 THEN CAST(@dat AS datetime) + CAST(v.Pocetak AS datetime) END,
                   CASE WHEN v.Tip IN ('D', 'N') AND v.Pocetak IS NOT NULL AND v.TrajanjeH > 0
                        THEN DATEADD(minute, CAST(v.TrajanjeH * 60 AS int), CAST(@dat AS datetime) + CAST(v.Pocetak AS datetime)) END
            FROM @K k
            JOIN planiranje.OP_TurnusPraviloDan p ON p.ID = k.PraviloDanID
            JOIN planiranje.OP_TurnusPraviloDan v ON v.ID = CASE WHEN p.Tip = 'I' THEN CASE k.Varijanta WHEN 'A' THEN p.VarijantaAID WHEN 'B' THEN p.VarijantaBID END ELSE p.ID END;
            DELETE FROM @V WHERE Prio > 0 AND (Tip IS NULL OR Tip <> @trTip0);
            IF @trOd IS NOT NULL DELETE FROM @V WHERE Prio > 0 AND ([Od] IS NULL OR CONVERT(char(5), [Od], 108) <> CONVERT(char(5), @trOd, 108));
            SELECT @prio = MIN(Prio) FROM @V;
            IF @prio IS NULL
            BEGIN
                SET @msg = N'Nema aktivnog pravila dana tipa „' + CASE @trTip0 WHEN 'D' THEN N'dnevna' WHEN 'N' THEN N'noćna' ELSE N'ostalo' END +
                           N'“ za ovaj zahtev (šifarnik pravila dana na formi Turnusi).';
                RAISERROR(@msg, 16, 1);
            END
            SELECT @n = COUNT(*) FROM @V WHERE Prio = @prio;
            IF @n > 1
            BEGIN
                SET @msg = N'Za zahtev #' + CAST(@ZahtevID AS nvarchar(12)) + N' postoji više mogućih smena (' + CAST(@n AS nvarchar(12)) +
                           N') – izaberite smenu u Saobracaju („Zahtevi zaposlenih“).';
                RAISERROR(@msg, 16, 1);
            END
            SELECT @izabran = v.PraviloDanID, @izVar = v.Varijanta, @gTip = v.Tip, @gOd = v.[Od], @gDo = v.[Do],
                   @izOpis = p.Naziv + CASE WHEN v.Varijanta IS NOT NULL THEN N' – ' + CASE WHEN v.Tip = 'N' THEN N'noćna' ELSE N'dnevna' END ELSE N'' END
            FROM @V v JOIN planiranje.OP_TurnusPraviloDan p ON p.ID = v.PraviloDanID WHERE v.Prio = @prio;
            IF @gTip IS NULL OR @gTip NOT IN ('R', 'O', 'K', 'S', 'N', 'D') RAISERROR(N'Izabrano pravilo nema dnevnu ni noćnu smenu za ovaj dan.', 16, 1);
            IF @dat = CAST(@sada AS date) AND @gOd IS NOT NULL AND @gOd <= @sada
            BEGIN
                SET @msg = N'Smena ' + LEFT(CONVERT(nvarchar(10), @dat, 104), 6) + N' ' + CONVERT(char(5), @gOd, 108) + N' bi već počela – izaberite drugi dan ili pravilo.';
                RAISERROR(@msg, 16, 1);
            END
            SET @ods = planiranje.OP_fZahtevOdsustvoDana(@zap, @dat, @gTip, @gOd, @gDo);
            SET @razlog = LEFT(N'Zahtev zaposlenog #' + CAST(@ZahtevID AS nvarchar(12)) + N': ' + LTRIM(RTRIM(@razlogZ)), 300);
            INSERT planiranje.OP_TurnusPlanDanIstorija (PlanDanID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga,
                   Izmenio, DatumIzmene, Napomena, MaticnaStanicaID, Radnja, Promenio, Promenjeno, Uloga, Odsustvo, Razlog, Forma)
            SELECT ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Izmenio, DatumIzmene, Napomena, MaticnaStanicaID,
                   N'PROMENA', @Korisnik, GETDATE(), 'R', Odsustvo, @razlog, @Izvor
            FROM planiranje.OP_TurnusPlanDan WHERE ID = @planID;
            UPDATE planiranje.OP_TurnusPlanDan SET PraviloDanID = @izabran, Varijanta = @izVar, Tip = @gTip, [Od] = @gOd, [Do] = @gDo, Status = 'P', PromenioUloga = 'R',
                   Izmenio = @Korisnik, DatumIzmene = GETDATE(), Odsustvo = @ods
            WHERE ID = @planID;
            EXEC planiranje.OP_ZahtevUskladiSmenu @planID, @Korisnik;
            SET @dana = 1;
            INSERT planiranje.OP_TurnusPlanDanZakljucan (DeSifra, Datum, ZahtevVrsta, ZahtevID, ZakljucaoDeSifra, Zakljucano)
            VALUES (@zap, @dat, 'turnus', @ZahtevID, @OdlucioDeSifra, GETDATE());
            UPDATE planiranje.Mobile_TurnusZahtev SET Status = 'O', Odlucio = @OdlucioDeSifra, OdlucioKorisnik = @Korisnik, Odluceno = SYSDATETIME(), NapomenaOdluke = @Napomena
            WHERE ID = @ZahtevID AND Status = 'C';
            IF @@ROWCOUNT <> 1 BEGIN SET @msg = N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) + N' više ne čeka. Osvežite spisak.'; RAISERROR(@msg, 16, 1); END
            SET @poruka = @opis + N' je odobren.';
        END
        ELSE
        BEGIN
            UPDATE planiranje.OP_TurnusPlanDanZakljucan SET Otkljucano = GETDATE(), OtkljucaoDeSifra = @OdlucioDeSifra
            WHERE ZahtevVrsta = 'turnus' AND ZahtevID = @ZahtevID AND Otkljucano IS NULL;
            SET @n = @@ROWCOUNT;
            IF @naknadno = 1 AND @planID IS NOT NULL
            BEGIN
                -- Dan se vraća na stanje pre odobrenja (snimak u istoriji pri odobrenju: Radnja PROMENA, Razlog „Zahtev zaposlenog #N: …“).
                IF @dat < CAST(@sada AS date) OR (@dat = CAST(@sada AS date) AND @pOd IS NOT NULL AND @pOd <= @sada)
                    RAISERROR(N'Dan je prošao ili je smena već počela – naknadno odbijanje više ne može da vrati dan.', 16, 1);
                IF @pSt = 'V' RAISERROR(N'Dan je potvrđen – prvo skinite potvrdu smene, pa ponovo odbijte.', 16, 1);
                SELECT TOP 1 @istID = ID FROM planiranje.OP_TurnusPlanDanIstorija
                WHERE PlanDanID = @planID AND Radnja = N'PROMENA' AND Razlog LIKE N'Zahtev zaposlenog #' + CAST(@ZahtevID AS nvarchar(12)) + N':%'
                ORDER BY ID DESC;
                IF @istID IS NOT NULL
                BEGIN
                    SET @razlog = LEFT(N'Naknadno odbijen zahtev zaposlenog #' + CAST(@ZahtevID AS nvarchar(12)) + N': ' + @Napomena, 300);
                    INSERT planiranje.OP_TurnusPlanDanIstorija (PlanDanID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga,
                           Izmenio, DatumIzmene, Napomena, MaticnaStanicaID, Radnja, Promenio, Promenjeno, Uloga, Odsustvo, Razlog, Forma)
                    SELECT ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Izmenio, DatumIzmene, Napomena, MaticnaStanicaID,
                           N'VRATI', @Korisnik, GETDATE(), 'P', Odsustvo, @razlog, @Izvor
                    FROM planiranje.OP_TurnusPlanDan WHERE ID = @planID;
                    UPDATE pd SET PraviloDanID = i.PraviloDanID, Varijanta = i.Varijanta, Tip = i.Tip, [Od] = i.[Od], [Do] = i.[Do],
                           Status = CASE WHEN i.Status = 'V' THEN 'P' ELSE i.Status END, PromenioUloga = i.PromenioUloga,
                           Izmenio = @Korisnik, DatumIzmene = GETDATE(),
                           Odsustvo = planiranje.OP_fZahtevOdsustvoDana(pd.DeSifra, pd.Datum, i.Tip, i.[Od], i.[Do])
                    FROM planiranje.OP_TurnusPlanDan pd JOIN planiranje.OP_TurnusPlanDanIstorija i ON i.ID = @istID
                    WHERE pd.ID = @planID;
                    EXEC planiranje.OP_ZahtevUskladiSmenu @planID, @Korisnik;
                    SET @dana = 1;
                END
            END
            UPDATE planiranje.Mobile_TurnusZahtev SET Status = 'N', Odlucio = @OdlucioDeSifra, OdlucioKorisnik = @Korisnik, Odluceno = SYSDATETIME(), NapomenaOdluke = @Napomena
            WHERE ID = @ZahtevID AND Status = CASE WHEN @naknadno = 1 THEN 'O' ELSE 'C' END;
            IF @@ROWCOUNT <> 1 BEGIN SET @msg = N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) + N' je u međuvremenu promenjen. Osvežite spisak.'; RAISERROR(@msg, 16, 1); END
            SET @poruka = CASE WHEN @naknadno = 1 THEN N'Odobreni z' + SUBSTRING(@opis, 2, 200) + N' je naknadno odbijen: ' ELSE @opis + N' je odbijen: ' END + @Napomena;
        END

        SET @poruka = LEFT(CASE WHEN @TestOznaka = 1 THEN N'[TEST] ' ELSE N'' END + @poruka, 500);
        SET @putanja = N'kp://turnus-zahtev/' + CAST(@ZahtevID AS nvarchar(12));
        EXEC dbo.InsertNotifikacije @Kreirao = @OdlucioDeSifra, @Korisnik = @zap, @Poruka = @poruka, @DatumSlanja = @sada, @Procitao = 0,
             @DatumCitanja = @sada, @VrstaObavestenja = N'TurnusOdgovor', @Putanja = @putanja, @DatumVazenja = '29000101';
        SELECT @notID = MAX(ID) FROM dbo.Notifikacije WHERE Korisnik = @zap AND VrstaObavestenja = N'TurnusOdgovor' AND Putanja = @putanja;
        UPDATE planiranje.Mobile_TurnusZahtev SET OdgovorJavljen = SYSDATETIME() WHERE ID = @ZahtevID;

        SET @msg = N'Zahtev #' + CAST(@ZahtevID AS nvarchar(12)) + N': ' + @opis +
                   CASE WHEN @Odluka = 'O' THEN N' je odobren → ' + @izOpis + N'. Dan je zaključan.'
                        WHEN @naknadno = 1 THEN N' je naknadno odbijen' + CASE WHEN @dana = 1 THEN N'; dan je vraćen na stanje pre odobrenja' ELSE N'; dan nije vraćen (nema snimka pre odobrenja – vratite ga ručno)' END +
                                                N'; otključano dana: ' + CAST(@n AS nvarchar(12)) + N'.'
                        ELSE N' je odbijen.' END +
                   N' Zaposleni je obavešten (Notifikacije ID ' + CAST(@notID AS nvarchar(12)) + N').';
        IF @tc = 0 COMMIT TRANSACTION;
        SET @OutUspeh = 1; SET @OutPoruka = @msg; SET @OutNotifikacijaID = @notID; SET @OutDanaPromenjeno = @dana;
        SELECT CAST(1 AS bit) AS Uspeh, @msg AS Poruka, @notID AS NotifikacijaID, @dana AS DanaPromenjeno;
    END TRY
    BEGIN CATCH
        SET @msg = ERROR_MESSAGE();
        IF @tc = 0 AND @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        ELSE IF @tc > 0 AND XACT_STATE() = 1 ROLLBACK TRANSACTION OdlukaTurnusa;
        SET @OutUspeh = 0; SET @OutPoruka = @msg; SET @OutNotifikacijaID = NULL; SET @OutDanaPromenjeno = 0;
        SELECT CAST(0 AS bit) AS Uspeh, @msg AS Poruka, CAST(NULL AS int) AS NotifikacijaID, 0 AS DanaPromenjeno;
    END CATCH
END
GO
IF @@TRANCOUNT = 0 SET NOEXEC ON;
GO
/* ================= Provere, proba za 298, zaključavanje postojećih test zahteva ================= */
DECLARE @Commit bit, @greske int, @n int, @m int, @msg nvarchar(1000), @poruka nvarchar(2048);
SELECT @Commit = Potvrdi FROM #Cfg;
SET @greske = 0;
BEGIN TRY
    SELECT @n = COUNT(*) FROM sys.objects WHERE schema_id = SCHEMA_ID(N'planiranje') AND name IN (N'OP_TurnusPlanDanZakljucan', N'OP_vTurnusPlanDanZakljucan',
           N'OP_fZahtevOdsustvoDana', N'OP_ZahtevUskladiSmenu', N'OP_ZahtevPrimeniOdsustvo', N'OP_OdluciZahtevOdsustva', N'OP_OdluciZahtevTurnusa');
    PRINT N'Objekata OP_080: ' + CAST(@n AS nvarchar(10)) + N' (očekivano 7).';
    IF @n <> 7 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: nisu napravljeni svi objekti.'; END

    /* ---------- Stanje 298 pre probe ---------- */
    INSERT #Stanje SELECT N'PRE', N'OP_TurnusPlanDan 298', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Datum, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Odsustvo))
    FROM planiranje.OP_TurnusPlanDan WHERE DeSifra = 298;
    INSERT #Stanje SELECT N'PRE', N'OP_Odsustvo 298', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Vrsta, [Od], [Do], Napomena)) FROM planiranje.OP_Odsustvo WHERE DeSifra = 298;
    INSERT #Stanje SELECT N'PRE', N'OP_Smena 298', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Datum, Vrsta, [Od], [Do], Izvor, PlanDanID)) FROM planiranje.OP_Smena WHERE DeSifra = 298;
    INSERT #Stanje SELECT N'PRE', N'EvidencijaZahteva 298', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Status, Odobrio, Napomena)) FROM dbo.EvidencijaZahteva WHERE Zaposleni = 298;
    INSERT #Stanje SELECT N'PRE', N'Mobile_TurnusZahtev 298', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Status, Odlucio, NapomenaOdluke)) FROM planiranje.Mobile_TurnusZahtev WHERE DeSifra = 298;
    INSERT #Stanje SELECT N'PRE', N'Notifikacije 298', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Poruka, Procitao)) FROM dbo.Notifikacije WHERE Korisnik = 298;
    INSERT #Stanje SELECT N'PRE', N'OP_TurnusPlanDanZakljucan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Otkljucano)) FROM planiranje.OP_TurnusPlanDanZakljucan;

    /* ---------- Proba (tačka čuvanja, samo 298, odluka 131; sve se vraća) ----------
       Dan probe: prvi dan plana 298 od sutra koji je dnevna smena generatora (D, G, P), bez odsustva i bez zaključavanja. */
    DECLARE @dan date, @plan int, @tip0 char(1), @od0 datetime, @ods0 char(2), @ez int, @tz int;
    DECLARE @u bit, @p nvarchar(1000), @nid int, @dp int, @t nvarchar(4), @smena int;
    SELECT TOP 1 @dan = pd.Datum, @plan = pd.ID, @tip0 = pd.Tip, @od0 = pd.[Od], @ods0 = pd.Odsustvo
    FROM planiranje.OP_TurnusPlanDan pd
    WHERE pd.DeSifra = 298 AND pd.Datum > CAST(GETDATE() AS date) AND pd.Tip = 'D' AND pd.[Od] IS NOT NULL AND pd.PromenioUloga = 'G' AND pd.Status = 'P' AND pd.Odsustvo IS NULL
      AND NOT EXISTS (SELECT 1 FROM planiranje.OP_vOdsustvoPlan v WHERE v.DeSifra = 298 AND v.[Od] <= pd.Datum AND v.[Do] >= pd.Datum)
    ORDER BY pd.Datum;
    IF @dan IS NULL OR NOT EXISTS (SELECT 1 FROM dbo.Delavci WHERE DeSifra = 298 AND DeOdobrava = 131)
    BEGIN
        SET @greske = @greske + 1;
        PRINT N'GREŠKA: nema dana za probu (298, dnevna smena generatora od sutra) ili 131 nije nadređeni 298.';
    END
    ELSE
    BEGIN
        PRINT N'Dan probe: ' + CONVERT(nvarchar(10), @dan, 104) + N'. (plan ID ' + CAST(@plan AS nvarchar(12)) + N').';
        SAVE TRANSACTION ProbaOP080;
        INSERT dbo.EvidencijaZahteva (Zaposleni, DatumOd, DatumDo, Status, Odobrio, Napomena, VrstaZahtevaID, DatumZahteva)
        VALUES (298, @dan, @dan, 0, NULL, N'[TEST] OP_080 proba', 1, GETDATE());
        SET @ez = SCOPE_IDENTITY();
        INSERT planiranje.Mobile_ZahtevOdsustvaObavestenje (ZahtevID, DeSifra, Nadredjeni, ZahtevRezultat, Kreirano, Kreirao)
        VALUES (@ez, 298, 131, N'javljeno', SYSDATETIME(), N'OP_080 proba');

        -- P1 odobrenje odsustva
        EXEC planiranje.OP_OdluciZahtevOdsustva @ZahtevID = @ez, @Odluka = 2, @OdlucioDeSifra = 131, @Napomena = NULL, @Izvor = N'Saobracaj', @Korisnik = N'OP_080 proba', @TestOznaka = 1, @OutUspeh = @u OUTPUT, @OutPoruka = @p OUTPUT, @OutNotifikacijaID = @nid OUTPUT, @OutDanaPromenjeno = @dp OUTPUT;
        SELECT @n = COUNT(*) FROM planiranje.OP_Odsustvo WHERE DeSifra = 298 AND Napomena = N'Zahtev #' + CAST(@ez AS nvarchar(12)) AND Vrsta = N'SLOBODAN';
        SELECT @m = COUNT(*) FROM planiranje.OP_vTurnusPlanDanZakljucan WHERE DeSifra = 298 AND Datum = @dan AND ZahtevVrsta = 'odsustvo' AND ZahtevID = @ez;
        SELECT @smena = COUNT(*) FROM planiranje.OP_Smena WHERE DeSifra = 298 AND Datum = @dan AND Izvor = N'TURNUS';
        SET @poruka = N'P1 odobrenje odsustva #' + CAST(@ez AS nvarchar(12)) + N': Uspeh ' + CAST(@u AS nvarchar(1)) + N', dana ' + CAST(@dp AS nvarchar(5)) + N', red ' + CAST(@n AS nvarchar(5)) +
              N', zaključano ' + CAST(@m AS nvarchar(5)) + N', plan ' + ISNULL((SELECT Odsustvo FROM planiranje.OP_TurnusPlanDan WHERE ID = @plan), N'–') +
              N', TURNUS smena ' + CAST(@smena AS nvarchar(5)) + N', obaveštenje ' + ISNULL(CAST(@nid AS nvarchar(12)), N'–') + N' „' + ISNULL((SELECT Poruka FROM dbo.Notifikacije WHERE ID = @nid), N'') + N'“ | ' + ISNULL(@p, N'');
        PRINT ISNULL(@poruka, N'(prazno)');
        IF @u <> 1 OR @dp <> 1 OR @n <> 1 OR @m <> 1 OR @smena <> 0 OR (SELECT Odsustvo FROM planiranje.OP_TurnusPlanDan WHERE ID = @plan) <> 'SD'
           OR @nid IS NULL OR (SELECT Poruka FROM dbo.Notifikacije WHERE ID = @nid) NOT LIKE N'[[]TEST] Zahtev za slobodan dan % je odobren.'
           OR (SELECT Status FROM dbo.EvidencijaZahteva WHERE ID = @ez) <> 2
        BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: P1.'; END

        -- P2 korisnik koji nije nadređeni (298 odlučuje o svom zahtevu)
        EXEC planiranje.OP_OdluciZahtevOdsustva @ZahtevID = @ez, @Odluka = 1, @OdlucioDeSifra = 298, @Napomena = N'[TEST] OP_080 proba', @Izvor = N'Mobilna', @Korisnik = N'OP_080 proba', @TestOznaka = 1, @OutUspeh = @u OUTPUT, @OutPoruka = @p OUTPUT, @OutNotifikacijaID = @nid OUTPUT, @OutDanaPromenjeno = @dp OUTPUT;
        SET @poruka = N'P2 odluka 298 (nije nadređeni): Uspeh ' + CAST(@u AS nvarchar(1)) + N' | ' + ISNULL(@p, N'');
        PRINT ISNULL(@poruka, N'(prazno)');
        IF @u <> 0 OR @p <> N'Niste nadređeni ovom zaposlenom.' OR (SELECT Status FROM dbo.EvidencijaZahteva WHERE ID = @ez) <> 2
        BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: P2.'; END

        -- P3 naknadno odbijanje odsustva
        EXEC planiranje.OP_OdluciZahtevOdsustva @ZahtevID = @ez, @Odluka = 1, @OdlucioDeSifra = 131, @Napomena = N'[TEST] OP_080 proba - potreban na smeni', @Izvor = N'Web', @Korisnik = N'OP_080 proba', @TestOznaka = 1, @OutUspeh = @u OUTPUT, @OutPoruka = @p OUTPUT, @OutNotifikacijaID = @nid OUTPUT, @OutDanaPromenjeno = @dp OUTPUT;
        SELECT @n = COUNT(*) FROM planiranje.OP_Odsustvo WHERE DeSifra = 298 AND Napomena = N'Zahtev #' + CAST(@ez AS nvarchar(12));
        SELECT @m = COUNT(*) FROM planiranje.OP_vTurnusPlanDanZakljucan WHERE DeSifra = 298 AND Datum = @dan;
        SELECT @smena = COUNT(*) FROM planiranje.OP_Smena WHERE DeSifra = 298 AND Datum = @dan AND Izvor = N'TURNUS' AND PlanDanID = @plan;
        SET @poruka = N'P3 naknadno odbijanje: Uspeh ' + CAST(@u AS nvarchar(1)) + N', dana ' + CAST(@dp AS nvarchar(5)) + N', red ' + CAST(@n AS nvarchar(5)) + N', zaključano ' + CAST(@m AS nvarchar(5)) +
              N', plan ' + ISNULL((SELECT CAST(Odsustvo AS nvarchar(20)) FROM planiranje.OP_TurnusPlanDan WHERE ID = @plan), N'bez odsustva') + N', TURNUS smena ' + CAST(@smena AS nvarchar(5)) +
              N', obaveštenje „' + ISNULL((SELECT Poruka FROM dbo.Notifikacije WHERE ID = @nid), N'') + N'“ | ' + ISNULL(@p, N'');
        PRINT ISNULL(@poruka, N'(prazno)');
        IF @u <> 1 OR @dp <> 1 OR @n <> 0 OR @m <> 0 OR @smena <> 1 OR (SELECT Odsustvo FROM planiranje.OP_TurnusPlanDan WHERE ID = @plan) IS NOT NULL
           OR (SELECT Poruka FROM dbo.Notifikacije WHERE ID = @nid) NOT LIKE N'[[]TEST] Odobreni zahtev za slobodan dan % je naknadno odbijen: %'
           OR (SELECT Status FROM dbo.EvidencijaZahteva WHERE ID = @ez) <> 1
           OR NOT EXISTS (SELECT 1 FROM planiranje.OP_OdsustvoIstorija WHERE Radnja = N'BRISANJE' AND Napomena = N'Zahtev #' + CAST(@ez AS nvarchar(12)))
        BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: P3.'; END

        -- P4 odobrenje izmene smene (D → N) na isti dan
        INSERT planiranje.Mobile_TurnusZahtev (DeSifra, Datum, TrenutniPlanDanID, TrenutniTip, TrenutnoOd, TrazeniTip, Razlog, Status, Primalac, PrimalacIzvor, Kreirano, Kreirao)
        VALUES (298, @dan, @plan, @tip0, @od0, 'N', N'[TEST] OP_080 proba izmene smene', 'C', 131, 'nadredjeni', SYSDATETIME(), N'OP_080 proba');
        SET @tz = SCOPE_IDENTITY();
        EXEC planiranje.OP_OdluciZahtevTurnusa @ZahtevID = @tz, @Odluka = 'O', @OdlucioDeSifra = 131, @Napomena = NULL, @Izvor = N'Mobilna', @Korisnik = N'OP_080 proba', @TestOznaka = 1, @OutUspeh = @u OUTPUT, @OutPoruka = @p OUTPUT, @OutNotifikacijaID = @nid OUTPUT, @OutDanaPromenjeno = @dp OUTPUT;
        SELECT @m = COUNT(*) FROM planiranje.OP_vTurnusPlanDanZakljucan WHERE DeSifra = 298 AND Datum = @dan AND ZahtevVrsta = 'turnus' AND ZahtevID = @tz;
        SELECT @smena = COUNT(*) FROM planiranje.OP_Smena WHERE DeSifra = 298 AND Datum = @dan AND Izvor = N'TURNUS' AND Vrsta = N'NOCNA';
        SET @poruka = N'P4 odobrenje izmene smene #' + CAST(@tz AS nvarchar(12)) + N': Uspeh ' + CAST(@u AS nvarchar(1)) + N', plan ' +
              ISNULL((SELECT Tip + N' ' + CONVERT(char(5), [Od], 108) + N' uloga ' + PromenioUloga FROM planiranje.OP_TurnusPlanDan WHERE ID = @plan), N'–') +
              N', zaključano ' + CAST(@m AS nvarchar(5)) + N', noćna u OP_Smena ' + CAST(@smena AS nvarchar(5)) + N', obaveštenje „' + ISNULL((SELECT Poruka FROM dbo.Notifikacije WHERE ID = @nid), N'') + N'“ | ' + ISNULL(@p, N'');
        PRINT ISNULL(@poruka, N'(prazno)');
        IF @u <> 1 OR @dp <> 1 OR @m <> 1 OR @smena <> 1 OR (SELECT Tip FROM planiranje.OP_TurnusPlanDan WHERE ID = @plan) <> 'N'
           OR (SELECT PromenioUloga FROM planiranje.OP_TurnusPlanDan WHERE ID = @plan) <> 'R' OR (SELECT Status FROM planiranje.Mobile_TurnusZahtev WHERE ID = @tz) <> 'O'
           OR (SELECT Poruka FROM dbo.Notifikacije WHERE ID = @nid) NOT LIKE N'[[]TEST] Zahtev za % (dnevna → noćna) je odobren.'
        BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: P4.'; END

        -- P5 odobrenje odsustva na dan zaključan izmenom smene
        INSERT dbo.EvidencijaZahteva (Zaposleni, DatumOd, DatumDo, Status, Odobrio, Napomena, VrstaZahtevaID, DatumZahteva)
        VALUES (298, @dan, @dan, 0, NULL, N'[TEST] OP_080 proba 2', 1, GETDATE());
        SET @ez = SCOPE_IDENTITY();
        EXEC planiranje.OP_OdluciZahtevOdsustva @ZahtevID = @ez, @Odluka = 2, @OdlucioDeSifra = 131, @Izvor = N'Saobracaj', @Korisnik = N'OP_080 proba', @TestOznaka = 1, @OutUspeh = @u OUTPUT, @OutPoruka = @p OUTPUT, @OutNotifikacijaID = @nid OUTPUT, @OutDanaPromenjeno = @dp OUTPUT;
        SET @poruka = N'P5 odsustvo na zaključan dan: Uspeh ' + CAST(@u AS nvarchar(1)) + N' | ' + ISNULL(@p, N'');
        PRINT ISNULL(@poruka, N'(prazno)');
        IF @u <> 0 OR @p NOT LIKE N'%Dan je zaključan: odobren zahtev #' + CAST(@tz AS nvarchar(12)) + N' (nadređeni %). Menja se samo naknadnim odbijanjem zahteva.'
           OR (SELECT Status FROM dbo.EvidencijaZahteva WHERE ID = @ez) <> 0
        BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: P5.'; END

        -- P6 naknadno odbijanje izmene smene
        EXEC planiranje.OP_OdluciZahtevTurnusa @ZahtevID = @tz, @Odluka = 'N', @OdlucioDeSifra = 131, @Napomena = N'[TEST] OP_080 proba - nocne su popunjene', @Izvor = N'Web', @Korisnik = N'OP_080 proba', @TestOznaka = 1, @OutUspeh = @u OUTPUT, @OutPoruka = @p OUTPUT, @OutNotifikacijaID = @nid OUTPUT, @OutDanaPromenjeno = @dp OUTPUT;
        SELECT @m = COUNT(*) FROM planiranje.OP_vTurnusPlanDanZakljucan WHERE DeSifra = 298 AND Datum = @dan;
        SELECT @smena = COUNT(*) FROM planiranje.OP_Smena WHERE DeSifra = 298 AND Datum = @dan AND Izvor = N'TURNUS' AND Vrsta = N'DNEVNA' AND [Od] = @od0;
        SET @poruka = N'P6 naknadno odbijanje izmene smene: Uspeh ' + CAST(@u AS nvarchar(1)) + N', plan ' +
              ISNULL((SELECT Tip + N' ' + CONVERT(char(5), [Od], 108) + N' uloga ' + PromenioUloga FROM planiranje.OP_TurnusPlanDan WHERE ID = @plan), N'–') +
              N', zaključano ' + CAST(@m AS nvarchar(5)) + N', dnevna u OP_Smena ' + CAST(@smena AS nvarchar(5)) + N', obaveštenje „' + ISNULL((SELECT Poruka FROM dbo.Notifikacije WHERE ID = @nid), N'') + N'“ | ' + ISNULL(@p, N'');
        PRINT ISNULL(@poruka, N'(prazno)');
        IF @u <> 1 OR @dp <> 1 OR @m <> 0 OR @smena <> 1 OR (SELECT Tip FROM planiranje.OP_TurnusPlanDan WHERE ID = @plan) <> @tip0
           OR (SELECT PromenioUloga FROM planiranje.OP_TurnusPlanDan WHERE ID = @plan) <> 'G' OR (SELECT [Od] FROM planiranje.OP_TurnusPlanDan WHERE ID = @plan) <> @od0
           OR (SELECT Status FROM planiranje.Mobile_TurnusZahtev WHERE ID = @tz) <> 'N'
           OR (SELECT Poruka FROM dbo.Notifikacije WHERE ID = @nid) NOT LIKE N'[[]TEST] Odobreni zahtev za % (dnevna → noćna) je naknadno odbijen: %'
        BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: P6.'; END

        ROLLBACK TRANSACTION ProbaOP080;
        PRINT N'Probni redovi vraćeni (tačka čuvanja ProbaOP080).';
    END

    /* ---------- Stanje 298 posle probe = pre ---------- */
    INSERT #Stanje SELECT N'POSLE', N'OP_TurnusPlanDan 298', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Datum, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Odsustvo))
    FROM planiranje.OP_TurnusPlanDan WHERE DeSifra = 298;
    INSERT #Stanje SELECT N'POSLE', N'OP_Odsustvo 298', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Vrsta, [Od], [Do], Napomena)) FROM planiranje.OP_Odsustvo WHERE DeSifra = 298;
    INSERT #Stanje SELECT N'POSLE', N'OP_Smena 298', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Datum, Vrsta, [Od], [Do], Izvor, PlanDanID)) FROM planiranje.OP_Smena WHERE DeSifra = 298;
    INSERT #Stanje SELECT N'POSLE', N'EvidencijaZahteva 298', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Status, Odobrio, Napomena)) FROM dbo.EvidencijaZahteva WHERE Zaposleni = 298;
    INSERT #Stanje SELECT N'POSLE', N'Mobile_TurnusZahtev 298', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Status, Odlucio, NapomenaOdluke)) FROM planiranje.Mobile_TurnusZahtev WHERE DeSifra = 298;
    INSERT #Stanje SELECT N'POSLE', N'Notifikacije 298', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, Poruka, Procitao)) FROM dbo.Notifikacije WHERE Korisnik = 298;
    INSERT #Stanje SELECT N'POSLE', N'OP_TurnusPlanDanZakljucan', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(ID, DeSifra, Datum, Otkljucano)) FROM planiranje.OP_TurnusPlanDanZakljucan;
    SELECT @n = COUNT(*) FROM #Stanje a JOIN #Stanje p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela
    WHERE a.Faza = N'POSLE' AND (ISNULL(a.Redova, -1) <> ISNULL(p.Redova, -1) OR ISNULL(a.Kontrola, -1) <> ISNULL(p.Kontrola, -1));
    SELECT a.Tabela, p.Redova AS Pre, a.Redova AS Posle, CASE WHEN ISNULL(p.Kontrola, -1) = ISNULL(a.Kontrola, -1) THEN N'isti' ELSE N'RAZLIČIT' END AS KontrolniZbir
    FROM #Stanje a LEFT JOIN #Stanje p ON p.Faza = N'PRE' AND p.Tabela = a.Tabela WHERE a.Faza = N'POSLE' ORDER BY a.Tabela;
    IF @n > 0 BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: stanje 298 posle probe nije isto kao pre (' + CAST(@n AS nvarchar(10)) + N' tabela).'; END
    ELSE PRINT N'Stanje 298 posle probe je isto kao pre (plan, odsustva, smene, zahtevi, obaveštenja, zaključani dani).';

    /* ---------- Zaključavanje postojećih odobrenih test zahteva (samo 298) ---------- */
    DECLARE @Z TABLE (Vrsta varchar(10) NOT NULL, ZahtevID int NOT NULL, [Od] date NOT NULL, [Do] date NOT NULL, Odlucio int NOT NULL);
    INSERT @Z SELECT 'odsustvo', ID, CAST(DatumOd AS date), CAST(DatumDo AS date), Odobrio FROM dbo.EvidencijaZahteva
    WHERE ID IN (6382, 6386, 6387) AND Zaposleni = 298 AND Status = 2 AND Odobrio IS NOT NULL;
    INSERT @Z SELECT 'turnus', ID, Datum, Datum, Odlucio FROM planiranje.Mobile_TurnusZahtev
    WHERE DeSifra = 298 AND Status = 'O' AND Odlucio IS NOT NULL;
    SELECT Vrsta, ZahtevID, [Od], [Do], Odlucio FROM @Z ORDER BY Vrsta, ZahtevID;
    INSERT planiranje.OP_TurnusPlanDanZakljucan (DeSifra, Datum, ZahtevVrsta, ZahtevID, ZakljucaoDeSifra, Zakljucano)
    SELECT 298, DATEADD(day, n.number, z.[Od]), z.Vrsta, z.ZahtevID, z.Odlucio, GETDATE()
    FROM @Z z JOIN master.dbo.spt_values n ON n.type = 'P' AND n.number BETWEEN 0 AND DATEDIFF(day, z.[Od], z.[Do])
    WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_TurnusPlanDanZakljucan x WHERE x.DeSifra = 298 AND x.Datum = DATEADD(day, n.number, z.[Od]) AND x.Otkljucano IS NULL);
    SET @n = @@ROWCOUNT;
    SELECT @m = COUNT(*) FROM planiranje.OP_TurnusPlanDanZakljucan WHERE DeSifra = 298 AND Otkljucano IS NULL;
    PRINT N'Zaključano dana test zahteva 298: upisano ' + CAST(@n AS nvarchar(10)) + N', aktivno ' + CAST(@m AS nvarchar(10)) + N' (očekivano 7).';
    IF @m <> 7 OR (SELECT COUNT(*) FROM planiranje.OP_TurnusPlanDanZakljucan WHERE DeSifra <> 298) <> 0
    BEGIN SET @greske = @greske + 1; PRINT N'GREŠKA: zaključavanje test zahteva (očekivano 7 dana, samo 298).'; END
    SELECT ID, DeSifra, Datum, ZahtevVrsta, ZahtevID, ZakljucaoDeSifra, Nadredjeni, Poruka FROM planiranje.OP_vTurnusPlanDanZakljucan ORDER BY Datum;

    IF @greske > 0
    BEGIN
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        PRINT N'PROVERA PALA (' + CAST(@greske AS nvarchar(10)) + N' grešaka) – ROLLBACK. Ništa nije upisano.';
    END
    ELSE IF @Commit = 1
    BEGIN
        COMMIT TRANSACTION;
        PRINT N'COMMIT – OP_080 upisana.';
    END
    ELSE
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT N'PROBA – ROLLBACK (provera prošla). Za upis pokrenuti sa -Potvrdi (red INSERT #Cfg VALUES (1)).';
    END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    SET @poruka = N'OP_080 prekinuta, ROLLBACK: ' + ERROR_MESSAGE();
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
IF OBJECT_ID(N'planiranje.OP_OdluciZahtevOdsustva', N'P') IS NULL PRINT N'Stanje posle skripte: procedure OP_080 NE postoje (proba ili greška – ništa nije upisano).';
ELSE PRINT N'Stanje posle skripte: procedure OP_080 postoje.';
GO
