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
        internal DanPlana Sada;                  // trenutni red plana (null = dana nema u planu)

        // 011 A: traži slobodan dan – ne odobrava se (samo zahtev za odsustvo).
        internal bool TraziSlobodan { get { return TrazeniTip == 'S'; } }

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
            "z.Primalac, RTRIM(p.DePriimek) + N' ' + RTRIM(p.DeIme) AS PrimalacNaziv, z.PrimalacIzvor, z.Kreirano " +
            "FROM planiranje.Mobile_TurnusZahtev z JOIN dbo.Delavci d ON d.DeSifra = z.DeSifra LEFT JOIN dbo.Delavci p ON p.DeSifra = z.Primalac ";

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
                Kreirano = Convert.ToDateTime(r["Kreirano"])
            };
        }

        private static void PostaviSada(SqlConnection c, SqlTransaction tx, IEnumerable<ZahtevSmene> zahtevi)
        {
            foreach (ZahtevSmene z in zahtevi) z.Sada = TurnusPlanRepo.DanRadnikaZaZahtev(c, tx, z.DeSifra, z.Datum);
        }

        // Zahtevi koji čekaju (Status C); samoMoji = primalac je prijavljeni korisnik.
        internal static List<ZahtevSmene> ZahteviKojiCekaju(bool samoMoji)
        {
            using (var c = Db.Open())
            {
                int? ja = MojDeSifra(c, null);
                if (samoMoji && !ja.HasValue) return new List<ZahtevSmene>();
                List<ZahtevSmene> l = Db.Table(c, null, UpitZahteva + "WHERE z.Status = 'C'" + (samoMoji ? " AND z.Primalac = @ja" : "") + " ORDER BY z.Datum, z.ID",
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

        // Odluka planera u jednoj transakciji (ugovor 10.3): status samo ako zahtev još čeka, izmena dana kroz TurnusPlanRepo.PromeniTip
        // („samo ovaj dan”, uloga radnik, istorija sa razlogom i formom „Mobilna – zahtev”), obaveštenje TurnusOdgovor i OdgovorJavljen.
        internal static RezultatOdluke Odluci(int zahtevId, bool odobri, IzborPravila izbor, string napomena, DateTime sada)
        {
            if (!Ukljuceno) throw new InvalidOperationException("Odlučivanje o zahtevima radi samo kad je KpServer:Enabled = true.");
            napomena = string.IsNullOrWhiteSpace(napomena) ? null : napomena.Trim();
            if (!odobri && (napomena == null || napomena.Length < 3)) throw new InvalidOperationException("Za odbijanje je obavezna kratka napomena za zaposlenog.");
            if (odobri && izbor == null) throw new InvalidOperationException("Izaberite smenu kojom se zahtev odobrava.");
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    int? ja = MojDeSifra(c, tx);
                    if (!ja.HasValue) throw new InvalidOperationException("Korisnik " + PlaniranjeDb.Korisnik + " nije povezan sa zaposlenim (Korisnici.DeSifra).");
                    ZahtevSmene z = ZahtevPoId(c, tx, zahtevId);
                    if (z == null) throw new InvalidOperationException("Zahtev #" + zahtevId + " ne postoji.");
                    ProveriDozvoljen(z.DeSifra);
                    if (odobri && z.TraziSlobodan) throw new InvalidOperationException("Zahtev #" + zahtevId + ": " + PorukaSlobodanDan + " Zahtev može samo da se odbije.");
                    int n;
                    using (var cmd = Db.Command(c, tx,
                        "UPDATE planiranje.Mobile_TurnusZahtev SET Status = @s, Odlucio = @ja, OdlucioKorisnik = @k, Odluceno = SYSDATETIME(), NapomenaOdluke = @n " +
                        "WHERE ID = @id AND Status = 'C'",
                        "@s", odobri ? Odobreno : Odbijeno, "@ja", ja.Value, "@k", PlaniranjeDb.Korisnik, "@n", (object)napomena, "@id", zahtevId))
                        n = cmd.ExecuteNonQuery();
                    if (n != 1)
                        throw new InvalidOperationException("Zahtev #" + zahtevId + " više ne čeka (" + (z.Status == 'P' ? "zaposleni ga je povukao" : z.Status == 'O' ? "već je odobren" : z.Status == 'N' ? "već je odbijen" : "status " + z.Status) + "). Osvežite spisak.");
                    string opis = "Zahtev za " + z.Datum.ToString("dd.MM.") + " (" + z.Promena + ")";
                    if (odobri)
                    {
                        string razlog = "Zahtev zaposlenog #" + z.ID + ": " + z.Razlog;
                        using (IzmenaPlana.Postavi(FormaZahteva, razlog.Length > 300 ? razlog.Substring(0, 300) : razlog))
                            TurnusPlanRepo.PromeniTip(c, tx, z.DeSifra, new[] { z.Datum }, izbor.Pravilo.ID, izbor.Varijanta, false, TurnusPlan.UlogaRadnik, null, sada);
                    }
                    string poruka = opis + (odobri ? " je odobren." : " je odbijen: " + napomena);
                    int notId = Obavesti(c, tx, ja.Value, z.DeSifra, "TurnusOdgovor", poruka, "kp://turnus-zahtev/" + z.ID);
                    using (var cmd = Db.Command(c, tx, "UPDATE planiranje.Mobile_TurnusZahtev SET OdgovorJavljen = SYSDATETIME() WHERE ID = @id", "@id", zahtevId))
                        cmd.ExecuteNonQuery();
                    tx.Commit();
                    var rez = new RezultatOdluke
                    {
                        ZahtevID = zahtevId, Odobren = odobri, NotifikacijaID = notId,
                        Opis = z.Zaposleni + ": " + opis + (odobri ? " je odobren → " + izbor.Opis + "." : " je odbijen.") + " Zaposleni je obavešten (Notifikacije ID " + notId + ")."
                    };
                    OperationalDiagnostics.Write("Mobilni turnus, zahtev #" + zahtevId + " " + (odobri ? "odobren" : "odbijen") + " (" + PlaniranjeDb.Korisnik + "), Notifikacije ID " + notId + ".");
                    return rez;
                }
                catch { tx.Rollback(); throw; }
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
