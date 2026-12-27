using System;
using System.Collections.Generic;
using System.Linq;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Stanica iz dbo.stanice i njena glavna stanica u planiranju (OP_Stanice preko IzvorniID i DuplikatOd).
    internal sealed class StanicaNajave
    {
        internal int ID;
        internal string Naziv, Drzava;
        internal int? PlanID;               // null = nije u planiranju
        internal string PlanDrzava;
        internal bool Nema { get { return Je(Naziv, "Nema"); } }
        internal bool Srbija { get { return Je(PlanDrzava, "SRB") || Je(Drzava, "SRB") || Je(Drzava, "RS"); } }
        private static bool Je(string a, string b) { return string.Equals((a ?? "").Trim(), b, StringComparison.OrdinalIgnoreCase); }
    }

    // Jedan red dbo.Najava. Datumi pre 1950. su prazni.
    internal sealed class NajavaTmp
    {
        internal int ID, Status;
        internal string BrojNajave, StatusOpis, Serija;
        internal int? Otpravna, Uputna, OtpravnaGr, UputnaGr, BrojKola;
        internal decimal? Bruto, Neto, Duzina;
        internal bool? Tovareno;
        internal bool ImaNhm, ImaPlatioca;
        internal DateTime? Primanje, StvarnoPrimanje, Predaja, StvarnaPredaja, Uneto;
    }

    // Zbir za formu i izveštaj: koliko je najava u periodu i zašto neka ne ulazi u plan.
    internal sealed class ZbirNajava
    {
        internal int Ukupno, Ulazi, BezPodataka, Masa, Status;
        internal readonly SortedDictionary<string, int> Fali = new SortedDictionary<string, int>(StringComparer.CurrentCulture), PoStatusu = new SortedDictionary<string, int>(StringComparer.CurrentCulture);

        internal string Opis()
        {
            Func<SortedDictionary<string, int>, string> spisak = d => d.Count == 0 ? "" : " (" + string.Join(", ", d.Select(x => x.Key + " " + x.Value)) + ")";
            return "Najava u periodu: " + Ukupno + " · u računu " + Ulazi + " · bez podataka " + BezPodataka + spisak(Fali) + " · proveriti masu " + Masa + " · van plana zbog statusa " + Status + spisak(PoStatusu);
        }
    }

    // Prevozi iz najava (dorada v5): jedna najava je jedan prevoz od merodavne otpravne do merodavne uputne stanice. Najava se samo čita.
    internal static class TmpNajave
    {
        internal const int Najavljena = 1, NijePokrenuta = 4;
        private static readonly int[] UPlan = { 1, 2, 3, NijePokrenuta }, SamoPrikaz = { 5, 6, 9 };

        // Isto pravilo kao JobsRepo.MerodavneNajave: strana stanica sa upisanom granicom zamenjuje se granicom („Nema“ nije granica).
        internal static int? Merodavna(int? stanica, int? granica, IDictionary<int, StanicaNajave> stanice)
        {
            StanicaNajave s, g;
            if (stanica.HasValue && stanice.TryGetValue(stanica.Value, out s) && s.Srbija) return stanica;
            if (!granica.HasValue || granica.Value == 0) return stanica;
            return stanice.TryGetValue(granica.Value, out g) && g.Nema ? stanica : granica;
        }

        // Predviđeno primanje u periodu; „nije pokrenuto“ i kad je primljeno ranije; bez vremena – po datumu unosa.
        internal static bool UPeriodu(NajavaTmp n, DateTime od, DateTime doV)
        {
            if (n.StvarnaPredaja.HasValue || !(UPlan.Contains(n.Status) || SamoPrikaz.Contains(n.Status))) return false;
            if (n.Status == NijePokrenuta && (n.Primanje ?? n.StvarnoPrimanje) <= doV) return true;
            return n.Primanje.HasValue ? n.Primanje >= od && n.Primanje <= doV : n.Uneto >= od && n.Uneto <= doV;
        }

        internal static string Cetiri(int id) { return (id % 10000).ToString("0000"); }

        // Kad dve najave dele poslednje četiri cifre, obe u tekstu nose ceo broj.
        internal static void Oznake(IEnumerable<PrevozPosla> prevozi)
        {
            foreach (var g in prevozi.Where(x => x.JobID > 0).GroupBy(x => Cetiri(x.JobID)))
            {
                bool vise = g.Select(x => x.JobID).Distinct().Count() > 1;
                foreach (PrevozPosla x in g) x.Oznaka = vise ? x.JobID.ToString() : g.Key;
            }
        }

        internal static List<PrevozPosla> Prevozi(IEnumerable<NajavaTmp> najave, IDictionary<int, StanicaNajave> stanice, DateTime sada, DateTime od, DateTime doV, TmpParametri p, out List<PrevozPosla> vanPlana, out ZbirNajava zbir)
        {
            var l = new List<PrevozPosla>();
            vanPlana = new List<PrevozPosla>();
            zbir = new ZbirNajava();
            foreach (NajavaTmp n in najave.Where(x => UPeriodu(x, od, doV)))
            {
                PrevozPosla x = Jedan(n, stanice, sada, p);
                zbir.Ukupno++;
                if (SamoPrikaz.Contains(n.Status))
                {
                    x.VanPlana = "status „" + x.Stanje + "“";
                    zbir.Status++;
                    Dodaj(zbir.PoStatusu, x.Stanje);
                    vanPlana.Add(x);
                    continue;
                }
                if (x.Nedostaje.Count > 0) { zbir.BezPodataka++; foreach (string s in x.Nedostaje) Dodaj(zbir.Fali, s); }
                else if (x.Provera != null) zbir.Masa++;
                else zbir.Ulazi++;
                l.Add(x);
            }
            Oznake(l.Concat(vanPlana));
            vanPlana = TmpSpisak.Poredak(vanPlana);
            return TmpSpisak.Poredak(l);
        }

        private static void Dodaj(SortedDictionary<string, int> d, string k) { int n; d.TryGetValue(k, out n); d[k] = n + 1; }

        internal static PrevozPosla Jedan(NajavaTmp n, IDictionary<int, StanicaNajave> stanice, DateTime sada, TmpParametri p)
        {
            var x = new PrevozPosla
            {
                Izvor = IzvorPlana.Najava, JobID = n.ID, Grupa = 1, Oznaka = Cetiri(n.ID), BrojNajave = string.IsNullOrWhiteSpace(n.BrojNajave) ? null : n.BrojNajave.Trim(),
                BrojKola = n.BrojKola, BrutoT = n.Bruto > 0 ? n.Bruto : null, DuzinaM = n.Duzina > 0 ? n.Duzina : null, Serija = string.IsNullOrWhiteSpace(n.Serija) ? null : n.Serija.Trim(),
                Stanje = string.IsNullOrWhiteSpace(n.StatusOpis) ? "status " + n.Status : n.StatusOpis.Trim(), Merodavno = n.Primanje, Rok = n.Predaja, Kreirano = n.Uneto ?? n.Primanje ?? sada
            };
            x.Tovareno = Tovareno(n);
            int? s1 = Merodavna(n.Otpravna, n.OtpravnaGr, stanice), s2 = Merodavna(n.Uputna, n.UputnaGr, stanice);
            StanicaNajave a = Stanica(s1, stanice), b = Stanica(s2, stanice);
            x.OdID = a == null ? null : a.PlanID;
            x.DoID = b == null ? null : b.PlanID;
            if (a == null) x.Nedostaje.Add("otpravna stanica"); else if (!a.PlanID.HasValue) x.Nedostaje.Add("otpravna nije u planiranju");
            if (b == null) x.Nedostaje.Add("uputna stanica"); else if (!b.PlanID.HasValue) x.Nedostaje.Add("uputna nije u planiranju");
            foreach (StanicaNajave s in new[] { a, b }) if (s != null && !s.PlanID.HasValue) x.Napomene.Add("Stanica „" + s.Naziv + "“ nije u mreži planiranja.");
            if (x.OdID.HasValue && x.OdID == x.DoID) x.Nedostaje.Add("različite stanice (početna i krajnja su iste)");
            if (!x.BrutoT.HasValue) x.Nedostaje.Add("masa");
            if (!(x.BrojKola > 0)) x.Nedostaje.Add("broj kola");
            if (x.BrutoT.HasValue && x.BrojKola > 0)
            {
                decimal po = x.BrutoT.Value / x.BrojKola.Value;
                if (po < p.NajavaMinPoKolima || po > p.NajavaMaxPoKolima)
                    x.Provera = "Masa nije verovatna: bruto " + x.BrutoT.Value.ToString("0.##") + " t za " + x.BrojKola + " kola, " + po.ToString("0.#") + " t po kolima (očekuje se " + p.NajavaMinPoKolima.ToString("0") + "–" + p.NajavaMaxPoKolima.ToString("0") + " t). Ispraviti u najavi.";
            }
            if (!x.DuzinaM.HasValue) x.Napomene.Add("Dužina kola nije poznata, pa dužina voza nije proverena.");
            if (!n.ImaNhm) x.Napomene.Add("U najavi nije upisana roba (NHM).");
            if (!n.ImaPlatioca) x.Napomene.Add("U najavi nije upisan platilac.");
            if (n.Primanje.HasValue && n.Predaja.HasValue && n.Predaja <= n.Primanje) { x.Rok = null; x.Napomene.Add("Predviđena predaja (" + n.Predaja.Value.ToString("dd.MM. HH:mm") + ") nije posle predviđenog primanja."); }
            // Kola „nije pokrenuto“ i kola čije je primanje prošlo su spremna odmah.
            x.RaspolozivOd = n.Status == NijePokrenuta || n.Primanje <= sada ? null : n.Primanje;
            return x;
        }

        private static StanicaNajave Stanica(int? id, IDictionary<int, StanicaNajave> stanice)
        {
            StanicaNajave s;
            return id.HasValue && id.Value > 0 && stanice.TryGetValue(id.Value, out s) && !s.Nema ? s : null;
        }

        // Upisan neto (0,01 je oznaka za prazna kola) je pouzdaniji od polja „Tovareno“, koje je kod dela tovarenih najava ostalo prazno.
        // Bez neta: prazna kola nemaju više od 50 t (izuzetak je prevoz lokomotiva).
        internal static bool? Tovareno(NajavaTmp n)
        {
            if (n.Neto > 0) return n.Neto > 1;
            bool lok = (n.Serija ?? "").Trim().StartsWith("Lok", StringComparison.OrdinalIgnoreCase);
            return n.Bruto > 0 && n.BrojKola > 0 && !lok && n.Bruto / n.BrojKola > 50 ? true : n.Tovareno;
        }
    }
}
