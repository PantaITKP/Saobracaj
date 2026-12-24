using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>
    /// v3.1 (PROMPT_v3.1 tačka 5): klijent za čitanje strane preko Claude API-ja. v3.2 (tačka 0.1): implementacija <see cref="ApiKlijentHttp"/>
    /// (HttpClient, bez NuGet paketa „Anthropic“).
    /// Ulaz: PNG strane, sistemsko uputstvo (kešira se – prompt caching), model. Izlaz: tekst odgovora (JSON) i tokeni (ulaz, izlaz, keš).
    /// Greška → izuzetak (<see cref="ApiGreska"/>), bez ključa u poruci.
    /// </summary>
    internal interface IApiKlijent
    {
        ApiOdgovor Procitaj(byte[] png, string sistem, string uputstvo, string model);
    }

    /// <summary>Rubrika koju je vratio API: vrednost, citat iz dokumenta (dokaz) i pouzdanost 0–1.</summary>
    internal sealed class ApiRubrika
    {
        public string Vrednost = "", Citat = "";
        public double Pouzdanost;
        /// <summary>Bez citata vrednost nije dokaz za grešku („nema dokaza – nema tvrdnje“).</summary>
        public bool ImaDokaz => !string.IsNullOrWhiteSpace(Citat) && !string.IsNullOrWhiteSpace(Vrednost);
    }

    internal sealed class ApiStrana
    {
        public string Vrsta = "";
        public double PouzdanostVrste;
        public Dictionary<string, ApiRubrika> Rubrike = new Dictionary<string, ApiRubrika>(StringComparer.OrdinalIgnoreCase);
        public bool IzKesa;
        /// <summary>v3.2.4 (F, odluka 26.11.): za stranu „ostalo“ – šta strana jeste (faktura, carinska/tranzitna deklaracija, potvrda…) i citat sa strane
        /// koji to pokazuje (naslov, natpis). Samo uz <see cref="CitanjeApi.SistemVrsta"/>.</summary>
        public string OpisVrste = "", CitatVrste = "";
        /// <summary>v3.2: tokeni ovog poziva (0 kada je iz keša).</summary>
        public int Ulaz, Izlaz, KesUpis, KesCitanje;
    }

    /// <summary>
    /// v3.1 (tačka 5): čitanje slabo čitljivih strana preko Claude API-ja – UGRAĐENO, ISKLJUČENO dok korisnik ne uključi (CitanjeApi = Ukljuceno).
    /// - kada: strana CIM/CUV/spiska sa OCR pouzdanošću ispod <see cref="PragOcr"/>, strana nesigurne vrste, rubrika označena kao nečitljiva;
    /// - svaka strana se šalje najviše jednom (keš po SHA-256 slike strane u stanje\api_kes);
    /// - dnevni limit strana (podešavanje); kad se dostigne – lokalni OCR + INTERNO;
    /// - u logu samo „ključ učitan: da/ne“ i broj poslatih strana – nikad sadržaj;
    /// - greška API-ja nikad ne prekida obradu – nastavlja se sa lokalnim OCR-om.
    /// </summary>
    internal sealed class CitanjeApi
    {
        public static readonly string[] TrazeneRubrike = { "1", "4", "7", "8", "9", "10", "13", "16", "18", "21", "23", "24", "25", "29", "57", "58a", "62" };
        public const double PragOcr = 0.80;

        private readonly AgentConfig cfg;
        private readonly Log log;
        public IApiKlijent Klijent;
        public readonly List<string> Interno = new List<string>();

        public CitanjeApi(AgentConfig cfg, Log log, IApiKlijent klijent = null) { this.cfg = cfg; this.log = log; Klijent = klijent; }

        /// <summary>API je uključen i spreman: prekidač, ključ (DPAPI) i klijent.</summary>
        public bool Spreman => cfg.CitanjeApi && (cfg.ApiSamoKes || (!string.IsNullOrEmpty(cfg.ApiKljuc) && Klijent != null));

        /// <summary>Da li stranu treba poslati: tip CIM/CUV/spisak sa OCR pouzdanošću ispod praga, nesigurna vrsta ili nečitljive rubrike.</summary>
        public static bool TrebaPoslati(string tip, double ocrPouzdanost, bool nesigurnaVrsta, bool imaNecitljivih) =>
            nesigurnaVrsta || ((TipDokumenta.JeTovarniList(tip) || tip == TipDokumenta.SpisakKola) && ((ocrPouzdanost > 0 && ocrPouzdanost < PragOcr) || imaNecitljivih));

        /// <summary>v3.2: najmanja pouzdanost koju API navodi da bi se rubrika koristila umesto OCR-a.</summary>
        public const double PragApi = 0.80;

        internal const string Sistem = "You read ONE scanned page of a railway consignment note (CIM consignment note or CUV wagon note, standard UIC form; "
            + "CIT 23 wagon lists are separate pages) for the Serbian rail operator Kombinovani prevoz (UIC company code 3212).\n"
            + "Return ONLY a JSON object, no other text:\n"
            + "{\"vrsta\":\"cim|cuv|spisak_kola|ostalo\",\"pouzdanost_vrste\":0-1,\"rubrike\":{\"r1\":{\"vrednost\":\"\",\"citat\":\"\",\"pouzdanost\":0-1}, ...}}\n"
            + "Boxes (use these keys): r1, r4, r7, r8, r9, r10, r13, r16, r18, r21, r23, r24, r25, r29, r57, r58a, r62. Box numbers are printed in the corners of the form.\n"
            + "For each box:\n"
            + "- \"citat\": the characters actually visible in that box, copied as written (typed, handwritten or stamped), lines separated by \\n. Do not correct or complete them. "
            + "If citat would be exactly the same as vrednost, write \"citat\":\"=\" instead of repeating it.\n"
            + "- \"vrednost\": the same content, cleaned only of obvious form noise (printed box captions, dotted lines), lines separated by \\n.\n"
            + "- \"pouzdanost\": your confidence 0-1 that vrednost is exactly what is written. Use below 0.8 if any character is uncertain.\n"
            + "- Box empty: vrednost \"\", citat \"\", pouzdanost 1. Box not readable: vrednost \"\", citat \"\", pouzdanost 0.\n"
            + "Box rules:\n"
            + "- r62 (identification of the consignment): country code (2 digits), station code with check digit, company code (4 digits), consignment number with check digit, e.g. \"72 16513-4 3212 12345-6\". Write only the digits you see; keep the hyphen before a check digit.\n"
            + "- r25 (mass): every mass on its own line with its printed or written label, e.g. \"Netto 1 166 525\\nTara 700 620\\nBrutto 1 867 145\"; keep units (kg, t) if written.\n"
            + "- r18 and r21: wagon numbers exactly as written (12 digits, check digit after the hyphen); goods description as written.\n"
            + "- r24: NHM code digits as written.\n"
            + "If the page is upside down or rotated, read it in its correct orientation.\n"
            + "Never guess a character. Never copy content from one box into another. Never fill a box from general knowledge or from another page.";

        /// <summary>
        /// v3.6.0 (A8, S2 r62/r4/r23/r7): uputstvo za isečak JEDNE rubrike (veća rezolucija, samo ta rubrika) – kada čitanje cele strane te rubrike
        /// nije dovoljno pouzdano. Odgovor ima isti oblik kao za celu stranu (samo jedna rubrika), pa važe iste provere.
        /// </summary>
        internal static string SistemIsecak(string id) =>
            "You read ONE CROPPED BOX of a scanned railway consignment note (CIM consignment note or CUV wagon note, standard UIC form) for the Serbian rail operator "
            + "Kombinovani prevoz (UIC company code 3212). The image shows box r" + id + " (" + NazivRubrikeIsecka(id) + ") enlarged; parts of neighbouring boxes may be visible at the edges – ignore them.\n"
            + "Return ONLY a JSON object, no other text:\n"
            + "{\"vrsta\":\"cim\",\"pouzdanost_vrste\":1,\"rubrike\":{\"r" + id + "\":{\"vrednost\":\"\",\"citat\":\"\",\"pouzdanost\":0-1}}}\n"
            + "- \"citat\": the characters actually visible in box r" + id + ", copied as written (typed, handwritten or stamped), lines separated by \\n. Do not correct or complete them. "
            + "If citat would be exactly the same as vrednost, write \"citat\":\"=\" instead of repeating it.\n"
            + "- \"vrednost\": the same content, cleaned only of obvious form noise (printed box captions, dotted lines), lines separated by \\n.\n"
            + "- \"pouzdanost\": your confidence 0-1 that vrednost is exactly what is written. Use below 0.8 if any character is uncertain.\n"
            + "- Box empty: vrednost \"\", citat \"\", pouzdanost 1. Box not readable: vrednost \"\", citat \"\", pouzdanost 0.\n"
            + (id == "62" ? "- r62: country code (2 digits), station code with check digit, company code (4 digits), consignment number with check digit, e.g. \"72 16513-4 3212 12345-6\". Write only the digits you see; keep the hyphen before a check digit.\n" : "")
            + (id == "23" ? "- r23: write X only if the RID box is actually ticked/crossed; an empty tick box is empty.\n" : "")
            + "Never guess a character. Never fill the box from general knowledge.";

        /// <summary>v3.8.0 (A6, R-L628): uputstvo za carinsku / T1 stranu – samo tarifna oznaka robe (polje 33 „Commodity code“), odgovor kao rubrika r33.</summary>
        internal const string SistemTarifa =
            "You read ONE scanned page of a customs document (transit declaration T1/T2, export declaration, SAD form) for the Serbian rail operator Kombinovani prevoz.\n"
            + "Find ONLY the commodity / tariff code of the goods (box 33 \"Commodity code\" / \"Tarifna oznaka\" / \"Warennummer\"; HS code with 6, 8 or 10 digits, e.g. \"2621 90 00\").\n"
            + "Return ONLY a JSON object, no other text:\n"
            + "{\"vrsta\":\"carinska\",\"pouzdanost_vrste\":1,\"rubrike\":{\"r33\":{\"vrednost\":\"\",\"citat\":\"\",\"pouzdanost\":0-1}}}\n"
            + "- \"vrednost\": every commodity code on the page, one per line, digits as written. \"citat\": the characters actually visible, copied as written. "
            + "If citat would be exactly the same as vrednost, write \"citat\":\"=\".\n"
            + "- \"pouzdanost\": your confidence 0-1 that vrednost is exactly what is written. No commodity code on the page: vrednost \"\", citat \"\", pouzdanost 1.\n"
            + "Never take a number from another box (MRN, VAT number, mass, value, reference). Never guess a digit.";

        private static string NazivRubrikeIsecka(string id) =>
            id == "62" ? "identification of the consignment: country, station, company, consignment number" : id == "4" ? "consignee: name and address"
            : id == "7" ? "consignor's declarations (e.g. who pays the carriage charges)" : id == "23" ? "RID tick box" : id == "1" ? "consignor: name and address" : "box " + id;

        /// <summary>
        /// v3.2.4 (F, odluka 26.11.): uputstvo za stranu koja liči na obrazac CIM/CUV, a nije pročitana kao tovarni list – isto kao <see cref="Sistem"/>,
        /// uz „opis_vrste“ i „citat_vrste“ (šta strana jeste i natpis sa strane koji to dokazuje). Poseban ključ keša – ostale strane se ne šalju ponovo.
        /// </summary>
        internal const string SistemVrsta = Sistem + "\n"
            + "This page only LOOKS like a consignment note form. Decide first what it really is. Add two fields to the JSON:\n"
            + "- \"opis_vrste\": what the page is, in a few English words (e.g. \"commercial invoice\", \"transit declaration T1\", \"export declaration\", \"phytosanitary certificate\", "
            + "\"delivery note\", \"CMR road consignment note\", \"back side of a consignment note\", \"CIM consignment note\").\n"
            + "- \"citat_vrste\": the title or printed words on the page that show this, copied exactly as written (empty if there are none).\n"
            + "Use \"vrsta\":\"ostalo\" for anything that is not the front side of a CIM consignment note, CUV wagon note or CIT 23 wagon list.";

        /// <summary>
        /// v3.8.2 (A2, N72, odluka korisnika 24.12.): brzo razvrstavanje fotografije koja se ne čita (mail već ima list i spisak) – samo vrsta, bez rubrika.
        /// </summary>
        internal const string SistemFotografija = "You see ONE photo attached to an e-mail about a freight train in Serbia. Decide only WHAT it shows. Do not read the fields.\n"
            + "Return ONLY a JSON object, no other text: {\"vrsta\":\"ostalo\",\"pouzdanost_vrste\":0-1,\"opis_vrste\":\"\",\"citat_vrste\":\"\"}\n"
            + "- \"opis_vrste\" is exactly one of: \"cim consignment note\", \"cuv wagon note\", \"k200 form\", \"wagon list\", \"invoice\", \"customs document\", \"other document\", \"photo\".\n"
            + "- cim or cuv: the form has a printed box (field 30) with \"CIM Consignment Note\" and \"CUV Wagon Note\" and one of them is marked; use the marked one. If you cannot see the mark, use cim and a confidence below 0.8.\n"
            + "- k200 form: printed title \"K 200\", \"K-200\", \"KOL-65\" or \"SPISAK PRELAZA\" of the carrier Kombinovani prevoz.\n"
            + "- wagon list: any other printed or handwritten list of wagon numbers (CIT 23, teretnica, Wagenliste).\n"
            + "- photo: wagons, cargo, people, damage, a signature or a logo - no document.\n"
            + "- \"citat_vrste\": the printed words that show it, copied exactly (empty for a photo).";

        /// <summary>v3.2 (tačka 3): uputstvo za stranu spiska kola (CIT 23 / Wagenliste) – brojevi kola i mase po kolima.</summary>
        internal const string SistemSpisak = "You read ONE scanned page of a railway wagon list (CIT 23 / Wagenliste / spisak kola) for the Serbian rail operator Kombinovani prevoz.\n"
            + "Return ONLY a JSON object, no other text:\n"
            + "{\"vrsta\":\"spisak_kola|cim|cuv|ostalo\",\"pouzdanost_vrste\":0-1,\"kola\":[{\"broj\":\"\",\"citat\":\"\",\"tara\":\"\",\"neto\":\"\",\"bruto\":\"\",\"nhm\":\"\",\"pouzdanost\":0-1}],\"ukupno\":{\"tara\":\"\",\"neto\":\"\",\"bruto\":\"\"}}\n"
            + "- One entry per wagon row, in the order of the list. \"broj\": the 12-digit wagon number as written (keep the hyphen before the check digit). "
            + "\"citat\": the row as written; write \"=\" if it is the same as broj.\n"
            + "- tara, neto, bruto: the masses of that wagon exactly as written (with the decimal separator as written), empty if not on the list. nhm: NHM code if written in the row.\n"
            + "- ukupno: the total row (Ukupno / Insgesamt / Total) if present.\n"
            + "- pouzdanost: your confidence 0-1 that the row is read exactly. Below 0.8 if any digit is uncertain.\n"
            + "If the page is upside down or rotated, read it in its correct orientation. Never guess a digit. Never add wagons that are not on this page.";

        /// <summary>v3.2 (tačka 3): red spiska kola koji je vratio API.</summary>
        internal sealed class ApiKola { public string Broj = "", Citat = "", Tara = "", Neto = "", Bruto = "", Nhm = ""; public double Pouzdanost; }

        /// <summary>v3.2 (tačka 3): kola i red „Ukupno“ iz odgovora API-ja za stranu spiska.</summary>
        internal static (List<ApiKola> kola, string tara, string neto, string bruto) ParsirajSpisak(string json)
        {
            var t = (json ?? "").Trim();
            var i = t.IndexOf('{'); var j = t.LastIndexOf('}');
            if (i < 0 || j <= i) throw new FormatException("API odgovor nije JSON");
            var o = JObject.Parse(t.Substring(i, j - i + 1));
            var l = new List<ApiKola>();
            foreach (var r in (o["kola"] as JArray) ?? new JArray())
                if (r is JObject x)
                {
                    var broj = (string)x["broj"] ?? "";
                    l.Add(new ApiKola { Broj = broj, Citat = (string)x["citat"] == "=" ? broj : (string)x["citat"] ?? "", Tara = (string)x["tara"] ?? "", Neto = (string)x["neto"] ?? "", Bruto = (string)x["bruto"] ?? "", Nhm = (string)x["nhm"] ?? "", Pouzdanost = (double?)x["pouzdanost"] ?? 0 });
                }
            var u = o["ukupno"] as JObject;
            return (l, (string)u?["tara"] ?? "", (string)u?["neto"] ?? "", (string)u?["bruto"] ?? "");
        }

        /// <summary>v3.2: poslednji sirovi odgovor (tekst JSON) – za stranu spiska, koja se raščlanjuje drugačije od tovarnog lista.</summary>
        public string PoslednjiOdgovor = "";

        /// <summary>v3.2: poslednja greška čitanja (HTTP kod i poruka bez ključa, limit) – za dnevnik strana.</summary>
        public string PoslednjaGreska = "";

        private string ApiFolder => string.IsNullOrEmpty(cfg.ApiFolder) ? cfg.StanjeFolder : cfg.ApiFolder;
        private string KesFolder => string.IsNullOrEmpty(cfg.ApiKesFolder) ? Path.Combine(cfg.StanjeFolder, "api_kes") : cfg.ApiKesFolder;

        /// <summary>
        /// Čita stranu (keš, pa API). null = nije pročitano (isključeno, limit, greška) – nastavlja se sa lokalnim OCR-om.
        /// Ključ keša: SHA-256 slike strane + uputstva i modela (promena uputstva = novo čitanje). Više procesa (pred-čitanje) ne šalje istu stranu dvaput.
        /// </summary>
        public ApiStrana Procitaj(byte[] png, string opis, string sistem = null, string model = null)
        {
            PoslednjaGreska = "";
            if (!Spreman || png == null || png.Length == 0) { PoslednjaGreska = "API nije uključen"; return null; }
            // v3.3.4 (I1): posle roka obrade maila nema novih poziva API-ja (keš se i dalje čita)
            var rokIstekao = PdfStrane.RokIstekao;
            var hes = Prilozi.Prilog.Sha256(png) + "_" + Prilozi.Prilog.Sha256(Encoding.UTF8.GetBytes((sistem ?? Sistem) + "|" + (string.IsNullOrWhiteSpace(model) ? cfg.ApiModel : model))).Substring(0, 8);
            var kes = Path.Combine(KesFolder, hes + ".json");
            using (var m = new System.Threading.Mutex(false, "Local\\CimProveraApi_" + hes.Substring(0, 24)))
            {
                try { m.WaitOne(TimeSpan.FromMinutes(5)); } catch (System.Threading.AbandonedMutexException) { }
                try
                {
                    // v3.2.1 (tačka 7, odluka 24.11.): u kešu je samo odgovor ispravnog oblika; neispravan zapis iz ranijeg rada se briše
                    if (File.Exists(kes))
                    {
                        var tekst0 = File.ReadAllText(kes, Encoding.UTF8);
                        if (IspravanOdgovor(tekst0, sistem)) { PoslednjiOdgovor = tekst0; var s0 = Parsiraj(tekst0); s0.IzKesa = true; return s0; }
                        try { File.Delete(kes); } catch { }
                        Interno.Add("API: neispravan zapis u kešu za " + opis + " je obrisan.");
                    }
                    // v3.3.4: samo keš (automatski testovi) – promašaj keša se ne šalje i ne beleži kao neuspeh
                    if (cfg.ApiSamoKes) { PoslednjaGreska = "API samo iz keša – nema zapisa za ovu stranu"; return null; }
                    // neuspesi se pamte posebno, po hešu strane – najviše 2 pokušaja ukupno (i kroz više pokretanja); posle toga lokalni OCR, bez slanja
                    if (rokIstekao)
                    {
                        PoslednjaGreska = "obrada maila je prekoračila " + PdfStrane.RokMinuta.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " min – API nije pozvan";
                        Interno.Add("API: " + opis + " – " + PoslednjaGreska + "; ručna provera.");
                        return null;
                    }
                    var neuspehFajl = Path.Combine(KesFolder, hes + ".neuspeh.json");
                    var pokusaja = BrojPokusaja(neuspehFajl);
                    if (pokusaja >= MaxPokusaja)
                    {
                        PoslednjaGreska = "strana nije pročitana ni posle " + pokusaja + " pokušaja – ne šalje se ponovo";
                        Interno.Add("API: " + opis + " – " + PoslednjaGreska + "; korišćen lokalni OCR.");
                        return null;
                    }
                    var uputstvo = "Strana: " + opis + ". Pročitaj rubrike i vrati samo JSON.";
                    string razlog = null;
                    try
                    {
                        if (!Rezervisi(opis)) return null;
                        pokusaja++;
                        var o = Posalji(png, sistem ?? Sistem, uputstvo, cfg.ApiMaxTokena, model);
                        // odsečen odgovor (max_tokens) – odmah još jednom sa granicom 8 192 (ako ima pokušaja)
                        if (o.StopReason == "max_tokens" && pokusaja < MaxPokusaja && Rezervisi(opis))
                        {
                            Interno.Add("API: odgovor za " + opis + " je odsečen (max_tokens " + cfg.ApiMaxTokena + ") – ponovljeno sa " + MaxTokenaPonovo + ".");
                            pokusaja++;
                            o = Posalji(png, sistem ?? Sistem, uputstvo, MaxTokenaPonovo, model);
                        }
                        PoslednjiOdgovor = o.Tekst ?? "";
                        if (o.StopReason != "max_tokens" && IspravanOdgovor(o.Tekst, sistem))
                        {
                            Directory.CreateDirectory(KesFolder);
                            File.WriteAllText(kes, o.Tekst ?? "", new UTF8Encoding(false));
                            try { if (File.Exists(neuspehFajl)) File.Delete(neuspehFajl); } catch { }
                            var s = Parsiraj(o.Tekst);
                            s.Ulaz = o.Ulaz; s.Izlaz = o.Izlaz; s.KesUpis = o.KesUpis; s.KesCitanje = o.KesCitanje;
                            log?.Info("  API čitanje: 1 strana poslata (ukupno danas " + Brojac(ApiFolder, DateTime.Today).strana + ").");
                            return s;
                        }
                        razlog = o.StopReason == "max_tokens" ? "odgovor odsečen (max_tokens)" : "odgovor nije ispravan JSON sa očekivanim poljima";
                    }
                    catch (Exception ex)
                    {
                        // ApiGreska nosi samo HTTP kod i poruku bez ključa; za ostale izuzetke samo tip
                        razlog = ex is ApiGreska g ? g.Message : ex is FormatException || ex is Newtonsoft.Json.JsonException ? "odgovor nije ispravan JSON" : ex.GetType().Name;
                    }
                    ZapisiNeuspeh(neuspehFajl, pokusaja, razlog);
                    PoslednjaGreska = razlog;
                    log?.Upozorenje("  API čitanje nije uspelo (" + razlog + ", pokušaj " + pokusaja + " od " + MaxPokusaja + ") – nastavlja se sa lokalnim OCR-om.");
                    Interno.Add("API čitanje nije uspelo za " + opis + " (" + razlog + ", pokušaj " + pokusaja + " od " + MaxPokusaja + ") – korišćen lokalni OCR"
                                + (pokusaja >= MaxPokusaja ? "; strana se više ne šalje." : "."));
                    return null;
                }
                finally { m.ReleaseMutex(); }
            }
        }

        private readonly object zakljucajInterno = new object();
        private void DodajInterno(string t) { lock (zakljucajInterno) Interno.Add(t); }

        /// <summary>
        /// v3.8.0 (B4, M10 ≤ 10 min – UID 4466: 16 listova istog voza na skenu, 18 poziva API-ja redom = 5,3 min): strane listova iz skena se šalju na API
        /// najviše <paramref name="paralelno"/> istovremeno, pre redovnog čitanja; odgovor ide samo u keš (isti ključ kao <see cref="Procitaj"/>), pa redovno
        /// čitanje strane posle toga ne čeka API. Slika se pravi na pozivajućoj niti (<paramref name="slike"/>), slanje u pozadini. Strana koja je već u kešu,
        /// koju drugi proces upravo šalje ili koja je dva puta pala se preskače; neuspeh se ne beleži (redovno čitanje pokušava kao i ranije). Vraća broj poslatih.
        /// </summary>
        public int Predcitaj(IList<(Func<byte[]> slika, string opis)> slike, int paralelno = 3)
        {
            if (!Spreman || cfg.ApiSamoKes || slike == null || slike.Count == 0) return 0;
            var poslato = 0;
            var zadaci = new List<System.Threading.Tasks.Task>();
            using (var sem = new System.Threading.SemaphoreSlim(Math.Max(1, paralelno)))
            {
                foreach (var (slika, opis) in slike)
                {
                    if (PdfStrane.RokIstekao || PdfStrane.MemorijaPrekinuta) break;
                    sem.Wait();
                    byte[] png = null;
                    try { png = slika(); } catch (Exception ex) { PdfStrane.Oom(ex); }
                    if (png == null || png.Length == 0) { sem.Release(); continue; }
                    zadaci.Add(System.Threading.Tasks.Task.Run(() =>
                    {
                        try { if (PredcitajJednu(png, opis)) System.Threading.Interlocked.Increment(ref poslato); }
                        catch { }
                        finally { sem.Release(); }
                    }));
                }
                try { System.Threading.Tasks.Task.WaitAll(zadaci.ToArray()); } catch { }
            }
            return poslato;
        }

        private bool PredcitajJednu(byte[] png, string opis)
        {
            var hes = Prilozi.Prilog.Sha256(png) + "_" + Prilozi.Prilog.Sha256(Encoding.UTF8.GetBytes(Sistem + "|" + cfg.ApiModel)).Substring(0, 8);
            var kes = Path.Combine(KesFolder, hes + ".json");
            if (File.Exists(kes)) return false;
            using (var m = new System.Threading.Mutex(false, "Local\\CimProveraApi_" + hes.Substring(0, 24)))
            {
                bool imam;
                try { imam = m.WaitOne(0); } catch (System.Threading.AbandonedMutexException) { imam = true; }
                if (!imam) return false;
                try
                {
                    if (File.Exists(kes) || PdfStrane.RokIstekao) return false;
                    if (BrojPokusaja(Path.Combine(KesFolder, hes + ".neuspeh.json")) >= MaxPokusaja) return false;
                    if (!Rezervisi(opis)) return false;
                    var o = Posalji(png, Sistem, "Strana: " + opis + ". Pročitaj rubrike i vrati samo JSON.", cfg.ApiMaxTokena);
                    if (o.StopReason == "max_tokens" || !IspravanOdgovor(o.Tekst, null)) return false;
                    Directory.CreateDirectory(KesFolder);
                    File.WriteAllText(kes, o.Tekst ?? "", new UTF8Encoding(false));
                    return true;
                }
                finally { m.ReleaseMutex(); }
            }
        }

        /// <summary>v3.7.0 (A2): najveća strana slike koja se šalje API-ju (granica API-ja je 8000 px).</summary>
        internal const int MaxStranaPx = 7800;

        /// <summary>
        /// v3.7.0 (A2, R-L619, N55 4294): slika čija je duža strana > MaxStranaPx se srazmerno smanjuje (isti format: JPEG ostaje JPEG, inače PNG).
        /// Vraća isti niz kada smanjenje nije potrebno ili slika nije čitljiva.
        /// </summary>
        internal static byte[] SmanjiZaApi(byte[] slika) => SmanjiZaApi(slika, MaxStranaPx);

        internal static byte[] SmanjiZaApi(byte[] slika, int najvecaStrana)
        {
            if (slika == null || slika.Length == 0) return slika;
            try
            {
                using (var ms = new MemoryStream(slika))
                using (var izvor = System.Drawing.Image.FromStream(ms, false, false))
                {
                    var duza = Math.Max(izvor.Width, izvor.Height);
                    if (duza <= najvecaStrana) return slika;
                    var k = (double)najvecaStrana / duza;
                    var w = Math.Max(1, (int)Math.Floor(izvor.Width * k));
                    var h = Math.Max(1, (int)Math.Floor(izvor.Height * k));
                    using (var bmp = new System.Drawing.Bitmap(w, h))
                    {
                        bmp.SetResolution(izvor.HorizontalResolution > 0 ? izvor.HorizontalResolution : 96, izvor.VerticalResolution > 0 ? izvor.VerticalResolution : 96);
                        using (var g = System.Drawing.Graphics.FromImage(bmp))
                        {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.Clear(System.Drawing.Color.White);
                            g.DrawImage(izvor, 0, 0, w, h);
                        }
                        using (var izl = new MemoryStream())
                        {
                            var jpeg = slika.Length > 3 && slika[0] == 0xFF && slika[1] == 0xD8;
                            bmp.Save(izl, jpeg ? System.Drawing.Imaging.ImageFormat.Jpeg : System.Drawing.Imaging.ImageFormat.Png);
                            return izl.ToArray();
                        }
                    }
                }
            }
            catch { return slika; }
        }

        /// <summary>v3.2.1 (tačka 7): najviše pokušaja slanja iste strane (ukupno, kroz sva pokretanja).</summary>
        internal const int MaxPokusaja = 2;
        /// <summary>v3.2.1 (tačka 7): granica izlaza za ponovni pokušaj odsečenog odgovora.</summary>
        internal const int MaxTokenaPonovo = 8192;

        /// <summary>Rezervacija jedne strane u dnevnom limitu (pre slanja); false = limit dostignut (INTERNO).</summary>
        private bool Rezervisi(string opis)
        {
            using (var mb = new System.Threading.Mutex(false, "Local\\CimProveraApiBrojac"))
            {
                try { mb.WaitOne(TimeSpan.FromMinutes(1)); } catch (System.Threading.AbandonedMutexException) { }
                try
                {
                    if (Brojac(ApiFolder, DateTime.Today).strana >= cfg.ApiDnevniLimitStrana)
                    {
                        PoslednjaGreska = "limit strana (" + cfg.ApiDnevniLimitStrana + ") je dostignut";
                        DodajInterno("API: limit strana (" + cfg.ApiDnevniLimitStrana + ") je dostignut – " + opis + " je pročitana lokalnim OCR-om.");
                        return false;
                    }
                    // v3.3.4 (E5): upozorenje na 80 % dnevnog limita (jednom – kada brojač pređe prag)
                    var pre80 = Brojac(ApiFolder, DateTime.Today).strana;
                    var prag80 = (int)Math.Ceiling(cfg.ApiDnevniLimitStrana * 0.8);
                    if (cfg.ApiDnevniLimitStrana > 0 && pre80 + 1 == prag80)
                        DodajInterno("API: potrošeno 80 % dnevnog limita (" + prag80 + " od " + cfg.ApiDnevniLimitStrana + " strana) – posle limita strane se čitaju lokalnim OCR-om.");
                    Zapisi(ApiFolder, DateTime.Today, 1, 0, 0);   // strana se računa pre slanja – drugi proces ne može da pređe limit
                    return true;
                }
                finally { mb.ReleaseMutex(); }
            }
        }

        /// <summary>Jedno slanje sa zadatom granicom izlaza (HTTP klijent); tokeni u dnevnik troška.</summary>
        private ApiOdgovor Posalji(byte[] png, string sistem, string uputstvo, int maxTokena, string model = null)
        {
            ApiOdgovor o;
            // v3.7.0 (A2, R-L619): API odbija sliku sa stranom > 8000 px – smanjiti pre slanja (keš ostaje po originalnoj slici)
            var mala = SmanjiZaApi(png);
            if (!ReferenceEquals(mala, png)) DodajInterno("API: strana veća od " + MaxStranaPx + " px smanjena pre slanja (A2).");
            png = mala;
            if (Klijent is ApiKlijentHttp h)
            {
                var staro = h.MaxTokena; h.MaxTokena = maxTokena;
                // v3.8.0 (A8): model po pozivu (ApiModelIsecak) – prazno = ApiModel
                try { o = h.Procitaj(png, sistem, uputstvo, string.IsNullOrWhiteSpace(model) ? cfg.ApiModel : model); } finally { h.MaxTokena = staro; }
            }
            else o = Klijent.Procitaj(png, sistem, uputstvo, string.IsNullOrWhiteSpace(model) ? cfg.ApiModel : model);
            ZapisiTokene(o);
            return o;
        }

        /// <summary>
        /// v3.2.1 (tačka 7): provera oblika odgovora – ispravan JSON sa očekivanim poljima: tovarni list „rubrike“ (objekat) ili „vrsta“; spisak kola „kola“ (niz).
        /// </summary>
        internal static bool IspravanOdgovor(string tekst, string sistem)
        {
            try
            {
                var t = (tekst ?? "").Trim();
                var i = t.IndexOf('{'); var j = t.LastIndexOf('}');
                if (i < 0 || j <= i) return false;
                var o = JObject.Parse(t.Substring(i, j - i + 1));
                if (sistem != null && sistem == SistemSpisak) return o["kola"] is JArray;
                return o["rubrike"] is JObject || (o["vrsta"] != null && o["vrsta"].Type == JTokenType.String);
            }
            catch { return false; }
        }

        private static int BrojPokusaja(string fajl)
        {
            try { return File.Exists(fajl) ? (int?)JObject.Parse(File.ReadAllText(fajl, Encoding.UTF8))["pokusaja"] ?? 0 : 0; } catch { return 0; }
        }

        private void ZapisiNeuspeh(string fajl, int pokusaja, string razlog)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(fajl));
                File.WriteAllText(fajl, new JObject { ["pokusaja"] = pokusaja, ["razlog"] = razlog ?? "", ["vreme"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), ["model"] = cfg.ApiModel }.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        /// <summary>
        /// v3.2.1 (tačka 7): briše iz keša odgovore koji nisu ispravnog oblika (zapisani pre provere oblika). Vraća broj obrisanih.
        /// Uputstvo zapisa se ne zna iz imena – zapis je ispravan ako prolazi proveru za tovarni list ili za spisak kola.
        /// </summary>
        public static int OcistiKes(string kesFolder)
        {
            if (string.IsNullOrEmpty(kesFolder) || !Directory.Exists(kesFolder)) return 0;
            int n = 0;
            foreach (var f in Directory.GetFiles(kesFolder, "*.json").Where(x => !x.EndsWith(".neuspeh.json", StringComparison.OrdinalIgnoreCase)))
            {
                string t; try { t = File.ReadAllText(f, Encoding.UTF8); } catch { continue; }
                if (IspravanOdgovor(t, null) || IspravanOdgovor(t, SistemSpisak)) continue;
                try { File.Delete(f); n++; } catch { }
            }
            return n;
        }

        private void ZapisiTokene(ApiOdgovor o)
        {
            using (var mb = new System.Threading.Mutex(false, "Local\\CimProveraApiBrojac"))
            {
                try { mb.WaitOne(TimeSpan.FromMinutes(1)); } catch (System.Threading.AbandonedMutexException) { }
                try { Zapisi(ApiFolder, DateTime.Today, 0, o.Ulaz, o.Izlaz, o.KesUpis, o.KesCitanje); }
                finally { mb.ReleaseMutex(); }
            }
        }

        /// <summary>
        /// v3.2 (0a): dnevnik strana – za svaku stranu tovarnog lista: OCR pouzdanost, da li je poslata i zašto, šta je API pročitao i šta je
        /// provera prihvatila ili odbila. JSON red po strani u &lt;ApiFolder&gt;\api\dnevnik.jsonl (citati iz dokumenta, nikad ključ).
        /// </summary>
        public void Zabelezi(JObject zapis)
        {
            if (zapis == null) return;
            try
            {
                zapis["vreme"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                zapis["model"] = cfg.ApiModel;
                var f = Path.Combine(ApiFolder, "api", "dnevnik.jsonl");
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                using (var mb = new System.Threading.Mutex(false, "Local\\CimProveraApiDnevnik"))
                {
                    try { mb.WaitOne(TimeSpan.FromMinutes(1)); } catch (System.Threading.AbandonedMutexException) { }
                    try { File.AppendAllText(f, zapis.ToString(Newtonsoft.Json.Formatting.None) + "\n", new UTF8Encoding(false)); }
                    finally { mb.ReleaseMutex(); }
                }
            }
            catch (Exception ex) { log?.Upozorenje("  API dnevnik nije upisan: " + ex.GetType().Name); }
        }

        /// <summary>
        /// v3.2: provera jedne rubrike koju je pročitao API pre nego što zameni OCR: kontrolna cifra stanice (r62), kontrolne cifre brojeva kola
        /// (r18, r21), bruto = neto + tara (r25). null = u redu, inače razlog odbijanja.
        /// </summary>
        internal static string ProveraRubrike(string id, ApiRubrika r) => Proveri(id, r, null, new[] { "72" }, null).greska;

        /// <summary>v3.2 (odluka 24.11., tačka 3): ispod ove pouzdanosti API se nikad ne koristi; 0,50–0,80 samo uz nezavisnu potvrdu.</summary>
        public const double PragApiNajmanje = 0.50;
        public const string PotvrdaOcr = "iste cifre u OCR-u";
        public const string PotvrdaStanica = "stanica postoji u OP_Stanice";
        public const string PotvrdaZbir = "bruto = neto + tara";

        /// <summary>
        /// v3.2 (odluka 24.11., tačke 3 i 5): provera rubrike iz API-ja i nezavisne potvrde.
        /// - r62: kontrolna cifra stanice (Luhn na 5 cifara) samo za zemlje iz <paramref name="luhnZemlje"/>; iste cifre u OCR-u (svi delovi OCR r62
        ///   sadržani u ciframa API-ja, bar dva dela); stanica postoji u OP_Stanice;
        /// - r25: bruto = neto + tara (greška kad se ne slaže); iste mase u OCR-u (bar dve od tri);
        /// - r18 / r21: kontrolne cifre brojeva kola.
        /// Vraća razlog odbijanja (null = u redu) i spisak potvrda.
        /// </summary>
        /// <summary>
        /// v3.3.4: tekst je samo spisak priloženih dokumenata (faktura, packing list, spisak kola/CIT 23, sertifikat, EUR.1, deklaracija…) – bar tri naziva
        /// dokumenta, bez platioca/prevozioca, šifre rubrike 7 („7.16“, „16.“) i UIC šifre prevozioca.
        /// </summary>
        internal static bool LiciNaPriloge(string tekst)
        {
            var t = (tekst ?? "").ToLowerInvariant();
            var dok = Regex.Matches(t, @"rechnung|invoice|faktur|packliste|packing|wagen ?liste|wagon ?list|spisak kola|cit ?23|certifi|zertifi|sertifik|eur\.? ?1|deklarac|declaration|lieferschein|dobavnic").Count;
            if (dok < 3) return false;
            return !Regex.IsMatch(t, @"platilac|pla[cč]nik|frachtzahler|zahler|payer|pagatore|payeur|platn|prevoznik|carrier|befoerder|beförder|\b(?:7\.)?1[0-9]\.|\b3212\b|\bkp\b");
        }

        internal static (string greska, List<string> potvrde) Proveri(string id, ApiRubrika r, Rubrika lok, ICollection<string> luhnZemlje, Func<string, bool> stanicaPostoji)
        {
            var potvrde = new List<string>();
            if (r == null || !r.ImaDokaz) return ("bez citata – nije dokaz", potvrde);
            string Cif(string x) => Regex.Replace(x ?? "", @"\D", "");
            // v3.3.4 (arhiva UID 94/211 Lukavac: API r7 „RECHNUNG / PACKLISTE / WAGEN LISTE-CIT 23 / CERTIFIKAT“ = sadržaj r9, OCR r7 sa platiocem 0,91 → lažna
            // GREŠKA KP7-PLATILAC): r7 koja je samo spisak priloženih dokumenata (bez platioca, prevozioca, šifre 7.x) nije r7
            if (id == "7" && LiciNaPriloge(r.Vrednost) && !LiciNaPriloge(lok?.Tekst ?? "") && Regex.IsMatch(lok?.Tekst ?? "", @"\p{L}{3}"))
                return ("API r7 je spisak priloga (sadržaj r9), a OCR r7 nije", potvrde);
            // v3.3.4 (arhiva UID 2/657 „EMU train 03“: API r8 = adresa ministarstva iz r4 „… Ad: 22-26 Nemanjina Str., 11000 Belgrade“): referenca je kratka oznaka –
            // dugačak tekst ili adresa iz API-ja ne zamenjuje kratku OCR oznaku sa cifrom
            if (id == "8")
            {
                var av = Regex.Replace(r.Vrednost ?? "", @"\s+", " ").Trim(); var ov = Regex.Replace(lok?.Tekst ?? "", @"\s+", " ").Trim();
                var adresa = Regex.IsMatch(av, @"(?i)\b(?:str\.|street|ulica|strasse|straße|via |rue |\d{5} \p{L}|republic|ministry|ministarstvo)");
                if ((adresa || av.Length > 40) && ov.Length > 0 && ov.Length <= 30 && Regex.IsMatch(ov, @"\d"))
                    return ("API r8 je dugačak tekst ili adresa („" + (av.Length > 60 ? av.Substring(0, 60) + "…" : av) + "“), a OCR r8 je kratka oznaka", potvrde);
            }
            if (id == "62")
            {
                var a = R62IzTeksta(r.Vrednost);
                var z = Cif(a.Zemlja); var st = Cif(a.Stanica);
                if (z.Length == 2 && st.Length == 6 && (luhnZemlje?.Contains(z) ?? false))
                {
                    if (!Baza.PosaoIzDokumenata.KontrolnaStanice(st.Substring(0, 5), st[5]))
                        return ("kontrolna cifra stanice u r62 nije ispravna („" + z + " " + st.Substring(0, 5) + "-" + st[5] + "“, Luhn važi za zemlju " + z + ")", potvrde);
                    potvrde.Add("kontrolna cifra stanice (Luhn, zemlja " + z + ")");
                }
                if (lok is Identifikacija o)
                {
                    var api = Cif(r.Vrednost);
                    var delovi = new[] { o.Zemlja, o.Stanica, o.Preduzece, o.Broj }.Select(Cif).Where(x => x.Length >= 2).ToList();
                    if (delovi.Count >= 2 && delovi.All(d => api.Contains(d))) potvrde.Add(PotvrdaOcr);
                }
                if (z.Length == 2 && st.Length >= 5 && stanicaPostoji != null && stanicaPostoji(z + st)) potvrde.Add(PotvrdaStanica);
            }
            if (id == "18" || id == "21")
                foreach (Match k in Regex.Matches(r.Vrednost, @"(?<!\d)\d{2}\s?\d{2}\s?\d{4}\s?\d{3}\s?-?\s?\d(?!\d)"))
                    if (!Baza.BrojKolaUic.KontrolnaIspravna(k.Value)) return ("broj kola „" + k.Value + "“ ima neispravnu kontrolnu cifru", potvrde);
            if (id == "25")
            {
                var (t, n, b, _) = MaseApi(r.Vrednost);
                if (t > 0 && n > 0 && b > 0)
                {
                    if (Math.Abs(b.Value - (t.Value + n.Value)) > 0.005 * b.Value) return ("bruto ≠ neto + tara", potvrde);
                    potvrde.Add(PotvrdaZbir);
                }
                // iste mase u OCR-u: bar dve od tri (cifre bez separatora, npr. „564215“ u „Tara 564.215“)
                var ocr = Cif(lok?.Tekst);
                var mase = new[] { t, n, b }.Where(x => x > 0).Select(x => ((long)Math.Round(x.Value)).ToString(CultureInfo.InvariantCulture)).ToList();
                if (ocr.Length > 0 && mase.Count(m => m.Length >= 4 && ocr.Contains(m)) >= 2) potvrde.Add(PotvrdaOcr);
            }
            return (null, potvrde);
        }

        /// <summary>
        /// v3.5.0 (D3.4): invarijanta vrednosti rubrike po tipu – ista provera za vrednost OCR-a i vrednost API-ja. primenjiva = rubrika ima proveru
        /// (r62: oblik, kontrolna cifra stanice i stanica u šifarniku; r18/r21: kontrolna cifra UIC svih brojeva kola; r25: bruto = neto + tara).
        /// Rubrike bez provere (nazivi, adrese) su „prolazi“ – o njima odlučuje pravilo izbora (API ima prednost na skenu, #107).
        /// </summary>
        internal static (bool primenjiva, bool prolazi, string razlog) Invarijanta(string id, string vrednost, ICollection<string> luhnZemlje, Func<string, bool> stanicaPostoji)
        {
            string Cif(string x) => Regex.Replace(x ?? "", @"\D", "");
            var v = vrednost ?? "";
            if (string.IsNullOrWhiteSpace(v)) return (true, false, "prazno");
            switch (id)
            {
                case "62":
                    {
                        var a = R62IzTeksta(v);
                        var z = Cif(a.Zemlja); var st = Cif(a.Stanica); var pr = Cif(a.Preduzece); var br = Cif(a.Broj);
                        if (z.Length != 2 || st.Length < 5 || pr.Length != 4 || br.Length < 4) return (true, false, "r62 nije potpuna (zemlja, stanica, preduzeće, broj)");
                        if (st.Length == 6 && (luhnZemlje?.Contains(z) ?? false) && !Baza.PosaoIzDokumenata.KontrolnaStanice(st.Substring(0, 5), st[5]))
                            return (true, false, "kontrolna cifra stanice " + z + " " + st.Substring(0, 5) + "-" + st[5] + " nije ispravna");
                        if (stanicaPostoji != null && !stanicaPostoji(z + st)) return (true, false, "stanica " + z + " " + st + " nije u šifarniku");
                        return (true, true, "r62 " + z + " " + st + " " + pr + " " + br);
                    }
                case "18": case "21":
                    {
                        // 12 cifara u bilo kom rasporedu razmaka i crtica („33 87 3938 011-5“, „33 87 393 8011 5“); opseg plombi „162783-162785“ nije broj kola
                        var kola = Regex.Matches(v, @"(?<![\d\-])(?:\d[ \-]?){11}\d(?![\d\-])").Cast<Match>().Select(m => m.Value.Trim())
                            .Where(m => !Regex.IsMatch(m, @"^\d{6}-\d{6}$")).ToList();
                        if (kola.Count == 0) return (false, true, "");
                        var los = kola.FirstOrDefault(k => !Baza.BrojKolaUic.KontrolnaIspravna(k));
                        return los != null ? (true, false, "broj kola „" + los + "“ ima neispravnu kontrolnu cifru") : (true, true, kola.Count + " kola sa ispravnom kontrolnom cifrom");
                    }
                case "25":
                    {
                        var (t, n, b, _) = MaseApi(v);
                        if (!(t > 0 && n >= 0 && b > 0) || n == null) return (false, true, "");
                        return Math.Abs(b.Value - (t.Value + n.Value)) > 0.005 * b.Value ? (true, false, "bruto ≠ neto + tara") : (true, true, "bruto = neto + tara");
                    }
                default: return (false, true, "");
            }
        }

        /// <summary>Mase (kg) iz teksta r25 koji je vratio API – isto pravilo kao za OCR (oznake Netto/Tara/Brutto, N:/T:/B:).</summary>
        internal static (double? t, double? n, double? b, string opis) MaseApi(string tekst) =>
            Baza.PosaoIzDokumenata.Mase(new CimList { R25 = new Masa { Tekst = tekst, Status = StatusRubrike.Popunjeno } });

        /// <summary>r62 iz teksta API-ja: delovi po obliku (zemlja, stanica, preduzeće, broj) – isto pravilo kao za OCR.</summary>
        internal static Identifikacija R62IzTeksta(string tekst)
        {
            var r = new Identifikacija();
            var linije = new List<Linija>();
            foreach (var red in (tekst ?? "").Replace("\r", "").Split('\n').Where(x => x.Trim().Length > 0))
            {
                var l = new Linija();
                foreach (var w in Regex.Split(red.Trim(), @"\s+")) l.Reci.Add(new Rec { T = w });
                linije.Add(l);
            }
            CimParser.PopuniR62(r, linije);
            return r;
        }

        /// <summary>
        /// v3.2 (17.0c/3): sličnost dva teksta 0–1 = 1 − edit-rastojanje / duža dužina, posle normalizacije (bez razmaka, interpunkcije i
        /// dijakritika, mala slova). Prazan tekst sa obe strane = 1.
        /// </summary>
        internal static double SlicnostTeksta(string a, string b)
        {
            string N(string x) => Regex.Replace(Saobracaj.Common.Text.TekstUtil.Kljuc(x ?? ""), @"[^\p{L}\d]", "");
            var x1 = N(a); var x2 = N(b);
            var max = Math.Max(x1.Length, x2.Length);
            return max == 0 ? 1 : 1 - Saobracaj.Common.Text.TekstUtil.Rastojanje(x1, x2) / (double)max;
        }

        /// <summary>
        /// v3.2 (odluka 24.11., tačka 4): poređenje OCR teksta sa citatom API-ja (reči od 3+ znaka, bez dijakritika i interpunkcije):
        /// sadrži = bar 80 % reči OCR-a je u citatu; pokrivenost = dužina OCR teksta / dužina citata; sličnost = udeo zajedničkih reči OCR-a.
        /// </summary>
        internal static (bool sadrzi, double pokrivenost, double slicnost) PoredjenjeTeksta(string ocr, string citat)
        {
            List<string> Reci(string x) => Regex.Split(Saobracaj.Common.Text.TekstUtil.Kljuc(CimParser.SpojiKucice(x ?? "")), @"[^\p{L}\d]+").Where(w => w.Length >= 3).ToList();
            var o = Reci(ocr); var c = new HashSet<string>(Reci(citat));
            // bez reči za poređenje (samo kratke reči / pojedinačne cifre) – nema osnova za neslaganje
            if (o.Count == 0 || c.Count == 0) return (false, 1, 1);
            var udeo = o.Count(c.Contains) / (double)o.Count;
            int Duz(string x) => Regex.Replace(Saobracaj.Common.Text.TekstUtil.Kljuc(x ?? ""), @"[^\p{L}\d]", "").Length;
            var pok = Duz(citat) == 0 ? 1 : Duz(ocr) / (double)Duz(citat);
            return (udeo >= 0.8, pok, udeo);
        }

        internal static ApiStrana Parsiraj(string json)
        {
            var t = (json ?? "").Trim();
            var i = t.IndexOf('{'); var j = t.LastIndexOf('}');
            if (i < 0 || j <= i) throw new FormatException("API odgovor nije JSON");
            var o = JObject.Parse(t.Substring(i, j - i + 1));
            var s = new ApiStrana { Vrsta = (string)o["vrsta"] ?? "", PouzdanostVrste = (double?)o["pouzdanost_vrste"] ?? 0,
                                    OpisVrste = ((string)o["opis_vrste"] ?? "").Trim(), CitatVrste = ((string)o["citat_vrste"] ?? "").Trim() };
            foreach (var p in (o["rubrike"] as JObject)?.Properties() ?? Enumerable.Empty<JProperty>())
                if (p.Value is JObject r)
                    s.Rubrike[p.Name.TrimStart('r', 'R')] = new ApiRubrika { Vrednost = (string)r["vrednost"] ?? "", Citat = (string)r["citat"] == "=" ? (string)r["vrednost"] ?? "" : (string)r["citat"] ?? "", Pouzdanost = (double?)r["pouzdanost"] ?? 0 };
            return s;
        }

        /// <summary>
        /// Provera rezultata API-ja: kontrolna cifra stanice u r62 i brojeva kola u r18/r21, mase (bruto = neto + tara), poređenje sa lokalnim OCR-om.
        /// Vraća neslaganja (INTERNO). Rubrika bez citata se ne koristi kao dokaz.
        /// </summary>
        public static List<string> Proveri(ApiStrana a, CimList lokalno)
        {
            var rez = new List<string>();
            if (a.Rubrike.TryGetValue("62", out var r62) && r62.ImaDokaz)
            {
                var m = Regex.Match(r62.Vrednost, @"(?<z>\d{2})\D*(?<s>\d{5})\D*(?<k>\d)");
                if (m.Success && !Baza.PosaoIzDokumenata.KontrolnaStanice(m.Groups["s"].Value, m.Groups["k"].Value[0]))
                    rez.Add("API r62 „" + r62.Vrednost + "“: kontrolna cifra stanice nije ispravna");
            }
            foreach (var rub in new[] { "18", "21" })
                if (a.Rubrike.TryGetValue(rub, out var rk) && rk.ImaDokaz)
                    foreach (Match k in Regex.Matches(rk.Vrednost, @"(?<!\d)\d{2}\s?\d{2}\s?\d{4}\s?\d{3}\s?-?\s?\d(?!\d)"))
                        if (!Baza.BrojKolaUic.KontrolnaIspravna(k.Value)) rez.Add("API r" + rub + ": broj kola „" + k.Value + "“ ima neispravnu kontrolnu cifru");
            if (a.Rubrike.TryGetValue("25", out var r25) && r25.ImaDokaz)
            {
                var c = new CimList { R25 = new Masa { Tekst = r25.Vrednost, Status = StatusRubrike.Popunjeno } };
                var (t, n, b, _) = Baza.PosaoIzDokumenata.Mase(c);
                if (t > 0 && n > 0 && b > 0 && Math.Abs(b.Value - (t.Value + n.Value)) > 0.005 * b.Value) rez.Add("API r25: bruto ≠ neto + tara");
            }
            if (lokalno != null)
                foreach (var kv in a.Rubrike.Where(x => x.Value.ImaDokaz))
                {
                    var lok = Pravila.Motor.RubrikaLista(lokalno, kv.Key);
                    if (lok == null || lok.Status != StatusRubrike.Popunjeno || (lok.Pouzdanost < 0.85)) continue;
                    string Cif(string x) => Regex.Replace(x ?? "", @"\D", "");
                    var a1 = Cif(kv.Value.Vrednost); var l1 = Cif(lok.Tekst);
                    if (a1.Length >= 4 && l1.Length >= 4 && a1 != l1 && !l1.Contains(a1) && !a1.Contains(l1)) rez.Add("API i lokalni OCR se razlikuju u r" + kv.Key + " („" + kv.Value.Vrednost + "“ / „" + lok.Tekst + "“)");
                }
            return rez;
        }

        // ------------------------------------------------------------------ brojač (dnevni limit i trošak za dnevni sažetak)

        internal static (int strana, long ulaz, long izlaz) Brojac(string stanje, DateTime dan)
        {
            var f = Path.Combine(stanje, "api", dan.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".json");
            if (!File.Exists(f)) return (0, 0, 0);
            try { var o = JObject.Parse(File.ReadAllText(f, Encoding.UTF8)); return ((int?)o["strana"] ?? 0, (long?)o["ulaz"] ?? 0, (long?)o["izlaz"] ?? 0); }
            catch { return (0, 0, 0); }
        }

        internal static void Zapisi(string stanje, DateTime dan, int strana, long ulaz, long izlaz, long kesUpis = 0, long kesCitanje = 0)
        {
            var (s0, u0, i0) = Brojac(stanje, dan);
            var (ku0, kc0) = BrojacKesa(stanje, dan);
            var f = Path.Combine(stanje, "api", dan.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".json");
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            File.WriteAllText(f, new JObject { ["strana"] = s0 + strana, ["ulaz"] = u0 + ulaz, ["izlaz"] = i0 + izlaz, ["kes_upis"] = ku0 + kesUpis, ["kes_citanje"] = kc0 + kesCitanje }.ToString(), new UTF8Encoding(false));
        }

        /// <summary>v3.2: tokeni upisa u keš i čitanja iz keša (prompt caching) za dan – za procenu troška u izveštaju.</summary>
        internal static (long upis, long citanje) BrojacKesa(string stanje, DateTime dan)
        {
            var f = Path.Combine(stanje, "api", dan.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".json");
            if (!File.Exists(f)) return (0, 0);
            try { var o = JObject.Parse(File.ReadAllText(f, Encoding.UTF8)); return ((long?)o["kes_upis"] ?? 0, (long?)o["kes_citanje"] ?? 0); }
            catch { return (0, 0); }
        }

        /// <summary>Red za dnevni sažetak: broj strana poslatih na API i procena troška (cene po milionu tokena iz podešavanja).</summary>
        internal static string RedSazetka(AgentConfig cfg, DateTime dan)
        {
            var (s, u, i) = Brojac(cfg.StanjeFolder, dan);
            var cena = u / 1e6 * cfg.ApiCenaUlaz + i / 1e6 * cfg.ApiCenaIzlaz;
            return "Čitanje preko API-ja (" + (cfg.CitanjeApi ? "uključeno, " + cfg.ApiModel : "isključeno") + "): strana " + s + ", tokena ulaz " + u + " / izlaz " + i
                   + ", procena troška " + cena.ToString("0.00", CultureInfo.InvariantCulture) + " USD.";
        }
    }
}
