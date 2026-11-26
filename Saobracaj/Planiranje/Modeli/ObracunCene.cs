using System.Collections.Generic;

namespace Saobracaj.Planiranje.Modeli
{
    // Smer prevoza za cenu (odeljak 5.3 specifikacije ponuda).
    internal enum SlucajPrevoza
    {
        JedanPravacPuno,
        JedanPravacPrazno,
        DvaPravcaPunoPrazno,     // i prazno-puno
        DvaPravcaPunoPuno,
        DvaPravcaPraznoPrazno
    }

    // Rezultat obračuna cene jedne mase (CenovnikObracun.Izracunaj).
    internal sealed class ObracunCene
    {
        internal decimal? Km;
        internal int? KmZaCenu;
        internal int? KmOd;
        internal int? KmDo;
        internal int MasaT;
        internal int? CenovnikID;
        internal string Cenovnik;
        internal decimal? OsnovnaCena;      // posle interpolacije, pre koeficijenta, bez zaokruživanja
        internal decimal? Koeficijent;
        internal decimal? Cena;             // cele EUR
        internal string Objasnjenje;
        internal string Greska;             // nema cene: korisnik unosi ručnu
        internal readonly List<string> Upozorenja = new List<string>();

        internal string Pojas
        {
            get { return !KmOd.HasValue ? "" : KmOd == 0 ? "do " + KmDo : KmOd + "–" + KmDo; }
        }

        internal string Poruka
        {
            get
            {
                var delovi = new List<string>();
                if (Greska != null) delovi.Add(Greska);
                delovi.AddRange(Upozorenja);
                return string.Join(" ", delovi);
            }
        }
    }
}
