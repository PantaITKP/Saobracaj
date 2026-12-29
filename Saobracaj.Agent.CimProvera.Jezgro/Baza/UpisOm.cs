using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Prilozi;

namespace Saobracaj.Agent.CimProvera.Baza
{
    internal sealed partial class UpisUBazu
    {
        /// <summary>v3.8.4 (A2): kola istog voza po prvih 11 cifara (kontrolna cifra u obrascu za OM je često pogrešna – 33807921274-5 umesto -6).</summary>
        internal static HashSet<string> Prvih11(IEnumerable<string> kola) =>
            new HashSet<string>((kola ?? Enumerable.Empty<string>()).Select(BrojKolaUic.Cifre).Where(x => x.Length == 12).Select(x => x.Substring(0, 11)), StringComparer.Ordinal);

        /// <summary>
        /// v3.8.4 (A2): grupa posla kojoj pripada obrazac za OM – uputna stanica obrasca je Stanica2 → dolazak (1), polazna je Stanica2 → odlazak (2); tranzit / domaći
        /// sa samo jednom grupom → 1. Obe ili nijedna → 0 (nesigurno). Stanice su već svedene na glavnu stanicu. Čista funkcija.
        /// </summary>
        internal static int GrupaOm(int? polazna, int? uputna, int? stanica2, bool samoGrupa1)
        {
            if (samoGrupa1) return 1;
            if (!stanica2.HasValue) return 0;
            bool d = uputna == stanica2, o = polazna == stanica2;
            return d == o ? 0 : d ? 1 : 2;
        }

        /// <summary>
        /// v3.8.4 (A2, K5): obrasci za OM broj iz maila. Obrazac nikad ne menja postojeće stavke ni mase (#67), samo „drugi deo“ voza dodaje kola koja nedostaju: dokument se vezuje za posao istih kola (≥ 80 %), a
        /// prazan RIDBroj grupe, prazan RID stavki i – iz odgovora – prazan OMBroj grupe se popunjavaju. Posao ili smer koji nisu sigurni → samo INTERNO.
        /// </summary>
        private void UpisiOm(IEnumerable<Dokument> dokumenti, Func<string, int?> dokId, MailZaUpis m, IshodUpisa ishod)
        {
            foreach (var g in dokumenti.Where(d => d.Om != null).GroupBy(d => d.Fajl))
            {
                var obrasci = g.Select(d => d.Om).ToList();
                var fajl = Path.GetFileName(g.Key ?? "");
                var om = obrasci.Select(o => o.OmBroj).FirstOrDefault(x => x.Length > 0) ?? "";
                var o0 = obrasci.OrderByDescending(o => o.Kola.Count).First();
                var ime = "Obrazac za OM broj „" + fajl + "“" + (om.Length > 0 ? " (OM " + om + ")" : "") + (o0.Voz.Length > 0 ? ", voz " + o0.Voz : "");
                var kola = Prvih11(o0.Kola.Select(k => k.Broj));
                var did = dokId(g.Key);
                if (kola.Count == 0) { ishod.Interno.Add(ime + ": nema brojeva kola – posao nije određen; nije spisak kola, ništa nije menjano, proveriti ručno."); continue; }
                var akt = new Dictionary<(int job, int grupa), HashSet<string>>();
                using (var cmd = Komanda("SELECT t.JobID, ISNULL(t.Grupa, 0), s.BrojKola FROM planiranje.tmpTeretnica t JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID JOIN planiranje.tmpJobs j ON j.ID = t.JobID"
                                         + " WHERE ISNULL(s.Otkacena, 0) = 0 AND s.BrojKola IS NOT NULL" + (ImaZamenjena() ? " AND ISNULL(t.Zamenjena, 0) = 0" : "") + Iz("j") + Aktivan("j")))
                using (var r = cmd.ExecuteReader())
                    while (r.Read())
                    {
                        var c11 = BrojKolaUic.Cifre(Convert.ToString(r.GetValue(2), CultureInfo.InvariantCulture)); if (c11.Length != 12) continue;
                        var kl = (Convert.ToInt32(r.GetValue(0)), Convert.ToInt32(r.GetValue(1)));
                        if (!akt.TryGetValue(kl, out var hs)) akt[kl] = hs = new HashSet<string>(StringComparer.Ordinal);
                        hs.Add(c11.Substring(0, 11));
                    }
                var kand = akt.Where(x => x.Value.Count(kola.Contains) >= 0.8 * kola.Count && (x.Value.Count(kola.Contains) >= 0.5 * x.Value.Count || x.Value.Count(kola.Contains) == kola.Count)).Select(x => x.Key).ToList();
                int? St(string naziv) => !string.IsNullOrWhiteSpace(naziv) && pk?.Stanica(naziv) is Pogodak p && p.Id.HasValue && p.Pouzdanost >= 80 ? GlavnaStanica(p.Id) : null;
                var pol = St(o0.Polazna); var up = St(o0.Uputna);
                // posao istih kola: obrt čiji smer odgovara obrascu; od više njih najnoviji (šatl)
                var odg = new List<(int job, int grupa)>();
                foreach (var j in kand.Select(x => x.job).Distinct())
                {
                    var p = Red("SELECT Stanica1ID, Stanica2ID, Stanica3ID, VrstaPosla, StanjeGrupe2 FROM planiranje.tmpJobs WHERE ID = @j", "@j", j);
                    if (p.Count == 0) continue;
                    var samo1 = (p["VrstaPosla"] as string == "TRANZIT" || p["VrstaPosla"] as string == "DOMACI") && p["StanjeGrupe2"] as string != "STIGLA";
                    var gr = GrupaOm(pol, up, GlavnaStanica(p["Stanica2ID"] as int?), samo1);
                    if (gr > 0) odg.Add((j, gr));
                }
                var izbor = odg.OrderByDescending(x => x.job).FirstOrDefault();
                if (izbor.job == 0)
                {
                    // „drugi deo“ natovarenog voza (UID 2789 → 3703, 3.3.8 C1): kola kojih nema ni u jednom poslu, a posao ima list bez brojeva kola sa istim brojem kola i masom –
                    // samo se dodaju u aktivnu teretnicu (11 + 10 = 21); postojeće stavke i mase posla se ne menjaju
                    if (kand.Count == 0 && o0.Kola.All(k => k.NetoT > 0))
                    {
                        var deo = new SpisakKola { OtpravnaTekst = o0.Polazna, UputnaTekst = o0.Uputna, Kola = o0.Kola.Select(k => new KolaNaSpisku { Broj = k.Broj, NetoKg = k.NetoT * 1000, KemlerUn = k.Rid }).ToList() };
                        if (PosaoDelaSpiska(deo, m.Primljeno, out var jDeo, out var gDeo, out var tDeo, out var zasto) && tDeo > 0)
                        { DopuniTeretnicuDelom(jDeo, gDeo, tDeo, deo, new List<int?> { did }, g.Key, zasto, ishod); continue; }
                    }
                    ishod.Interno.Add(ime + ", " + o0.Kola.Count + " kola, " + o0.Polazna + " – " + o0.Uputna + ": " + (kand.Count == 0 ? "nema posla sa tim kolima" : "smer nije siguran za posao " + string.Join(", ", kand.Select(x => x.job).Distinct()))
                                      + " – obrazac nije spisak kola, ništa nije menjano" + (om.Length > 0 ? "; OM broj upisati ručno" : "") + ".");
                    continue;
                }
                var (job, grupa) = izbor;
                if (did.HasValue)
                    // stari odgovor istog fajla (ključ) može već biti vezan za drugi posao – JobID se ne prepisuje
                    Izvrsi("UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @j) WHERE ID = @d", "@j", job, "@d", did.Value);
                var upisano = new List<string>();
                var stari = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", job);
                var rucno = Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", job);
                var pp = new PodaciPosla(); var promene = new List<string>();
                var (rid, _) = RidOmIzKemlerUn(o0.Kola.Select(k => k.Rid));
                foreach (var (k, v) in new[] { ("RIDBroj" + grupa, rid), ("OMBroj" + grupa, om) })
                {
                    if (string.IsNullOrEmpty(v) || !stari.ContainsKey(k)) continue;
                    if (!PraznaVrednost(stari[k]))
                    {
                        if (k.StartsWith("OMBroj", StringComparison.Ordinal) && Convert.ToString(stari[k]).IndexOf(v.Split('/')[0], StringComparison.Ordinal) < 0)
                            ishod.Interno.Add(ime + ": posao " + job + " već ima " + k + " = „" + stari[k] + "“ – nije menjan, proveriti.");
                        continue;
                    }
                    if (rucno.Contains(k)) continue;
                    pp.Postavi(k, v, (k.StartsWith("OMBroj", StringComparison.Ordinal) ? "odobreni OM broj iz odgovora na zahtev „" : "zahtev za OM „") + fajl + "“", "zahtev za OM", 95, "", g.Key);
                    promene.Add(k); upisano.Add(k + " = " + v);
                }
                if (promene.Count > 0) PrimeniPromene(job, stari, pp, promene, rucno, did, "SPISAK_KOLA", null);
                // RID po kolima: samo prazno polje aktivnih stavki te grupe
                var stavki = 0;
                foreach (var k in o0.Kola.Where(k => k.Rid.Length > 0 && BrojKolaUic.Cifre(k.Broj).Length == 12))
                    stavki += IzvrsiBroj("UPDATE s SET RID = @r FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND t.Grupa = @g AND ISNULL(t.Zamenjena, 0) = 0"
                        + " AND LEFT(REPLACE(REPLACE(s.BrojKola, '-', ''), ' ', ''), 11) = @k AND (s.RID IS NULL OR LTRIM(s.RID) = '')", "@r", PodaciPosla.Skrati(k.Rid, 60), "@j", job, "@g", (byte)grupa, "@k", BrojKolaUic.Cifre(k.Broj).Substring(0, 11));
                if (stavki > 0) upisano.Add("RID za " + stavki + " kola");
                var t = ime + ": posao " + job + ", grupa " + grupa + " – " + (upisano.Count > 0 ? "upisano samo u prazna polja: " + string.Join(", ", upisano) : "bez novih podataka")
                        + "; obrazac nije spisak kola (CIT 23), teretnica i mase nisu menjane (v3.8.4 A2, #67).";
                ishod.Interno.Add(t); ishod.Napomene.Add(t);
                if (upisano.Count > 0) { ishod.IzmenjenihPoslova++; Istorija(job, null, null, null, null, did, "SPISAK_KOLA", PodaciPosla.Skrati(t, 400)); }
            }
        }
    }
}
