using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.10: S (posle 3.3.9), C1 (tranzit po 1.1.1), C3, A5, E, V, R2 (prompt PROMPT_v3.3.10.md).</summary>
    [TestClass]
    public partial class V3310Tests
    {
        internal static string Kod(params string[] put) => File.ReadAllText(Path.Combine(new[] { V336Tests.Repo() }.Concat(put).ToArray()));

        // ------------------------------------------------------------------------------------------- S1 – noćna provera 1931 ← 4543

        /// <summary>Teretnica 1794 (posao 1931 grupa 1, 275E Venezia Marghera Scalo → Prigrevica, CIT 23 xlsx UID 1198, primljeno 27.11. 13:38) – 27 kola.</summary>
        internal static readonly string[] Kola275E =
        {
            "33870674581-1", "33870674574-6", "33870674590-2", "33870674561-3", "33870674579-5", "33879332512-1", "33870674584-5", "33870674556-3", "33870674586-0",
            "33870674562-1", "33879332054-4", "33870674582-9", "33870674592-8", "33870674591-0", "33870674573-8", "33870764108-4", "33870674589-4", "33870674587-8",
            "33870674580-3", "33870674572-0", "33870674576-1", "33840764355-4", "33870674578-7", "33870674585-2", "33870674570-4", "33870674571-2", "33840764550-0",
        };

        /// <summary>Teretnica 4515 (voz 291 Prigrevica → Revere, CIT 23 xlsx UID 2985/3002, primljeno 10.12. 09:12) – 28 kola.</summary>
        internal static readonly string[] Kola291 =
        {
            "33870674582-9", "33870674592-8", "33870674591-0", "33870674579-5", "33879332512-1", "33870674587-8", "33870764108-4", "33870674584-5", "33870674556-3",
            "33870674580-3", "33870674572-0", "33870674589-4", "33840764550-0", "33870674590-2", "33870674561-3", "33870674581-1", "33870674574-6", "33870674576-1",
            "33840764355-4", "33870674136-4", "33870674586-0", "33870674562-1", "33879332054-4", "33870674578-7", "33870674585-2", "33870674570-4", "33870674571-2",
            "33879332703-6",
        };

        private static List<string> C(IEnumerable<string> k) => k.Select(BrojKolaUic.Cifre).ToList();

        [TestMethod]
        public void S1_nocna_provera_stanje_pre_0701_1931_4543_spaja_po_1_1_1()
        {
            // stanje pre 11.12. 07:01: 1931 (grupa 1, 275E, 27 kola, 27.11.) i 4543 (grupa 2, voz 291, 28 kola, 10.12.) – oba aktivna, svaki drugom jedini kandidat
            var k1931 = C(Kola275E); var k4543 = C(Kola291);
            Assert.AreEqual(26, k1931.Intersect(k4543).Count(), "26 istih kola (291 ima 338706741364 i 338793327036 van 275E; 275E ima 338706745738 van 291)");
            var dol = new StranaPara { Id = 1931, Grupa = 1, Kola = k1931, BrojKola = 27, Datum = new DateTime(2026, 11, 27) };
            var odl = new StranaPara { Id = 4543, Grupa = 2, Kola = k4543, BrojKola = 28, Datum = new DateTime(2026, 12, 10), Vozovi = new HashSet<string> { "291" } };
            var oc = UpisUBazu.OceniPar(dol, odl);
            Assert.AreEqual(0, oc.Sukobi.Count, string.Join("; ", oc.Sukobi));
            Assert.IsTrue(oc.Jak && oc.Spoji, "≥ 80 % istih kola – jak znak, spaja se");
            // evidencija izlaska: spiskovi 286 (UID 1959), 293 (2248), ID 1752 (2279), 288 (2762) između 27.11. i 10.12. nemaju nijedna ista kola
            var drugi = new[]
            {
                (1959, 2, new DateTime(2026, 12, 2), V337Tests.Kola("3180495", 27)),
                (2248, 2, new DateTime(2026, 12, 4), V337Tests.Kola("3380496", 27)),
                (2279, 2, new DateTime(2026, 12, 4), V337Tests.Kola("3780495", 27)),
                (2762, 2, new DateTime(2026, 12, 8), V337Tests.Kola("3380497", 30)),
            };
            Assert.IsNull(UpisUBazu.EvidencijaIzTeretnica(new DateTime(2026, 11, 27), new DateTime(2026, 12, 10), new HashSet<string>(k1931.Intersect(k4543)), drugi),
                "nema evidencije izlaska – razmak 13 dana (utovar) sam nije razlog za dva posla");
            // uzajamno jedini kandidati
            CollectionAssert.AreEqual(new[] { (1931, 4543) }, UpisUBazu.IzaberiParove(new Dictionary<int, IList<int>> { [1931] = new List<int> { 4543 }, [4543] = new List<int> { 1931 } }).ToArray());
        }

        [TestMethod]
        public void S1_3710_1794_i_dalje_odbijen_hronologijom()
        {
            var k = V337Tests.Kola("3580495", 18);
            var oc = UpisUBazu.OceniPar(new StranaPara { Grupa = 1, Kola = k.Take(16).ToList(), Datum = new DateTime(2026, 12, 8) },
                                        new StranaPara { Grupa = 2, Kola = k, Datum = new DateTime(2026, 11, 26) });
            Assert.IsTrue(oc.Sukobi.Any(s => s.Contains("posle odlaska")));
        }

        // ------------------------------------------------------------------------------------------- S10 – već spojen par nije predlog

        [TestMethod]
        public void S10_vec_spojen_par_poruka_nije_predlog()
        {
            var t = UpisUBazu.PorukaVecSpojen(1931, 4543, new DateTime(2026, 12, 11, 7, 1, 0), "CimProvera");
            StringAssert.Contains(t, "1931 ← 4543");
            StringAssert.Contains(t, "već spojen 11.12.2026 07:01");
            StringAssert.Contains(t, "CimProvera");
            Assert.IsFalse(t.Contains("Predlog"), t);
            Assert.IsFalse(t.Contains("nijedan znak"), t);
            var ishod = new IshodUpisa();
            ishod.VecSpojeni.Add(t);
            Assert.AreEqual(0, ishod.PredloziPara, "već spojen par se ne broji u predloge");
            StringAssert.Contains(Kod("Saobracaj.Agent.CimProvera", "Program.cs"), "VEC SPOJENO: ");
        }

        // ------------------------------------------------------------------------------------------- S2 – stanice premeštene teretnice (#148)

        [TestMethod]
        public void S2_premestena_teretnica_dobija_stanice_grupe_novog_posla()
        {
            // 4515: upisana na 3488 (Vrbas 88 → 979), premeštena na 1931 grupa 2 (Stanica2 Prigrevica 276 → Stanica3 Bogojevo gr. 52) – Od 276, Do 52
            Assert.AreEqual(((int?)276, (int?)52), UpisUBazu.DeoPutaTeretnice(2, "CIM-CIM", "STIGLA", "STIGLA", 382, 276, 52));
            // spajanje para i pripajanje posle CIT 7 ponovo računaju stanice stavki premeštenih (agentovih) teretnica
            var par = Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "ParoviPoslova.cs");
            StringAssert.Contains(par, "StaniceTeretnicePosla(keep, premestene)");
            var up = Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "UpisUBazu.cs");
            StringAssert.Contains(up, "StaniceTeretnicePosla(a, premestene)");
        }

        // ------------------------------------------------------------------------------------------- C3 – ista kola u dva posla (#14)

        [TestMethod]
        public void C3_KolaUTrecemPoslu_3488_4543_voz_291_i_upis_daje_INTERNO()
        {
            // 10.12.: ista 28 kola voza 291 aktivna u 3488 (grupa 2, teretnica 4515) i 4543 (grupa 2) – invarijanta #14
            var k291 = C(Kola291);
            var t = UpisUBazu.KolaAktivnaUDrugomPoslu(k291, 2, new[] { (3488, k291.ToList()) });
            StringAssert.Contains(t, "ista kola (28) su aktivna i u poslu 3488 (grupa 2)");
            // 3697 / 4542 (Busca – Ortisoara): 28 istih kola
            var kb = V337Tests.Kola("3380497", 28);
            Assert.IsNotNull(UpisUBazu.KolaAktivnaUDrugomPoslu(kb, 1, new[] { (3697, kb.Take(27).ToList()) }));
            // druga kola (posle F6: 3488 ima samo 1 kolo 338407643380) – nije sukob
            Assert.IsNull(UpisUBazu.KolaAktivnaUDrugomPoslu(k291, 2, new[] { (3488, new List<string> { "338407643380" }) }));
            Assert.IsNull(UpisUBazu.KolaAktivnaUDrugomPoslu(k291, 2, new[] { (9999, V337Tests.Kola("3180497", 28)) }));
            StringAssert.Contains(UpisUBazu.PorukaKolaUDvaPosla(4543, 2, t), "ne smeju biti aktivna u dva posla");
            StringAssert.Contains(Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "UpisUBazu.cs"), "ishod.Interno.Add(PorukaKolaUDvaPosla(j, g, dva));");
        }

        // ------------------------------------------------------------------------------------------- C1 – tranzit po 1.1.1 (#16)

        [TestMethod]
        public void C1_tranzit_sa_povratkom_grupa_2_STIGLA()
        {
            var tam = new ZapisTl { Kljuc = "a", Obrazac = "CIM", VrstaLista = "TRANZIT", Smer = 1, BrojKola = 28 };
            var nazad = new ZapisTl { Kljuc = "b", Obrazac = "CIM", VrstaLista = "TRANZIT", Smer = 2, BrojKola = 28 };
            Assert.AreEqual(("TRANZIT", "STIGLA", "NIJE_POTREBNA"), UpisUBazu.VrstaPosla(UpisUBazu.Grupe(new[] { tam })));
            Assert.AreEqual(("TRANZIT", "STIGLA", "STIGLA"), UpisUBazu.VrstaPosla(UpisUBazu.Grupe(new[] { tam, nazad })));
        }

        [TestMethod]
        public void C1_3697_tranzit_sa_oba_smera_grupa_2_ostaje_pri_sledecem_dokumentu()
        {
            // F7 3.3.9: 3697 grupa 2 = CIM 1001 Ortisoara → Busca bez zapisa TL – sledeći dokument ne sme vratiti NIJE_POTREBNA niti obrisati NHM2/BrojKola2
            Assert.IsTrue(UpisUBazu.TranzitObaSmera("TRANZIT", "STIGLA"));
            Assert.IsFalse(UpisUBazu.TranzitObaSmera("TRANZIT", "NIJE_POTREBNA"));
            Assert.IsFalse(UpisUBazu.TranzitObaSmera("CIM-CIM", "STIGLA"));
        }

        [TestMethod]
        public void C1_deo_puta_povratka_tranzita_obrnut()
        {
            // RO39: prvi prolaz Kelebija 382 → Vršac 94 (grupa 1), povratak Vršac → Kelebija (grupa 2)
            Assert.AreEqual(((int?)382, (int?)94), UpisUBazu.DeoPutaTeretnice(1, "TRANZIT", "STIGLA", "STIGLA", 382, null, 94));
            Assert.AreEqual(((int?)94, (int?)382), UpisUBazu.DeoPutaTeretnice(2, "TRANZIT", "STIGLA", "STIGLA", 382, null, 94));
        }

        [TestMethod]
        public void C1_plan_spajanja_tranzita_grupa_1_povratka_postaje_grupa_2()
        {
            // 3697 (Busca → Ortisoara, prazna, 28 kola) + 3696 (Ortisoara → Busca, NHM 14022, 28 kola)
            var k = new Dictionary<string, object> { ["ID"] = 3697, ["VrstaPosla"] = "TRANZIT", ["NHM1"] = 24794, ["BrojKola1"] = 28, ["Tara1"] = 556.22m, ["NHM2"] = DBNull.Value, ["BrojKola2"] = DBNull.Value,
                ["Tara2"] = DBNull.Value, ["Bruto2"] = DBNull.Value, ["Neto2"] = DBNull.Value, ["PosiljalacID2"] = DBNull.Value, ["PrimalacID2"] = DBNull.Value, ["PlatilacID"] = DBNull.Value,
                ["StanjeGrupe2"] = "NIJE_POTREBNA", ["NapomenaKorisnika2"] = DBNull.Value };
            var d = new Dictionary<string, object> { ["ID"] = 3696, ["VrstaPosla"] = "TRANZIT", ["NHM1"] = 14022, ["BrojKola1"] = 28, ["Tara1"] = 556.22m, ["Bruto1"] = 2171.06m, ["Neto1"] = 1614.84m,
                ["PosiljalacID1"] = 2708, ["PrimalacID1"] = 1684, ["PlatilacID"] = 2467, ["NapomenaKorisnika1"] = "povratak" };
            var p = UpisUBazu.PlanSpajanjaTranzita(k, d, new HashSet<string>());
            Assert.AreEqual(14022, p["NHM2"]); Assert.AreEqual(28, p["BrojKola2"]); Assert.AreEqual(2171.06m, p["Bruto2"]); Assert.AreEqual(1614.84m, p["Neto2"]);
            Assert.AreEqual(2708, p["PosiljalacID2"]); Assert.AreEqual(1684, p["PrimalacID2"]); Assert.AreEqual(2467, p["PlatilacID"]);
            Assert.AreEqual("STIGLA", p["StanjeGrupe2"]); Assert.AreEqual("povratak", p["NapomenaKorisnika2"]);
            Assert.IsFalse(p.ContainsKey("NHM1") || p.ContainsKey("OtpravnaID") || p.ContainsKey("UputnaID") || p.ContainsKey("Stanica1ID"), "prvi prolaz i stanice posla ostaju");
            // ručno menjano polje posla koji ostaje se ne dira
            var p2 = UpisUBazu.PlanSpajanjaTranzita(k, d, new HashSet<string> { "NHM2" });
            Assert.IsFalse(p2.ContainsKey("NHM2"));
        }

        [TestMethod]
        public void C1_odluka_tranzita_hronologija_evidencija_zastita()
        {
            var a = new DateTime(2026, 11, 27); var b = new DateTime(2026, 12, 11);
            // 1866 (Kelebija → Subotica? prvi prolaz 27.11.) + 3473 (povratak 11.12.) – spaja, ostaje raniji
            var o = UpisUBazu.OdlukaTranzita(1866, a, 3473, b, null, null);
            Assert.IsTrue(o.spoji); Assert.AreEqual(1866, o.prvi); Assert.AreEqual(3473, o.povratak);
            // redosled argumenata ne menja odluku
            o = UpisUBazu.OdlukaTranzita(3473, b, 1866, a, null, null);
            Assert.IsTrue(o.spoji); Assert.AreEqual(1866, o.prvi);
            // bez datuma, isti dan, evidencija izlaska ili zaštita (najava / ručno) – predlog, ne spajanje
            Assert.IsFalse(UpisUBazu.OdlukaTranzita(1866, null, 3473, b, null, null).spoji);
            Assert.IsFalse(UpisUBazu.OdlukaTranzita(1866, a, 3473, a, null, null).spoji);
            Assert.IsFalse(UpisUBazu.OdlukaTranzita(1866, a, 3473, b, "evidencija: ista kola su izašla", null).spoji);
            var z = UpisUBazu.OdlukaTranzita(1866, a, 3473, b, null, "posao 3473 ima ručne izmene");
            Assert.IsFalse(z.spoji); StringAssert.Contains(z.razlog, "ručne izmene");
        }

        [TestMethod]
        public void C1_upis_i_nocna_spajaju_tranzit_ista_funkcija()
        {
            var par = Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "ParoviPoslova.cs");
            StringAssert.Contains(par, "SpojiTranzite(tranzit, ishod, \"noćna provera\")");
            var up = Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "UpisUBazu.cs");
            StringAssert.Contains(up, "SpojiTranzite(promenjeni, ishod, \"posle upisa maila\")");
            // povratak već spojenog tranzita (Smer 2) ostaje grupa 2 kada stigne nova verzija istog lista
            StringAssert.Contains(Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "UpisVoza.cs"), "PovratakTranzitaOstaje(");
        }
    }
}
