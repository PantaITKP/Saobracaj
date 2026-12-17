using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Planiranje.Forme
{
    // Dorada mobile 009, Faza 2: „Objavi zaposlenima” za izabrani mesec i grupu sa taba Generisanje.
    // Samo kad je KpServer:Enabled = true; inače tab izgleda kao ranije.
    public partial class frmOPTurnusi
    {
        private readonly ComboBox cmbMesecObjave = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
        private readonly Label lblObjava = new Label { AutoSize = true };
        private bool objavaUkljucena;
        private int brojacObjave;

        private void DodajObjavu(KarticaPolja kart, List<Control> dugmad)
        {
            objavaUkljucena = MobilniTurnus.Ukljuceno;
            if (!objavaUkljucena) return;
            DateTime prvi = TurnusPlanRepo.PrviTekuceg(Danas);
            cmbMesecObjave.Items.Add(new StavkaMeseca { Mesec = prvi });
            cmbMesecObjave.Items.Add(new StavkaMeseca { Mesec = prvi.AddMonths(1) });
            cmbMesecObjave.SelectedIndex = 1;
            cmbMesecObjave.SelectedIndexChanged += (s, e) => { var _ = OsveziObjavu(); };
            kart.Polje(new Label { Text = "Mesec za objavu" }, cmbMesecObjave);
            Button b = EkranOP.Dugme("Objavi zaposlenima…", (s, e) => { var _ = ObjaviZaposlenima(); });
            dugmad.Add(b);
            lblObjava.Text = "Objava zaposlenima: …";
        }

        private DateTime? MesecObjave { get { var m = cmbMesecObjave.SelectedItem as StavkaMeseca; return m == null ? (DateTime?)null : m.Mesec; } }

        private List<RadnikTurnusa> RadniciGrupe()
        {
            return podaciGen == null ? new List<RadnikTurnusa>() : podaciGen.Radnici.ToList();
        }

        // Oznaka stanja meseca za grupu („Nije objavljeno” / „Objavljeno dd.MM. HH:mm” / „Ima neobjavljenih izmena (N)”).
        private async Task OsveziObjavu()
        {
            if (!objavaUkljucena) return;
            DateTime? mesec = MesecObjave;
            List<RadnikTurnusa> radnici = RadniciGrupe();
            if (!mesec.HasValue || radnici.Count == 0) { lblObjava.Text = "Objava zaposlenima: izaberite grupu sa planom."; return; }
            int moj = ++brojacObjave;
            try
            {
                PregledObjave p = await Task.Run(() => MobilniTurnus.Pregled(radnici, mesec.Value));
                if (IsDisposed || moj != brojacObjave) return;
                lblObjava.Text = "Objava zaposlenima, " + MobilniTurnus.NazivMeseca(mesec.Value) + ": " + p.Stanje;
            }
            catch (Exception ex)
            {
                if (!IsDisposed && moj == brojacObjave) lblObjava.Text = "Objava zaposlenima: stanje nije pročitano (" + ex.Message + ")";
            }
        }

        private async Task ObjaviZaposlenima()
        {
            DateTime? mesec = MesecObjave;
            List<RadnikTurnusa> radnici = RadniciGrupe();
            var st = cmbStanicaPlana.SelectedItem as StanicaTurnusa;
            if (!mesec.HasValue || st == null || radnici.Count == 0) { EkranOP.Poruka(this, "Izaberite grupu sa planom."); return; }
            PregledObjave p = null;
            await EkranOP.Ucitaj(this, () => MobilniTurnus.Pregled(radnici, mesec.Value), x => p = x);
            if (p == null) return;
            List<ObjavaZaposlenog> izbor = DijalogObjave(st.Naziv, p);
            if (izbor == null || izbor.Count == 0) return;
            List<RadnikTurnusa> zaObjavu = radnici.Where(r => izbor.Any(z => z.DeSifra == r.DeSifra)).ToList();
            RezultatObjave rez = null;
            await EkranOP.Ucitaj(this, () => MobilniTurnus.Objavi(mesec.Value, zaObjavu), x => rez = x);
            await OsveziObjavu();
            if (rez != null) EkranOP.Poruka(this, MobilniTurnus.NazivMeseca(mesec.Value) + ", " + st.Naziv + "\n\n" + rez.Opis);
        }

        // Pregled pre objave: mesec, broj zaposlenih, promenjeni dani od poslednje objave; izbor zaposlenih. null = odustao.
        private List<ObjavaZaposlenog> DijalogObjave(string grupa, PregledObjave p)
        {
            List<ObjavaZaposlenog> saPlanom = p.Zaposleni.Where(z => z.DanaPlana > 0).ToList();
            if (saPlanom.Count == 0) { EkranOP.Poruka(this, grupa + ": nema plana za " + MobilniTurnus.NazivMeseca(p.Mesec) + " – prvo „Generiši”."); return null; }
            using (var d = new Form
            {
                Text = "Objavi zaposlenima – " + MobilniTurnus.NazivMeseca(p.Mesec),
                FormBorderStyle = FormBorderStyle.Sizable, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false,
                ShowInTaskbar = false, ClientSize = new Size(Theme.Dp(720), Theme.Dp(460)), BackColor = Theme.Pozadina, Font = Font
            })
            {
                var lista = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
                foreach (ObjavaZaposlenog z in saPlanom)
                    lista.Items.Add(new StavkaObjave(z), z.Dozvoljen && z.DobijaObavestenje);
                lista.ItemCheck += (s, e) => { if (!((StavkaObjave)lista.Items[e.Index]).Z.Dozvoljen) e.NewValue = CheckState.Unchecked; };
                int prvih = saPlanom.Count(z => z.Dozvoljen && !z.Objavljen), promena = saPlanom.Count(z => z.Dozvoljen && z.Objavljen && z.Promenjeni.Count > 0);
                var vrh = new Label
                {
                    Dock = DockStyle.Top, AutoSize = false, Height = Theme.Dp(96), Padding = new Padding(Theme.Dp(8)),
                    Text = grupa + " · mesec " + MobilniTurnus.NazivMeseca(p.Mesec) + " · zaposlenih sa planom: " + saPlanom.Count + "\n" +
                           "Prva objava (obaveštenje „Novi turnus”): " + prvih + " · promenjeni posle poslednje objave („Promena turnusa”): " + promena +
                           " (dana: " + saPlanom.Where(z => z.Dozvoljen).Sum(z => z.Promenjeni.Count) + ")\n" +
                           "Zaposleni bez promena ne dobija novo obaveštenje. Cekirani dobijaju objavu u jednoj transakciji." +
                           (MobilniTurnus.TestRezim ? "\nTEST REŽIM: dozvoljeni su samo zaposleni " + string.Join(", ", MobilniTurnus.SamoZaposleni.Select(x => x.ToString()).ToArray()) + ", obaveštenja imaju „[TEST]”." : "")
                };
                var dole = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = Theme.Dp(44), Padding = new Padding(Theme.Dp(6)) };
                var odustani = new Button { Text = "Odustani", DialogResult = DialogResult.Cancel, AutoSize = true };
                var objavi = new Button { Text = "Objavi", DialogResult = DialogResult.OK, AutoSize = true, Name = "btnObjavi" };
                dole.Controls.Add(odustani);
                dole.Controls.Add(objavi);
                d.Controls.Add(lista);
                d.Controls.Add(vrh);
                d.Controls.Add(dole);
                d.AcceptButton = objavi;
                d.CancelButton = odustani;
                ThemeApplier.Apply(d);
                if (d.ShowDialog(this) != DialogResult.OK) return null;
                List<ObjavaZaposlenog> izbor = lista.CheckedItems.Cast<StavkaObjave>().Select(x => x.Z).Where(z => z.Dozvoljen).ToList();
                if (izbor.Count == 0) EkranOP.Poruka(this, "Nijedan zaposleni nije izabran.");
                return izbor;
            }
        }

        private sealed class StavkaObjave
        {
            internal readonly ObjavaZaposlenog Z;
            internal StavkaObjave(ObjavaZaposlenog z) { Z = z; }
            public override string ToString() { return Z.Naziv + " – " + Z.Opis; }
        }
    }
}
