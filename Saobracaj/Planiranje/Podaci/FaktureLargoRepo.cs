using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // Largo faktura (dbo.Faktura, dbo.FakturaPostav, dbo.BankeFak) iz stavke porudžbenice ili iz Joba (docs/FAKTURA_IZ_PORUDZBINE.md).
    // Pravila:
    //  - Faktura se upisuje u statusu OD; preračun, potvrda i štampa ostaju u Largu.
    //  - Piše se u dbo.Faktura, dbo.FakturaPostav, dbo.BankeFak (nove stavke), dbo.NarociloPostav (samo NaPKolOdpr += količina)
    //    i planiranje.OP_JobFaktura; ništa se ne briše.
    //  - Svaki upis ide prvo kao PROBNI (transakcija se poništava). Stvarni upis važi kad je FAKTURA_LARGO_UPIS = 1 (OP_074).
    internal static class FaktureLargoRepo
    {
        internal const string KljucUpis = "FAKTURA_LARGO_UPIS";
        internal const string Pogled = "planiranje.OP_vJobZaFakturisanje";
        private const int StatusPredato = 7;

        // Porudžbenice i fakture od 1.1. prethodne godine.
        internal static DateTime OdDatuma
        {
            get { return new DateTime(DateTime.Today.Year - 1, 1, 1); }
        }

        internal static bool UpisOmogucen()
        {
            return LargoUpis.UpisOmogucen(KljucUpis);
        }

        // ---------- Čitanje ----------

        // Platioci sa potvrđenom porudžbenicom (ova i prethodna godina) ili sa predatim Jobom.
        internal static DataTable Platioci()
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT pa.PaSifra AS ID, RTRIM(pa.PaNaziv) + ' (' + CAST(pa.PaSifra AS varchar(10)) + ')' AS Naziv FROM dbo.Partnerji pa " +
                    "WHERE pa.PaSifra IN (SELECT NaPartPlac FROM dbo.Narocilo WHERE RTRIM(NaStatus) = 'PO' AND NaDatNar >= @od) " +
                    "   OR pa.PaSifra IN (SELECT PlatilacID FROM planiranje.OP_Jobs WHERE Status = @s AND PlatilacID IS NOT NULL) " +
                    "ORDER BY pa.PaNaziv, pa.PaSifra", "@od", OdDatuma, "@s", StatusPredato);
        }

        // Računi banaka sa faktura (dbo.BankeFak) ove i prethodne godine.
        internal static DataTable Banke()
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT b.BFSifraBa AS ID, CAST(b.BFSifraBa AS varchar(10)) + ' · ' + RTRIM(MAX(b.BFTransRac)) + ' ' + RTRIM(ISNULL(MAX(b.BFOpomba), '')) AS Naziv " +
                    "FROM dbo.BankeFak b WHERE b.BFStFak >= @od AND b.BFSifraBa IS NOT NULL GROUP BY b.BFSifraBa ORDER BY b.BFSifraBa",
                    "@od", (DateTime.Today.Year - 1) * 10000);
        }

        // Šifre PDV-a iz dbo.Davek; „PDV“ je u DavSifra (DavVrsta je oznaka člana zakona).
        internal static DataTable Porezi()
        {
            using (var c = Db.Open())
                return Porezi(c, null);
        }

        private static DataTable Porezi(SqlConnection c, SqlTransaction tx)
        {
            return Db.Table(c, tx,
                "SELECT DavZapSt AS ID, CAST(DavZapSt AS varchar(10)) + ' · ' + RTRIM(DavNaziv) + ' (' + CAST(CAST(DavProcForw AS decimal(9,2)) AS varchar(12)) + '%)' AS Naziv, " +
                "RTRIM(DavNaziv) AS DavNaziv, DavProcForw AS Stopa FROM dbo.Davek WHERE RTRIM(DavSifra) = 'PDV' ORDER BY DavZapSt");
        }

        // Banka sa poslednje fakture platioca u istoj valuti, inače sa poslednje fakture u toj valuti.
        internal static int? PredlogBanke(int platilac, string valuta)
        {
            using (var c = Db.Open())
                return PredlogBanke(c, null, platilac, valuta);
        }

        private static int? PredlogBanke(SqlConnection c, SqlTransaction tx, int platilac, string valuta)
        {
            DataTable t = Db.Table(c, tx,
                "SELECT TOP 1 b.BFSifraBa FROM dbo.Faktura f JOIN dbo.BankeFak b ON b.BFStFak = f.FaStFak " +
                "WHERE RTRIM(f.FaValutaCene) = @v AND b.BFSifraBa IS NOT NULL ORDER BY CASE WHEN f.FaPartPlac = @p THEN 0 ELSE 1 END, f.FaStFak DESC, b.BFStPos",
                "@p", platilac, "@v", valuta ?? "");
            return t.Rows.Count == 0 || t.Rows[0].IsNull(0) ? (int?)null : Convert.ToInt32(t.Rows[0][0]);
        }

        // Potvrđene porudžbenice platioca (sviPartneri: i drugih partnera, jer se faktura nekad izdaje drugom platiocu).
        // Važeća porudžbenica platioca je prva i označena.
        internal static DataTable Porudzbenice(int platilac, bool sviPartneri)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT n.NaStNar AS Porudžbenica, CASE WHEN v.NaStNar IS NULL THEN CAST(0 AS bit) ELSE CAST(1 AS bit) END AS Važeća, n.NaDatNar AS Datum, " +
                    "RTRIM(n.NaModul) AS Modul, RTRIM(n.NaValutaCene) AS Valuta, RTRIM(n.NaStKupNar) AS [Kupčeva porudžbina], n.NaZnes AS Iznos, " +
                    "RTRIM(pa.PaNaziv) AS Partner, ISNULL(s.Stavki, 0) AS Stavki " +
                    "FROM dbo.Narocilo n LEFT JOIN dbo.Partnerji pa ON pa.PaSifra = n.NaPartPlac " +
                    "LEFT JOIN (SELECT NaPStNar, COUNT(*) AS Stavki FROM dbo.NarociloPostav WHERE RTRIM(ISNULL(NaPStatus, '')) <> 'ST' GROUP BY NaPStNar) s ON s.NaPStNar = n.NaStNar " +
                    (VazeceTabela(c) ? "LEFT JOIN planiranje.OP_VazecaPorudzbina v ON v.NaStNar = n.NaStNar AND v.PlatilacID = @p " : "LEFT JOIN (SELECT CAST(NULL AS int) AS NaStNar) v ON 1 = 0 ") +
                    "WHERE RTRIM(n.NaStatus) = 'PO' AND n.NaDatNar >= @od" + (sviPartneri ? "" : " AND n.NaPartPlac = @p") + " " +
                    "ORDER BY CASE WHEN v.NaStNar IS NULL THEN 1 ELSE 0 END, n.NaDatNar DESC, n.NaStNar DESC", "@p", platilac, "@od", OdDatuma);
        }

        private static bool VazeceTabela(SqlConnection c)
        {
            return LargoUpis.Postoji(c, null, "planiranje.OP_VazecaPorudzbina");
        }

        // Stavke porudžbenice za izbor: menjaju se Izaberi, Količina, Cena i PDV. „Fakturisano“ je NaPKolOdpr (služi i za proveru
        // da se stavka nije promenila do upisa), „Cena por.“ je cena iz porudžbenice.
        internal static DataTable StavkePorudzbenice(int porudzbenica, int platilac)
        {
            DataTable t;
            using (var c = Db.Open())
                t = Db.Table(c, null,
                    "SELECT CAST(0 AS bit) AS Izaberi, s.NaPNarZap AS Zap, s.NaPStPos AS RB, s.NaPSifra AS Artikal, RTRIM(s.NaPNaziv) AS Naziv, RTRIM(s.NaPEM) AS JM, " +
                    "CAST(1 AS decimal(15,4)) AS Količina, RTRIM(ISNULL(s.NaPEM2, '')) AS JM2, s.NaPKolNar2 AS [Količina JM2], s.NaPCenaEM AS Cena, s.NaPCenaEM AS [Cena por.], RTRIM(n.NaValutaCene) AS Valuta, " +
                    "s.NaPKolNar AS Naručeno, s.NaPKolOdpr AS Fakturisano, " + PdvPredlogSql + " AS PDV, RTRIM(ISNULL(s.NaPOpomba, '')) AS Napomena " +
                    "FROM dbo.NarociloPostav s JOIN dbo.Narocilo n ON n.NaStNar = s.NaPStNar " +
                    "WHERE s.NaPStNar = @n AND RTRIM(ISNULL(s.NaPStatus, '')) <> 'ST' ORDER BY s.NaPStPos, s.NaPNarZap", "@n", porudzbenica, "@p", platilac);
            foreach (DataColumn k in t.Columns) k.ReadOnly = !Izmenljive.Contains(k.ColumnName);
            return t;
        }

        internal static readonly string[] Izmenljive = { "Izaberi", "Količina", "Cena", "PDV" };

        // Predlog šifre PDV-a (3.5): poslednja faktura iste stavke porudžbenice, pa istog artikla i platioca (@p); s = NarociloPostav.
        private const string PdvPredlogSql =
            "ISNULL((SELECT TOP 1 fp.FaPDavZapSt FROM dbo.FakturaPostav fp WHERE RTRIM(fp.FaPVrstDokRef) = 'NAR' AND fp.FaPDokZap = s.NaPNarZap AND fp.FaPDavZapSt > 0 ORDER BY fp.FaPFakZap DESC), " +
            "(SELECT TOP 1 fp.FaPDavZapSt FROM dbo.FakturaPostav fp JOIN dbo.Faktura f ON f.FaStFak = fp.FaPStFak " +
            " WHERE fp.FaPSifra = s.NaPSifra AND RTRIM(fp.FaPOznaka) = 'S' AND f.FaPartPlac = @p AND fp.FaPDavZapSt > 0 ORDER BY fp.FaPFakZap DESC))";

        internal sealed class JoboviPlatioca
        {
            internal DataTable Spremni, NeMogu;
        }

        // Jobovi platioca za fakturisanje (4.2) i oni koji ne mogu, sa razlogom. Pre čitanja se kao storno označavaju veze
        // na fakture koje su u Largu obrisane ili stornirane (4.5).
        internal static JoboviPlatioca Jobovi(int platilac)
        {
            using (var c = Db.Open())
            {
                if (!LargoUpis.Postoji(c, null, Pogled) || !LargoUpis.Postoji(c, null, "planiranje.OP_JobFaktura"))
                    throw new InvalidOperationException("Na bazi nema pogleda Jobova za fakturisanje: pustite skriptu OP_074_FakturaIzPorudzbine.sql.");
                OznaciStorno(c, null);
                Dictionary<string, decimal?> nacini = NaciniKolicine(c, null);
                int? vazeca = Vazeca(c, null, platilac);
                DataTable redovi = Db.Table(c, null, SelectJobova + " WHERE v.PlatilacID = @p ORDER BY v.ETD DESC, v.JobID DESC, v.Pravac", "@p", platilac);
                return Razvrstaj(redovi, nacini, vazeca);
            }
        }

        private const string SelectJobova =
            "SELECT v.*, RTRIM(so.Opis) AS StanicaOd, RTRIM(sd.Opis) AS StanicaDo, RTRIM(st.Opis) AS StatusNaziv, " +
            "(SELECT SUM(ISNULL(t.TrajanjeMin, 0)) FROM planiranje.OP_TaskNajava tn JOIN planiranje.OP_Task t ON t.ID = tn.TaskID " +
            " WHERE tn.NajavaID = v.JobID AND t.Status <> N'STORNIRAN' AND t.VrstaTaska LIKE N'MANEV%') AS MinutaManevre, " +
            "(SELECT MIN(ISNULL(t.ATD, t.ETD)) FROM planiranje.OP_TaskNajava tn JOIN planiranje.OP_Task t ON t.ID = tn.TaskID " +
            " WHERE tn.NajavaID = v.JobID AND t.Status <> N'STORNIRAN') AS Pocetak, " +
            "(SELECT MAX(t.ATA) FROM planiranje.OP_TaskNajava tn JOIN planiranje.OP_Task t ON t.ID = tn.TaskID " +
            " WHERE tn.NajavaID = v.JobID AND t.Status <> N'STORNIRAN') AS Kraj, " +
            "fp.PDV, " +
            "(SELECT TOP 1 RTRIM(CAST(nj.BrojNajave AS nvarchar(50))) FROM planiranje.OP_Jobs jn JOIN dbo.Najava nj ON nj.ID = jn.IzvornaNajavaID WHERE jn.ID = v.JobID) AS BrojNajave, " +
            "(SELECT RTRIM(ISNULL(x.NaPEM2, '')) FROM dbo.NarociloPostav x WHERE x.NaPNarZap = v.NaPNarZap) AS NaPEM2, " +
            "(SELECT x.NaPKolNar2 FROM dbo.NarociloPostav x WHERE x.NaPNarZap = v.NaPNarZap) AS NaPKolNar2 " +
            "FROM " + Pogled + " v " +
            "LEFT JOIN dbo.stanice so ON so.ID = v.StanicaOdID LEFT JOIN dbo.stanice sd ON sd.ID = v.StanicaDoID " +
            "LEFT JOIN dbo.StatusVoza st ON st.ID = v.Status " +
            "OUTER APPLY (SELECT " + PdvPredlogJobSql + " AS PDV) fp";

        // Isto kao PdvPredlogSql, za red pogleda (v.NaPNarZap, v.NaPSifra, v.PlatilacID).
        private const string PdvPredlogJobSql =
            "ISNULL((SELECT TOP 1 x.FaPDavZapSt FROM dbo.FakturaPostav x WHERE RTRIM(x.FaPVrstDokRef) = 'NAR' AND x.FaPDokZap = v.NaPNarZap AND x.FaPDavZapSt > 0 ORDER BY x.FaPFakZap DESC), " +
            "(SELECT TOP 1 x.FaPDavZapSt FROM dbo.FakturaPostav x JOIN dbo.Faktura f ON f.FaStFak = x.FaPStFak " +
            " WHERE x.FaPSifra = v.NaPSifra AND RTRIM(x.FaPOznaka) = 'S' AND f.FaPartPlac = v.PlatilacID AND x.FaPDavZapSt > 0 ORDER BY x.FaPFakZap DESC))";

        private static void OznaciStorno(SqlConnection c, SqlTransaction tx)
        {
            using (var cmd = Db.Command(c, tx,
                "UPDATE jf SET Storno = 1, StornoVreme = SYSDATETIME() FROM planiranje.OP_JobFaktura jf WHERE jf.Storno = 0 " +
                "AND NOT EXISTS (SELECT 1 FROM dbo.FakturaPostav fp JOIN dbo.Faktura f ON f.FaStFak = fp.FaPStFak " +
                "                WHERE fp.FaPFakZap = jf.FaPFakZap AND RTRIM(ISNULL(f.FaStatus, '')) <> 'ST')"))
                cmd.ExecuteNonQuery();
        }

        private static Dictionary<string, decimal?> NaciniKolicine(SqlConnection c, SqlTransaction tx)
        {
            var rez = new Dictionary<string, decimal?>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow r in Db.Table(c, tx,
                "SELECT p.Kljuc, p.Vrednost FROM planiranje.OP_Parametri p WHERE p.Kljuc LIKE @k AND p.VaziOd <= SYSDATETIME() " +
                "AND p.VaziOd = (SELECT MAX(x.VaziOd) FROM planiranje.OP_Parametri x WHERE x.Kljuc = p.Kljuc AND x.VaziOd <= SYSDATETIME())",
                "@k", FakturaObracun.KljucNacinaPrefiks + "%").Rows)
                rez[Convert.ToString(r["Kljuc"])] = r.IsNull("Vrednost") ? (decimal?)null : Convert.ToDecimal(r["Vrednost"]);
            return rez;
        }

        private static int? Vazeca(SqlConnection c, SqlTransaction tx, int platilac)
        {
            if (!LargoUpis.Postoji(c, tx, "planiranje.OP_VazecaPorudzbina")) return null;
            DataTable t = Db.Table(c, tx, "SELECT NaStNar FROM planiranje.OP_VazecaPorudzbina WHERE PlatilacID = @p", "@p", platilac);
            return t.Rows.Count == 0 ? (int?)null : Convert.ToInt32(t.Rows[0][0]);
        }

        // Jedan red po Jobu i pravcu: od više stavki porudžbenice za istu stavku ponude prednost ima važeća porudžbenica, pa
        // poslednja potvrđena. Kod stavke koja nije razdvojena po pravcu i količine „1 po Jobu“ fakturiše se samo pravac 1
        // (relacija celog posla).
        private static JoboviPlatioca Razvrstaj(DataTable redovi, Dictionary<string, decimal?> nacini, int? vazeca)
        {
            var spremni = new DataTable();
            foreach (string k in new[] { "Izaberi:bool", "Job:int", "Pravac:int", "ETD:date", "Relacija", "NHM:int", "Bruto t:dec", "Kola:int", "Status",
                "Porudžbenica", "Zap:int", "Artikal:int", "Naziv", "JM", "Količina:dec", "JM2", "Količina JM2:dec", "Cena:dec", "Cena por.:dec", "Valuta", "PDV:int", "Fakturisano:dec", "Napomena" })
            {
                string[] d = k.Split(':');
                Type tip = d.Length == 1 ? typeof(string) : d[1] == "int" ? typeof(int) : d[1] == "dec" ? typeof(decimal) : d[1] == "bool" ? typeof(bool) : typeof(DateTime);
                spremni.Columns.Add(d[0], tip);
            }
            var neMogu = new DataTable();
            neMogu.Columns.Add("Job", typeof(int)); neMogu.Columns.Add("Pravac", typeof(int)); neMogu.Columns.Add("ETD", typeof(DateTime));
            neMogu.Columns.Add("Relacija"); neMogu.Columns.Add("Status"); neMogu.Columns.Add("Razlog");

            foreach (var grupa in redovi.Rows.Cast<DataRow>().GroupBy(r => new { Job = Convert.ToInt32(r["JobID"]), Pravac = Convert.ToInt32(r["Pravac"]) }))
            {
                DataRow r = grupa.OrderBy(x => x.IsNull("Razlog") ? 0 : 1)
                    .ThenBy(x => vazeca.HasValue && !x.IsNull("NaPStNar") && Convert.ToInt32(x["NaPStNar"]) == vazeca.Value ? 0 : 1)
                    .ThenByDescending(x => x.IsNull("NaPStNar") ? 0 : Convert.ToInt32(x["NaPStNar"])).First();
                string relacija = LargoUpis.Tekst(r, "StanicaOd") + " – " + LargoUpis.Tekst(r, "StanicaDo");
                object etd = r.IsNull("ETD") ? (object)DBNull.Value : Convert.ToDateTime(r["ETD"]);
                string razlog = r.IsNull("Razlog") ? null : Convert.ToString(r["Razlog"]);
                string jm = LargoUpis.Tekst(r, "NaPEM");
                decimal? par;
                nacini.TryGetValue(FakturaObracun.KljucNacina(jm), out par);
                NacinKolicine nacin = FakturaObracun.Nacin(jm, par);
                if (razlog == null && nacin == NacinKolicine.PoJobu && grupa.Key.Pravac == 2 && r.IsNull("RazdvojeniPravac"))
                    razlog = "obračunat uz pravac 1 (1 po Jobu)";
                if (razlog != null)
                {
                    neMogu.Rows.Add(grupa.Key.Job, grupa.Key.Pravac, etd, relacija, LargoUpis.Tekst(r, "StatusNaziv"), razlog);
                    continue;
                }
                bool ceoPosao = nacin == NacinKolicine.PoJobu && r.IsNull("RazdvojeniPravac") && Convert.ToInt32(r["BrojPravaca"]) == 2;
                decimal kol = FakturaObracun.Kolicina(nacin, LargoUpis.Ceo(r, "BrojKola"), LargoUpis.Broj(r, "BrutoT"), LargoUpis.Ceo(r, "MinutaManevre"));
                spremni.Rows.Add(false, grupa.Key.Job, grupa.Key.Pravac, etd, relacija + (ceoPosao ? " (oba pravca)" : ""),
                    r.IsNull("NHM") ? (object)DBNull.Value : Convert.ToInt32(r["NHM"]), LargoUpis.Broj(r, "BrutoT"), LargoUpis.Ceo(r, "BrojKola"), LargoUpis.Tekst(r, "StatusNaziv"),
                    r["NaPStNar"] + "/" + r["NaPStPos"], Convert.ToInt32(r["NaPNarZap"]), Convert.ToInt32(r["NaPSifra"]), LargoUpis.Tekst(r, "NaPNaziv"), jm,
                    kol, LargoUpis.Tekst(r, "NaPEM2"), r.IsNull("NaPKolNar2") ? (object)DBNull.Value : Convert.ToDecimal(r["NaPKolNar2"]), LargoUpis.Broj(r, "NaPCenaEM"), LargoUpis.Broj(r, "NaPCenaEM"), LargoUpis.Tekst(r, "NaValutaCene"),
                    r.IsNull("PDV") ? (object)DBNull.Value : Convert.ToInt32(r["PDV"]), LargoUpis.Broj(r, "NaPKolOdpr"),
                    kol == 0m ? "količina 0 (" + nacin + "): upišite količinu" : "");
            }
            foreach (DataColumn k in spremni.Columns) k.ReadOnly = !Izmenljive.Contains(k.ColumnName);
            return new JoboviPlatioca { Spremni = spremni, NeMogu = neMogu };
        }

        // ---------- Predlog ----------

        internal static FakturaPredlog Predlog(FakturaUlaz ulaz)
        {
            using (var c = Db.Open())
                return Napravi(c, null, ulaz, false);
        }

        // Model fakture bez upisa. proveri: ulaz mora da odgovara bazi (cena i fakturisana količina stavke porudžbenice kao pri čitanju).
        private static FakturaPredlog Napravi(SqlConnection c, SqlTransaction tx, FakturaUlaz ulaz, bool proveri)
        {
            if (ulaz.Stavke.Count == 0) throw new FormatException("Izaberite bar jednu stavku.");
            if (ulaz.Stavke.Any(s => s.Kolicina <= 0)) throw new FormatException("Količina svake stavke mora biti veća od nule.");
            if (ulaz.Stavke.Any(s => s.Cena < 0)) throw new FormatException("Cena ne sme biti negativna.");
            if (ulaz.Stavke.Any(s => !s.DavZapSt.HasValue)) throw new FormatException("Izaberite šifru PDV-a za svaku stavku (3.5: šifra se ne može izvesti iz artikla ni iz partnera).");
            if (ulaz.Stavke.Where(s => s.JobID.HasValue).GroupBy(s => new { s.JobID, s.Pravac }).Any(g => g.Count() > 1))
                throw new FormatException("Isti Job i pravac su izabrani dva puta.");

            DataTable partner = Db.Table(c, tx, "SELECT * FROM dbo.Partnerji WHERE PaSifra = @p", "@p", ulaz.Platilac);
            if (partner.Rows.Count == 0) throw new InvalidOperationException("Platilac " + ulaz.Platilac + " ne postoji u Largu (dbo.Partnerji).");
            DataRow pa = partner.Rows[0];

            string zapisi = string.Join(",", ulaz.Stavke.Select(s => s.NaPNarZap.ToString()).Distinct());
            DataTable izvor = Db.Table(c, tx,
                "SELECT s.*, n.NaStatus, n.NaModul, n.NaValutaCene, n.NaStKupNar, n.NaDniDoPlac, n.NaNacinPlacila, n.NaDobPogoji, n.NaNacinDobave, " +
                "n.NaKontOseba, n.NaRefer, n.NaSmSifra, n.NaJezikIzp, n.NaZastopnik, n.NaPartPlac " +
                "FROM dbo.NarociloPostav s JOIN dbo.Narocilo n ON n.NaStNar = s.NaPStNar WHERE s.NaPNarZap IN (" + zapisi + ")");
            var poZapisu = izvor.Rows.Cast<DataRow>().ToDictionary(r => Convert.ToInt32(r["NaPNarZap"]));

            var p = new FakturaPredlog { Platilac = ulaz.Platilac, NazivPlatioca = LargoUpis.Tekst(pa, "PaNaziv"), DatumFakture = ulaz.DatumFakture.Date, DatumPrometa = ulaz.DatumPrometa.Date };
            foreach (FakturaIzbor i in ulaz.Stavke)
            {
                DataRow r;
                if (!poZapisu.TryGetValue(i.NaPNarZap, out r)) throw new InvalidOperationException("Stavka porudžbenice (zapis " + i.NaPNarZap + ") više ne postoji u Largu. Osvežite prikaz.");
                string oznaka = r["NaPStNar"] + "/" + r["NaPStPos"];
                if (LargoUpis.Tekst(r, "NaPStatus") == "ST") throw new InvalidOperationException("Stavka porudžbenice " + oznaka + " je stornirana. Osvežite prikaz.");
                if (LargoUpis.Tekst(r, "NaStatus") != "PO")
                    throw new InvalidOperationException("Porudžbenica " + r["NaPStNar"] + " nije potvrđena (status " + LargoUpis.Tekst(r, "NaStatus") + "): faktura se pravi samo iz potvrđene porudžbenice.");
                if (proveri && (LargoUpis.Broj(r, "NaPKolOdpr") != i.ProcitanoFakturisano || LargoUpis.Broj(r, "NaPCenaEM") != i.ProcitanaCena))
                    throw new DBConcurrencyException("Stavka porudžbenice " + oznaka + " je u međuvremenu promenjena (fakturisano ili cena). Osvežite prikaz.");
            }
            List<DataRow> redovi = ulaz.Stavke.Select(i => poZapisu[i.NaPNarZap]).ToList();
            var moduli = redovi.Select(r => LargoUpis.Tekst(r, "NaModul").ToUpperInvariant()).Distinct().ToList();
            var valute = redovi.Select(r => LargoUpis.Tekst(r, "NaValutaCene").ToUpperInvariant()).Distinct().ToList();
            if (valute.Count > 1) throw new InvalidOperationException("Izabrane stavke su iz porudžbenica u različitim valutama (" + string.Join(", ", valute) + ").");
            p.Modul = FakturaObracun.Modul(LargoUpis.Tekst(pa, "PaSifDrzave"), moduli[0]);
            if (p.Modul.Length == 0) throw new InvalidOperationException("Platilac " + ulaz.Platilac + " nema državu (PaSifDrzave), a porudžbenica nema modul: ne zna se da li je faktura DOMA ili INO.");
            if (moduli.Any(m => m.Length > 0 && m != p.Modul))
                p.Upozorenja.Add("Faktura je " + p.Modul + " po državi platioca (" + LargoUpis.Tekst(pa, "PaSifDrzave") + "), a porudžbenica je " + string.Join(", ", moduli.Where(m => m != p.Modul)) + ".");
            p.ValutaPorudzbenice = valute[0].Length > 0 ? valute[0] : FakturaObracun.Evro;
            p.Valuta = FakturaObracun.ValutaFakture(p.Modul, p.ValutaPorudzbenice);
            p.Preracunato = FakturaObracun.TrebaKurs(p.Modul, p.ValutaPorudzbenice);

            // Kurs: za preračun cene (DOMA iz EUR) i za dinarsku protivvrednost devizne fakture (FaPNetZnObrVal).
            string valutaKursa = p.Preracunato ? p.ValutaPorudzbenice : p.Valuta;
            if (valutaKursa != FakturaObracun.Dinar)
            {
                DataTable k = Db.Table(c, tx, "SELECT TOP 1 TeVrednost, TeMul FROM dbo.Tecaj WHERE RTRIM(TeValuta) = @v AND TeVrstaTec = 1 AND TeDatum = @d ORDER BY TeSifra DESC",
                    "@v", valutaKursa, "@d", p.DatumFakture);
                if (k.Rows.Count == 0 || k.Rows[0].IsNull("TeVrednost"))
                {
                    if (p.Preracunato) throw new InvalidOperationException("Nema kursa " + valutaKursa + " za " + p.DatumFakture.ToString("dd.MM.yyyy") + " (dbo.Tecaj, srednji kurs): upišite kurs u Largu ili promenite datum fakture.");
                    p.Upozorenja.Add("Nema kursa " + valutaKursa + " za " + p.DatumFakture.ToString("dd.MM.yyyy") + ": dinarska protivvrednost stavki (FaPNetZnObrVal) je 0 – Largo je računa pri preračunu.");
                    p.Kurs = 0m;
                }
                else
                {
                    decimal mul = LargoUpis.Broj(k.Rows[0], "TeMul");
                    p.Kurs = LargoUpis.Broj(k.Rows[0], "TeVrednost") / (mul == 0m ? 1m : mul);
                }
            }

            // Šablon zaglavlja: poslednja faktura platioca, inače poslednja faktura istog modula.
            DataRow sablon = Sablon(c, tx, ulaz.Platilac, p.Modul);
            DataRow prva = redovi[0];
            int dana = LargoUpis.Ceo(prva, "NaDniDoPlac");
            if (dana <= 0 && sablon != null) dana = LargoUpis.Ceo(sablon, "FaDniDoPlac");
            p.DanaDoPlacanja = ulaz.DanaDoPlacanja ?? Math.Max(0, dana);
            p.Kontakt = ulaz.Kontakt ?? Prvi(LargoUpis.Tekst(prva, "NaKontOseba"), sablon == null ? "" : LargoUpis.Tekst(sablon, "FaKontOseba"));
            p.Napomena1 = ulaz.Napomena1 ?? (sablon == null ? "" : LargoUpis.Tekst(sablon, "FaOpomba1"));
            p.Napomena2 = ulaz.Napomena2 ?? (sablon == null ? "" : LargoUpis.Tekst(sablon, "FaOpomba2"));
            p.Napomena3 = ulaz.Napomena3 ?? (p.Preracunato && p.Kurs > 0 ? FakturaObracun.TekstKursa(p.Kurs) : "");
            p.StKupNar = string.Join(", ", redovi.Select(r => LargoUpis.Tekst(r, "NaStKupNar")).Where(x => x.Length > 0).Distinct());
            p.Banka = ulaz.Banka ?? PredlogBanke(c, tx, ulaz.Platilac, p.Valuta);
            if (!p.Banka.HasValue) p.Upozorenja.Add("Nije izabran račun banke: faktura se upisuje bez reda u BankeFak (dodajte ga u Largu).");
            if (redovi.Any(r => LargoUpis.Ceo(r, "NaPartPlac") != ulaz.Platilac))
                p.Upozorenja.Add("Bar jedna porudžbenica je drugog partnera (" + string.Join(", ", redovi.Where(r => LargoUpis.Ceo(r, "NaPartPlac") != ulaz.Platilac)
                    .Select(r => r["NaPStNar"] + ": " + r["NaPartPlac"]).Distinct()) + "); faktura glasi na izabranog platioca " + ulaz.Platilac + ".");

            // Porezi.
            DataTable davek = Porezi(c, tx);
            var stope = davek.Rows.Cast<DataRow>().ToDictionary(r => Convert.ToInt32(r["ID"]), r => LargoUpis.Broj(r, "Stopa"));
            var nazivi = davek.Rows.Cast<DataRow>().ToDictionary(r => Convert.ToInt32(r["ID"]), r => LargoUpis.Tekst(r, "DavNaziv"));
            foreach (FakturaIzbor i in ulaz.Stavke)
                if (!stope.ContainsKey(i.DavZapSt.Value)) throw new InvalidOperationException("Šifra PDV-a " + i.DavZapSt + " ne postoji u dbo.Davek (DavSifra = 'PDV').");

            // Jobovi: red pogleda (razlog, stavka porudžbenice) i podaci za dopunska polja (4.4).
            Dictionary<string, DataRow> jobovi = new Dictionary<string, DataRow>();
            if (ulaz.Stavke.Any(s => s.JobID.HasValue))
            {
                if (!LargoUpis.Postoji(c, tx, Pogled)) throw new InvalidOperationException("Na bazi nema pogleda Jobova za fakturisanje: pustite skriptu OP_074_FakturaIzPorudzbine.sql.");
                string ids = string.Join(",", ulaz.Stavke.Where(s => s.JobID.HasValue).Select(s => s.JobID.Value.ToString()).Distinct());
                foreach (DataRow r in Db.Table(c, tx, SelectJobova + " WHERE v.JobID IN (" + ids + ")").Rows)
                    jobovi[r["JobID"] + "/" + r["Pravac"] + "/" + (r.IsNull("NaPNarZap") ? "" : Convert.ToString(r["NaPNarZap"]))] = r;
            }

            foreach (FakturaIzbor i in ulaz.Stavke)
            {
                DataRow r = poZapisu[i.NaPNarZap];
                var s = new FakturaStavka
                {
                    NaPNarZap = i.NaPNarZap, NaStNar = LargoUpis.Ceo(r, "NaPStNar"), NaPStPos = LargoUpis.Ceo(r, "NaPStPos"), NaStKupNar = LargoUpis.Tekst(r, "NaStKupNar"),
                    Sifra = LargoUpis.Ceo(r, "NaPSifra"), Naziv = LargoUpis.Tekst(r, "NaPNaziv"), JM = LargoUpis.Tekst(r, "NaPEM"),
                    JM2 = LargoUpis.Tekst(r, "NaPEM2"), KolicinaJM2 = r.IsNull("NaPKolNar2") ? (decimal?)null : Convert.ToDecimal(r["NaPKolNar2"]),
                    Kolicina = i.Kolicina, CenaPorudzbenice = i.Cena, Rabat = LargoUpis.Broj(r, "NaPProcPopusta"),
                    DavZapSt = i.DavZapSt.Value, Stopa = stope[i.DavZapSt.Value],
                    Naruceno = LargoUpis.Broj(r, "NaPKolNar"), Fakturisano = LargoUpis.Broj(r, "NaPKolOdpr"), Napomena = LargoUpis.Tekst(r, "NaPOpomba")
                };
                if (i.JobID.HasValue)
                {
                    DataRow j;
                    if (!jobovi.TryGetValue(i.JobID.Value + "/" + i.Pravac + "/" + i.NaPNarZap, out j))
                        throw new InvalidOperationException("Job " + i.JobID + " (pravac " + i.Pravac + ") više nije vezan za stavku porudžbenice " + s.NaStNar + "/" + s.NaPStPos + ". Osvežite prikaz.");
                    if (!j.IsNull("Razlog")) throw new InvalidOperationException("Job " + i.JobID + " (pravac " + i.Pravac + ") se ne može fakturisati: " + j["Razlog"] + ". Osvežite prikaz.");
                    if (Convert.ToInt32(j["PlatilacID"]) != ulaz.Platilac) throw new InvalidOperationException("Job " + i.JobID + " nije posao platioca " + ulaz.Platilac + ".");
                    s.JobID = i.JobID; s.Pravac = i.Pravac;
                    s.Relacija = LargoUpis.Tekst(j, "StanicaOd") + " - " + LargoUpis.Tekst(j, "StanicaDo");
                    string broj = LargoUpis.Tekst(j, "BrojNajave");
                    s.Najava = "ID " + i.JobID + (broj.Length > 0 && broj != i.JobID.ToString() ? " / " + broj : "");
                    s.DatumPrevoza = j.IsNull("Pocetak") ? (j.IsNull("ETD") ? (DateTime?)null : Convert.ToDateTime(j["ETD"])) : Convert.ToDateTime(j["Pocetak"]);
                    s.DatumRazlaganja = j.IsNull("Kraj") ? (DateTime?)null : Convert.ToDateTime(j["Kraj"]);
                    // Bruto i neto u Jobu su u tonama (najava); Largo ih čuva u kilogramima.
                    s.BrutoKg = j.IsNull("BrutoT") ? (decimal?)null : FakturaObracun.Zaokruzi(Convert.ToDecimal(j["BrutoT"]) * 1000m, 0);
                    s.NetoKg = j.IsNull("NetoT") ? (decimal?)null : FakturaObracun.Zaokruzi(Convert.ToDecimal(j["NetoT"]) * 1000m, 0);
                    if (s.Napomena.Length == 0)
                        s.Napomena = "NHM: " + (j.IsNull("NHM") ? "–" : Convert.ToString(j["NHM"])) + ", kola: " + LargoUpis.Ceo(j, "BrojKola")
                            + ", bruto: " + LargoUpis.Broj(j, "BrutoT").ToString("0.###") + " t";
                }
                p.Stavke.Add(s);
            }

            FakturaObracun.Popuni(p, nazivi);
            // Ista stavka porudžbenice više puta (više Jobova): upozorenje po zbiru.
            foreach (var g in p.Stavke.GroupBy(s => s.NaPNarZap))
            {
                var zbir = new FakturaStavka { NaStNar = g.First().NaStNar, NaPStPos = g.First().NaPStPos, Naziv = g.First().Naziv, Naruceno = g.First().Naruceno, Fakturisano = g.First().Fakturisano, Kolicina = g.Sum(s => s.Kolicina) };
                string u = FakturaObracun.UpozorenjeKolicine(zbir);
                if (u != null) p.Upozorenja.Add(u);
            }
            return p;
        }

        private static DataRow Sablon(SqlConnection c, SqlTransaction tx, int platilac, string modul)
        {
            return Db.Table(c, tx, "SELECT TOP 1 * FROM dbo.Faktura WHERE FaPartPlac = @p ORDER BY FaStFak DESC", "@p", platilac).Rows.Cast<DataRow>().FirstOrDefault()
                ?? Db.Table(c, tx, "SELECT TOP 1 * FROM dbo.Faktura WHERE RTRIM(FaModul) = @m ORDER BY FaStFak DESC", "@m", modul).Rows.Cast<DataRow>().FirstOrDefault();
        }

        private static string Prvi(params string[] vrednosti)
        {
            return vrednosti.FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? "";
        }

        // ---------- Upis ----------

        // Kolone koje u fakturama iz Larga imaju 0, a nemaju podrazumevanu vrednost: upisuju se kao 0, ne NULL.
        private static readonly string[] NuleZaglavlja = { "FaIzdPopusti", "FaCarPostopek", "FaIntrastatStrTranDoma", "FaIntrastatStrTranMedn", "FaVarscinaZnes" };
        private static readonly string[] NuleStavke = { "FaPKolOdpr2", "FaPProcPopusta", "FaPZnesPopusta", "FaPProcDavka", "FaPZnesZastop", "FaPMeraA", "FaPMeraB", "FaPMeraC",
            "FaPSifPrenosa", "FaPCena2EM", "FaPCena3EM", "FaPIsCenaEM1", "FaPKolDN", "FaPSifSkl", "FaPVozilo", "FaPPrikolica", "FaPKraj1", "FaPKraj2", "FaPLCena", "FaPProjekt",
            "FaPStCarDok", "FaPIntrastat", "FaPNettoKgEM", "FaPIntrastatStrTranDoma", "FaPIntrastatStrTranMedn", "FaPIntrastatVredOplem", "FaPBrutoKgEm",
            "FaPPopZnesProc", "FaPPopZnesZDavkom", "FaPNetoKg", "FaPBrutoKg", "FaPStDokVez", "FaPDokVezZap", "FaPNetZnObrVal" };
        // Iz stavke porudžbenice u stavku fakture (kad postoji u obe tabele).
        private static readonly string[,] Prepisi =
        {
            { "NaPSifra", "FaPSifra" }, { "NaPKoda", "FaPKoda" }, { "NaPSifMpPopa", "FaPSifMpPopa" }, { "NaPEM", "FaPEM" }, { "NaPEM2", "FaPEM2" },
            { "NaPTipCen", "FaPTipCen" }, { "NaPSmSifra", "FaPSmSifra" }, { "NaPLokac", "FaPLokac" }, { "NaPSifSkl", "FaPSifSkl" }, { "NaPNote", "FaPNote" },
            { "NaPBarCode", "FaPBarCode" }, { "NaPStIzjave", "FaPStIzjave" }, { "NaPProjekt", "FaPProjekt" }, { "NaPMaterial", "FaPMaterial" }, { "NaPStRisbe", "FaPStRisbe" }
        };

        // videni: predlog koji je korisnik video (kurs i ukupan iznos moraju biti isti i pri upisu). probni = true: sve se izvrši
        // (i okidači Larga), pa se transakcija poništi.
        internal static PrenosRezultat Upisi(FakturaUlaz ulaz, FakturaPredlog videni, bool probni)
        {
            if (!probni && !UpisOmogucen()) throw new InvalidOperationException("Stvarni upis fakture nije uključen (parametar " + KljucUpis + " = 0, OP_074).");
            var rez = new PrenosRezultat { Probni = probni };
            bool izJoba = ulaz.Stavke.Any(s => s.JobID.HasValue);

            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "LARGO_BROJACI_FAK");
                    var porudzbenice = Db.Table(c, tx, "SELECT DISTINCT NaPStNar FROM dbo.NarociloPostav WHERE NaPNarZap IN (" + string.Join(",", ulaz.Stavke.Select(s => s.NaPNarZap.ToString()).Distinct()) + ")")
                        .Rows.Cast<DataRow>().Select(r => Convert.ToInt32(r[0])).OrderBy(x => x).ToList();
                    foreach (int n in porudzbenice) Db.Lock(c, tx, "LARGO_NAR_" + n);
                    if (izJoba)
                    {
                        if (!LargoUpis.Postoji(c, tx, "planiranje.OP_JobFaktura")) throw new InvalidOperationException("Na bazi nema tabele planiranje.OP_JobFaktura: pustite skriptu OP_074_FakturaIzPorudzbine.sql.");
                        Db.Lock(c, tx, "LARGO_FAK_JOB");
                        OznaciStorno(c, tx);
                        foreach (FakturaIzbor i in ulaz.Stavke.Where(s => s.JobID.HasValue))
                        {
                            DataTable v = Db.Table(c, tx, "SELECT TOP 1 FaStFak FROM planiranje.OP_JobFaktura WITH (UPDLOCK, HOLDLOCK) WHERE JobID = @j AND Pravac = @p AND Storno = 0",
                                "@j", i.JobID.Value, "@p", i.Pravac);
                            if (v.Rows.Count > 0) throw new InvalidOperationException("Job " + i.JobID + " (pravac " + i.Pravac + ") je u međuvremenu fakturisan (faktura " + v.Rows[0][0] + "). Osvežite prikaz.");
                        }
                    }

                    FakturaPredlog p = Napravi(c, tx, ulaz, true);
                    if (videni != null && (videni.Kurs != p.Kurs || videni.Ukupno != p.Ukupno || videni.Stavke.Count != p.Stavke.Count))
                        throw new DBConcurrencyException("Predlog fakture se promenio od prikaza (kurs ili iznosi): ukupno " + videni.Ukupno.ToString("N2") + " → " + p.Ukupno.ToString("N2")
                            + ". Napravite predlog ponovo.");

                    if (LargoUpis.Identitet(c, tx, "dbo.FakturaPostav", "FaPFakZap") || LargoUpis.Identitet(c, tx, "dbo.Faktura", "FaStFak"))
                        throw new InvalidOperationException("Ključ fakture ili stavke je identity u ovoj bazi: upis po pravilu MAX + 1 nije primenljiv. Ništa nije upisano.");
                    int godina = p.DatumFakture.Year;
                    int brojFakture = FakturaObracun.SledeciBroj(godina, (int)LargoUpis.Najveci(c, tx, "FaStFak",
                        "FaStFak BETWEEN " + (godina * 10000) + " AND " + (godina * 10000 + 9999), "Faktura", "FakturaArh"));
                    if (Db.Table(c, tx, "SELECT COUNT(*) FROM dbo.Faktura WHERE FaOznFak = @b OR FaStFak = @b", "@b", brojFakture).Rows[0][0].Equals(0) == false)
                        throw new InvalidOperationException("Broj fakture " + brojFakture + " je već zauzet (FaOznFak). Ništa nije upisano.");
                    int zap = (int)LargoUpis.Najveci(c, tx, "FaPFakZap", null, "FakturaPostav", "FakturaPArhiv") + 1;
                    int prviZap = zap;

                    string korisnik = LargoUpis.Skrati(PlaniranjeDb.Korisnik, 16);
                    DateTime danas = DateTime.Today;
                    var nedostaju = new List<string>();
                    DataRow sablonZag = Sablon(c, tx, ulaz.Platilac, p.Modul);
                    DataRow prva = Db.Table(c, tx, "SELECT n.* FROM dbo.Narocilo n JOIN dbo.NarociloPostav s ON s.NaPStNar = n.NaStNar WHERE s.NaPNarZap = @z", "@z", p.Stavke[0].NaPNarZap).Rows[0];
                    DataRow pa = Db.Table(c, tx, "SELECT * FROM dbo.Partnerji WHERE PaSifra = @p", "@p", ulaz.Platilac).Rows[0];

                    // Zaglavlje (3.2).
                    var zag = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
                    {
                        { "NameOper", korisnik }, { "Datum", danas }, { "FaVpisalIme", korisnik }, { "FaVpisalDat", danas },
                        { "FaStFak", brojFakture }, { "FaOznFak", brojFakture }, { "FaVeza", brojFakture.ToString() },
                        { "FaStatus", "OD" }, { "FaAliasStatus", "OD" }, { "FaVrstDok", "RA" }, { "FaModul", p.Modul },
                        { "FaDatFak", p.DatumFakture }, { "FaDatDUR", p.DatumPrometa }, { "FaObdobje", p.DatumPrometa }, { "FaDatVal", p.DatumValute },
                        { "FaPartPlac", ulaz.Platilac }, { "FaPartPrjm", ulaz.Platilac },
                        { "FaNaziv", LargoUpis.Tekst(pa, "PaNaziv") }, { "FaUlicaHisnaSt", LargoUpis.Tekst(pa, "PaUlicaHisnaSt") }, { "FaKraj", LargoUpis.Tekst(pa, "PaKraj") },
                        { "FaMatSt", LargoUpis.Tekst(pa, "PaDMatSt") }, { "FaIzdDavki", LargoUpis.Ceo(pa, "PaDDV") == 1 ? 1 : 0 },
                        { "FaValutaCene", p.Valuta }, { "FaVrsteTec", 1 }, { "FaZnesFak", p.Ukupno }, { "FaProcPopusta", 0m },
                        { "FaDniDoPlac", p.DanaDoPlacanja }, { "FaKontOseba", p.Kontakt },
                        { "FaNacinPlacila", IzPorudzbineIliSablona(prva, "NaNacinPlacila", sablonZag, "FaNacinPlacila") },
                        { "FaDobPogoji", IzPorudzbineIliSablona(prva, "NaDobPogoji", sablonZag, "FaDobPogoji") },
                        { "FaNacinDobave", IzPorudzbineIliSablona(prva, "NaNacinDobave", sablonZag, "FaNacinDobave") },
                        { "FaZastopnik", LargoUpis.Ceo(prva, "NaZastopnik") },
                        { "FaRefer", sablonZag != null && LargoUpis.Ceo(sablonZag, "FaRefer") != 0 ? LargoUpis.Ceo(sablonZag, "FaRefer") : LargoUpis.Ceo(prva, "NaRefer") },
                        { "FaSifPrenosa", sablonZag == null ? 0 : LargoUpis.Ceo(sablonZag, "FaSifPrenosa") },
                        { "FaSmSifra", Prvi(LargoUpis.Tekst(prva, "NaSmSifra"), sablonZag == null ? "" : LargoUpis.Tekst(sablonZag, "FaSmSifra")) },
                        { "FaJezikIzp", Prvi(LargoUpis.Tekst(prva, "NaJezikIzp"), sablonZag == null ? "" : LargoUpis.Tekst(sablonZag, "FaJezikIzp")) },
                        { "FaStKupNar", p.StKupNar }, { "FaRefVrstDok", "" }, { "FaRefStDok", 0 }, { "FaStDni", 0 }, { "FaSifObjekt", 0 },
                        { "FaOpomba1", p.Napomena1 }, { "FaOpomba2", p.Napomena2 }, { "FaOpomba3", p.Napomena3 }
                    };
                    foreach (string k in NuleZaglavlja) zag[k] = 0;
                    LargoUpis.Ubaci(c, tx, "dbo.Faktura", sablonZag, new string[0], zag, nedostaju, false);

                    // Stavke usluga (3.3, 4.4).
                    HashSet<string> kolone = LargoUpis.Kolone(c, tx, "dbo.FakturaPostav");
                    var izvori = Db.Table(c, tx, "SELECT * FROM dbo.NarociloPostav WHERE NaPNarZap IN (" + string.Join(",", p.Stavke.Select(s => s.NaPNarZap.ToString()).Distinct()) + ")")
                        .Rows.Cast<DataRow>().ToDictionary(r => Convert.ToInt32(r["NaPNarZap"]));
                    int pos = 0;
                    var zapisiStavki = new List<int>();
                    foreach (FakturaStavka s in p.Stavke)
                    {
                        DataRow np = izvori[s.NaPNarZap];
                        var red = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                        foreach (string k in NuleStavke) red[k] = 0;
                        for (int i = 0; i < Prepisi.GetLength(0); i++)
                            if (np.Table.Columns.Contains(Prepisi[i, 0]) && kolone.Contains(Prepisi[i, 1]))
                                red[Prepisi[i, 1]] = LargoUpis.Vrednost(np[Prepisi[i, 0]]);
                        red["NameOper"] = korisnik; red["Datum"] = danas; red["FaPVpisalIme"] = korisnik; red["FaPVpisalDat"] = danas;
                        red["FaPFakZap"] = zap; red["FaPIntParent"] = zap; red["FaPStFak"] = brojFakture; red["FaPStPos"] = ++pos;
                        red["FaPStatus"] = "OD"; red["FaPAliasStatus"] = "OD";
                        red["FaPOznaka"] = Prvi(LargoUpis.Tekst(np, "NaPOznaka"), "S");
                        red["FaPNaziv"] = s.Naziv; red["FaPOpomba"] = s.Napomena;
                        red["FaPKolOdpr"] = s.Kolicina; red["FaPCenaEM"] = s.Cena; red["FaPProcPopusta"] = s.Rabat; red["FaPZnesPopusta"] = s.Popust;
                        red["FaPDavZapSt"] = s.DavZapSt; red["FaPZnesDavka"] = s.Pdv; red["FaPZnesPost"] = s.Osnovica; red["FaPZnesSk"] = s.Ukupno;
                        red["FaPNetZnObrVal"] = s.OsnovicaRsd;
                        red["FaPVrstDokRef"] = "NAR"; red["FaPStDokRef"] = s.NaStNar; red["FaPDokZap"] = s.NaPNarZap;
                        red["FaPVrstDokVez"] = "";
                        if (s.JobID.HasValue)
                        {
                            red["FaPVrstDokVez"] = "JOB"; red["FaPStDokVez"] = s.JobID.Value; red["FaPDokVezZap"] = s.Pravac;
                            red["FaPOpomba2"] = s.Najava; red["FaPOpomba3"] = s.Relacija;
                            red["FaPDatPrevoza"] = s.DatumPrevoza.HasValue ? (object)s.DatumPrevoza.Value : DBNull.Value;
                            red["FaPDatRazlaganja"] = s.DatumRazlaganja.HasValue ? (object)s.DatumRazlaganja.Value : DBNull.Value;
                            red["FaPBrutoKg"] = s.BrutoKg ?? 0m; red["FaPNetoKg"] = s.NetoKg ?? 0m;
                        }
                        LargoUpis.Ubaci(c, tx, "dbo.FakturaPostav", null, new string[0], red, nedostaju, false);
                        zapisiStavki.Add(zap);
                        zap++;
                    }
                    // Stavke poreza (3.6), na kraju.
                    foreach (FakturaPorez d in p.Porezi)
                    {
                        var red = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                        foreach (string k in NuleStavke) red[k] = 0;
                        red["NameOper"] = korisnik; red["Datum"] = danas; red["FaPVpisalIme"] = korisnik; red["FaPVpisalDat"] = danas;
                        red["FaPFakZap"] = zap++; red["FaPIntParent"] = 0; red["FaPStFak"] = brojFakture; red["FaPStPos"] = ++pos;
                        red["FaPStatus"] = "OD"; red["FaPAliasStatus"] = "OD"; red["FaPOznaka"] = "D";
                        red["FaPSifra"] = d.DavZapSt; red["FaPSifMpPopa"] = d.DavZapSt.ToString(); red["FaPNaziv"] = d.Naziv; red["FaPNote"] = d.Naziv;
                        red["FaPKolOdpr"] = 1m; red["FaPKolOdpr2"] = 1m; red["FaPCenaEM"] = d.Iznos; red["FaPZnesPost"] = d.Iznos; red["FaPZnesSk"] = d.Iznos;
                        red["FaPZDavkom"] = "NE"; red["FaPDavZapSt"] = 0; red["FaPZnesDavka"] = 0m;
                        red["FaPVrstDokRef"] = ""; red["FaPStDokRef"] = 0; red["FaPDokZap"] = 0; red["FaPVrstDokVez"] = "";
                        LargoUpis.Ubaci(c, tx, "dbo.FakturaPostav", null, new string[0], red, nedostaju, false);
                    }

                    // Fakturisana količina na stavci porudžbenice (3.7).
                    foreach (var g in p.Stavke.GroupBy(s => s.NaPNarZap))
                        using (var cmd = Db.Command(c, tx, "UPDATE dbo.NarociloPostav SET NaPKolOdpr = ISNULL(NaPKolOdpr, 0) + @k WHERE NaPNarZap = @z", "@k", g.Sum(s => s.Kolicina), "@z", g.Key))
                            if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Fakturisana količina stavke porudžbenice (zapis " + g.Key + ") nije uvećana.");

                    // Račun banke (dbo.BankeFak), kao Largo pri novoj fakturi.
                    string banka = "nije upisan";
                    if (p.Banka.HasValue)
                    {
                        DataTable b = Db.Table(c, tx, "SELECT TOP 1 BFTransRac, BFOpomba FROM dbo.BankeFak WHERE BFSifraBa = @b ORDER BY BFStFak DESC", "@b", p.Banka.Value);
                        if (b.Rows.Count == 0) throw new InvalidOperationException("Račun banke " + p.Banka + " nije nađen u ranijim fakturama (dbo.BankeFak).");
                        Db.Lock(c, tx, "LARGO_BROJACI_BFAK");
                        int bfZap = (int)LargoUpis.Najveci(c, tx, "BFZapSt", null, "BankeFak", "BankeFakArhiv") + 1;
                        LargoUpis.Ubaci(c, tx, "dbo.BankeFak", null, new string[0], new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
                        {
                            { "NameOper", LargoUpis.Skrati(PlaniranjeDb.Korisnik, 20) }, { "Datum", danas }, { "BFZapSt", bfZap }, { "BFStFak", brojFakture }, { "BFStPos", 1 },
                            { "BFSifraBa", p.Banka.Value }, { "BFTransRac", LargoUpis.Tekst(b.Rows[0], "BFTransRac") }, { "BFOpomba", LargoUpis.Tekst(b.Rows[0], "BFOpomba") }
                        }, nedostaju, false);
                        banka = p.Banka + " (" + LargoUpis.Tekst(b.Rows[0], "BFTransRac") + " " + LargoUpis.Tekst(b.Rows[0], "BFOpomba") + ")";
                    }

                    // Veza Job → faktura (4.5).
                    string kreirao = LargoUpis.Skrati(PlaniranjeDb.Korisnik, 100);
                    for (int i = 0; i < p.Stavke.Count; i++)
                    {
                        FakturaStavka s = p.Stavke[i];
                        if (!s.JobID.HasValue) continue;
                        using (var cmd = Db.Command(c, tx,
                            "INSERT planiranje.OP_JobFaktura (JobID, Pravac, FaStFak, FaPFakZap, NaPNarZap, Kolicina, Kreirao) VALUES (@j, @p, @f, @z, @n, @k, @u)",
                            "@j", s.JobID.Value, "@p", s.Pravac, "@f", brojFakture, "@z", zapisiStavki[i], "@n", s.NaPNarZap, "@k", s.Kolicina, "@u", kreirao))
                            cmd.ExecuteNonQuery();
                    }

                    // Provera pre potvrde ili poništavanja (5.2, korak 9).
                    DataRow prov = Db.Table(c, tx,
                        "SELECT (SELECT COUNT(*) FROM dbo.Faktura WHERE FaStFak = @f) AS Zaglavlja, " +
                        "(SELECT COUNT(*) FROM dbo.FakturaPostav WHERE FaPStFak = @f AND RTRIM(FaPOznaka) <> 'D') AS Usluga, " +
                        "(SELECT COUNT(*) FROM dbo.FakturaPostav WHERE FaPStFak = @f AND RTRIM(FaPOznaka) = 'D') AS Poreza, " +
                        "(SELECT COUNT(*) FROM dbo.FakturaPostav WHERE FaPStFak = @f AND RTRIM(FaPOznaka) <> 'D' AND (RTRIM(ISNULL(FaPVrstDokRef, '')) <> 'NAR' OR ISNULL(FaPDokZap, 0) = 0)) AS BezVeze, " +
                        "(SELECT ISNULL(SUM(FaPZnesSk), 0) FROM dbo.FakturaPostav WHERE FaPStFak = @f AND RTRIM(FaPOznaka) <> 'D') AS ZbirUsluga, " +
                        "(SELECT ISNULL(SUM(FaPZnesDavka), 0) FROM dbo.FakturaPostav WHERE FaPStFak = @f AND RTRIM(FaPOznaka) <> 'D') AS ZbirPdv, " +
                        "(SELECT ISNULL(SUM(FaPZnesSk), 0) FROM dbo.FakturaPostav WHERE FaPStFak = @f AND RTRIM(FaPOznaka) = 'D') AS ZbirPoreza, " +
                        "(SELECT FaZnesFak FROM dbo.Faktura WHERE FaStFak = @f) AS Znes", "@f", brojFakture).Rows[0];
                    if (Convert.ToInt32(prov["Zaglavlja"]) != 1 || Convert.ToInt32(prov["Usluga"]) != p.Stavke.Count || Convert.ToInt32(prov["Poreza"]) != p.Porezi.Count)
                        throw new InvalidOperationException("Posle upisa faktura " + brojFakture + " ima " + prov["Usluga"] + " stavki usluga i " + prov["Poreza"] + " stavki poreza umesto "
                            + p.Stavke.Count + " i " + p.Porezi.Count + " (okidač ili ograničenje).");
                    if (Convert.ToInt32(prov["BezVeze"]) != 0) throw new InvalidOperationException("Posle upisa " + prov["BezVeze"] + " stavki usluga nema vezu NAR na stavku porudžbenice.");
                    if (Convert.ToDecimal(prov["ZbirUsluga"]) != Convert.ToDecimal(prov["Znes"]))
                        throw new InvalidOperationException("Zbir stavki usluga (" + Convert.ToDecimal(prov["ZbirUsluga"]).ToString("N2") + ") nije iznos fakture (" + Convert.ToDecimal(prov["Znes"]).ToString("N2") + ").");
                    if (Convert.ToDecimal(prov["ZbirPoreza"]) != Convert.ToDecimal(prov["ZbirPdv"]))
                        throw new InvalidOperationException("Zbir stavki poreza (" + Convert.ToDecimal(prov["ZbirPoreza"]).ToString("N2") + ") nije zbir PDV-a stavki (" + Convert.ToDecimal(prov["ZbirPdv"]).ToString("N2") + ").");
                    foreach (var g in p.Stavke.GroupBy(s => s.NaPNarZap))
                    {
                        decimal sada = Convert.ToDecimal(Db.Table(c, tx, "SELECT ISNULL(NaPKolOdpr, 0) FROM dbo.NarociloPostav WHERE NaPNarZap = @z", "@z", g.Key).Rows[0][0]);
                        if (sada != g.First().Fakturisano + g.Sum(s => s.Kolicina))
                            throw new InvalidOperationException("Fakturisana količina stavke porudžbenice " + g.First().NaStNar + "/" + g.First().NaPStPos + " posle upisa je " + sada
                                + " umesto " + (g.First().Fakturisano + g.Sum(s => s.Kolicina)) + " (okidač na NarociloPostav).");
                    }

                    rez.NoviKljucevi.Add(brojFakture);
                    rez.Redovi.Add((probni ? "PROBNI UPIS (ništa se ne čuva): " : "Upisano u Largo: ") + "faktura " + brojFakture + " (" + p.Modul + ", " + p.Valuta + ", status OD) za "
                        + p.NazivPlatioca + " (" + ulaz.Platilac + "), datum " + p.DatumFakture.ToString("dd.MM.yyyy") + ", promet " + p.DatumPrometa.ToString("dd.MM.yyyy")
                        + ", valuta plaćanja " + p.DatumValute.ToString("dd.MM.yyyy") + ".");
                    rez.Redovi.Add("Stavke usluga: " + p.Stavke.Count + ", stavke poreza: " + p.Porezi.Count + " (" + string.Join("; ", p.Porezi.Select(d => d.Naziv + " = " + d.Iznos.ToString("N2"))) + ").");
                    rez.Redovi.Add("Osnovica " + p.Osnovica.ToString("N2") + ", PDV " + p.Pdv.ToString("N2") + ", ukupno " + p.Ukupno.ToString("N2") + " " + p.Valuta + ".");
                    if (p.Preracunato) rez.Redovi.Add("Cene preračunate iz " + p.ValutaPorudzbenice + " srednjim kursom na datum fakture: 1 " + p.ValutaPorudzbenice + " = " + p.Kurs.ToString("0.0000") + " RSD.");
                    foreach (var g in p.Stavke.GroupBy(s => s.NaPNarZap))
                        rez.Redovi.Add("Porudžbenica " + g.First().NaStNar + "/" + g.First().NaPStPos + ": fakturisano " + g.First().Fakturisano.ToString("0.####") + " → "
                            + (g.First().Fakturisano + g.Sum(s => s.Kolicina)).ToString("0.####") + " (naručeno " + g.First().Naruceno.ToString("0.####") + ").");
                    if (izJoba)
                        rez.Redovi.Add("Jobovi na fakturi: " + string.Join(", ", p.Stavke.Where(s => s.JobID.HasValue).Select(s => s.JobID + "/" + s.Pravac)) + " (planiranje.OP_JobFaktura).");
                    rez.Redovi.Add("Račun banke (BankeFak): " + banka + ".");
                    rez.Redovi.Add("Ključevi stavki (FaPFakZap): " + prviZap + "–" + (zap - 1) + " (MAX + 1 sa arhivom).");
                    rez.Redovi.AddRange(p.Upozorenja);
                    LargoUpis.Prijavi(nedostaju, rez.Redovi);
                    rez.Redovi.Add("Otvorite fakturu " + brojFakture + " u Largu, uradite preračun, pa potvrdu i štampu.");

                    if (probni) tx.Rollback(); else tx.Commit();
                    return rez;
                }
                catch
                {
                    try { tx.Rollback(); } catch (InvalidOperationException) { }
                    throw;
                }
            }
        }

        private static int IzPorudzbineIliSablona(DataRow porudzbenica, string kolona, DataRow sablon, string kolonaSablona)
        {
            int v = LargoUpis.Ceo(porudzbenica, kolona);
            return v != 0 || sablon == null ? v : LargoUpis.Ceo(sablon, kolonaSablona);
        }
    }
}
