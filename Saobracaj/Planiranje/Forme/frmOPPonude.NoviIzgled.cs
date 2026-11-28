using System;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    public partial class frmOPPonude
    {
        private void PrimeniNoviIzgled()
        {
            var izgled = new IzgledForme(this, "Transport / Ponude", "Ponude kupcima", null);

            // ---------- Predponuda: mapa levo, polja i predlog cene desno ----------
            dugmeSacuvaj = EkranOP.Dugme("Napravi predponudu", (s, e) => Sacuvaj());
            polja.Prikaz("Broj", "Ponuda")
                .Prikaz("Status", "Status")
                .Izbor("PlatilacID", "Platilac", siroko: true)
                .Izbor("NHM", "NHM")
                .Tekst("Mase", "Bruto (t), više masa razdvojiti zarezom")
                .Izbor("Stanica1ID", "Stanica 1")
                .Izbor("Stanica2ID", "Stanica 2 (samo za dva pravca)")
                .Izbor("Stanica3ID", "Stanica 3")
                .IzborVrednosti("Smer1", "Pravac 1", "Puno", "Prazno")
                .IzborVrednosti("Smer2", "Pravac 2", "", "Puno", "Prazno")
                .Datum("Datum", "Datum ponude")
                .Cekiranja("JeRID", "RID roba (cenovnik RID)", "Razdvoji", "Razdvoji puno i prazno (2/3 + 1/3)")
                .Tekst("Napomena", "Napomena", siroko: true)
                .Podrazumevano("Smer1", "Puno")
                .Podrazumevano("Smer2", "")
                .Dugmad(
                    dugmeSacuvaj,
                    EkranOP.Dugme("Nova", (s, e) => Nova()),
                    EkranOP.Dugme("Dodaj uslugu", (s, e) => DodajUslugu()),
                    EkranOP.Dugme("Ručna cena…", (s, e) => RucnaCena()),
                    EkranOP.Dugme("Izaberi artikal…", (s, e) => IzaberiArtikal()),
                    EkranOP.Dugme("Osveži artikle", (s, e) => OsveziArtikle()),
                    EkranOP.Dugme("Obavesti komercijalistu", (s, e) => ObavestiKomercijalistu()),
                    EkranOP.Dugme("Napravi Job iz stavke", (s, e) => NapraviJob()),
                    EkranOP.Dugme("Predpregled / štampa", (s, e) => Predpregled()),
                    EkranOP.Dugme("Prenesi u Largo", (s, e) => PrenesiULargo()),
                    EkranOP.Dugme("Obriši stavku", (s, e) => ObrisiStavku()),
                    EkranOP.Dugme("Očisti stanice", (s, e) => OcistiStanice()));
            polja.Isprazni();
            foreach (string k in new[] { "PlatilacID", "Stanica1ID", "Stanica2ID", "Stanica3ID" }) Pretraga((ComboBox)polja.Polje(k), false);
            Pretraga((ComboBox)polja.Polje("NHM"));
            foreach (string k in PoljaStanica.Concat(new[] { "Smer1", "Smer2" }))
                ((ComboBox)polja.Polje(k)).SelectedIndexChanged += (s, e) => Promena();
            ((ComboBox)polja.Polje("NHM")).SelectedIndexChanged += (s, e) => IzabranNHM();
            ((ComboBox)polja.Polje("NHM")).TextChanged += (s, e) => Promena();
            ((ComboBox)polja.Polje("PlatilacID")).SelectedIndexChanged += (s, e) => { if (!punjenje && sif != null) { izmenjeno = true; PrikaziPredlog(); } };
            polja.Polje("Mase").TextChanged += (s, e) => Promena();
            polja.Polje("Napomena").TextChanged += (s, e) => { if (!punjenje && sif != null) izmenjeno = true; };
            ((CheckBox)polja.Polje("JeRID")).CheckedChanged += (s, e) => Promena();
            ((CheckBox)polja.Polje("Razdvoji")).CheckedChanged += (s, e) => Promena();
            ((DateTimePicker)polja.Polje("Datum")).ValueChanged += (s, e) => Promena();
            odlozeno.Tick += (s, e) => Preracunaj();
            mapa.StanicaIzabrana += KlikNaMapi;
            mapa.RutaIzabrana += RutaNaMapi;
            tabPredlog.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) RucnaCena(); };
            tabPredlog.CellFormatting += (s, e) =>
            {
                var red = e.RowIndex >= 0 ? tabPredlog.Rows[e.RowIndex].DataBoundItem as System.Data.DataRowView : null;
                if (red != null && red["Cena EUR"] == DBNull.Value) e.CellStyle.ForeColor = System.Drawing.Color.Firebrick;
            };
            tabPredlog.CellToolTipTextNeeded += (s, e) =>
            {
                var red = e.RowIndex >= 0 ? tabPredlog.Rows[e.RowIndex].DataBoundItem as System.Data.DataRowView : null;
                if (red == null) return;
                // Kolona Km: oba km i izvor; ostale kolone: objašnjenje cene.
                bool kolonaKm = e.ColumnIndex >= 0 && tabPredlog.Columns[e.ColumnIndex].DataPropertyName == "Km";
                e.ToolTipText = Convert.ToString(red[kolonaKm && red["KmOpis"] != DBNull.Value ? "KmOpis" : "Objašnjenje"]);
            };
            rbKomercijalni.CheckedChanged += (s, e) => PromenaOsnove(rbKomercijalni);
            rbMrezni.CheckedChanged += (s, e) => PromenaOsnove(rbMrezni);
            var trakaKm = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), 0) };
            trakaKm.Controls.Add(new Label { Text = "Km za cenu:", AutoSize = true, Margin = new Padding(0, Theme.Dp(5), Theme.Dp(8), 0) });
            trakaKm.Controls.Add(rbKomercijalni);
            trakaKm.Controls.Add(rbMrezni);
            trakaKm.Controls.Add(new Label { Text = "Predlog cene (važi za sve stavke; Km u oblačiću kolone)", AutoSize = true, Margin = new Padding(Theme.Dp(16), Theme.Dp(5), 0, 0) });
            oblacic.SetToolTip(rbKomercijalni, "Tarifna rastojanja DIUM (stanica – granična tačka). Za dve stanice u unutrašnjosti komercijalnog km nema.");
            oblacic.SetToolTip(rbMrezni, "Km po mreži pruga (registar), kao u ostalom planiranju.");

            lblKm.Height = Theme.Dp(46);
            var levo = new Panel { Dock = DockStyle.Fill };
            levo.Controls.Add(mapa);
            levo.Controls.Add(lblKm);
            var desno = new Panel { Dock = DockStyle.Fill };
            tabPredlog.Dock = DockStyle.Fill;
            desno.Controls.Add(tabPredlog);
            desno.Controls.Add(trakaKm);
            polja.Kartica.Dock = DockStyle.Top;
            desno.Controls.Add(polja.Kartica);
            EventHandler rasporedi = (s, e) => { if (desno.ClientSize.Width > 0) polja.Kartica.Height = polja.Kartica.Rasporedi(desno.ClientSize.Width); };
            desno.Resize += rasporedi;
            desno.HandleCreated += rasporedi;
            var podela = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
            podela.Panel1.Controls.Add(levo);
            podela.Panel2.Controls.Add(desno);
            bool podeljeno = false;
            podela.SizeChanged += (s, e) =>
            {
                if (podeljeno || podela.Width < Theme.Dp(600)) return;
                podeljeno = true;
                podela.SplitterDistance = podela.Width * 45 / 100;
            };
            strPredponuda = new TabPage("Predponuda");
            strPredponuda.Controls.Add(podela);

            // ---------- Slične ponude: filteri iznad tabele, dugmad ispod ----------
            // Partneri: lista sa čekiranjem („Svi partneri“ ili jedan ili više), sa pretragom po nazivu.
            clbPartneri.ColumnWidth = Theme.Dp(320);
            clbPartneri.ItemCheck += (s, e) => CekiranPartner(e);
            txtPartneri.TextChanged += (s, e) => PopuniPartnere();
            poljaSlicne.Kartica.Polje(new Label { Text = "Pretraga partnera" }, txtPartneri, siroko: true);
            poljaSlicne.Kartica.Polje(new Label { Text = "Partneri (Svi partneri ili čekirani)" }, clbPartneri, siroko: true, visina: Theme.Dp(112));
            poljaSlicne.BrojPrazno("KmOd", "Daljina od (km)")
                .BrojPrazno("KmDo", "Daljina do (km)")
                .Tekst("NHM", "NHM")
                .Tekst("Relacija", "Relacija (ruta)", siroko: true)
                .Cekiranja("PoDaljini", "Traži po daljini", "BezKm", "Uključi ponude bez km (Largo i druga osnova km)", "PoNHM", "Traži po NHM", "PoRelaciji", "Traži po relaciji")
                .Podrazumevano("BezKm", true)
                .Dugmad(
                    EkranOP.Dugme("Traži", (s, e) => { var _ = TraziSlicne(); }),
                    EkranOP.Dugme("Prenesi iz predponude", (s, e) => PrenesiIzPredponude()));
            poljaSlicne.Isprazni();
            // Upisana vrednost uključuje svoj uslov, a prazno polje ga isključuje; čekiranje se može i ručno skinuti.
            foreach (var uslov in new[] { new { Cek = "PoDaljini", Polja = new[] { "KmOd", "KmDo" } }, new { Cek = "PoNHM", Polja = new[] { "NHM" } }, new { Cek = "PoRelaciji", Polja = new[] { "Relacija" } } })
            {
                var u = uslov;
                foreach (string k in u.Polja)
                    poljaSlicne.Polje(k).TextChanged += (s, e) => ((CheckBox)poljaSlicne.Polje(u.Cek)).Checked = u.Polja.Any(x => poljaSlicne.Tekst(x).Length > 0);
            }
            var trakaSlicne = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = true, Padding = new Padding(4) };
            trakaSlicne.Controls.Add(EkranOP.Dugme("Otvori", (s, e) => OtvoriSlicnu()));
            trakaSlicne.Controls.Add(EkranOP.Dugme("Uporedi", (s, e) => Uporedi()));
            trakaSlicne.Controls.Add(EkranOP.Dugme("Primeni cenu", (s, e) => PrimeniCenu()));
            trakaSlicne.Controls.Add(lblSlicne);
            foreach (Button b in trakaSlicne.Controls.OfType<Button>()) b.AutoSize = true;
            var donjiSlicne = new Panel();
            tabSlicne.Dock = DockStyle.Fill;
            donjiSlicne.Controls.Add(tabSlicne);
            donjiSlicne.Controls.Add(trakaSlicne);
            tabSlicne.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) OtvoriSlicnu(); };
            var strSlicne = new TabPage("Slične ponude");
            EkranOP.Strana(strSlicne, poljaSlicne.Kartica, donjiSlicne);

            // ---------- Slične fakture: filteri iznad tabele, dugmad ispod (kao slične ponude) ----------
            poljaFakture.Izbor("PartnerID", "Partner (prazno: svi)", siroko: true)
                .Datum("Od", "Datum fakture od", moguPrazno: true)
                .Datum("Do", "Datum fakture do", moguPrazno: true)
                .BrojPrazno("KmOd", "Daljina od (km)")
                .BrojPrazno("KmDo", "Daljina do (km)")
                .Tekst("NHM", "NHM")
                .Tekst("Relacija", "Relacija (reči iz naziva artikla ili sa fakture)", siroko: true)
                .Cekiranja("IstaRelacija", "Ista relacija kao predponuda (po stanicama)", "BezKm", "Uključi fakture bez km")
                .Podrazumevano("BezKm", true)
                .Dugmad(
                    EkranOP.Dugme("Traži", (s, e) => { var _ = TraziFakture(); }),
                    EkranOP.Dugme("Prenesi iz predponude", (s, e) => PrenesiUFakture()));
            poljaFakture.Isprazni();
            Pretraga((ComboBox)poljaFakture.Polje("PartnerID"), false);
            var trakaFakture = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = true, Padding = new Padding(4) };
            trakaFakture.Controls.Add(EkranOP.Dugme("Otvori", (s, e) => OtvoriFakturu()));
            trakaFakture.Controls.Add(EkranOP.Dugme("Uporedi", (s, e) => UporediFakturu()));
            trakaFakture.Controls.Add(EkranOP.Dugme("Primeni cenu", (s, e) => PrimeniCenuFakture()));
            trakaFakture.Controls.Add(lblFakture);
            foreach (Button b in trakaFakture.Controls.OfType<Button>()) b.AutoSize = true;
            var donjiFakture = new Panel();
            tabFakture.Dock = DockStyle.Fill;
            donjiFakture.Controls.Add(tabFakture);
            donjiFakture.Controls.Add(trakaFakture);
            tabFakture.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) OtvoriFakturu(); };
            var strFakture = new TabPage("Slične fakture");
            EkranOP.Strana(strFakture, poljaFakture.Kartica, donjiFakture);

            // ---------- Sve ponude ----------
            poljaSve.IzborVrednosti("Status", "Status", "", "NACRT", "CEKA_ARTIKAL", "SPREMNA", "UPISANA", "OTKAZANA")
                .Izbor("PlatilacID", "Platilac", siroko: true)
                .Datum("Od", "Datum od", moguPrazno: true)
                .Datum("Do", "Datum do", moguPrazno: true)
                .Dugmad(
                    EkranOP.Dugme("Prikaži", (s, e) => { var _ = PrikaziSve(); }),
                    EkranOP.Dugme("Otvori", (s, e) => OtvoriIzListe()),
                    EkranOP.Dugme("Otkaži ponudu", (s, e) => Otkazi()),
                    EkranOP.Dugme("Događaji", (s, e) => Dogadjaji()));
            poljaSve.Isprazni();
            Pretraga((ComboBox)poljaSve.Polje("PlatilacID"), false);
            tabSve.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) OtvoriIzListe(); };
            var strSve = new TabPage("Sve ponude");
            EkranOP.Strana(strSve, poljaSve.Kartica, tabSve);

            tabovi = new TabControl();
            tabovi.TabPages.Add(strPredponuda);
            tabovi.TabPages.Add(strSlicne);
            tabovi.TabPages.Add(strFakture);
            tabovi.TabPages.Add(strSve);

            FormClosing += (s, e) =>
            {
                if (izmenjeno && ponuda != null && !EkranOP.Potvrdi(this, "Predponuda " + ponuda.Broj + " ima nesačuvane izmene. Zatvoriti bez čuvanja?")) e.Cancel = true;
            };
            FormClosed += (s, e) => oblacic.Dispose();
            Load += (s, e) => { var _ = Ucitaj(); };
            izgled.Zavrsi(tabovi, 1500, 900);
            // Tabovi zauzimaju ceo ekran ispod naslova (mapa traži prostor), kao Mapa lokomotiva.
            tabovi.Parent.Dock = DockStyle.Fill;
            izgled.Mreza.Visible = false;
            foreach (Splitter p in Controls.OfType<Splitter>()) p.Visible = false;
        }
    }
}
