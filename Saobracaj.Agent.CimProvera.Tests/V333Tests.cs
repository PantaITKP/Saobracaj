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
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.3.3 (PROMPT_v3.3.3, UID 1557 + 1726 – voz 06 Zvornik Novi → Slatina RO): lošiji spisak ne prepisuje bolji, čitanje CIT 23 sa skena,
    /// stanice iz rezervnih izvora, KP kao platilac = GREŠKA, deonice u r7, referenca iz r7, pečat po boji i po tekstu API-ja.
    /// </summary>
    [TestClass]
    public class V333Tests
    {
        private static PravilaSkup pravila;

        [ClassInitialize]
        public static void Init(TestContext _)
        {
            var put = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pravila", "cim_validation_rules.json");
            pravila = PravilaSkup.IzTeksta(File.ReadAllText(put), put);
        }

        /// <summary>r7 tovarnog lista CIM ALRO 6.pdf (UID 1726, API).</summary>
        internal const string R7Alro = "Frachtzahler fuer ŽRS Strecke ist Nova Alumina doo Zvornik\nFrachtzahler fuer ŽS Strecke ist KP UIC 3212\nFrachtzahler fuer CFR Strecke ist DBC RO 3146\nCIM 6: ŽRS 89/26, KP 42/26, DBC RO 26/26";

        /// <summary>OCR strane 2 (CIT 23) CIM ALRO 6.pdf – zaglavlje, red zbira IZNAD tabele, plombe pre masa (izvod; red 25 OCR je pokvario: „3355 = 5396-0“).</summary>
        internal const string Cit23Ocr =
            "SPISAK KOLA\nNachweisung/wagenliste\nOtpravna stanica-Versnadbahnof   Drzava-Land   Stanica-Bahnhof\nZvornik Novi\nUputna stanica\nSlatina\n"
            + "Br. vagona   Naznaéenje vrste robe / br. Plombi   NHM   Masa robe   Tara   Bruto\nBr.   Spec.plombi   R   vagona   masa vag.   |Napom.\n"
            + "|Wagen nr.   Bezeichnung des Gutes / Plomben Ni   Masse Lad   Tare Wg.   Brutto Wag.   Bem.\nCALCINED METALLURGICAL GRADE ALUMINA   2818.20\n"
            + "1329.570 649.780   1979.350\n"
            + "3355 930 5398-6   ALUMINIUM OKSID-GLINICA/ 3213   3461   3230   3465   53.000   26.850   79.850\n"
            + "8356 932 2377-7   ALUMINIUM OKSID-GLINICA/   3232   3234   3235   3236   53.245   24.405   77.650\n"
            + "21   3355 930 5393-7   ALUMINIUM OKSID-GLINICA/   4930   4937   4942   3471   53.000   26.800   79.800\n"
            + "25 3355 = 5396-0 ALUMINIUM OKSID-GLINICA/ 4936   4960   4990   5000   53.000   26.900   79.900\n";

        // ------------------------------------------------------------------------------------------- A) lošiji spisak ne prepisuje bolji

        [TestMethod]
        public void A1_nepotpun_OCR_spisak_ne_zamenjuje_potpun_Excel_ni_Excel_iz_dosijea()
        {
            // UID 1726: OCR (prioritet 3) sa 14 kola posle Excela (prioritet 1) sa 24/25 kola – ne zamenjuje
            Assert.IsFalse(UpisUBazu.NovaVerzijaBolja(3, 1, 14, 24, false, false, false, out var z1));
            StringAssert.Contains(z1, "nižeg prioriteta");
            // OCR sa svih 25 kola – i dalje izvor nižeg prioriteta: samo dopunjava
            Assert.IsFalse(UpisUBazu.NovaVerzijaBolja(3, 1, 25, 24, false, true, false, out _));
            // isti prioritet, manje kola – nije potpun
            Assert.IsFalse(UpisUBazu.NovaVerzijaBolja(1, 1, 20, 25, false, null, null, out var z2));
            StringAssert.Contains(z2, "nije potpun");
            // Excel iz dosijea ima isti prioritet kao Excel u mailu – ispravljen Excel sa svim kolima zamenjuje
            Assert.IsTrue(UpisUBazu.NovaVerzijaBolja(1, 1, 25, 24, false, true, false, out _));
            // nova verzija istog izvora i ključa sa manje kola (ispravljen spisak) – zamenjuje
            Assert.IsTrue(UpisUBazu.NovaVerzijaBolja(1, 1, 20, 25, true, null, null, out _));
            // zbir mase: postojeća usklađena sa r25, nova nije – ne zamenjuje
            Assert.IsFalse(UpisUBazu.NovaVerzijaBolja(1, 1, 25, 25, false, false, true, out var z3));
            StringAssert.Contains(z3, "r25");
            // slaganje sa r25 (± 1 %): neto, tara ili neto + tara
            Assert.IsTrue(UpisUBazu.Slaze(new[] { 1329.570m }, 1329.570m, 649.780m));
            Assert.IsFalse(UpisUBazu.Slaze(new[] { 1329.570m }, 744.715m, 359.185m), "14 kola iz OCR-a");
            Assert.IsTrue(UpisUBazu.Slaze(new[] { 1979.350m }, 1329.570m, 649.780m), "bruto = neto + tara");
        }

        private static Dokument Spisak(string fajl, string izvor, params (string broj, double tara, double neto)[] kola)
        {
            var s = new SpisakKola();
            int rb = 0;
            foreach (var (b, t, n) in kola) s.Kola.Add(new KolaNaSpisku { Broj = b, Rb = ++rb, TaraKg = t, NetoKg = n });
            return new Dokument { Tip = TipDokumenta.SpisakKola, Fajl = fajl, Izvor = izvor, Spisak = { s } };
        }

        [TestMethod]
        public void A3_kontrolna_cifra_je_sudija_izmedju_izvora()
        {
            Assert.IsFalse(BrojKolaUic.KontrolnaIspravna("335593053977"), "Excel red 21 „3355 930 5397-7“");
            Assert.IsTrue(BrojKolaUic.KontrolnaIspravna("335593053937"), "CIT 23 red 21 „3355 930 5393-7“");
            // isti mail: Excel je glavni (redosled), broj na istom mestu iz CIT 23 prolazi kontrolnu cifru – uzima se on
            var excel = Spisak("alro slatina iskaz 6.xlsx", "excel", ("335593053887", 26900, 53000), ("335593053977", 26800, 53000), ("335593053747", 26700, 52900));
            var cit = Spisak("CIM ALRO 6.pdf", "ocr", ("335593053887", 26900, 53000), ("335593053937", 26800, 53000), ("335593053747", 26700, 52900));
            var g = UpisUBazu.RedosledGrupe(new List<Dokument> { cit, excel });
            Assert.AreSame(excel, g[0]);
            var s = UpisUBazu.Spoji(g);
            CollectionAssert.AreEqual(new[] { "335593053887", "335593053937", "335593053747" }, s.Kola.Select(k => k.Broj).ToList(), "redosled iz Excela, broj iz CIT 23");
            // v3.8.4 (K15, odluka 28.12.): Excel sam (UID 1557) – broj se upisuje kako piše uz INTERNO; kasniji izvor (UID 1726) ga ispravlja, bez duplog reda
            var kakoPise = UpisUBazu.Spoji(new List<Dokument> { Spisak("alro slatina iskaz 6.xlsx", "excel", ("335593053887", 26900, 53000), ("335593053977", 26800, 53000), ("335593053747", 26700, 52900)) });
            Assert.AreEqual(3, kakoPise.Kola.Count);
            Assert.IsTrue(kakoPise.KakoPise.Contains("335593053977"));
            var par = UpisUBazu.IstaKolaPoCifri(new[] { ("335593053887", (decimal?)26.9m), ("335593053977", 26.8m) }, new[] { ("335593053887", (decimal?)26.9m), ("335593053937", 26.8m) });
            CollectionAssert.AreEqual(new[] { ("335593053977", "335593053937") }, par);
            Assert.AreEqual(0, UpisUBazu.IstaKolaPoCifri(new[] { ("335593053977", (decimal?)26.8m) }, new[] { ("335593053937", (decimal?)24.1m) }).Count, "druga tara – druga kola");
            // sa skena (PDF) broj se ne upisuje, ali mesto i mase ostaju zapisani za kasniji izvor
            var sam = UpisUBazu.Spoji(new List<Dokument> { Spisak("alro slatina iskaz 6.pdf", "ocr", ("335593053887", 26900, 53000), ("335593053977", 26800, 53000), ("335593053747", 26700, 52900)) });
            Assert.AreEqual(2, sam.Kola.Count);
            Assert.AreEqual(1, sam.IzostavljenaKola.Count);
            Assert.AreEqual(2, sam.IzostavljenaKola[0].Rb, "mesto RB 2");
            var zapis = UpisUBazu.ZapisIzostavljenih(sam.IzostavljenaKola[0]);
            var nazad = UpisUBazu.IzZapisaIzostavljenih("33559305397-7", zapis);
            Assert.AreEqual(2, nazad.Rb);
            Assert.AreEqual(26800, nazad.TaraKg);
            Assert.AreEqual(53000, nazad.NetoKg);
        }

        // ------------------------------------------------------------------------------------------- B) CIT 23 sa skena

        [TestMethod]
        public void B1_B3_kolone_plombi_nisu_NHM_ni_mase_NHM_iz_zaglavlja()
        {
            var kola = LokalniCitac.Cit23Kola(Cit23Ocr, out var uk, out var nhm, out var zbirN);
            CollectionAssert.AreEqual(new[] { "335593053986", "835693223777", "335593053937" }, kola.Select(k => k.Broj).ToList(), "red 25 sa pokvarenim brojem se ne izmišlja");
            Assert.IsTrue(kola.All(k => k.Nhm.Length == 0), "plombe (3461, 3232 …) nisu NHM");
            Assert.AreEqual(53000, kola[0].NetoKg); Assert.AreEqual(26850, kola[0].TaraKg); Assert.AreEqual(79850, kola[0].BrutoKg);
            Assert.AreEqual(53245, kola[1].NetoKg); Assert.AreEqual(24405, kola[1].TaraKg);
            Assert.AreEqual("281820", nhm, "NHM 2818.20 iz zaglavlja");
            // red zbira iznad tabele nije jednak zbiru tri pročitana reda – nije „Ukupno“, nego znak nepotpunog spiska
            Assert.IsNull(uk.neto);
            Assert.IsNotNull(zbirN);
            Assert.AreEqual(1329570, zbirN.Value.neto, 1);
        }

        [TestMethod]
        public void B2_red_zbira_iznad_tabele_vazi_kada_je_zbir()
        {
            var t = "Masa robe   Tara   Bruto\n133.245 51.255   184.500\n"
                    + "3355 930 5398-6   ALUMINIUM/ 3213   3461   3230   3465   53.000   26.850   79.850\n"
                    + "8356 932 2377-7   ALUMINIUM/   3232   3234   3235   3236   80.245   24.405   104.650\n";
            var kola = LokalniCitac.Cit23Kola(t, out var uk, out _, out var zbirN);
            Assert.AreEqual(2, kola.Count);
            Assert.AreEqual(133245, uk.neto.Value, 1); Assert.AreEqual(51255, uk.tara.Value, 1); Assert.AreEqual(184500, uk.bruto.Value, 1);
            Assert.IsNull(zbirN);
            // prvi red (53,000 – masa jednih kola) nikad nije „Ukupno“
            var samo = LokalniCitac.Cit23Kola("3355 930 5398-6   X/ 3213   53.000   26.850   79.850\n53.000\n", out var uk2, out _, out _);
            Assert.AreEqual(1, samo.Count); Assert.IsNull(uk2.neto);
        }

        [TestMethod]
        public void B3_X29_NHM6_se_ne_prijavljuje_kada_je_NHM6_u_zaglavlju()
        {
            var s = new SpisakKola { NhmZaglavlje = "281820" };
            s.Kola.Add(new KolaNaSpisku { Broj = "335593053986", Nhm = "3461" });
            var d = new Dokument { Tip = TipDokumenta.SpisakKola, Fajl = "CIM ALRO 6.pdf", Izvor = "ocr", Spisak = { s } };
            var r = Proveri(MotorTests.IspravanCim(), "tekst", d);
            Assert.IsFalse(Svi(r).Any(n => n.Pravilo == "X29-NHM6"), string.Join("; ", Svi(r).Select(n => n.Pravilo)));
            // bez NHM u zaglavlju – i dalje preporuka (pravilo radi)
            s.NhmZaglavlje = "";
            Assert.IsTrue(Svi(Proveri(MotorTests.IspravanCim(), "tekst", d)).Any(n => n.Pravilo == "X29-NHM6"));
        }

        private static RezultatProvere Proveri(CimList c, string izvor, params Dokument[] ostali)
        {
            var u = new UlazProvere
            {
                Dokumenti = new List<Dokument> { new Dokument { Tip = TipDokumenta.Cim, Fajl = "CIM ALRO 6.pdf", Izvor = izvor, Strane = { 1 }, Cim = { c } } }.Concat(ostali).ToList(),
                RezimKp = "kp", ReferentniDatum = new DateTime(2026, 12, 1), Prag = 0.7,
            };
            return new Motor(pravila).Proveri(u);
        }

        private static IEnumerable<Nalaz> Svi(RezultatProvere r) => r.Listovi.SelectMany(l => l.Nalazi.Concat(l.Nalazi.SelectMany(n => n.Takodje)));

        // ------------------------------------------------------------------------------------------- C) stanice

        private static Sifarnici Stanice()
        {
            var s = new Sifarnici();
            s.Stanice.Add(new StanicaZapis { Id = 391, Opis = "Zvornik Novi", Drzava = "BA" });
            s.Stanice.Add(new StanicaZapis { Id = 629, Opis = "Zvornik Novi", Drzava = "BA", NaGranici = true });
            s.Stanice.Add(new StanicaZapis { Id = 1350, Opis = "Slatina RO", Drzava = "RO", Kod = "53 12895-9" });
            s.Stanice.Add(new StanicaZapis { Id = 147, Opis = "Ibarska Slatina", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 288, Opis = "Ratina", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 9100, Opis = "Slatina", Drzava = "HR" });
            s.UpotrebaStanica[629] = 40; s.UpotrebaStanica[391] = 2;
            return s.Pripremi();
        }

        [TestMethod]
        public void C_rezervni_izvori_stanica_naziv_sa_drzavom_sifra_i_r57()
        {
            var pk = new Poklapanje(Stanice());
            // r10 „SLATINA / ROMANIA“: naziv u šifarniku sa oznakom države („Slatina RO“) – presuđuje država (Slatina HR nije kandidat)
            var up = pk.Stanica("SLATINA\nSLATINA\nROMANIA", null, "ROMANIA");
            Assert.AreEqual(1350, up.Id, up.Napomena + " | " + up.Kandidati);
            // šifra stanice r12 (53 12895-9)
            Assert.AreEqual(1350, pk.Stanica("", "53 12895-9").Id);
            // isti naziv – otpravna je stanica koja nije „na granici“ (391), i kada se 629 više koristi
            var otp = pk.Stanica("Zvornik Novi, Republika Srpska, BIH", null, "BIH");
            Assert.AreEqual(391, otp.Id, otp.Kandidati);
            // prevozni put r57: prva i poslednja stanica relacija
            var c = new CimList();
            c.R57.Tekst = "ŽRS : 0044\nKP : 3212\nDBC RO: 3146\nZvornik Novi - Zvornik Novi gr.\nBrasina gr. - Vršac gr.\nStamora Moravita gr. - Slatina";
            var (prva, poslednja, izvor) = PosaoIzDokumenata.KrajeviPuta(c);
            Assert.AreEqual("Zvornik Novi", prva); Assert.AreEqual("Slatina", poslednja); Assert.AreEqual("r57", izvor);
        }

        [TestMethod]
        public void C4_besmislen_OCR_ustupa_API_ju()
        {
            StringAssert.Contains(LokalniCitac.OcrBesmislen("3BOPHHK HOBM", "ЖРС / ЗВОРНИК НОВИ 6"), "ćirilica");
            Assert.IsNotNull(LokalniCitac.OcrBesmislen("D Kona 6p. -", "It. Wagenliste"));
            Assert.IsNull(LokalniCitac.OcrBesmislen("JCI, INVOICE, DISPATCH LIST", "JCI, INVOICE, DISPATCH LIST,"), "ispravan OCR");
            Assert.IsNull(LokalniCitac.OcrBesmislen("Zvornik Novi, Republika Srpska, BIH", "Zvornik Novi, Republika Srpska, BIH"));
        }

        // ------------------------------------------------------------------------------------------- D) platilac, E) referenca

        [TestMethod]
        public void D_deonice_u_r7_i_KP_kao_platilac_za_Srbiju()
        {
            var a = Provere.AnalizirajR7(R7Alro, pravila.Kp);
            var srb = a.ZaSrbiju.ToList();
            Assert.AreEqual(1, srb.Count, string.Join("; ", srb.Select(x => x.Zapis)));
            Assert.IsTrue(srb[0].Kp, "KP je naveden kao platilac za ŽS deonicu");
            // platilac za ŽRS (Republika Srpska, BiH) i CFR nije platilac za Srbiju – nije kandidat
            Assert.IsTrue(a.Platioci.Any(p => p.Naziv.StartsWith("Nova Alumina") && !p.PokrivaSrbiju));
            Assert.IsTrue(a.Platioci.Any(p => p.Naziv.StartsWith("DBC RO") && !p.PokrivaSrbiju));
            // „16. Plaćanje u RS KP : 3212“ (Vt 0033) – isto KP kao platilac za Srbiju
            Assert.IsTrue(Provere.AnalizirajR7("16. Plaćanje u RS KP : 3212", pravila.Kp).ZaSrbiju.All(x => x.Kp));
        }

        [TestMethod]
        public void D_KP_platilac_je_GRESKA_i_na_skenu_niske_pouzdanosti_a_PlatilacID_ostaje_NULL()
        {
            var c = MotorTests.IspravanCim();
            c.R7 = new ListaRubrika { Tekst = R7Alro, Status = StatusRubrike.Popunjeno, Pouzdanost = 0.85 };
            c.ApiRubrike.Add("7");
            c.PouzdanostStrane = 0.73;
            var r = Proveri(c, "ocr");
            var n = Svi(r).FirstOrDefault(x => x.Pravilo == "KP7-NIJE-PLATILAC");
            Assert.IsNotNull(n, string.Join("; ", Svi(r).Select(x => x.Pravilo + ":" + x.Tezina)));
            Assert.AreEqual(Tezina.Greska, n.TezinaPravila);
            Assert.IsFalse(n.SamoInterno);
            StringAssert.Contains(n.Tekst + " " + n.Detalj, "ne može biti prevozilac KP");
            // v3.3.3 (D1, Vt 0033 – CUV): i na CUV-u
            Assert.IsFalse(Provere.SamoCim.Contains("KP7-NIJE-PLATILAC"));
        }

        [TestMethod]
        public void E1_referenca_iz_r7_deo_za_KP()
        {
            Assert.AreEqual("KP 42/26", PosaoIzDokumenata.BrojPosiljkeKp(R7Alro));
            Assert.AreEqual("KP 42/26", PosaoIzDokumenata.BrojPosiljkeKp("CIM 6: ŽRS 89/26, KP 42/26, DBC RO 26/26"));
            Assert.IsNull(PosaoIzDokumenata.BrojPosiljkeKp("KP 42/26"), "bez drugih prevozilaca – nije niz brojeva pošiljke");
            Assert.IsNull(PosaoIzDokumenata.BrojPosiljkeKp("Frachtzahler fuer ŽS Strecke ist KP UIC 3212"));
        }

        [TestMethod]
        public void D3_platilac_se_bira_rucno_na_formi_tmpJobs()
        {
            // PlatilacID ostaje NULL (D1); ručni izbor i snimanje idu istim putem kao pošiljalac/primalac (3.3.1 F1) – kolona je među ručnim kolonama forme
            CollectionAssert.Contains(Saobracaj.Common.TmpJobsUpiti.RucneKolone(true), "PlatilacID");
            CollectionAssert.Contains(Saobracaj.Common.TmpJobsUpiti.RucneKolone(false), "PlatilacID");
        }

        // ------------------------------------------------------------------------------------------- G) r62 i brzina, H) Lukavac02

        [TestMethod]
        public void G1_kontrolna_cifra_stanice_Luhn()
        {
            Assert.IsTrue(PosaoIzDokumenata.KontrolnaStanice("16509", '2'), "72 16509-2");
            Assert.IsFalse(PosaoIzDokumenata.KontrolnaStanice("16509", '7'));
            // 83 06774: Luhn daje 4 – za Italiju kontrolna cifra nije Luhn (LuhnZemlje = 72), pa OCR „-4“ / dokument „-9“ agent ne presuđuje
            Assert.IsTrue(PosaoIzDokumenata.KontrolnaStanice("06774", '4'));
        }

        [TestMethod]
        public void H_list_bez_procitane_Srbije_nije_NIJE_KP_kada_je_drugi_list_istog_fajla_KP()
        {
            var kp = MotorTests.IspravanCim();
            var bez = new CimList { Obrazac = "CIM", RedniBroj = 2 };
            var d = new Dokument { Tip = TipDokumenta.Cim, Fajl = "1854_261114114046_001.pdf", Izvor = "ocr", Strane = { 1, 3 }, Cim = { bez, kp } };
            var r = new Motor(pravila).Proveri(new UlazProvere { Dokumenti = new List<Dokument> { d }, RezimKp = "kp", ReferentniDatum = new DateTime(2026, 11, 14), Prag = 0.7 });
            Assert.IsFalse(Svi(r).Any(n => n.Pravilo == "NIJE-KP"), string.Join("; ", Svi(r).Select(n => n.Pravilo)));
            Assert.IsTrue(Svi(r).Any(n => n.Pravilo == "KP-NESIGURNO"));
            // isti list sam u fajlu (nema drugog KP lista) – i dalje „nije KP“
            var d2 = new Dokument { Tip = TipDokumenta.Cim, Fajl = "drugi.pdf", Izvor = "ocr", Strane = { 1 }, Cim = { new CimList { Obrazac = "CIM" } } };
            var r2 = new Motor(pravila).Proveri(new UlazProvere { Dokumenti = new List<Dokument> { d2 }, RezimKp = "kp", ReferentniDatum = new DateTime(2026, 11, 14), Prag = 0.7 });
            Assert.IsTrue(Svi(r2).Any(n => n.Pravilo == "NIJE-KP"));
        }

        // ------------------------------------------------------------------------------------------- F) pečat

        [TestMethod]
        public void F1_pecat_po_boji_strane()
        {
            Assert.IsTrue(Raster.PlavoLjubicasto(200, 90, 40), "plavo (B, G, R)");
            Assert.IsTrue(Raster.PlavoLjubicasto(170, 60, 150), "ljubičasto");
            Assert.IsFalse(Raster.PlavoLjubicasto(60, 160, 60), "zelena linija obrasca CIM");
            Assert.IsFalse(Raster.PlavoLjubicasto(30, 30, 30), "crno");
            Assert.IsFalse(Raster.PlavoLjubicasto(240, 240, 240), "belo");
            byte[] png;
            using (var bmp = new Bitmap(400, 400))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.White);
                    g.FillRectangle(Brushes.Black, 20, 20, 100, 10);
                    using (var pen = new Pen(Color.FromArgb(40, 70, 190), 4)) g.DrawRectangle(pen, 220, 220, 120, 60);
                }
                using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); png = ms.ToArray(); }
            }
            var r = Raster.IzSlike(png);
            Assert.IsTrue(r.UdeoBoje(0.5, 0.5, 0.9, 0.8) > CimParser.PragBojePecata, "plavi okvir pečata");
            Assert.AreEqual(0, r.UdeoBoje(0.0, 0.0, 0.4, 0.2).Value, 1e-9, "crni tekst nije boja");
            // keš strana (PNG 1 bit) čuva masku boje
            var r2 = Raster.IzPng(r.UPng(), r.UPngLinije(), r.UPngBoje());
            Assert.AreEqual(r.UdeoBoje(0.5, 0.5, 0.9, 0.8).Value, r2.UdeoBoje(0.5, 0.5, 0.9, 0.8).Value, 1e-9);
            Assert.IsNull(Raster.IzPng(r.UPng()).UdeoBoje(0, 0, 1, 1), "stari keš bez boje");
            // odluka o pečatu: otisak u boji u r58a
            Assert.AreEqual("da", CimParser.Pecat58a(new List<Rec> { new Rec { T = "3BOPHHK", Pouzdanost = 0.9 }, new Rec { T = "HOBM", Pouzdanost = 0.9 } }, 0.03, null, 0, 0.02).stanje);
        }

        [TestMethod]
        public void F2_pecat_po_tekstu_API_ja()
        {
            Assert.IsTrue(CimParser.TekstPecataApi("ЖРС / ЗВОРНИК НОВИ 6"));
            Assert.IsTrue(CimParser.TekstPecataApi("Cargo Trans Vagon S.A."));
            Assert.IsTrue(CimParser.TekstPecataApi("INRAIL"));
            Assert.IsFalse(CimParser.TekstPecataApi("3212 KP"), "kucana šifra prevozioca nije pečat");
            Assert.IsFalse(CimParser.TekstPecataApi(""));
            var reci = new List<Rec> { new Rec { T = "ЖРС", Pouzdanost = 0.85, Font = "API" }, new Rec { T = "ЗВОРНИК НОВИ 6", Pouzdanost = 0.85, Font = "API" } };
            var (st, znak) = CimParser.Pecat58a(reci, 0.02);
            Assert.AreEqual("da", st, znak);
            StringAssert.Contains(znak, "API");
        }
    }
}
