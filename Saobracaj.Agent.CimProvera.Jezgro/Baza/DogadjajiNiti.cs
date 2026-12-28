using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.7.0 (C2, M6): nevezani događaji maila čekaju posao svoje niti (stanje\dogadjaji_niti.json, 14 dana). Mail bez priloga nema red u
    /// tmpDokument, pa se iz baze ne vidi kojoj niti događaj pripada – zato se nit (Message-ID, References, naslov bez RE/FW) čuva u fajlu stanja.
    /// Kada kasniji mail iste niti dobije TAČNO JEDAN posao (dokumenti maila ili vezani događaji), čekajući događaji se vezuju za taj posao.
    /// </summary>
    internal sealed class CekajuciDogadjajiNiti
    {
        public List<int> Ids { get; set; } = new List<int>();
        public string Nit { get; set; } = "";
        public List<string> Poruke { get; set; } = new List<string>();
        public DateTime Primljeno { get; set; }
        public string Izvor { get; set; } = "";
        public long Uid { get; set; }
        /// <summary>Jedina oznaka voza u naslovu niti (bez razmaka: „SADHER83“, „006BARNIS26“); prazno = nema ili ih je više.</summary>
        public string Oznaka { get; set; } = "";

        public const string ImeFajla = "dogadjaji_niti.json";
        public const int Dana = 14;

        public static List<CekajuciDogadjajiNiti> Ucitaj(string folder)
        {
            try
            {
                var f = Path.Combine(folder ?? "", ImeFajla);
                return File.Exists(f) ? JsonConvert.DeserializeObject<List<CekajuciDogadjajiNiti>>(File.ReadAllText(f, Encoding.UTF8)) ?? new List<CekajuciDogadjajiNiti>() : new List<CekajuciDogadjajiNiti>();
            }
            catch { return new List<CekajuciDogadjajiNiti>(); }
        }

        public static void Sacuvaj(string folder, List<CekajuciDogadjajiNiti> l, DateTime sada)
        {
            Directory.CreateDirectory(folder);
            var f = Path.Combine(folder, ImeFajla);
            var tmp = f + ".tmp";
            File.WriteAllText(tmp, JsonConvert.SerializeObject(l.Where(x => x.Ids.Count > 0 && x.Primljeno >= sada.AddDays(-Dana)).ToList(), Formatting.Indented), new UTF8Encoding(false));
            if (File.Exists(f)) File.Replace(tmp, f, null); else File.Move(tmp, f);
        }

        /// <summary>Message-ID bez &lt;&gt; i razmaka, malim slovima.</summary>
        internal static string NormPoruka(string x) => (x ?? "").Trim().Trim('<', '>').Trim().ToLowerInvariant();

        private static readonly Regex OpstiNaslov = new Regex(@"(?i)najava\s*kp|nova\s*najava|\bplan\b|\bweek\b|\bkw\s?\d|tjedan|nedelj|aviso\s+dbcro|pozicije\s+kola|unos\s+partnera|izve[sš]taj|\breport\b|\bdaily\b|dnevn|\bstatus\b|\bstanje\b|\bspisak\b|\blista\b|^(voz|train|vlak|zug|info|aviso|najava|announcement)$", RegexOptions.Compiled);
        // naslov niti je posle Slicnost.Osnovno velikim slovima, interpunkcija = razmak („SAD HER 83“, „VOZ 006BARNIS26 BAR NIS“, „AVISO VLAK 44280 08“)
        private static readonly Regex OznakaVozaRx = new Regex(@"(?i)\b[a-z]{3} [a-z]{3} ?\d{1,3}\b|\b[a-z]{2,7}\d{2,4}\b|\b\d{2,3}[a-z]{2,8}\d{2}\b|\b\d{2}[a-z]\d{3}\b|\b\d{5} \d{2}\b", RegexOptions.Compiled);

        /// <summary>
        /// Naslov niti je opšti (dnevni avizo, plan nedelje, „Kopija Nova najava KP.xlsx“, „Unos partnera“) – ista nit nosi više vozova, pa nit po naslovu
        /// ne vezuje; izuzetak je naslov sa oznakom voza (SAD-HER 83, 006BARNIS26, SURC015, 26G742, 44280/08).
        /// </summary>
        internal static bool OpstaNit(string nit)
        {
            var t = (nit ?? "").Trim();
            if (t.Length < 6) return true;
            if (!OpstiNaslov.IsMatch(t)) return false;
            return !OznakaVozaRx.IsMatch(t);
        }

        /// <summary>v3.8.3 (B17): UID ranije poruke iste niti (naslov, isti Izvor, poslednjih 14 dana) čiji događaji čekaju posao; opšti naslov ne važi.</summary>
        internal static long? VecJavljena(IEnumerable<CekajuciDogadjajiNiti> cekaju, string nit, long uid, DateTime primljeno, string izvor)
        {
            if (string.IsNullOrEmpty(nit) || OpstaNit(nit)) return null;
            return cekaju.Where(x => x.Uid != uid && x.Izvor == izvor && string.Equals(x.Nit, nit, StringComparison.OrdinalIgnoreCase) && x.Primljeno <= primljeno && x.Primljeno >= primljeno.AddDays(-Dana))
                .OrderBy(x => x.Primljeno).Select(x => (long?)x.Uid).FirstOrDefault();
        }

        /// <summary>v3.8.4 (C7): pravac iz oznake šatla – „HERSAD96“ = dolazak (1), „SADHER96“ = odlazak (2); druga oznaka = null.</summary>
        internal static int? GrupaSatla(string oznaka) =>
            Regex.IsMatch(oznaka ?? "", @"^HERSAD\d") ? 1 : Regex.IsMatch(oznaka ?? "", @"^SADHER\d") ? 2 : (int?)null;

        /// <summary>Oznake voza u naslovu niti, bez razmaka i crtica („SAD HER 94“ → „SADHER94“).</summary>
        internal static List<string> OznakeNiti(string nit) =>
            OznakaVozaRx.Matches(nit ?? "").Cast<Match>().Select(x => Regex.Replace(x.Value.ToUpperInvariant(), @"[^A-Z0-9]", "")).Distinct().ToList();

        // v3.8.1 (B6, M6 – vozovi Rail & Sea Gdynia – Surčin): oznaka serije „SURC015“ / „SURC 015“ (4–7 slova i tačno 3 cifre); opšte reči ispred broja nisu serija
        private static readonly Regex SerijaRx = new Regex(@"(?i)\b(?!(?:train|zug|wagen|wagon|vagon|vagona|kola|lista|list|vlak|voza|voz|treno|teren|tren|week|april|march|mart|total|invoice|broj|faktura|posao|ponuda|offer|order|weight|pack|part|page|unit|coil)\b)([a-z]{4,7}) ?(\d{3})\b", RegexOptions.Compiled);

        /// <summary>
        /// v3.8.1 (B6): jedina oznaka serije voza u naslovu („Aviso next Surcin Train (SURC015)“, „… loaded train SURC 015“ → SURC015). Prazno kada je nema,
        /// kada ih je više ili kada naslov navodi još jedan voz („(SURC 016) + empty train S15“) – takav događaj ostaje nevezan.
        /// </summary>
        internal static string OznakaSerije(string naslov)
        {
            var nit = UpisUBazu.NaslovNiti(naslov);
            var l = SerijaRx.Matches(nit).Cast<Match>().Select(x => (x.Groups[1].Value + x.Groups[2].Value).ToUpperInvariant()).Distinct().ToList();
            if (l.Count != 1 || Regex.IsMatch(nit, @"(?i)\b[a-z]{1,3}\d{2,3}\b") || ViseVozova(nit)) return "";
            return l[0];
        }

        private static readonly Regex KratkaSerijaRx = new Regex(@"(?<![A-Za-z0-9])(?:(?<ex>ex[ -]?)?(?<sl>[A-Z]{4,7}) ?(?<br>\d{3})|(?<sl>[A-Z]) ?(?<br>\d{2}))(?![A-Za-z0-9])", RegexOptions.Compiled);
        private static readonly Regex PrazanRx = new Regex(@"(?i)\b(?:empty|empties|prazan|prazn[aiue]|prazni[hm]?|leer\w*)\b", RegexOptions.Compiled);

        /// <summary>
        /// v3.8.2 (B7, M6): nit koja nosi dva voza iste serije – puni i povratak praznog („Aviso next Surcin Train (SURC 016) + empty train S15“; S15 = exSURC 015). Voz se
        /// određuje iz samog teksta poruke, pa iz najviše tri citirane (UID 4762 „ETA Sturovo:23:00“ odgovara na „Did you take over empty exSURC 015 set?“). Prva poruka
        /// koja navodi tačno jedan voz odlučuje; poruka sa oba voza ili bez navoda u citatima = null (ostaju obična pravila). Naslov bez kratke oznake praznog = null.
        /// Vraća prvo slovo serije, broj i da li je prazan povratak. Čista funkcija.
        /// </summary>
        internal static (char slovo, int broj, bool prazan)? VozPoruke(string naslov, string telo)
        {
            var nit = naslov ?? "";
            var nas = KratkaSerijaRx.Matches(nit).Cast<Match>().Select(x => (sl: x.Groups["sl"].Value[0], br: int.Parse(x.Groups["br"].Value), poz: x.Index)).ToList();
            var prazni = nas.Where(x => { var pre = nit.Substring(Math.Max(0, x.poz - 14), Math.Min(14, x.poz)); var posle = nit.Substring(x.poz, Math.Min(14, nit.Length - x.poz)); return PrazanRx.IsMatch(pre) || PrazanRx.IsMatch(posle); })
                .Select(x => (x.sl, x.br)).Distinct().ToList();
            var svi = nas.Select(x => (x.sl, x.br)).Distinct().ToList();
            if (prazni.Count != 1 || svi.Count > 2 || svi.Any(x => x.sl != prazni[0].sl)) return null;
            var p = prazni[0];
            if (svi.Count == 1) return (p.sl, p.br, true);   // „S15 prazan“ – nit samo povratka
            var pun = svi.First(x => x != p);
            var t = (telo ?? "").Replace("\r", "");
            var gran = Radionica.IzvlacenjeDogadjaja.ZaglavljeCitata.Matches(t).Cast<Match>().Select(x => x.Index).ToList();
            for (var i = 0; i <= Math.Min(3, gran.Count); i++)
            {
                var od = i == 0 ? 0 : gran[i - 1]; var doo = i < gran.Count ? gran[i] : t.Length;
                // zaglavlje citata (Subject: ista nit) nije navod voza
                var deo = Regex.Replace(t.Substring(od, doo - od), @"(?im)^[ \t>]*\*?(?:Subject|Betreff|Predmet|Temat|Tárgy|Oggetto|Objet)\*?[ \t]*:.*$", "");
                var nav = KratkaSerijaRx.Matches(deo).Cast<Match>().Select(x => (sl: x.Groups["sl"].Value[0], br: int.Parse(x.Groups["br"].Value))).Where(x => x == p || x == pun).Distinct().ToList();
                if (nav.Count == 2) return null;
                var prazanUTekstu = Regex.IsMatch(deo, @"(?i)\b(?:empty|leere?r?)\s+(?:train|set|rake|wagons|zug)\b|\bprazan\s+voz\b");
                if (nav.Count == 1) return nav[0] == p ? (p.sl, p.br, true) : prazanUTekstu ? ((char, int, bool)?)null : (pun.sl, pun.br, false);
                if (prazanUTekstu) return (p.sl, p.br, true);
            }
            return null;
        }

        /// <summary>v3.8.2 (B7): oznaka serije dokumenata („SURC015“) je voz iz <see cref="VozPoruke"/>.</summary>
        internal static bool IstaSerija(string oznakaSerije, (char slovo, int broj, bool prazan) v) =>
            !string.IsNullOrEmpty(oznakaSerije) && oznakaSerije.Length >= 7 && oznakaSerije[0] == v.slovo && int.TryParse(oznakaSerije.Substring(oznakaSerije.Length - 3), out var n) && n == v.broj;

        /// <summary>v3.7.0 (C2): naslov sa dve različite oznake šatla („HER-SAD 95 / SAD-HER 94“) nosi dva voza (broj avize uz oznaku – „44280/08 SAD-HER 89“ – je isti voz) – događaji takve niti ne čekaju posao.</summary>
        internal static bool ViseVozova(string nit) =>
            Regex.Matches(nit ?? "", @"(?i)\b[a-z]{3} ?[a-z]{3} ?\d{1,3}\b").Cast<Match>().Select(x => Regex.Replace(x.Value.ToUpperInvariant(), @"[^A-Z0-9]", "")).Distinct().Count() >= 2;

        /// <summary>
        /// Čekajući unosi koji pripadaju niti maila: Message-ID unosa je u References/In-Reply-To maila (ili obrnuto), ili isti naslov niti koji nije opšti
        /// – oba u <see cref="Dana"/> dana i istog izvora.
        /// </summary>
        internal static List<CekajuciDogadjajiNiti> IzNiti(IEnumerable<CekajuciDogadjajiNiti> l, string nit, string poruka, IEnumerable<string> prethodni, DateTime primljeno, string izvor,
            string oznakaPosla = null, string serijaMaila = null)
        {
            var serija = serijaMaila ?? "";
            var oz = Regex.Replace((oznakaPosla ?? "").ToUpperInvariant(), @"[^A-Z0-9]", "");
            var moje = new HashSet<string>((prethodni ?? Enumerable.Empty<string>()).Select(NormPoruka).Where(x => x.Length > 3));
            var ja = NormPoruka(poruka);
            var poNaslovu = !OpstaNit(nit);
            return l.Where(x => string.Equals(x.Izvor ?? "", izvor ?? "", StringComparison.OrdinalIgnoreCase)
                    && Math.Abs((x.Primljeno - primljeno).TotalDays) <= Dana
                    && (x.Poruke.Any(p => moje.Contains(NormPoruka(p))) || (ja.Length > 3 && x.Poruke.Skip(1).Any(p => NormPoruka(p) == ja))
                        || (poNaslovu && string.Equals(x.Nit ?? "", nit ?? "", StringComparison.Ordinal))
                        || (oz.Length >= 5 && string.Equals(x.Oznaka ?? "", oz, StringComparison.Ordinal))
                        || (serija.Length >= 7 && string.Equals(x.Oznaka ?? "", serija, StringComparison.Ordinal))))
                .ToList();
        }
    }

    internal sealed partial class UpisUBazu
    {
        /// <summary>v3.7.0 (C2): folder stanja (dogadjaji_niti.json); null = bez naknadnog vezivanja događaja po niti.</summary>
        public string FolderStanja;

        /// <summary>v3.7.0 (C2): ID-jevi događaja ovog maila upisanih bez posla.</summary>
        private readonly List<int> nevezaniDogadjajiMaila = new List<int>();

        /// <summary>
        /// v3.7.0 (C2, M6): posle upisa maila – (1) nevezani događaji ovog maila čekaju nit; (2) mail sa tačno jednim poslom vezuje čekajuće
        /// događaje iste niti (ranije poruke niti bez posla: avizo, ETA pre dokumenata).
        /// </summary>
        private void DogadjajiNiti(MailZaUpis m, IshodUpisa ishod)
        {
            if (string.IsNullOrEmpty(FolderStanja)) { nevezaniDogadjajiMaila.Clear(); return; }
            try
            {
                var l = CekajuciDogadjajiNiti.Ucitaj(FolderStanja);
                var nit = NaslovNiti(m.Naslov);
                var promena = false;
                var poslovi = Kolona("SELECT DISTINCT JobID FROM planiranje.tmpDokument WHERE UID = @u AND Sanduce = @s AND JobID IS NOT NULL" + Iz(), "@u", m.Uid, "@s", N(m.Sanduce, 200))
                    .Select(x => Convert.ToInt32(x)).Where(x => x > 0).Select(KorenPosla).Where(x => x > 0).Distinct().ToList();
                if (poslovi.Count == 1)
                {
                    var j = poslovi[0];
                    var refJ = Skalar("SELECT ISNULL(Referenca, '') FROM planiranje.tmpJobs WHERE ID = @j", "@j", j) as string;
                    foreach (var c in CekajuciDogadjajiNiti.IzNiti(l, nit, m.MessageId, m.Prethodni, m.Primljeno, NormIzvor(Izvor), refJ, CekajuciDogadjajiNiti.OznakaSerije(m.Naslov)))
                    {
                        var vezano = IzvrsiBroj("UPDATE planiranje.tmpJobsDogadjaj SET JobID = @j WHERE JobID IS NULL AND ID IN (" + string.Join(",", c.Ids.Distinct()) + ")" + Iz(), "@j", j);
                        if (vezano > 0)
                        {
                            ishod.Napomene.Add("naknadno vezano " + vezano + " događaja iz niti (UID " + c.Uid + ", „" + c.Nit + "“) za posao " + j + " (v3.7.0 C2)");
                            Istorija(j, null, null, null, null, null, "DOGADJAJ", PodaciPosla.Skrati("naknadno vezano " + vezano + " događaja iz ranije poruke iste niti (UID " + c.Uid + ")", 400));
                            EtaNaknadnoVezanih(j, c, ishod);
                        }
                        l.Remove(c); promena = true;
                    }
                }
                if (nevezaniDogadjajiMaila.Count > 0 && !CekajuciDogadjajiNiti.ViseVozova(nit))
                {
                    var poruke = new List<string> { m.MessageId ?? "" }.Concat(m.Prethodni ?? new List<string>()).Select(CekajuciDogadjajiNiti.NormPoruka).Where(x => x.Length > 3).Distinct().Take(30).ToList();
                    if (poruke.Count > 0 || !CekajuciDogadjajiNiti.OpstaNit(nit))
                    {
                        if (string.IsNullOrEmpty(m.MessageId)) poruke.Insert(0, "");
                        l.Add(new CekajuciDogadjajiNiti { Ids = nevezaniDogadjajiMaila.Distinct().ToList(), Nit = nit, Poruke = poruke, Primljeno = m.Primljeno, Izvor = NormIzvor(Izvor), Uid = m.Uid,
                            Oznaka = CekajuciDogadjajiNiti.OznakeNiti(nit).FirstOrDefault() ?? CekajuciDogadjajiNiti.OznakaSerije(m.Naslov) });
                        promena = true;
                    }
                }
                if (promena) CekajuciDogadjajiNiti.Sacuvaj(FolderStanja, l, m.Primljeno);
            }
            catch (Exception ex) when (!(ex is System.Data.SqlClient.SqlException)) { ZabeleziIzuzetak(ex); ishod.Napomene.Add("događaji niti (C2) nisu obrađeni: " + ex.Message); }
            finally { nevezaniDogadjajiMaila.Clear(); }
        }

        /// <summary>
        /// v3.8.4 (C7, N117 – SAD-HER 96, UID 5290 „ETA Subotica 27.12.2026. 02:00“, posao otvoren tek iz lista UID 5330): ETA iz najave koja je čekala posao dopisuje se
        /// u ETA1/ETA2 kada je polje prazno. Oznaka šatla nosi pravac (HER-SAD = dolazak, SAD-HER = odlazak); bez oznake šatla važi pravilo za ETA iz maila.
        /// </summary>
        private void EtaNaknadnoVezanih(int j, CekajuciDogadjajiNiti c, IshodUpisa ishod)
        {
            if (!ImaKolonu("tmpJobs", "ETA1")) return;
            var l = new List<(Radionica.Dogadjaj d, int? grupa)>();
            using (var cmd = Komanda("SELECT MestoID, ISNULL(MestoTekst, ''), Vreme, ISNULL(VremenskaZona, ''), ISNULL(Pouzdanost, 0)" + (ImaKolonu("tmpJobsDogadjaj", "Grupa") ? ", Grupa" : ", NULL")
                + " FROM planiranje.tmpJobsDogadjaj WHERE JobID = @j AND Tip = 'ETA' AND Vreme IS NOT NULL AND ID IN (" + string.Join(",", c.Ids.Distinct()) + ") ORDER BY ID DESC", "@j", j))
            using (var rd = cmd.ExecuteReader())
                while (rd.Read())
                {
                    if (!SrednjoevropskaZona(rd.GetString(3))) continue;
                    var v = rd.GetDateTime(2);
                    l.Add((new Radionica.Dogadjaj { Tip = "ETA", MestoID = rd.IsDBNull(0) ? (int?)null : rd.GetInt32(0), MestoTekst = rd.GetString(1), VremenskaZona = rd.GetString(3),
                        Vreme = new DateTimeOffset(v, TimeZoneInfo.FindSystemTimeZoneById("Central Europe Standard Time").GetUtcOffset(v)), Pouzdanost = Convert.ToInt32(rd.GetValue(4)) },
                        rd.IsDBNull(5) ? CekajuciDogadjajiNiti.GrupaSatla(c.Oznaka) : Convert.ToInt32(rd.GetValue(5))));
                }
            foreach (var (d, grupa) in l.Take(1))
            {
                var p = Red("SELECT ETA1, ETA2, Stanica3ID FROM planiranje.tmpJobs WHERE ID = @j", "@j", j);
                var g = grupa ?? (d.MestoID.HasValue && p.TryGetValue("Stanica3ID", out var s) && s is int s3 && s3 == d.MestoID.Value ? 2 : 1);
                if (p.TryGetValue("ETA" + g, out var ima) && Prazna(ima)) EtaPravca(j, g, d, null, ishod, c.Primljeno);
            }
        }

        /// <summary>v3.8.4 (C7): zona u kojoj je sat isti kao u Srbiji (prazno = podrazumevano Europe/Belgrade).</summary>
        internal static bool SrednjoevropskaZona(string z) => string.IsNullOrWhiteSpace(z) || Regex.IsMatch(z.Trim(), @"^(?i)(?:CET|CEST|MEZ|MESZ|Europe/(?:Belgrade|Budapest|Berlin|Vienna|Zagreb|Ljubljana|Prague|Warsaw))$");

        /// <summary>
        /// v3.8.3 (B17): UID ranije poruke iste niti čiji događaji već čekaju posao (INTERNO „događaj bez posla“ je tada poslat), ili null. Opšti naslov nije nit voza.
        /// </summary>
        private long? NitVecJavljena(MailZaUpis m)
        {
            if (string.IsNullOrEmpty(FolderStanja)) return null;
            var nit = NaslovNiti(m.Naslov);
            return CekajuciDogadjajiNiti.VecJavljena(CekajuciDogadjajiNiti.Ucitaj(FolderStanja), nit, m.Uid, m.Primljeno, NormIzvor(Izvor));
        }

        /// <summary>
        /// v3.8.3 (B17, BC_GR07 → posao 3698 sa dokumentima od 7.12.): poslovi čiji dokumenti nose isti naslov niti, stariji od 14 a mlađi od 45 dana – samo kandidat
        /// (ista nit posle dve nedelje obično govori o praznom povratku), nikad automatska veza.
        /// </summary>
        private List<string> KandidatiStareNiti(MailZaUpis m)
        {
            var nit = NaslovNiti(m.Naslov);
            var l = new Dictionary<int, DateTime>();
            if (nit.Length < 5 || CekajuciDogadjajiNiti.OpstaNit(nit)) return new List<string>();
            using (var cmd = Komanda("SELECT JobID, ISNULL(Naslov, ''), Primljeno FROM planiranje.tmpDokument WHERE JobID IS NOT NULL AND Primljeno >= DATEADD(day, -45, @t) AND Primljeno < DATEADD(day, -14, @t)" + Iz(), "@t", m.Primljeno))
            using (var rd = cmd.ExecuteReader())
                while (rd.Read()) if (NaslovNiti(rd.GetString(1)) == nit) l[rd.GetInt32(0)] = rd.GetDateTime(2);
            return l.OrderByDescending(x => x.Value).Take(3).Select(x => "posao " + x.Key + ": ista nit, dokumenti od " + x.Value.ToString("dd.MM.", System.Globalization.CultureInfo.InvariantCulture) + " – možda povratak istih kola").ToList();
        }

        /// <summary>v3.7.0 (C2): pripojen posao → posao kome je pripojen (lanac do 5 koraka); 0 = posao ne postoji.</summary>
        private int KorenPosla(int j)
        {
            if (!ImaKolonu("tmpJobs", "PripojenPoslu")) return Skalar("SELECT ID FROM planiranje.tmpJobs WHERE ID = @j", "@j", j) == null ? 0 : j;
            for (int i = 0; i < 5; i++)
            {
                var p = Skalar("SELECT ISNULL(PripojenPoslu, 0) FROM planiranje.tmpJobs WHERE ID = @j", "@j", j);
                if (p == null) return 0;
                var k = Convert.ToInt32(p);
                if (k == 0 || k == j) return j;
                j = k;
            }
            return j;
        }
    }
}
