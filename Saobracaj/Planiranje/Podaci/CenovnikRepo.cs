using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // Cenovnik ponuda (OP_Cenovnik, OP_CenovnikStavka).
    internal static class CenovnikRepo
    {
        internal static DataTable Cenovnici()
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT c.ID, c.Vrsta, c.Godina, c.VaziOd, c.VaziDo, c.Valuta, " +
                    "CASE c.Vrsta WHEN N'RID' THEN N'RID roba ' ELSE N'Jeftina roba ' END + CAST(c.Godina AS nvarchar(4)) + N' (od ' + CONVERT(nvarchar(10), c.VaziOd, 104) + N')' AS Naziv, " +
                    "(SELECT COUNT(*) FROM planiranje.OP_CenovnikStavka s WHERE s.CenovnikID = c.ID) AS Stavki, " +
                    "(SELECT COUNT(*) FROM planiranje.OP_CenovnikStavka s WHERE s.CenovnikID = c.ID AND s.Cena IS NULL) AS Rupa, " +
                    "c.Izvor, c.Izmenio, c.Izmenjeno, c.RowVer " +
                    "FROM planiranje.OP_Cenovnik c ORDER BY c.VaziOd DESC, c.Vrsta");
        }

        internal static List<CenovnikRed> Redovi(int cenovnikId)
        {
            var redovi = new List<CenovnikRed>();
            using (var c = Db.Open())
                foreach (DataRow r in Db.Table(c, null,
                    "SELECT KmOd, KmDo, MasaT, Cena, Cena2026 FROM planiranje.OP_CenovnikStavka WHERE CenovnikID = @id ORDER BY KmOd, MasaT",
                    "@id", cenovnikId).Rows)
                    redovi.Add(new CenovnikRed
                    {
                        KmOd = Convert.ToInt32(r["KmOd"]),
                        KmDo = Convert.ToInt32(r["KmDo"]),
                        MasaT = Convert.ToInt32(r["MasaT"]),
                        Cena = PlanRepo.Dec(r, "Cena"),
                        Cena2026 = PlanRepo.Dec(r, "Cena2026")
                    });
            return redovi;
        }

        // Pojas × masa za ekran Pregled; uz „sa 2026“ pored svake cene je i cena 2026.
        internal static DataTable Pregled(int cenovnikId, bool sa2026)
        {
            List<CenovnikRed> redovi = Redovi(cenovnikId);
            int[] mase = redovi.Select(r => r.MasaT).Distinct().OrderBy(m => m).ToArray();
            var t = new DataTable();
            t.Columns.Add("Pojas (km)", typeof(string));
            foreach (int m in mase)
            {
                t.Columns.Add(m + " t", typeof(decimal));
                if (sa2026) t.Columns.Add(m + " t (2026)", typeof(decimal));
            }
            foreach (var pojas in redovi.GroupBy(r => r.KmOd).OrderBy(g => g.Key))
            {
                DataRow red = t.NewRow();
                red[0] = pojas.First().Pojas;
                foreach (CenovnikRed r in pojas)
                {
                    if (r.Cena.HasValue) red[r.MasaT + " t"] = Math.Round(r.Cena.Value, 2);
                    if (sa2026 && r.Cena2026.HasValue) red[r.MasaT + " t (2026)"] = Math.Round(r.Cena2026.Value, 2);
                }
                t.Rows.Add(red);
            }
            return t;
        }

        // Cenovnik za obračun. Do odluke korisnika (pitanje 5) važi najnoviji cenovnik vrste, bez obzira na datum ponude.
        internal static CenovnikPodaci ZaObracun(string vrsta, DateTime datumPonude, bool poDatumu = false)
        {
            CenovnikPodaci p = null;
            using (var c = Db.Open())
            {
                DataTable t = Db.Table(c, null,
                    "SELECT TOP 1 ID, Vrsta, Godina, VaziOd, VaziDo, Valuta FROM planiranje.OP_Cenovnik WHERE Vrsta = @v " +
                    "AND (@poDatumu = 0 OR (VaziOd <= @d AND (VaziDo IS NULL OR VaziDo >= @d))) ORDER BY VaziOd DESC",
                    "@v", vrsta, "@poDatumu", poDatumu, "@d", datumPonude.Date);
                if (t.Rows.Count == 0) return null;
                DataRow r = t.Rows[0];
                p = new CenovnikPodaci
                {
                    ID = Convert.ToInt32(r["ID"]),
                    Vrsta = Convert.ToString(r["Vrsta"]),
                    Godina = Convert.ToInt16(r["Godina"]),
                    VaziOd = Convert.ToDateTime(r["VaziOd"]),
                    VaziDo = PlanRepo.Dat(r, "VaziDo"),
                    Valuta = Convert.ToString(r["Valuta"])
                };
            }
            p.Redovi = Redovi(p.ID);
            return p;
        }

        // Ponovni uvoz iste vrste i datuma „važi od“ zamenjuje stavke; sve u jednoj transakciji.
        internal static void Uvezi(UvozCenovnika uvoz, DateTime vaziOd)
        {
            if (uvoz.ImaGresaka) throw new InvalidOperationException("Uvoz ima greške i ne može da se upiše.");
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "OP_Cenovnik");
                    foreach (ListUvoza l in uvoz.Listovi)
                    {
                        string izvor = System.IO.Path.GetFileName(uvoz.Fajl) + ", list „" + l.NazivLista + "“";
                        if (izvor.Length > 200) izvor = izvor.Substring(0, 200);
                        int id;
                        using (var cmd = Db.Command(c, tx,
                            "DECLARE @id int; SELECT @id = ID FROM planiranje.OP_Cenovnik WITH (UPDLOCK) WHERE Vrsta = @v AND VaziOd = @od; " +
                            "IF @id IS NULL BEGIN " +
                            "  INSERT planiranje.OP_Cenovnik (Vrsta, Godina, VaziOd, Valuta, Izvor, Izmenio) VALUES (@v, @g, @od, 'EUR', @i, @k); SET @id = SCOPE_IDENTITY(); " +
                            "END ELSE " +
                            "  UPDATE planiranje.OP_Cenovnik SET Godina = @g, Izvor = @i, Izmenio = @k, Izmenjeno = SYSDATETIME() WHERE ID = @id; " +
                            "DELETE planiranje.OP_CenovnikStavka WHERE CenovnikID = @id; SELECT @id;",
                            "@v", l.Vrsta, "@g", (short)uvoz.Godina, "@od", vaziOd.Date, "@i", izvor, "@k", PlaniranjeDb.Korisnik))
                            id = Convert.ToInt32(cmd.ExecuteScalar());

                        foreach (CenovnikRed r in l.Redovi)
                            using (var cmd = Db.Command(c, tx,
                                "INSERT planiranje.OP_CenovnikStavka (CenovnikID, KmOd, KmDo, MasaT, Cena, Cena2026) VALUES (@id, @od, @do, @m, @c, @c26)",
                                "@id", id, "@od", r.KmOd, "@do", r.KmDo, "@m", r.MasaT, "@c", (object)r.Cena, "@c26", (object)r.Cena2026))
                                cmd.ExecuteNonQuery();
                    }
                    tx.Commit();
                }
                catch { try { tx.Rollback(); } catch (InvalidOperationException) { } throw; }
            }
        }
    }
}
