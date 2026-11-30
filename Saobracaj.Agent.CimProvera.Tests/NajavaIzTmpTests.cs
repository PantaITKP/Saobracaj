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
            StringAssert.StartsWith(n.PrevozniPut, "Wanne-Eickel – Novi Sad ranžirna (Subotica gr. →");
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
            Assert.AreEqual(424, n.Otpravna, "agent nije našao otpravnu – „Nema“, nikad 0 (Prijepolje) ni NULL");
            Assert.AreEqual(1175, n.Uputna, "Lyschitsy");
            Assert.AreEqual(328, n.OtpravnaGr, "Subotica gr.");
            Assert.AreEqual(424, n.UputnaGr, "izlazna granica nije pronađena");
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
            Assert.AreEqual(424, n.Otpravna, "nije pronađena → „Nema“ (424); 0 je Prijepolje, NULL ne prolazi kroz frmNajava");
            Assert.AreEqual(424, n.OtpravnaGr, "ulazna granica se očekuje, agent je nije našao");
            Assert.AreEqual(424, n.Granicna);
            Assert.AreEqual(424, n.UputnaGr, "izlazna granica se u grupi 1 ne očekuje");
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
            Assert.AreEqual(424, n.Otpravna, "više istoimenih bez IzvorniID – nije jednoznačno");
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

    }
}
