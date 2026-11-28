using System;
using System.Collections.Generic;

namespace Saobracaj.Planiranje.Modeli
{
    // Sve što treba za predpregled (štampu) ponude. Puni ga PonudeLargoRepo.Ispis, samo čitanjem.
    internal sealed class PonudaIspis
    {
        internal string Broj;                // „P-0012“ (predponuda) ili broj iz Larga posle upisa
        internal DateTime Datum;
        internal DateTime VaziDo;
        internal string Valuta = "EUR";
        internal string PlatilacNaziv, PlatilacUlica, PlatilacMesto, PlatilacDrzava, PlatilacPIB;
        internal string KontaktOsoba, Referent;
        internal string NacinPlacila, NacinOtpreme, UsloviIsporuke, MestoTroska;   // iz poslednje Largo ponude partnera
        internal string Napomena, Napomena2, TekstUpita;
        internal int? SablonPonStPon;        // iz koje Largo ponude su preuzete pomoćne vrednosti
        internal readonly List<PonudaIspisRed> Redovi = new List<PonudaIspisRed>();
        internal readonly List<string> Upozorenja = new List<string>();

        internal decimal Ukupno
        {
            get { decimal z = 0; foreach (PonudaIspisRed r in Redovi) z += r.Iznos; return z; }
        }
    }

    internal sealed class PonudaIspisRed
    {
        internal int RB;
        internal string Sifra, Naziv, NHM, JM = "VOZ", JM2;
        internal decimal Cena, Kolicina = 1, Kolicina2;
        internal decimal Iznos { get { return Math.Round(Cena * Kolicina, 2, MidpointRounding.AwayFromZero); } }
    }
}
