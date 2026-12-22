using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.5.0 (A4.7, N27, odluka korisnika 17.12. u 08:30 „A“ – jedan posao): UID 3870 → nov posao 6704 (CIM 24 kola, bruto 1.910,95 t), a postojale su dve
    /// najave iste relacije Povelyanovo → Prahovo: 6313 (48008, 12 kola, 950 t) i 6703 (48086, 12 kola, 960 t). Jedan tovarni list = jedna pošiljka = jedan posao,
    /// i kada su ga najavile dve najave. Kada više poslova iz najave (NAJAVLJENO, ista relacija, ±3 dana) odgovara listu: tačno jedna najava ili tačno jedan
    /// zbir najava sa istim brojem kola i bruto ±2 % → jedna najava dopunjuje se listom (kao do sada), a zbir: posao lista ostaje, najave postaju PRIPOJEN
    /// (dokumenti, događaji i ETA na posao lista). Sve ostalo → INTERNO sa kandidatima.
    /// </summary>
    internal sealed partial class UpisUBazu
    {
        internal sealed class KandidatZbiraNajava { public int Id; public int? Kola; public decimal? BrutoT; }

        /// <summary>Izbor najava za list (kola, bruto u t): (jedna, zbir, opis). jedna = jedna najava odgovara; zbir = najave koje zajedno odgovaraju; obe null = nejednoznačno.</summary>
        internal static (int? jedna, List<int> zbir, string opis) NajaveZaList(IList<KandidatZbiraNajava> kand, int kolaLista, decimal? brutoListaT)
        {
            if (kand == null || kand.Count == 0 || kolaLista <= 0) return (null, null, "nema broja kola lista");
            bool Slaze(int kola, decimal? bruto) => kola == kolaLista && (!brutoListaT.HasValue || !bruto.HasValue || brutoListaT.Value <= 0
                || Math.Abs(bruto.Value - brutoListaT.Value) <= 0.02m * brutoListaT.Value);
            var potpuni = kand.Where(k => k.Kola.HasValue && k.Kola.Value > 0).ToList();
            var jedne = potpuni.Where(k => Slaze(k.Kola.Value, k.BrutoT)).ToList();
            var zbirovi = new List<List<KandidatZbiraNajava>>();
            if (brutoListaT.HasValue && potpuni.Count <= 8)
                for (int mask = 1; mask < (1 << potpuni.Count); mask++)
                {
                    var s = Enumerable.Range(0, potpuni.Count).Where(i => (mask & (1 << i)) != 0).Select(i => potpuni[i]).ToList();
                    if (s.Count < 2 || s.Count > 4 || s.Any(x => !x.BrutoT.HasValue)) continue;
                    if (Slaze(s.Sum(x => x.Kola.Value), s.Sum(x => x.BrutoT.Value))) zbirovi.Add(s);
                }
            if (jedne.Count == 1 && zbirovi.Count == 0) return (jedne[0].Id, null, "najava " + jedne[0].Id + ": " + jedne[0].Kola + " kola, bruto " + T(jedne[0].BrutoT));
            if (jedne.Count == 0 && zbirovi.Count == 1)
                return (null, zbirovi[0].Select(x => x.Id).ToList(), "zbir najava " + string.Join(" + ", zbirovi[0].Select(x => x.Id + " (" + x.Kola + " kola, " + T(x.BrutoT) + ")"))
                    + " = " + zbirovi[0].Sum(x => x.Kola.Value) + " kola, " + T(zbirovi[0].Sum(x => x.BrutoT.Value)) + " ≈ list " + kolaLista + " kola, " + T(brutoListaT));
            return (null, null, jedne.Count + zbirovi.Count == 0 ? "nijedna najava ni zbir najava nema " + kolaLista + " kola i bruto " + T(brutoListaT) + " (±2 %)"
                : "više mogućnosti (" + jedne.Count + " pojedinačnih, " + zbirovi.Count + " zbirova)");
        }

        private static string T(decimal? t) => t.HasValue ? t.Value.ToString("0.###", CultureInfo.GetCultureInfo("sr-Latn-RS")) + " t" : "–";

        /// <summary>v3.5.0 (A4.7): najave koje se pripajaju poslu koji ovaj list tek otvara (zbir najava).</summary>
        private List<int> najaveZaPripajanje;

        /// <summary>v3.8.0 (R-L642): vrednost reda iz <c>Red()</c> je prazna (null ili DBNull).</summary>
        internal static bool Prazna(object v) => v == null || v is DBNull;

        /// <summary>v3.5.0 (A4.7): najave (zbir) → PRIPOJEN poslu lista; dokumenti, događaji, napomena i najranija ETA prelaze na posao lista.</summary>
        private void PripojiNajaveListu(int jid, List<int> najave, int smer, MailZaUpis m, IshodUpisa ishod)
        {
            if (najave == null || najave.Count == 0) return;
            var vreme = DateTime.Now.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
            var opisi = new List<string>();
            foreach (var n in najave.Where(x => x != jid).Distinct())
            {
                var j = Red("SELECT Referenca, BrojKola" + smer + " AS K, Bruto" + smer + " AS B, ETA" + smer + " AS E, NajavaID1, NajavaID2, StanjeGrupe" + smer + " AS S FROM planiranje.tmpJobs WHERE ID = @n", "@n", n);
                // v3.8.0 (B3, R-L642): Red() vraća null (ne DBNull) za NULL – provera „is DBNull“ je preskakala svaku najavu (A4.7 nikad nije pripojio zbir)
                if (j == null || j.Count == 0 || !Prazna(j["NajavaID1"]) || !Prazna(j["NajavaID2"]) || !string.Equals(j["S"] as string, StanjeNajavljeno, StringComparison.Ordinal)) continue;
                var opis = "najava " + n + (j["Referenca"] is string rf && rf.Length > 0 ? " (" + rf + ")" : "") + ", " + Convert.ToString(j["K"]) + " kola, " + T(j["B"] is decimal b ? b : (decimal?)null);
                Izvrsi("UPDATE planiranje.tmpDokument SET JobID = @k WHERE JobID = @d", "@k", jid, "@d", n);
                if (Skalar("SELECT OBJECT_ID(N'planiranje.tmpJobsDogadjaj', N'U')") != null) Izvrsi("UPDATE planiranje.tmpJobsDogadjaj SET JobID = @k WHERE JobID = @d", "@k", jid, "@d", n);
                if (j["E"] is DateTime eta && ImaKolonu("tmpJobs", "ETA" + smer))
                    Izvrsi("UPDATE planiranje.tmpJobs SET ETA" + smer + " = @e WHERE ID = @k AND (ETA" + smer + " IS NULL OR ETA" + smer + " > @e)", "@e", eta, "@k", jid);
                Izvrsi("UPDATE planiranje.tmpJobs SET StanjeGrupe1 = @s, StanjeGrupe2 = @s, KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN ' + CAST(@k AS nvarchar(12)) + N': ' + KljucPosiljke, 200) END,"
                       + " Napomena = LEFT(@nap + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, " + duz.Max("tmpJobs", "Napomena") + ")"
                       + (ImaKolonu("tmpJobs", "PripojenPoslu") ? ", PripojenPoslu = @k" : "") + ", Izmenjeno = SYSDATETIME(), Izmenio = @kor WHERE ID = @d",
                    "@s", StanjePripojen, "@k", jid, "@d", n, "@nap", "Pripojen poslu " + jid + ", " + vreme + ": jedan tovarni list = jedan posao (odluka 17.12. „A“, v3.5.0 A4.7)", "@kor", Korisnik);
                PreusmeriPripojene(n, jid);
                Istorija(n, null, null, null, null, null, "PAR_GRUPA", PodaciPosla.Skrati("najava pripojena poslu " + jid + " (UID " + m.Uid + ", list istog prevoza – zbir najava, v3.5.0 A4.7)", 400));
                opisi.Add(opis);
            }
            if (opisi.Count == 0) return;
            var nap = PodaciPosla.Skrati("Pripojene najave: " + string.Join("; ", opisi) + " (v3.5.0 A4.7)", 600);
            Izvrsi("UPDATE planiranje.tmpJobs SET Napomena = LEFT(@n + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, " + duz.Max("tmpJobs", "Napomena") + ") WHERE ID = @k", "@n", nap, "@k", jid);
            Istorija(jid, null, null, null, null, null, "PAR_GRUPA", PodaciPosla.Skrati(nap, 400));
            ishod.Interno.Add("Posao " + jid + ": " + nap + " – najave su zatvorene (PRIPOJEN), nisu obrisane; proveriti.");
            ishod.SpajanjaParova.Add(jid + " ← " + string.Join(", ", najave) + " (najave, zbir)");
        }
    }
}

