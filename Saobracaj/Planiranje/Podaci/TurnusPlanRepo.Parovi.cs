using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // Parovi zaposlenih (017, OP_081 – OP_TurnusPar):
    //  - PAR: B dobija istu poziciju u turnusu kao A (izmena turnusa od datuma), a posle svakog generisanja, preračuna i ručne izmene planera
    //    dani i izmene turnusa jednog se preslikavaju na drugog (UskladiPar). Ne diraju se: dan zaključan odobrenim zahtevom kod bilo kog
    //    od dvoje (015 – „par razdvojen“), potvrđen dan (V), prošli i započeti dani, dani van važenja para.
    //  - NASLEDNIK, dežurstvo: A ima prvih N dana dežurstva, B narednih N, pa ukrug (izmene turnusa od datuma za oba, ciklus 2N).
    //  - NASLEDNIK, ostale vrste: B od datuma preuzima turnus i poziciju A (A ostaje kakav jeste – planer ga menja posebno).
    internal static partial class TurnusPlanRepo
    {
        internal const string RadnjaPar = "PAR";

        // Primena novog para na plan (u transakciji upisa para). Vraća opis za poruku.
        internal static string PrimeniPar(SqlConnection c, SqlTransaction tx, ParTurnusa par, VrstaTurnusa vrsta, DateTime sada)
        {
            if (!ImaPlan(c, tx)) throw new InvalidOperationException(PorukaSema);
            if (!ImaPromene(c, tx)) throw new InvalidOperationException(PorukaSemaIzmene);
            DateTime start = par.Od > sada.Date ? par.Od : sada.Date.AddDays(1);
            Dictionary<int, TurnusDef> turnusi = Turnusi(c, tx);
            TurnusDef t;
            if (!turnusi.TryGetValue(par.TurnusID, out t) || t.Ciklus <= 0) throw new InvalidOperationException("Turnus para nema stavke (plan smena) – par nije moguć.");
            RadnikIzmene ra = Radnik(c, tx, par.DeSifraA), rb = Radnik(c, tx, par.DeSifraB);
            var rez = new RezultatIzmenePlana();
            if (par.Vrsta == ParTurnusa.Naslednik && vrsta.JeDezurstvo)
            {
                int n = par.PeriodDana ?? vrsta.TrajanjeDana ?? t.Ciklus / 2;
                int dana = (start - par.Od).Days;
                int pa = TurnusPlan.Mod(dana, t.Ciklus), pb = TurnusPlan.Mod(dana + n, t.Ciklus);
                UpisiPromenu(c, tx, par.DeSifraA, start, t.ID, pa, "Naslednik #" + par.ID + ": dežurstvo prvih " + n + " dana (" + rb.Naziv + " narednih)", TurnusPlan.UlogaPlaner, RadnjaPar);
                UpisiPromenu(c, tx, par.DeSifraB, start, t.ID, pb, "Naslednik #" + par.ID + ": dežurstvo posle " + ra.Naziv + " (" + n + " dana)", TurnusPlan.UlogaPlaner, RadnjaPar);
                Preracunaj(c, tx, par.DeSifraA, start, sada, rez);
                Preracunaj(c, tx, par.DeSifraB, start, sada, rez);
                return "Naslednik (dežurstvo " + n + " dana): " + ra.Naziv + " od " + Dat(par.Od) + ", " + rb.Naziv + " od " + Dat(par.Od.AddDays(n)) + ", ukrug; preračunato dana: " + rez.Preracunato + ".";
            }
            // PAR i NASLEDNIK ostalih vrsta: B dobija turnus i poziciju A na dan početka.
            TurnusDef ta; int ca;
            Pozicija(c, tx, turnusi, ra, start, out ta, out ca);
            if (ta.ID != par.TurnusID)
                throw new InvalidOperationException(ra.Naziv + " " + Dat(start) + " nije na turnusu „" + t.Naziv + "“ (nego „" + ta.Naziv + "“) – prvo mu dodelite turnus para.");
            string opisB = par.Vrsta == ParTurnusa.Par ? "Par #" + par.ID + " sa " + ra.Naziv : "Naslednik #" + par.ID + ": preuzima turnus od " + ra.Naziv;
            UpisiPromenu(c, tx, par.DeSifraB, start, ta.ID, ca, opisB, TurnusPlan.UlogaPlaner, RadnjaPar);
            Preracunaj(c, tx, par.DeSifraB, start, sada, rez);
            if (par.Vrsta == ParTurnusa.Par)
            {
                int n = UskladiPar(c, tx, par, par.DeSifraA, start, sada);
                return "Par: " + rb.Naziv + " od " + Dat(start) + " ima turnus i dane kao " + ra.Naziv + " (preračunato " + rez.Preracunato + ", preslikano " + n + " dana).";
            }
            return "Naslednik: " + rb.Naziv + " od " + Dat(start) + " preuzima turnus „" + ta.Naziv + "“ i poziciju " + ra.Naziv + " (dan ciklusa " + (ca + 1) + "); " +
                   ra.Naziv + " zadržava svoj turnus (planer ga menja posebno).";
        }

        // Posle izmene radnika: ako je u paru PAR, preslikava se na partnera od datuma (bez rekurzije). Vraća broj preslikanih dana.
        internal static int PreslikajNaPar(SqlConnection c, SqlTransaction tx, int deSifra, DateTime od, DateTime sada)
        {
            if (!TurnusVrsteRepo.ImaVrste(c, tx)) return 0;
            int n = 0;
            foreach (ParTurnusa par in TurnusVrsteRepo.Parovi(c, tx, true).Where(p => p.Vrsta == ParTurnusa.Par && p.Sadrzi(deSifra)))
            {
                if (par.Do.HasValue && par.Do.Value < od.Date) continue;
                Db.Lock(c, tx, "OP_Osoba_" + par.Partner(deSifra));
                n += UskladiPar(c, tx, par, deSifra, od, sada);
            }
            return n;
        }

        // Preslikavanje izvor → partner: izmene turnusa od datuma i sadržaj dana plana (uloga, status P/X i napomena izvora).
        internal static int UskladiPar(SqlConnection c, SqlTransaction tx, ParTurnusa par, int izvor, DateTime od, DateTime sada)
        {
            int cilj = par.Partner(izvor);
            DateTime start = od.Date;
            if (start < par.Od) start = par.Od;
            if (start < sada.Date) start = sada.Date;
            DateTime kraj = par.Do.HasValue ? par.Do.Value.AddDays(1) : DateTime.MaxValue.Date;

            // 1. Izmene turnusa od datuma (da i generator partnera daje iste dane).
            Dictionary<int, List<PromenaPomaka>> pr = Promene(c, tx, new[] { izvor, cilj });
            List<PromenaPomaka> pi, pc;
            pr.TryGetValue(izvor, out pi);
            pr.TryGetValue(cilj, out pc);
            pi = (pi ?? new List<PromenaPomaka>()).Where(x => x.OdDatuma >= start && x.OdDatuma < kraj).ToList();
            pc = (pc ?? new List<PromenaPomaka>()).Where(x => x.OdDatuma >= start && x.OdDatuma < kraj).ToList();
            foreach (PromenaPomaka x in pi)
            {
                PromenaPomaka y = pc.FirstOrDefault(z => z.OdDatuma == x.OdDatuma);
                if (y != null && y.TurnusID == x.TurnusID && y.Pomak == x.Pomak) continue;
                UpisiPromenu(c, tx, cilj, x.OdDatuma, x.TurnusID, x.Pomak, "Par #" + par.ID + ": " + (x.Razlog ?? "izmena turnusa"), x.Uloga, RadnjaPar);
            }
            // Izmena partnera koju izvor nema – osim početne izmene para (pozicija na dan početka) dok izvor tog dana nema svoju.
            foreach (PromenaPomaka y in pc.Where(z => !pi.Any(x => x.OdDatuma == z.OdDatuma)))
            {
                if (y.OdDatuma <= start && y.Razlog != null && y.Razlog.StartsWith("Par #" + par.ID, StringComparison.Ordinal))
                {
                    // Početna izmena para prati poziciju izvora na taj dan (pomak ili preračun izvora) – i generator partnera tada daje iste dane.
                    if (y.OdDatuma >= sada.Date) PratiPozicijuIzvora(c, tx, izvor, cilj, y);
                    continue;
                }
                ObrisiPromenu(c, tx, cilj, y.OdDatuma, RadnjaPar, TurnusPlan.UlogaPlaner);
            }

            // 2. Dani plana.
            List<DanPlana> di = Dani(c, tx, "pd.DeSifra = @d AND pd.Datum >= @od", "@d", izvor, "@od", start).Where(x => x.Datum < kraj).ToList();
            Dictionary<DateTime, DanPlana> dc = Dani(c, tx, "pd.DeSifra = @d AND pd.Datum >= @od", "@d", cilj, "@od", start).Where(x => x.Datum < kraj).ToDictionary(x => x.Datum);
            if (di.Count == 0 && dc.Count == 0) return 0;
            DataTable rp = Db.Table(c, tx, "SELECT MaticnaStanicaID, OJStanicaID FROM planiranje.OP_OsobljePlan WHERE DeSifra = @d", "@d", cilj);
            int? mat = rp.Rows.Count == 0 || rp.Rows[0].IsNull("MaticnaStanicaID") ? (int?)null : Convert.ToInt32(rp.Rows[0]["MaticnaStanicaID"]);
            int? oj = rp.Rows.Count == 0 || rp.Rows[0].IsNull("OJStanicaID") ? (int?)null : Convert.ToInt32(rp.Rows[0]["OJStanicaID"]);
            DateTime max = di.Count == 0 ? start : di.Max(x => x.Datum);
            List<OdsustvoRadnika> ods;
            Odsustva(c, tx, new[] { cilj }, start.AddDays(-1), max.AddDays(2)).TryGetValue(cilj, out ods);
            DateTime ist;
            DateTime? istek = IstekLekarskih(c, tx, new[] { cilj }).TryGetValue(cilj, out ist) ? ist : (DateTime?)null;
            int n = 0;
            var izvorDani = new HashSet<DateTime>();
            foreach (DanPlana e in di)
            {
                izvorDani.Add(e.Datum);
                DanPlana y;
                dc.TryGetValue(e.Datum, out y);
                // Par razdvojen (015): odobren zahtev važi samo za tog zaposlenog. Potvrđen, prošao ili započet dan se ne menja.
                if (e.Zakljucan || (y != null && y.Zakljucan)) continue;
                if (y != null && y.Status == TurnusPlan.Potvrdjeno) continue;
                if (!TurnusPlan.Otkljucan(e.Datum, e.Od, sada) || (y != null && !TurnusPlan.Otkljucan(y.Datum, y.Od, sada))) continue;
                char status = e.Status == TurnusPlan.Potvrdjeno ? TurnusPlan.Planirano : e.Status;
                string odsustvo = TurnusPlan.Blokira(ods, istek, e.Datum, e.Od, e.Do, e.Tip);
                if (y != null && y.TurnusID == e.TurnusID && y.StavkaRB == e.StavkaRB && y.PraviloDanID == e.PraviloDanID && y.Varijanta == e.Varijanta && y.Tip == e.Tip
                    && y.Od == e.Od && y.Do == e.Do && y.Status == status && y.Uloga == e.Uloga && y.Odsustvo == odsustvo) continue;
                int id;
                if (y != null)
                {
                    Istorija(c, tx, y.ID, RadnjaPar, e.Uloga == TurnusPlan.UlogaGenerator ? TurnusPlan.UlogaPlaner : e.Uloga);
                    Izvrsi(c, tx,
                        "UPDATE planiranje.OP_TurnusPlanDan SET TurnusID = @t, StavkaRB = @rb, PraviloDanID = @p, Varijanta = @v, Tip = @tip, [Od] = @od, [Do] = @do, Status = @st, " +
                        "PromenioUloga = @u, Izmenio = @k, DatumIzmene = GETDATE(), Napomena = @n, Odsustvo = @o WHERE ID = @id",
                        "@t", e.TurnusID, "@rb", e.StavkaRB, "@p", e.PraviloDanID, "@v", e.Varijanta.HasValue ? (object)e.Varijanta.Value.ToString() : null, "@tip", e.Tip.ToString(),
                        "@od", (object)e.Od, "@do", (object)e.Do, "@st", status.ToString(), "@u", e.Uloga.ToString(), "@k", PlaniranjeDb.Korisnik,
                        "@n", (object)e.Napomena, "@o", (object)odsustvo, "@id", y.ID);
                    id = y.ID;
                }
                else
                {
                    using (var cmd = Db.Command(c, tx,
                        "INSERT planiranje.OP_TurnusPlanDan (DeSifra, Datum, TurnusID, StavkaRB, PraviloDanID, Varijanta, Tip, [Od], [Do], Status, PromenioUloga, Izmenio, DatumIzmene, Napomena, MaticnaStanicaID, Odsustvo) " +
                        "VALUES (@d, @dat, @t, @rb, @p, @v, @tip, @od, @do, @st, @u, @k, GETDATE(), @n, @s, @o); " +
                        "UPDATE planiranje.OP_TurnusPlanDan SET OJStanicaID = @oj WHERE ID = SCOPE_IDENTITY(); SELECT CAST(SCOPE_IDENTITY() AS int);",
                        "@d", cilj, "@dat", e.Datum, "@t", e.TurnusID, "@rb", e.StavkaRB, "@p", e.PraviloDanID, "@v", e.Varijanta.HasValue ? (object)e.Varijanta.Value.ToString() : null,
                        "@tip", e.Tip.ToString(), "@od", (object)e.Od, "@do", (object)e.Do, "@st", status.ToString(), "@u", e.Uloga.ToString(), "@k", PlaniranjeDb.Korisnik,
                        "@n", (object)e.Napomena, "@s", (object)mat, "@o", (object)odsustvo, "@oj", (object)oj))
                        id = Convert.ToInt32(cmd.ExecuteScalar());
                    Istorija(c, tx, id, RadnjaPar, e.Uloga == TurnusPlan.UlogaGenerator ? TurnusPlan.UlogaPlaner : e.Uloga);
                }
                UpisiSmenuIzPlana(c, tx, cilj, e.Datum);
                n++;
            }
            // Dan generatora partnera koji izvor više nema (u opsegu plana izvora): uklanja se kao kod generatora.
            foreach (DanPlana y in dc.Values.Where(x => x.Datum <= max && !izvorDani.Contains(x.Datum)))
            {
                if (y.Zakljucan || y.Uloga != TurnusPlan.UlogaGenerator || y.Status != TurnusPlan.Planirano || !TurnusPlan.Otkljucan(y.Datum, y.Od, sada)) continue;
                Istorija(c, tx, y.ID, RadnjaPar, TurnusPlan.UlogaPlaner);
                Izvrsi(c, tx, "UPDATE planiranje.OP_Smena SET PlanDanID = NULL WHERE PlanDanID = @id AND Izvor <> N'TURNUS'", "@id", y.ID);
                Izvrsi(c, tx, "DELETE FROM planiranje.OP_Smena WHERE PlanDanID = @id AND Izvor = N'TURNUS'", "@id", y.ID);
                Izvrsi(c, tx, "DELETE FROM planiranje.OP_TurnusPlanDan WHERE ID = @id AND PromenioUloga = 'G' AND Status = 'P'", "@id", y.ID);
                n++;
            }
            return n;
        }

        private static void PratiPozicijuIzvora(SqlConnection c, SqlTransaction tx, int izvor, int cilj, PromenaPomaka y)
        {
            Dictionary<int, TurnusDef> turnusi = Turnusi(c, tx);
            TurnusDef ta; int ca;
            try { Pozicija(c, tx, turnusi, Radnik(c, tx, izvor), y.OdDatuma, out ta, out ca); }
            catch (InvalidOperationException) { return; }   // izvor tog dana nema predlog (npr. Na poziv) – izmena ostaje
            if (ta.ID == y.TurnusID && ca == y.Pomak) return;
            UpisiPromenu(c, tx, cilj, y.OdDatuma, ta.ID, ca, y.Razlog, TurnusPlan.UlogaPlaner, RadnjaPar);
        }

        // Posle generisanja / dopune grupe: radnici grupe koji su A u paru PAR preslikavaju se na B (B u istoj grupi je takođe preslikan od A).
        private static int UskladiParoveGrupe(SqlConnection c, SqlTransaction tx, IEnumerable<int> radnici, DateTime sada)
        {
            if (!TurnusVrsteRepo.ImaVrste(c, tx)) return 0;
            var skup = new HashSet<int>(radnici);
            int n = 0;
            foreach (ParTurnusa par in TurnusVrsteRepo.Parovi(c, tx, true).Where(p => p.Vrsta == ParTurnusa.Par && (skup.Contains(p.DeSifraA) || skup.Contains(p.DeSifraB))))
            {
                if (par.Do.HasValue && par.Do.Value < sada.Date) continue;
                foreach (int d in new[] { par.DeSifraA, par.DeSifraB }.OrderBy(x => x)) Db.Lock(c, tx, "OP_Osoba_" + d);
                n += UskladiPar(c, tx, par, par.DeSifraA, sada.Date.AddDays(1), sada);
            }
            return n;
        }

        // Ručna izmena (UTransakciji): posle radnje preslikavanje na partnera; snimak partnera ide u stanje pre izmene (Ctrl+Z vraća oba).
        private static void PosleIzmene(SqlConnection c, SqlTransaction tx, RezultatIzmenePlana rez, DateTime sada)
        {
            if (rez == null || rez.Pre == null || !TurnusVrsteRepo.ImaVrste(c, tx)) return;
            List<ParTurnusa> parovi = TurnusVrsteRepo.Parovi(c, tx, true).Where(p => p.Vrsta == ParTurnusa.Par).ToList();
            if (parovi.Count == 0) return;
            foreach (int d in rez.Pre.Radnici.ToList())
                foreach (ParTurnusa par in parovi.Where(p => p.Sadrzi(d) && (!p.Do.HasValue || p.Do.Value >= rez.Pre.Od)))
                {
                    int partner = par.Partner(d);
                    if (rez.Pre.Radnici.Contains(partner)) continue;   // oba su već u izmeni (npr. zamena među njima)
                    Db.Lock(c, tx, "OP_Osoba_" + partner);
                    StanjePlana s = Snimi(c, tx, new[] { partner }, rez.Pre.Od);
                    rez.Pre.Radnici.Add(partner);
                    rez.Pre.Dani.AddRange(s.Dani);
                    rez.Pre.Promene.AddRange(s.Promene);
                    rez.Pre.Smene.AddRange(s.Smene);
                    rez.Pre.OtisakOdsustava = null;   // otisak je bio samo za izvor
                    int n = UskladiPar(c, tx, par, d, rez.Pre.Od, sada);
                    if (n > 0) rez.Opis = (rez.Opis ?? "") + "; par: preslikano na " + NazivRadnika(c, tx, partner) + " (" + n + " dana)";
                }
            rez.Pre.Opis = rez.Opis;
        }
    }
}
