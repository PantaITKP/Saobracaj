using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Pravila
{
    // Ruta iz naziva artikla (dbo.MaticniPodatki): stanice mreže i km prvog pravca.
    internal sealed class RutaArtikla
    {
        internal readonly List<StanicaPonude> Stanice = new List<StanicaPonude>();
        internal readonly List<string> Nepoznato = new List<string>();   // delovi naziva koji nisu stanica mreže
        internal decimal? KmMreza;          // prvi pravac, po mreži
        internal decimal? KmKom;            // prvi pravac, komercijalni
        internal string IzvorKom;

        // Svi delovi naziva su stanice, a ima ih najmanje dve.
        internal bool Cela
        {
            get { return Stanice.Count >= 2 && Nepoznato.Count == 0; }
        }

        internal string Opis
        {
            get
            {
                if (Stanice.Count == 0 && Nepoznato.Count == 0) return "";
                string s = string.Join(" – ", Stanice.Select(x => x.Naziv));
                return Nepoznato.Count == 0 ? s : (s.Length > 0 ? s + "; " : "") + "nije stanica: " + string.Join(", ", Nepoznato);
            }
        }
    }

    // Naziv artikla opisuje rutu „S1-S2-S3“ (odeljak 7 specifikacije ponuda), npr. „SUBOTICA GR-RADINAC-SUBOTICA GR“.
    // Faktura nosi šifru artikla, a ruta se čita iz današnjeg naziva artikla (naziv na fakturi može biti izmenjen).
    internal static class FaktureRuta
    {
        private const int NajviseDelova = 3;   // stanica sa crticom u nazivu (Lozovik-Saraorci) zauzima više delova

        // Normalizovan naziv (i iz dbo.stanice i iz planiranja, sa „gr“ i bez njega) → stanice tog naziva.
        internal static Dictionary<string, List<StanicaPonude>> Recnik(IEnumerable<StanicaPonude> stanice)
        {
            var r = new Dictionary<string, List<StanicaPonude>>();
            foreach (StanicaPonude s in stanice)
                foreach (string naziv in new[] { s.NazivLargo, s.Naziv }.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct())
                {
                    string osnova = StationNames.Normalize(naziv);
                    if (osnova.Length == 0) continue;
                    var varijante = new List<string> { osnova };
                    if (osnova.EndsWith(" gr")) varijante.Add(osnova.Substring(0, osnova.Length - 3).TrimEnd());
                    else if (s.Granicna) varijante.Add(osnova + " gr");
                    foreach (string v in varijante)
                    {
                        List<StanicaPonude> l;
                        if (!r.TryGetValue(v, out l)) r[v] = l = new List<StanicaPonude>();
                        if (!l.Contains(s)) l.Add(s);
                    }
                }
            return r;
        }

        // Delovi naziva odvojeni crticom; najduži niz susednih delova koji je naziv tačno jedne stanice je stanica.
        // Naziv bez crtice (usluga: manevrisanje, RCH vuča) nije ruta.
        internal static RutaArtikla Razlozi(string naziv, Dictionary<string, List<StanicaPonude>> recnik)
        {
            var ruta = new RutaArtikla();
            if (string.IsNullOrWhiteSpace(naziv) || naziv.IndexOf('-') < 0) return ruta;
            string[] delovi = naziv.Split('-').Select(d => d.Trim()).Where(d => d.Length > 0).ToArray();
            int i = 0;
            while (i < delovi.Length)
            {
                bool nadjena = false;
                for (int n = Math.Min(NajviseDelova, delovi.Length - i); n >= 1 && !nadjena; n--)
                {
                    List<StanicaPonude> l;
                    if (recnik.TryGetValue(StationNames.Normalize(string.Join(" ", delovi, i, n)), out l) && l.Count == 1)
                    {
                        ruta.Stanice.Add(l[0]);
                        i += n;
                        nadjena = true;
                    }
                }
                if (nadjena) continue;
                ruta.Nepoznato.Add(delovi[i]);
                i++;
            }
            return ruta;
        }

        // Km prvog pravca (stanica 1 → 2), kao Km1 stavke ponude: mrežni uvek, komercijalni kad ga ima.
        internal static void Km(RutaArtikla ruta, Graf graf, KomercijalnaRastojanja kom)
        {
            if (ruta.Stanice.Count < 2 || graf == null) return;
            KmPonude k = PonudeKm.Izracunaj(graf, kom, ruta.Stanice[0].ID, null, ruta.Stanice[1].ID);
            ruta.KmMreza = k.Km1;
            if (k.Kom1 != null && k.Kom1.Km.HasValue)
            {
                ruta.KmKom = k.Kom1.Km;
                ruta.IzvorKom = k.Kom1.Izvor;
            }
        }
    }
}
