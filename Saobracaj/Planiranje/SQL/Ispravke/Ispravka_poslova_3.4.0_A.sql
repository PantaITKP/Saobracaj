-- Ispravka 3.4.0, odeljak A (odluke korisnika 16.12.). Menja samo šemu planiranje.
-- A2 (O5 = B, R-L504): 4050 (DOMACI Kraljevo → Valjevo) i 5816 (izvoz Valjevo → Metal Tovarna) su dva posla. Spisak izvoza (UID 3636) je preuzeo teretnicu 3969
--     posla 4050 i prebacio je u grupu 2 (istorija 99676), a teretnica je ostala na 4050. Ispravka: 3969 se vraća u grupu 1 posla 4050; 5816 dobija svoju
--     teretnicu grupe 2 – kopija 18 kola iz 3969, izvor „CIT-23 Valjevo-Metal Tovarna … VaSt041-26“ (36939); spiskovi 5816 (36925, 36939, 40117) → nova teretnica.
--     Zaglavlje 5816 (Bruto2/Tara2/BrojKola2…) već odgovara tim kolima – ne menja se.
-- A4 (O4 = B, R-L505): posao 2231 – kolo 31785300693-8 (stavka 144209, upisano 15.12. ispravkom kontrolne cifre, UID 3739) nije na listu ni u Excelu (33 kola):
--     stavka se otkačinje (Otkacena = 1, ne briše se), BrojKola2 34 → 33, Tara2 i Bruto2 umanjeni za taru kola (20,9 t), Duzina2 za dužinu kola ako postoji.
-- A14 P3 (R-L542, UID 1856): posao 3211 – r16 „RUMA (U M STARA PAZOVA}“ (OCR „}“): otpravna je stanica X = Ruma (301), kao 1730 (odluka 16.12., P3 → A);
--     Stanica2 je već 301, UtovarnoMesto2ID 324 ostaje. OtpravnaID nije ručno menjana (tmpJobsPolje 89782, RucnoIzmenjeno = 0).
-- A9 (UID 3841, R-L503): mail 3841 (02:01, ERROR) i 3910 (11:44, isti prilozi) – sadržaj je u bazi preko 3910 (dokumenti 3367, BrojPrijema 2); jedini nevezan je
--     VTK_45699_…_Rajka.pdf (42955, OSTALO) → posao 5105 (HER-SAD 93). Ponovna obrada 3841 se ne upisuje (bez duplikata).
-- A10 N21 (R-L514): događaj 13823 (OSTALO_VAZNO, bez posla) je pravna napomena potpisa – briše se (DELETE, uz bkp_340_A_tmpJobsDogadjaj).
-- F0.5: Izmenio = 'Ispravka 3.4.0' + red istorije (IZRACUNATO – CHECK još nema ISPRAVKA, OP_933).
-- Poslovi sa NajavaID i ručno menjana polja (tmpJobsPolje.RucnoIzmenjeno) se ne diraju – provera ispod (ROLLBACK).
-- Rezervne kopije: planiranje.bkp_340_A_tmpJobs, bkp_340_A_tmpTeretnica, bkp_340_A_tmpTeretnicaStavke, bkp_340_A_tmpDokument, bkp_340_A_tmpJobsPolje, bkp_340_A_tmpJobs_3211, bkp_340_A_tmpDokument_A9, bkp_340_A_tmpJobsDogadjaj.
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.4.0';

IF OBJECT_ID('planiranje.bkp_340_A_tmpJobs') IS NULL
    SELECT j.* INTO planiranje.bkp_340_A_tmpJobs FROM planiranje.tmpJobs j WHERE j.ID IN (4050, 5816, 2231, 3211);
-- bkp_340_A_tmpJobs je nastala u ranijoj probi bez 3211 – posebna kopija za 3211
IF OBJECT_ID('planiranje.bkp_340_A_tmpJobs_3211') IS NULL
    SELECT j.* INTO planiranje.bkp_340_A_tmpJobs_3211 FROM planiranje.tmpJobs j WHERE j.ID = 3211;
IF OBJECT_ID('planiranje.bkp_340_A_tmpTeretnica') IS NULL
    SELECT t.* INTO planiranje.bkp_340_A_tmpTeretnica FROM planiranje.tmpTeretnica t WHERE t.ID IN (3969, 5752);
IF OBJECT_ID('planiranje.bkp_340_A_tmpTeretnicaStavke') IS NULL
    SELECT s.* INTO planiranje.bkp_340_A_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice IN (3969, 5752);
IF OBJECT_ID('planiranje.bkp_340_A_tmpDokument') IS NULL
    SELECT d.* INTO planiranje.bkp_340_A_tmpDokument FROM planiranje.tmpDokument d WHERE d.ID IN (36925, 36939, 40117, 27238);
IF OBJECT_ID('planiranje.bkp_340_A_tmpDokument_A9') IS NULL
    SELECT d.* INTO planiranje.bkp_340_A_tmpDokument_A9 FROM planiranje.tmpDokument d WHERE d.ID = 42955;
IF OBJECT_ID('planiranje.bkp_340_A_tmpJobsDogadjaj') IS NULL
    SELECT g.* INTO planiranje.bkp_340_A_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj g WHERE g.ID = 13823;
IF OBJECT_ID('planiranje.bkp_340_A_tmpJobsPolje') IS NULL
    SELECT p.* INTO planiranje.bkp_340_A_tmpJobsPolje FROM planiranje.tmpJobsPolje p WHERE p.JobID = 3211 AND p.TeretnicaID IS NULL AND p.Kolona = 'OtpravnaID';

SELECT N'PRE' Stanje, ID, JobID, Grupa, Zamenjena, DokumentID FROM planiranje.tmpTeretnica WHERE ID IN (3969, 5752) OR JobID = 5816;
SELECT N'PRE' Stanje, ID, JobID, TeretnicaID, TipDokumenta, ImeFajla FROM planiranje.tmpDokument WHERE ID IN (36925, 36939, 40117, 27238);
SELECT N'PRE' Stanje, ID, OtpravnaID, BrojKola1, BrojKola2, Tara2, Bruto2, Duzina2, Izmenio FROM planiranje.tmpJobs WHERE ID IN (4050, 5816, 2231, 3211);

-- zaštita: NajavaID i ručna polja
DECLARE @zast int = (SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID IN (4050, 5816, 2231, 3211) AND (NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
                  + (SELECT COUNT(*) FROM planiranje.tmpJobsPolje WHERE JobID = 2231 AND RucnoIzmenjeno = 1 AND Kolona IN ('BrojKola2', 'Tara2', 'Bruto2', 'Duzina2'))
                  + (SELECT COUNT(*) FROM planiranje.tmpJobsPolje WHERE JobID = 3211 AND RucnoIzmenjeno = 1 AND Kolona = 'OtpravnaID');

BEGIN TRANSACTION;
DECLARE @n1 int, @n2 int, @n3 int, @n4 int, @n5 int, @n6 int, @n7 int, @n8 int, @n9 int, @nova int;

-- A2
UPDATE planiranje.tmpTeretnica SET Grupa = 1 WHERE ID = 3969 AND JobID = 4050 AND Grupa = 2;
SET @n1 = @@ROWCOUNT;
INSERT planiranje.tmpTeretnica (JobID, BrojTeretnice, StanicaOd, StanicaDo, StanicaPopisa, VremeOd, VremeDo, BrojLista, Prijemna, Predajna, Korisnik, Prevozna, RN, Napomena, Carinska, rb,
                                DokumentID, Verzija, KljucSpiska, KljucPosiljke, Referenca, Kreirano, Izmenjeno, Grupa, Izvor, Zamenjena)
SELECT 5816, BrojTeretnice, StanicaOd, StanicaDo, StanicaPopisa, VremeOd, VremeDo, BrojLista, Prijemna, Predajna, Korisnik, Prevozna, RN,
       N'CIT-23 Valjevo-Metal Tovarna 18 tov. P kola VaSt041-26 11.12.2026..xls (kopija kola teretnice 3969 – Ispravka 3.4.0 A2)', Carinska, rb,
       36939, 1, LEFT(ISNULL(KljucSpiska, N'teretnica3969'), 180) + N'#A2-340', NULL, N'VaSt041/26', SYSDATETIME(), SYSDATETIME(), 2, Izvor, 0
FROM planiranje.tmpTeretnica WHERE ID = 3969 AND @n1 = 1;
SET @n2 = @@ROWCOUNT; SET @nova = CASE WHEN @n2 = 1 THEN CAST(SCOPE_IDENTITY() AS int) END;
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba,
       RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska,
       OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor)
SELECT RB, @nova, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba,
       RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska,
       OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, 36939, Izvor
FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3969 AND ISNULL(Otkacena, 0) = 0 AND @nova IS NOT NULL;
SET @n3 = @@ROWCOUNT;
UPDATE planiranje.tmpDokument SET TeretnicaID = @nova WHERE ID IN (36925, 36939, 40117) AND JobID = 5816 AND TeretnicaID = 3969 AND @nova IS NOT NULL;
SET @n4 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
VALUES (4050, 3969, N'Grupa', N'2', N'1', 27238, 'IZRACUNATO', @V + N' (A2, O5): teretnica 3969 vraćena u grupu 1 – domaći posao 4050 ima samo grupu 1; izvoz 5816 je drugi posao sa svojom teretnicom', SYSDATETIME(), 'Agent'),
       (5816, @nova, NULL, NULL, CAST(@n3 AS nvarchar(10)) + N' kola', 36939, 'IZRACUNATO', @V + N' (A2, O5): nova teretnica grupe 2 – kopija kola teretnice 3969 (spisak VaSt041-26); spiskovi 5816 vezani za nju', SYSDATETIME(), 'Agent');

-- A4
DECLARE @tara decimal(18, 3), @duz decimal(18, 3);
SELECT @tara = Tara, @duz = Duzina FROM planiranje.tmpTeretnicaStavke WHERE ID = 144209 AND BrojTeretnice = 5752 AND ISNULL(Otkacena, 0) = 0;
UPDATE planiranje.tmpTeretnicaStavke SET Otkacena = 1, Primedba = LEFT(ISNULL(Primedba + N'; ', N'') + @V + N' (A4): nije na listu ni na CIT 23 (33 kola)', 200)
WHERE ID = 144209 AND BrojTeretnice = 5752 AND ISNULL(Otkacena, 0) = 0 AND @zast = 0;
SET @n5 = @@ROWCOUNT;
UPDATE planiranje.tmpJobs SET BrojKola2 = 33, Tara2 = Tara2 - @tara, Bruto2 = Bruto2 - @tara, Duzina2 = CASE WHEN Duzina2 IS NOT NULL AND @duz IS NOT NULL THEN Duzina2 - @duz ELSE Duzina2 END
WHERE ID = 2231 AND BrojKola2 = 34 AND @n5 = 1;
SET @n6 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
VALUES (2231, 5752, N'BrojKola2', N'34', N'33', 40102, 'IZRACUNATO', @V + N' (A4, O4): kolo 31785300693-8 otkačeno – list i Excel CIT 23 imaju 33 kola; tara grupe umanjena za ' + CAST(@tara AS nvarchar(20)) + N' t', SYSDATETIME(), 'Agent');

-- A14 P3
UPDATE planiranje.tmpJobs SET OtpravnaID = 301 WHERE ID = 3211 AND OtpravnaID = 324 AND @zast = 0;
SET @n7 = @@ROWCOUNT;
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'301', Rubrika = N'r16 – stanica X iz X (u.m. Y), Ispravka 3.4.0 A14', Izmenjeno = SYSDATETIME(), Izmenio = @V
WHERE JobID = 3211 AND TeretnicaID IS NULL AND Kolona = 'OtpravnaID' AND RucnoIzmenjeno = 0 AND @n7 = 1;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT 3211, NULL, N'OtpravnaID', N'324', N'301', 20774, 'IZRACUNATO', @V + N' (A14 P3): r16 „RUMA (U M STARA PAZOVA}“ – otpravna je stanica X (Ruma), kao 1730; u.m. Stara Pazova ostaje', SYSDATETIME(), 'Agent' WHERE @n7 = 1;

-- A9
UPDATE planiranje.tmpDokument SET JobID = 5105 WHERE ID = 42955 AND JobID IS NULL AND TipDokumenta = 'OSTALO' AND UID = 3910
  AND EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 5105 AND Referenca = N'HER-SAD93');
SET @n8 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT 5105, NULL, N'DokumentID', NULL, N'42955', 42955, 'IZRACUNATO', @V + N' (A9): VTK Rajka (UID 3910 = ponovljen 3841) vezan za posao HER-SAD 93', SYSDATETIME(), 'Agent' WHERE @n8 = 1;

-- A10 N21
DELETE FROM planiranje.tmpJobsDogadjaj WHERE ID = 13823 AND JobID IS NULL AND Tip = 'OSTALO_VAZNO' AND Recenica LIKE N'The sender shall not be liable%';
SET @n9 = @@ROWCOUNT;

-- F0.5
UPDATE planiranje.tmpJobs SET Izmenio = @V WHERE ID IN (4050, 5816, 2231, 3211) OR (ID = 5105 AND @n8 = 1);

-- provere
DECLARE @e1 int = (SELECT COUNT(*) FROM planiranje.tmpDokument WHERE JobID = 5816 AND TeretnicaID = 3969);
DECLARE @e2 int = (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5752 AND ISNULL(Otkacena, 0) = 0);
DECLARE @e3 int = (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 5816 AND Grupa = 2 AND ISNULL(Zamenjena, 0) = 0);
DECLARE @e4 int = (SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 2231 AND ABS(ISNULL(Bruto2, 0) - ISNULL(Neto2, 0) - ISNULL(Tara2, 0)) > 0.01);
DECLARE @e5 decimal(18, 3) = (SELECT ABS(j.Tara2 - (SELECT SUM(s.Tara) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = 5752 AND ISNULL(s.Otkacena, 0) = 0)) FROM planiranje.tmpJobs j WHERE j.ID = 2231);
SELECT N'POSLE' Stanje, @zast Zasticeno, @n1 A2_grupa3969, @n2 A2_nova, @nova NovaTeretnica, @n3 A2_stavke, @n4 A2_dok, @n5 A4_stavka, @n6 A4_posao, @n7 P3_3211, @n8 A9_dok42955, @n9 A10_dog13823, @e1 Dok5816Na3969, @e2 Aktivnih5752, @e3 Ter5816G2, @e4 Invarijanta2231, @e5 RazlikaTare2231;
SELECT N'POSLE' Stanje, ID, OtpravnaID, BrojKola1, BrojKola2, Tara2, Bruto2, Duzina2, Izmenio FROM planiranje.tmpJobs WHERE ID IN (4050, 5816, 2231, 3211);
IF @zast <> 0 OR @n1 <> 1 OR @n2 <> 1 OR @n3 <> 18 OR @n4 <> 3 OR @n5 <> 1 OR @n6 <> 1 OR @n7 <> 1 OR @n8 <> 1 OR @n9 <> 1 OR @e1 <> 0 OR @e2 <> 33 OR @e3 <> 1 OR @e4 <> 0 OR @e5 > 0.01
BEGIN ROLLBACK; RAISERROR('Provera pala – ROLLBACK.', 16, 1); RETURN; END;
IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Ishod; END ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Ishod; END
