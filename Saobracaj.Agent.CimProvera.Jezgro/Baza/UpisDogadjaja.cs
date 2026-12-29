using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Prilozi;

namespace Saobracaj.Agent.CimProvera.Baza
{
    internal sealed partial class UpisUBazu
    {
        /// <summary>
        /// v3.0.1 (5): naslov bez prefiksa odgovora i prosleđivanja („RE:“, „FW:“, „AW:“, „WG:“, „Odg:“, „TR:“, „SV:“, „[EXTERNAL]“) – za nit.
        /// </summary>
        /// <summary>
        /// v3.8.0 (B3, N42): naslov niti iz zaglavlja reda istorije „Mail“ („16.12.2026 11:33 posiljalac@x.pl: Aviso next Surcin Train (SURC017)“) – samo kada je
        /// datum tog maila u prozoru niti (−14 / +1 dan od datuma maila koji se obrađuje); inače null.
        /// </summary>
        internal static string NitIzZaglavlja(string zaglavlje, DateTime primljeno)
        {
            var mz = Regex.Match(zaglavlje ?? "", @"^(\d{2}\.\d{2}\.\d{4} \d{2}:\d{2}) [^\r\n]*?: (.+)$", RegexOptions.Singleline);
            if (!mz.Success || !DateTime.TryParseExact(mz.Groups[1].Value, "dd.MM.yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)) return null;
            if (d < primljeno.AddDays(-14) || d > primljeno.AddDays(1)) return null;
            return NaslovNiti(mz.Groups[2].Value);
        }

        internal static string NaslovNiti(string naslov)
        {
            var t = (naslov ?? "").Trim();
            string pre;
            do
            {
                pre = t;
                t = Regex.Replace(t, @"^\s*(\[[^\]]{1,20}\]\s*)?(re|fw|fwd|aw|wg|odg|odgovor|tr|sv|vs|rv|r|i|ant|res|enc)\s*(\[\d+\])?\s*:\s*", "", RegexOptions.IgnoreCase).Trim();
            } while (t != pre && t.Length > 0);
            return Regex.Replace(Slicnost.Osnovno(t), @"\s+", " ").Trim();
        }

        /// <summary>
        /// v3.0.1 (5): posao za događaje maila koji nema svoj posao (mail bez dokumenata: „Announcement Surčin – Alesd“, „status for empty
        /// train exGK33“, „Lukavac02“). Redom: (1) nit – In-Reply-To/References i naslov bez RE/FW; (2) ID najave („ID nnnn“);
        /// (3) broj voza ili referenca; (4) relacija iz naslova + datum (± 5 dana). Veza je sigurna samo kada korak daje JEDAN posao;
        /// inače se nastavlja, a nađeni poslovi su kandidati.
        /// </summary>
        /// <summary>v3.3.8 (C4): partner (naziv iz Partnerji) je naveden u tekstu maila – bar jedna značajna reč naziva (≥ 5 slova, nije pravna forma ni opšta reč) kao reč teksta.</summary>
        internal static bool PartnerUTekstu(string naziv, string tekst)
        {
            if (string.IsNullOrWhiteSpace(naziv) || string.IsNullOrWhiteSpace(tekst)) return false;
            var t = " " + Regex.Replace(Saobracaj.Common.Text.TekstUtil.Kljuc(tekst), @"[^a-z0-9]+", " ") + " ";
            var opste = new HashSet<string> { "logistics", "logistik", "logistika", "transport", "trans", "cargo", "rail", "railway", "railways", "group", "holding", "trading", "spedition", "doo", "d.o.o", "gmbh", "kft", "s.r.o", "beograd", "srbija", "serbia", "international", "service", "services" };
            return Regex.Split(Saobracaj.Common.Text.TekstUtil.Kljuc(naziv), @"[^a-z0-9]+").Where(w => w.Length >= 5 && !opste.Contains(w)).Any(w => t.Contains(" " + w + " "));
        }

        /// <summary>v3.8.2 (B13, N79): nov deo maila najavljuje nov voz („new loaded train“, „novi voz“, „neuer Zug“). Čista funkcija.</summary>
        internal static bool NovVozUTekstu(string telo)
        {
            var nov = Obrada.TekstPosiljaoca("", Radionica.IzvlacenjeDogadjaja.BezCitata(telo ?? ""));
            return Regex.IsMatch(nov, @"(?i)\b(?:have|got|has|is|for|about|announce|announcing|coming)\s+(?:a\s+|the\s+|one\s+)?(?:new|another)\s+(?:\w+\s+)?train\b|\b(?:imamo|ide|dolazi|sti[zž]e|najavljujemo)\s+(?:jo[sš]\s+jedan\s+|jedan\s+)?nov[ie]?\s+(?:\w+\s+)?(?:voz|vlak)\b|\bneue[rn]?\s+(?:\w+\s+)?Zug\b");
        }

        /// <summary>v3.8.2 (B13): izbor posla za nov voz u staroj niti – isti čvorovi otpravne i uputne (ili iste Stanice2 i smera) kao posao niti, bez ETA, noviji od
        /// posla niti; veza samo kada je takav posao tačno jedan. Čista funkcija.</summary>
        internal static (int? id, string razlog) IzaberiPosaoNovogVoza(IEnumerable<int> bezEta)
        {
            var l = bezEta.Distinct().OrderBy(x => x).ToList();
            if (l.Count == 1) return (l[0], "nov voz u staroj niti – jedini posao iste relacije bez ETA");
            return (null, l.Count == 0 ? "nema posla iste relacije bez ETA" : "više poslova iste relacije bez ETA: " + string.Join(", ", l));
        }

        /// <summary>v3.8.2 (B13): posao novog voza; null = nit nema raniji posao (obična pravila važe). Posao niti čiji je poslednji dokument od pre najviše 4 dana je tekući obrt.</summary>
        private (int? id, string veza, List<string> kandidati)? PosaoNovogVoza(MailZaUpis m)
        {
            var nit = NaslovNiti(m.Naslov);
            var prethodni = new HashSet<string>((m.Prethodni ?? new List<string>()).Select(x => (x ?? "").Trim().Trim('<', '>')).Where(x => x.Length > 3), StringComparer.OrdinalIgnoreCase);
            var posloviNiti = new Dictionary<int, DateTime>(); var redovi = new List<(int job, DateTime t)>();
            using (var cmd = Komanda("SELECT JobID, ISNULL(Naslov, ''), ISNULL(MessageID, ''), Primljeno FROM planiranje.tmpDokument WHERE JobID IS NOT NULL AND Primljeno >= DATEADD(day, -45, @t) AND Primljeno <= DATEADD(day, 1, @t)" + Iz(), "@t", m.Primljeno))
            using (var rd = cmd.ExecuteReader())
                while (rd.Read())
                    if (prethodni.Contains(rd.GetString(2).Trim('<', '>')) || nit.Length >= 5 && NaslovNiti(rd.GetString(1)) == nit) redovi.Add((rd.GetInt32(0), rd.GetDateTime(3)));
            // KorenPosla čita bazu – tek posle zatvaranja čitača (code-review 3.8.2)
            foreach (var (jid, t) in redovi)
            {
                var j = KorenPosla(jid); if (j <= 0) continue;
                if (!posloviNiti.TryGetValue(j, out var p) || t > p) posloviNiti[j] = t;
            }
            if (posloviNiti.Count == 0 || posloviNiti.Values.Max() > m.Primljeno.AddDays(-4)) return null;
            var glavni = posloviNiti.OrderByDescending(x => x.Value).First().Key;
            var bezEta = new List<int>();
            var poslednji = posloviNiti.Values.Max();
            using (var cmd = Komanda(@"SELECT j.ID, j.OtpravnaID, j.UputnaID, n.OtpravnaID, n.UputnaID FROM planiranje.tmpJobs j CROSS JOIN planiranje.tmpJobs n
WHERE n.ID = @n AND j.ID <> n.ID AND j.ETA1 IS NULL AND j.OtpravnaID IS NOT NULL AND j.UputnaID IS NOT NULL
  AND EXISTS (SELECT 1 FROM planiranje.tmpDokument d WHERE d.JobID = j.ID AND d.Primljeno > @p AND d.Primljeno <= DATEADD(day, 1, @t))" + Iz("j") + Aktivan("j"), "@n", glavni, "@p", poslednji, "@t", m.Primljeno))
            using (var rd = cmd.ExecuteReader())
                while (rd.Read())
                    if (!rd.IsDBNull(3) && !rd.IsDBNull(4) && GlavnaStanica(rd.GetInt32(1)) == GlavnaStanica(rd.GetInt32(3)) && GlavnaStanica(rd.GetInt32(2)) == GlavnaStanica(rd.GetInt32(4)) && !posloviNiti.ContainsKey(rd.GetInt32(0))) bezEta.Add(rd.GetInt32(0));
            var (id, razlog) = IzaberiPosaoNovogVoza(bezEta);
            if (id.HasValue) return (id, razlog + " (posao niti " + glavni + " je raniji voz)", new List<string>());
            return (null, null, new List<string> { "mail najavljuje nov voz u staroj niti posla " + glavni + " – " + razlog + "; posao " + glavni + " nije menjan (B13)" });
        }

        /// <summary>v3.8.2 (B7): grupa posla o kojoj poruka govori (prazan povratak = 2) – postavlja <see cref="PosaoZaDogadjaje"/>, koristi upis događaja istog maila.</summary>
        private int? grupaPoruke;

        /// v3.4.0 (A6, O10): <paramref name="samoNit"/> – odgovor KP-a u niti prevoznika: posao samo po niti (korak 1), bez ostalih koraka.
        internal (int? id, string veza, List<string> kandidati) PosaoZaDogadjaje(MailZaUpis m, bool samoNit = false)
        {
            grupaPoruke = null;
            var kandidati = new List<string>();
            (int? id, string veza, List<string> kandidati) Jedan(IEnumerable<int> ids, string opis)
            {
                var l = ids.Distinct().ToList();
                if (l.Count == 1) return (l[0], opis, new List<string>());
                foreach (var j in l) kandidati.Add("posao " + j + ": " + opis);
                return (null, null, null);
            }
            int Broj(string x) => int.TryParse(x, out var v) ? v : 0;

            // (0) v3.2.5 (A1, UID 1131 „we can't take over this wagon 33 87 7929 332-7“): broj kola iz događaja KOLA_ISKLJUCENA – posao čija aktivna teretnica
            // (nije zamenjena, posao iz poslednjih 30 dana) ima ta kola; veza samo kada su kola u tačno jednom poslu
            var kolaDog = m.Dogadjaji.Where(d => d.Tip == "KOLA_ISKLJUCENA" && d.Vrednost.Length > 0).Select(d => d.Vrednost).Distinct().ToList();
            if (kolaDog.Count > 0)
            {
                var ids = new List<int>();
                foreach (var k in kolaDog)
                    ids.AddRange(Kolona("SELECT DISTINCT t.JobID FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice AND t.JobID IS NOT NULL"
                        + (ImaZamenjena() ? " AND ISNULL(t.Zamenjena, 0) = 0" : "") + " JOIN planiranje.tmpJobs j ON j.ID = t.JobID AND j.Kreirano >= DATEADD(day, -30, @t)" + Iz("j") + Aktivan("j")
                        + " WHERE REPLACE(REPLACE(s.BrojKola, '-', ''), ' ', '') = @k", "@t", m.Primljeno, "@k", BrojKolaUic.Cifre(k)).Select(Broj).Where(x => x > 0));
                // v3.3.14 (A5, N9 – UID 3837 Lokorail: kola za isključenje u 4 posla 1794, 3710, 2023, 3481): ista kola u više poslova – prednost ima posao čija
                // oznaka voza (referenca ili teretnica grupe) odgovara oznaci maila (SAD-HER 92 → 3710 grupa 2), zatim najnoviji aktivni posao
                if (ids.Distinct().Count() > 1 && IzaberiPosaoKola(m, ids.Distinct().ToList()) is var izbor && izbor.id.HasValue)
                    return (izbor.id, "broj kola = " + string.Join(", ", kolaDog) + "; " + izbor.veza, new List<string>());
                var r = Jedan(ids, "broj kola = " + string.Join(", ", kolaDog));
                if (r.id.HasValue) return r;
            }

            // (0a) v3.8.2 (B13, N79 – UID 5003 „We have new loaded train from Bosnia“ u niti posla 4812 od 14.12.): nov voz u staroj niti nije posao niti
            if (NovVozUTekstu(m.Telo))
            {
                var nv = PosaoNovogVoza(m);
                if (nv.HasValue) return (nv.Value.id, nv.Value.veza, nv.Value.kandidati);
            }

            // (0b) v3.8.2 (B7, M6): nit sa dva voza serije („(SURC 016) + empty train S15“) – posao čiji dokumenti nose oznaku voza o kome poruka govori; prazan
            // povratak je grupa 2 tog posla. Tačno jedan posao (45 dana), inače obična pravila.
            grupaPoruke = null;
            if (CekajuciDogadjajiNiti.VozPoruke(m.Naslov, m.Telo) is var vp && vp.HasValue)
            {
                var ids = new List<int>();
                using (var cmd = Komanda("SELECT DISTINCT JobID, ISNULL(Naslov, '') FROM planiranje.tmpDokument WHERE JobID IS NOT NULL AND Primljeno >= DATEADD(day, -45, @t) AND Primljeno <= DATEADD(day, 1, @t)" + Iz(), "@t", m.Primljeno))
                using (var rd = cmd.ExecuteReader())
                    while (rd.Read()) if (CekajuciDogadjajiNiti.IstaSerija(CekajuciDogadjajiNiti.OznakaSerije(rd.GetString(1)), vp.Value)) ids.Add(rd.GetInt32(0));
                ids = ids.Distinct().Select(KorenPosla).Where(x => x > 0).Distinct().ToList();
                if (ids.Count == 1)
                {
                    grupaPoruke = vp.Value.prazan ? 2 : 1;
                    return (ids[0], "poruka govori o vozu " + vp.Value.slovo + vp.Value.broj + (vp.Value.prazan ? " (prazan povratak – grupa 2)" : "") + ", oznaka serije u naslovu dokumenata posla (B7)", new List<string>());
                }
            }

            // (1) nit: In-Reply-To / References, pa isti naslov (bez RE/FW) u poslednjih 14 dana
            var prethodni = (m.Prethodni ?? new List<string>()).Select(x => (x ?? "").Trim().Trim('<', '>')).Where(x => x.Length > 3).Distinct().ToList();
            if (prethodni.Count > 0)
            {
                var ids = new List<int>();
                foreach (var g in prethodni.Select((x, i) => (x, i)).GroupBy(x => x.i / 50))
                {
                    var arg = new List<object>(); var imena = new List<string>();
                    foreach (var (x, i) in g) { imena.Add("@p" + i); arg.Add("@p" + i); arg.Add(N(x, 400)); arg.Add("@p" + i + "b"); arg.Add(N("<" + x + ">", 400)); }
                    var sql = "SELECT DISTINCT JobID FROM planiranje.tmpDokument WHERE JobID IS NOT NULL" + Iz() + " AND (MessageID IN (" + string.Join(", ", imena) + ") OR MessageID IN (" + string.Join(", ", imena.Select(x => x + "b")) + "))";
                    ids.AddRange(Kolona(sql, arg.ToArray()).Select(Broj).Where(x => x > 0));
                }
                var r = Jedan(ids, "nit (In-Reply-To/References)");
                // v3.2.6 (B3): nit vodi na posao ispod minimuma (2001), a mail ima referencu / broj voza drugog posla (HER-SAD86 → 1858)
                if (r.id.HasValue && PrednostOznake(m, new[] { r.id.Value }, "posla iz niti") is var bolji && bolji.HasValue) return (bolji.Value.id, bolji.Value.veza, new List<string>());
                if (r.id.HasValue) return r;
            }
            var nit = NaslovNiti(m.Naslov);
            if (nit.Length >= 5)
            {
                var ids = new List<int>();
                using (var cmd = Komanda("SELECT DISTINCT JobID, ISNULL(Naslov, '') FROM planiranje.tmpDokument WHERE JobID IS NOT NULL AND Primljeno >= DATEADD(day, -14, @t) AND Primljeno <= DATEADD(day, 1, @t)" + Iz(), "@t", m.Primljeno))
                using (var rd = cmd.ExecuteReader())
                    while (rd.Read()) if (NaslovNiti(rd.GetString(1)) == nit) ids.Add(rd.GetInt32(0));
                // v3.8.0 (B3, N42 – nit SURC017: 3916 otvara posao iz teksta najave, odgovor 3933 nosi ETA Subotica): mail bez priloga nema red u tmpDokument –
                // posao niti se nalazi i po redu istorije „Mail“ (datum i naslov maila iz zaglavlja napomene, ±14 dana od datuma maila, ne vremena upisa)
                if (ids.Count == 0)
                    using (var cmd = Komanda("SELECT DISTINCT i.JobID, ISNULL(i.Napomena, '') FROM planiranje.tmpJobsIstorija i JOIN planiranje.tmpJobs j ON j.ID = i.JobID WHERE i.Kolona = 'Mail'" + Iz("j") + Aktivan("j")))
                    using (var rd = cmd.ExecuteReader())
                        while (rd.Read())
                            if (rd.IsDBNull(0) ? false : NitIzZaglavlja(rd.GetString(1), m.Primljeno) == nit) ids.Add(rd.GetInt32(0));
                var r = Jedan(ids, "nit (isti naslov bez RE/FW)");
                // v3.2.6 (B3): nit vodi na posao ispod minimuma (2001), a mail ima referencu / broj voza drugog posla (HER-SAD86 → 1858)
                if (r.id.HasValue && PrednostOznake(m, new[] { r.id.Value }, "posla iz niti") is var bolji && bolji.HasValue) return (bolji.Value.id, bolji.Value.veza, new List<string>());
                if (r.id.HasValue) return r;
            }

            // v3.4.0 (A6, O10): odgovor KP-a u niti prevoznika – posao samo po niti; bez jednog posla događaji ostaju nevezani (kandidati iz niti)
            if (samoNit) return (null, null, kandidati.Distinct().Take(10).ToList());

            // (2) ID najave: „ID 1657“ u naslovu, telu ili događaju ID_NAJAVE
            var idNajave = new HashSet<string>(IdIzNaslova(m.Naslov));
            foreach (var x in IdIzNaslova(m.Telo)) idNajave.Add(x);
            // v3.2.5 (A2): ID najave iz KP obrasca ima i 6 cifara („261685“) – ceo broj, ne prvih 5 cifara
            foreach (var d in m.Dogadjaji.Where(d => d.Tip == "ID_NAJAVE")) foreach (Match x in Regex.Matches(d.Vrednost ?? "", @"(?<!\d)\d{3,8}(?!\d)")) idNajave.Add(x.Value);
            if (idNajave.Count > 0)
            {
                var ids = new List<int>();
                using (var cmd = Komanda("SELECT DISTINCT JobID, ISNULL(Naslov, '') FROM planiranje.tmpDokument WHERE JobID IS NOT NULL AND Primljeno >= DATEADD(day, -30, @t)" + Iz(), "@t", m.Primljeno))
                using (var rd = cmd.ExecuteReader())
                    while (rd.Read()) if (IdIzNaslova(rd.GetString(1)).Overlaps(idNajave)) ids.Add(rd.GetInt32(0));
                var r = Jedan(ids, "ID najave " + string.Join("/", idNajave));
                if (r.id.HasValue) return r;
            }

            // (2a) v3.2.5 (odluka korisnika 27.11.): broj avize („Aviso: 45695/14“, „ARR: 45695/14“) – posao za koji je ista aviza već vezana (događaj
            // BROJ_AVIZE, bez OP_926: OSTALO_VAZNO „aviza: …“), poslednjih 30 dana; veza samo kada je takav posao tačno jedan
            var avize = m.Dogadjaji.Where(d => d.Tip == "BROJ_AVIZE" && d.Vrednost.Length > 0).Select(d => d.Vrednost).Distinct().ToList();
            if (avize.Count > 0 && Skalar("SELECT OBJECT_ID(N'planiranje.tmpJobsDogadjaj', N'U')") != null)
            {
                var ids = new List<int>();
                foreach (var a in avize)
                    ids.AddRange(Kolona("SELECT DISTINCT JobID FROM planiranje.tmpJobsDogadjaj WHERE JobID IS NOT NULL AND Kreirano >= DATEADD(day, -30, @t)"
                        + " AND ((Tip = 'BROJ_AVIZE' AND Vrednost = @a) OR (Tip = 'OSTALO_VAZNO' AND Vrednost = @a2))" + Iz(), "@t", m.Primljeno, "@a", a, "@a2", PrefiksAvize + a).Select(Broj).Where(x => x > 0));
                var r = Jedan(ids, "aviza = " + string.Join(", ", avize));
                if (r.id.HasValue) return r;
            }

            // (3) broj voza ili referenca posla (r8): iz događaja BROJ_VOZA, naslova i teksta maila
            {
                var (oid, opis, oids) = PoOznaci(m);
                if (oid.HasValue) return (oid, opis, new List<string>());
                foreach (var j in oids) kandidati.Add("posao " + j + ": broj voza / referenca");
                // (3a) v3.3.12 (K5e, UID 2122 „Re: 26G742 KP/LTE“ → 1731 sa referencom 26X621): broj voza je već vezan za posao (događaj BROJ_VOZA istog broja
                // vezan nit-om / ID-om najave) – veza samo kada je to tačno jedan aktivan posao i poslednja veza je iz tekućeg obrta (≤ 4 dana, šatl B11)
                // code-review 3.3.12: vreme veze = prijem maila događaja (tmpDokument.Primljeno, ne vreme obrade), broj voza poređen normalizovan
                var brojevi = m.Dogadjaji.Where(d => d.Tip == "BROJ_VOZA" && NormOznaka(d.Vrednost).Length >= 3).Select(d => NormOznaka(d.Vrednost)).Distinct().ToList();
                if (oids.Count == 0 && brojevi.Count > 0 && Skalar("SELECT OBJECT_ID(N'planiranje.tmpJobsDogadjaj', N'U')") != null)
                {
                    var vezani = new List<(int job, DateTime kreirano)>();
                    using (var cmd = Komanda("SELECT e.JobID, COALESCE(d.Primljeno, e.Kreirano), ISNULL(e.Vrednost, '') FROM planiranje.tmpJobsDogadjaj e"
                        + " JOIN planiranje.tmpJobs j ON j.ID = e.JobID LEFT JOIN planiranje.tmpDokument d ON d.ID = e.DokumentID"
                        + " WHERE e.Tip = 'BROJ_VOZA' AND COALESCE(d.Primljeno, e.Kreirano) >= DATEADD(day, -30, @t) AND COALESCE(d.Primljeno, e.Kreirano) <= DATEADD(day, 1, @t)"
                        + Iz("j") + Aktivan("j"), "@t", m.Primljeno))
                    using (var rd = cmd.ExecuteReader())
                        while (rd.Read())
                            if (brojevi.Contains(NormOznaka(rd.GetString(2)))) vezani.Add((rd.GetInt32(0), rd.GetDateTime(1)));
                    if (PosaoPoVezanomBrojuVoza(vezani, m.Primljeno) is int vj)
                        return (vj, "broj voza " + string.Join("/", brojevi) + " već vezan za posao (tekući obrt)", new List<string>());
                    foreach (var j in vezani.Select(x => x.job).Distinct().Take(5)) kandidati.Add("posao " + j + ": broj voza već vezan (događaj)");
                }
            }

            // (3b) v3.8.1 (B6, M6 – SURC015/016): oznaka serije voza u naslovu maila je u naslovu maila sa dokumentima posla („Aviso next Surcin Train (SURC015)“ nosi
            // CUV posla 2612), poslednjih 45 dana; veza samo kada je takav posao tačno jedan
            var serija = CekajuciDogadjajiNiti.OznakaSerije(m.Naslov);
            if (serija.Length > 0)
            {
                var ids = new List<int>();
                using (var cmd = Komanda("SELECT DISTINCT JobID, ISNULL(Naslov, '') FROM planiranje.tmpDokument WHERE JobID IS NOT NULL AND Primljeno >= DATEADD(day, -45, @t) AND Primljeno <= DATEADD(day, 1, @t)" + Iz(), "@t", m.Primljeno))
                using (var rd = cmd.ExecuteReader())
                    while (rd.Read()) if (CekajuciDogadjajiNiti.OznakaSerije(rd.GetString(1)) == serija) ids.Add(rd.GetInt32(0));
                var r = Jedan(ids.Distinct().ToList().Select(KorenPosla).Where(x => x > 0), "oznaka serije voza " + serija + " u naslovu dokumenata posla");
                if (r.id.HasValue) return r;
            }

            // (4) relacija iz naslova („Surčin – Alesd“, „Bor teretna - Subotica gr“) + datum ± 5 dana
            if (pk != null)
            {
                var delovi = Regex.Split(m.Naslov ?? "", @"\s+[-–—>]+\s+|\s*–\s*|\s+(?:to|do|nach|za)\s+", RegexOptions.IgnoreCase)
                    .Select(x => Regex.Replace(x, @"(?i)^.*?(announcement|najava|status|aviso|avis|train|voz)\b[^\p{L}]*", "").Trim(' ', ',', ':', '-'))
                    .Where(x => x.Length >= 3).ToList();
                var stanice = new HashSet<int>();
                foreach (var d in delovi.Take(4))
                {
                    var s = pk.Stanica(d);
                    if (s.Id.HasValue && s.Pouzdanost >= 90) stanice.Add(s.Id.Value);
                }
                if (stanice.Count >= 2)
                {
                    var ids = new List<int>();
                    using (var cmd = Komanda(@"SELECT ID, OtpravnaID, UputnaID, Stanica1ID, Stanica3ID FROM planiranje.tmpJobs WHERE Kreirano >= DATEADD(day, -5, @t) AND Kreirano <= DATEADD(day, 5, @t)" + Iz() + Aktivan(), "@t", m.Primljeno))
                    using (var rd = cmd.ExecuteReader())
                        while (rd.Read())
                        {
                            var st = Enumerable.Range(1, 4).Where(i => !rd.IsDBNull(i)).Select(i => rd.GetInt32(i)).ToList();
                            if (stanice.Count(st.Contains) >= 2) ids.Add(rd.GetInt32(0));
                        }
                    var r = Jedan(ids, "relacija + datum");
                    if (r.id.HasValue) return r;
                }
            }
            // (5) v3.3.8 (C4 / K18 / W9: „telekomanda u kvaru Golubinci–Šid, postavka u Kukujevce“ → Eurolog, GP Rail „voz 45895 stigao u Šid“): stanica događaja +
            // pošiljalac / primalac / platilac posla naveden u mailu – samo otvoren posao tekućeg obrta (grupa čeka, posao iz poslednjih 20 dana), tačno jedan
            {
                var staniceDog = new HashSet<int>(m.Dogadjaji.Where(d => d.MestoID.HasValue).Select(d => d.MestoID.Value));
                if (pk != null)
                    foreach (var d in m.Dogadjaji.Where(d => !d.MestoID.HasValue && (d.MestoTekst ?? "").Length >= 3))
                        if (pk.Stanica(d.MestoTekst) is Pogodak ps && ps.Id.HasValue && ps.Pouzdanost >= 90) staniceDog.Add(ps.Id.Value);
                if (staniceDog.Count > 0)
                {
                    var tekst = (m.Posiljalac ?? "") + " " + (m.Naslov ?? "") + " " + (m.Telo ?? "");
                    var poStanici = new List<int>(); var poPartneru = new List<int>();
                    var sp = string.Join(",", staniceDog);
                    using (var cmd = Komanda(@"SELECT j.ID, ISNULL(p1.PaNaziv, '') + '|' + ISNULL(p2.PaNaziv, '') + '|' + ISNULL(p3.PaNaziv, '') + '|' + ISNULL(p4.PaNaziv, '') + '|' + ISNULL(p5.PaNaziv, '')
FROM planiranje.tmpJobs j
LEFT JOIN dbo.Partnerji p1 ON p1.PaSifra = j.PosiljalacID1 LEFT JOIN dbo.Partnerji p2 ON p2.PaSifra = j.PrimalacID1 LEFT JOIN dbo.Partnerji p3 ON p3.PaSifra = j.PosiljalacID2
LEFT JOIN dbo.Partnerji p4 ON p4.PaSifra = j.PrimalacID2 LEFT JOIN dbo.Partnerji p5 ON p5.PaSifra = j.PlatilacID
WHERE j.Kreirano >= DATEADD(day, -20, @t) AND j.Kreirano <= DATEADD(day, 1, @t) AND (ISNULL(j.StanjeGrupe1, '') = 'CEKA' OR ISNULL(j.StanjeGrupe2, '') = 'CEKA')
  AND (j.Stanica1ID IN (" + sp + ") OR j.Stanica2ID IN (" + sp + ") OR j.Stanica3ID IN (" + sp + ") OR j.OtpravnaID IN (" + sp + ") OR j.UputnaID IN (" + sp + "))" + Iz("j") + Aktivan("j"), "@t", m.Primljeno))
                    using (var rd = cmd.ExecuteReader())
                        while (rd.Read())
                        {
                            poStanici.Add(rd.GetInt32(0));
                            if (rd.GetString(1).Split('|').Any(n => PartnerUTekstu(n, tekst))) poPartneru.Add(rd.GetInt32(0));
                        }
                    if (poPartneru.Distinct().Count() == 1) return (poPartneru[0], "stanica događaja + partner posla u mailu (tekući obrt)", new List<string>());
                    foreach (var j in poStanici.Distinct().Take(5)) kandidati.Add("posao " + j + ": stanica događaja" + (poPartneru.Contains(j) ? " + partner" : "") + " (tekući obrt)");
                }
            }
            return (null, null, kandidati.Distinct().Take(10).ToList());
        }

        /// <summary>
        /// v3.3.14 (A5): oznake voza po grupi posla – referenca posla (grupa 1) i oznake aktivnih teretnica grupe (Referenca, ime fajla u Napomeni):
        /// „Specification and CIM Novi Sad-Herne 92“ → SADHER92 (grupa 2). Ključ = normalizovana oznaka, vrednost = grupa.
        /// </summary>
        internal Dictionary<string, int> OznakeGrupePosla(int j)
        {
            var r = new Dictionary<string, int>(StringComparer.Ordinal);
            var sql = "SELECT ISNULL(t.Grupa, 1), ISNULL(t.Referenca, '') + ' | ' + ISNULL(t.Napomena, '') FROM planiranje.tmpTeretnica t WHERE t.JobID = @j"
                      + (ImaZamenjena() ? " AND ISNULL(t.Zamenjena, 0) = 0" : "");
            try
            {
                using (var cmd = Komanda(sql, "@j", j))
                using (var rd = cmd.ExecuteReader())
                    while (rd.Read())
                    {
                        var g = Convert.ToInt32(rd.GetValue(0));
                        foreach (var o in OznakeRelacije(rd.GetString(1))) if (!r.ContainsKey(o)) r[o] = g;
                    }
            }
            catch (System.Data.SqlClient.SqlException ex) { ZabeleziSqlGresku(ex); }
            return r;
        }

        /// <summary>
        /// v3.3.14 (A5): oznaka šatla iz teksta – „SAD-HER 92“, „HER-SAD91“ i relacija „Novi Sad-Herne 92“ (prva tri slova poslednje reči svake stanice + broj).
        /// </summary>
        internal static HashSet<string> OznakeRelacije(string tekst)
        {
            var s = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(tekst ?? "", @"(?<![A-Za-z])([A-Za-z]{3})\s*[-–]\s*([A-Za-z]{3})\s*(\d{2,3})(?!\d)"))
                s.Add(NormOznaka(m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value));
            foreach (Match m in Regex.Matches(tekst ?? "", @"(\p{L}{3,})\s*[-–]\s*(\p{L}{3,})\s+(\d{2,3})(?!\d)"))
            {
                string Kod(string x) => NormOznaka(Saobracaj.Common.Text.TekstUtil.Kljuc(x)).Length >= 3 ? NormOznaka(Saobracaj.Common.Text.TekstUtil.Kljuc(x)).Substring(0, 3) : "";
                var a = Kod(m.Groups[1].Value); var b = Kod(m.Groups[2].Value);
                if (a.Length == 3 && b.Length == 3 && a != b) s.Add(a + b + m.Groups[3].Value);
            }
            return s;
        }

        /// <summary>v3.8.0 (B1, M6): oznake šatla Novi Sad – Herne u rečenici („HER-SAD 92“, „SAD-HER93“, „HER-SAD 087“ → HERSAD87).</summary>
        internal static List<string> OznakeSatla(string recenica)
        {
            var l = new List<string>();
            foreach (Match m in Regex.Matches(recenica ?? "", @"(?<![A-Za-z])(SAD|HER)\s*[-–]?\s*(HER|SAD)\s*[-–]?\s*0*(\d{1,3})(?!\d)", RegexOptions.IgnoreCase))
            {
                var a = m.Groups[1].Value.ToUpperInvariant(); var b = m.Groups[2].Value.ToUpperInvariant();
                if (a == b) continue;
                var o = a + b + m.Groups[3].Value;
                if (!l.Contains(o)) l.Add(o);
            }
            return l;
        }

        /// <summary>
        /// v3.8.0 (B1, M6 – 61 nevezan događaj šatla SAD-HER/HER-SAD): događaj mail-a bez posla (nedeljni plan, aviso, „HER-SAD 92 is on the way“) se vezuje
        /// po oznaci šatla iz SVOJE rečenice. Broj šatla raste svaki obrt, pa je oznaka jedinstvena: posao čija je referenca ta oznaka ili čija teretnica
        /// grupe nosi tu oznaku („Novi Sad-Herne 92“), posao iz poslednjih 60 dana; pripojen posao vodi na posao kome je pripojen. Grupa: HER-SAD = dolazak (1),
        /// SAD-HER = odlazak (2). Veza samo kada sve oznake rečenice daju tačno jedan posao; inače null (kandidati ostaju kao ranije).
        /// </summary>
        internal (int job, int? grupa, string veza)? PosaoSatla(string recenica, DateTime primljeno)
        {
            var oznake = OznakeSatla(recenica);
            if (oznake.Count == 0) return null;
            var poslovi = new List<(int id, string refN, int? pripojen)>();
            using (var cmd = Komanda("SELECT ID, ISNULL(Referenca, ''), PripojenPoslu FROM planiranje.tmpJobs WHERE Kreirano >= DATEADD(day, -60, @t) AND Kreirano <= DATEADD(day, 2, @t)" + Iz(), "@t", primljeno))
            using (var rd = cmd.ExecuteReader())
                while (rd.Read()) poslovi.Add((rd.GetInt32(0), NormOznaka(rd.GetString(1)), rd.IsDBNull(2) ? (int?)null : Convert.ToInt32(rd.GetValue(2))));
            var teretnice = new List<(int job, string tekst)>();
            using (var cmd = Komanda("SELECT t.JobID, ISNULL(t.Referenca, '') + ' | ' + ISNULL(t.Napomena, '') FROM planiranje.tmpTeretnica t JOIN planiranje.tmpJobs j ON j.ID = t.JobID"
                + " WHERE j.Kreirano >= DATEADD(day, -60, @t) AND j.Kreirano <= DATEADD(day, 2, @t)" + (ImaZamenjena() ? " AND ISNULL(t.Zamenjena, 0) = 0" : "") + Iz("j"), "@t", primljeno))
            using (var rd = cmd.ExecuteReader())
                while (rd.Read()) teretnice.Add((rd.GetInt32(0), rd.GetString(1)));
            var pripojen = poslovi.Where(p => p.pripojen.HasValue).ToDictionary(p => p.id, p => p.pripojen.Value);
            int Glavni(int j) { for (var i = 0; i < 5 && pripojen.TryGetValue(j, out var g); i++) j = g; return j; }
            var nadjeni = new List<(int job, int grupa, string o)>();
            foreach (var o in oznake)
            {
                var ids = new HashSet<int>(poslovi.Where(p => p.refN == o).Select(p => Glavni(p.id)));
                foreach (var t in teretnice) if (OznakeRelacije(t.tekst).Contains(o)) ids.Add(Glavni(t.job));
                if (ids.Count != 1) return null;
                nadjeni.Add((ids.First(), o.StartsWith("HER", StringComparison.Ordinal) ? 1 : 2, o));
            }
            if (nadjeni.Select(x => x.job).Distinct().Count() != 1) return null;
            var grupe = nadjeni.Select(x => x.grupa).Distinct().ToList();
            return (nadjeni[0].job, grupe.Count == 1 ? grupe[0] : (int?)null, "oznaka šatla " + string.Join(", ", nadjeni.Select(x => x.o)) + " (v3.8.0 B1)");
        }

        /// <summary>v3.3.14 (A5): ista kola u više poslova – posao čija oznaka (referenca ili teretnica grupe) odgovara oznaci maila, inače najnoviji aktivni.</summary>
        internal (int? id, string veza) IzaberiPosaoKola(MailZaUpis m, List<int> ids)
        {
            var oznakeMaila = new HashSet<string>(m.Dogadjaji.Where(d => d.Tip == "BROJ_VOZA").Select(d => NormOznaka(d.Vrednost)).Where(x => x.Length >= 4), StringComparer.Ordinal);
            foreach (var o in OznakeRelacije(m.Naslov)) oznakeMaila.Add(o);
            var poOznaci = new List<(int id, string opis)>();
            foreach (var j in ids)
            {
                var refP = NormOznaka(Skalar("SELECT ISNULL(Referenca, '') FROM planiranje.tmpJobs WHERE ID = @j", "@j", j) as string);
                if (refP.Length >= 4 && oznakeMaila.Contains(refP)) { poOznaci.Add((j, "oznaka voza = referenca posla " + refP)); continue; }
                var og = OznakeGrupePosla(j).Where(kv => oznakeMaila.Contains(kv.Key)).ToList();
                if (og.Count > 0) poOznaci.Add((j, "oznaka voza " + og[0].Key + " = teretnica grupe " + og[0].Value + " posla"));
            }
            if (poOznaci.Select(x => x.id).Distinct().Count() == 1) return (poOznaci[0].id, poOznaci[0].opis + " (ista kola u poslovima " + string.Join(", ", ids) + ")");
            if (poOznaci.Count > 1) return (null, null);
            var najnoviji = Skalar("SELECT TOP 1 ID FROM planiranje.tmpJobs WHERE ID IN (" + string.Join(",", ids) + ") ORDER BY ISNULL(Izmenjeno, Kreirano) DESC, ID DESC");
            return najnoviji == null ? ((int?)null, (string)null) : (Convert.ToInt32(najnoviji), "najnoviji aktivni posao sa istim kolima (poslovi " + string.Join(", ", ids) + ")");
        }

        /// <summary>
        /// Korak (3) vezivanja: broj voza ili referenca posla (r8) iz događaja BROJ_VOZA, naslova i teksta maila – samo cela oznaka (v3.2.5 A5).
        /// Vraća posao kada je tačno jedan, opis veze („referenca = HER-SAD86“) i sve nađene poslove.
        /// </summary>
        internal (int? id, string opis, List<int> ids) PoOznaci(MailZaUpis m)
        {
            var oznake = new HashSet<string>(StringComparer.Ordinal);
            foreach (var d in m.Dogadjaji.Where(d => d.Tip == "BROJ_VOZA")) if (NormOznaka(d.Vrednost).Length >= 3) oznake.Add(NormOznaka(d.Vrednost));
            var bvN = ExcelCitac.BrojVoza(m.Naslov);
            if (NormOznaka(bvN).Length >= 3) oznake.Add(NormOznaka(bvN));
            var posloviRef = new List<(int id, string refN, string vozN, string refT)>();
            var datumPosla = new Dictionary<int, DateTime>();
            using (var cmd = Komanda("SELECT ID, ISNULL(Referenca, ''), ISNULL(Izmenjeno, Kreirano) FROM planiranje.tmpJobs WHERE Kreirano >= DATEADD(day, -30, @t)" + Iz() + Aktivan(), "@t", m.Primljeno))
            using (var rd = cmd.ExecuteReader())
                while (rd.Read())
                {
                    var refT = rd.GetString(1);
                    // v3.2.5 (A5/B, UID 1016/1144 → 1734 „empty“): referenca koja ne prolazi pravilo reference (bez cifre, obična reč, rečenica) ne vezuje
                    if (PosaoIzDokumenata.NijeOznakaReference(refT) != null) refT = "";
                    posloviRef.Add((rd.GetInt32(0), NormOznaka(refT), NormOznaka(ExcelCitac.BrojVozaIzReference(refT)), refT));
                    if (!rd.IsDBNull(2)) datumPosla[rd.GetInt32(0)] = rd.GetDateTime(2);
                }
            var celeOznake = CeleOznake(m.Naslov);
            var poOznaci = new List<(int id, string opis)>();
            foreach (var p in posloviRef)
            {
                if (p.vozN.Length >= 3 && oznake.Contains(p.vozN)) poOznaci.Add((p.id, "broj voza = " + p.vozN));
                // v3.2.5 (A5): referenca samo kao cela oznaka (reč ili niz susednih reči naslova), nikad deo teksta
                else if (p.refN.Length >= 4 && (oznake.Contains(p.refN) || celeOznake.Contains(p.refN))) poOznaci.Add((p.id, "referenca = " + p.refT.Trim()));
                // v3.8.0 (A3, N53): „exSDEE17“ u naslovu = posao čija je referenca SDEE17 pročitana baš iz „exSDEE17“ (r8 / ime fajla); posao „RuSz008“
                // se ne vezuje za „exRuSz008“ (3.6.0: ex = oznaka prethodnog voza) – zato samo uz isti izvorni tekst reference
                else if (p.refN.Length >= 4 && (oznake.Contains("EX" + p.refN) || celeOznake.Contains("EX" + p.refN)) && ReferencaIzEx(p.id, p.refN))
                    poOznaci.Add((p.id, "oznaka ex" + p.refT.Trim() + " = izvor reference posla"));
            }
            var ids = poOznaci.Select(x => x.id).Distinct().ToList();
            // v3.3.5 (C10, 2.12.: 24 od 50 događaja nevezano – „voz br. 280“, „278“, „26G742“): šatl vozi isti broj voza svake nedelje – kada isti broj
            // ima više poslova, događaj ide u posao tekućeg obrta (jedini posao menjan/otvoren u poslednja 4 dana pre maila)
            if (ids.Count > 1)
            {
                if (TekuciObrt(ids, datumPosla, m.Primljeno) is int tek) return (tek, poOznaci.First(x => x.id == tek).opis + " (tekući obrt – posao iz poslednja 4 dana)", ids);
            }
            // v3.3.8 (W9): broj voza (šatl vozi isti broj) ide samo na posao tekućeg obrta – jedini posao tog broja menjan pre više od 7 dana je kandidat, ne veza
            if (ids.Count == 1 && poOznaci.First().opis.StartsWith("broj voza", StringComparison.Ordinal)
                && !IstiObrt(datumPosla.TryGetValue(ids[0], out var dp1) ? dp1 : (DateTime?)null, m.Primljeno))
                return ((int?)null, null, ids);
            return ids.Count == 1 ? (ids[0], poOznaci.First().opis, ids) : ((int?)null, null, ids);

        }

        /// <summary>v3.8.0 (A3): referenca posla je pročitana iz „ex&lt;ref&gt;“ (tekst izvora polja Referenca, npr. „ime fajla: exSDEE17 - Frachtbrief.pdf“).</summary>
        private bool ReferencaIzEx(int job, string refN)
        {
            var l = new List<string>();
            using (var cmd = Komanda("SELECT ISNULL(TekstIzDokumenta, '') FROM planiranje.tmpJobsPolje WHERE JobID = @j AND Kolona = 'Referenca'", "@j", job))
            using (var rd = cmd.ExecuteReader())
                while (rd.Read()) l.Add(rd.GetString(0));
            return l.Any(t => ReferencaIzExTeksta(t, refN));
        }

        internal static bool ReferencaIzExTeksta(string tekst, string refN) =>
            !string.IsNullOrEmpty(refN) && CeleOznake(tekst ?? "").Contains("EX" + refN);

        /// <summary>
        /// v3.3.12 (K5e): od ranijih veza istog broja voza (posao, vreme događaja) – posao kada su sve veze u tačno jednom poslu i poslednja je iz tekućeg
        /// obrta (<see cref="IstiObrt"/>); šatl sa istim brojem u dva posla ili stara veza → null (samo kandidat).
        /// </summary>
        internal static int? PosaoPoVezanomBrojuVoza(IEnumerable<(int job, DateTime kreirano)> vezani, DateTime primljeno)
        {
            var l = (vezani ?? Enumerable.Empty<(int, DateTime)>()).ToList();
            var poslovi = l.Select(x => x.job).Distinct().ToList();
            if (poslovi.Count != 1) return null;
            // code-review 3.3.12: šatl (B11) – isti broj voza posle 4 dana je drugi obrt
            var posl = l.Max(x => x.kreirano);
            return posl >= primljeno.AddDays(-4) && posl <= primljeno.AddDays(1) ? poslovi[0] : (int?)null;
        }

        /// <summary>v3.3.8 (W9): posao je iz tekućeg obrta – menjan/otvoren u poslednjih 7 dana pre maila (ili do dan posle).</summary>
        internal static bool IstiObrt(DateTime? datumPosla, DateTime primljeno) =>
            datumPosla.HasValue && datumPosla.Value >= primljeno.AddDays(-7) && datumPosla.Value <= primljeno.AddDays(1);

        /// <summary>v3.3.5 (C10): od više poslova istog broja voza (šatl) – jedini posao menjan/otvoren u poslednja 4 dana pre maila; inače null.</summary>
        internal static int? TekuciObrt(IEnumerable<int> ids, IDictionary<int, DateTime> datumPosla, DateTime primljeno)
        {
            var skori = ids.Distinct().Where(j => datumPosla.TryGetValue(j, out var dp) && dp >= primljeno.AddDays(-4) && dp <= primljeno.AddDays(1)).ToList();
            return skori.Count == 1 ? skori[0] : (int?)null;
        }

        /// <summary>
        /// v3.2.6 (B3): posao u bazi je ispod minimuma (B1) – nema otpravnu i uputnu, r62 ključ, broj kola ni spisak kola (teretnicu). Takav posao
        /// (2001 „samo uputna Milatovac“) ne odlučuje vezu događaja kada mail ima referencu ili broj voza drugog posla.
        /// </summary>
        internal bool PosaoIspodMinimuma(int jobId)
        {
            var x = Skalar(@"SELECT CASE WHEN (j.OtpravnaID IS NOT NULL AND j.UputnaID IS NOT NULL) OR j.KljucPosiljke LIKE 'r62:%' OR ISNULL(j.BrojKola1, 0) > 0 OR ISNULL(j.BrojKola2, 0) > 0
  OR EXISTS (SELECT 1 FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID) THEN 0 ELSE 1 END FROM planiranje.tmpJobs j WHERE j.ID = @j", "@j", jobId);
            return x != null && Convert.ToInt32(x) == 1;
        }

        /// <summary>v3.2.6 (B3): posao iz niti ili posao maila je ispod minimuma – posao po referenci / broju voza ima prednost (null = nema boljeg).</summary>
        internal (int id, string veza)? PrednostOznake(MailZaUpis m, IEnumerable<int> slabi, string sta)
        {
            var l = slabi.Distinct().ToList();
            if (l.Count == 0 || !l.All(PosaoIspodMinimuma)) return null;
            var (oid, opis, _) = PoOznaci(m);
            if (!oid.HasValue || l.Contains(oid.Value)) return null;
            return (oid.Value, opis + " (prednost nad " + sta + " " + string.Join(", ", l) + " – posao ispod minimuma podataka)");
        }

        /// <summary>
        /// v3.2.5 (A5): cele oznake iz teksta (naslova) – svaka reč i svaki niz od 2–3 susedne reči, normalizovano (NormOznaka). „Visonta – Ostruznica
        /// empty train“ daje EMPTY, EMPTYTRAIN…; „HER-SAD 86“ daje HERSAD, 86, HERSAD86. Referenca posla se poredi samo sa ovim skupom (ne sa delom teksta).
        /// </summary>
        internal static HashSet<string> CeleOznake(string tekst)
        {
            var s = new HashSet<string>(StringComparer.Ordinal);
            var reci = Regex.Split(tekst ?? "", @"[\s,;:()\[\]„“”""'!?]+").Select(NormOznaka).Where(x => x.Length > 0).ToList();
            for (int i = 0; i < reci.Count; i++)
            {
                var t = "";
                for (int k = 0; k < 3 && i + k < reci.Count; k++) { t += reci[i + k]; s.Add(t); }
            }
            return s;
        }
    
        // ------------------------------------------------------------------------------------------- v3.4.0 (A6, O10)

        private static readonly Regex AdresaMaila = new Regex(@"[A-Za-z0-9._%+\-']+@[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}", RegexOptions.Compiled);
        private static readonly Regex NapisaoJe = new Regex(@"(?im)^[ \t>]*(?:On|Am|Le|Il|Dana|Dne|El)\b[^\n]{0,200}?\b(?:wrote|schrieb|a écrit|ha scritto|je napisa[ol]a?|napisal|escribió)\s*:[ \t]*$", RegexOptions.Compiled);

        /// <summary>
        /// v3.4.0 (A6, O10 – UID 3525, 3858): adresa pošiljaoca prve citirane poruke (poruke na koju se odgovara) iz zaglavlja citata („From: X [mailto:x@y]“,
        /// „Von: X &lt;x@y&gt;“, „Od: …“, i adresa u sledećem redu – „From: Catalin-Alexandru Ivascu\n[mailto:…]“, ili „On … X &lt;x@y&gt; wrote:“). Prazno kada citata
        /// nema ili zaglavlje nema adresu. Čista funkcija.
        /// </summary>
        internal static string PrviCitiraniPosiljalac(string telo)
        {
            var t = (telo ?? "").Replace("\r\n", "\n");
            var z = Radionica.IzvlacenjeDogadjaja.ZaglavljeCitata.Match(t);
            var napisao = NapisaoJe.Match(t);
            string zaglavlje = null;
            // zaglavlje citata: red „From:“ i najviše jedan red ispod njega (prelomljena adresa), bez reda „Sent:/Gesendet:/Poslato:…“
            if (z.Success && (!napisao.Success || z.Index <= napisao.Index)) zaglavlje = z.Value;
            else if (napisao.Success) zaglavlje = napisao.Value;
            if (zaglavlje == null) return "";
            var a = AdresaMaila.Match(zaglavlje);
            return a.Success ? a.Value : "";
        }

        /// <summary>v3.4.0 (A6, O10): ETA/ETD sa satom (ne datum + deo dana, ne predložena predaja) – jedini događaji iz odgovora KP-a u niti prevoznika.</summary>
        internal static bool EtaEtdSaSatom(Radionica.Dogadjaj d) =>
            d != null && (d.Tip == "ETA" || d.Tip == "ETD") && d.Vreme.HasValue && Radionica.IzvlacenjeDogadjaja.ImaSat(d.VremeTekst) && string.IsNullOrEmpty(d.Vrednost);

        /// <summary>
        /// v3.4.0 (A6, O10 – odluka korisnika 16.12.: „Izuzetak: ETA/ETD iz odgovora sa @kprevoz.co.rs u niti prevoznika (In-Reply-To/References ka mailu
        /// prevoznika) se upisuje; ostali tekst KP-a ne“). null = pošiljalac nije KP (svi događaji kao do sada); prazna lista = ništa se ne upisuje (odluka
        /// 14.12. – O4); inače samo ETA/ETD sa satom. Nit prevoznika: mail iz References/In-Reply-To u bazi (tmpDokument) od pošiljaoca van @kprevoz.co.rs,
        /// ili citirana poruka (na koju se odgovara) od pošiljaoca van @kprevoz.co.rs. Čista funkcija.
        /// </summary>
        internal static List<Radionica.Dogadjaj> DogadjajiKpOdgovora(string posiljalac, IEnumerable<string> prethodni, string telo, IEnumerable<string> posiljaociNiti,
            List<Radionica.Dogadjaj> dogadjaji, out string razlog)
        {
            razlog = "";
            if (!InterniPosiljalacDogadjaja(posiljalac)) return null;
            var sve = dogadjaji ?? new List<Radionica.Dogadjaj>();
            const string osnova = "pošiljalac je sa @kprevoz.co.rs (odluka 14.12., O4)";
            if (!(prethodni ?? Enumerable.Empty<string>()).Any(x => (x ?? "").Trim().Trim('<', '>').Length > 3)) { razlog = osnova + " – mail nije odgovor u niti"; return new List<Radionica.Dogadjaj>(); }
            var prevoznik = (posiljaociNiti ?? Enumerable.Empty<string>()).FirstOrDefault(a => !string.IsNullOrWhiteSpace(a) && a.Contains("@") && !InterniPosiljalacDogadjaja(a));
            if (prevoznik == null)
            {
                var c = PrviCitiraniPosiljalac(telo);
                if (c.Length > 0 && !InterniPosiljalacDogadjaja(c)) prevoznik = c;
                else { razlog = osnova + " – nit nije sa mailom prevoznika (citirani pošiljalac: " + (c.Length > 0 ? c : "nepoznat") + ")"; return new List<Radionica.Dogadjaj>(); }
            }
            var ok = sve.Where(EtaEtdSaSatom).ToList();
            razlog = ok.Count > 0
                ? "odgovor KP u niti prevoznika (" + prevoznik + ", O10 16.12.): upisuje se samo ETA/ETD sa satom (" + ok.Count + ")" + (sve.Count > ok.Count ? ", ostali događaji (" + (sve.Count - ok.Count) + ") ne" : "") + "; posao samo po niti"
                : osnova + " – odgovor u niti prevoznika (" + prevoznik + "), ali bez ETA/ETD sa satom (ETA bez sata se ne upisuje, O10)";
            return ok;
        }

        /// <summary>
        /// v3.8.4 (K7, odluka 28.12.: ETA/ETD od disp@kprevoz.co.rs se upisuje kada mail ima oznaku voza i tačno vreme): događaji koji se smeju upisati – samo pošiljalac
        /// disp@, oznaka voza u naslovu ili tekstu i ETA/ETD sa satom; inače prazno. Čista funkcija.
        /// </summary>
        internal static List<Radionica.Dogadjaj> DogadjajiDispecera(string posiljalac, string naslov, string telo, IEnumerable<Radionica.Dogadjaj> dogadjaji)
        {
            if (!Regex.IsMatch((posiljalac ?? "").Trim(), @"^<?disp@kprevoz\.co\.rs>?$", RegexOptions.IgnoreCase)) return new List<Radionica.Dogadjaj>();
            var t = (naslov ?? "") + "\n" + (telo ?? "");
            var oznaka = CimProvera.Dosije.Vozovi(naslov, telo).Count > 0 || Regex.IsMatch(t, @"(?i)(?<![a-z])(?:sad\s?-?\s?her|her\s?-?\s?sad|surc?)\s?\d{2,3}(?!\d)|(?<!\d)\d{5}(?:\s\d{3})?\s+(?:empty|loaded)\s+train");
            return oznaka ? (dogadjaji ?? Enumerable.Empty<Radionica.Dogadjaj>()).Where(EtaEtdSaSatom).ToList() : new List<Radionica.Dogadjaj>();
        }

        /// <summary>v3.4.0 (A6): pošiljaoci mailova iz niti (In-Reply-To/References) koji su u bazi (tmpDokument.MessageID) – za proveru „nit prevoznika“.</summary>
        private List<string> PosiljaociNiti(MailZaUpis m)
        {
            var r = new List<string>();
            var prethodni = (m.Prethodni ?? new List<string>()).Select(x => (x ?? "").Trim().Trim('<', '>')).Where(x => x.Length > 3).Distinct().Take(50).ToList();
            if (prethodni.Count == 0) return r;
            var arg = new List<object>(); var imena = new List<string>();
            for (var i = 0; i < prethodni.Count; i++) { imena.Add("@p" + i); arg.Add("@p" + i); arg.Add(N(prethodni[i], 400)); arg.Add("@p" + i + "b"); arg.Add(N("<" + prethodni[i] + ">", 400)); }
            try
            {
                r.AddRange(Kolona("SELECT DISTINCT ISNULL(Posiljalac, '') FROM planiranje.tmpDokument WHERE (MessageID IN (" + string.Join(", ", imena) + ") OR MessageID IN ("
                    + string.Join(", ", imena.Select(x => x + "b")) + "))" + Iz(), arg.ToArray()).Select(x => Convert.ToString(x)).Where(x => x.Length > 0));
            }
            catch (System.Data.SqlClient.SqlException ex) { ZabeleziSqlGresku(ex); }
            return r;
        }

        // ------------------------------------------------------------------------------------------- v3.4.0 (A10, N22)

        /// <summary>v3.4.0 (A10, N22): oznaka povratka istog šatla – „SAD-HER93“ → „HERSAD93“ (tri + tri slova + broj obrta); null za druge oznake. Čista funkcija.</summary>
        internal static string OznakaPovratka(string oznaka)
        {
            var m = Regex.Match(NormOznaka(oznaka), @"^([A-Z]{3})([A-Z]{3})(\d{2,3})$");
            return m.Success && m.Groups[1].Value != m.Groups[2].Value ? m.Groups[2].Value + m.Groups[1].Value + m.Groups[3].Value : null;
        }

        /// <summary>v3.4.0 (A10, N22): opis kandidata povratka za INTERNO – „posao 5105 (HER-SAD93, grupa 2 još ne postoji)“.</summary>
        internal static string OpisKandidataPovratka(int id, string referenca) => "posao " + id + " (" + (referenca ?? "").Trim() + ", grupa 2 još ne postoji)";

        /// <summary>
        /// v3.4.0 (A10, N22 – UID 3855/3856 „CIM za SAD-HER 93“, posao 5105 HER-SAD93): voz šatla bez posla – aktivni poslovi (poslednjih 30 dana) čija je
        /// referenca oznaka povratka istog šatla i kojima grupa 2 još ne postoji (nema aktivne teretnice grupe 2, StanjeGrupe2 nije STIGLA/PRIPOJEN).
        /// Samo predlog za INTERNO – ništa se ne vezuje.
        /// </summary>
        internal List<string> KandidatiPovratkaSatla(MailZaUpis m)
        {
            var r = new List<string>();
            var oznake = new HashSet<string>(m.Dogadjaji.Where(d => d.Tip == "BROJ_VOZA").Select(d => OznakaPovratka(d.Vrednost)).Where(x => x != null), StringComparer.Ordinal);
            if (oznake.Count == 0) return r;
            try
            {
                var nadjeni = new List<(int id, string refT, string stanje2)>();
                var st2 = ImaKolonu("tmpJobs", "StanjeGrupe2") ? "ISNULL(StanjeGrupe2, '')" : "''";
                using (var cmd = Komanda("SELECT ID, ISNULL(Referenca, ''), " + st2 + " FROM planiranje.tmpJobs WHERE Kreirano >= DATEADD(day, -30, @t)" + Iz() + Aktivan() + " ORDER BY ID DESC", "@t", m.Primljeno))
                using (var rd = cmd.ExecuteReader())
                    while (rd.Read()) if (oznake.Contains(NormOznaka(rd.GetString(1)))) nadjeni.Add((rd.GetInt32(0), rd.GetString(1), rd.GetString(2)));
                foreach (var (id, refT, stanje2) in nadjeni)
                {
                    if (stanje2 == "STIGLA" || stanje2 == StanjePripojen) continue;
                    if (Skalar("SELECT TOP 1 1 FROM planiranje.tmpTeretnica WHERE JobID = @j AND Grupa = 2" + (ImaZamenjena() ? " AND ISNULL(Zamenjena, 0) = 0" : ""), "@j", id) != null) continue;
                    r.Add(OpisKandidataPovratka(id, refT));
                    if (r.Count >= 3) break;
                }
            }
            catch (System.Data.SqlClient.SqlException ex) { ZabeleziSqlGresku(ex); }
            return r;
        }
    }
}
