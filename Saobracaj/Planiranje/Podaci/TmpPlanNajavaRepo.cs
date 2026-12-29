using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Podaci
{
    // Najave za „Plan iz najave“ i za vezivanje brojeva iz nalepljenog teksta. dbo se samo čita.
    // OP_vNajava se ne koristi: od OP_030 je to pogled nad test tabelom OP_Jobs, a ne nad dbo.Najava.
    internal static class TmpPlanNajavaRepo
    {
        private const string Polja = "SELECT n.ID, n.BrojNajave, n.Status, RTRIM(sv.Opis) AS StatusOpis, n.Otpravna, n.Uputna, n.Otpravnagr, n.Uputnagr, n.Tezina, n.NetoTezinaM, n.Duzina, n.BrojKola, n.SerijaVagona, n.Tovareno, n.RobaNHM, n.Platilac, " +
            "n.PredvidjenoPrimanje, n.StvarnoPrimanje, n.PredvidjenaPredaja, n.StvarnaPredaja, " +
            // DatumUnosa u dbo.Najava se od 2025. ne popunjava, pa se uzima prvi zapis iz NajavaLog.
            "CASE WHEN n.DatumUnosa >= '19500101' THEN n.DatumUnosa ELSE (SELECT MIN(g.Datum) FROM dbo.NajavaLog g WITH (NOLOCK) WHERE g.ID = n.ID) END AS Uneto " +
            "FROM dbo.Najava n WITH (NOLOCK) LEFT JOIN dbo.StatusVoza sv ON sv.ID = n.Status ";

        private static DateTime? Dat(DataRow r, string k) { DateTime? d = PlanRepo.Dat(r, k); return d.HasValue && d.Value.Year >= 1950 ? d : null; }
        private static string Txt(DataRow r, string k) { return r.IsNull(k) ? null : Convert.ToString(r[k]).Trim(); }

        // Šire od perioda; tačan izbor je u TmpNajave.UPeriodu.
        internal static List<NajavaTmp> Najave(SqlConnection c, DateTime od, DateTime doV)
        {
            return Redovi(Db.Table(c, null, Polja + "WHERE n.Status IN (1, 2, 3, 4, 5, 6, 9) AND (n.StvarnaPredaja IS NULL OR n.StvarnaPredaja < '19500101') AND " +
                "(n.PredvidjenoPrimanje BETWEEN @od AND @do OR n.Status = 4 OR n.PredvidjenoPrimanje IS NULL OR n.PredvidjenoPrimanje < '19500101')", "@od", od, "@do", doV));
        }

        // Najave sa istim poslednjim ciframa, od najnovije: za „ID 1001“ su to 261001, 251001…
        internal static List<NajavaTmp> SaBrojem(SqlConnection c, IEnumerable<int> brojevi)
        {
            List<int> svi = brojevi.Distinct().ToList(), kratki = svi.Where(x => x > 0 && x < 10000).ToList(), puni = svi.Where(x => x >= 10000).ToList();
            var uslov = new List<string>();
            CultureInfo n = CultureInfo.InvariantCulture;
            if (kratki.Count > 0) uslov.Add("n.ID % 10000 IN (" + string.Join(",", kratki.Select(x => x.ToString(n))) + ")");
            if (puni.Count > 0) uslov.Add("n.ID IN (" + string.Join(",", puni.Select(x => x.ToString(n))) + ")");
            if (uslov.Count == 0) return new List<NajavaTmp>();
            // Prvo samo brojevi: sa celim redovima i prvim upisom iz NajavaLog isti upit traje nekoliko sekundi.
            List<int> id = Db.Table(c, null, "SELECT n.ID FROM dbo.Najava n WITH (NOLOCK) WHERE " + string.Join(" OR ", uslov)).Rows.Cast<DataRow>().Select(r => Convert.ToInt32(r["ID"])).ToList();
            return id.Count == 0 ? new List<NajavaTmp>() : Redovi(Db.Table(c, null, Polja + "WHERE n.ID IN (" + string.Join(",", id.Select(x => x.ToString(n))) + ") ORDER BY n.ID DESC"));
        }

        private static List<NajavaTmp> Redovi(DataTable t)
        {
            return t.Rows.Cast<DataRow>().Select(r => new NajavaTmp
            {
                ID = Convert.ToInt32(r["ID"]), BrojNajave = Txt(r, "BrojNajave"), Status = PlanRepo.Ceo(r, "Status") ?? 0, StatusOpis = Txt(r, "StatusOpis"), Serija = Txt(r, "SerijaVagona"),
                Otpravna = PlanRepo.Ceo(r, "Otpravna"), Uputna = PlanRepo.Ceo(r, "Uputna"), OtpravnaGr = PlanRepo.Ceo(r, "Otpravnagr"), UputnaGr = PlanRepo.Ceo(r, "Uputnagr"), BrojKola = PlanRepo.Ceo(r, "BrojKola"),
                Bruto = PlanRepo.Dec(r, "Tezina"), Neto = PlanRepo.Dec(r, "NetoTezinaM"), Duzina = PlanRepo.Dec(r, "Duzina"), Tovareno = r.IsNull("Tovareno") ? (bool?)null : Convert.ToInt32(r["Tovareno"]) == 1,
                ImaNhm = (PlanRepo.Ceo(r, "RobaNHM") ?? 0) > 0, ImaPlatioca = (PlanRepo.Ceo(r, "Platilac") ?? 0) > 0,
                Primanje = Dat(r, "PredvidjenoPrimanje"), StvarnoPrimanje = Dat(r, "StvarnoPrimanje"), Predaja = Dat(r, "PredvidjenaPredaja"), StvarnaPredaja = Dat(r, "StvarnaPredaja"), Uneto = Dat(r, "Uneto")
            }).ToList();
        }

        internal static Dictionary<int, StanicaNajave> Stanice(SqlConnection c)
        {
            var l = new Dictionary<int, StanicaNajave>();
            foreach (DataRow r in Db.Table(c, null, "SELECT s.ID, RTRIM(s.Opis) AS Naziv, s.Drzava, m.ID AS PlanID, m.Drzava AS PlanDrzava FROM dbo.stanice s " +
                "LEFT JOIN planiranje.OP_Stanice o ON o.IzvorniID = s.ID LEFT JOIN planiranje.OP_Stanice m ON m.ID = COALESCE(o.DuplikatOd, o.ID) ORDER BY s.ID, o.ID").Rows)
            {
                int id = Convert.ToInt32(r["ID"]);
                if (!l.ContainsKey(id)) l[id] = new StanicaNajave { ID = id, Naziv = Txt(r, "Naziv"), Drzava = Txt(r, "Drzava"), PlanID = PlanRepo.Ceo(r, "PlanID"), PlanDrzava = Txt(r, "PlanDrzava") };
            }
            return l;
        }

        // Kartice izabrane najave.
        internal static DataRow ZaPrikaz(int id)
        {
            using (SqlConnection c = Db.Open())
            {
                Func<string, string> dat = k => "CASE WHEN n." + k + " >= '19500101' THEN CONVERT(nvarchar(16), n." + k + ", 120) END AS " + k;
                DataTable t = Db.Table(c, null, "SELECT n.ID, n.BrojNajave, RTRIM(sv.Opis) AS Status, RTRIM(pl.PaNaziv) AS Platilac, RTRIM(po.PaNaziv) AS Posiljalac, RTRIM(pr.PaNaziv) AS Primalac, RTRIM(pv.PaNaziv) AS Prevoznik, RTRIM(pz.PaNaziv) AS PrevoznikZa, " +
                    "RTRIM(s1.Opis) AS Otpravna, RTRIM(s2.Opis) AS Uputna, RTRIM(g1.Opis) AS OtpravnaGr, RTRIM(g2.Opis) AS UputnaGr, n.PrevozniPut, " + dat("PredvidjenoPrimanje") + ", " + dat("StvarnoPrimanje") + ", " + dat("PredvidjenaPredaja") + ", " + dat("StvarnaPredaja") + ", " +
                    "RTRIM(h.Broj) AS NHM, n.SerijaVagona, n.BrojKola, n.Duzina, n.Tezina, n.NetoTezinaM, CASE n.Tovareno WHEN 1 THEN N'da' WHEN 0 THEN N'ne' END AS Tovareno, RTRIM(n.OnBroj) AS RIDBroj, RTRIM(n.RIDBroj) AS OnBroj, " +
                    "ISNULL(n.NapomenaPriprema, N'') + CASE WHEN ISNULL(n.Komentar, N'') = N'' THEN N'' ELSE CHAR(13) + CHAR(10) + n.Komentar END AS Napomena " +
                    "FROM dbo.Najava n WITH (NOLOCK) LEFT JOIN dbo.StatusVoza sv ON sv.ID = n.Status LEFT JOIN dbo.Partnerji pl ON pl.PaSifra = n.Platilac LEFT JOIN dbo.Partnerji po ON po.PaSifra = n.Posiljalac LEFT JOIN dbo.Partnerji pr ON pr.PaSifra = n.Primalac " +
                    "LEFT JOIN dbo.Partnerji pv ON pv.PaSifra = n.Prevoznik LEFT JOIN dbo.Partnerji pz ON pz.PaSifra = n.PrevoznikZa LEFT JOIN dbo.stanice s1 ON s1.ID = n.Otpravna LEFT JOIN dbo.stanice s2 ON s2.ID = n.Uputna " +
                    "LEFT JOIN dbo.stanice g1 ON g1.ID = n.Otpravnagr LEFT JOIN dbo.stanice g2 ON g2.ID = n.Uputnagr LEFT JOIN dbo.NHM h ON h.ID = n.RobaNHM WHERE n.ID = @id", "@id", id);
                return t.Rows.Count == 0 ? null : t.Rows[0];
            }
        }
    }
}
