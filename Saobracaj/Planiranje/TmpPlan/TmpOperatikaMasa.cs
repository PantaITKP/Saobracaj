using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Bruto masa jednog voza iz teksta i odakle je. Čuva se uz plan po rednom broju rečenice.
    internal sealed class MasaVoza
    {
        internal const string IzTeksta = "TEKST", IzNajave = "NAJAVA", Rucno = "RUCNO";
        internal string Izvor;              // null = nije poznata
        internal decimal? T;                // cela masa; samo ona ulazi u vučnu moć
        internal decimal? NajmanjeT;        // zbir poznatih delova kad jedan nedostaje
        internal string Opis;
        internal int Voz;                   // RB prvog zadatka sa istim vozom: isti voz se u zbiru broji jednom
        internal string Kljuc;              // za ručni upis
        internal Dictionary<VozTeksta, decimal?> Po = new Dictionary<VozTeksta, decimal?>();
        internal string Kratko { get { return T.HasValue ? T.Value.ToString("0") + " t" : NajmanjeT.HasValue ? "najmanje " + NajmanjeT.Value.ToString("0") + " t" : "nije poznata"; } }
    }

    // Masa voza (dorada v6, 2): ručni upis, pa masa iz teksta, pa bruto iz najave.
    internal sealed partial class TmpOperatika
    {
        private static bool ZnaMasu(ZadatakTeksta z) { return z.Masa != null && z.Masa.T.HasValue; }

        // Ručna masa i masa iz teksta važe na svim delovima puta istog voza sa istim brojem kola.
        private string KljucMase(ZadatakTeksta z)
        {
            string voz = z.Vozovi.Any(v => v.Oznaka == null) ? r.Zadaci.First(q => q.Vrsta == VrstaZadatka.Prevoz && q.Vozovi.Any(z.Vozovi.Contains)).Izvor.Kljuc : string.Join("/", z.Vozovi.Select(v => v.Oznaka).OrderBy(x => x));
            return voz + "#" + z.BrojKola + (z.Deo == null ? "" : "#" + z.Deo);
        }

        private void Mase()
        {
            List<ZadatakTeksta> voznje = r.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz).ToList();
            var prvi = new Dictionary<string, int>();
            foreach (ZadatakTeksta z in voznje) { string k = KljucMase(z); if (!prvi.ContainsKey(k)) prvi[k] = z.RB; }
            foreach (ZadatakTeksta z in voznje)
            {
                string k = KljucMase(z);
                decimal? rucno = TmpOperatikaTekst.BrojMase(Vrednost(VrstaIspravke.Masa, k));
                if (rucno.HasValue) z.Masa = Cela(z, rucno.Value, MasaVoza.Rucno, "upisano ručno");
                else
                {
                    ZadatakTeksta t = UTekstu(z).HasValue ? z : voznje.FirstOrDefault(q => KljucMase(q) == k && UTekstu(q).HasValue);
                    z.Masa = t != null ? Cela(z, UTekstu(t).Value, MasaVoza.IzTeksta, "iz teksta") : IzNajava(z);
                }
                z.Masa.Kljuc = k;
                z.Masa.Voz = prvi[k];
            }
        }

        // Masa napisana iza poslednjih kola je masa celog voza; uz svaka kola posebno se sabira.
        private static decimal? UTekstu(ZadatakTeksta z)
        {
            if (z.Kola.Count == 0) return null;
            return z.Kola.All(k => k.MasaT.HasValue) ? z.Kola.Sum(k => k.MasaT) : z.Kola.Take(z.Kola.Count - 1).All(k => !k.MasaT.HasValue) ? z.Kola[z.Kola.Count - 1].MasaT : null;
        }

        // Ukupna masa se na više ID-jeva deli kao u najavama, a bez njih jednako.
        private MasaVoza Cela(ZadatakTeksta z, decimal t, string izvor, string opis)
        {
            var m = new MasaVoza { T = t, Izvor = izvor, Opis = opis };
            decimal zbir = z.Vozovi.All(v => v.Najava != null && v.Najava.Bruto > 0) ? z.Vozovi.Sum(v => v.Najava.Bruto.Value) : 0, ostalo = t;
            for (int i = 0; i < z.Vozovi.Count; i++)
            {
                decimal deo = i == z.Vozovi.Count - 1 ? ostalo : decimal.Round(zbir > 0 ? t * z.Vozovi[i].Najava.Bruto.Value / zbir : t / z.Vozovi.Count, 1);
                m.Po[z.Vozovi[i]] = deo;
                ostalo -= deo;
            }
            return m;
        }

        private MasaVoza IzNajava(ZadatakTeksta z)
        {
            var m = new MasaVoza { Izvor = MasaVoza.IzNajave };
            var fali = new List<string>();
            var opis = new List<string>();
            foreach (VozTeksta v in z.Vozovi) m.Po[v] = null;
            foreach (var g in z.Vozovi.GroupBy(v => z.Kola.FirstOrDefault(k => v.Oznaka == null || k.Brojevi.Any(b => Ceo(b) % 10000 == Ceo(v.Oznaka) % 10000)) ?? z.Kola.FirstOrDefault()))
            {
                KolaTeksta k = g.Key;
                List<VozTeksta> l = g.ToList();
                if (k != null && k.MasaT.HasValue)
                {
                    foreach (VozTeksta v in l) m.Po[v] = k.MasaT.Value / l.Count;
                    opis.Add("iz teksta " + k.MasaT.Value.ToString("0") + " t");
                    continue;
                }
                foreach (VozTeksta v in l)
                {
                    string zasto = NeVazi(z, v, k);
                    if (zasto == null) m.Po[v] = v.Najava.Bruto; else fali.Add(zasto);
                }
                List<VozTeksta> ima = l.Where(v => m.Po[v].HasValue).ToList();
                if (ima.Count == 0) continue;
                string o = (ima.Count == 1 ? "najava " : "najave ") + string.Join(" + ", ima.Select(v => v.Najava.ID));
                // Srazmerno samo kad se za sve najave tih kola zna broj kola.
                int uNajavi = l.All(v => v.Najava != null && v.Najava.BrojKola > 0) ? l.Sum(v => v.Najava.BrojKola.Value) : 0;
                if (k != null && k.Broj > 0 && uNajavi > 0 && k.Broj != uNajavi)
                {
                    foreach (VozTeksta v in ima) m.Po[v] = m.Po[v] * k.Broj.Value / uNajavi;
                    o += ", srazmerno, " + k.Broj + " od " + uNajavi + " kola";
                }
                opis.Add(o);
            }
            decimal? zbir = m.Po.Values.Any(x => x.HasValue) ? m.Po.Values.Sum() : null;
            if (fali.Count == 0) { m.T = zbir; m.Opis = string.Join("; ", opis); return m; }
            m.Izvor = null;
            m.NajmanjeT = zbir;
            m.Opis = string.Join("; ", fali.Concat(opis));
            return m;
        }

        // Zašto masa iz najave ne može da se uzme; null = može.
        private string NeVazi(ZadatakTeksta z, VozTeksta v, KolaTeksta k)
        {
            if (v.Oznaka == null) return "voz nema ID";
            NajavaTmp n = v.Najava;
            if (n == null) return "za ID " + v.Oznaka + " nema najave";
            bool? tov = TmpNajave.Tovareno(n);
            if (k != null && !k.TovPraz && k.Tovareno.HasValue && tov.HasValue && k.Tovareno != tov) return "najava " + n.ID + " je " + (tov.Value ? "tovarena" : "prazna") + ", a u tekstu piše " + (k.Tovareno.Value ? "tov." : "praz.");
            if (Gotova(n) && Vrednost(VrstaIspravke.Najava, Ceo(v.Oznaka).ToString(CultureInfo.InvariantCulture)) == null && !r.Zadaci.Any(q => q.Vozovi.Contains(v) && Vrednost(VrstaIspravke.Prihvaceno, q.Izvor.Kljuc + "|najava|" + n.ID) != null))
                return "najava " + n.ID + " je " + (n.Status == 8 ? "otkazana" : "predata") + " i nije potvrđeno da je to ta";
            if (!(n.Bruto > 0)) return "u najavi " + n.ID + " nema mase";
            string provera = TmpNajave.Jedan(n, u.StaniceNajava, r.Pocetak, u.Parametri).Provera;
            return provera == null ? null : "najava " + n.ID + ": " + char.ToLowerInvariant(provera[0]) + provera.Substring(1).Replace(" Ispraviti u najavi.", "").TrimEnd('.');
        }
    }
}
