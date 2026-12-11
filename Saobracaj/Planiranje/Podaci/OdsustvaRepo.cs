using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Podaci
{
    internal static class OdsustvaRepo
    {
        // Pogled spaja bolovanja i godišnje iz dbo sa ručnim odsustvima iz OP_Odsustvo.
        internal static DataTable ZaPeriod(DateTime od, DateTime doDatuma)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT * FROM planiranje.OP_vOdsustvo WHERE [Od] <= @do AND [Do] >= @od",
                    "@od", od, "@do", doDatuma);
        }

        internal static DataTable ZaOsobu(int deSifra)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT Vrsta, [Od], [Do], Napomena, Izvor FROM planiranje.OP_vOdsustvo WHERE DeSifra = @d ORDER BY [Od] DESC",
                    "@d", deSifra);
        }

        // Više čekiranih uloga je unija; bez čekirane uloge prikazuju se svi. Uloge su kolone iz OsobljeRepo.KoloneUloga
        // (šest uloga iz OP_OsobljePlan, preko pogleda posle OP_042); naziv kolone ulazi u upit samo sa te liste.
        internal static DataTable Pregled(DateTime od, DateTime doDatuma, IEnumerable<string> uloge)
        {
            List<string> kolone = (uloge ?? Enumerable.Empty<string>()).Where(u => OsobljeRepo.KoloneUloga.Contains(u)).Distinct().ToList();
            string uslov = kolone.Count == 0 ? "" : " AND (" + string.Join(" OR ", kolone.Select(k => "[" + k + "] = 1")) + ")";
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT Zaposleni, [Od], [Do], Razlog, Odobrio, Napomena FROM planiranje.OP_vOdsustvoPregled " +
                    "WHERE [Od] <= @do AND [Do] >= @od" + uslov + " ORDER BY [Od] DESC, Zaposleni",
                    "@od", od, "@do", doDatuma);
        }

        internal static DataTable Razlozi()
        {
            using (var c = Db.Open())
                return Db.Table(c, null, "SELECT ID, Naziv, Vrsta FROM planiranje.OP_RazlogOdsustva WHERE Aktivan = 1 ORDER BY RB");
        }

        // Aktivni radnici, za izbor zaposlenog i onoga ko je odobrio.
        internal static DataTable Zaposleni()
        {
            using (var c = Db.Open())
                return Db.Table(c, null, "SELECT DeSifra, Naziv FROM planiranje.OP_vOsoblje WHERE Aktivan = 1 ORDER BY Naziv");
        }

        // Vrsta razloga (GODISNJI, BOLOVANJE, SLOBODAN, LEKARSKI, OSTALO). Ručni unos odsustva ide kroz TurnusPlanRepo.SacuvajOdsustvo (OP_064):
        // provera preklapanja, istorija i preračun plana turnusa (raniji direktan INSERT je uklonjen).
        internal static string VrstaRazloga(int razlogId)
        {
            using (var c = Db.Open())
            {
                DataTable t = Db.Table(c, null, "SELECT Vrsta FROM planiranje.OP_RazlogOdsustva WHERE ID = @r", "@r", razlogId);
                if (t.Rows.Count == 0) throw new InvalidOperationException("Razlog odsustva više ne postoji.");
                return Convert.ToString(t.Rows[0]["Vrsta"]);
            }
        }
    }
}
