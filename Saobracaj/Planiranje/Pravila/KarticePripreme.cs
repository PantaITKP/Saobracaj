using Saobracaj.Common;

namespace Saobracaj.Planiranje.Pravila
{
    internal enum FilterCimPoslova { Svi, ZaPrebacivanje, SaGreskom }

    internal enum FilterCimTeretnica { Sve, ZaPrebacivanje, Danas }

    internal enum FilterCimNT { Podrazumevano, Razlike, Danas }

    // Kartice modula Priprema (zahtev 006): CIM poslovi, CIM teretnice i CIM NT. Isti uslov filtrira listu forme otvorene sa kartice i broji red na kartici,
    // pa se broj slaže sa brojem redova na formi. Kolone koje skripta još nije dodala se preskaču (OP_927 NajavaID, OP_931 PripojenPoslu, OP_090 OpJobsID, OP_930 TeretnicaID).
    internal static class KarticePripreme
    {
        internal static string UslovPosla(FilterCimPoslova f, bool imaNajavaId, bool imaPripojen, bool imaOpJobs)
        {
            switch (f)
            {
                case FilterCimPoslova.ZaPrebacivanje: return TmpJobsUpiti.UslovZaPrebacivanje(imaNajavaId, imaPripojen, imaOpJobs);
                case FilterCimPoslova.SaGreskom: return TmpJobsUpiti.UslovSaGreskom;
                default: return null;
            }
        }

        internal static string UslovTeretnice(FilterCimTeretnica f, bool imaTeretnicaId)
        {
            switch (f)
            {
                case FilterCimTeretnica.ZaPrebacivanje: return TmpJobsUpiti.UslovTeretniceZaPrebacivanje(imaTeretnicaId);
                case FilterCimTeretnica.Danas: return TmpJobsUpiti.UslovTeretniceDanas;
                default: return null;
            }
        }

        internal static string Natpis(FilterCimPoslova f) => f == FilterCimPoslova.ZaPrebacivanje ? "samo za prebacivanje u JOBS" : f == FilterCimPoslova.SaGreskom ? "samo sa greškom" : "";

        internal static string Natpis(FilterCimTeretnica f) => f == FilterCimTeretnica.ZaPrebacivanje ? "za prebacivanje" : f == FilterCimTeretnica.Danas ? "upisane danas" : "";
    }
}
