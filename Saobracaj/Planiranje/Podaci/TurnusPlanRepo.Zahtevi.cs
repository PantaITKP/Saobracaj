using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // Dorada mobile 009: pristup planu za zahteve zaposlenih (MobilniTurnus). Postojeće radnje repoa se ne menjaju;
    // ovde su samo čitanje dana i primena odobrenog odsustva istim putem kao SacuvajOdsustvo (PrimeniNaPlan).
    internal static partial class TurnusPlanRepo
    {
        internal static DanPlana DanRadnikaZaZahtev(SqlConnection c, SqlTransaction tx, int deSifra, DateTime dan)
        {
            return DanRadnika(c, tx, deSifra, dan.Date);
        }

        internal static List<DanPlana> DaniRadnikaZaZahtev(SqlConnection c, SqlTransaction tx, int deSifra, DateTime od, DateTime @do)
        {
            return Dani(c, tx, "pd.DeSifra = @d AND pd.Datum >= @od AND pd.Datum <= @do", "@d", deSifra, "@od", od.Date, "@do", @do.Date).OrderBy(x => x.Datum).ToList();
        }

        // Odobren zahtev za slobodan dan / godišnji (dbo.EvidencijaZahteva, Status 2). Mobile 010: odsustvo se upisuje standardnim putem –
        // red u OP_Odsustvo (SacuvajOdsustvo, istorija UNOS) sa Napomena „Zahtev #<ID>“ (veza sa zahtevom). Tako ga vide generator, preračun,
        // OP_vOdsustvo (telefon, web, izveštaji) i gantogram. Pogledi (OP_078) ne ponavljaju isto odsustvo: izvor ZAHTEV se ne prikazuje kada
        // postoji vezan red, a vezan red se ne prikazuje kada isti dani već postoje kao DOPUST (kadrovska) ili kada zahtev više nije odobren.
        //  Proba: ništa se ne upisuje; vraća ručne dane (lista za potvrdu) i preklapanje sa drugim potvrđenim odsustvom (upozorenje kao OdsustvoTok).
        //  Pri probi zahtev još nije odobren, pa se odsustvo dodaje u spisak (izvor ZAHTEV, potvrđeno).
        internal static string NapomenaZahteva(int zahtevId)
        {
            return "Zahtev #" + zahtevId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        // ID-jevi redova OP_Odsustvo vezanih za zahtev (Napomena „Zahtev #<ID>“ ili „Zahtev #<ID> …“), isti radnik.
        internal static List<int> OdsustvaZahteva(SqlConnection c, SqlTransaction tx, int zahtevId, int deSifra)
        {
            string n = NapomenaZahteva(zahtevId);
            return Db.Table(c, tx, "SELECT ID FROM planiranje.OP_Odsustvo WHERE DeSifra = @d AND (Napomena = @n OR Napomena LIKE @p) ORDER BY ID",
                            "@d", deSifra, "@n", n, "@p", n + " %").Rows.Cast<System.Data.DataRow>().Select(r => Convert.ToInt32(r["ID"])).ToList();
        }

        internal static List<int> OdsustvaZahteva(int zahtevId, int deSifra)
        {
            using (var c = Db.Open()) return OdsustvaZahteva(c, null, zahtevId, deSifra);
        }

        // Posle odobrenja (zahtev je već Status 2): red u OP_Odsustvo + preračun plana, sopstvena transakcija (ako ne uspe, odobrenje ostaje).
        // Postojeći vezan red se menja (ne pravi se drugi). Ako se odsustvo preklapa sa drugim potvrđenim odsustvom (npr. DOPUST koji je
        // kadrovska već unela), red se ne pravi – plan se samo preračuna (pogled tada ima to drugo odsustvo), a razlog je u rez.Opis.
        //  potvrdjeno = korisnik je već potvrdio ručne dane (Proba).
        internal static RezultatOdsustva UpisiOdobrenZahtev(int zahtevId, int deSifra, string kod, DateTime od, DateTime @do, int? odobrio,
                                                           string opis, char uloga, DateTime sada)
        {
            return UTransakcijiOdsustva((c, tx) =>
            {
                if (!ImaOdsustva(c, tx)) throw new InvalidOperationException(PorukaSemaOdsustva);
                Db.Lock(c, tx, "OP_Osoba_" + deSifra);
                List<int> vezani = OdsustvaZahteva(c, tx, zahtevId, deSifra);
                int? id = vezani.Count > 0 ? vezani[0] : (int?)null;
                List<OdsustvoRadnika> sva;
                Odsustva(c, tx, new[] { deSifra }, new DateTime(1900, 1, 1), DateTime.MaxValue.Date).TryGetValue(deSifra, out sva);
                List<OdsustvoRadnika> ostala = (sva ?? new List<OdsustvoRadnika>()).Where(o => !(o.Izvor == "ZAHTEV" && o.IzvorID == zahtevId)).ToList();
                string preklapanje = TurnusPlan.ProveriOdsustvo(kod, od.Date, @do.Date, null, null, ostala, id);
                if (preklapanje != null)
                {
                    var rez = new RezultatOdsustva();
                    using (IzmenaPlana.Podrazumevani(opis))
                    {
                        List<Tuple<DanPlana, string>> rucni = RucniDani(c, tx, deSifra, od, @do, sva ?? new List<OdsustvoRadnika>(), sada);
                        PrimeniNaPlan(c, tx, deSifra, od.Date, @do.Date, rucni, uloga, sada, rez);
                    }
                    rez.Opis = opis + ". Red u evidenciji odsustava nije napravljen: " + preklapanje.TrimEnd('.');
                    return rez;
                }
                using (IzmenaPlana.Podrazumevani(opis))
                {
                    RezultatOdsustva rez = SacuvajOdsustvoU(c, tx, id, deSifra, kod, od.Date, @do.Date, null, null, NapomenaZahteva(zahtevId), null, odobrio, true, uloga, sada, zahtevId);
                    rez.Opis = opis + " (odsustvo ID " + rez.ID + ")";
                    return rez;
                }
            });
        }

        // Odluka promenjena sa „odobreno“ (zahtev je već Status 1): vezani red(ovi) OP_Odsustvo se brišu kroz ObrisiOdsustvo (istorija BRISANJE,
        // preračun plana). Bez vezanog reda (odobren pre 010) plan se samo preračuna – pogled zahtev više ne vidi.
        internal static RezultatOdsustva UkloniOdobrenZahtev(int zahtevId, int deSifra, DateTime od, DateTime @do, string opis, char uloga, DateTime sada)
        {
            return UTransakcijiOdsustva((c, tx) =>
            {
                if (!ImaOdsustva(c, tx)) throw new InvalidOperationException(PorukaSemaOdsustva);
                Db.Lock(c, tx, "OP_Osoba_" + deSifra);
                var rez = new RezultatOdsustva();
                using (IzmenaPlana.Podrazumevani(opis))
                {
                    List<int> vezani = OdsustvaZahteva(c, tx, zahtevId, deSifra);
                    foreach (int id in vezani)
                    {
                        // Period iz samog reda (planer ga je mogao menjati na Osoblju).
                        System.Data.DataRow red = Db.Table(c, tx, "SELECT [Od], [Do] FROM planiranje.OP_Odsustvo WHERE ID = @id", "@id", id).Rows[0];
                        RezultatOdsustva r = ObrisiOdsustvoU(c, tx, id, deSifra, Convert.ToDateTime(red["Od"]).Date, Convert.ToDateTime(red["Do"]).Date, uloga, sada);
                        rez.Preracunato += r.Preracunato; rez.OznacenoRucnih += r.OznacenoRucnih; rez.SkinutoRucnih += r.SkinutoRucnih;
                        rez.RucneSmene.AddRange(r.RucneSmene);
                    }
                    if (vezani.Count == 0)
                    {
                        List<OdsustvoRadnika> sva;
                        Odsustva(c, tx, new[] { deSifra }, new DateTime(1900, 1, 1), DateTime.MaxValue.Date).TryGetValue(deSifra, out sva);
                        List<Tuple<DanPlana, string>> rucni = RucniDani(c, tx, deSifra, od, @do, sva ?? new List<OdsustvoRadnika>(), sada);
                        PrimeniNaPlan(c, tx, deSifra, od.Date, @do.Date, rucni, uloga, sada, rez);
                    }
                    rez.Opis = opis + (vezani.Count == 0 ? "" : " (obrisano odsustvo ID " + string.Join(", ", vezani.Select(x => x.ToString()).ToArray()) + ")");
                }
                return rez;
            });
        }
        internal sealed class ProbaOdsustvaZahteva
        {
            internal string Preklapanje;
            internal List<RucniDanOdsustva> Rucni = new List<RucniDanOdsustva>();
            internal List<string> Smene = new List<string>();   // smene (D/N) u planu koje odsustvo ukida
        }

        internal static ProbaOdsustvaZahteva ProbaOdobrenogZahteva(int zahtevId, int deSifra, string kod, DateTime od, DateTime @do, DateTime sada)
        {
            using (var c = Db.Open())
            {
                var p = new ProbaOdsustvaZahteva();
                if (!ImaOdsustva(c, null)) throw new InvalidOperationException(PorukaSemaOdsustva);
                List<OdsustvoRadnika> sva;
                Odsustva(c, null, new[] { deSifra }, new DateTime(1900, 1, 1), DateTime.MaxValue.Date).TryGetValue(deSifra, out sva);
                List<int> vezani = OdsustvaZahteva(c, null, zahtevId, deSifra);
                List<OdsustvoRadnika> ostala = (sva ?? new List<OdsustvoRadnika>())
                    .Where(o => !(o.Izvor == "ZAHTEV" && o.IzvorID == zahtevId) && !(o.Izvor == "PLANIRANJE" && vezani.Contains(o.IzvorID))).ToList();
                p.Preklapanje = TurnusPlan.ProveriOdsustvo(kod, od.Date, @do.Date, null, null, ostala, null);
                var novo = new OdsustvoRadnika { Izvor = "ZAHTEV", IzvorID = zahtevId, DeSifra = deSifra, Kod = kod, Od = od.Date, Do = @do.Date, Potvrdjeno = true };
                List<OdsustvoRadnika> posle = ostala.Concat(new[] { novo }).ToList();
                foreach (var x in RucniDani(c, null, deSifra, od, @do, posle, sada).Where(z => z.Item2 != null))
                    p.Rucni.Add(new RucniDanOdsustva
                    {
                        PlanID = x.Item1.ID, Datum = x.Item1.Datum, Tekst = TurnusPlan.Tekst(x.Item1.Tip, x.Item1.PraviloTip, x.Item1.Varijanta, x.Item1.Status, x.Item1.Od, x.Item1.Do),
                        Opis = x.Item1.Status != TurnusPlan.Planirano ? TurnusPlan.NazivStatusa(x.Item1.Status) : TurnusPlan.NazivUloge(x.Item1.Uloga), NovaOznaka = x.Item2
                    });
                DateTime prvi = od.Date < sada.Date ? sada.Date : od.Date;
                foreach (DanPlana d in DaniRadnikaZaZahtev(c, null, deSifra, prvi, @do).Where(d => d.JeSmena && d.Status != TurnusPlan.Otkazano && TurnusPlan.Otkljucan(d.Datum, d.Od, sada)))
                    p.Smene.Add(d.Datum.ToString("ddd dd.MM.", SrpskiIzmena) + " " + d.Tekst);
                return p;
            }
        }
    }
}
