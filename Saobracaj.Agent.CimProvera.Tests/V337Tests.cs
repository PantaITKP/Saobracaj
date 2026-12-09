using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.3.7: noćno spajanje (A), pravilo para 1.1.1 (K-PAR) i ostale tačke prompta 3.3.7 (odluke korisnika 7.–8.12.).
    /// </summary>
    [TestClass]
    public class V337Tests
    {
        /// <summary>N ispravnih UIC brojeva kola (kontrolna cifra) sa zadatim početkom.</summary>
        internal static List<string> Kola(string pocetak, int n) =>
            Enumerable.Range(0, 5000).Select(i => pocetak + i.ToString("0000").Substring(0, 11 - pocetak.Length))
                .Select(b => Enumerable.Range(0, 10).Select(k => b + k).First(BrojKolaUic.KontrolnaIspravna)).Distinct().Take(n).ToList();

        // ------------------------------------------------------------------------------------------- A) noćna provera parova

        [TestMethod]
        public void A1_stanje_7_12_1851_3488_3500_vise_kandidata_nema_spajanja_u_bilo_kom_redosledu()
        {
            // 7.12. 07:01: 1851 (268E, dolazak Vrbas) ima dva kandidata – 3488 i 3500 (oba 26/27 kola, Vrbas); 3488 i 3500 vide samo 1851.
            // 3.3.6 je spojila 3488 jer je provera „više kandidata“ gledala samo stranu 1851 (R-L311).
            var graf = new Dictionary<int, IList<int>>
            {
                [1851] = new List<int> { 3488, 3500 },
                [3488] = new List<int> { 1851 },
                [3500] = new List<int> { 1851 },
            };
            Assert.AreEqual(0, UpisUBazu.IzaberiParove(graf).Count);
            Assert.IsFalse(UpisUBazu.Uzajamni(3488, graf[3488], 1851, graf[1851]));
            Assert.IsFalse(UpisUBazu.Uzajamni(3500, graf[3500], 1851, graf[1851]));
            Assert.IsFalse(UpisUBazu.Uzajamni(1851, graf[1851], 3488, graf[3488]));
            // samo graf 3488 → 1851 (kao što je 3.3.6 videla iz ugla 3488) – bez strane 1851 nema spajanja
            Assert.AreEqual(0, UpisUBazu.IzaberiParove(new Dictionary<int, IList<int>> { [3488] = new List<int> { 1851 } }).Count);
        }

        [TestMethod]
        public void A1_uzajamno_jedini_kandidati_se_spajaju_i_par_se_navodi_jednom()
        {
            var graf = new Dictionary<int, IList<int>> { [2157] = new List<int> { 3209 }, [3209] = new List<int> { 2157 }, [1999] = new List<int> { 3478 }, [3478] = new List<int> { 1999 } };
            var p = UpisUBazu.IzaberiParove(graf);
            Assert.AreEqual(2, p.Count, string.Join("; ", p));
            CollectionAssert.AreEquivalent(new[] { (1999, 3478), (2157, 3209) }, p.ToArray());
        }

        [TestMethod]
        public void A3_pripojen_posao_se_ne_brise_stanje_PRIPOJEN()
        {
            Assert.AreEqual("PRIPOJEN", UpisUBazu.StanjePripojen);
            // kod spajanja nema DELETE posla iz tmpJobs (zatvaranje umesto brisanja)
            var kod = System.IO.File.ReadAllText(System.IO.Path.Combine(V336Tests.Repo(), "Saobracaj.Agent.CimProvera.Jezgro", "Baza", "ParoviPoslova.cs"));
            Assert.IsFalse(kod.Contains("DELETE FROM planiranje.tmpJobs WHERE ID = @d"), "noćno spajanje nikad ne briše posao (A3)");
        }

        // ------------------------------------------------------------------------------------------- K-PAR) pravilo para 1.1.1

        [TestMethod]
        public void KPAR_1851_268E_i_3500_293F_26_od_27_kola_jedan_posao_r15_nije_sukob()
        {
            var kola = Kola("3184539", 27);
            var odlKola = kola.Take(26).Concat(Kola("3784076", 1)).ToList();
            var dol = new StranaPara { Id = 1851, Grupa = 1, Kola = kola, BrojKola = 27, Vozovi = UpisUBazu.VozoviIzTeksta("Train no: 268E"), Datum = new DateTime(2026, 11, 26) };
            var odl = new StranaPara { Id = 3500, Grupa = 2, Kola = odlKola, BrojKola = 27, Vozovi = UpisUBazu.VozoviIzTeksta("293F"),
                                       VlakR15 = UpisUBazu.VlakIzR15("Maršrutni voz br. 293. Vlak br. 284 / 27 vagona"), Datum = new DateTime(2026, 12, 4) };
            var o = UpisUBazu.OceniPar(dol, odl);
            Assert.IsTrue(o.Spoji, "znaci: " + string.Join(", ", o.Znaci) + " | sukobi: " + string.Join("; ", o.Sukobi));
            Assert.IsTrue(o.Znaci.Any(z => z.StartsWith("26/27", StringComparison.Ordinal)));
            // 1.2: razmak veći od prozora šatla nije sukob – napomena „proveriti“
            Assert.IsTrue(o.Napomene.Any(n => n.Contains("razmak 8 dana")), string.Join("; ", o.Napomene));
        }

        [TestMethod]
        public void KPAR_CUV_jednih_kola_nije_odlazak_voza_od_27_kola_zlatni_skup_1617()
        {
            // zlatni skup 9.12.: ex268 (27 kola) i CUV Vrbas – Slavonski Brod (1 kolo, jedno od 27) spojeni kao „1/1 kola“
            var kola = Kola("3184539", 27);
            var dol = new StranaPara { Id = 1617, Grupa = 1, Kola = kola, BrojKola = 27, Datum = new DateTime(2026, 11, 26) };
            var odl = new StranaPara { Id = 3827, Grupa = 2, Kola = new List<string> { kola[5] }, BrojKola = 1, Datum = new DateTime(2026, 12, 4) };
            var o = UpisUBazu.OceniPar(dol, odl);
            Assert.IsFalse(o.Spoji, string.Join(", ", o.Znaci));
            Assert.IsFalse(o.Jak);
            Assert.AreEqual("1/27 kola", o.OpisKola);
            // 26 od 27 (F21) ostaje jedan posao
            var o2 = UpisUBazu.OceniPar(dol, new StranaPara { Id = 3500, Grupa = 2, Kola = kola.Take(26).ToList(), BrojKola = 27, Datum = new DateTime(2026, 12, 4) });
            Assert.IsTrue(o2.Jak);
        }

        [TestMethod]
        public void K5_Ukupno_sa_zamenjenim_netom_i_tarom_UID_2638()
        {
            // 14 VG. KÖMÜR: „Ukupno“ neto 345,700 / tara 850,020, a zbir stavki neto 850,020 / tara 345,700
            Assert.IsTrue(PosaoIzDokumenata.UkupnoZamenjeno(345700, 850020, 850020, 345700));
            Assert.IsFalse(PosaoIzDokumenata.UkupnoZamenjeno(850020, 345700, 850020, 345700), "ispravan red");
            Assert.IsFalse(PosaoIzDokumenata.UkupnoZamenjeno(500000, 500000, 500000, 500000), "neto = tara – ne zna se");
            Assert.IsFalse(PosaoIzDokumenata.UkupnoZamenjeno(null, 850020, 850020, 345700));
        }

        [TestMethod]
        public void KPAR_prazan_pun_u_svim_kombinacijama_i_oznaka_ne_razdvaja()
        {
            var kola = Kola("3380764", 20);
            // pun → prazan (dolazak pun, odlazak prazna ista kola), različite oznake voza (Coal 16 / Coal 17) – jedan posao
            var o = UpisUBazu.OceniPar(new StranaPara { Grupa = 1, Kola = kola, Oznake = new HashSet<string>(UpisUBazu.KljuceviPara("Coal 16")), Datum = new DateTime(2026, 12, 1) },
                                       new StranaPara { Grupa = 2, Kola = kola, Oznake = new HashSet<string>(UpisUBazu.KljuceviPara("Coal 17")), Datum = new DateTime(2026, 12, 2) });
            Assert.IsTrue(o.Spoji, string.Join("; ", o.Sukobi));
            // različit ID najave i različita referenca nisu sukob
            var o2 = UpisUBazu.OceniPar(new StranaPara { Grupa = 1, Kola = kola, Ids = { "313" } }, new StranaPara { Grupa = 2, Kola = kola, Ids = { "328" } });
            Assert.IsTrue(o2.Spoji);
        }

        [TestMethod]
        public void KPAR_evidencija_u_vremenu_dolazak_posle_odlaska_ostaju_dva_posla_V5()
        {
            // 3710 HER-SAD91 (dolazak 8.12.) + 1794 SAD-HER83 (odlazak 1.12.): dolazak posle odlaska istih kola = nov posao; razlog je redosled, ne oznaka voza
            var kola = Kola("3380764", 18);
            var o = UpisUBazu.OceniPar(new StranaPara { Grupa = 1, Kola = kola, Oznake = new HashSet<string>(UpisUBazu.KljuceviPara("HER-SAD 91")), Datum = new DateTime(2026, 12, 8) },
                                       new StranaPara { Grupa = 2, Kola = kola, Oznake = new HashSet<string>(UpisUBazu.KljuceviPara("SAD-HER 83")), Datum = new DateTime(2026, 12, 1) });
            Assert.IsFalse(o.Spoji);
            Assert.IsTrue(o.Sukobi.Any(s => s.Contains("posle odlaska")), string.Join("; ", o.Sukobi));
            Assert.IsFalse(o.Sukobi.Any(s => s.Contains("oznaka voza")), string.Join("; ", o.Sukobi));
        }

        [TestMethod]
        public void K26_tara_praznih_iz_r18_i_r21_UID_2652()
        {
            // CUV praznih (1933 grupa 2): r25 prazna, r18 „Tara: 829.850 kg“, r21 „24 / WAGON … TARA WEIGHT: 829.850“ → tara 829,85 t
            var c = new CimList();
            c.R18 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Tekst = "24 kola po spisku\nTara: 829.850 kg" };
            c.R21 = new NaznacenjeRobe { Status = StatusRubrike.Popunjeno, Tekst = "24 / WAGON EMPTY\nTARA WEIGHT: 829.850" };
            var (t, n, b, _) = PosaoIzDokumenata.Mase(c);
            Assert.AreEqual(829850, t);
            // r25 sa ciframa ima prednost – r18 se ne čita
            c.R25 = new Masa { Status = StatusRubrike.Popunjeno, Tekst = "Tara: 830.100 kg", Ukupno = "830.100" };
            c.R21 = new NaznacenjeRobe { Status = StatusRubrike.Popunjeno, Tekst = "24 / WAGON EMPTY" };
            (t, n, b, _) = PosaoIzDokumenata.Mase(c);
            Assert.AreEqual(830100, t);
            Assert.AreEqual(24, Saobracaj.Agent.CimProvera.Pravila.Provere.BrojKolaUTekstu("24 / WAGON EMPTY"));
        }

        [TestMethod]
        public void KMASA_razlika_preko_pola_procenta_je_INTERNO_1_1_2()
        {
            // 1.1.2: CIT 23 se upisuje; razlika prema r25 > 0,5 % → INTERNO sa obe vrednosti; ≤ 0,5 % samo napomena
            Assert.IsTrue(UpisUBazu.RazlikaMaseInterno(1531337, 1649142), "3708: spisak 1.531,337 / r25 1.649,142 (7 %)");
            Assert.IsTrue(UpisUBazu.RazlikaMaseInterno(1010000, 1000000), "1 % je sada INTERNO (ranije samo napomena)");
            Assert.IsFalse(UpisUBazu.RazlikaMaseInterno(1021500, 1021627), "zaokruženje 0,01 % – samo napomena");
            Assert.IsFalse(UpisUBazu.RazlikaMaseInterno(1004000, 1000000), "0,4 %");
            Assert.IsFalse(UpisUBazu.RazlikaMaseInterno(1000000, 0), "bez r25");
            Assert.AreEqual(true, UpisUBazu.CitMerodavan, "CIT 23 merodavan (B2) ostaje");
        }

        [TestMethod]
        public void V1_oznaka_voza_presudjuje_izmedju_spiskova_i_raniji_obrt()
        {
            Assert.AreEqual("279", UpisUBazu.VozSpiska("CIT23 za voz br. 279"));
            Assert.AreEqual("288", UpisUBazu.VozSpiska("CIT 23 voz 288F.xlsx"));
            Assert.AreEqual("51", UpisUBazu.VozSpiska("Wagon list train no. 51"));
            Assert.AreEqual("", UpisUBazu.VozSpiska("CIT 23 Zrenjanin fabrika.xls"));
            // teretnica 2021 (voz 279) se ne vezuje za posao voza 288, ni kada ima ista kola šatla
            Assert.IsTrue(UpisUBazu.DrugiVozSpiska("CIT23 za voz br. 279", "288"));
            Assert.IsFalse(UpisUBazu.DrugiVozSpiska("CIT23 za voz br. 288", "288F"));
            Assert.IsFalse(UpisUBazu.DrugiVozSpiska("CIT23.xls", "288"), "spisak bez oznake voza – odlučuju kola");
            Assert.IsFalse(UpisUBazu.DrugiVozSpiska("CIT23 za voz br. 279", ""), "posao bez broja voza – odlučuju kola");
            // raniji obrt: spisak primljen više od 4 dana pre dokumenta posla
            Assert.IsTrue(UpisUBazu.SpisakRanijegObrta(new DateTime(2026, 11, 26, 10, 0, 0), new DateTime(2026, 12, 8, 17, 4, 0)));
            Assert.IsFalse(UpisUBazu.SpisakRanijegObrta(new DateTime(2026, 12, 8, 9, 0, 0), new DateTime(2026, 12, 8, 17, 4, 0)));
            Assert.IsFalse(UpisUBazu.SpisakRanijegObrta(null, new DateTime(2026, 12, 8)));
        }

        [TestMethod]
        public void V3_T1_nije_spisak_kola_UID_2682()
        {
            Assert.IsTrue(UpisUBazu.FajlDeklaracije("T1-1.pdf"));
            Assert.IsTrue(UpisUBazu.FajlDeklaracije("T1-2.pdf"));
            Assert.IsTrue(UpisUBazu.FajlDeklaracije("MRN 26RS123.pdf"));
            Assert.IsTrue(UpisUBazu.FajlDeklaracije("TAD_288.pdf"));
            Assert.IsFalse(UpisUBazu.FajlDeklaracije("reexportdocs_10 wagons.pdf"));
            Assert.IsFalse(UpisUBazu.FajlDeklaracije("CIT 23 T1.pdf"), "spisak u imenu ima prednost");
            Assert.IsFalse(UpisUBazu.FajlDeklaracije("CIM+MRN+INVOICE.pdf"), "CIM komplet");
            Assert.IsFalse(UpisUBazu.FajlDeklaracije("HOLCIM T12X.pdf"));
        }

        [TestMethod]
        public void KPRAZNO_r62_drzava_mora_odgovarati_preduzecu_1_1_3()
        {
            // korisnik 8.12.: „72 3212 → ispravno, 72 2155 je greška“
            var ok = Saobracaj.Agent.CimProvera.Pravila.Provere.R62DrzavaPreduzeca("72", "3212");
            Assert.IsNull(ok.drzavaPreduzeca); Assert.IsFalse(ok.nepoznato);
            var hu = Saobracaj.Agent.CimProvera.Pravila.Provere.R62DrzavaPreduzeca("72", "2155");
            Assert.AreEqual("HU", hu.drzavaPreduzeca);
            Assert.IsNull(Saobracaj.Agent.CimProvera.Pravila.Provere.R62DrzavaPreduzeca("55", "2155").drzavaPreduzeca, "55 + 2155 (HU) je ispravno");
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Pravila.Provere.R62DrzavaPreduzeca("72", "9998").nepoznato, "preduzeće van šifarnika → INTERNO");
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Pravila.Provere.R62DrzavaPreduzeca("", "3212").nepoznato, "nepotpuna r62 – oblik (R62-OBLIK)");
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Pravila.Provere.PraznaUvekGreska, "1.1.3: prazna obavezna rubrika je GREŠKA i bez pečata");
        }

        [TestMethod]
        public void KR278_zapis_platioca_van_r7_UID_1805()
        {
            Assert.IsNotNull(Saobracaj.Agent.CimProvera.Pravila.Provere.ZapisPlatioca("16 Frachtzahler für HU+RS Strecken ist Firma Rail&Sea Logistics GmbH, Wien KP RS 3212"));
            Assert.IsNotNull(Saobracaj.Agent.CimProvera.Pravila.Provere.ZapisPlatioca("Payer for SRB: Panšped doo KP 3212"));
            Assert.IsNull(Saobracaj.Agent.CimProvera.Pravila.Provere.ZapisPlatioca("Absender: NTA Spolka 3212 m"), "bez oznake platioca");
        }

        [TestMethod]
        public void K21_lokomotiva_9x_nije_stavka_teretnice_3481()
        {
            Assert.IsTrue(UpisUBazu.JeVucnoVozilo("91 56 6383 220-1"));
            Assert.IsFalse(UpisUBazu.JeVucnoVozilo("33 80 4960 011-5"));
            Assert.IsFalse(UpisUBazu.JeVucnoVozilo("9156"), "nepotpun broj");
        }

        [TestMethod]
        public void K29_odbacena_kola_i_razlika_broja_kola_su_bitan_INTERNO_UID_2656()
        {
            Assert.IsTrue(ObradaPoruke.BitnoInterno("Spisak „TABELA UTOVAR PŠENICA.xlsx“: nepročitan broj kola (kontrolna cifra UIC) – 378007683883, 378007683875; ne upisuje se u teretnicu."));
            Assert.IsTrue(ObradaPoruke.BitnoInterno("Posao 3708, grupa 2: broj kola 28 ≠ stavki aktivne teretnice 26 (invarijanta)."));
            Assert.IsTrue(ObradaPoruke.BitnoInterno("Posao 3708, grupa 2: r25 i spisak se razlikuju za više od 0,5 %: neto u tovarnom listu (r25) 1.649,142 t, spisak kola (CIT 23) 1.531,337 t – upisan spisak (CIT 23)"));
            Assert.IsFalse(ObradaPoruke.BitnoInterno("Partner „X“ nije u šifarniku – predlog sinonima"));
        }

        [TestMethod]
        public void K9_LQA_i_L_Q_A_su_isti_partner()
        {
            Assert.AreEqual(Slicnost.Partner("LQA d.o.o."), Slicnost.Partner("L Q A d.o.o."));
            Assert.AreEqual("LQA", Slicnost.Partner("L Q A d.o.o. Beograd"));
            Assert.AreEqual(Slicnost.Partner("CER Hungary"), "CER HUNGARY", "jedno slovo uz reč ostaje kako je bilo");
        }

        [TestMethod]
        public void K8_KP_SRB_broj_u_r7_je_ponuda()
        {
            Assert.AreEqual("8957", PosaoIzDokumenata.PonudaIzR7("Payer for SRB: KP SRB 8957"));
            Assert.AreEqual("8331", PosaoIzDokumenata.PonudaIzR7("Frachtzahler RS: Panšped doo, KP 8331"));
            Assert.IsNull(PosaoIzDokumenata.PonudaIzR7("Plaćanje u RS KP : 3212"), "UIC šifra KP nije ponuda");
            Assert.IsNull(PosaoIzDokumenata.PonudaIzR7("Payer for SRB: KP UIC 3212"));
            Assert.AreEqual("7492/25", PosaoIzDokumenata.PonudaIzR7("Payer for RS streche is Lokomotiva d.o.o. KP 7492/25."), "regresija 3.3.5");
        }

        [TestMethod]
        public void K27_nesigurna_vrsta_sa_praznim_kolima_je_CUV_1933()
        {
            var c = new CimList();
            c.R21 = new NaznacenjeRobe { Status = StatusRubrike.Popunjeno, Tekst = "24 / WAGON EMPTY" };
            c.R24 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Tekst = "992100" };
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Pravila.Provere.PraznaKolaCuv(c));
            c.R21 = new NaznacenjeRobe { Status = StatusRubrike.Popunjeno, Tekst = "WHEAT" };
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Pravila.Provere.PraznaKolaCuv(c));
        }

        [TestMethod]
        public void K2_K17_ETA_po_srpskom_vremenu_UID_2494()
        {
            // „ETA Stamora M 22:00/07.12“ iz Rumunije (EET, +02:00) = 21:00 po srpskom vremenu (CET, +01:00)
            Assert.AreEqual(new DateTime(2026, 12, 7, 21, 0, 0), UpisUBazu.SrpskoVreme(new DateTimeOffset(2026, 12, 7, 22, 0, 0, TimeSpan.FromHours(2))));
            // leto (CEST): 10:00 UTC = 12:00
            Assert.AreEqual(new DateTime(2026, 7, 1, 12, 0, 0), UpisUBazu.SrpskoVreme(new DateTimeOffset(2026, 7, 1, 10, 0, 0, TimeSpan.Zero)));
        }

        [TestMethod]
        public void KPAR_bez_brojeva_kola_samo_predlog()
        {
            // partner, ponuda, ID najave i r15 bez poznatih kola: predlog para + INTERNO, ne spajanje (1.1.1 – „poklapanje vagona > 80 %“)
            var o = UpisUBazu.OceniPar(new StranaPara { Grupa = 1, BrojKola = 30, Partner = 2331, Ponuda = "5856", Ids = { "1752" } },
                                       new StranaPara { Grupa = 2, BrojKola = 30, Partner = 2331, Ponuda = "5856", Ids = { "1752" } });
            Assert.IsFalse(o.Spoji);
            Assert.IsTrue(o.SamoPotvrda);
        }

        [TestMethod]
        public void K3a_oznaka_dokumenta_nije_broj_kola_3482()
        {
            Assert.AreEqual(0, PosaoIzDokumenata.BrojKolaIzOpisa("CIT-23 wagon list"));
            Assert.AreEqual(0, PosaoIzDokumenata.BrojKolaIzOpisa("see CIT 23 wagon list attached"));
            Assert.AreEqual(28, PosaoIzDokumenata.BrojKolaIzOpisa("28 SZ RIV"));
            Assert.AreEqual(24, PosaoIzDokumenata.BrojKolaIzOpisa("24 / WAGON TARA WEIGHT: 829.850"));
        }

        [TestMethod]
        public void K28_partner_se_navodi_samo_kada_je_primalac_dolaska_poznat_1933()
        {
            var kd = Kola("33804960", 24);
            var o = UpisUBazu.OceniPar(new StranaPara { Grupa = 1, Kola = kd, Partner = null }, new StranaPara { Grupa = 2, Kola = kd, Partner = 2935 });
            Assert.IsTrue(o.Spoji);
            Assert.IsFalse(o.Znaci.Any(z => z.Contains("primalac dolaska")), string.Join(", ", o.Znaci));
            var o2 = UpisUBazu.OceniPar(new StranaPara { Grupa = 1, Kola = kd, Partner = 1429 }, new StranaPara { Grupa = 2, Kola = kd, Partner = 1429 });
            Assert.IsTrue(o2.Znaci.Any(z => z.Contains("primalac dolaska")));
        }

        [TestMethod]
        public void K11_r25_tara_neto_bruto_sa_dvotackom_je_smisleno_UID_2619()
        {
            Assert.IsTrue(Citljivost.Smisao("tara: 462.940,00\nneto:1309.300,00\nbruto:1772.240,00") >= 0.9);
            Assert.IsTrue(Citljivost.Smisao("N=1649,142 T=574,7 B=2223,842") >= 0.9);
            Assert.IsTrue(Citljivost.Smisao("Netto:1505260 Tara:541540 Brutto:2046800") >= 0.9);
            Assert.IsTrue(Citljivost.Smisao("aGnacTb:123 £4 _5478") < Citljivost.PragSmisla, "šum ostaje šum");
        }

        [TestMethod]
        public void K5_Ukupno_sa_zamenjenim_kolonama_ne_pobedjuje_zbir_po_kolima_3701()
        {
            // 3701: red „Ukupno“ bruto 183.045 kg uz neto 850.020 i taru 345.700 – nedosledan
            Assert.IsTrue(PosaoIzDokumenata.UkupnoNedosledno(850020, 345700, 183045));
            Assert.IsFalse(PosaoIzDokumenata.UkupnoNedosledno(850020, 345700, 1195720));
            Assert.IsFalse(PosaoIzDokumenata.UkupnoNedosledno(null, 345700, 345700), "bez neta nije nedosledan (prazna kola)");
            Assert.IsTrue(ObradaPoruke.BitnoInterno("Posao 3701 – spisak kola: Ukupno na spisku ne odgovara (…) – upisan zbir po kolima"));
        }

        [TestMethod]
        public void K23_spisak_sa_kontejnerima_ispod_kola_3699_UID_2619()
        {
            string[] R(params string[] c) => c;
            var hdr = R("Index", "Wagon Number", "Payload", "Number of Axles", "Wagon tare", "Container tare", "Goods weight", "Container", "Seal 1", "HS Code", "Goods");
            var k1 = R("1", "37804850787-5", "94900", "6", "25500", "2000", "24320", "TEMU3287950", "EU32571958", "25020000", "koncentrat pirita");
            var c11 = R("", "", "", "", "", "2000", "24340", "TCLU2901515", "EU32571953", "25020000", "koncentrat pirita");
            var c12 = R("", "", "", "", "", "2000", "24320", "MSBU3452584", "EU32571965", "25020000", "koncentrat pirita");
            var k2 = R("2", "37804850792-5", "92000", "6", "25500", "2000", "24380", "MSDU2501491", "EU32571929", "25020000", "koncentrat pirita");
            var c21 = R("", "", "", "", "", "2000", "24700", "MEDU5868708", "EU32571966", "25020000", "koncentrat pirita");
            var uk = R("", "", "", "", "51000", "10000", "121760", "", "", "", "");
            var redovi = new List<string[]> { R("CIT23"), hdr, k1, c11, c12, k2, c21, R(""), uk };
            var s = new SpisakKola();
            s.Kola.Add(new KolaNaSpisku { Broj = "37804850787-5" });
            s.Kola.Add(new KolaNaSpisku { Broj = "37804850792-5" });
            var redKola = new Dictionary<string, string[]> { { "37804850787-5", k1 }, { "37804850792-5", k2 } };
            Saobracaj.Agent.CimProvera.Prilozi.ExcelCitac.PodaciPoKolima(redovi, s, redKola);
            Assert.AreEqual(25500, s.Kola[0].TaraKg);
            Assert.AreEqual(24320 + 24340 + 24320 + 3 * 2000, s.Kola[0].NetoKg);
            Assert.AreEqual(25500 + 78980, s.Kola[0].BrutoKg);
            Assert.AreEqual(24380 + 24700 + 2 * 2000, s.Kola[1].NetoKg);
            Assert.AreEqual(121760 + 10000, s.UkupnoNetoKg, "red zbira: roba + tara kontejnera");
            Assert.AreEqual(51000, s.UkupnoTaraKg);
        }

        [TestMethod]
        public void K30_tara_praznih_u_r18_r21_nije_R25_MASA_UID_2652()
        {
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Pravila.Provere.TaraURubrikama("Tara: 829.850 kg"));
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Pravila.Provere.TaraURubrikama("24 / WAGON EMPTY TARA WEIGHT: 829.850"));
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Pravila.Provere.TaraURubrikama("Tara: …… Netto: ……"), "natpis bez broja nije tara");
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Pravila.Provere.TaraURubrikama("24 / WAGON EMPTY"));
        }

        [TestMethod]
        public void K18_oznaka_voza_suprotnog_smera_ne_vezuje_UID_2496()
        {
            Assert.IsTrue(UpisUBazu.SuprotanSmerOznake("006BARNIS26", "007NISBAR26"));
            Assert.IsTrue(UpisUBazu.SuprotanSmerOznake("HER-SAD 89", "SAD-HER89"));
            Assert.IsFalse(UpisUBazu.SuprotanSmerOznake("008NISBAR26", "007NISBAR26"), "isti smer");
            Assert.IsFalse(UpisUBazu.SuprotanSmerOznake("288F", "279F"));
        }

        [TestMethod]
        public void K14_isti_CUV_u_dva_sablona_u_istom_PDF_u_je_jedan_list_UID_2205()
        {
            // „CUV Vrbas-Slavonski Brod for the wagon 338407643380 (KP, HŽ).pdf“: str. 1 po K-505 (78 sidara), str. 3 po CIT (281 sidara) – ista r57,
            // r62 „72 2330“ je početak „72 233064 3212“ → jedan list (ranije dva posla, 3745 i 3746)
            CimList L(string sablon, string r62, string r18)
            {
                var c = new CimList { Sablon = sablon };
                c.R57 = new PrevozniciRubrika { Status = StatusRubrike.Popunjeno, Tekst = "3212 KP   Vrbas - Bogojevo / Erdut\n2178 HŽC   Bogojevo / Erdut - Slavonski Brod" };
                c.R62 = new Identifikacija { Status = StatusRubrike.Popunjeno, Tekst = r62 };
                c.R18 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Tekst = r18 };
                return c;
            }
            var k505 = L("K-505", "7 2   2 3 3 0", "VRBAS\no");
            var cit = L("CIT", "7 2   2 3 3 0 6 4\no\n3 2 1 2", "o\n338407643380");
            Assert.IsTrue(LokalniCitac.IstiListDrugiObrazac(k505, cit));
            // isti šablon – to su primerci ili drugi listovi (postojeća pravila), ne ovo pravilo
            Assert.IsFalse(LokalniCitac.IstiListDrugiObrazac(L("CIT", "7 2 2 3 3 0", "x"), cit));
            // druga r62 (druga stanica) – drugi list
            Assert.IsFalse(LokalniCitac.IstiListDrugiObrazac(L("K-505", "7 2 1 1 1 1", "x"), cit));
            // druga r57 – drugi list
            var drugi = L("K-505", "7 2 2 3 3 0", "x");
            drugi.R57.Tekst = "3212 KP   Subotica - Kelebia";
            Assert.IsFalse(LokalniCitac.IstiListDrugiObrazac(drugi, cit));
            // druga kola (oba lista sa ispravnim brojem kola) – drugi list
            var dk = Kola("33804960", 2);
            Assert.IsFalse(LokalniCitac.IstiListDrugiObrazac(L("K-505", "722330", dk[0]), L("CIT", "722330643212", dk[1])));
        }

        [TestMethod]
        public void K14_spisak_voza_od_27_kola_nije_spisak_CUV_a_jednih_kola_UID_2279()
        {
            // Kol65.pdf (voz 293, 27 kola) sadrži i kola 33840764338-0 CUV-a – ranije naknadno vezan za posao CUV-a (1 kolo ≠ 27 stavki)
            Assert.IsTrue(UpisUBazu.SpisakNijePosla(27, 1, 1));
            // CIM sa 2 kola u r18 i „27 kola“ u r21 (BrojKola 27) – spisak je spisak posla
            Assert.IsFalse(UpisUBazu.SpisakNijePosla(27, 2, 27));
            // spisak istih kola (pretežno u poslu) se vezuje i kada je veći
            Assert.IsFalse(UpisUBazu.SpisakNijePosla(9, 8, 3));
            // posao bez poznatog broja kola – postojeće pravilo
            Assert.IsFalse(UpisUBazu.SpisakNijePosla(27, 1, 0));
        }

        [TestMethod]
        public void KPAR_tranzit_istih_kola_u_suprotnom_smeru_je_predlog_para_RO39()
        {
            // RO39: 3748 prazan Busca → Ortisoara (Šid gr. 382 → Vršac gr. 94), 3747 pun Ortisoara → Busca (94 → 382)
            Assert.IsTrue(ParoviPoslova_TranzitSuprotanSmer(382, 94, 94, 382));
            Assert.IsFalse(ParoviPoslova_TranzitSuprotanSmer(382, 94, 382, 94), "isti smer nije par");
            Assert.IsFalse(ParoviPoslova_TranzitSuprotanSmer(382, 94, 94, 274), "druga granica");
            Assert.IsFalse(ParoviPoslova_TranzitSuprotanSmer(382, null, null, 382));
            var t = UpisUBazu.PorukaTranzitPar(3748, 3747, 100);
            StringAssert.Contains(t, "Predlog para tranzita 3747 + 3748");
            Assert.IsTrue(ObradaPoruke.BitnoInterno(t));
        }

        private static bool ParoviPoslova_TranzitSuprotanSmer(int? a1, int? a3, int? b1, int? b3) => UpisUBazu.TranzitSuprotanSmer(a1, a3, b1, b3);

        [TestMethod]
        public void K12_upozorenje_o_prekidu_sanduceta_i_van_maila()
        {
            var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cimprovera_k12_" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                var od = new DateTimeOffset(new DateTime(2026, 12, 7, 23, 57, 0, DateTimeKind.Local));
                PrekidVeze p = null; bool posalji = false;
                for (int i = 0; i < 3; i++) { var r = PrekidVeze.Neuspeh(p, od.AddSeconds(20 * i), "No such host is known"); p = r.prekid; posalji = r.posaljiUpozorenje; }
                Assert.IsTrue(posalji, "posle 3 prolaza");
                var poruke = new List<string>();
                var f = PrekidVeze.ZapisiVanMaila(dir, "Agent ne može da pročita sanduče", od.AddMinutes(1), poruke.Add);
                StringAssert.EndsWith(f, "UPOZORENJE_20261207.txt");
                StringAssert.Contains(System.IO.File.ReadAllText(f), "Agent ne može da pročita sanduče");
                var t = PrekidVeze.Oporavak(p, new DateTimeOffset(new DateTime(2026, 12, 8, 2, 11, 0, DateTimeKind.Local)), 5);
                StringAssert.Contains(t, "Prekid od 07.12. 23:57 do 08.12. 02:11");
            }
            finally { try { System.IO.Directory.Delete(dir, true); } catch { } }
        }

        [TestMethod]
        public void V4_grupa_bez_masa_i_spiska_je_bitan_INTERNO()
        {
            var t = UpisUBazu.PorukaGrupaBezMasa(3476, 2);
            StringAssert.Contains(t, "grupa 2: grupa bez masa i spiska – čeka CIT 23");
            Assert.IsTrue(ObradaPoruke.BitnoInterno(t));
        }
    }
}
