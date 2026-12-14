using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Forme
{
    // OP_066 na formi Turnusi (tab Generisanje):
    //  - potvrda današnje smene: desni klik na današnju ćeliju → „Potvrdi smenu“ / „Skini potvrdu“ (zajednički servis sa formom Osoblje,
    //    obaveštenje PotvrdaSmene.Promenjeno osvežava otvorene forme; pri aktiviranju prozora stanje se ponovo čita iz baze);
    //  - potvrđen dan je zaključan: jedina radnja je „Skini potvrdu“ (uz razlog);
    //  - promena današnjeg dana traži razlog (repo odbija bez njega – forma pita i ponavlja izmenu);
    //  - „kod kuće“: oznaka bloka (kom mesecu pripada), „Pomeri kod kuće na…“, prevlačenje bloka, kraj reda „kod kuće: dd.–dd.“.
    public partial class frmOPTurnusi
    {
        private DateTime poslednjeAktiviranjePlana = DateTime.MinValue;
        private bool cekaOsvezavanje;

        private void PostaviPotvrduTurnusa()
        {
            PotvrdaSmene.Promenjeno += PotvrdaPromenjenaTurnusi;
            FormClosed += (s, e) => PotvrdaSmene.Promenjeno -= PotvrdaPromenjenaTurnusi;
            Activated += (s, e) =>
            {
                if (!imaPlan || podaciGen == null || radiIzmena || EkranOP.UcitavaSe(this) || !planGen.Visible) return;
                if ((DateTime.Now - poslednjeAktiviranjePlana).TotalSeconds < 5) return;
                poslednjeAktiviranjePlana = DateTime.Now;
                var _ = OsveziPlan();
            };
        }

        // Obaveštenje servisa (može doći sa pozadinske niti): radnik sa prikazanog plana → osveži ćeliju (ceo prikaz stanice, jednim čitanjem).
        private void PotvrdaPromenjenaTurnusi(int deSifra, DateTime datum)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (IsDisposed || podaciGen == null || !podaciGen.Radnici.Any(r => r.DeSifra == deSifra)) return;
                    if (radiIzmena || EkranOP.UcitavaSe(this))
                    {
                        // Posle tekuće izmene prikaz se ionako osvežava; za svaki slučaj još jednom kad se završi.
                        if (cekaOsvezavanje) return;
                        cekaOsvezavanje = true;
                        var t = new Timer { Interval = 700 };
                        t.Tick += (s, e) =>
                        {
                            if (radiIzmena || EkranOP.UcitavaSe(this)) return;
                            t.Stop(); t.Dispose(); cekaOsvezavanje = false;
                            if (!IsDisposed) { var __ = OsveziPlan(); }
                        };
                        t.Start();
                        return;
                    }
                    var _ = OsveziPlan();
                }));
            }
            catch (InvalidOperationException) { }
        }

        // Upis u plan sa forme Turnusi: forma ide u istoriju; ako repo javi da promena današnjeg dana traži razlog – dijalog i ponovni upis.
        private async Task<bool> Upisi<T>(Func<T> radnja, Action<T> prikazi, string razlog = null)
        {
            string r = razlog;
            for (int pokusaj = 0; pokusaj < 3; pokusaj++)
            {
                bool trazi = false;
                T rez = default(T);
                Exception greska = null;
                UseWaitCursor = true;
                try { rez = await Task.Run(() => IzmenaPlana.U(PotvrdaSmene.FormaTurnusi, r, radnja)); }
                catch (RazlogPotrebanException) { trazi = true; }
                catch (Exception ex) { greska = ex; }
                finally { if (!IsDisposed && !EkranOP.UcitavaSe(this)) UseWaitCursor = false; }
                if (IsDisposed) return false;
                if (greska != null) { EkranOP.Greska(this, greska); return false; }
                if (!trazi) { ObavestenjePlana.Javi(null); prikazi(rez); return true; }
                r = DijalogRazloga.Pitaj(this, Font, "Razlog promene današnjeg dana",
                                         "Promena menja današnji dan (" + Danas.ToString("dd.MM.yyyy.") + "). Razlog je obavezan i upisuje se u istoriju:");
                if (r == null) return false;
            }
            return false;
        }

        // ---------- Desni klik: potvrda ----------

        private DanPlana DanCelije(CelijaPlana c)
        {
            return podaciGen == null || c == null ? null : podaciGen.Dani.FirstOrDefault(x => x.ID == c.PlanID);
        }

        // „Potvrdi smenu“ / „Skini potvrdu“ – samo za današnju ćeliju.
        private void DodajPotvrdu(ContextMenuStrip meni, RedPlanaTurnusa red, DateTime dan, CelijaPlana c)
        {
            if (dan.Date != Danas) return;
            if (c.Status == TurnusPlan.Potvrdjeno)
            {
                meni.Items.Add("Skini potvrdu…", null, (s, e) =>
                {
                    string razlog = DijalogRazloga.Pitaj(this, Font, "Skini potvrdu", "Skidanje potvrde današnje smene – " + red.Naziv + ".\nRazlog (obavezno):");
                    if (razlog == null) return;
                    int de = red.DeSifra;
                    var _ = Upisi(() => TurnusPlanRepo.SkiniPotvrdu(de, razlog, PotvrdaSmene.FormaTurnusi, Danas), d => { var __ = OsveziPlan(); });
                }).ToolTipText = "Status se vraća na planirano; razlog ide u istoriju. Isto se vidi na formi Osoblje (kolona „Potvrđena“).";
                return;
            }
            string zasto = PotvrdaSmene.ZastoNeMoze(DanCelije(c), Danas);
            var st = meni.Items.Add("Potvrdi smenu", null, (s, e) =>
            {
                int de = red.DeSifra;
                var _ = Upisi(() => TurnusPlanRepo.PotvrdiDanas(de, PotvrdaSmene.FormaTurnusi, Danas), d => { var __ = OsveziPlan(); });
            });
            st.Enabled = imaPlan && zasto == null;
            st.ToolTipText = zasto ?? "Potvrda današnje smene odmah u bazu; isto se vidi na formi Osoblje (kolona „Potvrđena“).";
        }

        // Potvrđen dan: sve stavke koje menjaju dan su sive (osim „Skini potvrdu“, napomene i istorije).
        private static void ZakljucajPotvrdjen(ContextMenuStrip meni, CelijaPlana c)
        {
            if (c == null || c.Status != TurnusPlan.Potvrdjeno) return;
            meni.ShowItemToolTips = true;
            foreach (ToolStripItem i in meni.Items)
            {
                var m = i as ToolStripMenuItem;
                if (m == null) continue;
                string t = m.Text ?? "";
                if (t.StartsWith("Skini potvrdu") || t.StartsWith("Napomena") || t.StartsWith("Istorija")) continue;
                m.Enabled = false;
                m.ToolTipText = PotvrdaSmene.PorukaZakljucano;
            }
        }

        // ---------- Kod kuće ----------

        private TurnusDef TurnusReda(RedPlanaTurnusa red, DateTime dan)
        {
            if (podaciGen == null) return null;
            RadnikTurnusa r = podaciGen.Radnici.FirstOrDefault(x => x.DeSifra == red.DeSifra);
            if (r == null) return null;
            TurnusDef t; GenerisanDan g; int dc;
            if (TurnusPlanRepo.PredlogDana(podaciGen, r, dan, out t, out g, out dc) && t != null) return t;
            if (r.TurnusID.HasValue && podaciGen.Turnusi.TryGetValue(r.TurnusID.Value, out t)) return t;
            return null;
        }

        // Desni klik → „Pomeri kod kuće na…“: dozvoljeni počeci u mesecu kliknutog dana (dan posle noćne, otključani dani, razmak od prethodnog bloka).
        private void DodajPomeriKodKuce(ContextMenuStrip meni, RedPlanaTurnusa red, DateTime dan, CelijaPlana c)
        {
            TurnusDef t = TurnusReda(red, dan);
            if (t == null || !t.JeKodKuce) return;
            SimulacijaKodKuce sim = null;
            if (podaciGen != null) podaciGen.KodKuce.TryGetValue(red.DeSifra, out sim);
            int mesec = KodKuce.Kljuc(dan);
            DateTime? sadasnji = PocetakBlokaUMesecu(red, dan);
            List<DateTime> dozvoljeni = new List<DateTime>();
            if (sim != null && sim.Dozvoljeni.ContainsKey(mesec)) dozvoljeni = sim.Dozvoljeni[mesec].Where(d => d != sadasnji).OrderBy(d => d).ToList();
            var glavni = new ToolStripMenuItem("Pomeri kod kuće na…") { ToolTipText = KodKuce.Objasnjenje };
            char uloga = UlogaIzmene;
            if (dozvoljeni.Contains(dan.Date))
                glavni.DropDownItems.Add("ovaj dan – " + dan.ToString("ddd dd.MM.", SrpskiPlan), null, (s, e) => { var _ = PomeriKodKuce(red, dan.Date, uloga); });
            foreach (DateTime d in dozvoljeni.Where(x => x != dan.Date).Take(31))
            {
                DateTime x = d;
                glavni.DropDownItems.Add(d.ToString("ddd dd.MM.", SrpskiPlan) + " (dan posle noćne)", null, (s, e) => { var _ = PomeriKodKuce(red, x, uloga); });
            }
            if (glavni.DropDownItems.Count == 0)
            {
                glavni.Enabled = false;
                glavni.ToolTipText = "U " + KodKuce.NazivMeseca(mesec).TrimEnd('.') + " nema drugog dozvoljenog početka (dan posle noćne, otključani dani, bar jedan ceo ciklus rada od prethodnog bloka).";
            }
            glavni.Enabled = glavni.Enabled && imaPlan && !radiIzmena;
            meni.Items.Add(glavni);
        }

        private async Task PomeriKodKuce(RedPlanaTurnusa red, DateTime dan, char uloga)
        {
            DateTime? stari = PocetakBlokaUMesecu(red, dan);
            if (!EkranOP.Potvrdi(this, red.Naziv + ": blok kod kuće za " + KodKuce.NazivMeseca(KodKuce.Kljuc(dan)).TrimEnd('.') +
                                       (stari.HasValue ? " sa " + stari.Value.ToString("dd.MM.") : "") + " → od " + dan.ToString("dd.MM.") + ". " +
                                       "Ostatak plana se preračunava od tog dana; ponovno generisanje čuva ovaj izbor. Nastaviti?"))
                return;
            int de = red.DeSifra;
            await IzvrsiIzmenu(() => TurnusPlanRepo.PomeriKodKuce(de, dan, false, uloga, Sada));
        }

        // Početak bloka kod kuće u mesecu dana (iz prikazanih ćelija).
        private DateTime? PocetakBlokaUMesecu(RedPlanaTurnusa red, DateTime dan)
        {
            int k = KodKuce.Kljuc(dan);
            foreach (var x in red.Dani.OrderBy(z => z.Key))
            {
                if (x.Value.KodKuce == null || KodKuce.Kljuc(x.Key) != k) continue;
                CelijaPlana pre = CelijaNa(red, x.Key.AddDays(-1));
                if (pre == null || pre.KodKuce == null) return x.Key;
            }
            return null;
        }

        // Prevlačenje dana bloka kod kuće u istom redu: ceo blok se pomera (početak + n dana).
        private bool PrevuceniBlok(RedPlanaTurnusa red, DateTime izDan, int n)
        {
            CelijaPlana c = CelijaNa(red, izDan);
            if (c == null || c.KodKuce == null) return false;
            DateTime pocetak = izDan;
            while (CelijaNa(red, pocetak.AddDays(-1)) != null && CelijaNa(red, pocetak.AddDays(-1)).KodKuce != null) pocetak = pocetak.AddDays(-1);
            DateTime novi = pocetak.AddDays(n);
            if (KodKuce.Kljuc(novi) != KodKuce.Kljuc(pocetak))
            {
                EkranOP.Poruka(this, "Blok kod kuće se pomera samo unutar meseca kome pripada (" + KodKuce.NazivMeseca(KodKuce.Kljuc(pocetak)).TrimEnd('.') + "). " +
                                     "Svaki mesec ima svoj blok.");
                return true;
            }
            var _ = PomeriKodKuce(red, novi, UlogaIzmene);
            return true;
        }

        // Blokovi kod kuće u stvarnom planu radnika: uzastopni dani bloka (stavka „jednom“ ili ručno „Kod kuće“) turnusa sa blokom.
        internal static List<BlokKodKuce> BlokoviPlana(TurnusDef t, IEnumerable<DanPlana> svi)
        {
            var l = new List<BlokKodKuce>();
            if (t == null || !t.JeKodKuce) return l;
            BlokKodKuce tek = null;
            foreach (DanPlana d in svi.OrderBy(x => x.Datum))
            {
                bool blok = d.TurnusID == t.ID && KodKuce.JeBlok(t.Osnovne, d.StavkaRB, d.Tip);
                if (blok && tek != null && tek.Pocetak.AddDays(tek.Dana) == d.Datum) { tek.Dana++; continue; }
                tek = null;
                if (blok) { tek = new BlokKodKuce { Pocetak = d.Datum, Dana = 1, Izvor = "plan" }; l.Add(tek); }
            }
            return l;
        }

        // Ćelije bloka: tooltip sa mesecom kome blok pripada.
        private static void OznaciKodKuce(RedPlanaTurnusa red, List<BlokKodKuce> blokovi)
        {
            foreach (BlokKodKuce b in blokovi)
                for (DateTime d = b.Pocetak; d <= b.Kraj; d = d.AddDays(1))
                {
                    CelijaPlana c;
                    if (red.Dani.TryGetValue(d, out c))
                        c.KodKuce = "Kod kuće " + b.Pocetak.ToString("dd.MM.") + "–" + b.Kraj.ToString("dd.MM.") + " – pripada mesecu " +
                                    KodKuce.NazivMeseca(b.KljucMeseca).TrimEnd('.') + " (" + b.Dana + " " + TurnusStavke.Mnozina(b.Dana, "dan", "dana", "dana") + ").\n" +
                                    KodKuce.Objasnjenje + "\nPrevuci blok ili desni klik „Pomeri kod kuće na…“ (samo na dan posle noćne, u istom mesecu).";
                }
        }

        // Kraj reda: blokovi koji počinju u mesecu ili u njega prelaze iz prethodnog.
        private static string KodKuceMeseca(List<BlokKodKuce> blokovi, DateTime mesec, out string opis)
        {
            DateTime kraj = mesec.AddMonths(1);
            var t = new List<string>();
            var o = new List<string>();
            foreach (BlokKodKuce b in blokovi.Where(b => b.Pocetak < kraj && b.Kraj >= mesec))
            {
                bool svoj = b.Pocetak >= mesec;
                t.Add(b.Pocetak.ToString("dd.") + "–" + b.Kraj.ToString("dd.MM.") + (svoj ? "" : "*"));
                o.Add("kod kuće " + b.Pocetak.ToString("dd.MM.") + "–" + b.Kraj.ToString("dd.MM.") + (svoj ? "" : " – blok prethodnog meseca (" + KodKuce.NazivMeseca(b.KljucMeseca).TrimEnd('.') + ")"));
            }
            opis = o.Count == 0 ? "kod kuće: nema bloka koji počinje u ovom mesecu" : string.Join("; ", o.ToArray());
            return t.Count == 0 ? "kod kuće: –" : "kod kuće: " + string.Join(", ", t.ToArray());
        }

        // Dijagram na tabu Pravila za turnus sa blokom kod kuće: isto pravilo kao generator (jedan blok po kalendarskom mesecu, posle noćne).
        private static List<RedGantograma> DijagramKodKuce(IList<PraviloDana> osnovne, DateTime prvi, DateTime kraj, int n)
        {
            var redovi = new List<RedGantograma>();
            for (int k = 1; k <= n; k++)
            {
                SimulacijaKodKuce sim = KodKuce.Primer(osnovne, prvi, kraj, k - 1, n);
                var l = new List<IntervalTurnusa>();
                IntervalTurnusa blok = null;
                foreach (var x in sim.Dani.Where(z => z.Key >= prvi && z.Key < kraj).OrderBy(z => z.Key))
                {
                    GenerisanDan g = x.Value.Gen;
                    if (g == null) continue;
                    if (x.Value.DanCiklusa < 0)
                    {
                        if (blok != null && blok.Do == x.Key) { blok.Do = x.Key.AddDays(1); continue; }
                        blok = new IntervalTurnusa { RB = g.StavkaRB, Tip = g.Tip, Naziv = "Kod kuće", Od = x.Key, Do = x.Key.AddDays(1), CeoDan = true };
                        BlokKodKuce b = sim.BlokNaDan(x.Key);
                        if (b != null) blok.Opis = KodKuce.Opis(b) + "\n" + KodKuce.Objasnjenje;
                        l.Add(blok);
                        continue;
                    }
                    blok = null;
                    if (g.Od.HasValue && g.Do.HasValue) l.Add(new IntervalTurnusa { RB = g.StavkaRB, Tip = g.Tip, Naziv = TurnusStavke.NazivTipa(g.Tip), Od = g.Od.Value, Do = g.Do.Value });
                    else l.Add(new IntervalTurnusa { RB = g.StavkaRB, Tip = g.Tip, Naziv = TurnusStavke.NazivTipa(g.Tip), Od = x.Key, Do = x.Key.AddDays(1), CeoDan = true });
                }
                string bl = string.Join(", ", sim.Blokovi.Where(b => b.Pocetak < kraj && b.Kraj >= prvi).Select(b => b.Pocetak.ToString("dd.") + "–" + b.Kraj.ToString("dd.MM.")).ToArray());
                redovi.Add(new RedGantograma
                {
                    Naziv = "Osoba " + k,
                    Desno = TurnusStavke.Sati(TurnusStavke.RadniSati(l, prvi, kraj)) + " h" + (bl.Length > 0 ? " · kući " + bl : ""),
                    Intervali = l
                });
            }
            return redovi;
        }
    }
}
