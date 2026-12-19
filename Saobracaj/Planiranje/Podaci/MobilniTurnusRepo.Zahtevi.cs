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
    // Zahtev zaposlenog za izmenu smene (planiranje.Mobile_TurnusZahtev, ugovor 10.3). Red pravi server; odluku upisuje Saobracaj.
    internal sealed class ZahtevSmene
    {
        internal int ID;
        internal int DeSifra;
        internal string Zaposleni;
        internal DateTime Datum;
        internal int? TrenutniPlanDanID;
        internal char? TrenutniTip, TrenutnaVarijanta, TrenutniStatus;
        internal DateTime? TrenutnoOd, TrenutnoDo;
        internal int? TrenutniTurnusID;
        internal char TrazeniTip;
        internal char? TrazenaVarijanta;
        internal DateTime? TrazenoOd, TrazenoDo;
        internal string Razlog;
        internal char Status;
        internal int? Primalac;
        internal string PrimalacNaziv, PrimalacIzvor;
        internal DateTime Kreirano;
        internal int? Nadredjeni;                // dbo.Delavci.DeOdobrava zaposlenog – jedini koji odlučuje (015)
        internal string NadredjeniNaziv;         // „Ime Prezime“
        internal bool MogaOdluka;                // prijavljeni korisnik je nadređeni (inače samo za čitanje)
        internal DanPlana Sada;                  // trenutni red plana (null = dana nema u planu)

        // 011 A: traži slobodan dan – ne odobrava se (samo zahtev za odsustvo).
        internal bool TraziSlobodan { get { return TrazeniTip == 'S'; } }

        // 015 tačka 4: napomena za zahtev o kome ne odlučuje prijavljeni korisnik.
        internal string KoOdlucuje { get { return MogaOdluka ? "ja" : "Odlučuje nadređeni: " + (NadredjeniNaziv ?? "nije upisan (Delavci.DeOdobrava)"); } }

        internal string TrenutnaTekst { get { return TrenutniTip.HasValue ? MobilniTurnus.OpisSmene(TrenutniTip.Value, TrenutnoOd, TrenutnoDo) : "(nema plana)"; } }
        internal string TrazenaTekst { get { return MobilniTurnus.OpisSmene(TrazeniTip, TrazenoOd, TrazenoDo) + (TrazenaVarijanta.HasValue ? " (varijanta " + TrazenaVarijanta + ")" : ""); } }

        // „noćna → dnevna” za tekst obaveštenja (ugovor 10.3).
        internal string Promena { get { return (TrenutniTip.HasValue ? MobilniTurnus.NazivTipaMalo(TrenutniTip.Value) : "bez plana") + " → " + MobilniTurnus.NazivTipaMalo(TrazeniTip); } }

        // Razlika snimka iz zahteva i trenutnog reda plana; prazno = dan se nije promenio od zahteva.
        internal List<string> RazlikaSnimka()
        {
            var l = new List<string>();
            if (Sada == null) { l.Add("dan više nema red u planu"); return l; }
            if (TrenutniPlanDanID.HasValue && TrenutniPlanDanID.Value != Sada.ID) l.Add("red plana je zamenjen (ID " + TrenutniPlanDanID + " → " + Sada.ID + ")");
            if (TrenutniTip != Sada.Tip || TrenutnoOd != Sada.Od || TrenutnoDo != Sada.Do)
                l.Add("smena: " + TrenutnaTekst + " → " + MobilniTurnus.OpisSmene(Sada.Tip, Sada.Od, Sada.Do));
            if (TrenutnaVarijanta != Sada.Varijanta) l.Add("varijanta: " + (TrenutnaVarijanta.HasValue ? TrenutnaVarijanta.ToString() : "–") + " → " + (Sada.Varijanta.HasValue ? Sada.Varijanta.ToString() : "–"));
            if (TrenutniTurnusID.HasValue && TrenutniTurnusID.Value != Sada.TurnusID) l.Add("turnus: " + TrenutniTurnusID + " → " + Sada.TurnusID);
            if (TrenutniStatus.HasValue && TrenutniStatus.Value != Sada.Status) l.Add("status: " + TurnusPlan.NazivStatusa(TrenutniStatus.Value) + " → " + TurnusPlan.NazivStatusa(Sada.Status));
            if (Sada.Odsustvo != null) l.Add("dan je sada odsustvo: " + TurnusPlan.NazivOdsustva(Sada.Odsustvo));
            return l;
        }
    }

    // Pravilo dana kojim se odobrava zahtev (varijanta samo za pravilo „dan ili noć”).
    internal sealed class IzborPravila
    {
        internal PraviloDana Pravilo;
        internal char? Varijanta;
        internal GenerisanDan Dan;               // tip i vreme na datum zahteva

        internal string Opis
        {
            get
            {
                return Pravilo.Naziv + (Varijanta.HasValue ? " – " + (Dan.Tip == 'N' ? "noćna" : "dnevna") : "") + " (" + MobilniTurnus.OpisSmene(Dan.Tip, Dan.Od, Dan.Do) + ")";
            }
        }
    }

    internal sealed class RezultatOdluke
    {
        internal int ZahtevID;
        internal bool Odobren;
        internal int NotifikacijaID;
        internal string Opis;
    }

    internal static partial class MobilniTurnus
    {
        internal const string Ceka = "C", Odobreno = "O", Odbijeno = "N", Povuceno = "P";

        // 011 A: slobodan dan (i godišnji) se traži i odobrava samo kroz zahtev za odsustvo (EvidencijaZahteva → OP_Odsustvo);
        // zahtev za izmenu smene sa TrazeniTip 'S' može samo da se odbije.
        internal const string PorukaSlobodanDan = "Slobodan dan se traži kroz zahtev za odsustvo.";

        internal static string OpisSmene(char tip, DateTime? od, DateTime? @do)
        {
            string n = NazivTipaMalo(tip);
            return (tip == 'D' || tip == 'N') && od.HasValue && @do.HasValue ? n + " " + od.Value.ToString("HH:mm") + "–" + @do.Value.ToString("HH:mm") : n;
        }

        private static char? Znak(DataRow r, string kolona)
        {
            if (r.IsNull(kolona)) return null;
            string s = Convert.ToString(r[kolona]).Trim();
            return s.Length == 0 ? (char?)null : s[0];
        }

        private static DateTime? Vreme(DataRow r, string kolona) { return r.IsNull(kolona) ? (DateTime?)null : Convert.ToDateTime(r[kolona]); }

        private const string UpitZahteva =
            "SELECT z.ID, z.DeSifra, RTRIM(d.DePriimek) + N' ' + RTRIM(d.DeIme) AS Zaposleni, z.Datum, z.TrenutniPlanDanID, z.TrenutniTip, z.TrenutnaVarijanta, " +
            "z.TrenutnoOd, z.TrenutnoDo, z.TrenutniTurnusID, z.TrenutniStatus, z.TrazeniTip, z.TrazenaVarijanta, z.TrazenoOd, z.TrazenoDo, z.Razlog, z.Status, " +
            "z.Primalac, RTRIM(p.DePriimek) + N' ' + RTRIM(p.DeIme) AS PrimalacNaziv, z.PrimalacIzvor, z.Kreirano, " +
            "d.DeOdobrava AS Nadredjeni, RTRIM(n.DeIme) + N' ' + RTRIM(n.DePriimek) AS NadredjeniNaziv " +
            "FROM planiranje.Mobile_TurnusZahtev z JOIN dbo.Delavci d ON d.DeSifra = z.DeSifra LEFT JOIN dbo.Delavci p ON p.DeSifra = z.Primalac " +
            "LEFT JOIN dbo.Delavci n ON n.DeSifra = d.DeOdobrava ";

        private static ZahtevSmene Zahtev(DataRow r)
        {
            return new ZahtevSmene
            {
                ID = Convert.ToInt32(r["ID"]), DeSifra = Convert.ToInt32(r["DeSifra"]), Zaposleni = Convert.ToString(r["Zaposleni"]),
                Datum = Convert.ToDateTime(r["Datum"]).Date, TrenutniPlanDanID = r.IsNull("TrenutniPlanDanID") ? (int?)null : Convert.ToInt32(r["TrenutniPlanDanID"]),
                TrenutniTip = Znak(r, "TrenutniTip"), TrenutnaVarijanta = Znak(r, "TrenutnaVarijanta"), TrenutniStatus = Znak(r, "TrenutniStatus"),
                TrenutnoOd = Vreme(r, "TrenutnoOd"), TrenutnoDo = Vreme(r, "TrenutnoDo"),
                TrenutniTurnusID = r.IsNull("TrenutniTurnusID") ? (int?)null : Convert.ToInt32(r["TrenutniTurnusID"]),
                TrazeniTip = Znak(r, "TrazeniTip") ?? '?', TrazenaVarijanta = Znak(r, "TrazenaVarijanta"), TrazenoOd = Vreme(r, "TrazenoOd"), TrazenoDo = Vreme(r, "TrazenoDo"),
                Razlog = Convert.ToString(r["Razlog"]).Trim(), Status = Znak(r, "Status") ?? '?',
                Primalac = r.IsNull("Primalac") ? (int?)null : Convert.ToInt32(r["Primalac"]),
                PrimalacNaziv = r.IsNull("PrimalacNaziv") ? null : Convert.ToString(r["PrimalacNaziv"]),
                PrimalacIzvor = r.IsNull("PrimalacIzvor") ? null : Convert.ToString(r["PrimalacIzvor"]).Trim(),
                Kreirano = Convert.ToDateTime(r["Kreirano"]),
                Nadredjeni = r.IsNull("Nadredjeni") ? (int?)null : Convert.ToInt32(r["Nadredjeni"]),
                NadredjeniNaziv = r.IsNull("NadredjeniNaziv") ? null : Convert.ToString(r["NadredjeniNaziv"]).Trim()
            };
        }

        private static void PostaviSada(SqlConnection c, SqlTransaction tx, IEnumerable<ZahtevSmene> zahtevi)
        {
            int? ja = MojDeSifra(c, tx);
            foreach (ZahtevSmene z in zahtevi)
            {
                z.Sada = TurnusPlanRepo.DanRadnikaZaZahtev(c, tx, z.DeSifra, z.Datum);
                z.MogaOdluka = ja.HasValue && z.Nadredjeni == ja;
            }
        }

        // Zahtevi koji čekaju (Status C), najnoviji prvi (015 A). samoMoji (015 tačka 4) = zaposleni kojima sam nadređeni (Delavci.DeOdobrava),
        // plus stari zahtevi gde sam samo primalac (planer koji je objavio turnus) – oni su samo za čitanje (MogaOdluka = false),
        // jer odlučuje samo nadređeni (provera i u proceduri OP_080).
        internal static List<ZahtevSmene> ZahteviKojiCekaju(bool samoMoji)
        {
            using (var c = Db.Open())
            {
                int? ja = MojDeSifra(c, null);
                if (samoMoji && !ja.HasValue) return new List<ZahtevSmene>();
                List<ZahtevSmene> l = Db.Table(c, null, UpitZahteva + "WHERE z.Status = 'C'" + (samoMoji ? " AND (z.Primalac = @ja OR d.DeOdobrava = @ja)" : "") + " ORDER BY z.Kreirano DESC, z.ID DESC",
                                               "@ja", (object)ja).Rows.Cast<DataRow>().Select(Zahtev).ToList();
                PostaviSada(c, null, l);
                return l;
            }
        }

        internal static ZahtevSmene ZahtevPoId(int id)
        {
            using (var c = Db.Open()) return ZahtevPoId(c, null, id);
        }

        private static ZahtevSmene ZahtevPoId(SqlConnection c, SqlTransaction tx, int id)
        {
            DataTable t = Db.Table(c, tx, UpitZahteva + "WHERE z.ID = @id", "@id", id);
            if (t.Rows.Count == 0) return null;
            ZahtevSmene z = Zahtev(t.Rows[0]);
            PostaviSada(c, tx, new[] { z });
            return z;
        }

        // Pravila dana kojima zahtev može da se odobri, najbolji prvi:
        //  1. dan je „dan ili noć” (I) – isto pravilo, tražena varijanta;
        //  2. pravila iz turnusa radnika traženog tipa (i „dan ili noć” sa tom varijantom);
        //  3. sva aktivna pravila tog tipa iz šifarnika (jedan dan).
        // Ako je u zahtevu tačno vreme, ostaju samo pravila sa tim početkom.
        internal static List<IzborPravila> PravilaZaZahtev(ZahtevSmene z)
        {
            using (var c = Db.Open())
            {
                Dictionary<int, PraviloDana> sva = TurnusiRepo.PravilaDanaPoId(c, null);
                Dictionary<int, TurnusDef> turnusi = TurnusPlanRepo.Turnusi(c, null);
                var l = new List<IzborPravila>();
                Action<PraviloDana, char?> dodaj = (p, ab) =>
                {
                    if (p == null || !p.Aktivan || l.Any(x => x.Pravilo.ID == p.ID && x.Varijanta == ab)) return;
                    GenerisanDan g;
                    if (ab.HasValue) g = TurnusPlan.Varijanta(p, ab.Value, z.Sada == null ? 0 : z.Sada.StavkaRB, z.Datum);
                    else { g = new GenerisanDan { Tip = p.Tip, PraviloDanID = p.ID }; TurnusPlan.PostaviVreme(g, p, z.Datum); }
                    if (g.Tip != z.TrazeniTip) return;
                    if (z.TrazenoOd.HasValue && (!g.Od.HasValue || g.Od.Value.TimeOfDay != z.TrazenoOd.Value.TimeOfDay)) return;
                    l.Add(new IzborPravila { Pravilo = p, Varijanta = ab, Dan = g });
                };
                Func<PraviloDana, char?> varijanta = p =>
                {
                    if (!p.Izbor || (z.TrazeniTip != 'D' && z.TrazeniTip != 'N')) return null;
                    if (z.TrazenaVarijanta.HasValue) return z.TrazenaVarijanta;
                    char ab = TurnusPlan.OznakaZaTip(p, z.TrazeniTip);
                    return ab == '\0' ? (char?)null : ab;
                };
                PraviloDana tekuce;
                if (z.Sada != null && sva.TryGetValue(z.Sada.PraviloDanID, out tekuce) && tekuce.Izbor)
                {
                    char? ab = varijanta(tekuce);
                    if (ab.HasValue) dodaj(tekuce, ab);
                }
                TurnusDef t;
                int? turnus = z.Sada != null ? z.Sada.TurnusID : z.TrenutniTurnusID;
                if (turnus.HasValue && turnusi.TryGetValue(turnus.Value, out t))
                    foreach (PraviloDana s in t.Osnovne.Concat(t.Stavke))
                    {
                        PraviloDana p;
                        if (!sva.TryGetValue(s.ID, out p)) continue;
                        if (p.Izbor) { char? ab = varijanta(p); if (ab.HasValue) dodaj(p, ab); }
                        else if (p.BrojDana <= 1) dodaj(p, null);
                    }
                if (l.Count == 0)
                    foreach (PraviloDana p in sva.Values.Where(x => x.Aktivan && !x.Izbor && x.BrojDana <= 1).OrderBy(x => x.Naziv))
                        dodaj(p, null);
                return l;
            }
        }

        // Kratak odmor (TURNUS_MIN_ODMOR_H, kao gantogram osoblja): odmor do prethodne i sledeće smene u planu kraći od minimuma. null = u redu.
        internal static string KratakOdmor(ZahtevSmene z, IzborPravila izbor)
        {
            if (!izbor.Dan.Od.HasValue || !izbor.Dan.Do.HasValue) return null;
            DateTime od = izbor.Dan.Od.Value, @do = izbor.Dan.Do.Value;
            decimal min = ParametriRepo.Vrednost("TURNUS_MIN_ODMOR_H", z.Datum, z.Sada == null ? null : z.Sada.StanicaID, null, null, 12m);
            List<DanPlana> okolo;
            using (var c = Db.Open()) okolo = TurnusPlanRepo.DaniRadnikaZaZahtev(c, null, z.DeSifra, z.Datum.AddDays(-2), z.Datum.AddDays(2));
            List<DanPlana> smene = okolo.Where(d => d.Datum != z.Datum && d.JeSmena && d.Status != TurnusPlan.Otkazano).ToList();
            DanPlana pre = smene.Where(d => d.Do.Value <= od).OrderByDescending(d => d.Do.Value).FirstOrDefault();
            DanPlana posle = smene.Where(d => d.Od.Value >= @do).OrderBy(d => d.Od.Value).FirstOrDefault();
            var l = new List<string>();
            if (pre != null && (decimal)(od - pre.Do.Value).TotalHours < min)
                l.Add("posle smene " + pre.Od.Value.ToString("dd.MM. HH:mm") + "–" + pre.Do.Value.ToString("HH:mm") + " odmor je " + (od - pre.Do.Value).TotalHours.ToString("0.#") + " h");
            if (posle != null && (decimal)(posle.Od.Value - @do).TotalHours < min)
                l.Add("do smene " + posle.Od.Value.ToString("dd.MM. HH:mm") + " odmor je " + (posle.Od.Value - @do).TotalHours.ToString("0.#") + " h");
            if (smene.Any(d => d.Od.Value < @do && d.Do.Value > od)) l.Add("preklapa se sa susednom smenom");
            return l.Count == 0 ? null : "Kratak odmor (najmanje " + min.ToString("0.#") + " h): " + string.Join(", ", l.ToArray()) + ".";
        }

        // Odluka planera (015): sve radi procedura planiranje.OP_OdluciZahtevTurnusa u jednoj transakciji – provera nadređenog i stanja,
        // izmena dana (uloga radnik, istorija PROMENA sa razlogom „Zahtev zaposlenog #N: …“, Forma „Saobracaj“), zaključavanje dana,
        // obaveštenje TurnusOdgovor. Zahtev koji je već odobren + odbij = naknadno odbijanje (dan se otključava i vraća na stanje pre odobrenja).
        // Poslovno odbijanje procedure (npr. „Niste nadređeni ovom zaposlenom.“) dolazi kao InvalidOperationException sa porukom procedure.
        internal static RezultatOdluke Odluci(int zahtevId, bool odobri, IzborPravila izbor, string napomena, DateTime sada)
        {
            if (!Ukljuceno) throw new InvalidOperationException("Odlučivanje o zahtevima radi samo kad je KpServer:Enabled = true.");
            napomena = string.IsNullOrWhiteSpace(napomena) ? null : napomena.Trim();
            if (!odobri && (napomena == null || napomena.Length < 3)) throw new InvalidOperationException("Za odbijanje je obavezna kratka napomena za zaposlenog.");
            if (odobri && izbor == null) throw new InvalidOperationException("Izaberite smenu kojom se zahtev odobrava.");
            int? ja = MojDeSifra();
            if (!ja.HasValue) throw new InvalidOperationException("Korisnik " + PlaniranjeDb.Korisnik + " nije povezan sa zaposlenim (Korisnici.DeSifra).");
            ZahtevSmene z = ZahtevPoId(zahtevId);
            if (z == null) throw new InvalidOperationException("Zahtev #" + zahtevId + " ne postoji.");
            if (odobri && z.TraziSlobodan) throw new InvalidOperationException("Zahtev #" + zahtevId + ": " + PorukaSlobodanDan + " Zahtev može samo da se odbije.");
            RezultatProcedure r = OdluciTurnusProcedurom(z, odobri, ja.Value, napomena, odobri ? izbor.Pravilo.ID : (int?)null, odobri ? izbor.Varijanta : null);
            if (!r.Uspeh) throw new InvalidOperationException(r.Poruka);
            return new RezultatOdluke { ZahtevID = zahtevId, Odobren = odobri, NotifikacijaID = r.NotifikacijaID ?? 0, Opis = z.Zaposleni + ": " + r.Poruka };
        }

        // 015: odobreni zahtevi čiji dan još nije prošao – za naknadno odbijanje (samoMoji kao u ZahteviKojiCekaju; odbija samo nadređeni).
        internal static List<ZahtevSmene> OdobreniZahtevi(bool samoMoji)
        {
            using (var c = Db.Open())
            {
                int? ja = MojDeSifra(c, null);
                if (samoMoji && !ja.HasValue) return new List<ZahtevSmene>();
                List<ZahtevSmene> l = Db.Table(c, null, UpitZahteva + "WHERE z.Status = 'O' AND z.Datum >= CAST(GETDATE() AS date)" +
                                               (samoMoji ? " AND (z.Primalac = @ja OR d.DeOdobrava = @ja)" : "") + " ORDER BY z.Kreirano DESC, z.ID DESC",
                                               "@ja", (object)ja).Rows.Cast<DataRow>().Select(Zahtev).ToList();
                PostaviSada(c, null, l);
                return l;
            }
        }

        // Putanja obaveštenja (kp://turnus-zahtev/<id>, kp://odsustvo-zahtev/<id>) po ID-ju iz događaja notifications (ugovor 4.1 ne nosi putanju).
        internal static string PutanjaObavestenja(int notifikacijaId)
        {
            using (var c = Db.Open())
            {
                DataTable t = Db.Table(c, null, "SELECT Putanja FROM dbo.Notifikacije WHERE ID = @id", "@id", notifikacijaId);
                return t.Rows.Count == 0 || t.Rows[0].IsNull("Putanja") ? null : Convert.ToString(t.Rows[0]["Putanja"]).Trim();
            }
        }

        // „kp://turnus-zahtev/123” → 123 (vrsta = "turnus-zahtev").
        internal static int? IdIzPutanje(string putanja, string vrsta)
        {
            string p = "kp://" + vrsta + "/";
            int id;
            if (putanja == null || !putanja.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return null;
            return int.TryParse(putanja.Substring(p.Length).Trim('/', ' '), NumberStyles.Integer, CultureInfo.InvariantCulture, out id) ? id : (int?)null;
        }
    }
}
