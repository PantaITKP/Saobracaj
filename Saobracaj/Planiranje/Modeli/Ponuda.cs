using System;
using System.Collections.Generic;
using System.Linq;

namespace Saobracaj.Planiranje.Modeli
{
    // Predponuda (OP_Ponuda). Platilac je dbo.Partnerji.PaSifra.
    internal sealed class PonudaOP
    {
        internal const string Nacrt = "NACRT";
        internal const string CekaArtikal = "CEKA_ARTIKAL";
        internal const string Spremna = "SPREMNA";
        internal const string Upisana = "UPISANA";
        internal const string Otkazana = "OTKAZANA";

        internal int ID;                    // 0 = nova
        internal DateTime Datum = DateTime.Today;
        internal int PlatilacID;
        internal string PlatilacNaziv;
        internal string Status = Nacrt;
        internal string Valuta = "EUR";
        internal string Napomena;
        internal int? LargoPonStPon;
        internal byte[] RowVer;
        internal List<PonudaStavkaOP> Stavke = new List<PonudaStavkaOP>();

        internal string Broj
        {
            get { return BrojZa(ID); }
        }

        internal static string BrojZa(int id)
        {
            return id > 0 ? "P-" + id.ToString("0000") : "nova";
        }

        internal bool SamoCitanje
        {
            get { return Status == Upisana || Status == Otkazana; }
        }

        // Status iz stavki (odeljak 4.1 specifikacije ponuda): stavka bez artikla → CEKA_ARTIKAL, a sve sa artiklom → SPREMNA.
        // Ponuda bez stavki ili sa stavkom bez ikakve cene ostaje NACRT. UPISANA i OTKAZANA se ne menjaju.
        internal string IzvediStatus()
        {
            if (SamoCitanje) return Status;
            if (Stavke.Count == 0) return Nacrt;
            if (Stavke.Any(s => !s.ImaArtikal)) return CekaArtikal;
            if (Stavke.Any(s => !s.Cena.HasValue)) return Nacrt;
            return Spremna;
        }
    }
}
