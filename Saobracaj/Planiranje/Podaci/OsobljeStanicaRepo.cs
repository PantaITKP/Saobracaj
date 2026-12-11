using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // Pravilo 8.14 (matična stanica na dan): premeštaj u drugu stanicu (PREMESTAJ) i teren (TEREN) po periodu Od–Do (OP_053).
    // Period koji pokriva dan ima prednost nad stalnom matičnom stanicom iz OP_OsobljePlan.
    internal static class OsobljeStanicaRepo
    {
        internal const string Premestaj = "PREMESTAJ";
        internal const string Teren = "TEREN";

        private const string Kolone = "x.ID, x.DeSifra, x.StanicaID, x.[Od], x.[Do], x.Vrsta, x.Napomena";

        private static bool? postoji;

        // Baza bez OP_053 nema tabelu; tada važi samo stalna matična stanica (i stari Teren).
        internal static bool Postoji
        {
            get
            {
                if (!postoji.HasValue)
                    using (var c = Db.Open())
                        postoji = !Db.Table(c, null, "SELECT OBJECT_ID(N'planiranje.OP_OsobljeStanica', N'U') AS o").Rows[0].IsNull("o");
                return postoji.Value;
            }
        }

        private static PeriodStanice Period(DataRow r)
        {
            return new PeriodStanice
            {
                ID = Convert.ToInt32(r["ID"]),
                DeSifra = Convert.ToInt32(r["DeSifra"]),
                StanicaID = Convert.ToInt32(r["StanicaID"]),
                Od = Convert.ToDateTime(r["Od"]).Date,
                Do = r.IsNull("Do") ? (DateTime?)null : Convert.ToDateTime(r["Do"]).Date,
                Vrsta = Convert.ToString(r["Vrsta"]),
                Napomena = r.IsNull("Napomena") ? null : Convert.ToString(r["Napomena"])
            };
        }

        // Tab Osobe: periodi izabrane osobe sa nazivom stanice, najnoviji prvi.
        internal static DataTable ZaOsobu(int deSifra)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT x.ID, x.DeSifra, x.StanicaID, s.Naziv AS Stanica, x.[Od], x.[Do], CASE x.Vrsta WHEN N'TEREN' THEN N'Teren' ELSE N'Premeštaj' END AS Vrsta, " +
                    "x.Napomena, x.Kreirao FROM planiranje.OP_OsobljeStanica x LEFT JOIN planiranje.OP_Stanice s ON s.ID = x.StanicaID " +
                    "WHERE x.DeSifra = @d ORDER BY x.[Od] DESC, x.ID DESC", "@d", deSifra);
        }

        // Periodi svih osoba koji dodiruju period (gantogram, ponuda osoblja).
        internal static List<PeriodStanice> ZaPeriod(DateTime od, DateTime doDatuma)
        {
            if (!Postoji) return new List<PeriodStanice>();
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT " + Kolone + " FROM planiranje.OP_OsobljeStanica x WHERE x.[Od] <= @do AND (x.[Do] IS NULL OR x.[Do] >= @od)",
                    "@od", od.Date, "@do", doDatuma.Date).Rows.Cast<DataRow>().Select(Period).ToList();
        }

        // Svi periodi jedne osobe (za poništavanje izmene na gantogramu).
        internal static List<PeriodStanice> Stanje(int deSifra)
        {
            using (var c = Db.Open())
                return Stanje(c, null, deSifra);
        }

        private static List<PeriodStanice> Stanje(SqlConnection c, SqlTransaction tx, int deSifra)
        {
            return Db.Table(c, tx, "SELECT " + Kolone + " FROM planiranje.OP_OsobljeStanica x WHERE x.DeSifra = @d", "@d", deSifra)
                .Rows.Cast<DataRow>().Select(Period).ToList();
        }

        // Matična stanica po osobi i danu iz OP_fMaticnaPeriod (period iz OP_OsobljeStanica, inače stalna matična).
        internal static Dictionary<(int DeSifra, DateTime Datum), int> MaticnaZaPeriod(DateTime od, DateTime doDatuma)
        {
            var d = new Dictionary<(int DeSifra, DateTime Datum), int>();
            if (!Postoji) return d;
            using (var c = Db.Open())
                foreach (DataRow r in Db.Table(c, null, "SELECT DeSifra, Datum, StanicaID FROM planiranje.OP_fMaticnaPeriod(@od, @do) WHERE StanicaID IS NOT NULL",
                    "@od", od.Date, "@do", doDatuma.Date).Rows)
                    d[(Convert.ToInt32(r["DeSifra"]), Convert.ToDateTime(r["Datum"]).Date)] = Convert.ToInt32(r["StanicaID"]);
            return d;
        }

        // Novi period u transakciji: preklopljeni periodi iste osobe se skraćuju, a period koji obuhvata novi deli se na dva
        // (kao TurnusiRepo.Dodeli – osoba u jednom danu ima jednu stanicu). Vraća ID novog perioda.
        internal static int Dodaj(int deSifra, int stanicaId, DateTime od, DateTime? doDatuma, string vrsta, string napomena)
        {
            if (doDatuma.HasValue && doDatuma.Value.Date < od.Date) throw new InvalidOperationException("Kraj perioda ne može biti pre početka.");
            OsobljeRepo.ObezbediPlan(deSifra);
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    int id = Dodaj(c, tx, deSifra, stanicaId, od.Date, doDatuma?.Date, vrsta, napomena);
                    tx.Commit();
                    return id;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        private static int Dodaj(SqlConnection c, SqlTransaction tx, int deSifra, int stanicaId, DateTime od, DateTime? doDatuma, string vrsta, string napomena)
        {
            Db.Lock(c, tx, "OP_OsobljeStanica_" + deSifra);
            foreach (PeriodStanice p in Stanje(c, tx, deSifra).Where(p => p.Od <= (doDatuma ?? DateTime.MaxValue.Date) && (!p.Do.HasValue || p.Do.Value >= od)))
            {
                bool pocinjePre = p.Od < od;
                bool trajePosle = doDatuma.HasValue && (!p.Do.HasValue || p.Do.Value > doDatuma.Value);
                if (pocinjePre && trajePosle)
                {
                    // Novi period je unutar starog: stari se deli na deo pre i deo posle.
                    Izvrsi(c, tx, "UPDATE planiranje.OP_OsobljeStanica SET [Do]=@do WHERE ID=@id", "@do", od.AddDays(-1), "@id", p.ID);
                    Izvrsi(c, tx, "INSERT planiranje.OP_OsobljeStanica (DeSifra, StanicaID, [Od], [Do], Vrsta, Napomena, Kreirao) VALUES (@d, @s, @od, @do, @v, @n, @k)",
                        "@d", deSifra, "@s", p.StanicaID, "@od", doDatuma.Value.AddDays(1), "@do", (object)p.Do, "@v", p.Vrsta, "@n", (object)p.Napomena, "@k", PlaniranjeDb.Korisnik);
                }
                else if (pocinjePre)
                    Izvrsi(c, tx, "UPDATE planiranje.OP_OsobljeStanica SET [Do]=@do WHERE ID=@id", "@do", od.AddDays(-1), "@id", p.ID);
                else if (trajePosle)
                    Izvrsi(c, tx, "UPDATE planiranje.OP_OsobljeStanica SET [Od]=@od WHERE ID=@id", "@od", doDatuma.Value.AddDays(1), "@id", p.ID);
                else
                    Izvrsi(c, tx, "DELETE planiranje.OP_OsobljeStanica WHERE ID=@id", "@id", p.ID);
            }
            using (var cmd = Db.Command(c, tx,
                "INSERT planiranje.OP_OsobljeStanica (DeSifra, StanicaID, [Od], [Do], Vrsta, Napomena, Kreirao) VALUES (@d, @s, @od, @do, @v, @n, @k); SELECT CAST(SCOPE_IDENTITY() AS int);",
                "@d", deSifra, "@s", stanicaId, "@od", od, "@do", (object)doDatuma, "@v", vrsta, "@n", (object)napomena, "@k", PlaniranjeDb.Korisnik))
                return Convert.ToInt32(cmd.ExecuteScalar());
        }

        // Pomeranje ili razvlačenje perioda na gantogramu: isti period sa novim Od–Do (ostali periodi se skraćuju kao kod Dodaj).
        internal static void Izmeni(int id, DateTime od, DateTime? doDatuma)
        {
            if (doDatuma.HasValue && doDatuma.Value.Date < od.Date) throw new InvalidOperationException("Kraj perioda ne može biti pre početka.");
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    DataTable t = Db.Table(c, tx, "SELECT " + Kolone + " FROM planiranje.OP_OsobljeStanica x WHERE x.ID = @id", "@id", id);
                    if (t.Rows.Count == 0) throw new DBConcurrencyException(PlaniranjeDb.PorukaKonkurentnost);
                    PeriodStanice p = Period(t.Rows[0]);
                    Izvrsi(c, tx, "DELETE planiranje.OP_OsobljeStanica WHERE ID=@id", "@id", id);
                    Dodaj(c, tx, p.DeSifra, p.StanicaID, od.Date, doDatuma?.Date, p.Vrsta, p.Napomena);
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Tab Osobe, panel u režimu TEREN: nov zapis TEREN ili izmena postojećeg (isti ID se zamenjuje, kao Izmeni), u transakciji pozivaoca.
        internal static int SacuvajTeren(SqlConnection c, SqlTransaction tx, int deSifra, int? postojeciId, int stanicaId, DateTime od, DateTime? doDatuma, string napomena)
        {
            if (doDatuma.HasValue && doDatuma.Value.Date < od.Date) throw new InvalidOperationException("Kraj perioda ne može biti pre početka.");
            if (postojeciId.HasValue)
                Izvrsi(c, tx, "DELETE planiranje.OP_OsobljeStanica WHERE ID=@id AND DeSifra=@d AND Vrsta=N'TEREN'", "@id", postojeciId.Value, "@d", deSifra);
            return Dodaj(c, tx, deSifra, stanicaId, od.Date, doDatuma?.Date, Teren, napomena);
        }

        // Teren odčekiran: zapis TEREN koji važi danas se zatvara (Do = juče, a ako je počeo danas Do = danas); ništa se ne briše.
        // Vraća broj zatvorenih zapisa.
        internal static int ZatvoriTeren(SqlConnection c, SqlTransaction tx, int deSifra)
        {
            DateTime danas = DateTime.Today;
            using (var cmd = Db.Command(c, tx,
                "UPDATE planiranje.OP_OsobljeStanica SET [Do] = CASE WHEN [Od] <= @juce THEN @juce ELSE [Od] END " +
                "WHERE DeSifra=@d AND Vrsta=N'TEREN' AND [Od] <= @danas AND ([Do] IS NULL OR [Do] >= @danas)",
                "@juce", danas.AddDays(-1), "@danas", danas, "@d", deSifra))
                return cmd.ExecuteNonQuery();
        }

        internal static void Obrisi(int id)
        {
            using (var c = Db.Open())
                Izvrsi(c, null, "DELETE planiranje.OP_OsobljeStanica WHERE ID=@id", "@id", id);
        }

        // Poništavanje (Ctrl+Z na gantogramu): periodi osobe se vraćaju na sačuvano stanje.
        internal static void Vrati(int deSifra, IList<PeriodStanice> stanje)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "OP_OsobljeStanica_" + deSifra);
                    Izvrsi(c, tx, "DELETE planiranje.OP_OsobljeStanica WHERE DeSifra=@d", "@d", deSifra);
                    foreach (PeriodStanice p in stanje)
                        Izvrsi(c, tx, "INSERT planiranje.OP_OsobljeStanica (DeSifra, StanicaID, [Od], [Do], Vrsta, Napomena, Kreirao) VALUES (@d, @s, @od, @do, @v, @n, @k)",
                            "@d", deSifra, "@s", p.StanicaID, "@od", p.Od, "@do", (object)p.Do, "@v", p.Vrsta, "@n", (object)p.Napomena, "@k", PlaniranjeDb.Korisnik);
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        private static void Izvrsi(SqlConnection c, SqlTransaction tx, string sql, params object[] args)
        {
            using (var cmd = Db.Command(c, tx, sql, args)) cmd.ExecuteNonQuery();
        }
    }
}
