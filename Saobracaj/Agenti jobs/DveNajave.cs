using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Agenti_jobs
{
    internal sealed class NajavaVoza
    {
        internal string FullId = "", Broj = "", Platilac = "", Kola = "";

        internal static NajavaVoza Nova(string fullId, string platilac, string kola)
        {
            fullId = (fullId ?? "").Trim();
            if (fullId.Length <= 2) throw new InvalidOperationException("ID najave je prekratak.");
            return new NajavaVoza { FullId = fullId, Broj = fullId.Substring(2), Platilac = platilac ?? "", Kola = kola ?? "" };
        }

        internal bool Ista(NajavaVoza n) { return FullId.Trim() == n.FullId.Trim(); }
    }

    // Jedan voz nosi jednu ili dve najave. Druga je u posebnim kolonama (OP_960), jer se AnnouncementFullId čita kao ceo broj.
    internal static class DveNajave
    {
        private static string Tekst(DataRow r, string kolona)
        {
            return !r.Table.Columns.Contains(kolona) || r.IsNull(kolona) ? "" : Convert.ToString(r[kolona]);
        }

        internal static List<NajavaVoza> Procitaj(DataRow r)
        {
            var l = new List<NajavaVoza>();
            foreach (string b in new[] { "", "2" })
            {
                var n = new NajavaVoza
                {
                    FullId = Tekst(r, "AnnouncementFullId" + b), Broj = Tekst(r, "AnnouncementNumber" + b),
                    Platilac = Tekst(r, "AnnouncementPayer" + b), Kola = Tekst(r, "AnnouncementWagons" + b)
                };
                if (n.FullId.Trim().Length > 0 || n.Broj.Trim().Length > 0) l.Add(n);
            }
            return l;
        }

        // Puni ID-jevi svih najava voza; null ako prva nedostaje ili neka nije ispravan broj.
        internal static int[] Brojevi(DataRow r)
        {
            string druga = Tekst(r, "AnnouncementFullId2").Trim();
            var l = new List<int>();
            foreach (string s in druga.Length == 0 ? new[] { Tekst(r, "AnnouncementFullId") } : new[] { Tekst(r, "AnnouncementFullId"), druga })
            {
                int id;
                if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out id) || id <= 0 || l.Contains(id)) return null;
                l.Add(id);
            }
            return l.ToArray();
        }

        internal static string PrikazBroja(IEnumerable<NajavaVoza> najave) { return string.Join("/", najave.Select(n => n.Broj.Trim()).Where(x => x.Length > 0)); }

        internal static string PrikazPlatioca(IEnumerable<NajavaVoza> najave)
        {
            return string.Join(" / ", najave.Select(n => n.Platilac.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));
        }

        internal static string Sastav(IEnumerable<NajavaVoza> najave) { return string.Join(" + ", najave.Select(n => n.Kola.Trim()).Where(x => x.Length > 0)); }

        internal static List<NajavaVoza> Dodaj(IList<NajavaVoza> stare, NajavaVoza nova)
        {
            if (stare.Any(nova.Ista)) return stare.Select(n => n.Ista(nova) ? nova : n).ToList();      // ista najava: samo novi podaci
            if (stare.Count >= 2) throw new InvalidOperationException("Voz može da nosi najviše dve najave.");
            return stare.Concat(new[] { nova }).ToList();
        }

        internal static List<NajavaVoza> Zameni(IList<NajavaVoza> stare, int mesto, NajavaVoza nova)
        {
            if (stare.Where((n, i) => i != mesto).Any(nova.Ista)) throw new InvalidOperationException("Ista najava ne može biti povezana dva puta.");
            return stare.Select((n, i) => i == mesto ? nova : n).ToList();
        }

        // Kada se ukloni prva, druga prelazi na njeno mesto.
        internal static List<NajavaVoza> Ukloni(IList<NajavaVoza> stare, int mesto) { return stare.Where((n, i) => i != mesto).ToList(); }

        // Kola najava stoje na početku napomene; ručno dopisan tekst ostaje.
        internal static string Napomena(string napomena, IList<NajavaVoza> stare, IList<NajavaVoza> nove, bool rezi)
        {
            string staro = Sastav(stare), novo = rezi ? null : Sastav(nove), tekst = (napomena ?? "").Trim();
            if (stare.Count < 2 && nove.Count < 2) return TrainText.WithWagons(tekst, staro, novo);
            string bez = TrainText.WithWagons(tekst, staro, null);
            if (bez != tekst || staro.Length == 0) return TrainText.WithWagons(bez, null, novo);
            // Planer je menjao početak napomene: dira se samo ono što se stvarno menja.
            foreach (NajavaVoza n in stare.Where(n => !nove.Any(x => x.Ista(n) && x.Kola.Trim() == n.Kola.Trim()))) tekst = BezKola(tekst, n.Kola);
            if (!rezi)
                foreach (NajavaVoza n in nove.Where(n => !stare.Any(x => x.Ista(n) && x.Kola.Trim() == n.Kola.Trim())).Reverse()) tekst = TrainText.WithWagons(tekst, null, n.Kola);
            return tekst;
        }

        private static string BezKola(string tekst, string kola)
        {
            kola = (kola ?? "").Trim();
            if (kola.Length == 0) return tekst;
            string k = @"(?<!\w)" + Regex.Escape(kola) + @"(?!\w)";
            foreach (string oblik in new[] { @"\s*\+\s*" + k, k + @"\s*\+\s*" })
            {
                string novo = new Regex(oblik, RegexOptions.IgnoreCase).Replace(tekst, "", 1).Trim();
                if (novo != tekst) return novo;
            }
            return TrainText.WithWagons(tekst, kola, null);
        }

        // Da li broj napisan u napomeni označava ovu najavu: „001“ = „0001“ = 270001.
        private static bool Pise(string pisano, NajavaVoza n)
        {
            int a, b;
            string cilj = pisano.Length == 6 ? n.FullId : n.Broj;
            return int.TryParse(pisano, out a) && int.TryParse((cilj ?? "").Trim(), out b) && a == b;
        }

        private static List<NajavaVoza> Voza(string broj, string fullId, string broj2, string fullId2)
        {
            return new[] { new NajavaVoza { Broj = (broj ?? "").Trim(), FullId = (fullId ?? "").Trim() }, new NajavaVoza { Broj = (broj2 ?? "").Trim(), FullId = (fullId2 ?? "").Trim() } }.Where(n => n.Broj.Length > 0).ToList();
        }

        // Napomena u mailu: na kraju prvog reda stoje brojevi najava koji već nisu napisani.
        internal static string NapomenaZaMail(string napomena, string broj, string fullId, string broj2, string fullId2)
        {
            string tekst = (napomena ?? "").Trim().Replace("\r\n", "\n").Replace("\r", "\n");
            int kraj = tekst.IndexOf('\n');
            string prvi = kraj < 0 ? tekst : tekst.Substring(0, kraj);
            var pisani = PlanTezine.Grupe(prvi).SelectMany(g => g.Brojevi).ToList();
            var fale = Voza(broj, fullId, broj2, fullId2).Where(n => !pisani.Any(p => Pise(p, n)) && !Regex.IsMatch(prvi, @"\bID\s+" + Regex.Escape(n.Broj) + @"\b", RegexOptions.IgnoreCase)).ToList();
            if (fale.Count > 0) prvi = (prvi.Length == 0 ? "" : prvi + " ") + "ID " + PrikazBroja(fale);
            return prvi + (kraj < 0 ? "" : tekst.Substring(kraj));
        }

        // Reži voz u mailu nema ni kola ni broj najave.
        internal static string NapomenaZaRezi(string napomena, string sastav, string broj, string fullId, string broj2, string fullId2)
        {
            var najave = Voza(broj, fullId, broj2, fullId2);
            string tekst = napomena;
            if (najave.Count < 2) tekst = TrainText.ReziNapomena(napomena, sastav, broj, fullId);
            else tekst = TrainText.WithWagons(napomena, sastav, null);
            foreach (GrupaNajava g in PlanTezine.Grupe(tekst).AsEnumerable().Reverse())
            {
                var ostaju = g.Brojevi.Where(b => !najave.Any(n => Pise(b, n))).ToList();
                if (ostaju.Count == g.Brojevi.Count) continue;
                tekst = tekst.Substring(0, g.Od) + (ostaju.Count == 0 ? "" : "ID " + string.Join("/", ostaju)) + tekst.Substring(g.Do);
                if (ostaju.Count == 0) tekst = Regex.Replace(tekst, @"\(\s*\)", "");
            }
            return Regex.Replace(tekst, @"[ \t]+", " ").Trim();
        }
    }
}
