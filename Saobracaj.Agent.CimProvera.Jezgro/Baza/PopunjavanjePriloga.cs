using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Globalization;
using System.IO;
using System.Linq;
using MimeKit;
using Saobracaj.Agent.CimProvera.Mail;
using Saobracaj.Agent.CimProvera.Prilozi;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.2.3 (B7): <c>--popuni-priloge [--suvo]</c> – za poslove koje je agent već otvorio (Izvor = 'Agent') prilozi se uzimaju iz arhive pošte
    /// (indeks.csv + &lt;folder&gt;\&lt;UID&gt;.eml, SAMO ČITANJE) i smeštaju u folder posla po istim pravilima kao pri obradi (isti heš se ne snima
    /// dvaput, isto ime → datum i vreme prijema). Dokument bez posla ide u foldere poslova istog maila; mail bez posla se preskače.
    /// Upisuje samo fajlove u folder priloga i tmpDokument.PutanjaFajla (kada kolona postoji, OP_925). Ništa ne šalje.
    /// </summary>
    internal static class PopunjavanjePriloga
    {
        internal sealed class Ishod { public int Mailova, Dokumenata, Snimljeno, VecPostoji, NemaUArhivi, NemaSadrzaja; public List<string> Greske = new List<string>(); }

        public static Ishod Pokreni(string konekcija, string arhivaKoren, string priloziKoren, bool suvo, TextWriter izlaz, string izvor = UpisUBazu.IzvorAgent)
        {
            var ish = new Ishod();
            var arhiva = new Arhiva(arhivaKoren);
            var poUid = arhiva.Procitaj().GroupBy(z => (z.Folder, z.Uid)).ToDictionary(g => g.Key, g => g.Last().Fajl);
            var prilozi = new PriloziPosla(priloziKoren);
            var kol = false;
            using (var c = UpisUBazu.Otvori(konekcija))
            {
                using (var cmd = new SqlCommand("SELECT COL_LENGTH('planiranje.tmpDokument', 'PutanjaFajla')", c)) kol = !(cmd.ExecuteScalar() is DBNull);
                var redovi = new List<(int id, int? job, long uid, string san, string hes, string ime, DateTime prim, string put)>();
                using (var cmd = new SqlCommand("SELECT d.ID, d.JobID, ISNULL(d.UID, 0), ISNULL(d.Sanduce, ''), ISNULL(d.HashFajla, ''), ISNULL(d.ImeFajla, ''), ISNULL(d.Primljeno, d.Obradjeno), "
                                                + (kol ? "d.PutanjaFajla" : "CAST(NULL AS nvarchar(1))") + " FROM planiranje.tmpDokument d WHERE d.Izvor = @iz AND d.UID IS NOT NULL ORDER BY d.ID", c))
                {
                    cmd.Parameters.AddWithValue("@iz", UpisUBazu.NormIzvor(izvor));
                    using (var r = cmd.ExecuteReader())
                        while (r.Read())
                            redovi.Add((r.GetInt32(0), r.IsDBNull(1) ? (int?)null : r.GetInt32(1), Convert.ToInt64(r.GetValue(2)), r.GetString(3), r.GetString(4), r.GetString(5), r.GetDateTime(6), r.IsDBNull(7) ? null : r.GetString(7)));
                }
                foreach (var mail in redovi.GroupBy(x => (x.san, x.uid)))
                {
                    var poslovi = mail.Where(x => x.job.HasValue).Select(x => x.job.Value).Distinct().ToList();
                    if (poslovi.Count == 0) continue;
                    ish.Mailova++;
                    if (!poUid.TryGetValue((mail.Key.san, mail.Key.uid), out var eml) || !File.Exists(eml))
                    {
                        ish.NemaUArhivi++;
                        izlaz?.WriteLine("  UID " + mail.Key.uid + " (" + mail.Key.san + "): poruke nema u arhivi – preskočeno");
                        continue;
                    }
                    MimeMessage m;
                    using (var s = File.OpenRead(eml)) m = MimeMessage.Load(s);   // arhiva se samo čita
                    var sadrzaj = new Dictionary<string, Prilog>(StringComparer.OrdinalIgnoreCase);
                    foreach (var (ime, b) in Raspakivanje.PriloziMaila(m))
                        foreach (var f in Raspakivanje.Raspakuj(ime, b, new List<string>()))
                            if (f.Sadrzaj != null && !sadrzaj.ContainsKey(f.Hes)) sadrzaj[f.Hes] = f;
                    foreach (var d in mail)
                    {
                        if (!PriloziPosla.JeDokument(d.ime)) continue;
                        ish.Dokumenata++;
                        if (!sadrzaj.TryGetValue(d.hes, out var f)) { ish.NemaSadrzaja++; izlaz?.WriteLine("  dokument " + d.id + " „" + d.ime + "“: prilog nije nađen u poruci UID " + mail.Key.uid); continue; }
                        string prva = null;
                        foreach (var j in d.job.HasValue ? new List<int> { d.job.Value } : poslovi)
                        {
                            var folder = prilozi.FolderPosla(j);
                            if (suvo) { izlaz?.WriteLine("  [suvo] " + folder + "\\" + PriloziPosla.BezbednoIme(d.ime) + " (dokument " + d.id + ")"); continue; }
                            try
                            {
                                var (put, nov) = prilozi.Smesti(folder, d.ime, f.Sadrzaj, d.prim);
                                if (nov) ish.Snimljeno++; else ish.VecPostoji++;
                                prva = prva ?? put;
                            }
                            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                            {
                                ish.Greske.Add("posao " + j + ", „" + d.ime + "“: " + ex.Message);
                                izlaz?.WriteLine("  GREŠKA posao " + j + ", „" + d.ime + "“: " + ex.Message);
                            }
                        }
                        if (!suvo && kol && prva != null && !string.Equals(prva, d.put, StringComparison.OrdinalIgnoreCase))
                            using (var cmd = new SqlCommand("UPDATE planiranje.tmpDokument SET PutanjaFajla = @p WHERE ID = @id", c))
                            {
                                cmd.Parameters.AddWithValue("@p", prva.Length <= 500 ? prva : prva.Substring(0, 500));
                                cmd.Parameters.AddWithValue("@id", d.id);
                                cmd.ExecuteNonQuery();
                            }
                    }
                }
            }
            izlaz?.WriteLine((suvo ? "SUVO – ništa nije upisano. " : "") + "Mailova sa poslom: " + ish.Mailova + ", dokumenata: " + ish.Dokumenata + ", snimljeno: " + ish.Snimljeno
                             + ", već u folderu: " + ish.VecPostoji + ", poruka nema u arhivi: " + ish.NemaUArhivi + ", prilog nije nađen u poruci: " + ish.NemaSadrzaja + ", grešaka: " + ish.Greske.Count
                             + ". Folder: " + priloziKoren + (kol ? "" : " (tmpDokument nema kolonu PutanjaFajla – OP_925 nije pokrenut; fajlovi su snimljeni, putanje nisu upisane)"));
            return ish;
        }

        /// <summary>
        /// v3.3.11 D7 (#135): <c>--pravci-priloga [--suvo]</c> – prilozi spojenih poslova (dokumenti obe grupe) iz korena foldera posla u pravac1/pravac2
        /// po tmpDokument.Grupa. Suvo: samo spisak. Inače za svaki fajl kopija, provera heša, uklanjanje izvora (PriloziPosla.Prebaci) i nova
        /// tmpDokument.PutanjaFajla. Dokument bez grupe ostaje u korenu posla. Ništa ne šalje, arhivu pošte ne čita.
        /// </summary>
        public static Ishod Pravci(string konekcija, string priloziKoren, bool suvo, TextWriter izlaz, string izvor = UpisUBazu.IzvorAgent)
        {
            var ish = new Ishod();
            var prilozi = new PriloziPosla(priloziKoren);
            using (var c = UpisUBazu.Otvori(konekcija))
            {
                using (var cmd = new SqlCommand("SELECT COL_LENGTH('planiranje.tmpDokument', 'PutanjaFajla'), COL_LENGTH('planiranje.tmpDokument', 'Grupa')", c))
                using (var r = cmd.ExecuteReader())
                    if (!r.Read() || r.IsDBNull(0) || r.IsDBNull(1)) { izlaz?.WriteLine("tmpDokument nema kolone PutanjaFajla / Grupa – ništa nije urađeno."); return ish; }
                var dok = new List<(int id, int job, int? grupa, string put)>();
                using (var cmd = new SqlCommand("SELECT d.ID, d.JobID, d.Grupa, d.PutanjaFajla FROM planiranje.tmpDokument d WHERE d.Izvor = @iz AND d.JobID IS NOT NULL AND d.Grupa IN (1, 2) AND d.PutanjaFajla IS NOT NULL ORDER BY d.JobID, d.ID", c))
                {
                    cmd.Parameters.AddWithValue("@iz", UpisUBazu.NormIzvor(izvor));
                    using (var r = cmd.ExecuteReader())
                        while (r.Read()) dok.Add((r.GetInt32(0), r.GetInt32(1), Convert.ToInt32(r.GetValue(2)), r.GetString(3)));
                }
                var spojeni = new HashSet<int>(dok.GroupBy(x => x.job).Where(g => g.Select(x => x.grupa).Distinct().Count() == 2).Select(g => g.Key));
                var grupa = dok.ToDictionary(x => x.id, x => x.grupa);
                var plan = PriloziPosla.PlanPravaca(prilozi, dok, spojeni);
                izlaz?.WriteLine("Pravci priloga" + (suvo ? " (SUVO)" : "") + ": spojenih poslova " + spojeni.Count + ", fajlova za premeštanje " + plan.Count + ", folder " + priloziKoren);
                foreach (var x in plan)
                {
                    ish.Dokumenata++;
                    if (!File.Exists(x.izvor)) { ish.NemaSadrzaja++; izlaz?.WriteLine("  dokument " + x.id + " (posao " + x.job + "): fajla nema – " + x.izvor); continue; }
                    if (suvo) { izlaz?.WriteLine("  [suvo] posao " + x.job + ", dokument " + x.id + ": " + x.izvor + " → " + x.cilj); continue; }
                    try
                    {
                        var novi = prilozi.Prebaci(x.izvor, x.job, File.GetLastWriteTime(x.izvor), null, PriloziPosla.PravacPriloga(grupa[x.id], true));
                        using (var cmd = new SqlCommand("UPDATE planiranje.tmpDokument SET PutanjaFajla = @p WHERE ID = @id", c))
                        {
                            cmd.Parameters.AddWithValue("@p", novi); cmd.Parameters.AddWithValue("@id", x.id);
                            cmd.ExecuteNonQuery();
                        }
                        ish.Snimljeno++;
                        izlaz?.WriteLine("  posao " + x.job + ", dokument " + x.id + ": → " + novi);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        ish.Greske.Add(x.izvor + ": " + ex.Message);
                        izlaz?.WriteLine("  GREŠKA dokument " + x.id + ": " + ex.Message + " – izvor nije uklonjen");
                    }
                }
            }
            izlaz?.WriteLine((suvo ? "SUVO – ništa nije premešteno. " : "") + "Fajlova: " + ish.Dokumenata + ", premešteno: " + ish.Snimljeno + ", fajla nema: " + ish.NemaSadrzaja + ", grešaka: " + ish.Greske.Count + ".");
            return ish;
        }
    }
}
