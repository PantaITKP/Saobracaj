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

        // Odobren zahtev za slobodan dan / godišnji (dbo.EvidencijaZahteva, Status 2) je odsustvo u planu kroz pogled OP_vOdsustvoPlan (izvor ZAHTEV, OP_065).
        // Ovde se ne pravi drugi red u OP_Odsustvo (bio bi duplikat istog odsustva): plan radnika se preračunava kao posle SacuvajOdsustvo
        // (redovi generatora od danas, ručni dani dobijaju oznaku), sa istorijom.
        //  proba = true: ništa se ne upisuje; vraća ručne dane (lista za potvrdu) i preklapanje sa drugim potvrđenim odsustvom (upozorenje kao OdsustvoTok).
        //  Pri probi zahtev još nije odobren, pa se odsustvo dodaje u spisak (izvor ZAHTEV, potvrđeno).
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
                List<OdsustvoRadnika> ostala = (sva ?? new List<OdsustvoRadnika>()).Where(o => !(o.Izvor == "ZAHTEV" && o.IzvorID == zahtevId)).ToList();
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

        // Primena posle odobrenja (zahtev je već Status 2, pa ga pogled vidi). Sopstvena transakcija: ako ne uspe, odobrenje ostaje (prompt 009, Faza 4).
        internal static RezultatOdsustva PrimeniOdobrenZahtev(int deSifra, DateTime od, DateTime @do, string opis, char uloga, DateTime sada)
        {
            return UTransakcijiOdsustva((c, tx) =>
            {
                if (!ImaOdsustva(c, tx)) throw new InvalidOperationException(PorukaSemaOdsustva);
                Db.Lock(c, tx, "OP_Osoba_" + deSifra);
                var rez = new RezultatOdsustva();
                using (IzmenaPlana.Podrazumevani(opis))
                {
                    List<OdsustvoRadnika> sva;
                    Odsustva(c, tx, new[] { deSifra }, new DateTime(1900, 1, 1), DateTime.MaxValue.Date).TryGetValue(deSifra, out sva);
                    List<Tuple<DanPlana, string>> rucni = RucniDani(c, tx, deSifra, od, @do, sva ?? new List<OdsustvoRadnika>(), sada);
                    PrimeniNaPlan(c, tx, deSifra, od.Date, @do.Date, rucni, uloga, sada, rez);
                }
                rez.Opis = opis;
                return rez;
            });
        }
    }
}
