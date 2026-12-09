using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.3.8: noćna provera = upis pri obradi (A), početna teretnica iz r18/r21 (B1), partner po najbližem nazivu (B2), nalazi 8.–9.12. (C) i analiza 9.12. (W).
    /// </summary>
    [TestClass]
    public partial class V338Tests
    {
        private static string Kod(params string[] put) => File.ReadAllText(Path.Combine(new[] { V336Tests.Repo() }.Concat(put).ToArray()));

        // ------------------------------------------------------------------------------------------- A) noćna provera parova

        [TestMethod]
        public void A1_3710_posle_1794_dolazak_posle_odlaska_nema_spajanja()
        {
            // 3710 (HER-SAD 91, dolazak 8.12.) i 1794 (SAD-HER 83, odlazak 26.11.) – 16/18 istih kola; zapis TL odlaska nema datum → datum prijema teretnice
            var k = V337Tests.Kola("3580495", 18);
            var datumOdl = UpisUBazu.DatumGrupe(2, new DateTime[0], new[] { new DateTime(2026, 11, 26, 12, 8, 50) });
            Assert.AreEqual(new DateTime(2026, 11, 26), datumOdl);
            var dol = new StranaPara { Grupa = 1, Kola = k.Take(16).Concat(V337Tests.Kola("3180495", 2)).ToList(), Datum = new DateTime(2026, 12, 8) };
            var odl = new StranaPara { Grupa = 2, Kola = k, Datum = datumOdl };
            var oc = UpisUBazu.OceniPar(dol, odl);
            Assert.IsTrue(oc.Sukobi.Any(s => s.Contains("posle odlaska")), string.Join("; ", oc.Sukobi));
        }

        [TestMethod]
        public void A1_2023_3495_isti_kola_bez_evidencije_spajanje_3481_nije_evidencija()
        {
            // 2023 (dolazak 28.11.–3.12., 20 kola) + 3495 (odlazak 5.12., 18 kola, 17 istih); 3481 (HER-SAD 89, teretnice 5.12. i 7.12.) nema nijedna ista kola
            var k2023 = V337Tests.Kola("3380495", 20);
            var k3495 = k2023.Take(17).Concat(V337Tests.Kola("3780495", 1)).ToList();
            var dol = new StranaPara { Grupa = 1, Kola = k2023, Datum = new DateTime(2026, 11, 28) };
            var odl = new StranaPara { Grupa = 2, Kola = k3495, Datum = new DateTime(2026, 12, 5) };
            var oc = UpisUBazu.OceniPar(dol, odl);
            Assert.AreEqual(0, oc.Sukobi.Count, string.Join("; ", oc.Sukobi));
            Assert.IsTrue(oc.Spoji && oc.Jak);
            var kola = new HashSet<string>(k2023.Intersect(k3495));
            var t3481 = new[] { (3481, 1, new DateTime(2026, 12, 4), V337Tests.Kola("3180496", 19)) };
            Assert.IsNull(UpisUBazu.EvidencijaIzTeretnica(new DateTime(2026, 11, 28), new DateTime(2026, 12, 5), kola, t3481), "posao bez zajedničkih kola nije evidencija");
            // a teretnica drugog posla sa istim kolima između dolaska i odlaska jeste evidencija (dva posla)
            var tIsta = new[] { (9999, 2, new DateTime(2026, 12, 1), kola.ToList()) };
            StringAssert.Contains(UpisUBazu.EvidencijaIzTeretnica(new DateTime(2026, 11, 28), new DateTime(2026, 12, 5), kola, tIsta), "izašla");
        }

        [TestMethod]
        public void A1_datum_grupe_dokument_pa_prijem_bez_oba_null()
        {
            Assert.AreEqual(new DateTime(2026, 12, 3), UpisUBazu.DatumGrupe(1, new[] { new DateTime(2026, 12, 1), new DateTime(2026, 12, 3) }, new[] { new DateTime(2026, 12, 9) }));
            Assert.AreEqual(new DateTime(2026, 12, 1), UpisUBazu.DatumGrupe(2, new[] { new DateTime(2026, 12, 1), new DateTime(2026, 12, 3) }, null));
            Assert.AreEqual(new DateTime(2026, 12, 9), UpisUBazu.DatumGrupe(1, null, new[] { new DateTime(2026, 12, 9, 17, 0, 0), new DateTime(2026, 12, 2) }));
            Assert.IsNull(UpisUBazu.DatumGrupe(1, null, null));
        }

        [TestMethod]
        public void A1_satl_ista_kola_u_drugom_obrtu_nocna_ne_spaja()
        {
            var k = V337Tests.Kola("3380496", 20);
            StringAssert.Contains(UpisUBazu.SatlIstaKola(new HashSet<string>(k), new[] { (4000, k.Take(19).ToList()) }), "šatl");
            Assert.IsNull(UpisUBazu.SatlIstaKola(new HashSet<string>(k), new[] { (4000, V337Tests.Kola("3180497", 20)) }));
        }

        [TestMethod]
        public void A1_A2_ista_odluka_u_oba_prolaza_kod()
        {
            // upis pri obradi (ParGrupa) koristi isti datum (dokument, pa prijem maila) i istu evidenciju izlaska kao posle upisa / noćna provera
            var upis = Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "UpisVoza.cs");
            StringAssert.Contains(upis, "Datum = datum0,");
            StringAssert.Contains(upis, "EvidencijaIzlaska(smer == 1 ? sam : pk0, smer == 1 ? pk0 : sam)");
            var par = Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "ParoviPoslova.cs");
            StringAssert.Contains(par, "datum dolaska ili odlaska nije poznat – hronologija se ne može proveriti");
            StringAssert.Contains(par, "noćna provera i upis se ne slažu: ");
        }

        [TestMethod]
        public void A3_Q1_spisak_bez_mase_robe_ne_menja_neto_UID_2791()
        {
            // UID 2776 upisao Neto1 624,392 (masa robe, poreklo „… (v3.3.6 Q1)“); UID 2791 spisak „Copy of Shipment Novi Sad (006) HER-SAD 91.xlsx“ bez mase robe
            Assert.IsTrue(UpisVoza_ZadrziMasuRobe(null, "Masa robe (Netto TJ) – zbir 18 TJ (v3.3.6 Q1)"));
            Assert.IsFalse(UpisVoza_ZadrziMasuRobe(624392, "Masa robe (Netto TJ) – zbir 18 TJ (v3.3.6 Q1)"), "spisak sa masom robe sme da menja");
            Assert.IsFalse(UpisVoza_ZadrziMasuRobe(null, "r25 tovarnog lista"), "neto koji nije masa robe – važi CIT 23");
            // stvarni zapis porekla 3710 (tmpJobsPolje, može biti odsečen pre „(v3.3.6 Q1)“)
            Assert.IsTrue(UpisVoza_ZadrziMasuRobe(null, "spisak kola: 18 kola; neto 624,392 t, tara 867,722 t, bruto 1.492,114 t [Masa robe (Netto tovarnih jedinica): 624,392 t – neto posla je masa robe; neto spiska 858,614 t uključuje taru tovarnih jedinic"));
        }

        private static bool UpisVoza_ZadrziMasuRobe(double? kg, string poreklo) => UpisUBazu.ZadrziMasuRobe(kg, poreklo);

        [TestMethod]
        public void A4_komanda_nocna_provera_suvo_ne_salje_i_radi_rollback()
        {
            var prog = Kod("Saobracaj.Agent.CimProvera", "Program.cs");
            StringAssert.Contains(prog, "a[0] == \"--nocna-provera-suvo\"");
            StringAssert.Contains(prog, "ProveriSveParove(true)");
            StringAssert.Contains(Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "ParoviPoslova.cs"), "if (suvo) tx.Rollback(); else tx.Commit();");
        }

        [TestMethod]
        public void A5_nocna_detalji_ceo_tekst_bez_odsecanja()
        {
            var rad = Kod("Saobracaj.Agent.CimProvera", "AgentRad.cs");
            StringAssert.Contains(rad, "iu.SpajanjaParova.Select(x => \"SPOJENO \" + x).Concat(iu.Interno).Distinct()");
            Assert.IsFalse(Kod("Saobracaj.Agent.CimProvera.Jezgro", "DnevniSazetak.cs").Contains("detalji.Take(40)"));
        }

        [TestMethod]
        public void A6_prilozi_samo_poslova_koje_mail_menja()
        {
            var ishod = new IshodUpisa();
            ishod.SpajanjaParova.Add("2023 ← 3495 (grupa 2): 17/18 kola");
            ishod.Poslovi.Add(new Dictionary<string, object> { ["ID"] = 3710 });
            var h = UpisUBazu.PosloviKojeMailMenja(new[] { 1794 }, ishod);
            CollectionAssert.AreEquivalent(new[] { 1794, 2023, 3495, 3710 }, h.ToArray());
        }
    }
}
