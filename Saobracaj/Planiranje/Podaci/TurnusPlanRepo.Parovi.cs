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
    //  - 020 (C2): zaposleni može imati više veza (PAR i NASLEDNIK sa različitim osobama). PAR veze čine stablo (svako prati najviše jednu
    //    osobu, bez kruga – TurnusVrsteRepo.ProveriVezu): izmena jednog se preslikava redom kroz ceo lanac (A → B → C), a generisanje grupe
    //    usklađuje veze od vođe ka pratiocima (topološki red). Dan „kod kuće“ po kalendaru (OP_084) bilo kog od dvoje se ne preslikava
    //    („par razdvojen“, kao odobren zahtev).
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

        // Posle izmene radnika: preslikavanje kroz sve njegove PAR veze od datuma, pa dalje kroz lanac (020). Vraća broj preslikanih dana.
        internal static int PreslikajNaPar(SqlConnection c, SqlTransaction tx, int deSifra, DateTime od, DateTime sada)
        {
            if (!TurnusVrsteRepo.ImaVrste(c, tx)) return 0;
            int n = 0;
            foreach (Tuple<ParTurnusa, int> k in LanacPara(ParVeze(c, tx, od), deSifra, null))
            {
                Db.Lock(c, tx, "OP_Osoba_" + k.Item1.Partner(k.Item2));
                n += UskladiPar(c, tx, k.Item1, k.Item2, od, sada);
            }
            return n;
        }

        // Aktivne PAR veze koje važe od datuma nadalje.
        private static List<ParTurnusa> ParVeze(SqlConnection c, SqlTransaction tx, DateTime od)
        {
            return TurnusVrsteRepo.Parovi(c, tx, true).Where(p => p.Vrsta == ParTurnusa.Par && (!p.Do.HasValue || p.Do.Value >= od.Date)).ToList();
        }

        // 020: redosled preslikavanja od radnika kroz PAR veze (pretraga u širinu): (veza, izvor) – svaka veza jednom, izvor je strana bliža radniku.
        // preskoci: radnici koji su već u izmeni (njihove veze se ne preslikavaju na njih).
        internal static List<Tuple<ParTurnusa, int>> LanacPara(IList<ParTurnusa> veze, int deSifra, ICollection<int> preskoci)
        {
            var l = new List<Tuple<ParTurnusa, int>>();
            var posecen = new HashSet<int> { deSifra };
            var korisceno = new HashSet<int>();
            var red = new Queue<int>();
            red.Enqueue(deSifra);
            while (red.Count > 0)
            {
                int x = red.Dequeue();
                foreach (ParTurnusa p in veze.Where(v => v.Sadrzi(x)).OrderBy(v => v.ID))
                {
                    if (!korisceno.Add(p.ID)) continue;
                    int y = p.Partner(x);
                    if (posecen.Contains(y) || (preskoci != null && preskoci.Contains(y))) continue;
                    posecen.Add(y);
                    l.Add(Tuple.Create(p, x));
                    red.Enqueue(y);
                }
            }
            return l;
        }

        // 020: veze u redu od vođe ka pratiocima (dubina A u lancu PAR veza) – generisanje grupe usklađuje A → B tim redom.
        internal static List<ParTurnusa> TopoloskiRed(IList<ParTurnusa> veze)
        {
            Func<int, int> dubina = d =>
            {
                int n = 0, x = d;
                var bio = new HashSet<int>();
                while (bio.Add(x))
                {
                    ParTurnusa roditelj = veze.FirstOrDefault(v => v.DeSifraB == x);
                    if (roditelj == null) break;
                    x = roditelj.DeSifraA;
                    n++;
                }
                return n;
            };
            return veze.OrderBy(v => dubina(v.DeSifraA)).ThenBy(v => v.ID).ToList();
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
            // 020: „kod kuće“ po kalendaru važi samo za tog zaposlenog – par razdvojen tog dana (ni dan izvora, ni dan partnera se ne preslikava).
            Dictionary<int, List<KalendarKodKuce>> kal = KalendariPoRadniku(c, tx, new[] { izvor, cilj });
            List<KalendarKodKuce> kl;
            Func<DateTime, bool> kalI = FunkcijaKalendara(kal.TryGetValue(izvor, out kl) ? kl : null);
            Func<DateTime, bool> kalC = FunkcijaKalendara(kal.TryGetValue(cilj, out kl) ? kl : null);
            Func<DateTime, bool> razdvojen = d => (kalI != null && kalI(d)) || (kalC != null && kalC(d));
            int n = 0;
            var izvorDani = new HashSet<DateTime>();
            foreach (DanPlana e in di)
            {
                izvorDani.Add(e.Datum);
                DanPlana y;
                dc.TryGetValue(e.Datum, out y);
                // Par razdvojen (015): odobren zahtev važi samo za tog zaposlenog. Potvrđen, prošao ili započet dan se ne menja.
                if (e.Zakljucan || (y != null && y.Zakljucan)) continue;
                if (razdvojen(e.Datum)) continue;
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
                if (razdvojen(y.Datum)) continue;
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
        // 020: veze redom od vođe ka pratiocima (lanac A → B → C), i kada je samo deo lanca u grupi.
        private static int UskladiParoveGrupe(SqlConnection c, SqlTransaction tx, IEnumerable<int> radnici, DateTime sada)
        {
            if (!TurnusVrsteRepo.ImaVrste(c, tx)) return 0;
            var skup = new HashSet<int>(radnici);
            List<ParTurnusa> veze = ParVeze(c, tx, sada.Date);
            // Ceo lanac (komponenta) radnika grupe.
            var u = new HashSet<int>(skup);
            for (bool dodato = true; dodato; )
            {
                dodato = false;
                foreach (ParTurnusa p in veze)
                    if (u.Contains(p.DeSifraA) != u.Contains(p.DeSifraB)) { u.Add(p.DeSifraA); u.Add(p.DeSifraB); dodato = true; }
            }
            int n = 0;
            foreach (ParTurnusa par in TopoloskiRed(veze.Where(p => u.Contains(p.DeSifraA)).ToList()))
            {
                foreach (int d in new[] { par.DeSifraA, par.DeSifraB }.OrderBy(x => x)) Db.Lock(c, tx, "OP_Osoba_" + d);
                n += UskladiPar(c, tx, par, par.DeSifraA, sada.Date.AddDays(1), sada);
            }
            return n;
        }

        // Ručna izmena (UTransakciji): posle radnje preslikavanje na partnera; snimak partnera ide u stanje pre izmene (Ctrl+Z vraća oba).
        private static void PosleIzmene(SqlConnection c, SqlTransaction tx, RezultatIzmenePlana rez, DateTime sada)
        {
            if (rez == null || rez.Pre == null || !TurnusVrsteRepo.ImaVrste(c, tx)) return;
            List<ParTurnusa> parovi = ParVeze(c, tx, rez.Pre.Od);
            if (parovi.Count == 0) return;
            var uIzmeni = new HashSet<int>(rez.Pre.Radnici);
            foreach (int d in rez.Pre.Radnici.ToList())
                // 020: redom kroz lanac PAR veza (pretraga u širinu od izmenjenog radnika); radnici koji su već u izmeni se preskaču.
                foreach (Tuple<ParTurnusa, int> k in LanacPara(parovi, d, uIzmeni))
                {
                    ParTurnusa par = k.Item1;
                    int izvor = k.Item2, partner = par.Partner(izvor);
                    if (rez.Pre.Radnici.Contains(partner)) continue;   // već preslikan iz druge izmene
                    Db.Lock(c, tx, "OP_Osoba_" + partner);
                    StanjePlana s = Snimi(c, tx, new[] { partner }, rez.Pre.Od);
                    rez.Pre.Radnici.Add(partner);
                    rez.Pre.Dani.AddRange(s.Dani);
                    rez.Pre.Promene.AddRange(s.Promene);
                    rez.Pre.Smene.AddRange(s.Smene);
                    rez.Pre.OtisakOdsustava = null;   // otisak je bio samo za izvor
                    int n = UskladiPar(c, tx, par, izvor, rez.Pre.Od, sada);
                    if (n > 0) rez.Opis = (rez.Opis ?? "") + "; par: preslikano na " + NazivRadnika(c, tx, partner) + " (" + n + " dana)";
                }
            rez.Pre.Opis = rez.Opis;
        }
    }
}
