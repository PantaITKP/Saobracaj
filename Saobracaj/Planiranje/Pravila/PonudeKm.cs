using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;

namespace Saobracaj.Planiranje.Pravila
{
    // Km stavke ponude po pravcu: pravac 1 je stanica 1 → 2 (ili 1 → 3 bez stanice 2), pravac 2 je 2 → 3.
    // Mrežni km (graf) se računa uvek, a komercijalni samo kad ga ima (DORADA_KOMERCIJALNI_KM.md, odeljak 4).
    internal sealed class KmPonude
    {
        internal decimal? Km1;
        internal decimal? Km2;
        internal List<DeonicaRute> Ruta1;
        internal List<DeonicaRute> Ruta2;
        internal bool DvaPravca;
        internal KmKomercijalno Kom1;
        internal KmKomercijalno Kom2;

        internal string Opis
        {
            get
            {
                if (!Km1.HasValue || (DvaPravca && !Km2.HasValue)) return "Nema puta po mreži.";
                return DvaPravca
                    ? Km1.Value.ToString("N1") + " + " + Km2.Value.ToString("N1") + " km u dva pravca"
                    : Km1.Value.ToString("N1") + " km u jednom pravcu";
            }
        }

        // „mreža 270,0 · komercijalno 277 (DIUM)“; kod dva pravca „mreža 120,0 + 130,0 · komercijalno 125 + nema“.
        internal string OpisOba
        {
            get
            {
                string mreza = !Km1.HasValue || (DvaPravca && !Km2.HasValue) ? "mreža: nema puta"
                    : "mreža " + Km1.Value.ToString("N1") + (DvaPravca ? " + " + Km2.Value.ToString("N1") : "");
                List<string> izvori = new[] { Kom1, DvaPravca ? Kom2 : null }.Where(x => x != null && x.Km.HasValue).Select(x => x.IzvorOpis).Distinct().ToList();
                string kom = izvori.Count == 0 ? "komercijalno: nema"
                    : "komercijalno " + Kom1.Tekst + (DvaPravca ? " + " + (Kom2 == null ? "nema" : Kom2.Tekst) : "") + " (" + string.Join(" / ", izvori) + ")";
                return mreza + " · " + kom + (DvaPravca ? " u dva pravca" : " u jednom pravcu");
            }
        }

        // Zašto komercijalnog km nema (za oblačić); null kad ga ima za oba pravca.
        internal string RazlogBezKomercijalnog
        {
            get
            {
                var r = new List<string>();
                if (Kom1 != null && !Kom1.Km.HasValue) r.Add((DvaPravca ? "pravac 1: " : "") + Kom1.Razlog);
                if (DvaPravca && Kom2 != null && !Kom2.Km.HasValue) r.Add("pravac 2: " + Kom2.Razlog);
                return r.Count == 0 ? null : string.Join("; ", r);
            }
        }
    }

    // Komercijalni km jednog pravca: vrednost i izvor, ili razlog zašto ga nema.
    internal sealed class KmKomercijalno
    {
        internal const string IzvorDium = "DIUM";
        internal const string IzvorStp34 = "STP34";                  // ST 34 između DIUM tačaka, gde se slaže sa DIUM
        internal const string IzvorDiumNajbliza = "DIUM_NAJBLIZA";   // stanica nema svoj km, pa važi najbliža stanica po mreži
        internal const string RazlogNemaGranicu = "nema graničnu tačku";
        internal const string RazlogNijePovezana = "stanica nije povezana";

        internal decimal? Km;
        internal string Izvor;          // DIUM, STP34 ili DIUM_NAJBLIZA (MREZA_KOM i RUCNO su rezervisani)
        internal string Razlog;         // kad Km nema
        internal string Detalj;         // npr. „Subotica granica – Radinac“
        internal string NajblizaNaziv;  // za DIUM_NAJBLIZA: stanica čiji km važi
        internal decimal? NajblizaKm;   // i njena udaljenost po mreži

        internal string Tekst
        {
            get { return Km.HasValue ? Km.Value.ToString("0.#") : "nema"; }
        }

        internal string IzvorOpis
        {
            get
            {
                return Izvor == IzvorDiumNajbliza
                    ? "po najbližoj stanici " + NajblizaNaziv + ", " + (NajblizaKm ?? 0).ToString("N1") + " km po mreži"
                    : OpisIzvora(Izvor);
            }
        }

        internal static string OpisIzvora(string izvor)
        {
            switch (izvor)
            {
                case IzvorDiumNajbliza: return "po najbližoj stanici sa komercijalnim km";
                case IzvorStp34: return "ST 34 uz DIUM";
                default: return izvor;
            }
        }

        // Za stavku sa dva pravca važi najslabiji izvor: najbliža stanica, pa ST 34, pa DIUM.
        internal static int Pouzdanost(string izvor)
        {
            return izvor == IzvorDiumNajbliza ? 0 : izvor == IzvorStp34 ? 1 : 2;
        }
    }

    // Komercijalna rastojanja: DIUM iz planiranje.OP_vKomRastojanje (stanica ↔ granična tačka, granica ↔ granica)
    // i ST 34 tamo gde se slaže sa DIUM (KomercijalnoST34). Učitava ih PonudeRepo, a ova klasa samo traži.
    internal sealed class KomercijalnaRastojanja
    {
        internal bool Ucitana;                                                  // OP_036 je puštena
        internal readonly Dictionary<int, string> GranicaStanice = new Dictionary<int, string>();      // OP_Stanice.ID → šifra granice
        internal readonly Dictionary<string, string> NazivGranice = new Dictionary<string, string>();
        internal readonly Dictionary<string, int?> Rastojanje = new Dictionary<string, int?>();        // „StanicaID|šifra“ → km
        internal readonly Dictionary<string, string> IzvorRastojanja = new Dictionary<string, string>(); // samo izvedena (STP34); DIUM nema red
        internal readonly Dictionary<string, string> OpisRastojanja = new Dictionary<string, string>();  // odakle je izvedeno
        internal readonly Dictionary<string, int?> Tranzit = new Dictionary<string, int?>();           // „šifra|šifra“ → km
        internal readonly Dictionary<int, string> NazivStanice = new Dictionary<int, string>();        // stanice sa komercijalnim km
        // Položaj stanice na pruzi ST 34 potvrđenoj po DIUM: (pruga, km od početka, naziv).
        internal readonly Dictionary<int, List<Tuple<string, int, string>>> PolozajST34 = new Dictionary<int, List<Tuple<string, int, string>>>();
        internal readonly List<string> NalaziST34 = new List<string>();
        // Stanica bez svog km dobija km najbliže stanice sa komercijalnim km, ako je ona bliža od ovoga (parametar PONUDA_KOM_NAJBLIZA_MAX_KM).
        internal decimal NajblizaMaxKm = PodrazumevanoNajblizaMaxKm;
        internal const decimal PodrazumevanoNajblizaMaxKm = 50;
        // Keš mrežnih rastojanja od stanice do svih stanica (za najbližu).
        internal readonly Dictionary<int, Dictionary<int, decimal>> MrezaOd = new Dictionary<int, Dictionary<int, decimal>>();

        internal static string Kljuc(int stanicaId, string granica) { return stanicaId + "|" + granica; }
        internal static string KljucTranzita(string a, string b) { return a + "|" + b; }

        internal string Izvor(string kljuc)
        {
            string i;
            return IzvorRastojanja.TryGetValue(kljuc, out i) ? i : KmKomercijalno.IzvorDium;
        }
    }

    // Kilometraža po registru pruga (odeljak 6 specifikacije ponuda): isti graf i Dijkstra kao planiranje (Ruta.cs).
    internal static class PonudeKm
    {
        // Null kad između stanica nema puta.
        internal static decimal? Km(Graf graf, int od, int doStanice)
        {
            List<DeonicaRute> r = graf.Najkraca(od, doStanice);
            return r == null ? (decimal?)null : r.Sum(d => d.Km);
        }

        internal static KmPonude Izracunaj(Graf graf, int stanica1, int? stanica2, int stanica3)
        {
            return Izracunaj(graf, null, stanica1, stanica2, stanica3);
        }

        // Mrežni km uvek, komercijalni za isti pravac kad su rastojanja učitana (kom može biti null: tada samo mrežni).
        internal static KmPonude Izracunaj(Graf graf, KomercijalnaRastojanja kom, int stanica1, int? stanica2, int stanica3)
        {
            var k = new KmPonude { DvaPravca = stanica2.HasValue };
            int kraj1 = stanica2 ?? stanica3;
            k.Ruta1 = graf.Najkraca(stanica1, kraj1);
            k.Km1 = k.Ruta1 == null ? (decimal?)null : k.Ruta1.Sum(d => d.Km);
            if (kom != null) k.Kom1 = Komercijalno(kom, stanica1, kraj1, graf);
            if (stanica2.HasValue)
            {
                k.Ruta2 = graf.Najkraca(stanica2.Value, stanica3);
                k.Km2 = k.Ruta2 == null ? (decimal?)null : k.Ruta2.Sum(d => d.Km);
                if (kom != null) k.Kom2 = Komercijalno(kom, stanica2.Value, stanica3, graf);
            }
            return k;
        }

        // Najbliža stanica po mreži koja ima komercijalni km do granice, ili null kad nijedna nije dostupna.
        internal static Tuple<int, decimal> Najbliza(KomercijalnaRastojanja kom, Graf graf, int stanica, string granica)
        {
            Dictionary<int, decimal> dist;
            if (!kom.MrezaOd.TryGetValue(stanica, out dist)) kom.MrezaOd[stanica] = dist = graf.Rastojanja(stanica);
            int? km;
            return kom.NazivStanice.Keys
                .Where(s => s != stanica && dist.ContainsKey(s) && kom.Rastojanje.TryGetValue(KomercijalnaRastojanja.Kljuc(s, granica), out km) && km.HasValue)
                .Select(s => Tuple.Create(s, dist[s]))
                .OrderBy(t => t.Item2).ThenBy(t => t.Item1)
                .FirstOrDefault();
        }

        // Redom (pravila 4.2 i 4.3 dorade i odluke korisnika 26.11.2026):
        // 1. dve granične tačke → tranzit iz DIUM;
        // 2. granična tačka i stanica sa DIUM redom → DIUM; sa ST 34 potvrđenim po DIUM → STP34;
        // 3. granična tačka i stanica bez svog km → km najbliže stanice po mreži (najviše NajblizaMaxKm daleko; mrežni km se ne dodaje);
        // 4. dve stanice koje nisu granične: razlika km na istoj pruzi ST 34 potvrđenoj po DIUM, inače nema.
        internal static KmKomercijalno Komercijalno(KomercijalnaRastojanja kom, int a, int b, Graf graf = null)
        {
            if (kom == null || !kom.Ucitana)
                return new KmKomercijalno { Razlog = "komercijalna rastojanja nisu učitana (OP_036)" };
            string ga, gb;
            kom.GranicaStanice.TryGetValue(a, out ga);
            kom.GranicaStanice.TryGetValue(b, out gb);
            int? km;
            if (ga != null && gb != null)
            {
                if (kom.Tranzit.TryGetValue(KomercijalnaRastojanja.KljucTranzita(ga, gb), out km) && km.HasValue)
                    return new KmKomercijalno { Km = km, Izvor = KmKomercijalno.IzvorDium, Detalj = kom.NazivGranice[ga] + " – " + kom.NazivGranice[gb] };
                return new KmKomercijalno { Razlog = KmKomercijalno.RazlogNijePovezana, Detalj = "DIUM nema tranzit " + ga + " – " + gb };
            }
            if (ga == null && gb == null) return IstaPruga(kom, a, b);

            string granica = ga ?? gb;
            int stanica = ga != null ? b : a;
            string kljuc = KomercijalnaRastojanja.Kljuc(stanica, granica);
            if (kom.Rastojanje.TryGetValue(kljuc, out km) && km.HasValue)
            {
                string opis;
                kom.OpisRastojanja.TryGetValue(kljuc, out opis);
                return new KmKomercijalno
                {
                    Km = km,
                    Izvor = kom.Izvor(kljuc),
                    Detalj = Relacija(kom, ga != null, granica, kom.NazivStanice[stanica]) + (opis != null ? "; " + opis : "")
                };
            }

            Tuple<int, decimal> n = graf == null ? null : Najbliza(kom, graf, stanica, granica);
            if (n == null)
                return new KmKomercijalno
                {
                    Razlog = KmKomercijalno.RazlogNijePovezana,
                    Detalj = "stanica nije na spisku DIUM ni na potvrđenom delu ST 34, a po mreži nije povezana ni sa jednom takvom stanicom"
                };
            string najbliza = kom.NazivStanice[n.Item1];
            if (n.Item2 > kom.NajblizaMaxKm)
                return new KmKomercijalno
                {
                    Razlog = KmKomercijalno.RazlogNijePovezana,
                    Detalj = "stanica nije na spisku DIUM ni na potvrđenom delu ST 34, a najbliža takva stanica (" + najbliza + ") je " + n.Item2.ToString("N1")
                        + " km daleko, više od " + kom.NajblizaMaxKm.ToString("0.#") + " km (parametar PONUDA_KOM_NAJBLIZA_MAX_KM)"
                };
            string kljucN = KomercijalnaRastojanja.Kljuc(n.Item1, granica);
            kom.Rastojanje.TryGetValue(kljucN, out km);
            return new KmKomercijalno
            {
                Km = km,
                Izvor = KmKomercijalno.IzvorDiumNajbliza,
                NajblizaNaziv = najbliza,
                NajblizaKm = n.Item2,
                Detalj = Relacija(kom, ga != null, granica, najbliza) + " (" + KmKomercijalno.OpisIzvora(kom.Izvor(kljucN))
                    + "); stanica nema svoj komercijalni km, važi najbliža stanica, " + n.Item2.ToString("N1") + " km po mreži"
            };
        }

        // Dve stanice na istoj pruzi ST 34, obe na delu potvrđenom po DIUM: razlika km od početka pruge.
        private static KmKomercijalno IstaPruga(KomercijalnaRastojanja kom, int a, int b)
        {
            List<Tuple<string, int, string>> pa, pb;
            if (a != b && kom.PolozajST34.TryGetValue(a, out pa) && kom.PolozajST34.TryGetValue(b, out pb))
            {
                var par = (from x in pa from y in pb where x.Item1 == y.Item1 select new { x, y, d = Math.Abs(x.Item2 - y.Item2) })
                    .OrderBy(p => p.d).FirstOrDefault();
                if (par != null)
                    return new KmKomercijalno
                    {
                        Km = par.d,
                        Izvor = KmKomercijalno.IzvorStp34,
                        Detalj = "ST 34 uz DIUM, " + par.x.Item1 + ": " + par.x.Item3 + " na km " + par.x.Item2 + ", " + par.y.Item3 + " na km " + par.y.Item2
                    };
            }
            return new KmKomercijalno
            {
                Razlog = KmKomercijalno.RazlogNemaGranicu,
                Detalj = "nijedna stanica nije granična tačka DIUM, a nisu na istoj pruzi ST 34 na delu koji se slaže sa DIUM"
            };
        }

        private static string Relacija(KomercijalnaRastojanja kom, bool granicaPrva, string granica, string stanica)
        {
            return granicaPrva ? kom.NazivGranice[granica] + " – " + stanica : stanica + " – " + kom.NazivGranice[granica];
        }
    }
}
