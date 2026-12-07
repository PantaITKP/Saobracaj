using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.3.0 (C, rad 30.11.: pet parova umesto pet poslova): dolazak praznih (grupa 1) i utovar / odlazak (grupa 2) oko iste Stanice2 su jedan posao.
    /// Spajanje se proverava svaki put kada se posao promeni (nov posao, CIT 7, nov spisak) i jednom dnevno za sve otvorene poslove agenta sa jednom grupom.
    /// Uslovi: ista Stanica2 (i duplikat u OP_Stanice) i bar jedan znak – kola ≥ 80 %, primalac dolaska = pošiljalac odlaska, ista ponuda / ID najave /
    /// oznaka voza; bez suprotnog znaka (kola &lt; 20 %, ili 20–80 % – deljenje). Samo ista stanica → INTERNO „predlog para“. Datum dokumenata nije uslov.
    /// Posao sa NajavaID ili ručno menjanim poljima se ne briše – drugi se pripaja njemu; oba takva → nema spajanja, INTERNO.
    /// </summary>
    internal sealed partial class UpisUBazu
    {
        private static readonly string[] KoloneGrupeSpoj = { "NHM", "Bruto", "BrojKola", "Duzina", "Neto", "RIDBroj", "OMBroj", "SerijaKola", "Tara" };
        private static readonly string[] ZajednickeKolone = { "PlatilacID", "OrganizatorID", "TipPrevozaID", "BrojPonude", "Referenca", "PredajePartneruID", "ETD", "Status" };

        /// <summary>Kola posla (cifre): zapisi TL i aktivne teretnice.</summary>
        private List<string> KolaPosla(int jobId) =>
            ZapisiTl(jobId).Values.SelectMany(z => z.Kola)
                .Concat(Kolona("SELECT s.BrojKola FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND ISNULL(t.Zamenjena, 0) = 0", "@j", jobId))
                .Select(BrojKolaUic.Cifre).Where(x => x.Length == 12).Distinct().ToList();

        /// <summary>Glavna stanica (OP_Stanice.DuplikatOd) – duplikat i glavna stanica su ista Stanica2.</summary>
        private int? GlavnaStanica(int? id) => Cvor(id.HasValue && sif != null && sif.Duplikati.TryGetValue(id.Value, out var g) ? g : id);

        /// <summary>v3.3.5 (B10, odluka 2.12., R-L228): Bor (OP_Stanice 55) i Bor teretna (56) su isti čvor za Stanica2 i spajanje – upisuje se 56.</summary>
        internal const int BorStanica = 55, BorTeretna = 56;

        internal static int? Cvor(int? id) => id == BorStanica ? BorTeretna : id;

        /// <summary>v3.3.6 (K7b): „predlog para“ samo po istoj Stanica2, bez ijednog znaka – isključen (false); true = ponašanje do 3.3.5.</summary>
        internal static bool PrikaziPredlogeBezZnaka = false;

        private sealed class PosaoZaPar
        {
            public int Id; public int Grupa; public int? St2; public string Ponuda = ""; public string Ref = ""; public bool Najava; public bool Rucno;
            public int? Primalac1; public int? Posiljalac2; public HashSet<string> Ids = new HashSet<string>(); public HashSet<string> Oznake = new HashSet<string>();
            public List<string> Kola = new List<string>();
            /// <summary>v3.3.4 (B): broj kola grupe, brojevi vozova (E/F), r15 odlaska, datum dokumenata grupe.</summary>
            public int BrojKola; public HashSet<string> Vozovi = new HashSet<string>(); public List<(string broj, int kola)> VlakR15 = new List<(string broj, int kola)>();
            public DateTime? Datum;
        }

        private PosaoZaPar CitajZaPar(int id)
        {
            var r = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", id);
            if (r == null || !r.ContainsKey("StanjeGrupe1")) return null;
            var s1 = r["StanjeGrupe1"] as string; var s2 = r["StanjeGrupe2"] as string;
            int g = s1 == "STIGLA" && s2 == "CEKA" ? 1 : s2 == "STIGLA" && s1 == "CEKA" ? 2 : 0;
            if (g == 0) return null;
            int? I(string k) => r.TryGetValue(k, out var v) && v is int i ? i : (int?)null;
            var p = new PosaoZaPar
            {
                Id = id, Grupa = g, St2 = GlavnaStanica(I("Stanica2ID")), Ponuda = Convert.ToString(r["BrojPonude"] is DBNull ? "" : r["BrojPonude"] ?? "").Trim(),
                Ref = r["Referenca"] as string ?? "", Najava = I("NajavaID1").HasValue || I("NajavaID2").HasValue,
                Primalac1 = I("PrimalacID1") ?? (g == 1 ? I("PredajePartneruID") : null), Posiljalac2 = I("PosiljalacID2"),
            };
            // partner i iz zapisa TL (bez kolona OP_928)
            var tl = ZapisiTl(id).Values.ToList();
            if (!p.Primalac1.HasValue) p.Primalac1 = tl.Where(z => z.GrupaPosla == 1).Select(z => z.Primalac).FirstOrDefault(x => x.HasValue);
            if (!p.Posiljalac2.HasValue) p.Posiljalac2 = tl.Where(z => z.GrupaPosla == 2).Select(z => z.Posiljalac).FirstOrDefault(x => x.HasValue);
            p.Rucno = Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsPolje WHERE JobID = @j AND RucnoIzmenjeno = 1", "@j", id) != null;
            var naslovi = Kolona("SELECT DISTINCT ISNULL(Naslov, '') FROM planiranje.tmpDokument WHERE JobID = @j", "@j", id);
            foreach (var n in naslovi) foreach (var x in IdIzNaslova(n)) p.Ids.Add(x);
            foreach (var x in new[] { p.Ref }.Concat(naslovi).Where(t => !string.IsNullOrWhiteSpace(t) && !Dosije.OpstiNaslov(Dosije.Naslov(t))).SelectMany(t => KljuceviPara(t))) p.Oznake.Add(x);
            p.Kola = KolaPosla(id);
            // v3.3.4 (B): podaci za ista pravila para u oba prolaza (OceniPar)
            var tlG = tl.Where(z => z.GrupaPosla == g).ToList();
            // broj kola grupe: kolona posla, inače zbir broja kola iz zapisa listova (spisak se upisuje posle listova istog maila)
            p.BrojKola = I("BrojKola" + g) ?? tlG.Sum(z => z.BrojKola);
            foreach (var x in VozoviIzTeksta(p.Ref)) p.Vozovi.Add(x);
            foreach (var z in tlG) foreach (var x in VozoviIzTeksta(z.Ref)) p.Vozovi.Add(x);
            foreach (var f in Kolona("SELECT DISTINCT ISNULL(ImeFajla, '') FROM planiranje.tmpDokument WHERE JobID = @j AND TipDokumenta IN ('CIM', 'CUV')", "@j", id))
                foreach (var x in VozoviIzTeksta(f)) p.Vozovi.Add(x);
            foreach (var z in tlG.Where(z => !string.IsNullOrEmpty(z.VlakR15)))
                foreach (var d in z.VlakR15.Split(';'))
                {
                    var dd = d.Split('/');
                    if (dd.Length == 2 && int.TryParse(dd[1], out var nk) && !p.VlakR15.Any(v => v.broj == dd[0])) p.VlakR15.Add((dd[0], nk));
                }
            var datumi = tlG.Select(z => DateTime.TryParseExact(z.Datum ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null).Where(d => d.HasValue).Select(d => d.Value).ToList();
            if (datumi.Count > 0) p.Datum = g == 1 ? datumi.Max() : datumi.Min();
            return p;
        }

        /// <summary>
        /// v3.3.0 (C1): za svaki od zadatih poslova (promenjen u ovom mailu ili noćna provera) traži par druge grupe i spaja. Vraća broj spajanja.
        /// </summary>
        internal int ProveriParove(IEnumerable<int> poslovi, IshodUpisa ishod, string povod)
        {
            if (!ImaKolonu("tmpJobs", "StanjeGrupe1")) return 0;
            var spojeno = 0;
            var obradjeni = new HashSet<int>();
            foreach (var a in poslovi.Distinct().OrderBy(x => x).ToList())
            {
                if (!obradjeni.Add(a)) continue;
                var pa = CitajZaPar(a);
                if (pa == null) continue;
                var potrebna = 3 - pa.Grupa;
                var kand = Kolona("SELECT ID FROM planiranje.tmpJobs WHERE StanjeGrupe" + potrebna + " = 'STIGLA' AND StanjeGrupe" + pa.Grupa + " = 'CEKA' AND ID <> @a" + Iz(), "@a", a)
                    .Select(int.Parse).ToList();
                var pogodci = new List<(PosaoZaPar b, string opis, bool kola)>();
                var predlozi = new List<string>();
                foreach (var bid in kand)
                {
                    var pb = CitajZaPar(bid);
                    if (pb == null || pb.Grupa != potrebna) continue;
                    if (!pa.St2.HasValue || pa.St2 != pb.St2) continue;
                    // v3.3.4 (B2): ista pravila (znaci i sukobi) kao za vreme upisa – OceniPar
                    var dol = pa.Grupa == 1 ? pa : pb; var odl = pa.Grupa == 1 ? pb : pa;
                    var oc = OceniPar(StranaIzPosla(dol), StranaIzPosla(odl), false, NazivPartnera);
                    var znaci = oc.Znaci;
                    var opisKola = oc.Udeo < 0 ? "" : " (kola " + oc.OpisKola + ")";
                    // suprotan znak: kola pretežno različita ili delimično ista (deljenje/spajanje)
                    if (oc.OdlukaKola == "razliciti" || oc.OdlukaKola == "deljenje")
                    {
                        if (znaci.Count > 0) ishod.Interno.Add("Par poslova " + a + " + " + bid + " nije spojen – " + string.Join(", ", znaci) + ", ali kola se ne slažu" + opisKola + " (Stanica2 " + MestoStanice(pa.St2) + ").");
                        continue;
                    }
                    if (oc.Sukobi.Count > 0)
                    {
                        if (znaci.Count > 0) ishod.Interno.Add("Par poslova " + a + " + " + bid + " nije spojen – " + string.Join(", ", znaci) + ", ali " + string.Join("; ", oc.Sukobi) + " (Stanica2 " + MestoStanice(pa.St2) + ").");
                        continue;
                    }
                    if (znaci.Count == 0) { predlozi.Add(bid.ToString()); continue; }
                    pogodci.Add((pb, string.Join(", ", znaci) + ", Stanica2 " + MestoStanice(pa.St2), oc.Jak));
                }
                if (pogodci.Count > 1 && pogodci.Count(x => x.kola) == 1) pogodci = pogodci.Where(x => x.kola).ToList();
                if (pogodci.Count > 1)
                {
                    ishod.Interno.Add("Posao " + a + ": više kandidata za par (" + string.Join("; ", pogodci.Select(x => x.b.Id + ": " + x.opis)) + ") – nije spojeno, proveriti.");
                    continue;
                }
                if (pogodci.Count == 0)
                {
                    // v3.3.6 (K7b, predlozi 3471 + 3490 Vrbas, 2295 + 2000/2023/3481/3491): par samo po istoj Stanica2, bez ijednog znaka (kola, partner, ponuda,
                    // ID, broj voza) nije predlog – ne broji se i ne ide u INTERNO (PrikaziPredlogeBezZnaka = true vraća ponašanje 3.3.5)
                    if (predlozi.Count > 0 && PrikaziPredlogeBezZnaka)
                    {
                        ishod.PredloziPara++;
                        ishod.Interno.Add("Predlog para " + a + " + " + string.Join(" / ", predlozi) + " – ista Stanica2 (" + MestoStanice(pa.St2) + "), bez drugog znaka (kola, partner, ponuda, ID, oznaka voza) – nije spojeno.");
                    }
                    continue;
                }
                var (b, opis, _) = pogodci[0];
                // koji ostaje: posao sa NajavaID ili ručno menjanim poljima; oba takva → nema spajanja
                var aZasticen = pa.Najava || pa.Rucno; var bZasticen = b.Najava || b.Rucno;
                if (aZasticen && bZasticen)
                {
                    ishod.Interno.Add("Par poslova " + a + " + " + b.Id + " (" + opis + ") – oba posla imaju najavu ili ručne izmene, nije spojeno; spojiti ručno.");
                    continue;
                }
                var ostaje = aZasticen ? pa : bZasticen ? b : (pa.Id < b.Id ? pa : b);
                var pripaja = ostaje == pa ? b : pa;
                SpojiPoslove(ostaje.Id, pripaja.Id, pripaja.Grupa, opis + " (" + povod + ")", ishod);
                obradjeni.Add(b.Id);
                spojeno++;
            }
            ishod.SpojenihParova += spojeno;
            return spojeno;
        }

        /// <summary>
        /// v3.3.2 (C3, posao 2292: grupa 1 Portogruaro → Sombor bez tare, grupa 2 tara 574,68): CUV-CUV (obe grupe prazna kola) sa istim kolima (≥ 80 %) –
        /// prazna tara grupe se uzima iz druge grupe, bruto = tara (neto 0), poreklo IZRACUNATO. Upisana vrednost se ne menja.
        /// </summary>
        private void TaraIzDrugeGrupe(int jobId, IshodUpisa ishod)
        {
            var stari = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", jobId);
            if (stari == null || !(stari.TryGetValue("VrstaPosla", out var vp) && vp as string == "CUV-CUV")) return;
            var tl = ZapisiTl(jobId).Values.ToList();
            var k1 = tl.Where(z => z.GrupaPosla == 1).SelectMany(z => z.Kola).Select(BrojKolaUic.Cifre).Distinct().ToList();
            var k2 = tl.Where(z => z.GrupaPosla == 2).SelectMany(z => z.Kola).Select(BrojKolaUic.Cifre).Distinct().ToList();
            foreach (var t in Kolona("SELECT ID FROM planiranje.tmpTeretnica WHERE JobID = @j AND ISNULL(Zamenjena, 0) = 0", "@j", jobId).Select(int.Parse))
            {
                var g = Skalar("SELECT Grupa FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", t);
                var kola = Kolona("SELECT BrojKola FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", t).Select(BrojKolaUic.Cifre).ToList();
                if (g is byte gb && gb == 1) k1 = k1.Concat(kola).Distinct().ToList(); else if (g is byte gb2 && gb2 == 2) k2 = k2.Concat(kola).Distinct().ToList();
            }
            if (k1.Count == 0 || k2.Count == 0 || UdeoIstihKola(k1, k2) < 0.8) return;
            decimal? D(string k) => stari.TryGetValue(k, out var v) && v != null && !(v is DBNull) ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : (decimal?)null;
            for (int g = 1; g <= 2; g++)
            {
                var drugi = 3 - g;
                if (D("Tara" + g) is decimal tg && tg > 0) continue;
                if (!(D("Tara" + drugi) is decimal td && td > 0)) continue;
                if ((D("Neto" + g) ?? 0) > 0) continue;
                var p = new PodaciPosla();
                var opis = "tara grupe " + drugi + " (ista prazna kola, " + (int)Math.Round(UdeoIstihKola(k1, k2) * 100) + " %)";
                p.Postavi("Tara" + g, td, opis, "izračunato", 90);
                var promene = new List<string> { "Tara" + g };
                if (!(D("Bruto" + g) is decimal bg && bg > 0)) { p.Postavi("Bruto" + g, td, "bruto = tara (prazna kola, neto 0)", "izračunato", 90); promene.Add("Bruto" + g); }
                PrimeniPromene(jobId, stari, p, promene, Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", jobId), null, RazlogIstorije("IZRACUNATO", "SPISAK_KOLA"), null);
                ishod.Napomene.Add("Posao " + jobId + ", grupa " + g + ": " + opis + " – Tara" + g + " = " + td.ToString("0.###", CultureInfo.InvariantCulture) + " t (izračunato)");
            }
        }

        private string NazivPartnera(int id) => sif?.Partneri.FirstOrDefault(p => p.PaSifra == id) is PartnerZapis z ? id + " " + z.PaNaziv : id.ToString();

        /// <summary>
        /// v3.3.0 (C3), v3.3.1 (A, B3): pravilo spajanja – koje kolone posla koji ostaje (<paramref name="k"/>) dobijaju vrednost pripojene grupe
        /// <paramref name="g"/> posla <paramref name="d"/>. Kolone grupe i strane grupe (grupa 1: otpravna, Stanica1, PreuzimaOd; grupa 2: uputna, Stanica3,
        /// PredajeOperateru) iz pripojenog posla kada nisu prazne; pošiljalac/primalac grupe; zajedničke kolone samo kada su prazne; ručne kolone se ne
        /// diraju, osim ručne uputne (otpravne) jednake Stanici2 (A1–A3). Ista pravila mora da ima i SQL spajanje (Ispravka_poslova_*.sql) – test V331.
        /// Čista funkcija (bez baze) – koristi je i suva provera SQL skripti.
        /// </summary>
        internal static Dictionary<string, object> PlanSpajanja(IDictionary<string, object> k, IDictionary<string, object> d, int g, ISet<string> rucno,
            Func<string, object, string> opis, List<string> poruke, Dictionary<string, string> napomeneKolona)
        {
            bool Prazno(object v) => v == null || v is DBNull || (v is string s0 && s0.Length == 0);
            object V(IDictionary<string, object> r, string c) => r.TryGetValue(c, out var v) ? v : null;
            var ruc = new HashSet<string>(rucno ?? new HashSet<string>(), StringComparer.OrdinalIgnoreCase);
            var kolone = new List<string>();
            kolone.AddRange(KoloneGrupeSpoj.Select(x => x + g).Where(k.ContainsKey));
            kolone.AddRange(g == 1 ? new[] { "OtpravnaID", "Stanica1ID", "PreuzimaOdID" } : new[] { "UputnaID", "Stanica3ID", "PredajeOperateruID" });
            if (k.ContainsKey("PosiljalacID" + g)) kolone.AddRange(new[] { "PosiljalacID" + g, "PrimalacID" + g });
            // v3.3.1 (A1–A3): strana pripojene grupe (grupa 2: uputna, grupa 1: otpravna) zamenjuje ručnu vrednost samo kada je ona jednaka Stanici2
            var stranaPara = g == 2 ? "UputnaID" : "OtpravnaID";
            if (ruc.Contains(stranaPara) && V(d, stranaPara) is int dSi && !(V(k, stranaPara) is int kSi && kSi == dSi))
            {
                if (UpisUBazu.RucnaStranaSmePar(stranaPara, V(k, stranaPara), V(k, "Stanica2ID")))
                {
                    ruc.Remove(stranaPara);
                    var t = UpisUBazu.PorukaRucnaStranaPara(stranaPara, opis(stranaPara, V(k, stranaPara)), opis(stranaPara, dSi));
                    napomeneKolona?.Add(stranaPara, t);
                    poruke?.Add(t);
                }
                else poruke?.Add(stranaPara + " je ručno " + opis(stranaPara, V(k, stranaPara)) + " i ostaje; predlog: " + (g == 2 ? "uputna odlaska " : "otpravna dolaska ") + opis(stranaPara, dSi));
            }
            var postavi = new Dictionary<string, object>();
            foreach (var c in kolone.Where(c => d.ContainsKey(c) && !ruc.Contains(c)))
                if (!Prazno(d[c])) postavi[c] = d[c];
            foreach (var c in ZajednickeKolone.Where(c => k.ContainsKey(c) && d.ContainsKey(c) && !ruc.Contains(c)))
                if (Prazno(k[c]) && !Prazno(d[c])) postavi[c] = d[c];
            if (k.ContainsKey("KPTovarniList") && V(d, "KPTovarniList") is bool kpd && kpd && !(V(k, "KPTovarniList") is bool kpk && kpk)) postavi["KPTovarniList"] = true;
            if (V(d, "ImaGreske") is bool gd && gd && !(V(k, "ImaGreske") is bool gk && gk)) postavi["ImaGreske"] = true;
            // v3.3.6 (O): ručna napomena korisnika grupe prelazi sa grupom; obe napomene iste grupe → spojen tekst sa oznakom izvora + INTERNO
            var nk = "NapomenaKorisnika" + g;
            if (k.ContainsKey(nk) && V(d, nk) is string nd && nd.Trim().Length > 0)
            {
                var nkk = V(k, nk) as string;
                if (string.IsNullOrWhiteSpace(nkk)) postavi[nk] = nd;
                else if (nkk.Trim() != nd.Trim())
                {
                    var izDrop = V(d, "ID") is object idd ? Convert.ToString(idd, System.Globalization.CultureInfo.InvariantCulture) : "?";
                    var spojeno = nkk.TrimEnd() + "\n[iz posla " + izDrop + "] " + nd.Trim();
                    postavi[nk] = spojeno.Length > 1000 ? spojeno.Substring(0, 1000) : spojeno;
                    poruke?.Add("obe grupe " + g + " imaju napomenu korisnika – spojen tekst (iz posla " + izDrop + "); proveriti");
                }
            }
            postavi["StanjeGrupe" + g] = "STIGLA";
            return postavi;
        }

        /// <summary>
        /// v3.3.0 (C3): posao <paramref name="drop"/> (samo grupa <paramref name="g"/>) se pripaja poslu <paramref name="keep"/>: kolone grupe, kolone strane
        /// te grupe (grupa 1: otpravna, Stanica1, PreuzimaOd; grupa 2: uputna, Stanica3, PredajeOperateru), pošiljalac i primalac grupe; zajedničke kolone samo
        /// kada su prazne. Zapisi TL, poreklo, teretnice, dokumenti, događaji i istorija prelaze na posao koji ostaje; drugi posao se briše (DELETE).
        /// Ručno izmenjena polja posla koji ostaje se ne diraju.
        /// </summary>
        private void SpojiPoslove(int keep, int drop, int g, string opis, IshodUpisa ishod)
        {
            var k = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", keep);
            var d = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", drop);
            var rucno = new HashSet<string>(Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", keep), StringComparer.OrdinalIgnoreCase);
            var napomeneKolona = new Dictionary<string, string>();
            var poruke = new List<string>();
            var postavi = PlanSpajanja(k, d, g, rucno, VrednostZaRazliku, poruke, napomeneKolona);
            foreach (var t in poruke) ishod.Interno.Add("Posao " + keep + " – " + t + ".");
            // zapisi TL i poreklo prelaze na posao koji ostaje (poreklo kolona koje se upisuju zamenjuje staro)
            foreach (var c in postavi.Keys.ToList())
                Izvrsi("DELETE FROM planiranje.tmpJobsPolje WHERE JobID = @k AND TeretnicaID IS NULL AND Kolona = @c; UPDATE planiranje.tmpJobsPolje SET JobID = @k WHERE JobID = @d AND TeretnicaID IS NULL AND Kolona = @c",
                    "@k", keep, "@d", drop, "@c", c);
            Izvrsi("UPDATE planiranje.tmpJobsPolje SET JobID = @k WHERE JobID = @d AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%' AND Kolona NOT IN (SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @k AND TeretnicaID IS NULL)",
                "@k", keep, "@d", drop);
            // vrsta posla iz zapisa TL obe grupe; grupa samo sa spiskom: CUV (prazna) / CIM
            var grupe = Grupe(ZapisiTl(keep).Values);
            var (vrsta, _, _) = VrstaPosla(grupe);
            if (vrsta == "NEPOTPUN")
            {
                string Obr(int gi)
                {
                    if (grupe[gi - 1].Count > 0) return grupe[gi - 1].Any(z => string.Equals(z.Obrazac, "CIM", StringComparison.OrdinalIgnoreCase)) ? "CIM" : grupe[gi - 1].All(z => z.Prazna) ? "CUV" : "CIM";
                    var prazna = Skalar("SELECT CASE WHEN EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID IN (@k, @d) AND t.Grupa = @g AND ISNULL(s.VRNP, '') NOT LIKE '992%') THEN 0 ELSE 1 END",
                        "@k", keep, "@d", drop, "@g", (byte)gi) is int pz && pz == 1;
                    return prazna ? "CUV" : "CIM";
                }
                vrsta = Obr(1) + "-" + Obr(2);
            }
            postavi["VrstaPosla"] = vrsta;
            var set = string.Join(", ", postavi.Keys.Select((c, i) => c + " = @p" + i));
            var arg = new List<object> { "@id", keep };
            var ii = 0; foreach (var c in postavi.Keys) { arg.Add("@p" + ii++); arg.Add(postavi[c] ?? DBNull.Value); }
            Izvrsi("UPDATE planiranje.tmpJobs SET " + set + ", Izmenjeno = SYSDATETIME(), Izmenio = @kor WHERE ID = @id", arg.Concat(new object[] { "@kor", Korisnik }).ToArray());
            var najave = NajavePosla(keep);
            foreach (var c in postavi.Keys.Where(x => x != "StanjeGrupe" + g && x != "VrstaPosla"))
            {
                // v3.3.6 (M, tačka 4): spajanje para menja grupu koja je već u najavi – oznaka „posle najave“
                var pn = c.StartsWith("NapomenaKorisnika", StringComparison.Ordinal) ? null : NajavaZaKolonu(c, najave);
                if (pn != null) ZabeleziPosleNajave(keep, pn.Value.grupe, c + " " + VrednostZaRazliku(c, k.TryGetValue(c, out var s0) ? s0 : null) + " → " + VrednostZaRazliku(c, postavi[c]) + " (spajanje sa poslom " + drop + ")");
                Istorija(keep, null, c, Tekst(k.TryGetValue(c, out var st) ? st : null), Tekst(postavi[c]), null, "PAR_GRUPA",
                    PodaciPosla.Skrati("iz posla " + drop + " (grupa " + g + ")" + (napomeneKolona.TryGetValue(c, out var nk) ? ": " + nk : "") + (pn != null ? "; " + pn.Value.napomena : ""), 400));
            }
            // teretnice, dokumenti, događaji, istorija
            Izvrsi("UPDATE planiranje.tmpTeretnica SET JobID = @k WHERE JobID = @d", "@k", keep, "@d", drop);
            Izvrsi("UPDATE planiranje.tmpDokument SET JobID = @k WHERE JobID = @d", "@k", keep, "@d", drop);
            if (Skalar("SELECT OBJECT_ID(N'planiranje.tmpJobsDogadjaj', N'U')") != null) Izvrsi("UPDATE planiranje.tmpJobsDogadjaj SET JobID = @k WHERE JobID = @d", "@k", keep, "@d", drop);
            Izvrsi("UPDATE planiranje.tmpJobsIstorija SET JobID = @k WHERE JobID = @d", "@k", keep, "@d", drop);
            Izvrsi("DELETE FROM planiranje.tmpJobsPolje WHERE JobID = @d; DELETE FROM planiranje.tmpJobs WHERE ID = @d", "@d", drop);
            var nap = NapomenaRedovi(k["Napomena"] as string, new[] { "Spojen sa poslom " + drop + " (grupa " + g + "): " + opis });
            if (nap != null) Izvrsi("UPDATE planiranje.tmpJobs SET Napomena = @n WHERE ID = @id", "@n", nap, "@id", keep);
            Istorija(keep, null, null, null, null, null, "PAR_GRUPA", PodaciPosla.Skrati("posao " + drop + " (grupa " + g + ") pripojen poslu " + keep + ": " + opis + "; posao " + drop + " je obrisan", 400));
            noviPosloviMaila.Remove(drop); grupaDokumenata.Remove(drop);
            ishod.Interno.Add("Posao " + drop + " (grupa " + g + ") pripojen poslu " + keep + " – " + opis + "; posao " + drop + " je obrisan.");
            ishod.Promene.Add("posao " + keep + ": spojen sa poslom " + drop + " (grupa " + g + ")");
            ishod.IzmenjenihPoslova++;
        }

        /// <summary>
        /// v3.3.0 (C1): noćna provera – svi otvoreni poslovi (ovog izvora) koji imaju samo jednu grupu; jedna transakcija. Vraća ishod (spajanja, predlozi).
        /// </summary>
        public IshodUpisa ProveriSveParove()
        {
            var ishod = new IshodUpisa();
            ishodUpisa = ishod;
            c = Otvori(konekcija);
            try
            {
                if (sif == null) Sifarnici = Sifarnici.Ucitaj(c, log, null, Prefiks);
                tx = c.BeginTransaction(IsolationLevel.ReadCommitted);
                Izvrsi("SET CONTEXT_INFO " + KontekstIzvora(Izvor));
                Iz(); ImaZamenjena(); TaraDozvoljavaNull(); ImaKolonu("tmpJobs", "StanjeGrupe1"); ImaKolonu("tmpJobs", "PosiljalacID1");
                try
                {
                    var ids = Kolona("SELECT ID FROM planiranje.tmpJobs WHERE ((StanjeGrupe1 = 'STIGLA' AND StanjeGrupe2 = 'CEKA') OR (StanjeGrupe2 = 'STIGLA' AND StanjeGrupe1 = 'CEKA'))" + Iz())
                        .Select(int.Parse).ToList();
                    ProveriParove(ids, ishod, "noćna provera");
                    tx.Commit();
                }
                catch { try { tx.Rollback(); } catch { } throw; }
            }
            finally { tx?.Dispose(); c.Dispose(); tx = null; c = null; }
            return ishod;
        }
    }
}
