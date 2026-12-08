using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Nov matični podatak (artikal prevoza) u Largu: naziv i puni naziv od naziva stanica relacije, JM1 i prodajna grupa
    // (kao kartice „Opšti podaci“, „Tehničko-planski“ i „Ostali podaci“ ekrana matičnih podataka u Largu). Prvo probni upis, pa potvrda.
    internal sealed class frmOPNoviArtikal : Form
    {
        private readonly UredjivacReda polja = new UredjivacReda("Nov matični podatak (artikal prevoza)");
        private readonly Label brojac = new Label { AutoSize = true };
        private readonly Button napravi = new Button { Text = "Napravi artikal", AutoSize = true };
        private readonly Button odustani = new Button { Text = "Odustani", AutoSize = true, DialogResult = DialogResult.Cancel };
        private bool radi;

        // Šifra i naziv napravljenog artikla (posle stvarnog upisa).
        internal int? Sifra { get; private set; }
        internal string Naziv { get; private set; }
        internal string PuniNaziv { get; private set; }

        internal frmOPNoviArtikal(string relacija)
        {
            Text = "Nov artikal prevoza";
            StartPosition = FormStartPosition.CenterParent;
            Width = Theme.Dp(760);
            Height = Theme.Dp(360);
            MinimizeBox = false;
            MaximizeBox = false;
            Font = Theme.Tekstualni(9f);

            polja.Tekst("PuniNaziv", "Puni naziv (do " + MaticniPodaciRepo.DuzinaPunogNaziva + " znakova; od naziva stanica)", siroko: true)
                .Tekst("Naziv", "Naziv (do " + MaticniPodaciRepo.DuzinaNaziva + " znakova; duži se skraćuje, npr. „DIMITROV. GR“)", siroko: true)
                .Izbor("JM1", "Jedinica mere 1").Izbor("ProdGrupa", "Prodajna grupa")
                .Dugmad(napravi, odustani);
            string puni = relacija ?? "";
            polja.Polje("PuniNaziv").Text = puni.Length > MaticniPodaciRepo.DuzinaPunogNaziva ? puni.Substring(0, MaticniPodaciRepo.DuzinaPunogNaziva) : puni;
            polja.Polje("Naziv").Text = puni;
            polja.Polje("Naziv").TextChanged += (s, e) => Brojac();
            polja.Polje("PuniNaziv").TextChanged += (s, e) => Brojac();
            napravi.Click += (s, e) => { var _ = Napravi(); };

            var napomena = new Label
            {
                Dock = DockStyle.Bottom, Height = Theme.Dp(44), Padding = new Padding(Theme.Dp(8), 0, 0, 0), ForeColor = Theme.TekstSporedni,
                Text = "Ostalo se upisuje kao kod artikala prevoza u Largu: šifra = sledeći broj, Kod = šifra, oznaka i karakterni ključ S (usluga),\n" +
                       "EAN slučajan. Prvo se radi probni upis, pa potvrda."
            };
            brojac.Dock = DockStyle.Bottom;
            brojac.Padding = new Padding(Theme.Dp(8), 0, 0, 0);
            polja.Kartica.Dock = DockStyle.Fill;
            Controls.Add(polja.Kartica);
            Controls.Add(brojac);
            Controls.Add(napomena);
            CancelButton = odustani;
            Shown += (s, e) => { polja.Kartica.Rasporedi(ClientSize.Width); Brojac(); var _ = Ucitaj(); };
            Resize += (s, e) => polja.Kartica.Rasporedi(ClientSize.Width);
        }

        private async Task Ucitaj()
        {
            await EkranOP.Ucitaj(this, MaticniPodaciRepo.Sifarnici, t =>
            {
                var jm = (ComboBox)polja.Polje("JM1");
                jm.DisplayMember = "Naziv"; jm.ValueMember = "ID"; jm.DataSource = t.Item1;
                jm.SelectedValue = "VOZ";
                var gr = (ComboBox)polja.Polje("ProdGrupa");
                gr.DisplayMember = "Naziv"; gr.ValueMember = "ID"; gr.DataSource = t.Item2;
                gr.SelectedValue = Pravila.ArtikalLargo.GrupaPrevoz;
            });
        }

        private void Brojac()
        {
            int n = polja.Tekst("Naziv").Length, p = polja.Tekst("PuniNaziv").Length;
            bool dugo = n > MaticniPodaciRepo.DuzinaNaziva || p > MaticniPodaciRepo.DuzinaPunogNaziva;
            brojac.Text = "Naziv: " + n + " / " + MaticniPodaciRepo.DuzinaNaziva + " znakova · Puni naziv: " + p + " / " + MaticniPodaciRepo.DuzinaPunogNaziva
                + (dugo ? "  ·  PREDUGAČKO: skratite pre upisa" : "");
            brojac.ForeColor = dugo ? Color.Firebrick : Theme.TekstSporedni;
        }

        private async Task Napravi()
        {
            if (radi) return;
            string naziv = polja.Tekst("Naziv").ToUpper(new System.Globalization.CultureInfo("sr-Latn-RS"));
            string puni = polja.Tekst("PuniNaziv").ToUpper(new System.Globalization.CultureInfo("sr-Latn-RS"));
            object jm = ((ComboBox)polja.Polje("JM1")).SelectedValue;
            int? grupa = polja.IzabranID("ProdGrupa");
            if (jm == null || !grupa.HasValue) { EkranOP.Poruka(this, "Izaberite jedinicu mere i prodajnu grupu."); return; }
            radi = true;
            try
            {
                List<string> isti = null;
                Tuple<int, string> proba = null;
                await EkranOP.Ucitaj(this, () => Tuple.Create(MaticniPodaciRepo.IstiNaziv(naziv, puni), MaticniPodaciRepo.NoviArtikalPrevoza(naziv, puni, Convert.ToString(jm), grupa.Value, true)),
                    r => { isti = r.Item1; proba = r.Item2; });
                if (proba == null) return;
                if (isti.Count > 0 && !EkranOP.Potvrdi(this, "U Largu već postoji artikal sa ovim nazivom:\n" + string.Join("\n", isti) + "\n\nIpak napraviti nov artikal?")) return;
                if (!EkranOP.Potvrdi(this, proba.Item2 + "\n\nUpisati artikal stvarno u Largo?")) return;
                Tuple<int, string> upis = null;
                await EkranOP.Ucitaj(this, () => MaticniPodaciRepo.NoviArtikalPrevoza(naziv, puni, Convert.ToString(jm), grupa.Value, false), r => upis = r);
                if (upis == null) return;
                Sifra = upis.Item1;
                Naziv = naziv;
                PuniNaziv = puni;
                EkranOP.Poruka(this, upis.Item2);
                DialogResult = DialogResult.OK;
                Close();
            }
            finally { radi = false; }
        }
    }
}
