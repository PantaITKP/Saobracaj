using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Saobracaj.Planiranje.Pravila
{
    // Prijava / odjava smene (dbo.ZaposleniPrijava: DatumPrijave, DatumOdjave; otvorena prijava nema odjavu).
    internal sealed class PrijavaSmene
    {
        internal int DeSifra;
        internal DateTime Prijava;
        internal DateTime? Odjava;
    }

    // Prekršaj pravila odmora (017): pri prijavi u Prijava radnik je u poslednjih 24 h radio SatiRada (≥ praga), a od poslednje odjave
    // je prošlo SatiOdmora (< najmanjeg odmora).
    internal sealed class PrekrsajOdmora
    {
        internal int DeSifra;
        internal DateTime Prijava;
        internal DateTime PoslednjaOdjava;
        internal double SatiRada;
        internal double SatiOdmora;
        internal decimal PragSati;
        internal decimal MinOdmorH;

        internal string Opis
        {
            get
            {
                CultureInfo sr = CultureInfo.GetCultureInfo("sr-Latn-RS");
                return "Prijava " + Prijava.ToString("dd.MM. HH:mm", sr) + ": u poslednja 24 h radio " + SatiRada.ToString("0.#", sr) + " h (prag " +
                       PragSati.ToString("0.#", sr) + " h), a od odjave " + PoslednjaOdjava.ToString("dd.MM. HH:mm", sr) + " prošlo " +
                       SatiOdmora.ToString("0.#", sr) + " h (najmanje " + MinOdmorH.ToString("0.#", sr) + " h odmora).";
            }
        }
    }

    // Pravilo odmora vrste „Dežurstvo 24h“ (017): ako je radnik u poslednja 24 h radio najmanje SatiRadaU24h, posle odjave mora da prođe
    // najmanje MinOdmorPosleH pre nove prijave. Isto pravilo proverava server (kPrevozKP) pri prijavi – parametri su u
    // planiranje.OP_TurnusVrsta i pogledu OP_vTurnusZaposlenogDan (ugovor Mobile/UGOVOR_turnusi_vrste.md).
    internal static class PraviloOdmora
    {
        internal const decimal PodrazumevanoSatiRada = 12m, PodrazumevanoMinOdmor = 6m;

        // Sati rada u [od, do) iz prijava (preklapanje intervala se ne broji dvaput); otvorena prijava traje do „sada“.
        internal static double SatiRada(IEnumerable<PrijavaSmene> prijave, DateTime od, DateTime @do, DateTime sada)
        {
            var delovi = new List<Tuple<DateTime, DateTime>>();
            foreach (PrijavaSmene p in prijave)
            {
                DateTime a = p.Prijava, b = p.Odjava ?? sada;
                if (b <= a) continue;
                if (a < od) a = od;
                if (b > @do) b = @do;
                if (b > a) delovi.Add(Tuple.Create(a, b));
            }
            double ukupno = 0;
            DateTime? kraj = null;
            foreach (var d in delovi.OrderBy(x => x.Item1))
            {
                DateTime a = kraj.HasValue && kraj.Value > d.Item1 ? kraj.Value : d.Item1;
                if (d.Item2 > a) ukupno += (d.Item2 - a).TotalHours;
                if (!kraj.HasValue || d.Item2 > kraj.Value) kraj = d.Item2;
            }
            return ukupno;
        }

        // Prekršaj za prijavu u trenutku t (null = prijava je dozvoljena). prijave = ranije prijave istog radnika (pre t).
        internal static PrekrsajOdmora Proveri(int deSifra, IEnumerable<PrijavaSmene> prijave, DateTime t, decimal satiU24h, decimal minOdmorH)
        {
            List<PrijavaSmene> ranije = prijave.Where(p => p.Prijava < t).ToList();
            PrijavaSmene poslednja = ranije.Where(p => p.Odjava.HasValue && p.Odjava.Value <= t).OrderByDescending(p => p.Odjava.Value).FirstOrDefault();
            if (poslednja == null) return null;
            double rad = SatiRada(ranije, t.AddHours(-24), t, t);
            double odmor = (t - poslednja.Odjava.Value).TotalHours;
            if (rad >= (double)satiU24h && odmor < (double)minOdmorH)
                return new PrekrsajOdmora { DeSifra = deSifra, Prijava = t, PoslednjaOdjava = poslednja.Odjava.Value, SatiRada = rad, SatiOdmora = odmor,
                                            PragSati = satiU24h, MinOdmorH = minOdmorH };
            return null;
        }

        // Kontrola u Saobracaju (017): sve prijave radnika u periodu [od, do) proverene prema ranijim prijavama.
        internal static List<PrekrsajOdmora> Prekrsaji(int deSifra, IEnumerable<PrijavaSmene> prijave, DateTime od, DateTime @do, decimal satiU24h, decimal minOdmorH)
        {
            List<PrijavaSmene> sve = prijave.Where(p => p.DeSifra == deSifra).OrderBy(p => p.Prijava).ToList();
            var l = new List<PrekrsajOdmora>();
            foreach (PrijavaSmene p in sve.Where(x => x.Prijava >= od && x.Prijava < @do))
            {
                PrekrsajOdmora x = Proveri(deSifra, sve, p.Prijava, satiU24h, minOdmorH);
                if (x != null) l.Add(x);
            }
            return l;
        }
    }
}
