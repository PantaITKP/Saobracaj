using System;
using System.Collections.Generic;

namespace Saobracaj.Planiranje.Modeli
{
    // Jedna ćelija cenovnika (OP_CenovnikStavka): pojas km × bruto masa. Cena null je rupa.
    internal sealed class CenovnikRed
    {
        internal int KmOd;
        internal int KmDo;
        internal int MasaT;
        internal decimal? Cena;
        internal decimal? Cena2026;

        internal string Pojas
        {
            get { return KmOd == 0 ? "do " + KmDo : KmOd + "–" + KmDo; }
        }
    }

    // Cenovnik učitan za obračun (OP_Cenovnik sa stavkama).
    internal sealed class CenovnikPodaci
    {
        internal const string Jeftina = "JEFTINA";
        internal const string Rid = "RID";

        internal int ID;
        internal string Vrsta;
        internal short Godina;
        internal DateTime VaziOd;
        internal DateTime? VaziDo;
        internal string Valuta = "EUR";
        internal List<CenovnikRed> Redovi = new List<CenovnikRed>();

        internal string Naziv
        {
            get { return (Vrsta == Rid ? "RID roba " : "Jeftina roba ") + Godina; }
        }
    }
}
