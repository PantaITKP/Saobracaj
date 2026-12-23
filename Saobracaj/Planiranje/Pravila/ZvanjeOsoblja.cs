using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Saobracaj.Planiranje.Pravila
{
    // Mobile 020 (D): filter prikaza po zvanju (forme Turnusi i Osoblje). Grupa se određuje po šifri radnog mesta
    // (dbo.Delavci.DeSifDelMes → dbo.DelovnaMesta.DmSifra); filter važi samo za prikaz, plan i generator se ne menjaju.
    internal static class ZvanjeOsoblja
    {
        internal const string NazivMasinovodje = "Mašinovođe i pomoćnici mašinovođe", NazivOstalo = "Ostalo";

        // Šifre radnih mesta (dbo.DelovnaMesta, stanje 23.12.2026): 19 MAŠINOVOĐA, 10 MAŠINOVOĐA NA MANEVRI, 9 MAŠINOVOĐA OTVORENE PRUGE,
        // 20 MAŠINOVOĐA U SMEDEREVU, 31 PRIPRAVNIK MAŠINOVOĐA, 76 POMOC MASINOVODJE, 11 POMOĆNIK MAŠINOVOĐE - OTKAZANO,
        // 35 POMOĆNIK MAŠINOVOĐE - STARO, 77 PRIPRAVNIK POMOĆNIK MAŠINOVOĐE. Sve ostalo (i bez šifre) je „Ostalo“.
        internal static readonly int[] SifreMasinovodja = { 9, 10, 11, 19, 20, 31, 35, 76, 77 };
        private static readonly HashSet<int> skup = new HashSet<int>(SifreMasinovodja);

        internal static bool JeMasinovodja(int? sifra) { return sifra.HasValue && skup.Contains(sifra.Value); }

        // Zaposleni se prikazuje: mašinovođa / pomoćnik ako je uključena prva grupa, ostali ako je uključeno „Ostalo“.
        internal static bool Prikazi(int? sifra, bool masinovodje, bool ostalo) { return JeMasinovodja(sifra) ? masinovodje : ostalo; }

        internal static string Grupa(int? sifra) { return JeMasinovodja(sifra) ? NazivMasinovodje : NazivOstalo; }

        // Šifra iz kolone (int, smallint, tekst ili NULL).
        internal static int? Sifra(object v)
        {
            if (v == null || v is DBNull) return null;
            int x;
            return int.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out x) ? x : (int?)null;
        }
    }
}
