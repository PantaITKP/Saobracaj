using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.3.4 (H, odluka korisnika 1.12., UID 1778 „ID 484“): mail sa samo CIT 23 (spisak kola) bez CIM/CUV. Kola 31 (RIV/TEN, CIM nije potreban – poželjan je):
    /// agent traži posao kojim su ta kola ušla u zemlju (dolazak sa CIM-om) i dopunjuje ga drugim smerom (grupa 2) iz CIT 23 – stanice iz zaglavlja spiska
    /// (otpravna = Stanica2 / uputna dolaska, uputna = otpravna dolaska, prelazni put → izlazna granica), tara po kolima, neto 0, redosled kola iz CIT 23.
    /// Kada kola posla nisu poznata: znaci su stanice (otpravna CIT 23 = Stanica2 posla, uputna CIT 23 = otpravna posla) i šifra stanice iz r62 CIT 23.
    /// Teretnica bez posla uvek ide uz INTERNO obaveštenje (nikad tiho).
    /// </summary>
    internal sealed partial class UpisUBazu
    {
        /// <summary>Sva kola spiska počinju sa 31 (RIV/TEN – CIM nije potreban za samo CIT 23).</summary>
        internal static bool SvaKola31(SpisakKola s) =>
            s != null && s.Kola.Count > 0 && s.Kola.Select(k => BrojKolaUic.Cifre(k.Broj)).Where(x => x.Length == 12).All(x => x.StartsWith("31", StringComparison.Ordinal));

        /// <summary>
        /// v3.3.4 (H2): posao kojim su kola ušla (grupa 1 STIGLA, grupa 2 CEKA), kada kola nisu za poređenje: uputna CIT 23 = otpravna posla, i otpravna CIT 23
        /// (ili šifra stanice iz r62 CIT 23) = Stanica2 / uputna posla. Tačno jedan kandidat → ID; inače null i opis kandidata.
        /// </summary>
        private int? PosaoUlaskaPoStanicama(SpisakKola s, out string opis)
        {
            opis = "";
            if (pk == null || !ImaKolonu("tmpJobs", "StanjeGrupe1")) return null;
            var otp = string.IsNullOrWhiteSpace(s.OtpravnaTekst) ? null : pk.Stanica(s.OtpravnaTekst);
            var up = string.IsNullOrWhiteSpace(s.UputnaTekst) ? null : pk.Stanica(s.UputnaTekst);
            var kod62 = Regex.Replace(s.R62?.Zemlja ?? "", @"\D", "") + Regex.Replace(s.R62?.Stanica ?? "", @"\D", "");
            var po62 = kod62.Length >= 7 ? pk.StaniceSaKodom(kod62) : new List<int>();
            var otpIds = new HashSet<int>(po62.Select(x => GlavnaStanica(x) ?? x));
            if (otp?.Id != null && otp.Pouzdanost >= 85) otpIds.Add(GlavnaStanica(otp.Id) ?? otp.Id.Value);
            if (!(up?.Id != null && up.Pouzdanost >= 85) || otpIds.Count == 0)
            {
                opis = "stanice spiska nisu prepoznate (otpravna „" + s.OtpravnaTekst + "“, uputna „" + s.UputnaTekst + "“)";
                return null;
            }
            var kolaS = s.Kola.Select(k => BrojKolaUic.Cifre(k.Broj)).Where(x => x.Length == 12).ToList();
            var kand = new List<int>();
            foreach (var j in Kolona("SELECT ID FROM planiranje.tmpJobs WHERE StanjeGrupe1 = 'STIGLA' AND StanjeGrupe2 = 'CEKA' AND OtpravnaID = @u" + Iz(), "@u", up.Id.Value).Select(int.Parse))
            {
                var r = Red("SELECT Stanica2ID, UputnaID FROM planiranje.tmpJobs WHERE ID = @j", "@j", j);
                var st2 = r["Stanica2ID"] is int a ? GlavnaStanica(a) : null; var upJ = r["UputnaID"] is int b ? GlavnaStanica(b) : null;
                if (!(st2.HasValue && otpIds.Contains(st2.Value)) && !(upJ.HasValue && otpIds.Contains(upJ.Value))) continue;
                // kola posla poznata, a pretežno različita – drugi voz
                var kolaJ = KolaPosla(j);
                if (kolaJ.Count > 0 && kolaS.Count > 0 && UdeoIstihKola(kolaJ, kolaS) < 0.2) continue;
                kand.Add(j);
            }
            if (kand.Count == 1) { opis = "otpravna spiska = Stanica2/uputna posla, uputna spiska = otpravna posla (" + MestoStanice(up.Id) + ")"; return kand[0]; }
            opis = kand.Count == 0 ? "nema posla sa dolaskom u " + string.Join("/", otpIds.Select(x => MestoStanice(x))) + " iz " + MestoStanice(up.Id)
                                   : "više kandidata: " + string.Join(", ", kand);
            return null;
        }

        /// <summary>
        /// v3.3.8 (W5, odluka 1.12.): posao kojim su kola spiska ušla – po brojevima kola: otvoren posao (grupa 1 STIGLA, grupa 2 CEKA) čije aktivne teretnice
        /// imaju ≥ 80 % kola spiska. Tačno jedan → ID; inače null i opis (i zatvoreni poslovi sa istim kolima, za INTERNO).
        /// </summary>
        private int? PosaoUlaskaPoKolima(SpisakKola s, out string opis)
        {
            opis = "po brojevima kola: nema posla sa tim kolima";
            var kola = s.Kola.Select(k => BrojKolaUic.ZaTeretnicu(k.Broj)).Where(x => x.Length > 0).Distinct().ToList();
            if (kola.Count == 0 || !ImaKolonu("tmpJobs", "StanjeGrupe1")) return null;
            var poPoslu = new Dictionary<int, (int n, string stanje)>();
            foreach (var deo in Enumerable.Range(0, (kola.Count + 49) / 50).Select(i => kola.Skip(i * 50).Take(50).ToList()))
            {
                var arg = new List<object>();
                for (int i = 0; i < deo.Count; i++) { arg.Add("@k" + i); arg.Add(deo[i]); }
                foreach (var red in Kolona("SELECT CAST(t.JobID AS varchar(12)) + '|' + ISNULL(j.StanjeGrupe1, '') + '/' + ISNULL(j.StanjeGrupe2, '') + '|' + s.BrojKola FROM planiranje.tmpTeretnicaStavke s"
                         + " JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice JOIN planiranje.tmpJobs j ON j.ID = t.JobID WHERE ISNULL(t.Zamenjena, 0) = 0 AND s.BrojKola IN ("
                         + string.Join(",", Enumerable.Range(0, deo.Count).Select(i => "@k" + i)) + ")" + Iz("j") + Aktivan("j"), arg.ToArray()).Distinct())
                {
                    var x = red.Split('|');
                    if (x.Length < 3 || !int.TryParse(x[0], out var j)) continue;
                    poPoslu.TryGetValue(j, out var v);
                    poPoslu[j] = (v.n + 1, x[1]);
                }
            }
            var otvoreni = poPoslu.Where(kv => kv.Value.stanje == "STIGLA/CEKA" && kv.Value.n >= 0.8 * kola.Count).Select(kv => kv.Key).ToList();
            if (otvoreni.Count == 1) { opis = "po brojevima kola: " + poPoslu[otvoreni[0]].n + "/" + kola.Count + " kola su u poslu " + otvoreni[0] + " (dolazak)"; return otvoreni[0]; }
            if (poPoslu.Count > 0)
                opis = "po brojevima kola: " + string.Join(", ", poPoslu.OrderByDescending(kv => kv.Value.n).Take(4).Select(kv => "posao " + kv.Key + " " + kv.Value.n + "/" + kola.Count + " kola (" + kv.Value.stanje + ")"))
                       + (otvoreni.Count > 1 ? " – više otvorenih poslova" : " – nijedan nije otvoren dolazak");
            return null;
        }

        /// <summary>
        /// v3.6.0 (A16 N35, C1): posao (aktivan, ne pripojen) čije aktivne teretnice imaju ≥ 80 % kola spiska, kada kola spiska nisu u poslu <paramref name="osim"/>
        /// (manje od 20 %); tačno jedan → ID, inače null.
        /// </summary>
        private int? PosaoAktivnihKolaSpiska(SpisakKola s, int? osim)
        {
            var kola = s.Kola.Select(k => BrojKolaUic.ZaTeretnicu(k.Broj)).Where(x => x.Length > 0).Distinct().ToList();
            if (kola.Count < 2) return null;
            var poPoslu = new Dictionary<int, HashSet<string>>();
            foreach (var deo in Enumerable.Range(0, (kola.Count + 49) / 50).Select(i => kola.Skip(i * 50).Take(50).ToList()))
            {
                var arg = new List<object>();
                for (int i = 0; i < deo.Count; i++) { arg.Add("@k" + i); arg.Add(deo[i]); }
                foreach (var red in Kolona("SELECT CAST(t.JobID AS varchar(12)) + '|' + s.BrojKola FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice"
                         + " JOIN planiranje.tmpJobs j ON j.ID = t.JobID WHERE ISNULL(t.Zamenjena, 0) = 0 AND s.BrojKola IN (" + string.Join(",", Enumerable.Range(0, deo.Count).Select(i => "@k" + i)) + ")"
                         + Iz("j") + Aktivan("j"), arg.ToArray()))
                {
                    var x = red.Split('|');
                    if (x.Length < 2 || !int.TryParse(x[0], out var j)) continue;
                    if (!poPoslu.TryGetValue(j, out var hs)) poPoslu[j] = hs = new HashSet<string>();
                    hs.Add(x[1]);
                }
            }
            // samo preusmeravanje: posao po niti / dosijeu već ima svoja (druga) kola – inače (nema posla ili posao bez kola) važi postojeće pravilo (šatl, raniji obrt)
            if (!osim.HasValue || KolaPosla(osim.Value).Count < 2) return null;
            // zlatni 3735 (EMU 04/05: ista vozila kao aktivna teretnica posla EMU train 03): posao lista bez sopstvene aktivne teretnice dobija spisak svog lista –
            // preusmerava se samo kada bi spisak postao DRUGA aktivna teretnica posla (N36: 5812 već ima teretnicu 6189 sa 18 drugih kola)
            if (Convert.ToInt32(Skalar("SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(s.Otkacena, 0) = 0", "@j", osim.Value)) < 2) return null;
            if (poPoslu.TryGetValue(osim.Value, out var uOsim) && uOsim.Count >= 0.2 * kola.Count) return null;
            var kand = poPoslu.Where(kv => kv.Key != osim && kv.Value.Count >= 0.8 * kola.Count).Select(kv => kv.Key).ToList();
            // v3.8.3 (B1, UID 5133): ista kola u poslu suprotnog smera (natovaren voz pre praznog povratka) nisu razlog za preusmeravanje
            kand.RemoveAll(x => PosloviSuprotnogSmera(x, osim.Value));
            if (kand.Count != 1) return null;
            // code-review 3.6.0: posao ranijeg obrta (šatl, ista kola svake nedelje) nije kandidat – poslednji dokumenti oba posla najviše ObrtDrugiDana dana razmaka
            DateTime? Poslednji(int j) => Skalar("SELECT MAX(Primljeno) FROM planiranje.tmpDokument WHERE JobID = @j" + Iz(), "@j", j) as DateTime?;
            var dk = Poslednji(kand[0]); var dO = Poslednji(osim.Value);
            if (!KandidatTekucegObrta(dk, dO)) return null;
            return kand[0];
        }

        /// <summary>
        /// v3.8.3 (R-L692, UID 4900: K-200 voza 306, 24 kola posla 4835 → posao 3471 voza 285, čiji je poslednji dokument 7 dana stariji): samo STARIJI kandidat
        /// je raniji obrt; kandidat sa novijim dokumentima od posla maila je tekući obrt.
        /// </summary>
        internal static bool KandidatTekucegObrta(DateTime? kandidat, DateTime? posaoMaila) =>
            kandidat.HasValue && posaoMaila.HasValue && (posaoMaila.Value - kandidat.Value).TotalDays <= ObrtDrugiDana;

        /// <summary>
        /// v3.3.4 (H1): posle upisa spiska kao grupe 2 posla (samo CIT 23, bez tovarnog lista u mailu) – uputna posla = uputna CIT 23 kada je uputna posla bila
        /// odredište dolaska (= Stanica2) ili prazna; ručno menjana polja se ne diraju. INTERNO obaveštenje.
        /// </summary>
        private void DopunaOdlaskaIzSpiska(int jobId, int tid, SpisakKola s, int? dokId, string kako, IshodUpisa ishod)
        {
            var g = Skalar("SELECT Grupa FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", tid);
            if (!(g is byte gb && gb == 2)) return;
            var stari = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", jobId);
            var rucno = Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", jobId);
            var up = string.IsNullOrWhiteSpace(s.UputnaTekst) ? null : pk?.Stanica(s.UputnaTekst);
            var promene = new List<string>();
            if (up?.Id != null && up.Pouzdanost >= 85 && !rucno.Contains("UputnaID"))
            {
                var upStara = stari["UputnaID"] as int?; var st2 = stari["Stanica2ID"] as int?;
                if (!upStara.HasValue || upStara == st2)
                {
                    var p = new PodaciPosla(); up.Tekst = "CIT 23 – uputna stanica: " + s.UputnaTekst;
                    p.Postavi("UputnaID", up, "spisak kola (CIT 23) – uputna odlaska", "spisak");
                    // uputna dolaska (= Stanica2) je bila samo odredište grupe 1 – po modelu uputna posla je uputna odlaska (kao 3.3.1 A pri spajanju)
                    var stari2 = new Dictionary<string, object>(stari, StringComparer.OrdinalIgnoreCase) { ["UputnaID"] = null };
                    PrimeniPromene(jobId, stari2, p, new List<string> { "UputnaID" }, rucno, dokId, "SPISAK_KOLA", null);
                    promene.Add("uputna " + MestoStanice(up.Id));
                }
            }
            // v3.3.8 (C3, UID 2785 – SŽ „Poročilo o prehodu … 47586“ opisano kao „Samo CIT 23 … nedostaje CIM/CUV“, a posao ima CIM): vrsta po naslovu/obrascu,
            // „nedostaje CIM“ samo kada grupa 2 posla zaista nema tovarni list
            var ime = dokId.HasValue ? Skalar("SELECT ISNULL(ImeFajla, '') + ' ' + ISNULL(Naslov, '') FROM planiranje.tmpDokument WHERE ID = @d", "@d", dokId.Value) as string ?? "" : "";
            var vrsta = SpisakPredaje(ime) ? "Spisak predaje" : "Samo CIT 23";
            var imaList = ZapisiTl(jobId).Values.Any(z => z.GrupaPosla == 2);
            // v3.3.8 (C3): broj voza iz spiska predaje je događaj BROJ_VOZA posla (grupa 2)
            if (SpisakPredaje(ime) && BrojVozaPredaje(ime) is string bv && Skalar("SELECT OBJECT_ID(N'planiranje.tmpJobsDogadjaj', N'U')") != null
                && Skalar("SELECT TOP 1 ID FROM planiranje.tmpJobsDogadjaj WHERE JobID = @j AND Tip = 'BROJ_VOZA' AND Vrednost = @v", "@j", jobId, "@v", bv) == null)
            {
                var saGrupom = ImaKolonu("tmpJobsDogadjaj", "Grupa");
                Izvrsi("INSERT planiranje.tmpJobsDogadjaj (JobID, DokumentID, Tip, Vrednost, Recenica, Pouzdanost" + (saGrupom ? ", Grupa" : "") + ") VALUES (@j, @d, 'BROJ_VOZA', @v, @r, 90"
                       + (saGrupom ? ", 2" : "") + ")", "@j", jobId, "@d", (object)dokId ?? DBNull.Value, "@v", bv, "@r", N("spisak predaje: " + ime.Trim(), 1000));
                promene.Add("broj voza " + bv + " (događaj)");
            }
            ishod.Interno.Add(vrsta + " (" + s.Kola.Count + " kola" + (SvaKola31(s) ? ", kola 31 – CIM nije potreban" : "") + "): spisak upisan kao grupa 2 (odlazak) posla " + jobId
                              + " – " + kako + (promene.Count > 0 ? "; " + string.Join(", ", promene) : "") + "." + (SvaKola31(s) || imaList ? "" : " Nedostaje CIM/CUV za odlazak – proveriti."));
        }

        /// <summary>v3.3.8 (C3): broj voza iz naslova / imena spiska predaje – poslednji samostalan broj od 5 cifara („Poročilo o prehodu … 47586“); null kada ga nema.</summary>
        internal static string BrojVozaPredaje(string tekst)
        {
            var ms = Regex.Matches(tekst ?? "", @"(?<!\d|\d[.,/:-])\d{5}(?!\d|[.,/:-]\d)");
            return ms.Count > 0 ? ms[ms.Count - 1].Value : null;
        }

        /// <summary>v3.3.8 (C3): spisak predaje / primopredaje kola na granici (SŽ „Poročilo o prehodu“, „Wagenübergabenachweis“, handover) – višejezično.</summary>
        internal static bool SpisakPredaje(string tekst) =>
            System.Text.RegularExpressions.Regex.IsMatch(Saobracaj.Common.Text.TekstUtil.Kljuc(tekst ?? ""), @"porocilo o prehodu|wagen ?ubergabe|ubergabenachweis|handover|hand over|take ?over|primopredaj|predaj\p{L}* kola|atadasi|predavan");
    }
}
