using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera
{
    /// <summary>Sažetak obrađenog tovarnog lista (stanje\listovi.json) – za vezu CIT 7 sa listom iz ranijeg maila.</summary>
    internal sealed class ZapisLista
    {
        public DateTime Datum { get; set; }
        public string Mail { get; set; } = "";
        public string Fajl { get; set; } = "";
        public string Tip { get; set; } = "";
        public string Zemlja { get; set; } = "";
        public string Stanica { get; set; } = "";
        public string Preduzece { get; set; } = "";
        public string Broj { get; set; } = "";
        public string R1 { get; set; } = "";
        public string R4 { get; set; } = "";
        public string R7 { get; set; } = "";
        public string R8 { get; set; } = "";
        public string R10 { get; set; } = "";
        public string R12 { get; set; } = "";
        public string R16 { get; set; } = "";
        public List<string> Kola { get; set; } = new List<string>();
        /// <summary>v3.7.0 (A6): ukupna masa r25 u kg (cifre celog dela) – kopija lista iz ranijeg maila = ista r62, ista masa i njegova kola.</summary>
        public string Masa { get; set; } = "";
        [JsonIgnore] public bool IzIstogMaila;
        [JsonIgnore] public RezultatLista Lista;
        [JsonIgnore] public string Identifikacija => Regex.Replace(string.Join(" ", new[] { Zemlja, Stanica, Preduzece, Broj }.Where(x => !string.IsNullOrWhiteSpace(x))), @"\s+", " ").Trim();
        [JsonIgnore] public string Opis => Path.GetFileName((Fajl ?? "").Split('/', '\\').Last()) + (Identifikacija.Length > 0 ? " (r62 " + Identifikacija + ")" : "")
                                          + (IzIstogMaila ? " – u istom mailu" : " – ranije obrađen " + Datum.ToString("dd.MM.yyyy") + (Mail.Length > 0 ? ", mail „" + Mail + "“" : ""));
    }

    /// <summary>
    /// v2.8.1: istorija obrađenih tovarnih listova (stanje\listovi.json, najviše 3000 zapisa i 180 dana): r62, strane, relacija,
    /// r7 i brojevi kola – bez ostalog sadržaja dokumenta. Služi samo za vezu CIT 7 sa listom koji nije u istom mailu.
    /// </summary>
    internal static class IstorijaListova
    {
        public const string ImeFajla = "listovi.json";
        public const int MaxZapisa = 3000;
        public const int Dana = 180;

        public static List<ZapisLista> Ucitaj(string folder)
        {
            try
            {
                var f = Path.Combine(folder ?? "", ImeFajla);
                return File.Exists(f) ? JsonConvert.DeserializeObject<List<ZapisLista>>(File.ReadAllText(f, Encoding.UTF8)) ?? new List<ZapisLista>() : new List<ZapisLista>();
            }
            catch { return new List<ZapisLista>(); }
        }

        public static void Dodaj(string folder, IEnumerable<ZapisLista> novi)
        {
            var sve = Ucitaj(folder);
            var lista = novi.ToList();
            // ponovna obrada istog maila ne pravi duplikate
            sve.RemoveAll(x => lista.Any(n => n.Mail == x.Mail && n.Fajl == x.Fajl && n.Datum == x.Datum));
            sve.AddRange(lista);
            var granica = DateTime.Now.AddDays(-Dana);
            sve = sve.Where(x => x.Datum >= granica).OrderByDescending(x => x.Datum).Take(MaxZapisa).OrderBy(x => x.Datum).ToList();
            Directory.CreateDirectory(folder);
            var f = Path.Combine(folder, ImeFajla);
            var tmp = f + ".tmp";
            File.WriteAllText(tmp, JsonConvert.SerializeObject(sve, Formatting.Indented), new UTF8Encoding(false));
            if (File.Exists(f)) File.Replace(tmp, f, null); else File.Move(tmp, f);
        }

        public static ZapisLista Iz(RezultatLista l, IEnumerable<Dokument> svi, DateTime datum, string mail)
        {
            var c = l.Cim;
            var kola = c.R18.Stavke.SelectMany(s => Regex.Matches(Regex.Replace(s.Sifra + " " + s.Tekst, @"(?<=\d)[\s\-](?=\d)", ""), @"(?<!\d)\d{12}(?!\d)").Cast<Match>().Select(m => m.Value)).ToList();
            var listova = svi.Where(d => TipDokumenta.JeTovarniList(d.Tip)).Sum(d => d.Cim.Count);
            string Broj(Identifikacija r) => Regex.Replace(r?.Broj ?? "", @"\D", "");
            foreach (var s in svi.Where(d => d.Tip == TipDokumenta.SpisakKola).SelectMany(d => d.Spisak))
                if (listova == 1 || Broj(s.R62).Length == 0 || Broj(s.R62) == Broj(c.R62)) kola.AddRange(s.Kola.Select(k => Regex.Replace(k.Broj ?? "", @"\D", "")).Where(k => k.Length == 12));
            return new ZapisLista
            {
                Datum = datum, Mail = mail ?? "", Fajl = l.Dokument?.Fajl ?? "", Tip = l.Dokument?.Tip ?? "",
                Zemlja = c.R62.Zemlja ?? "", Stanica = c.R62.Stanica ?? "", Preduzece = c.R62.Preduzece ?? "", Broj = c.R62.Broj ?? "",
                R1 = Jedan(c.R1.Tekst), R4 = Jedan(c.R4.Tekst), R8 = Jedan(c.R8.Tekst), R10 = Jedan(c.R10.Tekst), R12 = Jedan(c.R12.Tekst), R16 = Jedan(c.R16.Tekst),
                // šifra 7.1 (codelists.r7) = „Primalac nema pravo raspolaganja“
                R7 = Jedan(c.R7.Tekst) + (c.R7.Stavke.Any(s => Regex.Replace(s.Sifra ?? "", @"\D", "") == "1") ? " [7.1 Primalac nema pravo raspolaganja]" : ""),
                Kola = kola.Distinct().ToList(),
                Masa = Citanje.PoznatiListovi.CeoBrojKg(c.R25?.Ukupno),
            };
        }

        private static string Jedan(string t) => Regex.Replace(Regex.Replace(t ?? "", @"\s*\n\s*", ", "), @"\s+", " ").Trim();
    }

    /// <summary>Rezultat provere jednog CIT 7.</summary>
    internal sealed class Cit7Rezultat
    {
        public string Fajl = "";
        public Cit7Zahtev Z;
        public ZapisLista Veza;
        public List<string> Osnov = new List<string>();
        public List<string> Razlike = new List<string>();
        public List<(string rubrika, string stara, string nova)> Izmene = new List<(string, string, string)>();
        public List<string> Upozorenja = new List<string>();
        public List<string> Napomene = new List<string>();
        /// <summary>„pošiljalac“, „primalac“ ili opis kada nije utvrđeno.</summary>
        public string Podnosilac = "";
        /// <summary>v3.3.0 (B3): čekajući CIT 7 iz ranijeg maila (nije bilo lista) – primenjuje se na list iz ovog maila; ID reda tmpDokument i oznaka maila.</summary>
        public int? CekajuciDokId;
        public string CekajuciIzMaila;
        /// <summary>v3.3.0 (B3): CIT 7 pročitan OCR-om sa skena (za čekajući CIT 7 – dokument nije u ovom mailu).</summary>
        public bool? Ocr;
        /// <summary>v3.3.0 (B3): posao na koji je CIT 7 primenjen (upis); null = nije primenjen.</summary>
        public int? PrimenjenNaPosao;
        /// <summary>v3.3.0 (B3): CIT 7 nije vezan ni za jedan posao – čuva se kao čekajući (stanje\cit7_cekaju.json).</summary>
        public bool Ceka;
        /// <summary>v3.4.0 (P3): čekajući CIT 7 bez lista u ovom mailu – pokušaj samo po broju voza iz imena fajla (bez INTERNO kada posao nije nađen).</summary>
        public bool SamoPoVozu;
    }

    /// <summary>v3.3.0 (B3): CIT 7 koji čeka svoj tovarni list (stanje\cit7_cekaju.json, 30 dana).</summary>
    internal sealed class CekajuciCit7
    {
        public string Fajl { get; set; } = "";
        public string IzMaila { get; set; } = "";
        public DateTime Vreme { get; set; }
        public int? DokId { get; set; }
        public bool Ocr { get; set; }
        public Cit7Zahtev Z { get; set; }

        public const string ImeFajla = "cit7_cekaju.json";

        public static List<CekajuciCit7> Ucitaj(string folder)
        {
            try
            {
                var f = Path.Combine(folder ?? "", ImeFajla);
                return File.Exists(f) ? JsonConvert.DeserializeObject<List<CekajuciCit7>>(File.ReadAllText(f, Encoding.UTF8)) ?? new List<CekajuciCit7>() : new List<CekajuciCit7>();
            }
            catch { return new List<CekajuciCit7>(); }
        }

        public static void Sacuvaj(string folder, List<CekajuciCit7> l)
        {
            Directory.CreateDirectory(folder);
            var f = Path.Combine(folder, ImeFajla);
            var tmp = f + ".tmp";
            File.WriteAllText(tmp, JsonConvert.SerializeObject(l.Where(x => x.Vreme >= DateTime.Now.AddDays(-30)).ToList(), Formatting.Indented), new UTF8Encoding(false));
            if (File.Exists(f)) File.Replace(tmp, f, null); else File.Move(tmp, f);
        }

        /// <summary>
        /// v3.3.11 (R2 #34): CIT 7 koji 30 dana nije našao svoj tovarni list se uklanja iz čekajućih – uz INTERNO poruku (ranije je tiho ispadao pri čuvanju).
        /// </summary>
        public static List<string> UkloniIstekle(string folder, DateTime sada)
        {
            var l = Ucitaj(folder);
            var granica = sada.AddDays(-30);
            var istekli = l.Where(x => x.Vreme < granica).ToList();
            if (istekli.Count == 0) return new List<string>();
            var f = Path.Combine(folder, ImeFajla);
            var tmp = f + ".tmp";
            File.WriteAllText(tmp, JsonConvert.SerializeObject(l.Where(x => x.Vreme >= granica).ToList(), Formatting.Indented), new UTF8Encoding(false));
            if (File.Exists(f)) File.Replace(tmp, f, null); else File.Move(tmp, f);
            return istekli.Select(x => "CIT 7 „" + x.Fajl + "“ (" + x.IzMaila + ", " + x.Vreme.ToString("dd.MM.yyyy") + ") ni posle 30 dana nije našao svoj tovarni list – uklonjen iz čekajućih; ručna provera.").ToList();
        }

        /// <summary>Posle upisa: novi nepovezani CIT 7 se dodaju, primenjeni čekajući se uklanjaju.</summary>
        public static (int dodato, int uklonjeno) Azuriraj(string folder, IEnumerable<Cit7Rezultat> cit7, RezultatProvere r, string oznakaMaila, DateTime vreme)
        {
            var l = Ucitaj(folder);
            int d = 0, u = 0;
            foreach (var c in cit7)
            {
                if (c.CekajuciIzMaila != null && c.PrimenjenNaPosao.HasValue)
                    u += l.RemoveAll(x => x.IzMaila == c.CekajuciIzMaila && x.Fajl == c.Fajl);
                else if (c.Ceka && c.CekajuciIzMaila == null && !l.Any(x => x.IzMaila == oznakaMaila && x.Fajl == c.Fajl))
                {
                    l.Add(new CekajuciCit7
                    {
                        Fajl = c.Fajl, IzMaila = oznakaMaila, Vreme = vreme, DokId = c.CekajuciDokId, Z = c.Z,
                        Ocr = r?.Dokumenti.FirstOrDefault(x => x.Tip == TipDokumenta.Cit7 && x.Fajl == c.Fajl)?.Izvor == "ocr",
                    });
                    d++;
                }
            }
            if (d + u > 0) Sacuvaj(folder, l);
            return (d, u);
        }
    }

    /// <summary>
    /// v2.8.1: CIT 7 – naknadni zahtev (GLV-CIM, Prilog 7; čl. 18 i 19 CIM). Veza sa tovarnim listom (r62, brojevi kola, relacija i
    /// strane), šta se menja (stara → nova vrednost) i provere kao UPOZORENJA U INTERNOM IZVEŠTAJU: duplikat lista sa istim izmenama,
    /// „Primalac nema pravo raspolaganja“ u r7 kada zahtev podnosi pošiljalac, deljenje pošiljke, promena carinskog područja.
    /// Ništa od ovoga se ne šalje pošiljaocu.
    /// </summary>
    internal static class Cit7Provera
    {

        public static List<Cit7Rezultat> Proveri(RezultatProvere r, List<ZapisLista> ranije, DateTime datum, string mail) => Proveri(r, ranije, datum, mail, null);

        /// <summary>v3.3.0 (B3): i čekajući CIT 7 iz ranijih mailova – primenjuju se kada se u ovom mailu pojavi njihov list (znak iz sadržaja, ne samo stanica).</summary>
        public static List<Cit7Rezultat> Proveri(RezultatProvere r, List<ZapisLista> ranije, DateTime datum, string mail, List<CekajuciCit7> cekaju)
        {
            var rez = new List<Cit7Rezultat>();
            // v3.3.0 (B1, UID 1608): CIT 7 se nikad ne vezuje pre tovarnog lista iz istog maila – kandidati su i kopije listova (drugi list istog PDF-a)
            var uMailu = r.Listovi.Concat(r.KopijeListova ?? new List<RezultatLista>()).Where(l => l.Cim != null && string.IsNullOrEmpty(l.Cim.NeprepoznatObrazac))
                .Select(l => { var x = IstorijaListova.Iz(l, r.Dokumenti, datum, mail); x.IzIstogMaila = true; x.Lista = l; return x; })
                .GroupBy(x => x.Fajl + "|" + x.Identifikacija + "|" + x.R1 + "|" + x.R10).Select(g => g.First()).ToList();
            foreach (var ck in cekaju ?? new List<CekajuciCit7>())
            {
                if (ck?.Z == null) continue;
                var (v, os, bod) = uMailu.Count == 0 ? (null, new List<string>(), 0) : Najbolji(ck.Z, uMailu, ck.Fajl);
                if (v == null || bod < 60)
                {
                    // v3.4.0 (P3, UID 3906 – „281.1E-HŽC…CIT7.2.pdf“, „285.1E-KP…CIT7.1.pdf“ čekaju): čekajući CIT 7 sa brojem voza u imenu fajla pokušava se
                    // po broju voza (posao tog voza ≤ 45 dana, jedan kandidat) i kada u mailu nema njegovog lista
                    if (Baza.UpisUBazu.VozIzImenaCit7(ck.Fajl) != null && (datum - ck.Vreme).TotalDays <= Baza.UpisUBazu.DanaCit7PoVozu)
                    {
                        var cv = new Cit7Rezultat { Fajl = ck.Fajl, Z = ck.Z, CekajuciDokId = ck.DokId, CekajuciIzMaila = ck.IzMaila, Ocr = ck.Ocr, SamoPoVozu = true };
                        foreach (var iz in ck.Z.Izmene) cv.Izmene.Add((iz.Rubrika, null, iz.Vrednost));
                        cv.Napomene.Add("Čekajući CIT 7 iz " + ck.IzMaila + " (" + ck.Vreme.ToString("dd.MM.yyyy HH:mm") + ") – pokušaj po broju voza iz imena fajla.");
                        rez.Add(cv);
                    }
                    continue;
                }
                var c0 = new Cit7Rezultat { Fajl = ck.Fajl, Z = ck.Z, Veza = v, Osnov = os, CekajuciDokId = ck.DokId, CekajuciIzMaila = ck.IzMaila, Ocr = ck.Ocr };
                c0.Razlike = Razlike(ck.Z, v);
                foreach (var iz in ck.Z.Izmene) c0.Izmene.Add((iz.Rubrika, StaraVrednost(iz.Rubrika, ck.Z, v), iz.Vrednost));
                c0.Napomene.Add("Čekajući CIT 7 iz " + ck.IzMaila + " (" + ck.Vreme.ToString("dd.MM.yyyy HH:mm") + ") – list je stigao u ovom mailu (" + string.Join(", ", os) + ").");
                rez.Add(c0);
            }
            var cit7 = r.Dokumenti.Where(d => d.Tip == TipDokumenta.Cit7 && d.Cit7 != null).ToList();
            if (cit7.Count == 0) return rez;
            var raniji = (ranije ?? new List<ZapisLista>()).ToList();
            foreach (var d in cit7)
            {
                var z = d.Cit7;
                var c = new Cit7Rezultat { Fajl = d.Fajl, Z = z };
                var (veza, osnov, _) = Najbolji(z, uMailu, d.Fajl);
                // v3.3.0 (B2): list iz ranijeg maila samo uz jak znak (r62, kola, ili pošiljalac/primalac uz broj voza) – ne samo pošiljalac i primalac
                if (veza == null) { var nr = Najbolji(z, raniji, d.Fajl); if (nr.bod >= 60) { veza = nr.veza; osnov = nr.osnov; } }
                // v3.1 (3.0.6 tačka 4.14, UID 031): u mailu je tačno jedan tovarni list (isti mail kao CIT 7), a identifikatori nisu pouzdano pročitani –
                // veza je taj list, kao i u upisu posla (interni izveštaj i upis se slažu)
                // v3.3.0 (B2): samo bez suprotnog znaka (druga identifikacija r62, drugi broj voza)
                if (veza == null && uMailu.Count == 1 && !SuprotanZnak(z, uMailu[0], d.Fajl)) { veza = uMailu[0]; osnov = new List<string> { "jedini tovarni list u istom mailu" }; }
                // v3.2.4 (B2, „RE: Status najave“ 25.11. 14:29: CIT 7 uz CUV 264E i CIM 280F, obe r62 prazne): STARE vrednosti iz CIT 7 jednake trenutnim
                // vrednostima tačno jednog lista u istom mailu, uz isti broj voza kada postoji – CIT 7 se primenjuje, uz INTERNO
                // samo kada CIT 7 nema svoju identifikaciju (r62): CIT 7 sa r62 koji nijedan list maila nema odnosi se na drugi list (CUV_257 – Ljubljana Zalog)
                if (veza == null && uMailu.Count > 1 && Cif(z.Stanica).Length < 5 && Cif(z.Broj).Length == 0)
                {
                    var (v2, os2) = PoStarimVrednostima(z, uMailu, d.Fajl);
                    if (v2 != null)
                    {
                        veza = v2; osnov = os2;
                        c.Napomene.Add("CIT 7 vezan po starim vrednostima i broju voza (" + string.Join(", ", os2) + ") za " + Path.GetFileName(v2.Fajl) + ".");
                    }
                }
                c.Veza = veza; c.Osnov = osnov ?? new List<string>();
                if (veza != null) c.Razlike = Razlike(z, veza);
                else if (uMailu.Count > 0)
                    c.Napomene.Add("U mailu su tovarni listovi " + string.Join(", ", uMailu.Select(x => Path.GetFileName(x.Fajl) + (x.Identifikacija.Length > 0 ? " (r62 " + x.Identifikacija + ")" : " (r62 prazna)")))
                        + ", ali nijedan nema istu identifikaciju, ista kola ni referencu kao CIT 7 – uputna, mesto isporuke i primalac nisu dokaz veze (CIT 7 ih menja).");

                foreach (var iz in z.Izmene)
                    c.Izmene.Add((iz.Rubrika, StaraVrednost(iz.Rubrika, z, veza), iz.Vrednost));

                // 1. duplikat tovarnog lista sa istim izmenama
                if (c.Izmene.Count > 0)
                {
                    var dup = uMailu.FirstOrDefault(k => c.Izmene.All(x => Slicno(x.nova, Polje(k, x.rubrika))));
                    if (dup != null) c.Napomene.Add("Priložen je duplikat tovarnog lista sa istim izmenama: " + Path.GetFileName(dup.Fajl) + ".");
                    else c.Upozorenja.Add("Uz zahtev nije priložen duplikat tovarnog lista sa istim izmenama (" + string.Join(", ", c.Izmene.Select(x => "r" + x.rubrika)) + ") – duplikat sa upisanim izmenama se prilaže uz CIT 7.");
                }

                // v2.9.1 (5.6): CIT 7 koji je potpisao ili overio prevoznik, ili „Correction / Ispravka“ – ne primenjuju se pravila o pravu
                // raspolaganja pošiljaoca/primaoca
                var prevoznikIliIspravka = PrevoznikIliIspravka(z);
                if (prevoznikIliIspravka) c.Napomene.Add("CIT 7 je potpisao/overio prevoznik ili je u pitanju ispravka (Correction) – pravila o pravu raspolaganja pošiljaoca/primaoca se ne primenjuju.");
                // 2. ko podnosi zahtev; pošiljalac → r7 „Primalac nema pravo raspolaganja“
                // poređenje po NAZIVU (prvi deo do zareza), ne po adresi – „EurologSystem Beograd“ nije primalac iz Novog Beograda
                var jePrimalac = Slicno(z.Podnosilac, NazivStrane(veza?.R4)) || Slicno(z.Podnosilac, NazivStrane(z.Primalac));
                var jePosiljalac = !jePrimalac && (Slicno(z.Podnosilac, NazivStrane(veza?.R1)) || Slicno(z.Podnosilac, NazivStrane(z.Posiljalac)));
                c.Podnosilac = jePrimalac ? "primalac" : jePosiljalac ? "pošiljalac"
                    : z.Podnosilac.Length > 0 ? "nije utvrđeno – potpisao „" + z.Podnosilac + "“" + (Slicno(z.Podnosilac, veza?.R7) ? ", naveden u r7 lista (platilac/zastupnik)" : "") + "; nije ni pošiljalac ni primalac iz lista" : "nije utvrđeno (potpis nije pročitan)";
                if (!jePrimalac && !prevoznikIliIspravka)
                {
                    if (veza == null) c.Napomene.Add("CIT 7 je nepovezan – ne može da se proveri da li u r7 tovarnog lista piše „Primalac nema pravo raspolaganja“.");
                    else if (!PrimalacNemaPravo(veza.R7))
                        c.Upozorenja.Add((jePosiljalac ? "Zahtev podnosi pošiljalac" : "Zahtev ne podnosi primalac (" + c.Podnosilac + ")")
                            + ", a u r7 tovarnog lista ne piše „Primalac nema pravo raspolaganja“ (Le destinataire n'a pas le droit de disposer / Empfänger nicht verfügungsberechtigt) – i primalac ima pravo raspolaganja; proveriti ovlašćenje podnosioca.");
                    else c.Napomene.Add("U r7 tovarnog lista piše da primalac nema pravo raspolaganja – zahtev pošiljaoca je u skladu sa tim.");
                }

                // 3. deljenje pošiljke
                var deli = Regex.IsMatch(z.Napomene ?? "", @"deo po[sš]iljke|deli[mč]i[cč]n|podel|razdvoj|\bsplit|partial|teilweise|teil(ung|sendung|lieferung)|fraction|partag", RegexOptions.IgnoreCase)
                           || c.Izmene.Where(x => x.rubrika == "10" || x.rubrika == "12").GroupBy(x => x.rubrika).Any(g => g.Select(x => Kljuc(x.nova)).Distinct().Count() > 1)
                           || (z.BrojeviKola.Count > 0 && veza != null && veza.Kola.Count > z.BrojeviKola.Count && z.BrojeviKola.All(veza.Kola.Contains)
                               && !Regex.IsMatch(z.Kola ?? "", @"\+\s*\d+\s*(wagons?|kola|wagen|vagon\w*)", RegexOptions.IgnoreCase));
                // otkačivanje kola (wagon … detached) nije deljenje pošiljke
                if (deli && (prevoznikIliIspravka || Regex.IsMatch(z.Napomene ?? "", @"detached|otka[čc]|abgeh[äa]ngt|ausgesetzt|uncoupled", RegexOptions.IgnoreCase))) deli = false;
                if (deli) c.Upozorenja.Add("Zahtevom se pošiljka deli (izmena za deo kola ili više novih uputnih stanica) – deljenje pošiljke naknadnim zahtevom nije dozvoljeno.");

                // 4. carinsko područje
                var stara = ZemljaUputne(z, veza, false);
                var nova = ZemljaUputne(z, veza, true);
                if (stara != null && nova != null)
                {
                    if (Podrucje(stara) != Podrucje(nova))
                        c.Upozorenja.Add("Izmena menja carinsko područje (" + Naziv(stara) + " → " + Naziv(nova) + ") – potreban pristanak carinarnice."
                            + (z.BezCarine ? " U CIT 7 je označeno „Nije neophodno obavestiti otpravnu carinu“." : ""));
                    else c.Napomene.Add("Carinsko područje se ne menja (" + Naziv(stara) + (stara != nova ? " → " + Naziv(nova) : "") + ").");
                }
                else if (c.Izmene.Any(x => x.rubrika == "4" || x.rubrika == "10" || x.rubrika == "12"))
                    c.Napomene.Add("Nije utvrđeno da li izmena menja carinsko područje – proveriti zemlju nove uputne stanice.");
                if (c.Izmene.Count == 0) c.Upozorenja.Add("Iz CIT 7 nije pročitano šta se menja (šifra " + (z.Sifre.Count > 0 ? string.Join(", ", z.Sifre) : "nije označena") + ") – proveriti ručno.");
                rez.Add(c);
            }
            return rez;
        }

        /// <summary>v2.9.1: CIT 7 potpisao/overio prevoznik (pečat „… Railways a.s.“, „Rail Cargo“, železnica) ili je obrazac „Correction / Ispravka“.</summary>
        internal static bool PrevoznikIliIspravka(Cit7Zahtev z)
        {
            var t = (z.Napomene ?? "") + "\n" + (z.Tekst ?? "");
            if (Regex.IsMatch(t, @"(?<!\p{L})(correction|corrections|ispravka|ispravke|berichtigung|korrektur|rectification)(?!\p{L})", RegexOptions.IgnoreCase)) return true;
            return Regex.IsMatch((z.Podnosilac ?? "") + " " + (z.Tekst ?? ""), @"(?<!\p{L})(railways?|rail\s+cargo|cargo\s+rail|eisenbahn|bahn\s+ag|železnic\w*|zeleznic\w*|vasut|vasút|carrier|prevoznik|beförderer|beforderer|transporteur)(?!\p{L})", RegexOptions.IgnoreCase)
                   && !Regex.IsMatch(z.Podnosilac ?? "", @"(?<!\p{L})(logisti\w*|spedi\w*|forwarding|walter)(?!\p{L})", RegexOptions.IgnoreCase);
        }

        // ------------------------------------------------------------------------------------------- veza sa listom

        /// <summary>
        /// v2.8.2: veza CIT 7 – tovarni list samo po POUZDANIM podacima: identifikacija (r62) iz CIT 7, brojevi kola ili referenca
        /// pošiljaoca (r8). Uputna stanica, mesto isporuke i primalac NISU dokaz veze – CIT 7 ih upravo menja. Identifikacija bez
        /// broja otpravljanja važi samo kada je jedini kandidat sa tom zemljom, stanicom i preduzećem. Nema pouzdane veze → null (nepovezan).
        /// </summary>
        /// <summary>
        /// v3.2.4 (B2): veza CIT 7 sa listom istog maila kada identifikatori nisu popunjeni – stare vrednosti iz zaglavlja CIT 7 (uputna / šifra uputne /
        /// primalac pre izmene) jednake su trenutnim vrednostima lista za SVE rubrike koje CIT 7 menja (bar jedna poređena), a broj voza (3–4 cifre u
        /// imenu fajla CIT 7 i u r8 / imenu fajla lista) se poklapa kada je poznat na obe strane. Tačno jedan kandidat → veza; inače null.
        /// </summary>
        internal static (ZapisLista veza, List<string> osnov) PoStarimVrednostima(Cit7Zahtev z, List<ZapisLista> kandidati, string fajlCit7)
        {
            HashSet<string> Vozovi(params string[] t) => new HashSet<string>(t.Where(x => !string.IsNullOrEmpty(x))
                .SelectMany(x => Regex.Matches(Path.GetFileNameWithoutExtension(x) + " " + x, @"(?<!\d)(\d{3,4})(?:[A-Z]\b|(?!\d))").Cast<Match>().Select(m => m.Groups[1].Value))
                .Where(v => !Regex.IsMatch(v, @"^(19|20)\d\d$")));
            var voz7 = Vozovi(Path.GetFileName(fajlCit7 ?? ""));
            var pogodci = new List<(ZapisLista k, List<string> osnov)>();
            foreach (var k in kandidati)
            {
                var osnov = new List<string>();
                var poredjeno = 0; var ok = true;
                foreach (var rub in z.Izmene.Select(x => x.Rubrika).Distinct())
                {
                    var stara = rub == "10" ? z.MestoIzdavanja : rub == "12" ? Regex.Match(z.StanicaIzdavanja ?? "", @"\d{2}\s?\d{5}-?\d").Value : rub == "4" ? z.Primalac : null;
                    var sada = Polje(k, rub);
                    if (string.IsNullOrWhiteSpace(stara) || string.IsNullOrWhiteSpace(sada)) continue;
                    poredjeno++;
                    var isto = rub == "12" ? Cif(stara).Length >= 7 && Cif(sada).Length >= 7 && Cif(stara).Substring(0, 7) == Cif(sada).Substring(0, 7) : Slicno(stara, sada);
                    if (!isto) { ok = false; break; }
                    osnov.Add("stara r" + rub + " „" + Regex.Replace(stara, @"\s+", " ").Trim() + "“");
                }
                if (!ok || poredjeno == 0) continue;
                var vozL = Vozovi(Path.GetFileName(k.Fajl ?? ""), k.R8);
                if (voz7.Count > 0 && vozL.Count > 0)
                {
                    if (!voz7.Overlaps(vozL)) continue;
                    osnov.Add("broj voza " + voz7.Intersect(vozL).First());
                }
                pogodci.Add((k, osnov));
            }
            return pogodci.Count == 1 ? (pogodci[0].k, pogodci[0].osnov) : (null, null);
        }

        private static (ZapisLista veza, List<string> osnov, int bod) Najbolji(Cit7Zahtev z, List<ZapisLista> kandidati, string fajlCit7)
        {
            var pogodci = new List<(ZapisLista k, List<string> osnov, int bod)>();
            foreach (var k in kandidati)
            {
                var osnov = new List<string>();
                var b = Bodovi(z, k, osnov, kandidati, fajlCit7);
                if (b > 0) pogodci.Add((k, osnov, b));
            }
            if (pogodci.Count == 0) return (null, null, 0);
            var naj = pogodci.OrderByDescending(x => x.bod).ThenByDescending(x => x.k.Datum).First();
            return (naj.k, naj.osnov, naj.bod);
        }

        private static string Cif(string s) => Regex.Replace(s ?? "", @"\D", "");

        private static bool IstaIdBezBroja(Cit7Zahtev z, ZapisLista k) =>
            Cif(z.Stanica).Length >= 5 && Cif(z.Stanica) == Cif(k.Stanica) && Cif(z.Zemlja).Length == 2 && Cif(z.Zemlja) == Cif(k.Zemlja)
            && Cif(z.Preduzece).Length == 4 && Cif(z.Preduzece) == Cif(k.Preduzece);

        /// <summary>
        /// v3.3.0 (B2): znaci veze CIT 7 – tovarni list: (1) identifikacija r62 (zemlja + stanica + preduzeće + broj; bez broja na jednoj strani samo kada
        /// je list jedini te stanice i preduzeća); (2) pošiljalac i primalac CIT 7 ↔ r1 / r4 lista; (3) broj voza iz imena fajla („144.1.E-KP-08-26-CIT7.3“ →
        /// 144) ↔ ime fajla / r8 lista; (4) brojevi kola; (5) referenca r8 sa bar jednom cifrom. Stanica sama (uputna, mesto) nikad nije znak.
        /// Suprotan znak (druga r62, drugi broj voza) poništava vezu.
        /// </summary>
        internal static int Bodovi(Cit7Zahtev z, ZapisLista k, List<string> osnov, List<ZapisLista> svi, string fajlCit7)
        {
            var b = 0;
            if (Cif(z.Broj).Length >= 5 && Cif(z.Broj) == Cif(k.Broj) && Cif(z.Stanica).Length >= 5 && Cif(z.Stanica) == Cif(k.Stanica))
            { b += 100; osnov.Add("identifikacija r62 " + z.Identifikacija); }
            else if ((Cif(z.Broj).Length == 0 || Cif(k.Broj).Length == 0) && IstaIdBezBroja(z, k) && svi.Count(x => IstaIdBezBroja(z, x)) == 1)
            { b += 60; osnov.Add("identifikacija bez broja otpravljanja " + z.Identifikacija + " (jedini list te stanice i preduzeća)"); }
            var zajednicka = z.BrojeviKola.Intersect(k.Kola).Count();
            if (zajednicka > 0) { b += 60; osnov.Add("brojevi kola (" + zajednicka + ")"); }
            // pošiljalac i primalac iz „Podaci o pošiljci“ CIT 7 = r1 i r4 lista (oba)
            if (Slicno(NazivStrane(z.Posiljalac), NazivStrane(k.R1)) && Slicno(NazivStrane(z.Primalac), NazivStrane(k.R4)))
            { b += 50; osnov.Add("pošiljalac i primalac (r1/r4)"); }
            // broj voza iz imena fajla CIT 7 ↔ ime fajla / r8 lista
            var voz7 = Dosije.Vozovi(Path.GetFileName(fajlCit7 ?? ""));
            var vozL = Dosije.Vozovi(Path.GetFileName((k.Fajl ?? "").Split('/', '\\').Last()), k.R8);
            if (voz7.Count > 0 && voz7.Overlaps(vozL)) { b += 50; osnov.Add("broj voza " + voz7.Intersect(vozL).First() + " (ime fajla)"); }
            // referenca pošiljaoca (r8) u tekstu CIT 7 – bez opštih reči („Train no:“, „Ref.“); v3.3.0 (B2, UID 1624 „POGGIO RUSCO“): mora imati cifru
            var r8 = Regex.Replace(Kljuc(k.R8), @"^(train no|train|zug nr|ref|reference|referenca|referenz|order|nalog)\s*", "").Trim();
            if (r8.Length >= 4 && Regex.IsMatch(r8, @"\d") && (Regex.IsMatch(r8, "[a-z]") || r8.Length >= 6)
                && (" " + Kljuc(z.Tekst) + " ").Contains(" " + r8 + " "))
            { b += 50; osnov.Add("referenca r8 „" + k.R8 + "“"); }
            if (b > 0 && SuprotanZnak(z, k, fajlCit7)) { osnov.Clear(); return 0; }
            return b;
        }

        /// <summary>v3.3.0 (B2): suprotan znak – obe strane imaju punu identifikaciju r62 i ona se razlikuje, ili oba imaju broj voza i on se razlikuje.</summary>
        internal static bool SuprotanZnak(Cit7Zahtev z, ZapisLista k, string fajlCit7)
        {
            if (Cif(z.Broj).Length >= 5 && Cif(k.Broj).Length >= 5 && Cif(z.Stanica).Length >= 5 && Cif(k.Stanica).Length >= 5
                && (Cif(z.Broj) != Cif(k.Broj) || Cif(z.Stanica) != Cif(k.Stanica))) return true;
            var voz7 = Dosije.Vozovi(Path.GetFileName(fajlCit7 ?? ""));
            var vozL = Dosije.Vozovi(Path.GetFileName((k.Fajl ?? "").Split('/', '\\').Last()), k.R8);
            return voz7.Count > 0 && vozL.Count > 0 && !voz7.Overlaps(vozL);
        }

        private static List<string> Razlike(Cit7Zahtev z, ZapisLista k)
        {
            var r = new List<string>();
            void Uporedi(string naziv, string cit7, string list, string rub)
            {
                if (!string.IsNullOrWhiteSpace(cit7) && !string.IsNullOrWhiteSpace(list) && !Slicno(NazivStrane(cit7), NazivStrane(list)) && !Slicno(cit7, list))
                    r.Add(naziv + ": u CIT 7 „" + Skrati(cit7) + "“, u " + rub + " lista „" + Skrati(list) + "“");
            }
            Uporedi("pošiljalac", z.Posiljalac, k.R1, "r1");
            Uporedi("primalac", z.Primalac, k.R4, "r4");
            Uporedi("mesto preuzimanja", z.Preuzimanje, k.R16, "r16");
            if (z.Identifikacija.Length > 0 && k.Identifikacija.Length > 0 && Cif(z.Identifikacija) != Cif(k.Identifikacija).Substring(0, Math.Min(Cif(k.Identifikacija).Length, Cif(z.Identifikacija).Length)))
                r.Add("identifikacija: u CIT 7 „" + z.Identifikacija + "“, u r62 lista „" + k.Identifikacija + "“");
            else if (z.Identifikacija.Length > 0 && k.Identifikacija.Length == 0)
                r.Add("identifikacija: u CIT 7 „" + z.Identifikacija + "“, r62 lista je prazna – ne može da se uporedi");
            return r;
        }

        private static string Polje(ZapisLista k, string rubrika)
        {
            switch (rubrika)
            {
                case "1": return k?.R1; case "4": return k?.R4; case "7": return k?.R7; case "10": return k?.R10; case "12": return k?.R12; case "16": return k?.R16;
                default: return null;
            }
        }

        /// <summary>Naziv strane: prvi deo upisa do zareza ili novog reda („DELTA AGRAR DOO, Vladimira Popovića 8A, …“ → „DELTA AGRAR DOO“).</summary>
        private static string NazivStrane(string s) => string.IsNullOrWhiteSpace(s) ? s : Regex.Split(s.Trim(), @"\s*[,\n]\s*")[0];

        private static string StaraVrednost(string rubrika, Cit7Zahtev z, ZapisLista k)
        {
            var izLista = Polje(k, rubrika);
            // šifra stanice po kućicama „7 2 1 6 5 0 3 5“ → „72 16503-5“
            if (rubrika == "12" && Cif(izLista).Length == 8) return Cif(izLista).Substring(0, 2) + " " + Cif(izLista).Substring(2, 5) + "-" + Cif(izLista).Substring(7);
            if (!string.IsNullOrWhiteSpace(izLista)) return izLista;
            switch (rubrika)
            {
                case "4": return z.Primalac;
                case "10": return z.MestoIzdavanja;
                case "12": return Regex.Match(z.StanicaIzdavanja ?? "", @"\d{2}\s?\d{5}-?\d").Value;
                case "1": return z.Posiljalac;
                case "16": return z.Preuzimanje;
                default: return "";
            }
        }

        // ------------------------------------------------------------------------------------------- pomoćno

        private static readonly HashSet<string> Opste = new HashSet<string> { "doo", "d", "o", "srl", "s", "r", "l", "gmbh", "kft", "sa", "ag", "ltd", "ad", "zrt", "spa", "sro", "s.r.o", "a", "e", "c", "um", "u", "m" };

        private static string Kljuc(string s) => PraviloKp.Normalizuj(s ?? "");

        /// <summary>Isti subjekt/mesto: bar jedna značajna reč (4+ slova, nije pravni oblik) ili ista šifra stanice.</summary>
        internal static bool Slicno(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
            var ca = Cif(a); var cb = Cif(b);
            if (ca.Length >= 7 && cb.Length >= 7 && ca.Substring(0, 7) == cb.Substring(0, 7)) return true;
            var ra = Kljuc(a).Split(' ').Where(w => w.Length >= 4 && !Opste.Contains(w) && !Regex.IsMatch(w, @"^\d+$") && !Zemlje.Contains(w)).ToList();
            var rb = new HashSet<string>(Kljuc(b).Split(' '));
            return ra.Count > 0 && ra.Take(3).Any(rb.Contains);
        }

        private static readonly HashSet<string> Zemlje = new HashSet<string> { "srbija", "serbia", "serbien", "slovenia", "slovenija", "italy", "italia", "hungary", "romania", "croatia", "hrvatska", "austria", "germany", "deutschland" };

        private static bool PrimalacNemaPravo(string r7) =>
            Regex.IsMatch(Kljuc(r7), @"primalac nema pravo raspolaganja|destinataire n a pas le droit de disposer|empfanger (ist )?nicht verfugungsberechtigt|consignee (has )?no right (of|to) dispos");

        private static string ZemljaUputne(Cit7Zahtev z, ZapisLista k, bool nova)
        {
            string IzSifre(string s) { var c = Cif(s); return c.Length >= 7 && Provere.UicIso.TryGetValue(c.Substring(0, 2), out var iso) ? iso : null; }
            string IzTeksta(string s)
            {
                if (string.IsNullOrWhiteSpace(s)) return null;
                foreach (var kv in Provere.IsoPoNazivu) if (Regex.IsMatch(s, @"(?<!\p{L})" + Regex.Escape(kv.Key) + @"(?!\p{L})", RegexOptions.IgnoreCase)) return kv.Value;
                var m = Regex.Match(s, @"(?<![\p{L}])([A-Z]{2})(?![\p{L}])\s*$");
                return m.Success && (Provere.Eu.Contains(m.Groups[1].Value) || Provere.UicIso.ContainsValue(m.Groups[1].Value)) ? m.Groups[1].Value : null;
            }
            if (nova)
            {
                var r12 = z.Izmene.FirstOrDefault(x => x.Rubrika == "12")?.Vrednost;
                var r10 = z.Izmene.FirstOrDefault(x => x.Rubrika == "10")?.Vrednost;
                var r4 = z.Izmene.FirstOrDefault(x => x.Rubrika == "4")?.Vrednost;
                if (r12 == null && r10 == null) return r4 == null ? null : ZemljaUputne(z, k, false); // menja se samo primalac – uputna ostaje
                return IzSifre(r12) ?? IzTeksta(r10) ?? IzTeksta(r12);
            }
            return IzSifre(k?.R12) ?? IzSifre(z.StanicaIzdavanja) ?? IzTeksta(z.StanicaIzdavanja) ?? IzTeksta(k?.R10) ?? IzTeksta(z.MestoIzdavanja);
        }

        private static string Podrucje(string iso) => Provere.Eu.Contains(iso) ? "EU" : iso;
        private static string Naziv(string iso) => Provere.Eu.Contains(iso) ? iso + " (EU)" : iso;
        private static string Skrati(string s) { s = Regex.Replace(s ?? "", @"\s+", " ").Trim(); return s.Length > 80 ? s.Substring(0, 77) + "…" : s; }

        // ------------------------------------------------------------------------------------------- izveštaj (interni, srpski)

        private static string StaSeMenja(string rubrika)
        {
            switch (rubrika)
            {
                case "4": return "primalac";
                case "10": return "mesto isporuke (uputna)";
                case "12": return "šifra uputne stanice";
                case "1": return "pošiljalac";
                case "20": return "plaćanje troškova";
                case "13": return "komercijalni uslovi";
                default: return "rubrika " + rubrika;
            }
        }

        public static string Naslov(IEnumerable<Cit7Rezultat> l, string naslovMaila) =>
            "[INTERNO] CIT 7 – naknadni zahtev – " + Regex.Replace(naslovMaila ?? "", @"\s+", " ").Trim();

        public static string Tekst(List<Cit7Rezultat> lista, PravilaSkup p, string uvod = null)
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(uvod)) sb.AppendLine(uvod).AppendLine();
            sb.AppendLine("CIT 7 – NAKNADNI ZAHTEV (interno – ne šalje se pošiljaocu)");
            foreach (var c in lista)
            {
                var z = c.Z;
                sb.AppendLine();
                sb.AppendLine("Fajl: " + Path.GetFileName(c.Fajl));
                sb.AppendLine("Zahtev za " + (z.Cuv ? "kolski list CUV" : "tovarni list CIM") + (z.Identifikacija.Length > 0 ? " " + z.Identifikacija : "")
                              + (z.Broj.Length == 0 && z.Identifikacija.Length > 0 ? " (broj otpravljanja nije upisan)" : "")
                              + (z.Sifre.Count > 0 ? "; šifra zahteva " + string.Join(", ", z.Sifre) : ""));
                sb.AppendLine("Podnosilac: " + c.Podnosilac + (z.Datum.Length > 0 ? ", " + z.Datum : ""));
                sb.AppendLine("Tovarni list: " + (c.Veza != null ? c.Veza.Opis + " – veza po: " + string.Join(", ", c.Osnov) : "NEPOVEZAN – nema pouzdane veze (identifikacija r62 iz CIT 7, brojevi kola, referenca) ni u ovom mailu ni među ranije obrađenim listovima; proveriti ručno"));
                foreach (var x in c.Razlike) sb.AppendLine("  razlika – " + x);
                if (c.Razlike.Count > 0) sb.AppendLine("  → proveriti da li se CIT 7 odnosi na ovaj list.");
                if (c.Izmene.Count > 0)
                {
                    sb.AppendLine("Šta se menja: " + string.Join(", ", c.Izmene.Select(x => StaSeMenja(x.rubrika)).Distinct()));
                    foreach (var x in c.Izmene)
                        sb.AppendLine("  Rubrika " + Izvestaj.RubrikaKolona(p, x.rubrika, false) + ": " + (string.IsNullOrWhiteSpace(x.stara) ? "(nije poznato)" : x.stara) + "  →  " + x.nova);
                }
                if (c.Upozorenja.Count > 0)
                {
                    sb.AppendLine("Upozorenja:");
                    for (int i = 0; i < c.Upozorenja.Count; i++) sb.AppendLine("  " + (i + 1) + ". " + c.Upozorenja[i]);
                }
                foreach (var n in c.Napomene) sb.AppendLine("Napomena: " + n);
            }
            return sb.ToString();
        }

        public static string Html(List<Cit7Rezultat> lista, PravilaSkup p, string uvod = null)
        {
            string E(string s) => WebUtility.HtmlEncode(s ?? "");
            var sb = new StringBuilder("<div style=\"font-family:Segoe UI,Arial,sans-serif;font-size:13px\">");
            if (!string.IsNullOrEmpty(uvod)) sb.Append("<p>" + E(uvod).Replace("\n", "<br>") + "</p>");
            sb.Append("<h3 style=\"margin:8px 0\">CIT 7 – naknadni zahtev <span style=\"font-weight:normal;color:#666\">(interno – ne šalje se pošiljaocu)</span></h3>");
            foreach (var c in lista)
            {
                var z = c.Z;
                sb.Append("<p><b>" + E(Path.GetFileName(c.Fajl)) + "</b><br>Zahtev za " + E((z.Cuv ? "kolski list CUV" : "tovarni list CIM") + (z.Identifikacija.Length > 0 ? " " + z.Identifikacija : "")
                    + (z.Broj.Length == 0 && z.Identifikacija.Length > 0 ? " (broj otpravljanja nije upisan)" : "")) + "<br>Podnosilac: " + E(c.Podnosilac + (z.Datum.Length > 0 ? ", " + z.Datum : ""))
                    + "<br>Tovarni list: " + (c.Veza != null ? E(c.Veza.Opis) + " – veza po: " + E(string.Join(", ", c.Osnov)) : "<b style=\"color:#b00020\">NEPOVEZAN – nema pouzdane veze (identifikacija r62, brojevi kola, referenca); proveriti ručno</b>") + "</p>");
                if (c.Razlike.Count > 0)
                    sb.Append("<p style=\"color:#8a5a00\">Razlike između CIT 7 i lista:<br>" + string.Join("<br>", c.Razlike.Select(x => "– " + E(x))) + "<br>→ proveriti da li se CIT 7 odnosi na ovaj list.</p>");
                if (c.Izmene.Count > 0)
                {
                    sb.Append("<table style=\"border-collapse:collapse;font-size:13px\"><tr style=\"background:#d9d9d9\"><th style=\"border:1px solid #999;padding:3px 6px\">Rubrika</th><th style=\"border:1px solid #999;padding:3px 6px\">Sada (stara vrednost)</th><th style=\"border:1px solid #999;padding:3px 6px\">Nova vrednost</th></tr>");
                    foreach (var x in c.Izmene)
                        sb.Append("<tr><td style=\"border:1px solid #999;padding:3px 6px\">" + E("Rubrika " + Izvestaj.RubrikaKolona(p, x.rubrika, false)) + "</td><td style=\"border:1px solid #999;padding:3px 6px\">" + E(string.IsNullOrWhiteSpace(x.stara) ? "(nije poznato)" : x.stara)
                                  + "</td><td style=\"border:1px solid #999;padding:3px 6px\"><b>" + E(x.nova) + "</b></td></tr>");
                    sb.Append("</table>");
                }
                if (c.Upozorenja.Count > 0) sb.Append("<p style=\"color:#b06000\"><b>Upozorenja</b></p><ol>" + string.Join("", c.Upozorenja.Select(x => "<li>" + E(x) + "</li>")) + "</ol>");
                foreach (var n in c.Napomene) sb.Append("<p style=\"color:#555\">Napomena: " + E(n) + "</p>");
            }
            return sb.Append("</div>").ToString();
        }
    }
}
