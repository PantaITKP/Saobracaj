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
        // Alternativne rute po pravcu (kao na Google mapama) i izabrana; Ruta/Km/Kom pravca su iz izabrane.
        internal List<RutaPonude> Rute1 = new List<RutaPonude>();
        internal List<RutaPonude> Rute2 = new List<RutaPonude>();
        internal int Izabrana1;
        internal int Izabrana2;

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

    // Jedna ruta pravca: deonice po mreži, mrežni km i komercijalni km po toj ruti.
    internal sealed class RutaPonude
    {
        internal List<DeonicaRute> Deonice;
        internal decimal Km;
        internal KmKomercijalno Kom;
    }

    // Komercijalni km jednog pravca: vrednost i izvor, ili razlog zašto ga nema.
    internal sealed class KmKomercijalno
    {
        internal const string IzvorDium = "DIUM";
        internal const string IzvorStp34 = "STP34";                  // ST 34 između DIUM tačaka, gde se slaže sa DIUM
        internal const string IzvorDiumNajbliza = "DIUM_NAJBLIZA";   // stanica nema svoj km, pa važi najbliža stanica po mreži
        internal const string IzvorPoRuti = "MREZA_KOM";             // zbir tarifnih km po izabranoj (alternativnoj) ruti
        internal const string RazlogNemaGranicu = "nema graničnu tačku";
        internal const string RazlogNijePovezana = "stanica nije povezana";

        internal decimal? Km;
        internal string Izvor;          // DIUM, STP34 ili DIUM_NAJBLIZA (MREZA_KOM i RUCNO su rezervisani)
        internal string Razlog;         // kad Km nema
        internal string Detalj;         // npr. „Subotica granica – Radinac“
        internal string NajblizaNaziv;  // za DIUM_NAJBLIZA: stanica čiji km važi
        internal decimal? NajblizaKm;   // i njena udaljenost po mreži
        internal decimal KmBezDium;     // deo Km po mrežnom km u Crnoj Gori (samo deonice bez tarifnog km iz OP_052); Izvor null kad nema ni dela u Srbiji ni tarife CG

        internal string Tekst
        {
            get { return Km.HasValue ? Km.Value.ToString("0.#") : "nema"; }
        }

        internal string IzvorOpis
        {
            get
            {
                string cg = KmBezDium > 0 ? "mrežni km u Crnoj Gori " + KmBezDium.ToString("N1") : null;
                if (Izvor == null) return cg;
                string srb = Izvor == IzvorDiumNajbliza
                    ? "po najbližoj stanici " + NajblizaNaziv + ", " + (NajblizaKm ?? 0).ToString("N1") + " km po mreži"
                    : OpisIzvora(Izvor);
                return cg == null ? srb : srb + " + " + cg;
            }
        }

        internal static string OpisIzvora(string izvor)
        {
            switch (izvor)
            {
                case IzvorDiumNajbliza: return "po najbližoj stanici sa komercijalnim km";
                case IzvorStp34: return "ST 34 uz DIUM";
                case IzvorPoRuti: return "po izabranoj ruti (DIUM i ST 34)";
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
        // Stanice Crne Gore (crnogorskog DIUM nema); deo rute kroz njih ide po tarifnim km iz ST 34 (TarifaVezeCG).
        internal readonly HashSet<int> StaniceBezDium = new HashSet<int>();
        // Tarifni km deonica u CG (OP_MrezaVeza.KmKomercijalno, KmKomIzvor = ST34_CG, OP_052): ST 34 pruga 14 i ogranci.
        // Deonica bez tarifnog km ide po mrežnom km, kao i pre OP_052.
        internal readonly Dictionary<int, decimal> TarifaVezeCG = new Dictionary<int, decimal>();

        internal static string Kljuc(int stanicaId, string granica) { return stanicaId + "|" + granica; }
        internal static string KljucTranzita(string a, string b) { return a + "|" + b; }

        // Km stanice do svake granice za koju ga ima (iz Rastojanje), za komercijalni km po ruti.
        private Dictionary<int, Dictionary<string, int>> poStanici;

        internal Dictionary<string, int> DoGranica(int stanica)
        {
            if (poStanici == null)
            {
                poStanici = new Dictionary<int, Dictionary<string, int>>();
                foreach (KeyValuePair<string, int?> r in Rastojanje)
                {
                    if (!r.Value.HasValue) continue;
                    int i = r.Key.IndexOf('|');
                    int s = int.Parse(r.Key.Substring(0, i));
                    Dictionary<string, int> d;
                    if (!poStanici.TryGetValue(s, out d)) poStanici[s] = d = new Dictionary<string, int>();
                    d[r.Key.Substring(i + 1)] = r.Value.Value;
                }
            }
            Dictionary<string, int> rez;
            return poStanici.TryGetValue(stanica, out rez) ? rez : new Dictionary<string, int>();
        }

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

        // Ponude sa izborom rute (zahtev korisnika 28.11.2026): po pravcu alternative kao na Google mapama (razlika veća od razlikaKm),
        // izbor1/izbor2 su izabrane rute. Prva ruta (najkraća po mreži) ima komercijalni km kao do sada (tarifa DIUM/ST 34 između krajeva),
        // a ostale komercijalni km sabran po samoj ruti (KomercijalnoPoRuti).
        internal static KmPonude IzracunajSaRutama(Graf graf, KomercijalnaRastojanja kom, int stanica1, int? stanica2, int stanica3, int izbor1, int izbor2, decimal razlikaKm, int najvise)
        {
            var k = new KmPonude { DvaPravca = stanica2.HasValue };
            int kraj1 = stanica2 ?? stanica3;
            k.Rute1 = Rute(graf, kom, stanica1, kraj1, razlikaKm, najvise);
            k.Izabrana1 = k.Rute1.Count == 0 ? 0 : Math.Max(0, Math.Min(izbor1, k.Rute1.Count - 1));
            RutaPonude r1 = k.Rute1.Count == 0 ? null : k.Rute1[k.Izabrana1];
            k.Ruta1 = r1 == null ? null : r1.Deonice;
            k.Km1 = r1 == null ? (decimal?)null : r1.Km;
            if (kom != null) k.Kom1 = r1 == null ? Komercijalno(kom, stanica1, kraj1, graf) : r1.Kom;
            if (stanica2.HasValue)
            {
                k.Rute2 = Rute(graf, kom, stanica2.Value, stanica3, razlikaKm, najvise);
                k.Izabrana2 = k.Rute2.Count == 0 ? 0 : Math.Max(0, Math.Min(izbor2, k.Rute2.Count - 1));
                RutaPonude r2 = k.Rute2.Count == 0 ? null : k.Rute2[k.Izabrana2];
                k.Ruta2 = r2 == null ? null : r2.Deonice;
                k.Km2 = r2 == null ? (decimal?)null : r2.Km;
                if (kom != null) k.Kom2 = r2 == null ? Komercijalno(kom, stanica2.Value, stanica3, graf) : r2.Kom;
            }
            return k;
        }

        private static List<RutaPonude> Rute(Graf graf, KomercijalnaRastojanja kom, int od, int doStanice, decimal razlikaKm, int najvise)
        {
            List<List<DeonicaRute>> izabrane = Rutiranje.Razlicite(Rutiranje.KandidatiRuta(graf, od, doStanice), r => r.Sum(d => d.Km), null, razlikaKm, najvise);
            var rute = izabrane.Select(r => new RutaPonude { Deonice = r, Km = r.Sum(d => d.Km) }).ToList();
            if (kom == null || rute.Count == 0) return rute;
            // Tarifa između krajeva (DIUM) je obično veća od zbira po prvoj ruti, pa bi duža ruta po golom zbiru ispala jeftinija.
            // Zato: prva ruta ima tarifu kao do sada (bez tarife važi zbir po ruti), a ostale tarifu prve rute uvećanu za razliku
            // zbirova po rutama (izabrana minus prva). Bez tarife ili bez zbira prve rute važi zbir po izabranoj ruti.
            KmKomercijalno tarifa = Komercijalno(kom, od, doStanice, graf);
            KmKomercijalno zbirPrve = KomercijalnoPoRuti(kom, od, rute[0].Deonice);
            rute[0].Kom = tarifa.Km.HasValue || !zbirPrve.Km.HasValue ? tarifa : zbirPrve;
            for (int i = 1; i < rute.Count; i++)
            {
                KmKomercijalno zbir = KomercijalnoPoRuti(kom, od, rute[i].Deonice);
                if (zbir.Km.HasValue && tarifa.Km.HasValue && zbirPrve.Km.HasValue)
                {
                    decimal razlika = zbir.Km.Value - zbirPrve.Km.Value;
                    zbir = new KmKomercijalno
                    {
                        Km = tarifa.Km.Value + razlika,
                        Izvor = KmKomercijalno.IzvorPoRuti,
                        Detalj = "tarifa prve rute " + tarifa.Tekst + " km (" + tarifa.IzvorOpis + ") " + razlika.ToString("+0;-0;+0") + " km razlike po rutama (zbir izabrane "
                            + zbir.Tekst + ", prve " + zbirPrve.Tekst + "); " + zbir.Detalj
                    };
                }
                rute[i].Kom = zbir;
            }
            return rute;
        }

        // Komercijalni km po ruti (odluka korisnika 28.11.2026): ruta se deli na delove između stanica koje imaju tarifni km
        // (granična tačka, stanica DIUM, stanica na potvrđenom delu ST 34), a km dela je redom:
        // 1. dve granične tačke: tranzit DIUM;
        // 2. obe na istoj pruzi ST 34 (potvrđenoj po DIUM): razlika km na pruzi;
        // 3. granična tačka i stanica sa km do nje: DIUM (tarifa sme biti i duža od mreže, npr. brdska pruga: 0,7–2,5 × mreža);
        // 4. obe imaju km do iste granice i razlika se slaže sa mrežom dela (±15 %, najmanje 2 km): razlika.
        // Stanica koja se ne slaže preskače se do sledeće; ako ni tada deo nema tarifni km, ruta nema komercijalni km.
        internal static KmKomercijalno KomercijalnoPoRuti(KomercijalnaRastojanja kom, int od, List<DeonicaRute> ruta)
        {
            if (kom == null || !kom.Ucitana) return new KmKomercijalno { Razlog = "komercijalna rastojanja nisu učitana (OP_036)" };
            if (ImaDeoBezDium(kom, od, ruta))
                return SaDelomBezDium(kom, od, ruta, (x, y, deo) => KomercijalnoPoRuti(kom, x, deo));
            var stanice = new List<int> { od };
            var kmOd = new List<decimal> { 0 };
            foreach (DeonicaRute d in ruta) { stanice.Add(d.DoID); kmOd.Add(kmOd[kmOd.Count - 1] + d.Km); }
            Func<int, bool> sidro = s => kom.GranicaStanice.ContainsKey(s) || kom.NazivStanice.ContainsKey(s) || kom.PolozajST34.ContainsKey(s);
            Func<int, string> naziv = s => { string g, n; return kom.GranicaStanice.TryGetValue(s, out g) ? kom.NazivGranice[g] : kom.NazivStanice.TryGetValue(s, out n) ? n : "stanica " + s; };
            if (!sidro(stanice[0]) || !sidro(stanice[stanice.Count - 1]))
                return new KmKomercijalno
                {
                    Razlog = KmKomercijalno.RazlogNijePovezana,
                    Detalj = "krajnja stanica rute nema tarifni km (nije granična tačka, stanica DIUM ni na potvrđenom delu ST 34)"
                };
            List<int> sidra = Enumerable.Range(0, stanice.Count).Where(i => sidro(stanice[i])).ToList();
            decimal ukupno = 0;
            var delovi = new List<string>();
            int a = 0;
            while (sidra[a] != stanice.Count - 1)
            {
                Tuple<int, int, string> deo = null;
                for (int b = a + 1; b < sidra.Count && deo == null; b++)
                {
                    int i = sidra[a], j = sidra[b];
                    Tuple<int, string> km = DeoRute(kom, stanice[i], stanice[j], kmOd[j] - kmOd[i]);
                    if (km != null) deo = Tuple.Create(b, km.Item1, km.Item2);
                }
                if (deo == null)
                    return new KmKomercijalno
                    {
                        Razlog = KmKomercijalno.RazlogNijePovezana,
                        Detalj = "deo rute od " + naziv(stanice[sidra[a]]) + " nema tarifni km ni do jedne sledeće stanice sa DIUM ili ST 34 km"
                    };
                ukupno += deo.Item2;
                delovi.Add(naziv(stanice[sidra[a]]) + " – " + naziv(stanice[sidra[deo.Item1]]) + " " + deo.Item2 + " (" + deo.Item3 + ")");
                a = deo.Item1;
            }
            return new KmKomercijalno
            {
                Km = ukupno,
                Izvor = KmKomercijalno.IzvorPoRuti,
                Detalj = "po izabranoj ruti, " + delovi.Count + (delovi.Count == 1 ? " deo" : " delova") + ": " + string.Join("; ", delovi)
            };
        }

        private static bool UDrzaviBezDium(KomercijalnaRastojanja kom, int od, DeonicaRute d)
        {
            return kom.StaniceBezDium.Contains(od) || kom.StaniceBezDium.Contains(d.DoID);
        }

        private static bool ImaDeoBezDium(KomercijalnaRastojanja kom, int od, List<DeonicaRute> ruta)
        {
            if (kom.StaniceBezDium.Count == 0 || ruta == null) return false;
            int pre = od;
            foreach (DeonicaRute d in ruta)
            {
                if (UDrzaviBezDium(kom, pre, d)) return true;
                pre = d.DoID;
            }
            return false;
        }

        // Ruta sa delom u Crnoj Gori (odluka korisnika 04.12.2026, crnogorskog DIUM nema): deo u Srbiji po DIUM do granične tačke
        // (Vrbnica gr. je granica DIUM „Prijepolje teretna granica“), deo u CG po tarifnim km iz ST 34 (OP_052; zbir po deonicama,
        // zaokružen na ceo km), i to se sabira. Deonica CG bez tarifnog km (pre OP_052) ide po mrežnom km.
        // srbija(od, do, deonice) računa deo u Srbiji; bez njegovog km ruta nema komercijalni km.
        private static KmKomercijalno SaDelomBezDium(KomercijalnaRastojanja kom, int od, List<DeonicaRute> ruta, Func<int, int, List<DeonicaRute>, KmKomercijalno> srbija)
        {
            decimal kmCg = 0, kmCgTarifa = 0;
            var srb = new List<KmKomercijalno>();
            var delovi = new List<string>();
            int i = 0, pocetak = od;
            while (i < ruta.Count)
            {
                bool cg = UDrzaviBezDium(kom, pocetak, ruta[i]);
                var deo = new List<DeonicaRute>();
                int kraj = pocetak;
                while (i < ruta.Count && UDrzaviBezDium(kom, kraj, ruta[i]) == cg) { deo.Add(ruta[i]); kraj = ruta[i].DoID; i++; }
                if (cg)
                {
                    decimal tarifa = 0, mreza = 0, t;
                    foreach (DeonicaRute d in deo)
                        if (kom.TarifaVezeCG.TryGetValue(d.VezaID, out t)) tarifa += t; else mreza += d.Km;
                    tarifa = Math.Round(tarifa, 0, MidpointRounding.AwayFromZero);
                    kmCgTarifa += tarifa;
                    kmCg += mreza;
                    if (mreza == 0)
                        delovi.Add("Crna Gora " + tarifa.ToString("N0") + " km tarifno (ST 34)");
                    else if (tarifa == 0)
                        delovi.Add("Crna Gora " + mreza.ToString("N1") + " km po mreži");
                    else
                        delovi.Add("Crna Gora " + tarifa.ToString("N0") + " km tarifno (ST 34) + " + mreza.ToString("N1") + " km po mreži");
                }
                else
                {
                    KmKomercijalno s = srbija(pocetak, kraj, deo);
                    if (!s.Km.HasValue)
                        return new KmKomercijalno { Razlog = s.Razlog, Detalj = "deo rute u Srbiji nema komercijalni km: " + s.Detalj };
                    srb.Add(s);
                    delovi.Add("Srbija " + s.Tekst + " km (" + s.IzvorOpis + (s.Detalj != null ? ", " + s.Detalj : "") + ")");
                }
                pocetak = kraj;
            }
            KmKomercijalno slabiji = srb.OrderBy(s => KmKomercijalno.Pouzdanost(s.Izvor)).FirstOrDefault();
            // Tarifni km CG su iz ST 34 (izvor STP34); za stavku važi slabiji od izvora Srbije i STP34.
            string izvor = slabiji == null ? null : slabiji.Izvor;
            if (kmCgTarifa > 0 && (izvor == null || KmKomercijalno.Pouzdanost(KmKomercijalno.IzvorStp34) < KmKomercijalno.Pouzdanost(izvor)))
                izvor = KmKomercijalno.IzvorStp34;
            bool najbliza = slabiji != null && izvor == slabiji.Izvor;
            return new KmKomercijalno
            {
                Km = srb.Sum(s => s.Km.Value) + kmCgTarifa + Math.Round(kmCg, 1, MidpointRounding.AwayFromZero),
                Izvor = izvor,
                NajblizaNaziv = najbliza ? slabiji.NajblizaNaziv : null,
                NajblizaKm = najbliza ? slabiji.NajblizaKm : null,
                KmBezDium = Math.Round(kmCg, 1, MidpointRounding.AwayFromZero),
                Detalj = string.Join("; ", delovi) + (kmCg > 0 ? " (crnogorskog DIUM nema)" : " (Crna Gora po ST 34, pruga 14)")
            };
        }

        // Tarifni km jednog dela rute (pravila 1–4 iz KomercijalnoPoRuti) ili null.
        private static Tuple<int, string> DeoRute(KomercijalnaRastojanja kom, int a, int b, decimal mreza)
        {
            string ga, gb;
            kom.GranicaStanice.TryGetValue(a, out ga);
            kom.GranicaStanice.TryGetValue(b, out gb);
            int? km;
            if (ga != null && gb != null)
                return kom.Tranzit.TryGetValue(KomercijalnaRastojanja.KljucTranzita(ga, gb), out km) && km.HasValue ? Tuple.Create(km.Value, "DIUM tranzit") : null;
            List<Tuple<string, int, string>> pa, pb;
            if (kom.PolozajST34.TryGetValue(a, out pa) && kom.PolozajST34.TryGetValue(b, out pb))
            {
                var par = (from x in pa from y in pb where x.Item1 == y.Item1 select Math.Abs(x.Item2 - y.Item2)).OrderBy(d => d).Cast<int?>().FirstOrDefault();
                if (par.HasValue) return Tuple.Create(par.Value, "ST 34");
            }
            if (ga != null || gb != null)
            {
                string g = ga ?? gb;
                int s = ga != null ? b : a;
                int v;
                if (kom.DoGranica(s).TryGetValue(g, out v) && mreza > 0 && v >= mreza * 0.7m && v <= mreza * 2.5m) return Tuple.Create(v, "DIUM");
                return null;
            }
            Dictionary<string, int> da = kom.DoGranica(a), db = kom.DoGranica(b);
            decimal dozvoljeno = Math.Max(2m, mreza * 0.15m);
            var najbolja = da.Keys.Where(db.ContainsKey)
                .Select(g => new { g, razlika = Math.Abs(da[g] - db[g]) })
                .Where(x => Math.Abs(x.razlika - mreza) <= dozvoljeno)
                .OrderBy(x => Math.Abs(x.razlika - mreza)).FirstOrDefault();
            return najbolja == null ? null : Tuple.Create(najbolja.razlika, "DIUM do " + kom.NazivGranice[najbolja.g]);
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
            if (graf != null && (kom.StaniceBezDium.Contains(a) || kom.StaniceBezDium.Contains(b)))
            {
                List<DeonicaRute> ruta = graf.Najkraca(a, b);
                if (ruta != null) return SaDelomBezDium(kom, a, ruta, (x, y, deo) => Komercijalno(kom, x, y, graf));
            }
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
