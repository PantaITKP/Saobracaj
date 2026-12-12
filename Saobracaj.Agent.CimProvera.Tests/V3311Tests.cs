using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.11: K1 (#154 razmak tranzita), X1 (#151, #152), X2–X6, A5/A8, V, T (pragovi sigurnosti), R2 (PROMPT_v3.3.11.md).</summary>
    [TestClass]
    public partial class V3311Tests
    {
        // ------------------------------------------------------------------------------------------- K1 / #154 – razmak tranzita

        [TestMethod]
        public void K1_2450_2451_razmak_418_dana_isti_mail_samo_predlog()
        {
            // 2450 (Vt 0033, dok. 08.10.2025) i 2451 (Vt 0072, dok. 30.11.2026) – oba iz istog maila 30.11.2026 (test starih primera, UID ~1698)
            var prim = new DateTime(2026, 11, 30, 10, 15, 0);
            var o = UpisUBazu.OdlukaTranzita(2450, prim, new DateTime(2025, 10, 8), 2451, prim, new DateTime(2026, 11, 30), null, null);
            Assert.IsFalse(o.spoji, "razmak 418 dana > 60 – samo predlog (odluka 12.12. 11:12)");
            Assert.AreEqual(2450, o.prvi); Assert.AreEqual(2451, o.povratak);
            StringAssert.Contains(o.razlog, "418 dana");
            StringAssert.Contains(o.razlog, "60");
            StringAssert.Contains(o.napomena, "razmak 418 dana");
            StringAssert.Contains(o.napomena, "datumu dokumenta");
        }

        [TestMethod]
        public void K1_1866_3473_razmak_6_dana_spaja_uz_napomenu()
        {
            var o = UpisUBazu.OdlukaTranzita(1866, new DateTime(2026, 11, 27, 9, 0, 0), new DateTime(2026, 11, 27), 3473, new DateTime(2026, 12, 3, 14, 0, 0), new DateTime(2026, 12, 3), null, null);
            Assert.IsTrue(o.spoji); Assert.AreEqual(1866, o.prvi); Assert.AreEqual(3473, o.povratak);
            StringAssert.Contains(o.napomena, "razmak 6 dana – proveriti");
            StringAssert.Contains(o.napomena, "prijem");
        }

        [TestMethod]
        public void K1_granica_60_dana_iz_konfiguracije()
        {
            var a = new DateTime(2026, 9, 1); var b60 = a.AddDays(60); var b61 = a.AddDays(61);
            Assert.IsTrue(UpisUBazu.OdlukaTranzita(1, a, a, 2, b60, b60, null, null).spoji, "60 dana – spaja");
            Assert.IsFalse(UpisUBazu.OdlukaTranzita(1, a, a, 2, b61, b61, null, null).spoji, "61 dan – predlog");
            var staro = PragoviSigurnosti.MaxRazmakTranzitaDana;
            try
            {
                PragoviSigurnosti.Ucitaj(new System.Collections.Specialized.NameValueCollection { { "MaxRazmakTranzitaDana", "90" } });
                Assert.AreEqual(90, PragoviSigurnosti.MaxRazmakTranzitaDana);
                Assert.IsTrue(UpisUBazu.OdlukaTranzita(1, a, a, 2, b61, b61, null, null).spoji, "granica iz konfiguracije");
            }
            finally { PragoviSigurnosti.MaxRazmakTranzitaDana = staro; }
        }

        [TestMethod]
        public void K1_prijem_i_datum_dokumenta_se_ne_slazu_predlog()
        {
            // posao 1 primljen ranije, ali njegov list je kasniji od lista posla 2 – redosled nije siguran
            var o = UpisUBazu.OdlukaTranzita(1, new DateTime(2026, 12, 1), new DateTime(2026, 12, 5), 2, new DateTime(2026, 12, 4), new DateTime(2026, 11, 28), null, null);
            Assert.IsFalse(o.spoji);
            StringAssert.Contains(o.razlog, "ne slaže");
        }

        // ------------------------------------------------------------------------------------------- X1 / #151 / #152 – 4812 Lukavac#3 → Chop

        [TestMethod]
        public void X1_3180_SKM_procitan_kao_CUV_sa_robom_2836_nije_prazan()
        {
            // SKM str. 2 (UID 3180): obrazac nesigurno CUV, r21 „13 … kola tovarene sa kalcinirana soda NHM 2836“, r25 neto 688.875 kg
            var r21 = "13 kola tovarene sa kalcinirana soda NHM 2836";
            var o = PosaoIzDokumenata.PraznaKolaLista("CUV", "2836", 688875, 13, r21);
            Assert.IsFalse(o.prazna, "roba NHM 2836 i neto 688,875 t – kola nisu prazna (#151)");
            StringAssert.Contains(o.interno, "CUV");
            // samo neto (bez NHM) – takođe nisu prazna
            Assert.IsFalse(PosaoIzDokumenata.PraznaKolaLista("CUV", "", 688875, 13, "").prazna);
            // NHM 9922 – prazna; CUV bez robe i bez neta – prazna (dosadašnje ponašanje)
            Assert.IsTrue(PosaoIzDokumenata.PraznaKolaLista("CIM", "9922", null, 13, "").prazna);
            Assert.IsTrue(PosaoIzDokumenata.PraznaKolaLista("CUV", "", null, 20, "20 empty wagons").prazna);
            // Lukavac02: CUV sa OCR „neto 4,945 t“ za 26 kola (< 1 t po kolima) – neto nije smislen, kola su prazna
            Assert.IsTrue(PosaoIzDokumenata.PraznaKolaLista("CUV", "", 4945, 26, "").prazna);
            // CIM bez NHM 9922: r21 izričito „prazna“ (višejezično) – prazna; CIM sa robom – nisu
            Assert.IsTrue(PosaoIzDokumenata.PraznaKolaLista("CIM", "", null, 5, "5 leere Wagen").prazna);
            Assert.IsTrue(PosaoIzDokumenata.PraznaKolaLista("CIM", "", null, 5, "5 порожних вагонів").prazna);
            Assert.IsFalse(PosaoIzDokumenata.PraznaKolaLista("CIM", "2836", null, 5, "").prazna);
        }

        [TestMethod]
        public void X1_broj_kola_prema_zbiru_listova_voza_dva_lista_po_13()
        {
            // #152: dva lista istog voza po 13 kola, spisak 26 – nema upozorenja; jedan list 13, spisak 26 – upozorenje
            Assert.IsNull(UpisUBazu.NapomenaBrojaKola(new[] { 13, 13 }, 26));
            StringAssert.Contains(UpisUBazu.NapomenaBrojaKola(new[] { 13 }, 26), "(13)");
            StringAssert.Contains(UpisUBazu.NapomenaBrojaKola(new[] { 13, 13 }, 25), "zbir 2 lista");
            Assert.IsNull(UpisUBazu.NapomenaBrojaKola(new int[0], 26));
        }

        [TestMethod]
        public void X1_dva_lista_istog_ref_kljuca_bez_kola_sa_razlicitim_masama_su_dva_zapisa()
        {
            // UID 3180: EXA 23628 (686.370 / 302.280 / 988.650) i EXA 23629 (688.875 / 300.610 / 989.485) – r62 prazna, isti ref-ključ, kola nisu u r18
            var a = new ZapisTl { Kljuc = "ref:KP0482026|463|1413", Neto = 686370, Tara = 302280, Bruto = 988650, BrojKola = 13 };
            var b = new ZapisTl { Kljuc = "ref:KP0482026|463|1413", Neto = 688875, Tara = 300610, Bruto = 989485, BrojKola = 13 };
            Assert.AreEqual("|m:989485", UpisUBazu.DodatakKljucaDrugogLista(a, b), "različite mase – drugi list, poseban zapis (mase se sabiraju)");
            // kopija istog lista (iste mase) – isti zapis
            var c = new ZapisTl { Kljuc = a.Kljuc, Neto = 686370, Tara = 302280, Bruto = 988650, BrojKola = 13 };
            Assert.IsNull(UpisUBazu.DodatakKljucaDrugogLista(a, c));
            // bez masa – ne može se reći da je drugi list
            Assert.IsNull(UpisUBazu.DodatakKljucaDrugogLista(a, new ZapisTl { Kljuc = a.Kljuc, BrojKola = 13 }));
        }

        [TestMethod]
        public void K1_razmak_veci_od_granice_ne_vazi_za_par_dolazak_odlazak()
        {
            // par dolazak/odlazak (#26 ukinut 8.12.): razmak je samo napomena, nikad sukob
            var dol = new StranaPara { Id = 1, Grupa = 1, Datum = new DateTime(2026, 1, 1), Kola = new List<string> { "338746775664", "338746775698" }, BrojKola = 2 };
            var odl = new StranaPara { Id = 2, Grupa = 2, Datum = new DateTime(2026, 12, 1), Kola = new List<string> { "338746775664", "338746775698" }, BrojKola = 2 };
            var oc = UpisUBazu.OceniPar(dol, odl);
            Assert.IsFalse(oc.Sukobi.Any(s => s.Contains("razmak")), string.Join("; ", oc.Sukobi));
            Assert.IsTrue(oc.Napomene.Any(n => n.Contains("razmak 334 dana")), string.Join("; ", oc.Napomene));
        }
    }
}
