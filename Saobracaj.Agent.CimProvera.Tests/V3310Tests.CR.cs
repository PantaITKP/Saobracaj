using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Radionica;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.10: ispravke posle /code-review (commit c7830b1) – tranzit (treći posao, ETA, grupa 2, smer povratka, stanice stavki), najava bez kola, priloženi mail.</summary>
    public partial class V3310Tests
    {
        [TestMethod]
        public void CR_tranzit_pogresno_procitan_odlazak_nije_povratak()
        {
            var t1 = new ZapisTl { Kljuc = "a", Obrazac = "CIM", VrstaLista = "TRANZIT", Smer = 1, BrojKola = 20 };
            var t2 = new ZapisTl { Kljuc = "b", Obrazac = "CIM", VrstaLista = "TRANZIT", Smer = 1, BrojKola = 20 };
            var t3 = new ZapisTl { Kljuc = "c", Obrazac = "CIM", VrstaLista = "TRANZIT", Smer = 1, BrojKola = 20 };
            var odl = new ZapisTl { Kljuc = "d", Obrazac = "CIM", VrstaLista = "ODLAZAK", Smer = 2, BrojKola = 20 };
            Assert.AreEqual(("TRANZIT", "STIGLA", "NIJE_POTREBNA"), UpisUBazu.VrstaPosla(UpisUBazu.Grupe(new[] { t1, t2, t3, odl })));
            var pov = new ZapisTl { Kljuc = "e", Obrazac = "CIM", VrstaLista = "TRANZIT", Smer = 2, BrojKola = 20 };
            Assert.AreEqual(("TRANZIT", "STIGLA", "STIGLA"), UpisUBazu.VrstaPosla(UpisUBazu.Grupe(new[] { t1, pov })));
        }

        [TestMethod]
        public void CR_nov_list_povratka_spojenog_tranzita_ide_u_grupu_2_po_granicama()
        {
            // posao: Kelebija 382 → Vršac 94 (oba smera); nov list Vršac → Kelebija = povratak
            Assert.IsTrue(UpisUBazu.PovratakPoGranicama(true, 382, 94, 94, 382));
            Assert.IsFalse(UpisUBazu.PovratakPoGranicama(true, 382, 94, 382, 94), "isti smer = prvi prolaz");
            Assert.IsFalse(UpisUBazu.PovratakPoGranicama(false, 382, 94, 94, 382), "tranzit bez povratka – odluka para, ne upis");
            Assert.IsFalse(UpisUBazu.PovratakPoGranicama(true, 382, 94, null, 382));
        }

        [TestMethod]
        public void CR_stavke_povratka_tranzita_cuvaju_stanice_lista()
        {
            Assert.IsTrue(UpisUBazu.PovratakTranzitaStavke(2, "TRANZIT"));
            Assert.IsFalse(UpisUBazu.PovratakTranzitaStavke(1, "TRANZIT"));
            Assert.IsFalse(UpisUBazu.PovratakTranzitaStavke(2, "CIM-CIM"));
        }

        [TestMethod]
        public void CR_plan_spajanja_tranzita_prenosi_ETA_povratka()
        {
            var eta = new DateTime(2026, 12, 14, 10, 0, 0);
            var k = new Dictionary<string, object> { ["ID"] = 1, ["ETA2"] = DBNull.Value, ["NHM2"] = DBNull.Value, ["StanjeGrupe2"] = "NIJE_POTREBNA" };
            var d = new Dictionary<string, object> { ["ID"] = 2, ["ETA1"] = eta, ["NHM1"] = 14022 };
            var p = UpisUBazu.PlanSpajanjaTranzita(k, d, new HashSet<string>());
            Assert.AreEqual(eta, p["ETA2"]);
            // upisana ETA2 se ne menja
            k["ETA2"] = eta.AddDays(1);
            Assert.IsFalse(UpisUBazu.PlanSpajanjaTranzita(k, d, new HashSet<string>()).ContainsKey("ETA2"));
        }

        [TestMethod]
        public void CR_SpojiTranzit_ima_proveru_kola_u_trecem_poslu_i_rollback()
        {
            var kod = Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "ParoviPoslova.cs");
            StringAssert.Contains(kod, "SaProveromKola(keep, drop, opis, ishod, () => SpojiTranzit(keep, drop, opis, ishod))");
            StringAssert.Contains(kod, "ROLLBACK TRANSACTION par_spajanje");
        }

        [TestMethod]
        public void CR_najava_posao_bez_kola_samo_uz_poznatu_drugu_stranu_relacije()
        {
            var o = new UpisUBazu.OdlukaNajave { Grupa = 2, Vrsta = "NEPOTPUN", Stanica2 = 143, Otpravna = 143, Uputna = 480 };
            var s = new Citanje.StavkaNajave();
            var predaja = new DateTime(2026, 12, 15, 8, 0, 0);
            var mail = new DateTime(2026, 12, 11, 12, 56, 55);
            Func<int?, int?> cvor = x => x;
            var bezUputne = new UpisUBazu.KandidatNajave { Id = 4999, IzNajave = false, BezKola = true, Stanica2 = 143, Otpravna = 143, Uputna = null, Datum = new DateTime(2026, 12, 11, 11, 30, 53), Stanje = "STIGLA" };
            Assert.IsNull(UpisUBazu.IzaberiPosaoNajave(o, s, predaja, new[] { bezUputne }, cvor, mail).id);
        }

        [TestMethod]
        public void CR_dogadjaj_iz_prilozenog_maila_bez_broja_voza_i_niske_pouzdanosti()
        {
            Assert.IsNull(ObradaPoruke.DogadjajPrilozenog(new Dogadjaj { Tip = "BROJ_VOZA", Vrednost = "45660", Pouzdanost = 85 }));
            Assert.IsNull(ObradaPoruke.DogadjajPrilozenog(new Dogadjaj { Tip = "ID_NAJAVE", Vrednost = "313", Pouzdanost = 85 }));
            var k = ObradaPoruke.DogadjajPrilozenog(new Dogadjaj { Tip = "KOLA_ISKLJUCENA", Vrednost = "35804956988-4", Pouzdanost = 90, Recenica = "x" });
            Assert.AreEqual(55, k.Pouzdanost);
            StringAssert.StartsWith(k.Recenica, "[priloženi mail] ");
        }
    }
}
