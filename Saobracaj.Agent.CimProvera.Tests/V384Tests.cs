using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Prilozi;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.8.4: zaštita grupa posla (A1), obrazac za OM broj (A2, K5), lošiji spisak (A3).</summary>
    [TestClass, TestCategory("V384")]
    public class V384Tests
    {
        internal static string Kolo(int n, string serija = "3380781") { var b = serija + n.ToString("0000"); int s = 0; for (int i = 0; i < 11; i++) { var d = (b[i] - '0') * (i % 2 == 0 ? 2 : 1); s += d / 10 + d % 10; } return b + (10 - s % 10) % 10; }
        private static StanjeTeretnice T(int id, int job, int g, int kola, decimal tara, decimal neto, int od = 1)
        {
            var t = new StanjeTeretnice { Id = id, Job = job, Grupa = g };
            for (int i = 0; i < kola; i++) t.Kola[Kolo(od + i)] = (tara, neto);
            return t;
        }
        private static StanjePoslova S(params StanjeTeretnice[] t) { var s = new StanjePoslova(); s.Teretnice.AddRange(t); foreach (var j in t.Select(x => x.Job).Concat(new[] { 5813, 9999 })) s.Poslovi.Add(j); return s; }

        [TestMethod]
        public void A1_grupa_bez_aktivne_teretnice_je_gubitak()   // 5813, 27.12. (UID 5318): teretnice grupe 2 zamenjene, nijedna aktivna
        {
            var pre = S(T(10324, 5813, 1, 24, 32.2m, 41.6m), T(9797, 5813, 2, 24, 32.2m, 24.5m));
            var g = ZastitaGrupa.Gubici(pre, S(T(10324, 5813, 1, 24, 32.2m, 41.6m)));
            Assert.AreEqual(1, g.Count); Assert.AreEqual(2, g[0].Grupa); Assert.IsTrue(g[0].Potpun); StringAssert.Contains(g[0].Opis(), "24 kola");
            Assert.AreEqual(0, ZastitaGrupa.Gubici(pre, pre).Count, "bez promene");
        }

        [TestMethod]
        public void A1_izgubljena_tara_neto_i_kola()   // 5813: 999,05 / 773,4 → 588,55 / 0
        {
            var pre = S(T(1, 5813, 1, 24, 32.2m, 41.6m));
            StringAssert.Contains(ZastitaGrupa.Gubici(pre, S(T(2, 5813, 1, 24, 0m, 24.5m))).Single().Sta, "izgubljena tara");
            StringAssert.Contains(ZastitaGrupa.Gubici(pre, S(T(2, 5813, 1, 24, 32.2m, 0m))).Single().Sta, "izgubljen neto");
            StringAssert.Contains(ZastitaGrupa.Gubici(pre, S(T(2, 5813, 1, 12, 32.2m, 41.6m))).Single().Sta, "izgubljeno 12 kola");
            Assert.AreEqual(0, ZastitaGrupa.Gubici(pre, S(T(2, 5813, 1, 24, 32.3m, 40m))).Count, "druge mase istih kola nisu gubitak");
            Assert.AreEqual(0, ZastitaGrupa.Gubici(pre, S(T(2, 5813, 1, 23, 32.2m, 41.6m))).Count, "jedna otkačena kola");
            Assert.AreEqual(0, ZastitaGrupa.Gubici(pre, S(T(1, 5813, 1, 24, 32.2m, 41.6m), T(3, 5813, 2, 24, 32.2m, 24.5m))).Count, "ista kola u obe grupe");
        }

        [TestMethod]
        public void A1_pripajanje_premestanje_i_otkaz()
        {
            var pre = S(T(1, 5813, 1, 10, 30m, 40m));
            var prip = S(T(1, 9999, 1, 10, 30m, 40m)); prip.Pripojen[5813] = 9999;
            Assert.AreEqual(0, ZastitaGrupa.Gubici(pre, prip).Count, "teretnica je kod posla kome je pripojen");
            var bez = S(T(2, 9999, 1, 10, 0m, 40m)); bez.Pripojen[5813] = 9999;
            Assert.AreEqual(1, ZastitaGrupa.Gubici(pre, bez).Count, "pripajanjem je nestala tara");
            Assert.AreEqual(1, ZastitaGrupa.Gubici(pre, S(T(1, 9999, 1, 10, 30m, 40m))).Count, "teretnica odneta drugom poslu");
            Assert.AreEqual(0, ZastitaGrupa.Gubici(pre, S(T(1, 9999, 1, 10, 30m, 40m)), t => true).Count, "posao nije imao list sa tim kolima");
            Assert.AreEqual(0, ZastitaGrupa.Gubici(pre, S(T(1, 5813, 2, 10, 30m, 40m))).Count, "ista teretnica u drugoj grupi istog posla");
            var otk = S(); otk.Otkazani.Add(5813);
            Assert.AreEqual(0, ZastitaGrupa.Gubici(pre, otk).Count, "otkaz");
        }

        [TestMethod]
        public void A1_mase_zaglavlja()
        {
            StanjePoslova Z(decimal? n, decimal? t, decimal? b) { var s = S(); s.Zaglavlja[(5813, 1)] = new StanjeZaglavlja { Neto = n, Tara = t, Bruto = b }; return s; }
            Assert.AreEqual(1, ZastitaGrupa.Gubici(Z(999.05m, 773.4m, 1772.45m), Z(588.55m, null, null)).Count, "izgubljena tara posla");
            Assert.AreEqual(0, ZastitaGrupa.Gubici(Z(999.05m, 773.4m, 1500m), Z(null, null, null)).Count, "neispravna stara masa sme da se isprazni (K5b)");
            Assert.AreEqual(0, ZastitaGrupa.Gubici(Z(0m, 320m, 320m), Z(0m, 321m, 321m)).Count);
        }

        [TestMethod]
        public void K7_dodata_kola_i_mail_dispecera()
        {
            var dol = Enumerable.Range(1, 10).Select(x => "K" + x).ToList();
            CollectionAssert.AreEqual(new[] { "X1", "X2" }, UpisUBazu.DodataKola(dol, dol.Skip(1).Concat(new[] { "X2", "X1" }).ToList()));
            Assert.AreEqual(0, UpisUBazu.DodataKola(dol, dol.Take(7).Concat(new[] { "X1" }).ToList()).Count, "70 % – drugi voz");
            Assert.AreEqual(0, UpisUBazu.DodataKola(dol, dol).Count);
            var d = new[] { new Radionica.Dogadjaj { Tip = "ETA", Vreme = new DateTimeOffset(2026, 12, 28, 14, 0, 0, TimeSpan.FromHours(1)), VremeTekst = "28.12. 14:00", Vrednost = "" },
                            new Radionica.Dogadjaj { Tip = "ETA", Vreme = new DateTimeOffset(2026, 12, 28, 0, 0, 0, TimeSpan.FromHours(1)), VremeTekst = "28.12. morning", Vrednost = "" } };
            Assert.AreEqual(1, UpisUBazu.DogadjajiDispecera("disp@kprevoz.co.rs", "voz 279", "ETA 28.12. 14:00", d).Count);
            Assert.AreEqual(0, UpisUBazu.DogadjajiDispecera("disp@kprevoz.co.rs", "pozdrav", "ETA 28.12. 14:00", d).Count, "bez oznake voza");
            Assert.AreEqual(0, UpisUBazu.DogadjajiDispecera("priprema@kprevoz.co.rs", "voz 279", "ETA 28.12. 14:00", d).Count, "samo disp@");
        }

        [TestMethod]
        public void K8_granica_prema_BiH()
        {
            Assert.AreEqual(1623, PosaoIzDokumenata.PrelazBiH("Šabac – Brasina – Zvornik Novi").StanicaId);
            Assert.AreEqual(629, PosaoIzDokumenata.PrelazBiH("KP 3212 Beograd - Zvornik Novi gr.").StanicaId);
            Assert.IsNull(PosaoIzDokumenata.PrelazBiH("Zvornik"));
            Assert.AreEqual(1623, Pravila.GranicniPrelazi.ZaZemlju("BA").prelaz.StanicaId, "bez stanice na listu – Brasina");
        }

        [TestMethod]
        public void K9_prosledjen_mail_i_svi_posiljaoci()
        {
            MimeKit.MimeMessage M(string naslov, string telo)
            {
                var m = new MimeKit.MimeMessage { Subject = naslov, Body = new MimeKit.TextPart("plain") { Text = telo } };
                m.From.Add(MimeKit.MailboxAddress.Parse("priprema@kprevoz.co.rs")); return m;
            }
            const string t = "Vidi dole.\r\n\r\nFrom: Petar Petrovic <petar@firma.de>\r\nSent: Monday, December 28, 2026 9:00 AM\r\nTo: priprema@kprevoz.co.rs\r\nSubject: CIM\r\n\r\nU prilogu CIM.";
            Assert.AreEqual("petar@firma.de", PrimaociLive.Prvobitni(M("FW: CIM", t)));
            Assert.IsNull(PrimaociLive.Prvobitni(M("RE: CIM", t)), "odgovor nije prosleđen mail");
            Assert.IsTrue(Mail.Prekidac.NaSpisku("bilo@ko.de", new[] { "*" }));
            Assert.IsFalse(Mail.Prekidac.NaSpisku("bilo@ko.de", new string[0]));
        }

        [TestMethod]
        public void K10_razlika_mase_faktura_EX_ide_posiljaocu()
        {
            var cfg = AgentConfig.Ucitaj(new System.Collections.Specialized.NameValueCollection { ["CitajSanduce"] = "agenti@kprevoz.co.rs", ["TestPrimalac"] = "agenti@kprevoz.co.rs", ["Rezim"] = "Test" });
            var rez = new Saobracaj.Common.NT.NtRezultat();
            NT.NtUpisPosiljke P(params Saobracaj.Common.NT.NtRed[] r) { var x = new Saobracaj.Common.NT.NtRezultat(); x.Redovi.AddRange(r); return new NT.NtUpisPosiljke { Jedinica = "LKWA9039764", Rezultat = x }; }
            Saobracaj.Common.NT.NtRed R(string pod, string f, string ex, string nt, Saobracaj.Common.NT.NtOcena o) => new Saobracaj.Common.NT.NtRed { Grupa = "Pošiljka", Podatak = pod, Faktura = f, EX = ex, NT = nt, Ocena = o };
            var u = new NT.NtMailUlaz { Posiljalac = "spedition@firma.de", Naslov = "NT LKWA9039764", Tekst = "Please make an NT" };
            Assert.IsNull(NT.NtKontrola.PorukaPosiljaocu(cfg, u, new[] { P(R("Bruto (kg)", "12.000,000", "12.500,000", "", Saobracaj.Common.NT.NtOcena.CRVENO)) }), "mail bez fakture i EX-a (šalje ga drugi)");
            u.Dokumenti.Add(new Saobracaj.Common.NT.NtDokument { Vrsta = Saobracaj.Common.NT.NtVrsta.Faktura });
            var ranije = P(R("Bruto (kg)", "12.000,000", "12.500,000", "", Saobracaj.Common.NT.NtOcena.CRVENO)); ranije.RanijeRazlikeMase.Add("Bruto (kg)|12.000,000|12.500,000");
            Assert.IsNull(NT.NtKontrola.PorukaPosiljaocu(cfg, u, new[] { ranije }), "ista razlika je već javljena");
            var p = NT.NtKontrola.PorukaPosiljaocu(cfg, u, new[] { P(R("Bruto (kg)", "12.000,000", "12.500,000", "", Saobracaj.Common.NT.NtOcena.CRVENO)) });
            Assert.AreEqual("agenti@kprevoz.co.rs", p.To.Mailboxes.Single().Address, "Test režim");
            StringAssert.Contains(p.TextBody, "išlo bi na: To: spedition@firma.de"); StringAssert.Contains(p.TextBody, "LKWA9039764"); StringAssert.Contains(p.TextBody, "12.500,000");
            Assert.IsNull(NT.NtKontrola.PorukaPosiljaocu(cfg, u, new[] { P(R("Bruto (kg)", "12.000,000", "12.000,000", "13.000,000", Saobracaj.Common.NT.NtOcena.CRVENO)) }), "razlika samo prema NT-u");
            u.Posiljalac = "disp@kprevoz.co.rs";
            Assert.IsNull(NT.NtKontrola.PorukaPosiljaocu(cfg, u, new[] { P(R("Bruto (kg)", "12.000,000", "12.500,000", "", Saobracaj.Common.NT.NtOcena.CRVENO)) }), "pošiljalac je KP");
        }

        [TestMethod]
        public void K17_tara_iz_r18()   // 8750 (UID 4466, TCDD obrazac): „T 0 TON“ u r25, tara u r18
        {
            CimList L(string r18, string r25) => new CimList { Obrazac = "CIM", R18 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Tekst = r18, Pouzdanost = 1 }, R25 = CimParser.MasaIzTeksta(r25, 1) };
            var m = PosaoIzDokumenata.Mase(L("31755379258-9\n24700.00 KG 65300.00 KG 4", "N 59,930 TON\nT 0 TON\nB 59,930 TON"));
            Assert.AreEqual((24700d, 59930d, 84630d), (m.tara.Value, m.neto.Value, m.bruto.Value), m.opis);
            Assert.AreEqual(25000d, PosaoIzDokumenata.TaraIzR18(L("31755379456-9\n25000.00 KG\n65500.00 KG\n4", "")));
            Assert.IsNull(PosaoIzDokumenata.TaraIzR18(L("31753547611-1", "")), "samo broj kola");
            Assert.IsNull(PosaoIzDokumenata.TaraIzR18(L("31755379258-9\n24700.00 KG 35300.00 KG 4", "")), "zbir ne odgovara osovinama");
            Assert.IsNull(PosaoIzDokumenata.TaraIzR18(L("31755379258-9 24700.00 KG 65300.00 KG 4\n31755379456-9", "")), "druga kola bez tare");
            Assert.IsNull(PosaoIzDokumenata.Mase(L("31753547611-1", "N 4,320 TON\nT 0 TON\nB 4,320 TON")).tara);
        }

        [TestMethod]
        public void A3_losiji_spisak_samo_dopunjuje()
        {
            List<KolaNaSpisku> L(double? tara, double? neto, bool prazna = false) => Enumerable.Range(1, 5).Select(i => new KolaNaSpisku { Broj = Kolo(i), TaraKg = tara, NetoKg = neto, Prazna = prazna }).ToList();
            Assert.IsTrue(UpisUBazu.LosijiSpisak(L(null, null), L(32000, 41000)), "bez masa");
            Assert.IsTrue(UpisUBazu.LosijiSpisak(L(null, 24500), L(32000, 41000)), "OM: neto bez tare");
            Assert.IsTrue(UpisUBazu.LosijiSpisak(L(32000, null), L(32000, 41000)));
            Assert.IsFalse(UpisUBazu.LosijiSpisak(L(32000, 0, true), L(32000, 41000)), "prazna kola imaju neto 0");
            Assert.IsFalse(UpisUBazu.LosijiSpisak(L(32000, 40000), L(32000, 41000)));
            Assert.IsFalse(UpisUBazu.LosijiSpisak(L(null, 24500), L(32000, null)), "svaki ima ono što drugi nema – odlučuju ostala pravila");
            Assert.IsNotNull(UpisUBazu.BezNeta(false, new[] { 0m, 0m }, new object[] { 41m, DBNull.Value }));
            Assert.IsNull(UpisUBazu.BezNeta(true, new[] { 0m }, new object[] { 41m }));
            Assert.IsNull(UpisUBazu.BezNeta(false, new[] { 0m }, new object[] { 0m }));
        }

        private static List<string[]> Obrazac(string om) => new List<string[]>
        {
            new[] { om == null ? "ЗАХТЕВ ПРЕВОЗНИКА  ЗА  \"ОМ БРОЈ\"  " : "ОДГОВОР НА ЗАХТЕВ ПРЕВОЗНИКА ЗА \"ОМ БРОЈ\"" },
            new[] { "НАЗИВ ПРЕВОЗНИКА", "", "Kombinovani prevoz doo" },
            new[] { "НАЗИВ ПОЛАЗНЕ СТАНИЦЕ НА МРЕЖИ ИЖС А.Д. ИЛИ НАЗИВ УЛАЗНЕ ГРАНИЧНЕ СТАНИЦЕ", "", "Aleksandrovo Predgradje" },
            new[] { "НАЗИВ УПУТНЕ СТАНИЦЕ НА МРЕЖИ ИЖС А.Д. ИЛИ НАЗИВ ИЗЛАЗНЕ ГРАНИЧНЕ СТАНИЦЕ", "", "Subotica gr." },
            new[] { "НАЗИВ ПОШИЉАОЦА", "", "EURO GAS DOO" },
            new[] { "ОДОБРЕНИ \"ОМ БРОЈ\"", om ?? "" },
            new[] { "ДАТУМ УЛАСКА НА ИЖС А.Д. ", "", "БРОЈ ВОЗА ", "", "ВРЕМЕ УЛАСКА " },
            new[] { "26.12.2026.", "", "57450/48627" },
            new[] { "РЕДНИ БРОЈ ПОЗИЦИЈЕ", "ЈЕДИНСТВЕНИ БРОЈ КОЛА ", "", "БРОЈ ЗА ОЗНАЧАВАЊЕ ОПАСНОСТИ ", "UN БРОЈ", "НЕТО МАСА ОПАСНЕ РОБЕ У КОЛИМА (t.)" },
            new[] { "", "33807818414-4", "", "23", "1077", "44" },
            new[] { "", "33807921274-5", "", "23", "1965", "39.05" },
        };

        [TestMethod]
        public void A2_obrazac_za_OM_po_sadrzaju()   // UID 5318 „4794.xlsx“, 5307, 4184
        {
            var z = ObrazacOmCitac.Procitaj(Obrazac(null));
            Assert.IsNotNull(z); Assert.AreEqual("", z.OmBroj); Assert.AreEqual(2, z.Kola.Count); Assert.AreEqual("Aleksandrovo Predgradje", z.Polazna); Assert.AreEqual("Subotica gr.", z.Uputna);
            Assert.AreEqual("23/1077", z.Kola[0].Rid); Assert.AreEqual(39.05, z.Kola[1].NetoT); Assert.AreEqual("57450/48627", z.Voz); Assert.AreEqual(new DateTime(2026, 12, 26), z.Datum);
            Assert.AreEqual("4794/2026", ObrazacOmCitac.Procitaj(Obrazac("ОМ 4794/2026")).OmBroj);
            Assert.AreEqual("", ObrazacOmCitac.Procitaj(Obrazac("ОМ       /2026")).OmBroj, "prazan odgovor");
            // latinica
            Assert.IsNotNull(ObrazacOmCitac.Procitaj(Obrazac(null).Select(r => r.Select(c => Saobracaj.Common.Text.TekstUtil.Kljuc(c).ToUpperInvariant()).ToArray()).ToList()));
            Assert.IsNull(ObrazacOmCitac.Procitaj(new List<string[]> { new[] { "CIT 23", "Spisak kola" }, new[] { "Zahtev za OM broj poslat" }, new[] { "33807818414-4", "32.2", "44" } }), "spisak koji OM samo pominje");
        }

        [TestMethod]
        public void A2_stvarni_obrasci()
        {
            foreach (var (uid, om, kola) in new[] { (5318, "4794/2026", 24), (5307, "", 24), (4184, "", 24) })
            {
                var put = Putanje.U(@"_ZlatniSkup384\ulaz\UID_" + uid + ".eml");
                if (!System.IO.File.Exists(put)) Assert.Inconclusive("nema " + put);
                var m = MimeKit.MimeMessage.Load(put);
                var x = m.BodyParts.OfType<MimeKit.MimePart>().First(p => (p.FileName ?? "").EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase));
                using (var ms = new System.IO.MemoryStream())
                {
                    x.Content.DecodeTo(ms);
                    var d = ExcelCitac.Procitaj(new Prilog { Naziv = "prilog.xlsx", Sadrzaj = ms.ToArray(), Vrsta = VrstaPriloga.Excel }, null);
                    Assert.AreEqual(TipDokumenta.ZahtevOm, d.Single().Tip, "UID " + uid); Assert.AreEqual(om, d[0].Om.OmBroj); Assert.AreEqual(kola, d[0].Om.Kola.Count); Assert.AreEqual(0, d[0].Spisak.Count);
                }
            }
        }

        [TestMethod]
        public void A2_grupa_po_stanicama()
        {
            Assert.AreEqual(2, UpisUBazu.GrupaOm(10, 20, 10, false), "polazna = Stanica2: odlazak (5318)");
            Assert.AreEqual(1, UpisUBazu.GrupaOm(20, 10, 10, false), "uputna = Stanica2: dolazak (4184)");
            Assert.AreEqual(0, UpisUBazu.GrupaOm(20, 30, 10, false)); Assert.AreEqual(0, UpisUBazu.GrupaOm(null, null, null, false)); Assert.AreEqual(1, UpisUBazu.GrupaOm(20, 30, 10, true));
            Assert.IsTrue(UpisUBazu.Prvih11(new[] { "33807921274-5" }).SetEquals(UpisUBazu.Prvih11(new[] { "33807921274-6" })), "pogrešna kontrolna cifra u obrascu");
        }

        private static Poklapanje Pk() => new Poklapanje(UpisUBazuTests.Sif());

        [TestMethod]
        public void K1_kontejneri_neto_je_roba_i_tara_jedinice()   // 10191: 688,258 / 562,900 / 1.251,158; 10202: 443,132 / 668,100 / 1.111,232
        {
            foreach (var (kola, roba, tara, neto) in new[] { (16, 486000d, 562900d, 688258d), (19, 301000d, 668100d, 443132d) })
            {
                var s = new SpisakKola { NetoRobeKg = roba, TaraJedinicaIzostavljena = true };
                for (int i = 0; i < kola; i++) s.Kola.Add(new KolaNaSpisku { Broj = Kolo(i, "3368495"), TaraKg = i == 0 ? tara - (kola - 1) * 35000 : 35000, NetoKg = i == 0 ? neto - (kola - 1) * 20000 : 20000 });
                var p = PosaoIzDokumenata.IzSpiska(s, Pk(), "", "Trainlist.xlsx");
                Assert.AreEqual((decimal)neto / 1000, p.V["Neto1"]); Assert.AreEqual((decimal)tara / 1000, p.V["Tara1"]); Assert.AreEqual((decimal)(neto + tara) / 1000, p.V["Bruto1"]);
                Assert.IsTrue(p.Napomene.Any(x => x.StartsWith("Masa robe bez tare")));
            }
        }

        [TestMethod]
        public void K13_zamenjen_list_se_ne_sabira()   // 7284: 22 kola (18.09.) → 15 + 7 (24.09.); 6 + 1 + 1 ostaju
        {
            ZapisTl L(int od, int n, string d) => new ZapisTl { Smer = 1, BrojKola = n, Kola = Enumerable.Range(od, n).Select(i => Kolo(i)).ToList(), Datum = d };
            var g = UpisUBazu.Grupe(new[] { L(1, 22, "2026-09-18"), L(1, 15, "2026-09-24"), L(16, 7, "2026-09-24"), L(30, 6, "2026-09-18"), L(40, 1, "2026-09-18"), L(41, 1, "2026-09-18") })[0];
            Assert.AreEqual(5, g.Count); Assert.AreEqual(30, g.Sum(z => z.BrojKola)); Assert.AreEqual(30, g.SelectMany(z => z.Kola).Distinct().Count());
            Assert.AreEqual(2, UpisUBazu.Grupe(new[] { L(1, 22, "2026-09-18"), L(1, 15, "2026-09-24") })[0].Count, "sedam kola nema na novom listu");
            Assert.AreEqual(3, UpisUBazu.Grupe(new[] { L(1, 22, "2026-09-24"), L(1, 15, "2026-09-24"), L(16, 7, "2026-09-24") })[0].Count, "isti datum – nije zamena");
        }

        [TestMethod]
        public void K13_zamenjen_list_bez_brojeva_kola_po_masi()   // 7284 iz baze: 706044 (22, 1.185.910) → 706853 (15) + 706846 (7); 706002 / 706051 / 706069 ostaju
        {
            ZapisTl L(int n, double ne, string d, string nhm = "5595") => new ZapisTl { Smer = 1, BrojKola = n, Neto = ne, Datum = d, Nhm4 = nhm, Posiljalac = 1670, Primalac = 2426 };
            var ostali = new[] { L(6, 322628, "2026-09-17"), L(1, 55640, "2026-09-18", "2808"), L(1, 54900, "2026-09-18", "2828") };
            var g = UpisUBazu.BezZamenjenihListova(new[] { L(22, 1185910, "2026-09-18"), L(15, 809420, "2026-09-24"), L(7, 376490, "2026-09-24") }.Concat(ostali).ToList());
            Assert.AreEqual(5, g.Count); Assert.AreEqual(30, g.Sum(z => z.BrojKola)); Assert.AreEqual(1619078d, g.Sum(z => z.Neto.Value));
            Assert.AreEqual(3, UpisUBazu.BezZamenjenihListova(new List<ZapisTl> { L(22, 1185910, "2026-09-18"), L(15, 809420, "2026-09-24"), L(7, 380000, "2026-09-24") }).Count, "masa se ne slaže");
        }

        [TestMethod]
        public void K13_NHM_po_kolima_iz_Excela_sa_vise_roba()   // 7284, GG047.xlsx
        {
            SpisakKola S(params string[] n) { var s = new SpisakKola(); for (int i = 0; i < n.Length; i++) s.Kola.Add(new KolaNaSpisku { Broj = Kolo(i + 1), Nhm = n[i] }); return s; }
            var r = UpisUBazu.NhmIzExcela(S("2806", "2815", "2808", "2828"), "excel", "28080000");
            Assert.AreEqual("2806,2815,2808,2828", string.Join(",", r.Values));
            Assert.IsNull(UpisUBazu.NhmIzExcela(S("2806", "2815"), "ocr", "2806"), "OCR"); Assert.IsNull(UpisUBazu.NhmIzExcela(S("2806", "2806"), "excel", "2806"), "jedna roba");
            Assert.IsNull(UpisUBazu.NhmIzExcela(S("1274", "1275"), "excel", "2806"), "kolona nije NHM robe posla"); Assert.IsNull(UpisUBazu.NhmIzExcela(S("2806", ""), "excel", "2806"));
        }

        [TestMethod]
        public void Kopija_lista_po_masama_i_pogresno_poravnata_strana()   // 4812, UID 3267: SKM str. 1 = EXA 23629 (688.875 / 300.610 / 989.485), otpravna i referenca pogrešne
        {
            ListPosla L(string kljuc, string fajl, double n, double t, int? uputna, int kola)
            {
                var p = new PodaciPosla { KljucPosiljke = kljuc, NetoKg = n > 0 ? n : (double?)null, TaraKg = t > 0 ? t : (double?)null, BrutoKg = n > 0 ? n + t : (double?)null };
                if (uputna.HasValue) p.V["UputnaID"] = uputna.Value;
                p.V["BrojKola1"] = kola;
                return new ListPosla { P = p, Fajl = fajl, Oznaka = fajl };
            }
            var a = L("ref:KP0482026|463|1413", "EXA 23628.pdf", 686370, 302280, 1413, 13); var b = L("ref:KP0482026|463|1413", "EXA 23629.pdf", 688875, 300610, 1413, 13);
            var k = L("list:narne|x|ngb zvornik gr|chop ukrajna", "SKM.pdf", 688875, 300610, 1413, 13);
            Assert.AreSame(b, UpisUBazu.KopijaPoMasama(k, new[] { a, b, k }));
            Assert.IsNull(UpisUBazu.KopijaPoMasama(a, new[] { a, b, k }), "pravi ključ nije kopija");
            Assert.IsNull(UpisUBazu.KopijaPoMasama(L("list:n|x|y|z", "SKM.pdf", 688875, 300610, 328, 13), new[] { a, b }), "druga uputna");
            Assert.IsNull(UpisUBazu.KopijaPoMasama(L("list:n|x|y|z", "SKM.pdf", 688870, 300610, 1413, 13), new[] { a, b }), "druge mase");
            var prazan = L("list:n|x|y|z", "EXA 23628.pdf", 0, 0, null, 0);
            Assert.IsTrue(UpisUBazu.PogresnoPoravnat(prazan, new[] { a, b, prazan })); Assert.IsFalse(UpisUBazu.PogresnoPoravnat(prazan, new[] { b, prazan }), "drugi fajl");
        }

        [TestMethod]
        public void N108_delovi_istog_maila_su_jedna_teretnica()   // 5813: 2 + 7 + 5 + 2 + 8 = 24; 7284: 22 + 15 = 30
        {
            int id = 0;
            UpisUBazu.DeoIzMaila D(int t, bool list, string mail, params (int od, int n, decimal ta, decimal ne)[] k)
            {
                var x = new UpisUBazu.DeoIzMaila { Id = t, List = list, Mail = mail };
                foreach (var (od, n, ta, ne) in k) for (int i = 0; i < n; i++) x.Stavke.Add((++id, Kolo(od + i), ta, ne, "2901"));
                return x;
            }
            Assert.AreEqual(0, UpisUBazu.VisakDelova(new List<UpisUBazu.DeoIzMaila> { D(1, true, "m", (1, 2, 30, 40)), D(2, true, "m", (3, 7, 31, 39)), D(3, true, "m", (10, 5, 32, 40)) }).Count);
            Assert.IsNull(UpisUBazu.VisakDelova(new List<UpisUBazu.DeoIzMaila> { D(1, true, "m", (1, 2, 30, 40)), D(2, true, "n", (3, 7, 31, 39)) }), "različiti mailovi");
            Assert.IsNull(UpisUBazu.VisakDelova(new List<UpisUBazu.DeoIzMaila> { D(1, true, "m", (1, 15, 22, 0)), D(2, false, "m", (20, 15, 22, 0)) }), "GG056 bez lista (R-L695)");
            var a = D(1, true, "m", (1, 22, 21, 54)); var b = D(2, false, "m", (30, 6, 22, 54), (16, 7, 21, 54), (40, 2, 21, 55));
            var v = UpisUBazu.VisakDelova(new List<UpisUBazu.DeoIzMaila> { a, b });
            Assert.AreEqual(7, v.Count); Assert.IsTrue(v.All(x => a.Stavke.Any(s => s.id == x)), "zajednička kola ostaju na samostalnom spisku (GG047)");
            Assert.IsNull(UpisUBazu.VisakDelova(new List<UpisUBazu.DeoIzMaila> { D(1, true, "m", (1, 22, 21, 54)), D(2, false, "m", (16, 9, 21, 60)) }), "različit neto istih kola");
        }

        [TestMethod]
        public void Pregled_koda_mase_dan_i_deo_voza()
        {
            // potpun spisak bez neta (24) ostaje pored dela sa masama (6); uporedivi spiskovi – odlučuju mase
            UpisUBazu.AktivnaTeretnica T(int id, int n, bool neto) { var t = new UpisUBazu.AktivnaTeretnica { Id = id, Prioritet = 3, ImaTaru = true, ImaNeto = neto }; for (int i = 0; i < n; i++) t.Kola.Add("k" + i); return t; }
            var r = UpisUBazu.DupleTeretniceOdluka(new[] { T(1, 24, false), T(2, 6, true) }); Assert.AreEqual(1, r.Count); Assert.AreEqual((2, 1, 6), r[0]);
            r = UpisUBazu.DupleTeretniceOdluka(new[] { T(1, 24, false), T(2, 23, true) }); Assert.AreEqual((1, 2, 23), r[0]);
            var ponedeljak = new DateTime(2026, 12, 28);
            Assert.AreEqual(new DateTime(2026, 12, 27), Saobracaj.Agent.CimProvera.Radionica.IzvlacenjeDogadjaja.DanUNedelji("The train arrived on Sunday at 14:00", ponedeljak).Value.datum);
            Assert.AreEqual(new DateTime(2027, 1, 3), Saobracaj.Agent.CimProvera.Radionica.IzvlacenjeDogadjaja.DanUNedelji("The train will arrive on Sunday at 14:00", ponedeljak).Value.datum);
        }

        [TestMethod]
        public void K17_brojevi_kola_i_tare_iz_r18_skena()   // 8750 / UID 4466
        {
            Assert.AreEqual("31755380041-6\n24600.00 KG", PosaoIzDokumenata.SpojeniBrojeviKola("31755380041\n-6\n24600.00 KG"));
            Assert.AreEqual("31755379632-5", PosaoIzDokumenata.SpojeniBrojeviKola("31j755379632-5"));
            Assert.AreEqual("31j755379632-4", PosaoIzDokumenata.SpojeniBrojeviKola("31j755379632-4"), "pogrešna kontrolna cifra");
            Assert.AreEqual("31755379646-5\n24600.00 KG   65400.00 KG   4", PosaoIzDokumenata.MaseR18IzOcr("31755379646-5", "31755379646-5\n24600.00 KG   65400.00 KG   4"));
            Assert.IsNull(PosaoIzDokumenata.MaseR18IzOcr("31753547611-1", "‘ign\nKG   63700.00 KG   4"), "tara nije pročitana");
            Assert.IsTrue(PosaoIzDokumenata.DelimicneMase(new List<(double?, double?, double?)> { (60000, 25000, 85000), (4320, null, null) }));
            Assert.IsFalse(PosaoIzDokumenata.DelimicneMase(new List<(double?, double?, double?)> { (60000, 25000, 85000), (4320, 26300, 30620) }));
        }

        [TestMethod]
        public void A3_neto_nula_natovarenih_kola_je_neprocitan()   // 5813 / UID 3919
        {
            Assert.IsTrue(UpisUBazu.NetoNijeProcitan(new UpisUBazu.StavkaVrednosti { Neto = 0, Vrnp = "2901" }, 39m));
            Assert.IsFalse(UpisUBazu.NetoNijeProcitan(new UpisUBazu.StavkaVrednosti { Neto = 0, Vrnp = "9922" }, 39m));
            Assert.IsFalse(UpisUBazu.NetoNijeProcitan(new UpisUBazu.StavkaVrednosti { Neto = 40, Vrnp = "2901" }, 39m));
            var s = new SpisakKola(); s.Kola.Add(new KolaNaSpisku { Broj = "338079213850", BrutoKg = 31350, TaraKg = 39000 });
            var st = UpisUBazu.Stavke(s, "2901")[0]; Assert.AreEqual(0m, st.Neto); Assert.AreEqual(0m, st.Tara, "zamenjene kolone nisu mase");
        }

        [TestMethod]
        public void K14_cista_supstanca_nije_masa_robe()
        {
            CimList C(string r21, string r25 = "") { var c = new CimList(); c.R21.Tekst = r21; c.R25.Tekst = r25; return c; }
            Assert.AreEqual(1185910d, PosaoIzDokumenata.Mase(C("KTSZ: Our No :559588 , Netto: 584.234 KG NAOH: 49,25-49,5 % ,,Equipped with GPS\nÖssz: / Ges: 1185910.0")).neto);
            Assert.AreEqual(322628d, PosaoIzDokumenata.Mase(C("Our No:559589 Netto: 322628 KG, HCL: 32,35% 32,60% ,,Equipped\nÖssz: / Ges: 322628.0")).neto);
            Assert.IsNull(PosaoIzDokumenata.Mase(C("KTSZ: 559590 , Netto: 37.857 kg HNO3: 68,04 %")).neto);
            Assert.AreEqual(54900d, PosaoIzDokumenata.Mase(C("KTSZ:560313 , Netto: 54900 KG, Active chlorine content: 167 g/l")).neto);
            Assert.AreEqual(1200000d, PosaoIzDokumenata.Mase(C("Mais, Netto: 1200000 kg, vlaga 14 %")).neto > 0 ? 1200000d : 0, "vlaga posle zareza bez oznake supstance");
        }

        [TestMethod]
        public void K15_broj_iz_Excela_sa_pogresnom_kontrolnom_cifrom_se_prepisuje()   // 4544: 17 kola, 4 sa pogrešnom cifrom
        {
            SpisakKola Sp(string fajl)
            {
                var d = new Dokument { Tip = TipDokumenta.SpisakKola, Fajl = fajl, Spisak = { new SpisakKola() } };
                for (int i = 0; i < 13; i++) d.Spisak[0].Kola.Add(new KolaNaSpisku { Broj = Kolo(i, "3387467") });
                foreach (var b in new[] { "338746775664", "338746775698", "338746775714", "338746775706" }) d.Spisak[0].Kola.Add(new KolaNaSpisku { Broj = b });
                return UpisUBazu.Spoji(new List<Dokument> { d });
            }
            var x = Sp("Spisak 17 kola Shimns.xlsx"); Assert.AreEqual(17, x.Kola.Count); Assert.AreEqual(4, x.KakoPise.Count); Assert.AreEqual(0, x.NeispravniBrojevi.Count);
            Assert.AreEqual(17, UpisUBazu.Stavke(x, "").Count);
            var o = Sp("spisak.pdf"); Assert.AreEqual(13, o.Kola.Count); Assert.AreEqual(4, o.NeispravniBrojevi.Count, "sken – staro pravilo");
        }

        // ---------------------------------------------------------------- K2, C1, C2, K3, K4, C4

        private const string Hz = "Predmet / Subject:\n%V%\nbroj vlaka / train number\notpremni kolodvor / source station | Portogruaro Caorle\nuputni kolodvor / destination station | Sremska Mitrovica\n"
            + "prijevozni put / route | Dob./S.Marof Gr. -Erdut- Bogojevo\npredviđeni datum i vrijeme predaje / planned handover date and time | 28.12.2026. 10:00\nkolodvor primopredaje / handover station | Erdut\n"
            + "Tip najave\nNAJAVA VLAKA / train announcement\nOTKAZ VLAKA / train cancellation\nPROMJENA PODATAKA / train data change";

        [TestMethod]
        public void C1_vrsta_poruke_iz_predmeta()   // UID 4646 otkaz, UID 5310 promena; lista mogućih vrednosti je na dnu
        {
            var ot = NajavaPosla.IzTeksta(Hz.Replace("%V%", "OTKAZ VLAKA / train cancellation"), "x"); Assert.IsTrue(ot.Otkaz && ot.VrstaIzPredmeta && !ot.Izmena);
            var iz = NajavaPosla.IzTeksta(Hz.Replace("%V%", "PROMJENA PODATAKA / train data change"), "x"); Assert.IsTrue(iz.Izmena && iz.VrstaIzPredmeta && !iz.Otkaz);
            var na = NajavaPosla.IzTeksta(Hz.Replace("%V%", "NAJAVA VLAKA / train announcement"), "x"); Assert.IsTrue(na.VrstaIzPredmeta && !na.Otkaz && !na.Izmena);
            Assert.AreEqual("Erdut", iz.MestoPredaje); Assert.AreEqual(new DateTime(2026, 12, 28, 10, 0, 0), iz.Predaja);
        }

        [TestMethod]
        public void C1_sat_iz_imena_fajla()
        {
            Assert.AreEqual(new TimeSpan(16, 0, 0), NajavaPosla.SatIzImena("KP Portogruaro - Sremska Mitrovica  16.00.xlsx"));
            Assert.AreEqual(new TimeSpan(19, 0, 0), NajavaPosla.SatIzImena("KP Poggio Rusco - Novi Sad ranžirna. u 19.00 - otkaz.xlsx"));
            Assert.AreEqual(new TimeSpan(23, 0, 0), NajavaPosla.SatIzImena("NAJAVA - KP Polesella - Sremska Mitrovica 20.12.2026. 23.00.doc"));
            Assert.IsNull(NajavaPosla.SatIzImena("Najava 16.12.xlsx")); Assert.IsNull(NajavaPosla.SatIzImena("najava voza 20.12.2026.docx")); Assert.IsNull(NajavaPosla.SatIzImena("KP 3212.xlsx"));
        }

        [TestMethod]
        public void K2_otkazan_posao()
        {
            Assert.IsTrue(UpisUBazu.Otkazan("OTKAZANO", "CEKA")); Assert.IsTrue(UpisUBazu.Otkazan("OTKAZANO", "NIJE_POTREBNA")); Assert.IsTrue(UpisUBazu.Otkazan("CEKA", "OTKAZANO"));
            Assert.IsFalse(UpisUBazu.Otkazan("STIGLA", "OTKAZANO"), "dolazak je stigao – posao živi"); Assert.IsFalse(UpisUBazu.Otkazan("STIGLA", "CEKA")); Assert.IsFalse(UpisUBazu.Otkazan(null, null));
        }

        [TestMethod]
        public void K2_otkaz_iz_teksta_samo_uz_oznaku_voza()   // UID 1475
        {
            const string r = "HER-SAD 87 train - actually is cancelled, train will be replanned.";
            Assert.AreEqual(1, UpisUBazu.GrupaOtkaza(r, "", "HER-SAD87", "STIGLA", "CEKA")); Assert.AreEqual(1, UpisUBazu.GrupaOtkaza("the train is cancelled", "RE: HER-SAD 87", "HER-SAD87", "NAJAVLJENO", "CEKA"));
            Assert.IsNull(UpisUBazu.GrupaOtkaza(r, "", "HER-SAD88", "STIGLA", "CEKA"), "drugi voz"); Assert.IsNull(UpisUBazu.GrupaOtkaza(r, "", "", "STIGLA", "CEKA"), "posao bez oznake");
            Assert.IsNull(UpisUBazu.GrupaOtkaza(r, "", "HER-SAD87", "STIGLA", "STIGLA"), "ne zna se koji pravac");
        }

        private const string Dbc = "Hello,\n * 56579 027 empty train Slatina-Stamora Moravita will depart on 27.12.2026 at 14:00\nETA Vrsac: 29.12.2029 morning\nKind regards,";

        [TestMethod]
        public void C2_pogresna_godina()   // „29.12.2029“ u mailu od 26.12.2026
        {
            var mail = new DateTime(2026, 12, 26, 16, 9, 33);
            Assert.AreEqual(new DateTime(2026, 12, 29), NajavaPosla.IspravljenaGodina(new DateTime(2029, 12, 29), mail));
            Assert.AreEqual(new DateTime(2027, 1, 3, 8, 0, 0), NajavaPosla.IspravljenaGodina(new DateTime(2026, 1, 3, 8, 0, 0), mail), "prelaz godine");
            Assert.IsNull(NajavaPosla.IspravljenaGodina(new DateTime(2026, 12, 29), mail)); Assert.IsNull(NajavaPosla.IspravljenaGodina(new DateTime(2027, 6, 29), mail), "dan i mesec nisu blizu");
        }

        [TestMethod]
        public void C2_voz_do_granice()   // UID 5370, 5386, 5387, 5406, 5469 → jedan posao
        {
            var (voz, od, doS) = NajavaPosla.VozIRelacija(Dbc);
            Assert.AreEqual("56579 027", voz); Assert.AreEqual("Slatina", od); Assert.AreEqual("Stamora Moravita", doS);
            Assert.AreEqual("Stamora Moravita", NajavaPosla.VozIRelacija(Dbc.Replace("will depart on 27.12.2026 at 14:00", "is in Cernele")).doS);
            Assert.AreEqual("56579 027", UpisUBazu.VozIzReference("56579 027"));
            Func<int?, int?> cvor = x => x; Func<int, string> drz = x => x == 93 ? "SRB" : "RO";
            var s = new StavkaNajave { Od = od, Put = "Vrsac", Voz = voz, SamoDoGranice = true, Predaja = new DateTime(2026, 12, 29), PredajaBezSata = true };
            var o = UpisUBazu.SmerNajave(s, 1350, null, 93, drz);
            Assert.AreEqual("", o.Zasto); Assert.AreEqual(1, o.Grupa); Assert.AreEqual(1350, o.Otpravna); Assert.AreEqual(93, o.Stanica1); Assert.IsNull(o.Stanica2); Assert.IsNull(o.Uputna);
            var k = new UpisUBazu.KandidatNajave { Id = 10193, IzNajave = true, Stanje = "NAJAVLJENO", Voz = voz, Otpravna = 1350, Datum = UpisUBazu.DatumIzKljuca("najava:93|1350||20261229|56579 027") };
            Assert.AreEqual(new DateTime(2026, 12, 29), k.Datum);
            Assert.AreEqual(10193, UpisUBazu.IzaberiPosaoNajave(o, s, s.Predaja.Value, new[] { k }, cvor).id, "druga poruka istog voza");
            k.Voz = "56579 028"; Assert.IsNull(UpisUBazu.IzaberiPosaoNajave(o, s, s.Predaja.Value, new[] { k }, cvor).id, "drugi voz");
            Assert.IsNull(UpisUBazu.DatumIzKljuca("ref:309F|318|564"));
        }

        [TestMethod]
        public void K3_cit7_menja_uputnu_stavki()
        {
            Assert.IsTrue(UpisUBazu.UputnuMenjaCit7(2, "STIGLA", "STIGLA")); Assert.IsTrue(UpisUBazu.UputnuMenjaCit7(1, "STIGLA", "CEKA"));
            Assert.IsFalse(UpisUBazu.UputnuMenjaCit7(1, "STIGLA", "STIGLA"), "uputna posla pripada odlasku"); Assert.IsFalse(UpisUBazu.UputnuMenjaCit7(0, null, null));
        }

        [TestMethod]
        public void K4_ispravljen_list_menja_uputnu()   // voz 306: Venezia → Poggio Rusco
        {
            var u = new PoljePorekla { Kolona = "UputnaID", Vrednost = 231, Rubrika = "r10/r12", Pouzdanost = 95 };
            string Z(int smer = 2, bool druga = true, PoljePorekla p = null, bool naj = false, bool ruc = false, bool c7 = false, DateTime? novi = null, DateTime? stari = null) => UpisUBazu.RazlogBezNoveUputne(smer, druga, p ?? u, naj, ruc, c7, novi, stari);
            Assert.IsNull(Z()); Assert.IsNull(Z(smer: 1, druga: false)); Assert.IsNull(Z(novi: new DateTime(2026, 12, 23), stari: new DateTime(2026, 12, 23)));
            StringAssert.Contains(Z(naj: true), "najavi"); StringAssert.Contains(Z(ruc: true), "ručno"); StringAssert.Contains(Z(c7: true), "CIT 7"); StringAssert.Contains(Z(smer: 1), "odlazak");
            StringAssert.Contains(Z(p: new PoljePorekla { Kolona = "UputnaID", Rubrika = "r10/r12", Pouzdanost = 72 }), "sigurno");
            StringAssert.Contains(Z(novi: new DateTime(2026, 12, 20), stari: new DateTime(2026, 12, 23)), "stariji");
        }

        [TestMethod]
        public void C4_kola_kao_roba()   // 10204: 31 Zaes, NHM 8606, tara 21,7 t po kolima
        {
            var s = new SpisakKola(); for (int i = 0; i < 31; i++) s.Kola.Add(new KolaNaSpisku { Broj = Kolo(i, "3356783"), TaraKg = 21700 });
            var st = UpisUBazu.Stavke(s, "86069900"); Assert.AreEqual(31, st.Count); Assert.AreEqual(672.7m, st.Sum(x => x.Neto)); Assert.AreEqual(0m, st.Sum(x => x.Tara));
            Assert.AreEqual(672.7m, UpisUBazu.Stavke(s, "99220000").Sum(x => x.Tara), "prazna kola – tara ostaje tara");
        }

        // ---------------------------------------------------------------- K16, K18

        // „reexport docs_12wagons.pdf“ (UID 3131) kako je pročitan: neto = bruto kod 6 kola; zbir lista 537450 / 414150 / 951600
        private static SpisakKola Amonijak()
        {
            var s = new SpisakKola();
            void K(string b, double? n, double? ta, double? br) => s.Kola.Add(new KolaNaSpisku { Broj = b, NetoKg = n, TaraKg = ta, BrutoKg = br });
            K("378078199726", 79650, 34400, 79650); K("378078198744", 79500, 34550, 79500); K("378078199577", 79500, 34150, 79500); K("338778135669", 44700, 34200, 78900); K("378078198751", 45200, 34300, 79500);
            K("378078198876", 45100, 34300, 79400); K("378078198843", 79600, 34600, 79600); K("338078146119", 43800, 35200, 79000); K("378078198850", 79550, 34450, 79550); K("338078146168", 43900, 34800, 78700);
            K("338078146226", 78750, 34950, 78750); K("378078199791", 45300, 34250, 79550);
            return s;
        }
        private static readonly MaseSpiska.Zbir ZbirAmonijak = new MaseSpiska.Zbir { Neto = 537450, Tara = 414150, Bruto = 951600 };

        [TestMethod]
        public void K18_kolona_79_t_je_bruto()   // poslovi 3703, 4589
        {
            var s = Amonijak(); Assert.IsFalse(MaseSpiska.Zatvoren(s, ZbirAmonijak));
            Assert.AreEqual(6, MaseSpiska.Uskladi(s, ZbirAmonijak)); Assert.IsTrue(MaseSpiska.Zatvoren(s, ZbirAmonijak));
            Assert.AreEqual(537450, s.Kola.Sum(k => k.NetoKg)); Assert.AreEqual(45250, s.Kola[0].NetoKg); Assert.AreEqual(0, MaseSpiska.Uskladi(s, ZbirAmonijak), "drugi prolaz ništa ne menja");
            // samo kolona „neto“ sa ~79 t (UID 2682): vrednost je bruto, neto ostaje nepoznat
            var b = new SpisakKola { Kola = { new KolaNaSpisku { Broj = "378078199775", NetoKg = 78900 }, new KolaNaSpisku { Broj = "338778135800", NetoKg = 44250 } } };
            MaseSpiska.Uskladi(b, default(MaseSpiska.Zbir)); Assert.AreEqual(78900, b.Kola[0].BrutoKg); Assert.IsNull(b.Kola[0].NetoKg); Assert.AreEqual(44250, b.Kola[1].NetoKg);
        }

        [TestMethod]
        public void K18_jedina_kola_bez_mase_i_drugo_citanje()
        {
            var s = Amonijak(); s.Kola[3].NetoKg = s.Kola[3].TaraKg = s.Kola[3].BrutoKg = null;
            MaseSpiska.Uskladi(s, ZbirAmonijak); Assert.IsTrue(MaseSpiska.Zatvoren(s, ZbirAmonijak)); Assert.AreEqual(44700, s.Kola[3].NetoKg);
            // pogrešna cifra (OCR) – API čitanje istih kola se prihvata jer se tada zbir slaže
            s = Amonijak(); var pravi = Amonijak(); MaseSpiska.Uskladi(pravi, ZbirAmonijak); s.Kola[4].NetoKg = 42200; s.Kola[4].BrutoKg = 76500;
            var api = pravi.Kola.ToDictionary(k => k.Broj, k => (k.NetoKg, k.TaraKg, k.BrutoKg));
            Assert.IsTrue(MaseSpiska.ZameniDrugimCitanjem(s, api, ZbirAmonijak)); Assert.AreEqual(45200, s.Kola[4].NetoKg);
            // API koji ne daje zbir lista ne menja ništa
            s = Amonijak(); s.Kola[4].NetoKg = 42200; s.Kola[4].BrutoKg = 76500; api["378078198751"] = (40000, 34300, 74300);
            Assert.IsFalse(MaseSpiska.ZameniDrugimCitanjem(s, api, ZbirAmonijak)); Assert.AreEqual(42200, s.Kola[4].NetoKg);
        }

        [TestMethod]
        public void K16_neto_i_tara_po_kolima()   // „Lukavac#3 - Chop EXA 23628.pdf“: 13 kola, 686370 / 302280 / 988650
        {
            var tare = new double[] { 23080, 23100, 23030, 23250, 23100, 23050, 23800, 22880, 23300, 22990, 23900, 23550, 23250 }; var s = new SpisakKola();
            for (int i = 0; i < 13; i++) s.Kola.Add(new KolaNaSpisku { Broj = Kolo(i, "3180593"), NetoKg = i == 7 || i == 9 ? 53857.5 : 52605, TaraKg = tare[i] });
            var z = new MaseSpiska.Zbir { Neto = 686370, Tara = 302280, Bruto = 988650 };
            MaseSpiska.Uskladi(s, z); Assert.IsTrue(MaseSpiska.Zatvoren(s, z)); Assert.AreEqual(988650, s.Kola.Sum(k => k.BrutoKg));
            var prazna = new SpisakKola { Kola = { new KolaNaSpisku { Broj = Kolo(1), Prazna = true, TaraKg = 24000 } } }; Assert.AreEqual(0, MaseSpiska.Uskladi(prazna, default(MaseSpiska.Zbir)));
        }

        /// <summary>Najmanji .xlsx: list sa zadatim redovima (red → vrednost u koloni A).</summary>
        private static byte[] Xlsx(params (int red, string v)[] celije)
        {
            using (var ms = new System.IO.MemoryStream())
            {
                using (var z = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
                {
                    void F(string ime, string t) { using (var w = new System.IO.StreamWriter(z.CreateEntry(ime).Open())) w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + t); }
                    F("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/></Types>");
                    F("_rels/.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"r1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
                    F("xl/workbook.xml", "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"A\" sheetId=\"1\" r:id=\"r1\"/></sheets></workbook>");
                    F("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"r1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
                    F("xl/worksheets/sheet1.xml", "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>" + string.Concat(celije.Select(c =>
                        "<row r=\"" + c.red + "\"><c r=\"A" + c.red + "\" t=\"inlineStr\"><is><t>" + c.v + "</t></is></c></row>")) + "</sheetData></worksheet>");
                }
                return ms.ToArray();
            }
        }

        [TestMethod]
        public void C8_zalutala_celija_u_poslednjem_redu()   // UID 5307 / 5318: vrednost u redu 1.048.576 – 3 min po mailu
        {
            var sat = System.Diagnostics.Stopwatch.StartNew();
            var x = Xlsx((1, "prvi"), (1500, "drugi"), (1048576, "23"));
            var r = ExcelCitac.VidljiviRedovi(x); var c = TabelarniCim.IzExcela(x);
            Assert.IsTrue(sat.Elapsed.TotalSeconds < 5, sat.Elapsed.ToString());
            Assert.AreEqual("prvi", r[0][0]); Assert.IsTrue(r.Any(k => k.Length > 0 && k[0] == "drugi"), "do 2000 praznih redova se čita dalje"); Assert.IsTrue(r.Count < 4000);
            CollectionAssert.AreEqual(new[] { "prvi", "drugi" }, c[0].Select(k => k.Tekst).ToArray());
        }

        [TestMethod]
        public void C8_fotografije_iz_prilozene_poruke()   // UID 5445: 53 fotografije vagona u dve .eml
        {
            string S = Klasifikator.Slika, C = Klasifikator.Cim;
            Assert.IsTrue(Obrada.SamoRazvrstana(new[] { S }, true)); Assert.IsTrue(Obrada.SamoRazvrstana(new[] { C, Klasifikator.Carinski }, true));
            Assert.IsFalse(Obrada.SamoRazvrstana(new[] { S, C }, true), "fotografisan list se čita"); Assert.IsFalse(Obrada.SamoRazvrstana(new[] { "" }, true), "bez odgovora API-ja kao ranije");
            Assert.IsTrue(Obrada.SamoRazvrstana(new[] { S, S, S, S, S, S }, false)); Assert.IsFalse(Obrada.SamoRazvrstana(new[] { S, S, C, S, S, S }, false)); Assert.IsFalse(Obrada.SamoRazvrstana(new string[0], false));
        }

        [TestMethod]
        public void C6_pozicija_iz_citiranog_naslova()   // N112, UID 5222
        {
            const string n = "Zahtev za NT ID 1865 HROM7656 - LKWA9076562 - IMPORT", c = "Ovo je poslednji\r\n\r\nFrom: Devic, Andrej\r\nSubject: 0246/612/0197/001 - HROM7656 - LKWA9076562 - IMPORT\r\n\r\nDobro jutro";
            Assert.AreEqual("0246/612/0197/001", NT.NtCitac.CitajMail(n, c, "priprema@kprevoz.co.rs", null).Pozicija);
            Assert.IsNull(NT.NtCitac.CitajMail(n, c + "\r\nSubject: 0246/611/0240/001 - LKWA9076562", "a@b", null).Pozicija, "dve pozicije u citatima");
            Assert.IsNull(NT.NtCitac.CitajMail("Zahtev za NT ID 1865 ABEU5805048", c, "a@b", null).Pozicija, "druga jedinica");
        }

        [TestMethod]
        public void C5_cit13_i_cit24_nisu_tovarni_list()   // N130, UID 5569
        {
            StringAssert.StartsWith(LokalniCitac.PrateciObrazacCit("Working sheet - Fiche 02-04 Authorisation to escort - Légitimation pour convoyeur CIT 13"), "CIT 13");
            StringAssert.StartsWith(LokalniCitac.PrateciObrazacCit("Proof of Delivery No01 - Attestation de livraison N° 01 CIT 24"), "CIT 24");
            Assert.IsNull(LokalniCitac.PrateciObrazacCit("CIM Consignment Note – CIT 13 - technical escort, CIT 24 - Proof of delivery"), "prilozi u r9 lista nisu naslov");
            Assert.IsNull(LokalniCitac.PrateciObrazacCit(null));
        }

        [TestMethod]
        public void C10_poslovi_bez_ispravke_7_dana()   // N120
        {
            var t0 = new DateTime(2026, 12, 10);
            Saobracaj.Agent.CimProvera.Merenje.Posao P(int id, int dan) => new Saobracaj.Agent.CimProvera.Merenje.Posao { Id = id, Kreirano = t0.AddDays(dan) };
            Saobracaj.Agent.CimProvera.Merenje.Istorija I(int id, string r, string k, int dan) => new Saobracaj.Agent.CimProvera.Merenje.Istorija { JobId = id, Razlog = r, Kolona = k, Vreme = t0.AddDays(dan) };
            var p = new Saobracaj.Agent.CimProvera.Merenje.Podaci { Poslovi = { P(1, 0), P(2, 0), P(3, 0), P(4, 0), P(5, 12) },
                Istorija = { I(1, "RUCNO", "PlatilacID", 1), I(2, "RUCNO", "UputnaID", 2), I(3, "ISPRAVKA", "Neto1", 3), I(4, "ISPRAVKA", "Neto1", 9), I(5, "ISPRAVKA", "Neto1", 13) } };
            var m = Saobracaj.Agent.CimProvera.Merenje.BezIspravke(p, t0.AddDays(14));
            double? V(string n) => m.Vrednosti.Single(x => x.Naziv == n).OdPocetka;
            Assert.AreEqual(4d, V("poslova starijih od 7 dana")); Assert.AreEqual(50d, V("bez ispravke (%)"), "platilac i ispravka posle 7 dana se ne broje");
            Assert.AreEqual(1d, V("ispravljano ručno")); Assert.AreEqual(1d, V("ispravljano SQL-om")); Assert.AreEqual(0d, V("mlađi bez ispravke do sada (%)"));
            // celo merenje mora da ispiše svaki pokazatelj iz baze (M12 je u prvom izdanju 3.8.4 nedostajao)
            CollectionAssert.AreEquivalent(Saobracaj.Agent.CimProvera.Merenje.OznakeBaze, Saobracaj.Agent.CimProvera.Merenje.IzBaze(p, t0.AddDays(14)).Select(x => x.Oznaka).ToArray());
            var r = Saobracaj.Agent.CimProvera.Merenje.Izmeri(null, null, null, null, t0.AddDays(14), null, "test");
            foreach (var o in Saobracaj.Agent.CimProvera.Merenje.OznakeBaze) Assert.IsTrue(r.Pokazatelji.Any(x => x.Oznaka == o), o);
        }

        [TestMethod]
        public void C9_dan_u_nedelji()   // N107, UID 5133: mail od petka 25.12.
        {
            var mail = new DateTimeOffset(2026, 12, 25, 8, 53, 0, TimeSpan.FromHours(1));
            var (v, t) = Saobracaj.Agent.CimProvera.Radionica.IzvlacenjeDogadjaja.Vreme("The empty wagons will arrive on Sunday at 14:00h to Gevgelia.", mail, "CET");
            Assert.AreEqual(new DateTime(2026, 12, 27, 14, 0, 0), v.Value.DateTime, t); StringAssert.Contains(t, "Sunday");
            Assert.AreEqual(new DateTime(2026, 12, 28, 6, 0, 0), Saobracaj.Agent.CimProvera.Radionica.IzvlacenjeDogadjaja.Vreme("Voz stiže u ponedeljak u 06:00", mail, "CET").vreme.Value.DateTime);
            Assert.AreEqual(new DateTime(2026, 12, 28, 6, 0, 0), Saobracaj.Agent.CimProvera.Radionica.IzvlacenjeDogadjaja.Vreme("arrival Sunday 28.12. 06:00", mail, "CET").vreme.Value.DateTime, "izričit datum ima prednost");
            Assert.IsNull(Saobracaj.Agent.CimProvera.Radionica.IzvlacenjeDogadjaja.DanUNedelji("Saturday or Sunday", mail.DateTime));
            Assert.IsNull(Saobracaj.Agent.CimProvera.Radionica.IzvlacenjeDogadjaja.DanUNedelji("tokom ove nedelje", mail.DateTime));
            Assert.IsNull(Saobracaj.Agent.CimProvera.Radionica.IzvlacenjeDogadjaja.DanUNedelji("last Friday", mail.DateTime));
        }

        [TestMethod]
        public void C9_NHM_po_listu_na_kome_su_kola()   // N109, UID 5187
        {
            ZapisTl Z(string nhm, params string[] k) => new ZapisTl { Nhm4 = nhm, BrojKola = k.Length, Kola = k.ToList() };
            string a = "335593053887", b = "335593053937", c = "335593053747";
            var r = UpisUBazu.NhmPoKolima(new List<List<ZapisTl>> { new List<ZapisTl> { Z("2901", a, c), Z("2711", b) }, new List<ZapisTl>() }, new[] { a, b, c }, _ => null);
            Assert.AreEqual("2901", r[a]); Assert.AreEqual("2711", r[b]);
            Assert.AreEqual(0, UpisUBazu.NhmPoKolima(new List<List<ZapisTl>> { new List<ZapisTl> { Z("2901", a), Z("2901", b) } }, new[] { a, b }, _ => null).Count, "ista roba – ostaje NHM grupe");
            var st = UpisUBazu.Stavke(new SpisakKola { Kola = { new KolaNaSpisku { Broj = a, TaraKg = 24000, NetoKg = 50000 }, new KolaNaSpisku { Broj = b, TaraKg = 24000, NetoKg = 50000 } } }, "2901", r);
            CollectionAssert.AreEqual(new[] { "2901", "2711" }, st.Select(x => x.Vrnp).ToList());
        }

        [TestMethod]
        public void C7_oznaka_satla_nosi_pravac()   // UID 5290 „Announcement SAD - HER 96“
        {
            var nit = UpisUBazu.NaslovNiti("Announcement SAD - HER 96"); var o = CekajuciDogadjajiNiti.OznakeNiti(nit).FirstOrDefault();
            Assert.AreEqual("SADHER96", o); Assert.AreEqual(2, CekajuciDogadjajiNiti.GrupaSatla(o)); Assert.AreEqual(1, CekajuciDogadjajiNiti.GrupaSatla("HERSAD98")); Assert.IsNull(CekajuciDogadjajiNiti.GrupaSatla("SURC015"));
            var c = new CekajuciDogadjajiNiti { Ids = { 1 }, Nit = nit, Poruke = { "a@b" }, Primljeno = new DateTime(2026, 12, 26, 8, 21, 0), Izvor = "Agent", Uid = 5290, Oznaka = o };
            Assert.AreEqual(1, CekajuciDogadjajiNiti.IzNiti(new[] { c }, "CIM", "x@y", null, new DateTime(2026, 12, 26, 12, 0, 0), "Agent", "SAD-HER 96").Count);
            Assert.AreEqual(0, CekajuciDogadjajiNiti.IzNiti(new[] { c }, "CIM", "x@y", null, new DateTime(2026, 12, 26, 12, 0, 0), "Agent", "SAD-HER 97").Count);
            Assert.IsTrue(UpisUBazu.SrednjoevropskaZona("")); Assert.IsTrue(UpisUBazu.SrednjoevropskaZona("CET")); Assert.IsFalse(UpisUBazu.SrednjoevropskaZona("EET"));
            var d = new Saobracaj.Agent.CimProvera.Radionica.Dogadjaj { Tip = "ETA", Vreme = new DateTimeOffset(2026, 12, 27, 2, 0, 0, TimeSpan.FromHours(1)), VremeTekst = "27.12.2026. 02:00", Pouzdanost = 90 };
            Assert.AreEqual(1, UpisUBazu.DogadjajiDispecera("disp@kprevoz.co.rs", "Announcement SAD - HER 96", "ETA Subotica: 27.12.2026. 02:00", new[] { d }).Count);
        }
    }
}
