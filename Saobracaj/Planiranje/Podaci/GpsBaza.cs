using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Podaci
{
    // Odluka korisnika 13.12.2026: poslednja GPS pozicija svakog vozila se čuva u bazi (planiranje.OP_LokomotivaGps, skripta OP_075),
    // da bi planiranje imalo poziciju i kad GPS servis ne odgovara ili vozilo dugo nema zapis.
    // Sve je „najbolje što može“: bez tabele (skripta nije puštena) ili kod greške baze ništa se ne čuva i ništa se ne vraća.
    internal static class GpsBaza
    {
        private static bool? ima;

        private static bool Ima(SqlConnection c)
        {
            if (!ima.HasValue)
                ima = !Db.Table(c, null, "SELECT OBJECT_ID(N'planiranje.OP_LokomotivaGps', N'U') AS id").Rows[0].IsNull("id");
            return ima.Value;
        }

        // Novija pozicija zamenjuje staru; starija (npr. iz keša u memoriji) ne prepisuje noviju.
        internal static void Sacuvaj(IEnumerable<PozicijaLokomotive> pozicije)
        {
            List<PozicijaLokomotive> lista = pozicije.Where(p => p.ImaPoziciju && p.IdVozila > 0).ToList();
            if (lista.Count == 0) return;
            try
            {
                using (SqlConnection c = Db.Open())
                {
                    if (!Ima(c)) return;
                    using (SqlTransaction tx = c.BeginTransaction())
                    {
                        try
                        {
                            foreach (PozicijaLokomotive p in lista)
                            {
                                object vreme = p.Vreme.HasValue ? (object)p.Vreme.Value : DBNull.Value;
                                using (var cmd = Db.Command(c, tx,
                                    "UPDATE planiranje.OP_LokomotivaGps SET Oznaka=@o, Model=@m, Lat=@lat, Lon=@lon, Vreme=@v, Brzina=@b, Smer=@s, Upisano=SYSDATETIME() " +
                                    "WHERE IdVozila=@i AND (Vreme IS NULL OR @v IS NULL OR Vreme <= @v); " +
                                    "IF NOT EXISTS (SELECT 1 FROM planiranje.OP_LokomotivaGps WHERE IdVozila=@i) " +
                                    "INSERT planiranje.OP_LokomotivaGps (IdVozila, Oznaka, Model, Lat, Lon, Vreme, Brzina, Smer) VALUES (@i, @o, @m, @lat, @lon, @v, @b, @s);",
                                    "@i", p.IdVozila, "@o", (object)(p.Oznaka ?? ""), "@m", (object)p.Model, "@lat", p.Lat.Value, "@lon", p.Lon.Value, "@v", vreme,
                                    "@b", (object)p.Brzina, "@s", (object)p.Smer))
                                    cmd.ExecuteNonQuery();
                            }
                            tx.Commit();
                        }
                        catch { tx.Rollback(); throw; }
                    }
                }
            }
            catch (Exception) { }
        }

        // Poslednje sačuvane pozicije (sve). Vreme je vreme GPS zapisa, pa ponuda vidi koliko je pozicija stara.
        internal static List<PozicijaLokomotive> Poslednje()
        {
            var lista = new List<PozicijaLokomotive>();
            try
            {
                using (SqlConnection c = Db.Open())
                {
                    if (!Ima(c)) return lista;
                    foreach (DataRow r in Db.Table(c, null, "SELECT IdVozila, Oznaka, Model, Lat, Lon, Vreme, Brzina, Smer FROM planiranje.OP_LokomotivaGps").Rows)
                        lista.Add(new PozicijaLokomotive
                        {
                            IdVozila = Convert.ToInt32(r["IdVozila"]),
                            Oznaka = Convert.ToString(r["Oznaka"]),
                            Model = r.IsNull("Model") ? null : Convert.ToString(r["Model"]),
                            Lat = Convert.ToDouble(r["Lat"]),
                            Lon = Convert.ToDouble(r["Lon"]),
                            Vreme = r.IsNull("Vreme") ? (DateTime?)null : Convert.ToDateTime(r["Vreme"]),
                            Brzina = r.IsNull("Brzina") ? (double?)null : Convert.ToDouble(r["Brzina"]),
                            Smer = r.IsNull("Smer") ? (double?)null : Convert.ToDouble(r["Smer"])
                        });
                }
            }
            catch (Exception) { }
            return lista;
        }
    }
}
