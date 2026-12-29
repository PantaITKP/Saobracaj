using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Mail;
using Saobracaj.Agent.CimProvera.Radionica;

namespace Saobracaj.Agent.CimProvera
{
    /// <summary>
    /// v3.1 (PROMPT_v3.1 tačka 3): provera ispravki bez GUI-ja – .msg/.eml iz foldera se obrađuju kao da su stigli u sanduče, po datumu slanja:
    /// <c>Saobracaj.Agent.CimProvera.exe --proveri-folder "C:\…\Testiranje" [dodatni .msg/.eml/folder…] --izlaz &lt;folder&gt; [--zadrzi] [--offline]</c>
    /// - NIKAD ne šalje mail (prazan transport, Slanje.SamoPriprema); odgovor se priprema kao u režimu Live i čuva u odgovor.html;
    /// - upis u planiranje.tmp* sa Izvor = 'Provera'; posle izveštaja ti redovi se BRIŠU (DELETE), osim uz --zadrzi; snimak poslova ostaje u izlazu;
    /// - podfolderi čije ime počinje sa „_“ (_Analiza, _Paket, _Sacuvano_iz_radionice…) se ne uvoze;
    /// - svaki ulazni fajl dobija ishod: obrađen, „nije obrađen“ (greška) ili „nije uvezen“ (razlog) – nikad tiho preskakanje;
    /// - obrada u delovima od po 20 poruka, svaki deo u posebnom procesu (32-bitni proces sa OCR-om), pred-čitanje sa 2 radnika.
    /// Izlaz: &lt;izlaz&gt;\_Analiza\&lt;verzija&gt;\NNN_… (ANALIZA.md, rezultat.json, PRIMER, strane, odgovor.html), INDEKS.md, SAZETAK.md,
    /// rezultati.jsonl, Zbirno_&lt;verzija&gt;.xlsx, poslovi_provera.json i Claude_Provera_&lt;datum&gt;.zip.
    /// </summary>
    internal static class ProveraFoldera
    {
        internal sealed class PosaoRadnika
        {
            /// <summary>v3.3.1 (G1, slučaj A): simulirane ručne izmene (JSON) – primenjuju se pre zadatog maila, samo nad redovima Izvor = 'Provera'.</summary>
            public string Rucno = "";
            public string Koren = "";
            public string PriloziFolder = "";
            public List<string> Kljucevi = new List<string>();
            public bool Online;
            public string Verzija = "";
            public string Kes = "";
            /// <summary>v3.3.4: izvor redova provere – „Provera“ (podrazumevano) ili „Alat“ (druga provera istovremeno, npr. zlatni skup dok traje ponovna obrada arhive).</summary>
            public string Izvor = "Provera";
            public string Analiza = "";
            public bool SamoCitanje;
            /// <summary>v3.2 (0a): čitanje preko Claude API-ja (ključ radnik čita sam iz DPAPI-ja korisnika – nikad u fajlu posla).</summary>
            public bool Api;
            public string ApiFolder = "";
            public int ApiLimit;
        }

        private const string Upotreba = "Upotreba: --proveri-folder <folder ili .msg/.eml>… --izlaz <folder> [--zadrzi] [--nastavi] [--offline] [--deo 20] [--radnika 2] [--api [--api-limit 30]] [--rucno <rucno.json>]";

        /// <summary>
        /// v3.3.1 (G1, PROMPT_v3.3.1 tačka A): ručna izmena u formi tmpJobs, simulirana u proveri – pre maila čiji fajl sadrži <see cref="Pre"/> („UID_1628“)
        /// posao Provera koji odgovara <see cref="Trazi"/> dobija <see cref="Kolone"/> kao ručni unos (poreklo RucnoIzmenjeno = 1, istorija RUCNO).
        /// Menja samo redove Izvor = 'Provera'.
        /// </summary>
        internal sealed class RucnaIzmenaProvere
        {
            public string Pre = "";
            public Dictionary<string, object> Trazi = new Dictionary<string, object>();
            public Dictionary<string, object> Kolone = new Dictionary<string, object>();
        }

        internal static List<RucnaIzmenaProvere> UcitajRucne(string fajl) =>
            string.IsNullOrEmpty(fajl) || !File.Exists(fajl) ? new List<RucnaIzmenaProvere>() : JsonConvert.DeserializeObject<List<RucnaIzmenaProvere>>(File.ReadAllText(fajl, Encoding.UTF8)) ?? new List<RucnaIzmenaProvere>();

        private static object VrednostJson(object v) => v is long l ? (object)(int)l : v is double d ? (object)(decimal)d : v ?? DBNull.Value;

        /// <summary>Primena simulirane ručne izmene (Izvor = 'Provera'); vraća opis za izlaz radnika.</summary>
        internal static string PrimeniRucnu(string konekcija, RucnaIzmenaProvere r)
        {
            if (string.IsNullOrEmpty(konekcija)) return "nema konekcije";
            if (r.Trazi.Keys.Concat(r.Kolone.Keys).Any(k => !Regex.IsMatch(k, @"^[A-Za-z][A-Za-z0-9]{0,40}$"))) return "neispravno ime kolone";
            using (var c = new System.Data.SqlClient.SqlConnection(konekcija))
            {
                c.Open();
                using (var o = c.CreateCommand()) { o.CommandText = "SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;"; o.ExecuteNonQuery(); }
                System.Data.SqlClient.SqlCommand Cmd(System.Data.SqlClient.SqlTransaction tx, string sql, params object[] arg)
                {
                    var cmd = c.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = sql;
                    for (int i = 0; i + 1 < arg.Length; i += 2) cmd.Parameters.AddWithValue((string)arg[i], arg[i + 1] ?? DBNull.Value);
                    return cmd;
                }
                var uslov = string.Join("", r.Trazi.Keys.Select((k, i) => " AND " + k + " = @t" + i));
                var targ = r.Trazi.Values.SelectMany((v, i) => new object[] { "@t" + i, VrednostJson(v) }).ToArray();
                var ids = new List<int>();
                using (var cmd = Cmd(null, "SELECT ID FROM planiranje.tmpJobs WHERE Izvor = '" + IzvorTekuci + "'" + uslov, targ))
                using (var rd = cmd.ExecuteReader()) while (rd.Read()) ids.Add(rd.GetInt32(0));
                if (ids.Count != 1) return "nađeno poslova Provera: " + ids.Count + " (" + string.Join(", ", r.Trazi.Select(x => x.Key + "=" + x.Value)) + ") – ručna izmena nije primenjena";
                var id = ids[0];
                using (var tx = c.BeginTransaction())
                {
                    var kol = r.Kolone.Keys.ToList();
                    var arg = new List<object> { "@id", id };
                    for (int i = 0; i < kol.Count; i++) { arg.Add("@v" + i); arg.Add(VrednostJson(r.Kolone[kol[i]])); }
                    using (var cmd = Cmd(tx, "UPDATE planiranje.tmpJobs SET " + string.Join(", ", kol.Select((k, i) => k + " = @v" + i)) + ", Izmenio = N'admin (simulacija)', Izmenjeno = SYSDATETIME() WHERE ID = @id AND Izvor = '" + IzvorTekuci + "'", arg.ToArray()))
                        cmd.ExecuteNonQuery();
                    foreach (var k in kol)
                    {
                        var v = r.Kolone[k] == null ? null : Convert.ToString(r.Kolone[k], CultureInfo.InvariantCulture);
                        using (var cmd = Cmd(tx, Saobracaj.Common.TmpJobsUpiti.RucnoPoreklo, "@id", id, "@k", k, "@v", v, "@t", "ručni unos: admin (simulacija u proveri)", "@izm", "admin (simulacija)")) cmd.ExecuteNonQuery();
                        using (var cmd = Cmd(tx, Saobracaj.Common.TmpJobsUpiti.RucnoIstorija, "@id", id, "@k", k, "@s", null, "@n", v, "@nap", "ručni unos (simulacija u proveri, " + r.Pre + ")")) cmd.ExecuteNonQuery();
                    }
                    tx.Commit();
                }
                return "posao " + id + ": " + string.Join(", ", r.Kolone.Select(x => x.Key + " = " + x.Value)) + " (ručno, pre " + r.Pre + ")";
            }
        }

        /// <summary>Konekcija za proveru na laptopu: CIMPROVERA_KONEKCIJA, config agenta, ili %LOCALAPPDATA%\Saobracaj\CimProvera\Konekcija.dpapi (DPAPI, trenutni korisnik).</summary>
        internal static string Konekcija(AgentConfig cfg)
        {
            var env = Environment.GetEnvironmentVariable("CIMPROVERA_KONEKCIJA");
            if (!string.IsNullOrWhiteSpace(env)) return env;
            if (!string.IsNullOrWhiteSpace(cfg.Konekcija)) return cfg.Konekcija;
            var f = KonekcijaKorisnika;
            try { return File.Exists(f) ? AgentConfig.Desifruj(File.ReadAllText(f).Trim()) : null; } catch { return null; }
        }

        internal static string KonekcijaKorisnika => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "CimProvera", "Konekcija.dpapi");

        // v3.7.0 (A9): CIMPROVERA_KES = drugi folder keša (OCR, prilozi i API keš u susednom „api_kes“) – merenje bez keša, ne dira keš testova (R-L610)
        internal static string KesKorisnika => Environment.GetEnvironmentVariable("CIMPROVERA_KES") is string k && k.Trim().Length > 0 ? k.Trim()
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "CimProvera", "kes");

        /// <summary>Ulazni fajlovi: .msg/.eml u folderu (i podfolderima čije ime ne počinje sa „_“), ili zadat fajl.</summary>
        internal static List<string> UlazniFajlovi(IEnumerable<string> ulazi, List<(string fajl, string razlog)> neuvezeni)
        {
            var rez = new List<string>();
            void Folder(string d)
            {
                foreach (var f in Directory.GetFiles(d).Where(f => Regex.IsMatch(f, @"(?i)\.(msg|eml)$")).OrderBy(f => f, StringComparer.OrdinalIgnoreCase)) rez.Add(f);
                foreach (var p in Directory.GetDirectories(d).Where(p => !Path.GetFileName(p).StartsWith("_", StringComparison.Ordinal)).OrderBy(p => p, StringComparer.OrdinalIgnoreCase)) Folder(p);
            }
            foreach (var u in ulazi)
            {
                if (Directory.Exists(u)) Folder(u);
                else if (File.Exists(u)) rez.Add(u);
                else neuvezeni.Add((u, "ne postoji"));
            }
            return rez.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>v3.3.4: izvor redova ove provere (--izvor Alat | Provera).</summary>
        [ThreadStatic] internal static string IzvorP;
        internal static string IzvorTekuci => string.IsNullOrEmpty(IzvorP) ? UpisUBazu.IzvorProvera : IzvorP;

        public static int Pokreni(AgentConfig cfg, Log log, List<string> a)
        {
            string Op(string k) { var i = a.IndexOf(k); if (i < 0 || i + 1 >= a.Count) return null; var v = a[i + 1]; a.RemoveRange(i, 2); return v; }
            var izlaz = Op("--izlaz");
            // v3.3.4: --izvor Alat – druga provera istovremeno sa ponovnom obradom arhive (redovi Izvor = 'Alat'; CimRadionica je ukinuta u 3.1)
            var izvorArg = Op("--izvor");
            IzvorP = string.Equals(izvorArg, UpisUBazu.IzvorAlat, StringComparison.OrdinalIgnoreCase) ? UpisUBazu.IzvorAlat : UpisUBazu.IzvorProvera;
            var velicina = int.TryParse(Op("--deo"), out var vd) && vd > 0 ? vd : 20;
            var radnika = int.TryParse(Op("--radnika"), out var rn) && rn > 0 ? Math.Min(rn, 4) : 2;
            var zadrzi = a.Remove("--zadrzi");
            // v3.4.0 (F0.6, UID 3841): --cekaj-server <folder logova servera> – pre svakog maila čeka kraj prolaza servera (danju testovi ne pišu dok server obrađuje mail)
            var cekaj = Op("--cekaj-server");
            if (!string.IsNullOrEmpty(cekaj)) Environment.SetEnvironmentVariable(CekajServerVar, cekaj);
            // v3.2.5 (G4 test): --nastavi – redovi Provera ranije provere se NE brišu na početku (nastavak na postojeće poslove Provera)
            var nastavi = a.Remove("--nastavi");
            var online = !a.Remove("--offline");
            // v3.2 (0a): --api = čitanje slabo čitljivih strana preko Claude API-ja (ključ iz %LOCALAPPDATA%\Saobracaj\CimProvera\ApiKljuc.dpapi)
            var apiLimit = int.TryParse(Op("--api-limit"), out var al) && al > 0 ? al : 600;
            var api = a.Remove("--api");
            // v3.3.1 (G1): simulirane ručne izmene između mailova (zlatni skup, slučaj A)
            var rucno = Op("--rucno");
            if (rucno != null) rucno = Path.GetFullPath(rucno);
            var ulazi = a.Skip(1).Where(x => !x.StartsWith("--", StringComparison.Ordinal)).ToList();
            if (izlaz == null || ulazi.Count == 0) { Console.Error.WriteLine(Upotreba); return 1; }
            izlaz = Path.GetFullPath(izlaz);
            Directory.CreateDirectory(izlaz);
            var verzija = RezultatJson.VerzijaPrograma;
            if (api && string.IsNullOrEmpty(AgentConfig.ApiKljucIzFajla())) { Console.Error.WriteLine("--api: ključ nije učitan (" + AgentConfig.ApiKljucKorisnika + ") – prvo --postavi-api-kljuc."); return 1; }
            var apiFolder = api ? Path.Combine(izlaz, "_API") : "";
            if (api && Directory.Exists(Path.Combine(apiFolder, "api"))) Directory.Delete(Path.Combine(apiFolder, "api"), true);   // brojač i dnevnik ove provere; keš odgovora ostaje
            // v3.2.1 (tačka 7): neispravni zapisi u kešu odgovora se brišu (u kešu je samo odgovor ispravnog oblika)
            if (api) { var obrisano = Saobracaj.Agent.CimProvera.Citanje.CitanjeApi.OcistiKes(Path.Combine(Path.GetDirectoryName(KesKorisnika) ?? KesKorisnika, "api_kes")); Console.WriteLine("API keš: obrisano neispravnih zapisa " + obrisano + "."); }
            var konekcija = online ? Konekcija(cfg) : null;
            if (online && string.IsNullOrEmpty(konekcija)) { Console.Error.WriteLine("Konekcija nije podešena (CIMPROVERA_KONEKCIJA ili " + KonekcijaKorisnika + "). Za proveru bez upisa: --offline."); return 1; }
            try { Prilozi.WordUPdf.UcitajKljuc(); } catch { }
            if (!Prilozi.WordUPdf.KljucUcitan) Console.Error.WriteLine("UPOZORENJE: Syncfusion ključ nije učitan – Word prilozi idu na ručnu proveru.");
            var sw = Stopwatch.StartNew();

            // 0. prethodni podaci provere (Izvor = 'Provera') se brišu – svaka provera počinje od praznog stanja
            if (online && !nastavi) RadniProstor.ObrisiTmpPodatke(konekcija, null, IzvorTekuci);
            // v3.2.3 (B6): prilozi po poslu ove provere su u <izlaz>\_Prilozi (nikad produkcioni share); ranija provera se briše jer su ID-jevi novi
            var priloziProvere = Path.Combine(izlaz, "_Prilozi");
            if (online && Directory.Exists(priloziProvere)) Directory.Delete(priloziProvere, true);

            // 1. uvoz – svaki fajl dobija ishod
            var koren = Path.Combine(izlaz, "radni");
            if (Directory.Exists(koren)) Directory.Delete(koren, true);
            var rp = RadniProstor.Otvori(koren);
            var neuvezeni = new List<(string fajl, string razlog)>();
            var fajlovi = UlazniFajlovi(ulazi, neuvezeni);
            foreach (var f in fajlovi)
            {
                var greske = new List<string>();
                var pre = rp.Indeks.Stavke.Count;
                var nove = rp.Uvezi(new[] { f }, greske);
                if (greske.Count > 0) neuvezeni.Add((f, string.Join("; ", greske)));
                else if (nove.Count == 0) neuvezeni.Add((f, "ista poruka (isti Message-ID) je već uvezena iz drugog fajla – obrađuje se jednom"));
            }
            rp = RadniProstor.Otvori(koren);
            var stavke = rp.Hronoloski();
            Console.WriteLine("Uvezeno " + stavke.Count + " poruka iz " + fajlovi.Count + " fajlova; nije uvezeno: " + neuvezeni.Count + ". Verzija " + verzija + (online ? ", upis Izvor = '" + IzvorTekuci + "'" : ", offline (bez upisa)") + (api ? ", API uključen (" + cfg.ApiModel + ", najviše " + apiLimit + " strana)" : "") + ".");
            foreach (var (f, r) in neuvezeni) Console.WriteLine("  NIJE UVEZEN: " + Path.GetFileName(f) + " – " + r);

            // 2. pred-čitanje (OCR u keš) sa više radnika, pa hronološka obrada jednim radnikom po delu
            if (radnika > 1 && stavke.Count > 1)
            {
                var grupe = stavke.Select((s, i) => (s, i)).GroupBy(x => x.i % radnika).Select(g => g.Select(x => x.s.Kljuc).ToList()).ToList();
                var procesi = grupe.Select(g => PokreniRadnika(new PosaoRadnika { Koren = koren, Kljucevi = g, Online = online, Verzija = verzija, Kes = KesKorisnika, Izvor = IzvorTekuci, SamoCitanje = true, Api = api, ApiFolder = apiFolder, ApiLimit = apiLimit }, konekcija, l => { }, false)).ToList();
                foreach (var p in procesi) p.WaitForExit();
                Console.WriteLine("Pred-čitanje: " + stavke.Count + " poruka, " + radnika + " radnika (" + sw.Elapsed.ToString(@"hh\:mm\:ss") + ")");
            }
            int n = 0;
            for (int i = 0; i < stavke.Count; i += velicina)
            {
                var deo = stavke.Skip(i).Take(velicina).ToList();
                var posao = new PosaoRadnika { Koren = koren, Kljucevi = deo.Select(x => x.Kljuc).ToList(), Online = online, Verzija = verzija, Kes = KesKorisnika, Izvor = IzvorTekuci, Analiza = izlaz, PriloziFolder = Path.Combine(izlaz, "_Prilozi"), Api = api, ApiFolder = apiFolder, ApiLimit = apiLimit, Rucno = rucno ?? "" };
                var javljeni = new HashSet<string>();
                var p = PokreniRadnika(posao, konekcija, l =>
                {
                    if (l.StartsWith("OBRADJUJEM ", StringComparison.Ordinal)) { Console.WriteLine("  obrađujem: " + l.Substring(l.IndexOf('|') + 1).Trim()); return; }
                    if (l.StartsWith("RUCNO ", StringComparison.Ordinal)) { Console.WriteLine("  ručna izmena (simulacija): " + l.Substring(6)); return; }
                    var m = Regex.Match(l, @"^(?:OK|GRESKA) (.+?) \| ");
                    if (m.Success) { javljeni.Add(m.Groups[1].Value); n++; Console.WriteLine(n + "/" + stavke.Count + " [" + sw.Elapsed.ToString(@"hh\:mm\:ss") + "] " + l); }
                }, true);
                p.WaitForExit();
                var neuspeh = p.ExitCode == 0 ? null : "radnik je završio sa kodom " + p.ExitCode;
                foreach (var s in RadniProstor.ZabeleziNeobradjene(koren, posao.Kljucevi, javljeni, verzija, neuspeh, online, true))
                { n++; Console.WriteLine(n + "/" + stavke.Count + " NIJE OBRAĐEN " + s.Naslov + " | " + s.Odluka); }
            }

            // 3. zbirno: INDEKS, SAŽETAK (+ neuvezeni), Excel
            rp = RadniProstor.Otvori(koren);
            Analiza.ZbirnoIzFoldera(izlaz, verzija);
            var baza = Path.Combine(izlaz, "_Analiza", RadniProstor.BezbednoIme(verzija, 30));
            DopuniSazetak(baza, neuvezeni, fajlovi.Count);
            string excel = null;
            try { excel = Zbirno.Sacuvaj(rp, verzija); } catch (Exception ex) { Console.Error.WriteLine("Zbirni Excel nije napravljen: " + ex.Message); }

            // 4. snimak poslova (Izvor = 'Provera') pre brisanja
            string snimak = null;
            if (online)
                try { snimak = SnimiPoslove(konekcija, izlaz); }
                catch (Exception ex) { Console.Error.WriteLine("Snimak poslova nije napravljen: " + ex.Message); }

            // 5. paket za Claude (tačka 4: analize, PRIMER-i, odgovor, originali do 300 MB)
            var folderi = Directory.Exists(baza) ? Directory.GetDirectories(baza).Where(d => Regex.IsMatch(Path.GetFileName(d), @"^\d{3,}_")).OrderBy(d => d, StringComparer.Ordinal).ToList() : new List<string>();
            var zip = Path.Combine(izlaz, "Claude_Provera_" + DateTime.Now.ToString("yyyy-MM-dd_HHmm", CultureInfo.InvariantCulture) + ".zip");
            var dnevnikApi = api ? Path.Combine(apiFolder, "api", "dnevnik.jsonl") : null;
            var zajednicki = new[] { Path.Combine(baza, "INDEKS.md"), Path.Combine(baza, "SAZETAK.md"), Path.Combine(baza, "rezultati.jsonl"), excel, snimak, dnevnikApi }.Where(x => x != null && File.Exists(x)).ToList();
            if (api)
            {
                var (st, ul, iz) = Citanje.CitanjeApi.Brojac(apiFolder, DateTime.Today);
                var (ku, kc) = Citanje.CitanjeApi.BrojacKesa(apiFolder, DateTime.Today);
                Console.WriteLine("API: poslato strana " + st + ", tokena ulaz " + ul + " / izlaz " + iz + " / upis u keš " + ku + " / čitanje iz keša " + kc + "; dnevnik: " + dnevnikApi);
            }
            var napomene = PaketClaude.Napravi(zip, "CimProvera " + verzija + " – provera foldera (" + string.Join(", ", ulazi) + ")", folderi, zajednicki, PaketClaude.EmlIzAnalize);
            Console.WriteLine("Paket: " + zip + " (" + (new FileInfo(zip).Length / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB)" + (napomene.Count > 0 ? "; " + string.Join("; ", napomene) : ""));

            // 6. brisanje redova provere (Izvor = 'Provera')
            if (online && !zadrzi)
            {
                var pre = BrojRedova(konekcija);
                RadniProstor.ObrisiTmpPodatke(konekcija, null, IzvorTekuci);
                Console.WriteLine("Obrisani redovi Izvor = '" + IzvorTekuci + "': " + string.Join(", ", pre.Select(kv => kv.Key + " " + kv.Value)));
            }
            Console.WriteLine("Gotovo (" + sw.Elapsed.ToString(@"hh\:mm\:ss") + "): " + baza);
            return rp.Neuspeli(verzija).Count > 0 || neuvezeni.Count > 0 ? 2 : 0;
        }

        internal const string CekajServerVar = "CIMPROVERA_CEKAJ_SERVER";

        /// <summary>
        /// v3.4.0 (F0.6): server obrađuje mail kada je u poslednjim redovima loga „obrađujem: UID“ (ili „– obrada:“) posle poslednjeg „Kraj: obrađeno“,
        /// ili kada je prolaz počeo („INBOX“ / „početak“) a nije završen. Čista funkcija (test V340).
        /// </summary>
        internal static bool ServerObradjuje(IList<string> poslednjiRedovi)
        {
            if (poslednjiRedovi == null || poslednjiRedovi.Count == 0) return false;
            for (int i = poslednjiRedovi.Count - 1; i >= 0; i--)
            {
                var l = poslednjiRedovi[i] ?? "";
                if (l.IndexOf("Kraj: obra", StringComparison.Ordinal) >= 0) return false;
                if (l.IndexOf("obrađujem: UID", StringComparison.Ordinal) >= 0 || l.IndexOf("– obrada: Message-ID", StringComparison.Ordinal) >= 0 || l.IndexOf("upis u bazu", StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        /// <summary>v3.4.0 (F0.6): čeka (najviše 15 min) da server završi tekući mail; log servera {folder}\CimProvera-yyyyMMdd.log.</summary>
        internal static void CekajServer(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return;
            var kraj = DateTime.Now.AddMinutes(15);
            while (DateTime.Now < kraj)
            {
                List<string> redovi;
                try
                {
                    var f = Path.Combine(folder, "CimProvera-" + DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log");
                    if (!File.Exists(f)) return;
                    using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        fs.Seek(Math.Max(0, fs.Length - 16384), SeekOrigin.Begin);
                        using (var sr = new StreamReader(fs, Encoding.UTF8)) redovi = sr.ReadToEnd().Split('\n').Select(x => x.TrimEnd('\r')).Where(x => x.Length > 0).ToList();
                    }
                }
                catch (IOException) { return; }
                catch (UnauthorizedAccessException) { return; }
                if (!ServerObradjuje(redovi.Skip(Math.Max(0, redovi.Count - 60)).ToList())) return;
                Console.WriteLine("CEKAM server obrađuje mail – pauza 10 s");
                System.Threading.Thread.Sleep(10000);
            }
        }

        /// <summary>
        /// v3.8.4 (A4, N121 – 5813: zlatni skup prolazi, a posao padne na sledećem mailu): aktivne teretnice svake grupe posle svakog maila (samo promene), u
        /// stanje_po_mailu.jsonl. Grupa koja je ostala bez aktivne teretnice ima red sa 0 kola. Proveri-ZlatniSkup.ps1 stavka „posle“ poredi stanje posle datog maila.
        /// </summary>
        private static void StanjePosleMaila(string konekcija, string fajl, StavkaProstora s, Dictionary<string, string> ranije)
        {
            var sada = new Dictionary<string, string>();
            using (var k = new System.Data.SqlClient.SqlConnection(konekcija))
            using (var c = new System.Data.SqlClient.SqlCommand("SET ARITHABORT ON", k))
            {
                k.Open(); c.ExecuteNonQuery();
                c.CommandText = @"SELECT j.ID, ISNULL(j.KljucPosiljke, ''), ISNULL(j.PripojenPoslu, 0), t.Grupa, COUNT(DISTINCT t.ID), COUNT(x.ID), ISNULL(SUM(x.Tara), 0), ISNULL(SUM(x.Neto), 0)
FROM planiranje.tmpJobs j LEFT JOIN planiranje.tmpTeretnica t ON t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 LEFT JOIN planiranje.tmpTeretnicaStavke x ON x.BrojTeretnice = t.ID
WHERE j.Izvor = @i GROUP BY j.ID, j.KljucPosiljke, j.PripojenPoslu, t.Grupa";
                c.Parameters.AddWithValue("@i", IzvorTekuci);
                using (var r = c.ExecuteReader())
                    while (r.Read())
                    {
                        var g = r.IsDBNull(3) ? 0 : Convert.ToInt32(r.GetValue(3));
                        sada[r.GetValue(0) + "|" + g] = JsonConvert.SerializeObject(new { posao = r.GetInt32(0), kljuc = r.GetString(1), pripojen = Convert.ToInt32(r.GetValue(2)), grupa = g,
                            teretnica = Convert.ToInt32(r.GetValue(4)), kola = Convert.ToInt32(r.GetValue(5)), tara = Convert.ToDecimal(r.GetValue(6)), neto = Convert.ToDecimal(r.GetValue(7)) });
                    }
            }
            var red = new List<string>();
            foreach (var x in sada) if (!ranije.TryGetValue(x.Key, out var st) || st != x.Value) red.Add(x.Value);
            foreach (var x in ranije.Where(x => !sada.ContainsKey(x.Key) && !x.Key.EndsWith("|0", StringComparison.Ordinal)))
            {
                var d = Newtonsoft.Json.Linq.JObject.Parse(x.Value);
                if ((int)d["kola"] == 0 && (int)d["teretnica"] == 0) { sada[x.Key] = x.Value; continue; }
                d["teretnica"] = 0; d["kola"] = 0; d["tara"] = 0; d["neto"] = 0;
                sada[x.Key] = d.ToString(Formatting.None); red.Add(sada[x.Key]);
            }
            ranije.Clear(); foreach (var x in sada) ranije[x.Key] = x.Value;
            File.AppendAllText(fajl, "{\"mail\":" + JsonConvert.SerializeObject(Path.GetFileNameWithoutExtension(string.IsNullOrEmpty(s.Putanja) ? s.Fajl ?? "" : s.Putanja)) + ",\"naslov\":" + JsonConvert.SerializeObject(s.Naslov ?? "")
                + ",\"grupe\":[" + string.Join(",", red) + "]}\n", new UTF8Encoding(false));
        }

        /// <summary>Radnik provere (poseban proces): obrađuje zadate poruke hronološki; javlja „OBRADJUJEM“, „OK“, „GRESKA“ na izlaz.</summary>
        public static int Radnik(string posaoFajl)
        {
            var posao = JsonConvert.DeserializeObject<PosaoRadnika>(File.ReadAllText(posaoFajl, Encoding.UTF8));
            IzvorP = string.IsNullOrEmpty(posao.Izvor) ? UpisUBazu.IzvorProvera : posao.Izvor;
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
            Slanje.Transport = (c, m) => { };   // nikad SMTP
            Slanje.SamoPriprema = true;
            try { Prilozi.WordUPdf.UcitajKljuc(); } catch { }
            var rp = RadniProstor.Otvori(posao.Koren);
            var pa = new PodesavanjaAlata
            {
                Online = posao.Online, Konekcija = posao.Online ? Environment.GetEnvironmentVariable("CIMPROVERA_KONEKCIJA") : null,
                Verzija = posao.Verzija, KesFolder = posao.Kes, Izvor = string.IsNullOrEmpty(posao.Izvor) ? UpisUBazu.IzvorProvera : posao.Izvor,
                Api = posao.Api, ApiFolder = posao.ApiFolder, ApiLimit = posao.ApiLimit, PriloziFolder = posao.Online ? posao.PriloziFolder ?? "" : "", ApiKesFolder = posao.Api ? Path.Combine(Path.GetDirectoryName(posao.Kes) ?? posao.Kes, "api_kes") : "",
            };
            var stanja = new Dictionary<string, string>();   // v3.8.4 (A4)
            var rucne = posao.SamoCitanje || !posao.Online ? new List<RucnaIzmenaProvere>() : UcitajRucne(posao.Rucno);
            using (var rad = new RadnikObrade(rp, pa))
                foreach (var s in rp.Hronoloski().Where(x => posao.Kljucevi.Contains(x.Kljuc)))
                {
                    // v3.3.1 (G1): ručna izmena pre ovog maila (Izvor = 'Provera')
                    foreach (var ri in rucne.Where(x => x.Pre.Length > 0 && new[] { s.Fajl, s.Izvor, s.Putanja }.Any(f => (f ?? "").IndexOf(x.Pre, StringComparison.OrdinalIgnoreCase) >= 0)).ToList())
                    {
                        string opis;
                        try { opis = PrimeniRucnu(pa.Konekcija, ri); } catch (Exception ex) { opis = "greška: " + ex.Message.Replace('\n', ' '); }
                        Console.WriteLine("RUCNO " + opis);
                        rucne.Remove(ri);
                    }
                    if (posao.SamoCitanje)
                    {
                        try { rad.Procitaj(s); Console.WriteLine("CITANO " + s.Kljuc + " | "); }
                        catch (Exception ex) { Console.WriteLine("CITANJE-GRESKA " + s.Kljuc + " | " + ex.Message.Replace('\n', ' ')); }
                        continue;
                    }
                    CekajServer(Environment.GetEnvironmentVariable(CekajServerVar));   // v3.4.0 (F0.6): upis samo dok server ne obrađuje mail
                    Console.WriteLine("OBRADJUJEM " + s.Kljuc + " | " + rp.Rb(s).ToString("000") + " " + s.Naslov);
                    try
                    {
                        var r = rad.Obradi(s);
                        r.Json["arhiva"] = Path.Combine(rp.Poruke, s.Fajl);   // originali za paket za Claude
                        rp.Sacuvaj();
                        var nit = rp.Niti().FirstOrDefault(x => x.Contains(s));
                        var i = nit?.IndexOf(s) ?? -1;
                        Analiza.Napisi(posao.Analiza, posao.Verzija, rp.Rb(s), r, i > 0 ? nit[i - 1].Naslov : null, nit != null && i >= 0 && i < nit.Count - 1 ? nit[i + 1].Naslov : null);
                        File.WriteAllText(Path.Combine(Analiza.Folder(posao.Analiza, posao.Verzija, rp.Rb(s), s), "odgovor.html"), RadnikObrade.OdgovorHtml(s, r.Obrada), new UTF8Encoding(false));
                        Console.WriteLine("OK " + s.Kljuc + " | " + s.Odluka);
                        if (posao.Online) try { StanjePosleMaila(pa.Konekcija, Path.Combine(posao.Analiza, "stanje_po_mailu.jsonl"), s, stanja); }
                            catch (Exception ex) { Console.WriteLine("STANJE-GRESKA " + s.Kljuc + " | " + ex.Message.Replace('\n', ' ')); }
                    }
                    catch (Exception ex)
                    {
                        try { var f = rp.ZabeleziNeuspeh(s, posao.Verzija, Stanje.GreskaOkruzenja(ex) ?? ex.GetType().Name + ": " + ex.Message, posao.Online); rp.Sacuvaj(); Analiza.NapisiNeuspeh(posao.Analiza, posao.Verzija, rp.Rb(s), s, f); }
                        catch { }
                        Console.WriteLine("GRESKA " + s.Kljuc + " | " + ex.Message.Replace('\n', ' '));
                    }
                }
            return 0;
        }

        private static Process PokreniRadnika(PosaoRadnika posao, string konekcija, Action<string> red, bool cekajIzlaz)
        {
            var fajl = Path.Combine(Path.GetTempPath(), "cimprovera-provera-" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(fajl, JsonConvert.SerializeObject(posao), new UTF8Encoding(false));
            var psi = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "--proveri-folder-radnik \"" + fajl + "\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            };
            if (!string.IsNullOrEmpty(konekcija)) psi.EnvironmentVariables["CIMPROVERA_KONEKCIJA"] = konekcija;   // nikad u argumentima ni fajlu posla
            psi.EnvironmentVariables["OMP_THREAD_LIMIT"] = "1";
            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.OutputDataReceived += (s, e) => { if (e.Data != null) red(e.Data); };
            p.ErrorDataReceived += (s, e) => { if (e.Data != null && e.Data.Trim().Length > 0 && !e.Data.StartsWith("Info in ", StringComparison.Ordinal) && !e.Data.StartsWith("Detected ", StringComparison.Ordinal)) Console.Error.WriteLine("  [radnik] " + e.Data); };
            p.Exited += (s, e) => { try { File.Delete(fajl); } catch { } };
            p.Start();
            try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
            p.BeginOutputReadLine(); p.BeginErrorReadLine();
            return p;
        }

        /// <summary>SAŽETAK: odeljak „Nisu uvezeni“ – svaki ulazni fajl ima ishod.</summary>
        private static void DopuniSazetak(string baza, List<(string fajl, string razlog)> neuvezeni, int fajlova)
        {
            var f = Path.Combine(baza, "SAZETAK.md");
            if (!File.Exists(f)) return;
            var sb = new StringBuilder(File.ReadAllText(f, Encoding.UTF8));
            sb.AppendLine().AppendLine("## Ulazni fajlovi: " + fajlova + "; nisu uvezeni: " + neuvezeni.Count).AppendLine();
            if (neuvezeni.Count == 0) sb.AppendLine("Svi fajlovi su uvezeni.");
            else { sb.AppendLine("| Fajl | Razlog |").AppendLine("|---|---|"); foreach (var (x, r) in neuvezeni) sb.AppendLine("| " + Path.GetFileName(x).Replace("|", "\\|") + " | " + r.Replace("|", "\\|") + " |"); }
            File.WriteAllText(f, sb.ToString(), new UTF8Encoding(false));
        }

        private static readonly string[] Tabele = { "tmpJobs", "tmpJobsPolje", "tmpJobsIstorija", "tmpJobsDogadjaj", "tmpTeretnica", "tmpTeretnicaStavke", "tmpDokument" };

        private static Dictionary<string, int> BrojRedova(string konekcija)
        {
            var rez = new Dictionary<string, int>();
            using (var c = UpisUBazu.Otvori(konekcija))
                foreach (var t in Tabele)
                    using (var cmd = new System.Data.SqlClient.SqlCommand("SELECT COUNT(*) FROM planiranje." + t + " WHERE Izvor = '" + IzvorTekuci + "'", c))
                        rez[t] = Convert.ToInt32(cmd.ExecuteScalar());
            return rez;
        }

        /// <summary>Snimak poslova provere (tmpJobs, teretnice, broj stavki, događaji) u poslovi_provera.json – za izveštaj „bilo → sada“ posle brisanja.</summary>
        private static string SnimiPoslove(string konekcija, string izlaz)
        {
            // v3.2.4 (H): isti snimak kao poslovi_agent.json (Baza.SnimakPoslova)
            return SnimakPoslova.Sacuvaj(SnimakPoslova.Napravi(konekcija, IzvorTekuci), Path.Combine(izlaz, "poslovi_provera.json"));
        }

    }
}
