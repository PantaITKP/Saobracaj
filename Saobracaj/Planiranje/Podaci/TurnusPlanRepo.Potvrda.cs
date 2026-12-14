using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // Okvir izmene plana za istoriju (OP_066): forma sa koje je izmena (Osoblje, Turnusi …) i razlog. Forma ga postavlja oko poziva
    // repoa, u niti koja radi upis (EkranOP.Ucitaj radi u pozadini – zato IzmenaPlana.U(...) unutar lambde).
    internal sealed class IzmenaPlana : IDisposable
    {
        [ThreadStatic] private static IzmenaPlana tekuca;
        internal readonly string Forma, Razlog;
        private readonly IzmenaPlana prethodna;

        private IzmenaPlana(string forma, string razlog)
        {
            Forma = forma;
            Razlog = string.IsNullOrWhiteSpace(razlog) ? null : razlog.Trim();
            prethodna = tekuca;
            tekuca = this;
        }

        internal static IzmenaPlana Postavi(string forma, string razlog) { return new IzmenaPlana(forma, razlog); }

        // Razlog koji nije zadat dobija podrazumevani (odsustvo, usklađivanje); forma ostaje spoljna.
        internal static IzmenaPlana Podrazumevani(string razlog) { return new IzmenaPlana(TekucaForma, TekuciRazlog ?? razlog); }

        internal static T U<T>(string forma, string razlog, Func<T> radnja)
        {
            using (Postavi(forma, razlog)) return radnja();
        }

        internal static string TekucaForma { get { return tekuca == null ? null : tekuca.Forma; } }
        internal static string TekuciRazlog { get { return tekuca == null ? null : tekuca.Razlog; } }

        public void Dispose() { tekuca = prethodna; }
    }

    // Ručna izmena današnjeg dana bez razloga (forma pita razlog i ponavlja izmenu).
    internal sealed class RazlogPotrebanException : InvalidOperationException
    {
        internal RazlogPotrebanException(string poruka) : base(poruka) { }
    }

    // Potvrda današnje smene (OP_066): jedan servis za formu Osoblje i formu Turnusi. Posle svake promene javlja događaj Promenjeno
    // (DeSifra, datum) – otvorene forme odmah osvežavaju red / ćeliju; pri aktiviranju prozora forma stanje ponovo čita iz baze.
    internal static class PotvrdaSmene
    {
        internal const string FormaOsoblje = "Osoblje", FormaTurnusi = "Turnusi";
        internal const string RadnjaPotvrda = "POTVRDA", RadnjaSkinuta = "SKINUTA POTVRDA";
        internal const string PorukaZakljucano = "Potvrđeno – skini potvrdu (Osoblje ili Turnusi) da bi menjao.";
        internal const int NajmanjeZnakovaRazloga = 3;

        // Javlja se na niti koja je izvršila promenu; forma prelazi na svoju nit (BeginInvoke).
        internal static event Action<int, DateTime> Promenjeno;

        internal static void Javi(int deSifra, DateTime datum)
        {
            Action<int, DateTime> h = Promenjeno;
            if (h != null) h(deSifra, datum.Date);
        }

        // Radna smena dana: D / N sa vremenom (ili I sa izabranom varijantom), nije otkazana, nije odsustvo.
        internal static bool RadnaSmena(DanPlana e)
        {
            return e != null && e.Status != TurnusPlan.Otkazano && e.Odsustvo == null && (e.Tip == 'D' || e.Tip == 'N') && e.Od.HasValue
                && (e.PraviloTip != 'I' || e.Varijanta.HasValue);
        }

        // Zašto se dan ne može potvrditi (null = može). Status V se ovde ne gleda (potvrđen dan može da se skine).
        internal static string ZastoNeMoze(DanPlana e, DateTime danas)
        {
            if (e == null) return "Radnik danas nema plan turnusa.";
            if (e.Datum != danas.Date) return "Potvrđuje se samo današnja smena.";
            if (e.Status == TurnusPlan.Otkazano) return "Današnja smena je otkazana.";
            if (e.Odsustvo != null) return "Radnik je danas odsutan (" + TurnusPlan.NazivOdsustva(e.Odsustvo) + ").";
            if (e.PraviloTip == 'I' && !e.Varijanta.HasValue) return "Prvo izaberite dnevnu ili noćnu smenu.";
            if (!RadnaSmena(e)) return "Danas nema radne smene (dnevna ili noćna).";
            return null;
        }

        // Uslov za kolonu „Potvrđena“ na Osoblju (d = red plana danas, r = pravilo dana) – isto što i ZastoNeMoze.
        internal static string SqlMoguca(string d, string r)
        {
            return "CASE WHEN " + d + ".ID IS NOT NULL AND " + d + ".Status <> 'X' AND " + d + ".Odsustvo IS NULL AND " + d + ".Tip IN ('D', 'N') AND " + d + ".[Od] IS NOT NULL " +
                   "AND (" + r + ".Tip <> 'I' OR " + d + ".Varijanta IS NOT NULL) THEN 1 ELSE 0 END";
        }

        internal static string NazivRadnje(string radnja)
        {
            switch ((radnja ?? "").Trim())
            {
                case RadnjaPotvrda: return "potvrda";
                case RadnjaSkinuta: return "skinuta potvrda";
                case "IZBOR": return "izbor dan / noć";
                case "OTKAZ": return "otkaz";
                case "VRATI": return "vraćeno na plan";
                case "NAPOMENA": return "napomena";
                case "POMERANJE": return "pomeranje";
                case "ZAMENA": return "zamena";
                case "POMAK": return "pomak";
                case "TURNUS": return "promena turnusa";
                case "PREDLOG": return "vraćeno na predlog";
                case "PONISTI": return "poništavanje";
                case "PRERACUN": return "preračun";
                case "PROMENA": return "promena dana";
                case "ODSUSTVO": return "odsustvo";
                case "GENERISANJE": return "generisanje";
                case "BRISANJE": return "brisanje";
                case "KODKUCE": return "kod kuće";
                default: return (radnja ?? "").ToLowerInvariant();
            }
        }
    }

    // Obaveštenje o izmeni plana turnusa u aplikaciji (Osoblje → Turnus radnika): javljaju ga forme posle uspešnog upisa
    // (Turnusi: izmena dana, generisanje, usklađivanje odsustava, dopuna; Osoblje: čuvanje turnusa / stanice; odsustvo sa obe forme).
    // deSifra = null: izmena više radnika ili nepoznat radnik – svaki otvoren prozor radnika se osvežava (čita samo jednog radnika).
    // Potvrda i skidanje potvrde idu kroz PotvrdaSmene.Promenjeno.
    internal static class ObavestenjePlana
    {
        internal const string FormaTurnusRadnika = "Turnus radnika";

        internal static event Action<int?> Promenjen;

        internal static void Javi(int? deSifra)
        {
            Action<int?> h = Promenjen;
            if (h == null) return;
            try { h(deSifra); }
            catch (Exception ex) { OperationalDiagnostics.Write("Obaveštenje plana: " + ex.Message); }
        }
    }

    internal static partial class TurnusPlanRepo
    {
        // Radnje koje su ručna izmena: današnji dan traži razlog (OP_066). Generator, napomena i potvrda imaju svoja pravila.
        private static readonly HashSet<string> RucneRadnje = new HashSet<string>
        {
            "IZBOR", "OTKAZ", "VRATI", "POMERANJE", "ZAMENA", "POMAK", "TURNUS", "PREDLOG", "PONISTI", "PRERACUN", "PROMENA", "ODSUSTVO", "KODKUCE"
        };

        private static bool? imaRazlogIstorije;

        // OP_066: kolone Razlog / Forma u OP_TurnusPlanDanIstorija.
        internal static bool ImaRazlogIstorije(SqlConnection c, SqlTransaction tx)
        {
            if (imaRazlogIstorije == true) return true;
            DataRow r = Db.Table(c, tx, "SELECT COL_LENGTH('planiranje.OP_TurnusPlanDanIstorija', 'Razlog') AS r, COL_LENGTH('planiranje.OP_TurnusPlanDanIstorija', 'Forma') AS f").Rows[0];
            imaRazlogIstorije = !r.IsNull("r") && !r.IsNull("f");
            return imaRazlogIstorije.Value;
        }

        internal static bool ImaRazlogIstorije()
        {
            using (var c = Db.Open()) return ImaRazlogIstorije(c, null);
        }

        // Kopija reda u istoriju pre izmene, sa formom i razlogom iz okvira izmene. Ručna izmena današnjeg dana bez razloga se odbija;
        // prošli dan se nikad ne menja (zaštita i u bazi: okidač TR_OP_TurnusPlanDan_ProsliDani).
        private static void Istorija(SqlConnection c, SqlTransaction tx, int planId, string radnja, char uloga)
        {
            Istorija(c, tx, planId, radnja, uloga, IzmenaPlana.TekuciRazlog);
        }

        private static void Istorija(SqlConnection c, SqlTransaction tx, int planId, string radnja, char uloga, string razlog)
        {
            DataTable t = Db.Table(c, tx, "SELECT Datum FROM planiranje.OP_TurnusPlanDan WHERE ID = @id", "@id", planId);
            if (t.Rows.Count > 0)
            {
                DateTime datum = Convert.ToDateTime(t.Rows[0]["Datum"]).Date;
                if (datum < DateTime.Today) throw new InvalidOperationException("Dan " + datum.ToString("dd.MM.yyyy.") + " je prošao – prošli dani se ne menjaju.");
                if (datum == DateTime.Today && RucneRadnje.Contains(radnja) && (razlog == null || razlog.Trim().Length < PotvrdaSmene.NajmanjeZnakovaRazloga))
                    throw new RazlogPotrebanException("Promena današnjeg dana traži razlog (najmanje " + PotvrdaSmene.NajmanjeZnakovaRazloga + " znaka).");
            }
            string r = string.IsNullOrWhiteSpace(razlog) ? null : razlog.Trim();
            if (r != null && r.Length > 300) r = r.Substring(0, 300);
            string forma = IzmenaPlana.TekucaForma;
            if (forma != null && forma.Length > 30) forma = forma.Substring(0, 30);
            bool nove = ImaRazlogIstorije(c, tx);
            Izvrsi(c, tx,
                "INSERT planiranje.OP_TurnusPlanDanIstorija (PlanDanID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, " +
                "Izmenio, DatumIzmene, Napomena, MaticnaStanicaID, Radnja, Promenio, Promenjeno, Uloga, Odsustvo" + (nove ? ", Razlog, Forma" : "") + ") " +
                "SELECT ID, DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Izmenio, DatumIzmene, Napomena, MaticnaStanicaID, " +
                "@r, @k, GETDATE(), @u, Odsustvo" + (nove ? ", @raz, @f" : "") + " FROM planiranje.OP_TurnusPlanDan WHERE ID = @id",
                "@r", radnja, "@k", PlaniranjeDb.Korisnik, "@u", uloga.ToString(), "@id", planId, "@raz", (object)r, "@f", (object)forma);
        }

        // Današnji red plana radnika (null = nema).
        internal static DanPlana DanasRadnika(int deSifra, DateTime danas)
        {
            using (var c = Db.Open())
                return ImaPlan(c, null) ? DanRadnika(c, null, deSifra, danas.Date) : null;
        }

        // Potvrda današnje smene: Status → V, zapis u istoriju (ko, kada, forma, POTVRDA), odmah u bazi; javlja Promenjeno.
        internal static DanPlana PotvrdiDanas(int deSifra, string forma, DateTime danas)
        {
            DanPlana d;
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    d = PotvrdiDanas(c, tx, deSifra, forma, danas);
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
            PotvrdaSmene.Javi(deSifra, danas);
            return d;
        }

        internal static DanPlana PotvrdiDanas(SqlConnection c, SqlTransaction tx, int deSifra, string forma, DateTime danas)
        {
            if (!ImaPlan(c, tx)) throw new InvalidOperationException(PorukaSema);
            Db.Lock(c, tx, "OP_Osoba_" + deSifra);
            DanPlana e = DanRadnika(c, tx, deSifra, danas.Date);
            string zasto = PotvrdaSmene.ZastoNeMoze(e, danas);
            if (zasto != null) throw new InvalidOperationException(zasto);
            if (e.Status == TurnusPlan.Potvrdjeno) throw new InvalidOperationException("Današnja smena je već potvrđena (osvežite prikaz).");
            using (IzmenaPlana.Postavi(forma, null))
                Istorija(c, tx, e.ID, PotvrdaSmene.RadnjaPotvrda, TurnusPlan.UlogaPlaner, null);
            // Uloga reda se ne menja: posle skidanja potvrde dan izgleda kao običan planirani dan.
            int n;
            using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_TurnusPlanDan SET Status = 'V', Izmenio = @k, DatumIzmene = GETDATE() WHERE ID = @id AND Status = 'P'",
                                        "@k", PlaniranjeDb.Korisnik, "@id", e.ID))
                n = cmd.ExecuteNonQuery();
            if (n != 1) throw new InvalidOperationException("Dan je u međuvremenu promenjen (osvežite prikaz).");
            return DanRadnika(c, tx, deSifra, danas.Date);
        }

        // Skidanje potvrde: obavezan razlog (najmanje 3 znaka), Status → P, zapis „SKINUTA POTVRDA“ sa razlogom; javlja Promenjeno.
        internal static DanPlana SkiniPotvrdu(int deSifra, string razlog, string forma, DateTime danas)
        {
            DanPlana d;
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    d = SkiniPotvrdu(c, tx, deSifra, razlog, forma, danas);
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
            PotvrdaSmene.Javi(deSifra, danas);
            return d;
        }

        internal static DanPlana SkiniPotvrdu(SqlConnection c, SqlTransaction tx, int deSifra, string razlog, string forma, DateTime danas)
        {
            if (!ImaPlan(c, tx)) throw new InvalidOperationException(PorukaSema);
            string r = (razlog ?? "").Trim();
            if (r.Length < PotvrdaSmene.NajmanjeZnakovaRazloga) throw new InvalidOperationException("Unesite razlog skidanja potvrde (najmanje " + PotvrdaSmene.NajmanjeZnakovaRazloga + " znaka).");
            Db.Lock(c, tx, "OP_Osoba_" + deSifra);
            DanPlana e = DanRadnika(c, tx, deSifra, danas.Date);
            if (e == null || e.Status != TurnusPlan.Potvrdjeno) throw new InvalidOperationException("Današnja smena nije potvrđena (osvežite prikaz).");
            using (IzmenaPlana.Postavi(forma, r))
                Istorija(c, tx, e.ID, PotvrdaSmene.RadnjaSkinuta, TurnusPlan.UlogaPlaner, r);
            int n;
            using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_TurnusPlanDan SET Status = 'P', Izmenio = @k, DatumIzmene = GETDATE() WHERE ID = @id AND Status = 'V'",
                                        "@k", PlaniranjeDb.Korisnik, "@id", e.ID))
                n = cmd.ExecuteNonQuery();
            if (n != 1) throw new InvalidOperationException("Dan je u međuvremenu promenjen (osvežite prikaz).");
            return DanRadnika(c, tx, deSifra, danas.Date);
        }

        // Ranije uneti razlozi (padajući spisak dijaloga), najnoviji prvo.
        internal static List<string> RanijiRazlozi()
        {
            using (var c = Db.Open())
            {
                if (!ImaRazlogIstorije(c, null)) return new List<string>();
                return Db.Table(c, null,
                    "SELECT TOP 40 Razlog FROM planiranje.OP_TurnusPlanDanIstorija WHERE Razlog IS NOT NULL AND LEN(Razlog) >= 3 GROUP BY Razlog ORDER BY MAX(Promenjeno) DESC").Rows
                    .Cast<DataRow>().Select(x => Convert.ToString(x["Razlog"])).ToList();
            }
        }

        // Poslednje promene dana (tooltip ćelije na Turnusima i „Smena danas“ na Osoblju): vreme, ko, forma, radnja, razlog.
        internal static Dictionary<int, string> PoslednjePromene(IList<int> radnici, DateTime datum, int najvise)
        {
            var d = new Dictionary<int, string>();
            if (radnici == null || radnici.Count == 0) return d;
            using (var c = Db.Open())
            {
                if (!ImaPlan(c, null)) return d;
                bool nove = ImaRazlogIstorije(c, null);
                foreach (var deo in radnici.Distinct().Select((x, i) => new { x, i }).GroupBy(z => z.i / 300))
                {
                    string lista = string.Join(",", deo.Select(z => z.x.ToString(CultureInfo.InvariantCulture)).ToArray());
                    DataTable t = Db.Table(c, null,
                        "SELECT DeSifra, Promenjeno, Promenio, Radnja, " + (nove ? "Forma, Razlog" : "CAST(NULL AS nvarchar(30)) AS Forma, CAST(NULL AS nvarchar(300)) AS Razlog") + ", ID " +
                        "FROM planiranje.OP_TurnusPlanDanIstorija WHERE Datum = @dat AND DeSifra IN (" + lista + ") ORDER BY DeSifra, Promenjeno DESC, ID DESC",
                        "@dat", datum.Date);
                    foreach (var g in t.Rows.Cast<DataRow>().GroupBy(r => Convert.ToInt32(r["DeSifra"])))
                        d[g.Key] = TekstPromena(g.Take(najvise));
                }
            }
            return d;
        }

        // Poslednje promene po danu za prikaz perioda (tooltip ćelija gantograma na Turnusima): ključ (DeSifra, Datum).
        internal static Dictionary<Tuple<int, DateTime>, string> PromenePerioda(IList<int> radnici, DateTime od, DateTime doIskljucivo, int najvise)
        {
            var d = new Dictionary<Tuple<int, DateTime>, string>();
            if (radnici == null || radnici.Count == 0) return d;
            using (var c = Db.Open())
            {
                if (!ImaPlan(c, null)) return d;
                bool nove = ImaRazlogIstorije(c, null);
                foreach (var deo in radnici.Distinct().Select((x, i) => new { x, i }).GroupBy(z => z.i / 300))
                {
                    string lista = string.Join(",", deo.Select(z => z.x.ToString(CultureInfo.InvariantCulture)).ToArray());
                    DataTable t = Db.Table(c, null,
                        "SELECT DeSifra, Datum, Promenjeno, Promenio, Radnja, " + (nove ? "Forma, Razlog" : "CAST(NULL AS nvarchar(30)) AS Forma, CAST(NULL AS nvarchar(300)) AS Razlog") + ", ID " +
                        "FROM planiranje.OP_TurnusPlanDanIstorija WHERE Datum >= @od AND Datum < @do AND DeSifra IN (" + lista + ") ORDER BY DeSifra, Datum, Promenjeno DESC, ID DESC",
                        "@od", od.Date, "@do", doIskljucivo.Date);
                    foreach (var g in t.Rows.Cast<DataRow>().GroupBy(r => Tuple.Create(Convert.ToInt32(r["DeSifra"]), Convert.ToDateTime(r["Datum"]).Date)))
                        d[g.Key] = TekstPromena(g.Take(najvise));
                }
            }
            return d;
        }

        internal static string TekstPromena(IEnumerable<DataRow> redovi)
        {
            List<string> l = redovi.Select(r =>
                Convert.ToDateTime(r["Promenjeno"]).ToString("dd.MM. HH:mm") + " · " + Convert.ToString(r["Promenio"]) +
                (r.IsNull("Forma") ? "" : " · " + Convert.ToString(r["Forma"])) + " · " + PotvrdaSmene.NazivRadnje(Convert.ToString(r["Radnja"])) +
                (r.IsNull("Razlog") ? "" : " – „" + Convert.ToString(r["Razlog"]) + "“")).ToList();
            return l.Count == 0 ? null : "Poslednje promene dana:\n" + string.Join("\n", l.ToArray());
        }
    }
}
