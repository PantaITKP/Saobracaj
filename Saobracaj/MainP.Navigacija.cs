using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;
using Saobracaj.Lokalizacija;

namespace Saobracaj
{
    // Forme otvorene iz glavnog menija prikazuju se unutar glavnog prozora, kao MDI:
    // jezičci otvorenih formi u gornjoj traci, istorija Nazad / Napred i povratak na meni modula.
    public partial class MainP
    {
        // Stranica istorije: meni modula (Forma == null) ili otvorena forma.
        private class Stranica
        {
            public int Modul;
            public Form Forma;

            public bool Isto(Stranica druga) => druga != null && Forma == druga.Forma && (Forma != null || Modul == druga.Modul);
        }

        private class OtvorenaForma
        {
            public Form Forma;
            public int Modul;
            public string Naziv;
        }

        // Stavka menija iz koje je forma upravo pokrenuta: modul i naziv jezička.
        private class IzvorForme
        {
            public int Modul;
            public string Naziv;
        }

        private const int WM_XBUTTONUP = 0x020C;

        private readonly List<Stranica> istorija = new List<Stranica>();
        private int pozicija = -1;
        private readonly List<OtvorenaForma> otvorene = new List<OtvorenaForma>();
        private Panel domacinForme;
        private Form prikazanaForma;
        private IzvorForme izvorForme;

        private void PripremiNavigaciju()
        {
            domacinForme = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Pozadina, Visible = false };
            hero.Nazad += (s, e) => Nazad();
            hero.Napred += (s, e) => Napred();
            hero.NaMeni += (s, e) => NaMeni();
            hero.FormaIzabrana += (s, f) => IdiNa(StranicaForme(f));
            hero.FormaZatvori += (s, f) => f.Close();

            var mis = new MisNavigacija(this);
            Application.AddMessageFilter(mis);
            Disposed += (s, e) => Application.RemoveMessageFilter(mis);
        }

        // Pokretanje stavke sa kartice: dugme ribbon-a otvara formu, a OtvoriUnutar zna odakle je pozvano.
        private void PokreniStavku(int modul, ToolStripButton dugme)
        {
            izvorForme = new IzvorForme { Modul = modul, Naziv = dugme.Text };
            try { dugme.PerformClick(); }
            finally { izvorForme = null; }
        }

        // Umesto forma.Show(): forma postaje deo glavnog prozora. Ista forma pod istim nazivom se ne otvara dvaput,
        // već se prikaže otvorena; vraća formu koja se vidi (novu ili postojeću).
        private Form OtvoriUnutar(Form forma, string naziv = null)
        {
            naziv = naziv ?? izvorForme?.Naziv ?? NaslovForme(forma);
            OtvorenaForma postojeca = otvorene.Find(o => o.Forma.GetType() == forma.GetType() && o.Naziv == naziv);
            if (postojeca != null)
            {
                forma.Dispose();
                IdiNa(StranicaForme(postojeca.Forma));
                return postojeca.Forma;
            }

            var o2 = new OtvorenaForma
            {
                Forma = forma,
                Modul = izvorForme?.Modul ?? aktivniModul,
                Naziv = naziv
            };
            forma.WindowState = FormWindowState.Normal;
            // Forme koje se same maksimizuju u Load-u ostaju u prostoru glavnog prozora.
            forma.Load += (s, e) => forma.WindowState = FormWindowState.Normal;
            forma.TopLevel = false;
            forma.FormBorderStyle = FormBorderStyle.None;
            // IzgledForme postavlja najmanju veličinu prozora; ugrađena forma prati prostor glavnog prozora.
            forma.MinimumSize = Size.Empty;
            forma.MaximumSize = Size.Empty;
            forma.Dock = DockStyle.Fill;
            forma.Visible = false;
            // Zaglavlje se pravi u konstruktoru ili u Load-u forme, pa se sažima u oba slučaja.
            SaziZaglavlje(forma);
            forma.Load += (s, e) => SaziZaglavlje(forma);
            domacinForme.Controls.Add(forma);
            // Naziv je vec odredjen, pa prevod ne menja identitet forme.
            Prevodilac.Primeni(forma);
            forma.FormClosed += (s, e) => FormaZatvorena(forma);
            forma.Disposed += (s, e) => FormaZatvorena(forma);
            otvorene.Add(o2);
            IdiNa(StranicaForme(forma));
            return forma;
        }

        private static void SaziZaglavlje(Form forma)
        {
            foreach (GlavaForme glava in forma.Controls.OfType<GlavaForme>())
                glava.Ugradjena = true;
        }

        // Naslov prikazane forme ide u naslovnu traku glavnog prozora, umesto bordo zaglavlja forme.
        private static string NaslovProzora(OtvorenaForma o)
        {
            GlavaForme glava = o.Forma.Controls.OfType<GlavaForme>().FirstOrDefault();
            if (glava == null) return Jezik.T(o.Naziv);
            return string.IsNullOrWhiteSpace(glava.Putanja) ? Jezik.T(glava.Naslov) : Jezik.T(glava.Naslov) + "  —  " + Jezik.T(glava.Putanja);
        }

        // Naslov bez prefiksa programa („Kombinovani prevoz - Stanice“ → „Stanice“), za forme otvorene van kartica.
        private static string NaslovForme(Form forma)
        {
            string naslov = (forma.Text ?? "").Trim();
            int crta = naslov.LastIndexOf(" - ", StringComparison.Ordinal);
            if (crta >= 0) naslov = naslov.Substring(crta + 3).Trim();
            return naslov.Length > 0 ? naslov : forma.GetType().Name;
        }

        private Stranica StranicaForme(Form forma)
        {
            OtvorenaForma o = otvorene.Find(x => x.Forma == forma);
            return new Stranica { Modul = o?.Modul ?? aktivniModul, Forma = forma };
        }

        // Nova stranica briše stranice „napred“ (kao u pregledaču), ali forme sa njih ostaju otvorene u jezičcima.
        private void IdiNa(Stranica s, bool zadrziPretragu = false)
        {
            if (pozicija >= 0 && istorija[pozicija].Isto(s))
            {
                Prikazi(s, zadrziPretragu);
                return;
            }
            if (pozicija < istorija.Count - 1)
                istorija.RemoveRange(pozicija + 1, istorija.Count - pozicija - 1);
            istorija.Add(s);
            pozicija = istorija.Count - 1;
            Prikazi(s, zadrziPretragu);
        }

        private void Nazad()
        {
            if (pozicija <= 0) return;
            pozicija--;
            Prikazi(istorija[pozicija], false);
        }

        private void Napred()
        {
            if (pozicija >= istorija.Count - 1) return;
            pozicija++;
            Prikazi(istorija[pozicija], false);
        }

        private void NaMeni()
        {
            if (prikazanaForma != null) IdiNa(new Stranica { Modul = aktivniModul });
        }

        private void Prikazi(Stranica s, bool zadrziPretragu)
        {
            SuspendLayout();
            if (s.Forma == null) PrikaziMeni(s.Modul, zadrziPretragu);
            else PrikaziFormu(otvorene.Find(o => o.Forma == s.Forma));
            ResumeLayout(true);
            OsveziNavigaciju();
        }

        private void PrikaziFormu(OtvorenaForma o)
        {
            aktivniModul = o.Modul;
            prikazanaForma = o.Forma;
            bocniMeni.Izaberi(o.Modul);
            domacinForme.Visible = true;
            foreach (OtvorenaForma druga in otvorene)
                if (druga != o) druga.Forma.Visible = false;
            // Prvi Show pokreće Load forme.
            o.Forma.Show();
            o.Forma.BringToFront();
            dashboard.Visible = false;
            grupeMenija.Visible = false;
            hero.PostaviModul(Jezik.T(moduliMenija[o.Modul].Naziv));
            hero.Sazet = true;
            hero.Visible = true;
            Text = NaslovProzora(o);
            PrikaziKarticeZaModul();
            o.Forma.Select();
        }

        private string NazivStranice(Stranica s)
        {
            if (s.Forma == null) return Jezik.T(moduliMenija[s.Modul].Naziv);
            return Jezik.T(otvorene.Find(o => o.Forma == s.Forma)?.Naziv ?? s.Forma.Text);
        }

        private void OsveziNavigaciju()
        {
            hero.PostaviNavigaciju(
                pozicija > 0 ? NazivStranice(istorija[pozicija - 1]) : null,
                pozicija < istorija.Count - 1 ? NazivStranice(istorija[pozicija + 1]) : null,
                prikazanaForma != null);
            hero.PostaviForme(otvorene.Select(o => new KeyValuePair<Form, string>(o.Forma, Jezik.T(o.Naziv))), prikazanaForma);
        }

        // Zatvorena forma nestaje iz istorije; ako se ona videla, prikazuje se prethodna stranica.
        private void FormaZatvorena(Form forma)
        {
            otvorene.RemoveAll(o => o.Forma == forma);
            var nova = new List<Stranica>();
            int novaPozicija = -1;
            for (int i = 0; i < istorija.Count; i++)
            {
                Stranica s = istorija[i];
                if (s.Forma != forma && (nova.Count == 0 || !nova[nova.Count - 1].Isto(s)))
                    nova.Add(s);
                if (i == pozicija) novaPozicija = nova.Count - 1;
            }
            if (nova.Count == 0) nova.Add(new Stranica { Modul = aktivniModul });
            istorija.Clear();
            istorija.AddRange(nova);
            pozicija = Math.Max(0, novaPozicija);
            if (IsDisposed || Disposing) return;
            if (prikazanaForma == forma)
            {
                prikazanaForma = null;
                Prikazi(istorija[pozicija], false);
            }
            else
                OsveziNavigaciju();
        }

        // Glavni prozor se zatvara tek kad se zatvore sve ugrađene forme (one mogu da pitaju za nesačuvane izmene).
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            foreach (OtvorenaForma o in otvorene.ToList())
            {
                o.Forma.Close();
                if (otvorene.Contains(o))
                {
                    e.Cancel = true;
                    IdiNa(StranicaForme(o.Forma));
                    break;
                }
            }
            base.OnFormClosing(e);
        }

        private bool NavigacioniTaster(Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Alt | Keys.Left: Nazad(); return true;
                case Keys.Alt | Keys.Right: Napred(); return true;
                case Keys.Alt | Keys.Home: NaMeni(); return true;
                case Keys.Control | Keys.F4:
                    if (prikazanaForma == null) return false;
                    prikazanaForma.Close();
                    return true;
                default: return false;
            }
        }

        // Bočni tasteri miša (nazad / napred) dok je glavni prozor aktivan.
        private sealed class MisNavigacija : IMessageFilter
        {
            private readonly MainP glavni;

            public MisNavigacija(MainP glavni)
            {
                this.glavni = glavni;
            }

            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != WM_XBUTTONUP || Form.ActiveForm != glavni) return false;
                int dugme = (int)(((long)m.WParam >> 16) & 0xFFFF);
                if (dugme == 1) glavni.Nazad();
                else if (dugme == 2) glavni.Napred();
                else return false;
                return true;
            }
        }
    }
}
