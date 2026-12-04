using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.3.4 (B): jedna strana para – dolazak (grupa 1) ili odlazak (grupa 2), bilo da je to voz iz tekućeg maila ili posao iz baze.
    /// </summary>
    internal sealed class StranaPara
    {
        public int? Id;
        /// <summary>1 = dolazak, 2 = odlazak.</summary>
        public int Grupa;
        public List<string> Kola = new List<string>();
        /// <summary>Broj kola grupe (iz lista ili posla) kada brojevi kola nisu poznati.</summary>
        public int BrojKola;
        /// <summary>Dolazak: primalac (r4 / CIT 7 Box 4); odlazak: pošiljalac (r1).</summary>
        public int? Partner;
        public string Ponuda = "";
        /// <summary>ID najave iz naslova („ID 313“) – isti ID je jak znak, različit je neutralan.</summary>
        public HashSet<string> Ids = new HashSet<string>();
        /// <summary>Ključevi oznake voza (<see cref="UpisUBazu.KljuceviPara(string)"/>).</summary>
        public HashSet<string> Oznake = new HashSet<string>();
        /// <summary>Brojevi voza sa oznakom prazan/pun („279E“, „288F“) ili bez nje („269“).</summary>
        public HashSet<string> Vozovi = new HashSet<string>();
        /// <summary>Odlazak: r15 „Vlak br. 281 / 30 vagona“ – natovaren voz je nastao od praznog voza tog broja (broj, broj kola).</summary>
        public List<(string broj, int kola)> VlakR15 = new List<(string, int)>();
        /// <summary>Datum dokumenta grupe (dolazak: najkasniji, odlazak: najraniji).</summary>
        public DateTime? Datum;
        /// <summary>v3.3.4 (B3): dolazak „NNNE“ za koji već postoji posao sa odlaskom „NNNF“ – povratak praznih (sledeći obrt); null = nije.</summary>
        public string PovratakVoza;
    }

    /// <summary>v3.3.4 (B): ocena para – znaci i sukobi po istim pravilima u oba prolaza (za vreme upisa i posle upisa maila).</summary>
    internal sealed class OcenaPara
    {
        public List<string> Znaci = new List<string>();
        public List<string> Sukobi = new List<string>();
        /// <summary>„isti“, „deljenje“, „razliciti“, „nepoznato“ (<see cref="UpisUBazu.OdlukaPoKolima"/>).</summary>
        public string OdlukaKola = "nepoznato";
        public double Udeo = -1;
        public string OpisKola = "";
        /// <summary>Jak znak: ista kola, oznaka voza, ID najave ili r15 „Vlak br. X / N vagona“.</summary>
        public bool Jak;
        public bool Spoji => Sukobi.Count == 0 && Znaci.Count > 0 && OdlukaKola != "deljenje" && OdlukaKola != "razliciti";
    }

    internal sealed partial class UpisUBazu
    {
        /// <summary>
        /// v3.3.4 (B1–B4, odluke korisnika 1.12.): jedna funkcija ocene para dolazak + odlazak oko iste Stanice2 (Stanicu2 proverava pozivalac).
        /// Znaci: kola ≥ 80 %, primalac dolaska = pošiljalac odlaska, ista ponuda, isti ID najave, ista oznaka voza, r15 odlaska „Vlak br. X / N vagona“
        /// (broj praznog voza = voz dolaska, ili N = broj kola dolaska), ista prepiska (samo za vreme upisa).
        /// Sukobi: kola pretežno različita ili delimično ista (deljenje); različita oznaka imenovanog voza (Coal 16 / Coal 17) – brojevi vozova sa E/F
        /// i ID najave nisu oznaka za sukob; povratak istog voza (dolazak „279E“ posle odlaska „279F“); dolazak istih kola posle odlaska (sledeći obrt –
        /// kod šatlova ista kola nisu dovoljna); r15 odlaska kaže N vagona, a dolazak ima drugi broj kola.
        /// Čista funkcija (bez baze) – koriste je ParGrupa (za vreme upisa) i ProveriParove (posle upisa maila, noćna provera).
        /// </summary>
        internal static OcenaPara OceniPar(StranaPara dol, StranaPara odl, bool istaPrepiska = false, Func<int, string> nazivPartnera = null)
        {
            var o = new OcenaPara();
            var kd = dol.Kola.Select(BrojKolaUic.Cifre).Where(x => x.Length > 0).Distinct().ToList();
            var ko = odl.Kola.Select(BrojKolaUic.Cifre).Where(x => x.Length > 0).Distinct().ToList();
            if (kd.Count > 0 && ko.Count > 0)
            {
                o.Udeo = UdeoIstihKola(kd, ko);
                var isti = (int)Math.Round(o.Udeo * Math.Min(kd.Count, ko.Count));
                o.OpisKola = isti + "/" + Math.Min(kd.Count, ko.Count) + " kola";
            }
            o.OdlukaKola = OdlukaPoKolima(kd.Count, ko.Count, Math.Max(0, o.Udeo));
            if (o.Udeo >= 0.8) { o.Znaci.Add(o.OpisKola); o.Jak = true; }
            if (dol.Partner.HasValue && dol.Partner == odl.Partner)
                o.Znaci.Add("primalac dolaska = pošiljalac odlaska (" + (nazivPartnera?.Invoke(dol.Partner.Value) ?? dol.Partner.Value.ToString(CultureInfo.InvariantCulture)) + ")");
            if (dol.Ponuda.Length > 0 && dol.Ponuda == odl.Ponuda) o.Znaci.Add("ponuda " + dol.Ponuda);
            // B1: isti ID najave je jak znak; različit ID je neutralan (dolazak i odlazak imaju svaki svoju najavu – NajavaID1 / NajavaID2)
            if (dol.Ids.Overlaps(odl.Ids)) { o.Znaci.Add("ID najave " + string.Join("/", dol.Ids.Intersect(odl.Ids))); o.Jak = true; }
            var zajednicki = dol.Oznake.Intersect(odl.Oznake).ToList();
            if (zajednicki.Count > 0) { o.Znaci.Add("oznaka voza " + zajednicki[0].Replace("|", "-").Replace("#", " ")); o.Jak = true; }
            if (istaPrepiska) o.Znaci.Add("ista prepiska");

            // B4: r15 odlaska „Vlak br. 281 / 30 vagona“ – natovaren voz je nastao od praznog voza tog broja
            var vozoviDol = new HashSet<string>(dol.Vozovi.Select(OsnovaVoza).Where(x => x.Length > 0));
            // v3.3.5 (B12): broj voza dolaska i iz oznake („Vlak 136“ → VOZ#136) kada brojevi vozova nisu izdvojeni
            foreach (var oz in dol.Oznake) if (oz.Split('#') is var dd && dd.Length == 2 && Regex.IsMatch(dd[1], @"^\d{2,5}[EF]?$")) vozoviDol.Add(OsnovaVoza(dd[1]));
            // v3.3.5 (B12, odluka korisnika 2.12. – CIM 166F r15 „Vlak br. 218 / 27 vagona“ spojen sa 275E samo zato što je N = 27): broj voza X PRESUĐUJE
            // (218 = ex218 / 218E), N samo potvrđuje; X različit od voza dolaska je SUKOB (osim ≥ 80 % istih kola uz redosled u vremenu u redu);
            // N bez poklapanja X nije znak (skoro svi šatlovi imaju 27 kola)
            var vremeURedu = !(dol.Datum.HasValue && odl.Datum.HasValue && dol.Datum.Value.Date > odl.Datum.Value.Date);
            foreach (var (broj, n) in odl.VlakR15)
            {
                if (vozoviDol.Contains(OsnovaVoza(broj))) { o.Znaci.Add("r15 odlaska: vlak br. " + broj + (n > 0 ? " / " + n + " vagona" : "") + " = voz dolaska"); o.Jak = true; }
                else if (vozoviDol.Count > 0 && !(o.Udeo >= 0.8 && vremeURedu))
                    o.Sukobi.Add("r15 odlaska: vlak br. " + broj + (n > 0 ? " / " + n + " vagona" : "") + " ≠ voz dolaska " + string.Join("/", dol.Vozovi) + " – natovaren voz je nastao od drugog praznog voza");
            }

            // B3 (šatl, 279E posle 279F): dolazak koji je povratak praznih posle već upisanog odlaska istog voza je početak sledećeg obrta – za par mu treba jak
            // znak (ista kola, r15, isti ID najave, ista oznaka); partner i prepiska nisu dovoljni (ista kola i isti partner stalno kruže)
            if (dol.PovratakVoza != null && !o.Jak)
                o.Sukobi.Add("dolazak " + dol.PovratakVoza + " je povratak praznih posle odlaska istog voza – za par je potreban jak znak (ista kola, r15, ID najave)");
            // B3: povratak istog voza – dolazak „279E“ (prazan) i odlazak „279F“ (pun) istog broja: prazan voz se vraća POSLE punog (sledeći obrt)
            foreach (var vd in dol.Vozovi)
                foreach (var vo in odl.Vozovi)
                    if (vd.EndsWith("E", StringComparison.Ordinal) && vo.EndsWith("F", StringComparison.Ordinal) && OsnovaVoza(vd) == OsnovaVoza(vo) && OsnovaVoza(vd).Length > 0)
                        o.Sukobi.Add("dolazak " + vd + " je povratak praznog voza posle odlaska " + vo + " – početak sledećeg obrta, ne grupa 1 tog posla");
            // B3 (odluka 1.12. u 12:50): dolazak istih kola koji stiže POSLE odlaska je početak sledećeg obrta
            if (o.Udeo >= 0.8 && dol.Datum.HasValue && odl.Datum.HasValue && dol.Datum.Value.Date > odl.Datum.Value.Date)
                o.Sukobi.Add("dolazak istih kola (" + dol.Datum.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + ") je posle odlaska (" + odl.Datum.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + ") – početak sledećeg obrta");

            // različita oznaka imenovanog voza (Coal 16 / Coal 17, HER-SAD 82 / HER-SAD 83) – brojevi vozova sa E/F (279E / 288F) se kod para menjaju,
            // pa nisu sukob; ID najave nije oznaka (KljuceviPara ga ne daje)
            if (zajednicki.Count == 0 && !o.Znaci.Any(z => z.StartsWith("r15", StringComparison.Ordinal)))
            {
                var od = dol.Oznake.Where(ImenovanaOznaka).ToList(); var oo = odl.Oznake.Where(ImenovanaOznaka).ToList();
                var slova = od.Select(x => x.Split('#')[0]).Intersect(oo.Select(x => x.Split('#')[0])).ToList();
                foreach (var s in slova)
                {
                    var bd = new HashSet<string>(od.Where(x => x.Split('#')[0] == s).Select(x => x.Split('#').Last()));
                    var bo = new HashSet<string>(oo.Where(x => x.Split('#')[0] == s).Select(x => x.Split('#').Last()));
                    if (bd.Count > 0 && bo.Count > 0 && !bd.Overlaps(bo)) { o.Sukobi.Add("različita oznaka voza (" + s.Replace("|", "-") + " " + string.Join("/", bd) + " ≠ " + string.Join("/", bo) + ")"); break; }
                }
            }
            if (o.OdlukaKola == "razliciti" && o.Znaci.Count > 0) o.Sukobi.Add("kola " + o.OpisKola + " – kola odlučuju (različiti poslovi)");
            return o;
        }

        /// <summary>v3.3.4 (B3): voz „NNNE“ iz zadatih brojeva za koji postoji drugi posao čija referenca je „NNNF“ (odlazak istog voza) – povratak praznih.</summary>
        private string PovratakVoza(IEnumerable<string> vozovi, int? osim)
        {
            foreach (var v in vozovi.Where(x => x.EndsWith("E", StringComparison.Ordinal)))
            {
                var f = OsnovaVoza(v) + "F";
                foreach (var r in Kolona("SELECT ISNULL(Referenca, '') FROM planiranje.tmpJobs WHERE Referenca LIKE @r AND ID <> @o" + Iz(), "@r", "%" + OsnovaVoza(v) + "F%", "@o", osim ?? -1))
                    if (VozoviIzTeksta(r).Contains(f)) return v;
            }
            return null;
        }

        /// <summary>Imenovana oznaka voza za sukob: slovni deo nije VOZ/REF i broj nema oznaku prazan/pun (E/F).</summary>
        private static bool ImenovanaOznaka(string k)
        {
            var d = k.Split('#');
            if (d.Length != 2) return false;
            if (d[0] == "VOZ" || d[0] == "REF") return false;
            return !Regex.IsMatch(d[1], @"^\d+[EF]$");
        }

        /// <summary>„279E“ → „279“, „0288F“ → „288“, „ex279“ → „279“.</summary>
        internal static string OsnovaVoza(string v)
        {
            var m = Regex.Match((v ?? "").ToUpperInvariant(), @"(\d{2,5})[EF]?$");
            return m.Success ? m.Groups[1].Value.TrimStart('0') : "";
        }

        /// <summary>
        /// v3.3.4 (B3): brojevi vozova iz reference i teksta („Train no: 279E“, „279F“, „288F“, „train no. 269“, „ex279“ – ex je voz iz kog su kola).
        /// </summary>
        internal static HashSet<string> VozoviIzTeksta(string tekst, bool saEx = false)
        {
            var t = Slicnost.Osnovno(tekst ?? "").ToUpperInvariant();
            var rez = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(t, @"(?<![0-9])(\d{2,4})\s?([EF])(?![A-Z0-9])")) rez.Add(m.Groups[1].Value.TrimStart('0') + m.Groups[2].Value);
            foreach (Match m in Regex.Matches(t, @"(?<![A-Z0-9])(?:TRAIN|ZUG|VOZ|VOZA|VLAK|TRENO)\s*(?:NO|NR|BR|BROJ|N)?[\s.:#°]*(\d{2,4})([EF])?(?![\dA-Z/])"))
                rez.Add(m.Groups[1].Value.TrimStart('0') + m.Groups[2].Value);
            if (saEx) foreach (Match m in Regex.Matches(t, @"(?<![A-Z0-9])EX\s?(\d{2,4})(?![\d])")) rez.Add(m.Groups[1].Value.TrimStart('0'));
            return rez;
        }

        /// <summary>
        /// v3.3.4 (B4): r15 „Maršrutni voz br. 288 … Vlak br. 281 / 30 vagona“, „Vlak 136 / 27 vagona“ – (broj praznog voza, broj kola).
        /// </summary>
        internal static List<(string broj, int kola)> VlakIzR15(string r15)
        {
            var rez = new List<(string, int)>();
            var t = (r15 ?? "").ToUpperInvariant();
            foreach (Match m in Regex.Matches(t, @"(?<![A-ZŠĐČĆŽ])(?:VLAK|VOZ|TRAIN|ZUG)\s*(?:BR|NO|NR|BROJ)?[\s.:#]*(\d{2,5})\s*[/,;-]?\s*(\d{1,3})\s*(?:VAGON|VAG|KOLA|WAG|WG)"))
                rez.Add((m.Groups[1].Value.TrimStart('0'), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)));
            return rez;
        }
    }
}
