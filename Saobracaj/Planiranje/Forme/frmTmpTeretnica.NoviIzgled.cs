using System;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Planiranje.Forme
{
    public partial class frmTmpTeretnica
    {
        // Ista polja, istim redom i sa istim nazivima kao prava forma Teretnica (Dokumenta\frmTeretnica.Designer.cs):
        // panel1 = zaglavlje teretnice, panel2 = polja izabrane stavke (grupe „U stanici“, „Težina [ t ]“, „Težina kočna [ t ]“, „Stanica“),
        // tab „Stavke teretnice“ = tabela stavki. Dugmad za izmenu, štampu i proveru terena se ne prikazuju. Sva polja su zaključana.
        private static void Zakljucaj(UredjivacReda u, params string[] kolone)
        {
            foreach (string k in kolone)
            {
                Control c = u.Polje(k);
                var t = c as TextBox;
                if (t != null) { t.ReadOnly = true; t.BackColor = System.Drawing.SystemColors.Window; continue; }
                var ch = c as CheckBox;
                if (ch != null) { ch.AutoCheck = false; continue; }
                c.Enabled = false;
            }
        }

        private static Control Odeljak(string naslov, Control sadrzaj)
        {
            var p = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Theme.Dp(6), Theme.Dp(2), Theme.Dp(6), Theme.Dp(4)) };
            sadrzaj.Dock = DockStyle.Fill;
            p.Controls.Add(sadrzaj);
            p.Controls.Add(new Label { Text = naslov, Dock = DockStyle.Top, Height = Theme.Dp(22), Font = Theme.Tekstualni(10f, true), ForeColor = Theme.Tekst });
            return p;
        }

        private void PrimeniNoviIzgled()
        {
            var izgled = new IzgledForme(this, "Priprema / Porudžbine", jobId.HasValue ? "Teretnica – agent CimProvera (test, samo prikaz) · posao " + jobId.Value : "Teretnica – agent CimProvera (test, samo prikaz)", null,
                () => IzabranaTeretnica.HasValue ? "#" + IzabranaTeretnica.Value : "");
            izgled.Mreza.MaxKolona = 3;

            // izbor teretnice (tmp forma nema navigaciju zapisa kao prava forma, pa se teretnica bira iz liste)
            var izbor = new KarticaPolja(jobId.HasValue ? "Teretnice posla" : filter != FilterCimTeretnica.Sve ? "Teretnice: " + KarticePripreme.Natpis(filter) : "Teretnice poslednjih 30 dana");
            izbor.Polje(new Label { Text = "Teretnica" }, cboTeretnica, siroko: true);
            // v3.2.3 (C3): dokument iz kog je teretnica nastala (ili izabran na kartici „Dokumenti“) – iz foldera posla
            btnIzmeniStavku.Click += (s, e) => PocniIzmenuStavke();
            btnPotvrdiStavku.Click += (s, e) => PotvrdiIzmenuStavke();
            btnOdustaniStavku.Click += (s, e) => OdustaniOdStavke();
            dugmadBezIzmene = new Control[] { EkranOP.Dugme("Osveži", (s, e) => { var _ = Osvezi(); }), EkranOP.Dugme("Otvori dokument", (s, e) => OtvoriDokument()),
                // v3.3.13 (APP1–APP3): ručne izmene teretnice agenta
                EkranOP.Dugme("Obriši stavku", (s, e) => ObrisiStavku()), EkranOP.Dugme("Dodaj stavku", (s, e) => DodajStavku()),
                EkranOP.Dugme("Dodeli posao", (s, e) => DodeliPoslu()),
                // v3.3.14 (E): obrasci K-200 i KOL-65 iz teretnice agenta (prikaz u ReportViewer-u)
                EkranOP.Dugme("Kreiraj K-200", (s, e) => KreirajObrazac(false)), EkranOP.Dugme("Kreiraj KOL-65", (s, e) => KreirajObrazac(true)),
                // zahtev 005: teretnica sa brojem JOBS-a (dbo.Teretnica)
                btnPrebaci,
                // zahtev 008: prava teretnica i JOBS posla
                btnOtvoriTeretnicu, btnOtvoriJobs };
            btnPrebaci.Click += (s, e) => PrebaciUTeretnicu();
            btnOtvoriTeretnicu.Click += (s, e) => { if (prebacenaTeretnica.HasValue) frmTmpJobs.OtvoriTeretnicuNajave(prebacenaTeretnica.Value); };
            btnOtvoriJobs.Click += (s, e) => OtvoriJobs();
            // v3.8.2 (APP2): „Izmeni stavku“ / „Potvrdi izmene“ / „Odustani“ – izmena polja izabrane stavke na samoj formi
            var svaDugmad = new System.Collections.Generic.List<Control>(dugmadBezIzmene);
            svaDugmad.InsertRange(4, new Control[] { btnIzmeniStavku, btnPotvrdiStavku, btnOdustaniStavku });
            izbor.Dugmad(svaDugmad.ToArray());
            tabDokumenti.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) OtvoriDokument(); };
            cboTeretnica.SelectedIndexChanged += (s, e) =>
            {
                if (puni) return;
                izgled.OsveziZaglavlje();
                var _ = Prikazi();
            };

            // panel1 prave forme: Šifra, Voz broj, Stanica od, Stanica do, Stanica popisa, Vreme od, Vreme do, Broj lista, RN (i RB), Prijemna, Predajna, Prevozna, Komercijalna
            zaglavlje.Prikaz("ID", "Šifra:")
                .Prikaz("BrojTeretnice", "Voz broj")
                .Prikaz("_StanicaOd", "Stanica od:")
                .Prikaz("_StanicaDo", "Stanica do:")
                .Prikaz("_StanicaPopisa", "Stanica popisa:")
                .Datum("VremeOd", "Vreme od", true, true)
                .Datum("VremeDo", "Vreme do", true, true)
                .Prikaz("BrojLista", "Broj lista")
                .Prikaz("RN", "RN")
                .Prikaz("rb", "RB")
                .Cekiranja("Prijemna", "Prijemna", "Predajna", "Predajna", "Prevozna", "Prevozna", "Carinska", "Komercijalna");
            Zakljucaj(zaglavlje, "ID", "BrojTeretnice", "_StanicaOd", "_StanicaDo", "_StanicaPopisa", "VremeOd", "VremeDo", "BrojLista", "RN", "rb", "Prijemna", "Predajna", "Prevozna", "Carinska");

            // panel2 prave forme (polja izabrane stavke), istim redom; kolone su iz tabele stavki
            stavkaKola.Prikaz("Uvrštena", "Uvrštena:")
                .Prikaz("Otkačena", "Otkačena:")
                .Prikaz("Broj Kola", "Broj kola")
                .Prikaz("Serija", "Serija")
                .Prikaz("Br. osovina", "Br. oso.")
                .Prikaz("Dužina", "Duž preko odb. [m2]");
            stavkaTezina.Prikaz("Tara", "Tara:")
                .Prikaz("Neto", "Neto:")
                .Prikaz("Bruto", "Bruto:")
                .Prikaz("G", "G:")
                .Prikaz("P", "P:")
                .Prikaz("R", "R:")
                .Prikaz("RR", "RR:");
            stavkaStanica.Prikaz("VRNP", "Vrsta robe namena prevoza")
                .IzborSaPretragom("OtpravnaID", "Otpravna:")
                .IzborSaPretragom("UputnaID", "Uputna:")
                .Prikaz("Reon", "Rejon")
                .Prikaz("Primedba", "Primedba")
                .Prikaz("Ruč. koč", "Ruč koč:")
                .Prikaz("RB", "RB:")
                .IzborSaPretragom("IzvoznaID", "Izvozna:")
                .IzborSaPretragom("UvoznaID", "Uvozna:")
                .Prikaz("RID", "RID broj")
                .Prikaz("Dokument", "Dokument")
                .Prikaz("Neispravnost", "Neispravnost:");
            Zakljucaj(stavkaKola, "Uvrštena", "Otkačena", "Broj Kola", "Serija", "Br. osovina", "Dužina");
            Zakljucaj(stavkaTezina, "Tara", "Neto", "Bruto", "G", "P", "R", "RR");
            Zakljucaj(stavkaStanica, "VRNP", "OtpravnaID", "UputnaID", "Reon", "Primedba", "Ruč. koč", "RB", "IzvoznaID", "UvoznaID", "RID", "Dokument", "Neispravnost");

            izgled.Mreza.Dodaj(izbor);
            izgled.Mreza.Dodaj(zaglavlje.Kartica);
            izgled.Mreza.Dodaj(stavkaKola.Kartica);
            izgled.Mreza.Dodaj(stavkaTezina.Kartica);
            izgled.Mreza.Dodaj(stavkaStanica.Kartica);

            // tab „Stavke teretnice“: iste kolone i nazivi kao na pravoj formi, zbir ispod
            tabela.SelectionChanged += (s, e) => IzabranaStavka();
            tabela.DataBindingComplete += (s, e) =>
            {
                foreach (DataGridViewColumn k in tabela.Columns)
                    if (k.ValueType == typeof(decimal)) k.DefaultCellStyle.Format = "N3";   // tara i neto u t (19,990), dužina u m
                if (tabela.Columns.Contains("Br. osovina")) tabela.Columns["Br. osovina"].DefaultCellStyle.Format = "0";
            };
            tabela.Dock = DockStyle.Fill;
            lblZbir.Dock = DockStyle.Bottom;
            lblZbir.Height = Theme.Dp(26);
            lblZbir.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            lblZbir.Font = Theme.Tekstualni(9.5f, true);
            lblZbir.ForeColor = Theme.Tekst;
            lblZbir.BackColor = System.Drawing.Color.White;
            var strStavke = new TabPage("Stavke teretnice");
            strStavke.Controls.Add(tabela);
            strStavke.Controls.Add(lblZbir);

            // tab „Agent“: podaci agenta odvojeni od dela koji je identičan pravoj formi
            foreach (DataGridView g in new[] { tabAgent, tabAgentStavke, tabDokumenti, tabPoreklo, tabIstorija })
            {
                g.Dock = DockStyle.Fill;
                var gg = g;
                gg.DataBindingComplete += (s, e) =>
                {
                    gg.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;
                    foreach (DataGridViewColumn k in gg.Columns)
                        if (k.ValueType == typeof(DateTime)) k.DefaultCellStyle.Format = "dd.MM.yyyy HH:mm";
                };
            }
            tabAgent.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            tabAgent.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
            tabPoreklo.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            tabIstorija.DefaultCellStyle.WrapMode = DataGridViewTriState.True;

            var agent = new TabControl { Dock = DockStyle.Fill };
            var strAgentPodaci = new TabPage("Teretnica");
            var strAgentStavke = new TabPage("Stavke (izvor)");
            var strDokumenti = new TabPage("Dokumenti");
            var strPoreklo = new TabPage("Poreklo polja");
            var strIstorija = new TabPage("Istorija");
            strAgentPodaci.Controls.Add(tabAgent);
            strAgentStavke.Controls.Add(tabAgentStavke);
            strDokumenti.Controls.Add(tabDokumenti);
            strPoreklo.Controls.Add(tabPoreklo);
            strIstorija.Controls.Add(tabIstorija);
            foreach (var t in new[] { strAgentPodaci, strAgentStavke, strDokumenti, strPoreklo, strIstorija }) agent.TabPages.Add(t);
            ThemeApplier.Apply(agent);
            ThemeApplier.TabeviNovogIzgleda(agent);
            var strAgent = new TabPage("Agent");
            strAgent.Controls.Add(Odeljak("Agent – podaci izabrane teretnice (planiranje.tmpTeretnica)", agent));

            var tabovi = new TabControl();
            tabovi.TabPages.Add(strStavke);
            tabovi.TabPages.Add(strAgent);

            Load += async (s, e) =>
            {
                // v3.8.2 (APP2): šifarnik stanica za polja stavke (prikaz i izmena); ista imena se razlikuju po šifri
                await EkranOP.Ucitaj(this, TmpCimRepo.StaniceStavke, st => { foreach (string k in new[] { "OtpravnaID", "UputnaID", "IzvoznaID", "UvoznaID" }) stavkaStanica.IzvorIzbora(k, st, "Naziv", "ID", true); });
                if (!IsDisposed) await Osvezi();
            };
            izgled.Zavrsi(tabovi, 1400, 900);
        }
    }
}
