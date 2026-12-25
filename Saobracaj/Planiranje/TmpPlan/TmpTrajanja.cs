using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Jedan red dbo.RadniNalogTrase, stanice prevedene u OP_Stanice.ID.
    internal sealed class PrevozIstorije
    {
        internal string Trasa;
        internal int OdID;
        internal int DoID;
        internal bool Rezi;
        internal DateTime? Polazak;
        internal DateTime? Dolazak;
        internal double Minuta { get { return (Dolazak.Value - Polazak.Value).TotalMinutes; } }
    }

    // Izračunat prosek (planiranje.tmpPlanVremeVoznje2). Vrsta TRASA i PAR: minuta; PRUGA: km/h; KOEF: istorija / računato (PrugaID 0 = cela mreža).
    internal sealed class VremeVoznje
    {
        internal string Vrsta;
        internal string Trasa = "";
        internal int OdID;
        internal int DoID;
        internal int PrugaID;
        internal bool Rezi;
        internal decimal Vrednost;
        internal int Koriscenih;
        internal int Izbacenih;
        internal int Nivo { get { return Vrsta == "TRASA" ? 1 : Vrsta == "PAR" ? 2 : 4; } }
    }

    // Trajanje vožnje (dorada v2): prosek poslednjih 10 ispravnih prevoza bez ekstrema (nivoi 1–3), a nikad kraće od računatog vremena iz
    // brzine, dužine i mase. Bez istorije: reži = računato × koeficijent pruge, voz = prosečna brzina na pruzi (na istoriji manje greši od koeficijenta).
    internal sealed class TmpTrajanja
    {
        private const double NajmanjaBrzina = 5, NajvecaBrzina = 120;
        private static readonly DateTime PrazanDatum = new DateTime(1901, 1, 1);
        // Istorija para stanica važi za rutu samo kad ruta između njih nije obilazak.
        private const decimal NajveciObilazak = 1.15m;

        private readonly Dictionary<string, VremeVoznje> vremena = new Dictionary<string, VremeVoznje>();
        private readonly TmpParametri p;
        private readonly Func<int, int, decimal?> kmMreze;
        private const decimal RelacijaZaProveruKm = 50;
        private const int NajmanjeZaKoeficijent = 10;

        internal TmpTrajanja(IEnumerable<VremeVoznje> izracunata, TmpParametri parametri, Func<int, int, decimal?> kmPoMrezi)
        {
            foreach (VremeVoznje v in izracunata) vremena[Kljuc(v.Vrsta, v.Trasa, v.OdID, v.DoID, v.PrugaID, v.Rezi)] = v;
            p = parametri;
            kmMreze = kmPoMrezi;
        }

        private static string Kljuc(string vrsta, string trasa, int od, int doS, int pruga, bool rezi)
        {
            return vrsta + "|" + (trasa ?? "").Trim() + "|" + od + "|" + doS + "|" + pruga + "|" + (rezi ? "R" : "V");
        }

        private VremeVoznje Nadji(string vrsta, string trasa, int od, int doS, int pruga, bool rezi)
        {
            VremeVoznje v;
            return vremena.TryGetValue(Kljuc(vrsta, trasa, od, doS, pruga, rezi), out v) ? v : null;
        }

        // Red bez polaska ili dolaska (NULL ili 1900-01-01), sa trajanjem ≤ 0, polaskom u budućnosti ili brzinom van 5–120 km/h ne važi nigde.
        internal static bool Ispravan(PrevozIstorije r, decimal? km, DateTime sada)
        {
            if (!r.Polazak.HasValue || !r.Dolazak.HasValue || r.Polazak.Value < PrazanDatum || r.Dolazak.Value < PrazanDatum) return false;
            if (r.Polazak.Value > sada || r.Dolazak.Value <= r.Polazak.Value) return false;
            if (!km.HasValue || km.Value <= 0) return false;
            double v = (double)km.Value / (r.Minuta / 60);
            return v >= NajmanjaBrzina && v <= NajvecaBrzina;
        }

        // Poslednjih N po polasku; vrednosti koje od medijane odstupaju više od EKSTREM_PCT se izbacuju; null kad ostane premalo.
        internal static decimal? Prosek(IEnumerable<PrevozIstorije> ispravni, Func<PrevozIstorije, double> vrednost, TmpParametri p, out int koriscenih, out int izbacenih)
        {
            List<double> v = ispravni.OrderByDescending(r => r.Polazak.Value).Take(p.BrojPrevoza).Select(vrednost).ToList();
            koriscenih = izbacenih = 0;
            if (v.Count == 0) return null;
            List<double> s = v.OrderBy(x => x).ToList();
            double medijana = s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2;
            List<double> ostaju = v.Where(x => Math.Abs(x - medijana) <= medijana * (double)p.EkstremPct / 100).ToList();
            koriscenih = ostaju.Count;
            izbacenih = v.Count - ostaju.Count;
            return ostaju.Count >= p.MinPrevoza ? (decimal?)Math.Round((decimal)ostaju.Average(), 2) : null;
        }

        // Svi proseci iz istorije (upisuju se u tmpPlanVremeVoznje2, najviše jednom dnevno).
        internal static List<VremeVoznje> Izracunaj(IEnumerable<PrevozIstorije> istorija, TmpParametri p, Func<int, int, decimal?> kmPoMrezi, PlanKontekst k, DateTime sada, Func<int, int, double?> racunato = null)
        {
            var ispravni = istorija.Where(r => r.OdID != r.DoID && Ispravan(r, kmPoMrezi(r.OdID, r.DoID), sada)).ToList();
            // Stajanja upisana kao vožnja: na dužim relacijama red ne važi kad traje višestruko duže od računatog vremena.
            if (racunato != null) ispravni = ispravni.Where(r => kmPoMrezi(r.OdID, r.DoID).Value < RelacijaZaProveruKm || !(r.Minuta > (racunato(r.OdID, r.DoID) ?? double.MaxValue) * (r.Rezi ? p.MaxOdnosRezi : p.MaxOdnosVoz))).ToList();
            var rez = new List<VremeVoznje>();
            Action<string, IEnumerable<PrevozIstorije>, Func<PrevozIstorije, double>, Action<VremeVoznje>> dodaj = (vrsta, redovi, vrednost, postavi) =>
            {
                int n, izb;
                decimal? pr = Prosek(redovi, vrednost, p, out n, out izb);
                if (!pr.HasValue) return;
                var v = new VremeVoznje { Vrsta = vrsta, Vrednost = pr.Value, Koriscenih = n, Izbacenih = izb };
                postavi(v);
                rez.Add(v);
            };
            foreach (var g in ispravni.Where(r => !string.IsNullOrWhiteSpace(r.Trasa)).GroupBy(r => new { T = r.Trasa.Trim(), r.OdID, r.DoID, r.Rezi }))
                dodaj("TRASA", g, r => r.Minuta, v => { v.Trasa = g.Key.T; v.OdID = g.Key.OdID; v.DoID = g.Key.DoID; v.Rezi = g.Key.Rezi; });
            foreach (var g in ispravni.GroupBy(r => new { r.OdID, r.DoID, r.Rezi }))
                dodaj("PAR", g, r => r.Minuta, v => { v.OdID = g.Key.OdID; v.DoID = g.Key.DoID; v.Rezi = g.Key.Rezi; });
            // Brzina na pruzi: prevozi čije su obe stanice na toj pruzi.
            var prugeStanice = k.MestaPruga.GroupBy(m => m.StanicaID).ToDictionary(g => g.Key, g => g.Select(m => m.PrugaID).Distinct().ToList());
            var poPruzi = new Dictionary<string, List<PrevozIstorije>>();
            foreach (PrevozIstorije r in ispravni)
            {
                List<int> a, b;
                if (!prugeStanice.TryGetValue(r.OdID, out a) || !prugeStanice.TryGetValue(r.DoID, out b)) continue;
                foreach (int pruga in a.Intersect(b))
                {
                    string kljuc = pruga + "|" + (r.Rezi ? 1 : 0);
                    List<PrevozIstorije> l;
                    if (!poPruzi.TryGetValue(kljuc, out l)) poPruzi[kljuc] = l = new List<PrevozIstorije>();
                    l.Add(r);
                }
            }
            foreach (KeyValuePair<string, List<PrevozIstorije>> g in poPruzi)
            {
                string[] d = g.Key.Split('|');
                dodaj("PRUGA", g.Value, r => (double)kmPoMrezi(r.OdID, r.DoID).Value / (r.Minuta / 60), v => { v.PrugaID = int.Parse(d[0]); v.Rezi = d[1] == "1"; });
            }
            if (racunato == null) return rez;
            // Koeficijent istorija / računato: medijana po pruzi (bar 10 vožnji) i za celu mrežu.
            Action<int, bool, IEnumerable<PrevozIstorije>> koef = (pruga, rezi, redovi) =>
            {
                List<double> l = redovi.Select(r => r.Minuta / (racunato(r.OdID, r.DoID) ?? double.NaN)).Where(x => !double.IsNaN(x) && x > 0).OrderBy(x => x).ToList();
                if (l.Count < NajmanjeZaKoeficijent) return;
                double m = l.Count % 2 == 1 ? l[l.Count / 2] : (l[l.Count / 2 - 1] + l[l.Count / 2]) / 2;
                rez.Add(new VremeVoznje { Vrsta = "KOEF", PrugaID = pruga, Rezi = rezi, Vrednost = Math.Round((decimal)m, 2), Koriscenih = l.Count });
            };
            foreach (KeyValuePair<string, List<PrevozIstorije>> g in poPruzi) { string[] d = g.Key.Split('|'); koef(int.Parse(d[0]), d[1] == "1", g.Value); }
            foreach (bool rezi in new[] { false, true }) koef(0, rezi, ispravni.Where(r => r.Rezi == rezi));
            return rez;
        }

        private sealed class Korak
        {
            internal double Cena = double.MaxValue;
            internal double Min;
            internal int Od;
            internal VremeVoznje Istorija;
            internal int Nivo;
            internal decimal Km;
        }

        internal TrajanjeVoznje Racunaj(IList<DeonicaRute> deonice, IList<DeoPuta> delovi, bool rezi, IList<double> minuta = null)
        {
            return Iz(Osnova(deonice, delovi, rezi), minuta);
        }

        // Trajanje za voz čija je najkraća vožnja po deonicama data (brzina iz mase, uspona i Vmax-a).
        internal TrajanjeVoznje Iz(OsnovaTrajanja o, IList<double> minuta)
        {
            if (o.Opis == "ista stanica") return new TrajanjeVoznje { Minuta = 0, Nivo = 5, Opis = o.Opis };
            double racunato = minuta == null ? 0 : minuta.Sum() + p.DodatakPolazakMin, t = o.IstorijaMin;
            foreach (Tuple<int, double, double> b in o.Bez) t += b.Item2 > 0 && minuta != null ? minuta[b.Item1] * b.Item2 : b.Item3;
            // Cela vožnja bez istorije: koeficijent važi i za dodatak za polazak i zaustavljanje.
            if (o.Koeficijent && o.IstorijaMin == 0 && o.Bez.Count > 0) t += p.DodatakPolazakMin * o.Bez.Average(b => b.Item2);
            var r = new TrajanjeVoznje { Minuta = Math.Max(1, (int)Math.Round(Math.Max(t, racunato))), Nivo = o.Nivo, Uzoraka = o.Uzoraka, Izbaceno = o.Izbaceno, Opis = o.Opis, Racunato = (int)Math.Round(racunato) };
            if (minuta != null) r.Opis = (racunato > t + 0.5 ? "računato (teži voz ili sporija pruga od proseka: " + TmpTekst.Trajanje(Math.Max(1, (int)Math.Round(t))) + ", " + o.Opis + ")" : o.Opis) + "; računato " + TmpTekst.Trajanje(r.Racunato);
            return r;
        }

        internal OsnovaTrajanja Osnova(IList<DeonicaRute> deonice, IList<DeoPuta> delovi, bool rezi)
        {
            if (deonice.Count == 0) return new OsnovaTrajanja { Opis = "ista stanica" };
            int n = deonice.Count;
            var mesta = new int[n + 1];
            var km = new decimal[n + 1];
            mesta[0] = deonice[0].OdID;
            for (int i = 0; i < n; i++) { mesta[i + 1] = deonice[i].DoID; km[i + 1] = km[i] + deonice[i].Km; }
            string vrsta = rezi ? "reži" : "voz";
            // 1. ista trasa i isti par stanica
            if (delovi != null && delovi.Count == 1 && !delovi[0].BezTrase)
            {
                VremeVoznje t = Nadji("TRASA", delovi[0].TrasaBroj, mesta[0], mesta[n], 0, rezi);
                if (t != null) return IzIstorije(t, 1, rezi, "trasa " + delovi[0].TrasaBroj + ", isti par stanica");
            }
            // 2. isti par stanica
            VremeVoznje par = Nadji("PAR", "", mesta[0], mesta[n], 0, rezi);
            if (par != null && NijeObilazak(mesta[0], mesta[n], km[n])) return IzIstorije(par, 2, rezi, "isti par stanica, sve trase (" + vrsta + ")");

            // 3–5. deo po deo: istorija između stanica rute, pa brzina na pruzi, pa parametar.
            var trasaNa = new string[n];
            if (delovi != null)
                foreach (DeoPuta d in delovi.Where(x => !x.BezTrase))
                {
                    int a = Array.IndexOf(mesta, d.OdID), b = Array.IndexOf(mesta, d.DoID);
                    for (int i = Math.Max(0, a); a >= 0 && i < b; i++) trasaNa[i] = d.TrasaBroj;
                }
            var korak = new Korak[n + 1];
            korak[0] = new Korak { Cena = 0 };
            for (int j = 1; j <= n; j++) korak[j] = new Korak();
            decimal param = rezi ? p.BrzinaRezi : p.BrzinaVoz;
            for (int i = 0; i < n; i++)
            {
                if (korak[i].Cena == double.MaxValue) continue;
                // Deonica bez istorije: skupa, da se bira samo kad istorije nema.
                VremeVoznje pr = deonice[i].PrugaID.HasValue ? Nadji("PRUGA", "", 0, 0, deonice[i].PrugaID.Value, rezi) : null;
                decimal brzina = pr != null ? pr.Vrednost : param;
                Probaj(korak, i, i + 1, 1000 * (double)deonice[i].Km + 1, (double)(deonice[i].Km / brzina * 60), pr, pr != null ? 4 : 5, deonice[i].Km);
                for (int j = i + 1; j <= n; j++)
                {
                    VremeVoznje v = null;
                    string t = trasaNa[i];
                    if (t != null && trasaNa[j - 1] == t) v = Nadji("TRASA", t, mesta[i], mesta[j], 0, rezi);
                    if (v == null) v = Nadji("PAR", "", mesta[i], mesta[j], 0, rezi);
                    if (v != null && NijeObilazak(mesta[i], mesta[j], km[j] - km[i])) Probaj(korak, i, j, 1, (double)v.Vrednost, v, 3, km[j] - km[i]);
                }
            }
            var put = new List<Korak>();
            var o = new OsnovaTrajanja { Rezi = rezi };
            VremeVoznje mrezaK = Nadji("KOEF", "", 0, 0, 0, rezi);
            double kmKoef = 0;
            for (int j = n; j > 0; j = korak[j].Od)
            {
                put.Add(korak[j]);
                if (korak[j].Nivo == 3) { o.IstorijaMin += korak[j].Min; continue; }
                int i = korak[j].Od;
                // Reži: koeficijent pruge (ili mreže); voz: brzina na pruzi, a koeficijent mreže samo kad pruga nema istoriju.
                VremeVoznje ko = rezi || korak[j].Nivo == 5 ? (deonice[i].PrugaID.HasValue ? Nadji("KOEF", "", 0, 0, deonice[i].PrugaID.Value, rezi) : null) ?? mrezaK : null;
                if (ko != null) { korak[j].Nivo = 4; korak[j].Istorija = null; kmKoef += (double)deonice[i].Km; o.Koeficijent = true; }
                o.Bez.Add(Tuple.Create(i, ko == null ? 0 : (double)ko.Vrednost, korak[j].Min));
            }
            // Koeficijent se meša sa brzinom na pruzi samo po deonicama; dodatak za polazak ide kad je cela vožnja po koeficijentu.
            o.Koeficijent = o.Koeficijent && o.Bez.All(b => b.Item2 > 0);
            decimal k3 = put.Where(x => x.Nivo == 3).Sum(x => x.Km), k4 = put.Where(x => x.Nivo == 4).Sum(x => x.Km), k5 = put.Where(x => x.Nivo == 5).Sum(x => x.Km);
            int nivo = k4 + k5 == 0 ? 3 : k5 > k4 ? 5 : 4;
            if (nivo == 5 && k3 > k4 + k5) nivo = 4;
            var opis = new List<string>();
            var ist = put.Where(x => x.Istorija != null).Select(x => x.Istorija).Distinct().ToList();
            if (k3 > 0) opis.Add("istorija (" + put.Where(x => x.Nivo == 3).Select(x => x.Istorija).Distinct().Sum(x => x.Koriscenih) + " vožnji) po deonicama, " + k3.ToString("0.#") + " km");
            if (kmKoef > 0) opis.Add("računato × koeficijent (" + kmKoef.ToString("0.#") + " km)");
            if ((double)k4 > kmKoef + 0.05) opis.Add("istorija: brzina na pruzi (" + ((double)k4 - kmKoef).ToString("0.#") + " km)");
            if (k5 > 0) opis.Add(param.ToString("0") + " km/h iz parametra (" + k5.ToString("0.#") + " km)");
            o.Nivo = nivo;
            o.Uzoraka = ist.Sum(x => x.Koriscenih);
            o.Izbaceno = ist.Sum(x => x.Izbacenih);
            o.Opis = string.Join(" + ", opis);
            return o;
        }

        private static void Probaj(Korak[] korak, int i, int j, double cena, double min, VremeVoznje v, int nivo, decimal km)
        {
            double c = korak[i].Cena + cena;
            if (c >= korak[j].Cena) return;
            korak[j] = new Korak { Cena = c, Min = min, Od = i, Istorija = v, Nivo = nivo, Km = km };
        }

        private bool NijeObilazak(int od, int doS, decimal km)
        {
            decimal? n = kmMreze(od, doS);
            return !n.HasValue || km <= n.Value * NajveciObilazak + 2;
        }

        private static OsnovaTrajanja IzIstorije(VremeVoznje v, int nivo, bool rezi, string opis)
        {
            return new OsnovaTrajanja { IstorijaMin = (double)v.Vrednost, Nivo = nivo, Uzoraka = v.Koriscenih, Izbaceno = v.Izbacenih, Rezi = rezi, Opis = "istorija (" + v.Koriscenih + " vožnji): " + opis };
        }
    }
}
