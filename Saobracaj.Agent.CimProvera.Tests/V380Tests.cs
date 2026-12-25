using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.8.0 – blok A (odgovori na pitanja iz 3.7.0) i B6 (N57–N59).</summary>
    [TestClass]
    public class V380Tests
    {
        private static DateTime D(int d) => new DateTime(2026, 12, d);

        // ---------- A1 (odluka (b)): posao samo sa odlaskom posle odlaska para i drugom oznakom voza je kasniji obrt ----------

        [TestMethod, TestCategory("V380")]
        public void A1_posao_samo_sa_kasnijim_odlaskom_druge_oznake_ne_blokira_par()
        {
            // 3496 (dolazak 06.12., 007BARNIS26) + 3699 (odlazak 07.12., 008NISBAR26); 4934 – samo odlazak 11.12., 009NISBAR26
            Assert.IsTrue(UpisUBazu.ObrtVanPara(null, D(11), D(6), D(7), drugaOznaka: true));
            // bez druge oznake (ili nepoznata) – zaštita ostaje kao u 3.7.0
            Assert.IsFalse(UpisUBazu.ObrtVanPara(null, D(11), D(6), D(7)));
            // isti dan kao odlazak para – nije „posle“
            Assert.IsFalse(UpisUBazu.ObrtVanPara(null, D(7), D(6), D(7), drugaOznaka: true));
            // treći posao ima i dolazak (u okviru para) – pravilo samo za „samo odlazak“
            Assert.IsFalse(UpisUBazu.ObrtVanPara(D(6), D(11), D(6), D(7), drugaOznaka: true));
        }

        // ---------- A14 (korisnik 22.12.: „da“): Novi Sad 230 = Novi Sad ranžirna 231 ----------

        [TestMethod, TestCategory("V380")]
        public void A14_fajl_isti_cvor_ima_Novi_Sad_230_231_i_Nis_225_226()
        {
            var dir = Path.GetDirectoryName(typeof(UpisUBazu).Assembly.Location);
            var f = Path.Combine(dir, "pravila", "isti_cvor.csv");
            Assert.IsTrue(File.Exists(f), f);
            var p = Sifarnici.ParoviIstogCvora(f).ToList();
            CollectionAssert.Contains(p, (230, 231));
            CollectionAssert.Contains(p, (225, 226));
            var g = Sifarnici.GrupeIstogCvora(new[] { (230, "Novi Sad", "SRB"), (231, "Novi Sad ranžirna", "SRB"), (1617, "Novi Sad lokoteretna", "SRB") }, p);
            Assert.AreEqual(g[230], g[231]);
            Assert.AreNotEqual(g[230], g.TryGetValue(1617, out var x) ? x : 1617, "lokoteretna nije u odluci");
        }

        private static ListPosla L(string kljuc, int st2, double neto, double? bruto, string kola = null)
        {
            var p = new PodaciPosla { KljucPosiljke = kljuc, NetoKg = neto, BrutoKg = bruto, Nhm4 = "7019", Smer = 1, VrstaLista = "DOLAZAK" };
            if (kola != null) p.Kola = kola.Split(',').ToList();
            p.V["OtpravnaID"] = 1241; p.V["UputnaID"] = st2; p.V["Stanica1ID"] = 382; p.V["Stanica2ID"] = st2;
            return new ListPosla { P = p, Oznaka = kljuc };
        }

        // ---------- N57 (UID 4672): sken „1147_001.pdf“ (Novi Sad 230) i „T-ZIZ-TP007_035427.pdf“ (Novi Sad ranžirna 231) – isti list, jedan voz ----------

        [TestMethod, TestCategory("V380")]
        public void N57_dva_lista_istog_maila_Novi_Sad_i_Novi_Sad_ranzirna_su_jedan_voz()
        {
            var g = Sifarnici.GrupeIstogCvora(new[] { (230, "Novi Sad", "SRB"), (231, "Novi Sad ranžirna", "SRB") }, new[] { (230, 231) });
            int? Cvor(int? id) => id.HasValue && g.TryGetValue(id.Value, out var c) ? c : id;
            var sken = L("list:ursa slovenija proizvodnja|e suovitka", 230, 220052, null);
            var digitalni = L("r62:79-426007-2179-17051", 231, 220052, 226620, "335345678901");
            Assert.AreEqual(1, UpisUBazu.Vozovi(new List<ListPosla> { sken, digitalni }, Cvor).Count, "isti čvor (A14) – jedan voz, jedan posao");
            // bez odluke A14 (samo Bor 55 = 56) – dva voza (stanje 3.7.0: 8857 + 8858)
            Assert.AreEqual(2, UpisUBazu.Vozovi(new List<ListPosla> { L("a", 230, 220052, null), L("r62:x", 231, 220052, 226620, "335345678901") }, UpisUBazu.Cvor).Count);
        }

        // ---------- N58 (UID 4690 → 8859, 4696 „RE: NAJAVA …“ → 8860): najava u niti posla dopunjuje posao ----------

        [TestMethod, TestCategory("V380")]
        public void N58_najava_u_niti_posla_istog_cvora_i_broja_kola_dopunjuje_posao()
        {
            int? Cvor(int? id) => id == 231 ? 230 : id;
            var o = new UpisUBazu.OdlukaNajave { Grupa = 1, Vrsta = "NEPOTPUN", Otpravna = 487, Uputna = 230, Stanica2 = 230 };
            var s = new StavkaNajave { BrojKola = 27 };
            Assert.AreEqual("", UpisUBazu.NitDopunjujeOdluka(o, s, 487, 231, 27, false, false, Cvor), "isti čvor, ista otpravna, 27 kola – dopuna");
            StringAssert.Contains(UpisUBazu.NitDopunjujeOdluka(o, s, 487, 231, 27, true, false, Cvor), "NajavaID", "posao u dbo najavi se ne menja – samo dokument i INTERNO");
            Assert.IsNull(UpisUBazu.NitDopunjujeOdluka(o, s, 999, 231, 27, false, false, Cvor), "druga otpravna");
            Assert.IsNull(UpisUBazu.NitDopunjujeOdluka(o, s, 487, 231, 12, false, false, Cvor), "drugi broj kola");
            Assert.IsNull(UpisUBazu.NitDopunjujeOdluka(o, s, 487, 231, 27, false, true, Cvor), "pripojen posao");
            Assert.AreEqual("", UpisUBazu.NitDopunjujeOdluka(o, new StavkaNajave(), 487, 231, 27, false, false, Cvor), "najava bez broja kola");
        }

        [TestMethod, TestCategory("V380")]
        public void B3_N58_najava_drugog_voza_nije_dopuna_posla_niti_3780_3867()
        {
            // 3867 „2 част, odgovor.doc“ (voz 48086, 12 kola) ne ide u posao niti 48008 (12 kola, isti čvor)
            var o = new UpisUBazu.OdlukaNajave { Grupa = 1, Vrsta = "NEPOTPUN", Otpravna = 1251, Uputna = 270, Stanica2 = 270 };
            var s = new StavkaNajave { BrojKola = 12, Voz = "48086" };
            Assert.IsNull(UpisUBazu.NitDopunjujeOdluka(o, s, 1251, 270, 12, false, false, x => x, "48008"), "drugi broj voza");
            Assert.AreEqual("", UpisUBazu.NitDopunjujeOdluka(o, s, 1251, 270, 12, false, false, x => x, "48086"), "isti voz");
            Assert.AreEqual("", UpisUBazu.NitDopunjujeOdluka(o, s, 1251, 270, 12, false, false, x => x, null), "posao bez voza");
        }

        [TestMethod, TestCategory("V380")]
        public void N59_odlazak_istog_satla_bez_kola_izmedju_je_dokaz_medjuobrta()
        {
            // 3209 dolazak 279E 01.12., 4567 297F 21.12. (ista 27 kola); 4836 297F 11.12. bez spiska kola
            var od = new DateTime(2026, 12, 1); var doo = new DateTime(2026, 12, 21);
            StringAssert.Contains(UpisUBazu.OdlazakSatlaBezKolaOdluka(od, doo, new[] { (4836, "297", (DateTime?)new DateTime(2026, 12, 11), 0) }), "posao 4836");
            Assert.IsNull(UpisUBazu.OdlazakSatlaBezKolaOdluka(od, doo, new[] { (4836, "297", (DateTime?)new DateTime(2026, 12, 11), 27) }), "kola poznata – odlučuje EvidencijaIzTeretnica");
            Assert.IsNull(UpisUBazu.OdlazakSatlaBezKolaOdluka(od, doo, new[] { (2157, "279", (DateTime?)new DateTime(2026, 11, 28), 0) }), "odlazak pre dolaska");
            Assert.IsNull(UpisUBazu.OdlazakSatlaBezKolaOdluka(od, doo, new[] { (9999, "297", (DateTime?)new DateTime(2026, 12, 21), 0) }), "isti dan kao odlazak para");
            Assert.IsNull(UpisUBazu.OdlazakSatlaBezKolaOdluka(od, doo, new[] { (9999, "297", (DateTime?)null, 0) }), "bez datuma");
        }

        [TestMethod, TestCategory("V380")]
        public void B3_ime_priloga_bez_oznake_odgovora()
        {
            Assert.AreEqual(UpisUBazu.ImeBezOdgovora("PREDAVIZO BULMARKET KP - Pov -15.12.2026 - 2 част.doc"),
                            UpisUBazu.ImeBezOdgovora("PREDAVIZO BULMARKET KP - Pov -15.12.2026 - 2 част, odgovor.doc"));
            Assert.AreEqual(UpisUBazu.ImeBezOdgovora("Najava 12.xlsx"), UpisUBazu.ImeBezOdgovora("RE_ Najava 12.xlsx"));
            Assert.AreNotEqual(UpisUBazu.ImeBezOdgovora("PREDAVIZO - 1 част.doc"), UpisUBazu.ImeBezOdgovora("PREDAVIZO - 2 част, odgovor.doc"));
        }

        [TestMethod, TestCategory("V380")]
        public void R_L642_prazna_vrednost_iz_Red_je_null_ili_DBNull()
        {
            Assert.IsTrue(UpisUBazu.Prazna(null), "Red() vraća null za NULL kolonu");
            Assert.IsTrue(UpisUBazu.Prazna(DBNull.Value));
            Assert.IsFalse(UpisUBazu.Prazna(5));
        }

        // ---------- C3 (S8): jedan red po (pravilo, rubrika, list, primalac) – primeri iz arhive v370c ----------

        private static Pravila.Nalaz N(string pravilo, string rubrika, string tezina, string uputstvo, string detalj, bool interno = false) =>
            new Pravila.Nalaz { Pravilo = pravilo, Rubrika = rubrika, Tezina = tezina, TezinaPravila = tezina, Uputstvo = uputstvo, Detalj = detalj,
                                Tekst = (uputstvo + " " + detalj).Trim(), SamoInterno = interno, Kljuc = pravilo + "|" + rubrika + "|" + detalj };

        [TestMethod, TestCategory("V380")]
        public void C3_dve_carinske_isprave_van_r9_su_jedan_red_sa_obe()
        {
            // UID 204 (doc00429320261114120847.pdf): X22 dvaput na istom listu
            var u = "Priložen je carinski dokument";
            var r = Pravila.Motor.Dedupliciraj(new List<Pravila.Nalaz>
            {
                N("X22", "9", Pravila.Tezina.Greska, "", u + " (izvozna deklaracija (EX/VDD) – doc.pdf str. 1, 2), a nije naveden u rubrici 9."),
                N("X22", "9", Pravila.Tezina.Greska, "", u + " (carinski dokument – doc.pdf str. 3), a nije naveden u rubrici 9."),
            });
            Assert.AreEqual(1, r.Count);
            StringAssert.Contains(r[0].Tekst, "str. 1, 2");
            StringAssert.Contains(r[0].Tekst, "str. 3");
        }

        [TestMethod, TestCategory("V380")]
        public void C3_isto_pravilo_dve_tezine_postaje_jedan_red_vece_tezine()
        {
            // UID 61 (CIM WAGON 765-1): R16 greška (mesto) i R16 upozorenje (datum, pre overe)
            var up = "Rubrika 16: upisati mesto preuzimanja.";
            var r = Pravila.Motor.Dedupliciraj(new List<Pravila.Nalaz>
            {
                N("R16", "16", Pravila.Tezina.Upozorenje, up, "Nedostaje: datum, vreme (čas)."),
                N("R16", "16", Pravila.Tezina.Greska, up, "Nedostaje: mesto/stanica."),
            });
            Assert.AreEqual(1, r.Count);
            Assert.AreEqual(Pravila.Tezina.Greska, r[0].Tezina);
            StringAssert.Contains(r[0].Tekst, "datum");
            StringAssert.Contains(r[0].Tekst, "mesto/stanica");
            Assert.AreEqual(1, r[0].Tekst.Split(new[] { up }, StringSplitOptions.None).Length - 1, "uputstvo samo jednom");
        }

        [TestMethod, TestCategory("V380")]
        public void C3_interni_red_ostaje_poseban_od_reda_za_posiljaoca()
        {
            // UID 22: R62-OBLIK greška pošiljaocu + interna napomena RICS – interni tekst nikad ne ide pošiljaocu
            var r = Pravila.Motor.Dedupliciraj(new List<Pravila.Nalaz>
            {
                N("R62-OBLIK", "62", Pravila.Tezina.Greska, "Rubrika 62: upisati identifikaciju.", "Nedostaje: broj otpravljanja."),
                N("R62-OBLIK", "62", Pravila.Tezina.Info, "", "r62: preduzeće 5063 – šifra nije u RICS 2021 – proveriti ručno.", interno: true),
            });
            Assert.AreEqual(2, r.Count);
            Assert.IsFalse(r.Single(x => !x.SamoInterno).Tekst.Contains("RICS"));
        }

        [TestMethod, TestCategory("V380")]
        public void C3_interni_KP7_INFO_upozorenje_i_info_jedan_red()
        {
            // UID 272: „Ponuda 8926 nije proverena – baza nedostupna“ (upozorenje) i „Platilac za deonicu kroz Srbiju: 8926.“ (info), oba interna
            var r = Pravila.Motor.Dedupliciraj(new List<Pravila.Nalaz>
            {
                N("KP7-INFO", "7", Pravila.Tezina.Upozorenje, "", "Ponuda 8926 nije proverena – baza nedostupna.", interno: true),
                N("KP7-INFO", "7", Pravila.Tezina.Info, "", "Platilac za deonicu kroz Srbiju: 8926.", interno: true),
            });
            Assert.AreEqual(1, r.Count);
            Assert.AreEqual(Pravila.Tezina.Upozorenje, r[0].Tezina);
            StringAssert.Contains(r[0].Tekst, "Platilac za deonicu");
        }

        // ---------- B1 (M6): događaj šatla po oznaci iz rečenice ----------

        [TestMethod, TestCategory("V380")]
        public void B1_oznake_satla_iz_recenice()
        {
            // primeri iz baze 22.12. (nevezani događaji 10972, 13822, 9459, 8041, 15801)
            CollectionAssert.AreEqual(new[] { "HERSAD92" }, UpisUBazu.OznakeSatla("@KP: HER-SAD92 is on the way.").ToArray());
            CollectionAssert.AreEqual(new[] { "SADHER93" }, UpisUBazu.OznakeSatla("CIM za SAD-HER 93").ToArray());
            CollectionAssert.AreEqual(new[] { "HERSAD87" }, UpisUBazu.OznakeSatla("the imported for HER-SAD 087 and HER-SAD 087 .").ToArray());
            CollectionAssert.AreEqual(new[] { "HERSAD95", "SADHER94" }, UpisUBazu.OznakeSatla("HER-SAD 95 / SAD-HER 94").ToArray());
            Assert.AreEqual(0, UpisUBazu.OznakeSatla("Novi Sad - week 1_ 2027 - preliminary plan").Count);
            Assert.AreEqual(0, UpisUBazu.OznakeSatla("SAD-SAD 12, HERNE 2027").Count, "ista strana nije oznaka");
            Assert.AreEqual(0, UpisUBazu.OznakeSatla("THESADHER 12").Count, "deo reči nije oznaka");
        }

        // ---------- A3 (N53): industrijski kolosek = utovarno mesto; „exSDEE17“ = izvor reference ----------

        [TestMethod, TestCategory("V380")]
        public void A3_industrijski_kolosek_ispod_stanice_je_utovarno_mesto()
        {
            var l = PosaoIzDokumenata.ParoviUtovarnogMesta("PANČEVO VAROŠ\nind.kol. PETROHEMIJE\nSerbia", false);
            Assert.IsTrue(l.Any(x => x.x == "PANČEVO VAROŠ" && x.y == "ind.kol. PETROHEMIJE" && x.um), string.Join(" | ", l));
            l = PosaoIzDokumenata.ParoviUtovarnogMesta("Elemir, industrijski kolosek Naftagas", false);
            Assert.IsTrue(l.Any(x => x.x == "Elemir" && x.y.EndsWith("Naftagas")), string.Join(" | ", l));
            Assert.AreEqual(0, PosaoIzDokumenata.ParoviUtovarnogMesta("PANČEVO VAROŠ\nind.kol. PETROHEMIJE", true).Count, "tekst maila: samo izričito u.m.");
            Assert.AreEqual(0, PosaoIzDokumenata.ParoviUtovarnogMesta("Kindkolonne 12", false).Count);
        }

        [TestMethod, TestCategory("V380")]
        public void A3_ex_oznaka_samo_kada_je_referenca_procitana_iz_nje()
        {
            Assert.IsTrue(UpisUBazu.ReferencaIzExTeksta("ime fajla: exSDEE17 - Frachtbrief.pdf", "SDEE17"));
            Assert.IsTrue(UpisUBazu.ReferencaIzExTeksta("r8: exSDEE17", "SDEE17"));
            Assert.IsFalse(UpisUBazu.ReferencaIzExTeksta("r8: SDEE17", "SDEE17"), "posao SDEE17 nije „ex SDEE17“ (3.6.0: ex = prethodni voz)");
            Assert.IsFalse(UpisUBazu.ReferencaIzExTeksta("ime fajla: exSDEE170.pdf", "SDEE17"));
        }

        // ---------- A7: masa lista iz arhive v370c za zapise istorije bez mase ----------

        [TestMethod, TestCategory("V380")]
        public void A7_masa_iz_arhive_samo_uz_isti_broj_i_kola()
        {
            var t = Saobracaj.Agent.CimProvera.Citanje.PoznatiListovi.MaseArhive;
            Assert.IsTrue(t.Count >= 100, "pravila\\mase_listova.csv nije učitan: " + t.Count);
            var red = t[0];
            var kola = red.kola.Take(3).ToList();
            Assert.AreEqual(red.masa, Saobracaj.Agent.CimProvera.Citanje.PoznatiListovi.MasaIzArhive(red.broj, kola));
            Assert.IsNull(Saobracaj.Agent.CimProvera.Citanje.PoznatiListovi.MasaIzArhive(red.broj, new List<string> { kola[0] }), "jedna kola nisu dovoljna");
            Assert.IsNull(Saobracaj.Agent.CimProvera.Citanje.PoznatiListovi.MasaIzArhive(red.broj, new List<string> { kola[0], "999999999999" }), "tuđa kola");
            Assert.IsNull(Saobracaj.Agent.CimProvera.Citanje.PoznatiListovi.MasaIzArhive("1" + red.broj, kola), "drugi broj");
            var z = new Saobracaj.Agent.CimProvera.ZapisLista { Broj = red.broj, Masa = "", Kola = kola, Datum = DateTime.Now.AddDays(-2) };
            var p = new Saobracaj.Agent.CimProvera.Citanje.PoznatiListovi().DodajRanije(new[] { z }, DateTime.Now);
            Assert.AreEqual(1, p.Ranije.Count);
            Assert.AreEqual(red.masa, p.Ranije[0].masa);
        }

        // ---------- C4 (N11): „CZ → CZ“ ni u putanji „zemlja rečima u rubrici“ ----------

        [TestMethod, TestCategory("V380")]
        public void C4_N11_oblik_koji_je_vec_ISO_nije_nalaz()
        {
            Assert.IsTrue(Pravila.Provere.JeVecIso("CZ"));
            Assert.IsTrue(Pravila.Provere.JeVecIso(" cz. "));
            Assert.IsTrue(Pravila.Provere.JeVecIso("RS"));
            Assert.IsFalse(Pravila.Provere.JeVecIso("SRB"), "SRB nije ISO 3166 alfa-2 – upozorenje ostaje");
            Assert.IsFalse(Pravila.Provere.JeVecIso("Czech Republic"));
            Assert.IsFalse(Pravila.Provere.JeVecIso("Srbija"));
            Assert.IsFalse(Pravila.Provere.JeVecIso(""));
        }

        // ---------- B4 (M10, 4466): predčitanje API-ja samo za sken sa ≥ 3 različite r62 ----------

        private static Strana StranaLista(int broj, string r62, bool cim = true, IzvorTeksta izvor = IzvorTeksta.Ocr)
        {
            var s = new Strana { Broj = broj, Izvor = izvor };
            void Red(double y, params string[] t) { var x = 0.05; foreach (var w in t) { s.Reci.Add(new Rec { T = w, X0 = x, X1 = x + 0.06, Y0 = y, Y1 = y + 0.012, Pouzdanost = 0.9 }); x += 0.08; } }
            if (cim) Red(0.05, "CIM", "Frachtbrief", "Lettre"); else Red(0.05, "Rechnung", "Faktura", "Invoice");
            if (r62 != null) Red(0.90, r62.Split(' '));
            for (var i = 0; i < 6; i++) Red(0.15 + i * 0.1, "Absender", "Empfänger", "Bestimmungsbahnhof", "Wagen", "Masse");
            return s;
        }

        [TestMethod, TestCategory("V380")]
        public void A8_r62_od_030_samo_uz_invarijantu_RICS_drzavu_i_isto_drugo_citanje()
        {
            var d = Enumerable.Range(0, 10).Select(i => (char)('0' + i)).First(c => PosaoIzDokumenata.KontrolnaStanice("16509", c));
            var los = Enumerable.Range(0, 10).Select(i => (char)('0' + i)).First(c => !PosaoIzDokumenata.KontrolnaStanice("16509", c));
            var luhn = new HashSet<string> { "72", "80" };
            Func<string, bool> postoji = _ => true;
            Assert.AreEqual("RS", Saobracaj.Agent.CimProvera.Pravila.RicsKodovi.DrzavaPreduzeca("3212"), "preduslov: KP 3212 je RS u RICS 2021");
            var dobra = "72 16509-" + d + " 3212 17870-0";
            Assert.IsTrue(LokalniCitac.R62NiskaPrihvatljiva(dobra, luhn, postoji));
            Assert.IsFalse(LokalniCitac.R62NiskaPrihvatljiva("72 16509-" + los + " 3212 17870-0", luhn, postoji), "kontrolna cifra");
            Assert.IsFalse(LokalniCitac.R62NiskaPrihvatljiva("80 16509-" + d + " 3212 17870-0", luhn, postoji), "RICS 3212 (RS) ≠ država 80 (DE)");
            Assert.IsFalse(LokalniCitac.R62NiskaPrihvatljiva("72 16509-" + d + " 3212 17870-0", new HashSet<string>(), postoji), "bez kontrolne cifre nema provere");
            Assert.IsFalse(LokalniCitac.R62NiskaPrihvatljiva("72 16509 3212 17870", luhn, postoji), "stanica bez kontrolne cifre (5 cifara)");
            // drugo čitanje: iste cifre (razmaci i crtice se ne broje)
            Assert.IsTrue(LokalniCitac.IstaR62(dobra, "7216509" + d + "3212 178700"));
            Assert.IsFalse(LokalniCitac.IstaR62(dobra, "72 16509-" + d + " 3212 17876-0"));
            // nečitljivo i za čoveka: oba čitanja bez vrednosti od 0,30
            Assert.IsTrue(LokalniCitac.NecitljivoZaCoveka(new ApiRubrika { Vrednost = "72 1", Citat = "72 1", Pouzdanost = 0.1 }, null));
            Assert.IsFalse(LokalniCitac.NecitljivoZaCoveka(new ApiRubrika { Vrednost = "", Pouzdanost = 0 }, new ApiRubrika { Vrednost = dobra, Citat = dobra, Pouzdanost = 0.4 }));
        }

        [TestMethod, TestCategory("V381")]
        public void N65_dolazak_treceg_posla_posle_odlaska_para_je_kasniji_obrt_i_ne_blokira_par()
        {
            // 3496 (dolazak 007BARNIS26, 06.12.) + 3699 (odlazak 008NISBAR26, 07.12., 17/18 kola); ista 17 kola u 8652 (grupa 1, dolazak 20.12.)
            var kola = Enumerable.Range(0, 17).Select(i => "3384" + (10000000 + i).ToString()).ToList();
            var treci = new List<(int, List<string>)> { (8652, kola.ToList()) };
            var dol = new DateTime(2026, 12, 6); var odl = new DateTime(2026, 12, 7);
            // do 3.8.0: blokira („ista kola (17) su aktivna i u poslu 8652 (grupa 1)“)
            StringAssert.Contains(UpisUBazu.KolaAktivnaUDrugomPoslu(kola, 1, treci, dol, j => new DateTime(2026, 12, 20), new List<string>()), "8652");
            var nap = new List<string>();
            Assert.IsNull(UpisUBazu.KolaAktivnaUDrugomPoslu(kola, 1, treci, dol, j => new DateTime(2026, 12, 20), nap, odl), "dolazak 8652 (20.12.) posle odlaska 3699 (07.12.) – kasniji obrt");
            StringAssert.Contains(nap.Single(), "kasniji obrt");
            // zaštita ostaje: isti dan, dolazak trećeg pre odlaska para (isti obrt), nepoznat datum, grupa 2
            Assert.IsNotNull(UpisUBazu.KolaAktivnaUDrugomPoslu(kola, 1, treci, dol, j => odl, new List<string>(), odl));
            Assert.IsNotNull(UpisUBazu.KolaAktivnaUDrugomPoslu(kola, 1, treci, dol, j => new DateTime(2026, 12, 5), new List<string>(), odl));
            Assert.IsNotNull(UpisUBazu.KolaAktivnaUDrugomPoslu(kola, 1, treci, dol, j => null, new List<string>(), odl));
            Assert.IsNotNull(UpisUBazu.KolaAktivnaUDrugomPoslu(kola, 2, treci, null, j => new DateTime(2026, 12, 20), new List<string>(), odl));
            Assert.IsTrue(UpisUBazu.KasnijiObrt(1, new DateTime(2026, 12, 20), odl));
            Assert.IsFalse(UpisUBazu.KasnijiObrt(2, new DateTime(2026, 12, 20), odl));
            Assert.IsFalse(UpisUBazu.KasnijiObrt(1, null, odl));
        }

        [TestMethod, TestCategory("V380")]
        public void R_L649_puna_r62_prvog_primerka_ne_menja_se_nepotpunim_tekstom_primerka()
        {
            // arhiva v380c, voz 291 (Prigrevica, SCAN_20261210_113121502.pdf): isečak r62 potvrđen sa dva modela (0,75), str. 12 „Empfangsschein“ OCR „j 47 / 1“ (0,80)
            var prvi = new Saobracaj.Agent.CimProvera.Model.CimList { R62 = new Saobracaj.Agent.CimProvera.Model.Identifikacija { Status = Saobracaj.Agent.CimProvera.Model.StatusRubrike.Popunjeno, Tekst = "72 25502-6 3212 176700", Pouzdanost = 0.75 } };
            var drugi = new Saobracaj.Agent.CimProvera.Model.CimList { R62 = new Saobracaj.Agent.CimProvera.Model.Identifikacija { Status = Saobracaj.Agent.CimProvera.Model.StatusRubrike.Popunjeno, Tekst = "j 47\n1", Pouzdanost = 0.80 }, StranaLista = 12 };
            CollectionAssert.DoesNotContain(LokalniCitac.DopuniSaPrimerka(prvi, drugi), "62");
            Assert.AreEqual("72 25502-6 3212 176700", prvi.R62.Tekst);
            // puna r62 sa primerka i dalje dopunjuje nesigurnu punu r62 (3.3.5 B1)
            var p2 = new Saobracaj.Agent.CimProvera.Model.CimList { R62 = new Saobracaj.Agent.CimProvera.Model.Identifikacija { Status = Saobracaj.Agent.CimProvera.Model.StatusRubrike.Popunjeno, Tekst = "72 2550 3212 1767", Pouzdanost = 0.60 } };
            var d2 = new Saobracaj.Agent.CimProvera.Model.CimList { R62 = new Saobracaj.Agent.CimProvera.Model.Identifikacija { Status = Saobracaj.Agent.CimProvera.Model.StatusRubrike.Popunjeno, Tekst = "72 25502-6 3212 176700", Pouzdanost = 0.85 }, StranaLista = 12 };
            CollectionAssert.Contains(LokalniCitac.DopuniSaPrimerka(p2, d2), "62");
        }

        [TestMethod, TestCategory("V380")]
        public void A8_isecak_koji_sonnet_ne_procita_sigurno_cita_opus_i_bolji_se_prihvata()
        {
            // korisnik 22.12.: „za isečke koje ne možeš da pročitaš sa velikom sigurnošću koristeći sonnet, prebaci na opus pa uporedi rezultat i bolji prihvataj“
            var d = Enumerable.Range(0, 10).Select(i => (char)('0' + i)).First(c => PosaoIzDokumenata.KontrolnaStanice("16509", c));
            var luhn = new HashSet<string> { "72" };
            Func<string, bool> postoji = _ => true;
            var dobra = "72 16509-" + d + " 3212 17870-0";
            ApiRubrika R(string v, double p) => new ApiRubrika { Vrednost = v, Citat = v, Pouzdanost = p };
            // kada se poziva jači model
            Assert.IsTrue(LokalniCitac.TrebaJaciModel("7", null, luhn, postoji), "sonnet bez odgovora");
            Assert.IsTrue(LokalniCitac.TrebaJaciModel("7", R("Firma", 0.55), luhn, postoji), "ispod 0,70");
            Assert.IsFalse(LokalniCitac.TrebaJaciModel("7", R("Firma", 0.85), luhn, postoji), "siguran sonnet – opus se ne zove");
            Assert.IsTrue(LokalniCitac.TrebaJaciModel("62", R("72 16509 3212 17870", 0.90), luhn, postoji), "r62 bez kontrolne cifre ne prolazi invarijantu");
            Assert.IsFalse(LokalniCitac.TrebaJaciModel("62", R(dobra, 0.90), luhn, postoji));
            // izbor: r62 – iste cifre oba modela = potvrda (najmanje 0,70)
            var (iz, opis) = LokalniCitac.BoljiIsecak("62", R(dobra, 0.40), R("7216509" + d + "3212178700", 0.45), luhn, postoji);
            Assert.IsNotNull(iz); Assert.IsTrue(iz.Pouzdanost >= LokalniCitac.PragApiPrioritetne, opis); StringAssert.Contains(opis, "potvrda");
            // r62 – samo opus prolazi invarijantu (3617: sonnet bez kontrolnih cifara)
            (iz, opis) = LokalniCitac.BoljiIsecak("62", R("72 16509 3212 17870", 0.30), R(dobra, 0.40), luhn, postoji);
            Assert.AreEqual(dobra, iz.Vrednost, opis); Assert.AreEqual(0.40, iz.Pouzdanost, 1e-9, "bez potvrde pouzdanost ostaje – ispod 0,70 ide pravilo drugog čitanja");
            // r62 – opus pogrešna stanica (3566 „16305“), sonnet prolazi invarijantu → sonnet i kada opus ima veću pouzdanost
            var losaSt = "72 16305-" + Enumerable.Range(0, 10).Select(i => (char)('0' + i)).First(c => !PosaoIzDokumenata.KontrolnaStanice("16305", c)) + " 3212 17870-0";
            (iz, opis) = LokalniCitac.BoljiIsecak("62", R(dobra, 0.35), R(losaSt, 0.45), luhn, postoji);
            Assert.AreEqual(dobra, iz.Vrednost, opis);
            // R-L648 (arhiva v380c, voz 284): deo r62 sa većom pouzdanošću opusa ne zamenjuje osnovno čitanje (lažna GREŠKA R62-OBLIK)
            (iz, opis) = LokalniCitac.BoljiIsecak("62", R("175500", 0.50), R("175500", 0.85), luhn, postoji);
            Assert.AreEqual(0.50, iz.Pouzdanost, 1e-9, opis); StringAssert.Contains(opis, "ostaje osnovni");
            // voz 297: različite cifre, nijedna puna r62 – ostaje sonnet (0,40), opus 0,60 ne odlučuje
            (iz, opis) = LokalniCitac.BoljiIsecak("62", R("72 22791 3212 181500", 0.40), R("72 22591 3212 181500", 0.60), luhn, postoji);
            Assert.AreEqual("72 22791 3212 181500", iz.Vrednost, opis);
            // ostale rubrike – veća pouzdanost, dokaz
            (iz, _) = LokalniCitac.BoljiIsecak("7", R("Firma A", 0.50), R("Firma AB", 0.80), luhn, postoji);
            Assert.AreEqual("Firma AB", iz.Vrednost);
            (iz, _) = LokalniCitac.BoljiIsecak("7", R("Firma A", 0.60), R("Firma AB", 0.55), luhn, postoji);
            Assert.AreEqual("Firma A", iz.Vrednost, "jednaka ili manja pouzdanost opusa – ostaje sonnet");
            (iz, _) = LokalniCitac.BoljiIsecak("7", R("Firma A", 0.60), new ApiRubrika { Vrednost = "Firma B", Pouzdanost = 0.9 }, luhn, postoji);
            Assert.AreEqual("Firma A", iz.Vrednost, "opus bez citata nije dokaz");
            (iz, opis) = LokalniCitac.BoljiIsecak("7", null, null, luhn, postoji);
            Assert.IsNull(iz); Assert.IsNull(opis);
        }

        [TestMethod, TestCategory("V380")]
        public void A6_tarifna_oznaka_iz_API_ja_samo_uz_citat_pouzdanost_i_poglavlje()
        {
            CollectionAssert.AreEqual(new[] { "262190" }, LokalniCitac.TarifeIzApija(new ApiRubrika { Vrednost = "2621 90 00", Citat = "2621 90 00", Pouzdanost = 0.9 }).ToArray());
            CollectionAssert.AreEqual(new[] { "262190", "720410" }, LokalniCitac.TarifeIzApija(new ApiRubrika { Vrednost = "2621900000\n7204 10", Citat = "=", Pouzdanost = 0.8 }).ToArray());
            Assert.AreEqual(0, LokalniCitac.TarifeIzApija(new ApiRubrika { Vrednost = "2621 90 00", Citat = "", Pouzdanost = 0.9 }).Count, "bez citata nema dokaza");
            Assert.AreEqual(0, LokalniCitac.TarifeIzApija(new ApiRubrika { Vrednost = "2621 90 00", Citat = "2621 90 00", Pouzdanost = 0.5 }).Count, "ispod 0,70");
            Assert.AreEqual(0, LokalniCitac.TarifeIzApija(new ApiRubrika { Vrednost = "9912 34", Citat = "9912 34", Pouzdanost = 0.9 }).Count, "poglavlje 99 nije HS");
            StringAssert.Contains(CitanjeApi.SistemTarifa, "\"r33\"");
        }

        [TestMethod, TestCategory("V380")]
        public void B3_N42_nit_iz_zaglavlja_reda_istorije_Mail()
        {
            var t = new DateTime(2026, 12, 16, 13, 20, 0);
            Assert.AreEqual(UpisUBazu.NaslovNiti("Aviso next Surcin Train (SURC017)"),
                UpisUBazu.NitIzZaglavlja("16.12.2026 11:33 krzysztof.galbierz@railsea.pl: Aviso next Surcin Train (SURC017)", t));
            Assert.AreEqual(UpisUBazu.NaslovNiti("Re: Aviso next Surcin Train (SURC017)"), UpisUBazu.NitIzZaglavlja("16.12.2026 11:33 a@b.pl: Aviso next Surcin Train (SURC017)", t), "RE: se ne broji");
            Assert.IsNull(UpisUBazu.NitIzZaglavlja("16.11.2026 11:33 a@b.pl: Aviso next Surcin Train (SURC017)", t), "van 14 dana");
            Assert.IsNull(UpisUBazu.NitIzZaglavlja("bez zaglavlja", t));
        }

        [TestMethod, TestCategory("V380")]
        public void A11_M5_raniji_posao_sa_svojim_odlaskom_je_zatvoren_obrt()
        {
            // 2607/8858: teretnica odlaska 2607 upisana (Kreirano) pre teretnice dolaska – obrt 2607 je ipak zatvoren
            var d = new DateTime(2026, 12, 1, 12, 0, 0);
            var st = new List<Merenje.Stavka>();
            void K(int job, int ter, int g, DateTime dt, params string[] kola) { foreach (var k in kola) st.Add(new Merenje.Stavka { JobId = job, Teretnica = ter, Grupa = g, Kola = k, Datum = dt }); }
            K(2607, 2427, 2, d, "A", "B", "C");
            K(2607, 3075, 1, d.AddHours(11), "A", "B", "C");
            K(8858, 8905, 1, d.AddDays(10), "A", "B", "C", "D");   // v3.8.3 (B7): od 14 dana razmaka par je drugi obrt i bez odlaska – zato 10 dana
            Assert.AreEqual(0, Merenje.ParoviIstogObrta(st, 1).Count);
            // bez odlaska ranijeg posla – isti obrt ostaje (duplikat dolaska)
            st.RemoveAll(s => s.Teretnica == 2427);
            Assert.AreEqual(1, Merenje.ParoviIstogObrta(st, 1).Count);
            // dva odlaska: kasniji posao ima svoj dolazak sa tim kolima – razdvojeni
            st.Clear();
            K(1, 10, 2, d, "A", "B");
            K(2, 20, 2, d.AddDays(10), "A", "B");
            K(2, 21, 1, d.AddDays(-1), "A", "B");   // dolazak upisan sa ranijim datumom (bez dokumenta)
            Assert.AreEqual(0, Merenje.ParoviIstogObrta(st, 1).Count);
        }

        [TestMethod, TestCategory("V380")]
        public void B4_predcitanje_samo_za_tri_razlicita_lista_bez_primeraka()
        {
            var sken = new List<Strana>
            {
                StranaLista(1, "75 08542-3 0075 00368-4"), StranaLista(2, "75 08542-3 0075 00369-2"),
                StranaLista(3, "75 08542-3 0075 00369-2"),   // primerak str. 2 – ne šalje se
                StranaLista(4, "75 08542-3 0075 00370-0"), StranaLista(5, null), StranaLista(6, "75 08542-3 0075 00371-8", cim: false),
            };
            CollectionAssert.AreEqual(new[] { 1, 2, 4 }, LokalniCitac.StraneZaPredcitanje(sken).ToArray());
            // list + primerci istog lista (uobičajen sken) – bez predčitanja, ponašanje kao ranije
            Assert.AreEqual(0, LokalniCitac.StraneZaPredcitanje(new[] { StranaLista(1, "72 16513-4 3212 12345-6"), StranaLista(2, "72 16513-4 3212 12345-6"), StranaLista(3, "72 16513-4 3212 12345-6") }).Count);
            // TCDD obrazac (4466): r62 nije u jednom redu – list se razlikuje po broju kola (ispravna UIC kontrolna cifra); primerak istih kola se ne šalje
            Assert.IsTrue(Baza.BrojKolaUic.KontrolnaIspravna("317553797281") && Baza.BrojKolaUic.KontrolnaIspravna("317553796747") && Baza.BrojKolaUic.KontrolnaIspravna("317535477705"), "preduslov: brojevi kola iz 4466");
            var tcdd = new[] { StranaLista(1, "31753547770-5"), StranaLista(2, "31755379728-1"), StranaLista(3, "31755379728-1"), StranaLista(4, "31755379674-7"), StranaLista(5, "12345678901-2") };
            CollectionAssert.AreEqual(new[] { 1, 2, 4 }, LokalniCitac.StraneZaPredcitanje(tcdd).ToArray());
            // v3.8.1 (N64, 4466 str. 1, 8, 11, 16): bez primeraka u skenu idu i strane lista bez čitljivog ključa; uz primerak (gore, str. 5) ne idu
            var bezPrim = new[] { StranaLista(1, null), StranaLista(2, "31753547770-5"), StranaLista(3, "31755379728-1"), StranaLista(4, "31755379674-7") };
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, LokalniCitac.StraneZaPredcitanje(bezPrim).ToArray());
            // tekstualne strane (nisu sken) se ne predčitavaju
            Assert.AreEqual(0, LokalniCitac.StraneZaPredcitanje(new[] { StranaLista(1, "75 08542-3 0075 00368-4", izvor: IzvorTeksta.Tekst), StranaLista(2, "75 08542-3 0075 00369-2", izvor: IzvorTeksta.Tekst), StranaLista(3, "75 08542-3 0075 00370-0", izvor: IzvorTeksta.Tekst) }).Count);
        }

        // ---------- C1: tabela pravila kao podatak ----------

        [TestMethod, TestCategory("V380")]
        public void C1_tabela_pravila_odgovara_JSON_u_odlukama_i_skupovima_iz_3_7_0()
        {
            var t = Pravila.TabelaPravila.Redovi;
            var json = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pravila", "cim_validation_rules.json")));
            var izJsona = json.Descendants().OfType<Newtonsoft.Json.Linq.JObject>()
                .Where(o => o["id"] != null && (o["severity"] != null || o["field"] != null || o["message"] != null)).ToList();
            Assert.AreEqual(izJsona.Count, t.Count, "svako pravilo iz JSON-a ima red u tabeli");
            foreach (var o in izJsona)
            {
                var id = (string)o["id"];
                Assert.IsTrue(t.ContainsKey(id), id);
                Assert.AreEqual((string)o["severity"] ?? "-", t[id].Tezina, "težina " + id);
                if ((bool?)o["samo_interno"] == true) Assert.AreEqual("interno", t[id].Primalac, "samo_interno " + id);
            }
            // svako implementirano pravilo sa težinom je u tabeli
            foreach (var id in Pravila.Provere.Sve.Keys.Where(k => izJsona.Any(o => (string)o["id"] == k && o["severity"] != null)))
                Assert.IsTrue(t.ContainsKey(id), "implementirano pravilo " + id);
            // odluke korisnika (CLAUDE.md, ODLUKE): KP kao platilac = GREŠKA pošiljaocu; KP7-INFO samo INTERNO; R62 uvek GREŠKA; pre overe upozorenja
            Assert.AreEqual("error", t["KP7-PLATILAC"].Tezina); Assert.AreEqual("posiljalac", t["KP7-PLATILAC"].Primalac);
            Assert.AreEqual("error", t["KP7-NIJE-PLATILAC"].Tezina); Assert.AreEqual("posiljalac", t["KP7-NIJE-PLATILAC"].Primalac);
            Assert.AreEqual("interno", t["KP7-INFO"].Primalac);
            Assert.AreEqual("greska", t["R62"].PreOvere);
            foreach (var id in new[] { "R16", "R29", "X26", "KP7", "KP3", "KP57" }) Assert.AreEqual("upozorenje", t[id].PreOvere, "pre overe " + id);
            foreach (var id in new[] { "R49", "R50", "REC8" }) Assert.AreEqual("interno", t[id].Primalac, id);
            Assert.IsTrue(t.Values.Where(r => r.Tezina != "-").All(r => r.KpList == "interno"), "KP list: izveštaj uvek INTERNO");
            // skupovi iz koda (do 3.7.0) = skupovi iz tabele
            CollectionAssert.AreEquivalent(new[] { "R49", "R50" }, Pravila.Provere.SamoKp.ToArray());
            CollectionAssert.AreEquivalent(new[] { "KP57", "R58A", "R62", "R62-OBLIK", "KP2" }, Pravila.Provere.UvekVazi.ToArray());
            CollectionAssert.AreEquivalent(new[] { "R30", "KP7-PLATILAC", "KP3", "KP57", "KP7" }, Pravila.Provere.ZavisiOdVrste.ToArray());
            CollectionAssert.AreEquivalent(new[] { "KP7-PLATILAC", "KP7-NEJASNO", "KP3", "KP7" }, Pravila.Provere.SamoCim.ToArray());
        }

        // ---------- C2: jedna odluka o izveštaju ----------

        private static Pravila.RezultatProvere Rez(params Pravila.Nalaz[] nalazi)
        {
            var r = new Pravila.RezultatProvere();
            r.Listovi.Add(new Pravila.RezultatLista { Oznaka = "CIM.pdf", Nalazi = nalazi.ToList() });
            return r;
        }

        [TestMethod, TestCategory("V380")]
        public void C2_odluka_redom_bez_lista_nije_KP_isti_list_ponuda_interni_posiljaocu()
        {
            var V = typeof(Izvestaj.VrstaIzvestaja);
            var bez = new Pravila.RezultatProvere();
            Assert.AreEqual(Izvestaj.VrstaIzvestaja.BezOdgovoraNeprocitano, Izvestaj.Odluci(bez, null, true, false, false, true, Rezim.Test, false).Vrsta);
            Assert.AreEqual("NeprocitanoRucnaProvera", Izvestaj.Odluci(bez, null, true, true, false, true, Rezim.Test, false).Status);
            Assert.AreEqual("NemaCim", Izvestaj.Odluci(bez, null, false, true, false, true, Rezim.Test, false).Status);

            var nijeKp = Rez(N("R16", "16", Pravila.Tezina.Greska, "x", "y")); nijeKp.Listovi[0].NijeKp = true;
            Assert.AreEqual(Izvestaj.VrstaIzvestaja.BezOdgovoraNijeKp, Izvestaj.Odluci(nijeKp, null, false, true, true, true, Rezim.Test, false).Vrsta, "nije KP ispred istog lista");

            var greska = Rez(N("R16", "16", Pravila.Tezina.Greska, "x", "y"));
            Assert.AreEqual(Izvestaj.VrstaIzvestaja.BezOdgovoraIstiList, Izvestaj.Odluci(greska, null, false, true, true, true, Rezim.Test, false).Vrsta);
            var o = Izvestaj.Odluci(greska, null, false, true, false, true, Rezim.Test, false);
            Assert.AreEqual(Izvestaj.VrstaIzvestaja.Posiljaocu, o.Vrsta);
            Assert.AreEqual("Greske", o.Status);

            // samo napomene → interni (bez grešaka)
            var nap = Rez(N("R29", "29", Pravila.Tezina.Upozorenje, "x", "y"));
            var oi = Izvestaj.Odluci(nap, null, false, true, false, true, Rezim.Test, false);
            Assert.AreEqual(Izvestaj.VrstaIzvestaja.Interni, oi.Vrsta);
            Assert.AreEqual(Izvestaj.RazlogBezGresaka, oi.RazlogInternog);

            // ponuda nije proverena – i kada je red spojen sa drugim redom istog pravila (C3)
            var pon = N("KP7-INFO", "7", Pravila.Tezina.Info, "", "Platilac za deonicu kroz Srbiju: 8926.", interno: true);
            var baza = N("KP7-INFO", "7", Pravila.Tezina.Upozorenje, "", "Ponuda 8926 nije proverena – baza nedostupna.", interno: true); baza.Kljuc = "ponuda-baza";
            var rp = Rez(N("R16", "16", Pravila.Tezina.Greska, "x", "y"), pon, baza);
            Pravila.Motor.Dedupliciraj(rp);
            Assert.AreEqual(2, rp.Listovi[0].Nalazi.Count);
            Assert.AreEqual(Izvestaj.VrstaIzvestaja.PonoviKasnije, Izvestaj.Odluci(rp, null, false, true, false, true, Rezim.Test, false).Vrsta);
            Assert.AreNotEqual(Izvestaj.VrstaIzvestaja.PonoviKasnije, Izvestaj.Odluci(rp, null, false, true, false, false, Rezim.Test, false).Vrsta, "poslednji pokušaj");

            // Live: interni nalazi ne idu pošiljaocu – posebna interna kopija
            var live = Izvestaj.Odluci(rp, null, false, true, false, false, Rezim.Live, false);
            Assert.AreEqual(Izvestaj.VrstaIzvestaja.Posiljaocu, live.Vrsta);
            Assert.IsTrue(live.PosebnaInternaKopija);
            Assert.IsFalse(live.ZaMail.ImaInternih);
            Assert.IsNotNull(V);
        }

        [TestMethod, TestCategory("V380")]
        public void C3_isti_tekst_drugog_dokumenta_se_ne_ponavlja()
        {
            // UID 66: X19 „(CIM + CIT 1) (CIM + CIT 2)“ i „(CIM + CIT 2)“
            var u = "Na spisku kola nije upisana identifikacija pošiljke (r62).";
            var r = Pravila.Motor.Dedupliciraj(new List<Pravila.Nalaz>
            {
                N("X19", "62", Pravila.Tezina.Upozorenje, u, "(CIT 1.pdf) (CIT 2.pdf)"),
                N("X19", "62", Pravila.Tezina.Upozorenje, u, "(CIT 2.pdf)"),
            });
            Assert.AreEqual(1, r.Count);
            Assert.AreEqual(u + " (CIT 1.pdf) (CIT 2.pdf)", r[0].Tekst);
        }
    }
}
