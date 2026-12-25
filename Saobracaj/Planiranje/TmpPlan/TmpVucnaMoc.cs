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
        // Najmanja dozvoljena masa po deonicama; null = nije proverena (serija bez tablice).
        internal decimal? DozvoljenaT;
        internal bool BezTablice;
        internal DeonicaRute Ogranicava;
        internal decimal Uspon;
        internal decimal Brzina;
        internal bool DoBrzine;             // tablica daje vrednost samo do manje brzine
        internal List<string> Upozorenja = new List<string>();

        internal bool Moze(decimal masa) { return BezTablice || (DozvoljenaT.HasValue && masa <= DozvoljenaT.Value); }
    }

    // Vučna moć po deonici (odeljak 5.4): merodavni uspon u smeru vožnje i Vmax deonice, ograničen Vmax-om serije.
    internal sealed class TmpVucnaMoc
    {
        private readonly Dictionary<int, VezaMreze> veze;
        private readonly Dictionary<string, decimal> prosekPruge = new Dictionary<string, decimal>();
        private readonly TmpParametri p;
        private readonly Func<int, string> naziv;
        private readonly ConcurrentDictionary<string, KeyValuePair<int?, decimal>> kes = new ConcurrentDictionary<string, KeyValuePair<int?, decimal>>();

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

        internal decimal Brzina(DeonicaRute d, SerijaLok s, out bool bezVmax)
        {
            VezaMreze v = veze[d.VezaID];
            bezVmax = !v.Vmax.HasValue || v.Vmax.Value <= 0;
            decimal b = bezVmax ? p.BrzinaBezVmax : v.Vmax.Value;
            return s.VmaxKmh.HasValue && s.VmaxKmh.Value > 0 ? Math.Min(b, s.VmaxKmh.Value) : b;
        }

        // Vrednost iz tablice; kad za traženu brzinu nema vrednosti, najveća brzina za koju je ima na tom usponu.
        private KeyValuePair<int?, decimal> IzTablice(SerijaLok s, decimal uspon, decimal brzina)
        {
            string kljuc = s.ID + "|" + uspon + "|" + brzina;
            KeyValuePair<int?, decimal> r;
            if (kes.TryGetValue(kljuc, out r)) return r;
            int? v = TabliceOpterecenjaRepo.Izracunaj(s.Tablica, uspon, brzina);
            decimal b = brzina;
            if (!v.HasValue)
                foreach (decimal x in s.Tablica.Where(t => t.BrzinaKmh.HasValue && t.BrzinaKmh.Value < brzina).Select(t => t.BrzinaKmh.Value).Distinct().OrderByDescending(t => t))
                {
                    v = TabliceOpterecenjaRepo.Izracunaj(s.Tablica, uspon, x);
                    if (v.HasValue) { b = x; break; }
                }
            return kes[kljuc] = new KeyValuePair<int?, decimal>(v, b);
        }

        internal MasaNaRuti Dozvoljena(SerijaLok s, IList<DeonicaRute> ruta, decimal? stalnaBrzina = null)
        {
            var r = new MasaNaRuti { BezTablice = !s.ImaTablicu };
            foreach (string n in s.Nedostaje().Where(x => x != "tablica opterećenja")) r.Upozorenja.Add("Serija " + s.Oznaka + ": nije upisano „" + n + "“.");
            if (r.BezTablice)
            {
                r.Upozorenja.Add("Masa nije proverena: serija " + s.Oznaka + " nema tablicu opterećenja.");
                return r;
            }
            if (s.StatusTablice == "Procena" || s.StatusTablice == "Privremeno") r.Upozorenja.Add("Tablica opterećenja serije " + s.Oznaka + " je „" + s.StatusTablice + "“.");
            decimal kmBezVmax = 0, kmBezUspona = 0;
            foreach (DeonicaRute d in ruta)
            {
                bool bezU, bezV;
                decimal u = Uspon(d, out bezU), v = Brzina(d, s, out bezV);
                if (stalnaBrzina.HasValue) v = Math.Min(v, stalnaBrzina.Value);
                if (bezU) kmBezUspona += d.Km;
                if (bezV) kmBezVmax += d.Km;
                KeyValuePair<int?, decimal> t = IzTablice(s, u, v);
                decimal dozvoljeno = t.Key ?? 0;
                if (r.DozvoljenaT.HasValue && dozvoljeno >= r.DozvoljenaT.Value) continue;
                r.DozvoljenaT = dozvoljeno;
                r.Ogranicava = d;
                r.Uspon = u;
                r.Brzina = t.Value;
                r.DoBrzine = t.Value < v;
            }
            if (ruta.Count == 0) r.DozvoljenaT = decimal.MaxValue;
            if (kmBezVmax > 0) r.Upozorenja.Add("Vmax nije upisan na " + kmBezVmax.ToString("0.#") + " km (računato " + p.BrzinaBezVmax.ToString("0") + " km/h).");
            if (kmBezUspona > 0) r.Upozorenja.Add("Uspon nije upisan na " + kmBezUspona.ToString("0.#") + " km (računat prosek pruge ili " + p.UsponBezPodatka.ToString("0.#") + " ‰).");
            return r;
        }

        // Najveća brzina kojom bi ista lokomotiva smela da vuče masu na celoj ruti (samo podatak za oblačić).
        internal decimal? NajvecaBrzina(SerijaLok s, IList<DeonicaRute> ruta, decimal masa)
        {
            if (!s.ImaTablicu) return null;
            for (decimal v = Math.Floor((s.VmaxKmh ?? 120) / 5) * 5; v >= 5; v -= 5)
                if (Dozvoljena(s, ruta, v).Moze(masa)) return v;
            return null;
        }

        internal string Opis(SerijaLok s, MasaNaRuti m, IList<DeonicaRute> ruta, decimal masa)
        {
            if (m.BezTablice) return "Masa nije proverena (serija " + s.Oznaka + " bez tablice).";
            if (m.Ogranicava == null) return "";
            string t = s.Oznaka + ": dozvoljeno " + (m.DozvoljenaT ?? 0).ToString("0") + " t, ograničava " + naziv(m.Ogranicava.OdID) + " – " + naziv(m.Ogranicava.DoID)
                + " (" + m.Uspon.ToString("0.#") + " ‰, " + m.Brzina.ToString("0") + " km/h" + (m.DoBrzine ? ", tablica do " + m.Brzina.ToString("0") + " km/h" : "") + ")";
            if (!m.Moze(masa))
            {
                decimal? v = NajvecaBrzina(s, ruta, masa);
                t += v.HasValue ? "; " + masa.ToString("0") + " t bi smela da vuče do " + v.Value.ToString("0") + " km/h" : "; " + masa.ToString("0") + " t ne može ni pri 5 km/h";
            }
            return t + ".";
        }
    }
}
