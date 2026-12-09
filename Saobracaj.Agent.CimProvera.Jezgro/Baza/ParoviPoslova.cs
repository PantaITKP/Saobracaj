using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.3.0 (C, rad 30.11.: pet parova umesto pet poslova): dolazak praznih (grupa 1) i utovar / odlazak (grupa 2) oko iste Stanice2 su jedan posao.
    /// Spajanje se proverava svaki put kada se posao promeni (nov posao, CIT 7, nov spisak) i jednom dnevno za sve otvorene poslove agenta sa jednom grupom.
    /// Uslovi: ista Stanica2 (i duplikat u OP_Stanice) i bar jedan znak – kola ≥ 80 %, primalac dolaska = pošiljalac odlaska, ista ponuda / ID najave /
    /// oznaka voza; bez suprotnog znaka (kola &lt; 20 %, ili 20–80 % – deljenje). Samo ista stanica → INTERNO „predlog para“. Datum dokumenata nije uslov.
    /// Posao sa NajavaID ili ručno menjanim poljima se ne briše – drugi se pripaja njemu; oba takva → nema spajanja, INTERNO.
    /// </summary>
    internal sealed partial class UpisUBazu
    {
        private static readonly string[] KoloneGrupeSpoj = { "NHM", "Bruto", "BrojKola", "Duzina", "Neto", "RIDBroj", "OMBroj", "SerijaKola", "Tara" };
        private static readonly string[] ZajednickeKolone = { "PlatilacID", "OrganizatorID", "TipPrevozaID", "BrojPonude", "Referenca", "PredajePartneruID", "ETD", "Status" };

        /// <summary>Kola posla (cifre): zapisi TL i aktivne teretnice.</summary>
        private List<string> KolaPosla(int jobId) =>
            ZapisiTl(jobId).Values.SelectMany(z => z.Kola)
                .Concat(Kolona("SELECT s.BrojKola FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND ISNULL(t.Zamenjena, 0) = 0", "@j", jobId))
                .Select(BrojKolaUic.Cifre).Where(x => x.Length == 12).Distinct().ToList();

        /// <summary>Glavna stanica (OP_Stanice.DuplikatOd) – duplikat i glavna stanica su ista Stanica2.</summary>
        private int? GlavnaStanica(int? id) => Cvor(id.HasValue && sif != null && sif.Duplikati.TryGetValue(id.Value, out var g) ? g : id);

        /// <summary>v3.3.5 (B10, odluka 2.12., R-L228): Bor (OP_Stanice 55) i Bor teretna (56) su isti čvor za Stanica2 i spajanje – upisuje se 56.</summary>
        internal const int BorStanica = 55, BorTeretna = 56;

        internal static int? Cvor(int? id) => id == BorStanica ? BorTeretna : id;

        /// <summary>v3.3.6 (K7b): „predlog para“ samo po istoj Stanica2, bez ijednog znaka – isključen (false); true = ponašanje do 3.3.5.</summary>
        internal static bool PrikaziPredlogeBezZnaka = false;

        private sealed class PosaoZaPar
        {
            public int Id; public int Grupa; public int? St2; public string Ponuda = ""; public string Ref = ""; public bool Najava; public bool Rucno;
            public int? Primalac1; public int? Posiljalac2; public HashSet<string> Ids = new HashSet<string>(); public HashSet<string> Oznake = new HashSet<string>();
            public List<string> Kola = new List<string>();
            /// <summary>v3.3.4 (B): broj kola grupe, brojevi vozova (E/F), r15 odlaska, datum dokumenata grupe.</summary>
            public int BrojKola; public HashSet<string> Vozovi = new HashSet<string>(); public List<(string broj, int kola)> VlakR15 = new List<(string broj, int kola)>();
            public DateTime? Datum;
        }

        private PosaoZaPar CitajZaPar(int id)
        {
            var r = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", id);
            if (r == null || !r.ContainsKey("StanjeGrupe1")) return null;
            var s1 = r["StanjeGrupe1"] as string; var s2 = r["StanjeGrupe2"] as string;
            int g = s1 == "STIGLA" && s2 == "CEKA" ? 1 : s2 == "STIGLA" && s1 == "CEKA" ? 2 : 0;
            if (g == 0) return null;
            int? I(string k) => r.TryGetValue(k, out var v) && v is int i ? i : (int?)null;
            var p = new PosaoZaPar
            {
                Id = id, Grupa = g, St2 = GlavnaStanica(I("Stanica2ID")), Ponuda = Convert.ToString(r["BrojPonude"] is DBNull ? "" : r["BrojPonude"] ?? "").Trim(),
                Ref = r["Referenca"] as string ?? "", Najava = I("NajavaID1").HasValue || I("NajavaID2").HasValue,
                // v3.3.7 (K28, 1933): znak para „primalac dolaska = pošiljalac odlaska“ samo sa stvarnim primaocem (r4) – PredajePartneruID nije primalac
                Primalac1 = I("PrimalacID1"), Posiljalac2 = I("PosiljalacID2"),
            };
            // partner i iz zapisa TL (bez kolona OP_928)
            var tl = ZapisiTl(id).Values.ToList();
            if (!p.Primalac1.HasValue) p.Primalac1 = tl.Where(z => z.GrupaPosla == 1).Select(z => z.Primalac).FirstOrDefault(x => x.HasValue);
            if (!p.Posiljalac2.HasValue) p.Posiljalac2 = tl.Where(z => z.GrupaPosla == 2).Select(z => z.Posiljalac).FirstOrDefault(x => x.HasValue);
            p.Rucno = Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsPolje WHERE JobID = @j AND RucnoIzmenjeno = 1", "@j", id) != null;
            var naslovi = Kolona("SELECT DISTINCT ISNULL(Naslov, '') FROM planiranje.tmpDokument WHERE JobID = @j", "@j", id);
            foreach (var n in naslovi) foreach (var x in IdIzNaslova(n)) p.Ids.Add(x);
            foreach (var x in new[] { p.Ref }.Concat(naslovi).Where(t => !string.IsNullOrWhiteSpace(t) && !Dosije.OpstiNaslov(Dosije.Naslov(t))).SelectMany(t => KljuceviPara(t))) p.Oznake.Add(x);
            p.Kola = KolaPosla(id);
            // v3.3.4 (B): podaci za ista pravila para u oba prolaza (OceniPar)
            var tlG = tl.Where(z => z.GrupaPosla == g).ToList();
            // broj kola grupe: kolona posla, inače zbir broja kola iz zapisa listova (spisak se upisuje posle listova istog maila)
            p.BrojKola = I("BrojKola" + g) ?? tlG.Sum(z => z.BrojKola);
            foreach (var x in VozoviIzTeksta(p.Ref)) p.Vozovi.Add(x);
            foreach (var z in tlG) foreach (var x in VozoviIzTeksta(z.Ref)) p.Vozovi.Add(x);
            foreach (var f in Kolona("SELECT DISTINCT ISNULL(ImeFajla, '') FROM planiranje.tmpDokument WHERE JobID = @j AND TipDokumenta IN ('CIM', 'CUV')", "@j", id))
                foreach (var x in VozoviIzTeksta(f)) p.Vozovi.Add(x);
            foreach (var z in tlG.Where(z => !string.IsNullOrEmpty(z.VlakR15)))
                foreach (var d in z.VlakR15.Split(';'))
                {
                    var dd = d.Split('/');
                    if (dd.Length == 2 && int.TryParse(dd[1], out var nk) && !p.VlakR15.Any(v => v.broj == dd[0])) p.VlakR15.Add((dd[0], nk));
                }
            var datumi = tlG.Select(z => DateTime.TryParseExact(z.Datum ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null).Where(d => d.HasValue).Select(d => d.Value).ToList();
            // v3.3.7.1 (noćna provera 9.12.: 3710 + 1794, 2023 + 3495): zapisi TL odlaska iz Excel-CIM-a nemaju datum – datum grupe je tada datum prijema
            // dokumenta teretnice te grupe (tmpDokument.Primljeno), da bi hronologija (dolazak posle odlaska = sledeći obrt) važila i bez datuma u listu
            var prijem = datumi.Count > 0 ? new List<DateTime>() : Kolona("SELECT CONVERT(varchar(19), d.Primljeno, 126) FROM planiranje.tmpTeretnica t JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID WHERE t.JobID = @j AND t.Grupa = @g AND d.Primljeno IS NOT NULL", "@j", id, "@g", (byte)g)
                .Select(x => DateTime.TryParse(x, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null).Where(d => d.HasValue).Select(d => d.Value).ToList();
            // v3.3.8 (A1): bez teretnice – datum prijema dokumenata lista posla (posao ima samo jednu grupu)
            if (datumi.Count == 0 && prijem.Count == 0)
                prijem = Kolona("SELECT CONVERT(varchar(19), Primljeno, 126) FROM planiranje.tmpDokument WHERE JobID = @j AND Primljeno IS NOT NULL AND TipDokumenta IN ('CIM', 'CUV', 'kopija_lista', 'K501')", "@j", id)
                    .Select(x => DateTime.TryParse(x, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null).Where(d => d.HasValue).Select(d => d.Value).ToList();
            p.Datum = DatumGrupe(g, datumi, prijem);
            return p;
        }

        /// <summary>
        /// v3.3.7.1: datum grupe za pravila para – datum dokumenta iz zapisa TL (dolazak najkasniji, odlazak najraniji); bez njega datum prijema dokumenta
        /// teretnice grupe (isto pravilo). Ni jedno – null. Čista funkcija (test V3371).
        /// </summary>
        internal static DateTime? DatumGrupe(int grupa, IEnumerable<DateTime> datumiTl, IEnumerable<DateTime> prijemTeretnice)
        {
            var l = (datumiTl ?? Enumerable.Empty<DateTime>()).ToList();
            if (l.Count == 0) l = (prijemTeretnice ?? Enumerable.Empty<DateTime>()).Select(d => d.Date).ToList();
            if (l.Count == 0) return null;
            return grupa == 1 ? l.Max() : l.Min();
        }

        /// <summary>v3.3.7 (A3): stanje obe grupe posla koji je pripojen drugom poslu – posao se ne briše, ostaje u bazi sa svim poljima.</summary>
        internal const string StanjePripojen = "PRIPOJEN";

        /// <summary>v3.3.7 (A3): uslov „posao nije pripojen drugom“ za upite nad tmpJobs (kolona StanjeGrupe1 se proverava pre prvog čitača).</summary>
        private string Aktivan(string alias = null) =>
            imaKolonu.TryGetValue("tmpJobs.StanjeGrupe1", out var ima) && ima ? " AND ISNULL(" + (alias != null ? alias + "." : "") + "StanjeGrupe1, '') <> '" + StanjePripojen + "'" : "";

        /// <summary>v3.3.7 (A): kandidati za par jednog posla – svi poslovi iste Stanica2 kojima nedostaje druga grupa, ocenjeni po 1.1.1.</summary>
        private sealed class KandidatiPara
        {
            public PosaoZaPar P;
            public List<(PosaoZaPar b, string opis, OcenaPara oc)> Pogodci = new List<(PosaoZaPar, string, OcenaPara)>();
            public List<(int b, string poruka)> Poruke = new List<(int, string)>();
            public List<(int b, string opis)> Potvrde = new List<(int, string)>();
        }

        private KandidatiPara Kandidati(int a, Func<int, PosaoZaPar> citaj)
        {
            var pa = citaj(a);
            if (pa == null) return null;
            var rez = new KandidatiPara { P = pa };
            var potrebna = 3 - pa.Grupa;
            var kand = Kolona("SELECT ID FROM planiranje.tmpJobs WHERE StanjeGrupe" + potrebna + " = 'STIGLA' AND StanjeGrupe" + pa.Grupa + " = 'CEKA' AND ID <> @a" + Iz(), "@a", a)
                .Select(int.Parse).ToList();
            foreach (var bid in kand)
            {
                var pb = citaj(bid);
                if (pb == null || pb.Grupa != potrebna) continue;
                if (!pa.St2.HasValue || pa.St2 != pb.St2) continue;
                // v3.3.4 (B2), v3.3.7 (1.1.1): ista pravila u oba prolaza – OceniPar
                var dol = pa.Grupa == 1 ? pa : pb; var odl = pa.Grupa == 1 ? pb : pa;
                var oc = OceniPar(StranaIzPosla(dol), StranaIzPosla(odl), false, NazivPartnera);
                var znaci = oc.Znaci;
                var opisKola = oc.Udeo < 0 ? "" : " (kola " + oc.OpisKola + ")";
                if (oc.OdlukaKola == "razliciti" || oc.OdlukaKola == "deljenje")
                {
                    if (znaci.Count > 0) rez.Poruke.Add((bid, "Par poslova " + dol.Id + " + " + odl.Id + " nije spojen – " + string.Join(", ", znaci) + ", ali kola se ne slažu" + opisKola + " (Stanica2 " + NazivStanice(pa.St2) + ")."));
                    continue;
                }
                if (oc.Sukobi.Count > 0)
                {
                    // v3.3.7 (V5): razlog je stvarni sukob (npr. dolazak posle odlaska), ne oznaka voza
                    if (znaci.Count > 0) rez.Poruke.Add((bid, "Par poslova " + dol.Id + " + " + odl.Id + " nije spojen – " + string.Join(", ", znaci) + ", ali " + string.Join("; ", oc.Sukobi) + " (Stanica2 " + NazivStanice(pa.St2) + ")."));
                    continue;
                }
                if (oc.SamoPotvrda) { rez.Potvrde.Add((bid, string.Join(", ", znaci))); continue; }
                if (!oc.Spoji) continue;
                // v3.3.8 (A1): ista odluka u oba prolaza – bez poznatog datuma dolaska ili odlaska nema spajanja (hronologija se ne može proveriti)
                if (!dol.Datum.HasValue || !odl.Datum.HasValue)
                {
                    rez.Poruke.Add((bid, "Predlog para " + dol.Id + " + " + odl.Id + " – " + string.Join(", ", znaci) + ", ali datum dolaska ili odlaska nije poznat – hronologija se ne može proveriti, nije spojeno (Stanica2 " + NazivStanice(pa.St2) + ")."));
                    continue;
                }
                // 1.1.1: dva posla su samo kada postoji evidencija da su ista kola između dolaska i odlaska izašla (ili ponovo ušla)
                if (EvidencijaIzlaska(dol, odl) is string ev)
                {
                    rez.Poruke.Add((bid, "Par poslova " + dol.Id + " + " + odl.Id + " nije spojen – " + string.Join(", ", znaci) + ", ali " + ev + " (Stanica2 " + NazivStanice(pa.St2) + ")."));
                    continue;
                }
                rez.Pogodci.Add((pb, string.Join(", ", znaci) + ", Stanica2 " + NazivStanice(pa.St2), oc));
            }
            // 1.1.1: kandidat je posao sa istim kolima – kada tačno jedan ima ista kola (≥ 80 %), a ostali samo partner/ponudu bez poznatih kola, ostaje on
            if (rez.Pogodci.Count > 1 && rez.Pogodci.Count(x => x.oc.Jak) == 1) rez.Pogodci = rez.Pogodci.Where(x => x.oc.Jak).ToList();
            return rez;
        }

        /// <summary>
        /// v3.3.7 (1.1.1): evidencija da su ista kola (≥ 80 %) između dolaska i odlaska izašla ili ponovo ušla – list drugog posla sa tim kolima i datumom
        /// strogo između datuma dolaska i odlaska. Bez datuma ili bez kola – nema evidencije (null).
        /// </summary>
        private string EvidencijaIzlaska(PosaoZaPar dol, PosaoZaPar odl)
        {
            if (!dol.Datum.HasValue || !odl.Datum.HasValue || dol.Kola.Count < 2 || odl.Kola.Count < 2) return null;
            var od = dol.Datum.Value.Date; var doo = odl.Datum.Value.Date;
            if ((doo - od).TotalDays < 2) return null;
            var kola = new HashSet<string>(dol.Kola.Intersect(odl.Kola));
            if (kola.Count < 2) return null;
            var poslovi = new HashSet<int>();
            foreach (var b in kola.Take(4))
                foreach (var j in Kolona("SELECT DISTINCT JobID FROM planiranje.tmpJobsPolje WHERE TeretnicaID IS NULL AND JobID IS NOT NULL AND Kolona LIKE 'TL:%' AND TekstIzDokumenta LIKE @b" + Iz(), "@b", "%\"" + b + "\"%"))
                    if (int.TryParse(j, out var ji) && ji != dol.Id && ji != odl.Id) poslovi.Add(ji);
            foreach (var j in poslovi)
            {
                if (Skalar("SELECT ISNULL(StanjeGrupe1, '') FROM planiranje.tmpJobs WHERE ID = @j", "@j", j) as string == StanjePripojen) continue;
                foreach (var z in ZapisiTl(j).Values)
                {
                    if (!DateTime.TryParseExact(z.Datum ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) continue;
                    if (d.Date <= od || d.Date >= doo) continue;
                    var kz = z.Kola.Select(BrojKolaUic.Cifre).Where(x => x.Length == 12).Distinct().ToList();
                    if (kz.Count < 2 || kz.Count(kola.Contains) / (double)Math.Min(kz.Count, kola.Count) < 0.8) continue;
                    return "evidencija: ista kola su " + (z.GrupaPosla == 1 ? "ponovo ušla" : "izašla") + " " + d.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + " (posao " + j + ") – između dolaska i odlaska, dva posla";
                }
            }
            // v3.3.7.1 (2023 + 3495, između njih 3481 HER-SAD 89): kola su često samo u teretnici (zapisi TL Excel-CIM-a nemaju kola) – evidencija i iz
            // aktivnih teretnica drugih poslova; datum teretnice = datum prijema njenog dokumenta
            var teretnice = new Dictionary<int, (int job, int grupa, DateTime datum, List<string> kola)>();
            foreach (var red in Kolona("SELECT CAST(t.ID AS varchar(12)) + '|' + CAST(t.JobID AS varchar(12)) + '|' + CAST(ISNULL(t.Grupa, 0) AS varchar(3)) + '|' + CONVERT(varchar(19), d.Primljeno, 126) + '|' + s.BrojKola"
                     + " FROM planiranje.tmpTeretnica t JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID JOIN planiranje.tmpJobs j ON j.ID = t.JobID"
                     + " WHERE t.JobID NOT IN (@a, @b) AND ISNULL(t.Zamenjena, 0) = 0 AND d.Primljeno >= @od AND d.Primljeno < @do AND ISNULL(j.StanjeGrupe1, '') <> '" + StanjePripojen + "'" + Iz("j"),
                     "@a", dol.Id, "@b", odl.Id, "@od", od.AddDays(1), "@do", doo))
            {
                var x = red.Split('|');
                if (x.Length < 5 || !int.TryParse(x[0], out var tid) || !int.TryParse(x[1], out var jid) || !int.TryParse(x[2], out var gr)
                    || !DateTime.TryParse(x[3], CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)) continue;
                if (!teretnice.TryGetValue(tid, out var t)) teretnice[tid] = t = (jid, gr, dt, new List<string>());
                var cf = BrojKolaUic.Cifre(x[4]);
                if (cf.Length == 12) t.kola.Add(cf);
            }
            return EvidencijaIzTeretnica(od, doo, kola, teretnice.Values);
        }

        /// <summary>
        /// v3.3.7.1: evidencija izlaska iz teretnica drugih poslova – teretnica sa ≥ 80 % istih kola (bar 2) i datumom strogo između dolaska i odlaska.
        /// Čista funkcija (test V3371: 2023 + 3495, 3481 između). Nema – null.
        /// </summary>
        internal static string EvidencijaIzTeretnica(DateTime od, DateTime doo, ICollection<string> kola, IEnumerable<(int job, int grupa, DateTime datum, List<string> kola)> teretnice)
        {
            if (kola == null || kola.Count < 2) return null;
            foreach (var t in (teretnice ?? Enumerable.Empty<(int, int, DateTime, List<string>)>()).OrderBy(x => x.datum))
            {
                if (t.datum.Date <= od.Date || t.datum.Date >= doo.Date) continue;
                var kz = t.kola.Distinct().ToList();
                var isti = kz.Count(kola.Contains);
                if (kz.Count < 2 || isti < 2 || isti / (double)Math.Min(kz.Count, kola.Count) < 0.8) continue;
                return "evidencija: ista kola (" + isti + ") su " + (t.grupa == 2 ? "izašla" : "ponovo ušla") + " " + t.datum.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
                       + " (posao " + t.job + ", teretnica) – između dolaska i odlaska, dva posla";
            }
            return null;
        }

        /// <summary>
        /// v3.3.7.1 (šatl HER-SAD / SAD-HER, noćna provera 9.12.): ista kola para (≥ 80 %, bar 2) su na istoj Stanica2 i u drugom poslu (drugi obrt) – šatl sa
        /// istim kolima; noćna provera ga nikad ne spaja sama (samo predlog + INTERNO). Čista funkcija (test V3371).
        /// </summary>
        internal static string SatlIstaKola(ICollection<string> kolaPara, IEnumerable<(int job, List<string> kola)> drugiPoslovi)
        {
            if (kolaPara == null || kolaPara.Count < 2) return null;
            foreach (var (job, k) in drugiPoslovi ?? Enumerable.Empty<(int, List<string>)>())
            {
                var kz = k.Distinct().ToList();
                var isti = kz.Count(kolaPara.Contains);
                if (kz.Count >= 2 && isti >= 2 && isti / (double)Math.Min(kz.Count, kolaPara.Count) >= 0.8)
                    return "šatl: ista kola (" + isti + ") su na istoj Stanica2 i u poslu " + job + " (drugi obrt) – noćna provera šatl ne spaja sama";
            }
            return null;
        }

        /// <summary>v3.3.7.1: drugi aktivni poslovi iste Stanica2 sa istim kolima kao par (šatl) – samo za noćnu proveru.</summary>
        private string SatlNocna(PosaoZaPar a, PosaoZaPar b)
        {
            var kola = new HashSet<string>(a.Kola.Intersect(b.Kola));
            if (kola.Count < 2 || !a.St2.HasValue) return null;
            var drugi = new List<(int, List<string>)>();
            foreach (var red in Kolona("SELECT CAST(ID AS varchar(12)) + '|' + CAST(ISNULL(Stanica2ID, 0) AS varchar(12)) FROM planiranje.tmpJobs WHERE ID NOT IN (@a, @b) AND Stanica2ID IS NOT NULL" + Aktivan() + Iz(), "@a", a.Id, "@b", b.Id))
            {
                var x = red.Split('|');
                if (x.Length != 2 || !int.TryParse(x[0], out var j) || !int.TryParse(x[1], out var s2)) continue;
                if (GlavnaStanica(s2) != a.St2) continue;
                drugi.Add((j, KolaPosla(j)));
            }
            return SatlIstaKola(kola, drugi);
        }

        /// <summary>
        /// v3.3.7 (A2): razlog zbog kog noćna provera ne spaja (samo predlog + INTERNO) ili null: posao sa NajavaID ili ručnim izmenama, posao čija je napomena
        /// otvorena ručna provera, sumnjiva teretnica (broj kola grupe ≠ broj stavki aktivne teretnice), kola već aktivna u trećem poslu.
        /// </summary>
        private string ZastitaNocne(PosaoZaPar x)
        {
            if (x.Najava) return "posao " + x.Id + " je u najavi (NajavaID)";
            if (x.Rucno) return "posao " + x.Id + " ima ručne izmene";
            var nap = Skalar("SELECT ISNULL(Napomena, '') FROM planiranje.tmpJobs WHERE ID = @j", "@j", x.Id) as string ?? "";
            if (Regex.IsMatch(nap, @"ručn[ua] provera|ručnu proveru|ručna provera", RegexOptions.IgnoreCase)) return "posao " + x.Id + " ima otvorenu ručnu proveru";
            foreach (var t in Kolona("SELECT CAST(t.ID AS varchar(12)) + '|' + CAST(ISNULL(t.Grupa, 0) AS varchar(3)) + '|' + CAST((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID AND ISNULL(s.Otkacena, 0) = 0) AS varchar(12)) FROM planiranje.tmpTeretnica t WHERE t.JobID = @j" + (ImaZamenjena() ? " AND ISNULL(t.Zamenjena, 0) = 0" : ""), "@j", x.Id))
            {
                var d = t.Split('|');
                if (d.Length == 3 && d[1] == x.Grupa.ToString(CultureInfo.InvariantCulture) && x.BrojKola > 0 && int.TryParse(d[2], out var n) && n > 0 && n != x.BrojKola)
                    return "teretnica " + d[0] + " posla " + x.Id + " ima " + n + " stavki, a grupa " + x.BrojKola + " kola (sumnjiva teretnica)";
            }
            return null;
        }

        /// <summary>
        /// v3.3.7 (A2, A5): treći posao u kome su ista kola aktivna – otvoren posao (jedna grupa stigla) koji nije ni jedan od dva posla para, a ima ≥ 80 % istih
        /// kola u istoj grupi. Isti obrt ne može imati ista kola u dva posla; prethodni obrti (zatvoreni poslovi sa obe grupe) se ne broje.
        /// </summary>
        private string KolaUTrecemPoslu(IEnumerable<int> osim, int grupa, ICollection<string> kola)
        {
            if (kola == null || kola.Count < 2) return null;
            var isk = new HashSet<int>(osim);
            foreach (var j in Kolona("SELECT ID FROM planiranje.tmpJobs WHERE StanjeGrupe" + grupa + " = 'STIGLA' AND StanjeGrupe" + (3 - grupa) + " = 'CEKA'" + Iz()).Select(int.Parse))
            {
                if (isk.Contains(j)) continue;
                var k = KolaGrupePosla(j, grupa);
                if (k.Count < 2) continue;
                var isti = kola.Count(k.Contains);
                if (isti / (double)Math.Min(kola.Count, k.Count) >= 0.8) return "ista kola (" + isti + ") su aktivna i u poslu " + j + " (grupa " + grupa + ")";
            }
            return null;
        }

        /// <summary>
        /// v3.3.0 (C1), v3.3.7 (A, 1.1.1): za svaki od zadatih poslova (promenjen u ovom mailu ili noćna provera) traži par druge grupe i spaja.
        /// Spaja se samo kada OBE strane imaju tačno jednog kandidata (jedna drugoj) – 7.12. 07:01 posao 1851 je imao dva kandidata (3488, 3500), a 3488 samo
        /// jednog (1851) pa je spojen. Noćna provera ne spaja zaštićene poslove (ZastitaNocne, kola u trećem poslu) – samo predlog + INTERNO.
        /// Svaki par se navodi jednom. Vraća broj spajanja.
        /// </summary>
        internal int ProveriParove(IEnumerable<int> poslovi, IshodUpisa ishod, string povod)
        {
            if (!ImaKolonu("tmpJobs", "StanjeGrupe1")) return 0;
            var nocna = povod != null && povod.StartsWith("noćna", StringComparison.Ordinal);
            var spojeno = 0;
            var obradjeni = new HashSet<int>();
            var citano = new Dictionary<int, PosaoZaPar>();
            PosaoZaPar Citaj(int id) { if (!citano.TryGetValue(id, out var p)) citano[id] = p = CitajZaPar(id); return p; }
            var kandCache = new Dictionary<int, KandidatiPara>();
            KandidatiPara K(int id) { if (!kandCache.TryGetValue(id, out var k)) kandCache[id] = k = Kandidati(id, Citaj); return k; }
            // A6: isti par (ili isti posao sa više kandidata) se navodi jednom
            var navedeno = new HashSet<string>(StringComparer.Ordinal);
            string KljucPara(int x, int y) => Math.Min(x, y) + "+" + Math.Max(x, y);
            void Javi(string kljuc, string poruka) { if (navedeno.Add(kljuc)) ishod.Interno.Add(poruka); }
            void Predlog(string kljuc, string poruka) { if (navedeno.Add(kljuc)) { ishod.PredloziPara++; ishod.Interno.Add(poruka); } }
            string Opis(KandidatiPara k) => string.Join("; ", k.Pogodci.Select(x => x.b.Id + ": " + x.opis));

            foreach (var a in poslovi.Distinct().OrderBy(x => x).ToList())
            {
                if (obradjeni.Contains(a)) continue;
                var ka = K(a);
                if (ka == null) continue;
                foreach (var (bId, por) in ka.Poruke) Javi(KljucPara(a, bId), por);
                if (ka.Pogodci.Count > 1)
                {
                    Predlog("vise:" + a, "Posao " + a + ": više kandidata za par (" + Opis(ka) + ") – nije spojeno, proveriti.");
                    foreach (var x in ka.Pogodci) navedeno.Add(KljucPara(a, x.b.Id));
                    continue;
                }
                if (ka.Pogodci.Count == 0)
                {
                    // v3.3.7 (1.1.1): samo potvrda (oznaka voza, ID najave, r15) bez kola – predlog, ne spajanje
                    foreach (var (bId, op) in ka.Potvrde)
                        Predlog(KljucPara(a, bId), "Predlog para " + a + " + " + bId + " – " + op + ", Stanica2 " + NazivStanice(ka.P.St2) + "; kola nisu poznata (oznaka, ID i r15 su samo potvrda) – nije spojeno, proveriti.");
                    continue;
                }
                var (b, opis, oc) = ka.Pogodci[0];
                if (navedeno.Contains(KljucPara(a, b.Id)) && obradjeni.Contains(b.Id)) continue;
                // A1: druga strana mora imati tačno jednog kandidata – baš ovaj posao
                var kb = K(b.Id);
                if (kb == null || !Uzajamni(a, ka.Pogodci.Select(x => x.b.Id).ToList(), b.Id, kb.Pogodci.Select(x => x.b.Id).ToList()))
                {
                    var drugi = kb == null ? "" : Opis(kb);
                    Predlog(KljucPara(a, b.Id), "Par poslova " + a + " + " + b.Id + " (" + opis + ") nije spojen – posao " + b.Id + " ima više kandidata za par (" + drugi + "), proveriti.");
                    obradjeni.Add(b.Id);
                    continue;
                }
                var pa = ka.P;
                // A2: noćna provera ne spaja zaštićene poslove – samo predlog + INTERNO
                string zastita = null;
                if (nocna) zastita = ZastitaNocne(pa) ?? ZastitaNocne(b)
                    // v3.3.8 (A1/A2): šatl sa istim kolima u drugom obrtu – noćna provera ga ne spaja sama („noćna provera i upis se ne slažu“)
                    ?? (SatlNocna(pa, b) is string satl ? "noćna provera i upis se ne slažu: " + satl : null);
                // A2/A5: kola već aktivna u trećem poslu (isti obrt) – i za vreme upisa
                zastita = zastita ?? KolaUTrecemPoslu(new[] { a, b.Id }, pa.Grupa, KolaGrupePosla(a, pa.Grupa).ToList()) ?? KolaUTrecemPoslu(new[] { a, b.Id }, b.Grupa, KolaGrupePosla(b.Id, b.Grupa).ToList());
                if (zastita != null)
                {
                    Predlog(KljucPara(a, b.Id), "Predlog para " + a + " + " + b.Id + " (" + opis + ") – nije spojeno (" + povod + "): " + zastita + "; spojiti ručno posle provere.");
                    obradjeni.Add(b.Id);
                    continue;
                }
                // koji ostaje: posao sa NajavaID ili ručno menjanim poljima; oba takva → nema spajanja
                var aZasticen = pa.Najava || pa.Rucno; var bZasticen = b.Najava || b.Rucno;
                if (aZasticen && bZasticen)
                {
                    Predlog(KljucPara(a, b.Id), "Par poslova " + a + " + " + b.Id + " (" + opis + ") – oba posla imaju najavu ili ručne izmene, nije spojeno; spojiti ručno.");
                    continue;
                }
                var ostaje = aZasticen ? pa : bZasticen ? b : (pa.Id < b.Id ? pa : b);
                var pripaja = ostaje == pa ? b : pa;
                navedeno.Add(KljucPara(a, b.Id));
                if (SpojiSaProverom(ostaje.Id, pripaja.Id, pripaja.Grupa, opis + (oc.Napomene.Count > 0 ? "; " + string.Join("; ", oc.Napomene) : "") + " (" + povod + ")", ishod, nocna))
                {
                    foreach (var n in oc.Napomene) ishod.Interno.Add("Posao " + ostaje.Id + " (par sa " + pripaja.Id + "): " + n + ".");
                    spojeno++;
                    kandCache.Clear(); citano.Remove(ostaje.Id); citano.Remove(pripaja.Id);
                }
                obradjeni.Add(a); obradjeni.Add(b.Id);
            }
            ishod.SpojenihParova += spojeno;
            return spojeno;
        }

        /// <summary>
        /// v3.3.7 (1.1.1, tranzit – RO39 3696/3697, Vt 0033 / Vt 0072): dva tranzitna posla u suprotnom smeru (granice zamenjene) – čista funkcija (test V337).
        /// </summary>
        internal static bool TranzitSuprotanSmer(int? s1a, int? s3a, int? s1b, int? s3b) =>
            s1a.HasValue && s3a.HasValue && s1b.HasValue && s3b.HasValue && s1a != s3a && s1a == s3b && s3a == s1b;

        /// <summary>Poruka INTERNO za tranzitni par istih kola (1.1.1) – spajanje tranzita je ručno do 3.3.8.</summary>
        internal static string PorukaTranzitPar(int a, int b, int udeo) =>
            "Predlog para tranzita " + Math.Min(a, b) + " + " + Math.Max(a, b) + " – ista kola (" + udeo + " %) u suprotnom smeru; po pravilu 1.1.1 jedan posao "
            + "(prvi prolaz grupa 1, povratak grupa 2) – automatsko spajanje tranzita nije uključeno (3.3.8), spojiti ručno.";

        /// <summary>
        /// v3.3.7 (1.1.1): tranzitni posao ovog maila i aktivan tranzitni posao u suprotnom smeru sa ≥ 80 % istih kola (tačno jedan) – predlog + INTERNO.
        /// Bez poznatih kola na bilo kojoj strani nema predloga (oznaka i referenca su samo potvrda).
        /// </summary>
        internal void PredloziTranzita(IEnumerable<int> poslovi, IshodUpisa ishod)
        {
            if (!ImaKolonu("tmpJobs", "StanjeGrupe1")) return;
            var navedeno = new HashSet<string>();
            foreach (var a in poslovi.Distinct().ToList())
            {
                var r = Red("SELECT VrstaPosla, Stanica1ID, Stanica3ID, StanjeGrupe1 FROM planiranje.tmpJobs WHERE ID = @id", "@id", a);
                if (r == null || r["VrstaPosla"] as string != "TRANZIT" || r["StanjeGrupe1"] as string == StanjePripojen) continue;
                int? I(IDictionary<string, object> x, string k) => x.TryGetValue(k, out var v) && v is int i ? i : (int?)null;
                var s1 = I(r, "Stanica1ID"); var s3 = I(r, "Stanica3ID");
                if (!s1.HasValue || !s3.HasValue || s1 == s3) continue;
                var kolaA = KolaPosla(a);
                if (kolaA.Count < 2) continue;
                var pogodci = new List<(int id, int udeo)>();
                foreach (var b in Kolona("SELECT ID FROM planiranje.tmpJobs WHERE VrstaPosla = 'TRANZIT' AND ID <> @a AND Stanica1ID = @s3 AND Stanica3ID = @s1" + Aktivan() + Iz(), "@a", a, "@s3", s3.Value, "@s1", s1.Value).Select(int.Parse))
                {
                    var kolaB = KolaPosla(b);
                    if (kolaB.Count < 2) continue;
                    var u = UdeoIstihKola(kolaA, kolaB);
                    if (u >= 0.8) pogodci.Add((b, (int)Math.Round(u * 100)));
                }
                if (pogodci.Count != 1) continue;
                var p = pogodci[0];
                if (!navedeno.Add(Math.Min(a, p.id) + "+" + Math.Max(a, p.id))) continue;
                ishod.PredloziPara++;
                ishod.Interno.Add(PorukaTranzitPar(a, p.id, p.udeo));
            }
        }

        /// <summary>v3.3.7 (A1): par se spaja samo kada obe strane imaju tačno jednog kandidata – jedna drugu (čista funkcija, test V337).</summary>
        internal static bool Uzajamni(int a, IList<int> kandidatiA, int b, IList<int> kandidatiB) =>
            kandidatiA != null && kandidatiB != null && kandidatiA.Count == 1 && kandidatiA[0] == b && kandidatiB.Count == 1 && kandidatiB[0] == a;

        /// <summary>
        /// v3.3.7 (A1): parovi koji se smeju spojiti iz grafa kandidata (posao → kandidati), bez obzira na redosled obrade – samo uzajamno jedini kandidati.
        /// Čista funkcija – isto pravilo koristi ProveriParove (test sa stanjem 1851 / 3488 / 3500 od 7.12.).
        /// </summary>
        internal static List<(int a, int b)> IzaberiParove(IDictionary<int, IList<int>> graf)
        {
            var rez = new List<(int, int)>();
            foreach (var a in graf.Keys.OrderBy(x => x))
            {
                var ka = graf[a];
                if (ka == null || ka.Count != 1) continue;
                var b = ka[0];
                if (b < a && graf.ContainsKey(b)) continue;   // par se navodi jednom (A6)
                if (graf.TryGetValue(b, out var kb) && Uzajamni(a, ka, b, kb)) rez.Add((Math.Min(a, b), Math.Max(a, b)));
            }
            return rez.Distinct().ToList();
        }

        /// <summary>
        /// v3.3.7 (A4, A5): spajanje u tački čuvanja transakcije – posle spajanja ista kola ne smeju biti aktivna u dve grupe dva posla; ako jesu, spajanje se
        /// vraća (ROLLBACK do tačke čuvanja) i šalje se INTERNO. Svako noćno spajanje ide u INTERNO (SpojiPoslove).
        /// </summary>
        private bool SpojiSaProverom(int keep, int drop, int g, string opis, IshodUpisa ishod, bool nocna)
        {
            var nInt = ishod.Interno.Count; var nPro = ishod.Promene.Count; var nIzm = ishod.IzmenjenihPoslova;
            var biloNovi = noviPosloviMaila.Contains(drop); int? grDok = grupaDokumenata.TryGetValue(drop, out var gd) ? gd : (int?)null;
            Izvrsi("SAVE TRANSACTION par_spajanje");
            SpojiPoslove(keep, drop, g, opis, ishod);
            var inv = KolaUTrecemPoslu(new[] { keep, drop }, 1, KolaGrupePosla(keep, 1).ToList()) ?? KolaUTrecemPoslu(new[] { keep, drop }, 2, KolaGrupePosla(keep, 2).ToList());
            if (inv == null) return true;
            Izvrsi("ROLLBACK TRANSACTION par_spajanje");
            ishod.Interno.RemoveRange(nInt, ishod.Interno.Count - nInt);
            ishod.Promene.RemoveRange(nPro, ishod.Promene.Count - nPro);
            ishod.IzmenjenihPoslova = nIzm;
            if (biloNovi) noviPosloviMaila.Add(drop);
            if (grDok.HasValue) grupaDokumenata[drop] = grDok.Value;
            ishod.PredloziPara++;
            ishod.Interno.Add("Par poslova " + keep + " + " + drop + " (" + opis + ") – spajanje vraćeno: posle spajanja " + inv + " – ista kola ne smeju biti u dva posla; proveriti ručno.");
            return false;
        }

        /// <summary>
        /// v3.3.2 (C3, posao 2292: grupa 1 Portogruaro → Sombor bez tare, grupa 2 tara 574,68): CUV-CUV (obe grupe prazna kola) sa istim kolima (≥ 80 %) –
        /// prazna tara grupe se uzima iz druge grupe, bruto = tara (neto 0), poreklo IZRACUNATO. Upisana vrednost se ne menja.
        /// </summary>
        private void TaraIzDrugeGrupe(int jobId, IshodUpisa ishod)
        {
            var stari = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", jobId);
            if (stari == null || !(stari.TryGetValue("VrstaPosla", out var vp) && vp as string == "CUV-CUV")) return;
            var tl = ZapisiTl(jobId).Values.ToList();
            var k1 = tl.Where(z => z.GrupaPosla == 1).SelectMany(z => z.Kola).Select(BrojKolaUic.Cifre).Distinct().ToList();
            var k2 = tl.Where(z => z.GrupaPosla == 2).SelectMany(z => z.Kola).Select(BrojKolaUic.Cifre).Distinct().ToList();
            foreach (var t in Kolona("SELECT ID FROM planiranje.tmpTeretnica WHERE JobID = @j AND ISNULL(Zamenjena, 0) = 0", "@j", jobId).Select(int.Parse))
            {
                var g = Skalar("SELECT Grupa FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", t);
                var kola = Kolona("SELECT BrojKola FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", t).Select(BrojKolaUic.Cifre).ToList();
                if (g is byte gb && gb == 1) k1 = k1.Concat(kola).Distinct().ToList(); else if (g is byte gb2 && gb2 == 2) k2 = k2.Concat(kola).Distinct().ToList();
            }
            if (k1.Count == 0 || k2.Count == 0 || UdeoIstihKola(k1, k2) < 0.8) return;
            decimal? D(string k) => stari.TryGetValue(k, out var v) && v != null && !(v is DBNull) ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : (decimal?)null;
            for (int g = 1; g <= 2; g++)
            {
                var drugi = 3 - g;
                if (D("Tara" + g) is decimal tg && tg > 0) continue;
                if (!(D("Tara" + drugi) is decimal td && td > 0)) continue;
                if ((D("Neto" + g) ?? 0) > 0) continue;
                var p = new PodaciPosla();
                var opis = "tara grupe " + drugi + " (ista prazna kola, " + (int)Math.Round(UdeoIstihKola(k1, k2) * 100) + " %)";
                p.Postavi("Tara" + g, td, opis, "izračunato", 90);
                var promene = new List<string> { "Tara" + g };
                if (!(D("Bruto" + g) is decimal bg && bg > 0)) { p.Postavi("Bruto" + g, td, "bruto = tara (prazna kola, neto 0)", "izračunato", 90); promene.Add("Bruto" + g); }
                PrimeniPromene(jobId, stari, p, promene, Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", jobId), null, RazlogIstorije("IZRACUNATO", "SPISAK_KOLA"), null);
                ishod.Napomene.Add("Posao " + jobId + ", grupa " + g + ": " + opis + " – Tara" + g + " = " + td.ToString("0.###", CultureInfo.InvariantCulture) + " t (izračunato)");
            }
        }

        private string NazivPartnera(int id) => sif?.Partneri.FirstOrDefault(p => p.PaSifra == id) is PartnerZapis z ? id + " " + z.PaNaziv : id.ToString();

        /// <summary>
        /// v3.3.0 (C3), v3.3.1 (A, B3): pravilo spajanja – koje kolone posla koji ostaje (<paramref name="k"/>) dobijaju vrednost pripojene grupe
        /// <paramref name="g"/> posla <paramref name="d"/>. Kolone grupe i strane grupe (grupa 1: otpravna, Stanica1, PreuzimaOd; grupa 2: uputna, Stanica3,
        /// PredajeOperateru) iz pripojenog posla kada nisu prazne; pošiljalac/primalac grupe; zajedničke kolone samo kada su prazne; ručne kolone se ne
        /// diraju, osim ručne uputne (otpravne) jednake Stanici2 (A1–A3). Ista pravila mora da ima i SQL spajanje (Ispravka_poslova_*.sql) – test V331.
        /// Čista funkcija (bez baze) – koristi je i suva provera SQL skripti.
        /// </summary>
        internal static Dictionary<string, object> PlanSpajanja(IDictionary<string, object> k, IDictionary<string, object> d, int g, ISet<string> rucno,
            Func<string, object, string> opis, List<string> poruke, Dictionary<string, string> napomeneKolona)
        {
            bool Prazno(object v) => v == null || v is DBNull || (v is string s0 && s0.Length == 0);
            object V(IDictionary<string, object> r, string c) => r.TryGetValue(c, out var v) ? v : null;
            var ruc = new HashSet<string>(rucno ?? new HashSet<string>(), StringComparer.OrdinalIgnoreCase);
            var kolone = new List<string>();
            kolone.AddRange(KoloneGrupeSpoj.Select(x => x + g).Where(k.ContainsKey));
            kolone.AddRange(g == 1 ? new[] { "OtpravnaID", "Stanica1ID", "PreuzimaOdID" } : new[] { "UputnaID", "Stanica3ID", "PredajeOperateruID" });
            if (k.ContainsKey("PosiljalacID" + g)) kolone.AddRange(new[] { "PosiljalacID" + g, "PrimalacID" + g });
            // v3.3.1 (A1–A3): strana pripojene grupe (grupa 2: uputna, grupa 1: otpravna) zamenjuje ručnu vrednost samo kada je ona jednaka Stanici2
            var stranaPara = g == 2 ? "UputnaID" : "OtpravnaID";
            if (ruc.Contains(stranaPara) && V(d, stranaPara) is int dSi && !(V(k, stranaPara) is int kSi && kSi == dSi))
            {
                if (UpisUBazu.RucnaStranaSmePar(stranaPara, V(k, stranaPara), V(k, "Stanica2ID")))
                {
                    ruc.Remove(stranaPara);
                    var t = UpisUBazu.PorukaRucnaStranaPara(stranaPara, opis(stranaPara, V(k, stranaPara)), opis(stranaPara, dSi));
                    napomeneKolona?.Add(stranaPara, t);
                    poruke?.Add(t);
                }
                else poruke?.Add(stranaPara + " je ručno " + opis(stranaPara, V(k, stranaPara)) + " i ostaje; predlog: " + (g == 2 ? "uputna odlaska " : "otpravna dolaska ") + opis(stranaPara, dSi));
            }
            var postavi = new Dictionary<string, object>();
            foreach (var c in kolone.Where(c => d.ContainsKey(c) && !ruc.Contains(c)))
                if (!Prazno(d[c])) postavi[c] = d[c];
            foreach (var c in ZajednickeKolone.Where(c => k.ContainsKey(c) && d.ContainsKey(c) && !ruc.Contains(c)))
                if (Prazno(k[c]) && !Prazno(d[c])) postavi[c] = d[c];
            if (k.ContainsKey("KPTovarniList") && V(d, "KPTovarniList") is bool kpd && kpd && !(V(k, "KPTovarniList") is bool kpk && kpk)) postavi["KPTovarniList"] = true;
            if (V(d, "ImaGreske") is bool gd && gd && !(V(k, "ImaGreske") is bool gk && gk)) postavi["ImaGreske"] = true;
            // v3.3.6 (O): ručna napomena korisnika grupe prelazi sa grupom; obe napomene iste grupe → spojen tekst sa oznakom izvora + INTERNO
            var nk = "NapomenaKorisnika" + g;
            if (k.ContainsKey(nk) && V(d, nk) is string nd && nd.Trim().Length > 0)
            {
                var nkk = V(k, nk) as string;
                if (string.IsNullOrWhiteSpace(nkk)) postavi[nk] = nd;
                else if (nkk.Trim() != nd.Trim())
                {
                    var izDrop = V(d, "ID") is object idd ? Convert.ToString(idd, System.Globalization.CultureInfo.InvariantCulture) : "?";
                    var spojeno = nkk.TrimEnd() + "\n[iz posla " + izDrop + "] " + nd.Trim();
                    postavi[nk] = spojeno.Length > 1000 ? spojeno.Substring(0, 1000) : spojeno;
                    poruke?.Add("obe grupe " + g + " imaju napomenu korisnika – spojen tekst (iz posla " + izDrop + "); proveriti");
                }
            }
            postavi["StanjeGrupe" + g] = "STIGLA";
            return postavi;
        }

        /// <summary>
        /// v3.3.0 (C3): posao <paramref name="drop"/> (samo grupa <paramref name="g"/>) se pripaja poslu <paramref name="keep"/>: kolone grupe, kolone strane
        /// te grupe (grupa 1: otpravna, Stanica1, PreuzimaOd; grupa 2: uputna, Stanica3, PredajeOperateru), pošiljalac i primalac grupe; zajedničke kolone samo
        /// kada su prazne. Zapisi TL, poreklo, teretnice, dokumenti, događaji i istorija prelaze na posao koji ostaje; drugi posao se briše (DELETE).
        /// Ručno izmenjena polja posla koji ostaje se ne diraju.
        /// </summary>
        private void SpojiPoslove(int keep, int drop, int g, string opis, IshodUpisa ishod)
        {
            var k = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", keep);
            var d = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", drop);
            var rucno = new HashSet<string>(Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", keep), StringComparer.OrdinalIgnoreCase);
            var napomeneKolona = new Dictionary<string, string>();
            var poruke = new List<string>();
            var postavi = PlanSpajanja(k, d, g, rucno, VrednostZaRazliku, poruke, napomeneKolona);
            foreach (var t in poruke) ishod.Interno.Add("Posao " + keep + " – " + t + ".");
            // zapisi TL i poreklo prelaze na posao koji ostaje (poreklo kolona koje se upisuju zamenjuje staro)
            foreach (var c in postavi.Keys.ToList())
                Izvrsi("DELETE FROM planiranje.tmpJobsPolje WHERE JobID = @k AND TeretnicaID IS NULL AND Kolona = @c; UPDATE planiranje.tmpJobsPolje SET JobID = @k WHERE JobID = @d AND TeretnicaID IS NULL AND Kolona = @c",
                    "@k", keep, "@d", drop, "@c", c);
            Izvrsi("UPDATE planiranje.tmpJobsPolje SET JobID = @k WHERE JobID = @d AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%' AND Kolona NOT IN (SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @k AND TeretnicaID IS NULL)",
                "@k", keep, "@d", drop);
            // vrsta posla iz zapisa TL obe grupe; grupa samo sa spiskom: CUV (prazna) / CIM
            var grupe = Grupe(ZapisiTl(keep).Values);
            var (vrsta, _, _) = VrstaPosla(grupe);
            if (vrsta == "NEPOTPUN")
            {
                string Obr(int gi)
                {
                    if (grupe[gi - 1].Count > 0) return grupe[gi - 1].Any(z => string.Equals(z.Obrazac, "CIM", StringComparison.OrdinalIgnoreCase)) ? "CIM" : grupe[gi - 1].All(z => z.Prazna) ? "CUV" : "CIM";
                    var prazna = Skalar("SELECT CASE WHEN EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID IN (@k, @d) AND t.Grupa = @g AND ISNULL(s.VRNP, '') NOT LIKE '992%') THEN 0 ELSE 1 END",
                        "@k", keep, "@d", drop, "@g", (byte)gi) is int pz && pz == 1;
                    return prazna ? "CUV" : "CIM";
                }
                vrsta = Obr(1) + "-" + Obr(2);
            }
            postavi["VrstaPosla"] = vrsta;
            var set = string.Join(", ", postavi.Keys.Select((c, i) => c + " = @p" + i));
            var arg = new List<object> { "@id", keep };
            var ii = 0; foreach (var c in postavi.Keys) { arg.Add("@p" + ii++); arg.Add(postavi[c] ?? DBNull.Value); }
            Izvrsi("UPDATE planiranje.tmpJobs SET " + set + ", Izmenjeno = SYSDATETIME(), Izmenio = @kor WHERE ID = @id", arg.Concat(new object[] { "@kor", Korisnik }).ToArray());
            var najave = NajavePosla(keep);
            foreach (var c in postavi.Keys.Where(x => x != "StanjeGrupe" + g && x != "VrstaPosla"))
            {
                // v3.3.6 (M, tačka 4): spajanje para menja grupu koja je već u najavi – oznaka „posle najave“
                var pn = c.StartsWith("NapomenaKorisnika", StringComparison.Ordinal) ? null : NajavaZaKolonu(c, najave);
                if (pn != null) ZabeleziPosleNajave(keep, pn.Value.grupe, c + " " + VrednostZaRazliku(c, k.TryGetValue(c, out var s0) ? s0 : null) + " → " + VrednostZaRazliku(c, postavi[c]) + " (spajanje sa poslom " + drop + ")");
                Istorija(keep, null, c, Tekst(k.TryGetValue(c, out var st) ? st : null), Tekst(postavi[c]), null, "PAR_GRUPA",
                    PodaciPosla.Skrati("iz posla " + drop + " (grupa " + g + ")" + (napomeneKolona.TryGetValue(c, out var nk) ? ": " + nk : "") + (pn != null ? "; " + pn.Value.napomena : ""), 400));
            }
            // teretnice, dokumenti, događaji, istorija
            Izvrsi("UPDATE planiranje.tmpTeretnica SET JobID = @k WHERE JobID = @d", "@k", keep, "@d", drop);
            Izvrsi("UPDATE planiranje.tmpDokument SET JobID = @k WHERE JobID = @d", "@k", keep, "@d", drop);
            if (Skalar("SELECT OBJECT_ID(N'planiranje.tmpJobsDogadjaj', N'U')") != null) Izvrsi("UPDATE planiranje.tmpJobsDogadjaj SET JobID = @k WHERE JobID = @d", "@k", keep, "@d", drop);
            // v3.3.7 (A3): istorija pripojenog posla ostaje uz njega (svi stari redovi), novi red na oba posla
            // v3.3.7 (A3): pripojen posao se NE briše – zatvara se (stanje obe grupe PRIPOJEN, ključ pošiljke sa oznakom, napomena „pripojen poslu X, vreme“)
            // i ostaje u bazi sa svim svojim poljima; zapisi TL koji su ostali (isti već postoje na poslu koji ostaje) se uklanjaju da ga dosije ne bi našao
            var vreme = DateTime.Now.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
            Izvrsi("DELETE FROM planiranje.tmpJobsPolje WHERE JobID = @d AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%'", "@d", drop);
            Izvrsi("UPDATE planiranje.tmpJobs SET StanjeGrupe1 = @s, StanjeGrupe2 = @s, KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN ' + CAST(@k AS nvarchar(12)) + N': ' + KljucPosiljke, 200) END,"
                   + " Napomena = LEFT(@n + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000)"
                   + (ImaKolonu("tmpJobs", "PripojenPoslu") ? ", PripojenPoslu = @k" : "") + ", Izmenjeno = SYSDATETIME(), Izmenio = @kor WHERE ID = @d",
                "@s", StanjePripojen, "@k", keep, "@d", drop, "@n", "Pripojen poslu " + keep + ", " + vreme + " (grupa " + g + "): " + PodaciPosla.Skrati(opis, 300), "@kor", Korisnik);
            var nap = NapomenaRedovi(k["Napomena"] as string, new[] { "Spojen sa poslom " + drop + " (grupa " + g + "): " + opis });
            if (nap != null) Izvrsi("UPDATE planiranje.tmpJobs SET Napomena = @n WHERE ID = @id", "@n", nap, "@id", keep);
            Istorija(keep, null, null, null, null, null, "PAR_GRUPA", PodaciPosla.Skrati("posao " + drop + " (grupa " + g + ") pripojen poslu " + keep + ": " + opis + "; posao " + drop + " je zatvoren (" + StanjePripojen + "), nije obrisan", 400));
            Istorija(drop, null, null, null, null, null, "PAR_GRUPA", PodaciPosla.Skrati("pripojen poslu " + keep + " (" + vreme + "): " + opis, 400));
            noviPosloviMaila.Remove(drop); grupaDokumenata.Remove(drop);
            ishod.Interno.Add("Posao " + drop + " (grupa " + g + ") pripojen poslu " + keep + " – " + opis + "; posao " + drop + " je zatvoren (pripojen), nije obrisan.");
            ishod.SpajanjaParova.Add(keep + " ← " + drop + " (grupa " + g + "): " + opis);
            ishod.Promene.Add("posao " + keep + ": spojen sa poslom " + drop + " (grupa " + g + ")");
            ishod.IzmenjenihPoslova++;
        }

        /// <summary>
        /// v3.3.0 (C1): noćna provera – svi otvoreni poslovi (ovog izvora) koji imaju samo jednu grupu; jedna transakcija. Vraća ishod (spajanja, predlozi).
        /// </summary>
        public IshodUpisa ProveriSveParove() => ProveriSveParove(false);

        /// <summary>v3.3.7.1: <paramref name="suvo"/> – ista provera, na kraju ROLLBACK (ništa se ne menja; prilozi se ne premeštaju).</summary>
        public IshodUpisa ProveriSveParove(bool suvo)
        {
            var ishod = new IshodUpisa();
            ishodUpisa = ishod;
            c = Otvori(konekcija);
            try
            {
                if (sif == null) Sifarnici = Sifarnici.Ucitaj(c, log, null, Prefiks);
                tx = c.BeginTransaction(IsolationLevel.ReadCommitted);
                Izvrsi("SET CONTEXT_INFO " + KontekstIzvora(Izvor));
                Iz(); ImaZamenjena(); TaraDozvoljavaNull(); ImaKolonu("tmpJobs", "StanjeGrupe1"); ImaKolonu("tmpJobs", "PosiljalacID1"); ImaKolonu("tmpJobs", "PripojenPoslu");
                try
                {
                    var ids = Kolona("SELECT ID FROM planiranje.tmpJobs WHERE ((StanjeGrupe1 = 'STIGLA' AND StanjeGrupe2 = 'CEKA') OR (StanjeGrupe2 = 'STIGLA' AND StanjeGrupe1 = 'CEKA'))" + Iz())
                        .Select(int.Parse).ToList();
                    ProveriParove(ids, ishod, "noćna provera");
                    if (suvo) tx.Rollback(); else tx.Commit();
                }
                catch { try { tx.Rollback(); } catch { } throw; }
            }
            finally { tx?.Dispose(); c.Dispose(); tx = null; c = null; }
            return ishod;
        }
    }
}
