using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Common.Text;

namespace Saobracaj.Agent.CimProvera.Pravila
{
    /// <summary>v3.8.4 (B3): jedna RID roba voza – par UN + NHM.</summary>
    internal sealed class SdsRoba
    {
        public string Un { get; set; } = "";
        /// <summary>NHM, prvih 6 cifara; prazno = nije siguran.</summary>
        public string Nhm { get; set; } = "";
        public string Naziv { get; set; } = "";
        public int Kola { get; set; }
        /// <summary>Oznake listova sa kojih je roba (redni broj lista u mailu).</summary>
        public List<string> Listovi { get; set; } = new List<string>();
        public List<string> Fajlovi { get; set; } = new List<string>();
        /// <summary>Zašto roba ne ide pošiljaocu (nesiguran UN/NHM, samo sa spiska…); prazno = sigurna.</summary>
        public string Nesigurno { get; set; } = "";
        /// <summary>Fajl SDS-a koji pokriva robu; prazno = nedostaje.</summary>
        public string Sds { get; set; } = "";
        /// <summary>Zahtev za ovu robu je već poslat pošiljaocu (oznaka maila).</summary>
        public string Trazen { get; set; } = "";
        public string Par => Un + "|" + Nhm;
        public string Opis() => (Naziv.Length > 0 ? Naziv + ", " : "") + "UN " + Un + (Nhm.Length > 0 ? ", NHM " + Nhm : "");
    }

    /// <summary>v3.8.4 (B6): SDS primljen u nekom mailu.</summary>
    internal sealed class SdsZapis
    {
        public string Mail { get; set; } = "";
        public DateTime Vreme { get; set; }
        public string Fajl { get; set; } = "";
        public SdsPodaci Sds { get; set; } = new SdsPodaci();
    }

    /// <summary>v3.8.4 (B): RID voz i njegovi SDS-ovi – stanje\sds.json.</summary>
    internal sealed class SdsVoz
    {
        public string Mail { get; set; } = "";
        public DateTime Vreme { get; set; }
        public DateTime Poslednji { get; set; }
        public string Posiljalac { get; set; } = "";
        public string Relacija { get; set; } = "";
        public string Dosije { get; set; } = "";
        public List<string> Nit { get; set; } = new List<string>();
        public List<string> Kola { get; set; } = new List<string>();
        public List<string> R62 { get; set; } = new List<string>();
        public List<string> Vozovi { get; set; } = new List<string>();
        public List<SdsRoba> Roba { get; set; } = new List<SdsRoba>();
        public List<SdsZapis> Sds { get; set; } = new List<SdsZapis>();
        public int Stiglo => Roba.Count(x => x.Sds.Length > 0);
        public bool Potpun => Roba.Count > 0 && Stiglo == Roba.Count;
        public string Stanje() => Stiglo + " od " + Roba.Count;
    }

    internal sealed class SdsStanje
    {
        public const string Ime = "sds.json";
        public const int DanaVoza = 14, DanaCuvanja = 60;
        public List<SdsVoz> Vozovi { get; set; } = new List<SdsVoz>();
        [Newtonsoft.Json.JsonIgnore] private string putanja;

        public static SdsStanje Ucitaj(string folder)
        {
            var p = Path.Combine(folder ?? ".", Ime);
            SdsStanje s = null;
            try { if (File.Exists(p)) s = Json.Iz<SdsStanje>(File.ReadAllText(p, Encoding.UTF8)); } catch (Exception) { s = null; }
            s = s ?? new SdsStanje(); s.putanja = p;
            return s;
        }

        public void Sacuvaj()
        {
            if (string.IsNullOrEmpty(putanja)) return;
            var granica = Vozovi.Select(v => v.Poslednji).DefaultIfEmpty(DateTime.MinValue).Max();   // ponovna obrada arhive: starost prema najnovijem mailu, ne prema satu
            if (granica > DateTime.MinValue.AddDays(DanaCuvanja)) Vozovi.RemoveAll(v => v.Poslednji < granica.AddDays(-DanaCuvanja));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(putanja)));
            var tmp = putanja + ".tmp";
            File.WriteAllText(tmp, Json.U(this), Encoding.UTF8);
            if (File.Exists(putanja)) File.Replace(tmp, putanja, null); else File.Move(tmp, putanja);
        }
    }

    /// <summary>
    /// v3.8.4 (B, odluka korisnika 28.12.): za svaku RID robu voza (UN + NHM) potreban je jedan bezbednosni list. Traži se u mailu, niti i dosijeu; nedostaje →
    /// SDS-NEDOSTAJE (jedan red po robi, jednom po vozu). Prazna neočišćena cisterna se ne traži – važi SDS dolaska.
    /// </summary>
    internal static class SdsProvera
    {
        public const string Pravilo = "SDS-NEDOSTAJE", Info = "SDS-INFO";
        internal const string SamoIzOm = "RID poznat samo iz zahteva za OM broj";

        /// <summary>Ishod provere jednog maila – voz za stanje i poruke za INTERNO kada mail nema tovarni list.</summary>
        internal sealed class Ishod
        {
            public SdsVoz Voz;
            /// <summary>SDS-ovi ovog maila (bez onih iz dosijea).</summary>
            public List<SdsZapis> Novi = new List<SdsZapis>();
            public List<string> Interno = new List<string>();
            /// <summary>Roba koju ovaj izveštaj traži od pošiljaoca – „Trazen“ se upisuje tek kada je izveštaj poslat.</summary>
            public List<SdsRoba> Zahtevi = new List<SdsRoba>();
        }

        private static string Cifre(string s) => Regex.Replace(s ?? "", @"\D", "");
        private static string Nhm6(string s) { var c = Cifre(s); return c.Length >= 6 ? c.Substring(0, 6) : c.Length == 4 ? c : ""; }
        /// <summary>Isti NHM: jednak, prazan ili skraćen („2901“ i „290122“, UID ponude Brazi – propilen se brojao dvaput).</summary>
        private static bool IstiNhm(string a, string b) => a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal);
        private static bool PrazanNhm(string n) => n.StartsWith("9921", StringComparison.Ordinal) || n.StartsWith("9922", StringComparison.Ordinal);

        /// <summary>Naziv robe uz UN broj iz r21: „80, UN 1824 Nátrium-hidroxid oldat, 8, II“ → „Nátrium-hidroxid oldat“.</summary>
        internal static string NazivUz(string tekst, string un)
        {
            foreach (Match m in Regex.Matches(tekst ?? "", @"(?<!\d)" + un + @"(?!\d)[\s,.:;\-–/]*(?<n>\p{L}[^\r\n;,]{2,80})"))
            {
                var n = Regex.Replace(m.Groups["n"].Value, @"\s{2,}.*$|\s+(?:\d{4,}|\d[.,]?\d?\s*$).*$|\s*\b(?:class|klasa|klasse|kl)\b.*$", "", RegexOptions.IgnoreCase).Trim(' ', '-', '(', '.', ':');
                if (n.Count(char.IsLetter) >= 4) return n;
            }
            return "";
        }

        /// <summary>RID roba jednog tovarnog lista (r21, r23, r24); <paramref name="prazna"/> = prazna neočišćena kola (poslednji teret). Bez UN broja u r21 („Siehe Wagenliste“)
        /// roba je sa spiska kola iz istog PDF-a (<paramref name="spisak"/>, UID 4025).</summary>
        internal static List<SdsRoba> RobaLista(CimList c, out bool prazna, IEnumerable<SpisakKola> spisak = null)
        {
            prazna = false;
            var rez = new List<SdsRoba>();
            if (c == null) return rez;
            var t21 = (c.R21?.Tekst ?? "") + "\n" + (c.R21?.OpisRobe ?? "") + "\n" + (c.R18?.Tekst ?? "");
            var oznacen = c.R23?.Popunjena ?? false;
            var nalazi = RidPrepoznavac.Prepoznaj(t21 + "\n" + (c.R23?.Tekst ?? ""), oznacen);
            var un = (c.R21?.UnBrojevi ?? new List<string>()).Concat(nalazi.Select(x => x.Un)).Where(x => Regex.IsMatch(x ?? "", @"^\d{4}$")).Distinct().ToList();
            var redoviSpiska = un.Count > 0 ? "" : string.Join("\n", (spisak ?? new SpisakKola[0]).Select(s => s.RidTekst).Where(s => !string.IsNullOrEmpty(s)).Distinct());
            if (redoviSpiska.Length > 0)
            {
                t21 += "\n" + redoviSpiska;
                nalazi = RidPrepoznavac.Prepoznaj(t21, true);
                un = nalazi.Select(x => x.Un).Where(x => Regex.IsMatch(x ?? "", @"^\d{4}$")).Distinct().ToList();
            }
            if (un.Count == 0) return rez;
            prazna = Obrada.ListPraznihKola(c) || Regex.IsMatch(TekstUtil.Kljuc(t21), @"\b(?:letzte[rsn]? lad|last (?:cargo|product|load|content)|ungereinigt|uncleaned|ultimo carico|non bonificat|posl\w*dnji (?:teret|tovar)|neocis|leer\b|empty\b|prazn)");
            var nhmTekst = (c.R24?.Tekst ?? "") + " | " + string.Join(" | ", (c.R24?.Stavke ?? new List<SifraTekst>()).Select(x => x.Sifra));
            var nhm = (c.R24?.Stavke ?? new List<SifraTekst>()).Select(x => Nhm6(x.Sifra)).Concat(Regex.Matches(nhmTekst, @"(?<!\d)\d{4}(?:\s?\d{2})?(?:\s?\d{2,4})?(?!\d)").Cast<Match>().Select(m => Nhm6(m.Value)))
                .Where(x => x.Length > 0 && !PrazanNhm(x)).Distinct().ToList();
            nhm = nhm.Where(x => !(x.Length == 4 && nhm.Any(y => y.Length == 6 && y.StartsWith(x, StringComparison.Ordinal)))).ToList();
            if (redoviSpiska.Length > 0 && nhm.Count == 0) nhm = spisak.SelectMany(s => s.Kola).Select(k => Nhm6(k.Nhm)).Where(x => x.Length > 0 && !PrazanNhm(x)).Distinct().ToList();
            var kola = Baza.PosaoIzDokumenata.KolaIzLista(c).Count;
            if (kola == 0 && redoviSpiska.Length > 0) kola = spisak.SelectMany(s => s.Kola).Select(k => Cifre(k.Broj)).Distinct().Count();
            bool Slabo(Rubrika r, string broj) => r != null && r.Pouzdanost > 0 && r.Pouzdanost < 0.80 && !(c.ApiRubrike?.Contains(broj) ?? false);
            for (int i = 0; i < un.Count; i++)
            {
                var u = un[i];
                // par NHM: jedna šifra važi za sve; isti broj šifara i UN brojeva – istim redom; inače nije sigurno koja je čija
                var n = nhm.Count == 1 ? nhm[0] : nhm.Count == un.Count ? nhm[i] : "";
                var red = new SdsRoba { Un = u, Nhm = n, Naziv = NazivUz(t21, u), Kola = un.Count == 1 ? kola : 0 };
                if (n.Length == 0) red.Nesigurno = nhm.Count == 0 ? "NHM nije pročitan" : "nije sigurno koji NHM pripada UN broju";
                else if (Slabo(c.R21, "21")) red.Nesigurno = "r21 nesigurno pročitana sa skena";
                else if (Slabo(c.R24, "24")) red.Nesigurno = "r24 nesigurno pročitana sa skena";
                else if (!nalazi.Any(x => x.Un == u && x.SaRecjuUn) && !oznacen) red.Nesigurno = "UN broj nije naveden uz oznaku UN, a r23 nije označena";
                rez.Add(red);
            }
            return rez;
        }

        /// <summary>UN brojevi koji su poznati samo sa spiska kola ili obrasca za OM (bez lista koji ih nosi) – samo INTERNO. Kola iz OM obrasca samo uz neto masu opasne robe (0 ili prazno = prazna neočišćena kola, UID 1227 i 1591).</summary>
        internal static List<SdsRoba> RobaSaSpiska(IEnumerable<Dokument> dokumenti, ICollection<string> saListova)
        {
            var rez = new List<SdsRoba>();
            foreach (var d in dokumenti)
            {
                // v3.8.5 (A1, UID 5742 UN 1007 / list UN 1077): kada postoji tovarni list, za SDS važi UN sa lista, a ne iz zahteva za OM
                if (d.Om != null && saListova.Count > 0) continue;
                foreach (var (kun, nhm, praz) in d.Spisak.SelectMany(s => s.Kola).Select(k => (k.KemlerUn, k.Nhm, k.Prazna)).Concat(d.Om != null ? d.Om.Kola.Select(k => (k.Rid, "", !(k.NetoT > 0))) : new (string, string, bool)[0]))
                {
                    if (string.IsNullOrWhiteSpace(kun) || praz || PrazanNhm(Nhm6(nhm))) continue;
                    var u = RidPrepoznavac.Prepoznaj(kun, true).Select(x => x.Un).FirstOrDefault();
                    if (u == null || saListova.Contains(u)) continue;
                    var post = rez.FirstOrDefault(x => x.Un == u && IstiNhm(x.Nhm, Nhm6(nhm)));
                    if (post == null) rez.Add(post = new SdsRoba { Un = u, Nhm = Nhm6(nhm), Nesigurno = d.Om != null ? SamoIzOm : "RID poznat samo sa spiska kola", Fajlovi = { d.Fajl ?? "" } });
                    if (post.Nhm.Length < Nhm6(nhm).Length) post.Nhm = Nhm6(nhm);
                    post.Kola++;
                }
            }
            return rez;
        }

        /// <summary>
        /// Raspodela SDS-ova po robi (B5): UN mora biti isti; za dve robe istog UN-a (različit NHM) potrebna su dva različita SDS-a, a naziv proizvoda bira kome pripada.
        /// Nesigurno pročitan SDS ne pokriva robu. Čista funkcija – menja samo <see cref="SdsRoba.Sds"/>.
        /// </summary>
        internal static void Raspodeli(List<SdsRoba> roba, IEnumerable<SdsZapis> sds)
        {
            var svi = sds.Where(x => x.Sds.Siguran).GroupBy(x => x.Sds.Un + "|" + TekstUtil.Kljuc(x.Sds.Proizvod) + "|" + TekstUtil.Kljuc(x.Sds.Dobavljac)).Select(g => g.OrderByDescending(x => x.Sds.Revizija, StringComparer.Ordinal).First()).ToList();
            foreach (var g in roba.GroupBy(x => x.Un))
            {
                var slobodni = svi.Where(x => x.Sds.Un == g.Key).ToList();
                foreach (var r in g) r.Sds = "";
                foreach (var r in g.OrderByDescending(r => slobodni.Any(s => IstiProizvod(r.Naziv, s.Sds.Proizvod))))
                {
                    var s = slobodni.FirstOrDefault(x => IstiProizvod(r.Naziv, x.Sds.Proizvod)) ?? slobodni.FirstOrDefault();
                    if (s == null) break;
                    r.Sds = s.Fajl.Length > 0 ? s.Fajl : "SDS"; slobodni.Remove(s);
                }
            }
        }

        internal static bool IstiProizvod(string roba, string proizvod)
        {
            var a = TekstUtil.Kljuc(roba).Split(' ').Where(x => x.Length >= 5).ToList();
            var b = TekstUtil.Kljuc(proizvod).Split(' ').Where(x => x.Length >= 5 && x != "solution").ToList();
            return b.Any(x => a.Any(y => y.StartsWith(x.Substring(0, Math.Min(6, x.Length)), StringComparison.Ordinal)));
        }

        /// <summary>Raniji zapis istog voza (najviše 14 dana): ista r62, bar polovina istih kola, ista nit, isti dosije ili isti broj voza i pošiljalac.</summary>
        internal static SdsVoz NadjiVoz(SdsStanje st, SdsVoz v) =>
            st?.Vozovi.Where(x => x.Roba.Count > 0 && Math.Abs((v.Vreme - x.Poslednji).TotalDays) <= SdsStanje.DanaVoza)
                .Select(x => (x, z: v.R62.Intersect(x.R62).Any() ? 5
                                    // pregled koda 3.8.4: ista kola uz drugu r62 posle više od 2 dana, bez istog broja voza i niti = sledeća vožnja istih cisterni (SDS se traži ponovo)
                                    : v.R62.Count > 0 && x.R62.Count > 0 && !v.Vozovi.Intersect(x.Vozovi).Any() && !v.Nit.Intersect(x.Nit).Any() && Math.Abs((v.Vreme - x.Poslednji).TotalDays) > 2 ? 0
                                    : v.Kola.Count > 0 && x.Kola.Count > 0 && v.Kola.Intersect(x.Kola).Count() * 2 >= Math.Min(v.Kola.Count, x.Kola.Count) ? 4
                                    : v.Kola.Count > 0 && x.Kola.Count > 0 && v.R62.Count > 0 && x.R62.Count > 0 && !v.Vozovi.Intersect(x.Vozovi).Any() ? 0   // druga kola i druga r62 bez istog broja voza
                                    : v.Nit.Intersect(x.Nit).Any() ? 3 : v.Dosije.Length > 0 && v.Dosije == x.Dosije ? 2
                                    : v.Vozovi.Intersect(x.Vozovi).Any() && Domen(v.Posiljalac) == Domen(x.Posiljalac) ? 1 : 0))
                .Where(x => x.z > 0).OrderByDescending(x => x.z).ThenByDescending(x => x.x.Poslednji).Select(x => x.x).FirstOrDefault();

        private static string Domen(string a) { var i = (a ?? "").LastIndexOf('@'); return i < 0 ? "" : a.Substring(i + 1).Trim().ToLowerInvariant(); }

        internal static string Zahtev(PravilaSkup p, SdsRoba r, bool en)
        {
            string t = null;
            if (p != null && p.PoId.TryGetValue(Pravilo, out var def)) t = (string)def.Json[en ? "message_en" : "message"];
            t = t ?? (en ? "The safety data sheet (SDS) for {name}, UN {un}, NHM {nhm} has not been provided. Please send it." : "Za robu {name}, UN {un}, NHM {nhm} nije dostavljen bezbednosni list (SDS). Molimo da ga pošaljete.");
            return t.Replace("{name}", r.Naziv.Length > 0 ? r.Naziv : en ? "the goods" : "iz rubrike 21").Replace("{un}", r.Un).Replace("{nhm}", r.Nhm);
        }

        /// <summary>
        /// Provera jednog maila. Nalaze dodaje u izveštaj (r.Listovi), a vraća voz za stanje. <paramref name="st"/> = stanje ranijih mailova (null = bez istorije).
        /// </summary>
        public static Ishod Proveri(RezultatProvere r, PravilaSkup p, SdsStanje st, MailZaDosije mail, string dosije, bool en)
        {
            var ish = new Ishod();
            var vreme = mail?.Vreme ?? DateTime.Now;
            var sviDok = r.Dokumenti ?? new List<Dokument>();
            var sds = sviDok.Where(d => d.Tip == TipDokumenta.Sds && d.Sds != null).Select(d => new SdsZapis { Mail = d.IzDosijea ? d.IzMaila : mail?.Oznaka ?? "", Vreme = vreme, Fajl = Path.GetFileName((d.Fajl ?? "").Split('/').Last()), Sds = d.Sds }).ToList();
            ish.Novi = sviDok.Where(d => d.Tip == TipDokumenta.Sds && d.Sds != null && !d.IzDosijea).Select(d => sds.First(x => ReferenceEquals(x.Sds, d.Sds))).ToList();
            foreach (var x in ish.Novi.Where(x => !x.Sds.Siguran)) ish.Interno.Add("SDS „" + x.Fajl + "“ nije sigurno pročitan (" + x.Sds.Opis() + ") – proveriti ručno.");

            var v = new SdsVoz { Mail = mail?.Oznaka ?? "", Vreme = vreme, Poslednji = vreme, Posiljalac = mail?.Posiljalac ?? "", Dosije = dosije ?? "" };
            if (mail != null)
            {
                v.Nit = new[] { mail.MessageId }.Concat(mail.Prethodni).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim('<', '>', ' ')).Distinct().ToList();
                v.Vozovi = Dosije.Vozovi(new[] { mail.Naslov }.Concat(sviDok.Where(d => !d.IzDosijea).Select(d => Path.GetFileNameWithoutExtension(d.Fajl ?? ""))).ToArray()).ToList();
            }

            var punaKola = new List<string>(); var prazneUn = new List<(string un, RezultatLista l)>();
            var poListu = new Dictionary<SdsRoba, List<RezultatLista>>();
            var listovi = r.Listovi.Where(l => l.Cim != null && string.IsNullOrEmpty(l.Cim.NeprepoznatObrazac) && !l.NijeKp && !l.Cit18).ToList();
            var kolaRobe = new Dictionary<SdsRoba, HashSet<string>>();   // ista kola na zamenjenom i novom listu (UID 4025: 22 = 15 + 7) broje se jednom
            foreach (var l in listovi)
            {
                var njegov = l.Dokument == null ? new List<SpisakKola>() : sviDok.Where(d => !d.IzDosijea && d.Tip == TipDokumenta.SpisakKola && d.Fajl == l.Dokument.Fajl && !string.IsNullOrEmpty(d.Fajl)).SelectMany(d => d.Spisak).ToList();
                if (listovi.Count(x => x.Dokument?.Fajl == l.Dokument?.Fajl) > 1) njegov.Clear();   // više listova u istom PDF-u: ne zna se čiji je spisak
                var roba = RobaLista(l.Cim, out var prazna, njegov);
                var kola = Baza.PosaoIzDokumenata.KolaIzLista(l.Cim).Select(Cifre).Where(x => x.Length == 12).ToList();
                if (kola.Count == 0) kola = njegov.SelectMany(s => s.Kola).Select(k => Cifre(k.Broj)).Where(x => x.Length == 12).Distinct().ToList();
                // CIT 23 je poseban prilog: uz jedan list u mailu kola su njegova (inače se zahtev za OM istih kola ne nalazi, UID 5723 i 5742)
                if (kola.Count == 0 && listovi.Count == 1) kola = sviDok.Where(d => !d.IzDosijea && d.Tip == TipDokumenta.SpisakKola).SelectMany(d => d.Spisak).SelectMany(s => s.Kola).Select(k => Cifre(k.Broj)).Where(x => x.Length == 12).Distinct().ToList();
                if (roba.Count == 0) continue;
                if (prazna) { prazneUn.AddRange(roba.Select(x => (x.Un, l))); v.Kola.AddRange(kola); continue; }
                punaKola.AddRange(kola); v.Kola.AddRange(kola);
                var r62 = Dosije.R62Cifre(l.Cim); if (r62.Length > 0) v.R62.Add(r62);
                if (v.Relacija.Length == 0) v.Relacija = (Motor.RubrikaLista(l.Cim, "16")?.Tekst ?? "").Split('\n')[0].Trim() + " – " + (Motor.RubrikaLista(l.Cim, "10")?.Tekst ?? "").Split('\n')[0].Trim();
                foreach (var x in roba)
                {
                    var post = v.Roba.FirstOrDefault(y => y.Par == x.Par);
                    if (post == null) { v.Roba.Add(post = x); poListu[post] = new List<RezultatLista>(); }
                    else { post.Kola += x.Kola; if (post.Naziv.Length == 0) post.Naziv = x.Naziv; if (x.Nesigurno.Length == 0) post.Nesigurno = ""; }
                    poListu[post].Add(l);
                    if (!kolaRobe.TryGetValue(post, out var hk)) kolaRobe[post] = hk = new HashSet<string>();
                    if (roba.Count == 1 && kola.Count == x.Kola) hk.UnionWith(kola); else hk.Add("*");
                    if (!post.Fajlovi.Contains(l.Dokument?.Fajl ?? "")) post.Fajlovi.Add(l.Dokument?.Fajl ?? "");
                }
            }
            foreach (var x in kolaRobe.Where(x => !x.Value.Contains("*") && x.Value.Count > 0)) x.Key.Kola = x.Value.Count;
            v.Kola.AddRange(sviDok.Where(d => !d.IzDosijea && d.Om != null).SelectMany(d => d.Om.Kola).Select(k => Cifre(k.Broj)).Where(x => x.Length == 12));   // v3.8.5 (A1): zahtev za OM se vezuje za voz istih kola
            v.Kola = v.Kola.Distinct().ToList(); v.R62 = v.R62.Distinct().ToList();
            // isti UN: par bez NHM-a ili sa skraćenim NHM-om uz par istog UN-a sa punim NHM-om je ista roba
            foreach (var x in v.Roba.Where(x => x.Nhm.Length < 6).ToList())
                if (v.Roba.FirstOrDefault(y => y.Un == x.Un && y.Nhm.Length > x.Nhm.Length && IstiNhm(x.Nhm, y.Nhm)) is SdsRoba y0) { y0.Kola += x.Kola; poListu[y0].AddRange(poListu[x]); v.Roba.Remove(x); }
            var spisak = prazneUn.Count > 0 && v.Roba.Count == 0 ? new List<SdsRoba>() : RobaSaSpiska(sviDok.Where(d => !d.IzDosijea && (d.Tip == TipDokumenta.SpisakKola || d.Om != null)), new HashSet<string>(v.Roba.Select(x => x.Un).Concat(prazneUn.Select(x => x.un))));

            var raniji = NadjiVoz(st, v);
            // roba koju ovaj mail zna samo sa spiska, a raniji mail istog voza je ima sa lista – nije nova
            if (raniji != null) spisak.RemoveAll(x => raniji.Roba.Any(y => y.Un == x.Un) || x.Nesigurno == SamoIzOm && raniji.Roba.Any(y => y.Nesigurno != SamoIzOm));
            v.Roba.AddRange(spisak);

            if (v.Roba.Count == 0 && raniji == null)
            {
                foreach (var g in prazneUn.GroupBy(x => x.un))
                {
                    // B4: prazna neočišćena cisterna – važi SDS dolaska; bez punog dolaska istih kola u sistemu samo INTERNO
                    var dolazak = st?.Vozovi.FirstOrDefault(x => x.Roba.Any(y => y.Un == g.Key) && x.Poslednji <= vreme && x.Kola.Intersect(v.Kola).Any());
                    Dodaj(g.First().l, dolazak != null ? "Prazna neočišćena kola (poslednji teret UN " + g.Key + "): SDS se ne traži – važi SDS dolaska (" + dolazak.Mail + ", " + dolazak.Stanje() + ")."
                                                       : "Prazna neočišćena kola (poslednji teret UN " + g.Key + "): SDS se ne traži, a pun dolazak istih kola nije nađen u sistemu – proveriti ručno.", "sds-prazna-" + g.Key);
                }
                if (ish.Novi.Count > 0) ish.Interno.Add("SDS primljen (" + string.Join("; ", ish.Novi.Select(x => x.Sds.Opis())) + "), a RID voz kome pripada nije nađen.");
                return ish;
            }

            // jedan voz u više mailova: roba i SDS-ovi se sabiraju
            var roba0 = (raniji?.Roba ?? new List<SdsRoba>()).Select(x => Json.Iz<SdsRoba>(Json.U(x))).ToList();   // kopija – stanje se menja tek u Zapamti
            // v3.8.5 (A1): list je stigao posle zahteva za OM – roba poznata samo iz zahteva više ne važi
            if (v.Roba.Any(x => poListu.ContainsKey(x))) roba0.RemoveAll(y => y.Nesigurno == SamoIzOm && !v.Roba.Any(x => x.Un == y.Un));
            var nove = new List<SdsRoba>();
            foreach (var x in v.Roba)
            {
                var post = roba0.FirstOrDefault(y => y.Par == x.Par) ?? roba0.FirstOrDefault(y => y.Un == x.Un && IstiNhm(x.Nhm, y.Nhm));
                if (post == null) { nove.Add(x); continue; }
                x.Trazen = post.Trazen; if (x.Naziv.Length == 0) x.Naziv = post.Naziv;
                if (x.Nhm.Length < post.Nhm.Length) x.Nhm = post.Nhm;
                if (post.Nesigurno.Length == 0 && x.Nesigurno.Length > 0) x.Nesigurno = "";
                x.Fajlovi = x.Fajlovi.Concat(post.Fajlovi).Distinct().ToList(); x.Kola = Math.Max(x.Kola, post.Kola);
            }
            var bilo = raniji?.Stiglo ?? 0; var biloRobe = roba0.Count;
            var saRanijim = v.Roba.Concat(roba0.Where(y => !v.Roba.Any(x => x.Un == y.Un && IstiNhm(x.Nhm, y.Nhm)))).ToList();
            var sviSds = (raniji?.Sds ?? new List<SdsZapis>()).Concat(sds).GroupBy(x => x.Fajl + "|" + x.Sds.Un + "|" + x.Sds.Verzija).Select(g => g.First()).ToList();
            Raspodeli(saRanijim, sviSds);
            ish.Voz = v;
            var ovde = v.Roba.ToList();
            v.Roba = saRanijim; v.Sds = sviSds;
            if (raniji != null)
            {
                v.Mail = raniji.Mail; v.Vreme = raniji.Vreme; v.Relacija = raniji.Relacija.Length > 0 ? raniji.Relacija : v.Relacija;
                if (raniji.Posiljalac.Length > 0) v.Posiljalac = raniji.Posiljalac;
                v.Nit = v.Nit.Union(raniji.Nit).ToList(); v.Kola = v.Kola.Union(raniji.Kola).ToList(); v.R62 = v.R62.Union(raniji.R62).ToList(); v.Vozovi = v.Vozovi.Union(raniji.Vozovi).ToList();
                if (v.Dosije.Length == 0) v.Dosije = raniji.Dosije;
            }

            // pogrešan UN (B5): SDS koji ne odgovara nijednoj robi
            var trebaUn = v.Roba.Select(x => x.Un).Distinct().ToList();
            var tudji = sviSds.Where(x => x.Sds.Un.Length > 0 && !trebaUn.Contains(x.Sds.Un)).ToList();
            foreach (var x in sviSds.Where(x => x.Sds.Siguran && trebaUn.Contains(x.Sds.Un)))
            {
                var uz = v.Roba.FirstOrDefault(y => y.Sds == x.Fajl && y.Un == x.Sds.Un);
                var pos = listovi.Select(l => l.Cim.R1?.Naziv ?? "").FirstOrDefault(n => n.Length > 0) ?? "";
                if (uz != null && ish.Novi.Contains(x) && x.Sds.Dobavljac.Length > 0 && pos.Length > 0 && !Cit7Provera.Slicno(TekstUtil.Kljuc(x.Sds.Dobavljac), TekstUtil.Kljuc(pos)))
                    ish.Interno.Add("SDS „" + x.Fajl + "“ (UN " + x.Sds.Un + "): dobavljač " + x.Sds.Dobavljac + " nije pošiljalac iz r1 (" + pos + ") – prihvaćen po UN broju.");
            }

            bool internoSve(RezultatLista l) => r.InterniPosiljalac || l.KpRezim || l.KpPrvi;
            foreach (var x in ovde.Where(x => x.Sds.Length == 0))
            {
                var l = poListu.TryGetValue(x, out var ll) ? ll.FirstOrDefault(y => !internoSve(y)) ?? ll.FirstOrDefault() : null;
                var stigli = tudji.Count > 0 ? (en ? " Received SDS is for " : " Priloženi SDS je za ") + string.Join(", ", tudji.Select(t => "UN " + t.Sds.Un).Distinct()) + (en ? "; UN " + x.Un + " is needed." : ", a potreban je za UN " + x.Un + ".") : "";
                if (l == null || x.Nesigurno.Length > 0 || internoSve(l) || x.Trazen.Length > 0)
                {
                    var zasto = x.Nesigurno.Length > 0 ? x.Nesigurno : l == null ? "" : internoSve(l) ? "tovarni list ili mail je od KP-a" : "već traženo od pošiljaoca (" + x.Trazen + ")";
                    var t = "SDS nedostaje: " + x.Opis() + (zasto.Length > 0 ? " – " + zasto + ", pošiljaocu se ne šalje" : "") + "." + (stigli.Length > 0 ? " Priloženi SDS je za " + string.Join(", ", tudji.Select(y => "UN " + y.Sds.Un).Distinct()) + "." : "");
                    if (l != null) Dodaj(l, t, "sds-" + x.Par); else ish.Interno.Add(t);
                    continue;
                }
                var poruka = Zahtev(p, x, en) + stigli;
                l.Nalazi.Add(new Nalaz { Pravilo = Pravilo, Rubrika = "–", Tezina = Tezina.Greska, TezinaPravila = Tezina.Greska, Tekst = poruka, Detalj = poruka, Uputstvo = poruka, Kljuc = "sds-" + x.Par,
                                         Primer = en ? "Safety Data Sheet (SDS), UN " + x.Un : "bezbednosni list (SDS), UN " + x.Un });
                ish.Zahtevi.Add(x);
            }
            var opis = v.Potpun ? "SDS kompletan: " + v.Stanje() + "." : "SDS: " + v.Stanje() + " – nedostaje " + string.Join("; ", v.Roba.Where(x => x.Sds.Length == 0).Select(x => x.Opis())) + ".";
            var promena = v.Stiglo != bilo || biloRobe != v.Roba.Count || ish.Novi.Count > 0;
            if (promena || ovde.Count > 0)
            {
                var lp = ovde.Select(x => poListu.TryGetValue(x, out var ll) ? ll.FirstOrDefault() : null).FirstOrDefault(x => x != null);
                if (lp != null) Dodaj(lp, opis, "sds-stanje"); else if (promena) ish.Interno.Add(opis + " (voz: " + v.Mail + (v.Relacija.Length > 0 ? ", " + v.Relacija : "") + ")");
            }
            // INTERNO poruke bez svog reda idu i u izveštaj, kada ga ima
            if (listovi.Count > 0) { foreach (var t in ish.Interno) Dodaj(listovi[0], t, "sds-int-" + t.GetHashCode()); ish.Interno.Clear(); }
            return ish;
        }

        private static void Dodaj(RezultatLista l, string t, string kljuc)
        {
            if (l.Nalazi.Any(x => x.Pravilo == Info && x.Tekst == t)) return;
            l.Nalazi.Add(new Nalaz { Pravilo = Info, Rubrika = "–", Tezina = Tezina.Info, TezinaPravila = Tezina.Info, Tekst = t, Detalj = t, Uputstvo = t, Kljuc = kljuc, SamoInterno = true, Primer = "–" });
        }

        /// <summary>Upis voza u stanje; <paramref name="poslato"/> = izveštaj sa zahtevom je otišao pošiljaocu (isti zahtev se više ne šalje).</summary>
        public static void Zapamti(SdsStanje st, Ishod ish, string oznaka, bool poslato)
        {
            if (st == null || ish?.Voz == null) return;
            if (poslato) foreach (var x in ish.Zahtevi) x.Trazen = oznaka;
            var raniji = NadjiVoz(st, ish.Voz);
            if (raniji != null) st.Vozovi.Remove(raniji);
            st.Vozovi.Add(ish.Voz);
            st.Sacuvaj();
        }

        /// <summary>Redovi dnevnog sažetka: RID vozovi (poslednjih <paramref name="dana"/> dana) bez potpunog SDS-a.</summary>
        public static List<string> Sazetak(SdsStanje st, DateTime sada, int dana = 3) =>
            (st?.Vozovi ?? new List<SdsVoz>()).Where(v => !v.Potpun && v.Roba.Count > 0 && v.Vreme >= sada.AddDays(-dana)).OrderBy(v => v.Vreme)
                .Select(v => v.Vreme.ToString("dd.MM. HH:mm") + " " + v.Mail + " " + v.Relacija + " (" + v.Posiljalac + "): SDS " + v.Stanje() + ", nedostaje " + string.Join("; ", v.Roba.Where(x => x.Sds.Length == 0).Select(x => x.Opis()))).ToList();
    }
}
