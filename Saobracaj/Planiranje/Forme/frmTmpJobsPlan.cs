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
        private Dictionary<int, string> genitivi = new Dictionary<int, string>();
        private DataTable stanice;
        private bool zauzeto, punjenje;
        private volatile bool prekid;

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
                if (!IsDisposed) Zauzeto(false, null, false);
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
        private Ucitano Citaj(int dana, bool svezGps, int? planId)
        {
            if (!TmpPlanRepo.ImaTabele()) throw new InvalidOperationException("U bazi nema tabela operativnog plana. Administrator baze treba da pokrene skripte OP_950_tmpPlan.sql i OP_951_tmpPlan_v2.sql.");
            var r = new Ucitano { Ulaz = TmpPlanUlazRepo.Ucitaj(DateTime.Now, dana, (n, s) => Javi(n, s), svezGps ? null : (Func<List<PozicijaLokomotive>>)GpsBaza.Poslednje) };
            r.Genitivi = TmpPlanUlazRepo.Genitivi();
            r.Stanice = StaniceRepo.ZaRutu();
            // Mreža za mapu se tokom rada ne menja, pa se čita jednom.
            r.Mreza = mreza ?? StaniceRepo.Veze();
            r.Koordinate = koordinate ?? StaniceRepo.Koordinate();
            r.Planer = new TmpPlaner(r.Ulaz);
            r.Verzije = TmpPlanRepo.Verzije();
            if (planId == null && r.Verzije.Rows.Count > 0) planId = Convert.ToInt32(r.Verzije.Rows[0]["ID"]);
            if (planId > 0) r.Plan = TmpPlanRepo.Ucitaj(planId.Value, r.Ulaz);
            return r;
        }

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
                if (r.Plan == null) lblStanje.Text = "Nijedan plan još nije napravljen. Kliknuti „Napravi plan“.";
            });
        }

        private async Task NapraviPlan()
        {
            int dana = DanaUnazad;
            PlanTmp stari = plan;
            await Radi("Učitavanje podataka…", () =>
            {
                Ucitano r = Citaj(dana, true, 0);
                if (prekid) throw new OperationCanceledException();
                r.Ulaz.Fiksni = TmpIzmene.Fiksni(stari, r.Ulaz);
                PlanTmp p = r.Planer.Napravi((n, s) => Javi(10 + n * 85 / 100, s), () => prekid);
                p.DanaUnazad = dana;
                Javi(97, "Čuvanje plana…");
                TmpPlanRepo.Sacuvaj(p, "Napravljen plan" + (r.Ulaz.Fiksni.Count > 0 ? ", zadržano zaključanih i ručnih zadataka: " + r.Ulaz.Fiksni.Count : "") + (prekid ? " (račun prekinut)" : ""));
                r.Plan = p;
                r.Verzije = TmpPlanRepo.Verzije();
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

        // Sveži podaci o poslovima i lokomotivama, isti zadaci: vremena, osoblje i provere ponovo.
        private async Task Preracunaj()
        {
            if (!MozeIzmena()) return;
            int dana = plan.DanaUnazad;
            PlanTmp stari = plan;
            await Radi("Preračun…", () =>
            {
                Ucitano r = Citaj(dana, false, 0);
                r.Plan = stari.Kopija();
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
                v.Rows.Add(r["ID"], "v" + r["Verzija"] + " · " + Convert.ToDateTime(r["Kreirano"]).ToString("dd.MM. HH:mm") + " · " + (Convert.ToString(r["Status"]) == "POTVRDJEN" ? "potvrđen" : "nacrt") + " · " + r["Isplanirano"] + "/" + r["Poslova"]);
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
            bool ok = await Radi("Učitavanje verzije…", () => TmpPlanRepo.Ucitaj(id, u), p => { ponisti.Clear(); Prikazi(p); });
            if (!ok && !IsDisposed && plan != null) { punjenje = true; cboVerzija.SelectedValue = plan.ID; punjenje = false; }
        }

        private async Task Potvrdi()
        {
            if (plan == null || plan.Potvrdjen) return;
            int krsenja = plan.Problemi.Count(x => x.Vrsta == VrstaProblema.Krsenje);
            if (!EkranOP.Potvrdi(this, "Potvrditi plan v" + plan.Verzija + "?" + (krsenja > 0 ? "\n\nPlan ima " + krsenja + " kršenja pravila (tab Problemi)." : "") + (plan.Mere.Nepopunjeno > 0 ? "\nNepopunjenih mesta osoblja: " + plan.Mere.Nepopunjeno + "." : "")
                + "\n\nPotvrđen plan se više ne menja; za izmene se pravi nova verzija. Radni nalozi i taskovi se ne prave.")) return;
            PlanTmp p = plan;
            await Radi("Potvrda plana…", () => { TmpPlanRepo.Potvrdi(p); return TmpPlanRepo.Verzije(); }, t =>
            {
                ponisti.Clear();
                PrikaziVerzije(t, p.ID);
                Prikazi(p);
            });
        }
    }
}
