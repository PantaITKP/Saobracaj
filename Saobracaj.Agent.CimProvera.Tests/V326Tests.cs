using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MimeKit;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Radionica;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.2.6 (PROMPT_v3.2.6, rad agenta 27–28.11.): A – CMR nije CIM, B – minimum za otvaranje posla i stanica iz približnog imena, C – phishing sa lažnim
    /// pošiljaocem iz našeg domena, D – KOLA_ISKLJUCENA samo uz broj kola, E – dupli događaji iz iste vesti, F – SQL korak skripte za postavljanje.
    /// </summary>
    [TestClass]
    public class V326Tests
    {
        private static readonly DateTimeOffset Mail27 = new DateTimeOffset(2026, 11, 27, 19, 30, 0, TimeSpan.Zero);
        private const string UlazG2 = @"C:\Users\Stefan\Desktop\Testiranje\_Provera_3.2\_ulaz_3.2.6_G2\";

        // ------------------------------------------------------------------------------------------- A

        /// <summary>Tekst strane 1 „4255_001.pdf“ (UID 1305, OCR) – INEOS „Lieferschein“ sa poljima CMR-a.</summary>
        private const string Cmr1305 = "Lieferschein 1/2 INEOS INEOS Manufacturing Deutschland GmbH 930029205 Absender Warenempfänger End Customer PO: Recipient Sender "
            + "Destinataire de la marchandise Ineos Order nr.: TETRA PAK PRODUCTION D O O OBILAZNI PUT BB 32300 GORNJI MILANOVAC SERBIA Erwarteter Anlieferungstermin "
            + "Versandort/Lager Frachtbriefempfänger Place of dispatch/Warehouse Recipient of Consignment Note Date of delivery Lieu de prise en charge Destinataire du CMR "
            + "Date de livraison 07.12.2026 Frankaturtexte Frachtführer VAN DEN BOSCH TRANSPORTEN BV Carrier Incoterms Transporteur HOOGVEN 10,5469 EM ERP NETHERLANDS "
            + "DAP GORNJI MILANOVAC (Delivered At Place) Container ABEU 580714-3 Net weight: 26.940,000 KG Gross weight: 26.940,000 KG";

        [TestMethod]
        public void A_CMR_strana_je_CMR_ne_CIM()
        {
            Assert.IsNotNull(LokalniCitac.CmrZnaci(Cmr1305, "Lieferschein 1/2 INEOS"));
            Assert.IsNotNull(LokalniCitac.CmrZnaci("1/1 CMR Beförderungsdokument INEOS Absender Warenempfänger", "1/1 CMR Beförderungsdokument INEOS"));
            Assert.IsNotNull(LokalniCitac.CmrZnaci("LETTRE DE VOITURE INTERNATIONALE / Internationaler Frachtbrief 1 Absender 16 Frachtführer", ""));
        }

        [TestMethod]
        public void A_CIM_sa_pomenom_CMR_ostaje_CIM()
        {
            // CIM sa natpisom obrasca, šifrom stanice ili „CIM“ u zaglavlju nikad nije CMR (i kada r7/r20 pominje CMR za drumski deo)
            Assert.IsNull(LokalniCitac.CmrZnaci("Frachtbrief CIM / Lettre de voiture CIM 1 Absender 4 Empfänger 7 Erklärungen: CMR für Straßentransport 16 Übernahme", "CIM"));
            Assert.IsNull(LokalniCitac.CmrZnaci("Absender Empfänger Destinataire du CMR 12 Code Bahnhof 72 16513-4", ""));
            Assert.IsNull(LokalniCitac.CmrZnaci("CIM 1 Absender CMR", "CIM Frachtbrief"));
            Assert.IsNull(LokalniCitac.CmrZnaci("Commercial invoice INEOS Europe AG 26.940,000 KG", ""), "bez znakova CMR-a");
        }

        [TestMethod]
        public void A_UID_1305_CMR_ne_daje_tovarni_list()
        {
            // UID 1305 (LKW Walter „0246/611/0307/001 – ABEU 580714-3 – IMPORT“): 4255_001.pdf (CMR) i INEOS delivery note – nijedan tovarni list, nijedan posao
            var eml = UlazG2 + "UID_1305.eml";
            if (!File.Exists(eml)) Assert.Inconclusive("Nema testnog maila: " + eml);
            var m = MimeMessage.Load(eml);
            var prilozi = new List<(string, byte[])>();
            foreach (var a in m.Attachments.OfType<MimePart>().Where(a => (a.FileName ?? "").Contains("4255_001") || (a.FileName ?? "").StartsWith("INEOS", StringComparison.OrdinalIgnoreCase)))
                using (var ms = new MemoryStream()) { a.Content.DecodeTo(ms); prilozi.Add((a.FileName, ms.ToArray())); }
            Assert.AreEqual(2, prilozi.Count);
            var i = ProveriLokalno(prilozi, "devic@lkw-walter.com");
            Assert.IsFalse(i.Provera.Listovi.Any(x => x.Cim != null), string.Join(" | ", i.Provera.Dokumenti.Select(d => d.Fajl + ":" + d.Tip)));
            Assert.IsTrue(i.Provera.Dokumenti.Any(d => d.Tip == TipDokumenta.Cmr && d.Fajl.Contains("4255_001")), string.Join(" | ", i.Provera.Dokumenti.Select(d => d.Fajl + ":" + d.Tip)));
            // v3.5.0 (R-L574, namerna promena): str. 5 je izvozni prateći dokument EX A (MRN 26DE72020015589280) – fajl je JCI kao VDD/EAD (3.4.0 P2), ne OSTALO
            Assert.AreEqual("JCI", UpisUBazu.TipZaBazu(i.Provera.Dokumenti.Where(d => d.Fajl.Contains("4255_001")), "4255_001.pdf"));
        }

        private static Ishod ProveriLokalno(IEnumerable<(string, byte[])> prilozi, string od)
        {
            var bd = AppDomain.CurrentDomain.BaseDirectory;
            var cfg = AgentConfig.Ucitaj();
            cfg.TessdataFolder = Path.Combine(bd, "tessdata"); cfg.SablonFajl = Path.Combine(bd, "sablon", "cim_sablon.json"); cfg.ObrasciFolder = Path.Combine(bd, "sablon", "obrasci");
            cfg.PravilaFolder = Path.Combine(bd, "pravila"); cfg.PravilaFajl = "cim_validation_rules.json"; cfg.StanjeFolder = Path.Combine(Path.GetTempPath(), "CimProveraTest", "stanje-v326");
            cfg.RezultatiFolder = ""; cfg.OcrJezici = "eng+deu+fra+srp_latn+srp"; cfg.OcrDodatniJezici = "hun+ita+ron+bul+slv+hrv";
            var pravila = PravilaSkup.Ucitaj(cfg.PravilaFolder, cfg.PravilaFajl, cfg.StanjeFolder, null);
            using (var c = new LokalniCitac(cfg, null, pravila.Kp))
                return new Obrada(pravila, c, null, cfg.PragPouzdanosti).Proveri(prilozi.ToArray(), od, false, new DateTime(2026, 11, 28), true);
        }

        // ------------------------------------------------------------------------------------------- B

        private static CimList List(string otp = null, string up = null) => new CimList
        {
            R1 = new Model.Strana { Status = StatusRubrike.Popunjeno, Naziv = "TETRA PAK PRODUCTION D O O" },
            R4 = new Model.Strana { Status = StatusRubrike.Popunjeno, Naziv = "INEOS Europe AG" },
            R16 = new Preuzimanje { Status = otp == null ? StatusRubrike.Prazno : StatusRubrike.Popunjeno, Mesto = otp ?? "", Tekst = otp ?? "" },
            R10 = new MestoIsporuke { Status = up == null ? StatusRubrike.Prazno : StatusRubrike.Popunjeno, Stanica = up ?? "", Tekst = up ?? "" },
        };

        [TestMethod]
        public void B1_bez_minimuma_posao_se_ne_otvara()
        {
            var pk = new Poklapanje(UpisUBazuTests.Sif());
            // 1936 / 2001: samo uputna, bez otpravne, r62, kola, spiska i šifre stanice
            var c = List(up: "Subotica");
            var p = PosaoIzDokumenata.Napravi(c, new Dokument { Fajl = "4255_001.pdf" }, null, pk, null, "IMPORT", "devic@lkw-walter.com");
            var razlog = PosaoIzDokumenata.IspodMinimuma(p, c, false);
            Assert.IsNotNull(razlog);
            StringAssert.StartsWith(razlog, "premalo podataka za posao – ručna provera");
            // spisak kola u istom mailu je dovoljan
            Assert.IsNull(PosaoIzDokumenata.IspodMinimuma(p, c, true));
            // broj kola iz r21
            c.R21 = new NaznacenjeRobe { Status = StatusRubrike.Popunjeno, Tekst = "19 Wagen Sdggmrs" };
            Assert.IsNull(PosaoIzDokumenata.IspodMinimuma(PosaoIzDokumenata.Napravi(c, new Dokument { Fajl = "x.pdf" }, null, pk, null, "", ""), c, false));
            // šifra stanice r12
            c = List(up: "Subotica"); c.R12 = new TekstRubrika { Status = StatusRubrike.Popunjeno, Tekst = "72 07112-3" };
            Assert.IsNull(PosaoIzDokumenata.IspodMinimuma(PosaoIzDokumenata.Napravi(c, new Dokument { Fajl = "x.pdf" }, null, pk, null, "", ""), c, false));
            // r62 potpuna
            c = List(up: "Subotica"); c.R62 = new Identifikacija { Status = StatusRubrike.Popunjeno, Zemlja = "80", Stanica = "10128", Preduzece = "3127", Broj = "123456" };
            Assert.IsNull(PosaoIzDokumenata.IspodMinimuma(PosaoIzDokumenata.Napravi(c, new Dokument { Fajl = "x.pdf" }, null, pk, null, "", ""), c, false));
        }

        [TestMethod]
        public void B2_stanica_iz_priblizno_imena_bez_sifre_se_ne_prihvata()
        {
            var p = new PodaciPosla();
            // „32300 GORNJI MILANOVAC“ → Milatovac 0,89 (posao 2001)
            var st = PosaoIzDokumenata.BezPribliznogImena(new Baza.Pogodak { Id = 812, Pouzdanost = 89, Tekst = "GORNJI MILANOVAC", Kandidati = "812 Milatovac (SRB) 0.89" }, "", "Uputna", "32300 GORNJI MILANOVAC SERBIA", p);
            Assert.IsNull(st.Id);
            StringAssert.Contains(st.Kandidati, "Milatovac");
            Assert.IsTrue(p.Interno.Any(x => x.StartsWith("Uputna stanica „32300 GORNJI MILANOVAC SERBIA“ nađena samo po približnom imenu (0.89") && x.Contains("kandidati: 812 Milatovac")), string.Join(" | ", p.Interno));
            // sa šifrom stanice – prihvata se; tačan naziv / sinonim (≥ 0,95) – prihvata se
            Assert.AreEqual(812, PosaoIzDokumenata.BezPribliznogImena(new Baza.Pogodak { Id = 812, Pouzdanost = 89 }, "72 12345-6", "Uputna", "x", new PodaciPosla()).Id);
            Assert.AreEqual(812, PosaoIzDokumenata.BezPribliznogImena(new Baza.Pogodak { Id = 812, Pouzdanost = 100 }, "", "Uputna", "x", new PodaciPosla()).Id);
            Assert.AreEqual(812, PosaoIzDokumenata.BezPribliznogImena(new Baza.Pogodak { Id = 812, Pouzdanost = 95 }, "", "Uputna", "x", new PodaciPosla()).Id);
        }

        [TestMethod]
        public void G5_broj_kola_iz_r18_uz_masu_ima_prednost_nad_opisom_u_r21()
        {
            // posao 1935: CUV „Debrecen, 2 wagons“ – r18 „3780 7923 340-9 37.200kg / 3780 7923 346-6 37.250kg“, r21 „10 empty P wagon NHM 992200“
            var c = List("Beograd Ranzirna", "DEBRECEN UNGARN");
            c.Obrazac = "CUV";
            c.R18 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Tekst = "o\n3780 7923 340-9 37.200kg\n3780 7923 346-6 37.250kg",
                               Stavke = { new SifraTekst { Tekst = "3780 7923 340-9 37.200kg" }, new SifraTekst { Tekst = "3780 7923 346-6 37.250kg" } } };
            c.R21 = new NaznacenjeRobe { Status = StatusRubrike.Popunjeno, Tekst = "10 empty P wagon NHM 992200\nlast loading Butane-butene (C4/C4)" };
            CollectionAssert.AreEquivalent(new[] { "378079233409", "378079233466" }, PosaoIzDokumenata.KolaIzLista(c));
            var p = PosaoIzDokumenata.Napravi(c, new Dokument { Fajl = "TI - CUV Beograd Ranzirna - Debrecen, 2 wagons, NHM 9922 PETROL.pdf" }, null, new Poklapanje(UpisUBazuTests.Sif()), null, "", "");
            Assert.AreEqual(2, p.V["BrojKola1"]);
            // tara 74,45 t za 2 cisterne (37,2 t po kolima) je verovatna
            Assert.IsNull(UpisUBazu.NeverovatnaMasa("Tara", 74.45m, 2, true));
            // broj sa pogrešnom kontrolnom cifrom se ne uzima
            c.R18 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Stavke = { new SifraTekst { Tekst = "3780 7923 340-1 37.200kg" } } };
            Assert.AreEqual(0, PosaoIzDokumenata.KolaIzLista(c).Count);
        }

        // ------------------------------------------------------------------------------------------- C

        private static readonly Func<string, bool> Interni = a => (a ?? "").EndsWith("@kprevoz.co.rs", StringComparison.OrdinalIgnoreCase);

        [TestMethod]
        public void C_izuzetak_sopstvenog_domena_samo_uz_nas_Return_Path()
        {
            Assert.AreEqual((true, (string)null), IzvlacenjeDogadjaja.SopstveniDomen("disp@kprevoz.co.rs", "disp@kprevoz.co.rs", Interni));
            Assert.AreEqual((false, "admin@mobile-jiuyouapp.com"), IzvlacenjeDogadjaja.SopstveniDomen("support@kprevoz.co.rs", "admin@mobile-jiuyouapp.com", Interni));
            Assert.AreEqual((true, (string)null), IzvlacenjeDogadjaja.SopstveniDomen("cpanel@kprevoz.co.rs", "", Interni), "sistemska adresa bez Return-Path-a");
            Assert.AreEqual((false, (string)null), IzvlacenjeDogadjaja.SopstveniDomen("support@kprevoz.co.rs", "", Interni), "bez Return-Path-a – nije izuzet, proverava se tekst");
            Assert.AreEqual((false, (string)null), IzvlacenjeDogadjaja.SopstveniDomen("support@webmail.com", "support@webmail.com", Interni));
        }

        [TestMethod]
        public void C_lazni_posiljalac_iz_naseg_domena_je_znak_phishinga()
        {
            // UID 1269: „Confirm Account“, bez reči o saobraćaju
            Assert.IsNotNull(IzvlacenjeDogadjaja.SumnjivMail("Reminder: Please Confirm to Continue®", "Dear priprema, please confirm below to keep priprema@kprevoz.co.rs. Confirm Account", "admin@mobile-jiuyouapp.com"));
            // lažni pošiljalac + znak, i kada tekst pominje voz – sumnjiv
            Assert.IsNotNull(IzvlacenjeDogadjaja.SumnjivMail("Train documents", "Your mailbox account needs verification before the train documents can be delivered.", "x@evil.example"));
            // isti tekst bez lažnog pošiljaoca: jedan znak – nije sumnjiv
            Assert.IsNull(IzvlacenjeDogadjaja.SumnjivMail("Train documents", "Your mailbox account needs verification before the train documents can be delivered."));
            // lažni pošiljalac, ali običan saobraćajni mail bez ijednog drugog znaka – nije sumnjiv (samo upozorenje u logu)
            Assert.IsNull(IzvlacenjeDogadjaja.SumnjivMail("HER-SAD 86", "ETA Subotica 28.11. 10:00, 19 wagons", "bounce@relay.example"));
        }

        [TestMethod]
        public void C_UID_1124_1269_663_sumnjivi_cPanel_nije()
        {
            var cfg = new AgentConfig { Nalog = "agenti@kprevoz.co.rs", UpisUBazu = false, InterniDomeni = new List<string> { "kprevoz.co.rs" } };
            foreach (var uid in new[] { 1269, 663, 1124 })
            {
                var eml = UlazG2 + "UID_" + uid + ".eml";
                if (!File.Exists(eml)) Assert.Inconclusive("Nema testnog maila: " + eml);
                var r = new ObradaPoruke(cfg, new Log(null), null, null, null, true).Obradi(new UlaznaPoruka { Poruka = MimeMessage.Load(eml), Uid = uid }, new Stanje.PorukaStanje());
                Assert.AreEqual(ObradaPoruke.StatusSumnjiv, r.Status, "UID " + uid);
                Assert.AreEqual(0, r.Dogadjaji.Count, "UID " + uid);
            }
            // cPanel „mailbox almost full“ iz kruga: From i Return-Path cpanel@kprevoz.co.rs – nije phishing
            var m = new MimeMessage();
            m.Headers.Add(HeaderId.ReturnPath, "<cpanel@kprevoz.co.rs>");
            m.From.Add(new MailboxAddress("", "cpanel@kprevoz.co.rs"));
            m.To.Add(new MailboxAddress("", "agenti@kprevoz.co.rs"));
            m.Subject = "[kprevoz.co.rs] WARNING: The “agenti@kprevoz.co.rs” email account is almost full.";
            m.Body = new TextPart("plain") { Text = "Mailbox quota notification. The email account currently uses 84% of its capacity. Use the Email Disk Usage tool to remove emails; click here." };
            var rc = new ObradaPoruke(cfg, new Log(null), null, null, null, true).Obradi(new UlaznaPoruka { Poruka = m, Uid = 1 }, new Stanje.PorukaStanje());
            Assert.AreNotEqual(ObradaPoruke.StatusSumnjiv, rc.Status);
            Assert.AreEqual("cpanel@kprevoz.co.rs", IzvlacenjeDogadjaja.ReturnPath(m));
        }

        // ------------------------------------------------------------------------------------------- D

        [TestMethod]
        public void D_KOLA_ISKLJUCENA_samo_uz_broj_kola_i_ne_iz_pitanja()
        {
            // UID 1281 (Zans 88m³ – Eurra2Limited): pitanje o manevrisanju voza
            var d = IzvlacenjeDogadjaja.Izvuci("RE: Zans 88m³ – Eurra2Limited – Aitx, 32 wagons - delivery 2", "Hello,\n\nCan they shunting out the train at 12:00?\n\nBR", Mail27, "eurra2.com");
            Assert.IsFalse(d.Any(x => x.Tip == "KOLA_ISKLJUCENA"), string.Join(" | ", d));
            d = IzvlacenjeDogadjaja.Izvuci("Shunting", "Please shunt out the train from track 3 at 12:00.", Mail27, "x.hu");
            Assert.IsFalse(d.Any(x => x.Tip == "KOLA_ISKLJUCENA"), "ceo voz: " + string.Join(" | ", d));
            d = IzvlacenjeDogadjaja.Izvuci("Wagon", "Can you shunt out wagon 33 87 7929 332-7?", Mail27, "x.hu");
            Assert.IsFalse(d.Any(x => x.Tip == "KOLA_ISKLJUCENA"), "pitanje: " + string.Join(" | ", d));
            d = IzvlacenjeDogadjaja.Izvuci("Wagon", "Please shunt out this wagon from the train.", Mail27, "x.hu");
            Assert.IsFalse(d.Any(x => x.Tip == "KOLA_ISKLJUCENA"), "bez broja kola: " + string.Join(" | ", d));
            // 1131 i dalje: broj kola u rečenici
            d = IzvlacenjeDogadjaja.Izvuci("FORTRACK", "we can't take over this wagon 33 87 7929 332-7.\nPlease shunt out this wagon from the train.\n\nWhen will be shunt out?", Mail27, "fortrack.hu");
            Assert.AreEqual("33877929332-7", d.Single(x => x.Tip == "KOLA_ISKLJUCENA").Vrednost);
        }

        // ------------------------------------------------------------------------------------------- E

        [TestMethod]
        public void E_isti_tip_mesto_i_dan_su_jedan_dogadjaj()
        {
            var dan = new DateTimeOffset(2026, 11, 27, 21, 40, 0, TimeSpan.FromHours(1));
            var l = new List<Dogadjaj>
            {
                new Dogadjaj { Tip = "DOLAZAK", MestoTekst = "Rajka", Vreme = dan, VremeTekst = "27.11. 21:40", Jezik = "hu", Pouzdanost = 80 },
                new Dogadjaj { Tip = "DOLAZAK", MestoTekst = "Rajka", Vreme = dan, VremeTekst = "21:40", Jezik = "en", Pouzdanost = 90 },
                new Dogadjaj { Tip = "POLAZAK", MestoTekst = "Rajka", Vreme = dan.AddHours(1), VremeTekst = "22:40", Pouzdanost = 85 },
                new Dogadjaj { Tip = "POLAZAK", MestoTekst = "Rajka", Pouzdanost = 75 },
                new Dogadjaj { Tip = "POLAZAK", MestoTekst = "Hegyeshalom", Pouzdanost = 75 },
                new Dogadjaj { Tip = "BROJ_VOZA", Vrednost = "SAD-HER83", Pouzdanost = 90 },
                new Dogadjaj { Tip = "DOLAZAK", MestoTekst = "Rajka", Vreme = dan.AddDays(1), VremeTekst = "28.11. 21:40", Pouzdanost = 70 },
            };
            var s = IzvlacenjeDogadjaja.SpojiIsteVesti(l);
            Assert.AreEqual(5, s.Count, string.Join(" | ", s));
            Assert.AreEqual(90, s.Single(x => x.Tip == "DOLAZAK" && x.Vreme == dan).Pouzdanost, "ostaje onaj sa većom pouzdanošću");
            Assert.IsTrue(s.Single(x => x.Tip == "POLAZAK" && x.MestoTekst == "Rajka").Vreme.HasValue, "ostaje onaj sa vremenom");
            Assert.IsTrue(s.Any(x => x.Tip == "POLAZAK" && x.MestoTekst == "Hegyeshalom"), "drugo mesto ostaje");
            Assert.IsTrue(s.Any(x => x.Tip == "DOLAZAK" && x.Vreme == dan.AddDays(1)), "drugi dan ostaje");
        }

        [TestMethod]
        public void E_UID_1270_ista_vest_na_dva_jezika_je_jedan_DOLAZAK()
        {
            var d = IzvlacenjeDogadjaja.Izvuci("ARR: 44288/26 / lkw walter SAD-HER 83",
                "Tisztelt Kollégák,\n\nA 44288/26 / lkw walter SAD-HER 83 vonat 11.27-én 21:40-kor megérkezett\nRajka állomásra.\n\n\nDear Colleagues,\n\n"
                + "Train 44288/26 (LKW Walter SAD-HER 83) arrived at Rajka station on the 27th\nat 21:40.\n\nBest regards", new DateTimeOffset(2026, 11, 27, 22, 15, 6, TimeSpan.FromHours(1)), "crw.sk");
            var dol = d.Where(x => x.Tip == "DOLAZAK").ToList();
            Assert.AreEqual(1, dol.Count, string.Join(" | ", d));
            Assert.AreEqual("Rajka", dol[0].MestoTekst);
            Assert.AreEqual(new DateTime(2026, 11, 27, 21, 40, 0), dol[0].Vreme.Value.DateTime);
        }

        [TestMethod]
        public void E_mesto_se_ne_dopunjuje_iz_druge_vesti()
        {
            // krug „RE: Status najave_Prahovo 4“: DOLAZAK iz „Stvarno primanje … 03:00“ ne dobija Prahovo iz rečenice o EUR 1
            var l = new List<Dogadjaj>
            {
                new Dogadjaj { Tip = "DOLAZAK", Vreme = new DateTimeOffset(2026, 11, 15, 3, 0, 0, TimeSpan.FromHours(1)), VremeTekst = "15.11.2026 03:00", Pouzdanost = 90,
                               Recenica = "Stvarno primanje / Actual time of taked over train: 15.11.2026. 03:00:00" },
                new Dogadjaj { Tip = "DOLAZAK", MestoTekst = "Prahovo", Pouzdanost = 75, Recenica = "Upravo sam razgovarala sa Sladjanom i Original EUR 1 za voz za Prahovo je stigao." },
            };
            var s = IzvlacenjeDogadjaja.SpojiIsteVesti(l);
            Assert.AreEqual(2, s.Count, string.Join(" | ", s));
            Assert.AreEqual("", s.First(x => x.Vreme.HasValue).MestoTekst);
            CollectionAssert.IsSubsetOf(new[] { "44288/26", "HER83" }, IzvlacenjeDogadjaja.OznakeSaCifrom("A 44288/26 / lkw walter SAD-HER 83 vonat 11.27-én 21:40-kor megérkezett").ToList());
        }

        [TestMethod]
        public void A_carinska_deklaracija_sa_pomenom_CMR_nije_CMR()
        {
            // krug „Zaduženje ID 1711 HROM3839“: EAD „Type de déclaration … Document précédent N730 CMR“ – reč CMR van zaglavlja nije znak
            Assert.IsNull(LokalniCitac.CmrZnaci("CONEX DELTA IE - EAD DONNEES GÉNÉRALES COMMUNES MRN : 26FR10012112902MB7 Type de déclaration [11 01 / 02]: EX Documents précédents N730 CMR 123", "CONEX DELTA IE - EAD"));
            Assert.IsNotNull(LokalniCitac.CmrZnaci("MIEDZYNARODOWY SAMOCHODOWY LIST PRZEWOZOWY INTERNATIONALER FRACHTBRIEF INTERNATIONAL CONSIGNMENT NOTE 16 Frachtführer", "Egzemplarz dla nadawcy"));
        }

        // ------------------------------------------------------------------------------------------- F

        [TestMethod]
        public void F_SQL_korak_3_pokusaja_login_timeout_i_rucna_poruka()
        {
            var ps1 = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "..", "Saobracaj.Agent.CimProvera", "Azuriraj-Agenta.ps1"));
            if (!File.Exists(ps1)) Assert.Inconclusive("Nema skripte: " + ps1);
            var t = File.ReadAllText(ps1);
            StringAssert.Contains(t, "-l 60");
            StringAssert.Contains(t, "for ($i = 1; $i -le 3; $i++)");
            StringAssert.Contains(t, "Start-Sleep -Seconds 10");
            StringAssert.Contains(t, "SQL nije pokrenut - pokreni rucno u SSMS:");
            Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(t, @"zadatak ostaje ISKLJUCEN - javiti"), "neuspeo SQL više ne ostavlja zadatak isključen");
            Assert.IsFalse(t.Any(ch => ch > 127), "skripta bez slova sa kvačicama (PowerShell 5.1 čita .ps1 bez BOM-a kao ANSI)");
        }
    }
}
