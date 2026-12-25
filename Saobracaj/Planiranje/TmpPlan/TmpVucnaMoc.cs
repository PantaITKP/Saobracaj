using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    internal sealed class MasaNaRuti
    {
        // Najveća masa koju lokomotive smeju da vuku na celoj ruti (na najmanjoj brzini iz tablice); null = nije proverena (serija bez tablice).
        internal decimal? DozvoljenaT;
        internal bool BezTablice;
        internal DeonicaRute Ogranicava;
        internal decimal Uspon;
        internal decimal Brzina;            // brzina na kojoj važi DozvoljenaT
        // Vožnja sa zadatom masom: najkraće vreme po deonicama i deonica na kojoj je voz najsporiji.
        internal double[] Minuta;
        internal DeonicaRute Najsporija;
        internal decimal NajsporijiUspon;
        internal decimal NajmanjaBrzina;
        internal bool ZbogMase;             // najmanja brzina je iz tablice, a ne Vmax
        internal List<string> Upozorenja = new List<string>();

        internal bool Moze(decimal masa) { return BezTablice || (DozvoljenaT.HasValue && masa <= DozvoljenaT.Value); }
    }

    // Vučna moć po deonici. Vmax je gornja granica: voz sme i sporije, pa je masa dozvoljena ako postoji brzina iz tablice (od najmanje
    // kolone reda naviše) na kojoj je lokomotive vuku. Brzina = najmanje od Vmax-a deonice, serije i teretnog voza i brzine iz tablice.
    internal sealed class TmpVucnaMoc
    {
        private readonly Dictionary<int, VezaMreze> veze;
        private readonly Dictionary<string, decimal> prosekPruge = new Dictionary<string, decimal>();
        private readonly TmpParametri p;
        private readonly Func<int, string> naziv;
        private readonly ConcurrentDictionary<string, KeyValuePair<decimal, decimal>[]> redovi = new ConcurrentDictionary<string, KeyValuePair<decimal, decimal>[]>();

        internal TmpVucnaMoc(IEnumerable<VezaMreze> mreza, TmpParametri parametri, Func<int, string> nazivStanice)
        {
            veze = mreza.ToDictionary(v => v.ID);
            p = parametri;
            naziv = nazivStanice;
            foreach (var g in veze.Values.Where(v => v.PrugaID.HasValue && v.MerodavniUspon.HasValue && v.MerodavniPad.HasValue).GroupBy(v => v.PrugaID.Value))
            {
                decimal km = g.Sum(v => Math.Max(v.Km, 0.1m));
                prosekPruge[g.Key + "U"] = Math.Ceiling(g.Sum(v => v.MerodavniUspon.Value * Math.Max(v.Km, 0.1m)) / km);
                prosekPruge[g.Key + "P"] = Math.Ceiling(g.Sum(v => v.MerodavniPad.Value * Math.Max(v.Km, 0.1m)) / km);
            }
        }

        // Uspon u smeru vožnje: od A ka B je uspon, a od B ka A pad iz registra. Bez podatka: prosek iste pruge i smera, pa parametar.
        internal decimal Uspon(DeonicaRute d, out bool bezPodatka)
        {
            VezaMreze v = veze[d.VezaID];
            bool napred = v.A == d.OdID;
            decimal? u = napred ? v.MerodavniUspon : v.MerodavniPad;
            bezPodatka = !u.HasValue;
            if (u.HasValue) return Math.Max(0, u.Value);
            decimal pr;
            return v.PrugaID.HasValue && prosekPruge.TryGetValue(v.PrugaID.Value + (napred ? "U" : "P"), out pr) ? pr : p.UsponBezPodatka;
        }

        // Najveća dozvoljena brzina bez obzira na masu.
        private decimal Vmax(DeonicaRute d, decimal vmaxSerije, out bool bezVmax)
        {
            VezaMreze v = veze[d.VezaID];
            bezVmax = !v.Vmax.HasValue || v.Vmax.Value <= 0;
            return Math.Min(Math.Min(bezVmax ? p.BrzinaBezVmax : v.Vmax.Value, p.VmaxTeretnog), vmaxSerije);
        }

        // Red tablice za uspon: 0 ‰ iz 7a kad postoji, inače prvi jednak ili veći uspon iz 7b (isto kao TabliceOpterecenjaRepo.Izracunaj).
        private static KeyValuePair<decimal, decimal>[] Red(SerijaLok s, decimal uspon)
        {
            List<TackaTablice> red = uspon == 0 ? s.Tablica.Where(x => x.BrzinaKmh.HasValue && x.TipTablice == "7a" && x.UsponPromil == 0).ToList() : new List<TackaTablice>();
            if (red.Count == 0)
            {
                var b = s.Tablica.Where(x => x.BrzinaKmh.HasValue && x.TipTablice == "7b" && x.UsponPromil >= uspon).ToList();
                if (b.Count > 0) { decimal u = b.Min(x => x.UsponPromil); red = b.Where(x => x.UsponPromil == u).ToList(); }
            }
            return red.OrderBy(x => x.BrzinaKmh.Value).Select(x => new KeyValuePair<decimal, decimal>(x.BrzinaKmh.Value, x.OpterecenjeT)).ToArray();
        }

        private static decimal NaBrzini(KeyValuePair<decimal, decimal>[] red, decimal v)
        {
            for (int i = 1; i < red.Length; i++)
                if (v < red[i].Key) return v <= red[i - 1].Key ? red[i - 1].Value : red[i - 1].Value + (red[i].Value - red[i - 1].Value) * (v - red[i - 1].Key) / (red[i].Key - red[i - 1].Key);
            return red[red.Length - 1].Value;
        }

        // Brzina i masa za jednu lokomotivu ili zbir više njih × faktor, na brzinama koje su u tablicama svih; prazno = nema podatka za taj uspon.
        private KeyValuePair<decimal, decimal>[] Zajedno(IList<SerijaLok> s, decimal uspon)
        {
            string kljuc = string.Join("+", s.Select(x => x.ID)) + "|" + uspon;
            KeyValuePair<decimal, decimal>[] r;
            if (redovi.TryGetValue(kljuc, out r)) return r;
            List<KeyValuePair<decimal, decimal>[]> svi = s.Select(x => Red(x, uspon)).ToList();
            if (svi.Any(x => x.Length == 0)) r = new KeyValuePair<decimal, decimal>[0];
            else if (svi.Count == 1) r = svi[0];
            else
            {
                decimal od = svi.Max(x => x[0].Key), doV = svi.Min(x => x[x.Length - 1].Key);
                r = svi.SelectMany(x => x.Select(q => q.Key)).Where(v => v >= od && v <= doV).Distinct().OrderBy(v => v)
                    .Select(v => new KeyValuePair<decimal, decimal>(v, svi.Sum(x => Math.Floor(NaBrzini(x, v))) * p.FaktorDveLok)).ToArray();
            }
            return redovi[kljuc] = r;
        }

        // Obrnuto čitanje reda: najveća brzina na kojoj je masa dozvoljena; null = ni na najmanjoj koloni.
        internal static decimal? NajvecaBrzina(KeyValuePair<decimal, decimal>[] red, decimal masa)
        {
            for (int i = red.Length - 1; i >= 0; i--)
            {
                if (red[i].Value >= masa) return red[i].Key;
                if (i > 0 && red[i - 1].Value >= masa) return red[i - 1].Key + (red[i].Key - red[i - 1].Key) * (red[i - 1].Value - masa) / (red[i - 1].Value - red[i].Value);
            }
            return null;
        }

        internal MasaNaRuti Dozvoljena(SerijaLok s, IList<DeonicaRute> ruta, decimal? masa = null) { return Dozvoljena(new[] { s }, ruta, masa); }

        internal MasaNaRuti Dozvoljena(IList<SerijaLok> s, IList<DeonicaRute> ruta, decimal? masa = null)
        {
            var r = new MasaNaRuti { BezTablice = s.Any(x => !x.ImaTablicu) };
            foreach (SerijaLok x in s.GroupBy(q => q.ID).Select(g => g.First()))
            {
                foreach (string n in x.Nedostaje().Where(q => q != "tablica opterećenja")) r.Upozorenja.Add("Serija " + x.Oznaka + ": nije upisano „" + n + "“.");
                if (!x.ImaTablicu) r.Upozorenja.Add("Masa nije proverena: serija " + x.Oznaka + " nema tablicu opterećenja.");
                else if (x.StatusTablice == "Procena" || x.StatusTablice == "Privremeno") r.Upozorenja.Add("Tablica opterećenja serije " + x.Oznaka + " je „" + x.StatusTablice + "“.");
            }
            decimal vmaxSerije = s.Where(x => x.VmaxKmh > 0).Select(x => x.VmaxKmh.Value).DefaultIfEmpty(decimal.MaxValue).Min(), kmBezVmax = 0, kmBezUspona = 0;
            if (masa.HasValue) r.Minuta = new double[ruta.Count];
            if (ruta.Count == 0 && !r.BezTablice) r.DozvoljenaT = decimal.MaxValue;
            for (int i = 0; i < ruta.Count; i++)
            {
                DeonicaRute d = ruta[i];
                bool bezU, bezV;
                decimal u = Uspon(d, out bezU), v = Vmax(d, vmaxSerije, out bezV);
                if (bezU) kmBezUspona += d.Km;
                if (bezV) kmBezVmax += d.Km;
                KeyValuePair<decimal, decimal>[] red = r.BezTablice ? null : Zajedno(s, u);
                if (red != null)
                {
                    KeyValuePair<decimal, decimal> naj = red.OrderByDescending(x => x.Value).ThenBy(x => x.Key).FirstOrDefault();
                    if (!r.DozvoljenaT.HasValue || naj.Value < r.DozvoljenaT.Value) { r.DozvoljenaT = naj.Value; r.Ogranicava = d; r.Uspon = u; r.Brzina = naj.Key; }
                }
                if (!masa.HasValue) continue;
                decimal? t = red == null ? (decimal?)null : NajvecaBrzina(red, masa.Value);
                bool sporije = t.HasValue && t.Value < v;
                if (sporije) v = t.Value;
                r.Minuta[i] = (double)(d.Km / Math.Max(v, 1) * 60);
                if (r.Najsporija == null || v < r.NajmanjaBrzina) { r.Najsporija = d; r.NajmanjaBrzina = v; r.NajsporijiUspon = u; r.ZbogMase = sporije; }
            }
            if (kmBezVmax > 0) r.Upozorenja.Add("Vmax nije upisan na " + kmBezVmax.ToString("0.#") + " km (računato " + p.BrzinaBezVmax.ToString("0") + " km/h).");
            if (kmBezUspona > 0) r.Upozorenja.Add("Uspon nije upisan na " + kmBezUspona.ToString("0.#") + " km (računat prosek pruge ili " + p.UsponBezPodatka.ToString("0.#") + " ‰).");
            if (masa.HasValue && r.Najsporija != null && r.Moze(masa.Value) && r.NajmanjaBrzina < p.MinBrzinaUpozorenje)
                r.Upozorenja.Add("Mala brzina: " + Deonica(r.Najsporija) + ", uspon " + r.NajsporijiUspon.ToString("0.#") + " ‰, " + (r.ZbogMase ? masa.Value.ToString("0") + " t sme najviše " : "Vmax ") + r.NajmanjaBrzina.ToString("0") + " km/h.");
            return r;
        }

        private string Deonica(DeonicaRute d) { return naziv(d.OdID) + " – " + naziv(d.DoID); }

        // Masa, brzina i deonica koja ograničava, za oblačić i „Problemi“. „m“ mora biti izračunat sa istom masom.
        internal string Opis(IList<SerijaLok> s, MasaNaRuti m, decimal masa)
        {
            string ko = string.Join(" + ", s.Select(x => x.Oznaka)), t = "";
            string brzina = m.Najsporija == null ? "" : "najsporije " + Deonica(m.Najsporija) + ": " + m.NajsporijiUspon.ToString("0.#") + " ‰, " + m.NajmanjaBrzina.ToString("0") + " km/h" + (m.ZbogMase ? " zbog mase" : " (Vmax)");
            if (m.BezTablice) return "Masa nije proverena (serija " + string.Join(", ", s.Where(x => !x.ImaTablicu).Select(x => x.Oznaka).Distinct()) + " bez tablice)" + (brzina.Length > 0 ? "; " + brzina : "") + ".";
            if (m.Ogranicava == null) return "";
            if (m.DozvoljenaT == 0) return ko + ": tablica nema podatak za uspon " + m.Uspon.ToString("0.#") + " ‰ (" + Deonica(m.Ogranicava) + ").";
            t = ko + ": dozvoljeno " + m.DozvoljenaT.Value.ToString("0") + " t" + (s.Count > 1 ? " (zbir × " + p.FaktorDveLok.ToString("0.##") + ")" : "") + ", ograničava " + Deonica(m.Ogranicava) + " (" + m.Uspon.ToString("0.#") + " ‰, " + m.Brzina.ToString("0") + " km/h)";
            return t + (m.Moze(masa) ? (brzina.Length > 0 ? "; sa " + masa.ToString("0") + " t " + brzina : "") : "; " + masa.ToString("0") + " t ne može ni na najmanjoj brzini iz tablice") + ".";
        }
    }
}
