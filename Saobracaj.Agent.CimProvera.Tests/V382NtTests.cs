using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.NT;
using Saobracaj.Common.NT;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.8.2: NT kontrola – B0 (upis pod pravima servisa) i BN (nalazi HER-SAD 96).</summary>
    [TestClass, TestCategory("V382"), TestCategory("NT")]
    public class V382NtTests
    {
        private static Citanje.Ocr ocr;
        private static readonly Dictionary<int, NtMailUlaz> kes = new Dictionary<int, NtMailUlaz>();

        internal static NtMailUlaz Mail(int uid)
        {
            var f = Putanje.Eml(uid);
            if (!File.Exists(f)) Assert.Inconclusive("nema " + f);
            lock (kes)
            {
                if (kes.TryGetValue(uid, out var u)) return u;
                if (ocr == null) ocr = NtMail.NoviOcr(AgentConfig.Ucitaj());
                return kes[uid] = NtMail.IzEml(File.ReadAllBytes(f), uid, ocr, null, false);
            }
        }

        private static NtDokument Nt(string sredstvo, DateTime kada, string mrn = null)
        {
            var d = new NtDokument { Vrsta = NtVrsta.NT, Primljeno = kada, MRN = mrn };
            CitacNt.PrevoznoSredstvo(d, sredstvo);
            return d;
        }
        private static NtDokument MailJ(string j) => new NtDokument { Vrsta = NtVrsta.Mail, Jedinica = j, Primljeno = new DateTime(2026, 12, 23) };
        private static NtRed Jed(params NtDokument[] d) => NtPoredjenje.Uporedi(d).Redovi.Single(x => x.Podatak == "Tovarna jedinica");

        [TestMethod]
        public void BN2_pogresna_kontrolna_cifra_na_NT_je_crveno_nikad_nema()
        {
            var nt = Nt("30/HROC1314-LKWA0512147/DE", new DateTime(2026, 12, 22));
            Assert.IsNull(nt.Jedinica, "neispravan broj nije ključ");
            Assert.AreEqual("LKWA0512147", nt.JedinicaNeispravna);
            Assert.AreEqual("HROC1314", nt.Tablica);
            var r = Jed(MailJ("LKWA0513147"), nt);
            Assert.AreEqual(NtOcena.CRVENO, r.Ocena);
            Assert.AreEqual("LKWA0512147", r.NT);
            StringAssert.Contains(r.Razlog, "kontrolna cifra ne prolazi");
            Assert.IsFalse(r.Razlog.Contains("nema"), r.Razlog);
            // bez jedinice u mailu i sa OCR-a: žuto, opet nikad „nema“
            Assert.AreEqual(NtOcena.ZUTO, Jed(MailJ(null), nt).Ocena);
            nt.Nacin = "OCR";
            Assert.AreEqual(NtOcena.ZUTO, Jed(MailJ("LKWA0513147"), nt).Ocena);
        }

        [TestMethod]
        public void BN2_ispravljen_NT_vazi_i_kada_stari_ima_MRN()
        {
            var stari = Nt("30/HROC1314-LKWA0512147/DE", new DateTime(2026, 12, 22), "26RS025046N6WZ5XJ0");
            var novi = Nt("30/HROC1314-LKWA0513147/DE", new DateTime(2026, 12, 24));
            Assert.AreSame(novi, NtPoredjenje.GlavniNT(new[] { stari, novi }));
            Assert.AreEqual(NtOcena.ZELENO, Jed(MailJ("LKWA0513147"), stari, novi).Ocena);
            // obrnuto: ispravan stariji NT sa MRN-om ostaje ispred novijeg bez MRN-a (staro pravilo)
            var ok = Nt("30/HROC1314-LKWA0513147/DE", new DateTime(2026, 12, 22), "26RS025046N6WZ5XJ0");
            Assert.AreSame(ok, NtPoredjenje.GlavniNT(new[] { ok, novi }));
        }

        [TestMethod]
        public void BN2_UID_4814_crveno_4963_zeleno()
        {
            var r1 = Jed(Mail(4814).Svi.ToArray());
            Assert.AreEqual(NtOcena.CRVENO, r1.Ocena, r1.Faktura + " | " + r1.NT + " | " + r1.Razlog);
            var r2 = Jed(Mail(4814).Svi.Concat(Mail(4963).Svi).ToArray());
            Assert.AreEqual(NtOcena.ZELENO, r2.Ocena, r2.Faktura + " | " + r2.NT + " | " + r2.Razlog);
            Assert.AreEqual("LKWA0513147", r2.NT);
        }

        private static List<NtDokument> Fakture(int uid) => Mail(uid).Dokumenti.Where(d => d.Vrsta == NtVrsta.Faktura).ToList();
        private static NtRezultat Rez(params int[] uid) => NtPoredjenje.Uporedi(uid.SelectMany(u => Mail(u).Svi).ToList());
        private static string Opis(NtRezultat r) => r.Status + "\n" + string.Join("\n", r.Redovi);

        [TestMethod]
        public void BN3_Novelis_4799_4830()
        {
            var f = Fakture(4799);
            CollectionAssert.AreEqual(new[] { "90907809", "90907810" }, f.Select(x => x.Broj).ToArray());
            Assert.IsTrue(f.All(x => x.Izgled == "NOVELIS" && x.StranaOd == x.StranaDo && x.StavkePotpune == true));
            CollectionAssert.AreEqual(new decimal?[] { 43730.76m, 43289.03m }, f.Select(x => x.Iznos).ToArray());
            CollectionAssert.AreEqual(new decimal?[] { 10890m, 10780m }, f.Select(x => x.Neto).ToArray());
            CollectionAssert.AreEqual(new decimal?[] { 11010m, 10900m }, f.Select(x => x.Bruto).ToArray());
            CollectionAssert.AreEqual(new[] { "81076918", "81076919" }, f.Select(x => x.Otpremnica).ToArray());
            Assert.IsTrue(f.All(x => x.Stavke.Single().Tarifa == "76061211" && x.Stavke.Single().Poreklo == "DE"));
            var ex = Mail(4799).Dokumenti.Single(d => d.Vrsta == NtVrsta.EX);
            CollectionAssert.AreEqual(new[] { "90907809", "90907810" }, ex.Fakture);
            Assert.AreEqual(1, ex.BrojNaimenovanja);
            Assert.IsTrue(Mail(4799).Dokumenti.Any(d => d.Vrsta == NtVrsta.Otpremnica && d.StranaOd == 9 && d.StranaDo == 10), "strane 9 i 10 su otpremnice");
            var r = Rez(4799, 4830);
            Assert.AreEqual(0, r.NeupareneFakture.Count, Opis(r));
            var iznos = r.Redovi.Single(x => x.Podatak == "Iznos");
            Assert.AreEqual("87.019,79 EUR", iznos.Faktura); Assert.AreEqual(NtOcena.ZELENO, iznos.Ocena, Opis(r));
            Assert.AreEqual("SLAZE_SE", r.Status, Opis(r));
        }

        [TestMethod]
        public void BN3_Novelis_4792_i_4800_broj_i_EX()
        {
            foreach (var u in new[] { 4792, 4800 })
            {
                var f = Fakture(u); var ex = Mail(u).Dokumenti.Single(d => d.Vrsta == NtVrsta.EX);
                Assert.IsTrue(f.Count > 0 && f.All(x => x.Izgled == "NOVELIS" && x.Broj != null && x.StavkePotpune == true), "UID " + u + ": " + string.Join("; ", f.Select(x => x.Broj + " " + x.Napomena)));
                CollectionAssert.AreEquivalent(f.Select(x => x.Broj).ToArray(), ex.Fakture, "UID " + u);
                Assert.AreEqual(ex.Neto, f.Sum(x => x.Neto), "UID " + u);
                Assert.AreEqual(1, ex.BrojNaimenovanja, "UID " + u);
            }
        }

        [TestMethod]
        public void BN4_NLMK_tri_strane_su_jedna_faktura()
        {
            var f = Fakture(2587);
            CollectionAssert.AreEquivalent(new[] { "3325021799", "3325021798" }, f.Select(x => x.Broj).ToArray());
            Assert.IsTrue(f.All(x => x.StranaOd == 1 && x.StranaDo == 3 && x.StavkePotpune == true && x.Valuta == "EUR"));
            var a = f.Single(x => x.Broj == "3325021799");
            Assert.AreEqual(3617.28m, a.Iznos); Assert.AreEqual(2826m, a.Neto); Assert.AreEqual("72254040", a.Stavke.Single().Tarifa); Assert.AreEqual("BE", a.Stavke.Single().Poreklo);
            Assert.AreEqual(21703.68m, f.Sum(x => x.Iznos), "zbir = iznos na EX-u (mail 7.12.)");
            Assert.AreEqual(16956m, f.Sum(x => x.Neto), "neto = masa na EX-u");
        }

        [TestMethod]
        public void BN4_Bilstein_prva_strana_bez_stavki()
        {
            foreach (var (u, broj, iznos) in new[] { (3086, "12677031", 50048.30m), (3756, "12677022", 0m) })
            {
                var f = Fakture(u).Single();
                Assert.AreEqual("BILSTEIN", f.Izgled); Assert.AreEqual(broj, f.Broj); Assert.AreEqual(1, f.StranaOd);
                if (iznos > 0) Assert.AreEqual(iznos, f.Iznos);
                Assert.IsTrue(f.Bruto > 0 && f.Neto > 0 && f.StavkePotpune == true, "UID " + u + ": " + f.Napomena);
                var r = Rez(u);
                Assert.AreEqual(1, r.Parovi.Count, "UID " + u + "\n" + Opis(r));
            }
        }

        [TestMethod]
        public void BN4_MOTOPLAST_broj_i_naziv()
        {
            Assert.AreEqual("SI26SI0221", Fakture(4843).Single().Broj);
            Assert.AreEqual(1.0, NtPoredjenje.SlicnostNaziva("MOTO-PLAST DOO", "MOTOPLAST DOO NJEGOSEVA 111 NOVA PAZOVA"), 0.001);
            Assert.AreEqual(1.0, NtPoredjenje.SlicnostNaziva("MOTOPLAST", "MOTO-PLAST D.O.O."), 0.001);
            Assert.AreEqual(0.0, NtPoredjenje.SlicnostNaziva("MOTO-PLAST DOO", "METALING DOO VILINE VODE"), 0.001);
            Assert.AreEqual("12345678", FakturaOpsta.BrojFakture("Invoice No. 12345678"));
            Assert.IsNull(FakturaOpsta.BrojFakture("Invoice Our VAT No. SI81312784"));
        }

        [TestMethod]
        public void BN5_zamenjena_faktura_ne_ulazi_u_zbir()
        {
            Assert.AreEqual(NtPoredjenje.OznakaZamene, NtCitac.ZamenaFaktura("Can you please review it now?\nThese should be the right invoices."));
            Assert.AreEqual(NtPoredjenje.OznakaZamene + ": SI26B01511", NtCitac.ZamenaFaktura("za ovaj NT koristiti fakturu koja se nalazi u prilogu (SI26SI0221) a onu koja se nalazi na terenu (SI26B01511) skloniti."));
            Assert.IsNull(NtCitac.ZamenaFaktura("Please close EX document and issue NT. Invoice in attachment."));
            NtDokument F(string b, int uid, int dan, decimal iznos) => new NtDokument { Vrsta = NtVrsta.Faktura, Izgled = "NLMK", Broj = b, UID = uid, Primljeno = new DateTime(2026, 12, dan), Iznos = iznos, Valuta = "EUR" };
            var ex = new NtDokument { Vrsta = NtVrsta.EX, MRN = "26DE290602501407B2", Fakture = { "P1", "P2" } };
            var mail = new NtDokument { Vrsta = NtVrsta.Mail, UID = 2, Primljeno = new DateTime(2026, 12, 7), Napomena = NtPoredjenje.OznakaZamene };
            var docs = new List<NtDokument> { ex, mail, F("LOSA", 1, 6, 100), F("P1", 2, 7, 10), F("P2", 2, 7, 20) };
            var r = NtPoredjenje.Uporedi(docs);
            Assert.AreEqual("30,00 EUR", r.Redovi.Single(x => x.Podatak == "Iznos").Faktura);
            Assert.AreEqual(NtOcena.SIVO, r.Redovi.Single(x => x.Podatak == "Zamenjena faktura").Ocena);
            Assert.AreEqual(0, r.NeupareneFakture.Count);
            // faktura koja je na EX-u ostaje i kada stigne „right invoices“ za drugu; bez EX-a i NT-a ništa se ne izbacuje
            ex.Fakture.Add("LOSA"); docs[2].Napomena = "";
            Assert.AreEqual("130,00 EUR", NtPoredjenje.Uporedi(docs).Redovi.Single(x => x.Podatak == "Iznos").Faktura);
            Assert.AreEqual("130,00 EUR", NtPoredjenje.Uporedi(docs.Skip(1)).Redovi.Single(x => x.Podatak == "Iznos").Faktura);
            // stvarni mailovi: 2378 pogrešna faktura, 2587 prave, 3078 EX
            Assert.AreEqual("21.703,68 EUR", Rez(2378, 2587, 3078).Redovi.Single(x => x.Podatak == "Iznos").Faktura);
        }

        [TestMethod]
        public void BN6_broj_skrivenih_posiljki()
        {
            Assert.AreEqual("Prikazano 2, ništa nije skriveno.", TmpNtUpiti.TekstBroja(2, new Dictionary<string, int> { ["RAZLIKA"] = 2 }));
            StringAssert.StartsWith(TmpNtUpiti.TekstBroja(2, new Dictionary<string, int> { ["RAZLIKA"] = 2, ["SLAZE_SE"] = 6, ["CEKA_DOKUMENTA"] = 3 }), "Prikazano 2, skriveno 9 (slaže se 6, čeka dokumenta 3)");
            StringAssert.Contains(TmpNtUpiti.BrojPoStatusu, "GROUP BY p.Status"); Assert.IsFalse(TmpNtUpiti.BrojPoStatusu.Contains("ORDER BY"));
        }

        /// <summary>B0: isti zbirni upis kao agent, pod pravima naloga servisa (EXECUTE AS LOGIN iz tempdb – baza je compat 80), uz ROLLBACK. Na starom kodu pada
        /// („User does not have ALTER TABLE permission“). Samo uz CIMPROVERA_NT_BAZA=1.</summary>
        [TestMethod, TestCategory("Baza")]
        public void B0_zbirni_upis_pod_pravima_servisa()
        {
            if (Environment.GetEnvironmentVariable("CIMPROVERA_NT_BAZA") != "1") Assert.Inconclusive("Bez CIMPROVERA_NT_BAZA=1 – test sa bazom se ne izvršava.");
            var kon = ProveraFoldera.Konekcija(AgentConfig.Ucitaj());
            if (string.IsNullOrEmpty(kon)) Assert.Inconclusive("nema konekcije");
            var baza = new SqlConnectionStringBuilder(kon).InitialCatalog;
            using (var k = new SqlConnection(new SqlConnectionStringBuilder(kon) { Pooling = false }.ConnectionString))
            {
                k.Open();
                Action<string, SqlTransaction> izvrsi = (sql, tr) => { using (var c = new SqlCommand(sql, k, tr)) c.ExecuteNonQuery(); };
                izvrsi("USE tempdb", null);
                izvrsi("SET ARITHABORT ON", null);
                izvrsi("EXECUTE AS LOGIN = N'KPSRV-NOVI\\svc_cimprovera'", null);
                using (var t = k.BeginTransaction())
                {
                    Func<string, int> id = sql => { using (var c = new SqlCommand(sql, k, t)) return Convert.ToInt32(c.ExecuteScalar()); };
                    try
                    {
                        var p = id("INSERT [" + baza + "].planiranje.tmpNTPosiljka (Kljuc, Izvor) OUTPUT INSERTED.ID VALUES (N'PROVERA|B0-' + CONVERT(nvarchar(36), NEWID()), 'Provera')");
                        var d = id("INSERT [" + baza + "].planiranje.tmpNTDokument (PosiljkaID, Vrsta, ImeFajla, StranaOd, StranaDo, NacinCitanja, Pouzdanost, Izvor) OUTPUT INSERTED.ID VALUES (" + p + ", 'NT', N'b0.pdf', 1, 1, 'TEKST', 0.98, 'Provera')");
                        var s = new DataTable(); s.Columns.Add("NTDokumentID", typeof(int)); s.Columns.Add("RB", typeof(int)); s.Rows.Add(d, 1);
                        NtBaza.UpisiTabelu(k, t, s, "[" + baza + "].planiranje.tmpNTStavka");
                        var r = new DataTable(); r.Columns.Add("PosiljkaID", typeof(int)); r.Columns.Add("RB", typeof(int)); r.Columns.Add("Podatak", typeof(string)); r.Columns.Add("Ocena", typeof(string));
                        r.Rows.Add(p, 1, "proba", "ZELENO");
                        NtBaza.UpisiTabelu(k, t, r, "[" + baza + "].planiranje.tmpNTPoredjenje");
                        Assert.AreEqual(1, id("SELECT COUNT(*) FROM [" + baza + "].planiranje.tmpNTPoredjenje WHERE PosiljkaID = " + p));
                        Assert.AreEqual(1, id("SELECT COUNT(*) FROM [" + baza + "].planiranje.tmpNTStavka WHERE NTDokumentID = " + d));
                    }
                    finally { t.Rollback(); }
                }
            }
        }
    }
}
