using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;
using MessageBox = Saobracaj.Lokalizacija.Poruka;

namespace Saobracaj.Planiranje.Forme
{
    // Tab Generisanje – ručna izmena predloga turnusa (KP-26-12-10-Turnusi izmena plana):
    //  - pomeranje smene: ◀ ▶, Ctrl+← / Ctrl+→, prevlačenje u istom redu; pitanje „od ovog dana nadalje“ / „samo ovaj dan“;
    //  - zamena između dva radnika: prevlačenje na ćeliju drugog radnika (isti dan: oba izbora; drugi dan: samo ovaj dan);
    //  - Ctrl+Z / Ctrl+Y i dugmad Poništi / Ponovi: više koraka, do zatvaranja forme (stanje pre izmene vraća TurnusPlanRepo.Ponisti);
    //  - posle izmene: ograničenja, broj smena i pokrivenost D / N se ponovo računaju (osvežavanje), a ručni dani koji se ne slažu
    //    sa novim turnusom se navode u poruci i ostaju označeni ljubičasto.
    public partial class frmOPTurnusi
    {
        // ---------- Prikaz ----------

        // Kraj levog dela reda: turnus i dan ciklusa na prvi dan koji se sme menjati (danas ili sutra); tooltip sa izmenama turnusa.
        private static void PostaviPoziciju(TurnusPlanRepo.PodaciPrikaza p, RadnikTurnusa r, RedPlanaTurnusa red, List<DanPlana> svi, DateTime sada)
        {
            DanPlana danas = svi.FirstOrDefault(d => d.Datum == sada.Date);
            DateTime prvi = TurnusPlan.PrviMenjiv(danas == null ? null : danas.Od, sada);
            TurnusDef t; GenerisanDan g; int dc;
            if (TurnusPlanRepo.PredlogDana(p, r, prvi, out t, out g, out dc))
            {
                red.Turnus = t.Naziv;
                red.Ciklus = t.Ciklus;
                red.Pomak = dc;
            }
            else red.Pomak = null;
            red.PomakMoze = red.Pomak.HasValue && p.DatumPocetka.HasValue;
            var opis = new List<string> { red.Naziv, (red.Turnus ?? "bez turnusa") + (red.Pomak.HasValue ? " · " + (prvi == sada.Date ? "danas" : "sutra") + " dan ciklusa " + (red.Pomak.Value + 1) + " od " + red.Ciklus : "") };
            List<PromenaPomaka> l;
            if (p.Promene.TryGetValue(r.DeSifra, out l) && l.Count > 0)
            {
                opis.Add("");
                opis.Add("Izmene turnusa (važi poslednja do dana):");
                foreach (PromenaPomaka x in l.OrderByDescending(z => z.OdDatuma).Take(10))
                {
                    TurnusDef tx;
                    p.Turnusi.TryGetValue(x.TurnusID, out tx);
                    opis.Add("od " + x.OdDatuma.ToString("dd.MM.yyyy.") + ": " + (tx == null ? "#" + x.TurnusID : tx.Naziv) + ", dan " + (x.Pomak + 1) +
                             (string.IsNullOrEmpty(x.Razlog) ? "" : " – " + x.Razlog) + " (" + TurnusPlan.NazivUloge(x.Uloga) + (x.Izmenio == null ? "" : ", " + x.Izmenio) + ")");
                }
            }
            else opis.Add("Prati predlog (bez izmena turnusa).");
            red.Opis = string.Join("\n", opis.ToArray());
        }

        private static string TekstPredloga(TurnusDef t, GenerisanDan g)
        {
            PraviloDana pd = t == null ? null : t.Stavke.FirstOrDefault(s => s.ID == g.PraviloDanID);
            return TurnusPlan.Tekst(g.Tip, pd == null ? g.Tip : pd.Tip, null, TurnusPlan.Planirano, g.Od, g.Do);
        }

        // Pokrivenost po danu: broj radnika sa dnevnom i noćnom smenom (planirana ili potvrđena, bez otkazanih).
        private static Dictionary<DateTime, int[]> Pokrivenost(List<RedPlanaTurnusa> redovi, TurnusPlanRepo.PodaciPrikaza p, DateTime od, DateTime doIskljucivo)
        {
            var d = new Dictionary<DateTime, int[]>();
            if (redovi.Count == 0) return d;
            var radnici = new HashSet<int>(redovi.Select(r => r.DeSifra));
            for (DateTime x = od; x < doIskljucivo; x = x.AddDays(1)) d[x] = new int[2];
            foreach (DanPlana x in p.Dani)
            {
                int[] dn;
                if (!radnici.Contains(x.DeSifra) || !x.JeSmena || x.Status == TurnusPlan.Otkazano || !d.TryGetValue(x.Datum, out dn)) continue;
                if (x.Tip == 'D') dn[0]++;
                else if (x.Tip == 'N') dn[1]++;
            }
            return d;
        }

        // ---------- Dugmad i tastatura ----------

        private CelijaPlana CelijaNa(RedPlanaTurnusa red, DateTime dan)
        {
            CelijaPlana c;
            return red != null && red.Dani.TryGetValue(dan.Date, out c) ? c : null;
        }

        private void AzurirajDugmadIzmene()
        {
            RedPlanaTurnusa red = planGen.IzabraniRed;
            CelijaPlana c = planGen.IzabranaCelija;
            bool moze = imaPlan && !radiIzmena && c != null && !c.Zakljucana;
            CelijaPlana pre = c == null ? null : CelijaNa(red, c.Datum.AddDays(-1));
            // Unazad se ne može na prošli ili zaključan dan.
            btnPomeriLevo.Enabled = moze && pre != null && !pre.Zakljucana;
            btnPomeriDesno.Enabled = moze;
            btnPonisti.Enabled = !radiIzmena && ponistiPlan.Count > 0;
            btnPonovi.Enabled = !radiIzmena && ponoviPlan.Count > 0;
        }

        private void PomeriIzabrano(int smer)
        {
            if (smer < 0 ? !btnPomeriLevo.Enabled : !btnPomeriDesno.Enabled) return;
            RedPlanaTurnusa red = planGen.IzabraniRed;
            DateTime? dan = planGen.IzabraniDan;
            if (red == null || !dan.HasValue) return;
            var _ = Pomeri(red, dan.Value, smer);
        }

        // ---------- Prevlačenje ----------

        // Tekst uz kursor za vreme prevlačenja (null = mesto nije dozvoljeno).
        private string OpisCilja(RedPlanaTurnusa izRed, DateTime izDan, RedPlanaTurnusa uRed, DateTime uDan)
        {
            if (izRed.DeSifra == uRed.DeSifra)
            {
                int n = (uDan - izDan).Days;
                return "Pomeri smenu " + (n > 0 ? "+" : "−") + Math.Abs(n) + " " + TurnusStavke.Mnozina(Math.Abs(n), "dan", "dana", "dana") +
                       " (" + izDan.ToString("dd.MM.") + " → " + uDan.ToString("dd.MM.") + ")";
            }
            if (izDan != uDan)
                return "Zamena: " + izRed.Naziv + " " + izDan.ToString("dd.MM.") + " ↔ " + uRed.Naziv + " " + uDan.ToString("dd.MM.") + "\n(samo ovaj dan)";
            string a, b;
            bool razliciti = RazlicitiTurnusi(izRed.DeSifra, uRed.DeSifra, izDan, out a, out b);
            return "Zamena sa " + uRed.Naziv + " (" + uDan.ToString("dd.MM.") + ")" + (razliciti ? "\nRazličiti turnusi: " + a + " / " + b : "");
        }

        // Zabrana cilja (OP_064): dan koji bi dobio smenu ne sme da bude odsustvo radnika – lekarski u delu dana ± 1 h, odsustvo iz evidencije
        // koje plan još nema (dan sa oznakom odbija kontrola sama) ili istek lekarskog. Proverava se i izvorni dan (zamena sadržaja).
        private string ZabranaCilja(RedPlanaTurnusa izRed, DateTime izDan, RedPlanaTurnusa uRed, DateTime uDan)
        {
            if (podaciGen == null) return null;
            DanPlana iz = podaciGen.Dani.FirstOrDefault(x => x.DeSifra == izRed.DeSifra && x.Datum == izDan.Date);
            DanPlana u = podaciGen.Dani.FirstOrDefault(x => x.DeSifra == uRed.DeSifra && x.Datum == uDan.Date);
            if (iz == null || u == null) return null;
            return ZabranaDana(uRed, uDan, iz, izDan) ?? ZabranaDana(izRed, izDan, u, uDan);
        }

        private string ZabranaDana(RedPlanaTurnusa red, DateTime dan, DanPlana sadrzaj, DateTime izDana)
        {
            if (!sadrzaj.ImaSmenu) return null;
            TimeSpan pomak = dan.Date - izDana.Date;
            List<OdsustvoRadnika> lo;
            podaciGen.Odsustva.TryGetValue(red.DeSifra, out lo);
            DateTime ist;
            DateTime? istek = podaciGen.IstekLekarskog.TryGetValue(red.DeSifra, out ist) ? ist : (DateTime?)null;
            string kod = TurnusPlan.Blokira(lo, istek, dan, sadrzaj.Od.Value + pomak, sadrzaj.Do.Value + pomak);
            if (kod == null) return null;
            return red.Naziv + " je " + dan.ToString("dd.MM.") + " odsutan (" + TurnusPlan.NazivOdsustva(kod) +
                   (kod == "LP" ? ": " + TurnusPlan.LekarskiUDeluDana(lo, dan) + ", smena " + sadrzaj.Tip + " bi se preklopila ± " + TurnusPlan.LekarskiRezervaSati + " h" : "") +
                   ") – smena ne može na taj dan.";
        }

        private bool RazlicitiTurnusi(int a, int b, DateTime dan, out string turnusA, out string turnusB)
        {
            turnusA = turnusB = "?";
            if (podaciGen == null) return false;
            RadnikTurnusa ra = podaciGen.Radnici.FirstOrDefault(x => x.DeSifra == a), rb = podaciGen.Radnici.FirstOrDefault(x => x.DeSifra == b);
            TurnusDef ta = null, tb = null; GenerisanDan g; int dc;
            if (ra != null) TurnusPlanRepo.PredlogDana(podaciGen, ra, dan, out ta, out g, out dc);
            if (rb != null) TurnusPlanRepo.PredlogDana(podaciGen, rb, dan, out tb, out g, out dc);
            if (ta != null) turnusA = ta.Naziv;
            if (tb != null) turnusB = tb.Naziv;
            return ta != null && tb != null && ta.ID != tb.ID;
        }

        private async Task Prevuceno(RedPlanaTurnusa izRed, DateTime izDan, RedPlanaTurnusa uRed, DateTime uDan)
        {
            // OP_066: prevučen dan bloka kod kuće pomera ceo blok (samo u istom mesecu, na dan posle noćne).
            if (izRed.DeSifra == uRed.DeSifra && PrevuceniBlok(izRed, izDan, (uDan - izDan).Days)) return;
            if (izRed.DeSifra == uRed.DeSifra) await Pomeri(izRed, izDan, (uDan - izDan).Days);
            else await Zameni(izRed, izDan, uRed, uDan);
        }

        // ---------- Pomeranje i zamena ----------

        private async Task Pomeri(RedPlanaTurnusa red, DateTime dan, int n)
        {
            if (n == 0 || radiIzmena) return;
            CelijaPlana c = CelijaNa(red, dan);
            if (c == null || c.Zakljucana) { EkranOP.Poruka(this, "Dan " + dan.ToString("dd.MM.") + " je zaključan ili nema plan."); return; }
            DateTime cilj = dan.AddDays(n);
            string smer = (n > 0 ? "+" : "−") + Math.Abs(n) + " " + TurnusStavke.Mnozina(Math.Abs(n), "dan", "dana", "dana");
            CelijaPlana cc = CelijaNa(red, cilj);
            bool samoMoze = cc != null && !cc.Zakljucana && cc.Status == TurnusPlan.Planirano && c.Status == TurnusPlan.Planirano;
            DateTime x = n > 0 ? dan : cilj;
            CelijaPlana cx = CelijaNa(red, x);
            bool odMoze = cx == null ? x > Danas : !cx.Zakljucana;
            Obim o;
            char uloga = UlogaIzmene;
            if (obimPomeranja.HasValue && (obimPomeranja.Value == Obim.OdOvogDana ? odMoze : samoMoze)) o = obimPomeranja.Value;
            else
            {
                bool zapamti;
                o = PitajObim("Pomeranje smene",
                    red.Naziv + ": smena " + dan.ToString("ddd dd.MM.", SrpskiPlan) + " (" + c.Tekst + ") → " + cilj.ToString("ddd dd.MM.", SrpskiPlan) + " (" + smer + ").",
                    "Pomeri turnus od ovog dana nadalje (podrazumevano): ceo turnus od " + x.ToString("dd.MM.") + " se pomera za " + smer + "; naredni dani i dopuna narednih meseci prate novu poziciju.",
                    odMoze,
                    "Samo ovaj dan: " + dan.ToString("dd.MM.") + " i " + cilj.ToString("dd.MM.") + " zamenjuju sadržaj" + (cc == null ? "" : " (" + c.Tekst + " ↔ " + cc.Tekst + ")") + "; ostatak turnusa ostaje.",
                    samoMoze, null, ref uloga, out zapamti);
                if (o == Obim.Odustao) return;
                if (zapamti) obimPomeranja = o;
            }
            bool od = o == Obim.OdOvogDana;
            await IzvrsiIzmenu(() => TurnusPlanRepo.PomeriSmenu(red.DeSifra, dan, n, od, uloga, Sada));
        }

        private async Task Zameni(RedPlanaTurnusa a, DateTime da, RedPlanaTurnusa b, DateTime db)
        {
            if (radiIzmena) return;
            CelijaPlana ca = CelijaNa(a, da), cb = CelijaNa(b, db);
            if (ca == null || cb == null || ca.Zakljucana || cb.Zakljucana) { EkranOP.Poruka(this, "Oba dana moraju biti otključana i imati plan."); return; }
            bool istiDan = da == db;
            string ta, tb;
            bool razliciti = RazlicitiTurnusi(a.DeSifra, b.DeSifra, da, out ta, out tb) && istiDan;
            string upozorenje = razliciti
                ? "Različiti turnusi: " + a.Naziv + " – " + ta + ", " + b.Naziv + " – " + tb + ". „Od ovog dana nadalje“ menja i turnuse od " + da.ToString("dd.MM.") + "."
                : null;
            Obim o;
            char uloga = UlogaIzmene;
            if (obimZamene.HasValue && (istiDan || obimZamene.Value == Obim.SamoOvajDan))
            {
                o = obimZamene.Value;
                if (o == Obim.OdOvogDana && razliciti && !EkranOP.Potvrdi(this, upozorenje + "\n\nNastaviti zamenu od ovog dana nadalje?")) return;
            }
            else
            {
                bool zapamti;
                o = PitajObim("Zamena smena",
                    istiDan ? a.Naziv + " (" + ca.Tekst + ") ↔ " + b.Naziv + " (" + cb.Tekst + "), " + da.ToString("ddd dd.MM.", SrpskiPlan) + "."
                            : a.Naziv + " " + da.ToString("ddd dd.MM.", SrpskiPlan) + " (" + ca.Tekst + ") ↔ " + b.Naziv + " " + db.ToString("ddd dd.MM.", SrpskiPlan) + " (" + cb.Tekst + ").",
                    "Od ovog dana nadalje: " + a.Naziv + " i " + b.Naziv + " zamenjuju poziciju u ciklusu od " + da.ToString("dd.MM.") + (razliciti ? " (i turnuse)" : "") + ".",
                    istiDan,
                    "Samo ovaj dan: zamena sadržaja " + (istiDan ? "tog dana" : "ta dva dana") + "; ostatak oba turnusa ostaje.",
                    true, upozorenje, ref uloga, out zapamti);
                if (o == Obim.Odustao) return;
                if (zapamti) obimZamene = o;
            }
            bool od = o == Obim.OdOvogDana;
            await IzvrsiIzmenu(() => TurnusPlanRepo.Zameni(a.DeSifra, da, b.DeSifra, db, od, uloga, Sada));
        }

        // Pitanje posle pomeranja / zamene: dva izbora (nedozvoljen je siv), ko traži promenu i „Ne pitaj ponovo u ovoj sesiji“.
        private Obim PitajObim(string naslov, string opis, string odTekst, bool odMoze, string samoTekst, bool samoMoze, string upozorenje, ref char uloga, out bool zapamti)
        {
            zapamti = false;
            if (!odMoze && !samoMoze) { EkranOP.Poruka(this, opis + "\n\nNijedna izmena nije moguća (zaključan dan, potvrđen ili otkazan dan, ili dan bez plana)."); return Obim.Odustao; }
            int w = Theme.Dp(520);
            using (var f = new Form { Text = naslov, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false,
                                      ShowInTaskbar = false, Font = Font, AutoScaleMode = AutoScaleMode.None })
            {
                int y = Theme.Dp(12), x = Theme.Dp(12);
                Func<Control, Control> dodaj = k => { k.Left = x; k.Top = y; f.Controls.Add(k); y = k.Bottom + Theme.Dp(8); return k; };
                dodaj(new Label { Text = opis, AutoSize = false, Width = w - 2 * x, Height = Theme.Dp(36), Font = new Font(Font, FontStyle.Bold) });
                var rbOd = (RadioButton)dodaj(new RadioButton { Text = odTekst, AutoSize = false, Width = w - 2 * x, Height = Theme.Dp(40), Enabled = odMoze, Checked = odMoze, TextAlign = ContentAlignment.TopLeft, CheckAlign = ContentAlignment.TopLeft });
                var rbSamo = (RadioButton)dodaj(new RadioButton { Text = samoTekst, AutoSize = false, Width = w - 2 * x, Height = Theme.Dp(40), Enabled = samoMoze, Checked = !odMoze, TextAlign = ContentAlignment.TopLeft, CheckAlign = ContentAlignment.TopLeft });
                if (!odMoze) rbOd.Text += " – nije moguće za ovaj izbor.";
                if (upozorenje != null) dodaj(new Label { Text = upozorenje, AutoSize = false, Width = w - 2 * x, Height = Theme.Dp(36), ForeColor = ColorTranslator.FromHtml("#B35C00") });
                var chkRadnik = (CheckBox)dodaj(new CheckBox { Text = "Promenu je tražio radnik (inače planer)", AutoSize = true, Checked = uloga == TurnusPlan.UlogaRadnik });
                var chkZapamti = (CheckBox)dodaj(new CheckBox { Text = "Ne pitaj ponovo u ovoj sesiji (izbor važi do zatvaranja forme)", AutoSize = true });
                var ok = new Button { Text = "U redu", DialogResult = DialogResult.OK, Width = Theme.Dp(90), Height = Theme.Dp(28), Top = y + Theme.Dp(4), Left = w - x - Theme.Dp(190) };
                var ne = new Button { Text = "Odustani", DialogResult = DialogResult.Cancel, Width = Theme.Dp(90), Height = Theme.Dp(28), Top = y + Theme.Dp(4), Left = w - x - Theme.Dp(90) };
                f.Controls.Add(ok);
                f.Controls.Add(ne);
                f.AcceptButton = ok;
                f.CancelButton = ne;
                f.ClientSize = new Size(w, ok.Bottom + Theme.Dp(12));
                if (f.ShowDialog(this) != DialogResult.OK) return Obim.Odustao;
                uloga = chkRadnik.Checked ? TurnusPlan.UlogaRadnik : TurnusPlan.UlogaPlaner;
                zapamti = chkZapamti.Checked;
                return rbOd.Checked ? Obim.OdOvogDana : Obim.SamoOvajDan;
            }
        }

        // Upis izmene: stanje pre ide na stek za poništavanje, prikaz se osvežava (ograničenja, broj smena, pokrivenost),
        // a ručni dani koji se ne slažu sa novim turnusom se navode.
        private async Task IzvrsiIzmenu(Func<RezultatIzmenePlana> radnja)
        {
            if (radiIzmena) return;
            radiIzmena = true;
            AzurirajDugmadIzmene();
            RezultatIzmenePlana r = null;
            try { await Upisi(radnja, x => r = x); }
            finally { radiIzmena = false; }
            if (r != null)
            {
                ponistiPlan.Push(r.Pre);
                ponoviPlan.Clear();
                lblIzmena.Text = "Poslednja izmena: " + r.Opis + (r.Preracunato > 0 ? " · preračunato dana: " + r.Preracunato : "") + " · Ctrl+Z poništava (" + ponistiPlan.Count + ").";
            }
            AzurirajDugmadIzmene();
            await OsveziPlan();
            if (r == null) return;
            var poruka = new List<string>();
            if (r.Neslaganja.Count > 0)
            {
                poruka.Add("Ručno menjani, potvrđeni ili otkazani dani ostaju, ali se ne slažu sa novim turnusom (označeni ljubičasto):");
                poruka.AddRange(r.Neslaganja.Take(15).Select(x => "• " + x));
                if (r.Neslaganja.Count > 15) poruka.Add("… i još " + (r.Neslaganja.Count - 15));
            }
            if (r.SmenaPreskoceno > 0) poruka.Add("Smene: " + r.SmenaPreskoceno + " dan(a) preskočeno – tog dana postoji ručna smena (RUCNO), ona ostaje.");
            if (poruka.Count > 0) EkranOP.Poruka(this, r.Opis + ".\n\n" + string.Join("\n", poruka.ToArray()));
        }

        // Ctrl+Z (iz ponisti u ponovi) i Ctrl+Y (obrnuto).
        private async Task VratiIzmenu(Stack<StanjePlana> iz, Stack<StanjePlana> u)
        {
            if (radiIzmena) return;
            bool ponistavanje = iz == ponistiPlan;
            if (iz.Count == 0) { lblIzmena.Text = "Nema izmene za " + (ponistavanje ? "poništavanje." : "ponavljanje."); return; }
            StanjePlana s = iz.Pop();
            char uloga = UlogaIzmene;
            StanjePlana suprotno = null;
            radiIzmena = true;
            AzurirajDugmadIzmene();
            try { await Upisi(() => TurnusPlanRepo.Ponisti(s, uloga, Sada), x => suprotno = x); }
            finally { radiIzmena = false; }
            if (suprotno != null)
            {
                u.Push(suprotno);
                lblIzmena.Text = (ponistavanje ? "Poništeno: " : "Ponovljeno: ") + s.Opis + " · za poništavanje još " + ponistiPlan.Count + ", za ponavljanje " + ponoviPlan.Count + ".";
            }
            AzurirajDugmadIzmene();
            await OsveziPlan();
        }

        // Desni klik: „Vrati na predlog od ovog dana“ – uklanja izmenu turnusa radnika na taj dan (ili sve od tog dana, uz potvrdu).
        private void DodajVratiNaPredlog(ContextMenuStrip meni, RedPlanaTurnusa red, DateTime dan, CelijaPlana c)
        {
            List<PromenaPomaka> l = null;
            if (podaciGen != null) podaciGen.Promene.TryGetValue(red.DeSifra, out l);
            l = l ?? new List<PromenaPomaka>();
            PromenaPomaka naDan = l.FirstOrDefault(p => p.OdDatuma == dan.Date);
            int posle = l.Count(p => p.OdDatuma > dan.Date);
            var st = (ToolStripMenuItem)meni.Items.Add("Vrati na predlog od ovog dana…", null, (s, e) =>
            {
                bool sve;
                if (naDan != null && posle == 0)
                {
                    if (!EkranOP.Potvrdi(this, red.Naziv + ": ukloniti izmenu turnusa od " + dan.ToString("dd.MM.") + " (" + naDan.Razlog + ")? Dani generatora od tog dana se preračunavaju; ručne izmene ostaju.")) return;
                    sve = false;
                }
                else if (naDan == null)
                {
                    if (!EkranOP.Potvrdi(this, red.Naziv + ": na " + dan.ToString("dd.MM.") + " nema izmene, ali posle tog dana ih ima " + posle + ". Ukloniti sve izmene od " + dan.ToString("dd.MM.") + "?")) return;
                    sve = true;
                }
                else
                {
                    DialogResult d = MessageBox.Show(this, red.Naziv + ": ukloniti sve izmene turnusa od " + dan.ToString("dd.MM.") + " (" + (posle + 1) + ")?\n\nDa – sve od ovog dana\nNe – samo izmenu od " + dan.ToString("dd.MM.") + "\nOtkaži – ništa",
                                                     Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                    if (d == DialogResult.Cancel) return;
                    sve = d == DialogResult.Yes;
                }
                char uloga = UlogaIzmene;
                var _ = IzvrsiIzmenu(() => TurnusPlanRepo.VratiNaPredlog(red.DeSifra, dan, sve, uloga, Sada));
            });
            st.Enabled = c != null && !c.Zakljucana && !radiIzmena && (naDan != null || posle > 0);
            st.ToolTipText = naDan != null ? "Izmena od ovog dana: " + naDan.Razlog : posle > 0 ? "Izmena posle ovog dana: " + posle : "Od ovog dana nema izmene turnusa.";
        }

        // ---------- Promena tipa dana (OP_065) ----------

        private static int RedTipa(char t) { return "DNISKO".IndexOf(t) < 0 ? 9 : "DNISKO".IndexOf(t); }

        // Desni klik → „Promeni u →“: sva aktivna pravila dana; pravilo „dan ili noć“ odmah traži dnevnu / noćnu; zatim „traži planer / radnik“.
        // Važi za sve izabrane dane radnika (Ctrl / Shift + klik). Ručni dan (Status P, uloga P / R) generator, dopuna, pomeranje i odsustva ne prepisuju.
        private void DodajPromeniU(ContextMenuStrip meni, RedPlanaTurnusa red, DateTime dan, CelijaPlana c)
        {
            List<DateTime> dani = planGen.IzabraniRed == red ? planGen.IzabraniDani : new List<DateTime>();
            if (!dani.Contains(dan)) dani = new List<DateTime> { dan };
            List<CelijaPlana> celije = dani.Select(d => CelijaNa(red, d)).Where(x => x != null).ToList();
            bool moze = imaPlan && !radiIzmena && podaciGen != null && podaciGen.Pravila.Count > 0 && celije.Count == dani.Count && celije.All(x => !x.Zakljucana);
            var glavni = new ToolStripMenuItem(dani.Count > 1 ? "Promeni u → (" + dani.Count + " dana: " + dani[0].ToString("dd.MM.") + "–" + dani[dani.Count - 1].ToString("dd.MM.") + ")" : "Promeni u →");
            glavni.Enabled = moze;
            if (!moze) glavni.ToolTipText = "Prošao ili zaključan dan (ili dan bez plana) u izboru.";
            int trenutno = dani.Count == 1 ? PlanPravilo(c) : 0;
            if (moze)
                foreach (PraviloDana p in podaciGen.Pravila.Values.Where(x => x.Aktivan).OrderBy(x => RedTipa(x.Tip)).ThenBy(x => x.Naziv, StringComparer.Create(SrpskiPlan, true)))
                {
                    PraviloDana pr = p;
                    string opis = TurnusStavke.NazivTipa(p.Tip) + (p.BrojDana > 1 ? ", " + p.BrojDana + " dana" : "") +
                                  (p.SaVremenom ? ", " + p.Pocetak.Value.ToString(@"hh\:mm") + " · " + p.TrajanjeH.Value.ToString("0.#") + " h" : "");
                    var st = new ToolStripMenuItem(p.Naziv + "  (" + opis + ")") { Checked = p.ID == trenutno };
                    if (p.Izbor)
                        foreach (char tip in new[] { 'D', 'N' })
                        {
                            char ab = TurnusPlan.OznakaZaTip(p, tip);
                            var v = new ToolStripMenuItem(tip == 'D' ? "Dnevna" : "Noćna") { Enabled = ab != '\0' };
                            DodajUloge(v, red, dani, pr, ab == '\0' ? (char?)null : ab);
                            st.DropDownItems.Add(v);
                        }
                    else DodajUloge(st, red, dani, pr, null);
                    glavni.DropDownItems.Add(st);
                }
            meni.Items.Add(glavni);
        }

        private void DodajUloge(ToolStripMenuItem st, RedPlanaTurnusa red, List<DateTime> dani, PraviloDana p, char? varijanta)
        {
            foreach (char u in new[] { TurnusPlan.UlogaPlaner, TurnusPlan.UlogaRadnik })
            {
                char uloga = u;
                st.DropDownItems.Add(u == TurnusPlan.UlogaPlaner ? "traži planer" : "traži radnik", null, (s, e) => { var _ = PromeniTipDana(red, dani, p, varijanta, uloga); });
            }
        }

        private async Task PromeniTipDana(RedPlanaTurnusa red, List<DateTime> dani, PraviloDana p, char? varijanta, char uloga)
        {
            if (radiIzmena || dani.Count == 0) return;
            List<DateTime> lista = dani.OrderBy(d => d).ToList();
            bool uzastopni = lista.Where((d, i) => i > 0 && d != lista[i - 1].AddDays(1)).Count() == 0;
            bool blok = p.BrojDana > 1 && lista.Count > 1 && uzastopni;
            // Pravilo od više dana na jednom danu: samo taj dan ili BrojDana dana od njega (uz spisak dana koji se prepisuju).
            if (p.BrojDana > 1 && lista.Count == 1)
            {
                var niz = new List<DateTime>();
                for (int i = 0; i < p.BrojDana; i++)
                {
                    CelijaPlana cc = CelijaNa(red, lista[0].AddDays(i));
                    if (cc == null || cc.Zakljucana) break;
                    niz.Add(lista[0].AddDays(i));
                }
                if (niz.Count > 1)
                {
                    string prepisuje = string.Join("\n", niz.Skip(1).Take(14).Select(d => "• " + d.ToString("ddd dd.MM.", SrpskiPlan) + ": " + CelijaNa(red, d).Tekst +
                                                                                       (CelijaNa(red, d).Rucno ? " (ručno)" : "")).ToArray()) +
                                       (niz.Count > 15 ? "\n… i još " + (niz.Count - 15) : "");
                    DialogResult odg = MessageBox.Show(this,
                        red.Naziv + ": „" + p.Naziv + "“ traje " + p.BrojDana + " dana.\n\n" +
                        "Da – " + niz.Count + " dana, " + niz[0].ToString("dd.MM.") + "–" + niz[niz.Count - 1].ToString("dd.MM.") +
                        (niz.Count < p.BrojDana ? " (plan / otključani dani idu samo do " + niz[niz.Count - 1].ToString("dd.MM.") + ")" : "") + "; prepisuju se:\n" + prepisuje + "\n\n" +
                        "Ne – samo " + lista[0].ToString("dd.MM.") + "\nOtkaži – ništa", Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                    if (odg == DialogResult.Cancel) return;
                    if (odg == DialogResult.Yes) { lista = niz; blok = true; }
                }
            }
            string napomena = Unos("Promena dana – " + red.Naziv, "Napomena (nije obavezna; prazno = postojeća ostaje):", null);
            if (napomena == null) return;
            planGen.Focus();
            await IzvrsiIzmenu(() => TurnusPlanRepo.PromeniTip(red.DeSifra, lista, p.ID, varijanta, blok, uloga, napomena, Sada));
        }

        // „Osveži odsustva“ (OP_065): oznake odsustva u planu prema evidenciji (odobreni zahtevi, kadrovska, ručna odsustva); ručni dani se samo navode.
        private async Task OsveziOdsustva()
        {
            if (radiIzmena || !imaPlan) return;
            var st = cmbStanicaPlana.SelectedItem as StanicaTurnusa;
            int? stanica = st == null ? (int?)null : st.Kljuc;
            TurnusPlanRepo.RezultatUskladjivanja r = null;
            await EkranOP.Ucitaj(this, () => TurnusPlanRepo.UskladiOdsustva(Sada, stanica), x => r = x);
            if (r == null) return;
            if (r.Promenjeno.Count > 0) { ponistiPlan.Clear(); ponoviPlan.Clear(); AzurirajDugmadIzmene(); ObavestenjePlana.Javi(null); }
            await OsveziPlan();
            EkranOP.Poruka(this, (st == null ? "" : st.Naziv + ": ") + r.Opis);
        }
    }
}
