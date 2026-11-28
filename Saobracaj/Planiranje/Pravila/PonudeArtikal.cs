using System.Collections.Generic;
using System.Linq;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Pravila
{
    // Stanica za ponudu: OP_Stanice (mapa, km) i njena veza sa dbo.stanice (artikal, Job).
    internal sealed class StanicaPonude
    {
        internal int ID;                // OP_Stanice.ID
        internal string Naziv;          // OP_Stanice.Naziv
        internal int? IzvorniID;        // dbo.stanice.ID (preko IzvorniID ili duplikata)
        internal string NazivLargo;     // dbo.stanice.Opis
        internal bool Granicna;
    }

    // Artikal iz Larga (dbo.MaticniPodatki): za prevoz naziv opisuje rutu „S1-S2-S3“.
    internal sealed class ArtikalLargo
    {
        // Artikli prevoza (ruta u nazivu) su grupa proizvoda 1 (MpSifProdSkup, odluka korisnika 26.11.2026).
        internal const int GrupaPrevoz = 1;

        internal int Sifra;
        internal string Naziv;
        internal string DoNaziv;
        internal int? ProdSkup;             // MpSifProdSkup; null pre OP_040

        internal string NazivPun
        {
            get { return string.IsNullOrEmpty(DoNaziv) || DoNaziv == Naziv ? Naziv : Naziv + " " + DoNaziv; }
        }

        internal string Prikaz
        {
            get { return Sifra + " · " + NazivPun; }
        }
    }

    // Artikal po relaciji (odeljak 7 specifikacije ponuda). Artikal se nikad ne pravi iz programa.
    internal static class PonudeArtikal
    {
        // MpNaziv je char(35): duži naziv rute je odsečen, pa se tada poredi i početak.
        internal const int DuzinaNaziva = 35;

        // Relacija za prikaz i napomenu: nazivi iz dbo.stanice (ili iz planiranja, ako veze nema).
        internal static string Relacija(IList<StanicaPonude> stanice)
        {
            return string.Join("-", stanice.Select(s => s.NazivLargo ?? s.Naziv));
        }

        // Stanica bez veze sa dbo.stanice može za km i cenu, ali ne za artikal ni Job (odeljak 6).
        internal static string Upozorenje(IList<StanicaPonude> stanice)
        {
            List<string> bez = stanice.Where(s => !s.IzvorniID.HasValue).Select(s => s.Naziv).Distinct().ToList();
            return bez.Count == 0 ? null
                : "Stanica " + string.Join(", ", bez) + " nije povezana sa šifarnikom stanica (dbo.stanice): važi za km i cenu, ali ne za artikal ni Job. Povežite je na ekranu Registar.";
        }

        // Normalizovane varijante naziva: granična stanica bez „gr“ u nazivu (Brasina) poredi se i kao „Brasina gr“,
        // a stanica sa „gr.“ i bez njega, jer artikli pišu „SUBOTICA GR-BRASINA GR-SUBOTICA GR“.
        internal static List<string> Varijante(StanicaPonude s)
        {
            string osnova = StationNames.Normalize(s.NazivLargo ?? s.Naziv);
            var v = new List<string> { osnova };
            if (osnova.EndsWith(" gr")) v.Add(osnova.Substring(0, osnova.Length - 3).TrimEnd());
            else if (s.Granicna) v.Add(osnova + " gr");
            return v;
        }

        // Svi normalizovani nazivi relacije (kombinacije varijanti stanica); crtica je posle normalizacije razmak.
        internal static HashSet<string> NaziviRelacije(IList<StanicaPonude> stanice)
        {
            IEnumerable<string> nazivi = new[] { "" };
            foreach (StanicaPonude s in stanice)
            {
                List<string> varijante = Varijante(s);
                nazivi = nazivi.SelectMany(n => varijante.Select(v => n.Length == 0 ? v : n + " " + v)).ToList();
            }
            return new HashSet<string>(nazivi);
        }

        // Kandidati za relaciju: jednak normalizovan naziv (ili naziv sa dodatnim nazivom);
        // naziv od 34–35 znakova je verovatno odsečen, pa važi i kao početak relacije.
        internal static List<ArtikalLargo> Nadji(IList<StanicaPonude> stanice, IEnumerable<ArtikalLargo> artikli)
        {
            if (stanice.Count < 2 || stanice.Any(s => !s.IzvorniID.HasValue)) return new List<ArtikalLargo>();
            HashSet<string> relacija = NaziviRelacije(stanice);
            var rezultat = new List<ArtikalLargo>();
            foreach (ArtikalLargo a in artikli)
            {
                if (string.IsNullOrWhiteSpace(a.Naziv)) continue;
                string naziv = StationNames.Normalize(a.Naziv);
                if (naziv.Length == 0) continue;
                bool odsecen = a.Naziv.Trim().Length >= DuzinaNaziva - 1;
                if (relacija.Contains(naziv) || relacija.Contains(StationNames.Normalize(a.NazivPun))
                    || (odsecen && relacija.Any(r => r.StartsWith(naziv))))
                    rezultat.Add(a);
            }
            return rezultat;
        }
    }
}
