using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;

namespace Saobracaj.Planiranje.Pravila
{
    // Predlog splita taska: ruta se deli na stanicama gde se menja elektrifikacija pruge, a bruto svakog dela rute
    // na delove koje dozvoljava najmanja masa trasa tog dela (2.500 t uz trasu od 1.000 t: 1.000 + 1.000 + 500 t).
    // Korisnik predlog menja u dijalogu (DijalogSplitRute); ovde se samo računa.
    internal static class PredlogSplita
    {
        // Indeksi stanica (bez prve i poslednje) na kojima se deonica pre i deonica posle razlikuju po elektrifikaciji.
        // elektrificirana(a, b) je elektrifikacija deonice između susednih stanica, null kad nije poznata (ne predlaže se podela).
        internal static List<int> PromeneElektrifikacije(TaskOP t, Func<int, int, bool?> elektrificirana)
        {
            var lista = new List<int>();
            for (int i = 1; i < t.Stanice.Count - 1; i++)
            {
                bool? pre = elektrificirana(t.Stanice[i - 1].StanicaID, t.Stanice[i].StanicaID);
                bool? posle = elektrificirana(t.Stanice[i].StanicaID, t.Stanice[i + 1].StanicaID);
                if (pre.HasValue && posle.HasValue && pre.Value != posle.Value) lista.Add(i);
            }
            return lista;
        }

        // Najmanja masa trasa na delu rute od stanice a do stanice b (trasa deonice je na njenoj krajnjoj stanici), ili null kad nijedna nema masu.
        internal static decimal? NajmanjaMasa(TaskOP t, int a, int b, Func<int, decimal?> masaTrase)
        {
            decimal? min = null;
            for (int i = a + 1; i <= b && i < t.Stanice.Count; i++)
            {
                int? trasa = t.Stanice[i].TrasaID;
                decimal? m = trasa.HasValue ? masaTrase(trasa.Value) : null;
                if (m.HasValue && m.Value > 0 && (!min.HasValue || m.Value < min.Value)) min = m;
            }
            return min;
        }

        // Bruto na delove do najveće mase: pun deo, pa ostatak (2.500 / 1.000 → 1.000, 1.000, 500). Bez ograničenja ili kad staje: jedan deo.
        internal static List<decimal> DeloviBruta(decimal bruto, decimal? najvecaMasa)
        {
            var delovi = new List<decimal>();
            if (bruto <= 0 || !najvecaMasa.HasValue || najvecaMasa.Value <= 0 || bruto <= najvecaMasa.Value) { delovi.Add(bruto); return delovi; }
            decimal ostatak = bruto;
            while (ostatak > najvecaMasa.Value)
            {
                delovi.Add(najvecaMasa.Value);
                ostatak -= najvecaMasa.Value;
            }
            if (ostatak > 0) delovi.Add(ostatak);
            return delovi;
        }

        // Kola se dele srazmerno brutu delova (najveći ostaci dobijaju po jedna kola više); svaki deo dobija bar jedna kola kad ih ima dovoljno.
        internal static List<int> RasporediKola(int kola, IList<decimal> bruto)
        {
            var rez = bruto.Select(_ => 0).ToList();
            decimal ukupno = bruto.Sum();
            if (kola <= 0 || ukupno <= 0) return rez;
            bool poJedna = kola >= bruto.Count;
            int ostalo = kola - (poJedna ? bruto.Count : 0);
            var tacno = bruto.Select(b => ostalo * b / ukupno).ToList();
            for (int i = 0; i < rez.Count; i++) rez[i] = (poJedna ? 1 : 0) + (int)Math.Floor(tacno[i]);
            int visak = kola - rez.Sum();
            foreach (int i in Enumerable.Range(0, rez.Count).OrderByDescending(i => tacno[i] - Math.Floor(tacno[i])).ThenBy(i => i))
            {
                if (visak <= 0) break;
                rez[i]++;
                visak--;
            }
            return rez;
        }

        // Tekst „1.000; 1.000; 500“ za polje u dijalogu i obrnuto; tačka-zarez ili razmak dele delove, zarez je decimalni.
        internal static string Tekst(IEnumerable<decimal> delovi)
        {
            return string.Join("; ", delovi.Select(d => d.ToString("0.###", System.Globalization.CultureInfo.GetCultureInfo("sr-Latn-RS"))));
        }

        internal static List<decimal> Citaj(string tekst)
        {
            var rez = new List<decimal>();
            foreach (string deo in (tekst ?? "").Split(new[] { ';', ' ', '+' }, StringSplitOptions.RemoveEmptyEntries))
            {
                decimal v;
                if (!decimal.TryParse(deo.Replace(".", "").Replace(',', '.'), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out v))
                    throw new InvalidOperationException("„" + deo + "“ nije broj. Bruto delova upišite kao npr. 1000; 1000; 500.");
                rez.Add(v);
            }
            return rez;
        }

        // Taskovi koji nastaju: ruta se deli na izabranim stanicama, pa se svaki deo rute deli po brutu (null ili jedan deo: bez podele bruta).
        internal static List<TaskOP> Podeli(TaskOP t, IList<int> mesta, IList<List<decimal>> brutoPoDelu, bool lokomotiveSvima)
        {
            TaskPravila.ProveriOtvoren(t);
            List<TaskOP> rute = mesta.Count > 0 ? TaskPravila.SplitRute(t, mesta) : new List<TaskOP> { t };
            if (brutoPoDelu.Count != rute.Count) throw new InvalidOperationException("Bruto delova nije zadat za svaki deo rute.");
            var rez = new List<TaskOP>();
            for (int i = 0; i < rute.Count; i++)
            {
                List<decimal> b = brutoPoDelu[i];
                if (b == null || b.Count < 2) { rez.Add(rute[i]); continue; }
                try { rez.AddRange(TaskPravila.SplitBrutoNa(rute[i], b, RasporediKola(rute[i].BrojKola, b), lokomotiveSvima)); }
                catch (InvalidOperationException ex) { throw new InvalidOperationException((rute.Count > 1 ? "Deo rute " + (i + 1) + ": " : "") + ex.Message); }
            }
            if (rez.Count == 1) throw new InvalidOperationException("Nema podele: izaberite stanicu na kojoj se ruta deli ili upišite bar dva bruto dela.");
            return rez;
        }
    }
}
