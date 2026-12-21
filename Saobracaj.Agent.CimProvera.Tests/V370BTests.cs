using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.7.0 – blok B (nalazi 18.–21.12., N50–N56): testovi klase (R1), ne samo primera.</summary>
    [TestClass]
    public class V370BTests
    {
        private static Poklapanje Pk(Action<Sifarnici> dodaj = null)
        {
            var s = UpisUBazuTests.Sif();
            void St(int id, string opis, string drz, bool gr = false) => s.Stanice.Add(new StanicaZapis { Id = id, Opis = opis, Drzava = drz, Granicna = gr });
            St(370, "Crveni Krst", "SRB"); St(371, "Crvenka", "SRB"); St(372, "Kragujevac", "SRB"); St(373, "Kraljevo", "SRB");
            dodaj?.Invoke(s);
            return new Poklapanje(s.Pripremi());
        }

        /// <summary>N56 klasa 1 (UID 4466, list 13): „Crveni – Sirbistan RS“ (reč „Krst“ izgubljena) → 370 Crveni Krst, ne 371 Crvenka; uz INTERNO.</summary>
        [TestMethod, TestCategory("V370")]
        public void N56_delimicno_procitan_naziv_bira_stanicu_koja_pocinje_recima()
        {
            var pk = Pk();
            var p = pk.Stanica("Crveni – Sirbistan RS", zemlja: "RS");
            Assert.AreEqual(370, p.Id, p.Napomena + " | " + p.Kandidati);
            StringAssert.Contains(p.Napomena, Poklapanje.OznakaDelimicnogNaziva);
            Assert.IsTrue(pk.NajbliziNazivi.Any(x => x.Contains("Crveni Krst")), "INTERNO sa izborom");
            // ostali oblici istog obrasca: samo prva reč, velika slova, bez države
            Assert.AreEqual(370, pk.Stanica("CRVENI").Id);
            Assert.AreEqual(370, pk.Stanica("Crveni / Serbia").Id);
        }

        /// <summary>N56 klasa 1, primer iz arhive (posao 4547): „Venezia Marghera“ (dve reči) → „Venezia Marghera Scalo“, jedina stanica koja počinje tim rečima.</summary>
        [TestMethod, TestCategory("V370")]
        public void N56_arhiva_4547_Venezia_Marghera()
        {
            var pk = Pk(s => s.Stanice.Add(new StanicaZapis { Id = 564, Opis = "Venezia Marghera Scalo", Drzava = "ITA" }));
            var p = pk.Stanica("Venezia Marghera", zemlja: "IT");
            Assert.AreEqual(564, p.Id, p.Napomena + " | " + p.Kandidati);
            StringAssert.Contains(p.Napomena, Poklapanje.OznakaDelimicnogNaziva);
        }

        [TestMethod, TestCategory("V370")]
        public void N56_tacan_naziv_i_pun_naziv_ostaju()
        {
            var pk = Pk();
            Assert.AreEqual(371, pk.Stanica("Crvenka").Id, "tačan naziv – pravilo se ne primenjuje");
            Assert.AreEqual(370, pk.Stanica("Crveni Krst").Id);
            Assert.AreEqual(370, pk.Stanica("CRVENI KRST - SIRBISTAN").Id);
            Assert.AreEqual(373, pk.Stanica("Kraljevo").Id);
            Assert.AreEqual(317, pk.Stanica("Sremska Mitrovica").Id);
        }

        private static ListPosla L(string oznaka, int st1, int otp, int st2, int kola, string r62 = null, string voz = "", int? posiljalac = 500, bool prazna = false, string referenca = null)
        {
            var p = new PodaciPosla { VrstaLista = "DOLAZAK", Smer = 1, Prazna = prazna, BrojVoza = voz, KljucPosiljke = r62 ?? "sadrzaj:" + oznaka };
            p.V["Stanica1ID"] = st1; p.V["OtpravnaID"] = otp; p.V["Stanica2ID"] = st2; p.V["UputnaID"] = st2; p.V["BrojKola1"] = kola;
            if (posiljalac.HasValue) p.V["PosiljalacID1"] = posiljalac;
            if (referenca != null) p.V["Referenca"] = referenca;
            for (int i = 0; i < kola; i++) p.Kola.Add(oznaka.GetHashCode().ToString("X8") + i);
            return new ListPosla { P = p, Oznaka = oznaka };
        }

        /// <summary>
        /// A7 / N56 klasa 2: listovi istog voza (ista granica, otpravna, pošiljalac, r62 iz istog niza ili ista referenca) za dve uputne stanice → jedan voz, Stanica2 posla
        /// je stanica sa najviše kola. Primeri: 4466 (Cinkoturk, r62 75-085423-0075-0036xx, Crveni Krst / Crvenka), 4038 (Trasporto N. 449687 – 12 Kragujevac, 6 Beograd Centar).
        /// </summary>
        [TestMethod, TestCategory("V370")]
        public void A7_isti_voz_za_vise_stanica_je_jedan_voz()
        {
            var a = L("4466-1", 119, 1074, 370, 1, "r62:75-085423-0075-3670");
            var b = L("4466-13", 119, 1074, 371, 1, "r62:75-085423-0075-3681");
            Assert.IsNotNull(UpisUBazu.IstiVozViseStanica(a, b));
            Assert.AreEqual(1, UpisUBazu.Vozovi(new List<ListPosla> { a, b }).Count);

            var kg = L("4038-1", 382, 1066, 179, 12, referenca: "Trasporto N. 449687");
            var bg = L("4038-2", 382, 1066, 1590, 6, referenca: "Trasporto N. 449687");
            var vozovi = UpisUBazu.Vozovi(new List<ListPosla> { bg, kg });
            Assert.AreEqual(1, vozovi.Count);
            Assert.AreEqual(179, UpisUBazu.VecinskaStanica2(vozovi[0].Listovi).st2, "12 kola Kragujevac > 6 kola Beograd Centar");
        }

        [TestMethod, TestCategory("V370")]
        public void A7_drugi_posiljalac_prazna_kola_ili_bez_znaka_ostaju_dva_voza()
        {
            Assert.IsNull(UpisUBazu.IstiVozViseStanica(L("a", 119, 1074, 370, 1, "r62:75-085423-0075-3670"), L("b", 119, 1074, 371, 1, "r62:75-085423-0075-3681", posiljalac: 501)), "drugi pošiljalac");
            Assert.IsNull(UpisUBazu.IstiVozViseStanica(L("a", 119, 1074, 370, 1, "r62:75-085423-0075-3670", prazna: true), L("b", 119, 1074, 371, 1, "r62:75-085423-0075-3681")), "prazna kola");
            Assert.IsNull(UpisUBazu.IstiVozViseStanica(L("a", 119, 1074, 370, 1), L("b", 119, 1074, 371, 1)), "bez znaka istog voza");
            Assert.IsNull(UpisUBazu.IstiVozViseStanica(L("a", 119, 1074, 370, 1, "r62:75-085423-0075-3670"), L("b", 119, 1074, 371, 1, "r62:75-085423-0075-9681")), "r62 daleko u nizu");
            Assert.IsNull(UpisUBazu.IstiVozViseStanica(L("a", 119, 1074, 370, 1, referenca: "KP 42/26"), L("b", 119, 1074, 371, 1, referenca: "KP 42/26")), "broj ugovora nije znak voza");
            Assert.AreEqual(2, UpisUBazu.Vozovi(new List<ListPosla> { L("a", 119, 1074, 370, 1), L("b", 119, 1074, 371, 1) }).Count, "pravilo #139 ostaje");
        }

        [TestMethod, TestCategory("V370")]
        public void A7_najvise_tri_stanice_u_vozu()
        {
            var l = new List<ListPosla>();
            for (int i = 0; i < 4; i++) l.Add(L("x" + i, 119, 1074, 370 + i, 1, "r62:75-085423-0075-" + (3670 + i)));
            Assert.AreEqual(2, UpisUBazu.Vozovi(l).Count, "četvrta stanica ide u drugi voz");
        }

        /// <summary>N56: više stanica počinje pročitanim rečima → najbliži naziv po slovima se ne bira, prazno uz kandidate.</summary>
        [TestMethod, TestCategory("V370")]
        public void N56_vise_stanica_pocinje_recima_ostaje_prazno()
        {
            var pk = Pk(s => s.Stanice.Add(new StanicaZapis { Id = 374, Opis = "Crveni Breg", Drzava = "SRB" }));
            var p = pk.Stanica("Crveni – Sirbistan RS", zemlja: "RS");
            Assert.IsNull(p.Id, p.Napomena);
            StringAssert.Contains(p.Napomena, "više stanica počinje");
        }

        [TestMethod, TestCategory("V370")]
        public void N52_spisak_suprotnog_smera_nije_nova_verzija_teretnice()
        {
            // 4420 „CIT23 010BARNIS26.xlsx“ i teretnica 7611 (010NISBAR26) imaju isti ključ „voz:010“
            var nova = UpisUBazu.OznakeSpiska("CIT23 010BARNIS26", null, "Fw: 010BARNIS26 dokumenta");
            var stara = UpisUBazu.OznakeSpiska("CIT23 010NISBAR26", "010NISBAR26", null);
            CollectionAssert.AreEqual(new[] { "010BARNIS26" }, nova);
            StringAssert.Contains(UpisUBazu.SuprotanSmerOznaka(nova, stara), "suprotnog smera");
            // isti voz, isti smer (nova verzija spiska) – ostaje nova verzija
            Assert.IsNull(UpisUBazu.SuprotanSmerOznaka(nova, UpisUBazu.OznakeSpiska("CIT23 010BARNIS26 v2")));
            // bez pune oznake (samo broj) – ne odlučuje
            Assert.IsNull(UpisUBazu.SuprotanSmerOznaka(UpisUBazu.OznakeSpiska("CIT23 voz 010"), stara));
        }

        [TestMethod, TestCategory("V370")]
        public void N50_r25_N_tacka_B_tacka_su_neto_i_bruto()
        {
            // 4254 / 4314 CIM train 06/2026: „N. 1 340 969 / B. 1 938 189“ – bilo: neto 1 938 189 (bruto kao neto)
            var c = new Saobracaj.Agent.CimProvera.Model.CimList();
            c.R25 = new Saobracaj.Agent.CimProvera.Model.Masa { Status = Saobracaj.Agent.CimProvera.Model.StatusRubrike.Popunjeno, Tekst = "N. 1 340 969\nB. 1 938 189", Ukupno = "1 938 189" };
            c.R21 = new Saobracaj.Agent.CimProvera.Model.NaznacenjeRobe { Status = Saobracaj.Agent.CimProvera.Model.StatusRubrike.Popunjeno, Tekst = "28 wagons według wykazu / NHM 470200" };
            var (t, n, b, _) = PosaoIzDokumenata.Mase(c);
            Assert.AreEqual(1340969, n);
            Assert.AreEqual(1938189, b);
            Assert.AreEqual(597220, t);
            Assert.AreEqual("n", PosaoIzDokumenata.VrstaMase("N."));
            Assert.AreEqual("b", PosaoIzDokumenata.VrstaMase("B."));
        }

        [TestMethod, TestCategory("V370")]
        public void N51_primer_lista_u_naslovu()
        {
            Assert.AreEqual("PRIMER", UpisUBazu.PrimerMaila("PRIMER ID 241940"));
            Assert.AreEqual("sample", UpisUBazu.PrimerMaila("Fw: sample CIM for new route"));
            Assert.IsNull(UpisUBazu.PrimerMaila("CIM voz 284F"));
            Assert.IsNull(UpisUBazu.PrimerMaila("Primeri 2025"));   // druga reč – ne
            Assert.IsNull(UpisUBazu.PrimerMaila(null));
        }

        [TestMethod, TestCategory("V370")]
        public void N54_isti_spisak_bez_izmene_nije_nova_verzija()
        {
            StringAssert.Contains(UpisUBazu.PorukaSpiskaTeretnice("x.xlsx", 8682, 28, 0), "isti spisak – bez izmene");
            StringAssert.Contains(UpisUBazu.PorukaSpiskaTeretnice("x.xlsx", 8682, 28, 3), "nova verzija");
        }
    }
}
