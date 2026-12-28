using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Baza
{
    internal sealed partial class UpisUBazu
    {
        /// <summary>
        /// v3.8.4 (B8): posao i pravac RID voza – najviše istih kola (bar polovina manjeg skupa); kola koja su u oba pravca istog posla (puna u dolasku, prazna u povratku)
        /// idu u natovaren pravac; od jednakih najnoviji posao. Čista funkcija.
        /// </summary>
        internal static (int job, int grupa) PosaoSds(ICollection<string> kola, IEnumerable<(int job, int grupa, string kola, decimal neto)> stavke)
        {
            var k = new HashSet<string>(kola ?? new string[0], StringComparer.Ordinal);
            if (k.Count == 0) return (0, 0);
            var g = stavke.GroupBy(x => (x.job, x.grupa)).Select(x => (x.Key.job, x.Key.grupa, isti: x.Count(y => k.Contains(y.kola)), n: x.Count(), neto: x.Where(y => k.Contains(y.kola)).Sum(y => y.neto)))
                .Where(x => x.isti > 0 && x.isti * 2 >= Math.Min(x.n, k.Count) && (x.grupa == 1 || x.grupa == 2)).ToList();
            var r = g.OrderByDescending(x => x.neto > 0).ThenByDescending(x => x.job).ThenByDescending(x => x.isti).FirstOrDefault();
            return (r.job, r.grupa);
        }

        /// <summary>
        /// v3.8.4 (B8, OP_945): RID roba voza i njeni bezbednosni listovi u planiranje.tmpSds – posle COMMIT-a posla, u svojoj transakciji, pa greška nikad ne vraća upis maila.
        /// Bez tabele (OP_945 nije pokrenut) ništa. Redovi istog posla i pravca se zamenjuju (stanje voza je ceo skup).
        /// </summary>
        private void UpisiSds(SdsVoz v, bool svoja)
        {
            if (v == null || v.Roba.Count == 0) return;
            try
            {
                if (svoja) tx = c.BeginTransaction();
                if (!ImaKolonu("tmpSds", "Vrsta")) { if (svoja) tx.Rollback(); return; }
                var st = new List<(int, int, string, decimal)>();
                using (var cmd = Komanda("SELECT t.JobID, ISNULL(t.Grupa, 0), s.BrojKola, ISNULL(s.Neto, 0) FROM planiranje.tmpTeretnica t JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID JOIN planiranje.tmpJobs j ON j.ID = t.JobID"
                                         + " WHERE ISNULL(s.Otkacena, 0) = 0 AND s.BrojKola IS NOT NULL" + (ImaZamenjena() ? " AND ISNULL(t.Zamenjena, 0) = 0" : "") + Iz("j") + Aktivan("j")))
                using (var r = cmd.ExecuteReader())
                    while (r.Read())
                        st.Add((Convert.ToInt32(r.GetValue(0)), Convert.ToInt32(r.GetValue(1)), BrojKolaUic.Cifre(Convert.ToString(r.GetValue(2), CultureInfo.InvariantCulture)), Convert.ToDecimal(r.GetValue(3), CultureInfo.InvariantCulture)));
                var (job, grupa) = PosaoSds(v.Kola, st);
                if (job == 0) { log?.Info("  SDS " + v.Stanje() + ": posao istih kola nije nađen – samo u " + SdsStanje.Ime + "."); if (svoja) tx.Rollback(); return; }
                // dokument: red istog maila („UID 4025“) i imena; ranije primljen SDS ostaje vezan
                int? Dok(string mail, string fajl)
                {
                    if (string.IsNullOrEmpty(fajl)) return null;
                    var uid = long.TryParse((mail ?? "").Replace("UID", "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var u) ? u : -1;
                    return Skalar("SELECT TOP 1 ID FROM planiranje.tmpDokument WHERE (UID = @u OR JobID = @j) AND (ImeFajla = @f OR RIGHT(ImeFajla, LEN(@f) + 1) = N'/' + @f)" + Iz() + " ORDER BY CASE WHEN UID = @u THEN 0 ELSE 1 END, ID DESC", "@f", PodaciPosla.Skrati(fajl, 400), "@u", uid, "@j", job) is int id ? id : (int?)null;
                }
                object T(string x, int n) => string.IsNullOrWhiteSpace(x) ? (object)DBNull.Value : PodaciPosla.Skrati(x.Trim(), n);
                Izvrsi("DELETE FROM planiranje.tmpSds WHERE JobID = @j AND Grupa = @g", "@j", job, "@g", (byte)grupa);
                foreach (var s in v.Sds)
                {
                    var did = Dok(s.Mail, s.Fajl);
                    if (did.HasValue) Izvrsi("UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @j) WHERE ID = @d", "@j", job, "@d", did.Value);
                    Izvrsi("INSERT planiranje.tmpSds (Vrsta, JobID, Grupa, DokumentID, ImeFajla, Proizvod, Dobavljac, UN, Klasa, GrupaPakovanja, DatumRevizije, Verzija, Jezik, Pouzdanost, Izvor) VALUES ('SDS', @j, @g, @d, @f, @p, @b, @u, @k, @gp, @r, @v, @z, @o, @iz)",
                        "@j", job, "@g", (byte)grupa, "@d", (object)did ?? DBNull.Value, "@f", T(s.Fajl, 400), "@p", T(s.Sds.Proizvod, 200), "@b", T(s.Sds.Dobavljac, 200), "@u", T(s.Sds.Un, 4), "@k", T(s.Sds.Klasa, 20), "@gp", T(s.Sds.GrupaPakovanja, 10),
                        "@r", DateTime.TryParseExact(s.Sds.Revizija ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var rev) ? (object)rev : DBNull.Value, "@v", T(s.Sds.Verzija, 30), "@z", T(s.Sds.Jezik, 10),
                        "@o", Math.Round((decimal)s.Sds.Pouzdanost, 3), "@iz", Izvor);
                }
                foreach (var x in v.Roba)
                {
                    var z = v.Sds.FirstOrDefault(y => y.Fajl == x.Sds && y.Sds.Un == x.Un);
                    Izvrsi("INSERT planiranje.tmpSds (Vrsta, JobID, Grupa, DokumentID, ImeFajla, Proizvod, UN, NHM, BrojKola, Napomena, Izvor) VALUES ('ROBA', @j, @g, @d, @f, @p, @u, @n, @bk, @na, @iz)",
                        "@j", job, "@g", (byte)grupa, "@d", (object)(z == null ? null : Dok(z.Mail, z.Fajl)) ?? DBNull.Value, "@f", T(x.Sds, 400), "@p", T(x.Naziv, 200), "@u", T(x.Un, 4), "@n", T(x.Nhm, 8), "@bk", x.Kola > 0 ? (object)x.Kola : DBNull.Value,
                        "@na", T(x.Nesigurno.Length > 0 ? x.Nesigurno : x.Trazen.Length > 0 ? "traženo od pošiljaoca (" + x.Trazen + ")" : "", 400), "@iz", Izvor);
                }
                if (svoja) tx.Commit();
                log?.Info("  SDS " + v.Stanje() + ": posao " + job + ", grupa " + grupa + ".");
            }
            catch (Exception ex)
            {
                if (svoja && tx?.Connection != null) try { tx.Rollback(); } catch (Exception) { }
                log?.Upozorenje("  SDS nije upisan u planiranje.tmpSds (posao je upisan): " + ex.Message);
                if (!svoja) throw;
            }
        }
    }
}
