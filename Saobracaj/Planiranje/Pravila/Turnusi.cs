using System;
using System.Collections.Generic;
using System.Linq;

namespace Saobracaj.Planiranje.Pravila
{
    internal sealed class TurnusPodaci
    {
        internal TimeSpan Pocetak;
        internal int TrajanjeMin;
        internal int DanaRada;
        internal int DanaOdmora;
        internal bool Nocna;
        // Pravilo 8.8a: oznake dana (D dnevna, N noćna, - slobodan) odvojene zarezom, npr. „D,N,-,-“; prazno = DanaRada/DanaOdmora.
        internal string Obrazac;
    }

    internal sealed class SmenaDana
    {
        internal DateTime Datum;
        internal string Vrsta;
        internal DateTime? Od;
        internal DateTime? Do;
    }

    // Pravilo 8.8: dan d je radni ako je (d - Od) mod (DanaRada + DanaOdmora) < DanaRada.
    // Pravilo 8.8a: turnus sa obrascem daje oznaku dana ((d - Od) mod n) iz obrasca; Od je prvi dan obrasca (prva dnevna).
    internal static class Turnusi
    {
        internal const int NajviseDanaObrasca = 31;

        internal static bool JeRadni(DateTime dan, DateTime pocetakCiklusa, int danaRada, int danaOdmora)
        {
            int ciklus = danaRada + danaOdmora;
            if (ciklus <= 0) return false;
            int razlika = (dan.Date - pocetakCiklusa.Date).Days;
            int ostatak = ((razlika % ciklus) + ciklus) % ciklus;
            return ostatak < danaRada;
        }

        // Oznake obrasca („D,N,-,-“ → D, N, -, -); null ako obrazac nije ispravan (isto pravilo kao CK_OP_Turnus_Obrazac).
        internal static char[] Oznake(string obrazac)
        {
            string greska;
            return Proveri(obrazac, out greska) ? obrazac.Split(',').Select(o => o[0]).ToArray() : null;
        }

        internal static bool Proveri(string obrazac, out string greska)
        {
            greska = null;
            if (string.IsNullOrEmpty(obrazac)) { greska = "Obrazac je prazan."; return false; }
            string[] delovi = obrazac.Split(',');
            if (delovi.Length > NajviseDanaObrasca) { greska = "Obrazac ima " + delovi.Length + " dana, a najviše je " + NajviseDanaObrasca + "."; return false; }
            for (int i = 0; i < delovi.Length; i++)
                if (delovi[i].Length != 1 || "DN-".IndexOf(delovi[i][0]) < 0)
                {
                    greska = "Dan " + (i + 1) + " obrasca je „" + delovi[i] + "“; dozvoljeno je D (dnevna), N (noćna) ili - (slobodan), odvojeno zarezom.";
                    return false;
                }
            return true;
        }

        // Oznaka dana d u obrascu koji počinje danom pocetak.
        internal static char OznakaDana(char[] oznake, DateTime pocetak, DateTime dan)
        {
            int n = oznake.Length;
            int razlika = (dan.Date - pocetak.Date).Days;
            return oznake[((razlika % n) + n) % n];
        }

        internal static IEnumerable<SmenaDana> Smene(TurnusPodaci t, DateTime dodelaOd, DateTime? dodelaDo, DateTime periodOd, DateTime periodDo)
        {
            DateTime prvi = periodOd.Date > dodelaOd.Date ? periodOd.Date : dodelaOd.Date;
            DateTime poslednji = dodelaDo.HasValue && dodelaDo.Value.Date < periodDo.Date ? dodelaDo.Value.Date : periodDo.Date;
            char[] oznake = string.IsNullOrEmpty(t.Obrazac) ? null : Oznake(t.Obrazac);
            if (!string.IsNullOrEmpty(t.Obrazac) && oznake == null)
                throw new InvalidOperationException("Obrazac turnusa „" + t.Obrazac + "“ nije ispravan.");
            for (DateTime d = prvi; d <= poslednji; d = d.AddDays(1))
            {
                if (oznake != null)
                {
                    char o = OznakaDana(oznake, dodelaOd, d);
                    if (o == '-') { yield return new SmenaDana { Datum = d, Vrsta = "SLOBODAN" }; continue; }
                    // Noćna počinje kad se dnevna završi (07:00 + 12 h = 19:00) i traje isto toliko.
                    DateTime pocetak = d + t.Pocetak + (o == 'N' ? TimeSpan.FromMinutes(t.TrajanjeMin) : TimeSpan.Zero);
                    yield return new SmenaDana { Datum = d, Vrsta = o == 'N' ? "NOCNA" : "DNEVNA", Od = pocetak, Do = pocetak.AddMinutes(t.TrajanjeMin) };
                    continue;
                }
                if (!JeRadni(d, dodelaOd, t.DanaRada, t.DanaOdmora))
                {
                    yield return new SmenaDana { Datum = d, Vrsta = "SLOBODAN" };
                    continue;
                }
                DateTime od = d + t.Pocetak;
                yield return new SmenaDana { Datum = d, Vrsta = t.Nocna ? "NOCNA" : "DNEVNA", Od = od, Do = od.AddMinutes(t.TrajanjeMin) };
            }
        }
    }
}
