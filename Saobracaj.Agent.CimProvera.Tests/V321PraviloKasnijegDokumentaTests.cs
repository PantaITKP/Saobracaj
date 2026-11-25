using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.2.1 (ODLUKE 17.10) – opšte pravilo kasnijeg dokumenta, za obe grupe: kasniji dokument popunjava prazno, menja samo kao nova verzija
    /// istog dokumenta iste grupe, ne dira polja druge grupe, ne briše popunjeno; KP „da“ ostaje. Zadržane razlike idu u INTERNO.
    /// </summary>
    [TestClass]
    public class V321PraviloKasnijegDokumentaTests
    {
        private static Dictionary<string, object> Posao() => new Dictionary<string, object>
        {
            ["OtpravnaID"] = 100, ["UputnaID"] = 200, ["Stanica1ID"] = 11, ["Stanica2ID"] = 22, ["Stanica3ID"] = 33,
            ["PlatilacID"] = 5, ["Referenca"] = "HER-SAD81", ["KPTovarniList"] = true,
            ["BrojKola1"] = 20, ["Neto1"] = 967.05m, ["Tara1"] = 450.5m, ["Bruto1"] = 1417.55m, ["NHM1"] = 7,
            ["BrojKola2"] = 17, ["Neto2"] = 502.189m, ["Tara2"] = 595.6m, ["Bruto2"] = 1097.789m, ["NHM2"] = 8,
        };

        private static List<string> Primeni(Dictionary<string, object> stari, Dictionary<string, object> novi, UpisUBazu.IzvorUpisa izvor,
            out List<(string kolona, object staro, object novo)> razlike, System.Func<string, int?> pouzdanost = null)
        {
            razlike = new List<(string, object, object)>();
            var promene = UpisUBazu.Uporedi(stari, novi, novi.Keys);
            return UpisUBazu.PraviloKasnijegDokumenta(stari, novi, promene, izvor, pouzdanost, razlike);
        }

        [DataTestMethod]
        [DataRow(1)]
        [DataRow(2)]
        public void Upis_jedne_grupe_ne_dira_kola_ni_mase_druge_grupe(int grupa)
        {
            var druga = 3 - grupa;
            var novi = new Dictionary<string, object>
            {
                ["BrojKola" + grupa] = 25, ["Neto" + grupa] = 1000m,          // svoja grupa: zbir se ponovo računa
                ["BrojKola" + druga] = 99, ["Neto" + druga] = 1m, ["Tara" + druga] = null, ["Bruto" + druga] = null,
            };
            var upisi = Primeni(Posao(), novi, new UpisUBazu.IzvorUpisa { Dokument = "list", Grupe = { grupa }, ObeGrupe = true }, out var razlike);
            CollectionAssert.AreEquivalent(new[] { "BrojKola" + grupa, "Neto" + grupa }, upisi);
            CollectionAssert.AreEquivalent(new[] { "BrojKola" + druga, "Neto" + druga }, razlike.Select(x => x.kolona).ToList(), "različite vrednosti druge grupe → INTERNO");
        }

        [DataTestMethod]
        [DataRow(1)]
        [DataRow(2)]
        public void Popunjena_vrednost_se_nikad_ne_brise(int grupa)
        {
            var novi = new Dictionary<string, object> { ["Tara" + grupa] = null, ["Bruto" + grupa] = null, ["Neto" + grupa] = 900m, ["Stanica3ID"] = null };
            var upisi = Primeni(Posao(), novi, new UpisUBazu.IzvorUpisa { Grupe = { grupa }, NovaVerzija = { grupa } }, out var razlike);
            CollectionAssert.AreEquivalent(new[] { "Neto" + grupa }, upisi, "nova verzija sme da zameni neto, ali ne da obriše taru, bruto ni Stanica3");
            CollectionAssert.AreEquivalent(new[] { "Tara" + grupa, "Bruto" + grupa, "Stanica3ID" }, razlike.Select(x => x.kolona).ToList());
            Assert.IsTrue(razlike.All(x => x.novo == null));
        }

        [DataTestMethod]
        [DataRow(1)]
        [DataRow(2)]
        public void Prazno_polje_popunjava_svaki_dokument_svoje_grupe(int grupa)
        {
            var stari = Posao(); stari["Tara" + grupa] = null; stari["Stanica3ID"] = null; stari["BrojPonude"] = null;
            var novi = new Dictionary<string, object> { ["Tara" + grupa] = 595.6m, ["Stanica3ID"] = 44, ["BrojPonude"] = "P-1" };
            var upisi = Primeni(stari, novi, new UpisUBazu.IzvorUpisa { Grupe = { grupa } }, out var razlike);
            CollectionAssert.AreEquivalent(new[] { "Tara" + grupa, "Stanica3ID", "BrojPonude" }, upisi);
            Assert.AreEqual(0, razlike.Count);
        }

        [DataTestMethod]
        [DataRow(1)]
        [DataRow(2)]
        public void Drugi_dokument_iste_grupe_ne_menja_zaglavlje_nova_verzija_istog_menja(int grupa)
        {
            var novi = new Dictionary<string, object> { ["PlatilacID"] = 6, ["Referenca"] = "HER-SAD82", ["Stanica2ID"] = 23 };
            var upisi = Primeni(Posao(), novi, new UpisUBazu.IzvorUpisa { Grupe = { grupa } }, out var razlike);
            Assert.AreEqual(0, upisi.Count, "drugi dokument iste grupe: postojeće ostaje");
            Assert.AreEqual(3, razlike.Count);

            upisi = Primeni(Posao(), novi, new UpisUBazu.IzvorUpisa { Grupe = { grupa }, NovaVerzija = { grupa } }, out razlike);
            CollectionAssert.AreEquivalent(new[] { "PlatilacID", "Referenca", "Stanica2ID" }, upisi, "nova verzija istog dokumenta iste grupe sme da zameni");
            Assert.AreEqual(0, razlike.Count);
        }

        [DataTestMethod]
        [DataRow(1)]
        [DataRow(2)]
        public void Kolone_zaglavlja_druge_grupe_kada_posao_ima_obe_grupe(int grupa)
        {
            // grupa 1: Otpravna, Stanica1, PreuzimaOd; grupa 2: Uputna, Stanica3, PredajeOperateru (Zmajevo: CIM grupe 1 brisao je Stanica3 spiska grupe 2)
            var novi = new Dictionary<string, object> { ["OtpravnaID"] = 101, ["Stanica1ID"] = 12, ["UputnaID"] = 201, ["Stanica3ID"] = null };
            var upisi = Primeni(Posao(), novi, new UpisUBazu.IzvorUpisa { Grupe = { grupa }, NovaVerzija = { grupa }, ObeGrupe = true }, out var razlike);
            var svoje = grupa == 1 ? new[] { "OtpravnaID", "Stanica1ID" } : new[] { "UputnaID" };
            CollectionAssert.AreEquivalent(svoje, upisi);
            Assert.IsFalse(upisi.Contains("Stanica3ID"), "Stanica3 se ne briše");
        }

        [DataTestMethod]
        [DataRow(1)]
        [DataRow(2)]
        public void Grupa_koja_stize_prvi_put_preuzima_svoje_kolone_zaglavlja(int grupa)
        {
            var novi = new Dictionary<string, object> { ["OtpravnaID"] = 101, ["UputnaID"] = 201 };
            var upisi = Primeni(Posao(), novi, new UpisUBazu.IzvorUpisa { Grupe = { grupa }, Preuzima = { grupa }, ObeGrupe = true }, out var razlike);
            CollectionAssert.AreEquivalent(new[] { grupa == 1 ? "OtpravnaID" : "UputnaID" }, upisi);
            CollectionAssert.AreEquivalent(new[] { grupa == 1 ? "UputnaID" : "OtpravnaID" }, razlike.Select(x => x.kolona).ToList());
        }

        [DataTestMethod]
        [DataRow(1)]
        [DataRow(2)]
        public void KP_da_ostaje_ne_u_da_sme(int grupa)
        {
            var upisi = Primeni(Posao(), new Dictionary<string, object> { ["KPTovarniList"] = false },
                new UpisUBazu.IzvorUpisa { Grupe = { grupa }, NovaVerzija = { grupa } }, out var razlike);
            Assert.AreEqual(0, upisi.Count, "„da“ ostaje i za novu verziju");
            Assert.AreEqual("KPTovarniList", razlike.Single().kolona);

            var stari = Posao(); stari["KPTovarniList"] = false;
            upisi = Primeni(stari, new Dictionary<string, object> { ["KPTovarniList"] = true }, new UpisUBazu.IzvorUpisa { Grupe = { grupa } }, out razlike);
            CollectionAssert.AreEqual(new[] { "KPTovarniList" }, upisi, "bar jedan KP list → „da“");
        }

        [TestMethod]
        public void Bez_izvora_samo_popunjavanje_a_pretpostavka_se_zamenjuje_procitanim()
        {
            var stari = Posao(); stari["PreuzimaOdID"] = null;
            var novi = new Dictionary<string, object> { ["PreuzimaOdID"] = 9, ["Stanica1ID"] = 13, ["Stanica3ID"] = 34 };
            var upisi = Primeni(stari, novi, null, out var razlike, k => k == "Stanica1ID" ? 60 : 90);
            CollectionAssert.AreEquivalent(new[] { "PreuzimaOdID", "Stanica1ID" }, upisi, "prazno se popunjava; pretpostavljen prelaz (pouzdanost ≤ 60) menja pročitani");
            Assert.AreEqual("Stanica3ID", razlike.Single().kolona);
        }

        [TestMethod]
        public void V322_model_grupa_prazna_polja_po_vrsti()
        {
            CollectionAssert.AreEqual(new[] { "Stanica3ID" }, UpisUBazu.PraznaPoModelu("DOLAZAK"));
            CollectionAssert.AreEqual(new[] { "Stanica1ID" }, UpisUBazu.PraznaPoModelu("ODLAZAK"));
            var g2 = UpisUBazu.PraznaPoModelu("TRANZIT");
            Assert.IsTrue(g2.All(k => k.EndsWith("2")) && g2.Contains("Neto2") && g2.Contains("BrojKola2") && g2.Contains("Tara2"));
            CollectionAssert.AreEquivalent(g2, UpisUBazu.PraznaPoModelu("DOMACI"));
            Assert.AreEqual(0, UpisUBazu.PraznaPoModelu("").Length);
        }

        [DataTestMethod]
        [DataRow(1)]
        [DataRow(2)]
        public void V322_nova_verzija_istog_dokumenta_prazni_polje_po_modelu_nove_vrste(int grupa)
        {
            // 1585 Bratislava → Prahovo: domaći (Stanica3 Prahovo) → dolazak; Isprazni sadrži samo polja koja je upisala ranija verzija istog lista
            var ispraznjeno = new List<(string kolona, object staro)>();
            var razlike = new List<(string, object, object)>();
            var novi = new Dictionary<string, object> { ["Stanica3ID"] = null, ["Tara" + grupa] = null };
            var izvor = new UpisUBazu.IzvorUpisa { Grupe = { grupa }, NovaVerzija = { grupa } };
            izvor.Isprazni["Stanica3ID"] = "vrsta promenjena (domaci → dolazak)";
            var upisi = UpisUBazu.PraviloKasnijegDokumenta(Posao(), novi, novi.Keys, izvor, null, razlike, ispraznjeno);
            CollectionAssert.AreEqual(new[] { "Stanica3ID" }, upisi);
            Assert.AreEqual(33, ispraznjeno.Single().staro);
            Assert.AreEqual("Tara" + grupa, razlike.Single().Item1, "polje koje nije u Isprazni se ne briše");
        }

        [TestMethod]
        public void V322_tranzit_prazni_polja_grupe_2_samo_kada_ih_je_upisala_ranija_verzija()
        {
            var novi = new Dictionary<string, object> { ["BrojKola2"] = null, ["Neto2"] = null, ["Tara2"] = null };
            var izvor = new UpisUBazu.IzvorUpisa { Grupe = { 1 }, NovaVerzija = { 1 }, ObeGrupe = true };
            izvor.Isprazni["BrojKola2"] = izvor.Isprazni["Neto2"] = "vrsta promenjena (odlazak → tranzit)";   // Tara2 je upisao spisak druge grupe
            var ispraznjeno = new List<(string kolona, object staro)>();
            var razlike = new List<(string, object, object)>();
            var upisi = UpisUBazu.PraviloKasnijegDokumenta(Posao(), novi, novi.Keys, izvor, null, razlike, ispraznjeno);
            CollectionAssert.AreEquivalent(new[] { "BrojKola2", "Neto2" }, upisi);
            Assert.IsFalse(upisi.Contains("Tara2"), "upisano drugom grupom / spiskom ostaje");
        }

        [DataTestMethod]
        [DataRow(1)]
        [DataRow(2)]
        public void V322_cit7_menja_samo_izricito_navedeno_i_ne_brise(int grupa)
        {
            var novi = new Dictionary<string, object> { ["UputnaID"] = 201, ["Neto" + grupa] = 800m, ["Stanica3ID"] = null, ["PlatilacID"] = 6 };
            var izvor = new UpisUBazu.IzvorUpisa { Dokument = "CIT 7", SamoKolone = new HashSet<string> { "UputnaID", "Neto" + grupa } };
            var razlike = new List<(string, object, object)>();
            var upisi = UpisUBazu.PraviloKasnijegDokumenta(Posao(), novi, UpisUBazu.Uporedi(Posao(), novi, novi.Keys), izvor, null, razlike);
            CollectionAssert.AreEquivalent(new[] { "UputnaID", "Neto" + grupa }, upisi);
            CollectionAssert.AreEquivalent(new[] { "Stanica3ID", "PlatilacID" }, razlike.Select(x => x.Item1).ToList(), "nenavedeno se ne menja i ne briše");
        }

        [TestMethod]
        public void Izvedene_kolone_i_neto_nula_praznih_kola()
        {
            var stari = Posao(); stari["VrstaPosla"] = "NEPOTPUN"; stari["Neto2"] = 0m;
            var novi = new Dictionary<string, object> { ["VrstaPosla"] = "CIM-CUV", ["Neto2"] = null };
            var upisi = Primeni(stari, novi, new UpisUBazu.IzvorUpisa { Grupe = { 2 } }, out var razlike);
            CollectionAssert.AreEqual(new[] { "VrstaPosla" }, upisi, "vrsta posla je izvedena iz obe grupe");
            Assert.AreEqual("Neto2", razlike.Single().kolona, "neto 0 praznih kola je popunjena vrednost – ne briše se");
        }
    }
}
