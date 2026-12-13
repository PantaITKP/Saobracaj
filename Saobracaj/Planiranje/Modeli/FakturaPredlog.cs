using System;
using System.Collections.Generic;
using System.Linq;

namespace Saobracaj.Planiranje.Modeli
{
    // Stavka koju je korisnik izabrao na ekranu Fakture: stavka porudžbenice (NaPNarZap), a kod izvora „Iz Joba“ i posao i pravac.
    // Količina, cena (u valuti porudžbenice) i šifra PDV-a su sa ekrana; NaPKolOdpr i cena kakve su pročitane služe za proveru
    // da se stavka porudžbenice nije promenila do upisa.
    internal sealed class FakturaIzbor
    {
        internal int NaPNarZap;
        internal decimal Kolicina;
        internal decimal Cena;
        internal int? DavZapSt;
        internal int? JobID;
        internal int Pravac;
        internal decimal ProcitanoFakturisano;
        internal decimal ProcitanaCena;
    }

    // Ulaz za predlog i upis (FaktureLargoRepo): platilac, datumi, banka i izabrane stavke; polja zaglavlja koja korisnik menja
    // na predlogu (null = vrednost iz porudžbenice ili poslednje fakture platioca).
    internal sealed class FakturaUlaz
    {
        internal int Platilac;
        internal DateTime DatumFakture;
        internal DateTime DatumPrometa;
        internal int? Banka;
        internal readonly List<FakturaIzbor> Stavke = new List<FakturaIzbor>();
        internal string Napomena1, Napomena2, Napomena3, Kontakt;
        internal int? DanaDoPlacanja;
    }

    // Stavka usluge (FaPOznaka = 'S') u predlogu.
    internal sealed class FakturaStavka
    {
        internal int NaPNarZap, NaStNar, NaPStPos;
        internal string NaStKupNar = "";
        internal int Sifra;
        internal string Naziv = "", JM = "", JM2 = "";
        internal decimal Kolicina;
        internal decimal? KolicinaJM2;          // naručeno u JM2 (NaPKolNar2), samo za prikaz
        internal decimal CenaPorudzbenice;      // u valuti porudžbenice (sa ekrana)
        internal decimal Cena;                  // u valuti fakture
        internal decimal Rabat;                 // procenat
        internal decimal Popust, Osnovica, Pdv, Ukupno;
        internal decimal OsnovicaRsd;           // FaPNetZnObrVal
        internal int DavZapSt;
        internal decimal Stopa;
        internal decimal Naruceno, Fakturisano;
        internal string Napomena = "";
        // Iz Joba (prazno kod stavke porudžbenice).
        internal int? JobID;
        internal int Pravac;
        internal string Relacija = "", Najava = "";
        internal DateTime? DatumPrevoza, DatumRazlaganja;
        internal decimal? BrutoKg, NetoKg;
    }

    // Stavka poreza (FaPOznaka = 'D'): jedna po upotrebljenoj šifri, i kad je porez 0%.
    internal sealed class FakturaPorez
    {
        internal int DavZapSt;
        internal string Naziv = "";
        internal decimal Stopa;
        internal decimal Osnovica, Iznos;
    }

    internal sealed class FakturaPredlog
    {
        internal int Platilac;
        internal string NazivPlatioca = "", Modul = "", Valuta = "", ValutaPorudzbenice = "";
        internal decimal Kurs = 1m;             // 1 EUR u RSD kad se cena preračunava, inače 1
        internal bool Preracunato;
        internal DateTime DatumFakture, DatumPrometa, DatumValute;
        internal int DanaDoPlacanja;
        internal string Napomena1 = "", Napomena2 = "", Napomena3 = "", Kontakt = "";
        internal int? Banka;
        internal string OpisBanke = "";
        internal string StKupNar = "";
        internal readonly List<FakturaStavka> Stavke = new List<FakturaStavka>();
        internal readonly List<FakturaPorez> Porezi = new List<FakturaPorez>();
        internal readonly List<string> Upozorenja = new List<string>();

        internal decimal Osnovica { get { return Stavke.Sum(s => s.Osnovica); } }
        internal decimal Pdv { get { return Stavke.Sum(s => s.Pdv); } }
        internal decimal Ukupno { get { return Stavke.Sum(s => s.Ukupno); } }
    }
}
