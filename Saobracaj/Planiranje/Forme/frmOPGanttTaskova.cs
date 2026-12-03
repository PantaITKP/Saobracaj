using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Gantogram zauzetosti sa ekrana Taskovi: lokomotive (taskovi, poslovi plana, servis i namenska)
    // ili osoblje (zadaci, smene, odsustva i nepopunjena radna mesta taskova). Samo prikaz; dvoklik na task ga bira na ekranu Taskovi.
    internal sealed class frmOPGanttTaskova : Form
    {
        internal enum Vrsta { Lokomotive, Osoblje }

        private readonly Vrsta vrsta;
        private readonly Action<int> izaberiTask;
        // Lokomotive crta RasporedLokomotiva (biblioteka GanttChart), a osoblje GanttPanel; postoji samo jedna od njih.
        private readonly RasporedLokomotiva raspored;
        private readonly GanttPanel gantt;
        private readonly DateTimePicker dtOd = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = Theme.Dp(110) };
        private readonly DateTimePicker dtDo = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = Theme.Dp(110) };
        private readonly CheckBox chkSve = new CheckBox { AutoSize = true };
        private readonly CheckBox chkSati = new CheckBox { Text = "Po satima", AutoSize = true };
        private readonly Label lblStanje = new Label { AutoSize = true };
        private readonly Label lblLegenda = new Label { Dock = DockStyle.Bottom, Height = Theme.Dp(40) };
        // Samo za lokomotive: izbor koje se vide na gantogramu (lista za čekiranje levo, uključuje se opcijom „Izbor lokomotiva“).
        private readonly CheckBox chkIzbor = new CheckBox { Text = "Izbor lokomotiva", AutoSize = true };
        private readonly Panel pnlIzbor = new Panel { Dock = DockStyle.Left, Width = Theme.Dp(230), Visible = false };
        private readonly CheckedListBox lstIzbor = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false, BorderStyle = BorderStyle.None };
        // Sakrivene lokomotive ostaju sakrivene do zatvaranja programa, i posle ponovnog otvaranja gantograma.
        private static readonly HashSet<int?> sakrivene = new HashSet<int?>();
        private bool punimIzbor;
        private int skriveno;

        private PlanKontekst kontekst;
        private List<TaskOP> taskovi;
        private OsobljeKontekst osoblje;

        internal frmOPGanttTaskova(Vrsta v, DateTime od, DateTime doDatuma, PlanKontekst k, List<TaskOP> sviTaskovi, Action<int> izaberi)
        {
            vrsta = v;
            izaberiTask = izaberi;
            kontekst = k;
            taskovi = sviTaskovi;
            Text = v == Vrsta.Lokomotive ? "Gantogram zauzetosti lokomotiva" : "Gantogram zauzetosti osoblja";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Theme.Dp(1400), Theme.Dp(720));
            Font = Theme.Tekstualni(9.5f);
            BackColor = Theme.Pozadina;
            dtOd.Value = od.Date;
            dtDo.Value = doDatuma.Date;
            chkSve.Text = v == Vrsta.Lokomotive ? "Sve aktivne lokomotive" : "Sve osobe u planiranju";
            chkSati.Checked = (doDatuma - od).TotalDays <= 3;

            var osvezi = new Button { Text = "Osveži", AutoSize = true };
            osvezi.Click += (s, e) => { var _ = Ucitaj(); };
            chkSve.CheckedChanged += (s, e) => Prikazi();
            chkSati.CheckedChanged += (s, e) => Prikazi();
            dtOd.ValueChanged += (s, e) => Prikazi();
            dtDo.ValueChanged += (s, e) => Prikazi();
            var traka = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(Theme.Dp(8), Theme.Dp(6), Theme.Dp(8), Theme.Dp(4)) };
            var stavke = new List<Control> { new Label { Text = "Od", AutoSize = true }, dtOd, new Label { Text = "Do", AutoSize = true }, dtDo, osvezi, chkSve, chkSati };
            if (v == Vrsta.Lokomotive) stavke.Add(chkIzbor);
            stavke.Add(lblStanje);
            foreach (Control c in stavke)
            {
                c.Margin = new Padding(0, c is Label ? Theme.Dp(6) : Theme.Dp(2), Theme.Dp(8), 0);
                traka.Controls.Add(c);
            }
            ThemeApplier.StilDugmeta(osvezi, false);
            lblStanje.ForeColor = Theme.TekstSporedni;
            lblLegenda.ForeColor = Theme.TekstSporedni;
            lblLegenda.Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), 0);
            lblLegenda.Text = v == Vrsta.Lokomotive
                ? "Red lokomotive je zbir njenih traka, a trake su redovi ispod nje; klik na lokomotivu levo ili dvoklik na njen red je skuplja ili širi. „Izbor lokomotiva“: čekirane se vide na gantogramu. Puna traka: task (vučna), tamna: task (potisak), isprekidana: posao sa nedeljnog plana bez taska, šrafirana: servis ili namenska. Žut okvir: preklapanje. Dvoklik na task ga bira na ekranu Taskovi. Točkić pomera redove, srednji taster ceo prikaz."
                : "Zelena: smena, puna traka: zadatak (task ili posao), šrafirana: odsustvo, isprekidana (red „Nepopunjena radna mesta“): radno mesto taska bez osobe. Žut okvir: preklapanje zadataka. Dvoklik na task ga bira na ekranu Taskovi.";
            Action<GanttTraka> dvoklik = t => { if (t.ZapisID.HasValue) izaberiTask?.Invoke(t.ZapisID.Value); };
            if (v == Vrsta.Lokomotive)
            {
                raspored = new RasporedLokomotiva { Dock = DockStyle.Fill };
                raspored.DvoklikTraka += dvoklik;
            }
            else
            {
                gantt = new GanttPanel { Dock = DockStyle.Fill };
                gantt.DvoklikTraka += dvoklik;
            }

            Controls.Add(raspored ?? (Control)gantt);
            if (raspored != null)
            {
                // Nazivi lokomotiva su levo od gantograma, a lista za izbor (kad je uključena) skroz levo.
                Controls.Add(new NaziviLokomotiva(raspored) { Dock = DockStyle.Left });
                NapraviIzbor();
                Controls.Add(pnlIzbor);
            }
            Controls.Add(lblLegenda);
            Controls.Add(traka);
            Shown += (s, e) => { if (v == Vrsta.Osoblje) { var _ = Ucitaj(); } else Prikazi(); };
        }

        private sealed class StavkaIzbora
        {
            internal int? Kljuc;
            internal string Tekst;
            public override string ToString() { return Tekst; }
        }

        private void NapraviIzbor()
        {
            var vrh = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(Theme.Dp(6), Theme.Dp(4), Theme.Dp(6), Theme.Dp(4)) };
            var sve = new Button { Text = "Sve", AutoSize = true };
            var nijedna = new Button { Text = "Nijedna", AutoSize = true };
            ThemeApplier.StilDugmeta(sve, false);
            ThemeApplier.StilDugmeta(nijedna, false);
            vrh.Controls.Add(sve);
            vrh.Controls.Add(nijedna);
            Action<bool> sveIliNijedna = vidi =>
            {
                foreach (StavkaIzbora s in lstIzbor.Items)
                    if (vidi) sakrivene.Remove(s.Kljuc);
                    else sakrivene.Add(s.Kljuc);
                Prikazi();
            };
            sve.Click += (s, e) => sveIliNijedna(true);
            nijedna.Click += (s, e) => sveIliNijedna(false);
            // ItemCheck stiže pre promene; gantogram se crta posle, kad lista završi sa promenom.
            lstIzbor.ItemCheck += (s, e) =>
            {
                if (punimIzbor) return;
                var st = (StavkaIzbora)lstIzbor.Items[e.Index];
                if (e.NewValue == CheckState.Checked) sakrivene.Remove(st.Kljuc);
                else sakrivene.Add(st.Kljuc);
                BeginInvoke((Action)Prikazi);
            };
            pnlIzbor.Controls.Add(lstIzbor);
            pnlIzbor.Controls.Add(vrh);
            pnlIzbor.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 1, BackColor = Theme.Linija });
            chkIzbor.CheckedChanged += (s, e) => pnlIzbor.Visible = chkIzbor.Checked;
            // Ako su neke lokomotive ranije sakrivene, lista je odmah otvorena da se to vidi.
            chkIzbor.Checked = sakrivene.Count > 0;
        }

        // Lista za izbor sadrži sve lokomotive koje bi se videle bez izbora; pravi se iznova samo kad se taj skup promeni.
        private void PopuniIzbor(List<GanttRed> kandidati)
        {
            punimIzbor = true;
            try
            {
                bool isti = lstIzbor.Items.Count == kandidati.Count
                    && kandidati.Select((r, i) => ((StavkaIzbora)lstIzbor.Items[i]).Kljuc == r.Kljuc).All(x => x);
                if (!isti)
                {
                    lstIzbor.BeginUpdate();
                    lstIzbor.Items.Clear();
                    foreach (GanttRed r in kandidati)
                        lstIzbor.Items.Add(new StavkaIzbora { Kljuc = r.Kljuc, Tekst = r.Naslov + (string.IsNullOrEmpty(r.Podnaslov) ? "" : " · " + r.Podnaslov) });
                    lstIzbor.EndUpdate();
                }
                for (int i = 0; i < lstIzbor.Items.Count; i++)
                    lstIzbor.SetItemChecked(i, !sakrivene.Contains(((StavkaIzbora)lstIzbor.Items[i]).Kljuc));
            }
            finally { punimIzbor = false; }
        }

        private DateTime Od => dtOd.Value.Date;
        private DateTime Do => dtDo.Value.Date.AddDays(1);

        // Osveži: taskovi i plan iznova, a za osoblje i zadaci, smene i odsustva.
        private async Task Ucitaj()
        {
            DateTime od = Od, doDatuma = Do;
            if (doDatuma <= od) { EkranOP.Poruka(this, "Datum Do mora biti posle datuma Od."); return; }
            bool saKontekstom = kontekst == null || osoblje != null || vrsta == Vrsta.Lokomotive;
            PlanKontekst stari = kontekst;
            lblStanje.Text = "Učitavam...";
            await EkranOP.Ucitaj(this, () =>
            {
                PlanKontekst k = saKontekstom ? PlanRepo.Ucitaj(od, doDatuma) : stari;
                return new
                {
                    K = k,
                    // Task koji nije aktivan za planiranje (OP_045) ne ulazi u gantogram.
                    T = TaskRepo.ZaPeriod(od, doDatuma, false).Where(t => t.AktivanPlan).ToList(),
                    O = vrsta == Vrsta.Osoblje ? ZadatakRepo.Kontekst(k, od, doDatuma) : null
                };
            }, d =>
            {
                kontekst = d.K;
                taskovi = d.T;
                osoblje = d.O;
                Prikazi();
            });
        }

        private void Prikazi()
        {
            DateTime od = Od, doDatuma = Do;
            if (doDatuma <= od || kontekst == null || taskovi == null) return;
            var redovi = new List<GanttRed>();
            var trake = new List<GanttTraka>();
            if (vrsta == Vrsta.Lokomotive) Lokomotive(od, doDatuma, redovi, trake);
            else if (osoblje != null) Osoblje(od, doDatuma, redovi, trake);
            else return;
            // Preklapanje u istom redu (osim smene, koja je dostupnost, a ne zauzetost).
            foreach (var g in trake.Where(t => t.Vrsta != VrstaTrake.Dostupnost && t.Vrsta != VrstaTrake.BezLokomotive).GroupBy(t => t.RedKljuc))
            {
                List<GanttTraka> l = g.OrderBy(t => t.Od).ToList();
                for (int i = 0; i < l.Count; i++)
                    for (int j = i + 1; j < l.Count && l[j].Od < l[i].Do; j++)
                    {
                        l[i].Konflikt = true;
                        l[j].Konflikt = true;
                    }
            }
            if (raspored != null) raspored.Prikazi(od, doDatuma, chkSati.Checked, redovi, trake);
            else gantt.Prikazi(od, doDatuma, chkSati.Checked, redovi, trake);
            int konflikti = trake.Count(t => t.Konflikt && redovi.Any(r => r.Kljuc == t.RedKljuc));
            lblStanje.Text = redovi.Count + (vrsta == Vrsta.Lokomotive ? " lokomotiva" + (skriveno > 0 ? " (sakriveno: " + skriveno + ")" : "") : " redova") + " · " + trake.Count(t => t.Do > od && t.Od < doDatuma && redovi.Any(r => r.Kljuc == t.RedKljuc)) + " traka"
                + (konflikti > 0 ? " · preklapanja: " + konflikti : "");
        }

        private string Naziv(int id) { return kontekst.Naziv(id); }

        private static string Vreme(DateTime v) { return v.ToString("dd.MM. HH:mm"); }

        private void Lokomotive(DateTime od, DateTime doDatuma, List<GanttRed> redovi, List<GanttTraka> trake)
        {
            var naTasku = new HashSet<Tuple<int, int>>();
            foreach (TaskOP t in taskovi.Where(x => x.Status != StatusTaska.Storniran && x.Od.HasValue && x.Do.HasValue))
                foreach (TaskLokomotiva l in t.Lokomotive)
                {
                    bool vucna = l.Uloga == TaskLokomotiva.Vucna;
                    foreach (TaskNajavaDeo n in t.Najave.Where(n => n.PosaoID.HasValue)) naTasku.Add(Tuple.Create(l.LokomotivaID, n.PosaoID.Value));
                    trake.Add(new GanttTraka
                    {
                        RedKljuc = l.LokomotivaID, Od = t.Od.Value, Do = t.Do.Value, ZapisID = t.ID,
                        Vrsta = vucna ? VrstaTrake.Posao : VrstaTrake.DvostrukaVuca,
                        Tekst = "T" + t.ID + " " + Naziv(t.OdID) + " – " + Naziv(t.DoID) + (vucna ? "" : " · potisak"),
                        Opis = "Task " + t.ID + " · " + StatusTaska.Naziv(t.Status) + " · " + (vucna ? "vučna" : "potisak") + "\n" + Naziv(t.OdID) + " – " + Naziv(t.DoID)
                            + "\nZauzeta " + Vreme(t.Od.Value) + " – " + Vreme(t.Do.Value) + "\nNajave: " + t.OznakaNajava
                    });
                }
            // Kalendar plana: posao bez taska te lokomotive (nedeljni plan), servis, namenska i ostalo.
            foreach (ZauzetostLok z in kontekst.Kalendar.Where(x => x.Do > od && x.Od < doDatuma))
            {
                bool posao = z.Vrsta == "POSAO";
                if (posao && z.PosaoID.HasValue && naTasku.Contains(Tuple.Create(z.LokomotivaID, z.PosaoID.Value))) continue;
                string tekst = posao ? "Posao " + z.PosaoID + " (plan)" : z.Vrsta == "SERVIS" ? "Servis" : z.Vrsta == "OSTALO" ? z.Napomena ?? "Zauzeta" : "Namenska " + z.Projekat;
                trake.Add(new GanttTraka
                {
                    RedKljuc = z.LokomotivaID, Od = z.Od, Do = z.Do, Vrsta = posao ? VrstaTrake.Nacrt : VrstaTrake.Zauzetost, Tekst = tekst,
                    Opis = tekst + "\n" + Vreme(z.Od) + " – " + Vreme(z.Do) + (string.IsNullOrEmpty(z.Napomena) || !posao ? "" : "\n" + z.Napomena)
                });
            }
            var sa = new HashSet<int>(trake.Where(t => t.Do > od && t.Od < doDatuma).Select(t => t.RedKljuc.Value));
            foreach (LokomotivaOP l in kontekst.Lokomotive.Where(x => chkSve.Checked || sa.Contains(x.ID)).OrderBy(x => x.Vuca == "E" ? 0 : 1).ThenBy(x => x.Broj))
                redovi.Add(new GanttRed { Kljuc = l.ID, Naslov = l.Broj, Podnaslov = l.Vuca });
            // Lokomotiva sa trakom koja nije među aktivnim (npr. ugašena posle dodele ili na servisu) dobija red, da se traka ne izgubi.
            foreach (int id in sa.Where(id => redovi.All(r => r.Kljuc != id)))
            {
                ZauzetostLok z = kontekst.Kalendar.FirstOrDefault(x => x.LokomotivaID == id && !string.IsNullOrEmpty(x.Broj));
                string broj = z?.Broj ?? taskovi.SelectMany(t => t.Lokomotive).FirstOrDefault(x => x.LokomotivaID == id)?.Broj;
                redovi.Add(new GanttRed { Kljuc = id, Naslov = broj ?? "#" + id, Podnaslov = z?.Vuca });
            }
            PopuniIzbor(redovi);
            skriveno = redovi.RemoveAll(r => sakrivene.Contains(r.Kljuc));
        }

        private void Osoblje(DateTime od, DateTime doDatuma, List<GanttRed> redovi, List<GanttTraka> trake)
        {
            var aktivniTaskovi = taskovi.Where(x => x.Status != StatusTaska.Storniran).ToDictionary(x => x.ID);
            foreach (ZadatakOsobe z in osoblje.Zadaci.Where(x => x.Status != "ODBIJEN" && x.Status != "OTKAZAN" && x.Do > od && x.Od < doDatuma))
            {
                TaskOP t = null;
                if (z.TaskID.HasValue) aktivniTaskovi.TryGetValue(z.TaskID.Value, out t);
                string gde = t != null ? Naziv(t.OdID) + " – " + Naziv(t.DoID) : z.StanicaID.HasValue ? Naziv(z.StanicaID.Value) : "";
                trake.Add(new GanttTraka
                {
                    RedKljuc = z.DeSifra, Od = z.Od, Do = z.Do, ZapisID = z.TaskID,
                    Vrsta = z.Aktivan ? VrstaTrake.Posao : VrstaTrake.DvostrukaVuca,
                    Tekst = (z.TaskID.HasValue ? "T" + z.TaskID : z.BrojNajave) + " " + TaskOsoba.NazivUloge(z.Uloga) + (z.Aktivan ? "" : " · " + z.Status.ToLowerInvariant()),
                    Opis = TaskOsoba.NazivUloge(z.Uloga) + " · " + (z.TaskID.HasValue ? "task " + z.TaskID : "posao " + z.BrojNajave) + " · zadatak " + z.Status.ToLowerInvariant()
                        + "\n" + gde + "\n" + Vreme(z.Od) + " – " + Vreme(z.Do)
                });
            }
            foreach (SmenaOsobe s in osoblje.Smene.Where(x => x.Od.HasValue && x.Do.HasValue && x.Do > od && x.Od < doDatuma))
                trake.Add(new GanttTraka
                {
                    RedKljuc = s.DeSifra, Od = s.Od.Value, Do = s.Do.Value, Vrsta = VrstaTrake.Dostupnost, Tekst = "Smena " + s.Vrsta.ToLowerInvariant(),
                    Opis = "Smena " + s.Vrsta.ToLowerInvariant() + "\n" + Vreme(s.Od.Value) + " – " + Vreme(s.Do.Value) + (s.LokacijaPosleID.HasValue ? "\nPosle smene: " + Naziv(s.LokacijaPosleID.Value) : "")
                });
            foreach (OdsustvoOsobe o in osoblje.Odsustva.Where(x => x.Do >= od && x.Od < doDatuma))
                trake.Add(new GanttTraka
                {
                    RedKljuc = o.DeSifra, Od = o.Od.Date, Do = o.Do.Date.AddDays(1), Vrsta = VrstaTrake.Zauzetost, Tekst = o.Vrsta,
                    Opis = "Odsustvo: " + o.Vrsta + "\n" + o.Od.ToString("dd.MM.yyyy") + " – " + o.Do.ToString("dd.MM.yyyy")
                });
            // Radna mesta taskova bez izabrane osobe.
            foreach (TaskOP t in aktivniTaskovi.Values)
                foreach (TaskOsoba m in t.Osoblje.Where(x => string.IsNullOrEmpty(x.Osoba) && x.Do > od && x.Od < doDatuma))
                    trake.Add(new GanttTraka
                    {
                        RedKljuc = null, Od = m.Od, Do = m.Do, ZapisID = t.ID, Vrsta = VrstaTrake.BezLokomotive,
                        Tekst = "T" + t.ID + " " + TaskOsoba.NazivUloge(m.Uloga) + " · " + Naziv(m.StanicaID),
                        Opis = "Task " + t.ID + ": " + TaskOsoba.NazivUloge(m.Uloga) + " bez osobe\n" + Naziv(m.StanicaID) + "\n" + Vreme(m.Od) + " – " + Vreme(m.Do)
                    });

            var saZauzetoscu = new HashSet<int>(trake.Where(t => t.RedKljuc.HasValue && t.Vrsta != VrstaTrake.Dostupnost && t.Do > od && t.Od < doDatuma).Select(t => t.RedKljuc.Value));
            var saSmenom = new HashSet<int>(trake.Where(t => t.RedKljuc.HasValue && t.Do > od && t.Od < doDatuma).Select(t => t.RedKljuc.Value));
            Func<OsobaPlan, int> redUloge = o => o.Masinovodja ? 0 : o.MasinovodjaManevra ? 1 : o.Pregledac ? 2 : o.Vozovodja ? 3 : o.Manevrista ? 4 : 5;
            foreach (OsobaPlan o in osoblje.Osobe.Where(x => chkSve.Checked ? x.Aktivan : saSmenom.Contains(x.DeSifra)).OrderBy(redUloge).ThenBy(x => x.Naziv))
                redovi.Add(new GanttRed { Kljuc = o.DeSifra, Naslov = o.Naziv, Podnaslov = Uloge(o) + (saZauzetoscu.Contains(o.DeSifra) ? "" : " · bez zadatka") });
            // Osoba sa zadatkom koja nije u planiranju i dalje dobija red; samo odsustvo ili smena van planiranja se ne prikazuje.
            var saZadatkom = new HashSet<int>(trake.Where(t => t.RedKljuc.HasValue && (t.Vrsta == VrstaTrake.Posao || t.Vrsta == VrstaTrake.DvostrukaVuca) && t.Do > od && t.Od < doDatuma).Select(t => t.RedKljuc.Value));
            foreach (int d in saZadatkom.Where(d => redovi.All(r => r.Kljuc != d)))
            {
                ZadatakOsobe z = osoblje.Zadaci.FirstOrDefault(x => x.DeSifra == d);
                redovi.Add(new GanttRed { Kljuc = d, Naslov = z?.Osoba ?? "#" + d, Podnaslov = "nije u planiranju" });
            }
            if (trake.Any(t => !t.RedKljuc.HasValue))
                redovi.Add(new GanttRed { Kljuc = null, Naslov = "Nepopunjena radna mesta", Podnaslov = "taskovi bez osobe" });
        }

        private static string Uloge(OsobaPlan o)
        {
            var l = new List<string>();
            if (o.Masinovodja) l.Add("mašinovođa");
            if (o.MasinovodjaManevra) l.Add("maš. manevre");
            if (o.Pregledac) l.Add("pregledač");
            if (o.Vozovodja) l.Add("vozovođa");
            if (o.Manevrista) l.Add("manevrista");
            return l.Count == 0 ? "bez uloge" : string.Join(", ", l);
        }
    }
}
