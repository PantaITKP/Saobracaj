using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.TmpPlan;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Vožnja službenim automobilom u planu tmpJOBS: automobil, vozač i putnici. Put i vremena računa TmpIzmenePrevoza.
    internal sealed class DijalogTmpVoznja : Form
    {
        private sealed class Stavka
        {
            internal int? ID;
            internal string Naziv;
            public override string ToString() { return Naziv; }
        }

        private readonly ComboBox cboAuto = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, cboVozac = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly CheckedListBox lstPutnici = new CheckedListBox { CheckOnClick = true, IntegralHeight = false, HorizontalScrollbar = true };
        private readonly CheckBox chkZakljucana = new CheckBox { Text = "Zaključaj vožnju (ostaje i u novoj verziji plana)", AutoSize = true };
        private readonly int? rb;

        internal UnosVoznje Unos { get; private set; }

        internal DijalogTmpVoznja(UlazPlana ulaz, PlanTmp plan, UnosVoznje n, Func<int?, string> naziv)
        {
            rb = n.RB;
            Text = n.RB.HasValue ? "Izmena vožnje osoblja" : "Nova vožnja osoblja";
            Font = Theme.Tekstualni(9.5f);
            BackColor = Color.White;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = ShowInTaskbar = false;

            foreach (AutoPlana a in plan.Automobili.Where(q => q.UPlanu && q.StanicaID.HasValue && ulaz.Automobili.All(u => u.ID != q.ID || u.UPlanu)).OrderBy(q => q.Registracija, StringComparer.Ordinal))
                cboAuto.Items.Add(new Stavka { ID = a.ID, Naziv = a.Registracija + " – " + naziv(a.StanicaID) + " na početku plana" });
            Izaberi(cboAuto, n.VoziloID);

            // Putnici ove vožnje su prvi, a zatim ostala putovanja u blizini tog vremena.
            VoznjaAuta v = TmpPrikazPrevoza.Voznja(plan, n.RB);
            List<PutovanjeOsobe> p = plan.Putovanja.Where(q => q.Svrha != SvrhaPuta.Vozi && q.Nacin != NacinPuta.Tu && q.OdID != q.DoID && (v == null || Math.Abs((q.Polazak - v.Polazak).TotalHours) <= 8 || n.Putovanja.Contains(q.RB)))
                .OrderBy(q => n.Putovanja.Contains(q.RB) ? 0 : 1).ThenBy(q => q.Polazak).ToList();
            foreach (PutovanjeOsobe q in p)
                lstPutnici.Items.Add(new Stavka { ID = q.RB, Naziv = q.Osoba + ", " + SvrhaPuta.Naziv(q.Svrha) + " " + naziv(q.OdID) + " – " + naziv(q.DoID) + ", " + (q.Rok.HasValue ? "do " + q.Rok.Value.ToString("dd.MM. HH:mm") : "od " + q.Polazak.ToString("dd.MM. HH:mm")) + ", sada " + TmpPrikazPrevoza.Cime(plan, q) }, n.Putovanja.Contains(q.RB));

            cboVozac.Items.Add(new Stavka { Naziv = "(bira program među putnicima)" });
            var vozaci = ulaz.Osoblje == null ? new List<RadnikTmp>() : ulaz.Osoblje.Radnici.Where(r => r.Osoba.Auto && (p.Any(q => q.DeSifra == r.Osoba.DeSifra) || (r.Redovni && r.OJ.HasValue && r.Do > plan.Od && r.Od < plan.Do && plan.Osoblje.All(m => m.DeSifra != r.Osoba.DeSifra))));
            foreach (var g in vozaci.GroupBy(r => r.Osoba.DeSifra).OrderBy(g => p.Any(q => q.DeSifra == g.Key) ? 0 : 1).ThenBy(g => g.First().Osoba.Naziv, StringComparer.CurrentCulture))
                cboVozac.Items.Add(new Stavka { ID = g.Key, Naziv = g.First().Osoba.Naziv + (g.First().OJ.HasValue ? " (OJ " + naziv(g.First().OJ) + ")" : "") + (p.Any(q => q.DeSifra == g.Key) ? "" : " – kolega, vraća automobil") });
            Izaberi(cboVozac, n.VozacID);
            if (cboVozac.SelectedIndex < 0) cboVozac.SelectedIndex = 0;
            chkZakljucana.Checked = n.Zakljucana;

            int sirina = Theme.Dp(620), x = Theme.Dp(14), y = Theme.Dp(12);
            Action<string, Control, int> red = (natpis, c, visina) =>
            {
                Controls.Add(new Label { Text = natpis, AutoSize = true, Location = new Point(x, y), ForeColor = Theme.TekstSporedni });
                y += Theme.Dp(20);
                c.SetBounds(x, y, sirina - 2 * x, visina);
                Controls.Add(c);
                y += c.Height + Theme.Dp(10);
            };
            red("Automobil", cboAuto, Theme.Dp(26));
            red("Vozač", cboVozac, Theme.Dp(26));
            red("Putnici (put i vremena računa program)", lstPutnici, Theme.Dp(230));
            chkZakljucana.Location = new Point(x, y);
            Controls.Add(chkZakljucana);
            y += Theme.Dp(34);
            var ok = new Button { Text = "Upiši u plan" };
            var ne = new Button { Text = "Odustani", DialogResult = DialogResult.Cancel };
            ThemeApplier.StilDugmeta(ok, true);
            ThemeApplier.StilDugmeta(ne, false);
            ne.SetBounds(sirina - Theme.Dp(244), y, Theme.Dp(100), Theme.Dp(30));
            ok.SetBounds(sirina - Theme.Dp(134), y, Theme.Dp(120), Theme.Dp(30));
            ok.Click += (s, e) => Potvrdi();
            Controls.AddRange(new Control[] { ok, ne });
            ClientSize = new Size(sirina, y + Theme.Dp(42));
            AcceptButton = ok;
            CancelButton = ne;
        }

        private static void Izaberi(ComboBox c, int? id)
        {
            for (int i = 0; i < c.Items.Count; i++) if (id.HasValue && ((Stavka)c.Items[i]).ID == id) c.SelectedIndex = i;
        }

        private void Potvrdi()
        {
            if (cboAuto.SelectedItem == null) { EkranOP.Poruka(this, "Izabrati službeni automobil."); return; }
            if (lstPutnici.CheckedItems.Count == 0) { EkranOP.Poruka(this, "Izabrati bar jednog putnika."); return; }
            Unos = new UnosVoznje { RB = rb, VoziloID = ((Stavka)cboAuto.SelectedItem).ID, VozacID = cboVozac.SelectedItem == null ? null : ((Stavka)cboVozac.SelectedItem).ID, Zakljucana = chkZakljucana.Checked, Putovanja = lstPutnici.CheckedItems.Cast<Stavka>().Select(q => q.ID.Value).ToList() };
            DialogResult = DialogResult.OK;
        }
    }
}
