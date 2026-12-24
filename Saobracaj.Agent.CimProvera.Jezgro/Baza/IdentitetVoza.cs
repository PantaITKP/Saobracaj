using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.7.0 (C1, S6): identitet voza – podaci jednog lista / spiska / najave / događaja ili posla (jedna grupa) po kojima se odlučuje da li su dva zapisa isti
    /// voz istog obrta. Popunjava pozivalac; prazno = nepoznato (nepoznato nikad nije znak ni protiv ni za).
    /// </summary>
    internal sealed class IdentitetVoza
    {
        /// <summary>Brojevi kola (12 cifara, bez razmaka i crte).</summary>
        public HashSet<string> Kola = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Oznake voza / serije („009BARNIS26“, „06/2026“, „284F“, „SAD-HER 89“) – sirove, normalizuju se ovde.</summary>
        public List<string> Oznake = new List<string>();
        /// <summary>„ex &lt;voz&gt;“ – voz iz kog su kola (povratak praznih).</summary>
        public List<string> ExOznake = new List<string>();
        /// <summary>r62 ključ (cela identifikacija, „r62:…“) – samo kada je pročitana cela.</summary>
        public string R62;
        public int? Otpravna, Uputna, Stanica2;
        /// <summary>Datum (prijem dokumenta ili najranija teretnica grupe).</summary>
        public DateTime? Datum;
        public int BrojKola;
        public decimal? NetoT, BrutoT;
        /// <summary>Nit maila (naslov bez RE/FW) i ID najave („ID 313“).</summary>
        public string Nit, IdNajave;
        /// <summary>v3.8.2 (N75): imena fajlova listova sa datumom, bez ekstenzije („K501-14_Shimns_HBIS_Radinac_TVB_SU-08.12.2026“) – samo dovoljno određena.</summary>
        public HashSet<string> Fajlovi = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>v3.7.0 (C1): ishod poređenja dva identiteta – zbir težina znakova, razlozi (za INTERNO i istoriju), veto (jak znak protiv).</summary>
    internal sealed class OcenaIdentiteta
    {
        public double Zbir;
        public readonly List<string> Za = new List<string>();
        public readonly List<string> Protiv = new List<string>();
        public string Veto;
        public bool IstaKola;
        /// <summary>Bar jedan jak znak (ista r62, ista oznaka voza, iste mase, isti ID najave) – sama kola i relacija (šatl bez oznake) nisu „isti voz“.</summary>
        public bool JakZnak;
        public bool Isti => Veto == null && JakZnak && Zbir >= OceneIdentiteta.PragIsti;
        public bool Mozda => Veto == null && !Isti && Zbir >= OceneIdentiteta.PragMozda;
        public string Opis => (Veto != null ? "nije isti voz: " + Veto : (Isti ? "isti voz" : Mozda ? "možda isti voz" : "nije isti voz") + " (" + Zbir.ToString("0.#", CultureInfo.InvariantCulture) + ")")
                              + (Za.Count > 0 ? "; za: " + string.Join(", ", Za) : "") + (Protiv.Count > 0 ? "; protiv: " + string.Join(", ", Protiv) : "");
    }

    /// <summary>
    /// v3.7.0 (C1, S6 – „jedna funkcija identiteta voza“): znaci, težine i zapisani razlozi. Isti voz istog obrta = zbir ≥ <see cref="PragIsti"/> bez veta.
    /// Znaci: kola ≥ 80 % manjeg skupa (jedna OCR cifra dozvoljena kada broj nema ispravnu kontrolnu cifru) – 3; cela r62 ista – 4 (različita – veto);
    /// oznaka voza / serije ista – 2 (suprotan smer relacije – veto; različita oznaka – −2); „ex &lt;voz&gt;“ = oznaka drugog – 1; ista relacija (otpravna i uputna) – 1,
    /// isti čvor Stanica2 – 0,5 (različita otpravna – −1); iste mase (neto i bruto ±0,1 %) – 2; isti broj kola – 0,5; ista nit maila – 0,5; isti ID najave – 2.
    /// Razmak &gt; 45 dana – veto (hronologija #11 i dokaz međuobrta proverava pozivalac i prosleđuje kao <c>medjuobrt</c>).
    /// Čista funkcija – koriste je list, spisak, najava, noćna provera i M9.
    /// </summary>
    internal static class OceneIdentiteta
    {
        public const double PragIsti = 4.0, PragMozda = 2.0;
        public const int MaxRazmakDana = 45;

        internal static string Norm(string x) => Regex.Replace((x ?? "").ToUpperInvariant(), @"[^A-Z0-9]", "").TrimStart('0');

        /// <summary>Broj kola a i b su ista kola: jednaki, ili se razlikuju u jednoj cifri a bar jedan nema ispravnu kontrolnu cifru (OCR).</summary>
        internal static bool IstaKolaUic(string a, string b)
        {
            if (a == null || b == null || a.Length != 12 || b.Length != 12) return false;
            if (a == b) return true;
            int raz = 0; for (int i = 0; i < 12 && raz < 2; i++) if (a[i] != b[i]) raz++;
            return raz == 1 && !(BrojKolaUic.KontrolnaIspravna(a) && BrojKolaUic.KontrolnaIspravna(b));
        }

        /// <summary>Broj kola skupa <paramref name="a"/> koja su i u <paramref name="b"/> (uz jednu OCR cifru).</summary>
        internal static int IstihKola(ICollection<string> a, ICollection<string> b)
        {
            if (a == null || b == null || a.Count == 0 || b.Count == 0) return 0;
            var bs = b as HashSet<string> ?? new HashSet<string>(b, StringComparer.Ordinal);
            return a.Count(x => bs.Contains(x) || b.Any(y => IstaKolaUic(x, y)));
        }

        public static OcenaIdentiteta Oceni(IdentitetVoza a, IdentitetVoza b, string medjuobrt = null)
        {
            var o = new OcenaIdentiteta();
            if (a == null || b == null) { o.Veto = "nema podataka"; return o; }
            if (!string.IsNullOrEmpty(medjuobrt)) { o.Veto = "dokaz međuobrta: " + medjuobrt; return o; }
            if (a.Datum.HasValue && b.Datum.HasValue && Math.Abs((a.Datum.Value - b.Datum.Value).TotalDays) > MaxRazmakDana)
            { o.Veto = "razmak " + (int)Math.Abs((a.Datum.Value - b.Datum.Value).TotalDays) + " dana (> " + MaxRazmakDana + ")"; return o; }
            // r62
            if (!string.IsNullOrEmpty(a.R62) && !string.IsNullOrEmpty(b.R62))
            {
                if (a.R62 == b.R62) { o.Zbir += 4; o.JakZnak = true; o.Za.Add("ista r62"); }
                else if (a.Kola.Count == 0 || b.Kola.Count == 0) { o.Zbir -= 1; o.Protiv.Add("različita r62"); }
            }
            // kola
            if (a.Kola.Count > 0 && b.Kola.Count > 0)
            {
                var isti = IstihKola(a.Kola, b.Kola);
                var manji = Math.Min(a.Kola.Count, b.Kola.Count);
                if (isti >= 1 && isti >= 0.8 * manji) { o.Zbir += 3; o.IstaKola = true; o.Za.Add("kola " + isti + "/" + manji); }
                else if (isti == 0 && manji >= 2) { o.Zbir -= 3; o.Protiv.Add("nijedna ista kola (" + a.Kola.Count + " / " + b.Kola.Count + ")"); }
                else { o.Protiv.Add("kola " + isti + "/" + manji + " (< 80 %)"); }
            }
            // oznaka voza / serije
            var oa = a.Oznake.Select(Norm).Where(x => x.Length >= 2).Distinct().ToList();
            var ob = b.Oznake.Select(Norm).Where(x => x.Length >= 2).Distinct().ToList();
            if (oa.Count > 0 && ob.Count > 0)
            {
                var sup = oa.SelectMany(x => ob.Select(y => (x, y))).FirstOrDefault(p => UpisUBazu.SuprotanSmerOznake(p.x, p.y));
                if (sup.x != null) { o.Veto = "oznaka voza suprotnog smera (" + sup.x + " / " + sup.y + ")"; return o; }
                if (oa.Intersect(ob).Any()) { o.Zbir += 2; o.JakZnak = true; o.Za.Add("oznaka voza " + oa.Intersect(ob).First()); }
                else { o.Zbir -= 2; o.Protiv.Add("različita oznaka voza (" + string.Join("/", oa) + " ≠ " + string.Join("/", ob) + ")"); }
            }
            var exa = a.ExOznake.Select(Norm).Where(x => x.Length >= 2).ToList(); var exb = b.ExOznake.Select(Norm).Where(x => x.Length >= 2).ToList();
            if (exa.Intersect(ob).Any() || exb.Intersect(oa).Any()) { o.Zbir += 1; o.Za.Add("ex-oznaka"); }
            // relacija
            if (a.Otpravna.HasValue && b.Otpravna.HasValue && a.Uputna.HasValue && b.Uputna.HasValue && a.Otpravna == b.Otpravna && a.Uputna == b.Uputna)
            { o.Zbir += 1; o.Za.Add("ista relacija"); }
            else
            {
                if (a.Stanica2.HasValue && b.Stanica2.HasValue && UpisUBazu.Cvor(a.Stanica2.Value) == UpisUBazu.Cvor(b.Stanica2.Value)) { o.Zbir += 0.5; o.Za.Add("isti čvor Stanica2"); }
                if (a.Otpravna.HasValue && b.Otpravna.HasValue && a.Otpravna != b.Otpravna) { o.Zbir -= 1; o.Protiv.Add("različita otpravna"); }
            }
            // mase
            if (a.NetoT > 0 && b.NetoT > 0 && a.BrutoT > 0 && b.BrutoT > 0
                && Math.Abs(a.NetoT.Value - b.NetoT.Value) <= 0.001m * Math.Max(a.NetoT.Value, b.NetoT.Value) && Math.Abs(a.BrutoT.Value - b.BrutoT.Value) <= 0.001m * Math.Max(a.BrutoT.Value, b.BrutoT.Value))
            { o.Zbir += 2; o.JakZnak = true; o.Za.Add("iste mase"); }
            // različita cela r62 i različite mase – drugi list (isti voz samo uz oznaku voza)
            else if (!string.IsNullOrEmpty(a.R62) && !string.IsNullOrEmpty(b.R62) && a.R62 != b.R62 && a.BrutoT > 0 && b.BrutoT > 0)
            { o.Zbir -= 2; o.Protiv.Add("različita r62 i mase"); }
            else if (a.NetoT > 0 && b.NetoT > 0 && Math.Abs(a.NetoT.Value - b.NetoT.Value) <= 0.001m * Math.Max(a.NetoT.Value, b.NetoT.Value))
            { o.Zbir += 1; o.Za.Add("isti neto"); }
            if (a.BrojKola > 0 && a.BrojKola == b.BrojKola) { o.Zbir += 0.5; o.Za.Add("isti broj kola (" + a.BrojKola + ")"); }
            // v3.8.2 (N75, 2407 / 9226): isti list u drugom formatu – isto ime fajla sa datumom, potpuno ista kola i ista relacija
            if (IstiFajlListaIKola(a, b)) { o.Zbir += 2; o.JakZnak = true; o.Za.Add("isto ime fajla lista, ista kola i relacija"); }
            // nit i najava
            if (!string.IsNullOrEmpty(a.Nit) && a.Nit.Length >= 6 && string.Equals(a.Nit, b.Nit, StringComparison.OrdinalIgnoreCase)) { o.Zbir += 0.5; o.Za.Add("ista nit maila"); }
            if (!string.IsNullOrEmpty(a.IdNajave) && string.Equals(a.IdNajave, b.IdNajave, StringComparison.OrdinalIgnoreCase)) { o.Zbir += 2; o.JakZnak = true; o.Za.Add("isti ID najave"); }
            return o;
        }

        /// <summary>v3.8.2 (N75): ime fajla lista koje samo po sebi određuje list (bar 15 znakova i pun datum), bez ekstenzije; inače null.</summary>
        internal static string KljucFajla(string fajl)
        {
            var t = Regex.Replace(System.IO.Path.GetFileName((fajl ?? "").Replace('/', '\\').Replace(":", "_")), @"(?i)\.(?:pdf|rtf|docx?|xlsx?|tiff?|jpe?g|png)$", "").Trim(' ', '.');
            t = Regex.Replace(t, @"\s+", " ");
            return t.Length >= 15 && Regex.IsMatch(t, @"(?<!\d)\d{1,2}[.\-_]\d{1,2}[.\-_]20\d{2}(?!\d)") ? t : null;
        }

        /// <summary>v3.8.2 (N75): zajedničko ime fajla lista, isti skup kola (bar 2) i ista otpravna i uputna.</summary>
        internal static bool IstiFajlListaIKola(IdentitetVoza a, IdentitetVoza b) =>
            a != null && b != null && a.Fajlovi.Overlaps(b.Fajlovi) && a.Kola.Count >= 2 && a.Kola.SetEquals(b.Kola)
            && a.Otpravna.HasValue && a.Uputna.HasValue && a.Otpravna == b.Otpravna && a.Uputna == b.Uputna;

        /// <summary>Nit maila: naslov bez RE:/FW:/AW:/WG:/Odg:, razmaka i velikih slova.</summary>
        internal static string Nit(string naslov)
        {
            var t = naslov ?? "";
            for (var i = 0; i < 5; i++) t = Regex.Replace(t, @"^\s*(?:\[[^\]]*\]\s*)?(?:re|fw|fwd|aw|wg|odg|tr|vs|sv)\s*:\s*", "", RegexOptions.IgnoreCase);
            return Regex.Replace(t, @"\s+", " ").Trim().ToLowerInvariant();
        }

        /// <summary>
        /// Izbor jednog kandidata: tačno jedan „isti voz“ → taj; više „istih“ → nijedan (opis za INTERNO); nijedan „isti“, a ima „možda“ → nijedan (opis za predlog).
        /// </summary>
        internal static (int? id, string opis) Izaberi(IList<(int id, OcenaIdentiteta o)> kandidati)
        {
            if (kandidati == null || kandidati.Count == 0) return (null, null);
            var isti = kandidati.Where(k => k.o.Isti).ToList();
            if (isti.Count == 1) return (isti[0].id, isti[0].o.Opis);
            if (isti.Count > 1)
            {
                // jedan znatno jači (za ≥ 2) od ostalih – on
                var s = isti.OrderByDescending(k => k.o.Zbir).ToList();
                if (s[0].o.Zbir - s[1].o.Zbir >= 2) return (s[0].id, s[0].o.Opis);
                return (null, "više poslova istog identiteta: " + string.Join("; ", isti.Select(k => k.id + " (" + k.o.Opis + ")")));
            }
            var mozda = kandidati.Where(k => k.o.Mozda).ToList();
            return mozda.Count == 0 ? (null, null) : (null, "možda isti voz kao " + string.Join("; ", mozda.Select(k => k.id + " (" + k.o.Opis + ")")));
        }
    }
}
