using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Saobracaj.Common.NT;

namespace Saobracaj.Agent.CimProvera.NT
{
    /// <summary>Rezultat upisa jedne pošiljke iz jednog maila.</summary>
    internal sealed class NtUpisPosiljke
    {
        public int PosiljkaID;
        public string Kljuc;
        public bool Nova;
        public int NovihDokumenata;
        public List<NtDokument> NoviNT = new List<NtDokument>();   // NT-ovi (LRN) koji ranije nisu bili u bazi – INTERNO „Unet NT“ (deo 2)
        public bool NoviMrn;                                        // NT je dobio MRN
        public NtRezultat Rezultat;
        public string StaroOtisakCrvenih;
        public string OtisakJavljen;                                // tmpNTPosiljka.OtisakJavljen pre ovog upisa (OP_944; null = nije javljeno ili nema kolone)
        public List<NtDokument> Dokumenti = new List<NtDokument>();
        public string Jedinica;
        public HashSet<string> RanijeRazlikeMase = new HashSet<string>();   // v3.8.4 (K10): razlike mase koje su postojale pre ovog maila – pošiljaocu se ne ponavljaju
    }

    /// <summary>Ponovno poređenje jedne pošiljke (--nt-arhiva --preracunaj).</summary>
    internal sealed class NtPreracun
    {
        public int ID;
        public string Jedinica, StatusPre, StatusPosle;
        public int CrvenihPre, ZutihPre, CrvenihPosle, ZutihPosle;
        public int? JobPre, JobPosle;
        public NtRezultat Rezultat;
    }

    /// <summary>
    /// NT1 (A, F, H): upis pošiljke u planiranje.tmpNT* i šifarnik planiranje.OP_CarinskeIspostave.
    /// Agent piše samo u šemu planiranje. Isti fajl (heš + prva strana) = isti dokument (0 novih redova).
    /// Bazen: Agent i Arhiva su jedna celina (punjenje iz arhive i agent dele pošiljke); Provera je posebna (ključ „PROVERA|…“) i briše se.
    /// </summary>
    internal sealed class NtBaza : IDisposable
    {
        private readonly SqlConnection k;
        private readonly string izvor;
        private readonly Action<string> warn;
        private readonly NtPragovi pragovi;
        private bool Provera => izvor == "Provera";
        /// <summary>v3.8.4 (C6): --nt-arhiva --proba – pravi bazen (Agent + Arhiva), svaka transakcija se poništava.</summary>
        public bool Proba;
        /// <summary>Upis šalje INTERNO (agent; test T13). Kada ne šalje (arhiva, ponovno poređenje), OtisakJavljen prati OtisakCrvenih – stare razlike se ne javljaju.</summary>
        public bool Salje;
        /// <summary>Kolona tmpNTPosiljka.OtisakJavljen postoji (OP_944). Bez nje „Razlika“ radi po starom (novi dokumenti + promenjen otisak).</summary>
        public bool ImaOtisakJavljen { get; private set; }
        private string Bazen => Provera ? "p.Izvor = 'Provera'" : "p.Izvor IN ('Agent','Arhiva')";
        private static readonly JsonSerializerSettings Js = new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore, ObjectCreationHandling = ObjectCreationHandling.Auto };

        public NtBaza(string konekcija, string izvor, NtPragovi pragovi, Action<string> warn)
        {
            this.izvor = izvor; this.warn = warn ?? (s => { }); this.pragovi = pragovi ?? new NtPragovi();
            k = new SqlConnection(konekcija);
            k.Open();
            using (var c = new SqlCommand("SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET ANSI_WARNINGS ON; SET ARITHABORT ON; SET CONCAT_NULL_YIELDS_NULL ON; SET QUOTED_IDENTIFIER ON; SET NUMERIC_ROUNDABORT OFF;", k)) c.ExecuteNonQuery();
        }

        public void Dispose() { try { k.Dispose(); } catch { } }

        /// <summary>Tabele postoje (OP_940 i OP_943)?</summary>
        public bool ImaTabele()
        {
            using (var c = new SqlCommand("SELECT CASE WHEN OBJECT_ID(N'planiranje.tmpNTPosiljka','U') IS NOT NULL AND COL_LENGTH(N'planiranje.tmpNTDokument', N'Podaci') IS NOT NULL THEN 1 ELSE 0 END"
                                          + " + CASE WHEN COL_LENGTH(N'planiranje.tmpNTPosiljka', N'OtisakJavljen') IS NOT NULL THEN 2 ELSE 0 END", k))
            {
                var v = Convert.ToInt32(c.ExecuteScalar());
                ImaOtisakJavljen = (v & 2) == 2;
                return (v & 1) == 1;
            }
        }

        /// <summary>Upis jednog maila: po grupi (pošiljci) jedna transakcija. Šifarnik ispostava posle COMMIT-a, greška = WARN.</summary>
        public List<NtUpisPosiljke> Upisi(NtMailUlaz u)
        {
            var rez = new List<NtUpisPosiljke>();
            // zbirni mail (više jedinica, bez NT-a) i dokumenti mail-a sa više NT-ova bez svog NT-a: samo u postojeće pošiljke po sadržaju
            List<NtDokument> nerazvrstano;
            List<List<NtDokument>> grupe;
            if (NtPosiljke.Zbirni(u)) { grupe = new List<List<NtDokument>>(); nerazvrstano = u.Dokumenti.Where(d => d.Vrsta != NtVrsta.Mail).ToList(); }
            else grupe = NtPosiljke.Grupisi(u, out nerazvrstano, false);
            foreach (var g in grupe)
            {
                // sam mail bez dokumenata (ispravka „HER-SAD 92“, UID 3393) samo dopunjuje postojeću pošiljku – ne otvara novu
                var samoMail = !g.Any(d => d.Vrsta != NtVrsta.Mail);
                var r = UpisiGrupu(g, samoMail);
                if (r != null) rez.Add(r);
                if (r != null && !Provera)
                {
                    try { UpisiIspostave(r); }
                    catch (Exception ex) { warn("NT: šifarnik ispostava nije ažuriran (" + ex.Message + ")"); }
                }
            }
            if (nerazvrstano.Count > 0)
            {
                // posle upisa grupa ovog maila (EX iz grupe već je u bazi), da bi i fakture mogle da nađu svoj EX
                foreach (var r in UpisiPoSadrzaju(nerazvrstano))
                {
                    var isti = rez.FirstOrDefault(x => x.PosiljkaID == r.PosiljkaID);
                    if (isti != null) rez.Remove(isti);
                    rez.Add(r);
                }
            }
            return rez;
        }

        private NtUpisPosiljke UpisiGrupu(List<NtDokument> g, bool samoPostojeca)
        {
            using (var t = k.BeginTransaction(IsolationLevel.ReadCommitted))
            {
                try
                {
                    var odvojene = IzdvojiDruguVoznju(t, g);
                    // Deo fajlova maila je već u jednoj pošiljci, a deo nije (UID 2548 „NT za HER-SAD 87 / HER-SAD 89“ nosi i 2 fajla pošiljke ABEU iz 2374):
                    // poznati fajlovi ostaju gde jesu, ostatak traži pošiljku po svojim ključevima; poznata pošiljka samo kada su poznati fajlovi većina.
                    int vecinska = 0;
                    var poznati = PoznatiHesevi(t, g);
                    var saHesom = g.Where(d => d.Vrsta != NtVrsta.Mail && d.HashFajla != null).ToList();
                    var znanih = saHesom.Count(d => poznati.ContainsKey(d.HashFajla));
                    if (znanih > 0 && znanih < saHesom.Count)
                    {
                        var ids = saHesom.Where(d => poznati.ContainsKey(d.HashFajla)).Select(d => poznati[d.HashFajla]).Distinct().ToList();
                        if (ids.Count == 1 && znanih * 2 >= saHesom.Count) vecinska = ids[0];
                        g = g.Where(d => d.HashFajla == null || !poznati.ContainsKey(d.HashFajla)).ToList();
                    }
                    var kljuc = NtPosiljke.Kljuc(g);
                    if (Provera) kljuc = "PROVERA|" + kljuc;
                    if (kljuc.Length > 200) kljuc = kljuc.Substring(0, 200);
                    var r = new NtUpisPosiljke { Kljuc = kljuc };
                    r.PosiljkaID = NadjiPosiljku(t, g, kljuc);
                    if (r.PosiljkaID == 0 && vecinska > 0) r.PosiljkaID = vecinska;
                    if (r.PosiljkaID == 0 && samoPostojeca) { t.Rollback(); return null; }
                    if (r.PosiljkaID == 0)
                    {
                        r.PosiljkaID = Convert.ToInt32(Skalar(t, "INSERT planiranje.tmpNTPosiljka (Kljuc, Izvor) OUTPUT INSERTED.ID VALUES (@k, @i)", "@k", kljuc, "@i", izvor));
                        r.Nova = true;
                    }
                    var postojeci = Ucitaj(t, r.PosiljkaID);
                    var lrnPre = new HashSet<string>(postojeci.Where(d => d.Vrsta == NtVrsta.NT && d.LRN != null).Select(d => d.LRN));
                    var mrnPre = postojeci.Any(d => d.Vrsta == NtVrsta.NT && !string.IsNullOrEmpty(d.MRN));
                    var drugde = UDrugimPosiljkama(t, g, r.PosiljkaID);
                    if (postojeci.Count > 0)
                        foreach (var x in NtKontrola.RazlikeMase(NtPoredjenje.Uporedi(postojeci.ToList(), pragovi).Redovi)) r.RanijeRazlikeMase.Add(NtKontrola.KljucRazlike(x));
                    foreach (var d in g)
                    {
                        if (Postoji(postojeci, d)) continue;
                        if (d.HashFajla != null && drugde.Contains(d.HashFajla + "#" + d.StranaOd)) continue;   // isti dokument nikad u dve pošiljke
                        d.ID = UpisiDokument(t, r.PosiljkaID, d);
                        postojeci.Add(d); r.NovihDokumenata++;
                        if (Proba) warn("NT proba: nov dokument u pošiljci " + r.PosiljkaID + " – " + d.Vrsta + " " + d.ImeFajla + " " + d.MessageID);
                        if (d.Vrsta == NtVrsta.NT && d.LRN != null && !lrnPre.Contains(d.LRN) && !r.NoviNT.Any(x => x.LRN == d.LRN)) r.NoviNT.Add(d);
                    }
                    r.NoviMrn = !mrnPre && postojeci.Any(d => d.Vrsta == NtVrsta.NT && !string.IsNullOrEmpty(d.MRN));
                    r.Dokumenti = postojeci;
                    r.StaroOtisakCrvenih = Skalar(t, "SELECT OtisakCrvenih FROM planiranje.tmpNTPosiljka WHERE ID = @p", "@p", r.PosiljkaID) as string;
                    r.OtisakJavljen = Javljen(t, r.PosiljkaID);
                    r.Rezultat = Preracunaj(t, r.PosiljkaID, postojeci, r.NovihDokumenata > 0);
                    r.Jedinica = Skalar(t, "SELECT Jedinica FROM planiranje.tmpNTPosiljka WHERE ID = @p", "@p", r.PosiljkaID) as string;
                    foreach (var p in odvojene.Where(x => x != r.PosiljkaID))
                    {
                        Preracunaj(t, p, Ucitaj(t, p), false);
                        if (Proba) warn("NT proba: pošiljka " + p + " posle premeštanja – pozicija " + (Skalar(t, "SELECT Pozicija FROM planiranje.tmpNTPosiljka WHERE ID = @p", "@p", p) as string ?? "-") + ", dokumenata " + Ucitaj(t, p).Count);
                    }
                    if (Proba) { t.Rollback(); return r; }
                    t.Commit();
                    return r;
                }
                catch
                {
                    try { t.Rollback(); } catch { }
                    throw;
                }
            }
        }

        // ---------- pronalaženje postojeće pošiljke ----------

        /// <summary>
        /// v3.8.4 (C6, N112 – UID 5135 / 5222 u pošiljci 429 i 5212 u 537): ponovo obrađen mail nosi poziciju 0246/612/0197/001, a njegovi dokumenti su ranije upisani u
        /// pošiljku otvorenu za drugu poziciju (ključ POZ:0246/611/0240/001). Dokumenti tog maila prelaze u pošiljku svoje pozicije (postojeću ili novu), a stara se
        /// preračunava – pozicija i jedinica su opet iz njenih mailova. Ručno pregledana ili ručno vezana pošiljka se ne dira. Vraća pošiljke iz kojih je premešteno.
        /// </summary>
        private List<int> IzdvojiDruguVoznju(SqlTransaction t, List<NtDokument> g)
        {
            var prazno = new List<int>();
            var mail = g.Where(d => d.Vrsta == NtVrsta.Mail && !string.IsNullOrEmpty(d.Pozicija) && !string.IsNullOrEmpty(d.MessageID)).ToList();
            var pz = PozicijaGrupe(g) as string;
            if (pz == null || mail.Count == 0) return prazno;
            var predznak = Provera ? "PROVERA|POZ:" : "POZ:";
            var nadjeni = new List<(int dok, int pos, bool rucno)>();
            foreach (var m in mail)
                using (var c = Cmd(t, "SELECT d.ID, d.PosiljkaID, CASE WHEN p.Pregledano IS NOT NULL OR p.JobRucno = 1 THEN 1 ELSE 0 END FROM planiranje.tmpNTDokument d JOIN planiranje.tmpNTPosiljka p ON p.ID = d.PosiljkaID"
                    + " WHERE " + Bazen + " AND LEFT(p.Kljuc, LEN(@pre)) = @pre AND p.Kljuc <> @pre + @pz AND d.MessageID = @m", new object[] { "@pre", predznak, "@pz", pz, "@m", m.MessageID }))
                using (var rd = c.ExecuteReader())
                    while (rd.Read()) nadjeni.Add((rd.GetInt32(0), rd.GetInt32(1), rd.GetInt32(2) == 1));
            foreach (var p in nadjeni.Where(x => x.rucno).Select(x => x.pos).Distinct())
                warn("NT: dokumenti maila sa pozicijom " + pz + " su u pošiljci " + p + " druge pozicije, ali je ona ručno pregledana ili vezana – nisu premešteni (N112)");
            nadjeni = nadjeni.Where(x => !x.rucno).ToList();
            if (nadjeni.Count == 0) return prazno;
            var stare = nadjeni.Select(x => x.pos).Distinct().ToList();
            var cilj = Lista(t, "SELECT ID FROM planiranje.tmpNTPosiljka p WHERE " + Bazen + " AND (p.Kljuc = @k OR p.Pozicija = @pz) AND p.ID NOT IN (" + string.Join(",", stare) + ") ORDER BY CASE WHEN p.Kljuc = @k THEN 0 ELSE 1 END, p.ID",
                "@k", predznak + pz, "@pz", pz).FirstOrDefault();
            if (cilj == 0) cilj = Convert.ToInt32(Skalar(t, "INSERT planiranje.tmpNTPosiljka (Kljuc, Izvor) OUTPUT INSERTED.ID VALUES (@k, @i)", "@k", predznak + pz, "@i", izvor));
            foreach (var p in stare) Izvrsi(t, "DELETE FROM planiranje.tmpNTPoredjenje WHERE PosiljkaID = @p", "@p", p);   // redovi pokazuju na dokumente; pravi ih Preracunaj
            Izvrsi(t, "UPDATE planiranje.tmpNTDokument SET PosiljkaID = @c, Izmenjeno = SYSDATETIME() WHERE ID IN (" + string.Join(",", nadjeni.Select(x => x.dok).Distinct()) + ")", "@c", cilj);
            // stara pošiljka nosi poziciju pogrešno vezanog maila – vraća se pozicija iz njenog ključa, inače je NadjiPosiljku opet nađe po toj poziciji (UID 5212 → 537)
            Izvrsi(t, "UPDATE planiranje.tmpNTPosiljka SET Pozicija = SUBSTRING(Kljuc, LEN(@pre) + 1, 100) WHERE ID IN (" + string.Join(",", stare) + ")", "@pre", predznak);
            Premestene.Add(nadjeni.Select(x => x.dok).Distinct().Count() + " dok. iz " + string.Join(", ", stare) + " → " + cilj + " (" + pz + ")");
            warn("NT: " + nadjeni.Select(x => x.dok).Distinct().Count() + " dokumenata pozicije " + pz + " premešteno iz pošiljke " + string.Join(", ", stare) + " u " + cilj + " (druga vožnja, N112)");
            return stare;
        }

        /// <summary>v3.8.4 (C6): premeštanja ovog upisa (za izveštaj).</summary>
        public readonly List<string> Premestene = new List<string>();

        /// <summary>Heš fajla → pošiljka (u bazenu) za fajlove grupe koji su već upisani; heš u više pošiljki – poslednja.</summary>
        private Dictionary<string, int> PoznatiHesevi(SqlTransaction t, List<NtDokument> g)
        {
            var rez = new Dictionary<string, int>();
            var hesevi = g.Where(d => d.Vrsta != NtVrsta.Mail && d.HashFajla != null).Select(d => d.HashFajla).Distinct().ToList();
            if (hesevi.Count == 0) return rez;
            using (var c = Cmd(t, "SELECT d.HashFajla, MAX(d.PosiljkaID) FROM planiranje.tmpNTDokument d JOIN planiranje.tmpNTPosiljka p ON p.ID = d.PosiljkaID WHERE " + Bazen + IstaPozicija
                                  + " AND d.HashFajla IN (" + string.Join(",", hesevi.Select((h, i) => "@h" + i)) + ") GROUP BY d.HashFajla",
                                  new object[] { "@pz", PozicijaGrupe(g) }.Concat(hesevi.SelectMany((h, i) => new object[] { "@h" + i, h })).ToArray()))
            using (var rd = c.ExecuteReader())
                while (rd.Read()) rez[rd.GetString(0)] = rd.GetInt32(1);
            return rez;
        }

        /// <summary>
        /// v3.8.3 (B15, N104 – UID 5135 / 5212 / 5222: prikolica HROM7656 / LKWA9076562 sa pozicijom 0246/612/0197/001 vezana za pošiljku iste prikolice iz novembra,
        /// 0246/611/0240/001): broj pozicije je jedna vožnja – pošiljka sa drugom pozicijom nije kandidat ni po jedinici, ni po tablici, ni po istom fajlu.
        /// </summary>
        private const string IstaPozicija = " AND (@pz IS NULL OR p.Pozicija IS NULL OR p.Pozicija = @pz)";
        internal static object PozicijaGrupe(List<NtDokument> g) =>
            (object)g.Where(d => d.Vrsta == NtVrsta.Mail).OrderByDescending(d => d.Primljeno ?? DateTime.MinValue).Select(m => m.Pozicija).FirstOrDefault(x => !string.IsNullOrEmpty(x)) ?? DBNull.Value;

        private int NadjiPosiljku(SqlTransaction t, List<NtDokument> g, string kljuc)
        {
            // 1. isti fajl (heš) – najjači znak
            var hesevi = g.Where(d => d.HashFajla != null).Select(d => d.HashFajla).Distinct().ToList();
            if (hesevi.Count > 0)
            {
                var ids = Lista(t, "SELECT DISTINCT d.PosiljkaID FROM planiranje.tmpNTDokument d JOIN planiranje.tmpNTPosiljka p ON p.ID = d.PosiljkaID WHERE " + Bazen + IstaPozicija + " AND d.HashFajla IN (" + string.Join(",", hesevi.Select((h, i) => "@h" + i)) + ")",
                    new object[] { "@pz", PozicijaGrupe(g) }.Concat(hesevi.SelectMany((h, i) => new object[] { "@h" + i, h })).ToArray());
                if (ids.Count == 1) return ids[0];
                if (ids.Count > 1)
                {
                    // tačka 7 (3078: pošiljke 473 i 474): mail povezuje pošiljke – spajanje bez sukoba; inače poslednja, a poznati dokumenti ostaju gde jesu
                    var cilj = Spoji(t, ids, out var razlog);
                    if (cilj > 0) return cilj;
                    warn("NT: isti fajlovi u " + ids.Count + " pošiljke (" + string.Join(", ", ids) + ") – nisu spojene (" + razlog + "), uzeta poslednja");
                    return ids.Max();
                }
            }
            // 2. ključ
            var id = Skalar(t, "SELECT ID FROM planiranje.tmpNTPosiljka p WHERE Kljuc = @k AND " + Bazen, "@k", kljuc);
            if (id != null) return Convert.ToInt32(id);
            var mail = g.Where(d => d.Vrsta == NtVrsta.Mail).ToList();
            // 3. pozicija LKW Walter-a
            var poz = mail.Select(m => m.Pozicija).FirstOrDefault(x => !string.IsNullOrEmpty(x));
            if (poz != null)
            {
                var ids = Lista(t, "SELECT ID FROM planiranje.tmpNTPosiljka p WHERE Pozicija = @z AND " + Bazen, "@z", poz);
                if (ids.Count == 1) return ids[0];
            }
            // 4. LRN NT-a
            foreach (var lrn in g.Where(d => d.Vrsta == NtVrsta.NT && d.LRN != null).Select(d => d.LRN).Distinct())
            {
                var ids = Lista(t, "SELECT DISTINCT d.PosiljkaID FROM planiranje.tmpNTDokument d JOIN planiranje.tmpNTPosiljka p ON p.ID = d.PosiljkaID WHERE " + Bazen + " AND d.LRN = @l", "@l", lrn);
                if (ids.Count == 1) return ids[0];
            }
            // 5. MRN EX-a
            var mrn = g.Where(d => d.Vrsta == NtVrsta.EX && d.MRN != null).Select(d => d.MRN).Distinct().ToList();
            if (mrn.Count > 0)
            {
                var ids = Lista(t, "SELECT DISTINCT d.PosiljkaID FROM planiranje.tmpNTDokument d JOIN planiranje.tmpNTPosiljka p ON p.ID = d.PosiljkaID WHERE " + Bazen + IstaPozicija + " AND d.Vrsta = 'EX' AND d.MRN IN (" + string.Join(",", mrn.Select((h, i) => "@m" + i)) + ")",
                    new object[] { "@pz", PozicijaGrupe(g) }.Concat(mrn.SelectMany((h, i) => new object[] { "@m" + i, h })).ToArray());
                if (ids.Count == 1) return ids[0];
            }
            // 6. jedinica + (ID najave | oznaka voza | tablica u ±14 dana), bez sukoba ID-a i LRN-a
            var jed = mail.Select(m => m.Jedinica).FirstOrDefault(x => !string.IsNullOrEmpty(x)) ?? g.Where(d => d.Vrsta == NtVrsta.NT).Select(d => d.Jedinica).FirstOrDefault(x => !string.IsNullOrEmpty(x));
            if (!string.IsNullOrEmpty(jed))
            {
                var idn = g.Select(d => d.IDNajave).FirstOrDefault(x => x.HasValue);
                var voz = mail.Select(m => m.OznakaVoza).FirstOrDefault(x => !string.IsNullOrEmpty(x));
                var tab = mail.Select(m => m.Tablica).FirstOrDefault(x => !string.IsNullOrEmpty(x)) ?? g.Select(d => d.Tablica).FirstOrDefault(x => !string.IsNullOrEmpty(x));
                var kada = mail.Select(m => m.Primljeno).FirstOrDefault(x => x.HasValue) ?? DateTime.Now;
                var lrn = g.Where(d => d.Vrsta == NtVrsta.NT && d.LRN != null).Select(d => d.LRN).FirstOrDefault();
                var ids = Lista(t, @"SELECT p.ID FROM planiranje.tmpNTPosiljka p WHERE " + Bazen + IstaPozicija + @" AND p.Jedinica = @j
                    AND (p.IDNajave = @id OR p.OznakaVoza = @v OR (p.Tablica = @tb AND p.Izmenjeno BETWEEN DATEADD(day, -14, @kada) AND DATEADD(day, 14, @kada)))
                    AND NOT (p.IDNajave IS NOT NULL AND @id IS NOT NULL AND p.IDNajave <> @id)
                    AND NOT (@l IS NOT NULL AND p.LRN IS NOT NULL AND p.LRN <> @l)",
                    "@j", jed, "@id", (object)idn ?? DBNull.Value, "@v", (object)voz ?? DBNull.Value, "@tb", (object)tab ?? DBNull.Value, "@kada", kada, "@l", (object)lrn ?? DBNull.Value, "@pz", PozicijaGrupe(g));
                if (ids.Count == 1) return ids[0];
                if (ids.Count > 1) warn("NT: jedinica " + jed + " – više pošiljki (" + string.Join(", ", ids) + "), otvorena nova");
            }
            return 0;
        }

        private static bool Postoji(List<NtDokument> postojeci, NtDokument d)
        {
            if (d.Vrsta == NtVrsta.Mail)
                return postojeci.Any(x => x.Vrsta == NtVrsta.Mail && ((x.MessageID != null && x.MessageID == d.MessageID) || (x.UID == d.UID && x.NaslovMaila == d.NaslovMaila)));
            if (postojeci.Any(x => x.HashFajla != null && x.HashFajla == d.HashFajla && x.StranaOd == d.StranaOd)) return true;
            return IstiSadrzaj(postojeci, d);
        }

        /// <summary>Ista isprava u drugom fajlu (kopija, ponovo sačuvan PDF): EX iste MRN, faktura istog broja (ista strana), TCD / Ladeliste istog broja,
        /// NT istog LRN-a i iste MRN. Bez ovoga kopija EX-a se sabira dvaput (koleta 2 × 1583, UID 3076 / 3313).</summary>
        internal static bool IstiSadrzaj(IEnumerable<NtDokument> postojeci, NtDokument d)
        {
            Func<string, string> n = NtPosiljke.Norm;
            switch (d.Vrsta)
            {
                case NtVrsta.EX:
                    return !string.IsNullOrEmpty(d.MRN) && postojeci.Any(x => x.Vrsta == NtVrsta.EX && x.MRN == d.MRN);
                case NtVrsta.Faktura:
                    return n(d.Broj).Length >= 5 && postojeci.Any(x => x.Vrsta == NtVrsta.Faktura && n(x.Broj) == n(d.Broj) && x.StranaOd == d.StranaOd && x.Izgled == d.Izgled);
                case NtVrsta.TCD:
                case NtVrsta.Ladeliste:
                    return n(d.Broj).Length >= 5 && postojeci.Any(x => x.Vrsta == d.Vrsta && n(x.Broj) == n(d.Broj));
                case NtVrsta.NT:
                    return !string.IsNullOrEmpty(d.LRN) && postojeci.Any(x => x.Vrsta == NtVrsta.NT && x.LRN == d.LRN && (x.MRN ?? "") == (d.MRN ?? "") && !NtPoredjenje.DrugaVerzijaNT(x, d));
                default:
                    return false;
            }
        }

        /// <summary>Dokumenti grupe (heš + prva strana) koji su već upisani u neku drugu pošiljku bazena.</summary>
        private HashSet<string> UDrugimPosiljkama(SqlTransaction t, List<NtDokument> g, int posiljka)
        {
            var rez = new HashSet<string>();
            var hesevi = g.Where(d => d.Vrsta != NtVrsta.Mail && d.HashFajla != null).Select(d => d.HashFajla).Distinct().ToList();
            if (hesevi.Count == 0) return rez;
            using (var c = Cmd(t, "SELECT DISTINCT d.HashFajla, d.StranaOd FROM planiranje.tmpNTDokument d JOIN planiranje.tmpNTPosiljka p ON p.ID = d.PosiljkaID WHERE " + Bazen
                                  + " AND d.PosiljkaID <> @p" + IstaPozicija + " AND d.HashFajla IN (" + string.Join(",", hesevi.Select((h, i) => "@h" + i)) + ")",
                                  new object[] { "@p", posiljka, "@pz", PozicijaGrupe(g) }.Concat(hesevi.SelectMany((h, i) => new object[] { "@h" + i, h })).ToArray()))
            using (var rd = c.ExecuteReader())
                while (rd.Read()) rez.Add(rd.GetString(0) + "#" + rd.GetInt32(1));
            return rez;
        }

        /// <summary>
        /// Spajanje pošiljki (tačka 7): odluka u NtSpajanje (bez sukoba jedinice / pozicije / ID-a najave / LRN-a, bez ručnog pregleda i ručne veze).
        /// Dokumenti ostalih prelaze u ciljnu; isti dokument (Postoji) se briše kao duplikat; poređenje ostalih i prazne pošiljke se brišu (DELETE, šema planiranje).
        /// Vraća ciljnu pošiljku ili 0 (razlog).
        /// </summary>
        internal int Spoji(SqlTransaction t, List<int> ids, out string razlog)
        {
            var lista = string.Join(",", ids.Distinct().Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            var p = new Dictionary<int, NtPosiljkaZaSpajanje>();
            using (var c = Cmd(t, "SELECT ID, Jedinica, Pozicija, IDNajave, LRN, CASE WHEN Pregledano IS NOT NULL OR JobRucno = 1 THEN 1 ELSE 0 END FROM planiranje.tmpNTPosiljka WHERE ID IN (" + lista + ")", new object[0]))
            using (var rd = c.ExecuteReader())
                while (rd.Read())
                {
                    var x = new NtPosiljkaZaSpajanje { ID = rd.GetInt32(0), Jedinica = rd.IsDBNull(1) ? null : rd.GetString(1), Pozicija = rd.IsDBNull(2) ? null : rd.GetString(2),
                                                       IDNajave = rd.IsDBNull(3) ? (int?)null : Convert.ToInt32(rd.GetValue(3)), Rucno = Convert.ToInt32(rd.GetValue(5)) == 1 };
                    if (!rd.IsDBNull(4)) x.LRN.Add(rd.GetString(4));
                    p[x.ID] = x;
                }
            using (var c = Cmd(t, "SELECT DISTINCT PosiljkaID, LRN FROM planiranje.tmpNTDokument WHERE Vrsta = 'NT' AND LRN IS NOT NULL AND PosiljkaID IN (" + lista + ")", new object[0]))
            using (var rd = c.ExecuteReader())
                while (rd.Read()) if (p.TryGetValue(rd.GetInt32(0), out var x)) x.LRN.Add(rd.GetString(1));
            var cilj = NtSpajanje.Odluci(p.Values.OrderBy(x => x.ID).ToList(), out razlog);
            if (cilj == 0) return 0;
            var docsCilj = Ucitaj(t, cilj);
            foreach (var ostala in p.Keys.Where(x => x != cilj).OrderBy(x => x))
            {
                Izvrsi(t, "DELETE FROM planiranje.tmpNTPoredjenje WHERE PosiljkaID = @p", "@p", ostala);
                foreach (var d in Ucitaj(t, ostala))
                {
                    if (Postoji(docsCilj, d))
                    {
                        Izvrsi(t, "DELETE FROM planiranje.tmpNTStavka WHERE NTDokumentID = @d", "@d", d.ID);
                        Izvrsi(t, "DELETE FROM planiranje.tmpNTDokument WHERE ID = @d", "@d", d.ID);
                    }
                    else docsCilj.Add(d);
                }
                Izvrsi(t, "UPDATE planiranje.tmpNTDokument SET PosiljkaID = @c, Izmenjeno = SYSDATETIME() WHERE PosiljkaID = @p", "@c", cilj, "@p", ostala);
                Izvrsi(t, "DELETE FROM planiranje.tmpNTPosiljka WHERE ID = @p", "@p", ostala);
            }
            Spojene.Add(string.Join(", ", p.Keys.Where(x => x != cilj).OrderBy(x => x)) + " → " + cilj);
            warn("NT: pošiljke " + string.Join(", ", p.Keys.Where(x => x != cilj).OrderBy(x => x)) + " spojene u " + cilj + " (isti fajlovi u jednom mailu, bez sukoba)");
            return cilj;
        }

        /// <summary>Spajanja ovog upisa (za izveštaj).</summary>
        public readonly List<string> Spojene = new List<string>();

        // ---------- ponovno poređenje postojećih pošiljki (deo 2, korak 3) ----------

        /// <summary>
        /// --nt-arhiva --preracunaj: u JEDNOJ transakciji (potvrdi = false → ROLLBACK, proba):
        /// 1. koleta naimenovanja EX-a iz ponovo pročitanih fajlova (heš + strana, ista MRN, isti broj naimenovanja) – menja se samo NtStavka.Koleta u Podaci;
        /// 2. spajanje pošiljki bazena koje dele isti dokument (heš + strana);
        /// 3. poređenje svih pošiljki bazena po važećim pravilima. Bez poruka; ručna veza i ručno potvrđen pregled se ne menjaju; OtisakJavljen = OtisakCrvenih.
        /// </summary>
        public List<NtPreracun> PreracunajPostojece(IList<NtDokument> osvezeni, bool potvrdi, Action<string> info)
        {
            var rez = new List<NtPreracun>();
            using (var t = k.BeginTransaction(IsolationLevel.ReadCommitted))
            {
                try
                {
                    // 1. koleta naimenovanja EX-a
                    int osvezeno = 0;
                    foreach (var n in (osvezeni ?? new List<NtDokument>()).Where(d => d.Vrsta == NtVrsta.EX && d.HashFajla != null && d.Stavke.Any(s => s.Koleta.HasValue)))
                    {
                        var stari = new List<Tuple<int, string>>();
                        using (var c = Cmd(t, "SELECT d.ID, d.Podaci FROM planiranje.tmpNTDokument d JOIN planiranje.tmpNTPosiljka p ON p.ID = d.PosiljkaID WHERE " + Bazen
                                              + " AND d.Vrsta = 'EX' AND d.HashFajla = @h AND d.StranaOd = @s AND d.Podaci IS NOT NULL", new object[] { "@h", n.HashFajla, "@s", n.StranaOd }))
                        using (var rd = c.ExecuteReader())
                            while (rd.Read()) stari.Add(Tuple.Create(rd.GetInt32(0), rd.GetString(1)));
                        foreach (var s in stari)
                        {
                            var d = JsonConvert.DeserializeObject<NtDokument>(s.Item2, Js);
                            if ((d.MRN ?? "") != (n.MRN ?? "") || d.Stavke.Count != n.Stavke.Count) { info?.Invoke("EX " + s.Item1 + ": ponovo pročitan drugačije (MRN / broj naimenovanja) – nije menjan"); continue; }
                            bool promena = false;
                            for (int i = 0; i < d.Stavke.Count; i++)
                                if (d.Stavke[i].Koleta != n.Stavke[i].Koleta && (d.Stavke[i].Tarifa ?? "") == (n.Stavke[i].Tarifa ?? "")) { d.Stavke[i].Koleta = n.Stavke[i].Koleta; promena = true; }
                            if (!promena) continue;
                            Izvrsi(t, "UPDATE planiranje.tmpNTDokument SET Podaci = @d, Izmenjeno = SYSDATETIME() WHERE ID = @id", "@d", JsonConvert.SerializeObject(d, Js), "@id", s.Item1);
                            osvezeno++;
                        }
                    }
                    info?.Invoke("Koleta naimenovanja EX-a osvežena u " + osvezeno + " dokumenata");

                    // 2. spajanje pošiljki koje dele isti dokument
                    var parovi = new List<Tuple<int, int>>();
                    using (var c = Cmd(t, @"SELECT DISTINCT a.PosiljkaID, b.PosiljkaID FROM planiranje.tmpNTDokument a
                            JOIN planiranje.tmpNTDokument b ON b.HashFajla = a.HashFajla AND b.StranaOd = a.StranaOd AND b.PosiljkaID > a.PosiljkaID
                            JOIN planiranje.tmpNTPosiljka p ON p.ID = a.PosiljkaID JOIN planiranje.tmpNTPosiljka p2 ON p2.ID = b.PosiljkaID
                            WHERE a.Vrsta <> 'MAIL' AND a.HashFajla IS NOT NULL AND " + Bazen + " AND " + Bazen.Replace("p.", "p2."), new object[0]))
                    using (var rd = c.ExecuteReader())
                        while (rd.Read()) parovi.Add(Tuple.Create(rd.GetInt32(0), rd.GetInt32(1)));
                    foreach (var komp in Komponente(parovi))
                    {
                        var cilj = Spoji(t, komp, out var razlog);
                        info?.Invoke("Isti dokumenti u pošiljkama " + string.Join(", ", komp) + ": " + (cilj > 0 ? "spojene u " + cilj : "NISU spojene (" + razlog + ")"));
                    }

                    // 3. poređenje svih pošiljki bazena
                    var sve = new List<NtPreracun>();
                    using (var c = Cmd(t, "SELECT p.ID, p.Status, p.BrojCrvenih, p.BrojZutih, p.JobID, p.OtisakCrvenih FROM planiranje.tmpNTPosiljka p WHERE " + Bazen + " ORDER BY p.ID", new object[0]))
                    using (var rd = c.ExecuteReader())
                        while (rd.Read())
                            sve.Add(new NtPreracun { ID = rd.GetInt32(0), StatusPre = rd.IsDBNull(1) ? null : rd.GetString(1), CrvenihPre = rd.IsDBNull(2) ? 0 : rd.GetInt32(2),
                                                     ZutihPre = rd.IsDBNull(3) ? 0 : rd.GetInt32(3), JobPre = rd.IsDBNull(4) ? (int?)null : rd.GetInt32(4) });
                    foreach (var x in sve)
                    {
                        var docs = Ucitaj(t, x.ID);
                        var r = Preracunaj(t, x.ID, docs, false);
                        x.StatusPosle = r.Status; x.CrvenihPosle = r.Crvenih; x.ZutihPosle = r.Zutih; x.Rezultat = r;
                        x.JobPosle = Skalar(t, "SELECT JobID FROM planiranje.tmpNTPosiljka WHERE ID = @p", "@p", x.ID) is int j ? j : (int?)null;
                        x.Jedinica = Skalar(t, "SELECT Jedinica FROM planiranje.tmpNTPosiljka WHERE ID = @p", "@p", x.ID) as string;
                        rez.Add(x);
                    }
                    if (potvrdi) t.Commit(); else t.Rollback();
                }
                catch { try { t.Rollback(); } catch { } throw; }
            }
            return rez;
        }

        internal static List<List<int>> Komponente(List<Tuple<int, int>> parovi)
        {
            var roditelj = new Dictionary<int, int>();
            int Koren(int x) { while (roditelj[x] != x) x = roditelj[x] = roditelj[roditelj[x]]; return x; }
            foreach (var pr in parovi)
            {
                if (!roditelj.ContainsKey(pr.Item1)) roditelj[pr.Item1] = pr.Item1;
                if (!roditelj.ContainsKey(pr.Item2)) roditelj[pr.Item2] = pr.Item2;
                var a = Koren(pr.Item1); var b = Koren(pr.Item2);
                if (a != b) roditelj[Math.Max(a, b)] = Math.Min(a, b);
            }
            return roditelj.Keys.ToList().GroupBy(Koren).Select(g => g.OrderBy(x => x).ToList()).ToList();
        }

        // ---------- dokumenti bez svoje pošiljke (zbirni mail) ----------

        /// <summary>
        /// Svaki dokument ide u postojeću pošiljku po sadržaju (isti fajl, EX po MRN-u ili Ladeliste, faktura po broju / UCR-u / [N380] EX-a, Ladeliste po MRN-ovima,
        /// NT po LRN-u); tačno jedna pošiljka, inače se ne upisuje (WARN). Nova pošiljka se ne otvara.
        /// </summary>
        private List<NtUpisPosiljke> UpisiPoSadrzaju(List<NtDokument> docs)
        {
            var cilj = new Dictionary<NtDokument, int>();
            int bez = 0;
            using (var t = k.BeginTransaction(IsolationLevel.ReadCommitted))
            {
                try
                {
                    foreach (var d in docs.Where(x => x.Vrsta != NtVrsta.Faktura).Concat(docs.Where(x => x.Vrsta == NtVrsta.Faktura)))
                    {
                        var ids = Kandidati(t, d);
                        if (ids.Count == 0 && d.Vrsta == NtVrsta.Faktura)
                        {
                            // faktura uz EX istog maila (UCR ili [N380])
                            var nb = NtPosiljke.Norm(d.Broj);
                            ids = cilj.Where(c => c.Key.Vrsta == NtVrsta.EX && ((!string.IsNullOrEmpty(d.UCR) && c.Key.UCR == d.UCR) || (nb.Length >= 5 && c.Key.Fakture.Select(NtPosiljke.Norm).Contains(nb))))
                                      .Select(c => c.Value).Distinct().ToList();
                        }
                        if (ids.Count == 1) cilj[d] = ids[0];
                        else if (ids.Count == 0 && PoHesu(t, d)) { }   // isti fajl je već upisan – ništa
                        else bez++;
                    }
                    t.Commit();
                }
                catch { try { t.Rollback(); } catch { } throw; }
            }
            if (bez > 0) warn("NT: " + bez + " dokumenata bez jednoznačne pošiljke (zbirni mail / više NT-ova) – nije upisano");
            var rez = new List<NtUpisPosiljke>();
            foreach (var grupa in cilj.GroupBy(c => c.Value))
            {
                using (var t = k.BeginTransaction(IsolationLevel.ReadCommitted))
                {
                    try
                    {
                        var r = new NtUpisPosiljke { PosiljkaID = grupa.Key };
                        r.Kljuc = Skalar(t, "SELECT Kljuc FROM planiranje.tmpNTPosiljka WHERE ID = @p", "@p", grupa.Key) as string;
                        var postojeci = Ucitaj(t, grupa.Key);
                        foreach (var d in grupa.Select(x => x.Key))
                        {
                            if (Postoji(postojeci, d)) continue;
                            d.ID = UpisiDokument(t, grupa.Key, d);
                            postojeci.Add(d); r.NovihDokumenata++;
                        }
                        r.Dokumenti = postojeci;
                        r.StaroOtisakCrvenih = Skalar(t, "SELECT OtisakCrvenih FROM planiranje.tmpNTPosiljka WHERE ID = @p", "@p", grupa.Key) as string;
                        r.OtisakJavljen = Javljen(t, grupa.Key);
                        if (r.NovihDokumenata > 0) r.Rezultat = Preracunaj(t, grupa.Key, postojeci, true);
                        r.Jedinica = Skalar(t, "SELECT Jedinica FROM planiranje.tmpNTPosiljka WHERE ID = @p", "@p", grupa.Key) as string;
                        t.Commit();
                        if (r.NovihDokumenata > 0) rez.Add(r);
                    }
                    catch { try { t.Rollback(); } catch { } throw; }
                }
            }
            return rez;
        }

        private bool PoHesu(SqlTransaction t, NtDokument d) =>
            d.HashFajla != null && Skalar(t, "SELECT TOP 1 1 FROM planiranje.tmpNTDokument d JOIN planiranje.tmpNTPosiljka p ON p.ID = d.PosiljkaID WHERE " + Bazen + " AND d.HashFajla = @h", "@h", d.HashFajla) != null;

        private List<int> Kandidati(SqlTransaction t, NtDokument d)
        {
            var sel = "SELECT DISTINCT d.PosiljkaID FROM planiranje.tmpNTDokument d JOIN planiranje.tmpNTPosiljka p ON p.ID = d.PosiljkaID WHERE " + Bazen + " AND ";
            var ids = new List<int>();
            if (d.HashFajla != null) ids = Lista(t, sel + "d.HashFajla = @h", "@h", d.HashFajla);
            if (ids.Count > 0) return ids.Count == 1 ? new List<int>() : ids;   // isti fajl je već upisan – ne dupliramo
            switch (d.Vrsta)
            {
                case NtVrsta.EX:
                    if (string.IsNullOrEmpty(d.MRN)) return ids;
                    return Lista(t, sel + "((d.Vrsta = 'EX' AND d.MRN = @m) OR (d.Vrsta = 'LADELISTE' AND d.MrnSpisak LIKE '%' + @m + '%'))", "@m", d.MRN);
                case NtVrsta.NT:
                    if (string.IsNullOrEmpty(d.LRN)) return ids;
                    return Lista(t, sel + "d.Vrsta = 'NT' AND d.LRN = @l", "@l", d.LRN);
                case NtVrsta.Ladeliste:
                    var mrn = d.MrnSpisak.Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
                    if (mrn.Count == 0) return ids;
                    return Lista(t, sel + "d.Vrsta = 'EX' AND d.MRN IN (" + string.Join(",", mrn.Select((x, i) => "@m" + i)) + ")", mrn.SelectMany((x, i) => new object[] { "@m" + i, x }).ToArray());
                case NtVrsta.Faktura:
                    var b = (d.Broj ?? "").Trim();
                    var uslovi = new List<string>(); var par = new List<object>();
                    if (NtPosiljke.Norm(b).Length >= 5) { uslovi.Add("(d.Vrsta = 'FAKTURA' AND d.Broj = @b) OR (d.Vrsta IN ('EX','NT') AND d.Fakture LIKE '%' + @b + '%')"); par.Add("@b"); par.Add(b); }
                    if (!string.IsNullOrEmpty(d.UCR)) { uslovi.Add("(d.Vrsta = 'EX' AND d.UCR = @u)"); par.Add("@u"); par.Add(d.UCR); }
                    if (uslovi.Count == 0) return ids;
                    return Lista(t, sel + "(" + string.Join(" OR ", uslovi) + ")", par.ToArray());
                default:
                    return ids;
            }
        }

        // ---------- dokumenti ----------

        private int UpisiDokument(SqlTransaction t, int posiljka, NtDokument d)
        {
            object dokId = DBNull.Value;
            if (d.HashFajla != null) dokId = Skalar(t, "SELECT TOP 1 ID FROM planiranje.tmpDokument WHERE HashFajla = @h ORDER BY CASE WHEN Izvor = 'Agent' THEN 0 ELSE 1 END, ID", "@h", d.HashFajla) ?? DBNull.Value;
            var sql = @"INSERT planiranje.tmpNTDokument (PosiljkaID, DokumentID, Vrsta, Izgled, UID, MessageID, NaslovMaila, Primljeno, ImeFajla, HashFajla, StranaOd, StranaDo,
                Broj, MRN, MRNIspravljenOcr, LRN, UCR, Otpremnica, Datum, Bruto, Neto, Koleta, Iznos, Valuta, BrojNaimenovanja, Posiljalac, Primalac, Jedinica, Tablica, Pozicija,
                OznakaVoza, IDNajave, PolaznaIspostava, OdredisnaIspostava, IzlaznaIspostava, Fakture, MrnSpisak, Tarifa, StavkePotpune, NacinCitanja, Pouzdanost, Napomena, Izvor, Podaci)
                OUTPUT INSERTED.ID VALUES (@PosiljkaID, @DokumentID, @Vrsta, @Izgled, @UID, @MessageID, @NaslovMaila, @Primljeno, @ImeFajla, @HashFajla, @StranaOd, @StranaDo,
                @Broj, @MRN, @MRNIspravljenOcr, @LRN, @UCR, @Otpremnica, @Datum, @Bruto, @Neto, @Koleta, @Iznos, @Valuta, @BrojNaimenovanja, @Posiljalac, @Primalac, @Jedinica, @Tablica, @Pozicija,
                @OznakaVoza, @IDNajave, @PolaznaIspostava, @OdredisnaIspostava, @IzlaznaIspostava, @Fakture, @MrnSpisak, @Tarifa, @StavkePotpune, @NacinCitanja, @Pouzdanost, @Napomena, @Izvor, @Podaci)";
            var id = Convert.ToInt32(Skalar(t, sql,
                "@PosiljkaID", posiljka, "@DokumentID", dokId, "@Vrsta", d.Vrsta, "@Izgled", S(d.Izgled, 20), "@UID", (object)d.UID ?? DBNull.Value,
                "@MessageID", S(d.MessageID, 400), "@NaslovMaila", S(d.NaslovMaila, 500), "@Primljeno", (object)d.Primljeno ?? DBNull.Value, "@ImeFajla", S(d.ImeFajla, 400), "@HashFajla", (object)d.HashFajla ?? DBNull.Value,
                "@StranaOd", d.StranaOd, "@StranaDo", d.StranaDo, "@Broj", S(d.Broj, 60), "@MRN", S(d.MRN, 30), "@MRNIspravljenOcr", d.MrnIspravljenOcr, "@LRN", S(d.LRN, 30), "@UCR", S(d.UCR, 60),
                "@Otpremnica", S(d.Otpremnica, 60), "@Datum", (object)d.Datum?.Date ?? DBNull.Value, "@Bruto", Dec(d.Bruto, 3), "@Neto", Dec(d.Neto, 3), "@Koleta", (object)d.Koleta ?? DBNull.Value,
                "@Iznos", Dec(d.Iznos, 2), "@Valuta", S(d.Valuta, 3), "@BrojNaimenovanja", (object)d.BrojNaimenovanja ?? DBNull.Value, "@Posiljalac", S(d.Posiljalac, 200), "@Primalac", S(d.Primalac, 200),
                "@Jedinica", S(d.Jedinica ?? d.JedinicaNeispravna, 50), "@Tablica", S(d.Tablica, 50), "@Pozicija", S(d.Pozicija, 30), "@OznakaVoza", S(d.OznakaVoza, 30), "@IDNajave", (object)d.IDNajave ?? DBNull.Value,
                "@PolaznaIspostava", S(Isp(d.PolaznaIspostava), 8), "@OdredisnaIspostava", S(Isp(d.OdredisnaIspostava), 8), "@IzlaznaIspostava", S(Isp(d.IzlaznaIspostava), 8),
                "@Fakture", S(string.Join(";", d.Fakture), 1000), "@MrnSpisak", S(string.Join(";", d.MrnSpisak), 1000), "@Tarifa", S(d.Tarifa, 10), "@StavkePotpune", (object)d.StavkePotpune ?? DBNull.Value,
                "@NacinCitanja", d.Nacin ?? "TEKST", "@Pouzdanost", Math.Round((decimal)Math.Max(0, Math.Min(1, d.Pouzdanost)), 3), "@Napomena", S(d.Napomena, 1000), "@Izvor", izvor,
                "@Podaci", JsonConvert.SerializeObject(d, Js)));
            if (d.Stavke.Count > 0)
            {
                var tab = new DataTable();
                tab.Columns.Add("NTDokumentID", typeof(int)); tab.Columns.Add("RB", typeof(int)); tab.Columns.Add("Tarifa", typeof(string)); tab.Columns.Add("Poreklo", typeof(string));
                tab.Columns.Add("Neto", typeof(decimal)); tab.Columns.Add("Bruto", typeof(decimal)); tab.Columns.Add("Iznos", typeof(decimal)); tab.Columns.Add("Opis", typeof(string));
                tab.Columns.Add("BrojFakture", typeof(string)); tab.Columns.Add("Strana", typeof(int));
                int rb = 0;
                foreach (var s in d.Stavke)
                    tab.Rows.Add(id, ++rb, S(s.Tarifa, 10), S(s.Poreklo, 10), Dec(s.Neto, 3), Dec(s.Bruto, 3), Dec(s.Iznos, 2), S(s.Opis, 300), S(s.BrojFakture, 60), (object)s.Strana ?? DBNull.Value);
                UpisiTabelu(k, t, tab, "planiranje.tmpNTStavka");
            }
            return id;
        }

        /// <summary>
        /// v3.8.2 (B0/N76): zbirni upis sa proverom ograničenja. Bez CheckConstraints SQL Server nad tabelom sa CHECK/FK traži ALTER TABLE, a nalog
        /// servisa ima samo SELECT/INSERT/UPDATE/DELETE – NT kontrola na serveru od 23.12. 19:54 nije upisala nijedan dokument.
        /// </summary>
        internal static void UpisiTabelu(SqlConnection k, SqlTransaction t, DataTable tab, string tabela)
        {
            using (var b = new SqlBulkCopy(k, SqlBulkCopyOptions.CheckConstraints, t) { DestinationTableName = tabela })
            {
                foreach (DataColumn c in tab.Columns) b.ColumnMappings.Add(c.ColumnName, c.ColumnName);
                b.WriteToServer(tab);
            }
        }

        private List<NtDokument> Ucitaj(SqlTransaction t, int posiljka)
        {
            var rez = new List<NtDokument>();
            using (var c = new SqlCommand("SELECT ID, Podaci FROM planiranje.tmpNTDokument WHERE PosiljkaID = @p ORDER BY ID", k, t))
            {
                c.Parameters.AddWithValue("@p", posiljka);
                using (var r = c.ExecuteReader())
                    while (r.Read())
                    {
                        if (r.IsDBNull(1)) continue;
                        var d = JsonConvert.DeserializeObject<NtDokument>(r.GetString(1), Js);
                        d.ID = r.GetInt32(0);
                        rez.Add(d);
                    }
            }
            return rez;
        }

        // ---------- poređenje i zbir pošiljke ----------

        private NtRezultat Preracunaj(SqlTransaction t, int posiljka, List<NtDokument> docs, bool imaNovih)
        {
            var rez = NtPoredjenje.Uporedi(docs, pragovi);
            // E.2: predlog veze sa poslom (samo tmpNTPosiljka.JobID; ručna veza se ne dira)
            var mailV = docs.Where(d => d.Vrsta == NtVrsta.Mail).OrderByDescending(d => d.Primljeno ?? DateTime.MinValue).ThenByDescending(d => d.UID ?? 0).ToList();
            var ntV = NtPoredjenje.GlavniNT(docs);
            NtVeza veza = null;
            try
            {
                veza = NtVezaPosla.Nadji(k, t, mailV.Select(m => m.IDNajave).FirstOrDefault(x => x.HasValue) ?? docs.Select(d => d.IDNajave).FirstOrDefault(x => x.HasValue),
                    mailV.Select(m => m.Primljeno).FirstOrDefault(x => x.HasValue) ?? docs.Select(d => d.Primljeno).FirstOrDefault(x => x.HasValue),
                    mailV.Select(m => m.OznakaVoza).FirstOrDefault(x => !string.IsNullOrEmpty(x)),
                    mailV.Select(m => m.Jedinica).FirstOrDefault(x => !string.IsNullOrEmpty(x)) ?? ntV?.Jedinica);
            }
            catch (Exception ex) { warn("NT: veza sa poslom nije proverena (" + ex.Message + ")"); }
            if (veza?.Upozorenje != null)
            {
                rez.Redovi.Add(new NtRed { Grupa = "Posao", Podatak = "Veza sa poslom", Ocena = NtOcena.ZUTO, Razlog = veza.Upozorenje });
                if (rez.Status == "SLAZE_SE") rez.Status = "PROVERITI";
            }
            // v3.8.3 (B16): posao i kola uz jedinicu koja je otkačena ili joj je isprava poništena (samo predlog – kola se ne brišu)
            foreach (var r in rez.Redovi.Where(x => x.Podatak == NtPoredjenje.PodatakStatusa))
            {
                var job = Skalar(t, "SELECT CASE WHEN JobRucno = 1 THEN JobID ELSE @j END FROM planiranje.tmpNTPosiljka WHERE ID = @p", "@j", (object)veza?.JobID ?? DBNull.Value, "@p", posiljka);
                if (!(job is int jid)) { r.Razlog += "; posao nije utvrđen"; continue; }
                if (string.IsNullOrEmpty(r.Faktura)) { r.Razlog += "; posao " + jid + ", jedinica nije poznata – kola odrediti ručno"; continue; }
                var kola = Skalar(t, "SELECT TOP 1 s.BrojKola FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica z ON z.ID = s.BrojTeretnice WHERE z.JobID = @j AND ISNULL(z.Zamenjena, 0) = 0"
                                        + " AND (s.Primedba LIKE '%' + @u + '%' OR s.Dokument LIKE '%' + @u + '%')", "@j", jid, "@u", r.Faktura) as string;
                r.Razlog += "; posao " + jid + ", " + (kola != null ? "kola " + kola : "kola nisu upisana uz jedinicu – odrediti po spisku voza") + (r.EX == "OTKACENO" ? "; predlog: označiti kola kao otkačena (stavka se ne briše)" : "; predlog: tražiti novu ispravu");
            }
            Izvrsi(t, "DELETE FROM planiranje.tmpNTPoredjenje WHERE PosiljkaID = @p", "@p", posiljka);
            var tab = new DataTable();
            foreach (var c in new[] { "PosiljkaID", "RB" }) tab.Columns.Add(c, typeof(int));
            foreach (var c in new[] { "Grupa", "Podatak", "VrednostFaktura", "VrednostEX", "VrednostNT", "Razlika", "Ocena", "Razlog" }) tab.Columns.Add(c, typeof(string));
            foreach (var c in new[] { "DokumentFaktura", "StranaFaktura", "DokumentEX", "StranaEX", "DokumentNT", "StranaNT" }) tab.Columns.Add(c, typeof(int));
            int rb = 0;
            foreach (var r in rez.Redovi)
                tab.Rows.Add(posiljka, ++rb, S(r.Grupa, 60), S(r.Podatak, 100) ?? "", S(r.Faktura, 300), S(r.EX, 300), S(r.NT, 300), S(r.Razlika, 100), r.Ocena.ToString(), S(r.Razlog, 500),
                    Id(r.DokFaktura), (object)r.StranaFaktura ?? DBNull.Value, Id(r.DokEX), (object)r.StranaEX ?? DBNull.Value, Id(r.DokNT), (object)r.StranaNT ?? DBNull.Value);
            if (tab.Rows.Count > 0)
                UpisiTabelu(k, t, tab, "planiranje.tmpNTPoredjenje");

            var mail = docs.Where(d => d.Vrsta == NtVrsta.Mail).OrderByDescending(d => d.Primljeno ?? DateTime.MinValue).ThenByDescending(d => d.UID ?? 0).ToList();
            var nt = NtPoredjenje.GlavniNT(docs);
            var exs = docs.Where(d => d.Vrsta == NtVrsta.EX).ToList();
            var fak = docs.Where(d => d.Vrsta == NtVrsta.Faktura).ToList();
            Func<Func<NtDokument, string>, string> izMaila = f => mail.Select(f).FirstOrDefault(x => !string.IsNullOrEmpty(x));
            var jed = izMaila(m => m.Jedinica) ?? nt?.Jedinica;
            var tab2 = izMaila(m => m.Tablica) ?? nt?.Tablica;
            var idn = mail.Select(m => m.IDNajave).FirstOrDefault(x => x.HasValue) ?? docs.Select(d => d.IDNajave).FirstOrDefault(x => x.HasValue);
            var posiljalac = exs.Select(e => e.Posiljalac).FirstOrDefault(x => !string.IsNullOrEmpty(x)) ?? fak.Select(f => f.Posiljalac).FirstOrDefault(x => !string.IsNullOrEmpty(x));
            var primalac = nt?.Primalac ?? exs.Select(e => e.Primalac).FirstOrDefault(x => !string.IsNullOrEmpty(x)) ?? fak.Select(f => f.Primalac).FirstOrDefault(x => !string.IsNullOrEmpty(x));
            var brojEx = exs.Select(e => e.MRN ?? e.HashFajla + e.StranaOd).Distinct().Count();
            var brojFak = fak.Select(f => !string.IsNullOrEmpty(f.Broj) ? "B" + NtPoredjenje.Norm(f.Broj) : "H" + f.HashFajla + f.StranaOd).Distinct().Count();
            Izvrsi(t, @"UPDATE planiranje.tmpNTPosiljka SET
                    Jedinica = @Jedinica, Tablica = @Tablica, Pozicija = @Pozicija, OznakaVoza = @OznakaVoza, IDNajave = @IDNajave,
                    Posiljalac = @Posiljalac, Primalac = @Primalac, PolaznaIspostava = @Polazna, OdredisnaIspostava = @Odredisna,
                    BrojEX = @BrojEX, BrojFaktura = @BrojFaktura, Status = @Status, StanjeNT = @StanjeNT, LRN = @LRN, MRN = @MRN,
                    BrojCrvenih = @Crvenih, BrojZutih = @Zutih,
                    PromenjenoPoslePregleda = CASE WHEN Pregledano IS NOT NULL AND @NoviDok = 1 AND (ISNULL(OtisakCrvenih,'') <> ISNULL(@Otisak,'') OR Status <> @Status) THEN 1 ELSE PromenjenoPoslePregleda END,
                    OtisakCrvenih = @Otisak, Izmenjeno = SYSDATETIME()," + (ImaOtisakJavljen && !Salje ? " OtisakJavljen = @Otisak," : "") + @"
                    JobID = CASE WHEN JobRucno = 1 OR @VezaProverena = 0 THEN JobID ELSE @JobID END,
                    JobKandidati = CASE WHEN JobRucno = 1 OR @VezaProverena = 0 THEN JobKandidati ELSE @JobKandidati END
                WHERE ID = @ID",
                "@Jedinica", S(jed, 50), "@Tablica", S(tab2, 50), "@Pozicija", S(izMaila(m => m.Pozicija), 30), "@OznakaVoza", S(izMaila(m => m.OznakaVoza), 30), "@IDNajave", (object)idn ?? DBNull.Value,
                "@Posiljalac", S(posiljalac, 200), "@Primalac", S(primalac, 200), "@Polazna", S(Isp(nt?.PolaznaIspostava), 8), "@Odredisna", S(Isp(nt?.OdredisnaIspostava ?? izMaila(m => m.OdredisnaIspostava)), 8),
                "@BrojEX", brojEx, "@BrojFaktura", brojFak, "@Status", rez.Status, "@StanjeNT", rez.StanjeNT, "@LRN", S(nt?.LRN, 30), "@MRN", S(nt?.MRN, 30),
                "@Crvenih", rez.Crvenih, "@Zutih", rez.Zutih, "@NoviDok", imaNovih, "@Otisak", rez.Crvenih > 0 ? (object)rez.OtisakCrvenih : DBNull.Value, "@ID", posiljka,
                "@VezaProverena", veza != null, "@JobID", (object)veza?.JobID ?? DBNull.Value, "@JobKandidati", S(veza?.Kandidati, 200));
            return rez;
        }

        // ---------- šifarnik carinskih ispostava (H) ----------

        /// <summary>
        /// Šifra iz svakog dokumenta pošiljke. OCR šifra se upisuje samo kada je potvrđena na drugom mestu (tekst ili drugi dokument).
        /// Potvrđen, ručno menjan i ODBACENO red se ne prepisuje (samo PoslednjiPut; drugačiji naziv → NazivPredlog). Bez brisanja.
        /// </summary>
        private void UpisiIspostave(NtUpisPosiljke r)
        {
            foreach (var n in NtIspostave.Nadji(r.Dokumenti))
            {
                if (!n.Potvrdjena) continue;   // OCR šifra sa jednog mesta – ne upisuje se
                NtPostojecaIspostava p = null;
                using (var c = new SqlCommand("SELECT Stanje, Naziv, NazivPredlog, RucnoIzmenjeno FROM planiranje.OP_CarinskeIspostave WHERE Sifra = @s", k))
                {
                    c.Parameters.AddWithValue("@s", n.Sifra);
                    using (var rd = c.ExecuteReader())
                        if (rd.Read()) p = new NtPostojecaIspostava { Stanje = rd.GetString(0), Naziv = rd.IsDBNull(1) ? null : rd.GetString(1), NazivPredlog = rd.IsDBNull(2) ? null : rd.GetString(2), RucnoIzmenjeno = rd.GetBoolean(3) };
                }
                var naziv = (n.Naziv ?? "").Trim(); if (naziv.Length > 200) naziv = naziv.Substring(0, 200);
                switch (NtIspostave.Akcija(n, p))
                {
                    case NtIspostavaAkcija.Nova:
                        Izvrsi(null, @"IF NOT EXISTS (SELECT 1 FROM planiranje.OP_CarinskeIspostave WHERE Sifra = @s)
                            INSERT planiranje.OP_CarinskeIspostave (Sifra, Zemlja, Naziv, Stanje, Izvor, PrviDokumentID) VALUES (@s, LEFT(@s, 2), NULLIF(@n, N''), 'NOVO', @i, @d)",
                            "@s", n.Sifra, "@n", naziv, "@i", S("NT1 " + n.Izvor, 100), "@d", (object)DokumentId(n.Dokument) ?? DBNull.Value);
                        NoveIspostave.Add(n.Sifra);
                        break;
                    case NtIspostavaAkcija.Naziv:
                        Izvrsi(null, "UPDATE planiranje.OP_CarinskeIspostave SET Naziv = @n, PoslednjiPut = SYSDATETIME() WHERE Sifra = @s AND Stanje = 'NOVO' AND RucnoIzmenjeno = 0 AND ISNULL(Naziv, N'') = N''", "@s", n.Sifra, "@n", naziv);
                        break;
                    case NtIspostavaAkcija.Predlog:
                        Izvrsi(null, "UPDATE planiranje.OP_CarinskeIspostave SET NazivPredlog = @n, PoslednjiPut = SYSDATETIME() WHERE Sifra = @s AND NazivPredlog IS NULL", "@s", n.Sifra, "@n", naziv);
                        break;
                    case NtIspostavaAkcija.SamoVreme:
                        Izvrsi(null, "UPDATE planiranje.OP_CarinskeIspostave SET PoslednjiPut = SYSDATETIME() WHERE Sifra = @s", "@s", n.Sifra);
                        break;
                }
            }
        }

        /// <summary>Šifre ispostava koje je ovaj upis dodao (Stanje NOVO) – za izveštaj.</summary>
        public readonly List<string> NoveIspostave = new List<string>();

        // ---------- INTERNO „Unet NT“ (deo 2, E.5) ----------

        /// <summary>
        /// NT dokumenti ovih pošiljki o kojima još nije javljeno: izvor ovog upisa (Agent; Arhiva nikad), nov LRN (nema ranijeg NT-a istog LRN-a u bazenu),
        /// ObavestenjePoslato prazno, upisan u poslednjih 7 dana. Posle restarta (upis prošao, slanje ne) poruka se šalje sa sledećim mailom iste pošiljke.
        /// </summary>
        public List<NtNoviNt> NoviNtZaObavestenje(List<int> posiljke)
        {
            var rez = new List<NtNoviNt>();
            if (posiljke == null || posiljke.Count == 0) return rez;
            var bazen2 = Provera ? "p2.Izvor = 'Provera'" : "p2.Izvor IN ('Agent','Arhiva')";
            var sql = @"SELECT d.ID, d.PosiljkaID, d.UID, d.LRN, d.MRN, p.Jedinica, p.Tablica, d.PolaznaIspostava, ISNULL(d.OdredisnaIspostava, p.OdredisnaIspostava),
                    d.Fakture, p.Status, p.JobKandidati, d.Bruto, d.Koleta, p.JobID, p.BrojCrvenih, p.BrojZutih
                FROM planiranje.tmpNTDokument d JOIN planiranje.tmpNTPosiljka p ON p.ID = d.PosiljkaID
                WHERE d.PosiljkaID IN (" + string.Join(",", posiljke.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture))) + @")
                  AND d.Vrsta = 'NT' AND d.Izvor = @i AND d.ObavestenjePoslato IS NULL AND d.LRN IS NOT NULL
                  AND d.Kreirano >= DATEADD(day, -7, SYSDATETIME())
                  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpNTDokument d2 JOIN planiranje.tmpNTPosiljka p2 ON p2.ID = d2.PosiljkaID
                                  WHERE d2.Vrsta = 'NT' AND d2.LRN = d.LRN AND d2.ID < d.ID AND " + bazen2 + @")
                ORDER BY d.ID";
            using (var c = new SqlCommand(sql, k))
            {
                c.Parameters.AddWithValue("@i", izvor);
                using (var rd = c.ExecuteReader())
                    while (rd.Read())
                    {
                        Func<int, string> st = i => rd.IsDBNull(i) ? null : Convert.ToString(rd.GetValue(i));
                        rez.Add(new NtNoviNt
                        {
                            DokumentID = rd.GetInt32(0), PosiljkaID = rd.GetInt32(1), UID = rd.IsDBNull(2) ? (long?)null : Convert.ToInt64(rd.GetValue(2)),
                            LRN = st(3), MRN = st(4), Jedinica = st(5), Tablica = st(6), Polazna = st(7), Odredisna = st(8), Fakture = st(9), Status = st(10), JobKandidati = st(11),
                            Bruto = rd.IsDBNull(12) ? (decimal?)null : rd.GetDecimal(12), Koleta = rd.IsDBNull(13) ? (int?)null : rd.GetInt32(13),
                            JobID = rd.IsDBNull(14) ? (int?)null : rd.GetInt32(14), Crvenih = rd.GetInt32(15), Zutih = rd.GetInt32(16)
                        });
                    }
            }
            return rez;
        }

        private string Javljen(SqlTransaction t, int posiljka) =>
            ImaOtisakJavljen ? Skalar(t, "SELECT OtisakJavljen FROM planiranje.tmpNTPosiljka WHERE ID = @p", "@p", posiljka) as string : null;

        /// <summary>Beleži da je „Razlika“ poslata za ovaj skup crvenih redova (OP_944). Posle pada pre slanja kolona ostaje stara – razlika se javlja sa sledećim upisom.</summary>
        public void OznaciRazliku(int posiljka, string otisak)
        {
            if (!ImaOtisakJavljen) return;
            Izvrsi(null, "UPDATE planiranje.tmpNTPosiljka SET OtisakJavljen = @o WHERE ID = @p", "@o", (object)otisak ?? DBNull.Value, "@p", posiljka);
        }

        /// <summary>Beleži da je „Unet NT“ poslat (posle restarta se ne ponavlja).</summary>
        public void OznaciObavestenje(List<int> dokumenti)
        {
            if (dokumenti == null || dokumenti.Count == 0) return;
            Izvrsi(null, "UPDATE planiranje.tmpNTDokument SET ObavestenjePoslato = SYSDATETIME(), Izmenjeno = SYSDATETIME() WHERE ObavestenjePoslato IS NULL AND ID IN ("
                         + string.Join(",", dokumenti.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture))) + ")");
        }

        private Dictionary<string, int?> dokIdKes = new Dictionary<string, int?>();
        private int? DokumentId(NtDokument d)
        {
            if (d.HashFajla == null) return null;
            if (dokIdKes.TryGetValue(d.HashFajla, out var v)) return v;
            var o = Skalar(null, "SELECT TOP 1 ID FROM planiranje.tmpDokument WHERE HashFajla = @h ORDER BY CASE WHEN Izvor = 'Agent' THEN 0 ELSE 1 END, ID", "@h", d.HashFajla);
            return dokIdKes[d.HashFajla] = o == null ? (int?)null : Convert.ToInt32(o);
        }

        internal static string Isp(string s) => NtIspostave.Norm(s);

        // ---------- brisanje probnih redova (Izvor Provera) ----------

        public int ObrisiProveru()
        {
            using (var t = k.BeginTransaction())
            {
                const string p = "SELECT ID FROM planiranje.tmpNTPosiljka WHERE Izvor = 'Provera'";
                Izvrsi(t, "DELETE FROM planiranje.tmpNTStavka WHERE NTDokumentID IN (SELECT ID FROM planiranje.tmpNTDokument WHERE PosiljkaID IN (" + p + "))");
                Izvrsi(t, "DELETE FROM planiranje.tmpNTPoredjenje WHERE PosiljkaID IN (" + p + ")");
                Izvrsi(t, "DELETE FROM planiranje.tmpNTDokument WHERE PosiljkaID IN (" + p + ")");
                var n = Izvrsi(t, "DELETE FROM planiranje.tmpNTPosiljka WHERE Izvor = 'Provera'");
                t.Commit();
                return n;
            }
        }

        // ---------- pomoćne ----------

        private static object Id(NtDokument d) => d != null && d.ID > 0 ? (object)d.ID : DBNull.Value;
        private static object S(string s, int max) => string.IsNullOrEmpty(s) ? (object)DBNull.Value : (s.Length > max ? s.Substring(0, max) : s);
        private static object Dec(decimal? v, int dec) => v.HasValue && Math.Abs(v.Value) < 1e14m ? (object)Math.Round(v.Value, dec) : DBNull.Value;

        private SqlCommand Cmd(SqlTransaction t, string sql, object[] p)
        {
            var c = new SqlCommand(sql, k, t) { CommandTimeout = 120 };
            for (int i = 0; i + 1 < p.Length; i += 2) c.Parameters.AddWithValue((string)p[i], p[i + 1] ?? DBNull.Value);
            return c;
        }
        private object Skalar(SqlTransaction t, string sql, params object[] p) { using (var c = Cmd(t, sql, p)) { var o = c.ExecuteScalar(); return o == DBNull.Value ? null : o; } }
        private int Izvrsi(SqlTransaction t, string sql, params object[] p) { using (var c = Cmd(t, sql, p)) return c.ExecuteNonQuery(); }
        private List<int> Lista(SqlTransaction t, string sql, params object[] p)
        {
            var rez = new List<int>();
            using (var c = Cmd(t, sql, p)) using (var r = c.ExecuteReader()) while (r.Read()) rez.Add(r.GetInt32(0));
            return rez;
        }
    }
}
