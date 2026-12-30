using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Drawing.Printing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.TmpPlan;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Prikaz plana: tekst, lokomotive, poslovi sa taskovima, problemi, štampa. Izbor na jednom mestu označava isto na ostalima.
    public partial class frmTmpJobsPlan
    {
        // Red u spisku poslova: posao (RB prazan) ili njegov task.
        private sealed class RedPosla
        {
            internal string Prevoz;
            internal int? RB;
            internal int? Lok;
        }

        private static readonly Color BojaStoji = ColorTranslator.FromHtml("#B26A00");
        private readonly HashSet<string> razvijeni = new HashSet<string>();
        private int? izabranRB, izabranaLok;
        private string izabranPrevoz;
        private bool biranje;
        private int? prikazanJob;
        private Dictionary<int, int> redniLok = new Dictionary<int, int>();

        private ZadatakPlana IzabranZadatak { get { return plan == null ? null : plan.Zadatak(izabranRB); } }
        private PrevozPosla IzabranPrevoz { get { return ulaz == null || izabranPrevoz == null ? null : ulaz.Prevozi.FirstOrDefault(x => x.Kljuc == izabranPrevoz); } }
        private UredjivacReda[] Kartice { get { return izvor == IzvorPlana.Cim ? karticePosla : karticeNajave; } }
        private int? IzabranJob { get { return izabranPrevoz == null ? (int?)null : int.Parse(izabranPrevoz.Split('/')[0].Split(':').Last()); } }
        private int RedniLok(int id) { int n; return redniLok.TryGetValue(id, out n) ? n : id; }
        private string Trazi { get { return txtTrazi.Text.Trim(); } }

        private void Zauzeto(bool da, string sta, bool mozePrekid)
        {
            UseWaitCursor = da;
            trakaNapretka.Visible = da;
            btnPrekini.Visible = da && mozePrekid;
            if (da)
            {
                trakaNapretka.Style = ProgressBarStyle.Marquee;
                lblStanje.Text = sta;
            }
            OsveziDugmad();
        }

        private void OsveziDugmad()
        {
            bool nacrt = !zauzeto && plan != null && !plan.Potvrdjen;
            btnNapravi.Enabled = btnUporedi.Enabled = cboVerzija.Enabled = trakaIzvora.Enabled = !zauzeto;
            // Plan iz teksta: poslovi i period su iz teksta.
            numDana.Enabled = !zauzeto && izvor != IzvorPlana.Operatika;
            cboPeriod.Enabled = ulaz != null && (!zauzeto || racun) && izvor != IzvorPlana.Operatika;
            btnPreracunaj.Enabled = btnPotvrdi.Enabled = nacrt;
            btnPonisti.Enabled = nacrt && ponisti.Count > 0;
            savet.SetToolTip(btnPonisti, ponisti.Count == 0 ? null : "Poništi: " + ponisti.Last.Value.Opis);
            foreach (Button b in dugmadIzmena) b.Enabled = nacrt;
            ZadatakPlana z = IzabranZadatak;
            PrevozPosla x = IzabranPrevoz;
            btnZakljucaj.Text = z != null && z.Zakljucan ? "Otključaj" : "Zaključaj";
            btnIzostavi.Text = x != null && ulaz.Izuzet(x) ? "Vrati u plan" : "Izostavi posao";
            OsveziDugmadPrevoza();
        }

        private void Prikazi(PlanTmp p)
        {
            plan = p;
            trakaTelegrama.Visible = false;
            { var _ = ProveriTelegrame(); }
            if (p != null) PostaviPeriod(Math.Round(p.PeriodH));
            if (p != null) redniLok = p.Lokomotive.OrderBy(l => l.Oznaka, StringComparer.Ordinal).Select((l, i) => new { l.ID, i }).ToDictionary(x => x.ID, x => x.i);
            if (IzabranZadatak == null) izabranRB = null;
            PrikaziLokomotive();
            PrikaziTekst();
            PrikaziOriginal();
            PrikaziPoslove();
            PrikaziProbleme();
            PrikaziPrevoz();
            OsveziGrafiku();
            PrikaziStanje();
            OsveziDugmad();
            PosaljiGrafickom();
        }

        private void PrikaziStanje()
        {
            if (plan == null) { lblStanje.Text = ulaz == null ? "" : "Poslova: " + ulaz.Prevozi.Count + ". Plan nije napravljen – kliknuti „" + btnNapravi.Text + "“."; PrikaziZbir(); return; }
            MerePlana m = plan.Mere;
            PrikaziZbir();
            lblStanje.Text = (plan.Izvor == IzvorPlana.Cim ? "" : IzvorPlana.Naziv(plan.Izvor) + " ") + "v" + plan.Verzija + " " + (plan.Potvrdjen ? "potvrdio " + plan.Potvrdio + " " + plan.Potvrdjeno.Value.ToString("dd.MM. HH:mm") : "nacrt, " + plan.Kreirao) + " · " + plan.Od.ToString("dd.MM. HH:mm") + " – " + plan.Do.ToString("dd.MM. HH:mm")
                + " · isplanirano " + m.Isplanirano + " od " + m.Prevoza + ", čeka mašinovođu " + m.CekaMasinovodju + ", nije u planu " + Math.Max(0, m.Prevoza - m.Isplanirano - m.CekaMasinovodju) + " · smena posade " + m.Smenjivanja + " · reži " + m.ReziKm.ToString("N0") + " km, vozovi " + m.VozKm.ToString("N0") + " km · kašnjenje " + m.KasnjenjeH.ToString("N0") + " h · lokomotiva " + m.Lokomotiva
                + " · nepopunjenih mesta " + m.Nepopunjeno + " · račun " + m.RacunS.ToString("0") + " s";
            savet.SetToolTip(lblStanje, lblStanje.Text + (ulaz.Napomene.Count > 0 ? "\n" + string.Join("\n", ulaz.Napomene) : ""));
        }

        // Uz „Plan iz najave“: koliko najava ulazi u račun, a koliko ne i zašto. Uz „Plan-Operatika“: koliko je zadataka iz teksta pokriveno.
        private void PrikaziZbir()
        {
            lblZbir.Text = izvor == IzvorPlana.Operatika && plan != null && plan.Operatika != null ? TmpRasporedTeksta.Zbir(plan).Opis() : izvor == IzvorPlana.Najava && ulaz != null && ulaz.Zbir != null ? ulaz.Zbir.Opis() : "";
            savet.SetToolTip(lblZbir, lblZbir.Text);
        }

        // ---------- lokomotive ----------

        private void PrikaziLokomotive()
        {
            biranje = true;
            tabLok.Rows.Clear();
            if (ulaz != null)
                foreach (LokomotivaPlana l in ulaz.Lokomotive.OrderBy(x => x.Iskljucena).ThenBy(x => x.Oznaka, StringComparer.Ordinal))
                {
                    DataGridViewRow r = tabLok.Rows[tabLok.Rows.Add(l.Oznaka, l.Serija == null ? "" : l.Serija.Oznaka, l.Serija == null ? "" : l.Serija.Elektro ? "E" : "D", Naziv(l.StanicaID),
                        l.Iskljucena ? l.Razlog : l.IzvorPozicije == "GPS" ? "GPS " + (l.VremePozicije.HasValue ? l.VremePozicije.Value.ToString("dd.MM. HH:mm") : "") : l.IzvorPozicije == "RUCNO" ? "ručno" : l.IzvorPozicije == "TRENUTNA" ? "šifarnik" : l.IzvorPozicije == "MATICNA" ? "matična" : "nepoznato", l.UPlanu)];
                    r.Tag = l.ID;
                    r.Cells["Lok"].Style.ForeColor = r.Cells["Lok"].Style.SelectionForeColor = BojeLokomotiva.Boja(RedniLok(l.ID));
                    r.Cells["Lok"].Style.Font = Theme.Tekstualni(9f, true);
                    LokomotivaPlana up = plan == null ? null : plan.Lok(l.ID);
                    string opis = l.Oznaka + ": " + l.OpisPozicije() + (l.UPlanu ? "" : "\nNije u planu: " + l.Razlog) + (l.Upozorenje == null ? "" : "\n" + l.Upozorenje)
                        + (up != null && up.StanicaID != l.StanicaID ? "\nNa početku plana: " + (up.StanicaID.HasValue ? Naziv(up.StanicaID) : "nepoznato") : "");
                    foreach (DataGridViewCell c in r.Cells) c.ToolTipText = opis;
                    if (!l.UPlanu) r.DefaultCellStyle.ForeColor = Theme.TekstSporedni;
                    if (l.Iskljucena)
                    {
                        r.DefaultCellStyle.BackColor = Theme.Pozadina2;
                        r.Cells["Lok"].Style.ForeColor = r.Cells["Lok"].Style.SelectionForeColor = Theme.TekstSporedni;
                    }
                    else if (l.Upozorenje != null || !l.UPlanu) r.Cells["Izvor"].Style.BackColor = PregledTekstaPlana.PodlogaUpozorenja;
                    if (izabranaLok == l.ID) tabLok.CurrentCell = r.Cells["Lok"];
                }
            if (!izabranaLok.HasValue) tabLok.ClearSelection();
            biranje = false;
        }

        // ---------- tekst ----------

        private TmpTekst Tekst(bool vremena, bool osoblje)
        {
            return new TmpTekst(plan, x => Naziv(x), Genitiv, new OpcijeTeksta { Vremena = vremena, Osoblje = osoblje });
        }

        private void PrikaziTekst()
        {
            if (plan == null || ulaz == null) { tekstPlana.Clear(); return; }
            List<PasusPlana> p = Tekst(chkVremena.Checked, chkOsoblje.Checked).Pasusi();
            string t = Trazi;
            if (t.Length > 0) p = p.Where(x => Sadrzi(x.Tekst, t)).ToList();
            tekstPlana.Prikazi(p, RedniLok);
        }

        private static bool Sadrzi(string tekst, string deo)
        {
            return System.Globalization.CultureInfo.CurrentCulture.CompareInfo.IndexOf(tekst ?? "", deo, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;
        }

        private string OpisZadatka(int rb)
        {
            ZadatakPlana z = plan == null ? null : plan.Zadatak(rb);
            if (z == null) return null;
            var d = new List<string> { VrstaZadatka.Naziv(z.Vrsta) + " " + Naziv(z.OdID) + (z.DoID != z.OdID ? " – " + Naziv(z.DoID) : "") + ", " + z.Polazak.ToString("dd.MM. HH:mm") + " – " + z.Dolazak.ToString("dd.MM. HH:mm") + (z.Zakljucan ? " · zaključan" : "") + (z.Rucno ? " · ručno" : z.Predlog ? " · predlog" : "") };
            if (z.Voznja) d.Add(z.Km.ToString("0.#") + " km, " + TmpTekst.Trajanje(z.TrajanjeMin) + (z.Trajanje == null ? "" : " (" + z.Trajanje.Opis + ")"));
            MasaVoza masa = z.Vrsta == VrstaZadatka.Prevoz ? TmpRasporedTeksta.MasaIz(plan, z) : null;
            if (masa != null) d.Add("Masa voza: " + masa.Kratko + " (" + masa.Opis + ").");
            if (z.MasaT.HasValue) d.Add("Masa " + z.MasaT.Value.ToString("0") + " t" + (z.DozvoljenaT.HasValue ? ", dozvoljeno " + z.DozvoljenaT.Value.ToString("0") + " t" : "") + ".");
            if (!string.IsNullOrEmpty(z.MasaOpis)) d.Add(z.MasaOpis);
            d.AddRange(z.Upozorenja.Select(x => "⚠ " + x));
            foreach (MestoOsoblja m in plan.Osoblje.Where(x => x.ZadatakRB == rb).OrderBy(x => x.Od))
                d.Add(m.Nedostaje ? "NEDOSTAJE " + MestoOsoblja.NazivUloge(m.Uloga) + ": " + m.Razlog : MestoOsoblja.NazivUloge(m.Uloga) + ": " + m.Osoba + " (" + IzvorOsobe.Naziv(m.Izvor) + ", " + m.Od.ToString("HH:mm") + "–" + m.Do.ToString("HH:mm") + ")" + (m.ProduzenoMin > 0 ? ", produžena smena " + m.ProduzenoMin + " min" : "") + (string.IsNullOrEmpty(m.ZastoPoziv) ? "" : "\nZašto nije redovni: " + m.ZastoPoziv));
            d.AddRange(plan.Problemi.Where(x => x.ZadatakRB == rb && x.Vrsta == VrstaProblema.Krsenje).Select(x => "⚠ " + x.Razlog + ": " + x.Opis));
            return Prelomi(string.Join("\n", d), 110);
        }

        // Dug opis u oblačiću se lomi po rečima, da ne ode van ekrana.
        internal static string Prelomi(string tekst, int sirina)
        {
            return string.Join("\n", tekst.Split('\n').Select(red =>
            {
                var b = new System.Text.StringBuilder();
                int n = 0;
                foreach (string rec in red.Split(' '))
                {
                    if (n > 0 && n + rec.Length > sirina) { b.Append("\n    "); n = 4; }
                    else if (n > 0) { b.Append(' '); n++; }
                    b.Append(rec);
                    n += rec.Length;
                }
                return b.ToString();
            }));
        }

        private void KopirajTekst()
        {
            if (plan == null) { EkranOP.Poruka(this, "Prvo napraviti plan."); return; }
            if (EkranOP.Izvrsi(this, () => Clipboard.SetText(Tekst(chkVremena.Checked, chkOsoblje.Checked).Sve()))) lblStanje.Text = "Ceo tekst plana je kopiran.";
        }

        // ---------- original teksta (Plan-Operatika) ----------

        private void PrikaziOriginal()
        {
            TekstPlana t = plan == null ? null : plan.Operatika;
            if (podelaPoslovi.Panel1Collapsed != (t == null)) { podelaPoslovi.Panel1Collapsed = t == null; if (t != null) Postavi(podelaPoslovi, podelaPoslovi.Height * 45 / 100); }
            if (t == null) { original.Clear(); return; }
            string novi = t.Tekst.Replace("\r\n", "\n");
            if (original.Text != novi) original.Text = novi;
            lblOriginal.Text = "Nalepljen " + t.Pocetak.ToString("dd.MM. HH:mm") + (t.Ispravke.Count > 0 ? ", ispravki u pregledu " + t.Ispravke.Count : "") + (t.Izostavljeno.Count > 0 ? " · van plana ostalo " + t.Izostavljeno.Count : "");
            savet.SetToolTip(lblOriginal, t.Izostavljeno.Count > 0 ? Prelomi("Nije ušlo u plan:\n" + string.Join("\n", t.Izostavljeno), 110) : null);
            OznaciOriginal(IzabranZadatak);
        }

        // Žuto: zadatak sa upozorenjem ili bez mašinovođe. Plavo: izabran zadatak.
        private void OznaciOriginal(ZadatakPlana z)
        {
            TekstPlana t = plan == null ? null : plan.Operatika;
            if (t == null) return;
            Func<RecenicaPlana, Color, MestoUTekstu> mesto = (r, b) => { int od = TekstSaMestima.Mesto(t.Tekst, r.Od); return new MestoUTekstu { Od = od, Duzina = TekstSaMestima.Mesto(t.Tekst, r.Od + r.Duzina) - od, Podloga = b }; };
            var paznja = new HashSet<int>(plan.Zadaci.Where(q => q.TekstRB.HasValue && !q.Stajanje && (q.Upozorenja.Count > 0 || plan.Osoblje.Any(o => o.ZadatakRB == q.RB && o.Nedostaje && o.Uloga == Pravila.PonudaOsoblja.UlogaMasinovodja) || plan.Problemi.Any(p => p.ZadatakRB == q.RB && p.Vrsta == VrstaProblema.Krsenje))).Select(q => q.TekstRB.Value));
            List<MestoUTekstu> l = t.Recenice.Values.Where(r => paznja.Contains(r.RB)).Select(r => mesto(r, PregledTekstaPlana.PodlogaUpozorenja)).ToList();
            RecenicaPlana moja = null;
            if (z != null && z.TekstRB.HasValue && t.Recenice.TryGetValue(z.TekstRB.Value, out moja)) l.Add(mesto(moja, ColorTranslator.FromHtml("#BFD6EF")));
            original.Oboji(l, moja == null ? (int?)null : l[l.Count - 1].Od);
        }

        private void IzOriginala(int znak)
        {
            TekstPlana t = plan == null ? null : plan.Operatika;
            if (t == null) return;
            List<int> rb = t.Recenice.Values.Where(r => TekstSaMestima.Mesto(t.Tekst, r.Od) <= znak && znak <= TekstSaMestima.Mesto(t.Tekst, r.Od + r.Duzina)).Select(r => r.RB).ToList();
            ZadatakPlana z = plan.Zadaci.Where(q => q.TekstRB.HasValue && rb.Contains(q.TekstRB.Value)).OrderBy(q => q.Stajanje ? 1 : 0).ThenBy(q => q.Polazak).FirstOrDefault();
            if (z != null) Izaberi(z.RB, z.Lokomotive.Count > 0 ? z.Lokomotive[0].LokomotivaID : (int?)null, null);
        }

        // ---------- poslovi ----------

        private static string Stajanje(TimeSpan? t)
        {
            if (!t.HasValue || t.Value.TotalMinutes < 1) return "";
            return t.Value.TotalDays >= 1 ? (int)t.Value.TotalDays + " d " + t.Value.Hours + " h" : (int)t.Value.TotalHours + " h " + t.Value.Minutes.ToString("00") + " min";
        }

        private bool Prolazi(PrevozPosla x, List<ZadatakPlana> z, string t)
        {
            return t.Length == 0 || new[] { x.Prikaz, x.Oznaka, x.BrojNajave, x.Serija, Naziv(x.OdID), Naziv(x.DoID), x.VrstaPosla }.Concat(z.SelectMany(q => q.Lokomotive).Select(l => plan.Lok(l.LokomotivaID)).Where(l => l != null).Select(l => l.Oznaka)).Any(s => Sadrzi(s, t));
        }

        private void PrikaziPoslove()
        {
            biranje = true;
            int vrh = tabPoslovi.FirstDisplayedScrollingRowIndex;
            tabPoslovi.SuspendLayout();
            tabPoslovi.Rows.Clear();
            if (ulaz != null)
            {
                string t = Trazi;
                ILookup<string, ZadatakPlana> zadaci = (plan == null ? new List<ZadatakPlana>() : plan.Zadaci).SelectMany(z => z.Poslovi.Select(j => new { j.Kljuc, z })).ToLookup(q => q.Kljuc, q => q.z);
                var problemi = new Dictionary<string, ProblemPlana>();
                if (plan != null) foreach (ProblemPlana q in plan.Problemi.Where(q => q.Vrsta == VrstaProblema.Neisplaniran && q.JobID.HasValue)) problemi[q.Kljuc] = q;
                foreach (KeyValuePair<GrupaSpiska, List<PrevozPosla>> grupa in TmpSpisak.Grupe(plan, ulaz.Prevozi.Concat(ulaz.VanPlana)))
                {
                    bool? saVremenom = null;
                    List<PrevozPosla> vidljivi = grupa.Value.Where(x => Prolazi(x, zadaci[x.Kljuc].ToList(), t)).ToList();
                    if (grupa.Value.Count > 0 && (vidljivi.Count > 0 || t.Length == 0)) Naslov(TmpSpisak.Naziv(grupa.Key) + ": " + grupa.Value.Count + (vidljivi.Count < grupa.Value.Count ? " (prikazano " + vidljivi.Count + ")" : ""));
                    foreach (PrevozPosla x in vidljivi)
                    {
                        List<ZadatakPlana> z = zadaci[x.Kljuc].OrderBy(q => q.Polazak).ToList();
                        if (grupa.Key == GrupaSpiska.NijeUPlanu && saVremenom != x.Merodavno.HasValue)
                        {
                            saVremenom = x.Merodavno.HasValue;
                            if (!saVremenom.Value) Naslov("Poslovi bez vremena (od najstarijeg upisa)");
                        }
                        ProblemPlana pr;
                        problemi.TryGetValue(x.Kljuc, out pr);
                        RedZaPosao(x, z, pr);
                    }
                }
                // Posao iz plana koji agent više nema u spisku (pripojen, otkazan ili van perioda).
                var nestali = plan == null ? new List<string>() : zadaci.Select(g => g.Key).Where(k => !ulaz.Prevozi.Concat(ulaz.VanPlana).Any(x => x.Kljuc == k)).OrderBy(k => k).ToList();
                if (nestali.Count > 0 && t.Length == 0)
                {
                    Naslov("U planu, a više nisu u spisku poslova");
                    foreach (string k in nestali)
                    {
                        JobNaZadatku j = zadaci[k].First().Poslovi.First(q => q.Kljuc == k);
                        DataGridViewRow r = Red(new RedPosla { Prevoz = k }, razvijeni.Contains(k) ? "▾" : "▸", j.Prikaz, (j.BrojKola.HasValue ? j.BrojKola + " " : "") + j.Serija, "", j.BrutoT.HasValue ? j.BrutoT.Value.ToString("0") : "", "", "", "posao izmenjen");
                        r.Cells["Stanje"].Style.BackColor = PregledTekstaPlana.PodlogaUpozorenja;
                        if (razvijeni.Contains(k)) RedoviTaskova(k, zadaci[k].OrderBy(q => q.Polazak).ToList());
                    }
                }
            }
            tabPoslovi.ResumeLayout();
            tabPoslovi.ClearSelection();
            if (vrh >= 0 && vrh < tabPoslovi.Rows.Count) tabPoslovi.FirstDisplayedScrollingRowIndex = vrh;
            biranje = false;
            OznaciPosao(false);
        }

        private DataGridViewRow Red(RedPosla tag, params object[] v)
        {
            DataGridViewRow r = tabPoslovi.Rows[tabPoslovi.Rows.Add(v)];
            r.Tag = tag;
            return r;
        }

        private void Naslov(string tekst)
        {
            DataGridViewRow r = Red(null, "", "", "", tekst);
            r.DefaultCellStyle.BackColor = r.DefaultCellStyle.SelectionBackColor = Theme.Pozadina2;
            r.DefaultCellStyle.Font = Theme.Tekstualni(9f, true);
            r.DefaultCellStyle.SelectionForeColor = Theme.Tekst;
        }

        private void RedZaPosao(PrevozPosla x, List<ZadatakPlana> z, ProblemPlana pr)
        {
            bool otvoren = razvijeni.Contains(x.Kljuc), planiran = plan != null && TmpDopuna.Prevezen(plan, x), izostavljen = ulaz.Izuzet(x);
            JobNaZadatku j = z.SelectMany(q => q.Poslovi).FirstOrDefault(q => q.Kljuc == x.Kljuc);
            bool izmenjen = j != null && j.Otisak != null && j.Otisak != x.Otisak();
            string stanje = x.VanPlana != null ? x.VanPlana : plan == null ? "" : izostavljen ? "izostavljen" : izmenjen ? "posao izmenjen" : planiran ? "u planu " + z.First(q => q.Vrsta == VrstaZadatka.Prevoz).Polazak.ToString("dd. HH:mm") : pr != null ? pr.Razlog : "nije u planu";
            DataGridViewRow r = Red(new RedPosla { Prevoz = x.Kljuc }, z.Count > 0 ? otvoren ? "▾" : "▸" : "", x.Prikaz, (x.BrojKola.HasValue ? x.BrojKola + " " : "") + (x.Serija ?? "") + (x.Tovareno.HasValue ? x.Tovareno.Value ? " tov." : " praz." : ""),
                (x.OdID.HasValue ? Naziv(x.OdID) : "?") + " – " + (x.DoID.HasValue ? Naziv(x.DoID) : "?"), x.BrutoT.HasValue ? x.BrutoT.Value.ToString("0") : "", x.Merodavno.HasValue ? x.Merodavno.Value.ToString("dd.MM. HH:mm") : "", Stajanje(x.Stoji(ulaz.Sada)), stanje);
            r.Cells["ID"].Style.Font = Theme.Tekstualni(9f, true);
            if (x.Stoji(ulaz.Sada) > TimeSpan.FromDays(1)) r.Cells["Stoji"].Style.ForeColor = BojaStoji;
            if (izostavljen || x.VanPlana != null) r.DefaultCellStyle.ForeColor = Theme.TekstSporedni;
            else if (izmenjen || (plan != null && !planiran)) r.Cells["Stanje"].Style.BackColor = PregledTekstaPlana.PodlogaUpozorenja;
            string opis = DijalogTmpZadatak.OpisPosla(x, ulaz) + (x.VrstaPosla == null ? x.Izvor == IzvorPlana.Cim || x.Stanje == null ? "" : "\nStatus najave: " + x.Stanje : "\n" + x.VrstaPosla + ", stanje " + x.Stanje)
                + (x.BrojNajave == null ? "" : "\nBroj najave: " + x.BrojNajave) + (x.Rok.HasValue ? "\nPredviđena predaja: " + x.Rok.Value.ToString("dd.MM. HH:mm") : "") + (x.Provera == null ? "" : "\n" + x.Provera) + (x.UtovarnoMesto == null ? "" : "\nUtovarno mesto: " + x.UtovarnoMesto)
                + (x.Nedostaje.Count > 0 ? "\nNedostaje: " + string.Join(", ", x.Nedostaje) : "") + (x.Napomene.Count > 0 ? "\n" + string.Join("\n", x.Napomene) : "")
                + (izmenjen ? "\nPodaci posla su se promenili posle pravljenja plana. „Preračunaj“ ili „" + btnNapravi.Text + "“ uzima nove podatke." : "") + (pr != null && !planiran ? "\n" + pr.Opis : "");
            foreach (DataGridViewCell c in r.Cells) c.ToolTipText = Prelomi(opis, 110);
            if (otvoren) RedoviTaskova(x.Kljuc, z);
        }

        private void RedoviTaskova(string kljuc, List<ZadatakPlana> zadaci)
        {
            int n = 0;
            foreach (ZadatakPlana z in zadaci)
            {
                JobNaZadatku j = z.Poslovi.First(q => q.Kljuc == kljuc);
                var posada = plan.Osoblje.Where(o => o.ZadatakRB == z.RB).OrderBy(o => o.Od).ToList();
                bool fali = posada.Any(o => o.Nedostaje);
                DataGridViewRow r = Red(new RedPosla { Prevoz = kljuc, RB = z.RB, Lok = z.Vucna }, "", ++n + ".", VrstaZadatka.Naziv(z.Vrsta) + (j.Delova > 1 ? " " + j.Deo + "/" + j.Delova : ""), Naziv(z.OdID) + (z.DoID != z.OdID ? " – " + Naziv(z.DoID) : ""),
                    string.Join("+", z.Vucne.Select(l => plan.Lok(l)).Where(l => l != null).Select(l => l.Oznaka)), z.Polazak.ToString("dd. HH:mm") + "–" + z.Dolazak.ToString("HH:mm"), TmpTekst.Trajanje(z.TrajanjeMin),
                    (z.Zakljucan ? "zaključan" : z.Rucno ? "ručno" : z.Predlog ? "predlog" : "plan") + (fali ? " · fali osoblje" : ""));
                r.DefaultCellStyle.BackColor = Theme.ZaglavljeTabele;
                r.DefaultCellStyle.Font = Theme.Tekstualni(8.5f);
                bool krsi = plan.Problemi.Any(q => q.ZadatakRB == z.RB && q.Vrsta == VrstaProblema.Krsenje);
                if (z.Upozorenja.Count > 0 || fali || krsi) r.Cells["Stanje"].Style.BackColor = PregledTekstaPlana.PodlogaUpozorenja;
                string opis = OpisZadatka(z.RB) + (posada.Count == 0 ? "\nOsoblje nije potrebno." : "");
                foreach (DataGridViewCell c in r.Cells) c.ToolTipText = Prelomi(opis, 110);
            }
        }

        private void Razvij(RedPosla r)
        {
            if (r == null || r.RB.HasValue) return;
            if (!razvijeni.Remove(r.Prevoz)) razvijeni.Add(r.Prevoz);
            PrikaziPoslove();
        }

        // ---------- izbor ----------

        // rb i lokomotiva iz teksta, mape ili gantograma; posao iz spiska poslova. Ostali prikazi se usklađuju.
        private void Izaberi(int? rb, int? lok, string prevoz)
        {
            if (biranje) return;
            biranje = true;
            try
            {
                izabranRB = rb;
                ZadatakPlana z = IzabranZadatak;
                if (prevoz == null && z != null) prevoz = z.Poslovi.Select(j => j.Kljuc).FirstOrDefault();
                izabranPrevoz = prevoz;
                // Klik na posao bez izabranog taska pokazuje njegov prvi prevoz u tekstu.
                ZadatakPlana prvi = z ?? (prevoz == null || plan == null ? null : plan.Zadaci.Where(q => q.Poslovi.Any(j => j.Kljuc == prevoz)).OrderBy(q => q.Polazak).FirstOrDefault());
                izabranaLok = lok ?? (prvi == null ? (int?)null : prvi.Vucna);
                tekstPlana.Oznaci(prvi == null ? (int?)null : prvi.RB, izabranaLok);
                OznaciOriginal(prvi);
                foreach (DataGridViewRow r in tabLok.Rows)
                    if (izabranaLok.HasValue && Equals(r.Tag, izabranaLok.Value)) { if (tabLok.CurrentRow != r) tabLok.CurrentCell = r.Cells["Lok"]; r.Selected = true; }
                if (!izabranaLok.HasValue) tabLok.ClearSelection();
                OznaciPosao(true);
                IzabranoNaGrafici(prvi == null ? (int?)null : prvi.RB);
                OsveziDugmad();
            }
            finally { biranje = false; }
            PrikaziPosao();
        }

        private void OznaciPosao(bool pomeri)
        {
            if (izabranPrevoz == null) { tabPoslovi.ClearSelection(); return; }
            if (pomeri && izabranRB.HasValue && !tabPoslovi.Focused && razvijeni.Add(izabranPrevoz)) { PrikaziPoslove(); biranje = true; }
            DataGridViewRow r = tabPoslovi.Rows.Cast<DataGridViewRow>().Where(q => q.Tag is RedPosla && ((RedPosla)q.Tag).Prevoz == izabranPrevoz).OrderBy(q => ((RedPosla)q.Tag).RB == izabranRB ? 0 : 1).FirstOrDefault();
            if (r == null) { tabPoslovi.ClearSelection(); return; }
            bool bilo = biranje;
            biranje = true;
            if (pomeri && !r.Displayed && !tabPoslovi.Focused) tabPoslovi.FirstDisplayedScrollingRowIndex = Math.Max(0, r.Index - 3);
            if (tabPoslovi.CurrentRow != r) tabPoslovi.CurrentCell = r.Cells["ID"];
            r.Selected = true;
            biranje = bilo;
        }

        // Kartice izabranog posla; čitanje ne prekida rad, a stariji odgovor se odbacuje.
        private async void PrikaziPosao()
        {
            int? id = IzabranJob;
            if (id == prikazanJob) return;
            string iz = izvor;
            prikazanJob = id;
            if (!id.HasValue) { foreach (UredjivacReda k in Kartice) k.Isprazni(); return; }
            try
            {
                DataRow r = await System.Threading.Tasks.Task.Run(() => iz == IzvorPlana.Cim ? TmpPlanRepo.PosaoZaPrikaz(id.Value) : TmpPlanNajavaRepo.ZaPrikaz(id.Value));
                if (IsDisposed || prikazanJob != id || iz != izvor) return;
                foreach (UredjivacReda k in Kartice) k.Popuni(r);
            }
            catch (Exception ex) { if (!IsDisposed) lblStanje.Text = "Podaci posla " + id + " nisu učitani: " + ex.Message; }
        }

        // ---------- problemi ----------

        private static string NazivProblema(string v)
        {
            switch (v)
            {
                case VrstaProblema.Neisplaniran: return "Nije isplanirano";
                case VrstaProblema.Krsenje: return "Kršenje pravila";
                case VrstaProblema.Osoblje: return "Osoblje";
                case VrstaProblema.Podaci: return "Podaci";
                default: return "Upozorenje";
            }
        }

        // Ono što piše u tekstu operatike program ne menja, pa to nije njegovo kršenje.
        private static string NazivProblema(ProblemPlana p) { return TmpRasporedTeksta.Upozorenje(p) ? "Upozorenje iz teksta" : NazivProblema(p.Vrsta); }

        private static readonly string[] RedProblema = { VrstaProblema.Krsenje, VrstaProblema.Neisplaniran, VrstaProblema.Osoblje, VrstaProblema.Upozorenje, VrstaProblema.Podaci };

        private void PrikaziProbleme()
        {
            var t = new DataTable();
            foreach (string k in new[] { "Vrsta", "Razlog", "Posao", "Relacija", "Lokomotiva", "Opis" }) t.Columns.Add(k);
            foreach (string k in new[] { "RB", "Lok" }) t.Columns.Add(k, typeof(int));
            t.Columns.Add("Job");
            if (plan != null)
            {
                foreach (ProblemPlana p in plan.Problemi.OrderBy(x => Array.IndexOf(RedProblema, x.Vrsta)).ThenBy(x => TmpRasporedTeksta.Upozorenje(x)).ThenBy(x => x.Razlog, StringComparer.CurrentCulture).ThenBy(x => x.JobID))
                {
                    PrevozPosla x = p.JobID.HasValue ? ulaz.Prevozi.FirstOrDefault(q => q.Izvor == p.Izvor && q.JobID == p.JobID && q.Grupa == (p.Grupa ?? q.Grupa)) : null;
                    LokomotivaPlana l = p.LokomotivaID.HasValue ? plan.Lok(p.LokomotivaID.Value) : null;
                    t.Rows.Add(NazivProblema(p), p.Razlog, p.JobID.HasValue ? x != null ? x.Prikaz : p.Izvor == IzvorPlana.Cim ? p.Kljuc : IzvorPlana.Broj(p.JobID.Value, null) : "", x == null ? "" : (x.OdID.HasValue ? Naziv(x.OdID) : "?") + " – " + (x.DoID.HasValue ? Naziv(x.DoID) : "?"), l == null ? "" : l.Oznaka, p.Opis, (object)p.ZadatakRB ?? DBNull.Value, (object)p.LokomotivaID ?? DBNull.Value, (object)p.Kljuc ?? DBNull.Value);
                }
                lblProblemi.Text = string.Join(" · ", plan.Problemi.GroupBy(x => NazivProblema(x)).OrderBy(g => Array.IndexOf(RedProblema, g.First().Vrsta)).Select(g => g.Key + ": " + g.Count()));
            }
            else lblProblemi.Text = "";
            tabProblemi.DataSource = t;
            int bitnih = plan == null ? 0 : plan.Problemi.Count(x => x.Vrsta == VrstaProblema.Krsenje || x.Vrsta == VrstaProblema.Neisplaniran);
            stranaProblemi.Text = "Problemi" + (bitnih > 0 ? " (" + bitnih + ")" : "");
        }

        private void IdiNaProblem(DataRow r)
        {
            if (r == null) return;
            tabovi.SelectedTab = stranaPlan;
            Func<string, int?> broj = k => r.IsNull(k) ? (int?)null : Convert.ToInt32(r[k]);
            string prevoz = r.IsNull("Job") ? null : (string)r["Job"];
            if (txtTrazi.Text.Length > 0) { txtTrazi.Text = ""; PrikaziTekst(); PrikaziPoslove(); }
            Izaberi(broj("RB"), broj("Lok"), prevoz);
        }

        // ---------- štampa / PDF (predpregled; PDF preko štampača „Microsoft Print to PDF“) ----------

        private void Stampaj()
        {
            if (plan == null) { EkranOP.Poruka(this, "Prvo napraviti plan."); return; }
            List<PasusPlana> pasusi = Tekst(chkVremena.Checked, chkOsoblje.Checked).Pasusi();
            string naslov = (plan.Izvor == IzvorPlana.Cim ? "Operativni plan " : "Operativni plan (" + IzvorPlana.Naziv(plan.Izvor) + ") ") + plan.Od.ToString("dd.MM.yyyy. HH:mm") + " – " + plan.Do.ToString("dd.MM.yyyy. HH:mm"), podnaslov = "Verzija " + plan.Verzija + ", " + (plan.Potvrdjen ? "potvrđen (" + plan.Potvrdio + ", " + plan.Potvrdjeno.Value.ToString("dd.MM.yyyy. HH:mm") + ")" : "nacrt – predlog koji nije potvrđen");
            var doc = new PrintDocument { DocumentName = "tmpJOBS " + IzvorPlana.Naziv(plan.Izvor) + " v" + plan.Verzija };
            doc.DefaultPageSettings.Margins = new Margins(60, 50, 50, 50);
            int i = 0, od = 0, strana = 0;
            doc.BeginPrint += (s, e) => { i = od = strana = 0; };
            doc.PrintPage += (s, e) =>
            {
                Graphics g = e.Graphics;
                RectangleF m = e.MarginBounds;
                strana++;
                using (var fn = new Font(Theme.Tekstualni(9f).FontFamily, 13f, FontStyle.Bold, GraphicsUnit.Point))
                using (var ft = new Font(Theme.Tekstualni(9f).FontFamily, 9.5f, FontStyle.Regular, GraphicsUnit.Point))
                using (var fb = new Font(Theme.Tekstualni(9f).FontFamily, 9.5f, FontStyle.Bold, GraphicsUnit.Point))
                using (var sf = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.Word })
                {
                    float y = m.Top, dno = m.Bottom - ft.GetHeight(g) * 1.5f;
                    if (strana == 1)
                    {
                        g.DrawString(naslov, fn, Brushes.Black, m.Left, y);
                        y += fn.GetHeight(g) * 1.2f;
                        g.DrawString(podnaslov, ft, Brushes.DimGray, m.Left, y);
                        y += ft.GetHeight(g) * 1.8f;
                    }
                    while (i < pasusi.Count)
                    {
                        // Broj lokomotive je u svom redu, pa pasus koji ne staje prelazi na sledeću stranu po rečima.
                        string glava = pasusi[i].Komadi[0].Tekst.TrimEnd(' ', '–'), tekst = pasusi[i].Tekst.Substring(pasusi[i].Komadi[0].Tekst.Length).TrimStart();
                        if (y + fb.GetHeight(g) + 2 * ft.GetHeight(g) > dno) break;
                        g.DrawString(glava + (od > 0 ? " (nastavak)" : ""), fb, Brushes.Black, m.Left, y);
                        y += fb.GetHeight(g) * 1.1f;
                        int znakova, redova;
                        string ostatak = tekst.Substring(od);
                        // Visina je ceo broj redova, inače bi poslednji red na strani bio odsečen.
                        float visina = (float)Math.Floor((dno - y) / ft.GetHeight(g)) * ft.GetHeight(g) + 1;
                        SizeF v = g.MeasureString(ostatak, ft, new SizeF(m.Width, visina), sf, out znakova, out redova);
                        g.DrawString(ostatak.Substring(0, znakova), ft, Brushes.Black, new RectangleF(m.Left, y, m.Width, visina), sf);
                        y += v.Height + ft.GetHeight(g) * 0.7f;
                        if (znakova < ostatak.Length) { od += znakova; break; }
                        od = 0;
                        i++;
                    }
                    g.DrawString("Strana " + strana, ft, Brushes.DimGray, m.Right - Theme.Dp(60), m.Bottom - ft.GetHeight(g));
                    e.HasMorePages = i < pasusi.Count;
                }
            };
            try
            {
                using (var d = new PrintPreviewDialog { Document = doc, WindowState = FormWindowState.Maximized, UseAntiAlias = true, Text = "Predpregled – " + naslov }) d.ShowDialog(this);
            }
            catch (Exception ex) { EkranOP.Greska(this, ex); }
        }
    }
}
