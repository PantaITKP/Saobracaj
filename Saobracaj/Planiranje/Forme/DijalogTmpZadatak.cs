using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.TmpPlan;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Dodavanje i izmena taska na formi tmpJOBS. Dijalog samo skuplja podatke; upis i provere radi TmpIzmene.
    internal sealed class DijalogTmpZadatak : Form
    {
        private readonly UredjivacReda polja = new UredjivacReda("Task");
        private readonly UredjivacReda manevra = new UredjivacReda("Manevra");
        private readonly UlazPlana ulaz;
        private readonly int? rb;
        private readonly bool punjenje = true;
        private static readonly string[] Vrste = { VrstaZadatka.Prevoz, VrstaZadatka.Rezi, VrstaZadatka.Manevra, VrstaZadatka.Rasprema, VrstaZadatka.Cekanje };

        internal UnosZadatka Unos { get; private set; }

        internal DijalogTmpZadatak(UlazPlana u, PlanTmp plan, UnosZadatka n, DataTable stanice)
        {
            ulaz = u;
            rb = n.RB;
            Text = n.RB.HasValue ? "Izmena taska" : "Nov task";
            Font = Theme.Tekstualni(9.5f);
            BackColor = Color.White;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = ShowInTaskbar = false;
            ClientSize = new Size(Theme.Dp(620), Theme.Dp(560));

            polja.Izbor("Vrsta", "Vrsta").Datum("Polazak", "Polazak", true)
                .IzborSaPretragom("Prevoz", "Posao (ID / grupa)", true)
                .IzborSaPretragom("OdID", "Od stanice").IzborSaPretragom("DoID", "Do stanice")
                .Izbor("LokomotivaID", "Lokomotiva").Izbor("DrugaID", "Druga vučna lokomotiva")
                .Izbor("PreveziSeID", "Lokomotiva koja se prevozi u vozu").BrojPrazno("Trajanje", "Trajanje, min (prazno = računa program)")
                .IzborSaPretragom("MasinovodjaID", "Mašinovođa (prazno = predlaže program)", true);
            manevra.IzborVrednosti("Radnja", "Radnja", "", "postavku", "izvlačenje", "utovar", "istovar", "izmenu tov./praz.").Tekst("IK", "Industrijski kolosek")
                .Cekiranja("PoPotrebi", "Po potrebi").Tekst("Opis", "Tekst manevre u planu", true);

            Popuni("Vrsta", Vrste.Select(v => Tuple.Create((object)v, VrstaZadatka.Naziv(v))), false);
            Popuni("Prevoz", TmpSpisak.Poredak(u.Prevozi).Select(x => Tuple.Create((object)x.Kljuc, OpisPosla(x, u))), true);
            var loks = plan.Lokomotive.OrderBy(l => l.Oznaka, StringComparer.Ordinal).Select(l => Tuple.Create((object)l.ID, l.Oznaka + (l.Serija == null ? "" : " · " + (l.Serija.Elektro ? "E" : "D")) + (l.UPlanu ? "" : " · nije u planu"))).ToList();
            Popuni("LokomotivaID", loks, true);
            Popuni("DrugaID", loks, true);
            Popuni("PreveziSeID", loks, true);
            polja.IzvorIzbora("OdID", stanice, "Naziv", "ID", true);
            polja.IzvorIzbora("DoID", stanice, "Naziv", "ID", true);
            Popuni("MasinovodjaID", u.Osoblje == null ? (IEnumerable<Tuple<object, string>>)new Tuple<object, string>[0] : u.Osoblje.Radnici.Where(r => r.Osoba.Masinovodja && r.Do > plan.Od && r.Od < plan.Do).GroupBy(r => r.Osoba.DeSifra)
                .Select(g => Tuple.Create((object)g.Key, g.First().Osoba.Naziv + " · " + (g.First().OJ.HasValue ? u.Kontekst.Naziv(g.First().OJ) : "bez OJ") + " · " + string.Join(", ", g.OrderBy(r => r.Od).Select(r => (r.Redovni ? "" : IzvorOsobe.Naziv(r.Izvor) + " ") + r.Od.ToString("dd. HH:mm") + "–" + r.Do.ToString("HH:mm")).Distinct())))
                .OrderBy(x => x.Item2, StringComparer.CurrentCulture), true);

            Izaberi("Vrsta", n.Vrsta);
            Izaberi("Prevoz", n.Prevoz);
            Izaberi("LokomotivaID", n.LokomotivaID);
            Izaberi("DrugaID", n.DrugaID);
            Izaberi("PreveziSeID", n.PreveziSeID);
            Izaberi("OdID", n.OdID);
            Izaberi("DoID", n.DoID);
            Izaberi("MasinovodjaID", n.MasinovodjaID);
            ((DateTimePicker)polja.Polje("Polazak")).Value = n.Polazak;
            polja.Polje("Trajanje").Text = n.TrajanjeMin.HasValue ? n.TrajanjeMin.Value.ToString() : "";
            manevra.Polje("Opis").Text = n.ManevraOpis ?? "";

            Combo("Vrsta").SelectedIndexChanged += (s, e) => Omoguci();
            Combo("Prevoz").SelectedValueChanged += (s, e) => IzabranPosao();
            ((ComboBox)manevra.Polje("Radnja")).SelectedIndexChanged += (s, e) => SloziOpis();
            manevra.Polje("IK").TextChanged += (s, e) => SloziOpis();
            ((CheckBox)manevra.Polje("PoPotrebi")).CheckedChanged += (s, e) => SloziOpis();

            var kartice = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White };
            int y = 0;
            foreach (UredjivacReda x in new[] { polja, manevra })
            {
                kartice.Controls.Add(x.Kartica);
                x.Kartica.SetBounds(0, y, ClientSize.Width, x.Kartica.Rasporedi(ClientSize.Width));
                y += x.Kartica.Height;
            }
            var dugmad = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Theme.Dp(48), FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(Theme.Dp(8)) };
            var ok = new Button { Text = "Upiši u plan", Width = Theme.Dp(120), Height = Theme.Dp(30) };
            var ne = new Button { Text = "Odustani", DialogResult = DialogResult.Cancel, Width = Theme.Dp(100), Height = Theme.Dp(30) };
            ThemeApplier.StilDugmeta(ok, true);
            ThemeApplier.StilDugmeta(ne, false);
            ok.Click += (s, e) => Potvrdi();
            dugmad.Controls.Add(ok);
            dugmad.Controls.Add(ne);
            Controls.Add(kartice);
            Controls.Add(dugmad);
            AcceptButton = ok;
            CancelButton = ne;
            ClientSize = new Size(ClientSize.Width, Math.Min(y + dugmad.Height + Theme.Dp(4), Screen.PrimaryScreen.WorkingArea.Height - Theme.Dp(60)));
            punjenje = false;
            Omoguci();
        }

        internal static string OpisPosla(PrevozPosla x, UlazPlana u)
        {
            return x.Prikaz + " · " + (x.BrojKola.HasValue ? x.BrojKola + " " : "") + (string.IsNullOrWhiteSpace(x.Serija) ? "kola" : x.Serija) + (x.Tovareno.HasValue ? x.Tovareno.Value ? " tov." : " praz." : "")
                + " · " + (x.OdID.HasValue ? u.Kontekst.Naziv(x.OdID) : "?") + " – " + (x.DoID.HasValue ? u.Kontekst.Naziv(x.DoID) : "?");
        }

        private ComboBox Combo(string k) { return (ComboBox)polja.Polje(k); }

        private void Popuni(string kolona, IEnumerable<Tuple<object, string>> stavke, bool prazno)
        {
            var t = new DataTable();
            var l = stavke.ToList();
            t.Columns.Add("ID", l.Count > 0 ? l[0].Item1.GetType() : typeof(int));
            t.Columns.Add("Naziv");
            foreach (var x in l) t.Rows.Add(x.Item1, x.Item2);
            polja.IzvorIzbora(kolona, t, "Naziv", "ID", prazno);
        }

        private void Izaberi(string kolona, object v)
        {
            ComboBox c = Combo(kolona);
            // Dijalog još nije prikazan, pa lista vezana za podatke dobija stavke tek sa kontekstom forme.
            if (c.BindingContext == null) c.BindingContext = new BindingContext();
            if (v == null) c.SelectedIndex = c.Items.Count > 0 && Convert.ToString(c.GetItemText(c.Items[0])) == "" ? 0 : -1;
            else c.SelectedValue = v;
        }

        private int? Broj(string kolona)
        {
            object v = Combo(kolona).SelectedValue;
            return v == null || v == DBNull.Value ? (int?)null : Convert.ToInt32(v);
        }

        private string Vrsta { get { return Convert.ToString(Combo("Vrsta").SelectedValue); } }

        private PrevozPosla Posao
        {
            get
            {
                object v = Combo("Prevoz").SelectedValue;
                return v == null || v == DBNull.Value ? null : ulaz.Prevozi.FirstOrDefault(x => x.Kljuc == (string)v);
            }
        }

        private void Omoguci()
        {
            string v = Vrsta;
            bool voznja = v == VrstaZadatka.Prevoz || v == VrstaZadatka.Rezi;
            polja.Omoguci("Prevoz", v == VrstaZadatka.Prevoz || v == VrstaZadatka.Manevra);
            polja.Omoguci("DoID", voznja);
            polja.Omoguci("DrugaID", v != VrstaZadatka.Rezi);
            polja.Omoguci("PreveziSeID", v == VrstaZadatka.Prevoz);
            foreach (string k in new[] { "Radnja", "IK", "PoPotrebi", "Opis" }) manevra.Omoguci(k, v == VrstaZadatka.Manevra);
        }

        private void IzabranPosao()
        {
            PrevozPosla x = Posao;
            if (punjenje || x == null) return;
            if (Vrsta == VrstaZadatka.Manevra)
            {
                Izaberi("OdID", x.Grupa == 1 ? x.DoID ?? x.OdID : x.OdID);
                manevra.Polje("IK").Text = x.UtovarnoMesto ?? "";
                SloziOpis();
                return;
            }
            Izaberi("OdID", x.OdID);
            Izaberi("DoID", x.DoID);
        }

        private void SloziOpis()
        {
            string radnja = Convert.ToString(((ComboBox)manevra.Polje("Radnja")).SelectedItem), ik = manevra.Polje("IK").Text.Trim();
            if (punjenje || radnja.Length == 0) return;
            PrevozPosla x = Posao;
            string opis = x != null ? TmpDopuna.OpisManevre(radnja, x, ik) : radnja + (ik.Length == 0 ? "" : (radnja.StartsWith("izvl") ? " sa" : " na") + " IK „" + ik + "“");
            manevra.Polje("Opis").Text = (((CheckBox)manevra.Polje("PoPotrebi")).Checked ? "po potrebi " : "") + opis;
        }

        private void Potvrdi()
        {
            string v = Vrsta;
            bool voznja = v == VrstaZadatka.Prevoz || v == VrstaZadatka.Rezi;
            int? od = Broj("OdID"), doS = voznja ? Broj("DoID") : od;
            string t = polja.Polje("Trajanje").Text.Trim();
            int min = 0;
            string greska = !Broj("LokomotivaID").HasValue ? "Izabrati lokomotivu." : !od.HasValue ? "Izabrati stanicu." : !doS.HasValue ? "Izabrati krajnju stanicu."
                : v == VrstaZadatka.Prevoz && Posao == null && !rb.HasValue ? "Izabrati posao koji se prevozi." : t.Length > 0 && (!int.TryParse(t, out min) || min <= 0 || min > 2880) ? "Trajanje je broj minuta, od 1 do 2880." : null;
            if (greska != null) { EkranOP.Poruka(this, greska); return; }
            DateTime p = ((DateTimePicker)polja.Polje("Polazak")).Value;
            object posao = polja.Polje("Prevoz").Enabled ? Combo("Prevoz").SelectedValue : null;
            Unos = new UnosZadatka
            {
                RB = rb, Vrsta = v, Prevoz = posao == null || posao == DBNull.Value ? null : (string)posao, LokomotivaID = Broj("LokomotivaID"), DrugaID = v == VrstaZadatka.Rezi ? null : Broj("DrugaID"),
                PreveziSeID = v == VrstaZadatka.Prevoz ? Broj("PreveziSeID") : null, OdID = od.Value, DoID = doS.Value, Polazak = new DateTime(p.Year, p.Month, p.Day, p.Hour, p.Minute, 0),
                TrajanjeMin = min > 0 ? min : (int?)null, ManevraOpis = manevra.Polje("Opis").Text, MasinovodjaID = Broj("MasinovodjaID")
            };
            DialogResult = DialogResult.OK;
        }
    }
}
