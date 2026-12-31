using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Podaci
{
    // Dokumentacija JOBS-a (OP_046), kao dokumenta najave (dbo.NajavaDokumenta, forma Dokumenta najava):
    // fajl se kopira na server po vrsti, a u bazi ostaje putanja. Dokumenta izvorne najave se samo prikazuju.
    internal static class JobsDokumentaRepo
    {
        // Isti server kao dokumenta najave; JOBS ima svoj folder (broj JOBS-a i broj najave se mogu poklopiti).
        internal static string Koren = @"\\192.168.1.6\Saobracaj\JOBS";

        // Naziv vrste i folder, kao na formi Dokumenta najava.
        internal static readonly string[][] Vrste =
        {
            new[] { "Tovarni list", "TovarniList" },
            new[] { "CIM", "CIM" },
            new[] { "CIT 23", "CIT23" },
            new[] { "Račun", "Racuni" },
            new[] { "Prijemna teretnica", "PrijemnaTeretnica" },
            new[] { "Ostalo", "Ostalo" }
        };

        internal const string Ostalo = "Ostalo";

        internal sealed class DokumentaPosla
        {
            internal DataTable Lista;
            internal string TipPrevoza;
            internal int? NajavaID;
            // Tabela OP_JobsDokument postoji (OP_046); bez nje se vide samo dokumenta najave.
            internal bool ImaTabelu;
        }

        // Koja dokumenta tip prevoza traži, isto kao forma Dokumenta najava (polja koja ona uključuje po tipu).
        internal static string[] Ocekivana(string tipPrevoza)
        {
            switch ((tipPrevoza ?? "").Trim())
            {
                case "Unutrašnji prazan":
                case "Unutrašnji pun": return new[] { "Tovarni list" };
                case "Uvoz/Izvoz/Tranzit prazno":
                case "Izvoz tovareno": return new[] { "CIM", "CIT 23" };
                case "Uvoz/Tranzit tovareno": return new[] { "CIM", "CIT 23", "Račun" };
                default: return new string[0];
            }
        }

        private static string Folder(string vrsta)
        {
            string[] v = Vrste.FirstOrDefault(x => x[0] == vrsta);
            return v != null ? v[1] : Ostalo;
        }

        // Vrsta dokumenta najave po folderu u putanji (\TovarniList\, \CIM\ ...).
        private static string VrstaIzPutanje(string putanja)
        {
            string folder = Path.GetFileName(Path.GetDirectoryName(putanja ?? "") ?? "");
            string[] v = Vrste.FirstOrDefault(x => string.Equals(x[1], folder, StringComparison.OrdinalIgnoreCase));
            return v != null ? v[0] : Ostalo;
        }

        internal static string FolderPosla(int jobId)
        {
            return Path.Combine(Koren, jobId.ToString());
        }

        internal static DokumentaPosla Ucitaj(int jobId)
        {
            var t = new DataTable();
            t.Columns.Add("ID", typeof(int));
            t.Columns.Add("Izvor");
            t.Columns.Add("Vrsta");
            t.Columns.Add("Fajl");
            t.Columns.Add("Napomena");
            t.Columns.Add("Dodao");
            t.Columns.Add("Dodato", typeof(DateTime));
            t.Columns.Add("Putanja");
            var p = new DokumentaPosla { Lista = t };
            using (var c = Db.Open())
            {
                DataRow job = Db.Table(c, null,
                    "IF OBJECT_ID(N'dbo.TipSaobPrevoza', N'U') IS NOT NULL " +
                    "SELECT j.IzvornaNajavaID, (SELECT TOP 1 RTRIM(tp.Naziv) FROM dbo.TipSaobPrevoza tp WHERE tp.ID = j.TipPrevozaID) AS TipPrevoza FROM planiranje.OP_Jobs j WHERE j.ID = @j " +
                    "ELSE SELECT j.IzvornaNajavaID, CAST(NULL AS nvarchar(100)) AS TipPrevoza FROM planiranje.OP_Jobs j WHERE j.ID = @j", "@j", jobId)
                    .Rows.Cast<DataRow>().FirstOrDefault();
                if (job == null) throw new InvalidOperationException("Posao " + jobId + " više ne postoji.");
                p.NajavaID = job.IsNull("IzvornaNajavaID") ? (int?)null : Convert.ToInt32(job["IzvornaNajavaID"]);
                p.TipPrevoza = job.IsNull("TipPrevoza") ? null : Convert.ToString(job["TipPrevoza"]);
                p.ImaTabelu = !Db.Table(c, null, "SELECT OBJECT_ID(N'planiranje.OP_JobsDokument', N'U') AS t").Rows[0].IsNull("t");
                if (p.ImaTabelu)
                    foreach (DataRow r in Db.Table(c, null,
                        "SELECT ID, Vrsta, NazivFajla, Putanja, Napomena, Dodao, Dodato FROM planiranje.OP_JobsDokument WHERE JobID = @j ORDER BY Vrsta, Dodato, ID", "@j", jobId).Rows)
                        t.Rows.Add(r["ID"], "JOBS", r["Vrsta"], r["NazivFajla"], r["Napomena"], r["Dodao"], r["Dodato"], r["Putanja"]);
                bool imaNajavu = !Db.Table(c, null, "SELECT OBJECT_ID(N'dbo.NajavaDokumenta', N'U') AS t").Rows[0].IsNull("t");
                if (p.NajavaID.HasValue && imaNajavu)
                    foreach (DataRow r in Db.Table(c, null, "SELECT ID, Putanja FROM dbo.NajavaDokumenta WHERE IDNajave = @n ORDER BY ID", "@n", p.NajavaID.Value).Rows)
                    {
                        string putanja = Convert.ToString(r["Putanja"]).Trim();
                        t.Rows.Add(r["ID"], "Najava " + p.NajavaID.Value, VrstaIzPutanje(putanja), Path.GetFileName(putanja), null, null, DBNull.Value, putanja);
                    }
            }
            return p;
        }

        // Fajl se kopira u folder vrste; isti naziv dobija dodatak _2, _3 ... Ako upis u bazu ne uspe, kopija se briše.
        internal static string Dodaj(int jobId, string vrsta, string izvor, string napomena)
        {
            if (!File.Exists(izvor)) throw new FileNotFoundException("Fajl ne postoji: " + izvor);
            string folder = Path.Combine(FolderPosla(jobId), Folder(vrsta));
            Directory.CreateDirectory(folder);
            string naziv = Path.GetFileNameWithoutExtension(izvor).Replace(" ", "_"), ekstenzija = Path.GetExtension(izvor);
            string cilj = Path.Combine(folder, naziv + ekstenzija);
            for (int i = 2; File.Exists(cilj); i++) cilj = Path.Combine(folder, naziv + "_" + i + ekstenzija);
            File.Copy(izvor, cilj);
            try
            {
                using (var c = Db.Open())
                using (var cmd = Db.Command(c, null,
                    "INSERT planiranje.OP_JobsDokument (JobID, Vrsta, NazivFajla, Putanja, Napomena, Dodao) VALUES (@j, @v, @f, @p, @n, @k)",
                    "@j", jobId, "@v", vrsta, "@f", Path.GetFileName(cilj), "@p", cilj, "@n", (object)napomena, "@k", PlaniranjeDb.Korisnik))
                    cmd.ExecuteNonQuery();
                JobsRepo.Zapisi(jobId, "DOKUMENT", vrsta + ": dodat " + Path.GetFileName(cilj) + ".");
            }
            catch
            {
                try { File.Delete(cilj); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                throw;
            }
            return cilj;
        }

        // Kao na najavi: briše se red, a fajl ostaje na serveru.
        internal static void Obrisi(int jobId, int id)
        {
            using (var c = Db.Open())
            {
                DataRow r = Db.Table(c, null, "SELECT Vrsta, NazivFajla FROM planiranje.OP_JobsDokument WHERE ID = @id AND JobID = @j", "@id", id, "@j", jobId).Rows.Cast<DataRow>().FirstOrDefault();
                if (r == null) throw new InvalidOperationException("Dokument više ne postoji.");
                using (var cmd = Db.Command(c, null, "DELETE planiranje.OP_JobsDokument WHERE ID = @id AND JobID = @j", "@id", id, "@j", jobId))
                    cmd.ExecuteNonQuery();
                JobsRepo.Zapisi(jobId, "DOKUMENT", r["Vrsta"] + ": uklonjen " + r["NazivFajla"] + " (fajl ostaje na serveru).");
            }
        }

        private static readonly string[] Slike = { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff" };

        // Kao „Dokumentacija pripremljena, formiraj PDF“ na najavi: PDF-ovi i slike redom u jedan PDF (Izlaz\Objedinjen.pdf).
        // Vraća putanju i broj preskočenih fajlova (drugi format ili ne postoji).
        internal static string Objedini(int jobId, IEnumerable<string> putanje, out int preskoceno)
        {
            List<string> fajlovi = putanje.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            List<string> ulaz = fajlovi.Where(x => File.Exists(x) && (Path.GetExtension(x).Equals(".pdf", StringComparison.OrdinalIgnoreCase) || Slike.Contains(Path.GetExtension(x).ToLowerInvariant()))).ToList();
            preskoceno = fajlovi.Count - ulaz.Count;
            if (ulaz.Count == 0) throw new InvalidOperationException("Nema PDF ni slika za objedinjavanje.");
            string folder = Path.Combine(FolderPosla(jobId), "Izlaz");
            Directory.CreateDirectory(folder);
            string cilj = Path.Combine(folder, "Objedinjen_" + jobId + ".pdf");
            using (var fs = new FileStream(cilj, FileMode.Create))
            {
                var doc = new iTextSharp.text.Document(iTextSharp.text.PageSize.A4);
                var kopija = new iTextSharp.text.pdf.PdfCopy(doc, fs);
                doc.Open();
                foreach (string f in ulaz)
                {
                    if (Path.GetExtension(f).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
                    {
                        var r = new iTextSharp.text.pdf.PdfReader(f);
                        kopija.AddDocument(r);
                        r.Close();
                    }
                    else
                    {
                        var r = new iTextSharp.text.pdf.PdfReader(SlikaUPdf(f));
                        kopija.AddDocument(r);
                        r.Close();
                    }
                }
                doc.Close();
            }
            return cilj;
        }

        // Slika na jednoj A4 strani, umanjena da stane.
        private static byte[] SlikaUPdf(string slika)
        {
            using (var ms = new MemoryStream())
            {
                var doc = new iTextSharp.text.Document(iTextSharp.text.PageSize.A4, 30, 30, 30, 30);
                iTextSharp.text.pdf.PdfWriter.GetInstance(doc, ms);
                doc.Open();
                iTextSharp.text.Image img = iTextSharp.text.Image.GetInstance(slika);
                img.ScaleToFit(doc.PageSize.Width - 60, doc.PageSize.Height - 60);
                img.Alignment = iTextSharp.text.Element.ALIGN_CENTER;
                doc.Add(img);
                doc.Close();
                return ms.ToArray();
            }
        }
    }
}
