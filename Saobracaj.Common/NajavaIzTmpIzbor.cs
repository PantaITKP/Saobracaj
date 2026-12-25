using System;
using System.Collections.Generic;
using System.Linq;

namespace Saobracaj.Common
{
    /// <summary>Izbor korisnika kada su oba pravca posla uneta, a nijedan nije prebačen u najavu.</summary>
    public enum IzborPravca { Odustani = 0, Pravac1 = 1, Pravac2 = 2, Oba = 3 }

    /// <summary>Jedan pravac u pitanju „Koji pravac prebaciti?“ (relacija, broj kola, teretnica; razlog kada ne može da se prebaci).</summary>
    public sealed class PravacZaIzbor
    {
        public int Grupa;
        public string Opis = "";
        /// <summary>Prazno = može da se prebaci; inače zašto ne prolazi provere (dugme je sivo).</summary>
        public string Razlog = "";
        public bool Moze => string.IsNullOrEmpty(Razlog);
        public string Naziv => "Pravac " + Grupa;
    }

    /// <summary>
    /// CimProvera 3.8.3 (APP3): dugme „Prebaci u najavu“ – kada su oba pravca uneta i nijedan nije prebačen, korisnik bira pravac 1, pravac 2 ili oba.
    /// Kada je jedan već prebačen, prebacuje se drugi bez pitanja; jedan unet pravac, tranzit i domaći posao – bez pitanja. Bez baze (testovi NajavaIzTmpIzborTests).
    /// </summary>
    public static class NajavaIzTmpIzbor
    {
        /// <summary>
        /// Pravci za pitanje (oba, redom 1 i 2) ili prazna lista kada pitanja nema. „Unet“ i „prebačen“ su po <see cref="NajavaIzTmp.Grupe"/> (Prebacuje, NajavaID).
        /// </summary>
        /// <param name="grupe">Grupe posla.</param>
        /// <param name="opis">Relacija, broj kola i teretnica po grupi.</param>
        /// <param name="blokirane">Grupa → zašto ne prolazi provere.</param>
        public static List<PravacZaIzbor> Pitanje(IEnumerable<GrupaZaNajavu> grupe, Func<int, string> opis, IDictionary<int, string> blokirane)
        {
            var g = (grupe ?? Enumerable.Empty<GrupaZaNajavu>()).ToList();
            var unete = g.Where(x => x.Prebacuje && !x.NajavaID.HasValue).OrderBy(x => x.Grupa).ToList();
            if (unete.Count != 2 || g.Any(x => x.NajavaID.HasValue)) return new List<PravacZaIzbor>();
            return unete.Select(x => new PravacZaIzbor
            {
                Grupa = x.Grupa,
                Opis = opis?.Invoke(x.Grupa) ?? x.Opis,
                Razlog = blokirane != null && blokirane.TryGetValue(x.Grupa, out var r) ? (string.IsNullOrEmpty(r) ? "ne prolazi provere" : r) : "",
            }).ToList();
        }

        /// <summary>„Oba pravca“ je moguće samo kada oba prolaze provere.</summary>
        public static bool MozeOba(IEnumerable<PravacZaIzbor> pravci) { var l = pravci.ToList(); return l.Count == 2 && l.All(x => x.Moze); }

        /// <summary>Izabrane grupe; odustajanje ili pravac koji ne prolazi provere = nijedna.</summary>
        public static HashSet<int> Izabrane(IEnumerable<PravacZaIzbor> pravci, IzborPravca izbor)
        {
            var l = pravci.ToList();
            if (izbor == IzborPravca.Odustani || izbor == IzborPravca.Oba && !MozeOba(l)) return new HashSet<int>();
            return new HashSet<int>(l.Where(x => x.Moze && (izbor == IzborPravca.Oba || x.Grupa == (int)izbor)).Select(x => x.Grupa));
        }

        /// <summary>Poruka posle upisa jednog pravca, ili prazno kada su izabrana oba (za pravac koji ne prolazi provere forma već piše razlog).</summary>
        public static string PorukaPreostali(IEnumerable<PravacZaIzbor> pravci, ICollection<int> izabrane) =>
            string.Join("\n", pravci.Where(x => x.Moze && !izabrane.Contains(x.Grupa)).Select(x => x.Naziv + " nije prebačen – ponovni klik ga prebacuje."));
    }
}
