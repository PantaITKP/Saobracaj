using System;
using System.Data;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Podaci
{
    // Važeća porudžbina po platiocu (OP_059, 08.12.2026): najviše jedna po platiocu (ključ tabele je PlatilacID).
    // Obeležavanje nove porudžbine istog platioca u istoj transakciji skida prethodnu; svaka promena ide u istoriju.
    // Ponude u porudžbinu prenosi stavke samo u važeću porudžbinu (PonudaUNarudzbinuRepo.VazecaNarudzbina).
    internal static class VazecePorudzbineRepo
    {
        internal static DateTime OdDatuma
        {
            get { return new DateTime(DateTime.Today.Year - 1, 1, 1); }
        }

        // Porudžbine od datuma; „Važeća“ je čekirana za važeću porudžbinu svog platioca. Važeće porudžbine se prikazuju i kad su starije.
        internal static DataTable Lista(DateTime od)
        {
            using (var c = Db.Open())
            {
                if (Db.Table(c, null, "SELECT OBJECT_ID(N'planiranje.OP_VazecaPorudzbina') AS O").Rows[0].IsNull(0))
                    throw new InvalidOperationException("Na bazi nema tabele važećih porudžbina: pustite skriptu OP_059_VazecaPorudzbina.sql.");
                DataTable t = Db.Table(c, null,
                    "SELECT CAST(CASE WHEN v.NaStNar IS NULL THEN 0 ELSE 1 END AS bit) AS [Važeća], n.NaStNar AS Broj, n.NaDatNar AS Datum, " +
                    "RTRIM(pa.PaNaziv) AS Platilac, n.NaPartPlac AS [Šifra platioca], RTRIM(n.NaAliasStatus) AS Status, RTRIM(n.NaModul) AS Modul, " +
                    "RTRIM(n.NaStKupNar) AS [Br. kupca], RTRIM(n.NaValutaCene) AS Valuta, n.NaZnes AS Iznos, ISNULL(s.Stavki, 0) AS Stavki, o.Ponuda AS [Iz ponude], " +
                    "v.Izmenio AS [Obeležio], v.Izmenjeno AS [Obeleženo] " +
                    "FROM dbo.Narocilo n " +
                    "LEFT JOIN planiranje.OP_VazecaPorudzbina v ON v.NaStNar = n.NaStNar AND v.PlatilacID = n.NaPartPlac " +
                    "LEFT JOIN dbo.Partnerji pa ON pa.PaSifra = n.NaPartPlac " +
                    "LEFT JOIN (SELECT NaPStNar, COUNT(*) AS Stavki FROM dbo.NarociloPostav GROUP BY NaPStNar) s ON s.NaPStNar = n.NaStNar " +
                    "LEFT JOIN (SELECT NaPStNar, MAX(NaPStDokRef) AS Ponuda FROM dbo.NarociloPostav WHERE RTRIM(NaPVrstDokRef) = 'PON' GROUP BY NaPStNar) o ON o.NaPStNar = n.NaStNar " +
                    "WHERE n.NaDatNar >= @od OR v.NaStNar IS NOT NULL " +
                    "ORDER BY pa.PaNaziv, n.NaDatNar DESC, n.NaStNar DESC", "@od", od);
                foreach (DataColumn k in t.Columns) k.ReadOnly = false;
                t.AcceptChanges();
                return t;
            }
        }

        // vazeca = true: porudžbina postaje važeća za svog platioca, a prethodna važeća tog platioca (ako je ima) prestaje da važi.
        // vazeca = false: porudžbina više nije važeća (platilac ostaje bez važeće). Vraća poruku za korisnika.
        internal static string Postavi(int narudzbina, bool vazeca)
        {
            string korisnik = PlaniranjeDb.Korisnik;
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    DataTable n = Db.Table(c, tx, "SELECT NaPartPlac, RTRIM(NaAliasStatus) AS Status FROM dbo.Narocilo WHERE NaStNar = @n", "@n", narudzbina);
                    if (n.Rows.Count == 0 || n.Rows[0].IsNull("NaPartPlac")) throw new InvalidOperationException("Porudžbina " + narudzbina + " ne postoji u Largu ili nema platioca.");
                    int platilac = Convert.ToInt32(n.Rows[0]["NaPartPlac"]);
                    Db.Lock(c, tx, "OP_VazecaPorudzbina_" + platilac);
                    DataTable pre = Db.Table(c, tx, "SELECT NaStNar FROM planiranje.OP_VazecaPorudzbina WHERE PlatilacID = @p", "@p", platilac);
                    int? prethodna = pre.Rows.Count == 0 ? (int?)null : Convert.ToInt32(pre.Rows[0][0]);
                    string poruka;
                    if (vazeca)
                    {
                        if (prethodna == narudzbina) { tx.Rollback(); return "Porudžbina " + narudzbina + " je već važeća."; }
                        if (prethodna.HasValue)
                        {
                            Izvrsi(c, tx, "UPDATE planiranje.OP_VazecaPorudzbina SET NaStNar = @n, Izmenio = @k, Izmenjeno = SYSDATETIME() WHERE PlatilacID = @p", narudzbina, korisnik, platilac);
                            Istorija(c, tx, platilac, prethodna.Value, false, korisnik);
                        }
                        else Izvrsi(c, tx, "INSERT planiranje.OP_VazecaPorudzbina (PlatilacID, NaStNar, Izmenio) VALUES (@p, @n, @k)", narudzbina, korisnik, platilac);
                        Istorija(c, tx, platilac, narudzbina, true, korisnik);
                        string status = Convert.ToString(n.Rows[0]["Status"]);
                        poruka = "Porudžbina " + narudzbina + " je sada važeća za platioca " + platilac + "."
                            + (prethodna.HasValue ? " Porudžbina " + prethodna + " više nije važeća." : "")
                            + (status == "ZA" || status == "ST" ? " Pažnja: porudžbina je u statusu " + status + "." : "");
                    }
                    else
                    {
                        if (prethodna != narudzbina) { tx.Rollback(); return "Porudžbina " + narudzbina + " nije važeća."; }
                        Izvrsi(c, tx, "DELETE planiranje.OP_VazecaPorudzbina WHERE PlatilacID = @p AND NaStNar = @n", narudzbina, korisnik, platilac);
                        Istorija(c, tx, platilac, narudzbina, false, korisnik);
                        poruka = "Porudžbina " + narudzbina + " više nije važeća; platilac " + platilac + " nema važeću porudžbinu.";
                    }
                    tx.Commit();
                    return poruka;
                }
                catch
                {
                    try { tx.Rollback(); } catch (InvalidOperationException) { }
                    throw;
                }
            }
        }

        private static void Izvrsi(System.Data.SqlClient.SqlConnection c, System.Data.SqlClient.SqlTransaction tx, string sql, int narudzbina, string korisnik, int platilac)
        {
            using (var cmd = Db.Command(c, tx, sql, "@n", narudzbina, "@k", korisnik, "@p", platilac))
                cmd.ExecuteNonQuery();
        }

        private static void Istorija(System.Data.SqlClient.SqlConnection c, System.Data.SqlClient.SqlTransaction tx, int platilac, int narudzbina, bool vazeca, string korisnik)
        {
            using (var cmd = Db.Command(c, tx, "INSERT planiranje.OP_VazecaPorudzbinaIstorija (PlatilacID, NaStNar, Vazeca, Izmenio) VALUES (@p, @n, @v, @k)",
                "@p", platilac, "@n", narudzbina, "@v", vazeca, "@k", korisnik))
                cmd.ExecuteNonQuery();
        }
    }
}
