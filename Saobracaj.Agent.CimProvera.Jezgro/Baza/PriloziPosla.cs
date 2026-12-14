using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.2.3 (PROMPT_v3.2.3 B): prilozi po poslu u folderu <c>&lt;koren&gt;\&lt;ID posla&gt;\</c> (server: <c>\\192.168.1.6\ai\Agent CIM</c>; provera:
    /// <c>&lt;izlaz&gt;\_Prilozi</c>). Pravila:
    /// <list type="bullet">
    /// <item>samo dokumenti (PDF, Word, Excel, slike skenova); ukrasi iz potpisa se ne upisuju ni u tmpDokument;</item>
    /// <item>isti fajl (isti heš) se u folderu ne snima dvaput, ni pod drugim imenom;</item>
    /// <item>isto ime, drugi sadržaj: novi fajl dobija datum i vreme PRIJEMA maila pre ekstenzije („CIM GK30_2026-11-25_1035.pdf“);</item>
    /// <item>postojeći fajl se nikad ne menja i ne briše (osim kada se posao spaja – prilog se PREBACUJE u folder posla koji ostaje,
    /// a u stari folder ide <c>PREBACENO_U_&lt;ID&gt;.txt</c>);</item>
    /// <item>nedozvoljeni znakovi u imenu → „_“.</item>
    /// </list>
    /// Dokument bez posla čeka u <c>_bez_posla</c> dok se ne veže za posao (spisak pre tovarnog lista).
    /// </summary>
    internal sealed class PriloziPosla
    {
        public const string BezPosla = "_bez_posla";
        private static readonly HashSet<string> Ekstenzije = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { ".pdf", ".doc", ".docx", ".docm", ".rtf", ".odt", ".xls", ".xlsx", ".xlsm", ".xlsb", ".ods", ".csv", ".jpg", ".jpeg", ".png", ".tif", ".tiff", ".bmp", ".gif" };

        public string Koren { get; }
        /// <summary>Heševi fajlova po folderu (u okviru procesa) – isti heš se ne snima dvaput.</summary>
        private readonly Dictionary<string, Dictionary<string, string>> hesevi = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        public PriloziPosla(string koren) { Koren = koren; }

        /// <summary>Dokument koji ide u folder posla (po ekstenziji imena; ime iz arhive „a.zip/T1.pdf“ → „T1.pdf“).</summary>
        internal static bool JeDokument(string ime) => Ekstenzije.Contains(Path.GetExtension(ImeFajla(ime)) ?? "");

        /// <summary>Poslednji deo imena priloga (unutar arhive: „Dokumentacija.zip/T1.pdf“ → „T1.pdf“).</summary>
        internal static string ImeFajla(string ime)
        {
            var t = (ime ?? "").Replace('\\', '/');
            var i = t.LastIndexOf('/');
            return i >= 0 ? t.Substring(i + 1) : t;
        }

        /// <summary>Ime bez nedozvoljenih znakova (→ „_“), bez tačaka i razmaka na kraju, najviše 150 znakova (ekstenzija ostaje).</summary>
        internal static string BezbednoIme(string ime)
        {
            var t = ImeFajla(ime);
            foreach (var c in Path.GetInvalidFileNameChars()) t = t.Replace(c, '_');
            t = Regex.Replace(t, @"[\u0000-\u001F]", "_").Trim().TrimEnd('.', ' ');
            if (t.Length == 0) t = "prilog";
            if (Regex.IsMatch(Path.GetFileNameWithoutExtension(t), @"^(?i:CON|PRN|AUX|NUL|COM\d|LPT\d)$")) t = "_" + t;
            var ext = Path.GetExtension(t);
            var osnova = Path.GetFileNameWithoutExtension(t);
            if (t.Length > 150) t = osnova.Substring(0, Math.Max(1, 150 - ext.Length)) + ext;
            return t;
        }

        /// <summary>Ime sa datumom i vremenom prijema maila pre ekstenzije: „CIM GK30.pdf“ → „CIM GK30_2026-11-25_1035.pdf“ (n > 1: „…_1035_2.pdf“).</summary>
        internal static string ImeSaVremenom(string ime, DateTime primljeno, int n = 1) =>
            Path.GetFileNameWithoutExtension(ime) + "_" + primljeno.ToString("yyyy-MM-dd_HHmm", CultureInfo.InvariantCulture) + (n > 1 ? "_" + n : "") + Path.GetExtension(ime);

        internal static string Hes(byte[] b) { using (var s = SHA256.Create()) return string.Concat(s.ComputeHash(b).Select(x => x.ToString("x2"))); }
        private static string HesFajla(string f) { using (var s = SHA256.Create()) using (var st = File.OpenRead(f)) return string.Concat(s.ComputeHash(st).Select(x => x.ToString("x2"))); }

        public string FolderPosla(int? jobId) => Path.Combine(Koren, jobId.HasValue ? jobId.Value.ToString(CultureInfo.InvariantCulture) : BezPosla);

        /// <summary>v3.3.11 D7 (#135): podfolder pravca spojenog posla – <c>&lt;koren&gt;\&lt;ID&gt;\pravac1|pravac2</c>; bez pravca (ili bez posla) koren posla.</summary>
        public string FolderPosla(int? jobId, int? pravac) =>
            jobId.HasValue && (pravac == 1 || pravac == 2) ? Path.Combine(FolderPosla(jobId), "pravac" + pravac.Value.ToString(CultureInfo.InvariantCulture)) : FolderPosla(jobId);

        /// <summary>v3.3.11 D7 (#135): pravac priloga – grupa dokumenta (1 dolazak, 2 odlazak) samo kada posao ima dokumente obe grupe (spojen posao); inače null (koren posla).</summary>
        internal static int? PravacPriloga(int? grupaDokumenta, bool posaoSpojen) => posaoSpojen && (grupaDokumenta == 1 || grupaDokumenta == 2) ? grupaDokumenta : null;

        /// <summary>
        /// v3.3.11 D7 (#135): plan premeštanja postojećih priloga spojenih poslova u pravac1/pravac2 (suva provera – samo spisak). Dokument bez grupe,
        /// dokument koji je već u svom pravcu i poslovi koji nisu spojeni se ne diraju.
        /// </summary>
        internal static List<(int id, int job, string izvor, string cilj)> PlanPravaca(PriloziPosla p, IEnumerable<(int id, int job, int? grupa, string put)> dokumenti, ISet<int> spojeni)
        {
            var rez = new List<(int, int, string, string)>();
            foreach (var d in dokumenti)
            {
                var pr = PravacPriloga(d.grupa, spojeni.Contains(d.job));
                if (pr == null || string.IsNullOrEmpty(d.put) || !p.UFolderuPosla(d.put, d.job) || p.UFolderuPosla(d.put, d.job, pr)) continue;
                rez.Add((d.id, d.job, d.put, Path.Combine(p.FolderPosla(d.job, pr), Path.GetFileName(d.put))));
            }
            return rez;
        }

        private Dictionary<string, string> HeseviFoldera(string folder)
        {
            if (hesevi.TryGetValue(folder, out var d)) return d;
            d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(folder))
                foreach (var f in Directory.GetFiles(folder))
                {
                    if (Path.GetFileName(f).StartsWith("PREBACENO_U_", StringComparison.OrdinalIgnoreCase)) continue;
                    var h = HesFajla(f);
                    if (!d.ContainsKey(h)) d[h] = f;
                }
            hesevi[folder] = d;
            return d;
        }

        /// <summary>
        /// Smešta prilog u folder: isti heš već postoji → postojeća putanja (ništa se ne snima); isto ime sa drugim sadržajem → ime sa vremenom
        /// prijema. Vraća putanju i da li je fajl nov.
        /// </summary>
        public (string putanja, bool nov) Smesti(string folder, string ime, byte[] sadrzaj, DateTime primljeno)
        {
            var hes = Hes(sadrzaj);
            var postojeci = HeseviFoldera(folder);
            if (postojeci.TryGetValue(hes, out var p0) && File.Exists(p0)) return (p0, false);
            Directory.CreateDirectory(folder);
            var bez = BezbednoIme(ime);
            var cilj = Path.Combine(folder, bez);
            for (int n = 1; File.Exists(cilj) && n < 100; n++) cilj = Path.Combine(folder, ImeSaVremenom(bez, primljeno, n));
            if (File.Exists(cilj)) throw new IOException("nema slobodnog imena za „" + bez + "“ u " + folder);
            using (var s = new FileStream(cilj, FileMode.CreateNew, FileAccess.Write)) s.Write(sadrzaj, 0, sadrzaj.Length);
            postojeci[hes] = cilj;
            return (cilj, true);
        }

        /// <summary>
        /// Prebacuje prilog iz drugog foldera (spajanje poslova, naknadno vezivanje) u folder posla po pravilu imena; izvor se briše tek kada je
        /// kopija proverena (isti heš). Iz foldera ranijeg posla (ne <c>_bez_posla</c>) u stari folder se dopisuje <c>PREBACENO_U_&lt;ID&gt;.txt</c>.
        /// </summary>
        public string Prebaci(string izvor, int jobId, DateTime primljeno, string ime = null, int? pravac = null)
        {
            var folder = FolderPosla(jobId, pravac);
            var sadrzaj = File.ReadAllBytes(izvor);
            // originalno ime priloga (tmpDokument.ImeFajla) – ne ime sa vremenom koje je fajl možda dobio u _bez_posla zbog drugog fajla istog imena
            var (cilj, _) = Smesti(folder, string.IsNullOrWhiteSpace(ime) ? Path.GetFileName(izvor) : ime, sadrzaj, primljeno);
            if (string.Equals(Path.GetFullPath(cilj), Path.GetFullPath(izvor), StringComparison.OrdinalIgnoreCase)) return cilj;
            if (HesFajla(cilj) != Hes(sadrzaj)) throw new IOException("kopija „" + cilj + "“ se ne slaže sa izvorom – izvor nije uklonjen");
            var stari = Path.GetDirectoryName(izvor);
            File.Delete(izvor);
            if (hesevi.TryGetValue(stari, out var hs)) foreach (var k in hs.Where(x => string.Equals(x.Value, izvor, StringComparison.OrdinalIgnoreCase)).Select(x => x.Key).ToList()) hs.Remove(k);
            // v3.3.11 D7: premeštanje u pravac istog posla nije prebacivanje u drugi posao – bez beleške
            if (!string.Equals(Path.GetFileName(stari), BezPosla, StringComparison.OrdinalIgnoreCase) && !UFolderuPosla(izvor, jobId))
                File.AppendAllText(Path.Combine(stari, "PREBACENO_U_" + jobId.ToString(CultureInfo.InvariantCulture) + ".txt"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "  " + Path.GetFileName(izvor) + " → " + cilj + Environment.NewLine, new UTF8Encoding(false));
            return cilj;
        }

        /// <summary>
        /// Folder priloga je u folderu posla <paramref name="jobId"/> (v3.3.11 D7: i u podfolderu pravac1/pravac2). Sa <paramref name="pravac"/> – tačno taj podfolder
        /// (null: koren posla ili bilo koji pravac).
        /// </summary>
        public bool UFolderuPosla(string putanja, int? jobId, int? pravac = null)
        {
            if (string.IsNullOrEmpty(putanja)) return false;
            var dir = Path.GetFullPath(Path.GetDirectoryName(putanja) ?? "");
            bool Isti(string f) => string.Equals(dir, Path.GetFullPath(f), StringComparison.OrdinalIgnoreCase);
            if (pravac == 1 || pravac == 2) return Isti(FolderPosla(jobId, pravac));
            return Isti(FolderPosla(jobId)) || (jobId.HasValue && (Isti(FolderPosla(jobId, 1)) || Isti(FolderPosla(jobId, 2))));
        }
    }
}
