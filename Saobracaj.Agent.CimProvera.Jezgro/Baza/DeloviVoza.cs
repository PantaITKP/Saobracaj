using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>v3.8.2 (B12, B14): listovi istog maila koji su delovi jednog voza, a ranija pravila su ih razdvajala.</summary>
    internal sealed partial class UpisUBazu
    {
        /// <summary>Najviše kola jednog voza kod spajanja delova (duži skup su dva voza).</summary>
        internal const int MaxKolaVoza = 45;

        /// <summary>
        /// B12 (UID 4975, 9431/9432: „KP 052/26“ i „KP 042/26“, ista relacija i isti partneri, 15 + 14 kola): reference su broj ugovora KP i razlikuju se u jednoj
        /// cifri. Broj ugovora nije oznaka voza – šatlovi (268F / 269F, GG058 / GG059) ovde ne ulaze.
        /// </summary>
        internal static bool UgovorKpJednaCifra(string a, string b)
        {
            Match M(string x) => Regex.Match((x ?? "").Trim(), @"(?i)^KP\s*(\d{1,4})\s*/\s*(\d{2,4})$");
            var ma = M(a); var mb = M(b);
            if (!ma.Success || !mb.Success) return false;
            string N(Match m) => m.Groups[1].Value.PadLeft(4, '0') + "/" + (m.Groups[2].Value.Length > 2 ? m.Groups[2].Value.Substring(m.Groups[2].Value.Length - 2) : m.Groups[2].Value);
            var na = N(ma); var nb = N(mb);
            return na != nb && na.Zip(nb, (x, y) => x == y ? 0 : 1).Sum() == 1;
        }

        /// <summary>Ista otpravna i uputna, granice iste ili nepoznate, isti smer, isti pošiljalac i primalac (šifra ili tekst rubrike; nepoznat ne smeta samo za jednu stranku).</summary>
        internal static bool IstaRelacijaIPartneri(ListPosla a, ListPosla b)
        {
            if (a?.P == null || b?.P == null || (a.P.Smer == 2) != (b.P.Smer == 2) || (a.P.VrstaLista ?? "") != (b.P.VrstaLista ?? "")) return false;
            if (!a.Otpravna.HasValue || a.Otpravna != b.Otpravna || !a.Uputna.HasValue || a.Uputna != b.Uputna) return false;
            bool Isto(int? x, int? y) => !x.HasValue || !y.HasValue || x == y;
            if (!Isto(a.Stanica1, b.Stanica1) || !Isto(a.Stanica3, b.Stanica3)) return false;
            // true = ista stranka, false = različita, null = nije poznato
            bool? Stranka(string kol, string za, string zb)
            {
                int? I(ListPosla x) => x.P.V.TryGetValue(kol, out var v) ? v as int? : null;
                if (I(a).HasValue && I(a) == I(b)) return true;
                if (!string.IsNullOrEmpty(za) && !string.IsNullOrEmpty(zb))
                {
                    if (za == zb) return true;
                    var ra = za.Split(' '); var rb = zb.Split(' ');
                    if (ra.Intersect(rb).Count() * 10 >= 7 * Math.Min(ra.Length, rb.Length)) return true;
                }
                return I(a).HasValue && I(b).HasValue || !string.IsNullOrEmpty(za) && !string.IsNullOrEmpty(zb) ? false : (bool?)null;
            }
            var pos = Stranka("PosiljalacID", a.P.R1Znaci, b.P.R1Znaci); var pri = Stranka("PrimalacID", a.P.R4Znaci, b.P.R4Znaci);
            return pos != false && pri != false && (pos == true || pri == true);
        }

        /// <summary>
        /// Razlog zbog koga su dve grupe listova maila jedan voz, inače null: (B12) broj ugovora KP se razlikuje u jednoj cifri; (B14, UID 5002) puna i prazna kola
        /// iste relacije i istih partnera – mešovit voz sa više CUV-a. Dva prazna sastava bez punih kola (ex256 / 263E) ostaju dva voza.
        /// </summary>
        internal static string RazlogIstogVoza(VozListova x, VozListova y, Func<int?, int?> cvor = null)
        {
            bool istiDan = true, drugaReferenca = false;
            if (x.Listovi.Sum(KolaLista) + y.Listovi.Sum(KolaLista) > MaxKolaVoza) return null;
            string Ref(ListPosla l) => (l.P.V.TryGetValue("Referenca", out var v) ? v as string : null) ?? "";
            string razlog = null;
            foreach (var a in x.Listovi)
                foreach (var b in y.Listovi)
                {
                    if (!IstaRelacijaIPartneri(a, b) || RazlicitaStanica2(a, b, cvor)) return null;
                    if (a.P.Datum.HasValue && b.P.Datum.HasValue && Math.Abs((a.P.Datum.Value.Date - b.P.Datum.Value.Date).TotalDays) > 1) return null;
                    var va = NormOznaka(a.P.BrojVoza); var vb = NormOznaka(b.P.BrojVoza);
                    if (va.Length > 0 && vb.Length > 0 && va != vb && !KompatibilneReference(va, vb)) return null;
                    if (!(a.P.Datum.HasValue && b.P.Datum.HasValue && a.P.Datum.Value.Date == b.P.Datum.Value.Date) || RazliciteOznakeVoza(a, b)) istiDan = false;
                    if (IstiVozIliNepoznat(a, b)) continue;
                    if (!UgovorKpJednaCifra(Ref(a), Ref(b))) { drugaReferenca = true; continue; }
                    razlog = "broj ugovora „" + Ref(a) + "“ / „" + Ref(b) + "“ se razlikuje u jednoj cifri, relacija i partneri su isti (B12)";
                }
            if (drugaReferenca && !istiDan) return null;
            if (razlog != null) return razlog;
            var svi = x.Listovi.Concat(y.Listovi).ToList();
            // v3.8.3 (B1, UID 5133: GG 060/26 i GG 061/26, 15 + 15 kola – 9741 i 9742): isti mail, relacija, partneri i datum lista = jedan voz bez obzira na referencu
            if (istiDan) return "ista relacija, partneri i datum lista (" + svi[0].P.Datum.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + "), a nijedan dokument ne navodi različit broj voza (B1)";
            return svi.Any(l => l.P.Prazna) && svi.Any(l => !l.P.Prazna) ? "puna i prazna kola iste relacije i istih partnera (B14)" : null;
        }

        /// <summary>
        /// v3.8.3 (B1): oba lista nose oznaku voza (broj voza, r8, ime fajla: „268F“, „ex256“, „HERSAD96“, „voz 7“), a nijedna nije ista – dva voza. Broj ugovora
        /// („KP 052/26“) i oznaka pošiljke („GG 060/26“, „060“) nisu oznaka voza.
        /// </summary>
        internal static bool RazliciteOznakeVoza(ListPosla a, ListPosla b)
        {
            HashSet<string> O(ListPosla l)
            {
                var r = (l.P.V.TryGetValue("Referenca", out var v) ? v as string : null) ?? "";
                var ime = System.IO.Path.GetFileNameWithoutExtension(l.Fajl ?? "");
                var s = new HashSet<string>(Dosije.Vozovi(ime, r), StringComparer.OrdinalIgnoreCase);
                foreach (var x in new[] { l.P.BrojVoza, VozIzReference(r), PosaoIzDokumenata.OznakaVozaIzTeksta(r), PosaoIzDokumenata.OznakaVozaIzTeksta(ime) })
                    if (NormOznaka(x).TrimEnd('E', 'F') is string n && n.Length > 0 && !(n[0] == '0' && Regex.IsMatch(n, @"^\d+$"))) s.Add(n);
                return s;
            }
            var oa = O(a); var ob = O(b);
            return oa.Count > 0 && ob.Count > 0 && !oa.Any(x => ob.Any(y => IstiVoz(x, y)));
        }

        private static int KolaLista(ListPosla l) => Math.Max(l.BrojKola, l.P.Kola.Count);

        /// <summary>Spaja grupe listova maila koje su isti voz; vraća opis svakog spajanja (za INTERNO).</summary>
        internal static List<string> SpojiDeloveVoza(List<VozListova> vozovi, Func<int?, int?> cvor = null)
        {
            var opis = new List<string>();
            for (int i = 0; i < vozovi.Count; i++)
                for (int j = i + 1; j < vozovi.Count; j++)
                {
                    var razlog = RazlogIstogVoza(vozovi[i], vozovi[j], cvor);
                    if (razlog == null) continue;
                    opis.Add("Listovi " + string.Join(", ", vozovi[i].Listovi.Concat(vozovi[j].Listovi).Select(l => l.Oznaka)) + " su jedan voz – " + razlog + ".");
                    vozovi[i].Listovi.AddRange(vozovi[j].Listovi);
                    vozovi.RemoveAt(j);
                    j = i;   // povećana grupa se poredi ponovo sa svima
                }
            return opis;
        }

        /// <summary>
        /// B14 (UID 5002 „CUV 5 vagona“: r21 „5 x P“, CIT 23 u istom fajlu 7 kola): broj kola lista iz spiska u istom fajlu (jedan list i jedan spisak u fajlu, spisak
        /// potpun). CIT 23 je merodavan (odluka 2.12.); razlika prema listu → poruka za INTERNO. Samo kada list ima svoj broj kola, spisak ih ima više i zbir masa
        /// odgovara redu „Ukupno“ (R-L664, zlatni skup: 24 pročitanih od 25 kola, 28 umesto 18, i list bez broja kola koji bi se u grupi sabrao sa svojom kopijom).
        /// List bez svog broja kola dobija broj sa spiska samo kada je prazan, a u mailu ima i punih listova (5002: CUV 3 i CUV 5 uz CIM 9 i CIM 5).
        /// </summary>
        internal static List<string> BrojKolaSaSpiskaFajla(List<ListPosla> listovi, IEnumerable<(string fajl, SpisakKola spisak)> spiskovi)
        {
            var poruke = new List<string>();
            foreach (var g in spiskovi.Where(s => !string.IsNullOrEmpty(s.fajl)).GroupBy(s => s.fajl, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() == 1))
            {
                var uFajlu = listovi.Where(l => string.Equals(l.Fajl, g.Key, StringComparison.OrdinalIgnoreCase)).ToList();
                var s = g.First().spisak;
                if (uFajlu.Count != 1 || s.Nepotpun || s.Kola.Count < 2 || uFajlu[0].P.Kola.Count >= s.Kola.Count) continue;
                var l0 = uFajlu[0]; var bilo = l0.BrojKola;
                if (bilo <= 0 && !(uFajlu[0].P.Prazna && listovi.Any(l => !l.P.Prazna))) continue;
                if (s.Kola.Count <= bilo || !ZbirOdgovaraUkupno(s) || s.Kola.Select(k => k.Broj).Distinct().Count() != s.Kola.Count) continue;
                l0.P.Postavi("BrojKola1", s.Kola.Count, "spisak kola u istom fajlu: " + s.Kola.Count + " kola" + (bilo > 0 ? " (list: " + bilo + ")" : ""), "spisak", 90, "", l0.Fajl);
                if (bilo > 0) poruke.Add(l0.Oznaka + ": broj kola na listu (r18/r21) je " + bilo + ", a na spisku (CIT 23) istog fajla " + s.Kola.Count + " – važi spisak; proveriti.");
            }
            return poruke;
        }

        /// <summary>B14 (5813 – 23/1077 i 23/1965): kola dobijaju RID svog lista; kola su sa spiska u istom fajlu kada ih list ne navodi. Čista funkcija.</summary>
        internal static List<(string kola, string rid)> RidKolaPoFajlu(IEnumerable<(string fajl, string rid)> listovi, IEnumerable<(string fajl, SpisakKola spisak)> spiskovi)
        {
            var sp = spiskovi.ToList();
            return listovi.GroupBy(l => l.fajl ?? "", StringComparer.OrdinalIgnoreCase).Where(g => g.Key.Length > 0 && g.Select(x => x.rid).Distinct().Count() == 1 && Regex.IsMatch(g.First().rid ?? "", @"^X?\d{2,3}X?/\d{4}$"))
                .SelectMany(g => sp.Where(s => string.Equals(s.fajl, g.Key, StringComparison.OrdinalIgnoreCase)).SelectMany(s => s.spisak.Kola).Select(k => (BrojKolaUic.ZaTeretnicu(k.Broj), g.First().rid)))
                .GroupBy(x => x.Item1).Where(g => g.Select(x => x.Item2).Distinct().Count() == 1).Select(g => g.First()).ToList();
        }

        /// <summary>Različiti RID-ovi grupe redom („23/1077, 23/1965“); „UN 1965“ se izostavlja kada je isti UN naveden sa Kemlerom.</summary>
        internal static string SpojiRid(IEnumerable<string> ridovi)
        {
            var l = ridovi.Where(x => !string.IsNullOrWhiteSpace(x)).SelectMany(x => x.Split(',')).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            l.RemoveAll(x => x.StartsWith("UN ", StringComparison.OrdinalIgnoreCase) && l.Any(y => y.EndsWith("/" + x.Substring(3).Trim(), StringComparison.Ordinal)));
            if (l.Count == 0) return null;
            var t = l[0]; int i = 1;
            for (; i < l.Count && t.Length + 2 + l[i].Length <= 44; i++) t += ", " + l[i];
            return i < l.Count ? t + " (+" + (l.Count - i) + ")" : t;
        }

        /// <summary>
        /// B14 („3380 792 1274-5“ na CIT 23, ista kola na dolasku „…1274-6“): broj kome ne valja samo kontrolna cifra, a kola sa istih 11 cifara i ispravnom cifrom
        /// su u teretnici poslednjih 45 dana – upisuje se ispravan broj uz INTERNO (NeispravniBrojevi „→“).
        /// </summary>
        private void IspraviKontrolnuCifruIzBaze(SpisakKola s)
        {
            foreach (var iz in s.IzostavljenaKola.ToList())
            {
                var c = BrojKolaUic.Cifre(iz.Broj);
                if (c.Length != 12) continue;
                var ispravan = c.Substring(0, 11) + Citanje.TabelaKola.KontrolnaCifra(c.Substring(0, 11)).ToString(CultureInfo.InvariantCulture);
                var zapis = BrojKolaUic.ZaTeretnicu(ispravan);
                if (s.Kola.Any(k => BrojKolaUic.Cifre(k.Broj) == ispravan)
                    || Skalar("SELECT TOP 1 1 FROM planiranje.tmpTeretnicaStavke x JOIN planiranje.tmpTeretnica t ON t.ID = x.BrojTeretnice WHERE x.BrojKola = @b AND t.Kreirano >= DATEADD(day, -45, SYSDATETIME())" + Iz("t"), "@b", zapis) == null) continue;
                s.IzostavljenaKola.Remove(iz);
                s.NeispravniBrojevi.Remove(iz.Broj);
                s.NeispravniBrojevi.Add(iz.Broj + " → " + ispravan);
                iz.Broj = ispravan;
                s.Kola.Insert(Math.Max(0, Math.Min(iz.Rb - 1, s.Kola.Count)), iz);
            }
        }
    }
}
