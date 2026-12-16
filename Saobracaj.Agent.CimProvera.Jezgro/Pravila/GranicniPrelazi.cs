using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Agent.CimProvera.Pravila
{
    /// <summary>
    /// v3.4.0 (A12, odluka korisnika 16.12. t. 7 „popuni i koristi“, R-L543): tabela graničnih prelaza Srbije – zamenljiv fajl pravila\granicni_prelazi.csv
    /// (StanicaID;Naziv;Zemlja;Pravac;PrevoznikSuseda;Poslova;Napomena). Koristi se samo kada r13/r57/r50 ne daju Stanica1/Stanica3 (#105 ostaje prvi izvor):
    /// granica se izvodi iz zemlje otpravne (ulaz) / uputne (izlaz) kada je ta zemlja susedna i ima tačno jedan prelaz, ili tačno jedan prelaz sa poslovima
    /// u dosadašnjim poslovima (kolona Poslova &gt; 0). Inače ništa (kandidati za INTERNO).
    /// </summary>
    internal static class GranicniPrelazi
    {
        internal sealed class Prelaz
        {
            public int StanicaId; public string Naziv = ""; public string Zemlja = ""; public string Pravac = ""; public string PrevoznikSuseda = ""; public int Poslova;
        }

        internal static string FajlPrelaza = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? "", "pravila", "granicni_prelazi.csv");
        private static List<Prelaz> prelazi;

        /// <summary>Ponovno čitanje (testovi) – ili zadata lista umesto fajla.</summary>
        internal static void Osvezi(List<Prelaz> zadato = null) { prelazi = zadato; }

        internal static List<Prelaz> Svi()
        {
            if (prelazi != null) return prelazi;
            var l = new List<Prelaz>();
            try
            {
                if (System.IO.File.Exists(FajlPrelaza))
                    foreach (var red in System.IO.File.ReadAllLines(FajlPrelaza, System.Text.Encoding.UTF8))
                    {
                        var c = red.Split(';');
                        if (c.Length < 3 || !int.TryParse(c[0].Trim(), out var id)) continue;
                        l.Add(new Prelaz
                        {
                            StanicaId = id, Naziv = c[1].Trim(), Zemlja = NormZemlja(c[2]),
                            Pravac = c.Length > 3 ? c[3].Trim() : "", PrevoznikSuseda = c.Length > 4 ? c[4].Trim() : "",
                            Poslova = c.Length > 5 && int.TryParse(c[5].Trim(), out var n) ? n : 0,
                        });
                    }
            }
            catch (Exception) { /* bez tabele – granica se ne izvodi */ }
            prelazi = l;
            return l;
        }

        /// <summary>Oznaka zemlje kao u OP_Stanice (BiH/FBi → BA, ME → MNE, MKD → MK).</summary>
        internal static string NormZemlja(string z)
        {
            var x = Baza.Sifarnici.DrzavaStanice(z ?? "");
            switch (x) { case "ME": case "CG": return "MNE"; case "MKD": return "MK"; default: return x; }
        }

        /// <summary>
        /// Prelaz prema susednoj zemlji: tačno jedan u tabeli, ili tačno jedan sa poslovima. Vraća (prelaz, null) ili (null, opis kandidata) – null/null kada zemlja nije susedna.
        /// </summary>
        internal static (Prelaz prelaz, string kandidati) ZaZemlju(string zemlja)
        {
            var z = NormZemlja(zemlja);
            if (z.Length == 0 || z == "SRB") return (null, null);
            var kand = Svi().Where(x => x.Zemlja == z).ToList();
            if (kand.Count == 0) return (null, null);
            if (kand.Count == 1) return (kand[0], null);
            var saPoslovima = kand.Where(x => x.Poslova > 0).ToList();
            if (saPoslovima.Count == 1) return (saPoslovima[0], null);
            return (null, string.Join(", ", kand.Select(x => x.StanicaId + " " + x.Naziv + " (" + x.Poslova + ")")));
        }
    }
}
