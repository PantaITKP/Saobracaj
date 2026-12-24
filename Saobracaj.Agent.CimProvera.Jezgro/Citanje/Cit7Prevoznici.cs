using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>Prevoznik iz izmene CIT 7 (r13 / r57), redom puta.</summary>
    internal sealed class Cit7Prevoznik
    {
        public string Uic = "";
        public string Naziv = "";
        public override string ToString() => (Uic + " " + Naziv).Trim();
    }

    /// <summary>
    /// v3.8.2 (B16, UID 4952/4976/4979 → 7951 i UID 3763/3906 → 4835): lanac prevoznika iz izmena CIT 7 – „Remove: … Insert: GP RAIL 7853, ADT 3170, INRAIL 3128“,
    /// „13.3 2178 HŽC, 3212 KP“. Šifra i naziv u bilo kom redosledu; šifra je u RICS listi ili ima naziv uz sebe (GP RAIL 7853 nije u
    /// RICS 2021 – tada odlučuje partner iz šifarnika), a godina i broj ugovora (2026, 4305.01) nisu šifra.
    /// </summary>
    internal static class Cit7Prevoznici
    {
        private static readonly Regex Umetni = new Regex(@"(?<!\p{L})(?:insert|add|ins[ée]rer|einf[üu]gen|dodati|umetnuti|upisati)\s*[:.\-–]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex Ukloni = new Regex(@"(?<!\p{L})(?:remove|delete|supprimer|streichen|ukloniti|brisati|obrisati)\s*[:.\-–]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex Sifra = new Regex(@"(?<![\d.,/])(\d{4})(?!\d|[.,/]\d)", RegexOptions.Compiled);

        /// <summary>Nova vrednost: tekst iza poslednjeg „Insert:“ (do sledećeg „Remove:“); samo „Remove:“ = null; bez oba natpisa ceo tekst.</summary>
        internal static string NovaVrednost(string tekst)
        {
            var t = tekst ?? "";
            var ins = Umetni.Matches(t).Cast<Match>().LastOrDefault();
            var rem = Ukloni.Matches(t).Cast<Match>().ToList();
            if (ins == null) return rem.Count > 0 ? null : t.Trim();
            var od = ins.Index + ins.Length;
            var kraj = rem.Where(m => m.Index >= od).Select(m => m.Index).DefaultIfEmpty(t.Length).First();
            return t.Substring(od, kraj - od).Trim(' ', ',', ';', '\n', '\r', '\t');
        }

        internal static List<Cit7Prevoznik> Lanac(string tekst)
        {
            var rez = new List<Cit7Prevoznik>();
            foreach (var deo in Regex.Split(NovaVrednost(tekst) ?? "", @"[;\n]|,(?!\d)"))
            {
                var sifre = Sifra.Matches(deo).Cast<Match>().Where(m => !Regex.IsMatch(m.Groups[1].Value, @"^20[2-3]\d$")).ToList();
                for (int i = 0; i < sifre.Count; i++)
                {
                    var m = sifre[i];
                    // naziv iza šifre („2178 HŽC“), inače ispred nje („GP RAIL 7853“)
                    var iza = Naziv(deo.Substring(m.Index + 4, (i + 1 < sifre.Count ? sifre[i + 1].Index : deo.Length) - m.Index - 4));
                    var pre = Naziv(deo.Substring(i == 0 ? 0 : sifre[i - 1].Index + 4, m.Index - (i == 0 ? 0 : sifre[i - 1].Index + 4)));
                    var naziv = iza.Length > 0 ? iza : pre;
                    if (RicsKodovi.DrzavaPreduzeca(m.Groups[1].Value) != null || Regex.IsMatch(naziv, @"\p{L}{2}"))
                        rez.Add(new Cit7Prevoznik { Uic = m.Groups[1].Value, Naziv = naziv });
                }
            }
            return rez;
        }

        private static string Naziv(string t)
        {
            var x = Regex.Replace(t ?? "", @"\d{1,2}\.\d{1,2}|\(\d\)|(?<!\p{L})(?:RU|EVU)(?!\p{L})", " ");
            x = Regex.Replace(x, @"[^\p{L}&.\- ]", " ");
            return Regex.Replace(x, @"\s+", " ").Trim(' ', '.', '-', ',');
        }

        /// <summary>
        /// Prevoznik koji predaje voz KP-u (<paramref name="posleKp"/> = false) ili ga od KP-a preuzima (true). KP (3212) u lancu: sused KP-a.
        /// KP nije u lancu: spisak su strani prevoznici druge deonice – prvi posle Srbije, odnosno poslednji pre nje. Null kada ga nema.
        /// </summary>
        internal static Cit7Prevoznik SusedKp(IList<Cit7Prevoznik> lanac, bool posleKp)
        {
            if (lanac == null || lanac.Count == 0) return null;
            int prvi = -1, posl = -1;
            for (int i = 0; i < lanac.Count; i++) if (lanac[i].Uic == "3212") { if (prvi < 0) prvi = i; posl = i; }
            if (prvi < 0) return posleKp ? lanac[0] : lanac[lanac.Count - 1];
            if (posleKp) return posl + 1 < lanac.Count ? lanac[posl + 1] : null;
            return prvi > 0 ? lanac[prvi - 1] : null;
        }
    }
}
