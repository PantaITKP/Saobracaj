using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Podaci
{
    // Jedan red planiranje.OP_OsobljePlan, kako ga čuva tab Osobe.
    internal sealed class RadnikPlana
    {
        internal int DeSifra;
        internal string Naziv;
        internal bool Aktivan;
        internal bool Masinovodja, PregledacKola, Vozovodja, Manevrista, PomocnikMasinovodje, MasinovodjaManevre;
        internal int? MaticnaStanicaID;
        // Organizaciona jedinica radnika (OP_OsobljePlan.OJStanicaID, OP_066) – stanica iz OP_Stanice; prazno = bez OJ.
        internal int? OJStanicaID;
        internal bool Teren;
        internal int? TerenStanicaID;
        internal bool Auto, SamoDomicilna, Lekarski, PeriodicniIspit, Skolovanje;
        internal string Napomena;
        internal byte[] RowVer;
        // Turnus radnika (OP_OsobljePlan.TurnusID, OP_060); datum početka se ne bira ovde, nego pri generisanju po mesecu.
        internal int? TurnusID;
        // Teren je odčekiran: zapis TEREN koji važi danas se zatvara (OsobljeStanicaRepo.ZatvoriTeren).
        internal bool ZatvoriTeren;

        internal bool ImaUlogu => Masinovodja || PregledacKola || Vozovodja || Manevrista || PomocnikMasinovodje || MasinovodjaManevre;
    }

    internal sealed class AzuriranjeLekarskih
    {
        internal int Vazeci, BezVazeceg, Promenjeno, PromenjenoOstalih;
    }

    // Dorada 2: uloge i svi podaci radnika za planiranje su u OP_OsobljePlan; ime, telefon i e-mail se samo čitaju iz dbo.Delavci.
    // U dbo se ništa ne upisuje. UPlaniranju se drži jednako sa Aktivan (odluka 3.12.).
    internal static class OsobljeRepo
    {
        // Nazivi kolona uloga u OP_OsobljePlan, redom kako se prikazuju.
        internal static readonly string[] KoloneUloga =
            { "Masinovodja", "PregledacKola", "Vozovodja", "Manevrista", "PomocnikMasinovodje", "MasinovodjaManevre" };

        // Kolona OP_OsobljePlan.TurnusID (OP_060); pre skripte kolona Turnus na tabu Osobe ostaje prazna i ne čuva se.
        private static bool? imaTurnus;
        internal static bool ImaTurnus
        {
            get
            {
                if (imaTurnus == true) return true;
                using (var c = Db.Open())
                    imaTurnus = !Db.Table(c, null, "SELECT COL_LENGTH('planiranje.OP_OsobljePlan', 'TurnusID') AS x").Rows[0].IsNull("x");
                return imaTurnus.Value;
            }
        }

        // Kolona OP_OsobljePlan.OJStanicaID (OP_066); pre skripte kolona OJ ostaje prazna i ne čuva se.
        private static bool? imaOJ;
        internal static bool ImaOJ
        {
            get
            {
                if (imaOJ == true) return true;
                using (var c = Db.Open())
                    imaOJ = !Db.Table(c, null, "SELECT COL_LENGTH('planiranje.OP_OsobljePlan', 'OJStanicaID') AS x").Rows[0].IsNull("x");
                return imaOJ.Value;
            }
        }

        // Plan turnusa po danu (OP_062: OP_TurnusPlanDan i funkcija OP_fSmenaTekst); bez njega kolone Smena danas / sutra su prazne.
        private static bool? imaPlanTurnusa;
        internal static bool ImaPlanTurnusa
        {
            get
            {
                if (imaPlanTurnusa == true) return true;
                using (var c = Db.Open())
                    imaPlanTurnusa = !Db.Table(c, null, "SELECT OBJECT_ID(N'planiranje.OP_fSmenaTekst', N'FN') AS f, OBJECT_ID(N'planiranje.OP_TurnusPlanDan', N'U') AS p")
                        .Rows.Cast<DataRow>().Any(r => r.IsNull("f") || r.IsNull("p"));
                return imaPlanTurnusa.Value;
            }
        }

        // OP_064: odsustva (pogled OP_vOdsustvoPlan, funkcije OP_fOdsustvoKod / OP_fSmenaOdsustvoTekst, OP_TurnusPlanDan.Odsustvo).
        private static bool? imaOdsustvaPlana;
        internal static bool ImaOdsustvaPlana
        {
            get
            {
                if (imaOdsustvaPlana == true) return true;
                using (var c = Db.Open())
                    imaOdsustvaPlana = !Db.Table(c, null, "SELECT OBJECT_ID(N'planiranje.OP_fSmenaOdsustvoTekst', N'FN') AS f, OBJECT_ID(N'planiranje.OP_fOdsustvoKod', N'FN') AS k, " +
                                                          "COL_LENGTH('planiranje.OP_TurnusPlanDan', 'Odsustvo') AS o")
                        .Rows.Cast<DataRow>().Any(r => r.IsNull("f") || r.IsNull("k") || r.IsNull("o"));
                return imaOdsustvaPlana.Value;
            }
        }

        // Smena danas i sutra (tekst kao pogled OP_vOsoblje) i oznaka za boju: tip D/N/S/K/O, I = dan ili noć bez izbora, X = otkazano.
        // Od OP_064: odsustvo („Godišnji“, „Lekarski 09–11“, „Istekao lekarski“) i kod odsustva za boju (SmenaDanasOds / SmenaSutraOds);
        // lekarski u delu dana uz smenu koja ostaje daje „D 07–19, Lekarski 14–15“ (boja smene).
        private static string KoloneSmene(bool plan)
        {
            if (!plan)
                return "CAST(NULL AS nvarchar(30)) AS SmenaDanas, CAST(NULL AS char(1)) AS SmenaDanasTip, CAST(NULL AS nvarchar(30)) AS SmenaSutra, CAST(NULL AS char(1)) AS SmenaSutraTip, " +
                       "CAST(NULL AS char(2)) AS SmenaDanasOds, CAST(NULL AS char(2)) AS SmenaSutraOds, " + KolonePotvrde(false);
            bool ods = ImaOdsustvaPlana;
            // OP_077: noćna se vidi na oba dana – na sledećem danu ispred sadržaja „N 00–07 · “ (npr. „N 00–07 · Odm. noć“).
            Func<string, string, string> nastavak = (pre, dan) => !ods ? "" :
                "CASE WHEN " + pre + ".Tip = 'N' AND " + pre + ".Status <> 'X' AND " + pre + ".Odsustvo IS NULL AND " + pre + ".[Do] > " + dan + " " +
                "THEN N'N 00' + NCHAR(8211) + CASE WHEN DATEPART(minute, " + pre + ".[Do]) = 0 THEN LEFT(CONVERT(nvarchar(5), " + pre + ".[Do], 108), 2) " +
                "ELSE CONVERT(nvarchar(5), " + pre + ".[Do], 108) END + N' · ' ELSE N'' END + ";
            Func<string, string, string, string> kol = (d, r, dan) =>
            {
                string naziv = d == "d0" ? "Danas" : "Sutra";
                string smena = "planiranje.OP_fSmenaTekst(" + d + ".Tip, " + r + ".Tip, " + d + ".Varijanta, " + d + ".Status, " + d + ".[Od], " + d + ".[Do])";
                smena = "(" + nastavak(d == "d0" ? "dj" : "d0", dan) + smena + ")";
                string radna = "CASE WHEN " + d + ".Tip IN ('D', 'N') AND " + d + ".Status <> 'X' AND " + d + ".[Od] IS NOT NULL THEN 1 ELSE 0 END";
                string kod = "planiranje.OP_fOdsustvoKod(p.DeSifra, " + dan + ")";
                return (ods ? "planiranje.OP_fSmenaOdsustvoTekst(p.DeSifra, " + dan + ", " + d + ".Odsustvo, " + smena + ", " + radna + ")" : smena) + " AS Smena" + naziv + ", " +
                       "CASE WHEN " + d + ".ID IS NULL THEN NULL WHEN " + d + ".Status = 'X' THEN 'X' WHEN " + r + ".Tip = 'I' AND " + d + ".Varijanta IS NULL THEN 'I' ELSE " + d + ".Tip END AS Smena" + naziv + "Tip, " +
                       (ods ? "CAST(CASE WHEN " + d + ".Odsustvo IS NOT NULL AND " + d + ".Status <> 'X' THEN " + d + ".Odsustvo " +
                              "WHEN " + radna + " = 0 THEN " + kod + " END AS char(2))" : "CAST(NULL AS char(2))") + " AS Smena" + naziv + "Ods, ";
            };
            return kol("d0", "r0", "@danas") + kol("d1", "r1", "@sutra") + KolonePotvrde(true);
        }

        // Potvrda današnje smene (OP_066): Potvrdjena = Status V, PotvrdaMoguca = radna smena danas (isto što i PotvrdaSmene.ZastoNeMoze), ID reda plana danas.
        // 017 (OP_081): VrstaDanas = vrsta turnusa radnika danas (red plana, izmena turnusa od datuma, turnus radnika – kao pogled
        // OP_vTurnusZaposlenogDan). Za „Na poziv“ i „Dežurstvo 24h“ Potvrdjena = aktivna potvrda radnog dana (OP_TurnusPotvrdjenDan), uvek moguća.
        private static string KolonePotvrde(bool plan)
        {
            if (!plan || !ImaOdsustvaPlana)
                return "CAST(0 AS bit) AS Potvrdjena, CAST(0 AS bit) AS PotvrdaMoguca, CAST(NULL AS int) AS PlanDanasID, CAST('Redovni' AS varchar(12)) AS VrstaDanas, ";
            if (!TurnusVrsteRepo.ImaVrste())
                return "CAST(CASE WHEN d0.Status = 'V' THEN 1 ELSE 0 END AS bit) AS Potvrdjena, CAST(" + PotvrdaSmene.SqlMoguca("d0", "r0") + " AS bit) AS PotvrdaMoguca, " +
                       "d0.ID AS PlanDanasID, CAST('Redovni' AS varchar(12)) AS VrstaDanas, ";
            string vrsta = "(SELECT ISNULL(MAX(v.Vrsta), 'Redovni') FROM planiranje.OP_TurnusVrsta v WHERE v.TurnusID = COALESCE(d0.TurnusID, " +
                           "(SELECT TOP 1 x.TurnusID FROM planiranje.OP_TurnusPomakPromena x WHERE x.DeSifra = p.DeSifra AND x.OdDatuma <= @danas ORDER BY x.OdDatuma DESC), p.TurnusID))";
            string potvrda = "EXISTS (SELECT 1 FROM planiranje.OP_TurnusPotvrdjenDan pt WHERE pt.DeSifra = p.DeSifra AND pt.Datum = @danas AND pt.Ponisteno IS NULL)";
            string poziv = vrsta + " IN ('NaPoziv', 'Dezurstvo24h')";
            return "CAST(CASE WHEN " + poziv + " THEN CASE WHEN " + potvrda + " THEN 1 ELSE 0 END WHEN d0.Status = 'V' THEN 1 ELSE 0 END AS bit) AS Potvrdjena, " +
                   "CAST(CASE WHEN " + poziv + " THEN 1 ELSE " + PotvrdaSmene.SqlMoguca("d0", "r0") + " END AS bit) AS PotvrdaMoguca, " +
                   "d0.ID AS PlanDanasID, CAST(" + vrsta + " AS varchar(12)) AS VrstaDanas, ";
        }

        // Istek lekarskog pregleda (dbo.ZdravPreg, najnoviji pregled; bez roka NULL) za boju reda na tabu Osobe.
        private static string KolonaIstekaLekarskog()
        {
            using (var c = Db.Open())
                if (Db.Table(c, null, "SELECT OBJECT_ID(N'dbo.ZdravPreg', N'U') AS o").Rows[0].IsNull("o")) return "CAST(NULL AS datetime) AS LekarskiIstek, ";
            return "(SELECT TOP 1 CASE WHEN z.ZpObdobjPreglM > 0 THEN DATEADD(month, z.ZpObdobjPreglM, z.ZpDatPregleda) END FROM dbo.ZdravPreg z " +
                   "WHERE z.ZpSifDe = p.DeSifra ORDER BY z.ZpDatPregleda DESC, z.ZpStZapisa DESC) AS LekarskiIstek, ";
        }

        private const string JoinSmene =
            "LEFT JOIN planiranje.OP_TurnusPlanDan dj ON dj.DeSifra = p.DeSifra AND dj.Datum = DATEADD(day, -1, @danas) " +
            "LEFT JOIN planiranje.OP_TurnusPlanDan d0 ON d0.DeSifra = p.DeSifra AND d0.Datum = @danas " +
            "LEFT JOIN planiranje.OP_TurnusPraviloDan r0 ON r0.ID = d0.PraviloDanID " +
            "LEFT JOIN planiranje.OP_TurnusPlanDan d1 ON d1.DeSifra = p.DeSifra AND d1.Datum = @sutra " +
            "LEFT JOIN planiranje.OP_TurnusPraviloDan r1 ON r1.ID = d1.PraviloDanID ";

        // Tab Osobe: radnici iz OP_OsobljePlan (svi ili samo aktivni), sa turnusom radnika (OP_OsobljePlan.TurnusID)
        // i zapisom TEREN koji važi danas ili kasnije (OP_OsobljeStanica, ako tabela postoji).
        // Nivo kompatibilnosti 80 nema APPLY, pa se red bira podupitom u ON.
        internal static DataTable Svi(bool samoAktivni) { return Svi(samoAktivni, null); }

        // Jedan radnik (osvežavanje reda posle potvrde ili skidanja potvrde, PotvrdaSmene.Promenjeno) – iste kolone kao Svi.
        internal static DataRow Radnik(int deSifra)
        {
            DataTable t = Svi(false, deSifra);
            return t.Rows.Count == 0 ? null : t.Rows[0];
        }

        private static DataTable Svi(bool samoAktivni, int? samo)
        {
            bool periodi = OsobljeStanicaRepo.Postoji, turnus = ImaTurnus, plan = turnus && ImaPlanTurnusa, oj = ImaOJ;
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT p.DeSifra, RTRIM(d.DePriimek) + N' ' + RTRIM(d.DeIme) AS Naziv, p.Aktivan, " +
                    "p.Masinovodja, p.PregledacKola, p.Vozovodja, p.Manevrista, p.PomocnikMasinovodje, p.MasinovodjaManevre, " +
                    "p.MaticnaStanicaID, p.Teren, p.TerenStanicaID, p.Auto, p.SamoDomicilna, p.Lekarski, p.PeriodicniIspit, p.Skolovanje, " +
                    "p.Napomena, p.Izmenio, RTRIM(d.DeSifStat) AS StatusDelavci, p.RowVer, d.DeSifDelMes AS SifraZvanja, " +
                    (turnus ? "p.TurnusID, " : "CAST(NULL AS int) AS TurnusID, ") +
                    (oj ? "p.OJStanicaID, " : "CAST(NULL AS int) AS OJStanicaID, ") +
                    KoloneSmene(plan) + KolonaIstekaLekarskog() +
                    (periodi ? "tr.ID AS TerenID, tr.[Od] AS TerenOd, tr.[Do] AS TerenDo "
                             : "CAST(NULL AS int) AS TerenID, CAST(NULL AS datetime) AS TerenOd, CAST(NULL AS datetime) AS TerenDo ") +
                    "FROM planiranje.OP_OsobljePlan p JOIN dbo.Delavci d ON d.DeSifra = p.DeSifra " +
                    (periodi ? "LEFT JOIN planiranje.OP_OsobljeStanica tr ON tr.ID = (SELECT TOP 1 y.ID FROM planiranje.OP_OsobljeStanica y " +
                               "WHERE y.DeSifra = p.DeSifra AND y.Vrsta = N'TEREN' AND (y.[Do] IS NULL OR y.[Do] >= @danas) ORDER BY y.[Od], y.ID) " : "") +
                    (plan ? JoinSmene : "") +
                    "WHERE (@sve = 1 OR p.Aktivan = 1) AND (@samo IS NULL OR p.DeSifra = @samo) ORDER BY Naziv",
                    "@sve", samoAktivni ? 0 : 1, "@samo", (object)samo, "@danas", DateTime.Today, "@sutra", DateTime.Today.AddDays(1));
        }

        // Panel „Premeštaj i teren“ u režimu TEREN (Potvrdi): u jednoj transakciji Teren = 1 i stanica na terenu u OP_OsobljePlan
        // (uz proveru RowVer) i nov ili izmenjen zapis TEREN u OP_OsobljeStanica. Vraća nov RowVer reda i ID zapisa TEREN.
        internal static byte[] PostaviTeren(int deSifra, byte[] rowVer, int? terenId, int stanicaId, DateTime od, DateTime? doDatuma, string napomena, out int noviTerenId)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    using (var cmd = Db.Command(c, tx,
                        "UPDATE planiranje.OP_OsobljePlan SET Teren = 1, TerenStanicaID = @s, Izmenio = @k WHERE DeSifra = @d AND RowVer = @rv",
                        "@s", stanicaId, "@k", PlaniranjeDb.Korisnik, "@d", deSifra, "@rv", (object)rowVer))
                        if (cmd.ExecuteNonQuery() == 0)
                            throw new DBConcurrencyException("Podatke radnika je u međuvremenu promenio drugi korisnik, pa teren nije upisan. Osvežite prikaz.");
                    noviTerenId = OsobljeStanicaRepo.SacuvajTeren(c, tx, deSifra, terenId, stanicaId, od, doDatuma, napomena);
                    byte[] novi = (byte[])Db.Table(c, tx, "SELECT RowVer FROM planiranje.OP_OsobljePlan WHERE DeSifra = @d", "@d", deSifra).Rows[0]["RowVer"];
                    tx.Commit();
                    return novi;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Dodaj radnika: zaposleni iz dbo.Delavci kojih još nema u OP_OsobljePlan.
        internal static DataTable ZaDodavanje()
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT d.DeSifra, RTRIM(d.DePriimek) + N' ' + RTRIM(d.DeIme) AS Naziv, RTRIM(d.DeSifStat) AS StatusDelavci " +
                    "FROM dbo.Delavci d WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePlan p WHERE p.DeSifra = d.DeSifra) " +
                    "ORDER BY Naziv");
        }

        internal static void DodajRadnika(int deSifra)
        {
            using (var c = Db.Open())
            using (var cmd = Db.Command(c, null,
                "IF EXISTS (SELECT 1 FROM planiranje.OP_OsobljePlan WHERE DeSifra=@d) " +
                "UPDATE planiranje.OP_OsobljePlan SET Aktivan = 1, UPlaniranju = 1, Izmenio = @k WHERE DeSifra=@d AND Aktivan = 0 " +
                "ELSE INSERT planiranje.OP_OsobljePlan (DeSifra, Aktivan, UPlaniranju, Izmenio) VALUES (@d, 1, 1, @k)",
                "@d", deSifra, "@k", PlaniranjeDb.Korisnik))
                cmd.ExecuteNonQuery();
        }

        // Sačuvaj na tabu Osobe: svi izmenjeni redovi u jednoj transakciji, sa proverom RowVer po redu.
        // Ako je bilo koji red u međuvremenu menjao drugi korisnik, ništa se ne upisuje i javlja se ko.
        internal static void Sacuvaj(IList<RadnikPlana> radnici)
        {
            if (radnici == null || radnici.Count == 0) return;
            var sukobi = new List<string>();
            bool turnus = ImaTurnus, oj = ImaOJ;
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    DateTime sada = DateTime.Now;
                    foreach (RadnikPlana r in radnici)
                    {
                        int? teren = r.Teren ? r.TerenStanicaID : null;   // CK_OP_OsobljePlan_TerenStanica
                        // Stari turnus: promena upisuje red izmene od danas / sutra (OP_TurnusPomakPromena, OP_063), prošli dani se ne preračunavaju.
                        object stari = turnus ? Db.Table(c, tx, "SELECT TurnusID FROM planiranje.OP_OsobljePlan WHERE DeSifra=@d", "@d", r.DeSifra).Rows.Cast<DataRow>()
                                                      .Select(x => x["TurnusID"]).FirstOrDefault() : null;
                        int? stariTurnus = stari == null || stari == DBNull.Value ? (int?)null : Convert.ToInt32(stari);
                        using (var cmd = Db.Command(c, tx,
                            "UPDATE planiranje.OP_OsobljePlan SET Aktivan=@akt, UPlaniranju=@akt, " +
                            "Masinovodja=@m, PregledacKola=@pk, Vozovodja=@v, Manevrista=@man, PomocnikMasinovodje=@pm, MasinovodjaManevre=@mm, " +
                            "MaticnaStanicaID=@ms, Teren=@t, TerenStanicaID=@ts, Auto=@a, SamoDomicilna=@sd, Lekarski=@l, PeriodicniIspit=@pi, Skolovanje=@sk, " +
                            "Napomena=@n, " + (turnus ? "TurnusID=@tu, " : "") + (oj ? "OJStanicaID=@oj, " : "") + "Izmenio=@k WHERE DeSifra=@d AND RowVer=@rv",
                            "@akt", r.Aktivan, "@m", r.Masinovodja, "@pk", r.PregledacKola, "@v", r.Vozovodja, "@man", r.Manevrista,
                            "@pm", r.PomocnikMasinovodje, "@mm", r.MasinovodjaManevre, "@ms", (object)r.MaticnaStanicaID, "@t", r.Teren, "@ts", (object)teren,
                            "@a", r.Auto, "@sd", r.SamoDomicilna, "@l", r.Lekarski, "@pi", r.PeriodicniIspit, "@sk", r.Skolovanje,
                            "@n", (object)r.Napomena, "@tu", (object)r.TurnusID, "@oj", (object)r.OJStanicaID, "@k", PlaniranjeDb.Korisnik, "@d", r.DeSifra, "@rv", (object)r.RowVer))
                            if (cmd.ExecuteNonQuery() == 0) { sukobi.Add(r.Naziv ?? r.DeSifra.ToString()); continue; }
                        if (turnus && r.TurnusID.HasValue && r.TurnusID != stariTurnus)
                            TurnusPlanRepo.TurnusPromenjenNaOsoblju(c, tx, r.DeSifra, r.TurnusID.Value, sada);
                        if (r.ZatvoriTeren && !r.Teren && OsobljeStanicaRepo.Postoji) OsobljeStanicaRepo.ZatvoriTeren(c, tx, r.DeSifra);
                    }
                    if (sukobi.Count > 0)
                    {
                        tx.Rollback();
                        throw new DBConcurrencyException("Podatke ovih radnika je u međuvremenu promenio drugi korisnik, pa ništa nije sačuvano. Osvežite prikaz:\n\n" +
                            string.Join("\n", sukobi.Take(15)));
                    }
                    tx.Commit();
                }
                catch (DBConcurrencyException) { throw; }
                catch { tx.Rollback(); throw; }
            }
        }

        // Odsustva, turnusi i zadaci imaju strani ključ na OP_OsobljePlan. Radnik koji se tako doda nije aktivan za planiranje.
        internal static void ObezbediPlan(int deSifra)
        {
            using (var c = Db.Open())
            using (var cmd = Db.Command(c, null,
                "IF NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePlan WHERE DeSifra=@d) " +
                "INSERT planiranje.OP_OsobljePlan (DeSifra, Aktivan, UPlaniranju, Izmenio) VALUES (@d, 0, 0, @k)",
                "@d", deSifra, "@k", PlaniranjeDb.Korisnik))
                cmd.ExecuteNonQuery();
        }

        // Najnoviji pregled svakog radnika iz dbo.ZdravPreg; rok je datum pregleda + period u mesecima.
        // Pregled bez datuma ili bez perioda (NULL ili 0) nema rok i ne važi. Važi i na dan isteka, pa je „važi“ isto što i PreostaloDana >= 0.
        // Više pregleda istog radnika: važi i prikazuje se samo najnoviji (isti datum: poslednji upisan, veći ZpStZapisa).
        // Prikaz: aktivni radnik sa bar jednom ulogom (iz OP_OsobljePlan kroz pogled); tabela prikazuje samo njih.
        private const string PoslednjiPregledi =
            "WITH Poslednji AS (SELECT z.ZpSifDe, z.ZpDatPregleda, z.ZpObdobjPreglM, " +
            "ROW_NUMBER() OVER (PARTITION BY z.ZpSifDe ORDER BY z.ZpDatPregleda DESC, z.ZpStZapisa DESC) AS rn FROM dbo.ZdravPreg z), " +
            "Pregled AS (SELECT o.DeSifra, o.Ime + N' ' + o.Prezime AS Radnik, p.ZpDatPregleda, p.ZpObdobjPreglM, " +
            "CASE WHEN p.ZpObdobjPreglM > 0 THEN CAST(DATEADD(MONTH, p.ZpObdobjPreglM, p.ZpDatPregleda) AS date) END AS DatumIsteka, " +
            "CAST(CASE WHEN o.Aktivan = 1 AND (o.Masinovodja = 1 OR o.PregledacKola = 1 OR o.Vozovodja = 1 OR o.Manevrista = 1 " +
            "OR o.PomocnikMasinovodje = 1 OR o.MasinovodjaManevre = 1) THEN 1 ELSE 0 END AS bit) AS Prikaz " +
            "FROM planiranje.OP_vOsoblje o LEFT JOIN Poslednji p ON p.ZpSifDe = o.DeSifra AND p.rn = 1) ";

        // Datum isteka najnovijeg lekarskog pregleda po radniku (samo radnici sa poznatim rokom); baza bez dbo.ZdravPreg daje prazno.
        internal static Dictionary<int, DateTime> IstekLekarskih()
        {
            var d = new Dictionary<int, DateTime>();
            using (var c = Db.Open())
            {
                if (Db.Table(c, null, "SELECT OBJECT_ID(N'dbo.ZdravPreg', N'U') AS o").Rows[0].IsNull("o")) return d;
                foreach (DataRow r in Db.Table(c, null, PoslednjiPregledi + "SELECT DeSifra, DatumIsteka FROM Pregled WHERE DatumIsteka IS NOT NULL").Rows)
                    d[Convert.ToInt32(r["DeSifra"])] = Convert.ToDateTime(r["DatumIsteka"]);
            }
            return d;
        }

        // Tab Zdravstveni pregledi: najhitniji prvi, a radnici bez važećeg roka na dnu.
        internal static DataTable ZdravstveniPregledi()
        {
            using (var c = Db.Open())
                return Db.Table(c, null, PoslednjiPregledi +
                    "SELECT DeSifra, Radnik, CAST(ZpDatPregleda AS date) AS DatumPregleda, CAST(ZpObdobjPreglM AS int) AS VaziMeseci, " +
                    "DatumIsteka, DATEDIFF(DAY, CAST(GETDATE() AS date), DatumIsteka) AS PreostaloDana " +
                    "FROM Pregled WHERE Prikaz = 1 ORDER BY CASE WHEN DatumIsteka IS NULL THEN 1 ELSE 0 END, PreostaloDana, Radnik");
        }

        // Dugme Ažuriraj: Lekarski za sve radnike u jednoj transakciji. Menjaju se samo redovi kojima se vrednost razlikuje.
        // Radniku bez reda u OP_OsobljePlan red se pravi samo kad pregled važi, i to kao neaktivan (Aktivan = UPlaniranju = 0).
        // Brojevi u poruci su za radnike iz tabele (Prikaz); PromenjenoOstalih su promene neaktivnima i radnicima bez uloga.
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
                        "INSERT @s (DeSifra, Vazi, Staro, Prikaz) SELECT DISTINCT x.DeSifra, x.Vazi, ISNULL(op.Lekarski, 0), x.Prikaz " +
                        "FROM (SELECT DeSifra, CAST(CASE WHEN DATEDIFF(DAY, CAST(GETDATE() AS date), DatumIsteka) >= 0 THEN 1 ELSE 0 END AS bit) AS Vazi, Prikaz FROM Pregled) x " +
                        "LEFT JOIN planiranje.OP_OsobljePlan op ON op.DeSifra = x.DeSifra; " +
                        "UPDATE p SET Lekarski = s.Vazi, Izmenio = @k FROM planiranje.OP_OsobljePlan p JOIN @s s ON s.DeSifra = p.DeSifra WHERE p.Lekarski <> s.Vazi; " +
                        "INSERT planiranje.OP_OsobljePlan (DeSifra, Aktivan, UPlaniranju, Lekarski, Izmenio) " +
                        "SELECT s.DeSifra, 0, 0, 1, @k FROM @s s WHERE s.Vazi = 1 AND NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePlan p WHERE p.DeSifra = s.DeSifra); " +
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

        // Dostupnost: kvalifikacije jednog radnika. Serija je u OP_OsobljeLokomotiva (LokomotivaID = ID serije, dorada 2).
        internal static DataTable Kvalifikacije(int deSifra)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT N'Pruga' AS Vrsta, p.Naziv + CASE WHEN k.OdStanicaID IS NOT NULL AND k.DoStanicaID IS NOT NULL " +
                    "AND (k.OdStanicaID <> pr.PrvaID OR k.DoStanicaID <> pr.PoslednjaID) THEN N' (deo: ' + ISNULL(so.Naziv, N'?') + N' – ' + ISNULL(sd.Naziv, N'?') + N')' ELSE N'' END AS Naziv, k.VaziDo " +
                    "FROM planiranje.OP_OsobljePruga k JOIN planiranje.OP_Pruga p ON p.ID = k.PrugaID " +
                    "OUTER APPLY (SELECT (SELECT TOP 1 m.StanicaID FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = k.PrugaID AND m.StanicaID IS NOT NULL ORDER BY m.RB) AS PrvaID, " +
                    "(SELECT TOP 1 m.StanicaID FROM planiranje.OP_PrugaMesto m WHERE m.PrugaID = k.PrugaID AND m.StanicaID IS NOT NULL ORDER BY m.RB DESC) AS PoslednjaID) pr " +
                    "LEFT JOIN planiranje.OP_Stanice so ON so.ID = k.OdStanicaID LEFT JOIN planiranje.OP_Stanice sd ON sd.ID = k.DoStanicaID " +
                    "WHERE k.DeSifra = @d " +
                    "UNION ALL SELECT N'Serija', s.Oznaka, k.VaziDo FROM planiranje.OP_OsobljeLokomotiva k JOIN planiranje.OP_SerijeLokomotiva s ON s.ID = k.LokomotivaID WHERE k.DeSifra = @d " +
                    "ORDER BY 1, 2",
                    "@d", deSifra);
        }
    }
}
