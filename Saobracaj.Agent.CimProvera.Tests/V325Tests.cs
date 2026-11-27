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
    /// v3.2.5 (PROMPT_v3.2.5, rad agenta 26–27.11.): A – događaji iz teksta maila (predaja voza, kola odbijena, KP obrazac „Status najave“, broj voza
    /// nije datum, pitanje nije događaj, vezivanje po celoj oznaci, sopstvene poruke, phishing), B – referenca mora imati cifru, C – masa iz dva dokumenta,
    /// D – nepotpun spisak i usklađene mase, E1 – PDF obrazac sa padajućom listom, E2 – prazna kola tara–tara.
    /// </summary>
    [TestClass]
    public class V325Tests
    {
        private static readonly DateTimeOffset Mail27 = new DateTimeOffset(2026, 11, 27, 7, 8, 57, TimeSpan.Zero);

        // ------------------------------------------------------------------------------------------- A1

        [TestMethod]
        public void A1_predaja_praznog_voza_je_ETA_Subotica_28_11_u_22h()
        {
            // UID 1134/1137 „VISU005 Empty train“ (karpatvasut.eu) – mail ima i CUV; događaji se čitaju i tada
            var d = IzvlacenjeDogadjaja.Izvuci("VISU005 Empty train",
                "Dear KP!\n\nWe plan to hand over an empty train to you at Subotica station on 28.11.2026 at around 10 pm.\n\nCan you pick it up at the specified time?\n\n\nÜDVÖZLETTEL / BEST REGARDS",
                Mail27, "karpatvasut.eu");
            var eta = d.Single(x => x.Tip == "ETA");
            Assert.AreEqual("Subotica", eta.MestoTekst);
            Assert.AreEqual(new DateTime(2026, 11, 28, 22, 0, 0), eta.Vreme.Value.DateTime, eta.VremeTekst);
            Assert.AreEqual("CET", eta.VremenskaZona);
            Assert.IsTrue(d.Any(x => x.Tip == "BROJ_VOZA" && x.Vrednost == "VISU005") || !d.Any(x => x.Tip == "BROJ_VOZA" && x.Vrednost.Length <= 2), string.Join(" | ", d));
        }

        [TestMethod]
        public void A1_vreme_am_pm()
        {
            var m = new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.FromHours(1));
            Assert.AreEqual(new DateTime(2026, 11, 28, 22, 0, 0), IzvlacenjeDogadjaja.Vreme("on 28.11.2026 at around 10 pm", m, "CET").vreme.Value.DateTime);
            Assert.AreEqual(new DateTime(2026, 11, 28, 6, 30, 0), IzvlacenjeDogadjaja.Vreme("on 28.11.2026 at 6:30 a.m.", m, "CET").vreme.Value.DateTime);
            Assert.AreEqual(new DateTime(2026, 11, 28, 12, 0, 0), IzvlacenjeDogadjaja.Vreme("on 28.11.2026 at 12 pm", m, "CET").vreme.Value.DateTime);
        }

        [TestMethod]
        public void A1_kola_odbijena_sa_brojem_kola_u_vrednosti()
        {
            // UID 1131 FORTRACK – broj kola 33 87 7929 332-7 (ispravna kontrolna cifra) u Vrednost; jedan događaj za oba reda
            Assert.IsTrue(BrojKolaUic.KontrolnaIspravna("338779293327"));
            var d = IzvlacenjeDogadjaja.Izvuci("Re: FORTRACK - KP; BC_GR06 /exBC_GR06 MISKOLC-RENDEZŐ (SAJÓSZENTPÉTER) - SINDOS/THRIASIO  AVIZO",
                "Good morning,\n\nwe can't take over this wagon 33 87 7929 332-7.\nPlease shunt out this wagon from the train.\n\nWhen will be shunt out?\n\nThanks in advance\n\n"
                + "Tisztelettel / Best regards\nRácz Roland\nnon stop mobil: +36 30 906 07 56", Mail27, "fortrack.hu");
            var k = d.Where(x => x.Tip == "KOLA_ISKLJUCENA").ToList();
            Assert.AreEqual(1, k.Count, string.Join(" | ", d));
            Assert.AreEqual("33877929332-7", k[0].Vrednost);
            Assert.IsTrue(k[0].Pouzdanost >= 85);
            Assert.IsFalse(d.Any(x => x.Tip == "ETA" || x.Tip == "ETD" || x.Tip == "POLAZAK"), "„When will be shunt out?“ je pitanje: " + string.Join(" | ", d));
            Assert.IsTrue(IzvlacenjeDogadjaja.Tipovi.Contains("KOLA_ISKLJUCENA"));
        }

        [TestMethod]
        public void A1_brojevi_kola_iz_teksta_samo_sa_ispravnom_kontrolnom_cifrom()
        {
            CollectionAssert.AreEqual(new[] { "33877929332-7" }, IzvlacenjeDogadjaja.KolaIzTeksta("wagon 33 87 7929 332-7 and phone +36 30 906 07 56, wrong 33 87 7929 332-1").ToList());
            CollectionAssert.AreEqual(new[] { "33877929332-7" }, IzvlacenjeDogadjaja.KolaIzTeksta("338779293327").ToList());
        }

        // ------------------------------------------------------------------------------------------- A2

        private const string StatusNajave =
            "Poštovani,\n\nMolimo da nam dostavite dokumentaciju za voz ex Prahovo 4:\n"
            + "Najava broj / Train designation in Kombinovani Prevoz: 261685\n"
            + "IZ / Departure station of train: Prahovo\n"
            + "DO / Arrival station of train: Svetec\n"
            + "Status / Status of train: 1\n"
            + "Trenutna stanica / Current position of train: Prahovo\n"
            + "Broj kola / Number of wagons: 20\n"
            + "Predviđeno primanje / Estimated time of arrival of train: 27.11.2026. 10:00:00\n"
            + "Zadatak(Dodatne informacije o vozu) / Additional information of train: ex 4. voz\n\nHvala\nSneža";

        [TestMethod]
        public void A2_KP_obrazac_Status_najave_po_poljima()
        {
            var d = IzvlacenjeDogadjaja.Izvuci("RE: Status najave_ex Prahovo 4", StatusNajave, new DateTimeOffset(2026, 11, 27, 7, 54, 29, TimeSpan.Zero), "VTG.COM");
            var opis = string.Join(" | ", d);
            Assert.AreEqual("261685", d.FirstOrDefault(x => x.Tip == "ID_NAJAVE")?.Vrednost, opis + " || tekst: " + Obrada.TekstPosiljaoca("RE: Status najave_ex Prahovo 4", StatusNajave));
            Assert.AreEqual("20", d.Single(x => x.Tip == "BROJ_KOLA").Vrednost, opis);
            var eta = d.Single(x => x.Tip == "ETA");
            Assert.AreEqual(new DateTime(2026, 11, 27, 10, 0, 0), eta.Vreme.Value.DateTime, opis);
            var poz = d.Single(x => x.Tip == "POZICIJA");
            Assert.AreEqual("Prahovo", poz.MestoTekst);
            StringAssert.Contains(poz.Vrednost, "Prahovo → Svetec");
            Assert.IsFalse(d.Any(x => x.Tip == "POLAZAK" || x.Tip == "DOLAZAK"), "IZ/DO je relacija, predviđeno vreme nije DOLAZAK: " + opis);
            Assert.IsFalse(d.Any(x => x.Tip == "BROJ_VOZA" && x.Vrednost == "27"), "broj voza nije iz datuma: " + opis);
        }

        [TestMethod]
        public void A2_KP_obrazac_ETA_predaje_i_stvarno_primanje()
        {
            // krug G3, 16.11. „RE: Status najave_Prahovo 4“: druga varijanta obrasca (ETA predaje, stvarno primanje)
            var t = "Najava broj / Train designation in Kombinovani Prevoz: 261567\nIZ / Departure station of train: Svetec\nDO / Arrival station of train: Prahovo\n"
                    + "Trenutna stanica / Current position of train: Novi Sad Ranžirna\nBroj kola / Number of wagons: 20\n"
                    + "ETA / Estimated time of hand over train: 17.11.2026. 20:00:00\nStvarno primanje / Actual time of taked over train: 15.11.2026. 03:00:00";
            var d = IzvlacenjeDogadjaja.Izvuci("RE: Status najave_Prahovo 4", t, new DateTimeOffset(2026, 11, 16, 10, 22, 0, TimeSpan.Zero), "VTG.COM");
            var opis = string.Join(" | ", d);
            Assert.AreEqual(new DateTime(2026, 11, 17, 20, 0, 0), d.Single(x => x.Tip == "ETA").Vreme.Value.DateTime, opis);
            Assert.AreEqual(new DateTime(2026, 11, 15, 3, 0, 0), d.Single(x => x.Tip == "DOLAZAK").Vreme.Value.DateTime, opis);
            Assert.IsFalse(d.Any(x => x.Tip == "BROJ_VOZA" || x.Tip == "POLAZAK"), opis);
        }

        [TestMethod]
        public void A3_broj_avize_je_posebna_vrednost_ne_broj_voza()
        {
            // odluka 27.11.: „Aviso: 45695/14 / lkw walter HER-SAD 80“ → BROJ_AVIZE 45695/14, BROJ_VOZA HER-SAD80 (ne 45695 ni 11/14)
            var d = IzvlacenjeDogadjaja.Izvuci("Aviso: 45695/14 / lkw walter HER-SAD 80", "Aviso 45695/14 attached. ETA Subotica 16.11. 10:00", Mail27, "crw.sk");
            Assert.AreEqual("45695/14", d.Single(x => x.Tip == "BROJ_AVIZE").Vrednost, string.Join(" | ", d));
            Assert.IsFalse(d.Any(x => x.Tip == "BROJ_VOZA" && x.Vrednost.StartsWith("45695")), string.Join(" | ", d));
            Assert.IsTrue(d.Any(x => x.Tip == "BROJ_VOZA" && x.Vrednost == "HER-SAD80"), string.Join(" | ", d));
            CollectionAssert.AreEqual(new[] { "46837/13" }, IzvlacenjeDogadjaja.BrojeviAvize("ARR - Aviso: 46837/13  HER-SAD 79").ToList());
            CollectionAssert.AreEqual(new[] { "45695/14" }, IzvlacenjeDogadjaja.BrojeviAvize("ARR: 45695/14 / lkw walter HER-SAD 80").ToList());
            Assert.AreEqual(0, IzvlacenjeDogadjaja.BrojeviAvize("Avisierung folgt 2026").Count);
            Assert.IsTrue(IzvlacenjeDogadjaja.Tipovi.Contains("BROJ_AVIZE"));
        }

        [TestMethod]
        public void E3_Excel_red_samo_do_poslednje_celije_sa_vrednoscu()
        {
            // E3 tačka 1 (UID 1111 – opseg A1:XFD4811): redovi se čitaju samo do poslednje ćelije sa vrednošću
            var f = Path.Combine(Path.GetTempPath(), "cimprovera-v325-" + Guid.NewGuid().ToString("N") + ".xlsx");
            try
            {
                using (var z = System.IO.Compression.ZipFile.Open(f, System.IO.Compression.ZipArchiveMode.Create))
                {
                    void U(string ime, string sadrzaj) { using (var w = new StreamWriter(z.CreateEntry(ime).Open())) w.Write(sadrzaj); }
                    U("[Content_Types].xml", "<?xml version=\"1.0\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/></Types>");
                    U("_rels/.rels", "<?xml version=\"1.0\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"r1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
                    U("xl/workbook.xml", "<?xml version=\"1.0\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"L\" sheetId=\"1\" r:id=\"r1\"/></sheets></workbook>");
                    U("xl/_rels/workbook.xml.rels", "<?xml version=\"1.0\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"r1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
                    U("xl/worksheets/sheet1.xml", "<?xml version=\"1.0\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><dimension ref=\"A1:XFD3\"/><sheetData>"
                        + "<row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>Train</t></is></c><c r=\"C1\" t=\"inlineStr\"><is><t>264E</t></is></c><c r=\"XFD1\" s=\"1\"/></row>"
                        + "<row r=\"2\"><c r=\"XFD2\" s=\"1\"/></row><row r=\"3\"><c r=\"B3\"><v>20</v></c></row></sheetData></worksheet>");
                }
                var redovi = Prilozi.ExcelCitac.VidljiviRedovi(File.ReadAllBytes(f));
                Assert.AreEqual(3, redovi.Count);
                CollectionAssert.AreEqual(new[] { "Train", "", "264E" }, redovi[0]);
                Assert.AreEqual(0, redovi[1].Length, "prazan red (samo formatirane ćelije) nema kolona");
                CollectionAssert.AreEqual(new[] { "", "20" }, redovi[2]);
            }
            finally { if (File.Exists(f)) File.Delete(f); }
        }

        [TestMethod]
        public void A3_broj_voza_posle_natpisa_bez_donje_crte()
        {
            // krug G3: „Aviso za voz br 4_ugalj_Subotica gr - Prahovo“ → „4“, ne „4_ugalj_Subotica“
            CollectionAssert.AreEqual(new[] { "4" }, IzvlacenjeDogadjaja.BrojeviVoza("RE: Aviso za voz br 4_ugalj_Subotica gr - Prahovo").Select(x => x.v).ToList());
        }

        [TestMethod]
        public void A2_obican_tekst_nije_KP_obrazac()
        {
            Assert.IsNull(IzvlacenjeDogadjaja.KpObrazac("Broj kola / Number of wagons: 20\nHvala", Mail27, null));
        }

        // ------------------------------------------------------------------------------------------- A3

        [TestMethod]
        public void A3_broj_voza_nikad_iz_datuma_ili_vremena()
        {
            string V(string t) => string.Join(",", IzvlacenjeDogadjaja.BrojeviVoza(t).Select(x => x.v));
            Assert.AreEqual("", V("Estimated time of arrival of train: 27.11.2026. 10:00:00"));
            Assert.AreEqual("", V("train 26.11. in Subotica"));
            Assert.AreEqual("", V("voz 06.12.2026"));
            Assert.AreEqual("", V("train at 10:00"));
            Assert.AreEqual("", V("Zug 2026"));
            Assert.AreEqual("264E", V("Train no: 264E"));
            Assert.AreEqual("26G605", V("IZVOZNA DOKUMENTA ZA voz br. 26G605 Bunge"));
            Assert.AreEqual("49689", V("Zug Nr. 49689"));
            Assert.AreEqual("49689", V("Zug 49689"));
            Assert.AreEqual("264", V("vlak 264"));
            Assert.AreEqual("HER-SAD86", V("Consignment note HER-SAD86"));
            Assert.AreEqual("26VISU005", V("Consignment note CUV (26VISU005)"));
            Assert.AreEqual("SBGT26_SRB04", V("Zmajevo soy train (SBGT26_SRB04)"));
            Assert.AreEqual("006BARNIS26", V("RE: Voz 006BARNIS26 // Bar - Nis"));
        }

        // ------------------------------------------------------------------------------------------- A4

        [TestMethod]
        public void A4_molba_za_ETA_nije_ETA()
        {
            var d = IzvlacenjeDogadjaja.Izvuci("RE: [External mail] Re: Visonta - Ostruznica empty train info",
                "Good morning,\n\n@'Tervező Diszpécser'<mailto:tervezo@karpatvasut.eu> @diszpecser@karpatvasut.eu please send us an ETA Subotica.\n\n\nThank you!", Mail27, "gysevcargo.hu");
            Assert.IsFalse(d.Any(x => x.Tip == "ETA"), string.Join(" | ", d));
            Assert.IsTrue(IzvlacenjeDogadjaja.PitanjeIliMolba("Can you confirm the ETA?"));
            Assert.IsTrue(IzvlacenjeDogadjaja.PitanjeIliMolba("Molimo javite ETA Subotica."));
            Assert.IsFalse(IzvlacenjeDogadjaja.PitanjeIliMolba("ETA Subotica 18/morning"));
            // obaveštenje sa vremenom ostaje ETA
            Assert.IsTrue(IzvlacenjeDogadjaja.Izvuci("Info", "ETA Subotica 28.11. 10:00", Mail27, "x.hu").Any(x => x.Tip == "ETA"));
        }

        // ------------------------------------------------------------------------------------------- A5

        [TestMethod]
        public void A5_cele_oznake_naslova_ne_delovi_teksta()
        {
            var o = UpisUBazu.CeleOznake("RE: [External mail] RE: Visonta - Ostruznica empty train info");
            Assert.IsTrue(o.Contains("EMPTY"), "cela reč");
            Assert.IsFalse(o.Contains("MPTY") || o.Contains("EMPT"), "deo reči nije oznaka");
            var h = UpisUBazu.CeleOznake("Herne - Novi Sad (HER-SAD 86) 27.11");
            Assert.IsTrue(h.Contains("HERSAD86"), "niz susednih reči „HER-SAD 86“");
            Assert.IsFalse(h.Contains("SAD86"), "„HER-SAD“ je jedna reč – „SAD86“ nije cela oznaka");
            Assert.IsFalse(UpisUBazu.CeleOznake("Lukavac02 (NHM 2836)").Contains("LUKAVAC"), "Lukavac02 je jedna reč");
        }

        [TestMethod]
        public void A5_referenca_empty_ne_vezuje_dogadjaje()
        {
            // 1734 ima referencu „empty“ – ne prolazi pravilo B, pa se po njoj ništa ne vezuje (UID 1016, 1144)
            Assert.IsNotNull(PosaoIzDokumenata.NijeOznakaReference("empty"));
            Assert.IsNull(PosaoIzDokumenata.NijeOznakaReference("26VISU005"));
        }

        // ------------------------------------------------------------------------------------------- A6

        [TestMethod]
        public void A6_sopstvena_poruka_agenta_nema_dogadjaje()
        {
            var m = new MimeMessage();
            m.From.Add(new MailboxAddress("", "agenti@kprevoz.co.rs"));
            m.To.Add(new MailboxAddress("", "agenti@kprevoz.co.rs"));
            m.Subject = "Consignment note CUV 55 41319-5 3404 00264-2 (26VISU005) – corrections required";
            m.Headers.Add(Mail.Slanje.ZaglavljeAgenta, "izvestaj");
            m.Body = new TextPart("plain") { Text = "Thank you for the documents for the consignment (28 wagons). Please correct them so that the consignment can be dispatched without delay." };
            var cfg = new AgentConfig { Nalog = "agenti@kprevoz.co.rs", UpisUBazu = false };
            var o = new ObradaPoruke(cfg, new Log(null), null, null, null, true);
            var r = o.Obradi(new UlaznaPoruka { Poruka = m, Uid = 1135 }, new Stanje.PorukaStanje());
            Assert.AreEqual("Preskoceno", r.Status);
            Assert.AreEqual(0, r.Dogadjaji.Count, string.Join(" | ", r.Dogadjaji));
        }

        // ------------------------------------------------------------------------------------------- A7

        private const string Phishing = "Webmail\n\nHello priprema,\n\nWe received a request to terminate your account with user credential priprema@kprevoz.co.rs, effective today 11/26/2026 6:07:36 p.m..\n\n"
                                       + "Not your request? Use below button to cancel immediately.\n\nCancel Request Now\n\nkprevoz.co.rs Webmail\nCopyright © 2026 cPanel, L.L.C.";

        [TestMethod]
        public void A7_phishing_nije_saobracajni_mail()
        {
            Assert.IsNotNull(IzvlacenjeDogadjaja.SumnjivMail("Reminder: De-activation Request for ( priprema@kprevoz.co.rs )", Phishing));
            // saobraćajni mail sa rečju „account“ nije sumnjiv
            Assert.IsNull(IzvlacenjeDogadjaja.SumnjivMail("Train 264E", "Please verify your account data in the CIM r7 – the wagon list is attached. Click here."));
            Assert.IsNull(IzvlacenjeDogadjaja.SumnjivMail("Aviso", "ETA Subotica 28.11. 10:00"));
        }

        [TestMethod]
        public void A7_phishing_bez_dogadjaja_i_u_dnevnom_sazetku()
        {
            var m = new MimeMessage();
            m.From.Add(new MailboxAddress("", "support@webmail.com"));
            m.To.Add(new MailboxAddress("", "priprema@kprevoz.co.rs"));
            m.Subject = "Reminder: De-activation Request for ( priprema@kprevoz.co.rs )";
            m.Body = new TextPart("plain") { Text = Phishing };
            var cfg = new AgentConfig { Nalog = "agenti@kprevoz.co.rs", UpisUBazu = false };
            var o = new ObradaPoruke(cfg, new Log(null), null, null, null, true);
            var r = o.Obradi(new UlaznaPoruka { Poruka = m, Uid = 1124 }, new Stanje.PorukaStanje());
            Assert.AreEqual(ObradaPoruke.StatusSumnjiv, r.Status);
            Assert.AreEqual(0, r.Dogadjaji.Count);
            Assert.AreEqual(0, r.Poruke.Count, "bez odgovora");
            StringAssert.Contains(RezultatJson.Odluka(r), "phishing");
            var st = Path.Combine(Path.GetTempPath(), "cimprovera-v325-" + Guid.NewGuid().ToString("N"));
            try
            {
                var dan = new DateTime(2026, 11, 27);
                DnevniSazetak.ZapisiPoruku(st, dan.AddHours(3), new UlaznaPoruka { Folder = "INBOX", Uid = 1124, Poruka = m }, r);
                var s = DnevniSazetak.Sastavi(st, dan, "Test", "KPSRV-NOVI", "3.2.5");
                StringAssert.Contains(s, "SUMNJIVI MAILOVI (PHISHING): 1");
                StringAssert.Contains(s, "support@webmail.com");
                StringAssert.Contains(s, "De-activation Request");
            }
            finally { if (Directory.Exists(st)) Directory.Delete(st, true); }
        }

        [TestMethod]
        public void A7_obavestenje_sopstvenog_servera_nije_phishing()
        {
            // krug G3: cpanel@kprevoz.co.rs „email account is almost full“ – pošiljalac iz sopstvenog domena
            var m = new MimeMessage();
            m.From.Add(new MailboxAddress("", "cpanel@kprevoz.co.rs"));
            m.To.Add(new MailboxAddress("", "agenti@kprevoz.co.rs"));
            m.Subject = "[kprevoz.co.rs] WARNING: The “agenti@kprevoz.co.rs” email account is almost full.";
            m.Body = new TextPart("plain") { Text = "Mailbox quota notification. The email account currently uses 84% of its capacity. Use the Email Disk Usage tool at https://cp7.example:2096/ to remove emails; click here." };
            var cfg = new AgentConfig { Nalog = "agenti@kprevoz.co.rs", UpisUBazu = false, InterniDomeni = new List<string> { "kprevoz.co.rs" } };
            var r = new ObradaPoruke(cfg, new Log(null), null, null, null, true).Obradi(new UlaznaPoruka { Poruka = m, Uid = 1 }, new Stanje.PorukaStanje());
            Assert.AreNotEqual(ObradaPoruke.StatusSumnjiv, r.Status);
        }

        [TestMethod]
        public void A7_agent_nikad_ne_otvara_linkove_iz_maila()
        {
            // u jezgru i ljusci nema HTTP poziva osim API-ja (api.anthropic.com) – nijedan URL iz maila se ne preuzima
            var koren = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", ".."));
            if (!Directory.Exists(Path.Combine(koren, "Saobracaj.Agent.CimProvera.Jezgro"))) Assert.Inconclusive("Nema izvornog koda: " + koren);
            var http = Directory.GetFiles(koren, "*.cs", SearchOption.AllDirectories)
                .Where(f => f.Contains("Saobracaj.Agent.CimProvera") && !f.Contains(@"\obj\") && !f.Contains(@"\bin\") && !f.Contains(".Tests"))
                .Where(f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"new\s+(HttpClient|WebClient)\b|\bHttpWebRequest\b|WebRequest\.Create|Process\.Start\s*\(\s*(""https?|url|link)"))
                .Select(Path.GetFileName).Distinct().OrderBy(x => x).ToList();
            CollectionAssert.AreEquivalent(new[] { "ApiKlijentHttp.cs" }, http, string.Join(", ", http));
        }

        // ------------------------------------------------------------------------------------------- B

        [TestMethod]
        public void B_referenca_mora_imati_cifru_nije_rec_ni_recenica()
        {
            Assert.IsNotNull(PosaoIzDokumenata.NijeOznakaReference("empty"));
            Assert.IsNotNull(PosaoIzDokumenata.NijeOznakaReference("leer"));
            Assert.IsNotNull(PosaoIzDokumenata.NijeOznakaReference("prazna kola"));
            Assert.IsNotNull(PosaoIzDokumenata.NijeOznakaReference("Wagenliste"));
            Assert.IsNotNull(PosaoIzDokumenata.NijeOznakaReference("siehe Wagenliste 1"));
            Assert.IsNotNull(PosaoIzDokumenata.NijeOznakaReference("količinu težinu"));
            Assert.IsNotNull(PosaoIzDokumenata.NijeOznakaReference("količinu i težinu rohe Cargo Logistics-BH d. 0.0"));
            foreach (var dobra in new[] { "26VISU005", "HER-SAD 86", "Budamar Coal 17", "SBGT26_SRB04", "264E", "LDC8-HAMMNOV1", "005NISBAR26", "BIO1" })
                Assert.IsNull(PosaoIzDokumenata.NijeOznakaReference(dobra), dobra);
        }

        [TestMethod]
        public void B_r8_tekst_izjave_ostaje_NULL_uz_INTERNO()
        {
            var c = new CimList
            {
                R1 = new Model.Strana { Status = StatusRubrike.Popunjeno, Naziv = "SISECAM SODA LUKAVAC d.o.o." },
                R4 = new Model.Strana { Status = StatusRubrike.Popunjeno, Naziv = "GLASS ALLIANCE LTD" },
                R8 = new TekstRubrika { Status = StatusRubrike.Popunjeno, Tekst = "količinu i težinu rohe Cargo Logistics-BH d. 0.0", Pouzdanost = 0.9 },
                R21 = new NaznacenjeRobe { Status = StatusRubrike.Popunjeno, Tekst = "13 ŽELJEZNIČKIH KOLA (VAGONA)" },
            };
            var p = PosaoIzDokumenata.Napravi(c, new Dokument { Fajl = "Lukavac#2 part2.pdf" }, null, new Poklapanje(UpisUBazuTests.Sif()), null, "Lukavac", "priprema@kprevoz.co.rs");
            Assert.IsNull(p.V["Referenca"]);
            Assert.IsTrue(p.Interno.Any(x => x.StartsWith("r8 nije referenca: količinu i težinu")), string.Join(" | ", p.Interno));
            c.R8 = new TekstRubrika { Status = StatusRubrike.Popunjeno, Tekst = "empty", Pouzdanost = 0.9 };
            Assert.IsNull(PosaoIzDokumenata.Napravi(c, new Dokument { Fajl = "BC_GR06.pdf" }, null, new Poklapanje(UpisUBazuTests.Sif()), null, "FORTRACK", "dispo@fortrack.hu").V["Referenca"]);
            c.R8 = new TekstRubrika { Status = StatusRubrike.Popunjeno, Tekst = "26VISU005", Pouzdanost = 0.9 };
            Assert.AreEqual("26VISU005", PosaoIzDokumenata.Napravi(c, new Dokument { Fajl = "CUV.pdf" }, null, new Poklapanje(UpisUBazuTests.Sif()), null, "VISU005", "x@y.hu").V["Referenca"]);
        }

        // ------------------------------------------------------------------------------------------- C

        [TestMethod]
        public void C_razlika_manja_od_1_posto_ostaje_r25()
        {
            // 1858 HER-SAD86: r25 1 021 627 kg, Wagenliste 1 021,5 t → ostaje r25 (bruto = 1 021,627 + tara 669,5 = 1 691,127)
            Assert.IsTrue(UpisUBazu.OstajeR25(1021500, 1021627));
            Assert.IsFalse(UpisUBazu.OstajeR25(1021627, 1021627), "iste – ništa se ne menja");
            Assert.IsFalse(UpisUBazu.OstajeR25(1050000, 1021627), "razlika > 1 % – spisak ima prednost (17.10, odluka 27.11.)");
            Assert.IsFalse(UpisUBazu.OstajeR25(1021500, 0), "bez r25 – spisak popunjava prazno");
            Assert.AreEqual(1691.127m, PosaoIzDokumenata.Tone(1021627 + 669500));
        }

        // ------------------------------------------------------------------------------------------- D

        [TestMethod]
        public void D_broj_kola_iz_r21_bez_reci_kola()
        {
            // Lukavac02 part1, OCR r21: „13   SA VIŠE   2 OSOVINE, / … / 13   BELADENE   MIT MEHR   2“
            Assert.AreEqual(13, PosaoIzDokumenata.BrojKolaIzOpisa("13   SA VIŠE   2 OSOVINE,\nSA: KALCINIRANA SODA   2836, UKUPNO 572 Bj (44 BE PO\n13   BELADENE   MIT MEHR   2"));
            Assert.AreEqual(13, PosaoIzDokumenata.BrojKolaIzOpisa("13 ŽELJEZNIČKIH KOLA (VAGONA) KAO PREVOZNO SREDSTVO"));
            Assert.AreEqual(0, PosaoIzDokumenata.BrojKolaIzOpisa("UKUPNO 572 BB (44 BB PO VAGONU)"));
        }

        [TestMethod]
        public void D_mase_moraju_biti_uskladjene()
        {
            // 1734: bruto 356,71 ≠ neto 0 + tara 326,05
            StringAssert.Contains(UpisUBazu.MaseSeNeSlazu(0m, 326.05m, 356.71m), "razlika 30,660 t");
            Assert.IsNull(UpisUBazu.MaseSeNeSlazu(1021.627m, 669.5m, 1691.127m));
            Assert.IsNull(UpisUBazu.MaseSeNeSlazu(null, 669.5m, 1691.127m));
        }

        [TestMethod]
        public void D_prazna_kola_sa_netom_na_spisku_INTERNO()
        {
            // 1734 FORTRACK (odluka 27.11.): CUV/prazna kola, spisak sa „neto“ 30,66 t → neto 0, bruto = tara, INTERNO
            var t = UpisUBazu.PraznaSaNetomNaSpisku(30660);
            StringAssert.Contains(t, "30,660 t");
            StringAssert.Contains(t, "bruto = tara");
        }

        [TestMethod]
        public void E1_FreeText_anotacija_nije_polje_obrasca_ali_jeste_podatak()
        {
            var r = new Rec { T = "Kombinovani", Font = Rec.FontFreeText };
            Assert.IsTrue(r.JePodatak);
            Assert.AreNotEqual("AcroForm", r.Font);
        }

        [TestMethod]
        public void D_INTERNO_opisuje_ono_sto_je_upisano()
        {
            var t = UpisUBazu.PorukaNepotpunogSpiska("na spisku 20 od 26 kola", new[] { "Tara" }, new[] { "Neto", "Bruto" }, new string[0]);
            StringAssert.Contains(t, "sa spiska upisano: tara");
            StringAssert.Contains(t, "iz tovarnog lista ostaje: neto, bruto");
            Assert.IsFalse(t.Contains("upisano samo ono što je na spisku"));
            StringAssert.Contains(UpisUBazu.PorukaNepotpunogSpiska("x", new string[0], new string[0], new[] { "Neto" }), "sa spiska upisano: ništa; nije poznato: neto");
        }

        // ------------------------------------------------------------------------------------------- E2

        [TestMethod]
        public void E2_prazna_kola_tara_tara()
        {
            // 1859 VISU005: tara sa spiska 618,7 t = r25 CUV-a (618 700 kg) – slaže se, bez napomene
            Assert.IsTrue(UpisUBazu.TaraPraznihSeSlaze(618700, 618700));
            Assert.IsTrue(UpisUBazu.TaraPraznihSeSlaze(618700, 620000));
            Assert.IsFalse(UpisUBazu.TaraPraznihSeSlaze(618700, 700000));
        }

        // ------------------------------------------------------------------------------------------- E1

        [TestMethod]
        public void E1_PDF_obrazac_r57_samo_izabrane_vrednosti_polja()
        {
            // CUV 26VISU005.pdf (UID 1134): stavke padajuće liste („RAILLOG …“, „SŽ - Tovor …“, „MIR …“) su u tekstu strane ispod polja – ne čitaju se
            var eml = @"C:\Users\Stefan\Desktop\Testiranje\_Provera_3.2\_ulaz_3.2.5_G2\UID_1134.eml";
            if (!File.Exists(eml)) Assert.Inconclusive("Nema testnog maila: " + eml);
            var m = MimeMessage.Load(eml);
            var pdf = m.Attachments.OfType<MimePart>().First(a => (a.FileName ?? "").EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
            byte[] b; using (var ms = new MemoryStream()) { pdf.Content.DecodeTo(ms); b = ms.ToArray(); }
            var bd = AppDomain.CurrentDomain.BaseDirectory;
            var cfg = AgentConfig.Ucitaj();
            cfg.TessdataFolder = Path.Combine(bd, "tessdata"); cfg.SablonFajl = Path.Combine(bd, "sablon", "cim_sablon.json"); cfg.ObrasciFolder = Path.Combine(bd, "sablon", "obrasci");
            cfg.PravilaFolder = Path.Combine(bd, "pravila"); cfg.PravilaFajl = "cim_validation_rules.json"; cfg.StanjeFolder = Path.Combine(Path.GetTempPath(), "CimProveraTest", "stanje-v325");
            cfg.RezultatiFolder = ""; cfg.OcrJezici = "eng+deu+fra+srp_latn+srp"; cfg.OcrDodatniJezici = "hun+ita+ron+bul+slv+hrv";
            var pravila = PravilaSkup.Ucitaj(cfg.PravilaFolder, cfg.PravilaFajl, cfg.StanjeFolder, null);
            Ishod i;
            using (var c = new LokalniCitac(cfg, null, pravila.Kp))
                i = new Obrada(pravila, c, null, cfg.PragPouzdanosti).Proveri(new[] { (pdf.FileName, b) }, "tervezo@karpatvasut.eu", false, new DateTime(2026, 11, 27), true);
            var l = i.Provera.Listovi.First(x => x.Cim != null);
            var r57 = l.Cim.R57?.Tekst ?? "";
            Assert.IsTrue(r57.Contains("3404") && r57.Contains("3212"), r57);
            foreach (var s in new[] { "RAILLOG", "Tovor", "TRARR", "ZSSK", "MIR ", "Il tuo testo" }) Assert.IsFalse(r57.Contains(s), s + " u r57: " + r57);
        }
    }
}
