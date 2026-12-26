using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;

using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.NT;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Prilozi;
using Saobracaj.Common;
using Saobracaj.Common.NT;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.8.3: jedan voz – više listova i poslova (B1, B3, B10–B13), NT verzije i vožnje (B2, B15, B16), ostale stavke i izbor pravca (APP3).</summary>
    [TestClass, TestCategory("V383")]
    public class V383Tests
    {
        private static readonly DateTime D27 = new DateTime(2026, 12, 27);

        private static ListPosla List(string oznaka, int kola, DateTime? datum, string referenca = null, int otp = 1048, int up = 412, int pos = 2426, int pri = 1670, string fajl = null, string voz = "")
        {
            var p = new PodaciPosla { Prazna = true, Obrazac = "CIM", Smer = 1, VrstaLista = "TRANZIT", KljucPosiljke = "list:" + oznaka, BrojVoza = voz, Datum = datum };
            p.V["OtpravnaID"] = otp; p.V["UputnaID"] = up; p.V["Stanica1ID"] = 274; p.V["Stanica3ID"] = 329; p.V["PosiljalacID"] = pos; p.V["PrimalacID"] = pri; p.V["BrojKola1"] = kola; p.V["Referenca"] = referenca;
            return new ListPosla { P = p, Oznaka = oznaka, Fajl = fajl ?? oznaka + ".pdf" };
        }
        private static int Vozova(params ListPosla[] l) { var v = UpisUBazu.Vozovi(l.ToList()); UpisUBazu.SpojiDeloveVoza(v); return v.Count; }

        [TestMethod]
        public void B1_listovi_istog_dana_relacije_i_partnera_su_jedan_voz_bez_obzira_na_referencu()   // UID 5133, 9741 + 9742
        {
            Assert.AreEqual(1, Vozova(List("CIM CG060", 15, D27, "GG 060/26"), List("CIM CG061", 15, D27, "GG 061/26")), "različita r8");
            Assert.AreEqual(1, Vozova(List("CIM CG060", 15, D27), List("CIM CG061", 15, D27)), "bez r8");
            Assert.AreEqual(2, Vozova(List("CIM CG060", 15, D27, "GG 060/26"), List("CIM CG061", 15, D27.AddDays(3), "GG 061/26")), "drugi datum");
            Assert.AreEqual(2, Vozova(List("A", 15, D27, "268F", voz: "268F"), List("B", 15, D27, "269F", voz: "269F")), "drugi broj voza");
            Assert.AreEqual(2, Vozova(List("A", 15, D27, "GG 060/26"), List("B", 15, D27, "GG 061/26", up: 999)), "druga uputna");
            Assert.AreEqual(2, Vozova(List("A", 15, D27, "GG 060/26"), List("B", 15, D27, "GG 061/26", pri: 77)), "drugi primalac");
        }

        [TestMethod]
        public void B1_posao_suprotnog_smera_nije_posao_spiska()   // 3698 Sajószentpéter – Thriasio, 9741 Sindos – Sajószentpéter
        {
            Assert.IsTrue(UpisUBazu.SuprotanSmerPoslova((412, 1051, 329, 274), (1048, 412, 274, 329)));
            Assert.IsTrue(UpisUBazu.SuprotanSmerPoslova((480, 296, null, null), (296, 480, null, null)));
            Assert.IsFalse(UpisUBazu.SuprotanSmerPoslova((412, 1051, 329, 274), (412, 1048, 329, 274)));
            Assert.IsFalse(UpisUBazu.SuprotanSmerPoslova((null, null, null, null), (null, null, null, null)));
        }

        [TestMethod]
        public void B4_broj_kola_iz_reda_total_u_r21()   // UID 5133, CIM CG060.pdf
        {
            Assert.AreEqual(15, PosaoIzDokumenata.UkupnoKolaR21("p= Descri iption oft\nTotal   15   Tara:   325.019 kgs\n9922.00\nKesselwagen   9922.00 als Transportmittel"));
            Assert.AreEqual(15, PosaoIzDokumenata.UkupnoKolaR21("Total Wagons: 15 Tara: 321.950 kgs\nNHM 9922.00"), "UID 1631 (R-L693)");
            Assert.AreEqual(0, PosaoIzDokumenata.UkupnoKolaR21("Total 325.019 kgs"));
            Assert.AreEqual(0, PosaoIzDokumenata.UkupnoKolaR21("Total Tara: 15 t"));
            Assert.AreEqual(0, PosaoIzDokumenata.UkupnoKolaR21("Total 1540 Tara: 20"));
            Assert.AreEqual(0, PosaoIzDokumenata.UkupnoKolaR21(null));
        }

        [TestMethod]
        public void B8_izricit_broj_kola_ima_prednost()   // UID 3882, posao 6712
        {
            Assert.AreEqual(29, Provere.BrojKolaUTekstu("Braunkohle NHM 27021000 OP 226 056\nPočet vagónů/Rechnumg des waggons:             29\nviz výkaz vozů"));
            Assert.AreEqual(0, Provere.BrojKolaUTekstu("OP 226 056\nPočet vagónů"));
            Assert.AreEqual(24, Provere.BrojKolaUTekstu("24 / WAGON"));
            Assert.AreEqual(15, Provere.BrojKolaUTekstu("15 empty tank wagons"));
        }

        /// <summary>Broj kola sa ispravnom kontrolnom cifrom (UIC).</summary>
        private static string K(int n)
        {
            var b = "3380780" + n.ToString("0000"); int z = 0;
            for (int i = 0; i < 11; i++) { var c = (b[i] - '0') * (i % 2 == 0 ? 2 : 1); z += c / 10 + c % 10; }
            return b + ((10 - z % 10) % 10);
        }
        private static Dokument Spisak(string fajl, IEnumerable<int> kola, string izvor = "pdf")
        {
            var s = new SpisakKola(); foreach (var n in kola) s.Kola.Add(new KolaNaSpisku { Broj = K(n) });
            var d = new Dokument { Tip = TipDokumenta.SpisakKola, Fajl = fajl, Izvor = izvor }; d.Spisak.Add(s); return d;
        }

        [TestMethod]
        public void B10_K200_celog_voza_je_glavni_za_vise_listova()   // UID 5187: 9 + 5 + 3 + 7 kola, K200 i Kol65 sa 24
        {
            var delovi = new[] { Spisak("CIM 5 vagona mix.pdf", Enumerable.Range(10, 5)), Spisak("CIM 9 vagona propilen.pdf", Enumerable.Range(1, 9)), Spisak("CUV 3 vagona.pdf", Enumerable.Range(15, 3)), Spisak("CUV 5 vagona.pdf", Enumerable.Range(18, 7)) };
            var k200 = Spisak("K200.pdf", Enumerable.Range(1, 24)); var kol65 = Spisak("Kol65.pdf", Enumerable.Range(1, 23));
            var g = UpisUBazu.GrupaCelogVoza(delovi.Concat(new[] { kol65, k200 }));
            Assert.AreSame(k200, g[0]); Assert.AreEqual(6, g.Count); Assert.AreSame(kol65, g[5]);
            Assert.IsNull(UpisUBazu.GrupaCelogVoza(delovi), "bez K-200");
            Assert.IsNull(UpisUBazu.GrupaCelogVoza(new[] { delovi[1], k200 }), "jedan spisak pošiljke ostaje glavni (V332 B4)");
            Assert.IsNull(UpisUBazu.GrupaCelogVoza(delovi.Concat(new[] { k200, Spisak("CIT 23.xlsx", Enumerable.Range(1, 24).Reverse(), "excel") })), "CIT 23 celog voza određuje redosled");
        }

        [TestMethod]
        public void B10_K200_daje_redosled_a_CIT23_mase()   // R-L694, UID 1631: CIT 23 644,39 t, K-200 644,44 t
        {
            var k200 = Spisak("K200.pdf", Enumerable.Range(1, 30)); var a = Spisak("GG055_empty.xls", Enumerable.Range(1, 15), "excel"); var b = Spisak("GG057.pdf", Enumerable.Range(16, 15), "ocr");
            foreach (var k in k200.Spisak[0].Kola) { k.TaraKg = 21500; k.BrutoKg = 21500; }
            foreach (var k in a.Spisak[0].Kola) k.TaraKg = 21463; foreach (var k in b.Spisak[0].Kola) k.TaraKg = 2146;
            UpisUBazu.MaseSaDelova(new List<Dokument> { k200, a, b });
            var kola = k200.Spisak[0].Kola;
            Assert.IsTrue(kola.Take(15).All(k => k.TaraKg == 21463 && k.BrutoKg == 21463), "mase sa Excela dela voza");
            Assert.IsTrue(kola.Skip(15).All(k => k.TaraKg == 21500 && k.BrutoKg == 21500), "sken dela ne menja mase");
            kola[0].NetoKg = 60000; kola[0].BrutoKg = 81500; kola[0].TaraKg = 21500;
            UpisUBazu.MaseSaDelova(new List<Dokument> { k200, a, b });
            kola[29].NetoKg = 53240; kola[29].BrutoKg = 74730;
            UpisUBazu.MaseSaDelova(new List<Dokument> { k200, a, b });
            Assert.AreEqual(74740d, kola[29].BrutoKg, "bruto sa razlikom 10 kg → neto + tara");
            kola[29].BrutoKg = null; UpisUBazu.MaseSaDelova(new List<Dokument> { k200, a, b });
            Assert.AreEqual(74740d, kola[29].BrutoKg, "K-200 bez kolone bruto (Vt 0072)");
            Assert.AreEqual(21500d, kola[0].TaraKg, "natovarena kola: sama tara sa dela se ne meša sa netom K-200");
        }

        [TestMethod]
        public void B12_list_bez_broja_kola_tara_potvrdjuje_spisak()   // R-L696, UID 2978: 324,08 + 325,36 t = 649,44 t, 30 kola
        {
            Assert.IsTrue(UpisUBazu.TaraPotvrdjujeSpisak(649440, new List<(int, double?)> { (15, 324080), (0, 325360) }));
            Assert.IsFalse(UpisUBazu.TaraPotvrdjujeSpisak(649440, new List<(int, double?)> { (15, 324080), (15, 325360) }), "broj kola oba lista je poznat");
            Assert.IsFalse(UpisUBazu.TaraPotvrdjujeSpisak(649440, new List<(int, double?)> { (15, 324080) }), "jedan list – duplo sabran spisak");
            Assert.IsFalse(UpisUBazu.TaraPotvrdjujeSpisak(980000, new List<(int, double?)> { (15, 324080), (0, 325360) }), "tara se ne slaže");
            Assert.IsFalse(UpisUBazu.TaraPotvrdjujeSpisak(649440, new List<(int, double?)> { (15, 324080), (0, null) }));
        }

        [TestMethod]
        public void B10_posiljka_bez_lista_u_mailu_ostaje_odvojena()   // R-L695, UID 947: list samo za GG054
        {
            var voz = new List<Dokument> { Spisak("K200.pdf", Enumerable.Range(1, 30)), Spisak("Cit23 gg054.pdf", Enumerable.Range(1, 15)), Spisak("GG056_empty.xls", Enumerable.Range(16, 15), "excel") };
            Dokument Cim(string f) => new Dokument { Tip = TipDokumenta.Cim, Fajl = f };
            Assert.AreEqual("GG056", UpisUBazu.OznakaBezLista(voz, voz.Concat(new[] { Cim("Cim1 gg054.pdf") })));
            Assert.IsNull(UpisUBazu.OznakaBezLista(voz, voz.Concat(new[] { Cim("cim1 gg54.pdf"), Cim("cim1 gg56.pdf") })), "oba lista");
            Assert.IsNull(UpisUBazu.OznakaBezLista(voz, voz), "mail samo sa spiskovima");
        }

        [TestMethod]
        public void B10_redosled_po_K200_samo_za_ista_kola()
        {
            CollectionAssert.AreEqual(new[] { 3, 1, 2 }, UpisUBazu.NoviRedosled(new List<string> { "a", "b", "c" }, new List<string> { "b", "c", "a" }));
            Assert.IsNull(UpisUBazu.NoviRedosled(new List<string> { "a", "b" }, new List<string> { "a", "b" }), "isti redosled");
            Assert.IsNull(UpisUBazu.NoviRedosled(new List<string> { "a", "b" }, new List<string> { "a", "c" }), "druga kola");
            Assert.IsNull(UpisUBazu.NoviRedosled(new List<string> { "a", "b", "c" }, new List<string> { "a", "b" }), "nepotpun");
        }

        [TestMethod]
        public void B11_glavni_posao_je_onaj_sa_najavom_ili_rucnim_izmenama()
        {
            UpisUBazu.PosaoDela P(int id, bool najava = false, bool rucno = false) => new UpisUBazu.PosaoDela { Id = id, Najava = najava, Rucno = rucno };
            Assert.AreEqual(9431, UpisUBazu.GlavniPosaoDelova(P(9432), P(9431)).glavni);
            Assert.AreEqual(9432, UpisUBazu.GlavniPosaoDelova(P(9431), P(9432, rucno: true)).glavni);
            Assert.AreEqual(9432, UpisUBazu.GlavniPosaoDelova(P(9432, najava: true), P(9431)).glavni);
            Assert.IsNull(UpisUBazu.GlavniPosaoDelova(P(9431, najava: true), P(9432, rucno: true)).glavni, "oba zaštićena – bez spajanja");
            Assert.AreEqual(1540.569m, UpisUBazu.ZbirDelova(700.569m, 840m)); Assert.IsNull(UpisUBazu.ZbirDelova(1m, DBNull.Value));
        }

        [TestMethod]
        public void B12_dva_lista_grupe_spiskovi_se_sabiraju()   // UID 5178: 17 + 16 kola, r18 bez broja kola
        {
            var a = Enumerable.Range(1, 17).Select(K).ToList(); var b = Enumerable.Range(18, 16).Select(K).ToList();
            Assert.IsNotNull(UpisUBazu.OdlukaDrugogSpiska(a, b, null, false, 2));
            Assert.IsNotNull(UpisUBazu.OdlukaDrugogSpiska(a, b, 30, false, 2)); Assert.IsNull(UpisUBazu.OdlukaDrugogSpiska(a, b, 16, false, 2), "grupa sa 16 kola");
            Assert.IsNull(UpisUBazu.OdlukaDrugogSpiska(a, a.Take(5).ToList(), 16, false, 2), "ista kola");
            Assert.IsNull(UpisUBazu.OdlukaDrugogSpiska(Enumerable.Range(1, 30).Select(K).ToList(), Enumerable.Range(40, 30).Select(K).ToList(), null, false, 2), "60 kola su dva voza");
            Assert.IsNull(UpisUBazu.OdlukaDrugogSpiska(a, b, 17, false, 1), "jedan list – pravilo 3.3.9 ostaje");
        }

        [TestMethod]
        public void B13_datum_prijema_iz_teksta()   // UID 5163
        {
            var mail = new DateTime(2026, 12, 25, 11, 51, 0);
            const string t = "U prilogu CUV za prazan voz exW40 Poggio Rusco – Pančevo, prijem na Šidu 30.12./16:00h.\nKao i CIM za 309 Sremska Mitrovica – Venezia, predaja 27.12.";
            CollectionAssert.AreEqual(new[] { new DateTime(2026, 12, 30) }, UpisUBazu.DatumiPrijema(t, mail, "Poggio Rusco", "Pančevo"));
            Assert.AreEqual(0, UpisUBazu.DatumiPrijema(t, mail, "Polesella", "Pančevo").Count, "druga relacija");
            CollectionAssert.AreEqual(new[] { new DateTime(2027, 1, 2) }, UpisUBazu.DatumiPrijema("Poggio Rusco - Pančevo, ETA 02.01. 05:00", mail, "Poggio Rusco", "Pančevo"), "prelaz godine");
            Assert.AreEqual(0, UpisUBazu.DatumiPrijema("Poggio Rusco - Pančevo", mail, "Poggio Rusco", "Pančevo").Count);
        }

        [TestMethod]
        public void B6_nesigurna_r62_i_slika_potpisa()
        {
            Assert.IsTrue(Provere.R62Nesigurna(0.68)); Assert.IsFalse(Provere.R62Nesigurna(0.85)); Assert.IsFalse(Provere.R62Nesigurna(0));
            var p = new Prilog { Naziv = "poruka.eml/image005.png", Sadrzaj = new byte[60 * 1024], Vrsta = VrstaPriloga.Slika };
            Assert.IsTrue(LokalniCitac.SlikaPotpisa(p, "Srdačan pozdrav Tel 381 64", 0));
            Assert.IsFalse(LokalniCitac.SlikaPotpisa(p, "wagon " + K(12), 0), "broj kola");
            Assert.IsFalse(LokalniCitac.SlikaPotpisa(p, "", 1), "naziv rubrike");
            Assert.IsFalse(LokalniCitac.SlikaPotpisa(new Prilog { Naziv = "image001.jpg", Sadrzaj = new byte[900 * 1024] }, "", 0), "velika fotografija");
            Assert.IsFalse(LokalniCitac.SlikaPotpisa(new Prilog { Naziv = "CIM.png", Sadrzaj = new byte[60 * 1024] }, "", 0), "ime dokumenta");
        }

        private static byte[] Slika(ImageFormat f)
        {
            using (var b = new Bitmap(900, 700)) using (var ms = new MemoryStream())
            { var r = new Random(1); for (int i = 0; i < 60000; i++) b.SetPixel(r.Next(900), r.Next(700), Color.FromArgb(r.Next(256), r.Next(256), r.Next(256))); b.Save(ms, f); return ms.ToArray(); }
        }

        [TestMethod]
        public void B14_tip_slike_po_sadrzaju_i_gif_iz_tela_maila()   // UID 5201
        {
            var gif = Slika(ImageFormat.Gif);
            Assert.AreEqual("image/gif", ApiKlijentHttp.MediaTip(gif));
            Assert.AreEqual("image/png", ApiKlijentHttp.MediaTip(Slika(ImageFormat.Png)));
            Assert.AreEqual("image/jpeg", ApiKlijentHttp.MediaTip(Slika(ImageFormat.Jpeg)));
            Assert.IsNotNull(Raspakivanje.Ukras("image007.gif", gif), "potpis – ne ide na OCR ni API");
            Assert.IsNotNull(Raspakivanje.Ukras(new Prilog { Naziv = "Re: aviso.eml/image007.gif", Sadrzaj = gif, Vrsta = VrstaPriloga.Slika }), "i iz ugnježdenog maila");
            Assert.IsNull(Raspakivanje.Ukras("CIM 45.gif", gif), "imenovan dokument se čita");
        }

        [TestMethod]
        public void B7_razmak_dve_nedelje_je_drugi_obrt()   // 2408/9328, 3475/9430
        {
            var d = new DateTime(2026, 12, 1);
            Assert.IsTrue(CimProvera.Merenje.DrugiObrtPoRazmaku(d, d.AddDays(20))); Assert.IsTrue(CimProvera.Merenje.DrugiObrtPoRazmaku(d.AddDays(23), d));
            Assert.IsFalse(CimProvera.Merenje.DrugiObrtPoRazmaku(d, d.AddDays(5)));
        }

        [TestMethod]
        public void B11_koja_teretnica_ostaje_i_kada_se_ne_sabira()
        {
            var t = new DateTime(2026, 12, 16);
            Assert.IsTrue(UpisUBazu.BoljaTeretnicaDrugog(24, 24, t, t.AddDays(1), false, false), "novija");
            Assert.IsTrue(UpisUBazu.BoljaTeretnicaDrugog(20, 24, t.AddDays(1), t, false, false), "potpunija");
            Assert.IsFalse(UpisUBazu.BoljaTeretnicaDrugog(20, 24, t, t.AddDays(1), true, false), "ručno menjana ostaje");
            Assert.IsTrue(UpisUBazu.BoljaTeretnicaDrugog(24, 20, t, t, false, true));
            Assert.IsTrue(UpisUBazu.CelaTeretnica(29, 14, 0, 15), "spisak celog voza, drugi posao ima samo list");
            Assert.IsFalse(UpisUBazu.CelaTeretnica(15, 15, 0, 14)); Assert.IsFalse(UpisUBazu.CelaTeretnica(29, 14, 15, 15)); Assert.IsFalse(UpisUBazu.CelaTeretnica(29, 14, 0, 0));
        }

        [TestMethod]
        public void B12_puna_teretnica_ne_dobija_tudja_kola()
        {
            var t = Enumerable.Range(0, 30).Select(i => "A" + i).ToList(); var s = Enumerable.Range(0, 5).Select(i => "B" + i).ToList();
            Assert.IsNull(UpisUBazu.OdlukaDrugogSpiska(t, s, 30, false, 2));
            Assert.IsNotNull(UpisUBazu.OdlukaDrugogSpiska(t.Take(15).ToList(), t.Skip(15).ToList(), 26, false, 2), "5133: listovi 13 + 13, spiskovi 15 + 15");
        }

        [TestMethod]
        public void B8_broj_kola_sa_razmacima_nije_kolicina()
        {
            Assert.AreEqual(0, Provere.BrojKolaUTekstu("Broj kola: 31 80 4950 210-7"));
            Assert.AreEqual(29, Provere.BrojKolaUTekstu("Broj kola: 29 bruto 1450 t"));
            Assert.AreEqual(21, Provere.BrojKolaUTekstu("Vignolschienen aus Eisen oder Stahl für Bahnen 49E1 Ilość wagonów:21 Szyna 49 E1 ; 120m ; 131 szt."), "UID 4538, posao 8754");
            Assert.AreEqual(21, Provere.BrojKolaIzPolja("aus Eisen oder Stahl   Bahnen 49E1\nlose wagonow:21\nSzyna 49 E1 ; 120m; 131 szt"), "OCR teksta UID 4538");
            Assert.AreEqual(21, Provere.BrojKolaIzPolja("Bahnen 49E1\nllošć wagonéw:21\nSzyna 49E1 ,120m ,171szt."), "OCR teksta UID 4299");
            Assert.AreEqual(0, Provere.BrojKolaIzPolja("wykaz wagonow 31 80 4950 210-7"));
        }

        [TestMethod]
        public void N35_noviji_posao_istih_kola_je_tekuci_obrt()   // UID 4900: spisak voza 306 (posao 4835, 23.12.) ne ide na posao 3471 (poslednji dokument 16.12.)
        {
            Assert.IsTrue(UpisUBazu.KandidatTekucegObrta(new DateTime(2026, 12, 23), new DateTime(2026, 12, 16)));
            Assert.IsTrue(UpisUBazu.KandidatTekucegObrta(new DateTime(2026, 12, 20), new DateTime(2026, 12, 23)));
            Assert.IsFalse(UpisUBazu.KandidatTekucegObrta(new DateTime(2026, 12, 10), new DateTime(2026, 12, 23)), "raniji obrt šatla");
            Assert.IsFalse(UpisUBazu.KandidatTekucegObrta(null, new DateTime(2026, 12, 23)));
        }

        [TestMethod]
        public void B17_nit_se_javlja_jednom()   // UID 5243–5262, BC_GR07
        {
            const string nit = "FORTRACK KP BC GR07 MISKOLC RENDEZO SINDOS THRIASIO AVIZO"; var t = new DateTime(2026, 12, 25, 20, 0, 0);
            var l = new List<CekajuciDogadjajiNiti> { new CekajuciDogadjajiNiti { Nit = nit, Uid = 5243, Primljeno = t.AddHours(-3), Izvor = "Agent", Ids = { 1 } } };
            Assert.AreEqual(5243L, CekajuciDogadjajiNiti.VecJavljena(l, nit, 5250, t, "Agent"));
            Assert.IsNull(CekajuciDogadjajiNiti.VecJavljena(l, nit, 5243, t, "Agent"), "sama poruka");
            Assert.IsNull(CekajuciDogadjajiNiti.VecJavljena(l, nit, 5250, t, "Alat"), "drugi izvor");
            Assert.IsNull(CekajuciDogadjajiNiti.VecJavljena(l, nit, 6000, t.AddDays(20), "Agent"), "posle 14 dana ponovo");
            Assert.IsNull(CekajuciDogadjajiNiti.VecJavljena(l, "STATUS NAJAVE", 5250, t, "Agent"));
        }
    }

    /// <summary>v3.8.3: NT kontrola – verzija NT-a (B2), ista prikolica u drugoj vožnji (B15), otkačen vagon i poništena dokumentacija (B16).</summary>
    [TestClass, TestCategory("V383"), TestCategory("NT")]
    public class V383NtTests
    {
        private static NtDokument Nt(string jedinica, int dan, decimal? bruto = 24000m, int? koleta = 20) =>
            new NtDokument { Vrsta = NtVrsta.NT, LRN = "26101555174500102991", Jedinica = jedinica, Bruto = bruto, Koleta = koleta, Primljeno = new DateTime(2026, 12, dan) };

        [TestMethod]
        public void B2_isti_LRN_druga_jedinica_je_nova_verzija()   // UID 4814 → 4963
        {
            var stari = new NtDokument { Vrsta = NtVrsta.NT, LRN = "26101555174500102991", JedinicaNeispravna = "LKWA0512147", Bruto = 24000m, Koleta = 20, Primljeno = new DateTime(2026, 12, 23) };
            var novi = Nt("LKWA0513147", 24);
            Assert.IsTrue(NtPoredjenje.DrugaVerzijaNT(stari, novi));
            Assert.AreSame(novi, NtPoredjenje.GlavniNT(new[] { stari, novi }));
            Assert.IsFalse(NtPoredjenje.DrugaVerzijaNT(novi, Nt("LKWA0513147", 25)), "kopija");
            Assert.IsTrue(NtPoredjenje.DrugaVerzijaNT(novi, Nt("LKWA0513147", 25, 24500m)), "masa");
            Assert.IsTrue(NtPoredjenje.DrugaVerzijaNT(novi, Nt("LKWA0513147", 25, 24000m, 21)), "koleta");
            Assert.IsFalse(NtPoredjenje.DrugaVerzijaNT(novi, Nt(null, 25, null, null)), "podatak koji nedostaje se ne poredi");
            var a = Nt("LKWA0513147", 24); a.Fakture.Add("438Q1"); var b = Nt("LKWA0513147", 25); b.Fakture.Add("3033018");
            Assert.IsTrue(NtPoredjenje.DrugaVerzijaNT(a, b), "fakture");
            Assert.IsFalse(NtBaza.IstiSadrzaj(new[] { stari }, novi), "ispravljen NT se upisuje");
            Assert.IsTrue(NtBaza.IstiSadrzaj(new[] { novi }, Nt("LKWA0513147", 25)), "kopija se ne upisuje");
        }

        [TestMethod]
        public void B15_pozicija_iz_poslednjeg_maila()
        {
            var g = new List<NtDokument> { new NtDokument { Vrsta = NtVrsta.Mail, Pozicija = "0246/611/0240/001", Primljeno = new DateTime(2026, 11, 20) },
                new NtDokument { Vrsta = NtVrsta.Mail, Pozicija = "0246/612/0197/001", Primljeno = new DateTime(2026, 12, 25) } };
            Assert.AreEqual("0246/612/0197/001", NtBaza.PozicijaGrupe(g));
            Assert.AreEqual(DBNull.Value, NtBaza.PozicijaGrupe(new List<NtDokument>()));
        }

        [TestMethod]
        public void B16_otkacen_i_ponisten_iz_teksta()   // nit „Folder HER-SAD 96“, UID 5235, 5256
        {
            var p = NtCitac.StatusVozila("Hello,\nthe export documentation for LKWA0513147 is in a cancelled status.\nBR");
            Assert.AreEqual("PONISTENO", p.stanje); Assert.AreEqual("LKWA0513147", p.jedinica);
            var o = NtCitac.StatusVozila("Dear all,\nthe vehicle was uncoupled in Kelebia and the train continued without it.");
            Assert.AreEqual("OTKACENO", o.stanje); Assert.IsNull(o.jedinica);
            foreach (var t in new[] { "If the vehicle should be removed from the train, please inform us.", "Was the wagon uncoupled?", "The train was cancelled due to strike.", "Vagon nije otkačen.", "ok" })
                Assert.IsNull(NtCitac.StatusVozila(t).stanje, t);
        }

        [TestMethod]
        public void B16_poslednji_mail_vazi_posiljka_je_crvena()
        {
            NtDokument M(int sat, string nap) => new NtDokument { Vrsta = NtVrsta.Mail, Jedinica = "LKWA0513147", Primljeno = new DateTime(2026, 12, 25, sat, 0, 0), Napomena = nap };
            var r = NtPoredjenje.Uporedi(new[] { M(10, null), M(18, NtPoredjenje.OznakaStatusa + "OTKACENO – vehicle was uncoupled¦") });
            var red = r.Redovi.Single(x => x.Podatak == NtPoredjenje.PodatakStatusa);
            Assert.AreEqual(NtOcena.CRVENO, red.Ocena);
            Assert.IsFalse(NtPoredjenje.Uporedi(new[] { M(10, null) }).Redovi.Any(x => x.Podatak == NtPoredjenje.PodatakStatusa));
        }
    }

    /// <summary>v3.8.3 (APP3): izbor pravca dugmeta „Prebaci u najavu“ (bez baze i bez pravih najava).</summary>
    [TestClass, TestCategory("V383")]
    public class NajavaIzTmpIzborTests
    {
        private static GrupaZaNajavu G(int g, bool prebacuje = true, int? najava = null) => new GrupaZaNajavu { Grupa = g, Prebacuje = prebacuje, NajavaID = najava };
        private static List<PravacZaIzbor> Pitanje(GrupaZaNajavu a, GrupaZaNajavu b, params int[] blok) =>
            NajavaIzTmpIzbor.Pitanje(new[] { a, b }.Where(x => x != null), g => "opis " + g, blok.ToDictionary(x => x, x => "nema stanice"));

        [TestMethod]
        public void Pitanje_samo_kada_su_oba_uneta_i_nijedan_prebacen()
        {
            var p = Pitanje(G(1), G(2));
            CollectionAssert.AreEqual(new[] { 1, 2 }, p.Select(x => x.Grupa).ToArray()); Assert.AreEqual("opis 2", p[1].Opis); Assert.IsTrue(NajavaIzTmpIzbor.MozeOba(p));
            Assert.AreEqual(0, Pitanje(G(1, najava: 5), G(2)).Count, "prvi prebačen → drugi bez pitanja");
            Assert.AreEqual(0, Pitanje(G(1), G(2, najava: 5)).Count, "drugi prebačen → prvi bez pitanja");
            Assert.AreEqual(0, Pitanje(G(1), G(2, prebacuje: false)).Count, "samo jedan unet");
            Assert.AreEqual(0, Pitanje(G(1), null).Count, "tranzit / domaći");
            Assert.AreEqual(0, Pitanje(G(1, najava: 5), G(2, najava: 6)).Count, "oba prebačena");
        }

        [TestMethod]
        public void Izbor_daje_samo_izabrane_pravce()
        {
            var p = Pitanje(G(1), G(2));
            Assert.IsTrue(NajavaIzTmpIzbor.Izabrane(p, IzborPravca.Pravac1).SetEquals(new[] { 1 }));
            Assert.IsTrue(NajavaIzTmpIzbor.Izabrane(p, IzborPravca.Pravac2).SetEquals(new[] { 2 }));
            Assert.IsTrue(NajavaIzTmpIzbor.Izabrane(p, IzborPravca.Oba).SetEquals(new[] { 1, 2 }));
            Assert.AreEqual(0, NajavaIzTmpIzbor.Izabrane(p, IzborPravca.Odustani).Count);
            StringAssert.Contains(NajavaIzTmpIzbor.PorukaPreostali(p, new[] { 1 }), "Pravac 2 nije prebačen – ponovni klik ga prebacuje");
            StringAssert.Contains(NajavaIzTmpIzbor.PorukaPreostali(p, new[] { 2 }), "Pravac 1 nije prebačen");
            Assert.AreEqual("", NajavaIzTmpIzbor.PorukaPreostali(p, new[] { 1, 2 }));
        }

        [TestMethod]
        public void Dva_klika_prebacuju_oba_pravca()
        {
            foreach (var prvi in new[] { IzborPravca.Pravac1, IzborPravca.Pravac2 })
            {
                var g = new[] { G(1), G(2) };
                var iz = NajavaIzTmpIzbor.Izabrane(NajavaIzTmpIzbor.Pitanje(g, null, null), prvi);
                foreach (var x in g.Where(x => iz.Contains(x.Grupa))) x.NajavaID = 100 + x.Grupa;
                Assert.AreEqual(1, g.Count(x => x.NajavaID.HasValue));
                Assert.AreEqual(0, NajavaIzTmpIzbor.Pitanje(g, null, null).Count, "drugi klik bez pitanja");
                Assert.AreEqual(3 - (int)prvi, g.Single(x => x.Prebacuje && !x.NajavaID.HasValue).Grupa, "ostaje drugi pravac");
            }
        }

        [TestMethod]
        public void Blokiran_pravac_je_siv_sa_razlogom()
        {
            var p = Pitanje(G(1), G(2), 2);
            Assert.IsFalse(p[1].Moze); Assert.AreEqual("nema stanice", p[1].Razlog); Assert.IsFalse(NajavaIzTmpIzbor.MozeOba(p));
            Assert.AreEqual(0, NajavaIzTmpIzbor.Izabrane(p, IzborPravca.Pravac2).Count); Assert.AreEqual(0, NajavaIzTmpIzbor.Izabrane(p, IzborPravca.Oba).Count);
            Assert.IsTrue(NajavaIzTmpIzbor.Izabrane(p, IzborPravca.Pravac1).SetEquals(new[] { 1 }));
        }
    }
}
