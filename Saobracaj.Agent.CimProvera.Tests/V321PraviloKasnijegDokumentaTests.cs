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
