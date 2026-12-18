using System;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.6.0 (B / T1, R-L576): dužina teksta nikad ne poništava upis maila. Jedna funkcija (DuzineKolona) skraćuje tekst na stvarnu dužinu kolone
    /// (pre OP_935: Napomena teretnice 512, istorije 400; posle OP_935: nvarchar(max) – bez skraćivanja) i daje INTERNO „tekst skraćen“.
    /// </summary>
    [TestClass]
    public class V360T1Tests
    {
        private static readonly string Dugo = new string('x', 4995) + "KRAJ!";   // 5.000 znakova

        private static SqlCommand Cmd(string sql, params object[] arg)
        {
            var cmd = new SqlCommand(sql);
            for (int i = 0; i + 1 < arg.Length; i += 2) { var p = cmd.Parameters.AddWithValue((string)arg[i], arg[i + 1]); p.SqlDbType = SqlDbType.NVarChar; p.Size = -1; }
            return cmd;
        }

        private static DuzineKolona PreOp935()
        {
            var d = new DuzineKolona();
            d.Postavi("tmpJobs.Napomena", 2000); d.Postavi("tmpTeretnica.Napomena", 512); d.Postavi("tmpJobsIstorija.Napomena", 400);
            d.Postavi("tmpJobsIstorija.StaraVrednost", 2000); d.Postavi("tmpJobsIstorija.NovaVrednost", 2000);
            d.Postavi("tmpJobsPolje.TekstIzDokumenta", 1000); d.Postavi("tmpJobsPolje.Kandidati", 1000); d.Postavi("tmpTeretnicaStavke.OpisNepravilnosti", 1024);
            return d;
        }

        private static DuzineKolona PosleOp935()
        {
            var d = PreOp935();
            foreach (var k in new[] { "tmpJobs.Napomena", "tmpTeretnica.Napomena", "tmpJobsIstorija.Napomena", "tmpJobsIstorija.StaraVrednost", "tmpJobsIstorija.NovaVrednost",
                                      "tmpJobsPolje.TekstIzDokumenta", "tmpJobsPolje.Kandidati", "tmpTeretnicaStavke.OpisNepravilnosti" }) d.Postavi(k, -1);
            return d;
        }

        [TestMethod, TestCategory("V360")]
        public void T1_istorija_napomena_5000_znakova_pre_OP935_skracena_na_400_sa_internom()
        {
            var d = PreOp935();
            var cmd = Cmd("INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena)\r\nVALUES (@j, @t, @k, @s, @n, @d, @r, @nap)",
                "@j", 1, "@t", DBNull.Value, "@k", "Napomena", "@s", Dugo, "@n", "kratko", "@d", DBNull.Value, "@r", "IZRACUNATO", "@nap", Dugo);
            d.Prilagodi(cmd);
            var nap = (string)cmd.Parameters["@nap"].Value;
            Assert.AreEqual(400, nap.Length);
            Assert.IsTrue(nap.EndsWith("…", StringComparison.Ordinal));
            Assert.AreEqual(2000, ((string)cmd.Parameters["@s"].Value).Length, "StaraVrednost 2000");
            Assert.AreEqual("kratko", cmd.Parameters["@n"].Value);
            var poruke = d.PorukeIPrazni();
            Assert.IsTrue(poruke.Any(p => p.Contains("tmpJobsIstorija.Napomena") && p.Contains("5000") && p.Contains("400")), string.Join(" | ", poruke));
            Assert.AreEqual(0, d.Skraceno.Count, "posle poruka zapis je prazan (sledeći mail)");
        }

        [TestMethod, TestCategory("V360")]
        public void T1_posle_OP935_nvarchar_max_tekst_ostaje_ceo()
        {
            var d = PosleOp935();
            var cmd = Cmd("UPDATE planiranje.tmpTeretnica SET Grupa = @g, Napomena = @n WHERE ID = @t", "@g", "1", "@n", Dugo, "@t", "7");
            d.Prilagodi(cmd);
            Assert.AreEqual(5000, ((string)cmd.Parameters["@n"].Value).Length);
            Assert.AreEqual(0, d.PorukeIPrazni().Count);
            Assert.AreEqual(1073741823, d.Max("tmpTeretnica", "Napomena"), "LEFT(…, n) za nvarchar(max)");
            Assert.AreEqual(512, PreOp935().Max("tmpTeretnica", "Napomena"));
        }

        [TestMethod, TestCategory("V360")]
        public void T1_tmpJobs_napomena_teretnica_polje_i_stavka_pre_OP935()
        {
            var d = PreOp935();
            var c1 = Cmd("UPDATE planiranje.tmpJobs SET PoslednjiDokumentID = ISNULL(@dok, PoslednjiDokumentID), Napomena = @nap WHERE ID = @id", "@dok", DBNull.Value, "@nap", Dugo, "@id", "1");
            d.Prilagodi(c1);
            Assert.AreEqual(2000, ((string)c1.Parameters["@nap"].Value).Length);
            var c2 = Cmd(@"IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = @j AND Kolona = @k)
    UPDATE planiranje.tmpJobsPolje SET Vrednost = @v, TekstIzDokumenta = @tekst, Rubrika = @r, Kandidati = @kan, Izmenjeno = SYSDATETIME()
    WHERE JobID = @j AND Kolona = @k AND RucnoIzmenjeno = 0
ELSE
    INSERT planiranje.tmpJobsPolje (JobID, TeretnicaID, Kolona, Vrednost, TekstIzDokumenta, Rubrika, DokumentID, Pouzdanost, Kandidati)
    VALUES (@j, @t, @k, @v, @tekst, @r, @d, @p, @kan)", "@j", "1", "@k", "PlatilacID", "@v", "", "@tekst", Dugo, "@r", "r7", "@kan", Dugo, "@t", DBNull.Value, "@d", DBNull.Value, "@p", "0");
            d.Prilagodi(c2);
            Assert.AreEqual(1000, ((string)c2.Parameters["@tekst"].Value).Length);
            Assert.AreEqual(1000, ((string)c2.Parameters["@kan"].Value).Length);
            var c3 = Cmd("UPDATE planiranje.tmpTeretnicaStavke SET OpisNepravilnosti = ISNULL(OpisNepravilnosti, @o) WHERE ID = @id", "@o", Dugo, "@id", "1");
            d.Prilagodi(c3);
            Assert.AreEqual(1024, ((string)c3.Parameters["@o"].Value).Length);
            var c4 = Cmd("INSERT planiranje.tmpTeretnica (JobID, Grupa, Napomena) OUTPUT INSERTED.ID VALUES (@j, @g, @n)", "@j", "1", "@g", "1", "@n", Dugo);
            d.Prilagodi(c4);
            Assert.AreEqual(512, ((string)c4.Parameters["@n"].Value).Length, "tmpTeretnica.Napomena 512 (R-L571)");
            Assert.AreEqual(5, d.PorukeIPrazni().Count, "jedna poruka po koloni: tmpJobs.Napomena, Polje.TekstIzDokumenta, Polje.Kandidati, Stavke.OpisNepravilnosti, Teretnica.Napomena");
        }

        [TestMethod, TestCategory("V360")]
        public void T1_mapiranje_ne_dira_izraze_i_druge_kolone()
        {
            var m = DuzineKolona.Mapiraj("UPDATE planiranje.tmpJobs SET Napomena = LEFT(@n + ISNULL(Napomena, N''), 2000), Referenca = @r WHERE ID = @k");
            Assert.IsFalse(m.Any(x => x.param == "@n"), "izraz LEFT(@n + …) nije jednostavna dodela");
            Assert.IsTrue(m.Any(x => x.param == "@r" && x.kolona == "Referenca"));
            Assert.IsFalse(m.Any(x => x.param == "@k"), "WHERE nije dodela");
            // probne tabele (tmpProba*) koriste dužine pravih
            var d = PreOp935();
            Assert.AreEqual(400, d.Duzina("planiranje.tmpProbaJobsIstorija", "Napomena"));
        }

        /// <summary>Sa bazom (CIMPROVERA_KONEKCIJA_TEST, u transakciji koja se uvek vraća): red istorije sa napomenom od 5.000 znakova i teretnica sa napomenom
        /// od 5.000 znakova se upisuju (pre OP_935 skraćeno, posle OP_935 celo) – nijedan SqlException 8152/2628.</summary>
        [TestMethod, TestCategory("V360"), TestCategory("Baza")]
        public void T1_sa_bazom_napomena_5000_znakova_upis_prolazi()
        {
            var k = Environment.GetEnvironmentVariable("CIMPROVERA_KONEKCIJA_TEST");
            if (string.IsNullOrEmpty(k)) Assert.Inconclusive("Nema CIMPROVERA_KONEKCIJA_TEST – test sa bazom se ne izvršava.");
            var put = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pravila", "cim_validation_rules.json");
            var pravila = PravilaSkup.IzTeksta(File.ReadAllText(put), put);
            using (var c = UpisUBazu.Otvori(k))
            {
                var tx = c.BeginTransaction();
                try
                {
                    var u = new UpisUBazu(null, null, pravila.Kp) { Izvor = UpisUBazu.IzvorProvera };
                    var t = typeof(UpisUBazu);
                    t.GetField("c", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(u, c);
                    t.GetField("tx", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(u, tx);
                    u.Duzine.Ucitaj(c, tx);
                    object Sk(string sql, params object[] a) => t.GetMethod("Skalar", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(u, new object[] { sql, a });
                    var job = Convert.ToInt32(Sk("INSERT planiranje.tmpJobs (KljucPosiljke, Referenca, Kreirao, Kreirano, Napomena) OUTPUT INSERTED.ID VALUES (@k, N'TEST-T1', 'CimProvera', SYSDATETIME(), @n)",
                        "@k", "test-t1:" + Guid.NewGuid(), "@n", Dugo));
                    t.GetMethod("Istorija", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(u, new object[] { (int?)job, null, "Napomena", Dugo, Dugo, null, "IZRACUNATO", Dugo });
                    var tid = Convert.ToInt32(Sk("INSERT planiranje.tmpTeretnica (JobID, Grupa, Zamenjena, Kreirano, Napomena) OUTPUT INSERTED.ID VALUES (@j, 1, 0, SYSDATETIME(), @n)", "@j", job, "@n", Dugo));
                    var dIst = u.Duzine.Duzina("tmpJobsIstorija", "Napomena").Value;
                    var upisano = Convert.ToInt32(Sk("SELECT TOP 1 LEN(Napomena) FROM planiranje.tmpJobsIstorija WHERE JobID = @j ORDER BY ID DESC", "@j", job));
                    Assert.AreEqual(dIst < 0 ? 5000 : dIst, upisano, "istorija: dužina po koloni (" + dIst + ")");
                    var dTer = u.Duzine.Duzina("tmpTeretnica", "Napomena").Value;
                    Assert.AreEqual(dTer < 0 ? 5000 : dTer, Convert.ToInt32(Sk("SELECT LEN(Napomena) FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", tid)));
                }
                finally { tx.Rollback(); }
            }
        }

        /// <summary>B3: „Prebaci u najavu“ – komentar od 5.000 znakova se skraćuje na dužinu kolone dbo.Najava (i veličinu parametra); dbo se samo čita.</summary>
        [TestMethod, TestCategory("V360")]
        public void T1_prebaci_u_najavu_dugacak_komentar_skracen_na_duzinu_kolone_dbo()
        {
            try
            {
                Saobracaj.Common.DuzineDbo.Postavi("NajavaTest", new System.Collections.Generic.Dictionary<string, int> { ["Komentar"] = 300, ["Zadatak"] = 90 });
                var cmd = new SqlCommand("InsertNajava") { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@Komentar", SqlDbType.NVarChar) { Value = Dugo, Size = 500 });
                cmd.Parameters.Add(new SqlParameter("@Faktura", SqlDbType.NVarChar) { Value = new string('f', 40), Size = 30 });
                cmd.Parameters.Add(new SqlParameter("@Zadatak", SqlDbType.NVarChar) { Value = "SAD-HER 94", Size = 500 });
                cmd.Parameters.Add(new SqlParameter("@ID", SqlDbType.Int) { Value = 5 });
                var opis = Saobracaj.Common.DuzineDbo.Prilagodi(cmd, "NajavaTest");
                Assert.AreEqual(300, ((string)cmd.Parameters["@Komentar"].Value).Length, "kolona dbo 300 < parametar 500");
                Assert.AreEqual(30, ((string)cmd.Parameters["@Faktura"].Value).Length, "kolona nepoznata – veličina parametra");
                Assert.AreEqual("SAD-HER 94", cmd.Parameters["@Zadatak"].Value);
                Assert.AreEqual(2, opis.Count, string.Join(" | ", opis));
            }
            finally { Saobracaj.Common.DuzineDbo.Postavi("NajavaTest", null); }
        }
    }
}
