using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MimeKit;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Common.NT;

namespace Saobracaj.Agent.CimProvera.NT
{
    /// <summary>NT1: jedan ulazni mail pročitan za kontrolu NT-a (podaci maila + dokumenti iz PDF priloga, i iz ugnežđenih .eml).</summary>
    internal sealed class NtMailUlaz
    {
        public long UID;
        public string MessageID, Naslov, Posiljalac, Tekst;
        public DateTime? Primljeno;
        public NtDokument Mail;
        /// <summary>v3.8.4 (K10): originalna poruka – odgovor pošiljaocu ide u istu nit.</summary>
        public MimeMessage Poruka;
        public List<NtDokument> Dokumenti = new List<NtDokument>();
        public List<string> Prilozi = new List<string>();
        public List<NtDokument> Svi => new[] { Mail }.Concat(Dokumenti).ToList();
    }

    internal static class NtMail
    {
        /// <summary>Ocr za NT sa sopstvenim kešom (PROMPT_NT1 E.3a): %LOCALAPPDATA%\Saobracaj\CimProvera\nt_kes\ocr.</summary>
        public static Ocr NoviOcr(AgentConfig cfg)
        {
            try
            {
                if (!Ocr.Dostupan(cfg.TessdataFolder, cfg.OcrJezici, out _)) return null;
                var kes = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "CimProvera", "nt_kes", "ocr_" + NtPdf.VerzijaCitacaNt);
                Directory.CreateDirectory(kes);
                return new Ocr(cfg.TessdataFolder, cfg.OcrJezici, cfg.OcrMinPouzdanostReci, cfg.OcrDodatniJezici) { KesFolder = kes };
            }
            catch { return null; }
        }

        public static NtMailUlaz IzEml(byte[] eml, long uid, Ocr ocr, Action<string> log, bool samoAkoJeZaNt = true)
        {
            MimeMessage m;
            using (var ms = new MemoryStream(eml)) m = MimeMessage.Load(ms);
            return IzPoruke(m, uid, ocr, log, samoAkoJeZaNt);
        }

        public static NtMailUlaz IzPoruke(MimeMessage m, long uid, Ocr ocr, Action<string> log, bool samoAkoJeZaNt = true)
        {
            var u = new NtMailUlaz
            {
                Poruka = m, UID = uid, MessageID = m.MessageId, Naslov = m.Subject ?? "", Posiljalac = m.From?.Mailboxes.FirstOrDefault()?.Address ?? "",
                Primljeno = m.Date == DateTimeOffset.MinValue ? (DateTime?)null : m.Date.LocalDateTime, Tekst = m.TextBody ?? StripHtml(m.HtmlBody) ?? ""
            };
            var prilozi = new List<Tuple<string, byte[]>>();
            Skupi(m, prilozi, u, 0);
            u.Prilozi = prilozi.Select(p => p.Item1).ToList();
            // v3.8.3 (B16): mail špeditera o poništenoj ispravi ili otkačenim kolima nije „za NT“, ali dopunjuje postojeću pošiljku te jedinice (samo mail, bez priloga)
            var samoStatus = samoAkoJeZaNt && !NtCitac.MailZaNt(u.Naslov, u.Posiljalac, u.Prilozi);
            if (samoStatus && NtCitac.StatusVozila(u.Tekst).jedinica == null) return null;
            u.Mail = NtCitac.CitajMail(u.Naslov, u.Tekst, u.Posiljalac, u.Primljeno);
            u.Mail.UID = uid; u.Mail.MessageID = u.MessageID;
            if (samoStatus) return u;
            foreach (var p in prilozi)
            {
                if (!p.Item1.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var d in NtCitac.CitajPdf(p.Item1, p.Item2, ocr, log))
                {
                    d.UID = uid; d.MessageID = u.MessageID; d.NaslovMaila = u.Naslov; d.Primljeno = u.Primljeno;
                    u.Dokumenti.Add(d);
                }
            }
            return u;
        }

        private static void Skupi(MimeMessage m, List<Tuple<string, byte[]>> prilozi, NtMailUlaz u, int dubina)
        {
            foreach (var part in m.BodyParts)
            {
                if (part is MessagePart mp && mp.Message != null && dubina < 3)
                {
                    // ugnežđen .eml („Izrada NT-a“): tekst i prilozi dopunjuju
                    u.Tekst += "\n" + (mp.Message.TextBody ?? "") + "\n" + (mp.Message.Subject ?? "");
                    Skupi(mp.Message, prilozi, u, dubina + 1);
                    continue;
                }
                if (part is MimePart p && (p.IsAttachment || !string.IsNullOrEmpty(p.FileName)) && p.Content != null)
                {
                    var ime = p.FileName ?? "prilog";
                    using (var ms = new MemoryStream()) { p.Content.DecodeTo(ms); prilozi.Add(Tuple.Create(ime, ms.ToArray())); }
                }
            }
        }

        private static string StripHtml(string h) => h == null ? null : System.Text.RegularExpressions.Regex.Replace(System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(h, "<[^>]+>", " ")), @"[ \t]+", " ");
    }
}
