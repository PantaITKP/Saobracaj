using System;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// Snimak poslova iz planiranje.tmp* (posao sa nazivima stanica i platioca, broj teretnica i stavki, teretnice bez posla, događaji, dokumenti) – samo
    /// čitanje. Provera: poslovi_provera.json (Izvor = 'Provera', svi). v3.2.4 (H): agent – poslovi_agent.json uz dnevni INDEKS (Izvor = 'Agent',
    /// otvoreni ili menjani tog dana), isti format.
    /// </summary>
    internal static class SnimakPoslova
    {
        public static JObject Napravi(string konekcija, string izvor, DateTime? dan = null)
        {
            var iz = UpisUBazu.NormIzvor(izvor);
            var j = new JObject { ["izvor"] = iz, ["dan"] = dan?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["snimljeno"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) };
            using (var c = UpisUBazu.Otvori(konekcija))
            {
                JArray Upit(string sql)
                {
                    var arr = new JArray();
                    using (var cmd = new System.Data.SqlClient.SqlCommand(sql, c) { CommandTimeout = 120 })
                    {
                        cmd.Parameters.AddWithValue("@iz", iz);
                        cmd.Parameters.AddWithValue("@od", (object)dan?.Date ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@do", (object)dan?.Date.AddDays(1) ?? DBNull.Value);
                        using (var r = cmd.ExecuteReader())
                            while (r.Read())
                            {
                                var o = new JObject();
                                for (int i = 0; i < r.FieldCount; i++)
                                {
                                    if (r.GetValue(i) is byte[]) continue;   // RowVer
                                    o[r.GetName(i)] = r.IsDBNull(i) ? JValue.CreateNull() : r.GetValue(i) is DateTime dt ? (JToken)dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : JToken.FromObject(r.GetValue(i));
                                }
                                arr.Add(o);
                            }
                    }
                    return arr;
                }
                const string uDanu = " AND (@od IS NULL OR (j.Kreirano >= @od AND j.Kreirano < @do) OR (j.Izmenjeno >= @od AND j.Izmenjeno < @do))";
                j["poslovi"] = Upit(@"SELECT j.*, so.Naziv AS OtpravnaNaziv, su.Naziv AS UputnaNaziv, s1.Naziv AS Stanica1Naziv, s2.Naziv AS Stanica2Naziv, s3.Naziv AS Stanica3Naziv,
    pl.PaNaziv AS PlatilacNaziv, (SELECT COUNT(*) FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID) AS Teretnica,
    (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = j.ID) AS Stavki,
    (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0) AS StavkiAktivnih,
    (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 1 ORDER BY t.ID DESC)) AS T1Stavki,
    (SELECT TOP 1 REPLACE(REPLACE(s.BrojKola, ' ', ''), '-', '') FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 1 ORDER BY t.ID DESC) ORDER BY s.RB, s.ID) AS T1PrvaKola,
    (SELECT TOP 1 REPLACE(REPLACE(s.BrojKola, ' ', ''), '-', '') FROM planiranje.tmpTeretnicaStavke s WHERE s.RB = 21 AND s.BrojTeretnice = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 1 ORDER BY t.ID DESC) ORDER BY s.ID) AS T1KolaRb21,
    (SELECT SUM(s.Tara) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 1 ORDER BY t.ID DESC)) AS T1Tara,
    (SELECT CASE WHEN MIN(ISNULL(s.Duzina, 0)) > 0 THEN SUM(s.Duzina) END FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 1 ORDER BY t.ID DESC)) AS T1Duzina,
    (SELECT CASE WHEN COUNT(*) > 0 AND MIN(s.RB) = 1 AND MAX(s.RB) = COUNT(*) AND COUNT(DISTINCT s.RB) = COUNT(*) THEN 1 ELSE 0 END FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 1 ORDER BY t.ID DESC)) AS T1RbRedom,
    (SELECT MIN(s.BrojOsovina) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 1 ORDER BY t.ID DESC)) AS T1OsovineMin,
    (SELECT MAX(s.BrojOsovina) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 1 ORDER BY t.ID DESC)) AS T1OsovineMax,
    (SELECT t2.StanicaOd FROM planiranje.tmpTeretnica t2 WHERE t2.ID = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 1 ORDER BY t.ID DESC)) AS T1Od,
    (SELECT t2.StanicaDo FROM planiranje.tmpTeretnica t2 WHERE t2.ID = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 1 ORDER BY t.ID DESC)) AS T1Do,
    (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 2 ORDER BY t.ID DESC)) AS T2Stavki,
    (SELECT TOP 1 REPLACE(REPLACE(s.BrojKola, ' ', ''), '-', '') FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 2 ORDER BY t.ID DESC) ORDER BY s.RB, s.ID) AS T2PrvaKola,
    (SELECT SUM(s.Tara) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 2 ORDER BY t.ID DESC)) AS T2Tara,
    (SELECT CASE WHEN MIN(ISNULL(s.Duzina, 0)) > 0 THEN SUM(s.Duzina) END FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 2 ORDER BY t.ID DESC)) AS T2Duzina,
    (SELECT CASE WHEN COUNT(*) > 0 AND MIN(s.RB) = 1 AND MAX(s.RB) = COUNT(*) AND COUNT(DISTINCT s.RB) = COUNT(*) THEN 1 ELSE 0 END FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 2 ORDER BY t.ID DESC)) AS T2RbRedom,
    (SELECT MIN(s.BrojOsovina) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 2 ORDER BY t.ID DESC)) AS T2OsovineMin,
    (SELECT MAX(s.BrojOsovina) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 2 ORDER BY t.ID DESC)) AS T2OsovineMax,
    (SELECT t2.StanicaOd FROM planiranje.tmpTeretnica t2 WHERE t2.ID = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 2 ORDER BY t.ID DESC)) AS T2Od,
    (SELECT t2.StanicaDo FROM planiranje.tmpTeretnica t2 WHERE t2.ID = (SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = j.ID AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(t.Grupa, 1) = 2 ORDER BY t.ID DESC)) AS T2Do
FROM planiranje.tmpJobs j
LEFT JOIN planiranje.OP_Stanice so ON so.ID = j.OtpravnaID LEFT JOIN planiranje.OP_Stanice su ON su.ID = j.UputnaID
LEFT JOIN planiranje.OP_Stanice s1 ON s1.ID = j.Stanica1ID LEFT JOIN planiranje.OP_Stanice s2 ON s2.ID = j.Stanica2ID LEFT JOIN planiranje.OP_Stanice s3 ON s3.ID = j.Stanica3ID
LEFT JOIN dbo.Partnerji pl ON pl.PaSifra = j.PlatilacID
WHERE j.Izvor = @iz" + uDanu + " ORDER BY j.ID");
                j["teretnice_bez_posla"] = Upit("SELECT ID, Referenca, KljucPosiljke, KljucSpiska, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) AS Stavki FROM planiranje.tmpTeretnica t WHERE t.Izvor = @iz AND t.JobID IS NULL"
                                                 + " AND (@od IS NULL OR (t.Kreirano >= @od AND t.Kreirano < @do))");
                j["dogadjaji"] = Upit("SELECT d.ID, d.JobID, d.DokumentID, d.Tip, d.MestoID, d.MestoTekst, d.Vreme, d.VremeTekst, d.VremenskaZona, d.Vrednost, d.Pouzdanost FROM planiranje.tmpJobsDogadjaj d WHERE d.Izvor = @iz"
                                       + " AND (@od IS NULL OR (d.Kreirano >= @od AND d.Kreirano < @do)) ORDER BY d.ID");
                j["dokumenti"] = Upit("SELECT d.ID, d.UID, d.ImeFajla, d.TipDokumenta, d.JobID, d.TeretnicaID FROM planiranje.tmpDokument d WHERE d.Izvor = @iz"
                                       + " AND (@od IS NULL OR (d.Obradjeno >= @od AND d.Obradjeno < @do)) ORDER BY d.ID");
            }
            return j;
        }

        public static string Sacuvaj(JObject j, string fajl)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(fajl));
            var tmp = fajl + ".tmp";
            File.WriteAllText(tmp, j.ToString(Formatting.Indented), new UTF8Encoding(false));
            if (File.Exists(fajl)) File.Delete(fajl);
            File.Move(tmp, fajl);
            return fajl;
        }
    }
}
