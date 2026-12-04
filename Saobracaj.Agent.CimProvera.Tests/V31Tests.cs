using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Radionica;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.1 – ispravke iz PROMPT_v3.0.6 (tačke 1–5), stanice iz planiranje.OP_Stanice, izlaz agenta (analiza, paket), API (isključeno), nulta tačka.
    /// Primeri su iz kruga 1 testiranja (IZVESTAJ_Testiranje_krug1_20-11.md, UID = NNN iz _Analiza\3.0.5).
    /// </summary>
    [TestClass]
    public class V31Tests
    {
        private static PravilaSkup pravila;

        [ClassInitialize]
        public static void Init(TestContext _)
        {
            var put = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pravila", "cim_validation_rules.json");
            pravila = PravilaSkup.IzTeksta(File.ReadAllText(put), put);
        }

        // ------------------------------------------------------------------ odluke 1.1, 1.2

        [TestMethod]
        public void R62_predlog_oblika_1_1()
        {
            Assert.AreEqual("72 240036 3212 16140-0", Provere.PredlogR62(new Identifikacija { Zemlja = "72", Stanica = "240036", Preduzece = "3212", Broj = "161400" }));
            Assert.AreEqual("53 810168 3414 09254-2", Provere.PredlogR62(new Identifikacija { Zemlja = "53", Stanica = "810168", Preduzece = "3414", Broj = "092542" }));
            Assert.AreEqual("72 240036 XXXX XXXXX-X", Provere.PredlogR62(new Identifikacija { Zemlja = "72", Stanica = "240036" }));
            Assert.AreEqual("80 101287 3127 HER-SAD82", Provere.PredlogR62(new Identifikacija { Zemlja = "80", Stanica = "101287", Preduzece = "3127", Broj = "HER-SAD82" }));
        }

        [TestMethod]
        public void Zemlja_punim_nazivom_je_zemlja_1_2()
        {
            Assert.AreEqual("BY", Zemlje.Iso(Zemlje.Nadji("LLC \"ZapadTransExpedition\", 225035,\nRepublic of Belarus, Brest region, Brest")));
            Assert.AreEqual("RU", Zemlje.Iso("Russian Federation"));
            Assert.AreEqual("ME", Zemlje.Iso(Zemlje.Nadji("Industrijski kolosek luke Bar\nBAR MONTENEGRO")));
        }

        // ------------------------------------------------------------------ 2. klasifikacija i odgovor

        [TestMethod]
        public void Mail_od_nas_i_izvestaj_bez_gresaka_su_interni_2_5_i_1_6()
        {
            var c = new CimList();
            var rl = new RezultatLista { Cim = c, Dokument = new Dokument { Fajl = "x.pdf" }, Oznaka = "x.pdf" };
            rl.Nalazi.Add(new Nalaz { Pravilo = "R1-ISO", Rubrika = "1", Tezina = Tezina.Upozorenje, TezinaPravila = Tezina.Upozorenje });
            var r = new RezultatProvere { Listovi = { rl } };
            Assert.AreEqual(Izvestaj.RazlogBezGresaka, Izvestaj.RazlogInternog(r, pravila), "samo napomene – pošiljaocu ništa");
            rl.Nalazi.Add(new Nalaz { Pravilo = "R9", Rubrika = "9", Tezina = Tezina.Greska, TezinaPravila = Tezina.Greska });
            Assert.IsNull(Izvestaj.RazlogInternog(r, pravila), "greška od spoljnog pošiljaoca – izveštaj pošiljaocu");
            r.InterniPosiljalac = true;
            Assert.AreEqual(Izvestaj.RazlogNas, Izvestaj.RazlogInternog(r, pravila), "mail od priprema@ – samo interno (UID 040)");
            StringAssert.StartsWith(Izvestaj.Naslov(r, pravila, false), "[INTERNO] Mail od KP");
        }

        [TestMethod]
        public void Posiljka_van_Srbije_nije_KP_2_3()
        {
            // UID 021: PKP Cargo Werbkowice → Buzău preko SK i HU
            var c = new CimList
            {
                R13 = new ListaRubrika { Tekst = "PKP CARGO S.A. 2151; ZSSK CARGO 2156; RAIL CARGO HUNGARIA 2155; CFR MARFA 2153", Status = StatusRubrike.Popunjeno },
                R57 = new PrevozniciRubrika { Tekst = "PL 2151 PKP CARGO\nSK 2156\nHU 2155 Hidasnemeti\nRO 2153 Buzau", Status = StatusRubrike.Popunjeno },
                R62 = new Identifikacija { Zemlja = "51", Stanica = "066142", Preduzece = "2151", Broj = "50296-3" },
                R16 = new Preuzimanje { Tekst = "Werbkowice", Mesto = "Werbkowice" },
                R10 = new MestoIsporuke { Tekst = "Buzau Romania", Stanica = "Buzau" },
            };
            Assert.IsFalse(Provere.KpPosiljka(c));
            c.R57.Tekst += "\nRS: 3212 KP Subotica gr. – Dimitrovgrad gr.";
            Assert.IsTrue(Provere.KpPosiljka(c));
            Assert.IsTrue(Provere.SrbijaUTekstu("Frachtzahler SRB: Panšped"));
            Assert.IsTrue(Provere.SrbijaUTekstu("72 16502-1 Ruma"));
        }

        // ------------------------------------------------------------------ 3. lažni nalazi

        [TestMethod]
        public void R9_wagon_list_sa_OCR_greskom_3_1()
        {
            foreach (var t in new[] { "1. list\n2. T1", "…Wagon list", "gon list, JCI", "list CIT 23", "1. Wagon list, 2. T1 Document", "výkaz vozňov", "spisak kola" })
                Assert.IsTrue(Provere.SpisakOcr(Provere.N(t)), t);
            foreach (var t in new[] { "Dodatni list", "Packing list", "Faktura, EUR.1" })
                Assert.IsFalse(Provere.SpisakOcr(Provere.N(t)), t);
            // stroga provera „Pominje“ (za ostale tipove) ostaje: „list“ sam nije spisak
            Assert.IsTrue(Provere.Pominje("1. Wagon list, 2. T1 Document", TipDokumenta.SpisakKola));
            Assert.IsFalse(Provere.Pominje("Dodatni list", TipDokumenta.SpisakKola));
            Assert.IsTrue(Provere.UpucujeNaSpisak("Vidi spisak kola CIT 23"));
            Assert.IsTrue(Provere.UpucujeNaSpisak("see list"));
            Assert.IsTrue(Provere.UpucujeNaSpisak("siehe Wagenliste"));
        }

        [TestMethod]
        public void Donji_red_r62_iz_r29_3_3()
        {
            // UID 026 (PSP Cargo): r29 „3414, 092542“ je donji red r62
            var c = new CimList
            {
                R29 = new MestoDatum { Tekst = "3414,   092542", Status = StatusRubrike.Popunjeno, Pouzdanost = 0.8 },
                R62 = new Identifikacija { Zemlja = "53", Stanica = "810168", Tekst = "53 810168", Status = StatusRubrike.Popunjeno },
            };
            CimParser.DonjiRedR62IzR29(c);
            Assert.AreEqual("3414", c.R62.Preduzece);
            Assert.AreEqual("092542", c.R62.Broj);
            Assert.AreEqual(StatusRubrike.Necitljivo, c.R29.Status, "r29 nije pročitana – nema greške „mesto/datum“");
            // pravo mesto i datum se ne diraju
            var d = new CimList { R29 = new MestoDatum { Tekst = "Futog, 16.11.2026.", Status = StatusRubrike.Popunjeno }, R62 = new Identifikacija { Zemlja = "72", Stanica = "240036" } };
            CimParser.DonjiRedR62IzR29(d);
            Assert.AreEqual("", d.R62.Preduzece ?? "");
            Assert.AreEqual(StatusRubrike.Popunjeno, d.R29.Status);
        }

        [TestMethod]
        public void Platitelj_u_RS_za_KP_3212_3_5()
        {
            // UID 013: „Platitelj u RS za KP 3212: Panšped doo“
            var a = Provere.AnalizirajR7("Platitelj u RS za KP 3212: Panšped doo", pravila.Kp).ZaSrbiju.ToList();
            Assert.AreEqual(1, a.Count, "platilac za SRB je prepoznat");
            StringAssert.Contains(a[0].Naziv, "Panšped");
            Assert.IsFalse(a[0].Kp);
            Assert.IsTrue(Provere.AnalizirajR7("Plátce SRB: Lokomotiva d.o.o.", pravila.Kp).ZaSrbiju.Any());
        }

        [TestMethod]
        public void Ponuda_KP_donja_crta_i_godina_3_6_i_4_9()
        {
            // UID 049: „Payer for Serbian stretch is Lokomotiva d.o.o. KP_9343“
            var (o, b, _) = Provere.BrojPonude("Payer for Serbian stretch is Lokomotiva d.o.o. KP_9343");
            Assert.AreEqual(9343, b); Assert.AreEqual("9343", o);
            Assert.IsNull(Provere.BrojPonude("KP 2026; SRB: KP UIC 3212").broj, "„KP 2026“ i UIC 3212 nisu ponuda");
            Assert.IsFalse(PosaoIzDokumenata.JeBrojPonude("2026"));
            Assert.IsFalse(PosaoIzDokumenata.JeBrojPonude("3212"));
            Assert.IsTrue(PosaoIzDokumenata.JeBrojPonude("8926"));
            Assert.IsTrue(PosaoIzDokumenata.JeBrojPonude("42-0003-26"));
        }

        [TestMethod]
        public void UN_broj_posle_cifre_3_7()
        {
            // UID 047: „50UN 1942 AZOTAN AMONU 5.1 III“
            Assert.AreEqual("1942", Provere.UnBroj("50UN 1942 AZOTAN AMONU 5.1 III"));
            Assert.AreEqual("1005", Provere.UnBroj("UN 1005 AMONIJAK"));
            Assert.IsNull(Provere.UnBroj("FUNKCIJA 1234"), "UN unutar reči nije oznaka");
        }

        // ------------------------------------------------------------------ 4. upis poslova

        [TestMethod]
        public void Kopije_bez_kola_i_uputne_se_ne_sabiraju_4_1()
        {
            // UID 044: 004NISBAR26 tri puta, r62 nečitka, kola na dodatnom listu, uputna Bar nije nađena
            ListPosla L(string kljuc)
            {
                var p = new PodaciPosla { KljucPosiljke = kljuc, NetoKg = 1304900, TaraKg = 436500, BrutoKg = 1741400, BrojOtpravljanja = "" };
                p.V["OtpravnaID"] = 225;
                return new ListPosla { P = p, Oznaka = kljuc };
            }
            var spojeni = UpisUBazu.SpojiKopije(new List<ListPosla> { L("ref:O04NISBAR26|225|"), L("list:a"), L("list:b") });
            Assert.AreEqual(1, spojeni.Count, "tri primerka su jedan list – mase se ne sabiraju (2609,8 → 1304,9)");
            Assert.AreEqual(3, spojeni[0].Kopija);
        }

        [TestMethod]
        public void Referenca_cela_O_nula_naslov_r7_4_10()
        {
            Assert.AreEqual("SAD-HER 81", PosaoIzDokumenata.Oznaka("SAD-HER 81"));
            Assert.AreEqual("004NISBAR26", PosaoIzDokumenata.OcrNula("O04NISBAR26"));
            Assert.AreEqual("HER-SAD 82", PosaoIzDokumenata.OznakaVozaIzNaslova("Aviso: 45685/19 / HER-SAD 82"));
            Assert.AreEqual("HER-SAD 83", PosaoIzDokumenata.OznakaVozaIzNaslova("Herne nach NoviSad, (HER-SAD83)"));
            Assert.IsNotNull(PosaoIzDokumenata.NijeReferenca("Falcon CZ 5287", "Falcon CZ 5287; SK: Falcon", new CimList()), "tekst izjave iz r7 nije referenca");
        }

        private static Poklapanje Pk() => new Poklapanje(new Sifarnici().Pripremi());

        [TestMethod]
        public void Prazna_kola_bruto_je_tara_4_4()
        {
            // CUV 18 praznih kola: na spisku samo tara
            var s = new SpisakKola();
            for (int i = 0; i < 3; i++) s.Kola.Add(new KolaNaSpisku { Broj = "3156529" + i + "00" + i, Prazna = true, TaraKg = 21600 });
            var p = PosaoIzDokumenata.IzSpiska(s, Pk(), "", "spisak.xlsx");
            Assert.AreEqual(0m, p.V["Neto1"]);
            Assert.AreEqual(64.8m, p.V["Tara1"]);
            Assert.AreEqual(64.8m, p.V["Bruto1"], "bruto = tara (ne 0, ne dvostruko)");
        }

        [TestMethod]
        public void Spisak_kome_fali_tara_je_nepotpun_4_3()
        {
            var s = new SpisakKola();
            for (int i = 0; i < 10; i++) s.Kola.Add(new KolaNaSpisku { Broj = "33555330" + i.ToString("000") + "0", NetoKg = 56000, TaraKg = i < 9 ? 21700 : (double?)null, Nhm = "252010" });
            var p = PosaoIzDokumenata.IzSpiska(s, Pk(), "", "spisak.pdf");
            Assert.IsTrue(p.SpisakNepotpun, "kola bez tare – spisak nije potpun (gips, 1037)");
            StringAssert.Contains(p.OpisNepotpunog, "1 od 10");
        }

        [TestMethod]
        public void CIT7_primalac_samo_naziv_i_adresa_4_14()
        {
            var t = UpisUBazu.NazivIAdresa("Primalac (ime, adresa)\nBORSARI E&C SRL\nVia De Mezzo 114, 41015 Nonantola\nПрималац\njjj | | |");
            StringAssert.StartsWith(t, "BORSARI E&C SRL");
            StringAssert.Contains(t, "Nonantola");
            Assert.IsFalse(t.Contains("Primalac") || t.Contains("Прималац") || t.Contains("|"), t);
        }

        // ------------------------------------------------------------------ 5. događaji

        private static Dogadjaj Prvi(string telo, string tip, string domen = "kprevoz.co.rs") =>
            IzvlacenjeDogadjaja.Izvuci("", telo, new DateTimeOffset(2026, 11, 18, 7, 51, 0, TimeSpan.FromHours(1)), domen).FirstOrDefault(d => d.Tip == tip);

        [TestMethod]
        public void Vreme_se_ne_gubi_5_1()
        {
            var a = Prvi("Current position: Novi Sad station, ETA Subotica: 18.11.2026. 10:00", "ETA");
            Assert.IsNotNull(a); Assert.AreEqual(10, a.Vreme.Value.Hour, a.VremeTekst);
            var b = Prvi("ETA Hidasnemeti on 20.11.2026 at approx. 22:00", "ETA", "pkp.pl");
            Assert.IsNotNull(b); Assert.AreEqual(22, b.Vreme.Value.Hour, b.VremeTekst);
            var c = Prvi("A 45685/19 / HER-SAD 82 / vonat várható érkezési ideje Szabadka\n2026.11.20.-án / 10:00", "ETA", "crw.sk");
            Assert.IsNotNull(c); Assert.AreEqual(10, c.Vreme.Value.Hour, c.VremeTekst);
            Assert.AreEqual("Subotica", c.MestoTekst, "Szabadka = Subotica (5.2)");
        }

        [TestMethod]
        public void Raspon_i_late_reply_5_3_i_5_4()
        {
            // v3.3.0 (I): raspon „19/20.11. evening/night“ nema sat – ETA se ne upisuje
            Assert.IsNull(Prvi("In this case, ETA Vrsac: 19/20.11.2026 evening/night.", "ETA", "pspcargo.ro"));
            Assert.IsNull(Prvi("Sorry for the late replay.", "KASNJENJE", "pspcargo.ro"), "kasni odgovor nije kašnjenje voza");
            Assert.IsNotNull(Prvi("The train is late, 3 hours delay.", "KASNJENJE", "pspcargo.ro"));
        }

        // ------------------------------------------------------------------ stanice iz OP_Stanice (DOPUNA_v3.1_OP_Stanice)

        private static Poklapanje PkOp()
        {
            var s = new Sifarnici();
            s.Stanice.Add(new StanicaZapis { Id = 329, Opis = "Subotica gr.", Granicna = true, Kod = "234997", Uic = "7223499", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 328, Opis = "Subotica", Kod = "234500", Uic = "7223450", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 382, Opis = "Šid gr.", Granicna = true, Kod = "165175", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 52, Opis = "Bogojevo gr.", Granicna = true, Kod = "254714", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 27, Opis = "Bar", Kod = "310805", Drzava = "MNE" });
            s.Stanice.Add(new StanicaZapis { Id = 759, Opis = "Barajevo", Kod = "152033", Drzava = "SRB" });
            s.Sinonimi.Add(new SinonimZapis { Tip = "GRANICA", Tekst = "KELEBIA", CiljniId = 329 });
            return new Poklapanje(s.Pripremi());
        }

        [TestMethod]
        public void Stanice_OP_UIC_kratak_naziv_i_HR()
        {
            var pk = PkOp();
            Assert.AreEqual(329, pk.Stanica("", "72 23499").Id, "UIC iz OP_Stanice (72 + 5 cifara)");
            Assert.AreEqual(27, pk.Stanica("Industrijski kolosek luke Bar\nBAR MONTENEGRO", null, "MONTENEGRO").Id, "Bar (MNE) – kratak naziv uz državu");
            Assert.AreEqual(329, pk.Granica("via Kelebia").Id);
            var hr = pk.Granica("", "HR");
            Assert.IsNull(hr.Id, "HR samo po zemlji se ne pogađa");
            StringAssert.Contains(hr.Kandidati, "382"); StringAssert.Contains(hr.Kandidati, "52");
            Assert.AreEqual("BA", Sifarnici.DrzavaStanice("BiH"));
            Assert.AreEqual("SI", Sifarnici.DrzavaStanice("SLO"));
            Assert.AreEqual("", Sifarnici.DrzavaStanice("*"));
        }

        // ------------------------------------------------------------------ 6. uvoz .msg / svaki mail dobija ishod

        [TestMethod]
        public void Adresa_iz_msg_sa_zagradom_6_1()
        {
            Assert.AreEqual("disp@kprevoz.co.rs", UvozPoruka.Adresa("Dispečer", "(disp@kprevoz.co.rs").Address);
            Assert.AreEqual("milos.cpajak@kprevoz.co.rs", UvozPoruka.Adresa("", "'milos.cpajak@kprevoz.co.rs'").Address);
            Assert.IsNull(UvozPoruka.Adresa("bez adrese", "/O=EXCHANGELABS/OU=…/CN=RECIPIENTS"));
        }

        [TestMethod]
        public void Ulazni_fajlovi_preskacu_foldere_sa_donjom_crtom()
        {
            var d = Path.Combine(Path.GetTempPath(), "cimprovera-v31-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(d, "_Analiza")); Directory.CreateDirectory(Path.Combine(d, "_Sacuvano_iz_radionice")); Directory.CreateDirectory(Path.Combine(d, "dodatno"));
            try
            {
                File.WriteAllText(Path.Combine(d, "a.msg"), "x"); File.WriteAllText(Path.Combine(d, "_Analiza", "b.eml"), "x");
                File.WriteAllText(Path.Combine(d, "_Sacuvano_iz_radionice", "c.eml"), "x"); File.WriteAllText(Path.Combine(d, "dodatno", "d.eml"), "x");
                var neuvezeni = new List<(string, string)>();
                var f = ProveraFoldera.UlazniFajlovi(new[] { d, Path.Combine(d, "nema.msg") }, neuvezeni).Select(Path.GetFileName).ToList();
                CollectionAssert.AreEquivalent(new[] { "a.msg", "d.eml" }, f);
                Assert.AreEqual(1, neuvezeni.Count, "nepostojeći fajl dobija ishod „ne postoji“");
            }
            finally { Directory.Delete(d, true); }
        }

        // ------------------------------------------------------------------ tačka 4: izlaz agenta i paket za Claude

        [TestMethod]
        public void Folder_analize_agenta_isti_naslov_drugi_folder()
        {
            var k = Path.Combine(Path.GetTempPath(), "cimprovera-an-" + Guid.NewGuid().ToString("N"));
            try
            {
                var dan = new DateTime(2026, 11, 24);
                var f1 = AgentAnaliza.FolderMaila(k, dan, "INBOX", 901, "RE: Status najave", new DateTimeOffset(2026, 11, 24, 9, 40, 0, TimeSpan.Zero));
                Directory.CreateDirectory(f1);
                File.WriteAllText(Path.Combine(f1, "rezultat.json"), "{\"poruka\":{\"uid\":901,\"folder\":\"INBOX\"}}");
                var f2 = AgentAnaliza.FolderMaila(k, dan, "INBOX", 902, "RE: Status najave", new DateTimeOffset(2026, 11, 24, 13, 55, 0, TimeSpan.Zero));
                Assert.AreNotEqual(f1, f2, "isti naslov nikad ne pregazi drugi mail");
                StringAssert.StartsWith(Path.GetFileName(f2), "002_");
                Assert.AreEqual(f1, AgentAnaliza.FolderMaila(k, dan, "INBOX", 901, "RE: Status najave", DateTimeOffset.Now), "ponovni pokušaj istog maila – isti folder");
            }
            finally { if (Directory.Exists(k)) Directory.Delete(k, true); }
        }

        [TestMethod]
        public void Paket_za_Claude_bez_tajni_i_originali_do_granice()
        {
            var k = Path.Combine(Path.GetTempPath(), "cimprovera-pk-" + Guid.NewGuid().ToString("N"));
            try
            {
                var mail = Path.Combine(k, "2026-11-24", "001_0940_RE_ Status najave");
                Directory.CreateDirectory(mail);
                File.WriteAllText(Path.Combine(mail, "ANALIZA.md"), "# 001");
                File.WriteAllText(Path.Combine(mail, "log.txt"), "Data Source=server;Password=x");   // oblik connection string-a – izostavlja se
                var m = new MimeKit.MimeMessage(); m.Subject = "x";
                var b = new MimeKit.BodyBuilder { TextBody = "telo" };
                b.Attachments.Add("CIM.pdf", Encoding.ASCII.GetBytes("%PDF-1.4 " + new string('x', 2000)));
                m.Body = b.ToMessageBody();
                var eml = Path.Combine(k, "1.eml"); m.WriteTo(eml);
                var zip = Path.Combine(k, "p.zip");
                PaketClaude.Napravi(zip, "test", new[] { mail }, null, _ => eml);
                using (var z = ZipFile.OpenRead(zip))
                {
                    var imena = z.Entries.Select(e => e.FullName).ToList();
                    Assert.IsTrue(imena.Any(x => x.EndsWith("/originali/CIM.pdf")), string.Join(", ", imena));
                    Assert.IsFalse(imena.Any(x => x.EndsWith("log.txt")), "fajl sa connection string-om nije u paketu");
                }
                var nap = PaketClaude.Napravi(zip, "test", new[] { mail }, null, _ => eml, max: 100);
                Assert.IsTrue(nap.Any(x => x.Contains("originali nisu u paketu")));
                using (var z = ZipFile.OpenRead(zip)) Assert.IsTrue(z.Entries.Any(e => e.FullName == "ORIGINALI_NISU_U_PAKETU.md"));
            }
            finally { if (Directory.Exists(k)) Directory.Delete(k, true); }
        }

        // ------------------------------------------------------------------ tačka 5: API (isključeno)

        private sealed class LazniKlijent : IApiKlijent
        {
            public int Poziva;
            public ApiOdgovor Procitaj(byte[] png, string sistem, string uputstvo, string model)
            {
                Poziva++;
                return new ApiOdgovor { Tekst = "{\"vrsta\":\"cim\",\"pouzdanost_vrste\":0.95,\"rubrike\":{\"r62\":{\"vrednost\":\"72 24003-5 3212 16140-0\",\"citat\":\"72 240035 3212 16140-0\",\"pouzdanost\":0.9},\"r21\":{\"vrednost\":\"33 84 0764 340-5\",\"citat\":\"\",\"pouzdanost\":0.4}}}", Ulaz = 1500, Izlaz = 300 };
            }
        }

        [TestMethod]
        public void API_iskljucen_podrazumevano_kes_limit_i_provera()
        {
            var st = Path.Combine(Path.GetTempPath(), "cimprovera-api-" + Guid.NewGuid().ToString("N"));
            try
            {
                var cfg = new AgentConfig { StanjeFolder = st };
                var kl = new LazniKlijent();
                var api = new CitanjeApi(cfg, null, kl);
                Assert.IsFalse(api.Spreman, "podrazumevano isključeno");
                Assert.IsNull(api.Procitaj(new byte[] { 1, 2, 3 }, "str. 1"));
                Assert.AreEqual(0, kl.Poziva);
                cfg.CitanjeApi = true; cfg.ApiKljuc = "test"; cfg.ApiDnevniLimitStrana = 1;
                var s1 = api.Procitaj(new byte[] { 1, 2, 3 }, "str. 1");
                Assert.IsNotNull(s1); Assert.AreEqual(1, kl.Poziva);
                Assert.IsTrue(s1.Rubrike["62"].ImaDokaz); Assert.IsFalse(s1.Rubrike["21"].ImaDokaz, "vrednost bez citata nije dokaz");
                Assert.IsTrue(api.Procitaj(new byte[] { 1, 2, 3 }, "str. 1").IzKesa, "ista strana se ne šalje dvaput");
                Assert.IsNull(api.Procitaj(new byte[] { 9 }, "str. 2"), "dnevni limit – lokalni OCR");
                Assert.IsTrue(api.Interno.Any(x => x.Contains("limit")));
                Assert.AreEqual(1, kl.Poziva);
                var (strana, ulaz, izlaz) = CitanjeApi.Brojac(st, DateTime.Today);
                Assert.AreEqual(1, strana); Assert.AreEqual(1500, ulaz); Assert.AreEqual(300, izlaz);
                Assert.IsTrue(CitanjeApi.TrebaPoslati(TipDokumenta.Cim, 0.71, false, false));
                Assert.IsFalse(CitanjeApi.TrebaPoslati(TipDokumenta.Cim, 0.92, false, false));
                Assert.IsFalse(CitanjeApi.TrebaPoslati(TipDokumenta.Faktura, 0.5, false, false));
                var nes = CitanjeApi.Proveri(s1, null);
                Assert.IsTrue(nes.Any(x => x.Contains("r62")), "kontrolna cifra stanice 24003-5 nije ispravna (ispravno je 24003-6) → INTERNO");
            }
            finally { if (Directory.Exists(st)) Directory.Delete(st, true); }
        }

        // ------------------------------------------------------------------ tačka 6.2: nulta tačka = poslednji UID pre prosleđivanja

        [TestMethod]
        public void Nulta_tacka_do_UID_pre_prosledjivanja()
        {
            var izv = "Arhiva D:\\x\\arhiva – " + DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm zzz") + "\n"
                    + "Sanduče (samo čitanje, bez slanja):\n"
                    + "  INBOX (UIDVALIDITY 1794489150): na serveru 905 poruka, 1050.0 MB, UID 1–905; prilozi PRIMER: 98.0 MB u 80 poruka; za arhivu (od početne tačke): 905, poslednji UID 905; rupe (nema u arhivi): nema\n";
            var indeks = Enumerable.Range(1, 905).Select(u => new Mail.ZapisArhive { Folder = "INBOX", Uid = u, UidValidity = 1794489150 }).ToList();
            var r = NultaTackaArhive.Izracunaj(izv, indeks, DateTimeOffset.Now, TimeSpan.FromMinutes(30), "INBOX", 899);
            Assert.IsTrue(r.Ispravan, string.Join("; ", r.Greske));
            Assert.AreEqual(899, r.Uid["INBOX"], "poruke 900–905 stigle posle uključivanja prosleđivanja – obrađuju se");
            Assert.AreEqual(905, NultaTackaArhive.Izracunaj(izv, indeks, DateTimeOffset.Now, TimeSpan.FromMinutes(30), "INBOX").Uid["INBOX"]);
        }

        // ------------------------------------------------------------------ regresija iz sačuvanih radnih prostora (bez ličnih podataka u repou)

        internal static string Sacuvano(string prostor) =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Testiranje", "_Sacuvano_iz_radionice", prostor);

        [TestMethod]
        public void Xlsm_skriveni_listovi_se_ne_citaju_4_2()
        {
            // UID 040: „CIT23 NHM 1001 Carpinis (public) - Busca.xlsm“ – skriveni listovi „DB“ (1 962 kola) i „Foglio1“ (1 647 kola)
            var poruke = Path.Combine(Sacuvano("Testiranje"), "poruke");
            var eml = Directory.Exists(poruke) ? Directory.GetFiles(poruke, "*Dokumenatcija za predaju ID 1650*.eml").FirstOrDefault() : null;
            if (eml == null) Assert.Inconclusive("nema sačuvanog maila 040 (" + poruke + ")");
            var m = MimeKit.MimeMessage.Load(eml);
            var x = Prilozi.Raspakivanje.PriloziMaila(m).First(p => p.ime.EndsWith(".xlsm", StringComparison.OrdinalIgnoreCase));
            var dok = Prilozi.ExcelCitac.Procitaj(new Prilozi.Prilog { Naziv = x.ime, Sadrzaj = x.sadrzaj, Vrsta = Prilozi.VrstaPriloga.Excel }, pravila.Kp);
            var kola = dok.Where(d => d.Spisak.Count > 0).SelectMany(d => d.Spisak[0].Kola).Select(k => k.Broj).Distinct().Count();
            Assert.AreEqual(28, kola, "samo vidljiv list CIT23 (28 kola), ne 1823");
        }
    }
}
