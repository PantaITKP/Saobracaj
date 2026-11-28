using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Saobracaj.Agent.CimProvera.Citanje;

namespace Saobracaj.Agent.CimProvera
{
    /// <summary>
    /// v3.2 (PROMPT_v3.2 tačka 0.2): unos Claude API ključa na laptopu, pod nalogom korisnika.
    /// <c>Saobracaj.Agent.CimProvera.exe --postavi-api-kljuc</c>: skriveni unos (ništa se ne prikazuje) → DPAPI za trenutnog korisnika u
    /// %LOCALAPPDATA%\Saobracaj\CimProvera\ApiKljuc.dpapi (pored Konekcija.dpapi), pa jedan probni poziv sa malim tekstualnim upitom.
    /// <c>--proba-api</c>: samo probni poziv sa već sačuvanim ključem.
    /// Ispis je samo „ključ sačuvan: da/ne“ i „probni poziv: uspešan / greška &lt;HTTP kod i poruka bez ključa&gt;“; ključ se ne loguje.
    /// </summary>
    internal static class ApiKljucKomanda
    {
        /// <summary>Unos ključa sa konzole. 0 = sačuvan i probni poziv uspešan, 2 = sačuvan, probni poziv nije uspeo, 1 = nije sačuvan.</summary>
        public static int Postavi(AgentConfig cfg)
        {
            if (Console.IsInputRedirected)
            {
                Console.WriteLine("ključ sačuvan: ne (skriveni unos radi samo u prozoru PowerShell-a, ne preko preusmerenog ulaza)");
                return 1;
            }
            Console.Write("Nalepite Claude API ključ i pritisnite Enter (unos se ne prikazuje): ");
            var kljuc = SkriveniUnos();
            Console.WriteLine();
            var (linije, kod) = Sacuvaj(kljuc, AgentConfig.ApiKljucKorisnika, k => Proba(cfg, k));
            kljuc = null;
            foreach (var l in linije) Console.WriteLine(l);
            return kod;
        }

        /// <summary>Probni poziv sa sačuvanim ključem (fajl pored exe-a ili u profilu korisnika).</summary>
        public static int SamoProba(AgentConfig cfg)
        {
            var k = AgentConfig.ApiKljucIzFajla();
            Console.WriteLine("ključ učitan: " + (string.IsNullOrEmpty(k) ? "ne" : "da"));
            if (string.IsNullOrEmpty(k)) return 1;
            var g = Proba(cfg, k);
            Console.WriteLine("probni poziv: " + (g == null ? "uspešan" : "greška " + g));
            return g == null ? 0 : 2;
        }

        /// <summary>
        /// Jezgro komande (testira se bez konzole): provera oblika, DPAPI u fajl, probni poziv. Vraća linije ispisa (bez ključa) i izlazni kod.
        /// Ključ koji nije ispravnog oblika se ne čuva (postojeći fajl ostaje).
        /// </summary>
        internal static (List<string> linije, int kod) Sacuvaj(string kljuc, string fajl, Func<string, string> proba)
        {
            var l = new List<string>();
            var k = (kljuc ?? "").Trim();
            if (k.Length < 20 || HasWhitespace(k))
            {
                l.Add("ključ sačuvan: ne (" + (k.Length == 0 ? "prazan unos" : "unos nije u obliku API ključa") + ")");
                return (l, 1);
            }
            try { AgentConfig.SacuvajApiKljuc(k, fajl); }
            catch (Exception ex)
            {
                l.Add("ključ sačuvan: ne (" + ex.GetType().Name + ")");
                return (l, 1);
            }
            l.Add("ključ sačuvan: da");
            var g = proba(k);
            l.Add("probni poziv: " + (g == null ? "uspešan" : "greška " + g));
            return (l, g == null ? 0 : 2);
        }

        private static bool HasWhitespace(string s) { foreach (var c in s) if (char.IsWhiteSpace(c) || char.IsControl(c)) return true; return false; }

        /// <summary>Probni poziv: kratak tekstualni upit bez dokumenta (model iz config-a). null = uspešan, inače HTTP kod i poruka bez ključa.</summary>
        internal static string Proba(AgentConfig cfg, string kljuc)
        {
            try
            {
                using (var kl = new ApiKlijentHttp(kljuc, TimeSpan.FromSeconds(Math.Min(60, cfg.ApiTimeoutSekundi)), cfg.ApiUrl))
                    return kl.Proba(cfg.ApiModel);
            }
            catch (ApiGreska g) { return g.Message; }
            catch (Exception ex) { return ex.GetType().Name; }
        }

        /// <summary>Unos bez prikaza na ekranu (ni zvezdice); Backspace briše, Esc poništava, Enter završava.</summary>
        private static string SkriveniUnos()
        {
            var sb = new StringBuilder();
            while (true)
            {
                var t = Console.ReadKey(true);
                if (t.Key == ConsoleKey.Enter) break;
                if (t.Key == ConsoleKey.Escape) { sb.Clear(); break; }
                if (t.Key == ConsoleKey.Backspace) { if (sb.Length > 0) sb.Length--; continue; }
                if (!char.IsControl(t.KeyChar)) sb.Append(t.KeyChar);
            }
            var s = sb.ToString();
            sb.Clear();
            return s;
        }
    }
}
