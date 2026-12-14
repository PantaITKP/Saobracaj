using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Podaci
{
    // Jedan red planiranje.OP_Smena (za poništavanje izmene).
    internal sealed class SmenaZapis
    {
        internal int DeSifra;
        internal DateTime Datum;
        internal string Vrsta;
        internal DateTime? Od;
        internal DateTime? Do;
        internal string Izvor;
        internal int? LokacijaPosleID;
        internal string Razlog;
        internal int? UmestoDeSifra;
        internal int? PlanDanID;        // smena iz plana turnusa (OP_062); vraća se pri poništavanju
    }

    // Stanje pogođenih redova pre izmene: po (osoba, dan) zapis ili null (reda nije bilo). Vrati ga vraća (Ctrl+Z / Ctrl+Y).
    internal sealed class StanjeSmena
    {
        internal readonly List<KeyValuePair<(int DeSifra, DateTime Datum), SmenaZapis>> Redovi = new List<KeyValuePair<(int DeSifra, DateTime Datum), SmenaZapis>>();
        internal string Opis;
    }

    // Na novom danu već postoji ručno uneta smena: forma pita korisnika, pa ponavlja upis sa prepisivanjem.
    internal sealed class RucnaSmenaPostojiException : Exception
    {
        internal RucnaSmenaPostojiException(string poruka) : base(poruka) { }
    }

    // Ručne izmene smena sa gantograma osoblja (ZADATAK_TURNUS_GANTOGRAM.md, 6.2). Jedna smena po osobi po danu početka
    // (UX_OP_Smena); svaka izmena je Izvor = RUCNO, koju ponovno generisanje ne dira (pravilo 8.8). Sve ide u transakciji,
    // a pre upisa se čuvaju pogođeni redovi da bi forma mogla da vrati izmenu.
    internal static class SmeneRepo
    {
        internal const string Rucno = "RUCNO";

        // Noćna je smena koja počinje između 17:00 i 05:00, ostale su dnevne.
        internal static string VrstaZa(DateTime od)
        {
            return od.Hour >= 17 || od.Hour < 5 ? "NOCNA" : "DNEVNA";
        }

        // Kolona OP_Smena.PlanDanID (OP_062).
        private static bool? imaPlanDan;
        private static bool ImaPlanDan(SqlConnection c, SqlTransaction tx)
        {
            if (imaPlanDan == true) return true;
            imaPlanDan = !Db.Table(c, tx, "SELECT COL_LENGTH('planiranje.OP_Smena', 'PlanDanID') AS x").Rows[0].IsNull("x");
            return imaPlanDan.Value;
        }

        private static SmenaZapis Zapis(SqlConnection c, SqlTransaction tx, int deSifra, DateTime datum)
        {
            DataTable t = Db.Table(c, tx,
                "SELECT DeSifra, Datum, Vrsta, [Od], [Do], Izvor, LokacijaPosleStanicaID, Razlog, UmestoDeSifra, " +
                (ImaPlanDan(c, tx) ? "PlanDanID" : "CAST(NULL AS int) AS PlanDanID") + " FROM planiranje.OP_Smena WHERE DeSifra=@d AND Datum=@dat",
                "@d", deSifra, "@dat", datum.Date);
            if (t.Rows.Count == 0) return null;
            DataRow r = t.Rows[0];
            return new SmenaZapis
            {
                DeSifra = deSifra, Datum = datum.Date, Vrsta = Convert.ToString(r["Vrsta"]),
                Od = r.IsNull("Od") ? (DateTime?)null : Convert.ToDateTime(r["Od"]), Do = r.IsNull("Do") ? (DateTime?)null : Convert.ToDateTime(r["Do"]),
                Izvor = Convert.ToString(r["Izvor"]), LokacijaPosleID = r.IsNull("LokacijaPosleStanicaID") ? (int?)null : Convert.ToInt32(r["LokacijaPosleStanicaID"]),
                Razlog = r.IsNull("Razlog") ? null : Convert.ToString(r["Razlog"]), UmestoDeSifra = r.IsNull("UmestoDeSifra") ? (int?)null : Convert.ToInt32(r["UmestoDeSifra"]),
                PlanDanID = r.IsNull("PlanDanID") ? (int?)null : Convert.ToInt32(r["PlanDanID"])
            };
        }

        private static void Sacuvaj(SqlConnection c, SqlTransaction tx, StanjeSmena stanje, int deSifra, DateTime datum)
        {
            if (stanje.Redovi.Any(x => x.Key.DeSifra == deSifra && x.Key.Datum == datum.Date)) return;
            stanje.Redovi.Add(new KeyValuePair<(int DeSifra, DateTime Datum), SmenaZapis>((deSifra, datum.Date), Zapis(c, tx, deSifra, datum)));
        }

        // OP_066: smena iz plana turnusa (PlanDanID) za prošli dan je zaključana – i okidačem TR_OP_Smena_ProsliDani; ovde se odbija
        // pre upisa, sa jasnom porukom (okidač prekida transakciju i njegova poruka bi se izgubila).
        internal static void ProveriProsluSmenuPlana(SqlConnection c, SqlTransaction tx, int deSifra, DateTime datum)
        {
            if (datum.Date >= DateTime.Today) return;
            if (Db.Table(c, tx, "SELECT TOP 1 ID FROM planiranje.OP_Smena WHERE DeSifra=@d AND Datum=@dat AND PlanDanID IS NOT NULL", "@d", deSifra, "@dat", datum.Date).Rows.Count > 0)
                throw new InvalidOperationException("Smena " + datum.ToString("dd.MM.yyyy.") + " je iz plana turnusa i dan je prošao – prošli dani se ne menjaju.");
        }

        private static void Upisi(SqlConnection c, SqlTransaction tx, int deSifra, DateTime datum, string vrsta, DateTime? od, DateTime? doVreme, string razlog, int? umesto)
        {
            ProveriProsluSmenuPlana(c, tx, deSifra, datum);
            using (var cmd = Db.Command(c, tx,
                "IF EXISTS (SELECT 1 FROM planiranje.OP_Smena WHERE DeSifra=@d AND Datum=@dat) " +
                "UPDATE planiranje.OP_Smena SET Vrsta=@v, [Od]=@od, [Do]=@do, Izvor=N'RUCNO', Razlog=@r, UmestoDeSifra=@u, Izmenio=@k WHERE DeSifra=@d AND Datum=@dat " +
                "ELSE INSERT planiranje.OP_Smena (DeSifra, Datum, Vrsta, [Od], [Do], Izvor, Razlog, UmestoDeSifra, Izmenio) VALUES (@d, @dat, @v, @od, @do, N'RUCNO', @r, @u, @k)",
                "@d", deSifra, "@dat", datum.Date, "@v", vrsta, "@od", (object)od, "@do", (object)doVreme, "@r", (object)razlog, "@u", (object)umesto, "@k", PlaniranjeDb.Korisnik))
                cmd.ExecuteNonQuery();
        }

        // Preklapanje sa drugom smenom iste osobe (osim redova koji se upravo menjaju) – tvrdo pravilo.
        private static void ProveriPreklapanje(SqlConnection c, SqlTransaction tx, int deSifra, DateTime od, DateTime doVreme, params DateTime[] osimDana)
        {
            DataTable t = Db.Table(c, tx,
                "SELECT TOP 1 Datum, [Od], [Do] FROM planiranje.OP_Smena WHERE DeSifra=@d AND Vrsta <> N'SLOBODAN' AND [Od] < @do AND [Do] > @od",
                "@d", deSifra, "@od", od, "@do", doVreme);
            foreach (DataRow r in t.Rows)
            {
                DateTime dan = Convert.ToDateTime(r["Datum"]).Date;
                if (osimDana.Any(x => x.Date == dan)) continue;
                throw new InvalidOperationException("Smena se preklapa sa smenom istog radnika " + Convert.ToDateTime(r["Od"]).ToString("dd.MM. HH:mm") + " – " + Convert.ToDateTime(r["Do"]).ToString("dd.MM. HH:mm") + ".");
            }
        }

        // Pomeranje, promena trajanja, prebacivanje na drugog radnika (zamena) i kopija.
        // Stari dan postaje SLOBODAN/RUCNO kad se početak pomeri na drugi dan ili drugog radnika (osim kod kopije);
        // TURNUS ili SLOBODAN na novom danu se prepisuje, a RUCNO samo uz prepisiRucnu (forma pita korisnika).
        internal static StanjeSmena Izmeni(int deSifra, DateTime stariDatum, int noviDeSifra, DateTime od, DateTime doVreme, bool kopija, string razlog, bool prepisiRucnu, string imeStarog, string imeNovog)
        {
            if (doVreme <= od) throw new InvalidOperationException("Kraj smene mora biti posle početka.");
            var stanje = new StanjeSmena();
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    foreach (int d in new[] { deSifra, noviDeSifra }.Distinct().OrderBy(x => x)) Db.Lock(c, tx, "OP_Osoba_" + d);
                    DateTime noviDan = od.Date;
                    bool istoMesto = noviDeSifra == deSifra && noviDan == stariDatum.Date;
                    SmenaZapis cilj = Zapis(c, tx, noviDeSifra, noviDan);
                    if (!istoMesto && cilj != null && cilj.Izvor == Rucno && cilj.Vrsta != "SLOBODAN" && !prepisiRucnu)
                        throw new RucnaSmenaPostojiException((imeNovog ?? "Radnik") + " već ima ručno unetu smenu " + Opis(cilj) + ". Prepisati je?");
                    ProveriPreklapanje(c, tx, noviDeSifra, od, doVreme, noviDan, noviDeSifra == deSifra && !kopija ? stariDatum : noviDan);
                    Sacuvaj(c, tx, stanje, deSifra, stariDatum);
                    Sacuvaj(c, tx, stanje, noviDeSifra, noviDan);
                    bool zamena = noviDeSifra != deSifra;
                    string r = razlog;
                    if (zamena && !kopija)
                        r = "Zamena: smena " + od.ToString("dd.MM. HH:mm") + " – " + doVreme.ToString("HH:mm") + " prelazi sa " + imeStarog + " na " + imeNovog + (string.IsNullOrEmpty(razlog) ? "" : " (" + razlog + ")");
                    if (!kopija && !istoMesto)
                        Upisi(c, tx, deSifra, stariDatum, "SLOBODAN", null, null, zamena ? r : (razlog ?? "Smena pomerena na " + od.ToString("dd.MM.")), null);
                    Upisi(c, tx, noviDeSifra, noviDan, VrstaZa(od), od, doVreme, r, zamena && !kopija ? deSifra : (int?)null);
                    stanje.Opis = zamena && !kopija ? r : kopija ? "Kopija smene" : "Izmena smene";
                    tx.Commit();
                    return stanje;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Nova ručna smena (prevlačenje po praznom, dvoklik, desni klik, predlog zamene).
        internal static StanjeSmena Nova(int deSifra, DateTime od, DateTime doVreme, string razlog, int? umesto, bool prepisiRucnu, string ime)
        {
            if (doVreme <= od) throw new InvalidOperationException("Kraj smene mora biti posle početka.");
            var stanje = new StanjeSmena { Opis = "Nova smena" };
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "OP_Osoba_" + deSifra);
                    SmenaZapis cilj = Zapis(c, tx, deSifra, od.Date);
                    if (cilj != null && cilj.Izvor == Rucno && cilj.Vrsta != "SLOBODAN" && !prepisiRucnu)
                        throw new RucnaSmenaPostojiException((ime ?? "Radnik") + " već ima ručno unetu smenu " + Opis(cilj) + ". Prepisati je?");
                    ProveriPreklapanje(c, tx, deSifra, od, doVreme, od.Date);
                    Sacuvaj(c, tx, stanje, deSifra, od.Date);
                    Upisi(c, tx, deSifra, od.Date, VrstaZa(od), od, doVreme, razlog, umesto);
                    tx.Commit();
                    return stanje;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Ukidanje: smena postaje SLOBODAN/RUCNO.
        internal static StanjeSmena Ukini(IList<(int DeSifra, DateTime Datum)> smene, string razlog)
        {
            var stanje = new StanjeSmena { Opis = "Ukidanje smena" };
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    foreach (int d in smene.Select(x => x.DeSifra).Distinct().OrderBy(x => x)) Db.Lock(c, tx, "OP_Osoba_" + d);
                    foreach (var s in smene)
                    {
                        Sacuvaj(c, tx, stanje, s.DeSifra, s.Datum);
                        Upisi(c, tx, s.DeSifra, s.Datum, "SLOBODAN", null, null, razlog ?? "Ukinuta", null);
                    }
                    tx.Commit();
                    return stanje;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Vrati na turnus: ručni zapis se briše, pa se taj dan ponovo piše iz plana turnusa (OP_TurnusPlanDan, ako dan ima plan),
        // inače starim generatorom iz turnusa (OP_OsobljeTurnus, ako ga osoba ima).
        internal static StanjeSmena VratiNaTurnus(int deSifra, DateTime datum)
        {
            var stanje = new StanjeSmena { Opis = "Vraćanje na turnus" };
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "OP_Osoba_" + deSifra);
                    // OP_066: prošli dan sa planom turnusa se ne vraća na turnus (plan prošlih dana je zaključan).
                    if (datum.Date < DateTime.Today && TurnusPlanRepo.ImaPlan(c, tx) &&
                        Db.Table(c, tx, "SELECT TOP 1 ID FROM planiranje.OP_TurnusPlanDan WHERE DeSifra=@d AND Datum=@dat", "@d", deSifra, "@dat", datum.Date).Rows.Count > 0)
                        throw new InvalidOperationException("Dan " + datum.ToString("dd.MM.yyyy.") + " je prošao – plan turnusa prošlih dana se ne menja (ni „Vrati na turnus“).");
                    Sacuvaj(c, tx, stanje, deSifra, datum);
                    using (var cmd = Db.Command(c, tx, "DELETE planiranje.OP_Smena WHERE DeSifra=@d AND Datum=@dat AND Izvor=N'RUCNO'", "@d", deSifra, "@dat", datum.Date))
                        cmd.ExecuteNonQuery();
                    if (!TurnusPlanRepo.UpisiSmenuIzPlana(c, tx, deSifra, datum.Date))
                        TurnusiRepo.GenerisiSmene(c, tx, datum.Date, datum.Date, new[] { deSifra });
                    tx.Commit();
                    return stanje;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Poništavanje: pogođeni redovi se vraćaju na sačuvano stanje; vraća stanje pre vraćanja (za Ctrl+Y).
        internal static StanjeSmena Vrati(StanjeSmena staro)
        {
            var sada = new StanjeSmena { Opis = staro.Opis };
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    foreach (int d in staro.Redovi.Select(x => x.Key.DeSifra).Distinct().OrderBy(x => x)) Db.Lock(c, tx, "OP_Osoba_" + d);
                    foreach (var r in staro.Redovi)
                    {
                        ProveriProsluSmenuPlana(c, tx, r.Key.DeSifra, r.Key.Datum);
                        Sacuvaj(c, tx, sada, r.Key.DeSifra, r.Key.Datum);
                        using (var cmd = Db.Command(c, tx, "DELETE planiranje.OP_Smena WHERE DeSifra=@d AND Datum=@dat", "@d", r.Key.DeSifra, "@dat", r.Key.Datum))
                            cmd.ExecuteNonQuery();
                        SmenaZapis z = r.Value;
                        if (z == null) continue;
                        // PlanDanID se vraća samo ako red plana još postoji (inače smena ostaje bez veze).
                        bool plan = ImaPlanDan(c, tx) && z.PlanDanID.HasValue;
                        using (var cmd = Db.Command(c, tx,
                            "INSERT planiranje.OP_Smena (DeSifra, Datum, Vrsta, [Od], [Do], Izvor, LokacijaPosleStanicaID, Razlog, UmestoDeSifra, Izmenio" + (plan ? ", PlanDanID" : "") + ") " +
                            "SELECT @d, @dat, @v, @od, @do, @i, @l, @r, @u, @k" +
                            (plan ? ", (SELECT ID FROM planiranje.OP_TurnusPlanDan WHERE ID = @pd)" : ""),
                            "@d", z.DeSifra, "@dat", z.Datum, "@v", z.Vrsta, "@od", (object)z.Od, "@do", (object)z.Do, "@i", z.Izvor, "@l", (object)z.LokacijaPosleID,
                            "@r", (object)z.Razlog, "@u", (object)z.UmestoDeSifra, "@k", PlaniranjeDb.Korisnik, "@pd", (object)z.PlanDanID))
                            cmd.ExecuteNonQuery();
                    }
                    tx.Commit();
                    return sada;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Sati smena (dnevne i noćne) po radniku u mesecu, po danu početka; predlog zamene ide od najmanje opterećenog.
        internal static Dictionary<int, double> SatiUMesecu(DateTime mesec)
        {
            DateTime od = new DateTime(mesec.Year, mesec.Month, 1);
            var d = new Dictionary<int, double>();
            using (var c = Db.Open())
                foreach (DataRow r in Db.Table(c, null,
                    "SELECT DeSifra, SUM(DATEDIFF(minute, [Od], [Do])) / 60.0 AS Sati FROM planiranje.OP_Smena " +
                    "WHERE Datum >= @od AND Datum < @do AND Vrsta <> N'SLOBODAN' AND [Od] IS NOT NULL AND [Do] IS NOT NULL GROUP BY DeSifra",
                    "@od", od, "@do", od.AddMonths(1)).Rows)
                    d[Convert.ToInt32(r["DeSifra"])] = Convert.ToDouble(r["Sati"]);
            return d;
        }

        private static string Opis(SmenaZapis z)
        {
            return z.Od.HasValue && z.Do.HasValue ? z.Od.Value.ToString("dd.MM. HH:mm") + " – " + z.Do.Value.ToString("HH:mm") : z.Datum.ToString("dd.MM.");
        }
    }
}
