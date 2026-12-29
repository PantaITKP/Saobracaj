using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Globalization;
using System.IO;
using System.Linq;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>v3.8.4 (A1): kola jedne aktivne teretnice (stanje pre / posle upisa maila).</summary>
    internal sealed class StanjeTeretnice
    {
        public int Id, Job, Grupa;
        /// <summary>Broj kola (cifre) → (tara, neto) u t.</summary>
        public Dictionary<string, (decimal tara, decimal neto)> Kola = new Dictionary<string, (decimal, decimal)>(StringComparer.Ordinal);
    }

    /// <summary>v3.8.4 (A1): mase i kola zaglavlja jedne grupe posla.</summary>
    internal sealed class StanjeZaglavlja { public int? BrojKola; public decimal? Neto, Tara, Bruto; }

    internal sealed class StanjePoslova
    {
        public List<StanjeTeretnice> Teretnice = new List<StanjeTeretnice>();
        public Dictionary<(int job, int grupa), StanjeZaglavlja> Zaglavlja = new Dictionary<(int, int), StanjeZaglavlja>();
        /// <summary>Posao → posao kome je pripojen (bez zapisa = nije pripojen); obrisan posao nije u <see cref="Poslovi"/>.</summary>
        public Dictionary<int, int> Pripojen = new Dictionary<int, int>();
        public HashSet<int> Poslovi = new HashSet<int>();
        public HashSet<int> Otkazani = new HashSet<int>();

        public int Koren(int j)
        {
            for (int i = 0; i < 6 && Pripojen.TryGetValue(j, out var k) && k != j; i++) j = k;
            return j;
        }
    }

    internal sealed class GubitakGrupe
    {
        public int Job, Koren, Grupa;
        /// <summary>Grupa je ostala bez ijedne aktivne teretnice (ili posao više ne postoji) – izuzeci za novu verziju tada ne važe.</summary>
        public bool Potpun;
        public string Pre = "", Posle = "", Sta = "";
        public string Opis() => "posao " + Job + (Koren != Job ? " (pripojen poslu " + Koren + ")" : "") + ", grupa " + Grupa + ": pre " + Pre + " → posle " + Posle + " (" + Sta + ")";
    }

    /// <summary>
    /// v3.8.4 (A1, N114 – posao 5813, 26. i 27.12.: spisak odlaska bez masa i obrazac za OM zamenili teretnice, grupa ostala bez tare / bez aktivne teretnice):
    /// nijedan mail ne sme da ostavi grupu posla bez aktivne teretnice, tare, neta ili kola koje je imala. Provera je na jednom mestu, posle celog upisa maila
    /// i pre COMMIT-a, pa važi za sve putanje (spisak, naknadno vezivanje, duple teretnice, spajanje delova i parova, CIT 7, najava).
    /// </summary>
    internal static class ZastitaGrupa
    {
        private const decimal Udeo = 0.8m;

        private static string T(decimal v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        private static string Opis(ICollection<(decimal tara, decimal neto)> k) =>
            k.Count == 0 ? "bez aktivne teretnice" : k.Count + " kola, tara " + T(k.Sum(x => x.tara)) + " t, neto " + T(k.Sum(x => x.neto)) + " t";

        /// <summary>
        /// Grupe koje su upisom izgubile teretnicu, kola (više od 20 %), taru ili neto (kola sa masom manje od 80 % ranijih). Pripojen posao se prati do krajnjeg
        /// posla (teretnica bilo koje njegove grupe). Ista teretnica koja je u istom poslu samo promenila grupu nije gubitak; teretnica istih kola koja je prešla
        /// u drugi posao je gubitak osim kada je u <paramref name="preseljene"/> (posao nikad nije imao list sa tim kolima). Čista funkcija.
        /// </summary>
        internal static List<GubitakGrupe> Gubici(StanjePoslova pre, StanjePoslova posle, Func<StanjeTeretnice, bool> preseljene = null)
        {
            var rez = new List<GubitakGrupe>();
            var poId = posle.Teretnice.GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First());
            foreach (var g in pre.Teretnice.Where(t => t.Job > 0 && t.Kola.Count > 0).GroupBy(t => (t.Job, t.Grupa)))
            {
                var j = g.Key.Job;
                if (pre.Otkazani.Contains(j) || posle.Otkazani.Contains(j)) continue;
                var k = posle.Koren(j);
                var ostalo = g.Where(t => !(poId.TryGetValue(t.Id, out var p) && p.Job > 0 && p.Job != j && posle.Koren(p.Job) != k && preseljene != null && preseljene(t))).ToList();
                if (ostalo.Count == 0) continue;
                // teretnica bez grupe (Grupa NULL) kojoj je upis odredio grupu, ili ista teretnica prebačena u drugu grupu istog posla – prati se po ID-u
                bool Vazi(StanjeTeretnice t) => posle.Koren(t.Job) == k && (k != j || g.Key.Grupa == 0 || t.Grupa == g.Key.Grupa || t.Grupa == 0 || ostalo.Any(o => o.Id == t.Id));
                Dictionary<string, (decimal tara, decimal neto)> Zbir(IEnumerable<StanjeTeretnice> l) =>
                    l.SelectMany(t => t.Kola).GroupBy(x => x.Key).ToDictionary(x => x.Key, x => (x.Max(y => y.Value.tara), x.Max(y => y.Value.neto)));
                var a = Zbir(ostalo);
                var b = posle.Poslovi.Contains(k) ? Zbir(posle.Teretnice.Where(t => t.Job > 0 && Vazi(t))) : new Dictionary<string, (decimal tara, decimal neto)>();
                var sta = new List<string>();
                if (b.Count == 0) sta.Add("nema aktivne teretnice");
                else
                {
                    var istih = a.Keys.Count(b.ContainsKey);
                    if (istih < Udeo * a.Count) sta.Add("izgubljeno " + (a.Count - istih) + " kola");
                    int aT = a.Values.Count(x => x.tara > 0), bT = b.Values.Count(x => x.tara > 0), aN = a.Values.Count(x => x.neto > 0), bN = b.Values.Count(x => x.neto > 0);
                    if (aT > 0 && bT < Udeo * aT) sta.Add("izgubljena tara");
                    if (aN > 0 && bN < Udeo * aN) sta.Add("izgubljen neto");
                }
                if (sta.Count == 0) continue;
                rez.Add(new GubitakGrupe { Job = j, Koren = k, Grupa = g.Key.Grupa, Potpun = b.Count == 0, Pre = Opis(a.Values), Posle = Opis(b.Values), Sta = string.Join(", ", sta) });
            }
            // zaglavlje: neto i tara koji su bili ispravni (bruto = neto + tara) ne smeju postati prazni ili 0
            foreach (var kv in pre.Zaglavlja)
            {
                var (j, g) = kv.Key; var z = kv.Value;
                if (pre.Otkazani.Contains(j) || posle.Otkazani.Contains(j) || rez.Any(x => x.Job == j && x.Grupa == g)) continue;
                if (!(z.Neto > 0) && !(z.Tara > 0)) continue;
                if (z.Neto.HasValue && z.Tara.HasValue && z.Bruto.HasValue && Math.Abs(z.Bruto.Value - z.Neto.Value - z.Tara.Value) > 0.005m * Math.Max(1m, z.Bruto.Value)) continue;   // K5b: neispravna stara masa se sme isprazniti
                var k = posle.Koren(j);
                var nove = posle.Zaglavlja.Where(x => x.Key.job == k && (k != j || x.Key.grupa == g)).Select(x => x.Value).ToList();
                var bezNeta = z.Neto > 0 && !nove.Any(x => x.Neto > 0); var bezTare = z.Tara > 0 && !nove.Any(x => x.Tara > 0);
                if (!bezNeta && !bezTare) continue;
                // grupa prebačena u drugu grupu istog posla nosi iste mase
                if (k == j && posle.Zaglavlja.TryGetValue((j, 3 - g), out var dr) && dr.Neto == z.Neto && dr.Tara == z.Tara) continue;
                string M(StanjeZaglavlja x) => "neto " + (x?.Neto is decimal n ? T(n) : "–") + " / tara " + (x?.Tara is decimal t ? T(t) : "–") + " t";
                rez.Add(new GubitakGrupe { Job = j, Koren = k, Grupa = g, Pre = M(z), Posle = M(nove.FirstOrDefault()), Sta = (bezNeta ? "izgubljen neto" : "") + (bezNeta && bezTare ? ", " : "") + (bezTare ? "izgubljena tara" : "") + " posla" });
            }
            return rez;
        }
    }

    internal sealed partial class UpisUBazu
    {
        /// <summary>v3.8.4 (A1): priloge čiji bi upis oštetio grupu posla upis u ponovljenom prolazu samo čuva (fajl → posao); null = običan prolaz.</summary>
        private Dictionary<string, int> zadrzaniFajlovi;
        /// <summary>v3.8.4 (A1): teretnice skraćene dokazanom novom verzijom spiska (zbir = red Ukupno, B16) u tekućem mailu.</summary>
        private readonly HashSet<int> skraceneTeretnice = new HashSet<int>();
        /// <summary>v3.8.4 (A1): poslovi koje noćna provera u ponovljenom prolazu ne dira.</summary>
        private readonly HashSet<int> zabranjeniZaPar = new HashSet<int>();

        /// <summary>v3.8.4 (A5, N116): uhvaćen izuzetak u upisu ili proveri para – WARN u log sa tačnim mestom (metoda i red), da greška nikad ne prođe tiho.</summary>
        private void ZabeleziIzuzetak(Exception ex, [System.Runtime.CompilerServices.CallerMemberName] string metoda = "", [System.Runtime.CompilerServices.CallerLineNumber] int red = 0)
        {
            var okvir = (ex.StackTrace ?? "").Split('\n').Select(x => x.Trim()).Where(x => x.Contains("CimProvera")).Take(3).Select(x => System.Text.RegularExpressions.Regex.Replace(x, @"\bSaobracaj\.Agent\.CimProvera\.|\(.*?\)| in .*\\", " "));
            log?.Upozorenje("  uhvaćen izuzetak (" + metoda + ":" + red + "): " + ex.GetType().Name + " – " + ex.Message + " | " + string.Join(" < ", okvir));
        }

        private StanjePoslova StanjeAktivnih()
        {
            var s = new StanjePoslova();
            var stanje = ImaKolonu("tmpJobs", "StanjeGrupe1");
            var prip = ImaKolonu("tmpJobs", "PripojenPoslu");
            var zam = ImaZamenjena();
            using (var cmd = Komanda("SELECT ID, " + (prip ? "ISNULL(PripojenPoslu, 0)" : "0") + ", " + (stanje ? "ISNULL(StanjeGrupe1, ''), ISNULL(StanjeGrupe2, '')" : "'', ''")
                                     + ", BrojKola1, Neto1, Tara1, Bruto1, BrojKola2, Neto2, Tara2, Bruto2 FROM planiranje.tmpJobs WHERE 1 = 1" + Iz()))
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                {
                    var j = r.GetInt32(0);
                    s.Poslovi.Add(j);
                    var p = Convert.ToInt32(r.GetValue(1)); if (p > 0 && p != j) s.Pripojen[j] = p;
                    if (r.GetString(2) == StanjeOtkazano || r.GetString(3) == StanjeOtkazano) s.Otkazani.Add(j);
                    decimal? D(int i) => r.IsDBNull(i) ? (decimal?)null : Convert.ToDecimal(r.GetValue(i), CultureInfo.InvariantCulture);
                    for (int g = 1; g <= 2; g++)
                    {
                        var o = 4 + (g - 1) * 4;
                        s.Zaglavlja[(j, g)] = new StanjeZaglavlja { BrojKola = r.IsDBNull(o) ? (int?)null : Convert.ToInt32(r.GetValue(o)), Neto = D(o + 1), Tara = D(o + 2), Bruto = D(o + 3) };
                    }
                }
            var tt = new Dictionary<int, StanjeTeretnice>();
            using (var cmd = Komanda("SELECT t.ID, t.JobID, ISNULL(t.Grupa, 0), s.BrojKola, ISNULL(s.Tara, 0), ISNULL(s.Neto, 0) FROM planiranje.tmpTeretnica t JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID"
                                     + " WHERE t.JobID IS NOT NULL AND ISNULL(s.Otkacena, 0) = 0" + (zam ? " AND ISNULL(t.Zamenjena, 0) = 0" : "") + Iz("t")))
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                {
                    var id = r.GetInt32(0);
                    if (!tt.TryGetValue(id, out var t)) tt[id] = t = new StanjeTeretnice { Id = id, Job = Convert.ToInt32(r.GetValue(1)), Grupa = Convert.ToInt32(r.GetValue(2)) };
                    var br = r.IsDBNull(3) ? "" : BrojKolaUic.Cifre(Convert.ToString(r.GetValue(3), CultureInfo.InvariantCulture));
                    if (br.Length > 0) t.Kola[br] = (Convert.ToDecimal(r.GetValue(4), CultureInfo.InvariantCulture), Convert.ToDecimal(r.GetValue(5), CultureInfo.InvariantCulture));
                }
            s.Teretnice.AddRange(tt.Values);
            return s;
        }

        /// <summary>v3.8.4 (A1): teretnica je po listu ovog maila prešla u drugi posao, a njen raniji posao nema list sa tim kolima (veza je bila samo pretpostavka).</summary>
        private bool PreseljenaBezLista(StanjeTeretnice t)
        {
            var kola = new HashSet<string>(ZapisiTl(t.Job).Values.SelectMany(z => z.Kola).Select(BrojKolaUic.Cifre).Where(x => x.Length > 0));
            return t.Kola.Keys.Count(kola.Contains) < 0.2 * t.Kola.Count;
        }

        /// <summary>
        /// v3.8.4 (A1): gubici koje ovaj mail sme da napravi – delimičan gubitak kola ili masa kada je to dokazana nova verzija istog lista (ista cela r62), CIT 7
        /// ili skraćen spisak istog fajla čiji zbir odgovara redu „Ukupno“. Grupa bez ijedne aktivne teretnice nikad nije dozvoljena.
        /// </summary>
        private bool DozvoljenGubitak(GubitakGrupe g, MailZaUpis m, StanjePoslova posle)
        {
            if (g.Potpun) return false;
            if (m?.Provera?.Cit7 != null && m.Provera.Cit7.Any(x => x.PrimenjenNaPosao == g.Job || x.PrimenjenNaPosao == g.Koren)) return true;
            if (posle.Teretnice.Any(t => (t.Job == g.Job || t.Job == g.Koren) && skraceneTeretnice.Contains(t.Id))) return true;
            const string uslov = "SELECT DISTINCT KljucPosiljke FROM planiranje.tmpDokument WHERE JobID IN (@a, @b) AND KljucPosiljke LIKE 'r62:%' AND ";
            var moji = new HashSet<string>(Kolona(uslov + "UID = @u AND Sanduce = @s" + Iz(), "@a", g.Job, "@b", g.Koren, "@u", m.Uid, "@s", N(m.Sanduce, 200)), StringComparer.Ordinal);
            return moji.Count > 0 && Kolona(uslov + "NOT (UID = @u AND Sanduce = @s)" + Iz(), "@a", g.Job, "@b", g.Koren, "@u", m.Uid, "@s", N(m.Sanduce, 200)).Any(moji.Contains);
        }

        /// <summary>v3.8.4 (A1): rezultat provere bez zadržanih priloga (deljeni objekti se ne menjaju).</summary>
        private static RezultatProvere BezZadrzanih(RezultatProvere r, Func<string, bool> zadrzan) => new RezultatProvere
        {
            Listovi = r.Listovi.Where(l => !zadrzan(l.Dokument?.Fajl)).ToList(), KopijeListova = r.KopijeListova.Where(l => !zadrzan(l.Dokument?.Fajl)).ToList(),
            Dokumenti = r.Dokumenti.Where(d => !zadrzan(d.Fajl)).ToList(), Cit7 = r.Cit7.Where(x => !zadrzan(x.Fajl)).ToList(),
            NijeImplementirano = r.NijeImplementirano, GreskePravila = r.GreskePravila, OpisPriloga = r.OpisPriloga, UvodDosijea = r.UvodDosijea,
            NovaVerzijaBezIspravki = r.NovaVerzijaBezIspravki, BezDokaza = r.BezDokaza, InterniPosiljalac = r.InterniPosiljalac,
        };

        private bool Zadrzan(string fajl) => zadrzaniFajlovi != null && (zadrzaniFajlovi.ContainsKey("*") || zadrzaniFajlovi.Keys.Any(k => IstiFajl(fajl, k)));

        private void OcistiStanjeMaila()
        {
            posleNajaveMaila.Clear(); istiListIzUid.Clear(); dokumentiMaila.Clear(); priloziMaila.Clear(); noviPosloviMaila.Clear(); grupaDokumenata.Clear(); spiskoviMaila.Clear();
            skraceneTeretnice.Clear(); nevezaniDogadjajiMaila.Clear(); kopijePoMrn.Clear(); zadrzaneTeretnice.Clear(); uputnaSpiska.Clear(); smerMaila.Clear(); poslovPoOznaciLista.Clear();
            pk?.NajbliziNazivi.Clear();
            izvorUpisa = null;
            omZaCuvanje = default;
        }

        /// <summary>v3.8.5 (pregled koda): događaji maila za INTERNO kada mail nije vezan ni za jedan posao. Čista funkcija.</summary>
        internal static string IzostavljeniDogadjaji(IEnumerable<Radionica.Dogadjaj> dogadjaji) =>
            string.Join("; ", (dogadjaji ?? Enumerable.Empty<Radionica.Dogadjaj>()).Where(d => !d.IzPitanja).Select(d => string.Join(" ", new[] { d.Tip, d.Vrednost,
                d.Vreme.HasValue ? d.Vreme.Value.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) : d.VremeTekst, d.MestoTekst }.Where(x => !string.IsNullOrWhiteSpace(x)))).Distinct().Take(15));

        /// <summary>v3.8.5 (B4): prilozi maila samo kao dokumenti – bez posla, teretnice i događaja.</summary>
        private void SacuvajSamoPriloge(MailZaUpis m, IshodUpisa ishod)
        {
            var fajlovi = new List<Prilozi.Prilog>();
            foreach (var (ime, b) in m.Prilozi) fajlovi.AddRange(Prilozi.Raspakivanje.Raspakuj(ime, b, new List<string>()));
            foreach (var f in fajlovi.GroupBy(x => x.Hes).Select(x => x.First()))
            {
                if (Prilozi.Raspakivanje.Ukras(f) != null || Prilozi.Raspakivanje.SopstveniPrimer(f) != null) continue;
                UpisiDokument(m, f, m.Provera?.Dokumenti.Where(d => !d.IzDosijea && IstiFajl(d.Fajl, f.Naziv)).ToList() ?? new List<Model.Dokument>());
                ishod.Dokumenata++;
            }
        }

        /// <summary>
        /// v3.8.4 (A1): upis maila uz proveru grupa pre COMMIT-a. Kada bi upis nekoj grupi odneo teretnicu, taru, neto ili kola: ROLLBACK na početak maila, pa
        /// ponovni upis bez priloga koji pripadaju tom poslu (dokument se čuva i vezuje za posao); ako i tada gubi, upisuju se samo dokumenti. INTERNO „pre / posle“.
        /// </summary>
        private IshodUpisa UpisiMailZasticeno(MailZaUpis m, IshodUpisa ishod)
        {
            zadrzaniFajlovi = null;
            var pre = StanjeAktivnih();
            var stanjaPre = (string.IsNullOrEmpty(FolderStanja) ? new string[0] : new[] { CekajuciDogadjajiNiti.ImeFajla })
                .Select(x => Path.Combine(FolderStanja, x)).Select(x => (fajl: x, pre: File.Exists(x) ? File.ReadAllBytes(x) : null)).ToList();
            var nijeUpisan = false;
            var cit7Pre = m.Provera?.Cit7.Select(x => (x, x.PrimenjenNaPosao)).ToList();
            var javljeno = new List<string>();
            try
            {
                for (int krug = 1; ; krug++)
                {
                    Izvrsi("SAVE TRANSACTION a1_mail");
                    UpisiMail(m, ishod);
                    var posle = StanjeAktivnih();
                    var gubici = ZastitaGrupa.Gubici(pre, posle, PreseljenaBezLista).Where(g => !DozvoljenGubitak(g, m, posle)).ToList();
                    if (gubici.Count == 0) break;
                    foreach (var g in gubici) { javljeno.Add(g.Opis()); log?.Upozorenje("  zaštita grupa (A1): " + g.Opis() + (krug < 3 ? " – upis za taj posao se vraća" : " – i samo sa dokumentima")); }
                    // prilozi maila vezani za pogođene poslove (i preko teretnice)
                    var pogodjeni = new HashSet<int>(gubici.SelectMany(g => new[] { g.Job, g.Koren }));
                    var fajlovi = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    if (dokumentiMaila.Count > 0)
                        using (var cmd = Komanda("SELECT d.ImeFajla, ISNULL(t.JobID, d.JobID) FROM planiranje.tmpDokument d LEFT JOIN planiranje.tmpTeretnica t ON t.ID = d.TeretnicaID WHERE d.ID IN (" + string.Join(",", dokumentiMaila.Distinct()) + ")"))
                        using (var rd = cmd.ExecuteReader())
                            while (rd.Read())
                                if (!rd.IsDBNull(0) && !rd.IsDBNull(1) && (pogodjeni.Contains(Convert.ToInt32(rd.GetValue(1))) || pogodjeni.Contains(posle.Koren(Convert.ToInt32(rd.GetValue(1))))))
                                    fajlovi[rd.GetString(0)] = gubici.Select(g => g.Job).Contains(Convert.ToInt32(rd.GetValue(1))) ? Convert.ToInt32(rd.GetValue(1)) : gubici[0].Job;
                    Izvrsi("ROLLBACK TRANSACTION a1_mail");
                    foreach (var (fajl, sadrzaj) in stanjaPre) { if (sadrzaj != null) File.WriteAllBytes(fajl, sadrzaj); else if (File.Exists(fajl)) File.Delete(fajl); }
                    if (cit7Pre != null) foreach (var (x, p) in cit7Pre) x.PrimenjenNaPosao = p;
                    OcistiStanjeMaila();
                    pre = StanjeAktivnih();   // pregled koda 3.8.4: izmena koju je korisnik u međuvremenu sačuvao na formi nije gubitak ovog maila
                    ishod = new IshodUpisa();
                    promeneMaila = ishod.Promene; ishodUpisa = ishod;
                    if (krug == 3)
                    {
                        // v3.8.5 (B4, N143): ni upis samo sa dokumentima nije prošao – prilozi se čuvaju bez posla, INTERNO umesto izuzetka
                        nijeUpisan = true;
                        SacuvajSamoPriloge(m, ishod);
                        break;
                    }
                    zadrzaniFajlovi = krug == 1 && fajlovi.Count > 0 ? fajlovi : new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["*"] = gubici[0].Job };
                }
                if (javljeno.Count > 0)
                {
                    ishod.InvarijantiZaustavilo++;
                    var t = "Mail nije menjao posao: " + string.Join("; ", javljeno.Distinct()) + " – upis za taj posao je vraćen, "
                            + (nijeUpisan ? "mail nije vezan ni za jedan posao (prilozi su sačuvani bez posla)" : zadrzaniFajlovi.ContainsKey("*") ? "sačuvani su samo dokumenti" : "dokumenti su sačuvani i vezani („" + string.Join("“, „", zadrzaniFajlovi.Keys.Select(Path.GetFileName)) + "“)") + "; proveriti ručno (invarijanta A1, v3.8.4).";
                    if (nijeUpisan && IzostavljeniDogadjaji(m.Dogadjaji) is string izost && izost.Length > 0) t += " Događaji iz maila koji nisu upisani: " + izost + ".";
                    ishod.Interno.Add(t);
                    ishod.Zaustavljeno.Add("zaštita grupa: " + string.Join("; ", javljeno.Distinct()));
                }
                return ishod;
            }
            finally { zadrzaniFajlovi = null; }
        }
    }
}
