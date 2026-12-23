using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Planiranje.Forme
{
    // 017 (OP_081): plan – dežurstvo, potvrđeni radni dani, „par razdvojen“, prekršaji odmora; kartica „Parovi“ (PAR / NASLEDNIK).
    public partial class frmOPTurnusi
    {
        // ---------- Oznake u planu ----------

        private static void Oznaci017(TurnusPlanRepo.PodaciPrikaza p, RadnikTurnusa r, RedPlanaTurnusa red, List<DanPlana> svi, DateTime od, DateTime doIskljucivo,
                                      bool generisanje, DateTime sada)
        {
            List<PromenaPomaka> lp;
            p.Promene.TryGetValue(r.DeSifra, out lp);
            List<ParTurnusa> parovi = p.Parovi.Where(x => x.Sadrzi(r.DeSifra)).ToList();
            List<PrekrsajOdmora> prek;
            p.PrekrsajiOdmora.TryGetValue(r.DeSifra, out prek);
            var poDanu = svi.ToDictionary(x => x.Datum);
            // 020: „kod kuće“ po kalendaru (radnik i partneri) i kontradikcije veza.
            List<KalendarKodKuce> kl;
            Func<DateTime, bool> kalMoj = TurnusPlanRepo.FunkcijaKalendara(p.Kalendari.TryGetValue(r.DeSifra, out kl) ? kl : null);
            for (DateTime dan = od; dan < doIskljucivo; dan = dan.AddDays(1))
            {
                CelijaPlana c;
                red.Dani.TryGetValue(dan, out c);
                // Vrsta turnusa tog dana: red plana, inače važeća izmena turnusa, inače turnus radnika.
                DanPlana d;
                poDanu.TryGetValue(dan, out d);
                PromenaPomaka v = TurnusPlan.Vazeca(lp, dan);
                int? turnusId = d != null ? d.TurnusID : v != null ? v.TurnusID : r.TurnusID;
                TurnusDef t = null;
                if (turnusId.HasValue) p.Turnusi.TryGetValue(turnusId.Value, out t);
                PotvrdjenDan pot;
                p.Potvrdjeni.TryGetValue(Tuple.Create(r.DeSifra, dan), out pot);
                if (c == null)
                {
                    // Na poziv: ćelija bez reda plana (samo potvrda radnog dana).
                    if (t == null || !t.Vrsta.JeNaPoziv) continue;
                    c = new CelijaPlana { PlanID = 0, Datum = dan, Tip = 'O', Status = TurnusPlan.Planirano, Tekst = "Na poziv", NaPoziv = true, Zakljucana = true };
                    red.Dani[dan] = c;
                }
                var opis = new List<string>();
                if (t != null && t.Vrsta.JeDezurstvo && d != null && d.PraviloDanID == t.Vrsta.DezurstvoPraviloID && d.Status != TurnusPlan.Otkazano)
                {
                    c.Dezurstvo = true;
                    DateTime a = dan, b = dan;
                    while (poDanu.ContainsKey(a.AddDays(-1)) && poDanu[a.AddDays(-1)].PraviloDanID == d.PraviloDanID && poDanu[a.AddDays(-1)].Status != TurnusPlan.Otkazano) a = a.AddDays(-1);
                    while (poDanu.ContainsKey(b.AddDays(1)) && poDanu[b.AddDays(1)].PraviloDanID == d.PraviloDanID && poDanu[b.AddDays(1)].Status != TurnusPlan.Otkazano) b = b.AddDays(1);
                    opis.Add("Dežurstvo 24h: period " + a.ToString("dd.MM.") + "–" + b.ToString("dd.MM.yyyy.") + " (" + ((b - a).Days + 1) + " dana; radni dan = prijava smene ili potvrda)" +
                             (t.Vrsta.SatiRadaU24h.HasValue ? "; odmor: posle ≥ " + TurnusPlan.Broj(t.Vrsta.SatiRadaU24h.Value) + " h rada u 24 h najmanje " + TurnusPlan.Broj(t.Vrsta.MinOdmorPosleH.Value) + " h" : ""));
                }
                if (pot != null)
                {
                    c.PotvrdjenRad = true;
                    opis.Add("Radni dan potvrđen: " + pot.Potvrdio + " " + pot.Kada.ToString("dd.MM.yyyy HH:mm") +
                             (pot.Od.HasValue ? ", od " + pot.Od.Value.ToString("HH:mm") : "") + (pot.Do.HasValue ? " do " + pot.Do.Value.ToString("HH:mm") : "") +
                             (pot.Napomena == null ? "" : ", „" + pot.Napomena + "“"));
                }
                bool kalDanas = kalMoj != null && kalMoj(dan);
                if (kalDanas) opis.Add("Kod kuće po kalendaru (" + kl.First(x => x.Sadrzi(dan)).Opis + " svakog meseca) – unos na formi Osoblje.");
                // Par razdvojen: dan zaključan odobrenim zahtevom ili „kod kuće“ po kalendaru kod jednog iz para (važi samo za njega).
                foreach (ParTurnusa par in parovi.Where(x => x.Vrsta == ParTurnusa.Par && x.VaziNa(dan)))
                {
                    DanPlana dp = p.Dani.FirstOrDefault(x => x.DeSifra == par.Partner(r.DeSifra) && x.Datum == dan);
                    List<KalendarKodKuce> kp;
                    bool kalNjegov = p.Kalendari.TryGetValue(par.Partner(r.DeSifra), out kp) && kp.Any(x => x.Sadrzi(dan));
                    bool moj = d != null && d.Zakljucan, njegov = dp != null && dp.Zakljucan;
                    if (!moj && !njegov && !kalDanas && !kalNjegov) continue;
                    string partner = par.Partner(r.DeSifra) == par.DeSifraA ? par.NazivA : par.NazivB;
                    c.ParRazdvojen = true;
                    opis.Add("PAR RAZDVOJEN (par #" + par.ID + " sa " + partner + "): " +
                             (moj ? "odobren zahtev ovog zaposlenog važi samo za njega" : njegov ? "odobren zahtev partnera važi samo za partnera"
                                  : kalDanas ? "ovaj zaposleni je kod kuće po kalendaru" : "partner je kod kuće po kalendaru") + " – dan se ne preslikava.");
                }
                string kontra;
                if (TurnusVrsteRepo.KontradikcijeVeza(parovi, dan).TryGetValue(r.DeSifra, out kontra))
                    c.Upozorenja.Add("Veze (020): " + kontra + " – generator dan ne usklađuje, odlučuje planer.");
                if (prek != null)
                    foreach (PrekrsajOdmora x in prek.Where(z => z.Prijava.Date == dan)) c.Upozorenja.Add("Odmor (017): " + x.Opis);
                if (opis.Count > 0) c.Opis017 = string.Join("\n", opis.ToArray());
            }
            foreach (ParTurnusa par in parovi.Where(x => x.Aktivan && (!x.Do.HasValue || x.Do.Value >= od)))
            {
                string partner = par.Partner(r.DeSifra) == par.DeSifraA ? par.NazivA : par.NazivB;
                string tekst = (par.Vrsta == ParTurnusa.Par ? (par.DeSifraA == r.DeSifra ? "Par – prati ga: " : "Par – prati: ") : (par.DeSifraA == r.DeSifra ? "Naslednik: " : "Prethodnik: ")) +
                               partner + " (#" + par.ID + ", od " +
                               par.Od.ToString("dd.MM.yyyy.") + (par.Do.HasValue ? " do " + par.Do.Value.ToString("dd.MM.yyyy.") : "") + (par.PeriodDana.HasValue ? ", po " + par.PeriodDana + " dana" : "") + ")";
                red.Opis = string.IsNullOrEmpty(red.Opis) ? tekst : red.Opis + "\n" + tekst;
            }
        }

        // ---------- Potvrda radnog dana iz plana ----------

        private void DodajPotvrduRadnogDana(ContextMenuStrip meni, RedPlanaTurnusa red, DateTime dan, CelijaPlana c)
        {
            if (c.PotvrdjenRad)
                meni.Items.Add("Poništi potvrdu radnog dana…", null, (s, e) =>
                {
                    string razlog = DijalogRazloga.Pitaj(this, Font, "Poništi potvrdu", "Poništenje potvrde radnog dana – " + red.Naziv + ", " + dan.ToString("dd.MM.yyyy.") + ".\nRazlog (obavezno):");
                    if (razlog == null) return;
                    var _ = PotvrdaRadnogDana(() => { TurnusVrsteRepo.PonistiRadniDan(red.DeSifra, dan, razlog, DateTime.Now); return true; }, red.DeSifra, dan);
                });
            else
                meni.Items.Add("Potvrdi radni dan (radio je)", null, (s, e) =>
                {
                    var _ = PotvrdaRadnogDana(() => TurnusVrsteRepo.PotvrdiRadniDan(red.DeSifra, dan, null, null, null, PotvrdaSmene.FormaTurnusi, DateTime.Now) != null, red.DeSifra, dan);
                }).Enabled = dan <= Danas;
            meni.Items.Add(new ToolStripSeparator());
        }

        private async Task PotvrdaRadnogDana(Func<bool> radnja, int deSifra, DateTime dan)
        {
            bool ok = false;
            await EkranOP.Ucitaj(this, radnja, x => ok = x);
            if (!ok) return;
            PotvrdaSmene.Javi(deSifra, dan);
            await OsveziPlan();
        }

        // ---------- Kartica „Parovi“ ----------

        private readonly DataGridView tabParovi = EkranOP.NovaTabela("ID", "DeSifraA", "DeSifraB", "TurnusID");
        private readonly ComboBox cmbParA = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        private readonly ComboBox cmbParB = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        private readonly ComboBox cmbParVrsta = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
        private readonly ComboBox cmbParTurnus = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        private readonly DateTimePicker dtParOd = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 110 };
        private readonly DateTimePicker dtParDo = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 110, ShowCheckBox = true, Checked = false };
        private readonly NumericUpDown numParPeriod = new NumericUpDown { Minimum = 0, Maximum = 366, Value = 0, Width = 70 };
        private readonly TextBox txtParNapomena = new TextBox { Width = 320, MaxLength = 300 };
        private readonly CheckBox chkParSvi = new CheckBox { Text = "Prikaži i zatvorene", AutoSize = true };
        // 020 (C2): sve veze jednog zaposlenog (zaposleni može imati više veza – PAR i NASLEDNIK).
        private readonly ComboBox cmbParFilter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
        private readonly TabPage stranaParovi = new TabPage("Parovi");

        private sealed class StavkaIzbora
        {
            internal int ID;
            internal string Naziv;
            public override string ToString() { return Naziv; }
        }

        private Control NapraviTabParovi()
        {
            cmbParVrsta.Items.AddRange(new object[] { ParTurnusa.Par, ParTurnusa.Naslednik });
            cmbParVrsta.SelectedIndex = 0;
            dtParOd.Value = DateTime.Today.AddDays(1);
            var kart = new KarticaPolja("Nov par / naslednik");
            kart.Polje(new Label { Text = "Zaposleni A" }, cmbParA);
            kart.Polje(new Label { Text = "Zaposleni B" }, cmbParB);
            kart.Polje(new Label { Text = "Vrsta" }, cmbParVrsta);
            kart.Polje(new Label { Text = "Turnus" }, cmbParTurnus);
            kart.Polje(new Label { Text = "Važi od" }, dtParOd);
            kart.Polje(new Label { Text = "Važi do (opciono)" }, dtParDo);
            kart.Polje(new Label { Text = "Period dežurstva (dana, 0 = trajanje turnusa)" }, numParPeriod);
            kart.Polje(new Label { Text = "Napomena" }, txtParNapomena, true);
            kart.Polje(new Label { Text = "Prikaži veze zaposlenog" }, cmbParFilter);
            cmbParFilter.SelectedIndexChanged += (s, e) => { var _ = OsveziParove(); };
            kart.Dugmad(
                EkranOP.Dugme("Dodaj", (s, e) => { var _ = DodajParForme(); }),
                EkranOP.Dugme("Zatvori izabrani…", (s, e) => { var _ = ZatvoriParForme(); }),
                EkranOP.Dugme("Istorija…", (s, e) => { var _ = IstorijaParaForme(); }),
                EkranOP.Dugme("Osveži", (s, e) => { var _ = OsveziParove(); }));
            kart.Cekiranja(chkParSvi);
            chkParSvi.CheckedChanged += (s, e) => { var _ = OsveziParove(); };
            kart.Tekst(new Label { Text = "PAR: B dobija turnus i dane kao A; generisanje, preračun i ručne izmene jednog se preslikavaju na drugog (zaključani dani i potvrđeni dani se ne diraju; " +
                                          "odobren zahtev važi samo za tog zaposlenog – dan „par razdvojen“). NASLEDNIK: dežurstvo – A prvih N dana, B narednih N, ukrug; ostale vrste – B od datuma preuzima turnus i poziciju A. " +
                                          "Par se ne briše: „Zatvori“ upisuje kraj važenja (istorija ostaje). Prethodni turnus se ne vraća: partner zadržava plan, dalje menja planer.\n" +
                                          "Zaposleni može imati više veza (npr. PAR sa jednim i NASLEDNIK sa drugim zaposlenim); svaka se zatvara posebno. Ne dozvoljava se: ista veza dva puta, " +
                                          "PAR i NASLEDNIK sa istom osobom, zaposleni koji prati dve osobe i krug (A prati B, B prati A). Lanac A → B → C se preslikava redom." });
            var panel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Pozadina };
            kart.Dock = DockStyle.Top;
            tabParovi.Dock = DockStyle.Fill;
            panel.Controls.Add(tabParovi);
            panel.Controls.Add(kart);
            panel.Resize += (s, e) => { if (panel.ClientSize.Width > 0) kart.Height = kart.Rasporedi(panel.ClientSize.Width); };
            return panel;
        }

        private async Task OtvoreniParovi()
        {
            if (cmbParA.Items.Count == 0)
                await EkranOP.Ucitaj(this, () => new { Osobe = OsobljeRepo.Svi(true), Turnusi = TurnusiRepo.Svi() }, x =>
                {
                    foreach (ComboBox cb in new[] { cmbParA, cmbParB, cmbParFilter })
                    {
                        cb.Items.Clear();
                        if (cb == cmbParFilter) cb.Items.Add(new StavkaIzbora { ID = 0, Naziv = "(svi zaposleni)" });
                        foreach (DataRow r in x.Osobe.Rows) cb.Items.Add(new StavkaIzbora { ID = Convert.ToInt32(r["DeSifra"]), Naziv = Convert.ToString(r["Naziv"]) + " (" + r["DeSifra"] + ")" });
                    }
                    if (cmbParFilter.Items.Count > 0) cmbParFilter.SelectedIndex = 0;
                    cmbParTurnus.Items.Clear();
                    foreach (DataRow r in x.Turnusi.Rows)
                        if (Convert.ToBoolean(r["Aktivan"]))
                            cmbParTurnus.Items.Add(new StavkaIzbora { ID = Convert.ToInt32(r["ID"]), Naziv = Convert.ToString(r["Naziv"]) + " – " + Convert.ToString(r["Vrsta"]) });
                });
            await OsveziParove();
        }

        private async Task OsveziParove()
        {
            bool svi = chkParSvi.Checked;
            var f = cmbParFilter.SelectedItem as StavkaIzbora;
            int zaposleni = f == null ? 0 : f.ID;
            await EkranOP.Ucitaj(this, () => TurnusVrsteRepo.ImaVrste() ? TurnusVrsteRepo.Parovi(!svi).Where(x => zaposleni == 0 || x.Sadrzi(zaposleni)).ToList() : new List<ParTurnusa>(), l =>
            {
                var t = new DataTable();
                t.Columns.Add("ID", typeof(int));
                t.Columns.Add("Vrsta", typeof(string));
                t.Columns.Add("A", typeof(string));
                t.Columns.Add("B", typeof(string));
                t.Columns.Add("Turnus", typeof(string));
                t.Columns.Add("Od", typeof(DateTime));
                t.Columns.Add("Do", typeof(DateTime));
                t.Columns.Add("PeriodDana", typeof(int));
                t.Columns.Add("Aktivan", typeof(bool));
                t.Columns.Add("Napomena", typeof(string));
                t.Columns.Add("Kreirao", typeof(string));
                foreach (ParTurnusa p in l)
                    t.Rows.Add(p.ID, p.Vrsta, p.NazivA + " (" + p.DeSifraA + ")", p.NazivB + " (" + p.DeSifraB + ")", p.Turnus, p.Od, p.Do.HasValue ? (object)p.Do.Value : DBNull.Value,
                               p.PeriodDana.HasValue ? (object)p.PeriodDana.Value : DBNull.Value, p.Aktivan, p.Napomena, p.Kreirao + " " + p.Kreirano.ToString("dd.MM.yyyy HH:mm"));
                tabParovi.DataSource = t;
                if (!TurnusVrsteRepo.ImaVrste()) EkranOP.Poruka(this, TurnusVrsteRepo.PorukaSema);
            });
        }

        private async Task DodajParForme()
        {
            var a = cmbParA.SelectedItem as StavkaIzbora;
            var b = cmbParB.SelectedItem as StavkaIzbora;
            var t = cmbParTurnus.SelectedItem as StavkaIzbora;
            if (a == null || b == null || t == null) { EkranOP.Poruka(this, "Izaberite zaposlene A i B i turnus."); return; }
            var p = new ParTurnusa
            {
                DeSifraA = a.ID, DeSifraB = b.ID, Vrsta = Convert.ToString(cmbParVrsta.SelectedItem), TurnusID = t.ID, Od = dtParOd.Value.Date,
                Do = dtParDo.Checked ? dtParDo.Value.Date : (DateTime?)null, PeriodDana = numParPeriod.Value > 0 ? (int)numParPeriod.Value : (int?)null,
                Napomena = txtParNapomena.Text
            };
            if (!EkranOP.Potvrdi(this, p.Vrsta + ": " + a.Naziv + " i " + b.Naziv + ", turnus " + t.Naziv + ", od " + p.Od.ToString("dd.MM.yyyy.") +
                                       ".\n\nPlan zaposlenog B se menja od tog dana (izmena turnusa i preračun). Nastaviti?")) return;
            string opis = null;
            await EkranOP.Ucitaj(this, () => { string o; int id = TurnusVrsteRepo.DodajPar(p, DateTime.Now, out o); return "Par #" + id + ": " + o; }, x => opis = x);
            if (opis == null) return;
            EkranOP.Poruka(this, opis);
            ObavestenjePlana.Javi(null);
            await OsveziParove();
        }

        private ParTurnusa IzabraniPar()
        {
            DataRow r = EkranOP.Izabran(tabParovi);
            return r == null ? null : new ParTurnusa { ID = Convert.ToInt32(r["ID"]), Aktivan = Convert.ToBoolean(r["Aktivan"]) };
        }

        private async Task ZatvoriParForme()
        {
            ParTurnusa p = IzabraniPar();
            if (p == null) { EkranOP.Poruka(this, "Izaberite par u listi."); return; }
            string razlog = Unos("Zatvori par #" + p.ID, "Par važi zaključno sa danas. Prethodni turnus se ne vraća (plan ostaje, dalje menja planer). Razlog:", null);
            if (razlog == null) return;
            bool ok = false;
            await EkranOP.Ucitaj(this, () => { TurnusVrsteRepo.ZatvoriPar(p.ID, DateTime.Today, razlog, DateTime.Now); return true; }, x => ok = x);
            if (ok) await OsveziParove();
        }

        private async Task IstorijaParaForme()
        {
            ParTurnusa p = IzabraniPar();
            if (p == null) { EkranOP.Poruka(this, "Izaberite par u listi."); return; }
            await EkranOP.Ucitaj(this, () => TurnusVrsteRepo.IstorijaPara(p.ID), t =>
                EkranOP.Poruka(this, "Istorija para #" + p.ID + ":\n" + string.Join("\n", t.Rows.Cast<DataRow>().Take(20).Select(r =>
                    Convert.ToDateTime(r["Promenjeno"]).ToString("dd.MM.yyyy HH:mm") + " · " + r["Promenio"] + " · " + r["Radnja"] + " · " + r["Vrsta"] + " od " +
                    Convert.ToDateTime(r["Od"]).ToString("dd.MM.yyyy.") + (r.IsNull("Do") ? "" : " do " + Convert.ToDateTime(r["Do"]).ToString("dd.MM.yyyy.")) +
                    (Convert.ToBoolean(r["Aktivan"]) ? "" : " (neaktivan)") + (r.IsNull("Razlog") ? "" : " · „" + r["Razlog"] + "“")).ToArray())));
        }
    }
}
