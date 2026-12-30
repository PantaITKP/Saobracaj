using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.TmpPlan;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // „Uporedi sa planom operatike“: iste najave i lokomotive, jednom rasporedom iz teksta, a jednom kako bi ih rasporedio program.
    // Otvoren plan, isključene lokomotive i izuzeci se ne menjaju; oba plana se čuvaju kao nove verzije sa oznakom „poređenje“.
    public partial class frmTmpJobsPlan
    {
        private Button btnUporedi;

        private sealed class ZaPoredjenje
        {
            internal UlazPlana Ulaz;
            internal Dictionary<int, string> Genitivi;
            internal SifarnikOperatike Sifarnik;
            internal readonly HashSet<int> Procitani = new HashSet<int>();
        }

        private async Task Uporedi()
        {
            if (zauzeto || izvor == IzvorPlana.Cim) return;
            int? otvoren = izvor == IzvorPlana.Operatika && plan != null && plan.Operatika != null ? plan.ID : (int?)null;
            List<TmpPoredjenjeRepo.IzvorTeksta> tekstovi = null;
            await Radi("Čitanje plana operatike…", () => TmpPoredjenjeRepo.ImaTabele() ? TmpPoredjenjeRepo.Tekstovi(otvoren) : null, r => tekstovi = r ?? new List<TmpPoredjenjeRepo.IzvorTeksta> { null });
            if (tekstovi == null) return;
            if (tekstovi.Count == 1 && tekstovi[0] == null) { EkranOP.Poruka(this, "U bazi nema tabela za poređenje. Administrator baze treba da pokrene skriptu OP_957_tmpPlan_poredjenje.sql."); return; }
            if (tekstovi.Count == 0) { EkranOP.Poruka(this, "Nema teksta plana operatike ni u Planeru ni u Plan-Operatika."); return; }
            TmpPoredjenjeRepo.IzvorTeksta t = tekstovi[0];
            if (tekstovi.Count > 1)
                using (var d = new MaliDijalog("Uporedi sa planom operatike"))
                {
                    ComboBox c = d.Izbor("Tekst plana operatike", tekstovi.Select(x => x.Opis).ToArray());
                    if (!d.Prikazi(this)) return;
                    t = tekstovi[c.SelectedIndex];
                }

            ZaPoredjenje z = null;
            int dana = DanaUnazad;
            await Radi("Učitavanje podataka za poređenje…", () =>
            {
                var r = new ZaPoredjenje { Ulaz = TmpPlanUlazRepo.Ucitaj(DateTime.Now, dana, (n, s) => Javi(n, s), null, TmpPoredjenje.PeriodH, () => Vozila(true), IzvorPlana.Najava), Genitivi = TmpPlanUlazRepo.Genitivi() };
                r.Sifarnik = TmpPlanOperatikaRepo.Sifarnik(r.Ulaz, r.Genitivi);
                return r;
            }, r => z = r);
            if (z == null) return;

            TmpPoredjenje p;
            Func<List<IspravkaTeksta>, TmpPoredjenje> procitaj = isp => new TmpPoredjenje(TmpPlanOperatikaRepo.Procitaj(t.Tekst, z.Ulaz.Sada, z.Sifarnik, isp, z.Procitani), isp, z.Ulaz);
            try
            {
                using (var d = new DijalogPoredjenja(t.Opis, z.Ulaz, t.Ispravke.ToList(), procitaj))
                {
                    if (d.ShowDialog(this) != DialogResult.OK) { lblStanje.Text = "Poređenje je otkazano."; return; }
                    p = d.Poredjenje;
                }
            }
            catch (Exception ex) { EkranOP.Greska(this, ex); return; }

            Func<int, string> st = id => z.Ulaz.Kontekst.Naziv(id);
            Func<PlanTmp, string> tekst = x => new TmpTekst(x, id => z.Ulaz.Kontekst.Naziv(id), id => { string g; return z.Genitivi.TryGetValue(id, out g) ? g : z.Ulaz.Kontekst.Naziv(id); }, new OpcijeTeksta { Vremena = true, Osoblje = true }).Sve();
            double granica = z.Ulaz.Parametri.RacunMaxS;
            string iz = izvor;
            RezultatPoredjenja rez = null;
            int broj = 0;
            await Radi("Poređenje…", () =>
            {
                Func<bool> stani = () => { if (prekid) throw new OperationCanceledException(); return false; };
                p.Pripremi();
                PlanTmp c = p.RacunajCoveka(granica, (n, s) => Javi(n * 48 / 100, "Plan operatike: " + s), stani);
                PlanTmp g = p.RacunajProgram(granica, (n, s) => Javi(48 + n * 48 / 100, "Plan programa: " + s), stani);
                stani();
                c.DanaUnazad = g.DanaUnazad = dana;
                Javi(97, "Čuvanje oba plana…");
                var r = new RezultatPoredjenja(p, c, g, st);
                broj = TmpPoredjenjeRepo.Sacuvaj(r, t.Opis);
                rez = r;
                return TmpPlanRepo.Verzije(iz);
            }, v =>
            {
                if (izvor == iz) PrikaziVerzije(v, plan == null ? (int?)null : plan.ID);
                lblStanje.Text = "Poređenje je gotovo; oba plana su sačuvana kao nove verzije.";
                var f = new frmTmpPoredjenje(rez, broj, t.Opis, tekst(rez.Covek), tekst(rez.Program), st) { Icon = Icon };
                f.OtvoriZadatak += (x, rb, lok) => { var _ = OtvoriIzPoredjenja(f, x, rb, lok); };
                f.Show();
            }, true);
        }

        private async Task OtvoriIzPoredjenja(Form f, PlanTmp p, int rb, int? lok)
        {
            if (IsDisposed) { EkranOP.Poruka(f, "Forma tmpJOBS je zatvorena. Otvoriti je, pa u spisku verzija izabrati v" + p.Verzija + " (" + IzvorPlana.Naziv(p.Izvor) + ")."); return; }
            if (zauzeto) { EkranOP.Poruka(f, "Forma tmpJOBS trenutno računa ili učitava. Ponoviti kad završi."); return; }
            if (izvor != p.Izvor) await PromeniIzvor(p.Izvor);
            if (IsDisposed || izvor != p.Izvor) return;
            if (plan == null || plan.ID != p.ID)
            {
                await Radi("Učitavanje verzije…", () => TmpPlanRepo.Verzije(p.Izvor), v => PrikaziVerzije(v, p.ID));
                if (IsDisposed) return;
                await PrikaziVerziju();
            }
            if (IsDisposed || plan == null || plan.ID != p.ID) return;
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            tabovi.SelectedTab = stranaPlan;
            Izaberi(rb, lok, null);
            Activate();
        }
    }
}
