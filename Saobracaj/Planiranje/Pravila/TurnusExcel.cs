using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Saobracaj.Planiranje.Pravila
{
    // Jedan radnik iz Excel tabele turnusa (dva reda: gornji i donji).
    internal sealed class TurnusExcelRadnik
    {
        internal string Stanica;
        // MASINOVODJA ili POMOCNIK (pomoćnik mašinovođe se raspoređuje nezavisno).
        internal string Uloga;
        internal string Ime;
        internal string Serije;
        internal int Red;
        // Dva imena u jednom redu („Mrkić Đorđe /Radošev Dušan“): osoba se bira ručno.
        internal bool DvaImena;
        // Prvi dan sa 12 u gornjem redu.
        internal DateTime? PrvaDnevna;
        // Početak ciklusa za dodelu turnusa: prva dnevna pomerena unazad za ceo broj ciklusa, na prvi dan meseca ili ranije,
        // da generisani mesec bude ceo (noćna 1. u mesecu iz ciklusa koji je počeo u prethodnom mesecu).
        internal DateTime? Od;
        // Oznaka po danu meseca: D dnevna, N noćna, E kraj noćne (6 u gornjem redu), - prazno, ili tekst iz ćelije (odsustvo, pregled...).
        internal readonly SortedDictionary<int, string> Dani = new SortedDictionary<int, string>();
        // Odsustva i pregledi iz teksta ćelija (G.O., slava, L.P.); vode se u Odsustvima, ne uvoze se.
        internal readonly List<string> Odsustva = new List<string>();
        // Dani koji se ne poklapaju sa obrascem (npr. dodatna noćna umesto kolege); ne upisuju se kao smene.
        internal readonly List<string> Odstupanja = new List<string>();
    }

    internal sealed class TurnusExcelRezultat
    {
        internal int Godina;
        internal int Mesec;
        internal readonly List<string> Stanice = new List<string>();
        internal readonly List<TurnusExcelRadnik> Radnici = new List<TurnusExcelRadnik>();
        internal readonly List<string> Upozorenja = new List<string>();
        internal DateTime PrviDan { get { return new DateTime(Godina, Mesec, 1); } }
    }

    // Uvoz Excel tabele turnusa mašinovođa (ZADATAK_TURNUS_GANTOGRAM.md, odeljak 4): blokovi po stanicama, u bloku red uloge
    // sa brojevima dana, pa dva reda po radniku. Čita se poslednji (tekući) mesec u listu; kolone 25–30 levo su prethodni meseci.
    internal static class TurnusExcel
    {
        internal const string Obrazac = "D,N,-,-";
        internal const string UlogaMasinovodja = "MASINOVODJA";
        internal const string UlogaPomocnik = "POMOCNIK";

        private static readonly string[] Meseci = { "JANUAR", "FEBRUAR", "MART", "APRIL", "MAJ", "JUN", "JUL", "AVGUST", "SEPTEMBAR", "OKTOBAR", "NOVEMBAR", "DECEMBAR" };
        private static readonly Regex MesecGodina = new Regex(@"^\s*(" + string.Join("|", Meseci) + @")\b\D*(\d{4})", RegexOptions.IgnoreCase);

        private sealed class Zaglavlje
        {
            internal int Red, Kolona, Mesec, Godina;
            internal string Stanica;
        }

        internal static TurnusExcelRezultat Procitaj(XlsxList l)
        {
            var rez = new TurnusExcelRezultat();
            List<Zaglavlje> zaglavlja = NadjiZaglavlja(l);
            if (zaglavlja.Count == 0)
            {
                rez.Upozorenja.Add("U tabeli nema reda sa nazivom stanice i mesecom (npr. „RUMA“ i „NOVEMBAR – 2026.“).");
                return rez;
            }
            // Tekući mesec je najkasniji; ako je isti mesec u više kolona, uzima se poslednja (desno).
            Zaglavlje poslednje = zaglavlja.OrderBy(z => z.Godina * 12 + z.Mesec).ThenBy(z => z.Kolona).Last();
            rez.Godina = poslednje.Godina;
            rez.Mesec = poslednje.Mesec;
            List<Zaglavlje> blokovi = zaglavlja.Where(z => z.Kolona == poslednje.Kolona && z.Godina == poslednje.Godina && z.Mesec == poslednje.Mesec).OrderBy(z => z.Red).ToList();
            int danaUMesecu = DateTime.DaysInMonth(rez.Godina, rez.Mesec);
            for (int i = 0; i < blokovi.Count; i++)
            {
                Zaglavlje z = blokovi[i];
                int kraj = i + 1 < blokovi.Count ? blokovi[i + 1].Red - 1 : l.PoslednjiRed;
                if (!rez.Stanice.Contains(z.Stanica)) rez.Stanice.Add(z.Stanica);
                CitajBlok(l, z, kraj, danaUMesecu, rez);
            }
            foreach (TurnusExcelRadnik r in rez.Radnici) Proveri(r, rez);
            return rez;
        }

        // Stanica je ćelija sa tekstom, a prva druga vrednost desno od nje (do tri kolone) je mesec i godina.
        // Naziv stanice je spojena ćelija (više redova i kolona), pa se uzima samo njen gornji levi ugao.
        private static List<Zaglavlje> NadjiZaglavlja(XlsxList l)
        {
            var lista = new List<Zaglavlje>();
            foreach (KeyValuePair<int, Dictionary<int, string>> red in l.Redovi)
                foreach (KeyValuePair<int, string> c in red.Value)
                {
                    if (!ImaSlova(c.Value) || MesecGodina.IsMatch(c.Value)) continue;
                    if (l.Celija(red.Key, c.Key - 1) == c.Value || l.Celija(red.Key - 1, c.Key) == c.Value) continue;
                    for (int k = c.Key + 1; k <= c.Key + 3; k++)
                    {
                        string desno = l.Celija(red.Key, k);
                        if (desno.Length == 0 || desno == c.Value) continue;
                        Match m = MesecGodina.Match(desno);
                        if (!m.Success) break;
                        lista.Add(new Zaglavlje
                        {
                            Red = red.Key, Kolona = c.Key, Stanica = c.Value.Trim(),
                            Mesec = Array.IndexOf(Meseci, m.Groups[1].Value.ToUpperInvariant()) + 1, Godina = int.Parse(m.Groups[2].Value)
                        });
                        break;
                    }
                }
            return lista;
        }

        private static void CitajBlok(XlsxList l, Zaglavlje z, int kraj, int danaUMesecu, TurnusExcelRezultat rez)
        {
            int k = z.Kolona;
            // Red uloge: naziv uloge u koloni imena i brojevi dana 1… desno.
            int redUloge = -1;
            string uloga = null;
            Dictionary<int, int> kolonaDana = null;
            for (int r = z.Red + 1; r <= kraj && redUloge < 0; r++)
            {
                string u = Uloga(l.Celija(r, k));
                if (u == null) continue;
                Dictionary<int, int> dani = KoloneDana(l, r, k);
                if (dani.Count == 0) continue;
                redUloge = r;
                uloga = u;
                kolonaDana = dani;
            }
            if (redUloge < 0)
            {
                rez.Upozorenja.Add(z.Stanica + " (red " + z.Red + "): nema reda uloge sa brojevima dana; blok je preskočen.");
                return;
            }
            if (kolonaDana.Count < danaUMesecu)
                rez.Upozorenja.Add(z.Stanica + " (red " + redUloge + "): u zaglavlju je " + kolonaDana.Count + " dana, a mesec ima " + danaUMesecu + ".");
            for (int r = redUloge + 1; r <= kraj; r++)
            {
                string ime = l.Celija(r, k);
                if (!ImaSlova(ime) || Uloga(ime) != null) continue;
                var radnik = new TurnusExcelRadnik
                {
                    Stanica = z.Stanica, Uloga = uloga, Ime = Regex.Replace(ime.Trim(), @"\s+", " "), Red = r,
                    DvaImena = ime.Contains("/"), Serije = SerijeLevo(l, r, k)
                };
                // Radnik ima bar jednu smenu (12 ili 6); redovi sa samim tekstom (npr. spisak pregleda ispod tabele) nisu radnici.
                bool imaSmenu = false;
                foreach (KeyValuePair<int, int> d in kolonaDana.Where(x => x.Key <= danaUMesecu))
                {
                    string dole = l.IzSpajanja.Contains((r + 1, d.Value)) ? "" : l.Celija(r + 1, d.Value);
                    string oznaka = Oznaka(l.Celija(r, d.Value), dole);
                    radnik.Dani[d.Key] = oznaka;
                    if (oznaka == "D" || oznaka == "N" || oznaka == "E") imaSmenu = true;
                }
                if (!imaSmenu) continue;
                rez.Radnici.Add(radnik);
                r++;   // donji red istog radnika
            }
        }

        private static Dictionary<int, int> KoloneDana(XlsxList l, int red, int kolonaImena)
        {
            var dani = new Dictionary<int, int>();
            int ocekivan = 1;
            Dictionary<int, string> celije;
            if (!l.Redovi.TryGetValue(red, out celije)) return dani;
            foreach (KeyValuePair<int, string> c in celije.Where(x => x.Key > kolonaImena).OrderBy(x => x.Key))
            {
                int broj;
                if (!int.TryParse(c.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out broj) || broj != ocekivan)
                {
                    if (dani.Count > 0) break;
                    continue;
                }
                dani[broj] = c.Key;
                ocekivan++;
                if (ocekivan > 31) break;
            }
            return dani;
        }

        // „Položene serije“ su levo od imena (jedna ili dve kolone, zavisno od spajanja ćelija).
        private static string SerijeLevo(XlsxList l, int red, int kolonaImena)
        {
            for (int k = kolonaImena - 1; k >= Math.Max(1, kolonaImena - 2); k--)
            {
                string v = l.Celija(red, k);
                if (v.Length > 0 && !Regex.IsMatch(v, @"^\d+([.,]5)?$")) return v.Trim();
                if (v.Length > 0) return SerijaIzBroja(v);
            }
            return "";
        }

        // Broj u ćeliji serija (npr. 647.66700000000003 umesto „647,667“): tri decimale su druga serija.
        private static string SerijaIzBroja(string v)
        {
            double d;
            if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return v;
            string s = Math.Round(d, 3).ToString("0.###", CultureInfo.InvariantCulture);
            return s.Replace('.', ',');
        }

        private static string Uloga(string tekst)
        {
            string t = Bez(tekst);
            if (t.Length == 0 || t.Length > 40) return null;
            if (t.StartsWith("pomoc") && t.Contains("masinovo")) return UlogaPomocnik;
            if (t.StartsWith("masinovo")) return UlogaMasinovodja;
            return null;
        }

        // Ćelija dana: 12 gore = dnevna; 6 dole = noćna (počinje tog dana); 6 gore = kraj noćne; tekst = odsustvo ili napomena.
        // Donji red bez vrednosti iz spajanja (to radi pozivalac): 6 gore i 6 dole = kraj jedne i početak nove noćne.
        internal static string Oznaka(string gore, string dole)
        {
            gore = (gore ?? "").Trim();
            dole = (dole ?? "").Trim();
            if (gore == "12") return "D";
            if (dole == "6") return "N";
            if (gore == "6") return "E";
            if (ImaSlova(gore)) return gore;
            if (ImaSlova(dole)) return dole;
            return "-";
        }

        // Faza i provera celog meseca prema obrascu D,N,-,-.
        private static void Proveri(TurnusExcelRadnik r, TurnusExcelRezultat rez)
        {
            int prva = r.Dani.Where(d => d.Value == "D").Select(d => d.Key).DefaultIfEmpty(0).First();
            OdsustvaIzTeksta(r, rez);
            if (prva == 0) { r.Odstupanja.Add("nema nijedne dnevne (12) u mesecu"); return; }
            r.PrvaDnevna = new DateTime(rez.Godina, rez.Mesec, prva);
            r.Od = r.PrvaDnevna.Value.AddDays(-4 * ((prva - 1 + 3) / 4));
            char[] oznake = Turnusi.Oznake(Obrazac);
            var dodatne = new List<int>();
            var nedostaju = new List<int>();
            var dodatneNocne = new List<int>();
            var nedostajuNocne = new List<int>();
            foreach (KeyValuePair<int, string> d in r.Dani)
            {
                char ocekivano = Turnusi.OznakaDana(oznake, r.Od.Value, new DateTime(rez.Godina, rez.Mesec, d.Key));
                string stvarno = d.Value;
                bool tekst = stvarno.Length > 1 || ImaSlova(stvarno) && stvarno != "D" && stvarno != "N" && stvarno != "E";
                if (tekst) continue;   // odsustvo ili pregled: ciklus se ne pomera, smenu pokriva neko drugi
                // Noćna koja se završava na dan odsustva (npr. slava ujutru) pripada tom odsustvu.
                string sutra;
                bool sutraTekst = r.Dani.TryGetValue(d.Key + 1, out sutra) && sutra.Length > 1;
                if (ocekivano == 'D' && stvarno != "D") nedostaju.Add(d.Key);
                else if (ocekivano == 'N' && stvarno != "N" && !sutraTekst) nedostajuNocne.Add(d.Key);
                else if (ocekivano == '-' && stvarno == "D") dodatne.Add(d.Key);
                else if (ocekivano == '-' && stvarno == "N") dodatneNocne.Add(d.Key);
            }
            if (dodatne.Count > 0) r.Odstupanja.Add("dodatna dnevna " + Dani(dodatne, rez.Mesec));
            if (dodatneNocne.Count > 0) r.Odstupanja.Add("dodatna noćna " + string.Join(", ", dodatneNocne.Select(d => d + "." + (d + 1 > DateTime.DaysInMonth(rez.Godina, rez.Mesec) ? "–1." : "–" + (d + 1) + ".") + rez.Mesec + ".")));
            if (nedostaju.Count > 0) r.Odstupanja.Add("nema dnevne " + Dani(nedostaju, rez.Mesec));
            if (nedostajuNocne.Count > 0) r.Odstupanja.Add("nema noćne " + Dani(nedostajuNocne, rez.Mesec));
        }

        // Tekst u ćelijama (G.O., GODIŠNJI ODMOR, slava, L.P.) po uzastopnim danima: „G.O. 2.–23.11.“.
        private static void OdsustvaIzTeksta(TurnusExcelRadnik r, TurnusExcelRezultat rez)
        {
            string tekst = null;
            int od = 0, prethodni = 0;
            Action zatvori = () =>
            {
                if (tekst == null) return;
                r.Odsustva.Add(tekst + " " + (od == prethodni ? od + "." : od + ".–" + prethodni + ".") + rez.Mesec + ".");
                tekst = null;
            };
            foreach (KeyValuePair<int, string> d in r.Dani)
            {
                bool jeTekst = d.Value.Length > 1;
                if (!jeTekst) { zatvori(); continue; }
                if (tekst != null && string.Equals(tekst, d.Value, StringComparison.OrdinalIgnoreCase) && d.Key == prethodni + 1) { prethodni = d.Key; continue; }
                zatvori();
                tekst = d.Value;
                od = prethodni = d.Key;
            }
            zatvori();
        }

        private static string Dani(List<int> dani, int mesec)
        {
            return string.Join(", ", dani.Select(d => d + "." + mesec + "."));
        }

        private static bool ImaSlova(string s)
        {
            return !string.IsNullOrEmpty(s) && s.Any(char.IsLetter);
        }

        // Poređenje imena: ćirilica u latinicu, mala slova, jedan razmak; bez kvačica (č → c, đ → dj) za nesigurno poklapanje.
        internal static string Normalizuj(string ime)
        {
            string t = Latinica.IzCirilice(ime ?? "").ToLowerInvariant();
            return Regex.Replace(t, @"\s+", " ").Trim();
        }

        internal static string Bez(string ime)
        {
            string t = Normalizuj(ime).Replace("đ", "dj");
            var sb = new StringBuilder(t.Length);
            foreach (char c in t.Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        // Serije iz teksta „647, 647-100 ,667“ / „647 ; 647-100“ / „647/648“ / „sve dizel serije+ 185“: oznake i da li piše „sve dizel“.
        internal static List<string> OznakeSerija(string tekst, out bool sveDizel)
        {
            string t = Bez(tekst);
            sveDizel = t.Contains("dizel");
            return Regex.Matches(t, @"\d{3}(-\d{1,3})?").Cast<Match>().Select(m => m.Value).Distinct().ToList();
        }
    }
}
