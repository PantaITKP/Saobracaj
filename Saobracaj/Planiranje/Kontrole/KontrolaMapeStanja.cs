using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Kontrole
{
    // Objekat koji JavaScript mape stanja zove kao window.external.
    [ComVisible(true)]
    public sealed class MostMapeStanja
    {
        private readonly KontrolaMapeStanja mapa;
        internal MostMapeStanja(KontrolaMapeStanja mapa) { this.mapa = mapa; }
        public void Klik(string kljuc) { mapa.JsKlik(kljuc, false); }
        public void Dvoklik(string kljuc) { mapa.JsKlik(kljuc, true); }
        public void Taster(int kod) { mapa.JsTaster(kod); }
    }

    // Pruga na karti: tačke svake veze u oba smera, da se nađe mesto po pređenom delu.
    internal sealed class GeometrijaMreze
    {
        private sealed class Linija
        {
            internal int A;
            internal double[][] Tacke, Nazad;
        }

        private readonly Dictionary<int, Linija> veze = new Dictionary<int, Linija>();
        private readonly Dictionary<int, double[]> stanice;

        internal GeometrijaMreze(DataTable mreza, Dictionary<int, double[]> koordinate, IEnumerable<VezaMreze> kontekst)
        {
            stanice = koordinate;
            Dictionary<int, VezaMreze> k = kontekst.GroupBy(v => v.ID).ToDictionary(g => g.Key, g => g.First());
            foreach (DataRow r in mreza.Rows)
            {
                int id = Convert.ToInt32(r["ID"]);
                VezaMreze v;
                if (!k.TryGetValue(id, out v)) continue;
                double[] a = Tacka(r, "LatA", "LonA"), b = Tacka(r, "LatB", "LonB");
                double[][] t = r.IsNull("GeomWKT") ? new[] { a, b } : Regex.Matches(Convert.ToString(r["GeomWKT"]), @"(-?\d+(?:\.\d+)?)\s+(-?\d+(?:\.\d+)?)").Cast<Match>().Select(m => new[] { double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) }).ToArray();
                if (t.Length < 2 || t.Any(q => q == null)) continue;
                // Geometrija može da ide i od B ka A.
                if (a != null && b != null && Razmak(t[0], a) + Razmak(t[t.Length - 1], b) > Razmak(t[0], b) + Razmak(t[t.Length - 1], a)) Array.Reverse(t);
                veze[id] = new Linija { A = v.A, Tacke = t, Nazad = t.Reverse().ToArray() };
            }
        }

        private static double[] Tacka(DataRow r, string lat, string lon) { return r.IsNull(lat) || r.IsNull(lon) ? null : new[] { Convert.ToDouble(r[lat]), Convert.ToDouble(r[lon]) }; }

        private static double Razmak(double[] a, double[] b)
        {
            double x = (b[1] - a[1]) * Math.Cos((a[0] + b[0]) * Math.PI / 360), y = b[0] - a[0];
            return Math.Sqrt(x * x + y * y);
        }

        internal double[] Stanica(int? id) { double[] t; return id.HasValue && stanice.TryGetValue(id.Value, out t) ? t : null; }

        // Tačke deonice u smeru vožnje; bez geometrije prava između stanica.
        internal double[][] Tacke(int? veza, int od, int doS)
        {
            Linija l;
            if (veza.HasValue && veze.TryGetValue(veza.Value, out l)) return l.A == od ? l.Tacke : l.Nazad;
            double[] a = Stanica(od), b = Stanica(doS);
            return a == null || b == null ? new double[0][] : new[] { a, b };
        }

        // Mesto na deonici i koliko je njenih tačaka već pređeno.
        internal double[] Mesto(MestoUTrenutku m, out int predjeno)
        {
            predjeno = 0;
            if (!m.Krece) return Stanica(m.OdID);
            double[][] t = Tacke(m.VezaID, m.OdID.Value, m.DoID.Value);
            if (t.Length < 2) return Stanica(m.OdID) ?? Stanica(m.DoID);
            double ukupno = 0;
            for (int i = 1; i < t.Length; i++) ukupno += Razmak(t[i - 1], t[i]);
            double cilj = ukupno * m.Deo, d = 0;
            for (int i = 1; i < t.Length; i++)
            {
                double x = Razmak(t[i - 1], t[i]);
                if (d + x >= cilj || i == t.Length - 1)
                {
                    double u = x <= 0 ? 0 : Math.Min(1, (cilj - d) / x);
                    predjeno = i;
                    return new[] { t[i - 1][0] + (t[i][0] - t[i - 1][0]) * u, t[i - 1][1] + (t[i][1] - t[i - 1][1]) * u };
                }
                d += x;
            }
            return t[t.Length - 1];
        }
    }

    // Mapa plana u izabranom trenutku (dorada v6, 3.2): isti način crtanja kao KontrolaMapePlana (Leaflet u WebBrowser-u, IE11), a znakovi se pomeraju.
    // Pri pomeranju vremena stranici se šalju samo položaji; put, natpis i zatvori samo kad se promene.
    internal sealed class KontrolaMapeStanja : Panel
    {
        private readonly WebBrowser web = new WebBrowser { Dock = DockStyle.Fill, ScriptErrorsSuppressed = true, WebBrowserShortcutsEnabled = false, IsWebBrowserContextMenuEnabled = false, AllowWebBrowserDrop = false };
        private readonly Dictionary<string, string> poslato = new Dictionary<string, string>();
        private readonly Dictionary<string, string> putevi = new Dictionary<string, string>();
        private GeometrijaMreze geo;
        private DataTable mreza;
        private string poslatiZatvori, poslatIzbor;
        private bool spremna, uklopljena;
        private PrikazGrafike prikaz;
        private List<ZatvorUVremenu> zatvori = new List<ZatvorUVremenu>();
        private IzborGrafike izbor;
        private StanjeUTrenutku stanje;

        internal event Action<IzborGrafike> Izabrano;
        internal event Action<IzborGrafike> Dvoklik;
        internal event Action<Keys> Taster;

        internal KontrolaMapeStanja()
        {
            Controls.Add(web);
            web.DocumentCompleted += (s, e) =>
            {
                // Bez interneta (nema ni Leaflet-a) stranica nema funkcije, a traka i tabla rade dalje.
                spremna = Equals(Zovi("spremna"), 1);
                Zaboravi();
                if (spremna) { Uklopi(false); Posalji(); }
            };
        }

        private void Zaboravi() { poslato.Clear(); putevi.Clear(); poslatiZatvori = poslatIzbor = null; }

        internal void JsKlik(string kljuc, bool dva)
        {
            int id;
            if (string.IsNullOrEmpty(kljuc) || !int.TryParse(kljuc.Substring(1), out id)) return;
            var i = new IzborGrafike(kljuc[0] == 'l' ? VrstaIzbora.Lokomotiva : kljuc[0] == 'a' ? VrstaIzbora.Auto : VrstaIzbora.Covek, id);
            Action<IzborGrafike> d = dva ? Dvoklik : Izabrano;
            if (d != null && IsHandleCreated) BeginInvoke(new Action(() => d(i)));
        }

        internal void JsTaster(int kod) { if (Taster != null && IsHandleCreated) BeginInvoke(new Action(() => Taster((Keys)kod))); }

        internal void Prikazi(PrikazGrafike p, DataTable veze, GeometrijaMreze geometrija, List<ZatvorUVremenu> zatvoreno)
        {
            bool nova = veze != mreza;
            prikaz = p;
            geo = geometrija;
            zatvori = zatvoreno;
            if (nova)
            {
                mreza = veze;
                spremna = uklopljena = false;
                web.ObjectForScripting = new MostMapeStanja(this);
                web.DocumentText = Html(veze);
                return;
            }
            // Isti ključ puta u drugoj verziji plana može da znači drugi put.
            putevi.Clear();
            poslatIzbor = null;
            if (!uklopljena) Uklopi(false);
        }

        internal void Istakni(IzborGrafike i) { izbor = i; Posalji(); }

        internal void Postavi(StanjeUTrenutku s) { stanje = s; Posalji(); }

        // Sve lokomotive i putevi plana u prozor.
        internal void Uklopi(bool rucno)
        {
            if (!spremna || prikaz == null) return;
            var t = prikaz.Plan.Zadaci.Where(z => z.Voznja).SelectMany(z => new[] { z.OdID, z.DoID }.Concat(z.Deonice.Select(d => d.DoID))).Concat(prikaz.Automobili.SelectMany(a => a.Voznje).SelectMany(v => v.Mesta).Select(q => q.StanicaID)).Distinct().Select(id => geo.Stanica(id)).Where(q => q != null).ToList();
            if (t.Count == 0) return;
            uklopljena = true;
            Zovi("uklopi", Json(new[] { new[] { t.Min(q => q[0]), t.Min(q => q[1]) }, new[] { t.Max(q => q[0]), t.Max(q => q[1]) } }));
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (spremna) Zovi("velicina");
        }

        private object Zovi(string funkcija, params object[] argumenti)
        {
            if (web.Document == null) return null;
            try { return web.Document.InvokeScript(funkcija, argumenti); }
            catch (Exception) { return null; }
        }

        private static string Json(object o) { return Newtonsoft.Json.JsonConvert.SerializeObject(o); }
        private static string Tekst(string s) { return (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace("\"", "&quot;").Replace("\n", "<br>"); }

        // ---------- stanje na mapi ----------

        private sealed class Znak
        {
            public string k, h;             // ključ; sadržaj samo kad se promenio
            public double a, o;
            public int z;                   // iznad ostalih
            public string p;                // ključ puta
            public object t;                // tačke puta, samo prvi put
            public string b;                // boja puta
            public int n;                   // pređenih tačaka puta
            public int s;                   // 1 = drumski put
            public int x;                   // izbledi
        }

        private void Posalji()
        {
            if (!spremna || prikaz == null || stanje == null) return;
            var l = new List<Znak>();
            var uStanici = new SortedDictionary<int, List<KeyValuePair<int, string>>>();
            Action<int?, int, string> dodaj = (st, red, html) =>
            {
                if (geo.Stanica(st) == null) return;
                List<KeyValuePair<int, string>> q;
                if (!uStanici.TryGetValue(st.Value, out q)) uStanici[st.Value] = q = new List<KeyValuePair<int, string>>();
                q.Add(new KeyValuePair<int, string>(red, html));
            };
            var vidljive = new HashSet<int>(prikaz.Lokomotive);
            foreach (StanjeLokomotive s in stanje.Lokomotive.Where(q => vidljive.Contains(q.LokomotivaID)))
            {
                bool jako = izbor.Nista || izbor.Vrsta == VrstaIzbora.Lokomotiva && izbor.ID == s.LokomotivaID || izbor.Vrsta == VrstaIzbora.Covek && s.VozacID == izbor.ID;
                string html = Lokomotiva(s, jako);
                if (!s.Mesto.Krece) { dodaj(s.Mesto.OdID, 0, html); continue; }
                int n;
                double[] m = geo.Mesto(s.Mesto, out n);
                if (m == null) continue;
                var x = new Znak { k = "l" + s.LokomotivaID, a = m[0], o = m[1], z = 600, h = html, x = jako ? 0 : 1, b = BojeGrafike.Html(s.Rad == RadLokomotive.Rezi ? BojeGrafike.Rezi : BojeGrafike.Voz) };
                // Put crta samo vučna: lokomotiva koja se prevozi ide istim putem.
                if (!s.PreveziSe && s.Zadatak.Deonice.Count > 0) Put(x, "z" + s.Zadatak.RB, () => TackePuta(s.Zadatak), PocetakDeonice(s.Zadatak, s.Mesto.Deonica) + n);
                else if (!s.PreveziSe) Put(x, "z" + s.Zadatak.RB, () => geo.Tacke(null, s.Zadatak.OdID, s.Zadatak.DoID), 1);
                l.Add(x);
            }
            var autoVidljiv = new HashSet<int>(prikaz.Automobili.Select(q => q.Kljuc));
            var parkirani = new Dictionary<int, List<KeyValuePair<string, string>>>();
            foreach (StanjeAuta s in stanje.Automobili.Where(q => autoVidljiv.Contains(q.Kljuc)))
            {
                AutoUPlanu a = prikaz.Automobili.First(q => q.Kljuc == s.Kljuc);
                bool jako = izbor.Nista || (izbor.Vrsta != VrstaIzbora.Covek || s.Voznja != null) && prikaz.Istaknut(izbor, a, s.Voznja);
                string html = "<span class='" + (s.Mesto.Krece ? "na " : "") + "au" + (jako ? "" : " bl") + "' data-k='a" + s.Kljuc + "' title=\"" + Tekst(s.Voznja == null ? "Automobil " + s.Oznaka : prikaz.Opis(a, s.Voznja)).Replace("<br>", "&#10;") + "\">" + Tekst(s.Oznaka) + (s.Voznja == null ? "" : " · " + s.Ljudi) + "</span>";
                if (!s.Mesto.Krece)
                {
                    // Svoj automobil van vožnje nije zanimljiv, a više službenih u istoj stanici je jedan red.
                    if (s.Voznja != null || !izbor.Nista && jako) dodaj(s.Mesto.OdID, 1, html);
                    else if (s.Kljuc > 0 && s.Mesto.OdID.HasValue)
                    {
                        List<KeyValuePair<string, string>> q;
                        if (!parkirani.TryGetValue(s.Mesto.OdID.Value, out q)) parkirani[s.Mesto.OdID.Value] = q = new List<KeyValuePair<string, string>>();
                        q.Add(new KeyValuePair<string, string>(s.Oznaka, html));
                    }
                    continue;
                }
                int n;
                double[] m = geo.Mesto(s.Mesto, out n);
                if (m == null) continue;
                var x = new Znak { k = "a" + s.Kljuc, a = m[0], o = m[1], z = 400, h = html, x = jako ? 0 : 1, b = BojeGrafike.Html(BojeGrafike.Auto), s = 1 };
                int deo = s.Voznja.Mesta.FindIndex(q => q.StanicaID == s.Mesto.OdID && q.Polazak <= stanje.Vreme && s.Voznja.Mesta.IndexOf(q) < s.Voznja.Mesta.Count - 1);
                Put(x, "v" + s.Voznja.RB, () => s.Voznja.Mesta.Select(q => geo.Stanica(q.StanicaID)).Where(q => q != null).ToArray(), Math.Max(0, deo) + 1);
                l.Add(x);
            }
            foreach (KeyValuePair<int, List<KeyValuePair<string, string>>> g in parkirani)
                dodaj(g.Key, 1, g.Value.Count == 1 ? g.Value[0].Value : "<span class='au" + (izbor.Nista ? "" : " bl") + "' title=\"" + Tekst(string.Join(", ", g.Value.Select(q => q.Key))) + "\">automobila: " + g.Value.Count + "</span>");
            var ljudi = new HashSet<int>(prikaz.Ljudi.Select(q => q.DeSifra));
            ljudi.ExceptWith(stanje.Lokomotive.Where(q => q.VozacID.HasValue && vidljive.Contains(q.LokomotivaID)).Select(q => q.VozacID.Value));
            foreach (StanjeCoveka s in stanje.Ljudi.Where(q => ljudi.Contains(q.DeSifra) && !q.Mesto.Krece && (q.Rad == RadCoveka.Ceka || q.Rad == RadCoveka.BezPrevoza || q.Rad == RadCoveka.Radi)))
            {
                bool jako = izbor.Nista || prikaz.Istaknut(izbor, s.DeSifra);
                string sta = s.Rad == RadCoveka.Ceka ? "čeka" : s.Rad == RadCoveka.Radi ? "radi" : "nema prevoza";
                dodaj(s.Mesto.OdID, 2, "<span class='co" + (s.Rad == RadCoveka.BezPrevoza ? " pr" : "") + (jako ? "" : " bl") + "' data-k='c" + s.DeSifra + "' title=\"" + Tekst(s.Osoba) + "\">" + Tekst(PrikazGrafike.Prezime(s.Osoba)) + " " + sta + "</span>");
            }
            foreach (KeyValuePair<int, List<KeyValuePair<int, string>>> g in uStanici)
            {
                double[] m = geo.Stanica(g.Key);
                l.Add(new Znak { k = "s" + g.Key, a = m[0], o = m[1], z = 200, h = "<i class='st'></i><div class='na sp'><b>" + Tekst(prikaz.Naziv(g.Key)) + "</b>" + string.Join("", g.Value.OrderBy(q => q.Key).Select(q => "<div>" + q.Value + "</div>")) + "</div>" });
            }
            var tu = new HashSet<string>(l.Select(q => q.k));
            foreach (string k in poslato.Keys.Where(q => !tu.Contains(q)).ToList()) poslato.Remove(k);
            // Znak koji je sišao sa puta gubi i put, pa se za sledeću vožnju šalje ponovo.
            foreach (string k in putevi.Keys.Except(l.Where(q => q.p != null).Select(q => q.k)).ToList()) putevi.Remove(k);
            foreach (Znak x in l)
            {
                string bilo;
                if (poslato.TryGetValue(x.k, out bilo) && bilo == x.h) x.h = null; else poslato[x.k] = x.h;
                x.a = Math.Round(x.a, 5);
                x.o = Math.Round(x.o, 5);
            }
            Zovi("stanje", Json(l));
            PosaljiZatvore();
            PosaljiIzbor();
        }

        private void Put(Znak x, string kljuc, Func<double[][]> tacke, int predjeno)
        {
            x.p = kljuc;
            x.n = predjeno;
            string vlasnik;
            if (putevi.TryGetValue(x.k, out vlasnik) && vlasnik == kljuc) return;
            putevi[x.k] = kljuc;
            x.t = tacke();
        }

        private double[][] TackePuta(ZadatakPlana z) { return z.Deonice.SelectMany(d => geo.Tacke(d.VezaID, d.OdID, d.DoID)).ToArray(); }
        private int PocetakDeonice(ZadatakPlana z, int i) { return z.Deonice.Take(i).Sum(d => geo.Tacke(d.VezaID, d.OdID, d.DoID).Length); }

        // Voz je pun pravougaonik, reži isprekidan okvir, stajanje siva pilula, a manevra dvostruki okvir. Crveno je samo bez mašinovođe.
        private string Lokomotiva(StanjeLokomotive s, bool jako)
        {
            string klasa = s.Rad == RadLokomotive.Voz ? "vo" : s.Rad == RadLokomotive.Rezi ? "re" : s.Rad == RadLokomotive.Manevra ? "ma" : "sj";
            string ko = s.BezVozaca ? "bez mašinovođe" : PrikazGrafike.Prezime(s.Vozac);
            string opis = s.Zadatak != null && !s.Zadatak.Stajanje ? prikaz.Opis(s.Zadatak) : prikaz.Lok(s.LokomotivaID) + " stoji u st. " + prikaz.Naziv(s.Mesto.OdID) + (s.Sledeci == null ? "" : "\nSledeće: " + s.Sledeci.Polazak.ToString("dd.MM. HH:mm") + " " + prikaz.Relacija(s.Sledeci));
            return (s.Mesto.Krece ? "<i class='t" + klasa + "'></i>" : "") + "<span class='" + (s.Mesto.Krece ? "na " : "") + "lk " + klasa + (s.BezVozaca ? " pr" : "") + (jako ? "" : " bl") + "' data-k='l" + s.LokomotivaID + "' title=\"" + Tekst(opis).Replace("<br>", "&#10;") + "\">" + Tekst(prikaz.Lok(s.LokomotivaID)) + (string.IsNullOrEmpty(ko) ? "" : " " + Tekst(ko)) + (s.PreveziSe ? " (prevozi se)" : "") + "</span>";
        }

        private void PosaljiZatvore()
        {
            string js = Json(zatvori.Where(z => z.Od <= stanje.Vreme && z.Do > stanje.Vreme).GroupBy(z => z.VezaID).Select(g => new { v = g.Key, c = g.Any(q => q.Ceo) ? 1 : 0, t = Tekst(string.Join("\n", g.Select(q => q.Opis).Distinct())) }));
            if (js == poslatiZatvori) return;
            poslatiZatvori = js;
            Zovi("zatvori", js);
        }

        // Ceo put izabrane lokomotive, čoveka ili automobila.
        private void PosaljiIzbor()
        {
            string kljuc = izbor.Vrsta + ":" + izbor.ID;
            if (kljuc == poslatIzbor) return;
            poslatIzbor = kljuc;
            var l = new List<object>();
            if (!izbor.Nista)
            {
                foreach (ZadatakPlana z in prikaz.Plan.Zadaci.Where(q => q.Voznja && q.OdID != q.DoID && prikaz.Istaknut(izbor, q)))
                    l.Add(new { t = z.Deonice.Count > 0 ? TackePuta(z) : geo.Tacke(null, z.OdID, z.DoID), b = BojeGrafike.Html(z.Vrsta == VrstaZadatka.Rezi ? BojeGrafike.Rezi : BojeGrafike.Voz), r = z.Vrsta == VrstaZadatka.Rezi ? 1 : 0, o = Tekst(prikaz.Opis(z)) });
                foreach (AutoUPlanu a in prikaz.Stanje.Automobili)
                    foreach (VoznjaAuta v in a.Voznje.Where(q => prikaz.Istaknut(izbor, a, q)))
                        l.Add(new { t = v.Mesta.Select(q => geo.Stanica(q.StanicaID)).Where(q => q != null).ToArray(), b = BojeGrafike.Html(BojeGrafike.Auto), r = 2, o = Tekst(prikaz.Opis(a, v)) });
            }
            Zovi("izbor", Json(l));
        }

        // ---------- stranica ----------

        private static string JsTekst(object o) { return Convert.ToString(o).Trim().Replace("\\", "\\\\").Replace("'", "\\'").Replace("<", "&lt;"); }

        private static string TackeVeze(DataRow r)
        {
            var n = CultureInfo.InvariantCulture;
            if (r.IsNull("GeomWKT")) return "[[" + Convert.ToDouble(r["LatA"]).ToString(n) + "," + Convert.ToDouble(r["LonA"]).ToString(n) + "],[" + Convert.ToDouble(r["LatB"]).ToString(n) + "," + Convert.ToDouble(r["LonB"]).ToString(n) + "]]";
            return "[" + string.Join(",", Regex.Matches(Convert.ToString(r["GeomWKT"]), @"(-?\d+(?:\.\d+)?)\s+(-?\d+(?:\.\d+)?)").Cast<Match>().Select(m => "[" + m.Groups[2].Value + "," + m.Groups[1].Value + "]")) + "]";
        }

        private static string Html(DataTable veze)
        {
            var v = new StringBuilder();
            foreach (DataRow r in veze.Rows)
                v.Append("[").Append(Convert.ToInt32(r["ID"])).Append(",'").Append(JsTekst(r["NazivA"])).Append(" – ").Append(JsTekst(r["NazivB"])).Append("',").Append(TackeVeze(r)).Append("],");
            string voz = BojeGrafike.Html(BojeGrafike.Voz), rezi = BojeGrafike.Html(BojeGrafike.Rezi), stoji = BojeGrafike.Html(BojeGrafike.Stoji), manevra = BojeGrafike.Html(BojeGrafike.Manevra), auto = BojeGrafike.Html(BojeGrafike.Auto), problem = BojeGrafike.Html(BojeGrafike.Problem);
            // WebBrowser radi kao IE11, zato je ovde ES5.
            return "<!doctype html><html><head><meta charset='utf-8'><meta http-equiv='X-UA-Compatible' content='IE=edge'>" +
                "<link rel='stylesheet' href='https://unpkg.com/leaflet@1.7.1/dist/leaflet.css'><script src='https://unpkg.com/leaflet@1.7.1/dist/leaflet.js'></script>" +
                "<style>html,body,#m{height:100%;margin:0}.leaflet-div-icon.ikona{background:none;border:none;width:0!important;height:0!important}.opis{white-space:normal;width:300px;font:12px sans-serif}" +
                ".ikona span{display:inline-block;font:bold 11px sans-serif;white-space:nowrap;cursor:pointer;padding:1px 5px}" +
                ".ikona>.na{position:absolute;left:9px;top:2px}.ikona>i{position:absolute;display:block}.ikona>i.vo2{left:0;top:0;height:1px;background:#35282C;opacity:.6;transform-origin:0 0}" +
                ".lk{border:2px solid " + voz + "}.vo{background:" + voz + ";color:#fff;border-radius:2px}.re{background:#fff;color:" + rezi + ";border:2px dashed " + rezi + ";border-radius:2px}" +
                ".sj{background:#EFEDE9;color:#35282C;border:1px solid " + stoji + ";border-radius:10px}.ma{background:#fff;color:" + manevra + ";border:3px double " + manevra + "}" +
                ".tvo{left:-7px;top:-7px;width:12px;height:12px;background:" + voz + ";border:1px solid #fff}.tre{left:-6px;top:-6px;width:9px;height:9px;background:#fff;border:2px solid " + rezi + ";transform:rotate(45deg)}" +
                ".ikona span.pr{border-color:" + problem + ";box-shadow:0 0 0 2px " + problem + "}" +
                ".au{background:" + auto + ";color:#fff;border:1px solid #fff;border-radius:9px}.ikona .co{font-weight:normal;color:#35282C;padding:0 3px}.ikona .co.pr{color:" + problem + ";font-weight:bold;box-shadow:none}" +
                ".st{left:-5px;top:-5px;width:8px;height:8px;border-radius:5px;background:#fff;border:2px solid #35282C}" +
                ".sp{background:rgba(255,255,255,.88);border:1px solid #B7ABA8;border-radius:3px;padding:1px 3px 2px;white-space:nowrap}.sp b{font:bold 11px sans-serif;color:#6D6163}.sp div{margin-top:1px}" +
                ".bl{opacity:.28}</style></head><body><div id='m'></div><script>" +
                "var m=L.map('m',{preferCanvas:true,zoomSnap:0.5,keyboard:false,doubleClickZoom:false}).setView([44.2,20.9],7);" +
                "L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png',{attribution:'&copy; OpenStreetMap contributors',opacity:0.55}).addTo(m);" +
                "var v=[" + v + "],l={},i;for(i=0;i<v.length;i++){l[v[i][0]]=v[i][2];L.polyline(v[i][2],{color:'#A79E9B',weight:1.5}).bindTooltip(v[i][1],{sticky:true}).addTo(m);}" +
                // Putevi koji se menjaju imaju svoj sloj; mreža, zatvori i izbor su u zajedničkoj slici, koja se pri pomeranju ne crta ponovo.
                "m.createPane('putevi').style.zIndex=450;var sp=L.svg({pane:'putevi'});" +
                "var zat=L.layerGroup().addTo(m),izb=L.layerGroup().addTo(m),zn={};" +
                "function spremna(){return 1;}function velicina(){m.invalidateSize();return 1;}function uklopi(js){m.invalidateSize();m.fitBounds(L.latLngBounds(JSON.parse(js)).pad(0.06));return 1;}" +
                "function skiniPut(x){if(x.pp){m.removeLayer(x.pp);m.removeLayer(x.po);x.pp=x.po=null;x.p=null;}}" +
                "function stanje(js){var a=JSON.parse(js),tu={},j,d,x,k;for(j=0;j<a.length;j++){d=a[j];tu[d.k]=1;x=zn[d.k];" +
                "if(!x){x=zn[d.k]={m:L.marker([d.a,d.o],{icon:L.divIcon({className:'ikona',html:d.h||'',iconSize:[0,0]}),zIndexOffset:d.z}).addTo(m),a:d.a,o:d.o};}" +
                "else{if(d.h!==null){var e=x.m.getElement();if(e)e.innerHTML=d.h;x.w=0;}if(x.a!==d.a||x.o!==d.o){x.a=d.a;x.o=d.o;x.m.setLatLng([d.a,d.o]);}}" +
                "if(d.p){if(d.t){skiniPut(x);x.t=d.t;x.p=d.p;x.po=L.polyline(d.t,{renderer:sp,pane:'putevi',color:d.b,weight:d.s?2:3,dashArray:d.s?'2,7':'7,7',interactive:false}).addTo(m);x.pp=L.polyline([],{renderer:sp,pane:'putevi',color:d.b,weight:d.s?3:5,interactive:false}).addTo(m);}" +
                "if(x.t&&x.pp){var c=[d.a,d.o];x.pp.setLatLngs(x.t.slice(0,d.n).concat([c]));if(x.x!==d.x){x.x=d.x;x.pp.setStyle({opacity:d.x?.2:.9});x.po.setStyle({opacity:d.x?.2:.9});}}}else skiniPut(x);}" +
                "for(k in zn)if(!tu[k]){skiniPut(zn[k]);m.removeLayer(zn[k].m);delete zn[k];}rasporedi();return 1;}" +
                // Natpisi se ne preklapaju: svaki zadržava svoje mesto dok može, inače se traži prvo slobodno, sve dalje od tačke; dalji je sa njom spojen crtom.
                "var kan=[];for(i=0;i<9;i++)for(var u=0;u<12;u++)kan.push([(26+i*30)*Math.cos(u*Math.PI/6),(26+i*30)*Math.sin(u*Math.PI/6)]);" +
                "function mesto(c,w,h){if(c==0)return[9,2];if(c==1)return[9,-h-2];if(c==2)return[-w-9,2];if(c==3)return[-w-9,-h-2];var q=kan[c-4];return[q[0]>8?q[0]:q[0]<-8?q[0]-w:-w/2,q[1]>8?q[1]:q[1]<-8?q[1]-h:-h/2];}" +
                "function rasporedi(){var red=[],k,x,j,c,z=[],vel=m.getSize();for(k in zn){x=zn[k];var e=x.m.getElement(),n=e?e.querySelector('.na'):null;if(!n)continue;if(!x.w){x.w=n.offsetWidth;x.h=n.offsetHeight;x.v=-1;}x.n=n;x.e=e;x.q=m.latLngToContainerPoint([x.a,x.o]);if(x.q.x<-50||x.q.y<-50||x.q.x>vel.x+50||x.q.y>vel.y+50)continue;x.r=k.charAt(0)=='l'?0:k.charAt(0)=='s'?1:2;red.push(x);z.push([x.q.x-6,x.q.y-6,x.q.x+6,x.q.y+6]);}" +
                "red.sort(function(a,b){return a.r-b.r||a.q.y-b.q.y||a.q.x-b.q.x;});" +
                "function slobodno(x,c,uz){var p=mesto(c,x.w,x.h),l=x.q.x+p[0],t=x.q.y+p[1],d=l+x.w,o=t+x.h;if(uz&&(l<0||t<0||d>vel.x||o>vel.y))return null;for(var j=0;j<z.length;j++){var y=z[j];if(l<y[2]+2&&d>y[0]-2&&t<y[3]+2&&o>y[1]-2)return null;}return[l,t,d,o];}" +
                "for(j=0;j<red.length;j++){x=red[j];var m1=x.c===undefined?null:slobodno(x,x.c,1),nc=x.c;if(!m1)for(c=0;c<4+kan.length&&!m1;c++){m1=slobodno(x,c,1);nc=c;}if(!m1){nc=0;m1=[x.q.x+9,x.q.y+2,x.q.x+9+x.w,x.q.y+2+x.h];}z.push(m1);" +
                "if(nc!==x.c||x.v!==x.w){x.c=nc;x.v=x.w;var p=mesto(nc,x.w,x.h);x.n.style.left=Math.round(p[0])+'px';x.n.style.top=Math.round(p[1])+'px';var s=x.e.querySelector('.vo2');if(s)x.e.removeChild(s);" +
                "if(nc>3){var bx=Math.max(p[0],Math.min(0,p[0]+x.w)),by=Math.max(p[1],Math.min(0,p[1]+x.h)),du=Math.sqrt(bx*bx+by*by);s=document.createElement('i');s.className='vo2';s.style.width=du+'px';s.style.transform='rotate('+Math.atan2(by,bx)+'rad)';x.e.insertBefore(s,x.e.firstChild);}}}}" +
                "m.on('zoomend moveend resize',rasporedi);" +
                "function zatvori(js){zat.clearLayers();var a=JSON.parse(js);for(var j=0;j<a.length;j++){var d=a[j],p=l[d.v];if(!p)continue;var b=d.c?'" + KontrolaMapePlana.BojaZatvora + "':'" + KontrolaMapePlana.BojaKoloseka + "';" +
                "L.polyline(p,{color:b,weight:13,opacity:0.45,lineCap:'butt'}).bindTooltip(d.t,{sticky:true,className:'opis'}).addTo(zat);L.circleMarker(p[Math.floor(p.length/2)],{radius:6,color:b,weight:3,fillColor:'#FFFFFF',fillOpacity:1}).bindTooltip(d.t,{className:'opis'}).addTo(zat);}return 1;}" +
                "function izbor(js){izb.clearLayers();var a=JSON.parse(js);for(var j=0;j<a.length;j++){var d=a[j];if(d.t.length<2)continue;L.polyline(d.t,{color:d.b,weight:d.r==2?3:7,opacity:.55,dashArray:d.r==1?'11,8':d.r==2?'3,7':null}).bindTooltip(d.o,{sticky:true,className:'opis'}).addTo(izb);}return 1;}" +
                "function kljuc(e){var t=e.target||e.srcElement;while(t&&t.getAttribute){var k=t.getAttribute('data-k');if(k)return k;t=t.parentNode;}return null;}" +
                "document.getElementById('m').addEventListener('click',function(e){var k=kljuc(e);if(k)window.external.Klik(k);},true);" +
                "document.getElementById('m').addEventListener('dblclick',function(e){var k=kljuc(e);if(k)window.external.Dvoklik(k);},true);" +
                "document.onkeydown=function(e){if(e.keyCode==27||e.keyCode==32||e.keyCode==37||e.keyCode==39){window.external.Taster(e.keyCode);return false;}};" +
                "</script></body></html>";
        }
    }
}
