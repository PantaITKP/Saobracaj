using System;
using System.Collections.Generic;
using System.Linq;

namespace Saobracaj.Planiranje.Modeli
{
    // Lead (do 30.11.2026 „predponuda“; tabela je i dalje OP_Ponuda). Platilac je dbo.Partnerji.PaSifra.
    // Iz Leada se u Largu pravi Tražnja kupca (PKU) i Ponuda (PREDLOG_LEAD_TRAZNJA_PONUDA.md).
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

        // Lead (OP_044_Lead.sql): tekst mejla kupca i podaci zaglavlja Tražnje i Ponude u Largu.
        // Šifre su šifre Larga; podrazumevane vrednosti dolaze iz poslednje Tražnje (ili ponude) istog partnera.
        internal string TekstMaila;                 // Tekst 3 (PkOpomba3, PonOpomba3)
        internal string KontaktOsoba;               // PkKontOseba, PonKontOseba
        internal int? ReferentSifra;                // PkRefer, PonRefer (dbo.Delavci.DeSifra)
        internal string MestoTroska;                // PkSmSifra, PonSmSifra
        internal string Modul;                      // PkModul, PonModul
        internal int? UsloviIsporukeSifra;          // PkDobPogoji, PonDobPogoji (dbo.DobavPogoji)
        internal int? PrimalacID;                   // PkPrejemnik; prazno = platilac
        internal int? LargoTraznjaStPov;            // broj Tražnje u Largu posle upisa

        internal string Broj
        {
            get { return BrojZa(ID); }
        }

        internal static string BrojZa(int id)
        {
            return id > 0 ? "L-" + id.ToString("0000") : "novi";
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
