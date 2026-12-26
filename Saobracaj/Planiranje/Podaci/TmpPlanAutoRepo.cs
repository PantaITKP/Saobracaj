using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Podaci
{
    // Automobili i putevi za tmpJOBS (dorada v4, OP_953). Vozila i pozicije se samo čitaju sa GPS servisa; upisuje se jedino u planiranje.tmpPlanAuto...
    internal static class TmpPlanAutoRepo
    {
        private static string Txt(DataRow r, string k) { return r.IsNull(k) ? null : Convert.ToString(r[k]).Trim(); }

        // Matrica puteva; null dok nije upisana (tada se put osoblja računa po dužini pruge i prevoz se ne planira).
        internal static PuteviAuta Putevi(TmpParametri p)
        {
            Dictionary<int, double[]> koordinate = StaniceRepo.Koordinate();
            using (SqlConnection c = Db.Open())
            {
                foreach (DataRow r in Db.Table(c, null, "SELECT StanicaID, Lat, Lon FROM planiranje.tmpPlanPutStanica").Rows) koordinate[Convert.ToInt32(r["StanicaID"])] = new[] { Convert.ToDouble(r["Lat"]), Convert.ToDouble(r["Lon"]) };
                var x = new PuteviAuta(p, koordinate);
                using (SqlCommand cmd = Db.Command(c, null, "SELECT OdID, DoID, Km, Min, MinGrad FROM planiranje.tmpPlanPutAuto"))
                using (SqlDataReader r = cmd.ExecuteReader())
                    while (r.Read()) x.Dodaj(r.GetInt32(0), r.GetInt32(1), (double)r.GetDecimal(2), (double)r.GetDecimal(3), (double)r.GetDecimal(4));
                return x.Parova == 0 ? null : x;
            }
        }

        internal static List<TackaAuta> Tacke(IEnumerable<PozicijaLokomotive> vozila)
        {
            return vozila.Select(v => new TackaAuta { ID = v.IdVozila, Oznaka = v.Oznaka, Model = v.Model, Lat = v.Lat, Lon = v.Lon, Brzina = v.Brzina, Vreme = v.Vreme }).ToList();
        }

        // Pozicije sa GPS-a, ručno upisana mesta i isključeni automobili.
        internal static void Automobili(UlazPlana u, Func<List<PozicijaLokomotive>> citaj)
        {
            u.Automobili = new List<AutoPlana>();
            if (u.Putevi == null) return;
            List<TackaAuta> tacke;
            try { tacke = Tacke(citaj()); }
            catch (Exception)
            {
                // Bez servisa se ne zna gde su automobili; ostaju oni kojima je mesto upisano ručno.
                tacke = new List<TackaAuta>();
                u.Napomene.Add("GPS servis nije odgovorio: automobili se koriste samo sa mesta koja su upisana ručno.");
            }
            var rucna = new Dictionary<int, RucnoMestoAuta>();
            using (SqlConnection c = Db.Open())
            {
                foreach (DataRow r in Db.Table(c, null, "SELECT p.VoziloID, p.StanicaID, p.SlobodanOd, p.Uneto, (SELECT TOP 1 a.Oznaka FROM planiranje.tmpPlanAutomobil a WHERE a.VoziloID = p.VoziloID ORDER BY a.ID DESC) AS Oznaka FROM planiranje.tmpPlanAutoPozicija p WHERE p.VaziDo > @sada", "@sada", u.Sada).Rows)
                {
                    int id = Convert.ToInt32(r["VoziloID"]);
                    rucna[id] = new RucnoMestoAuta { StanicaID = Convert.ToInt32(r["StanicaID"]), SlobodanOd = Convert.ToDateTime(r["SlobodanOd"]), Uneto = Convert.ToDateTime(r["Uneto"]) };
                    if (tacke.All(t => t.ID != id)) tacke.Add(new TackaAuta { ID = id, Oznaka = Txt(r, "Oznaka") ?? "vozilo " + id });
                }
                HashSet<int> mesta = u.MestaSmene;
                Dictionary<int, double[]> stanice = u.Putevi.Koordinate.Where(k => mesta.Count == 0 || mesta.Contains(k.Key)).ToDictionary(k => k.Key, k => k.Value);
                var oj = new HashSet<int>(u.Osoblje == null ? new int[0] : u.Osoblje.Radnici.Where(r => r.OJ.HasValue).Select(r => r.OJ.Value));
                u.Automobili = TmpAutomobili.Napravi(tacke, stanice, oj, rucna, u.Sada, u.Parametri);
                foreach (DataRow r in Db.Table(c, null, "SELECT VoziloID, Razlog, Iskljucio, Iskljuceno FROM planiranje.tmpPlanAutoIskljucen").Rows)
                {
                    AutoPlana a = u.Automobili.FirstOrDefault(x => x.ID == Convert.ToInt32(r["VoziloID"]));
                    if (a != null) a.Iskljuci(Txt(r, "Iskljucio"), Convert.ToDateTime(r["Iskljuceno"]), Txt(r, "Razlog"));
                }
            }
        }

        private static void Izmeni(string sql, string vrsta, string opis, params object[] args)
        {
            using (SqlConnection c = Db.Open())
            using (SqlTransaction tx = c.BeginTransaction())
            {
                using (SqlCommand cmd = Db.Command(c, tx, sql, args)) cmd.ExecuteNonQuery();
                TmpPlanRepo.Dogadjaj(c, tx, null, vrsta, opis);
                tx.Commit();
            }
        }

        // Važi za sve naredne verzije dok ga neko ne vrati, kao kod lokomotive.
        internal static string Iskljuci(int vozilo, string oznaka, string razlog)
        {
            string r = string.IsNullOrWhiteSpace(razlog) ? null : razlog.Trim();
            if (r != null && r.Length > 200) r = r.Substring(0, 200);
            Izmeni("UPDATE planiranje.tmpPlanAutoIskljucen SET Razlog = @r, Iskljucio = @k, Iskljuceno = GETDATE() WHERE VoziloID = @v; IF @@ROWCOUNT = 0 INSERT planiranje.tmpPlanAutoIskljucen (VoziloID, Razlog, Iskljucio) VALUES (@v, @r, @k);",
                "AUTO_ISKLJUCEN", "Automobil " + oznaka + " isključen iz plana" + (r == null ? "" : ": " + r), "@v", vozilo, "@r", (object)r, "@k", PlaniranjeDb.Korisnik);
            return PlaniranjeDb.Korisnik;
        }

        internal static void Vrati(int vozilo, string oznaka)
        {
            Izmeni("DELETE FROM planiranje.tmpPlanAutoIskljucen WHERE VoziloID = @v", "AUTO_VRACEN", "Automobil " + oznaka + " vraćen u plan", "@v", vozilo);
        }

        // Ručno upisano mesto važi umesto GPS-a do kraja narednih RUCNA_POZICIJA_H sati od kada je automobil slobodan.
        internal static void PostaviMesto(int vozilo, string oznaka, int stanica, string naziv, DateTime slobodanOd, double vaziH)
        {
            Izmeni("DELETE FROM planiranje.tmpPlanAutoPozicija WHERE VoziloID = @v; INSERT planiranje.tmpPlanAutoPozicija (VoziloID, StanicaID, SlobodanOd, Uneo, VaziDo) VALUES (@v, @s, @od, @k, DATEADD(minute, @m, CASE WHEN @od > GETDATE() THEN @od ELSE GETDATE() END));",
                "AUTO_MESTO", "Automobil " + oznaka + ": ručno upisano mesto " + naziv + ", slobodan od " + slobodanOd.ToString("dd.MM. HH:mm"), "@v", vozilo, "@s", stanica, "@od", slobodanOd, "@k", PlaniranjeDb.Korisnik, "@m", (int)(vaziH * 60));
        }

        internal static void UkloniMesto(int vozilo, string oznaka)
        {
            Izmeni("DELETE FROM planiranje.tmpPlanAutoPozicija WHERE VoziloID = @v", "AUTO_MESTO", "Automobil " + oznaka + ": vraćen na GPS", "@v", vozilo);
        }
    }
}
