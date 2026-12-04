using System;
using System.Data;
using System.Data.SqlClient;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Modeli;

namespace Saobracaj.Planiranje.Podaci
{
    internal static class LokomotiveRepo
    {
        // Lozinka lokomotive je u starom šifarniku (dbo.Mesta.Password); čita se samo za šifarnik lokomotiva.
        internal static DataTable Lokomotive(bool samoAktivne, bool saLozinkom = false)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT l.ID, l.Broj, l.Naziv, l.SerijaID, s.Oznaka AS Serija, s.VrstaVuce, l.Vlasnistvo, l.Zakupodavac, " +
                    "l.ImaGPS, l.TechnodisID, l.MaticnaStanicaID, m.Naziv AS MaticnaStanica, l.Aktivna, l.IzvorniSmSifra, " +
                    (saLozinkom ? "(SELECT TOP 1 RTRIM(sm.Password) FROM dbo.Mesta sm WHERE sm.SmSifra = l.IzvorniSmSifra) AS Lozinka, " : "") +
                    "l.RowVer " +
                    "FROM planiranje.OP_Lokomotive l " +
                    "LEFT JOIN planiranje.OP_SerijeLokomotiva s ON s.ID = l.SerijaID " +
                    "LEFT JOIN planiranje.OP_Stanice m ON m.ID = l.MaticnaStanicaID " +
                    "WHERE (@sve = 1 OR l.Aktivna = 1) ORDER BY l.Broj",
                    "@sve", samoAktivne ? 0 : 1);
        }

        // OP_047: Planiranje, status (u putu, rasformirana) i ručna lokacija; dok skripta nije puštena, sve aktivne se planiraju.
        internal static bool ImaPlaniranje(SqlConnection c, SqlTransaction tx = null)
        {
            return !Db.Table(c, tx, "SELECT COL_LENGTH('planiranje.OP_Lokomotive', 'LokacijaStanicaID') AS a").Rows[0].IsNull("a");
        }

        // Aktivne lokomotive za ekran „Lokomotive za planiranje“ (Taskovi).
        internal static DataTable ZaPlaniranje()
        {
            using (var c = Db.Open())
            {
                bool ima = ImaPlaniranje(c);
                return Db.Table(c, null,
                    "SELECT l.ID, l.Broj, s.VrstaVuce, l.ImaGPS, " +
                    (ima ? "l.UPlaniranju, l.StatusPlana, l.LokacijaStanicaID, st.Naziv AS Lokacija, l.LokacijaVreme, l.LokacijaIzmenio, "
                         : "CAST(1 AS bit) AS UPlaniranju, CAST(NULL AS nvarchar(20)) AS StatusPlana, CAST(NULL AS int) AS LokacijaStanicaID, CAST(NULL AS nvarchar(200)) AS Lokacija, " +
                           "CAST(NULL AS datetime2) AS LokacijaVreme, CAST(NULL AS nvarchar(128)) AS LokacijaIzmenio, ") +
                    "m.Naziv AS MaticnaStanica, l.RowVer " +
                    "FROM planiranje.OP_Lokomotive l " +
                    "LEFT JOIN planiranje.OP_SerijeLokomotiva s ON s.ID = l.SerijaID " +
                    "LEFT JOIN planiranje.OP_Stanice m ON m.ID = l.MaticnaStanicaID " +
                    (ima ? "LEFT JOIN planiranje.OP_Stanice st ON st.ID = l.LokacijaStanicaID " : "") +
                    "WHERE l.Aktivna = 1 ORDER BY l.Broj");
            }
        }

        // Lokomotiva koja ne ulazi u planiranje nema status ni ručnu lokaciju; status traži stanicu.
        internal static void SacuvajPlaniranje(int id, byte[] rowVer, bool uPlaniranju, string status, int? stanica)
        {
            if (!uPlaniranju) { status = null; stanica = null; }
            if (status == null) stanica = null;
            if (status != null && StatusLokomotive.Naziv(status).Length == 0) throw new ArgumentException("Nepoznat status lokomotive: " + status);
            if (status != null && !stanica.HasValue) throw new InvalidOperationException("Za status „" + StatusLokomotive.Naziv(status) + "“ izaberite stanicu.");
            using (var c = Db.Open())
            {
                if (!ImaPlaniranje(c)) throw new InvalidOperationException("Planiranje i lokacija lokomotive traže skriptu OP_047_LokomotivaPlaniranje.sql na bazi.");
                PlaniranjeDb.IzvrsiSaRowVer(c, null,
                    "UPDATE planiranje.OP_Lokomotive SET UPlaniranju=@u, " +
                    "LokacijaVreme = CASE WHEN ISNULL(StatusPlana, N'') <> ISNULL(@s, N'') OR ISNULL(LokacijaStanicaID, 0) <> ISNULL(@st, 0) THEN SYSDATETIME() ELSE LokacijaVreme END, " +
                    "LokacijaIzmenio = CASE WHEN ISNULL(StatusPlana, N'') <> ISNULL(@s, N'') OR ISNULL(LokacijaStanicaID, 0) <> ISNULL(@st, 0) THEN @k ELSE LokacijaIzmenio END, " +
                    "StatusPlana=@s, LokacijaStanicaID=@st WHERE ID=@id AND RowVer=@rv",
                    "@u", uPlaniranju, "@s", (object)status, "@st", (object)stanica, "@k", PlaniranjeDb.Korisnik, "@id", id, "@rv", rowVer);
            }
        }

        internal static DataTable Serije()
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT ID, Oznaka, Opis, VrstaVuce, MasaT, MasaPoOsovini, SnagaKW, VmaxKmh, DuzinaM, Vlasnistvo, Aktivna, IzvorniID, RowVer " +
                    "FROM planiranje.OP_SerijeLokomotiva ORDER BY Oznaka");
        }

        // Masa se vodi samo na seriji; OP_Lokomotive.MasaT ostaje u bazi, ali je program ne koristi (OP_033).
        internal static void DodajLokomotivu(string broj, string naziv, int? serija, string vlasnistvo, string zakupodavac, bool gps, string technodis, int? maticna, bool aktivna)
        {
            using (var c = Db.Open())
            using (var cmd = Db.Command(c, null,
                "INSERT planiranje.OP_Lokomotive (Broj, Naziv, SerijaID, Vlasnistvo, Zakupodavac, ImaGPS, TechnodisID, MaticnaStanicaID, Aktivna) " +
                "VALUES (@b, @n, @s, @v, @z, @g, @t, @m, @a)",
                "@b", broj, "@n", (object)naziv, "@s", (object)serija, "@v", vlasnistvo, "@z", (object)zakupodavac, "@g", gps, "@t", (object)technodis, "@m", (object)maticna, "@a", aktivna))
                cmd.ExecuteNonQuery();
        }

        // lozinka == null: lozinka se ne menja. Inače se upisuje u dbo.Mesta.Password reda IzvorniSmSifra, u istoj transakciji.
        internal static void SacuvajLokomotivu(int id, byte[] rowVer, string broj, string naziv, int? serija, string vlasnistvo, string zakupodavac, bool gps, string technodis, int? maticna, bool aktivna, string lozinka = null)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    PlaniranjeDb.IzvrsiSaRowVer(c, tx,
                        "UPDATE planiranje.OP_Lokomotive SET Broj=@b, Naziv=@n, SerijaID=@s, Vlasnistvo=@v, Zakupodavac=@z, ImaGPS=@g, TechnodisID=@t, MaticnaStanicaID=@m, Aktivna=@a " +
                        "WHERE ID=@id AND RowVer=@rv",
                        "@b", broj, "@n", (object)naziv, "@s", (object)serija, "@v", vlasnistvo, "@z", (object)zakupodavac, "@g", gps, "@t", (object)technodis, "@m", (object)maticna, "@a", aktivna, "@id", id, "@rv", rowVer);
                    if (lozinka != null)
                        using (var cmd = Db.Command(c, tx,
                            "UPDATE sm SET Password = @p FROM dbo.Mesta sm JOIN planiranje.OP_Lokomotive l ON sm.SmSifra = l.IzvorniSmSifra WHERE l.ID = @id",
                            "@p", lozinka, "@id", id))
                            if (cmd.ExecuteNonQuery() == 0)
                                throw new InvalidOperationException("Lokomotiva nema red u starom šifarniku (Mesta), pa lozinka ne može da se upiše.");
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Oznaka serije je jedinstvena (UNIQUE u bazi); provera pre čuvanja daje razumljivu poruku. id = serija koja se menja.
        internal static bool PostojiOznakaSerije(string oznaka, int? id)
        {
            using (var c = Db.Open())
                return Convert.ToInt32(Db.Table(c, null,
                    "SELECT COUNT(*) AS N FROM planiranje.OP_SerijeLokomotiva WHERE Oznaka = @o AND (@id IS NULL OR ID <> @id)",
                    "@o", oznaka, "@id", (object)id).Rows[0]["N"]) > 0;
        }

        internal static void DodajSeriju(string oznaka, string opis, string vuca, decimal? masa, decimal? masaOsovine, decimal? snaga, int? vmax, decimal? duzina, string vlasnistvo, bool aktivna)
        {
            using (var c = Db.Open())
            using (var cmd = Db.Command(c, null,
                "INSERT planiranje.OP_SerijeLokomotiva (Oznaka, Opis, VrstaVuce, MasaT, MasaPoOsovini, SnagaKW, VmaxKmh, DuzinaM, Vlasnistvo, Aktivna) " +
                "VALUES (@o, @op, @v, @m, @mo, @s, @x, @d, @vl, @a)",
                "@o", oznaka, "@op", (object)opis, "@v", (object)vuca, "@m", (object)masa, "@mo", (object)masaOsovine,
                "@s", (object)snaga, "@x", (object)vmax, "@d", (object)duzina, "@vl", (object)vlasnistvo, "@a", aktivna))
                cmd.ExecuteNonQuery();
        }

        internal static void SacuvajSeriju(int id, byte[] rowVer, string oznaka, string opis, string vuca, decimal? masa, decimal? masaOsovine, decimal? snaga, int? vmax, decimal? duzina, string vlasnistvo, bool aktivna)
        {
            using (var c = Db.Open())
                PlaniranjeDb.IzvrsiSaRowVer(c, null,
                    "UPDATE planiranje.OP_SerijeLokomotiva SET Oznaka=@o, Opis=@op, VrstaVuce=@v, MasaT=@m, MasaPoOsovini=@mo, SnagaKW=@s, VmaxKmh=@x, DuzinaM=@d, Vlasnistvo=@vl, Aktivna=@a " +
                    "WHERE ID=@id AND RowVer=@rv",
                    "@o", oznaka, "@op", (object)opis, "@v", (object)vuca, "@m", (object)masa, "@mo", (object)masaOsovine,
                    "@s", (object)snaga, "@x", (object)vmax, "@d", (object)duzina, "@vl", (object)vlasnistvo, "@a", aktivna, "@id", id, "@rv", rowVer);
        }

        internal static DataTable Zauzetosti()
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT z.ID, z.LokomotivaID, l.Broj AS Lokomotiva, z.Vrsta, z.[Od], z.[Do], z.Projekat, z.Napomena, z.Kreirao, z.RowVer " +
                    "FROM planiranje.OP_LokomotivaZauzetost z JOIN planiranje.OP_Lokomotive l ON l.ID = z.LokomotivaID ORDER BY z.[Od] DESC");
        }

        // Zauzetost ne sme da se preklopi sa već dodeljenim poslom; provera i upis su u istoj transakciji.
        internal static void SacuvajZauzetost(int? id, byte[] rowVer, int lokomotiva, string vrsta, DateTime od, DateTime doVreme, string projekat, string napomena)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "OP_Lok_" + lokomotiva);
                    DataTable preklop = Db.Table(c, tx,
                        "SELECT COUNT(*) AS n FROM planiranje.OP_PosaoLokomotiva pl JOIN planiranje.OP_Posao p ON p.ID = pl.PosaoID " +
                        "WHERE pl.LokomotivaID=@l AND p.Status <> N'OTKAZAN' AND pl.[Od] < @do AND pl.[Do] > @od",
                        "@l", lokomotiva, "@od", od, "@do", doVreme);
                    if (Convert.ToInt32(preklop.Rows[0]["n"]) > 0)
                        throw new InvalidOperationException("Lokomotiva u tom periodu već ima dodeljen posao.");
                    if (id.HasValue)
                        PlaniranjeDb.IzvrsiSaRowVer(c, tx,
                            "UPDATE planiranje.OP_LokomotivaZauzetost SET LokomotivaID=@l, Vrsta=@v, [Od]=@od, [Do]=@do, Projekat=@p, Napomena=@n WHERE ID=@id AND RowVer=@rv",
                            "@l", lokomotiva, "@v", vrsta, "@od", od, "@do", doVreme, "@p", (object)projekat, "@n", (object)napomena, "@id", id.Value, "@rv", rowVer);
                    else
                        using (var cmd = Db.Command(c, tx,
                            "INSERT planiranje.OP_LokomotivaZauzetost (LokomotivaID, Vrsta, [Od], [Do], Projekat, Napomena, Kreirao) VALUES (@l, @v, @od, @do, @p, @n, @k)",
                            "@l", lokomotiva, "@v", vrsta, "@od", od, "@do", doVreme, "@p", (object)projekat, "@n", (object)napomena, "@k", PlaniranjeDb.Korisnik))
                            cmd.ExecuteNonQuery();
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        internal static void ObrisiZauzetost(int id, byte[] rowVer)
        {
            using (var c = Db.Open())
                PlaniranjeDb.IzvrsiSaRowVer(c, null, "DELETE FROM planiranje.OP_LokomotivaZauzetost WHERE ID=@id AND RowVer=@rv", "@id", id, "@rv", rowVer);
        }

        // Stari šifarnik se samo čita, a dodaju se samo serije i lokomotive kojih još nema.
        internal static int DopuniIzStarog()
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    int ukupno;
                    using (var cmd = Db.Command(c, tx,
                        "INSERT planiranje.OP_SerijeLokomotiva (Oznaka, Opis, IzvorniID) \n" +
                        "SELECT LEFT(RTRIM(ls.Oznaka), 20), NULLIF(RTRIM(ls.Opis), N''), ls.ID \n" +
                        "FROM dbo.LokomotivaSerija ls \n" +
                        "WHERE NULLIF(RTRIM(ls.Oznaka), N'') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM planiranje.OP_SerijeLokomotiva o WHERE o.Oznaka = LEFT(RTRIM(ls.Oznaka), 20))"))
                        ukupno = cmd.ExecuteNonQuery();
                    using (var cmd = Db.Command(c, tx,
                        "INSERT planiranje.OP_Lokomotive (Broj, Naziv, IzvorniSmSifra) \n" +
                        "SELECT LEFT(RTRIM(m.SmSifra), 20), NULLIF(RTRIM(m.SmNaziv), N''), LEFT(RTRIM(m.SmSifra), 20) \n" +
                        "FROM dbo.Mesta m \n" +
                        "WHERE m.Lokomotiva = 1 AND NULLIF(RTRIM(m.SmSifra), N'') IS NOT NULL \n" +
                        "AND NOT EXISTS (SELECT 1 FROM planiranje.OP_Lokomotive o WHERE o.IzvorniSmSifra = LEFT(RTRIM(m.SmSifra), 20) OR o.Broj = LEFT(RTRIM(m.SmSifra), 20))"))
                        ukupno += cmd.ExecuteNonQuery();
                    tx.Commit();
                    return ukupno;
                }
                catch { tx.Rollback(); throw; }
            }
        }
    }
}
