/* OP_044_Lead.sql: Lead (do 30.11.2026 „predponuda“) sa tekstom mejla i podacima zaglavlja Tražnje kupca (PKU) u Largu.
   PREDLOG_LEAD_TRAZNJA_PONUDA.md, odeljak 3.2 (u predlogu „OP_043_Lead“; broj 043 je zauzet razdvajanjem puno-prazno).
   Idempotentna, nivo kompatibilnosti 80. Pokreće se posle OP_043. Tabele OP_Ponuda* se ne preimenuju.

   - planiranje.OP_Ponuda: TekstMaila (Tekst 3 Tražnje i Ponude), KontaktOsoba, ReferentSifra, MestoTroska, Modul,
     UsloviIsporukeSifra, PrimalacID (prazno = platilac), LargoTraznjaStPov (broj Tražnje posle upisa).
   - planiranje.OP_PonudaStavka: LargoPkPPovZap (ključ stavke Tražnje posle upisa).
   - OP_Parametri: PONUDA_LARGO_TRAZNJA_UPIS = 0. Probni upis uvek pravi Tražnju i Ponudu; stvarni upis Tražnje važi tek kad je
     ovaj prekidač 1 (posle provere na ponudi 9508 i kopiji baze). Dok je 0, stvarni upis radi kao do sada: samo Ponuda.
   - Broj u pogledu OP_vPonudaStavka je „L-0001“: pravi ga OP_043; ako je OP_043 puštena pre 30.11.2026, pustiti je ponovo. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF COL_LENGTH(N'planiranje.OP_Ponuda', N'TekstMaila') IS NULL           ALTER TABLE planiranje.OP_Ponuda ADD TekstMaila nvarchar(max) NULL;
IF COL_LENGTH(N'planiranje.OP_Ponuda', N'KontaktOsoba') IS NULL         ALTER TABLE planiranje.OP_Ponuda ADD KontaktOsoba nvarchar(35) NULL;
IF COL_LENGTH(N'planiranje.OP_Ponuda', N'ReferentSifra') IS NULL        ALTER TABLE planiranje.OP_Ponuda ADD ReferentSifra int NULL;
IF COL_LENGTH(N'planiranje.OP_Ponuda', N'MestoTroska') IS NULL          ALTER TABLE planiranje.OP_Ponuda ADD MestoTroska nvarchar(8) NULL;
IF COL_LENGTH(N'planiranje.OP_Ponuda', N'Modul') IS NULL                ALTER TABLE planiranje.OP_Ponuda ADD Modul nvarchar(10) NULL;
IF COL_LENGTH(N'planiranje.OP_Ponuda', N'UsloviIsporukeSifra') IS NULL  ALTER TABLE planiranje.OP_Ponuda ADD UsloviIsporukeSifra smallint NULL;
IF COL_LENGTH(N'planiranje.OP_Ponuda', N'PrimalacID') IS NULL           ALTER TABLE planiranje.OP_Ponuda ADD PrimalacID int NULL;
IF COL_LENGTH(N'planiranje.OP_Ponuda', N'LargoTraznjaStPov') IS NULL    ALTER TABLE planiranje.OP_Ponuda ADD LargoTraznjaStPov int NULL;
IF COL_LENGTH(N'planiranje.OP_PonudaStavka', N'LargoPkPPovZap') IS NULL ALTER TABLE planiranje.OP_PonudaStavka ADD LargoPkPPovZap int NULL;
GO

IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri WHERE Kljuc = N'PONUDA_LARGO_TRAZNJA_UPIS')
    INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, VaziOd, Izvor, Opis)
    VALUES (N'PONUDA_LARGO_TRAZNJA_UPIS', 0, NULL, '20000101', N'RUCNO',
            N'Leadovi: 1 = stvarni upis pravi i Tražnju kupca (PovKupcev) uz Ponudu; 0 = Tražnja samo u probnom upisu, stvarni upis samo Ponuda');
GO

SELECT N'Kolone Leada (OP_044)' AS Provera, c.name AS Kolona, t.name AS Tip
FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id
WHERE (c.object_id = OBJECT_ID(N'planiranje.OP_Ponuda') AND c.name IN (N'TekstMaila', N'KontaktOsoba', N'ReferentSifra', N'MestoTroska', N'Modul', N'UsloviIsporukeSifra', N'PrimalacID', N'LargoTraznjaStPov'))
   OR (c.object_id = OBJECT_ID(N'planiranje.OP_PonudaStavka') AND c.name = N'LargoPkPPovZap')
ORDER BY c.object_id, c.column_id;

SELECT N'Prekidači upisa u Largo' AS Provera, Kljuc, Vrednost, VaziOd FROM planiranje.OP_Parametri
WHERE Kljuc IN (N'PONUDA_LARGO_UPIS', N'PONUDA_LARGO_TRAZNJA_UPIS') ORDER BY Kljuc;
GO

PRINT N'OP_044 završena.';
GO

/* Poništavanje (ručno, po potrebi):
ALTER TABLE planiranje.OP_Ponuda DROP COLUMN TekstMaila, KontaktOsoba, ReferentSifra, MestoTroska, Modul, UsloviIsporukeSifra, PrimalacID, LargoTraznjaStPov;
ALTER TABLE planiranje.OP_PonudaStavka DROP COLUMN LargoPkPPovZap;
DELETE planiranje.OP_Parametri WHERE Kljuc = N'PONUDA_LARGO_TRAZNJA_UPIS';
*/
