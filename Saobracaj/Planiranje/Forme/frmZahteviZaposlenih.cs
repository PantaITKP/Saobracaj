using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.KpKlijent;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Planiranje.Forme
{
    // Dorada mobile 009, Faza 3: zahtevi zaposlenih za izmenu smene (planiranje.Mobile_TurnusZahtev, ugovor 10.3).
    // Otvara se iz menija Planiranja i klikom na Windows obaveštenje TurnusZahtev. Odluka ide kroz MobilniTurnus.Odluci → procedura
    // planiranje.OP_OdluciZahtevTurnusa (015, OP_080): izmena dana, istorija, zaključavanje dana i obaveštenje zaposlenom u jednoj transakciji.
    // Prikaz „Odobreni – naknadno odbijanje” (015): odobren zahtev se odbija naknadno – dan se otključava i vraća na stanje pre odobrenja.
    // Pristup kao forma Turnusi (kod ove forme nije upisan u dbo.Forme).
    public class frmZahteviZaposlenih : BaseForm
    {
        public static string code = "frmZahteviZaposlenih";
        public bool Pravo { get; }

        private readonly DataGridView tabela = EkranOP.NovaTabela("ID_", "DeSifra");
        private readonly ComboBox cbPrikaz = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        private readonly Label lblStanje = new Label { AutoSize = true };
        private readonly Label lblIzbor = new Label { AutoSize = true, ForeColor = Color.DarkRed };
        private Button btnOdobri, btnOdbij;
        private List<ZahtevSmene> zahtevi = new List<ZahtevSmene>();
        private int? trazeni;
        private bool radi;

        public frmZahteviZaposlenih() : this(null) { }

        public frmZahteviZaposlenih(int? zahtevId)
        {
            Text = "Planiranje · Zahtevi zaposlenih";
            Name = "frmZahteviZaposlenih";
            ClientSize = new Size(1200, 720);
            trazeni = zahtevId;
            Pravo = PraviloPristupa.Proveri(frmOPTurnusi.code);
            if (!Pravo) return;
            NapraviIzgled();
            Load += (s, e) => { var _ = Osvezi(); };
            KpWindowsObavestenja.ObavestenjeStiglo += NovoObavestenje;
            FormClosed += (s, e) => KpWindowsObavestenja.ObavestenjeStiglo -= NovoObavestenje;
        }

        private void NapraviIzgled()
        {
            var izgled = new IzgledForme(this, "Transport / Planiranje", "Zahtevi zaposlenih", null);
            cbPrikaz.Items.AddRange(new object[] { "Moji (zaposleni kojima sam nadređeni)", "Svi koji čekaju", "Odobreni – naknadno odbijanje" });
            cbPrikaz.SelectedIndex = 0;
            cbPrikaz.SelectedIndexChanged += (s, e) => { var _ = Osvezi(); };
            var kart = new KarticaPolja("Zahtevi za izmenu smene");
            kart.Polje(new Label { Text = "Prikaz" }, cbPrikaz);
            btnOdobri = EkranOP.Dugme("Odobri…", (s, e) => { var _ = Odobri(); });
            btnOdbij = EkranOP.Dugme("Odbij…", (s, e) => { var _ = Odbij(); });
            kart.Dugmad(
                btnOdobri,
                btnOdbij,
                EkranOP.Dugme("Osveži", (s, e) => { var _ = Osvezi(); }));
            kart.Tekst(lblStanje);
            kart.Tekst(lblIzbor);
            kart.Tekst(new Label
            {
                Text = "Zahteve šalju zaposleni iz mobilne aplikacije i sa weba („Moj turnus”), najnoviji su prvi. Odlučuje samo nadređeni zaposlenog (Delavci.DeOdobrava): " +
                       "„Moji” su zahtevi zaposlenih kojima ste nadređeni; stari zahtevi gde ste samo primalac (objavili ste turnus) i tuđi zahtevi su samo za čitanje, " +
                       "uz napomenu „Odlučuje nadređeni: Ime Prezime”. " +
                       "Odobri menja dan kao ručna izmena „samo ovaj dan” na formi Turnusi (uloga radnik, istorija sa razlogom „Zahtev zaposlenog #id”) " +
                       "i ZAKLJUČAVA dan: posle toga ga ne menjaju ni preračun ni ručne izmene, samo naknadno odbijanje zahteva (prikaz „Odobreni – naknadno odbijanje”). " +
                       "Prošao, potvrđen ili drugim zahtevom zaključan dan se ne odobrava; ako se dan promenio posle zahteva ili je odmor kraći od TURNUS_MIN_ODMOR_H, " +
                       "traži se potvrda. Odbij traži kratku napomenu za zaposlenog. Posle odluke zaposleni dobija obaveštenje. Zahtev koji je zaposleni povukao više se ne vidi. " +
                       "Zahtev za slobodan dan se ne odobrava (slobodan dan i godišnji samo kroz zahtev za odsustvo) – može samo da se odbije."
            });
            izgled.Mreza.Dodaj(kart);
            izgled.Mreza.MaxKolona = 1;
            tabela.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0 && !IzabranSlobodan() && IzabranMojaOdluka() && cbPrikaz.SelectedIndex != 2) { var _ = Odobri(); } };
            tabela.SelectionChanged += (s, e) => PrikaziIzbor();
            var okvir = new Panel();
            tabela.Dock = DockStyle.Fill;
            okvir.Controls.Add(tabela);
            izgled.Zavrsi(okvir, 1200, 720);
        }

        // Klik na Windows obaveštenje dok je forma otvorena: izbor zahteva.
        internal void Izaberi(int zahtevId)
        {
            trazeni = zahtevId;
            if (cbPrikaz.SelectedIndex != 1 && !zahtevi.Any(z => z.ID == zahtevId)) cbPrikaz.SelectedIndex = 1;
            else { var _ = Osvezi(); }
        }

        private void NovoObavestenje(int id, string vrsta)
        {
            if (IsDisposed || vrsta != "turnuszahtev") return;
            if (InvokeRequired) { BeginInvoke(new Action(() => NovoObavestenje(id, vrsta))); return; }
            var _ = Osvezi();
        }

        private async Task Osvezi()
        {
            bool moji = cbPrikaz.SelectedIndex == 0;
            bool odobreni = cbPrikaz.SelectedIndex == 2;
            int? izabran = trazeni ?? IzabranID();
            await EkranOP.Ucitaj(this, () => odobreni ? MobilniTurnus.OdobreniZahtevi(false) : MobilniTurnus.ZahteviKojiCekaju(moji), l =>
            {
                zahtevi = l;
                var t = new DataTable();
                t.Columns.Add("ID_", typeof(int));
                t.Columns.Add("DeSifra", typeof(int));
                t.Columns.Add("Zahtev", typeof(string));
                t.Columns.Add("Zaposleni", typeof(string));
                t.Columns.Add("Datum", typeof(DateTime));
                t.Columns.Add("Trenutna → tražena", typeof(string));
                t.Columns.Add("Sada u planu", typeof(string));
                t.Columns.Add("Razlog", typeof(string));
                t.Columns.Add("Poslat", typeof(DateTime));
                t.Columns.Add("Odlučuje", typeof(string));
                t.Columns.Add("Primalac", typeof(string));
                foreach (ZahtevSmene z in l)
                    t.Rows.Add(z.ID, z.DeSifra, "#" + z.ID, z.Zaposleni, z.Datum, z.TrenutnaTekst + " → " + z.TrazenaTekst,
                               z.Sada == null ? "(nema plana)" : z.Sada.Tekst + (z.RazlikaSnimka().Count > 0 ? " (promenjeno posle zahteva)" : ""),
                               z.Razlog, z.Kreirano, z.KoOdlucuje, (z.PrimalacNaziv ?? "–") + (z.PrimalacIzvor == null ? "" : " (" + z.PrimalacIzvor + ")"));
                tabela.DataSource = t;
                // 015 tačka 4: zahtev o kome ne odlučujem je samo za čitanje (siva slova).
                foreach (DataGridViewRow r in tabela.Rows)
                {
                    int id = Convert.ToInt32(r.Cells["ID_"].Value);
                    if (l.Any(z => z.ID == id && !z.MogaOdluka)) { r.DefaultCellStyle.ForeColor = Color.Gray; r.DefaultCellStyle.SelectionForeColor = Color.Gray; }
                }
                foreach (DataGridViewColumn c in tabela.Columns)
                {
                    if (c.Name == "Datum") { c.DefaultCellStyle.Format = "ddd dd.MM.yyyy"; c.DefaultCellStyle.FormatProvider = MobilniTurnus.Srpski; }
                    if (c.Name == "Poslat") c.DefaultCellStyle.Format = "dd.MM. HH:mm";
                    if (c.Name == "Razlog") c.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                    if (c.Name == "Odlučuje") c.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
                }
                int samoCitanje = l.Count(z => !z.MogaOdluka);
                lblStanje.Text = (odobreni ? "Odobrenih zahteva (dan nije prošao, dan je zaključan): " : moji ? "Mojih zahteva koji čekaju: " : "Zahteva koji čekaju: ") + l.Count +
                                 (samoCitanje > 0 ? " (samo za čitanje – odlučuje drugi nadređeni: " + samoCitanje + ")" : "") +
                                 (moji && l.Count == 0 && MobilniTurnus.MojDeSifra() == null ? " (korisnik nije povezan sa zaposlenim – Korisnici.DeSifra)" : "");
                if (izabran.HasValue)
                    foreach (DataGridViewRow r in tabela.Rows)
                        if (Convert.ToInt32(r.Cells["ID_"].Value) == izabran.Value) { r.Selected = true; tabela.CurrentCell = r.Cells["Zahtev"]; break; }
                if (trazeni.HasValue && !l.Any(z => z.ID == trazeni.Value))
                {
                    int id = trazeni.Value;
                    trazeni = null;
                    var __ = JaviZaNepostojeci(id);
                }
                trazeni = null;
                PrikaziIzbor();
            });
        }

        // 011 A: izabran zahtev za slobodan dan – „Odobri” onemogućeno, uz objašnjenje.
        private bool IzabranSlobodan()
        {
            int? id = IzabranID();
            return id.HasValue && zahtevi.Any(z => z.ID == id.Value && z.TraziSlobodan);
        }

        // 015 tačka 4: izabran zahtev o kome odlučuje prijavljeni korisnik (nadređeni zaposlenog). Bez izbora = true (dugmad javljaju „Izaberite zahtev.”).
        private bool IzabranMojaOdluka()
        {
            ZahtevSmene z = Izabran();
            return z == null || z.MogaOdluka;
        }

        private ZahtevSmene Izabran()
        {
            int? id = IzabranID();
            return id.HasValue ? zahtevi.FirstOrDefault(z => z.ID == id.Value) : null;
        }

        private void PrikaziIzbor()
        {
            bool odobreni = cbPrikaz.SelectedIndex == 2;
            bool s = IzabranSlobodan();
            ZahtevSmene iz = Izabran();
            bool moja = iz == null || iz.MogaOdluka;
            if (btnOdobri != null) btnOdobri.Enabled = !s && !odobreni && moja;
            if (btnOdbij != null) btnOdbij.Enabled = moja;
            lblIzbor.Text = !moja ? "Zahtev #" + iz.ID + " je samo za čitanje. " + iz.KoOdlucuje + "."
                          : odobreni ? "Odobren zahtev se može samo naknadno odbiti („Odbij…”): dan se otključava i vraća na stanje pre odobrenja, zaposleni dobija obaveštenje."
                          : s ? MobilniTurnus.PorukaSlobodanDan + " Zahtev može samo da se odbije („Odbij…”)." : "";
        }

        // 012: zahtev otvoren iz zvonceta („Otvori zahtev”) ili Windows obaveštenja koji više ne čeka – lista ima samo zahteve na čekanju,
        // pa se rešen zahtev prikazuje ispod spiska (zaposleni, dan, promena, status) uz poruku „Zahtev je već rešen.”.
        private async Task JaviZaNepostojeci(int id)
        {
            ZahtevSmene z = null;
            await EkranOP.Ucitaj(this, () => MobilniTurnus.ZahtevPoId(id), x => z = x);
            if (IsDisposed) return;
            if (z == null) EkranOP.Poruka(this, "Zahtev #" + id + " ne postoji.");
            else if (z.Status == 'C' && cbPrikaz.SelectedIndex != 1)
            {
                // Čeka, ali primalac je drugi planer: prikaz „Svi koji čekaju” i izbor tog zahteva.
                trazeni = id;
                cbPrikaz.SelectedIndex = 1;
            }
            else if (z.Status != 'C')
            {
                string opis = "Zahtev #" + id + ": " + z.Zaposleni + ", " + z.Datum.ToString("ddd dd.MM.yyyy.", MobilniTurnus.Srpski) + ", " +
                              z.TrenutnaTekst + " → " + z.TrazenaTekst + " – " + NazivStatusa(z.Status) + ".";
                lblIzbor.Text = "Zahtev je već rešen. " + opis;
                EkranOP.Poruka(this, "Zahtev je već rešen.\n\n" + opis);
            }
        }

        private static string NazivStatusa(char s)
        {
            switch (s)
            {
                case 'O': return "odobren";
                case 'N': return "odbijen";
                case 'P': return "zaposleni ga je povukao";
                default: return "status " + s;
            }
        }

        private int? IzabranID()
        {
            DataRow r = EkranOP.Izabran(tabela);
            return r == null ? (int?)null : Convert.ToInt32(r["ID_"]);
        }

        // Sveže stanje izabranog zahteva (mogao je da bude povučen ili rešen u međuvremenu). iOdobren = dozvoljen i odobren zahtev (naknadno odbijanje).
        private async Task<ZahtevSmene> IzabranSvez(bool iOdobren = false)
        {
            int? id = IzabranID();
            if (!id.HasValue) { EkranOP.Poruka(this, "Izaberite zahtev."); return null; }
            ZahtevSmene z = null;
            await EkranOP.Ucitaj(this, () => MobilniTurnus.ZahtevPoId(id.Value), x => z = x);
            if (z == null) return null;
            if (z.Status != 'C' && !(iOdobren && z.Status == 'O'))
            {
                EkranOP.Poruka(this, "Zahtev #" + z.ID + " više ne čeka: " + NazivStatusa(z.Status) + ". Odluka nije moguća.");
                var _ = Osvezi();
                return null;
            }
            if (!z.MogaOdluka)
            {
                EkranOP.Poruka(this, "Zahtev #" + z.ID + " je samo za čitanje. " + z.KoOdlucuje + ".");
                return null;
            }
            return z;
        }

        private async Task Odobri()
        {
            if (radi) return;
            radi = true;
            try
            {
                ZahtevSmene z = await IzabranSvez();
                if (z == null) return;
                if (z.TraziSlobodan) { EkranOP.Poruka(this, "Zahtev #" + z.ID + ": " + MobilniTurnus.PorukaSlobodanDan + " Zahtev može samo da se odbije."); return; }
                DateTime sada = DateTime.Now;
                string naslov = "Zahtev #" + z.ID + " – " + z.Zaposleni + ", " + z.Datum.ToString("ddd dd.MM.yyyy.", MobilniTurnus.Srpski);
                if (z.Sada == null) { EkranOP.Poruka(this, naslov + "\n\nDan nema red u planu turnusa – zahtev se ne može odobriti (odbijte ga uz napomenu)."); return; }
                if (!TurnusPlan.NijePocela(z.Datum, z.Sada.Od, sada))
                { EkranOP.Poruka(this, naslov + "\n\nDan je zaključan (prošao je ili je smena već počela) – zahtev se ne može odobriti. Odbijte ga uz napomenu."); return; }
                if (z.Sada.Status == TurnusPlan.Potvrdjeno)
                { EkranOP.Poruka(this, naslov + "\n\nDan je potvrđen – " + PotvrdaSmene.PorukaZakljucano + " Zatim ponovo „Odobri”."); return; }
                List<string> razlika = z.RazlikaSnimka();
                if (razlika.Count > 0 && !EkranOP.Potvrdi(this, naslov + "\n\nDan se promenio posle zahteva:\n• " + string.Join("\n• ", razlika.ToArray()) +
                                                               "\n\nZaposleni je tražio: " + z.TrenutnaTekst + " → " + z.TrazenaTekst + ".\nOdobriti ipak?"))
                    return;
                List<IzborPravila> kandidati = null;
                await EkranOP.Ucitaj(this, () => MobilniTurnus.PravilaZaZahtev(z), x => kandidati = x);
                if (kandidati == null) return;
                if (kandidati.Count == 0)
                { EkranOP.Poruka(this, naslov + "\n\nNema aktivnog pravila dana tipa „" + MobilniTurnus.NazivTipaMalo(z.TrazeniTip) + "” (šifarnik pravila dana na formi Turnusi)."); return; }
                IzborPravila izbor = kandidati.Count == 1 ? kandidati[0] : IzaberiPravilo(naslov, z, kandidati);
                if (izbor == null) return;
                string odmor = null;
                await EkranOP.Ucitaj(this, () => MobilniTurnus.KratakOdmor(z, izbor) ?? "", x => odmor = x);
                if (odmor == null) return;
                if (odmor.Length > 0 && !EkranOP.Potvrdi(this, naslov + "\n\n" + odmor + "\n\nOdobriti ipak?")) return;
                if (!EkranOP.Potvrdi(this, naslov + "\n\nOdobriti: " + z.TrenutnaTekst + " → " + izbor.Opis + "?\nRazlog zaposlenog: " + z.Razlog +
                                           "\n\nDan se menja kao ručna izmena „samo ovaj dan” (istorija: „Zahtev zaposlenog #" + z.ID + "”) i zaključava se " +
                                           "(menja se posle samo naknadnim odbijanjem zahteva), a zaposleni dobija obaveštenje."))
                    return;
                RezultatOdluke rez = null;
                await EkranOP.Ucitaj(this, () => MobilniTurnus.Odluci(z.ID, true, izbor, null, sada), x => rez = x);
                ObavestenjePlana.Javi(z.DeSifra);
                await Osvezi();
                KpUgradjeniProzor.OsveziObavestenja();   // 012: server zatvara obaveštenje rešenog zahteva pri učitavanju liste
                if (rez != null) EkranOP.Poruka(this, rez.Opis);
            }
            finally { radi = false; }
        }

        private async Task Odbij()
        {
            if (radi) return;
            radi = true;
            try
            {
                ZahtevSmene z = await IzabranSvez(cbPrikaz.SelectedIndex == 2);
                if (z == null) return;
                bool naknadno = z.Status == 'O';
                string napomena = DijalogRazloga.Pitaj(this, Font, (naknadno ? "Naknadno odbij odobren zahtev #" : "Odbij zahtev #") + z.ID,
                    z.Zaposleni + ", " + z.Datum.ToString("dd.MM.") + " (" + z.TrenutnaTekst + " → " + z.TrazenaTekst + ")." +
                    (naknadno ? "\nDan se otključava i vraća na stanje pre odobrenja." : "") + "\nNapomena za zaposlenog (obavezno, ide u obaveštenje):",
                    z.TraziSlobodan ? MobilniTurnus.PorukaSlobodanDan : null);
                if (napomena == null) return;
                RezultatOdluke rez = null;
                await EkranOP.Ucitaj(this, () => MobilniTurnus.Odluci(z.ID, false, null, napomena, DateTime.Now), x => rez = x);
                if (rez != null && naknadno) ObavestenjePlana.Javi(z.DeSifra);
                await Osvezi();
                KpUgradjeniProzor.OsveziObavestenja();   // 012
                if (rez != null) EkranOP.Poruka(this, rez.Opis);
            }
            finally { radi = false; }
        }

        // Više pravila dana traženog tipa: planer bira kojim se zahtev odobrava. null = odustao.
        private IzborPravila IzaberiPravilo(string naslov, ZahtevSmene z, List<IzborPravila> kandidati)
        {
            using (var d = new Form
            {
                Text = "Smena za odobrenje", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, Font = Font, ClientSize = new Size(Theme.Dp(520), Theme.Dp(300))
            })
            {
                var l = new Label { Dock = DockStyle.Top, Height = Theme.Dp(52), Padding = new Padding(Theme.Dp(8)), Text = naslov + "\nTraženo: " + z.TrazenaTekst + ". Izaberite pravilo dana:" };
                var lista = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
                foreach (IzborPravila k in kandidati) lista.Items.Add(new StavkaPravila(k));
                lista.SelectedIndex = 0;
                var dole = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = Theme.Dp(40), Padding = new Padding(Theme.Dp(4)) };
                var ne = new Button { Text = "Odustani", DialogResult = DialogResult.Cancel, AutoSize = true };
                var ok = new Button { Text = "Izaberi", DialogResult = DialogResult.OK, AutoSize = true };
                dole.Controls.Add(ne);
                dole.Controls.Add(ok);
                lista.DoubleClick += (s, e) => { d.DialogResult = DialogResult.OK; };
                d.Controls.Add(lista);
                d.Controls.Add(l);
                d.Controls.Add(dole);
                d.AcceptButton = ok;
                d.CancelButton = ne;
                if (d.ShowDialog(this) != DialogResult.OK || lista.SelectedItem == null) return null;
                return ((StavkaPravila)lista.SelectedItem).K;
            }
        }

        private sealed class StavkaPravila
        {
            internal readonly IzborPravila K;
            internal StavkaPravila(IzborPravila k) { K = k; }
            public override string ToString() { return K.Opis; }
        }
    }
}
