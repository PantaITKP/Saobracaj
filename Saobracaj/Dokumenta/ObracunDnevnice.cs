using System;

namespace Saobracaj.Dokumenta
{
    // Pravila obracuna smene. Bez baze i forme, da mogu da se provere posebno.
    public static class ObracunDnevnice
    {
        // Osnovice poludnevnice od 01.01.2027 (uvecane za 10%), pri koeficijentu 100.
        public const decimal Poludnevnica = 30.25m;
        public const decimal PoludnevnicaPregledac = 35.75m;

        // Smena duza od ovoga nosi punu dnevnicu (dve poludnevnice).
        public const decimal GranicaSati = 7m;

        // Iznad ovog iznosa dispecer dobija upozorenje.
        public const decimal PragUpozorenja = 120m;

        public const int VrstaDnevnica = 43;

        public static decimal Stavka(decimal sati, decimal brojVagona, decimal cena, decimal fiksnaCena, decimal koeficijent)
        {
            return sati * cena * koeficijent / 100m + fiksnaCena + brojVagona * cena * koeficijent / 100m;
        }

        public static decimal Zagarantovano(bool pregledac, decimal sati, decimal koeficijent)
        {
            decimal osnovica = pregledac ? PoludnevnicaPregledac : Poludnevnica;
            if (sati > GranicaSati)
                osnovica *= 2;

            return Zaokruzi(osnovica * koeficijent / 100m);
        }

        public static decimal Zarada(decimal vrednost, bool pravoDnevnice, bool pregledac, decimal sati, decimal koeficijent)
        {
            if (!pravoDnevnice)
                return Zaokruzi(vrednost);

            return Math.Max(Zaokruzi(vrednost), Zagarantovano(pregledac, sati, koeficijent));
        }

        public static decimal Zaokruzi(decimal iznos)
        {
            return Math.Round(iznos, 2, MidpointRounding.AwayFromZero);
        }
    }
}
