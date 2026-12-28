using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Saobracaj.Agent.CimProvera
{
    /// <summary>Jedan broj pokazatelja: vrednost od početka i za juče (null = nema / ne računa se).</summary>
    internal sealed class MerenjeVrednost
    {
        [JsonProperty("naziv")] public string Naziv;
        [JsonProperty("od_pocetka")] public double? OdPocetka;
        [JsonProperty("juce")] public double? Juce;
        /// <summary>v3.8.1 (C2.4): isti broj samo za poslove (događaje, mailove) od <see cref="Merenje.NoviOd"/>.</summary>
        [JsonProperty("novi")] public double? Novi;
        /// <summary>„broj“, „%“, „s“.</summary>
        [JsonProperty("jedinica")] public string Jedinica = "broj";
    }

    /// <summary>Pokazatelj M1–M11: glavni brojevi, opciona tabela detalja i primeri. Isti oblik svaki put (poređenje osnova → nova verzija).</summary>
    internal sealed class MerenjePokazatelj
    {
        [JsonProperty("oznaka")] public string Oznaka;
        [JsonProperty("naziv")] public string Naziv;
        [JsonProperty("izvor")] public string Izvor;
        [JsonProperty("nema_podataka")] public bool NemaPodataka;
        [JsonProperty("napomena")] public string Napomena = "";
        [JsonProperty("vrednosti")] public List<MerenjeVrednost> Vrednosti = new List<MerenjeVrednost>();
        [JsonProperty("kolone")] public List<string> Kolone = new List<string>();
        [JsonProperty("tabela")] public List<List<string>> Tabela = new List<List<string>>();
        [JsonProperty("primeri")] public List<string> Primeri = new List<string>();

        internal MerenjePokazatelj V(string naziv, double? od, double? juce, string jed = "broj")
        { Vrednosti.Add(new MerenjeVrednost { Naziv = naziv, OdPocetka = od, Juce = juce, Jedinica = jed }); return this; }
    }

    internal sealed class RezultatMerenja
    {
        [JsonProperty("sema")] public int Sema = 1;
        [JsonProperty("vreme")] public string Vreme;
        [JsonProperty("program")] public string Program;
        [JsonProperty("server")] public string Server;
        [JsonProperty("koren")] public string Koren;
        [JsonProperty("juce")] public string Juce;
        [JsonProperty("novi_od")] public string NoviOd = Merenje.NoviOd.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        [JsonProperty("pokazatelji")] public List<MerenjePokazatelj> Pokazatelji = new List<MerenjePokazatelj>();
        [JsonProperty("greske")] public List<string> Greske = new List<string>();
    }

    /// <summary>
    /// v3.4.0 (Faza 0, F0.1): merenje tačnosti agenta – M1–M11 iz baze (šema planiranje, SAMO SELECT), iz Analiza\&lt;datum&gt;\rezultati.jsonl
    /// i iz logova agenta. Probni redovi (Izvor Provera/Alat) se ne broje. Period: od početka i posebno „juče“.
    /// Računanje je odvojeno od čitanja (čiste metode nad podacima u memoriji) da bi se testiralo bez baze.
    /// </summary>
    internal static class Merenje
    {
        internal static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        /// <summary>v3.8.1 (C2.4, odluka korisnika 23.12.): „novi poslovi“ = od postavljanja 3.8.0+c5409b3; uslovi za Live i ciljevi M4, M5, M9 važe za njih.</summary>
        internal static readonly DateTime NoviOd = new DateTime(2026, 12, 23, 4, 14, 0);
        private const string Pripojen = "PRIPOJEN";
        private const double Prag = 0.8;           // ≥ 80 % istih kola (kao ParoviPoslova: isti / manji skup, najmanje 2 ista)
        private const int RazmakDuplikataDana = 45;
        private const double PragMase = 0.005;     // 0,5 %

        // ------------------------------------------------------------------------------------------------ podaci

        internal sealed class Posao
        {
            public int Id; public DateTime? Kreirano; public string Izmenio; public DateTime? Izmenjeno; public string Vrsta;
            public string Stanje1, Stanje2; public int? Stanica2; public int? PripojenPoslu;
            public int?[] BrojKola = new int?[3]; public decimal?[] Neto = new decimal?[3]; public decimal?[] Tara = new decimal?[3];
            public bool JePripojen => Stanje1 == Pripojen || Stanje2 == Pripojen || PripojenPoslu != null;
        }
        internal sealed class Stavka { public int JobId; public int Grupa; public string Kola; public decimal? Neto; public decimal? Tara; public DateTime? Datum; public int Teretnica; }
        internal sealed class Polje { public int JobId; public string Kolona; public bool Prazno; public bool Rucno; public string Izmenio;
            /// <summary>v3.6.0 (C2/C3): prazno po pravilu – agent je polje izričito ostavio prazno sa pouzdanošću 100 (npr. „odlazak – Stanica1 je iz grupe 1“, KP kao platilac).</summary>
            public bool PoPravilu;
            /// <summary>v3.6.0 (C3): prazno polje sa kandidatom (predlog platioca, partner ispod praga).</summary>
            public bool Kandidat; }
        internal sealed class Istorija { public int? JobId; public string Razlog; public string Napomena; public string Izvor; public DateTime? Vreme; public string Kolona; }
        internal sealed class Dogadjaj { public int? JobId; public string Tip; public DateTime? Kreirano; }

        internal sealed class Podaci
        {
            public List<Posao> Poslovi = new List<Posao>();
            public List<Stavka> Stavke = new List<Stavka>();
            public List<Polje> Polja = new List<Polje>();
            public List<Istorija> Istorija = new List<Istorija>();
            public List<Dogadjaj> Dogadjaji = new List<Dogadjaj>();
        }

        // ------------------------------------------------------------------------------------------------ čitanje iz baze (samo SELECT)

        private const string Probni = "ISNULL({0}.Izvor, 'Agent') NOT IN ('Provera', 'Alat')";
        internal static readonly string[] Upiti =
        {
            // v3.8.2 (APP1): posao koji je korisnik uneo na formi („Novi posao“, Kreirao = korisnik) nije nov posao agenta – ne meri se
            "SELECT j.ID, j.Kreirano, j.Izmenio, j.Izmenjeno, j.VrstaPosla, j.StanjeGrupe1, j.StanjeGrupe2, j.Stanica2ID, j.PripojenPoslu, j.BrojKola1, j.BrojKola2, j.Neto1, j.Neto2, j.Tara1, j.Tara2"
                + " FROM planiranje.tmpJobs j WHERE " + string.Format(Probni, "j") + " AND j.Kreirao = N'CimProvera'",
            "SELECT t.JobID, ISNULL(t.Grupa, 1), s.BrojKola, s.Neto, s.Tara, COALESCE(d.Primljeno, t.Kreirano), t.ID FROM planiranje.tmpTeretnicaStavke s"
                + " JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice LEFT JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID"
                + " WHERE t.JobID IS NOT NULL AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(s.Otkacena, 0) = 0 AND " + string.Format(Probni, "t"),
            "SELECT p.JobID, p.Kolona, CASE WHEN p.Vrednost IS NULL OR LTRIM(RTRIM(p.Vrednost)) = '' THEN 1 ELSE 0 END, ISNULL(p.RucnoIzmenjeno, 0), p.Izmenio,"
                // po pravilu: pouzdanost 100 / grupa; platilac – KP kao platilac (KP7-NIJE-PLATILAC), platilac druge deonice, r7 ne navodi platioca za KP deonicu
                + " CASE WHEN ISNULL(p.Pouzdanost, 0) >= 100 OR p.Rubrika = 'grupa' OR p.Kandidati LIKE N'%KP7-NIJE-PLATILAC%' OR p.Kandidati LIKE N'%platilac druge deonice%'"
                + " OR p.Kandidati LIKE N'%nije pronađen u r7%' OR p.Kandidati LIKE N'%naveden kao platilac%' OR p.Kandidati LIKE N'%nije naveden u r27%'"
                + " OR p.Kandidati LIKE N'%za naplatu, ne platilac%'"
                // v3.6.0 (C3): referenca – agent je izričito zapisao zašto nije upisana („… – nije upisano“: OCR šum, broj bez slova, r8 prazna i nigde oznake voza)
                + " OR (p.Kolona = 'Referenca' AND p.Kandidati LIKE N'% nije upisano%') THEN 1 ELSE 0 END,"
                + " CASE WHEN p.Kandidati LIKE N'%predlog platioca%' OR p.Kandidati LIKE N'%kandidat%' OR p.Kandidati LIKE N'%(0.%' OR p.Kandidati LIKE N'% [01].[0-9][0-9];%' OR p.Kandidati LIKE N'% [01].[0-9][0-9]' THEN 1 ELSE 0 END"
                + " FROM planiranje.tmpJobsPolje p WHERE p.JobID IS NOT NULL",
            "SELECT i.JobID, i.Razlog, LEFT(i.Napomena, 200), i.Izvor, i.Vreme, i.Kolona FROM planiranje.tmpJobsIstorija i"
                + " WHERE i.Razlog IN ('RUCNO', 'ISPRAVKA') OR i.Napomena LIKE N'%Ispravka%' OR i.Izvor LIKE 'Ispravka%'",
            "SELECT g.JobID, g.Tip, g.Kreirano FROM planiranje.tmpJobsDogadjaj g WHERE " + string.Format(Probni, "g"),
        };

        /// <summary>Zaštita: merenje sme samo da čita – upit sa naredbom izmene se ne izvršava.</summary>
        internal static bool SamoCitanje(string sql) =>
            sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
            && !Regex.IsMatch(sql, @"(?i)\b(INSERT|UPDATE|DELETE|MERGE|DROP|ALTER|CREATE|TRUNCATE|EXEC|EXECUTE|INTO|GRANT|DENY|REVOKE)\b");

        internal static Podaci Ucitaj(string konekcija)
        {
            var p = new Podaci();
            using (var c = new SqlConnection(konekcija))
            {
                c.Open();
                void Citaj(int i, Action<SqlDataReader> red)
                {
                    if (!SamoCitanje(Upiti[i])) throw new InvalidOperationException("Merenje: upit " + i + " nije samo čitanje.");
                    using (var cmd = new SqlCommand(Upiti[i], c) { CommandTimeout = 180 })
                    using (var r = cmd.ExecuteReader())
                        while (r.Read()) red(r);
                }
                int? I(SqlDataReader r, int k) => r.IsDBNull(k) ? (int?)null : Convert.ToInt32(r.GetValue(k), Ci);
                decimal? D(SqlDataReader r, int k) => r.IsDBNull(k) ? (decimal?)null : Convert.ToDecimal(r.GetValue(k), Ci);
                DateTime? T(SqlDataReader r, int k) => r.IsDBNull(k) ? (DateTime?)null : Convert.ToDateTime(r.GetValue(k), Ci);
                string S(SqlDataReader r, int k) => r.IsDBNull(k) ? null : Convert.ToString(r.GetValue(k), Ci);
                Citaj(0, r =>
                {
                    var j = new Posao { Id = r.GetInt32(0), Kreirano = T(r, 1), Izmenio = S(r, 2), Izmenjeno = T(r, 3), Vrsta = S(r, 4), Stanje1 = S(r, 5), Stanje2 = S(r, 6), Stanica2 = I(r, 7), PripojenPoslu = I(r, 8) };
                    j.BrojKola[1] = I(r, 9); j.BrojKola[2] = I(r, 10); j.Neto[1] = D(r, 11); j.Neto[2] = D(r, 12); j.Tara[1] = D(r, 13); j.Tara[2] = D(r, 14);
                    p.Poslovi.Add(j);
                });
                Citaj(1, r => p.Stavke.Add(new Stavka { JobId = r.GetInt32(0), Grupa = Convert.ToInt32(r.GetValue(1), Ci), Kola = NormalizujKola(S(r, 2)), Neto = D(r, 3), Tara = D(r, 4), Datum = T(r, 5), Teretnica = r.FieldCount > 6 && !r.IsDBNull(6) ? Convert.ToInt32(r.GetValue(6), Ci) : 0 }));
                Citaj(2, r => p.Polja.Add(new Polje { JobId = r.GetInt32(0), Kolona = S(r, 1) ?? "", Prazno = Convert.ToInt32(r.GetValue(2), Ci) == 1, Rucno = Convert.ToBoolean(r.GetValue(3), Ci), Izmenio = S(r, 4),
                    PoPravilu = r.FieldCount > 5 && Convert.ToInt32(r.GetValue(5), Ci) == 1, Kandidat = r.FieldCount > 6 && Convert.ToInt32(r.GetValue(6), Ci) == 1 }));
                Citaj(3, r => p.Istorija.Add(new Istorija { JobId = I(r, 0), Razlog = S(r, 1), Napomena = S(r, 2), Izvor = S(r, 3), Vreme = T(r, 4), Kolona = r.FieldCount > 5 ? S(r, 5) : null }));
                Citaj(4, r => p.Dogadjaji.Add(new Dogadjaj { JobId = I(r, 0), Tip = S(r, 1), Kreirano = T(r, 2) }));
            }
            return p;
        }

        internal static string NormalizujKola(string s) => new string((s ?? "").Where(char.IsDigit).ToArray());

        // ------------------------------------------------------------------------------------------------ računanje iz baze (M1–M6, M9)

        private static double Pct(double a, double b) => b <= 0 ? 0 : Math.Round(100.0 * a / b, 1);
        private static bool Dan(DateTime? t, DateTime juce) => t.HasValue && t.Value.Date == juce.Date;
        private static int Cvor(int? st) => st == 55 ? 56 : st ?? 0;   // Bor (55) i Bor teretna (56) su isti čvor

        /// <summary>Udeo istih kola kao u ParoviPoslova: isti / manji skup, najmanje 2 ista kola.</summary>
        internal static bool IstaKola(HashSet<string> a, HashSet<string> b, out int isti)
        {
            isti = 0;
            if (a == null || b == null || a.Count == 0 || b.Count == 0) return false;
            isti = a.Count(b.Contains);
            return isti >= 2 && isti / (double)Math.Min(a.Count, b.Count) >= Prag;
        }

        internal const string IspravkaPodataka = "podaci", IspravkaDokumenata = "dokumenti", IspravkaOstalo = "ostalo";
        private static readonly Regex DokumentIspravke = new Regex(@"(?i)dokument|prilog|tmpDokument|teretnic|spisak|vezan|veza\b|preslikan|CIT ?7|CIT ?23|folder", RegexOptions.Compiled);

        /// <summary>v3.5.0 (A3.3): vrsta SQL ispravke posla – polje posla menjano ispravkom = podaci; inače istorija o dokumentu / prilogu / teretnici = dokumenti; inače ostalo.</summary>
        internal static string VrstaIspravke(int jobId, IEnumerable<Polje> ispPolja, IEnumerable<Istorija> ispIst)
        {
            if (ispPolja.Any(x => x.JobId == jobId)) return IspravkaPodataka;
            var ist = ispIst.Where(x => x.JobId == jobId).ToList();
            if (ist.Count > 0 && ist.All(x => DokumentIspravke.IsMatch((x.Napomena ?? "") + " " + (x.Razlog ?? "")))) return IspravkaDokumenata;
            return IspravkaOstalo;
        }

        /// <summary>Pokazatelji iz baze; kolona „juče“ je dan <paramref name="juce"/>, ili sve od <paramref name="odTrenutka"/> kada je zadat (v3.8.1, „novi“).</summary>
        internal static List<MerenjePokazatelj> IzBaze(Podaci p, DateTime juce, DateTime? odTrenutka = null)
        {
            bool Dan(DateTime? t, DateTime j) => odTrenutka.HasValue ? t.HasValue && t.Value >= odTrenutka.Value : Merenje.Dan(t, j);
            var rez = new List<MerenjePokazatelj>();
            var poslovi = p.Poslovi.ToDictionary(x => x.Id);
            var novi = new HashSet<int>(p.Poslovi.Where(x => Dan(x.Kreirano, juce)).Select(x => x.Id));
            var aktivni = p.Poslovi.Where(x => !x.JePripojen).ToDictionary(x => x.Id);
            var stavke = p.Stavke.Where(s => poslovi.ContainsKey(s.JobId)).ToList();
            // kola po (posao, grupa) – samo aktivne stavke aktivnih teretnica
            var kola = stavke.Where(s => s.Kola.Length > 0).GroupBy(s => (s.JobId, s.Grupa)).ToDictionary(g => g.Key, g => new HashSet<string>(g.Select(s => s.Kola)));
            var datumGrupe = stavke.GroupBy(s => (s.JobId, s.Grupa)).ToDictionary(g => g.Key, g => g.Min(s => s.Datum));

            // M1 – polja
            var polja = p.Polja.Where(x => poslovi.ContainsKey(x.JobId) && !x.Kolona.StartsWith("TL:", StringComparison.Ordinal)).ToList();   // TL:<ključ> = identitet teretnice, nije polje
            var m1 = new MerenjePokazatelj { Oznaka = "M1", Naziv = "polja upisana / prazna / ručno izmenjena", Izvor = "tmpJobsPolje, tmpJobsIstorija RUCNO",
                Napomena = "polja posla (ključevi teretnice „TL:…“ se ne broje); „juče“ = polja poslova otvorenih juče; % ručno = ručno izmenjena / upisana polja" };
            var pJ = polja.Where(x => novi.Contains(x.JobId)).ToList();
            int Up(IEnumerable<Polje> l) => l.Count(x => !x.Prazno);
            m1.V("polja ukupno", polja.Count, pJ.Count).V("upisano", Up(polja), Up(pJ)).V("prazno", polja.Count(x => x.Prazno), pJ.Count(x => x.Prazno))
              .V("ručno izmenjeno", polja.Count(x => x.Rucno), pJ.Count(x => x.Rucno))
              .V("ručno izmenjeno (% upisanih)", Pct(polja.Count(x => x.Rucno), Up(polja)), Pct(pJ.Count(x => x.Rucno), Up(pJ)), "%");
            var rucnoIst = p.Istorija.Where(x => x.Razlog == "RUCNO" && (x.JobId == null || poslovi.ContainsKey(x.JobId.Value))).ToList();
            m1.V("ručne izmene u istoriji (RUCNO)", rucnoIst.Count, rucnoIst.Count(x => Dan(x.Vreme, juce)));
            // v3.6.0 (C2/C3, tabela D): prazno po pravilu (agent izričito, pouzdanost 100) i prazno bez razloga; % bez razloga = od polja koja nisu prazna po pravilu
            int BezRazloga(IEnumerable<Polje> l) => l.Count(x => x.Prazno && !x.PoPravilu);
            int Merodavno(IEnumerable<Polje> l) => l.Count(x => !(x.Prazno && x.PoPravilu));
            m1.V("prazno po pravilu", polja.Count(x => x.Prazno && x.PoPravilu), pJ.Count(x => x.Prazno && x.PoPravilu)).V("prazno bez razloga", BezRazloga(polja), BezRazloga(pJ));
            foreach (var k in new[] { "Stanica1ID", "Stanica3ID", "PlatilacID", "Referenca", "PreuzimaOdID", "PredajeOperateruID" })
            {
                var pk = polja.Where(x => x.Kolona == k).ToList(); var pkJ = pJ.Where(x => x.Kolona == k).ToList();
                m1.V(k + " prazno bez razloga (%)", Pct(BezRazloga(pk), Merodavno(pk)), pkJ.Count > 0 ? Pct(BezRazloga(pkJ), Merodavno(pkJ)) : (double?)null, "%");
            }
            var plBez = polja.Where(x => x.Kolona == "PlatilacID" && x.Prazno && !x.PoPravilu).ToList();
            m1.V("PlatilacID prazno (bez pravila) sa kandidatom (%)", plBez.Count > 0 ? Pct(plBez.Count(x => x.Kandidat), plBez.Count) : (double?)null, null, "%");
            m1.Kolone = new List<string> { "polje", "ukupno", "upisano", "prazno", "prazno po pravilu", "prazno bez razloga (%)", "ručno", "% ručno" };
            foreach (var g in polja.GroupBy(x => x.Kolona).OrderByDescending(g => g.Count(x => x.Rucno)).ThenByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
                m1.Tabela.Add(new List<string> { g.Key, g.Count().ToString(Ci), Up(g).ToString(Ci), g.Count(x => x.Prazno).ToString(Ci), g.Count(x => x.Prazno && x.PoPravilu).ToString(Ci),
                    Pct(BezRazloga(g), Merodavno(g)).ToString("0.0", Ci), g.Count(x => x.Rucno).ToString(Ci), Pct(g.Count(x => x.Rucno), Up(g)).ToString("0.0", Ci) });
            rez.Add(m1);

            // M2 – SQL ispravke
            string Ver(string s) { var m = Regex.Match(s ?? "", @"(?i)Ispravka\s+(\d+\.\d+\.\d+(?:\.\d+)?)"); return m.Success ? m.Groups[1].Value : "(bez verzije)"; }
            bool JeIspr(string s) => (s ?? "").IndexOf("Ispravka", StringComparison.OrdinalIgnoreCase) >= 0;
            var isp = p.Poslovi.Where(x => JeIspr(x.Izmenio)).ToList();
            var ispIst = p.Istorija.Where(x => (JeIspr(x.Izvor) || JeIspr(x.Napomena)) && (x.JobId == null || poslovi.ContainsKey(x.JobId.Value))).ToList();
            var ispPolja = polja.Where(x => JeIspr(x.Izmenio)).ToList();
            var m2 = new MerenjePokazatelj { Oznaka = "M2", Naziv = "poslovi čija je poslednja izmena SQL ispravka; ispravke po verziji", Izvor = "tmpJobs.Izmenio, tmpJobsIstorija, tmpJobsPolje.Izmenio",
                Napomena = "„juče“ = poslednja izmena juče" };
            m2.V("poslova ukupno", p.Poslovi.Count, novi.Count).V("poslednja izmena = SQL ispravka", isp.Count, isp.Count(x => Dan(x.Izmenjeno, juce)))
              .V("poslednja izmena = SQL ispravka (%)", Pct(isp.Count, p.Poslovi.Count), null, "%")
              .V("redova istorije sa ispravkom", ispIst.Count, ispIst.Count(x => Dan(x.Vreme, juce))).V("polja koja je menjala ispravka", ispPolja.Count, null);
            // v3.5.0 (A3.3): poslovi sa poslednjom izmenom = SQL ispravka po vrsti – ispravka podataka posla / vezivanje dokumenata / ostalo
            var vrste = isp.ToDictionary(x => x.Id, x => VrstaIspravke(x.Id, ispPolja, ispIst));
            int Vr(string v, bool samoJuce = false) => isp.Count(x => vrste[x.Id] == v && (!samoJuce || Dan(x.Izmenjeno, juce)));
            m2.V("… ispravka podataka posla", Vr(IspravkaPodataka), Vr(IspravkaPodataka, true))
              .V("… vezivanje dokumenata", Vr(IspravkaDokumenata), Vr(IspravkaDokumenata, true))
              .V("… ostalo (stanje, spajanje, bez polja)", Vr(IspravkaOstalo), Vr(IspravkaOstalo, true))
              .V("ispravka podataka posla (% poslova)", Pct(Vr(IspravkaPodataka), p.Poslovi.Count), null, "%");
            m2.Napomena += "; vrsta (A3.3): podaci = ispravka je menjala polje posla (tmpJobsPolje.Izmenio), dokumenti = istorija ispravke govori o dokumentu/prilogu/teretnici bez promene polja, ostalo = ostalo";
            m2.Kolone = new List<string> { "verzija ispravke", "poslova (poslednja izmena)", "podaci", "dokumenti", "ostalo", "redova istorije", "polja" };
            foreach (var v in isp.Select(x => Ver(x.Izmenio)).Concat(ispIst.Select(x => Ver(x.Izvor + " " + x.Napomena))).Concat(ispPolja.Select(x => Ver(x.Izmenio))).Distinct().OrderBy(x => x, StringComparer.Ordinal))
            {
                var pv = isp.Where(x => Ver(x.Izmenio) == v).ToList();
                m2.Tabela.Add(new List<string> { v, pv.Count.ToString(Ci), pv.Count(x => vrste[x.Id] == IspravkaPodataka).ToString(Ci), pv.Count(x => vrste[x.Id] == IspravkaDokumenata).ToString(Ci),
                    pv.Count(x => vrste[x.Id] == IspravkaOstalo).ToString(Ci), ispIst.Count(x => Ver(x.Izvor + " " + x.Napomena) == v).ToString(Ci), ispPolja.Count(x => Ver(x.Izmenio) == v).ToString(Ci) });
            }
            rez.Add(m2);

            // M3 – NEPOTPUN i kandidati za drugi pravac
            var nep = aktivni.Values.Where(x => x.Vrsta == "NEPOTPUN").ToList();
            var saKand = new List<(int a, int b, int isti)>();
            foreach (var a in nep)
                for (int g = 1; g <= 2; g++)
                {
                    if (!kola.TryGetValue((a.Id, g), out var ka)) continue;
                    foreach (var b in aktivni.Values)
                    {
                        if (b.Id == a.Id || Cvor(b.Stanica2) == 0 || Cvor(b.Stanica2) != Cvor(a.Stanica2)) continue;
                        if (kola.TryGetValue((b.Id, 3 - g), out var kb) && IstaKola(ka, kb, out var isti)) saKand.Add((a.Id, b.Id, isti));
                    }
                }
            var nepK = saKand.Select(x => x.a).Distinct().ToList();
            var m3 = new MerenjePokazatelj { Oznaka = "M3", Naziv = "poslovi NEPOTPUN; od toga sa kandidatom za drugi pravac (≥ 80 % istih kola, ista Stanica2)", Izvor = "tmpJobs, teretnice",
                Napomena = "aktivni poslovi (nije PRIPOJEN); kandidat = drugi posao iste Stanica2 sa suprotnom grupom i ≥ 80 % istih aktivnih kola (redosled u vremenu i evidencija se ne proveravaju – to je posao noćne provere); „juče“ = otvoreni juče" };
            m3.V("NEPOTPUN", nep.Count, nep.Count(x => novi.Contains(x.Id))).V("od toga sa kandidatom", nepK.Count, nepK.Count(novi.Contains))
              .V("sa kandidatom (% NEPOTPUN)", Pct(nepK.Count, nep.Count), Pct(nepK.Count(novi.Contains), nep.Count(x => novi.Contains(x.Id))), "%");
            m3.Primeri.AddRange(saKand.OrderBy(x => x.a).Take(15).Select(x => "posao " + x.a + " ↔ " + x.b + " (" + x.isti + " istih kola)"));
            rez.Add(m3);

            // M4 – broj kola i mase grupe prema stavkama
            var m4 = new MerenjePokazatelj { Oznaka = "M4", Naziv = "broj aktivnih stavki ≠ BrojKola grupe; zbir mase ≠ zbir stavki (> 0,5 %)", Izvor = "tmpJobs, teretnice",
                Napomena = "aktivni poslovi (nije PRIPOJEN), grupe sa bar jednom aktivnom stavkom; masa = neto i tara grupe (t) prema zbiru stavki (t); „juče“ = poslovi otvoreni juče" };
            var grupe = stavke.Where(s => aktivni.ContainsKey(s.JobId)).GroupBy(s => (s.JobId, s.Grupa)).Where(g => g.Key.Grupa >= 1 && g.Key.Grupa <= 2).ToList();
            var losBroj = new List<string>(); var losaMasa = new List<string>();
            var losBrojJ = new HashSet<int>(); var losaMasaJ = new HashSet<int>();
            // v3.6.0 (C1): stavke bez masa (sve 0 / prazno – KOL-65, spisak bez masa) se ne porede; podela neto/tara po tovarnim jedinicama (Q1 3.3.6:
            // neto = masa robe, tara = bruto − masa robe) kada je bruto isti – posebno, nije kršenje invarijante
            var bezMase = new List<string>(); var podelaTj = new List<string>();
            bool Razlika(decimal? posao, decimal? zbir) =>
                posao.HasValue && zbir.HasValue && Math.Max(Math.Abs(posao.Value), Math.Abs(zbir.Value)) > 0 && Math.Abs(posao.Value - zbir.Value) / Math.Max(Math.Abs(posao.Value), Math.Abs(zbir.Value)) > (decimal)PragMase;
            foreach (var g in grupe.OrderBy(g => g.Key.JobId))
            {
                var j = poslovi[g.Key.JobId]; var n = g.Count();
                var bk = j.BrojKola[g.Key.Grupa];
                if (bk != n) { losBroj.Add("posao " + j.Id + " gr. " + g.Key.Grupa + ": stavki " + n + ", BrojKola " + (bk?.ToString(Ci) ?? "prazno")); losBrojJ.Add(j.Id); }
                decimal? zN = g.Any(s => (s.Neto ?? 0) != 0) ? g.Sum(s => s.Neto ?? 0) : (decimal?)null, zT = g.Any(s => (s.Tara ?? 0) != 0) ? g.Sum(s => s.Tara ?? 0) : (decimal?)null;
                var imaMasu = (j.Neto[g.Key.Grupa] ?? 0) != 0 || (j.Tara[g.Key.Grupa] ?? 0) != 0;
                if (zN == null && zT == null) { if (imaMasu) bezMase.Add("posao " + j.Id + " gr. " + g.Key.Grupa); continue; }
                var rn = Razlika(j.Neto[g.Key.Grupa], zN); var rt = Razlika(j.Tara[g.Key.Grupa], zT);
                if ((rn || rt) && zN.HasValue && zT.HasValue && j.Neto[g.Key.Grupa].HasValue && j.Tara[g.Key.Grupa].HasValue
                    && !Razlika(j.Neto[g.Key.Grupa] + j.Tara[g.Key.Grupa], zN + zT))
                {
                    // v3.8.4 (K1, odluka 28.12.): neto posla = roba + tara jedinice, isto kao na stavkama – različita podela neto / tara je od sada odstupanje
                    losaMasaJ.Add(j.Id); losaMasa.Add("posao " + j.Id + " gr. " + g.Key.Grupa + ": neto " + F(j.Neto[g.Key.Grupa]) + " / stavke " + F(zN) + " (bruto isti)");
                    podelaTj.Add("posao " + j.Id + " gr. " + g.Key.Grupa + ": bruto " + F(j.Neto[g.Key.Grupa] + j.Tara[g.Key.Grupa]) + " = stavke " + F(zN + zT) + ", neto " + F(j.Neto[g.Key.Grupa]) + " / stavke " + F(zN)); continue;
                }
                if (rn || rt)
                {
                    losaMasa.Add("posao " + j.Id + " gr. " + g.Key.Grupa + ":" + (rn ? " neto " + F(j.Neto[g.Key.Grupa]) + " / stavke " + F(zN) : "") + (rn && rt ? ";" : "") + (rt ? " tara " + F(j.Tara[g.Key.Grupa]) + " / stavke " + F(zT) : ""));
                    losaMasaJ.Add(j.Id);
                }
            }
            var grupeJ = grupe.Count(g => novi.Contains(g.Key.JobId));
            m4.V("grupa sa stavkama", grupe.Count, grupeJ).V("broj stavki ≠ BrojKola", losBroj.Count, losBroj.Count(x => novi.Contains(BrojIz(x))))
              .V("masa ≠ zbir stavki (> 0,5 %)", losaMasa.Count, losaMasa.Count(x => novi.Contains(BrojIz(x))))
              .V("grupa sa razlikom (%)", Pct(losBroj.Concat(losaMasa).Select(x => x.Substring(0, x.IndexOf(':'))).Distinct().Count(), grupe.Count), null, "%")
              .V("stavke bez masa (grupa ima masu – ne porede se)", bezMase.Count, bezMase.Count(x => novi.Contains(BrojIz(x + ":"))))
              .V("od toga različita podela neto/tara, bruto isti (staro pravilo Q1)", podelaTj.Count, podelaTj.Count(x => novi.Contains(BrojIz(x))));
            m4.Primeri.AddRange(losBroj.Take(10)); m4.Primeri.AddRange(losaMasa.Take(40)); m4.Primeri.AddRange(podelaTj.Take(10)); m4.Primeri.AddRange(bezMase.Take(20).Select(x => x + ": stavke bez masa"));
            rez.Add(m4);

            // M5 – ista kola aktivna u dva aktivna posla
            var kolaPoslova = stavke.Where(s => s.Kola.Length > 0 && aktivni.ContainsKey(s.JobId)).GroupBy(s => s.Kola)
                .Select(g => (kola: g.Key, poslovi: g.Select(s => s.JobId).Distinct().OrderBy(x => x).ToList())).Where(x => x.poslovi.Count > 1).ToList();
            var parovi5 = kolaPoslova.SelectMany(x => Parovi(x.poslovi)).Distinct().ToList();
            var m5 = new MerenjePokazatelj { Oznaka = "M5", Naziv = "ista kola aktivna u dva posla", Izvor = "teretnice",
                Napomena = "aktivni poslovi (nije PRIPOJEN), aktivne stavke; uključuje i kola u dva različita obrta (dva posla mogu biti ispravna) – pokazatelj trenda; „juče“ = bar jedan posao para otvoren juče" };
            m5.V("kola u 2+ aktivna posla", kolaPoslova.Count, kolaPoslova.Count(x => x.poslovi.Any(novi.Contains)))
              .V("parova poslova sa istim kolima", parovi5.Count, parovi5.Count(x => novi.Contains(x.a) || novi.Contains(x.b)));
            // v3.6.0 (C1, D „M5 istog obrta“; N40): par teretnica dva posla, ista grupa, ista kola, a između njihovih datuma nema teretnice suprotnog smera
            // sa tim kolima (kola nisu izašla/ušla – #11, O7) = ista kola aktivna u dva posla istog obrta (greška). „Juče“ = par u kome je bar jedna teretnica od juče.
            var obrtSvi = ParoviIstogObrta(stavke.Where(s => aktivni.ContainsKey(s.JobId)).ToList(), 1);
            // parovi koje je korisnik razdvojio (OdbijeniParovi – 2450/2451, F19 3.3.11) nisu greška; navode se posebno
            var obrt = obrtSvi.Where(x => !Pravila.PragoviSigurnosti.OdbijenPar(x.a, x.b)).ToList();
            var odbijeni5 = obrtSvi.Where(x => Pravila.PragoviSigurnosti.OdbijenPar(x.a, x.b)).Select(x => (x.a, x.b)).Distinct().ToList();
            var obrtKola = obrt.SelectMany(x => x.kola).Distinct().ToList();
            var obrtJ = obrt.Where(x => Dan(x.datumA, juce) || Dan(x.datumB, juce) || novi.Contains(x.a) || novi.Contains(x.b)).ToList();
            m5.V("kola u 2 posla istog obrta", obrtKola.Count, obrtJ.SelectMany(x => x.kola).Distinct().Count())
              .V("parova poslova istog obrta", obrt.Select(x => (x.a, x.b)).Distinct().Count(), obrtJ.Select(x => (x.a, x.b)).Distinct().Count())
              .V("parova istog obrta koje je korisnik razdvojio (OdbijeniParovi)", odbijeni5.Count, null);
            m5.Primeri.AddRange(odbijeni5.Select(x => "razdvojio korisnik (OdbijeniParovi): poslovi " + x.a + " i " + x.b));
            // v3.7.0 (A4): parovi poslova sa istim kolima kod kojih postoji dokaz međuobrta (nisu par istog obrta) – posebno, nisu greška
            var obrtParovi = obrtSvi.Select(x => (Math.Min(x.a, x.b), Math.Max(x.a, x.b))).Distinct().ToList();
            var dokaz5 = parovi5.Where(x => !obrtParovi.Contains((Math.Min(x.a, x.b), Math.Max(x.a, x.b)))).ToList();
            m5.V("parova sa dokazom međuobrta (posebno, nisu greška)", dokaz5.Count, dokaz5.Count(x => novi.Contains(x.a) || novi.Contains(x.b)));
            m5.Napomena += "; istog obrta (v3.6.0): ista grupa, između datuma dve teretnice nema teretnice suprotnog smera sa tim kolima – cilj 0";
            m5.Primeri.AddRange(obrt.Select(x => (x.a, x.b, x.g, n: x.kola.Count)).Distinct().Take(10).Select(x => "istog obrta: poslovi " + x.a + " i " + x.b + " (grupa " + x.g + ", " + x.n + " kola)"));
            m5.Primeri.AddRange(kolaPoslova.OrderByDescending(x => x.poslovi.Count).ThenBy(x => x.kola, StringComparer.Ordinal).Take(10).Select(x => "kola " + x.kola + ": poslovi " + string.Join(", ", x.poslovi)));
            rez.Add(m5);

            // M6 – događaji
            var dog = p.Dogadjaji; var dJ = dog.Where(x => Dan(x.Kreirano, juce)).ToList();
            var m6 = new MerenjePokazatelj { Oznaka = "M6", Naziv = "događaji: ukupno, vezani, nevezani", Izvor = "tmpJobsDogadjaj",
                Napomena = "nevezani po broju kandidata (jedan / nijedan) se ne računaju – merenje ne ponavlja logiku vezivanja; „juče“ = upisani juče" };
            m6.V("događaja ukupno", dog.Count, dJ.Count).V("vezani za posao", dog.Count(x => x.JobId != null), dJ.Count(x => x.JobId != null))
              .V("nevezani", dog.Count(x => x.JobId == null), dJ.Count(x => x.JobId == null))
              .V("vezani (%)", Pct(dog.Count(x => x.JobId != null), dog.Count), Pct(dJ.Count(x => x.JobId != null), dJ.Count), "%");
            m6.Kolone = new List<string> { "tip", "ukupno", "vezani", "nevezani", "% vezanih" };
            foreach (var g in dog.GroupBy(x => x.Tip ?? "").OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
                m6.Tabela.Add(new List<string> { g.Key, g.Count().ToString(Ci), g.Count(x => x.JobId != null).ToString(Ci), g.Count(x => x.JobId == null).ToString(Ci), Pct(g.Count(x => x.JobId != null), g.Count()).ToString("0.0", Ci) });
            rez.Add(m6);

            // M9 – duplikati: dva aktivna posla, ista grupa, ≥ 80 % istih aktivnih kola, razmak ≤ 45 dana
            var dupl = new List<(int a, int b, int g, int isti, int dana)>();
            foreach (var g in new[] { 1, 2 })
            {
                var lista = kola.Where(k => k.Key.Grupa == g && aktivni.ContainsKey(k.Key.JobId)).OrderBy(k => k.Key.JobId).ToList();
                for (int i = 0; i < lista.Count; i++)
                    for (int k = i + 1; k < lista.Count; k++)
                    {
                        if (!IstaKola(lista[i].Value, lista[k].Value, out var isti)) continue;
                        var da = datumGrupe[lista[i].Key]; var db = datumGrupe[lista[k].Key];
                        var dana = da.HasValue && db.HasValue ? (int)Math.Abs((da.Value - db.Value).TotalDays) : 0;
                        if (dana <= RazmakDuplikataDana) dupl.Add((lista[i].Key.JobId, lista[k].Key.JobId, g, isti, dana));
                    }
            }
            var m9 = new MerenjePokazatelj { Oznaka = "M9", Naziv = "duplikati poslova (ista grupa, ≥ 80 % istih kola, razmak ≤ 45 dana)", Izvor = "tmpJobs, teretnice",
                Napomena = "aktivni poslovi (nije PRIPOJEN); datum grupe = najraniji prijem dokumenta aktivne teretnice; „juče“ = bar jedan posao para otvoren juče" };
            var poslDupl = dupl.SelectMany(x => new[] { x.a, x.b }).Distinct().ToList();
            m9.V("parova duplikata", dupl.Count, dupl.Count(x => novi.Contains(x.a) || novi.Contains(x.b))).V("poslova u duplikatima", poslDupl.Count, poslDupl.Count(novi.Contains))
              .V("poslova u duplikatima (% aktivnih)", Pct(poslDupl.Count, aktivni.Count), null, "%");
            m9.Primeri.AddRange(dupl.Take(15).Select(x => "poslovi " + x.a + " i " + x.b + " (grupa " + x.g + ", " + x.isti + " istih kola, razmak " + x.dana + " dana)"));
            // v3.6.0 (A13): duplikat istog obrta – par iz M9 (≥ 80 % istih kola) bez teretnice suprotnog smera tih kola između (šatl sa novim obrtom nije duplikat)
            var obrt80 = ParoviIstogObrta(stavke.Where(s => aktivni.ContainsKey(s.JobId)).ToList(), 2, Prag).Select(x => (x.a, x.b)).Distinct().ToList();
            var dupObrt = dupl.Where(x => obrt80.Contains((x.a, x.b)) || obrt80.Contains((x.b, x.a))).ToList();
            m9.V("parova duplikata istog obrta", dupObrt.Count, dupObrt.Count(x => novi.Contains(x.a) || novi.Contains(x.b)))
              .V("od toga razdvojio korisnik (OdbijeniParovi)", dupl.Count(x => Pravila.PragoviSigurnosti.OdbijenPar(x.a, x.b)), null);
            // v3.7.0 (A4): parovi sa dokazom međuobrta (teretnica suprotnog smera istih kola između) i parovi koje je korisnik razdvojio vode se posebno;
            // cilj („bez dokaza međuobrta“) se računa bez njih
            var saDokazom = dupl.Where(x => !dupObrt.Contains(x)).ToList();
            var cilj9 = dupObrt.Where(x => !Pravila.PragoviSigurnosti.OdbijenPar(x.a, x.b)).ToList();
            m9.V("parova sa dokazom međuobrta (posebno, nisu greška)", saDokazom.Count, saDokazom.Count(x => novi.Contains(x.a) || novi.Contains(x.b)))
              .V("parova duplikata bez dokaza međuobrta (cilj)", cilj9.Count, cilj9.Count(x => novi.Contains(x.a) || novi.Contains(x.b)));
            m9.Napomena += "; istog obrta (v3.6.0): između dve grupe nema teretnice suprotnog smera sa istim kolima; cilj (v3.7.0 A4) bez parova sa dokazom međuobrta i bez OdbijeniParovi";
            m9.Primeri.AddRange(dupl.Where(x => !dupObrt.Contains(x)).Take(15).Select(x => "različit obrt (nije duplikat istog obrta): " + x.a + " i " + x.b));
            rez.Add(m9);
            rez.Add(BezIspravke(p, juce, odTrenutka));
            return rez;
        }

        /// <summary>v3.8.4 (C10, N120): polja koja po pravilu popunjava korisnik (platilac, napomena korisnika, RID / OM broj) – ručni unos u njih nije ispravka agenta.</summary>
        private static readonly Regex PoljeKorisnika = new Regex(@"(?i)^(PlatilacID|NapomenaKorisnika\d?|OMBroj\d?|RIDBroj\d?)$", RegexOptions.Compiled);
        internal const int DanaTacnosti = 7;

        /// <summary>
        /// v3.8.4 (C10, N120): „ručno izmenjena polja“ ne pokazuje tačnost jer greške ispravlja SQL. M12 = % poslova koje je agent otvorio, a da u prvih 7 dana nisu
        /// ispravljani ni ručno ni SQL-om. Računaju se samo poslovi stari najmanje 7 dana; mlađi se navode posebno (do sada).
        /// </summary>
        internal static MerenjePokazatelj BezIspravke(Podaci p, DateTime juce, DateTime? odTrenutka = null)
        {
            var sada = juce.Date.AddDays(1);
            var isp = p.Istorija.Where(i => i.JobId.HasValue && i.Vreme.HasValue && !(i.Razlog == "RUCNO" && PoljeKorisnika.IsMatch(i.Kolona ?? ""))).GroupBy(i => i.JobId.Value).ToDictionary(g => g.Key, g => g.ToList());
            bool Ispravljan(Posao j, Func<Istorija, bool> koja) => isp.TryGetValue(j.Id, out var l) && l.Any(i => koja(i) && i.Vreme >= j.Kreirano && i.Vreme < j.Kreirano.Value.AddDays(DanaTacnosti));
            var svi = p.Poslovi.Where(j => j.Kreirano.HasValue && j.Kreirano < sada).ToList();
            var zreli = svi.Where(j => j.Kreirano.Value.AddDays(DanaTacnosti) <= sada).ToList(); var mladi = svi.Except(zreli).ToList();
            bool Kol(Posao j) => odTrenutka.HasValue ? j.Kreirano >= odTrenutka : j.Kreirano.Value.AddDays(DanaTacnosti).Date == juce.Date;
            var m = new MerenjePokazatelj { Oznaka = "M12", Naziv = "tačnost: novi poslovi bez ručne i SQL ispravke 7 dana posle otvaranja", Izvor = "tmpJobs, tmpJobsIstorija",
                Napomena = "platilac, napomena korisnika, RID i OM broj su polja korisnika i ne broje se; „juče“ = poslovi kojima je juče isteklo 7 dana; poslovi mlađi od 7 dana su posebno, do sada" };
            int R(IEnumerable<Posao> l) => l.Count(j => Ispravljan(j, i => i.Razlog == "RUCNO")); int S(IEnumerable<Posao> l) => l.Count(j => Ispravljan(j, i => i.Razlog != "RUCNO"));
            int C(IEnumerable<Posao> l) => l.Count(j => !Ispravljan(j, _ => true));
            var zk = zreli.Where(Kol).ToList(); var mk = mladi.Where(j => odTrenutka.HasValue ? j.Kreirano >= odTrenutka : j.Kreirano.Value.Date == juce.Date).ToList();
            m.V("poslova starijih od 7 dana", zreli.Count, zk.Count).V("bez ispravke (%)", Pct(C(zreli), zreli.Count), zk.Count > 0 ? Pct(C(zk), zk.Count) : (double?)null, "%")
             .V("ispravljano ručno", R(zreli), R(zk)).V("ispravljano SQL-om", S(zreli), S(zk))
             .V("mlađi od 7 dana", mladi.Count, mk.Count).V("mlađi bez ispravke do sada (%)", Pct(C(mladi), mladi.Count), mk.Count > 0 ? Pct(C(mk), mk.Count) : (double?)null, "%");
            m.Primeri.AddRange(svi.Where(j => Ispravljan(j, _ => true)).OrderByDescending(j => j.Id).Take(20).Select(j => "posao " + j.Id + ": " + (Ispravljan(j, i => i.Razlog == "RUCNO") ? "ručno " : "") + (Ispravljan(j, i => i.Razlog != "RUCNO") ? "SQL" : "")));
            return m;
        }

        /// <summary>v3.8.3 (B7): dva dolaska (ili dva odlaska) istih kola sa razmakom od najmanje toliko dana su dva obrta – dolazak posle odlaska je nov posao.</summary>
        internal const int DrugiObrtDana = 14;
        internal static bool DrugiObrtPoRazmaku(DateTime a, DateTime b) => Math.Abs((a - b).TotalDays) >= DrugiObrtDana;

        /// <summary>v3.6.0 (C1/A13): parovi aktivnih teretnica dva različita posla u istoj grupi sa najmanje <paramref name="minKola"/> istih kola
        /// (i udelom ≥ <paramref name="prag"/> manjeg skupa), kada između njihovih datuma (uključivo) nema teretnice suprotne grupe (bilo kog posla) sa većinom tih kola.
        /// Teretnica bez datuma se smatra istim obrtom (konzervativno – bolje prijaviti nego sakriti).</summary>
        internal static List<(int a, int b, int g, List<string> kola, DateTime? datumA, DateTime? datumB)> ParoviIstogObrta(List<Stavka> stavke, int minKola, double prag = 0)
        {
            var ter = stavke.Where(s => s.Kola.Length > 0 && s.Teretnica > 0 && s.Grupa >= 1 && s.Grupa <= 2).GroupBy(s => s.Teretnica)
                .Select(g => (id: g.Key, job: g.First().JobId, grupa: g.First().Grupa, datum: g.Min(s => s.Datum), kola: new HashSet<string>(g.Select(s => s.Kola)))).ToList();
            var poKolima = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            for (int i = 0; i < ter.Count; i++) foreach (var k in ter[i].kola) { if (!poKolima.TryGetValue(k, out var l)) poKolima[k] = l = new List<int>(); l.Add(i); }
            var rez = new List<(int, int, int, List<string>, DateTime?, DateTime?)>();
            var vidjeno = new HashSet<(int, int)>();
            foreach (var l in poKolima.Values)
                for (int x = 0; x < l.Count; x++)
                    for (int y = x + 1; y < l.Count; y++)
                    {
                        var A = ter[l[x]]; var B = ter[l[y]];
                        if (A.job == B.job || A.grupa != B.grupa) continue;
                        if (!vidjeno.Add((Math.Min(A.id, B.id), Math.Max(A.id, B.id)))) continue;
                        var isti = A.kola.Where(B.kola.Contains).ToList();
                        if (isti.Count < minKola || isti.Count / (double)Math.Min(A.kola.Count, B.kola.Count) < prag) continue;
                        bool razdvojeni = false;
                        if (A.datum.HasValue && B.datum.HasValue)
                        {
                            var od = A.datum.Value < B.datum.Value ? A.datum.Value : B.datum.Value; var @do = A.datum.Value < B.datum.Value ? B.datum.Value : A.datum.Value;
                            razdvojeni = ter.Any(t => t.grupa == 3 - A.grupa && t.datum.HasValue && t.datum.Value >= od && t.datum.Value <= @do && isti.Count(t.kola.Contains) * 2 > isti.Count);
                            // v3.8.3 (B7, N94 – 2408/9328, 3475/9430): isti sastav istog smera posle dve nedelje ili više je nov obrt i kada dokument o izlasku ne postoji
                            if (DrugiObrtPoRazmaku(od, @do)) razdvojeni = true;
                            // v3.8.0 (A11): posao je jedan obrt – raniji dolazak čiji posao ima svoj odlazak sa većinom tih kola je zatvoren obrt
                            // (i kada je teretnica odlaska upisana pre teretnice dolaska, 2607/8858); za dva odlaska isto važi za dolazak kasnijeg posla.
                            if (!razdvojeni)
                            {
                                var ranije = A.datum.Value <= B.datum.Value ? A : B; var kasnije = A.datum.Value <= B.datum.Value ? B : A;
                                var posao = A.grupa == 1 ? ranije.job : kasnije.job;
                                razdvojeni = ter.Any(t => t.job == posao && t.grupa == 3 - A.grupa && isti.Count(t.kola.Contains) * 2 > isti.Count);
                            }
                        }
                        if (razdvojeni) continue;
                        var (a, b) = A.job < B.job ? (A, B) : (B, A);
                        rez.Add((a.job, b.job, a.grupa, isti, a.datum, b.datum));
                    }
            return rez.OrderBy(r => r.Item1).ThenBy(r => r.Item2).ToList();
        }

        private static int BrojIz(string opis) { var m = Regex.Match(opis, @"posao (\d+)"); return m.Success ? int.Parse(m.Groups[1].Value, Ci) : 0; }
        private static string F(decimal? d) => d.HasValue ? d.Value.ToString("0.###", Ci) : "prazno";
        private static IEnumerable<(int a, int b)> Parovi(List<int> l) { for (int i = 0; i < l.Count; i++) for (int k = i + 1; k < l.Count; k++) yield return (l[i], l[k]); }

        // ------------------------------------------------------------------------------------------------ rezultati.jsonl (M7, M8)

        internal sealed class Mail { public string Dan; public string Kljuc; public JObject O; }

        /// <summary>Redovi rezultati.jsonl jednog dana (prazni i neispravni redovi se preskaču).</summary>
        internal static IEnumerable<Mail> ParsirajRezultate(string dan, IEnumerable<string> linije)
        {
            foreach (var l in linije)
            {
                var t = (l ?? "").Trim().TrimStart('﻿');
                if (t.Length == 0) continue;
                JObject o;
                try { o = JObject.Parse(t); } catch (JsonException) { continue; }
                var po = o["poruka"] as JObject;
                var kljuc = ((string)po?["folder"] ?? "") + "/" + ((string)po?["uid"] ?? (string)po?["message_id"] ?? Guid.NewGuid().ToString("N"));
                yield return new Mail { Dan = dan, Kljuc = kljuc, O = o };
            }
        }

        /// <summary>Razlog ručne provere maila (null = mail ne ide na ručnu proveru).</summary>
        internal static string RazlogRucne(JObject o)
        {
            var status = (string)o["status"] ?? "";
            var odg = (o["odgovor"] as JArray ?? new JArray()).Select(x => (string)x["vrsta"]).ToList();
            var rucna = status.IndexOf("RucnaProvera", StringComparison.Ordinal) >= 0 || status.StartsWith("Neprocitano", StringComparison.Ordinal) || odg.Contains("interna-rucna")
                        || (bool?)o["provera"]?["rucna_provera"] == true;
            if (!rucna) return null;
            var kl = o["klasifikacija"] as JObject;
            var nisu = (kl?["nisu_procitani"] as JArray ?? new JArray()).Select(x => (string)x ?? "").ToList();
            var niska = (kl?["niska_pouzdanost"] as JArray ?? new JArray()).Count;
            var listovi = (o["provera"]?["listovi"] as JArray ?? new JArray()).OfType<JObject>().ToList();
            if (nisu.Any(x => x.IndexOf("liči na obrazac", StringComparison.OrdinalIgnoreCase) >= 0)) return "obrazac liči na CIM/CUV, a nije pročitan kao list (naslov)";
            if (nisu.Count > 0) return "nepročitan prilog";
            if (niska > 0 || listovi.Any(x => (bool?)x["rucna_provera"] == true)) return "sken niske pouzdanosti";
            return "ostalo";
        }

        /// <summary>v3.8.2 (B1, N74): samo izveštaj pošiljaocu – „azurirano“ (INTERNO „Ažuriran posao“) ne ide pošiljaocu i ne ulazi u M7 ni u uslov (d) za Live.</summary>
        private static bool ImaIzvestaj(Mail m) => (m.O["odgovor"] as JArray ?? new JArray()).Any(x => (string)x["vrsta"] == "izvestaj");
        private static JArray KlaseMaila(Mail m) => m.O["klasifikacija"]?["klase"] as JArray;

        /// <summary>v3.5.0 (A3.2, M7): mailovi sa izveštajem pošiljaocu u kojima nijedna strana nije sigurno tovarni list po klasifikatoru.</summary>
        internal static List<Mail> NijeListM7(IEnumerable<Mail> l) => l.Where(m => ImaIzvestaj(m) && KlaseMaila(m) is JArray k && k.Count > 0
            && !k.OfType<JObject>().Any(x => Citanje.Klasifikator.Listovi.Contains((string)x["klasa"] ?? "") && (bool?)x["sigurna"] == true)).ToList();

        private static int BezKlasa(IEnumerable<Mail> l) => l.Count(m => ImaIzvestaj(m) && !(KlaseMaila(m) is JArray k && k.Count > 0));

        internal static List<MerenjePokazatelj> IzRezultata(IEnumerable<Mail> sviRedovi, DateTime juce, DateTime? odTrenutka = null)
        {
            var odDana = odTrenutka?.ToString("yyyy-MM-dd", Ci);
            // poslednji zapis po mailu (ponovljeni pokušaji se ne broje dvaput)
            var mailovi = sviRedovi.GroupBy(x => x.Kljuc).Select(g => g.Last()).ToList();
            var jd = juce.ToString("yyyy-MM-dd", Ci);
            bool UDanu(Mail x) => odDana != null ? string.CompareOrdinal(x.Dan, odDana) >= 0 : x.Dan == jd;
            var mj = mailovi.Where(UDanu).ToList();
            bool Sop(Mail m) => (string)m.O["status"] == "Preskoceno";
            int Odg(IEnumerable<Mail> l, string vrsta) => l.Sum(m => (m.O["odgovor"] as JArray ?? new JArray()).Count(x => (string)x["vrsta"] == vrsta));
            var m7 = new MerenjePokazatelj { Oznaka = "M7", Naziv = "izveštaji pošiljaocu; na dokumentu koji nije tovarni list", Izvor = "Analiza\\<datum>\\rezultati.jsonl",
                Napomena = "„izveštaj na dokumentu koji nije tovarni list“: nema podataka (zlatni skup S1) – računa se kada postoji segment S1" };
            m7.V("mailova (bez sopstvenih)", mailovi.Count(m => !Sop(m)), mj.Count(m => !Sop(m)))
              .V("izveštaj pošiljaocu (vrsta izvestaj)", Odg(mailovi, "izvestaj"), Odg(mj, "izvestaj"))
              .V("ažurirani izveštaj (vrsta azurirano)", Odg(mailovi, "azurirano"), Odg(mj, "azurirano"))
              .V("interni izveštaj", Odg(mailovi, "interni"), Odg(mj, "interni"))
              .V("interna ručna provera", Odg(mailovi, "interna-rucna"), Odg(mj, "interna-rucna"))
              .V("CIT 7", Odg(mailovi, "cit7"), Odg(mj, "cit7"))
              .V("izveštaj na dokumentu koji nije tovarni list", NijeListM7(mailovi).Count, NijeListM7(mj).Count)
              .V("izveštaj bez podataka klasifikatora (pre 3.5.0)", BezKlasa(mailovi), BezKlasa(mj));
            m7.Napomena = "„izveštaj na dokumentu koji nije tovarni list“ (v3.5.0, D3.1): mail sa izveštajem pošiljaocu, a nijedna strana nije sigurno klasifikovana kao CIM/CUV/K501; mailovi bez klasifikatora (pre 3.5.0) se ne broje – red ispod";
            m7.Primeri.AddRange(NijeListM7(mj.Count > 0 ? mj : mailovi).Take(10).Select(m => "UID " + (string)m.O["poruka"]?["uid"] + " „" + (string)m.O["poruka"]?["naslov"] + "“"));
            m7.Kolone = new List<string> { "status maila", "od početka", "juče" };
            foreach (var g in mailovi.GroupBy(m => (string)m.O["status"] ?? "").OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
                m7.Tabela.Add(new List<string> { g.Key, g.Count().ToString(Ci), g.Count(UDanu).ToString(Ci) });

            var rucne = mailovi.Select(m => (m, r: RazlogRucne(m.O))).Where(x => x.r != null).ToList();
            var m8 = new MerenjePokazatelj { Oznaka = "M8", Naziv = "„ručna provera“ po razlogu", Izvor = "Analiza\\<datum>\\rezultati.jsonl",
                Napomena = "mail sa statusom *RucnaProvera / Neprocitano* ili internom ručnom proverom; razlog redom: obrazac liči na CIM → nepročitan prilog → sken niske pouzdanosti → ostalo" };
            m8.V("mailova sa ručnom proverom", rucne.Count, rucne.Count(x => UDanu(x.m)))
              .V("ručna provera (% mailova)", Pct(rucne.Count, mailovi.Count(m => !Sop(m))), Pct(rucne.Count(x => UDanu(x.m)), mj.Count(m => !Sop(m))), "%");
            m8.Kolone = new List<string> { "razlog", "od početka", "juče" };
            foreach (var g in rucne.GroupBy(x => x.r).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
                m8.Tabela.Add(new List<string> { g.Key, g.Count().ToString(Ci), g.Count(x => UDanu(x.m)).ToString(Ci) });
            foreach (var x in rucne.Where(x => UDanu(x.m)).Take(10))
                m8.Primeri.Add("UID " + (string)x.m.O["poruka"]?["uid"] + " „" + (string)x.m.O["poruka"]?["naslov"] + "“: " + x.r);
            return new List<MerenjePokazatelj> { m7, m8 };
        }

        // ------------------------------------------------------------------------------------------------ log (M10)

        private static readonly Regex RedLoga = new Regex(@"^(\d{4}-\d{2}-\d{2}) \d{2}:\d{2}:\d{2} [+-]\d{2}:\d{2} (INFO|WARN|ERROR)\b", RegexOptions.Compiled);
        private static readonly Regex Trajanje = new Regex(@"UID (\d+): trajanje obrade (?:(\d+) h )?(?:(\d+) min )?(\d+) s", RegexOptions.Compiled);

        internal sealed class Obrada { public string Dan; public long Uid; public double Sekundi; }
        internal sealed class Dnevno { public string Dan; public int Error, Warn, Mailova; }

        /// <summary>Linije loga → trajanja obrade po mailu i broj ERROR/WARN po danu (red bez datuma pripada prethodnom redu).</summary>
        internal static (List<Obrada> obrade, List<Dnevno> dani) ParsirajLog(IEnumerable<string> linije)
        {
            var obrade = new List<Obrada>(); var dani = new Dictionary<string, Dnevno>();
            foreach (var l0 in linije)
            {
                var l = (l0 ?? "").TrimStart('﻿');
                var m = RedLoga.Match(l);
                if (!m.Success) continue;
                var dan = m.Groups[1].Value;
                if (!dani.TryGetValue(dan, out var d)) dani[dan] = d = new Dnevno { Dan = dan };
                if (m.Groups[2].Value == "ERROR") d.Error++;
                else if (m.Groups[2].Value == "WARN") d.Warn++;
                var t = Trajanje.Match(l);
                if (t.Success)
                {
                    double G(int i) => t.Groups[i].Success ? double.Parse(t.Groups[i].Value, Ci) : 0;
                    obrade.Add(new Obrada { Dan = dan, Uid = long.Parse(t.Groups[1].Value, Ci), Sekundi = G(2) * 3600 + G(3) * 60 + G(4) });
                    d.Mailova++;
                }
            }
            return (obrade, dani.Values.OrderBy(x => x.Dan, StringComparer.Ordinal).ToList());
        }

        /// <summary>p-ti percentil (najbliži rang): sortirano, indeks ⌈p·n⌉ − 1.</summary>
        internal static double Percentil(IEnumerable<double> vrednosti, double p)
        {
            var s = vrednosti.OrderBy(x => x).ToList();
            if (s.Count == 0) return 0;
            var i = (int)Math.Ceiling(p * s.Count) - 1;
            return s[Math.Max(0, Math.Min(s.Count - 1, i))];
        }

        internal static MerenjePokazatelj IzLoga(List<Obrada> obrade, List<Dnevno> dani, DateTime juce, DateTime? odTrenutka = null)
        {
            var odDana = odTrenutka?.ToString("yyyy-MM-dd", Ci);
            var jd = juce.ToString("yyyy-MM-dd", Ci);
            bool UDanu(string d) => odDana != null ? string.CompareOrdinal(d, odDana) >= 0 : d == jd;
            var oj = obrade.Where(x => UDanu(x.Dan)).ToList();
            double? Pr(List<Obrada> l) => l.Count == 0 ? (double?)null : Math.Round(l.Average(x => x.Sekundi), 1);
            double? P95(List<Obrada> l) => l.Count == 0 ? (double?)null : Percentil(l.Select(x => x.Sekundi), 0.95);
            double? Mx(List<Obrada> l) => l.Count == 0 ? (double?)null : l.Max(x => x.Sekundi);
            var dj = dani.Where(x => UDanu(x.Dan)).ToList();
            var m10 = new MerenjePokazatelj { Oznaka = "M10", Naziv = "vreme obrade (prosek, p95, najduži mail), ERROR/WARN po danu", Izvor = "logs\\CimProvera-<yyyyMMdd>.log",
                Napomena = "redovi „UID n: trajanje obrade …“; od početka = svi sačuvani logovi" + (dani.Count > 0 ? " (" + dani.First().Dan + " – " + dani.Last().Dan + ")" : "") };
            m10.V("obrađenih mailova (trajanje u logu)", obrade.Count, oj.Count).V("prosek", Pr(obrade), Pr(oj), "s").V("p95", P95(obrade), P95(oj), "s").V("najduži mail", Mx(obrade), Mx(oj), "s")
               .V("ERROR", dani.Sum(x => x.Error), dj.Sum(x => x.Error)).V("WARN", dani.Sum(x => x.Warn), dj.Sum(x => x.Warn));
            foreach (var (l, opis) in new[] { (obrade, "od početka"), (oj, "juče") })
                if (l.Count > 0) { var x = l.OrderByDescending(o => o.Sekundi).First(); m10.Primeri.Add("najduži mail " + opis + ": UID " + x.Uid + " (" + x.Dan + ", " + x.Sekundi.ToString("0", Ci) + " s)"); }
            m10.Kolone = new List<string> { "dan", "mailova", "ERROR", "WARN" };
            foreach (var d in dani) m10.Tabela.Add(new List<string> { d.Dan, d.Mailova.ToString(Ci), d.Error.ToString(Ci), d.Warn.ToString(Ci) });
            return m10;
        }

        // ------------------------------------------------------------------------------------------------ zlatni skup (M11)

        /// <summary>
        /// v3.6.0 (A14): poslednji izlaz zlatnog skupa – među zadatim fajlovima i folderima (u folderu: zlatni_skup_*.json, i jedan nivo ispod) najnoviji po vremenu
        /// izmene; null kada ga nema (M11 tada daje poruku „nema podataka“).
        /// </summary>
        internal static string PoslednjiZlatni(IEnumerable<string> mesta)
        {
            var kand = new List<FileInfo>();
            foreach (var m in (mesta ?? Enumerable.Empty<string>()).Where(x => !string.IsNullOrWhiteSpace(x)))
                try
                {
                    if (File.Exists(m)) kand.Add(new FileInfo(m));
                    else if (Directory.Exists(m))
                    {
                        kand.AddRange(Directory.GetFiles(m, "zlatni_skup_*.json").Select(f => new FileInfo(f)));
                        foreach (var d in Directory.GetDirectories(m)) kand.AddRange(Directory.GetFiles(d, "zlatni_skup_*.json").Select(f => new FileInfo(f)));
                    }
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            // code-review 3.6.0: zlatni_skup_ocena.json (-SamoOceni) nije izlaz kruga zlatnog skupa
            return kand.Where(f => !f.Name.EndsWith("_tabela.json", StringComparison.OrdinalIgnoreCase) && !f.Name.EndsWith("_ocena.json", StringComparison.OrdinalIgnoreCase)).OrderByDescending(f => f.LastWriteTimeUtc).Select(f => f.FullName).FirstOrDefault();
        }

        internal static MerenjePokazatelj IzZlatnog(string json)
        {
            var m11 = new MerenjePokazatelj { Oznaka = "M11", Naziv = "uslov za Live: lažne greške na nezavisnim dokumentima, % pronađenih očekivanih grešaka", Izvor = "zlatni skup" };
            if (string.IsNullOrWhiteSpace(json) || !File.Exists(json))
            {
                m11.NemaPodataka = true; m11.Napomena = "nema podataka (zlatni skup segmenata)" + (string.IsNullOrWhiteSpace(json) ? "" : " – nema fajla " + json);
                return m11;
            }
            var o = JObject.Parse(File.ReadAllText(json, Encoding.UTF8).TrimStart('﻿'));
            double? Br(string k) => o[k] == null || o[k].Type == JTokenType.Null ? (double?)null : (double)o[k];
            var stavki = Br("stavki"); var palo = Br("palo");
            var seg = (o["segmenti"] as JArray ?? new JArray()).OfType<JObject>().ToList();
            m11.Napomena = "zlatni skup " + (string)o["vreme"] + ", build " + (string)o["build"] + (seg.Count == 0 ? "; segmenti S1–S9 još ne postoje – zbir celog skupa"
                : "; segmenti S1–S9 (F0.3) u tabeli – „palo potvrđeno“ su greške na slučajevima proverenim na originalu, ostalo čeka potvrdu korisnika");
            if (seg.Count > 0)
            {
                m11.Kolone.AddRange(new[] { "segment", "stavki", "potvrđeno", "provera", "palo", "palo potvrđeno", "prošlo %" });
                foreach (var x in seg)
                    m11.Tabela.Add(new List<string> { (string)x["segment"], (string)x["stavki"], (string)x["potvrdjeno"], (string)x["provera"], (string)x["palo"], (string)x["palo_potvrdjeno"],
                        x["prolaz_procenat"] == null || x["prolaz_procenat"].Type == JTokenType.Null ? "" : ((double)x["prolaz_procenat"]).ToString("0.0", Ci) });
                // v3.8.1 (C2.5): segment bez stavki koje su nečitljive i za čoveka (segmenti\necitljivo.json – pregled originala)
                foreach (var x in seg.Where(x => x["prolaz_bez_necitljivih"] != null && x["prolaz_bez_necitljivih"].Type != JTokenType.Null))
                    m11.V((string)x["segment"] + " prošlo (%) bez nečitljivog i za čoveka (izuzeto " + ((string)x["necitljivo"] ?? "0") + ")", (double)x["prolaz_bez_necitljivih"], null, "%");
                double sp = seg.Sum(x => (double?)x["provera"] ?? 0), pp = seg.Sum(x => (double?)x["palo"] ?? 0);
                m11.V("segmenti: provera", sp, null).V("segmenti: palo", pp, null).V("segmenti: prošlo (%)", sp > 0 ? Pct(sp - pp, sp) : (double?)null, null, "%");
            }
            m11.V("provera zlatnog skupa", stavki, null).V("palo", palo, null).V("prošlo (%)", stavki > 0 ? Pct(stavki.Value - (palo ?? 0), stavki.Value) : (double?)null, null, "%");
            // nalazi pravila iz tabele zlatnog skupa (Polje „nalaz X“): Očekivano „nema“ = lažna greška ako je PALO; ostalo = očekivana greška
            var csv = (string)o["izlaz"] is string iz && iz.Length > 0 ? Path.Combine(iz, "zlatni_skup_tabela.csv") : null;
            // v3.8.1 (code-review): na serveru je samo json (izlaz je putanja laptopa) – broj lažnih grešaka je i u njemu
            if ((csv == null || !File.Exists(csv)) && Br("laznih_gresaka").HasValue)
                m11.V("lažne greške (nalaz koji ne sme da postoji, a postoji)", Br("laznih_gresaka"), null)
                   .V("očekivane greške pronađene (%)", Br("ocekivanih_nalaza") > 0 ? Pct((int)(Br("ocekivanih_ok") ?? 0), (int)Br("ocekivanih_nalaza").Value) : (double?)null, null, "%");
            else if (csv != null && File.Exists(csv))
            {
                var redovi = File.ReadAllLines(csv, Encoding.UTF8).Skip(1).Select(CsvRed).Where(r => r.Count >= 5 && r[1].StartsWith("nalaz ", StringComparison.Ordinal)).ToList();
                var lazne = redovi.Where(r => r[2] == "nema").ToList(); var ocek = redovi.Where(r => r[2] != "nema").ToList();
                m11.V("lažne greške (nalaz koji ne sme da postoji, a postoji)", lazne.Count(r => r[4] == "PALO"), null)
                   .V("očekivane greške pronađene (%)", ocek.Count > 0 ? Pct(ocek.Count(r => r[4] == "OK"), ocek.Count) : (double?)null, null, "%");
                m11.Primeri.AddRange(lazne.Concat(ocek).Where(r => r[4] == "PALO").Take(10).Select(r => r[0] + ": " + r[1] + " (očekivano " + r[2] + ", dobijeno " + r[3] + ")"));
            }
            else m11.V("lažne greške (nalaz koji ne sme da postoji, a postoji)", null, null).V("očekivane greške pronađene (%)", null, null, "%");
            return m11;
        }

        /// <summary>Red CSV-a (Export-Csv, ;) sa navodnicima.</summary>
        internal static List<string> CsvRed(string red)
        {
            var rez = new List<string>(); var sb = new StringBuilder(); bool nav = false;
            for (int i = 0; i < (red ?? "").Length; i++)
            {
                var c = red[i];
                if (nav) { if (c == '"') { if (i + 1 < red.Length && red[i + 1] == '"') { sb.Append('"'); i++; } else nav = false; } else sb.Append(c); }
                else if (c == '"') nav = true;
                else if (c == ';') { rez.Add(sb.ToString()); sb.Clear(); }
                else sb.Append(c);
            }
            rez.Add(sb.ToString());
            return rez;
        }

        // ------------------------------------------------------------------------------------------------ fajlovi

        /// <summary>Čitanje fajla koji agent možda upravo piše (log tekućeg dana).</summary>
        internal static List<string> Linije(string fajl)
        {
            using (var fs = new FileStream(fajl, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(fs, Encoding.UTF8))
            {
                var l = new List<string>(); string s;
                while ((s = r.ReadLine()) != null) l.Add(s);
                return l;
            }
        }

        internal static IEnumerable<string> LinijeLogova(string logFolder) =>
            !string.IsNullOrEmpty(logFolder) && Directory.Exists(logFolder)
                ? Directory.GetFiles(logFolder, AgentConfig.AgentNaziv + "-*.log").Where(f => Regex.IsMatch(Path.GetFileName(f), @"-\d{8}\.log$")).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).SelectMany(Linije)
                : Enumerable.Empty<string>();

        /// <summary>v3.8.1 (code-review): za dnevni sažetak (x86 agent) u memoriji ostaju samo polja potrebna za M7 – ne ceo zapis svakog maila.</summary>
        internal static Mail Skracen(Mail m) => new Mail { Dan = m.Dan, Kljuc = m.Kljuc, O = new JObject
        {
            ["odgovor"] = new JArray((m.O["odgovor"] as JArray ?? new JArray()).Select(x => new JObject { ["vrsta"] = (string)x["vrsta"] })),
            ["klasifikacija"] = new JObject { ["klase"] = new JArray((KlaseMaila(m) ?? new JArray()).OfType<JObject>().Select(x => new JObject { ["klasa"] = (string)x["klasa"], ["sigurna"] = (bool?)x["sigurna"] })) },
        } };

        internal static IEnumerable<Mail> RezultatiAnalize(string analizaFolder)
        {
            if (string.IsNullOrEmpty(analizaFolder) || !Directory.Exists(analizaFolder)) yield break;
            foreach (var d in Directory.GetDirectories(analizaFolder).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                var dan = Path.GetFileName(d);
                if (!DateTime.TryParseExact(dan, "yyyy-MM-dd", Ci, DateTimeStyles.None, out _)) continue;
                var f = Path.Combine(d, "rezultati.jsonl");
                if (!File.Exists(f)) continue;
                foreach (var m in ParsirajRezultate(dan, Linije(f))) yield return m;
            }
        }

        // ------------------------------------------------------------------------------------------------ celo merenje

        /// <summary>Pokazatelji iz baze (isti spisak kao <see cref="IzBaze"/>) – v3.8.4: M12 je nedostajao u izveštaju merenja.</summary>
        internal static readonly string[] OznakeBaze = { "M1", "M2", "M3", "M4", "M5", "M6", "M9", "M12" };

        /// <summary>Svih 12 pokazatelja; deo koji ne uspe ostaje u spisku kao „nema podataka“ sa razlogom (merenje se ne prekida).</summary>
        internal static RezultatMerenja Izmeri(string konekcija, string logFolder, string analizaFolder, string zlatniJson, DateTime juce, string koren, string program)
        {
            var r = new RezultatMerenja { Vreme = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", Ci), Program = program, Server = Environment.MachineName, Koren = koren, Juce = juce.ToString("yyyy-MM-dd", Ci) };
            var poOznaci = new Dictionary<string, MerenjePokazatelj>();
            void Deo(string[] oznake, string izvor, Func<IEnumerable<MerenjePokazatelj>> f)
            {
                try { foreach (var p in f()) poOznaci[p.Oznaka] = p; }
                catch (Exception ex)
                {
                    r.Greske.Add(izvor + ": " + ex.GetType().Name + ": " + ex.Message);
                    foreach (var o in oznake) poOznaci[o] = new MerenjePokazatelj { Oznaka = o, Naziv = "(nije izmereno)", Izvor = izvor, NemaPodataka = true, Napomena = "greška: " + ex.Message };
                }
            }
            Podaci pod = null; List<Mail> mailovi = null;
            if (string.IsNullOrEmpty(konekcija))
                foreach (var o in OznakeBaze) poOznaci[o] = new MerenjePokazatelj { Oznaka = o, Naziv = "(nije izmereno)", Izvor = "baza", NemaPodataka = true, Napomena = "nema konekcije" };
            else Deo(OznakeBaze, "baza", () => { pod = Ucitaj(konekcija); return SaNovim(IzBaze(pod, juce), IzBaze(pod, juce, NoviOd)); });
            Deo(new[] { "M7", "M8" }, "rezultati.jsonl", () => { mailovi = RezultatiAnalize(analizaFolder).ToList(); return SaNovim(IzRezultata(mailovi, juce), IzRezultata(mailovi, juce, NoviOd)); });
            Deo(new[] { "M10" }, "log", () => { var (o, d) = ParsirajLog(LinijeLogova(logFolder)); return SaNovim(new List<MerenjePokazatelj> { IzLoga(o, d, juce) }, new List<MerenjePokazatelj> { IzLoga(o, d, juce, NoviOd) }); });
            Deo(new[] { "M11" }, "zlatni skup", () => new[] { IzZlatnog(zlatniJson) });
            r.Pokazatelji = Enumerable.Range(1, 12).Select(i => "M" + i).Where(poOznaci.ContainsKey).Select(o => poOznaci[o]).ToList();
            Deo(new[] { UslovLive }, "uslov za Live", () => new[] { Live(pod, mailovi, poOznaci.TryGetValue("M11", out var m11) ? m11 : null, juce.AddDays(1)) });
            r.Pokazatelji.Add(poOznaci[UslovLive]);
            return r;
        }

        /// <summary>v3.8.1 (C2.4): kolona „novi“ = kolona „juče“ istog računa nad periodom od <see cref="NoviOd"/>.</summary>
        internal static List<MerenjePokazatelj> SaNovim(List<MerenjePokazatelj> ceo, List<MerenjePokazatelj> novi)
        {
            foreach (var p in ceo)
            {
                var n = novi.FirstOrDefault(x => x.Oznaka == p.Oznaka);
                if (n != null) foreach (var v in p.Vrednosti) v.Novi = n.Vrednosti.FirstOrDefault(x => x.Naziv == v.Naziv)?.Juce;
            }
            return ceo;
        }

        // ------------------------------------------------------------------------------------------------ uslov za Live (v3.8.1, C1)

        internal const string UslovLive = "LIVE";
        internal const int LiveDanaBezIspravke = 14; internal const double LiveRucno = 5, LiveDogadjaji = 70;
        private static readonly DateTime LiveOd = new DateTime(2026, 12, 16);
        /// <summary>Red istorije SQL ispravke posla („Ispravka 3.8.0 …“, razlog ISPRAVKA). Napomena agenta „ispravka broja kola po kontrolnoj cifri …“, probni redovi i redovi bez posla nisu.</summary>
        internal static bool JeSqlIspravka(Istorija x) => x.JobId.HasValue && x.Razlog != "RUCNO" && x.Izvor != "Alat" && x.Izvor != "Provera"
            && (x.Razlog == "ISPRAVKA" || Regex.IsMatch(x.Napomena ?? "", @"(?i)^\s*(?:SQL\s+)?ispravka\s+(?:poslova\s+)?v?\d+\.\d+") || Regex.IsMatch(x.Izvor ?? "", @"(?i)^\s*ispravka"));

        /// <summary>
        /// v3.8.1 (C1, PLAN S10): uslovi za Live po danu od 16.12. i red „Live: ispunjeno / nije (koji uslov)“. (a) 14 punih dana bez SQL ispravke posla;
        /// (b) ručno izmenjena polja &lt; 5 % upisanih polja novih poslova; (c) M6 ≥ 70 % (ceo period i novi događaji); (d) M7 = 0; (e) lažne greške = 0 (zlatni skup).
        /// Podatak koji nije izmeren nije ispunjen uslov. Merenje ništa ne uključuje – prekidač Rezim menja samo korisnik.
        /// </summary>
        internal static MerenjePokazatelj Live(Podaci p, List<Mail> mailovi, MerenjePokazatelj m11, DateTime danas)
        {
            danas = danas.Date;
            var l = new MerenjePokazatelj { Oznaka = UslovLive, Naziv = "uslovi za prelazak na Live", Izvor = "tmpJobsIstorija, tmpJobsPolje, tmpJobsDogadjaj, rezultati.jsonl, zlatni skup",
                Napomena = "SQL ispravki = poslova sa ispravkom tog dana; ručno = ručno izmenjena / upisana polja poslova otvorenih tog dana; M6 = vezani događaji primljeni tog dana; lažne greške = poslednji zlatni skup" };
            l.Kolone = new List<string> { "dan", "SQL ispravki", "ručne izmene (%)", "ručnih izmena", "M6 (%)", "M7", "ispunjeno tog dana" };
            var isp = (p?.Istorija ?? new List<Istorija>()).Where(x => x.Vreme.HasValue && JeSqlIspravka(x)).ToList();
            var posl = (p?.Poslovi ?? new List<Posao>()).ToDictionary(x => x.Id);
            var polja = (p?.Polja ?? new List<Polje>()).Where(x => posl.ContainsKey(x.JobId) && !x.Prazno && !x.Kolona.StartsWith("TL:", StringComparison.Ordinal)).ToList();
            var m = mailovi?.GroupBy(x => x.Kljuc).Select(g => g.Last()).ToList();
            double? Rucno(Func<DateTime?, bool> u) { var x = polja.Where(f => u(posl[f.JobId].Kreirano)).ToList(); return x.Count == 0 ? (double?)null : Pct(x.Count(f => f.Rucno), x.Count); }
            double? Vezani(Func<DateTime?, bool> u) { var x = (p?.Dogadjaji ?? new List<Dogadjaj>()).Where(d => u(d.Kreirano)).ToList(); return x.Count == 0 ? (double?)null : Pct(x.Count(d => d.JobId != null), x.Count); }
            for (var d = LiveOd; d <= danas; d = d.AddDays(1))
            {
                var dan = d; bool U(DateTime? t) => Dan(t, dan);
                var br = p == null ? (int?)null : isp.Where(x => U(x.Vreme)).Select(x => x.JobId ?? 0).Distinct().Count();
                var ru = Rucno(U); var ve = Vezani(U); var m7 = m == null ? (int?)null : NijeListM7(m.Where(x => x.Dan == dan.ToString("yyyy-MM-dd", Ci))).Count;
                var ok = br == 0 && !(ru >= LiveRucno) && !(ve < LiveDogadjaji) && m7 == 0;
                l.Tabela.Add(new List<string> { d.ToString("dd.MM.", Ci), br?.ToString(Ci) ?? "–", Broj(ru, "%"), p == null ? "–" : p.Istorija.Count(x => x.Razlog == "RUCNO" && U(x.Vreme)).ToString(Ci), Broj(ve, "%"), m7?.ToString(Ci) ?? "–", ok ? "da" : "ne" });
            }
            bool Novi(DateTime? t) => t >= NoviOd;
            var poslednja = isp.Count > 0 ? isp.Max(x => x.Vreme.Value).Date : (DateTime?)null;
            var bez = p == null ? (double?)null : Math.Max(0, (danas - (poslednja ?? LiveOd.AddDays(-1))).Days - 1);   // punih dana posle dana poslednje ispravke
            var rn = Rucno(Novi); var vs = Vezani(t => true); var vn = Vezani(Novi);
            var m7n = m == null || !m.Any(x => string.CompareOrdinal(x.Dan, NoviOd.ToString("yyyy-MM-dd", Ci)) >= 0) ? (double?)null : NijeListM7(m.Where(x => string.CompareOrdinal(x.Dan, NoviOd.ToString("yyyy-MM-dd", Ci)) >= 0)).Count;
            var lazne = m11?.Vrednosti.FirstOrDefault(v => v.Naziv.StartsWith("lažne greške", StringComparison.Ordinal))?.OdPocetka;
            l.Vrednosti.Add(new MerenjeVrednost { Naziv = "(a) dana bez SQL ispravke (uslov " + LiveDanaBezIspravke + ")", OdPocetka = bez, Novi = bez });
            l.Vrednosti.Add(new MerenjeVrednost { Naziv = "(b) ručno izmenjena polja (uslov < 5 %, novi poslovi)", OdPocetka = Rucno(t => true), Novi = rn, Jedinica = "%" });
            l.Vrednosti.Add(new MerenjeVrednost { Naziv = "(c) M6 vezani događaji (uslov ≥ 70 %)", OdPocetka = vs, Novi = vn, Jedinica = "%" });
            l.Vrednosti.Add(new MerenjeVrednost { Naziv = "(d) M7 izveštaj na dokumentu koji nije tovarni list (uslov 0)", OdPocetka = m == null ? (double?)null : NijeListM7(m).Count, Novi = m7n });
            l.Vrednosti.Add(new MerenjeVrednost { Naziv = "(e) lažne greške u zlatnom skupu (uslov 0)", OdPocetka = lazne, Novi = lazne });
            var nije = new List<string>();
            void Uslov(string o, bool ima, bool ok, string v) { if (!ima) nije.Add(o + " nema podataka"); else if (!ok) nije.Add(o + " " + v); }
            Uslov("(a) SQL ispravke", bez.HasValue, bez >= LiveDanaBezIspravke, Broj(bez, "broj") + " od " + LiveDanaBezIspravke + " dana bez ispravke" + (poslednja.HasValue ? ", poslednja " + poslednja.Value.ToString("dd.MM.yyyy.", Ci) : ""));
            Uslov("(b) ručne izmene", rn.HasValue, rn < LiveRucno, Broj(rn, "%"));
            Uslov("(c) M6", vs.HasValue && vn.HasValue, vs >= LiveDogadjaji && vn >= LiveDogadjaji, "ceo period " + Broj(vs, "%") + ", novi " + Broj(vn, "%"));
            Uslov("(d) M7", m7n.HasValue, m7n == 0, Broj(m7n, "broj"));
            Uslov("(e) lažne greške", lazne.HasValue, lazne == 0, Broj(lazne, "broj"));
            l.Primeri.Add(nije.Count == 0 ? "Live: ispunjeno" : "Live: nije – " + string.Join("; ", nije));
            return l;
        }

        /// <summary>Upisuje MERENJE_&lt;yyyy-MM-dd&gt;.md i .json u folder (folder se pravi; ništa se ne briše). Vraća putanju .md.</summary>
        internal static string Snimi(RezultatMerenja r, string folder, DateTime dan)
        {
            Directory.CreateDirectory(folder);
            var osnova = Path.Combine(folder, "MERENJE_" + dan.ToString("yyyy-MM-dd", Ci));
            File.WriteAllText(osnova + ".md", Markdown(r), new UTF8Encoding(false));
            File.WriteAllText(osnova + ".json", JsonConvert.SerializeObject(r, Formatting.Indented), new UTF8Encoding(false));
            return osnova + ".md";
        }

        // ------------------------------------------------------------------------------------------------ formatiranje

        internal static string Broj(double? v, string jed)
        {
            if (!v.HasValue) return "–";
            if (jed == "%") return v.Value.ToString("0.0", Ci) + " %";
            if (jed == "s") return v.Value.ToString(v.Value == Math.Floor(v.Value) ? "0" : "0.0", Ci) + " s";
            return v.Value.ToString(v.Value == Math.Floor(v.Value) ? "0" : "0.###", Ci);
        }

        private static string Celija(string s) => (s ?? "").Replace("|", "/").Replace("\r", " ").Replace("\n", " ");

        internal static string Markdown(RezultatMerenja r)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# MERENJE – agent CimProvera");
            sb.AppendLine();
            sb.AppendLine("- Vreme: " + r.Vreme + "; server/računar: " + r.Server + "; program: " + r.Program);
            sb.AppendLine("- Koren: " + r.Koren + "; „juče“ = " + r.Juce);
            sb.AppendLine("- Samo čitanje (SELECT nad šemom planiranje, logovi, Analiza); probni redovi (Izvor Provera/Alat) se ne broje.");
            if (r.Greske.Count > 0) sb.AppendLine("- Greške merenja: " + string.Join("; ", r.Greske));
            sb.AppendLine();
            sb.AppendLine("## Zbir");
            sb.AppendLine();
            sb.AppendLine("| # | pokazatelj | ceo period (od 25.11.) | novi (od " + r.NoviOd + ") | juče |");
            sb.AppendLine("|---|---|---|---|---|");
            foreach (var p in r.Pokazatelji)
            {
                if (p.NemaPodataka) { sb.AppendLine("| " + p.Oznaka + " | " + Celija(p.Naziv) + " | " + Celija(p.Napomena) + " | – | – |"); continue; }
                foreach (var v in p.Vrednosti) sb.AppendLine("| " + p.Oznaka + " | " + Celija(v.Naziv) + " | " + Broj(v.OdPocetka, v.Jedinica) + " | " + Broj(v.Novi, v.Jedinica) + " | " + Broj(v.Juce, v.Jedinica) + " |");
            }
            foreach (var p in r.Pokazatelji)
            {
                sb.AppendLine();
                sb.AppendLine("## " + p.Oznaka + " – " + p.Naziv);
                sb.AppendLine();
                sb.AppendLine("Izvor: " + p.Izvor + (p.Napomena.Length > 0 ? ". " + p.Napomena : "") + ".");
                if (p.Kolone.Count > 0 && p.Tabela.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("| " + string.Join(" | ", p.Kolone.Select(Celija)) + " |");
                    sb.AppendLine("|" + string.Concat(p.Kolone.Select(_ => "---|")));
                    foreach (var red in p.Tabela) sb.AppendLine("| " + string.Join(" | ", red.Select(Celija)) + " |");
                }
                if (p.Primeri.Count > 0)
                {
                    sb.AppendLine();
                    foreach (var x in p.Primeri) sb.AppendLine("- " + x);
                }
            }
            return sb.ToString();
        }

        private static readonly string[] OznakeTacnosti = { "M1", "M2", "M3", "M4", "M5", "M6", "M12", "M10" };

        /// <summary>Blok „TAČNOST“ dnevnog sažetka: glavni brojevi M1–M6 i M10, juče / od početka.</summary>
        internal static string TekstTacnost(RezultatMerenja r)
        {
            var sb = new StringBuilder();
            sb.AppendLine("TAČNOST (merenje " + r.Juce + "; vrednost: juče / novi od " + r.NoviOd + " / ceo period):");
            foreach (var p in r.Pokazatelji.Where(x => OznakeTacnosti.Contains(x.Oznaka)))
            {
                if (p.NemaPodataka) { sb.AppendLine("  " + p.Oznaka + " " + p.Naziv + ": " + p.Napomena); continue; }
                sb.AppendLine("  " + p.Oznaka + " " + string.Join("; ", p.Vrednosti.Select(v => v.Naziv + " " + Broj(v.Juce, v.Jedinica) + " / " + Broj(v.Novi, v.Jedinica) + " / " + Broj(v.OdPocetka, v.Jedinica))));
            }
            // v3.8.1 (C1): uslovi za Live – tabela po danu i jedan red
            if (r.Pokazatelji.FirstOrDefault(x => x.Oznaka == UslovLive) is MerenjePokazatelj live && !live.NemaPodataka)
            {
                sb.AppendLine("USLOVI ZA LIVE (po danu):");
                sb.AppendLine("  " + string.Join(" | ", live.Kolone));
                foreach (var red in live.Tabela) sb.AppendLine("  " + string.Join(" | ", red));
                foreach (var x in live.Primeri) sb.AppendLine("  " + x);
            }
            if (r.Greske.Count > 0) sb.AppendLine("  greške merenja: " + string.Join("; ", r.Greske));
            return sb.ToString();
        }

        /// <summary>Blok TAČNOST za dnevni sažetak (samo baza i log; rezultati.jsonl i zlatni skup nisu potrebni).</summary>
        internal static string BlokTacnost(string konekcija, string logFolder, DateTime juce, string program, string analizaFolder = null, string zlatniJson = null)
        {
            var r = new RezultatMerenja { Vreme = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", Ci), Program = program, Server = Environment.MachineName, Juce = juce.ToString("yyyy-MM-dd", Ci) };
            Podaci pod = null; List<Mail> mailovi = null;
            if (string.IsNullOrEmpty(konekcija)) r.Greske.Add("nema konekcije");
            else
                try { pod = Ucitaj(konekcija); r.Pokazatelji.AddRange(SaNovim(IzBaze(pod, juce), IzBaze(pod, juce, NoviOd)).Where(x => OznakeTacnosti.Contains(x.Oznaka))); }
                catch (Exception ex) { r.Greske.Add("baza: " + ex.GetType().Name + ": " + ex.Message); }
            try { var (o, d) = ParsirajLog(LinijeLogova(logFolder)); r.Pokazatelji.AddRange(SaNovim(new List<MerenjePokazatelj> { IzLoga(o, d, juce) }, new List<MerenjePokazatelj> { IzLoga(o, d, juce, NoviOd) })); }
            catch (Exception ex) { r.Greske.Add("log: " + ex.GetType().Name + ": " + ex.Message); }
            try
            {
                if (!string.IsNullOrEmpty(analizaFolder)) mailovi = RezultatiAnalize(analizaFolder).Select(Skracen).ToList();
                r.Pokazatelji.Add(Live(pod, mailovi, string.IsNullOrEmpty(zlatniJson) ? null : IzZlatnog(zlatniJson), juce.AddDays(1)));
            }
            catch (Exception ex) { r.Greske.Add("uslov za Live: " + ex.GetType().Name + ": " + ex.Message); }
            return TekstTacnost(r);
        }
    }
}
