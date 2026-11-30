using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Modeli;

namespace Saobracaj.Planiranje.Pravila
{
    // Predpregled i štampa ponude (A4), po uzoru na Largo izveštaj „PONUDA br.“: zaglavlje firme, okvir platioca, podaci o ponudi,
    // napomena, tabela stavki, tekstovi, tekst upita kupca („Prema Vašem upitu:“, Lead) i referent. Radi nad PonudaIspis, bez pristupa bazi.
    // Tekst upita (mejl) može biti dug: lomi se na širinu strane i nastavlja na sledećim stranama.
    internal static class PonudaPredpregled
    {
        private const int Levo = 40, Desno = 787;                  // stotinke inča, A4 = 827 x 1169
        private const int RedVisina = 30, PrvaStrana = 14, DrugaStrana = 36;
        private const int Granica = 1090, LinijaTeksta = 13;        // dno sadržaja (iznad broja strane) i visina reda teksta upita
        private const int NajviseStrana = 200;
        private static readonly CultureInfo Sr = KulturaSr();

        // Stanje crtanja preko strana: dokle je stigao tekst upita i da li je završni deo (referent) nacrtan.
        private sealed class Raspored
        {
            internal List<string> Linije = new List<string>();
            internal int Linija;
            internal void Pocni() { Linija = 0; }
        }

        private static CultureInfo KulturaSr()
        {
            try { return new CultureInfo("sr-Latn-RS"); } catch (CultureNotFoundException) { return new CultureInfo("hr-HR"); }
        }

        internal static void Prikazi(IWin32Window vlasnik, PonudaIspis ispis)
        {
            var doc = new PrintDocument { DocumentName = "Ponuda " + ispis.Broj };
            doc.DefaultPageSettings.PaperSize = new PaperSize("A4", 827, 1169);
            doc.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);
            var raspored = new Raspored();
            // Broj strana zavisi od dužine teksta upita, pa se raspored jednom „iscrta“ na pomoćnoj površini (iste jedinice kao štampa).
            int stranaUkupno = 1;
            using (var bmp = new Bitmap(16, 16))
            {
                // 100 dpi: jedinica „Display“ na slici je tada stotinka inča, kao kod štampe, pa prelom i visine teksta odgovaraju štampi.
                bmp.SetResolution(100, 100);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.PageUnit = GraphicsUnit.Display;
                    raspored.Linije = Prelomi(g, ispis.TekstUpita);
                    raspored.Pocni();
                    stranaUkupno = 0;
                    bool jos = true;
                    while (jos && stranaUkupno < NajviseStrana) jos = Crtaj(g, ispis, stranaUkupno++, 0, raspored);
                }
            }
            int strana = 0;
            doc.BeginPrint += (s, e) => { strana = 0; raspored.Pocni(); };
            doc.PrintPage += (s, e) =>
            {
                bool jos = Crtaj(e.Graphics, ispis, strana, stranaUkupno, raspored);
                strana++;
                e.HasMorePages = jos && strana < NajviseStrana;
            };
            using (var dlg = new PrintPreviewDialog { Document = doc, WindowState = FormWindowState.Maximized, UseAntiAlias = true, Text = "Predpregled ponude " + ispis.Broj })
            {
                dlg.ShowDialog(vlasnik);
            }
        }

        private static int StraneTabele(int redova)
        {
            int strana = 1, ostalo = redova - PrvaStrana;
            while (ostalo > 0) { strana++; ostalo -= DrugaStrana; }
            return strana;
        }

        // Tekst upita prelomljen na širinu strane; prazni redovi mejla ostaju, preduga reč se lomi po slovima.
        private static List<string> Prelomi(Graphics g, string tekst)
        {
            var linije = new List<string>();
            if (string.IsNullOrWhiteSpace(tekst)) return linije;
            float sirina = Desno - Levo;
            using (var f = new Font("Arial", 8f))
                foreach (string pasus in tekst.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd().Split('\n'))
                {
                    string red = "";
                    foreach (string rec in pasus.Replace('\t', ' ').Split(' '))
                    {
                        string probni = red.Length == 0 ? rec : red + " " + rec;
                        if (g.MeasureString(probni, f).Width <= sirina) { red = probni; continue; }
                        if (red.Length > 0) linije.Add(red);
                        red = rec;
                        while (red.Length > 1 && g.MeasureString(red, f).Width > sirina)
                        {
                            int n = red.Length - 1;
                            while (n > 1 && g.MeasureString(red.Substring(0, n), f).Width > sirina) n--;
                            linije.Add(red.Substring(0, n));
                            red = red.Substring(n);
                        }
                    }
                    linije.Add(red);
                }
            return linije;
        }

        // Crta stranu i vraća da li ima još strana. stranaUkupno = 0 kod probnog crtanja (broj strane se ne ispisuje).
        private static bool Crtaj(Graphics g, PonudaIspis i, int strana, int stranaUkupno, Raspored raspored)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var crvena = Color.FromArgb(160, 20, 40);
            using (Font mala = new Font("Arial", 8f), malaB = new Font("Arial", 8f, FontStyle.Bold), naslov = new Font("Times New Roman", 15f, FontStyle.Bold),
                   firma = new Font("Arial", 18f, FontStyle.Bold), srednja = new Font("Arial", 9f))
            using (var crn = new SolidBrush(Color.Black)) using (var crv = new SolidBrush(crvena)) using (var olovka = new Pen(Color.Black, 1f))
            {
                int y = 30;
                // Zaglavlje firme (bez znaka: logo se ne nalazi u kodu).
                g.DrawString("KOMBINOVANI PREVOZ d.o.o.", firma, crv, Levo, y);
                g.DrawString("Jug Bogdanova 28, 18400 Prokuplje, R. Srbija   ·   Web: www.kprevoz.co.rs   ·   E-mail: office@kprevoz.co.rs", mala, crn, Levo, y + 34);
                g.DrawString("MB: 07492251   ·   PIB (VAT No): 101555174   ·   Tel/fax: +381 11 311 3665, +381 11 311 4692", mala, crn, Levo, y + 48);
                g.DrawLine(new Pen(crvena, 1.5f), Levo, y + 68, Desno, y + 68);
                y = 120;

                if (strana == 0)
                {
                    // Okvir platioca (levo) i podaci o ponudi (desno).
                    var okvir = new Rectangle(Levo, y, 330, 130);
                    g.DrawRectangle(olovka, okvir);
                    g.DrawString("Platilac:", mala, crn, Levo + 8, y + 6);
                    var linije = new List<string> { i.PlatilacNaziv, i.PlatilacUlica, i.PlatilacMesto, i.PlatilacDrzava };
                    float py = y + 30;
                    foreach (string l in linije.Where(t => !string.IsNullOrWhiteSpace(t)))
                    {
                        g.DrawString(l, malaB, crn, new RectangleF(Levo + 8, py, 314, 30));
                        py += g.MeasureString(l, malaB, 314).Height + 4;
                    }
                    g.DrawString("PONUDA br.: " + i.Broj, naslov, crn, 390, y - 4);
                    var desno = new[]
                    {
                        Tuple.Create("Način plaćanja:", i.NacinPlacila), Tuple.Create("Način otpreme:", i.NacinOtpreme), Tuple.Create("Uslovi isporuke:", i.UsloviIsporuke),
                        Tuple.Create("Kontaktna osoba:", i.KontaktOsoba), Tuple.Create("Datum važenja:", i.VaziDo.ToString("d.M.yyyy.")), Tuple.Create("Mesto troška:", i.MestoTroska),
                        Tuple.Create("Datum ponude:", i.Datum.ToString("d.M.yyyy.")), Tuple.Create("Valuta:", i.Valuta)
                    };
                    float dy = y + 30;
                    foreach (var r in desno) { g.DrawString(r.Item1, mala, crn, 390, dy); g.DrawString(r.Item2 ?? "", mala, crn, 500, dy); dy += 16; }
                    g.DrawString("Prokuplje, " + i.Datum.ToString("d.M.yyyy."), mala, crn, 390, dy + 6);
                    y = (int)Math.Max(y + 140, dy + 30);

                    if (!string.IsNullOrWhiteSpace(i.Napomena))
                    {
                        string t = "Napomena:\n" + i.Napomena;
                        var rc = new RectangleF(Levo, y, Desno - Levo, 60);
                        g.DrawString(t, mala, crn, rc);
                        y += (int)g.MeasureString(t, mala, Desno - Levo).Height + 8;
                    }
                }

                // Tabela: Br., Šifra, Naziv, Cena/JM, Količina, JM, Kol JM2, JM2, Pop, PDV, Iznos.
                // Kolone: tekst počinje na x, broj se poravnava na desnu ivicu x (true).
                var kol = new[]
                {
                    Tuple.Create("Br.", Levo, false), Tuple.Create("Šifra", Levo + 26, false), Tuple.Create("Naziv", Levo + 70, false),
                    Tuple.Create("Cena/JM", 405, true), Tuple.Create("Količina", 465, true), Tuple.Create("JM", 472, false),
                    Tuple.Create("Kol JM2", 555, true), Tuple.Create("JM2", 562, false), Tuple.Create("Pop", 625, true),
                    Tuple.Create("PDV", 675, true), Tuple.Create("Iznos", Desno - 2, true)
                };
                var sf = new StringFormat { Alignment = StringAlignment.Far };
                Action<string, int, Font, Brush, float> celija = (t, k, f, b, ry) =>
                {
                    if (kol[k].Item3) g.DrawString(t, f, b, new RectangleF(kol[k].Item2 - 100, ry, 100, 16), sf);
                    else g.DrawString(t, f, b, kol[k].Item2, ry);
                };
                Func<bool, bool> kraj = jos =>
                {
                    if (stranaUkupno > 0) g.DrawString("Strana: " + (strana + 1) + " / " + stranaUkupno, mala, crv, Desno - 70, 1120);
                    return jos;
                };
                int straneTabele = StraneTabele(i.Redovi.Count);
                bool tabela = strana < straneTabele;
                if (tabela)
                {
                    g.DrawLine(olovka, Levo, y, Desno, y);
                    for (int k = 0; k < kol.Length; k++) celija(kol[k].Item1, k, malaB, crv, y + 3);
                    y += 20;
                    g.DrawLine(olovka, Levo, y, Desno, y);
                    int od = strana == 0 ? 0 : PrvaStrana + (strana - 1) * DrugaStrana;
                    int broj = strana == 0 ? PrvaStrana : DrugaStrana;
                    foreach (PonudaIspisRed r in i.Redovi.Skip(od).Take(broj))
                    {
                        celija(r.RB.ToString(), 0, mala, crn, y + 4);
                        celija(r.Sifra, 1, mala, crn, y + 4);
                        using (var tri = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                            g.DrawString(r.Naziv, mala, crn, new RectangleF(kol[2].Item2, y + 4, 330 - kol[2].Item2, 14), tri);
                        if (!string.IsNullOrEmpty(r.NHM)) g.DrawString(r.NHM, mala, crn, kol[2].Item2, y + 16);
                        celija(r.Cena.ToString("N2", Sr), 3, mala, crn, y + 4);
                        celija(r.Kolicina.ToString("N2", Sr), 4, mala, crn, y + 4);
                        celija(r.JM, 5, mala, crn, y + 4);
                        celija(r.Kolicina2.ToString("N2", Sr), 6, mala, crn, y + 4);
                        celija(r.JM2 ?? "", 7, mala, crn, y + 4);
                        celija("0,00%", 8, mala, crn, y + 4);
                        celija("0,0%", 9, mala, crn, y + 4);
                        celija(r.Iznos.ToString("N2", Sr), 10, mala, crn, y + 4);
                        y += RedVisina;
                    }
                    g.DrawLine(olovka, Levo, y, Desno, y);
                    if (strana < straneTabele - 1) return kraj(true);

                    // Poslednja strana tabele: zbir i standardni tekst.
                    celija("Ukupno " + i.Valuta + ":", 9, malaB, crn, y + 6);
                    celija(i.Ukupno.ToString("N2", Sr), 10, malaB, crn, y + 6);
                    y += 34;
                    if (!string.IsNullOrWhiteSpace(i.Napomena2))
                    {
                        g.DrawString(i.Napomena2, mala, crn, new RectangleF(Levo, y, Desno - Levo, 200));
                        y += (int)g.MeasureString(i.Napomena2, mala, Desno - Levo).Height + 8;
                    }
                }

                // Tekst upita kupca (Lead): „Prema Vašem upitu:“ i mejl, red po red, sa nastavkom na sledećoj strani.
                if (raspored.Linija < raspored.Linije.Count)
                {
                    if (raspored.Linija == 0)
                    {
                        if (y + 16 + LinijaTeksta > Granica) return kraj(true);
                        g.DrawString("Prema Vašem upitu:", malaB, crn, Levo, y);
                        y += 16;
                    }
                    while (raspored.Linija < raspored.Linije.Count && y + LinijaTeksta <= Granica)
                    {
                        g.DrawString(raspored.Linije[raspored.Linija++], mala, crn, Levo, y);
                        y += LinijaTeksta;
                    }
                    if (raspored.Linija < raspored.Linije.Count) return kraj(true);
                    y += 8;
                }

                // Referent i upozorenja predpregleda; kad ne staju, idu na novu stranu (nova strana počinje na 120, pa uvek staju).
                if (y + 130 > Granica && y > 120) return kraj(true);
                g.DrawString("Referent", mala, crn, Levo, y + 20);
                g.DrawString(i.Referent ?? "", mala, crn, Levo, y + 36);
                if (i.Upozorenja.Count > 0)
                    g.DrawString("PREDPREGLED, nije konačna ponuda: " + string.Join(" ", i.Upozorenja), malaB, crv, new RectangleF(Levo, y + 70, Desno - Levo, 60));
                return kraj(false);
            }
        }
    }
}
