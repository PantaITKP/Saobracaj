using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // tmpJOBS: operativni plan za 24 h iz poslova agenta (planiranje.tmpJobs). Plan je predlog i čuva se samo u tabelama planiranje.tmpPlan...
    // Račun, tekst i provere su u folderu TmpPlan (bez baze i ekrana), čitanje i upis u TmpPlanUlazRepo i TmpPlanRepo.
    // Ovaj fajl: učitavanje, račun i verzije; Prikaz: šta se vidi; Izmene: ručne izmene; Grafika: mapa i gantogrami.
    public partial class frmTmpJobsPlan : Saobracaj.Tema.BaseForm
    {
        // Isto pravo kao „CIM poslovi (test)“, pa se u dbo.Forme ništa ne upisuje.
        public static string code = "frmTmpJobs";
        public bool Pravo { get; }

        private UlazPlana ulaz;
        private TmpPlaner planer;
        private PlanTmp plan;
        // Izabrani izvor plana; svaki ima svoje verzije i svoj period, a prikaz i izmene su isti.
        private string izvor = IzvorPlana.Cim;
        private Dictionary<int, string> genitivi = new Dictionary<int, string>();
        private DataTable stanice;
        private bool zauzeto, punjenje;
        private volatile bool prekid;
        // Račun koji je prekinut izmenom perioda ili lokomotive ne ostavlja verziju, a nov kreće čim se stari zaustavi.
        private volatile bool odbaci;
        private bool racun, trazenRacun;

        public frmTmpJobsPlan()
        {
            InitializeComponent();
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(code);
        }

        private string Naziv(int? id) { return id.HasValue && ulaz != null ? ulaz.Kontekst.Naziv(id) : ""; }
        private string Genitiv(int id) { string g; return genitivi.TryGetValue(id, out g) ? g : Naziv(id); }
        private int DanaUnazad { get { return (int)numDana.Value; } }

        // ---------- rad van UI niti ----------

        private sealed class OdbijenaIzmena : Exception { internal OdbijenaIzmena(string razlog) : base(razlog) { } }

        // Jedan posao u jednom trenutku; forma ostaje živa, a dugmad koja menjaju plan čekaju kraj.
        private async Task<bool> Radi<T>(string sta, Func<T> posao, Action<T> gotovo, bool mozePrekid = false)
        {
            if (zauzeto) return false;
            zauzeto = true;
            prekid = false;
            Zauzeto(true, sta, mozePrekid);
            try
            {
                T r = await Task.Run(posao);
                if (IsDisposed) return false;
                zauzeto = false;
                Zauzeto(false, null, false);
                gotovo(r);
                return true;
            }
            catch (OperationCanceledException) { if (!IsDisposed) lblStanje.Text = "Prekinuto. Prikazan je prethodni plan."; }
            catch (OdbijenaIzmena ex) { if (!IsDisposed) EkranOP.Poruka(this, ex.Message); }
            catch (Exception ex) { if (!IsDisposed) EkranOP.Greska(this, ex); }
            finally
            {
                zauzeto = false;
                if (!IsDisposed)
                {
                    Zauzeto(false, null, false);
                    if (trazenRacun) { trazenRacun = false; BeginInvoke(new Action(ZatraziPlan)); }
                }
            }
            return false;
        }

        private void Javi(int procenat, string sta)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (!zauzeto) return;
                    trakaNapretka.Style = ProgressBarStyle.Continuous;
                    trakaNapretka.Value = Math.Max(0, Math.Min(100, procenat));
                    lblStanje.Text = sta;
                }));
            }
            catch (InvalidOperationException) { }   // forma se u međuvremenu zatvorila
        }

        // ---------- učitavanje i račun ----------

        private sealed class Ucitano
        {
            internal UlazPlana Ulaz;
            internal TmpPlaner Planer;
            internal PlanTmp Plan;
            internal Dictionary<int, string> Genitivi;
            internal DataTable Stanice, Verzije, Mreza;
            internal Dictionary<int, double[]> Koordinate;
        }

        // Pri otvaranju se koriste poslednje sačuvane GPS pozicije (servis odgovara i do 20 s); „Napravi plan“ čita sveže.
        // sati = period koji se planira; kad se prikazuje postojeći plan, važi njegov period.
        private Ucitano Citaj(int dana, bool svezGps, int? planId, double? sati = null, DateTime? pocetak = null)
        {
            string iz = izvor;
            if (!TmpPlanRepo.ImaTabele()) throw new InvalidOperationException("U bazi nema tabela operativnog plana. Administrator baze treba da pokrene skripte OP_950_tmpPlan.sql, OP_951_tmpPlan_v2.sql, OP_952_tmpPlan_v3.sql, OP_953_tmpPlan_v4.sql i OP_954_tmpPlan_v5.sql.");
            var r = new Ucitano { Ulaz = TmpPlanUlazRepo.Ucitaj(pocetak ?? DateTime.Now, dana, (n, s) => Javi(n, s), svezGps ? null : (Func<List<PozicijaLokomotive>>)GpsBaza.Poslednje, sati, () => Vozila(svezGps), iz) };
            r.Genitivi = TmpPlanUlazRepo.Genitivi();
            r.Stanice = StaniceRepo.ZaRutu();
            // Mreža za mapu se tokom rada ne menja, pa se čita jednom.
            r.Mreza = mreza ?? StaniceRepo.Veze();
            r.Koordinate = koordinate ?? StaniceRepo.Koordinate();
            r.Planer = new TmpPlaner(r.Ulaz);
            r.Verzije = TmpPlanRepo.Verzije(iz);
            if (planId == null && r.Verzije.Rows.Count > 0) planId = Convert.ToInt32(r.Verzije.Rows[0]["ID"]);
            if (planId > 0)
            {
                r.Plan = TmpPlanRepo.Ucitaj(planId.Value, r.Ulaz);
                r.Ulaz.PostaviPeriod(PeriodUlaza(r.Plan));
                PostaviVozove(r);
            }
            return r;
        }

        // Period plana iz teksta se računa posle zadataka, pa ulaz uvek ima najduži.
        private static double PeriodUlaza(PlanTmp p) { return p.Izvor == IzvorPlana.Operatika ? UlazPlana.NajduziPeriodH : p.PeriodH; }

        // Vozovi iz sačuvanog teksta: bez njih bi izmene i spisak poslova videli samo poslove iz baze.
        private static void PostaviVozove(Ucitano r) { if (r.Plan != null && r.Plan.Operatika != null) TmpPlanOperatikaRepo.PostaviVozove(r.Ulaz, r.Plan, r.Genitivi); }

        private void Preuzmi(Ucitano r)
        {
            ulaz = r.Ulaz;
            planer = r.Planer;
            genitivi = r.Genitivi;
            stanice = r.Stanice;
            mreza = r.Mreza;
            koordinate = r.Koordinate;
            if (r.Verzije != null) PrikaziVerzije(r.Verzije, r.Plan == null ? (int?)null : r.Plan.ID);
        }

        private async Task Otvori()
        {
            int dana = DanaUnazad;
            await Radi("Učitavanje poslova…", () => Citaj(dana, false, null), r =>
            {
                Preuzmi(r);
                ponisti.Clear();
                Prikazi(r.Plan);
                if (r.Plan == null)
                {
                    PostaviPeriod(r.Ulaz.Parametri.HorizontH);
                    lblStanje.Text = IzvorPlana.Naziv(izvor) + ": nijedan plan još nije napravljen. " + (izvor == IzvorPlana.Operatika ? "Kliknuti „Zalepi plan“ i nalepiti tekst." : "Izabrati period i kliknuti „Napravi plan“.");
                }
            });
        }

        // Drugi izvor: otvara se njegova poslednja verzija, bez računanja.
        private async Task PromeniIzvor(string novi)
        {
            if (novi == izvor || zauzeto) return;
            kasniPeriod.Stop();
            izvor = novi;
            plan = null;
            ponisti.Clear();
            razvijeni.Clear();
            izabranRB = izabranaLok = prikazanJob = null;
            izabranPrevoz = null;
            PrikaziIzvor();
            await Otvori();
        }

        // Izmena perioda ili lokomotive: nov račun odmah, a ako jedan već radi, on se prekida i odbacuje.
        private void ZatraziPlan()
        {
            if (IsDisposed || ulaz == null) return;
            if (!zauzeto) { var _ = NapraviPlan(); return; }
            trazenRacun = true;
            if (!racun) return;
            odbaci = prekid = true;
            lblStanje.Text = "Prekidanje računa zbog izmene…";
        }

        private async Task NapraviPlan()
        {
            if (zauzeto) return;
            if (izvor == IzvorPlana.Operatika) { if (plan != null && plan.Operatika != null) await NapraviIzTeksta(plan.Operatika, null); return; }
            int dana = DanaUnazad;
            double sati = PeriodH;
            PlanTmp stari = plan;
            racun = true;
            odbaci = trazenRacun = false;
            try { await Racunaj(dana, sati, stari); }
            finally { racun = false; }
        }

        private async Task Racunaj(int dana, double sati, PlanTmp stari)
        {
            await Radi("Učitavanje podataka…", () =>
            {
                Ucitano r = Citaj(dana, true, 0, sati);
                if (prekid) throw new OperationCanceledException();
                r.Ulaz.Fiksni = TmpIzmene.Fiksni(stari, r.Ulaz);
                r.Ulaz.FiksneVoznje = TmpIzmenePrevoza.Fiksne(stari, r.Ulaz);
                PlanTmp p = r.Planer.Napravi((n, s) => Javi(10 + n * 85 / 100, s), () => prekid);
                p.DanaUnazad = dana;
                if (odbaci) throw new OperationCanceledException();
                Javi(97, "Čuvanje plana…");
                TmpPlanRepo.Sacuvaj(p, "Napravljen plan" + (r.Ulaz.Fiksni.Count > 0 ? ", zadržano zaključanih i ručnih zadataka: " + r.Ulaz.Fiksni.Count : "") + (prekid ? " (račun prekinut)" : ""), odustani: () => odbaci);
                r.Plan = p;
                r.Verzije = TmpPlanRepo.Verzije(p.Izvor);
                return r;
            }, r =>
            {
                bool prekinut = prekid;
                Preuzmi(r);
                ponisti.Clear();
                Prikazi(r.Plan);
                if (prekinut) lblStanje.Text = "Račun je prekinut; prikazan je najbolji plan do tada. " + lblStanje.Text;
            }, true);
        }

        // „Zalepi plan“: pregled teksta, pa račun. Poslednji tekst sa ispravkama je već u prozoru.
        private async Task ZalepiPlan()
        {
            if (zauzeto || izvor != IzvorPlana.Operatika) return;
            if (ulaz == null) { await Otvori(); if (ulaz == null) return; }
            PlanTmp stari = plan;
            using (var d = new DijalogOperatika(ulaz, genitivi, stanice, x => Naziv(x), stari == null ? null : stari.Operatika))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                int rucnih = stari == null ? 0 : stari.Zadaci.Count(z => z.Fiksan && !z.Stajanje);
                if (rucnih > 0 && !EkranOP.Potvrdi(this, "Verzija v" + stari.Verzija + " ima ručno izmenjenih ili zaključanih taskova: " + rucnih + ". Plan se pravi iz teksta, pa te izmene ne prelaze u novu verziju; v" + stari.Verzija + " ostaje sačuvana.\n\nNapraviti plan?")) return;
                await NapraviIzTeksta(new TekstPlana { Tekst = d.Pregled.Tekst, Pocetak = d.Pregled.Pocetak, Ispravke = d.Ispravke }, d.Pocetak);
            }
        }

        // Tekst se sa istim ispravkama čita ponovo uz sveže podatke: ako je lokomotiva u međuvremenu otišla, prva vožnja kreće odatle gde je sada.
        // Bez početka (lokomotiva isključena ili vraćena, nov telegram) plan počinje sada.
        private async Task NapraviIzTeksta(TekstPlana tekst, DateTime? pocetak)
        {
            if (zauzeto) return;
            int dana = DanaUnazad;
            racun = true;
            odbaci = trazenRacun = false;
            try
            {
                await Radi("Učitavanje podataka…", () =>
                {
                    DateTime od = pocetak ?? (tekst.Pocetak > DateTime.Now ? tekst.Pocetak : DateTime.Now);
                    Ucitano r = Citaj(dana, true, 0, UlazPlana.NajduziPeriodH, od);
                    if (prekid) throw new OperationCanceledException();
                    PregledOperatike t = TmpPlanOperatikaRepo.Procitaj(tekst.Tekst, tekst.Pocetak, TmpPlanOperatikaRepo.Sifarnik(r.Ulaz, r.Genitivi), tekst.Ispravke, new HashSet<int>());
                    r.Ulaz.PostaviTekst(t);
                    PlanTmp p = r.Planer.IzTeksta(t, tekst.Ispravke, (n, s) => Javi(10 + n * 85 / 100, s), () => prekid);
                    p.DanaUnazad = dana;
                    if (odbaci) throw new OperationCanceledException();
                    Javi(97, "Čuvanje plana…");
                    TmpPlanOperatikaRepo.ZapamtiPojmove(tekst.Ispravke);
                    TmpPlanRepo.Sacuvaj(p, "Napravljen plan iz teksta" + (prekid ? " (račun prekinut)" : ""), odustani: () => odbaci);
                    r.Plan = p;
                    r.Verzije = TmpPlanRepo.Verzije(p.Izvor);
                    return r;
                }, r =>
                {
                    bool prekinut = prekid;
                    Preuzmi(r);
                    ponisti.Clear();
                    Prikazi(r.Plan);
                    if (prekinut) lblStanje.Text = "Račun je prekinut; prikazan je najbolji plan do tada. " + lblStanje.Text;
                }, true);
            }
            finally { racun = false; }
        }

        // Sveži podaci o poslovima i lokomotivama, isti zadaci: vremena, osoblje i provere ponovo.
        private async Task Preracunaj()
        {
            if (!MozeIzmena()) return;
            int dana = plan.DanaUnazad;
            PlanTmp stari = plan;
            await Radi("Preračun…", () =>
            {
                Ucitano r = Citaj(dana, false, 0, PeriodUlaza(stari));
                r.Plan = stari.Kopija();
                PostaviVozove(r);
                OsveziLokomotive(r.Plan, r.Ulaz);
                r.Planer.Preracunaj(r.Plan);
                TmpPlanRepo.Sacuvaj(r.Plan, "Preračunat plan");
                return r;
            }, r =>
            {
                r.Verzije = null;
                Preuzmi(r);
                Zapamti(stari, "preračun", null);
                Prikazi(r.Plan);
            });
        }

        // Pozicije sa forme važe za plan samo kad ih je korisnik upisao: GPS se od pravljenja plana već pomerio.
        private static void OsveziLokomotive(PlanTmp p, UlazPlana u)
        {
            foreach (LokomotivaPlana l in p.Lokomotive.ToList())
            {
                LokomotivaPlana n = u.Lokomotive.FirstOrDefault(x => x.ID == l.ID);
                if (n == null || n.IzvorPozicije != "RUCNO" || (l.IzvorPozicije == "RUCNO" && l.StanicaID == n.StanicaID)) continue;
                LokomotivaPlana k = n.Kopija();
                k.Napomena = l.Napomena;
                p.Lokomotive[p.Lokomotive.IndexOf(l)] = k;
            }
        }

        // ---------- verzije ----------

        private void PrikaziVerzije(DataTable t, int? izabrana)
        {
            punjenje = true;
            var v = new DataTable();
            v.Columns.Add("ID", typeof(int));
            v.Columns.Add("Naziv");
            foreach (DataRow r in t.Rows)
                v.Rows.Add(r["ID"], "v" + r["Verzija"] + " · " + Convert.ToDateTime(r["Kreirano"]).ToString("dd.MM. HH:mm") + " · " + (Convert.ToString(r["Status"]) == "POTVRDJEN" ? "potvrđen" : "nacrt") + " · " + r["PeriodH"] + " h · " + r["Isplanirano"] + "/" + r["Poslova"] + (r.IsNull("Napomena") || Convert.ToString(r["Napomena"]).Trim().Length == 0 ? "" : " · " + Convert.ToString(r["Napomena"]).Trim()));
            cboVerzija.DisplayMember = "Naziv";
            cboVerzija.ValueMember = "ID";
            cboVerzija.DataSource = v;
            if (izabrana.HasValue) cboVerzija.SelectedValue = izabrana.Value; else cboVerzija.SelectedIndex = -1;
            punjenje = false;
        }

        private async Task PrikaziVerziju()
        {
            if (punjenje || zauzeto || cboVerzija.SelectedValue == null || ulaz == null) return;
            int id = Convert.ToInt32(cboVerzija.SelectedValue);
            if (plan != null && plan.ID == id) return;
            UlazPlana u = ulaz;
            bool ok = await Radi("Učitavanje verzije…", () =>
            {
                PlanTmp p = TmpPlanRepo.Ucitaj(id, u);
                if (p.Operatika != null) TmpPlanOperatikaRepo.PostaviVozove(u, p, genitivi);
                return p;
            }, p => { ponisti.Clear(); u.PostaviPeriod(PeriodUlaza(p)); Prikazi(p); });
            if (!ok && !IsDisposed && plan != null) { punjenje = true; cboVerzija.SelectedValue = plan.ID; punjenje = false; }
        }

        private async Task Potvrdi()
        {
            if (plan == null || plan.Potvrdjen) return;
            int krsenja = plan.Problemi.Count(x => x.Vrsta == VrstaProblema.Krsenje && !TmpRasporedTeksta.Upozorenje(x)), izTeksta = plan.Problemi.Count(TmpRasporedTeksta.Upozorenje);
            if (!EkranOP.Potvrdi(this, "Potvrditi " + (plan.Izvor == IzvorPlana.Cim ? "plan" : IzvorPlana.Naziv(plan.Izvor)) + " v" + plan.Verzija + "?" + (krsenja > 0 ? "\n\nPlan ima " + krsenja + " kršenja pravila (tab Problemi)." : "") + (izTeksta > 0 ? "\n\nUpozorenja za ono što piše u tekstu: " + izTeksta + " (tab Problemi)." : "") + (plan.Mere.Nepopunjeno > 0 ? "\nNepopunjenih mesta osoblja: " + plan.Mere.Nepopunjeno + "." : "")
                + "\n\nPotvrđen plan se više ne menja; za izmene se pravi nova verzija. Radni nalozi i taskovi se ne prave.")) return;
            PlanTmp p = plan;
            await Radi("Potvrda plana…", () => { TmpPlanRepo.Potvrdi(p); return TmpPlanRepo.Verzije(p.Izvor); }, t =>
            {
                ponisti.Clear();
                PrikaziVerzije(t, p.ID);
                Prikazi(p);
            });
        }
    }
}
