using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Radionica
{
    /// <summary>
    /// v3.1 (PROMPT_v3.1 tačka 4): izlaz agenta za pregled – zamena za CimRadionicu. Za svaki obrađeni mail:
    /// &lt;koren&gt;\&lt;YYYY-MM-DD&gt;\&lt;NNN&gt;_&lt;HHmm&gt;_&lt;naslov&gt;\ sa ANALIZA.md, rezultat.json, PRIMER-ima, slikama strana i odgovor.html;
    /// dnevno INDEKS.md, SAZETAK.md i rezultati.jsonl. Isti mail obrađen ponovo (ponovni pokušaj) koristi isti folder.
    /// Bez lozinki, DPAPI fajlova i connection string-a (rezultat.json ih nikad ne sadrži).
    /// </summary>
    internal static class AgentAnaliza
    {
        /// <summary>Folder dana i redni broj (NNN) za mail – isti mail (folder sanduceta + UID) dobija isti folder.</summary>
        internal static string FolderMaila(string koren, DateTime dan, string folderSandučeta, long uid, string naslov, DateTimeOffset datum)
        {
            var d = Path.Combine(koren, dan.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(d);
            var postojeci = Directory.GetDirectories(d).Where(x => Regex.IsMatch(Path.GetFileName(x), @"^\d{3,}_")).ToList();
            foreach (var x in postojeci)
            {
                var f = Path.Combine(x, "rezultat.json");
                if (!File.Exists(f)) continue;
                try
                {
                    var j = JObject.Parse(File.ReadAllText(f, Encoding.UTF8));
                    if ((long?)j["poruka"]?["uid"] == uid && (string)j["poruka"]?["folder"] == folderSandučeta) return x;
                }
                catch { }
            }
            var rb = postojeci.Select(x => int.Parse(Regex.Match(Path.GetFileName(x), @"^\d+").Value)).DefaultIfEmpty(0).Max() + 1;
            var vreme = (datum == DateTimeOffset.MinValue ? DateTime.Now : datum.LocalDateTime).ToString("HHmm", CultureInfo.InvariantCulture);
            return Path.Combine(d, rb.ToString("000") + "_" + vreme + "_" + RadniProstor.BezbednoIme(string.IsNullOrWhiteSpace(naslov) ? "bez naslova" : naslov, 60));
        }

        /// <summary>
        /// Analiza obrađenog maila (agent). <paramref name="arhivaEml"/> – putanja poruke u arhivi (za originalne priloge u paketu za Claude).
        /// Greška ne zaustavlja obradu – pozivalac je beleži u log. Vraća folder analize.
        /// </summary>
        public static string Zapisi(string koren, UlaznaPoruka u, RezultatObrade r, PravilaSkup pravila, bool online, string arhivaEml)
        {
            var m = u.Poruka;
            var s = new StavkaProstora
            {
                Kljuc = u.Kljuc ?? "", Izvor = u.Izvor ?? "imap", Naslov = m.Subject ?? "", MessageId = m.MessageId ?? "",
                Od = PrimaociLive.Ocisti(m.From.Mailboxes.FirstOrDefault()?.Address), Datum = m.Date,
                Prilozi = Prilozi.Raspakivanje.PriloziMaila(m).Select(x => x.ime).ToList(),
            };
            var dan = DateTime.Now.Date;
            var folder = FolderMaila(koren, dan, u.Folder, u.Uid, s.Naslov, s.Datum);
            var rb = int.Parse(Regex.Match(Path.GetFileName(folder), @"^\d+").Value);
            var json = RezultatJson.Napravi(u, r, pravila, online, r.Dogadjaji, null);
            if (!string.IsNullOrEmpty(arhivaEml)) json["arhiva"] = arhivaEml;
            var ra = new RezultatAlata { Stavka = s, Folder = folder, Json = json, Obrada = r };
            Analiza.NapisiU(folder, rb, ra);
            File.WriteAllText(Path.Combine(folder, "odgovor.html"), RadnikObrade.OdgovorHtml(s, r), new UTF8Encoding(false));
            Analiza.ZbirnoUFolderu(Path.GetDirectoryName(folder), "agent " + dan.ToString("dd.MM.yyyy.", CultureInfo.InvariantCulture));
            return folder;
        }
    }
}
