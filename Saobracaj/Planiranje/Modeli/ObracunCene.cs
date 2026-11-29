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
        internal int? MasaZaCenu;           // prazno u jednom pravcu: cena se čita za ovu masu (1600 t), a ne za bruto
        internal string OpisDela;           // razdvojeno puno-prazno: „pravac 1 puno“
        internal int? CenovnikID;
        internal string Cenovnik;
        internal decimal? OsnovnaCena;      // posle interpolacije, pre koeficijenta, bez zaokruživanja
        internal decimal? Koeficijent;
        internal decimal? Cena;             // cele EUR
        internal string Valuta;             // valuta cenovnika, kad je cenovnik nađen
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
