using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.8: B1, B2, W1, W2, W5, W6, W7.</summary>
    public partial class V338Tests
    {
        // ------------------------------------------------------------------------------------------- B1) početna teretnica iz r18/r21

        private static readonly string[] Kola4048 = { "37807867725-9", "37807868019-6", "37807867713-5", "37807867723-4" };

        [TestMethod]
        public void B1_4048_cetiri_CIM_po_jedna_kola_cetiri_stavke_mase_iz_r25()
        {
            // UID 2802 (VTG, Piroska → Požega): 4 CIM-a po jedna kola; r25 T/N/B po kolima (kg)
            var mase = new[] { (20920.0, 52580.0, 73500.0), (21630.0, 52070.0, 73700.0), (21000.0, 50500.0, 71500.0), (21550.0, 51450.0, 73000.0) };
            var zap = Kola4048.Select((k, i) => new ZapisTl { Kola = { k }, BrojKola = 1, Tara = mase[i].Item1, Neto = mase[i].Item2, Bruto = mase[i].Item3, Smer = 1 }).ToList();
            // primerak istog lista (ista kola) – bez duplikata
            zap.Add(new ZapisTl { Kola = { Kola4048[0] }, BrojKola = 1, Tara = 20920, Neto = 52580, Bruto = 73500, Smer = 1 });
            var s = UpisUBazu.KolaIzListova(zap);
            Assert.AreEqual(4, s.Kola.Count);
            CollectionAssert.AreEqual(Kola4048.Select(BrojKolaUic.Cifre).ToArray(), s.Kola.Select(k => k.Broj).ToArray(), "redom listova");
            var st = UpisUBazu.Stavke(s, "");
            Assert.AreEqual(206.6m, st.Sum(x => x.Neto));
            Assert.AreEqual(85.1m, st.Sum(x => x.Tara));
            Assert.AreEqual(291.7m, st.Sum(x => x.Neto + x.Tara));
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, st.Select(x => x.Rb).ToArray());
        }

        [TestMethod]
        public void B1_jedan_CIM_vise_kola_i_strane_bez_masa_po_kolima_i_bez_neispravnih_brojeva()
        {
            // jedan CIM na više strana: kola u r18 na str. 1 i 2 (zapis ima sva kola), mase r25 su zbir – ne idu po kolima
            var k = V337Tests.Kola("3380497", 3);
            var s = UpisUBazu.KolaIzListova(new[] { new ZapisTl { Kola = k.Concat(new[] { "33804970001-0" }).ToList(), BrojKola = 3, Neto = 150000, Tara = 66000, Smer = 2 } });
            Assert.AreEqual(3, s.Kola.Count, "broj sa pogrešnom kontrolnom cifrom se ne upisuje");
            Assert.IsTrue(s.Kola.All(x => x.NetoKg == null && x.TaraKg == null));
        }

        [TestMethod]
        public void B1_2875_4051_CUV_jedna_kola_jedna_stavka_prazna()
        {
            var s = UpisUBazu.KolaIzListova(new[] { new ZapisTl { Kola = { "338407643430" }, BrojKola = 1, Prazna = true, Tara = 23500, Smer = 1 } });
            Assert.AreEqual(1, s.Kola.Count);
            var st = UpisUBazu.Stavke(s, "9922");
            Assert.AreEqual(0m, st[0].Neto); Assert.AreEqual(23.5m, st[0].Tara);
        }

        [TestMethod]
        public void B1_prioritet_r18_najnizi_CIT23_zamenjuje_i_razlike_u_INTERNO()
        {
            Assert.AreEqual(7, UpisUBazu.PrioritetSpiska(new Dokument { Izvor = UpisUBazu.IzvorR18, Fajl = "CIM.pdf" }));
            string z;
            Assert.IsTrue(UpisUBazu.NovaVerzijaBolja(1, 7, 4, 4, false, null, null, out z), "CIT 23 (tekst) zamenjuje početnu teretnicu");
            Assert.IsTrue(UpisUBazu.NovaVerzijaBolja(4, 7, 4, 4, false, null, null, out z), "i CIT 23 preko API-ja");
            var stare = new Dictionary<string, Dictionary<string, object>>
            {
                ["37807867725-9"] = new Dictionary<string, object> { ["Tara"] = 20.92m, ["Neto"] = 52.58m },
                ["37807868019-6"] = new Dictionary<string, object> { ["Tara"] = 21.63m, ["Neto"] = 52.07m },
            };
            Assert.IsNull(UpisUBazu.RazlikePocetne(stare, new List<UpisUBazu.StavkaVrednosti>
            {
                new UpisUBazu.StavkaVrednosti { BrojKola = "37807867725-9", Tara = 20.92m, Neto = 52.58m },
                new UpisUBazu.StavkaVrednosti { BrojKola = "37807868019-6", Tara = 21.63m, Neto = 52.07m },
            }), "potvrda – bez razlika");
            var r = UpisUBazu.RazlikePocetne(stare, new List<UpisUBazu.StavkaVrednosti>
            {
                new UpisUBazu.StavkaVrednosti { BrojKola = "37807867725-9", Tara = 20.92m, Neto = 55.0m },
                new UpisUBazu.StavkaVrednosti { BrojKola = "37807867713-5", Tara = 21.0m, Neto = 50.5m },
            });
            StringAssert.Contains(r, "kola samo u r18/r21: 37807868019-6");
            StringAssert.Contains(r, "kola samo na spisku: 37807867713-5");
            StringAssert.Contains(r, "37807867725-9 neto");
        }

        // ------------------------------------------------------------------------------------------- B2) partner po najbližem nazivu

        private static Poklapanje PkB2()
        {
            var s = UpisUBazuTests.Sif();
            s.Partneri.Add(new PartnerZapis { PaSifra = 3005, PaNaziv = "BIGE HOLDING Kft", Drzava = "HU" });
            s.Partneri.Add(new PartnerZapis { PaSifra = 3148, PaNaziv = "L Q A d.o.o.", Drzava = "SRB" });
            s.Partneri.Add(new PartnerZapis { PaSifra = 5001, PaNaziv = "KARGO TRANS SABAC d.o.o.", Drzava = "SRB" });
            s.Partneri.Add(new PartnerZapis { PaSifra = 5002, PaNaziv = "KARGO TRANS SOMBOR d.o.o.", Drzava = "SRB" });
            return new Poklapanje(s.Pripremi());
        }

        [TestMethod]
        public void B2_BIGE_Ker_es_Term_Kft_je_3005()
        {
            Assert.AreEqual(Slicnost.Partner("BIGE HOLDING Kft"), Slicnost.Partner("BIGE HOLDING Ker.és Term.Kft"));
            Assert.AreEqual(Slicnost.Partner("BIGE HOLDING Kft"), Slicnost.Partner("BIGE HOLDING Kereskedelmi és Termelő Kft."));
            var p = PkB2().Partner("BIGE HOLDING Ker.és Term.Kft", uloga: "posiljalac");
            Assert.AreEqual(3005, p.Id, p.ToString());
        }

        [TestMethod]
        public void B2_LQA_doo_je_3148()
        {
            var p = PkB2().Partner("LQA d.o.o.", uloga: "posiljalac");
            Assert.AreEqual(3148, p.Id, p.ToString());
        }

        [TestMethod]
        public void B2_najblizi_naziv_ispod_085_upisuje_se_uz_napomenu_i_INTERNO()
        {
            var pk = PkB2();
            var p = pk.Partner("BIGE HOLDNG Trade Kft", uloga: "posiljalac");
            Assert.AreEqual(3005, p.Id, p.ToString());
            if (p.Pouzdanost < 85)
            {
                StringAssert.Contains(p.Napomena, "najbliži naziv");
                Assert.AreEqual(1, pk.NajbliziNazivi.Count);
            }
        }

        [TestMethod]
        public void B2_dva_bliska_kandidata_ostaje_prazno()
        {
            var p = PkB2().Partner("KARGO TRANS SAD", uloga: "posiljalac");
            Assert.IsNull(p.Id, p.ToString());
        }

        [TestMethod]
        public void B2_nijedan_kandidat_prazno()
        {
            var p = PkB2().Partner("Potpuno Nepoznata Firma Zrt", uloga: "posiljalac");
            Assert.IsNull(p.Id, p.ToString());
        }

        // ------------------------------------------------------------------------------------------- W1) instrukcija za CIM

        [TestMethod]
        public void W1_instrukcija_za_CIM_nije_tovarni_list()
        {
            Assert.AreEqual(TipDokumenta.Uputstvo, Prilozi.ExcelCitac.TipPoImenu("CIM instrukcije Smederevo- Eperjeske KP.xlsx"));
            Assert.AreEqual(TipDokumenta.Uputstvo, Prilozi.ExcelCitac.TipPoImenu("CIM instrukci Smederevo- Eperjeske KP.xlsx"));
            Assert.AreEqual(TipDokumenta.Uputstvo, Prilozi.ExcelCitac.TipPoImenu("Instrukcije za CIM UTVA.xlsx"));
            Assert.AreEqual(TipDokumenta.Uputstvo, Prilozi.ExcelCitac.TipPoImenu("Instructions for CIM.xlsx"));
            Assert.AreEqual(TipDokumenta.Uputstvo, Prilozi.ExcelCitac.TipPoImenu("Versandauftrag 4711.xlsx"));
            Assert.AreEqual(TipDokumenta.Uputstvo, Prilozi.ExcelCitac.TipPoImenu("Frachtbriefdaten Zug 45.xlsx"));
            Assert.AreNotEqual(TipDokumenta.Uputstvo, Prilozi.ExcelCitac.TipPoImenu("CIM 55 17699-0 5059 09120-4.xlsx"));
            Assert.AreNotEqual(TipDokumenta.Uputstvo, Prilozi.ExcelCitac.TipPoImenu("Najava voza Futog - Venezia GMI.xlsx"));
            StringAssert.Contains(Citanje.LokalniCitac.UputstvoZaPrevoz("Pošiljalac UTVA … Primalac …", "INSTRUKCIJE ZA CIM", "nalog.pdf"), "instrukcija za CIM");
            Assert.IsTrue(ObradaPoruke_Bitno("Instrukcija za CIM „x.xlsx“ – nalog KP-u za ispostavljanje tovarnog lista"));
        }

        private static bool ObradaPoruke_Bitno(string x) => ObradaPoruke.BitnoInterno(x);

        // ------------------------------------------------------------------------------------------- W2) država skraćenicom

        [TestMethod]
        public void W2_RS_BiH_i_skracenice_su_drzava()
        {
            Assert.AreEqual("BA", Zemlje.Iso("BiH"));
            Assert.AreEqual("RS", Zemlje.Iso("RS"));
            Assert.AreNotEqual("", Zemlje.Nadji("75400 Zvornik, RS BiH"));
            Assert.IsNotNull(Zemlje.Iso(Zemlje.Nadji("75400 Zvornik, RS BiH")));
            Assert.IsNotNull(Zemlje.Iso(Zemlje.Nadji("Trg 4\n71000 Sarajevo B&H")));
            Assert.IsNotNull(Zemlje.Iso(Zemlje.Nadji("Via Roma 1, 12037 Saluzzo (CN) Italia")));
            Assert.IsNotNull(Zemlje.Iso(Zemlje.Nadji("Hauptstr. 5, 47803 Krefeld, Deutschland")));
            Assert.AreEqual("", Zemlje.Nadji("Industrijska zona bb, 75400 Zvornik"), "bez države – GREŠKA ostaje");
        }

        // ------------------------------------------------------------------------------------------- W5, W6, W7

        [TestMethod]
        public void W5_spisak_bez_posla_je_bitan_INTERNO_i_trazi_se_po_kolima()
        {
            Assert.IsTrue(ObradaPoruke.BitnoInterno("Upisan spisak bez posla: „GG058_empty.xls“ (15 kola, nedostaje CIM/CUV) – posao kojim su kola ušla nije pronađen"));
            Assert.IsTrue(ObradaPoruke.BitnoInterno("Prilog „GG058_empty.xls“ (dokument 1) nije u folderu posla – sadržaj nije dostupan"));
            Assert.IsTrue(ObradaPoruke.BitnoInterno("Prilozi posla: folder „\\\\192.168.1.6\\ai\\Agent CIM“ nije dostupan (virus)"));
            var kod = Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "UpisUBazu.cs");
            Assert.IsTrue(kod.IndexOf("PosaoUlaskaPoKolima(spisak", StringComparison.Ordinal) < kod.IndexOf("PosaoUlaskaPoStanicama(spisak", StringComparison.Ordinal), "po kolima pre stanica");
        }

        [TestMethod]
        public void W6_W7_kod()
        {
            StringAssert.Contains(Kod("Saobracaj.Agent.CimProvera.Jezgro", "Pravila", "Provere.cs"), "R9NesigurnaUzSpisak(k)) yield break;   // v3.3.8 (W6)");
            StringAssert.Contains(Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "UpisUBazu.cs"), "UPDATE planiranje.tmpJobs SET Izmenio = @kor WHERE Izmenjeno >= @t0");
        }
            // ------------------------------------------------------------------------------------------- C1) spisak je drugi deo voza posla (3703)

        [TestMethod]
        public void C1_3703_spisak_10_kola_dopunjuje_teretnicu_11_kola_do_21()
        {
            var listovi = new List<UpisUBazu.ListBezKola> { new UpisUBazu.ListBezKola { BrojKola = 11, NetoKg = 492550 }, new UpisUBazu.ListBezKola { BrojKola = 10, NetoKg = 449200 } };
            var r = UpisUBazu.DeoSpiska(10, 449200, 0, 11, 21, listovi, true);
            Assert.IsNotNull(r);
            StringAssert.Contains(r, "11 + 10 = 21");
            Assert.IsNull(UpisUBazu.DeoSpiska(10, 449200, 0, 11, 20, listovi, true), "zbir prelazi broj kola grupe (C2)");
            Assert.IsNull(UpisUBazu.DeoSpiska(10, 470000, 0, 11, 21, listovi, true), "neto se razlikuje > 0,5 %");
            Assert.IsNull(UpisUBazu.DeoSpiska(10, 449200, 0, 11, 21, listovi, false), "druge stanice");
            Assert.IsNull(UpisUBazu.DeoSpiska(10, 449200, 10, 21, 21, listovi, true), "sva kola su već u teretnici – nije dopuna");
            Assert.IsNull(UpisUBazu.DeoSpiska(10, 449200, 0, 11, null, listovi, true), "broj kola grupe nepoznat");
        }

        [TestMethod]
        public void C1_ista_kola_sa_teretnicom_i_iste_stanice()
        {
            Assert.IsNotNull(UpisUBazu.DeoSpiska(10, 0, 1, 11, 20, null, true));
            Assert.IsNull(UpisUBazu.DeoSpiska(10, 0, 0, 11, 21, null, true), "bez istih kola i bez lista istog broja kola i mase");
        }

        [TestMethod]
        public void C1_kod_vezan_pre_teretnice_bez_posla()
        {
            var u = Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "UpisUBazu.cs");
            var i = u.IndexOf("PosaoDelaSpiska(spisak", StringComparison.Ordinal);
            Assert.IsTrue(i > 0 && i < u.IndexOf("natovarenih kola) – nema tovarnog lista istog voza", StringComparison.Ordinal));
        }
            // ------------------------------------------------------------------------------------------- E5) AU7 – r25 drugog reda veličine

        [TestMethod]
        public void E5_AU7_r25_011100_tons_ne_odbacuje_uskladjen_spisak_UID_1258()
        {
            Assert.IsTrue(UpisUBazu.SpisakUskladjen(1100.000m, 495.000m, 1595.000m));
            Assert.IsFalse(UpisUBazu.SpisakUskladjen(11.100m, 495.000m, 1595.000m));
            Assert.IsFalse(UpisUBazu.SpisakUskladjen(1100.000m, null, 1595.000m));
            var t = UpisUBazu.RedVelicineR25(1100000, 11100);
            Assert.IsNotNull(t);
            StringAssert.Contains(t, "red veličine");
            StringAssert.Contains(t, "upisan spisak (CIT 23");
            Assert.IsNull(UpisUBazu.RedVelicineR25(1100000, 1098000), "mala razlika ide po 1.1.2, ne kao red veličine");
            Assert.IsNull(UpisUBazu.RedVelicineR25(1100000, 0));
            StringAssert.Contains(Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "UpisVoza.cs"), "r25 > 0 && r25Uskladjen && !spisakUskladjen ? r25 : (double?)null");
        }
            // ------------------------------------------------------------------------------------------- C3) spisak predaje (UID 2785)

        [TestMethod]
        public void C3_spisak_predaje()
        {
            Assert.IsTrue(UpisUBazu.SpisakPredaje("Poročilo o prehodu vagonov 47586.pdf"));
            Assert.IsTrue(UpisUBazu.SpisakPredaje("Wagenübergabenachweis Zug 45895"));
            Assert.IsFalse(UpisUBazu.SpisakPredaje("CIT 23 wagon list 26G742.xlsx"));
            Assert.AreEqual("47586", UpisUBazu.BrojVozaPredaje("Poročilo o prehodu 47586.pdf"));
            Assert.IsNull(UpisUBazu.BrojVozaPredaje("Poročilo o prehodu 09.12.2026.pdf"), "datum nije broj voza");
            var k = Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "SamoSpisak.cs");
            StringAssert.Contains(k, "var vrsta = SpisakPredaje(ime) ? \"Spisak predaje\" : \"Samo CIT 23\";");
            StringAssert.Contains(k, "SvaKola31(s) || imaList ? \"\" : \" Nedostaje CIM/CUV za odlazak");
            StringAssert.Contains(k, "'BROJ_VOZA', @v, @r, 90");
        }

        [TestMethod]
        public void B2_reci_naziva_moraju_biti_iste_u_pojasu_070_085()
        {
            Assert.IsFalse(Poklapanje.IsteReci("EVRO TRANS", "EVRO"), "Evro Trans doo ≠ EVRO (BG)");
            Assert.IsTrue(Poklapanje.IsteReci("LQA", "L Q A"));
            Assert.IsTrue(Poklapanje.IsteReci("BIGE HOLDNG", "BIGE HOLDING"));
            Assert.IsFalse(Poklapanje.IsteReci("PKP CARGO SPOLKA AKCYJNA", "PKP CARGO CONNECT"));
        }
            // ------------------------------------------------------------------------------------------- C4 / W9) događaji po stanici + partneru (tekući obrt)

        [TestMethod]
        public void C4_dogadjaj_partner_u_tekstu_maila()
        {
            Assert.IsTrue(UpisUBazu.PartnerUTekstu("EUROLOG SYSTEM DOO", "disp@ → Eurolog: telekomanda u kvaru Golubinci–Šid, postavka u Kukujevce ne može"));
            Assert.IsFalse(UpisUBazu.PartnerUTekstu("EUROLOG SYSTEM DOO", "GP Rail: voz 45895 stigao u Šid 05:23"));
            Assert.IsFalse(UpisUBazu.PartnerUTekstu("TRANS CARGO LOGISTICS DOO", "cargo logistics transport"), "opšte reči nisu partner");
            var k = Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "UpisDogadjaja.cs");
            StringAssert.Contains(k, "stanica događaja + partner posla u mailu (tekući obrt)");
            StringAssert.Contains(k, "(ISNULL(j.StanjeGrupe1, '') = 'CEKA' OR ISNULL(j.StanjeGrupe2, '') = 'CEKA')");
        }
        [TestMethod]
        public void W9_broj_voza_samo_posao_tekuceg_obrta()
        {
            var t = new DateTime(2026, 12, 9, 12, 0, 0);
            Assert.IsTrue(UpisUBazu.IstiObrt(t.AddDays(-3), t));
            Assert.IsFalse(UpisUBazu.IstiObrt(t.AddDays(-12), t), "šatl – posao prošlog obrta je samo kandidat");
            Assert.IsFalse(UpisUBazu.IstiObrt(null, t));
            StringAssert.Contains(Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "UpisDogadjaja.cs"), "!IstiObrt(datumPosla.TryGetValue(ids[0], out var dp1)");
        }
        [TestMethod]
        public void W1_instrukcija_madjarski_i_greska_u_kucanju_UID_2885()
        {
            Assert.IsTrue(Prilozi.ExcelCitac.InstrukcijaZaCim("CIM instukció Smederevo- Eperjeske KP"), "UID 2885 / 2912");
            Assert.IsTrue(Prilozi.ExcelCitac.InstrukcijaZaCim("CIM utasítás Smederevo"));
            Assert.IsTrue(Prilozi.ExcelCitac.InstrukcijaZaCim("Instrukcije za CIM"));
            Assert.IsFalse(Prilozi.ExcelCitac.InstrukcijaZaCim("CIM Smederevo - Eperjeske KP 3212"));
            Assert.AreEqual(TipDokumenta.Uputstvo, Prilozi.ExcelCitac.TipPoImenu("CIM instukció Smederevo- Eperjeske KP.xlsx"));
            StringAssert.Contains(Kod("Saobracaj.Agent.CimProvera.Jezgro", "Obrada.cs"), "var tovarni = celije == null || instrukcija || om != null ? null : lc?.TovarniIzTabele(");
        }
        [TestMethod]
        public void R_L363_kljuc_po_referenci_nije_isti_list_voz_7_nije_nova_verzija_voza_06_UID_2863()
        {
            Assert.IsTrue(UpisUBazu.VezaPoReferenci("ref:KP4226|391|1350"), "referenca KP 42/26 je ista za sve vozove ALRO");
            Assert.IsFalse(UpisUBazu.VezaPoReferenci("r62:72 0044 123456"));
            Assert.IsFalse(UpisUBazu.VezaPoReferenci(null));
            Assert.IsFalse(UpisUBazu.VezaPoReferenci("ref:284F|231|480"), "referenca = broj voza 284F ostaje jaka veza (3.3.6 K8, UID 1617 + 2169)");
            var kod = Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "UpisVoza.cs");
            StringAssert.Contains(kod, "veza = (VezaPoReferenci(l.P.KljucPosiljke) ? \"referenca i relacija \" : \"ključ \") + l.P.KljucPosiljke;");
            // v3.3.9 (#139): provera drugog obrta preskače se samo za jaku vezu (pun r62) – strože od 3.3.8 („ključ …“)
            StringAssert.Contains(kod, "!JakaVeza(veza) && !noviPosloviMaila.Contains(id.Value) && DrugiObrt(");
            Assert.IsFalse(UpisUBazu.JakaVeza("ključ ref:KP4226|391|1350"));
            Assert.IsTrue(UpisUBazu.JakaVeza("ključ r62:72-233064-3212-175201"));
        }
            [TestMethod]
        public void R_L364_ime_Instrukcie_ne_cini_uputstvo_od_obrasca_CUV_arhiva_314()
        {
            const string ime = "CUV_Instrukcie_ Prahovo - Bratislava Pálenisko.pdf";
            Assert.IsNull(Citanje.LokalniCitac.UputstvoZaPrevoz("Wagenbrief CUV / Lettre wagon CUV  1 Absender  4 Empfänger  Prahovo  Bratislava Pálenisko", "", ime),
                          "popunjen obrazac CUV (K-505) sa „Instrukcie“ u imenu je tovarni list");
            StringAssert.Contains(Citanje.LokalniCitac.UputstvoZaPrevoz("Pošiljalac UTVA, roba, stanica uputna Eperjeske", "", "CIM instrukcije Smederevo.pdf"), "instrukcija za CIM");
            StringAssert.Contains(Citanje.LokalniCitac.UputstvoZaPrevoz("Wagenbrief CUV …", "INSTRUKCIJE ZA CIM", ime), "instrukcija za CIM", "natpis u zaglavlju i dalje važi");
            Assert.IsTrue(Citanje.LokalniCitac.ObrazacTovarnogLista("FRACHTBRIEF CIM"));
            StringAssert.Contains(Kod("Saobracaj.Agent.CimProvera.Jezgro", "Citanje", "LokalniCitac.cs"), "if (poImenu == TipDokumenta.Uputstvo && formaCim && sidara >= 8) poImenu = null;");
        }
    }
}
