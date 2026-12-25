using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;
using ContextMenuStrip = Saobracaj.Lokalizacija.PrevedeniMeni;

namespace Saobracaj.Planiranje.Forme
{
    // Tabovi Generisanje i Pregled (KP-26-12-09-Turnusi generisanje):
    //  - Generisanje: matična stanica, datum početka (OP_TurnusStanica), „Generiši (tekući + sledeći mesec)“, gantogram plana sa izmenama
    //    (desni klik: dan / noć, potvrdi, otkaži, vrati na plan, napomena; ± pomak radnika) i proverom ograničenja nad stvarnim planom;
    //  - Pregled: prošli meseci po stanici u trenutku generisanja, samo čitanje.
    public partial class frmOPTurnusi
    {
        private static readonly CultureInfo SrpskiPlan = CultureInfo.GetCultureInfo("sr-Latn-RS");

        private readonly ComboBox cmbStanicaPlana = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
        // OP_077: grupa generisanja i pregleda – po matičnoj stanici ili po OJ (izbor i poslednja stanica se pamte, PamcenjeTurnusa).
        private readonly ComboBox cmbVrstaPlana = NovaVrsta();
        private readonly ComboBox cmbVrstaPregleda = NovaVrsta();
        private readonly Label lblStanicaPlana = new Label { Text = "Matična stanica" };
        private readonly Label lblStanicaPregleda = new Label { Text = "Matična stanica" };
        private bool pamcenjeUcitano;
        private char VrstaPlana { get { return cmbVrstaPlana.SelectedIndex == 1 ? GrupaTurnusa.OJ : GrupaTurnusa.Maticna; } }
        private char VrstaPregleda { get { return cmbVrstaPregleda.SelectedIndex == 1 ? GrupaTurnusa.OJ : GrupaTurnusa.Maticna; } }

        private static ComboBox NovaVrsta()
        {
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
            c.Items.AddRange(new object[] { "Po matičnoj stanici", "Po OJ" });
            c.SelectedIndex = 0;
            return c;
        }
        private readonly DateTimePicker dtPocetakPlana = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy", Width = 110 };
        private readonly ComboBox cmbUloga = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
        private readonly Label lblStanjePlana = new Label { AutoSize = true };
        private readonly PlanTurnusaPanel planGen = new PlanTurnusaPanel();
        private readonly List<Control> dugmadPlana = new List<Control>();
        private bool punimStanicePlana;
        private bool imaPlan;
        private TurnusPlanRepo.PodaciPrikaza podaciGen;

        // Ručne izmene predloga (KP-26-12-10): pomeranje ◀ ▶, zamena prevlačenjem, poništavanje u sesiji forme.
        private readonly Button btnPomeriLevo = EkranOP.Dugme("◀ Pomeri", null);
        private readonly Button btnPomeriDesno = EkranOP.Dugme("Pomeri ▶", null);
        private readonly Button btnPonisti = EkranOP.Dugme("Poništi (Ctrl+Z)", null);
        private readonly Button btnPonovi = EkranOP.Dugme("Ponovi (Ctrl+Y)", null);
        private readonly Label lblIzmena = new Label { AutoSize = true };
        private readonly Stack<StanjePlana> ponistiPlan = new Stack<StanjePlana>();
        private readonly Stack<StanjePlana> ponoviPlan = new Stack<StanjePlana>();
        private Obim? obimPomeranja, obimZamene;     // „Ne pitaj ponovo u ovoj sesiji“
        private bool radiIzmena;

        private enum Obim { Odustao, OdOvogDana, SamoOvajDan }

        private readonly ComboBox cmbMesecPregleda = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
        private readonly ComboBox cmbStanicaPregleda = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240 };
        private readonly PlanTurnusaPanel planPregled = new PlanTurnusaPanel { PraznaPoruka = "Nema plana za izabrani mesec i stanicu." };
        private bool punimPregled;

        // Tabovi forme (Osoblje → Turnus radnika → „Otvori na Turnusima“ bira Generisanje ili Pregled).
        private readonly TabControl tabPlana = new TabControl { Dock = DockStyle.Fill };
        private readonly TabPage stranaGenerisanje = new TabPage("Generisanje");
        private readonly TabPage stranaPregled = new TabPage("Pregled");
        // Traženi radnik posle učitavanja (stanica, mesec pregleda, radnik, dan).
        private int? trazenaStanica, trazenaStanicaPregleda, trazeniRadnik;
        private DateTime? trazeniMesecPregleda;
        private DateTime trazeniDan;

        private static DateTime Danas { get { return DateTime.Today; } }
        private static DateTime Sada { get { return DateTime.Now; } }

        private sealed class StavkaMeseca
        {
            internal DateTime Mesec;
            public override string ToString() { return SrpskiPlan.DateTimeFormat.GetMonthName(Mesec.Month) + " " + Mesec.Year; }
        }

        private sealed class StavkaStanice
        {
            internal int ID;
            internal string Naziv;
            public override string ToString() { return Naziv; }
        }

        // ---------- Izgled ----------

        private Control NapraviTabGenerisanje()
        {
            var kart = new KarticaPolja("Generisanje plana po matičnoj stanici ili OJ");
            cmbUloga.Items.AddRange(new object[] { "Planer", "Radnik" });
            Saobracaj.Lokalizacija.Prevodilac.Lista(cmbUloga);
            cmbUloga.SelectedIndex = 0;
            cmbVrstaPlana.SelectedIndex = PamcenjeTurnusa.Vrsta("VrstaPlana") == GrupaTurnusa.OJ ? 1 : 0;
            lblStanicaPlana.Text = VrstaPlana == GrupaTurnusa.OJ ? "OJ" : "Matična stanica";
            kart.Polje(new Label { Text = "Grupa" }, cmbVrstaPlana);
            kart.Polje(lblStanicaPlana, cmbStanicaPlana);
            kart.Polje(new Label { Text = "Datum početka" }, dtPocetakPlana);
            kart.Polje(new Label { Text = "Promenu traži" }, cmbUloga);
            kart.Cekiranja(chkGenMasinovodje, chkGenOstalo);   // 020 (D): filter prikaza po zvanju
            chkGenMasinovodje.CheckedChanged += (s, e) => { var _ = OsveziPlan(); };
            chkGenOstalo.CheckedChanged += (s, e) => { var _ = OsveziPlan(); };
            Control[] d =
            {
                EkranOP.Dugme("Generiši (tekući + sledeći mesec)", (s, e) => { var _ = GenerisiPlan(); }),
                EkranOP.Dugme("Osveži", (s, e) => { var _ = OsveziStanicePlana(); }),
                EkranOP.Dugme("Osveži odsustva", (s, e) => { var _ = OsveziOdsustva(); })
            };
            var dl = d.ToList();
            DodajObjavu(kart, dl);   // 009: „Objavi zaposlenima” (samo uz KpServer:Enabled)
            d = dl.ToArray();
            dugmadPlana.AddRange(d);
            kart.Dugmad(d);
            btnPomeriLevo.Click += (s, e) => PomeriIzabrano(-1);
            btnPomeriDesno.Click += (s, e) => PomeriIzabrano(1);
            btnPonisti.Click += (s, e) => { var _ = VratiIzmenu(ponistiPlan, ponoviPlan); };
            btnPonovi.Click += (s, e) => { var _ = VratiIzmenu(ponoviPlan, ponistiPlan); };
            kart.Dugmad(btnPomeriLevo, btnPomeriDesno, btnPonisti, btnPonovi);
            kart.Tekst(lblStanjePlana);
            kart.Tekst(lblIzmena);
            if (objavaUkljucena) kart.Tekst(lblObjava);
            kart.Tekst(new Label { Text = "Klik bira dan; ◀ ▶ ili Ctrl+← / Ctrl+→ pomeraju smenu, prevlačenje levo/desno pomera za više dana, prevlačenje na drugog radnika menja smene. " +
                                         "Posle izmene: „od ovog dana nadalje“ (turnus radnika nastavlja od nove pozicije, i u dopuni narednih meseci) ili „samo ovaj dan“. " +
                                         "Prošli dani su zaključani; današnja smena može da se menja (uz razlog). Ctrl+Z / Ctrl+Y poništavaju i ponavljaju izmene do zatvaranja forme. " +
                                         "Desni klik: promeni u → (pravilo dana; Ctrl / Shift + klik bira više dana radnika), dan / noć, potvrdi, otkaži, vrati na plan, vrati na predlog od ovog dana, napomena, " +
                                         "odsustvo (godišnji, slobodan, lekarski, bolovanje, ostalo). Ručno promenjen dan (tačka) ne prepisuju generisanje, dopuna, pomeranje ni odsustva. " +
                                         "Šrafirano sa isprekidanim okvirom = odsustvo zahtevano, nije odobreno (smena ostaje); „Osveži odsustva“ usklađuje plan sa odobrenim odsustvima. " +
                                         "Dan odsustva nema smenu (ciklus teče dalje), ne hvata se i na njega se ne prevlači; crven / narandžast radnik = lekarski istekao / ističe u 30 dana. " +
                                         "Narandžast okvir = prekršaj ograničenja (upozorenje), ljubičast = ručna izmena koja se ne slaže sa predlogom; red D / N dole: crveno = dan bez dnevne ili noćne." });
            cmbStanicaPlana.SelectedIndexChanged += (s, e) =>
            {
                if (punimStanicePlana) return;
                var st0 = cmbStanicaPlana.SelectedItem as StanicaTurnusa;
                if (st0 != null) PamcenjeTurnusa.Upisi("StanicaPlana", st0.ID);
                PostaviDatumStanice();
                var _ = OsveziPlan();
            };
            cmbVrstaPlana.SelectedIndexChanged += (s, e) =>
            {
                if (punimStanicePlana) return;
                PamcenjeTurnusa.Upisi("VrstaPlana", VrstaPlana.ToString());
                lblStanicaPlana.Text = VrstaPlana == GrupaTurnusa.OJ ? "OJ" : "Matična stanica";
                cmbStanicaPlana.Items.Clear();
                var _ = OsveziStanicePlana();
            };
            planGen.Uredjivanje = true;
            planGen.DesniKlik += MeniDana;
            planGen.PomakKlik += (red, smer) => { var _ = PromeniPomak(red, smer); };
            planGen.IzborPromenjen += AzurirajDugmadIzmene;
            planGen.OpisCilja = OpisCilja;
            planGen.ZabranaCilja = ZabranaCilja;
            planGen.Prevuceno += (izRed, izDan, uRed, uDan) => { var _ = Prevuceno(izRed, izDan, uRed, uDan); };
            planGen.Precica += k =>
            {
                if (k == Keys.Left) PomeriIzabrano(-1);
                else if (k == Keys.Right) PomeriIzabrano(1);
                else if (k == Keys.Z) { var _ = VratiIzmenu(ponistiPlan, ponoviPlan); }
                else if (k == Keys.Y) { var _ = VratiIzmenu(ponoviPlan, ponistiPlan); }
            };
            AzurirajDugmadIzmene();
            PostaviPotvrduTurnusa();
            return Strana(kart, planGen, "Kod kuće (turnus sa stavkom „jednom“): jedan pun blok po kalendarskom mesecu, počinje dan posle noćne. " + KodKuce.Objasnjenje +
                                         "  Potvrđen dan (✓, deblji okvir) je zaključan – skini potvrdu (Osoblje ili Turnusi) da bi menjao; promena današnjeg dana traži razlog.");
        }

        private Control NapraviTabPregled()
        {
            var kart = new KarticaPolja("Pregled prošlih meseci");
            kart.Polje(new Label { Text = "Mesec" }, cmbMesecPregleda);
            cmbVrstaPregleda.SelectedIndex = PamcenjeTurnusa.Vrsta("VrstaPregleda") == GrupaTurnusa.OJ ? 1 : 0;
            lblStanicaPregleda.Text = VrstaPregleda == GrupaTurnusa.OJ ? "OJ" : "Matična stanica";
            kart.Polje(new Label { Text = "Grupa" }, cmbVrstaPregleda);
            kart.Polje(lblStanicaPregleda, cmbStanicaPregleda);
            kart.Dugmad(EkranOP.Dugme("Osveži", (s, e) => { var _ = OtvorenPregled(); }));
            kart.Cekiranja(chkPregMasinovodje, chkPregOstalo);   // 020 (D)
            chkPregMasinovodje.CheckedChanged += (s, e) => { var _ = OsveziPregled(); };
            chkPregOstalo.CheckedChanged += (s, e) => { var _ = OsveziPregled(); };
            kart.Tekst(new Label { Text = "Samo čitanje. Stanica je ona iz plana u trenutku generisanja (radnik koji je promenio matičnu ostaje u pregledu stare stanice); " +
                                         "po OJ – OJ upisan u plan (OP_077), za starije dane trenutni OJ radnika. " +
                                         "Na kraju reda: odrađene smene (bez otkazanih), otkazane i minimum mesečnog pravila." });
            cmbMesecPregleda.SelectedIndexChanged += (s, e) => { if (!punimPregled) { var _ = OsveziStanicePregleda(); } };
            cmbStanicaPregleda.SelectedIndexChanged += (s, e) =>
            {
                if (punimPregled) return;
                var st0 = cmbStanicaPregleda.SelectedItem as StavkaStanice;
                if (st0 != null) PamcenjeTurnusa.Upisi("StanicaPregleda", st0.ID);
                var _ = OsveziPregled();
            };
            cmbVrstaPregleda.SelectedIndexChanged += (s, e) =>
            {
                if (punimPregled) return;
                PamcenjeTurnusa.Upisi("VrstaPregleda", VrstaPregleda.ToString());
                lblStanicaPregleda.Text = VrstaPregleda == GrupaTurnusa.OJ ? "OJ" : "Matična stanica";
                var _ = OsveziStanicePregleda();
            };
            return Strana(kart, planPregled);
        }

        // Kartica gore, gantogram u sredini, legenda dole.
        private static Control Strana(KarticaPolja kart, Control sadrzaj, string napomena = null)
        {
            var p = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Pozadina };
            var legenda = new LegendaPlana { Dock = DockStyle.Bottom, Height = Theme.Dp(66) };
            sadrzaj.Dock = DockStyle.Fill;
            kart.Dock = DockStyle.Top;
            p.Controls.Add(sadrzaj);
            // Napomena pored (iznad) legende – OP_066: objašnjenje rasporeda „kod kuće“.
            if (napomena != null)
                p.Controls.Add(new Label { Text = napomena, Dock = DockStyle.Bottom, Height = Theme.Dp(34), AutoSize = false, ForeColor = Theme.TekstSporedni,
                                           Padding = new Padding(Theme.Dp(8), Theme.Dp(2), Theme.Dp(8), 0) });
            p.Controls.Add(legenda);
            p.Controls.Add(kart);
            p.Resize += (s, e) => { if (p.ClientSize.Width > 0) kart.Height = kart.Rasporedi(p.ClientSize.Width); };
            return p;
        }

        // ---------- Automatska dopuna ----------

        // Pri otvaranju forme: samo nedostajući dani tekućeg i sledećeg meseca za stanice sa planom; greška samo u log.
        private async Task DopuniPlanTiho()
        {
            try
            {
                int n = await Task.Run(() => TurnusPlanRepo.DopuniSve(Danas, OperationalDiagnostics.Write));
                if (n > 0) { OperationalDiagnostics.Write("Turnus plan: forma Turnusi dopunila " + n + " dana."); ObavestenjePlana.Javi(null); }
            }
            catch (Exception ex)
            {
                OperationalDiagnostics.Write("Turnus plan (forma Turnusi): " + ex.Message);
            }
        }

        // ---------- Generisanje ----------

        private async Task OtvorenGenerisanje()
        {
            if (cmbStanicaPlana.Items.Count == 0) await OsveziStanicePlana();
        }

        private async Task OsveziStanicePlana()
        {
            int? izabrana = trazenaStanica ?? (cmbStanicaPlana.SelectedItem as StanicaTurnusa)?.ID;
            if (!izabrana.HasValue && !pamcenjeUcitano) izabrana = PamcenjeTurnusa.Broj("StanicaPlana");
            pamcenjeUcitano = true;
            trazenaStanica = null;
            char vrsta = VrstaPlana;
            await EkranOP.Ucitaj(this, () =>
            {
                bool sema = TurnusPlanRepo.ImaPlan();
                return new { Sema = sema, Stanice = sema ? TurnusPlanRepo.Stanice(vrsta) : new List<StanicaTurnusa>() };
            }, p =>
            {
                imaPlan = p.Sema;
                foreach (Control b in dugmadPlana) b.Enabled = imaPlan;
                if (!imaPlan) { lblStanjePlana.Text = TurnusPlanRepo.PorukaSema; return; }
                punimStanicePlana = true;
                try
                {
                    cmbStanicaPlana.Items.Clear();
                    foreach (StanicaTurnusa s in p.Stanice) cmbStanicaPlana.Items.Add(s);
                    // Izbor ostaje; inače prva stanica sa planom, pa prva sa turnusom.
                    StanicaTurnusa st = p.Stanice.FirstOrDefault(x => x.ID == izabrana) ?? p.Stanice.FirstOrDefault(x => x.DatumPocetka.HasValue)
                                        ?? p.Stanice.FirstOrDefault(x => x.SaTurnusom > 0) ?? p.Stanice.FirstOrDefault();
                    if (st != null) cmbStanicaPlana.SelectedItem = st;
                }
                finally { punimStanicePlana = false; }
                PostaviDatumStanice();
                var _ = OsveziPlan();
            });
        }

        private void PostaviDatumStanice()
        {
            var st = cmbStanicaPlana.SelectedItem as StanicaTurnusa;
            dtPocetakPlana.Value = st != null && st.DatumPocetka.HasValue ? st.DatumPocetka.Value : Danas;
            lblStanjePlana.Text = st == null ? "Nema stanice sa aktivnim radnicima."
                : st.DatumPocetka.HasValue ? "Plan postoji od " + st.DatumPocetka.Value.ToString("dd.MM.yyyy.") + "; radnika sa turnusom: " + st.SaTurnusom + "."
                : "Stanica još nema plan; radnika sa turnusom: " + st.SaTurnusom + ". Generiši upisuje datum početka i pomake.";
        }

        private async Task OsveziPlan()
        {
            var st = cmbStanicaPlana.SelectedItem as StanicaTurnusa;
            if (st == null || !imaPlan) { planGen.Pokrivenost = null; planGen.Postavi(Danas, 1, Danas, null); return; }
            DateTime od = TurnusPlanRepo.PrviTekuceg(Danas), @do = TurnusPlanRepo.KrajSledeceg(Danas);
            Dictionary<Tuple<int, DateTime>, string> promene = null;
            await EkranOP.Ucitaj(this, () =>
            {
                TurnusPlanRepo.PodaciPrikaza x = TurnusPlanRepo.ZaGenerisanje(st.Kljuc, od, @do);
                promene = TurnusPlanRepo.PromenePerioda(x.Radnici.Select(r => r.DeSifra).ToList(), od, @do, 6);
                return x;
            }, p =>
            {
                if (!(cmbStanicaPlana.SelectedItem is StanicaTurnusa) || ((StanicaTurnusa)cmbStanicaPlana.SelectedItem).Kljuc != st.Kljuc) return;
                podaciGen = p;
                List<RedPlanaTurnusa> sviRedovi = Redovi(p, od, @do, true, Sada);
                // 020 (D): filter po zvanju samo za prikaz; pokrivenost (D / N) se računa nad svima.
                List<RedPlanaTurnusa> redovi = PoZvanju(p, sviRedovi, chkGenMasinovodje.Checked, chkGenOstalo.Checked);
                // OP_066: poslednje promene dana u tooltipu ćelije.
                if (promene != null)
                    foreach (RedPlanaTurnusa red in redovi)
                        foreach (var c in red.Dani)
                        {
                            string t;
                            if (promene.TryGetValue(Tuple.Create(red.DeSifra, c.Key.Date), out t)) c.Value.Promene = t;
                        }
                planGen.Pokrivenost = Pokrivenost(sviRedovi, p, od, @do);
                planGen.Postavi(od, (@do - od).Days, Danas, redovi);
                IzaberiTrazenog(planGen);
                var __ = OsveziObjavu();
            });
        }

        private async Task GenerisiPlan()
        {
            var st = cmbStanicaPlana.SelectedItem as StanicaTurnusa;
            if (st == null) { EkranOP.Poruka(this, "Izaberite " + (st == null && VrstaPlana == GrupaTurnusa.OJ ? "OJ." : "matičnu stanicu.")); return; }
            if (st.SaTurnusom == 0) { EkranOP.Poruka(this, "Stanica nema radnika sa turnusom (Osoblje → kolona Turnus)."); return; }
            DateTime pocetak = dtPocetakPlana.Value.Date;
            if (st.DatumPocetka.HasValue && st.DatumPocetka.Value != pocetak &&
                !EkranOP.Potvrdi(this, "Stanica već ima plan sa datumom početka " + st.DatumPocetka.Value.ToString("dd.MM.yyyy.") + ". Promeniti datum početka na " +
                                       pocetak.ToString("dd.MM.yyyy.") + "? Budući dani koje je napravio generator biće ponovo izračunati; ručne izmene i prošli dani ostaju."))
                return;
            PromenePlana proba = null;
            await EkranOP.Ucitaj(this, () => TurnusPlanRepo.Proba(st.Kljuc, pocetak, Danas), p => proba = p);
            if (proba == null) return;
            // OP_077: radnik ima jedan plan – radnici već generisani u drugoj grupi (po OJ / po matičnoj) prelaze u ovu grupu tek posle potvrde.
            if (proba.IzDrugeGrupe.Count > 0 &&
                !EkranOP.Potvrdi(this, "Ovi radnici su već generisani u drugoj grupi (" + proba.IzDrugeGrupe.Count + "):\n" +
                                       string.Join("\n", proba.IzDrugeGrupe.Take(25).ToArray()) + (proba.IzDrugeGrupe.Count > 25 ? "\n…" : "") +
                                       "\n\nRadnik ima jedan plan. Posle potvrde od sutra važe datum početka " + pocetak.ToString("dd.MM.yyyy.") + " i nov pomak " +
                                       (st.Vrsta == GrupaTurnusa.OJ ? "po OJ „" : "po matičnoj stanici „") + st.Naziv + "“; prošli i današnji dan ostaju, ručne izmene se ne diraju. Nastaviti?"))
                return;
            if (proba.Promena == 0)
            {
                EkranOP.Poruka(this, "Plan je ažuran: nema novih ni izmenjenih dana.");
                return;
            }
            string pitanje = proba.PrvoGenerisanje
                ? "Prvo generisanje za stanicu „" + st.Naziv + "“ od " + pocetak.ToString("dd.MM.yyyy.") + ": " + proba.Radnika + " radnika, " + proba.Novi.Count + " dana plana do " +
                  proba.DoIskljucivo.AddDays(-1).ToString("dd.MM.yyyy.") + ". Pomaci se dodeljuju redom po imenu. Nastaviti?"
                : "Ponovno generisanje menja " + proba.Prepisuje + " " + TurnusStavke.Mnozina(proba.Prepisuje, "postojeći dan", "postojeća dana", "postojećih dana") +
                  " (izmena " + proba.Izmene.Count + ", uklanjanje " + proba.Brisanje.Count + ") i dodaje " + proba.Novi.Count + " " +
                  TurnusStavke.Mnozina(proba.Novi.Count, "nov dan", "nova dana", "novih dana") + ". Ručne izmene i prošli dani se ne diraju. Nastaviti?";
            if (!EkranOP.Potvrdi(this, pitanje)) return;
            await EkranOP.Ucitaj(this, () => TurnusPlanRepo.Generisi(st.Kljuc, pocetak, Danas), p =>
            {
                ObavestenjePlana.Javi(null);
                EkranOP.Poruka(this, "Plan upisan: novih dana " + p.Novi.Count + ", izmenjenih " + p.Izmene.Count + ", uklonjenih " + p.Brisanje.Count + ". " +
                                     "Smene (OP_Smena): upisano / izmenjeno " + p.SmenaUpisano + ", obrisano " + p.SmenaObrisano +
                                     (p.SmenaPreskoceno > 0 ? ", preskočeno " + p.SmenaPreskoceno + " (na tom danu već postoji ručna ili stara smena)" : "") + "." +
                                     (p.Odsutnih > 0 ? "\nDana sa odsustvom (bez smene): " + p.Odsutnih + "." : "") +
                                     (p.RucnaNaOdsustvu.Count > 0 ? "\nRučnih smena na danima odsustva (nisu dirane): " + p.RucnaNaOdsustvu.Count + " – vidi OP_004, provera 42." : "") +
                                     (p.Potvrdjeni.Count > 0 ? "\nPotvrđeni dani se ne menjaju (" + p.Potvrdjeni.Count + "): " + string.Join(", ", p.Potvrdjeni.Take(8).ToArray()) + "." : "") +
                                     (p.UpozorenjaKodKuce.Count > 0 ? "\n\nKod kuće – upozorenja:\n" + string.Join("\n", p.UpozorenjaKodKuce.Take(15).ToArray()) : ""));
            });
            await OsveziStanicePlana();
        }

        // ± pomak: red izmene od danas (ili sutra, ako je današnja smena počela); prošli dani ostaju.
        private async Task PromeniPomak(RedPlanaTurnusa red, int smer)
        {
            if (!red.Pomak.HasValue || red.Ciklus <= 0) { EkranOP.Poruka(this, "Radnik još nema pomak – prvo „Generiši“."); return; }
            int novi = TurnusPlan.Mod(red.Pomak.Value + smer, red.Ciklus);
            if (!EkranOP.Potvrdi(this, red.Naziv + ": dan ciklusa " + (red.Pomak.Value + 1) + " → " + (novi + 1) + " od " + red.Ciklus + ", od danas (ili od sutra, ako je današnja smena počela). " +
                                       "Preračunavaju se samo dani koje je napravio generator; ručne izmene i prošli dani ostaju. Nastaviti?"))
                return;
            char uloga = UlogaIzmene;
            await IzvrsiIzmenu(() => TurnusPlanRepo.PromeniPomakOd(red.DeSifra, smer, uloga, Sada));
        }

        // ---------- Desni klik na dan ----------

        private char UlogaIzmene { get { return cmbUloga.SelectedIndex == 1 ? TurnusPlan.UlogaRadnik : TurnusPlan.UlogaPlaner; } }

        private PraviloDana PraviloPlana(int id)
        {
            if (podaciGen == null) return null;
            foreach (TurnusDef t in podaciGen.Turnusi.Values)
                foreach (PraviloDana p in t.Stavke)
                    if (p.ID == id) return p;
            return null;
        }

        private void MeniDana(RedPlanaTurnusa red, DateTime dan, CelijaPlana c, Point gde)
        {
            if (c == null) return;
            var meni = new ContextMenuStrip();
            bool prosli = dan < Danas;
            meni.Items.Add(new ToolStripLabel(red.Naziv + " · " + dan.ToString("ddd dd.MM.", SrpskiPlan) + (prosli ? " (prošao dan – samo pregled)" : "")) { Font = new Font(meni.Font, FontStyle.Bold) });
            meni.Items.Add(new ToolStripLabel("Promenu traži: " + (UlogaIzmene == TurnusPlan.UlogaRadnik ? "radnik" : "planer") + " (izbor gore)"));
            meni.Items.Add(new ToolStripSeparator());
            // 017: Na poziv (ćelija bez plana) – samo potvrda radnog dana; dežurstvo – potvrda uz ostale radnje.
            if (c.NaPoziv || c.Dezurstvo || c.PotvrdjenRad) DodajPotvrduRadnogDana(meni, red, dan, c);
            if (c.NaPoziv)
            {
                meni.ShowItemToolTips = true;
                meni.Closed += (s, e) => BeginInvoke((Action)meni.Dispose);
                meni.Show(gde);
                return;
            }
            if (c.Odsustvo != null)
            {
                meni.Items.Add(new ToolStripLabel((c.Odsustvo == TurnusPlan.Slava ? "Krsna slava" : "Odsustvo: " + TurnusPlan.NazivOdsustva(c.Odsustvo)) + " – smena se ne planira")
                               { ForeColor = c.Odsustvo == TurnusPlan.Slava ? PlanTurnusaPanel.BojaSLLinija : PlanTurnusaPanel.BojaGO });
                meni.Items.Add(new ToolStripSeparator());
            }
            if (c.Izbor)
            {
                PraviloDana p = PraviloPlana(PlanPravilo(c));
                foreach (char tip in new[] { 'D', 'N' })
                {
                    char ab = TurnusPlan.OznakaZaTip(p, tip);
                    var st = (ToolStripMenuItem)meni.Items.Add(tip == 'D' ? "Dnevna" : "Noćna", null, (s, e) => { var _ = IzmeniDan(c, TurnusPlanRepo.RadnjaIzbor, ab, null); });
                    st.Enabled = !prosli && ab != '\0' && c.Odsustvo == null;
                    st.Checked = !c.BezVarijante && c.Tip == tip;
                }
                meni.Items.Add(new ToolStripSeparator());
            }
            // OP_066: potvrda samo za današnji dan („Potvrdi smenu“ / „Skini potvrdu“); za ostale dane nema potvrde.
            DodajPotvrdu(meni, red, dan, c);
            meni.Items.Add("Otkaži…", null, (s, e) =>
            {
                string razlog = Unos("Otkaži dan", "Razlog (nije obavezan):", null);
                if (razlog != null) { var _ = IzmeniDan(c, TurnusPlanRepo.RadnjaOtkaz, null, razlog); }
            }).Enabled = !prosli && c.Status != TurnusPlan.Otkazano;
            meni.Items.Add("Vrati na plan", null, (s, e) => { var _ = IzmeniDan(c, TurnusPlanRepo.RadnjaVrati, null, null); }).Enabled = !prosli;
            DodajVratiNaPredlog(meni, red, dan, c);
            meni.Items.Add(new ToolStripSeparator());
            DodajPromeniU(meni, red, dan, c);
            meni.Items.Add("Napomena…", null, (s, e) =>
            {
                string n = Unos("Napomena", "Napomena za dan:", NapomenaCelije(c));
                if (n != null) { var _ = IzmeniDan(c, TurnusPlanRepo.RadnjaNapomena, null, n); }
            }).Enabled = !prosli;
            meni.Items.Add("Istorija…", null, (s, e) => { var _ = PrikaziIstoriju(c); });
            DodajOdsustvo(meni, red, dan);
            DodajPomeriKodKuce(meni, red, dan, c);
            ZakljucajPotvrdjen(meni, c);
            meni.ShowItemToolTips = true;
            meni.Closed += (s, e) => BeginInvoke((Action)meni.Dispose);
            meni.Show(gde);
        }

        // Odsustvo (OP_064): unos za dan (period se bira u dijalogu), izmena / brisanje ručnog odsustva koje pokriva dan; kadrovska evidencija samo piše.
        private void DodajOdsustvo(ContextMenuStrip meni, RedPlanaTurnusa red, DateTime dan)
        {
            meni.Items.Add(new ToolStripSeparator());
            List<OdsustvoRadnika> lo = null;
            if (podaciGen != null) podaciGen.Odsustva.TryGetValue(red.DeSifra, out lo);
            List<OdsustvoRadnika> naDan = (lo ?? new List<OdsustvoRadnika>()).Where(o => o.Pokriva(dan)).ToList();
            OdsustvoRadnika rucno = naDan.FirstOrDefault(o => o.Izvor == "PLANIRANJE");
            foreach (OdsustvoRadnika k in naDan.Where(o => o.Izvor != "PLANIRANJE"))
                if (k.Izvor == TurnusPlan.IzvorSlave)
                    meni.Items.Add(new ToolStripLabel(TurnusPlan.TekstSlave(k) + " – menja se na formi Krsne slave"));
                else meni.Items.Add(new ToolStripLabel(TurnusPlan.NazivOdsustva(k.Kod) + " " + OdsustvoTok.Period(k) + " – kadrovska evidencija (" + k.Izvor.ToLowerInvariant() + "), samo čitanje"));
            char uloga = UlogaIzmene;
            if (rucno == null)
                meni.Items.Add("Odsustvo…", null, async (s, e) =>
                {
                    OdsustvoTok.Unos u = OdsustvoTok.Dijalog(this, "Odsustvo – " + red.Naziv, new OdsustvoTok.Unos { Od = dan, Do = dan });
                    if (u != null && await OdsustvoTok.Sacuvaj(this, null, red.DeSifra, red.Naziv, u, null, null, uloga)) await PosleOdsustva();
                }).Enabled = imaPlan;
            else
            {
                meni.Items.Add("Izmeni odsustvo (" + TurnusPlan.NazivOdsustva(rucno.Kod) + " " + OdsustvoTok.Period(rucno) + ")…", null, async (s, e) =>
                {
                    OdsustvoTok.Unos u = OdsustvoTok.Dijalog(this, "Izmena odsustva – " + red.Naziv, new OdsustvoTok.Unos
                    {
                        Kod = rucno.Kod, Od = rucno.Od, Do = rucno.Do, OdVreme = rucno.OdVreme, DoVreme = rucno.DoVreme, Napomena = rucno.Napomena
                    });
                    if (u != null && await OdsustvoTok.Sacuvaj(this, rucno.IzvorID, red.DeSifra, red.Naziv, u, null, null, uloga)) await PosleOdsustva();
                });
                meni.Items.Add("Obriši odsustvo…", null, async (s, e) =>
                {
                    if (await OdsustvoTok.Obrisi(this, rucno, red.Naziv, uloga)) await PosleOdsustva();
                });
            }
        }

        // Posle promene odsustva: stari snimci za poništavanje više ne važe (Ponisti ih ionako odbija), prikaz se osvežava.
        private async Task PosleOdsustva()
        {
            ObavestenjePlana.Javi(null);
            ponistiPlan.Clear();
            ponoviPlan.Clear();
            await OsveziPlan();
        }

        // Pravilo dana ćelije (iz podataka prikaza).
        private int PlanPravilo(CelijaPlana c)
        {
            DanPlana d = podaciGen == null ? null : podaciGen.Dani.FirstOrDefault(x => x.ID == c.PlanID);
            return d == null ? 0 : d.PraviloDanID;
        }

        private string NapomenaCelije(CelijaPlana c)
        {
            DanPlana d = podaciGen == null ? null : podaciGen.Dani.FirstOrDefault(x => x.ID == c.PlanID);
            return d == null ? null : d.Napomena;
        }

        private async Task IzmeniDan(CelijaPlana c, string radnja, char? varijanta, string napomena)
        {
            char uloga = UlogaIzmene;
            bool uspeh = false;
            await Upisi(() => TurnusPlanRepo.Izmeni(c.PlanID, radnja, uloga, varijanta, napomena, Danas), d => uspeh = true);
            if (uspeh) await OsveziPlan();
        }

        private async Task PrikaziIstoriju(CelijaPlana c)
        {
            await EkranOP.Ucitaj(this, () => TurnusPlanRepo.IstorijaDana(c.PlanID), t =>
            {
                if (t.Rows.Count == 0) { EkranOP.Poruka(this, "Dan nije menjan."); return; }
                EkranOP.Poruka(this, "Istorija (stanje pre izmene):\n" + string.Join("\n", t.Rows.Cast<DataRow>().Take(15).Select(r =>
                    Convert.ToDateTime(r["Promenjeno"]).ToString("dd.MM.yyyy HH:mm") + " · " + r["Promenio"] + " (" + TurnusPlan.NazivUloge(Convert.ToString(r["Uloga"])[0]) + ") · " +
                    r["Radnja"] + " · bilo: " + r["Tip"] + (r.IsNull("Varijanta") ? "" : "/" + r["Varijanta"]) + ", " + TurnusPlan.NazivStatusa(Convert.ToString(r["Status"])[0]) +
                    (r.IsNull("Napomena") ? "" : ", „" + r["Napomena"] + "“") +
                    (t.Columns.Contains("Forma") && !r.IsNull("Forma") ? " · forma " + r["Forma"] : "") +
                    (t.Columns.Contains("Razlog") && !r.IsNull("Razlog") ? " · razlog: „" + r["Razlog"] + "“" : "")).ToArray()));
            });
        }

        // Kratak unos teksta (razlog otkaza, napomena); null = odustao.
        private string Unos(string naslov, string tekst, string pocetno)
        {
            using (var f = new Form { Text = naslov, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false,
                                      ClientSize = new Size(Theme.Dp(420), Theme.Dp(130)), Font = Font })
            {
                var l = new Label { Text = tekst, Left = Theme.Dp(10), Top = Theme.Dp(10), AutoSize = true };
                var t = new TextBox { Left = Theme.Dp(10), Top = Theme.Dp(32), Width = Theme.Dp(400), MaxLength = 500, Text = pocetno ?? "" };
                var ok = new Button { Text = "U redu", DialogResult = DialogResult.OK, Left = Theme.Dp(240), Top = Theme.Dp(80), Width = Theme.Dp(80) };
                var ne = new Button { Text = "Odustani", DialogResult = DialogResult.Cancel, Left = Theme.Dp(330), Top = Theme.Dp(80), Width = Theme.Dp(80) };
                f.Controls.AddRange(new Control[] { l, t, ok, ne });
                f.AcceptButton = ok;
                f.CancelButton = ne;
                return f.ShowDialog(this) == DialogResult.OK ? t.Text : null;
            }
        }

        // ---------- Pregled ----------

        private async Task OtvorenPregled()
        {
            DateTime? izabran = trazeniMesecPregleda ?? (cmbMesecPregleda.SelectedItem as StavkaMeseca)?.Mesec;
            trazeniMesecPregleda = null;
            await EkranOP.Ucitaj(this, () => TurnusPlanRepo.ImaPlan() ? TurnusPlanRepo.MeseciPregleda(Danas) : new List<DateTime>(), meseci =>
            {
                punimPregled = true;
                try
                {
                    cmbMesecPregleda.Items.Clear();
                    foreach (DateTime m in meseci) cmbMesecPregleda.Items.Add(new StavkaMeseca { Mesec = m });
                    StavkaMeseca st = cmbMesecPregleda.Items.Cast<StavkaMeseca>().FirstOrDefault(x => x.Mesec == izabran) ?? cmbMesecPregleda.Items.Cast<StavkaMeseca>().FirstOrDefault();
                    if (st != null) cmbMesecPregleda.SelectedItem = st;
                }
                finally { punimPregled = false; }
                if (meseci.Count == 0) planPregled.PraznaPoruka = "Nema plana za prošle mesece.";
                var _ = OsveziStanicePregleda();
            });
        }

        private async Task OsveziStanicePregleda()
        {
            var m = cmbMesecPregleda.SelectedItem as StavkaMeseca;
            int? izabrana = trazenaStanicaPregleda ?? (cmbStanicaPregleda.SelectedItem as StavkaStanice)?.ID ?? PamcenjeTurnusa.Broj("StanicaPregleda");
            trazenaStanicaPregleda = null;
            if (m == null) { cmbStanicaPregleda.Items.Clear(); planPregled.Postavi(Danas, 1, Danas, null); return; }
            char vrsta = VrstaPregleda;
            await EkranOP.Ucitaj(this, () => TurnusPlanRepo.StaniceMeseca(vrsta, m.Mesec), t =>
            {
                punimPregled = true;
                try
                {
                    cmbStanicaPregleda.Items.Clear();
                    foreach (DataRow r in t.Rows) cmbStanicaPregleda.Items.Add(new StavkaStanice { ID = Convert.ToInt32(r["ID"]), Naziv = Convert.ToString(r["Naziv"]) });
                    StavkaStanice st = cmbStanicaPregleda.Items.Cast<StavkaStanice>().FirstOrDefault(x => x.ID == izabrana) ?? cmbStanicaPregleda.Items.Cast<StavkaStanice>().FirstOrDefault();
                    if (st != null) cmbStanicaPregleda.SelectedItem = st;
                }
                finally { punimPregled = false; }
                var _ = OsveziPregled();
            });
        }

        // ---------- 020 (D): filter po zvanju ----------

        private readonly CheckBox chkGenMasinovodje = new CheckBox { Text = ZvanjeOsoblja.NazivMasinovodje, AutoSize = true, Checked = true };
        private readonly CheckBox chkGenOstalo = new CheckBox { Text = ZvanjeOsoblja.NazivOstalo, AutoSize = true, Checked = true };
        private readonly CheckBox chkPregMasinovodje = new CheckBox { Text = ZvanjeOsoblja.NazivMasinovodje, AutoSize = true, Checked = true };
        private readonly CheckBox chkPregOstalo = new CheckBox { Text = ZvanjeOsoblja.NazivOstalo, AutoSize = true, Checked = true };

        // Redovi zaposlenih izabranih grupa (zvanje iz dbo.Delavci.DeSifDelMes); izbor važi dok je forma otvorena.
        // Dva odvojena spiska (Stefan 23.12.): prvo mašinovođe i pomoćnici, pa ostali, svaki sa naslovom grupe (red bez dana).
        private static List<RedPlanaTurnusa> PoZvanju(TurnusPlanRepo.PodaciPrikaza p, List<RedPlanaTurnusa> redovi, bool masinovodje, bool ostalo)
        {
            Dictionary<int, int?> zvanje = p.Radnici.GroupBy(r => r.DeSifra).ToDictionary(g => g.Key, g => g.First().Zvanje);
            Func<RedPlanaTurnusa, bool> jeMasinovodja = r => { int? z; zvanje.TryGetValue(r.DeSifra, out z); return ZvanjeOsoblja.JeMasinovodja(z); };
            var m = masinovodje ? redovi.Where(jeMasinovodja).ToList() : new List<RedPlanaTurnusa>();
            var o = ostalo ? redovi.Where(r => !jeMasinovodja(r)).ToList() : new List<RedPlanaTurnusa>();
            var rez = new List<RedPlanaTurnusa>();
            if (m.Count > 0) { rez.Add(new RedPlanaTurnusa { Naslov = true, Naziv = ZvanjeOsoblja.NazivMasinovodje + " (" + m.Count + ")" }); rez.AddRange(m); }
            if (o.Count > 0) { rez.Add(new RedPlanaTurnusa { Naslov = true, Naziv = ZvanjeOsoblja.NazivOstalo + " (" + o.Count + ")" }); rez.AddRange(o); }
            return rez;
        }

        private async Task OsveziPregled()
        {
            var m = cmbMesecPregleda.SelectedItem as StavkaMeseca;
            var st = cmbStanicaPregleda.SelectedItem as StavkaStanice;
            if (m == null || st == null) { planPregled.Postavi(Danas, 1, Danas, null); return; }
            DateTime od = m.Mesec, @do = m.Mesec.AddMonths(1);
            int kljuc = GrupaTurnusa.Kljuc(VrstaPregleda, st.ID);
            await EkranOP.Ucitaj(this, () => TurnusPlanRepo.ZaPregled(kljuc, m.Mesec), p =>
            {
                planPregled.Postavi(od, (@do - od).Days, Danas, PoZvanju(p, Redovi(p, od, @do, false), chkPregMasinovodje.Checked, chkPregOstalo.Checked));
                IzaberiTrazenog(planPregled);
            });
        }

        // ---------- Otvaranje za radnika (Osoblje → Turnus radnika) ----------

        // Tekući i budući meseci: tab Generisanje (stanica radnika); prošli mesec: tab Pregled (mesec i stanica plana).
        // Radnik se označava (i skroluje do njega) kada se plan učita.
        internal void OtvoriPlanRadnika(int stanicaId, DateTime mesec, int deSifra, DateTime dan)
        {
            DateTime m = new DateTime(mesec.Year, mesec.Month, 1);
            // OP_077: ključ grupe (−OJ) bira „Po OJ“; inače matična stanica.
            char vrsta = GrupaTurnusa.Vrsta(stanicaId);
            stanicaId = GrupaTurnusa.Stanica(stanicaId);
            punimStanicePlana = true; punimPregled = true;
            try
            {
                int ix = vrsta == GrupaTurnusa.OJ ? 1 : 0;
                if (m < TurnusPlanRepo.PrviTekuceg(Danas)) { cmbVrstaPregleda.SelectedIndex = ix; lblStanicaPregleda.Text = ix == 1 ? "OJ" : "Matična stanica"; }
                else if (cmbVrstaPlana.SelectedIndex != ix)
                {
                    cmbVrstaPlana.SelectedIndex = ix;
                    lblStanicaPlana.Text = ix == 1 ? "OJ" : "Matična stanica";
                    cmbStanicaPlana.Items.Clear();
                }
            }
            finally { punimStanicePlana = false; punimPregled = false; }
            trazeniRadnik = deSifra;
            trazeniDan = dan.Date;
            if (m < TurnusPlanRepo.PrviTekuceg(Danas))
            {
                trazeniMesecPregleda = m;
                trazenaStanicaPregleda = stanicaId;
                bool vec = tabPlana.SelectedTab == stranaPregled;
                tabPlana.SelectedTab = stranaPregled;
                if (vec) { var _ = OtvorenPregled(); }
                return;
            }
            trazenaStanica = stanicaId;
            bool ucitano = cmbStanicaPlana.Items.Count > 0, bio = tabPlana.SelectedTab == stranaGenerisanje;
            tabPlana.SelectedTab = stranaGenerisanje;
            // Prvo otvaranje taba učitava stanice samo (Selected → OtvorenGenerisanje); inače ponovo, da se izabere tražena stanica.
            if (ucitano || bio) { var _ = OsveziStanicePlana(); }
        }

        private void IzaberiTrazenog(PlanTurnusaPanel panel)
        {
            if (!trazeniRadnik.HasValue) return;
            int de = trazeniRadnik.Value;
            trazeniRadnik = null;
            if (!panel.IzaberiRadnika(de, trazeniDan))
                EkranOP.Poruka(this, "Radnik nije u prikazu ove stanice za izabrani period (plan je možda upisan za drugu stanicu ili radnik više nema turnus).");
            else panel.Focus();
        }

        // OP_077: izbor grupe (matična / OJ) i poslednja stanica na Generisanju i Pregledu, između otvaranja forme (HKCU, samo ovaj korisnik Windows-a).
        private static class PamcenjeTurnusa
        {
            private const string Kljuc = @"Software\Saobracaj\Planiranje\Turnusi";

            internal static void Upisi(string ime, object vrednost)
            {
                try
                {
                    using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Kljuc))
                        if (k != null) k.SetValue(ime, Convert.ToString(vrednost, CultureInfo.InvariantCulture));
                }
                catch (Exception ex) { OperationalDiagnostics.Write("Turnusi – pamćenje izbora: " + ex.Message); }
            }

            private static string Citaj(string ime)
            {
                try
                {
                    using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Kljuc))
                        return k == null ? null : k.GetValue(ime) as string;
                }
                catch { return null; }
            }

            internal static char Vrsta(string ime) { return Citaj(ime) == "O" ? GrupaTurnusa.OJ : GrupaTurnusa.Maticna; }

            internal static int? Broj(string ime)
            {
                int x;
                return int.TryParse(Citaj(ime), NumberStyles.Integer, CultureInfo.InvariantCulture, out x) ? x : (int?)null;
            }
        }

        // ---------- Redovi gantograma ----------

        // Redovi za prikaz: ćelije u [od, doIskljucivo), provera ograničenja nad stvarnim planom (otkazani dani se ne broje), broj smena po mesecu.
        private static List<RedPlanaTurnusa> Redovi(TurnusPlanRepo.PodaciPrikaza p, DateTime od, DateTime doIskljucivo, bool generisanje)
        {
            return Redovi(p, od, doIskljucivo, generisanje, DateTime.Now);
        }

        internal static List<RedPlanaTurnusa> Redovi(TurnusPlanRepo.PodaciPrikaza p, DateTime od, DateTime doIskljucivo, bool generisanje, DateTime sada)
        {
            var lista = new List<RedPlanaTurnusa>();
            ILookup<int, DanPlana> dani = p.Dani.ToLookup(d => d.DeSifra);
            var poredi = StringComparer.Create(SrpskiPlan, true);
            foreach (RadnikTurnusa r in p.Radnici.OrderBy(x => x.Naziv, poredi))
            {
                TurnusDef t = null;
                if (r.TurnusID.HasValue) p.Turnusi.TryGetValue(r.TurnusID.Value, out t);
                var red = new RedPlanaTurnusa
                {
                    DeSifra = r.DeSifra, Naziv = r.Naziv, Turnus = t == null ? "(bez turnusa)" : t.Naziv, Pomak = generisanje ? r.Pomak : null,
                    Ciklus = t == null ? 0 : t.Ciklus, PomakMoze = generisanje && r.Pomak.HasValue && p.DatumPocetka.HasValue
                };
                List<DanPlana> svi = dani[r.DeSifra].ToList();
                if (generisanje) PostaviPoziciju(p, r, red, svi, sada);
                List<OdsustvoRadnika> ods;
                p.Odsustva.TryGetValue(r.DeSifra, out ods);
                DateTime istekL;
                DateTime? istek = p.IstekLekarskog.TryGetValue(r.DeSifra, out istekL) ? istekL : (DateTime?)null;
                PostaviLekarski(red, istek, sada.Date);
                // Ograničenja turnusa nad stvarnim planom (dani odsustva nemaju smenu).
                Dictionary<DateTime, List<string>> prekrsaji = t == null ? new Dictionary<DateTime, List<string>>()
                    : TurnusPlan.ProveriPlan(svi.Where(d => d.Status != TurnusPlan.Otkazano && d.Odsustvo == null && (d.Tip == 'D' || d.Tip == 'N') && d.Od.HasValue && d.Do.HasValue)
                        .Select(d => new SmenaPlana { Datum = d.Datum, Od = d.Od.Value, Do = d.Do.Value, Broji = d.PraviloBroji }).ToList(), t.Ogranicenja);
                foreach (DanPlana d in svi.Where(x => x.Datum >= od && x.Datum < doIskljucivo))
                {
                    var c = new CelijaPlana
                    {
                        PlanID = d.ID, Datum = d.Datum, Tip = d.Tip, Izbor = d.PraviloTip == 'I', BezVarijante = d.PraviloTip == 'I' && !d.Varijanta.HasValue,
                        Status = d.Status, Tekst = TurnusPlan.Tekst(d.Tip, d.PraviloTip == 'I' ? 'X' : d.PraviloTip, d.Varijanta, TurnusPlan.Planirano, d.Od, d.Do),
                        ImaNapomenu = !string.IsNullOrWhiteSpace(d.Napomena)
                    };
                    if (c.BezVarijante) c.Tekst = "Dan ili noć, bez izbora (" + c.Tekst + " = podrazumevana)";
                    else if (c.Izbor) c.Tekst += " (izbor " + d.Varijanta + ")";
                    c.Opis = "Promenio: " + TurnusPlan.NazivUloge(d.Uloga) + (d.Izmenio == null ? "" : " · " + d.Izmenio) +
                             (d.DatumIzmene.HasValue ? " · " + d.DatumIzmene.Value.ToString("dd.MM.yyyy HH:mm") : "") +
                             (string.IsNullOrWhiteSpace(d.Napomena) ? "" : "\nNapomena: " + d.Napomena);
                    // OP_065: ručno menjan dan (planer / radnik) – tačka; ko je tražio ide na početak opisa.
                    c.Rucno = d.Uloga == TurnusPlan.UlogaPlaner || d.Uloga == TurnusPlan.UlogaRadnik;
                    if (c.Rucno) c.Opis = "Ručna izmena – tražio: " + TurnusPlan.NazivUloge(d.Uloga) + "\n" + c.Opis;
                    List<string> u;
                    if (d.Status != TurnusPlan.Otkazano && prekrsaji.TryGetValue(d.Datum, out u)) c.Upozorenja.AddRange(u);
                    c.Od = d.Od;
                    c.Odsustvo = d.Odsustvo;
                    // OP_077: noćna na oba dana – „19–24“ na danu početka, „00–07“ gore na sledećem danu (uz R ili ono što sledi).
                    c.NocDanas = TurnusPlan.NocDanas(d.Tip, d.Status, d.Odsustvo, d.Datum, d.Od, d.Do);
                    if (c.NocDanas != null) c.NocCela = "N " + TurnusPlan.Sat(d.Od.Value) + "–" + TurnusPlan.Sat(d.Do.Value);
                    DanPlana juceN = svi.FirstOrDefault(x => x.Datum == d.Datum.AddDays(-1));
                    if (juceN != null && (c.NocOdJuce = TurnusPlan.NocOdJuce(juceN.Tip, juceN.Status, juceN.Odsustvo, juceN.Datum, juceN.Od, juceN.Do)) != null && c.NocCela == null)
                        c.NocCela = "N " + TurnusPlan.Sat(juceN.Od.Value) + "–" + TurnusPlan.Sat(juceN.Do.Value);
                    if (d.Odsustvo == null)
                    {
                        c.Lekarski = TurnusPlan.LekarskiUDeluDana(ods, d.Datum);
                        // Odsustvo u evidenciji, a dan nije označen: ručni dan (čeka potvrdu) ili dopuna još nije prošla.
                        string ev = d.Status == TurnusPlan.Otkazano ? null : TurnusPlan.Blokira(ods, istek, d.Datum, d.Od, d.Do, d.Tip);
                        if (ev != null)
                            c.Upozorenja.Add("Odsustvo u evidenciji (" + TurnusPlan.NazivOdsustva(ev) + "), a dan nije označen" +
                                             (d.Uloga == TurnusPlan.UlogaGenerator && d.Status == TurnusPlan.Planirano ? " – „Osveži odsustva“." : " (ručna izmena) – potvrdite unosom odsustva."));
                        // OP_065: zahtev koji nije odobren (status 1 / mobilni zahtev na čekanju) – vidi se, ne blokira.
                        OdsustvoRadnika z = d.Status == TurnusPlan.Otkazano ? null : TurnusPlan.Zahtevano(ods, d.Datum);
                        if (z != null)
                        {
                            c.Zahtevano = z.Kod;
                            c.Opis = TurnusPlan.TekstZahteva(z) + " – ne blokira smenu (čeka odobrenje)\n" + c.Opis;
                        }
                    }
                    else if (d.Odsustvo != TurnusPlan.IstekaoLekarski && d.Odsustvo != TurnusPlan.IstekaoPeriodicni)
                    {
                        OdsustvoRadnika o = TurnusPlan.NaDan(ods, d.Datum);
                        // OP_068: dan slave – „Krsna slava: Nikoljdan“ (šifarnik Krsne slave, ne menja se iz plana).
                        if (o != null && o.Kod == TurnusPlan.Slava) c.Opis = TurnusPlan.TekstSlave(o) + " (forma Krsne slave)\n" + c.Opis;
                        else if (o != null) c.Opis = "Odsustvo: " + TurnusPlan.NazivOdsustva(o.Kod) + " " + OdsustvoTok.Period(o) +
                                               (o.Izvor == "PLANIRANJE" ? "" : " (kadrovska evidencija)") + (string.IsNullOrWhiteSpace(o.Napomena) ? "" : ", „" + o.Napomena + "“") + "\n" + c.Opis;
                    }
                    else if (istek.HasValue) c.Opis = "Lekarski pregled istekao " + istek.Value.ToString("dd.MM.yyyy.") + "\n" + c.Opis;
                    // OP_066: potvrđen dan je zaključan (jedina radnja je „Skini potvrdu“).
                    c.Zakljucana = !generisanje || !TurnusPlan.Otkljucan(d.Datum, sada) || d.Status == TurnusPlan.Potvrdjeno;
                    c.ZakljucanZahtevom = d.ZakljucanPoruka;   // 015: odobren zahtev (OP_080) – katanac i poruka; radnje ostaju dostupne, repo ih odbija tačnom porukom
                    // Ručna, potvrđena ili otkazana izmena od danas koja se ne slaže sa predlogom turnusa (ljubičast okvir).
                    if (generisanje && d.Datum >= sada.Date && !(d.Uloga == TurnusPlan.UlogaGenerator && d.Status == TurnusPlan.Planirano))
                    {
                        TurnusDef pt; GenerisanDan pg; int dc;
                        TurnusPlanRepo.PredlogDana(p, r, d.Datum, out pt, out pg, out dc);
                        if (TurnusPlanRepo.NeSlazeSe(d, pt, pg))
                            c.Neslaganje = pg == null ? "predlog nema ovaj dan" : "predlog je " + TekstPredloga(pt, pg) + (pt.ID != d.TurnusID ? " (turnus " + pt.Naziv + ")" : "");
                    }
                    red.Dani[d.Datum] = c;
                }
                Oznaci017(p, r, red, svi, od, doIskljucivo, generisanje, sada);
                List<BlokKodKuce> blokovi = BlokoviPlana(t, svi);
                OznaciKodKuce(red, blokovi);
                PostaviBroj(red, svi, t, od, doIskljucivo, generisanje, blokovi, ods);
                lista.Add(red);
            }
            return lista;
        }

        // Lekarski pregled (dbo.ZdravPreg): istekao (crveno – od dana posle isteka se ne planira) ili ističe u 30 dana (narandžasto).
        internal const int DanaDoIstekaLekarskog = 30;

        private static void PostaviLekarski(RedPlanaTurnusa red, DateTime? istek, DateTime danas)
        {
            if (!istek.HasValue) return;
            int dana = (istek.Value.Date - danas).Days;
            if (dana < 0)
            {
                red.Lekarski = 2;
                red.LekarskiOpis = "Lekarski pregled ISTEKAO " + istek.Value.ToString("dd.MM.yyyy.") + " – od " + istek.Value.AddDays(1).ToString("dd.MM.") + " se ne planira (oznaka IL).";
            }
            else if (dana <= DanaDoIstekaLekarskog)
            {
                red.Lekarski = 1;
                red.LekarskiOpis = "Lekarski pregled ističe " + istek.Value.ToString("dd.MM.yyyy.") + " (za " + dana + " " + TurnusStavke.Mnozina(dana, "dan", "dana", "dana") +
                                   ") – posle toga radnik se ne planira.";
            }
        }

        // Kraj reda: po mesecu broj smena (bez otkazanih) prema mesečnom minimumu (KP-26-12-14: BrojSmena pravila za ceo kalendarski mesec,
        // srazmerno manje samo za deo meseca bez plana i za dane odsustva – TurnusPlanRepo.MinimumMeseca).
        private static void PostaviBroj(RedPlanaTurnusa red, List<DanPlana> svi, TurnusDef t, DateTime od, DateTime doIskljucivo, bool generisanje, List<BlokKodKuce> blokovi,
                                        List<OdsustvoRadnika> odsustva)
        {
            var redovi = new List<string>();
            var opis = new List<string>();
            for (DateTime m = od; m < doIskljucivo; m = m.AddMonths(1))
            {
                List<DanPlana> uMesecu = svi.Where(d => d.Datum >= m && d.Datum < m.AddMonths(1)).ToList();
                // OP_077: noćna 0,5 + 0,5 (dan početka i sledeći dan), kao u evidenciji.
                decimal smena = TurnusPlanRepo.SmenaMeseca(svi, m);
                int otkazano = uMesecu.Count(d => d.PraviloBroji && (d.Tip == 'D' || d.Tip == 'N') && d.Od.HasValue && d.Status == TurnusPlan.Otkazano);
                MinimumMeseca mm = TurnusPlanRepo.MinimumMeseca(t, m, uMesecu, odsustva);
                int? min = mm == null ? (int?)null : mm.Minimum;
                int odsustvo = mm == null ? 0 : mm.DanaOdsustva;
                string mesec = SrpskiPlan.DateTimeFormat.GetAbbreviatedMonthName(m.Month);
                string ods = odsustvo > 0 ? " (odsustvo " + odsustvo + " d)" : "";
                if (min.HasValue && smena < min.Value) red.DesnoUpozorenje = true;
                // OP_066: turnus sa blokom kod kuće – na kraju reda i blok meseca („kod kuće: 06.–15.12.“; * = blok prethodnog meseca).
                string kkOpis = null;
                string kk = t != null && t.JeKodKuce ? " · " + KodKuceMeseca(blokovi, m, out kkOpis) : "";
                redovi.Add(generisanje
                    ? mesec + " " + TurnusPlan.Broj(smena) + (min.HasValue ? "/" + min.Value : "") + ods + kk
                    : "odr. " + TurnusPlan.Broj(smena) + " · otk. " + otkazano + (min.HasValue ? " · min " + min.Value : "") + ods + kk);
                opis.Add(SrpskiPlan.DateTimeFormat.GetMonthName(m.Month) + ": " + TurnusStavke.BrojSmenaTekst(smena) + " (noćna 0,5 + 0,5 po danima)" +
                         (otkazano > 0 ? ", otkazano " + otkazano : "") +
                         (mm != null ? ", minimum " + mm.Minimum + " (" + mm.Obrazlozenje + ")" : ", bez mesečnog pravila") +
                         (min.HasValue && smena < min.Value ? " – ISPOD MINIMUMA" : "") + (kkOpis == null ? "" : "; " + kkOpis));
            }
            red.Desno = string.Join("\n", redovi.ToArray());
            red.DesnoOpis = string.Join("\n", opis.ToArray()) + (t != null && t.JeKodKuce ? "\n\n" + KodKuce.Objasnjenje + " Blok pripada mesecu u kome počinje (* = prešao iz prethodnog)." : "");
        }
    }
}
