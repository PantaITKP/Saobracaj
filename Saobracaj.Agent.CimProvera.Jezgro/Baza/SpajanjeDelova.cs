using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.8.3 (B11, B3): dva posla koja su već u bazi, a jedan su voz iste grupe – spajanje je celo ili ga nema (tačka čuvanja u transakciji maila):
    /// teretnice u jednu, zbir masa, dokumenti, događaji i zapisi listova na poslu koji ostaje, drugi posao PRIPOJEN, istorija na oba.
    /// </summary>
    internal sealed partial class UpisUBazu
    {
        /// <summary>
        /// B10 (UID 5187): K-200 / KOL-65 (KP izveštaj teretnice) koji pokriva najmanje dva spiska različitih kola iz istog maila (delovi voza po tovarnim listovima) –
        /// [K-200, ostali spiskovi njegovih kola]; null kada takvog nema (K-200 uz jedan spisak pošiljke ne preuzima redosled, V332 B4). Čista funkcija.
        /// </summary>
        internal static List<Dokument> GrupaCelogVoza(IEnumerable<Dokument> spiskovi)
        {
            HashSet<string> K(Dokument d) => new HashSet<string>(d.Spisak[0].Kola.Select(k => BrojKolaUic.Cifre(k.Broj)).Where(x => x.Length == 12 && BrojKolaUic.KontrolnaIspravna(x)));
            var svi = (spiskovi ?? Enumerable.Empty<Dokument>()).Where(d => d.Spisak.Count > 0 && d.Izvor != IzvorR18 && PrioritetSpiska(d) < 5).Select(d => (d, k: K(d))).ToList();
            var kp = svi.Where(x => KpIzlazSpisak(x.d.Fajl) && x.k.Count >= 4).OrderByDescending(x => x.k.Count)
                .ThenBy(x => System.IO.Path.GetFileName(x.d.Fajl ?? "").StartsWith("K", StringComparison.OrdinalIgnoreCase) && (x.d.Fajl ?? "").Contains("200") ? 0 : 1).FirstOrDefault();
            if (kp.d == null) return null;
            var delovi = svi.Where(x => !KpIzlazSpisak(x.d.Fajl) && x.k.Count > 0 && x.k.Count < 0.8 * kp.k.Count && x.k.Count(kp.k.Contains) >= 0.8 * x.k.Count).ToList();
            var razliciti = new List<HashSet<string>>();
            foreach (var x in delovi.OrderByDescending(x => x.k.Count)) if (!razliciti.Any(r => r.Overlaps(x.k))) razliciti.Add(x.k);
            // spisak koji sam pokriva (skoro) ceo voz ostaje glavni izvor redosleda (CIT 23 / Excel pošiljke)
            if (razliciti.Count < 2 || svi.Any(x => !KpIzlazSpisak(x.d.Fajl) && x.k.Count >= 0.8 * kp.k.Count && x.k.Overlaps(kp.k))) return null;
            if (razliciti.Sum(r => r.Count(kp.k.Contains)) < 0.8 * kp.k.Count) return null;
            var rez = new List<Dokument> { kp.d };
            rez.AddRange(delovi.OrderBy(x => PrioritetSpiska(x.d)).ThenByDescending(x => x.k.Count).Select(x => x.d));
            rez.AddRange(svi.Where(x => x.d != kp.d && KpIzlazSpisak(x.d.Fajl) && x.k.Overlaps(kp.k)).Select(x => x.d));
            return rez;
        }

        /// <summary>
        /// R-L694 (UID 1631, Vt 0072): K-200 daje sastav i redosled, a mase ostaju sa CIT 23 / Excela dela voza (K-200 zaokružuje) – samo sa spiskova koji nisu slabiji
        /// izvor od K-200 (skenirani delovi ne menjaju mase). Čista funkcija nad spiskom K-200.
        /// </summary>
        internal static void MaseSaDelova(List<Dokument> celiVoz)
        {
            var bolji = celiVoz.Skip(1).Where(d => !KpIzlazSpisak(d.Fajl) && PrioritetSpiska(d) < 2).SelectMany(d => d.Spisak[0].Kola).ToList();
            foreach (var k in celiVoz[0].Spisak[0].Kola)
            {
                // prazna kola: dovoljna je tara; natovarena: tara i neto ili bruto – nikad mešanje masa dva izvora
                var z = bolji.FirstOrDefault(x => BrojKolaUic.Cifre(x.Broj) == BrojKolaUic.Cifre(k.Broj) && x.TaraKg > 0 && (x.NetoKg > 0 || x.BrutoKg > x.TaraKg || !(k.NetoKg > 0)));
                // Vt 0072: K-200 nema kolonu bruto, a sken dela je dopuni sa 10 kg razlike (2.062,290 t umesto 1.490,850 + 571,450 = 2.062,300) – bruto = neto + tara
                if (z == null) { if (k.NetoKg > 0 && k.TaraKg > 0 && (!(k.BrutoKg > 0) || Math.Abs(k.BrutoKg.Value - k.NetoKg.Value - k.TaraKg.Value) <= 50)) k.BrutoKg = k.NetoKg + k.TaraKg; continue; }
                k.TaraKg = z.TaraKg; k.NetoKg = z.NetoKg ?? (z.BrutoKg > z.TaraKg ? z.BrutoKg - z.TaraKg : k.NetoKg); k.BrutoKg = z.BrutoKg ?? z.TaraKg + (k.NetoKg ?? 0);
            }
        }

        /// <summary>
        /// R-L695 (UID 947): delovi voza nose različite oznake pošiljke KP (GG054 i GG056), a mail ima tovarni list samo za jednu – oznaka bez lista; inače null.
        /// </summary>
        internal static string OznakaBezLista(List<Dokument> celiVoz, IEnumerable<Dokument> dokumenti)
        {
            string O(Dokument d) => OznakaFajla(d.Fajl) is var o && o.slova != null ? o.slova + o.broj : null;
            var listovi = new HashSet<string>((dokumenti ?? Enumerable.Empty<Dokument>()).Where(d => d.Tip == TipDokumenta.Cim || d.Tip == TipDokumenta.Cuv).Select(O).Where(x => x != null));
            var delovi = celiVoz.Skip(1).Where(d => !KpIzlazSpisak(d.Fajl)).Select(O).Where(x => x != null).Distinct().ToList();
            return listovi.Count > 0 && delovi.Count > 1 ? delovi.FirstOrDefault(x => !listovi.Contains(x)) : null;
        }

        /// <summary>
        /// B10: teretnica grupe je sastavljena iz spiskova više tovarnih listova, a K-200 / KOL-65 navodi ista kola – redosled stavki po njemu (tim redom su u vozu).
        /// Teretnica iz jednog spiska (CIT 23) i ručno menjana teretnica se ne diraju. Vraća napomenu ili null.
        /// </summary>
        private string RedosledPoKpSpisku(int jobId, int tid, List<StavkaVrednosti> nove, Dokument d, int? dokId)
        {
            if (!KpIzlazSpisak(d?.Fajl)) return null;
            var g = Skalar("SELECT Grupa FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", tid) is byte gb ? gb : 0;
            if (g == 0 || ListovaGrupe(jobId, g) < 2) return null;
            if (RucnoIzmenjenaPoljaStavki(tid, jobId).Count > 0 || RucnoDodataKola(tid).Count > 0) return null;
            var stavke = new List<(int id, int rb, string kola, int dok)>();
            using (var cmd = Komanda("SELECT ID, RB, BrojKola, DokumentID FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t ORDER BY RB", "@t", tid))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) stavke.Add((Convert.ToInt32(r[0]), r.IsDBNull(1) ? 0 : Convert.ToInt32(r[1]), BrojKolaUic.Cifre(Convert.ToString(r[2])), r.IsDBNull(3) ? 0 : Convert.ToInt32(r[3])));
            if (stavke.Select(x => x.dok).Distinct().Count() < 2) return null;
            var red = NoviRedosled(stavke.Select(x => x.kola).ToList(), nove.Select(x => BrojKolaUic.Cifre(x.BrojKola)).ToList());
            if (red == null) return null;
            for (int i = 0; i < stavke.Count; i++)
                if (stavke[i].rb != red[i]) Izvrsi("UPDATE planiranje.tmpTeretnicaStavke SET RB = @rb WHERE ID = @id", "@rb", red[i], "@id", stavke[i].id);
            var ime = System.IO.Path.GetFileName(d.Fajl ?? "");
            Istorija(jobId, tid, "RB", null, null, dokId, "SPISAK_KOLA", "redosled kola po spisku celog voza „" + ime + "“ (v3.8.3 B10)");
            return "teretnica " + tid + ": redosled " + stavke.Count + " kola po spisku celog voza „" + ime + "“ (v3.8.3 B10)";
        }

        /// <summary>B10: novi RB stavki po spisku istih kola; null kada kola nisu ista ili je redosled već takav. Čista funkcija.</summary>
        internal static List<int> NoviRedosled(List<string> kola, List<string> spisak)
        {
            if (kola.Count < 2 || kola.Count != spisak.Count || spisak.Distinct().Count() != spisak.Count || kola.Except(spisak).Any() || kola.SequenceEqual(spisak)) return null;
            return kola.Select(k => spisak.IndexOf(k) + 1).ToList();
        }

        /// <summary>
        /// B1 (UID 5133 – prazan povratak GG061 Sindos → Sajószentpéter, a ista kola su još u teretnici natovarenog voza 3698 Sajószentpéter → Thriasio): posao suprotnog
        /// smera (ulazna i izlazna granica zamenjene, ili otpravna i uputna zamenjene) nije posao spiska iz ovog maila. Čista funkcija.
        /// </summary>
        internal static bool SuprotanSmerPoslova((int? o, int? u, int? s1, int? s3) a, (int? o, int? u, int? s1, int? s3) b) =>
            a.s1.HasValue && a.s3.HasValue && a.s1 != a.s3 && a.s1 == b.s3 && a.s3 == b.s1
            || a.o.HasValue && a.u.HasValue && a.o != a.u && a.o == b.u && a.u == b.o;

        private bool PosloviSuprotnogSmera(int a, int b)
        {
            (int?, int?, int?, int?) S(int id) { var r = Red("SELECT OtpravnaID, UputnaID, Stanica1ID, Stanica3ID FROM planiranje.tmpJobs WHERE ID = @j", "@j", id);
                return r.Count == 0 ? ((int?)null, (int?)null, (int?)null, (int?)null) : (r["OtpravnaID"] as int?, r["UputnaID"] as int?, r["Stanica1ID"] as int?, r["Stanica3ID"] as int?); }
            return SuprotanSmerPoslova(S(a), S(b));
        }

        /// <summary>Podaci posla za izbor glavnog posla (ručna izmena / najava).</summary>
        internal sealed class PosaoDela { public int Id; public bool Najava; public bool Rucno; }

        /// <summary>
        /// B11: koji posao ostaje – posao sa najavom, pa sa ručnim izmenama, pa stariji. Kada najavu ili ručne izmene imaju oba, spajanja nema (null + razlog).
        /// Čista funkcija.
        /// </summary>
        internal static (int? glavni, string razlog) GlavniPosaoDelova(PosaoDela a, PosaoDela b)
        {
            bool Z(PosaoDela x) => x.Najava || x.Rucno;
            if (Z(a) && Z(b)) return (null, "oba posla imaju " + (a.Najava && b.Najava ? "najavu" : "najavu ili ručne izmene"));
            if (Z(a) != Z(b)) return (Z(a) ? a.Id : b.Id, (Z(a) ? a : b).Najava ? "posao je u najavi" : "posao ima ručne izmene");
            return (Math.Min(a.Id, b.Id), "raniji posao");
        }

        /// <summary>B11: zbir mase dva dela voza; null kada jedan deo nema vrednost. Čista funkcija.</summary>
        internal static decimal? ZbirDelova(object a, object b) => a is decimal x && b is decimal y ? x + y : (decimal?)null;

        private PosaoDela UcitajPosaoDela(int id) => new PosaoDela
        {
            Id = id,
            Najava = NajavePosla(id) is var n && (n.n1.HasValue || n.n2.HasValue),
            Rucno = Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsPolje WHERE JobID = @j AND RucnoIzmenjeno = 1", "@j", id) != null
                    || Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsIstorija WHERE JobID = @j AND Razlog = 'RUCNO'", "@j", id) != null,
        };

        /// <summary>
        /// B11 (UID 5155 / 5224: 9431 i 9432 su u bazi, a mail nosi oba lista kao jedan voz – BrojKola 15 → 29, a mase zaustavila invarijanta): pre upisa voza sa više
        /// listova pronađu se poslovi tih listova; dva različita aktivna posla iste grupe se spajaju ceo u ceo, pa upis ide u posao koji ostaje.
        /// </summary>
        private void SpojiPosloveDelovaVoza(VozListova voz, MailZaUpis m, IshodUpisa ishod)
        {
            if (voz.Listovi.Count < 2 || voz.Listovi.Any(l => l.P.Cit18)) return;
            var g = voz.Listovi[0].P.Smer == 2 ? 2 : 1;
            var redom = new List<int>();
            foreach (var l in voz.Listovi.OrderBy(x => x.DokId ?? int.MaxValue))
            {
                var id = VezaPoReferenci(l.P.KljucPosiljke) ? null : PosaoPoKljucu(l.P.KljucPosiljke);
                if (id == null) id = PosaoPoVerzijiLista(new VozListova { Listovi = { l } }).id;
                if (id == null) continue;
                var k = KorenPosla(id.Value);
                if (k == 0 || redom.Contains(k) || Skalar("SELECT 1 FROM planiranje.tmpJobs WHERE ID = @j" + Aktivan(), "@j", k) == null) continue;
                // isti broj voza ili ugovora u ranijem obrtu nije deo ovog voza
                if (DrugiObrt(k, l, g, m.Primljeno) != null || DrugeStanice(k, l, g, true) != null) continue;
                redom.Add(k);
            }
            for (int i = 1; i < redom.Count; i++)
                if (SpojiDvaDela(redom[0], redom[i], g, "listovi " + string.Join(", ", voz.Listovi.Select(x => x.Oznaka)) + " su jedan voz (B11)", ishod) is int ostaje) redom[0] = ostaje;
        }

        /// <summary>Aktivna teretnica grupe posla (jedina) i cifre njenih kola redom; 0 = nema je, -1 = više njih.</summary>
        private (int tid, List<string> kola) TeretnicaGrupe(int j, int g)
        {
            var t = Kolona("SELECT CAST(ID AS varchar(12)) FROM planiranje.tmpTeretnica WHERE JobID = @j AND ISNULL(Grupa, @g) = @g AND ISNULL(Zamenjena, 0) = 0", "@j", j, "@g", (byte)g).Select(int.Parse).ToList();
            if (t.Count != 1) return (t.Count == 0 ? 0 : -1, new List<string>());
            return (t[0], Kolona("SELECT BrojKola FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t ORDER BY RB", "@t", t[0]).Select(BrojKolaUic.Cifre).ToList());
        }

        /// <summary>
        /// Spaja posao <paramref name="prvi"/> i <paramref name="drugi"/> (redom listova u mailu) u jedan. Druga kola = delovi voza (stavke i mase se sabiraju), ista kola
        /// (≥ 80 %) = isti voz upisan dva puta (mase ostaju, druga teretnica je zamenjena). Vraća ID posla koji ostaje ili null.
        /// </summary>
        private int? SpojiDvaDela(int prvi, int drugi, int g, string opis, IshodUpisa ishod, int? ostaje = null)
        {
            var (glavni, zasto) = ostaje.HasValue ? (ostaje, "posao ima obe grupe") : GlavniPosaoDelova(UcitajPosaoDela(prvi), UcitajPosaoDela(drugi));
            string par = prvi + " + " + drugi;
            if (glavni == null) { ishod.Interno.Add("Poslovi " + par + " – " + opis + ", ali " + zasto + "; nisu spojeni, spojiti ručno (v3.8.3 B11)."); return null; }
            if (Pravila.PragoviSigurnosti.OdbijenPar(prvi, drugi)) { ishod.Napomene.Add("par " + par + " odbijen odlukom korisnika – nije spojen"); return null; }
            int keep = glavni.Value, drop = keep == prvi ? drugi : prvi;
            // posao koji je u međuvremenu pripojen drugom (treći isti voz) se više ne spaja
            foreach (var x in new[] { keep, drop }) if (Skalar("SELECT 1 FROM planiranje.tmpJobs WHERE ID = @j" + Aktivan(), "@j", x) == null) return null;
            // posao koji se pripaja sme da ima samo ovu grupu – inače nije deo voza nego ceo obrt
            if (ImaKolonu("tmpJobs", "StanjeGrupe1") && (Skalar("SELECT ISNULL(StanjeGrupe" + (3 - g) + ", 'CEKA') FROM planiranje.tmpJobs WHERE ID = @d", "@d", drop) as string ?? "CEKA") is string sd
                && sd != "CEKA" && sd != "NIJE_POTREBNA")
            { ishod.Interno.Add("Poslovi " + par + " – " + opis + ", ali posao " + drop + " ima i grupu " + (3 - g) + " (" + sd + "); nisu spojeni, proveriti (v3.8.3 B11)."); return null; }
            var tk = TeretnicaGrupe(keep, g); var td = TeretnicaGrupe(drop, g);
            if (tk.tid < 0 || td.tid < 0) { ishod.Interno.Add("Poslovi " + par + " – " + opis + ", ali posao " + (tk.tid < 0 ? keep : drop) + " ima više aktivnih teretnica grupe " + g + "; nisu spojeni, proveriti (v3.8.3 B11)."); return null; }
            // posao bez teretnice: kola njegovih listova (zapisi TL)
            var zk = ZapisiTl(keep).Values.Where(z => z.GrupaPosla == g).ToList(); var zd = ZapisiTl(drop).Values.Where(z => z.GrupaPosla == g).ToList();
            List<string> KolaDela((int tid, List<string> kola) t, List<ZapisTl> z) => t.kola.Count > 0 ? t.kola : z.SelectMany(x => x.Kola).Select(BrojKolaUic.Cifre).Where(x => x.Length == 12).Distinct().ToList();
            var kk = KolaDela(tk, zk); var kd = KolaDela(td, zd);
            var iste = kk.Intersect(kd).Count(); var manji = Math.Min(kk.Count, kd.Count);
            var istaKola = manji > 0 && iste >= 0.8 * Math.Max(kk.Count, kd.Count);
            // spisak jednog posla već nosi kola oba lista (drugi posao ima samo list, bez kola) – ne sabira se
            var celaTeretnica = CelaTeretnica(tk.kola.Count, zk.Sum(z => z.BrojKola), kd.Count, zd.Sum(z => z.BrojKola)) ? 1 : CelaTeretnica(td.kola.Count, zd.Sum(z => z.BrojKola), kk.Count, zk.Sum(z => z.BrojKola)) ? 2 : 0;
            if (celaTeretnica > 0) istaKola = true;
            if (iste > 0 && !istaKola) { ishod.Interno.Add("Poslovi " + par + " – " + opis + ", ali teretnice imaju " + iste + " istih od " + manji + " kola; nisu spojeni, proveriti (v3.8.3 B11)."); return null; }
            // isti voz: ostaje potpunija, pa novija teretnica i njene mase; ručno menjana teretnica ima prednost, a kada su to obe – bez spajanja
            bool RucnaT(int t, int j) => t > 0 && (RucnoIzmenjenaPoljaStavki(t, null).Count > 0 || RucnoDodataKola(t).Count > 0);
            var rucnaK = RucnaT(tk.tid, keep); var rucnaD = RucnaT(td.tid, drop);
            if (istaKola && rucnaK && rucnaD) { ishod.Interno.Add("Poslovi " + par + " – " + opis + ", ali su teretnice oba posla ručno menjane; nisu spojeni, spojiti ručno (v3.8.3 B11)."); return null; }
            DateTime? PrijemT(int t) => t <= 0 ? null : Skalar("SELECT MAX(d.Primljeno) FROM planiranje.tmpDokument d WHERE d.TeretnicaID = @t OR d.ID = (SELECT DokumentID FROM planiranje.tmpTeretnica WHERE ID = @t)", "@t", t) as DateTime?;
            var teretnicaDrugog = istaKola && td.tid > 0 && (celaTeretnica == 2 || celaTeretnica == 0 && BoljaTeretnicaDrugog(tk.kola.Count, td.kola.Count, PrijemT(tk.tid), PrijemT(td.tid), rucnaK, rucnaD));
            if (!istaKola && tk.kola.Count + td.kola.Count > MaxKolaVoza) { ishod.Interno.Add("Poslovi " + par + " – " + opis + ", ali zajedno imaju " + (tk.kola.Count + td.kola.Count) + " kola; nisu spojeni, proveriti (v3.8.3 B11)."); return null; }
            if (!(Skalar("SELECT @@TRANCOUNT") is int tc && tc > 0)) return null;
            Izvrsi("SAVE TRANSACTION b11_delovi");
            var nPro = ishod.Promene.Count;
            try
            {
                var k = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @j", "@j", keep); var d = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @j", "@j", drop);
                var rucno = new HashSet<string>(Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@j", keep), StringComparer.OrdinalIgnoreCase);
                object V(Dictionary<string, object> r, string c) => r.TryGetValue(c, out var v) && !(v is DBNull) ? v : null;
                // 1. teretnice
                if (td.tid > 0 && tk.tid > 0 && istaKola)
                    OznaciZamenjenu(teretnicaDrugog ? tk.tid : td.tid, teretnicaDrugog ? td.tid : tk.tid, "isti voz u dva posla (" + par + ")", ishod);
                else if (td.tid > 0 && tk.tid > 0)
                {
                    // redom listova u mailu: stavke prvog posla su prve
                    if (keep == prvi) Izvrsi("UPDATE planiranje.tmpTeretnicaStavke SET RB = RB + @n WHERE BrojTeretnice = @t", "@n", tk.kola.Count, "@t", td.tid);
                    else Izvrsi("UPDATE planiranje.tmpTeretnicaStavke SET RB = RB + @n WHERE BrojTeretnice = @t", "@n", td.kola.Count, "@t", tk.tid);
                    Izvrsi("UPDATE planiranje.tmpTeretnicaStavke SET BrojTeretnice = @k WHERE BrojTeretnice = @t", "@k", tk.tid, "@t", td.tid);
                    Izvrsi("UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = @k, JobID = NULL, Izmenjeno = SYSDATETIME() WHERE ID = @t", "@k", tk.tid, "@t", td.tid);
                    Izvrsi("UPDATE planiranje.tmpTeretnica SET Verzija = Verzija + 1, Izmenjeno = SYSDATETIME() WHERE ID = @k", "@k", tk.tid);
                    Izvrsi("UPDATE planiranje.tmpDokument SET TeretnicaID = @k WHERE TeretnicaID = @t", "@k", tk.tid, "@t", td.tid);
                    Istorija(keep, tk.tid, "BrojKola", tk.kola.Count.ToString(CultureInfo.InvariantCulture), (tk.kola.Count + td.kola.Count).ToString(CultureInfo.InvariantCulture), null, "SPISAK_KOLA",
                        PodaciPosla.Skrati("teretnica " + td.tid + " posla " + drop + " (" + td.kola.Count + " kola) dopisana – " + opis, 400));
                }
                var premestene = Kolona("SELECT CAST(ID AS varchar(12)) FROM planiranje.tmpTeretnica WHERE JobID = @d", "@d", drop).Select(int.Parse).ToList();
                Izvrsi("UPDATE planiranje.tmpTeretnica SET JobID = @k WHERE JobID = @d", "@k", keep, "@d", drop);
                if (premestene.Count > 0) StaniceTeretnicePosla(keep, premestene);
                // 2. zaglavlje: zbir delova, prazno iz pripojenog posla (i njegova ručna vrednost); ručno polje posla koji ostaje se ne menja
                var postavi = new Dictionary<string, object>();
                if (!istaKola)
                {
                    foreach (var c in new[] { "Neto", "Tara", "Bruto", "Duzina" }.Select(x => x + g).Where(c => !rucno.Contains(c)))
                        if (ZbirDelova(V(k, c), V(d, c)) is decimal z) postavi[c] = z;
                        else if (V(k, c) != null || V(d, c) != null)
                            ishod.Interno.Add("Posao " + keep + ": " + c + " nije sabran – jedan deo voza nema vrednost (" + keep + ": " + (Tekst(V(k, c)) ?? "prazno") + ", " + drop + ": " + (Tekst(V(d, c)) ?? "prazno") + "); proveriti (v3.8.3 B11).");
                    var bk = "BrojKola" + g;
                    if (!rucno.Contains(bk) && V(k, bk) is int bkk && V(d, bk) is int bkd)
                        postavi[bk] = tk.kola.Count > 0 && td.kola.Count > 0 ? tk.kola.Count + td.kola.Count : bkk + bkd;
                    // v3.8.5 (A4): RID brojevi oba dela
                    if (!rucno.Contains("RIDBroj" + g) && SpojiRid(new[] { Tekst(V(k, "RIDBroj" + g)), Tekst(V(d, "RIDBroj" + g)) }) is string obaRid && !IstaVrednost("RIDBroj" + g, V(k, "RIDBroj" + g), obaRid)) postavi["RIDBroj" + g] = obaRid;
                }
                else if (teretnicaDrugog)
                    foreach (var c in new[] { "Neto", "Tara", "Bruto", "Duzina", "BrojKola", "NHM", "SerijaKola", "RIDBroj" }.Select(x => x + g).Where(c => !rucno.Contains(c)))
                        if (V(d, c) != null && !Equals(V(d, c), V(k, c))) postavi[c] = d[c];
                // razlika u stanicama i partnerima: vrednost posla koji ostaje se ne menja (N87 čeka odluku korisnika), samo INTERNO
                var stanicePosla = new[] { "OtpravnaID", "UputnaID", "Stanica1ID", "Stanica2ID", "Stanica3ID", "PreuzimaOdID", "PredajeOperateruID" };
                var razlike = stanicePosla.Where(c => k.ContainsKey(c) && V(k, c) != null && V(d, c) != null && !Equals(V(k, c), V(d, c))
                                                      && (g == 1 || c != "OtpravnaID" && c != "Stanica1ID" && c != "PreuzimaOdID")).ToList();
                if (razlike.Count > 0)
                    ishod.Interno.Add("Posao " + keep + " (pripojen " + drop + "): razlikuju se " + string.Join(", ", razlike.Select(c => c + " " + VrednostZaRazliku(c, V(k, c)) + " / " + VrednostZaRazliku(c, V(d, c))))
                                      + " – ostaje prva vrednost, proveriti (v3.8.3 B3).");
                var rucnoDrop = Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@j", drop);
                foreach (var c in ZajednickeKolone.Concat(KoloneGrupeSpoj.Select(x => x + g)).Concat(new[] { "PosiljalacID" + g, "PrimalacID" + g, "ETA" + g, "UtovarnoMesto" + g + "ID", "UtovarnoMesto" + g + "Tekst" })
                             .Concat(stanicePosla.Where(c => g == 1 || c != "Stanica1ID" && c != "PreuzimaOdID")).Concat(rucnoDrop).Distinct(StringComparer.OrdinalIgnoreCase))
                    if (k.ContainsKey(c) && d.ContainsKey(c) && !rucno.Contains(c) && !postavi.ContainsKey(c) && V(k, c) == null && V(d, c) != null) postavi[c] = d[c];
                foreach (var c in postavi.Keys.ToList())
                {
                    Izvrsi("UPDATE planiranje.tmpJobs SET " + c + " = @v, Izmenjeno = SYSDATETIME(), Izmenio = @kor WHERE ID = @j", "@v", postavi[c] ?? DBNull.Value, "@kor", Korisnik, "@j", keep);
                    Istorija(keep, null, c, Tekst(V(k, c)), Tekst(postavi[c]), null, "PAR_GRUPA", PodaciPosla.Skrati("deo voza iz posla " + drop + " – " + opis, 400));
                    // ručno uneta vrednost pripojenog posla ostaje ručna i na poslu koji ostaje (kasniji dokument je ne prepisuje)
                    if (rucnoDrop.Contains(c, StringComparer.OrdinalIgnoreCase))
                    {
                        Izvrsi("DELETE FROM planiranje.tmpJobsPolje WHERE JobID = @k AND TeretnicaID IS NULL AND Kolona = @c", "@k", keep, "@c", c);
                        Izvrsi("UPDATE planiranje.tmpJobsPolje SET JobID = @k WHERE JobID = @d AND TeretnicaID IS NULL AND Kolona = @c", "@k", keep, "@d", drop, "@c", c);
                    }
                    ishod.Promene.Add("posao " + keep + ": " + c + " " + VrednostZaRazliku(c, V(k, c)) + " → " + VrednostZaRazliku(c, postavi[c]) + " (deo voza, posao " + drop + ")");
                }
                // 3. zapisi listova, dokumenti, događaji
                Izvrsi("UPDATE planiranje.tmpJobsPolje SET JobID = @k WHERE JobID = @d AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%' AND Kolona NOT IN (SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @k AND TeretnicaID IS NULL)", "@k", keep, "@d", drop);
                Izvrsi("DELETE FROM planiranje.tmpJobsPolje WHERE JobID = @d AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%'", "@d", drop);
                Izvrsi("UPDATE planiranje.tmpDokument SET JobID = @k WHERE JobID = @d", "@k", keep, "@d", drop);
                if (Skalar("SELECT OBJECT_ID(N'planiranje.tmpJobsDogadjaj', N'U')") != null) Izvrsi("UPDATE planiranje.tmpJobsDogadjaj SET JobID = @k WHERE JobID = @d", "@k", keep, "@d", drop);
                // 4. drugi posao je zatvoren
                Izvrsi("UPDATE planiranje.tmpJobs SET StanjeGrupe1 = @s, StanjeGrupe2 = @s, KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN ' + CAST(@k AS nvarchar(12)) + N': ' + KljucPosiljke, 200) END,"
                       + " Napomena = LEFT(@n + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, " + duz.Max("tmpJobs", "Napomena") + ")"
                       + (ImaKolonu("tmpJobs", "PripojenPoslu") ? ", PripojenPoslu = @k" : "") + ", Izmenjeno = SYSDATETIME(), Izmenio = @kor WHERE ID = @d",
                    "@s", StanjePripojen, "@k", keep, "@d", drop, "@n", "Pripojen poslu " + keep + ", " + DateTime.Now.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) + ": " + PodaciPosla.Skrati(opis, 300), "@kor", Korisnik);
                PreusmeriPripojene(drop, keep);
                Istorija(keep, null, null, null, null, null, "PAR_GRUPA", PodaciPosla.Skrati("posao " + drop + " pripojen poslu " + keep + ": " + opis + "; ostaje " + keep + " (" + zasto + ")", 400));
                Istorija(drop, null, null, null, null, null, "PAR_GRUPA", PodaciPosla.Skrati("pripojen poslu " + keep + ": " + opis, 400));
                if (postavi.Count > 0 && NajavePosla(keep) is var nk && (g == 1 ? nk.n1 : nk.n2).HasValue) ZabeleziPosleNajave(keep, g, "spojen sa poslom " + drop + " (deo voza)");
                noviPosloviMaila.Remove(drop); grupaDokumenata.Remove(drop);
                ishod.Interno.Add("Posao " + drop + " pripojen poslu " + keep + " – " + opis + (istaKola ? "; ista kola, mase nisu menjane" : "; teretnica " + (tk.kola.Count + td.kola.Count) + " kola, mase sabrane") + " (ostaje " + zasto + ").");
                ishod.SpajanjaParova.Add(keep + " ← " + drop + " (grupa " + g + ", deo voza)");
                ishod.IzmenjenihPoslova++;
                return keep;
            }
            catch (Exception ex) when (!(ex is System.Data.SqlClient.SqlException se && se.Class >= 20))
            {
                ZabeleziIzuzetak(ex); try { Izvrsi("ROLLBACK TRANSACTION b11_delovi"); } catch { throw ex; }
                ishod.Promene.RemoveRange(nPro, ishod.Promene.Count - nPro);
                ishod.Interno.Add("Poslovi " + par + " nisu spojeni (" + opis + ") – greška: " + ex.Message + "; proveriti ručno (v3.8.3 B11).");
                return null;
            }
        }

        /// <summary>
        /// v3.8.4 (C9 N108, K13): grupa posla ima više aktivnih teretnica iz ISTOG maila (listovi sa svojim spiskovima kola) – to je jedan voz: stavke prelaze u jednu
        /// teretnicu, redom spiskova. Ista kola na dva spiska ostaju jednom (na spisku koji ima mase, inače na samostalnom spisku); različite mase istih kola, ručne
        /// izmene, najava ili spisak bez veze sa listovima posla (R-L695) zaustavljaju spajanje – tada ostaje postojeće INTERNO.
        /// </summary>
        private void SpojiTeretniceMaila(int j, int g, IshodUpisa ishod)
        {
            if (Skalar("SELECT 1 FROM planiranje.tmpJobs WHERE ID = @j AND (NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL)", "@j", j) != null) return;
            var t = new List<DeoIzMaila>();
            using (var cmd = Komanda(@"SELECT t.ID, d.UID, d.Primljeno, d.TipDokumenta, s.ID, s.BrojKola, ISNULL(s.Tara, 0), ISNULL(s.Neto, 0), ISNULL(s.VRNP, '')
FROM planiranje.tmpTeretnica t JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID
WHERE t.JobID = @j AND ISNULL(t.Zamenjena, 0) = 0 AND t.Grupa = @g ORDER BY t.ID, s.RB", "@j", j, "@g", (byte)g))
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                {
                    var id = r.GetInt32(0);
                    var x = t.FirstOrDefault(y => y.Id == id);
                    if (x == null) t.Add(x = new DeoIzMaila { Id = id, Mail = Convert.ToString(r.GetValue(1)) + "|" + Convert.ToString(r.GetValue(2), CultureInfo.InvariantCulture), List = Convert.ToString(r.GetValue(3)) is "CIM" || Convert.ToString(r.GetValue(3)) is "CUV" });
                    x.Stavke.Add((r.GetInt32(4), BrojKolaUic.Cifre(Convert.ToString(r.GetValue(5))), Convert.ToDecimal(r.GetValue(6)), Convert.ToDecimal(r.GetValue(7)), Convert.ToString(r.GetValue(8))));
                }
            if (t.Count < 2) return;
            if (t.Any(x => RucnoIzmenjenaPoljaStavki(x.Id, null).Count > 0 || RucnoDodataKola(x.Id).Count > 0)) return;
            var visak = VisakDelova(t);
            if (visak == null) return;
            var cilj = t[0].Id; var ukupno = t.Sum(x => x.Stavke.Count) - visak.Count;
            foreach (var id in visak) Izvrsi("DELETE FROM planiranje.tmpTeretnicaStavke WHERE ID = @id", "@id", id);
            var rb = 0;
            foreach (var x in t)
            {
                foreach (var s in x.Stavke.Where(s => !visak.Contains(s.id))) Izvrsi("UPDATE planiranje.tmpTeretnicaStavke SET BrojTeretnice = @c, RB = @rb WHERE ID = @id", "@c", cilj, "@rb", ++rb, "@id", s.id);
                if (x.Id == cilj) continue;
                Izvrsi("UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = @c, JobID = NULL, Izmenjeno = SYSDATETIME() WHERE ID = @t", "@c", cilj, "@t", x.Id);
                Izvrsi("UPDATE planiranje.tmpDokument SET TeretnicaID = @c WHERE TeretnicaID = @t", "@c", cilj, "@t", x.Id);
            }
            Izvrsi("UPDATE planiranje.tmpTeretnica SET Verzija = Verzija + 1, Izmenjeno = SYSDATETIME() WHERE ID = @c", "@c", cilj);
            var delovi = string.Join(" + ", t.Select(x => x.Stavke.Count));
            Istorija(j, cilj, "BrojKola", t[0].Stavke.Count.ToString(CultureInfo.InvariantCulture), ukupno.ToString(CultureInfo.InvariantCulture), null, "SPISAK_KOLA",
                "delovi istog maila su jedna teretnica (" + delovi + " → " + ukupno + " kola) – v3.8.4 N108");
            ishod.Interno.Add("Posao " + j + ", grupa " + g + ": " + t.Count + " spiska kola istog maila (" + delovi + ") spojena su u jednu teretnicu " + cilj + " – " + ukupno + " kola"
                              + (visak.Count > 0 ? "; " + visak.Count + " kola je bilo na dva spiska" : "") + " (v3.8.4).");
            // listovi pročitani delimično (5 od 24 kola): zaglavlje iz teretnice, samo kada sva kola imaju obe mase
            var sve = t.SelectMany(x => x.Stavke).Where(s => !visak.Contains(s.id)).ToList();
            if (!sve.All(s => s.tara > 0 && s.neto > 0)) return;
            var posao = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @j", "@j", j);
            if (posao == null || posao.Count == 0) return;
            var rucno = new HashSet<string>(Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@j", j), StringComparer.OrdinalIgnoreCase);
            object V(string c) => posao.TryGetValue(c, out var v) && !(v is DBNull) ? v : null;
            var manje = !(V("BrojKola" + g) is int bk) || bk < ukupno;
            var ne = sve.Sum(s => s.neto); var ta = sve.Sum(s => s.tara);
            if (!manje && V("Neto" + g) is decimal n0 && Math.Abs(n0 - ne) > 0.005m * ne) return;   // broj kola se slaže, a masa ne – postojeća provera #152
            if (new[] { "BrojKola", "Neto", "Tara", "Bruto" }.Any(c => rucno.Contains(c + g))) return;
            foreach (var (c, v) in new (string, object)[] { ("BrojKola" + g, ukupno), ("Neto" + g, ne), ("Tara" + g, ta), ("Bruto" + g, ne + ta) })
            {
                if (!posao.ContainsKey(c) || Equals(V(c), v) || !manje && V(c) != null) continue;
                Izvrsi("UPDATE planiranje.tmpJobs SET " + c + " = @v, Izmenjeno = SYSDATETIME(), Izmenio = @kor WHERE ID = @j", "@v", v, "@kor", Korisnik, "@j", j);
                Istorija(j, null, c, Tekst(V(c)), Tekst(v), null, "SPISAK_KOLA", "zbir teretnice " + cilj + " (" + ukupno + " kola) – delovi istog maila, v3.8.4 N108");
            }
        }

        /// <summary>v3.8.4 (N108): jedna od više aktivnih teretnica iste grupe posla iz istog maila.</summary>
        /// <summary>
        /// v3.8.4 (4812, UID 3180/3267): kopija drugog lista iz istog maila – slab ključ „list:“ (bez r62 i reference), a neto, tara i bruto, uputna i broj kola su tačno
        /// isti kao na listu sa pravim ključem; kola, ako su na oba, moraju biti ista. Vraća taj list ili null. Čista funkcija.
        /// </summary>
        internal static ListPosla KopijaPoMasama(ListPosla l, IEnumerable<ListPosla> svi)
        {
            string V(PodaciPosla p, string k) => p.V.TryGetValue(k, out var v) && v != null && !(v is DBNull) ? Convert.ToString(v, CultureInfo.InvariantCulture) : "";
            bool Slab(ListPosla x) => (x.P.KljucPosiljke ?? "").StartsWith("list:", StringComparison.Ordinal);
            if (!Slab(l) || !(l.P.NetoKg > 0 && l.P.TaraKg > 0 && l.P.BrutoKg > 0) || V(l.P, "UputnaID").Length == 0) return null;
            var isti = svi.Where(x => x != l && !Slab(x) && x.P.NetoKg == l.P.NetoKg && x.P.TaraKg == l.P.TaraKg && x.P.BrutoKg == l.P.BrutoKg && V(x.P, "UputnaID") == V(l.P, "UputnaID")
                                      && V(x.P, "BrojKola1") == V(l.P, "BrojKola1") && (x.P.Kola.Count == 0 || l.P.Kola.Count == 0 || new HashSet<string>(x.P.Kola).SetEquals(l.P.Kola))).ToList();
            return isti.Count == 1 ? isti[0] : null;
        }

        /// <summary>v3.8.4 (4812): list bez r62, masa, brojeva kola i oba partnera, sa slabim ključem „list:“, dok isti fajl nosi list sa masama. Čista funkcija.</summary>
        internal static bool PogresnoPoravnat(ListPosla l, IEnumerable<ListPosla> svi)
        {
            bool Ima(PodaciPosla p, string k) => p.V.TryGetValue(k, out var v) && v != null && !(v is DBNull);
            bool Mase(PodaciPosla p) => p.NetoKg > 0 || p.BrutoKg > 0 || p.TaraKg > 0;
            return (l.P.KljucPosiljke ?? "").StartsWith("list:", StringComparison.Ordinal) && l.P.Kola.Count == 0 && !Mase(l.P) && !Ima(l.P, "PosiljalacID") && !Ima(l.P, "PrimalacID")
                   && svi.Any(x => x != l && Mase(x.P) && IstiFajl(x.Fajl, l.Fajl));
        }

        internal sealed class DeoIzMaila
        {
            public int Id; public string Mail = ""; public bool List;
            public List<(int id, string kola, decimal tara, decimal neto, string nhm)> Stavke = new List<(int, string, decimal, decimal, string)>();
        }

        /// <summary>
        /// v3.8.4 (N108): stavke koje otpadaju pri spajanju delova (ista kola na dva spiska), ili null kada delovi nisu jedan voz: različiti mailovi, previše kola,
        /// ista kola sa različitim masama, ili samostalan spisak koji nema nijedna zajednička kola sa ostalim delovima (spisak drugog voza). Čista funkcija.
        /// </summary>
        internal static HashSet<int> VisakDelova(List<DeoIzMaila> t)
        {
            if (t.Count < 2 || t.Select(x => x.Mail).Distinct().Count() != 1) return null;
            var visak = new HashSet<int>();
            foreach (var x in t.Where(x => !x.List))
                if (!x.Stavke.Any(s => t.Any(y => y != x && y.Stavke.Any(z => z.kola == s.kola)))) return null;
            bool Razlicito(decimal a, decimal b) => a > 0 && b > 0 && Math.Abs(a - b) > 0.01m * Math.Max(a, b);
            foreach (var k in t.SelectMany(x => x.Stavke.Select(s => (x, s))).GroupBy(y => y.s.kola).Where(k => k.Count() > 1))
            {
                if (k.Key.Length != 12 || k.Any(a => k.Any(b => Razlicito(a.s.tara, b.s.tara) || Razlicito(a.s.neto, b.s.neto)))) return null;
                // ostaju kola sa obe mase, pa sa samostalnog spiska (njegov redosled je redosled voza)
                var ostaje = k.OrderByDescending(y => (y.s.tara > 0 ? 1 : 0) + (y.s.neto > 0 ? 1 : 0)).ThenBy(y => y.x.List ? 1 : 0).ThenBy(y => t.IndexOf(y.x)).First();
                foreach (var y in k.Where(y => y.s.id != ostaje.s.id)) visak.Add(y.s.id);
            }
            return t.Sum(x => x.Stavke.Count) - visak.Count <= MaxKolaVoza ? visak : null;
        }

        /// <summary>
        /// B3 (voz 306: posao 6715 od 16.12. sa pogrešnom uputnom Carmagnola, pa 9227 od 23.12. sa Poggio Rusco pripojen 4835 – 6715 je ostao sa istih 24 kola): grupa
        /// posla je dobila kola – raniji posao istog voza i iste Stanice2 koji ima samo tu grupu i ≥ 80 % istih kola iz spiska primljenog u razmaku do 4 dana je isti voz.
        /// </summary>
        /// <returns>posao u kome je voz posle spajanja (isti j kada spajanja nema)</returns>
        private int PripojiIstiVoz(int j, int g, IshodUpisa ishod)
        {
            var (tid, kola) = TeretnicaGrupe(j, g);
            if (tid <= 0 || kola.Count < 2) return j;
            var p = Red("SELECT Stanica2ID, Referenca FROM planiranje.tmpJobs j WHERE ID = @j" + Aktivan("j"), "@j", j);
            if (p.Count == 0 || !(p["Stanica2ID"] is int st2)) return j;
            var vozovi = OznakeVozaGrupe(j, g, p["Referenca"] as string);
            if (vozovi.Count == 0) return j;
            DateTime? Prijem(int t) => Skalar("SELECT MAX(d.Primljeno) FROM planiranje.tmpDokument d WHERE d.TeretnicaID = @t OR d.ID = (SELECT DokumentID FROM planiranje.tmpTeretnica WHERE ID = @t)", "@t", t) as DateTime?;
            var nas = Prijem(tid);
            if (!nas.HasValue) return j;
            // jedan upit za sve kandidate, pa čitač zatvoren pre sledećih upita
            var kandidati = new List<(int id, int st2, string r)>();
            using (var cmd = Komanda("SELECT j.ID, j.Stanica2ID, j.Referenca FROM planiranje.tmpJobs j WHERE j.ID <> @j AND ISNULL(j.StanjeGrupe" + (3 - g) + ", 'CEKA') IN ('CEKA', 'NIJE_POTREBNA')"
                                      + " AND j.Kreirano >= DATEADD(day, -@dana, SYSDATETIME())" + Iz("j") + Aktivan("j") + " AND j.Stanica2ID IS NOT NULL ORDER BY j.ID", "@j", j, "@dana", DanaZaVezu))
            using (var rd = cmd.ExecuteReader())
                while (rd.Read()) kandidati.Add((Convert.ToInt32(rd[0]), Convert.ToInt32(rd[1]), rd.IsDBNull(2) ? null : Convert.ToString(rd[2])));
            foreach (var (k, kst2, referenca) in kandidati.Where(x => GlavnaStanica(x.st2) == GlavnaStanica(st2)))
            {
                if (!OznakeVozaGrupe(k, g, referenca).Any(x => vozovi.Any(y => IstiVoz(x, y)))) continue;
                var (tk, njegova) = TeretnicaGrupe(k, g);
                if (tk <= 0 || njegova.Intersect(kola).Count() < 0.8 * Math.Max(njegova.Count, kola.Count)) continue;
                if (!(Prijem(tk) is DateTime nj) || Math.Abs((nj - nas.Value).TotalDays) > 4) continue;
                // posao sa obe grupe je potpun obrt – on ostaje, bez obzira na stariji ID (6715 → 4835)
                // treći posao istog voza se traži od posla koji je ostao, ne od već pripojenog
                if (SpojiIstiVozU(j, k, g, "isti voz " + string.Join("/", vozovi) + " i " + njegova.Intersect(kola).Count() + "/" + kola.Count + " istih kola (B3)", ishod) is int ostaje)
                    return PripojiIstiVoz(ostaje, g, ishod);
            }
            return j;
        }

        /// <summary>Teretnica od <paramref name="kola"/> kola pokriva i list drugog posla koji nema nijedan broj kola: najmanje zbir broja kola oba lista. Čista funkcija.</summary>
        internal static bool CelaTeretnica(int kola, int brojSvojih, int kolaDrugog, int brojDrugog) =>
            kola > 0 && kolaDrugog == 0 && brojDrugog > 0 && brojSvojih > 0 && kola >= brojSvojih + brojDrugog;

        /// <summary>Isti voz u dva posla – da li ostaje teretnica drugog: ručno menjana, pa potpunija, pa novija. Čista funkcija.</summary>
        internal static bool BoljaTeretnicaDrugog(int prva, int druga, DateTime? prijemPrve, DateTime? prijemDruge, bool rucnaPrva, bool rucnaDruga) =>
            rucnaPrva != rucnaDruga ? rucnaDruga : prva != druga ? druga > prva : prijemDruge.HasValue && (!prijemPrve.HasValue || prijemDruge > prijemPrve);

        private int? SpojiIstiVozU(int j, int k, int g, string opis, IshodUpisa ishod)
        {
            var obeGrupe = Skalar("SELECT StanjeGrupe" + (3 - g) + " FROM planiranje.tmpJobs WHERE ID = @j", "@j", j) as string == "STIGLA";
            if (!obeGrupe) return SpojiDvaDela(j, k, g, opis, ishod);
            // ručna polja posla koji se pripaja: ista vrednost ili prazno na poslu koji ostaje – prenosi se; različita ručna vrednost → INTERNO, bez spajanja
            var a = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @j", "@j", j); var b = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @j", "@j", k);
            if (NajavePosla(k) is var n && (n.n1.HasValue || n.n2.HasValue)) { ishod.Interno.Add("Poslovi " + j + " + " + k + " – " + opis + ", ali je posao " + k + " u najavi; nisu spojeni, spojiti ručno (v3.8.3 B3)."); return null; }
            var rucna = Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@j", k)
                .Where(c => a.ContainsKey(c) && !(a[c] == null || a[c] is DBNull) && !(b[c] == null || b[c] is DBNull) && Tekst(a[c]) != Tekst(b[c])).ToList();
            if (rucna.Count > 0) { ishod.Interno.Add("Poslovi " + j + " + " + k + " – " + opis + ", ali se ručno uneta polja razlikuju (" + string.Join(", ", rucna) + "); nisu spojeni, spojiti ručno (v3.8.3 B3)."); return null; }
            return SpojiDvaDela(j, k, g, opis, ishod, j);
        }

        /// <summary>Oznake voza grupe: referenca posla i referenca / oznaka zapisa listova te grupe.</summary>
        private List<string> OznakeVozaGrupe(int j, int g, string referenca) =>
            ZapisiTl(j).Values.Where(z => z.GrupaPosla == g).Select(z => z.RefSirova ?? z.Ref)
                .Concat(ZapisiTl(j).Values.Any(z => z.GrupaPosla == 3 - g) ? new string[0] : new[] { referenca })
                .Select(VozIzReference).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
    }
}
