using System;
using System.Collections.Generic;
using System.Linq;

namespace Saobracaj.Planiranje.Pravila
{
    // Jedan red ST 34 (planiranje.OP_vKomST34): stanica na km od početka pruge.
    internal sealed class RedST34
    {
        internal const string VrstaOK = "OK";           // zbir km od početka i od kraja jednak dužini pruge
        internal const string VrstaKraj = "KRAJ";       // početak ili kraj pruge iz zaglavlja
        internal const string VrstaSidro = "SIDRO";     // DIUM stanica kojoj zbir ne odgovara: samo kao DIUM tačka
        internal const string VrstaIzvedeno = "IZVEDENO"; // kraj pruge koji nije u OCR-u: samo kao DIUM tačka

        internal string Pruga;
        internal int Duzina;
        internal int Km;
        internal string Vrsta;
        internal string Granica;        // kraj pruge na graničnoj tački DIUM
        internal int? StanicaID;
        internal string Naziv;

        internal string Linija
        {
            get { return Pruga + " (" + Duzina + " km)"; }
        }
    }

    // ST 34 tamo gde se slaže sa DIUM (odluka korisnika 26.11.2026). Čiste funkcije: podatke daje pozivalac.
    //
    // Na istoj pruzi, za svaku graničnu tačku: DIUM tačke (DIUM stanice i granice) se ređaju po km iz ST 34.
    // Kad je za dve susedne tačke razlika DIUM km tačno jednaka razlici km po ST 34, deo pruge između njih
    // je potvrđen, pa stanica između dobija km tačke uvećan ili umanjen za razliku po ST 34 (izvor STP34).
    // Gde se razlike ne slažu (DIUM ide drugim putem), ST 34 se za tu granicu ne koristi.
    // Stanice na potvrđenim delovima pamte položaj, pa dve stanice na istoj pruzi dobijaju razliku km po ST 34.
    // Naziv iz OCR-a se proverava i po mreži: stanica između dve DIUM tačke mora i po mreži biti između njih
    // (put preko nje najviše 3 km + 10 % duži) i na srazmerno istom mestu kao po ST 34 (do 3 km + 8 % deonice).
    // Poredi se srazmera, a ne km, jer su tarifni km na brdskim prugama i dvostruko veći od mrežnih.
    internal static class KomercijalnoST34
    {
        private const decimal TolerancijaKm = 3;
        private const decimal TolerancijaObilaska = 0.10m;
        private const decimal TolerancijaPolozaja = 0.08m;

        // mreza(a, b): mrežni km između stanica ili null. Vraća nalaze za izveštaj.
        internal static List<string> Izvedi(KomercijalnaRastojanja kom, IEnumerable<RedST34> redovi, Func<int, int, decimal?> mreza)
        {
            var nalazi = new List<string>();
            if (kom == null || !kom.Ucitana) return nalazi;
            string[] granice = kom.NazivGranice.Keys.OrderBy(g => g).ToArray();
            var kandidati = new Dictionary<string, List<Tuple<int, string>>>();
            var potvrdjene = new List<RedST34>();
            var kesMreze = new Dictionary<string, decimal?>();
            Func<int, int, decimal?> m = (x, y) =>
            {
                string k = Math.Min(x, y) + "|" + Math.Max(x, y);
                decimal? v;
                if (!kesMreze.TryGetValue(k, out v)) kesMreze[k] = v = mreza(x, y);
                return v;
            };

            foreach (IGrouping<string, RedST34> pruga in redovi.GroupBy(r => r.Linija))
            {
                List<RedST34> tacke = pruga.Where(r => r.StanicaID.HasValue || r.Granica != null).OrderBy(r => r.Km).ToList();
                var odbacene = new HashSet<RedST34>();
                int izvedeno = 0;
                foreach (string g in granice)
                {
                    List<RedST34> sidra = tacke.Where(r => DiumKm(kom, r, g).HasValue).ToList();
                    for (int i = 0; i + 1 < sidra.Count; i++)
                    {
                        RedST34 a = sidra[i], b = sidra[i + 1];
                        int fa = DiumKm(kom, a, g).Value, fb = DiumKm(kom, b, g).Value, dKm = b.Km - a.Km;
                        if (dKm <= 0 || Math.Abs(fb - fa) != dKm) continue;
                        int smer = Math.Sign(fb - fa);
                        potvrdjene.Add(a);
                        potvrdjene.Add(b);
                        foreach (RedST34 x in tacke.Where(r => r.Km > a.Km && r.Km < b.Km && r.StanicaID.HasValue && r.Granica == null
                                                           && (r.Vrsta == RedST34.VrstaOK || r.Vrsta == RedST34.VrstaKraj)))
                        {
                            if (odbacene.Contains(x)) continue;
                            string zasto = IzmedjuPoMrezi(a, x, b, m);
                            if (zasto != null)
                            {
                                odbacene.Add(x);
                                nalazi.Add("Odbačeno po mreži: " + pruga.Key + ", " + x.Naziv + " (km " + x.Km + ") između " + a.Naziv + " i " + b.Naziv + ": " + zasto + ".");
                                continue;
                            }
                            potvrdjene.Add(x);
                            string kljuc = KomercijalnaRastojanja.Kljuc(x.StanicaID.Value, g);
                            List<Tuple<int, string>> l;
                            if (!kandidati.TryGetValue(kljuc, out l)) kandidati[kljuc] = l = new List<Tuple<int, string>>();
                            l.Add(Tuple.Create(fa + smer * (x.Km - a.Km),
                                "ST 34 uz DIUM, " + pruga.Key + ": " + x.Naziv + " na km " + x.Km + ", između " + a.Naziv + " (km " + a.Km + ") i " + b.Naziv + " (km " + b.Km + ")"));
                            izvedeno++;
                        }
                    }
                }
                if (izvedeno > 0) nalazi.Add("Izvedeno: " + pruga.Key + ", " + izvedeno + " rastojanja stanica–granica.");
            }

            // Upis: samo gde DIUM nema red; ista stanica sa dve različite vrednosti (dve pruge) se ne uvodi.
            var sporne = new HashSet<int>();
            foreach (KeyValuePair<string, List<Tuple<int, string>>> k in kandidati)
            {
                if (kom.Rastojanje.ContainsKey(k.Key)) continue;
                List<int> vrednosti = k.Value.Select(v => v.Item1).Distinct().ToList();
                int stanica = int.Parse(k.Key.Substring(0, k.Key.IndexOf('|')));
                string naziv = potvrdjene.First(r => r.StanicaID == stanica).Naziv;
                if (vrednosti.Count > 1)
                {
                    nalazi.Add("Neslaganje: " + naziv + " do granice " + k.Key.Substring(k.Key.IndexOf('|') + 1) + " ima više vrednosti (" + string.Join(", ", vrednosti) + "), ne uvodi se.");
                    sporne.Add(stanica);
                    continue;
                }
                kom.Rastojanje[k.Key] = vrednosti[0];
                kom.IzvorRastojanja[k.Key] = KmKomercijalno.IzvorStp34;
                kom.OpisRastojanja[k.Key] = k.Value[0].Item2;
                if (!kom.NazivStanice.ContainsKey(stanica)) kom.NazivStanice[stanica] = naziv;
            }

            // Sporna stanica nema ni položaj na pruzi: neslaganje znači da je jedan njen položaj (ili veza po nazivu) pogrešan.
            foreach (RedST34 r in potvrdjene.Where(r => r.StanicaID.HasValue && !sporne.Contains(r.StanicaID.Value)).Distinct())
            {
                List<Tuple<string, int, string>> l;
                if (!kom.PolozajST34.TryGetValue(r.StanicaID.Value, out l)) kom.PolozajST34[r.StanicaID.Value] = l = new List<Tuple<string, int, string>>();
                if (!l.Any(p => p.Item1 == r.Linija && p.Item2 == r.Km)) l.Add(Tuple.Create(r.Linija, r.Km, r.Naziv));
            }
            return nalazi;
        }

        // DIUM km tačke do granice g: granična tačka iz tranzita, stanica iz DIUM (ne iz izvedenih vrednosti).
        private static int? DiumKm(KomercijalnaRastojanja kom, RedST34 r, string g)
        {
            int? km;
            if (r.Granica != null)
                return r.Granica == g ? 0 : kom.Tranzit.TryGetValue(KomercijalnaRastojanja.KljucTranzita(r.Granica, g), out km) ? km : null;
            if (!r.StanicaID.HasValue) return null;
            string kljuc = KomercijalnaRastojanja.Kljuc(r.StanicaID.Value, g);
            return kom.Rastojanje.TryGetValue(kljuc, out km) && !kom.IzvorRastojanja.ContainsKey(kljuc) ? km : null;
        }

        // Null kad je stanica x i po mreži između tačaka a i b, na srazmerno istom mestu kao po ST 34; inače razlog.
        private static string IzmedjuPoMrezi(RedST34 a, RedST34 x, RedST34 b, Func<int, int, decimal?> mreza)
        {
            if (!a.StanicaID.HasValue || !b.StanicaID.HasValue) return "granična tačka nije povezana sa stanicom, pa nema provere po mreži";
            decimal? ax = mreza(a.StanicaID.Value, x.StanicaID.Value), xb = mreza(x.StanicaID.Value, b.StanicaID.Value), ab = mreza(a.StanicaID.Value, b.StanicaID.Value);
            if (!ax.HasValue || !xb.HasValue || !ab.HasValue || ab.Value <= 0) return "nema puta po mreži";
            decimal obilazak = ax.Value + xb.Value - ab.Value;
            if (obilazak > TolerancijaKm + TolerancijaObilaska * ab.Value)
                return "po mreži nije između njih (put preko nje je " + obilazak.ToString("N1") + " km duži)";
            int deonica = b.Km - a.Km;
            decimal poMrezi = ax.Value / (ax.Value + xb.Value) * deonica, odstupanje = Math.Abs(poMrezi - (x.Km - a.Km));
            if (odstupanje > TolerancijaKm + TolerancijaPolozaja * deonica)
                return "po mreži bi bila na km " + (a.Km + poMrezi).ToString("N0") + ", a po ST 34 je na km " + x.Km;
            return null;
        }
    }
}
