using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Saobracaj.Planiranje.Modeli;

namespace Saobracaj.Planiranje.Pravila
{
    // Nalaz uvoza: RUPA (nema cene), ODSTUPANJE (cena nije 2026 × 1,10) ili GRESKA (uvoz se ne radi).
    internal sealed class NalazUvoza
    {
        internal const string Rupa = "RUPA";
        internal const string Odstupanje = "ODSTUPANJE";
        internal const string Greska = "GRESKA";
        internal const string Ispravka = "ISPRAVKA";

        internal string List;
        internal string Vrsta;
        internal string Pojas;
        internal int? MasaT;
        internal decimal? Cena2026;
        internal decimal? Cena;
        internal string Opis;
    }

    internal sealed class ListUvoza
    {
        internal string NazivLista;
        internal string Vrsta;
        internal readonly List<CenovnikRed> Redovi = new List<CenovnikRed>();
        internal int Pojasa;
        internal int Rupa;
        internal int Odstupanja;
    }

    internal sealed class UvozCenovnika
    {
        internal string Fajl;
        internal int Godina;
        internal readonly List<ListUvoza> Listovi = new List<ListUvoza>();
        internal readonly List<NalazUvoza> Nalazi = new List<NalazUvoza>();

        internal bool ImaGresaka
        {
            get { return Nalazi.Any(n => n.Vrsta == NalazUvoza.Greska); }
        }

        internal string Sazetak
        {
            get
            {
                if (ImaGresaka) return "Uvoz nije moguć: " + Nalazi.Count(n => n.Vrsta == NalazUvoza.Greska) + " grešaka (vidi tabelu).";
                int ispravki = Nalazi.Count(n => n.Vrsta == NalazUvoza.Ispravka);
                return string.Join("; ", Listovi.Select(l => l.NazivLista + ": " + l.Pojasa + " pojasa, " + l.Redovi.Count(r => r.Cena.HasValue) + " cena, "
                    + l.Rupa + " rupa, " + l.Odstupanja + " odstupanja"))
                    + (ispravki > 0 ? "; ispravki pojasa: " + ispravki : "");
            }
        }
    }

    // Čita listove „Jeftina roba {godina}“ i „RID roba {godina}“ iz cenovnika u Excelu (odeljak 5.4).
    // Red 1: stepenici mase; red 4: „2026 / 5% / 10%“; od reda 5 pojasi km u koloni A.
    // Cena za godinu je kolona „10%“ (E, H, K, N, Q, T); cena 2026 je najbliža kolona „2026“ levo od nje
    // (u listu RID blok 1200 t ima dve kolone „2026“, a „10%“ je računat iz druge).
    internal static class CenovnikUvoz
    {
        private static readonly int[] Mase = { 1200, 1600, 1800, 2000, 2200, 2400 };
        private static readonly int[] KoloneCene = { 5, 8, 11, 14, 17, 20 };      // E, H, K, N, Q, T
        private static readonly int[] KoloneMase = { 2, 6, 9, 12, 15, 18 };        // B, F, I, L, O, R (red 1)
        private const int RedMasa = 1, RedZaglavlja = 4, PrviRed = 5;
        internal const decimal Povecanje = 1.10m;
        internal const decimal Tolerancija = 1m;

        internal static string[] NaziviListova(int godina)
        {
            return new[] { "Jeftina roba " + godina, "RID roba " + godina };
        }

        internal static UvozCenovnika Procitaj(byte[] xlsx, string fajl, int godina)
        {
            var u = new UvozCenovnika { Fajl = fajl, Godina = godina };
            List<string> listovi;
            using (var s = new MemoryStream(xlsx)) listovi = NaziviListovaUFajlu(s);

            string[] trazeni = NaziviListova(godina);
            string[] vrste = { CenovnikPodaci.Jeftina, CenovnikPodaci.Rid };
            for (int i = 0; i < trazeni.Length; i++)
            {
                string naziv = listovi.FirstOrDefault(l => string.Equals(l.Trim(), trazeni[i], StringComparison.OrdinalIgnoreCase));
                if (naziv == null)
                {
                    u.Nalazi.Add(new NalazUvoza { List = trazeni[i], Vrsta = NalazUvoza.Greska, Opis = "U fajlu nema lista „" + trazeni[i] + "“ (listovi: " + string.Join(", ", listovi) + ")." });
                    continue;
                }
                XlsxList list;
                using (var s = new MemoryStream(xlsx)) list = XlsxCitac.Procitaj(s, naziv);
                u.Listovi.Add(CitajList(list, naziv, vrste[i], u.Nalazi));
            }
            return u;
        }

        // XlsxCitac.Procitaj za nepoznat naziv vraća prvi list, pa se postojanje lista proverava ovde.
        private static List<string> NaziviListovaUFajlu(Stream izvor)
        {
            XNamespace n = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            using (var zip = new ZipArchive(izvor, ZipArchiveMode.Read, true))
            {
                ZipArchiveEntry knjiga = zip.GetEntry("xl/workbook.xml");
                if (knjiga == null) throw new InvalidDataException("Fajl nije Excel (.xlsx): nema xl/workbook.xml.");
                using (Stream s = knjiga.Open())
                    return XDocument.Load(s).Descendants(n + "sheet").Select(x => (string)x.Attribute("name") ?? "").ToList();
            }
        }

        private static ListUvoza CitajList(XlsxList list, string naziv, string vrsta, List<NalazUvoza> nalazi)
        {
            var l = new ListUvoza { NazivLista = naziv, Vrsta = vrsta };
            Action<string> greska = opis => nalazi.Add(new NalazUvoza { List = naziv, Vrsta = NalazUvoza.Greska, Opis = opis });

            // Raspored kolona se proverava pre čitanja.
            var kolone2026 = new int[Mase.Length];
            for (int i = 0; i < Mase.Length; i++)
            {
                string masa = list.Celija(RedMasa, KoloneMase[i]);
                if (Cifre(masa) != Mase[i].ToString(CultureInfo.InvariantCulture))
                    greska("Ćelija " + Adresa(KoloneMase[i], RedMasa) + " treba da bude masa " + Mase[i] + " t, a piše „" + masa + "“.");
                string zaglavlje = list.Celija(RedZaglavlja, KoloneCene[i]);
                if (zaglavlje.Replace(" ", "") != "10%")
                    greska("Ćelija " + Adresa(KoloneCene[i], RedZaglavlja) + " treba da bude „10%“, a piše „" + zaglavlje + "“.");
                int pocetak = i == 0 ? 2 : KoloneCene[i - 1] + 1;
                kolone2026[i] = 0;
                for (int k = KoloneCene[i] - 1; k >= pocetak; k--)
                    if (list.Celija(RedZaglavlja, k).Trim() == "2026") { kolone2026[i] = k; break; }
                if (kolone2026[i] == 0)
                    greska("Za " + Mase[i] + " t nema kolone „2026“ levo od " + Adresa(KoloneCene[i], RedZaglavlja) + ".");
            }
            if (nalazi.Any(n => n.List == naziv && n.Vrsta == NalazUvoza.Greska)) return l;

            int sledeciKm = 0;
            for (int red = PrviRed; red <= list.PoslednjiRed; red++)
            {
                string tekst = list.Celija(red, 1);
                if (tekst.Length == 0)
                {
                    // Tabela se završava praznim redom; prazan red usred tabele bi tiho odsekao ostale pojaseve.
                    int dalje = Enumerable.Range(red + 1, Math.Max(0, list.PoslednjiRed - red)).FirstOrDefault(x => Pojas(list.Celija(x, 1), out _, out _));
                    if (dalje > 0) greska("Red " + red + " je prazan, a ispod njega (red " + dalje + ") ima još pojaseva km: tabela ne sme da ima prazan red.");
                    break;
                }
                int kmOd, kmDo;
                if (!Pojas(tekst, out kmOd, out kmDo))
                {
                    greska("Red " + red + ": pojas „" + tekst + "“ nije u obliku „do 50“ ili „51-60“.");
                    break;
                }
                // „540-550“ posle „531-540“: preklapanje od 1 km je greška u kucanju, pojas počinje od 541 (prijavljuje se).
                if (kmOd == sledeciKm - 1 && kmDo > kmOd && red > PrviRed)
                {
                    nalazi.Add(new NalazUvoza
                    {
                        List = naziv, Vrsta = NalazUvoza.Ispravka, Pojas = tekst.Trim(),
                        Opis = "Red " + red + ": pojas „" + tekst.Trim() + "“ preklapa prethodni za 1 km; uvezen je kao " + sledeciKm + "–" + kmDo + "."
                    });
                    kmOd = sledeciKm;
                }
                else if (kmOd != sledeciKm)
                    greska("Red " + red + ": pojas " + tekst.Trim() + " se ne nastavlja na prethodni (očekivano od " + sledeciKm + " km).");
                sledeciKm = kmDo + 1;
                l.Pojasa++;

                for (int i = 0; i < Mase.Length; i++)
                {
                    decimal? cena, cena2026;
                    string g1, g2;
                    cena = Vrednost(list.Celija(red, KoloneCene[i]), out g1);
                    cena2026 = Vrednost(list.Celija(red, kolone2026[i]), out g2);
                    if (g1 != null) greska("Ćelija " + Adresa(KoloneCene[i], red) + ": " + g1);
                    if (g2 != null) greska("Ćelija " + Adresa(kolone2026[i], red) + ": " + g2);
                    var r = new CenovnikRed { KmOd = kmOd, KmDo = kmDo, MasaT = Mase[i], Cena = cena, Cena2026 = cena2026 };
                    l.Redovi.Add(r);

                    if (!cena.HasValue)
                    {
                        l.Rupa++;
                        nalazi.Add(new NalazUvoza
                        {
                            List = naziv, Vrsta = NalazUvoza.Rupa, Pojas = r.Pojas, MasaT = r.MasaT, Cena2026 = cena2026,
                            Opis = cena2026.HasValue ? "Nema cene, a 2026 ima." : "Nema cene ni za 2026."
                        });
                    }
                    else if (!cena2026.HasValue)
                    {
                        l.Odstupanja++;
                        nalazi.Add(new NalazUvoza { List = naziv, Vrsta = NalazUvoza.Odstupanje, Pojas = r.Pojas, MasaT = r.MasaT, Cena = cena, Opis = "Ima cenu, a 2026 nema." });
                    }
                    else if (Math.Abs(cena.Value - cena2026.Value * Povecanje) > Tolerancija)
                    {
                        l.Odstupanja++;
                        decimal ocekivano = cena2026.Value * Povecanje;
                        nalazi.Add(new NalazUvoza
                        {
                            List = naziv, Vrsta = NalazUvoza.Odstupanje, Pojas = r.Pojas, MasaT = r.MasaT, Cena2026 = cena2026, Cena = cena,
                            Opis = "Očekivano 2026 × 1,10 = " + ocekivano.ToString("N2", CultureInfo.CurrentCulture) + ", razlika " + (cena.Value - ocekivano).ToString("N2", CultureInfo.CurrentCulture) + "."
                        });
                    }
                }
            }
            if (l.Pojasa == 0) greska("Od reda " + PrviRed + " nema nijednog pojasa km.");
            ProveriRast(l, nalazi);
            return l;
        }

        // Cena ne treba da pada sa većom masom u istom pojasu, ni sa dužim pojasom za istu masu
        // (npr. RID 161–170 km, 2400 t: 11.016,50 je 2026 × 1,10, ali manje od 2200 t u istom pojasu).
        private static void ProveriRast(ListUvoza l, List<NalazUvoza> nalazi)
        {
            var sumnjive = new HashSet<CenovnikRed>();
            foreach (var pojas in l.Redovi.Where(r => r.Cena.HasValue).GroupBy(r => r.KmOd))
            {
                CenovnikRed pre = null;
                foreach (CenovnikRed r in pojas.OrderBy(x => x.MasaT))
                {
                    if (pre != null && r.Cena.Value < pre.Cena.Value && sumnjive.Add(r))
                        nalazi.Add(Pad(l, r, "Manja od cene za " + pre.MasaT + " t u istom pojasu (" + pre.Cena.Value.ToString("N2", CultureInfo.CurrentCulture) + ")."));
                    pre = r;
                }
            }
            foreach (var masa in l.Redovi.Where(r => r.Cena.HasValue).GroupBy(r => r.MasaT))
            {
                CenovnikRed pre = null;
                foreach (CenovnikRed r in masa.OrderBy(x => x.KmOd))
                {
                    if (pre != null && r.Cena.Value < pre.Cena.Value && sumnjive.Add(r))
                        nalazi.Add(Pad(l, r, "Manja od cene za kraći pojas " + pre.Pojas + " km (" + pre.Cena.Value.ToString("N2", CultureInfo.CurrentCulture) + ")."));
                    pre = r;
                }
            }
            l.Odstupanja += sumnjive.Count;
        }

        private static NalazUvoza Pad(ListUvoza l, CenovnikRed r, string opis)
        {
            return new NalazUvoza { List = l.NazivLista, Vrsta = NalazUvoza.Odstupanje, Pojas = r.Pojas, MasaT = r.MasaT, Cena2026 = r.Cena2026, Cena = r.Cena, Opis = opis };
        }

        // „ do 50“ → 0–50, „51-60“ → 51–60.
        internal static bool Pojas(string tekst, out int kmOd, out int kmDo)
        {
            kmOd = kmDo = 0;
            string t = tekst.Trim().ToLowerInvariant();
            Match m = Regex.Match(t, @"^do\s*(\d+)$");
            if (m.Success)
            {
                kmDo = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                return true;
            }
            m = Regex.Match(t, @"^(\d+)\s*[-–]\s*(\d+)$");
            if (!m.Success) return false;
            kmOd = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            kmDo = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            return kmDo >= kmOd;
        }

        // Prazno ili nula je rupa (null), nikad 0.
        private static decimal? Vrednost(string tekst, out string greska)
        {
            greska = null;
            if (string.IsNullOrWhiteSpace(tekst)) return null;
            decimal v;
            if (!decimal.TryParse(tekst.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
            {
                greska = "„" + tekst + "“ nije broj.";
                return null;
            }
            if (v < 0) greska = "cena je negativna (" + tekst + ").";
            return v == 0 ? (decimal?)null : Math.Round(v, 4, MidpointRounding.AwayFromZero);
        }

        private static string Cifre(string s)
        {
            return new string((s ?? "").Where(char.IsDigit).ToArray());
        }

        private static string Adresa(int kolona, int red)
        {
            string slova = "";
            for (int k = kolona; k > 0; k = (k - 1) / 26)
                slova = (char)('A' + (k - 1) % 26) + slova;
            return slova + red;
        }

        // Izveštaj o uvozu u obliku za docs/PROVERA_UVOZ_CENOVNIKA.md.
        internal static string Izvestaj(UvozCenovnika u)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Provera uvoza cenovnika " + u.Godina);
            sb.AppendLine();
            sb.AppendLine("**Fajl:** `" + Path.GetFileName(u.Fajl) + "` · **Pregledano:** " + DateTime.Now.ToString("dd.MM.yyyy HH:mm", CultureInfo.CurrentCulture));
            sb.AppendLine();
            sb.AppendLine("Cena " + u.Godina + " je kolona „10%“ (E, H, K, N, Q, T). Nula ili prazna ćelija je rupa (u bazi `NULL`). "
                + "Odstupanje je ćelija čija cena nije cena 2026 × 1,10 (tolerancija " + Tolerancija.ToString("N0", CultureInfo.CurrentCulture) + " EUR), "
                + "ili je manja od cene za manju masu u istom pojasu ili za kraći pojas iste mase. Cene nisu ispravljane.");
            sb.AppendLine();
            sb.AppendLine("| List | Pojasa | Cena | Rupa | Odstupanja |");
            sb.AppendLine("|---|---|---|---|---|");
            foreach (ListUvoza l in u.Listovi)
                sb.AppendLine("| " + l.NazivLista + " | " + l.Pojasa + " | " + l.Redovi.Count(r => r.Cena.HasValue) + " | " + l.Rupa + " | " + l.Odstupanja + " |");
            sb.AppendLine();

            List<NalazUvoza> greske = u.Nalazi.Where(n => n.Vrsta == NalazUvoza.Greska).ToList();
            if (greske.Count > 0)
            {
                sb.AppendLine("## Greške (uvoz nije moguć)");
                sb.AppendLine();
                foreach (NalazUvoza n in greske) sb.AppendLine("- " + n.List + ": " + n.Opis);
                sb.AppendLine();
            }
            List<NalazUvoza> ispravke = u.Nalazi.Where(n => n.Vrsta == NalazUvoza.Ispravka).ToList();
            if (ispravke.Count > 0)
            {
                sb.AppendLine("## Ispravke pri uvozu (proveriti u Excelu)");
                sb.AppendLine();
                foreach (NalazUvoza n in ispravke) sb.AppendLine("- " + n.List + ": " + n.Opis);
                sb.AppendLine();
            }

            foreach (ListUvoza l in u.Listovi)
            {
                List<NalazUvoza> rupe = u.Nalazi.Where(n => n.List == l.NazivLista && n.Vrsta == NalazUvoza.Rupa).ToList();
                sb.AppendLine("## " + l.NazivLista + ": rupe (" + rupe.Count + ")");
                sb.AppendLine();
                if (rupe.Count == 0) sb.AppendLine("Nema rupa.");
                else
                {
                    sb.AppendLine("| Pojas (km) | Mase bez cene (t) | Napomena |");
                    sb.AppendLine("|---|---|---|");
                    foreach (var p in rupe.GroupBy(n => n.Pojas))
                    {
                        int sa2026 = p.Count(n => n.Cena2026.HasValue);
                        sb.AppendLine("| " + p.Key + " | " + string.Join(", ", p.Select(n => n.MasaT)) + " | "
                            + (sa2026 == 0 ? "ni 2026 nema cenu" : sa2026 == p.Count() ? "2026 ima cenu" : "2026 ima cenu za " + sa2026) + " |");
                    }
                }
                sb.AppendLine();

                List<NalazUvoza> odstupanja = u.Nalazi.Where(n => n.List == l.NazivLista && n.Vrsta == NalazUvoza.Odstupanje).ToList();
                sb.AppendLine("## " + l.NazivLista + ": odstupanja (" + odstupanja.Count + ")");
                sb.AppendLine();
                if (odstupanja.Count == 0) sb.AppendLine("Nema odstupanja.");
                else
                {
                    sb.AppendLine("| Pojas (km) | Masa (t) | Cena 2026 | Cena " + u.Godina + " | Napomena |");
                    sb.AppendLine("|---|---|---|---|---|");
                    foreach (NalazUvoza n in odstupanja)
                        sb.AppendLine("| " + n.Pojas + " | " + n.MasaT + " | " + Iznos(n.Cena2026) + " | " + Iznos(n.Cena) + " | " + n.Opis + " |");
                }
                sb.AppendLine();
            }
            return sb.ToString();
        }

        private static string Iznos(decimal? v)
        {
            return v.HasValue ? v.Value.ToString("N2", CultureInfo.CurrentCulture) : "—";
        }
    }
}
