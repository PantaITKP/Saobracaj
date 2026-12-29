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
        private int? GlavnaStanica(int? id)
        {
            var c = Cvor(id.HasValue && sif != null && sif.Duplikati.TryGetValue(id.Value, out var g) ? g : id);
            return sif != null ? Cvor(sif.CvorZaPoredjenje(c)) : c;   // v3.6.0 (A6a, C2.3): Niš = Niš ranžirna, dupli red istog naziva i države
        }

        /// <summary>v3.6.0 (A6a): dve različite stanice istog čvora (Niš / Niš ranžirna) – tekst za INTERNO uz par; inače null.</summary>
        private string RazliciteStaniceIstogCvora(int? a, int? b)
        {
            if (!a.HasValue || !b.HasValue || a == b || Cvor(a) == Cvor(b) || GlavnaStanica(a) != GlavnaStanica(b)) return null;
            if (sif != null && sif.Duplikati.TryGetValue(a.Value, out var da) && da == b) return null;
            string Ime(int x) => sif?.Stanice.FirstOrDefault(s => s.Id == x)?.Opis ?? x.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return "Stanica2 dolaska " + Ime(a.Value) + " (" + a + ") i odlaska " + Ime(b.Value) + " (" + b + ") su isti čvor za par (v3.6.0 A6a) – stanice posla nisu menjane, proveriti";
        }

        /// <summary>v3.3.5 (B10, odluka 2.12., R-L228): Bor (OP_Stanice 55) i Bor teretna (56) su isti čvor za Stanica2 i spajanje – upisuje se 56.</summary>
        internal const int BorStanica = 55, BorTeretna = 56;

        internal static int? Cvor(int? id) => id == BorStanica ? BorTeretna : id;

        /// <summary>v3.8.5 (B2, N149): stanice istog mesta (OP_Stanice) – Pančevo: glavna, varoš, Vojlovica, teretna, …</summary>
        private static readonly int[][] StaniceIstogMesta = { new[] { 247, 405, 406, 1079, 1455, 1605, 954 } };

        /// <summary>v3.8.5 (B2): dve stanice su ista ili u istom mestu. Samo uz istu oznaku voza i ista kola znači isti obrt (<see cref="IstoMestoIOznaka"/>). Čista funkcija.</summary>
        internal static bool IstoMesto(int? a, int? b) =>
            a.HasValue && b.HasValue && (a == b || StaniceIstogMesta.Any(m => m.Contains(a.Value) && m.Contains(b.Value)));

        /// <summary>
        /// v3.8.5 (B2): zajednička oznaka voza dva pravca – oznaka iz reference (slova i cifre, „SDEE17“; ne broj ugovora ili ponude) koja postoji i na drugoj strani
        /// (referenca, ime fajla lista). null = nema je. Čista funkcija.
        /// </summary>
        internal static string ZajednickaOznaka(IEnumerable<string> refA, IEnumerable<string> tekstA, IEnumerable<string> refB, IEnumerable<string> tekstB)
        {
            List<string> O(IEnumerable<string> r) => (r ?? Enumerable.Empty<string>()).Select(x => Regex.Replace((x ?? "").Trim().ToUpperInvariant(), @"^EX\s?", ""))
                .Where(x => !Regex.IsMatch(x, @"^(KP|RC|PONUD|OFFER|UGOVOR|CONTRACT)")).Select(NormOznaka)
                .Where(x => x.Length >= 4 && x.Length <= 14 && x.Any(char.IsDigit) && x.Any(char.IsLetter)).Distinct().ToList();
            HashSet<string> T(IEnumerable<string> r, IEnumerable<string> t) => new HashSet<string>(O(r).Concat((t ?? Enumerable.Empty<string>())
                .SelectMany(x => Regex.Split((x ?? "").ToUpperInvariant(), @"[^A-Z0-9]+")).Select(x => Regex.Replace(x, @"^EX(?=[A-Z]{2,}\d)", ""))));
            var a = T(refA, tekstA); var b = T(refB, tekstB);
            return O(refA).FirstOrDefault(b.Contains) ?? O(refB).FirstOrDefault(a.Contains);
        }

        /// <summary>v3.8.5 (B2): različita Stanica2 ne razdvaja par kada su stanice u istom mestu, kola ≥ 80 % ista i oznaka voza ista. Vraća oznaku ili null. Čista funkcija.</summary>
        internal static string IstoMestoIOznaka(int? st2A, int? st2B, double udeoKola, string oznaka) =>
            udeoKola >= 0.8 && oznaka != null && st2A != st2B && IstoMesto(st2A, st2B) ? oznaka : null;

        private static string PorukaIstogMesta(string oznaka) => "Stanica2 dolaska i odlaska su u istom mestu, oznaka voza " + oznaka + " i kola su ista – jedan posao, Stanica2 je sa tovarnog lista odlaska; proveriti (v3.8.5 B2)";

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
            /// <summary>v3.3.14 (B2, O4): datum dolaska po poslednjem dokumentu grupe – za razmak i prikaz; hronologija para (1.1.1) ostaje po <see cref="Datum"/>.</summary>
            public DateTime? DatumPoslednji;
            /// <summary>v3.4.0 (A13, odluka 16.12. t. 8): utovarno mesto pravca ove grupe (UtovarnoMesto1ID / 2ID, OP_932) – glavna stanica; null kada nije upisano.</summary>
            public int? Um;
            /// <summary>v3.6.0 (A16 N43): „ex &lt;voz&gt;“ odlaska iz napomene posla („ex voza: Budamar Coal 21“).</summary>
            public List<string> Ex = new List<string>();
            /// <summary>v3.8.5 (B2): imena fajlova tovarnih listova posla – za istu oznaku voza.</summary>
            public List<string> Fajlovi = new List<string>();
        }

        private PosaoZaPar CitajZaPar(int id)
        {
            if (zabranjeniZaPar.Contains(id)) return null;   // v3.8.4 (A1)
            var r = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", id);
            if (r == null || !r.ContainsKey("StanjeGrupe1")) return null;
            var s1 = r["StanjeGrupe1"] as string; var s2 = r["StanjeGrupe2"] as string;
            int g = s1 == "STIGLA" && s2 == "CEKA" ? 1 : s2 == "STIGLA" && s1 == "CEKA" ? 2 : 0;
            if (g == 0) return null;
            int? I(string k) => r.TryGetValue(k, out var v) && v is int i ? i : (int?)null;
            var p = new PosaoZaPar
            {
                Id = id, Grupa = g, St2 = GlavnaStanica(I("Stanica2ID")), Ponuda = Convert.ToString(r["BrojPonude"] is DBNull ? "" : r["BrojPonude"] ?? "").Trim(),
                Ref = r["Referenca"] as string ?? "", Najava = I("NajavaID1").HasValue || I("NajavaID2").HasValue, Ex = ExIzNapomene(r.TryGetValue("Napomena", out var nap0) ? nap0 as string : null),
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
            // v3.4.0 (A13): utovarno mesto pravca grupe (kolona postoji od OP_932)
            p.Um = GlavnaStanica(I("UtovarnoMesto" + g + "ID"));
            // v3.3.4 (B): podaci za ista pravila para u oba prolaza (OceniPar)
            var tlG = tl.Where(z => z.GrupaPosla == g).ToList();
            // broj kola grupe: kolona posla, inače zbir broja kola iz zapisa listova (spisak se upisuje posle listova istog maila)
            p.BrojKola = I("BrojKola" + g) ?? tlG.Sum(z => z.BrojKola);
            foreach (var x in VozoviIzTeksta(p.Ref)) p.Vozovi.Add(x);
            foreach (var z in tlG) foreach (var x in VozoviIzTeksta(z.Ref)) p.Vozovi.Add(x);
            foreach (var f in Kolona("SELECT DISTINCT ISNULL(ImeFajla, '') FROM planiranje.tmpDokument WHERE JobID = @j AND TipDokumenta IN ('CIM', 'CUV')", "@j", id))
            {
                p.Fajlovi.Add(f);
                foreach (var x in VozoviIzTeksta(f)) p.Vozovi.Add(x);
            }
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
            // v3.3.14 (B2, O4 15.12.): poslednji dokument grupe (i spisak drugog dela voza – 4589: listovi 11.12., spisak 13.12.) ažurira datum dolaska
            var poslednji = g == 1 ? Kolona(@"SELECT CONVERT(varchar(19), MAX(d.Primljeno), 126) FROM planiranje.tmpDokument d
WHERE d.Primljeno IS NOT NULL AND (d.ID IN (SELECT t.DokumentID FROM planiranje.tmpTeretnica t WHERE t.JobID = @j AND t.Grupa = 1)
   OR d.ID IN (SELECT s.DokumentID FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND t.Grupa = 1)
   OR (d.JobID = @j AND d.TipDokumenta IN ('CIM', 'CUV', 'kopija_lista', 'K501')))", "@j", id)
                .Select(x => DateTime.TryParse(x, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null).FirstOrDefault(d => d.HasValue) : null;
            p.Datum = DatumGrupe(g, datumi, prijem);
            p.DatumPoslednji = DatumGrupe(g, datumi, prijem, poslednji);
            return p;
        }

        /// <summary>
        /// v3.3.7.1: datum grupe za pravila para – datum dokumenta iz zapisa TL (dolazak najkasniji, odlazak najraniji); bez njega datum prijema dokumenta
        /// teretnice grupe (isto pravilo). Ni jedno – null. Čista funkcija (test V3371).
        /// </summary>
        internal static DateTime? DatumGrupe(int grupa, IEnumerable<DateTime> datumiTl, IEnumerable<DateTime> prijemTeretnice, DateTime? poslednjiDokument = null)
        {
            var l = (datumiTl ?? Enumerable.Empty<DateTime>()).ToList();
            if (l.Count == 0) l = (prijemTeretnice ?? Enumerable.Empty<DateTime>()).Select(d => d.Date).ToList();
            // v3.3.14 (B2, O4): dolazak – prijem poslednjeg dokumenta grupe kada je kasniji (voz u više delova); odlazak ostaje najraniji.
            // Koristi se samo za razmak dana i prikaz (DatumPoslednji) – hronologija para ostaje po datumu lista (konzervativno, pitanje O4a)
            if (grupa == 1 && poslednjiDokument.HasValue) l.Add(poslednjiDokument.Value.Date);
            if (l.Count == 0) return null;
            return grupa == 1 ? l.Max() : l.Min();
        }

        /// <summary>
        /// v3.4.0 (A13, odluka korisnika 16.12. t. 8 „utovarno mesto pri spajanju pravaca – u ovoj verziji“): dva pravca su na istom mestu kada je Stanica2 ista,
        /// ili je Stanica2 jednog = utovarno mesto drugog („Šid (u.m. Kukujevci)“ 381/1572 + „Kukujevci“ 1572), ili je utovarno mesto isto. Kola ≥ 80 % i
        /// dalje odlučuju (OceniPar). Vrednosti su već glavne stanice (<see cref="GlavnaStanica"/>). Čista funkcija.
        /// </summary>
        internal static bool IstoMestoPara(int? st2A, int? umA, int? st2B, int? umB) =>
            (st2A.HasValue && st2A == st2B) || (st2A.HasValue && st2A == umB) || (st2B.HasValue && st2B == umA) || (umA.HasValue && umA == umB);

        /// <summary>v3.3.7 (A3): stanje obe grupe posla koji je pripojen drugom poslu – posao se ne briše, ostaje u bazi sa svim poljima.</summary>
        internal const string StanjePripojen = "PRIPOJEN";

        /// <summary>v3.3.7 (A3): uslov „posao nije pripojen drugom“ za upite nad tmpJobs (kolona StanjeGrupe1 se proverava pre prvog čitača).</summary>
        private string Aktivan(string alias = null) =>
            imaKolonu.TryGetValue("tmpJobs.StanjeGrupe1", out var ima) && ima ? " AND ISNULL(" + (alias != null ? alias + "." : "") + "StanjeGrupe1, '') <> '" + StanjePripojen + "' AND NOT (" + UslovOtkazan(alias) + ")" : "";

        /// <summary>
        /// v3.8.4 (K2, odluka korisnika „Kada je dosla informacija da je voz otkazan, onda se menja status I otkazuje, nema vise izmena na tom job-u“): posao je otkazan
        /// kada je jedna grupa OTKAZANO, a druga nije stigla. Takav posao agent više ne menja, ne dopunjuje i ne spaja.
        /// </summary>
        internal static string UslovOtkazan(string alias = null)
        {
            var a = alias != null ? alias + "." : "";
            string G(int g) => "ISNULL(" + a + "StanjeGrupe" + g + ", '')";
            return G(1) + " = '" + StanjeOtkazano + "' AND " + G(2) + " <> 'STIGLA' OR " + G(2) + " = '" + StanjeOtkazano + "' AND " + G(1) + " <> 'STIGLA'";
        }

        /// <summary>v3.8.4 (K2): isto pravilo nad pročitanim stanjem (test bez baze).</summary>
        internal static bool Otkazan(string stanje1, string stanje2) =>
            stanje1 == StanjeOtkazano && stanje2 != "STIGLA" || stanje2 == StanjeOtkazano && stanje1 != "STIGLA";

        /// <summary>v3.8.4 (K2): posao u bazi je otkazan.</summary>
        private bool Otkazan(int id) =>
            imaKolonu.TryGetValue("tmpJobs.StanjeGrupe1", out var ima) && ima && Skalar("SELECT 1 FROM planiranje.tmpJobs WHERE ID = @j AND (" + UslovOtkazan() + ")", "@j", id) != null;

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
                // v3.4.0 (A13, odluka 16.12. t. 8): isto mesto = ista Stanica2, Stanica2 jednog = utovarno mesto drugog, ili isto utovarno mesto
                var drugaSt2 = !IstoMestoPara(pa.St2, pa.Um, pb.St2, pb.Um);
                if (drugaSt2 && !IstoMesto(pa.St2, pb.St2)) continue;
                // v3.3.4 (B2), v3.3.7 (1.1.1): ista pravila u oba prolaza – OceniPar
                var dol = pa.Grupa == 1 ? pa : pb; var odl = pa.Grupa == 1 ? pb : pa;
                var oc = OceniPar(StranaIzPosla(dol), StranaIzPosla(odl), false, NazivPartnera);
                // v3.8.5 (B2): druga stanica istog mesta samo uz ista kola i istu oznaku voza
                if (drugaSt2)
                {
                    var oznM = IstoMestoIOznaka(pa.St2, pb.St2, oc.Udeo, ZajednickaOznaka(new[] { pa.Ref }, pa.Fajlovi, new[] { pb.Ref }, pb.Fajlovi));
                    if (oznM == null) continue;
                    oc.Znaci.Add(PorukaIstogMesta(oznM));
                }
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
            return EvidencijaIzTeretnica(od, doo, kola, teretnice.Values) ?? OdlazakSatlaBezKola(dol, odl, od, doo);
        }

        /// <summary>
        /// v3.8.0 (N59, R-L645 – 4567 297F 21.12. → grupa 2 posla 3209 (dolazak 279E 01.12.), a 11.12. je otišao 4836 297F istog šatla bez spiska kola):
        /// odlazak istog šatla (ista Stanica2 – čvor, isti osnovni broj voza kao dolazak ili odlazak para) čija kola nisu poznata, strogo između dolaska i
        /// odlaska para, je dokaz mogućeg međuobrta – nejasno = dva posla + INTERNO (odluka 20.12.).
        /// </summary>
        private string OdlazakSatlaBezKola(PosaoZaPar dol, PosaoZaPar odl, DateTime od, DateTime doo)
        {
            var st2 = dol.St2 ?? odl.St2;
            var vozovi = new HashSet<string>(dol.Vozovi.Concat(odl.Vozovi).Concat(VozoviIzTeksta(dol.Ref)).Concat(VozoviIzTeksta(odl.Ref)).Select(OsnovaVoza).Where(x => x.Length > 0));
            // v3.8.0 (N59, proba 22.12.: CIM odlaska 21.12. „BORSARI VAGONI“ nema broj voza) – isti šatl i po pošiljaocu odlaska (= primalac dolaska)
            var partner = odl.Posiljalac2 ?? dol.Primalac1;
            if (!st2.HasValue || vozovi.Count == 0 && !partner.HasValue) return null;
            var treci = new List<(int job, string voz, DateTime? odlazak, int kola)>();
            foreach (var red in Kolona("SELECT CAST(ID AS varchar(12)) + '|' + ISNULL(Referenca, '') + '|' + CAST(ISNULL(Stanica2ID, 0) AS varchar(12)) + '|' + ISNULL(CAST(PosiljalacID2 AS varchar(12)), '') FROM planiranje.tmpJobs"
                         + " WHERE ID NOT IN (@a, @b) AND Stanica2ID IS NOT NULL AND ISNULL(StanjeGrupe2, 'CEKA') NOT IN ('CEKA', '" + StanjePripojen + "') AND ISNULL(StanjeGrupe1, '') <> '" + StanjePripojen + "'"
                         + " AND ISNULL(Referenca, '') <> ''" + Aktivan() + Iz(), "@a", dol.Id, "@b", odl.Id))
            {
                var x = red.Split('|');
                if (x.Length < 4 || !int.TryParse(x[0], out var j) || !int.TryParse(x[2], out var s2) || GlavnaStanica(s2) != st2) continue;
                var vz = VozoviIzTeksta(x[1]).Select(OsnovaVoza).FirstOrDefault(v => vozovi.Contains(v));
                if (vz == null && partner.HasValue && int.TryParse(x[3], out var ps2) && ps2 == partner.Value) vz = x[1].Trim();
                if (vz == null) continue;
                treci.Add((j, vz, DatumGrupePosla(j, 2), KolaPosla(j).Count));
            }
            return OdlazakSatlaBezKolaOdluka(od, doo, treci);
        }

        /// <summary>v3.8.0 (N59): čista odluka za <see cref="OdlazakSatlaBezKola"/> – prvi odlazak bez poznatih kola (manje od 2) strogo između datuma.</summary>
        internal static string OdlazakSatlaBezKolaOdluka(DateTime od, DateTime doo, IEnumerable<(int job, string voz, DateTime? odlazak, int kola)> treci)
        {
            foreach (var t in (treci ?? Enumerable.Empty<(int, string, DateTime?, int)>()).Where(t => t.odlazak.HasValue).OrderBy(t => t.odlazak.Value))
            {
                if (t.odlazak.Value.Date <= od.Date || t.odlazak.Value.Date >= doo.Date || t.kola >= 2) continue;
                return "evidencija: odlazak istog šatla (voz " + t.voz + ", posao " + t.job + ") " + t.odlazak.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
                       + " bez spiska kola – između dolaska i odlaska, moguć međuobrt; dva posla (v3.8.0 N59)";
            }
            return null;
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
            // v3.4.0 (A13): „ista Stanica2“ i preko utovarnog mesta (oba pravca drugog posla)
            var saUm = ImaKolonu("tmpJobs", "UtovarnoMesto1ID");
            foreach (var red in Kolona("SELECT CAST(ID AS varchar(12)) + '|' + CAST(ISNULL(Stanica2ID, 0) AS varchar(12))"
                         + (saUm ? " + '|' + CAST(ISNULL(UtovarnoMesto1ID, 0) AS varchar(12)) + '|' + CAST(ISNULL(UtovarnoMesto2ID, 0) AS varchar(12))" : "")
                         + " FROM planiranje.tmpJobs WHERE ID NOT IN (@a, @b) AND Stanica2ID IS NOT NULL" + Aktivan() + Iz(), "@a", a.Id, "@b", b.Id))
            {
                var x = red.Split('|');
                if (x.Length < 2 || !int.TryParse(x[0], out var j) || !int.TryParse(x[1], out var s2)) continue;
                int? Um(int i) => x.Length > i && int.TryParse(x[i], out var u) && u > 0 ? GlavnaStanica(u) : null;
                var g2 = GlavnaStanica(s2);
                if (!IstoMestoPara(a.St2, a.Um, g2, Um(2)) && !IstoMestoPara(a.St2, a.Um, g2, Um(3))
                    && !IstoMestoPara(b.St2, b.Um, g2, Um(2)) && !IstoMestoPara(b.St2, b.Um, g2, Um(3))) continue;
                // v3.7.0 (A1, R-L621 – 3496 + 3699, Niš, šatl Bar–Niš): treći posao čiji je obrt ceo pre dolaska para ili posle odlaska para je drugi obrt
                // (hronologija 1.1.1, #11) – ne blokira par; zaštita ostaje kada su datumi nepoznati ili se preklapaju
                // v3.8.0 (A1, odgovor (b) na pitanje 1 iz 3.7.0 – 3496 + 3699, posao 4934 009NISBAR26 samo sa odlaskom 11.12., posle odlaska para 07.12.)
                var refTreceg = NormOznaka(Skalar("SELECT ISNULL(Referenca, '') FROM planiranje.tmpJobs WHERE ID = @j", "@j", j) as string ?? "");
                var drugaOznaka = refTreceg.Length >= 2 && !string.IsNullOrEmpty(a.Ref) && !string.IsNullOrEmpty(b.Ref) && refTreceg != NormOznaka(a.Ref) && refTreceg != NormOznaka(b.Ref);
                if (ObrtVanPara(DatumGrupePosla(j, 1), DatumGrupePosla(j, 2), (a.Grupa == 1 ? a : b).Datum, (a.Grupa == 1 ? b : a).Datum, drugaOznaka)) continue;
                drugi.Add((j, KolaPosla(j)));
            }
            return SatlIstaKola(kola, drugi);
        }

        /// <summary>
        /// v3.7.0 (A1, R-L621): treći posao je drugi obrt kada je njegov ODLAZAK (grupa 2) pre dolaska para ili njegov DOLAZAK (grupa 1) posle odlaska para
        /// (po danima, strogo). Posao samo sa dolaskom pre para nije dokaz (kola možda još stoje) – zaštita ostaje (code-review 3.7.0). Čista funkcija.
        /// </summary>
        /// <remarks>v3.8.0 (A1, odluka (b)): treći posao koji ima SAMO odlazak, posle odlaska para (strogo po danima), i drugu oznaku voza je kasniji obrt – ne blokira.</remarks>
        internal static bool ObrtVanPara(DateTime? dolazakTreceg, DateTime? odlazakTreceg, DateTime? dolazakPara, DateTime? odlazakPara, bool drugaOznaka = false)
        {
            if (odlazakTreceg.HasValue && dolazakPara.HasValue && odlazakTreceg.Value.Date < dolazakPara.Value.Date) return true;
            if (dolazakTreceg.HasValue && odlazakPara.HasValue && dolazakTreceg.Value.Date > odlazakPara.Value.Date) return true;
            if (drugaOznaka && !dolazakTreceg.HasValue && odlazakTreceg.HasValue && odlazakPara.HasValue && odlazakTreceg.Value.Date > odlazakPara.Value.Date) return true;
            return false;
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
        private string KolaUTrecemPoslu(IEnumerable<int> osim, int grupa, ICollection<string> kola, DateTime? dolazakPara = null, IshodUpisa ishod = null, DateTime? odlazakPara = null)
        {
            if (kola == null || kola.Count < 2) return null;
            var isk = new HashSet<int>(osim);
            var drugi = Kolona("SELECT ID FROM planiranje.tmpJobs WHERE StanjeGrupe" + grupa + " = 'STIGLA' AND StanjeGrupe" + (3 - grupa) + " = 'CEKA'" + Iz()).Select(int.Parse)
                .Where(j => !isk.Contains(j)).Select(j => (j, KolaGrupePosla(j, grupa).ToList()));
            // v3.4.0 (A3, O7 – noćna 16.12.: 4052 + 6315 blokiran poslom 3211 grupa 2 od 02.12.): odlazak trećeg posla PRE dolaska para je raniji obrt
            var nap = new List<string>();
            var rez = KolaAktivnaUDrugomPoslu(kola, grupa, drugi, dolazakPara, j => DatumGrupePosla(j, grupa), nap, odlazakPara);
            if (ishod != null) foreach (var n in nap) if (!ishod.Napomene.Contains(n)) ishod.Napomene.Add(n);
            return rez;
        }

        /// <summary>
        /// v3.4.0 (A3, O7): datum grupe posla po istim izvorima kao <see cref="CitajZaPar"/> (zapisi TL grupe, inače prijem dokumenta teretnice grupe, inače
        /// prijem dokumenata lista posla) – i za posao sa obe grupe. Null kada nije poznat.
        /// </summary>
        private DateTime? DatumGrupePosla(int id, int g)
        {
            var datumi = ZapisiTl(id).Values.Where(z => z.GrupaPosla == g)
                .Select(z => DateTime.TryParseExact(z.Datum ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null).Where(d => d.HasValue).Select(d => d.Value).ToList();
            List<DateTime> Prijem(string sql, params object[] p) => Kolona(sql, p).Select(x => DateTime.TryParse(x, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null).Where(d => d.HasValue).Select(d => d.Value).ToList();
            var prijem = datumi.Count > 0 ? new List<DateTime>() : Prijem("SELECT CONVERT(varchar(19), d.Primljeno, 126) FROM planiranje.tmpTeretnica t JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID WHERE t.JobID = @j AND t.Grupa = @g AND d.Primljeno IS NOT NULL", "@j", id, "@g", (byte)g);
            // posao samo sa ovom grupom: prijem dokumenata lista posla (kao CitajZaPar, v3.3.8 A1)
            if (datumi.Count == 0 && prijem.Count == 0 && Skalar("SELECT ISNULL(StanjeGrupe" + (3 - g) + ", '') FROM planiranje.tmpJobs WHERE ID = @j", "@j", id) as string == "CEKA")
                prijem = Prijem("SELECT CONVERT(varchar(19), Primljeno, 126) FROM planiranje.tmpDokument WHERE JobID = @j AND Primljeno IS NOT NULL AND TipDokumenta IN ('CIM', 'CUV', 'kopija_lista', 'K501')", "@j", id);
            return DatumGrupe(g, datumi, prijem);
        }

        /// <summary>
        /// v3.4.0 (A3, O7, odluka 16.12.: „3211 je raniji obrt“, pravilo 1.12. 12:50 / #11): treći posao čiji je ODLAZAK (grupa 2) istih kola pre dolaska para
        /// je raniji obrt – ne blokira par. Isti dan, nepoznat datum, grupa 1 trećeg posla ili odlazak posle dolaska para → zaštita ostaje. Čista funkcija.
        /// </summary>
        internal static bool RanijiObrt(int grupaTreceg, DateTime? odlazakTreceg, DateTime? dolazakPara) =>
            grupaTreceg == 2 && odlazakTreceg.HasValue && dolazakPara.HasValue && odlazakTreceg.Value.Date < dolazakPara.Value.Date;

        /// <summary>
        /// v3.8.1 (N65, 3496 + 3699 / 8652): simetrično <see cref="RanijiObrt"/> – treći posao čiji je DOLAZAK (grupa 1) istih kola posle odlaska para je
        /// kasniji obrt (kola su izašla i ponovo ušla) – ne blokira par. Isti dan, nepoznat datum ili grupa 2 trećeg posla → zaštita ostaje. Čista funkcija.
        /// </summary>
        internal static bool KasnijiObrt(int grupaTreceg, DateTime? dolazakTreceg, DateTime? odlazakPara) =>
            grupaTreceg == 1 && dolazakTreceg.HasValue && odlazakPara.HasValue && dolazakTreceg.Value.Date > odlazakPara.Value.Date;

        /// <summary>
        /// v3.3.10 (C3, #14): čista odluka „ista kola su aktivna u drugom poslu iste grupe“ – ≥ 80 % (od manjeg skupa, bar 2 kola) istih kola u otvorenom poslu
        /// iste grupe. Test V3310 (3488/4543 – voz 291, 3697/4542 – Busca/Ortisoara).
        /// </summary>
        internal static string KolaAktivnaUDrugomPoslu(ICollection<string> kola, int grupa, IEnumerable<(int job, List<string> kola)> drugiPoslovi) =>
            KolaAktivnaUDrugomPoslu(kola, grupa, drugiPoslovi, null, null, null);

        /// <summary>
        /// v3.4.0 (A3, O7): isto, uz hronologiju – treći posao čiji je odlazak (grupa 2) pre dolaska para (<paramref name="dolazakPara"/>) je raniji obrt
        /// (<see cref="RanijiObrt"/>) i ne blokira par; navodi se u <paramref name="napomene"/>. Datum trećeg posla se traži samo kada ima ista kola.
        /// </summary>
        internal static string KolaAktivnaUDrugomPoslu(ICollection<string> kola, int grupa, IEnumerable<(int job, List<string> kola)> drugiPoslovi,
            DateTime? dolazakPara, Func<int, DateTime?> datumTreceg, List<string> napomene, DateTime? odlazakPara = null)
        {
            if (kola == null || kola.Count < 2) return null;
            foreach (var (j, k) in drugiPoslovi ?? Enumerable.Empty<(int, List<string>)>())
            {
                if (k == null || k.Count < 2) continue;
                var isti = kola.Count(k.Contains);
                if (isti < 2 || isti / (double)Math.Min(kola.Count, k.Count) < 0.8) continue;
                if (grupa == 2 && dolazakPara.HasValue && datumTreceg != null && datumTreceg(j) is DateTime dt && RanijiObrt(grupa, dt, dolazakPara))
                {
                    napomene?.Add("ista kola (" + isti + ") u poslu " + j + " (odlazak " + dt.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + ") su raniji obrt – dolazak para "
                                  + dolazakPara.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + " je posle tog odlaska (O7, 1.12. #11), ne blokiraju par");
                    continue;
                }
                // v3.8.1 (N65): dolazak trećeg posla posle odlaska para je kasniji obrt
                if (grupa == 1 && odlazakPara.HasValue && datumTreceg != null && datumTreceg(j) is DateTime dk && KasnijiObrt(grupa, dk, odlazakPara))
                {
                    napomene?.Add("ista kola (" + isti + ") u poslu " + j + " (dolazak " + dk.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + ") su kasniji obrt – odlazak para "
                                  + odlazakPara.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + " je pre tog dolaska (N65), ne blokiraju par");
                    continue;
                }
                return "ista kola (" + isti + ") su aktivna i u poslu " + j + " (grupa " + grupa + ")";
            }
            return null;
        }

        /// <summary>v3.3.10 (C3, #14): INTERNO posle upisa teretnice – ista kola aktivna u dva posla iste grupe (spisak / F16).</summary>
        internal static string PorukaKolaUDvaPosla(int job, int grupa, string opis) =>
            "Posao " + job + ", grupa " + grupa + ": " + opis + " – ista kola ne smeju biti aktivna u dva posla; teretnica pripada poslu čiji tovarni list nosi kola (#144), proveriti ručno (invarijanta #14).";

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
            void Predlog(string kljuc, string poruka) { if (OdbijenKljuc(kljuc)) return; if (navedeno.Add(kljuc)) { ishod.PredloziPara++; ishod.Interno.Add(poruka); } }
            // v3.3.13 (C3): odbijen par (odluka korisnika) se ne predlaže
            bool OdbijenKljuc(string kljuc) { var d = kljuc.Split('+'); return d.Length == 2 && int.TryParse(d[0], out var x) && int.TryParse(d[1], out var y) && Pravila.PragoviSigurnosti.OdbijenPar(x, y); }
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
                // v3.4.0 (A3, O7): odlazak trećeg posla pre dolaska para je raniji obrt – ne blokira (4052 + 6315, 3211 od 02.12.)
                var dolPara = (pa.Grupa == 1 ? pa : b).Datum;
                // v3.8.1 (N65): dolazak trećeg posla posle odlaska para je kasniji obrt – ne blokira (3496 + 3699, 8652 od 20.12.)
                var odlPara = (pa.Grupa == 2 ? pa : b).Datum;
                zastita = zastita ?? KolaUTrecemPoslu(new[] { a, b.Id }, pa.Grupa, KolaGrupePosla(a, pa.Grupa).ToList(), dolPara, ishod, odlPara) ?? KolaUTrecemPoslu(new[] { a, b.Id }, b.Grupa, KolaGrupePosla(b.Id, b.Grupa).ToList(), dolPara, ishod, odlPara);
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
                if (SpojiSaProverom(ostaje.Id, pripaja.Id, pripaja.Grupa, opis + (oc.Napomene.Count > 0 ? "; " + string.Join("; ", oc.Napomene) : "") + " (" + povod + ")", ishod, nocna, dolPara))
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

        /// <summary>Poruka INTERNO za tranzitni par istih kola (1.1.1) koji nije spojen automatski (razlog u zagradi).</summary>
        internal static string PorukaTranzitPar(int a, int b, int udeo, string razlog = null) =>
            PorukaTranzitParTekst(a, b, udeo, string.IsNullOrEmpty(razlog) ? razlog
                // v3.3.13 (B6): razlog ne ponavlja „proveriti … ručno“ – poruka se završava sa „proveriti i spojiti ručno“
                : Regex.Replace(razlog, @"\s*[–-]\s*(samo predlog,\s*)?proveriti( ručno)?\s*(?=$|;)", m => m.Value.Contains("samo predlog") ? " – samo predlog" : ""));

        private static string PorukaTranzitParTekst(int a, int b, int udeo, string razlog) =>
            "Predlog para tranzita " + Math.Min(a, b) + " + " + Math.Max(a, b) + " – ista kola (" + udeo + " %) u suprotnom smeru; po pravilu 1.1.1 jedan posao "
            + "(prvi prolaz grupa 1, povratak grupa 2) – nije spojeno automatski" + (string.IsNullOrEmpty(razlog) ? "" : " (" + razlog + ")") + ", proveriti i spojiti ručno.";

        /// <summary>
        /// v3.3.10 (C1, #16): odluka para tranzita (ista kola ≥ 80 % u suprotnom smeru, uzajamno jedini kandidati) – čista funkcija, ista u upisu i noćnoj proveri.
        /// Raniji prolaz je grupa 1 (posao ostaje), kasniji je povratak (grupa 2). Ne spaja se: datum nepoznat ili isti dan (hronologija), evidencija izlaska istih
        /// kola između prolaza (dva obrta), zaštita (najava, ručne izmene, ručna provera, sumnjiva teretnica).
        /// </summary>
        /// <summary>
        /// v3.3.11 (K1, #154, odluka korisnika 12.12. 11:12): hronologija tranzita po prijemu (<c>tmpDokument.Primljeno</c>); kada je prijem istog dana (isti mail) –
        /// po datumu dokumenta (navodi se u napomeni). Prijem i datum dokumenta u suprotnom redosledu → predlog. Razmak (veći od dva izvora) veći od
        /// <see cref="Pravila.PragoviSigurnosti.MaxRazmakTranzitaDana"/> (60) → samo predlog + INTERNO; razmak veći od prozora obrta → napomena „razmak N dana – proveriti“
        /// (isti tekst kao par dolazak/odlazak; za par razmak ostaje samo napomena – #26 ukinut 8.12.).
        /// </summary>
        internal static (bool spoji, int prvi, int povratak, string razlog, string napomena) OdlukaTranzita(int a, DateTime? primA, DateTime? dokA, int b, DateTime? primB, DateTime? dokB, string evidencija, string zastita)
        {
            bool poPrijemu = primA.HasValue && primB.HasValue && primA.Value.Date != primB.Value.Date;
            bool poDokumentu = dokA.HasValue && dokB.HasValue && dokA.Value.Date != dokB.Value.Date;
            if (poPrijemu && poDokumentu && (primA < primB) != (dokA < dokB))
                return (false, a, b, "redosled po prijemu (" + DatTr(primA) + " / " + DatTr(primB) + ") i po datumu dokumenta (" + DatTr(dokA) + " / " + DatTr(dokB) + ") se ne slaže", "");
            var (da, db) = HronologijaTranzita(primA, dokA, primB, dokB);
            var izvor = poPrijemu ? "po prijemu" : primA.HasValue && primB.HasValue ? "po datumu dokumenta (isti dan prijema – isti mail)" : "po datumu dokumenta";
            if (!da.HasValue || !db.HasValue)
            {
                // v3.3.12 (Y3, #154): list bez datuma (2451, "dt":"") – za razmak važi datum dokumenta ili prijem; razmak > 60 je razlog predloga
                // (hronologija i dalje nije sigurna, pa se nikad ne spaja automatski).
                var xa = dokA ?? primA; var xb = dokB ?? primB;
                if (xa.HasValue && xb.HasValue)
                {
                    var rzm = Math.Abs((xb.Value.Date - xa.Value.Date).TotalDays);
                    if (rzm > Pravila.PragoviSigurnosti.MaxRazmakTranzitaDana)
                    {
                        var rs = rzm.ToString("0", CultureInfo.InvariantCulture);
                        return (false, xa <= xb ? a : b, xa <= xb ? b : a, "razmak " + rs + " dana > " + Pravila.PragoviSigurnosti.MaxRazmakTranzitaDana
                            + " (odluka 14.12., #154; list " + (dokA.HasValue ? b : a) + " bez datuma – uzet prijem) – samo predlog", "razmak " + rs + " dana – proveriti");
                    }
                }
                return (false, a, b, "datum prolaza nije poznat – hronologija se ne može proveriti", "");
            }
            if (da.Value.Date == db.Value.Date) return (false, a, b, "oba prolaza istog dana – redosled nije siguran", "");
            var prvi = da < db ? a : b; var povratak = prvi == a ? b : a;
            double Raz(DateTime? x, DateTime? y) => x.HasValue && y.HasValue ? Math.Abs((y.Value.Date - x.Value.Date).TotalDays) : 0;
            var razmak = Math.Max(Raz(primA, primB), Raz(dokA, dokB));
            var rz = razmak.ToString("0", CultureInfo.InvariantCulture);
            var napomena = razmak > ObrtDrugiDana ? "razmak " + rz + " dana – proveriti (hronologija " + izvor + ")" : "hronologija " + izvor;
            if (razmak > Pravila.PragoviSigurnosti.MaxRazmakTranzitaDana)
                return (false, prvi, povratak, "razmak " + rz + " dana > " + Pravila.PragoviSigurnosti.MaxRazmakTranzitaDana + " (odluka 14.12., #154) – samo predlog", napomena);
            var o = OdlukaTranzita(a, da, b, db, evidencija, zastita);
            return (o.spoji, o.prvi, o.povratak, o.razlog, napomena);
        }

        /// <summary>
        /// v3.3.11 (K1, code-review): datumi po kojima se određuje redosled prolaza tranzita – prijem kada je različitog dana, inače datum dokumenta.
        /// Isti datumi služe i za traženje evidencije izlaska (inače bi evidencija bila tražena po drugom redosledu nego odluka).
        /// </summary>
        internal static (DateTime? a, DateTime? b) HronologijaTranzita(DateTime? primA, DateTime? dokA, DateTime? primB, DateTime? dokB)
        {
            bool poPrijemu = primA.HasValue && primB.HasValue && primA.Value.Date != primB.Value.Date;
            return poPrijemu ? (primA, primB) : (dokA, dokB);
        }

        private static string DatTr(DateTime? d) => d?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) ?? "?";

        internal static (bool spoji, int prvi, int povratak, string razlog) OdlukaTranzita(int a, DateTime? datumA, int b, DateTime? datumB, string evidencija, string zastita)
        {
            if (!datumA.HasValue || !datumB.HasValue) return (false, a, b, "datum prolaza nije poznat – hronologija se ne može proveriti");
            if (datumA.Value.Date == datumB.Value.Date) return (false, a, b, "oba prolaza istog dana – redosled nije siguran");
            var prvi = datumA < datumB ? a : b; var povratak = prvi == a ? b : a;
            if (!string.IsNullOrEmpty(evidencija)) return (false, prvi, povratak, evidencija);
            if (!string.IsNullOrEmpty(zastita)) return (false, prvi, povratak, zastita);
            return (true, prvi, povratak, null);
        }

        /// <summary>v3.3.10 (C1): datum prolaza tranzita – najraniji datum lista iz zapisa TL, inače najraniji prijem dokumenta posla.</summary>
        private DateTime? DatumTranzita(int id) => DatumListaTranzita(id) ?? PrijemTranzita(id);

        /// <summary>v3.3.11 (K1): najraniji datum lista (zapis TL grupe 1) – null kada nije poznat.</summary>
        private DateTime? DatumListaTranzita(int id)
        {
            var d = ZapisiTl(id).Values.Where(z => z.GrupaPosla == 1).Select(z => DateTime.TryParseExact(z.Datum ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var x) ? x : (DateTime?)null)
                .Where(x => x.HasValue).Select(x => x.Value).ToList();
            return d.Count > 0 ? d.Min() : (DateTime?)null;
        }

        /// <summary>v3.3.11 (K1): najraniji prijem dokumenta posla (<c>tmpDokument.Primljeno</c>) – null kada nije poznat.</summary>
        private DateTime? PrijemTranzita(int id)
        {
            var p = Kolona("SELECT CONVERT(varchar(19), Primljeno, 126) FROM planiranje.tmpDokument WHERE JobID = @j AND Primljeno IS NOT NULL", "@j", id)
                .Select(x => DateTime.TryParse(x, CultureInfo.InvariantCulture, DateTimeStyles.None, out var y) ? y : (DateTime?)null).Where(x => x.HasValue).Select(x => x.Value).ToList();
            return p.Count > 0 ? p.Min() : (DateTime?)null;
        }

        /// <summary>v3.3.10 (C1): tranzitni kandidati posla – aktivni tranzit u suprotnom smeru (granice zamenjene) sa ≥ 80 % istih kola, bez obe grupe.</summary>
        private List<(int id, int udeo)> KandidatiTranzita(int a)
        {
            var rez = new List<(int, int)>();
            if (zabranjeniZaPar.Contains(a)) return rez;   // v3.8.4 (A1)
            var r = Red("SELECT VrstaPosla, Stanica1ID, Stanica3ID, StanjeGrupe1, StanjeGrupe2 FROM planiranje.tmpJobs WHERE ID = @id", "@id", a);
            if (r == null || r.Count == 0 || r["VrstaPosla"] as string != "TRANZIT" || r["StanjeGrupe1"] as string != "STIGLA" || r["StanjeGrupe2"] as string == "STIGLA") return rez;
            int? I(string k) => r.TryGetValue(k, out var v) && v is int i ? i : (int?)null;
            var s1 = I("Stanica1ID"); var s3 = I("Stanica3ID");
            if (!s1.HasValue || !s3.HasValue || s1 == s3) return rez;
            var kolaA = KolaPosla(a);
            if (kolaA.Count < 2) return rez;
            foreach (var b in Kolona("SELECT ID FROM planiranje.tmpJobs WHERE VrstaPosla = 'TRANZIT' AND ID <> @a AND Stanica1ID = @s3 AND Stanica3ID = @s1 AND StanjeGrupe1 = 'STIGLA' AND ISNULL(StanjeGrupe2, '') <> 'STIGLA'" + Aktivan() + Iz(),
                         "@a", a, "@s3", s3.Value, "@s1", s1.Value).Select(int.Parse).Where(x => !zabranjeniZaPar.Contains(x)))
            {
                var kolaB = KolaPosla(b);
                if (kolaB.Count < 2) continue;
                var u = UdeoIstihKola(kolaA, kolaB);
                if (u >= 0.8) rez.Add((b, (int)Math.Round(u * 100)));
            }
            return rez;
        }

        /// <summary>
        /// v3.3.7 (1.1.1) predlog → v3.3.10 (C1, #16): tranzitni posao i aktivan tranzitni posao u suprotnom smeru sa ≥ 80 % istih kola, uzajamno jedini kandidati,
        /// hronologija poznata i bez evidencije izlaska – jedan posao: raniji prolaz ostaje (grupa 1), kasniji se pripaja kao grupa 2 (PRIPOJEN, ne briše se).
        /// Inače predlog + INTERNO (razlog). Isto u upisu i noćnoj proveri. Vraća broj spajanja.
        /// </summary>
        internal int SpojiTranzite(IEnumerable<int> poslovi, IshodUpisa ishod, string povod)
        {
            if (!ImaKolonu("tmpJobs", "StanjeGrupe1")) return 0;
            var navedeno = new HashSet<string>();
            var spojeno = 0;
            foreach (var a in poslovi.Distinct().OrderBy(x => x).ToList())
            {
                var ka = KandidatiTranzita(a);
                if (ka.Count != 1) continue;
                var (b, udeo) = ka[0];
                if (!navedeno.Add(Math.Min(a, b) + "+" + Math.Max(a, b))) continue;
                // v3.3.13 (C3, O3): par koji je korisnik odbio se ne spaja i ne predlaže ponovo
                if (Pravila.PragoviSigurnosti.OdbijenPar(a, b)) { ishod.Napomene.Add("par " + Math.Min(a, b) + " + " + Math.Max(a, b) + " odbijen odlukom korisnika – ne predlaže se"); continue; }
                var kb = KandidatiTranzita(b);
                if (!Uzajamni(a, ka.Select(x => x.id).ToList(), b, kb.Select(x => x.id).ToList()))
                {
                    ishod.PredloziPara++;
                    ishod.Interno.Add(PorukaTranzitPar(a, b, udeo, "posao " + b + " ima više kandidata"));
                    continue;
                }
                // v3.3.11 (K1, #154): hronologija po prijemu, pri istom mailu po datumu dokumenta; razmak > 60 dana → samo predlog; napomena o razmaku.
                // code-review: evidencija izlaska se traži po istoj hronologiji kao odluka (ranije po datumu lista – isti datum lista = bez provere evidencije)
                var primA = PrijemTranzita(a); var dokA = DatumListaTranzita(a); var primB = PrijemTranzita(b); var dokB = DatumListaTranzita(b);
                var (da, db) = HronologijaTranzita(primA, dokA, primB, dokB);
                da = da ?? DatumTranzita(a); db = db ?? DatumTranzita(b);
                var pa = CitajZaTranzit(a, da); var pb = CitajZaTranzit(b, db);
                string ev = null;
                if (da.HasValue && db.HasValue && da.Value.Date != db.Value.Date)
                    ev = da < db ? EvidencijaIzlaska(pa, pb) : EvidencijaIzlaska(pb, pa);
                var zastita = ZastitaNocne(pa) ?? ZastitaNocne(pb);
                var o = OdlukaTranzita(a, primA, dokA, b, primB, dokB, ev, zastita);
                if (!o.spoji)
                {
                    ishod.PredloziPara++;
                    ishod.Interno.Add(PorukaTranzitPar(a, b, udeo, o.razlog + (string.IsNullOrEmpty(o.napomena) ? "" : "; " + o.napomena)));
                    continue;
                }
                var razmakNap = o.napomena.StartsWith("razmak", StringComparison.Ordinal) ? "; " + o.napomena : "";
                if (SpojiTranzitSaProverom(o.prvi, o.povratak, "tranzit istih kola u suprotnom smeru (" + udeo + " %), prvi prolaz " + (o.prvi == a ? da : db)?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
                                           + ", povratak " + (o.prvi == a ? db : da)?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + razmakNap + " (" + povod + ")", ishod))
                {
                    spojeno++;
                    if (razmakNap.Length > 0) ishod.Interno.Add("Posao " + o.prvi + " (tranzit sa " + o.povratak + "): " + o.napomena + ".");
                }
            }
            ishod.SpojenihParova += spojeno;
            return spojeno;
        }

        private PosaoZaPar CitajZaTranzit(int id, DateTime? datum)
        {
            var r = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", id);
            int? I(string k) => r != null && r.TryGetValue(k, out var v) && v is int i ? i : (int?)null;
            return new PosaoZaPar
            {
                Id = id, Grupa = 1, Datum = datum, Kola = KolaPosla(id), BrojKola = I("BrojKola1") ?? 0,
                Najava = I("NajavaID1").HasValue || I("NajavaID2").HasValue,
                Rucno = Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsPolje WHERE JobID = @j AND RucnoIzmenjeno = 1", "@j", id) != null,
            };
        }

        /// <summary>
        /// v3.3.10 (C1): spajanje tranzita – uzajamno jedini kandidati (KandidatiTranzita) isključuju drugi tranzit; posle spajanja (code-review) ista kola ne smeju
        /// ostati aktivna u trećem poslu bilo koje vrste (dolazak/odlazak/nepotpun) – inače ROLLBACK do tačke čuvanja i INTERNO (isto kao SpojiSaProverom).
        /// </summary>
        private bool SpojiTranzitSaProverom(int keep, int drop, string opis, IshodUpisa ishod) =>
            SaProveromKola(keep, drop, opis, ishod, () => SpojiTranzit(keep, drop, opis, ishod));

        /// <summary>
        /// v3.3.10 (C1): plan spajanja tranzita – grupa 1 povratka (<paramref name="d"/>) postaje grupa 2 posla koji ostaje (<paramref name="k"/>): kolone grupe,
        /// pošiljalac/primalac, ručna napomena; zajedničke kolone samo kada su prazne; stanice i otpravna/uputna posla ostaju (prvi prolaz). Ručna polja se ne diraju.
        /// Čista funkcija (test V3310 C1).
        /// </summary>
        internal static Dictionary<string, object> PlanSpajanjaTranzita(IDictionary<string, object> k, IDictionary<string, object> d, ISet<string> rucno)
        {
            bool Prazno(object v) => v == null || v is DBNull || (v is string s0 && s0.Trim().Length == 0);
            object V(IDictionary<string, object> r, string c) => r.TryGetValue(c, out var v) ? v : null;
            var ruc = new HashSet<string>(rucno ?? new HashSet<string>(), StringComparer.OrdinalIgnoreCase);
            var postavi = new Dictionary<string, object>();
            // code-review 3.3.10: i ETA povratka (ETA1 → ETA2, 1.1.7) – posao povratka postaje PRIPOJEN, pa bi se ETA izgubila
            foreach (var c in KoloneGrupeSpoj.Concat(new[] { "PosiljalacID", "PrimalacID", "NapomenaKorisnika", "ETA" }))
            {
                var cilj = c + "2";
                if (!k.ContainsKey(cilj) || ruc.Contains(cilj)) continue;
                var v = V(d, c + "1");
                if (Prazno(v)) continue;
                if ((c == "NapomenaKorisnika" || c == "ETA") && !Prazno(V(k, cilj))) continue;
                postavi[cilj] = v;
            }
            foreach (var c in ZajednickeKolone.Where(c => k.ContainsKey(c) && d.ContainsKey(c) && !ruc.Contains(c)))
                if (Prazno(k[c]) && !Prazno(d[c])) postavi[c] = d[c];
            if (k.ContainsKey("KPTovarniList") && V(d, "KPTovarniList") is bool kpd && kpd && !(V(k, "KPTovarniList") is bool kpk && kpk)) postavi["KPTovarniList"] = true;
            if (V(d, "ImaGreske") is bool gd && gd && !(V(k, "ImaGreske") is bool gk && gk)) postavi["ImaGreske"] = true;
            postavi["StanjeGrupe2"] = "STIGLA";
            return postavi;
        }

        /// <summary>
        /// v3.3.10 (C1): tranzit <paramref name="drop"/> (povratak) se pripaja tranzitu <paramref name="keep"/> (prvi prolaz) kao grupa 2: kolone (PlanSpajanjaTranzita),
        /// zapisi TL sa smerom 2 (grupa 2 ostaje i pri sledećem dokumentu), teretnice u grupu 2 sa stanicama povratka, dokumenti, događaji; drop → PRIPOJEN.
        /// </summary>
        private void SpojiTranzit(int keep, int drop, string opis, IshodUpisa ishod)
        {
            var k = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", keep);
            var d = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", drop);
            var rucno = new HashSet<string>(Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", keep), StringComparer.OrdinalIgnoreCase);
            var postavi = PlanSpajanjaTranzita(k, d, rucno);
            // zapisi TL povratka → posao koji ostaje, smer 2 (grupa 2)
            var keepTl = ZapisiTl(keep);
            foreach (var kv in ZapisiTl(drop))
            {
                if (keepTl.ContainsKey(kv.Key)) continue;
                kv.Value.Smer = 2;
                Izvrsi("UPDATE planiranje.tmpJobsPolje SET JobID = @k, TekstIzDokumenta = @t WHERE JobID = @d AND TeretnicaID IS NULL AND Kolona = @c", "@k", keep, "@d", drop, "@c", kv.Key, "@t", kv.Value.Json());
            }
            var set = string.Join(", ", postavi.Keys.Select((c, i) => c + " = @p" + i));
            var arg = new List<object> { "@id", keep };
            var ii = 0; foreach (var c in postavi.Keys) { arg.Add("@p" + ii++); arg.Add(postavi[c] ?? DBNull.Value); }
            Izvrsi("UPDATE planiranje.tmpJobs SET " + set + ", Izmenjeno = SYSDATETIME(), Izmenio = @kor WHERE ID = @id", arg.Concat(new object[] { "@kor", Korisnik }).ToArray());
            foreach (var c in postavi.Keys.Where(x => x != "StanjeGrupe2"))
                Istorija(keep, null, c, Tekst(k.TryGetValue(c, out var st) ? st : null), Tekst(postavi[c]), null, "PAR_GRUPA", PodaciPosla.Skrati("iz tranzita " + drop + " (povratak → grupa 2)", 400));
            var premestene = Kolona("SELECT ID FROM planiranje.tmpTeretnica WHERE JobID = @d", "@d", drop).Select(int.Parse).ToList();
            Izvrsi("UPDATE planiranje.tmpTeretnica SET JobID = @k, Grupa = 2 WHERE JobID = @d", "@k", keep, "@d", drop);
            StaniceTeretnicePosla(keep, premestene);
            Izvrsi("UPDATE planiranje.tmpDokument SET JobID = @k WHERE JobID = @d", "@k", keep, "@d", drop);
            if (Skalar("SELECT OBJECT_ID(N'planiranje.tmpJobsDogadjaj', N'U')") != null) Izvrsi("UPDATE planiranje.tmpJobsDogadjaj SET JobID = @k WHERE JobID = @d", "@k", keep, "@d", drop);
            var vreme = DateTime.Now.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
            Izvrsi("DELETE FROM planiranje.tmpJobsPolje WHERE JobID = @d AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%'", "@d", drop);
            Izvrsi("UPDATE planiranje.tmpJobs SET StanjeGrupe1 = @s, StanjeGrupe2 = @s, KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN ' + CAST(@k AS nvarchar(12)) + N': ' + KljucPosiljke, 200) END,"
                   + " Napomena = LEFT(@n + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, " + duz.Max("tmpJobs", "Napomena") + ")"
                   + (ImaKolonu("tmpJobs", "PripojenPoslu") ? ", PripojenPoslu = @k" : "") + ", Izmenjeno = SYSDATETIME(), Izmenio = @kor WHERE ID = @d",
                "@s", StanjePripojen, "@k", keep, "@d", drop, "@n", "Pripojen poslu " + keep + ", " + vreme + " (povratak tranzita → grupa 2): " + PodaciPosla.Skrati(opis, 300), "@kor", Korisnik);
            // v3.5.0 (A4.6, N31 - 6713 -> 6315 -> 4052): poslovi ranije pripojeni poslu koji se sada pripaja idu na krajnji posao
            PreusmeriPripojene(drop, keep);
            var nap = NapomenaRedovi(k["Napomena"] as string, new[] { "Spojen sa tranzitom " + drop + " (povratak, grupa 2): " + opis });
            if (nap != null) Izvrsi("UPDATE planiranje.tmpJobs SET Napomena = @n WHERE ID = @id", "@n", nap, "@id", keep);
            Istorija(keep, null, null, null, null, null, "PAR_GRUPA", PodaciPosla.Skrati("tranzit " + drop + " (povratak) pripojen poslu " + keep + " kao grupa 2: " + opis + "; posao " + drop + " je zatvoren (" + StanjePripojen + "), nije obrisan", 400));
            Istorija(drop, null, null, null, null, null, "PAR_GRUPA", PodaciPosla.Skrati("pripojen poslu " + keep + " (" + vreme + "): " + opis, 400));
            noviPosloviMaila.Remove(drop); grupaDokumenata.Remove(drop);
            ishod.Interno.Add("Tranzit " + drop + " (povratak) pripojen poslu " + keep + " kao grupa 2 – " + opis + "; posao " + drop + " je zatvoren (pripojen), nije obrisan.");
            ishod.SpajanjaParova.Add(keep + " ← " + drop + " (tranzit, grupa 2): " + opis);
            ishod.Promene.Add("posao " + keep + ": spojen sa tranzitom " + drop + " (povratak, grupa 2)");
            ishod.IzmenjenihPoslova++;
        }

        /// <summary>v3.3.10 (S2, #148): stanice stavki teretnica premeštenih na posao (spajanje, CIT 7) – deo puta grupe posla; teretnica sa ručnom izmenom se ne dira.</summary>
        private void StaniceTeretnicePosla(int jobId, IEnumerable<int> teretnice)
        {
            foreach (var t in teretnice.Distinct())
            {
                if (Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsPolje WHERE TeretnicaID = @t AND RucnoIzmenjeno = 1", "@t", t) != null) continue;
                StaniceTeretnice(jobId, t);
            }
        }

        /// <summary>v3.3.10 (S10): poruka za par koji je već spojen – nije predlog i nije „ne spaja se“.</summary>
        internal static string PorukaVecSpojen(int keep, int drop, DateTime? kada, string ko) =>
            "Par " + keep + " ← " + drop + " – već spojen " + (kada.HasValue ? kada.Value.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) : "(vreme nepoznato)")
            + (string.IsNullOrEmpty(ko) ? "" : " (" + ko + ")") + ": posao " + drop + " je pripojen poslu " + keep + ".";

        /// <summary>v3.3.10 (S10): poslovi pripojeni drugom poslu u poslednjih <paramref name="dana"/> dana – „već spojen“ u ishodu (ne broji se u predloge).</summary>
        private void VecSpojeniParovi(IshodUpisa ishod, int dana)
        {
            if (!ImaKolonu("tmpJobs", "PripojenPoslu")) return;
            foreach (var red in Kolona("SELECT CAST(PripojenPoslu AS varchar(12)) + '|' + CAST(ID AS varchar(12)) + '|' + ISNULL(CONVERT(varchar(19), Izmenjeno, 126), '') + '|' + ISNULL(Izmenio, '') FROM planiranje.tmpJobs"
                                       + " WHERE PripojenPoslu IS NOT NULL AND Izmenjeno >= DATEADD(day, -@n, SYSDATETIME())" + Iz() + " ORDER BY Izmenjeno", "@n", dana))
            {
                var x = red.Split('|');
                if (x.Length < 4 || !int.TryParse(x[0], out var k) || !int.TryParse(x[1], out var d)) continue;
                if (ishod.SpajanjaParova.Any(s => s.StartsWith(k + " ← " + d + " ", StringComparison.Ordinal))) continue;   // spojen u ovom prolazu – već je u „SPOJENO“
                var kada = DateTime.TryParse(x[2], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : (DateTime?)null;
                ishod.VecSpojeni.Add(PorukaVecSpojen(k, d, kada, x[3]));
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
        private bool SpojiSaProverom(int keep, int drop, int g, string opis, IshodUpisa ishod, bool nocna, DateTime? dolazakPara = null) =>
            SaProveromKola(keep, drop, opis, ishod, () => SpojiPoslove(keep, drop, g, opis, ishod), dolazakPara);

        private bool SaProveromKola(int keep, int drop, string opis, IshodUpisa ishod, Action spoji, DateTime? dolazakPara = null)
        {
            // code-review 3.3.13 (C3): par koji je korisnik odbio (OdbijeniParovi) se ne spaja ni po pravilu 1.1.1 ni kao tranzit
            if (Pravila.PragoviSigurnosti.OdbijenPar(keep, drop))
            {
                ishod.Napomene.Add("par " + Math.Min(keep, drop) + " + " + Math.Max(keep, drop) + " odbijen odlukom korisnika – nije spojen");
                return false;
            }
            var nInt = ishod.Interno.Count; var nPro = ishod.Promene.Count; var nIzm = ishod.IzmenjenihPoslova; var nSp = ishod.SpajanjaParova.Count;
            var biloNovi = noviPosloviMaila.Contains(drop); int? grDok = grupaDokumenata.TryGetValue(drop, out var gd) ? gd : (int?)null;
            Izvrsi("SAVE TRANSACTION par_spajanje");
            spoji();
            // v3.4.0 (A3, O7): odlazak trećeg posla pre dolaska para (raniji obrt) ne vraća spajanje
            // v3.8.1 (N65): dolazak trećeg posla posle odlaska para (kasniji obrt) ne vraća spajanje
            var inv = KolaUTrecemPoslu(new[] { keep, drop }, 1, KolaGrupePosla(keep, 1).ToList(), null, ishod, DatumGrupePosla(keep, 2)) ?? KolaUTrecemPoslu(new[] { keep, drop }, 2, KolaGrupePosla(keep, 2).ToList(), dolazakPara);
            if (inv == null) return true;
            Izvrsi("ROLLBACK TRANSACTION par_spajanje");
            ishod.Interno.RemoveRange(nInt, ishod.Interno.Count - nInt);
            ishod.Promene.RemoveRange(nPro, ishod.Promene.Count - nPro);
            ishod.SpajanjaParova.RemoveRange(nSp, ishod.SpajanjaParova.Count - nSp);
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
            // v3.8.5 (B2): Stanica2 dolaska i odlaska u istom mestu – važi ona sa tovarnog lista odlaska
            if (g == 2 && !ruc.Contains("Stanica2ID") && V(k, "Stanica2ID") is int s2k && V(d, "Stanica2ID") is int s2d && s2k != s2d && IstoMesto(s2k, s2d))
            {
                if (Prazno(V(k, "NajavaID1")) && Prazno(V(k, "NajavaID2"))) postavi["Stanica2ID"] = s2d;
                else poruke?.Add("posao je već u najavi – Stanica2 ostaje " + opis("Stanica2ID", s2k) + ", na listu odlaska je " + opis("Stanica2ID", s2d));
            }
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
            if (RazliciteStaniceIstogCvora(k.TryGetValue("Stanica2ID", out var s2k) ? s2k as int? : null, d.TryGetValue("Stanica2ID", out var s2d) ? s2d as int? : null) is string ic)
                ishod.Interno.Add("Posao " + keep + " ← " + drop + ": " + ic + ".");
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
            var premestene = Kolona("SELECT ID FROM planiranje.tmpTeretnica WHERE JobID = @d", "@d", drop).Select(int.Parse).ToList();
            Izvrsi("UPDATE planiranje.tmpTeretnica SET JobID = @k WHERE JobID = @d", "@k", keep, "@d", drop);
            // v3.3.10 (S2, #148): teretnica premeštena na drugi posao dobija stanice tog posla (deo puta grupe) – 4515 (Vrbas 88) na 1931 grupa 2 (Prigrevica 276)
            StaniceTeretnicePosla(keep, premestene);
            Izvrsi("UPDATE planiranje.tmpDokument SET JobID = @k WHERE JobID = @d", "@k", keep, "@d", drop);
            if (Skalar("SELECT OBJECT_ID(N'planiranje.tmpJobsDogadjaj', N'U')") != null) Izvrsi("UPDATE planiranje.tmpJobsDogadjaj SET JobID = @k WHERE JobID = @d", "@k", keep, "@d", drop);
            // v3.3.7 (A3): istorija pripojenog posla ostaje uz njega (svi stari redovi), novi red na oba posla
            // v3.3.7 (A3): pripojen posao se NE briše – zatvara se (stanje obe grupe PRIPOJEN, ključ pošiljke sa oznakom, napomena „pripojen poslu X, vreme“)
            // i ostaje u bazi sa svim svojim poljima; zapisi TL koji su ostali (isti već postoje na poslu koji ostaje) se uklanjaju da ga dosije ne bi našao
            var vreme = DateTime.Now.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
            Izvrsi("DELETE FROM planiranje.tmpJobsPolje WHERE JobID = @d AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%'", "@d", drop);
            Izvrsi("UPDATE planiranje.tmpJobs SET StanjeGrupe1 = @s, StanjeGrupe2 = @s, KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN ' + CAST(@k AS nvarchar(12)) + N': ' + KljucPosiljke, 200) END,"
                   + " Napomena = LEFT(@n + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, " + duz.Max("tmpJobs", "Napomena") + ")"
                   + (ImaKolonu("tmpJobs", "PripojenPoslu") ? ", PripojenPoslu = @k" : "") + ", Izmenjeno = SYSDATETIME(), Izmenio = @kor WHERE ID = @d",
                "@s", StanjePripojen, "@k", keep, "@d", drop, "@n", "Pripojen poslu " + keep + ", " + vreme + " (grupa " + g + "): " + PodaciPosla.Skrati(opis, 300), "@kor", Korisnik);
            // v3.5.0 (A4.6, N31 - 6713 -> 6315 -> 4052): poslovi ranije pripojeni poslu koji se sada pripaja idu na krajnji posao
            PreusmeriPripojene(drop, keep);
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
                    // v3.8.4 (A1): ista zaštita kao pri upisu maila – spajanje koje bi grupi odnelo teretnicu, taru, neto ili kola se vraća, ostala ostaju
                    zabranjeniZaPar.Clear();
                    var preNocne = StanjeAktivnih();
                    var zaustavljeno = new List<string>();
                  ponovo:
                    Izvrsi("SAVE TRANSACTION a1_nocna");
                    var ids = Kolona("SELECT ID FROM planiranje.tmpJobs WHERE ((StanjeGrupe1 = 'STIGLA' AND StanjeGrupe2 = 'CEKA') OR (StanjeGrupe2 = 'STIGLA' AND StanjeGrupe1 = 'CEKA'))" + Iz())
                        .Select(int.Parse).ToList();
                    ProveriParove(ids, ishod, "noćna provera");
                    // v3.3.10 (C1, #16): tranzit istih kola u suprotnom smeru – ista odluka kao posle upisa maila
                    var tranzit = Kolona("SELECT ID FROM planiranje.tmpJobs WHERE VrstaPosla = 'TRANZIT' AND StanjeGrupe1 = 'STIGLA' AND ISNULL(StanjeGrupe2, '') <> 'STIGLA'" + Iz())
                        .Select(int.Parse).ToList();
                    SpojiTranzite(tranzit, ishod, "noćna provera");
                    var gubici = ZastitaGrupa.Gubici(preNocne, StanjeAktivnih());
                    if (gubici.Count > 0)
                    {
                        foreach (var g in gubici) { log?.Upozorenje("  zaštita grupa (A1), noćna provera: " + g.Opis()); zaustavljeno.Add(g.Opis()); }
                        var novi = gubici.SelectMany(g => new[] { g.Job, g.Koren }).Where(zabranjeniZaPar.Add).ToList();
                        Izvrsi("ROLLBACK TRANSACTION a1_nocna");
                        ishod = new IshodUpisa(); ishodUpisa = ishod; noviPosloviMaila.Clear(); grupaDokumenata.Clear();
                        if (novi.Count == 0) throw new InvalidOperationException("zaštita grupa (A1), noćna provera: " + string.Join("; ", zaustavljeno));
                        goto ponovo;
                    }
                    foreach (var z in zaustavljeno.Distinct()) { ishod.InvarijantiZaustavilo++; ishod.Interno.Add("Noćna provera nije spojila posao: " + z + " (invarijanta A1, v3.8.4) – proveriti ručno."); }
                    // v3.3.10 (S10): parovi koji su već spojeni (pripojen posao) se navode kao „već spojen“, ne kao predlog ni „ne spaja se“
                    VecSpojeniParovi(ishod, 7);
                    if (suvo) tx.Rollback(); else tx.Commit();
                }
                catch { try { tx.Rollback(); } catch { } throw; }
            }
            finally { zabranjeniZaPar.Clear(); tx?.Dispose(); c.Dispose(); tx = null; c = null; }
            return ishod;
        }
    }
}
