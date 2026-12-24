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
            ishod.Interno.Add("Samo CIT 23 (" + s.Kola.Count + " kola" + (SvaKola31(s) ? ", kola 31 – CIM nije potreban" : "") + "): spisak upisan kao grupa 2 (odlazak) posla " + jobId
                              + " – " + kako + (promene.Count > 0 ? "; " + string.Join(", ", promene) : "") + "." + (SvaKola31(s) ? "" : " Nedostaje CIM/CUV za odlazak – proveriti."));
        }
    }
}
