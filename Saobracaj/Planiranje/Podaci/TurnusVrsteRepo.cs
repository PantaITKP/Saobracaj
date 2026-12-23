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
    // Vrsta turnusa (017, OP_081): Redovni (plan smena), Na poziv (bez plana – potvrđeni radni dani), Dežurstvo 24h (period dežurstva u planu,
    // pravilo odmora). Turnus bez reda u OP_TurnusVrsta je Redovni.
    internal sealed class VrstaTurnusa
    {
        internal const string Redovni = "Redovni", NaPoziv = "NaPoziv", Dezurstvo = "Dezurstvo24h";
        internal int TurnusID;
        internal string Vrsta = Redovni;
        internal int? TrajanjeDana;
        internal decimal? SatiRadaU24h;
        internal decimal? MinOdmorPosleH;
        internal int? DezurstvoPraviloID;

        internal bool JeNaPoziv { get { return Vrsta == NaPoziv; } }
        internal bool JeDezurstvo { get { return Vrsta == Dezurstvo; } }
        // Radni dan se potvrđuje ručno (Osoblje „Potvrđena“, Turnusi meni dana).
        internal bool PotvrdaDana { get { return JeNaPoziv || JeDezurstvo; } }

        internal static string Naziv(string vrsta)
        {
            switch (vrsta)
            {
                case NaPoziv: return "Na poziv";
                case Dezurstvo: return "Dežurstvo 24h";
                default: return "Redovni";
            }
        }
    }

    // Potvrđen radni dan (OP_TurnusPotvrdjenDan, aktivan red).
    internal sealed class PotvrdjenDan
    {
        internal int ID;
        internal int DeSifra;
        internal DateTime Datum;
        internal int? TurnusID;
        internal DateTime? Od, Do;
        internal string Izvor;
        internal string Potvrdio;
        internal DateTime Kada;
        internal string Napomena;
    }

    // Par zaposlenih (OP_TurnusPar): PAR – isti turnus i isti dani; NASLEDNIK – B preuzima posle A (dežurstvo: PeriodDana ukrug).
    internal sealed class ParTurnusa
    {
        internal const string Par = "PAR", Naslednik = "NASLEDNIK";
        internal int ID;
        internal int DeSifraA, DeSifraB;
        internal string NazivA, NazivB;
        internal string Vrsta;
        internal int TurnusID;
        internal string Turnus;
        internal DateTime Od;
        internal DateTime? Do;
        internal int? PeriodDana;
        internal string Napomena;
        internal bool Aktivan = true;
        internal string Kreirao;
        internal DateTime Kreirano;

        internal bool VaziNa(DateTime dan) { return Aktivan && dan.Date >= Od && (!Do.HasValue || dan.Date <= Do.Value); }
        internal int Partner(int deSifra) { return deSifra == DeSifraA ? DeSifraB : DeSifraA; }
        internal bool Sadrzi(int deSifra) { return deSifra == DeSifraA || deSifra == DeSifraB; }
    }

    internal static class TurnusVrsteRepo
    {
        internal const string PorukaSema = "Vrste turnusa, potvrđeni dani i parovi traže skriptu OP_081_Turnus_vrste_i_parovi.sql.";
        internal const string NazivPravilaDezurstva = "Dežurstvo 24h";
        internal const string IzvorSaobracaj = "Saobracaj";
        private static volatile bool imaVrste;

        internal static bool ImaVrste(SqlConnection c, SqlTransaction tx)
        {
            if (imaVrste) return true;
            DataRow r = Db.Table(c, tx,
                "SELECT OBJECT_ID(N'planiranje.OP_TurnusVrsta', N'U') AS v, OBJECT_ID(N'planiranje.OP_TurnusPotvrdjenDan', N'U') AS p, " +
                "OBJECT_ID(N'planiranje.OP_TurnusPar', N'U') AS r, OBJECT_ID(N'planiranje.OP_vTurnusZaposlenogDan', N'V') AS z").Rows[0];
            imaVrste = !r.IsNull("v") && !r.IsNull("p") && !r.IsNull("r") && !r.IsNull("z");
            return imaVrste;
        }

        internal static bool ImaVrste()
        {
            using (var c = Db.Open()) return ImaVrste(c, null);
        }

        private static void Izvrsi(SqlConnection c, SqlTransaction tx, string sql, params object[] args)
        {
            using (var cmd = Db.Command(c, tx, sql, args)) cmd.ExecuteNonQuery();
        }

        private static string Dat(DateTime d) { return d.ToString("dd.MM.yyyy.", CultureInfo.GetCultureInfo("sr-Latn-RS")); }

        // ---------- Vrsta turnusa ----------

        internal static Dictionary<int, VrstaTurnusa> Vrste(SqlConnection c, SqlTransaction tx)
        {
            var d = new Dictionary<int, VrstaTurnusa>();
            if (!ImaVrste(c, tx)) return d;
            foreach (DataRow r in Db.Table(c, tx, "SELECT TurnusID, Vrsta, TrajanjeDana, SatiRadaU24h, MinOdmorPosleH, DezurstvoPraviloID FROM planiranje.OP_TurnusVrsta").Rows)
                d[Convert.ToInt32(r["TurnusID"])] = new VrstaTurnusa
                {
                    TurnusID = Convert.ToInt32(r["TurnusID"]), Vrsta = Convert.ToString(r["Vrsta"]).Trim(),
                    TrajanjeDana = r.IsNull("TrajanjeDana") ? (int?)null : Convert.ToInt32(r["TrajanjeDana"]),
                    SatiRadaU24h = r.IsNull("SatiRadaU24h") ? (decimal?)null : Convert.ToDecimal(r["SatiRadaU24h"]),
                    MinOdmorPosleH = r.IsNull("MinOdmorPosleH") ? (decimal?)null : Convert.ToDecimal(r["MinOdmorPosleH"]),
                    DezurstvoPraviloID = r.IsNull("DezurstvoPraviloID") ? (int?)null : Convert.ToInt32(r["DezurstvoPraviloID"])
                };
            return d;
        }

        internal static Dictionary<int, VrstaTurnusa> Vrste()
        {
            using (var c = Db.Open()) return Vrste(c, null);
        }

        internal static VrstaTurnusa Vrsta(Dictionary<int, VrstaTurnusa> vrste, int? turnusId)
        {
            VrstaTurnusa v;
            if (turnusId.HasValue && vrste != null && vrste.TryGetValue(turnusId.Value, out v)) return v;
            return new VrstaTurnusa { TurnusID = turnusId ?? 0 };
        }

        // Pravilo dana „Dežurstvo 24h“ (OP_081 ga pravi).
        internal static int DezurstvoPraviloID(SqlConnection c, SqlTransaction tx)
        {
            DataTable t = Db.Table(c, tx, "SELECT TOP 1 ID FROM planiranje.OP_TurnusPraviloDan WHERE Naziv = @n AND Aktivan = 1 ORDER BY ID", "@n", NazivPravilaDezurstva);
            if (t.Rows.Count == 0) throw new InvalidOperationException("Nema pravila dana „" + NazivPravilaDezurstva + "“ – " + PorukaSema);
            return Convert.ToInt32(t.Rows[0]["ID"]);
        }

        internal static int DezurstvoPraviloID()
        {
            using (var c = Db.Open()) return DezurstvoPraviloID(c, null);
        }

        // Stavke turnusa dežurstva: N dana „Dežurstvo 24h“ + N dana „Slobodan dan“ (ciklus 2N; sa naslednikom smena svakih N dana).
        internal static List<int> StavkeDezurstva(int trajanjeDana, int dezurstvoPraviloId, int slobodanPraviloId)
        {
            var l = new List<int>();
            for (int i = 0; i < trajanjeDana; i++) l.Add(dezurstvoPraviloId);
            for (int i = 0; i < trajanjeDana; i++) l.Add(slobodanPraviloId);
            return l;
        }

        // Upis vrste u transakciji čuvanja turnusa (istorija posle svake promene). Redovni bez parametara = red se ipak upisuje (istorija).
        internal static void SacuvajVrstu(SqlConnection c, SqlTransaction tx, int turnusId, string vrsta, int? trajanjeDana, decimal? satiRada, decimal? minOdmor)
        {
            if (!ImaVrste(c, tx))
            {
                if (vrsta == VrstaTurnusa.Redovni) return;
                throw new InvalidOperationException(PorukaSema);
            }
            if (vrsta != VrstaTurnusa.Redovni && vrsta != VrstaTurnusa.NaPoziv && vrsta != VrstaTurnusa.Dezurstvo) throw new ArgumentException("Nepoznata vrsta turnusa: " + vrsta);
            int? pravilo = null;
            if (vrsta == VrstaTurnusa.Dezurstvo)
            {
                if (!trajanjeDana.HasValue || trajanjeDana < 1 || trajanjeDana > 31) throw new InvalidOperationException("Dežurstvo: trajanje 1–31 dan.");
                if (!satiRada.HasValue) satiRada = PraviloOdmora.PodrazumevanoSatiRada;
                if (!minOdmor.HasValue) minOdmor = PraviloOdmora.PodrazumevanoMinOdmor;
                pravilo = DezurstvoPraviloID(c, tx);
            }
            else trajanjeDana = null;
            if (satiRada.HasValue != minOdmor.HasValue) throw new InvalidOperationException("Pravilo odmora: unesite i sate rada u 24 h i najmanji odmor (ili nijedno).");
            DataTable staro = Db.Table(c, tx, "SELECT Vrsta, TrajanjeDana, SatiRadaU24h, MinOdmorPosleH, DezurstvoPraviloID FROM planiranje.OP_TurnusVrsta WHERE TurnusID = @t", "@t", turnusId);
            object[] a = { "@t", turnusId, "@v", vrsta, "@n", (object)trajanjeDana, "@s", (object)satiRada, "@o", (object)minOdmor, "@p", (object)pravilo, "@k", PlaniranjeDb.Korisnik };
            string radnja;
            if (staro.Rows.Count == 0)
            {
                if (vrsta == VrstaTurnusa.Redovni && !satiRada.HasValue) return;   // ništa se ne menja (turnus bez reda = Redovni)
                Izvrsi(c, tx, "INSERT planiranje.OP_TurnusVrsta (TurnusID, Vrsta, TrajanjeDana, SatiRadaU24h, MinOdmorPosleH, DezurstvoPraviloID, Izmenio, DatumIzmene) " +
                              "VALUES (@t, @v, @n, @s, @o, @p, @k, GETDATE())", a);
                radnja = "UNOS";
            }
            else
            {
                DataRow r = staro.Rows[0];
                bool isto = Convert.ToString(r["Vrsta"]).Trim() == vrsta && Equals(r.IsNull("TrajanjeDana") ? null : (object)Convert.ToInt32(r["TrajanjeDana"]), (object)trajanjeDana)
                    && Equals(r.IsNull("SatiRadaU24h") ? null : (object)Convert.ToDecimal(r["SatiRadaU24h"]), (object)satiRada)
                    && Equals(r.IsNull("MinOdmorPosleH") ? null : (object)Convert.ToDecimal(r["MinOdmorPosleH"]), (object)minOdmor);
                if (isto) return;
                Izvrsi(c, tx, "UPDATE planiranje.OP_TurnusVrsta SET Vrsta = @v, TrajanjeDana = @n, SatiRadaU24h = @s, MinOdmorPosleH = @o, DezurstvoPraviloID = @p, " +
                              "Izmenio = @k, DatumIzmene = GETDATE() WHERE TurnusID = @t", a);
                radnja = "IZMENA";
            }
            Izvrsi(c, tx, "INSERT planiranje.OP_TurnusVrstaIstorija (TurnusID, Vrsta, TrajanjeDana, SatiRadaU24h, MinOdmorPosleH, DezurstvoPraviloID, Radnja, Promenio) " +
                          "SELECT TurnusID, Vrsta, TrajanjeDana, SatiRadaU24h, MinOdmorPosleH, DezurstvoPraviloID, @r, @k FROM planiranje.OP_TurnusVrsta WHERE TurnusID = @t",
                "@r", radnja, "@k", PlaniranjeDb.Korisnik, "@t", turnusId);
        }

        // ---------- Potvrđeni radni dani ----------

        // Vrsta i turnus radnika na dan (pogled OP_vTurnusZaposlenogDan: red plana, izmena turnusa od datuma, turnus radnika).
        internal static VrstaTurnusa VrstaRadnika(SqlConnection c, SqlTransaction tx, int deSifra, DateTime dan)
        {
            if (!ImaVrste(c, tx)) return new VrstaTurnusa();
            DataTable t = Db.Table(c, tx, "SELECT TurnusID, VrstaTurnusa, TrajanjeDana, SatiRadaU24h, MinOdmorPosleH FROM planiranje.OP_vTurnusZaposlenogDan WHERE DeSifra = @d AND Datum = @dat",
                                   "@d", deSifra, "@dat", dan.Date);
            if (t.Rows.Count == 0 || t.Rows[0].IsNull("TurnusID")) return new VrstaTurnusa();
            DataRow r = t.Rows[0];
            return new VrstaTurnusa
            {
                TurnusID = Convert.ToInt32(r["TurnusID"]), Vrsta = Convert.ToString(r["VrstaTurnusa"]).Trim(),
                TrajanjeDana = r.IsNull("TrajanjeDana") ? (int?)null : Convert.ToInt32(r["TrajanjeDana"]),
                SatiRadaU24h = r.IsNull("SatiRadaU24h") ? (decimal?)null : Convert.ToDecimal(r["SatiRadaU24h"]),
                MinOdmorPosleH = r.IsNull("MinOdmorPosleH") ? (decimal?)null : Convert.ToDecimal(r["MinOdmorPosleH"])
            };
        }

        internal static PotvrdjenDan Potvrda(SqlConnection c, SqlTransaction tx, int deSifra, DateTime dan)
        {
            return PotvrdjeniDani(c, tx, new[] { deSifra }, dan.Date, dan.Date.AddDays(1)).FirstOrDefault();
        }

        // Aktivne potvrde radnika u [od, doIskljucivo).
        internal static List<PotvrdjenDan> PotvrdjeniDani(SqlConnection c, SqlTransaction tx, IList<int> radnici, DateTime od, DateTime doIskljucivo)
        {
            var l = new List<PotvrdjenDan>();
            if (radnici == null || radnici.Count == 0 || !ImaVrste(c, tx)) return l;
            foreach (var deo in radnici.Distinct().Select((x, i) => new { x, i }).GroupBy(z => z.i / 200))
                foreach (DataRow r in Db.Table(c, tx,
                    "SELECT ID, DeSifra, Datum, TurnusID, [Od], [Do], Izvor, Potvrdio, Kada, Napomena FROM planiranje.OP_TurnusPotvrdjenDan " +
                    "WHERE Ponisteno IS NULL AND Datum >= @od AND Datum < @do AND DeSifra IN (" +
                    string.Join(",", deo.Select(z => z.x.ToString(CultureInfo.InvariantCulture)).ToArray()) + ")", "@od", od.Date, "@do", doIskljucivo.Date).Rows)
                    l.Add(new PotvrdjenDan
                    {
                        ID = Convert.ToInt32(r["ID"]), DeSifra = Convert.ToInt32(r["DeSifra"]), Datum = Convert.ToDateTime(r["Datum"]).Date,
                        TurnusID = r.IsNull("TurnusID") ? (int?)null : Convert.ToInt32(r["TurnusID"]),
                        Od = r.IsNull("Od") ? (DateTime?)null : Convert.ToDateTime(r["Od"]), Do = r.IsNull("Do") ? (DateTime?)null : Convert.ToDateTime(r["Do"]),
                        Izvor = Convert.ToString(r["Izvor"]), Potvrdio = Convert.ToString(r["Potvrdio"]), Kada = Convert.ToDateTime(r["Kada"]),
                        Napomena = r.IsNull("Napomena") ? null : Convert.ToString(r["Napomena"])
                    });
            return l;
        }

        // Potvrda radnog dana (Na poziv / Dežurstvo 24h): dan ≤ danas, jedan aktivan zapis po radniku i danu; Od / Do mogu biti prazni.
        internal static PotvrdjenDan PotvrdiRadniDan(int deSifra, DateTime dan, DateTime? od, DateTime? @do, string napomena, string forma, DateTime sada)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    PotvrdjenDan p = PotvrdiRadniDan(c, tx, deSifra, dan, od, @do, napomena, forma, sada);
                    tx.Commit();
                    return p;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        internal static PotvrdjenDan PotvrdiRadniDan(SqlConnection c, SqlTransaction tx, int deSifra, DateTime dan, DateTime? od, DateTime? @do, string napomena, string forma, DateTime sada)
        {
            if (!ImaVrste(c, tx)) throw new InvalidOperationException(PorukaSema);
            dan = dan.Date;
            Db.Lock(c, tx, "OP_Osoba_" + deSifra);
            if (dan > sada.Date) throw new InvalidOperationException("Radni dan se potvrđuje kada je odrađen (danas ili ranije), ne unapred (" + Dat(dan) + ").");
            VrstaTurnusa v = VrstaRadnika(c, tx, deSifra, dan);
            if (!v.PotvrdaDana)
                throw new InvalidOperationException("Radni dan se potvrđuje samo za turnus „Na poziv“ ili „Dežurstvo 24h“ (radnik " + deSifra + " je " + Dat(dan) + " na turnusu vrste „" +
                                                    VrstaTurnusa.Naziv(v.Vrsta) + "“; redovna smena se potvrđuje kolonom „Potvrđena“ na danas).");
            if (Potvrda(c, tx, deSifra, dan) != null) throw new InvalidOperationException("Radni dan " + Dat(dan) + " je već potvrđen.");
            if (od.HasValue && @do.HasValue && @do.Value <= od.Value) throw new InvalidOperationException("Kraj rada mora biti posle početka.");
            string nap = string.IsNullOrWhiteSpace(napomena) ? null : napomena.Trim();
            if (nap != null && nap.Length > 300) nap = nap.Substring(0, 300);
            if (forma != null && forma.Length > 30) forma = forma.Substring(0, 30);
            int? ja = MobilniTurnus.MojDeSifra(c, tx);
            int id;
            using (var cmd = Db.Command(c, tx,
                "INSERT planiranje.OP_TurnusPotvrdjenDan (DeSifra, Datum, TurnusID, [Od], [Do], Izvor, Forma, Potvrdio, PotvrdioDeSifra, Napomena) " +
                "VALUES (@d, @dat, @t, @od, @do, @i, @f, @k, @ja, @n); SELECT CAST(SCOPE_IDENTITY() AS int);",
                "@d", deSifra, "@dat", dan, "@t", v.TurnusID > 0 ? (object)v.TurnusID : null, "@od", (object)od, "@do", (object)@do, "@i", IzvorSaobracaj,
                "@f", (object)forma, "@k", PlaniranjeDb.Korisnik, "@ja", (object)ja, "@n", (object)nap))
                id = Convert.ToInt32(cmd.ExecuteScalar());
            IstorijaPotvrde(c, tx, id, "POTVRDA", null, ja);
            return Potvrda(c, tx, deSifra, dan);
        }

        // Poništenje potvrde (red ostaje, uz razlog).
        internal static void PonistiRadniDan(int deSifra, DateTime dan, string razlog, DateTime sada)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    PonistiRadniDan(c, tx, deSifra, dan, razlog, sada);
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        internal static void PonistiRadniDan(SqlConnection c, SqlTransaction tx, int deSifra, DateTime dan, string razlog, DateTime sada)
        {
            if (!ImaVrste(c, tx)) throw new InvalidOperationException(PorukaSema);
            Db.Lock(c, tx, "OP_Osoba_" + deSifra);
            string r = string.IsNullOrWhiteSpace(razlog) ? null : razlog.Trim();
            if (r == null || r.Length < PotvrdaSmene.NajmanjeZnakovaRazloga)
                throw new InvalidOperationException("Poništenje potvrde radnog dana traži razlog (najmanje " + PotvrdaSmene.NajmanjeZnakovaRazloga + " znaka).");
            if (r.Length > 300) r = r.Substring(0, 300);
            PotvrdjenDan p = Potvrda(c, tx, deSifra, dan);
            if (p == null) throw new InvalidOperationException("Radni dan " + Dat(dan) + " nije potvrđen.");
            int? ja = MobilniTurnus.MojDeSifra(c, tx);
            Izvrsi(c, tx, "UPDATE planiranje.OP_TurnusPotvrdjenDan SET Ponisteno = GETDATE(), Ponistio = @k, PonistioDeSifra = @ja, RazlogPonistenja = @r WHERE ID = @id AND Ponisteno IS NULL",
                "@k", PlaniranjeDb.Korisnik, "@ja", (object)ja, "@r", r, "@id", p.ID);
            IstorijaPotvrde(c, tx, p.ID, "PONISTENJE", r, ja);
        }

        private static void IstorijaPotvrde(SqlConnection c, SqlTransaction tx, int id, string radnja, string razlog, int? ja)
        {
            Izvrsi(c, tx,
                "INSERT planiranje.OP_TurnusPotvrdjenDanIstorija (PotvrdjenDanID, DeSifra, Datum, TurnusID, [Od], [Do], Izvor, Forma, Radnja, Razlog, Promenio, PromenioDeSifra) " +
                "SELECT ID, DeSifra, Datum, TurnusID, [Od], [Do], Izvor, Forma, @r, @raz, @k, @ja FROM planiranje.OP_TurnusPotvrdjenDan WHERE ID = @id",
                "@r", radnja, "@raz", (object)razlog, "@k", PlaniranjeDb.Korisnik, "@ja", (object)ja, "@id", id);
        }

        internal static DataTable IstorijaPotvrda(int deSifra)
        {
            using (var c = Db.Open())
                return !ImaVrste(c, null) ? new DataTable()
                    : Db.Table(c, null, "SELECT Promenjeno, Promenio, Radnja, Datum, [Od], [Do], Izvor, Razlog FROM planiranje.OP_TurnusPotvrdjenDanIstorija WHERE DeSifra = @d ORDER BY Promenjeno DESC, ID DESC",
                               "@d", deSifra);
        }

        // ---------- Parovi ----------

        internal static List<ParTurnusa> Parovi(SqlConnection c, SqlTransaction tx, bool samoAktivni)
        {
            var l = new List<ParTurnusa>();
            if (!ImaVrste(c, tx)) return l;
            foreach (DataRow r in Db.Table(c, tx,
                "SELECT p.ID, p.DeSifraA, p.DeSifraB, RTRIM(a.DePriimek) + N' ' + RTRIM(a.DeIme) AS NazivA, RTRIM(b.DePriimek) + N' ' + RTRIM(b.DeIme) AS NazivB, " +
                "p.Vrsta, p.TurnusID, t.Naziv AS Turnus, p.[Od], p.[Do], p.PeriodDana, p.Napomena, p.Aktivan, p.Kreirao, p.Kreirano " +
                "FROM planiranje.OP_TurnusPar p JOIN planiranje.OP_Turnus t ON t.ID = p.TurnusID " +
                "LEFT JOIN dbo.Delavci a ON a.DeSifra = p.DeSifraA LEFT JOIN dbo.Delavci b ON b.DeSifra = p.DeSifraB " +
                (samoAktivni ? "WHERE p.Aktivan = 1 " : "") + "ORDER BY p.Aktivan DESC, p.[Od] DESC, p.ID DESC").Rows)
                l.Add(Par(r));
            return l;
        }

        internal static List<ParTurnusa> Parovi(bool samoAktivni)
        {
            using (var c = Db.Open()) return Parovi(c, null, samoAktivni);
        }

        private static ParTurnusa Par(DataRow r)
        {
            return new ParTurnusa
            {
                ID = Convert.ToInt32(r["ID"]), DeSifraA = Convert.ToInt32(r["DeSifraA"]), DeSifraB = Convert.ToInt32(r["DeSifraB"]),
                NazivA = r.IsNull("NazivA") ? Convert.ToString(r["DeSifraA"]) : Convert.ToString(r["NazivA"]),
                NazivB = r.IsNull("NazivB") ? Convert.ToString(r["DeSifraB"]) : Convert.ToString(r["NazivB"]),
                Vrsta = Convert.ToString(r["Vrsta"]).Trim(), TurnusID = Convert.ToInt32(r["TurnusID"]), Turnus = Convert.ToString(r["Turnus"]),
                Od = Convert.ToDateTime(r["Od"]).Date, Do = r.IsNull("Do") ? (DateTime?)null : Convert.ToDateTime(r["Do"]).Date,
                PeriodDana = r.IsNull("PeriodDana") ? (int?)null : Convert.ToInt32(r["PeriodDana"]),
                Napomena = r.IsNull("Napomena") ? null : Convert.ToString(r["Napomena"]), Aktivan = Convert.ToBoolean(r["Aktivan"]),
                Kreirao = Convert.ToString(r["Kreirao"]), Kreirano = Convert.ToDateTime(r["Kreirano"])
            };
        }

        // 020 (C2): sve aktivne veze radnika koje važe na dan (zaposleni može imati više veza – PAR i NASLEDNIK, sa različitim osobama).
        internal static List<ParTurnusa> VezeRadnika(SqlConnection c, SqlTransaction tx, int deSifra, DateTime dan)
        {
            return Parovi(c, tx, true).Where(p => p.Sadrzi(deSifra) && p.VaziNa(dan)).ToList();
        }

        // Važenja dve veze se preklapaju.
        internal static bool Preklapa(ParTurnusa a, ParTurnusa b)
        {
            DateTime ka = a.Do ?? DateTime.MaxValue.Date, kb = b.Do ?? DateTime.MaxValue.Date;
            return a.Od.Date <= kb && b.Od.Date <= ka;
        }

        // 020 (C2): provera nove veze prema postojećim aktivnim vezama (null = u redu, inače razlog odbijanja). U bazi nema jedinstvenog indeksa –
        // pravilo je ovde (jedno mesto za formu, probu i testove):
        //  - zaposleni vezan sam sa sobom;
        //  - dupla veza: isti par (u bilo kom smeru), ista vrsta, preklopljeno važenje;
        //  - kontradikcija: isti par, druga vrsta (PAR i NASLEDNIK sa istom osobom), preklopljeno važenje;
        //  - kontradikcija: B već zavisi od nekog drugog (B u drugoj vezi u istom periodu) – dva izvora dana;
        //  - krug: od B se vezama (A → B) u istom periodu stiže do A.
        internal static string ProveriVezu(IList<ParTurnusa> postojece, ParTurnusa nova)
        {
            if (nova.DeSifraA == nova.DeSifraB) return "Zaposleni ne može biti vezan sam sa sobom.";
            List<ParTurnusa> l = postojece.Where(x => x.Aktivan && x.ID != nova.ID && Preklapa(x, nova)).ToList();
            foreach (ParTurnusa x in l)
            {
                bool isti = (x.DeSifraA == nova.DeSifraA && x.DeSifraB == nova.DeSifraB) || (x.DeSifraA == nova.DeSifraB && x.DeSifraB == nova.DeSifraA);
                if (isti && x.Vrsta == nova.Vrsta)
                    return "Dupla veza: " + x.NazivA + " – " + x.NazivB + " već su " + x.Vrsta + " (#" + x.ID + ", od " + Dat(x.Od) + ") u istom periodu.";
                if (isti)
                    return "Kontradikcija: " + x.NazivA + " – " + x.NazivB + " već su " + x.Vrsta + " (#" + x.ID + ") – ista dva zaposlena ne mogu biti i PAR i NASLEDNIK u istom periodu.";
            }
            ParTurnusa b = l.FirstOrDefault(x => x.DeSifraB == nova.DeSifraB);
            if (b != null)
                return "Kontradikcija: " + b.NazivB + " već zavisi od " + b.NazivA + " (" + b.Vrsta + " #" + b.ID + ") u istom periodu – zaposleni prati najviše jednu osobu " +
                       "(dva izvora dana). Prvo zatvorite tu vezu ili obrnite smer.";
            // Krug: putevi A → B postojećih veza od nova.B do nova.A.
            var posecen = new HashSet<int>();
            var red = new Queue<int>();
            red.Enqueue(nova.DeSifraB);
            while (red.Count > 0)
            {
                int x = red.Dequeue();
                if (x == nova.DeSifraA) return "Krug: veza bi zatvorila krug (" + Lanac(l, nova) + ") – vođa ne može da prati svog pratioca.";
                if (!posecen.Add(x)) continue;
                foreach (ParTurnusa y in l.Where(z => z.DeSifraA == x)) red.Enqueue(y.DeSifraB);
            }
            return null;
        }

        private static string Lanac(IList<ParTurnusa> l, ParTurnusa nova)
        {
            var imena = new List<string> { nova.NazivA ?? nova.DeSifraA.ToString(), nova.NazivB ?? nova.DeSifraB.ToString() };
            int x = nova.DeSifraB;
            for (int i = 0; i < 20 && x != nova.DeSifraA; i++)
            {
                ParTurnusa y = l.FirstOrDefault(z => z.DeSifraA == x);
                if (y == null) break;
                imena.Add(y.NazivB);
                x = y.DeSifraB;
            }
            return string.Join(" → ", imena.ToArray());
        }

        // 020 (C2): kontradikcije u postojećim aktivnim vezama na dan (npr. veze unete pre pravila ili skriptom) – generator ih ne rešava,
        // forma označava dane upozorenjem i ostavlja ih planeru. DeSifra → poruka.
        internal static Dictionary<int, string> KontradikcijeVeza(IList<ParTurnusa> veze, DateTime dan)
        {
            var d = new Dictionary<int, string>();
            List<ParTurnusa> l = veze.Where(x => x.VaziNa(dan)).ToList();
            foreach (var g in l.GroupBy(x => x.DeSifraB).Where(g => g.Count() > 1))
                d[g.Key] = "kontradikcija veza: prati " + string.Join(" i ", g.Select(x => x.NazivA + " (" + x.Vrsta + " #" + x.ID + ")").ToArray());
            foreach (var g in l.GroupBy(x => Math.Min(x.DeSifraA, x.DeSifraB) + "|" + Math.Max(x.DeSifraA, x.DeSifraB)).Where(g => g.Count() > 1))
                foreach (int s in new[] { g.First().DeSifraA, g.First().DeSifraB })
                    if (!d.ContainsKey(s)) d[s] = "kontradikcija veza: " + string.Join(", ", g.Select(x => x.Vrsta + " #" + x.ID).ToArray()) + " sa istom osobom";
            return d;
        }

        private static void IstorijaPara(SqlConnection c, SqlTransaction tx, int id, string radnja, string razlog)
        {
            Izvrsi(c, tx,
                "INSERT planiranje.OP_TurnusParIstorija (ParID, DeSifraA, DeSifraB, Vrsta, TurnusID, [Od], [Do], PeriodDana, Napomena, Aktivan, Radnja, Razlog, Promenio) " +
                "SELECT ID, DeSifraA, DeSifraB, Vrsta, TurnusID, [Od], [Do], PeriodDana, Napomena, Aktivan, @r, @raz, @k FROM planiranje.OP_TurnusPar WHERE ID = @id",
                "@r", radnja, "@raz", (object)razlog, "@k", PlaniranjeDb.Korisnik, "@id", id);
        }

        // Nov par: upis (sa istorijom) i primena na plan (TurnusPlanRepo.PrimeniPar) u istoj transakciji. Vraća ID para i opis primene.
        internal static int DodajPar(ParTurnusa p, DateTime sada, out string opis)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    int id = DodajPar(c, tx, p, sada, out opis);
                    tx.Commit();
                    return id;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        internal static int DodajPar(SqlConnection c, SqlTransaction tx, ParTurnusa p, DateTime sada, out string opis)
        {
            if (!ImaVrste(c, tx)) throw new InvalidOperationException(PorukaSema);
            if (p.DeSifraA == p.DeSifraB) throw new InvalidOperationException("Par čine dva različita zaposlena.");
            if (p.Vrsta != ParTurnusa.Par && p.Vrsta != ParTurnusa.Naslednik) throw new InvalidOperationException("Vrsta para: PAR ili NASLEDNIK.");
            p.Od = p.Od.Date;
            if (p.Do.HasValue && p.Do.Value.Date < p.Od) throw new InvalidOperationException("Važenje „do“ je pre „od“.");
            if (p.Od <= sada.Date) throw new InvalidOperationException("Par važi od sutra ili kasnije (prošli i današnji dani se ne menjaju).");
            foreach (int d in new[] { p.DeSifraA, p.DeSifraB }.OrderBy(x => x)) Db.Lock(c, tx, "OP_Osoba_" + d);
            foreach (int d in new[] { p.DeSifraA, p.DeSifraB })
                if (Db.Table(c, tx, "SELECT 1 AS x FROM planiranje.OP_OsobljePlan WHERE DeSifra = @d", "@d", d).Rows.Count == 0)
                    throw new InvalidOperationException("Zaposleni " + d + " nije u planiranju (Osoblje → Dodaj).");
            // 020 (C2): zaposleni sme imati više veza; odbijaju se dupla veza, kontradikcija i krug (ProveriVezu).
            List<ParTurnusa> postojece = Parovi(c, tx, true);
            if (p.NazivA == null || p.NazivB == null)
            {
                p.NazivA = p.NazivA ?? Ime(c, tx, p.DeSifraA);
                p.NazivB = p.NazivB ?? Ime(c, tx, p.DeSifraB);
            }
            string greska = ProveriVezu(postojece, p);
            if (greska != null) throw new InvalidOperationException(greska);
            Dictionary<int, VrstaTurnusa> vrste = Vrste(c, tx);
            VrstaTurnusa v = Vrsta(vrste, p.TurnusID);
            if (v.JeNaPoziv) throw new InvalidOperationException("Turnus „Na poziv“ nema plan smena – par nema šta da preslikava.");
            if (p.Vrsta == ParTurnusa.Naslednik && v.JeDezurstvo)
            {
                if (!p.PeriodDana.HasValue) p.PeriodDana = v.TrajanjeDana;
            }
            else if (p.Vrsta == ParTurnusa.Par) p.PeriodDana = null;
            string nap = string.IsNullOrWhiteSpace(p.Napomena) ? null : p.Napomena.Trim();
            if (nap != null && nap.Length > 300) nap = nap.Substring(0, 300);
            int id;
            using (var cmd = Db.Command(c, tx,
                "INSERT planiranje.OP_TurnusPar (DeSifraA, DeSifraB, Vrsta, TurnusID, [Od], [Do], PeriodDana, Napomena, Aktivan, Kreirao) " +
                "VALUES (@a, @b, @v, @t, @od, @do, @n, @nap, 1, @k); SELECT CAST(SCOPE_IDENTITY() AS int);",
                "@a", p.DeSifraA, "@b", p.DeSifraB, "@v", p.Vrsta, "@t", p.TurnusID, "@od", p.Od, "@do", p.Do.HasValue ? (object)p.Do.Value.Date : null,
                "@n", (object)p.PeriodDana, "@nap", (object)nap, "@k", PlaniranjeDb.Korisnik))
                id = Convert.ToInt32(cmd.ExecuteScalar());
            IstorijaPara(c, tx, id, "UNOS", null);
            p.ID = id;
            opis = TurnusPlanRepo.PrimeniPar(c, tx, p, v, sada);
            return id;
        }

        // Zatvaranje para: važi do datuma (najranije danas); plan ostaje kakav jeste (dalje ga planer menja pojedinačno).
        internal static void ZatvoriPar(int id, DateTime doDatuma, string razlog, DateTime sada)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    ZatvoriPar(c, tx, id, doDatuma, razlog, sada);
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // 020: ista radnja u spoljnoj transakciji (zatvaranje jedne veze i nova veza u istoj transakciji).
        internal static void ZatvoriPar(SqlConnection c, SqlTransaction tx, int id, DateTime doDatuma, string razlog, DateTime sada)
        {
            DataTable t = Db.Table(c, tx, "SELECT [Od], Aktivan FROM planiranje.OP_TurnusPar WHERE ID = @id", "@id", id);
            if (t.Rows.Count == 0) throw new InvalidOperationException("Par više ne postoji (osvežite listu).");
            if (!Convert.ToBoolean(t.Rows[0]["Aktivan"])) throw new InvalidOperationException("Par je već zatvoren.");
            DateTime od = Convert.ToDateTime(t.Rows[0]["Od"]).Date;
            doDatuma = doDatuma.Date < sada.Date ? sada.Date : doDatuma.Date;
            string r = string.IsNullOrWhiteSpace(razlog) ? null : razlog.Trim();
            if (r != null && r.Length > 300) r = r.Substring(0, 300);
            // Par koji još nije počeo se samo deaktivira.
            if (doDatuma < od)
                Izvrsi(c, tx, "UPDATE planiranje.OP_TurnusPar SET Aktivan = 0, Izmenio = @k, DatumIzmene = GETDATE() WHERE ID = @id", "@k", PlaniranjeDb.Korisnik, "@id", id);
            else
                Izvrsi(c, tx, "UPDATE planiranje.OP_TurnusPar SET [Do] = @do, Aktivan = CASE WHEN @do < CAST(GETDATE() AS date) THEN 0 ELSE 1 END, Izmenio = @k, DatumIzmene = GETDATE() WHERE ID = @id",
                    "@do", doDatuma, "@k", PlaniranjeDb.Korisnik, "@id", id);
            IstorijaPara(c, tx, id, "ZATVARANJE", r);
        }

        private static string Ime(SqlConnection c, SqlTransaction tx, int deSifra)
        {
            DataTable t = Db.Table(c, tx, "SELECT RTRIM(DePriimek) + N' ' + RTRIM(DeIme) AS n FROM dbo.Delavci WHERE DeSifra = @d", "@d", deSifra);
            return t.Rows.Count == 0 || t.Rows[0].IsNull("n") ? deSifra.ToString() : Convert.ToString(t.Rows[0]["n"]);
        }

        internal static DataTable IstorijaPara(int id)
        {
            using (var c = Db.Open())
                return Db.Table(c, null, "SELECT Promenjeno, Promenio, Radnja, Vrsta, [Od], [Do], PeriodDana, Aktivan, Razlog FROM planiranje.OP_TurnusParIstorija WHERE ParID = @id ORDER BY Promenjeno DESC, ID DESC", "@id", id);
        }

        // ---------- Prijave smena (dbo.ZaposleniPrijava, samo čitanje) ----------

        internal static List<PrijavaSmene> Prijave(SqlConnection c, SqlTransaction tx, IList<int> radnici, DateTime od, DateTime doIskljucivo)
        {
            var l = new List<PrijavaSmene>();
            if (radnici == null || radnici.Count == 0) return l;
            if (Db.Table(c, tx, "SELECT OBJECT_ID(N'dbo.ZaposleniPrijava', N'U') AS x").Rows[0].IsNull("x")) return l;
            foreach (var deo in radnici.Distinct().Select((x, i) => new { x, i }).GroupBy(z => z.i / 200))
                foreach (DataRow r in Db.Table(c, tx,
                    "SELECT Zaposleni, DatumPrijave, DatumOdjave FROM dbo.ZaposleniPrijava WHERE DatumPrijave < @do AND (DatumOdjave IS NULL OR DatumOdjave >= @od) AND Zaposleni IN (" +
                    string.Join(",", deo.Select(z => z.x.ToString(CultureInfo.InvariantCulture)).ToArray()) + ")", "@od", od, "@do", doIskljucivo).Rows)
                    if (!r.IsNull("DatumPrijave"))
                        l.Add(new PrijavaSmene
                        {
                            DeSifra = Convert.ToInt32(r["Zaposleni"]), Prijava = Convert.ToDateTime(r["DatumPrijave"]),
                            Odjava = r.IsNull("DatumOdjave") ? (DateTime?)null : Convert.ToDateTime(r["DatumOdjave"])
                        });
            return l;
        }

        // Kontrola odmora (017) za radnike na turnusu sa pravilom odmora: prekršaji prijava u [od, doIskljucivo) po radniku.
        // turnusRadnika = turnus radnika (vrsta daje parametre); prijave se čitaju dan ranije (24 h pre prve prijave).
        internal static Dictionary<int, List<PrekrsajOdmora>> PrekrsajiOdmora(SqlConnection c, SqlTransaction tx, Dictionary<int, int> turnusRadnika, DateTime od, DateTime doIskljucivo)
        {
            var d = new Dictionary<int, List<PrekrsajOdmora>>();
            if (!ImaVrste(c, tx) || turnusRadnika.Count == 0) return d;
            Dictionary<int, VrstaTurnusa> vrste = Vrste(c, tx);
            var saPravilom = turnusRadnika.Where(x => { VrstaTurnusa v; return vrste.TryGetValue(x.Value, out v) && v.SatiRadaU24h.HasValue && v.MinOdmorPosleH.HasValue; })
                                          .ToDictionary(x => x.Key, x => vrste[x.Value]);
            if (saPravilom.Count == 0) return d;
            List<PrijavaSmene> prijave = Prijave(c, tx, saPravilom.Keys.ToList(), od.AddDays(-2), doIskljucivo);
            foreach (var x in saPravilom)
            {
                List<PrekrsajOdmora> l = PraviloOdmora.Prekrsaji(x.Key, prijave, od, doIskljucivo, x.Value.SatiRadaU24h.Value, x.Value.MinOdmorPosleH.Value);
                if (l.Count > 0) d[x.Key] = l;
            }
            return d;
        }
    }
}
