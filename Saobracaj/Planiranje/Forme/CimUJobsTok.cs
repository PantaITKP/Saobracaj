using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Common;
using Saobracaj.Planiranje.Podaci;

namespace Saobracaj.Planiranje.Forme
{
    // „Prebaci u JOBS“ (frmTmpJobs) i „Prebaci u teretnicu“ (frmTmpTeretnica), zahtevi 005 i 007: provere, dopuna postojećeg JOBS-a ili nov, izbor pravca, potvrda sa stanicama iz dbo.Stanice
    // i jedan upis (CimUJobsRepo). Ništa se ne upisuje dok korisnik ne potvrdi; posle upisa nudi otvaranje JOBS-a i teretnica.
    internal static class CimUJobsTok
    {
        private static string Naziv(PodaciZaJobs d)
        {
            string r = (d.Posao.Referenca ?? "").Trim();
            return "CIM posao " + d.Posao.ID + (r.Length > 0 ? " (" + r + ")" : "");
        }

        private static string Opis(TeretniceGrupe tg)
        {
            if (tg == null) return "";
            var l = new List<string>();
            if (tg.Predlozi.Count == 1) l.Add("+ teretnica (" + tg.Predlozi[0].Opis + ")");
            else if (tg.Predlozi.Count > 1) l.Add("+ " + tg.Predlozi.Count + " teretnice, svaka posebno: " + string.Join("; ", tg.Predlozi.Select(x => x.Opis)));
            if (tg.VecPrebacene.Count > 0) l.Add("teretnica već prebačena: " + string.Join(", ", tg.VecPrebacene.Values) + " – ne pravi se nova");
            if (tg.BezTeretnice.Length > 0) l.Add(tg.BezTeretnice);
            return string.Join("\n      ", l);
        }

        private static List<string> GreskeTeretnica(TeretniceGrupe tg, int? samo = null)
            => tg == null ? new List<string>() : tg.Predlozi.Where(p => !samo.HasValue || p.TmpTeretnicaID == samo.Value).SelectMany(p => p.Greske).ToList();

        private static void OtvoriJobs(Form vlasnik, int id)
        {
            var f = frmOPJobs.ZaPosao(id);
            if (f.Pravo) f.Show(); else { f.Dispose(); EkranOP.Poruka(vlasnik, "Nemate pravo na ekran JOBS."); }
        }

        // Kraj: poruka sa rezultatom i ponuda da se otvore JOBS i teretnice.
        private static void Zavrsi(Form vlasnik, PodaciZaJobs d, RezultatJobs r, string dodatak)
        {
            var l = new List<string>();
            l.Add(r.Grupe.Count == 0 ? "Teretnica je prebačena uz JOBS " + r.JobID + "."
                : (r.NovJobs ? "Napravljen je JOBS " : "Dopunjen je JOBS ") + r.JobID + " iz " + Naziv(d) + ": " + string.Join(", ", r.Grupe.Select(g => NajavaIzTmp.OpisGrupe(d.Posao, g) + (r.Pravac.ContainsKey(g) ? " → pravac " + r.Pravac[g] : ""))) + ".");
            if (r.Teretnice.Count > 0) l.Add("Teretnice (broj JOBS-a u stavkama): " + string.Join(", ", r.Teretnice) + ".");
            if (r.Dokumenata > 0) l.Add("Dokumenata upisano u JOBS: " + r.Dokumenata + ".");
            if (r.Napomene.Count > 0) l.Add("Napomene:\n• " + string.Join("\n• ", r.Napomene));
            if (!string.IsNullOrEmpty(dodatak)) l.Add(dodatak);
            string otvori = "JOBS " + r.JobID + (r.Teretnice.Count > 0 ? (r.Teretnice.Count == 1 ? " i teretnicu " : " i teretnice ") + string.Join(", ", r.Teretnice) : "");
            if (!EkranOP.Potvrdi(vlasnik, string.Join("\n\n", l) + "\n\nOtvoriti " + otvori + "?")) return;
            OtvoriJobs(vlasnik, r.JobID);
            foreach (int t in r.Teretnice) frmTmpJobs.OtvoriTeretnicuNajave(t);
        }

        /// <summary>„Prebaci u JOBS“ za CIM posao.</summary>
        internal static void PrebaciPosao(Form vlasnik, int tmpJobId, Action posle)
        {
            var _ = EkranOP.Ucitaj(vlasnik, () => CimUJobsRepo.Ucitaj(tmpJobId), d => PrebaciPosao(vlasnik, d, null, posle));
        }

        // samoTeretnica: tmp teretnica sa forme CIM teretnica – posao se prebacuje zajedno sa njom (samo grupa te teretnice, samo ta teretnica).
        private static void PrebaciPosao(Form vlasnik, PodaciZaJobs d, Tuple<int, int> samoTeretnica, Action posle)
        {
            if (!Spremno(vlasnik, d)) return;
            var zaPreb = d.ZaPrebacivanje;
            var samoTer = d.UJobsu.Where(g => d.Teretnice.ContainsKey(g) && d.Teretnice[g].Predlozi.Count > 0).ToList();
            if (samoTeretnica != null) { zaPreb = zaPreb.Where(g => g == samoTeretnica.Item1).ToList(); samoTer.Clear(); }
            string ostale = string.Join("\n", d.Grupe.Where(g => !g.Prebacuje).Select(g => "• " + g.Opis + ": " + g.Razlog));
            if (zaPreb.Count == 0 && samoTer.Count == 0)
            {
                string tekst = Naziv(d) + " nema pravac za prebacivanje u JOBS." + (ostale.Length > 0 ? "\n\n" + ostale : "");
                if (d.OpJobsID.HasValue) { if (EkranOP.Potvrdi(vlasnik, tekst + "\n\nOtvoriti JOBS " + d.OpJobsID.Value + "?")) OtvoriJobs(vlasnik, d.OpJobsID.Value); }
                else EkranOP.Poruka(vlasnik, tekst);
                return;
            }
            // greška u teretnici blokira ceo pravac (jedna transakcija: ni JOBS ni teretnica)
            int? samo = samoTeretnica?.Item2;
            var blokirane = zaPreb.Concat(samoTer).Where(g => GreskeTeretnica(d.Teretnice.TryGetValue(g, out var tg) ? tg : null, samo).Count > 0)
                .ToDictionary(g => g, g => string.Join("; ", GreskeTeretnica(d.Teretnice[g], samo)));
            var grupe = zaPreb.Where(g => !blokirane.ContainsKey(g)).ToList();
            samoTer = samoTer.Where(g => !blokirane.ContainsKey(g)).ToList();
            string spisakBlokiranih = string.Join("\n", blokirane.Select(b => "• " + NajavaIzTmp.OpisGrupe(d.Posao, b.Key) + " – NE PREBACUJE SE (ni JOBS ni teretnica):\n   – " + b.Value));
            if (grupe.Count == 0 && samoTer.Count == 0) { EkranOP.Poruka(vlasnik, Naziv(d) + ": ništa nije upisano – teretnica ne prolazi provere.\n\n" + spisakBlokiranih); return; }

            // zahtev 007: posao već u JOBS-u → dopuna tog JOBS-a (pravac bira korisnik); inače prvo pitanje da li se dopunjuje postojeći JOBS
            var t = new Tok { Vlasnik = vlasnik, D = d, SamoTeretnica = samoTeretnica, Samo = samo, ZaPreb = zaPreb, Grupe = grupe, SamoTer = samoTer, Blokirane = blokirane,
                SpisakBlokiranih = spisakBlokiranih, Ostale = ostale, Posle = posle };
            if (grupe.Count == 0) { Nov(t); return; }
            if (d.OpJobsID.HasValue) { Dopuni(t, d.OpJobsID.Value); return; }
            var _ = EkranOP.Ucitaj(vlasnik, () => CimUJobsRepo.Kandidati(d, grupe), kandidati =>
            {
                int? izbor = IzaberiJobs(vlasnik, d, kandidati);
                if (!izbor.HasValue) return;
                if (izbor.Value > 0) Dopuni(t, izbor.Value);
                else Nov(t);
            });
        }

        // Stanje jednog prebacivanja između koraka (izbor JOBS-a, pravca, stanica).
        private sealed class Tok
        {
            internal Form Vlasnik;
            internal PodaciZaJobs D;
            internal Tuple<int, int> SamoTeretnica;
            internal int? Samo;
            internal List<int> ZaPreb, Grupe, SamoTer;
            internal Dictionary<int, string> Blokirane;
            internal string SpisakBlokiranih = "", Ostale = "";
            internal Action Posle;
        }

        // Nov JOBS (kao do zahteva 007); i samo teretnice grupa koje su već u JOBS-u.
        private static void Nov(Tok t)
        {
            Form vlasnik = t.Vlasnik; PodaciZaJobs d = t.D;
            var grupe = t.Grupe; var samoTer = t.SamoTer;
            // oba pravca, novi JOBS: korisnik bira pravac 1, pravac 2 ili oba (jedan JOBS sa dva pravca)
            string preostali = "";
            if (!d.OpJobsID.HasValue && t.ZaPreb.Count == 2)
            {
                var pravci = NajavaIzTmpIzbor.Pitanje(d.Grupe, g => OpisPravca(d, g), t.Blokirane);
                if (pravci.Count > 0)
                {
                    IzborPravca izbor;
                    using (var f = NapraviPitanjePravca(d.Posao.ID, (d.Posao.Referenca ?? "").Trim(), pravci, vlasnik.Font, true))
                    {
                        f.ShowDialog(vlasnik);
                        izbor = f.Tag is IzborPravca ? (IzborPravca)f.Tag : IzborPravca.Odustani;
                    }
                    var izabrane = NajavaIzTmpIzbor.Izabrane(pravci, izbor);
                    if (izabrane.Count == 0) return;
                    grupe = grupe.Where(izabrane.Contains).ToList();
                    preostali = NajavaIzTmpIzbor.PorukaPreostali(pravci, izabrane).Replace("prebacuje.", "dodaje u isti JOBS.");
                }
            }
            if (grupe.Count == 0 && samoTer.Count == 0) { EkranOP.Poruka(vlasnik, Naziv(d) + ": ništa nije upisano – teretnica ne prolazi provere.\n\n" + t.SpisakBlokiranih); return; }

            string sta = grupe.Count == 0 ? "samo teretnice uz JOBS " + d.OpJobsID.Value : "nov JOBS sa " + grupe.Count + (grupe.Count == 1 ? " pravcem" : " pravca");
            string pitanje = (t.SamoTeretnica != null ? "Teretnica pripada CIM poslu koji (ili čiji pravac) još nije u JOBS-u – prebacuje se i posao.\n\n" : "") +
                "Prebaciti " + Naziv(d) + " u JOBS? Biće upisano: " + sta + ".\n\n" + Spisak(d, grupe, samoTer) +
                "\n\nPošiljalac i primalac se ne prenose." + Upozorenja(d, grupe.Concat(samoTer)) +
                (t.SpisakBlokiranih.Length > 0 ? "\n\n" + t.SpisakBlokiranih : "") + (preostali.Length > 0 ? "\n\n" + preostali : "") +
                (t.Ostale.Length > 0 ? "\n\nNe prebacuje se:\n" + t.Ostale : "");
            var stanice = grupe.Concat(samoTer).Where(d.Stanice.ContainsKey).Select(g => Tuple.Create(NajavaIzTmp.OpisGrupe(d.Posao, g), d.Stanice[g])).ToList();
            if (!PotvrdiStanice(vlasnik, d, stanice, pitanje, "Prebaci u JOBS – potvrda i stanice (šifarnik dbo.Stanice)")) return;
            var __ = EkranOP.Ucitaj(vlasnik, () =>
            {
                CimUJobsRepo.Preracunaj(d);
                return CimUJobsRepo.Upisi(d, grupe, samoTer, t.Samo);
            }, r =>
            {
                t.Posle?.Invoke();
                Zavrsi(vlasnik, d, r, preostali);
            });
        }

        private static string Spisak(PodaciZaJobs d, IEnumerable<int> grupe, ICollection<int> samoTer) =>
            string.Join("\n", grupe.Concat(samoTer).Select(g => "• " + NajavaIzTmp.OpisGrupe(d.Posao, g) + (samoTer.Contains(g) ? " – samo teretnica" : "") +
                (d.Teretnice.TryGetValue(g, out var tg) ? "\n      " + Opis(tg) : "")));

        private static string Upozorenja(PodaciZaJobs d, IEnumerable<int> grupe)
        {
            var l = grupe.Where(g => d.Teretnice.ContainsKey(g) && d.Teretnice[g].Upozorenja.Count > 0)
                .Select(g => "• " + NajavaIzTmp.OpisGrupe(d.Posao, g) + ": " + string.Join("; ", d.Teretnice[g].Upozorenja)).ToList();
            return l.Count > 0 ? "\n\nUPOZORENJE (možete da nastavite):\n" + string.Join("\n", l) : "";
        }

        // Zahtev 007: dopuna postojećeg JOBS-a – pravac za svaku grupu, potvrda stanica, pregled „sada → novo“, pitanje za teretnicu na pravcu koji je već ima, upis.
        private static void Dopuni(Tok t, int jobId)
        {
            Form vlasnik = t.Vlasnik; PodaciZaJobs d = t.D;
            var _ = EkranOP.Ucitaj(vlasnik, () => CimUJobsRepo.JobsZaDopunu(jobId), jobs =>
            {
                if (jobs == null) { EkranOP.Poruka(vlasnik, "JOBS " + jobId + " ne postoji."); return; }
                var pravac = IzaberiPravce(vlasnik, d, jobs, t.Grupe);
                if (pravac == null || pravac.Count == 0) return;
                var grupe = pravac.Keys.OrderBy(g => g).ToList();
                var dopuna = new DopunaJobs { JobID = jobId, Pravac = pravac };
                string pitanje = "Dopuniti JOBS " + jobId + " (" + jobs.Relacija + ") iz " + Naziv(d) + "?\n\n" +
                    string.Join("\n", grupe.Select(g => "• " + NajavaIzTmp.OpisGrupe(d.Posao, g) + " → pravac " + pravac[g] +
                        (d.Teretnice.TryGetValue(g, out var tg) ? "\n      " + Opis(tg) : ""))) +
                    (t.SamoTer.Count > 0 ? "\n" + Spisak(d, new int[0], t.SamoTer) : "") +
                    "\n\nPošiljalac i primalac se ne prenose. Posle potvrde stanica prikazuje se šta se menja na JOBS-u." + Upozorenja(d, grupe.Concat(t.SamoTer)) +
                    (t.SpisakBlokiranih.Length > 0 ? "\n\n" + t.SpisakBlokiranih : "") + (t.Ostale.Length > 0 ? "\n\nNe prebacuje se:\n" + t.Ostale : "");
                var stanice = grupe.Concat(t.SamoTer).Where(d.Stanice.ContainsKey).Select(g => Tuple.Create(NajavaIzTmp.OpisGrupe(d.Posao, g), d.Stanice[g])).ToList();
                if (!PotvrdiStanice(vlasnik, d, stanice, pitanje, "Dopuna JOBS-a " + jobId + " – potvrda i stanice (šifarnik dbo.Stanice)")) return;
                var __ = EkranOP.Ucitaj(vlasnik, () => CimUJobsRepo.PripremiDopunu(d, grupe, dopuna), pregled =>
                {
                    var p = pregled.Predlog;
                    if (p.Greske.Count > 0) { EkranOP.Poruka(vlasnik, "JOBS " + jobId + " ne može da se dopuni:\n• " + string.Join("\n• ", p.Greske)); return; }
                    // pravac koji već ima teretnicu: dodati novu ili ne prenositi
                    foreach (int g in grupe)
                    {
                        int pr = pravac[g];
                        List<int> postojece;
                        if (!d.Teretnice.TryGetValue(g, out var tg) || tg.Predlozi.Count == 0 || !pregled.Teretnice.TryGetValue(pr, out postojece)) continue;
                        var odg = MessageBox.Show(vlasnik, "Pravac " + pr + " JOBS-a " + jobId + " već ima teretnicu " + string.Join(", ", postojece) + ".\n\n" +
                            NajavaIzTmp.OpisGrupe(d.Posao, g) + ": " + Opis(tg) + "\n\nDa – dodaj novu teretnicu\nNe – teretnica se ne prenosi\nOtkaži – ništa se ne upisuje",
                            vlasnik.Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                        if (odg == DialogResult.Cancel) return;
                        if (odg == DialogResult.No) dopuna.BezTeretnice.Add(g);
                    }
                    var l = new List<string> { "JOBS " + jobId + " (" + jobs.Relacija + "), " + string.Join(", ", grupe.Select(g => NajavaIzTmp.OpisGrupe(d.Posao, g) + " → pravac " + pravac[g])) + "." };
                    if (p.DodajePravac2) l.Add("NOVE STANICE JOBS-a: stanica 2 = dosadašnja stanica predaje, nova stanica predaje iz CIM-a.");
                    l.Add(p.Razlike.Count == 0 ? "Na JOBS-u se ne menja nijedno polje." : "Menja se (sada → novo):\n• " + string.Join("\n• ", p.Razlike));
                    var taskovi = pravac.Values.Where(pr => pregled.Taskovi.TryGetValue(pr, out int n) && n > 0).Select(pr => "Pravac " + pr + " ima taskova: " + pregled.Taskovi[pr] + " – proverite ih posle dopune.").ToList();
                    if (taskovi.Count > 0) l.Add("UPOZORENJE:\n• " + string.Join("\n• ", taskovi));
                    if (p.Napomene.Count > 0) l.Add("Napomene:\n• " + string.Join("\n• ", p.Napomene));
                    if (dopuna.BezTeretnice.Count > 0) l.Add("Teretnica se ne prenosi za: " + string.Join(", ", dopuna.BezTeretnice.Select(g => NajavaIzTmp.OpisGrupe(d.Posao, g))) + ".");
                    if (!PotvrdiTekst(vlasnik, "Dopuna JOBS-a " + jobId + " – pregled pre upisa", string.Join("\n\n", l), "Dopuni")) return;
                    var ___ = EkranOP.Ucitaj(vlasnik, () => CimUJobsRepo.Upisi(d, grupe, t.SamoTer, t.Samo, dopuna), r =>
                    {
                        t.Posle?.Invoke();
                        Zavrsi(vlasnik, d, r, null);
                    });
                });
            });
        }

        // Tekst za pregled sa dugmadima „<potvrdi>“ / „Odustani“.
        private static bool PotvrdiTekst(Form vlasnik, string naslov, string tekst, string potvrdi)
        {
            using (var f = new Form { Text = naslov, StartPosition = FormStartPosition.CenterParent, Width = 900, Height = 600, MinimizeBox = false, ShowIcon = false, ShowInTaskbar = false, Font = vlasnik.Font })
            {
                var txt = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Text = (tekst ?? "").Replace("\n", "\r\n") };
                var dole = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 46, Padding = new Padding(6) };
                var ne = new Button { Text = "Odustani", DialogResult = DialogResult.Cancel, Width = 110, Height = 30 };
                var da = new Button { Text = potvrdi, DialogResult = DialogResult.OK, Width = 110, Height = 30 };
                dole.Controls.AddRange(new Control[] { ne, da });
                f.AcceptButton = da; f.CancelButton = ne;
                f.Controls.Add(txt); f.Controls.Add(dole);
                return f.ShowDialog(vlasnik) == DialogResult.OK;
            }
        }

        private static string Kola(int? k, decimal? b) => (k.HasValue ? k + " kola" : "–") + (b.HasValue ? ", " + b.Value.ToString("0.#") + " t" : "");

        // Zahtev 007: „Da li želite da dopunite postojeći JOBS?“ – predlog kandidata i ručni unos broja. null = odustani, 0 = nov JOBS, inače broj JOBS-a.
        private static int? IzaberiJobs(Form vlasnik, PodaciZaJobs d, List<KandidatJobs> kandidati)
        {
            using (var f = new Form { Text = "Prebaci u JOBS – dopuna postojećeg JOBS-a", StartPosition = FormStartPosition.CenterParent, Width = 1150, Height = 560, MinimizeBox = false, ShowIcon = false, ShowInTaskbar = false, Font = vlasnik.Font })
            {
                int? rez = null;
                var naslov = new Label
                {
                    Dock = DockStyle.Top, Height = 48, Padding = new Padding(8, 6, 8, 0), Font = new Font(vlasnik.Font, FontStyle.Bold),
                    Text = "Da li želite da dopunite postojeći JOBS? " + Naziv(d) + (kandidati.Count == 0 ? " – nijedan aktivni JOBS ne liči na ovaj posao; broj možete upisati ručno."
                        : " – aktivni JOBS-ovi koji liče na posao (najjači prvi). Izaberite red ili upišite broj."),
                };
                var t = new DataTable();
                foreach (string k in new[] { "Broj", "Platilac", "Relacija", "ETD", "Pravac 1", "Pravac 2", "Zašto" }) t.Columns.Add(k, k == "Broj" ? typeof(int) : typeof(string));
                foreach (var k in kandidati)
                    t.Rows.Add(k.ID, k.Platilac, k.Relacija, k.ETD.HasValue ? k.ETD.Value.ToString("dd.MM.yyyy HH:mm") : "", Kola(k.Kola1, k.Bruto1),
                        k.Stanica2ID.HasValue ? Kola(k.Kola2, k.Bruto2) : "(nema)", string.Join("; ", k.Zasto));
                var grid = new DataGridView
                {
                    Dock = DockStyle.Fill, DataSource = t, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
                    SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = SystemColors.Window,
                };
                var dole = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 48, Padding = new Padding(6) };
                var odustani = new Button { Text = "Odustani", Width = 110, Height = 30, DialogResult = DialogResult.Cancel };
                var nov = new Button { Text = "Napravi nov JOBS", Width = 150, Height = 30 };
                var dopuni = new Button { Text = "Dopuni izabrani", Width = 140, Height = 30, Enabled = kandidati.Count > 0 };
                var broj = new TextBox { Width = 110 };
                var dopuniBroj = new Button { Text = "Dopuni ovaj broj", Width = 140, Height = 30 };
                dole.Controls.AddRange(new Control[] { odustani, nov, dopuni, dopuniBroj, broj, new Label { Text = "Broj JOBS-a:", AutoSize = true, Padding = new Padding(0, 8, 0, 0) } });
                nov.Click += (s, e) => { rez = 0; f.DialogResult = DialogResult.OK; };
                dopuni.Click += (s, e) =>
                {
                    if (grid.CurrentRow == null) return;
                    rez = Convert.ToInt32(grid.CurrentRow.Cells["Broj"].Value);
                    f.DialogResult = DialogResult.OK;
                };
                grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) dopuni.PerformClick(); };
                dopuniBroj.Click += (s, e) =>
                {
                    int id;
                    if (!int.TryParse(broj.Text.Trim(), out id) || id <= 0) { EkranOP.Poruka(f, "Upišite broj JOBS-a."); return; }
                    KandidatJobs k;
                    try { k = CimUJobsRepo.JobsZaDopunu(id); }
                    catch (Exception ex) { EkranOP.Greska(f, ex); return; }
                    if (k == null) { EkranOP.Poruka(f, "JOBS " + id + " ne postoji."); return; }
                    if (k.Status == Podaci.JobsRepo.StatusPredato || k.Status == Podaci.JobsRepo.StatusOtkazano) { EkranOP.Poruka(f, "JOBS " + id + " je predat ili otkazan – ne dopunjuje se."); return; }
                    rez = id;
                    f.DialogResult = DialogResult.OK;
                };
                f.CancelButton = odustani;
                f.Controls.Add(grid); f.Controls.Add(naslov); f.Controls.Add(dole);
                return f.ShowDialog(vlasnik) == DialogResult.OK ? rez : null;
            }
        }

        // Zahtev 007: pravac JOBS-a za svaku grupu CIM posla (Pravac 1, Pravac 2 ili ne prebacuje se); dve grupe ne mogu na isti pravac. null = odustani.
        private static Dictionary<int, int> IzaberiPravce(Form vlasnik, PodaciZaJobs d, KandidatJobs jobs, List<int> grupe)
        {
            using (var f = new Form { Text = "Dopuna JOBS-a " + jobs.ID + " – izbor pravca", StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimizeBox = false, MaximizeBox = false, ShowIcon = false, ShowInTaskbar = false, Font = vlasnik.Font })
            {
                var tabela = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 4, Padding = new Padding(12) };
                var naslov = new Label
                {
                    AutoSize = true, MaximumSize = new Size(860, 0), Font = new Font(vlasnik.Font, FontStyle.Bold), Margin = new Padding(3, 3, 3, 10),
                    Text = "JOBS " + jobs.ID + ": " + jobs.Relacija + (jobs.Platilac.Length > 0 ? " · " + jobs.Platilac : "") + "\nPravac 1: " + Kola(jobs.Kola1, jobs.Bruto1) +
                        " · Pravac 2: " + (jobs.Stanica2ID.HasValue ? Kola(jobs.Kola2, jobs.Bruto2) : "nema (izbor Pravca 2 dodaje pravac: stara stanica predaje postaje stanica 2)") +
                        "\n\nNa koji pravac se upisuju podaci CIM posla? Neprazna vrednost iz CIM-a zamenjuje postojeću; pre upisa se prikazuje šta se menja.",
                };
                tabela.Controls.Add(naslov, 0, 0); tabela.SetColumnSpan(naslov, 4);
                var izbor = new Dictionary<int, RadioButton[]>();
                foreach (int g in grupe)
                {
                    var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
                    var rb = new[] { new RadioButton { Text = "Pravac 1", AutoSize = true }, new RadioButton { Text = "Pravac 2", AutoSize = true }, new RadioButton { Text = "Ne prebacuje se", AutoSize = true } };
                    rb[g == 2 ? 1 : 0].Checked = true;
                    p.Controls.AddRange(rb);
                    tabela.Controls.Add(new Label { Text = OpisPravca(d, g), AutoSize = true, MaximumSize = new Size(440, 0), Margin = new Padding(3, 6, 12, 10) });
                    tabela.Controls.Add(p); tabela.SetColumnSpan(p, 3);
                    izbor[g] = rb;
                }
                var lbl = new Label { AutoSize = true, ForeColor = Color.Firebrick };
                var dole = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
                var ne = new Button { Text = "Odustani", Width = 110, Height = 30, DialogResult = DialogResult.Cancel };
                var da = new Button { Text = "Dalje", Width = 110, Height = 30 };
                dole.Controls.AddRange(new Control[] { ne, da, lbl });
                tabela.Controls.Add(dole); tabela.SetColumnSpan(dole, 4);
                Dictionary<int, int> rez = null;
                da.Click += (s, e) =>
                {
                    var m = izbor.Where(x => !x.Value[2].Checked).ToDictionary(x => x.Key, x => x.Value[0].Checked ? 1 : 2);
                    if (m.Count == 0) { lbl.Text = "Izaberite pravac bar za jednu grupu."; return; }
                    if (m.Values.Distinct().Count() < m.Count) { lbl.Text = "Dve grupe ne mogu na isti pravac."; return; }
                    rez = m; f.DialogResult = DialogResult.OK;
                };
                f.Controls.Add(tabela);
                f.CancelButton = ne;
                return f.ShowDialog(vlasnik) == DialogResult.OK ? rez : null;
            }
        }

        private static bool Spremno(Form vlasnik, PodaciZaJobs d)
        {
            if (d.Posao == null) { EkranOP.Poruka(vlasnik, "CIM posao više ne postoji."); return false; }
            if (!d.ImaVezu || !d.ImaOpJobs)
            {
                EkranOP.Poruka(vlasnik, "Prebacivanje u JOBS traži skripte OP_927_tmp_NajavaVeza.sql i OP_090_CimUJobs.sql na bazi (veza CIM posla sa JOBS-om) – javite administratoru baze.");
                return false;
            }
            if (d.Najava.HasValue)
            {
                if (EkranOP.Potvrdi(vlasnik, Naziv(d) + " je već u najavi " + d.Najava.Value + ", pa se ne prebacuje u JOBS.\n\nOtvoriti najavu " + d.Najava.Value + "?"))
                    frmTmpJobs.OtvoriNajavu(d.Najava.Value);
                return false;
            }
            return true;
        }

        /// <summary>„Prebaci u teretnicu“ za tmp teretnicu: posao već u JOBS-u → samo ta teretnica; inače pita da se prebaci i posao (pravac te teretnice).</summary>
        internal static void PrebaciTeretnicu(Form vlasnik, int tmpTeretnica, Action posle)
        {
            var _ = EkranOP.Ucitaj(vlasnik, () =>
            {
                var t = CimUJobsRepo.Teretnica(tmpTeretnica);
                return Tuple.Create(t, t != null && t.JobID.HasValue && !t.TeretnicaID.HasValue && !t.Zamenjena ? CimUJobsRepo.Ucitaj(t.JobID.Value) : null);
            }, x =>
            {
                var t = x.Item1;
                var d = x.Item2;
                if (t == null) { EkranOP.Poruka(vlasnik, "Tmp teretnica " + tmpTeretnica + " više ne postoji."); return; }
                if (t.TeretnicaID.HasValue)
                {
                    if (EkranOP.Potvrdi(vlasnik, "Tmp teretnica " + tmpTeretnica + " je već prebačena: teretnica " + t.TeretnicaID.Value + ".\n\nOtvoriti teretnicu " + t.TeretnicaID.Value + "?"))
                        frmTmpJobs.OtvoriTeretnicuNajave(t.TeretnicaID.Value);
                    return;
                }
                if (t.Zamenjena) { EkranOP.Poruka(vlasnik, "Tmp teretnica " + tmpTeretnica + " je zamenjena novijom" + (t.ZamenjenaTeretnicaID.HasValue ? " (" + t.ZamenjenaTeretnicaID.Value + ")" : "") + " – prebacuje se novija."); return; }
                if (!t.JobID.HasValue) { EkranOP.Poruka(vlasnik, "Tmp teretnica " + tmpTeretnica + " nije povezana sa CIM poslom – prvo „Dodeli posao“."); return; }
                if (!Spremno(vlasnik, d)) return;
                var tt = d.SveTeretnice.FirstOrDefault(z => z.ID == tmpTeretnica);
                if (tt == null) { EkranOP.Poruka(vlasnik, "Tmp teretnica " + tmpTeretnica + " nije među teretnicama posla " + d.Posao.ID + "."); return; }
                int g = NajavaIzTmpTeretnica.GrupaTeretnice(tt, d.Posao);
                if (!d.UJobsu.Contains(g))
                {
                    var gr = d.Grupe.FirstOrDefault(x2 => x2.Grupa == g);
                    if (gr == null || !gr.Prebacuje)
                    {
                        EkranOP.Poruka(vlasnik, "Teretnica pripada grupi " + g + " " + Naziv(d) + ", koja ne može da se prebaci u JOBS" + (gr != null && gr.Razlog.Length > 0 ? ": " + gr.Razlog : "") + ".");
                        return;
                    }
                    if (d.OpJobsID.HasValue && d.UJobsu.Count == 0) { EkranOP.Poruka(vlasnik, "Veza " + Naziv(d) + " sa JOBS-om " + d.OpJobsID.Value + " nema prebačen pravac – proverite posao."); return; }
                    if (!EkranOP.Potvrdi(vlasnik, (d.OpJobsID.HasValue ? "Pravac ove teretnice (grupa " + g + ") još nije u JOBS-u " + d.OpJobsID.Value + "."
                        : Naziv(d) + " još nije u JOBS-u.") + "\n\nPrebaciti i posao (" + NajavaIzTmp.OpisGrupe(d.Posao, g) + ") u JOBS, zajedno sa ovom teretnicom?")) return;
                    PrebaciPosao(vlasnik, d, Tuple.Create(g, tmpTeretnica), posle);
                    return;
                }
                // posao je već u JOBS-u: samo ova teretnica
                TeretniceGrupe tg;
                PredlogTeretnice p = d.Teretnice.TryGetValue(g, out tg) ? tg.Predlozi.FirstOrDefault(z => z.TmpTeretnicaID == tmpTeretnica) : null;
                if (p == null) { EkranOP.Poruka(vlasnik, "Tmp teretnica " + tmpTeretnica + " nema kola za prenos (ili su sva otkačena)."); return; }
                if (p.Greske.Count > 0) { EkranOP.Poruka(vlasnik, "Teretnica ne prolazi provere – ništa nije upisano:\n• " + string.Join("\n• ", p.Greske)); return; }
                string pitanje = "Prebaciti tmp teretnicu " + tmpTeretnica + " u teretnicu uz JOBS " + d.OpJobsID.Value + " (" + Naziv(d) + ")?\n\n" + p.Opis +
                    (tg.Upozorenja.Count > 0 ? "\n\nUPOZORENJE (možete da nastavite): " + string.Join("; ", tg.Upozorenja) : "");
                var stanice = d.Stanice.ContainsKey(g) ? new List<Tuple<string, StaniceGrupe>> { Tuple.Create(NajavaIzTmp.OpisGrupe(d.Posao, g), d.Stanice[g]) } : new List<Tuple<string, StaniceGrupe>>();
                if (!PotvrdiStanice(vlasnik, d, stanice, pitanje, "Prebaci u teretnicu – potvrda i stanice (šifarnik dbo.Stanice)")) return;
                var __ = EkranOP.Ucitaj(vlasnik, () =>
                {
                    CimUJobsRepo.Preracunaj(d);
                    return CimUJobsRepo.Upisi(d, new int[0], new[] { g }, tmpTeretnica);
                }, r =>
                {
                    posle?.Invoke();
                    Zavrsi(vlasnik, d, r, null);
                });
            });
        }

        // Relacija, broj kola i teretnica pravca za pitanje „Koji pravac prebaciti?“.
        private static string OpisPravca(PodaciZaJobs d, int g)
        {
            var st = d.Stanice.TryGetValue(g, out var s) ? s : null;
            string od = "", @do = "";
            if (st != null)
            {
                NajavaIzTmpStanice.DeoPutaSlotovi(d.Posao, g, null, out string a, out string b);
                od = st.Slot(a)?.ID != null ? st.Slot(a).Opis : "";
                @do = st.Slot(b)?.ID != null ? st.Slot(b).Opis : "";
            }
            int? kola = g == 1 ? d.Posao.BrojKola1 : d.Posao.BrojKola2;
            string ter = Opis(d.Teretnice.TryGetValue(g, out var tg) ? tg : null);
            return (g == 1 ? "dolazak" : "odlazak") + (od.Length > 0 || @do.Length > 0 ? ": " + od + " → " + @do : "") + "\n" +
                (kola.HasValue ? kola + " kola" : "broj kola nije poznat") + (ter.Length > 0 ? "\n" + ter : "");
        }

        // Pitanje „Pravac 1“, „Pravac 2“, „Oba pravca“, „Odustani“; pravac koji ne prolazi provere je siv sa razlogom.
        internal static Form NapraviPitanjePravca(int posao, string referenca, List<PravacZaIzbor> pravci, Font font, bool jobs)
        {
            var f = new Form
            {
                Text = (jobs ? "Prebaci u JOBS" : "Prebaci u najavu") + " – izbor pravca", StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimizeBox = false, MaximizeBox = false, ShowIcon = false, ShowInTaskbar = false, Font = font, Tag = IzborPravca.Odustani,
            };
            var tabela = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Padding = new Padding(12) };
            var naslov = new Label { Text = "Posao " + posao + (string.IsNullOrEmpty(referenca) ? "" : " (" + referenca + ")") + " ima oba pravca i nijedan nije prebačen. Koji pravac prebaciti u " + (jobs ? "JOBS" : "najavu") + "?", AutoSize = true, MaximumSize = new Size(760, 0), Font = new Font(font, FontStyle.Bold), Margin = new Padding(3, 3, 3, 10) };
            tabela.Controls.Add(naslov, 0, 0); tabela.SetColumnSpan(naslov, 2);
            Func<string, IzborPravca, bool, Button> dugme = (tekst, izbor, moze) =>
            {
                var b = new Button { Text = tekst, Width = 130, Height = 34, Enabled = moze, Margin = new Padding(3, 3, 12, 10) };
                b.Click += (s, e) => { f.Tag = izbor; f.DialogResult = DialogResult.OK; };
                return b;
            };
            foreach (PravacZaIzbor p in pravci)
            {
                tabela.Controls.Add(dugme(p.Naziv, (IzborPravca)p.Grupa, p.Moze));
                tabela.Controls.Add(new Label { Text = p.Opis + (p.Moze ? "" : "\nNe može da se prebaci: " + p.Razlog), AutoSize = true, MaximumSize = new Size(620, 0), ForeColor = p.Moze ? SystemColors.ControlText : Color.Firebrick, Margin = new Padding(3, 3, 3, 12) });
            }
            bool oba = NajavaIzTmpIzbor.MozeOba(pravci);
            tabela.Controls.Add(dugme("Oba pravca", IzborPravca.Oba, oba));
            tabela.Controls.Add(new Label { Text = !oba ? "nije moguće dok jedan pravac ne prolazi provere" : jobs ? "jedan JOBS sa dva pravca, teretnice sa brojem JOBS-a" : "dve najave, svaka sa svojom teretnicom", AutoSize = true, Margin = new Padding(3, 10, 3, 12) });
            var odustani = dugme("Odustani", IzborPravca.Odustani, true);
            tabela.Controls.Add(odustani);
            tabela.Controls.Add(new Label { Text = "ništa se ne upisuje", AutoSize = true, Margin = new Padding(3, 10, 3, 3) });
            f.Controls.Add(tabela);
            f.CancelButton = odustani;
            return f;
        }

        // Stavka padajuće liste stanica (dbo.Stanice: ID + Opis, kao frmTeretnica / frmNajava)
        private sealed class StavkaStanice
        {
            internal int ID;
            internal string Opis = "";
            public override string ToString() => Opis + "  (" + ID + ")";
        }

        // Potvrda pre upisa sa stanicama iz dbo.Stanice u padajućim listama (Dopuna 1): predlog (šifra sa dokumenta, naziv, praksa) korisnik može da promeni;
        // obavezna stanica koja nije izabrana blokira dugme „Prebaci“. Vraća true = upisati.
        private static bool PotvrdiStanice(Form vlasnik, PodaciZaJobs d, List<Tuple<string, StaniceGrupe>> stanice, string tekst, string naslovProzora)
        {
            var lista = d.Sifarnik.Stanice.Where(x => (x.Naziv ?? "").Trim().Length > 0).OrderBy(x => x.Naziv, StringComparer.CurrentCultureIgnoreCase).ThenBy(x => x.ID)
                .Select(x => new StavkaStanice { ID = x.ID, Opis = x.Naziv }).ToArray();
            using (var f = new Form
            {
                Text = naslovProzora, StartPosition = FormStartPosition.CenterParent, Width = 1100, Height = 760,
                MinimizeBox = false, ShowIcon = false, ShowInTaskbar = false, Font = vlasnik.Font,
            })
            {
                var txt = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Top, Height = 210, Text = (tekst ?? "").Replace("\n", "\r\n") };
                var tabela = new TableLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, ColumnCount = 3, Padding = new Padding(6) };
                tabela.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 330));
                tabela.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 330));
                tabela.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                var dole = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 46, Padding = new Padding(6) };
                var btnOdustani = new Button { Text = "Odustani", DialogResult = DialogResult.Cancel, Width = 110, Height = 30 };
                var btnPrebaci = new Button { Text = "Prebaci", DialogResult = DialogResult.OK, Width = 110, Height = 30 };
                var lblStanje = new Label { AutoSize = true, ForeColor = Color.Firebrick, Padding = new Padding(0, 8, 12, 0) };
                dole.Controls.AddRange(new Control[] { btnOdustani, btnPrebaci, lblStanje });
                f.AcceptButton = btnPrebaci; f.CancelButton = btnOdustani;

                Action proveri = () =>
                {
                    int prazne = stanice.Sum(x => x.Item2.Prazne.Count);
                    btnPrebaci.Enabled = prazne == 0;
                    lblStanje.Text = prazne == 0 ? "" : "Izaberite stanicu (" + prazne + ") – do tada se ništa ne upisuje.";
                };
                var naslov = new Label { Text = "Stanice iz šifarnika dbo.Stanice (kao na formama Teretnica i JOBS) – proverite predlog i po potrebi izaberite drugu:", AutoSize = true, Font = new Font(vlasnik.Font, FontStyle.Bold) };
                tabela.Controls.Add(naslov, 0, 0); tabela.SetColumnSpan(naslov, 3);
                foreach (var x in stanice)
                {
                    var grupa = new Label { Text = x.Item1, AutoSize = true, Font = new Font(vlasnik.Font, FontStyle.Bold), Padding = new Padding(0, 10, 0, 2) };
                    tabela.Controls.Add(grupa); tabela.SetColumnSpan(grupa, 3);
                    foreach (IzborStanice iz in x.Item2.Svi)
                    {
                        var lbl = new Label { Text = iz.Natpis + (iz.Koristi.Length > 0 ? "\r\n→ " + iz.Koristi : "") + (iz.NazivPosla.Length > 0 ? "\r\nu poslu: " + iz.NazivPosla : "") + (iz.Obavezna ? "" : "\r\n(nije obavezna)"), AutoSize = true, MaximumSize = new Size(320, 0) };
                        var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems, Width = 320 };
                        cb.Items.AddRange(lista);
                        if (iz.ID.HasValue) { var sel = lista.FirstOrDefault(s => s.ID == iz.ID.Value); if (sel != null) cb.SelectedItem = sel; }
                        var izv = new Label { AutoSize = true, MaximumSize = new Size(400, 0) };
                        IzborStanice ovaj = iz;
                        Action osvezi = () =>
                        {
                            izv.Text = ovaj.ID.HasValue ? ovaj.IzvorTekst + ": " + ovaj.Obrazlozenje
                                : "NIJE IZABRANA – " + ovaj.Obrazlozenje + (ovaj.Kandidati.Count > 0 ? "; kandidati: " + string.Join(", ", ovaj.Kandidati.Take(6).Select(k => k.ID + " " + k.Naziv)) : "");
                            izv.ForeColor = !ovaj.ID.HasValue && ovaj.Obavezna ? Color.Firebrick : ovaj.Proveriti || !ovaj.ID.HasValue ? Color.DarkOrange : SystemColors.ControlText;
                            cb.BackColor = !ovaj.ID.HasValue && ovaj.Obavezna ? Color.MistyRose : ovaj.Proveriti || !ovaj.ID.HasValue ? Color.LemonChiffon : SystemColors.Window;
                        };
                        cb.SelectedIndexChanged += (s, e) =>
                        {
                            var izabrana = cb.SelectedItem as StavkaStanice;
                            if (izabrana == null) return;
                            ovaj.IzaberiRucno(izabrana.ID, izabrana.Opis);
                            osvezi(); proveri();
                        };
                        // otkucan tekst koji nije stanica iz liste se ne prihvata – vraća se izabrana stanica
                        cb.Validating += (s, e) =>
                        {
                            if (cb.SelectedItem is StavkaStanice) return;
                            string upisano = cb.Text.Trim();
                            var tacno = lista.FirstOrDefault(k => string.Equals(k.ToString(), upisano, StringComparison.CurrentCultureIgnoreCase));
                            if (tacno == null)
                            {
                                var poNazivu = lista.Where(k => string.Equals(k.Opis, upisano, StringComparison.CurrentCultureIgnoreCase)).Take(2).ToList();
                                if (poNazivu.Count == 1) tacno = poNazivu[0];
                            }
                            if (tacno != null) cb.SelectedItem = tacno;
                            else if (ovaj.ID.HasValue) cb.SelectedItem = lista.FirstOrDefault(k => k.ID == ovaj.ID.Value);
                            else cb.Text = "";
                        };
                        osvezi();
                        tabela.Controls.Add(lbl); tabela.Controls.Add(cb); tabela.Controls.Add(izv);
                    }
                }
                if (stanice.Count == 0)
                {
                    var nema = new Label { Text = "(nema stanica za izbor)", AutoSize = true };
                    tabela.Controls.Add(nema); tabela.SetColumnSpan(nema, 3);
                }
                f.Controls.Add(tabela); f.Controls.Add(txt); f.Controls.Add(dole);
                proveri();
                return f.ShowDialog(vlasnik) == DialogResult.OK && stanice.All(x => x.Item2.Prazne.Count == 0);
            }
        }
    }
}
