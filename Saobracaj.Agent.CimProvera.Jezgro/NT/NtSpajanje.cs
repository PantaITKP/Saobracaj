using System;
using System.Collections.Generic;
using System.Linq;

namespace Saobracaj.Agent.CimProvera.NT
{
    /// <summary>Podaci pošiljke za odluku o spajanju.</summary>
    internal sealed class NtPosiljkaZaSpajanje
    {
        public int ID;
        public string Jedinica, Pozicija;
        public int? IDNajave;
        public bool Rucno;                                   // Pregledano ili JobRucno – korisnik je već radio sa pošiljkom
        public List<string> LRN = new List<string>();        // LRN pošiljke i svih njenih NT dokumenata
    }

    /// <summary>
    /// NT1 deo 2, tačka 7 (UID 2378 / 2587 / 3078, pošiljke 473 i 474): isti fajlovi jednog maila su u dve pošiljke jer je ranija pošiljka otvorena
    /// bez zajedničkog ključa (prave fakture bez jedinice, „These should be the right invoices“). Mail koji nosi fajlove obe pošiljke ih povezuje –
    /// pošiljke se spajaju, ali samo bez sukoba: ista jedinica / pozicija / ID najave / LRN (ili prazno) i nijedna nije ručno pregledana ili ručno vezana.
    /// Sa sukobom se ne spaja, a poznat dokument se ne kopira u drugu pošiljku (nikad isti dokument u dve pošiljke).
    /// </summary>
    internal static class NtSpajanje
    {
        /// <summary>Ciljna pošiljka (ona sa NT-om, inače najnovija) ili 0 uz razlog kada spajanje nije dozvoljeno.</summary>
        public static int Odluci(IList<NtPosiljkaZaSpajanje> p, out string razlog)
        {
            razlog = null;
            if (p == null || p.Count < 2) { razlog = "manje od dve pošiljke"; return 0; }
            if (p.Any(x => x.Rucno)) { razlog = "ručno pregledana ili ručno vezana pošiljka (" + string.Join(", ", p.Where(x => x.Rucno).Select(x => x.ID)) + ")"; return 0; }
            string Sukob(string ime, IEnumerable<string> v)
            {
                var r = v.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim().ToUpperInvariant()).Distinct().ToList();
                return r.Count > 1 ? ime + " " + string.Join(" / ", r) : null;
            }
            razlog = Sukob("jedinica", p.Select(x => NtPosiljke.Norm(x.Jedinica)))
                  ?? Sukob("pozicija", p.Select(x => x.Pozicija))
                  ?? Sukob("ID najave", p.Select(x => x.IDNajave?.ToString()))
                  ?? Sukob("LRN", p.SelectMany(x => x.LRN));
            if (razlog != null) return 0;
            var saNt = p.Where(x => x.LRN.Any(l => !string.IsNullOrWhiteSpace(l))).ToList();
            return (saNt.Count > 0 ? saNt : p.ToList()).Max(x => x.ID);
        }
    }
}
