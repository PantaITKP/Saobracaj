using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Syncfusion.DocIO;
using Syncfusion.DocIO.DLS;
using Syncfusion.DocToPDFConverter;

namespace Saobracaj.Agent.CimProvera.Prilozi
{
    /// <summary>
    /// Word (.docx, .docm, .doc, .dot, .dotx, .rtf) → PDF preko Syncfusion DocIO 18.4 (u memoriji, bez Office-a, bez prozora i bez
    /// privremenih fajlova), najviše 60 s po fajlu. Dobijeni PDF se dalje čita kao PDF prilog (šablon, tekstualni sloj, pravila).
    /// Licencni ključ se čita samo iz Syncfusion.dpapi (DPAPI pod nalogom agenta, upisuje ga Instaliraj.ps1); nikad iz koda, config-a
    /// ili loga. Bez ključa se ništa ne pretvara (Syncfusion bi u PDF upisao tekst probne licence) – prilog ide na ručnu proveru.
    /// .odt DocIO 18.4 ne otvara – od 3.3.10 se čita content.xml i pravi Word dokument (OdtUWord), pa PDF.
    /// </summary>
    internal static class WordUPdf
    {
        private static readonly System.Xml.Linq.XNamespace NsOffice = "urn:oasis:names:tc:opendocument:xmlns:office:1.0",
            NsText = "urn:oasis:names:tc:opendocument:xmlns:text:1.0", NsTable = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";

        /// <summary>
        /// v3.3.10 (S6): blokovi OpenDocument teksta (.odt je zip, tekst u content.xml) redom: pasus (tekst) ili tabela (redovi → ćelije). Liste i sekcije
        /// se razvijaju u pasuse. Čista funkcija (test V3310 S6).
        /// </summary>
        internal static List<(string tekst, List<List<string>> tabela)> OdtBlokovi(byte[] odt)
        {
            var rez = new List<(string, List<List<string>>)>();
            System.Xml.Linq.XDocument x;
            using (var z = new System.IO.Compression.ZipArchive(new MemoryStream(odt ?? new byte[0], false), System.IO.Compression.ZipArchiveMode.Read))
            {
                var e = z.GetEntry("content.xml") ?? throw new InvalidDataException("OpenDocument bez content.xml");
                using (var s = e.Open()) x = System.Xml.Linq.XDocument.Load(s);
            }
            var telo = System.Linq.Enumerable.FirstOrDefault(System.Linq.Enumerable.Where(x.Descendants(NsOffice + "text"), el => el.Parent?.Name == NsOffice + "body"));
            if (telo == null) return rez;
            void Blok(System.Xml.Linq.XElement el)
            {
                if (el.Name == NsText + "p" || el.Name == NsText + "h") { var t = OdtTekst(el); if (t.Trim().Length > 0) rez.Add((t, null)); }
                else if (el.Name == NsTable + "table")
                {
                    var redovi = new List<List<string>>();
                    foreach (var r in el.Descendants(NsTable + "table-row"))
                    {
                        if (System.Linq.Enumerable.First(r.Ancestors(NsTable + "table")) != el) continue;   // red ugnježdene tabele
                        var celije = new List<string>();
                        foreach (var c in r.Elements(NsTable + "table-cell"))
                            celije.Add(string.Join(" ", System.Linq.Enumerable.Select(c.Elements(NsText + "p"), OdtTekst)).Trim());
                        if (celije.Exists(c => c.Length > 0)) redovi.Add(celije);
                    }
                    if (redovi.Count > 0) rez.Add((null, redovi));
                }
                else foreach (var c in el.Elements()) Blok(c);
            }
            foreach (var c in telo.Elements()) Blok(c);
            return rez;
        }

        private static string OdtTekst(System.Xml.Linq.XElement el)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var n in el.Nodes())
            {
                if (n is System.Xml.Linq.XText t) sb.Append(t.Value);
                else if (n is System.Xml.Linq.XElement e)
                {
                    if (e.Name == NsText + "s") sb.Append(' ', int.TryParse((string)e.Attribute(NsText + "c"), out var k) && k > 0 && k < 200 ? k : 1);
                    else if (e.Name == NsText + "tab") sb.Append('\t');
                    else if (e.Name == NsText + "line-break") sb.Append('\n');
                    else if (e.Name.Namespace == NsOffice && e.Name.LocalName == "annotation") { }
                    else sb.Append(OdtTekst(e));
                }
            }
            return sb.ToString();
        }

        /// <summary>v3.3.10 (S6): Word dokument (DocIO) sa pasusima i tabelama iz OpenDocument teksta – dalje isto kao Word → PDF.</summary>
        internal static WordDocument OdtUWord(byte[] odt)
        {
            var doc = new WordDocument();
            var sec = doc.AddSection();
            foreach (var (tekst, tab) in OdtBlokovi(odt))
            {
                if (tab == null) { sec.AddParagraph().AppendText(tekst); continue; }
                var kol = 1;
                foreach (var r in tab) kol = Math.Max(kol, r.Count);
                var w = sec.AddTable();
                w.ResetCells(tab.Count, kol);
                for (int i = 0; i < tab.Count; i++)
                    for (int j = 0; j < tab[i].Count; j++)
                        w[i, j].AddParagraph().AppendText(tab[i][j]);
                sec.AddParagraph();
            }
            if (sec.Paragraphs.Count == 0 && sec.Tables.Count == 0) sec.AddParagraph();
            return doc;
        }

        public const string ImeFajlaKljuca = "Syncfusion.dpapi";
        public const int MaxSekundi = 60;

        /// <summary>Ključ je učitan i registrovan (jednom po procesu).</summary>
        public static bool KljucUcitan { get; private set; }
        /// <summary>Stanje ključa za log i --test-veze (bez vrednosti ključa).</summary>
        public static string StanjeKljuca { get; private set; } = "nije učitavan";
        /// <summary>U ovom pokretanju je bar jedan Word prilog ostao nepretvoren jer ključ nije učitan (za jedno interno obaveštenje).</summary>
        public static bool NedostajaoKljuc;

        private static readonly Dictionary<string, byte[]> kes = new Dictionary<string, byte[]>();
        private static readonly object zakljucano = new object();

        /// <summary>Folderi u kojima se traži Syncfusion.dpapi: folder programa (server), pa %LOCALAPPDATA%\Saobracaj\CimProvera (razvoj).</summary>
        public static IEnumerable<string> PutanjeKljuca()
        {
            yield return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ImeFajlaKljuca);
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "CimProvera", ImeFajlaKljuca);
        }

        /// <summary>Učitava i registruje ključ (jednom). Vraća da li je ključ učitan; razlog je u <see cref="StanjeKljuca"/>.</summary>
        public static bool UcitajKljuc(Log log = null)
        {
            lock (zakljucano)
            {
                if (KljucUcitan) return true;
                foreach (var p in PutanjeKljuca())
                {
                    if (!File.Exists(p)) continue;
                    string kljuc;
                    try { kljuc = AgentConfig.Desifruj(File.ReadAllText(p)); }
                    catch (Exception ex) { kljuc = null; StanjeKljuca = "fajl " + p + " nije pročitan (" + ex.Message + ")"; }
                    if (string.IsNullOrWhiteSpace(kljuc))
                    {
                        if (!StanjeKljuca.StartsWith("fajl")) StanjeKljuca = "fajl " + p + " ne može da se dešifruje pod nalogom " + Environment.UserName + " – ponovo pokrenuti Instaliraj.ps1";
                        log?.Greska("Syncfusion ključ: " + StanjeKljuca + ". Word prilozi idu na ručnu proveru.");
                        return false;
                    }
                    Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense(kljuc.Trim());
                    kljuc = null;
                    KljucUcitan = true;
                    StanjeKljuca = "učitan (" + p + ")";
                    return true;
                }
                StanjeKljuca = "nije podešen (nema " + ImeFajlaKljuca + " – pokrenuti Instaliraj.ps1)";
                log?.Greska("Syncfusion ključ " + StanjeKljuca + ". Word prilozi idu na ručnu proveru.");
                return false;
            }
        }

        /// <summary>Samo za testove: ponaša se kao da ključ nije učitan.</summary>
        internal static bool ZaTestBezKljuca;

        /// <summary>
        /// PDF iz Word priloga (isti sadržaj → isti PDF iz memorije). null + razlog kada pretvaranje nije moguće ili ne uspe;
        /// razlog ide u log i u ručnu proveru, nikad pošiljaocu.
        /// </summary>
        public static byte[] Pretvori(Prilog p, out string razlog, out TimeSpan trajanje, int maxSekundi = MaxSekundi)
        {
            razlog = null; trajanje = TimeSpan.Zero;
            var ext = (Path.GetExtension(p.Naziv) ?? "").ToLowerInvariant();
            // v3.3.10 (S6, UID 3252 „najava prazne cisterne za MAV - odgovor.odt“): OpenDocument tekst – content.xml (tekst i tabele kao redovi) → Word
            // dokument (DocIO) → PDF; ako ni to ne uspe – ručna provera sa imenom fajla (kao do sada)
            var odt = ext == ".odt" || ext == ".ott";
            if (odt)
            {
                try { if (OdtBlokovi(p.Sadrzaj).Count == 0) { razlog = "OpenDocument (" + ext + ") nema teksta – potrebna je ručna provera"; return null; } }
                catch (Exception ex) { razlog = "OpenDocument (" + ext + ") nije pročitan (" + ex.GetType().Name + ": " + ex.Message + ") – potrebna je ručna provera"; return null; }
            }
            if (ZaTestBezKljuca || !KljucUcitan)
            {
                NedostajaoKljuc = true;
                razlog = "Word prilog nije pretvoren u PDF: Syncfusion licencni ključ nije učitan (" + (ZaTestBezKljuca ? "test" : StanjeKljuca) + ") – potrebna je ručna provera";
                return null;
            }
            lock (zakljucano) if (kes.TryGetValue(p.Hes, out var b)) return b;

            var sw = Stopwatch.StartNew();
            var sadrzaj = p.Sadrzaj;
            var zadatak = Task.Run(() =>
            {
                using (var ulaz = new MemoryStream(sadrzaj, false))
                using (var doc = odt ? OdtUWord(sadrzaj) : new WordDocument(ulaz, FormatType.Automatic))
                using (var konv = new DocToPDFConverter())
                using (var pdf = konv.ConvertToPDF(doc))
                using (var izlaz = new MemoryStream())
                {
                    pdf.Save(izlaz);
                    return izlaz.ToArray();
                }
            });
            try
            {
                if (!zadatak.Wait(TimeSpan.FromSeconds(maxSekundi)))
                {
                    razlog = "pretvaranje Word → PDF je trajalo duže od " + maxSekundi + " s – potrebna je ručna provera";
                    return null;
                }
            }
            catch (AggregateException ex)
            {
                var e = ex.InnerException ?? ex;
                razlog = "Word prilog ne može da se pretvori u PDF (" + e.GetType().Name + ": " + e.Message + ") – potrebna je ručna provera";
                return null;
            }
            finally { trajanje = sw.Elapsed; }
            var rez = zadatak.Result;
            if (rez == null || rez.Length < 100) { razlog = "pretvaranje Word → PDF nije dalo PDF – potrebna je ručna provera"; return null; }
            lock (zakljucano) kes[p.Hes] = rez;
            return rez;
        }
    }
}
