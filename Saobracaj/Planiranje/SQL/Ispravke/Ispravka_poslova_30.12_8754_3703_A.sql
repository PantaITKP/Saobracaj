-- Ispravka 8754 i 3703, 30.12.2026, A (PROMPT_8754_i_3703_30.12.md, tacka 3). Menja samo semu planiranje; generisano iz stanja od 30.12.2026. u 08:39.
-- Dolazak: 21 kola umesto 42. "LIST Z MRN.pdf" (UID 5909) i "doc00427920261219012736.pdf" (UID 4538, 5909) su isti list: r62 51 074401 3129 011296, 21 kola, 776.410,8 kg.
-- Teretnica iz spiska uz tovarni list (Wagenliste, "doc00427920261219012736.pdf", str. 3, ista r62) redom 1-21: neto 776,410, tara 493,500, bruto 1.269,910 t (DOPUNA_8754_30.12.md).
-- Duzina (21 x 19,90 = 417,90 m) i serije kola su iz "r7.pdf" (UID 5909), koji je sastav voza samo do Petrovica u Karvine.
-- Zapis lista TL 315281 (LIST Z MRN.pdf) se brise: dva zapisa istog lista u grupi 1 agent bi pri sledecem mailu ponovo sabrao (42 kola). Ostaje zapis 246312.
-- Rezervne kopije: planiranje.bkp_387_A_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 30.12.2026', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_387_A_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_387_A_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (8754);
IF OBJECT_ID('planiranje.bkp_387_A_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_387_A_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (8754);
IF OBJECT_ID('planiranje.bkp_387_A_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_387_A_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (8754));
IF OBJECT_ID('planiranje.bkp_387_A_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_387_A_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (8754);
IF OBJECT_ID('planiranje.bkp_387_A_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_387_A_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (8754);
IF OBJECT_ID('planiranje.bkp_387_A_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_387_A_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (8754) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (8754)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, OMBroj1, RIDBroj2, OMBroj2, UputnaID, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (8754);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (8754) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; oznaka najave mora biti ista
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 8754 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-30 01:59:09') INSERT @Greske VALUES (N'8754: stanje je promenjeno posle pripreme ili ima najavu');

DELETE FROM planiranje.tmpJobsPolje WHERE ID = 315281 AND JobID = 8754 AND TeretnicaID IS NULL AND Kolona LIKE N'TL:%' AND RucnoIzmenjeno = 0;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'TL 8754: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WITH (UPDLOCK, HOLDLOCK) WHERE JobID = 8754) INSERT @Greske VALUES (N'8754 vec ima teretnicu');
DECLARE @T int;
INSERT planiranje.tmpTeretnica (JobID, StanicaOd, StanicaDo, Prijemna, Predajna, Korisnik, Prevozna, Carinska, rb, Napomena, DokumentID, Verzija, KljucSpiska, Kreirano, Grupa, Izvor, Zamenjena)
VALUES (8754, 329, 61, 1, 0, N'CimProvera', 0, 0, 0, @V + N': Wagenliste uz tovarni list, doc00427920261219012736.pdf str. 3 (UID 4538, 5909)', 53449, 1, N'r62:51-074401-3129-011296#20261230', SYSDATETIME(), 1, 'Agent', 0);
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 8754: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
SET @T = SCOPE_IDENTITY();
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, RucKoc, Izvozna, Uvozna, NamernaGreska, Popisana, DokumentID, Izvor)
SELECT RB, @T, BrojKola, Serija, 4, 19.900, Tara, Neto, 0, 0, 0, 0, N'7302', 329, 61, 0, 445, 61, 0, 0, 53449, 'Agent' FROM (VALUES
  (1, N'33513922057-8', N'Regs', 23.000, 36.407),
  (2, N'33513922076-8', N'Regs', 23.700, 36.408),
  (3, N'33513922082-6', N'Regs', 22.200, 36.407),
  (4, N'33513922015-6', N'Regs', 25.200, 36.408),
  (5, N'33513922065-1', N'Regs', 23.900, 36.407),
  (6, N'33513922100-6', N'Regs', 22.300, 36.408),
  (7, N'33513922062-8', N'Regs', 23.600, 36.407),
  (8, N'33513922072-7', N'Regs', 23.400, 37.255),
  (9, N'33513922068-5', N'Regs', 22.800, 37.254),
  (10, N'33513922044-6', N'Regs', 23.000, 37.254),
  (11, N'33513922029-7', N'Regs', 22.300, 37.254),
  (12, N'33513922024-8', N'Regs', 22.300, 37.254),
  (13, N'33513922023-0', N'Regs', 23.600, 37.254),
  (14, N'33513922006-5', N'Regs', 23.500, 37.254),
  (15, N'33513557055-4', N'Rgs', 23.800, 37.254),
  (16, N'33513922030-5', N'Regs', 23.500, 37.254),
  (17, N'33513922064-4', N'Regs', 24.500, 37.254),
  (18, N'33513922036-2', N'Regs', 25.400, 37.255),
  (19, N'33513922046-1', N'Regs', 24.400, 37.254),
  (20, N'33513922106-3', N'Regs', 24.300, 37.254),
  (21, N'33513922026-3', N'Regs', 22.800, 37.254)) x(RB, BrojKola, Serija, Tara, Neto);
SET @n = @@ROWCOUNT; IF @n <> 21 INSERT @Greske VALUES (N'stavke 8754: ' + CONVERT(nvarchar(10), @n) + N' umesto 21');
UPDATE planiranje.tmpDokument SET TeretnicaID = @T, Grupa = 1 WHERE ID = 53449 AND JobID = 8754 AND TeretnicaID IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'dokument Wagenliste: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8754, @T, N'Stavke', NULL, N'21', 53449, 'ISPRAVKA', @V + N': teretnica iz Wagenliste uz tovarni list, str. 3; LIST Z MRN.pdf je isti list kao doc00427920261219012736.pdf', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobs SET BrojKola1 = 21, Neto1 = 776.410, Tara1 = 493.500, Bruto1 = 1269.910, Duzina1 = 417.90, SerijaKola1 = N'Rg', Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 8754;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 8754: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8754, NULL, N'BrojKola1', N'42', N'21', 53449, 'ISPRAVKA', @V + N': 21 kola iz Wagenliste uz tovarni list; duzina i serija iz r7.pdf (UID 5909); oba CIM-a su isti list', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'21', DokumentID = 53449, Izmenjeno = SYSDATETIME() WHERE JobID = 8754 AND Kolona = N'BrojKola1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8754, NULL, N'Neto1', N'776.411', N'776.410', 53449, 'ISPRAVKA', @V + N': 21 kola iz Wagenliste uz tovarni list; duzina i serija iz r7.pdf (UID 5909); oba CIM-a su isti list', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'776.410', DokumentID = 53449, Izmenjeno = SYSDATETIME() WHERE JobID = 8754 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8754, NULL, N'Tara1', NULL, N'493.500', 53449, 'ISPRAVKA', @V + N': 21 kola iz Wagenliste uz tovarni list; duzina i serija iz r7.pdf (UID 5909); oba CIM-a su isti list', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'493.500', DokumentID = 53449, Izmenjeno = SYSDATETIME() WHERE JobID = 8754 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8754, NULL, N'Bruto1', NULL, N'1269.910', 53449, 'ISPRAVKA', @V + N': 21 kola iz Wagenliste uz tovarni list; duzina i serija iz r7.pdf (UID 5909); oba CIM-a su isti list', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1269.910', DokumentID = 53449, Izmenjeno = SYSDATETIME() WHERE JobID = 8754 AND Kolona = N'Bruto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8754, NULL, N'Duzina1', NULL, N'417.90', 53449, 'ISPRAVKA', @V + N': 21 kola iz Wagenliste uz tovarni list; duzina i serija iz r7.pdf (UID 5909); oba CIM-a su isti list', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'417.90', DokumentID = 53449, Izmenjeno = SYSDATETIME() WHERE JobID = 8754 AND Kolona = N'Duzina1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8754, NULL, N'SerijaKola1', N'S', N'Rg', 53449, 'ISPRAVKA', @V + N': 21 kola iz Wagenliste uz tovarni list; duzina i serija iz r7.pdf (UID 5909); oba CIM-a su isti list', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'Rg', DokumentID = 53449, Izmenjeno = SYSDATETIME() WHERE JobID = 8754 AND Kolona = N'SerijaKola1' AND RucnoIzmenjeno = 0;

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 8754), -1) <> 1 INSERT @Greske VALUES (N'provera – 8754: broj teretnica');
IF ISNULL((SELECT COUNT(DISTINCT s.BrojKola) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 8754 AND t.Grupa = 1 AND t.Zamenjena = 0 AND s.RB BETWEEN 1 AND 21), -1) <> 21 INSERT @Greske VALUES (N'provera – 8754: kola / RB');
IF ISNULL((SELECT COUNT(DISTINCT s.RB) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 8754 AND t.Grupa = 1 AND t.Zamenjena = 0), -1) <> 21 INSERT @Greske VALUES (N'provera – 8754: RB 1-21');
IF ISNULL((SELECT SUM(s.Neto) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 8754 AND t.Grupa = 1 AND t.Zamenjena = 0), -1) <> 776.41 INSERT @Greske VALUES (N'provera – 8754: zbir Neto');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8754 AND Neto1 = (SELECT SUM(s.Neto) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 8754 AND t.Grupa = 1 AND t.Zamenjena = 0)), -1) <> 1 INSERT @Greske VALUES (N'provera – 8754: posao i stavke, Neto');
IF ISNULL((SELECT SUM(s.Tara) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 8754 AND t.Grupa = 1 AND t.Zamenjena = 0), -1) <> 493.5 INSERT @Greske VALUES (N'provera – 8754: zbir Tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8754 AND Tara1 = (SELECT SUM(s.Tara) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 8754 AND t.Grupa = 1 AND t.Zamenjena = 0)), -1) <> 1 INSERT @Greske VALUES (N'provera – 8754: posao i stavke, Tara');
IF ISNULL((SELECT SUM(s.Duzina) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 8754 AND t.Grupa = 1 AND t.Zamenjena = 0), -1) <> 417.9 INSERT @Greske VALUES (N'provera – 8754: zbir Duzina');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8754 AND Duzina1 = (SELECT SUM(s.Duzina) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 8754 AND t.Grupa = 1 AND t.Zamenjena = 0)), -1) <> 1 INSERT @Greske VALUES (N'provera – 8754: posao i stavke, Duzina');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobsPolje WHERE JobID = 8754 AND TeretnicaID IS NULL AND Kolona LIKE N'TL:%'), -1) <> 1 INSERT @Greske VALUES (N'provera – 8754: zapisa lista');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8754 AND BrojKola1 = 21), -1) <> 1 INSERT @Greske VALUES (N'provera – 8754: BrojKola1 nije 21');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8754 AND Neto1 = 776.41), -1) <> 1 INSERT @Greske VALUES (N'provera – 8754: Neto1 nije 776.41');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8754 AND Tara1 = 493.5), -1) <> 1 INSERT @Greske VALUES (N'provera – 8754: Tara1 nije 493.5');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8754 AND Bruto1 = 1269.91), -1) <> 1 INSERT @Greske VALUES (N'provera – 8754: Bruto1 nije 1269.91');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8754 AND Duzina1 = 417.9), -1) <> 1 INSERT @Greske VALUES (N'provera – 8754: Duzina1 nije 417.9');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8754 AND SerijaKola1 = N'Rg'), -1) <> 1 INSERT @Greske VALUES (N'provera – 8754: SerijaKola1 nije Rg');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8754 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 8754: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8754 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 8754: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, OMBroj1, RIDBroj2, OMBroj2, UputnaID, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (8754);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (8754) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
