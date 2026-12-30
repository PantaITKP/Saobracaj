-- Zavrsne ispravke 30.12.2026, C (PROMPT_zavrsne_ispravke_30.12.md, tacka 1). Menja samo semu planiranje; generisano iz stanja od 30.12.2026. u 00:10.
-- 8868: stanica Marl-Huls (r10 i r12 originala, UID 5723: 80 / 103911; kontrolna cifra 1 tacna; ista sifra u dbo.Stanice ID 1510 i na listu UID 4070). Nova stanica u OP_Stanice, pa uputna odlaska.
-- Dolazak: tara 23 prazna kola iz Wagenliste u "exSDEE17 - Frachtbrief.pdf" (UID 4070, str. 2), zbir 753,050 t. Vracanje stanice: obrisati red OP_Stanice sa IzvorniID = 1510 posle vracanja UputnaID.
-- Rezervne kopije: planiranje.bkp_386_C_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 30.12.2026', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_386_C_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_386_C_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (8868);
IF OBJECT_ID('planiranje.bkp_386_C_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_386_C_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (8868);
IF OBJECT_ID('planiranje.bkp_386_C_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_386_C_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (8868));
IF OBJECT_ID('planiranje.bkp_386_C_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_386_C_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (8868);
IF OBJECT_ID('planiranje.bkp_386_C_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_386_C_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (8868);
IF OBJECT_ID('planiranje.bkp_386_C_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_386_C_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (8868) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (8868)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, OMBroj1, RIDBroj2, OMBroj2, UputnaID, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (8868);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (8868) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; oznaka najave mora biti ista
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 8868 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-29 23:29:45') INSERT @Greske VALUES (N'8868: stanje je promenjeno posle pripreme ili ima najavu');

DECLARE @St int;
SELECT @St = ID FROM planiranje.OP_Stanice WHERE IzvorniID = 1510;
IF @St IS NULL AND EXISTS (SELECT 1 FROM planiranje.OP_Stanice WHERE REPLACE(REPLACE(ISNULL(Kod, N''), N' ', N''), N'-', N'') = N'80103911') INSERT @Greske VALUES (N'sifra 80 103911 vec postoji');
INSERT planiranje.OP_Stanice (Naziv, Kod, Drzava, Granicna, Aktivna, Izvor, IzvorniID, Kreirano, Kreirao)
SELECT N'Marl-H' + NCHAR(252) + N'ls', N'80 103911', N'DE', 0, 1, N'RUCNO', 1510, SYSDATETIME(), @V WHERE @St IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'OP_Stanice: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
SET @St = SCOPE_IDENTITY();
UPDATE planiranje.tmpJobs SET UputnaID = @St, Izmenio = @V, Izmenjeno = SYSDATETIME() WHERE ID = 8868 AND UputnaID = 405;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'uputna 8868: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'UputnaID', N'405', CONVERT(nvarchar(10), @St), 63810, 'ISPRAVKA', @V + N': uputna odlaska Marl-Huls (r10, r12, UID 5723)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = CONVERT(nvarchar(10), @St), DokumentID = 63810, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'UputnaID' AND RucnoIzmenjeno = 0;
UPDATE s SET Tara = x.Tara
FROM planiranje.tmpTeretnicaStavke s JOIN (VALUES
  (N'37847818142-3', 32.540),
  (N'37847818132-4', 33.280),
  (N'37847813729-2', 33.380),
  (N'37847814833-1', 33.215),
  (N'37847814835-6', 32.850),
  (N'37847814857-0', 32.945),
  (N'37847814858-8', 32.935),
  (N'37847818001-1', 32.970),
  (N'37847818023-5', 32.865),
  (N'37847818028-4', 32.880),
  (N'37847818031-8', 32.840),
  (N'37847818448-4', 32.495),
  (N'33807818133-0', 32.690),
  (N'33807819220-4', 32.495),
  (N'33807819227-9', 32.260),
  (N'37847818130-8', 33.120),
  (N'37847814834-9', 32.570),
  (N'37847814854-7', 32.520),
  (N'37847814859-6', 32.865),
  (N'37847818435-1', 32.215),
  (N'37847818440-1', 32.350),
  (N'37847818442-7', 32.400),
  (N'37847818445-0', 32.370)) x(BrojKola, Tara) ON x.BrojKola = s.BrojKola
WHERE s.BrojTeretnice = 7225 AND ISNULL(s.Tara, 0) = 0 AND ISNULL(s.Neto, 0) = 0;
SET @n = @@ROWCOUNT; IF @n <> 23 INSERT @Greske VALUES (N'tara 7225: ' + CONVERT(nvarchar(10), @n) + N' umesto 23');
UPDATE planiranje.tmpTeretnica SET Izmenjeno = SYSDATETIME() WHERE ID = 7225;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, 7225, N'Tara', N'0', N'753.050', 45880, 'ISPRAVKA', @V + N': tara po kolima iz Wagenliste (UID 4070)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobs SET Tara1 = 753.050, Bruto1 = 753.050, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 8868;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 8868: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'Tara1', NULL, N'753.050', 45880, 'ISPRAVKA', @V + N': tara 23 prazna kola iz Wagenliste (UID 4070)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'753.050', DokumentID = 45880, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'Bruto1', NULL, N'753.050', 45880, 'ISPRAVKA', @V + N': tara 23 prazna kola iz Wagenliste (UID 4070)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'753.050', DokumentID = 45880, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'Bruto1' AND RucnoIzmenjeno = 0;

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE ID = 7225 AND JobID = 8868 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 8868: teretnica 7225 nije aktivna');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 8868 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 8868: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 7225 AND RB BETWEEN 1 AND 23), -1) <> 23 INSERT @Greske VALUES (N'provera – 7225: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 7225), -1) <> 23 INSERT @Greske VALUES (N'provera – 7225: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 7225), -1) <> 23 INSERT @Greske VALUES (N'provera – 7225: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 7225), -1) <> 0 INSERT @Greske VALUES (N'provera – 7225: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 7225), -1) <> 753.05 INSERT @Greske VALUES (N'provera – 7225: zbir Tara');
IF ISNULL((SELECT ISNULL(SUM(Duzina), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 7225), -1) <> 414 INSERT @Greske VALUES (N'provera – 7225: zbir Duzina');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 8868 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 8868: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10736 AND RB BETWEEN 1 AND 23), -1) <> 23 INSERT @Greske VALUES (N'provera – 10736: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10736), -1) <> 23 INSERT @Greske VALUES (N'provera – 10736: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10736), -1) <> 23 INSERT @Greske VALUES (N'provera – 10736: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10736), -1) <> 1027.25 INSERT @Greske VALUES (N'provera – 10736: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10736), -1) <> 753.035 INSERT @Greske VALUES (N'provera – 10736: zbir Tara');
IF ISNULL((SELECT ISNULL(SUM(Duzina), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10736), -1) <> 414 INSERT @Greske VALUES (N'provera – 10736: zbir Duzina');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8868 AND Tara1 = 753.05), -1) <> 1 INSERT @Greske VALUES (N'provera – 8868: Tara1 nije 753.05');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8868 AND Bruto1 = 753.05), -1) <> 1 INSERT @Greske VALUES (N'provera – 8868: Bruto1 nije 753.05');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8868 AND Bruto2 = 1780.285), -1) <> 1 INSERT @Greske VALUES (N'provera – 8868: Bruto2 nije 1780.285');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8868 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 8868: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8868 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 8868: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs j JOIN planiranje.OP_Stanice s ON s.ID = j.UputnaID WHERE j.ID = 8868 AND s.Kod = N'80 103911' AND s.Drzava = N'DE' AND UNICODE(SUBSTRING(s.Naziv, 7, 1)) = 252), -1) <> 1 INSERT @Greske VALUES (N'provera – 8868: uputna nije Marl-Huls');
IF ISNULL((SELECT COUNT(*) FROM planiranje.OP_Stanice WHERE IzvorniID = 1510), -1) <> 1 INSERT @Greske VALUES (N'provera – Marl-Huls nije tacno jedna');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, OMBroj1, RIDBroj2, OMBroj2, UputnaID, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (8868);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (8868) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
