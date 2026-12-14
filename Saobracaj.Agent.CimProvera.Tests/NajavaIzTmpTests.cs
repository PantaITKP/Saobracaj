using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Common;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// „Prebaci u najavu“ (PROMPT_PrebaciUNajavu, faza 2, tačka 8): pravila prenosa tmp posla u dbo.Najava (Saobracaj.Common.NajavaIzTmp) bez baze –
    /// pet poslova iz faze 1 (1858, 1735, 1854, 2157, 2158; podaci izvađeni iz baze samo čitanjem 30.11.) – i proba upisa na kopiji posla
    /// (odluke 30.11.: bez pregleda i bez provere obaveznih polja; partner koji nedostaje = 1 Kombinovani prevoz, stanica koja nije pronađena =
    /// 424 „Nema“, posle upisa spisak za proveru)
    /// (Izvor = 'Provera') u transakciji sa ROLLBACK (samo uz CIMPROVERA_KONEKCIJA_TEST).
    /// PROMPT_PrebaciUNajavu_teretnica (8.12.2026): i prenos teretnice sa stavkama (NajavaIzTmpTeretnica / NajavaIzTmpTeretnicaUpis) – mapiranje, dolazak,
    /// odlazak, dve teretnice u grupi, grupa bez teretnice, već prebačena teretnica, neispravan broj kola, otkačena kola, redosled RB; proba na bazi sa ROLLBACK.
    /// </summary>
    [TestClass]
    public class NajavaIzTmpTests
    {
        private static readonly DateTime Prazan = new DateTime(1900, 1, 1);

        private static PredlogNajave Predlog(TmpPosaoZaNajavu p, int g, SifarnikNajave s = null) => NajavaIzTmp.Predlog(p, g, s ?? Sifarnik(), "test");

        // ------------------------------------------------------------------------------------------------ pet poslova iz faze 1

        [TestMethod]
        public void Posao1858_jedna_najava_dolazak_kontejneri_HER_SAD()
        {
            var p = Posao1858();
            var grupe = NajavaIzTmp.Grupe(p);
            Assert.AreEqual(2, grupe.Count);
            Assert.IsTrue(grupe[0].Prebacuje, "grupa 1 (CIM dolazak) se prebacuje");
            Assert.IsFalse(grupe[1].Prebacuje, "grupa 2 čeka dokument");
            StringAssert.Contains(grupe[1].Razlog, "čeka dokument");

            var s = Sifarnik();
            var n = Predlog(p, 1, s);
            Assert.AreEqual("HER-SAD86", n.BrojNajave);
            Assert.AreEqual(0, n.Voz); Assert.AreEqual(0, n.VozP);
            Assert.AreEqual(1451, n.Otpravna, "Wanne-Eickel");
            Assert.AreEqual(230, n.Uputna, "Novi Sad ranžirna = Stanica 2 (istovar)");
            Assert.AreEqual(328, n.OtpravnaGr, "ulazna granica Subotica gr.");
            Assert.AreEqual(424, n.UputnaGr, "bez izlazne granice – stanica „Nema“, ne 0 (0 = Prijepolje)");
            Assert.AreEqual(328, n.Granicna, "trenutna = mesto gde KP preuzima");
            Assert.AreEqual(1722, n.Prevoznik, "Preuzima od = CRW");
            Assert.AreEqual(3366, n.PrevoznikZa, "KP poslednji – predaje primaocu");
            Assert.AreEqual(3366, n.Primalac);
            Assert.AreEqual(1580, n.Platilac);
            Assert.AreEqual(NajavaIzTmp.KombinovaniPrevoz, n.Posiljalac, "r1 agent ne čuva – Kombinovani prevoz (1), nikad 0");
            Assert.AreEqual(1, n.TehnologijaID, "kao u ručnim najavama");
            Assert.AreEqual(NajavaIzTmp.TipUvozTranzitTovareno, n.TipPrevoza);
            Assert.AreEqual(1, n.Tovareno);
            Assert.AreEqual(1, n.ImaPovrat, "grupa 2 čeka – posao ima povratak");
            Assert.IsTrue(n.CIM, "Dokumentacija: tovarni list je stigao");
            Assert.AreEqual(1691.13m, n.Tezina, "bruto 1691,127 t – dve decimale kao kolona Najava.Tezina");
            Assert.AreEqual(1021.63m, n.NetoTezinaM);
            Assert.AreEqual(19, n.BrojKola);
            Assert.AreEqual(649.8m, n.Duzina);
            Assert.AreEqual("Sg", n.SerijaVagona);
            Assert.AreEqual(new DateTime(2026, 11, 29, 21, 0, 0), n.PredvidjenoPrimanje, "poslednji ETA za Suboticu (Subotica = Subotica gr.)");
            Assert.AreEqual(Prazan, n.PredvidjenaPredaja);
            Assert.AreEqual(Prazan, n.StvarnoPrimanje);
            Assert.AreEqual(0, n.RobaNHM, "agent nije pronašao NHM");
            StringAssert.Contains(n.Napomene["RobaNHM"], "nije pronašao NHM");
            Assert.AreEqual(1, n.Status);
            Assert.AreEqual("Iz agenta CimProvera: tmp posao 1858, grupa 1, ref. HER-SAD86", n.Komentar);
            StringAssert.StartsWith(n.PrevozniPut, "Wanne-Eickel – Novi Sad Ranžirna (Subotica gr. →", "Dopuna 1: naziv iz dbo.Stanice");
            Assert.IsTrue(n.PrevozniPut.Length <= NajavaIzTmp.MaxPrevozniPut);
            var zaProveru = NajavaIzTmp.ZaProveru(n);
            CollectionAssert.AreEqual(new[] { "Pošiljalac – upisan Kombinovani prevoz – proveriti i dopuniti (agent nema pošiljaoca (r1) za ovu grupu)",
                "NHM – prazno (agent nije pronašao NHM)", "NHM 2 – prazno" }, zaProveru, string.Join(" | ", zaProveru));
        }

        [TestMethod]
        public void Posao1735_tranzit_jedna_najava()
        {
            var p = Posao1735();
            var grupe = NajavaIzTmp.Grupe(p);
            Assert.AreEqual(1, grupe.Count, "tranzit: samo grupa 1 (grupa 2 nije potrebna)");
            Assert.IsTrue(grupe[0].Prebacuje);
            StringAssert.Contains(grupe[0].Opis, "tranzit");

            var n = Predlog(p, 1);
            Assert.AreEqual("1705", n.BrojNajave, "bez reference i broja voza – ID najave iz događaja");
            Assert.AreEqual(469, n.Otpravna, "Lukavac");
            Assert.AreEqual(1422, n.Uputna, "Chop Chop");
            Assert.AreEqual(417, n.OtpravnaGr, "Brasina gr. – po nazivu (OP_Stanice nema IzvorniID)");
            Assert.AreEqual(328, n.UputnaGr, "Subotica gr.");
            Assert.AreEqual(417, n.Granicna);
            Assert.AreEqual(2548, n.Prevoznik);
            Assert.AreEqual(1645, n.PrevoznikZa);
            Assert.AreEqual(NajavaIzTmp.KombinovaniPrevoz, n.Primalac);
            Assert.AreEqual(NajavaIzTmp.KombinovaniPrevoz, n.Platilac);
            Assert.AreEqual(NajavaIzTmp.TipUvozTranzitTovareno, n.TipPrevoza);
            Assert.AreEqual(0, n.ImaPovrat);
            Assert.AreEqual(147, n.RobaNHM, "2836 – šifra na 4 cifre");
            StringAssert.Contains(n.Napomene["RobaNHM"], "4 cifre");
            Assert.AreEqual(2051.56m, n.Tezina);
            Assert.AreEqual(26, n.BrojKola);
            Assert.AreEqual(new DateTime(2026, 11, 27, 20, 0, 0), n.PredvidjenaPredaja, "ETA Subotica = predaja na izlaznoj granici");
            Assert.AreEqual(Prazan, n.PredvidjenoPrimanje);
            StringAssert.Contains(n.Napomene["PredvidjenoPrimanje"], "drugo mesto");
            Assert.AreEqual("Lukavac – Chop Chop (Brasina gr. → Subotica gr.)", n.PrevozniPut);
            Assert.AreEqual("Iz agenta CimProvera: tmp posao 1735, grupa 1", n.Komentar);
            var zaProveru = NajavaIzTmp.ZaProveru(n);
            CollectionAssert.AreEqual(new[] { "Platilac", "Pošiljalac", "Primalac", "Predviđeno" }, zaProveru.Select(x => x.Split(' ')[0]).ToList(), string.Join(" | ", zaProveru));
            Assert.IsTrue(zaProveru.Take(3).All(x => x.Contains("upisan Kombinovani prevoz – proveriti i dopuniti")));
        }

        [TestMethod]
        public void Posao1854_dve_najave_CIM_dolazak_i_CUV_povratak()
        {
            var p = Posao1854();
            var grupe = NajavaIzTmp.Grupe(p);
            Assert.AreEqual(2, grupe.Count(g => g.Prebacuje), "CIM-CUV: dve najave");

            var n1 = Predlog(p, 1);
            Assert.AreEqual("1677", n1.BrojNajave);
            Assert.AreEqual(1504, n1.Otpravna, "Zabrze Biskupice");
            Assert.AreEqual(54, n1.Uputna, "Bor = Stanica 2");
            Assert.AreEqual(328, n1.OtpravnaGr);
            Assert.AreEqual(424, n1.UputnaGr);
            Assert.AreEqual(NajavaIzTmp.TipUvozTranzitTovareno, n1.TipPrevoza);
            Assert.AreEqual(1, n1.Tovareno);
            Assert.AreEqual(1, n1.ImaPovrat);
            Assert.AreEqual(64, n1.RobaNHM, "2704 koks");
            Assert.AreEqual(162, n1.RobaNhm2, "povratak praznih kola: 9922 → „9920 PRAZAN“");
            Assert.AreEqual(NajavaIzTmp.KombinovaniPrevoz, n1.Prevoznik, "agent nije pronašao CDC u šifarniku");
            Assert.AreEqual(2927, n1.PrevoznikZa);
            Assert.AreEqual(2927, n1.Primalac);
            Assert.AreEqual(28, n1.BrojKola);
            Assert.AreEqual(0m, n1.Tezina);
            CollectionAssert.Contains(NajavaIzTmp.ZaProveru(n1), "Bruto – prazno (agent nije pronašao bruto)");

            var n2 = Predlog(p, 2);
            Assert.AreEqual("", n2.BrojNajave, "ID najave iz događaja je za grupu 1");
            CollectionAssert.Contains(NajavaIzTmp.ZaProveru(n2), "Broj najave – prazno (nema reference ni broja voza)");
            Assert.AreEqual(54, n2.Otpravna, "Bor");
            Assert.AreEqual(1504, n2.Uputna);
            Assert.AreEqual(424, n2.OtpravnaGr);
            Assert.AreEqual(328, n2.UputnaGr);
            Assert.AreEqual(54, n2.Granicna, "grupa 2: KP preuzima na otpravnoj");
            Assert.AreEqual(NajavaIzTmp.TipPrazno, n2.TipPrevoza);
            Assert.AreEqual(0, n2.Tovareno);
            Assert.AreEqual(0, n2.ImaPovrat);
            Assert.AreEqual(162, n2.RobaNHM);
            Assert.AreEqual(0, n2.RobaNhm2);
            Assert.AreEqual(3531, n2.PrevoznikZa);
            Assert.AreEqual(NajavaIzTmp.KombinovaniPrevoz, n2.Prevoznik, "„Preuzima od“ u poslu je prevoznik grupe 1");
            Assert.AreEqual(NajavaIzTmp.KombinovaniPrevoz, n2.Primalac);
            Assert.AreEqual(37, n2.BrojKola);
            Assert.AreEqual(828.75m, n2.Tezina);
            Assert.AreEqual("Ea", n2.SerijaVagona);
            Assert.AreEqual("Iz agenta CimProvera: tmp posao 1854, grupa 2", n2.Komentar);
        }

        [TestMethod]
        public void Posao2157_grupa2_izvoz_grupa1_ceka()
        {
            var p = Posao2157();
            var grupe = NajavaIzTmp.Grupe(p);
            Assert.IsFalse(grupe.Single(g => g.Grupa == 1).Prebacuje);
            Assert.IsTrue(grupe.Single(g => g.Grupa == 2).Prebacuje);

            var n = Predlog(p, 2);
            Assert.AreEqual("279F", n.BrojNajave);
            Assert.AreEqual(142, n.Otpravna, "Zrenjanin fabrika");
            Assert.AreEqual(486, n.Uputna, "Poggio Rusco");
            Assert.AreEqual(424, n.OtpravnaGr);
            Assert.AreEqual(381, n.UputnaGr, "Šid gr.");
            Assert.AreEqual(142, n.Granicna);
            Assert.AreEqual(NajavaIzTmp.TipIzvozTovareno, n.TipPrevoza);
            Assert.AreEqual(1, n.Tovareno);
            Assert.AreEqual(0, n.ImaPovrat);
            Assert.AreEqual(1857, n.Platilac);
            Assert.AreEqual(1647, n.PrevoznikZa);
            Assert.AreEqual(NajavaIzTmp.KombinovaniPrevoz, n.Prevoznik);
            StringAssert.Contains(n.Napomene["Prevoznik"], "KP je prvi u lancu");
            Assert.AreEqual(NajavaIzTmp.KombinovaniPrevoz, n.Primalac);
            Assert.AreEqual(21, n.RobaNHM, "2306");
            Assert.AreEqual(1770.35m, n.Tezina);
            Assert.AreEqual(1231.15m, n.NetoTezinaM);
            Assert.AreEqual("Ua", n.SerijaVagona);
            Assert.AreEqual("Zrenjanin fabrika – Poggio Rusco (→ Šid gr.)", n.PrevozniPut);
        }

        [TestMethod]
        public void Posao2158_grupa2_prazna_kola_partner_bez_oznake_se_upisuje()
        {
            var p = Posao2158();
            var n = Predlog(p, 2);
            Assert.AreEqual("1721", n.BrojNajave);
            Assert.AreEqual(181, n.Otpravna, "Kruševac");
            Assert.AreEqual(1299, n.Uputna, "Louky Nad Olsi");
            Assert.AreEqual(364, n.UputnaGr, "Horgoš gr.");
            Assert.AreEqual(NajavaIzTmp.TipPrazno, n.TipPrevoza);
            Assert.AreEqual(0, n.Tovareno);
            Assert.AreEqual(162, n.RobaNHM);
            Assert.AreEqual(30, n.BrojKola);
            Assert.AreEqual(678.7m, n.Tezina);
            Assert.AreEqual(3325, n.PrevoznikZa, "partner bez oznake „Primalac“ se upisuje (postoji u šifarniku)");
            StringAssert.Contains(n.Napomene["PrevoznikZa"], "nema oznaku");
            Assert.AreEqual(NajavaIzTmp.KombinovaniPrevoz, n.Platilac);
        }

        [TestMethod]
        public void Posao1795_tranzit_bez_otpravne_stanica_Nema_i_poruka()
        {
            var p = Posao1795();
            var grupe = NajavaIzTmp.Grupe(p);
            Assert.AreEqual(1, grupe.Count(g => g.Prebacuje));
            var n = Predlog(p, 1);
            // Dopuna 1: obavezna stanica koja nije pronađena ostaje neizabrana (0) i blokira upis dok je korisnik ne izabere u potvrdi (ranije 424 „Nema“)
            Assert.AreEqual(0, n.Otpravna, "agent nije našao otpravnu – bira je korisnik");
            Assert.AreEqual(1175, n.Uputna, "Lyschitsy");
            Assert.AreEqual(328, n.OtpravnaGr, "Subotica gr. (praksa: 475 prema 21 za Suboticu)");
            Assert.AreEqual(0, n.UputnaGr, "izlazna granica nije pronađena – bira je korisnik");
            CollectionAssert.AreEquivalent(new[] { "Otpravna", "UputnaGr" }, n.StanicaNijePronadjena.ToList());
            var ex = Assert.ThrowsException<InvalidOperationException>(() => NajavaIzTmpTeretnicaUpis.UpisiGrupu(null, null, n, null, null, "test"));
            StringAssert.Contains(ex.Message, "stanica nije izabrana");
            Assert.AreEqual(328, n.Granicna);
            Assert.AreEqual(NajavaIzTmp.TipPrazno, n.TipPrevoza);
            Assert.AreEqual(162, n.RobaNHM);
            foreach (int partner in new[] { n.Posiljalac, n.Primalac, n.Prevoznik, n.PrevoznikZa, n.Platilac })
                Assert.AreEqual(NajavaIzTmp.KombinovaniPrevoz, partner);
            var zaProveru = NajavaIzTmp.ZaProveru(n);
            CollectionAssert.Contains(zaProveru, "Otpravna – stanica nije pronađena – izaberite ručno (agent nije pronašao stanicu)");
            CollectionAssert.Contains(zaProveru, "Uputna granična – stanica nije pronađena – izaberite ručno (agent nije pronašao stanicu)");
            Assert.AreEqual(5, zaProveru.Count(x => x.Contains("upisan Kombinovani prevoz")));
        }

        // ------------------------------------------------------------------------------------------------ pravila

        [TestMethod]
        public void Naziv_stanice_normalizovan()
        {
            Assert.AreEqual("SID GR", NajavaIzTmp.NormalizujNaziv("Šid gr."));
            Assert.AreEqual("SUBOTICA GR", NajavaIzTmp.NormalizujNaziv("Subotica granica"));
            Assert.AreEqual("BEOGRAD RANZIRNA A", NajavaIzTmp.NormalizujNaziv("  Beograd   ranžirna A "));
            Assert.AreEqual("DEVDELIJA", NajavaIzTmp.NormalizujNaziv("Đevđelija"));
            Assert.AreEqual("", NajavaIzTmp.NormalizujNaziv(null));
        }

        [TestMethod]
        public void Stanica_po_nazivu_IzvorniID_bira_medju_istoimenim()
        {
            var s = new SifarnikNajave();
            s.Stanice.Add(new StanicaNajave(90, "Vreoci")); s.Stanice.Add(new StanicaNajave(443, "Vreoci"));
            s.Stanice.Add(new StanicaNajave(322, "Stara Pazova")); s.Stanice.Add(new StanicaNajave(323, "Stari Popovac"));
            s.Stanice.Add(new StanicaNajave(993, "Arifiye")); s.Stanice.Add(new StanicaNajave(1128, "Arifiye"));
            s.Stanice.Add(new StanicaNajave(44, "Beograd Ranžirna"));
            s.OpStanice[91] = new OpStanicaNajave { ID = 91, Naziv = "Vreoci", IzvorniID = 90 };
            s.OpStanice[324] = new OpStanicaNajave { ID = 324, Naziv = "Stara Pazova", IzvorniID = 323 };
            s.OpStanice[985] = new OpStanicaNajave { ID = 985, Naziv = "Arifiye", IzvorniID = null };
            s.OpStanice[45] = new OpStanicaNajave { ID = 45, Naziv = "Beograd ranžirna A", IzvorniID = 44 };

            var v = NajavaIzTmp.UpariStanicu(91, s);
            Assert.AreEqual(StanjeStanice.PoIzvornomID, v.Stanje); Assert.AreEqual(90, v.ID);

            var sp = NajavaIzTmp.UpariStanicu(324, s);
            Assert.AreEqual(StanjeStanice.Jedna, sp.Stanje); Assert.AreEqual(322, sp.ID, "naziv ima prednost – IzvorniID 323 (Stari Popovac) je pogrešan");
            StringAssert.Contains(sp.Napomena, "se ne slaže");

            var a = NajavaIzTmp.UpariStanicu(985, s);
            Assert.AreEqual(StanjeStanice.ViseKandidata, a.Stanje); Assert.IsNull(a.ID); Assert.AreEqual(2, a.Kandidati.Count);

            var b = NajavaIzTmp.UpariStanicu(45, s);
            Assert.AreEqual(StanjeStanice.NijedanKandidat, b.Stanje); Assert.IsNull(b.ID);
            Assert.AreEqual(44, b.Kandidati[0].ID, "IzvorniID je prvi kandidat");

            Assert.AreEqual(StanjeStanice.Nema, NajavaIzTmp.UpariStanicu(null, s).Stanje);
        }

        [TestMethod]
        public void Stanica_koja_nije_pronadjena_je_Nema_424()
        {
            var s = Sifarnik();
            s.OpStanice[9999] = new OpStanicaNajave { ID = 9999, Naziv = "Nepostojeća stanica" };
            var p = Posao1858();
            p.OtpravnaID = 9999;
            p.Stanica1ID = null;
            var n = NajavaIzTmp.Predlog(p, 1, s, "test");
            // Dopuna 1: nije pronađena → ostaje neizabrana (0) i blokira upis dok je korisnik ne izabere (ranije 424 „Nema“)
            Assert.AreEqual(0, n.Otpravna, "nije pronađena u dbo.Stanice – bira korisnik");
            Assert.AreEqual(0, n.OtpravnaGr, "ulazna granica se očekuje, agent je nije našao");
            Assert.AreEqual(0, n.Granicna);
            Assert.AreEqual(424, n.UputnaGr, "izlazna granica se u grupi 1 ne očekuje – „Nema“ kao frmNajava");
            var zaProveru = NajavaIzTmp.ZaProveru(n);
            Assert.IsTrue(zaProveru.Any(x => x.StartsWith("Otpravna – stanica nije pronađena – izaberite ručno", StringComparison.Ordinal)), string.Join(" | ", zaProveru));
            Assert.IsTrue(zaProveru.Any(x => x.StartsWith("Otpravna granična – stanica nije pronađena", StringComparison.Ordinal)));
            Assert.IsFalse(zaProveru.Any(x => x.StartsWith("Uputna granična", StringComparison.Ordinal)), "granična koja se ne očekuje nije u poruci");

            // više istoimenih bez IzvorniID → „Nema“ (nov šifarnik: indeks naziva se pravi pri prvom traženju)
            s = Sifarnik();
            s.Stanice.Add(new StanicaNajave(5001, "Dupla")); s.Stanice.Add(new StanicaNajave(5002, "Dupla"));
            s.OpStanice[5000] = new OpStanicaNajave { ID = 5000, Naziv = "Dupla" };
            p.OtpravnaID = 5000;
            n = NajavaIzTmp.Predlog(p, 1, s, "test");
            Assert.AreEqual(0, n.Otpravna, "više istoimenih, bez prakse – nije jednoznačno, bira korisnik");
            StringAssert.Contains(n.Napomene["Otpravna"], "kandidati: 5001 Dupla, 5002 Dupla");
        }

        [TestMethod]
        public void Stanica_po_slicnom_nazivu_samo_jedan_kandidat_iste_drzave()
        {
            var s = new SifarnikNajave();
            s.Stanice.Add(new StanicaNajave(10, "Mali Krivalj", "SRB"));
            s.Stanice.Add(new StanicaNajave(11, "Vilovo Gardinovci", "SRB"));
            s.Stanice.Add(new StanicaNajave(12, "Subotica Fabrika", "HU"));
            s.Stanice.Add(new StanicaNajave(14, "Novi Banovci", "SRB")); s.Stanice.Add(new StanicaNajave(15, "Novi Banovca", "SRB"));
            s.Stanice.Add(new StanicaNajave(16, "odv. skr. 53 Požega", "SRB"));
            s.OpStanice[1] = new OpStanicaNajave { ID = 1, Naziv = "Mali Krivelj", Drzava = "SRB" };
            s.OpStanice[2] = new OpStanicaNajave { ID = 2, Naziv = "Vilovo/Gardinovci", Drzava = "SRB" };
            s.OpStanice[3] = new OpStanicaNajave { ID = 3, Naziv = "Subotica Fabrik", Drzava = "BA" };
            s.OpStanice[4] = new OpStanicaNajave { ID = 4, Naziv = "Novi Banovc", Drzava = "SRB" };
            s.OpStanice[5] = new OpStanicaNajave { ID = 5, Naziv = "Odv. skr. 54 Požega", Drzava = "SRB" };
            s.OpStanice[6] = new OpStanicaNajave { ID = 6, Naziv = "Mali Krivelj", Drzava = "" };

            var a = NajavaIzTmp.UpariStanicu(1, s);
            Assert.AreEqual(StanjeStanice.PoSlicnomNazivu, a.Stanje); Assert.AreEqual(10, a.ID);
            StringAssert.Contains(a.Napomena, "Mali Krivelj → Mali Krivalj");
            Assert.AreEqual(11, NajavaIzTmp.UpariStanicu(2, s).ID, "„/“ i razmak – 0,94");
            Assert.IsNull(NajavaIzTmp.UpariStanicu(3, s).ID, "druga država");
            Assert.AreEqual(StanjeStanice.NijedanKandidat, NajavaIzTmp.UpariStanicu(4, s).Stanje, "dva slična kandidata – nije jednoznačno");
            Assert.IsNull(NajavaIzTmp.UpariStanicu(5, s).ID, "različiti brojevi u nazivu");
            Assert.IsNull(NajavaIzTmp.UpariStanicu(6, s).ID, "nepoznata država – bez sličnog naziva");
            Assert.AreEqual(0, NajavaIzTmp.Slicnost("Odv. skr. 54 Požega", "odv. skr. 53 Požega"));

            // u najavi: ID po sličnom nazivu + poruka „X → Y – proveriti“
            var p = new TmpPosaoZaNajavu { ID = 1, VrstaPosla = "DOMACI", StanjeGrupe1 = "STIGLA", OtpravnaID = 1, UputnaID = 2 };
            var n = NajavaIzTmp.Predlog(p, 1, s, "test");
            Assert.AreEqual(10, n.Otpravna);
            CollectionAssert.Contains(NajavaIzTmp.ZaProveru(n), "Otpravna – stanica po sličnom nazivu: Mali Krivelj → Mali Krivalj – proveriti");
        }

        [TestMethod]
        public void NHM_tarifa_u_sifarnik_najave()
        {
            var s = new SifarnikNajave();
            s.TmpNhmKod8[1] = "73260000"; s.TmpNhmKod8[2] = "28151200"; s.TmpNhmKod8[3] = "10019900"; s.TmpNhmKod8[4] = "99220000"; s.TmpNhmKod8[5] = "55555555";
            s.Nhm[10] = "7326 00 00"; s.Nhm[11] = "7326"; s.Nhm[20] = "2815 12"; s.Nhm[21] = "2815"; s.Nhm[30] = "1001"; s.Nhm[6] = "9922 00"; s.Nhm[162] = "9920"; s.Nhm[267] = "9943/9944";
            string nap;
            Assert.AreEqual(10, NajavaIzTmp.MapirajNhm(1, s, out nap)); Assert.AreEqual("", nap);
            Assert.AreEqual(20, NajavaIzTmp.MapirajNhm(2, s, out nap));
            Assert.AreEqual(30, NajavaIzTmp.MapirajNhm(3, s, out nap)); StringAssert.Contains(nap, "4 cifre");
            Assert.AreEqual(162, NajavaIzTmp.MapirajNhm(4, s, out nap), "prazna kola kao u ručnim najavama: 9920 PRAZAN");
            Assert.AreEqual(0, NajavaIzTmp.MapirajNhm(5, s, out nap)); StringAssert.Contains(nap, "nije u šifarniku");
            Assert.AreEqual(0, NajavaIzTmp.MapirajNhm(null, s, out nap));
        }

        [TestMethod]
        public void Vec_prebacena_grupa_se_ne_prebacuje_ponovo_a_druga_moze()
        {
            var p = Posao1854();
            p.NajavaID1 = 261800;
            var g = NajavaIzTmp.Grupe(p);
            Assert.IsFalse(g[0].Prebacuje);
            Assert.AreEqual("već prebačeno: najava 261800", g[0].Razlog);
            Assert.AreEqual(261800, g[0].NajavaID);
            Assert.IsTrue(g[1].Prebacuje, "delimično: grupa 2 se prebacuje kasnije");
        }

        [TestMethod]
        public void Isto_mesto_stanica_i_njena_granicna()
        {
            var s = Sifarnik();
            Assert.IsTrue(NajavaIzTmp.IstoMesto(328, 329, s), "Subotica i Subotica gr.");
            Assert.IsTrue(NajavaIzTmp.IstoMesto(329, 329, s));
            Assert.IsFalse(NajavaIzTmp.IstoMesto(328, 382, s));
            Assert.IsFalse(NajavaIzTmp.IstoMesto(null, 329, s));
        }

        [TestMethod]
        public void Zapis_TL_iz_JSON_agenta()
        {
            var l = NajavaIzTmpBaza.ListIzJsona("{\"k\":\"r62:1\",\"o\":\"CUV\",\"p\":true,\"n4\":\"9922\",\"bk\":37,\"kola\":[\"p\"],\"sm\":2,\"vl\":\"ODLAZAK\",\"pov\":false}");
            Assert.AreEqual("CUV", l.Obrazac); Assert.IsTrue(l.Prazna); Assert.AreEqual(2, l.Smer); Assert.AreEqual("ODLAZAK", l.VrstaLista); Assert.AreEqual(2, l.GrupaPosla);
            var star = NajavaIzTmpBaza.ListIzJsona("{\"o\":\"CIM\",\"p\":false}");
            Assert.AreEqual(1, star.GrupaPosla, "stari zapis bez smera: puna kola = grupa 1");
        }

        [TestMethod]
        public void Spisak_za_proveru_posle_upisa_bez_blokiranja()
        {
            var n = new PredlogNajave { TrebaPrimanje = true, Tovareno = 0, Posiljalac = 1, Platilac = 1 };
            n.PartnerKP.Add("Posiljalac"); n.PartnerKP.Add("Platilac");
            n.StanicaNijePronadjena.Add("Uputna");
            var l = NajavaIzTmp.ZaProveru(n);
            CollectionAssert.Contains(l, "Platilac – upisan Kombinovani prevoz – proveriti i dopuniti");
            CollectionAssert.Contains(l, "Pošiljalac – upisan Kombinovani prevoz – proveriti i dopuniti");
            CollectionAssert.Contains(l, "Uputna – stanica nije pronađena – izaberite ručno");
            foreach (string o in new[] { "Broj najave", "NHM", "Bruto", "Broj kola", "Dužina", "Serija", "Predviđeno primanje" })
                CollectionAssert.Contains(l, o + " – prazno");
            Assert.IsFalse(l.Any(x => x.StartsWith("Neto", StringComparison.Ordinal)), "prazna kola: neto 0 nije prazno polje");
            Assert.IsFalse(l.Any(x => x.StartsWith("Predviđena predaja", StringComparison.Ordinal)), "grupa bez predaje");
            Assert.IsFalse(l.Any(x => x.StartsWith("NHM 2", StringComparison.Ordinal)), "bez povratka");
        }

        // ------------------------------------------------------------------------------------------------ proba upisa (ROLLBACK)

        private static string KonekcijaTest()
        {
            var k = Environment.GetEnvironmentVariable("CIMPROVERA_KONEKCIJA_TEST");
            if (string.IsNullOrEmpty(k)) Assert.Inconclusive("Nema CIMPROVERA_KONEKCIJA_TEST – proba upisa najave se ne izvršava.");
            return k;
        }

        private static object Skalar(SqlConnection c, SqlTransaction tx, string sql, params object[] arg)
        {
            using (var cmd = new SqlCommand(sql, c, tx))
            {
                for (int i = 0; i + 1 < arg.Length; i += 2) cmd.Parameters.AddWithValue((string)arg[i], arg[i + 1]);
                var v = cmd.ExecuteScalar();
                return v is DBNull ? null : v;
            }
        }

        /// <summary>
        /// Kopija posla 1858 (Izvor = 'Provera') → upis grupe 1 u dbo.Najava (InsertNajava + NajavaLog + veza i istorija kada postoji OP_927),
        /// ponovni upis iste grupe se odbija, sve u transakciji sa ROLLBACK – posle testa u bazi nema nove najave ni loga.
        /// </summary>
        [TestMethod]
        public void Upis_na_kopiji_posla_u_transakciji_sa_rollback()
        {
            string k = KonekcijaTest();
            int maxPre, maxLogPre, novaNajava = 0;
            bool bezVeze = false;
            using (var c = new SqlConnection(k))
            {
                c.Open();
                Skalar(c, null, "SET ARITHABORT ON");   // compat 80: upis u planiranje.tmpJobs (kao Db.Open u aplikaciji)
                maxPre = Convert.ToInt32(Skalar(c, null, "SELECT ISNULL(MAX(ID), 0) FROM dbo.Najava"));
                maxLogPre = Convert.ToInt32(Skalar(c, null, "SELECT ISNULL(MAX(LogID), 0) FROM dbo.NajavaLog"));
                var tx = c.BeginTransaction();
                try
                {
                    if (Skalar(c, tx, "SELECT ID FROM planiranje.tmpJobs WHERE ID = 1858") == null) Assert.Inconclusive("Nema posla 1858.");
                    bool saVezom = NajavaIzTmpBaza.ImaVezu(c, tx);
                    // kopija posla (sve kolone osim ID, RowVer i veze) sa Izvor = 'Provera'
                    var kolone = new List<string>();
                    using (var cmd = new SqlCommand("SELECT name FROM sys.columns WHERE object_id = OBJECT_ID('planiranje.tmpJobs') AND is_identity = 0 AND is_computed = 0 " +
                        "AND TYPE_NAME(system_type_id) <> 'timestamp' AND name NOT IN ('Izvor', 'KljucPosiljke', 'Referenca', 'NajavaID1', 'NajavaID2') ORDER BY column_id", c, tx))
                    using (var r = cmd.ExecuteReader()) while (r.Read()) kolone.Add("[" + r.GetString(0) + "]");
                    string lista = string.Join(", ", kolone);
                    int kopija = Convert.ToInt32(Skalar(c, tx, "INSERT planiranje.tmpJobs (" + lista + ", Izvor, KljucPosiljke, Referenca) OUTPUT INSERTED.ID SELECT " + lista +
                        ", 'Provera', N'test-najava:' + CONVERT(nvarchar(36), NEWID()), N'TEST-NAJAVA' FROM planiranje.tmpJobs WHERE ID = 1858"));

                    var s = NajavaIzTmpBaza.Sifarnik(c, tx);
                    var p = NajavaIzTmpBaza.Posao(c, tx, kopija);
                    Assert.AreEqual("Provera", p.Izvor);
                    var n = NajavaIzTmp.Predlog(p, 1, s, "test-najava");
                    Assert.AreEqual(NajavaIzTmp.KombinovaniPrevoz, n.Posiljalac, "pošiljalac – Kombinovani prevoz, upis se ne blokira");

                    novaNajava = NajavaIzTmpUpis.Upisi(c, tx, n, "test-najava", saVezom);
                    Assert.AreEqual(maxPre + 1, novaNajava, "ID = MAX + 1 (procedura), pročitan u istoj vezi");
                    Assert.AreEqual("TEST-NAJAVA", Convert.ToString(Skalar(c, tx, "SELECT RTRIM(BrojNajave) FROM dbo.Najava WHERE ID = @id", "@id", novaNajava)));
                    Assert.AreEqual(n.Otpravna, Convert.ToInt32(Skalar(c, tx, "SELECT Otpravna FROM dbo.Najava WHERE ID = @id", "@id", novaNajava)));
                    Assert.AreEqual(n.Tezina, Convert.ToDecimal(Skalar(c, tx, "SELECT Tezina FROM dbo.Najava WHERE ID = @id", "@id", novaNajava)));
                    Assert.AreEqual(1, Convert.ToInt32(Skalar(c, tx, "SELECT Status FROM dbo.Najava WHERE ID = @id", "@id", novaNajava)));
                    Assert.AreEqual(1, Convert.ToInt32(Skalar(c, tx, "SELECT Posiljalac FROM dbo.Najava WHERE ID = @id", "@id", novaNajava)));
                    Assert.AreEqual(1, Convert.ToInt32(Skalar(c, tx, "SELECT TehnologijaID FROM dbo.Najava WHERE ID = @id", "@id", novaNajava)));
                    Assert.AreEqual(1, Convert.ToInt32(Skalar(c, tx, "SELECT COUNT(*) FROM dbo.Najava n JOIN dbo.Partnerji a ON a.PaSifra = n.Posiljalac JOIN dbo.Partnerji b ON b.PaSifra = n.Primalac " +
                        "JOIN dbo.stanice so ON so.ID = n.Otpravna JOIN dbo.stanice su ON su.ID = n.Uputna JOIN dbo.stanice sg ON sg.ID = n.Granicna WHERE n.ID = @id", "@id", novaNajava)),
                        "najava je vidljiva na listi frmNajava (INNER JOIN partnera i stanica)");
                    StringAssert.StartsWith(Convert.ToString(Skalar(c, tx, "SELECT Komentar FROM dbo.Najava WHERE ID = @id", "@id", novaNajava)), "Iz agenta CimProvera: tmp posao " + kopija + ", grupa 1");
                    Assert.AreEqual("Unos novog zapisa", Convert.ToString(Skalar(c, tx, "SELECT RTRIM(Akcija) FROM dbo.NajavaLog WHERE ID = @id", "@id", novaNajava)), "NajavaLog kao kod ručnog unosa");
                    if (saVezom)
                    {
                        Assert.AreEqual(novaNajava, Convert.ToInt32(Skalar(c, tx, "SELECT NajavaID1 FROM planiranje.tmpJobs WHERE ID = @id", "@id", kopija)));
                        Assert.AreEqual(1, Convert.ToInt32(Skalar(c, tx, "SELECT COUNT(*) FROM planiranje.tmpJobsIstorija WHERE JobID = @id AND Razlog = 'PREBACENO_U_NAJAVU'", "@id", kopija)));
                    }
                    // ista grupa ponovo – odbija se (veza u tmpJobs ili najava sa istim komentarom)
                    var ex = Assert.ThrowsException<InvalidOperationException>(() => NajavaIzTmpUpis.Upisi(c, tx, n, "test-najava", saVezom));
                    StringAssert.Contains(ex.Message, "već");
                    bezVeze = !saVezom;
                }
                finally { tx.Rollback(); }
            }
            using (var c = new SqlConnection(k))
            {
                c.Open();
                Assert.AreEqual(maxPre, Convert.ToInt32(Skalar(c, null, "SELECT ISNULL(MAX(ID), 0) FROM dbo.Najava")), "posle ROLLBACK nema nove najave");
                Assert.AreEqual(maxLogPre, Convert.ToInt32(Skalar(c, null, "SELECT ISNULL(MAX(LogID), 0) FROM dbo.NajavaLog")), "posle ROLLBACK nema novog loga");
                Assert.AreEqual(0, Convert.ToInt32(Skalar(c, null, "SELECT COUNT(*) FROM dbo.Najava WHERE RTRIM(BrojNajave) = 'TEST-NAJAVA' OR Korisnik = 'test-najava'")));
                Assert.AreEqual(0, Convert.ToInt32(Skalar(c, null, "SELECT COUNT(*) FROM planiranje.tmpJobs WHERE Referenca = N'TEST-NAJAVA'")));
            }
            if (bezVeze) Assert.Inconclusive("Najava " + novaNajava + " i log upisani i poništeni (ROLLBACK proveren); veza nazad nije proverena – OP_927 još nije pokrenut.");
        }

        // ------------------------------------------------------------------------------------------------ podaci (faza 1, samo čitanje, 30.11.2026)

        private static SifarnikNajave Sifarnik()
        {
            var s = new SifarnikNajave();
            // Dopuna 1 – praksa: izbori stanica u poslednjih 650 ručnih najava i teretnica (baza, samo čitanje 8.12.2026)
            foreach (var x in new[] { (328, 475), (118, 143), (225, 45), (273, 35), (1365, 32), (369, 30), (1083, 25), (327, 21), (276, 16), (26, 15), (1056, 15), (412, 12), (1059, 3) })
            { s.PraksaGranica[x.Item1] = x.Item2; s.PraksaStanica[x.Item1] = x.Item2; }
            s.Stanice.Add(new StanicaNajave(54, "Bor"));
            s.Stanice.Add(new StanicaNajave(142, "Zrenjanin fabrika"));
            s.Stanice.Add(new StanicaNajave(181, "Kruševac"));
            s.Stanice.Add(new StanicaNajave(230, "Novi Sad Ranžirna"));
            s.Stanice.Add(new StanicaNajave(327, "Subotica"));
            s.Stanice.Add(new StanicaNajave(328, "Subotica gr."));
            s.Stanice.Add(new StanicaNajave(364, "Horgoš gr."));
            s.Stanice.Add(new StanicaNajave(381, "Šid gr."));
            s.Stanice.Add(new StanicaNajave(417, "Brasina gr."));
            s.Stanice.Add(new StanicaNajave(424, "Nema"));
            s.Stanice.Add(new StanicaNajave(469, "Lukavac"));
            s.Stanice.Add(new StanicaNajave(486, "Poggio Rusco"));
            s.Stanice.Add(new StanicaNajave(1299, "Louky Nad Olsi"));
            s.Stanice.Add(new StanicaNajave(1422, "Chop Chop"));
            s.Stanice.Add(new StanicaNajave(1451, "Wanne-Eickel"));
            s.Stanice.Add(new StanicaNajave(1504, "ZABRZE BISKUPICE"));
            s.OpStanice[55] = new OpStanicaNajave { ID = 55, Naziv = "Bor", IzvorniID = 54 };
            s.OpStanice[143] = new OpStanicaNajave { ID = 143, Naziv = "Zrenjanin fabrika", IzvorniID = 142 };
            s.OpStanice[182] = new OpStanicaNajave { ID = 182, Naziv = "Kruševac", IzvorniID = 181 };
            s.OpStanice[231] = new OpStanicaNajave { ID = 231, Naziv = "Novi Sad ranžirna", IzvorniID = 230 };
            s.OpStanice[328] = new OpStanicaNajave { ID = 328, Naziv = "Subotica", IzvorniID = 327 };
            s.OpStanice[329] = new OpStanicaNajave { ID = 329, Naziv = "Subotica gr.", IzvorniID = 328 };
            s.OpStanice[365] = new OpStanicaNajave { ID = 365, Naziv = "Horgoš gr.", IzvorniID = 364 };
            s.OpStanice[382] = new OpStanicaNajave { ID = 382, Naziv = "Šid gr.", IzvorniID = 381 };
            s.OpStanice[463] = new OpStanicaNajave { ID = 463, Naziv = "Lukavac", IzvorniID = 469 };
            s.OpStanice[480] = new OpStanicaNajave { ID = 480, Naziv = "Poggio Rusco", IzvorniID = 486 };
            s.OpStanice[1290] = new OpStanicaNajave { ID = 1290, Naziv = "Louky Nad Olsi", IzvorniID = 1299 };
            s.OpStanice[1413] = new OpStanicaNajave { ID = 1413, Naziv = "Chop Chop", IzvorniID = 1422 };
            s.OpStanice[1442] = new OpStanicaNajave { ID = 1442, Naziv = "Wanne-Eickel", IzvorniID = 1451 };
            s.OpStanice[1495] = new OpStanicaNajave { ID = 1495, Naziv = "ZABRZE BISKUPICE", IzvorniID = 1504 };
            s.OpStanice[1623] = new OpStanicaNajave { ID = 1623, Naziv = "Brasina gr.", IzvorniID = null };
            s.TmpNhmKod8[15476] = "23063000";
            s.TmpNhmKod8[15728] = "27040000";
            s.TmpNhmKod8[16086] = "28360000";
            s.TmpNhmKod8[24794] = "99220000";
            s.Nhm[6] = "9922 00";
            s.Nhm[21] = "2306";
            s.Nhm[64] = "2704";
            s.Nhm[147] = "2836";
            s.Nhm[162] = "9920";
            s.Serije.Add("Ea");
            s.Serije.Add("Sg");
            s.Serije.Add("Ua");
            s.Partneri[1574] = "VTG RAIL LOGISTICS AUSTRIA GMBH"; s.OznakaPosiljalac.Add(1574); s.OznakaPrevoznik.Add(1574); s.OznakaPrimalac.Add(1574);
            s.Partneri[1580] = "BUDAMAR LOGISTICS, a.s."; s.OznakaPosiljalac.Add(1580); s.OznakaPrevoznik.Add(1580); s.OznakaPrimalac.Add(1580);
            s.Partneri[1645] = "TRAIN HUNGARY Magánvasút Kft."; s.OznakaPosiljalac.Add(1645); s.OznakaPrevoznik.Add(1645); s.OznakaPrimalac.Add(1645);
            s.Partneri[1647] = "HŽ CARGO DOO"; s.OznakaPosiljalac.Add(1647); s.OznakaPrevoznik.Add(1647); s.OznakaPrimalac.Add(1647);
            s.Partneri[1722] = "CENTRAL RAILWAYS A.S. CRW"; s.OznakaPosiljalac.Add(1722); s.OznakaPrevoznik.Add(1722); s.OznakaPrimalac.Add(1722);
            s.Partneri[1857] = "EUROLOGSYSTEM DOO"; s.OznakaPosiljalac.Add(1857); s.OznakaPrevoznik.Add(1857); s.OznakaPrimalac.Add(1857);
            s.Partneri[2548] = "ŽFBH"; s.OznakaPosiljalac.Add(2548); s.OznakaPrevoznik.Add(2548); s.OznakaPrimalac.Add(2548);
            s.Partneri[2927] = "Lider-Pro"; s.OznakaPosiljalac.Add(2927); s.OznakaPrevoznik.Add(2927); s.OznakaPrimalac.Add(2927);
            s.Partneri[3325] = "CD Cargo Hungary Kft.";
            s.Partneri[3366] = "DP WORLD"; s.OznakaPosiljalac.Add(3366); s.OznakaPrevoznik.Add(3366); s.OznakaPrimalac.Add(3366);
            s.Partneri[3531] = "FORTRACK RAIL KFT"; s.OznakaPosiljalac.Add(3531); s.OznakaPrevoznik.Add(3531); s.OznakaPrimalac.Add(3531);
            s.Stanice.Add(new StanicaNajave(1175, "Lyschitsy"));
            s.OpStanice[1166] = new OpStanicaNajave { ID = 1166, Naziv = "Lyschitsy", IzvorniID = 1175 };
            // partneri iz ranije najave HER-SAD (261748)
            s.Partneri[3493] = "CTH CONTAINER TERMINAL HERNE GMBH"; s.OznakaPosiljalac.Add(3493); s.OznakaPrevoznik.Add(3493); s.OznakaPrimalac.Add(3493);
            s.Partneri[3355] = "BUDAMAR SOUTH, s.r.o."; s.OznakaPosiljalac.Add(3355); s.OznakaPrevoznik.Add(3355); s.OznakaPrimalac.Add(3355);
            return s;
        }

        private static TmpPosaoZaNajavu Posao2157()
        {
            var p = new TmpPosaoZaNajavu
            {
                ID = 2157, Referenca = "279F", VrstaPosla = "NEPOTPUN", StanjeGrupe1 = "CEKA", StanjeGrupe2 = "STIGLA", Izvor = "Agent",
                PlatilacID = 1857, PredajeOperateruID = 1647, OtpravnaID = 143, UputnaID = 480, Stanica2ID = 143, Stanica3ID = 382, NHM2 = 15476,
                BrojKola2 = 27, Bruto2 = 1770.35m, Neto2 = 1231.15m, Tara2 = 539.2m, Duzina2 = 410m, SerijaKola2 = "Ua",
            };
            p.Listovi.Add(new TmpListZaNajavu { Obrazac = "CIM", Prazna = false, Smer = 2, VrstaLista = "ODLAZAK" });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 5252, Tip = "BROJ_VOZA", MestoID = null, Vreme = null, Vrednost = "279", Grupa = null });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 5254, Tip = "BROJ_VOZA", MestoID = null, Vreme = null, Vrednost = "279", Grupa = null });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 5255, Tip = "BROJ_VOZA", MestoID = null, Vreme = null, Vrednost = "279", Grupa = null });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 5251, Tip = "ID_NAJAVE", MestoID = null, Vreme = null, Vrednost = "1715", Grupa = 2 });
            return p;
        }

        private static TmpPosaoZaNajavu Posao1735()
        {
            var p = new TmpPosaoZaNajavu
            {
                ID = 1735, Referenca = null, VrstaPosla = "TRANZIT", StanjeGrupe1 = "STIGLA", StanjeGrupe2 = "NIJE_POTREBNA", Izvor = "Agent",
                PreuzimaOdID = 2548, PredajeOperateruID = 1645, OtpravnaID = 463, UputnaID = 1413, Stanica1ID = 1623, Stanica3ID = 329, NHM1 = 16086,
                BrojKola1 = 26, Bruto1 = 2051.56m, Neto1 = 1432.86m, Tara1 = 618.7m, Duzina1 = 364m, SerijaKola1 = "Ea",
            };
            p.Listovi.Add(new TmpListZaNajavu { Obrazac = "CIM", Prazna = false, Smer = 1, VrstaLista = "TRANZIT" });
            p.Listovi.Add(new TmpListZaNajavu { Obrazac = "CIM", Prazna = false, Smer = 1, VrstaLista = "TRANZIT" });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 4289, Tip = "ETA", MestoID = 328, Vreme = new DateTime(2026, 11, 27, 20, 0, 0), Vrednost = "", Grupa = null });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 4290, Tip = "ETA", MestoID = 328, Vreme = new DateTime(2026, 11, 27, 20, 0, 0), Vrednost = "", Grupa = null });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 4277, Tip = "ID_NAJAVE", MestoID = null, Vreme = null, Vrednost = "1705", Grupa = 1 });
            return p;
        }

        private static TmpPosaoZaNajavu Posao1854()
        {
            var p = new TmpPosaoZaNajavu
            {
                ID = 1854, Referenca = null, VrstaPosla = "CIM-CUV", StanjeGrupe1 = "STIGLA", StanjeGrupe2 = "STIGLA", Izvor = "Agent",
                PlatilacID = 1574, PredajeOperateruID = 3531, PredajePartneruID = 2927, OtpravnaID = 1495, UputnaID = 1495, Stanica1ID = 329,
                Stanica2ID = 55, Stanica3ID = 329, NHM1 = 15728, NHM2 = 24794, BrojKola1 = 28, BrojKola2 = 37, Bruto2 = 828.75m, Neto2 = 0m,
                Tara2 = 828.75m, Duzina2 = 518m, SerijaKola1 = "L", SerijaKola2 = "Ea",
            };
            p.Listovi.Add(new TmpListZaNajavu { Obrazac = "CIM", Prazna = false, Smer = 1, VrstaLista = "DOLAZAK" });
            p.Listovi.Add(new TmpListZaNajavu { Obrazac = "CUV", Prazna = true, Smer = 2, VrstaLista = "ODLAZAK" });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 4270, Tip = "ID_NAJAVE", MestoID = null, Vreme = null, Vrednost = "1677", Grupa = 1 });
            return p;
        }

        private static TmpPosaoZaNajavu Posao1858()
        {
            var p = new TmpPosaoZaNajavu
            {
                ID = 1858, Referenca = "HER-SAD86", VrstaPosla = "NEPOTPUN", StanjeGrupe1 = "STIGLA", StanjeGrupe2 = "CEKA", Izvor = "Agent",
                PlatilacID = 1580, PreuzimaOdID = 1722, PredajePartneruID = 3366, OtpravnaID = 1442, UputnaID = 231, Stanica1ID = 329,
                Stanica2ID = 231, BrojKola1 = 19, Bruto1 = 1691.127m, Neto1 = 1021.627m, Tara1 = 669.5m, Duzina1 = 649.8m, SerijaKola1 = "Sg",
            };
            p.Listovi.Add(new TmpListZaNajavu { Obrazac = "CIM", Prazna = false, Smer = 1, VrstaLista = "DOLAZAK" });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 5257, Tip = "BROJ_AVIZE", MestoID = null, Vreme = null, Vrednost = "45683/28", Grupa = 1 });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 5688, Tip = "BROJ_AVIZE", MestoID = null, Vreme = null, Vrednost = "45683/28", Grupa = null });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 4744, Tip = "BROJ_VOZA", MestoID = null, Vreme = null, Vrednost = "HER-SAD86", Grupa = null });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 5258, Tip = "BROJ_VOZA", MestoID = null, Vreme = null, Vrednost = "HER-SAD86", Grupa = 1 });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 5689, Tip = "BROJ_VOZA", MestoID = null, Vreme = null, Vrednost = "HER-SAD86", Grupa = null });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 5708, Tip = "BROJ_VOZA", MestoID = null, Vreme = null, Vrednost = "HER-SAD86", Grupa = null });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 5260, Tip = "DOLAZAK", MestoID = 328, Vreme = null, Vrednost = "", Grupa = 1 });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 5690, Tip = "DOLAZAK", MestoID = 328, Vreme = new DateTime(2026, 11, 30, 5, 20, 0), Vrednost = "", Grupa = null });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 5259, Tip = "ETA", MestoID = 328, Vreme = new DateTime(2026, 11, 29, 10, 0, 0), Vrednost = "", Grupa = 1 });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 5682, Tip = "ETA", MestoID = 328, Vreme = new DateTime(2026, 11, 29, 21, 0, 0), Vrednost = "", Grupa = null });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 5247, Tip = "ID_NAJAVE", MestoID = null, Vreme = null, Vrednost = "1744", Grupa = null });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 5248, Tip = "ID_NAJAVE", MestoID = null, Vreme = null, Vrednost = "1744", Grupa = null });
            return p;
        }

        private static TmpPosaoZaNajavu Posao2158()
        {
            var p = new TmpPosaoZaNajavu
            {
                ID = 2158, Referenca = null, VrstaPosla = "NEPOTPUN", StanjeGrupe1 = "CEKA", StanjeGrupe2 = "STIGLA", Izvor = "Agent",
                PredajeOperateruID = 3325, OtpravnaID = 182, UputnaID = 1290, Stanica2ID = 182, Stanica3ID = 365, NHM2 = 24794, BrojKola2 = 30,
                Bruto2 = 678.7m, Neto2 = 0m, Tara2 = 678.7m, Duzina2 = 420.88m, SerijaKola2 = "Ea",
            };
            p.Listovi.Add(new TmpListZaNajavu { Obrazac = "CUV", Prazna = true, Smer = 2, VrstaLista = "ODLAZAK" });
            p.Dogadjaji.Add(new TmpDogadjajZaNajavu { ID = 5275, Tip = "ID_NAJAVE", MestoID = null, Vreme = null, Vrednost = "1721", Grupa = 2 });
            return p;
        }

        private static TmpPosaoZaNajavu Posao1795()
        {
            var p = new TmpPosaoZaNajavu
            {
                ID = 1795, Referenca = null, VrstaPosla = "TRANZIT", StanjeGrupe1 = "STIGLA", StanjeGrupe2 = "NIJE_POTREBNA", Izvor = "Agent",
                UputnaID = 1166, Stanica1ID = 329, NHM1 = 24794, Neto1 = 0m,
            };
            p.Listovi.Add(new TmpListZaNajavu { Obrazac = "CUV", Prazna = true, Smer = 1, VrstaLista = "TRANZIT" });
            return p;
        }


        // ================================================================================================ teretnica (PROMPT_PrebaciUNajavu_teretnica)
        // Podaci stvarnih poslova 3701 (dolazak), 3699 (odlazak), 3698 (tranzit, dve teretnice) izvađeni iz baze samo čitanjem 8.12.2026.

        private static readonly DateTime Sada = new DateTime(2026, 12, 8, 14, 0, 0);
        private const int PraznaStanica = 1072;

        private static SifarnikNajave SifarnikTeretnica()
        {
            var s = Sifarnik();
            // dbo.Stanice (ID, Opis, Drzava, Kod) kao u bazi 8.12.2026 – i stanice istog naziva koje dugme NE sme da izabere (Niš / Niš ranžirna, Prijepolje …)
            foreach (var x in new[] { (117, "Dimitrovgrad", "SRB", "124990"), (118, "Dimitrovgrad gr.", "SRB", "124982"), (571, "Dimitrovgrad Jug", "BG", "149013"),
                (369, "Crveni Krst", "SRB", "125550"), (1083, "Luleburgaz", "TR", "75 085423"), (533, "Kapikule", "TR", "0703"),
                (224, "Niš", "SRB", "125518"), (225, "Niš ranžirna", "SRB", "126011"), (226, "Niška Banja", "SRB", "124040"),
                (276, "Prijepolje Teretna", "SRB", "157123"), (1365, "Prijepolje gr.", "SRB", "15712-3"), (803, "Prijepolje", "SRB", ""), (0, "Prijepolje", "AU", "54 343624"),
                (26, "Bar", "MNE", "310805"), (1059, "Thriasio", "GR", "73020222"), (1056, "SINDOS", "GR", "7355119"),
                (272, "Preševo", "SRB", "110270"), (273, "Preševo gr.", "SRB", "110288"), (398, "Subotica Teretna", "SRB", ""), (445, "Kelebia", "HU", ""),
                (412, "Sajószentpéter", "HU", "") })
                s.Stanice.Add(new StanicaNajave(x.Item1, x.Item2, x.Item3, x.Item4));
            // planiranje.OP_Stanice – samo naziv koji agent upisuje u posao
            foreach (var x in new[] { (119, "Dimitrovgrad gr.", "SRB"), (370, "Crveni Krst", "SRB"), (1074, "Luleburgaz", "TR"), (225, "Niš", "SRB"), (277, "Prijepolje teretna", "SRB"),
                (27, "Bar", "MNE"), (1051, "Thriasio", "GR"), (274, "Preševo gr.", "SRB"), (412, "Sajószentpéter", "HU") })
                s.OpStanice[x.Item1] = new OpStanicaNajave { ID = x.Item1, Naziv = x.Item2, Drzava = x.Item3 };
            s.Stanice.Add(new StanicaNajave(PraznaStanica, "", "SRB"));
            return s;
        }

        private static TmpStavkaZaTeretnicu St(int id, int rb, string kola, decimal? tara, decimal? neto, string serija = "E", decimal? os = 4m, decimal? du = 15.8m, string vrnp = "2702", string dok = null, string rid = null, int? otk = null)
            => new TmpStavkaZaTeretnicu { ID = id, RB = rb, BrojKola = kola, Serija = serija, BrojOsovina = os, Duzina = du, Tara = tara, Neto = neto, G = 0m, P = 0m, R = 0m, RR = 0m, RucKoc = 0m, VRNP = vrnp, Dokument = dok, RID = rid, Otkacena = otk };

        /// <summary>Posao 3701: dolazak Luleburgaz → Dimitrovgrad gr. → Crveni Krst, 14 kola (teretnica 3620; prva kola bez dužine).</summary>
        private static TmpPosaoZaNajavu Posao3701(out List<TmpTeretnicaZaNajavu> ter)
        {
            var p = new TmpPosaoZaNajavu { ID = 3701, VrstaPosla = "NEPOTPUN", StanjeGrupe1 = "STIGLA", StanjeGrupe2 = "CEKA", Izvor = "Agent", OtpravnaID = 1074, UputnaID = 370, Stanica1ID = 119, Stanica2ID = 370, BrojKola1 = 14, Neto1 = 850.02m };
            p.Listovi.Add(new TmpListZaNajavu { Obrazac = "CIM", Smer = 1 });
            var t = new TmpTeretnicaZaNajavu { ID = 3620, Grupa = 1, StanicaOd = 119, StanicaDo = 370 };
            string[] kola = { "31755379593-9", "31755379517-8", "31755379501-2", "31755379286-0", "31755379768-7", "31755379653-1", "31755379382-7", "31755379656-4", "31755379254-8", "31755379873-5", "31755379331-4", "31755379648-1", "31755379355-3", "31755379399-1" };
            decimal[] tara = { 24.6m, 24.6m, 24.8m, 24.6m, 24.6m, 24.7m, 24.5m, 24.7m, 24.7m, 24.5m, 24.7m, 25.0m, 25.2m, 24.5m };
            decimal[] neto = { 59.93m, 61.5m, 61.41m, 61.01m, 61.99m, 61.49m, 60.79m, 60.95m, 60.95m, 59.98m, 60.955m, 60.1m, 60.495m, 58.47m };
            for (int i = 0; i < kola.Length; i++) t.Stavke.Add(St(10000 + i, i + 1, kola[i], tara[i], neto[i], du: i == 0 ? (decimal?)null : 15.8m));
            ter = new List<TmpTeretnicaZaNajavu> { t };
            // tmpJobsPolje (tekst sa dokumenta, baza 8.12.2026)
            Polje(p, "OtpravnaID", "Lüteburgaz TR/ © / Lüteburgaz-TR/75 08542-3", "r16", 92);
            Polje(p, "UputnaID", "Crveni Krst - RS / Crveni Krst - Sirbistan RS", "r10/r12", 100);
            Polje(p, "Stanica1ID", "KAPIKULE [granični prelaz „KAPIKULE“]", "r57/r13 (preuzimanje od prethodnog prevoznika)", 90);
            Polje(p, "Stanica2ID", "Crveni Krst - RS / Crveni Krst - Sirbistan RS", "r10/r12 (dolazak: uputna stanica = Stanica2)", 100);
            Polje(p, "KPTovarniList", "75", "r62", 100);
            return p;
        }

        private static void Polje(TmpPosaoZaNajavu p, string kolona, string tekst, string rubrika, int pouzdanost)
            => p.PoljaStanica[kolona] = new PoljeStanice { Kolona = kolona, Tekst = tekst, Rubrika = rubrika, Pouzdanost = pouzdanost };

        /// <summary>Posao 3699: odlazak Niš → Prijepolje teretna (→ Bar), 18 praznih kola S (teretnica 3618; tara 0, neka kola bez osovina).</summary>
        private static TmpPosaoZaNajavu Posao3699(out List<TmpTeretnicaZaNajavu> ter)
        {
            var p = new TmpPosaoZaNajavu { ID = 3699, Referenca = "008NISBAR26", VrstaPosla = "NEPOTPUN", StanjeGrupe1 = "CEKA", StanjeGrupe2 = "STIGLA", Izvor = "Agent", OtpravnaID = 225, UputnaID = 27, Stanica2ID = 225, Stanica3ID = 277, BrojKola2 = 18 };
            p.Listovi.Add(new TmpListZaNajavu { Obrazac = "CIM", Smer = 2 });
            var t = new TmpTeretnicaZaNajavu { ID = 3618, Grupa = 2, StanicaOd = 225, StanicaDo = 277 };
            string[] kola = { "37804850787-5", "37804850792-5", "37804980269-7", "37804980784-5", "37804850804-8", "37804850786-7", "37804850802-2", "37804850845-1", "33854850350-1",
                "37804850794-1", "35804950086-3", "37804850797-4", "37804850636-4", "37804850838-6", "37804850801-4", "37804950225-5", "37804850803-0", "37804850784-2" };
            for (int i = 0; i < kola.Length; i++) t.Stavke.Add(St(20000 + i, i + 1, kola[i], 0m, 0m, "S", i == 2 || i == 3 || i == 10 || i == 15 ? 0m : 6m, 29.6m, "2502"));
            ter = new List<TmpTeretnicaZaNajavu> { t };
            Polje(p, "OtpravnaID", "en jaja MBOX TERMINALS NIS (ŽS Niš RANŽIRNAJ SERBIA\nen jaja\nMBOX TERMINALS, NIS (ŽS Niš RANŽIRNAJ SERBIA", "r16", 92);
            Polje(p, "UputnaID", "Industrijski kolosek Bar BAR\nIndustrijski kolosek Bar\nBAR - MONTENEGRO -", "r10/r12", 100);
            Polje(p, "Stanica2ID", "en jaja MBOX TERMINALS NIS (ŽS Niš RANŽIRNAJ SERBIA", "r16 (odlazak: otpravna stanica = Stanica2)", 92);
            Polje(p, "Stanica3ID", "Niš ranZirna — Prijepolje gr.", "r57/r13 (predaja sledećem prevozniku)", 100);
            Polje(p, "KPTovarniList", "72 12601-1 3212 17860-0", "r62", 100);
            return p;
        }

        /// <summary>Posao 3698: tranzit Sajószentpéter → Subotica gr. → … → Thriasio, dve aktivne teretnice po 15 kola (3616, 3617); Stanica3 nije pronađena.</summary>
        private static TmpPosaoZaNajavu Posao3698(out List<TmpTeretnicaZaNajavu> ter, int? stanica3 = null, bool saTekstom = true)
        {
            var p = new TmpPosaoZaNajavu { ID = 3698, VrstaPosla = "TRANZIT", StanjeGrupe1 = "STIGLA", StanjeGrupe2 = "NIJE_POTREBNA", Izvor = "Agent", OtpravnaID = 412, UputnaID = 1051, Stanica1ID = 329, Stanica3ID = stanica3, BrojKola1 = 30, Neto1 = 1052.919m, RIDBroj1 = "UN 2031 Kemler 85" };
            p.Listovi.Add(new TmpListZaNajavu { Obrazac = "CIM", Smer = 1, VrstaLista = "TRANZIT" });
            var a = new TmpTeretnicaZaNajavu { ID = 3616, Grupa = 1, StanicaOd = 329, BrojTeretnice = "55 12740-7 2155 71406-3" };
            var b = new TmpTeretnicaZaNajavu { ID = 3617, Grupa = 1, StanicaOd = 329, BrojTeretnice = "55 12740-7 2155 71409-7" };
            string[] ka = { "37847840550-9", "33807865240-5", "37807846139-9", "37807931369-8", "37847931658-0", "37807931733-5", "37807931894-5", "33807873586-1", "37807834068-4", "37807834076-7", "37807834085-8", "37807834089-0", "37807834091-6", "37807834094-0", "37807834099-9" };
            for (int i = 0; i < ka.Length; i++) a.Stavke.Add(St(30000 + i, i + 1, ka[i], 21.4m, 53.5m, "Z", 4m, 14.4m, "1274", "714063"));
            // druga teretnica: drugih 15 kola (UIC ispravni brojevi izvedeni iz prvih – menja se serijski deo)
            for (int i = 0; i < 15; i++)
            {
                string c11 = "378079" + (40000 + i).ToString("00000");
                b.Stavke.Add(St(31000 + i, i + 1, c11 + "-" + KontrolnaCifra(c11), 21.5m, 53.0m, "Z", 4m, 14.4m, "1274", "714097"));
            }
            ter = new List<TmpTeretnicaZaNajavu> { a, b };
            // imena fajlova (tmpDokument) – spisak „Triassio“ za 3616 i „SINDOS“ za 3617
            a.Fajlovi.AddRange(new[] { "Fw_ BC_GR 007 okmányok.eml/efuvarlevel_borsodchem.eu_2155_0055_127407_714063_20261207_A3060217_F.pdf", "Fw_ BC_GR 007 okmányok.eml/12.06_Triassio.xls",
                "0081270230 CIM fuvarlevél.pdf", "GG061.xlsx" });
            b.Fajlovi.AddRange(new[] { "Fw_ BC_GR 007 okmányok.eml/efuvarlevel_borsodchem.eu_2155_0055_127407_714097_20261206_A3060217_F.pdf", "Fw_ BC_GR 007 okmányok.eml/12.06_SINDOS..xls",
                "0081270233 CIM fuvarlevél.pdf", "GG060.xlsx" });
            if (saTekstom)
            {
                Polje(p, "OtpravnaID", "Sajószentpéter BVK IPV BCIIP BCIIP\n1 2 0 7 2 4\nSajószentpéter BVK IPV., BCIIP", "r16 / r62 (šifra stanice 55127407)", 100);
                Polje(p, "UputnaID", "Thriasio\n-2 Thriasio\nThriasio\n0073 02022-2\nThriasio Görögország", "r10/r12", 100);
                Polje(p, "Stanica1ID", "Kelebia [granični prelaz „KELEBIA“]", "r57/r13 (preuzimanje od prethodnog prevoznika)", 90);
                Polje(p, "Stanica3ID", "deonica KP nije određena – Stanica1 i Stanica3 bi bile ista stanica (329); Subotica gr- Presevo gr [granica iz prevoznog puta („Subotica gr- Presevo gr“)]",
                    "r13/r57 (izlazna granica iz prevoznog puta)", 0);
                Polje(p, "KPTovarniList", "55 12740-7 2155 71406-3", "r62", 100);
            }
            return p;
        }

        private static int KontrolnaCifra(string c11)
        {
            int z = 0;
            for (int i = 0; i < 11; i++) { int d = c11[i] - '0'; int x = i % 2 == 0 ? d * 2 : d; z += x / 10 + x % 10; }
            return (10 - z % 10) % 10;
        }

        private static TeretniceGrupe Pripremi(TmpPosaoZaNajavu p, int g, List<TmpTeretnicaZaNajavu> ter, IDictionary<string, RanijaKola> ranija = null)
            => NajavaIzTmpTeretnica.Pripremi(p, g, ter, SifarnikTeretnica(), ranija ?? new Dictionary<string, RanijaKola>(), PraznaStanica, "test", Sada);

        /// <summary>v3.3.11 K3 (#136): uputna sa spiska po stavci (tmpTeretnicaStavke.Uvozna, OP_Stanice) prenosi se u Uvozna te stavke (dbo.Stanice); ostale stavke – uputna grupe.</summary>
        [TestMethod]
        public void K3_uputna_po_stavci_ide_u_uvoznu_te_stavke()
        {
            var p = Posao3699(out var ter);
            ter[0].Stavke[0].Uvozna = 1051;   // Thriasio (OP) – drugi deo voza ide drugoj uputnoj
            ter[0].Stavke[1].Uvozna = 27;     // isto kao uputna grupe
            var tg = Pripremi(p, 2, ter);
            var t = tg.Predlozi.Single();
            Assert.AreEqual(1059, t.Stavke[0].Uvozna, "Thriasio OP 1051 → dbo 1059");
            Assert.AreEqual(26, t.Stavke[1].Uvozna, "Bar – uputna grupe");
            Assert.AreEqual(26, t.Stavke[2].Uvozna, "stavka bez svoje uputne – uputna grupe");
            Assert.IsTrue(t.Napomene.Any(n => n.Contains("uputna po kolima")), string.Join("; ", t.Napomene));
        }

        /// <summary>code-review 3.3.11: kada teretnica ima svoju Uvoznu (izbor korisnika u potvrdi), uputna sa spiska po stavci je ne menja.</summary>
        [TestMethod]
        public void K3_izbor_korisnika_za_teretnicu_ima_prednost_nad_uputnom_stavke()
        {
            var p = Posao3699(out var ter);
            ter[0].Stavke[0].Uvozna = 1051;   // Thriasio (OP) sa spiska
            var stg = NajavaIzTmpStanice.Predlozi(p, 2, SifarnikTeretnica(), ter);
            stg.UvoznaTeretnice[ter[0].ID] = new IzborStanice { Slot = NajavaIzTmpStanice.PrefiksUvozne + ter[0].ID, ID = 26, Opis = "Bar (izbor korisnika)" };
            var tg = NajavaIzTmpTeretnica.Pripremi(p, 2, ter, SifarnikTeretnica(), new Dictionary<string, RanijaKola>(), PraznaStanica, "test", Sada, stg);
            var t = tg.Predlozi.Single();
            Assert.AreEqual(26, t.Stavke[0].Uvozna, "izbor korisnika za teretnicu, ne uputna sa spiska");
        }

        [TestMethod]
        public void Teretnica_mapiranje_dolazak_3701_kao_rucni_unos()
        {
            var p = Posao3701(out var ter);
            var tg = Pripremi(p, 1, ter);
            Assert.IsTrue(tg.MozeUpis, string.Join("; ", tg.Greske));
            Assert.AreEqual(1, tg.Predlozi.Count);
            Assert.AreEqual(0, tg.Upozorenja.Count, string.Join("; ", tg.Upozorenja));
            var t = tg.Predlozi[0];
            // zaglavlje kao ručne teretnice: Voz broj „0“, deo puta KP (Stanica1 → Stanica2), stanica popisa = od, Komercijalna
            Assert.AreEqual("0", t.BrojTeretnice);
            Assert.AreEqual(118, t.StanicaOd, "Dimitrovgrad gr. (OP 119 → dbo 118)");
            Assert.AreEqual(369, t.StanicaDo, "Crveni Krst (OP 370 → dbo 369)");
            Assert.AreEqual(t.StanicaOd, t.StanicaPopisa);
            Assert.AreEqual(Sada, t.VremeOd); Assert.AreEqual(Sada, t.VremeDo);
            Assert.AreEqual(1, t.Carinska); Assert.AreEqual(0, t.Prijemna); Assert.AreEqual(0, t.Predajna); Assert.AreEqual(0, t.Prevozna); Assert.AreEqual(0, t.RN);
            Assert.AreEqual(14, t.Stavke.Count);
            var s1 = t.Stavke[0];
            Assert.AreEqual("31755379593-9", s1.BrojKola);
            Assert.AreEqual(PraznaStanica, s1.Uvrstena); Assert.AreEqual(PraznaStanica, s1.Otkacena);
            Assert.AreEqual(118, s1.Otpravna); Assert.AreEqual(369, s1.Uputna);
            Assert.AreEqual(1083, s1.Izvozna, "Izvozna = otpravna lista (Luleburgaz)");
            Assert.AreEqual(369, s1.Uvozna, "Uvozna = uputna najave grupe 1 (Stanica2)");
            Assert.AreEqual(24.6m, s1.Tara); Assert.AreEqual(59.93m, s1.Neto);
            Assert.AreEqual(0m, s1.Duzina, "dužina koje nema = 0 (kao forma)");
            Assert.AreEqual("", s1.RID); Assert.AreEqual("", s1.Dokument); Assert.AreEqual("", s1.Reon); Assert.AreEqual("", s1.Primedba);
            Assert.AreEqual(60.955m, t.Stavke[10].Neto, "neto u t, 3 decimale (procedura decimal(18,3))");
            Assert.AreEqual("1795", NajavaIzTmpTeretnica.BrojListaIzNajave(261795), "Broj lista = poslednje 4 cifre najave");
        }

        [TestMethod]
        public void Teretnica_odlazak_3699_deo_puta_Stanica2_Stanica3_i_podaci_iz_ranije_teretnice()
        {
            var p = Posao3699(out var ter);
            var ranija = new Dictionary<string, RanijaKola> { ["37804850787-5"] = new RanijaKola { TeretnicaID = 25931, Serija = "S", BrojOsovina = 6m, Duzina = 29.6m, Tara = 25.5m, P = 0m, RucKoc = 12m } };
            var tg = Pripremi(p, 2, ter, ranija);
            Assert.IsTrue(tg.MozeUpis, string.Join("; ", tg.Greske));
            var t = tg.Predlozi.Single();
            // Dopuna 1: iz dbo.Stanice kao ručna teretnica 25931 – Niš ranžirna (šifra r62 „72 12601-1“) → Prijepolje gr. (naziv sa dokumenta r57/r13),
            // ne Niš (224) → Prijepolje Teretna (276) prevodom OP_Stanice
            Assert.AreEqual(225, t.StanicaOd, "odlazak: od = Stanica2 (Niš ranžirna)");
            Assert.AreEqual(1365, t.StanicaDo, "odlazak: do = Stanica3 (Prijepolje gr.)");
            Assert.AreEqual(225, t.Stavke[0].Izvozna, "Izvozna = otpravna najave grupe 2 (Stanica2)");
            Assert.AreEqual(26, t.Stavke[0].Uvozna, "Uvozna = uputna lista (Bar)");
            Assert.AreEqual(18, t.Stavke.Count);
            // tmp nema taru (0) i ručnu kočnicu – iz poslednje dbo stavke istih kola (frmTeretnica.VratiPodatkeKola); ostala kola ostaju 0
            Assert.AreEqual(25.5m, t.Stavke[0].Tara); Assert.AreEqual(12m, t.Stavke[0].RucKoc); Assert.AreEqual(6m, t.Stavke[0].BrojOsovina);
            CollectionAssert.AreEquivalent(new[] { "tara", "ručna kočnica" }, t.Stavke[0].IzRanije);
            Assert.AreEqual(0m, t.Stavke[1].Tara);
            Assert.AreEqual(0m, t.Stavke[2].BrojOsovina, "osovine koje nema ni tmp ni ranija teretnica = 0");
            Assert.IsTrue(t.Napomene.Any(x => x.Contains("iz ranije teretnice")));
        }

        [TestMethod]
        public void Teretnica_neverovatna_vrednost_iz_ranije_teretnice_se_ne_preuzima()
        {
            // proba 8.12.: 3701 RB1 31755379593-9 – ranija ručna stavka ima dužinu 2030 (greška kucanja); ne prepisuje se u novu teretnicu
            var p = Posao3699(out var ter);
            ter[0].Stavke[0].Duzina = null; ter[0].Stavke[0].BrojOsovina = null;
            var ranija = new Dictionary<string, RanijaKola>
            {
                ["37804850787-5"] = new RanijaKola { TeretnicaID = 1, Serija = "S", BrojOsovina = 60m, Duzina = 2030m, Tara = 255m, RucKoc = 12m },
            };
            var tg = Pripremi(p, 2, ter, ranija);
            Assert.IsTrue(tg.MozeUpis, string.Join("; ", tg.Greske));
            var s = tg.Predlozi.Single().Stavke[0];
            Assert.AreEqual(0m, s.Duzina); Assert.AreEqual(0m, s.Tara); Assert.AreEqual(0m, s.BrojOsovina);
            Assert.AreEqual(12m, s.RucKoc, "verovatna vrednost se i dalje preuzima");
            Assert.AreEqual(3, s.Odbaceno.Count, string.Join(", ", s.Odbaceno));
            Assert.IsTrue(tg.Predlozi.Single().Napomene.Any(x => x.Contains("nije preuzeta") && x.Contains("dužina 2030")));
        }

        [TestMethod]
        public void Teretnica_dve_teretnice_u_grupi_3698_svaka_posebno_RID_i_stanica_koja_nedostaje()
        {
            // Stanica3 nije pronađena i nema teksta sa dokumenta → stanica „Do“ nije izabrana (Dopuna 1: nije greška posla, bira je korisnik u potvrdi) –
            // do izbora ništa se ne upisuje (ni najava)
            var p = Posao3698(out var ter, null, false);
            var tg = Pripremi(p, 1, ter);
            Assert.IsFalse(tg.MozeUpis);
            Assert.AreEqual(0, tg.Greske.Count, string.Join("; ", tg.Greske));
            Assert.IsTrue(tg.NedostajuStanice.Any(x => x.Contains("Do:")), string.Join("; ", tg.NedostajuStanice));
            // korisnik dopuni Stanicu3 (Preševo gr.) – dve teretnice, svaka posebno, po 15 kola, RID „85/2031“
            p = Posao3698(out ter, 274);
            tg = Pripremi(p, 1, ter);
            Assert.IsTrue(tg.MozeUpis, string.Join("; ", tg.Greske));
            Assert.AreEqual(2, tg.Predlozi.Count);
            Assert.AreEqual(3616, tg.Predlozi[0].TmpTeretnicaID); Assert.AreEqual(3617, tg.Predlozi[1].TmpTeretnicaID);
            Assert.IsTrue(tg.Predlozi.All(x => x.Stavke.Count == 15));
            Assert.AreEqual(0, tg.Upozorenja.Count, "30 kola = broj kola grupe");
            Assert.AreEqual(328, tg.Predlozi[0].StanicaOd, "tranzit: Stanica1 (Subotica gr.)");
            Assert.AreEqual(273, tg.Predlozi[0].StanicaDo, "tranzit: Stanica3 (Preševo gr.)");
            Assert.IsTrue(tg.Predlozi.SelectMany(x => x.Stavke).All(x => x.RID == "85/2031"), "RID grupe u obrascu Kemler/UN na svim kolima");
            Assert.AreEqual("714063", tg.Predlozi[0].Stavke[0].Dokument);
            Assert.AreEqual(1059, tg.Predlozi[0].Stavke[0].Uvozna); Assert.AreEqual(412, tg.Predlozi[0].Stavke[0].Izvozna);
            Assert.AreEqual(1056, tg.Predlozi[1].Stavke[0].Uvozna, "Dopuna 1: spisak „12.06_SINDOS..xls“ – kola 3617 idu u SINDOS");
        }

        // ================================================================================================ Dopuna 1: stanice iz dbo.Stanice
        // Redosled: 1) šifra sa dokumenta = dbo.Stanice.Kod; 2) naziv (gr./teretna/ranžirna kao jedina razlika = nije sigurno); 3) praksa ručnih
        // teretnica i najava; 4) prazno – bira korisnik u potvrdi. OP_Stanice daje samo naziv koji je agent upisao u posao.

        [TestMethod]
        public void Stanice_3699_Nis_ranzirna_po_sifri_Prijepolje_gr_po_nazivu()
        {
            var s = SifarnikTeretnica();
            var p = Posao3699(out var ter);
            var st = NajavaIzTmpStanice.Predlozi(p, 2, s, ter);
            var s2 = st.Slot(NajavaIzTmpStanice.Stanica2);
            Assert.AreEqual(225, s2.ID, s2.Obrazlozenje);
            Assert.AreEqual(IzvorStanice.Sifra, s2.Izvor, "r62 „72 12601-1“ = Kod 126011");
            var s3 = st.Slot(NajavaIzTmpStanice.Stanica3);
            Assert.AreEqual(1365, s3.ID, "„Prijepolje gr.“ sa dokumenta, ne Prijepolje Teretna (276) ni Prijepolje AU (0)");
            Assert.AreEqual(IzvorStanice.Naziv, s3.Izvor);
            Assert.AreEqual(26, st.Slot(NajavaIzTmpStanice.Uputna).ID, "Bar");
            Assert.AreEqual(0, st.Prazne.Count);
            // najava grupe 2: otpravna = Stanica2, otpravna granica = Stanica2 (domaća), uputna granica = Stanica3
            var n = NajavaIzTmp.Predlog(p, 2, s, "test", st);
            Assert.AreEqual(225, n.Otpravna); Assert.AreEqual(26, n.Uputna); Assert.AreEqual(1365, n.UputnaGr);
            Assert.AreEqual(0, n.StanicaNijePronadjena.Count);
            StringAssert.Contains(n.OpisStanica(), "225 Niš ranžirna (dokument – šifra)");
            StringAssert.Contains(n.OpisStanica(), "1365 Prijepolje gr. (naziv)");
        }

        [TestMethod]
        public void Stanice_3701_Dimitrovgrad_gr_po_praksi_Crveni_Krst_Luleburgaz_po_sifri()
        {
            var s = SifarnikTeretnica();
            var p = Posao3701(out var ter);
            var st = NajavaIzTmpStanice.Predlozi(p, 1, s, ter);
            var s1 = st.Slot(NajavaIzTmpStanice.Stanica1);
            Assert.AreEqual(118, s1.ID, s1.Obrazlozenje);
            Assert.AreEqual(IzvorStanice.Praksa, s1.Izvor, "Dimitrovgrad (117) / Dimitrovgrad gr. (118) razlikuje samo „gr.“ – presuđuje praksa (143 prema 0)");
            Assert.AreEqual(369, st.Slot(NajavaIzTmpStanice.Stanica2).ID);
            var o = st.Slot(NajavaIzTmpStanice.Otpravna);
            Assert.AreEqual(1083, o.ID); Assert.AreEqual(IzvorStanice.Sifra, o.Izvor, "„75 08542-3“ = Kod „75 085423“");
            var n = NajavaIzTmp.Predlog(p, 1, s, "test", st);
            Assert.AreEqual(1083, n.Otpravna); Assert.AreEqual(118, n.OtpravnaGr); Assert.AreEqual(369, n.Uputna);
            Assert.AreEqual(0, n.StanicaNijePronadjena.Count);
        }

        [TestMethod]
        public void Stanice_3698_Subotica_gr_Presevo_gr_i_uputne_Sindos_Thriasio()
        {
            var s = SifarnikTeretnica();
            var p = Posao3698(out var ter);
            var st = NajavaIzTmpStanice.Predlozi(p, 1, s, ter);
            Assert.AreEqual(328, st.Slot(NajavaIzTmpStanice.Stanica1).ID, "Subotica gr. (praksa; Kelebia je strana)");
            var s3 = st.Slot(NajavaIzTmpStanice.Stanica3);
            Assert.AreEqual(273, s3.ID, "„Subotica gr- Presevo gr“ iz prevoznog puta, bez već izabrane Subotice gr.");
            Assert.IsTrue(s3.Proveriti, "agent nije upisao Stanicu3 (pouzdanost 0) – predlog se proverava");
            var u = st.Slot(NajavaIzTmpStanice.Uputna);
            Assert.AreEqual(1059, u.ID); Assert.AreEqual(IzvorStanice.Sifra, u.Izvor, "„0073 02022-2“ = Kod 73020222");
            Assert.AreEqual(412, st.Slot(NajavaIzTmpStanice.Otpravna).ID);
            Assert.IsTrue(st.UvoznaTeretnice.ContainsKey(3617));
            Assert.AreEqual(1056, st.UvoznaTeretnice[3617].ID, "spisak „12.06_SINDOS..xls“");
            Assert.IsTrue(st.UvoznaTeretnice[3617].Proveriti);
            Assert.IsFalse(st.UvoznaTeretnice.ContainsKey(3616) && st.UvoznaTeretnice[3616].ID != 1059, "„Triassio“ = uputna najave");
            var n = NajavaIzTmp.Predlog(p, 1, s, "test", st);
            Assert.AreEqual(328, n.OtpravnaGr); Assert.AreEqual(273, n.UputnaGr); Assert.AreEqual(1059, n.Uputna);
            Assert.IsTrue(NajavaIzTmp.ZaProveru(n).Any(x => x.Contains("Preševo gr.")), string.Join("; ", NajavaIzTmp.ZaProveru(n)));
        }

        [TestMethod]
        public void Stanice_bez_pogotka_bira_korisnik_pa_upis_moze()
        {
            // 3699 bez teksta sa dokumenta i bez prakse: posao kaže samo „Niš“ – Niš (224) i Niš ranžirna (225) imaju istu osnovu → ne pogađa se
            var s = SifarnikTeretnica();
            s.PraksaStanica.Remove(225); s.PraksaGranica.Remove(225);
            var p = Posao3699(out var ter);
            p.PoljaStanica.Remove("OtpravnaID"); p.PoljaStanica.Remove("Stanica2ID"); p.PoljaStanica.Remove("KPTovarniList");
            var st = NajavaIzTmpStanice.Predlozi(p, 2, s, ter);
            var s2 = st.Slot(NajavaIzTmpStanice.Stanica2);
            Assert.IsNull(s2.ID, s2.Obrazlozenje);
            Assert.AreEqual(IzvorStanice.Nema, s2.Izvor);
            CollectionAssert.IsSubsetOf(new[] { 224, 225 }, s2.Kandidati.Select(x => x.ID).ToList(), "kandidati u potvrdi");
            Assert.IsTrue(st.Prazne.Contains(s2));
            var n = NajavaIzTmp.Predlog(p, 2, s, "test", st);
            Assert.IsTrue(n.StanicaNijePronadjena.Count > 0);
            var tg = NajavaIzTmpTeretnica.Pripremi(p, 2, ter, s, new Dictionary<string, RanijaKola>(), PraznaStanica, "test", Sada, st);
            Assert.IsFalse(tg.MozeUpis);
            Assert.IsTrue(tg.NedostajuStanice.Any(x => x.StartsWith("Od:")), string.Join("; ", tg.NedostajuStanice));
            Assert.ThrowsException<InvalidOperationException>(() => NajavaIzTmpTeretnicaUpis.UpisiGrupu(null, null, n, null, tg, "test"));
            // korisnik izabere Niš ranžirna u potvrdi → najava i teretnica se ponovo pripremaju
            s2.IzaberiRucno(225, "Niš ranžirna");
            Assert.AreEqual(IzvorStanice.Korisnik, s2.Izvor);
            Assert.AreEqual(0, st.Prazne.Count);
            n = NajavaIzTmp.Predlog(p, 2, s, "test", st);
            Assert.AreEqual(225, n.Otpravna); Assert.AreEqual(0, n.StanicaNijePronadjena.Count);
            StringAssert.Contains(n.OpisStanica(), "225 Niš ranžirna (izbor korisnika)");
            tg = NajavaIzTmpTeretnica.Pripremi(p, 2, ter, s, new Dictionary<string, RanijaKola>(), PraznaStanica, "test", Sada, st);
            Assert.IsTrue(tg.MozeUpis, string.Join("; ", tg.Greske.Concat(tg.NedostajuStanice)));
            Assert.AreEqual(225, tg.Predlozi[0].StanicaOd);
            StringAssert.Contains(tg.Predlozi[0].OpisStanica, "izbor korisnika");
        }

        [TestMethod]
        public void Stanice_sifre_i_nazivi_pomocne()
        {
            CollectionAssert.Contains(NajavaIzTmpStanice.Sifre("72 12601-1 3212 17860-0"), "72126011");
            CollectionAssert.Contains(NajavaIzTmpStanice.Sifre("Thriasio 0073 02022-2"), "73020222");
            CollectionAssert.Contains(NajavaIzTmpStanice.Sifre("Lüteburgaz-TR/75 08542-3"), "75085423");
            var s = SifarnikTeretnica();
            Assert.AreEqual(225, NajavaIzTmpStanice.PoSifri("72126011", s.Stanice).Single().ID, "Srbija: Kod bez oznake zemlje (6 cifara)");
            Assert.AreEqual(1059, NajavaIzTmpStanice.PoSifri("73020222", s.Stanice).Single().ID, "strana: 8 cifara");
            Assert.AreEqual(1083, NajavaIzTmpStanice.PoSifri("75085423", s.Stanice).Single().ID, "Kod sa razmakom");
            Assert.AreEqual("PRIJEPOLJE", NajavaIzTmpStanice.Osnova("Prijepolje Teretna"));
            Assert.AreEqual("PRIJEPOLJE", NajavaIzTmpStanice.Osnova("Prijepolje gr."));
            Assert.AreEqual("NIS", NajavaIzTmpStanice.Osnova("Niš ranžirna"));
            var u = NajavaIzTmpStanice.NaziviUTekstu("Niš ranZirna — Prijepolje gr.", s.Stanice.Where(NajavaIzTmpStanice.NijeStrana)).Select(x => x.ID).ToList();
            CollectionAssert.Contains(u, 225); CollectionAssert.Contains(u, 1365);
            CollectionAssert.DoesNotContain(u, 224, "„Niš“ je deo dužeg pogotka „Niš ranžirna“");
            CollectionAssert.DoesNotContain(u, 803, "„Prijepolje“ je deo dužeg pogotka „Prijepolje gr.“");
        }

        [TestMethod]
        public void Teretnica_grupa_bez_teretnice_najava_kao_do_sada()
        {
            var p = Posao3701(out var ter);
            var tg = Pripremi(p, 1, new List<TmpTeretnicaZaNajavu>());
            Assert.IsTrue(tg.MozeUpis);
            Assert.AreEqual(0, tg.Predlozi.Count);
            Assert.AreEqual("teretnica nije prebačena – nema je u poslu", tg.BezTeretnice);
            // zamenjena teretnica nije aktivna
            ter[0].Zamenjena = true;
            Assert.AreEqual(NajavaIzTmpTeretnica.BezTeretnicePoruka, Pripremi(p, 1, ter).BezTeretnice);
            // teretnica druge grupe se ne prenosi uz ovu grupu
            ter[0].Zamenjena = false; ter[0].Grupa = 2;
            Assert.AreEqual(0, Pripremi(p, 1, ter).Predlozi.Count);
        }

        [TestMethod]
        public void Teretnica_vec_prebacena_ne_pravi_se_nova()
        {
            var p = Posao3701(out var ter);
            ter[0].TeretnicaID = 25940;
            var tg = Pripremi(p, 1, ter);
            Assert.AreEqual(0, tg.Predlozi.Count);
            Assert.AreEqual(25940, tg.VecPrebacene[3620]);
            Assert.AreEqual("", tg.BezTeretnice);
        }

        [TestMethod]
        public void Teretnica_neispravan_broj_kola_nista_se_ne_upisuje()
        {
            var p = Posao3701(out var ter);
            ter[0].Stavke[3].BrojKola = "31755379286-1";   // pogrešna kontrolna cifra (ispravna je 0)
            var tg = Pripremi(p, 1, ter);
            Assert.IsFalse(tg.MozeUpis);
            Assert.IsTrue(tg.Greske.Single().Contains("31755379286-1"));
            // ni najava se ne upisuje: UpisiGrupu odbija pre prvog upisa (veza se i ne koristi)
            var n = Predlog(p, 1, SifarnikTeretnica());
            var ex = Assert.ThrowsException<InvalidOperationException>(() => NajavaIzTmpTeretnicaUpis.UpisiGrupu(null, null, n, null, tg, "test"));
            StringAssert.Contains(ex.Message, "Ništa nije upisano");
            // i sam upis teretnice ponovo proverava broj kola (kada pozivalac preskoči pripremu)
            var t = Pripremi(p, 1, Posao3701Ter()).Predlozi[0];
            t.Stavke[3].BrojKola = "31755379286-1";
            ex = Assert.ThrowsException<InvalidOperationException>(() => NajavaIzTmpTeretnicaUpis.Upisi(null, null, 261800, t, "test"));
            StringAssert.Contains(ex.Message, "UIC");
            // dupla kola
            p = Posao3701(out ter);
            ter[0].Stavke[5].BrojKola = ter[0].Stavke[1].BrojKola;
            Assert.IsTrue(Pripremi(p, 1, ter).Greske.Any(x => x.Contains("dva puta")));
            Assert.IsTrue(NajavaIzTmpTeretnica.UicIspravan("31755379593-9"));
            Assert.IsTrue(NajavaIzTmpTeretnica.UicIspravan("338548502107"));
            Assert.IsFalse(NajavaIzTmpTeretnica.UicIspravan("3385485021"));
        }

        private static List<TmpTeretnicaZaNajavu> Posao3701Ter() { Posao3701(out var t); return t; }

        [TestMethod]
        public void Teretnica_otkacena_kola_se_ne_prenose_RB_bez_rupa()
        {
            var p = Posao3701(out var ter);
            ter[0].Stavke[4].Otkacena = 1;
            var tg = Pripremi(p, 1, ter);
            Assert.IsTrue(tg.MozeUpis);
            var t = tg.Predlozi[0];
            Assert.AreEqual(13, t.Stavke.Count);
            CollectionAssert.AreEqual(Enumerable.Range(1, 13).ToList(), t.Stavke.Select(x => x.RB).ToList());
            CollectionAssert.AreEqual(new[] { "31755379768-7" }, t.OtkacenaKola);
            Assert.IsFalse(t.Stavke.Any(x => x.BrojKola == "31755379768-7"));
            Assert.IsTrue(tg.Upozorenja.Any(x => x.Contains("otkačena kola se ne prenose")));
            Assert.IsTrue(tg.Upozorenja.Any(x => x.Contains("broj kola grupe je 14")), "13 ≠ 14 – upozorenje, korisnik može da nastavi");
            Assert.IsTrue(tg.MozeUpis);
        }

        [TestMethod]
        public void Teretnica_redosled_RB_kao_u_tmp_teretnici()
        {
            var p = Posao3701(out var ter);
            // stavke u bazi stižu drugim redom; RB tmp teretnice (redosled kola u vozu) određuje redosled upisa
            var redom = ter[0].Stavke.Select(x => x.BrojKola).ToList();
            ter[0].Stavke.Reverse();
            var t = Pripremi(p, 1, ter).Predlozi[0];
            CollectionAssert.AreEqual(redom, t.Stavke.Select(x => x.BrojKola).ToList());
            CollectionAssert.AreEqual(Enumerable.Range(1, 14).ToList(), t.Stavke.Select(x => x.RB).ToList());
        }

        [TestMethod]
        public void Teretnica_RID_obrazac_Kemler_UN()
        {
            Assert.AreEqual("85/2031", NajavaIzTmpTeretnica.RidStavke(null, "UN 2031 Kemler 85"));
            Assert.AreEqual("268/1005", NajavaIzTmpTeretnica.RidStavke("1005", "UN 1005 Kemler 268"));
            Assert.AreEqual("80/1830", NajavaIzTmpTeretnica.RidStavke("", "UN 1830 kl. 8 Kemler 80 PG II"));
            Assert.AreEqual("1942", NajavaIzTmpTeretnica.RidStavke("1942", null), "bez Kemlera samo UN – ništa se ne izmišlja");
            Assert.AreEqual("1942", NajavaIzTmpTeretnica.RidStavke("1942", "UN 1005 Kemler 268"), "drugi UN – Kemler grupe ne važi");
            Assert.AreEqual("268/1005", NajavaIzTmpTeretnica.RidStavke("268/1005", null));
            Assert.AreEqual("", NajavaIzTmpTeretnica.RidStavke(null, null));
        }

        [TestMethod]
        public void Teretnica_jedinice_tone_kg_se_odbija()
        {
            var p = Posao3701(out var ter);
            ter[0].Stavke[0].Neto = 59930m;   // kg umesto t
            Assert.IsTrue(Pripremi(p, 1, ter).Greske.Any(x => x.Contains("u tonama")));
        }

        [TestMethod]
        public void Teretnica_promenjena_posle_prebacivanja()
        {
            var p = Posao3701(out var ter);
            p.NajavaID1 = 261800;
            ter[0].TeretnicaID = 25940;
            ter[0].TeretnicaOtisak = NajavaIzTmpTeretnica.Otisak(ter[0]);
            Assert.AreEqual(0, NajavaIzTmpTeretnica.PromenePosle(p, ter).Count, "bez izmene – bez oznake");
            CollectionAssert.AreEqual(new[] { new KeyValuePair<int, int>(1, 25940) }, NajavaIzTmpTeretnica.Prebacene(p, ter));
            // agent ispravi taru (CIT 23)
            ter[0].Stavke[2].Tara = 24.9m;
            StringAssert.Contains(NajavaIzTmpTeretnica.PromenePosle(p, ter).Single(), "izmenjena");
            // nova verzija: stara zamenjena, nova aktivna nije prebačena
            ter[0].Stavke[2].Tara = 24.8m;
            ter[0].Zamenjena = true; ter[0].ZamenjenaTeretnicaID = 3700;
            var nova = Posao3701Ter()[0]; nova.ID = 3700;
            ter.Add(nova);
            var l = NajavaIzTmpTeretnica.PromenePosle(p, ter);
            Assert.AreEqual(2, l.Count, string.Join("; ", l));
            Assert.IsTrue(l.Any(x => x.Contains("zamenjena novijom (3700)")));
            Assert.IsTrue(l.Any(x => x.Contains("nova tmp teretnica 3700")));
        }

        // ------------------------------------------------------------------------------------------------ teretnica: proba na bazi (ROLLBACK)

        /// <summary>Kolone OP_930 u transakciji testa (DDL se poništava sa ROLLBACK) – kada skripta još nije pokrenuta.</summary>
        private static bool ObezbediOp930(SqlConnection c, SqlTransaction tx)
        {
            if (NajavaIzTmpTeretnicaUpis.ImaVezu(c, tx)) return false;
            Skalar(c, tx, "ALTER TABLE planiranje.tmpTeretnica ADD TeretnicaID int NULL, TeretnicaOtisak varchar(40) NULL; SELECT 1");
            return true;
        }

        private static string Upit(SqlConnection c, SqlTransaction tx, string sql, params object[] arg)
        {
            var sb = new System.Text.StringBuilder();
            using (var cmd = new SqlCommand(sql, c, tx))
            {
                for (int i = 0; i + 1 < arg.Length; i += 2) cmd.Parameters.AddWithValue((string)arg[i], arg[i + 1]);
                using (var r = cmd.ExecuteReader())
                {
                    sb.Append("| ").Append(string.Join(" | ", Enumerable.Range(0, r.FieldCount).Select(r.GetName))).AppendLine(" |");
                    sb.Append("|").Append(string.Concat(Enumerable.Repeat("---|", r.FieldCount))).AppendLine();
                    while (r.Read())
                        sb.Append("| ").Append(string.Join(" | ", Enumerable.Range(0, r.FieldCount).Select(i => r.IsDBNull(i) ? "NULL" : Convert.ToString(r.GetValue(i), System.Globalization.CultureInfo.InvariantCulture).Trim()))).AppendLine(" |");
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// Tri stvarna posla (3701 dolazak, 3699 odlazak, 3698 tranzit sa dve teretnice), svaki u svojoj transakciji sa ROLLBACK: najava + log + teretnica(e)
        /// + stavke + veze i istorija; SELECT upisanog unutar transakcije ide u izveštaj (CIMPROVERA_PROBA_IZLAZ), posle ROLLBACK-a u bazi nema ničeg novog.
        /// Dopuna 1: stanice iz dbo.Stanice (NajavaIzTmpStanice) – tabela „pre“ (prevod OP_Stanice, UpariStanicu) / „posle“ (šifra, naziv, praksa).
        /// </summary>
        [TestMethod]
        public void Teretnica_proba_tri_posla_u_transakciji_sa_rollback()
        {
            string k = KonekcijaTest();
            var izlaz = new System.Text.StringBuilder();
            int maxN, maxT, maxS, maxL;
            // očekivane stanice (PROMPT_PrebaciUNajavu_teretnica_dopuna1): slot → dbo.Stanice.ID
            var ocekivano = new Dictionary<int, Dictionary<string, int>>
            {
                [3701] = new Dictionary<string, int> { ["Otpravna"] = 1083, ["Stanica1"] = 118, ["Stanica2"] = 369 },
                [3699] = new Dictionary<string, int> { ["Stanica2"] = 225, ["Stanica3"] = 1365, ["Uputna"] = 26 },
                [3698] = new Dictionary<string, int> { ["Otpravna"] = 412, ["Stanica1"] = 328, ["Stanica3"] = 273, ["Uputna"] = 1059, ["Uvozna:3617"] = 1056 },
            };
            var neslaganja = new List<string>();
            using (var c = new SqlConnection(k))
            {
                c.Open();
                Skalar(c, null, "SET ARITHABORT ON");
                maxN = Convert.ToInt32(Skalar(c, null, "SELECT ISNULL(MAX(ID), 0) FROM dbo.Najava"));
                maxL = Convert.ToInt32(Skalar(c, null, "SELECT ISNULL(MAX(LogID), 0) FROM dbo.NajavaLog"));
                maxT = Convert.ToInt32(Skalar(c, null, "SELECT ISNULL(MAX(ID), 0) FROM dbo.Teretnica"));
                maxS = Convert.ToInt32(Skalar(c, null, "SELECT ISNULL(MAX(ID), 0) FROM dbo.TeretnicaStavke"));
                try
                {
                foreach (var (job, grupa) in new[] { (3701, 1), (3699, 2), (3698, 1) })
                {
                    var tx = c.BeginTransaction();
                    try
                    {
                        if (Skalar(c, tx, "SELECT ID FROM planiranje.tmpJobs WHERE ID = @j", "@j", job) == null) Assert.Inconclusive("Nema posla " + job + ".");
                        bool ddl = ObezbediOp930(c, tx);
                        var s = NajavaIzTmpBaza.Sifarnik(c, tx);
                        var p = NajavaIzTmpBaza.Posao(c, tx, job);
                        if (p.NajavaID(grupa).HasValue) Assert.Inconclusive("Posao " + job + " je u međuvremenu prebačen u najavu " + p.NajavaID(grupa) + " – proba se ne radi.");
                        izlaz.AppendLine("### Posao " + job + ", grupa " + grupa + " (" + NajavaIzTmp.OpisGrupe(p, grupa) + ")" + (ddl ? " – kolone OP_930 dodate u transakciji" : "")).AppendLine();
                        var sve = NajavaIzTmpTeretnicaUpis.Teretnice(c, tx, job);
                        var st = NajavaIzTmpStanice.Predlozi(p, grupa, s, sve);
                        // tabela stanica: pre (prevod OP_Stanice → dbo po nazivu) / posle (dbo.Stanice: šifra, naziv, praksa)
                        izlaz.AppendLine("| Stanica | koristi | u poslu (OP) | pre (OP → dbo) | posle (dbo.Stanice) | izvor | obrazloženje |").AppendLine("|---|---|---|---|---|---|---|");
                        foreach (var iz in st.Svi)
                        {
                            int? pre = iz.OpID.HasValue ? NajavaIzTmp.UpariStanicu(iz.OpID, s).ID : null;
                            string preOpis = pre.HasValue ? pre + " " + (s.Stanice.FirstOrDefault(x => x.ID == pre)?.Naziv ?? "").Trim() : "—";
                            izlaz.AppendLine("| " + iz.Natpis + " | " + iz.Koristi + " | " + (iz.OpID.HasValue ? iz.OpID + " " + iz.NazivPosla : "—") + " | " + preOpis + " | " +
                                (iz.ID.HasValue ? iz.ID + " " + iz.Opis : "nije izabrana") + " | " + iz.IzvorTekst + (iz.Proveriti ? ", proveriti" : "") + " | " +
                                (iz.Obrazlozenje ?? "").Replace("|", "/").Replace("\n", " ") + " |");
                        }
                        izlaz.AppendLine();
                        foreach (var o in ocekivano[job])
                        {
                            var iz = o.Key.StartsWith(NajavaIzTmpStanice.PrefiksUvozne) ? (st.UvoznaTeretnice.TryGetValue(int.Parse(o.Key.Substring(NajavaIzTmpStanice.PrefiksUvozne.Length)), out var u) ? u : null) : st.Slot(o.Key);
                            if (iz?.ID != o.Value) neslaganja.Add(job + " " + o.Key + ": očekivano " + o.Value + ", izabrano " + (iz?.ID?.ToString() ?? "ništa") + (iz == null ? "" : " (" + iz.Obrazlozenje + ")"));
                        }
                        Assert.AreEqual(0, st.Prazne.Count, "posao " + job + " – sve stanice izabrane: " + string.Join(", ", st.Prazne.Select(x => x.Natpis)));
                        var tg = NajavaIzTmpTeretnicaUpis.Pripremi(c, tx, p, grupa, s, "proba-teretnica", DateTime.Now, sve, st);
                        Assert.IsTrue(tg.MozeUpis, string.Join("; ", tg.Greske.Concat(tg.NedostajuStanice)));
                        foreach (var u in tg.Upozorenja) izlaz.AppendLine("Upozorenje: " + u);
                        foreach (var pr in tg.Predlozi) foreach (var nap in pr.Napomene) izlaz.AppendLine("Napomena (tmp " + pr.TmpTeretnicaID + "): " + nap);
                        var n = NajavaIzTmp.Predlog(p, grupa, s, "proba-teretnica", st);
                        izlaz.AppendLine("Stanice najave: " + n.OpisStanica()).AppendLine();
                        var rez = NajavaIzTmpTeretnicaUpis.UpisiGrupu(c, tx, n, null, tg, "proba-teretnica");
                        Assert.AreEqual(maxN + 1, rez.NajavaID);
                        Assert.AreEqual(tg.Predlozi.Count, rez.Teretnice.Count);
                        if (job == 3698) Assert.AreEqual(2, rez.Teretnice.Count, "dve teretnice – svaka posebno");
                        izlaz.AppendLine().AppendLine("Najava " + rez.NajavaID + "; teretnice: " + string.Join(", ", rez.Teretnice) + " (pre ROLLBACK-a)").AppendLine();
                        foreach (int t in rez.Teretnice)
                        {
                            izlaz.AppendLine("dbo.Teretnica " + t + ":").AppendLine();
                            izlaz.AppendLine(Upit(c, tx, "SELECT t.ID, t.BrojTeretnice, t.StanicaOd, so.Opis AS Od, t.StanicaDo, sd.Opis AS Do_, t.StanicaPopisa, CONVERT(varchar(16), t.VremeOd, 120) AS VremeOd, " +
                                "CONVERT(varchar(16), t.VremeDo, 120) AS VremeDo, t.BrojLista, t.Prijemna, t.Predajna, t.Prevozna, t.RN, t.Carinska, t.rb, t.Korisnik, t.Napomena " +
                                "FROM dbo.Teretnica t JOIN dbo.stanice so ON so.ID = t.StanicaOd JOIN dbo.stanice sd ON sd.ID = t.StanicaDo WHERE t.ID = @t", "@t", t));
                            izlaz.AppendLine("dbo.TeretnicaStavke (teretnica " + t + "):").AppendLine();
                            izlaz.AppendLine(Upit(c, tx, "SELECT s.RB, s.IDNajave, s.Uvrstena, s.Otkacena, s.BrojKola, s.Serija, s.BrojOsovina AS Os, s.Duzina, s.Tara, s.Neto, s.G, s.P, s.R, s.RR, s.VRNP, " +
                                "s.Otpravna, s.Uputna, s.Reon, s.Primedba, s.RucKoc, s.Uvozna, s.Izvozna, s.RID, s.Dokument, s.KontrolaBrojKola AS KBK, s.KontrolaTara AS KT " +
                                "FROM dbo.TeretnicaStavke s WHERE s.BrojTeretnice = @t ORDER BY s.RB", "@t", t));
                            // vidljiva u frmTeretnicePregled (INNER JOIN stanica) i u stavkama frmTeretnica (INNER JOIN šest stanica)
                            Assert.AreEqual(1, Convert.ToInt32(Skalar(c, tx, "SELECT COUNT(*) FROM Teretnica d1 INNER JOIN stanice ON d1.StanicaOd = stanice.ID INNER JOIN stanice AS stanice_1 ON d1.StanicaDo = stanice_1.ID " +
                                "INNER JOIN stanice AS stanice_2 ON d1.StanicaPopisa = stanice_2.ID WHERE d1.ID = @t", "@t", t)), "frmTeretnicePregled vidi teretnicu");
                            Assert.AreEqual(Convert.ToInt32(Skalar(c, tx, "SELECT COUNT(*) FROM TeretnicaStavke WHERE BrojTeretnice = @t", "@t", t)),
                                Convert.ToInt32(Skalar(c, tx, "SELECT COUNT(*) FROM TeretnicaStavke INNER JOIN stanice ON TeretnicaStavke.Uvrstena = stanice.ID INNER JOIN stanice AS stanice_1 ON TeretnicaStavke.Otkacena = stanice_1.ID " +
                                "INNER JOIN stanice AS stanice_3 ON TeretnicaStavke.Otpravna = stanice_3.ID INNER JOIN stanice AS stanice_2 ON TeretnicaStavke.Uputna = stanice_2.ID INNER JOIN stanice AS stanice_4 ON TeretnicaStavke.Uvozna = stanice_4.ID " +
                                "INNER JOIN stanice AS stanice_5 ON TeretnicaStavke.Izvozna = stanice_5.ID WHERE BrojTeretnice = @t", "@t", t)), "frmTeretnica.RefreshDataGrid vidi sve stavke");
                        }
                        izlaz.AppendLine("planiranje (veza i istorija):").AppendLine();
                        izlaz.AppendLine(Upit(c, tx, "SELECT ID AS TmpTeretnica, TeretnicaID, TeretnicaOtisak FROM planiranje.tmpTeretnica WHERE JobID = @j AND TeretnicaID IS NOT NULL", "@j", job));
                        izlaz.AppendLine(Upit(c, tx, "SELECT JobID, TeretnicaID AS TmpTeretnica, Kolona, NovaVrednost, Razlog, Napomena FROM planiranje.tmpJobsIstorija WHERE JobID = @j AND Razlog = 'PREBACENO_U_NAJAVU' ORDER BY ID", "@j", job));
                        // ponovo – teretnica se ne pravi dva puta
                        var tg2 = NajavaIzTmpTeretnicaUpis.Pripremi(c, tx, NajavaIzTmpBaza.Posao(c, tx, job), grupa, s, "proba-teretnica", DateTime.Now, null, st);
                        Assert.AreEqual(0, tg2.Predlozi.Count);
                        Assert.AreEqual(rez.Teretnice.Count, tg2.VecPrebacene.Count);
                    }
                    finally { tx.Rollback(); }
                }
                }
                finally
                {
                    string put = Environment.GetEnvironmentVariable("CIMPROVERA_PROBA_IZLAZ");
                    if (neslaganja.Count > 0) izlaz.AppendLine("NESLAGANJA STANICA: " + string.Join("; ", neslaganja));
                    if (!string.IsNullOrEmpty(put)) System.IO.File.WriteAllText(put, izlaz.ToString(), new System.Text.UTF8Encoding(true));
                }
                Assert.AreEqual(0, neslaganja.Count, string.Join("; ", neslaganja));
                Assert.AreEqual(maxN, Convert.ToInt32(Skalar(c, null, "SELECT ISNULL(MAX(ID), 0) FROM dbo.Najava")), "posle ROLLBACK nema nove najave");
                Assert.AreEqual(maxL, Convert.ToInt32(Skalar(c, null, "SELECT ISNULL(MAX(LogID), 0) FROM dbo.NajavaLog")), "posle ROLLBACK nema novog loga");
                Assert.IsTrue(Convert.ToInt32(Skalar(c, null, "SELECT COUNT(*) FROM dbo.Teretnica WHERE ID > @m AND Korisnik = N'proba-teretnica'", "@m", maxT)) == 0, "posle ROLLBACK nema nove teretnice");
                Assert.AreEqual(0, Convert.ToInt32(Skalar(c, null, "SELECT COUNT(*) FROM dbo.TeretnicaStavke s JOIN dbo.Najava n ON n.ID = s.IDNajave WHERE s.ID > @m AND n.Korisnik = N'proba-teretnica'", "@m", maxS)));
                Assert.IsNull(Skalar(c, null, "SELECT TOP 1 1 FROM planiranje.tmpJobs WHERE ID IN (3701, 3699, 3698) AND (NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL)"));
                if (Convert.ToInt32(Skalar(c, null, "SELECT CASE WHEN COL_LENGTH('planiranje.tmpTeretnica', 'TeretnicaID') IS NULL THEN 0 ELSE 1 END")) == 1)
                    Assert.IsNull(Skalar(c, null, "SELECT TOP 1 1 FROM planiranje.tmpTeretnica WHERE JobID IN (3701, 3699, 3698) AND TeretnicaID IS NOT NULL"));
            }
        }

        /// <summary>Neispravan broj kola posle upisane najave (u istoj transakciji) → izuzetak → ROLLBACK celog upisa: nema ni najave ni teretnice.</summary>
        [TestMethod]
        public void Teretnica_neispravan_broj_kola_rollback_celog_upisa_na_bazi()
        {
            string k = KonekcijaTest();
            using (var c = new SqlConnection(k))
            {
                c.Open();
                Skalar(c, null, "SET ARITHABORT ON");
                int maxN = Convert.ToInt32(Skalar(c, null, "SELECT ISNULL(MAX(ID), 0) FROM dbo.Najava"));
                int maxT = Convert.ToInt32(Skalar(c, null, "SELECT ISNULL(MAX(ID), 0) FROM dbo.Teretnica"));
                var tx = c.BeginTransaction();
                try
                {
                    if (Skalar(c, tx, "SELECT ID FROM planiranje.tmpJobs WHERE ID = 3701") == null) Assert.Inconclusive("Nema posla 3701.");
                    ObezbediOp930(c, tx);
                    var s = NajavaIzTmpBaza.Sifarnik(c, tx);
                    var p = NajavaIzTmpBaza.Posao(c, tx, 3701);
                    if (p.NajavaID1.HasValue) Assert.Inconclusive("Posao 3701 je već prebačen.");
                    var tg = NajavaIzTmpTeretnicaUpis.Pripremi(c, tx, p, 1, s, "proba-teretnica", DateTime.Now);
                    Assert.IsTrue(tg.MozeUpis, string.Join("; ", tg.Greske));
                    var st = tg.Predlozi[0].Stavke[3];
                    st.BrojKola = st.BrojKola.Substring(0, 12) + (char)('0' + ((st.BrojKola[12] - '0' + 1) % 10));   // pokvarena kontrolna cifra posle pripreme
                    int? najava = null;
                    var ex = Assert.ThrowsException<InvalidOperationException>(() =>
                    {
                        najava = NajavaIzTmpUpis.Upisi(c, tx, NajavaIzTmp.Predlog(p, 1, s, "proba-teretnica"), "proba-teretnica", true);   // najava upisana…
                        NajavaIzTmpTeretnicaUpis.Upisi(c, tx, najava.Value, tg.Predlozi[0], "proba-teretnica");                                // …teretnica odbijena
                    });
                    StringAssert.Contains(ex.Message, "UIC");
                    Assert.AreEqual(maxN + 1, najava, "najava je bila upisana u transakciji");
                }
                finally { tx.Rollback(); }
                Assert.AreEqual(maxN, Convert.ToInt32(Skalar(c, null, "SELECT ISNULL(MAX(ID), 0) FROM dbo.Najava")), "ROLLBACK: nema najave");
                Assert.AreEqual(maxT, Convert.ToInt32(Skalar(c, null, "SELECT ISNULL(MAX(ID), 0) FROM dbo.Teretnica")), "ROLLBACK: nema teretnice");
                Assert.IsNull(Skalar(c, null, "SELECT NajavaID1 FROM planiranje.tmpJobs WHERE ID = 3701"));
            }
        }
    }
}
