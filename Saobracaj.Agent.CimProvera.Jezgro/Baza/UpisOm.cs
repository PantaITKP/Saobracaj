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
            // v3.8.5 (B2, 8868/10576): „Pančevo Vojlovica“ u zahtevu, a „Pančevo glavna“ na listu – isto mesto
            if (!d && !o) { d = IstoMesto(uputna, stanica2); o = IstoMesto(polazna, stanica2); }
            return d == o ? 0 : d ? 1 : 2;
        }

        /// <summary>
        /// v3.8.5 (A3, N151 – UID 5726 Preševo gr. – Subotica gr., posao 3698 Subotica gr. → Preševo gr.): smer tranzita po graničnim stanicama – isti kao posao → 1,
        /// suprotan → 2 (povratak); 0 = stanice ne odlučuju. Čista funkcija.
        /// </summary>
        internal static int GrupaOmTranzit(int? polazna, int? uputna, int? stanica1, int? stanica3)
        {
            if (!polazna.HasValue || !uputna.HasValue || polazna == uputna) return 0;
            bool P(int? a, int? b) => !b.HasValue || a == b;
            var isti = P(polazna, stanica1) && P(uputna, stanica3); var suprotan = P(polazna, stanica3) && P(uputna, stanica1);
            return isti == suprotan ? 0 : isti ? 1 : 2;
        }

        /// <summary>
        /// v3.8.4 (A2, K5): obrasci za OM broj iz maila. Obrazac nikad ne menja postojeće stavke ni mase (#67), samo „drugi deo“ voza dodaje kola koja nedostaju: dokument se vezuje za posao istih kola (≥ 80 %), a
        /// prazan RIDBroj grupe, prazan RID stavki i – iz odgovora – prazan OMBroj grupe se popunjavaju. Posao ili smer koji nisu sigurni → samo INTERNO.
        /// v3.8.5 (A1): obrazac se čuva u stanje\om_zahtevi.json – kada tovarni list stigne kasnije, vezuje se za posao i RID se poredi sa listom.
        /// </summary>
        private void UpisiOm(IEnumerable<Dokument> dokumenti, Func<string, int?> dokId, MailZaUpis m, IshodUpisa ishod)
        {
            var stanje = omZaCuvanje.lista ?? (string.IsNullOrEmpty(FolderStanja) ? new List<OmZahtev>() : OmZahtev.Ucitaj(FolderStanja));
            var iz = NormIzvor(Izvor);
            var promena = false; var novi = new List<OmZahtev>();
            foreach (var g in dokumenti.Where(d => d.Om != null).GroupBy(d => d.Fajl))
            {
                var o = g.Select(d => d.Om).OrderByDescending(x => x.Kola.Count).First();
                var om = g.Select(d => d.Om.OmBroj).FirstOrDefault(x => x.Length > 0) ?? "";
                if (o.OmBroj.Length == 0) o.OmBroj = om;
                var z = new OmZahtev { Uid = m.Uid, Fajl = Path.GetFileName(g.Key ?? ""), Izvor = iz, Primljeno = m.Primljeno, DokId = dokId(g.Key), Obrazac = o };
                (z.Posao, z.Grupa) = ObradiOm(z, g.Key, m, ishod, false);
                novi.Add(z);
                if (o.Kola.Count == 0) continue;
                // isti zahtev poslat ponovo, ili odgovor na njega: već javljena razlika se ne ponavlja
                foreach (var s in stanje.Where(x => x.Izvor == iz && x.Obrazac != null && Prvih11(x.Obrazac.Kola.Select(k => k.Broj)).SetEquals(Prvih11(o.Kola.Select(k => k.Broj))) && Math.Abs((x.Primljeno - z.Primljeno).TotalDays) <= 4)) z.Javljeno.AddRange(s.Javljeno.Where(j => !z.Javljeno.Contains(j)));
                stanje.RemoveAll(x => x.Izvor == iz && x.Uid == z.Uid && x.Fajl == z.Fajl);
                stanje.Add(z); promena = true;
            }
            foreach (var z in stanje.Where(x => x.Izvor == iz && x.Obrazac != null && x.Primljeno >= m.Primljeno.AddDays(-OmZahtev.Dana)).OrderBy(x => x.Primljeno).ToList())
            {
                if (!novi.Contains(z))
                {
                    if (z.DokId.HasValue && Skalar("SELECT ID FROM planiranje.tmpDokument WHERE ID = @d", "@d", z.DokId.Value) == null) { z.DokId = null; promena = true; }
                    if (z.Posao > 0 && Skalar("SELECT ID FROM planiranje.tmpJobs WHERE ID = @j", "@j", z.Posao) == null) { z.Posao = 0; z.Grupa = 0; promena = true; }
                }
                // posao je otvoren tek sada (list posle zahteva)
                if (z.Posao == 0 && !novi.Contains(z))
                {
                    (z.Posao, z.Grupa) = ObradiOm(z, z.Fajl, m, ishod, true);
                    promena |= z.Posao > 0;
                }
                var razlike = OmZahtev.Razlike(z.Obrazac.Kola, z.Posao > 0 ? ListoviZaOm(z.Posao, z.Grupa) : new List<(HashSet<string>, string)>());
                if (razlike.Count == 0) continue;
                var potpis = string.Join("|", razlike.Select(x => x.zahtev + ">" + x.list).Distinct().OrderBy(x => x, StringComparer.Ordinal));
                if (z.Javljeno.Contains(potpis)) continue;
                z.Javljeno.Add(potpis); promena = true;
                ishod.Interno.Insert(0, OmZahtev.Poruka(z.Fajl, z.Obrazac.Voz, z.Obrazac.OmBroj, z.Posao, z.Grupa, razlike, z.Obrazac.Kola.Count));
            }
            if (promena) omZaCuvanje = (stanje, m.Primljeno);
        }

        /// <summary>v3.8.5 (pregled koda): spisak zahteva čeka COMMIT – posle ROLLBACK-a (deadlock, zaštita grupa) u fajlu ne sme da ostane posao ili dokument kog nema.</summary>
        private (List<OmZahtev> lista, DateTime sada) omZaCuvanje;

        private void SacuvajOmZahteve(bool potvrdjeno)
        {
            var (lista, sada) = omZaCuvanje; omZaCuvanje = default;
            if (!potvrdjeno || lista == null || string.IsNullOrEmpty(FolderStanja)) return;
            try { OmZahtev.Sacuvaj(FolderStanja, lista, sada); }
            catch (Exception ex) { log?.Upozorenje("  " + OmZahtev.ImeFajla + " nije sačuvan: " + ex.Message); }
        }

        /// <summary>v3.8.5: polje je do sada popunjeno samo iz zahteva za OM – i posle dopune ostaje tako označeno, da bi ga tovarni list zamenio.</summary>
        private bool SamoIzZahtevaOm(int job, string kolona) =>
            Skalar("SELECT Rubrika FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k", "@j", job, "@k", kolona) as string == "zahtev za OM";

        /// <summary>v3.8.5 (A1): kola (prvih 11 cifara) i RID svakog tovarnog lista grupe posla.</summary>
        private List<(HashSet<string> kola, string rid)> ListoviZaOm(int job, int grupa) =>
            ZapisiTl(KorenPosla(job)).Values.Where(z => z.GrupaPosla == grupa).Select(z => (Prvih11(z.Kola), z.Rid ?? "")).ToList();

        /// <summary>Jedan obrazac: vezuje dokument i popunjava prazna polja; vraća posao i grupu (0, 0 = nije nađen). <paramref name="ponovo"/> = raniji mail, bez poruke kada posla i dalje nema.</summary>
        private (int posao, int grupa) ObradiOm(OmZahtev z, string kljucFajla, MailZaUpis m, IshodUpisa ishod, bool ponovo)
        {
            var o0 = z.Obrazac; var fajl = z.Fajl; var om = o0.OmBroj; var did = z.DokId;
            var ime = "Obrazac za OM broj „" + fajl + "“" + (om.Length > 0 ? " (OM " + om + ")" : "") + (o0.Voz.Length > 0 ? ", voz " + o0.Voz : "") + (ponovo ? " (UID " + z.Uid + ")" : "");
            var kola = Prvih11(o0.Kola.Select(k => k.Broj));
            if (kola.Count == 0) { if (!ponovo) ishod.Interno.Add(ime + ": nema brojeva kola – posao nije određen; nije spisak kola, ništa nije menjano, proveriti ručno."); return (0, 0); }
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
            var odg = new List<(int job, int grupa)>(); var bezPovratka = new List<int>();
            foreach (var j in kand.Select(x => x.job).Distinct())
            {
                var p = Red("SELECT Stanica1ID, Stanica2ID, Stanica3ID, VrstaPosla, StanjeGrupe2 FROM planiranje.tmpJobs WHERE ID = @j", "@j", j);
                if (p.Count == 0) continue;
                var tranzit = p["VrstaPosla"] as string == "TRANZIT"; var ima2 = p["StanjeGrupe2"] as string == "STIGLA";
                var gr = tranzit ? GrupaOmTranzit(pol, up, GlavnaStanica(p["Stanica1ID"] as int?), GlavnaStanica(p["Stanica3ID"] as int?)) : 0;
                if (gr == 2 && !ima2) { bezPovratka.Add(j); continue; }   // v3.8.5 (A3): povratak kojeg u poslu nema
                if (gr == 0) gr = GrupaOm(pol, up, GlavnaStanica(p["Stanica2ID"] as int?), (tranzit || p["VrstaPosla"] as string == "DOMACI") && !ima2);
                if (gr > 0) odg.Add((j, gr));
            }
            // pravac koji zaista ima ta kola (teretnica te grupe) je ispred pravca koji tek treba da stigne
            var izbor = odg.OrderByDescending(x => kand.Contains(x) || kand.Contains((x.job, 0))).ThenByDescending(x => x.job).FirstOrDefault();
            if (izbor.job == 0)
            {
                if (ponovo) return (0, 0);
                // „drugi deo“ natovarenog voza (UID 2789 → 3703, 3.3.8 C1): kola kojih nema ni u jednom poslu, a posao ima list bez brojeva kola sa istim brojem kola i masom –
                // samo se dodaju u aktivnu teretnicu (11 + 10 = 21); postojeće stavke i mase posla se ne menjaju
                if (kand.Count == 0 && o0.Kola.All(k => k.NetoT > 0))
                {
                    var deo = new SpisakKola { OtpravnaTekst = o0.Polazna, UputnaTekst = o0.Uputna, Kola = o0.Kola.Select(k => new KolaNaSpisku { Broj = k.Broj, NetoKg = k.NetoT * 1000, KemlerUn = k.Rid }).ToList() };
                    if (PosaoDelaSpiska(deo, m.Primljeno, out var jDeo, out var gDeo, out var tDeo, out var zasto) && tDeo > 0)
                    { DopuniTeretnicuDelom(jDeo, gDeo, tDeo, deo, new List<int?> { did }, kljucFajla, zasto, ishod); return (jDeo, gDeo); }
                }
                ishod.Interno.Add(ime + ", " + o0.Kola.Count + " kola, " + o0.Polazna + " – " + o0.Uputna + ": " + (kand.Count == 0 ? "nema posla sa tim kolima" : bezPovratka.Count > 0 ? "to je povratak kola posla " + string.Join(", ", bezPovratka) + ", a drugi pravac još nije stigao" : "smer nije siguran za posao " + string.Join(", ", kand.Select(x => x.job).Distinct()))
                                  + " – obrazac nije spisak kola, ništa nije menjano" + (om.Length > 0 ? "; OM broj se upisuje kada stigne tovarni list tih kola" : "") + ".");
                return (0, 0);
            }
            var (job, grupa) = izbor;
            if (did.HasValue)
                // stari odgovor istog fajla (ključ) može već biti vezan za drugi posao – JobID se ne prepisuje
                Izvrsi("UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @j) WHERE ID = @d", "@j", job, "@d", did.Value);
            var upisano = new List<string>();
            var stari = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", job);
            var rucno = Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", job);
            var pp = new PodaciPosla(); var promene = new List<string>();
            // v3.8.5 (A1): RID kola koji se ne slaže sa tovarnim listom (ili ne postoji) se ne upisuje
            var sporna = new HashSet<string>(OmZahtev.Razlike(o0.Kola, ListoviZaOm(job, grupa)).Select(x => BrojKolaUic.Cifre(x.kola)), StringComparer.Ordinal);
            var dobra = o0.Kola.Where(k => k.Rid.Length > 0 && !sporna.Contains(BrojKolaUic.Cifre(k.Broj))).ToList();
            var (rid, _) = RidOmIzKemlerUn(dobra.Select(k => k.Rid));
            foreach (var (k, v) in new[] { ("RIDBroj" + grupa, rid), ("OMBroj" + grupa, om) })
            {
                if (string.IsNullOrEmpty(v) || !stari.ContainsKey(k)) continue;
                if (!PraznaVrednost(stari[k]))
                {
                    var ima = Convert.ToString(stari[k], CultureInfo.InvariantCulture);
                    if (k.StartsWith("OMBroj", StringComparison.Ordinal))
                    {
                        if (ima.IndexOf(v.Split('/')[0], StringComparison.Ordinal) < 0) ishod.Interno.Add(ime + ": posao " + job + " već ima " + k + " = „" + ima + "“ – nije menjan, proveriti.");
                        continue;
                    }
                    if (Common.RidSpisak.Nedostaju(ima, v).Count == 0) continue;   // v3.8.5 (A4): dopunjuje se samo ono čega nema
                }
                if (rucno.Contains(k) && PraznaVrednost(stari[k])) continue;
                pp.Postavi(k, k.StartsWith("RIDBroj", StringComparison.Ordinal) ? SpojiRid(new[] { stari[k] as string, v }) : v,
                    (k.StartsWith("OMBroj", StringComparison.Ordinal) ? "odobreni OM broj iz odgovora na zahtev „" : "zahtev za OM „") + fajl + "“", PraznaVrednost(stari[k]) || SamoIzZahtevaOm(job, k) ? "zahtev za OM" : "r23/r21", 95, "", kljucFajla);
                promene.Add(k); if (!rucno.Contains(k)) upisano.Add(k + " = " + pp.V[k]);
            }
            if (promene.Count > 0)
            {
                // v3.8.5: bez grupe pravilo kasnijeg dokumenta odbija i prazno polje (OM broj do 3.8.4 nije mogao da se upiše)
                izvorUpisa = new IzvorUpisa { Dokument = "obrazac za OM „" + fajl + "“", Grupe = { grupa } };
                try { PrimeniPromene(job, stari, pp, promene, rucno, did, "SPISAK_KOLA", null); }
                finally { izvorUpisa = null; }
            }
            // RID po kolima: samo prazno polje aktivnih stavki te grupe
            var stavki = 0;
            foreach (var k in dobra.Where(k => BrojKolaUic.Cifre(k.Broj).Length == 12))
                stavki += IzvrsiBroj("UPDATE s SET RID = @r FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND t.Grupa = @g AND ISNULL(t.Zamenjena, 0) = 0"
                    + " AND LEFT(REPLACE(REPLACE(s.BrojKola, '-', ''), ' ', ''), 11) = @k AND (s.RID IS NULL OR LTRIM(s.RID) = '')", "@r", PodaciPosla.Skrati(k.Rid, 60), "@j", job, "@g", (byte)grupa, "@k", BrojKolaUic.Cifre(k.Broj).Substring(0, 11));
            if (stavki > 0) upisano.Add("RID za " + stavki + " kola");
            if (ponovo && upisano.Count == 0) return (job, grupa);
            var t = ime + ": posao " + job + ", grupa " + grupa + " – " + (upisano.Count > 0 ? "upisano samo u prazna polja: " + string.Join(", ", upisano) : "bez novih podataka")
                    + "; obrazac nije spisak kola (CIT 23), teretnica i mase nisu menjane (v3.8.4 A2, #67).";
            ishod.Interno.Add(t); ishod.Napomene.Add(t);
            if (upisano.Count > 0) { ishod.IzmenjenihPoslova++; Istorija(job, null, null, null, null, did, "SPISAK_KOLA", PodaciPosla.Skrati(t, 400)); }
            return (job, grupa);
        }
    }
}
