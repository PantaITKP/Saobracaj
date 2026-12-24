using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>Jedna reč sa položajem na strani (0–1, y od vrha) i pouzdanošću (tekst iz PDF-a = 0.98, OCR = Tesseract).</summary>
    internal sealed class Rec
    {
        public string T;
        public double X0, Y0, X1, Y1;
        public double Pouzdanost;
        /// <summary>Veličina fonta u pt (tekst iz PDF-a); 0 = nepoznato (OCR).</summary>
        public double Velicina;
        /// <summary>Naziv fonta (tekst iz PDF-a); prazno za OCR.</summary>
        public string Font = "";
        [Newtonsoft.Json.JsonIgnore] public string Potpis => Font + "|" + (Math.Round(Velicina * 2) / 2).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        /// <summary>Tekstualni blok (okvir Word-a) kome reč pripada; 0 = bez bloka. Ceo blok ide u rubriku u kojoj je veći deo teksta.</summary>
        public int Blok;
        /// <summary>Font reči iz tekstualnog okvira Word dokumenta pretvorenog u PDF (podatak, nikad natpis obrasca).</summary>
        public const string FontWord = "WordOkvir";
        /// <summary>v3.2.5 (E1): tekst FreeText anotacije („pisaća mašina“ u Acrobat-u) – podatak, ali nije polje obrasca (AcroForm).</summary>
        public const string FontFreeText = "AcroFormFT";
        /// <summary>Upisan podatak, nikad odštampani natpis: vrednost polja PDF obrasca ili tekst iz Word okvira.</summary>
        [Newtonsoft.Json.JsonIgnore] public bool JePodatak => Font == "AcroForm" || Font == FontFreeText || Font == FontWord;
        [Newtonsoft.Json.JsonIgnore] public double Cx => (X0 + X1) / 2;
        [Newtonsoft.Json.JsonIgnore] public double Cy => (Y0 + Y1) / 2;
        [Newtonsoft.Json.JsonIgnore] public double Visina => Y1 - Y0;
        /// <summary>v3.8.1 (N64): kopija reči (rezultat OCR-a pročitan unapred – koordinate se posle menjaju).</summary>
        internal Rec Kopija() => (Rec)MemberwiseClone();
        public override string ToString() => T + "@" + Cx.ToString("0.000") + "," + Cy.ToString("0.000");
    }

    internal enum IzvorTeksta { Tekst, Ocr, Nema }

    /// <summary>Strana priloga: reči, izvor (tekst iz PDF-a ili OCR) i prosečna pouzdanost.</summary>
    /// <summary>v3.6.0 (A10): listovi (r62 broj otpravljanja i ukupna masa r25, samo cifre) i kola (12 cifara) pročitani iz tekstualnih priloga maila.</summary>
    internal sealed class PoznatiListovi
    {
        public HashSet<string> Kola = new HashSet<string>(StringComparer.Ordinal);
        public List<(string broj, string masa)> Listovi = new List<(string broj, string masa)>();
        /// <summary>v3.7.0 (A6): listovi ranijih mailova (istorija listova – r62 broj otpravljanja, masa r25 u kg i kola); kopija na skenu = ista r62, ista masa
        /// i bar 2 kola tog lista (bez kola drugih listova). Zapis bez mase (pre 3.7.0) se ne koristi – ispravljena nova verzija lista ima drugu masu.</summary>
        public List<(string broj, string masa, HashSet<string> kola)> Ranije = new List<(string broj, string masa, HashSet<string> kola)>();
        public bool Prazno => Kola.Count == 0 && Listovi.Count == 0 && Ranije.Count == 0;

        /// <summary>v3.7.0 (A6, 3941 – kopije listova iz 3919): listovi ranijih mailova (30 dana) sa brojem otpravljanja (≥ 5 cifara) i bar 2 ispravna broja kola.</summary>
        public PoznatiListovi DodajRanije(IEnumerable<ZapisLista> ranije, DateTime sada)
        {
            foreach (var z in ranije ?? Enumerable.Empty<ZapisLista>())
            {
                if (z == null || z.IzIstogMaila || z.Datum < sada.AddDays(-30)) continue;
                var broj = new string((z.Broj ?? "").Where(char.IsDigit).ToArray());
                var kola = new HashSet<string>((z.Kola ?? new List<string>()).Select(Baza.BrojKolaUic.Cifre).Where(c => c.Length == 12 && Baza.BrojKolaUic.KontrolnaIspravna(c)), StringComparer.Ordinal);
                var masa = new string((z.Masa ?? "").Where(char.IsDigit).ToArray());
                if (masa.Length < 4) masa = MasaIzArhive(broj, kola) ?? masa;   // v3.8.0 (A7): zapis pre 3.7.0 bez mase
                if (broj.Length >= 5 && masa.Length >= 4 && kola.Count >= 2 && !Ranije.Any(x => x.broj == broj && x.masa == masa)) Ranije.Add((broj, masa, kola));
            }
            return this;
        }

        /// <summary>
        /// v3.8.0 (A7, odluka u PROMPT_v3.8.0: „jednokratna dopuna mase po listu iz rezultata arhive na suvo (v370c), ne iz tmpJobs.Neto“): zapisi istorije
        /// listova pre 3.7.0 nemaju masu – masa se uzima iz pravila\mase_listova.csv (r62 broj, masa r25 kg, kola tog lista iz v370c) kada je broj isti i
        /// kola zapisa su podskup kola iz tabele (bar 2); dva reda sa istim brojem i kolima a različitom masom nisu u tabeli. Bez tabele – ništa.
        /// </summary>
        internal static string MasaIzArhive(string broj, ICollection<string> kola)
        {
            if (string.IsNullOrEmpty(broj) || kola == null || kola.Count < 2) return null;
            var nadjene = MaseArhive.Where(x => x.broj == broj && kola.All(x.kola.Contains)).Select(x => x.masa).Distinct().ToList();
            return nadjene.Count == 1 ? nadjene[0] : null;
        }

        private static List<(string broj, string masa, HashSet<string> kola)> maseArhive;
        internal static List<(string broj, string masa, HashSet<string> kola)> MaseArhive
        {
            get
            {
                if (maseArhive != null) return maseArhive;
                var l = new List<(string, string, HashSet<string>)>();
                try
                {
                    var f = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pravila", "mase_listova.csv");
                    if (System.IO.File.Exists(f))
                        foreach (var red in System.IO.File.ReadAllLines(f).Skip(1))
                        {
                            var d = red.Split(';');
                            if (d.Length >= 3) l.Add((d[0].Trim(), d[1].Trim(), new HashSet<string>(d[2].Split(',').Select(x => x.Trim()).Where(x => x.Length == 12), StringComparer.Ordinal)));
                        }
                }
                catch { }
                return maseArhive = l;
            }
        }

        /// <summary>Iz dokumenata koji nisu sa OCR-a/API-ja (tekst PDF-a, Excel, Word): kola spiskova i r62 + r25 tovarnih listova.</summary>
        public static PoznatiListovi IzDokumenata(IEnumerable<Dokument> dokumenti)
        {
            var p = new PoznatiListovi();
            foreach (var d in dokumenti ?? Enumerable.Empty<Dokument>())
            {
                if (d == null || d.Izvor == "ocr" || d.Izvor == "api" || d.Izvor == "claude" || d.IzDosijea) continue;
                foreach (var sp in d.Spisak)
                    foreach (var k in sp.Kola)
                    {
                        var c = Baza.BrojKolaUic.Cifre(k.Broj);
                        if (c.Length == 12 && Baza.BrojKolaUic.KontrolnaIspravna(c)) p.Kola.Add(c);
                    }
                if (TipDokumenta.JeTovarniList(d.Tip))
                    foreach (var c in d.Cim)
                    {
                        var broj = new string((c.R62?.Broj ?? "").Where(char.IsDigit).ToArray());
                        var masa = CeoBrojKg(c.R25?.Ukupno);
                        if (broj.Length >= 5 && masa.Length >= 4 && !p.Listovi.Contains((broj, masa))) p.Listovi.Add((broj, masa));
                    }
            }
            return p;
        }

        /// <summary>Cifre celog dela mase u kg („1.772.450“, „1 772 450“, „21500,5“ → „1772450“, „21500“).</summary>
        internal static string CeoBrojKg(string t)
        {
            t = (t ?? "").Trim();
            if (System.Text.RegularExpressions.Regex.IsMatch(t, @"^\d{1,3}(?:[.,' ]\d{3})+$")) return new string(t.Where(char.IsDigit).ToArray());
            var m = System.Text.RegularExpressions.Regex.Match(t, @"\d[\d ]*");
            return m.Success ? m.Value.Replace(" ", "") : "";
        }
    }

    internal sealed class Strana
    {
        public int Broj;
        public List<Rec> Reci = new List<Rec>();
        public IzvorTeksta Izvor;
        public double SrednjaPouzdanost => Reci.Count == 0 ? 0 : Reci.Average(r => r.Pouzdanost);
        public string Napomena = "";
        /// <summary>v2.8.4 (2): ugao (u smeru kazaljke) za koji je strana okrenuta pre OCR-a; koordinate reči su posle okretanja.</summary>
        public int Ugao;
        /// <summary>Crno-bela slika strane (PNG 1 bit, ~150 dpi) za linije okvira, polja za označavanje i prazne rubrike; null ako nije iscrtana.</summary>
        public byte[] Slika;
        /// <summary>Ista strana sa svetlijim pragom (samo za linije okvira).</summary>
        public byte[] SlikaLinije;
        /// <summary>v3.3.3 (F1): maska plavog/ljubičastog mastila (otisak pečata) – PNG 1 bit; null za crno-belu stranu ili stari keš.</summary>
        public byte[] SlikaBoje;
        /// <summary>v3.6.0 (A10): strana skena je kopija lista / spiska koji je u istom mailu već pročitan iz teksta – samo brzo čitanje, ne klasifikuje se kao list.</summary>
        public bool KopijaIzTeksta;

        private Raster raster;
        [Newtonsoft.Json.JsonIgnore]
        public Raster Raster => raster ?? (Slika == null ? null : raster = Raster.IzPng(Slika, SlikaLinije, SlikaBoje));
        public void PostaviRaster(Raster r) { raster = r; Slika = r?.UPng(); SlikaLinije = r?.UPngLinije(); SlikaBoje = r?.UPngBoje(); }

        private string tekst;
        /// <summary>Tekst strane red po red (reči sortirane po redovima, pa po x).</summary>
        public string Tekst => tekst ?? (tekst = string.Join("\n", Raspored.Linije(Reci).Select(l => l.Tekst)));
    }

    /// <summary>Red teksta sastavljen od reči iste visine; razmaci između reči čuvaju se kao 1 ili 3+ razmaka (granica ćelije).</summary>
    internal sealed class Linija
    {
        public List<Rec> Reci = new List<Rec>();
        public double Y => Reci.Average(r => r.Cy);
        public string Tekst
        {
            get
            {
                var sb = new StringBuilder();
                Rec preth = null;
                var visina = Reci.Count == 0 ? 0.01 : Reci.Average(r => r.Visina);
                foreach (var r in Reci)
                {
                    if (preth != null) sb.Append(r.X0 - preth.X1 > visina * 1.6 ? "   " : " ");
                    sb.Append(r.T);
                    preth = r;
                }
                return sb.ToString();
            }
        }

        /// <summary>Ćelije reda: delovi razdvojeni širokim razmakom.</summary>
        public string[] Celije => Tekst.Split(new[] { "   " }, StringSplitOptions.RemoveEmptyEntries).Select(c => c.Trim()).Where(c => c.Length > 0).ToArray();
    }

    internal static class Raspored
    {
        public static List<Linija> Linije(IEnumerable<Rec> reci)
        {
            var linije = new List<Linija>();
            foreach (var r in reci.OrderBy(r => r.Cy))
            {
                var visina = Math.Max(r.Visina, 0.004);
                var l = linije.LastOrDefault(x => Math.Abs(x.Y - r.Cy) < visina * 0.55);
                if (l == null) linije.Add(l = new Linija());
                l.Reci.Add(r);
            }
            foreach (var l in linije) l.Reci = l.Reci.OrderBy(r => r.X0).ToList();
            return linije.OrderBy(l => l.Y).ToList();
        }
    }
}
