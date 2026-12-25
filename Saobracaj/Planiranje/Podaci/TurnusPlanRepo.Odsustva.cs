using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Text;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // Ručni dan plana (planer / radnik / potvrđen / otkazan) koji bi unos odsustva označio kao odsustvo – traži potvrdu.
    internal sealed class RucniDanOdsustva
    {
        internal int PlanID;
        internal DateTime Datum;
        internal string Tekst;          // sadržaj dana („D 07–19“)
        internal string Opis;           // „planer“, „potvrđeno“ …
        internal string NovaOznaka;     // GO/SD/LP/BO/OS/IL ili null (oznaka se skida)
    }

    // Rezultat unosa, izmene ili brisanja odsustva.
    internal sealed class RezultatOdsustva
    {
        internal int? ID;                                               // ID reda OP_Odsustvo
        internal bool CekaPotvrdu;                                      // ništa nije upisano: ručni dani iz liste traže potvrdu
        internal List<RucniDanOdsustva> Rucni = new List<RucniDanOdsustva>();
        internal int Preracunato;                                       // redovi generatora (G) preračunati od danas
        internal int OznacenoRucnih, SkinutoRucnih;                     // ručni dani označeni (posle potvrde) / vraćeni na svoj sadržaj
        internal List<string> RucneSmene = new List<string>();          // ručna smena (OP_Smena RUCNO) na dan odsustva – sukob, ne dira se
        internal string Opis;
    }

    // Odsustva u planu turnusa (KP-26-12-10-Turnusi odsustva, OP_064).
    //  Izvor: planiranje.OP_vOdsustvoPlan = OP_Odsustvo (ručni unos, menja se ovde) + dbo.Bolovanje i dbo.DopustStavke (kadrovska, samo čitanje).
    //  Dan odsustva zadržava sadržaj turnusa (ciklus teče dalje), dobija OP_TurnusPlanDan.Odsustvo i nema smenu u OP_Smena.
    //  Unos / izmena / brisanje odmah preračunava plan radnika od danas: redovi generatora (G, P) se prepisuju, a ručni (P/R/V/X)
    //  dobijaju oznaku samo posle potvrde (vraća se lista); prošli dani plana se ne menjaju.
    internal static partial class TurnusPlanRepo
    {
        internal const string RadnjaOdsustvo = "ODSUSTVO";
        internal const string PorukaSemaOdsustva = "Odsustva u planu turnusa traže skriptu OP_064_Turnus_odsustva.sql.";

        internal static bool ImaOdsustva(SqlConnection c, SqlTransaction tx)
        {
            DataRow r = Db.Table(c, tx,
                "SELECT OBJECT_ID(N'planiranje.OP_vOdsustvoPlan', N'V') AS v, COL_LENGTH('planiranje.OP_Odsustvo', 'OdVreme') AS o, " +
                "OBJECT_ID(N'planiranje.OP_OdsustvoIstorija', N'U') AS i, COL_LENGTH('planiranje.OP_TurnusPlanDan', 'Odsustvo') AS p").Rows[0];
            return !r.IsNull("v") && !r.IsNull("o") && !r.IsNull("i") && !r.IsNull("p");
        }

        internal static bool ImaOdsustva()
        {
            using (var c = Db.Open()) return ImaOdsustva(c, null);
        }

        private static string Lista(IEnumerable<int> radnici)
        {
            return string.Join(",", radnici.Distinct().Select(x => x.ToString(CultureInfo.InvariantCulture)).ToArray());
        }

        private static OdsustvoRadnika Odsustvo(DataRow r)
        {
            return new OdsustvoRadnika
            {
                Izvor = Convert.ToString(r["Izvor"]), IzvorID = Convert.ToInt32(r["IzvorID"]), DeSifra = Convert.ToInt32(r["DeSifra"]),
                Kod = Convert.ToString(r["Kod"]).Trim(), Od = Convert.ToDateTime(r["Od"]).Date, Do = Convert.ToDateTime(r["Do"]).Date,
                OdVreme = r.IsNull("OdVreme") ? (TimeSpan?)null : (TimeSpan)r["OdVreme"], DoVreme = r.IsNull("DoVreme") ? (TimeSpan?)null : (TimeSpan)r["DoVreme"],
                Napomena = r.IsNull("Napomena") ? null : Convert.ToString(r["Napomena"]), Izmenljiv = Convert.ToBoolean(r["Izmenljiv"]),
                RazlogID = r.IsNull("RazlogID") ? (int?)null : Convert.ToInt32(r["RazlogID"]),
                Potvrdjeno = !r.Table.Columns.Contains("Potvrdjeno") || r.IsNull("Potvrdjeno") || Convert.ToBoolean(r["Potvrdjeno"]),
                DatumZahteva = !r.Table.Columns.Contains("DatumZahteva") || r.IsNull("DatumZahteva") ? (DateTime?)null : Convert.ToDateTime(r["DatumZahteva"])
            };
        }

        // Kolone pogleda odsustava (OP_065 dodaje Potvrdjeno i DatumZahteva; pre nje sva odsustva važe).
        private static string KoloneOdsustva(SqlConnection c, SqlTransaction tx)
        {
            bool potvrda = !Db.Table(c, tx, "SELECT COL_LENGTH('planiranje.OP_vOdsustvoPlan', 'Potvrdjeno') AS p").Rows[0].IsNull("p");
            return "Izvor, IzvorID, DeSifra, Kod, [Od], [Do], OdVreme, DoVreme, Napomena, Izmenljiv, RazlogID" +
                   (potvrda ? ", Potvrdjeno, DatumZahteva " : ", CAST(1 AS bit) AS Potvrdjeno, CAST(NULL AS datetime) AS DatumZahteva ");
        }

        // Odsustva radnika koja dodiruju [od, doIskljucivo), po radniku. Bez OP_064 – prazno.
        internal static Dictionary<int, List<OdsustvoRadnika>> Odsustva(SqlConnection c, SqlTransaction tx, IList<int> radnici, DateTime od, DateTime doIskljucivo)
        {
            var d = new Dictionary<int, List<OdsustvoRadnika>>();
            if (radnici == null || radnici.Count == 0 || !ImaOdsustva(c, tx)) return d;
            string kolone = KoloneOdsustva(c, tx);
            foreach (var deo in radnici.Distinct().Select((x, i) => new { x, i }).GroupBy(z => z.i / 200))
                foreach (DataRow r in Db.Table(c, tx,
                    "SELECT " + kolone + "FROM planiranje.OP_vOdsustvoPlan " +
                    "WHERE DeSifra IN (" + Lista(deo.Select(z => z.x)) + ") AND [Do] >= @od AND [Od] < @do",
                    "@od", od.Date, "@do", doIskljucivo.Date).Rows)
                {
                    OdsustvoRadnika o = Odsustvo(r);
                    List<OdsustvoRadnika> l;
                    if (!d.TryGetValue(o.DeSifra, out l)) d[o.DeSifra] = l = new List<OdsustvoRadnika>();
                    l.Add(o);
                }
            return d;
        }

        // Datum isteka najnovijeg lekarskog pregleda (dbo.ZdravPreg: datum + ZpObdobjPreglM meseci; bez roka nema isteka) – isto kao OsobljeRepo.IstekLekarskih.
        internal static Dictionary<int, DateTime> IstekLekarskih(SqlConnection c, SqlTransaction tx, IList<int> radnici)
        {
            var d = new Dictionary<int, DateTime>();
            if (radnici == null || radnici.Count == 0) return d;
            if (Db.Table(c, tx, "SELECT OBJECT_ID(N'dbo.ZdravPreg', N'U') AS o").Rows[0].IsNull("o")) return d;
            foreach (var deo in radnici.Distinct().Select((x, i) => new { x, i }).GroupBy(z => z.i / 200))
                foreach (DataRow r in Db.Table(c, tx,
                    "SELECT x.DeSifra, x.Istek FROM (SELECT d.DeSifra, (SELECT TOP 1 CASE WHEN z.ZpObdobjPreglM > 0 THEN CAST(DATEADD(month, z.ZpObdobjPreglM, z.ZpDatPregleda) AS date) END " +
                    "FROM dbo.ZdravPreg z WHERE z.ZpSifDe = d.DeSifra ORDER BY z.ZpDatPregleda DESC, z.ZpStZapisa DESC) AS Istek " +
                    "FROM dbo.Delavci d WHERE d.DeSifra IN (" + Lista(deo.Select(z => z.x)) + ")) x WHERE x.Istek IS NOT NULL").Rows)
                    d[Convert.ToInt32(r["DeSifra"])] = Convert.ToDateTime(r["Istek"]).Date;
            return d;
        }

        // Otisak odsustava radnika od datuma (snimak za poništavanje izmene plana).
        private static string OtisakOdsustava(SqlConnection c, SqlTransaction tx, IList<int> radnici, DateTime od)
        {
            if (!ImaOdsustva(c, tx)) return null;
            var sb = new StringBuilder();
            foreach (OdsustvoRadnika o in Odsustva(c, tx, radnici, od, DateTime.MaxValue.Date).Values.SelectMany(x => x)
                         .OrderBy(x => x.DeSifra).ThenBy(x => x.Izvor).ThenBy(x => x.IzvorID))
                sb.Append(o.DeSifra).Append('|').Append(o.Izvor).Append('|').Append(o.IzvorID).Append('|').Append(o.Kod).Append('|')
                  .Append(o.Od.ToString("yyyyMMdd")).Append('|').Append(o.Do.ToString("yyyyMMdd")).Append('|')
                  .Append(o.OdVreme.HasValue ? o.OdVreme.Value.ToString() : "").Append('|').Append(o.DoVreme.HasValue ? o.DoVreme.Value.ToString() : "").Append('|')
                  .Append(o.Potvrdjeno ? '1' : '0').Append(';');
            return sb.ToString();
        }

        // Panel „Odsustva“ na Osoblju: sva odsustva radnika (najnovija prva).
        internal static List<OdsustvoRadnika> OdsustvaRadnika(int deSifra)
        {
            using (var c = Db.Open())
            {
                if (!ImaOdsustva(c, null)) return new List<OdsustvoRadnika>();
                return Db.Table(c, null,
                    "SELECT " + KoloneOdsustva(c, null) + "FROM planiranje.OP_vOdsustvoPlan " +
                    "WHERE DeSifra = @d ORDER BY [Od] DESC, IzvorID DESC", "@d", deSifra).Rows.Cast<DataRow>().Select(Odsustvo).ToList();
            }
        }

        // ---------- Usklađivanje oznaka odsustva (OP_065) ----------

        // Usklađivanje plana sa evidencijom odsustava od danas (otvaranje Turnusa / Osoblja, pokretanje aplikacije, dugme „Osveži odsustva“):
        // za svaki dan plana od danas oznaka mora biti ono što daju potvrđena odsustva i istek lekarskog (TurnusPlan.Blokira).
        //  - red generatora (G, P, smena nije počela): menja se samo oznaka (sadržaj turnusa ostaje), istorija ODSUSTVO, smena u OP_Smena se usklađuje;
        //  - ručni red (P / R uloga, potvrđen, otkazan, počela smena): ne dira se, samo se navodi u rezultatu.
        // Prvo se samo računa (bez transakcije); upis samo kada ima šta da se menja. stanicaId = null: sve stanice sa planom.
        internal sealed class RezultatUskladjivanja
        {
            internal readonly List<string> Promenjeno = new List<string>();     // „OBRADOVIĆ STEFAN čet 11.12.: Slobodan“
            internal readonly List<string> Rucni = new List<string>();          // ručni dani koji se ne slažu (ne diraju se)
            internal int SmenaObrisano, SmenaUpisano;
            internal string Opis
            {
                get
                {
                    var sb = new StringBuilder();
                    sb.Append(Promenjeno.Count == 0 ? "Oznake odsustva u planu su usklađene (nema promena)." :
                              "Usklađeno " + Promenjeno.Count + " " + TurnusStavke.Mnozina(Promenjeno.Count, "dan", "dana", "dana") + " plana sa odsustvima:\n  " +
                              string.Join("\n  ", Promenjeno.Take(25).ToArray()) + (Promenjeno.Count > 25 ? "\n  … i još " + (Promenjeno.Count - 25) : ""));
                    if (SmenaObrisano + SmenaUpisano > 0) sb.Append("\nSmene (OP_Smena): uklonjeno " + SmenaObrisano + ", upisano " + SmenaUpisano + ".");
                    if (Rucni.Count > 0)
                        sb.Append("\n\nRučno menjani dani se ne diraju (odlučite sami):\n  " + string.Join("\n  ", Rucni.Take(25).ToArray()) +
                                  (Rucni.Count > 25 ? "\n  … i još " + (Rucni.Count - 25) : ""));
                    return sb.ToString();
                }
            }
        }

        internal static RezultatUskladjivanja UskladiOdsustva(DateTime sada, int? stanicaId = null)
        {
            using (var c = Db.Open())
            {
                if (!ImaPlan(c, null)) return new RezultatUskladjivanja();
                // Brza provera bez transakcije: ako nema razlika, ništa se ne zaključava.
                RezultatUskladjivanja proba = UskladiOdsustva(c, null, sada, stanicaId, false);
                if (proba.Promenjeno.Count == 0) return proba;
                using (var tx = c.BeginTransaction())
                {
                    try
                    {
                        RezultatUskladjivanja r = UskladiOdsustva(c, tx, sada, stanicaId, true);
                        tx.Commit();
                        return r;
                    }
                    catch { tx.Rollback(); throw; }
                }
            }
        }

        // OP_068: posle promene slave radnika (forma Krsne slave) – samo ti radnici i samo dani od sutra; ostalo kao UskladiOdsustva.
        internal static RezultatUskladjivanja UskladiPosleSlave(IList<int> radnici, DateTime sada)
        {
            if (radnici == null || radnici.Count == 0) return new RezultatUskladjivanja();
            using (var c = Db.Open())
            {
                if (!ImaPlan(c, null)) return new RezultatUskladjivanja();
                RezultatUskladjivanja proba = UskladiOdsustva(c, null, sada, null, false, radnici, sada.Date.AddDays(1));
                if (proba.Promenjeno.Count == 0) return proba;
                using (var tx = c.BeginTransaction())
                {
                    try
                    {
                        RezultatUskladjivanja r = UskladiOdsustva(c, tx, sada, null, true, radnici, sada.Date.AddDays(1));
                        tx.Commit();
                        return r;
                    }
                    catch { tx.Rollback(); throw; }
                }
            }
        }

        // samoRadnici / odDana (OP_068): ograničenje na radnike i dane od datuma (slava: od sutra); null = svi radnici, od danas.
        internal static RezultatUskladjivanja UskladiOdsustva(SqlConnection c, SqlTransaction tx, DateTime sada, int? stanicaId, bool upisi,
                                                             IList<int> samoRadnici = null, DateTime? odDana = null)
        {
            var rez = new RezultatUskladjivanja();
            DateTime danas = sada.Date;
            DateTime pocetak = odDana.HasValue && odDana.Value.Date > danas ? odDana.Value.Date : danas;
            string filterRadnika = samoRadnici == null ? "" : samoRadnici.Count == 0 ? " AND 1 = 0" : " AND pd.DeSifra IN (" + Lista(samoRadnici) + ")";
            if (upisi)
                // OP_077: stanicaId = ključ grupe (−OJ za grupu po OJ); zaključavaju se sve grupe (ili ta jedna) istim ključem kao generisanje.
                foreach (DataRow s in Db.Table(c, tx, "SELECT Vrsta, MaticnaStanicaID FROM planiranje.OP_TurnusStanica" +
                                                      (stanicaId.HasValue ? " WHERE MaticnaStanicaID = @s AND Vrsta = @v" : ""),
                                               "@s", stanicaId.HasValue ? (object)GrupaTurnusa.Stanica(stanicaId.Value) : DBNull.Value,
                                               "@v", stanicaId.HasValue ? GrupaTurnusa.Vrsta(stanicaId.Value).ToString() : "M").Rows)
                    Db.Lock(c, tx, "OP_TurnusPlan_" + GrupaTurnusa.Kljuc(Convert.ToString(s["Vrsta"]).Trim() == "O" ? GrupaTurnusa.OJ : GrupaTurnusa.Maticna,
                                                                         Convert.ToInt32(s["MaticnaStanicaID"])));
            string uslovSt = !stanicaId.HasValue ? "" : GrupaTurnusa.Vrsta(stanicaId.Value) == GrupaTurnusa.OJ
                ? " AND ISNULL(pd.OJStanicaID, (SELECT oj.OJStanicaID FROM planiranje.OP_OsobljePlan oj WHERE oj.DeSifra = pd.DeSifra)) = @s"
                : " AND pd.MaticnaStanicaID = @s";
            List<DanPlana> dani = Dani(c, tx, "pd.Datum >= @od" + uslovSt + filterRadnika, "@od", pocetak,
                                       "@s", stanicaId.HasValue ? (object)GrupaTurnusa.Stanica(stanicaId.Value) : DBNull.Value);
            if (dani.Count == 0) return rez;
            List<int> radnici = dani.Select(x => x.DeSifra).Distinct().ToList();
            Dictionary<int, List<OdsustvoRadnika>> odsustva = Odsustva(c, tx, radnici, danas.AddDays(-1), dani.Max(x => x.Datum).AddDays(2));
            Dictionary<int, DateTime> istek = IstekLekarskih(c, tx, radnici);
            Dictionary<int, string> imena = Db.Table(c, tx, "SELECT DeSifra, RTRIM(DePriimek) + N' ' + RTRIM(DeIme) AS Naziv FROM dbo.Delavci WHERE DeSifra IN (" + Lista(radnici) + ")")
                .Rows.Cast<DataRow>().ToDictionary(r => Convert.ToInt32(r["DeSifra"]), r => Convert.ToString(r["Naziv"]));
            var izmene = new PromenePlana();
            List<PromenePlana.Stavka> zaUpis = new List<PromenePlana.Stavka>();
            foreach (DanPlana e in dani.OrderBy(x => x.DeSifra).ThenBy(x => x.Datum))
            {
                if (e.Status == TurnusPlan.Otkazano) continue;
                List<OdsustvoRadnika> lo;
                odsustva.TryGetValue(e.DeSifra, out lo);
                DateTime ist;
                string nova = TurnusPlan.Blokira(lo, istek.TryGetValue(e.DeSifra, out ist) ? ist : (DateTime?)null, e.Datum, e.Od, e.Do, e.Tip);
                if (nova == e.Odsustvo) continue;
                // OP_068: dan slave se u planu menja samo od sutra (današnji dan ostaje kakav je, navodi se kao ručni).
                bool slavaDanas = e.Datum == danas && (nova == TurnusPlan.Slava || e.Odsustvo == TurnusPlan.Slava);
                string ime;
                string opis = (imena.TryGetValue(e.DeSifra, out ime) ? ime : e.DeSifra.ToString()) + " " + e.Datum.ToString("ddd dd.MM.", SrpskiIzmena) + ": " +
                              (nova == null ? "bez odsustva (" + TurnusPlan.Tekst(e.Tip, e.PraviloTip, e.Varijanta, e.Status, e.Od, e.Do) + ")" : TurnusPlan.NazivOdsustva(nova)) +
                              (e.Odsustvo == null ? "" : ", bilo " + TurnusPlan.NazivOdsustva(e.Odsustvo));
                // Oznaka odsustva iz evidencije sme i na današnji dan (dok smena nije počela i nije potvrđen); razlog u istoriji je odsustvo.
                if (slavaDanas) { rez.Rucni.Add(opis + " – danas (slava se usklađuje od sutra)"); continue; }
                if (!Prepisiv(e, danas, sada, true) || !TurnusPlan.NijePocela(e.Datum, e.Od, sada))
                {
                    rez.Rucni.Add(opis + " – " + (e.Zakljucan ? "zaključan odobrenim zahtevom #" + e.ZakljucanZahtevID   // 015: ostaje kakav je
                                                  : e.Status != TurnusPlan.Planirano ? TurnusPlan.NazivStatusa(e.Status) : TurnusPlan.NazivUloge(e.Uloga)));
                    continue;
                }
                rez.Promenjeno.Add(opis);
                zaUpis.Add(new PromenePlana.Stavka { Postojeci = e, DeSifra = e.DeSifra, Datum = e.Datum, TurnusID = e.TurnusID,
                    Gen = new GenerisanDan { StavkaRB = e.StavkaRB, PraviloDanID = e.PraviloDanID, Tip = e.Tip, Od = e.Od, Do = e.Do, Odsustvo = nova } });
            }
            if (!upisi || zaUpis.Count == 0) return rez;
            Dictionary<Tuple<int, DateTime>, SmenaRed> smene = SmenePlana(c, tx, zaUpis.Select(x => x.DeSifra).Distinct().ToList(),
                                                                         zaUpis.Min(x => x.Datum), zaUpis.Max(x => x.Datum).AddDays(1));
            foreach (var x in zaUpis)
            {
                using (IzmenaPlana.Podrazumevani("Odsustvo iz evidencije: " + (x.Gen.Odsustvo == null ? "uklonjeno" : TurnusPlan.NazivOdsustva(x.Gen.Odsustvo))))
                    Istorija(c, tx, x.Postojeci.ID, RadnjaOdsustvo, TurnusPlan.UlogaGenerator);
                int n;
                using (var cmd = Db.Command(c, tx,
                    "UPDATE planiranje.OP_TurnusPlanDan SET Odsustvo = @o, Izmenio = @k, DatumIzmene = GETDATE() WHERE ID = @id AND PromenioUloga = 'G' AND Status = 'P'",
                    "@o", (object)x.Gen.Odsustvo, "@k", PlaniranjeDb.Korisnik, "@id", x.Postojeci.ID))
                    n = cmd.ExecuteNonQuery();
                if (n == 1) UskladiSmenu(c, tx, izmene, smene, x.Postojeci.ID, x.DeSifra, x.Datum, x.Gen.Tip, x.Gen.Od, x.Gen.Do, TurnusPlan.Planirano, x.Gen.Odsustvo);
            }
            rez.SmenaObrisano = izmene.SmenaObrisano;
            rez.SmenaUpisano = izmene.SmenaUpisano;
            return rez;
        }

        // Tiho usklađivanje (otvaranje forme, pokretanje): greške samo u log.
        internal static void UskladiOdsustvaTiho(DateTime sada, Action<string> log)
        {
            try
            {
                RezultatUskladjivanja r = UskladiOdsustva(sada);
                if (log != null && r.Promenjeno.Count > 0) log("Turnus plan, odsustva: usklađeno " + r.Promenjeno.Count + " dana (" + string.Join("; ", r.Promenjeno.Take(10).ToArray()) + ")");
            }
            catch (Exception ex)
            {
                if (log != null) log("Turnus plan, usklađivanje odsustava: " + ex.Message);
            }
        }

        // ---------- Unos, izmena, brisanje ----------

        // Unos (id = null) ili izmena ručnog odsustva. potvrdjeno = false: ako bi odsustvo zahvatilo ručne dane plana, ništa se ne upisuje i
        // vraća se njihova lista (CekaPotvrdu); posle potvrde ponoviti sa true.
        internal static RezultatOdsustva SacuvajOdsustvo(int? id, int deSifra, string kod, DateTime od, DateTime @do, TimeSpan? odVreme, TimeSpan? doVreme,
                                                         string napomena, int? razlogId, int? odobrio, bool potvrdjeno, char uloga, DateTime sada)
        {
            return UTransakcijiOdsustva((c, tx) => SacuvajOdsustvo(c, tx, id, deSifra, kod, od, @do, odVreme, doVreme, napomena, razlogId, odobrio, potvrdjeno, uloga, sada));
        }

        internal static RezultatOdsustva ObrisiOdsustvo(int id, char uloga, DateTime sada)
        {
            return UTransakcijiOdsustva((c, tx) => ObrisiOdsustvo(c, tx, id, uloga, sada));
        }

        private static RezultatOdsustva UTransakcijiOdsustva(Func<SqlConnection, SqlTransaction, RezultatOdsustva> radnja)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    RezultatOdsustva r = radnja(c, tx);
                    if (r.CekaPotvrdu) tx.Rollback(); else tx.Commit();
                    return r;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        internal static RezultatOdsustva SacuvajOdsustvo(SqlConnection c, SqlTransaction tx, int? id, int deSifra, string kod, DateTime od, DateTime @do,
                                                         TimeSpan? odVreme, TimeSpan? doVreme, string napomena, int? razlogId, int? odobrio, bool potvrdjeno,
                                                         char uloga, DateTime sada, int? zahtevId = null)
        {
            if (!ImaOdsustva(c, tx)) throw new InvalidOperationException(PorukaSemaOdsustva);
            Db.Lock(c, tx, "OP_Osoba_" + deSifra);
            od = od.Date; @do = @do.Date;
            using (IzmenaPlana.Podrazumevani("Odsustvo: " + TurnusPlan.NazivOdsustva(kod) + " " + od.ToString("dd.MM.") + (@do != od ? "–" + @do.ToString("dd.MM.") : "")))
                return SacuvajOdsustvoU(c, tx, id, deSifra, kod, od, @do, odVreme, doVreme, napomena, razlogId, odobrio, potvrdjeno, uloga, sada, zahtevId);
        }

        private static RezultatOdsustva SacuvajOdsustvoU(SqlConnection c, SqlTransaction tx, int? id, int deSifra, string kod, DateTime od, DateTime @do,
                                                         TimeSpan? odVreme, TimeSpan? doVreme, string napomena, int? razlogId, int? odobrio, bool potvrdjeno,
                                                         char uloga, DateTime sada, int? zahtevId)
        {
            if (odVreme.HasValue) odVreme = new TimeSpan(odVreme.Value.Hours, odVreme.Value.Minutes, 0);
            if (doVreme.HasValue) doVreme = new TimeSpan(doVreme.Value.Hours, doVreme.Value.Minutes, 0);
            string nap = string.IsNullOrWhiteSpace(napomena) ? null : napomena.Trim();
            if (nap != null && nap.Length > 600) nap = nap.Substring(0, 600);

            List<OdsustvoRadnika> sva;
            Odsustva(c, tx, new[] { deSifra }, new DateTime(1900, 1, 1), DateTime.MaxValue.Date).TryGetValue(deSifra, out sva);
            sva = sva ?? new List<OdsustvoRadnika>();
            // Mobile 010: odobren zahtev koji se upisuje kao ručno odsustvo nije preklapanje sam sa sobom (pogled ga skriva čim red postoji).
            if (zahtevId.HasValue) sva = sva.Where(o => !(o.Izvor == "ZAHTEV" && o.IzvorID == zahtevId.Value)).ToList();
            OdsustvoRadnika staro = null;
            if (id.HasValue)
            {
                staro = sva.FirstOrDefault(o => o.Izvor == "PLANIRANJE" && o.IzvorID == id.Value);
                if (staro == null) throw new InvalidOperationException("Odsustvo više ne postoji ili nije iz planiranja (kadrovska evidencija se ovde ne menja).");
            }
            // 011: veza sa zahtevom („Zahtev #N“ u napomeni). Mimo odluke o zahtevu (zahtevId = null) vezanom redu se ne menjaju vrsta ni datumi,
            // a napomena mora da zadrži „Zahtev #N“ na početku (planer sme samo da dopiše tekst iza); nov red ne sme da glumi vezu.
            int? vezaStara = staro == null ? null : ZahtevIzNapomene(staro.Napomena);
            if (!zahtevId.HasValue)
            {
                if (vezaStara.HasValue)
                {
                    if (kod != staro.Kod || od != staro.Od || @do != staro.Do || odVreme != staro.OdVreme || doVreme != staro.DoVreme)
                        throw new InvalidOperationException(PorukaVezanogOdsustva(vezaStara.Value));
                    if (!NapomenaCuvaVezu(vezaStara.Value, nap))
                        throw new InvalidOperationException("Napomena mora da počinje sa „" + NapomenaZahteva(vezaStara.Value) + "“ (veza sa zahtevom). Tekst se može dopisati iza, " +
                                                            "a „" + NapomenaZahteva(vezaStara.Value) + "“ se ne menja i ne briše.");
                }
                else if (ZahtevIzNapomene(nap).HasValue)
                    throw new InvalidOperationException("Napomena „" + NapomenaZahteva(ZahtevIzNapomene(nap).Value) + "“ je rezervisana za odsustvo iz odobrenog zahteva (veza sa zahtevom). " +
                                                        "Izmenite početak napomene.");
            }
            // Vezan red sme da se preklapa sa DOPUST-om (pogled ga sakriva tek kad ga DOPUST pokrije ceo, OP_079).
            bool vezan = zahtevId.HasValue || vezaStara.HasValue;
            // 015: dan zaključan odobrenim zahtevom (drugim, ne ovim) se ne menja unosom odsustva – poruka zaključavanja ide ispred poruke o preklapanju.
            bool isteGranice = staro != null && kod == staro.Kod && od == staro.Od && @do == staro.Do;
            if (!isteGranice && ImaZakljucavanje(c, tx))
            {
                int? svoj = zahtevId ?? vezaStara;
                DataTable zk = Db.Table(c, tx,
                    "SELECT TOP 1 Datum, Poruka FROM planiranje.OP_vTurnusPlanDanZakljucan WHERE DeSifra = @d AND Datum BETWEEN @od AND @do " +
                    "AND NOT (ZahtevVrsta = 'odsustvo' AND ZahtevID = ISNULL(@z, -1)) ORDER BY Datum",
                    "@d", deSifra, "@od", od, "@do", @do, "@z", (object)svoj);
                if (zk.Rows.Count > 0)
                    throw new InvalidOperationException(Convert.ToDateTime(zk.Rows[0]["Datum"]).ToString("dd.MM.yyyy.") + ": " + Convert.ToString(zk.Rows[0]["Poruka"]));
            }
            string greska = TurnusPlan.ProveriOdsustvo(kod, od, @do, odVreme, doVreme, vezan ? sva.Where(o => o.Izvor != "DOPUST").ToList() : sva, id);
            if (greska != null) throw new InvalidOperationException(greska);

            var novo = new OdsustvoRadnika { Izvor = "PLANIRANJE", IzvorID = id ?? int.MaxValue, DeSifra = deSifra, Kod = kod, Od = od, Do = @do, OdVreme = odVreme, DoVreme = doVreme };
            List<OdsustvoRadnika> posle = sva.Where(o => o != staro).Concat(new[] { novo }).ToList();
            DateTime pocetak = staro == null || od < staro.Od ? od : staro.Od, kraj = staro == null || @do > staro.Do ? @do : staro.Do;

            var rez = new RezultatOdsustva();
            List<Tuple<DanPlana, string>> rucni = RucniDani(c, tx, deSifra, pocetak, kraj, posle, sada);
            foreach (var x in rucni.Where(z => z.Item2 != null))
                rez.Rucni.Add(new RucniDanOdsustva
                {
                    PlanID = x.Item1.ID, Datum = x.Item1.Datum, Tekst = TurnusPlan.Tekst(x.Item1.Tip, x.Item1.PraviloTip, x.Item1.Varijanta, x.Item1.Status, x.Item1.Od, x.Item1.Do),
                    Opis = x.Item1.Status != TurnusPlan.Planirano ? TurnusPlan.NazivStatusa(x.Item1.Status) : TurnusPlan.NazivUloge(x.Item1.Uloga), NovaOznaka = x.Item2
                });
            if (rez.Rucni.Count > 0 && !potvrdjeno) { rez.CekaPotvrdu = true; return rez; }

            // Radnik mora da postoji u planiranju (FK OP_Odsustvo → OP_OsobljePlan).
            Izvrsi(c, tx, "IF NOT EXISTS (SELECT 1 FROM planiranje.OP_OsobljePlan WHERE DeSifra = @d) " +
                          "INSERT planiranje.OP_OsobljePlan (DeSifra, Aktivan, UPlaniranju, Izmenio) VALUES (@d, 0, 0, @k)", "@d", deSifra, "@k", PlaniranjeDb.Korisnik);
            string vrsta = TurnusPlan.VrstaZaKod(kod);
            object razlog = razlogId.HasValue ? (object)razlogId.Value
                : Db.Table(c, tx, "SELECT TOP 1 ID FROM planiranje.OP_RazlogOdsustva WHERE Vrsta = @v AND Aktivan = 1 ORDER BY RB, ID", "@v", vrsta).Rows.Cast<DataRow>()
                    .Select(r => (object)Convert.ToInt32(r["ID"])).FirstOrDefault();
            if (staro == null)
            {
                using (var cmd = Db.Command(c, tx,
                    "INSERT planiranje.OP_Odsustvo (DeSifra, Vrsta, [Od], [Do], OdVreme, DoVreme, Napomena, Kreirao, RazlogID, OdobrioDeSifra, Izmenio, DatumIzmene) " +
                    "VALUES (@d, @v, @od, @do, @ov, @dv, @n, @k, @r, @a, @k, GETDATE()); SELECT CAST(SCOPE_IDENTITY() AS int);",
                    "@d", deSifra, "@v", vrsta, "@od", od, "@do", @do, "@ov", (object)odVreme, "@dv", (object)doVreme, "@n", (object)nap,
                    "@k", PlaniranjeDb.Korisnik, "@r", razlog, "@a", (object)odobrio))
                    rez.ID = Convert.ToInt32(cmd.ExecuteScalar());
                IstorijaOdsustva(c, tx, rez.ID.Value, "UNOS", uloga);
            }
            else
            {
                rez.ID = id;
                IstorijaOdsustva(c, tx, id.Value, "IZMENA", uloga);
                Izvrsi(c, tx,
                    "UPDATE planiranje.OP_Odsustvo SET Vrsta = @v, [Od] = @od, [Do] = @do, OdVreme = @ov, DoVreme = @dv, Napomena = @n, " +
                    "RazlogID = CASE WHEN @r IS NULL THEN RazlogID ELSE @r END, OdobrioDeSifra = CASE WHEN @a IS NULL THEN OdobrioDeSifra ELSE @a END, " +
                    "Izmenio = @k, DatumIzmene = GETDATE() WHERE ID = @id",
                    "@v", vrsta, "@od", od, "@do", @do, "@ov", (object)odVreme, "@dv", (object)doVreme, "@n", (object)nap, "@r", razlog, "@a", (object)odobrio,
                    "@k", PlaniranjeDb.Korisnik, "@id", id.Value);
            }
            PrimeniNaPlan(c, tx, deSifra, pocetak, kraj, rucni, uloga, sada, rez);
            rez.Opis = (staro == null ? "Uneto" : "Izmenjeno") + " odsustvo: " + TurnusPlan.NazivOdsustva(kod) + " " + od.ToString("dd.MM.yyyy.") +
                       (@do != od ? " – " + @do.ToString("dd.MM.yyyy.") : "") + (odVreme.HasValue ? " " + odVreme.Value.ToString(@"hh\:mm") + "–" + doVreme.Value.ToString(@"hh\:mm") : "");
            return rez;
        }

        // Brisanje ručnog odsustva (istorija pre brisanja): dani se vraćaju na predlog turnusa (G), ručni dani gube oznaku i vraćaju svoj sadržaj.
        internal static RezultatOdsustva ObrisiOdsustvo(SqlConnection c, SqlTransaction tx, int id, char uloga, DateTime sada)
        {
            if (!ImaOdsustva(c, tx)) throw new InvalidOperationException(PorukaSemaOdsustva);
            DataTable t = Db.Table(c, tx, "SELECT DeSifra, [Od], [Do], Vrsta, Napomena FROM planiranje.OP_Odsustvo WHERE ID = @id", "@id", id);
            if (t.Rows.Count == 0) throw new InvalidOperationException("Odsustvo više ne postoji (osvežite prikaz).");
            // 011 / 015: red vezan za zahtev briše samo odluka o zahtevu (naknadno odbijanje – procedura OP_OdluciZahtevOdsustva).
            int? veza = t.Rows[0].IsNull("Napomena") ? null : ZahtevIzNapomene(Convert.ToString(t.Rows[0]["Napomena"]));
            if (veza.HasValue) throw new InvalidOperationException(PorukaVezanogOdsustva(veza.Value));
            int deSifra = Convert.ToInt32(t.Rows[0]["DeSifra"]);
            DateTime od = Convert.ToDateTime(t.Rows[0]["Od"]).Date, @do = Convert.ToDateTime(t.Rows[0]["Do"]).Date;
            Db.Lock(c, tx, "OP_Osoba_" + deSifra);
            using (IzmenaPlana.Podrazumevani("Obrisano odsustvo " + od.ToString("dd.MM.") + (@do != od ? "–" + @do.ToString("dd.MM.") : "")))
                return ObrisiOdsustvoU(c, tx, id, deSifra, od, @do, uloga, sada);
        }

        private static RezultatOdsustva ObrisiOdsustvoU(SqlConnection c, SqlTransaction tx, int id, int deSifra, DateTime od, DateTime @do, char uloga, DateTime sada)
        {
            List<OdsustvoRadnika> sva;
            Odsustva(c, tx, new[] { deSifra }, new DateTime(1900, 1, 1), DateTime.MaxValue.Date).TryGetValue(deSifra, out sva);
            List<OdsustvoRadnika> posle = (sva ?? new List<OdsustvoRadnika>()).Where(o => !(o.Izvor == "PLANIRANJE" && o.IzvorID == id)).ToList();
            var rez = new RezultatOdsustva { ID = id };
            List<Tuple<DanPlana, string>> rucni = RucniDani(c, tx, deSifra, od, @do, posle, sada);
            IstorijaOdsustva(c, tx, id, "BRISANJE", uloga);
            Izvrsi(c, tx, "DELETE FROM planiranje.OP_Odsustvo WHERE ID = @id", "@id", id);
            PrimeniNaPlan(c, tx, deSifra, od, @do, rucni, uloga, sada, rez);
            rez.Opis = "Obrisano odsustvo " + od.ToString("dd.MM.yyyy.") + (@do != od ? " – " + @do.ToString("dd.MM.yyyy.") : "");
            return rez;
        }

        private static void IstorijaOdsustva(SqlConnection c, SqlTransaction tx, int id, string radnja, char uloga)
        {
            Izvrsi(c, tx,
                "INSERT planiranje.OP_OdsustvoIstorija (OdsustvoID, DeSifra, Vrsta, [Od], [Do], OdVreme, DoVreme, Napomena, RazlogID, OdobrioDeSifra, Kreirao, Izmenio, DatumIzmene, " +
                "Radnja, Promenio, Promenjeno, Uloga) " +
                "SELECT ID, DeSifra, Vrsta, [Od], [Do], OdVreme, DoVreme, Napomena, RazlogID, OdobrioDeSifra, Kreirao, Izmenio, DatumIzmene, @r, @k, GETDATE(), @u " +
                "FROM planiranje.OP_Odsustvo WHERE ID = @id",
                "@r", radnja, "@k", PlaniranjeDb.Korisnik, "@u", uloga.ToString(), "@id", id);
        }

        // Ručni dani (nisu G/P) radnika u periodu, od prvog dana koji se sme menjati, kojima se oznaka odsustva menja sa novim spiskom odsustava.
        // Item2 = nova oznaka (null = oznaka se skida). Lista sa Item2 != null traži potvrdu.
        private static List<Tuple<DanPlana, string>> RucniDani(SqlConnection c, SqlTransaction tx, int deSifra, DateTime od, DateTime @do,
                                                                 List<OdsustvoRadnika> odsustva, DateTime sada)
        {
            var l = new List<Tuple<DanPlana, string>>();
            DateTime ist;
            DateTime? istek = IstekLekarskih(c, tx, new[] { deSifra }).TryGetValue(deSifra, out ist) ? ist : (DateTime?)null;
            DateTime prvi = od.Date < sada.Date ? sada.Date : od.Date;
            foreach (DanPlana e in Dani(c, tx, "pd.DeSifra = @d AND pd.Datum >= @od AND pd.Datum <= @do", "@d", deSifra, "@od", prvi, "@do", @do.Date).OrderBy(x => x.Datum))
            {
                // 015: unos / izmena / brisanje odsustva koje bi promenilo oznaku zaključanog dana (i dana generatora) se odbija.
                if (e.Zakljucan && TurnusPlan.NijePocela(e.Datum, e.Od, sada) && TurnusPlan.Blokira(odsustva, istek, e.Datum, e.Od, e.Do, e.Tip) != e.Odsustvo)
                    throw new InvalidOperationException(e.Datum.ToString("dd.MM.yyyy.") + ": " + e.ZakljucanPoruka);
                if (e.Uloga == TurnusPlan.UlogaGenerator && e.Status == TurnusPlan.Planirano) continue;
                if (!TurnusPlan.NijePocela(e.Datum, e.Od, sada)) continue;
                string nova = TurnusPlan.Blokira(odsustva, istek, e.Datum, e.Od, e.Do, e.Tip);
                // OP_066: potvrđen dan se ne menja ni odsustvom – prvo „Skini potvrdu“ (Osoblje ili Turnusi).
                if (nova != e.Odsustvo && e.Status == TurnusPlan.Potvrdjeno)
                    throw new InvalidOperationException("Odsustvo obuhvata potvrđen dan " + e.Datum.ToString("dd.MM.yyyy.") + " – " + PotvrdaSmene.PorukaZakljucano);
                if (nova != e.Odsustvo) l.Add(Tuple.Create(e, nova));
            }
            return l;
        }

        // Preračun redova generatora od prvog dana koji se sme menjati (prošli dani ostaju), ručni dani dobijaju / gube oznaku,
        // smene se usklađuju; ručne smene (RUCNO) na danima odsustva se samo javljaju.
        private static void PrimeniNaPlan(SqlConnection c, SqlTransaction tx, int deSifra, DateTime od, DateTime @do, List<Tuple<DanPlana, string>> rucni,
                                          char uloga, DateTime sada, RezultatOdsustva rez)
        {
            if (!ImaPlan(c, tx)) return;
            RadnikIzmene r = Radnik(c, tx, deSifra);
            DateTime prvi = od.Date < sada.Date ? sada.Date : od.Date;
            if (prvi > @do.Date) return;
            if (r.StanicaID.HasValue && r.DatumPocetka.HasValue && r.TurnusID.HasValue)
            {
                var ri = new RezultatIzmenePlana();
                Preracunaj(c, tx, deSifra, prvi, sada, ri);
                rez.Preracunato = ri.Preracunato;
            }
            foreach (var x in rucni)
            {
                Istorija(c, tx, x.Item1.ID, RadnjaOdsustvo, uloga);
                Izvrsi(c, tx, "UPDATE planiranje.OP_TurnusPlanDan SET Odsustvo = @o, Izmenio = @k, DatumIzmene = GETDATE() WHERE ID = @id",
                    "@o", (object)x.Item2, "@k", PlaniranjeDb.Korisnik, "@id", x.Item1.ID);
                UpisiSmenuIzPlana(c, tx, deSifra, x.Item1.Datum);
                if (x.Item2 != null) rez.OznacenoRucnih++; else rez.SkinutoRucnih++;
            }
            foreach (DataRow s in Db.Table(c, tx,
                "SELECT s.Datum, s.Vrsta, s.[Od], s.[Do], pd.Odsustvo FROM planiranje.OP_Smena s JOIN planiranje.OP_TurnusPlanDan pd ON pd.DeSifra = s.DeSifra AND pd.Datum = s.Datum " +
                "WHERE s.DeSifra = @d AND s.Datum >= @od AND s.Datum <= @do AND s.Izvor <> N'TURNUS' AND pd.Odsustvo IS NOT NULL ORDER BY s.Datum",
                "@d", deSifra, "@od", prvi, "@do", @do.Date).Rows)
                rez.RucneSmene.Add(Convert.ToDateTime(s["Datum"]).ToString("ddd dd.MM.", SrpskiIzmena) + " " + Convert.ToString(s["Vrsta"]).ToLowerInvariant() + " " +
                                   Convert.ToDateTime(s["Od"]).ToString("HH:mm") + "–" + Convert.ToDateTime(s["Do"]).ToString("HH:mm") +
                                   " (" + TurnusPlan.NazivOdsustva(Convert.ToString(s["Odsustvo"]).Trim()) + ")");
        }
    }
}
