using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.5.0 – D3.1 jedinstveni klasifikator (R-L553), D3.3 heš strane posle normalizacije slike (R-L554), M7 (A3.2).</summary>
    [TestClass]
    public class V350KlasifikatorTests
    {
        private static KlasaStrane O(string tekst, string zaglavlje = "", string tip = "ostalo", string razlog = "", int sidara = 0, string fajl = "", string apiVrsta = "", double apiSig = 0, string naslov = "", string format = "pdf-tekst") =>
            Klasifikator.Oceni(new Klasifikator.Ulaz { Tekst = tekst, Zaglavlje = zaglavlje, TipPravila = tip, RazlogPravila = razlog, Sidara = sidara, Fajl = fajl, ApiVrsta = apiVrsta, ApiSigurnost = apiSig, NaslovMaila = naslov, Format = format });

        // ------------------------------------------------------------------ D3.1 klase i ocena

        [TestMethod, TestCategory("V350")]
        public void D31_dozvola_CD_Cargo_je_dozvola_sigurno_i_nije_list()
        {
            // R-L465 / UID 3711, 3726: „Permission No 054/26“ – dozvola, ne ručna provera zbog naslova
            var k = O("ČD Cargo, a.s.\nPermission No 054/26\nfor the carriage of exceptional consignment\nvalid until 31.12.2026", "ČD Cargo Permission No 054/26");
            Assert.AreEqual(Klasifikator.Dozvola, k.Klasa, k.Opis());
            Assert.IsTrue(k.Sigurna, k.Opis());
            Assert.IsTrue(Klasifikator.SigurnoNijeList(k, 5), k.Opis());
        }

        [TestMethod, TestCategory("V350")]
        public void D31_cim_sa_fakturom_i_MRN_u_r9_ostaje_cim()
        {
            // r9 tovarnog lista navodi priloge („Rechnung Nr 123“, „MRN 26RO…“) – to nije naslov fakture ni carinskog obrasca
            var tekst = "FRACHTBRIEF CIM / LETTRE DE VOITURE CIM\n9 Rechnung Nr 2026/118, MRN 26RO1234567890ABCD\n62 53 30225 1283 209597";
            var k = O(tekst, "FRACHTBRIEF CIM", TipDokumenta.Cim, "frachtbrief cim", 45);
            Assert.AreEqual(Klasifikator.Cim, k.Klasa, k.Opis());
            Assert.IsTrue(k.Sigurna);
            Assert.IsFalse(Klasifikator.SigurnoNijeList(k, 45));
        }

        [TestMethod, TestCategory("V350")]
        public void D31_faktura_samo_u_sredini_strane_ne_skida_rucnu_proveru()
        {
            // naslov klase nije u zaglavlju – klasifikator ne sme da skine ručnu proveru strane koja liči na obrazac
            var k = O("razni natpisi rubrika\n9 Commercial invoice no 55\nIBAN RS35…", "", sidara: 8);
            Assert.AreEqual(Klasifikator.Faktura, k.Klasa, k.Opis());
            Assert.IsFalse(Klasifikator.SigurnoNijeList(k, 8), "bez naslova u zaglavlju nema skidanja ručne provere");
        }

        [TestMethod, TestCategory("V350")]
        public void D31_ime_fajla_i_naslov_maila_nisu_presudni()
        {
            // UID 3760 „KP - TMK-TRAIN Kft..docx“ / naslov „CIM“ – samo slab znak
            var k = O("", fajl: "CIM tovarni list.pdf", naslov: "FW: CIM 26G750");
            Assert.IsFalse(k.Sigurna, k.Opis());
            var k2 = O("Lorem ipsum dolor sit amet", fajl: "Frachtbrief CIM.pdf");
            Assert.IsTrue(k2.Ocena < Klasifikator.Prag, k2.Opis());
        }

        [TestMethod, TestCategory("V350")]
        public void D31_ugovor_Train_Handover_Agreement_je_ugovor()
        {
            var tekst = "TRAIN HANDOVER AGREEMENT\nArticle 1\nContractual parties\n1.1 The parties to this agreement\n2.3 Contractual obligations\n3.1 Handover of the train";
            var k = O(tekst, "TRAIN HANDOVER AGREEMENT", TipDokumenta.Ostalo, "", 0, "KP - TMK-TRAIN Kft..docx", format: "word");
            Assert.AreEqual(Klasifikator.Ugovor, k.Klasa, k.Opis());
            Assert.IsTrue(k.Sigurna, k.Opis());
        }

        [TestMethod, TestCategory("V350")]
        public void D31_carinski_VDD_nije_spisak_kola()
        {
            // P2 iz 3.4.0 / UID 3882: VDD (češki izvozni dokument) sa brojevima kola nije spisak
            var tekst = "VÝVOZNÍ DOPROVODNÝ DOKLAD\nMRN 26CZ59000012345678\n31 54 7920 001-2\n31 54 7920 002-0\n31 54 7920 003-8";
            var k = O(tekst, "VÝVOZNÍ DOPROVODNÝ DOKLAD MRN 26CZ59000012345678", TipDokumenta.IzvoznaDeklaracija, "vdd, mrn");
            Assert.AreEqual(Klasifikator.Carinski, k.Klasa, k.Opis());
            Assert.IsTrue(k.Sigurna);
        }

        [TestMethod, TestCategory("V350")]
        public void D31_API_sigurnost_je_znak()
        {
            var k = O("nečitljiv sken", "", apiVrsta: "commercial invoice", apiSig: 0.97, format: "sken");
            Assert.AreEqual(Klasifikator.Faktura, k.Klasa, k.Opis());
            Assert.IsTrue(Klasifikator.SigurnoNijeList(k, 3), k.Opis());
            Assert.AreEqual(Klasifikator.Dozvola, Klasifikator.KlasaApiVrste("permission letter"));
            Assert.AreEqual(Klasifikator.Cim, Klasifikator.KlasaApiVrste("CIM consignment note"));
        }

        [TestMethod, TestCategory("V350")]
        public void D31_tipovi_citaca_u_klase_prema_potvrdi()
        {
            // potvrda 3.5.0: EX/VDD/TAD → carinski, T2 → carinski, plan → PLAN (TipDokumenta ostaje NAJAVA), K-200 → K200
            Assert.AreEqual(Klasifikator.Carinski, Klasifikator.KlasaTipa(TipDokumenta.TranzitnaDeklaracija));
            Assert.AreEqual(Klasifikator.Plan, Klasifikator.KlasaTipa(TipDokumenta.Najava, "nedeljni plan SAD-HER"));
            Assert.AreEqual(Klasifikator.Najava, Klasifikator.KlasaTipa(TipDokumenta.Najava, "najava voza"));
            Assert.AreEqual(Klasifikator.K200, Klasifikator.KlasaTipa(TipDokumenta.Interni));
            Assert.AreEqual(Klasifikator.K501, Klasifikator.KlasaTipa(TipDokumenta.Cim, "K501 – domaći tovarni list"));
            Assert.AreEqual(Klasifikator.Cit23, Klasifikator.KlasaTipa(TipDokumenta.SpisakKola));
        }

        [TestMethod, TestCategory("V350")]
        public void D31_uskladjivanje_strana_lista_i_sukob()
        {
            var rez = new RezultatPriloga();
            rez.Dokumenti.Add(new Dokument { Tip = TipDokumenta.Cim, Strane = { 1, 2 } });
            rez.Klase.Add(new KlasaStrane { Strana = 1, Klasa = Klasifikator.Ostalo, Ocena = 0.3 });
            rez.Klase.Add(new KlasaStrane { Strana = 2, Klasa = Klasifikator.Faktura, Ocena = 0.8, Sigurna = true });
            LokalniCitac.UskladiKlase(rez);
            Assert.AreEqual(Klasifikator.Cim, rez.Klase[0].Klasa, "nesigurna strana lista dobija klasu dokumenta");
            Assert.AreEqual(Klasifikator.Faktura, rez.Klase[1].Klasa, "sigurna druga klasa ostaje – sukob");
            Assert.IsTrue(rez.Klase[1].Razlozi.Any(r => r.StartsWith("SUKOB")));
        }

        // ------------------------------------------------------------------ D3.4 (R-L555): invarijanta rubrike za izbor OCR / API

        [TestMethod, TestCategory("V350")]
        public void D34_invarijanta_broja_kola_mase_i_r62()
        {
            var dobro = "33 87 393 8011 5";
            Assert.IsTrue(Baza.BrojKolaUic.KontrolnaIspravna(dobro), "test pretpostavlja ispravnu kontrolnu cifru");
            var (p1, ok1, _) = CitanjeApi.Invarijanta("21", "Kola " + dobro, null, null);
            Assert.IsTrue(p1 && ok1);
            var (p2, ok2, r2) = CitanjeApi.Invarijanta("21", "Kola 33 87 393 8011 4", null, null);
            Assert.IsTrue(p2 && !ok2, r2);
            var (p3, ok3, _) = CitanjeApi.Invarijanta("25", "Netto 21500 Tara 23000 Brutto 44500", null, null);
            Assert.IsTrue(p3 && ok3);
            var (p4, ok4, r4) = CitanjeApi.Invarijanta("25", "Netto 21500 Tara 23000 Brutto 54500", null, null);
            Assert.IsTrue(p4 && !ok4, r4);
            var (p5, ok5, r5) = CitanjeApi.Invarijanta("62", "53 30225 / 1283", null, null);
            Assert.IsTrue(p5 && !ok5, "nepotpuna r62: " + r5);
            var (p6, ok6, _) = CitanjeApi.Invarijanta("1", "Nova Alumina d.o.o.", null, null);
            Assert.IsFalse(p6, "naziv nema invarijantu");
            Assert.IsTrue(ok6);
        }

        // ------------------------------------------------------------------ D3.2 (R-L556): .doc rezervni put

        private static byte[] PrilogIzArhive(int uid, string kraj)
        {
            var eml = @"S:\Agenti\CimProvera\arhiva\INBOX\" + uid + ".eml";
            if (!File.Exists(eml)) return null;
            var m = MimeKit.MimeMessage.Load(eml);
            foreach (var a in m.Attachments.OfType<MimeKit.MimePart>())
                if ((a.FileName ?? "").EndsWith(kraj, StringComparison.OrdinalIgnoreCase))
                    using (var ms = new MemoryStream()) { a.Content.DecodeTo(ms); return ms.ToArray(); }
            return null;
        }

        [TestMethod, TestCategory("V350")]
        public void D32_tekst_iz_binarnog_doc_3880()
        {
            var b = PrilogIzArhive(3880, ".doc");
            if (b == null) Assert.Inconclusive("nema arhive UID 3880 (S:)");
            var t = Prilozi.WordUPdf.TekstIzBinarnogDoc(b);
            Assert.IsNotNull(t, "rezervni put mora dati tekst");
            StringAssert.Contains(t.ToLowerInvariant(), "polesella", t.Length > 400 ? t.Substring(0, 400) : t);
            Assert.IsNull(Prilozi.WordUPdf.TekstIzBinarnogDoc(new byte[600]), "nije OLE");
        }

        [TestMethod, TestCategory("V350")]
        public void A41_word_najava_GP_Rail_kolone_razmacima_3880()
        {
            // tekst strane Word najave iz 3880 (DocIO → PDF), kolone razdvojene razmacima
            var tekst = "Najava vlaka / Train announcement\nBROJ VLAKA   TRAINNUMBER   naknadno\nPOŠILJATELJ   SENDER   Eurolog\nOTPREMNI KOLODVOR   STATION OF DESPATCH   Polesella\nSTATION OF\n"
                      + "UPUTNI KOLODVOR   Sremska Mitrovica\nDESTINATION\nPRIMATELJ   CONSIGNEE   Graneexport\nROBA   GOODS-NHM   992200\nPREVOZNI PUT   TRAVELINGROUTE   S. Marof Gr/Tovanik Gr/Šid\n"
                      + "BRUTO MASA VLAKA   TRAIN BRUTOWEIGHT   500\nBROJ VAGONA   NUMBER OF WAGONS   31\nDUŽINA   TRAINLENGTH   470\nPLANNED HANDOVER OF\nPREDVIĐENA PREDAJA\nTRAIN ON …….AT   20.12.2026. 23:00\n"
                      + "DANA….. U SATI   …..\nVlak će biti primljen dana………..u sati……….kao";
            var s = NajavaPosla.IzTeksta(NajavaPosla.KoloneUTabelu(tekst), "najava.doc", 2026);
            Assert.AreEqual("Polesella", s.Od, s.Opis());
            Assert.AreEqual("Sremska Mitrovica", s.Do, s.Opis());
            Assert.AreEqual(new DateTime(2026, 12, 20, 23, 0, 0), s.Predaja, s.Opis());
            Assert.AreEqual(31, s.BrojKola);
            var opis = new StavkaNajave { BrojKola = 31 };
            NajavaPosla.Dopuni(opis, s);
            Assert.AreEqual("Polesella", opis.Od);
            Assert.AreEqual(31, opis.BrojKola, "postojeće polje se ne prepisuje");
        }

        // ------------------------------------------------------------------ M7 (A3.2)

        [TestMethod, TestCategory("V350")]
        public void A32_M7_izvestaj_bez_sigurnog_lista_se_broji()
        {
            var redovi = new[]
            {
                "{\"status\":\"Poslato\",\"poruka\":{\"uid\":\"1\",\"folder\":\"INBOX\"},\"odgovor\":[{\"vrsta\":\"izvestaj\"}],\"klasifikacija\":{\"klase\":[{\"klasa\":\"UGOVOR\",\"sigurna\":true}]}}",
                "{\"status\":\"Poslato\",\"poruka\":{\"uid\":\"2\",\"folder\":\"INBOX\"},\"odgovor\":[{\"vrsta\":\"izvestaj\"}],\"klasifikacija\":{\"klase\":[{\"klasa\":\"CIM\",\"sigurna\":true}]}}",
                "{\"status\":\"Poslato\",\"poruka\":{\"uid\":\"3\",\"folder\":\"INBOX\"},\"odgovor\":[{\"vrsta\":\"izvestaj\"}],\"klasifikacija\":{}}",
            };
            var mailovi = Saobracaj.Agent.CimProvera.Merenje.ParsirajRezultate("2026-12-17", redovi).ToList();
            Assert.AreEqual(1, Saobracaj.Agent.CimProvera.Merenje.NijeListM7(mailovi).Count);
            var m7 = Saobracaj.Agent.CimProvera.Merenje.IzRezultata(mailovi, new DateTime(2026, 12, 17)).First(x => x.Oznaka == "M7");
            Assert.IsTrue(m7.Primeri.Any(p => p.Contains("UID 1")), string.Join("; ", m7.Primeri));
        }

        // ------------------------------------------------------------------ D3.3 (R-L554): heš strane posle normalizacije slike

        private static byte[] Slika(int seme, ImageFormat f, int w = 400, int h = 560)
        {
            using (var b = new Bitmap(w, h))
            {
                using (var g = Graphics.FromImage(b))
                {
                    g.Clear(Color.White);
                    var r = new Random(seme);
                    for (int i = 0; i < 60; i++) g.FillRectangle(Brushes.Black, r.Next(w - 40), r.Next(h - 10), r.Next(5, 40), r.Next(2, 10));
                }
                using (var ms = new MemoryStream()) { b.Save(ms, f); return ms.ToArray(); }
            }
        }

        [TestMethod, TestCategory("V350")]
        public void D33_ista_slika_u_drugom_formatu_ima_isti_normalizovan_hes()
        {
            var png = Slika(7, ImageFormat.Png); var bmp = Slika(7, ImageFormat.Bmp); var druga = Slika(8, ImageFormat.Png);
            CollectionAssert.AreNotEqual(png, bmp, "bajtovi fajla se razlikuju");
            Assert.IsNotNull(Ocr.NormalizovanHes(png));
            Assert.AreEqual(Ocr.NormalizovanHes(png), Ocr.NormalizovanHes(bmp), "isti pikseli – isti heš");
            Assert.AreNotEqual(Ocr.NormalizovanHes(png), Ocr.NormalizovanHes(druga), "druga strana – drugi heš");
            Assert.AreNotEqual(Ocr.NormalizovanHes(Slika(7, ImageFormat.Png, 800, 1120)), Ocr.NormalizovanHes(png), "druge dimenzije – drugi ključ (koordinate reči)");
            Assert.IsNull(Ocr.NormalizovanHes(new byte[] { 1, 2, 3 }));
        }

        [TestMethod, TestCategory("V350")]
        public void D33_strana_iz_normalizovanog_kesa_bez_OCR_a_i_isti_kao_UID()
        {
            var kes = Path.Combine(Path.GetTempPath(), "CimProveraTest_D33_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                var png = Slika(11, ImageFormat.Png); var bmp = Slika(11, ImageFormat.Bmp);
                // tessdata ne postoji: OCR bi pao – pogodak keša se vidi po tome što nema OCR-a
                var o = new Ocr(Path.GetTempPath(), "eng") { KesFolder = kes };
                var fajlN = o.FajlKesaNormalizovano(png, 300);
                Directory.CreateDirectory(kes);
                File.WriteAllText(fajlN, "{\"Reci\":[{\"T\":\"CIM\",\"X0\":1,\"Y0\":2,\"X1\":3,\"Y1\":4,\"Pouzdanost\":0.9}],\"Napomena\":\"\",\"Ugao\":0,\"Poreklo\":\"UID 3919 S22BW-826121612480.pdf\"}");
                Ocr.TrenutnaPoruka = "UID 3941"; Ocr.TrenutniFajl = "Propilen.pdf";
                Ocr.UzmiIstiKao();
                var reci = o.Prepoznaj(bmp, out _, 300);
                Assert.AreEqual(1, reci.Count);
                Assert.AreEqual("CIM", reci[0].T);
                Assert.AreEqual(1, o.KesPogodakaNormalizovano);
                var isti = Ocr.UzmiIstiKao();
                Assert.AreEqual(1, isti.Count);
                Assert.AreEqual("UID 3919 S22BW-826121612480.pdf", isti[0]);
                // drugi put – tačan ključ (bajtovi BMP-a) je upisan
                Assert.AreEqual(1, o.Prepoznaj(bmp, out _, 300).Count);
                Assert.AreEqual(1, o.KesPogodakaNormalizovano);
            }
            finally
            {
                Ocr.TrenutnaPoruka = null; Ocr.TrenutniFajl = null;
                try { Directory.Delete(kes, true); } catch { }
            }
        }

        [TestMethod, TestCategory("V350")]
        public void D31_izjava_proizvodjaca_nije_list_i_kada_klasa_nije_sigurna()
        {
            // 3802 „50.500 KG GYÁRTÓMŰVI.pdf“: izjava proizvođača sa brojem fakture – FAKTURA/SERTIFIKAT se takmiče, ali tovarni list sigurno nije
            Assert.AreEqual(Klasifikator.Sertifikat, Klasifikator.KlasaApiVrste("manufacturer's declaration (origin of goods)"));
            var k = O("Invoice No. 2026/118  Rechnung  Gyártói nyilatkozat – manufacturer's declaration", zaglavlje: "Invoice No. 2026/118 manufacturer's declaration",
                      apiVrsta: "manufacturer's declaration (origin of goods)", apiSig: 0.98, format: "sken");
            Assert.IsTrue(Klasifikator.NisuList.Contains(k.Klasa), k.Opis());
            Assert.IsTrue(k.NijeListSigurno, k.Opis());
            Assert.IsTrue(Klasifikator.SigurnoNijeList(k, 5), k.Opis());
            Assert.IsFalse(Klasifikator.SigurnoNijeList(k, 60), "sa sidrima obrasca CIM ostaje ručna provera");
            // tovarni list sa pomenom fakture u r9 – znaci lista prevladavaju
            var cim = O("FRACHTBRIEF / LETTRE DE VOITURE CIM 62 Identifikation 9 Invoice 2026/118", zaglavlje: "LETTRE DE VOITURE CIM", tip: "cim", razlog: "40 naziva rubrika", sidara: 45);
            Assert.IsFalse(cim.NijeListSigurno, cim.Opis());
        }

        // ------------------------------------------------------------------ OP_934: klasa fajla u tmpDokument

        [TestMethod, TestCategory("V350")]
        public void D31_klasa_fajla_za_tmpDokument()
        {
            var k = new List<KlasaStrane>
            {
                new KlasaStrane { Fajl = "CIM.pdf", Strana = 1, Klasa = Klasifikator.Cim, Ocena = 0.92, Sigurna = true, Razlozi = { "obrazac CIM 45 sidara" } },
                new KlasaStrane { Fajl = "CIM.pdf", Strana = 2, Klasa = Klasifikator.Cim, Ocena = 0.81, Sigurna = true },
                new KlasaStrane { Fajl = "CIM.pdf", Strana = 3, Klasa = Klasifikator.Cit23, Ocena = 0.7 },
                new KlasaStrane { Fajl = "Faktura.pdf", Strana = 1, Klasa = Klasifikator.Faktura, Ocena = 0.9, Sigurna = true },
            };
            var (klasa, ocena, razlozi) = Saobracaj.Agent.CimProvera.Baza.UpisUBazu.KlasaFajla(k, "cim.pdf");
            Assert.AreEqual(Klasifikator.Cim, klasa);
            Assert.AreEqual(0.81, ocena, 0.001);
            StringAssert.Contains(razlozi, "str.1 CIM 0.92: obrazac CIM 45 sidara");
            StringAssert.Contains(razlozi, "str.3 CIT23");
            Assert.IsNull(Saobracaj.Agent.CimProvera.Baza.UpisUBazu.KlasaFajla(k, "nema.pdf").klasa);
        }

        [TestMethod, TestCategory("V350")]
        public void RL562_nepotpuna_r62_sa_skena_ne_razlikuje_kopiju_istih_masa()
        {
            // UID 3291/3371 (009NISBAR): „CIM … overen.pdf“ r62 „12 126019“ (0,85) i ZIJIN str. 3 „72 12601-1 3212 180800“ – isti list, iste mase r25
            var nepotpuna = new CimList { PouzdanostStrane = 0.81, R62 = new Identifikacija { Zemlja = "12", Stanica = "126019", Status = StatusRubrike.Popunjeno, Tekst = "12 126019" } };
            var puna = new CimList { PouzdanostStrane = 0.82, R62 = new Identifikacija { Zemlja = "72", Stanica = "12601", Preduzece = "3212", Broj = "180800", Status = StatusRubrike.Popunjeno, Tekst = "72 12601-1 3212 180800" } };
            var digitalna = new CimList { PouzdanostStrane = 0, R62 = new Identifikacija { Zemlja = "12", Stanica = "126019", Status = StatusRubrike.Popunjeno } };
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Pravila.Motor.R62Nepouzdana(nepotpuna));
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Pravila.Motor.SlabaR62ZaKopiju(nepotpuna));
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Pravila.Motor.SlabaR62ZaKopiju(puna));
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Pravila.Motor.SlabaR62ZaKopiju(digitalna), "tekst PDF-a: r62 je pročitana kako piše");
            // R-L567 (zlatni 2199 COFCO 284): nepotpuna pouzdana r62 „45500“ (str. 7-8, 0,76) ostaje glavni ispred nepouzdane „155100)“ (str. 6, 0,55)
            var nepouzdana = new CimList { PouzdanostStrane = 0.80, R62 = new Identifikacija { Broj = "155100", Status = StatusRubrike.Necitljivo, Tekst = "Cris LL] 155100)" } };
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Pravila.Motor.RangGlavnogLista(puna) > Saobracaj.Agent.CimProvera.Pravila.Motor.RangGlavnogLista(nepotpuna));
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Pravila.Motor.RangGlavnogLista(nepotpuna) > Saobracaj.Agent.CimProvera.Pravila.Motor.RangGlavnogLista(nepouzdana));
        }

        [TestMethod, TestCategory("V350")]
        public void RL564_rucna_provera_samo_za_necitljivu_prioritetnu_rubriku()
        {
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Pravila.Motor.NecitljivaPrioritetna("r7 nečitljiva – ručna provera: KP7 se ne prijavljuje pošiljaocu"));
            // v3.6.0 A2 (odluka korisnika 18.12.): nečitljiva r58a (pečat) je samo INTERNO, bez ručne provere – namerna promena
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Pravila.Motor.NecitljivaPrioritetna("r58a nečitljiva – ručna provera: KP2 …"));
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Pravila.Motor.NecitljivaPrioritetna("Box 62 unreadable – manual check"));
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Pravila.Motor.NecitljivaPrioritetna("r20 nečitljiva – ručna provera: X28 …"));
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Pravila.Motor.NecitljivaPrioritetna("r9 nečitljiva – ručna provera"));
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Pravila.Motor.NecitljivaPrioritetna("Rubrika 7 nije pouzdano pročitana"));
        }

        [TestMethod, TestCategory("V350")]
        public void RL566_izjava_proizvodjaca_uz_CIM_u_mailu_nije_rucna_provera()
        {
            // UID 3289 „POZ 020 - Piroska-Gyártelep - Pozega“: CIM listovi + „50.500 KG GYÁRTÓMŰVI.pdf“ (okvir sličan CIT-u, API 0,98 „manufacturer's declaration“)
            var dok = new List<Dokument> { new Dokument { Tip = TipDokumenta.Cim, Fajl = "CIM.pdf", Cim = { new CimList() } } };
            var od = new List<(string, bool, ApiOdbacenaStrana)> { ("50.500 KG GYÁRTÓMŰVI.pdf", false, new ApiOdbacenaStrana { Strana = 1, Vrsta = "manufacturer's declaration (origin of goods)", Pouzdanost = 0.98, Napomena = "liči na obrazac CIM/CUV" }) };
            var ishod = new Ishod();
            Obrada.ApiOdbaceneStrane(od, dok, ishod, "POZ 020 - Piroska-Gyártelep - Pozega", "", null);
            Assert.AreEqual(0, ishod.NisuProcitani.Count, string.Join(" | ", ishod.NisuProcitani));
            // nesiguran API (0,92) bez sigurne klase – ručna provera ostaje (strana može biti kopija lista)
            var od2 = new List<(string, bool, ApiOdbacenaStrana)> { ("x.pdf", false, new ApiOdbacenaStrana { Strana = 1, Vrsta = "manufacturer's declaration", Pouzdanost = 0.92, Napomena = "liči na obrazac CIM/CUV" }) };
            var ishod2 = new Ishod();
            Obrada.ApiOdbaceneStrane(od2, dok, ishod2, "POZ 020", "", null);
            Assert.AreEqual(1, ishod2.NisuProcitani.Count);
            Assert.AreEqual(Klasifikator.Dozvola, Klasifikator.KlasaApiVrste("consent letter for dispatching closed wagon groups on one consignment note"));
        }

        [TestMethod, TestCategory("V350")]
        public void RL569_predvidjena_predaja_godinu_pre_maila_se_ne_upisuje()
        {
            // zlatni 3366 (Bulmarket „амоняк2.doc“): „PREDVIĐENA PREDAJA 13.12.2025 г R=01:30“ u mailu od 12.12.2026
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Baza.UpisUBazu.PredajaPreMaila(new DateTime(2025, 12, 13, 1, 30, 0), new DateTime(2026, 12, 12, 11, 56, 0)));
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Baza.UpisUBazu.PredajaPreMaila(new DateTime(2026, 12, 13, 1, 30, 0), new DateTime(2026, 12, 12, 11, 56, 0)));
            // stari primer (mail iz 2025, predaja iz 2025) nije pogođen; kašnjenje najave do 60 dana je dozvoljeno
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Baza.UpisUBazu.PredajaPreMaila(new DateTime(2025, 3, 10), new DateTime(2025, 3, 8)));
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Baza.UpisUBazu.PredajaPreMaila(new DateTime(2026, 11, 1), new DateTime(2026, 12, 12)));
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Baza.UpisUBazu.PredajaPreMaila(null, new DateTime(2026, 12, 12)));
        }

        [TestMethod, TestCategory("V350")]
        public void RL570_rubrika_bez_invarijante_API_samo_uz_prag()
        {
            // zlatni 1556/1566 CRRC (4631_001.pdf): r4 OCR „Nemanjina 11000“ 0,96, API „67696“ 0,60 – ostaje OCR
            var (po, _, _) = CitanjeApi.Invarijanta("4", "Nemanjina   11000", null, null);
            var (pa, _, _) = CitanjeApi.Invarijanta("4", "67696", null, null);
            var prag = LokalniCitac.PragBezInvarijante("4", po, pa, 0.96);
            Assert.IsTrue(prag.HasValue && 0.60 < prag.Value && prag.Value <= 0.75, "prag " + prag);
            // rubrika sa invarijantom (r25) – važi pravilo 3 (#107), bez dodatnog praga
            Assert.IsNull(LokalniCitac.PragBezInvarijante("25", true, true, 0.96));
        }

        [TestMethod, TestCategory("V350")]
        public void RL571_napomena_teretnice_najvise_512_znakova()
        {
            // UID 149/152 zlatnog skupa (i u 3.4.0; na serveru do sada nije): „String or binary data would be truncated“ (8152) – LEFT(…, 1000) u koloni nvarchar(512) → rollback maila
            var d = new System.IO.DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (d != null && !System.IO.Directory.Exists(System.IO.Path.Combine(d.FullName, "Saobracaj.Agent.CimProvera.Jezgro"))) d = d.Parent;
            if (d == null) Assert.Inconclusive("nema izvornog koda Jezgra");
            var losi = System.IO.Directory.GetFiles(System.IO.Path.Combine(d.FullName, "Saobracaj.Agent.CimProvera.Jezgro"), "*.cs", System.IO.SearchOption.AllDirectories)
                .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(System.IO.File.ReadAllText(f), @"tmpTeretnica SET[^""]*?Napomena = LEFT\([^""]*?, (\d+)\)").Cast<System.Text.RegularExpressions.Match>()
                    .Where(m => int.Parse(m.Groups[1].Value) > 512).Select(m => System.IO.Path.GetFileName(f) + ": " + m.Value)).ToList();
            Assert.AreEqual(0, losi.Count, string.Join(" | ", losi));
        }

        [TestMethod, TestCategory("V350")]
        public void D36_oznaka_voza_OCR_zamene_samo_za_poredjenje()
        {
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Baza.UpisUBazu.IstaReferencaOcr("SBGT26SRBOS", "SBGT26SRB05"));
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Baza.UpisUBazu.IstaReferencaOcr("009NISBAR26", "009NIS8AR26"), "B↔8 (D3.6)");
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Baza.UpisUBazu.IstaReferencaOcr("284F", "288F"), "prava razlika cifre");
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Baza.UpisUBazu.IstaReferencaOcr("KP 1/26", "KP 12/6"), "razdvajači su granice");
        }

        [TestMethod, TestCategory("V350")]
        public void RL563_slika_iz_tela_maila_i_sigurna_ne_lista_nisu_sken_niske_pouzdanosti()
        {
            // arhiva: „image004.png“ (1,7 MB, 1 reč), „png-img-bab67d03-….png“ – mail na ručnu proveru samo zbog slike iz potpisa
            var slika = new KlasaStrane { Klasa = Klasifikator.Slika, Sigurna = true, Ocena = 0.75 };
            var velika = new Saobracaj.Agent.CimProvera.Prilozi.Prilog { Naziv = "RE_ x.eml/image004.png", Sadrzaj = new byte[1700 * 1024] };
            var foto = new Saobracaj.Agent.CimProvera.Prilozi.Prilog { Naziv = "76287.jpg", Sadrzaj = new byte[383 * 1024] };
            var mala = new Saobracaj.Agent.CimProvera.Prilozi.Prilog { Naziv = "76287.jpg", Sadrzaj = new byte[20 * 1024] };
            Assert.IsTrue(LokalniCitac.NiskaBezZnacajaZaList(slika, velika));
            Assert.IsTrue(LokalniCitac.SlikaIzTelaMaila("png-img-bab67d03-6618-4f60-8164-bd077e63696e.png"));
            Assert.IsFalse(LokalniCitac.NiskaBezZnacajaZaList(slika, foto), "priložena fotografija (može biti CIM) ostaje znak");
            Assert.IsTrue(LokalniCitac.NiskaBezZnacajaZaList(slika, mala));
            Assert.IsFalse(LokalniCitac.NiskaBezZnacajaZaList(new KlasaStrane { Klasa = Klasifikator.Ostalo, Sigurna = false }, velika), "OSTALO bez znakova ostaje");
            Assert.IsTrue(LokalniCitac.NiskaBezZnacajaZaList(new KlasaStrane { Klasa = Klasifikator.Faktura, Sigurna = true }, foto));
            Assert.IsFalse(LokalniCitac.NiskaBezZnacajaZaList(new KlasaStrane { Klasa = Klasifikator.Faktura, Sigurna = false }, foto));
        }
            [TestMethod, TestCategory("V350")]
        public void RL573_klasifikator_S1_K200_plan_API_CMR_i_prva_odluka_citaca()
        {
            // K-200/KOL-65 po imenu fajla (1608 „Kol65.pdf“, „K200.xlsx“, 3102 „K200Bosna.pdf“, „K65Bosna.pdf“, 1700 „K-200 S-2078.jpg“)
            Assert.AreEqual(Klasifikator.K200, O("wagon 31 80 6656 001-2 31 80 6656 002-0 31 80 6656 003-8", tip: TipDokumenta.SpisakKola, razlog: "wagon, 25 brojeva kola na strani – spisak kola", fajl: "K200Bosna.pdf").Klasa);
            Assert.AreEqual(Klasifikator.K200, O("spisak kola (Excel, 22 kola)", tip: TipDokumenta.SpisakKola, razlog: "spisak kola (Excel, 22 kola)", fajl: "K200.xlsx", format: "excel").Klasa);
            Assert.AreEqual(Klasifikator.K200, O("", fajl: "K-200 S-2078.jpg", format: "slika").Klasa);
            foreach (var ime in new[] { "Kol65.pdf", "K65Bosna.pdf", "KOL-65.xlsx" }) Assert.IsTrue(Klasifikator.ImeK200.IsMatch(ime), ime);
            foreach (var ime in new[] { "SK200.pdf", "K2000.pdf", "CIT 23 -32.pdf", "Track 65.pdf" }) Assert.IsFalse(Klasifikator.ImeK200.IsMatch(System.IO.Path.GetFileNameWithoutExtension(ime)), ime);
            Assert.AreEqual(Klasifikator.Cim, O("Frachtbrief CIM", tip: TipDokumenta.Cim, razlog: "naslov", sidara: 60, fajl: "K200 CIM.pdf").Klasa, "list ostaje list i kada ime pominje K200");
            // nedeljni plan po imenu (3326 „Novi Sad - Herne plan week 51 UPD.pdf“ – PDF bez natpisa plana)
            Assert.AreEqual(Klasifikator.Plan, O("", fajl: "Novi Sad - Herne plan week 51 UPD.pdf").Klasa);
            // sigurna vrsta API-ja jača od „kopija lista bez naslova“ (1703 „DAE .pdf“)
            Assert.AreEqual(Klasifikator.Carinski, O("", tip: TipDokumenta.KopijaLista, razlog: "9 naziva rubrika bez naslova – kopija ili poleđina lista", apiVrsta: "export declaration (EU export accompanying document, Italian)", apiSig: 0.97).Klasa);
            // usklađivanje: klasa samo iz prve odluke čitača (strana 4 lista „faktura (ime: cim, invoice)“) → dokument čitača; CMR → OSTALO; K200 ostaje
            var rez = new RezultatPriloga();
            rez.Dokumenti.Add(new Dokument { Tip = TipDokumenta.Cim, Strane = { 4 } });
            rez.Dokumenti.Add(new Dokument { Tip = TipDokumenta.Cmr, Strane = { 7, 8 } });
            rez.Dokumenti.Add(new Dokument { Tip = TipDokumenta.SpisakKola, Strane = { 9 } });
            rez.Klase.Add(new KlasaStrane { Strana = 4, Klasa = Klasifikator.Faktura, Ocena = 1, Sigurna = true, Razlozi = { "pravila čitača: faktura (ime: cim, invoice)", "pismo: latinica" } });
            rez.Klase.Add(new KlasaStrane { Strana = 7, Klasa = Klasifikator.Dozvola, Ocena = 0.57, Razlozi = { "natpis dozvole" } });
            rez.Klase.Add(new KlasaStrane { Strana = 8, Klasa = Klasifikator.Carinski, Ocena = 0.86, Sigurna = true, Razlozi = { "carinski obrazac" } });
            rez.Klase.Add(new KlasaStrane { Strana = 9, Klasa = Klasifikator.K200, Ocena = 0.52, Razlozi = { "interni obrazac KP" } });
            LokalniCitac.UskladiKlase(rez);
            Assert.AreEqual(Klasifikator.Cim, rez.Klase[0].Klasa);
            Assert.AreEqual(Klasifikator.Ostalo, rez.Klase[1].Klasa, "nesigurna strana CMR-a");
            Assert.AreEqual(Klasifikator.Carinski, rez.Klase[2].Klasa, "sigurna klasa u CMR-u ostaje");
            Assert.AreEqual(Klasifikator.K200, rez.Klase[3].Klasa);
        }
    }
}
