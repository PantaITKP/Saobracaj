using System;
using System.Collections.Generic;
using System.Linq;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Genitiv naziva stanice za tekst plana („do Valjeva“, „iz Crvenog Krsta“, „do Niš ranžirne“). Rezultat se upisuje u
    // planiranje.tmpPlanNazivStanice, gde korisnik može da ga ispravi.
    internal static class TmpGenitiv
    {
        private static readonly Dictionary<string, string> Izuzeci = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Šabac", "Šapca" }, { "Čačak", "Čačka" }, { "Užice", "Užica" }, { "Vranje", "Vranja" }, { "Petrovac", "Petrovca" }, { "Bor", "Bora" }, { "Sarajevo", "Sarajeva" }, { "Senta", "Sente" },
            { "Prijepolje", "Prijepolja" }, { "Priboj", "Priboja" }, { "Kosovo Polje", "Kosova Polja" }, { "Brod", "Broda" }, { "Zemun Polje", "Zemun Polja" }, { "Stari Ledinci", "Starih Ledinaca" }, { "Dobre Strane", "Dobrih Strana" }, { "Beograd Centar", "Beograd Centra" }, { "Pančevo Varoš", "Pančevo Varoši" }
        };

        private static readonly HashSet<string> Pridevi = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "ranžirna", "teretna", "putnička", "glavna", "tehnička", "stara", "nova", "varoš", "predgrađe", "centar", "fabrika", "spoljna" };

        internal static string Od(string naziv)
        {
            string n = (naziv ?? "").Trim();
            string r;
            if (n.Length == 0 || Izuzeci.TryGetValue(n, out r)) return n.Length == 0 ? n : Izuzeci[n];
            // Dva naziva („Ralja/Mladenovac“) se menjaju svaki za sebe.
            if (n.Contains("/")) return string.Join("/", n.Split('/').Select(Od));
            string dodatak = "";
            int z = n.IndexOfAny(new[] { '(', '"', '„' });
            if (z > 0) { dodatak = " " + n.Substring(z); n = n.Substring(0, z).Trim(); }
            var reci = n.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            // Oznake iza naziva: „gr.“, „TO“, „rasp.“, „A“, „1“.
            var rep = new List<string>();
            while (reci.Count > 1 && (reci[reci.Count - 1].EndsWith(".") || reci[reci.Count - 1].Length <= 2 || reci[reci.Count - 1].All(c => char.IsDigit(c) || char.IsUpper(c)))) { rep.Insert(0, reci[reci.Count - 1]); reci.RemoveAt(reci.Count - 1); }
            string pridev = null;
            if (reci.Count > 1 && Pridevi.Contains(reci[reci.Count - 1]) && reci[reci.Count - 1].EndsWith("a")) { pridev = reci[reci.Count - 1]; reci.RemoveAt(reci.Count - 1); }
            string osnova = string.Join(" ", reci);
            // „Niš ranžirna“ → „Niš ranžirne“: jedna reč ispred prideva ostaje, osim ženskog roda („Subotica teretna“ → „Subotice teretne“).
            if (pridev == null || reci.Count > 1 || osnova.EndsWith("a")) osnova = Osnova(reci);
            return string.Join(" ", new[] { osnova, pridev == null ? null : pridev.Substring(0, pridev.Length - 1) + "e" }.Concat(rep).Where(x => !string.IsNullOrEmpty(x))) + dodatak;
        }

        private static string Osnova(List<string> reci)
        {
            string r;
            if (Izuzeci.TryGetValue(string.Join(" ", reci), out r)) return r;
            // „Beograd centar“, „Zemun polje“: crtica i veznici ostaju, menjaju se reči oko njih.
            int crta = reci.IndexOf("-");
            if (crta > 0 && crta < reci.Count - 1) return Osnova(reci.Take(crta).ToList()) + " - " + Osnova(reci.Skip(crta + 1).ToList());
            string imenica = reci[reci.Count - 1];
            string m = imenica.ToLowerInvariant();
            bool mnozina = m.EndsWith("i");       // „Karlovački Vinogradi“, „Rimski Šančevi“
            bool srednji = m.EndsWith("o") || m.EndsWith("e");
            var l = new List<string>();
            for (int i = 0; i < reci.Count - 1; i++) l.Add(Pridev(reci[i], mnozina, srednji));
            l.Add(Imenica(imenica, mnozina));
            return string.Join(" ", l);
        }

        private static string Pridev(string p, bool mnozina, bool srednji)
        {
            string m = p.ToLowerInvariant(), bez = p.Substring(0, Math.Max(1, p.Length - 1));
            if (m.EndsWith("a")) return bez + "e";
            bool meko = m.Length > 1 && "šđčćžj".IndexOf(m[m.Length - 2]) >= 0;
            if (m.EndsWith("i")) return bez + (mnozina ? "ih" : meko ? "eg" : "og");
            if (m.EndsWith("o") && srednji) return bez + "og";
            if (m.EndsWith("e") && srednji && meko) return bez + "eg";
            return p;
        }

        private static string Imenica(string n, bool mnozina)
        {
            string r;
            if (Izuzeci.TryGetValue(n, out r)) return r;
            string m = n.ToLowerInvariant(), bez = n.Substring(0, Math.Max(1, n.Length - 1));
            if (n.Length < 3) return n;
            if (m.EndsWith("ci") && "aeiou".IndexOf(m[Math.Max(0, m.Length - 3)]) >= 0) return bez + "a";     // Vreoci – Vreoca
            if (mnozina && m.EndsWith("ci")) return n.Substring(0, n.Length - 2) + "aca";
            if (m.EndsWith("i")) return bez + "a";
            if (m.EndsWith("a")) return bez + "e";
            if (m.EndsWith("o") || m.EndsWith("e")) return bez + "a";
            if (m.EndsWith("ac") && n.Length > 3) return n.Substring(0, n.Length - 2) + "ca";
            return "aeiou".IndexOf(m[m.Length - 1]) >= 0 || !char.IsLetter(m[m.Length - 1]) ? n : n + "a";
        }
    }
}
