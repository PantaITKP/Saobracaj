using System;
using System.Collections.Generic;

namespace Saobracaj.Common.NT
{
    /// <summary>
    /// NT1 (D, H): upiti forme „Kontrola dokumenata (NT)“ (frmTmpNT) i šifarnika carinskih ispostava (frmOPCarinskeIspostave).
    /// Forma menja samo planiranje.tmpNTPosiljka (pregled, veza sa poslom) i planiranje.OP_CarinskeIspostave (potvrda, odbacivanje, naziv) – nikad dbo.
    /// Probni redovi (Izvor = 'Provera') se ne prikazuju.
    /// </summary>
    public static class TmpNtUpiti
    {
        /// <summary>„d“ nije NULL kada postoje tabele OP_940 (forma bez njih prikazuje poruku i ne pada).</summary>
        public const string SqlImaTabele = "SELECT OBJECT_ID(N'planiranje.tmpNTPoredjenje', N'U') AS d";
        public const string SqlImaIspostave = "SELECT OBJECT_ID(N'planiranje.OP_CarinskeIspostave', N'U') AS d";

        public static readonly string[] Statusi = { "RAZLIKA", "PROVERITI", "CEKA_DOKUMENTA", "SLAZE_SE" };

        /// <summary>Reč uz boju (forma nikad ne prikazuje samo boju).</summary>
        public static string StatusRecima(string s)
        {
            switch (s)
            {
                case "RAZLIKA": return "RAZLIKA (crveno)";
                case "PROVERITI": return "PROVERITI (žuto)";
                case "SLAZE_SE": return "SLAŽE SE (zeleno)";
                case "CEKA_DOKUMENTA": return "ČEKA DOKUMENTA (sivo)";
                default: return s ?? "";
            }
        }

        public static string OcenaRecima(string o)
        {
            switch (o)
            {
                case "CRVENO": return "CRVENO – razlika";
                case "ZUTO": return "ŽUTO – proveriti";
                case "ZELENO": return "ZELENO – slaže se";
                case "SIVO": return "SIVO – nema podatka";
                default: return o ?? "";
            }
        }

        public static string StanjeNtRecima(string s)
        {
            switch (s)
            {
                case "CEKA_NT": return "čeka NT";
                case "LRN": return "NT (LRN)";
                case "MRN": return "NT (MRN)";
                default: return s ?? "";
            }
        }

        /// <summary>Lista pošiljki. Parametri: @Od, @Do (datum izmene), @Voz, @Status, @SamoRazlike (bit), @BezPosla (bit), @Trazi.</summary>
        public const string Lista = @"
SELECT p.ID, p.Status AS _Status, p.StanjeNT AS _StanjeNT,
       CAST(NULL AS nvarchar(40)) AS [Status], CAST(NULL AS nvarchar(20)) AS [NT],
       p.BrojCrvenih AS [Crvenih], p.BrojZutih AS [Žutih],
       p.Jedinica, p.Tablica, p.Pozicija, p.OznakaVoza AS [Voz], p.IDNajave AS [ID najave], p.JobID AS [Posao],
       CASE WHEN p.JobRucno = 1 THEN N'ručno' WHEN p.JobID IS NOT NULL THEN N'predlog' ELSE N'' END AS [Veza],
       p.Primalac, p.OdredisnaIspostava AS [Odredišna], p.LRN, p.MRN, p.BrojEX AS [EX], p.BrojFaktura AS [Faktura],
       p.Pregledao, p.Pregledano, CASE WHEN p.PromenjenoPoslePregleda = 1 THEN N'DA – promenjeno posle pregleda' ELSE N'' END AS [Posle pregleda],
       p.NapomenaPregleda AS [Napomena], p.Izvor, p.Kreirano, p.Izmenjeno
FROM planiranje.tmpNTPosiljka p
WHERE p.Izvor <> 'Provera'
  AND (@Od IS NULL OR p.Izmenjeno >= @Od)
  AND (@Do IS NULL OR p.Izmenjeno < DATEADD(day, 1, @Do))
  AND (@Voz = N'' OR p.OznakaVoza LIKE N'%' + @Voz + N'%')
  AND (@Status = '' OR p.Status = @Status)
  AND (@SamoRazlike = 0 OR @Trazi <> N'' OR @Voz <> N'' OR p.Status IN ('RAZLIKA', 'PROVERITI') OR p.PromenjenoPoslePregleda = 1)
  AND (@BezPosla = 0 OR p.JobID IS NULL)
  AND (@Trazi = N'' OR p.Jedinica LIKE N'%' + @Trazi + N'%' OR p.Tablica LIKE N'%' + @Trazi + N'%' OR p.Pozicija LIKE N'%' + @Trazi + N'%'
       OR p.LRN LIKE N'%' + @Trazi + N'%' OR p.MRN LIKE N'%' + @Trazi + N'%' OR p.Primalac LIKE N'%' + @Trazi + N'%' OR p.Kljuc LIKE N'%' + @Trazi + N'%'
       OR EXISTS (SELECT 1 FROM planiranje.tmpNTDokument d WHERE d.PosiljkaID = p.ID
                  AND (d.Broj LIKE N'%' + @Trazi + N'%' OR d.MRN LIKE N'%' + @Trazi + N'%' OR d.ImeFajla LIKE N'%' + @Trazi + N'%' OR CAST(d.UID AS varchar(20)) = @Trazi)))
ORDER BY CASE p.Status WHEN 'RAZLIKA' THEN 0 WHEN 'PROVERITI' THEN 1 WHEN 'CEKA_DOKUMENTA' THEN 2 ELSE 3 END, p.Izmenjeno DESC";

        /// <summary>v3.8.2 (BN6, tačka 29): broj pošiljki po statusu za iste filtere bez „samo razlike“ – forma iznad liste kaže koliko ih je skriveno.</summary>
        public static readonly string BrojPoStatusu = "SELECT p.Status AS s, COUNT(*) AS n" + Lista.Substring(Lista.IndexOf("\nFROM planiranje.tmpNTPosiljka p", StringComparison.Ordinal),
            Lista.IndexOf("ORDER BY", StringComparison.Ordinal) - Lista.IndexOf("\nFROM planiranje.tmpNTPosiljka p", StringComparison.Ordinal)) + "GROUP BY p.Status";

        /// <summary>Kartica „CIM NT“ (zahtev 006): broj redova liste za iste parametre kao <see cref="Lista"/>.</summary>
        public static readonly string BrojRedova = "SELECT COUNT(*) AS n" + Lista.Substring(Lista.IndexOf("\nFROM planiranje.tmpNTPosiljka p", StringComparison.Ordinal),
            Lista.IndexOf("ORDER BY", StringComparison.Ordinal) - Lista.IndexOf("\nFROM planiranje.tmpNTPosiljka p", StringComparison.Ordinal));

        /// <summary>„Prikazano 12, skriveno 9 (slaže se 6, čeka dokumenta 3)“; po statusu = broj svih pošiljki za filtere bez „samo razlike“.</summary>
        public static string TekstBroja(int prikazano, IDictionary<string, int> poStatusu)
        {
            var ukupno = 0; foreach (var n in poStatusu.Values) ukupno += n;
            var skriveno = Math.Max(0, ukupno - prikazano);
            if (skriveno == 0) return "Prikazano " + prikazano + ", ništa nije skriveno.";
            int s, c; poStatusu.TryGetValue("SLAZE_SE", out s); poStatusu.TryGetValue("CEKA_DOKUMENTA", out c);
            return "Prikazano " + prikazano + ", skriveno " + skriveno + " (slaže se " + s + ", čeka dokumenta " + c + ") – isključite „samo razlike“ ili tražite po jedinici / vozu.";
        }

        /// <summary>Redovi poređenja pošiljke @id: crveno, pa žuto, sivo, zeleno (RB čuva redosled agenta).</summary>
        public const string Poredjenje = @"
SELECT r.ID, r.Ocena AS _Ocena, r.Grupa, r.Podatak, r.VrednostFaktura AS [Faktura], r.VrednostEX AS [EX], r.VrednostNT AS [NT], r.Razlika,
       CAST(NULL AS nvarchar(30)) AS [Ocena], r.Razlog,
       r.DokumentFaktura AS _DokF, r.StranaFaktura AS _StrF, r.DokumentEX AS _DokE, r.StranaEX AS _StrE, r.DokumentNT AS _DokN, r.StranaNT AS _StrN
FROM planiranje.tmpNTPoredjenje r
WHERE r.PosiljkaID = @id
ORDER BY CASE r.Ocena WHEN 'CRVENO' THEN 0 WHEN 'ZUTO' THEN 1 WHEN 'SIVO' THEN 2 ELSE 3 END, r.RB";

        /// <summary>Dokumenti pošiljke @id sa putanjom fajla agenta (planiranje.tmpDokument.PutanjaFajla po DokumentID ili po hešu) – „{0}“ = izraz putanje.</summary>
        public const string DokumentiFormat = @"
SELECT d.ID, d.Vrsta, d.Izgled, d.ImeFajla AS [Fajl], CAST(d.StranaOd AS varchar(10)) + CASE WHEN d.StranaDo > d.StranaOd THEN '–' + CAST(d.StranaDo AS varchar(10)) ELSE '' END AS [Strane],
       d.Broj, d.MRN, d.LRN, d.UCR, d.Bruto, d.Neto, d.Koleta, d.Iznos, d.Valuta, d.BrojNaimenovanja AS [Naimenovanja],
       CASE WHEN d.StavkePotpune = 1 THEN N'da' WHEN d.StavkePotpune = 0 THEN N'ne' ELSE N'' END AS [Stavke potpune],
       d.NacinCitanja AS [Čitanje], d.Napomena, d.UID, d.Primljeno, d.NaslovMaila AS [Naslov maila], {0} AS PutanjaFajla
FROM planiranje.tmpNTDokument d
WHERE d.PosiljkaID = @id
ORDER BY CASE d.Vrsta WHEN 'NT' THEN 0 WHEN 'TCD' THEN 1 WHEN 'EX' THEN 2 WHEN 'FAKTURA' THEN 3 WHEN 'LADELISTE' THEN 4 ELSE 5 END, d.ID";

        public const string PutanjaIzraz = @"(SELECT TOP 1 x.PutanjaFajla FROM planiranje.tmpDokument x WHERE x.ID = d.DokumentID OR (d.DokumentID IS NULL AND d.HashFajla IS NOT NULL AND x.HashFajla = d.HashFajla) ORDER BY CASE WHEN x.ID = d.DokumentID THEN 0 ELSE 1 END)";

        public const string PotvrdiPregled = @"
UPDATE planiranje.tmpNTPosiljka SET Pregledao = @k, Pregledano = SYSDATETIME(), NapomenaPregleda = @n, PromenjenoPoslePregleda = 0
WHERE ID = @id";

        /// <summary>Posao mora postojati u planiranje.tmpJobs (samo JobID – posao se ne menja).</summary>
        public const string PostojiPosao = "SELECT COUNT(*) AS n FROM planiranje.tmpJobs WHERE ID = @j";
        public const string PoveziSaPoslom = "UPDATE planiranje.tmpNTPosiljka SET JobID = @j, JobRucno = 1, JobKandidati = NULL WHERE ID = @id";
        public const string UkloniVezu = "UPDATE planiranje.tmpNTPosiljka SET JobID = NULL, JobRucno = 1 WHERE ID = @id";

        // ---------- šifarnik carinskih ispostava ----------

        public const string BrojNovihIspostava = "SELECT COUNT(*) AS n FROM planiranje.OP_CarinskeIspostave WHERE Stanje = 'NOVO'";

        public const string Ispostave = @"
SELECT ID, Sifra AS [Šifra], Zemlja, Naziv, NazivPredlog AS [Predlog naziva], Stanje, Izvor, PrviDokumentID AS [Prvi dokument],
       PrviPut AS [Prvi put], PoslednjiPut AS [Poslednji put], CASE WHEN RucnoIzmenjeno = 1 THEN N'da' ELSE N'' END AS [Ručno], Potvrdio, Potvrdjeno AS [Potvrđeno], Napomena
FROM planiranje.OP_CarinskeIspostave
WHERE (@Stanje = '' OR Stanje = @Stanje)
ORDER BY CASE Stanje WHEN 'NOVO' THEN 0 WHEN 'POTVRDJENO' THEN 1 ELSE 2 END, Sifra";

        public const string PotvrdiIspostavu = "UPDATE planiranje.OP_CarinskeIspostave SET Stanje = 'POTVRDJENO', Potvrdio = @k, Potvrdjeno = SYSDATETIME() WHERE ID = @id";
        public const string OdbaciIspostavu = "UPDATE planiranje.OP_CarinskeIspostave SET Stanje = 'ODBACENO', Potvrdio = @k, Potvrdjeno = SYSDATETIME() WHERE ID = @id";
        public const string NazivIspostave = "UPDATE planiranje.OP_CarinskeIspostave SET Naziv = @n, NazivPredlog = CASE WHEN NazivPredlog = @n THEN NULL ELSE NazivPredlog END, RucnoIzmenjeno = 1, Napomena = @napomena WHERE ID = @id";
    }
}
