using System;
using System.Globalization;

namespace Saobracaj.Planiranje.Pravila
{
    // Krsne slave (OP_068): unos datuma „DD.MM“, tekst datuma slave i provera reda šifarnika (isto pravilo kao CK_OP_Slava_Datum).
    // Datum pokretne slave računa baza (planiranje.OP_fDatumSlave: pravoslavni Uskrs + pomak iz OP_SlavaPokretna).
    internal static class KrsnaSlava
    {
        private static readonly CultureInfo Srpski = CultureInfo.GetCultureInfo("sr-Latn-RS");

        // Dan i mesec koji postoje svake godine (29.02. nije dozvoljen – slava mora pasti svake godine).
        internal static bool IspravanDatum(int dan, int mesec)
        {
            if (mesec < 1 || mesec > 12 || dan < 1) return false;
            int najvise = mesec == 2 ? 28 : mesec == 4 || mesec == 6 || mesec == 9 || mesec == 11 ? 30 : 31;
            return dan <= najvise;
        }

        // „19.12“, „19.12.“, „19/12“, „19-12“, „1.5“ → dan i mesec; razmaci se zanemaruju.
        internal static bool ParsirajDanMesec(string tekst, out int dan, out int mesec)
        {
            dan = mesec = 0;
            if (string.IsNullOrWhiteSpace(tekst)) return false;
            string s = tekst.Trim().Replace(" ", "").TrimEnd('.').Replace('/', '.').Replace('-', '.').Replace(',', '.');
            string[] delovi = s.Split('.');
            if (delovi.Length != 2) return false;
            if (!int.TryParse(delovi[0], NumberStyles.None, CultureInfo.InvariantCulture, out dan)) return false;
            if (!int.TryParse(delovi[1], NumberStyles.None, CultureInfo.InvariantCulture, out mesec)) return false;
            return IspravanDatum(dan, mesec);
        }

        internal static string DanMesec(int dan, int mesec)
        {
            return dan.ToString("00", CultureInfo.InvariantCulture) + "." + mesec.ToString("00", CultureInfo.InvariantCulture);
        }

        // Tekst kolone „Datum“: „19.12“ za nepokretnu; „pokretna – ove godine 04.04.“ za pokretnu (datumOveGodine iz baze).
        internal static string TekstDatuma(int? dan, int? mesec, string pokretna, DateTime? datumOveGodine)
        {
            if (dan.HasValue && mesec.HasValue && string.IsNullOrWhiteSpace(pokretna)) return DanMesec(dan.Value, mesec.Value);
            if (!string.IsNullOrWhiteSpace(pokretna))
                return "pokretna – ove godine " + (datumOveGodine.HasValue ? datumOveGodine.Value.ToString("dd.MM.", Srpski) : "?");
            return "";
        }

        // Provera reda šifarnika pre upisa; poruka greške ili null.
        internal static string Proveri(string naziv, int? dan, int? mesec, string pokretna)
        {
            if (string.IsNullOrWhiteSpace(naziv)) return "Unesite naziv slave.";
            if (naziv.Trim().Length > 100) return "Naziv slave može imati najviše 100 znakova.";
            bool imaDatum = dan.HasValue || mesec.HasValue;
            bool imaPokretnu = !string.IsNullOrWhiteSpace(pokretna);
            if (imaDatum && imaPokretnu) return "Slava ima ili datum (DD.MM) ili pokretni praznik, ne oba.";
            if (!imaDatum && !imaPokretnu) return "Unesite datum slave (DD.MM) ili izaberite pokretni praznik.";
            if (imaDatum && (!dan.HasValue || !mesec.HasValue || !IspravanDatum(dan.Value, mesec.Value)))
                return "Datum slave mora biti dan i mesec koji postoje svake godine (DD.MM; 29.02. nije dozvoljen).";
            return null;
        }
    }
}
