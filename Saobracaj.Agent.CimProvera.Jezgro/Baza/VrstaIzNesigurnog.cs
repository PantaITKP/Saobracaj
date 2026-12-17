using System;
using System.Linq;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.5.0 (A4.3, N28 – UID 3941 → posao 5813, Brazi → Subotica): vrsta posla je promenjena NEPOTPUN → TRANZIT i StanjeGrupe2 → NIJE_POTREBNA iz OCR strana
    /// pouzdanosti 0,71–0,73 sa nečitljivim uputnim („Bedgugen“), iako je 3919 za iste listove zaključio „nije tranzit“. Pravilo: nesigurno → samo INTERNO –
    /// vrsta posla i stanje grupa se ne menjaju iz nesigurno pročitanih rubrika; „većina listova“ samo iz pouzdano pročitanih otpravnih/uputnih.
    /// </summary>
    internal sealed partial class UpisUBazu
    {
        internal const int PragStaniceVrste = 85;

        /// <summary>Otpravna ili uputna lista nije pouzdano pročitana (nema stanice ili pouzdanost &lt; 85) – vrsta lista je nesigurna.</summary>
        internal static bool StaniceNesigurne(PodaciPosla p)
        {
            if (p == null) return false;
            foreach (var k in new[] { "OtpravnaID", "UputnaID" })
            {
                var o = p.Poreklo.LastOrDefault(x => x.Kolona == k);
                if (o == null || o.Vrednost == null || o.Pouzdanost < PragStaniceVrste) return true;
            }
            return false;
        }

        /// <summary>Promena vrste posla iz nesigurnih listova se ne prihvata kada prelazi u/iz TRANZIT ili DOMACI (dolazak ↔ tranzit, N28).</summary>
        internal static bool ZadrzatiVrstuPosla(string stara, string nova)
        {
            if (string.IsNullOrEmpty(stara) || string.IsNullOrEmpty(nova) || string.Equals(stara, nova, StringComparison.Ordinal)) return false;
            bool Posebna(string v) => v == "TRANZIT" || v == "DOMACI";
            return Posebna(stara) || Posebna(nova);
        }
    }
}
