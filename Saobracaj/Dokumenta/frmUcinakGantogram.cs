using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Forme;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Tema;

namespace Saobracaj.Dokumenta
{
    // Pregled učinka, dugme „Gantogram“: smene (Aktivnosti) čekiranih radnika u periodu, red je radnik, traka je smena od–do.
    // Boja trake je aktivnost sa najvećim iznosom u smeni (bez iznosa: sa najviše sati); opis na prelazu mišem daje stavke. Samo čitanje.
    internal sealed class frmUcinakGantogram : BaseForm
    {
        private static readonly Color[] Paleta =
        {
            Color.FromArgb(65, 126, 180), Color.FromArgb(46, 125, 50), Color.FromArgb(142, 36, 170), Color.FromArgb(239, 108, 0),
            Color.FromArgb(0, 131, 143), Color.FromArgb(109, 76, 65), Color.FromArgb(198, 40, 40), Color.FromArgb(57, 73, 171),
            Color.FromArgb(124, 179, 66), Color.FromArgb(84, 110, 122), Color.FromArgb(216, 27, 96), Color.FromArgb(249, 168, 37)
        };
        private static readonly Color BezStavki = Color.FromArgb(150, 150, 150);
        private const string NemaStavki = "(bez stavki)";

        private readonly List<UcinakRadnik> radnici;
        private readonly DateTime od, doVremena;
        private readonly GanttPanel gantt = new GanttPanel { Dock = DockStyle.Fill, NaslovImena = "Radnik" };
        private readonly FlowLayoutPanel legenda = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), Theme.Dp(6)) };
        private readonly Label lblStanje = new Label();

        internal frmUcinakGantogram(List<UcinakRadnik> radnici, DateTime od, DateTime doVremena)
        {
            this.radnici = radnici;
            this.od = od;
            this.doVremena = doVremena;
            Text = "Gantogram rada radnika";
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            PrimeniIzgled();
        }

        private void PrimeniIzgled()
        {
            string period = od.ToString("dd.MM.yyyy HH:mm") + " – " + doVremena.ToString("dd.MM.yyyy HH:mm");
            var izgled = new IzgledForme(this, "Evidencija rada / Pregled učinka", "Gantogram rada · " + period, null);

            var traka = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(Theme.Dp(8), Theme.Dp(6), Theme.Dp(8), Theme.Dp(4)) };
            foreach (Button b in new[] { EkranOP.Dugme("Osveži", (s, e) => { var _ = Ucitaj(); }), EkranOP.Dugme("Zatvori", (s, e) => Close()) })
            {
                ThemeApplier.StilDugmeta(b, b.Text == "Osveži");
                b.Height = Theme.Dp(30);
                b.Width = TextRenderer.MeasureText(b.Text, Theme.Tekstualni(9f, true)).Width + Theme.Dp(24);
                b.Margin = new Padding(0, Theme.Dp(2), Theme.Dp(6), Theme.Dp(2));
                traka.Controls.Add(b);
            }
            lblStanje.AutoSize = true;
            lblStanje.Font = Theme.Tekstualni(9f, true);
            lblStanje.ForeColor = Theme.TekstSporedni;
            lblStanje.Margin = new Padding(Theme.Dp(6), Theme.Dp(9), Theme.Dp(6), 0);
            traka.Controls.Add(lblStanje);

            gantt.Kolone.Add(new GanttKolona { Naslov = "Smena", Sirina = Theme.Dp(54) });
            gantt.Kolone.Add(new GanttKolona { Naslov = "Sati", Sirina = Theme.Dp(64) });
            gantt.Kolone.Add(new GanttKolona { Naslov = "Po stavkama", Sirina = Theme.Dp(92) });

            var okvir = new Panel { BackColor = Color.White };
            okvir.Controls.Add(gantt);
            okvir.Controls.Add(legenda);
            okvir.Controls.Add(traka);

            Load += (s, e) => { var _ = Ucitaj(); };
            izgled.Zavrsi(okvir, 1500, 820);
            izgled.PrikaziDelove(false, true, 0);
        }

        private async Task Ucitaj()
        {
            lblStanje.Text = "Učitavam…";
            try
            {
                DataTable t = await Task.Run(() => UcinakPodaci.Ucitaj(radnici, od, doVremena));
                if (IsDisposed) return;
                Prikazi(t);
            }
            catch (SqlException ex)
            {
                if (IsDisposed) return;
                lblStanje.Text = "Greška pri učitavanju.";
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private sealed class Smena
        {
            public int ID, Radnik;
            public DateTime Od, Do;
            public decimal Sati, Iznos;
            public string Opis, Glavna;
            public readonly List<DataRow> Stavke = new List<DataRow>();
        }

        private void Prikazi(DataTable t)
        {
            var smene = new List<Smena>();
            foreach (IGrouping<int, DataRow> g in t.Rows.Cast<DataRow>().GroupBy(r => Convert.ToInt32(r["SmenaID"])))
            {
                DataRow prvi = g.First();
                var s = new Smena
                {
                    ID = g.Key,
                    Radnik = Convert.ToInt32(prvi["Zaposleni"]),
                    Od = Convert.ToDateTime(prvi["VremeOd"]),
                    Do = prvi.IsNull("VremeDo") ? Convert.ToDateTime(prvi["VremeOd"]) : Convert.ToDateTime(prvi["VremeDo"]),
                    Sati = UcinakPodaci.Broj(prvi, "SatiSmene"),
                    Opis = UcinakPodaci.Tekst(prvi, "Opis")
                };
                s.Stavke.AddRange(g.Where(r => !r.IsNull("StavkaID")));
                s.Iznos = s.Stavke.Sum(r => UcinakPodaci.Broj(r, "Iznos"));
                s.Glavna = s.Stavke.Count == 0 ? NemaStavki
                    : s.Stavke.GroupBy(r => UcinakPodaci.Tekst(r, "Aktivnost"))
                        .OrderByDescending(x => x.Sum(r => UcinakPodaci.Broj(r, "Iznos"))).ThenByDescending(x => x.Sum(r => UcinakPodaci.Broj(r, "Sati")))
                        .First().Key;
                smene.Add(s);
            }

            // Boje po aktivnosti: najčešće aktivnosti dobijaju prve boje palete.
            List<string> aktivnosti = smene.Where(s => s.Glavna != NemaStavki).GroupBy(s => s.Glavna).OrderByDescending(x => x.Count()).Select(x => x.Key).ToList();
            var boje = new Dictionary<string, Color> { { NemaStavki, BezStavki } };
            for (int i = 0; i < aktivnosti.Count; i++) boje[aktivnosti[i]] = Paleta[i % Paleta.Length];

            var redovi = new List<GanttRed>();
            foreach (UcinakRadnik r in radnici)
            {
                List<Smena> njegove = smene.Where(s => s.Radnik == r.Sifra).ToList();
                redovi.Add(new GanttRed
                {
                    Kljuc = r.Sifra,
                    Naslov = r.Ime,
                    Podnaslov = r.RadnoMesto,
                    Vrednosti = new[] { njegove.Count.ToString(), njegove.Sum(s => s.Sati).ToString("N2"), njegove.Sum(s => s.Iznos).ToString("N2") }
                });
            }

            // Smena bez trajanja (od = do) dobija 15 minuta da se vidi.
            var trake = smene.Select(s => new GanttTraka
            {
                RedKljuc = s.Radnik,
                Od = s.Od,
                Do = s.Do > s.Od ? s.Do : s.Od.AddMinutes(15),
                Tekst = TekstTrake(s),
                Opis = OpisSmene(s),
                Vrsta = VrstaTrake.Posao,
                Boja = boje[s.Glavna],
                ZapisID = s.ID
            }).ToList();

            // Smena koja počinje u periodu, a završava se posle njega (npr. godišnji odmor) vidi se cela.
            DateTime kraj = smene.Count == 0 ? doVremena : new[] { doVremena, smene.Max(s => s.Do) }.Max();
            if (kraj > kraj.Date) kraj = kraj.Date.AddDays(1);
            gantt.Prikazi(od.Date, kraj, false, redovi, trake);

            PopuniLegendu(boje, smene);
            lblStanje.Text = radnici.Count + " radnika · " + smene.Count + " smena · " + smene.Sum(s => s.Sati).ToString("N2") + " h · po stavkama " + smene.Sum(s => s.Iznos).ToString("N2");
        }

        private static string TekstTrake(Smena s)
        {
            if (s.Stavke.Count > 0) return string.Join(", ", s.Stavke.Select(r => UcinakPodaci.Tekst(r, "Aktivnost")).Distinct());
            return s.Opis.Length > 0 ? s.Opis : NemaStavki;
        }

        private static string OpisSmene(Smena s)
        {
            var linije = new List<string>
            {
                "Smena " + s.ID + ": " + s.Od.ToString("dd.MM.yyyy HH:mm") + " – " + s.Do.ToString("dd.MM.yyyy HH:mm") + " · " + s.Sati.ToString("N2") + " h"
            };
            foreach (DataRow r in s.Stavke)
            {
                bool poSatu = !r.IsNull("PoSatu") && Convert.ToBoolean(r["PoSatu"]);
                string kolicina = poSatu ? UcinakPodaci.Broj(r, "Sati").ToString("N2") + " h" : UcinakPodaci.Broj(r, "BrojVagona").ToString("N0") + " kola";
                string napomena = UcinakPodaci.Tekst(r, "Napomena");
                linije.Add("  • " + UcinakPodaci.Tekst(r, "Aktivnost") + " (" + (poSatu ? "po satu" : "po učinku") + "): " + kolicina + " · " + UcinakPodaci.Broj(r, "Iznos").ToString("N2")
                    + (napomena.Length > 0 ? " · " + napomena : ""));
            }
            linije.Add("Po stavkama: " + s.Iznos.ToString("N2"));
            if (s.Opis.Length > 0) linije.Add("Opis: " + s.Opis);
            return string.Join("\n", linije);
        }

        private void PopuniLegendu(Dictionary<string, Color> boje, List<Smena> smene)
        {
            legenda.SuspendLayout();
            foreach (Control c in legenda.Controls.Cast<Control>().ToList()) c.Dispose();
            legenda.Controls.Clear();
            legenda.Controls.Add(new Label { Text = "Boja = aktivnost sa najvećim iznosom u smeni:", AutoSize = true, Font = Theme.Tekstualni(8.5f, true), ForeColor = Theme.TekstSporedni, Margin = new Padding(0, Theme.Dp(3), Theme.Dp(8), 0) });
            foreach (KeyValuePair<string, Color> b in boje.Where(x => smene.Any(s => s.Glavna == x.Key)).OrderBy(x => x.Key == NemaStavki))
            {
                legenda.Controls.Add(new Label
                {
                    Text = b.Key + " (" + smene.Count(s => s.Glavna == b.Key) + ")",
                    AutoSize = true,
                    BackColor = b.Value,
                    ForeColor = Color.White,
                    Font = Theme.Tekstualni(8.5f),
                    Padding = new Padding(Theme.Dp(6), Theme.Dp(2), Theme.Dp(6), Theme.Dp(2)),
                    Margin = new Padding(0, 0, Theme.Dp(6), Theme.Dp(4))
                });
            }
            legenda.ResumeLayout();
        }
    }
}
