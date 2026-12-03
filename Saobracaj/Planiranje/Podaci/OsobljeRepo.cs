using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Podaci
{
    internal sealed class IzmenaUloga
    {
        internal int DeSifra;
        internal string Naziv;
        internal bool Masinovodja, PregledacKola, Vozovodja, Manevrista, MasinovodjaManevra;
        internal bool StaroMasinovodja, StaroPregledacKola, StaroVozovodja, StaroManevrista, StaroMasinovodjaManevra;
    }

    internal sealed class AzuriranjeLekarskih
    {
        internal int Vazeci, BezVazeceg, Promenjeno, PromenjenoOstalih;
    }

    // Ime i aktivnost dolaze iz dbo.Delavci kroz pogled. Uloge se jedine upisuju u Delavci (izuzetak od pravila 3.4).
    internal static class OsobljeRepo
    {
        internal static DataTable Svi(bool samoUPlaniranju)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT o.*, s.Naziv AS MaticnaStanica, CAST(ISNULL(p.Auto, 0) AS bit) AS Auto, CAST(ISNULL(p.SamoDomicilna, 0) AS bit) AS SamoDomicilna, " +
                    "CAST(ISNULL(p.LekarskiPregled, 0) AS bit) AS LekarskiPregled, CAST(ISNULL(p.PeriodicniIspit, 0) AS bit) AS PeriodicniIspit, CAST(ISNULL(p.Skolovanje, 0) AS bit) AS Skolovanje " +
                    "FROM planiranje.OP_vOsoblje o " +
                    "LEFT JOIN planiranje.OP_Stanice s ON s.ID = o.MaticnaStanicaID " +
                    "LEFT JOIN planiranje.OP_OsobljePlan p ON p.DeSifra = o.DeSifra " +
                    "WHERE (@sve = 1 OR o.UPlaniranju = 1) ORDER BY o.Naziv",
                    "@sve", samoUPlaniranju ? 0 : 1);
        }

        // Dopuna za planiranje; red ne postoji dok se osoba prvi put ne sačuva.
        internal static byte[] PlanRowVer(int deSifra)
        {
            using (var c = Db.Open())
            {
                DataTable t = Db.Table(c, null, "SELECT RowVer FROM planiranje.OP_OsobljePlan WHERE DeSifra=@d", "@d", deSifra);
                return t.Rows.Count == 0 ? null : (byte[])t.Rows[0]["RowVer"];
            }
        }

        internal static void SacuvajPlan(int deSifra, byte[] rowVer, int? maticnaStanicaId, bool uPlaniranju, bool auto, bool samoDomicilna, bool lekarski, bool ispit, bool skolovanje, string napomena)
        {
            using (var c = Db.Open())
                UpisiPlan(c, null, deSifra, rowVer, maticnaStanicaId, uPlaniranju, auto, samoDomicilna, lekarski, ispit, skolovanje, napomena);
        }

        private static void UpisiPlan(SqlConnection c, SqlTransaction tx, int deSifra, byte[] rowVer, int? maticnaStanicaId, bool uPlaniranju, bool auto, bool samoDomicilna, bool lekarski, bool ispit, bool skolovanje, string napomena)
        {
            if (rowVer != null)
            {
                PlaniranjeDb.IzvrsiSaRowVer(c, tx,
                    "UPDATE planiranje.OP_OsobljePlan SET MaticnaStanicaID=@m, UPlaniranju=@u, Auto=@a, SamoDomicilna=@sd, LekarskiPregled=@lp, PeriodicniIspit=@pi, Skolovanje=@sk, Napomena=@n, Izmenio=@k " +
                    "WHERE DeSifra=@d AND RowVer=@rv",
                    "@m", (object)maticnaStanicaId, "@u", uPlaniranju, "@a", auto, "@sd", samoDomicilna, "@lp", lekarski, "@pi", ispit, "@sk", skolovanje, "@n", (object)napomena, "@k", PlaniranjeDb.Korisnik, "@d", deSifra, "@rv", rowVer);
                return;
            }
            using (var cmd = Db.Command(c, tx,
                "INSERT planiranje.OP_OsobljePlan (DeSifra, MaticnaStanicaID, UPlaniranju, Auto, SamoDomicilna, LekarskiPregled, PeriodicniIspit, Skolovanje, Napomena, Izmenio) VALUES (@d, @m, @u, @a, @sd, @lp, @pi, @sk, @n, @k)",
                "@d", deSifra, "@m", (object)maticnaStanicaId, "@u", uPlaniranju, "@a", auto, "@sd", samoDomicilna, "@lp", lekarski, "@pi", ispit, "@sk", skolovanje, "@n", (object)napomena, "@k", PlaniranjeDb.Korisnik))
                cmd.ExecuteNonQuery();
        }

        // Dugme Sačuvaj: izmenjene uloge i dopuna izabrane osobe u istoj transakciji.
        internal static void SacuvajOsobe(IList<IzmenaUloga> uloge, int? deSifra, byte[] rowVer, int? maticnaStanicaId, bool uPlaniranju, bool auto, bool samoDomicilna, bool lekarski, bool ispit, bool skolovanje, string napomena)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    foreach (IzmenaUloga u in uloge) UpisiUloge(c, tx, u);
                    if (deSifra.HasValue) UpisiPlan(c, tx, deSifra.Value, rowVer, maticnaStanicaId, uPlaniranju, auto, samoDomicilna, lekarski, ispit, skolovanje, napomena);
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Delavci nema RowVer, pa stare vrednosti u uslovu otkrivaju izmenu drugog korisnika.
        // Pregledač je u pogledu PregledacKola ili stari Pregledac (OP_026 upisuje oba), pa skidanje uloge nuluje i Pregledac.
        private static void UpisiUloge(SqlConnection c, SqlTransaction tx, IzmenaUloga u)
        {
            // Mašinovođa manevre postoji u Delavci tek posle OP_026.
            bool mm = ImaMasinovodjuManevra;
            PlaniranjeDb.IzvrsiSaRowVer(c, tx,
                "UPDATE dbo.Delavci SET Masinovodja=@m, PregledacKola=@p, Pregledac=CASE WHEN @p = 0 AND ISNULL(Pregledac,0) > 0 THEN 0 ELSE Pregledac END, Vozovodja=@v, Manevrista=@a" +
                (mm ? ", MasinovodjaManevra=@mm" : "") + " WHERE DeSifra=@d " +
                "AND CASE WHEN ISNULL(Masinovodja,0) > 0 THEN 1 ELSE 0 END = @sm " +
                "AND CASE WHEN ISNULL(PregledacKola,0) > 0 OR ISNULL(Pregledac,0) > 0 THEN 1 ELSE 0 END = @sp " +
                "AND CASE WHEN ISNULL(Vozovodja,0) > 0 THEN 1 ELSE 0 END = @sv " +
                "AND CASE WHEN ISNULL(Manevrista,0) > 0 THEN 1 ELSE 0 END = @sa" +
                (mm ? " AND CASE WHEN ISNULL(MasinovodjaManevra,0) > 0 THEN 1 ELSE 0 END = @smm" : ""),
                "@m", u.Masinovodja ? 1 : 0, "@p", u.PregledacKola ? 1 : 0, "@v", u.Vozovodja ? 1 : 0, "@a", u.Manevrista ? 1 : 0, "@d", u.DeSifra,
                "@sm", u.StaroMasinovodja ? 1 : 0, "@sp", u.StaroPregledacKola ? 1 : 0, "@sv", u.StaroVozovodja ? 1 : 0, "@sa", u.StaroManevrista ? 1 : 0,
                "@mm", u.MasinovodjaManevra ? 1 : 0, "@smm", u.StaroMasinovodjaManevra ? 1 : 0);
        }

        private static bool? imaMasinovodjuManevra;

        internal static bool ImaMasinovodjuManevra
        {
            get
            {
                if (!imaMasinovodjuManevra.HasValue)
                    using (var c = Db.Open())
                        imaMasinovodjuManevra = !Db.Table(c, null, "SELECT COL_LENGTH('dbo.Delavci', 'MasinovodjaManevra') AS d").Rows[0].IsNull("d");
                return imaMasinovodjuManevra.Value;
            }
        }

        // Odsustva i smene imaju strani ključ na OP_OsobljePlan, a većina radnika tu još nema red.
        internal static void ObezbediPlan(int deSifra)
        {
            using (var c = Db.Open())
            using (var cmd = Db.Command(c, null,
                "IF NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePlan WHERE DeSifra=@d) " +
                "INSERT planiranje.OP_OsobljePlan (DeSifra, UPlaniranju, Izmenio) VALUES (@d, 0, @k)",
                "@d", deSifra, "@k", PlaniranjeDb.Korisnik))
                cmd.ExecuteNonQuery();
        }

        // Najnoviji pregled svakog radnika iz dbo.ZdravPreg; rok je datum pregleda + period u mesecima.
        // Pregled bez datuma ili bez perioda (NULL ili 0) nema rok i ne važi. Važi i na dan isteka, pa je „važi“ isto što i PreostaloDana >= 0.
        // Više pregleda istog radnika: važi i prikazuje se samo najnoviji (isti datum: poslednji upisan, veći ZpStZapisa).
        // Prikaz: aktivni mašinovođa, pregledač (i stari Pregledac), vozovođa ili manevrista, kao na tabu Osobe; tabela prikazuje samo njih.
        private const string PoslednjiPregledi =
            "WITH Poslednji AS (SELECT z.ZpSifDe, z.ZpDatPregleda, z.ZpObdobjPreglM, " +
            "ROW_NUMBER() OVER (PARTITION BY z.ZpSifDe ORDER BY z.ZpDatPregleda DESC, z.ZpStZapisa DESC) AS rn FROM dbo.ZdravPreg z), " +
            "Pregled AS (SELECT o.DeSifra, o.Ime + N' ' + o.Prezime AS Radnik, p.ZpDatPregleda, p.ZpObdobjPreglM, " +
            "CASE WHEN p.ZpObdobjPreglM > 0 THEN CAST(DATEADD(MONTH, p.ZpObdobjPreglM, p.ZpDatPregleda) AS date) END AS DatumIsteka, " +
            "CAST(CASE WHEN o.Aktivan = 1 AND (o.Masinovodja = 1 OR o.PregledacKola = 1 OR o.Vozovodja = 1 OR o.Manevrista = 1) THEN 1 ELSE 0 END AS bit) AS Prikaz " +
            "FROM planiranje.OP_vOsoblje o LEFT JOIN Poslednji p ON p.ZpSifDe = o.DeSifra AND p.rn = 1) ";

        // Tab Zdravstveni pregledi: najhitniji prvi, a radnici bez važećeg roka na dnu.
        internal static DataTable ZdravstveniPregledi()
        {
            using (var c = Db.Open())
                return Db.Table(c, null, PoslednjiPregledi +
                    "SELECT DeSifra, Radnik, CAST(ZpDatPregleda AS date) AS DatumPregleda, CAST(ZpObdobjPreglM AS int) AS VaziMeseci, " +
                    "DatumIsteka, DATEDIFF(DAY, CAST(GETDATE() AS date), DatumIsteka) AS PreostaloDana " +
                    "FROM Pregled WHERE Prikaz = 1 ORDER BY CASE WHEN DatumIsteka IS NULL THEN 1 ELSE 0 END, PreostaloDana, Radnik");
        }

        // Dugme Ažuriraj: LekarskiPregled za sve radnike u jednoj transakciji. Menjaju se samo redovi kojima se vrednost razlikuje.
        // Radniku bez reda u OP_OsobljePlan red se pravi samo kad pregled važi, i to sa UPlaniranju = 0 (podrazumevano u tabeli je 1).
        // Brojevi u poruci su za radnike iz tabele (Prikaz); PromenjenoOstalih su promene neaktivnima i radnicima bez ovih uloga.
        internal static AzuriranjeLekarskih AzurirajLekarske()
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    DataTable t = Db.Table(c, tx,
                        "DECLARE @s TABLE (DeSifra int PRIMARY KEY, Vazi bit NOT NULL, Staro bit NOT NULL, Prikaz bit NOT NULL); " +
                        PoslednjiPregledi +
                        "INSERT @s (DeSifra, Vazi, Staro, Prikaz) SELECT DISTINCT x.DeSifra, x.Vazi, ISNULL(op.LekarskiPregled, 0), x.Prikaz " +
                        "FROM (SELECT DeSifra, CAST(CASE WHEN DATEDIFF(DAY, CAST(GETDATE() AS date), DatumIsteka) >= 0 THEN 1 ELSE 0 END AS bit) AS Vazi, Prikaz FROM Pregled) x " +
                        "LEFT JOIN planiranje.OP_OsobljePlan op ON op.DeSifra = x.DeSifra; " +
                        "UPDATE p SET LekarskiPregled = s.Vazi, Izmenio = @k FROM planiranje.OP_OsobljePlan p JOIN @s s ON s.DeSifra = p.DeSifra WHERE p.LekarskiPregled <> s.Vazi; " +
                        "INSERT planiranje.OP_OsobljePlan (DeSifra, UPlaniranju, LekarskiPregled, Izmenio) " +
                        "SELECT s.DeSifra, 0, 1, @k FROM @s s WHERE s.Vazi = 1 AND NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePlan p WHERE p.DeSifra = s.DeSifra); " +
                        "SELECT ISNULL(SUM(CASE WHEN Prikaz = 1 AND Vazi = 1 THEN 1 ELSE 0 END), 0) AS Vazeci, ISNULL(SUM(CASE WHEN Prikaz = 1 AND Vazi = 0 THEN 1 ELSE 0 END), 0) AS BezVazeceg, " +
                        "ISNULL(SUM(CASE WHEN Prikaz = 1 AND Vazi <> Staro THEN 1 ELSE 0 END), 0) AS Promenjeno, ISNULL(SUM(CASE WHEN Prikaz = 0 AND Vazi <> Staro THEN 1 ELSE 0 END), 0) AS PromenjenoOstalih FROM @s;",
                        "@k", PlaniranjeDb.Korisnik);
                    tx.Commit();
                    DataRow r = t.Rows[0];
                    return new AzuriranjeLekarskih
                    {
                        Vazeci = Convert.ToInt32(r["Vazeci"]), BezVazeceg = Convert.ToInt32(r["BezVazeceg"]),
                        Promenjeno = Convert.ToInt32(r["Promenjeno"]), PromenjenoOstalih = Convert.ToInt32(r["PromenjenoOstalih"])
                    };
                }
                catch { tx.Rollback(); throw; }
            }
        }

        private static bool? imaAktivnosti;

        // Smene se računaju iz dbo.Aktivnosti, koje probne baze nemaju.
        internal static bool ImaAktivnosti
        {
            get
            {
                if (!imaAktivnosti.HasValue)
                    using (var c = Db.Open())
                        imaAktivnosti = !Db.Table(c, null, "SELECT OBJECT_ID(N'dbo.Aktivnosti', N'U') AS o").Rows[0].IsNull("o");
                return imaAktivnosti.Value;
            }
        }

        // Tab Smene: isto pravilo kao izveštaj Broj smena (frmBrojSmena). Aktivnosti radnika sa istim VremeOd se sabiraju (Ukupno su sati),
        // pa je smena 0,5 za više od 0 a manje od 7 sati, 1 za više od 7 a manje od 17 sati i 0 za više od 17 sati.
        // Tačno 0, 7 i 17 sati ne daju smenu (kao u izveštaju); te aktivnosti i one preko 17 sati broji kolona BezSmene30.
        // Periodi po VremeOd: poslednjih 30 dana sa današnjim i od prvog u mesecu, oba do kraja današnjeg dana.
        // Prikaz: aktivni radnici sa ulogom kao na tabu Osobe i aktivni radnici sa aktivnošću u periodu (radno mesto iz Delavci za filter).
        internal static DataTable Smene(DateTime danas)
        {
            DateTime sutra = danas.Date.AddDays(1), od30 = danas.Date.AddDays(-29), odMeseca = new DateTime(danas.Year, danas.Month, 1);
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "WITH Akt AS (SELECT a.Zaposleni AS DeSifra, a.VremeOd, SUM(a.Ukupno) AS Sati FROM dbo.Aktivnosti a " +
                    "WHERE a.VremeOd >= @pocetak AND a.VremeOd < @sutra GROUP BY a.Zaposleni, a.VremeOd), " +
                    "Sm AS (SELECT DeSifra, VremeOd, Sati, CASE WHEN Sati > 0 AND Sati < 7 THEN 0.5 WHEN Sati > 7 AND Sati < 17 THEN 1.0 WHEN Sati > 17 THEN 0.0 END AS Smena FROM Akt) " +
                    "SELECT o.DeSifra, o.Naziv AS Radnik, RTRIM(dm.DmNaziv) AS RadnoMesto, " +
                    "ISNULL(SUM(CASE WHEN s.VremeOd >= @od30 THEN s.Smena END), 0) AS Smene30, " +
                    "ISNULL(SUM(CASE WHEN s.VremeOd >= @odMeseca THEN s.Smena END), 0) AS SmeneMesec, " +
                    "ISNULL(SUM(CASE WHEN s.VremeOd >= @od30 THEN s.Sati END), 0) AS Sati30, " +
                    "ISNULL(SUM(CASE WHEN s.VremeOd >= @odMeseca THEN s.Sati END), 0) AS SatiMesec, " +
                    "COUNT(CASE WHEN s.VremeOd >= @od30 AND ISNULL(s.Smena, 0) = 0 THEN 1 END) AS BezSmene30, " +
                    "MAX(s.VremeOd) AS PoslednjaAktivnost " +
                    "FROM planiranje.OP_vOsoblje o JOIN dbo.Delavci d ON d.DeSifra = o.DeSifra " +
                    "LEFT JOIN dbo.DelovnaMesta dm ON dm.DmSifra = d.DeSifDelMes " +
                    "LEFT JOIN Sm s ON s.DeSifra = o.DeSifra " +
                    "WHERE o.Aktivan = 1 AND (o.Masinovodja = 1 OR o.PregledacKola = 1 OR o.Vozovodja = 1 OR o.Manevrista = 1 OR s.DeSifra IS NOT NULL) " +
                    "GROUP BY o.DeSifra, o.Naziv, dm.DmNaziv ORDER BY o.Naziv",
                    "@pocetak", od30 < odMeseca ? od30 : odMeseca, "@sutra", sutra, "@od30", od30, "@odMeseca", odMeseca);
        }

        internal static DataTable Kvalifikacije(int deSifra)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT N'Pruga' AS Vrsta, p.Naziv, k.VaziDo FROM planiranje.OP_OsobljePruga k JOIN planiranje.OP_Pruga p ON p.ID = k.PrugaID WHERE k.DeSifra = @d " +
                    "UNION ALL SELECT N'Serija', s.Oznaka, k.VaziDo FROM planiranje.OP_OsobljeSerija k JOIN planiranje.OP_SerijeLokomotiva s ON s.ID = k.SerijaID WHERE k.DeSifra = @d " +
                    "ORDER BY 1, 2",
                    "@d", deSifra);
        }
    }
}
