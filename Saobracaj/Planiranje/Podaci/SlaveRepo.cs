using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // Red šifarnika slava (planiranje.OP_Slava, OP_068).
    internal sealed class SlavaRed
    {
        internal string Naziv;
        internal int? Dan;
        internal int? Mesec;
        internal string Pokretna;       // LS, ST … (planiranje.OP_SlavaPokretna); null = nepokretna
        internal bool Aktivna = true;
    }

    // Izmena slave radnika iz tabele: stara i nova slava (null = bez slave) i napomena.
    internal sealed class IzmenaSlaveRadnika
    {
        internal int DeSifra;
        internal string Naziv;
        internal int? StaraSlavaID;
        internal int? NovaSlavaID;
        internal string Napomena;
    }

    // Krsne slave (OP_068): šifarnik (OP_Slava, OP_SlavaPokretna) i slava radnika (OP_OsobljeSlava). dbo.Delavci se samo čita.
    // Dan slave je u planu turnusa odsustvo SL (izvor SLAVA u OP_vOdsustvoPlan); posle promene slave radnika plan se usklađuje
    // od sutra (TurnusPlanRepo.UskladiPosleSlave) – ručni i potvrđeni dani se samo navode.
    internal static class SlaveRepo
    {
        internal static bool Postoji()
        {
            using (var c = Db.Open())
                using (var cmd = Db.Command(c, null, "SELECT CASE WHEN OBJECT_ID(N'planiranje.OP_OsobljeSlava', N'U') IS NULL OR OBJECT_ID(N'planiranje.OP_fDatumSlave', N'FN') IS NULL THEN 0 ELSE 1 END"))
                    return Convert.ToInt32(cmd.ExecuteScalar()) == 1;
        }

        // Aktivni zaposleni (dbo.Delavci, DeSifStat A / G) sa slavom; Datum se popunjava u formi iz šifarnika.
        internal static DataTable Radnici()
        {
            using (var c = Db.Open())
                return Radnici(c, null);
        }

        internal static DataTable Radnici(SqlConnection c, SqlTransaction tx)
        {
            return Db.Table(c, tx,
                    "SELECT d.DeSifra, RTRIM(d.DeIme) + N' ' + RTRIM(d.DePriimek) AS Zaposleni, os.SlavaID, CAST(NULL AS nvarchar(60)) AS Datum, os.Napomena " +
                    "FROM dbo.Delavci d LEFT JOIN planiranje.OP_OsobljeSlava os ON os.DeSifra = d.DeSifra " +
                    "WHERE d.DeSifStat = 'A' OR d.DeSifStat = 'G' ORDER BY RTRIM(d.DePriimek), RTRIM(d.DeIme)");
        }

        // Šifarnik sa brojem radnika, datumom ove godine (za kolonu Datum radnika) i datumom izabrane godine.
        internal static DataTable Slave(int godina)
        {
            using (var c = Db.Open())
                return Slave(c, null, godina);
        }

        internal static DataTable Slave(SqlConnection c, SqlTransaction tx, int godina)
        {
            return Db.Table(c, tx,
                    "SELECT s.ID, s.Naziv, s.Dan, s.Mesec, s.Pokretna, p.Naziv AS PokretnaNaziv, s.Aktivna, " +
                    "(SELECT COUNT(*) FROM planiranje.OP_OsobljeSlava o WHERE o.SlavaID = s.ID) AS Radnika, " +
                    "CAST(planiranje.OP_fDatumSlave(s.ID, YEAR(GETDATE())) AS datetime) AS DatumOveGodine, " +
                    "CAST(planiranje.OP_fDatumSlave(s.ID, @g) AS datetime) AS DatumGodine, s.Izmenio, s.DatumIzmene " +
                    "FROM planiranje.OP_Slava s LEFT JOIN planiranje.OP_SlavaPokretna p ON p.Kod = s.Pokretna ORDER BY s.Naziv", "@g", godina);
        }

        internal static DataTable Pokretne()
        {
            using (var c = Db.Open())
                return Db.Table(c, null, "SELECT Kod, Naziv, PomakOdUskrsa FROM planiranje.OP_SlavaPokretna ORDER BY PomakOdUskrsa");
        }

        private static void Proveri(SlavaRed r)
        {
            string greska = KrsnaSlava.Proveri(r.Naziv, r.Dan, r.Mesec, r.Pokretna);
            if (greska != null) throw new FormatException(greska);
        }

        private static void ProveriNaziv(SqlConnection c, SqlTransaction tx, string naziv, int? osimID)
        {
            using (var cmd = Db.Command(c, tx, "SELECT COUNT(*) FROM planiranje.OP_Slava WHERE Naziv = @n AND (@id IS NULL OR ID <> @id)", "@n", naziv.Trim(), "@id", (object)osimID))
                if (Convert.ToInt32(cmd.ExecuteScalar()) > 0) throw new FormatException("Slava „" + naziv.Trim() + "“ već postoji u šifarniku.");
        }

        internal static int Dodaj(SlavaRed r)
        {
            using (var c = Db.Open())
                return Dodaj(c, null, r);
        }

        internal static int Dodaj(SqlConnection c, SqlTransaction tx, SlavaRed r)
        {
            Proveri(r);
            ProveriNaziv(c, tx, r.Naziv, null);
            using (var cmd = Db.Command(c, tx,
                "INSERT planiranje.OP_Slava (Naziv, Dan, Mesec, Pokretna, Aktivna, Izmenio, DatumIzmene) VALUES (@n, @d, @m, @p, @a, @k, GETDATE()); " +
                "SELECT CAST(SCOPE_IDENTITY() AS int);",
                "@n", r.Naziv.Trim(), "@d", (object)r.Dan, "@m", (object)r.Mesec, "@p", (object)(string.IsNullOrWhiteSpace(r.Pokretna) ? null : r.Pokretna.Trim()),
                "@a", r.Aktivna, "@k", PlaniranjeDb.Korisnik))
                return Convert.ToInt32(cmd.ExecuteScalar());
        }

        // Izmena reda šifarnika; vraća radnike čija se slava pomerila (datum ili pokretni praznik) – njihov plan se usklađuje.
        internal static List<int> Sacuvaj(int id, SlavaRed r)
        {
            Proveri(r);
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    List<int> radnici = Sacuvaj(c, tx, id, r);
                    tx.Commit();
                    return radnici;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        internal static List<int> Sacuvaj(SqlConnection c, SqlTransaction tx, int id, SlavaRed r)
        {
            Proveri(r);
            ProveriNaziv(c, tx, r.Naziv, id);
            DataTable stara = Db.Table(c, tx, "SELECT Dan, Mesec, Pokretna FROM planiranje.OP_Slava WITH (UPDLOCK) WHERE ID = @id", "@id", id);
            if (stara.Rows.Count == 0) throw new DBConcurrencyException("Slava je u međuvremenu obrisana. Osvežite prikaz.");
            DataRow s = stara.Rows[0];
            string pok = string.IsNullOrWhiteSpace(r.Pokretna) ? null : r.Pokretna.Trim();
            bool pomerena = !Equals(s.IsNull("Dan") ? (int?)null : Convert.ToInt32(s["Dan"]), r.Dan)
                         || !Equals(s.IsNull("Mesec") ? (int?)null : Convert.ToInt32(s["Mesec"]), r.Mesec)
                         || (s.IsNull("Pokretna") ? null : Convert.ToString(s["Pokretna"]).Trim()) != pok;
            using (var cmd = Db.Command(c, tx,
                "UPDATE planiranje.OP_Slava SET Naziv = @n, Dan = @d, Mesec = @m, Pokretna = @p, Aktivna = @a, Izmenio = @k, DatumIzmene = GETDATE() WHERE ID = @id",
                "@n", r.Naziv.Trim(), "@d", (object)r.Dan, "@m", (object)r.Mesec, "@p", (object)pok, "@a", r.Aktivna, "@k", PlaniranjeDb.Korisnik, "@id", id))
                cmd.ExecuteNonQuery();
            return pomerena
                ? Db.Table(c, tx, "SELECT DeSifra FROM planiranje.OP_OsobljeSlava WHERE SlavaID = @id", "@id", id).Rows.Cast<DataRow>().Select(x => Convert.ToInt32(x["DeSifra"])).ToList()
                : new List<int>();
        }

        // Deaktivirana slava se ne nudi za nov izbor; radnici koji je već imaju ostaju (dan slave i dalje važi).
        internal static void PostaviAktivna(int id, bool aktivna)
        {
            using (var c = Db.Open())
            using (var cmd = Db.Command(c, null, "UPDATE planiranje.OP_Slava SET Aktivna = @a, Izmenio = @k, DatumIzmene = GETDATE() WHERE ID = @id",
                                        "@a", aktivna, "@k", PlaniranjeDb.Korisnik, "@id", id))
                if (cmd.ExecuteNonQuery() != 1) throw new DBConcurrencyException("Slava je u međuvremenu obrisana. Osvežite prikaz.");
        }

        // Brisanje samo slave koja nije dodeljena nijednom radniku.
        internal static void Obrisi(int id)
        {
            using (var c = Db.Open())
            using (var cmd = Db.Command(c, null,
                "DELETE FROM planiranje.OP_Slava WHERE ID = @id AND NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljeSlava o WHERE o.SlavaID = @id)", "@id", id))
                if (cmd.ExecuteNonQuery() != 1)
                    throw new DBConcurrencyException("Slava je dodeljena radnicima (ili je već obrisana) – može samo da se deaktivira.");
        }

        // Upis slava radnika u jednoj transakciji. Stara slava mora biti ista kao u bazi (inače ju je promenio drugi korisnik).
        // Vraća radnike kojima se slava promenila (za usklađivanje plana od sutra).
        internal static List<int> SacuvajRadnike(IList<IzmenaSlaveRadnika> izmene)
        {
            if (izmene == null || izmene.Count == 0) return new List<int>();
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    List<int> p = SacuvajRadnike(c, tx, izmene);
                    tx.Commit();
                    return p;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        internal static List<int> SacuvajRadnike(SqlConnection c, SqlTransaction tx, IList<IzmenaSlaveRadnika> izmene)
        {
            var promenjeni = new List<int>();
            if (izmene == null) return promenjeni;
            foreach (IzmenaSlaveRadnika z in izmene)
            {
                object sada;
                using (var cmd = Db.Command(c, tx, "SELECT SlavaID FROM planiranje.OP_OsobljeSlava WITH (UPDLOCK) WHERE DeSifra = @d", "@d", z.DeSifra))
                    sada = cmd.ExecuteScalar();
                int? uBazi = sada == null || sada == DBNull.Value ? (int?)null : Convert.ToInt32(sada);
                if (uBazi != z.StaraSlavaID)
                    throw new DBConcurrencyException("Slavu radnika " + z.Naziv + " je u međuvremenu promenio drugi korisnik. Osvežite prikaz.");
                string napomena = string.IsNullOrWhiteSpace(z.Napomena) ? null : z.Napomena.Trim();
                if (napomena != null && napomena.Length > 300) throw new FormatException("Napomena (" + z.Naziv + ") može imati najviše 300 znakova.");
                if (!z.NovaSlavaID.HasValue)
                {
                    if (uBazi.HasValue)
                        using (var cmd = Db.Command(c, tx, "DELETE FROM planiranje.OP_OsobljeSlava WHERE DeSifra = @d", "@d", z.DeSifra))
                            cmd.ExecuteNonQuery();
                }
                else if (uBazi.HasValue)
                {
                    using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_OsobljeSlava SET SlavaID = @s, Napomena = @n, Izmenio = @k, DatumIzmene = GETDATE() WHERE DeSifra = @d",
                                                "@s", z.NovaSlavaID.Value, "@n", (object)napomena, "@k", PlaniranjeDb.Korisnik, "@d", z.DeSifra))
                        cmd.ExecuteNonQuery();
                }
                else
                {
                    using (var cmd = Db.Command(c, tx, "INSERT planiranje.OP_OsobljeSlava (DeSifra, SlavaID, Napomena, Izmenio, DatumIzmene) VALUES (@d, @s, @n, @k, GETDATE())",
                                                "@d", z.DeSifra, "@s", z.NovaSlavaID.Value, "@n", (object)napomena, "@k", PlaniranjeDb.Korisnik))
                        cmd.ExecuteNonQuery();
                }
                if (uBazi != z.NovaSlavaID) promenjeni.Add(z.DeSifra);
            }
            return promenjeni;
        }
    }
}
