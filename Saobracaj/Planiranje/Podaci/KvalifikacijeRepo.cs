using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Kontrole;

namespace Saobracaj.Planiranje.Podaci
{
    internal sealed class PodaciMatrice
    {
        internal List<RadnikMatrice> Radnici;
        internal List<RedMatrice> Redovi;
        internal List<StavkaMatrice> Stavke;
    }

    // Mesto na pruzi iz OP_PrugaMesto (samo mesta sa stanicom), za izbor dela pruge.
    internal sealed class MestoNaPruzi
    {
        internal int PrugaID;
        internal int RB;
        internal int StanicaID;
        internal string Naziv;
    }

    // Matrice poznavanja pruga i serija. Red postoji = čekirano, VaziDo NULL = trajno.
    // Dorada 2: radnici iz OP_OsobljePlan; poznavanje serija je OP_OsobljeLokomotiva (LokomotivaID = ID serije);
    // pruga ima deo Od–Do (OdStanicaID, DoStanicaID). OP_OsobljeSerija se više ne čita.
    internal static class KvalifikacijeRepo
    {
        private static List<RadnikMatrice> Radnici(SqlConnection c, string uslov)
        {
            return Db.Table(c, null,
                    "SELECT p.DeSifra, RTRIM(d.DePriimek) + N' ' + RTRIM(d.DeIme) AS Naziv, p.Masinovodja, p.Manevrista, p.MasinovodjaManevre " +
                    "FROM planiranje.OP_OsobljePlan p JOIN dbo.Delavci d ON d.DeSifra = p.DeSifra " +
                    "WHERE p.Aktivan = 1 AND (" + uslov + ") ORDER BY Naziv")
                .Rows.Cast<DataRow>().Select(r => new RadnikMatrice
                {
                    DeSifra = Convert.ToInt32(r["DeSifra"]),
                    Naziv = Db.Text(r, "Naziv"),
                    Masinovodja = Convert.ToBoolean(r["Masinovodja"]),
                    Manevrista = Convert.ToBoolean(r["Manevrista"]),
                    MasinovodjaManevre = Convert.ToBoolean(r["MasinovodjaManevre"])
                }).ToList();
        }

        private static List<RedMatrice> Redovi(SqlConnection c, string sql)
        {
            return Db.Table(c, null, sql).Rows.Cast<DataRow>().Select(r => new RedMatrice { ID = Convert.ToInt32(r["ID"]), Naziv = Db.Text(r, "Naziv") }).ToList();
        }

        // Kolone OdID/DoID su opcione (ima ih samo matrica pruga).
        private static List<StavkaMatrice> Stavke(SqlConnection c, string sql)
        {
            DataTable t = Db.Table(c, null, sql);
            bool deo = t.Columns.Contains("OdID") && t.Columns.Contains("DoID");
            return t.Rows.Cast<DataRow>().Select(r => new StavkaMatrice
            {
                DeSifra = Convert.ToInt32(r["DeSifra"]),
                RedID = Convert.ToInt32(r["RedID"]),
                VaziDo = r.IsNull("VaziDo") ? (DateTime?)null : Convert.ToDateTime(r["VaziDo"]),
                Napomena = r.IsNull("Napomena") ? null : Convert.ToString(r["Napomena"]),
                OdID = !deo || r.IsNull("OdID") ? (int?)null : Convert.ToInt32(r["OdID"]),
                DoID = !deo || r.IsNull("DoID") ? (int?)null : Convert.ToInt32(r["DoID"])
            }).ToList();
        }

        // Pruge aktuelne (VAZECA) verzije registra.
        private const string UslovVazecePruge =
            "JOIN planiranje.OP_RegistarVerzija v ON v.ID = p.RegistarVerzijaID WHERE v.Status = N'VAZECA' AND p.Aktivna = 1";

        internal static PodaciMatrice Pruge()
        {
            using (var c = Db.Open())
                return new PodaciMatrice
                {
                    Radnici = Radnici(c, "p.Masinovodja = 1"),
                    Redovi = Redovi(c,
                        "SELECT p.ID, ISNULL(CAST(" + RegistarRepo.BrojPruge + " AS nvarchar(10)) + N'. ', N'') + p.Naziv + ISNULL(N' (' + p.Sifra + N')', N'') AS Naziv FROM planiranje.OP_Pruga p " +
                        UslovVazecePruge + " ORDER BY CASE WHEN p.RedniBroj IS NULL THEN 1 ELSE 0 END, " + RegistarRepo.BrojPruge + ", p.Naziv"),
                    Stavke = Stavke(c, "SELECT DeSifra, PrugaID AS RedID, VaziDo, Napomena, OdStanicaID AS OdID, DoStanicaID AS DoID FROM planiranje.OP_OsobljePruga")
                };
        }

        // Mesta sa stanicom na prugama aktuelne verzije registra, poređana po RB (za dijalog „Poznavanje pruge“ i podrazumevane Od/Do).
        internal static List<MestoNaPruzi> MestaPruga()
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                        "SELECT m.PrugaID, m.RB, m.StanicaID, m.Naziv FROM planiranje.OP_PrugaMesto m " +
                        "JOIN planiranje.OP_Pruga p ON p.ID = m.PrugaID " + UslovVazecePruge + " AND m.StanicaID IS NOT NULL " +
                        "ORDER BY m.PrugaID, m.RB")
                    .Rows.Cast<DataRow>().Select(r => new MestoNaPruzi
                    {
                        PrugaID = Convert.ToInt32(r["PrugaID"]),
                        RB = Convert.ToInt32(r["RB"]),
                        StanicaID = Convert.ToInt32(r["StanicaID"]),
                        Naziv = Db.Text(r, "Naziv")
                    }).ToList();
        }

        // Poznavanje serija: aktivne serije, „Oznaka – Opis“, vrsta vuče i broj aktivnih lokomotiva.
        internal static PodaciMatrice Serije()
        {
            using (var c = Db.Open())
                return new PodaciMatrice
                {
                    Radnici = Radnici(c, "p.Masinovodja = 1 OR p.Manevrista = 1 OR p.MasinovodjaManevre = 1"),
                    Redovi = Redovi(c,
                        "SELECT s.ID, s.Oznaka + ISNULL(N' – ' + NULLIF(RTRIM(s.Opis), N''), N'') " +
                        "+ CASE s.VrstaVuce WHEN 'E' THEN N' · E' WHEN 'D' THEN N' · D' ELSE N'' END " +
                        "+ N' (' + CAST((SELECT COUNT(*) FROM planiranje.OP_Lokomotive l WHERE l.SerijaID = s.ID AND l.Aktivna = 1) AS nvarchar(10)) + N' lok.)' AS Naziv " +
                        "FROM planiranje.OP_SerijeLokomotiva s WHERE s.Aktivna = 1 ORDER BY s.Oznaka"),
                    Stavke = Stavke(c, "SELECT DeSifra, LokomotivaID AS RedID, VaziDo, Napomena FROM planiranje.OP_OsobljeLokomotiva")
                };
        }

        // Pruge: deo Od–Do je u stavci (OdID/DoID, ID stanica). Ćelija bez dela (ne bi trebalo da se desi – matrica
        // novu ćeliju puni celom prugom) pri upisu dobija celu prugu: prvo i poslednje mesto sa stanicom po RB.
        internal static void SacuvajPruge(IzmeneMatrice iz)
        {
            if (!iz.Ima) return;
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    foreach (StavkaMatrice s in iz.Brisi)
                        Izvrsi(c, tx, "DELETE planiranje.OP_OsobljePruga WHERE DeSifra=@d AND PrugaID=@r", "@d", s.DeSifra, "@r", s.RedID);
                    foreach (StavkaMatrice s in iz.Upisi)
                    {
                        bool zadat = s.OdID.HasValue && s.DoID.HasValue;
                        Izvrsi(c, tx,
                            "IF EXISTS (SELECT 1 FROM planiranje.OP_OsobljePruga WHERE DeSifra=@d AND PrugaID=@r) " +
                            "UPDATE planiranje.OP_OsobljePruga SET VaziDo=@v, Napomena=@n, " +
                            "OdStanicaID = CASE WHEN @zadat = 1 THEN @od ELSE ISNULL(OdStanicaID, (SELECT TOP 1 m.StanicaID FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID=@r AND m.StanicaID IS NOT NULL ORDER BY m.RB)) END, " +
                            "DoStanicaID = CASE WHEN @zadat = 1 THEN @do ELSE ISNULL(DoStanicaID, (SELECT TOP 1 m.StanicaID FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID=@r AND m.StanicaID IS NOT NULL ORDER BY m.RB DESC)) END " +
                            "WHERE DeSifra=@d AND PrugaID=@r " +
                            "ELSE INSERT planiranje.OP_OsobljePruga (DeSifra, PrugaID, VaziDo, Napomena, OdStanicaID, DoStanicaID) VALUES (@d, @r, @v, @n, " +
                            "CASE WHEN @zadat = 1 THEN @od ELSE (SELECT TOP 1 m.StanicaID FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID=@r AND m.StanicaID IS NOT NULL ORDER BY m.RB) END, " +
                            "CASE WHEN @zadat = 1 THEN @do ELSE (SELECT TOP 1 m.StanicaID FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID=@r AND m.StanicaID IS NOT NULL ORDER BY m.RB DESC) END)",
                            "@d", s.DeSifra, "@r", s.RedID, "@v", (object)s.VaziDo, "@n", (object)s.Napomena,
                            "@zadat", zadat, "@od", (object)s.OdID, "@do", (object)s.DoID);
                    }
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        internal static void SacuvajSerije(IzmeneMatrice iz)
        {
            if (!iz.Ima) return;
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    foreach (StavkaMatrice s in iz.Brisi)
                        Izvrsi(c, tx, "DELETE planiranje.OP_OsobljeLokomotiva WHERE DeSifra=@d AND LokomotivaID=@r", "@d", s.DeSifra, "@r", s.RedID);
                    foreach (StavkaMatrice s in iz.Upisi)
                        Izvrsi(c, tx,
                            "IF EXISTS (SELECT 1 FROM planiranje.OP_OsobljeLokomotiva WHERE DeSifra=@d AND LokomotivaID=@r) " +
                            "UPDATE planiranje.OP_OsobljeLokomotiva SET VaziDo=@v, Napomena=@n WHERE DeSifra=@d AND LokomotivaID=@r " +
                            "ELSE INSERT planiranje.OP_OsobljeLokomotiva (DeSifra, LokomotivaID, VaziDo, Napomena) VALUES (@d, @r, @v, @n)",
                            "@d", s.DeSifra, "@r", s.RedID, "@v", (object)s.VaziDo, "@n", (object)s.Napomena);
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        private static void Izvrsi(SqlConnection c, SqlTransaction tx, string sql, params object[] args)
        {
            using (var cmd = Db.Command(c, tx, sql, args))
                cmd.ExecuteNonQuery();
        }
    }
}
