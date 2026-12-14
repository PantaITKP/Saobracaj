/* =====================================================================
   OP_074_FakturaIzPorudzbine.sql
   Faktura iz stavke porudžbenice i iz Joba (docs/FAKTURA_IZ_PORUDZBINE.md, 12.12.2026).

   - planiranje.OP_JobFaktura: koji Job (pravac) je na kojoj Largo fakturi; jedan aktivan red po Jobu i pravcu
     (filtrirani jedinstveni indeks, Storno = 0).
   - planiranje.OP_vJobZaFakturisanje: Jobovi (bez otkazanih) po pravcu, sa stavkom porudžbenice i razlogom zašto se
     ne mogu fakturisati (Razlog NULL = može).
   - Parametri u planiranje.OP_Parametri (isti oblik kao OP_073):
       FAKTURA_LARGO_UPIS = 0   0 = samo probni upis (transakcija se poništava), 1 = stvarni upis posle probe i potvrde;
       FAKTURA_KOL_JM_<JM>      kako se količina računa iz Joba: 1 po Jobu, 2 broj kola, 3 bruto (t), 4 sati manevre.
   - Forma frmOPFakture (Prodaja / Ponude / Fakture) u dbo.Forme, sa pravima koja grupe imaju na frmOPPonude (kao OP_073).
   - U dbo menja samo dbo.Forme i dbo.GrupeForme, i samo dodaje redove. Može da se pokrene više puta.
   - Pokreće se ručno (na radnoj bazi pokreće korisnik), posle OP_035, OP_043 i OP_073. Poništavanje je na dnu.
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
-- Filtrirani indeks traži ove opcije (aplikacija ih postavlja u Db.Open).
SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET ANSI_WARNINGS ON; SET ARITHABORT ON; SET CONCAT_NULL_YIELDS_NULL ON; SET QUOTED_IDENTIFIER ON; SET NUMERIC_ROUNDABORT OFF;

IF NOT EXISTS (SELECT 1 FROM dbo.Forme WHERE RTRIM(Code) = N'frmOPPonude')
BEGIN
    RAISERROR(N'Forma frmOPPonude nije upisana (OP_035_FormePonude.sql). Ništa nije upisano.', 16, 1);
    SET NOEXEC ON;   -- ostatak skripte se ne izvršava
END
IF COL_LENGTH(N'planiranje.OP_PonudaStavka', N'RazdvojeniPravac') IS NULL
BEGIN
    RAISERROR(N'Nema kolone OP_PonudaStavka.RazdvojeniPravac (OP_043_PonudaRazdvoji.sql). Ništa nije upisano.', 16, 1);
    SET NOEXEC ON;   -- ostatak skripte se ne izvršava
END
GO

BEGIN TRANSACTION;

IF OBJECT_ID(N'planiranje.OP_JobFaktura') IS NULL
BEGIN
    CREATE TABLE planiranje.OP_JobFaktura
    (
        ID          int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OP_JobFaktura PRIMARY KEY,
        JobID       int            NOT NULL,          -- planiranje.OP_Jobs.ID (= ID najave)
        Pravac      tinyint        NOT NULL CONSTRAINT CK_OP_JobFaktura_Pravac CHECK (Pravac IN (1, 2)),
        FaStFak     int            NOT NULL,          -- dbo.Faktura.FaStFak
        FaPFakZap   int            NOT NULL,          -- dbo.FakturaPostav.FaPFakZap
        NaPNarZap   int            NOT NULL,          -- dbo.NarociloPostav.NaPNarZap
        Kolicina    decimal(15,4)  NOT NULL,
        Kreirao     nvarchar(100)  NOT NULL,
        Kreirano    datetime2(0)   NOT NULL CONSTRAINT DF_OP_JobFaktura_Kreirano DEFAULT (SYSDATETIME()),
        Storno      bit            NOT NULL CONSTRAINT DF_OP_JobFaktura_Storno DEFAULT (0),
        StornoVreme datetime2(0)   NULL
    );
    PRINT N'Tabela planiranje.OP_JobFaktura napravljena.';
END

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_OP_JobFaktura_Aktivan' AND object_id = OBJECT_ID(N'planiranje.OP_JobFaktura'))
    CREATE UNIQUE INDEX UX_OP_JobFaktura_Aktivan ON planiranje.OP_JobFaktura (JobID, Pravac) WHERE Storno = 'FALSE';   -- konstanta tipa bit (0 je int, a filtrirani indeks ne pretvara kolonu)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OP_JobFaktura_Faktura' AND object_id = OBJECT_ID(N'planiranje.OP_JobFaktura'))
    CREATE INDEX IX_OP_JobFaktura_Faktura ON planiranje.OP_JobFaktura (FaStFak);

-- Parametri: prekidač stvarnog upisa (počinje kao 0) i količina po jedinici mere.
DECLARE @Par TABLE (Kljuc nvarchar(100) NOT NULL, Vrednost decimal(18,4) NOT NULL, Opis nvarchar(400) NOT NULL);
INSERT @Par (Kljuc, Vrednost, Opis) VALUES
    (N'FAKTURA_LARGO_UPIS', 0, N'Fakture: 1 = dozvoljen stvarni upis u Largo (dbo.Faktura, dbo.FakturaPostav), 0 = samo probni upis sa poništavanjem'),
    (N'FAKTURA_KOL_JM_VOZ', 1, N'Fakture iz Joba, JM VOZ: 1 = 1 po Jobu (po pravcu kod razdvojene stavke), 2 = broj kola, 3 = bruto t, 4 = sati manevre'),
    (N'FAKTURA_KOL_JM_VAG', 2, N'Fakture iz Joba, JM VAG: 1 = 1 po Jobu, 2 = broj kola, 3 = bruto t, 4 = sati manevre'),
    (N'FAKTURA_KOL_JM_T',   3, N'Fakture iz Joba, JM T: 1 = 1 po Jobu, 2 = broj kola, 3 = bruto t, 4 = sati manevre'),
    (N'FAKTURA_KOL_JM_SAT', 4, N'Fakture iz Joba, JM SAT: 1 = 1 po Jobu, 2 = broj kola, 3 = bruto t, 4 = sati manevre');
INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, VaziOd, Izvor, Opis)
SELECT p.Kljuc, p.Vrednost, NULL, '20000101', N'RUCNO', p.Opis
FROM @Par p
WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri x WHERE x.Kljuc = p.Kljuc);
PRINT N'Novih parametara: ' + CAST(@@ROWCOUNT AS nvarchar(10));

-- Forma i prava (kao OP_073): zaključavanje sprečava da dva upisa dobiju isti IdForme.
DECLARE @MaxId int, @IdUzora int;
SELECT @MaxId = ISNULL(MAX(IdForme), 0) FROM dbo.Forme WITH (TABLOCKX, HOLDLOCK);
IF NOT EXISTS (SELECT 1 FROM dbo.Forme WHERE RTRIM(Code) = N'frmOPFakture')
BEGIN
    INSERT dbo.Forme (IdForme, Naziv, Code) VALUES (@MaxId + 1, N'Prodaja - Fakture', N'frmOPFakture');
    PRINT N'Forma frmOPFakture upisana.';
END
SELECT @IdUzora = IdForme FROM dbo.Forme WHERE RTRIM(Code) = N'frmOPPonude';
INSERT dbo.GrupeForme (IdGrupe, IdForme, Upis, Izmena, Brisanje)
SELECT u.IdGrupe, f.IdForme, u.Upis, u.Izmena, u.Brisanje
FROM dbo.GrupeForme u
CROSS JOIN dbo.Forme f
WHERE u.IdForme = @IdUzora
  AND RTRIM(f.Code) = N'frmOPFakture'
  AND NOT EXISTS (SELECT 1 FROM dbo.GrupeForme g WHERE g.IdGrupe = u.IdGrupe AND g.IdForme = f.IdForme);
PRINT N'Novih prava: ' + CAST(@@ROWCOUNT AS nvarchar(10));

COMMIT TRANSACTION;
GO

IF OBJECT_ID(N'planiranje.OP_vJobZaFakturisanje') IS NOT NULL DROP VIEW planiranje.OP_vJobZaFakturisanje;
GO

/* Jedan red po Jobu, pravcu i stavci porudžbenice (kad ih je više za istu stavku ponude, jednu bira aplikacija:
   važeća porudžbenica, pa poslednja potvrđena). Pravci kao JobOP: sa stanicom 2 posao ima dva pravca.
   „Fakturisan“ je Job sa redom bez storna čija stavka još postoji u Largu na fakturi koja nije stornirana. */
CREATE VIEW planiranje.OP_vJobZaFakturisanje AS
SELECT  j.ID AS JobID, pr.Pravac, j.PlatilacID, j.Status, j.ETD,
        CASE pr.Pravac WHEN 1 THEN j.Stanica1ID ELSE j.Stanica2ID END AS StanicaOdID,
        CASE pr.Pravac WHEN 1 THEN ISNULL(j.Stanica2ID, j.Stanica3ID) ELSE j.Stanica3ID END AS StanicaDoID,
        CASE pr.Pravac WHEN 1 THEN j.NHM1 ELSE j.NHM2 END AS NHM,
        CASE pr.Pravac WHEN 1 THEN j.Bruto1 ELSE j.Bruto2 END AS BrutoT,
        CASE pr.Pravac WHEN 1 THEN j.Neto1 ELSE j.Neto2 END AS NetoT,
        CASE pr.Pravac WHEN 1 THEN j.BrojKola1 ELSE j.BrojKola2 END AS BrojKola,
        CASE WHEN j.Stanica2ID IS NULL THEN 1 ELSE 2 END AS BrojPravaca,
        pj.PonudaStavkaID, ps.LargoPonPPonZap, ps.RazdvojeniPravac,
        np.NaPNarZap, np.NaPStNar, np.NaPStPos, np.NaPSifra, RTRIM(np.NaPNaziv) AS NaPNaziv, RTRIM(np.NaPEM) AS NaPEM, np.NaPCenaEM,
        np.NaPKolNar, np.NaPKolOdpr, RTRIM(n.NaStatus) AS NaStatus, RTRIM(n.NaModul) AS NaModul, RTRIM(n.NaValutaCene) AS NaValutaCene,
        jf.FaStFak AS VecNaFakturi,
        CASE WHEN j.Status <> 7                 THEN N'status nije Predato'
             WHEN pj.ID IS NULL                 THEN N'nema stavke ponude'
             WHEN ps.LargoPonPPonZap IS NULL    THEN N'stavka ponude nije upisana u Largo'
             WHEN ps.RazdvojeniPravac IS NOT NULL AND ps.RazdvojeniPravac <> pr.Pravac
                                                THEN N'stavka ponude je za drugi pravac'
             WHEN np.NaPNarZap IS NULL          THEN N'ponuda nema porudžbenicu'
             WHEN RTRIM(n.NaStatus) <> 'PO'     THEN N'porudžbenica nije potvrđena (' + RTRIM(n.NaStatus) + N')'
             WHEN jf.ID IS NOT NULL             THEN N'već fakturisan (faktura ' + CAST(jf.FaStFak AS nvarchar(12)) + N')'
        END AS Razlog
FROM    planiranje.OP_Jobs j
JOIN    (SELECT 1 AS Pravac UNION ALL SELECT 2) pr
          ON pr.Pravac = 1 OR j.Stanica2ID IS NOT NULL
LEFT JOIN planiranje.OP_PonudaJob pj    ON pj.JobID = j.ID
LEFT JOIN planiranje.OP_PonudaStavka ps ON ps.ID = pj.PonudaStavkaID
LEFT JOIN dbo.NarociloPostav np         ON RTRIM(np.NaPVrstDokRef) = 'PON'
                                       AND np.NaPDokZap = ps.LargoPonPPonZap
                                       AND RTRIM(ISNULL(np.NaPStatus, '')) <> 'ST'
LEFT JOIN dbo.Narocilo n                ON n.NaStNar = np.NaPStNar
LEFT JOIN planiranje.OP_JobFaktura jf   ON jf.JobID = j.ID AND jf.Pravac = pr.Pravac AND jf.Storno = 0
                                       AND EXISTS (SELECT 1 FROM dbo.FakturaPostav fp JOIN dbo.Faktura f ON f.FaStFak = fp.FaPStFak
                                                   WHERE fp.FaPFakZap = jf.FaPFakZap AND RTRIM(ISNULL(f.FaStatus, '')) <> 'ST')
WHERE   j.Status <> 8;   -- otkazani se ne prikazuju
GO

-- Provera: forma, prava, parametri i pogled.
SELECT x.IdForme, RTRIM(x.Code) AS Code, g.IdGrupe, g.Upis, g.Izmena, g.Brisanje
FROM dbo.Forme x JOIN dbo.GrupeForme g ON g.IdForme = x.IdForme
WHERE RTRIM(x.Code) = N'frmOPFakture' ORDER BY g.IdGrupe;
SELECT Kljuc, Vrednost, VaziOd FROM planiranje.OP_Parametri WHERE Kljuc LIKE N'FAKTURA[_]%' ORDER BY Kljuc;
SELECT ISNULL(Razlog, N'(može se fakturisati)') AS Razlog, COUNT(*) AS Redova FROM planiranje.OP_vJobZaFakturisanje GROUP BY Razlog;
GO

/* Uključenje stvarnog upisa (tek posle probnog upisa na radnoj bazi i pisanog odobrenja korisnika):

UPDATE planiranje.OP_Parametri SET Vrednost = 1 WHERE Kljuc = N'FAKTURA_LARGO_UPIS';
*/

/* Poništavanje (ručno, po potrebi; OP_JobFaktura se briše samo ako je prazna ili posle provere):

DROP VIEW planiranje.OP_vJobZaFakturisanje;
DROP TABLE planiranje.OP_JobFaktura;
DELETE planiranje.OP_Parametri WHERE Kljuc = N'FAKTURA_LARGO_UPIS' OR Kljuc LIKE N'FAKTURA[_]KOL[_]JM[_]%';
DELETE g FROM dbo.GrupeForme g JOIN dbo.Forme f ON f.IdForme = g.IdForme WHERE RTRIM(f.Code) = N'frmOPFakture';
DELETE dbo.Forme WHERE RTRIM(Code) = N'frmOPFakture';
*/

SET NOEXEC OFF;
GO
