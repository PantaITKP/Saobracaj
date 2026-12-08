using System;
using System.Data;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Važeće porudžbine (Prodaja / Ponude, OP_059, 08.12.2026): kvačica „Važeća“ na porudžbini; po platiocu je važeća najviše jedna,
    // pa obeležavanje druge porudžbine istog platioca skida prethodnu. Ponude u porudžbinu prenosi stavke samo u važeću porudžbinu.
    public partial class frmOPVazecePorudzbine : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmOPVazecePorudzbine";
        public bool Pravo { get; }

        private readonly UredjivacReda filter = new UredjivacReda("Važeće porudžbine po platiocu");
        private readonly TabelaSaFilterom tabela = new TabelaSaFilterom("Broj", "Šifra platioca");
        private readonly Label poruka = new Label();
        private DataTable vezana;
        private bool osvezava, menja;

        public frmOPVazecePorudzbine()
        {
            InitializeComponent();
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(code);
        }

        private async Task Osvezi(int? izaberi)
        {
            DateTime od = filter.DatumVreme("Od").Date;
            await EkranOP.Ucitaj(this, () => VazecePorudzbineRepo.Lista(od), t =>
            {
                osvezava = true;
                try
                {
                    tabela.Prikazi(t, izaberi);
                    // Prikazi puni istu DataTable kad je šema ista; uz novu tabelu se događaj veže iznova.
                    if (vezana != tabela.Tabela)
                    {
                        if (vezana != null) vezana.ColumnChanged -= KolonaPromenjena;
                        vezana = tabela.Tabela;
                        vezana.ColumnChanged += KolonaPromenjena;
                    }
                }
                finally { osvezava = false; }
            });
        }

        // Kvačica u tabeli: odmah se upisuje (bez dugmeta Sačuvaj), pa se lista osvežava da se vidi skinuta prethodna oznaka.
        private void KolonaPromenjena(object s, DataColumnChangeEventArgs e)
        {
            if (osvezava || menja || e.Column.ColumnName != "Važeća") return;
            int broj = Convert.ToInt32(e.Row["Broj"]);
            bool vazeca = e.ProposedValue is bool && (bool)e.ProposedValue;
            BeginInvoke(new Action(() => { var _ = Postavi(broj, vazeca); }));
        }

        private async Task Postavi(int broj, bool vazeca)
        {
            if (menja) return;
            menja = true;
            try
            {
                string tekst = null;
                await EkranOP.Ucitaj(this, () => VazecePorudzbineRepo.Postavi(broj, vazeca), p => tekst = p);
                if (tekst != null) { poruka.Text = tekst; poruka.ForeColor = Color.FromArgb(0, 90, 30); }
            }
            finally { menja = false; }
            await Osvezi(broj);
        }

        private void PostaviIzabranu(bool vazeca)
        {
            DataRow r = tabela.IzabranRed;
            if (r == null) { EkranOP.Poruka(this, "Izaberite porudžbinu u tabeli."); return; }
            var _ = Postavi(Convert.ToInt32(r["Broj"]), vazeca);
        }

        private void PrimeniNoviIzgled()
        {
            var izgled = new IzgledForme(this, "Prodaja / Ponude", "Važeće porudžbine", null);

            filter.Datum("Od", "Porudžbine od datuma")
                .Dugmad(
                    EkranOP.Dugme("Osveži", (s, e) => { var _ = Osvezi(tabela.Izabran); }),
                    EkranOP.Dugme("Obeleži kao važeću", (s, e) => PostaviIzabranu(true)),
                    EkranOP.Dugme("Skini oznaku", (s, e) => PostaviIzabranu(false)));
            ((DateTimePicker)filter.Polje("Od")).Value = VazecePorudzbineRepo.OdDatuma;
            ((DateTimePicker)filter.Polje("Od")).ValueChanged += (s, e) => { var _ = Osvezi(tabela.Izabran); };

            tabela.Uredjive("Važeća")
                .Kolona("Datum", "Datum", "dd.MM.yyyy").Kolona("Iznos", "Iznos", "N2").Kolona("Obeleženo", "Obeleženo", "dd.MM.yyyy HH:mm");
            tabela.DodajUMeni("Obeleži kao važeću", () => PostaviIzabranu(true));
            tabela.DodajUMeni("Skini oznaku", () => PostaviIzabranu(false));
            // Važeća porudžbina je zelena.
            tabela.BojaReda = r => !r.IsNull("Važeća") && (bool)r["Važeća"] ? Color.FromArgb(214, 240, 214) : (Color?)null;

            poruka.Dock = DockStyle.Top;
            poruka.Height = Theme.Dp(26);
            poruka.TextAlign = ContentAlignment.MiddleLeft;
            poruka.Padding = new Padding(Theme.Dp(8), 0, 0, 0);
            poruka.ForeColor = Theme.TekstSporedni;
            poruka.Text = "Čekirajte „Važeća“ na porudžbini: po platiocu važi jedna, prethodna se sama skida. Ponude u porudžbinu prenosi stavke samo u važeću porudžbinu.";

            var strana = new Panel { Dock = DockStyle.Fill };
            tabela.Grid.Dock = DockStyle.Fill;
            strana.Controls.Add(tabela.Grid);
            strana.Controls.Add(poruka);
            filter.Kartica.Dock = DockStyle.Top;
            strana.Controls.Add(filter.Kartica);
            EventHandler rasporedi = (s, e) =>
            {
                if (strana.ClientSize.Width > 0) filter.Kartica.Height = filter.Kartica.Rasporedi(strana.ClientSize.Width);
            };
            strana.Resize += rasporedi;
            strana.HandleCreated += rasporedi;

            Load += (s, e) => { var _ = Osvezi(null); };
            izgled.Zavrsi(strana, 1300, 800);
        }
    }
}
