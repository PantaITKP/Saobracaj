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

        // Normalizovan naziv (i iz dbo.stanice i iz planiranja) → stanice tog naziva. Varijanta sa „gr“ ili bez njega
        // („Brasina“ ↔ „Brasina gr“) važi samo kad nijedna stanica nema baš taj naziv: „SUBOTICA GR“ je Subotica gr.,
        // a ne Subotica (koja je u šifarniku takođe granična).
        internal static Dictionary<string, List<StanicaPonude>> Recnik(IEnumerable<StanicaPonude> stanice)
        {
            var tacan = new Dictionary<string, List<StanicaPonude>>();
            var izveden = new Dictionary<string, List<StanicaPonude>>();
            foreach (StanicaPonude s in stanice)
                foreach (string naziv in new[] { s.NazivLargo, s.Naziv }.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct())
                {
                    string osnova = StationNames.Normalize(naziv);
                    if (osnova.Length == 0) continue;
                    Dodaj(tacan, osnova, s);
                    if (osnova.EndsWith(" gr")) Dodaj(izveden, osnova.Substring(0, osnova.Length - 3).TrimEnd(), s);
                    else if (s.Granicna) Dodaj(izveden, osnova + " gr", s);
                }
            foreach (KeyValuePair<string, List<StanicaPonude>> v in izveden)
                if (!tacan.ContainsKey(v.Key)) tacan[v.Key] = v.Value;
            return tacan;
        }

        private static void Dodaj(Dictionary<string, List<StanicaPonude>> r, string kljuc, StanicaPonude s)
        {
            List<StanicaPonude> l;
            if (!r.TryGetValue(kljuc, out l)) r[kljuc] = l = new List<StanicaPonude>();
            if (!l.Contains(s)) l.Add(s);
        }

        // Delovi naziva odvojeni crticom; najduži niz susednih delova koji je naziv tačno jedne stanice je stanica.
        // Naziv bez crtice (usluga: manevrisanje, RCH vuča) nije ruta.
        internal static RutaArtikla Razlozi(string naziv, Dictionary<string, List<StanicaPonude>> recnik)
        {
            var ruta = new RutaArtikla();
            if (string.IsNullOrWhiteSpace(naziv) || naziv.IndexOf('-') < 0) return ruta;
            string[] delovi = naziv.Split('-').Select(d => d.Trim()).Where(d => d.Length > 0).ToArray();
            int i = 0;
            string poslednji = null, poslednjiTekst = null;   // stanica kojom se naziv završava (normalizovano i kako piše)
            while (i < delovi.Length)
            {
                bool nadjena = false;
                for (int n = Math.Min(NajviseDelova, delovi.Length - i); n >= 1 && !nadjena; n--)
                {
                    string kljuc = StationNames.Normalize(string.Join(" ", delovi, i, n));
                    List<StanicaPonude> l;
                    if (!recnik.TryGetValue(kljuc, out l)) continue;
                    // Naziv više stanica nije stanica; kraći deo istog naziva se ne uzima umesto njega.
                    if (l.Count == 1) ruta.Stanice.Add(l[0]); else ruta.Nepoznato.Add(string.Join("-", delovi, i, n));
                    poslednji = l.Count == 1 && i + n == delovi.Length ? kljuc : null;
                    poslednjiTekst = string.Join("-", delovi, i, n);
                    i += n;
                    nadjena = true;
                }
                if (nadjena) continue;
                ruta.Nepoznato.Add(delovi[i]);
                i++;
            }
            // MpNaziv je char(35): naziv te dužine je možda odsečen, pa poslednja stanica nije sigurna kad je njen naziv
            // početak dužeg naziva stanice („…-SUBOTICA“ od „SUBOTICA GR“).
            int duzina = naziv.Trim().Length;
            if (poslednji != null && duzina >= PonudeArtikal.DuzinaNaziva - 1 && duzina <= PonudeArtikal.DuzinaNaziva
                && recnik.Keys.Any(k => k.StartsWith(poslednji + " ", StringComparison.Ordinal)))
            {
                ruta.Stanice.RemoveAt(ruta.Stanice.Count - 1);
                ruta.Nepoznato.Add(poslednjiTekst + "… (naziv je možda odsečen)");
            }
            return ruta;
        }

        // MpNaziv je char(35), pa je duga ruta odsečena, a pun naziv je često u dodatnom nazivu (MpDoNaziv).
        // Ruta se zato traži u punom nazivu, u dodatnom nazivu i u samom nazivu: važi cela ruta, inače ona sa najviše stanica.
        internal static RutaArtikla RazloziNajbolje(Dictionary<string, List<StanicaPonude>> recnik, params string[] nazivi)
        {
            RutaArtikla najbolja = null;
            foreach (string n in nazivi.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct())
            {
                RutaArtikla r = Razlozi(n, recnik);
                if (najbolja == null || (r.Cela && !najbolja.Cela)
                    || (r.Cela == najbolja.Cela && r.Stanice.Count - r.Nepoznato.Count > najbolja.Stanice.Count - najbolja.Nepoznato.Count))
                    najbolja = r;
            }
            return najbolja ?? new RutaArtikla();
        }

        internal static RutaArtikla Razlozi(ArtikalLargo a, Dictionary<string, List<StanicaPonude>> recnik)
        {
            return RazloziNajbolje(recnik, a.NazivPun, a.DoNaziv, a.Naziv);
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
