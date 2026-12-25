using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Kontrole
{
    // Ćelija gantograma plana: jedan red OP_TurnusPlanDan.
    internal sealed class CelijaPlana
    {
        internal int PlanID;
        internal DateTime Datum;
        internal char Tip;                      // D/N/S/K/O posle varijante
        internal bool Izbor;                    // pravilo je smena po izboru
        internal bool BezVarijante;             // izbor bez izabrane varijante (šrafirano „D/N“)
        internal char Status;                   // P / V / X
        internal string Tekst;                  // „D 07–19“, „D/N“, „Slobodan“ …
        internal string Opis;                   // ostatak tooltipa (uloga, ko i kada, napomena)
        internal bool ImaNapomenu;
        internal List<string> Upozorenja = new List<string>();
        internal bool Zakljucana;               // prošao ili potvrđen dan: ne hvata se i ne pušta se na nju
        internal string Neslaganje;             // ručna izmena se ne slaže sa predlogom turnusa (ljubičast okvir)
        internal DateTime? Od;
        internal string Odsustvo;               // OP_064: GO/SD/LP/BO/OS/IL/IP – dan odsustva (boja odsustva, ne hvata se i ne pušta se na njega)
        internal string Lekarski;               // lekarski u delu dana koji ne blokira smenu („Lekarski 09–11“, mala oznaka LP)
        internal string Zahtevano;              // OP_065: odsustvo zahtevano, nije odobreno (GO/SD/OS) – šrafirano, isprekidan okvir i oznaka „GO?“ (023); ne blokira
        internal List<ZahtevNaCekanju> Zahtevi = new List<ZahtevNaCekanju>();   // 023: zahtevi koji čekaju odluku na taj dan (tooltip, „Otvori zahtev“)
        internal bool Rucno;                    // OP_065: dan je ručno menjao planer ili radnik (mala tačka); ko i napomena u opisu
        internal string Promene;                // OP_066: poslednje promene dana (vreme, ko, forma, radnja, razlog) – tooltip
        internal string KodKuce;                // OP_066: dan bloka „kod kuće“ – kom mesecu blok pripada (tooltip)
        // OP_077: noćna na oba dana (kao u evidenciji): na danu početka „19–24“ (NocDanas), a na sledećem danu „00–07“ u gornjem delu ćelije
        // (NocOdJuce), uz R ili ono što sledi; u tooltipu celo vreme (NocCela, npr. „N 19–07“).
        internal string NocDanas;
        internal string NocOdJuce;
        internal string NocCela;
        // 015 (OP_080): dan zaključan odobrenim zahtevom – katanac u ćeliji, poruka u opisu; menja se samo naknadnim odbijanjem zahteva.
        internal string ZakljucanZahtevom;
        // 017 (OP_081): dan u periodu dežurstva (traka), potvrđen radni dan (Na poziv / Dežurstvo – kvačica), „par razdvojen“ (odobren zahtev
        // jednog iz para) i ćelija bez reda plana za radnika „Na poziv“ (PlanID = 0, samo potvrda radnog dana).
        internal bool Dezurstvo;
        internal bool PotvrdjenRad;
        internal bool ParRazdvojen;
        internal bool NaPoziv;
        internal string Opis017;
    }

    // Red gantograma: radnik sa turnusom.
    internal sealed class RedPlanaTurnusa
    {
        internal int DeSifra;
        internal string Naziv;
        internal string Turnus;
        internal int? Pomak;
        internal int Ciklus;
        internal bool PomakMoze;                // ± dugmići (tab Generisanje)
        internal Dictionary<DateTime, CelijaPlana> Dani = new Dictionary<DateTime, CelijaPlana>();
        internal string Desno;                  // broj smena prema minimumu, po mesecu (više redova)
        internal bool DesnoUpozorenje;          // ispod minimuma
        internal string DesnoOpis;
        internal string Opis;                   // tooltip levog dela (turnus, pozicija, izmene turnusa)
        internal int Lekarski;                  // 0 = u redu, 1 = ističe u 30 dana (narandžasto), 2 = istekao (crveno)
        internal string LekarskiOpis;
        internal bool Naslov;                   // 020: red sa nazivom grupe (Naziv; bez dana) – ne bira se i ne prevlači se
    }

    // Gantogram plana turnusa po matičnoj stanici: redovi su radnici (ime, turnus, pomak ±), kolone dani (horizontalni skrol,
    // oznaka danas, vikend osenčen), na kraju reda broj smena. Ćelija u boji tipa kao dijagram turnusa (PrikazTurnusa.Boja);
    // izbor bez varijante šrafirano „D/N“, otkazano crveno precrtano, potvrđeno kvačica, prekršaj ograničenja narandžast okvir.
    // Samo crta i javlja klikove; izmene radi forma.
    internal sealed class PlanTurnusaPanel : Control
    {
        private static readonly Color BojaVikenda = ColorTranslator.FromHtml("#F1ECE8");
        private static readonly Color BojaDanas = ColorTranslator.FromHtml("#2F6FD0");
        private static readonly Color BojaUpozorenja = ColorTranslator.FromHtml("#F08C00");
        private static readonly Color BojaOtkazano = ColorTranslator.FromHtml("#D0302F");
        private static readonly Color BojaPotvrdjeno = ColorTranslator.FromHtml("#1E8E3E");
        private static readonly Color BojaNapomene = ColorTranslator.FromHtml("#8A4FBF");
        internal static readonly Color BojaNeslaganja = ColorTranslator.FromHtml("#9C27B0");
        internal static readonly Color BojaRupe = ColorTranslator.FromHtml("#D0302F");
        private static readonly Color BojaIzabranog = Color.FromArgb(232, 241, 251);      // Pepeo: pozadina izabranog reda
        private static readonly Color BojaDozvoljenog = Color.FromArgb(70, 47, 111, 208);
        private static readonly Color BojaNedozvoljenog = Color.FromArgb(170, 225, 225, 225);
        // Odsustva (OP_064): GO ljubičasto, SD svetlo zeleno isprekidano, LP belo sa crvenim krstom, BO crveno, OS sivo; istek lekarskog / periodičnog tamnocrveno šrafirano.
        internal static readonly Color BojaGO = ColorTranslator.FromHtml("#8E6CC0");
        internal static readonly Color BojaSD = ColorTranslator.FromHtml("#CDEBC5");
        internal static readonly Color BojaSDLinija = ColorTranslator.FromHtml("#4E9A42");
        internal static readonly Color BojaLP = ColorTranslator.FromHtml("#D0302F");
        internal static readonly Color BojaBO = ColorTranslator.FromHtml("#D0302F");
        internal static readonly Color BojaOS = ColorTranslator.FromHtml("#9E9E9E");
        // Krsna slava (OP_068): zlatno-žuto sa tamnim zlatnim okvirom i oznakom „SL“.
        internal static readonly Color BojaSL = ColorTranslator.FromHtml("#F2C14E");
        internal static readonly Color BojaSLLinija = ColorTranslator.FromHtml("#9A6B00");
        internal static readonly Color BojaIstek = ColorTranslator.FromHtml("#8B1A1A");
        internal static readonly Color BojaIstekao = ColorTranslator.FromHtml("#F3B8C0");   // isto kao Osoblje (lekarski istekao)
        internal static readonly Color BojaIstice = ColorTranslator.FromHtml("#F7E8C4");    // isto kao Osoblje (ističe u 30 dana)
        private static readonly string[] DaniNedelje = { "ned", "pon", "uto", "sre", "čet", "pet", "sub" };
        private static readonly CultureInfo Srpski = CultureInfo.GetCultureInfo("sr-Latn-RS");

        private DateTime prviDan = DateTime.Today;
        private int brojDana = 1;
        private DateTime danas = DateTime.Today;
        private List<RedPlanaTurnusa> redovi = new List<RedPlanaTurnusa>();
        private readonly HScrollBar hKlizac = new HScrollBar { Dock = DockStyle.Bottom };
        private readonly VScrollBar vKlizac = new VScrollBar { Dock = DockStyle.Right, Visible = false };
        private readonly ToolTip opis = new ToolTip { InitialDelay = 300, ReshowDelay = 100, AutoPopDelay = 20000 };
        private string poslednjiOpis;
        private Font podebljan, mali;

        // Izbor (klik, strelice) i prevlačenje ćelije (princip gantograma osoblja: prag 6 px, duh ćelije, opis uz kursor, Esc odustaje).
        private int izabraniRed = -1;
        private DateTime? izabraniDan;
        // OP_065: više dana istog radnika (Ctrl+klik dodaje / uklanja dan, Shift+klik bira niz od izabranog dana); uvek sadrži izabraniDan.
        private readonly SortedSet<DateTime> izbor = new SortedSet<DateTime>();
        private bool hvat, prevlacenje;
        private Point pritisak, poslednja;
        private int hvatRed = -1, ciljRed = -1;
        private DateTime hvatDan, ciljDan;
        private bool ciljDozvoljen;
        private readonly ToolTip opisVucenja = new ToolTip();

        // Desni klik na ćeliju (red, dan, ćelija ili null, tačka ekrana) i klik na ± pomaka.
        internal event Action<RedPlanaTurnusa, DateTime, CelijaPlana, Point> DesniKlik;
        internal event Action<RedPlanaTurnusa, int> PomakKlik;
        internal string PraznaPoruka = "Nema radnika sa turnusom.";

        // Uređivanje (tab Generisanje): izbor, prevlačenje i tastatura. Pregled je samo za čitanje.
        internal bool Uredjivanje;
        // Opis cilja prevlačenja (izvorni red i dan → ciljni red i dan); null = mesto nije dozvoljeno.
        internal Func<RedPlanaTurnusa, DateTime, RedPlanaTurnusa, DateTime, string> OpisCilja;
        // Razlog zabrane cilja (odsustvo, lekarski ± 1 h); null = nema zabrane. Ćelija je siva, a razlog se vidi u opisu uz kursor.
        internal Func<RedPlanaTurnusa, DateTime, RedPlanaTurnusa, DateTime, string> ZabranaCilja;
        internal event Action IzborPromenjen;
        internal event Action<RedPlanaTurnusa, DateTime, RedPlanaTurnusa, DateTime> Prevuceno;
        // Ctrl+← / Ctrl+→ (pomeranje), Ctrl+Z / Ctrl+Y (poništavanje).
        internal event Action<Keys> Precica;
        // Pokrivenost po danu (broj radnika na dnevnoj i noćnoj); null = red se ne crta.
        internal Dictionary<DateTime, int[]> Pokrivenost;

        internal RedPlanaTurnusa IzabraniRed { get { return izabraniRed >= 0 && izabraniRed < redovi.Count ? redovi[izabraniRed] : null; } }
        internal DateTime? IzabraniDan { get { return IzabraniRed == null ? null : izabraniDan; } }
        internal CelijaPlana IzabranaCelija
        {
            get
            {
                CelijaPlana c;
                return IzabraniRed != null && izabraniDan.HasValue && IzabraniRed.Dani.TryGetValue(izabraniDan.Value, out c) ? c : null;
            }
        }
        // Izabrani dani izabranog radnika (redom); jedan dan kada nema višestrukog izbora.
        internal List<DateTime> IzabraniDani
        {
            get
            {
                if (IzabraniRed == null || !izabraniDan.HasValue) return new List<DateTime>();
                var l = izbor.Where(d => IzabraniRed.Dani.ContainsKey(d)).ToList();
                if (!l.Contains(izabraniDan.Value)) { l.Add(izabraniDan.Value); l.Sort(); }
                return l;
            }
        }
        internal DateTime PrviDan { get { return prviDan; } }
        internal DateTime PoslednjiDan { get { return prviDan.AddDays(brojDana - 1); } }

        internal PlanTurnusaPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Color.White;
            Font = Theme.Tekstualni(8.5f);
            Controls.Add(vKlizac);
            Controls.Add(hKlizac);
            hKlizac.ValueChanged += (s, e) => Invalidate();
            vKlizac.ValueChanged += (s, e) => Invalidate();
        }

        private int Levo { get { return Theme.Dp(270); } }
        private int Desno { get { return Theme.Dp(176); } }
        private static int SirinaDana { get { return Theme.Dp(30); } }
        private static int VisinaMeseca { get { return Theme.Dp(18); } }
        private static int VisinaZaglavlja { get { return Theme.Dp(52); } }
        private static int VisinaReda { get { return Theme.Dp(38); } }
        private int VisinaPokrivenosti { get { return Pokrivenost == null ? 0 : Theme.Dp(26); } }
        private Font Podebljan { get { return podebljan ?? (podebljan = new Font(Font, FontStyle.Bold)); } }
        private Font Mali { get { return mali ?? (mali = Theme.Tekstualni(7.5f)); } }
        private int SirinaVidljivihDana { get { return Math.Max(1, ClientSize.Width - Levo - Desno - (vKlizac.Visible ? vKlizac.Width : 0)); } }
        private int VisinaVidljivihRedova { get { return Math.Max(1, ClientSize.Height - VisinaZaglavlja - hKlizac.Height - VisinaPokrivenosti); } }

        internal void Postavi(DateTime prvi, int dana, DateTime danasnji, IEnumerable<RedPlanaTurnusa> lista)
        {
            bool isti = prvi.Date == prviDan && dana == brojDana;
            int? izabraniRadnik = IzabraniRed == null ? (int?)null : IzabraniRed.DeSifra;
            OdustaniOdVucenja();
            prviDan = prvi.Date;
            brojDana = Math.Max(1, dana);
            danas = danasnji.Date;
            redovi = lista == null ? new List<RedPlanaTurnusa>() : lista.ToList();
            // Izbor ostaje na istom radniku i danu posle osvežavanja.
            izabraniRed = izabraniRadnik.HasValue ? redovi.FindIndex(r => r.DeSifra == izabraniRadnik.Value) : -1;
            if (izabraniRed < 0 || !izabraniDan.HasValue || izabraniDan.Value < prviDan || izabraniDan.Value > PoslednjiDan) { izabraniRed = -1; izabraniDan = null; izbor.Clear(); }
            else izbor.RemoveWhere(d => d < prviDan || d > PoslednjiDan);
            PodesiKlizace();
            // Pri prvom prikazu perioda skrol na danas (ako je u periodu).
            if (!isti)
            {
                int i = (danas - prviDan).Days;
                hKlizac.Value = i > 0 && i < brojDana ? Math.Min(Math.Max(0, i * SirinaDana - SirinaDana * 2), Math.Max(0, hKlizac.Maximum - hKlizac.LargeChange + 1)) : 0;
            }
            Invalidate();
            if (IzborPromenjen != null) IzborPromenjen();
        }

        // Izbor radnika i dana iz koda (Osoblje → Turnus radnika → „Otvori na Turnusima“): red se bira i skroluje u vidno polje, dan takođe.
        internal bool IzaberiRadnika(int deSifra, DateTime dan)
        {
            int ri = redovi.FindIndex(r => r.DeSifra == deSifra);
            if (ri < 0) return false;
            DateTime d = dan.Date < prviDan ? prviDan : dan.Date > PoslednjiDan ? PoslednjiDan : dan.Date;
            OdustaniOdVucenja();
            izabraniRed = ri;
            izabraniDan = d;
            izbor.Clear();
            izbor.Add(d);
            PodesiKlizace();
            if (vKlizac.Visible)
            {
                int y = ri * VisinaReda, najvise = Math.Max(0, vKlizac.Maximum - vKlizac.LargeChange + 1);
                if (y < vKlizac.Value || y + VisinaReda > vKlizac.Value + VisinaVidljivihRedova)
                    vKlizac.Value = Math.Min(najvise, Math.Max(0, y - VisinaReda));
            }
            if (hKlizac.Enabled)
            {
                int x = (d - prviDan).Days * SirinaDana, najvise = Math.Max(0, hKlizac.Maximum - hKlizac.LargeChange + 1);
                if (x < hKlizac.Value || x + SirinaDana > hKlizac.Value + SirinaVidljivihDana)
                    hKlizac.Value = Math.Min(najvise, Math.Max(0, x - SirinaDana * 2));
            }
            Invalidate();
            if (IzborPromenjen != null) IzborPromenjen();
            return true;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PodesiKlizace();
        }

        private void PodesiKlizace()
        {
            int sadrzaj = redovi.Count * VisinaReda;
            vKlizac.Visible = sadrzaj > VisinaVidljivihRedova;
            vKlizac.Minimum = 0;
            vKlizac.Maximum = Math.Max(0, sadrzaj - 1);
            vKlizac.LargeChange = VisinaVidljivihRedova;
            vKlizac.SmallChange = VisinaReda;
            if (!vKlizac.Visible) vKlizac.Value = 0;
            else if (vKlizac.Value > Math.Max(0, sadrzaj - VisinaVidljivihRedova)) vKlizac.Value = Math.Max(0, sadrzaj - VisinaVidljivihRedova);
            int sirina = brojDana * SirinaDana;
            hKlizac.Minimum = 0;
            hKlizac.Maximum = Math.Max(0, sirina - 1);
            hKlizac.LargeChange = SirinaVidljivihDana;
            hKlizac.SmallChange = SirinaDana;
            hKlizac.Enabled = sirina > SirinaVidljivihDana;
            if (hKlizac.Value > Math.Max(0, sirina - SirinaVidljivihDana)) hKlizac.Value = Math.Max(0, sirina - SirinaVidljivihDana);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollBar k = (ModifierKeys & Keys.Shift) != 0 || !vKlizac.Visible ? (ScrollBar)hKlizac : vKlizac;
            int korak = k == hKlizac ? SirinaDana * 3 : VisinaReda;
            int nova = k.Value - Math.Sign(e.Delta) * korak;
            k.Value = Math.Max(k.Minimum, Math.Min(Math.Max(k.Minimum, k.Maximum - k.LargeChange + 1), nova));
        }

        // ---------- Crtanje ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            int x0 = Levo, y0 = VisinaZaglavlja, w = SirinaVidljivihDana, desnoX = x0 + w;
            using (var linija = new Pen(Theme.Linija))
            {
                // Zaglavlje dana (meseci gore, dan i dan u nedelji ispod).
                g.SetClip(new Rectangle(x0, 0, w, ClientSize.Height));
                int poslednjiMesec = -1;
                for (int i = 0; i < brojDana; i++)
                {
                    int x = x0 + i * SirinaDana - hKlizac.Value;
                    if (x + SirinaDana < x0 || x > desnoX) continue;
                    DateTime d = prviDan.AddDays(i);
                    bool vikend = d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday;
                    if (vikend)
                        using (var b = new SolidBrush(BojaVikenda)) g.FillRectangle(b, x, VisinaMeseca, SirinaDana, ClientSize.Height);
                    if (d.Month != poslednjiMesec && (d.Day == 1 || i == 0 || x <= x0))
                    {
                        poslednjiMesec = d.Month;
                        string mesec = Srpski.DateTimeFormat.GetMonthName(d.Month) + " " + d.Year;
                        int mx = Math.Max(x, x0) + Theme.Dp(3);
                        TextRenderer.DrawText(g, mesec, Podebljan, new Point(mx, Theme.Dp(2)), Theme.Tekst, TextFormatFlags.NoPrefix);
                        if (d.Day == 1) g.DrawLine(linija, x, 0, x, VisinaZaglavlja);
                    }
                    var r = new Rectangle(x, VisinaMeseca, SirinaDana, VisinaZaglavlja - VisinaMeseca);
                    bool jeDanas = d == danas;
                    TextRenderer.DrawText(g, d.Day + "\n" + Saobracaj.Lokalizacija.Jezik.T(DaniNedelje[(int)d.DayOfWeek]), jeDanas ? Podebljan : Font, r, jeDanas ? BojaDanas : Theme.Tekst,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                    g.DrawLine(linija, x, VisinaMeseca, x, ClientSize.Height);
                }
                g.ResetClip();
                g.DrawLine(linija, 0, VisinaZaglavlja - 1, ClientSize.Width, VisinaZaglavlja - 1);
                TextRenderer.DrawText(g, Saobracaj.Lokalizacija.Jezik.T("Radnik / turnus / dan ciklusa"), Podebljan, new Rectangle(Theme.Dp(6), VisinaMeseca, x0 - Theme.Dp(6), VisinaZaglavlja - VisinaMeseca),
                    Theme.Tekst, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, Saobracaj.Lokalizacija.Jezik.T("Smena / minimum"), Podebljan, new Rectangle(desnoX + Theme.Dp(4), VisinaMeseca, Desno - Theme.Dp(4), VisinaZaglavlja - VisinaMeseca),
                    Theme.Tekst, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                if (redovi.Count == 0)
                {
                    TextRenderer.DrawText(g, Saobracaj.Lokalizacija.Jezik.T(PraznaPoruka), Font, new Rectangle(Theme.Dp(8), y0 + Theme.Dp(8), ClientSize.Width, VisinaReda), Theme.Tekst, TextFormatFlags.NoPrefix);
                    return;
                }

                // Redovi.
                g.SetClip(new Rectangle(0, y0, ClientSize.Width, VisinaVidljivihRedova));
                for (int ri = 0; ri < redovi.Count; ri++)
                {
                    int y = y0 + ri * VisinaReda - vKlizac.Value;
                    if (y + VisinaReda < y0 || y > y0 + VisinaVidljivihRedova) continue;
                    RedPlanaTurnusa red = redovi[ri];
                    if (red.Naslov)
                    {
                        // 020: naslov grupe (Mašinovođe i pomoćnici / Ostalo) preko cele širine.
                        using (var b = new SolidBrush(Theme.Pozadina)) g.FillRectangle(b, 0, y, ClientSize.Width, VisinaReda);
                        using (var p = new Pen(Theme.Primarna, Theme.Dp(2))) g.DrawLine(p, 0, y + VisinaReda - Theme.Dp(1), ClientSize.Width, y + VisinaReda - Theme.Dp(1));
                        TextRenderer.DrawText(g, red.Naziv, Podebljan, new Rectangle(Theme.Dp(6), y, ClientSize.Width - Theme.Dp(12), VisinaReda),
                            Theme.Primarna, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                        continue;
                    }
                    if (ri == izabraniRed)
                        using (var b = new SolidBrush(BojaIzabranog)) g.FillRectangle(b, 0, y, ClientSize.Width, VisinaReda);
                    if (red.Lekarski > 0)
                        using (var b = new SolidBrush(red.Lekarski == 2 ? BojaIstekao : BojaIstice)) g.FillRectangle(b, 0, y, x0, VisinaReda - 1);
                    CrtajLevo(g, red, new Rectangle(0, y, x0, VisinaReda));
                    g.SetClip(Rectangle.Intersect(new Rectangle(x0, y0, w, VisinaVidljivihRedova), new Rectangle(x0, y, w, VisinaReda)));
                    for (int i = 0; i < brojDana; i++)
                    {
                        int x = x0 + i * SirinaDana - hKlizac.Value;
                        if (x + SirinaDana < x0 || x > desnoX) continue;
                        CelijaPlana c;
                        DateTime d = prviDan.AddDays(i);
                        var rc = new Rectangle(x, y, SirinaDana, VisinaReda);
                        if (red.Dani.TryGetValue(d, out c)) CrtajCeliju(g, c, rc, 255);
                        if (prevlacenje) CrtajMestoVucenja(g, ri, d, rc);
                        else if (ri == izabraniRed && (izabraniDan == d || izbor.Contains(d)))
                        {
                            if (izbor.Count > 1)   // više izabranih dana: providno plavo preko ćelije
                                using (var b = new SolidBrush(Color.FromArgb(55, BojaDanas))) g.FillRectangle(b, Rectangle.Inflate(rc, -1, -1));
                            using (var p = new Pen(Theme.Tekst, Theme.Dp(1)) { DashStyle = DashStyle.Dot })   // Pepeo: tačkast okvir izabranog
                                g.DrawRectangle(p, Rectangle.Inflate(rc, -1, -1));
                        }
                    }
                    g.SetClip(new Rectangle(0, y0, ClientSize.Width, VisinaVidljivihRedova));
                    TextRenderer.DrawText(g, red.Desno ?? "", Font, new Rectangle(desnoX + Theme.Dp(4), y, Desno - Theme.Dp(4), VisinaReda),
                        red.DesnoUpozorenje ? BojaUpozorenja : Theme.Tekst, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                    g.DrawLine(linija, 0, y + VisinaReda - 1, ClientSize.Width, y + VisinaReda - 1);
                }
                g.ResetClip();

                // Danas: plava linija preko cele kolone.
                int di = (danas - prviDan).Days;
                if (di >= 0 && di < brojDana)
                {
                    int x = x0 + di * SirinaDana - hKlizac.Value;
                    if (x >= x0 - 1 && x + SirinaDana <= desnoX + 1)
                        using (var p = new Pen(BojaDanas, Theme.Dp(2))) g.DrawRectangle(p, x, VisinaMeseca, SirinaDana, Math.Min(ClientSize.Height - hKlizac.Height, y0 + redovi.Count * VisinaReda - vKlizac.Value) - VisinaMeseca);
                }
                g.DrawLine(linija, x0, 0, x0, ClientSize.Height);
                g.DrawLine(linija, desnoX, 0, desnoX, ClientSize.Height);
                CrtajPokrivenost(g, linija, x0, w, desnoX);
                if (prevlacenje) CrtajDuha(g);
            }
        }

        // Red ispod gantograma: broj radnika na dnevnoj i noćnoj po danu; dan bez D ili N je crven.
        private void CrtajPokrivenost(Graphics g, Pen linija, int x0, int w, int desnoX)
        {
            if (Pokrivenost == null || redovi.Count == 0) return;
            int y = ClientSize.Height - hKlizac.Height - VisinaPokrivenosti;
            using (var b = new SolidBrush(Theme.Pozadina)) g.FillRectangle(b, 0, y, ClientSize.Width, VisinaPokrivenosti);
            g.DrawLine(linija, 0, y, ClientSize.Width, y);
            TextRenderer.DrawText(g, Saobracaj.Lokalizacija.Jezik.T("Pokrivenost D / N"), Podebljan, new Rectangle(Theme.Dp(6), y, x0 - Theme.Dp(6), VisinaPokrivenosti), Theme.Tekst,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            g.SetClip(new Rectangle(x0, y, w, VisinaPokrivenosti));
            for (int i = 0; i < brojDana; i++)
            {
                int x = x0 + i * SirinaDana - hKlizac.Value;
                if (x + SirinaDana < x0 || x > desnoX) continue;
                int[] dn;
                if (!Pokrivenost.TryGetValue(prviDan.AddDays(i), out dn)) continue;
                var r = new Rectangle(x + 1, y + Theme.Dp(3), SirinaDana - 2, VisinaPokrivenosti - Theme.Dp(6));
                bool rupa = dn[0] == 0 || dn[1] == 0;
                if (rupa) using (var b = new SolidBrush(Color.FromArgb(40, BojaRupe))) g.FillRectangle(b, r);
                TextRenderer.DrawText(g, dn[0] + "/" + dn[1], rupa ? Podebljan : Mali, r, rupa ? BojaRupe : Theme.Tekst,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                g.DrawLine(linija, x, y, x, y + VisinaPokrivenosti);
            }
            g.ResetClip();
        }

        // Za vreme prevlačenja: dozvoljena mesta označena (plavo), nedozvoljena siva, cilj pod mišem podebljan.
        private void CrtajMestoVucenja(Graphics g, int ri, DateTime d, Rectangle rc)
        {
            if (ri == hvatRed && d == hvatDan)
            {
                using (var p = new Pen(Theme.Primarna, Theme.Dp(1)) { DashStyle = DashStyle.Dash }) g.DrawRectangle(p, Rectangle.Inflate(rc, -2, -3));
                return;
            }
            string razlog;
            bool dozvoljeno = Dozvoljeno(ri, d, out razlog) != null;
            using (var b = new SolidBrush(dozvoljeno ? BojaDozvoljenog : BojaNedozvoljenog)) g.FillRectangle(b, Rectangle.Inflate(rc, -1, -2));
            if (dozvoljeno && ri == ciljRed && d == ciljDan)
                using (var p = new Pen(Theme.Primarna, Theme.Dp(2))) g.DrawRectangle(p, Rectangle.Inflate(rc, -1, -2));
        }

        // Duh ćelije uz kursor (poluprovidna kopija, isprekidan okvir).
        private void CrtajDuha(Graphics g)
        {
            CelijaPlana c;
            if (hvatRed < 0 || hvatRed >= redovi.Count || !redovi[hvatRed].Dani.TryGetValue(hvatDan, out c)) return;
            var r = new Rectangle(poslednja.X - SirinaDana / 2, poslednja.Y - VisinaReda / 2, SirinaDana, VisinaReda);
            CrtajCeliju(g, c, r, 150);
            using (var p = new Pen(ciljDozvoljen ? Theme.Primarna : Theme.TekstSporedni, Theme.Dp(1)) { DashStyle = DashStyle.Dash }) g.DrawRectangle(p, r);
        }

        private Rectangle Dugme(Rectangle levo, int koje)
        {
            int s = Theme.Dp(18);
            return new Rectangle(levo.Right - Theme.Dp(4) - (2 - koje) * (s + Theme.Dp(3)), levo.Bottom - s - Theme.Dp(3), s, s);
        }

        private void CrtajLevo(Graphics g, RedPlanaTurnusa red, Rectangle r)
        {
            TextRenderer.DrawText(g, red.Naziv, Podebljan, new Rectangle(r.X + Theme.Dp(6), r.Y + Theme.Dp(2), r.Width - Theme.Dp(8), Theme.Dp(16)),
                Theme.Tekst, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            string drugi = (red.Turnus ?? "") + (red.Pomak.HasValue && red.Ciklus > 0 ? " · dan " + (red.Pomak.Value + 1) + "/" + red.Ciklus : "");
            int dugmad = red.PomakMoze ? 2 * Theme.Dp(21) + Theme.Dp(6) : 0;
            TextRenderer.DrawText(g, drugi, Mali, new Rectangle(r.X + Theme.Dp(6), r.Y + Theme.Dp(19), r.Width - Theme.Dp(10) - dugmad, Theme.Dp(16)),
                Theme.TekstSporedni, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (!red.PomakMoze) return;
            for (int k = 0; k < 2; k++)
            {
                Rectangle b = Dugme(r, k);
                using (var pozadina = new SolidBrush(Theme.Pozadina)) g.FillRectangle(pozadina, b);
                using (var o = new Pen(Theme.LinijaHover)) g.DrawRectangle(o, b);
                TextRenderer.DrawText(g, k == 0 ? "−" : "+", Podebljan, b, Theme.Tekst, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        // Ćelija odsustva: boja i oznaka vrste (GO, SD, LP, BO, OS; IL / IP istek lekarskog / periodičnog).
        internal static void NacrtajOdsustvo(Graphics g, Rectangle r, string kod, Font font, int alfa)
        {
            Func<Color, Color> a = boja => alfa < 255 ? Color.FromArgb(Math.Min(alfa, boja.A), boja) : boja;
            Color tekst = Color.White;
            switch (kod)
            {
                case "GO":
                    using (var b = new SolidBrush(a(BojaGO))) g.FillRectangle(b, r);
                    break;
                case "SD":
                    using (var b = new SolidBrush(a(BojaSD))) g.FillRectangle(b, r);
                    using (var p = new Pen(a(BojaSDLinija)) { DashStyle = DashStyle.Dash }) g.DrawRectangle(p, r);
                    tekst = BojaSDLinija;
                    break;
                case "LP":
                    using (var b = new SolidBrush(a(Color.White))) g.FillRectangle(b, r);
                    using (var p = new Pen(a(BojaLP), 2))
                    {
                        int cx = r.Left + r.Width / 2, cy = r.Top + r.Height / 2, k = Math.Min(r.Width, r.Height) / 2 - 2;
                        g.DrawLine(p, cx - k, cy, cx + k, cy);
                        g.DrawLine(p, cx, cy - k, cx, cy + k);
                    }
                    using (var p = new Pen(a(BojaLP))) g.DrawRectangle(p, r);
                    tekst = BojaLP;
                    break;
                case "BO":
                    using (var b = new SolidBrush(a(BojaBO))) g.FillRectangle(b, r);
                    break;
                case TurnusPlan.Slava:
                    using (var b = new SolidBrush(a(BojaSL))) g.FillRectangle(b, r);
                    using (var p = new Pen(a(BojaSLLinija))) g.DrawRectangle(p, r);
                    tekst = BojaSLLinija;
                    break;
                case "IL":
                case "IP":
                    using (var b = new SolidBrush(a(BojaIstek))) g.FillRectangle(b, r);
                    using (var h = new HatchBrush(HatchStyle.WideUpwardDiagonal, Color.FromArgb(80, Color.White), Color.Transparent)) g.FillRectangle(h, r);
                    break;
                default:
                    using (var b = new SolidBrush(a(BojaOS))) g.FillRectangle(b, r);
                    break;
            }
            TextRenderer.DrawText(g, kod, font, kod == "LP" ? new Rectangle(r.Left, r.Bottom - font.Height, r.Width, font.Height) : r, tekst,
                TextFormatFlags.HorizontalCenter | (kod == "LP" ? TextFormatFlags.Bottom : TextFormatFlags.VerticalCenter) | TextFormatFlags.NoPrefix);
        }

        // Boja vrste odsustva (okvir / šrafura zahteva).
        internal static Color BojaOdsustva(string kod)
        {
            switch (kod)
            {
                case "GO": return BojaGO;
                case "SD": return BojaSDLinija;
                case "LP": return BojaLP;
                case "BO": return BojaBO;
                case TurnusPlan.Slava: return BojaSLLinija;
                default: return BojaOS;
            }
        }

        // OP_065 / 023: zahtev za odsustvo koji čeka odluku. Šrafura u boji vrste ide ispod oznake smene (smena ostaje čitljiva),
        // a isprekidan okvir i oznaka „GO?“ / „SD?“ / „OS?“ na dnu ćelije preko svega.
        internal static void NacrtajSrafuruZahteva(Graphics g, Rectangle r, string kod, int alfa)
        {
            using (var h = new HatchBrush(HatchStyle.WideDownwardDiagonal, Color.FromArgb(Math.Min(alfa, 110), BojaOdsustva(kod)), Color.Transparent)) g.FillRectangle(h, r);
        }

        internal static void NacrtajOkvirZahteva(Graphics g, Rectangle r, string kod, int alfa)
        {
            using (var p = new Pen(Color.FromArgb(Math.Min(alfa, 255), BojaOdsustva(kod)), 2) { DashStyle = DashStyle.Dash }) g.DrawRectangle(p, Rectangle.Inflate(r, -1, -1));
        }

        // Mesto oznake „GO?“: dno ćelije, delom u razmaku između redova.
        private static Rectangle MestoOznakeZahteva(Rectangle r, Rectangle celija)
        {
            int dno = Math.Min(celija.Bottom - 1, r.Bottom + Theme.Dp(3)), h = Theme.Dp(11);
            return new Rectangle(r.Left, dno - h, r.Width, h);
        }

        private static void NacrtajOznakuZahteva(Graphics g, Rectangle r, Rectangle oznaka, string kod, int alfa, Font maliF)
        {
            Color boja = BojaOdsustva(kod);
            NacrtajOkvirZahteva(g, r, kod, alfa);
            using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, oznaka);
            using (var p = new Pen(boja)) g.DrawRectangle(p, oznaka);
            TextRenderer.DrawText(g, kod + "?", maliF, oznaka, boja, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        // 015: dan zaključan odobrenim zahtevom – mali katanac gore levo (ispod oznake napomene) i tamnoplava tačkasta ivica.
        internal static readonly Color BojaZakljucanog = ColorTranslator.FromHtml("#1F3A93");

        internal static void NacrtajKatanac(Graphics g, Rectangle r)
        {
            using (var p = new Pen(BojaZakljucanog, Math.Max(1, Theme.Dp(1))) { DashStyle = DashStyle.Dot }) g.DrawRectangle(p, Rectangle.Inflate(r, -Theme.Dp(2), -Theme.Dp(2)));
            int s = Math.Max(7, Theme.Dp(8));
            int x = r.Left + Theme.Dp(2), y = r.Top + Theme.Dp(8);
            var telo = new Rectangle(x, y + s / 2, s, s - s / 2 + 1);
            var stari = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, Rectangle.Inflate(new Rectangle(x, y, s, s + 1), 1, 1));
            using (var p = new Pen(BojaZakljucanog, Math.Max(1, Theme.Dp(1)) + 0.5f)) g.DrawArc(p, x + s / 5, y, s - 2 * (s / 5), s, 180, 180);
            using (var b = new SolidBrush(BojaZakljucanog)) g.FillRectangle(b, telo);
            g.SmoothingMode = stari;
        }

        // 017: boje dežurstva (traka dole), „Na poziv“ (svetla ćelija) i „par razdvojen“ (oznaka gore desno).
        internal static readonly Color BojaDezurstva = ColorTranslator.FromHtml("#0E7C86");
        internal static readonly Color BojaNaPoziv = ColorTranslator.FromHtml("#EEF3F6");
        internal static readonly Color BojaParRazdvojen = ColorTranslator.FromHtml("#C2185B");

        internal static void Nacrtaj017(Graphics g, CelijaPlana c, Rectangle r, Rectangle celija, Font maliF, Font podebljanF)
        {
            if (c.Dezurstvo)
            {
                int h = Math.Max(3, Theme.Dp(4));
                using (var b = new SolidBrush(BojaDezurstva)) g.FillRectangle(b, new Rectangle(r.Left, r.Bottom - h, r.Width, h));
            }
            if (c.PotvrdjenRad && c.Status != TurnusPlan.Potvrdjeno)
                TextRenderer.DrawText(g, "✓", podebljanF, new Rectangle(celija.Right - Theme.Dp(13), celija.Top - Theme.Dp(1), Theme.Dp(13), Theme.Dp(14)), BojaPotvrdjeno,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
            if (c.ParRazdvojen)
            {
                int s = Math.Max(6, Theme.Dp(8));
                using (var b = new SolidBrush(BojaParRazdvojen))
                    g.FillPolygon(b, new[] { new Point(r.Right, r.Top), new Point(r.Right - s, r.Top), new Point(r.Right, r.Top + s) });
            }
        }

        // OP_065: ručno menjan dan (planer / radnik) – mala tamna tačka dole levo.
        internal static void NacrtajRucno(Graphics g, Rectangle r)
        {
            int d = Math.Max(5, Theme.Dp(6));
            var t = new Rectangle(r.Left + Theme.Dp(2), r.Bottom - d - Theme.Dp(2), d, d);
            var stari = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(ColorTranslator.FromHtml("#2B2B2B"))) g.FillEllipse(b, t);
            using (var p = new Pen(Color.White)) g.DrawEllipse(p, t);
            g.SmoothingMode = stari;
        }

        private void CrtajCeliju(Graphics g, CelijaPlana c, Rectangle celija, int alfa)
        {
            NacrtajCeliju(g, c, celija, alfa, Font, Podebljan, Mali, Theme.Dp(4));
        }

        // Ćelija plana (boja tipa, odsustvo, otkazano, potvrđeno, napomena, ručno, zahtev, prekršaj) – i za kalendar radnika (Osoblje → Turnus radnika).
        // uvlakaY = vertikalni razmak od ivice ćelije.
        internal static void NacrtajCeliju(Graphics g, CelijaPlana c, Rectangle celija, int alfa, Font font, Font podebljanF, Font maliF, int uvlakaY)
        {
            Rectangle r = Rectangle.Inflate(celija, -Theme.Dp(2), -uvlakaY);
            // 023: uz zahtev na čekanju sadržaj dana staje iznad oznake „GO?“.
            Rectangle oz = MestoOznakeZahteva(r, celija);
            Rectangle s = c.Zahtevano == null ? r : new Rectangle(r.Left, r.Top, r.Width, oz.Top - r.Top);
            if (c.Odsustvo != null && c.Status != TurnusPlan.Otkazano)
            {
                NacrtajOdsustvo(g, r, c.Odsustvo, maliF, alfa);
                if (c.Status == TurnusPlan.Potvrdjeno)
                {
                    using (var p = new Pen(BojaPotvrdjeno, Theme.Dp(3))) g.DrawRectangle(p, Rectangle.Inflate(r, -Theme.Dp(1), -Theme.Dp(1)));
                    TextRenderer.DrawText(g, "✓", podebljanF, new Rectangle(celija.Right - Theme.Dp(13), celija.Top - Theme.Dp(1), Theme.Dp(13), Theme.Dp(14)), BojaPotvrdjeno,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
                }
                if (c.ImaNapomenu)
                    using (var b = new SolidBrush(BojaNapomene))
                        g.FillPolygon(b, new[] { new Point(r.Left, r.Top), new Point(r.Left + Theme.Dp(7), r.Top), new Point(r.Left, r.Top + Theme.Dp(7)) });
                if (c.Neslaganje != null)
                    using (var p = new Pen(BojaNeslaganja, Theme.Dp(2))) g.DrawRectangle(p, Rectangle.Inflate(r, -Theme.Dp(1), -Theme.Dp(1)));
                if (c.Upozorenja.Count > 0)
                    using (var p = new Pen(BojaUpozorenja, Theme.Dp(2))) g.DrawRectangle(p, Rectangle.Inflate(r, Theme.Dp(1), Theme.Dp(1)));
                if (c.Zahtevano != null) NacrtajOznakuZahteva(g, r, oz, c.Zahtevano, alfa, maliF);
                if (c.Rucno) NacrtajRucno(g, s);
                if (c.ZakljucanZahtevom != null) NacrtajKatanac(g, r);
                Nacrtaj017(g, c, s, celija, maliF, podebljanF);
                NacrtajNastavakNoci(g, c, r, maliF, alfa);
                return;
            }
            if (c.NaPoziv)
            {
                // 017: Na poziv – nema plana smena; svetla ćelija „NP“, kvačica kada je radni dan potvrđen.
                using (var b = new SolidBrush(Color.FromArgb(Math.Min(alfa, 255), BojaNaPoziv))) g.FillRectangle(b, r);
                if (c.Zahtevano != null) NacrtajSrafuruZahteva(g, r, c.Zahtevano, alfa);
                using (var o = new Pen(Theme.LinijaHover) { DashStyle = DashStyle.Dot }) g.DrawRectangle(o, r);
                TextRenderer.DrawText(g, c.PotvrdjenRad ? "radio" : "NP", maliF, s, c.PotvrdjenRad ? BojaPotvrdjeno : Color.DimGray,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                if (c.Zahtevano != null) NacrtajOznakuZahteva(g, r, oz, c.Zahtevano, alfa, maliF);
                Nacrtaj017(g, c, s, celija, maliF, podebljanF);
                if (c.Upozorenja.Count > 0)
                    using (var p = new Pen(BojaUpozorenja, Theme.Dp(2))) g.DrawRectangle(p, Rectangle.Inflate(r, Theme.Dp(1), Theme.Dp(1)));
                return;
            }
            Color boja = PrikazTurnusa.Boja(c.Tip);
            bool otkazano = c.Status == TurnusPlan.Otkazano;
            if (otkazano) boja = Color.FromArgb(90, boja);
            else if (alfa < 255) boja = Color.FromArgb(alfa, boja);
            using (var b = new SolidBrush(boja)) g.FillRectangle(b, r);
            if (c.Zahtevano != null) NacrtajSrafuruZahteva(g, r, c.Zahtevano, alfa);
            Color tekst = otkazano || boja.GetBrightness() >= 0.45f ? Theme.Tekst : Color.White;
            if (c.BezVarijante)
            {
                Color linija = boja.GetBrightness() < 0.45f ? Color.FromArgb(110, Color.White) : Color.FromArgb(90, Theme.Tekst);
                using (var h = new HatchBrush(HatchStyle.WideUpwardDiagonal, linija, Color.Transparent)) g.FillRectangle(h, r);
                using (var o = new Pen(Theme.Tekst) { DashStyle = DashStyle.Dash }) g.DrawRectangle(o, r);
            }
            else
                using (var o = new Pen(Theme.LinijaHover)) g.DrawRectangle(o, r);
            string oznaka = c.BezVarijante ? "D/N" : TurnusStavke.Oznaka(c.Tip);
            // OP_077: oznaka ispod gornje trake nastavka noćne; noćna dobija i deo vremena ovog dana („19–24“) ispod slova.
            Rectangle tr = c.NocOdJuce != null && !otkazano ? new Rectangle(s.Left, s.Top + VisinaTrakeNoci(c, r), s.Width, s.Height - VisinaTrakeNoci(c, r)) : s;
            if (c.NocDanas != null && !otkazano && !c.BezVarijante)
            {
                int h = tr.Height / 2;
                TextRenderer.DrawText(g, oznaka, font, new Rectangle(tr.Left, tr.Top, tr.Width, h + Theme.Dp(2)), tekst, TextFormatFlags.HorizontalCenter | TextFormatFlags.Bottom | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, c.NocDanas, maliF, new Rectangle(tr.Left, tr.Top + h, tr.Width, tr.Height - h), tekst,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }
            else
                TextRenderer.DrawText(g, oznaka, c.BezVarijante || oznaka.Length > 1 ? maliF : font, tr, tekst, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            if (otkazano)
                using (var p = new Pen(BojaOtkazano, Theme.Dp(2)))
                {
                    g.DrawLine(p, r.Left, r.Top, r.Right, r.Bottom);
                    g.DrawLine(p, r.Left, r.Bottom, r.Right, r.Top);
                    g.DrawRectangle(p, r);
                }
            if (c.Status == TurnusPlan.Potvrdjeno)
            {
                // OP_066: potvrđen dan – kvačica i deblji okvir (posle skidanja potvrde izgleda kao običan planirani dan).
                using (var p = new Pen(BojaPotvrdjeno, Theme.Dp(3))) g.DrawRectangle(p, Rectangle.Inflate(r, -Theme.Dp(1), -Theme.Dp(1)));
                TextRenderer.DrawText(g, "✓", podebljanF, new Rectangle(celija.Right - Theme.Dp(13), celija.Top - Theme.Dp(1), Theme.Dp(13), Theme.Dp(14)), BojaPotvrdjeno,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
            }
            if (c.ImaNapomenu)
                using (var b = new SolidBrush(BojaNapomene))
                    g.FillPolygon(b, new[] { new Point(r.Left, r.Top), new Point(r.Left + Theme.Dp(7), r.Top), new Point(r.Left, r.Top + Theme.Dp(7)) });
            if (c.Neslaganje != null)
                using (var p = new Pen(BojaNeslaganja, Theme.Dp(2))) g.DrawRectangle(p, Rectangle.Inflate(r, -Theme.Dp(1), -Theme.Dp(1)));
            if (c.Zahtevano != null) NacrtajOznakuZahteva(g, r, oz, c.Zahtevano, alfa, maliF);
            if (c.Upozorenja.Count > 0)
                using (var p = new Pen(BojaUpozorenja, Theme.Dp(2))) g.DrawRectangle(p, Rectangle.Inflate(r, Theme.Dp(1), Theme.Dp(1)));
            if (c.Rucno) NacrtajRucno(g, s);
            if (c.ZakljucanZahtevom != null) NacrtajKatanac(g, r);
            Nacrtaj017(g, c, s, celija, maliF, podebljanF);
            // Lekarski u delu dana koji ne blokira smenu: mala crvena oznaka „LP“ dole desno.
            if (c.Lekarski != null && !otkazano)
            {
                var m = new Rectangle(s.Right - Theme.Dp(14), s.Bottom - Theme.Dp(10), Theme.Dp(14), Theme.Dp(10));
                using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, m);
                using (var p = new Pen(BojaLP)) g.DrawRectangle(p, m);
                TextRenderer.DrawText(g, "LP", maliF, m, BojaLP, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }
            if (!otkazano) NacrtajNastavakNoci(g, c, r, maliF, alfa);
        }

        private static int VisinaTrakeNoci(CelijaPlana c, Rectangle r) { return c.Zahtevano != null ? Theme.Dp(10) : Math.Max(Theme.Dp(10), r.Height * 2 / 5); }

        // OP_077: nastavak noćne od juče – traka u boji noćne u gornjem delu ćelije sa vremenom („00–07“).
        internal static void NacrtajNastavakNoci(Graphics g, CelijaPlana c, Rectangle r, Font maliF, int alfa)
        {
            if (c.NocOdJuce == null) return;
            var t = new Rectangle(r.Left, r.Top, r.Width, VisinaTrakeNoci(c, r));
            Color boja = alfa < 255 ? Color.FromArgb(alfa, PrikazTurnusa.BojaN) : PrikazTurnusa.BojaN;
            using (var b = new SolidBrush(boja)) g.FillRectangle(b, t);
            TextRenderer.DrawText(g, c.NocOdJuce, maliF, t, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        // ---------- Miš ----------

        private bool Pogodi(Point p, out RedPlanaTurnusa red, out DateTime dan, out CelijaPlana c, out int dugme, out bool desno)
        {
            red = null; dan = DateTime.MinValue; c = null; dugme = -1; desno = false;
            if (p.Y < VisinaZaglavlja || p.Y > VisinaZaglavlja + VisinaVidljivihRedova) return false;
            int ri = (p.Y - VisinaZaglavlja + vKlizac.Value) / VisinaReda;
            if (ri < 0 || ri >= redovi.Count || redovi[ri].Naslov) return false;
            red = redovi[ri];
            int y = VisinaZaglavlja + ri * VisinaReda - vKlizac.Value;
            if (p.X < Levo)
            {
                if (red.PomakMoze)
                    for (int k = 0; k < 2; k++) if (Dugme(new Rectangle(0, y, Levo, VisinaReda), k).Contains(p)) dugme = k;
                return true;
            }
            if (p.X >= Levo + SirinaVidljivihDana) { desno = true; return true; }
            int i = (p.X - Levo + hKlizac.Value) / SirinaDana;
            if (i < 0 || i >= brojDana) return true;
            dan = prviDan.AddDays(i);
            red.Dani.TryGetValue(dan, out c);
            return true;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            OdustaniOdVucenja();
            RedPlanaTurnusa red; DateTime dan; CelijaPlana c; int dugme; bool desno;
            if (!Pogodi(e.Location, out red, out dan, out c, out dugme, out desno)) return;
            if (e.Button == MouseButtons.Left && dugme >= 0 && PomakKlik != null) { PomakKlik(red, dugme == 0 ? -1 : 1); return; }
            if (Uredjivanje && c != null && (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right))
            {
                int ri = redovi.IndexOf(red);
                bool ctrl = (ModifierKeys & Keys.Control) != 0, shift = (ModifierKeys & Keys.Shift) != 0;
                // OP_065: Ctrl / Shift + klik u istom redu proširuje izbor (bez hvatanja); desni klik na izabrani dan zadržava izbor.
                if (e.Button == MouseButtons.Left && (ctrl || shift) && ri == izabraniRed && izabraniDan.HasValue) { ProsiriIzbor(dan, shift); return; }
                if (!(e.Button == MouseButtons.Right && ri == izabraniRed && izbor.Contains(dan))) Izaberi(ri, dan);
            }
            if (e.Button == MouseButtons.Left && Uredjivanje && c != null && !c.Zakljucana && c.Status == TurnusPlan.Planirano && c.Odsustvo == null)
            {
                hvat = true;
                hvatRed = redovi.IndexOf(red);
                hvatDan = dan;
                pritisak = e.Location;
            }
            else if (e.Button == MouseButtons.Right && dan != DateTime.MinValue && DesniKlik != null) DesniKlik(red, dan, c, PointToScreen(e.Location));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool bilo = prevlacenje && ciljDozvoljen && ciljRed >= 0;
            int ri = hvatRed, ci = ciljRed;
            DateTime di = hvatDan, cd = ciljDan;
            OdustaniOdVucenja();
            if (bilo && e.Button == MouseButtons.Left && Prevuceno != null && ri < redovi.Count && ci < redovi.Count)
            {
                Izaberi(ci, cd);
                Prevuceno(redovi[ri], di, redovi[ci], cd);
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && prevlacenje) OdustaniOdVucenja();
        }

        private void OdustaniOdVucenja()
        {
            bool bilo = prevlacenje;
            hvat = prevlacenje = false;
            ciljRed = -1;
            ciljDozvoljen = false;
            opisVucenja.Hide(this);
            Cursor = Cursors.Default;
            if (bilo) Invalidate();
        }

        // Dozvoljeno mesto za pustanje: druga ćelija koja postoji, nije zaključana i planirana je; opis daje forma (null = nije dozvoljeno).
        // Dan odsustva nije dozvoljen (razlog = vrsta odsustva), kao ni cilj koji forma zabrani (lekarski ± 1 h, odsustvo izvornog radnika).
        private string Dozvoljeno(int ri, DateTime d, out string razlog)
        {
            razlog = null;
            if (ri < 0 || ri >= redovi.Count || hvatRed < 0 || hvatRed >= redovi.Count || (ri == hvatRed && d == hvatDan)) return null;
            CelijaPlana c;
            if (!redovi[ri].Dani.TryGetValue(d, out c) || c.Zakljucana || c.Status != TurnusPlan.Planirano) return null;
            if (c.Odsustvo != null)
            {
                razlog = redovi[ri].Naziv + " je " + d.ToString("dd.MM.", Srpski) + " odsutan (" + (TurnusPlan.NazivOdsustva(c.Odsustvo) ?? c.Odsustvo) + ") – smena ne može na dan odsustva.";
                return null;
            }
            if (ZabranaCilja != null && (razlog = ZabranaCilja(redovi[hvatRed], hvatDan, redovi[ri], d)) != null) return null;
            return OpisCilja == null ? "" : OpisCilja(redovi[hvatRed], hvatDan, redovi[ri], d);
        }

        private void Izaberi(int ri, DateTime dan)
        {
            if (ri < 0 || ri >= redovi.Count || redovi[ri].Naslov) return;
            if (ri == izabraniRed && izabraniDan == dan && izbor.Count <= 1) return;
            izabraniRed = ri;
            izabraniDan = dan;
            izbor.Clear();
            izbor.Add(dan);
            Invalidate();
            if (IzborPromenjen != null) IzborPromenjen();
        }

        // Ctrl+klik: dan se dodaje ili uklanja; Shift+klik: svi dani od izabranog do kliknutog (samo dani sa planom).
        private void ProsiriIzbor(DateTime dan, bool niz)
        {
            RedPlanaTurnusa red = IzabraniRed;
            if (red == null || !izabraniDan.HasValue) return;
            if (izbor.Count == 0) izbor.Add(izabraniDan.Value);
            if (niz)
            {
                DateTime a = izabraniDan.Value < dan ? izabraniDan.Value : dan, b = izabraniDan.Value < dan ? dan : izabraniDan.Value;
                izbor.Clear();
                for (DateTime d = a; d <= b; d = d.AddDays(1)) if (red.Dani.ContainsKey(d)) izbor.Add(d);
                izbor.Add(izabraniDan.Value);
            }
            else if (izbor.Contains(dan))
            {
                if (izbor.Count == 1) return;
                izbor.Remove(dan);
                if (izabraniDan.Value == dan) izabraniDan = izbor.Min;
            }
            else izbor.Add(dan);
            Invalidate();
            if (IzborPromenjen != null) IzborPromenjen();
        }

        // Izabrana ćelija postaje vidljiva (skrol).
        private void PokaziIzabrano()
        {
            if (izabraniRed < 0 || !izabraniDan.HasValue) return;
            int x = (izabraniDan.Value - prviDan).Days * SirinaDana;
            if (x < hKlizac.Value) hKlizac.Value = Math.Max(hKlizac.Minimum, x);
            else if (x + SirinaDana > hKlizac.Value + SirinaVidljivihDana)
                hKlizac.Value = Math.Min(Math.Max(hKlizac.Minimum, hKlizac.Maximum - hKlizac.LargeChange + 1), x + SirinaDana - SirinaVidljivihDana);
            int y = izabraniRed * VisinaReda;
            if (vKlizac.Visible)
            {
                if (y < vKlizac.Value) vKlizac.Value = y;
                else if (y + VisinaReda > vKlizac.Value + VisinaVidljivihRedova)
                    vKlizac.Value = Math.Min(Math.Max(0, vKlizac.Maximum - vKlizac.LargeChange + 1), y + VisinaReda - VisinaVidljivihRedova);
            }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            if (Uredjivanje && (k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || k == Keys.Escape)) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Uredjivanje) return;
            if (e.KeyCode == Keys.Escape) { OdustaniOdVucenja(); e.Handled = true; return; }
            if (e.Control && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right || e.KeyCode == Keys.Z || e.KeyCode == Keys.Y))
            {
                e.Handled = true;
                if (!prevlacenje && Precica != null) Precica(e.KeyCode);
                return;
            }
            if (e.Modifiers != Keys.None || redovi.Count == 0) return;
            int ri = izabraniRed < 0 ? 0 : izabraniRed;
            DateTime d = izabraniDan ?? (danas >= prviDan && danas <= PoslednjiDan ? danas : prviDan);
            switch (e.KeyCode)
            {
                case Keys.Left: d = d.AddDays(-1); break;
                case Keys.Right: d = d.AddDays(1); break;
                case Keys.Up: ri--; break;
                case Keys.Down: ri++; break;
                default: return;
            }
            e.Handled = true;
            if (izabraniRed < 0) { ri = Math.Max(0, ri); }
            // 020: naslov grupe se preskače (strelica gore / dole ide na sledećeg zaposlenog).
            int smer = e.KeyCode == Keys.Up ? -1 : 1;
            while (ri >= 0 && ri < redovi.Count && redovi[ri].Naslov) ri += smer;
            if (ri < 0 || ri >= redovi.Count || d < prviDan || d > PoslednjiDan) return;
            Izaberi(ri, d);
            PokaziIzabrano();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (hvat && e.Button == MouseButtons.Left)
            {
                if (!prevlacenje && Math.Abs(e.X - pritisak.X) + Math.Abs(e.Y - pritisak.Y) < Theme.Dp(6)) return;
                prevlacenje = true;
                poslednja = e.Location;
                RedPlanaTurnusa cr; DateTime cdan; CelijaPlana cc; int cdug; bool cdes;
                ciljRed = -1;
                string opisCilja = null, razlog = null;
                if (Pogodi(e.Location, out cr, out cdan, out cc, out cdug, out cdes) && cdan != DateTime.MinValue)
                {
                    ciljRed = redovi.IndexOf(cr);
                    ciljDan = cdan;
                    opisCilja = Dozvoljeno(ciljRed, cdan, out razlog);
                }
                ciljDozvoljen = opisCilja != null;
                Cursor = ciljDozvoljen ? Cursors.Hand : Cursors.No;
                opisVucenja.Show(ciljDozvoljen ? (opisCilja.Length > 0 ? opisCilja : "Pusti ovde")
                                 : (razlog ?? "Ovde ne može (prošao / zaključan dan, potvrđen ili otkazan dan, ili bez plana).") + "\nEsc – odustani",
                                 this, e.X + Theme.Dp(16), e.Y + Theme.Dp(16));
                Invalidate();
                return;
            }
            RedPlanaTurnusa red; DateTime dan; CelijaPlana c; int dugme; bool desno;
            string t = null;
            if (Pogodi(e.Location, out red, out dan, out c, out dugme, out desno))
            {
                if (dugme >= 0) t = dugme == 0 ? "Pomak −1 od danas / sutra (dan ciklusa ranije)" : "Pomak +1 od danas / sutra (dan ciklusa kasnije)";
                else if (desno) t = red.DesnoOpis;
                else if (c != null) t = OpisCelije(dan, c, Uredjivanje);
                else if (dan != DateTime.MinValue) t = dan.ToString("dddd dd.MM.yyyy.", Srpski) + "\nNema plana.";
                else if (red != null)
                {
                    t = red.Opis ?? red.Naziv + (red.Turnus == null ? "" : "\n" + red.Turnus) + (red.Pomak.HasValue ? "\nPomak " + red.Pomak.Value + " (dan ciklusa na datum početka, od 0)" : "");
                    if (red.LekarskiOpis != null) t += "\n\n" + red.LekarskiOpis;
                }
            }
            if (t == poslednjiOpis) return;
            poslednjiOpis = t;
            opis.SetToolTip(this, t ?? "");
        }

        // Tooltip ćelije (isti tekst na Turnusima i u prozoru „Turnus radnika“): smena, status, odsustvo, kod kuće, ko i kada, upozorenja, poslednje promene.
        internal static string OpisCelije(DateTime dan, CelijaPlana c, bool uredjivanje)
        {
            string t;
            t = dan.ToString("dddd dd.MM.yyyy.", Srpski) + "\n";
            if (c.ZakljucanZahtevom != null) t += "🔒 " + c.ZakljucanZahtevom + "\n";   // 015
            foreach (ZahtevNaCekanju z in c.Zahtevi) t += z.Opis + "\n\n";   // 023
            if (c.NaPoziv)
            {
                t += "Na poziv – nema plana smena." + (string.IsNullOrEmpty(c.Opis017) ? "" : "\n" + c.Opis017);
                if (c.Upozorenja.Count > 0) t += "\n\nUpozorenje:\n" + string.Join("\n", c.Upozorenja.ToArray());
                if (uredjivanje && c.Zahtevi.Count > 0) t += "\n\nDesni klik – „Otvori zahtev“.";
                if (uredjivanje) t += "\n\nDesni klik – potvrdi radni dan / poništi potvrdu.";
                return t;
            }
            if (!string.IsNullOrEmpty(c.Opis017)) t += c.Opis017 + "\n";   // 017
            if (c.Odsustvo == TurnusPlan.Slava) t += "KRSNA SLAVA – radnik ne radi\nTurnus bi bio: ";
            else if (c.Odsustvo != null) t += "ODSUSTVO: " + (TurnusPlan.NazivOdsustva(c.Odsustvo) ?? c.Odsustvo) + " – radnik ne radi\nTurnus bi bio: ";
            t += c.Tekst + (c.Status == TurnusPlan.Planirano ? "" : " (" + TurnusPlan.NazivStatusa(c.Status) + ")");
            if (c.NocDanas != null) t += "\nNoćna " + c.NocCela + ": ovog dana " + c.NocDanas + ", nastavak sutra (u mesečnom zbiru 0,5 + 0,5)";
            if (c.NocOdJuce != null) t += "\nNastavak noćne od juče: " + c.NocOdJuce + " (cela smena " + c.NocCela + ")";
            if (c.Lekarski != null) t += "\n" + c.Lekarski + " (smena ostaje – ne preklapa se ± " + TurnusPlan.LekarskiRezervaSati + " h)";
            if (!string.IsNullOrEmpty(c.KodKuce)) t += "\n" + c.KodKuce;
            if (!string.IsNullOrEmpty(c.Opis)) t += "\n" + c.Opis;
            if (c.Neslaganje != null) t += "\n\nRučna izmena se ne slaže sa predlogom turnusa:\n" + c.Neslaganje;
            if (c.Upozorenja.Count > 0) t += "\n\nUpozorenje:\n" + string.Join("\n", c.Upozorenja.ToArray());
            if (uredjivanje && c.Status == TurnusPlan.Potvrdjeno) t += "\n\n" + PotvrdaSmene.PorukaZakljucano;
            else if (uredjivanje && c.ZakljucanZahtevom != null) t += "\n\nZaključano odobrenim zahtevom – ne menja se ni ručno ni preračunom.";
            else if (uredjivanje && c.Zakljucana) t += "\n\nZaključano (prošao ili potvrđen dan).";
            else if (uredjivanje && c.Odsustvo != null) t += "\n\nDan odsustva: smena se ne hvata i ne prevlači na ovaj dan.";
            else if (uredjivanje && c.Status == TurnusPlan.Planirano) t += "\n\nPrevuci: levo/desno – pomeranje; na drugog radnika – zamena.";
            if (uredjivanje && c.Zahtevi.Count > 0) t += "\nDesni klik – „Otvori zahtev“.";
            if (uredjivanje && !c.Zakljucana) t += "\nCtrl / Shift + klik – više dana radnika; desni klik – „Promeni u →“.";
            if (!string.IsNullOrEmpty(c.Promene)) t += "\n\n" + c.Promene;
            return t;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { opis.Dispose(); opisVucenja.Dispose(); podebljan?.Dispose(); }   // Mali je deljen (Theme keš)
            base.Dispose(disposing);
        }
    }

    // Legenda ispod gantograma plana.
    internal sealed class LegendaPlana : Control
    {
        internal LegendaPlana()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            Prolaz(e.Graphics, ClientSize.Width);
        }

        // 023: visina potrebna da se sve stavke vide na zadatoj širini.
        internal int PotrebnaVisina(int sirina) { return Prolaz(null, sirina); }

        // Raspored (i crtanje kada je g zadat); vraća visinu.
        private int Prolaz(Graphics g, int sirinaLegende)
        {
            int x = 4, y = 0;
            // Stavke se prelamaju u sledeći red kada ne staju.
            Action<string, Action<Rectangle>> stavka = (naziv, crtaj) =>
            {
                int sirina = 20 + TextRenderer.MeasureText(naziv, Font).Width + 12;
                if (x > 4 && x + sirina > sirinaLegende) { x = 4; y += Font.Height + 6; }
                if (g != null)
                {
                    crtaj(new Rectangle(x, y + 5, 16, 12));
                    TextRenderer.DrawText(g, naziv, Font, new Point(x + 20, y + 3), ForeColor);
                }
                x += sirina;
            };
            foreach (char t in "DNSKRO")
            {
                char tip = t;
                stavka(TurnusStavke.NazivTipa(tip) + (tip == TurnusStavke.OdmorIzNocne ? " (ON)" : ""), r => PrikazTurnusa.NacrtajKvadrat(g, r, tip, Theme.LinijaHover));
            }
            stavka("Nastavak noćne 00–07 (gore u ćeliji)", r =>
            {
                using (var b = new SolidBrush(PrikazTurnusa.BojaR)) g.FillRectangle(b, r);
                using (var b = new SolidBrush(PrikazTurnusa.BojaN)) g.FillRectangle(b, r.Left, r.Top, r.Width, r.Height / 2);
            });
            stavka("Dan ili noć (bez izbora)", r => PrikazTurnusa.NacrtajKvadrat(g, r, 'I', Theme.LinijaHover));
            stavka("Otkazano", r =>
            {
                using (var b = new SolidBrush(Color.FromArgb(90, PrikazTurnusa.BojaD))) g.FillRectangle(b, r);
                using (var p = new Pen(ColorTranslator.FromHtml("#D0302F"), 2)) { g.DrawLine(p, r.Left, r.Top, r.Right, r.Bottom); g.DrawLine(p, r.Left, r.Bottom, r.Right, r.Top); g.DrawRectangle(p, r); }
            });
            stavka("Potvrđeno", r =>
            {
                using (var b = new SolidBrush(PrikazTurnusa.BojaD)) g.FillRectangle(b, r);
                TextRenderer.DrawText(g, "✓", Font, new Point(r.Right - 9, r.Top - 3), ColorTranslator.FromHtml("#1E8E3E"));
            });
            stavka("Napomena", r =>
            {
                using (var b = new SolidBrush(PrikazTurnusa.BojaS)) g.FillRectangle(b, r);
                using (var b = new SolidBrush(ColorTranslator.FromHtml("#8A4FBF"))) g.FillPolygon(b, new[] { new Point(r.Left, r.Top), new Point(r.Left + 7, r.Top), new Point(r.Left, r.Top + 7) });
            });
            stavka("Prekršaj ograničenja (upozorenje)", r =>
            {
                using (var b = new SolidBrush(PrikazTurnusa.BojaN)) g.FillRectangle(b, r);
                using (var p = new Pen(ColorTranslator.FromHtml("#F08C00"), 2)) g.DrawRectangle(p, r);
            });
            stavka("Ručno ≠ predlog", r =>
            {
                using (var b = new SolidBrush(PrikazTurnusa.BojaD)) g.FillRectangle(b, r);
                using (var p = new Pen(PlanTurnusaPanel.BojaNeslaganja, 2)) g.DrawRectangle(p, r);
            });
            stavka("Ručno promenjen dan", r =>
            {
                using (var b = new SolidBrush(PrikazTurnusa.BojaN)) g.FillRectangle(b, r);
                PlanTurnusaPanel.NacrtajRucno(g, r);
            });
            stavka("Zahtev čeka odluku (GO? / SD?)", r =>
            {
                using (var b = new SolidBrush(PrikazTurnusa.BojaD)) g.FillRectangle(b, r);
                PlanTurnusaPanel.NacrtajSrafuruZahteva(g, r, "GO", 255);
                PlanTurnusaPanel.NacrtajOkvirZahteva(g, r, "GO", 255);
            });
            stavka("Danas", r => { using (var p = new Pen(ColorTranslator.FromHtml("#2F6FD0"), 2)) g.DrawRectangle(p, r); });
            stavka("D/N 0 = rupa", r =>
            {
                using (var b = new SolidBrush(Color.FromArgb(40, PlanTurnusaPanel.BojaRupe))) g.FillRectangle(b, r);
                using (var p = new Pen(PlanTurnusaPanel.BojaRupe)) g.DrawRectangle(p, r);
            });
            // Odsustva (OP_064).
            using (var mali = new Font(Font.FontFamily, 6f))
            {
                foreach (string kod in new[] { "GO", "SD", "LP", "BO", "OS", TurnusPlan.Slava, "IL" })
                {
                    string k = kod;
                    stavka(k == TurnusPlan.Slava ? "Krsna slava" : TurnusPlan.NazivOdsustva(k), r => PlanTurnusaPanel.NacrtajOdsustvo(g, new Rectangle(r.X, r.Y - 2, r.Width + 4, r.Height + 4), k, mali, 255));
                }
                stavka("Lekarski u delu dana (smena ostaje)", r =>
                {
                    using (var b = new SolidBrush(PrikazTurnusa.BojaD)) g.FillRectangle(b, r);
                    using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, r.Right - 9, r.Bottom - 6, 9, 6);
                    using (var p = new Pen(PlanTurnusaPanel.BojaLP)) g.DrawRectangle(p, r.Right - 9, r.Bottom - 6, 9, 6);
                });
            }
            stavka("Lekarski ističe ≤ 30 d", r => { using (var b = new SolidBrush(PlanTurnusaPanel.BojaIstice)) g.FillRectangle(b, r); });
            stavka("Lekarski istekao", r => { using (var b = new SolidBrush(PlanTurnusaPanel.BojaIstekao)) g.FillRectangle(b, r); });
            return y + Font.Height + 8;
        }
    }
}
