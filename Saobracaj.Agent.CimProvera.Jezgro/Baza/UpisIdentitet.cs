using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>v3.7.0 (C1, S6): identitet voza u upisu – list koji bi otvorio nov posao, a isti je voz istog obrta kao aktivan posao, ide u taj posao.</summary>
    internal sealed partial class UpisUBazu
    {
        /// <summary>
        /// code-review 3.7.0 (R-L363): referenca je oznaka voza samo kada je broj voza / serije (009BARNIS26, 284F, 06/2026, SAD-HER 89) – broj ugovora
        /// ili ponude („KP 42/26“) je zajednički za sve vozove relacije i nije znak identiteta.
        /// </summary>
        internal static string OznakaIzReference(string r)
        {
            r = (r ?? "").Trim();
            if (r.Length == 0 || Regex.IsMatch(r, @"(?i)^(kp|ponud|ponuda|offer|contract|ugovor|rc)\b")) return null;
            if (PosaoIzDokumenata.OznakaVozaIzTeksta(r) is string o) return o;
            return Regex.IsMatch(r, @"^(\d{2,5}\s?[EF]?|\d{1,3}/20\d{2}|\p{Lu}{3}-?\p{Lu}{3}\s?\d{1,3})$") ? r : null;
        }

        /// <summary>Identitet voza iz listova jednog voza ovog maila.</summary>
        private IdentitetVoza IdentitetIzVoza(VozListova voz, ListPosla glavni, MailZaUpis m, int kolaVoza)
        {
            var id = new IdentitetVoza
            {
                // v3.8.0 (A14, N57): stanice se porede po čvoru (isti_cvor.csv: Niš = Niš ranžirna, Novi Sad = Novi Sad ranžirna; duplikat = glavna) – upis se ne menja
                Otpravna = GlavnaStanica(glavni.Otpravna), Uputna = GlavnaStanica(glavni.Uputna),
                Stanica2 = GlavnaStanica(glavni.P.V.TryGetValue("Stanica2ID", out var s2) ? s2 as int? : null),
                Datum = m.Primljeno, BrojKola = kolaVoza, Nit = OceneIdentiteta.Nit(m.Naslov),
            };
            foreach (var k in KolaVozaZaPar(voz, m).Where(x => x.Length == 12)) id.Kola.Add(k);
            foreach (var l in voz.Listovi)
            {
                if (l.P.V.TryGetValue("Referenca", out var rf) && OznakaIzReference(rf as string) is string r) id.Oznake.Add(r);
                if (!string.IsNullOrWhiteSpace(l.P.BrojVoza)) id.Oznake.Add(l.P.BrojVoza);
                if (PosaoIzDokumenata.OznakaVozaIzTeksta(System.IO.Path.GetFileNameWithoutExtension(l.Fajl ?? "")) is string of) id.Oznake.Add(of);
                if (OceneIdentiteta.KljucFajla(l.Fajl) is string kf) id.Fajlovi.Add(kf);
            }
            if (PosaoIzDokumenata.OznakaVozaIzTeksta(m.Naslov) is string on && !on.StartsWith("ex", StringComparison.OrdinalIgnoreCase)) id.Oznake.Add(on);
            foreach (var ex in VozoviIzTeksta(m.Naslov, true).Where(x => !VozoviIzTeksta(m.Naslov).Contains(x))) id.ExOznake.Add(ex);
            var kljuc = glavni.P.KljucPosiljke ?? "";
            if (kljuc.StartsWith("r62:", StringComparison.Ordinal)) id.R62 = kljuc.Split('#')[0];
            if (voz.Listovi.All(x => x.P.NetoKg.HasValue)) id.NetoT = Math.Round((decimal)voz.Listovi.Sum(x => x.P.NetoKg.Value) / 1000m, 3);
            if (voz.Listovi.All(x => x.P.BrutoKg.HasValue)) id.BrutoT = Math.Round((decimal)voz.Listovi.Sum(x => x.P.BrutoKg.Value) / 1000m, 3);
            return id;
        }

        /// <summary>Identitet grupe <paramref name="g"/> postojećeg posla (kola aktivnih teretnica i zapisa TL te grupe, referenca, dokumenti, mase grupe).</summary>
        private IdentitetVoza IdentitetPosla(int jobId, int g, string nitMaila)
        {
            var j = Red("SELECT OtpravnaID, UputnaID, Stanica2ID, Referenca, KljucPosiljke, Kreirano, BrojKola" + g + " AS K, Neto" + g + " AS N, Bruto" + g + " AS B FROM planiranje.tmpJobs WHERE ID = @j", "@j", jobId);
            if (j == null) return null;
            int? I(string k) => j.TryGetValue(k, out var v) && v is int i ? i : (int?)null;
            decimal? D(string k) => j.TryGetValue(k, out var v) && v is decimal d ? d : (decimal?)null;
            var id = new IdentitetVoza
            {
                Otpravna = GlavnaStanica(I("OtpravnaID")), Uputna = GlavnaStanica(I("UputnaID")), Stanica2 = GlavnaStanica(I("Stanica2ID")),   // v3.8.0 (A14): po čvoru
                Datum = DatumGrupePosla(jobId, g) ?? (j.TryGetValue("Kreirano", out var kr) && kr is DateTime dt ? dt : (DateTime?)null),
                BrojKola = I("K") ?? 0, NetoT = D("N"), BrutoT = D("B"),
            };
            foreach (var k in ZapisiTl(jobId).Values.Where(z => (z.Smer == 2 ? 2 : 1) == g).SelectMany(z => z.Kola)
                     .Concat(Kolona("SELECT s.BrojKola FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND t.Grupa = @g AND ISNULL(t.Zamenjena, 0) = 0", "@j", jobId, "@g", (byte)g))
                     .Select(BrojKolaUic.Cifre).Where(x => x.Length == 12)) id.Kola.Add(k);
            if (j.TryGetValue("Referenca", out var rf) && OznakaIzReference(rf as string) is string r) id.Oznake.Add(r);
            var kp = j.TryGetValue("KljucPosiljke", out var kpv) ? kpv as string ?? "" : "";
            if (kp.StartsWith("r62:", StringComparison.Ordinal)) id.R62 = kp.Split('#')[0];
            foreach (var t in Kolona("SELECT ISNULL(ImeFajla, '') + '|' + ISNULL(Naslov, '') FROM planiranje.tmpDokument WHERE JobID = @j", "@j", jobId))
            {
                var d = t.Split('|');
                if (PosaoIzDokumenata.OznakaVozaIzTeksta(System.IO.Path.GetFileNameWithoutExtension(d[0])) is string of) id.Oznake.Add(of);
                if (OceneIdentiteta.KljucFajla(d[0]) is string kf) id.Fajlovi.Add(kf);
                var nit = d.Length > 1 ? OceneIdentiteta.Nit(d[1]) : "";
                if (nit.Length > 0 && (id.Nit == null || nit == nitMaila)) id.Nit = nit;
            }
            return id;
        }

        /// <summary>v3.8.2 (N75): posao (nije <paramref name="jid"/>) sa ≥ 80 % istih kola čiji je dokument primljen između posla i ovog maila = novi obrt; null kada ga nema.</summary>
        private string KolaUMedjuvremenu(int jid, HashSet<string> kola, DateTime? od, DateTime doo)
        {
            if (kola.Count == 0) return null;
            var l = kola.Take(200).ToList(); var arg = new List<object> { "@j", jid, "@od", (object)(od ?? doo.AddDays(-OceneIdentiteta.MaxRazmakDana)), "@do", doo };
            for (var i = 0; i < l.Count; i++) { arg.Add("@k" + i); arg.Add(l[i]); }
            var r = Kolona("SELECT CAST(j.ID AS varchar(12)) FROM planiranje.tmpJobs j JOIN planiranje.tmpTeretnica t ON t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0"
                + " JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE j.ID <> @j AND j.PripojenPoslu IS NULL" + Iz("j") + Aktivan("j")
                + " AND REPLACE(REPLACE(s.BrojKola, '-', ''), ' ', '') IN (" + string.Join(", ", Enumerable.Range(0, l.Count).Select(i => "@k" + i)) + ")"
                + " AND EXISTS (SELECT 1 FROM planiranje.tmpDokument d WHERE d.JobID = j.ID AND d.Primljeno > @od AND d.Primljeno < @do)"
                + " GROUP BY j.ID HAVING COUNT(DISTINCT REPLACE(REPLACE(s.BrojKola, '-', ''), ' ', '')) >= " + (int)Math.Ceiling(0.8 * l.Count), arg.ToArray());
            return r.Count == 0 ? null : "ista kola su u međuvremenu u poslu " + string.Join(", ", r);
        }

        /// <summary>
        /// v3.7.0 (C1): list koji bi otvorio nov posao – aktivni poslovi iste otpravne ili uputne (≤ 45 dana, ne iz ovog maila) se porede funkcijom identiteta voza
        /// (<see cref="OceneIdentiteta"/>); tačno jedan „isti voz“ → taj posao (nova verzija), više ili „možda“ → INTERNO sa kandidatima, nov posao.
        /// Drugi obrt (B11 / #11) je veto.
        /// </summary>
        private int? PosaoIstogIdentiteta(VozListova voz, ListPosla glavni, int smer, MailZaUpis m, int kolaVoza, IshodUpisa ishod)
        {
            var o = glavni.Otpravna; var u = glavni.Uputna;
            if (!o.HasValue && !u.HasValue) return null;
            var g = smer == 2 ? 2 : 1;
            var nas = IdentitetIzVoza(voz, glavni, m, kolaVoza);
            var kandidati = new List<(int id, OcenaIdentiteta o)>();
            // code-review 3.7.0: prozor po datumu maila (i ponovna obrada starih mailova), ne po vremenu upisa
            foreach (var s in Kolona("SELECT CAST(j.ID AS varchar(12)) FROM planiranje.tmpJobs j WHERE (j.OtpravnaID = @o OR j.UputnaID = @u) AND j.PripojenPoslu IS NULL"
                                     + " AND (j.Kreirano >= DATEADD(day, -@dana, SYSDATETIME()) OR EXISTS (SELECT 1 FROM planiranje.tmpDokument d WHERE d.JobID = j.ID AND d.Primljeno BETWEEN DATEADD(day, -@dana, @pr) AND DATEADD(day, @dana, @pr)))" + Iz("j") + Aktivan("j"),
                                     "@o", (object)o ?? DBNull.Value, "@u", (object)u ?? DBNull.Value, "@dana", OceneIdentiteta.MaxRazmakDana, "@pr", m.Primljeno))
            {
                var jid = int.Parse(s);
                if (noviPosloviMaila.Contains(jid)) continue;
                var njen = IdentitetPosla(jid, g, nas.Nit);
                if (njen == null) continue;
                // posao bez ičega u grupi (samo druga grupa) nije duplikat ove grupe
                if (njen.Kola.Count == 0 && njen.BrojKola == 0 && !njen.NetoT.HasValue) continue;
                // code-review 3.7.0 (#11): druga grupa kandidata pre ovog dolaska (odlazak pre dolaska) ili posle ovog odlaska = drugi obrt
                var druga = DatumGrupePosla(jid, 3 - g);
                var hron = druga.HasValue && (g == 1 ? druga.Value.Date < m.Primljeno.Date : druga.Value.Date > m.Primljeno.Date)
                    ? (g == 1 ? "odlazak posla " + jid + " (" + druga.Value.ToString("dd.MM.yyyy") + ") je pre ovog dolaska – sledeći obrt" : "dolazak posla " + jid + " (" + druga.Value.ToString("dd.MM.yyyy") + ") je posle ovog odlaska")
                    : null;
                var ocena = OceneIdentiteta.Oceni(nas, njen, hron
                    // v3.8.2 (N75): isti list (ime fajla sa datumom, ista kola, ista relacija) nije drugi obrt po datumu – osim kada su ista kola u međuvremenu u drugom poslu
                    ?? (OceneIdentiteta.IstiFajlListaIKola(nas, njen) ? KolaUMedjuvremenu(jid, nas.Kola, njen.Datum, m.Primljeno) : DrugiObrt(jid, glavni, g, m.Primljeno)));
                if (ocena.Isti || ocena.Mozda) kandidati.Add((jid, ocena));
            }
            var (izbor, opis) = OceneIdentiteta.Izaberi(kandidati);
            if (izbor.HasValue)
            {
                ishod.Interno.Add("Tovarni list " + glavni.Oznaka + ": isti voz istog obrta kao posao " + izbor + " (" + opis + ") – nova verzija tog posla, nov posao nije otvoren (v3.7.0 C1).");
                return izbor;
            }
            if (opis != null) ishod.Interno.Add("Tovarni list " + glavni.Oznaka + ": " + opis + " – nov posao je otvoren, proveriti (v3.7.0 C1).");
            return null;
        }

        /// <summary>
        /// v3.7.0 (C1, N50 – spisak „R7 Małaszewicze .xls“ 33 kola = 28 (CIM 06/2026, posao 8650) + 5 praznih (CUV 07/2026, posao 8648)): aktivna teretnica grupe
        /// <paramref name="g"/> posla <paramref name="j"/> sadrži SVA kola (bar 1) drugog aktivnog posla iste otpravne i istog čvora Stanica2, otvorenog ≤ 48 h pre ili posle (datumi grupe ≤ 2 dana),
        /// koji ima samo tu grupu, manje kola, bez najave i ručnih izmena → drugi list istog voza: taj posao se pripaja (PRIPOJEN), njegove teretnice te grupe su
        /// Zamenjena, tara njegovih kola dopunjuje praznu taru stavki, dokumenti i događaji prelaze. Mase se ne sabiraju automatski – INTERNO.
        /// </summary>
        private void PripojiDeoVoza(int j, int g, IshodUpisa ishod)
        {
            var tj = Kolona("SELECT CAST(ID AS varchar(12)) FROM planiranje.tmpTeretnica WHERE JobID = @j AND Grupa = @g AND ISNULL(Zamenjena, 0) = 0", "@j", j, "@g", (byte)g);
            if (tj.Count != 1) return;
            var tid = int.Parse(tj[0]);
            var nasa = new HashSet<string>(Kolona("SELECT BrojKola FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", tid).Select(BrojKolaUic.Cifre).Where(x => x.Length == 12), StringComparer.Ordinal);
            if (nasa.Count < 2) return;
            // code-review 3.7.0: posao koji prima mora biti aktivan (nije PRIPOJEN), bez najave, bez ručno menjanih polja teretnice
            var p = Red("SELECT OtpravnaID, Stanica2ID, Kreirano FROM planiranje.tmpJobs j WHERE j.ID = @j AND j.PripojenPoslu IS NULL AND j.NajavaID1 IS NULL AND j.NajavaID2 IS NULL" + Aktivan("j"), "@j", j);
            // v3.8.4 (A5, N116 – UID 5322 „The given key was not present in the dictionary“): Red() bez reda je prazan rečnik (posao u najavi ili pripojen), ne null
            if (p == null || p.Count == 0 || !(p["OtpravnaID"] is int otp) || !(p["Kreirano"] is DateTime kr)) return;
            if (Skalar("SELECT COUNT(*) FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID = @t AND RucnoIzmenjeno = 1", "@j", j, "@t", tid) is int rj && rj > 0) return;
            var st2 = p["Stanica2ID"] as int?;
            // v3.8.4 (4812, UID 3180: na drugom listu EXA 23629 kao otpravna je pročitan „NGB Zvornik“ – drugi posao, grupa 2, 13 od 26 istih kola): poslovi iz istog maila
            PripojiPosaoIstogMaila(j, g, tid, nasa, ishod);
            foreach (var ks in Kolona("SELECT CAST(j.ID AS varchar(12)) FROM planiranje.tmpJobs j WHERE j.ID <> @j AND j.OtpravnaID = @o AND j.PripojenPoslu IS NULL AND j.NajavaID1 IS NULL AND j.NajavaID2 IS NULL"
                                      + " AND ABS(DATEDIFF(hour, j.Kreirano, @kr)) <= 48 AND ISNULL(j.StanjeGrupe" + (3 - g) + ", 'CEKA') IN ('CEKA', 'NIJE_POTREBNA')" + Iz("j") + Aktivan("j"),
                                      "@j", j, "@o", otp, "@kr", kr))
            {
                var k = int.Parse(ks);
                var kst2 = Skalar("SELECT Stanica2ID FROM planiranje.tmpJobs WHERE ID = @k", "@k", k) as int?;
                if (st2.HasValue && kst2.HasValue && GlavnaStanica(st2) != GlavnaStanica(kst2)) continue;
                var njegova = KolaGrupePosla(k, g).Where(x => x.Length == 12).Distinct().ToList();
                if (njegova.Count == 0 || njegova.Count >= nasa.Count || !njegova.All(nasa.Contains)) continue;
                if (Skalar("SELECT COUNT(*) FROM planiranje.tmpJobsPolje WHERE JobID = @k AND RucnoIzmenjeno = 1", "@k", k) is int r && r > 0) continue;
                if (Skalar("SELECT COUNT(*) FROM planiranje.tmpJobsIstorija WHERE JobID = @k AND Razlog = 'RUCNO'", "@k", k) is int r2 && r2 > 0) continue;
                // code-review 3.7.0: spajanje je celina – savepoint u transakciji maila; greška vraća samo ovo spajanje (INTERNO)
                var tx = Skalar("SELECT @@TRANCOUNT") is int tc && tc > 0;
                if (!tx) continue;
                Izvrsi("SAVE TRANSACTION c1_deo_voza");
                try
                {
                // isti obrt: datumi grupe oba posla poznati i najviše 2 dana razmaka (šatl – raniji obrt istih kola se ne pripaja)
                var dJ = DatumGrupePosla(j, g); var dK = DatumGrupePosla(k, g);
                if (!dJ.HasValue || !dK.HasValue || Math.Abs((dJ.Value.Date - dK.Value.Date).TotalDays) > 2) continue;
                // tara kola drugog lista dopunjuje praznu taru stavki ove teretnice
                Izvrsi("UPDATE s SET Tara = x.Tara FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnicaStavke x ON REPLACE(REPLACE(x.BrojKola, '-', ''), ' ', '') = REPLACE(REPLACE(s.BrojKola, '-', ''), ' ', '')"
                       + " JOIN planiranje.tmpTeretnica tx ON tx.ID = x.BrojTeretnice AND tx.JobID = @k AND tx.Grupa = @g AND ISNULL(tx.Zamenjena, 0) = 0"
                       + " WHERE s.BrojTeretnice = @t AND ISNULL(s.Tara, 0) = 0 AND x.Tara > 0", "@k", k, "@g", (byte)g, "@t", tid);
                Izvrsi("UPDATE planiranje.tmpTeretnica SET Zamenjena = 1" + (ImaKolonu("tmpTeretnica", "ZamenjenaTeretnicaID") ? ", ZamenjenaTeretnicaID = @t" : "") + ", Izmenjeno = SYSDATETIME() WHERE JobID = @k AND Grupa = @g AND ISNULL(Zamenjena, 0) = 0",
                       "@t", tid, "@k", k, "@g", (byte)g);
                Izvrsi("UPDATE planiranje.tmpDokument SET JobID = @j WHERE JobID = @k", "@j", j, "@k", k);
                if (Skalar("SELECT OBJECT_ID(N'planiranje.tmpJobsDogadjaj', N'U')") != null) Izvrsi("UPDATE planiranje.tmpJobsDogadjaj SET JobID = @j WHERE JobID = @k", "@j", j, "@k", k);
                var opis = "drugi list istog voza – sva kola posla " + k + " (" + njegova.Count + ") su na spisku posla " + j + " (" + nasa.Count + " kola), ista otpravna i Stanica2 (v3.7.0 C1, N50)";
                Izvrsi("UPDATE planiranje.tmpJobs SET StanjeGrupe1 = @s, StanjeGrupe2 = @s, KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN ' + CAST(@j AS nvarchar(12)) + N': ' + KljucPosiljke, 200) END,"
                       + " Napomena = LEFT(@n + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, " + duz.Max("tmpJobs", "Napomena") + ")"
                       + (ImaKolonu("tmpJobs", "PripojenPoslu") ? ", PripojenPoslu = @j" : "") + ", Izmenjeno = SYSDATETIME(), Izmenio = @kor WHERE ID = @k",
                    "@s", StanjePripojen, "@j", j, "@k", k, "@n", "Pripojen poslu " + j + ": " + opis, "@kor", Korisnik);
                PreusmeriPripojene(k, j);
                Istorija(j, tid, null, null, null, null, "PAR_GRUPA", PodaciPosla.Skrati("pripojen posao " + k + ": " + opis, 400));
                Istorija(k, null, null, null, null, null, "PAR_GRUPA", PodaciPosla.Skrati("pripojen poslu " + j + ": " + opis, 400));
                noviPosloviMaila.Remove(k);
                ishod.Interno.Add("Posao " + k + " pripojen poslu " + j + " – " + opis + "; mase grupe " + g + " posla " + j + " proveriti (zbir listova voza, #152).");
                ishod.SpajanjaParova.Add(j + " ← " + k + " (grupa " + g + ", deo voza)");
                ishod.IzmenjenihPoslova++;
                }
                catch (Exception ex) when (!(ex is System.Data.SqlClient.SqlException se && se.Class >= 20))
                {
                    ZabeleziIzuzetak(ex); try { Izvrsi("ROLLBACK TRANSACTION c1_deo_voza"); } catch { throw ex; }
                    ishod.Interno.Add("Posao " + k + " nije pripojen poslu " + j + " (drugi list istog voza) – greška: " + ex.Message + "; proveriti ručno (v3.7.0 C1).");
                }
            }
        }

        /// <summary>
        /// v3.8.4 (4812 / UID 3180, 3267): dva lista istog voza u istom mailu, a na drugom je otpravna pogrešno pročitana (granična stanica umesto mesta utovara) – otvoren je
        /// drugi posao suprotne grupe za deo istih kola. Nov posao bez najave i ručnih izmena, iz istog maila, iste uputne, čija su SVA kola (bar 2) na teretnici ovog
        /// posla, pripaja se; njegove teretnice su zamenjene, a mase ovog posla se ne menjaju. Povratak istih kola ima drugu uputnu i ne dira se.
        /// </summary>
        private void PripojiPosaoIstogMaila(int j, int g, int tid, HashSet<string> nasa, IshodUpisa ishod)
        {
            foreach (var ks in Kolona(@"SELECT CAST(k.ID AS varchar(12)) FROM planiranje.tmpJobs k JOIN planiranje.tmpJobs j ON j.ID = @j WHERE k.ID <> j.ID AND k.PripojenPoslu IS NULL AND k.NajavaID1 IS NULL AND k.NajavaID2 IS NULL
AND k.UputnaID = j.UputnaID AND ABS(DATEDIFF(hour, k.Kreirano, j.Kreirano)) <= 24
AND EXISTS (SELECT 1 FROM planiranje.tmpDokument a JOIN planiranje.tmpDokument b ON b.UID = a.UID AND b.Primljeno = a.Primljeno WHERE a.JobID = j.ID AND b.JobID = k.ID)
AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje p WHERE p.JobID = k.ID AND p.RucnoIzmenjeno = 1) AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsIstorija i WHERE i.JobID = k.ID AND i.Razlog = 'RUCNO')" + Iz("k") + Aktivan("k"), "@j", j))
            {
                var k = int.Parse(ks);
                var jednaGrupa = (Skalar("SELECT ISNULL(StanjeGrupe1, 'CEKA') + '|' + ISNULL(StanjeGrupe2, 'CEKA') FROM planiranje.tmpJobs WHERE ID = @k", "@k", k) as string ?? "").Split('|');
                if (jednaGrupa.Count(x => x != "CEKA" && x != "NIJE_POTREBNA") != 1) continue;
                var gk = jednaGrupa[0] != "CEKA" && jednaGrupa[0] != "NIJE_POTREBNA" ? 1 : 2;
                var njegova = KolaGrupePosla(k, gk).Where(x => x.Length == 12).Distinct().ToList();
                if (njegova.Count < 2 || njegova.Count > nasa.Count || !njegova.All(nasa.Contains)) continue;
                if (njegova.Count == nasa.Count && k < j) continue;   // ista kola u oba posla – ostaje raniji
                if (!(Skalar("SELECT @@TRANCOUNT") is int tc && tc > 0)) return;
                var opis = "isti mail i ista uputna, sva kola posla " + k + " (" + njegova.Count + ") su na teretnici posla " + j + " (" + nasa.Count + " kola) – drugi list istog voza (v3.8.4)";
                Izvrsi("SAVE TRANSACTION k16_isti_mail");
                try
                {
                    Izvrsi("UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = @t, JobID = @j, Grupa = @g, Izmenjeno = SYSDATETIME() WHERE JobID = @k", "@t", tid, "@j", j, "@g", (byte)g, "@k", k);
                    Izvrsi("UPDATE planiranje.tmpDokument SET JobID = @j, TeretnicaID = CASE WHEN TeretnicaID IS NULL THEN NULL ELSE @t END, Grupa = CASE WHEN Grupa IS NULL THEN NULL ELSE @g END WHERE JobID = @k", "@j", j, "@t", tid, "@g", (byte)g, "@k", k);
                    if (Skalar("SELECT OBJECT_ID(N'planiranje.tmpJobsDogadjaj', N'U')") != null) Izvrsi("UPDATE planiranje.tmpJobsDogadjaj SET JobID = @j WHERE JobID = @k", "@j", j, "@k", k);
                    Izvrsi("UPDATE planiranje.tmpJobs SET StanjeGrupe1 = @s, StanjeGrupe2 = @s, KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN ' + CAST(@j AS nvarchar(12)) + N': ' + KljucPosiljke, 200) END,"
                           + " Napomena = LEFT(@n + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, " + duz.Max("tmpJobs", "Napomena") + "), PripojenPoslu = @j, Izmenjeno = SYSDATETIME(), Izmenio = @kor WHERE ID = @k",
                        "@s", StanjePripojen, "@j", j, "@k", k, "@n", "Pripojen poslu " + j + ": " + PodaciPosla.Skrati(opis, 300), "@kor", Korisnik);
                    PreusmeriPripojene(k, j);
                    Istorija(j, tid, null, null, null, null, "PAR_GRUPA", PodaciPosla.Skrati("pripojen posao " + k + ": " + opis, 400));
                    Istorija(k, null, null, null, null, null, "PAR_GRUPA", PodaciPosla.Skrati("pripojen poslu " + j + ": " + opis, 400));
                    noviPosloviMaila.Remove(k); grupaDokumenata.Remove(k);
                    ishod.Interno.Add("Posao " + k + " pripojen poslu " + j + " – " + opis + ".");
                    ishod.SpajanjaParova.Add(j + " ← " + k + " (grupa " + g + ", isti mail)");
                    ishod.IzmenjenihPoslova++;
                }
                catch (Exception ex) when (!(ex is System.Data.SqlClient.SqlException se && se.Class >= 20))
                {
                    ZabeleziIzuzetak(ex); try { Izvrsi("ROLLBACK TRANSACTION k16_isti_mail"); } catch { throw ex; }
                    ishod.Interno.Add("Posao " + k + " nije pripojen poslu " + j + " (isti mail, drugi list istog voza) – greška: " + ex.Message + "; proveriti ručno (v3.8.4).");
                }
            }
        }
    }
}
