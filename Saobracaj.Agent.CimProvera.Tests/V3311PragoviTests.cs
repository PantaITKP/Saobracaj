using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.3.11 T1/T2 (#155, #156 – odluka korisnika 12.12. u 12:28): partner od 0,80 i stanica od 0,80 samo uz pravilo reči. Slučajevi iz
    /// SIMULACIJA_pragova_12.12.md (tabele A i B) sa pravim nazivima iz dbo.Partnerji / planiranje.OP_Stanice (SELECT 12.12.).
    /// </summary>
    [TestClass]
    public class V3311PragoviTests
    {
        private static Poklapanje Pk(Action<Sifarnici> dodaj = null)
        {
            var s = new Sifarnici();
            void Pa(int sif, string naziv, string drz, string doNaziv = "") => s.Partneri.Add(new PartnerZapis { PaSifra = sif, PaNaziv = naziv, PaDoNaziv = doNaziv, Drzava = drz });
            Pa(1037, "NACCO SAS", "FR", "NACCO SAS"); Pa(1304, "MILŠPED DOO BEOGRAD", "SRB", "MILŠPED DOO BEOGRAD"); Pa(1371, "PANE AG", "SRB", "PANE AG");
            Pa(1389, "TERMO-CENTAR DOO", "SRB", "TERMO-CENTAR DOO"); Pa(1535, "Sedra Rail d.o.o.", "HR", "Sedra Rail d.o.o.");
            Pa(1574, "VTG RAIL LOGISTICS AUSTRIA GMBH", "AT", "VTG RAIL LOGISTICS AUSTRIA GMBH"); Pa(1579, "Rail Cargo Logistics", "RO", "Rail Cargo Logistics - Romania Solutions SRL");
            Pa(1585, "LION SV", "SRB", "LION SV"); Pa(1670, "BorsodChem Zrt.", "HU", "BorsodChem Zrt."); Pa(1719, "VTG RL Deutschland", "DE", "VTG RL Deutschland");
            Pa(1743, "BORSODCHEM Zrt", "HU", "BORSODCHEM Zrt"); Pa(1756, "INA", "HR", "INA - INDUSTRIJA NAFTE D.D."); Pa(1794, "Borsari", "IT", "Borsari");
            Pa(1815, "BORD DOO", "SRB", "BORD DOO"); Pa(1889, "TIŠMA DOO", "SRB", "TIŠMA DOO"); Pa(1929, "ENMON DOO", "SRB", "ENMON DOO");
            Pa(2030, "TRANSA SPEDITION GMBH-GERMANY", "BG", "TRANSA SPEDITION GMBH-GERMANY"); Pa(2080, "VTG RAIL EUROPE GMBH", "CH", "VTG Rail Europe GmbH, Hamburg Zweigniederlassung Steinhausen/Schweiz");
            Pa(2094, "ALEMANI TRADE DOO", "SRB", "ALEMANI TRADE DOO"); Pa(2217, "IG Rail", "HU"); Pa(2298, "Steel Impex d.o.o.", "SRB");
            Pa(2322, "SERBIA ZIJIN COPPER", "SRB", "SERBIA ZIJIN COPPER DOO BOR"); Pa(2358, "VTG Rail Logistic Hungaria Kft", "HU"); Pa(2373, "EP Cargo a.s.", "CZ");
            Pa(2426, "VTG RAIL LOGISTICS HELLAS EPE", "GR"); Pa(2531, "CINKOTURK LTD", "TR", "CinkoTürk Ltd.Şti"); Pa(2579, "AMS OSIGURANJE A.D.O", "SRB", "AMS OSIGURANJE A.D.O");
            Pa(2677, "Rail Cargo Logistics Croatia d.o.o.", "HR"); Pa(2681, "CHS ITALY SRL", "IT"); Pa(2741, "HEMO-METAL DOO", "SRB", "HEMO-METAL DOO");
            Pa(2767, "NAPREDAK DOO", "SRB", "NAPREDAK DOO"); Pa(2821, "Utva Silos a.d.", "SRB"); Pa(3005, "BIGE HOLDING Kft", "HU", "BIGE HOLDING Kft");
            Pa(3049, "Serbia Zijin Copper DOO", "SRB", "Serbia Zijin Copper DOO"); Pa(3229, "Rail Cargo Logistics - Serbia d.o.o", "SRB", "Rail Cargo Logistics - Serbia d.o.o.");
            Pa(3296, "MM KWIDZYN SP. Z.O.O.", "PL", "MM KWIDZYN SP. Z.O.O."); Pa(3317, "Holcim a.s.č.p.", "CZ", "Holcim a.s.č.p."); Pa(3366, "DP WORLD", "SRB", "DP WORLD");
            Pa(3421, "ZINON IMPEX S.R.L.", "RO", "ZINON IMPEX S.R.L."); Pa(3444, "HOLCIM SRBIJA DOO BEOČIN", "SRB", "HOLCIM SRBIJA DOO BEOČIN");
            Pa(3486, "COPELAND CROP SRL", "RO", "COPELAND CROP SRL"); Pa(3596, "VTG RAIL EUROPE GMBH", "DE", "VTG RAIL EUROPE GMBH, HAMBURG");
            void St(int id, string opis, string drz) => s.Stanice.Add(new StanicaZapis { Id = id, Opis = opis, Drzava = drz });
            St(27, "Bar", "MNE"); St(147, "Ibarska Slatina", "SRB"); St(175, "Kostolac", "SRB"); St(220, "Mokrin", "SRB"); St(288, "Ratina", "SRB");
            St(415, "San Giovani In Persiceto", "IT"); St(427, "Skopje", "MK"); St(460, "Linz Voestalpine", "AU"); St(465, "Varna", "BG");
            St(564, "Venezia Marghera Scalo", "IT"); St(608, "Rijeka", "HR"); St(1195, "Hněvice", "CZ"); St(1350, "Slatina RO", "RO");
            St(1372, "STAMBOLIYSKI", "BG"); St(1386, "Venezia GMI", ""); St(1450, "Strazske", "SK"); St(1657, "Margita", "SRB"); St(812, "Milatovac", "SRB");
            dodaj?.Invoke(s);
            return new Poklapanje(s.Pripremi());
        }

        [DataTestMethod]
        [DataRow("ZIJIN", "posiljalac", 2322)]                          // duplikat 2322/3049 – manji ID
        [DataRow("CINROTURK MAD.SAN VE", "primalac", 2531)]           // jedna slovna greška (CINKOTURK)
        [DataRow("CINROTURK Cons:", "primalac", 2531)]
        [DataRow("Holcim Srbija doo Beocin", "primalac", 3444)]       // više poklopljenih reči od 3317 Holcim a.s. (i država CZ se kosi)
        [DataRow("Borsodchem Zrt", "posiljalac", 1670)]               // 1670/1743 – isto preduzeće, manji ID
        [DataRow("DP World Serbia   Carinska 1 Novi Sad   Serbia", "posiljalac", 3366)]
        [DataRow("BIGE HOLDING Ker.és Term.Kft", "posiljalac", 3005)]
        public void T1_partner_po_pravilu_reci_upisuje(string tekst, string uloga, int ocekivano)
        {
            var pk = Pk();
            var p = pk.Partner(tekst, null, null, uloga);
            Assert.AreEqual(ocekivano, p.Id, p + " | " + p.Kandidati);
        }

        [DataTestMethod]
        [DataRow("PKP-Cargo", "primalac")]
        [DataRow("TERMINALS DOO", "primalac")]
        [DataRow("OV Slavonski Brod", "primalac")]
        [DataRow("CONAL GROUP d.o.o. BEOGRAD", "posiljalac")]
        [DataRow("CONAL GROUP d.0.0. BEOGRAD", "posiljalac")]
        [DataRow("LLC \"ZapadTransExpedition\"", "posiljalac")]
        [DataRow("Rail Cargo Logistic GmbH", "posiljalac")]
        [DataRow("VTG Rail", "platilac")]
        [DataRow("VTG", "platilac")]
        [DataRow("MILSPED DOO BEOGRAD C/O: TETRA PAK", "primalac")]
        [DataRow("Borsari SRL obo Ameropa Italia", "primalac")]
        [DataRow("(nazwa", "posiljalac")]
        [DataRow("jjange", "primalac")]
        [DataRow("inom", "primalac")]
        [DataRow("pay", "primalac")]
        [DataRow("Tasima", "posiljalac")]
        [DataRow("BOR / SERBIA", "posiljalac")]
        [DataRow("Italy   3 p.A.", "posiljalac")]
        [DataRow("iname", "primalac")]
        [DataRow("alana   Sad", "posiljalac")]
        [DataRow("(He MIM Has", "posiljalac")]
        [DataRow("LTD.STI.", "primalac")]
        public void T1_partner_po_pravilu_reci_ne_upisuje(string tekst, string uloga)
        {
            var pk = Pk();
            var p = pk.Partner(tekst, null, null, uloga);
            Assert.IsNull(p.Id, "pogrešan partner: " + p + " | " + p.Kandidati);
        }

        [TestMethod]
        public void T1_upis_po_pravilu_reci_ide_uz_interno()
        {
            var pk = Pk();
            var p = pk.Partner("CINROTURK MAD.SAN VE", null, null, "primalac");
            Assert.AreEqual(2531, p.Id);
            StringAssert.Contains(p.Napomena, "po pravilu reči");
            Assert.IsTrue(pk.NajbliziNazivi.Any(x => x.Contains("2531") && x.Contains("pravilu reči")), string.Join(" | ", pk.NajbliziNazivi));
        }

        [TestMethod]
        public void T1_pravilo_reci_osnovni_slucajevi()
        {
            Assert.IsTrue(PraviloReci.IstaRec("CINROTURK", "CINKOTURK"));
            Assert.IsFalse(PraviloReci.IstaRec("CONAL", "CORAL"), "reč kraća od 6 slova – bez slovne greške");
            Assert.IsFalse(PraviloReci.IstaRec("TASIMA", "TISMA"));
            Assert.IsTrue(PraviloReci.Posrednik("MILSPED DOO BEOGRAD C/O: TETRA PAK"));
            Assert.IsTrue(PraviloReci.Posrednik("Borsari SRL obo Ameropa Italia"));
            Assert.IsFalse(PraviloReci.Posrednik("COBO DOO"));
            Assert.IsTrue(PraviloReci.Duplikat("BorsodChem Zrt.", "HU", "BORSODCHEM Zrt", "HU"));
            Assert.IsFalse(PraviloReci.Duplikat("Rail Cargo Logistics", "RO", "Rail Cargo Logistics Croatia d.o.o.", "HR"));
            Assert.AreEqual(0, PraviloReci.Proveri("TERMINALS DOO", "TERMO-CENTAR DOO").reci);
        }

        [TestMethod]
        public void T2_stanica_od_080_uz_reci_i_drzavu()
        {
            var pk = Pk();
            var a = pk.Stanica("S GIOVANNI IN PERSICETO ITALIA S. GIOVANNI IN");
            Assert.AreEqual(415, a.Id, a + " | " + a.Kandidati);
            Assert.AreEqual(Pogodak.OsnovPraviloReci, a.Osnov);
            var b = pk.Stanica("Venezia Marghera Venezia Marghera, IT");
            Assert.AreEqual(564, b.Id, b + " | " + b.Kandidati);
            Assert.IsTrue(pk.NajbliziNazivi.Any(x => x.StartsWith("Stanica ") && x.Contains("564")), string.Join(" | ", pk.NajbliziNazivi));
            // sito „samo približno ime“ propušta stanicu po pravilu reči
            var pp = new PodaciPosla();
            Assert.AreEqual(564, PosaoIzDokumenata.BezPribliznogImena(b, "", "Uputna", "Venezia Marghera Venezia Marghera, IT", pp).Id);
        }

        /// <summary>code-review 3.3.11: PartnerSiguran / StanicaSigurna iz config-a stvarno menjaju prag (ranije konstante 0,85 / 0,88).</summary>
        [TestMethod]
        public void T_pragovi_iz_konfiguracije_vaze()
        {
            var (p0, s0) = (Saobracaj.Agent.CimProvera.Pravila.PragoviSigurnosti.PartnerSiguran, Saobracaj.Agent.CimProvera.Pravila.PragoviSigurnosti.StanicaSigurna);
            try
            {
                Saobracaj.Agent.CimProvera.Pravila.PragoviSigurnosti.PartnerSiguran = 0.9; Saobracaj.Agent.CimProvera.Pravila.PragoviSigurnosti.StanicaSigurna = 0.91;
                Assert.AreEqual(0.9, Poklapanje.PragPartnera); Assert.AreEqual(0.91, Poklapanje.PragStanice);
            }
            finally { Saobracaj.Agent.CimProvera.Pravila.PragoviSigurnosti.PartnerSiguran = p0; Saobracaj.Agent.CimProvera.Pravila.PragoviSigurnosti.StanicaSigurna = s0; }
            Assert.AreEqual(0.85, Poklapanje.PragPartnera); Assert.AreEqual(0.88, Poklapanje.PragStanice);
        }

        /// <summary>code-review 3.3.11: stanica po pravilu reči (0,80–0,88) prolazi i graničnu varijantu („X gr.“) – ranije je izbor po pravilu reči vraćao osnovnu stanicu.</summary>
        [TestMethod]
        public void T2_stanica_po_pravilu_reci_dobija_granicnu_varijantu()
        {
            var pk = Pk(s => s.Stanice.Add(new StanicaZapis { Id = 9564, Opis = "Venezia Marghera Scalo gr.", Drzava = "IT" }));
            var b = pk.Stanica("Venezia Marghera Venezia Marghera, IT", granicna: true);
            Assert.AreEqual(9564, b.Id, b + " | " + b.Kandidati + " | " + b.Napomena);
            Assert.AreEqual(Pogodak.OsnovPraviloReci, b.Osnov);
        }

        [DataTestMethod]
        [DataRow("SLATINA SLATINA ROMANIA", 147)]
        [DataRow("ITALY", null)]
        [DataRow("Wagon list Wagon list", null)]
        [DataRow("COUNTAINER LIST INVOICE COUNTAINER LIST INVOI", null)]
        [DataRow("Venezia GMI", 564)]
        public void T2_stanica_ne_upisuje_pogresnu(string tekst, int? zabranjeno)
        {
            var pk = Pk();
            var st = pk.Stanica(tekst);
            if (zabranjeno.HasValue) Assert.AreNotEqual(zabranjeno, st.Id, st + " | " + st.Kandidati);
            else Assert.IsNull(st.Id, st + " | " + st.Kandidati);
        }
    }
}
