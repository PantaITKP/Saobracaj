/* =====================================================================
   OP_940_tmp_NT.sql – NT1 (22.12.2026): kontrola dokumenata za NT (faktura ↔ EX ↔ NT ↔ TCD)
   Samo NOVE tabele u šemi planiranje; postojeće tabele se ne menjaju. Ništa u dbo.
     planiranje.tmpNTPosiljka   – pošiljka (jedinica / kola / voz u jednom prevozu), status poređenja, pregled, predlog JobID
     planiranje.tmpNTDokument   – pročitan dokument pošiljke (EX, faktura, NT, TCD, Ladeliste, CMR, otpremnica, mail)
     planiranje.tmpNTStavka     – stavke dokumenta (naimenovanja EX-a, redovi fakture)
     planiranje.tmpNTPoredjenje – redovi poređenja (boje) – računa ih agent, forma samo prikazuje
   Veze: tmpNTDokument.DokumentID → planiranje.tmpDokument.ID i tmpNTPosiljka.JobID → planiranje.tmpJobs.ID su BEZ FK
   (kao tmpDokument.JobID): brisanje probnih redova tmpDokument (Izvor Provera/Alat) ne sme da padne na FK (R-L497).
   Prava: svc_cimprovera dobija SELECT/INSERT/UPDATE/DELETE na tmpNT* (obrazac OP_913), ako korisnik baze postoji.
   SQL Server 2008 R2 (compat 80): bez JSON / STRING_AGG / TRY_CONVERT / IIF. DDL kroz EXEC (jedna serija, jedna transakcija).
   Ponovljivo pokretanje: postojeća tabela/indeks se preskače.
   Pokretanje (laptop, Konekcija.dpapi):
     powershell -ExecutionPolicy Bypass -File Saobracaj\Planiranje\SQL\Pokreni-OpSql.ps1 -Fajl Saobracaj\Planiranje\SQL\OP_940_tmp_NT.sql           (proba, ROLLBACK)
     powershell -ExecutionPolicy Bypass -File Saobracaj\Planiranje\SQL\Pokreni-OpSql.ps1 -Fajl Saobracaj\Planiranje\SQL\OP_940_tmp_NT.sql -Potvrdi  (COMMIT)
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON;   -- compat 80: filtrirani indeksi (DDL kroz EXEC posle ovog reda)
IF OBJECT_ID('tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
CREATE TABLE #Cfg (Potvrdi bit NOT NULL);
INSERT #Cfg VALUES (0); -- POTVRDI
DECLARE @Potvrdi bit;
SELECT @Potvrdi = Potvrdi FROM #Cfg;

BEGIN TRANSACTION;

IF OBJECT_ID(N'planiranje.tmpNTPosiljka', N'U') IS NULL
EXEC(N'CREATE TABLE planiranje.tmpNTPosiljka
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpNTPosiljka PRIMARY KEY,
    Kljuc               nvarchar(200)  NOT NULL,          -- POZ:0246/612/0174/001 | JED:LKWA9038921|ID:1846 | MRN:<sortiran skup>
    Jedinica            nvarchar(50)   NULL,              -- tovarna jedinica (LKWA9038921) ili kola (338027440142)
    Tablica             nvarchar(50)   NULL,              -- registarska oznaka (HROM3892)
    Pozicija            nvarchar(30)   NULL,              -- pozicija LKW Walter-a
    OznakaVoza          nvarchar(30)   NULL,              -- HER-SAD 95
    IDNajave            int            NULL,              -- „Zahtev za NT ID 1846“ (1846; posao ima NajavaID1 = 261846)
    JobID               int            NULL,              -- predlog / ručna veza sa planiranje.tmpJobs.ID (bez FK)
    JobRucno            bit            NOT NULL CONSTRAINT DF_tmpNTPosiljka_JobRucno DEFAULT (0),
    JobKandidati        nvarchar(200)  NULL,              -- kandidati kada veza nije jednoznačna
    Posiljalac          nvarchar(200)  NULL,
    Primalac            nvarchar(200)  NULL,
    PolaznaIspostava    varchar(8)     NULL,
    OdredisnaIspostava  varchar(8)     NULL,
    BrojEX              int            NOT NULL CONSTRAINT DF_tmpNTPosiljka_BrojEX DEFAULT (0),
    BrojFaktura         int            NOT NULL CONSTRAINT DF_tmpNTPosiljka_BrojFaktura DEFAULT (0),
    Status              varchar(20)    NOT NULL CONSTRAINT DF_tmpNTPosiljka_Status DEFAULT (''CEKA_DOKUMENTA''),
    StanjeNT            varchar(10)    NOT NULL CONSTRAINT DF_tmpNTPosiljka_StanjeNT DEFAULT (''CEKA_NT''),
    LRN                 varchar(30)    NULL,
    MRN                 varchar(30)    NULL,
    BrojCrvenih         int            NOT NULL CONSTRAINT DF_tmpNTPosiljka_Crvenih DEFAULT (0),
    BrojZutih           int            NOT NULL CONSTRAINT DF_tmpNTPosiljka_Zutih DEFAULT (0),
    OtisakCrvenih       varchar(64)    NULL,              -- heš skupa crvenih redova (INTERNO „Razlika“ samo kada se promeni)
    Pregledao           nvarchar(100)  NULL,
    Pregledano          datetime2(0)   NULL,
    NapomenaPregleda    nvarchar(1000) NULL,
    PromenjenoPoslePregleda bit        NOT NULL CONSTRAINT DF_tmpNTPosiljka_Promenjeno DEFAULT (0),
    Izvor               varchar(20)    NOT NULL CONSTRAINT DF_tmpNTPosiljka_Izvor DEFAULT (''Agent''),  -- Agent | Arhiva | Provera
    Kreirano            datetime2(0)   NOT NULL CONSTRAINT DF_tmpNTPosiljka_Kreirano DEFAULT (SYSDATETIME()),
    Izmenjeno           datetime2(0)   NOT NULL CONSTRAINT DF_tmpNTPosiljka_Izmenjeno DEFAULT (SYSDATETIME()),
    CONSTRAINT CK_tmpNTPosiljka_Status CHECK (Status IN (''RAZLIKA'',''PROVERITI'',''SLAZE_SE'',''CEKA_DOKUMENTA'')),
    CONSTRAINT CK_tmpNTPosiljka_StanjeNT CHECK (StanjeNT IN (''CEKA_NT'',''LRN'',''MRN''))
)');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.tmpNTPosiljka') AND name = N'UX_tmpNTPosiljka_Kljuc')
    EXEC(N'CREATE UNIQUE INDEX UX_tmpNTPosiljka_Kljuc ON planiranje.tmpNTPosiljka (Kljuc)');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.tmpNTPosiljka') AND name = N'IX_tmpNTPosiljka_Job')
    EXEC(N'CREATE INDEX IX_tmpNTPosiljka_Job ON planiranje.tmpNTPosiljka (JobID) WHERE JobID IS NOT NULL');

IF OBJECT_ID(N'planiranje.tmpNTDokument', N'U') IS NULL
EXEC(N'CREATE TABLE planiranje.tmpNTDokument
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpNTDokument PRIMARY KEY,
    PosiljkaID          int            NOT NULL CONSTRAINT FK_tmpNTDokument_Posiljka REFERENCES planiranje.tmpNTPosiljka (ID),
    DokumentID          int            NULL,              -- planiranje.tmpDokument.ID istog fajla (po hešu), bez FK
    Vrsta               varchar(12)    NOT NULL,          -- EX | FAKTURA | NT | TCD | LADELISTE | CMR | OTPREMNICA | T1 | MAIL
    Izgled              varchar(20)    NULL,              -- SIEMENS | BILSTEIN | OBO | OPSTA | ...
    UID                 bigint         NULL,              -- mail u kome je dokument prvi put stigao
    MessageID           nvarchar(400)  NULL,
    NaslovMaila         nvarchar(500)  NULL,
    Primljeno           datetime2(0)   NULL,
    ImeFajla            nvarchar(400)  NULL,
    HashFajla           varchar(64)    NULL,              -- SHA-256 fajla (isti fajl u više mailova = isti dokument)
    StranaOd            int            NOT NULL CONSTRAINT DF_tmpNTDokument_StranaOd DEFAULT (0),
    StranaDo            int            NOT NULL CONSTRAINT DF_tmpNTDokument_StranaDo DEFAULT (0),
    Broj                nvarchar(60)   NULL,              -- broj fakture / TCD / Ladeliste / otpremnice
    MRN                 varchar(30)    NULL,
    MRNIspravljenOcr    bit            NOT NULL CONSTRAINT DF_tmpNTDokument_MrnOcr DEFAULT (0),
    LRN                 varchar(30)    NULL,
    UCR                 nvarchar(60)   NULL,
    Otpremnica          nvarchar(60)   NULL,
    Datum               date           NULL,
    Bruto               decimal(18,3)  NULL,              -- kg
    Neto                decimal(18,3)  NULL,              -- kg
    Koleta              int            NULL,
    Iznos               decimal(18,2)  NULL,
    Valuta              char(3)        NULL,
    BrojNaimenovanja    int            NULL,
    Posiljalac          nvarchar(200)  NULL,
    Primalac            nvarchar(200)  NULL,
    Jedinica            nvarchar(50)   NULL,
    Tablica             nvarchar(50)   NULL,
    Pozicija            nvarchar(30)   NULL,
    OznakaVoza          nvarchar(30)   NULL,
    IDNajave            int            NULL,
    PolaznaIspostava    varchar(8)     NULL,              -- NT 17 03 / EX 17 02
    OdredisnaIspostava  varchar(8)     NULL,              -- NT 17 05 / mail „make an NT for“
    IzlaznaIspostava    varchar(8)     NULL,              -- EX 17 01
    Fakture             nvarchar(1000) NULL,              -- NT 12 03 N380 / EX [N380], odvojeno sa „;“
    MrnSpisak           nvarchar(1000) NULL,              -- Ladeliste: MRN-ovi pošiljki
    Tarifa              varchar(10)    NULL,              -- NT 18 09 (6 cifara)
    StavkePotpune       bit            NULL,              -- zbir stavki = ukupno na istom dokumentu
    NacinCitanja        varchar(10)    NOT NULL CONSTRAINT DF_tmpNTDokument_Nacin DEFAULT (''TEKST''),  -- TEKST | OCR | API
    Pouzdanost          decimal(5,3)   NULL,
    Napomena            nvarchar(1000) NULL,
    ObavestenjePoslato  datetime2(0)   NULL,              -- INTERNO „Unet NT“ (deo 2) – posle restarta se ne ponavlja
    Izvor               varchar(20)    NOT NULL CONSTRAINT DF_tmpNTDokument_Izvor DEFAULT (''Agent''),
    Kreirano            datetime2(0)   NOT NULL CONSTRAINT DF_tmpNTDokument_Kreirano DEFAULT (SYSDATETIME()),
    Izmenjeno           datetime2(0)   NOT NULL CONSTRAINT DF_tmpNTDokument_Izmenjeno DEFAULT (SYSDATETIME()),
    CONSTRAINT CK_tmpNTDokument_Vrsta CHECK (Vrsta IN (''EX'',''FAKTURA'',''NT'',''TCD'',''LADELISTE'',''CMR'',''OTPREMNICA'',''T1'',''MAIL'')),
    CONSTRAINT CK_tmpNTDokument_Nacin CHECK (NacinCitanja IN (''TEKST'',''OCR'',''API''))
)');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.tmpNTDokument') AND name = N'IX_tmpNTDokument_Posiljka')
    EXEC(N'CREATE INDEX IX_tmpNTDokument_Posiljka ON planiranje.tmpNTDokument (PosiljkaID)');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.tmpNTDokument') AND name = N'UX_tmpNTDokument_Fajl')
    EXEC(N'CREATE UNIQUE INDEX UX_tmpNTDokument_Fajl ON planiranje.tmpNTDokument (PosiljkaID, HashFajla, StranaOd) WHERE HashFajla IS NOT NULL');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.tmpNTDokument') AND name = N'IX_tmpNTDokument_LRN')
    EXEC(N'CREATE INDEX IX_tmpNTDokument_LRN ON planiranje.tmpNTDokument (LRN) WHERE LRN IS NOT NULL');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.tmpNTDokument') AND name = N'IX_tmpNTDokument_MRN')
    EXEC(N'CREATE INDEX IX_tmpNTDokument_MRN ON planiranje.tmpNTDokument (MRN) WHERE MRN IS NOT NULL');

IF OBJECT_ID(N'planiranje.tmpNTStavka', N'U') IS NULL
EXEC(N'CREATE TABLE planiranje.tmpNTStavka
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpNTStavka PRIMARY KEY,
    NTDokumentID        int            NOT NULL CONSTRAINT FK_tmpNTStavka_Dokument REFERENCES planiranje.tmpNTDokument (ID),
    RB                  int            NOT NULL,
    Tarifa              varchar(10)    NULL,
    Poreklo             varchar(10)    NULL,              -- ISO (DE, CN), „EU“ za CE/EU, prazno = nije upisano
    Neto                decimal(18,3)  NULL,
    Bruto               decimal(18,3)  NULL,
    Iznos               decimal(18,2)  NULL,
    Opis                nvarchar(300)  NULL,
    BrojFakture         nvarchar(60)   NULL,
    Strana              int            NULL
)');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.tmpNTStavka') AND name = N'IX_tmpNTStavka_Dokument')
    EXEC(N'CREATE INDEX IX_tmpNTStavka_Dokument ON planiranje.tmpNTStavka (NTDokumentID)');

IF OBJECT_ID(N'planiranje.tmpNTPoredjenje', N'U') IS NULL
EXEC(N'CREATE TABLE planiranje.tmpNTPoredjenje
(
    ID                  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_tmpNTPoredjenje PRIMARY KEY,
    PosiljkaID          int            NOT NULL CONSTRAINT FK_tmpNTPoredjenje_Posiljka REFERENCES planiranje.tmpNTPosiljka (ID),
    RB                  int            NOT NULL,
    Grupa               nvarchar(60)   NULL,              -- npr. „Faktura 438Q5800746682“, „Pošiljka“, „NT“
    Podatak             nvarchar(100)  NOT NULL,
    VrednostFaktura     nvarchar(300)  NULL,
    VrednostEX          nvarchar(300)  NULL,
    VrednostNT          nvarchar(300)  NULL,
    Razlika             nvarchar(100)  NULL,
    Ocena               varchar(10)    NOT NULL,          -- ZELENO | ZUTO | CRVENO | SIVO
    Razlog              nvarchar(500)  NULL,
    DokumentFaktura     int            NULL,              -- tmpNTDokument.ID
    StranaFaktura       int            NULL,
    DokumentEX          int            NULL,
    StranaEX            int            NULL,
    DokumentNT          int            NULL,
    StranaNT            int            NULL,
    CONSTRAINT CK_tmpNTPoredjenje_Ocena CHECK (Ocena IN (''ZELENO'',''ZUTO'',''CRVENO'',''SIVO''))
)');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'planiranje.tmpNTPoredjenje') AND name = N'IX_tmpNTPoredjenje_Posiljka')
    EXEC(N'CREATE INDEX IX_tmpNTPoredjenje_Posiljka ON planiranje.tmpNTPoredjenje (PosiljkaID)');

-- Prava agenta (obrazac OP_913): samo nove tmpNT* tabele; ništa u dbo.
IF DATABASE_PRINCIPAL_ID(N'svc_cimprovera') IS NOT NULL
BEGIN
    EXEC(N'GRANT SELECT, INSERT, UPDATE, DELETE ON planiranje.tmpNTPosiljka   TO [svc_cimprovera]');
    EXEC(N'GRANT SELECT, INSERT, UPDATE, DELETE ON planiranje.tmpNTDokument   TO [svc_cimprovera]');
    EXEC(N'GRANT SELECT, INSERT, UPDATE, DELETE ON planiranje.tmpNTStavka     TO [svc_cimprovera]');
    EXEC(N'GRANT SELECT, INSERT, UPDATE, DELETE ON planiranje.tmpNTPoredjenje TO [svc_cimprovera]');
    PRINT N'Prava svc_cimprovera: tmpNT* (SELECT, INSERT, UPDATE, DELETE).';
END
ELSE PRINT N'Korisnik baze svc_cimprovera ne postoji – prava nisu data.';

-- Provera: 4 tabele i 4 reda prava (ako korisnik postoji)
DECLARE @Tabela int, @Prava int;
SELECT @Tabela = COUNT(*) FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id
WHERE s.name = N'planiranje' AND t.name IN (N'tmpNTPosiljka', N'tmpNTDokument', N'tmpNTStavka', N'tmpNTPoredjenje');
SELECT @Prava = COUNT(DISTINCT p.major_id) FROM sys.database_permissions p
WHERE p.grantee_principal_id = DATABASE_PRINCIPAL_ID(N'svc_cimprovera') AND p.permission_name = 'DELETE'
  AND p.major_id IN (OBJECT_ID(N'planiranje.tmpNTPosiljka'), OBJECT_ID(N'planiranje.tmpNTDokument'), OBJECT_ID(N'planiranje.tmpNTStavka'), OBJECT_ID(N'planiranje.tmpNTPoredjenje'));
SELECT @Tabela AS Tabela, @Prava AS TabelaSaPravom;

IF @Tabela <> 4 OR (DATABASE_PRINCIPAL_ID(N'svc_cimprovera') IS NOT NULL AND @Prava <> 4)
BEGIN
    ROLLBACK TRANSACTION;
    PRINT N'PROVERA PALA – ROLLBACK.';
END
ELSE IF @Potvrdi = 1
BEGIN
    COMMIT TRANSACTION;
    PRINT N'UPISANO (COMMIT).';
END
ELSE
BEGIN
    ROLLBACK TRANSACTION;
    PRINT N'PROBA – ROLLBACK (provera prošla).';
END
