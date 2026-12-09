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
        internal (int? id, string veza, List<string> kandidati) PosaoZaDogadjaje(MailZaUpis m)
        {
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
                var r = Jedan(ids, "broj kola = " + string.Join(", ", kolaDog));
                if (r.id.HasValue) return r;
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
                var r = Jedan(ids, "nit (isti naslov bez RE/FW)");
                // v3.2.6 (B3): nit vodi na posao ispod minimuma (2001), a mail ima referencu / broj voza drugog posla (HER-SAD86 → 1858)
                if (r.id.HasValue && PrednostOznake(m, new[] { r.id.Value }, "posla iz niti") is var bolji && bolji.HasValue) return (bolji.Value.id, bolji.Value.veza, new List<string>());
                if (r.id.HasValue) return r;
            }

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
            return (null, null, kandidati.Distinct().Take(10).ToList());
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
            }
            var ids = poOznaci.Select(x => x.id).Distinct().ToList();
            // v3.3.5 (C10, 2.12.: 24 od 50 događaja nevezano – „voz br. 280“, „278“, „26G742“): šatl vozi isti broj voza svake nedelje – kada isti broj
            // ima više poslova, događaj ide u posao tekućeg obrta (jedini posao menjan/otvoren u poslednja 4 dana pre maila)
            if (ids.Count > 1)
            {
                if (TekuciObrt(ids, datumPosla, m.Primljeno) is int tek) return (tek, poOznaci.First(x => x.id == tek).opis + " (tekući obrt – posao iz poslednja 4 dana)", ids);
            }
            return ids.Count == 1 ? (ids[0], poOznaci.First().opis, ids) : ((int?)null, null, ids);

        }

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
    }
}
