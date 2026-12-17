using System.Collections.Generic;
using System.Linq;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.5.0 (A4.6, N31 – 6713 PRIPOJEN 6315 (SQL P 3.4.0), pa 6315 PRIPOJEN 4052 (noćna provera 17.12. 07:01)): pri pripajanju posla, poslovi koji su već
    /// pripojeni tom poslu preusmeravaju se na krajnji posao (PripojenPoslu = krajnji), da dokumenti i najave voza ne bi tražili zatvoren posao.
    /// </summary>
    internal sealed partial class UpisUBazu
    {
        /// <summary>Krajnji posao lanca pripajanja (id → PripojenPoslu); petlja ili predug lanac → poslednji poznat.</summary>
        internal static int KrajnjiPosao(int id, IReadOnlyDictionary<int, int> pripojen)
        {
            var vidjeni = new HashSet<int> { id };
            var t = id;
            while (pripojen != null && pripojen.TryGetValue(t, out var s) && vidjeni.Add(s)) t = s;
            return t;
        }

        private void PreusmeriPripojene(int drop, int keep)
        {
            if (!ImaKolonu("tmpJobs", "PripojenPoslu")) return;
            var ranije = Kolona("SELECT CAST(ID AS varchar(12)) FROM planiranje.tmpJobs WHERE PripojenPoslu = @d AND ID <> @k", "@d", drop, "@k", keep).Select(int.Parse).ToList();
            foreach (var r in ranije)
            {
                Izvrsi("UPDATE planiranje.tmpJobs SET PripojenPoslu = @k, Izmenjeno = SYSDATETIME() WHERE ID = @r", "@k", keep, "@r", r);
                Istorija(r, null, "PripojenPoslu", drop.ToString(System.Globalization.CultureInfo.InvariantCulture), keep.ToString(System.Globalization.CultureInfo.InvariantCulture), null, "PAR_GRUPA",
                    "posao " + drop + " (kome je ovaj posao pripojen) pripojen je poslu " + keep + " – preusmereno na krajnji posao (v3.5.0 A4.6)");
            }
        }
    }
}
