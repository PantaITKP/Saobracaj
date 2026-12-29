using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using MimeKit;
using Newtonsoft.Json;
using Saobracaj.Common.NT;

namespace Saobracaj.Agent.CimProvera.NT
{
    /// <summary>
    /// NT1 (F5): punjenje planiranje.tmpNT* iz arhive (samo čitanje arhive, bez slanja poruka, idempotentno – isti fajl = 0 novih redova).
    ///   --nt-arhiva [--suvo] [--od 2026-11-25] [--do 2026-12-31] [--uid 3395,3461] [--min-uid N] [--arhiva &lt;folder&gt;] [--izlaz &lt;folder&gt;] [--limit N]
    ///        --min-uid: samo mailovi sa UID ≥ N (dopuna posle noćnog punjenja – ne čita se cela arhiva)
    ///   --nt-arhiva --obrisi-proveru   (briše probne redove, Izvor Provera)
    ///   --nt-arhiva --preracunaj [--suvo] [--osvezi --uid-fajl &lt;fajl&gt; | --uid …] [--izlaz &lt;folder&gt;]
    ///        ponovno poređenje svih pošiljki Agent + Arhiva po važećim pravilima, u jednoj transakciji (--suvo = ROLLBACK), bez poruka;
    ///        --osvezi ponovo čita mailove i dopunjuje samo koleta naimenovanja EX-a (odluka 2); pošiljke sa istim dokumentom se spajaju (tačka 7)
    /// --suvo piše Izvor = 'Provera' (poseban bazen pošiljki, ključ „PROVERA|…“) – pregled crvenih pre pravog upisa (Izvor = 'Arhiva').
    /// Proces radi sa prioritetom BelowNormal i čeka dok rade testovi (vstest/testhost) drugog razgovora.
    /// </summary>
    internal static class NtArhiva
    {
        public const string ArhivaPodrazumevano = @"\\192.168.1.6\Cloude\Agenti\CimProvera\arhiva\INBOX";

        public static int Pokreni(AgentConfig cfg, Log log, List<string> a)
        {
            Func<string, string> arg = n => { var i = a.IndexOf(n); return i > 0 && i + 1 < a.Count ? a[i + 1] : null; };
            try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
            if (a.Contains("--preracunaj")) return Preracunaj(cfg, log, a, arg);
            Func<string, List<long>> uidovi = s => (s ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(long.Parse).ToList();
            var konekcija = cfg.Konekcija;   // Program: ProveraFoldera.Konekcija (laptop: Konekcija.dpapi korisnika)
            if (string.IsNullOrEmpty(konekcija)) { Console.WriteLine("NT arhiva: nema konekcije (Konekcija.dpapi)"); return 2; }
            var suvo = a.Contains("--suvo");
            var izvor = suvo ? "Provera" : "Arhiva";
            var pragovi = NtPragovi.IzPodesavanja(k => System.Configuration.ConfigurationManager.AppSettings[k]);
            using (var baza = new NtBaza(konekcija, izvor, pragovi, s => { Console.WriteLine("WARN " + s); log?.Upozorenje(s); }))
            {
                if (!baza.ImaTabele()) { Console.WriteLine("NT arhiva: nema tabela planiranje.tmpNT* (OP_940, OP_943)"); return 2; }
                baza.Proba = a.Contains("--proba");   // v3.8.4 (C6): pravi bazen, ROLLBACK – pokazuje premeštanje dokumenata po poziciji
                if (baza.Proba && uidovi(arg("--uid")).Count == 0) { Console.WriteLine("NT arhiva: --proba radi samo uz --uid"); return 2; }
                if (a.Contains("--obrisi-proveru")) { Console.WriteLine("Obrisano probnih pošiljki: " + baza.ObrisiProveru()); return 0; }

                var folder = arg("--arhiva") ?? ArhivaPodrazumevano;
                var od = ParseDatum(arg("--od")) ?? new DateTime(2026, 11, 25);
                var doD = ParseDatum(arg("--do"));
                var limit = int.TryParse(arg("--limit"), out var l) ? l : int.MaxValue;
                var izlaz = arg("--izlaz") ?? Path.Combine(Environment.CurrentDirectory, "nt_arhiva_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + (suvo ? "_suvo" : ""));
                Directory.CreateDirectory(izlaz);
                var uids = uidovi(arg("--uid"));
                var minUid = long.TryParse(arg("--min-uid"), out var mu) ? mu : 0;

                var fajlovi = Directory.GetFiles(folder, "*.eml")
                    .Select(f => new { f, uid = long.TryParse(Path.GetFileNameWithoutExtension(f), out var u) ? u : -1 })
                    .Where(x => x.uid >= 0 && x.uid >= minUid && (uids.Count == 0 || uids.Contains(x.uid))).OrderBy(x => x.uid).ToList();
                Console.WriteLine("NT arhiva (" + izvor + "): " + fajlovi.Count + " fajlova u " + folder + ", od " + od.ToString("dd.MM.yyyy"));
                var jsonl = Path.Combine(izlaz, "nt_arhiva.jsonl");
                var dirnute = new HashSet<int>();
                int obradjeno = 0, zaNt = 0, gresaka = 0;
                var sw = Stopwatch.StartNew();
                using (var ocr = NtMail.NoviOcr(cfg))
                using (var w = new StreamWriter(jsonl, true, new UTF8Encoding(false)))
                {
                    foreach (var x in fajlovi)
                    {
                        if (zaNt >= limit) break;
                        if (uids.Count == 0) CekajTestove();   // pravo punjenje čeka; --uid (nekoliko mailova za proveru) ne
                        byte[] eml;
                        try { eml = File.ReadAllBytes(x.f); } catch (Exception ex) { Console.WriteLine("UID " + x.uid + ": nije pročitan (" + ex.Message + ")"); gresaka++; continue; }
                        obradjeno++;
                        if (uids.Count == 0 && !PrviFilter(eml, od, doD)) continue;
                        var t0 = sw.ElapsedMilliseconds;
                        try
                        {
                            var u = NtMail.IzEml(eml, x.uid, ocr, s => Console.WriteLine("  " + s), true);
                            if (u == null) continue;
                            if (uids.Count == 0 && u.Primljeno.HasValue && (u.Primljeno.Value < od || (doD.HasValue && u.Primljeno.Value >= doD.Value.AddDays(1)))) continue;
                            zaNt++;
                            var upisi = baza.Upisi(u);
                            foreach (var r in upisi) dirnute.Add(r.PosiljkaID);
                            var red = new
                            {
                                uid = x.uid, naslov = u.Naslov, primljeno = u.Primljeno, dokumenata = u.Dokumenti.Count, ms = sw.ElapsedMilliseconds - t0,
                                posiljke = upisi.Select(r => new { id = r.PosiljkaID, kljuc = r.Kljuc, nova = r.Nova, novih = r.NovihDokumenata, noviNT = r.NoviNT.Select(n => n.LRN), status = r.Rezultat?.Status, crvenih = r.Rezultat?.Crvenih, zutih = r.Rezultat?.Zutih })
                            };
                            w.WriteLine(JsonConvert.SerializeObject(red)); w.Flush();
                            Console.WriteLine("UID " + x.uid + " | " + u.Naslov + " | " + string.Join("; ", upisi.Select(r => "#" + r.PosiljkaID + (r.Nova ? " nova" : "") + " +" + r.NovihDokumenata + " " + r.Rezultat?.Status + " C" + r.Rezultat?.Crvenih + " Z" + r.Rezultat?.Zutih)) + " | " + (sw.ElapsedMilliseconds - t0) + " ms");
                        }
                        catch (Exception ex)
                        {
                            gresaka++;
                            Console.WriteLine("UID " + x.uid + ": GRESKA " + ex.Message);
                            log?.Upozorenje("NT arhiva UID " + x.uid + ": " + ex.Message);
                            w.WriteLine(JsonConvert.SerializeObject(new { uid = x.uid, greska = ex.ToString() })); w.Flush();
                        }
                    }
                }
                Console.WriteLine("Pregledano " + obradjeno + ", za NT " + zaNt + ", gresaka " + gresaka + ", posiljki " + dirnute.Count + ", " + sw.Elapsed.TotalMinutes.ToString("0.0") + " min");
                PisiCrvene(konekcija, dirnute, Path.Combine(izlaz, "CRVENE.md"), izvor);
                return gresaka == 0 ? 0 : 1;
            }
        }

        /// <summary>NT1 deo 2, korak 3: ponovno poređenje postojećih pošiljki (vidi zaglavlje klase). Izveštaj PRERACUN.md u --izlaz.</summary>
        private static int Preracunaj(AgentConfig cfg, Log log, List<string> a, Func<string, string> arg)
        {
            var konekcija = cfg.Konekcija;
            if (string.IsNullOrEmpty(konekcija)) { Console.WriteLine("NT preračun: nema konekcije (Konekcija.dpapi)"); return 2; }
            var potvrdi = !a.Contains("--suvo");
            var izlaz = arg("--izlaz") ?? Path.Combine(Environment.CurrentDirectory, "nt_preracun_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + (potvrdi ? "" : "_suvo"));
            Directory.CreateDirectory(izlaz);
            var pragovi = NtPragovi.IzPodesavanja(k => System.Configuration.ConfigurationManager.AppSettings[k]);
            var osvezeni = new List<NtDokument>();
            if (a.Contains("--osvezi"))
            {
                var uids = (arg("--uid") ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(long.Parse).ToList();
                var uf = arg("--uid-fajl");
                if (uf != null) uids.AddRange(File.ReadAllLines(uf).Select(x => x.Trim()).Where(x => x.Length > 0).Select(long.Parse));
                var folder = arg("--arhiva") ?? ArhivaPodrazumevano;
                using (var ocr = NtMail.NoviOcr(cfg))
                    foreach (var uid in uids.Distinct().OrderBy(x => x))
                    {
                        try
                        {
                            var u = NtMail.IzEml(File.ReadAllBytes(Path.Combine(folder, uid + ".eml")), uid, ocr, s => { }, true);
                            if (u != null) osvezeni.AddRange(u.Dokumenti.Where(d => d.Vrsta == NtVrsta.EX));
                        }
                        catch (Exception ex) { Console.WriteLine("UID " + uid + ": nije pročitan (" + ex.Message + ")"); }
                    }
                Console.WriteLine("Ponovo pročitano " + uids.Count + " mailova, EX dokumenata " + osvezeni.Count + ", sa koletima naimenovanja " + osvezeni.Count(d => d.Stavke.Any(x => x.Koleta.HasValue)));
            }
            List<NtPreracun> rez;
            var poruke = new List<string>();
            using (var baza = new NtBaza(konekcija, "Arhiva", pragovi, s => { Console.WriteLine("WARN " + s); poruke.Add(s); log?.Upozorenje(s); }) { Salje = false })
            {
                if (!baza.ImaTabele()) { Console.WriteLine("NT preračun: nema tabela planiranje.tmpNT*"); return 2; }
                if (!baza.ImaOtisakJavljen) Console.WriteLine("NT preračun: kolone OtisakJavljen nema (OP_944 nije pokrenut) – OtisakJavljen se ne upisuje");
                rez = baza.PreracunajPostojece(osvezeni, potvrdi, s => { Console.WriteLine(s); poruke.Add(s); });
            }
            var sb = new StringBuilder();
            sb.AppendLine("# NT – ponovno poređenje postojećih pošiljki (" + (potvrdi ? "COMMIT" : "PROBA – ROLLBACK") + ", " + DateTime.Now.ToString("dd.MM.yyyy HH:mm") + ")");
            sb.AppendLine();
            foreach (var p in poruke) sb.AppendLine("- " + p);
            sb.AppendLine();
            sb.AppendLine("Pošiljki: " + rez.Count + "; promenjen status: " + rez.Count(x => x.StatusPre != x.StatusPosle) + "; promenjen broj crvenih: " + rez.Count(x => x.CrvenihPre != x.CrvenihPosle)
                          + "; promenjen posao: " + rez.Count(x => x.JobPre != x.JobPosle) + "; crvenih redova posle: " + rez.Sum(x => x.CrvenihPosle));
            sb.AppendLine();
            sb.AppendLine("## Promene");
            sb.AppendLine();
            sb.AppendLine("| Pošiljka | Jedinica | Status pre → posle | Crvenih | Žutih | Posao |");
            sb.AppendLine("|---|---|---|---|---|---|");
            foreach (var x in rez.Where(x => x.StatusPre != x.StatusPosle || x.CrvenihPre != x.CrvenihPosle || x.ZutihPre != x.ZutihPosle || x.JobPre != x.JobPosle))
                sb.AppendLine("| " + x.ID + " | " + x.Jedinica + " | " + x.StatusPre + " → " + x.StatusPosle + " | " + x.CrvenihPre + " → " + x.CrvenihPosle + " | " + x.ZutihPre + " → " + x.ZutihPosle + " | "
                              + (x.JobPre?.ToString() ?? "–") + " → " + (x.JobPosle?.ToString() ?? "–") + " |");
            sb.AppendLine();
            sb.AppendLine("## Crveni redovi posle");
            sb.AppendLine();
            sb.AppendLine("| Pošiljka | Jedinica | Grupa | Podatak | Faktura | EX | NT | Razlika | Razlog |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|");
            foreach (var x in rez)
                foreach (var r in x.Rezultat.Redovi.Where(r => r.Ocena == NtOcena.CRVENO))
                    sb.AppendLine("| " + x.ID + " | " + x.Jedinica + " | " + r.Grupa + " | " + r.Podatak + " | " + r.Faktura + " | " + r.EX + " | " + r.NT + " | " + r.Razlika + " | " + r.Razlog + " |");
            sb.AppendLine();
            sb.AppendLine("## Žuti redovi iz odluka 1 i 2 (poreklo, ambalaža)");
            sb.AppendLine();
            foreach (var x in rez)
                foreach (var r in x.Rezultat.Redovi.Where(r => r.Ocena == NtOcena.ZUTO && r.Razlog != null && (r.Razlog.StartsWith("druga zemlja porekla") || r.Razlog.StartsWith("ambalaža"))))
                    sb.AppendLine("- " + x.ID + " (" + x.Jedinica + "): " + r.Grupa + " / " + r.Podatak + " – " + r.Razlog);
            File.WriteAllText(Path.Combine(izlaz, "PRERACUN.md"), sb.ToString(), new UTF8Encoding(true));
            Console.WriteLine((potvrdi ? "COMMIT" : "PROBA – ROLLBACK") + ": pošiljki " + rez.Count + ", crvenih redova " + rez.Sum(x => x.CrvenihPosle) + " -> " + Path.Combine(izlaz, "PRERACUN.md"));
            return 0;
        }

        private static DateTime? ParseDatum(string s) => DateTime.TryParseExact(s ?? "", new[] { "yyyy-MM-dd", "dd.MM.yyyy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null;

        /// <summary>Brz filter po zaglavlju (datum, naslov, pošiljalac) i imenima priloga u sirovom tekstu – pun MIME samo za kandidate.</summary>
        private static bool PrviFilter(byte[] eml, DateTime od, DateTime? doD)
        {
            HeaderList h;
            try { using (var ms = new MemoryStream(eml)) h = HeaderList.Load(ms); } catch { return true; }
            DateTimeOffset dt;
            if (MimeKit.Utils.DateUtils.TryParse(h["Date"] ?? "", out dt))
            {
                if (dt.LocalDateTime < od) return false;
                if (doD.HasValue && dt.LocalDateTime >= doD.Value.AddDays(1)) return false;
            }
            var naslov = h["Subject"] ?? "";
            if (NtCitac.MailZaNt(naslov, h["From"] ?? "", null)) return true;
            var sirovo = Encoding.ASCII.GetString(eml, 0, Math.Min(eml.Length, 4 * 1024 * 1024));
            return sirovo.IndexOf("TAD_", StringComparison.OrdinalIgnoreCase) >= 0 || sirovo.IndexOf("TCDProc", StringComparison.OrdinalIgnoreCase) >= 0
                || sirovo.IndexOf("Zahtev za NT", StringComparison.OrdinalIgnoreCase) >= 0 || sirovo.IndexOf("lkw-walter", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Ne radi dok drugi razgovor pušta testove (pun skup / zlatni skup 3.8.0) – PROMPT_NT1.</summary>
        private static bool RadiZlatniSkup()
        {
            var ja = Process.GetCurrentProcess().Id;
            using (var q = new System.Management.ManagementObjectSearcher("SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = 'Saobracaj.Agent.CimProvera.exe' OR Name = 'powershell.exe' OR Name = 'pwsh.exe'"))
                foreach (System.Management.ManagementObject p in q.Get())
                    using (p)
                    {
                        if (Convert.ToInt32(p["ProcessId"]) == ja) continue;
                        var cmd = Convert.ToString(p["CommandLine"]) ?? "";
                        if (cmd.IndexOf("_ZlatniSkup", StringComparison.OrdinalIgnoreCase) >= 0 || cmd.IndexOf("Proveri-ZlatniSkup", StringComparison.OrdinalIgnoreCase) >= 0
                            || cmd.IndexOf("Proveri-Testove", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                    }
            return false;
        }

        private static void CekajTestove()
        {
            for (int i = 0; i < 240; i++)
            {
                bool rade;
                try
                {
                    // pun skup testova (vstest) ili zlatni skup (Proveri-ZlatniSkup / --proveri-folder nad _ZlatniSkup) – čeka se;
                    // arhiva na suvo druge verzije (--proveri-folder nad _Arhiva_*) nije razlog za čekanje (PROMPT_NT1: samo pun i zlatni skup)
                    rade = Process.GetProcessesByName("vstest.console").Length > 0 || Process.GetProcessesByName("testhost.x86").Length > 0 || Process.GetProcessesByName("testhost").Length > 0
                        || RadiZlatniSkup();
                }
                catch { rade = false; }
                if (!rade) return;
                if (i == 0) Console.WriteLine("NT arhiva: rade testovi ili druga obrada (vstest / agent) – cekam");
                Thread.Sleep(30000);
            }
        }

        /// <summary>CRVENE.md: sve crvene pošiljke (UID, jedinica, podatak, vrednosti, strana) – za pregled pre pravog upisa i za izveštaj.</summary>
        private static void PisiCrvene(string konekcija, HashSet<int> posiljke, string fajl, string izvor)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Crvene pošiljke – " + izvor + " (" + DateTime.Now.ToString("dd.MM.yyyy HH:mm") + ")");
            sb.AppendLine();
            sb.AppendLine("| Pošiljka | Ključ | Jedinica | UID-ovi | Grupa | Podatak | Faktura | EX | NT | Razlika | Razlog | Strana (dokument) |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|");
            int n = 0;
            if (posiljke.Count > 0)
                using (var k = new SqlConnection(konekcija))
                {
                    k.Open();
                    var sql = @"SELECT p.ID, p.Kljuc, p.Jedinica,
                            STUFF((SELECT DISTINCT ',' + CAST(d.UID AS varchar(20)) FROM planiranje.tmpNTDokument d WHERE d.PosiljkaID = p.ID AND d.UID IS NOT NULL FOR XML PATH('')), 1, 1, '') AS UIDs,
                            r.Grupa, r.Podatak, r.VrednostFaktura, r.VrednostEX, r.VrednostNT, r.Razlika, r.Razlog,
                            ISNULL('F ' + df.ImeFajla + ' str. ' + CAST(r.StranaFaktura AS varchar(10)), '') + ISNULL(' / EX ' + de.ImeFajla + ' str. ' + CAST(r.StranaEX AS varchar(10)), '') + ISNULL(' / NT ' + dn.ImeFajla + ' str. ' + CAST(r.StranaNT AS varchar(10)), '') AS Strane
                        FROM planiranje.tmpNTPosiljka p
                        JOIN planiranje.tmpNTPoredjenje r ON r.PosiljkaID = p.ID AND r.Ocena = 'CRVENO'
                        LEFT JOIN planiranje.tmpNTDokument df ON df.ID = r.DokumentFaktura
                        LEFT JOIN planiranje.tmpNTDokument de ON de.ID = r.DokumentEX
                        LEFT JOIN planiranje.tmpNTDokument dn ON dn.ID = r.DokumentNT
                        WHERE p.ID IN (" + string.Join(",", posiljke) + ") ORDER BY p.ID, r.RB";
                    using (var c = new SqlCommand(sql, k) { CommandTimeout = 300 })
                    using (var r = c.ExecuteReader())
                        while (r.Read())
                        {
                            n++;
                            Func<int, string> v = i => r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i)).Replace("|", "/");
                            sb.AppendLine("| " + v(0) + " | " + v(1) + " | " + v(2) + " | " + v(3) + " | " + v(4) + " | " + v(5) + " | " + v(6) + " | " + v(7) + " | " + v(8) + " | " + v(9) + " | " + v(10) + " | " + v(11) + " |");
                        }
                }
            sb.AppendLine();
            sb.AppendLine("Crvenih redova: " + n);
            File.WriteAllText(fajl, sb.ToString(), new UTF8Encoding(true));
            Console.WriteLine("Crvenih redova: " + n + " -> " + fajl);
        }
    }
}
