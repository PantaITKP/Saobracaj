using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Saobracaj.Common.NT;

namespace Saobracaj.Agent.CimProvera.NT
{
    /// <summary>NT1: komande programa (bez slanja pošte, bez upisa u bazu osim --nt-arhiva bez --suvo).</summary>
    internal static class NtKomande
    {
        /// <summary>
        /// --nt-citaj &lt;pdf|folder|eml&gt;… [--json &lt;fajl&gt;]: čita dokumente kao jednu pošiljku i ispisuje dokumente i poređenje. Ne piše u bazu, ne šalje.
        /// </summary>
        public static int Citaj(AgentConfig cfg, List<string> a)
        {
            var putanje = a.Skip(1).Where(x => !x.StartsWith("--")).ToList();
            var ji = a.IndexOf("--json"); var json = ji > 0 && ji + 1 < a.Count ? a[ji + 1] : null;
            if (json != null) putanje.Remove(json);
            using (var ocr = NtMail.NoviOcr(cfg))
            {
                var docs = new List<NtDokument>();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                foreach (var p in putanje)
                {
                    var fajlovi = Directory.Exists(p) ? Directory.GetFiles(p).OrderBy(x => x).ToArray() : new[] { p };
                    foreach (var f in fajlovi)
                    {
                        if (f.EndsWith(".eml", StringComparison.OrdinalIgnoreCase))
                        {
                            long uid; long.TryParse(new string(Path.GetFileNameWithoutExtension(f).Where(char.IsDigit).ToArray()), out uid);
                            var u = NtMail.IzEml(File.ReadAllBytes(f), uid, ocr, Console.WriteLine, false);
                            if (u != null) { docs.Add(u.Mail); docs.AddRange(u.Dokumenti); }
                        }
                        else if (f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) && a.Contains("--linije"))
                        {
                            foreach (var s in NtPdf.Strane(File.ReadAllBytes(f), ocr))
                            {
                                Console.WriteLine("===== " + Path.GetFileName(f) + " str. " + s.Broj + (s.Ocr ? " OCR " + s.Pouzdanost.ToString("0.00") : "") + " " + s.Napomena);
                                foreach (var l in s.Linije) Console.WriteLine(l.Y.ToString("0.000") + " | " + string.Join(" ", l.Reci.Select(r => r.T + "@" + r.X0.ToString("0.00"))));
                            }
                        }
                        else if (f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                            docs.AddRange(NtCitac.CitajPdf(Path.GetFileName(f), File.ReadAllBytes(f), ocr, Console.WriteLine));
                    }
                }
                // isti fajl u više mailova = isti dokument
                docs = docs.GroupBy(d => d.Vrsta == NtVrsta.Mail ? Guid.NewGuid().ToString() : d.HashFajla + "#" + d.StranaOd).Select(g => g.First()).ToList();
                Console.WriteLine("Pročitano za " + sw.ElapsedMilliseconds + " ms, dokumenata: " + docs.Count);
                foreach (var d in docs) Console.WriteLine(Opis(d));
                var rez = NtPoredjenje.Uporedi(docs, NtPragovi.IzPodesavanja(k => System.Configuration.ConfigurationManager.AppSettings[k]));
                Console.WriteLine();
                Console.WriteLine("STATUS " + rez.Status + " | NT " + rez.StanjeNT + " | crvenih " + rez.Crvenih + " | žutih " + rez.Zutih);
                foreach (var r in rez.Redovi) Console.WriteLine("  " + r);
                if (json != null) File.WriteAllText(json, Newtonsoft.Json.JsonConvert.SerializeObject(new { dokumenti = docs, poredjenje = rez.Redovi.Select(r => new { r.Ocena, r.Grupa, r.Podatak, r.Faktura, r.EX, r.NT, r.Razlika, r.Razlog }) }, Newtonsoft.Json.Formatting.Indented, new Newtonsoft.Json.JsonSerializerSettings { ReferenceLoopHandling = Newtonsoft.Json.ReferenceLoopHandling.Ignore }), new UTF8Encoding(false));
            }
            return 0;
        }

        internal static string Opis(NtDokument d)
        {
            var sb = new StringBuilder();
            sb.Append(d.Vrsta).Append(' ').Append(d.Izgled).Append(" | ").Append(d.ImeFajla ?? d.NaslovMaila).Append(" str.").Append(d.StranaOd).Append('-').Append(d.StranaDo).Append(" | ").Append(d.Nacin);
            void P(string n, object v) { if (v != null && v.ToString().Length > 0) sb.Append(" | ").Append(n).Append('=').Append(v); }
            P("broj", d.Broj); P("MRN", d.MRN + (d.MrnIspravan ? "" : "(!)")); P("LRN", d.LRN); P("UCR", d.UCR); P("otpr", d.Otpremnica); P("datum", d.Datum?.ToString("dd.MM.yyyy"));
            P("bruto", NtFormat.Kg(d.Bruto)); P("neto", NtFormat.Kg(d.Neto)); P("koleta", d.Koleta); P("iznos", NtFormat.Iznos(d.Iznos, d.Valuta)); P("naim", d.BrojNaimenovanja);
            P("primalac", d.Primalac); P("jed", d.Jedinica); P("tab", d.Tablica); P("poz", d.Pozicija); P("voz", d.OznakaVoza); P("ID", d.IDNajave);
            P("17 03", d.PolaznaIspostava); P("17 05", d.OdredisnaIspostava); P("17 01", d.IzlaznaIspostava); P("tarifa", d.Tarifa);
            if (d.Fakture.Count > 0) P("fakture", string.Join(";", d.Fakture));
            if (d.MrnSpisak.Count > 0) P("MRN-ovi", string.Join(";", d.MrnSpisak));
            if (d.Stavke.Count > 0) { P("stavki", d.Stavke.Count); P("zbirStavki", NtFormat.Iznos(d.Stavke.Sum(s => s.Iznos ?? 0))); P("netoStavki", NtFormat.Kg(d.Stavke.Sum(s => s.Neto ?? 0))); P("tarifa(dist)", d.Stavke.Select(s => s.Tarifa).Distinct().Count()); }
            P("potpune", d.StavkePotpune); P("kurs", d.Kurs); P("osnovica", d.Osnovica);
            if (!string.IsNullOrEmpty(d.Napomena)) P("nap", d.Napomena);
            return sb.ToString();
        }
    }
}
