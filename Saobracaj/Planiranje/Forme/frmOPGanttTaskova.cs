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
using ContextMenuStrip = Saobracaj.Lokalizacija.PrevedeniMeni;

namespace Saobracaj.Planiranje.Forme
{
    // Gantogram zauzetosti sa ekrana Taskovi: lokomotive (taskovi, poslovi plana, servis i namenska)
    // ili osoblje (zadaci, smene, odsustva i nepopunjena radna mesta taskova). Dvoklik na task ga bira na ekranu Taskovi.
    // Lokomotive su samo prikaz; osoblje je i editor smena i perioda stanice (frmOPGanttTaskova.Uredjivanje.cs).
    internal sealed partial class frmOPGanttTaskova : Form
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
        private readonly Label lblLegenda = new Label { Dock = DockStyle.Bottom, Height = Theme.Dp(56) };
        // Samo za lokomotive: izbor koje se vide na gantogramu (lista za čekiranje levo, uključuje se opcijom „Izbor lokomotiva“).
        private readonly CheckBox chkIzbor = new CheckBox { Text = "Izbor lokomotiva", AutoSize = true };
        private readonly Panel pnlIzbor = new Panel { Dock = DockStyle.Left, Width = Theme.Dp(230), Visible = false };
        private readonly CheckedListBox lstIzbor = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false, BorderStyle = BorderStyle.None };
        // Sakrivene lokomotive ostaju sakrivene do zatvaranja programa, i posle ponovnog otvaranja gantograma.
        private static readonly HashSet<int?> sakrivene = new HashSet<int?>();
        // Samo za lokomotive: statusi taskova na gantogramu (podrazumevano nezatvoreni: otvoren i lansiran); važe do zatvaranja programa.
        private static readonly HashSet<string> statusi = new HashSet<string> { StatusTaska.Otvoren, StatusTaska.Lansiran };
        private readonly CheckBox[] cekStatusi =
        {
            new CheckBox { Text = "Otvoren", Tag = StatusTaska.Otvoren, AutoSize = true }, new CheckBox { Text = "Lansiran", Tag = StatusTaska.Lansiran, AutoSize = true },
            new CheckBox { Text = "Završen", Tag = StatusTaska.Zavrsen, AutoSize = true }, new CheckBox { Text = "Storniran", Tag = StatusTaska.Storniran, AutoSize = true }
        };
        private bool punimIzbor;
        private int skriveno;
        // Samo za osoblje: filter uloga kao na tabu Osobe (unija; bez čekiranja – sve). Tag je kolona u OP_OsobljePlan.
        private readonly CheckBox[] cekUloge =
        {
            new CheckBox { Text = "Mašinovođa", Tag = "Masinovodja", AutoSize = true }, new CheckBox { Text = "Pregledač kola", Tag = "PregledacKola", AutoSize = true },
            new CheckBox { Text = "Vozovođa", Tag = "Vozovodja", AutoSize = true }, new CheckBox { Text = "Manevrista", Tag = "Manevrista", AutoSize = true },
            new CheckBox { Text = "Pomoćnik mašinovođe", Tag = "PomocnikMasinovodje", AutoSize = true }, new CheckBox { Text = "Mašinovođa manevre", Tag = "MasinovodjaManevre", AutoSize = true }
        };
        // Samo za osoblje: kolone levo (matična stanica, stanica na terenu, turnus), Excel filteri (kolona → izabrane vrednosti;
        // -1 = radnik) i sortiranje. Važe do zatvaranja programa, i posle ponovnog otvaranja gantograma.
        private static readonly string[] nasloviKolona = { "Matična stanica", "Stanica na terenu", "Turnus" };
        private static readonly bool[] vidljiveKolone = { true, false, false };
        private static readonly Dictionary<int, HashSet<string>> filteriKolona = new Dictionary<int, HashSet<string>>();
        private static int sortKolona = -2;
        private static bool sortOpadajuce;
        // Redovi osoba pre filtera kolona (za liste vrednosti u filteru).
        private List<GanttRed> kandidati = new List<GanttRed>();
        private static readonly Color Bolovanje = ColorTranslator.FromHtml("#C0392B");
        private static readonly Color Godisnji = ColorTranslator.FromHtml("#2E86C1");

        private PlanKontekst kontekst;
        private List<TaskOP> taskovi;
        private OsobljeKontekst osoblje;
        // Samo za lokomotive: NHM i RID broj po poslu (pravcu JOBS-a) taskova, za drugi red natpisa trake.
        private Dictionary<int, Tuple<int?, string>> robaPoslova = new Dictionary<int, Tuple<int?, string>>();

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
            if (v == Vrsta.Lokomotive)
            {
                stavke.Add(chkIzbor);
                stavke.Add(new Label { Text = "Status taska:", AutoSize = true });
                foreach (CheckBox c in cekStatusi)
                {
                    c.Checked = statusi.Contains((string)c.Tag);
                    CheckBox cb = c;
                    c.CheckedChanged += (s, e) =>
                    {
                        if (cb.Checked) statusi.Add((string)cb.Tag); else statusi.Remove((string)cb.Tag);
                        // Stornirani se ne učitavaju dok nisu čekirani.
                        if ((string)cb.Tag == StatusTaska.Storniran && cb.Checked) { var _ = Ucitaj(); } else Prikazi();
                    };
                    stavke.Add(c);
                }
            }
            stavke.Add(lblStanje);
            if (v == Vrsta.Osoblje)
            {
                // Uloge idu u novi red trake.
                var uloge = new Label { Text = "Uloge:", AutoSize = true };
                stavke.Add(uloge);
                stavke.AddRange(cekUloge);
                foreach (CheckBox c in cekUloge) c.CheckedChanged += (s, e) => Prikazi();
            }
            foreach (Control c in stavke)
            {
                c.Margin = new Padding(0, c is Label ? Theme.Dp(6) : Theme.Dp(2), Theme.Dp(8), 0);
                traka.Controls.Add(c);
            }
            if (v == Vrsta.Osoblje) traka.SetFlowBreak(lblStanje, true);
            ThemeApplier.StilDugmeta(osvezi, false);
            lblStanje.ForeColor = Theme.TekstSporedni;
            lblLegenda.ForeColor = Theme.TekstSporedni;
            lblLegenda.Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), 0);
            lblLegenda.Text = v == Vrsta.Lokomotive
                ? "Prvi red: taskovi bez lokomotive (isprekidano). Status taska gore bira koji se taskovi vide (podrazumevano nezatvoreni). Red po lokomotivi; trake koje se preklapaju idu jedna ispod druge. Klik bira red. „Izbor lokomotiva“: čekirane se vide na gantogramu. Plava traka: task (vučna), tamna: task (potisak), narandžasta: rezi vožnja (lokomotiva bez tereta do polazne stanice taska), isprekidana: posao sa nedeljnog plana bez taska, šrafirana: servis ili namenska. Žut okvir: preklapanje, crvena linija: sada. Dvoklik na task ga bira na ekranu Taskovi. Točkić pomera redove, Shift + točkić vreme."
                : "Klik na zaglavlje kolone levo: sortiranje i filter kao u Excelu; desni klik: kolone. Ispod imena: uloge (MŠ, PK, VZ, MN, PM, MM), A auto, Z lekarski, I periodični ispit (crveno: nema), Š školovanje. "
                  + "Zelena: smena (T turnus, R ručno), isprekidana siva: ukinuta zbog odsustva, puna: zadatak, šrafirana: odsustvo (crvena bolovanje, plava GO), svetla pozadina: premeštaj/teren, crvena isprekidana: nepopunjeno radno mesto (klik: predlog zamene). Žut okvir: preklapanje ili provera smene. "
                  + "Smena: vuci (vreme i drugi radnik), ivica menja trajanje, Ctrl pri puštanju kopija, prevlačenje po praznom ili dvoklik nova smena, Ctrl+klik izbor, strelice pomeraju, Delete ukida, desni klik meni; Alt bez lepljenja, Shift ceo dan. Ctrl+Z / Ctrl+Y.";
            Action<GanttTraka> dvoklik = t => { if (t.ZapisID.HasValue) izaberiTask?.Invoke(t.ZapisID.Value); };
            if (v == Vrsta.Lokomotive)
            {
                raspored = new RasporedLokomotiva { Dock = DockStyle.Fill };
                raspored.DvoklikTraka += dvoklik;
            }
            else
            {
                gantt = new GanttPanel { Dock = DockStyle.Fill, NaslovImena = "Radnik" };
                for (int i = 0; i < nasloviKolona.Length; i++)
                    gantt.Kolone.Add(new GanttKolona { Naslov = nasloviKolona[i], Sirina = Theme.Dp(125), Vidljiva = vidljiveKolone[i] });
                gantt.Filtrirana = kol => filteriKolona.ContainsKey(kol);
                gantt.KlikZaglavlja += KlikZaglavlja;
                gantt.DvoklikTraka += dvoklik;
                PoveziUredjivanje();
                lblLegenda.Height = Theme.Dp(72);
            }

            Controls.Add(raspored ?? (Control)gantt);
            if (raspored != null)
            {
                // Nazivi lokomotiva su u samom gantogramu, a lista za izbor (kad je uključena) levo od njega.
                NapraviIzbor();
                Controls.Add(pnlIzbor);
            }
            Controls.Add(lblLegenda);
            Controls.Add(traka);
            Shown += (s, e) =>
            {
                if (v == Vrsta.Osoblje) { var _ = Ucitaj(); return; }
                Prikazi();
                // Taskovi sa ekrana Taskovi mogu biti filtrirani; posle prvog prikaza učitavaju se svi taskovi perioda
                // (filter je status gore), sa NHM-om i RID-om.
                var __ = Ucitaj();
            };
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
                // Task koji nije aktivan za planiranje (OP_045) ne ulazi u gantogram.
                List<TaskOP> t = TaskRepo.ZaPeriod(od, doDatuma, vrsta == Vrsta.Lokomotive && statusi.Contains(StatusTaska.Storniran)).Where(x => x.AktivanPlan).ToList();
                return new
                {
                    K = k,
                    T = t,
                    R = vrsta == Vrsta.Lokomotive ? TaskRepo.RobaPoslova(PosloviTaskova(t)) : null,
                    O = vrsta == Vrsta.Osoblje ? ZadatakRepo.Kontekst(k, od, doDatuma) : null,
                    D = vrsta == Vrsta.Osoblje ? UcitajDodatno(od, doDatuma) : null
                };
            }, d =>
            {
                kontekst = d.K;
                taskovi = d.T;
                if (d.R != null) robaPoslova = d.R;
                osoblje = d.O;
                PrimeniDodatno(d.D);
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
            // Preklapanje u istom redu (osim smene, koja je dostupnost, a ne zauzetost, i traka uređivanja osoblja:
            // ukinuta smena, period stanice i pokrivenost; smene proverava TrakeSmena).
            foreach (var g in trake.Where(t => t.Vrsta != VrstaTrake.Dostupnost && t.Vrsta != VrstaTrake.BezLokomotive && t.Vrsta != VrstaTrake.Ukinuta
                && t.Vrsta != VrstaTrake.Period && t.Vrsta != VrstaTrake.Oznaka).GroupBy(t => t.RedKljuc))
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
            lblStanje.Text = redovi.Count + (vrsta == Vrsta.Lokomotive ? " lokomotiva" + (skriveno > 0 ? " (sakriveno: " + skriveno + ")" : "") : " redova" + (skriveno > 0 ? " (filterom sakriveno: " + skriveno + ")" : "")) + " · " + trake.Count(t => t.Do > od && t.Od < doDatuma && redovi.Any(r => r.Kljuc == t.RedKljuc)) + " traka"
                + (konflikti > 0 ? " · preklapanja: " + konflikti : "");
        }

        private string Naziv(int id) { return kontekst.Naziv(id); }

        private static string Vreme(DateTime v) { return v.ToString("dd.MM. HH:mm"); }

        private void Lokomotive(DateTime od, DateTime doDatuma, List<GanttRed> redovi, List<GanttTraka> trake)
        {
            var naTasku = new HashSet<Tuple<int, int>>();
            // Posao koji ima task sa lokomotivom nije „posao (plan)“, i kad je status tog taska isključen filterom.
            foreach (TaskOP t in taskovi.Where(x => x.Status != StatusTaska.Storniran))
                foreach (TaskLokomotiva l in t.Lokomotive)
                    foreach (TaskNajavaDeo n in t.Najave.Where(n => n.PosaoID.HasValue)) naTasku.Add(Tuple.Create(l.LokomotivaID, n.PosaoID.Value));
            // Taskovi čekiranih statusa (traka gore).
            List<TaskOP> izabrani = taskovi.Where(x => statusi.Contains(x.Status) && x.Od.HasValue && x.Do.HasValue).ToList();
            foreach (TaskOP t in izabrani)
                foreach (TaskLokomotiva l in t.Lokomotive)
                {
                    bool vucna = l.Uloga == TaskLokomotiva.Vucna;
                    foreach (TaskNajavaDeo n in t.Najave.Where(n => n.PosaoID.HasValue)) naTasku.Add(Tuple.Create(l.LokomotivaID, n.PosaoID.Value));
                    trake.Add(new GanttTraka
                    {
                        RedKljuc = l.LokomotivaID, Od = t.Od.Value, Do = t.Do.Value, ZapisID = t.ID,
                        Vrsta = vucna ? VrstaTrake.Posao : VrstaTrake.DvostrukaVuca,
                        // Dva reda: task / JOBS / RB – stanice, pa bruto, kola, NHM i RID. Rezi vožnja je posebna traka svoje boje.
                        Boja = t.Rezija ? RasporedLokomotiva.ReziVoznja : (Color?)null,
                        Tekst = t.Rezija ? "T" + t.ID + " Rezi vožnja – " + Naziv(t.OdID) + " – " + Naziv(t.DoID) + "\n" + ReziOpis(t)
                            : NatpisTaska(t) + (vucna ? "" : " · potisak") + "\n" + RobaTaska(t),
                        Opis = (t.Rezija ? "Rezi vožnja, task " : "Task ") + t.ID + " · " + StatusTaska.Naziv(t.Status) + " · " + (vucna ? "vučna" : "potisak") + "\n" + Naziv(t.OdID) + " – " + Naziv(t.DoID)
                            + "\nZauzeta " + Vreme(t.Od.Value) + " – " + Vreme(t.Do.Value) + "\n" + (t.Rezija ? ReziOpis(t) : "JOBS: " + t.OznakaNajava + "\n" + RobaTaska(t))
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
            // Taskovi bez lokomotive: prvi red, bez ključa (isprekidane trake; dvoklik bira task).
            List<TaskOP> bez = izabrani.Where(t => t.Lokomotive.Count == 0 && t.Do > od && t.Od < doDatuma).ToList();
            int bezEtd = taskovi.Count(x => statusi.Contains(x.Status) && !x.Od.HasValue);
            if (bez.Count > 0 || bezEtd > 0)
            {
                redovi.Insert(0, new GanttRed { Kljuc = null, Naslov = "Bez lokomotive", Podnaslov = "taskova: " + bez.Count + (bezEtd > 0 ? " · bez ETD-a (nisu na gantogramu): " + bezEtd : "") });
                foreach (TaskOP t in bez)
                    trake.Add(new GanttTraka
                    {
                        RedKljuc = null, Od = t.Od.Value, Do = t.Do.Value, ZapisID = t.ID, Vrsta = VrstaTrake.BezLokomotive,
                        Boja = t.Rezija ? RasporedLokomotiva.ReziVoznja : (Color?)null,
                        Tekst = t.Rezija ? "T" + t.ID + " Rezi vožnja – " + Naziv(t.OdID) + " – " + Naziv(t.DoID) + "\n" + ReziOpis(t) : NatpisTaska(t) + "\n" + RobaTaska(t),
                        Opis = (t.Rezija ? "Rezi vožnja, task " : "Task ") + t.ID + " · " + StatusTaska.Naziv(t.Status) + " · bez lokomotive\n" + Naziv(t.OdID) + " – " + Naziv(t.DoID)
                            + "\n" + Vreme(t.Od.Value) + " – " + Vreme(t.Do.Value) + "\n" + (t.Rezija ? ReziOpis(t) : "JOBS: " + t.OznakaNajava + "\n" + RobaTaska(t))
                    });
            }
            PopuniIzbor(redovi);
            skriveno = redovi.RemoveAll(r => sakrivene.Contains(r.Kljuc));
        }

        private static List<int> PosloviTaskova(IEnumerable<TaskOP> t)
        {
            return t.SelectMany(x => x.Najave).Where(n => n.PosaoID.HasValue).Select(n => n.PosaoID.Value).Distinct().ToList();
        }

        // T20 / JOBS 1000003/1 / RB 2 – Šid gr. – Novi Sad ranžirna
        private string NatpisTaska(TaskOP t)
        {
            string jobs = string.Join(", ", t.Najave.Select(n => n.BrojNajave).Distinct());
            string rb = string.Join(", ", t.Najave.Select(n => TaskPravila.Redosled(n.DeoRute, n.DelovaBruto, n.RBDela)).Distinct());
            return "T" + t.ID + (jobs.Length > 0 ? " / JOBS " + jobs : "") + (rb.Length > 0 ? " / RB " + rb : "") + " – " + Naziv(t.OdID) + " – " + Naziv(t.DoID);
        }

        // Rezi vožnja: lokomotiva prazna od svoje stanice do polazne stanice taska; samo pravac (prvi red) i vreme, bez bruta i NHM-a.
        private static string ReziOpis(TaskOP t)
        {
            return (t.ATD.HasValue ? "ATD " : "ETD ") + t.Od.Value.ToString("dd.MM. HH:mm") + " → " + (t.ATA.HasValue ? "ATA " : "ETA ") + t.Do.Value.ToString("dd.MM. HH:mm")
                + (t.RezijaZaTaskID.HasValue ? " · za T" + t.RezijaZaTaskID : "");
        }

        // Bruto 1.250 t · 22 kola Sgns · NHM 2601 · RID: da (1202)
        private string RobaTaska(TaskOP t)
        {
            List<Tuple<int?, string>> roba = t.Najave.Where(n => n.PosaoID.HasValue && robaPoslova.ContainsKey(n.PosaoID.Value)).Select(n => robaPoslova[n.PosaoID.Value]).ToList();
            string nhm = string.Join(", ", roba.Where(r => r.Item1.HasValue).Select(r => r.Item1.Value.ToString()).Distinct());
            List<string> rid = roba.Where(r => !string.IsNullOrEmpty(r.Item2)).Select(r => r.Item2).Distinct().ToList();
            return "Bruto " + t.BrutoT.ToString("N0") + " t · " + t.BrojKola + " kola" + (string.IsNullOrWhiteSpace(t.TipKola) ? "" : " " + t.TipKola.Trim())
                + " · NHM " + (nhm.Length > 0 ? nhm : "–")
                + " · RID: " + (rid.Count > 0 ? "da (" + string.Join(", ", rid) + ")" : roba.Count > 0 ? "ne" : "–");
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
            // Smene (i ukinute zbog odsustva) i periodi stanice se uređuju mišem (frmOPGanttTaskova.Uredjivanje.cs).
            TrakeSmena(od, doDatuma, trake);
            // Odsustva po radniku (bolovanje, godišnji odmor, ručni unos); preklopljena se slažu u trake istog reda.
            foreach (OdsustvoOsobe o in osoblje.Odsustva.Where(x => x.Do >= od && x.Od < doDatuma))
            {
                string naziv = NazivOdsustva(o.Vrsta);
                trake.Add(new GanttTraka
                {
                    RedKljuc = o.DeSifra, Od = o.Od.Date, Do = o.Do.Date.AddDays(1), Vrsta = VrstaTrake.Zauzetost, Tekst = naziv,
                    Boja = o.Vrsta == "BOLOVANJE" ? Bolovanje : o.Vrsta == "GODISNJI" ? Godisnji : (Color?)null,
                    Opis = "Odsustvo: " + naziv + "\n" + o.Od.ToString("dd.MM.yyyy") + " – " + o.Do.ToString("dd.MM.yyyy")
                });
            }
            string[] uloge = cekUloge.Where(c => c.Checked).Select(c => (string)c.Tag).ToArray();
            // Radna mesta taskova bez izabrane osobe (sa filterom uloga samo ta radna mesta).
            foreach (TaskOP t in aktivniTaskovi.Values)
                foreach (TaskOsoba m in t.Osoblje.Where(x => string.IsNullOrEmpty(x.Osoba) && x.Do > od && x.Od < doDatuma && (uloge.Length == 0 || uloge.Contains(KolonaUloge(x.Uloga)))))
                    trake.Add(new GanttTraka
                    {
                        RedKljuc = null, Od = m.Od, Do = m.Do, ZapisID = t.ID, Vrsta = VrstaTrake.BezLokomotive,
                        Tekst = "T" + t.ID + " " + TaskOsoba.NazivUloge(m.Uloga) + " · " + Naziv(m.StanicaID),
                        Opis = "Task " + t.ID + ": " + TaskOsoba.NazivUloge(m.Uloga) + " bez osobe\n" + Naziv(m.StanicaID) + "\n" + Vreme(m.Od) + " – " + Vreme(m.Do)
                    });

            var saSmenom = new HashSet<int>(trake.Where(t => t.RedKljuc.HasValue && t.Vrsta != VrstaTrake.Period && t.Do > od && t.Od < doDatuma).Select(t => t.RedKljuc.Value));
            Func<OsobaPlan, int> redUloge = o => o.Masinovodja ? 0 : o.MasinovodjaManevra ? 1 : o.Pomocnik ? 2 : o.Pregledac ? 3 : o.Vozovodja ? 4 : o.Manevrista ? 5 : 6;
            // Grupisanje po matičnoj stanici na prvi dan prikaza (pravilo 8.14), pa po ulozi i imenu; bez stanice na kraju.
            Func<OsobaPlan, string> stanicaPrvogDana = o => { int? s = MaticnaNa(o, od); return s.HasValue ? Naziv(s.Value) : null; };
            staniceReda.Clear();
            foreach (OsobaPlan o in osoblje.Osobe.Where(x => (chkSve.Checked ? x.Aktivan : saSmenom.Contains(x.DeSifra)) && (uloge.Length == 0 || uloge.Any(u => ImaUlogu(x, u))))
                .OrderBy(x => stanicaPrvogDana(x) == null ? 1 : 0).ThenBy(stanicaPrvogDana, StringComparer.CurrentCultureIgnoreCase).ThenBy(redUloge).ThenBy(x => x.Naziv))
            {
                // Stanica na terenu: TEREN periodi u prikazu, a dok ih nema, stari Teren iz OP_OsobljePlan.
                List<string> teren = o.Periodi.Where(p => p.Vrsta == OsobljeStanicaRepo.Teren && p.Od < doDatuma && (!p.Do.HasValue || p.Do.Value >= od))
                    .Select(p => Naziv(p.StanicaID) + " " + p.Od.ToString("dd.MM.") + "–" + (p.Do.HasValue ? p.Do.Value.ToString("dd.MM.") : "")).ToList();
                if (teren.Count == 0 && o.StariTeren) teren.Add(Naziv(o.TerenID.Value));
                redovi.Add(new GanttRed
                {
                    Kljuc = o.DeSifra, Naslov = o.Naziv, Podnaslov = Oznaka(o), PodnaslovDelovi = OznakaDelovi(o, od),
                    Vrednosti = new[] { MaticnaKolona(o, od, doDatuma), string.Join(", ", teren), o.Turnus ?? "" }
                });
            }
            // Osoba sa zadatkom koja nije u planiranju i dalje dobija red; samo odsustvo ili smena van planiranja se ne prikazuje.
            // Sa filterom uloga ostaje samo ako je zadatak te uloge.
            var saZadatkom = new HashSet<int>(trake.Where(t => t.RedKljuc.HasValue && (t.Vrsta == VrstaTrake.Posao || t.Vrsta == VrstaTrake.DvostrukaVuca) && t.Do > od && t.Od < doDatuma).Select(t => t.RedKljuc.Value));
            foreach (int d in saZadatkom.Where(d => redovi.All(r => r.Kljuc != d) && osoblje.Osobe.All(o => o.DeSifra != d)))
            {
                if (uloge.Length > 0 && !osoblje.Zadaci.Any(x => x.DeSifra == d && uloge.Contains(KolonaUloge(x.Uloga)))) continue;
                ZadatakOsobe z = osoblje.Zadaci.FirstOrDefault(x => x.DeSifra == d);
                redovi.Add(new GanttRed { Kljuc = d, Naslov = z?.Osoba ?? "#" + d, Podnaslov = "nije u planiranju" });
            }
            // Excel filteri i sortiranje kolona levo; red „Nepopunjena radna mesta“ ostaje na dnu, bez filtera.
            kandidati = redovi.ToList();
            redovi.RemoveAll(r => !ProlaziFiltere(r, null));
            skriveno = kandidati.Count - redovi.Count;
            if (sortKolona > -2)
            {
                var poredak = sortOpadajuce
                    ? redovi.OrderByDescending(r => Vrednost(r, sortKolona), StringComparer.CurrentCultureIgnoreCase)
                    : redovi.OrderBy(r => Vrednost(r, sortKolona), StringComparer.CurrentCultureIgnoreCase);
                List<GanttRed> l = poredak.ThenBy(r => r.Naslov, StringComparer.CurrentCultureIgnoreCase).ToList();
                redovi.Clear();
                redovi.AddRange(l);
            }
            gantt.SortKolona = sortKolona;
            gantt.SortOpadajuce = sortOpadajuce;
            // Pokrivenost po grupi (matična stanica × MŠ / PM) ispod grupe; ne filtrira se.
            RedoviPokrivenosti(od, doDatuma, redovi, trake);
            if (trake.Any(t => !t.RedKljuc.HasValue))
                redovi.Add(new GanttRed { Kljuc = null, Naslov = "Nepopunjena radna mesta", Podnaslov = "taskovi bez osobe" });
        }

        // Filter uloga unapred (npr. čekirane uloge sa taba Osobe); kolone kao OsobljeRepo.KoloneUloga.
        internal void PostaviUloge(IEnumerable<string> kolone)
        {
            var izabrane = new HashSet<string>(kolone ?? Enumerable.Empty<string>());
            foreach (CheckBox c in cekUloge) c.Checked = izabrane.Contains((string)c.Tag);
        }

        // Vrednost kolone levo za filter i sortiranje: -1 = ime radnika; prazno je „(prazno)“.
        private static string Vrednost(GanttRed r, int kolona)
        {
            string v = kolona < 0 ? r.Naslov : r.Vrednosti != null && kolona < r.Vrednosti.Length ? r.Vrednosti[kolona] : null;
            return string.IsNullOrEmpty(v) ? FilterKolone.Prazno : v;
        }

        // Vrednosti za filter: „Matična stanica“ su sve stanice reda u prikazanom periodu (pravilo 8.14), ostale kolone jedna vrednost.
        private IEnumerable<string> VrednostiFiltera(GanttRed r, int kolona)
        {
            HashSet<string> stanice;
            if (kolona == 0 && r.Kljuc.HasValue && staniceReda.TryGetValue(r.Kljuc.Value, out stanice)) return stanice;
            return new[] { Vrednost(r, kolona) };
        }

        private bool ProlaziFiltere(GanttRed r, int? osimKolone)
        {
            return filteriKolona.All(f => f.Key == osimKolone || VrednostiFiltera(r, f.Key).Any(f.Value.Contains));
        }

        // Levi klik: Excel meni kolone (vrednosti iz redova koji prolaze ostale filtere); desni: izbor kolona.
        private void KlikZaglavlja(int kolona, MouseButtons taster, Point ekran)
        {
            if (taster == MouseButtons.Right) { MeniKolona(ekran); return; }
            if (taster != MouseButtons.Left) return;
            HashSet<string> izabrane;
            filteriKolona.TryGetValue(kolona, out izabrane);
            FilterKolone.Prikazi(gantt, ekran, kandidati.Where(r => ProlaziFiltere(r, kolona)).SelectMany(r => VrednostiFiltera(r, kolona)), izabrane,
                opadajuce => { sortKolona = kolona; sortOpadajuce = opadajuce; Prikazi(); },
                izbor =>
                {
                    if (izbor == null) filteriKolona.Remove(kolona);
                    else filteriKolona[kolona] = izbor;
                    Prikazi();
                },
                kolona < 0 ? (Action)null : () => PostaviKolonu(kolona, false));
        }

        // Sakrivena kolona gubi i svoj filter i sortiranje, da ne filtrira nevidljivo.
        private void PostaviKolonu(int kolona, bool vidljiva)
        {
            vidljiveKolone[kolona] = vidljiva;
            gantt.Kolone[kolona].Vidljiva = vidljiva;
            if (!vidljiva)
            {
                filteriKolona.Remove(kolona);
                if (sortKolona == kolona) sortKolona = -2;
            }
            Prikazi();
            gantt.Invalidate();
        }

        private void MeniKolona(Point ekran)
        {
            var meni = new ContextMenuStrip();
            for (int i = 0; i < nasloviKolona.Length; i++)
            {
                int k = i;
                var stavka = new ToolStripMenuItem(nasloviKolona[i]) { Checked = vidljiveKolone[i], CheckOnClick = false };
                stavka.Click += (s, e) => PostaviKolonu(k, !vidljiveKolone[k]);
                meni.Items.Add(stavka);
            }
            meni.Items.Add(new ToolStripSeparator());
            var ponisti = new ToolStripMenuItem("Poništi filtere i sortiranje") { Enabled = filteriKolona.Count > 0 || sortKolona > -2 };
            ponisti.Click += (s, e) => { filteriKolona.Clear(); sortKolona = -2; Prikazi(); gantt.Invalidate(); };
            meni.Items.Add(ponisti);
            meni.Closed += (s, e) => BeginInvoke((Action)meni.Dispose);
            meni.Show(ekran);
        }

        private static bool ImaUlogu(OsobaPlan o, string kolona)
        {
            switch (kolona)
            {
                case "Masinovodja": return o.Masinovodja;
                case "PregledacKola": return o.Pregledac;
                case "Vozovodja": return o.Vozovodja;
                case "Manevrista": return o.Manevrista;
                case "PomocnikMasinovodje": return o.Pomocnik;
                case "MasinovodjaManevre": return o.MasinovodjaManevra;
                default: return false;
            }
        }

        // Uloga radnog mesta taska → kolona uloge u OP_OsobljePlan (za filter).
        private static string KolonaUloge(string uloga)
        {
            switch (uloga)
            {
                case "MASINOVODJA": return "Masinovodja";
                case "PREGLEDAC_PRIJEM":
                case "PREGLEDAC_PREDAJA": return "PregledacKola";
                case "VOZOVODJA": return "Vozovodja";
                case "MANEVRISTA": return "Manevrista";
                case "MASINOVODJA_MANEVRA": return "MasinovodjaManevre";
                case "POMOCNIK_MASINOVODJE": return "PomocnikMasinovodje";
                default: return null;
            }
        }

        // Oznaka ispod imena: uloge (MŠ/PK/VZ/MN/PM/MM), pa A auto, Z lekarski pregled, I periodični ispit, Š školovanje – samo ono što radnik ima.
        private static string Oznaka(OsobaPlan o)
        {
            var u = new List<string>();
            if (o.Masinovodja) u.Add("MŠ");
            if (o.Pregledac) u.Add("PK");
            if (o.Vozovodja) u.Add("VZ");
            if (o.Manevrista) u.Add("MN");
            if (o.Pomocnik) u.Add("PM");
            if (o.MasinovodjaManevra) u.Add("MM");
            var l = new List<string> { u.Count == 0 ? "bez uloge" : string.Join("/", u) };
            if (o.Auto) l.Add("A");
            if (o.Lekarski) l.Add("Z");
            if (o.PeriodicniIspit) l.Add("I");
            if (o.Skolovanje) l.Add("Š");
            return string.Join("-", l);
        }

        private static string NazivOdsustva(string vrsta)
        {
            switch (vrsta)
            {
                case "BOLOVANJE": return "Bolovanje";
                case "GODISNJI": return "Godišnji odmor";
                default: return string.IsNullOrEmpty(vrsta) ? "Odsustvo" : vrsta.Substring(0, 1) + vrsta.Substring(1).ToLowerInvariant().Replace('_', ' ');
            }
        }
    }
}
