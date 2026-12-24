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
    // Red OP_Smena (Izvor TURNUS) u snimku za poništavanje.
    internal sealed class SmenaPlanaZapis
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
        internal int? PlanDanID;
    }

    // Stanje pre ručne izmene (Ctrl+Z): redovi plana i TURNUS smene radnika od datuma i sve njihove izmene turnusa.
    internal sealed class StanjePlana
    {
        internal string Opis;
        internal List<int> Radnici = new List<int>();
        internal DateTime Od;
        internal List<DanPlana> Dani = new List<DanPlana>();
        internal List<PromenaPomaka> Promene = new List<PromenaPomaka>();
        internal List<SmenaPlanaZapis> Smene = new List<SmenaPlanaZapis>();
        internal string OtisakOdsustava;   // OP_064: odsustva radnika od datuma; ako se promene, snimak se više ne vraća
    }

    // Rezultat ručne izmene: stanje pre (za poništavanje), broj preračunatih dana generatora i dani koji se ne slažu sa novim turnusom.
    internal sealed class RezultatIzmenePlana
    {
        internal StanjePlana Pre;
        internal string Opis;
        internal int Preracunato;
        internal int SmenaPreskoceno;
        internal List<string> Neslaganja = new List<string>();
    }

    // Ručna izmena predloga turnusa (KP-26-12-10-Turnusi izmena plana, OP_063):
    //  - „od ovog dana nadalje“ upisuje red OP_TurnusPomakPromena (radnik, OdDatuma, turnus, dan ciklusa na OdDatuma), pa se preračunavaju
    //    samo redovi generatora (G, P) od tog dana; ručni (P/R), potvrđeni (V) i otkazani (X) ostaju i javljaju se ako se ne slažu;
    //  - „samo ovaj dan“ menja sadržaj dva reda OP_TurnusPlanDan (uloga P ili R), uz istoriju;
    //  - svaka radnja vraća stanje pre izmene; Ponisti ga vraća u jednoj transakciji (plan, izmene turnusa, TURNUS smene).
    // Prošli dani i današnji dan čija je smena počela su zaključani (TurnusPlan.Otkljucan).
    internal static partial class TurnusPlanRepo
    {
        internal const string RadnjaPomeranje = "POMERANJE", RadnjaZamena = "ZAMENA", RadnjaPomak = "POMAK", RadnjaTurnus = "TURNUS",
                              RadnjaPredlog = "PREDLOG", RadnjaPonisti = "PONISTI", RadnjaPreracun = "PRERACUN";
        internal const string PorukaSemaIzmene = "Ručne izmene plana traže skriptu OP_063_Turnus_izmena_plana.sql (OP_TurnusPomakPromena).";
        private static readonly CultureInfo SrpskiIzmena = CultureInfo.GetCultureInfo("sr-Latn-RS");

        internal static bool ImaPromene(SqlConnection c, SqlTransaction tx)
        {
            DataRow r = Db.Table(c, tx, "SELECT OBJECT_ID(N'planiranje.OP_TurnusPomakPromena', N'U') AS p, OBJECT_ID(N'planiranje.OP_TurnusPomakPromenaIstorija', N'U') AS i").Rows[0];
            return !r.IsNull("p") && !r.IsNull("i");
        }

        // Izmene turnusa po radniku (rastuće po OdDatuma); prazno pre OP_063.
        internal static Dictionary<int, List<PromenaPomaka>> Promene(SqlConnection c, SqlTransaction tx, IList<int> radnici)
        {
            var d = new Dictionary<int, List<PromenaPomaka>>();
            if (radnici == null || radnici.Count == 0 || !ImaPromene(c, tx)) return d;
            foreach (var deo in radnici.Distinct().Select((x, i) => new { x, i }).GroupBy(z => z.i / 200))
                foreach (DataRow r in Db.Table(c, tx,
                    "SELECT ID, DeSifra, OdDatuma, TurnusID, Pomak, Razlog, PromenioUloga, Izmenio, DatumIzmene FROM planiranje.OP_TurnusPomakPromena WHERE DeSifra IN (" +
                    string.Join(",", deo.Select(z => z.x.ToString(CultureInfo.InvariantCulture)).ToArray()) + ") ORDER BY DeSifra, OdDatuma").Rows)
                {
                    var p = new PromenaPomaka
                    {
                        ID = Convert.ToInt32(r["ID"]), DeSifra = Convert.ToInt32(r["DeSifra"]), OdDatuma = Convert.ToDateTime(r["OdDatuma"]).Date,
                        TurnusID = Convert.ToInt32(r["TurnusID"]), Pomak = Convert.ToInt32(r["Pomak"]),
                        Razlog = r.IsNull("Razlog") ? null : Convert.ToString(r["Razlog"]), Uloga = Convert.ToString(r["PromenioUloga"]).Trim()[0],
                        Izmenio = r.IsNull("Izmenio") ? null : Convert.ToString(r["Izmenio"]),
                        DatumIzmene = r.IsNull("DatumIzmene") ? (DateTime?)null : Convert.ToDateTime(r["DatumIzmene"])
                    };
                    List<PromenaPomaka> l;
                    if (!d.TryGetValue(p.DeSifra, out l)) d[p.DeSifra] = l = new List<PromenaPomaka>();
                    l.Add(p);
                }
            return d;
        }

        // Predlog generatora za radnika i dan: važeći red izmene (OdDatuma, Pomak) ili OP_OsobljePlan (datum početka stanice, TurnusPomak).
        // false = dan nema predlog (nema turnusa, pomaka ili stavki).
        // OP_066: turnus sa blokom „kod kuće“ – sadržaj dana iz simulacije po mesecu (sim), ako je ima za taj dan; inače osnovni ciklus.
        internal static bool PredlogDana(Dictionary<int, TurnusDef> turnusi, IList<PromenaPomaka> promene, int? turnusId, int? pomak, DateTime? pocetak, DateTime dan,
                                         out TurnusDef t, out GenerisanDan g, out int danCiklusa, SimulacijaKodKuce sim)
        {
            bool ok = PredlogDana(turnusi, promene, turnusId, pomak, pocetak, dan, out t, out g, out danCiklusa);
            DanKodKuce x;
            if (!ok || t == null || !t.JeKodKuce || sim == null || !sim.Dani.TryGetValue(dan.Date, out x) || x.Gen == null) return ok;
            g = new GenerisanDan { StavkaRB = x.Gen.StavkaRB, PraviloDanID = x.Gen.PraviloDanID, Tip = x.Gen.Tip, Od = x.Gen.Od, Do = x.Gen.Do };
            danCiklusa = x.DanCiklusa;
            return true;
        }

        internal static bool PredlogDana(Dictionary<int, TurnusDef> turnusi, IList<PromenaPomaka> promene, int? turnusId, int? pomak, DateTime? pocetak, DateTime dan,
                                         out TurnusDef t, out GenerisanDan g, out int danCiklusa)
        {
            t = null; g = null; danCiklusa = -1;
            PromenaPomaka v = TurnusPlan.Vazeca(promene, dan);
            DateTime osnova;
            int pm;
            if (v != null)
            {
                if (!turnusi.TryGetValue(v.TurnusID, out t)) return false;
                osnova = v.OdDatuma; pm = v.Pomak;
            }
            else
            {
                if (!turnusId.HasValue || !pomak.HasValue || !pocetak.HasValue || !turnusi.TryGetValue(turnusId.Value, out t)) { t = null; return false; }
                osnova = pocetak.Value; pm = pomak.Value;
            }
            if (t.Ciklus <= 0) { t = null; return false; }
            danCiklusa = TurnusPlan.DanCiklusa(osnova, pm, dan, t.Ciklus);
            g = TurnusPlan.Dan(t.Stavke, osnova, pm, dan);
            return g != null;
        }

        // Isto za prikaz (podaci taba Generisanje).
        internal static bool PredlogDana(PodaciPrikaza p, RadnikTurnusa r, DateTime dan, out TurnusDef t, out GenerisanDan g, out int danCiklusa)
        {
            List<PromenaPomaka> l;
            p.Promene.TryGetValue(r.DeSifra, out l);
            SimulacijaKodKuce sim;
            p.KodKuce.TryGetValue(r.DeSifra, out sim);
            return PredlogDana(p.Turnusi, l, r.TurnusID, r.Pomak, p.DatumPocetka, dan, out t, out g, out danCiklusa, sim);
        }

        // Ručna izmena se ne slaže sa predlogom: drugi turnus, stavka ili pravilo dana (izbor varijante i status nisu neslaganje).
        internal static bool NeSlazeSe(DanPlana e, TurnusDef t, GenerisanDan g)
        {
            return t == null || g == null || e.TurnusID != t.ID || e.StavkaRB != g.StavkaRB || e.PraviloDanID != g.PraviloDanID;
        }

        // ---------- Radnik ----------

        private sealed class RadnikIzmene
        {
            internal int DeSifra;
            internal string Naziv;
            internal int? TurnusID;
            internal int? Pomak;
            internal int? StanicaID;
            internal DateTime? DatumPocetka;
        }

        // OP_077: StanicaID = ključ grupe u kojoj je radnik generisan (matična ili −OJ, GrupaTurnusa), datum početka te grupe.
        private static RadnikIzmene Radnik(SqlConnection c, SqlTransaction tx, int deSifra)
        {
            bool grupe = ImaPlan(c, tx);
            DataTable t = Db.Table(c, tx,
                "SELECT p.DeSifra, RTRIM(d.DePriimek) + N' ' + RTRIM(d.DeIme) AS Naziv, p.TurnusID, p.TurnusPomak, p.MaticnaStanicaID, " +
                (grupe ? "p.OJStanicaID, p.TurnusGrupa, " : "CAST(NULL AS int) AS OJStanicaID, CAST(NULL AS char(1)) AS TurnusGrupa, ") + "ts.DatumPocetka " +
                "FROM planiranje.OP_OsobljePlan p LEFT JOIN dbo.Delavci d ON d.DeSifra = p.DeSifra " +
                (grupe ? GrupaTurnusa.SqlJoin : "LEFT JOIN planiranje.OP_TurnusStanica ts ON ts.MaticnaStanicaID = p.MaticnaStanicaID ") +
                "WHERE p.DeSifra = @d", "@d", deSifra);
            if (t.Rows.Count == 0) throw new InvalidOperationException("Radnik " + deSifra + " nije u planiranju (OP_OsobljePlan).");
            DataRow r = t.Rows[0];
            return new RadnikIzmene
            {
                DeSifra = deSifra, Naziv = r.IsNull("Naziv") ? deSifra.ToString(CultureInfo.InvariantCulture) : Convert.ToString(r["Naziv"]),
                TurnusID = r.IsNull("TurnusID") ? (int?)null : Convert.ToInt32(r["TurnusID"]),
                Pomak = r.IsNull("TurnusPomak") ? (int?)null : Convert.ToInt32(r["TurnusPomak"]),
                StanicaID = GrupaTurnusa.KljucRadnika(r),
                DatumPocetka = r.IsNull("DatumPocetka") ? (DateTime?)null : Convert.ToDateTime(r["DatumPocetka"]).Date
            };
        }

        // Turnus i dan ciklusa radnika na dan (za upis reda izmene).
        private static void Pozicija(SqlConnection c, SqlTransaction tx, Dictionary<int, TurnusDef> turnusi, RadnikIzmene r, DateTime dan, out TurnusDef t, out int danCiklusa)
        {
            GenerisanDan g;
            List<PromenaPomaka> l;
            Promene(c, tx, new[] { r.DeSifra }).TryGetValue(r.DeSifra, out l);
            SimulacijaKodKuce sim = SimulacijaRadnika(c, tx, turnusi, r.DeSifra, DateTime.Now);
            if (!PredlogDana(turnusi, l, r.TurnusID, r.Pomak, r.DatumPocetka, dan, out t, out g, out danCiklusa, sim))
                throw new InvalidOperationException(r.Naziv + ": nema turnus sa stavkama ili pomak (prvo „Generiši“) – izmena nije moguća.");
            if (danCiklusa < 0)
                throw new InvalidOperationException(r.Naziv + ": " + Dat(dan) + " je u bloku kod kuće – blok se pomera desnim klikom „Pomeri kod kuće na…“ ili prevlačenjem bloka.");
        }

        private static DanPlana DanRadnika(SqlConnection c, SqlTransaction tx, int deSifra, DateTime dan)
        {
            return Dani(c, tx, "pd.DeSifra = @d AND pd.Datum = @dat", "@d", deSifra, "@dat", dan.Date).FirstOrDefault();
        }

        private static string Dat(DateTime d) { return d.ToString("dd.MM.", SrpskiIzmena); }

        private static void ProveriOtkljucan(DateTime dan, DanPlana e, DateTime sada, string ko)
        {
            if (!TurnusPlan.Otkljucan(dan, e == null ? null : e.Od, sada))
                throw new InvalidOperationException((ko == null ? "" : ko + ": ") + "dan " + Dat(dan) + " je zaključan (prošao dan ili je smena već počela).");
            // 015: dan zaključan odobrenim zahtevom (OP_080) – menja se samo naknadnim odbijanjem zahteva.
            if (e != null && e.Zakljucan)
                throw new InvalidOperationException((ko == null ? "" : ko + ", ") + Dat(dan) + ": " + e.ZakljucanPoruka);
        }

        // ---------- Snimak i poništavanje ----------

        internal static StanjePlana Snimi(SqlConnection c, SqlTransaction tx, IList<int> radnici, DateTime od)
        {
            var s = new StanjePlana { Od = od.Date, Radnici = radnici.Distinct().OrderBy(x => x).ToList() };
            string lista = string.Join(",", s.Radnici.Select(x => x.ToString(CultureInfo.InvariantCulture)).ToArray());
            s.Dani = Dani(c, tx, "pd.DeSifra IN (" + lista + ") AND pd.Datum >= @od", "@od", s.Od);
            s.OtisakOdsustava = OtisakOdsustava(c, tx, s.Radnici, s.Od);
            foreach (List<PromenaPomaka> l in Promene(c, tx, s.Radnici).Values) s.Promene.AddRange(l);
            foreach (DataRow r in Db.Table(c, tx,
                "SELECT DeSifra, Datum, Vrsta, [Od], [Do], Izvor, LokacijaPosleStanicaID, Razlog, UmestoDeSifra, PlanDanID FROM planiranje.OP_Smena " +
                "WHERE DeSifra IN (" + lista + ") AND Datum >= @od AND Izvor = N'TURNUS'", "@od", s.Od).Rows)
                s.Smene.Add(new SmenaPlanaZapis
                {
                    DeSifra = Convert.ToInt32(r["DeSifra"]), Datum = Convert.ToDateTime(r["Datum"]).Date, Vrsta = Convert.ToString(r["Vrsta"]),
                    Od = r.IsNull("Od") ? (DateTime?)null : Convert.ToDateTime(r["Od"]), Do = r.IsNull("Do") ? (DateTime?)null : Convert.ToDateTime(r["Do"]),
                    Izvor = Convert.ToString(r["Izvor"]), LokacijaPosleID = r.IsNull("LokacijaPosleStanicaID") ? (int?)null : Convert.ToInt32(r["LokacijaPosleStanicaID"]),
                    Razlog = r.IsNull("Razlog") ? null : Convert.ToString(r["Razlog"]), UmestoDeSifra = r.IsNull("UmestoDeSifra") ? (int?)null : Convert.ToInt32(r["UmestoDeSifra"]),
                    PlanDanID = r.IsNull("PlanDanID") ? (int?)null : Convert.ToInt32(r["PlanDanID"])
                });
            return s;
        }

        private static bool IstiRed(DanPlana a, DanPlana b)
        {
            return a.TurnusID == b.TurnusID && a.StavkaRB == b.StavkaRB && a.PraviloDanID == b.PraviloDanID && a.Varijanta == b.Varijanta && a.Tip == b.Tip
                && a.Od == b.Od && a.Do == b.Do && a.Status == b.Status && a.Uloga == b.Uloga && a.Napomena == b.Napomena && a.StanicaID == b.StanicaID
                && a.Odsustvo == b.Odsustvo;
        }

        // Ctrl+Z / Ctrl+Y: vraća sačuvano stanje (jedna transakcija) i vraća stanje pre vraćanja (za suprotni smer).
        internal static StanjePlana Ponisti(StanjePlana staro, char uloga, DateTime sada)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    StanjePlana s = Ponisti(c, tx, staro, uloga, sada);
                    tx.Commit();
                    return s;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        internal static StanjePlana Ponisti(SqlConnection c, SqlTransaction tx, StanjePlana staro, char uloga, DateTime sada)
        {
            if (!ImaPromene(c, tx)) throw new InvalidOperationException(PorukaSemaIzmene);
            foreach (int d in staro.Radnici) Db.Lock(c, tx, "OP_Osoba_" + d);
            // OP_066: prošli dani su zaključani – izmena napravljena pre današnjeg dana se više ne poništava.
            if (staro.Od < sada.Date)
                throw new InvalidOperationException("Izmena („" + staro.Opis + "“) ne može da se poništi: obuhvata dan pre današnjeg (" + Dat(staro.Od) + "), a prošli dani su zaključani.");
            StanjePlana sad = Snimi(c, tx, staro.Radnici, staro.Od);
            sad.Opis = staro.Opis;
            // Odsustvo uneto, izmenjeno ili obrisano posle izmene: stari plan ne sme da vrati smenu na dan odsustva (OP_064).
            if (staro.OtisakOdsustava != null && staro.OtisakOdsustava != sad.OtisakOdsustava)
                throw new InvalidOperationException("Izmena („" + staro.Opis + "“) ne može da se poništi: odsustvo radnika je u međuvremenu promenjeno.");
            Dictionary<int, DanPlana> bilo = staro.Dani.ToDictionary(x => x.ID), jeste = sad.Dani.ToDictionary(x => x.ID);

            // Dan koji se vraća mora i dalje da bude otključan.
            foreach (DanPlana x in sad.Dani)
            {
                DanPlana b;
                if (bilo.TryGetValue(x.ID, out b) && IstiRed(x, b)) continue;
                if (!TurnusPlan.Otkljucan(x.Datum, x.Od, sada) || (b != null && TurnusPlan.SmenaPocela(b.Datum, b.Od, sada)))
                    throw new InvalidOperationException("Izmena („" + staro.Opis + "“) ne može da se poništi: dan " + Dat(x.Datum) + " je u međuvremenu zaključan.");
                if (x.Status == TurnusPlan.Potvrdjeno)
                    throw new InvalidOperationException("Izmena („" + staro.Opis + "“) ne može da se poništi: dan " + Dat(x.Datum) + " je potvrđen – " + PotvrdaSmene.PorukaZakljucano);
                if (x.Zakljucan)   // 015
                    throw new InvalidOperationException("Izmena („" + staro.Opis + "“) ne može da se poništi – " + Dat(x.Datum) + ": " + x.ZakljucanPoruka);
            }
            foreach (DanPlana b in staro.Dani.Where(x => !jeste.ContainsKey(x.ID)))
            {
                if (!TurnusPlan.Otkljucan(b.Datum, b.Od, sada))
                    throw new InvalidOperationException("Izmena („" + staro.Opis + "“) ne može da se poništi: dan " + Dat(b.Datum) + " je u međuvremenu zaključan.");
                string zk = PorukaZakljucanog(c, tx, b.DeSifra, b.Datum);   // 015
                if (zk != null) throw new InvalidOperationException("Izmena („" + staro.Opis + "“) ne može da se poništi – " + Dat(b.Datum) + ": " + zk);
            }

            string lista = string.Join(",", staro.Radnici.Select(x => x.ToString(CultureInfo.InvariantCulture)).ToArray());
            // 1. TURNUS smene radnika od datuma (vraćaju se iz snimka na kraju).
            Izvrsi(c, tx, "DELETE FROM planiranje.OP_Smena WHERE DeSifra IN (" + lista + ") AND Datum >= @od AND Izvor = N'TURNUS'", "@od", staro.Od);

            // 2. Redovi plana: novi se uklanjaju, izmenjeni vraćaju, uklonjeni ponovo upisuju (novi ID).
            var noviId = new Dictionary<int, int>();
            foreach (DanPlana x in sad.Dani.Where(z => !bilo.ContainsKey(z.ID)))
            {
                Istorija(c, tx, x.ID, RadnjaPonisti, uloga);
                Izvrsi(c, tx, "UPDATE planiranje.OP_Smena SET PlanDanID = NULL WHERE PlanDanID = @id", "@id", x.ID);
                Izvrsi(c, tx, "DELETE FROM planiranje.OP_TurnusPlanDan WHERE ID = @id", "@id", x.ID);
            }
            foreach (DanPlana b in staro.Dani)
            {
                DanPlana x;
                if (jeste.TryGetValue(b.ID, out x))
                {
                    if (IstiRed(x, b)) continue;
                    Istorija(c, tx, b.ID, RadnjaPonisti, uloga);
                    Izvrsi(c, tx,
                        "UPDATE planiranje.OP_TurnusPlanDan SET TurnusID = @t, StavkaRB = @rb, PraviloDanID = @p, Varijanta = @v, Tip = @tip, [Od] = @od, [Do] = @do, Status = @st, " +
                        "PromenioUloga = @u, Izmenio = @k, DatumIzmene = GETDATE(), Napomena = @n, MaticnaStanicaID = @s, Odsustvo = @o WHERE ID = @id",
                        "@t", b.TurnusID, "@rb", b.StavkaRB, "@p", b.PraviloDanID, "@v", b.Varijanta.HasValue ? (object)b.Varijanta.Value.ToString() : null,
                        "@tip", b.Tip.ToString(), "@od", (object)b.Od, "@do", (object)b.Do, "@st", b.Status.ToString(), "@u", b.Uloga.ToString(),
                        "@k", PlaniranjeDb.Korisnik, "@n", (object)b.Napomena, "@s", (object)b.StanicaID, "@o", (object)b.Odsustvo, "@id", b.ID);
                }
                else
                {
                    using (var cmd = Db.Command(c, tx,
                        "INSERT planiranje.OP_TurnusPlanDan (DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Izmenio, DatumIzmene, Napomena, MaticnaStanicaID, Odsustvo) " +
                        "VALUES (@d, @dat, @t, @rb, @p, @v, @tip, @od, @do, @st, @u, @k, GETDATE(), @n, @s, @o); SELECT CAST(SCOPE_IDENTITY() AS int);",
                        "@d", b.DeSifra, "@dat", b.Datum, "@t", b.TurnusID, "@rb", b.StavkaRB, "@p", b.PraviloDanID, "@v", b.Varijanta.HasValue ? (object)b.Varijanta.Value.ToString() : null,
                        "@tip", b.Tip.ToString(), "@od", (object)b.Od, "@do", (object)b.Do, "@st", b.Status.ToString(), "@u", b.Uloga.ToString(),
                        "@k", PlaniranjeDb.Korisnik, "@n", (object)b.Napomena, "@s", (object)b.StanicaID, "@o", (object)b.Odsustvo))
                        noviId[b.ID] = Convert.ToInt32(cmd.ExecuteScalar());
                    Istorija(c, tx, noviId[b.ID], RadnjaPonisti, uloga);
                }
            }

            // 3. TURNUS smene iz snimka (veza na plan po novom ID-u ako je red ponovo upisan).
            foreach (SmenaPlanaZapis z in staro.Smene)
            {
                int? plan = z.PlanDanID;
                int n;
                if (plan.HasValue && noviId.TryGetValue(plan.Value, out n)) plan = n;
                // Na tom danu je u međuvremenu ručna smena: ostaje (jedna smena po danu).
                if (Db.Table(c, tx, "SELECT 1 AS x FROM planiranje.OP_Smena WHERE DeSifra = @d AND Datum = @dat", "@d", z.DeSifra, "@dat", z.Datum).Rows.Count > 0) continue;
                Izvrsi(c, tx,
                    "INSERT planiranje.OP_Smena (DeSifra, Datum, Vrsta, [Od], [Do], Izvor, LokacijaPosleStanicaID, Razlog, UmestoDeSifra, Izmenio, PlanDanID) " +
                    "SELECT @d, @dat, @v, @od, @do, @i, @l, @r, @u, @k, (SELECT ID FROM planiranje.OP_TurnusPlanDan WHERE ID = @pd)",
                    "@d", z.DeSifra, "@dat", z.Datum, "@v", z.Vrsta, "@od", (object)z.Od, "@do", (object)z.Do, "@i", z.Izvor, "@l", (object)z.LokacijaPosleID,
                    "@r", (object)z.Razlog, "@u", (object)z.UmestoDeSifra, "@k", PlaniranjeDb.Korisnik, "@pd", (object)plan);
            }

            // 4. Izmene turnusa (po radniku i OdDatuma).
            var biloP = staro.Promene.ToDictionary(x => Tuple.Create(x.DeSifra, x.OdDatuma));
            foreach (PromenaPomaka x in sad.Promene.Where(z => !biloP.ContainsKey(Tuple.Create(z.DeSifra, z.OdDatuma))))
                ObrisiPromenu(c, tx, x.DeSifra, x.OdDatuma, RadnjaPonisti, uloga);
            var jesteP = sad.Promene.ToDictionary(x => Tuple.Create(x.DeSifra, x.OdDatuma));
            foreach (PromenaPomaka b in staro.Promene)
            {
                PromenaPomaka x;
                if (jesteP.TryGetValue(Tuple.Create(b.DeSifra, b.OdDatuma), out x) && x.TurnusID == b.TurnusID && x.Pomak == b.Pomak && x.Razlog == b.Razlog && x.Uloga == b.Uloga) continue;
                UpisiPromenu(c, tx, b.DeSifra, b.OdDatuma, b.TurnusID, b.Pomak, b.Razlog, b.Uloga, RadnjaPonisti);
            }
            return sad;
        }

        // ---------- OP_TurnusPomakPromena (upis, brisanje, istorija) ----------

        // Kopija reda u istoriju: pre izmene i brisanja, a posle prvog upisa (tada nema starog reda).
        private static void IstorijaPromene(SqlConnection c, SqlTransaction tx, int deSifra, DateTime od, string radnja, char uloga)
        {
            Izvrsi(c, tx,
                "INSERT planiranje.OP_TurnusPomakPromenaIstorija (PromenaID, DeSifra, OdDatuma, TurnusID, Pomak, Razlog, PromenioUloga, Izmenio, DatumIzmene, Radnja, Promenio, Promenjeno, Uloga) " +
                "SELECT ID, DeSifra, OdDatuma, TurnusID, Pomak, Razlog, PromenioUloga, Izmenio, DatumIzmene, @r, @k, GETDATE(), @u " +
                "FROM planiranje.OP_TurnusPomakPromena WHERE DeSifra = @d AND OdDatuma = @od",
                "@r", radnja, "@k", PlaniranjeDb.Korisnik, "@u", uloga.ToString(), "@d", deSifra, "@od", od.Date);
        }

        // Isti radnik i dan se prepisuje (UNIQUE DeSifra + OdDatuma).
        private static void UpisiPromenu(SqlConnection c, SqlTransaction tx, int deSifra, DateTime od, int turnusId, int pomak, string razlog, char uloga, string radnja)
        {
            if (razlog != null && razlog.Length > 200) razlog = razlog.Substring(0, 200);
            bool ima = Db.Table(c, tx, "SELECT 1 AS x FROM planiranje.OP_TurnusPomakPromena WHERE DeSifra = @d AND OdDatuma = @od", "@d", deSifra, "@od", od.Date).Rows.Count > 0;
            if (ima)
            {
                IstorijaPromene(c, tx, deSifra, od, radnja, uloga);
                Izvrsi(c, tx, "UPDATE planiranje.OP_TurnusPomakPromena SET TurnusID = @t, Pomak = @p, Razlog = @r, PromenioUloga = @u, Izmenio = @k, DatumIzmene = GETDATE() " +
                              "WHERE DeSifra = @d AND OdDatuma = @od",
                    "@t", turnusId, "@p", pomak, "@r", (object)razlog, "@u", uloga.ToString(), "@k", PlaniranjeDb.Korisnik, "@d", deSifra, "@od", od.Date);
            }
            else
            {
                Izvrsi(c, tx, "INSERT planiranje.OP_TurnusPomakPromena (DeSifra, OdDatuma, TurnusID, Pomak, Razlog, PromenioUloga, Izmenio, DatumIzmene) " +
                              "VALUES (@d, @od, @t, @p, @r, @u, @k, GETDATE())",
                    "@d", deSifra, "@od", od.Date, "@t", turnusId, "@p", pomak, "@r", (object)razlog, "@u", uloga.ToString(), "@k", PlaniranjeDb.Korisnik);
                IstorijaPromene(c, tx, deSifra, od, radnja, uloga);
            }
        }

        // Zapis o izmeni ide u istoriju pre uklanjanja (podaci plana se ne brišu; G redovi se zatim preračunavaju).
        private static void ObrisiPromenu(SqlConnection c, SqlTransaction tx, int deSifra, DateTime od, string radnja, char uloga)
        {
            IstorijaPromene(c, tx, deSifra, od, radnja, uloga);
            Izvrsi(c, tx, "DELETE FROM planiranje.OP_TurnusPomakPromena WHERE DeSifra = @d AND OdDatuma = @od", "@d", deSifra, "@od", od.Date);
        }

        // ---------- Preračun ----------

        // Redovi generatora (G, P) radnika od datuma po važećem turnusu; smene se usklađuju kao kod generisanja.
        private static void Preracunaj(SqlConnection c, SqlTransaction tx, int deSifra, DateTime od, DateTime sada, RezultatIzmenePlana rez)
        {
            RadnikIzmene r = Radnik(c, tx, deSifra);
            if (!r.StanicaID.HasValue || !r.DatumPocetka.HasValue) throw new InvalidOperationException(r.Naziv + ": matična stanica još nema plan turnusa – prvo „Generiši“.");
            Db.Lock(c, tx, "OP_TurnusPlan_" + r.StanicaID.Value);
            Dictionary<int, TurnusDef> turnusi = Turnusi(c, tx);
            PromenePlana p = Planiraj(c, tx, turnusi, r.StanicaID.Value, r.DatumPocetka.Value, sada, false, deSifra, null, od);
            Primeni(c, tx, p, r.StanicaID.Value, RadnjaPreracun);
            rez.Neslaganja.AddRange(p.Potvrdjeni);
            rez.Preracunato += p.Promena;
            rez.SmenaPreskoceno += p.SmenaPreskoceno;
            rez.Neslaganja.AddRange(Neslaganja(c, tx, turnusi, deSifra, od));
        }

        // Ručni (P/R), potvrđeni (V) i otkazani (X) dani od datuma koji se ne slažu sa predlogom turnusa (ostaju; forma ih označava).
        private static List<string> Neslaganja(SqlConnection c, SqlTransaction tx, Dictionary<int, TurnusDef> turnusi, int deSifra, DateTime od)
        {
            var l = new List<string>();
            RadnikIzmene r = Radnik(c, tx, deSifra);
            List<PromenaPomaka> pr;
            Promene(c, tx, new[] { deSifra }).TryGetValue(deSifra, out pr);
            SimulacijaKodKuce sim = SimulacijaRadnika(c, tx, turnusi, deSifra, DateTime.Now);
            foreach (DanPlana e in Dani(c, tx, "pd.DeSifra = @d AND pd.Datum >= @od", "@d", deSifra, "@od", od.Date).OrderBy(x => x.Datum))
            {
                if (e.Uloga == TurnusPlan.UlogaGenerator && e.Status == TurnusPlan.Planirano) continue;
                TurnusDef t; GenerisanDan g; int dc;
                PredlogDana(turnusi, pr, r.TurnusID, r.Pomak, r.DatumPocetka, e.Datum, out t, out g, out dc, sim);
                if (!NeSlazeSe(e, t, g)) continue;
                PraviloDana pd = t == null ? null : t.Stavke.FirstOrDefault(s => g != null && s.ID == g.PraviloDanID);
                string predlog = g == null ? "nema" : TurnusPlan.Tekst(g.Tip, pd == null ? g.Tip : pd.Tip, null, TurnusPlan.Planirano, g.Od, g.Do);
                l.Add(r.Naziv + " " + e.Datum.ToString("ddd dd.MM.", SrpskiIzmena) + ": " + e.Tekst +
                      " (" + (e.Status != TurnusPlan.Planirano ? TurnusPlan.NazivStatusa(e.Status) : TurnusPlan.NazivUloge(e.Uloga)) + "), predlog " + predlog);
            }
            return l;
        }

        // ---------- Radnje ----------

        private static RezultatIzmenePlana UTransakciji(Func<SqlConnection, SqlTransaction, RezultatIzmenePlana> radnja)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    RezultatIzmenePlana r = radnja(c, tx);
                    PosleIzmene(c, tx, r, DateTime.Now);   // 017: preslikavanje na partnera (PAR)
                    tx.Commit();
                    return r;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        private static void Pripremi(SqlConnection c, SqlTransaction tx, params int[] radnici)
        {
            if (!ImaPlan(c, tx)) throw new InvalidOperationException(PorukaSema);
            if (!ImaPromene(c, tx)) throw new InvalidOperationException(PorukaSemaIzmene);
            foreach (int d in radnici.Distinct().OrderBy(x => x)) Db.Lock(c, tx, "OP_Osoba_" + d);
        }

        // Pomeranje smene radnika za n dana (dugmad ◀ ▶, Ctrl+strelice, prevlačenje u istom redu).
        //  odOvogDana: ceo turnus od dana X se pomera (X = dan za n > 0, odnosno dan + n za n < 0); upisuje se red izmene na X.
        //  inače: dan i dan + n zamenjuju sadržaj (ostatak turnusa ostaje).
        internal static RezultatIzmenePlana PomeriSmenu(int deSifra, DateTime dan, int n, bool odOvogDana, char uloga, DateTime sada)
        {
            return UTransakciji((c, tx) => PomeriSmenu(c, tx, deSifra, dan, n, odOvogDana, uloga, sada));
        }

        internal static RezultatIzmenePlana PomeriSmenu(SqlConnection c, SqlTransaction tx, int deSifra, DateTime dan, int n, bool odOvogDana, char uloga, DateTime sada)
        {
            if (n == 0) throw new InvalidOperationException("Smena nije pomerena.");
            dan = dan.Date;
            DateTime x = n > 0 ? dan : dan.AddDays(n);
            Pripremi(c, tx, deSifra);
            var rez = new RezultatIzmenePlana { Pre = Snimi(c, tx, new[] { deSifra }, x) };
            KodKucePre kk = KodKuceSnimak(c, tx, sada.Date, deSifra);
            RadnikIzmene r = Radnik(c, tx, deSifra);
            string smer = (n > 0 ? "+" : "−") + Math.Abs(n) + " " + TurnusStavke.Mnozina(Math.Abs(n), "dan", "dana", "dana");
            if (!odOvogDana)
            {
                ZameniDane(c, tx, deSifra, dan, deSifra, dan.AddDays(n), uloga, RadnjaPomeranje, sada);
                rez.Opis = r.Naziv + ": smene " + Dat(dan) + " i " + Dat(dan.AddDays(n)) + " zamenjene (samo ovaj dan)";
            }
            else
            {
                ProveriOtkljucan(x, DanRadnika(c, tx, deSifra, x), sada, r.Naziv);
                Dictionary<int, TurnusDef> turnusi = Turnusi(c, tx);
                TurnusDef t; int dc;
                Pozicija(c, tx, turnusi, r, x, out t, out dc);
                int novi = TurnusPlan.PomakPosle(dc, n, t.Ciklus);
                ProveriPocetak(t, x, novi, sada, r.Naziv);
                UpisiPromenu(c, tx, deSifra, x, t.ID, novi, "Pomeranje " + smer + " od " + Dat(x), uloga, RadnjaPomeranje);
                Preracunaj(c, tx, deSifra, x, sada, rez);
                rez.Opis = r.Naziv + ": turnus pomeren " + smer + " od " + Dat(x) + " (dan ciklusa " + (dc + 1) + " → " + (novi + 1) + " od " + t.Ciklus + ")";
            }
            ProveriKodKuce(c, tx, kk, sada.Date);
            rez.Pre.Opis = rez.Opis;
            return rez;
        }

        // Nova smena na danu x (po novom redu izmene) ne sme da je već počela.
        private static void ProveriPocetak(TurnusDef t, DateTime x, int pomak, DateTime sada, string ko)
        {
            GenerisanDan g = TurnusPlan.Dan(t.Stavke, x, pomak, x);
            if (g != null && TurnusPlan.SmenaPocela(x, g.Od, sada))
                throw new InvalidOperationException(ko + ": na " + Dat(x) + " bi bila smena koja je već počela (" + g.Od.Value.ToString("HH:mm") + ") – izaberite kasniji dan.");
        }

        // Zamena sadržaja dva dana plana (isti radnik – pomeranje „samo ovaj dan“; dva radnika – zamena). Oba dana otključana i planirana (P);
        // potvrđen ili otkazan dan se ne menja ovde. Red dobija ulogu P / R; obe kopije idu u istoriju; smene se usklađuju.
        private static void ZameniDane(SqlConnection c, SqlTransaction tx, int a, DateTime da, int b, DateTime db, char uloga, string radnja, DateTime sada)
        {
            DanPlana x = DanRadnika(c, tx, a, da), y = DanRadnika(c, tx, b, db);
            if (x == null || y == null)
                throw new InvalidOperationException("Dan " + Dat(x == null ? da : db) + " nema plan – zamena nije moguća.");
            if (x.ID == y.ID) throw new InvalidOperationException("Isti dan – nema zamene.");
            foreach (DanPlana z in new[] { x, y })
            {
                ProveriMenjiv(z.Datum, z, sada, null);
                if (z.Status != TurnusPlan.Planirano)
                    throw new InvalidOperationException("Dan " + Dat(z.Datum) + " je " + TurnusPlan.NazivStatusa(z.Status) + " – prvo „Vrati na plan“.");
                // Dan odsustva (OP_064): smena se sa njega ne pomera i na njega ne prevlači; oznaka ostaje na danu.
                if (z.Odsustvo != null)
                    throw new InvalidOperationException(NazivRadnika(c, tx, z.DeSifra) + " je " + Dat(z.Datum) + " odsutan (" + TurnusPlan.NazivOdsustva(z.Odsustvo) +
                                                        ") – smena ne može da se pomeri ni prevuče na taj dan.");
            }
            DateTime? xOd = Pomeri(y.Od, db, da), xDo = Pomeri(y.Do, db, da), yOd = Pomeri(x.Od, da, db), yDo = Pomeri(x.Do, da, db);
            // Smena koja bi pala na odsustvo bez oznake u planu (lekarski u delu dana ± 1 h, kadrovska evidencija, istek lekarskog).
            ProveriOdsustvoCilja(c, tx, a, da, y.Tip, xOd, xDo);
            ProveriOdsustvoCilja(c, tx, b, db, x.Tip, yOd, yDo);
            if (TurnusPlan.SmenaPocela(da, xOd, sada) || TurnusPlan.SmenaPocela(db, yOd, sada))
                throw new InvalidOperationException("Posle zamene bi danas bila smena koja je već počela – zamena nije moguća.");
            Istorija(c, tx, x.ID, radnja, uloga);
            Istorija(c, tx, y.ID, radnja, uloga);
            Sadrzaj(c, tx, x.ID, y, xOd, xDo, uloga);
            Sadrzaj(c, tx, y.ID, x, yOd, yDo, uloga);
            UpisiSmenuIzPlana(c, tx, a, da);
            UpisiSmenuIzPlana(c, tx, b, db);
        }

        private static DateTime? Pomeri(DateTime? t, DateTime iz, DateTime u) { return t.HasValue ? t.Value + (u.Date - iz.Date) : (DateTime?)null; }

        private static string NazivRadnika(SqlConnection c, SqlTransaction tx, int deSifra)
        {
            DataTable t = Db.Table(c, tx, "SELECT RTRIM(DePriimek) + N' ' + RTRIM(DeIme) AS Naziv FROM dbo.Delavci WHERE DeSifra = @d", "@d", deSifra);
            return t.Rows.Count == 0 || t.Rows[0].IsNull("Naziv") ? deSifra.ToString(CultureInfo.InvariantCulture) : Convert.ToString(t.Rows[0]["Naziv"]);
        }

        // Dan koji dobija smenu ne sme da bude dan odsustva radnika (i ako oznaka u planu još nije upisana).
        private static void ProveriOdsustvoCilja(SqlConnection c, SqlTransaction tx, int deSifra, DateTime dan, char tip, DateTime? od, DateTime? @do)
        {
            if (!((tip == 'D' || tip == 'N') && od.HasValue && @do.HasValue)) return;
            List<OdsustvoRadnika> l;
            Odsustva(c, tx, new[] { deSifra }, dan.AddDays(-1), dan.AddDays(2)).TryGetValue(deSifra, out l);
            DateTime ist;
            DateTime? istek = IstekLekarskih(c, tx, new[] { deSifra }).TryGetValue(deSifra, out ist) ? ist : (DateTime?)null;
            string kod = TurnusPlan.Blokira(l, istek, dan, od, @do);
            if (kod != null)
                throw new InvalidOperationException(NazivRadnika(c, tx, deSifra) + " je " + Dat(dan) + " odsutan (" + TurnusPlan.NazivOdsustva(kod) +
                                                    (kod == "LP" ? ", smena se preklapa sa pregledom ± " + TurnusPlan.LekarskiRezervaSati + " h" : "") + ") – smena ne može na taj dan.");
        }

        private static void Sadrzaj(SqlConnection c, SqlTransaction tx, int id, DanPlana izvor, DateTime? od, DateTime? @do, char uloga)
        {
            Izvrsi(c, tx,
                "UPDATE planiranje.OP_TurnusPlanDan SET TurnusID = @t, StavkaRB = @rb, PraviloDanID = @p, Varijanta = @v, Tip = @tip, [Od] = @od, [Do] = @do, Status = 'P', " +
                "PromenioUloga = @u, Izmenio = @k, DatumIzmene = GETDATE() WHERE ID = @id",
                "@t", izvor.TurnusID, "@rb", izvor.StavkaRB, "@p", izvor.PraviloDanID, "@v", izvor.Varijanta.HasValue ? (object)izvor.Varijanta.Value.ToString() : null,
                "@tip", izvor.Tip.ToString(), "@od", (object)od, "@do", (object)@do, "@u", uloga.ToString(), "@k", PlaniranjeDb.Korisnik, "@id", id);
        }

        // Zamena smena dva radnika (prevlačenje ćelije na ćeliju drugog radnika).
        //  odOvogDana (isti dan): A i B zamene poziciju u ciklusu – i turnus, ako su različiti – od tog dana (red izmene za oba), pa preračun oba.
        //  inače: zamena sadržaja ta dva dana (može i različit dan).
        internal static RezultatIzmenePlana Zameni(int a, DateTime da, int b, DateTime db, bool odOvogDana, char uloga, DateTime sada)
        {
            return UTransakciji((c, tx) => Zameni(c, tx, a, da, b, db, odOvogDana, uloga, sada));
        }

        internal static RezultatIzmenePlana Zameni(SqlConnection c, SqlTransaction tx, int a, DateTime da, int b, DateTime db, bool odOvogDana, char uloga, DateTime sada)
        {
            if (a == b) throw new InvalidOperationException("Zamena je između dva radnika (isti radnik: pomeranje).");
            da = da.Date; db = db.Date;
            if (odOvogDana && da != db) throw new InvalidOperationException("„Od ovog dana nadalje“ je moguće samo za isti dan; za različite dane izaberite „Samo ovaj dan“.");
            DateTime od = da < db ? da : db;
            Pripremi(c, tx, a, b);
            var rez = new RezultatIzmenePlana { Pre = Snimi(c, tx, new[] { a, b }, od) };
            KodKucePre kk = KodKuceSnimak(c, tx, sada.Date, a, b);
            RadnikIzmene ra = Radnik(c, tx, a), rb = Radnik(c, tx, b);
            if (!odOvogDana)
            {
                ZameniDane(c, tx, a, da, b, db, uloga, RadnjaZamena, sada);
                rez.Opis = da == db ? ra.Naziv + " ↔ " + rb.Naziv + ": zamena smena " + Dat(da) + " (samo ovaj dan)"
                                    : ra.Naziv + " " + Dat(da) + " ↔ " + rb.Naziv + " " + Dat(db) + ": zamena (samo ovaj dan)";
            }
            else
            {
                ProveriOtkljucan(da, DanRadnika(c, tx, a, da), sada, ra.Naziv);
                ProveriOtkljucan(da, DanRadnika(c, tx, b, da), sada, rb.Naziv);
                Dictionary<int, TurnusDef> turnusi = Turnusi(c, tx);
                TurnusDef ta, tb; int ca, cb;
                Pozicija(c, tx, turnusi, ra, da, out ta, out ca);
                Pozicija(c, tx, turnusi, rb, da, out tb, out cb);
                ProveriPocetak(tb, da, cb, sada, ra.Naziv);
                ProveriPocetak(ta, da, ca, sada, rb.Naziv);
                UpisiPromenu(c, tx, a, da, tb.ID, cb, "Zamena sa " + rb.Naziv + " od " + Dat(da), uloga, RadnjaZamena);
                UpisiPromenu(c, tx, b, da, ta.ID, ca, "Zamena sa " + ra.Naziv + " od " + Dat(da), uloga, RadnjaZamena);
                Preracunaj(c, tx, a, da, sada, rez);
                Preracunaj(c, tx, b, da, sada, rez);
                rez.Opis = ra.Naziv + " ↔ " + rb.Naziv + ": zamena pozicije u ciklusu od " + Dat(da) +
                           (ta.ID != tb.ID ? " (i turnusa: " + ra.Naziv + " → " + tb.Naziv + ", " + rb.Naziv + " → " + ta.Naziv + ")" : "");
            }
            ProveriKodKuce(c, tx, kk, sada.Date);
            rez.Pre.Opis = rez.Opis;
            return rez;
        }

        // ± pomak na tabu Generisanje: red izmene od prvog dana koji se sme menjati (danas ili sutra); dan ciklusa ± 1.
        internal static RezultatIzmenePlana PromeniPomakOd(int deSifra, int smer, char uloga, DateTime sada)
        {
            return UTransakciji((c, tx) => PromeniPomakOd(c, tx, deSifra, smer, uloga, sada));
        }

        internal static RezultatIzmenePlana PromeniPomakOd(SqlConnection c, SqlTransaction tx, int deSifra, int smer, char uloga, DateTime sada)
        {
            Pripremi(c, tx, deSifra);
            KodKucePre kk = KodKuceSnimak(c, tx, sada.Date, deSifra);
            DanPlana danas = DanRadnika(c, tx, deSifra, sada.Date);
            DateTime x = TurnusPlan.PrviMenjiv(danas == null ? null : danas.Od, sada);
            var rez = new RezultatIzmenePlana { Pre = Snimi(c, tx, new[] { deSifra }, x) };
            RadnikIzmene r = Radnik(c, tx, deSifra);
            Dictionary<int, TurnusDef> turnusi = Turnusi(c, tx);
            TurnusDef t; int dc;
            Pozicija(c, tx, turnusi, r, x, out t, out dc);
            int novi = TurnusPlan.Mod(dc + smer, t.Ciklus);
            if (x == sada.Date && TurnusPlan.SmenaPocela(x, TurnusPlan.Dan(t.Stavke, x, novi, x).Od, sada))
            {
                // Danas bi dobio smenu koja je već počela: pomak važi od sutra.
                x = x.AddDays(1);
                rez.Pre = Snimi(c, tx, new[] { deSifra }, x);
                Pozicija(c, tx, turnusi, r, x, out t, out dc);
                novi = TurnusPlan.Mod(dc + smer, t.Ciklus);
            }
            UpisiPromenu(c, tx, deSifra, x, t.ID, novi, "Pomak " + (smer > 0 ? "+" : "−") + Math.Abs(smer) + " od " + Dat(x), uloga, RadnjaPomak);
            Preracunaj(c, tx, deSifra, x, sada, rez);
            rez.Opis = r.Naziv + ": pomak od " + Dat(x) + " – dan ciklusa " + (dc + 1) + " → " + (novi + 1) + " od " + t.Ciklus;
            ProveriKodKuce(c, tx, kk, sada.Date);
            rez.Pre.Opis = rez.Opis;
            return rez;
        }

        // „Vrati na predlog od ovog dana“: briše red izmene radnika na taj dan (ili sve od tog dana) i preračunava G redove od tog dana.
        internal static RezultatIzmenePlana VratiNaPredlog(int deSifra, DateTime dan, bool sveOdDana, char uloga, DateTime sada)
        {
            return UTransakciji((c, tx) => VratiNaPredlog(c, tx, deSifra, dan, sveOdDana, uloga, sada));
        }

        internal static RezultatIzmenePlana VratiNaPredlog(SqlConnection c, SqlTransaction tx, int deSifra, DateTime dan, bool sveOdDana, char uloga, DateTime sada)
        {
            dan = dan.Date;
            Pripremi(c, tx, deSifra);
            RadnikIzmene r = Radnik(c, tx, deSifra);
            ProveriOtkljucan(dan, DanRadnika(c, tx, deSifra, dan), sada, r.Naziv);
            List<PromenaPomaka> l;
            Promene(c, tx, new[] { deSifra }).TryGetValue(deSifra, out l);
            List<PromenaPomaka> brisu = (l ?? new List<PromenaPomaka>()).Where(p => sveOdDana ? p.OdDatuma >= dan : p.OdDatuma == dan).ToList();
            if (brisu.Count == 0)
                throw new InvalidOperationException(r.Naziv + ": nema izmene turnusa " + (sveOdDana ? "od " : "na ") + Dat(dan) + " – plan već prati predlog.");
            var rez = new RezultatIzmenePlana { Pre = Snimi(c, tx, new[] { deSifra }, dan) };
            KodKucePre kk = KodKuceSnimak(c, tx, sada.Date, deSifra);
            foreach (PromenaPomaka p in brisu) ObrisiPromenu(c, tx, deSifra, p.OdDatuma, RadnjaPredlog, uloga);
            Preracunaj(c, tx, deSifra, dan, sada, rez);
            ProveriKodKuce(c, tx, kk, sada.Date);
            rez.Opis = r.Naziv + ": vraćeno na predlog od " + Dat(dan) + " (uklonjeno izmena: " + brisu.Count + ")";
            rez.Pre.Opis = rez.Opis;
            return rez;
        }

        // ---------- Promena tipa dana (OP_065) ----------

        internal const string RadnjaPromena = "PROMENA";

        // Promena tipa dana (desni klik „Promeni u →“): dani jednog radnika dobijaju pravilo dana (tip, vreme), Status P i ulogu P / R;
        // pozicija u ciklusu (TurnusID, StavkaRB) ostaje. Ručni red generator, dopuna, preračun i usklađivanje odsustava ne prepisuju.
        //  blok = jedno pravilo od više dana (npr. kod kuće 10 dana) na uzastopnim danima: vreme samo prvog dana (kao u turnusu).
        //  napomena = null: postojeća ostaje. Odsustvo se ponovo računa za novi sadržaj; smene (OP_Smena) se usklađuju; Ctrl+Z vraća snimak.
        internal static RezultatIzmenePlana PromeniTip(int deSifra, IList<DateTime> dani, int praviloId, char? varijanta, bool blok, char uloga, string napomena, DateTime sada)
        {
            return UTransakciji((c, tx) => PromeniTip(c, tx, deSifra, dani, praviloId, varijanta, blok, uloga, napomena, sada));
        }

        internal static RezultatIzmenePlana PromeniTip(SqlConnection c, SqlTransaction tx, int deSifra, IList<DateTime> dani, int praviloId, char? varijanta, bool blok,
                                                       char uloga, string napomena, DateTime sada)
        {
            if (dani == null || dani.Count == 0) throw new InvalidOperationException("Izaberite dan.");
            if (uloga != TurnusPlan.UlogaPlaner && uloga != TurnusPlan.UlogaRadnik) throw new InvalidOperationException("Promenu traži planer ili radnik.");
            Pripremi(c, tx, deSifra);
            PraviloDana p;
            if (!TurnusiRepo.PravilaDanaPoId(c, tx).TryGetValue(praviloId, out p) || !p.Aktivan)
                throw new InvalidOperationException("Pravilo dana ne postoji ili nije aktivno (osvežite prikaz).");
            if (p.Izbor && !varijanta.HasValue) throw new InvalidOperationException("Za „" + p.Naziv + "“ izaberite dnevnu ili noćnu.");
            List<DateTime> lista = dani.Select(d => d.Date).Distinct().OrderBy(d => d).ToList();
            // OP_066: turnus sa blokom „kod kuće“ – „Promeni u → Kod kuće“ postavlja pun blok meseca od izabranog dana (ne drugi blok u mesecu).
            {
                RadnikIzmene rk = Radnik(c, tx, deSifra);
                TurnusDef tk;
                if (p.Tip == 'K' && rk.TurnusID.HasValue && Turnusi(c, tx).TryGetValue(rk.TurnusID.Value, out tk) && tk.JeKodKuce)
                    using (IzmenaPlana.Podrazumevani(napomena))
                        return PomeriKodKuce(c, tx, deSifra, lista[0], true, uloga, sada);
            }
            KodKucePre kk = KodKuceSnimak(c, tx, sada.Date, deSifra);
            if (blok && lista.Where((d, i) => i > 0 && d != lista[i - 1].AddDays(1)).Any())
                throw new InvalidOperationException("Pravilo od više dana se upisuje na uzastopne dane.");
            var rez = new RezultatIzmenePlana { Pre = Snimi(c, tx, new[] { deSifra }, lista[0]) };
            RadnikIzmene r = Radnik(c, tx, deSifra);
            string nap = string.IsNullOrWhiteSpace(napomena) ? null : napomena.Trim();
            if (nap != null && nap.Length > 500) nap = nap.Substring(0, 500);
            List<OdsustvoRadnika> ods;
            Odsustva(c, tx, new[] { deSifra }, lista[0].AddDays(-1), lista[lista.Count - 1].AddDays(2)).TryGetValue(deSifra, out ods);
            DateTime ist;
            DateTime? istek = IstekLekarskih(c, tx, new[] { deSifra }).TryGetValue(deSifra, out ist) ? ist : (DateTime?)null;
            int odsutnih = 0;
            for (int i = 0; i < lista.Count; i++)
            {
                DateTime dan = lista[i];
                DanPlana e = DanRadnika(c, tx, deSifra, dan);
                if (e == null) throw new InvalidOperationException(r.Naziv + ": dan " + Dat(dan) + " nema plan – prvo „Generiši“ ili izaberite kraći period.");
                ProveriMenjiv(dan, e, sada, r.Naziv);
                GenerisanDan g = p.Izbor ? TurnusPlan.Varijanta(p, varijanta.Value, e.StavkaRB, dan)
                                         : new GenerisanDan { StavkaRB = e.StavkaRB, PraviloDanID = p.ID, Tip = p.Tip };
                if (!p.Izbor && (!blok || i == 0)) TurnusPlan.PostaviVreme(g, p, dan);
                if (TurnusPlan.SmenaPocela(dan, g.Od, sada))
                    throw new InvalidOperationException(r.Naziv + ": smena " + Dat(dan) + " " + g.Od.Value.ToString("HH:mm") + " bi već počela – izaberite drugi dan ili pravilo.");
                g.Odsustvo = TurnusPlan.Blokira(ods, istek, dan, g.Od, g.Do, g.Tip);
                if (g.Odsustvo != null) odsutnih++;
                Istorija(c, tx, e.ID, RadnjaPromena, uloga);
                Izvrsi(c, tx,
                    "UPDATE planiranje.OP_TurnusPlanDan SET PraviloDanID = @p, Varijanta = @v, Tip = @tip, [Od] = @od, [Do] = @do, Status = 'P', PromenioUloga = @u, " +
                    "Izmenio = @k, DatumIzmene = GETDATE(), Napomena = CASE WHEN @n IS NULL THEN Napomena ELSE @n END, Odsustvo = @o WHERE ID = @id",
                    "@p", p.ID, "@v", p.Izbor ? (object)varijanta.Value.ToString() : null, "@tip", g.Tip.ToString(), "@od", (object)g.Od, "@do", (object)g.Do,
                    "@u", uloga.ToString(), "@k", PlaniranjeDb.Korisnik, "@n", (object)nap, "@o", (object)g.Odsustvo, "@id", e.ID);
                UpisiSmenuIzPlana(c, tx, deSifra, dan);
            }
            string tip = p.Izbor ? (TurnusPlan.Varijanta(p, varijanta.Value, 0, lista[0]).Tip == 'N' ? "noćna" : "dnevna") + " (" + p.Naziv + ")" : p.Naziv;
            bool niz = (lista[lista.Count - 1] - lista[0]).Days == lista.Count - 1;
            rez.Opis = r.Naziv + ": " + (lista.Count == 1 ? Dat(lista[0])
                                       : niz ? Dat(lista[0]) + "–" + Dat(lista[lista.Count - 1]) + " (" + lista.Count + " dana)"
                                       : string.Join(", ", lista.Take(6).Select(Dat).ToArray()) + (lista.Count > 6 ? " … (" + lista.Count + " dana)" : "")) +
                       " → " + tip + " (traži " + TurnusPlan.NazivUloge(uloga) + ")" + (odsutnih > 0 ? "; dana sa odsustvom: " + odsutnih : "");
            ProveriKodKuce(c, tx, kk, sada.Date);
            rez.Pre.Opis = rez.Opis;
            return rez;
        }

        // Promena turnusa na Osoblju (u transakciji čuvanja): red izmene od prvog dana koji se sme menjati, dan ciklusa kao do sada
        // (datum početka stanice + TurnusPomak, po modulu novog ciklusa), pa preračun G redova. Bez plana stanice ili pomaka – ništa.
        internal static void TurnusPromenjenNaOsoblju(SqlConnection c, SqlTransaction tx, int deSifra, int turnusId, DateTime sada)
        {
            if (!ImaPlan(c, tx) || !ImaPromene(c, tx)) return;
            RadnikIzmene r = Radnik(c, tx, deSifra);
            if (!r.StanicaID.HasValue || !r.DatumPocetka.HasValue || !r.Pomak.HasValue) return;
            TurnusDef t;
            if (!Turnusi(c, tx).TryGetValue(turnusId, out t)) return;
            if (t.Ciklus <= 0)
            {
                // 017: turnus „Na poziv“ nema plan smena – budući dani generatora (G, P) od sutra se uklanjaju; ručni i zaključani ostaju.
                if (!t.Vrsta.JeNaPoziv) return;
                Db.Lock(c, tx, "OP_Osoba_" + deSifra);
                // Red izmene od sutra (pomak 0): ranija izmena turnusa inače ostaje važeća za dane bez plana (pogled OP_vTurnusZaposlenogDan, generator).
                UpisiPromenu(c, tx, deSifra, sada.Date.AddDays(1), t.ID, 0, "Promena turnusa na Osoblju: " + t.Naziv + " (Na poziv)", TurnusPlan.UlogaPlaner, RadnjaTurnus);
                Preracunaj(c, tx, deSifra, sada.Date.AddDays(1), sada, new RezultatIzmenePlana());
                return;
            }
            Db.Lock(c, tx, "OP_Osoba_" + deSifra);
            // OP_066: promena turnusa na Osoblju važi od sutra – današnji dan se menja samo uz razlog (forma Turnusi), a prošli nikad.
            DateTime x = sada.Date.AddDays(1);
            int pomak = TurnusPlan.DanCiklusa(r.DatumPocetka.Value, r.Pomak.Value, x, t.Ciklus);
            UpisiPromenu(c, tx, deSifra, x, t.ID, pomak, "Promena turnusa na Osoblju: " + t.Naziv, TurnusPlan.UlogaPlaner, RadnjaTurnus);
            Preracunaj(c, tx, deSifra, x, sada, new RezultatIzmenePlana());
            PreslikajNaPar(c, tx, deSifra, x, sada);   // 017
        }

        // Izmene turnusa radnika (tooltip na tabu Generisanje).
        internal static DataTable IstorijaPromena(int deSifra)
        {
            using (var c = Db.Open())
                return !ImaPromene(c, null) ? new DataTable()
                    : Db.Table(c, null,
                        "SELECT Promenjeno, Promenio, Uloga, Radnja, OdDatuma, TurnusID, Pomak, Razlog FROM planiranje.OP_TurnusPomakPromenaIstorija WHERE DeSifra = @d ORDER BY Promenjeno DESC, ID DESC",
                        "@d", deSifra);
        }
    }
}
