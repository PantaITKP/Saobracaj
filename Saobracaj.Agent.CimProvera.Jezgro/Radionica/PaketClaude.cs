using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MimeKit;
using Newtonsoft.Json.Linq;

namespace Saobracaj.Agent.CimProvera.Radionica
{
    /// <summary>
    /// v3.1 (PROMPT_v3.1 tačka 4): paket za Claude iz analiza agenta (ili provere foldera) – analize (ANALIZA.md, rezultat.json, slike strana),
    /// PRIMER-i, tekst odgovora (odgovor.html) i ORIGINALNI prilozi (bez slika iz potpisa), do 300 MB; preko toga bez originala, uz spisak.
    /// Bez lozinki, DPAPI fajlova i connection string-a (isti filter kao paket CimRadionice).
    /// </summary>
    internal static class PaketClaude
    {
        public const long MaxBajtova = 300L * 1024 * 1024;

        /// <summary>Folderi analiza (NNN_…) iz dnevnih foldera agenta &lt;koren&gt;\YYYY-MM-DD u opsegu [od, do].</summary>
        public static List<string> FolderiAgenta(string koren, DateTime od, DateTime @do)
        {
            var rez = new List<string>();
            if (!Directory.Exists(koren)) return rez;
            foreach (var d in Directory.GetDirectories(koren).OrderBy(x => x, StringComparer.Ordinal))
                if (DateTime.TryParseExact(Path.GetFileName(d), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dan) && dan >= od.Date && dan <= @do.Date)
                    rez.AddRange(Directory.GetDirectories(d).Where(x => Regex.IsMatch(Path.GetFileName(x), @"^\d{3,}_")).OrderBy(x => x, StringComparer.Ordinal));
            return rez;
        }

        /// <summary>Originalni prilozi maila iz .eml (arhiva agenta ili poruka provere) – bez slika iz potpisa i logotipa.</summary>
        public static List<(string ime, byte[] b)> Originali(string eml)
        {
            var l = new List<(string, byte[])>();
            if (string.IsNullOrEmpty(eml) || !File.Exists(eml)) return l;
            var m = MimeMessage.Load(eml);
            foreach (var (ime, b) in Prilozi.Raspakivanje.PriloziMaila(m))
                if (Prilozi.Raspakivanje.Ukras(ime, b) == null) l.Add((ime, b));
            return l;
        }

        /// <summary>
        /// Pravi zip. <paramref name="folderi"/> – folderi analiza mailova; <paramref name="zajednicki"/> – dodatni fajlovi (INDEKS.md, SAZETAK.md…);
        /// <paramref name="eml"/> – za folder analize vraća .eml sa originalima (null = bez originala). Vraća napomene (izostavljeno, bez originala).
        /// </summary>
        public static List<string> Napravi(string zip, string naslov, IList<string> folderi, IEnumerable<string> zajednicki, Func<string, string> eml, long max = MaxBajtova)
        {
            var nap = new List<string>();
            byte[] Bezbedno(string fajl, string ime)
            {
                var n = Path.GetFileName(fajl);
                if (Regex.IsMatch(n, @"(?i)\.(dpapi|config)$")) { nap.Add(ime + " – izostavljeno (tajna)"); return null; }
                var b = File.ReadAllBytes(fajl);
                if (Regex.IsMatch(n, @"(?i)\.(txt|json|jsonl|md|html|csv|log)$") && Zbirno.Tajna.IsMatch(Encoding.UTF8.GetString(b))) { nap.Add(ime + " – izostavljeno (oblik lozinke/connection string-a)"); return null; }
                return b;
            }
            var stavke = new List<(string ime, byte[] b)>();
            foreach (var f in zajednicki ?? Enumerable.Empty<string>())
                if (File.Exists(f) && Bezbedno(f, Path.GetFileName(f)) is byte[] b) stavke.Add((Path.GetFileName(f), b));
            var originali = new List<(string ime, byte[] b)>();
            var bezOriginala = new List<string>();
            foreach (var dir in folderi)
            {
                var dan = Path.GetFileName(Path.GetDirectoryName(dir));
                var osnova = (Regex.IsMatch(dan ?? "", @"^\d{4}-\d{2}-\d{2}$") ? dan + "/" : "") + Path.GetFileName(dir);
                foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    var rel = osnova + "/" + f.Substring(dir.Length).TrimStart('\\').Replace('\\', '/');
                    if (Bezbedno(f, rel) is byte[] b) stavke.Add((rel, b));
                }
                string e = null;
                try { e = eml?.Invoke(dir); } catch { }
                try
                {
                    var o = Originali(e);
                    if (o.Count == 0 && !string.IsNullOrEmpty(e) && !File.Exists(e)) bezOriginala.Add(osnova + ": .eml nije dostupan (" + e + ")");
                    foreach (var (ime, b) in o) originali.Add((osnova + "/originali/" + RadniProstor.BezbednoIme(Path.GetFileName(ime.Split('/').Last()), 80), b));
                }
                catch (Exception ex) { bezOriginala.Add(osnova + ": originali nisu pročitani (" + ex.Message + ")"); }
            }
            var ukupno = stavke.Sum(x => (long)x.b.Length) + originali.Sum(x => (long)x.b.Length);
            var saOriginalima = ukupno <= max;
            if (saOriginalima) stavke.AddRange(originali);
            else
            {
                var sp = new StringBuilder();
                sp.AppendLine("# Originalni prilozi nisu u paketu").AppendLine();
                sp.AppendLine("Paket bi sa originalima imao " + (ukupno / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB (granica " + max / 1048576 + " MB). Spisak originala:").AppendLine();
                foreach (var g in originali.GroupBy(x => x.ime.Substring(0, x.ime.IndexOf("/originali/", StringComparison.Ordinal))))
                    sp.AppendLine("- " + g.Key + ": " + string.Join(", ", g.Select(x => x.ime.Substring(x.ime.LastIndexOf('/') + 1) + " (" + (x.b.Length / 1024) + " KB)")));
                stavke.Add(("ORIGINALI_NISU_U_PAKETU.md", Encoding.UTF8.GetBytes(sp.ToString())));
                nap.Add("originali nisu u paketu (" + (ukupno / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB > " + max / 1048576 + " MB) – spisak u ORIGINALI_NISU_U_PAKETU.md");
            }
            var pro = new StringBuilder();
            pro.AppendLine(naslov).AppendLine();
            pro.AppendLine("Napravljen: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "; mailova: " + folderi.Count + "; originali: " + (saOriginalima ? "da" : "ne (preko " + max / 1048576 + " MB)"));
            pro.AppendLine("Svaki mail: ANALIZA.md (odluka, rubrike, nalazi, upis), rezultat.json, odgovor.html (tekst odgovora – nije poslat pošiljaocu u režimu Test), PRIMER_*.pdf, strane/*.jpg, originali/ (prilozi bez slika iz potpisa).");
            pro.AppendLine("Bez lozinki, DPAPI fajlova i connection string-a.");
            if (bezOriginala.Count > 0) { pro.AppendLine().AppendLine("Bez originala:"); foreach (var x in bezOriginala) pro.AppendLine("- " + x); }
            if (nap.Count > 0) { pro.AppendLine().AppendLine("Napomene:"); foreach (var x in nap) pro.AppendLine("- " + x); }
            stavke.Insert(0, ("PROCITAJ.md", Encoding.UTF8.GetBytes(pro.ToString())));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(zip)));
            if (File.Exists(zip)) File.Delete(zip);
            using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
                foreach (var (ime, b) in stavke)
                {
                    var en = z.CreateEntry(ime, Regex.IsMatch(ime, @"(?i)\.(jpe?g|png|pdf|xlsx?|zip|docx?)$") ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
                    using (var st = en.Open()) st.Write(b, 0, b.Length);
                }
            return nap;
        }

        /// <summary>.eml iz rezultat.json foldera analize (polje „arhiva“), ili null.</summary>
        public static string EmlIzAnalize(string folder)
        {
            var f = Path.Combine(folder, "rezultat.json");
            if (!File.Exists(f)) return null;
            try { return (string)JObject.Parse(File.ReadAllText(f, Encoding.UTF8))["arhiva"]; } catch { return null; }
        }
    }
}
