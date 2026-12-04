using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Common;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.2.3 (PROMPT_v3.2.3): A – ispravke iz pregleda 51 posla, B – prilozi po poslu u folderu, C – forma tmpJobs (prazno, ručni unos, otvaranje).</summary>
    [TestClass]
    public class V323Tests
    {
        private string koren;

        [TestInitialize]
        public void Pocetak() { koren = Path.Combine(Path.GetTempPath(), "cimprovera-v323-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(koren); }

        [TestCleanup]
        public void Kraj()
        {
            if (!Directory.Exists(koren)) return;
            foreach (var f in Directory.GetFiles(koren, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(koren, true);
        }

        private static byte[] B(string s) => Encoding.UTF8.GetBytes(s);

        // ------------------------------------------------------------------------------------------- A

        [TestMethod]
        public void A1_domaci_samo_kada_su_otpravna_i_uputna_pouzdano_u_Srbiji()
        {
            Assert.AreEqual("DOMACI", PosaoIzDokumenata.DomaciIliSmer(true, true, true, true).vrsta);
            Assert.IsNull(PosaoIzDokumenata.DomaciIliSmer(true, true, false, false).napomena);
            // 1628 „Salz Sare Serbia 3“: otpravna nepročitana, put počinje van Srbije (Stanica1 Vršac gr.) → dolazak
            var (v, n) = PosaoIzDokumenata.DomaciIliSmer(false, true, true, false);
            Assert.AreEqual("DOLAZAK", v);
            StringAssert.Contains(n, "dolazak");
            Assert.AreEqual("ODLAZAK", PosaoIzDokumenata.DomaciIliSmer(true, false, false, true).vrsta);
            Assert.AreEqual("TRANZIT", PosaoIzDokumenata.DomaciIliSmer(false, false, true, true).vrsta);
            // nepouzdana stanica bez dokaza sa puta: domaći ostaje, ali uz INTERNO
            var (v2, n2) = PosaoIzDokumenata.DomaciIliSmer(false, true, false, false);
            Assert.AreEqual("DOMACI", v2);
            Assert.IsNotNull(n2);
        }

        [TestMethod]
        public void A3_broj_ponude_samo_iz_tabele_ponuda()
        {
            var stara = Ponude.Zamena;
            try
            {
                Ponude.Zamena = b => b == 5856 ? new Ponude.Rezultat { Stanje = Ponude.Stanje.Nadjena, Broj = b, PartnerId = 1584, Naziv = "FEREST RAIL SpA" }
                                                : new Ponude.Rezultat { Stanje = Ponude.Stanje.NijeNadjena, Broj = b };
                Assert.AreEqual(Ponude.Stanje.Nadjena, PosaoIzDokumenata.PonudaUTabeli("5856").stanje);
                Assert.AreEqual(Ponude.Stanje.NijeNadjena, PosaoIzDokumenata.PonudaUTabeli("64419").stanje);
                // „42-0003-26“ je broj ugovora PKP-a (r13) – nije ceo broj, nikad ponuda KP
                var (s, z) = PosaoIzDokumenata.PonudaUTabeli("42-0003-26");
                Assert.AreEqual(Ponude.Stanje.NijeNadjena, s);
                StringAssert.Contains(z, "nije broj ponude");
            }
            finally { Ponude.Zamena = stara; }
        }

        [TestMethod]
        public void A4_neverovatna_masa_po_kolima()
        {
            // 1629 Lukavac: tara 61,94 t za 26 praznih kola ≈ 2,4 t po kolima – verovatno 619,4
            StringAssert.Contains(UpisUBazu.NeverovatnaMasa("Tara", 61.94m, 26, true), "10–45 t");
            Assert.IsNull(UpisUBazu.NeverovatnaMasa("Tara", 74.45m, 2, true), "v3.2.6: 2 cisterne TNG po 37 t (posao 1935)");
            Assert.IsNull(UpisUBazu.NeverovatnaMasa("Tara", 619.4m, 26, true));
            Assert.IsNotNull(UpisUBazu.NeverovatnaMasa("Bruto", 1200m, 26, true), "bruto praznih = tara, 46 t po kolima nije verovatno");
            // v3.3.4 (D3, R-L235): granica bruta zavisi od broja osovina – nepoznat broj osovina 135 t po kolima (bilo fiksno 92 t)
            Assert.IsNotNull(UpisUBazu.NeverovatnaMasa("Bruto", 3600m, 26, false), "bruto punih, osovine nepoznate – najviše 135 t po kolima");
            Assert.IsNull(UpisUBazu.NeverovatnaMasa("Bruto", 2600m, 26, false), "100 t po kolima uz nepoznat broj osovina je moguće (6-osovinska kola)");
            Assert.IsNull(UpisUBazu.NeverovatnaMasa("Bruto", 2392m, 26, false));
            Assert.IsNull(UpisUBazu.NeverovatnaMasa("Tara", 61.94m, 0, true), "broj kola nije poznat – nema provere");
            Assert.IsNull(UpisUBazu.NeverovatnaMasa("Neto", 5000m, 26, false), "neto se ovde ne proverava (NesmislenNeto)");
        }

        // ------------------------------------------------------------------------------------------- B

        [TestMethod]
        public void B_isti_naziv_drugi_sadrzaj_dobija_datum_i_vreme_prijema()
        {
            var p = new PriloziPosla(koren);
            var folder = p.FolderPosla(1001);
            var (p1, n1) = p.Smesti(folder, "CIM GK30.pdf", B("prva verzija"), new DateTime(2026, 11, 24, 9, 0, 0));
            var (p2, n2) = p.Smesti(folder, "CIM GK30.pdf", B("druga verzija"), new DateTime(2026, 11, 25, 10, 35, 0));
            Assert.IsTrue(n1 && n2);
            Assert.AreEqual(Path.Combine(koren, "1001", "CIM GK30.pdf"), p1);
            Assert.AreEqual(Path.Combine(koren, "1001", "CIM GK30_2026-11-25_1035.pdf"), p2);
            Assert.AreEqual("prva verzija", File.ReadAllText(p1), "postojeći fajl se ne menja");
            // treći fajl istog imena u istom minutu
            var (p3, _) = p.Smesti(folder, "CIM GK30.pdf", B("treća"), new DateTime(2026, 11, 25, 10, 35, 0));
            Assert.AreEqual(Path.Combine(koren, "1001", "CIM GK30_2026-11-25_1035_2.pdf"), p3);
        }

        [TestMethod]
        public void B_isti_hes_se_ne_snima_dvaput_ni_pod_drugim_imenom()
        {
            var p = new PriloziPosla(koren);
            var folder = p.FolderPosla(1001);
            var (p1, n1) = p.Smesti(folder, "spisak.xlsx", B("isti sadržaj"), DateTime.Now);
            var (p2, n2) = p.Smesti(folder, "spisak.xlsx", B("isti sadržaj"), DateTime.Now);
            var (p3, n3) = p.Smesti(folder, "Kopija spiska.xlsx", B("isti sadržaj"), DateTime.Now);
            Assert.IsTrue(n1); Assert.IsFalse(n2); Assert.IsFalse(n3);
            Assert.AreEqual(p1, p2); Assert.AreEqual(p1, p3);
            Assert.AreEqual(1, Directory.GetFiles(folder).Length);
            // i nova instanca (novi proces) prepoznaje isti heš u postojećem folderu
            var (p4, n4) = new PriloziPosla(koren).Smesti(folder, "treće ime.xlsx", B("isti sadržaj"), DateTime.Now);
            Assert.IsFalse(n4); Assert.AreEqual(p1, p4);
        }

        [TestMethod]
        public void B_spajanje_poslova_prebacuje_priloge_i_ostavlja_belesku()
        {
            var p = new PriloziPosla(koren);
            var (stari, _) = p.Smesti(p.FolderPosla(1636), "Bor Teretna-Zabrze CUV.pdf", B("cuv"), new DateTime(2026, 11, 20, 8, 0, 0));
            var (isti, _) = p.Smesti(p.FolderPosla(1657), "CIM Zabrze.pdf", B("cim"), new DateTime(2026, 11, 21, 8, 0, 0));
            var novi = p.Prebaci(stari, 1657, new DateTime(2026, 11, 20, 8, 0, 0));
            Assert.AreEqual(Path.Combine(koren, "1657", "Bor Teretna-Zabrze CUV.pdf"), novi);
            Assert.IsFalse(File.Exists(stari), "prilog je prebačen, ne kopiran");
            Assert.IsTrue(File.Exists(isti));
            var beleska = Path.Combine(koren, "1636", "PREBACENO_U_1657.txt");
            Assert.IsTrue(File.Exists(beleska));
            StringAssert.Contains(File.ReadAllText(beleska), "Bor Teretna-Zabrze CUV.pdf");
            // iz _bez_posla (spisak pre tovarnog lista) – bez beleške
            var (cekao, _) = p.Smesti(p.FolderPosla(null), "spisak.pdf", B("spisak"), DateTime.Now);
            p.Prebaci(cekao, 1657, DateTime.Now);
            Assert.IsFalse(File.Exists(Path.Combine(koren, PriloziPosla.BezPosla, "PREBACENO_U_1657.txt")));
            Assert.IsTrue(File.Exists(Path.Combine(koren, "1657", "spisak.pdf")));
        }

        [TestMethod]
        public void B_prebacivanje_iz_bez_posla_vraca_originalno_ime()
        {
            // Zmajevo 3.2.3: u _bez_posla je već bio drugi „K200.pdf“, pa je ovaj dobio vreme u imenu; u folderu posla dobija originalno ime
            var p = new PriloziPosla(koren);
            var bez = p.FolderPosla(null);
            p.Smesti(bez, "K200.pdf", B("drugi mail"), new DateTime(2026, 11, 15, 9, 0, 0));
            var (cekao, _) = p.Smesti(bez, "K200.pdf", B("Zmajevo"), new DateTime(2026, 11, 16, 16, 38, 0));
            Assert.AreEqual("K200_2026-11-16_1638.pdf", Path.GetFileName(cekao));
            var novi = p.Prebaci(cekao, 1710, new DateTime(2026, 11, 16, 16, 38, 0), "K200.pdf");
            Assert.AreEqual(Path.Combine(koren, "1710", "K200.pdf"), novi);
        }

        [TestMethod]
        public void B_nazivi_i_vrste_priloga()
        {
            Assert.AreEqual("CIM_GK30_1_.pdf", PriloziPosla.BezbednoIme("CIM:GK30*1?.pdf"));
            Assert.AreEqual("T1.pdf", PriloziPosla.BezbednoIme("Dokumentacija.zip/T1.pdf"));
            Assert.IsTrue(PriloziPosla.JeDokument("sken.JPG"));
            Assert.IsTrue(PriloziPosla.JeDokument("spisak.xlsx"));
            Assert.IsTrue(PriloziPosla.JeDokument("CIM.docx"));
            Assert.IsFalse(PriloziPosla.JeDokument("poruka.eml"));
            Assert.IsFalse(PriloziPosla.JeDokument("podaci.xml"));
            Assert.AreEqual("CIM GK30_2026-11-25_1035.pdf", PriloziPosla.ImeSaVremenom("CIM GK30.pdf", new DateTime(2026, 11, 25, 10, 35, 59)));
        }

        // ------------------------------------------------------------------------------------------- C

        [TestMethod]
        public void C_prazna_polja_ostaju_prazna()
        {
            Assert.AreEqual("", TmpJobsForma.Prikaz(null));
            Assert.AreEqual("", TmpJobsForma.Prikaz(DBNull.Value));
            Assert.AreEqual("", TmpJobsForma.DaNe(DBNull.Value), "nepročitan KP / greške nisu „ne“");
            Assert.AreEqual("ne", TmpJobsForma.DaNe(false));
            Assert.AreEqual("da", TmpJobsForma.DaNe(true));
            Assert.IsNull(TmpJobsForma.Normalizuj("  "));
            Assert.IsTrue(TmpJobsForma.ProbajBroj("", CultureInfo.GetCultureInfo("sr-Latn-RS"), out var v) && v == null, "prazno polje je NULL, ne 0");
        }

        [TestMethod]
        public void C_rucni_unos_poredjenje_i_brojevi()
        {
            Assert.IsFalse(TmpJobsForma.Promenjeno(5m, 5.000m));
            Assert.IsFalse(TmpJobsForma.Promenjeno(DBNull.Value, null));
            Assert.IsFalse(TmpJobsForma.Promenjeno(null, ""));
            Assert.IsTrue(TmpJobsForma.Promenjeno(null, 3212));
            Assert.IsTrue(TmpJobsForma.Promenjeno(595.6m, 595.61m));
            var sr = CultureInfo.GetCultureInfo("sr-Latn-RS");
            Assert.IsTrue(TmpJobsForma.ProbajBroj("1.234,5", sr, out var a) && a == 1234.5m);
            Assert.IsTrue(TmpJobsForma.ProbajBroj("595,6", sr, out var b) && b == 595.6m);
            Assert.IsFalse(TmpJobsForma.ProbajBroj("abc", sr, out _));
        }

        [TestMethod]
        public void C_rucni_unos_se_ne_prepisuje()
        {
            var (rucne, ostale) = UpisUBazu.RazdvojiRucne(new[] { "PlatilacID", "Tara2", "Stanica3ID" }, new[] { "tara2", "PlatilacID" });
            CollectionAssert.AreEquivalent(new[] { "PlatilacID", "Tara2" }, rucne);
            CollectionAssert.AreEqual(new[] { "Stanica3ID" }, ostale, "agent menja samo polja koja korisnik nije ručno uneo");
            var (r2, o2) = UpisUBazu.RazdvojiRucne(new[] { "Neto1" }, null);
            Assert.AreEqual(0, r2.Count); CollectionAssert.AreEqual(new[] { "Neto1" }, o2);
        }

        [TestMethod]
        public void C_otvaranje_dokumenta_jasna_poruka()
        {
            StringAssert.Contains(TmpJobsForma.ProveriDokument(null), "nema sačuvan fajl");
            StringAssert.Contains(TmpJobsForma.ProveriDokument(@"\\192.168.1.6\ai\Agent CIM\1\x.pdf", _ => false), "nije dostupan");
            StringAssert.Contains(TmpJobsForma.ProveriDokument(@"\\x\y.pdf", _ => throw new UnauthorizedAccessException("pristup odbijen")), "pristup odbijen");
            Assert.IsNull(TmpJobsForma.ProveriDokument(@"C:\a.pdf", _ => true));
        }
    }
}
