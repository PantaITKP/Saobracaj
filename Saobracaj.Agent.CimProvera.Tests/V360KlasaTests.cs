using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.6.0 (A16 N38 / N39, S1): klasifikacija strana – bugarski spisak „Опис на вагоните / Relevé des wagons“ i Frachtbrief bez kola.</summary>
    [TestClass]
    public class V360KlasaTests
    {
        private static PravilaSkup pravila;

        [ClassInitialize]
        public static void Init(TestContext _)
        {
            var put = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pravila", "cim_validation_rules.json");
            pravila = PravilaSkup.IzTeksta(File.ReadAllText(put), put);
        }

        private static LokalniCitac Citac() => new LokalniCitac(RegresijaTests.Cfg(Path.Combine(Path.GetTempPath(), "CimProveraTest", "stanje")), null, pravila.Kp);

        /// <summary>R-L583 (N38, UID 4056 „CIM + CIT - POVRAT VAGONA.pdf“ str. 3): spisak 23 praznih kola Elixir Šabac → Povelyanovo bio je „kopija/poleđina lista“.</summary>
        [TestMethod, TestCategory("V360")]
        public void N38_Releve_des_wagons_je_spisak_kola()
        {
            var s = V284Tests.StranaIzTeksta(
                "1Bnak Дата Trin Onuc Ha вагоните изпратени товарителниа Датен near oT oTnp. rapa\n"
                + "du Ganzzug Ne 001 Releve des wagons expediesavec la lettre de velture ICP. Timbre a date la gare\n"
                + "3 OT Sabac / SERBIA KOD - 72 163501\nPovelyanovo / BULGARIA KOD 52 29023-9\n"
                + "5Tpacjn. Направление Itineraires 2) 6KOHTPONEH етикет Дата Ha ysnpaujane\nDimitrovgrad Gr. / Dragoman Gr. Etiquette de controle Date d'expedition\n"
                + "10 Wsnpaujau expediteur 11Nonyyaten AGROPOLYCHIM AD 13TouHo HETHO\nElixir Zorka d.0.0. Industrial zone BG - 9160 Devnia, Terno tonn.uttla\n"
                + "14 Ne 15 Baron wagon 16 17 HaumeHosanve Ha CTOKaTa 18 NHM 19 20 Tapa Tare 21 22\nOcu Designation de la marchandise 9922 Terno kg. Бруто Bpyto\n"
                + "338078146192 Prazena \"P\" cisterna / Empty \"P\" wagons 35.000\n378078199775 Prazena \"P\" cisterna / Empty \"P\" wagons 34.300\n"
                + "378078198959 Prazena \"P\" cisterna / Empty \"P\" wagons 34.750\n378078198983 Prazena \"P\" cisterna / Empty \"P\" wagons 34.500\n"
                + "378078199015 Prazena \"P\" cisterna / Empty \"P\" wagons 34.450\n338078146127 Prazena \"P\" cisterna / Empty \"P\" wagons 35.350\n"
                + "TOTAL: 23 797.530", 3, IzvorTeksta.Ocr, 0.85);
            Assert.AreEqual(TipDokumenta.SpisakKola, Citac().TipStrane(s, "CIM + CIT - POVRAT VAGONA.pdf"));
        }

        /// <summary>A1 (odluka korisnika): r62 sa API-ja koja prolazi proveru – samo INTERNO; bez API-ja, sa sporom ili sa preduzećem druge države – ne.</summary>
        [TestMethod, TestCategory("V360")]
        public void A1_r62_sa_API_koja_prolazi_proveru()
        {
            CimList L(string pr, bool api = true, bool sporna = false)
            {
                var c = new CimList { R62 = new Identifikacija { Zemlja = "72", Stanica = "16350-1", Preduzece = pr, Broj = "146100" } };
                if (api) c.ApiRubrike.Add("62");
                if (sporna) c.SporneRubrike.Add("62");
                return c;
            }
            Assert.IsTrue(Motor.R62ApiProlaziProveru(L("3212")));
            Assert.IsFalse(Motor.R62ApiProlaziProveru(L("3212", api: false)), "bez API-ja");
            Assert.IsFalse(Motor.R62ApiProlaziProveru(L("3212", sporna: true)), "OCR i API se razlikuju (D3.4)");
            Assert.IsFalse(Motor.R62ApiProlaziProveru(L("3840")), "preduzeće DE uz zemlju 72 (1.1.3)");
            var losa = L("3212"); losa.R62.Stanica = "16350-7";
            Assert.IsFalse(Motor.R62ApiProlaziProveru(losa), "kontrolna cifra stanice");
        }

        /// <summary>A2 (odluka korisnika 18.12.): nečitljiva r58a (pečat) ne šalje list na ručnu proveru; ostale prioritetne rubrike da.</summary>
        [TestMethod, TestCategory("V360")]
        public void A2_r58a_necitljiva_samo_interno()
        {
            Assert.IsFalse(Motor.NecitljivaPrioritetna("r58a nečitljiva – ručna provera: KP58 se ne prijavljuje pošiljaocu"));
            Assert.IsTrue(Motor.NecitljivaPrioritetna("r57 nečitljiva – ručna provera: KP57 se ne prijavljuje pošiljaocu"));
            Assert.IsTrue(Motor.BezRucneProvere.Contains("58a"));
        }

        /// <summary>R-L584 (N39, UID 4070 „exSDEE17 - Frachtbrief.pdf“ str. 1): tovarni list bez natpisa obrasca sa „gem. Wagenliste“ u r18/r21 bio je spisak kola (teretnica bez posla 7225).</summary>
        [TestMethod, TestCategory("V360")]
        public void N39_Frachtbrief_bez_kola_sa_platiocem_i_r62_je_tovarni_list()
        {
            var s = V284Tests.StranaIzTeksta(
                "x\nINEOS Cumene GmbH exSDEE17\nPaul-Baumann-Str. 1 16. Frachtzahler DE & AT & HU: Vitax AG\nChemiepark Marl 16. Frachtzahler RS: Merex s.r.o.\nD-45768 Marl\n"
                + "HIP-PETROHEMIJA D.O.O. Wagenliste\nSPOLJNOSTARČEVAČKA 82\nPANČEVO SRBIJA\nPIB 101052694\n7 2 2 1 0 0 1 3 80/103911\nPANČEVO VAROŠ Marl-Hüls Deutschland\n"
                + "gem. Wagenliste\nDE Dispo TF-Rail 3840, AT Dispo TF-Rail 3840, HU VTGHU 9099, RS KP 3212\n23x Wagen, LEER; UNGEREINIGT\nLADEGUT: 23 UN 1965 9922\n"
                + "Marl-Hüls-Passau-Hegyshalom-Kelebia-Pancevo\nRS KP 3212 3 8 4 0   0 1 7 9 1 2\nMarl Hüls, 17.12.2026");
            Assert.AreEqual(TipDokumenta.Cim, Citac().TipStrane(s, "exSDEE17 - Frachtbrief.pdf"));
            // isti tekst u fajlu spiska (ime „Wagenliste“) ostaje spisak / nije list po ovom pravilu
            Assert.AreNotEqual(TipDokumenta.Cim, Citac().TipStrane(s, "exSDEE17 - Wagenliste.pdf"));
        }
    }
}
