using System;
using System.Data;
using System.Linq;
using System.Text;

namespace Saobracaj.Agenti_jobs
{
    // Tekst podsetnika, bez forme i baze.
    internal sealed partial class PodsetnikEvidentiranja
    {
        internal const int NajviseRedova = 15;

        internal static string Tekst(DataTable vozovi)
        {
            int n = vozovi.Rows.Count;
            var b = new StringBuilder("Završeni vozovi koji nisu evidentirani: " + n + "\n\n");
            foreach (DataRow r in vozovi.Rows.Cast<DataRow>().Take(NajviseRedova))
                b.Append(Db.Text(r, "Train").Trim()).Append(", ").Append(Db.Text(r, "From").Trim()).Append(" – ").Append(Db.Text(r, "To").Trim()).Append(", ")
                    .Append(r.IsNull("CompletedAtLocal") ? "vreme završetka nije uneto" : Convert.ToDateTime(r["CompletedAtLocal"]).ToString("dd.MM.yyyy HH:mm")).Append('\n');
            if (n > NajviseRedova) b.Append("… i još ").Append(n - NajviseRedova).Append('\n');
            return b.Append("\nPotrebno je da ih evidentirate dugmetom Evidentiraj završene.").ToString();
        }
    }
}
