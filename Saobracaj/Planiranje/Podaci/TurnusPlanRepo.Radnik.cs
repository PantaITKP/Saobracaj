using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Podaci
{
    // Poslednja promena dana iz istorije (OP_TurnusPlanDanIstorija) – kolona „Ko je menjao“ / „Razlog“ u prozoru Turnus radnika.
    internal sealed class PromenaDana
    {
        internal DateTime Vreme;
        internal string Ko, Forma, Radnja, Razlog;
    }

    // Plan jednog radnika za jedan mesec (Osoblje → desni klik → „Turnus radnika…“). Samo čitanje.
    internal sealed class PlanRadnika
    {
        internal int DeSifra;
        internal string Naziv;
        internal bool Postoji;                      // radnik je u OP_OsobljePlan
        internal bool Aktivan;
        internal int? MaticnaID;
        internal string Maticna, OJ;
        internal int? TurnusID;                     // tekući turnus radnika (OP_OsobljePlan.TurnusID)
        internal string Teren;                      // „Teren: <stanica> (od – do)“ kada je radnik danas na terenu; inače null
        internal DateTime Mesec;
        internal bool ImaSemu;                      // OP_TurnusPlanDan i ostale tabele plana postoje
        internal List<DateTime> Meseci = new List<DateTime>();   // meseci u kojima radnik ima plan (rastuće)
        internal TurnusPlanRepo.PodaciPrikaza Podaci;            // jedan radnik; Dani = mesec ± 31 dan (ograničenja, kod kuće)
        internal Dictionary<DateTime, string> Promene = new Dictionary<DateTime, string>();          // tooltip „Poslednje promene dana“
        internal Dictionary<DateTime, PromenaDana> Poslednja = new Dictionary<DateTime, PromenaDana>();
        internal Dictionary<int, string> Stanice = new Dictionary<int, string>();                    // nazivi matičnih stanica iz plana meseca
        internal DanPlana Danas;                    // današnji red plana (potvrda iz prozora), bez obzira na izabrani mesec
        internal bool ImaPlan { get { return Meseci.Count > 0; } }
    }

    internal static partial class TurnusPlanRepo
    {
        // Jedan radnik, jedan mesec: zaglavlje (Osoblje), plan meseca ± 31 dan, odsustva, lekarski, istorija promena dana meseca.
        internal static PlanRadnika ZaRadnika(int deSifra, DateTime mesec)
        {
            using (var c = Db.Open()) return ZaRadnika(c, null, deSifra, mesec);
        }

        internal static PlanRadnika ZaRadnika(SqlConnection c, SqlTransaction tx, int deSifra, DateTime mesec)
        {
            DateTime od = new DateTime(mesec.Year, mesec.Month, 1), @do = od.AddMonths(1), danas = DateTime.Today;
            var p = new PlanRadnika { DeSifra = deSifra, Mesec = od };
            bool oj = OsobljeRepo.ImaOJ, turnus = OsobljeRepo.ImaTurnus, periodi = OsobljeStanicaRepo.Postoji;
            DataTable z = Db.Table(c, tx,
                "SELECT p.DeSifra, RTRIM(d.DePriimek) + N' ' + RTRIM(d.DeIme) AS Naziv, p.Aktivan, p.MaticnaStanicaID, sm.Naziv AS Maticna, " +
                (oj ? "so.Naziv AS OJ, " : "CAST(NULL AS nvarchar(100)) AS OJ, ") +
                (turnus ? "p.TurnusID, " : "CAST(NULL AS int) AS TurnusID, ") +
                "p.Teren, st.Naziv AS TerenNaziv, " +
                (periodi ? "tr.[Od] AS TerenOd, tr.[Do] AS TerenDo " : "CAST(NULL AS datetime) AS TerenOd, CAST(NULL AS datetime) AS TerenDo ") +
                "FROM planiranje.OP_OsobljePlan p JOIN dbo.Delavci d ON d.DeSifra = p.DeSifra " +
                "LEFT JOIN planiranje.OP_Stanice sm ON sm.ID = p.MaticnaStanicaID " +
                (oj ? "LEFT JOIN planiranje.OP_Stanice so ON so.ID = p.OJStanicaID " : "") +
                "LEFT JOIN planiranje.OP_Stanice st ON st.ID = p.TerenStanicaID " +
                (periodi ? "LEFT JOIN planiranje.OP_OsobljeStanica tr ON tr.ID = (SELECT TOP 1 y.ID FROM planiranje.OP_OsobljeStanica y " +
                           "WHERE y.DeSifra = p.DeSifra AND y.Vrsta = N'TEREN' AND (y.[Do] IS NULL OR y.[Do] >= @danas) ORDER BY y.[Od], y.ID) " : "") +
                "WHERE p.DeSifra = @d", "@d", deSifra, "@danas", danas);
            if (z.Rows.Count > 0)
            {
                DataRow r = z.Rows[0];
                p.Postoji = true;
                p.Naziv = Convert.ToString(r["Naziv"]);
                p.Aktivan = !r.IsNull("Aktivan") && Convert.ToBoolean(r["Aktivan"]);
                p.MaticnaID = r.IsNull("MaticnaStanicaID") ? (int?)null : Convert.ToInt32(r["MaticnaStanicaID"]);
                p.Maticna = r.IsNull("Maticna") ? null : Convert.ToString(r["Maticna"]);
                p.OJ = r.IsNull("OJ") ? null : Convert.ToString(r["OJ"]);
                p.TurnusID = r.IsNull("TurnusID") ? (int?)null : Convert.ToInt32(r["TurnusID"]);
                bool teren = !r.IsNull("Teren") && Convert.ToBoolean(r["Teren"]);
                DateTime? tOd = r.IsNull("TerenOd") ? (DateTime?)null : Convert.ToDateTime(r["TerenOd"]);
                DateTime? tDo = r.IsNull("TerenDo") ? (DateTime?)null : Convert.ToDateTime(r["TerenDo"]);
                // Danas na terenu: Teren čekiran i (bez perioda ili period koji je počeo).
                if (teren && (!tOd.HasValue || tOd.Value.Date <= danas))
                    p.Teren = "Teren: " + (r.IsNull("TerenNaziv") ? "(stanica nije izabrana)" : Convert.ToString(r["TerenNaziv"])) +
                              (tOd.HasValue ? " (od " + tOd.Value.ToString("dd.MM.yyyy.") + (tDo.HasValue ? " do " + tDo.Value.ToString("dd.MM.yyyy.") : "") + ")" : "");
            }
            else
                p.Naziv = Convert.ToString(Db.Table(c, tx, "SELECT RTRIM(DePriimek) + N' ' + RTRIM(DeIme) AS Naziv FROM dbo.Delavci WHERE DeSifra = @d", "@d", deSifra)
                                              .Rows.Cast<DataRow>().Select(x => x["Naziv"]).FirstOrDefault() ?? ("radnik " + deSifra));

            p.ImaSemu = ImaPlan(c, tx);
            if (!p.ImaSemu) return p;
            p.Meseci = Db.Table(c, tx, "SELECT DISTINCT YEAR(Datum) AS G, MONTH(Datum) AS M FROM planiranje.OP_TurnusPlanDan WHERE DeSifra = @d", "@d", deSifra)
                .Rows.Cast<DataRow>().Select(x => new DateTime(Convert.ToInt32(x["G"]), Convert.ToInt32(x["M"]), 1)).OrderBy(x => x).ToList();

            var pp = new PodaciPrikaza { Turnusi = Turnusi(c, tx) };
            pp.Dani = Dani(c, tx, "pd.DeSifra = @d AND pd.Datum >= @od AND pd.Datum < @do", "@d", deSifra, "@od", od.AddDays(-31), "@do", @do.AddDays(31));
            // Turnus za proveru ograničenja i kod kuće: turnus iz plana meseca (poslednji dan), inače tekući turnus radnika.
            DanPlana posl = pp.Dani.Where(x => x.Datum >= od && x.Datum < @do).OrderByDescending(x => x.Datum).FirstOrDefault();
            int? t = posl != null ? posl.TurnusID : p.TurnusID;
            pp.Radnici.Add(new RadnikTurnusa { DeSifra = deSifra, Naziv = p.Naziv, TurnusID = t });
            var lista = new List<int> { deSifra };
            pp.Odsustva = Odsustva(c, tx, lista, od.AddDays(-31), @do.AddDays(31));
            pp.IstekLekarskog = IstekLekarskih(c, tx, lista);
            pp.Zahtevi = ZahteviNaCekanju(c, tx, lista, od, @do);
            if (posl != null)
            {
                // OP_077: datum početka grupe u kojoj je radnik generisan (matična ili OJ).
                DataRow g = Db.Table(c, tx, "SELECT TurnusGrupa, MaticnaStanicaID, OJStanicaID FROM planiranje.OP_OsobljePlan WHERE DeSifra = @d", "@d", deSifra)
                    .Rows.Cast<DataRow>().FirstOrDefault();
                int? kljuc = g == null ? null : GrupaTurnusa.KljucRadnika(g);
                pp.DatumPocetka = DatumPocetka(c, tx, kljuc ?? posl.StanicaID ?? 0);
            }
            p.Podaci = pp;
            p.Danas = Dani(c, tx, "pd.DeSifra = @d AND pd.Datum = @dan", "@d", deSifra, "@dan", danas).FirstOrDefault();

            // Nazivi matičnih stanica iz plana meseca (radnik je mogao promeniti matičnu tokom meseca).
            List<int> st = pp.Dani.Where(x => x.Datum >= od && x.Datum < @do && x.StanicaID.HasValue).Select(x => x.StanicaID.Value).Distinct().ToList();
            if (p.MaticnaID.HasValue && !st.Contains(p.MaticnaID.Value)) st.Add(p.MaticnaID.Value);
            if (st.Count > 0)
                foreach (DataRow r in Db.Table(c, tx, "SELECT ID, Naziv FROM planiranje.OP_Stanice WHERE ID IN (" +
                                                      string.Join(",", st.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray()) + ")").Rows)
                    p.Stanice[Convert.ToInt32(r["ID"])] = Convert.ToString(r["Naziv"]);

            // Istorija dana meseca: tooltip (poslednjih 6) i poslednja promena po danu.
            bool nove = ImaRazlogIstorije(c, tx);
            DataTable ist = Db.Table(c, tx,
                "SELECT Datum, Promenjeno, Promenio, Radnja, " + (nove ? "Forma, Razlog" : "CAST(NULL AS nvarchar(30)) AS Forma, CAST(NULL AS nvarchar(300)) AS Razlog") + ", ID " +
                "FROM planiranje.OP_TurnusPlanDanIstorija WHERE DeSifra = @d AND Datum >= @od AND Datum < @do ORDER BY Datum, Promenjeno DESC, ID DESC",
                "@d", deSifra, "@od", od, "@do", @do);
            foreach (var g in ist.Rows.Cast<DataRow>().GroupBy(x => Convert.ToDateTime(x["Datum"]).Date))
            {
                p.Promene[g.Key] = TekstPromena(g.Take(6));
                DataRow prva = g.First();
                p.Poslednja[g.Key] = new PromenaDana
                {
                    Vreme = Convert.ToDateTime(prva["Promenjeno"]), Ko = Convert.ToString(prva["Promenio"]),
                    Forma = prva.IsNull("Forma") ? null : Convert.ToString(prva["Forma"]), Radnja = Convert.ToString(prva["Radnja"]),
                    Razlog = prva.IsNull("Razlog") ? null : Convert.ToString(prva["Razlog"])
                };
            }
            return p;
        }
    }
}
