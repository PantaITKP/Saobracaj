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
    // Novi glavni meni. Ribbon ostaje kao izvor stavki: svaka stavka poziva PerformClick postojećeg
    // dugmeta, pa otvaranje formi i provera prava u MainP.cs ostaju isti, a nova dugmad se sama pojave u meniju.
    public partial class MainP
    {
        private class ModulMenija
        {
            public string Naziv;
            public Ikona Ikona;
            public List<GrupaMenija> Grupe = new List<GrupaMenija>();
        }

        private class GrupaMenija
        {
            public string Naziv;
            public List<ToolStripButton> Stavke;
            public int Kolona = -1;
        }

        private readonly List<ModulMenija> moduliMenija = new List<ModulMenija>();
        private SideMenu bocniMeni;
        private HeroMeni hero;
        private MrezaKartica grupeMenija;
        private Saobracaj.Dashboard.JobsDashboard dashboard;
        private const int DashboardModul = 0;
        private int transportModul = 3;
        private int pripremaModul = -1;
        private int aktivniModul = DashboardModul;

        private bool NaDashboardu => aktivniModul == DashboardModul;

        private void PrimeniNoviIzgled()
        {
            SuspendLayout();
            DodajMapuLokomotiva();
            DodajTaskove();
            DodajZahteveZaposlenih();   // 009, samo uz KpServer:Enabled
            DodajJobs();
            DodajPonude();
            DodajPregledUcinka();
            UrediTransport();
            UrediAdministraciju();
            UcitajStavkeIzRibona();
            IzdvojiProdajuIKontrolu();
            // Dashboard je prvi modul u bočnom meniju i početna strana programa; ostali moduli su redom iz ribbon-a.
            moduliMenija.Insert(DashboardModul, new ModulMenija { Naziv = "Dashboard", Ikona = Ikona.Tabla });
            transportModul = moduliMenija.FindIndex(m => m.Naziv == toolStripTabItem3.Text);
            pripremaModul = moduliMenija.FindIndex(m => m.Naziv == toolStripTabItem2.Text);
            // Ribbon se ne prikazuje, ali njegova dugmad i dalje nose događaje.
            Controls.Remove(ribbonControlAdv1);

            BackColor = Theme.Pozadina;
            KeyPreview = true;
            Rectangle radno = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(Theme.Dp(1440), radno.Width - Theme.Dp(16)), Math.Min(Theme.Dp(900), radno.Height - Theme.Dp(40)));
            MinimumSize = new Size(Math.Min(Theme.Dp(1000), radno.Width), Math.Min(Theme.Dp(640), radno.Height));
            StartPosition = FormStartPosition.CenterScreen;

            bocniMeni = new SideMenu(Korisnik);
            foreach (ModulMenija m in moduliMenija)
                bocniMeni.DodajModul(Jezik.T(m.Naziv), m.Ikona);
            bocniMeni.ModulIzabran += (s, i) => PrikaziModul(i);

            hero = new HeroMeni(Korisnik);
            // Stare prečice (Novi radni nalog, Centralna tabla, Najavljeni vozovi, Pronađi vagon) ostaju u grupama i pretrazi.
            DodajKarticeStanja();
            DodajIzborJezika();
            PripremiNavigaciju();
            hero.Pretraga.TextChanged += (s, e) =>
            {
                // Pretraga sa otvorene forme vraća na meni modula, gde se vide pogoci.
                if (prikazanaForma != null && hero.Pretraga.TextLength > 0)
                    IdiNa(new Stranica { Modul = aktivniModul }, true);
                else
                    PrikaziSadrzaj();
            };
            hero.Pretraga.KeyDown += PretragaTaster;

            grupeMenija = new MrezaKartica { Dock = DockStyle.Fill };

            // Dashboard zauzima ceo glavni deo; dok se vidi, bordo zaglavlje i grupe formi su skriveni.
            // „Otvori JOBS“ otvara ekran JOBS kao iz menija (pravo proverava forma).
            dashboard = new Saobracaj.Dashboard.JobsDashboard(Korisnik) { Dock = DockStyle.Fill, Visible = false };
            dashboard.OtvoriJobs += (s, e) =>
            {
                var forma = new Saobracaj.Planiranje.Forme.frmOPJobs();
                if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
            };
            // Dvoklik na posao: ekran JOBS postavljen na taj posao.
            dashboard.OtvoriJob += (s, id) =>
            {
                var forma = Saobracaj.Planiranje.Forme.frmOPJobs.ZaPosao(id);
                if (forma.Pravo) OtvoriUnutar(forma, "JOBS " + id); else forma.Dispose();
            };

            // Redosled dodavanja određuje dokovanje: poslednja dodata kontrola se prva rasporedi.
            var glavniDeo = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Pozadina };
            glavniDeo.Controls.Add(dashboard);
            glavniDeo.Controls.Add(grupeMenija);
            glavniDeo.Controls.Add(domacinForme);
            glavniDeo.Controls.Add(hero);
            Controls.Add(glavniDeo);
            Controls.Add(bocniMeni);

            PrikaziModul(DashboardModul);
            ResumeLayout(true);
        }

        // Grupa „Jezik“ u Administraciji: izbor vazi odmah za nove forme, a meni posle ponovnog pokretanja.
        private void DodajIzborJezika()
        {
            ModulMenija modul = moduliMenija.Find(m => m.Naziv == toolStripTabItem7.Text);
            if (modul == null) return;
            var stavke = new List<ToolStripButton>();
            foreach (var izbor in new[]
            {
                new { Naziv = "Srpski", Jezik = Jezici.Srpski },
                new { Naziv = "English", Jezik = Jezici.Engleski },
                new { Naziv = "Slovenčina", Jezik = Jezici.Slovacki }
            })
            {
                var dugme = new ToolStripButton(izbor.Naziv) { DisplayStyle = ToolStripItemDisplayStyle.Text };
                Jezici jezik = izbor.Jezik;
                dugme.Click += (s, e) => PromeniJezik(jezik);
                stavke.Add(dugme);
            }
            modul.Grupe.Add(new GrupaMenija { Naziv = "Jezik", Stavke = stavke });
        }

        private void PromeniJezik(Jezici jezik)
        {
            if (jezik == Jezik.Trenutni) return;
            Jezik.Postavi(jezik);
            if (MessageBox.Show(this, Jezik.T("Jezik je promenjen. Meni se menja posle ponovnog pokretanja programa. Pokrenuti ponovo sada?"),
                    Jezik.T("Jezik"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                Application.Restart();
        }

        // Transport / Tabla, odmah posle Planera i DispMain-a; meni stavke čita iz ribbon-a.
        private void DodajMapuLokomotiva()
        {
            var dugme = new ToolStripButton("Mapa lokomotiva") { DisplayStyle = ToolStripItemDisplayStyle.Text, Name = "tsbOPMapa" };
            dugme.Click += (s, e) =>
            {
                var forma = new Saobracaj.Planiranje.Forme.frmOPMapa();
                if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
            };
            toolStripEx10.Items.Insert(toolStripEx10.Items.IndexOf(toolStripButton139) + 1, dugme);
        }

        // Evidencija rada: pregled ucinka stoji odmah posle "Izvestaj zarade", sa istim pravom pristupa.
        private void DodajPregledUcinka()
        {
            foreach (ToolStripButton posle in new[] { toolStripButton68, toolStripButton76 })
            {
                ToolStrip grupa = posle.Owner;
                if (grupa == null) continue;
                var dugme = new ToolStripButton("Pregled ucinka") { DisplayStyle = ToolStripItemDisplayStyle.Text };
                dugme.Click += (s, e) =>
                {
                    if (Korisnik != "admin") { MessageBox.Show("Nemate prava za pristup ovoj formi"); return; }
                    OtvoriUnutar(new Dokumenta.frmPregledUcinka());
                };
                grupa.Items.Insert(grupa.Items.IndexOf(posle) + 1, dugme);
            }
        }

        // Transport / Planiranje, prvo dugme: JOBS (posao koji zamenjuje najavu u planiranju).
        private void DodajJobs()
        {
            var dugme = new ToolStripButton("JOBS") { DisplayStyle = ToolStripItemDisplayStyle.Text, Name = "tsbOPJobs" };
            dugme.Click += (s, e) =>
            {
                var forma = new Saobracaj.Planiranje.Forme.frmOPJobs();
                if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
            };
            toolStripExOPPlaniranje.Items.Insert(0, dugme);

            // tmpJOBS: predlog operativnog plana za 24 h iz poslova agenta (docs/TMPJOBS_PLAN.md).
            var plan = new ToolStripButton("tmpJOBS") { DisplayStyle = ToolStripItemDisplayStyle.Text, Name = "tsbTmpJobsPlan" };
            plan.Click += (s, e) =>
            {
                var forma = new Saobracaj.Planiranje.Forme.frmTmpJobsPlan();
                if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
            };
            toolStripExOPPlaniranje.Items.Insert(1, plan);

            // Priprema / Najave: isti ekran JOBS i ovde, iznad Najava (korisnik 31.12.2026).
            var priprema = new ToolStripButton("JOBS") { DisplayStyle = ToolStripItemDisplayStyle.Text, Name = "tsbOPJobsPriprema" };
            priprema.Click += (s, e) =>
            {
                var forma = new Saobracaj.Planiranje.Forme.frmOPJobs();
                if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
            };
            toolStripEx6.Items.Insert(toolStripEx6.Items.IndexOf(toolStripButton15), priprema);

            // Priprema / Najave, ispod JOBS: arhiva poslova (predati i otkazani), po uzoru na „Najave arhiva“.
            var arhiva = new ToolStripButton("JOBS arhiva") { DisplayStyle = ToolStripItemDisplayStyle.Text, Name = "tsbOPJobsArhiva" };
            arhiva.Click += (s, e) =>
            {
                var forma = Saobracaj.Planiranje.Forme.frmOPJobs.Arhiva();
                if (forma.Pravo) OtvoriUnutar(forma, "JOBS arhiva"); else forma.Dispose();
            };
            toolStripEx6.Items.Insert(toolStripEx6.Items.IndexOf(toolStripButton15), arhiva);
        }

        // Transport, nova grupa „Ponude“ odmah posle Planiranja (meni ređa grupe po Left): ponude kupcima i cenovnik.
        private void DodajPonude()
        {
            // „Leadovi“ (do 30.11.2026 „Ponude“): Lead iz mejla kupca, iz koga se u Largu prave Tražnja i Ponuda.
            var ponude = new ToolStripButton("Leadovi") { DisplayStyle = ToolStripItemDisplayStyle.Text, Name = "tsbOPPonude" };
            ponude.Click += (s, e) =>
            {
                if (!LozinkaPonuda("Leadovi")) return;
                var forma = new Saobracaj.Planiranje.Forme.frmOPPonude();
                if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
            };
            var cenovnik = new ToolStripButton("Cenovnik") { DisplayStyle = ToolStripItemDisplayStyle.Text, Name = "tsbOPCenovnik" };
            cenovnik.Click += (s, e) =>
            {
                if (!LozinkaPonuda("Cenovnik")) return;
                var forma = new Saobracaj.Planiranje.Forme.frmOPCenovnik();
                if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
            };
            // Stavke Largo ponude u zadnju porudžbinu platioca; bez lozinke (odluka korisnika 07.12.2026).
            var uNarudzbinu = new ToolStripButton("Ponude u porudžbinu") { DisplayStyle = ToolStripItemDisplayStyle.Text, Name = "tsbOPPonudaUNarudzbinu" };
            uNarudzbinu.Click += (s, e) =>
            {
                var forma = new Saobracaj.Planiranje.Forme.frmOPPonudaUNarudzbinu();
                if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
            };
            // Ponude i porudžbine Larga: unos i izmena (docs/LARGO_DOKUMENTI.md); bez lozinke, kao Ponude u porudžbinu.
            var dokumenti = new ToolStripButton("Ponude i porudžbine") { DisplayStyle = ToolStripItemDisplayStyle.Text, Name = "tsbOPLargoDokumenti" };
            dokumenti.Click += (s, e) =>
            {
                var forma = new Saobracaj.Planiranje.Forme.frmOPLargoDokumenti();
                if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
            };
            // Važeća porudžbina po platiocu (OP_059): u nju Ponude u porudžbinu prenosi stavke.
            var vazece = new ToolStripButton("Važeće porudžbine") { DisplayStyle = ToolStripItemDisplayStyle.Text, Name = "tsbOPVazecePorudzbine" };
            vazece.Click += (s, e) =>
            {
                var forma = new Saobracaj.Planiranje.Forme.frmOPVazecePorudzbine();
                if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
            };
            // Largo faktura iz stavke porudžbenice ili iz Joba (docs/FAKTURA_IZ_PORUDZBINE.md, OP_074); bez lozinke, kao ostali Largo dokumenti.
            var fakture = new ToolStripButton("Fakture") { DisplayStyle = ToolStripItemDisplayStyle.Text, Name = "tsbOPFakture" };
            fakture.Click += (s, e) =>
            {
                var forma = new Saobracaj.Planiranje.Forme.frmOPFakture();
                if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
            };
            var grupa = new ToolStrip { Text = "Ponude", Name = "toolStripOPPonude", Dock = DockStyle.None, GripStyle = ToolStripGripStyle.Hidden };
            grupa.Items.Add(ponude);
            grupa.Items.Add(cenovnik);
            grupa.Items.Add(uNarudzbinu);
            grupa.Items.Add(dokumenti);
            grupa.Items.Add(vazece);
            grupa.Items.Add(fakture);
            toolStripTabItem3.Panel.Controls.Add(grupa);
            grupa.Left = toolStripExOPPlaniranje.Left + 1;
        }

        // Ponude i Cenovnik traže lozinku pri svakom otvaranju (zahtev korisnika 26.11.2026); lozinka je zakucana u kodu.
        private const string LozinkaPonudaVrednost = "Pele16161!!!";

        private bool LozinkaPonuda(string naslov)
        {
            using (var dijalog = new Form
            {
                Text = Jezik.T(naslov + " · lozinka"),
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowInTaskbar = false,
                ClientSize = new Size(Theme.Dp(320), Theme.Dp(118)),
                BackColor = Theme.Pozadina
            })
            {
                var oznaka = new Label { Text = Jezik.T("Unesite lozinku:"), AutoSize = true, Location = new Point(Theme.Dp(14), Theme.Dp(14)) };
                var unos = new Saobracaj.Tema.Controls.PoljeLozinke { Location = new Point(Theme.Dp(14), Theme.Dp(36)), Width = Theme.Dp(292) };
                var uRedu = new Button { Text = Jezik.T("U redu"), DialogResult = DialogResult.OK, Location = new Point(Theme.Dp(144), Theme.Dp(76)), Size = new Size(Theme.Dp(78), Theme.Dp(28)) };
                var odustani = new Button { Text = Jezik.T("Odustani"), DialogResult = DialogResult.Cancel, Location = new Point(Theme.Dp(228), Theme.Dp(76)), Size = new Size(Theme.Dp(78), Theme.Dp(28)) };
                dijalog.Controls.AddRange(new Control[] { oznaka, unos, uRedu, odustani });
                dijalog.AcceptButton = uRedu;
                dijalog.CancelButton = odustani;
                if (dijalog.ShowDialog(this) != DialogResult.OK) return false;
                if (unos.Text == LozinkaPonudaVrednost) return true;
                MessageBox.Show(this, Jezik.T("Pogrešna lozinka."), Jezik.T(naslov), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        // Transport / Planiranje, posle „Najave bez plana“: najave (jobs), rute i taskovi.
        private void DodajTaskove()
        {
            var dugme = new ToolStripButton("Taskovi") { DisplayStyle = ToolStripItemDisplayStyle.Text, Name = "tsbOPTaskovi" };
            dugme.Click += (s, e) =>
            {
                var forma = new Saobracaj.Planiranje.Forme.frmOPTaskovi();
                if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
            };
            toolStripExOPPlaniranje.Items.Insert(toolStripExOPPlaniranje.Items.IndexOf(tsbOPNajaveBezPlana) + 1, dugme);
        }

        // Raspored Transporta po skici od 02.12.2026: stavke izbačene iz trake ne vide se ni na karticama ni u pretrazi,
        // a dugmad ostaju u formi jer ih MainP.cs i dalje koristi.
        private void UrediTransport()
        {
            foreach (ToolStripButton dugme in new[] { toolStripButton26, toolStripButton88, toolStripButton94 })
                toolStripEx10.Items.Remove(dugme);
            foreach (ToolStripButton dugme in new[] { toolStripButton32, toolStripButton33, toolStripButton34 })
                toolStripEx11.Items.Remove(dugme);
            toolStripButton28.Text = "Novi RN";
            toolStripButton137.Text = "Pepeo-Garnitura pracenje";
            // Mreža i stanice prelazi iz Šifarnika planiranja u Tablu, odmah posle Garnitura praćenja.
            toolStripEx10.Items.Insert(toolStripEx10.Items.IndexOf(toolStripButton137) + 1, tsbOPStanice);
            // Putni list prelazi iz Radnih naloga u Kontrolu dokumentacije, posle Prijemno/Predajna dok.
            toolStripEx26.Items.Insert(toolStripEx26.Items.IndexOf(toolStripButton132) + 1, toolStripButton131);
            // Operativa (skica 04.12.2026): Notifikacije iz Administracije i Zahtevi za ad hoc trasu iz Planiranja.
            var operativa = new ToolStrip { Text = "Operativa", Name = "toolStripOPOperativa", Dock = DockStyle.None, GripStyle = ToolStripGripStyle.Hidden };
            operativa.Items.Add(toolStripButton120);
            operativa.Items.Add(tsbOPAdHoc);
            toolStripTabItem3.Panel.Controls.Add(operativa);
        }

        // Administracija po skici od 04.12.2026: bez Automobila, Notifikacija (prešle u Transport / Operativa) i Dozvola mašinovođe.
        private void UrediAdministraciju()
        {
            toolStripEx32.Items.Remove(toolStripButton36);
            toolStripTabItem7.Panel.Controls.Remove(toolStripEx33);
        }

        // Ponude i Kontrola dokumentacije su posebni moduli bočnog menija, odmah posle Transporta;
        // u Transportu prve idu Planiranje i Šifarnici planiranja, ostale grupe zadržavaju redosled.
        private void IzdvojiProdajuIKontrolu()
        {
            int transport = moduliMenija.FindIndex(m => m.Naziv == toolStripTabItem3.Text);
            List<GrupaMenija> grupe = moduliMenija[transport].Grupe;
            GrupaMenija ponude = grupe.Find(g => g.Naziv == "Ponude");
            GrupaMenija kontrola = grupe.Find(g => g.Naziv == toolStripEx26.Text);
            grupe.Remove(ponude);
            grupe.Remove(kontrola);
            var prve = new[] { toolStripExOPPlaniranje.Text, toolStripExOPSifarnici.Text, "Operativa" };
            moduliMenija[transport].Grupe = grupe.Where(g => prve.Contains(g.Naziv)).OrderBy(g => Array.IndexOf(prve, g.Naziv))
                .Concat(grupe.Where(g => !prve.Contains(g.Naziv))).ToList();
            // Operativa stoji ispod Planiranja, kao na skici.
            GrupaMenija operativa = moduliMenija[transport].Grupe.Find(g => g.Naziv == "Operativa");
            if (operativa != null) operativa.Kolona = 0;

            var prodaja = new ModulMenija { Naziv = "Prodaja", Ikona = Ikona.Dokument };
            if (ponude != null) prodaja.Grupe.Add(ponude);
            var kontrolaModul = new ModulMenija { Naziv = "Kontrola", Ikona = Ikona.Cekiraj };
            if (kontrola != null) kontrolaModul.Grupe.Add(kontrola);
            moduliMenija.InsertRange(transport + 1, new[] { prodaja, kontrolaModul });
        }

        private void UcitajStavkeIzRibona()
        {
            var izvori = new[]
            {
                new { Tab = toolStripTabItem1, Ikona = Ikona.Knjiga },
                new { Tab = toolStripTabItem2, Ikona = Ikona.Klipbord },
                new { Tab = toolStripTabItem3, Ikona = Ikona.Voz },
                new { Tab = toolStripTabItem4, Ikona = Ikona.Sat },
                new { Tab = toolStripTabItem5, Ikona = Ikona.Alat },
                new { Tab = toolStripTabItem6, Ikona = Ikona.Aktovka },
                new { Tab = toolStripTabItem7, Ikona = Ikona.Stit },
                new { Tab = toolStripTabItem8, Ikona = Ikona.Kalkulator }
            };
            foreach (var izvor in izvori)
            {
                var modul = new ModulMenija { Naziv = izvor.Tab.Text, Ikona = izvor.Ikona };
                // Panel čuva grupe obrnutim redom u odnosu na prikaz u ribbon-u (dokovane su levo).
                foreach (var traka in izvor.Tab.Panel.Controls.OfType<ToolStrip>().OrderBy(t => t.Left))
                {
                    var stavke = traka.Items.OfType<ToolStripButton>().Where(b => b.Available).ToList();
                    if (stavke.Count > 0)
                        modul.Grupe.Add(new GrupaMenija { Naziv = string.IsNullOrWhiteSpace(traka.Text) ? "Ostalo" : traka.Text, Stavke = stavke });
                }
                moduliMenija.Add(modul);
            }
        }

        private void PrikaziModul(int indeks)
        {
            IdiNa(new Stranica { Modul = indeks });
        }

        // Meni modula (ili Dashboard); ugrađene forme ostaju otvorene ispod, u jezičcima gornje trake.
        private void PrikaziMeni(int indeks, bool zadrziPretragu)
        {
            aktivniModul = indeks;
            prikazanaForma = null;
            bocniMeni.Izaberi(indeks);
            hero.Sazet = false;
            hero.Visible = !NaDashboardu;
            Text = Jezik.T("Glavni meni");
            grupeMenija.Visible = !NaDashboardu;
            dashboard.Visible = NaDashboardu;
            domacinForme.Visible = false;
            hero.PostaviModul(Jezik.T(moduliMenija[indeks].Naziv));
            PrikaziKarticeZaModul();
            if (hero.Pretraga.TextLength > 0 && !zadrziPretragu)
                hero.Pretraga.Clear();
            else
                PrikaziSadrzaj();
        }

        private void PrikaziSadrzaj()
        {
            string upit = hero.Pretraga.Text.Trim();
            grupeMenija.SuspendLayout();
            grupeMenija.Ocisti();
            if (upit.Length == 0)
            {
                foreach (GrupaMenija g in moduliMenija[aktivniModul].Grupe)
                    grupeMenija.Dodaj(NapraviKarticu(aktivniModul, g.Naziv, g.Stavke), g.Kolona);
            }
            else
            {
                string trazi = BezKvacica(upit);
                for (int i = 0; i < moduliMenija.Count; i++)
                    foreach (GrupaMenija g in moduliMenija[i].Grupe)
                    {
                        var pogodak = g.Stavke.Where(b => BezKvacica(b.Text).Contains(trazi) || BezKvacica(Jezik.T(b.Text)).Contains(trazi)).ToList();
                        if (pogodak.Count > 0)
                            grupeMenija.Dodaj(NapraviKarticu(i, moduliMenija[i].Naziv + " / " + g.Naziv, pogodak));
                    }
            }
            grupeMenija.ResumeLayout(true);
            grupeMenija.Rasporedi();
        }

        private KarticaGrupe NapraviKarticu(int modul, string naziv, IEnumerable<ToolStripButton> stavke)
        {
            var kartica = new KarticaGrupe(Jezik.T(naziv));
            foreach (ToolStripButton dugme in stavke)
                kartica.Dodaj(Jezik.T(dugme.Text), () => PokreniStavku(modul, dugme));
            return kartica;
        }

        // Pretraga ne pravi razliku između "š" i "s", jer se forme često traže bez kvačica.
        private static string BezKvacica(string tekst)
        {
            return tekst.ToLowerInvariant().Replace('š', 's').Replace('đ', 'd').Replace('č', 'c').Replace('ć', 'c').Replace('ž', 'z');
        }

        private void PretragaTaster(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Escape) return;
            hero.Pretraga.Clear();
            e.Handled = true;
            e.SuppressKeyPress = true;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (NavigacioniTaster(keyData)) return true;
            if (keyData == (Keys.Control | Keys.K))
            {
                // Pretraga je u bordo zaglavlju modula; sa Dashboard-a se prelazi na Transport.
                if (NaDashboardu) PrikaziModul(transportModul);
                hero.Pretraga.Focus();
                hero.Pretraga.SelectAll();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
