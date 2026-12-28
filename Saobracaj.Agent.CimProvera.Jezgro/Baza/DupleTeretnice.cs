using System;
using System.Collections.Generic;
using System.Linq;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.5.0 (A3.1, posao 3697 grupa 2: 56 stavki za 28 kola – teretnice 6196 „26_CIT23 … (RO39).xlsm“ i 6623 „CIT23 … (RO39).pdf“ istih 28 kola,
    /// UID 3803 i 3891): dve aktivne teretnice iste grupe istog posla sa pretežno istim kolima (≥ 80 % manje) su isti spisak – zadržava se bolji izvor
    /// (prioritet spiska: tekst/Excel 1 → K-200/KOL-65 2 → PDF/OCR 3 → fotografija 5), pa više stavki, pa stariji; drugi postaje Zamenjena uz istoriju i INTERNO.
    /// Delovi voza sa različitim kolima (GG055 + GG057, 2298) nisu duplikat.
    /// </summary>
    internal sealed partial class UpisUBazu
    {
        internal sealed class AktivnaTeretnica { public int Id; public int Prioritet; public bool ImaTaru, ImaNeto; public int Masa => (ImaTaru ? 1 : 0) + (ImaNeto ? 1 : 0); public HashSet<string> Kola = new HashSet<string>(StringComparer.Ordinal); }

        /// <summary>v3.5.0 (A3.1): parovi (zamenjena, zadržana, istih kola) – samo teretnice sa ≥ 80 % istih kola manje od njih.</summary>
        internal static List<(int zamenjena, int zadrzana, int istih)> DupleTeretniceOdluka(IEnumerable<AktivnaTeretnica> teretnice)
        {
            var l = (teretnice ?? Enumerable.Empty<AktivnaTeretnica>()).Where(t => t.Kola.Count > 0)
                .OrderByDescending(t => t.Masa).ThenBy(t => t.Prioritet).ThenByDescending(t => t.Kola.Count)   // v3.8.4 (A3): spisak sa masama ima prednost nad boljim izvorom bez njih
                .ThenBy(t => t.Id).ToList();
            // pregled koda 3.8.4: mase odlučuju samo između spiskova uporedive veličine – deo voza sa masama ne zamenjuje potpun spisak bez njih (6 od 24 kola)
            bool Potpuniji(AktivnaTeretnica a, AktivnaTeretnica b) => a.Kola.Count * 4 > b.Kola.Count * 5;
            for (int a = 1; a < l.Count; a++)
                for (int b = a; b > 0 && Potpuniji(l[b], l[b - 1]) && l[b].Kola.Count(x => l[b - 1].Kola.Contains(x)) * 5 >= l[b - 1].Kola.Count * 4; b--)
                { var pom = l[b]; l[b] = l[b - 1]; l[b - 1] = pom; }
            var rez = new List<(int, int, int)>();
            var zamenjene = new HashSet<int>();
            for (int i = 0; i < l.Count; i++)
            {
                if (zamenjene.Contains(l[i].Id)) continue;
                for (int k = i + 1; k < l.Count; k++)
                {
                    if (zamenjene.Contains(l[k].Id)) continue;
                    var istih = l[k].Kola.Count(x => l[i].Kola.Contains(x));
                    var manja = Math.Min(l[i].Kola.Count, l[k].Kola.Count);
                    if (istih * 5 >= manja * 4) { rez.Add((l[k].Id, l[i].Id, istih)); zamenjene.Add(l[k].Id); }
                }
            }
            return rez;
        }

        /// <summary>v3.5.0 (A3.1): duple aktivne teretnice grupe posla → zamenjena uz istoriju i INTERNO; vraća broj zamenjenih.</summary>
        private int DupleTeretniceGrupe(int jobId, int grupa, IshodUpisa ishod)
        {
            var akt = new Dictionary<int, AktivnaTeretnica>();
            using (var cmd = Komanda(@"SELECT t.ID, s.BrojKola, ISNULL(s.Tara, 0), ISNULL(s.Neto, 0) FROM planiranje.tmpTeretnica t JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID
WHERE t.JobID = @j AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, @g) = @g AND ISNULL(s.Otkacena, 0) = 0", "@j", jobId, "@g", (byte)grupa))
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                {
                    var id = r.GetInt32(0);
                    if (!akt.TryGetValue(id, out var t)) akt[id] = t = new AktivnaTeretnica { Id = id };
                    if (Convert.ToDecimal(r.GetValue(2)) > 0) t.ImaTaru = true;
                    if (Convert.ToDecimal(r.GetValue(3)) > 0) t.ImaNeto = true;
                    if (!r.IsDBNull(1)) t.Kola.Add(BrojKolaUic.Cifre(Convert.ToString(r.GetValue(1))));
                }
            if (akt.Count < 2) return 0;
            foreach (var t in akt.Values) t.Prioritet = PrioritetTeretnice(t.Id, null).prioritet;
            var n = 0;
            foreach (var (zam, zad, istih) in DupleTeretniceOdluka(akt.Values))
            {
                if (IzvrsiBroj("UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = @c, Izmenjeno = SYSDATETIME() WHERE ID = @t AND ISNULL(Zamenjena, 0) = 0", "@c", zad, "@t", zam) == 0) continue;
                n++;
                if (akt[zam].ImaTaru && !akt[zad].ImaTaru || akt[zam].ImaNeto && !akt[zad].ImaNeto) DopuniIzTeretnice(zad, zam);   // mase manjeg spiska se ne gube
                var opis = "teretnica " + zam + " (" + akt[zam].Kola.Count + " kola) je isti spisak kao teretnica " + zad + " (" + akt[zad].Kola.Count + " kola, " + istih + " istih) – zamenjena (dve aktivne teretnice iste grupe, v3.5.0 A3.1)";
                Istorija(jobId, zam, null, null, null, null, "SPISAK_KOLA", opis);
                ishod.Interno.Add("Posao " + jobId + ", grupa " + grupa + ": " + opis + ".");
            }
            return n;
        }
    }
}
