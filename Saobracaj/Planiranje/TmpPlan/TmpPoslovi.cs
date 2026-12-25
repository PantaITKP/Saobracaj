using System;
using System.Collections.Generic;
using System.Linq;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Jedan red planiranje.tmpJobs, sa stanicama prevedenim na glavnu stanicu (DuplikatOd).
    internal sealed class PosaoTmp
    {
        internal int ID;
        internal string Vrsta;
        internal string[] Stanje = { null, null };
        internal int? S1, S2, S3;
        internal DateTime? ETA1, ETA2, ETD;
        internal decimal?[] Bruto = { null, null }, Neto = { null, null }, Duzina = { null, null };
        internal int?[] BrojKola = { null, null };
        internal string[] Serija = { null, null }, UtovarnoMesto = { null, null };
        internal DateTime Kreirano;
        internal bool RucnoUnet;
        // Kola aktivne teretnice po grupi.
        internal List<KolaTeretnice>[] Kola = { new List<KolaTeretnice>(), new List<KolaTeretnice>() };
    }

    // Prevozi posla (odeljak 4 zahteva): grupa 1 = S1→S2, grupa 2 = S2→S3, tranzit = S1→S3 (povratak S3→S1), domaći = S1→S3.
    internal static class TmpPoslovi
    {
        // tmpJobs još nema status početka i završetka prevoza (pretpostavka korisnika: ništa nije pokrenuto). Kada ga bude imao, uključuje se SAMO ovde.
        internal static bool Pokrenut(PosaoTmp j, int grupa) { return false; }

        private static bool Aktivna(string stanje) { return stanje == "STIGLA" || stanje == "NAJAVLJENO"; }

        // Isti uslov kao pri čitanju iz baze: upisan u poslednjih N dana, ili sa vremenom u periodu plana.
        internal static bool UPeriodu(PosaoTmp j, DateTime od, DateTime doV)
        {
            return j.Kreirano >= od || new[] { j.ETA1, j.ETA2, j.ETD }.Any(t => t >= od && t <= doV);
        }

        internal static List<PrevozPosla> Prevozi(IEnumerable<PosaoTmp> poslovi, DateTime sada)
        {
            var l = new List<PrevozPosla>();
            foreach (PosaoTmp j in poslovi)
            {
                PrevozPosla g1 = Aktivna(j.Stanje[0]) && !Pokrenut(j, 1) ? Jedan(j, 1, sada) : null;
                PrevozPosla g2 = Aktivna(j.Stanje[1]) && !Pokrenut(j, 2) ? Jedan(j, 2, sada) : null;
                if (g1 != null) l.Add(g1);
                if (g2 == null) continue;
                g2.CekaGrupu1 = g1 != null;
                g2.Utovar = j.UtovarnoMesto.Any(q => !string.IsNullOrWhiteSpace(q));
                l.Add(g2);
            }
            return TmpSpisak.Poredak(l);
        }

        private static PrevozPosla Jedan(PosaoTmp j, int grupa, DateTime sada)
        {
            int g = grupa - 1;
            bool tranzit = j.Vrsta == "TRANZIT", domaci = j.Vrsta == "DOMACI";
            var p = new PrevozPosla { JobID = j.ID, Grupa = grupa, VrstaPosla = j.Vrsta, Stanje = j.Stanje[g], Kreirano = j.Kreirano, RucnoUnet = j.RucnoUnet, UtovarnoMesto = j.UtovarnoMesto[g] };
            if (tranzit) { p.OdID = grupa == 1 ? j.S1 : j.S3; p.DoID = grupa == 1 ? j.S3 : j.S1; }
            else if (domaci) { p.OdID = grupa == 1 ? j.S1 : j.S2; p.DoID = grupa == 1 ? j.S3 ?? j.S2 : j.S3; }
            else { p.OdID = grupa == 1 ? j.S1 : j.S2; p.DoID = grupa == 1 ? j.S2 : j.S3; }

            List<KolaTeretnice> kola = j.Kola[g].OrderBy(k => k.RB).ToList();
            p.Kola = kola;
            p.BrojKola = j.BrojKola[g] ?? (kola.Count > 0 ? kola.Count : (int?)null);
            p.BrutoT = j.Bruto[g] > 0 ? j.Bruto[g] : null;
            if (!p.BrutoT.HasValue && kola.Count > 0 && kola.All(k => k.Tara.HasValue))
            {
                p.BrutoT = kola.Sum(k => k.Bruto);
                p.Napomene.Add("Masa je sabrana iz teretnice (" + p.BrutoT.Value.ToString("0") + " t).");
            }
            p.DuzinaM = j.Duzina[g] > 0 ? j.Duzina[g] : kola.Count > 0 && kola.All(k => k.Duzina > 0) ? kola.Sum(k => k.Duzina) : null;
            if (!p.DuzinaM.HasValue) p.Napomene.Add("Dužina kola nije poznata, pa dužina voza nije proverena.");
            decimal? neto = j.Neto[g] ?? (kola.Count > 0 && kola.All(k => k.Neto.HasValue) ? kola.Sum(k => k.Neto) : null);
            p.Tovareno = neto.HasValue ? neto.Value > 0 : (bool?)null;
            p.Serija = !string.IsNullOrWhiteSpace(j.Serija[g]) ? j.Serija[g].Trim() : SerijaIzKola(kola);

            if (!p.OdID.HasValue) p.Nedostaje.Add("početna stanica");
            if (!p.DoID.HasValue) p.Nedostaje.Add("krajnja stanica");
            if (p.OdID.HasValue && p.OdID == p.DoID) p.Nedostaje.Add("različite stanice (početna i krajnja su iste)");
            if (!p.BrutoT.HasValue) p.Nedostaje.Add("masa");
            if (!(p.BrojKola > 0)) p.Nedostaje.Add("broj kola");

            if (grupa == 1)
            {
                p.Merodavno = j.ETA1;
                p.RaspolozivOd = j.ETA1;
            }
            else
            {
                p.ETD = j.ETD;
                p.Merodavno = j.ETD ?? j.ETA2;
                // Kola bez ETD-a koja već stoje u stanici spremna su odmah; kad dolazak tek stiže, nisu tu pre ETA1.
                p.RaspolozivOd = p.ETD ?? (j.ETA1 > sada ? j.ETA1 : null);
            }
            if (p.RaspolozivOd <= sada) p.RaspolozivOd = null;
            return p;
        }

        // Najčešća serija iz teretnice, samo slovna oznaka („Eanos“ → „Ea“, kao u tmpJobs).
        private static string SerijaIzKola(List<KolaTeretnice> kola)
        {
            return kola.Where(k => !string.IsNullOrWhiteSpace(k.Serija)).Select(k => k.Serija.Trim()).Select(s => s.Length > 1 && char.IsLower(s[1]) ? s.Substring(0, 2) : s.Substring(0, 1))
                .GroupBy(s => s).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => g.Key).FirstOrDefault();
        }
    }
}
