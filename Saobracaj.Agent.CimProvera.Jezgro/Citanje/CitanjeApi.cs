using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>
    /// v3.1 (PROMPT_v3.1 tačka 5): klijent za čitanje strane preko Claude API-ja. Implementacija preko zvaničnog C# SDK-a (NuGet „Anthropic“) se
    /// dodaje tek posle odobrenja nove biblioteke (pravilo rada: „ništa se ne instalira bez potvrde“). Dok klijent nije postavljen, API se ne koristi.
    /// Ulaz: PNG strane, sistemsko uputstvo (kešira se – prompt caching), model. Izlaz: JSON odgovor modela i broj tokena (ulaz, izlaz).
    /// </summary>
    internal interface IApiKlijent
    {
        (string json, int ulaznihTokena, int izlaznihTokena) Procitaj(byte[] png, string sistem, string uputstvo, string model);
    }

    /// <summary>Rubrika koju je vratio API: vrednost, citat iz dokumenta (dokaz) i pouzdanost 0–1.</summary>
    internal sealed class ApiRubrika
    {
        public string Vrednost = "", Citat = "";
        public double Pouzdanost;
        /// <summary>Bez citata vrednost nije dokaz za grešku („nema dokaza – nema tvrdnje“).</summary>
        public bool ImaDokaz => !string.IsNullOrWhiteSpace(Citat) && !string.IsNullOrWhiteSpace(Vrednost);
    }

    internal sealed class ApiStrana
    {
        public string Vrsta = "";
        public double PouzdanostVrste;
        public Dictionary<string, ApiRubrika> Rubrike = new Dictionary<string, ApiRubrika>(StringComparer.OrdinalIgnoreCase);
        public bool IzKesa;
    }

    /// <summary>
    /// v3.1 (tačka 5): čitanje slabo čitljivih strana preko Claude API-ja – UGRAĐENO, ISKLJUČENO dok korisnik ne uključi (CitanjeApi = Ukljuceno).
    /// - kada: strana CIM/CUV/spiska sa OCR pouzdanošću ispod <see cref="PragOcr"/>, strana nesigurne vrste, rubrika označena kao nečitljiva;
    /// - svaka strana se šalje najviše jednom (keš po SHA-256 slike strane u stanje\api_kes);
    /// - dnevni limit strana (podešavanje); kad se dostigne – lokalni OCR + INTERNO;
    /// - u logu samo „ključ učitan: da/ne“ i broj poslatih strana – nikad sadržaj;
    /// - greška API-ja nikad ne prekida obradu – nastavlja se sa lokalnim OCR-om.
    /// </summary>
    internal sealed class CitanjeApi
    {
        public static readonly string[] TrazeneRubrike = { "1", "4", "7", "8", "9", "10", "13", "16", "18", "21", "23", "24", "25", "29", "57", "58a", "62" };
        public const double PragOcr = 0.80;

        private readonly AgentConfig cfg;
        private readonly Log log;
        public IApiKlijent Klijent;
        public readonly List<string> Interno = new List<string>();

        public CitanjeApi(AgentConfig cfg, Log log, IApiKlijent klijent = null) { this.cfg = cfg; this.log = log; Klijent = klijent; }

        /// <summary>API je uključen i spreman: prekidač, ključ (DPAPI) i klijent.</summary>
        public bool Spreman => cfg.CitanjeApi && !string.IsNullOrEmpty(cfg.ApiKljuc) && Klijent != null;

        /// <summary>Da li stranu treba poslati: tip CIM/CUV/spisak sa OCR pouzdanošću ispod praga, nesigurna vrsta ili nečitljive rubrike.</summary>
        public static bool TrebaPoslati(string tip, double ocrPouzdanost, bool nesigurnaVrsta, bool imaNecitljivih) =>
            nesigurnaVrsta || ((TipDokumenta.JeTovarniList(tip) || tip == TipDokumenta.SpisakKola) && ((ocrPouzdanost > 0 && ocrPouzdanost < PragOcr) || imaNecitljivih));

        internal const string Sistem = "You read scanned railway consignment notes (CIM/CUV, CIT 23 wagon lists) for Kombinovani prevoz. "
            + "Return ONLY JSON: {\"vrsta\":\"cim|cuv|spisak_kola|ostalo\",\"pouzdanost_vrste\":0-1,\"rubrike\":{\"r1\":{\"vrednost\":\"\",\"citat\":\"\",\"pouzdanost\":0-1},…}}. "
            + "Boxes: 1, 4, 7, 8, 9, 10, 13, 16, 18, 21, 23, 24, 25, 29, 57, 58a, 62. \"citat\" is the exact text as printed or written in the box; "
            + "if a box is empty or unreadable, use empty strings and pouzdanost 0. Never guess, never fill from other boxes.";

        /// <summary>Čita stranu (keš, pa API). null = nije pročitano (isključeno, limit, greška) – nastavlja se sa lokalnim OCR-om.</summary>
        public ApiStrana Procitaj(byte[] png, string opis)
        {
            if (!Spreman || png == null || png.Length == 0) return null;
            var hes = Prilozi.Prilog.Sha256(png);
            var kes = Path.Combine(cfg.StanjeFolder, "api_kes", hes + ".json");
            if (File.Exists(kes)) try { var s0 = Parsiraj(File.ReadAllText(kes, Encoding.UTF8)); s0.IzKesa = true; return s0; } catch { }
            var brojac = Brojac(cfg.StanjeFolder, DateTime.Today);
            if (brojac.strana >= cfg.ApiDnevniLimitStrana)
            {
                Interno.Add("API: dnevni limit strana (" + cfg.ApiDnevniLimitStrana + ") je dostignut – " + opis + " je pročitana lokalnim OCR-om.");
                return null;
            }
            try
            {
                var uputstvo = "Strana: " + opis + ". Pročitaj rubrike i vrati samo JSON.";
                var (json, ulaz, izlaz) = Klijent.Procitaj(png, Sistem, uputstvo, cfg.ApiModel);
                Zapisi(cfg.StanjeFolder, DateTime.Today, 1, ulaz, izlaz);
                Directory.CreateDirectory(Path.GetDirectoryName(kes));
                File.WriteAllText(kes, json ?? "", new UTF8Encoding(false));
                log?.Info("  API čitanje: 1 strana poslata (ukupno danas " + (brojac.strana + 1) + ").");
                return Parsiraj(json);
            }
            catch (Exception ex)
            {
                log?.Upozorenje("  API čitanje nije uspelo (" + ex.GetType().Name + ") – nastavlja se sa lokalnim OCR-om.");
                Interno.Add("API čitanje nije uspelo za " + opis + " – korišćen lokalni OCR.");
                return null;
            }
        }

        internal static ApiStrana Parsiraj(string json)
        {
            var t = (json ?? "").Trim();
            var i = t.IndexOf('{'); var j = t.LastIndexOf('}');
            if (i < 0 || j <= i) throw new FormatException("API odgovor nije JSON");
            var o = JObject.Parse(t.Substring(i, j - i + 1));
            var s = new ApiStrana { Vrsta = (string)o["vrsta"] ?? "", PouzdanostVrste = (double?)o["pouzdanost_vrste"] ?? 0 };
            foreach (var p in (o["rubrike"] as JObject)?.Properties() ?? Enumerable.Empty<JProperty>())
                if (p.Value is JObject r)
                    s.Rubrike[p.Name.TrimStart('r', 'R')] = new ApiRubrika { Vrednost = (string)r["vrednost"] ?? "", Citat = (string)r["citat"] ?? "", Pouzdanost = (double?)r["pouzdanost"] ?? 0 };
            return s;
        }

        /// <summary>
        /// Provera rezultata API-ja: kontrolna cifra stanice u r62 i brojeva kola u r18/r21, mase (bruto = neto + tara), poređenje sa lokalnim OCR-om.
        /// Vraća neslaganja (INTERNO). Rubrika bez citata se ne koristi kao dokaz.
        /// </summary>
        public static List<string> Proveri(ApiStrana a, CimList lokalno)
        {
            var rez = new List<string>();
            if (a.Rubrike.TryGetValue("62", out var r62) && r62.ImaDokaz)
            {
                var m = Regex.Match(r62.Vrednost, @"(?<z>\d{2})\D*(?<s>\d{5})\D*(?<k>\d)");
                if (m.Success && !Baza.PosaoIzDokumenata.KontrolnaStanice(m.Groups["s"].Value, m.Groups["k"].Value[0]))
                    rez.Add("API r62 „" + r62.Vrednost + "“: kontrolna cifra stanice nije ispravna");
            }
            foreach (var rub in new[] { "18", "21" })
                if (a.Rubrike.TryGetValue(rub, out var rk) && rk.ImaDokaz)
                    foreach (Match k in Regex.Matches(rk.Vrednost, @"(?<!\d)\d{2}\s?\d{2}\s?\d{4}\s?\d{3}\s?-?\s?\d(?!\d)"))
                        if (!Baza.BrojKolaUic.KontrolnaIspravna(k.Value)) rez.Add("API r" + rub + ": broj kola „" + k.Value + "“ ima neispravnu kontrolnu cifru");
            if (a.Rubrike.TryGetValue("25", out var r25) && r25.ImaDokaz)
            {
                var c = new CimList { R25 = new Masa { Tekst = r25.Vrednost, Status = StatusRubrike.Popunjeno } };
                var (t, n, b, _) = Baza.PosaoIzDokumenata.Mase(c);
                if (t > 0 && n > 0 && b > 0 && Math.Abs(b.Value - (t.Value + n.Value)) > 0.005 * b.Value) rez.Add("API r25: bruto ≠ neto + tara");
            }
            if (lokalno != null)
                foreach (var kv in a.Rubrike.Where(x => x.Value.ImaDokaz))
                {
                    var lok = Pravila.Motor.RubrikaLista(lokalno, kv.Key);
                    if (lok == null || lok.Status != StatusRubrike.Popunjeno || (lok.Pouzdanost < 0.85)) continue;
                    string Cif(string x) => Regex.Replace(x ?? "", @"\D", "");
                    var a1 = Cif(kv.Value.Vrednost); var l1 = Cif(lok.Tekst);
                    if (a1.Length >= 4 && l1.Length >= 4 && a1 != l1 && !l1.Contains(a1) && !a1.Contains(l1)) rez.Add("API i lokalni OCR se razlikuju u r" + kv.Key + " („" + kv.Value.Vrednost + "“ / „" + lok.Tekst + "“)");
                }
            return rez;
        }

        // ------------------------------------------------------------------ brojač (dnevni limit i trošak za dnevni sažetak)

        internal static (int strana, long ulaz, long izlaz) Brojac(string stanje, DateTime dan)
        {
            var f = Path.Combine(stanje, "api", dan.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".json");
            if (!File.Exists(f)) return (0, 0, 0);
            try { var o = JObject.Parse(File.ReadAllText(f, Encoding.UTF8)); return ((int?)o["strana"] ?? 0, (long?)o["ulaz"] ?? 0, (long?)o["izlaz"] ?? 0); }
            catch { return (0, 0, 0); }
        }

        internal static void Zapisi(string stanje, DateTime dan, int strana, long ulaz, long izlaz)
        {
            var (s0, u0, i0) = Brojac(stanje, dan);
            var f = Path.Combine(stanje, "api", dan.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".json");
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            File.WriteAllText(f, new JObject { ["strana"] = s0 + strana, ["ulaz"] = u0 + ulaz, ["izlaz"] = i0 + izlaz }.ToString(), new UTF8Encoding(false));
        }

        /// <summary>Red za dnevni sažetak: broj strana poslatih na API i procena troška (cene po milionu tokena iz podešavanja).</summary>
        internal static string RedSazetka(AgentConfig cfg, DateTime dan)
        {
            var (s, u, i) = Brojac(cfg.StanjeFolder, dan);
            var cena = u / 1e6 * cfg.ApiCenaUlaz + i / 1e6 * cfg.ApiCenaIzlaz;
            return "Čitanje preko API-ja (" + (cfg.CitanjeApi ? "uključeno, " + cfg.ApiModel : "isključeno") + "): strana " + s + ", tokena ulaz " + u + " / izlaz " + i
                   + ", procena troška " + cena.ToString("0.00", CultureInfo.InvariantCulture) + " USD.";
        }
    }
}
