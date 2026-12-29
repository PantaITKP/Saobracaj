using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MimeKit;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera
{
    /// <summary>
    /// v3.0.5: dnevni sažetak agenta. Svaka obrađena poruka i svako slanje (poslato / blokirano prekidačem) upisuju se kao red u
    /// stanje\dnevnik\yyyy-MM-dd.jsonl (bez sadržaja dokumenata: naslov, pošiljalac, status, pravila, brojevi upisa). Jednom dnevno, u prvom
    /// prolazu posle DnevniSazetakSat, agent šalje sažetak prethodnog dana na agenti@ (broj mailova, odluke, izveštaji, greške po pravilu,
    /// upis poslova). Poslednji poslat dan je u stanje\dnevnik\sazetak_poslat.txt.
    /// </summary>
    internal static class DnevniSazetak
    {
        public const string Folder = "dnevnik";
        public const string Oznaka = "sazetak_poslat.txt";

        private static readonly object brava = new object();

        private static string Dir(string stanje) => Path.Combine(stanje, Folder);
        internal static string Fajl(string stanje, DateTime dan) => Path.Combine(Dir(stanje), dan.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".jsonl");

        private static void Dodaj(string stanje, DateTime vreme, JObject o)
        {
            if (string.IsNullOrEmpty(stanje)) return;
            lock (brava)
            {
                Directory.CreateDirectory(Dir(stanje));
                File.AppendAllText(Fajl(stanje, vreme.Date), o.ToString(Formatting.None) + Environment.NewLine, new UTF8Encoding(false));
            }
        }

        /// <summary>Red za obrađenu poruku (ili pokušaj koji je završio izuzetkom – <paramref name="izuzetak"/>).</summary>
        public static void ZapisiPoruku(string stanje, DateTime vreme, UlaznaPoruka u, RezultatObrade r, string izuzetak = null)
        {
            var m = u?.Poruka;
            var nalazi = new JArray();
            foreach (var n in r?.Provera?.Listovi?.SelectMany(l => l.Nalazi) ?? Enumerable.Empty<Nalaz>())
                nalazi.Add(new JObject { ["p"] = n.Pravilo ?? "", ["t"] = n.Tezina ?? "", ["i"] = n.SamoInterno });
            var o = new JObject
            {
                ["tip"] = "poruka",
                ["vreme"] = vreme.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                ["folder"] = u?.Folder ?? "",
                ["uid"] = u?.Uid ?? 0,
                ["odlazni"] = u?.Odlazni ?? false,
                ["od"] = PrimaociLive.Ocisti(m?.From.Mailboxes.FirstOrDefault()?.Address),
                ["naslov"] = (m?.Subject ?? "").Trim(),
                ["korak"] = izuzetak != null ? "Izuzetak" : (r?.Korak.ToString() ?? ""),
                ["status"] = r?.Status ?? "",
                ["odluka"] = r?.Odluka ?? "",
                ["poruke"] = new JArray((r?.Poruke ?? new List<PripremljenaPoruka>()).Select(x => x.Vrsta ?? "")),
                ["nalazi"] = nalazi,
                // registar R-L226 (sažetak 30.11.: „program 3.3.2“, a radile su 3.2.7, 3.3.0 i 3.3.1): verzija programa koja je obradila mail
                ["program"] = Izvestaj.ProgramKratko(),
            };
            if (r?.Upis != null)
                o["upis"] = new JObject
                {
                    ["dokumenata"] = r.Upis.Dokumenata, ["novih"] = r.Upis.NovihPoslova, ["izmenjenih"] = r.Upis.IzmenjenihPoslova, ["istih"] = r.Upis.IstihPoslova,
                    ["teretnica"] = r.Upis.Teretnica, ["stavki"] = r.Upis.Stavki, ["prilozi"] = r.Upis.PrilogaSnimljeno,
                    // v3.3.0 (L4): samoprovera – invarijante, CIT 7 koji čekaju, predlozi i spajanja parova
                    ["invarijante"] = r.Upis.InvarijantiZaustavilo, ["cit7_ceka"] = r.Upis.Cit7Ceka, ["cit7_primenjen"] = r.Upis.Cit7Primenjen,
                    ["predlozi_para"] = r.Upis.PredloziPara, ["spojeno_parova"] = r.Upis.SpojenihParova,
                    // v3.3.6 (M): poslovi ažurirani posle prebacivanja u najavu
                    ["posle_najave"] = new JArray(r.Upis.PosleNajave.Distinct()),
                    // v3.3.13 (D4 / Z4): koji upis je invarijanta zaustavila (posao, grupa, polja)
                    ["zaustavljeno"] = new JArray(r.Upis.Zaustavljeno),
                };
            // v3.2.3 (B9): folder priloga po poslu nije dostupan – prilog ostaje u arhivi pošte
            if (!string.IsNullOrEmpty(r?.Upis?.PriloziGreska)) o["prilozi_greska"] = r.Upis.PriloziGreska;
            if (!string.IsNullOrEmpty(r?.GreskaUpisa)) o["greska_upisa"] = r.GreskaUpisa;
            // v3.2.5 (A7): mail koji nije saobraćajni – sumnjiv (phishing)
            if (!string.IsNullOrEmpty(r?.Sumnjiv)) o["sumnjiv"] = r.Sumnjiv;
            // v3.2.4 (F): strane koje je API odbacio kao ne-tovarni list
            if (r?.Ishod?.ApiOdbacene?.Count > 0) o["api_odbacene"] = new JArray(r.Ishod.ApiOdbacene);
            if (!string.IsNullOrEmpty(izuzetak ?? r?.Greska)) o["greska"] = izuzetak ?? r.Greska;
            Dodaj(stanje, vreme, o);
        }

        /// <summary>v3.3.0 (C1): rezultat noćne provere parova (spojeno, predlozi).</summary>
        public static void ZapisiParove(string stanje, DateTime vreme, int spojeno, int predlozi, string greska = null, IEnumerable<string> detalji = null)
        {
            var o = new JObject { ["tip"] = "parovi", ["vreme"] = vreme.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), ["spojeno"] = spojeno, ["predlozi"] = predlozi };
            if (greska != null) o["greska"] = greska;
            // v3.3.7 (A4, A7): svako noćno spajanje i predlog ulaze u dnevni sažetak – isti izvor kao red loga
            if (detalji != null) o["detalji"] = new JArray(detalji.ToArray()); // v3.3.8 (A5): bez odsecanja
            Dodaj(stanje, vreme, o);
        }

        /// <summary>Red za slanje: poslato ili blokirano prekidačem (razlog).</summary>
        public static void ZapisiSlanje(string stanje, DateTime vreme, MimeMessage m, bool poslato, string razlog)
        {
            var o = new JObject
            {
                ["tip"] = "slanje",
                ["vreme"] = vreme.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                ["ishod"] = poslato ? "poslato" : "blokirano",
                ["naslov"] = (m?.Subject ?? "").Trim(),
                ["za"] = string.Join(", ", (m?.To.Mailboxes ?? Enumerable.Empty<MailboxAddress>()).Concat(m?.Cc.Mailboxes ?? Enumerable.Empty<MailboxAddress>()).Select(x => x.Address)),
                ["vrsta"] = m?.Headers[Mail.Slanje.ZaglavljeVrste] ?? "",
            };
            if (razlog != null) o["razlog"] = razlog;
            Dodaj(stanje, vreme, o);
        }

        /// <summary>v3.2.4 (E): završen prekid veze sa sandučetom (od – do, broj neuspelih prolaza, obrađeno posle prekida) – lokalno vreme.</summary>
        public static void ZapisiPrekid(string stanje, PrekidVeze p, DateTimeOffset kraj, int obradjeno)
        {
            if (p == null) return;
            var o = new JObject
            {
                ["tip"] = "prekid",
                ["od"] = p.Od.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                ["do"] = kraj.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                ["prolaza"] = p.Neuspelih, ["upozorenje"] = p.UpozorenjePoslato, ["greska"] = p.Greska ?? "", ["obradjeno_posle"] = obradjeno,
            };
            Dodaj(stanje, kraj.LocalDateTime, o);
        }

        /// <summary>v3.3.14 (D3): redovi noćne provere po vrsti – spojeno, predlozi, nije spojen (ostalo uz predloge). Čista funkcija.</summary>
        internal static List<(string naslov, List<string> redovi)> PodeliNocnu(IEnumerable<string> det)
        {
            var spojeno = new List<string>(); var predlozi = new List<string>(); var nije = new List<string>();
            foreach (var d in det ?? Enumerable.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(d)) continue;
                if (System.Text.RegularExpressions.Regex.IsMatch(d, @"(?i)\bpredlo[gz]\w*")) predlozi.Add(d);
                else if (System.Text.RegularExpressions.Regex.IsMatch(d, @"(?i)\bnije spojen")) nije.Add(d);
                else if (System.Text.RegularExpressions.Regex.IsMatch(d, @"(?i)\bpripojen\b|\bspojen[oa]?\b|←")) spojeno.Add(d);
                else predlozi.Add(d);
            }
            return new List<(string, List<string>)> { ("spojeno", spojeno), ("predlozi (ručna odluka)", predlozi), ("nije spojen (po pravilu)", nije) };
        }

        /// <summary>v3.3.14 (D3): ključ reda noćne provere bez datuma i brojeva u zagradama vremena – isti par sa istim razlogom je isti red.</summary>
        internal static string KljucRedaNocne(string d) =>
            System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(d ?? "", @"\(\d{1,2}:\d{2}\)|\d{1,2}:\d{2}|\d{1,2}\.\d{1,2}\.\d{4}\.?|razmak \d+ dana|\d+ dana", ""), @"\s+", " ").Trim();

        /// <summary>v3.3.14 (D3): prvi dan (u poslednjih <paramref name="dana"/> dana, bez današnjeg) kada se isti red noćne provere pojavio.</summary>
        private static Dictionary<string, DateTime> RanijiRedoviNocne(string stanje, DateTime dan, int dana)
        {
            var rez = new Dictionary<string, DateTime>();
            for (int i = dana; i >= 1; i--)
            {
                var d0 = dan.Date.AddDays(-i);
                List<JObject> r;
                try { r = Redovi(stanje, d0); } catch { continue; }
                foreach (var x in r.Where(x => (string)x["tip"] == "parovi"))
                    if (x["detalji"] is JArray a)
                        foreach (var d in a) { var k = KljucRedaNocne((string)d); if (!rez.ContainsKey(k)) rez[k] = d0; }
            }
            return rez;
        }

        private static List<JObject> Redovi(string stanje, DateTime dan)
        {
            var f = Fajl(stanje, dan);
            var l = new List<JObject>();
            if (!File.Exists(f)) return l;
            foreach (var red in File.ReadAllLines(f, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(red)) continue;
                try { l.Add(JObject.Parse(red)); } catch { }
            }
            return l;
        }

        /// <summary>Tekst sažetka za jedan dan.</summary>
        /// <summary>v3.8.4 (K7, „Posle 7 dana“): aktivne teretnice agenta bez posla koje su na dan sažetka napunile 7 dana – zato se svaka javlja tačno jednom. Samo čitanje.</summary>
        internal static List<string> SpiskoviBezPosla(string konekcija, DateTime dan)
        {
            var l = new List<string>();
            if (string.IsNullOrEmpty(konekcija)) return l;
            using (var c = Baza.UpisUBazu.Otvori(konekcija))
            using (var cmd = new System.Data.SqlClient.SqlCommand("SELECT t.ID, t.Kreirano, ISNULL(d.ImeFajla, ''), ISNULL(d.Naslov, ''), ISNULL(d.UID, 0), (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) FROM planiranje.tmpTeretnica t"
                + " LEFT JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID WHERE t.JobID IS NULL AND t.Izvor = 'Agent' AND ISNULL(t.Zamenjena, 0) = 0 AND t.Kreirano >= @od AND t.Kreirano < @do ORDER BY t.ID", c))
            {
                cmd.Parameters.AddWithValue("@od", dan.Date.AddDays(-7)); cmd.Parameters.AddWithValue("@do", dan.Date.AddDays(-6));
                using (var r = cmd.ExecuteReader())
                    while (r.Read())
                        l.Add("teretnica " + r.GetValue(0) + " (" + Convert.ToDateTime(r.GetValue(1)).ToString("dd.MM.yyyy.", CultureInfo.InvariantCulture) + "), " + r.GetValue(5) + " kola, UID " + r.GetValue(4) + " „" + r.GetValue(2) + "“, mail „" + r.GetValue(3) + "“");
            }
            return l;
        }

        public static string Sastavi(string stanje, DateTime dan, string rezim, string server, string verzija, List<string> spiskoviBezPosla = null)
        {
            var redovi = Redovi(stanje, dan);
            var poruke = redovi.Where(x => (string)x["tip"] == "poruka").ToList();
            var slanja = redovi.Where(x => (string)x["tip"] == "slanje").ToList();
            // poslednji pokušaj po poruci (ponovljeni pokušaji iste poruke se ne broje dvaput)
            var poPoruci = poruke.GroupBy(x => (string)x["folder"] + "/" + (long)x["uid"]).Select(g => g.Last()).ToList();
            var sopstvene = poPoruci.Where(x => (string)x["status"] == "Preskoceno").ToList();
            var mailovi = poPoruci.Except(sopstvene).ToList();
            var sb = new StringBuilder();
            sb.AppendLine("Dnevni sažetak agenta CimProvera – " + dan.ToString("dd.MM.yyyy.", CultureInfo.InvariantCulture) + " (režim " + rezim + ")");
            sb.AppendLine();
            sb.AppendLine("MAILOVI: " + mailovi.Count + " (dolaznih " + mailovi.Count(x => !(bool)x["odlazni"]) + ", odlaznih " + mailovi.Count(x => (bool)x["odlazni"]) + ")"
                + "; sopstvene poruke agenta (preskočene): " + sopstvene.Count
                + "; pokušaja sa privremenom greškom: " + poruke.Count(x => (string)x["korak"] == "PrivremenaGreska" || (string)x["korak"] == "Izuzetak"));
            sb.AppendLine();
            sb.AppendLine("ODLUKE (status maila):");
            if (mailovi.Count == 0) sb.AppendLine("  –");
            foreach (var g in mailovi.GroupBy(x => ((string)x["status"]).Length > 0 ? (string)x["status"] : "(bez statusa – " + (string)x["korak"] + ")").OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
                sb.AppendLine("  " + g.Key + ": " + g.Count());
            sb.AppendLine();
            sb.AppendLine("IZVEŠTAJI I PORUKE:");
            var vrste = poruke.SelectMany(x => (x["poruke"] as JArray ?? new JArray()).Select(v => (string)v)).GroupBy(v => v).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).ToList();
            sb.AppendLine("  pripremljeno po vrsti: " + (vrste.Count == 0 ? "–" : string.Join(", ", vrste.Select(g => g.Key + " " + g.Count()))));
            var blok = slanja.Where(x => (string)x["ishod"] == "blokirano").ToList();
            sb.AppendLine("  poslato: " + slanja.Count(x => (string)x["ishod"] == "poslato") + "; blokirano prekidačem: " + blok.Count);
            foreach (var b in blok.GroupBy(x => (string)x["razlog"])) sb.AppendLine("    – " + b.Key + ": " + b.Count());
            sb.AppendLine();
            sb.AppendLine("GREŠKE PO PRAVILU (greška / upozorenje / INTERNO):");
            var nal = mailovi.SelectMany(x => (x["nalazi"] as JArray ?? new JArray()).OfType<JObject>()).ToList();
            var pravila = nal.GroupBy(x => (string)x["p"]).Select(g => new
            {
                p = g.Key,
                gr = g.Count(x => !(bool)x["i"] && (string)x["t"] == Tezina.Greska),
                up = g.Count(x => !(bool)x["i"] && (string)x["t"] == Tezina.Upozorenje),
                it = g.Count(x => (bool)x["i"]),
            }).Where(x => x.gr + x.up + x.it > 0).OrderByDescending(x => x.gr).ThenByDescending(x => x.up).ThenBy(x => x.p, StringComparer.Ordinal).ToList();
            if (pravila.Count == 0) sb.AppendLine("  –");
            foreach (var x in pravila) sb.AppendLine("  " + x.p.PadRight(14) + " " + x.gr + " / " + x.up + " / " + x.it);
            sb.AppendLine();
            var upisi = mailovi.Select(x => x["upis"] as JObject).Where(x => x != null).ToList();
            int S(string k) => upisi.Sum(x => (int?)x[k] ?? 0);
            var greskeUpisa = mailovi.Where(x => x["greska_upisa"] != null).ToList();
            sb.AppendLine("UPIS POSLOVA (planiranje.tmp*, Izvor = Agent): mailova sa upisom " + upisi.Count + "; poslova novih " + S("novih") + ", izmenjenih " + S("izmenjenih")
                + ", istih " + S("istih") + "; teretnica " + S("teretnica") + ", stavki " + S("stavki") + "; grešaka upisa " + greskeUpisa.Count);
            foreach (var x in greskeUpisa) sb.AppendLine("  – UID " + (long)x["uid"] + " „" + (string)x["naslov"] + "“: " + (string)x["greska_upisa"]);
            // v3.2.3 (B9): prilozi po poslu (\\192.168.1.6\ai\Agent CIM\<ID posla>)
            var bezFoldera = mailovi.Where(x => x["prilozi_greska"] != null).ToList();
            sb.AppendLine("PRILOZI PO POSLU: snimljeno " + S("prilozi") + "; folder nedostupan u " + bezFoldera.Count + " mailova" + (bezFoldera.Count > 0 ? " (prilozi su u arhivi pošte; posle popravke: --popuni-priloge)" : ""));
            foreach (var x in bezFoldera.Take(10)) sb.AppendLine("  – UID " + (long)x["uid"] + " „" + (string)x["naslov"] + "“: " + (string)x["prilozi_greska"]);
            var greske = poruke.Where(x => x["greska"] != null).ToList();
            if (greske.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("GREŠKE OBRADE:");
                // v3.3.6 (B): i pošiljalac (pad procesa: prilog pri padu je u tekstu greške)
                foreach (var x in greske) sb.AppendLine("  – " + (string)x["vreme"] + " UID " + (long)x["uid"] + " „" + (string)x["naslov"] + "“" + ((string)x["od"] is string od && od.Length > 0 ? " od " + od : "") + ": " + (string)x["greska"]);
            }
            // v3.2.4 (F, odluka 26.11.): da li API nešto propušta – strane koje je odbacio kao ne-tovarni list (bez ručne provere)
            var odb = mailovi.Where(x => x["api_odbacene"] is JArray a && a.Count > 0).ToList();
            sb.AppendLine("STRANE KOJE JE API ODBACIO KAO NE-TOVARNI LIST: " + odb.Sum(x => ((JArray)x["api_odbacene"]).Count));
            foreach (var x in odb) foreach (var s in (JArray)x["api_odbacene"]) sb.AppendLine("  – UID " + (long)x["uid"] + " „" + (string)x["naslov"] + "“: " + (string)s);
            // v3.2.5 (A7): sumnjivi mailovi (phishing) – naslov i pošiljalac, da korisnik obavesti IT
            var sumnjivi = mailovi.Where(x => x["sumnjiv"] != null).ToList();
            sb.AppendLine("SUMNJIVI MAILOVI (PHISHING): " + sumnjivi.Count + (sumnjivi.Count > 0 ? " – ne otvarati linkove, obavestiti IT" : ""));
            foreach (var x in sumnjivi) sb.AppendLine("  – UID " + (long)x["uid"] + " „" + (string)x["naslov"] + "“ od " + (string)x["od"] + ": " + (string)x["sumnjiv"]);
            // v3.3.0 (L4): dnevna samoprovera – poslovi sa jednom grupom i kandidatom za par, CIT 7 koji čeka list, invarijante koje su zaustavile upis
            int Zbir(string k) => mailovi.Where(x => x["upis"] != null).Sum(x => (int?)x["upis"][k] ?? 0);
            var nocna = redovi.Where(x => (string)x["tip"] == "parovi").ToList();
            // v3.3.6 (K7): brojevi iz istog izvora kao log – upis mailova i noćna provera odvojeno (poslednja noćna provera = red „Noćna provera parova“ u logu)
            var poslednjaNocna = nocna.LastOrDefault();
            sb.AppendLine("SAMOPROVERA: predloga para – pri upisu " + Zbir("predlozi_para")
                + (poslednjaNocna != null ? ", noćna provera " + ((int?)poslednjaNocna["predlozi"] ?? 0) + " (" + (string)poslednjaNocna["vreme"] + ")" : "")
                + "; spojenih parova – pri upisu " + Zbir("spojeno_parova") + (nocna.Count > 0 ? ", noćna provera " + nocna.Sum(x => (int?)x["spojeno"] ?? 0) : "")
                + ", CIT 7 čeka list " + Zbir("cit7_ceka") + " (primenjeno čekajućih " + Zbir("cit7_primenjen") + ")"
                + ", invarijanti zaustavilo upis " + Zbir("invarijante") + (nocna.Count > 0 ? "; noćna provera parova: " + nocna.Count + "×" : ""));
            // v3.3.13 (D4 / Z4): UID, posao, grupa i polja svakog zaustavljenog upisa
            foreach (var x in mailovi.Where(x => x["upis"]?["zaustavljeno"] is JArray za && za.Count > 0))
                foreach (var z in (JArray)x["upis"]["zaustavljeno"]) sb.AppendLine("  – invarijanta: UID " + (long)x["uid"] + " – " + (string)z);
            // v3.3.7 (A4, A7): spajanja i predlozi poslednje noćne provere (isti tekst kao red loga „Noćna provera parova“)
            if (poslednjaNocna?["detalji"] is JArray det && det.Count > 0)
            {
                sb.AppendLine("NOĆNA PROVERA PAROVA (" + (string)poslednjaNocna["vreme"] + "): spojeno " + ((int?)poslednjaNocna["spojeno"] ?? 0) + ", predloga " + ((int?)poslednjaNocna["predlozi"] ?? 0));
                // v3.3.14 (D3, N4 – R-L467): spajanja, predlozi i „nije spojen“ odvojeno; isti nepromenjen red iz ranijih noćnih provera samo „ponovo (N dana)“
                var raniji = RanijiRedoviNocne(stanje, dan, 30);
                foreach (var (naslovBloka, redoviBloka) in PodeliNocnu(det.Select(x => (string)x)))
                {
                    if (redoviBloka.Count == 0) continue;
                    sb.AppendLine("  " + naslovBloka + " (" + redoviBloka.Count + "):");
                    foreach (var d in redoviBloka)
                        sb.AppendLine("  – " + (raniji.TryGetValue(KljucRedaNocne(d), out var prvi) && (dan.Date - prvi.Date).TotalDays >= 1
                            ? "ponovo (" + (dan.Date - prvi.Date).TotalDays.ToString("0", CultureInfo.InvariantCulture) + " dana, prvi put " + prvi.ToString("dd.MM.", CultureInfo.InvariantCulture) + "): " + d : d));
                }
            }
            if (spiskoviBezPosla != null)
            {
                sb.AppendLine("SPISKOVI KOLA BEZ POSLA 7 DANA: " + spiskoviBezPosla.Count + (spiskoviBezPosla.Count > 0 ? " – upozorenje ide jednom, posao dodeliti na formi („Dodeli posao“)" : ""));
                foreach (var x in spiskoviBezPosla) sb.AppendLine("  – " + x);
            }
            // v3.8.4 (B8): RID vozovi bez potpunog bezbednosnog lista (poslednja 3 dana)
            var sds = Pravila.SdsProvera.Sazetak(Pravila.SdsStanje.Ucitaj(stanje), dan.Date.AddDays(1));
            sb.AppendLine("RID VOZOVI BEZ POTPUNOG SDS-a (3 dana): " + sds.Count);
            foreach (var x in sds) sb.AppendLine("  – " + x);
            // v3.3.6 (M): poslovi ažurirani posle prebacivanja u najavu (uskladiti najavu ručno)
            var posleNajave = mailovi.Where(x => x["upis"]?["posle_najave"] is JArray).SelectMany(x => ((JArray)x["upis"]["posle_najave"]).Select(v => (int)v)).Distinct().OrderBy(x => x).ToList();
            sb.AppendLine("AŽURIRANO POSLE NAJAVE: " + posleNajave.Count + (posleNajave.Count > 0 ? " – poslovi " + string.Join(", ", posleNajave) + " (uskladiti najavu ručno)" : ""));
            // v3.2.4 (E): prekidi veze sa sandučetom (lokalno vreme)
            var prekidi = redovi.Where(x => (string)x["tip"] == "prekid").ToList();
            if (prekidi.Count == 0) sb.AppendLine("PREKIDI VEZE SA SANDUČETOM: –");
            else
            {
                sb.AppendLine("PREKIDI VEZE SA SANDUČETOM:");
                foreach (var x in prekidi)
                {
                    DateTime.TryParse((string)x["od"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var od);
                    DateTime.TryParse((string)x["do"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var kr);
                    sb.AppendLine("  " + od.ToString("HH:mm", CultureInfo.InvariantCulture) + " – " + kr.ToString("HH:mm", CultureInfo.InvariantCulture) + " (" + PrekidVeze.Trajanje(kr - od) + ", " + (int?)x["prolaza"] + " neuspelih prolaza"
                                  + ((bool?)x["upozorenje"] == true ? ", upozorenje poslato" : "") + "; posle prekida obrađeno " + (int?)x["obradjeno_posle"] + " mailova)");
                }
            }
            sb.AppendLine();
            // v3.1 (tačka 5): strane poslate na API i procena troška
            var (apiStrana, apiUlaz, apiIzlaz) = Citanje.CitanjeApi.Brojac(stanje, dan);
            sb.AppendLine("ČITANJE PREKO API-JA: strana " + apiStrana + (LimitApiStrana > 0 ? " od dnevnog limita " + LimitApiStrana + " (" + (100 * apiStrana / LimitApiStrana) + " %)" + (apiStrana * 10 >= LimitApiStrana * 8 ? " – UPOZORENJE: 80 % limita" : "") : "") + ", tokena ulaz " + apiUlaz + " / izlaz " + apiIzlaz
                + ", procena troška " + (apiUlaz / 1e6 * CenaApiUlaz + apiIzlaz / 1e6 * CenaApiIzlaz).ToString("0.00", CultureInfo.InvariantCulture) + " USD.");
            sb.AppendLine();
            // registar R-L226: sve verzije programa koje su tog dana obrađivale mailove (redom prve pojave)
            var verzije = poruke.Select(x => (string)x["program"] ?? "").Where(x => x.Length > 0).Distinct().ToList();
            var tekVerzija = verzije.Count > 1 || (verzije.Count == 1 && verzije[0] != verzija) ? "; tog dana radile verzije: " + string.Join(", ", verzije) : "";
            sb.AppendLine("Server " + server + ", program " + verzija + tekVerzija + ". Detalji: log agenta i stanje\\dnevnik\\" + Path.GetFileName(Fajl(stanje, dan)) + ".");
            return sb.ToString();
        }

        /// <summary>v3.1: cene API-ja po milionu tokena (postavlja agent iz config-a) – za procenu troška.</summary>
        internal static double CenaApiUlaz = 2.0, CenaApiIzlaz = 10.0;
        /// <summary>v3.3.4 (E5): dnevni limit API strana (postavlja agent iz config-a) – u sažetku i upozorenje na 80 %.</summary>
        internal static int LimitApiStrana = 300;

        private static string OznakaFajl(string stanje) => Path.Combine(Dir(stanje), Oznaka);

        /// <summary>
        /// Dani za koje treba poslati sažetak: od dana posle poslednjeg poslatog do juče (najviše 7), samo posle sata <paramref name="sat"/>.
        /// Prvi put (nema oznake) se ništa ne šalje – oznaka se postavlja na juče, pa prvi sažetak obuhvata dan uključivanja.
        /// </summary>
        public static List<DateTime> ZaSlanje(string stanje, DateTime sada, int sat)
        {
            var l = new List<DateTime>();
            if (sat < 0 || string.IsNullOrEmpty(stanje)) return l;
            var f = OznakaFajl(stanje);
            if (!File.Exists(f)) { OznaciPoslato(stanje, sada.Date.AddDays(-1)); return l; }
            if (sada.Hour < sat) return l;
            if (!DateTime.TryParseExact(File.ReadAllText(f).Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var posl)) posl = sada.Date.AddDays(-2);
            var od = posl.AddDays(1);
            if (od < sada.Date.AddDays(-7)) od = sada.Date.AddDays(-7);
            for (var d = od; d < sada.Date; d = d.AddDays(1)) l.Add(d);
            return l;
        }

        public static void OznaciPoslato(string stanje, DateTime dan)
        {
            Directory.CreateDirectory(Dir(stanje));
            File.WriteAllText(OznakaFajl(stanje), dan.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), new UTF8Encoding(false));
        }
    }
}
