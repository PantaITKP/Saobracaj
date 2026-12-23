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
    // Jedan zaposleni u pregledu objave meseca.
    internal sealed class ObjavaZaposlenog
    {
        internal int DeSifra;
        internal string Naziv;
        internal int DanaPlana;                         // redovi plana u mesecu
        internal DateTime? PoslednjaObjava;             // null = mesec mu nije objavljen
        internal List<DateTime> Promenjeni = new List<DateTime>();   // dani promenjeni posle poslednje objave
        internal bool Dozvoljen = true;                 // test režim: samo KpServer:TestSamoZaposleni

        internal bool Objavljen { get { return PoslednjaObjava.HasValue; } }
        // Prva objava ili ponovna sa promenama: dobija obaveštenje.
        internal bool DobijaObavestenje { get { return !Objavljen || Promenjeni.Count > 0; } }

        internal string Opis
        {
            get
            {
                if (!Dozvoljen) return "test režim: nije test nalog, preskače se";
                // 017: „Na poziv“ nema plan smena – telefon prikazuje samo potvrđene radne dane (OP_vTurnusZaposlenogDan), objava nema šta da pošalje.
                if (DanaPlana == 0) return "nema dana plana u mesecu (npr. turnus „Na poziv“) – preskače se";
                if (!Objavljen) return "prva objava (" + DanaPlana + " dana plana)";
                if (Promenjeni.Count == 0) return "bez promena od " + PoslednjaObjava.Value.ToString("dd.MM. HH:mm") + " – bez obaveštenja";
                return "promenjeno " + Promenjeni.Count + ": " + MobilniTurnus.ListaDana(Promenjeni, 12);
            }
        }
    }

    internal sealed class PregledObjave
    {
        internal DateTime Mesec;
        internal List<ObjavaZaposlenog> Zaposleni = new List<ObjavaZaposlenog>();

        // „Nije objavljeno” / „Objavljeno dd.MM. HH:mm” / „Ima neobjavljenih izmena (N)” (prompt 009, Faza 2).
        internal string Stanje
        {
            get
            {
                List<ObjavaZaposlenog> l = Zaposleni.Where(z => z.DanaPlana > 0).ToList();
                if (l.Count == 0) return "Nema plana za " + MobilniTurnus.NazivMeseca(Mesec) + ".";
                List<ObjavaZaposlenog> objavljeni = l.Where(z => z.Objavljen).ToList();
                if (objavljeni.Count == 0) return "Nije objavljeno";
                int izmena = objavljeni.Sum(z => z.Promenjeni.Count);
                int bez = l.Count - objavljeni.Count;
                string s = izmena > 0 ? "Ima neobjavljenih izmena (" + izmena + ")"
                         : "Objavljeno " + objavljeni.Max(z => z.PoslednjaObjava.Value).ToString("dd.MM. HH:mm");
                return s + (bez > 0 ? " · nije objavljeno za " + bez + " od " + l.Count + " zaposlenih" : "");
            }
        }
    }

    internal sealed class RezultatObjave
    {
        internal int Prvih, Ponovnih, BezPromena;
        internal List<string> Upisi = new List<string>();   // „Mobile_TurnusObjava ID …, Notifikacije ID …” (izveštaj testa)

        internal string Opis
        {
            get
            {
                return "Objavljeno: prva objava " + Prvih + ", promena turnusa " + Ponovnih + ", bez promena (bez obaveštenja) " + BezPromena + ".";
            }
        }
    }

    internal static partial class MobilniTurnus
    {
        internal static string ListaDana(IEnumerable<DateTime> dani, int najvise)
        {
            List<DateTime> l = dani.Distinct().OrderBy(d => d).ToList();
            return string.Join(", ", l.Take(najvise).Select(KratakDatum).ToArray()) + (l.Count > najvise ? " … (" + l.Count + ")" : "");
        }

        private sealed class SadrzajDana
        {
            internal char Tip;
            internal DateTime? Od, Do;
            internal string Odsustvo;
            internal bool Otkazan;

            internal static SadrzajDana Iz(DataRow r)
            {
                return new SadrzajDana
                {
                    Tip = Convert.ToString(r["Tip"]).Trim().FirstOrDefault(),
                    Od = r.IsNull("Od") ? (DateTime?)null : Convert.ToDateTime(r["Od"]),
                    Do = r.IsNull("Do") ? (DateTime?)null : Convert.ToDateTime(r["Do"]),
                    Odsustvo = r.IsNull("Odsustvo") ? null : Convert.ToString(r["Odsustvo"]).Trim(),
                    Otkazan = Convert.ToString(r["Status"]).Trim() == TurnusPlan.Otkazano.ToString()
                };
            }

            internal bool Isto(SadrzajDana b)
            {
                return b != null && Tip == b.Tip && Od == b.Od && Do == b.Do && Odsustvo == b.Odsustvo && Otkazan == b.Otkazan;
            }
        }

        // Dani zaposlenog u mesecu koji se posle objave razlikuju od onoga što zaposleni zna.
        // Istorija čuva red PRE svake izmene: prvi snimak posle objave = stanje objave. Izmena iz odobrenog zahteva (Forma „Mobilna – zahtev”)
        // je zaposlenom već javljena (TurnusOdgovor), pa posle nje „zna” stanje posle te izmene. Generator i potvrda bez promene sadržaja se ne broje.
        // 015: odluku upisuje procedura OP_OdluciZahtevTurnusa (Forma = izvor odluke), pa se izmena iz zahteva prepoznaje i po razlogu
        // („Zahtev zaposlenog #N: …“ pri odobrenju, „Naknadno odbijen zahtev zaposlenog #N: …“ pri naknadnom odbijanju – oba javljena zaposlenom).
        private static List<DateTime> PromenjeniDani(SqlConnection c, SqlTransaction tx, int deSifra, DateTime mesec, DateTime posle, bool imaFormu)
        {
            DateTime od = mesec, @do = mesec.AddMonths(1);
            DataTable ist = Db.Table(c, tx,
                "SELECT ID, Datum, Tip, [Od], [Do], Odsustvo, Status, Razlog, " + (imaFormu ? "Forma" : "CAST(NULL AS nvarchar(30)) AS Forma") + " " +
                "FROM planiranje.OP_TurnusPlanDanIstorija WHERE DeSifra = @d AND Datum >= @od AND Datum < @do AND Promenjeno > @p ORDER BY Datum, ID",
                "@d", deSifra, "@od", od, "@do", @do, "@p", posle);
            if (ist.Rows.Count == 0) return new List<DateTime>();
            Dictionary<DateTime, SadrzajDana> sada = Db.Table(c, tx,
                    "SELECT Datum, Tip, [Od], [Do], Odsustvo, Status FROM planiranje.OP_TurnusPlanDan WHERE DeSifra = @d AND Datum >= @od AND Datum < @do",
                    "@d", deSifra, "@od", od, "@do", @do).Rows.Cast<DataRow>()
                .ToDictionary(r => Convert.ToDateTime(r["Datum"]).Date, SadrzajDana.Iz);
            var l = new List<DateTime>();
            foreach (var dan in ist.Rows.Cast<DataRow>().GroupBy(r => Convert.ToDateTime(r["Datum"]).Date))
            {
                List<DataRow> snimci = dan.ToList();
                SadrzajDana trenutno;
                sada.TryGetValue(dan.Key, out trenutno);
                SadrzajDana zna = SadrzajDana.Iz(snimci[0]);
                for (int i = 0; i < snimci.Count; i++)
                    if (IzZahteva(snimci[i]))
                        zna = i + 1 < snimci.Count ? SadrzajDana.Iz(snimci[i + 1]) : trenutno;
                if (zna == null ? trenutno != null : !zna.Isto(trenutno)) l.Add(dan.Key);
            }
            return l;
        }

        private static bool IzZahteva(DataRow r)
        {
            if (Convert.ToString(r["Forma"]).Trim() == FormaZahteva) return true;
            string razlog = r.IsNull("Razlog") ? "" : Convert.ToString(r["Razlog"]);
            return razlog.StartsWith("Zahtev zaposlenog #", StringComparison.Ordinal) || razlog.StartsWith("Naknadno odbijen zahtev zaposlenog #", StringComparison.Ordinal);
        }

        private static bool ImaFormuIstorije(SqlConnection c, SqlTransaction tx)
        {
            return !Db.Table(c, tx, "SELECT COL_LENGTH('planiranje.OP_TurnusPlanDanIstorija', 'Forma') AS f").Rows[0].IsNull("f");
        }

        private static string Lista(IEnumerable<int> l)
        {
            return string.Join(",", l.Distinct().Select(x => x.ToString(CultureInfo.InvariantCulture)).ToArray());
        }

        // Pregled pre objave (i oznaka stanja meseca na formi Turnusi) za radnike grupe.
        internal static PregledObjave Pregled(IList<RadnikTurnusa> radnici, DateTime mesec)
        {
            using (var c = Db.Open()) return Pregled(c, null, radnici, mesec);
        }

        internal static PregledObjave Pregled(SqlConnection c, SqlTransaction tx, IList<RadnikTurnusa> radnici, DateTime mesec)
        {
            mesec = new DateTime(mesec.Year, mesec.Month, 1);
            var p = new PregledObjave { Mesec = mesec };
            if (radnici == null || radnici.Count == 0) return p;
            Dictionary<int, int> dana = Db.Table(c, tx,
                    "SELECT DeSifra, COUNT(*) AS n FROM planiranje.OP_TurnusPlanDan WHERE DeSifra IN (" + Lista(radnici.Select(r => r.DeSifra)) + ") " +
                    "AND Datum >= @od AND Datum < @do GROUP BY DeSifra", "@od", mesec, "@do", mesec.AddMonths(1)).Rows.Cast<DataRow>()
                .ToDictionary(r => Convert.ToInt32(r["DeSifra"]), r => Convert.ToInt32(r["n"]));
            Dictionary<int, DateTime> objave = Db.Table(c, tx,
                    "SELECT DeSifra, PoslednjaObjava FROM planiranje.Mobile_TurnusObjava WHERE Godina = @g AND Mesec = @m AND DeSifra IN (" +
                    Lista(radnici.Select(r => r.DeSifra)) + ")", "@g", (short)mesec.Year, "@m", (byte)mesec.Month).Rows.Cast<DataRow>()
                .ToDictionary(r => Convert.ToInt32(r["DeSifra"]), r => Convert.ToDateTime(r["PoslednjaObjava"]));
            bool imaFormu = ImaFormuIstorije(c, tx);
            foreach (RadnikTurnusa r in radnici.GroupBy(x => x.DeSifra).Select(g => g.First()).OrderBy(x => x.Naziv, StringComparer.CurrentCulture))
            {
                int n;
                dana.TryGetValue(r.DeSifra, out n);
                DateTime posl;
                var z = new ObjavaZaposlenog { DeSifra = r.DeSifra, Naziv = r.Naziv, DanaPlana = n, Dozvoljen = Dozvoljen(r.DeSifra) };
                if (objave.TryGetValue(r.DeSifra, out posl))
                {
                    z.PoslednjaObjava = posl;
                    z.Promenjeni = PromenjeniDani(c, tx, r.DeSifra, mesec, posl, imaFormu);
                }
                p.Zaposleni.Add(z);
            }
            return p;
        }

        // Objava meseca izabranim zaposlenima: za svakog upis ili dopuna Mobile_TurnusObjava i obaveštenje (Turnus / TurnusPromena),
        // sve u jednoj transakciji (ugovor 10.2). Promene se ponovo računaju u transakciji (pregled je mogao da zastari).
        internal static RezultatObjave Objavi(DateTime mesec, IList<RadnikTurnusa> izabrani)
        {
            if (!Ukljuceno) throw new InvalidOperationException("Objava zaposlenima radi samo kad je KpServer:Enabled = true.");
            mesec = new DateTime(mesec.Year, mesec.Month, 1);
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    int? ja = MojDeSifra(c, tx);
                    if (!ja.HasValue) throw new InvalidOperationException("Korisnik " + PlaniranjeDb.Korisnik + " nije povezan sa zaposlenim (Korisnici.DeSifra) – zahtevi za izmenu smene ne bi imali primaoca.");
                    Db.Lock(c, tx, "Mobile_TurnusObjava_" + mesec.ToString("yyyyMM", CultureInfo.InvariantCulture));
                    PregledObjave p = Pregled(c, tx, izabrani, mesec);
                    var rez = new RezultatObjave();
                    string putanja = PutanjaMeseca(mesec);
                    foreach (ObjavaZaposlenog z in p.Zaposleni)
                    {
                        ProveriDozvoljen(z.DeSifra);
                        if (z.DanaPlana == 0) continue;
                        DataTable t = Db.Table(c, tx,
                            "SELECT ID, PoslednjaObjava FROM planiranje.Mobile_TurnusObjava WITH (UPDLOCK, HOLDLOCK) WHERE DeSifra = @d AND Godina = @g AND Mesec = @m",
                            "@d", z.DeSifra, "@g", (short)mesec.Year, "@m", (byte)mesec.Month);
                        int objavaId;
                        string vrsta = null, poruka = null;
                        if (t.Rows.Count == 0)
                        {
                            using (var cmd = Db.Command(c, tx,
                                "INSERT planiranje.Mobile_TurnusObjava (DeSifra, Godina, Mesec, ObjavioKorisnik, ObjavioDeSifra) VALUES (@d, @g, @m, @k, @ja); " +
                                "SELECT CAST(SCOPE_IDENTITY() AS int);",
                                "@d", z.DeSifra, "@g", (short)mesec.Year, "@m", (byte)mesec.Month, "@k", PlaniranjeDb.Korisnik, "@ja", ja.Value))
                                objavaId = Convert.ToInt32(cmd.ExecuteScalar());
                            vrsta = "Turnus";
                            poruka = "Turnus za " + NazivMeseca(mesec) + ". je objavljen.";
                            rez.Prvih++;
                        }
                        else
                        {
                            objavaId = Convert.ToInt32(t.Rows[0]["ID"]);
                            using (var cmd = Db.Command(c, tx,
                                "UPDATE planiranje.Mobile_TurnusObjava SET PoslednjaObjava = SYSDATETIME(), BrojObjava = BrojObjava + 1, ObjavioKorisnik = @k, ObjavioDeSifra = @ja WHERE ID = @id",
                                "@k", PlaniranjeDb.Korisnik, "@ja", ja.Value, "@id", objavaId))
                                cmd.ExecuteNonQuery();
                            if (z.Promenjeni.Count > 0)
                            {
                                vrsta = "TurnusPromena";
                                poruka = "Promenjeni dani: " + ListaDana(z.Promenjeni, 40) + ".";
                                rez.Ponovnih++;
                            }
                            else rez.BezPromena++;
                        }
                        string upis = z.Naziv + " (" + z.DeSifra + "): Mobile_TurnusObjava ID " + objavaId + (t.Rows.Count == 0 ? " (nov)" : " (dopunjen)");
                        if (vrsta != null)
                            upis += ", Notifikacije ID " + Obavesti(c, tx, ja.Value, z.DeSifra, vrsta, poruka, putanja) + " " + vrsta;
                        rez.Upisi.Add(upis);
                    }
                    tx.Commit();
                    OperationalDiagnostics.Write("Mobilni turnus, objava " + mesec.ToString("yyyy-MM") + " (" + PlaniranjeDb.Korisnik + "): " + string.Join("; ", rez.Upisi.ToArray()));
                    return rez;
                }
                catch { tx.Rollback(); throw; }
            }
        }
    }
}
