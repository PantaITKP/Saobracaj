using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Pravila
{
    // Koliko je ruta artikla (stanice iz naziva) slična relaciji predponude.
    internal sealed class SlicnostArtikla
    {
        internal ArtikalLargo Artikal;
        internal RutaArtikla Ruta;
        internal bool Ista;                 // iste stanice istim redom
        internal decimal? Odstupanje;       // km po mreži; null kad ruta nije prepoznata
        internal int ZajednickihReci;       // za artikle čija ruta nije prepoznata
        internal string Opis;
    }

    // Artikli prevoza se nude po sličnosti rute sa relacijom predponude (zahtev korisnika 26.11.2026):
    // naziv artikla je zbir stanica („SUBOTICA GR-RADINAC-SUBOTICA GR“), pa se stanice porede po mreži.
    // Odstupanje je zbir mrežnih km između stanica na istom mestu u ruti; kad ruta ima drugi broj stanica,
    // porede se prva i poslednja, a svaka stanica viška ili manjka dodaje KaznaBrojaStanica km.
    // Artikli čija ruta nije prepoznata idu posle, po broju zajedničkih reči naziva. Čiste funkcije.
    internal static class ArtikalSlicnost
    {
        internal const decimal KaznaBrojaStanica = 100;
        private const decimal NemaPuta = 1000;

        // rastojanjaOd(stanica): mrežni km od stanice do svih stanica (Graf.Rastojanja, sa kešom kod pozivaoca).
        internal static List<SlicnostArtikla> Rangiraj(IList<StanicaPonude> relacija, IEnumerable<ArtikalLargo> artikli,
            Dictionary<string, List<StanicaPonude>> recnik, Func<int, Dictionary<int, decimal>> rastojanjaOd)
        {
            HashSet<string> reciRelacije = Reci(string.Join(" ", relacija.Select(s => (s.NazivLargo ?? s.Naziv))));
            var rezultat = new List<SlicnostArtikla>();
            foreach (ArtikalLargo a in artikli)
            {
                var s = new SlicnostArtikla { Artikal = a, Ruta = FaktureRuta.Razlozi(a, recnik) };
                s.ZajednickihReci = Reci(a.NazivPun).Count(reciRelacije.Contains);
                if (relacija.Count >= 2 && s.Ruta.Cela) Uporedi(relacija, s, rastojanjaOd);
                else s.Opis = s.Ruta.Stanice.Count + s.Ruta.Nepoznato.Count == 0 ? "" : "ruta nije prepoznata" + (s.Ruta.Nepoznato.Count > 0 ? " (nije stanica: " + string.Join(", ", s.Ruta.Nepoznato) + ")" : "");
                rezultat.Add(s);
            }
            return rezultat
                .OrderByDescending(s => s.Ista)
                .ThenBy(s => s.Odstupanje.HasValue ? 0 : 1)
                .ThenBy(s => s.Odstupanje ?? 0)
                .ThenByDescending(s => s.ZajednickihReci)
                .ThenBy(s => s.Artikal.Sifra)
                .ToList();
        }

        private static void Uporedi(IList<StanicaPonude> relacija, SlicnostArtikla s, Func<int, Dictionary<int, decimal>> rastojanjaOd)
        {
            List<StanicaPonude> ruta = s.Ruta.Stanice;
            var parovi = new List<Tuple<StanicaPonude, StanicaPonude>>();
            if (ruta.Count == relacija.Count)
                for (int i = 0; i < ruta.Count; i++) parovi.Add(Tuple.Create(relacija[i], ruta[i]));
            else
            {
                parovi.Add(Tuple.Create(relacija[0], ruta[0]));
                parovi.Add(Tuple.Create(relacija[relacija.Count - 1], ruta[ruta.Count - 1]));
            }
            decimal zbir = 0;
            var razlike = new List<string>();
            foreach (Tuple<StanicaPonude, StanicaPonude> p in parovi)
            {
                if (p.Item1.ID == p.Item2.ID) continue;
                decimal km;
                Dictionary<int, decimal> d = rastojanjaOd(p.Item1.ID);
                if (d == null || !d.TryGetValue(p.Item2.ID, out km)) km = NemaPuta;
                zbir += km;
                razlike.Add(p.Item2.Naziv + " umesto " + p.Item1.Naziv + (km >= NemaPuta ? " (nema puta)" : ", " + km.ToString("N0") + " km"));
            }
            int razlikaBroja = Math.Abs(ruta.Count - relacija.Count);
            zbir += razlikaBroja * KaznaBrojaStanica;
            if (razlikaBroja > 0) razlike.Add(ruta.Count + " stanica u ruti, a " + relacija.Count + " u predponudi");
            s.Ista = razlikaBroja == 0 && razlike.Count == 0;
            s.Odstupanje = zbir;
            s.Opis = s.Ista ? "ista relacija" : "odstupanje " + zbir.ToString("N0") + " km: " + string.Join("; ", razlike);
        }

        private static HashSet<string> Reci(string tekst)
        {
            return new HashSet<string>(StationNames.Normalize(tekst ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w != "gr" && w.Length > 1));
        }
    }
}
