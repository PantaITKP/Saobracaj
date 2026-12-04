using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.3.1 (PROMPT_v3.3.1 tačka C, UID 1566 / 4632_001.pdf → posao 2290): tovarni list bez čitljivog r62 i bez stanica (overeni sken, kopija na drugom
    /// obrascu) vezuje se za POSTOJEĆI posao kada se slažu bar dva znaka: kola (≥ 80 % kola lista), r25 (±1 %), MRN (r99 lista ili drugog lista istog maila),
    /// pošiljalac + primalac (šifra partnera ili tekst r1/r4). Posao se ne menja i nov posao se ne otvara; dokument je overena verzija (pečat) ili kopija.
    /// </summary>
    internal sealed partial class UpisUBazu
    {
        private static readonly HashSet<string> OpsteReciStranke = new HashSet<string>(StringComparer.Ordinal)
        {
            "d.o.o", "doo", "ltd", "gmbh", "spol", "s.r.o", "sro", "kft", "srl", "s.a", "spa", "s.p.a", "co", "company", "str", "street", "ulica", "ul", "bulevar", "road",
            "srbija", "serbia", "sersia", "republic", "republika", "of", "the", "and", "za", "i", "na", "u", "pib", "mb", "tel", "fax", "email", "e-mail", "www",
        };

        /// <summary>Značajne reči rubrike stranke (r1/r4): mala slova bez dijakritika, reči od bar 4 slova i brojevi od bar 4 cifre, bez opštih reči; do 10 reči.</summary>
        internal static string ZnakoviStranke(string tekst)
        {
            if (string.IsNullOrWhiteSpace(tekst)) return "";
            var t = BezDijakritika(tekst.ToLowerInvariant());
            var reci = Regex.Matches(t, @"[a-z]{4,}|\d{4,}").Cast<Match>().Select(m => m.Value).Where(w => !OpsteReciStranke.Contains(w)).Distinct().Take(10);
            return string.Join(" ", reci);
        }

        private static string BezDijakritika(string s)
        {
            var n = s.Replace("đ", "dj").Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (var c in n) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString();
        }

        /// <summary>v3.3.1 (C): brojevi iz teksta r25 (samo cifre, ≥ 1000, do 6) – isti zapis u dva dokumenta daje iste brojeve bez obzira na jedinicu.</summary>
        internal static List<long> BrojeviR25(string tekst)
        {
            var l = new List<long>();
            foreach (Match m in Regex.Matches(tekst ?? "", @"\d[\d.,']*\d|\d"))
            {
                var c = Regex.Replace(m.Value, @"\D", "");
                if (c.Length >= 4 && c.Length <= 9 && long.TryParse(c, out var v) && v >= 1000 && !l.Contains(v)) l.Add(v);
                if (l.Count == 6) break;
            }
            return l;
        }

        /// <summary>Ista stranka po tekstu: bar dve zajedničke značajne reči (npr. „Nemanjina 11000“ ⊂ „Ministry … Nemanjina Str., 11000 Belgrade“).</summary>
        internal static bool IstaStranka(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            var x = new HashSet<string>(a.Split(' ')); var y = new HashSet<string>(b.Split(' '));
            return x.Intersect(y).Count() >= 2;
        }

        /// <summary>v3.3.1 (C): znaci veze lista (bez r62 i stanica) i postojećeg posla (zapisi TL posla). Veza važi uz bar dva znaka.</summary>
        internal static List<string> ZnaciVezeKopije(PodaciPosla p, ICollection<string> mrnMaila, IList<ZapisTl> tl)
        {
            var znaci = new List<string>();
            if (tl == null || tl.Count == 0) return znaci;
            // kola: ≥ 80 % kola lista je u poslu
            var lk = p.Kola.Select(BrojKolaUic.Cifre).Where(x => x.Length == 12).Distinct().ToList();
            var jk = new HashSet<string>(tl.SelectMany(z => z.Kola).Select(BrojKolaUic.Cifre));
            if (lk.Count > 0 && lk.Count(jk.Contains) >= 0.8 * lk.Count) znaci.Add("kola " + lk.Count(jk.Contains) + "/" + lk.Count);
            // r25 ±1 %
            var lm = new[] { p.NetoKg, p.TaraKg, p.BrutoKg }.Where(x => x.HasValue && x.Value >= 1000).Select(x => x.Value).ToList();
            var jm = tl.SelectMany(z => new[] { z.Neto, z.Tara, z.Bruto }).Where(x => x.HasValue && x.Value >= 1000).Select(x => x.Value).ToList();
            var masa = lm.FirstOrDefault(a => jm.Any(b => Math.Abs(a - b) <= 0.01 * Math.Max(a, b)));
            if (masa > 0) znaci.Add("r25 " + (masa / 1000).ToString("0.000", CultureInfo.InvariantCulture) + " t");
            else
            {
                // isti brojevi u tekstu r25 oba dokumenta (±1 %, ista dužina zapisa) – npr. overeni sken nosi i zbir mase vozila
                var lb = p.R25Brojevi ?? new List<long>();
                var jb = tl.SelectMany(z => z.R25 ?? new List<long>()).ToList();
                var broj = lb.FirstOrDefault(a => jb.Any(b => a.ToString().Length == b.ToString().Length && Math.Abs(a - b) <= 0.01 * Math.Max(a, b)));
                if (broj > 0) znaci.Add("r25 „" + broj + "“");
            }
            // MRN (r99 lista ili drugog lista istog maila)
            var mrn = new HashSet<string>(mrnMaila ?? new string[0]);
            var isti = tl.SelectMany(z => z.Mrn ?? new List<string>()).FirstOrDefault(mrn.Contains);
            if (isti != null) znaci.Add("MRN " + isti);
            // pošiljalac + primalac: šifra partnera ili tekst r1/r4
            var pos = p.V.TryGetValue("PosiljalacID", out var po) ? po as int? : null;
            var pri = p.V.TryGetValue("PrimalacID", out var pr) ? pr as int? : null;
            if (pos.HasValue && pri.HasValue && tl.Any(z => z.Posiljalac == pos && z.Primalac == pri)) znaci.Add("pošiljalac i primalac (šifra)");
            else if (tl.Any(z => IstaStranka(p.R1Znaci, z.R1Znaci) && IstaStranka(p.R4Znaci, z.R4Znaci))) znaci.Add("pošiljalac i primalac (r1/r4)");
            return znaci;
        }

        /// <summary>
        /// v3.3.1 (C): traži postojeći posao (ovog izvora) za list bez r62 i stanica; uz bar dva znaka i jednog najboljeg kandidata dokument se vezuje za posao
        /// (overena verzija ili kopija), posao se ne menja. Vraća true kada je vezan.
        /// </summary>
        private bool VeziOverenuIliKopiju(RezultatLista l, PodaciPosla p, int? did, ICollection<string> mrnMaila, IshodUpisa ishod)
        {
            if (!did.HasValue) return false;
            var poPoslu = new Dictionary<int, List<ZapisTl>>();
            using (var cmd = Komanda("SELECT p.JobID, p.TekstIzDokumenta FROM planiranje.tmpJobsPolje p JOIN planiranje.tmpJobs j ON j.ID = p.JobID WHERE p.TeretnicaID IS NULL AND p.Kolona LIKE 'TL:%'" + Iz("j")))
            using (var rd = cmd.ExecuteReader())
                while (rd.Read())
                {
                    if (rd.IsDBNull(0) || rd.IsDBNull(1)) continue;
                    ZapisTl z;
                    try { z = JsonConvert.DeserializeObject<ZapisTl>(rd.GetString(1)); } catch { continue; }
                    if (z == null) continue;
                    var j = rd.GetInt32(0);
                    if (!poPoslu.TryGetValue(j, out var lz)) poPoslu[j] = lz = new List<ZapisTl>();
                    lz.Add(z);
                }
            var pogodci = poPoslu.Select(x => (job: x.Key, znaci: ZnaciVezeKopije(p, mrnMaila, x.Value))).Where(x => x.znaci.Count >= 2).OrderByDescending(x => x.znaci.Count).ToList();
            if (pogodci.Count == 0) return false;
            if (pogodci.Count > 1 && pogodci[1].znaci.Count == pogodci[0].znaci.Count)
            {
                ishod.Interno.Add(l.Oznaka + ": list bez r62 i stanica liči na više poslova (" + string.Join("; ", pogodci.Where(x => x.znaci.Count == pogodci[0].znaci.Count).Select(x => x.job + ": " + string.Join(", ", x.znaci))) + ") – nije vezan; proveriti.");
                return false;
            }
            var (posao, zn) = pogodci[0];
            var overena = (l.Pecat ?? "").StartsWith("postoji", StringComparison.OrdinalIgnoreCase);
            var vrsta = overena ? "overena verzija lista (pečat)" : "kopija lista";
            Izvrsi("UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @j) WHERE ID = @d", "@j", posao, "@d", did.Value);
            Istorija(posao, null, null, null, null, did, "NOVA_VERZIJA_CIM", PodaciPosla.Skrati(l.Oznaka + ": " + vrsta + " bez r62 i stanica – vezan po: " + string.Join(", ", zn) + "; posao se ne menja", 400));
            ishod.Napomene.Add(l.Oznaka + ": " + vrsta + " posla " + posao + " (" + string.Join(", ", zn) + ") – posao se ne menja, nov posao se ne otvara");
            ishod.IstihPoslova++;
            return true;
        }
    }
}
