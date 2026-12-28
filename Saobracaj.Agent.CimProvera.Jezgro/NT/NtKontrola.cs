using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Text;
using MimeKit;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Common.NT;

namespace Saobracaj.Agent.CimProvera.NT
{
    /// <summary>Jedan nov NT za poruku „Unet NT“.</summary>
    internal sealed class NtNoviNt
    {
        public int DokumentID, PosiljkaID;
        public long? UID;
        public string LRN, MRN, Jedinica, Tablica, Polazna, Odredisna, Fakture, Status, JobKandidati;
        public decimal? Bruto;
        public int? Koleta, JobID;
        public int Crvenih, Zutih;
    }

    /// <summary>Ishod kontrole jednog maila (za log i test T13).</summary>
    internal sealed class NtKontrolaIshod
    {
        public int Posiljki;
        public List<int> PosiljkaIds = new List<int>();
        public List<NtNoviNt> NoviNt = new List<NtNoviNt>();
        public List<NtUpisPosiljke> Razlike = new List<NtUpisPosiljke>();
        public MimeMessage Poruka;
        public bool Poslato;
        /// <summary>v3.8.4 (K10): izveštaj pošiljaocu o razlici mase faktura / EX (u režimu Test na agenti@).</summary>
        public MimeMessage PorukaPosiljaocu;
    }

    /// <summary>
    /// NT1 deo 2 (E): kontrola NT u obradi maila, iza prekidača appSettings „NTKontrola“ (podrazumevano isključeno).
    /// Poziva se posle postojeće obrade maila; svaka greška je samo WARN – obrada maila i odluka o mailu se ne menjaju.
    /// INTERNO „Unet NT“ (jedna poruka po ulaznom mailu, samo agenti@, posle COMMIT-a; tmpNTDokument.ObavestenjePoslato) i „Razlika“
    /// (najviše jednom po skupu crvenih redova; u istoj poruci kada nastane u istom mailu). Punjenje iz arhive i ponovna obrada ne šalju ništa.
    /// </summary>
    internal static class NtKontrola
    {
        /// <summary>Slanje (test T13 ga zamenjuje lažnim). Vraća true kada je poruka otišla.</summary>
        internal static Func<AgentConfig, MimeMessage, bool> Slanje = (cfg, m) => Mail.Slanje.Posalji(cfg, m);

        /// <summary>Samo za test T13: dozvoljava slanje (lažno) i za probni izvor „Provera“.</summary>
        internal static bool ProbaSlanja;

        private static readonly object Brava = new object();
        private static Ocr ocr;
        private static bool ocrUcitan;
        private static bool javljenoBezTabela;

        public static bool Ukljucena(Func<string, string> podesavanje)
        {
            var v = (podesavanje?.Invoke("NTKontrola") ?? "").Trim();
            return v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "1" || v.Equals("da", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Sme li izvor da šalje INTERNO: samo agent (i test sa lažnim slanjem). Arhiva i Alat nikad.</summary>
        public static bool SmeSlati(string izvor) => izvor == "Agent" || (izvor == "Provera" && ProbaSlanja);

        /// <summary>Kuka iz ObradaPoruke: samo agent (imap, Izvor Agent), ne dryRun, ne odlazni mail. Nikad ne baca izuzetak.</summary>
        public static void PosleObrade(AgentConfig cfg, Log log, UlaznaPoruka u, bool dryRun)
        {
            try
            {
                if (!Ukljucena(k => System.Configuration.ConfigurationManager.AppSettings[k])) return;
                if (dryRun || u?.Poruka == null || u.Odlazni || u.Izvor != "imap") return;
                if (cfg == null || cfg.IzvorUpisa != "Agent" || string.IsNullOrEmpty(cfg.Konekcija)) return;
                lock (Brava)
                {
                    if (!ocrUcitan) { ocr = NtMail.NoviOcr(cfg); ocrUcitan = true; }
                    var ulaz = NtMail.IzPoruke(u.Poruka, u.Uid, ocr, s => log?.Info("  NT: " + s), true);
                    if (ulaz == null) return;
                    var pragovi = NtPragovi.IzPodesavanja(k => System.Configuration.ConfigurationManager.AppSettings[k]);
                    var ishod = Obradi(cfg, cfg.Konekcija, "Agent", ulaz, pragovi, s => log?.Upozorenje(s));
                    if (ishod != null)
                        log?.Info("  NT: UID " + u.Uid + " – pošiljki " + ishod.Posiljki + ", novih NT " + ishod.NoviNt.Count + ", razlika " + ishod.Razlike.Count
                                  + (ishod.Poruka != null ? (ishod.Poslato ? ", INTERNO poslato" : ", INTERNO NIJE poslato") : ""));
                }
            }
            catch (Exception ex)
            {
                try { log?.Upozorenje("NT kontrola: UID " + u?.Uid + " – " + ex.GetType().Name + ": " + ex.Message + " (obrada maila nije promenjena)"); } catch { }
            }
        }

        /// <summary>Upis jednog maila i INTERNO. Izvor „Agent“ (server) ili „Provera“ (test). Vraća null kada tabele ne postoje.</summary>
        internal static NtKontrolaIshod Obradi(AgentConfig cfg, string konekcija, string izvor, NtMailUlaz ulaz, NtPragovi pragovi, Action<string> warn)
        {
            var ishod = new NtKontrolaIshod();
            using (var b = new NtBaza(konekcija, izvor, pragovi, warn))
            {
                if (!b.ImaTabele())
                {
                    if (!javljenoBezTabela) { warn?.Invoke("NT kontrola: nema tabela planiranje.tmpNT* (OP_940, OP_943) – preskočeno"); javljenoBezTabela = true; }
                    return null;
                }
                b.Salje = SmeSlati(izvor);
                var upisi = b.Upisi(ulaz);   // svaka pošiljka je već COMMIT-ovana
                ishod.Posiljki = upisi.Count;
                ishod.PosiljkaIds = upisi.Select(x => x.PosiljkaID).Distinct().ToList();
                if (!SmeSlati(izvor) || upisi.Count == 0) return ishod;

                ishod.NoviNt = b.NoviNtZaObavestenje(upisi.Select(x => x.PosiljkaID).Distinct().ToList());
                ishod.Razlike = upisi.Where(x => TrebaRazlika(x, b.ImaOtisakJavljen)).ToList();
                if (ishod.NoviNt.Count == 0 && ishod.Razlike.Count == 0) return ishod;

                ishod.Poruka = Poruka(cfg, ulaz, ishod);
                try { ishod.Poslato = Slanje(cfg, ishod.Poruka); }
                catch (Exception ex) { warn?.Invoke("NT kontrola: INTERNO nije poslato (" + ex.Message + ")"); ishod.Poslato = false; }
                // v3.8.4 (K10, odluka 28.12.): razlika mase faktura / izvozna deklaracija ide i pošiljaocu – isti prekidač kao CIM izveštaji
                try
                {
                    ishod.PorukaPosiljaocu = PorukaPosiljaocu(cfg, ulaz, ishod.Razlike);
                    if (ishod.PorukaPosiljaocu != null && ishod.Poslato && !Slanje(cfg, ishod.PorukaPosiljaocu)) warn?.Invoke("NT kontrola: izveštaj pošiljaocu nije poslat");
                }
                catch (Exception ex) { warn?.Invoke("NT kontrola: izveštaj pošiljaocu nije poslat (" + ex.Message + ")"); }
                if (ishod.Poslato && ishod.NoviNt.Count > 0)
                    b.OznaciObavestenje(ishod.NoviNt.Select(x => x.DokumentID).ToList());
                if (ishod.Poslato)
                    foreach (var r in ishod.Razlike) b.OznaciRazliku(r.PosiljkaID, r.Rezultat.OtisakCrvenih);
            }
            return ishod;
        }

        /// <summary>
        /// „Razlika“ za pošiljku: samo RAZLIKA i skup crvenih redova o kome još nije javljeno. Sa kolonom OtisakJavljen (OP_944) – otisak ≠ javljen
        /// (i bez novih dokumenata: poruka izgubljena padom pre slanja ide sa sledećim upisom); bez kolone – po starom (novi dokumenti i promenjen otisak).
        /// </summary>
        internal static bool TrebaRazlika(NtUpisPosiljke x, bool imaOtisakJavljen)
        {
            if (x?.Rezultat == null || x.Rezultat.Status != "RAZLIKA" || string.IsNullOrEmpty(x.Rezultat.OtisakCrvenih)) return false;
            if (imaOtisakJavljen) return !string.Equals(x.Rezultat.OtisakCrvenih, x.OtisakJavljen, StringComparison.Ordinal);
            return x.NovihDokumenata > 0 && !string.Equals(x.Rezultat.OtisakCrvenih, x.StaroOtisakCrvenih, StringComparison.Ordinal);
        }

        /// <summary>v3.8.4 (K10): crveni redovi mase u kojima se razlikuju faktura i EX (ne razlika samo prema NT-u). Čista funkcija.</summary>
        internal static List<NtRed> RazlikeMase(IEnumerable<NtRed> redovi)
        {
            decimal? Kg(string s) => decimal.TryParse(System.Text.RegularExpressions.Regex.Replace(s ?? "", @"[^\d,.\-]", ""), NumberStyles.Number, CultureInfo.GetCultureInfo("sr-Latn-RS"), out var v) ? v : (decimal?)null;
            return (redovi ?? Enumerable.Empty<NtRed>()).Where(x => x.Ocena == NtOcena.CRVENO && ((x.Podatak ?? "").StartsWith("Bruto", StringComparison.Ordinal) || (x.Podatak ?? "").StartsWith("Neto", StringComparison.Ordinal)))
                .Where(x => Kg(x.Faktura) is decimal f && Kg(x.EX) is decimal e && f > 0 && e > 0 && Math.Abs(f - e) > 1m).ToList();
        }

        internal static string KljucRazlike(NtRed x) => x.Podatak + "|" + x.Faktura + "|" + x.EX;

        /// <summary>v3.8.4 (K10): izveštaj pošiljaocu NT dokumenata o razlici mase faktura / EX; null = nema razlike mase ili pošiljalac nije spoljni. Test → samo agenti@.</summary>
        internal static MimeMessage PorukaPosiljaocu(AgentConfig cfg, NtMailUlaz ulaz, IEnumerable<NtUpisPosiljke> razlike)
        {
            // pregled koda 3.8.4: ispravka se traži samo od onoga ko je ovim mailom poslao fakturu ili izvoznu deklaraciju
            if (!(ulaz.Dokumenti ?? new List<NtDokument>()).Any(d => d.Vrsta == NtVrsta.Faktura || d.Vrsta == NtVrsta.EX)) return null;
            var od = PrimaociLive.Ocisti(ulaz.Posiljalac);
            if (od.Length == 0 || Baza.UpisUBazu.InterniPosiljalacDogadjaja(od)) { od = PrimaociLive.Prvobitni(ulaz.Poruka) ?? ""; if (od.Length == 0) return null; }
            var redovi = (razlike ?? Enumerable.Empty<NtUpisPosiljke>()).Select(r => (r, m: RazlikeMase(r.Rezultat?.Redovi).Where(x => !r.RanijeRazlikeMase.Contains(KljucRazlike(x))).ToList())).Where(x => x.m.Count > 0).ToList();
            if (redovi.Count == 0) return null;
            var en = Obrada.EngleskiZaPosiljaoca(od, cfg.JeInterni, ulaz.Naslov, ulaz.Tekst);
            var live = cfg.Rezim == Rezim.Live;
            var sb = new StringBuilder();
            if (!live) { sb.AppendLine("[TEST] U Live režimu išlo bi na: To: " + od + "; Cc: –."); sb.AppendLine(); }
            sb.AppendLine(en ? "Dear Sir or Madam," : "Poštovani,");
            sb.AppendLine();
            sb.AppendLine(en ? "The weight on the invoice differs from the weight on the export declaration. Please check and send us the corrected document:"
                             : "Masa na fakturi se razlikuje od mase na izvoznoj deklaraciji. Molimo da proverite i pošaljete ispravljen dokument:");
            foreach (var (r, m) in redovi)
                foreach (var red in m)
                    sb.AppendLine("  - " + (string.IsNullOrEmpty(r.Jedinica) ? "" : r.Jedinica + ", ") + (red.Podatak.StartsWith("Bruto", StringComparison.Ordinal) ? (en ? "gross weight" : "bruto masa") : (en ? "net weight" : "neto masa"))
                                  + (red.Grupa != null && red.Grupa.StartsWith("Faktura", StringComparison.Ordinal) ? " (" + (en ? "invoice" + red.Grupa.Substring(7) : "faktura" + red.Grupa.Substring(7)) + ")" : "")
                                  + ": " + (en ? "invoice " : "faktura ") + red.Faktura + " kg, " + (en ? "export declaration " : "izvozna deklaracija ") + red.EX + " kg");
            sb.AppendLine();
            sb.AppendLine(en ? "Best regards," : "Srdačan pozdrav,");
            sb.AppendLine("Kombinovani prevoz d.o.o.");
            sb.AppendLine(string.IsNullOrWhiteSpace(cfg.PotpisEmail) ? "priprema@kprevoz.co.rs" : cfg.PotpisEmail);
            var naslov = PrimaociLive.Naslov(ulaz.Naslov, en).Replace("CIM check: corrections required", "NT check: weight difference").Replace("CIM provera: potrebne ispravke", "NT provera: razlika mase");
            return Mail.Slanje.Nova(cfg, new[] { live ? od : Mail.Slanje.TestnaAdresa }, null, naslov, sb.ToString(), ulaz.Poruka);
        }

        internal static MimeMessage Poruka(AgentConfig cfg, NtMailUlaz ulaz, NtKontrolaIshod ishod)
        {
            var ci = CultureInfo.GetCultureInfo("sr-Latn-RS");
            var sb = new StringBuilder();
            var naslov = ishod.NoviNt.Count > 0
                ? "[CimProvera] NT: unet NT (" + ishod.NoviNt.Count + ")" + (ishod.Razlike.Count > 0 ? " i razlika (" + ishod.Razlike.Count + ")" : "")
                : "[CimProvera] NT: razlika (" + ishod.Razlike.Count + ")";
            naslov += " – UID " + ulaz.UID;
            sb.AppendLine("INTERNO – kontrola dokumenata NT (samo evidencija, agent ništa ne ispravlja).");
            sb.AppendLine("Mail UID " + ulaz.UID + " od " + ulaz.Posiljalac + ", naslov „" + ulaz.Naslov + "“" + (ulaz.Primljeno.HasValue ? ", primljen " + ulaz.Primljeno.Value.ToString("dd.MM.yyyy HH:mm") : "") + ".");
            if (ishod.NoviNt.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Unet NT (" + ishod.NoviNt.Count + "):");
                int i = 0;
                foreach (var n in ishod.NoviNt)
                {
                    sb.AppendLine((++i) + ". LRN " + n.LRN + (string.IsNullOrEmpty(n.MRN) ? " (MRN još nema)" : ", MRN " + n.MRN));
                    sb.AppendLine("   jedinica / kola: " + Prazno(string.Join(" / ", new[] { n.Jedinica, n.Tablica }.Where(x => !string.IsNullOrEmpty(x))))
                                  + "; ispostava: " + Prazno(n.Polazna) + " → " + Prazno(n.Odredisna));
                    sb.AppendLine("   bruto: " + (n.Bruto.HasValue ? n.Bruto.Value.ToString("N3", ci) + " kg" : "–") + "; koleta: " + (n.Koleta?.ToString() ?? "–")
                                  + "; fakture: " + Prazno(Skrati(n.Fakture, 300)));
                    sb.AppendLine("   posao: " + (n.JobID.HasValue ? n.JobID.Value + " (predlog)" : "bez posla" + (string.IsNullOrEmpty(n.JobKandidati) ? "" : " – kandidati " + n.JobKandidati))
                                  + "; ocena: " + TmpNtUpiti.StatusRecima(n.Status) + (n.Crvenih > 0 || n.Zutih > 0 ? " (crvenih " + n.Crvenih + ", žutih " + n.Zutih + ")" : "")
                                  + "; pošiljka #" + n.PosiljkaID);
                }
            }
            foreach (var r in ishod.Razlike)
            {
                sb.AppendLine();
                sb.AppendLine("RAZLIKA – pošiljka #" + r.PosiljkaID + (string.IsNullOrEmpty(r.Jedinica) ? "" : " (" + r.Jedinica + ")") + ", crvenih redova " + r.Rezultat.Crvenih + ":");
                foreach (var red in r.Rezultat.Redovi.Where(x => x.Ocena == NtOcena.CRVENO))
                    sb.AppendLine("   - " + red.Grupa + " / " + red.Podatak + ": faktura " + Prazno(red.Faktura) + Strana(red.StranaFaktura) + ", EX " + Prazno(red.EX) + Strana(red.StranaEX)
                                  + ", NT " + Prazno(red.NT) + Strana(red.StranaNT) + (string.IsNullOrEmpty(red.Razlika) ? "" : "; razlika " + red.Razlika)
                                  + (red.Podatak == NtPoredjenje.PodatakStatusa ? "; " + red.Razlog : ""));
            }
            sb.AppendLine();
            sb.AppendLine("Pregled: Saobracaj → tmpNT (Kontrola dokumenata NT).");
            sb.AppendLine("Server: " + Environment.MachineName + ", " + DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm zzz"));
            return Mail.Slanje.Nova(cfg, new[] { Mail.Slanje.TestnaAdresa }, null, naslov, sb.ToString());
        }

        private static string Prazno(string s) => string.IsNullOrWhiteSpace(s) ? "–" : s;
        private static string Strana(int? s) => s.HasValue ? " (str. " + s.Value + ")" : "";
        private static string Skrati(string s, int n) => s == null || s.Length <= n ? s : s.Substring(0, n - 3) + "...";
    }
}
