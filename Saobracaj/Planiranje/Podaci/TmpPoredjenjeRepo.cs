using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Podaci
{
    // Tekst iz kog se pravi plan čoveka i sačuvano poređenje sa odgovorima operatike (OP_957). Planer se samo čita.
    internal static class TmpPoredjenjeRepo
    {
        internal const string Oznaka = "poređenje";

        internal sealed class IzvorTeksta
        {
            internal string Opis, Tekst;
            internal DateTime Vreme;
            internal List<IspravkaTeksta> Ispravke = new List<IspravkaTeksta>();
        }

        internal static bool ImaTabele() { using (SqlConnection c = Db.Open()) return !Db.Table(c, null, "SELECT OBJECT_ID(N'planiranje.tmpPlanPoredjenjeStavka', N'U') AS a").Rows[0].IsNull("a"); }

        // Poslednji tekst iz Planera i poslednja (ili izabrana) verzija Plan-Operatika koja nije nastala poređenjem; prvi je noviji.
        internal static List<IzvorTeksta> Tekstovi(int? otvoren)
        {
            var l = new List<IzvorTeksta>();
            using (SqlConnection c = Db.Open())
            {
                DataRow o = Db.Table(c, null, "SELECT TOP 1 p.ID, p.Verzija, p.Kreirano FROM planiranje.tmpPlanOperatika o JOIN planiranje.tmpPlan p ON p.ID = o.PlanID WHERE p.ID = @id OR (@id IS NULL AND ISNULL(p.Napomena, N'') NOT LIKE @oz) ORDER BY p.ID DESC", "@id", (object)otvoren, "@oz", Oznaka + "%").Rows.Cast<DataRow>().FirstOrDefault();
                if (o != null)
                {
                    TekstPlana t = TmpPlanOperatikaRepo.Ucitaj(c, Convert.ToInt32(o["ID"]));
                    l.Add(new IzvorTeksta { Opis = "Plan-Operatika v" + o["Verzija"] + ", " + Convert.ToDateTime(o["Kreirano"]).ToString("dd.MM. HH:mm"), Tekst = t.Tekst, Vreme = Convert.ToDateTime(o["Kreirano"]), Ispravke = t.Ispravke });
                }
                PlanSnapshot s = PlanRepository.Load();
                if (s != null && !string.IsNullOrWhiteSpace(s.Text))
                {
                    DataRow v = Db.Table(c, null, "SELECT IzmenjenoUtc FROM dbo.OperativniPlanStavkaVerzija WITH (NOLOCK) WHERE StavkaVerzijaID = @id", "@id", s.VersionID).Rows.Cast<DataRow>().FirstOrDefault();
                    DateTime kad = v == null || v.IsNull("IzmenjenoUtc") ? DateTime.MinValue : DateTime.SpecifyKind(Convert.ToDateTime(v["IzmenjenoUtc"]), DateTimeKind.Utc).ToLocalTime();
                    var x = new IzvorTeksta { Opis = "Planer, verzija " + s.VersionNumber + (v == null ? "" : ", " + kad.ToString("dd.MM. HH:mm")), Tekst = s.Text, Vreme = kad };
                    // Isti tekst je već čitan u Plan-Operatika: važe i njegove ispravke.
                    if (l.Count > 0 && PlanRepository.Normalize(l[0].Tekst).Trim() == PlanRepository.Normalize(s.Text).Trim()) x.Ispravke = l[0].Ispravke.ToList();
                    l.Add(x);
                }
            }
            return otvoren.HasValue ? l : l.OrderBy(q => q.Vreme.Date == DateTime.Today && q.Opis.StartsWith("Planer") ? 0 : 1).ThenByDescending(q => q.Vreme).ToList();
        }

        // Oba plana su obične verzije svojih izvora, sa oznakom „poređenje <datum>“, i ne brišu se.
        internal static int Sacuvaj(RezultatPoredjenja r, string izvorTeksta)
        {
            string oznaka = Oznaka + " " + r.Od.ToString("dd.MM.yyyy.");
            TmpPlanRepo.Sacuvaj(r.Covek, "Napravljen plan iz teksta (" + oznaka + ")");
            TmpPlanRepo.Sacuvaj(r.Program, "Napravljen plan samo sa najavama i lokomotivama iz teksta (" + oznaka + ")");
            using (SqlConnection c = Db.Open())
            using (SqlTransaction tx = c.BeginTransaction())
            {
                foreach (PlanTmp p in new[] { r.Covek, r.Program })
                    p.RowVer = (byte[])Db.Table(c, tx, "UPDATE planiranje.tmpPlan SET Napomena = @n WHERE ID = @id; SELECT RowVer FROM planiranje.tmpPlan WHERE ID = @id", "@n", oznaka, "@id", p.ID).Rows[0]["RowVer"];
                int id = Convert.ToInt32(Db.Table(c, tx, "INSERT planiranje.tmpPlanPoredjenje (PlanCovekaID, PlanProgramaID, PeriodOd, PeriodDo, IzvorTeksta, Kreirao) VALUES (@c, @p, @od, @do, @i, @k); SELECT CAST(SCOPE_IDENTITY() AS int) AS ID",
                    "@c", r.Covek.ID, "@p", r.Program.ID, "@od", r.Od, "@do", r.Do, "@i", (object)izvorTeksta, "@k", PlaniranjeDb.Korisnik).Rows[0]["ID"]);
                foreach (RedNajave n in r.Najave)
                    using (SqlCommand cmd = Db.Command(c, tx, "INSERT planiranje.tmpPlanPoredjenjeStavka (PoredjenjeID, Datum, NajavaID, LokCovekID, LokProgramID, Vrsta, Razlog, Potvrda) VALUES (@id, @d, @n, @lc, @lp, @v, @r, @po)",
                        "@id", id, "@d", r.Od, "@n", n.Cilj.JobID, "@lc", (object)Prva(n.Covek), "@lp", (object)Prva(n.Program), "@v", (object)n.Vrsta, "@r", (object)Skrati(n.Razlog), "@po", (object)Skrati(n.Potvrda))) cmd.ExecuteNonQuery();
                tx.Commit();
                return id;
            }
        }

        private static int? Prva(VoznjaNajave v) { return v.Vozi ? v.Zadaci[0].Vucna : null; }
        private static string Skrati(string s) { return s == null || s.Length <= 1000 ? s : s.Substring(0, 999) + "…"; }

        // „Zašto je čovek ovako uradio“ i potvrda razloga.
        internal static void Upisi(int poredjenje, RedNajave n)
        {
            using (SqlConnection c = Db.Open())
            using (SqlCommand cmd = Db.Command(c, null, "UPDATE planiranje.tmpPlanPoredjenjeStavka SET Upisao = CASE WHEN ISNULL(Zasto, N'') <> ISNULL(@z, N'') THEN @k ELSE Upisao END, Upisano = CASE WHEN ISNULL(Zasto, N'') <> ISNULL(@z, N'') THEN GETDATE() ELSE Upisano END, Zasto = @z, Potvrda = @p WHERE PoredjenjeID = @id AND NajavaID = @n",
                "@z", (object)Skrati(n.Zasto), "@k", PlaniranjeDb.Korisnik, "@p", (object)Skrati(n.Potvrda), "@id", poredjenje, "@n", n.Cilj.JobID))
                if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Poređenje više nije u bazi, pa odgovor nije sačuvan.");
        }
    }
}
