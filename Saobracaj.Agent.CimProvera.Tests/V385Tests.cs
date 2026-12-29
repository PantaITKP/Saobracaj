using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Prilozi;
using Saobracaj.Common;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.8.5: RID iz zahteva za OM (A1–A3), spisak RID brojeva (A4), jedan voz = jedan posao (B1–B9), raspored RID/OM u najavi (APP).</summary>
    [TestClass, TestCategory("V385")]
    public class V385Tests
    {
        private static KolaOm K(string broj, string rid) => new KolaOm { Broj = broj, Rid = rid };
        private static HashSet<string> S(params string[] kola) => new HashSet<string>(kola.Select(x => x.Substring(0, 11)));

        // ---------------------------------------------------------------- A1 – A3

        [TestMethod]
        public void A1_UN_zahteva_se_poredi_sa_listom_istih_kola()   // UID 5742/5747 UN 1007, CIM UID 5723 UN 1077
        {
            var a = V384Tests.Kolo(1); var b = V384Tests.Kolo(2);
            var r = OmZahtev.Razlike(new[] { K(a, "23/1007"), K(b, "23/1077") }, new[] { (S(a, b), "23/1077") });
            Assert.AreEqual(1, r.Count); Assert.AreEqual("23/1007", r[0].zahtev); Assert.AreEqual("23/1077", r[0].list); Assert.IsTrue(r[0].nepostojeci, "UN 1007 ne postoji u spisku RID");
            var p = OmZahtev.Poruka("4829.xlsx", "42704", "4829/26", 8868, 2, r, 2);
            StringAssert.StartsWith(p, "HITNO"); StringAssert.Contains(p, "23/1007"); StringAssert.Contains(p, "23/1077"); StringAssert.Contains(p, BrojKolaUic.ZaTeretnicu(a));
            Assert.AreEqual(0, OmZahtev.Razlike(new[] { K(a, "23/1077") }, new[] { (S(a), "23/1077") }).Count);
            Assert.AreEqual(0, OmZahtev.Razlike(new[] { K(a, "23/1077") }, new (HashSet<string>, string)[0]).Count, "lista još nema – bez razlike");
            Assert.AreEqual(1, OmZahtev.Razlike(new[] { K(a, "23/1007") }, new (HashSet<string>, string)[0]).Count, "UN kog nema u spisku RID – odmah");
            Assert.AreEqual(1, OmZahtev.Razlike(new[] { K(a, "33/1077") }, new[] { (S(a), "23/1077") }).Count, "drugi Kemler");
            Assert.IsNull(OmZahtev.Poruka("x", "", "", 0, 0, OmZahtev.Razlike(new KolaOm[0], new (HashSet<string>, string)[0]), 0));
        }

        [TestMethod]
        public void A1_HITNO_je_prvo()
        {
            var l = ObradaPoruke.HitnoPrvo(new[] { "a", "HITNO – RID", "b" }).ToList();
            CollectionAssert.AreEqual(new[] { "HITNO – RID", "a", "b" }, l);
            Assert.IsTrue(UnBrojevi.Postoji("1077")); Assert.IsTrue(UnBrojevi.Postoji("1965")); Assert.IsTrue(UnBrojevi.Postoji("2031")); Assert.IsFalse(UnBrojevi.Postoji("1007"));
        }

        [TestMethod]
        public void A2_OM_broj_dobija_godinu_iz_datuma_davanja()
        {
            var d = new DateTime(2026, 12, 29);
            Assert.AreEqual("4829/26", ObrazacOmCitac.OblikOm("4829", d)); Assert.AreEqual("4829/26", ObrazacOmCitac.OblikOm("ОМ 4829/2026", null)); Assert.AreEqual("4829/26", ObrazacOmCitac.OblikOm("4829/26", null));
            Assert.AreEqual("", ObrazacOmCitac.OblikOm("ОМ       /2026", d)); Assert.AreEqual("", ObrazacOmCitac.OblikOm("", d));
        }

        [TestMethod]
        public void A3_smer_zahteva_tranzita()   // UID 5726, posao 3698 Subotica gr. (329) → Preševo gr. (274)
        {
            Assert.AreEqual(2, UpisUBazu.GrupaOmTranzit(274, 329, 329, 274)); Assert.AreEqual(1, UpisUBazu.GrupaOmTranzit(329, 274, 329, 274));
            Assert.AreEqual(0, UpisUBazu.GrupaOmTranzit(null, 329, 329, 274)); Assert.AreEqual(0, UpisUBazu.GrupaOmTranzit(100, 200, 329, 274));
        }

        // ---------------------------------------------------------------- A4

        [TestMethod]
        public void A4_svi_razliciti_RID_brojevi()
        {
            Assert.AreEqual("85/2031", RidSpisak.Spoji("85/2031")); Assert.AreEqual("23/1077;23/1965", RidSpisak.Spoji("23/1077", "23/1965", "23/1077"));
            Assert.AreEqual("80/1824;80/1789;85/2031;80/1791", RidSpisak.Spoji("80/1824, 80/1789", "85/2031;80/1791", "UN 1824"));
            Assert.IsNull(RidSpisak.Spoji("", null)); Assert.AreEqual("X886/1831", RidSpisak.Spoji(" x886 / 1831 "));
            Assert.IsTrue(RidSpisak.Isti("23/1077, 23/1965", "23/1965;23/1077"), "stari zapis sa zarezom je isti spisak");
            Assert.IsFalse(RidSpisak.Isti("1824 (+1)", "UN 1824")); Assert.IsFalse(RidSpisak.Isti("23/1077", "23/1077;23/1965")); Assert.IsTrue(RidSpisak.Isti(null, ""));
            CollectionAssert.AreEqual(new[] { "23/1965" }, RidSpisak.Nedostaju("23/1077", "23/1077;23/1965"));
        }

        [TestMethod]
        public void A4_broj_se_nikad_ne_sece()
        {
            var dug = string.Join(";", Enumerable.Range(0, 9).Select(i => "80/" + (1700 + i)));   // 9 × 7 + 8 = 71
            var t = RidSpisak.Stane(dug, 50, out var visak);
            Assert.IsTrue(t.Length <= 50); Assert.AreEqual(9, RidSpisak.Razdvoji(t).Count + visak.Count); Assert.IsTrue(RidSpisak.Razdvoji(t).All(x => x.Length == 7));
        }

        [TestMethod]
        public void A4_kola_dobijaju_samo_svoj_RID()
        {
            var z1 = new ZapisTl { Rid = "23/1077", Kola = new List<string> { "338078139346" } }; var z2 = new ZapisTl { Rid = "23/1965;23/1978", Kola = new List<string> { "338078183997" } };
            var r = UpisUBazu.RidPoKolima(new[] { z1, z2 });
            Assert.AreEqual(1, r.Count); Assert.AreEqual("23/1077", r[0].rid);
            Assert.IsNull(UpisUBazu.RidCeleGrupe(new[] { z1, z2 }, "23/1077;23/1965"), "spisak brojeva ne ide na jedna kola");
        }

        // ---------------------------------------------------------------- B

        [TestMethod]
        public void B1_ispravan_broj_druge_serije_ostaje()   // 10576: 33 80 … uz kola 31/37
        {
            var s = new SpisakKola(); for (int i = 0; i < 20; i++) s.Kola.Add(new KolaNaSpisku { Broj = V384Tests.Kolo(i, "3780781") });
            s.Kola.Add(new KolaNaSpisku { Broj = V384Tests.Kolo(133, "3351781") });
            Assert.AreEqual(0, UpisUBazu.KolaVanSerije(s).Count);
            s.Kola.Add(new KolaNaSpisku { Broj = "103373000001" });
            Assert.AreEqual(1, UpisUBazu.KolaVanSerije(s).Count, "nije broj teretnih kola");
        }

        [TestMethod]
        public void B2_isto_mesto_i_ista_oznaka()   // 8868 Pančevo varoš 405, 10576 Pančevo glavna 247
        {
            var o = UpisUBazu.ZajednickaOznaka(new[] { "SDEE17" }, new[] { "exSDEE17 - Frachtbrief.pdf" }, new[] { "KP 42/26" }, new[] { "Documentation SDEE17.pdf" });
            Assert.AreEqual("SDEE17", o); Assert.AreEqual(o, UpisUBazu.IstoMestoIOznaka(405, 247, 1.0, o));
            Assert.IsNull(UpisUBazu.IstoMestoIOznaka(405, 247, 0.7, o)); Assert.IsNull(UpisUBazu.IstoMestoIOznaka(405, 247, 1.0, null)); Assert.IsNull(UpisUBazu.IstoMestoIOznaka(405, 329, 1.0, o));
            Assert.IsNull(UpisUBazu.ZajednickaOznaka(new[] { "KP 42/26" }, null, new[] { "KP 42/26" }, null), "broj ugovora nije oznaka voza");
        }

        [TestMethod]
        public void B5_isti_voz_do_granice_je_isti_posao()   // 10193 / 10513 / 10963, voz 56579 027
        {
            Assert.IsTrue(UpisUBazu.IstiVoz("56579 027", "56579027")); Assert.IsFalse(UpisUBazu.IstiVoz("56579 027", "56579 028")); Assert.IsTrue(UpisUBazu.IstiVoz("279F", "279"));
            Assert.AreNotEqual("26123456", UpisUBazu.VozIzReference("26123456"), "8 cifara bez razmaka nije uvek broj voza"); Assert.IsTrue(UpisUBazu.IstiVozDoGranice("56579 027", "", "56579027")); Assert.IsFalse(UpisUBazu.IstiVozDoGranice("56579 027", "", "56579028")); Assert.AreEqual("56579 027", UpisUBazu.VozIzReference("56579 027"));
            var o = new UpisUBazu.OdlukaNajave { Grupa = 1, Vrsta = "NEPOTPUN", Otpravna = 1350, Stanica1 = 94 }; var s = new StavkaNajave { Voz = "56579 027", SamoDoGranice = true };
            var d = new DateTime(2026, 12, 29);
            UpisUBazu.KandidatNajave Ka(int dan, DateTime? stigao = null) => new UpisUBazu.KandidatNajave { Id = 10193, IzNajave = true, Referenca = "56579027", Otpravna = 1350, Datum = d.AddDays(dan), Stigao = stigao };
            int? P(UpisUBazu.KandidatNajave k, DateTime dt) => UpisUBazu.IzaberiPosaoNajave(o, s, dt, new[] { k }, x => x).id;
            Assert.AreEqual(10193, P(Ka(0), d)); Assert.AreEqual(10193, P(Ka(-6), d), "6 dana"); Assert.IsNull(P(Ka(-7), d), "isti dan sledeće nedelje"); Assert.IsNull(P(Ka(-8), d), "8 dana – nov voz");
            Assert.AreEqual(10193, P(Ka(0, d.AddHours(15)), d), "najava za dan dolaska"); Assert.IsNull(P(Ka(0, d.AddHours(15)), d.AddDays(5)), "voz je stigao – kasniji dan je nov voz");
            var blizi = Ka(-2); blizi.Id = 10200; Assert.AreEqual(10200, UpisUBazu.IzaberiPosaoNajave(o, s, d, new[] { Ka(-5), blizi }, x => x).id, "najbliži datum");
        }

        [TestMethod]
        public void B6_ista_cela_r62_je_isti_list()   // 8752 / 10964
        {
            Assert.AreEqual(true, UpisUBazu.IstaR62Zapisa("r62:72-165167-3212-181900", "r62:72-165167-3212-181900", ""));
            Assert.AreEqual(false, UpisUBazu.IstaR62Zapisa("r62:72-165167-3212-181900", "r62:72-165168-3212-181900", ""));
            Assert.AreEqual(true, UpisUBazu.IstaR62Zapisa("r62:72-165167-3212-181900", "ref:SDEE17||405", "181900")); Assert.IsNull(UpisUBazu.IstaR62Zapisa("ref:SDEE17||405", "r62:72-165167-3212-181900", ""));
            var z = new ZapisTl { Bruto = 1717.5 }; var d = new DateTime(2026, 12, 29);
            Assert.IsTrue(UpisUBazu.ListBezDatumaIstiObrt(new[] { z }, new ZapisTl { Bruto = 1717.5 }, d.AddDays(-9), null, d, 2)); Assert.IsFalse(UpisUBazu.ListBezDatumaIstiObrt(new[] { z }, new ZapisTl { Bruto = 1650 }, d.AddDays(-9), null, d, 2));
            Assert.IsFalse(UpisUBazu.ListBezDatumaIstiObrt(new[] { z }, z, d.AddDays(-20), null, d, 2));
            ZapisTl K(params string[] kola) => new ZapisTl { Kola = kola.ToList() };
            Assert.IsFalse(UpisUBazu.ListBezDatumaIstiObrt(new[] { K("335593050693", "335593051824") }, K("378478184401", "378478184427"), d.AddDays(-7), null, d, 2), "druga kola");
            Assert.IsTrue(UpisUBazu.ListBezDatumaIstiObrt(new[] { K("335593050693", "335593051824") }, K("335593050693", "335593051824"), d.AddDays(-7), null, d, 2));
        }

        [TestMethod]
        public void B7_uputna_nije_iz_prevoznog_puta()   // 10965 / 8862
        {
            Assert.IsTrue(PosaoIzDokumenata.TekstJePrevozniPut("13.1 via Šid gr. KP 3212 - HŽ 2178 - SŽ 2179")); Assert.IsFalse(PosaoIzDokumenata.TekstJePrevozniPut("Poggio Rusco")); Assert.IsFalse(PosaoIzDokumenata.TekstJePrevozniPut("Via Roma 5"));
            Assert.IsTrue(UpisUBazu.NesigurnaStanicaIstogVoza(new[] { 70 }, 1.0, true)); Assert.IsFalse(UpisUBazu.NesigurnaStanicaIstogVoza(new[] { 95 }, 1.0, true));
            Assert.IsFalse(UpisUBazu.NesigurnaStanicaIstogVoza(new[] { 70 }, 0.5, true)); Assert.IsFalse(UpisUBazu.NesigurnaStanicaIstogVoza(new[] { 70 }, 1.0, false)); Assert.IsFalse(UpisUBazu.NesigurnaStanicaIstogVoza(new[] { 70, 70 }, 1.0, true));
        }

        [TestMethod]
        public void B8_slika_iz_potpisa_ne_vezuje_mail()   // UID 5895, 5896, 5898
        {
            Assert.IsTrue(LokalniCitac.SlikaNijeVeza("OSTALO", "image006.jpg", 1)); Assert.IsTrue(LokalniCitac.SlikaNijeVeza("OSTALO", "Image.jpeg", 4)); Assert.IsTrue(LokalniCitac.SlikaNijeVeza("OSTALO", "logo firme.png", 2));
            Assert.IsFalse(LokalniCitac.SlikaNijeVeza("OSTALO", "vagon 1.jpg", 1)); Assert.IsFalse(LokalniCitac.SlikaNijeVeza("CIM", "image001.jpg", 3)); Assert.IsFalse(LokalniCitac.SlikaNijeVeza("OSTALO", "faktura.pdf", 5));
        }

        [TestMethod]
        public void B9_broj_kola_uz_oznaku_P()   // 10966, r21
        {
            foreach (var t in new[] { "22\"P\" Leere kesselwagen retour nach dem Lastlauf", "22 \"P\" empty wagons return after unloading" })
                Assert.AreEqual(22, Math.Max(Provere.BrojKolaUTekstu(t), PosaoIzDokumenata.BrojKolaIzOpisa(t)), t);
        }

        [TestMethod]
        public void B9_Wagenliste_fur_Guterzuge()   // UID 5817 „RailitWagenlisteDE.pdf“
        {
            var t = "Wagenliste für Güterzüge\nFür Zug 51836 am 21.12.2026\n   1 33-55-9305 069-3  B 4 144 0 25                    25 K   Uacs 5/301-70          Köln-Godorf Hafen\n"
                  + "   8 83-56-9322 548-3  B 4 144 0 26                    25 LL H Uacs 5/301-70         Köln\n20 33-55-9305 182-4    B 4 140 0 25                    23 LL (H) Uacs 5/301-70\n3 33-55-9305 069-4 B 4 144 0 25 25 K Uacs\n";
            var k = LokalniCitac.WagenlisteGuterzug(t);
            Assert.AreEqual(3, k.Count, "neispravna kontrolna cifra se ne uzima"); CollectionAssert.AreEqual(new[] { 1, 8, 20 }, k.Select(x => x.Rb).ToArray(), "RB sa obrasca – praznina znači nepotpun spisak");
            Assert.AreEqual("335593050693", k[0].Broj); Assert.AreEqual(4, k[0].Osovine); Assert.AreEqual(14.4, k[0].DuzinaM); Assert.AreEqual(25000, k[0].TaraKg); Assert.AreEqual(0, k[0].NetoKg); Assert.IsTrue(k[0].Prazna);
            Assert.AreEqual("Uacs", k[0].Serija); Assert.AreEqual(26000, k[1].TaraKg); Assert.AreEqual(14.0, k[2].DuzinaM);
            Assert.AreEqual(0, LokalniCitac.WagenlisteGuterzug(t.Replace("Wagenliste", "Liste")).Count);
        }

        [TestMethod]
        public void PR4_poslu_u_najavi_se_Stanica2_ne_menja()   // pregled koda, B2: Pančevo varoš 405 / Pančevo glavna 247
        {
            Dictionary<string, object> K(object naj) => new Dictionary<string, object> { ["ID"] = 1, ["Stanica2ID"] = 405, ["NajavaID1"] = naj, ["NajavaID2"] = DBNull.Value, ["UputnaID"] = 405 };
            var d = new Dictionary<string, object> { ["ID"] = 2, ["Stanica2ID"] = 247 };
            var p = new List<string>();
            Assert.AreEqual(247, UpisUBazu.PlanSpajanja(K(DBNull.Value), d, 2, null, (k, v) => v + "", p, null)["Stanica2ID"]); Assert.AreEqual(0, p.Count);
            Assert.IsFalse(UpisUBazu.PlanSpajanja(K(261799), d, 2, null, (k, v) => v + "", p, null).ContainsKey("Stanica2ID")); StringAssert.Contains(p.Single(), "već u najavi");
        }

        [TestMethod]
        public void PR7_izostavljeni_dogadjaji_se_navode()   // pregled koda, B4
        {
            var t = UpisUBazu.IzostavljeniDogadjaji(new[] { new Radionica.Dogadjaj { Tip = "ETA", Vreme = new DateTimeOffset(2026, 12, 29, 15, 25, 0, TimeSpan.FromHours(1)), MestoTekst = "Vršac" },
                new Radionica.Dogadjaj { Tip = "BROJ_VOZA", Vrednost = "279", IzPitanja = true } });
            Assert.AreEqual("ETA 29.12.2026 15:25 Vršac", t); Assert.AreEqual("", UpisUBazu.IzostavljeniDogadjaji(null));
        }

        // ---------------------------------------------------------------- APP

        [TestMethod]
        public void APP_RID_i_OM_idu_u_svoja_polja_najave()   // frmNajava: „OM Broj“ = RIDBroj, „RID broj“ = OnBroj
        {
            PredlogNajave N(string rid, string om) { var n = new PredlogNajave(); NajavaIzTmp.RidIOm(n, rid, om); return n; }
            var a = N("23/1077;23/1965", "4829/26"); Assert.AreEqual("23/1077;23/1965", a.OnBroj); Assert.AreEqual("4829/26", a.RidBroj); Assert.IsTrue(a.Rid);
            a = N("X886/1831", null); Assert.AreEqual("X886/1831", a.OnBroj); Assert.AreEqual("", a.RidBroj); Assert.IsTrue(a.Rid);
            a = N(null, "4829/26"); Assert.AreEqual("", a.OnBroj); Assert.AreEqual("4829/26", a.RidBroj); Assert.IsFalse(a.Rid);
            a = N(null, null); Assert.AreEqual("", a.OnBroj); Assert.AreEqual("", a.RidBroj); Assert.IsFalse(a.Rid);
            a = N(string.Join(";", Enumerable.Range(0, 9).Select(i => "80/" + (1700 + i))), null);
            Assert.IsTrue(a.OnBroj.Length <= 50); StringAssert.Contains(a.Napomene["OnBroj"], "80/1708"); StringAssert.EndsWith(a.OnBroj, "80/1705");
        }

        [TestMethod]
        public void APP_stavka_dobija_samo_svoj_RID()
        {
            Assert.AreEqual("80/1824", NajavaIzTmpTeretnica.RidStavke("80/1824", "85/2031;80/1824;80/1789")); Assert.AreEqual("80/1789", NajavaIzTmpTeretnica.RidStavke("1789", "85/2031;80/1824;80/1789"));
            Assert.AreEqual("", NajavaIzTmpTeretnica.RidStavke("", "85/2031;80/1824"), "ne zna se čiji je"); Assert.AreEqual("85/2031", NajavaIzTmpTeretnica.RidStavke("", "85/2031"));
        }
    }
}
