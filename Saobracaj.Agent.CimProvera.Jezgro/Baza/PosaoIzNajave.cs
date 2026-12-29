using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.3.9 (A – N1–N6, odluke korisnika 5.12. u 21:14 / 21:19 i Word 8.12.): najava voza otvara posao „iz najave – mail“ (stanje grupe NAJAVLJENO),
    /// izmena najave menja isti posao (istorija „NAJAVA_IZMENA staro → novo“), otkaz → OTKAZANO (posao se ne briše), a prvi tovarni list / spisak istog
    /// voza dopunjuje taj posao („NAJAVA → dokument“). Vrednosti iz najave imaju pouzdanost 50 – dokument ih menja (pravilo kasnijeg dokumenta:
    /// pretpostavljena vrednost ≤ 60), ručno menjana polja ostaju.
    /// </summary>
    internal sealed partial class UpisUBazu
    {
        /// <summary>v3.3.9 (A): posao iz najave uključen (AgentConfig.PosaoIzNajave).</summary>
        public bool PosaoIzNajave { get; set; }
        /// <summary>v3.3.11 (A5/A8): nedeljni plan šatla otvara / menja poslove po vozu (podrazumevano isključeno – AgentConfig.PosaoIzPlana).</summary>
        public bool PosaoIzPlana { get; set; }

        /// <summary>v3.3.11 (A5): broj voza iz Reference posla, a kada ga nema – oznaka šatla („HER-SAD91“ → „HERSAD91“), da se najava / plan istog šatla poredi.</summary>
        internal static bool IstiVoz(string a, string b)
        {
            // v3.8.5 (B5, N153 – 10193 „56579027“ i 10963 „56579 027“): razmaci u oznaci voza se ne računaju
            a = Regex.Replace(a ?? "", @"\s+", "").TrimEnd('E', 'F'); b = Regex.Replace(b ?? "", @"\s+", "").TrimEnd('E', 'F');
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
            // oznaka šatla („HERSAD92“) i broj voza sa lista („92“): isti voz kada se oznaka završava tim brojem
            var sa = Regex.Match(a, @"^[A-Z]{6}(\d{2,3})$"); var sb = Regex.Match(b, @"^[A-Z]{6}(\d{2,3})$");
            if (sa.Success && !sb.Success && Regex.IsMatch(b, @"^\d{2,3}$")) return sa.Groups[1].Value == b;
            if (sb.Success && !sa.Success && Regex.IsMatch(a, @"^\d{2,3}$")) return sb.Groups[1].Value == a;
            return false;
        }

        /// <summary>v3.8.5 (B5): voz do granice – referenca posla od 8 cifara bez razmaka („56579027“) je broj voza samo ako je isti kao u najavi; inače može biti bilo koji broj.</summary>
        internal static bool IstiVozDoGranice(string voz, string vozPosla, string referenca) =>
            IstiVoz(voz, vozPosla) || Regex.IsMatch(referenca ?? "", @"^\s*\d{8}\s*$") && Regex.Replace(voz ?? "", @"\s+", "") == referenca.Trim();

        internal static string VozIzReference(string referenca)
        {
            // v3.8.4 (C2): oznaka DB Cargo Romania „56579 027“
            if (Regex.IsMatch(referenca ?? "", @"^\s*\d{5}\s\d{3}\s*$")) return referenca.Trim();
            var b = Prilozi.ExcelCitac.BrojVozaIzReference(referenca) ?? "";
            return b.Length > 0 ? b : Prilozi.NedeljniPlanCitac.OznakaSatla(referenca);
        }

        /// <summary>
        /// v3.3.11 (A5): stavke najave iz nedeljnog plana. Samo dolazak u Srbiju (do = stanica u Srbiji) i voz koji nije prošao (dan ≥ dan maila − 1) –
        /// odlazak istih kola je grupa 2 posla dolaska (pravilo 1.1.1), pa se iz plana NE otvara poseban posao (samo izmena postojećeg ili INTERNO).
        /// </summary>
        internal static List<(StavkaNajave s, bool samoIzmena, string zasto)> StavkePlana(Prilozi.PlanNedelje plan, string fajl, DateTime primljeno, Func<string, bool> uSrbiji)
        {
            var rez = new List<(StavkaNajave, bool, string)>();
            foreach (var x in plan.Stavke)
            {
                var s = new StavkaNajave { Voz = x.OznakaNorm, Od = x.Od, Do = x.Do, Izvor = System.IO.Path.GetFileName(fajl ?? "") + " (W" + plan.Nedelja + ", " + x.Oznaka + ")", Otkaz = x.Otkazan,
                    Predaja = x.Vreme ?? x.Datum, PredajaBezSata = !x.Vreme.HasValue };
                if (x.Datum < primljeno.Date.AddDays(-1)) { rez.Add((s, true, "voz " + x.Oznaka + " " + x.Datum.ToString("dd.MM.", CultureInfo.InvariantCulture) + " je prošao")); continue; }
                bool dolazak = uSrbiji(x.Do) && !uSrbiji(x.Od);
                rez.Add((s, !dolazak, dolazak ? "" : "odlazak " + x.Oznaka + " " + x.Datum.ToString("dd.MM.", CultureInfo.InvariantCulture) + " – grupa 2 posla dolaska istih kola (1.1.1), iz plana se ne otvara"));
            }
            return rez;
        }

        /// <summary>Tačna napomena posla iz najave (Word 8.12.) – ne meša se sa NajavaID / „Prebaci u najavu“.</summary>
        internal const string NapomenaIzNajave = "iz najave – mail";
        internal const string StanjeNajavljeno = "NAJAVLJENO";
        /// <summary>v3.8.2 (APP1): posao koji čeka dokumentaciju – iz najave ili ručno unet na formi („Novi posao“); isti uslov u svim traženjima.</summary>
        internal static string UslovCekaDokumentaciju(string kolona) => "(" + kolona + " LIKE N'%" + NapomenaIzNajave + "%' OR " + kolona + " LIKE N'" + Saobracaj.Common.TmpJobsNovi.OznakaLike + "')";
        /// <summary>code-review 3.8.2: ručno unet posao koji čeka dokument prepoznaje se i po ključu „rucno:…“ – napomenu korisnik može da promeni. Samo uz stanje NAJAVLJENO.</summary>
        internal const string UslovRucniKljuc = "ISNULL(KljucPosiljke, N'') LIKE N'rucno:%'";
        internal static bool RucniKljuc(object kljuc) => (kljuc as string ?? "").StartsWith("rucno:", StringComparison.Ordinal);
        internal static bool RucnoUnet(string napomena) => (napomena ?? "").Contains(Saobracaj.Common.TmpJobsNovi.Oznaka);
        /// <summary>v3.8.2 (APP1): ručno unet posao bez ETA traži dokument istog voza ±7 dana od unosa (korisnik ga unosi unapred); inače ±3 dana kao najava.</summary>
        internal const int RucniPosaoDana = 7;
        internal const string StanjeOtkazano = "OTKAZANO";
        internal const int PouzdanostNajave = 50;

        /// <summary>Ishod jedne najave (za testove i log).</summary>
        internal sealed class OdlukaNajave
        {
            public int Grupa;            // 1 dolazak / tranzit / domaći, 2 odlazak
            public string Vrsta = "";    // NEPOTPUN, TRANZIT, DOMACI
            public int? Otpravna, Uputna, Stanica1, Stanica2, Stanica3;
            public string Zasto = "";    // prazno = dovoljno podataka
        }

        /// <summary>
        /// N2: smer i stanice iz najave. <paramref name="drzava"/> – država stanice iz šifarnika („SRB“). Otpravna u Srbiji → odlazak (grupa 2, Stanica2 =
        /// otpravna); uputna u Srbiji → dolazak (grupa 1, Stanica2 = uputna); obe u Srbiji → DOMACI; obe van Srbije → TRANZIT (samo uz granicu u Srbiji).
        /// Minimum: stanica ili granica u Srbiji i (datum, broj voza ili broj kola).
        /// </summary>
        internal static OdlukaNajave SmerNajave(StavkaNajave s, int? od, int? doS, int? granica, Func<int, string> drzava)
        {
            var o = new OdlukaNajave { Otpravna = od, Uputna = doS };
            bool Srb(int? id, string drz) => id.HasValue ? drzava(id.Value) == "SRB" : Regex.IsMatch(drz ?? "", @"^\s*(RS|SRB|SRBIJA|SERBIA)\s*$", RegexOptions.IgnoreCase);
            var odSrb = od.HasValue && Srb(od, s.OdDrzava);
            var doSrb = doS.HasValue && Srb(doS, s.DoDrzava);
            // v3.8.4 (C2): voz do granice – otpravna i granica (Stanica1), Stanicu2 i uputnu donosi tovarni list
            if (s.SamoDoGranice && od.HasValue && !odSrb && !doS.HasValue && granica.HasValue) { o.Grupa = 1; o.Vrsta = "NEPOTPUN"; o.Stanica1 = granica; return o; }
            if (odSrb && doSrb) { o.Grupa = 1; o.Vrsta = "DOMACI"; o.Stanica2 = doS; }
            else if (odSrb) { o.Grupa = 2; o.Vrsta = "NEPOTPUN"; o.Stanica2 = od; o.Stanica3 = granica; }
            else if (doSrb) { o.Grupa = 1; o.Vrsta = "NEPOTPUN"; o.Stanica2 = doS; o.Stanica1 = granica; }
            else if (granica.HasValue && od.HasValue && doS.HasValue) { o.Grupa = 1; o.Vrsta = "TRANZIT"; o.Stanica3 = granica; }
            else o.Zasto = "nema stanice ni granice u Srbiji (" + (s.Od.Length > 0 ? s.Od : "?") + " → " + (s.Do.Length > 0 ? s.Do : "?") + ")";
            if (o.Zasto.Length == 0 && !s.Predaja.HasValue && s.Voz.Length == 0 && !s.BrojKola.HasValue)
                o.Zasto = "nema datuma, broja voza ni broja kola";
            return o;
        }

        /// <summary>v3.8.5 (B5): voz najavljen do granice – isti broj u ovom razmaku je isti voz.</summary>
        internal const int DanaIstogVoza = 7;

        /// <summary>Kandidat postojećeg posla za najavu.</summary>
        internal sealed class KandidatNajave
        {
            /// <summary>v3.8.5 (B5): stvarni dolazak voza (događaj DOLAZAK) – najava za kasniji dan istog broja je novi voz.</summary>
            public DateTime? Stigao;
            public int DanaOd = 3;   // v3.8.2 (APP1): ručno unet posao bez ETA – RucniPosaoDana
            public int Id; public bool IzNajave; public bool Prepiska; public bool BezKola; public string Stanje = ""; public string Voz = ""; public string Referenca = ""; public DateTime? Datum;
            public int? Stanica2, Otpravna, Uputna;
        }

        /// <summary>
        /// N3.1 / N4: postojeći posao za najavu – ista Stanica2 i smer, ista druga strana (ili nepoznata), isti broj voza (ako ga oba imaju), datum ±3 dana.
        /// Prednost: ista nit maila, pa posao iz najave, pa posao iz dokumenta. Vraća (id, opis) ili (null, razlog kada je više kandidata).
        /// </summary>
        // v3.3.10 (S3, #149, 4836 CIM 297F radna verzija 11.12. 11:30 / 4931 najava 11.12. 12:56 za predaju 15.12. 08:00): posao iz dokumenta bez kola
        // (radna verzija lista pre polaska) je kandidat i kada je dokument stigao od 3 dana pre maila najave do 3 dana posle predaje (primljeno = vreme maila najave).
        internal static (int? id, string opis, bool izNajave) IzaberiPosaoNajave(OdlukaNajave o, StavkaNajave s, DateTime datum, IEnumerable<KandidatNajave> sviKandidati, Func<int?, int?> cvor, DateTime? primljeno = null)
        {
            var kand = sviKandidati.Where(k =>
            {
                bool relacijaPotvrdjena;   // code-review 3.3.10: posao bez kola (široki prozor) samo kada je i druga strana relacije poznata i ista
                if (o.Vrsta == "TRANZIT") { if (cvor(k.Otpravna) != cvor(o.Otpravna) || cvor(k.Uputna) != cvor(o.Uputna)) return false; relacijaPotvrdjena = k.Otpravna.HasValue && k.Uputna.HasValue; }
                // v3.8.4 (C2): voz do granice (Stanica2 nepoznata) – ista oznaka voza i ista otpravna = isti posao
                else if (s.SamoDoGranice)
                {
                    if (s.Voz.Length == 0 || !IstiVozDoGranice(s.Voz, k.Voz, k.Referenca) || k.Otpravna.HasValue && cvor(k.Otpravna) != cvor(o.Otpravna)) return false;
                    // v3.8.5 (B5, N153): isti broj voza do granice je isti posao 7 dana; nov posao samo ako je prethodni voz već stigao, pa se najavljuje kasniji dan
                    if (k.Stigao.HasValue && datum.Date > k.Stigao.Value.Date.AddDays(1)) return false;
                    if (k.Datum.HasValue && Math.Abs((k.Datum.Value.Date - datum.Date).TotalDays) < DanaIstogVoza) return true;   // isti dan sledeće nedelje je sledeći voz
                    relacijaPotvrdjena = true;
                }
                else
                {
                    if (!o.Stanica2.HasValue || cvor(k.Stanica2) != cvor(o.Stanica2)) return false;
                    var druga = o.Grupa == 2 ? o.Uputna : o.Otpravna; var drugaK = o.Grupa == 2 ? k.Uputna : k.Otpravna;
                    // v3.6.0 (A16 N34, UID 4097: Portogruaro Caorle 1001 / 960 – dupli red šifarnika): druga strana po čvoru (isti naziv i država = isti čvor)
                    if (druga.HasValue && drugaK.HasValue && cvor(druga) != cvor(drugaK)) return false;
                    relacijaPotvrdjena = druga.HasValue && drugaK.HasValue;
                }
                if (s.Voz.Length > 0 && k.Voz.Length > 0 && !IstiVoz(s.Voz, k.Voz)) return false;
                return k.Prepiska || (k.Datum.HasValue && Math.Abs((k.Datum.Value - datum).TotalDays) <= k.DanaOd)
                       || (k.BezKola && relacijaPotvrdjena && !k.IzNajave && k.Datum.HasValue && primljeno.HasValue && k.Datum.Value >= primljeno.Value.AddDays(-3) && k.Datum.Value <= datum.AddDays(3));
            }).ToList();
            if (kand.Count == 0) return (null, "", false);
            // v3.8.5 (B5): dva voza istog broja u susednim nedeljama – najbliži datum; isti razmak ostaje nerešen (INTERNO)
            if (s.SamoDoGranice && kand.Count > 1 && kand.All(k => k.Datum.HasValue))
            {
                double Razmak(KandidatNajave k) => Math.Abs((k.Datum.Value.Date - datum.Date).TotalDays);
                var najblizi = kand.Min(Razmak); kand = kand.Where(k => Razmak(k) == najblizi).ToList();
            }
            // v3.6.0 (A16 N45 – UID 4154 najava exSDEE17 „? → Subotica“ vezana za 5813): najava sa jednim mestom (druga strana nepoznata) se ne vezuje po relaciji –
            // samo ista nit maila ili isti broj voza; inače kandidati u INTERNO
            if (o.Vrsta != "TRANZIT" && !s.SamoDoGranice && !(o.Grupa == 2 ? o.Uputna : o.Otpravna).HasValue)
            {
                var jaki = kand.Where(k => k.Prepiska || (s.Voz.Length > 0 && k.Voz.Length > 0 && IstiVoz(s.Voz, k.Voz))).ToList();
                if (jaki.Count == 0) return (null, "najava ima samo jedno mesto (druga strana nepoznata) – ne vezuje se po relaciji; kandidati: " + string.Join(", ", kand.Select(k => k.Id)) + " (v3.6.0 N45)", false);
                kand = jaki;
            }
            foreach (var grupa in new[] { kand.Where(k => k.Prepiska).ToList(), kand.Where(k => k.IzNajave).ToList(), kand.Where(k => !k.IzNajave).ToList() })
            {
                if (grupa.Count == 1) return (grupa[0].Id, grupa[0].Prepiska ? "ista nit maila" : grupa[0].IzNajave ? "posao iz najave (relacija i datum)" : "posao iz dokumenta (relacija i datum)", grupa[0].IzNajave);
                if (grupa.Count > 1)
                {
                    // isti broj voza presuđuje između više kandidata
                    var vz = s.Voz.Length > 0 ? grupa.Where(k => k.Voz.Length > 0).ToList() : new List<KandidatNajave>();
                    if (vz.Count == 1) return (vz[0].Id, "isti broj voza " + s.Voz, vz[0].IzNajave);
                    return (null, "više poslova odgovara najavi: " + string.Join(", ", grupa.Select(k => k.Id)), false);
                }
            }
            return (null, "", false);
        }

        /// <summary>v3.6.0 (A16 N33): grupa posla iz dokumenta kao kandidat najave po kolima i masi.</summary>
        internal sealed class KandidatGrupe
        {
            public int Id; public int Grupa; public string Vrsta = ""; public int? Otpravna, Uputna, Stanica2; public int? Kola; public decimal? Bruto; public DateTime? Datum;
        }

        /// <summary>
        /// v3.6.0 (A16 N33 – UID 4105 „Najava voza Ortisoara - Busca“ 28 kola 2157 t posle lista: otvoren posao 7386, a to je grupa 2 posla 3697): najava koja stiže
        /// posle lista dopunjuje postojeći posao iste relacije ±7 dana kada se broj kola slaže i bruto ±2 %. Tranzit: grupa 2 spojenog tranzita (C1) ima obrnutu relaciju.
        /// Vraća (id, grupa, opis) ili (null, 0, razlog) kada je više kandidata; (null, 0, "") kada kandidata nema. Čista funkcija.
        /// </summary>
        internal static (int? id, int grupa, string opis) IzaberiPoKolimaIMasi(OdlukaNajave o, StavkaNajave s, DateTime datum, IEnumerable<KandidatGrupe> sve, Func<int?, int?> cvor)
        {
            if (!(s.BrojKola > 0) || !(s.BrutoT > 0)) return (null, 0, "");
            bool Isti(int? a, int? b) => a.HasValue && b.HasValue && cvor(a) == cvor(b);
            var kand = sve.Where(k =>
            {
                if (k.Kola != s.BrojKola || !(k.Bruto > 0) || Math.Abs(k.Bruto.Value - s.BrutoT.Value) > s.BrutoT.Value * 0.02m) return false;
                if (!k.Datum.HasValue || Math.Abs((k.Datum.Value - datum).TotalDays) > 7) return false;
                if (o.Vrsta == "TRANZIT")
                {
                    if (k.Vrsta != "TRANZIT") return false;
                    var (a, b) = k.Grupa == 2 ? (k.Uputna, k.Otpravna) : (k.Otpravna, k.Uputna);
                    return Isti(a, o.Otpravna) && Isti(b, o.Uputna);
                }
                if (k.Grupa != o.Grupa || !Isti(k.Stanica2, o.Stanica2)) return false;
                var druga = o.Grupa == 2 ? o.Uputna : o.Otpravna; var drugaK = o.Grupa == 2 ? k.Uputna : k.Otpravna;
                return !(druga.HasValue && drugaK.HasValue && cvor(druga) != cvor(drugaK));
            }).ToList();
            if (kand.Count == 1) return (kand[0].Id, kand[0].Grupa, "posao iz dokumenta – ista relacija, " + s.BrojKola + " kola, bruto ±2 %, ±7 dana (v3.6.0 N33)");
            if (kand.Count > 1) return (null, 0, "više poslova iz dokumenta odgovara najavi po kolima i masi: " + string.Join(", ", kand.Select(k => k.Id + "/g" + k.Grupa)));
            return (null, 0, "");
        }

        /// <summary>
        /// v3.8.2 (B16): posao iste Stanice2 i grupe, istog broja kola, ±3 dana, čiji (ispravljen) tovarni list nosi drugu stranu relacije najave – i kada je u poslu
        /// ostala stanica prvog lista. Bruto (ako ga najava ima) ±5 % – najava nosi planiranu masu. Tačno jedan kandidat, inače null.
        /// </summary>
        internal static int? IzaberiPoIspravljenomListu(OdlukaNajave o, StavkaNajave s, DateTime datum, IEnumerable<KandidatGrupe> sve, Func<int?, int?> cvor, Func<int, int, List<int?>> krajnjeStanice)
        {
            if (o.Vrsta == "TRANZIT" || !(s.BrojKola > 0) || !o.Stanica2.HasValue) return null;
            var druga = o.Grupa == 2 ? o.Uputna : o.Otpravna;
            if (!druga.HasValue) return null;
            var ids = sve.Where(k => k.Grupa == o.Grupa && k.Kola == s.BrojKola && k.Stanica2.HasValue && cvor(k.Stanica2) == cvor(o.Stanica2)
                                     && k.Datum.HasValue && Math.Abs((k.Datum.Value - datum).TotalDays) <= 3
                                     && !(s.BrutoT > 0 && k.Bruto > 0 && Math.Abs(k.Bruto.Value - s.BrutoT.Value) > s.BrutoT.Value * 0.05m)
                                     && krajnjeStanice(k.Id, k.Grupa).Any(x => x.HasValue && cvor(x) == cvor(druga))).Select(k => k.Id).Distinct().ToList();
            return ids.Count == 1 ? ids[0] : (int?)null;
        }

        /// <summary>Delovi naslova „Najava voza Prigrevica - Revere“, „KP  Prigrevica - Revere  13.00.xlsx“ → („Prigrevica“, „Revere“).</summary>
        internal static (string od, string doS) RelacijaIzNaslova(string naslov)
        {
            var t = Regex.Replace(naslov ?? "", @"\.(xlsx?|xlsb|docx?|pdf)\b", "", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"^\s*((re|aw|fw|fwd|odg|sv|wg)\s*:\s*)+", "", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"(?i)\b(kopija\s+)?(nova\s+)?(najava\s+(voza|vlaka)(\s+za)?|najava|train announcement|announcement|pre ?announcement|aviso|avizo|ka[sš]njenje|otkaz\s+najave|kp)\b", " ");
            t = Regex.Replace(t, @"(?<!\d)\d{1,2}\.\s?\d{1,2}\.\s?\d{4}\.?(?!\d)", " ");
            t = Regex.Replace(t, @"\(.*?\)|\b\d{1,2}[.:]\d{2}\s*h?\b|\bu\s+\d{1,2}[.:]\d{2}\b|\bza\s+\d.*$|;.*$", " ");
            // v3.5.0 (A4.1, UID 3880 „NAJAVA - KP Polesella - Sremska Mitrovica 20.12.2026. 23.00.doc“): datum i vodeća crta (posle „NAJAVA - KP“) nisu deo relacije
            t = Regex.Replace(t, @"^[\s\-–]+|[\s\-–.]+$", "");
            var m = Regex.Match(t, @"^\s*(?<od>[\p{L}][\p{L} .]{1,40}?)\s+[-–]\s+(?<do>[\p{L}][\p{L} .]{1,40}?)\s*(?:[-–].*)?$");
            return m.Success ? (m.Groups["od"].Value.Trim(), m.Groups["do"].Value.Trim()) : ("", "");
        }

        /// <summary>v3.3.9 (A): Excel obrazac najave / izmene / otkaza KP–HŽ po natpisima („PROMJENA PODATAKA“, „otpremni kolodvor / source station“).</summary>
        internal static bool ObrazacNajave(string tekst)
        {
            var t = Saobracaj.Common.Text.TekstUtil.Kljuc(tekst ?? "");
            return Regex.IsMatch(t, @"\b(najava vlaka|najava voza|train announcement|promjena podataka|train data change|otkaz najave|train cancell?ation)\b")
                   && Regex.IsMatch(t, @"\b(otpremni kolodvor|source station|otpravna stanica)\b") && Regex.IsMatch(t, @"\b(uputni kolodvor|destination station|uputna stanica)\b");
        }

        /// <summary>Nedeljni plan sa više vozova (J9) – posao po vozu još nije otvaran (3.3.10).</summary>
        internal static bool NedeljniPlan(string tekst) =>
            Regex.IsMatch(Saobracaj.Common.Text.TekstUtil.Kljuc(tekst ?? ""), @"\bweek\s*\d{1,2}(\s*\d{1,2})?\b|\bnedeljni plan\b|\btjedni plan\b|\bwochenplan\b");

        /// <summary>
        /// N1–N4: najave maila (prilog ili tekst) bez tovarnog lista i spiska – otvara / menja posao iz najave. <paramref name="dokId"/> – ID dokumenta po fajlu.
        /// </summary>
        private void UpisiNajave(MailZaUpis m, List<Dokument> dokumenti, Func<string, int?> dokId, IshodUpisa ishod)
        {
            if (!PosaoIzNajave || pk == null) return;
            var stavke = new List<(StavkaNajave s, string fajl)>();
            var planSamoIzmena = new List<(StavkaNajave s, string fajl, string zasto)>();
            foreach (var d in dokumenti.Where(x => x.Tip == TipDokumenta.Najava))
            {
                var s = !string.IsNullOrEmpty(d.TekstNajave) ? NajavaPosla.IzTeksta(d.TekstNajave, System.IO.Path.GetFileName(d.Fajl ?? "")) : NajavaPosla.IzOpisa(d.Opis, System.IO.Path.GetFileName(d.Fajl ?? ""));
                // v3.5.0 (A4.1, UID 3880): Word/PDF formular „OTPREMNI KOLODVOR   STATION OF DESPATCH   Polesella“ – polja koja opis nema, iz teksta strane (kolone)
                if (string.IsNullOrEmpty(d.TekstNajave) && !string.IsNullOrEmpty(d.TekstStrane))
                    NajavaPosla.Dopuni(s, NajavaPosla.IzTeksta(NajavaPosla.KoloneUTabelu(d.TekstStrane), System.IO.Path.GetFileName(d.Fajl ?? ""), m.Primljeno.Year));
                if (d.Plan != null)
                {
                    if (!PosaoIzPlana) { ishod.Interno.Add("Nedeljni plan „" + System.IO.Path.GetFileName(d.Fajl ?? "") + "“ (" + d.Plan.Opis + ") – poslovi po vozu se iz plana ne otvaraju (prekidač PosaoIzPlana isključen, 3.3.11); proveriti ručno."); continue; }
                    foreach (var (sp, samoIzmena, zasto) in StavkePlana(d.Plan, d.Fajl, m.Primljeno, t => { var id = StanicaNajave(t, ""); return id.HasValue && pk.DrzavaStanice(id.Value) == "SRB"; }))
                    {
                        if (samoIzmena) { planSamoIzmena.Add((sp, d.Fajl, zasto)); continue; }
                        stavke.Add((sp, d.Fajl));
                    }
                    continue;
                }
                if (NedeljniPlan(d.TekstNajave + " " + d.Fajl + " " + m.Naslov)) { ishod.Interno.Add("Nedeljni plan „" + System.IO.Path.GetFileName(d.Fajl ?? "") + "“ – poslovi po vozu se iz plana još ne otvaraju (3.3.10); proveriti ručno."); continue; }
                if (!s.ImaRelaciju) { var (o0, d0) = RelacijaIzNaslova(System.IO.Path.GetFileNameWithoutExtension(d.Fajl ?? "")); if (o0.Length == 0) (o0, d0) = RelacijaIzNaslova(m.Naslov); s.Od = o0; s.Do = d0; }
                // v3.5.0 (A4.1, UID 3880): najava pročitana bez vremena (Word „najava voza …………“) – datum i sat iz imena fajla („… 20.12.2026. 23.00.doc“), slab znak + INTERNO
                if (!s.Predaja.HasValue && System.IO.Path.GetFileNameWithoutExtension(d.Fajl ?? "") is string imeN && Regex.IsMatch(imeN, @"\d{1,2}\.\s?\d{1,2}\.\s?\d{4}"))
                {
                    var sf = NajavaPosla.IzTeksta("ETA: " + imeN, "ime fajla", m.Primljeno.Year);
                    if (sf.Predaja.HasValue)
                    {
                        s.Predaja = sf.Predaja; s.PredajaBezSata = sf.PredajaBezSata;
                        ishod.Interno.Add("Najava „" + System.IO.Path.GetFileName(d.Fajl ?? "") + "“: vreme predaje nije u sadržaju – uzeto iz imena fajla (" + sf.Predaja.Value.ToString("dd.MM.yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture) + "); proveriti (v3.5.0 A4.1).");
                    }
                }
                if (!s.Otkaz && !s.VrstaIzPredmeta && NajavaPosla.JeOtkaz(System.IO.Path.GetFileName(d.Fajl ?? "") + " " + m.Naslov)) s.Otkaz = true;
                SatIzImenaFajla(s, d.Fajl, ishod);
                ProveriGodinuPredaje(s, d.Fajl, m.Primljeno, ishod);
                stavke.Add((s, d.Fajl));
            }
            // v3.3.14 (D4, N7 – UID 3780 Bulmarket: „… 1 част.doc“ pročitan, „… 2 част.doc“ nije – „Complex format is not supported“; tekst maila navodi oba voza):
            // voz iz teksta maila koji nije u pročitanoj najavi, uz nepročitan prilog istog maila, dobija relaciju pročitane najave (R-L477)
            // v3.5.0 (R-L568): broje se samo stavke sa brojem voza – stavka iz imena fajla bez voza („PREDAVIZO BULMARKET → Pov“, A4.1) nije pročitana najava
            var saVozom = stavke.Where(x => x.s.Voz.Length > 0).ToList();
            if (saVozom.Count == 1 && saVozom[0].s.ImaRelaciju)
            {
                // v3.5.0 (R-L568, zlatni 3780): .doc pročitan iz binarnog OLE teksta (D3.2) kao najava bez ijednog voza je isto što i nepročitan prilog
                var procitani = new HashSet<string>(dokumenti.Where(x => !(x.Tip == TipDokumenta.Najava && !saVozom.Any(st => string.Equals(st.fajl, x.Fajl, StringComparison.OrdinalIgnoreCase))))
                                                              .Select(x => System.IO.Path.GetFileName(x.Fajl ?? "")), StringComparer.OrdinalIgnoreCase);
                var neprocitan = m.Prilozi.Select(x => x.ime).FirstOrDefault(x => !procitani.Contains(System.IO.Path.GetFileName(x ?? "")) && Regex.IsMatch(x ?? "", @"(?i)\.(docx?|xlsx?|pdf|odt|rtf)$"));
                if (neprocitan != null)
                    foreach (var (voz, predaja) in VoziIzTekstaMaila(m.Telo, m.Primljeno.Year).Where(v => v.voz != saVozom[0].s.Voz))
                    {
                        var b = saVozom[0].s;
                        var n = new StavkaNajave { Voz = voz, Od = b.Od, OdDrzava = b.OdDrzava, Do = b.Do, DoDrzava = b.DoDrzava, Primalac = b.Primalac, Put = b.Put, Nhm = b.Nhm,
                                                   Predaja = predaja, PredajaBezSata = predaja.HasValue && predaja.Value.TimeOfDay == TimeSpan.Zero, Izvor = "tekst maila (prilog „" + System.IO.Path.GetFileName(neprocitan) + "“ nije pročitan; relacija iz „" + System.IO.Path.GetFileName(saVozom[0].fajl ?? "") + "“)", NeprocitanPrilog = neprocitan };
                        stavke.Add((n, null));
                        ishod.Interno.Add("Najava voza " + voz + " otvorena iz teksta maila uz relaciju najave „" + System.IO.Path.GetFileName(saVozom[0].fajl ?? "") + "“ (" + b.Od + " → " + b.Do + ") – prilog „"
                                          + System.IO.Path.GetFileName(neprocitan) + "“ nije pročitan; broj kola i masu proveriti ručno.");
                    }
            }
            // izmena / otkaz najave u Excel obrascu bez reči „najava“ (UID 2915 HŽ „KP  Prigrevica - Revere  13.00.xlsx“ – „PROMJENA PODATAKA / train data change“):
            // čitač ga ne prepoznaje kao najavu (OSTALO) – prepoznaje se ovde po natpisima obrasca
            foreach (var d in dokumenti.Where(x => x.Tip != TipDokumenta.Najava && x.Tip != TipDokumenta.SpisakKola && Regex.IsMatch(x.Fajl ?? "", @"\.xlsx?$", RegexOptions.IgnoreCase)))
            {
                var pr = priloziMaila.Values.FirstOrDefault(x => IstiFajl(d.Fajl, x.Naziv));
                if (pr?.Sadrzaj == null) continue;
                string tekst;
                try { tekst = string.Join("\n", Prilozi.ExcelCitac.VidljiviRedovi(pr.Sadrzaj).Take(80).Select(r => string.Join(" | ", r.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()))).Where(x => x.Length > 0)); }
                catch { continue; }
                if (!ObrazacNajave(tekst)) continue;
                var s = NajavaPosla.IzTeksta(tekst, System.IO.Path.GetFileName(d.Fajl ?? ""));
                if (!s.ImaRelaciju) continue;
                if (!s.Otkaz && !s.VrstaIzPredmeta && NajavaPosla.JeOtkaz(System.IO.Path.GetFileName(d.Fajl ?? "") + " " + m.Naslov)) s.Otkaz = true;
                SatIzImenaFajla(s, d.Fajl, ishod);
                ProveriGodinuPredaje(s, d.Fajl, m.Primljeno, ishod);
                stavke.Add((s, d.Fajl));
            }
            // najava u tekstu maila (bez priloga): redovi „natpis: vrednost“ do prvog citata ranije poruke
            // v3.3.9 (V13, #108): instrukcija za utovar („LOADING INSTRUCTIONS“) je najava – tekst maila, i kada je uz mail samo obrazac instrukcije (Uputstvo)
            var utovar = NajavaPosla.JeInstrukcijaZaUtovar(m.Naslov) && dokumenti.All(x => x.Tip == TipDokumenta.Uputstvo || x.Tip == TipDokumenta.Ostalo);
            if (stavke.Count == 0 && (m.Prilozi.Count == 0 && NajavaPosla.MozdaNajava(m.Naslov) || utovar) && !Regex.IsMatch(m.Naslov ?? "", @"^\s*(re|aw|odg|sv)\s*:", RegexOptions.IgnoreCase))
            {
                if (NedeljniPlan(m.Naslov + " " + m.Telo)) { ishod.Interno.Add("Nedeljni plan u tekstu maila – poslovi po vozu se iz plana još ne otvaraju (3.3.10); proveriti ručno."); return; }
                var telo = Regex.Split(m.Telo ?? "", @"(?im)^\s*(from|od|von|šalje|salje|sent|-{3,}\s*original)\s*:").First();
                // v3.3.11 (#134): najava na nepodržanom jeziku – INTERNO, posao se ne otvara
                if (NajavaPosla.NepodrzanJezik(telo) is string nj) { ishod.Interno.Add(nj); return; }
                var s = NajavaPosla.IzTeksta(telo, utovar ? "instrukcija za utovar (tekst maila)" : "tekst maila", m.Primljeno.Year);
                // v3.6.0 (A17 N46, UID 4136 SŽ „Napoved vlaka / train announcement“): natpis i vrednost razdvojeni tabom / sa 3+ razmaka (bez „:“) – kolone u tabelu
                if (!s.ImaRelaciju && NajavaPosla.IzTeksta(NajavaPosla.KoloneUTabelu(telo, dvaRazmaka: true), s.Izvor, m.Primljeno.Year) is StavkaNajave sk && sk.ImaRelaciju) s = sk;
                if (!s.ImaRelaciju) { var (o0, d0) = RelacijaIzNaslova(m.Naslov); s.Od = o0; s.Do = d0; }
                if (!s.ImaRelaciju) RelacijaIzMesta(s, telo, m.Naslov, ishod);
                if (!s.BrojKola.HasValue) s.BrojKola = NajavaPosla.KolaIzTeksta(telo);   // v3.8.2 (B6, N73): „36x 2axle HB wagons“
                if (!s.Predaja.HasValue && Regex.Match(m.Naslov + " " + telo, @"\b(\d{1,2})\.(\d{1,2})\.(\d{4})") is Match dm && dm.Success)
                    try { s.Predaja = new DateTime(int.Parse(dm.Groups[3].Value), int.Parse(dm.Groups[2].Value), int.Parse(dm.Groups[1].Value)); s.PredajaBezSata = true; } catch { }
                if (!s.VrstaIzPredmeta) s.Otkaz = NajavaPosla.JeOtkaz(m.Naslov);
                ProveriGodinuPredaje(s, null, m.Primljeno, ishod);
                stavke.Add((s, null));
            }
            // v3.5.0 (A4.1, N25 – UID 3880 „NAJAVA - KP Polesella - Sremska Mitrovica 20.12.2026. 23.00.doc“ nije pročitan → „nema stanice (? → ?)“): prilog
            // najave koji nije pročitan – relacija, datum i sat iz imena fajla (slab znak, dovoljan za dopunu postojećeg posla iste relacije) + INTERNO
            if (stavke.Count == 0)
                foreach (var ime in m.Prilozi.Select(x => System.IO.Path.GetFileName(x.ime ?? "")).Where(x => Regex.IsMatch(x, @"(?i)\.(docx?|odt|rtf|pdf|xlsx?)$")
                             && NajavaPosla.MozdaNajava(System.IO.Path.GetFileNameWithoutExtension(x)) && !dokumenti.Any(d => d.Tip == TipDokumenta.Najava && IstiFajl(d.Fajl, x))))
                {
                    var bez = System.IO.Path.GetFileNameWithoutExtension(ime);
                    var (o0, d0) = RelacijaIzNaslova(bez);
                    if (o0.Length == 0 && d0.Length == 0) continue;
                    var s = NajavaPosla.IzTeksta("ETA: " + bez, "ime fajla „" + ime + "“ (sadržaj nije pročitan)", m.Primljeno.Year);
                    s.Od = o0; s.Do = d0;
                    ishod.Interno.Add("Najava „" + ime + "“: sadržaj nije pročitan – relacija i vreme uzeti iz imena fajla (" + s.Opis() + "); proveriti (v3.5.0 A4.1).");
                    stavke.Add((s, null));
                    break;
                }
            // v3.3.11 (A5): voz iz plana koji ne otvara posao (odlazak, prošao) – samo izmena postojećeg posla istog voza, inače INTERNO
            foreach (var (s, fajl, zasto) in planSamoIzmena)
                try { UpisiNajavu(m, s, fajl, fajl != null ? dokId(fajl) : null, ishod, samoIzmena: zasto); }
                catch (Exception ex) when (!(ex is System.Data.SqlClient.SqlException)) { ZabeleziIzuzetak(ex); ishod.Interno.Add("Plan „" + s.Izvor + "“ nije obrađen: " + ex.Message); }
            foreach (var (s, fajl) in stavke)
                try { UpisiNajavu(m, s, fajl, fajl != null ? dokId(fajl) : s.NeprocitanPrilog != null ? dokId(s.NeprocitanPrilog) : null, ishod); }
                catch (Exception ex) when (!(ex is System.Data.SqlClient.SqlException)) { ZabeleziIzuzetak(ex); ishod.Interno.Add("Najava „" + (s.Izvor.Length > 0 ? s.Izvor : "mail") + "“ nije upisana: " + ex.Message); }
        }

        /// <summary>
        /// v3.5.0 (R-L569, zlatni 3366 Bulmarket: „PREDVIĐENA PREDAJA 13.12.2025 г R=01:30“ u mailu od 12.12.2026 – pošiljalac nije promenio godinu): predviđena
        /// predaja više od 60 dana pre datuma samog maila se ne upisuje, INTERNO (stari primeri nisu pogođeni – poredi se sa datumom maila).
        /// </summary>
        private static void ProveriGodinuPredaje(StavkaNajave s, string fajl, DateTime primljeno, IshodUpisa ishod)
        {
            // v3.8.4 (C2, UID 5370 „ETA Vrsac: 29.12.2029“): očigledno pogrešna godina → tekuća, uz INTERNO
            if (s.Predaja.HasValue && NajavaPosla.IspravljenaGodina(s.Predaja.Value, primljeno) is DateTime ispr)
            {
                ishod.Interno.Add("Najava" + (string.IsNullOrEmpty(fajl) ? " iz teksta maila" : " „" + System.IO.Path.GetFileName(fajl) + "“") + ": godina predaje " + s.Predaja.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
                                  + " je očigledno pogrešna – uzeto " + ispr.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + "; proveriti (v3.8.4 C2).");
                s.Predaja = ispr;
            }
            if (!PredajaPreMaila(s.Predaja, primljeno)) return;
            ishod.Interno.Add("Najava „" + System.IO.Path.GetFileName(fajl ?? "") + "“: predviđena predaja " + s.Predaja.Value.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)
                              + " je pre datuma maila – nije upisana; proveriti godinu.");
            s.Predaja = null; s.PredajaBezSata = false;
        }

        /// <summary>
        /// v3.8.4 (C1, UID 5310: ime „… 16.00.xlsx“, u obrascu ostalo „28.12.2026. 10:00“): kod izmene najave važi sat iz imena fajla – pošiljalac menja ime, a obrazac
        /// ostane stari; obe vrednosti idu u INTERNO. Bez sata u obrascu – sat iz imena se dopisuje.
        /// </summary>
        private static void SatIzImenaFajla(StavkaNajave s, string fajl, IshodUpisa ishod)
        {
            if (s.Otkaz || !s.Predaja.HasValue || !(NajavaPosla.SatIzImena(fajl) is TimeSpan sat)) return;
            if (!s.PredajaBezSata && (!s.Izmena || s.Predaja.Value.TimeOfDay == sat)) return;
            ishod.Interno.Add("Najava „" + System.IO.Path.GetFileName(fajl) + "“: sat predaje iz imena fajla " + sat.ToString(@"hh\:mm") + (s.PredajaBezSata ? " (u obrascu nema sata)" : ", u obrascu " + s.Predaja.Value.ToString("HH:mm", CultureInfo.InvariantCulture))
                              + " – uzet sat iz imena fajla; proveriti (v3.8.4 C1).");
            s.Predaja = s.Predaja.Value.Date + sat; s.PredajaBezSata = false;
        }

        /// <summary>v3.5.0 (R-L569): predviđena predaja više od 60 dana pre datuma maila (pogrešna godina u obrascu).</summary>
        internal static bool PredajaPreMaila(DateTime? predaja, DateTime primljeno) =>
            predaja.HasValue && primljeno.Year > 2000 && predaja.Value < primljeno.Date.AddDays(-60);

        /// <summary>v3.3.14 (D4): vozovi iz redova teksta maila „17.12.2026 … 03:00 … 48068“ (datum, sat i petocifreni broj voza u istom redu). Čista funkcija.</summary>
        internal static List<(string voz, DateTime? predaja)> VoziIzTekstaMaila(string telo, int godina)
        {
            var rez = new List<(string, DateTime?)>();
            var novo = Regex.Split(telo ?? "", @"(?im)^\s*(from|od|von|šalje|salje|sent|-{3,}\s*original)\s*:").First();
            foreach (var red in novo.Split('\n'))
            {
                var d = Regex.Match(red, @"\b(\d{1,2})\.(\d{1,2})\.(\d{4})?");
                if (!d.Success) continue;
                var bezDatuma = red.Remove(d.Index, d.Length);
                var sat = Regex.Match(bezDatuma, @"(?<!\d)([01]?\d|2[0-3])[:.]([0-5]\d)(?!\d)");
                var vozovi = Regex.Matches(sat.Success ? bezDatuma.Remove(sat.Index, sat.Length) : bezDatuma, @"(?<![\d.,])\d{5}(?![\d.,])").Cast<Match>().Select(x => x.Value).Distinct().ToList();
                if (vozovi.Count != 1) continue;
                DateTime? kada = null;
                try
                {
                    var g = d.Groups[3].Success ? int.Parse(d.Groups[3].Value) : godina;
                    kada = new DateTime(g, int.Parse(d.Groups[2].Value), int.Parse(d.Groups[1].Value), sat.Success ? int.Parse(sat.Groups[1].Value) : 0, sat.Success ? int.Parse(sat.Groups[2].Value) : 0, 0);
                }
                catch { }
                if (!rez.Any(x => x.Item1 == vozovi[0])) rez.Add((vozovi[0], kada));
            }
            return rez;
        }

        private int? StanicaNajave(string tekst, string drzava)
        {
            if (string.IsNullOrWhiteSpace(tekst)) return null;
            var p = pk.Stanica(tekst, zemlja: string.IsNullOrWhiteSpace(drzava) ? null : drzava.Trim());
            return p.Id;
        }

        /// <summary>
        /// v3.5.0 (A4.2, N26): relacija najave iz mesta u tekstu („ETA Sturovo / ETA Subotica / ETA Surcin“, „train to Surcin“) – odredište = izričito odredište u
        /// Srbiji, inače poslednje mesto u Srbiji; polazište = prvo mesto van Srbije; granične stanice u Srbiji između njih su put (granica). Strana stanica (Štúrovo)
        /// nikad nije ETA posla (#145) – ovde je samo polazište.
        /// </summary>
        private void RelacijaIzMesta(StavkaNajave s, string telo, string naslov, IshodUpisa ishod)
        {
            var (mesta, odr) = NajavaPosla.MestaIzTeksta(telo, naslov);
            if (mesta.Count == 0) return;
            var r = mesta.Select(x => (ime: x, id: StanicaNajave(x, ""))).Select(x => (x.ime, x.id, srb: x.id.HasValue && pk.DrzavaStanice(x.id.Value) == "SRB")).ToList();
            // v3.8.4 (C2, UID 5370 „56579 027 empty train Slatina-Stamora Moravita … ETA Vrsac“): relacija stranog prevoznika do granice – otpravna i naša granica
            var (vozR, odR, doR) = NajavaPosla.VozIRelacija(telo);
            if (vozR.Length > 0)
            {
                if (s.Voz.Length == 0) s.Voz = vozR;
                // „Slatina“ postoji i u Srbiji (Borska, Ibarska) i u Rumuniji (1350 „Slatina RO“): državu daje strani kraj iste relacije (Stamora Moravita, RO)
                var idDo = StanicaNajave(doR, ""); var drzDo = idDo.HasValue ? pk.DrzavaStanice(idDo.Value) ?? "" : "";
                if (drzDo == "SRB") drzDo = "";
                var idOd = StanicaNajave(odR, drzDo);
                var srbija = r.Where(x => x.srb && !string.Equals(x.ime, odR, StringComparison.OrdinalIgnoreCase)).ToList();
                // „Vrsac“ (93) je stanica na granici, a prelaz je „Vršac gr.“ (94)
                bool Prelaz(string ime, int id) => pk.JeGranicna(id) || pk.Stanica(ime, granicna: true, samoDrzave: new[] { "SRB" }).Id is int pg && pk.JeGranicna(pg);
                var nasa = srbija.Where(x => Prelaz(x.ime, x.id.Value)).ToList();
                if (idOd.HasValue && pk.DrzavaStanice(idOd.Value) != "SRB" && drzDo.Length > 0 && nasa.Count == 1 && srbija.Count == 1)
                {
                    s.Od = odR; s.OdDrzava = drzDo; s.Put = nasa[0].ime; s.SamoDoGranice = true;
                    ishod.Napomene.Add("najava iz teksta maila: voz " + vozR + " " + odR + " – " + doR + " → otpravna " + odR + ", granica " + nasa[0].ime + "; odredište nije navedeno (v3.8.4 C2)");
                    return;
                }
                ishod.Napomene.Add("najava iz teksta maila: relacija „" + odR + " – " + doR + "“ nije prepoznata (otpravna " + (idOd?.ToString(CultureInfo.InvariantCulture) ?? "?") + ", kraj " + (idDo?.ToString(CultureInfo.InvariantCulture) ?? "?")
                                   + " " + drzDo + ", granica u Srbiji: " + string.Join(", ", srbija.Select(x => x.ime + (pk.JeGranicna(x.id.Value) ? " (gr.)" : ""))) + ") – v3.8.4 C2");
            }
            var doS = odr.Length > 0 ? r.FirstOrDefault(x => x.srb && string.Equals(x.ime, odr, StringComparison.OrdinalIgnoreCase)) : default;
            if (doS.ime == null) doS = r.LastOrDefault(x => x.srb);
            if (doS.ime == null) return;
            // v3.8.2 (B6, N73 – SURC017: „ETA Sturovo … PKPC hand over to CER“ dalo otpravnu Šturovo, a voz kreće iz Gdinje): mesto predaje između prevoznika nije
            // otpravna – bez drugog mesta otpravna ostaje prazna dok ne stigne tovarni list
            var predaja = new HashSet<string>(NajavaPosla.MestaPredaje(telo).Select(Saobracaj.Common.Text.TekstUtil.Kljuc));
            foreach (var x in r.Where(x => !x.srb && x.id.HasValue && predaja.Contains(Saobracaj.Common.Text.TekstUtil.Kljuc(x.ime))))
                ishod.Interno.Add("Najava iz teksta maila: " + x.ime + " je mesto predaje između prevoznika, ne otpravna – otpravna nije upisana, dopunjuje je tovarni list (v3.8.2 B6).");
            var od = r.FirstOrDefault(x => !x.srb && x.id.HasValue && !predaja.Contains(Saobracaj.Common.Text.TekstUtil.Kljuc(x.ime)));
            s.Do = doS.ime; s.DoDrzava = "SRB";
            if (od.ime != null) s.Od = od.ime;
            var put = r.Where(x => x.srb && x.ime != doS.ime && pk.JeGranicna(x.id.Value)).Select(x => x.ime).ToList();
            if (put.Count > 0 && string.IsNullOrEmpty(s.Put)) s.Put = string.Join("/", put);
            ishod.Napomene.Add("najava iz teksta maila bez natpisa od/do – relacija iz mesta u tekstu: " + (s.Od.Length > 0 ? s.Od : "?") + " → " + s.Do + (put.Count > 0 ? " (preko " + string.Join(", ", put) + ")" : "") + " (v3.5.0 A4.2)");
        }

        private int? GranicaNajave(StavkaNajave s)
        {
            foreach (var deo in NajavaPosla.DeloviPuta(s.MestoPredaje).Concat(NajavaPosla.DeloviPuta(s.Put)))
            {
                var p = pk.Stanica(Regex.Replace(deo, @"(?i)\s*gr\.?$", ""), granicna: true, samoDrzave: new[] { "SRB" });
                if (p.Id.HasValue && pk.JeGranicna(p.Id.Value)) return p.Id;
            }
            return null;
        }

        private void UpisiNajavu(MailZaUpis m, StavkaNajave s, string fajl, int? dokId, IshodUpisa ishod, string samoIzmena = null)
        {
            var izvor = s.Izvor.Length > 0 ? s.Izvor : "tekst maila";
            var od = StanicaNajave(s.Od, s.OdDrzava); var doS = StanicaNajave(s.Do, s.DoDrzava);
            var o = SmerNajave(s, od, doS, GranicaNajave(s), id => pk.DrzavaStanice(id));
            if (o.Zasto.Length > 0)
            {
                // v3.3.14 (D5, N8 – UID 3836 „ETA remain 16.12.2026 08:00 ?“): tekst maila bez ijedne stanice (ni otpravne ni uputne) nije najava – samo
                // napomena u analizi, bez INTERNO „nema stanice ni granice“ (događaj iz istog teksta se vezuje za posao)
                var poruka = "Najava „" + izvor + "“ (" + s.Opis() + ") – posao nije otvoren: " + o.Zasto + ".";
                if (string.Equals(izvor.Trim(), "tekst maila", StringComparison.OrdinalIgnoreCase) && s.Od.Length == 0 && s.Do.Length == 0) ishod.Napomene.Add(poruka);   // code-review 3.3.14 (R-L494): neprocitan prilog i instrukcija ostaju INTERNO
                else ishod.Interno.Add(poruka);
                return;
            }
            var g = o.Grupa;
            var datum = s.Predaja ?? m.Primljeno;
            var prethodni = m.Prethodni.Where(x => !string.IsNullOrWhiteSpace(x)).Take(30).ToList();
            var kandidati = KandidatiNajave(datum, prethodni, g);
            var (id, opis, izNajave) = IzaberiPosaoNajave(o, s, datum, kandidati, GlavnaStanica, m.Primljeno);
            // v3.8.4 (K2, C1 – 6716, UID 5310): izmena ili ponovljen otkaz voza koji je već otkazan ne menja posao i ne otvara nov; nova najava otvara nov posao
            if (id == null && opis.Length == 0 && (s.Izmena || s.Otkaz)
                && IzaberiPosaoNajave(o, s, datum, KandidatiNajave(datum, prethodni, g, otkazani: true), GlavnaStanica, m.Primljeno).id is int idOtk)
            {
                ishod.Interno.Add((s.Otkaz ? "Ponovljen otkaz" : "Izmena najave") + " „" + izvor + "“ (" + s.Opis() + ") odgovara poslu " + idOtk + ", koji je OTKAZANO – posao nije menjan; ako voz ipak ide, potrebna je nova najava (v3.8.4 K2).");
                return;
            }
            if (id == null && opis.Length > 0)
            {
                ishod.Interno.Add("Najava „" + izvor + "“ (" + s.Opis() + ") – " + opis + "; posao nije otvoren ni menjan – proveriti ručno.");
                return;
            }
            if (id == null && samoIzmena == null && !s.Otkaz)
            {
                // v3.6.0 (A16 N33): pre novog posla – posao iz dokumenta iste relacije po kolima i masi (grupa može biti druga od smera najave kod tranzita)
                var grupe = KandidatiGrupa(datum);
                var (idK, gK, opisK) = IzaberiPoKolimaIMasi(o, s, datum, grupe, GlavnaStanica);
                // v3.8.2 (B16, voz 306: list Rimski Šančevi – Venezia ispravljen na Poggio Rusco; posao zadržava prvu uputnu, a najava za Poggio otvorila drugi posao)
                if (idK == null && opisK.Length == 0 && IzaberiPoIspravljenomListu(o, s, datum, grupe, GlavnaStanica,
                        (j, gr) => ZapisiTl(j).Values.Where(z => (z.Smer == 2 ? 2 : 1) == gr).Select(z => z.KrajnjaStanica).ToList()) is int idI)
                {
                    idK = idI; gK = g; opisK = "ispravljen tovarni list istog voza nosi relaciju najave (v3.8.2 B16)";
                    ishod.Interno.Add("Najava „" + izvor + "“ (" + s.Opis() + ") odgovara poslu " + idI + " po ispravljenom tovarnom listu, a posao ima drugu " + (g == 2 ? "uputnu" : "otpravnu") + " – proveriti stanicu na formi (v3.8.2 B16).");
                }
                if (idK == null && opisK.Length > 0)
                {
                    ishod.Interno.Add("Najava „" + izvor + "“ (" + s.Opis() + ") – " + opisK + "; posao nije otvoren ni menjan – proveriti ručno.");
                    return;
                }
                // v3.6.0 (A16 N34): najava u niti maila posla iste Stanica2 nikad ne otvara nov posao – posao niti je kandidat (INTERNO), nov posao se ne otvara
                if (idK == null && prethodni.Count > 0)
                {
                    var nit = PosloviNiti(prethodni, m.Primljeno).Where(x => o.Stanica2.HasValue && GlavnaStanica(x.s2) == GlavnaStanica(o.Stanica2)).Select(x => x.id).Distinct().ToList();
                    // v3.8.0 (N58, UID 4690 CUV Fossano – Novi Sad ranžirna → 8859, pa 4696 „RE: NAJAVA …“ u istoj niti → nov posao 8860): tačno jedan posao niti,
                    // isti čvor Stanica2 (A14), ista druga strana (ako je poznata) i isti broj kola (ako ga oba imaju) – najava dopunjuje taj posao (N33, A4.7),
                    // stanice posla se ne menjaju; posao sa najavom u dbo (NajavaID) se ne menja – samo dokument i INTERNO
                    // v3.8.0 (B3, UID 3780 → 3867): odgovor na prilog koji ranije nije pročitan („… 2 част.doc“ → posao iz teksta maila) – najava dopunjuje baš taj posao
                    if (PosaoNeprocitanogPriloga(izvor, o, prethodni, m.Primljeno) is int np)
                    {
                        if (dokId.HasValue) Izvrsi("UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @j) WHERE ID = @d", "@j", np, "@d", dokId.Value);
                        var rNp = Red("SELECT Referenca FROM planiranje.tmpJobs WHERE ID = @j", "@j", np);
                        object rfn = null;
                        if (rNp != null) rNp.TryGetValue("Referenca", out rfn);
                        var vozNp = VozIzReference(rfn as string);
                        if (s.Voz.Length > 0 && !string.IsNullOrEmpty(vozNp) && !IstiVoz(s.Voz, vozNp))
                            ishod.Interno.Add("Najava „" + izvor + "“ (voz " + s.Voz + ") je odgovor na prilog posla " + np + " koji nije bio pročitan, a posao ima voz " + vozNp + " iz teksta maila – proveriti broj voza (v3.8.0 B3).");
                        // posao je iz najave (tekst maila, kola i masa nisu bili poznati) – najava ga menja kao NAJAVA_IZMENA
                        IzmeniPosaoNajave(np, true, new OdlukaNajave { Grupa = g, Vrsta = o.Vrsta }, s, izvor, "odgovor na nepročitan prilog posla (v3.8.0 B3)", dokId, m, ishod);
                        return;
                    }
                    var nitJedan = nit.Count == 1 ? NitDopunjuje(nit[0], o, s) : null;
                    if (nitJedan != null)
                    {
                        if (dokId.HasValue) Izvrsi("UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @j) WHERE ID = @d", "@j", nit[0], "@d", dokId.Value);
                        if (nitJedan == "")
                            IzmeniPosaoNajave(nit[0], false, new OdlukaNajave { Grupa = g, Vrsta = o.Vrsta }, s, izvor, "posao niti maila – isti čvor Stanica2 i broj kola (v3.8.0 N58)", dokId, m, ishod);
                        else ishod.Interno.Add("Najava „" + izvor + "“ (" + s.Opis() + ") je u niti posla " + nit[0] + " – " + nitJedan + "; nov posao nije otvoren (v3.8.0 N58).");
                        return;
                    }
                    if (nit.Count > 0)
                    {
                        ishod.Interno.Add("Najava „" + izvor + "“ (" + s.Opis() + ") je u niti maila posla " + string.Join(", ", nit) + " (ista Stanica2), a ne odgovara mu po relaciji/grupi – nov posao nije otvoren; proveriti ručno (v3.6.0 N34).");
                        return;
                    }
                }
                if (idK.HasValue)
                {
                    if (dokId.HasValue) Izvrsi("UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @j) WHERE ID = @d", "@j", idK.Value, "@d", dokId.Value);
                    var o2 = new OdlukaNajave { Grupa = gK, Vrsta = o.Vrsta };   // samo ETA/dužina u praznom polju te grupe – stanice posla se ne menjaju
                    IzmeniPosaoNajave(idK.Value, false, o2, s, izvor, opisK, dokId, m, ishod);
                    return;
                }
            }
            if (dokId.HasValue && id.HasValue) Izvrsi("UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @j) WHERE ID = @d", "@j", id.Value, "@d", dokId.Value);
            if (id.HasValue) { IzmeniPosaoNajave(id.Value, izNajave, o, s, izvor, opis, dokId, m, ishod); return; }
            if (samoIzmena != null)
            {
                ishod.Interno.Add("Nedeljni plan „" + izvor + "“: " + samoIzmena + "; posao istog voza nije nađen – ništa nije otvoreno ni menjano.");
                return;
            }
            if (s.Otkaz)
            {
                ishod.Interno.Add("Otkaz najave „" + izvor + "“ (" + s.Opis() + ") – posao iz najave nije nađen; ništa nije menjano.");
                return;
            }
            // N3.2: nov posao NAJAVLJENO, „iz najave – mail“
            var p = new PodaciPosla();
            void P(string k, object v, string t) { if (v != null) p.Postavi(k, v, t, "najava", PouzdanostNajave, "", fajl ?? ""); }
            P("OtpravnaID", o.Otpravna, s.Od); P("UputnaID", o.Uputna, s.Do);
            P("Stanica1ID", o.Stanica1, s.MestoPredaje.Length > 0 ? s.MestoPredaje : s.Put); P("Stanica2ID", o.Stanica2, g == 2 ? s.Od : s.Do); P("Stanica3ID", o.Stanica3, s.MestoPredaje.Length > 0 ? s.MestoPredaje : s.Put);
            P("BrojKola" + g, s.BrojKola, s.BrojKola?.ToString());
            P("Bruto" + g, s.BrutoT, s.BrutoT?.ToString(CultureInfo.InvariantCulture) + " t");
            P("Duzina" + g, s.DuzinaM, s.DuzinaM?.ToString(CultureInfo.InvariantCulture) + " m");
            // NHM u poslu je ID šifarnika (ne kod) – samo kada ga šifarnik prepozna
            if (s.Nhm.Length >= 4 && pk.Nhm(s.Nhm) is var pn && pn.Id.HasValue) P("NHM" + g, pn.Id.Value, "NHM " + s.Nhm);
            // v3.3.11 (A5): oznaka šatla iz plana se upisuje kao „HER-SAD92“ (kao Referenca listova istog šatla)
            if (s.Voz.Length > 0) P("Referenca", Regex.IsMatch(s.Voz, @"^[A-Z]{6}\d{2,3}$") ? s.Voz.Substring(0, 3) + "-" + s.Voz.Substring(3) : s.Voz, "broj voza iz najave");
            // v3.6.0 (C3, M1 „Referenca prazno bez razloga“ – poslovi iz najave nisu imali red polja): najava bez broja voza – referenca dolazi sa tovarnim listom
            else p.Postavi("Referenca", null, izvor ?? "", "najava", 0, "najava bez broja voza – referenca (r8 / broj voza) dolazi sa tovarnim listom – nije upisano", fajl ?? "");
            p.V["VrstaPosla"] = o.Vrsta;
            p.V["StanjeGrupe" + g] = StanjeNajavljeno;
            p.V["StanjeGrupe" + (3 - g)] = o.Vrsta == "NEPOTPUN" ? "CEKA" : "NIJE_POTREBNA";
            p.V["KljucPosiljke"] = PodaciPosla.Skrati("najava:" + (o.Stanica2 ?? o.Stanica3 ?? o.Stanica1) + "|" + o.Otpravna + "|" + o.Uputna + "|" + datum.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + (s.Voz.Length > 0 ? "|" + s.Voz : ""), 195);
            p.Napomene.Add(NapomenaIzNajave + " (UID " + m.Uid + ", " + m.Posiljalac + ", " + m.Primljeno.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) + ", " + izvor + ")"
                           + (s.Primalac.Length > 0 ? "; primalac: " + s.Primalac : "") + (s.OdgovorSledeceg.Length > 0 ? "; odgovor sledećeg prevoznika: " + s.OdgovorSledeceg : ""));
            var novi = UpisiPosao(p, null, dokId, m, "NOVI_POSAO", ishod);
            if (s.Predaja.HasValue && !s.PredajaBezSata && ImaKolonu("tmpJobs", "ETA" + g))
            {
                if (EtaPreMaila(s.Predaja.Value, m.Primljeno)) ishod.Interno.Add("Najava „" + izvor + "“: predaja " + s.Predaja.Value.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) + " je pre vremena maila – ETA posla " + novi + " nije upisana; proveriti (v3.6.0 N34).");
                else Izvrsi("UPDATE planiranje.tmpJobs SET ETA" + g + " = @e WHERE ID = @j", "@e", s.Predaja.Value, "@j", novi);
            }
            Istorija(novi, null, "StanjeGrupe" + g, null, StanjeNajavljeno, dokId, "NOVI_POSAO", PodaciPosla.Skrati(NapomenaIzNajave + ": " + s.Opis() + " (" + izvor + ")", 400));
            if (dokId.HasValue) Izvrsi("UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @j) WHERE ID = @d", "@j", novi, "@d", dokId.Value);
            ishod.Interno.Add("Nov posao " + novi + " iz najave (" + m.Posiljalac + ", " + s.Opis() + ", " + izvor + ") – čeka dokumentaciju.");
            ishod.Napomene.Add("posao " + novi + " otvoren iz najave (" + s.Opis() + ")");
        }

        /// <summary>v3.8.4 (C2): datum najave iz ključa posla („najava:93||93|20261229|…“) – posao iz teksta maila bez priloga nema dokument ni ETA.</summary>
        internal static DateTime? DatumIzKljuca(string kljuc) =>
            Regex.Match(kljuc ?? "", @"^najava:[^|]*\|[^|]*\|[^|]*\|(\d{8})(?!\d)") is Match dk && dk.Success
            && DateTime.TryParseExact(dk.Groups[1].Value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null;

        private List<KandidatNajave> KandidatiNajave(DateTime datum, List<string> prethodni, int grupa, bool otkazani = false)
        {
            var rez = new List<KandidatNajave>();
            var sql = @"SELECT j.ID, j.Stanica2ID, j.OtpravnaID, j.UputnaID, j.Referenca, j.Napomena, j.KljucPosiljke, j.StanjeGrupe1, j.StanjeGrupe2, j.ETA1, j.ETA2, j.BrojKola1, j.BrojKola2, j.Kreirano,
  (SELECT MAX(d.Primljeno) FROM planiranje.tmpDokument d WHERE d.JobID = j.ID) AS Prim,
  (SELECT MAX(d.Primljeno) FROM planiranje.tmpDokument d WHERE d.JobID = j.ID AND d.Grupa = " + (grupa == 2 ? "2" : "1") + @") AS PrimG,
  CASE WHEN EXISTS (SELECT 1 FROM planiranje.tmpDokument d WHERE d.JobID = j.ID AND d.MessageID IN (" + (prethodni.Count == 0 ? "N''" : string.Join(", ", prethodni.Select((x, i) => "@m" + i))) + @")) THEN 1 ELSE 0 END AS Nit,
  " + (Skalar("SELECT OBJECT_ID(N'planiranje.tmpJobsDogadjaj', N'U')") == null ? "CAST(NULL AS datetime)" : "(SELECT MAX(e.Vreme) FROM planiranje.tmpJobsDogadjaj e WHERE e.JobID = j.ID AND e.Tip = 'DOLAZAK')") + @" AS Stigao
FROM planiranje.tmpJobs j
WHERE ISNULL(j.StanjeGrupe1, '') <> '" + StanjePripojen + "' AND ISNULL(j.StanjeGrupe2, '') <> '" + StanjePripojen + "'" + Iz("j") +
                " AND (j.Kreirano >= DATEADD(day, -40, SYSDATETIME()) OR EXISTS (SELECT 1 FROM planiranje.tmpDokument d WHERE d.JobID = j.ID AND d.Primljeno >= DATEADD(day, -6, @dt) AND d.Primljeno <= DATEADD(day, 6, @dt)))";
            var arg = new List<object> { "@dt", datum };
            for (int i = 0; i < prethodni.Count; i++) { arg.Add("@m" + i); arg.Add(N(prethodni[i], 400)); }
            using (var cmd = Komanda(sql, arg.ToArray()))
                Sql(() =>
                {
                    using (var r = cmd.ExecuteReader())
                        while (r.Read())
                        {
                            int? I(string k) => r[k] is int x ? x : (int?)null;
                            DateTime? D(string k) => r[k] is DateTime x ? x : (DateTime?)null;
                            string S(string k) => r[k] as string ?? "";
                            var stanje = S("StanjeGrupe" + grupa);
                            if (Otkazan(S("StanjeGrupe1"), S("StanjeGrupe2")) != otkazani) continue;   // v3.8.4 (K2)
                            var rucni = RucnoUnet(S("Napomena")) || RucniKljuc(r["KljucPosiljke"]);
                            var izNaj = S("Napomena").Contains(NapomenaIzNajave) || rucni && (stanje == StanjeNajavljeno || stanje == StanjeOtkazano);
                            // posao iz dokumenta: grupa najave je stigla (dokument istog smera); posao iz najave: NAJAVLJENO ili OTKAZANO
                            if (!izNaj && stanje != "STIGLA" && !otkazani) continue;
                            rez.Add(new KandidatNajave
                            {
                                Id = (int)r["ID"], BezKola = (I("BrojKola" + grupa) ?? 0) == 0, Stanica2 = I("Stanica2ID"), Otpravna = I("OtpravnaID"), Uputna = I("UputnaID"), Stanje = stanje, IzNajave = izNaj,
                                Voz = VozIzReference(S("Referenca")), Referenca = S("Referenca"), Prepiska = Convert.ToInt32(r["Nit"]) == 1,
                                // v3.8.2 (B15, N81 – UID 5022): datum po dokumentima grupe najave (odlazak = grupa 2), ne po bilo kom dokumentu posla
                                Datum = (izNaj ? D("ETA" + grupa) : null) ?? D("PrimG") ?? D("Prim") ?? D("ETA" + grupa) ?? (rucni ? D("Kreirano") : DatumIzKljuca(S("KljucPosiljke"))),
                                Stigao = D("Stigao"),
                                DanaOd = rucni && !D("ETA" + grupa).HasValue ? RucniPosaoDana : 3,
                            });
                        }
                    return 0;
                });
            return rez;
        }

        /// <summary>v3.8.0 (B3): ime priloga bez oznake odgovora / prosleđivanja („… 2 част, odgovor.doc“ → „… 2 част.doc“), malim slovima.</summary>
        internal static string ImeBezOdgovora(string ime)
        {
            var f = System.IO.Path.GetFileName(ime ?? "");
            var ext = System.IO.Path.GetExtension(f);
            var b = System.IO.Path.GetFileNameWithoutExtension(f);
            b = Regex.Replace(b, @"(?i)[\s,_\-]*\(?(odgovor|reply|answer|antwort|response)\)?\s*$", "");
            b = Regex.Replace(b, @"(?i)^\s*(re|fw|fwd|aw|odg)[\s_:\-]+", "");
            return (b.Trim() + ext).ToLowerInvariant();
        }

        /// <summary>v3.8.0 (B3): posao otvoren iz teksta maila zbog priloga koji nije pročitan (dokument tog priloga nosi JobID posla, v3.8.0
        /// <see cref="StavkaNajave.NeprocitanPrilog"/>), a ovaj prilog je odgovor na njega (isto ime bez „odgovor“) u niti maila – tačno jedan posao,
        /// najava iz teksta maila (Napomena „iz najave“), isti čvor Stanica2, ne pripojen.</summary>
        private int? PosaoNeprocitanogPriloga(string ime, OdlukaNajave o, List<string> prethodni, DateTime primljeno)
        {
            var cilj = ImeBezOdgovora(ime);
            if (cilj.Length < 8 || !o.Stanica2.HasValue || prethodni.Count == 0 || cilj == (System.IO.Path.GetFileName(ime ?? "")).ToLowerInvariant()) return null;
            var sql = "SELECT DISTINCT j.ID, j.Stanica2ID, d.ImeFajla FROM planiranje.tmpJobs j JOIN planiranje.tmpDokument d ON d.JobID = j.ID WHERE d.MessageID IN ("
                      + string.Join(", ", prethodni.Select((x, i) => "@m" + i)) + ") AND d.Primljeno >= DATEADD(day, -" + ObrtDrugiDana + ", @prim)"
                      + " AND j.Napomena LIKE N'" + NapomenaIzNajave + "%' AND ISNULL(j.StanjeGrupe1, '') <> '" + StanjePripojen + "' AND ISNULL(j.StanjeGrupe2, '') <> '" + StanjePripojen + "'" + Iz("j");
            var arg = new List<object> { "@prim", primljeno };
            for (int i = 0; i < prethodni.Count; i++) { arg.Add("@m" + i); arg.Add(N(prethodni[i], 400)); }
            var nadjeni = new List<int>();
            using (var cmd = Komanda(sql, arg.ToArray()))
                Sql(() =>
                {
                    using (var r = cmd.ExecuteReader())
                        while (r.Read())
                        {
                            var s2 = r["Stanica2ID"] is int x ? x : (int?)null;
                            if (GlavnaStanica(s2) == GlavnaStanica(o.Stanica2) && ImeBezOdgovora(r["ImeFajla"] as string) == cilj) nadjeni.Add((int)r["ID"]);
                        }
                    return 0;
                });
            nadjeni = nadjeni.Distinct().ToList();
            return nadjeni.Count == 1 ? nadjeni[0] : (int?)null;
        }

        /// <summary>v3.6.0 (A16 N34): poslovi (ne pripojeni) čiji je dokument u niti maila (MessageID prethodnih poruka).</summary>
        private List<(int id, int? s2)> PosloviNiti(List<string> prethodni, DateTime primljeno)
        {
            var rez = new List<(int, int?)>();
            if (prethodni.Count == 0) return rez;
            var sql = "SELECT DISTINCT j.ID, j.Stanica2ID FROM planiranje.tmpJobs j JOIN planiranje.tmpDokument d ON d.JobID = j.ID WHERE d.MessageID IN (" + string.Join(", ", prethodni.Select((x, i) => "@m" + i)) + ")"
                      + " AND ISNULL(j.StanjeGrupe1, '') <> '" + StanjePripojen + "' AND ISNULL(j.StanjeGrupe2, '') <> '" + StanjePripojen + "' AND NOT (" + UslovOtkazan("j") + ")" + Iz("j")
                      // code-review 3.6.0: samo dokumenti istog obrta (najviše ObrtDrugiDana dana pre najave) – nedeljna nit šatla ne blokira najavu sledećeg obrta
                      + " AND d.Primljeno >= DATEADD(day, -" + ObrtDrugiDana + ", @prim)";
            var arg = new List<object> { "@prim", primljeno };
            for (int i = 0; i < prethodni.Count; i++) { arg.Add("@m" + i); arg.Add(N(prethodni[i], 400)); }
            using (var cmd = Komanda(sql, arg.ToArray()))
                Sql(() =>
                {
                    using (var r = cmd.ExecuteReader())
                        while (r.Read()) rez.Add(((int)r["ID"], r["Stanica2ID"] is int x ? x : (int?)null));
                    return 0;
                });
            return rez;
        }

        /// <summary>
        /// v3.8.0 (N58): da li najava <paramref name="s"/> u niti maila dopunjuje posao niti <paramref name="jobId"/>: null = ne odgovara (druga strana ili broj kola
        /// različiti, posao pripojen); "" = dopuna; tekst = posao ima najavu u dbo (NajavaID) – samo dokument i INTERNO.
        /// </summary>
        private string NitDopunjuje(int jobId, OdlukaNajave o, StavkaNajave s)
        {
            var j = Red("SELECT OtpravnaID, UputnaID, BrojKola1, BrojKola2, NajavaID1, NajavaID2, PripojenPoslu, StanjeGrupe1, StanjeGrupe2, Referenca FROM planiranje.tmpJobs WHERE ID = @j", "@j", jobId);
            if (j == null || j.Count == 0) return null;
            int? I(string k) => j.TryGetValue(k, out var v) && v is int x ? x : v is short sh ? sh : (int?)null;
            return NitDopunjujeOdluka(o, s, GlavnaStanica(I("OtpravnaID")), GlavnaStanica(I("UputnaID")), I("BrojKola" + (o.Grupa == 2 ? 2 : 1)),
                I("NajavaID1").HasValue || I("NajavaID2").HasValue, I("PripojenPoslu").HasValue, GlavnaStanica, VozIzReference(j.TryGetValue("Referenca", out var rf) ? rf as string : null));
        }

        /// <summary>v3.8.0 (N58): čista odluka za <see cref="NitDopunjuje"/> (test bez baze). B3 (3780/3867): najava drugog broja voza (48086) nije dopuna
        /// posla niti sa drugim vozom (48008), i kada se broj kola slaže.</summary>
        internal static string NitDopunjujeOdluka(OdlukaNajave o, StavkaNajave s, int? otpravnaPosla, int? uputnaPosla, int? kolaGrupe, bool imaNajavuDbo, bool pripojen, Func<int?, int?> cvor, string vozPosla = null)
        {
            if (o == null || s == null || pripojen || o.Vrsta == "TRANZIT") return null;
            if ((s.Voz ?? "").Length > 0 && (vozPosla ?? "").Length > 0 && !IstiVoz(s.Voz, vozPosla)) return null;
            var druga = o.Grupa == 2 ? o.Uputna : o.Otpravna; var drugaP = o.Grupa == 2 ? uputnaPosla : otpravnaPosla;
            if (druga.HasValue && drugaP.HasValue && cvor(druga) != cvor(drugaP)) return null;
            if (s.BrojKola > 0 && kolaGrupe > 0 && s.BrojKola != kolaGrupe) return null;
            return imaNajavuDbo ? "posao je već prebačen u najavu (NajavaID) – posao nije menjan, proveriti ETA ručno" : "";
        }

        /// <summary>v3.6.0 (A16 N33): grupe poslova iz dokumenta (ne iz najave, ne pripojeni) sa kolima i brutom; datum = poslednji dokument teretnice grupe (inače posla).</summary>
        private List<KandidatGrupe> KandidatiGrupa(DateTime datum)
        {
            var rez = new List<KandidatGrupe>();
            var sql = @"SELECT j.ID, j.VrstaPosla, j.OtpravnaID, j.UputnaID, j.Stanica2ID, j.BrojKola1, j.BrojKola2, j.Bruto1, j.Bruto2, j.StanjeGrupe1, j.StanjeGrupe2,
  (SELECT MAX(d.Primljeno) FROM planiranje.tmpTeretnica t JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID WHERE t.JobID = j.ID AND t.Grupa = 1) AS P1,
  (SELECT MAX(d.Primljeno) FROM planiranje.tmpTeretnica t JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID WHERE t.JobID = j.ID AND t.Grupa = 2) AS P2,
  (SELECT MAX(d.Primljeno) FROM planiranje.tmpDokument d WHERE d.JobID = j.ID) AS Prim
FROM planiranje.tmpJobs j
WHERE ISNULL(j.StanjeGrupe1, '') <> '" + StanjePripojen + "' AND ISNULL(j.StanjeGrupe2, '') <> '" + StanjePripojen + "' AND NOT (" + UslovOtkazan("j") + ") AND NOT " + UslovCekaDokumentaciju("ISNULL(j.Napomena, N'')") + Iz("j") +
                " AND EXISTS (SELECT 1 FROM planiranje.tmpDokument d WHERE d.JobID = j.ID AND d.Primljeno >= DATEADD(day, -10, @dt) AND d.Primljeno <= DATEADD(day, 10, @dt))";
            using (var cmd = Komanda(sql, "@dt", datum))
                Sql(() =>
                {
                    using (var r = cmd.ExecuteReader())
                        while (r.Read())
                        {
                            int? I(string k) => r[k] is int x ? x : r[k] is short sh ? sh : r[k] is byte b ? b : (int?)null;
                            decimal? M(string k) => r[k] is DBNull ? (decimal?)null : Convert.ToDecimal(r[k], CultureInfo.InvariantCulture);
                            DateTime? D(string k) => r[k] is DateTime x ? x : (DateTime?)null;
                            for (int g = 1; g <= 2; g++)
                            {
                                if (!(I("BrojKola" + g) > 0)) continue;
                                rez.Add(new KandidatGrupe { Id = (int)r["ID"], Grupa = g, Vrsta = r["VrstaPosla"] as string ?? "", Otpravna = I("OtpravnaID"), Uputna = I("UputnaID"), Stanica2 = I("Stanica2ID"),
                                                            Kola = I("BrojKola" + g), Bruto = M("Bruto" + g), Datum = D("P" + g) ?? D("Prim") });
                            }
                        }
                    return 0;
                });
            return rez;
        }

        /// <summary>N4: kasnija najava istog voza menja posao iz najave (NAJAVA_IZMENA); za posao iz dokumenta samo popunjava praznu ETA/dužinu.</summary>
        private void IzmeniPosaoNajave(int id, bool izNajave, OdlukaNajave o, StavkaNajave s, string izvor, string opis, int? dokId, MailZaUpis m, IshodUpisa ishod)
        {
            var g = o.Grupa;
            // v3.8.4 (K2): otkaz menja samo stanje – i kada je posao već dobio list ili spisak
            if (s.Otkaz)
            {
                MailUIstoriju(id, m, dokId, "DOGADJAJ");
                OtkaziGrupu(id, g, izvor, s.Opis(), dokId, m, ishod);
                return;
            }
            var st = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", id);
            var rucno = new HashSet<string>(Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", id), StringComparer.OrdinalIgnoreCase);
            var nove = new List<(string k, object v)>();
            if (s.Predaja.HasValue && !s.PredajaBezSata && ImaKolonu("tmpJobs", "ETA" + g))
            {
                if (EtaPreMaila(s.Predaja.Value, m.Primljeno))
                    ishod.Interno.Add("Najava „" + izvor + "“: predaja " + s.Predaja.Value.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) + " je pre vremena maila – ETA" + g + " posla " + id + " nije menjana; proveriti (v3.6.0 N34).");
                else nove.Add(("ETA" + g, s.Predaja.Value));
            }
            if (s.BrojKola.HasValue) nove.Add(("BrojKola" + g, s.BrojKola.Value));
            if (s.BrutoT.HasValue) nove.Add(("Bruto" + g, s.BrutoT.Value));
            if (s.DuzinaM.HasValue) nove.Add(("Duzina" + g, s.DuzinaM.Value));
            if (g == 2 && o.Uputna.HasValue) nove.Add(("UputnaID", o.Uputna.Value));
            if (g == 1 && o.Otpravna.HasValue) nove.Add(("OtpravnaID", o.Otpravna.Value));
            var izmene = new List<string>();
            // v3.8.4 (C1): „PROMJENA PODATAKA“ prenosi i granicu (put i stanica primopredaje) na aktivan posao; posao prebačen u najavu – samo INTERNO
            var uNajavi = st.TryGetValue("NajavaID1", out var n1) && n1 is int || st.TryGetValue("NajavaID2", out var n2) && n2 is int;
            var kolGranice = g == 2 ? "Stanica3ID" : "Stanica1ID"; var novaGranica = g == 2 ? o.Stanica3 : o.Stanica1;
            if (s.Izmena && novaGranica.HasValue && o.Vrsta == "NEPOTPUN" && !rucno.Contains(kolGranice))
            {
                var stara = st.TryGetValue(kolGranice, out var gv0) && gv0 is int gi ? gi : (int?)null;
                if (GlavnaStanica(stara) != GlavnaStanica(novaGranica))
                {
                    if (uNajavi) ishod.Interno.Add("Izmena najave „" + izvor + "“: granica posla " + id + " je " + VrednostZaRazliku(kolGranice, stara) + ", a u izmeni " + VrednostZaRazliku(kolGranice, novaGranica.Value) + " – posao je u najavi i nije menjan (v3.8.4 C1).");
                    else
                    {
                        Izvrsi("UPDATE planiranje.tmpJobs SET " + kolGranice + " = @v, Izmenio = @izm, Izmenjeno = SYSDATETIME() WHERE ID = @j", "@v", novaGranica.Value, "@izm", Korisnik, "@j", id);
                        Istorija(id, null, kolGranice, stara.HasValue ? Tekst(stara) : null, Tekst(novaGranica.Value), dokId, "DOGADJAJ", PodaciPosla.Skrati("NAJAVA_IZMENA granica (" + izvor + ", UID " + m.Uid + ")", 400));
                        UpisiPoreklo(id, null, new PoljePorekla { Kolona = kolGranice, Vrednost = novaGranica.Value, Tekst = "izmena najave " + izvor, Rubrika = "najava", Pouzdanost = PouzdanostNajave, Fajl = izvor }, dokId);
                        izmene.Add(kolGranice + " " + (stara.HasValue ? VrednostZaRazliku(kolGranice, stara) : "prazno") + " → " + VrednostZaRazliku(kolGranice, novaGranica.Value));
                    }
                }
            }
            foreach (var (k, v) in nove)
            {
                if (rucno.Contains(k)) continue;
                var staro = st.TryGetValue(k, out var sv) ? sv : null;
                var prazno = staro == null || staro is DBNull;
                if (!prazno && IstaVrednost(k, staro, v)) continue;
                if (!prazno && v is decimal dv && staro is decimal ds && dv == ds) continue;
                // posao iz dokumenta: najava samo popunjava prazno (ETA, dužina) – dokument ima prednost
                // v3.6.0 (A16 N34, „Najava kašnjenja“ u niti posla 4052): kasnija predaja iz nove najave menja ETA posla iz dokumenta (ETA ne dolazi iz lista)
                var kasnijaEta = k.StartsWith("ETA") && staro is DateTime se && v is DateTime ne && (ne > se || s.Izmena && ne != se);   // v3.8.4 (C1): izmena najave i na ranije vreme
                if (!izNajave && !prazno && !kasnijaEta) continue;
                if (!izNajave && !(k.StartsWith("ETA") || k.StartsWith("Duzina"))) continue;
                Izvrsi("UPDATE planiranje.tmpJobs SET " + k + " = @v, Izmenio = @izm, Izmenjeno = SYSDATETIME() WHERE ID = @j", "@v", v, "@izm", Korisnik, "@j", id);
                Istorija(id, null, k, prazno ? null : Tekst(staro), Tekst(v), dokId, "DOGADJAJ", PodaciPosla.Skrati((izNajave ? "NAJAVA_IZMENA " : "najava – dopuna praznog polja ") + (prazno ? "" : Tekst(staro) + " → " + Tekst(v)) + " (" + izvor + ", UID " + m.Uid + ")", 400));
                if (!k.StartsWith("ETA") && !k.StartsWith("Duzina") && !k.StartsWith("Bruto"))
                    UpisiPoreklo(id, null, new PoljePorekla { Kolona = k, Vrednost = v, Tekst = "najava " + izvor, Rubrika = "najava", Pouzdanost = PouzdanostNajave, Fajl = izvor }, dokId);
                if (!prazno) izmene.Add(k + " " + VrednostZaRazliku(k, staro) + " → " + VrednostZaRazliku(k, v));
            }
            MailUIstoriju(id, m, dokId, "DOGADJAJ");
            if (izmene.Count > 0)
                ishod.Interno.Add("Posao " + id + " – izmena najave (" + izvor + "): " + string.Join("; ", izmene) + ".");
            ishod.Napomene.Add("najava „" + izvor + "“ → posao " + id + " (" + opis + (izmene.Count > 0 ? ", " + izmene.Count + " izmena" : "") + ")");
        }

        /// <summary>
        /// v3.8.4 (K2): grupa posla → OTKAZANO, bez obzira da li je posao iz najave ili je već dobio list / spisak. Posao se ne briše. Posao prebačen u najavu
        /// (NajavaID) se ne menja – samo INTERNO.
        /// </summary>
        private void OtkaziGrupu(int id, int g, string izvor, string opis, int? dokId, MailZaUpis m, IshodUpisa ishod)
        {
            var st = Red("SELECT StanjeGrupe1, StanjeGrupe2, NajavaID1, NajavaID2 FROM planiranje.tmpJobs WHERE ID = @id", "@id", id);
            if (st == null || st.Count == 0) return;
            var bilo = Tekst(st["StanjeGrupe" + g]);
            if (bilo == StanjeOtkazano) { ishod.Napomene.Add("posao " + id + " je već OTKAZANO (" + izvor + ")"); return; }
            if (st["NajavaID1"] is int || st["NajavaID2"] is int)
            {
                ishod.Interno.Add("Voz posla " + id + " je OTKAZAN (" + izvor + ", " + opis + "), a posao je već prebačen u najavu – posao nije menjan; otkazati ručno (v3.8.4 K2).");
                return;
            }
            Izvrsi("UPDATE planiranje.tmpJobs SET StanjeGrupe" + g + " = @s, Napomena = LEFT(ISNULL(Napomena, N'') + @n, " + duz.Max("tmpJobs", "Napomena") + "), Izmenio = @izm, Izmenjeno = SYSDATETIME() WHERE ID = @j",
                "@s", StanjeOtkazano, "@n", "; OTKAZANO " + m.Primljeno.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + " (" + izvor + ")", "@izm", Korisnik, "@j", id);
            Istorija(id, null, "StanjeGrupe" + g, bilo, StanjeOtkazano, dokId, "DOGADJAJ", PodaciPosla.Skrati("NAJAVA_IZMENA otkaz najave (" + izvor + ", UID " + m.Uid + ")", 400));
            ishod.Interno.Add("Posao " + id + " – OTKAZANO (" + izvor + ", " + opis + (bilo == "STIGLA" ? "; posao je već imao dokumente" : "") + "); posao nije obrisan i agent ga više ne menja.");
        }

        /// <summary>
        /// v3.8.4 (K2): otkaz iz teksta maila („HER-SAD 87 train – actually is cancelled“). Stanje se menja samo kada rečenica ili naslov navodi oznaku voza tog posla
        /// i kada se zna koja je grupa otkazana; inače INTERNO.
        /// </summary>
        private void OtkazIzTeksta(int id, string recenica, int? dokId, MailZaUpis m, IshodUpisa ishod)
        {
            var st = Red("SELECT Referenca, StanjeGrupe1, StanjeGrupe2 FROM planiranje.tmpJobs WHERE ID = @id", "@id", id);
            if (st == null || st.Count == 0) return;
            var g = GrupaOtkaza(recenica, m.Naslov, Tekst(st["Referenca"]), Tekst(st["StanjeGrupe1"]), Tekst(st["StanjeGrupe2"]));
            if (g.HasValue) OtkaziGrupu(id, g.Value, "tekst maila", PodaciPosla.Skrati((recenica ?? "").Trim(), 120), dokId, m, ishod);
            else ishod.Interno.Add("Mail javlja otkaz voza („" + PodaciPosla.Skrati((recenica ?? "").Trim(), 120) + "“) – posao " + id + " nije menjan jer voz ili pravac nisu sigurni; proveriti (v3.8.4 K2).");
        }

        /// <summary>v3.8.4 (K2): grupa koju otkazuje rečenica – oznaka voza posla mora biti u rečenici ili naslovu, a samo jedna grupa sme da bude u toku. Čista funkcija.</summary>
        internal static int? GrupaOtkaza(string recenica, string naslov, string referenca, string stanje1, string stanje2)
        {
            string N(string x) => Regex.Replace((x ?? "").ToUpperInvariant(), @"[^A-Z0-9]", "");
            var r = N(referenca);
            if (r.Length < 4 || !N(recenica).Contains(r) && !N(naslov).Contains(r)) return null;
            bool Uto(string x) => x == "STIGLA" || x == StanjeNajavljeno;
            return Uto(stanje1) == Uto(stanje2) ? (int?)null : Uto(stanje1) ? 1 : 2;
        }

        /// <summary>
        /// N5: prvi tovarni list / spisak istog voza dopunjuje posao iz najave (NAJAVLJENO) – ista Stanica2 i smer, ista druga strana, isti broj voza (ako ga
        /// oba imaju), datum ±3 dana. Više kandidata → INTERNO i nov posao.
        /// </summary>
        private static readonly Regex RecPrijema = new Regex(@"(?i)(?<!\p{L})(prijem\w*|primopredaj\w*|dolaz\w*|sti[žz]e|eta|arriv\w*|ankunft|handover|übergabe)(?!\p{L})", RegexOptions.Compiled);

        /// <summary>
        /// v3.8.3 (B13): dani prijema iz pasusa teksta koji pominju obe stanice lista (prva reč naziva, npr. „Poggio Rusco – Pančevo, prijem na Šidu 30.12./16:00h“).
        /// Datum bez godine je najbliži datumu maila. Tekst sa više vozova: važi samo pasus te relacije. Čista funkcija.
        /// </summary>
        internal static List<DateTime> DatumiPrijema(string tekst, DateTime mail, string stanicaA, string stanicaB)
        {
            var rez = new List<DateTime>();
            string Rec(string n) => Regex.Match(Saobracaj.Common.Text.TekstUtil.Kljuc(n ?? ""), @"[a-z]{4,}").Value;
            var ra = Rec(stanicaA); var rb = Rec(stanicaB);
            if (ra.Length == 0 || rb.Length == 0) return rez;
            foreach (var pasus in Regex.Split((tekst ?? "").Replace("\r", ""), @"\n"))
            {
                var k = " " + Saobracaj.Common.Text.TekstUtil.Kljuc(pasus) + " ";
                if (!k.Contains(" " + ra) || !k.Contains(" " + rb)) continue;
                var p = RecPrijema.Match(pasus);
                if (!p.Success) continue;
                foreach (Match d in Regex.Matches(pasus.Substring(p.Index), @"(?<!\d)(\d{1,2})[./](\d{1,2})(?:[./](\d{4}|\d{2}(?!\d|:)))?(?!\d)"))
                {
                    int dan = int.Parse(d.Groups[1].Value), mes = int.Parse(d.Groups[2].Value);
                    if (dan < 1 || dan > 31 || mes < 1 || mes > 12) continue;
                    var god = d.Groups[3].Success ? int.Parse(d.Groups[3].Value) : 0;
                    var moguce = (god > 0 ? new[] { god < 100 ? 2000 + god : god } : new[] { mail.Year - 1, mail.Year, mail.Year + 1 })
                        .Where(g => g > 1 && g < 9999 && dan <= DateTime.DaysInMonth(g, mes)).Select(g => new DateTime(g, mes, dan)).ToList();
                    if (moguce.Count > 0) rez.Add(moguce.OrderBy(x => Math.Abs((x - mail.Date).TotalDays)).First());
                }
            }
            return rez.Distinct().ToList();
        }

        private int? PosaoIzNajaveZaVoz(ListPosla glavni, int smer, MailZaUpis m, IshodUpisa ishod, int kolaVoza = 0, decimal? brutoVozaT = null)
        {
            najaveZaPripajanje = null;
            if (kolaVoza <= 0) kolaVoza = glavni.BrojKola;
            if (!PosaoIzNajave) return null;
            var st2 = glavni.P.V.TryGetValue("Stanica2ID", out var s2) ? s2 as int? : null;
            var tranzit = glavni.P.VrstaLista == "TRANZIT";
            if (!st2.HasValue && !tranzit) return null;
            var kand = new List<(int id, string voz, int? kola)>();
            // v3.8.0 (B3): razlog zbog kog najava iste Stanica2 nije kandidat – napomena kada nijedna ne prođe (dijagnoza N27)
            var odbijene = new List<string>();
            var prijemi = DatumiPrijema(Obrada.TekstPosiljaoca("", Radionica.IzvlacenjeDogadjaja.BezCitata(m.Telo)), m.Primljeno, NazivStanice(smer == 2 ? glavni.Otpravna : glavni.Uputna), NazivStanice(smer == 2 ? glavni.Uputna : glavni.Otpravna));
            foreach (var idS in Kolona("SELECT ID FROM planiranje.tmpJobs WHERE StanjeGrupe" + smer + " = '" + StanjeNajavljeno + "' AND (" + UslovCekaDokumentaciju("Napomena") + " OR " + UslovRucniKljuc + ")" + Iz()))
            {
                var j = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", int.Parse(idS));
                int? I(string k) => j.TryGetValue(k, out var v) && v is int x ? x : (int?)null;
                var rucni = RucnoUnet(j.TryGetValue("Napomena", out var nap0) ? nap0 as string : null) || RucniKljuc(j.TryGetValue("KljucPosiljke", out var klj0) ? klj0 : null);
                // v3.8.2 (APP1): ručno unet posao može biti bez otpravne / uputne – tada odlučuju granice
                int? Granica(string k) => glavni.P.V.TryGetValue(k, out var gv) ? gv as int? : null;
                bool GranicaRazlicita(string k) => I(k).HasValue && Granica(k).HasValue && GlavnaStanica(I(k)) != GlavnaStanica(Granica(k));
                if (tranzit && rucni)
                {
                    if (!string.Equals(j.TryGetValue("VrstaPosla", out var vp0) ? vp0 as string : null, "TRANZIT", StringComparison.Ordinal)) continue;
                    if (I("OtpravnaID").HasValue && I("OtpravnaID") != glavni.Otpravna || I("UputnaID").HasValue && I("UputnaID") != glavni.Uputna || GranicaRazlicita("Stanica1ID") || GranicaRazlicita("Stanica3ID"))
                    { odbijene.Add(idS + ": ručno unet tranzit druge relacije"); continue; }
                }
                // v3.8.4 (C2): najava do granice (bez Stanice2) – list iste otpravne i iste ulazne granice, i kada je odredište u tranzitu
                else if (smer == 1 && !I("Stanica2ID").HasValue && !I("UputnaID").HasValue)
                {
                    if (!I("OtpravnaID").HasValue || !I("Stanica1ID").HasValue || GlavnaStanica(I("OtpravnaID")) != GlavnaStanica(glavni.Otpravna) || GlavnaStanica(I("Stanica1ID")) != GlavnaStanica(Granica("Stanica1ID"))) continue;
                }
                else if (tranzit) { if (I("OtpravnaID") != glavni.Otpravna || I("UputnaID") != glavni.Uputna) continue; }
                else
                {
                    if (GlavnaStanica(I("Stanica2ID")) != GlavnaStanica(st2)) continue;
                    var druga = smer == 2 ? glavni.Uputna : glavni.Otpravna; var drugaJ = smer == 2 ? I("UputnaID") : I("OtpravnaID");
                    if (druga.HasValue && drugaJ.HasValue && druga != drugaJ) { odbijene.Add(idS + ": druga stanica " + drugaJ + " ≠ " + druga); continue; }
                    if (rucni && !(druga.HasValue && drugaJ.HasValue) && GranicaRazlicita(smer == 2 ? "Stanica3ID" : "Stanica1ID")) { odbijene.Add(idS + ": ručno unet posao druge granice"); continue; }
                }
                var voz = VozIzReference(j.TryGetValue("Referenca", out var rf) ? rf as string : null);
                if (voz.Length > 0 && glavni.P.BrojVoza.Length > 0 && !IstiVoz(voz, glavni.P.BrojVoza)) { odbijene.Add(idS + ": voz " + voz + " ≠ " + glavni.P.BrojVoza); continue; }
                var eta = j.TryGetValue("ETA" + smer, out var e) && e is DateTime ed ? ed : (DateTime?)null;
                // v3.8.0 (B3, N27 u ponovnoj obradi): vreme najave = prijem njenog dokumenta (tmpDokument.Primljeno), ne vreme upisa reda (Kreirano je u
                // ponovnoj obradi vreme obrade – 3870 ↔ najave 3867 bez ETA sa satom ostale bez kandidata); Kreirano samo kada posao nema dokument
                var kr = Skalar("SELECT MIN(Primljeno) FROM planiranje.tmpDokument WHERE JobID = @j", "@j", int.Parse(idS)) is DateTime pd ? pd
                    : (rucni ? null : DatumIzKljuca(j.TryGetValue("KljucPosiljke", out var klj1) ? klj1 as string : null)) ?? (j.TryGetValue("Kreirano", out var k0) && k0 is DateTime kd ? kd : m.Primljeno);   // v3.8.4: najava iz teksta maila bez priloga – datum najave iz ključa
                var dana = rucni && !eta.HasValue ? RucniPosaoDana : 3;
                // v3.8.3 (B13, UID 5163 → 9439: „CUV za prazan voz … Pančevo, prijem na Šidu 30.12./16:00h“ poslat 25.12., najava ETA 30.12.): dan najave se poredi sa danom
                // prijema iz teksta; datum maila samo kada tekst nema prijem te relacije
                if (eta.HasValue && prijemi.Any(x => Math.Abs((x - eta.Value.Date).TotalDays) <= 1)) { }
                else if (Math.Abs(((eta ?? kr) - m.Primljeno).TotalDays) > dana) { odbijene.Add(idS + ": datum " + (eta ?? kr).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + " > " + dana + " dana"); continue; }
                kand.Add((int.Parse(idS), voz, I("BrojKola" + smer)));
            }
            if (kand.Count == 0 && odbijene.Count > 0) ishod.Napomene.Add("tovarni list " + glavni.Oznaka + ": najave iste stanice nisu kandidati (" + string.Join("; ", odbijene.Take(5)) + ")");
            if (kand.Count == 0) return null;
            if (kand.Count > 1)
            {
                var isti = glavni.P.BrojVoza.Length > 0 ? kand.Where(k => k.voz.Length > 0).ToList() : new List<(int, string, int?)>();
                if (isti.Count != 1)
                {
                    // v3.5.0 (A4.7, N27 – 6704 ↔ 6313 + 6703): jedna najava ili zbir najava sa istim brojem kola i bruto ±2 % (posao lista ostaje, zbir se pripaja)
                    var kn = kand.Select(k => new KandidatZbiraNajava { Id = k.id, Kola = k.kola, BrutoT = Skalar("SELECT Bruto" + smer + " FROM planiranje.tmpJobs WHERE ID = @j", "@j", k.id) is decimal bt ? bt : (decimal?)null }).ToList();
                    var (jedna, zbir, opisN) = NajaveZaList(kn, kolaVoza, brutoVozaT);
                    if (jedna.HasValue) { kand = kand.Where(k => k.id == jedna.Value).ToList(); ishod.Napomene.Add("tovarni list " + glavni.Oznaka + ": " + opisN + " (v3.5.0 A4.7)"); goto izabrana; }
                    if (zbir != null) { najaveZaPripajanje = zbir; ishod.Napomene.Add("tovarni list " + glavni.Oznaka + ": " + opisN + " – najave se pripajaju poslu lista (v3.5.0 A4.7)"); return null; }
                    ishod.Interno.Add("Tovarni list " + glavni.Oznaka + " – " + opisN + "; kandidati iz najave: " + string.Join(", ", kn.Select(k => k.Id + " (" + k.Kola + " kola, " + T(k.BrutoT) + ")")) + " (v3.5.0 A4.7).");
                    ishod.Interno.Add("Tovarni list " + glavni.Oznaka + " – više poslova iz najave odgovara (" + string.Join(", ", kand.Select(k => k.id)) + "); otvoren nov posao – moguć duplikat posla iz najave.");
                    return null;
                }
                kand = isti;
            }
            izabrana:
            var (id, _, kola) = kand[0];
            var rucniPosao = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", id) is var jr && jr != null && (RucnoUnet(jr.TryGetValue("Napomena", out var nr) ? nr as string : null) || RucniKljuc(jr.TryGetValue("KljucPosiljke", out var kr0) ? kr0 : null));
            if (rucniPosao && RazlikeRucnog(jr, glavni.P.V, smer) is var raz && raz.Count > 0)
                ishod.Interno.Add("Posao " + id + " (ručno unet) – dokument " + glavni.Oznaka + " se razlikuje od unetog: " + string.Join("; ", raz.Select(x => x.kolona + " " + VrednostZaRazliku(x.kolona, x.staro) + " → " + VrednostZaRazliku(x.kolona, x.novo))) + " – važi dokument (v3.8.2 APP1).");
            Istorija(id, null, "StanjeGrupe" + smer, StanjeNajavljeno, "STIGLA", glavni.DokId, "DOGADJAJ", PodaciPosla.Skrati((rucniPosao ? "ručni unos" : "NAJAVA") + " → dokument " + glavni.Oznaka + " (UID " + m.Uid + ")", 400));
            if (kola.HasValue && kolaVoza > 0 && Math.Abs(kola.Value - kolaVoza) > Math.Max(1, 0.1 * kola.Value))
                ishod.Interno.Add("Posao " + id + (rucniPosao ? " (ručno unet)" : " iz najave") + " dopunjen dokumentom " + glavni.Oznaka + " – broj kola: najava " + kola + ", dokument " + kolaVoza + " (razlika > 10 %) – proveriti.");
            return id;
        }

        /// <summary>v3.8.2 (APP1): polja ručno unetog posla koja dokument menja (oba popunjena i različita; polja drugog pravca se ne porede). Čista funkcija.</summary>
        internal static List<(string kolona, object staro, object novo)> RazlikeRucnog(IDictionary<string, object> posao, IDictionary<string, object> dokument, int smer)
        {
            var rez = new List<(string, object, object)>();
            foreach (var k in Saobracaj.Common.TmpJobsUpiti.RucneKolone(true, false, false, true).Where(k => k != "Napomena" && k != "Status"))
            {
                if (k.EndsWith((3 - smer).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal) || k.StartsWith("UtovarnoMesto" + (3 - smer), StringComparison.Ordinal)) continue;
                if (!posao.TryGetValue(k, out var a) || a == null || a is DBNull || !dokument.TryGetValue(k, out var b) || b == null || b is DBNull) continue;
                if (a is decimal da && b is decimal db && Math.Abs(da - db) < 0.0005m) continue;
                if (Saobracaj.Common.TmpJobsForma.Promenjeno(a, b)) rez.Add((k, a, b));
            }
            return rez;
        }
    }
}
